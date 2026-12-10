using BAWindowsTools.App.Services;
using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class FilesPageViewModelTests
{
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

    private static FileDuplicateGroup CreateGroup(string id)
    {
        var files = new[]
        {
            new DuplicateFileEntry
            {
                Path = $@"C:\Test\{id}\file0.bin",
                SizeBytes = 1024,
                Score = 100,
                IsRecommended = true,
                RecommendationReason = "位置优先"
            },
            new DuplicateFileEntry
            {
                Path = $@"C:\Test\{id}\file1.bin",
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

        public List<FileDuplicateGroup> MergedGroups { get; } = [];

        public ValueTask<FileScanResult> ScanAsync(
            FileScanOptions options,
            IProgress<FileScanProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(ScanResult);

        public ValueTask<FileMergeResult> MergeAsync(
            IReadOnlyList<FileDuplicateGroup> groups,
            IReadOnlyDictionary<Guid, string>? keepers = null,
            CancellationToken cancellationToken = default)
        {
            MergedGroups.AddRange(groups);
            return ValueTask.FromResult(new FileMergeResult(
                groups.Count,
                groups.Sum(group => group.Files.Count - 1),
                groups.Sum(group => group.ReclaimableBytes),
                0,
                []));
        }
    }
}
