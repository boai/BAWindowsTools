namespace BAWindowsTools.Core.Updates;

public interface IUpdateDownloader
{
    Task<UpdateDownloadResult> DownloadAndVerifyAsync(
        UpdateRelease release,
        string destinationDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
