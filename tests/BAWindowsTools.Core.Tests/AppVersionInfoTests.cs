using System.Reflection;

using BAWindowsTools.Core.Updates;

namespace BAWindowsTools.Core.Tests;

public sealed class AppVersionInfoTests
{
    [Fact]
    public void Strips_source_revision_metadata_from_display_version()
    {
        var assembly = typeof(AppVersionInfo).Assembly;
        var informationalVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;

        Assert.False(string.IsNullOrWhiteSpace(informationalVersion));
        var parsed = SemanticVersion.Parse(informationalVersion);

        var version = AppVersionInfo.GetCurrentVersion(assembly);

        Assert.Equal(parsed.Major, version.Major);
        Assert.Equal(parsed.Minor, version.Minor);
        Assert.Equal(parsed.Patch, version.Patch);
        Assert.Equal(parsed.Prerelease, version.Prerelease);
        Assert.Null(version.Metadata);
        Assert.DoesNotContain('+', version.ToString());
    }
}
