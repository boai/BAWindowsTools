using BAWindowsTools.App.Icons;
using BAWindowsTools.App.Services;
using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Modules.Files;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class FilesPageViewModelTests
{
    [Fact]
    public void Category_tabs_expose_vector_icons()
    {
        var viewModel = new FilesPageViewModel(new FakeFileDedupService());

        Assert.Equal(AppIcon.Grid, viewModel.CategoryTabs[0].Icon);
        Assert.Equal(AppIcon.Image, viewModel.CategoryTabs[1].Icon);
    }

    [Fact]
    public async Task Scan_populates_groups_and_summary()
    {
        var fake = new FakeFileDedupService
        {
            ScanResult = new FileScanResult(
                [CreateGroup("a"), CreateGroup("b")],
                4,
                2,
                0,
                2048)
        };
        var viewModel = new FilesPageViewModel(fake);

        await viewModel.ScanCommand.ExecuteAsync(null);

        Assert.Equal(2, viewModel.Groups.Count);
        Assert.Equal("完全重复", viewModel.Groups[0].KindText);
        Assert.EndsWith("file0.bin", viewModel.Groups[0].RecommendedPath, StringComparison.Ordinal);
        Assert.Contains("2", viewModel.SummaryText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Merge_all_merges_every_group_and_clears_list()
    {
        var fake = new FakeFileDedupService
        {
            ScanResult = new FileScanResult([CreateGroup("a"), CreateGroup("b")], 4, 2, 0, 2048)
        };
        var viewModel = new FilesPageViewModel(fake);
        await viewModel.ScanCommand.ExecuteAsync(null);

        await viewModel.MergeAllCommand.ExecuteAsync(null);

        Assert.Equal(2, fake.MergedGroups.Count);
        Assert.Empty(viewModel.Groups);
        Assert.Contains("合并", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Merge_group_only_merges_that_group()
    {
        var fake = new FakeFileDedupService
        {
            ScanResult = new FileScanResult([CreateGroup("a"), CreateGroup("b")], 4, 2, 0, 2048)
        };
        var viewModel = new FilesPageViewModel(fake);
        await viewModel.ScanCommand.ExecuteAsync(null);

        await viewModel.Groups[0].MergeCommand.ExecuteAsync(null);

        var merged = Assert.Single(fake.MergedGroups);
        Assert.Single(viewModel.Groups);
        Assert.Contains("合并", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Scan_loads_previews_and_overlay_opens_and_closes()
    {
        var fake = new FakeFileDedupService
        {
            ScanResult = new FileScanResult([CreateGroup("a")], 2, 1, 0, 2048)
        };
        var viewModel = new FilesPageViewModel(fake, new FakePreviewService());

        await viewModel.ScanCommand.ExecuteAsync(null);
        Assert.True(
            await WaitUntilAsync(() => viewModel.Groups[0].Files.All(file => file.HasTextSnippet)),
            "预览未在超时前加载");

        var entry = viewModel.Groups[0].Files[0];
        Assert.Equal("文档预览", entry.PreviewKindText);
        Assert.True(entry.HasTextSnippet);

        entry.OpenPreviewCommand.Execute(null);

        Assert.True(viewModel.IsPreviewOpen);
        Assert.Same(entry, viewModel.PreviewEntry);

        viewModel.ClosePreviewCommand.Execute(null);

        Assert.False(viewModel.IsPreviewOpen);
        Assert.Null(viewModel.PreviewEntry);
    }

    [Fact]
    public async Task Category_tabs_filter_groups_and_keep_counts()
    {
        var fake = new FakeFileDedupService
        {
            ScanResult = new FileScanResult(
                [
                    CreateGroup("img", ".jpg"),
                    CreateGroup("doc", ".pdf"),
                    CreateGroup("video", ".mp4"),
                    CreateGroup("audio", ".mp3")
                ],
                8,
                4,
                0,
                4096)
        };
        var viewModel = new FilesPageViewModel(fake);

        await viewModel.ScanCommand.ExecuteAsync(null);

        Assert.Equal(4, viewModel.CategoryTabs.Single(tab => tab.Category is null).Count);
        Assert.Equal(1, viewModel.CategoryTabs.Single(tab => tab.Category == FileCategory.Image).Count);
        Assert.Equal(1, viewModel.CategoryTabs.Single(tab => tab.Category == FileCategory.Document).Count);
        Assert.Equal(1, viewModel.CategoryTabs.Single(tab => tab.Category == FileCategory.Video).Count);
        Assert.Equal(1, viewModel.CategoryTabs.Single(tab => tab.Category == FileCategory.Audio).Count);

        viewModel.SelectedCategoryTab = viewModel.CategoryTabs
            .Single(tab => tab.Category == FileCategory.Image);

        var imageGroup = Assert.Single(viewModel.FilteredGroups);
        Assert.Equal(FileCategory.Image, imageGroup.Category);

        viewModel.SelectedCategoryTab = viewModel.CategoryTabs.Single(tab => tab.Category == FileCategory.Video);
        Assert.Equal(FileCategory.Video, Assert.Single(viewModel.FilteredGroups).Category);

        viewModel.ShowAllCommand.Execute(null);
        Assert.Equal(4, viewModel.FilteredGroups.Count);
    }

    [Fact]
    public async Task Selected_keep_is_used_when_merging_group()
    {
        var fake = new FakeFileDedupService
        {
            ScanResult = new FileScanResult([CreateGroup("a")], 2, 1, 0, 2048)
        };
        var viewModel = new FilesPageViewModel(fake);
        await viewModel.ScanCommand.ExecuteAsync(null);

        var group = viewModel.Groups[0];
        var groupId = group.Group.Id;
        var keepPath = group.Files[1].Path;

        Assert.True(group.Files[0].IsKeepSelected);
        Assert.False(group.IsKeepCustom);

        group.Files[1].SelectKeepCommand.Execute(null);

        Assert.Equal(keepPath, group.SelectedKeepPath);
        Assert.True(group.IsKeepCustom);
        Assert.False(group.Files[0].IsKeepSelected);
        Assert.True(group.Files[1].IsKeepSelected);
        Assert.Contains("file1.bin", group.SelectedKeepText, StringComparison.Ordinal);

        await group.MergeCommand.ExecuteAsync(null);

        Assert.NotNull(fake.LastKeepers);
        Assert.Equal(keepPath, fake.LastKeepers![groupId]);
        Assert.Empty(viewModel.Groups);
    }

    [Fact]
    public async Task Merge_all_only_merges_selected_category()
    {
        var fake = new FakeFileDedupService
        {
            ScanResult = new FileScanResult(
                [CreateGroup("img", ".jpg"), CreateGroup("doc", ".pdf")],
                4,
                2,
                0,
                2048)
        };
        var viewModel = new FilesPageViewModel(fake);
        await viewModel.ScanCommand.ExecuteAsync(null);

        viewModel.SelectedCategoryTab = viewModel.CategoryTabs
            .Single(tab => tab.Category == FileCategory.Image);
        await viewModel.MergeAllCommand.ExecuteAsync(null);

        var merged = Assert.Single(fake.MergedGroups);
        Assert.Equal(".jpg", Path.GetExtension(merged.Recommended.Path));
        Assert.Single(viewModel.Groups);
        Assert.Equal(FileCategory.Document, viewModel.Groups[0].Category);
        Assert.Equal(0, viewModel.CategoryTabs.Single(tab => tab.Category == FileCategory.Image).Count);
        Assert.Equal(1, viewModel.CategoryTabs.Single(tab => tab.Category == FileCategory.Document).Count);
    }

    [Fact]
    public async Task Filtered_empty_state_shows_and_can_return_to_all()
    {
        var fake = new FakeFileDedupService
        {
            ScanResult = new FileScanResult([CreateGroup("doc", ".pdf")], 2, 1, 0, 2048)
        };
        var viewModel = new FilesPageViewModel(fake);
        await viewModel.ScanCommand.ExecuteAsync(null);

        viewModel.SelectedCategoryTab = viewModel.CategoryTabs
            .Single(tab => tab.Category == FileCategory.Video);

        Assert.True(viewModel.ShowFilteredEmptyState);
        Assert.Empty(viewModel.FilteredGroups);

        viewModel.ShowAllCommand.Execute(null);

        Assert.False(viewModel.ShowFilteredEmptyState);
        Assert.Single(viewModel.FilteredGroups);
    }

    [Fact]
    public async Task Select_folder_sets_scan_scope_and_scan_uses_it()
    {
        var scanRoot = Path.Combine(Path.GetTempPath(), "bawt-scan-scope");
        var fake = new FakeFileDedupService();
        var picker = new FakeFolderPicker { NextFolder = scanRoot };
        var viewModel = new FilesPageViewModel(fake, previewService: null, folderPicker: picker);

        await viewModel.SelectFolderCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsUsingCustomRoot);
        Assert.Equal(scanRoot, viewModel.ScanRootText);
        Assert.True(viewModel.ResetScanRootCommand.CanExecute(null));

        await viewModel.ScanCommand.ExecuteAsync(null);

        var options = Assert.IsType<FileScanOptions>(fake.LastScanOptions);
        Assert.Equal([scanRoot], options.Roots);
    }

    [Fact]
    public async Task Reset_scan_scope_restores_default_roots()
    {
        var fake = new FakeFileDedupService();
        var picker = new FakeFolderPicker { NextFolder = Path.Combine(Path.GetTempPath(), "custom") };
        var viewModel = new FilesPageViewModel(fake, previewService: null, folderPicker: picker);
        await viewModel.SelectFolderCommand.ExecuteAsync(null);

        viewModel.ResetScanRootCommand.Execute(null);

        Assert.False(viewModel.IsUsingCustomRoot);
        Assert.StartsWith("默认位置", viewModel.ScanRootText, StringComparison.Ordinal);

        await viewModel.ScanCommand.ExecuteAsync(null);

        var options = Assert.IsType<FileScanOptions>(fake.LastScanOptions);
        Assert.Equal(UserFileRoots.GetDefault(), options.Roots);
    }

    [Fact]
    public async Task Folder_picker_cancel_keeps_default_scope()
    {
        var fake = new FakeFileDedupService();
        var picker = new FakeFolderPicker { NextFolder = null };
        var viewModel = new FilesPageViewModel(fake, previewService: null, folderPicker: picker);

        await viewModel.SelectFolderCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsUsingCustomRoot);
        Assert.False(viewModel.ResetScanRootCommand.CanExecute(null));
    }

    [Fact]
    public async Task Scan_shows_busy_state_and_supports_cancellation()
    {
        var viewModel = new FilesPageViewModel(new SlowScanService());

        var execution = viewModel.ScanCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsBusy);
        Assert.True(viewModel.IsScanning);
        Assert.True(viewModel.CancelScanCommand.CanExecute(null));

        viewModel.CancelScanCommand.Execute(null);
        await execution;

        Assert.False(viewModel.IsBusy);
        Assert.False(viewModel.IsScanning);
        Assert.False(viewModel.CancelScanCommand.CanExecute(null));
        Assert.Equal("已取消扫描。", viewModel.StatusText);
    }

    [Fact]
    public async Task Preview_load_is_single_flight()
    {
        var entry = new DuplicateFileEntry { Path = @"C:\Test\single.txt" };
        using var viewModel = new DuplicateFileEntryViewModel(entry, _ => Task.CompletedTask);
        var service = new GatedPreviewService();

        var first = viewModel.LoadPreviewAsync(service, CancellationToken.None);
        var second = viewModel.LoadPreviewAsync(service, CancellationToken.None);
        service.Complete();
        await Task.WhenAll(first, second);

        Assert.Equal(1, service.CallCount);
        Assert.True(viewModel.HasTextSnippet);
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        return condition();
    }

    private static FileDuplicateGroup CreateGroup(string id, string extension = ".bin")
    {
        var files = new[]
        {
            new DuplicateFileEntry
            {
                Path = $@"C:\Test\{id}\file0{extension}",
                SizeBytes = 1024,
                Score = 100,
                IsRecommended = true,
                RecommendationReason = "位置优先"
            },
            new DuplicateFileEntry
            {
                Path = $@"C:\Test\{id}\file1{extension}",
                SizeBytes = 1024,
                Score = 10,
                IsRecommended = false
            }
        };

        return new FileDuplicateGroup
        {
            Kind = FileDuplicateKind.Exact,
            Files = files
        };
    }

    private sealed class SlowScanService : IFileDedupService
    {
        public async ValueTask<FileScanResult> ScanAsync(
            FileScanOptions options,
            IProgress<FileScanProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new FileScanResult([], 0, 0, 0, 0);
        }

        public ValueTask<FileMergeResult> MergeAsync(
            IReadOnlyList<FileDuplicateGroup> groups,
            IReadOnlyDictionary<Guid, string>? keepers = null,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(new FileMergeResult(0, 0, 0, 0, []));
        }
    }

    private sealed class FakeFolderPicker : IFolderPicker
    {
        public string? NextFolder { get; set; }

        public Task<string?> PickFolderAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(NextFolder);
        }
    }

    private sealed class GatedPreviewService : IPreviewService
    {
        private readonly TaskCompletionSource<FilePreview> _gate =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int CallCount { get; private set; }

        public Task<FilePreview> LoadAsync(string path, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return _gate.Task;
        }

        public void Complete()
        {
            _gate.SetResult(new FilePreview(
                FilePreviewKind.TextDocument,
                "TXT",
                0,
                0,
                null,
                "预览文本"));
        }
    }

    private sealed class FakePreviewService : IPreviewService
    {
        public Task<FilePreview> LoadAsync(string path, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new FilePreview(
                FilePreviewKind.TextDocument,
                "BIN",
                0,
                0,
                null,
                "预览文本"));
        }
    }

    private sealed class FakeFileDedupService : IFileDedupService
    {
        public FileScanResult ScanResult { get; set; } = new([], 0, 0, 0, 0);

        public FileScanOptions? LastScanOptions { get; private set; }

        public List<FileDuplicateGroup> MergedGroups { get; } = [];

        public IReadOnlyDictionary<Guid, string>? LastKeepers { get; private set; }

        public ValueTask<FileScanResult> ScanAsync(
            FileScanOptions options,
            IProgress<FileScanProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            LastScanOptions = options;
            return ValueTask.FromResult(ScanResult);
        }

        public ValueTask<FileMergeResult> MergeAsync(
            IReadOnlyList<FileDuplicateGroup> groups,
            IReadOnlyDictionary<Guid, string>? keepers = null,
            CancellationToken cancellationToken = default)
        {
            MergedGroups.AddRange(groups);
            LastKeepers = keepers;
            return ValueTask.FromResult(new FileMergeResult(
                groups.Count,
                groups.Sum(group => group.Files.Count - 1),
                groups.Sum(group => group.ReclaimableBytes),
                0,
                []));
        }
    }
}
