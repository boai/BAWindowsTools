using System.Collections.ObjectModel;

using Avalonia.Media;

using BAWindowsTools.App.Icons;
using BAWindowsTools.App.Services;
using BAWindowsTools.Modules.Files;
using BAWindowsTools.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BAWindowsTools.App.ViewModels;

public sealed partial class DuplicateFileEntryViewModel : ObservableObject, IDisposable
{
    private readonly Func<DuplicateFileEntryViewModel, Task> _openPreviewAsync;

    private Task? _previewLoadTask;
    private bool _previewLoaded;
    private bool _disposed;

    public DuplicateFileEntryViewModel(
        DuplicateFileEntry entry,
        Func<DuplicateFileEntryViewModel, Task> openPreviewAsync,
        Action<DuplicateFileEntryViewModel>? selectKeep = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Entry = entry;
        _openPreviewAsync = openPreviewAsync ?? throw new ArgumentNullException(nameof(openPreviewAsync));
        OpenPreviewCommand = new RelayCommand(() => _ = _openPreviewAsync(this));
        SelectKeepCommand = new RelayCommand(
            () => selectKeep?.Invoke(this),
            () => selectKeep is not null);
        ExtensionText = System.IO.Path.GetExtension(entry.Path).TrimStart('.').ToUpperInvariant();
        if (ExtensionText.Length == 0)
        {
            ExtensionText = "FILE";
        }

        Category = FileCategoryClassifier.Classify(entry.Path, FileDuplicateKind.Exact);
        CategoryText = FileCategoryClassifier.GetName(Category);
        PreviewKindText = CategoryText;
    }

    public DuplicateFileEntry Entry { get; }

    public string Path => Entry.Path;

    public string FileName => System.IO.Path.GetFileName(Path);

    public string ExtensionText { get; }

    public FileCategory Category { get; }

    public string CategoryText { get; }

    public AppIcon CategoryIcon => FileCategoryClassifier.GetIcon(Category);

    public string ScoreText => $"评分 {Entry.Score:0.#}";

    public string SizeText => ByteFormatter.Format(Entry.SizeBytes);

    public bool IsRecommended => Entry.IsRecommended;

    public string? RecommendationReason => Entry.RecommendationReason;

    public IRelayCommand OpenPreviewCommand { get; }

    public IRelayCommand SelectKeepCommand { get; }

    [ObservableProperty]
    private bool isKeepSelected;

    [ObservableProperty]
    private IImage? thumbnail;

    [ObservableProperty]
    private string? textSnippet;

    [ObservableProperty]
    private bool isPreviewLoading;

    [ObservableProperty]
    private string previewKindText = "文件";

    public bool HasThumbnail => Thumbnail is not null;

    public bool ShowDocumentPreview => Thumbnail is null;

    public bool HasTextSnippet => !string.IsNullOrWhiteSpace(TextSnippet);

    public bool ShowPlaceholderLines => !HasTextSnippet;

    public bool ShowDocumentContent => ShowDocumentPreview && !IsPreviewLoading;

    public bool ShowLoadingPanel => IsPreviewLoading;

    public string KeepText => IsKeepSelected ? "已保留" : "保留";

    public Task LoadPreviewAsync(IPreviewService previewService, CancellationToken cancellationToken)
    {
        if (_disposed || _previewLoaded)
        {
            return Task.CompletedTask;
        }

        if (_previewLoadTask is { IsCompleted: false })
        {
            return _previewLoadTask;
        }

        _previewLoadTask = LoadPreviewCoreAsync(previewService, cancellationToken);
        return _previewLoadTask;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var thumbnail = Thumbnail;
        Thumbnail = null;
        (thumbnail as IDisposable)?.Dispose();
    }

    private async Task LoadPreviewCoreAsync(
        IPreviewService previewService,
        CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return;
        }

        IsPreviewLoading = true;

