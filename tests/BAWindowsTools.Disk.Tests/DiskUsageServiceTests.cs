using BAWindowsTools.Modules.Disk;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Disk.Tests;

public sealed class DiskUsageServiceTests
{
    [Fact]
    public async Task Scan_aggregates_directory_sizes()
    {
        var root = CreateTempDirectory();
        try
        {
            WriteFile(root, "a.txt", 10);
            WriteFile(root, "Sub/b.bin", 20);
            WriteFile(root, "Sub/Deep/c.bin", 30);

            var service = new DiskUsageService(new StubPlatform(), new StubLogger());
            var result = await service.ScanAsync(root);

            Assert.Equal(60, result.Root.SizeBytes);
            Assert.Equal(3, result.FilesScanned);
            Assert.True(result.DirectoriesScanned >= 3);

            var sub = Assert.Single(result.Root.Children, child => child.Name == "Sub");
            Assert.Equal(50, sub.SizeBytes);
            Assert.True(sub.IsDirectory);

            var file = Assert.Single(result.Root.Children, child => child.Name == "a.txt");
            Assert.Equal(10, file.SizeBytes);
            Assert.False(file.IsDirectory);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Scan_missing_directory_throws()
    {
        var service = new DiskUsageService(new StubPlatform(), new StubLogger());

        await Assert.ThrowsAsync<DirectoryNotFoundException>(
            async () => await service.ScanAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
    }

    private static string WriteFile(string root, string relativePath, int bytes)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-disk-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private sealed class StubPlatform : IPlatformInfo
    {
        public string OsDescription => "test platform";

        public Version OsVersion => new(10, 0, 22621);

        public bool IsWindows => false;
    }

    private sealed class StubLogger : IModuleLogger
    {
        public void Info(string message)
        {
        }

        public void Warn(string message)
        {
        }

        public void Error(string message, Exception? exception = null)
        {
        }
    }
}
