using BAWindowsTools.Core.Settings;

namespace BAWindowsTools.Core.Tests;

public sealed class JsonModuleSettingsTests
{
    [Fact]
    public async Task Set_get_round_trip()
    {
        var directory = CreateTempDirectory();
        try
        {
            var settings = new JsonModuleSettings(Path.Combine(directory, "settings.json"));

            await settings.SetAsync("theme", "dark");

            Assert.Equal("dark", await settings.GetAsync<string>("theme"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Settings_persist_after_reload()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            var settings = new JsonModuleSettings(path);
            await settings.SetAsync("lastScan", 42);

            var reloaded = new JsonModuleSettings(path);

            Assert.Equal(42, await reloaded.GetAsync<int>("lastScan"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_key_returns_default()
    {
        var directory = CreateTempDirectory();
        try
        {
            var settings = new JsonModuleSettings(Path.Combine(directory, "settings.json"));

            Assert.Equal(0, await settings.GetAsync<int>("missing"));
            Assert.Null(await settings.GetAsync<string>("missing"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Overwrite_replaces_value()
    {
        var directory = CreateTempDirectory();
        try
        {
            var settings = new JsonModuleSettings(Path.Combine(directory, "settings.json"));

            await settings.SetAsync("count", 1);
            await settings.SetAsync("count", 2);

            Assert.Equal(2, await settings.GetAsync<int>("count"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-settings-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