        try
        {
            var preview = await previewService.LoadAsync(Path, cancellationToken);
            if (_disposed)
            {
                return;
            }

            PreviewKindText = preview.Kind switch
            {
                FilePreviewKind.Image => "图片",
                FilePreviewKind.TextDocument => "文档预览",
                _ => CategoryText
            };

            if (preview.HasImage)
            {
                var bitmap = PreviewBitmapFactory.Create(preview);
                if (_disposed)
                {
                    bitmap.Dispose();
                    return;
                }

                var previous = Thumbnail;
                Thumbnail = bitmap;
                (previous as IDisposable)?.Dispose();
            }

            if (!string.IsNullOrWhiteSpace(preview.TextSnippet))
            {
                TextSnippet = preview.TextSnippet;
            }

            _previewLoaded = true;
        }
        catch (OperationCanceledException)
        {
            // 扫描或合并导致取消时忽略。
        }
        catch (Exception)
        {
            PreviewKindText = "预览不可用";
        }
        finally
        {
            IsPreviewLoading = false;
        }
    }

    partial void OnThumbnailChanged(IImage? value)
    {
        OnPropertyChanged(nameof(HasThumbnail));
        OnPropertyChanged(nameof(ShowDocumentPreview));
        OnPropertyChanged(nameof(ShowDocumentContent));
    }

    partial void OnIsPreviewLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowDocumentContent));
        OnPropertyChanged(nameof(ShowLoadingPanel));
    }

    partial void OnIsKeepSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(KeepText));
    }

    partial void OnTextSnippetChanged(string? value)
    {
        OnPropertyChanged(nameof(HasTextSnippet));
        OnPropertyChanged(nameof(ShowPlaceholderLines));
    }
}

public sealed class FileDuplicateGroupViewModel : ObservableObject, IDisposable
{
    private DuplicateFileEntryViewModel? _selectedKeep;

    public FileDuplicateGroupViewModel(
        FileDuplicateGroup group,
        Func<FileDuplicateGroupViewModel, Task> mergeAsync,
        Func<DuplicateFileEntryViewModel, Task> openPreviewAsync)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(mergeAsync);
        ArgumentNullException.ThrowIfNull(openPreviewAsync);
        Group = group;

        Files = group.Files
            .OrderByDescending(file => file.IsRecommended)
            .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .Select(file => new DuplicateFileEntryViewModel(file, openPreviewAsync, SelectKeep))
            .ToArray();

        if (Files.Count == 0)
        {
            throw new ArgumentException("重复组不能为空。", nameof(group));
        }

        Category = FileCategoryClassifier.Classify(group.Recommended.Path, group.Kind);
        SelectKeep(Files.FirstOrDefault(file => file.IsRecommended) ?? Files[0]);
        MergeCommand = new AsyncRelayCommand(() => mergeAsync(this));
        UseRecommendedCommand = new RelayCommand(
            () => SelectKeep(Files.FirstOrDefault(file => file.IsRecommended) ?? Files[0]));
    }

    public FileDuplicateGroup Group { get; }

    public IReadOnlyList<DuplicateFileEntryViewModel> Files { get; }

    public IAsyncRelayCommand MergeCommand { get; }

    public IRelayCommand UseRecommendedCommand { get; }

    public FileCategory Category { get; }

    public string CategoryText => FileCategoryClassifier.GetName(Category);

    public AppIcon CategoryIcon => FileCategoryClassifier.GetIcon(Category);

    public string KindText => Group.Kind == FileDuplicateKind.Exact ? "完全重复" : "相似图片";

    public bool IsExact => Group.Kind == FileDuplicateKind.Exact;

    public string FileCountText => $"{Group.Files.Count} 个文件";

    public string SizeText => ByteFormatter.Format(Group.TotalBytes);

    public string ReclaimableText => $"可回收 {ByteFormatter.Format(Group.ReclaimableBytes)}";

    public string RecommendedPath => Group.Recommended.Path;

    public DuplicateFileEntryViewModel SelectedKeep => _selectedKeep ?? Files[0];

    public string SelectedKeepText => $"保留：{SelectedKeep.FileName}";

    public string SelectedKeepPath => SelectedKeep.Path;

    public bool IsKeepCustom => !SelectedKeep.IsRecommended;

    public string? Note => Group.Note;

    private void SelectKeep(DuplicateFileEntryViewModel entry)
    {
        if (!Files.Contains(entry))
        {
            return;
        }

        _selectedKeep = entry;
        foreach (var file in Files)
        {
            file.IsKeepSelected = ReferenceEquals(file, entry);
        }

        OnPropertyChanged(nameof(SelectedKeep));
        OnPropertyChanged(nameof(SelectedKeepText));
        OnPropertyChanged(nameof(SelectedKeepPath));
        OnPropertyChanged(nameof(IsKeepCustom));
    }

    public void Dispose()
    {
        foreach (var file in Files)
        {
            file.Dispose();
        }
    }
}

