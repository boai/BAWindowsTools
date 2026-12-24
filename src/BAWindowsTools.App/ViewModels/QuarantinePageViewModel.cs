using System.Collections.ObjectModel;

using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BAWindowsTools.App.ViewModels;

public sealed partial class QuarantineItemViewModel : ObservableObject
{
    public QuarantineItemViewModel(QuarantineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        Item = item;
    }

    public QuarantineItem Item { get; }

    public Guid Id => Item.Id;

    public string FileName => Path.GetFileName(Item.OriginalPath);

    public string OriginalPath => Item.OriginalPath;

    public string SizeText => ByteFormatter.Format(Item.SizeBytes);

    public string QuarantinedAtLocalText => Item.QuarantinedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string SourceModuleText => Item.ModuleId switch
    {
        "com.bawindowstools.cleaner" => "清理",
        "com.bawindowstools.files" => "文件管理",
        _ => Item.ModuleId
    };

    [ObservableProperty]
    private bool hasRestoreConflict;
}

public sealed class QuarantineRetentionOption
{
    public QuarantineRetentionOption(int days)
    {
        Days = days;
        Label = $"{days} 天";
    }

    public int Days { get; }

    public string Label { get; }
}

public sealed partial class QuarantinePageViewModel : ObservableObject
{
    private enum PendingKind
    {
        None,
        DeleteItem,
        PurgeExpired,
        ClearAll
    }

    private readonly IQuarantineService _quarantine;
    private readonly QuarantinePreferences _preferences;
    private PendingKind _pendingKind = PendingKind.None;
    private QuarantineItemViewModel? _pendingItem;
    private bool _retentionLoaded;
    private bool _suppressRetentionSave;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusText = "正在读取隔离区…";

    [ObservableProperty]
    private string summaryText = "暂无隔离项目";

    [ObservableProperty]
    private bool hasItems;

    [ObservableProperty]
    private bool hasLoadError;

    [ObservableProperty]
    private string? confirmationText;

    [ObservableProperty]
    private QuarantineRetentionOption? selectedRetention;

    [ObservableProperty]
    private string retentionHintText = string.Empty;

