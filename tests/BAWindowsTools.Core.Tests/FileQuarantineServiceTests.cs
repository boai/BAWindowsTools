using System.Text.Json;

using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Sdk;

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

            var exception = await Assert.ThrowsAsync<QuarantineRestoreConflictException>(
                async () => await service.RestoreAsync(item.Id));
            Assert.IsAssignableFrom<IOException>(exception);
            Assert.Equal("new file", await File.ReadAllTextAsync(sourcePath));
            Assert.Single(await service.ListAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Restore_with_rename_restores_original_path_when_free()
    {
        var root = CreateTempDirectory();
        try
        {
            var (service, item, sourcePath) = await CreateQuarantinedAsync(root);

            var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

            Assert.Equal(sourcePath, restoredPath);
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
    public async Task Restore_with_rename_uses_numbered_suffix_on_conflict()
    {
        var root = CreateTempDirectory();
        try
        {
            var (service, item, sourcePath) = await CreateQuarantinedAsync(root);
            await File.WriteAllTextAsync(sourcePath, "new file");

            var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

            Assert.Equal(Path.Combine(root, "example (1).txt"), restoredPath);
            Assert.Equal("restore me", await File.ReadAllTextAsync(restoredPath));
            Assert.Equal("new file", await File.ReadAllTextAsync(sourcePath));
            Assert.Empty(await service.ListAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Restore_with_rename_increments_suffix_until_available()
    {
        var root = CreateTempDirectory();
        try
        {
            var (service, item, sourcePath) = await CreateQuarantinedAsync(root);
            await File.WriteAllTextAsync(sourcePath, "a");
            await File.WriteAllTextAsync(Path.Combine(root, "example (1).txt"), "b");

            var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

            Assert.Equal(Path.Combine(root, "example (2).txt"), restoredPath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("README", "README (1)")]
    [InlineData("archive.tar.gz", "archive.tar (1).gz")]
    public async Task Restore_with_rename_preserves_name_and_last_extension(string fileName, string expectedName)
    {
        var root = CreateTempDirectory();
        try
        {
            var (service, item, sourcePath) = await CreateQuarantinedAsync(root, fileName);
            await File.WriteAllTextAsync(sourcePath, "occupied");

            var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

            Assert.Equal(Path.Combine(root, expectedName), restoredPath);
            Assert.Equal("restore me", await File.ReadAllTextAsync(restoredPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Restore_with_rename_treats_existing_directory_as_conflict()
    {
        var root = CreateTempDirectory();
        try
        {
            var (service, item, sourcePath) = await CreateQuarantinedAsync(root);
            Directory.CreateDirectory(sourcePath);

            var restoredPath = await service.RestoreAsync(item.Id, QuarantineRestoreMode.Rename);

            Assert.Equal(Path.Combine(root, "example (1).txt"), restoredPath);
            Assert.True(File.Exists(restoredPath));
            Assert.True(Directory.Exists(sourcePath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Delete_removes_item_directory_and_returns_true()
    {
        var root = CreateTempDirectory();
        try
        {
            var (service, item, _) = await CreateQuarantinedAsync(root);

            Assert.True(await service.DeleteAsync(item.Id));
            Assert.False(File.Exists(item.QuarantinedPath));
            Assert.False(Directory.Exists(Path.GetDirectoryName(item.QuarantinedPath)!));
            Assert.Empty(await service.ListAsync());
            Assert.False(await service.DeleteAsync(item.Id));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Purge_with_max_cutoff_removes_all_items()
    {
        var root = CreateTempDirectory();
        try
        {
            var (service, item, _) = await CreateQuarantinedAsync(root);

            var purged = await service.PurgeAsync(DateTimeOffset.MaxValue);

            Assert.Equal(1, purged);
            Assert.Empty(await service.ListAsync());
            Assert.False(Directory.Exists(Path.GetDirectoryName(item.QuarantinedPath)!));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Purge_with_max_cutoff_removes_three_items()
    {
        var root = CreateTempDirectory();
        try
        {
            var quarantineRoot = Path.Combine(root, "quarantine");
            var service = new FileQuarantineService(quarantineRoot);
            var items = new List<QuarantineItem>();
            foreach (var fileName in new[] { "one.txt", "two.txt", "three.txt" })
            {
                var sourcePath = Path.Combine(root, fileName);
                await File.WriteAllTextAsync(sourcePath, "payload");
                items.Add(await service.QuarantineAsync(sourcePath, "com.bawindowstools.cleaner"));
            }

            var purged = await service.PurgeAsync(DateTimeOffset.MaxValue);

            Assert.Equal(3, purged);
            Assert.Empty(await service.ListAsync());
            foreach (var item in items)
            {
                Assert.False(Directory.Exists(Path.GetDirectoryName(item.QuarantinedPath)!));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Purge_does_not_follow_manifest_path_outside_quarantine_root()
    {
        var root = CreateTempDirectory();
        try
        {
            var (service, item, _) = await CreateQuarantinedAsync(root);
            var victimPath = Path.Combine(root, "victim.txt");
            await File.WriteAllTextAsync(victimPath, "do not delete");

            var manifestPath = Path.Combine(Path.GetDirectoryName(item.QuarantinedPath)!, "manifest.json");
            var stored = JsonSerializer.Deserialize<QuarantineItem>(await File.ReadAllTextAsync(manifestPath))!;
            await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(stored with { QuarantinedPath = victimPath }));

            var purged = await service.PurgeAsync(DateTimeOffset.MaxValue);

            Assert.Equal(1, purged);
            Assert.True(File.Exists(victimPath));
            Assert.False(Directory.Exists(Path.GetDirectoryName(item.QuarantinedPath)!));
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

    private static async Task<(FileQuarantineService Service, QuarantineItem Item, string SourcePath)> CreateQuarantinedAsync(
        string root,
        string fileName = "example.txt")
    {
        var sourcePath = Path.Combine(root, fileName);
        await File.WriteAllTextAsync(sourcePath, "restore me");
        var service = new FileQuarantineService(Path.Combine(root, "quarantine"));
        var item = await service.QuarantineAsync(sourcePath, "com.bawindowstools.cleaner");
        return (service, item, sourcePath);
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
