using System.Collections.ObjectModel;
using System.ComponentModel;

using BAWindowsTools.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BAWindowsTools.App.ViewModels;

public sealed class DebloatItemViewModel : ObservableObject
{
    private bool _isSelected;

    public DebloatItemViewModel(DebloatItem item, DebloatItemState state)
    {
        ArgumentNullException.ThrowIfNull(item);
        Item = item;
        State = state;
        _isSelected = item.Risk == CleanupRisk.Safe;
    }

    public DebloatItem Item { get; }

    public DebloatItemState State { get; private set; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string Name => Item.Name;

    public string Description => Item.Description ?? string.Empty;

    public string RiskText => Item.Risk switch
    {
        CleanupRisk.Safe => "安全",
        CleanupRisk.Caution => "谨慎",
        _ => "不建议"
    };

    public string StateText => State switch
    {
        DebloatItemState.Applied => "已启用",
        DebloatItemState.NotApplied => "未启用",
        DebloatItemState.Mixed => "部分被重置",
        _ => "未知"
    };

    public bool CanApply => Item.Risk != CleanupRisk.Protected;

    public bool IsSafeRisk => Item.Risk == CleanupRisk.Safe;

    public bool IsCautionRisk => Item.Risk == CleanupRisk.Caution;

    public bool IsProtectedRisk => Item.Risk == CleanupRisk.Protected;

    public bool IsApplied => State == DebloatItemState.Applied;

    public bool IsNotApplied => State == DebloatItemState.NotApplied;

    public bool IsMixed => State == DebloatItemState.Mixed;

    public void UpdateState(DebloatItemState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(IsApplied));
        OnPropertyChanged(nameof(IsNotApplied));
        OnPropertyChanged(nameof(IsMixed));
    }
}

public partial class DebloatPageViewModel : ObservableObject
{
    private readonly IDebloatService _service;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusText = "正在加载去广告条目…";

    [ObservableProperty]
    private string summaryText = string.Empty;

    [ObservableProperty]
    private bool hasItems;

    public DebloatPageViewModel(IDebloatService service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, CanAct);
        RestoreCommand = new AsyncRelayCommand(RestoreAsync, CanAct);
    }

    public ObservableCollection<DebloatItemViewModel> Items { get; } = [];

    public IAsyncRelayCommand RefreshCommand { get; }

    public IAsyncRelayCommand ApplyCommand { get; }

    public IAsyncRelayCommand RestoreCommand { get; }

    public bool ShowEmptyState => !IsBusy && !HasItems;

    partial void OnIsBusyChanged(bool value)
    {
        RefreshCommand.NotifyCanExecuteChanged();
        ApplyCommand.NotifyCanExecuteChanged();
        RestoreCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    partial void OnHasItemsChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private bool CanAct()
    {
        return !IsBusy && Items.Any(item => item.IsSelected && item.CanApply);
    }

    private async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusText = "正在读取去广告条目…";

        try
        {
            var items = await _service.GetItemsAsync();
            var states = await _service.GetStatesAsync();
            var stateById = states.ToDictionary(
                result => result.Item.Id,
                result => result.State,
                StringComparer.Ordinal);

            ClearItems();

            foreach (var item in items
                .OrderBy(candidate => candidate.Risk)
                .ThenBy(candidate => candidate.Name, StringComparer.CurrentCulture))
            {
                var state = stateById.TryGetValue(item.Id, out var value)
                    ? value
                    : DebloatItemState.Unknown;

                var viewModel = new DebloatItemViewModel(item, state);
                viewModel.PropertyChanged += OnItemPropertyChanged;
                Items.Add(viewModel);
            }

            UpdateSummary();
            StatusText = "加载完成。勾选后点击「应用选中项」或「恢复选中项」。";
        }
        catch (Exception exception)
        {
            StatusText = $"加载失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ApplyAsync()
    {
        var selected = Items
            .Where(item => item.IsSelected && item.CanApply)
            .ToArray();

        if (selected.Length == 0)
        {
            StatusText = "没有选中可应用的条目。";
            return;
        }

        IsBusy = true;
        StatusText = "正在应用…";

        try
        {
            var result = await _service.ApplyAsync(selected.Select(item => item.Item).ToArray());
            await RefreshStatesAsync();

            StatusText = result.FailedItems == 0
                ? $"已应用 {result.AppliedItems} 项。"
                : $"已应用 {result.AppliedItems} 项，{result.FailedItems} 项失败（可能需要管理员权限）。";
        }
        catch (Exception exception)
        {
            StatusText = $"应用失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RestoreAsync()
    {
        var selected = Items
            .Where(item => item.IsSelected && item.CanApply)
            .ToArray();

        if (selected.Length == 0)
        {
            StatusText = "没有选中可恢复的条目。";
            return;
        }

        IsBusy = true;
        StatusText = "正在恢复…";

        try
        {
            var result = await _service.RestoreAsync(selected.Select(item => item.Item).ToArray());
            await RefreshStatesAsync();

            StatusText = result.FailedItems == 0
                ? $"已恢复 {result.AppliedItems} 项。"
                : $"已恢复 {result.AppliedItems} 项，{result.FailedItems} 项失败。";
        }
        catch (Exception exception)
        {
            StatusText = $"恢复失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshStatesAsync()
    {
        var states = await _service.GetStatesAsync();
        var stateById = states.ToDictionary(
            result => result.Item.Id,
            result => result.State,
            StringComparer.Ordinal);

        foreach (var item in Items)
        {
            if (stateById.TryGetValue(item.Item.Id, out var state))
            {
                item.UpdateState(state);
            }
        }

        UpdateSummary();
    }

    private void UpdateSummary()
    {
        HasItems = Items.Count > 0;
        SummaryText = $"{Items.Count} 个条目 · {Items.Count(item => item.State == DebloatItemState.Applied)} 个已启用";
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(DebloatItemViewModel.IsSelected))
        {
            ApplyCommand.NotifyCanExecuteChanged();
            RestoreCommand.NotifyCanExecuteChanged();
        }
    }

    private void ClearItems()
    {
        foreach (var item in Items)
        {
            item.PropertyChanged -= OnItemPropertyChanged;
        }

        Items.Clear();
    }
}
