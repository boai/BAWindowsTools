using System.Collections.ObjectModel;

using BAWindowsTools.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BAWindowsTools.App.ViewModels;

public sealed class DiskNodeViewModel
{
    public DiskNodeViewModel(DiskUsageNode node, Func<DiskUsageNode, Task> openAsync)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(openAsync);
        Node = node;
        OpenCommand = new AsyncRelayCommand(() => openAsync(Node), () => IsDirectory);
    }

    public DiskUsageNode Node { get; }

    public string Name => Node.Name;

    public string SizeText => ByteFormatter.Format(Node.SizeBytes);

    public bool IsDirectory => Node.IsDirectory;

    public IAsyncRelayCommand OpenCommand { get; }
}

public partial class DiskPageViewModel : ObservableObject
{
    private readonly IDiskUsageService _service;

    [ObservableProperty]
    private DiskVolumeInfo? selectedVolume;

    [ObservableProperty]
    private string currentPath = string.Empty;

    [ObservableProperty]
    private string statusText = "选择磁盘后点击扫描。";

    [ObservableProperty]
    private string summaryText = "尚未扫描";

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private bool canGoUp;

    [ObservableProperty]
    private bool hasChildren;

    [ObservableProperty]
    private bool hasScanned;

    public DiskPageViewModel(IDiskUsageService service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        LoadVolumesCommand = new AsyncRelayCommand(LoadVolumesAsync, () => !IsBusy);
        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsBusy && SelectedVolume is not null);
        UpCommand = new AsyncRelayCommand(UpAsync, () => !IsBusy && CanGoUp);
    }

    public ObservableCollection<DiskVolumeInfo> Volumes { get; } = [];

    public ObservableCollection<DiskNodeViewModel> CurrentChildren { get; } = [];

    public IReadOnlyList<DiskUsageNode> TreemapNodes
        => CurrentChildren.Select(child => child.Node).ToArray();

    public IAsyncRelayCommand LoadVolumesCommand { get; }

    public IAsyncRelayCommand ScanCommand { get; }

    public IAsyncRelayCommand UpCommand { get; }

    public bool ShowEmptyState => !IsBusy && !HasChildren;

    public string EmptyStateTitle => HasScanned ? "该目录没有子项" : "选择磁盘开始分析";

    public string EmptyStateHint => HasScanned
        ? "可以返回上一级，或选择其他磁盘继续分析。"
        : "扫描完成后，较大的目录会以 Treemap 形式呈现，可点击下钻。";

    partial void OnIsBusyChanged(bool value)
    {
        LoadVolumesCommand.NotifyCanExecuteChanged();
        ScanCommand.NotifyCanExecuteChanged();
        UpCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    partial void OnHasChildrenChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    partial void OnHasScannedChanged(bool value)
    {
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateHint));
    }

    partial void OnSelectedVolumeChanged(DiskVolumeInfo? value)
    {
        ScanCommand.NotifyCanExecuteChanged();
    }

    partial void OnCanGoUpChanged(bool value)
    {
        UpCommand.NotifyCanExecuteChanged();
    }

    public async Task OpenNodeAsync(DiskUsageNode node)
    {
        if (!node.IsDirectory || IsBusy)
        {
            return;
        }

        await ScanPathAsync(node.FullPath);
    }

    private async Task LoadVolumesAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusText = "正在读取磁盘…";

        try
        {
            var volumes = await _service.GetVolumesAsync();
            Volumes.Clear();

            foreach (var volume in volumes)
            {
                Volumes.Add(volume);
            }

            SelectedVolume = Volumes.FirstOrDefault();
            StatusText = SelectedVolume is null
                ? "没有找到可用磁盘。"
                : "选择磁盘后点击扫描。";
        }
        catch (Exception exception)
        {
            StatusText = $"读取磁盘失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ScanAsync()
    {
        if (IsBusy || SelectedVolume is null)
        {
            return;
        }

        await ScanPathAsync(SelectedVolume.RootPath);
    }

    private async Task UpAsync()
    {
        if (IsBusy || !CanGoUp)
        {
            return;
        }

        var parent = Path.GetDirectoryName(CurrentPath);
        if (string.IsNullOrEmpty(parent))
        {
            return;
        }

        await ScanPathAsync(parent);
    }

    private async Task ScanPathAsync(string path)
    {
        IsBusy = true;
        StatusText = $"正在扫描 {path}…";

        try
        {
            var progress = new Progress<DiskScanProgress>(update => StatusText = update.Message);
            var result = await _service.ScanAsync(path, progress);
            Apply(result);
        }
        catch (Exception exception)
        {
            StatusText = $"扫描失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Apply(DiskScanResult result)
    {
        CurrentPath = result.Root.FullPath;
        CurrentChildren.Clear();

        foreach (var node in result.Root.Children.OrderByDescending(child => child.SizeBytes))
        {
            CurrentChildren.Add(new DiskNodeViewModel(node, OpenNodeAsync));
        }

        HasChildren = CurrentChildren.Count > 0;
        HasScanned = true;
        OnPropertyChanged(nameof(TreemapNodes));
        SummaryText = $"{result.FilesScanned:N0} 个文件 · {ByteFormatter.Format(result.Root.SizeBytes)}";
        StatusText = $"扫描完成：{result.DirectoriesScanned:N0} 个目录，耗时 {result.Duration.TotalSeconds:0.0}s";
        CanGoUp = !string.IsNullOrEmpty(Path.GetDirectoryName(CurrentPath));
    }
}
