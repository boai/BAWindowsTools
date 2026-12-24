using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Core.Settings;

namespace BAWindowsTools.Core.Tests;

public sealed class QuarantinePreferencesTests
{
    [Fact]
    public async Task Retention_defaults_to_30_days_when_unset()
    {
        var root = CreateTempDirectory();
        try
        {
            var preferences = CreatePreferences(root);
            Assert.Equal(30, await preferences.GetRetentionDaysAsync());
            Assert.Equal(QuarantinePreferences.DefaultRetentionDays, await preferences.GetRetentionDaysAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Retention_roundtrips_saved_value()
    {
        var root = CreateTempDirectory();
        try
        {
            var preferences = CreatePreferences(root);
            await preferences.SetRetentionDaysAsync(14);

            Assert.Equal(14, await CreatePreferences(root).GetRetentionDaysAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Retention_falls_back_to_default_for_out_of_range_stored_value()
    {
        var root = CreateTempDirectory();
        try
        {
            var settings = new JsonModuleSettings(Path.Combine(root, "settings.json"));
            await settings.SetAsync(QuarantinePreferences.RetentionDaysKey, 500);
            var preferences = new QuarantinePreferences(settings);

            Assert.Equal(30, await preferences.GetRetentionDaysAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Set_rejects_out_of_range_days()
    {
        var root = CreateTempDirectory();
        try
        {
            var preferences = CreatePreferences(root);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                async () => await preferences.SetRetentionDaysAsync(0));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                async () => await preferences.SetRetentionDaysAsync(366));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Retention_options_are_7_14_30_60_90()
    {
        Assert.Equal(new[] { 7, 14, 30, 60, 90 }, QuarantinePreferences.RetentionDayOptions);
    }

    [Fact]
    public void Retention_options_cannot_be_mutated_through_cast()
    {
        var options = QuarantinePreferences.RetentionDayOptions;

        Assert.IsNotType<int[]>(options);
        Assert.IsNotType<List<int>>(options);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(365)]
    public async Task Retention_accepts_boundary_values(int days)
    {
        var root = CreateTempDirectory();
        try
        {
            var preferences = CreatePreferences(root);
            await preferences.SetRetentionDaysAsync(days);

            Assert.Equal(days, await CreatePreferences(root).GetRetentionDaysAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Retention_falls_back_to_default_for_zero_stored_value()
    {
        var root = CreateTempDirectory();
        try
        {
            var settings = new JsonModuleSettings(Path.Combine(root, "settings.json"));
            await settings.SetAsync(QuarantinePreferences.RetentionDaysKey, 0);
            var preferences = new QuarantinePreferences(settings);

            Assert.Equal(30, await preferences.GetRetentionDaysAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Constructor_rejects_null_settings()
    {
        Assert.Throws<ArgumentNullException>(() => new QuarantinePreferences(null!));
    }

    private static QuarantinePreferences CreatePreferences(string root)
    {
        return new QuarantinePreferences(new JsonModuleSettings(Path.Combine(root, "settings.json")));
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-quarantine-prefs-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
