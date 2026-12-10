using System.Collections.ObjectModel;
using System.ComponentModel;

using BAWindowsTools.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BAWindowsTools.App.ViewModels;

public static class ByteFormatter
{
    public static string Format(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        double value = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        var unitIndex = -1;

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return $"{value:0.##} {units[Math.Max(0, unitIndex)]}";
    }
}

public sealed class CleanupRuleResultViewModel : ObservableObject
{
    private bool _isSelected;

    public CleanupRuleResultViewModel(CleanupRuleScanResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Rule = result.Rule;
        FileCount = result.FileCount;
        TotalBytes = result.TotalBytes;
        _isSelected = Rule.Risk == CleanupRisk.Safe;
    }

    public CleanupRule Rule { get; }

    public int FileCount { get; }

    public long TotalBytes { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string Name => Rule.Name;

    public string Description => Rule.Description ?? string.Empty;

    public string SizeText => ByteFormatter.Format(TotalBytes);

    public string FileCountText => $"{FileCount:N0} 个文件";

    public string RiskText => Rule.Risk switch
    {
        CleanupRisk.Safe => "安全",
        CleanupRisk.Caution => "谨慎",
        _ => "不建议"
    };

    public bool CanClean => Rule.Risk != CleanupRisk.Protected;

    public bool IsSafeRisk => Rule.Risk == CleanupRisk.Safe;

    public bool IsCautionRisk => Rule.Risk == CleanupRisk.Caution;

    public bool IsProtectedRisk => Rule.Risk == CleanupRisk.Protected;
}

public partial class CleanerPageViewModel : ObservableObject
{
    private readonly ICleanerService _service;
    private CancellationTokenSource? _cancellation;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusText = "点击扫描，查看可清理项。";

    [ObservableProperty]
    private string summaryText = "尚未扫描";

    [ObservableProperty]
    private bool hasResults;

    public CleanerPageViewModel(ICleanerService service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsBusy);
        CleanCommand = new AsyncRelayCommand(CleanAsync, CanClean);
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
    }

    public ObservableCollection<CleanupRuleResultViewModel> Rules { get; } = [];

    public IAsyncRelayCommand ScanCommand { get; }

    public IAsyncRelayCommand CleanCommand { get; }

    public IRelayCommand CancelCommand { get; }

    public bool ShowEmptyState => !IsBusy && !HasResults;

    partial void OnIsBusyChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        CleanCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    partial void OnHasResultsChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private bool CanClean()
    {
        return !IsBusy && Rules.Any(rule => rule.IsSelected && rule.CanClean);
    }

    private async Task ScanAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusText = "正在扫描…";
        SummaryText = "扫描中…";
        HasResults = false;
        ClearRules();
        _cancellation = new CancellationTokenSource();

        try
        {
            var progress = new Progress<CleanupProgress>(update => StatusText = update.Message);
            var result = await _service.ScanAsync(progress, _cancellation.Token);

            foreach (var rule in result.Rules
                .OrderBy(scan => scan.Rule.Risk)
                .ThenBy(scan => scan.Rule.Name, StringComparer.CurrentCulture))
            {
                var ruleViewModel = new CleanupRuleResultViewModel(rule);
                ruleViewModel.PropertyChanged += OnRulePropertyChanged;
                Rules.Add(ruleViewModel);
            }

            HasResults = Rules.Count > 0;
            SummaryText = result.TotalFileCount == 0
                ? "没有找到可清理项"
                : $"{result.TotalFileCount:N0} 个文件 · {ByteFormatter.Format(result.TotalBytes)}";
            StatusText = result.TotalFileCount == 0
                ? "系统很干净。"
                : "扫描完成，确认后点击「清理选中项」。";
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消。";
        }
        catch (Exception exception)
        {
            StatusText = $"扫描失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            _cancellation?.Dispose();
            _cancellation = null;
        }
    }

    private async Task CleanAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var selectedRules = Rules
            .Where(rule => rule.IsSelected && rule.CanClean)
            .ToArray();

        if (selectedRules.Length == 0)
        {
            StatusText = "没有选中可清理项。";
            return;
        }

        IsBusy = true;
        StatusText = "正在清理…";
        _cancellation = new CancellationTokenSource();

        try
        {
            var progress = new Progress<CleanupProgress>(update => StatusText = update.Message);
            var result = await _service.ExecuteAsync(
                selectedRules.Select(rule => rule.Rule).ToArray(),
                progress,
                _cancellation.Token);

            foreach (var rule in selectedRules)
            {
                rule.PropertyChanged -= OnRulePropertyChanged;
                Rules.Remove(rule);
            }

            HasResults = Rules.Count > 0;
            SummaryText = HasResults
                ? $"{Rules.Sum(rule => rule.FileCount):N0} 个文件 · {ByteFormatter.Format(Rules.Sum(rule => rule.TotalBytes))}"
                : "没有剩余的清理项";
            StatusText = result.FailedFiles == 0
                ? $"已隔离 {result.QuarantinedFiles:N0} 个文件 · {ByteFormatter.Format(result.QuarantinedBytes)}"
                : $"已隔离 {result.QuarantinedFiles:N0} 个文件，{result.FailedFiles:N0} 个失败（可能被占用）";
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消。";
        }
        catch (Exception exception)
        {
            StatusText = $"清理失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            _cancellation?.Dispose();
            _cancellation = null;
        }
    }

    private void Cancel()
    {
        if (_cancellation is null)
        {
            return;
        }

        StatusText = "正在取消…";
        _cancellation.Cancel();
    }

    private void OnRulePropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(CleanupRuleResultViewModel.IsSelected))
        {
            CleanCommand.NotifyCanExecuteChanged();
        }
    }

    private void ClearRules()
    {
        foreach (var rule in Rules)
        {
            rule.PropertyChanged -= OnRulePropertyChanged;
        }

        Rules.Clear();
    }
}
