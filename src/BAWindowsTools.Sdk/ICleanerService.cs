namespace BAWindowsTools.Sdk;

public interface ICleanerService
{
    ValueTask<CleanupScanResult> ScanAsync(
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default);

    ValueTask<CleanupExecutionResult> ExecuteAsync(
        IReadOnlyList<CleanupRule> rules,
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
