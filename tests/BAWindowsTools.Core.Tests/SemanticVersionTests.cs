using BAWindowsTools.Core.Updates;

namespace BAWindowsTools.Core.Tests;

public sealed class SemanticVersionTests
{
    [Theory]
    [InlineData("v1.2.3", 1, 2, 3, null, null)]
    [InlineData("V1.2.3", 1, 2, 3, null, null)]
    [InlineData("1.2", 1, 2, 0, null, null)]
    [InlineData("1", 1, 0, 0, null, null)]
    [InlineData("1.0.0-beta.2", 1, 0, 0, "beta.2", null)]
    [InlineData("1.0.0+sha.abc123", 1, 0, 0, null, "sha.abc123")]
    [InlineData("1.0.0-rc.1+build.5", 1, 0, 0, "rc.1", "build.5")]
    public void Parses_valid_versions(
        string value,
        int major,
        int minor,
        int patch,
        string? prerelease,
        string? metadata)
    {
        Assert.True(SemanticVersion.TryParse(value, out var version));

        Assert.NotNull(version);
        Assert.Equal(major, version.Major);
        Assert.Equal(minor, version.Minor);
        Assert.Equal(patch, version.Patch);
        Assert.Equal(prerelease, version.Prerelease);
        Assert.Equal(metadata, version.Metadata);
        Assert.Equal(prerelease is not null, version.IsPrerelease);
    }

    [Fact]
    public void Orders_prereleases_before_stable_release()
    {
        string[] ordered =
        [
            "1.0.0-alpha",
            "1.0.0-alpha.1",
            "1.0.0-alpha.beta",
            "1.0.0-beta",
            "1.0.0-rc.1",
            "1.0.0"
        ];

        for (var index = 0; index < ordered.Length - 1; index++)
        {
            var left = SemanticVersion.Parse(ordered[index]);
            var right = SemanticVersion.Parse(ordered[index + 1]);

            Assert.True(left < right, $"{left} 应小于 {right}");
            Assert.True(right > left, $"{right} 应大于 {left}");
            Assert.True(left.CompareTo(right) < 0);
        }

        var sorted = ordered
            .Select(SemanticVersion.Parse)
            .OrderBy(version => version)
            .Select(version => version.ToString())
            .ToArray();

        Assert.Equal(ordered, sorted);
    }

    [Fact]
    public void Compares_versions_by_numeric_segments()
    {
        Assert.True(SemanticVersion.Parse("0.9.9") < SemanticVersion.Parse("1.0.0"));
        Assert.True(SemanticVersion.Parse("1.0.0") < SemanticVersion.Parse("1.0.1"));
        Assert.True(SemanticVersion.Parse("1.2.0") < SemanticVersion.Parse("2.0.0"));
    }

    [Fact]
    public void Equality_ignores_metadata()
    {
        var left = SemanticVersion.Parse("1.2.3+alpha");
        var right = SemanticVersion.Parse("1.2.3+beta");

        Assert.Equal(left, right);
        Assert.True(left == right);
        Assert.False(left != right);
        Assert.Equal(left.GetHashCode(), right.GetHashCode());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1.2.3.4")]
    [InlineData("1.0.0-")]
    [InlineData("1.0.0+")]
    [InlineData("1.0.0-beta..1")]
    [InlineData("-1.0.0")]
    [InlineData("01.0.0")]
    [InlineData("1.0.0-01")]
    [InlineData("1.0.0-alpha.01")]
    public void Rejects_invalid_versions(string value)
    {
        Assert.False(SemanticVersion.TryParse(value, out var version));
        Assert.Null(version);
        Assert.Throws<FormatException>(() => SemanticVersion.Parse(value));
    }

    [Fact]
    public void ToString_round_trips_all_components()
    {
        var version = SemanticVersion.Parse("1.2.3-beta.1+sha.abc");

        Assert.Equal("1.2.3-beta.1+sha.abc", version.ToString());
        Assert.Equal("1.2.3", SemanticVersion.Parse("1.2.3").ToString());
        Assert.Equal("1.2.0", SemanticVersion.Parse("1.2").ToString());
    }
}
