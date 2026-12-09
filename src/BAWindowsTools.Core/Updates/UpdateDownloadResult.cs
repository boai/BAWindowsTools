namespace BAWindowsTools.Core.Updates;

public sealed record UpdateDownloadResult(
    bool Success,
    string? FilePath,
    string Message);
