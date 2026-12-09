using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class DiskPageViewModelTests
{
    [Fact]
    public async Task Load_volumes_and_scan_root()
    {
        var root = Node("/root", "/root", true, 1500,
        [
            Node("Windows", "/root/Windows", true, 1000),
            Node("pagefile.sys", "/root/pagefile.sys", false, 500)
        ]);

        var fake = new FakeDiskService
        {
            Volumes = [new DiskVolumeInfo("/", "/", 10000, 5000, "apfs", "Fixed")],
            Scans = new Dictionary<string, DiskScanResult>(StringComparer.Ordinal)
            {
                ["/"] = new DiskScanResult(root, 2, 2, TimeSpan.Zero)
            }
        };
        var viewModel = new DiskPageViewModel(fake);

        await viewModel.LoadVolumesCommand.ExecuteAsync(null);
        await viewModel.ScanCommand.ExecuteAsync(null);

        Assert.Single(viewModel.Volumes);
        Assert.Equal(2, viewModel.CurrentChildren.Count);
        Assert.Equal(2, viewModel.TreemapNodes.Count);
        Assert.Contains("KB", viewModel.SummaryText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_directory_and_go_up()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), "bawt-disk-tests", "root");
        var subPath = Path.Combine(rootPath, "Sub");
        var sub = Node(subPath, subPath, true, 100,
        [
            Node("file.bin", Path.Combine(subPath, "file.bin"), false, 100)
        ]);
        var root = Node(rootPath, rootPath, true, 100, [sub]);

        var fake = new FakeDiskService
        {
            Volumes = [new DiskVolumeInfo("/", rootPath, 10000, 5000, "apfs", "Fixed")],
            Scans = new Dictionary<string, DiskScanResult>(StringComparer.Ordinal)
            {
                [rootPath] = new DiskScanResult(root, 1, 2, TimeSpan.Zero),
                [subPath] = new DiskScanResult(sub, 1, 1, TimeSpan.Zero)
            }
        };
        var viewModel = new DiskPageViewModel(fake);

        await viewModel.LoadVolumesCommand.ExecuteAsync(null);
        await viewModel.ScanCommand.ExecuteAsync(null);
        await viewModel.OpenNodeAsync(viewModel.CurrentChildren[0].Node);

        Assert.Equal(subPath, viewModel.CurrentPath);
        Assert.Single(viewModel.CurrentChildren);
        Assert.True(viewModel.CanGoUp);

        await viewModel.UpCommand.ExecuteAsync(null);

        Assert.Equal(rootPath, viewModel.CurrentPath);
        Assert.Single(viewModel.CurrentChildren);
    }

    private static DiskUsageNode Node(
        string name,
        string fullPath,
        bool isDirectory,
        long size,
        IReadOnlyList<DiskUsageNode>? children = null)
    {
        return new DiskUsageNode
        {
            Name = name,
            FullPath = fullPath,
            IsDirectory = isDirectory,
            SizeBytes = size,
            Children = children ?? []
        };
    }

    private sealed class FakeDiskService : IDiskUsageService
    {
        public IReadOnlyList<DiskVolumeInfo> Volumes { get; set; } = [];

        public Dictionary<string, DiskScanResult> Scans { get; set; } = new(StringComparer.Ordinal);

        public ValueTask<IReadOnlyList<DiskVolumeInfo>> GetVolumesAsync(
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Volumes);

        public ValueTask<DiskScanResult> ScanAsync(
            string rootPath,
            IProgress<DiskScanProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            return Scans.TryGetValue(rootPath, out var result)
                ? ValueTask.FromResult(result)
                : throw new DirectoryNotFoundException(rootPath);
        }
    }
}
