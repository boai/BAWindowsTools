using System.Collections.ObjectModel;

using Avalonia.Media;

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
        Func<DuplicateFileEntryViewModel, Task> openPreviewAsync)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Entry = entry;
        _openPreviewAsync = openPreviewAsync ?? throw new ArgumentNullException(nameof(openPreviewAsync));
        OpenPreviewCommand = new RelayCommand(() => _ = _openPreviewAsync(this));
        ExtensionText = System.IO.Path.GetExtension(entry.Path).TrimStart('.').ToUpperInvariant();
        if (ExtensionText.Length == 0)
        {
            ExtensionText = "FILE";
        }
    }

    public DuplicateFileEntry Entry { get; }

    public string Path => Entry.Path;

    public string FileName => System.IO.Path.GetFileName(Path);

    public string ExtensionText { get; }

    public string ScoreText => $"评分 {Entry.Score:0.#}";

    public string SizeText => ByteFormatter.Format(Entry.SizeBytes);

    public bool IsRecommended => Entry.IsRecommended;

    public string? RecommendationReason => Entry.RecommendationReason;

    public IRelayCommand OpenPreviewCommand { get; }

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
                _ => "文档"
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

    partial void OnTextSnippetChanged(string? value)
    {
        OnPropertyChanged(nameof(HasTextSnippet));
        OnPropertyChanged(nameof(ShowPlaceholderLines));
    }
}

public sealed class FileDuplicateGroupViewModel : IDisposable
{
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
            .Select(file => new DuplicateFileEntryViewModel(file, openPreviewAsync))
            .ToArray();

        MergeCommand = new AsyncRelayCommand(() => mergeAsync(this));
    }

    public FileDuplicateGroup Group { get; }

    public IReadOnlyList<DuplicateFileEntryViewModel> Files { get; }

    public IAsyncRelayCommand MergeCommand { get; }

    public string KindText => Group.Kind == FileDuplicateKind.Exact ? "完全重复" : "相似图片";

    public bool IsExact => Group.Kind == FileDuplicateKind.Exact;

    public string FileCountText => $"{Group.Files.Count} 个文件";

    public string SizeText => ByteFormatter.Format(Group.TotalBytes);

    public string ReclaimableText => $"可回收 {ByteFormatter.Format(Group.ReclaimableBytes)}";

    public string RecommendedPath => Group.Recommended.Path;

    public string? Note => Group.Note;

    public void Dispose()
    {
        foreach (var file in Files)
        {
            file.Dispose();
        }
    }
}

public partial class FilesPageViewModel : ObservableObject, IDisposable
{
    private readonly IFileDedupService _service;
    private readonly IPreviewService? _previewService;

    private CancellationTokenSource? _previewCancellation;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusText = "点击扫描，查找重复文件与相似图片。";

    [ObservableProperty]
    private string summaryText = "尚未扫描";

    [ObservableProperty]
    private bool hasGroups;

    [ObservableProperty]
    private DuplicateFileEntryViewModel? previewEntry;

    public FilesPageViewModel(IFileDedupService service, IPreviewService? previewService = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _previewService = previewService;
        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsBusy);
        MergeAllCommand = new AsyncRelayCommand(MergeAllAsync, () => !IsBusy && Groups.Count > 0);
        ClosePreviewCommand = new RelayCommand(() => PreviewEntry = null);
    }

    public ObservableCollection<FileDuplicateGroupViewModel> Groups { get; } = [];

    public IAsyncRelayCommand ScanCommand { get; }

    public IAsyncRelayCommand MergeAllCommand { get; }

    public IRelayCommand ClosePreviewCommand { get; }

    public bool ShowEmptyState => !IsBusy && !HasGroups;

    public bool IsPreviewOpen => PreviewEntry is not null;

    partial void OnIsBusyChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        MergeAllCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    partial void OnHasGroupsChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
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
        StatusText = "正在扫描文件…";
        _previewCancellation?.Cancel();
        _previewCancellation = new CancellationTokenSource();
        ClearGroups();
        HasGroups = false;

        try
        {
            var progress = new Progress<FileScanProgress>(update => StatusText = update.Message);
            var result = await _service.ScanAsync(
                new FileScanOptions
                {
                    Roots = UserFileRoots.GetDefault(),
                    IncludeSimilarImages = true
                },
                progress);

            foreach (var group in result.Groups)
            {
                Groups.Add(new FileDuplicateGroupViewModel(group, MergeGroupAsync, OpenPreviewAsync));
            }

            UpdateSummary();
            StatusText = result.Groups.Count == 0
                ? "没有找到可合并的重复文件。"
                : "扫描完成。可以一键合并全部，或按组合并。";

            _ = LoadPreviewsAsync(_previewCancellation.Token);
        }
        catch (Exception exception)
        {
            StatusText = $"扫描失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
            MergeAllCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task MergeAllAsync()
    {
        if (IsBusy || Groups.Count == 0)
        {
            return;
        }

        IsBusy = true;
        StatusText = "正在合并…";
        PreviewEntry = null;

        try
        {
            var groups = Groups.Select(group => group.Group).ToArray();
            var result = await _service.MergeAsync(groups);
            ClearGroups();
            UpdateSummary();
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
        StatusText = "正在合并…";
        PreviewEntry = null;

        try
        {
            var result = await _service.MergeAsync([group.Group]);
            Groups.Remove(group);
            group.Dispose();
            UpdateSummary();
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

    private static string BuildMergeStatus(FileMergeResult result)
    {
        return $"已合并 {result.MergedGroups} 组，隔离 {result.QuarantinedFiles} 个文件 · {ByteFormatter.Format(result.QuarantinedBytes)}";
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

        const int maxAutomaticPreviews = 120;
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
    }
}