public sealed partial class FileCategoryTabViewModel : ObservableObject
{
    public FileCategoryTabViewModel(FileCategory? category, string name)
    {
        Category = category;
        Name = name;
    }

    public FileCategory? Category { get; }

    public string Name { get; }

    public AppIcon Icon => FileCategoryClassifier.GetIcon(Category);

    [ObservableProperty]
    private int count;

    public string CountText => Count.ToString();

    partial void OnCountChanged(int value)
    {
        OnPropertyChanged(nameof(CountText));
    }
}

public partial class FilesPageViewModel : ObservableObject, IDisposable
{
    private const string DefaultScanRootText = "默认位置（文档 / 图片 / 下载 / 音乐 / 视频）";

    private readonly IFileDedupService _service;
    private readonly IPreviewService? _previewService;
    private readonly IFolderPicker? _folderPicker;

    private CancellationTokenSource? _previewCancellation;
    private CancellationTokenSource? _scanCancellation;
    private string? _customScanRootPath;
    private bool _suppressDriveSelection;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private bool isScanning;

    [ObservableProperty]
    private string busyTitle = "正在处理…";

    [ObservableProperty]
    private int scannedFileCount;

    [ObservableProperty]
    private string statusText = "点击扫描，查找重复文件与相似图片。";

    [ObservableProperty]
    private string summaryText = "尚未扫描";

    [ObservableProperty]
    private bool hasGroups;

    [ObservableProperty]
    private DuplicateFileEntryViewModel? previewEntry;

    [ObservableProperty]
    private FileCategoryTabViewModel? selectedCategoryTab;

    [ObservableProperty]
    private string scanRootText = DefaultScanRootText;

    [ObservableProperty]
    private bool isUsingCustomRoot;

    [ObservableProperty]
    private ScanDriveViewModel? selectedDrive;

    public FilesPageViewModel(
        IFileDedupService service,
        IPreviewService? previewService = null,
        IFolderPicker? folderPicker = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _previewService = previewService;
        _folderPicker = folderPicker;

        CategoryTabs =
        [
            new FileCategoryTabViewModel(null, "全部"),
            new FileCategoryTabViewModel(FileCategory.Image, "图片"),
            new FileCategoryTabViewModel(FileCategory.Document, "文档"),
            new FileCategoryTabViewModel(FileCategory.Video, "视频"),
            new FileCategoryTabViewModel(FileCategory.Audio, "音乐"),
            new FileCategoryTabViewModel(FileCategory.Other, "其他")
        ];
        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsBusy);
        MergeAllCommand = new AsyncRelayCommand(
            MergeAllAsync,
            () => !IsBusy && FilteredGroups.Count > 0);
        SelectFolderCommand = new AsyncRelayCommand(
            SelectFolderAsync,
            () => !IsBusy && _folderPicker is not null);
        ResetScanRootCommand = new RelayCommand(ResetScanRoot, () => IsUsingCustomRoot);
        CancelScanCommand = new RelayCommand(
            () => _scanCancellation?.Cancel(),
            () => IsScanning);
        ShowAllCommand = new RelayCommand(() => SelectedCategoryTab = CategoryTabs[0]);
        ClosePreviewCommand = new RelayCommand(() => PreviewEntry = null);

