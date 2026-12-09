namespace BAWindowsTools.Core.Updates;

public sealed class UpdateOptions
{
    public const string DefaultRepositorySlug = "boai/BAWindowsTools";

    public string RepositorySlug { get; init; } = DefaultRepositorySlug;

    public Uri ApiBaseUri { get; init; } = new("https://api.github.com/");

    public bool IncludePrereleases { get; init; }

    public string AssetName { get; init; } = "BAWindowsTools-win-x64.zip";

    public string ChecksumsAssetName { get; init; } = "SHA256SUMS";

    public TimeSpan DownloadIdleTimeout { get; init; } = TimeSpan.FromSeconds(60);
}
