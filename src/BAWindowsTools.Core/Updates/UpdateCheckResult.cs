namespace BAWindowsTools.Core.Updates;

public sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    SemanticVersion CurrentVersion,
    UpdateRelease? Release,
    string Message)
{
    public bool IsUpdateAvailable => Status == UpdateCheckStatus.UpdateAvailable;
}
