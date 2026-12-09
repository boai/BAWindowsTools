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
