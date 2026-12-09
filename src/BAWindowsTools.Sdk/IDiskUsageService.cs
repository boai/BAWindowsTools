namespace BAWindowsTools.Sdk;

public interface IDiskUsageService
{
    ValueTask<IReadOnlyList<DiskVolumeInfo>> GetVolumesAsync(
        CancellationToken cancellationToken = default);

    ValueTask<DiskScanResult> ScanAsync(
        string rootPath,
        IProgress<DiskScanProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