    public QuarantinePageViewModel(IQuarantineService quarantine, QuarantinePreferences preferences)
    {
        _quarantine = quarantine ?? throw new ArgumentNullException(nameof(quarantine));
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));

        RefreshCommand = new AsyncRelayCommand(LoadAsync, () => !IsBusy);
        RestoreCommand = new AsyncRelayCommand<QuarantineItemViewModel>(RestoreAsync, CanActOnItem);
        RestoreWithRenameCommand = new AsyncRelayCommand<QuarantineItemViewModel>(RestoreWithRenameAsync, CanActOnItem);
        DismissRestoreConflictCommand = new RelayCommand<QuarantineItemViewModel>(DismissRestoreConflict, CanActOnItem);
        RequestDeleteCommand = new RelayCommand<QuarantineItemViewModel>(RequestDelete, CanActOnItem);
        RequestPurgeExpiredCommand = new RelayCommand(RequestPurgeExpired, () => !IsBusy && HasExpiredItems);
        RequestClearAllCommand = new RelayCommand(RequestClearAll, () => !IsBusy && HasItems);
        ConfirmCommand = new AsyncRelayCommand(ConfirmAsync, () => !IsBusy && HasPendingConfirmation);
        CancelConfirmCommand = new RelayCommand(CancelConfirm, () => HasPendingConfirmation);
    }

    public ObservableCollection<QuarantineItemViewModel> Items { get; } = [];

    public ObservableCollection<QuarantineRetentionOption> RetentionOptions { get; } = [];

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand<QuarantineItemViewModel> RestoreCommand { get; }

    public IAsyncRelayCommand<QuarantineItemViewModel> RestoreWithRenameCommand { get; }

    public IRelayCommand<QuarantineItemViewModel> DismissRestoreConflictCommand { get; }

    public IRelayCommand<QuarantineItemViewModel> RequestDeleteCommand { get; }

    public IRelayCommand RequestPurgeExpiredCommand { get; }

    public IRelayCommand RequestClearAllCommand { get; }

    public IAsyncRelayCommand ConfirmCommand { get; }

    public IRelayCommand CancelConfirmCommand { get; }

    public bool HasPendingConfirmation => !string.IsNullOrEmpty(ConfirmationText);

    public bool HasExpiredItems =>
        Items.Any(item => item.Item.QuarantinedAtUtc < DateTimeOffset.UtcNow.AddDays(-RetentionDays));

    public bool ShowEmptyState => !IsBusy && !HasItems && !HasLoadError;

    private int RetentionDays => SelectedRetention?.Days ?? QuarantinePreferences.DefaultRetentionDays;

    public async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await EnsureRetentionLoadedAsync();
            await LoadCoreAsync();
        }
        catch (Exception exception)
        {
            HasLoadError = true;
            Items.Clear();
            HasItems = false;
            SummaryText = "暂无隔离项目";
            CancelConfirm();
            StatusText = $"读取隔离区失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    partial void OnIsBusyChanged(bool value)
    {
        NotifyCommands();
    }

    partial void OnHasItemsChanged(bool value)
    {
        NotifyCommands();
    }

    partial void OnHasLoadErrorChanged(bool value)
    {
        NotifyCommands();
    }

    partial void OnConfirmationTextChanged(string? value)
    {
        OnPropertyChanged(nameof(HasPendingConfirmation));
        NotifyCommands();
    }

    partial void OnSelectedRetentionChanged(QuarantineRetentionOption? value)
    {
        if (value is null)
        {
            NotifyCommands();
            return;
        }

        RetentionHintText = $"超过 {value.Days} 天自动永久删除，应用启动时执行。";
        if (!_suppressRetentionSave)
        {
            _ = SaveRetentionAsync(value.Days);
        }

        NotifyCommands();
    }

    private async Task EnsureRetentionLoadedAsync()
    {
        if (_retentionLoaded)
        {
            return;
        }

        var currentDays = await _preferences.GetRetentionDaysAsync();
        var daysOptions = QuarantinePreferences.RetentionDayOptions.ToList();
        if (!daysOptions.Contains(currentDays))
        {
            daysOptions.Add(currentDays);
        }

        daysOptions.Sort();

        _suppressRetentionSave = true;
        try
        {
            RetentionOptions.Clear();
            foreach (var days in daysOptions)
            {
                RetentionOptions.Add(new QuarantineRetentionOption(days));
            }

            var selected = RetentionOptions.First(option => option.Days == currentDays);
            RetentionHintText = $"超过 {currentDays} 天自动永久删除，应用启动时执行。";
            SelectedRetention = selected;
        }
        finally
        {
            _suppressRetentionSave = false;
        }

        _retentionLoaded = true;
    }

    private async Task LoadCoreAsync()
    {
        CancelConfirm();
        var items = await _quarantine.ListAsync();

        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(new QuarantineItemViewModel(item));
        }

        HasLoadError = false;
        HasItems = Items.Count > 0;
        SummaryText = HasItems
            ? $"{Items.Count:N0} 个项目 · {ByteFormatter.Format(Items.Sum(item => item.Item.SizeBytes))}"
            : "暂无隔离项目";
        StatusText = HasItems
            ? $"共 {Items.Count:N0} 个项目，可恢复原位置或永久删除。"
            : "隔离区为空。";
        NotifyCommands();
    }

    private async Task SaveRetentionAsync(int days)
    {
        try
        {
            await _preferences.SetRetentionDaysAsync(days);
        }
        catch (Exception exception)
        {
            StatusText = $"保存保留期失败：{exception.Message}";
        }
    }

    private bool CanActOnItem(QuarantineItemViewModel? item)
    {
        return !IsBusy && item is not null;
    }

    private async Task RestoreAsync(QuarantineItemViewModel? item)
    {
        if (item is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _quarantine.RestoreAsync(item.Id);
            RemoveItem(item);
            StatusText = $"已恢复：{item.OriginalPath}";
        }
        catch (QuarantineRestoreConflictException)
        {
            foreach (var row in Items)
            {
                row.HasRestoreConflict = false;
            }

            item.HasRestoreConflict = true;
            StatusText = "目标位置已有同名文件，可选择「恢复并重命名」。";
        }
        catch (Exception exception)
        {
            try
            {
                await LoadCoreAsync();
            }
            catch
            {
                // 刷新失败不覆盖原始恢复错误。
            }

            StatusText = $"恢复失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    private async Task RestoreWithRenameAsync(QuarantineItemViewModel? item)
    {
        if (item is null || IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var restoredPath = await _quarantine.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);
            RemoveItem(item);
            StatusText = $"目标位置已存在，已恢复为：{restoredPath}";
        }
        catch (Exception exception)
        {
            try
            {
                await LoadCoreAsync();
            }
            catch
            {
                // 刷新失败不覆盖原始恢复错误。
            }

            StatusText = $"恢复失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    private void DismissRestoreConflict(QuarantineItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        item.HasRestoreConflict = false;
    }

    private void RequestDelete(QuarantineItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        _pendingKind = PendingKind.DeleteItem;
        _pendingItem = item;
        ConfirmationText = $"将永久删除「{item.FileName}」，此操作不可恢复。";
    }

    private void RequestPurgeExpired()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-RetentionDays);
        var expired = Items.Where(item => item.Item.QuarantinedAtUtc < cutoff).ToArray();
        _pendingKind = PendingKind.PurgeExpired;
        _pendingItem = null;
        ConfirmationText =
            $"将永久删除 {expired.Length:N0} 个过期项目（{ByteFormatter.Format(expired.Sum(item => item.Item.SizeBytes))}），此操作不可恢复。";
    }

    private void RequestClearAll()
    {
        _pendingKind = PendingKind.ClearAll;
        _pendingItem = null;
        ConfirmationText =
            $"将永久删除全部 {Items.Count:N0} 个项目（{ByteFormatter.Format(Items.Sum(item => item.Item.SizeBytes))}），此操作不可恢复。";
    }

    private void CancelConfirm()
    {
        _pendingKind = PendingKind.None;
        _pendingItem = null;
        ConfirmationText = null;
    }

    private async Task ConfirmAsync()
    {
        var kind = _pendingKind;
        var item = _pendingItem;
        CancelConfirm();

        if (kind == PendingKind.None)
        {
            return;
        }

        IsBusy = true;
        try
        {
            switch (kind)
            {
                case PendingKind.DeleteItem:
                    if (item is null)
                    {
                        break;
                    }

                    if (await _quarantine.DeleteAsync(item.Id))
                    {
                        RemoveItem(item);
                        StatusText = $"已永久删除：{item.FileName}";
                    }
                    else
                    {
                        try
                        {
                            await LoadCoreAsync();
                            StatusText = "该项目已不存在，列表已刷新。";
                        }
                        catch (Exception exception)
                        {
                            StatusText = $"该项目已不存在，但刷新列表失败：{exception.Message}";
                        }
                    }

                    break;

                case PendingKind.PurgeExpired:
                {
                    var purged = await _quarantine.PurgeAsync(DateTimeOffset.UtcNow.AddDays(-RetentionDays));
                    await ReloadAfterPurgeAsync($"已永久删除 {purged:N0} 个过期项目。");
                    break;
                }

                case PendingKind.ClearAll:
                {
                    var purged = await _quarantine.PurgeAsync(DateTimeOffset.MaxValue);
                    await ReloadAfterPurgeAsync($"已永久删除 {purged:N0} 个项目。");
                    break;
                }
            }
        }
        catch (Exception exception)
        {
            try
            {
                await LoadCoreAsync();
            }
            catch
            {
                // 刷新失败不覆盖原始删除错误。
            }

            StatusText = $"永久删除失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    private async Task ReloadAfterPurgeAsync(string successStatus)
    {
        try
        {
            await LoadCoreAsync();
            StatusText = successStatus;
        }
        catch (Exception exception)
        {
            StatusText = $"{successStatus.TrimEnd('。')}，但刷新列表失败：{exception.Message}";
        }
    }

    private void RemoveItem(QuarantineItemViewModel item)
    {
        Items.Remove(item);
        CancelConfirm();
        HasItems = Items.Count > 0;
        SummaryText = HasItems
            ? $"{Items.Count:N0} 个项目 · {ByteFormatter.Format(Items.Sum(row => row.Item.SizeBytes))}"
            : "暂无隔离项目";
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        RefreshCommand.NotifyCanExecuteChanged();
        RestoreCommand.NotifyCanExecuteChanged();
        RestoreWithRenameCommand.NotifyCanExecuteChanged();
        DismissRestoreConflictCommand.NotifyCanExecuteChanged();
        RequestDeleteCommand.NotifyCanExecuteChanged();
        RequestPurgeExpiredCommand.NotifyCanExecuteChanged();
        RequestClearAllCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
        CancelConfirmCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasExpiredItems));
        OnPropertyChanged(nameof(ShowEmptyState));
    }
}
