using BAWindowsTools.Core.Quarantine;

namespace BAWindowsTools.Core.Tests;

public sealed class FileQuarantineServiceTests
{
    [Fact]
    public async Task Quarantine_moves_file_and_lists_metadata()
    {
        var root = CreateTempDirectory();
        try
        {
            var sourceDirectory = Path.Combine(root, "source");
            Directory.CreateDirectory(sourceDirectory);
            var sourcePath = Path.Combine(sourceDirectory, "example.txt");
            await File.WriteAllTextAsync(sourcePath, "hello quarantine");

            var service = new FileQuarantineService(Path.Combine(root, "quarantine"));
            var item = await service.QuarantineAsync(sourcePath, "com.bawindowstools.cleaner");

            Assert.False(File.Exists(sourcePath));
            Assert.True(File.Exists(item.QuarantinedPath));
            Assert.Equal("com.bawindowstools.cleaner", item.ModuleId);
            Assert.Equal(new FileInfo(item.QuarantinedPath).Length, item.SizeBytes);

            var items = await service.ListAsync();
            var stored = Assert.Single(items);
            Assert.Equal(item.Id, stored.Id);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Restore_returns_file_to_original_path()
    {
        var root = CreateTempDirectory();
        try
        {
            var sourcePath = Path.Combine(root, "example.txt");
            await File.WriteAllTextAsync(sourcePath, "restore me");

            var service = new FileQuarantineService(Path.Combine(root, "quarantine"));
            var item = await service.QuarantineAsync(sourcePath, "com.bawindowstools.cleaner");

            await service.RestoreAsync(item.Id);

            Assert.True(File.Exists(sourcePath));
            Assert.Equal("restore me", await File.ReadAllTextAsync(sourcePath));
            Assert.Empty(await service.ListAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Restore_fails_when_target_already_exists()
    {
        var root = CreateTempDirectory();
        try
        {
            var sourcePath = Path.Combine(root, "example.txt");
            await File.WriteAllTextAsync(sourcePath, "original");

            var service = new FileQuarantineService(Path.Combine(root, "quarantine"));
            var item = await service.QuarantineAsync(sourcePath, "com.bawindowstools.cleaner");
            await File.WriteAllTextAsync(sourcePath, "new file");

            await Assert.ThrowsAsync<IOException>(async () => await service.RestoreAsync(item.Id));
            Assert.Equal("new file", await File.ReadAllTextAsync(sourcePath));
            Assert.Single(await service.ListAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Purge_removes_items_older_than_cutoff()
    {
        var root = CreateTempDirectory();
        try
        {
            var sourcePath = Path.Combine(root, "example.txt");
            await File.WriteAllTextAsync(sourcePath, "old");

            var service = new FileQuarantineService(Path.Combine(root, "quarantine"));
            var item = await service.QuarantineAsync(sourcePath, "com.bawindowstools.cleaner");

            var purged = await service.PurgeAsync(DateTimeOffset.UtcNow.AddMinutes(1));

            Assert.Equal(1, purged);
            Assert.Empty(await service.ListAsync());
            Assert.False(File.Exists(item.QuarantinedPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Quarantine_rejects_missing_file()
    {
        var root = CreateTempDirectory();
        try
        {
            var service = new FileQuarantineService(Path.Combine(root, "quarantine"));

            await Assert.ThrowsAsync<FileNotFoundException>(
                async () => await service.QuarantineAsync(Path.Combine(root, "missing.txt"), "test.module"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-quarantine-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