        _ = LoadDrivesAsync();
        SelectedCategoryTab = CategoryTabs[0];
    }

    public ObservableCollection<FileDuplicateGroupViewModel> Groups { get; } = [];

    public ObservableCollection<FileDuplicateGroupViewModel> FilteredGroups { get; } = [];

    public ObservableCollection<ScanDriveViewModel> Drives { get; } = [];

    public IReadOnlyList<FileCategoryTabViewModel> CategoryTabs { get; }

    public IAsyncRelayCommand ScanCommand { get; }

    public IAsyncRelayCommand MergeAllCommand { get; }

    public IAsyncRelayCommand SelectFolderCommand { get; }

    public IRelayCommand ResetScanRootCommand { get; }

    public IRelayCommand CancelScanCommand { get; }

    public IRelayCommand ShowAllCommand { get; }

    public IRelayCommand ClosePreviewCommand { get; }

    public bool ShowDrivePicker => OperatingSystem.IsWindows();

    public bool ShowIdleStatus => !IsBusy;

    public bool ShowEmptyState => !IsBusy && !HasGroups;

    public bool ShowFilteredEmptyState => !IsBusy && HasGroups && FilteredGroups.Count == 0;

    public bool IsPreviewOpen => PreviewEntry is not null;

    public string MergeAllText => SelectedCategoryTab?.Category is null
        ? "一键合并全部"
        : "合并本类全部";

    public string ScannedFilesText => $"已扫描 {ScannedFileCount:N0} 个文件";

    partial void OnIsBusyChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        MergeAllCommand.NotifyCanExecuteChanged();
        SelectFolderCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(ShowFilteredEmptyState));
        OnPropertyChanged(nameof(ShowIdleStatus));
    }

    partial void OnIsScanningChanged(bool value)
    {
        CancelScanCommand.NotifyCanExecuteChanged();
    }

    partial void OnScannedFileCountChanged(int value)
    {
        OnPropertyChanged(nameof(ScannedFilesText));
    }

    partial void OnHasGroupsChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(ShowFilteredEmptyState));
    }

    partial void OnIsUsingCustomRootChanged(bool value)
    {
        ResetScanRootCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedDriveChanged(ScanDriveViewModel? value)
    {
        if (_suppressDriveSelection || value is null)
        {
            return;
        }

        SetCustomRoot(value.RootPath, fromDrive: true);
    }

    partial void OnSelectedCategoryTabChanged(FileCategoryTabViewModel? value)
    {
        RebuildFilteredGroups();
        OnPropertyChanged(nameof(MergeAllText));
    }

    partial void OnPreviewEntryChanged(DuplicateFileEntryViewModel? value)
    {
        OnPropertyChanged(nameof(IsPreviewOpen));
    }

    private async Task ScanAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        IsScanning = true;
        BusyTitle = "正在扫描文件…";
        ScannedFileCount = 0;
        StatusText = $"正在扫描 {ScanRootText}…";
        _previewCancellation?.Cancel();
        _previewCancellation = new CancellationTokenSource();
        _scanCancellation?.Cancel();
        _scanCancellation = new CancellationTokenSource();
        var scanToken = _scanCancellation.Token;
        ClearGroups();
        HasGroups = false;

        try
        {
            var progress = new Progress<FileScanProgress>(update =>
            {
                StatusText = update.Message;
                ScannedFileCount = update.FilesScanned;
            });
            var roots = await GetScanRootsAsync(scanToken);
            var options = new FileScanOptions
            {
                Roots = roots,
                IncludeSimilarImages = true
            };

            var result = await _service.ScanAsync(options, progress, scanToken);

            foreach (var group in result.Groups
                .Select(group => new FileDuplicateGroupViewModel(group, MergeGroupAsync, OpenPreviewAsync))
                .OrderBy(group => group.Category)
                .ThenBy(group => group.IsExact ? 0 : 1)
                .ThenByDescending(group => group.Group.ReclaimableBytes)
                .ThenBy(group => group.RecommendedPath, StringComparer.CurrentCultureIgnoreCase))
            {
                Groups.Add(group);
            }

            UpdateSummary();
            RebuildFilteredGroups();
            StatusText = result.Groups.Count == 0
                ? "没有找到可合并的重复文件。"
                : "扫描完成。可以一键合并全部，或按组合并。";

            _ = LoadPreviewsAsync(_previewCancellation.Token);
        }
        catch (OperationCanceledException) when (scanToken.IsCancellationRequested)
        {
            StatusText = "已取消扫描。";
        }
        catch (Exception exception)
        {
            StatusText = $"扫描失败：{exception.Message}";
        }
        finally
        {
            IsScanning = false;
            IsBusy = false;
            _scanCancellation?.Dispose();
            _scanCancellation = null;
            MergeAllCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task MergeAllAsync()
    {
        var targets = FilteredGroups.ToArray();
        if (IsBusy || targets.Length == 0)
        {
            return;
        }

        IsBusy = true;
        BusyTitle = "正在合并…";
        StatusText = "正在合并…";
        PreviewEntry = null;

        try
        {
            var keepers = targets.ToDictionary(
                group => group.Group.Id,
                group => group.SelectedKeepPath);
            var result = await _service.MergeAsync(
                targets.Select(group => group.Group).ToArray(),
                keepers);

            foreach (var group in targets)
            {
                Groups.Remove(group);
                group.Dispose();
            }

            UpdateSummary();
            RebuildFilteredGroups();
            StatusText = BuildMergeStatus(result);
        }
        catch (Exception exception)
        {
            StatusText = $"合并失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            MergeAllCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task MergeGroupAsync(FileDuplicateGroupViewModel group)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        BusyTitle = "正在合并…";
        StatusText = "正在合并…";
        PreviewEntry = null;

        try
        {
            var keepers = new Dictionary<Guid, string>
            {
                [group.Group.Id] = group.SelectedKeepPath
            };
            var result = await _service.MergeAsync([group.Group], keepers);
            Groups.Remove(group);
            group.Dispose();
            UpdateSummary();
            RebuildFilteredGroups();
            StatusText = BuildMergeStatus(result);
        }
        catch (Exception exception)
        {
            StatusText = $"合并失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            MergeAllCommand.NotifyCanExecuteChanged();
        }
    }

    private void UpdateSummary()
    {
        HasGroups = Groups.Count > 0;
        SummaryText = Groups.Count == 0
            ? "没有剩余的重复组"
            : $"{Groups.Count} 组 · 可回收 {ByteFormatter.Format(Groups.Sum(group => group.Group.ReclaimableBytes))}";
    }

    private void RebuildFilteredGroups()
    {
        var category = SelectedCategoryTab?.Category;
        FilteredGroups.Clear();

        foreach (var group in Groups)
        {
            if (category is null || group.Category == category)
            {
                FilteredGroups.Add(group);
            }
        }

        UpdateTabCounts();
        OnPropertyChanged(nameof(ShowFilteredEmptyState));
        OnPropertyChanged(nameof(MergeAllText));
        MergeAllCommand.NotifyCanExecuteChanged();
    }

    private void UpdateTabCounts()
    {
        foreach (var tab in CategoryTabs)
        {
            tab.Count = tab.Category is null
                ? Groups.Count
                : Groups.Count(group => group.Category == tab.Category);
        }
    }

    private static string BuildMergeStatus(FileMergeResult result)
    {
        return $"已合并 {result.MergedGroups} 组，隔离 {result.QuarantinedFiles} 个文件 · {ByteFormatter.Format(result.QuarantinedBytes)}";
    }

    private async Task<IReadOnlyList<string>> GetScanRootsAsync(CancellationToken cancellationToken)
    {
        return _customScanRootPath is null
            ? await Task.Run(UserFileRoots.GetDefault, cancellationToken)
            : [_customScanRootPath];
    }

    private async Task SelectFolderAsync()
    {
        if (_folderPicker is null || IsBusy)
        {
            return;
        }

        try
        {
            var path = await _folderPicker.PickFolderAsync();
            if (!string.IsNullOrWhiteSpace(path))
            {
                SetCustomRoot(path, fromDrive: false);
            }
        }
        catch (OperationCanceledException)
        {
            // 用户取消选择。
        }
        catch (Exception exception)
        {
            StatusText = $"选择文件夹失败：{exception.Message}";
        }
    }

    private void SetCustomRoot(string path, bool fromDrive)
    {
        _customScanRootPath = path;
        ScanRootText = path;
        IsUsingCustomRoot = true;

        if (!fromDrive)
        {
            _suppressDriveSelection = true;
            SelectedDrive = null;
            _suppressDriveSelection = false;
        }

        StatusText = fromDrive
            ? $"扫描范围：{path}（整盘扫描可能耗时较长）"
            : $"扫描范围：{path}";
    }

    private void ResetScanRoot()
    {
        _customScanRootPath = null;
        ScanRootText = DefaultScanRootText;
        IsUsingCustomRoot = false;

        _suppressDriveSelection = true;
        SelectedDrive = null;
        _suppressDriveSelection = false;

        StatusText = "已恢复默认扫描位置。";
    }

    private async Task LoadDrivesAsync()
    {
        if (!ShowDrivePicker)
        {
            return;
        }

        IReadOnlyList<ScanDriveViewModel> drives;
        try
        {
            drives = await Task.Run(EnumerateDrives);
        }
        catch (Exception)
        {
            // 无法枚举磁盘时仅保留文件夹选择。
            return;
        }

        foreach (var drive in drives)
        {
            Drives.Add(drive);
        }
    }

    private static IReadOnlyList<ScanDriveViewModel> EnumerateDrives()
    {
        var drives = new List<ScanDriveViewModel>();

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady ||
                        drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                    {
                        continue;
                    }

                    var name = drive.Name.TrimEnd(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar);
                    var display = $"{name}  ·  {drive.DriveFormat}  ·  剩余 {ByteFormatter.Format(drive.AvailableFreeSpace)}";
                    drives.Add(new ScanDriveViewModel(name, drive.RootDirectory.FullName, display));
                }
                catch (Exception)
                {
                    // 单个磁盘读取失败不影响其他磁盘。
                }
            }
        }
        catch (Exception)
        {
            // 无法枚举磁盘时仅保留文件夹选择。
        }

        return drives;
    }

    private async Task OpenPreviewAsync(DuplicateFileEntryViewModel entry)
    {
        PreviewEntry = entry;

        if (_previewService is not null &&
            !entry.HasThumbnail &&
            !entry.HasTextSnippet &&
            !entry.IsPreviewLoading)
        {
            await entry.LoadPreviewAsync(_previewService, CancellationToken.None);
        }
    }

    private async Task LoadPreviewsAsync(CancellationToken cancellationToken)
    {
        if (_previewService is null)
        {
            return;
        }

        const int maxAutomaticPreviews = 48;
        var entries = Groups
            .SelectMany(group => group.Files)
            .Take(maxAutomaticPreviews)
            .ToArray();

        var tasks = entries.Select(entry =>
            entry.LoadPreviewAsync(_previewService, cancellationToken));

        try
        {
            await Task.WhenAll(tasks);
        }
        catch (Exception)
        {
            // 预览是增强功能，失败时静默降级。
        }
    }

    public void Dispose()
    {
        _previewCancellation?.Cancel();
        ClearGroups();
    }

    private void ClearGroups()
    {
        PreviewEntry = null;
        foreach (var group in Groups)
        {
            group.Dispose();
        }

        Groups.Clear();
        FilteredGroups.Clear();
        UpdateTabCounts();
        OnPropertyChanged(nameof(ShowFilteredEmptyState));
        MergeAllCommand.NotifyCanExecuteChanged();
    }
}
