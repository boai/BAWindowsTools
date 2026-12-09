using System.Collections.ObjectModel;

using BAWindowsTools.Modules.Files;
using BAWindowsTools.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BAWindowsTools.App.ViewModels;

public sealed class DuplicateFileEntryViewModel
{
    public DuplicateFileEntryViewModel(DuplicateFileEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Entry = entry;
    }

    public DuplicateFileEntry Entry { get; }

    public string Path => Entry.Path;

    public string ScoreText => $"评分 {Entry.Score:0.#}";

    public string SizeText => ByteFormatter.Format(Entry.SizeBytes);

    public bool IsRecommended => Entry.IsRecommended;

    public string? RecommendationReason => Entry.RecommendationReason;
}

public sealed class FileDuplicateGroupViewModel
{
    public FileDuplicateGroupViewModel(
        FileDuplicateGroup group,
        Func<FileDuplicateGroupViewModel, Task> mergeAsync)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(mergeAsync);
        Group = group;

        Files = group.Files
            .OrderByDescending(file => file.IsRecommended)
            .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .Select(file => new DuplicateFileEntryViewModel(file))
            .ToArray();

        MergeCommand = new AsyncRelayCommand(() => mergeAsync(this));
    }

    public FileDuplicateGroup Group { get; }

    public IReadOnlyList<DuplicateFileEntryViewModel> Files { get; }

    public IAsyncRelayCommand MergeCommand { get; }

    public string KindText => Group.Kind == FileDuplicateKind.Exact ? "完全重复" : "相似图片";

    public string FileCountText => $"{Group.Files.Count} 个文件";

    public string SizeText => ByteFormatter.Format(Group.TotalBytes);

    public string ReclaimableText => $"可回收 {ByteFormatter.Format(Group.ReclaimableBytes)}";

    public string RecommendedPath => Group.Recommended.Path;

    public string? Note => Group.Note;
}

public partial class FilesPageViewModel : ObservableObject
{
    private readonly IFileDedupService _service;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusText = "点击扫描，查找重复文件与相似图片。";

    [ObservableProperty]
    private string summaryText = "尚未扫描";

    public FilesPageViewModel(IFileDedupService service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsBusy);
        MergeAllCommand = new AsyncRelayCommand(MergeAllAsync, () => !IsBusy && Groups.Count > 0);
    }

    public ObservableCollection<FileDuplicateGroupViewModel> Groups { get; } = [];

    public IAsyncRelayCommand ScanCommand { get; }

    public IAsyncRelayCommand MergeAllCommand { get; }

    partial void OnIsBusyChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        MergeAllCommand.NotifyCanExecuteChanged();
    }

    private async Task ScanAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusText = "正在扫描文件…";
        Groups.Clear();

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
                Groups.Add(new FileDuplicateGroupViewModel(group, MergeGroupAsync));
            }

            UpdateSummary();
            StatusText = result.Groups.Count == 0
                ? "没有找到可合并的重复文件。"
                : "扫描完成。可以一键合并全部，或按组合并。";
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

        try
        {
            var groups = Groups.Select(group => group.Group).ToArray();
            var result = await _service.MergeAsync(groups);
            Groups.Clear();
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

        try
        {
            var result = await _service.MergeAsync([group.Group]);
            Groups.Remove(group);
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
        SummaryText = Groups.Count == 0
            ? "没有剩余的重复组"
            : $"{Groups.Count} 组 · 可回收 {ByteFormatter.Format(Groups.Sum(group => group.Group.ReclaimableBytes))}";
    }

    private static string BuildMergeStatus(FileMergeResult result)
    {
        return $"已合并 {result.MergedGroups} 组，隔离 {result.QuarantinedFiles} 个文件 · {ByteFormatter.Format(result.QuarantinedBytes)}";
    }
}
