namespace BAWindowsTools.Core.Updates;

public interface IUpdateSource
{
    Task<UpdateRelease> GetLatestReleaseAsync(
        bool includePrereleases,
        CancellationToken cancellationToken = default);
}
