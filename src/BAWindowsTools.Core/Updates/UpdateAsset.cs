namespace BAWindowsTools.Core.Updates;

public sealed record UpdateAsset(
    string Name,
    Uri DownloadUrl,
    long Size,
    string? Sha256Digest);
