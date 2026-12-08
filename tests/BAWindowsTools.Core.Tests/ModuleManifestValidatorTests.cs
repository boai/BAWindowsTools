using BAWindowsTools.Core.Modules;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Tests;

public sealed class ModuleManifestValidatorTests
{
    private static readonly Version HostSdkVersion = new(1, 0);

    [Fact]
    public void Valid_manifest_passes()
    {
        var errors = ModuleManifestValidator.Validate(
            ValidManifest(),
            ModuleChannel.Full,
            HostSdkVersion);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a reverse dns id")]
    public void Invalid_id_is_rejected(string id)
    {
        var errors = ModuleManifestValidator.Validate(
            ValidManifest(id: id),
            ModuleChannel.Full,
            HostSdkVersion);

        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Store_channel_rejects_non_store_safe_module()
    {
        var errors = ModuleManifestValidator.Validate(
            ValidManifest(storeSafe: false),
            ModuleChannel.Store,
            HostSdkVersion);

        Assert.Contains(errors, error => error.Contains("storeSafe", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Store_channel_rejects_elevation_permission()
    {
        var errors = ModuleManifestValidator.Validate(
            ValidManifest(permissions: [ModulePermissions.Elevation]),
            ModuleChannel.Store,
            HostSdkVersion);

        Assert.Contains(errors, error => error.Contains("elevation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Full_channel_allows_elevation_permission()
    {
        var errors = ModuleManifestValidator.Validate(
            ValidManifest(permissions: [ModulePermissions.Elevation]),
            ModuleChannel.Full,
            HostSdkVersion);

        Assert.Empty(errors);
    }

    [Fact]
    public void Incompatible_sdk_major_is_rejected()
    {
        var errors = ModuleManifestValidator.Validate(
            ValidManifest(sdkVersion: "2.0"),
            ModuleChannel.Full,
            HostSdkVersion);

        Assert.Contains(errors, error => error.Contains("SDK", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Undeclared_channel_is_rejected()
    {
        var errors = ModuleManifestValidator.Validate(
            ValidManifest(channels: [ModuleChannel.Full]),
            ModuleChannel.Store,
            HostSdkVersion);

        Assert.Contains(errors, error => error.Contains("channel", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Unknown_permission_is_rejected()
    {
        var errors = ModuleManifestValidator.Validate(
            ValidManifest(permissions: ["root.everything"]),
            ModuleChannel.Full,
            HostSdkVersion);

        Assert.Contains(errors, error => error.Contains("permission", StringComparison.OrdinalIgnoreCase));
    }

    private static ModuleManifest ValidManifest(
        string id = "com.bawindowstools.cleaner",
        bool storeSafe = true,
        IReadOnlyList<string>? permissions = null,
        IReadOnlyList<ModuleChannel>? channels = null,
        string sdkVersion = "1.0")
    {
        return new ModuleManifest
        {
            Id = id,
            Name = "清理",
            Version = "1.0.0",
            SdkVersion = sdkVersion,
            EntryAssembly = "BAWindowsTools.Modules.Cleaner.dll",
            EntryType = "BAWindowsTools.Modules.Cleaner.CleanerModule",
            Capabilities = [ModuleCapabilities.NavigationPage],
            Permissions = permissions ?? [],
            StoreSafe = storeSafe,
            Channels = channels ?? [ModuleChannel.Full, ModuleChannel.Store]
        };
    }
}
