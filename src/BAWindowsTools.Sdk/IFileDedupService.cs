namespace BAWindowsTools.Sdk;

public interface IFileDedupService
{
    ValueTask<FileScanResult> ScanAsync(
        FileScanOptions options,
        IProgress<FileScanProgress>? progress = null,
        CancellationToken cancellationToken = default);

    ValueTask<FileMergeResult> MergeAsync(
        IReadOnlyList<FileDuplicateGroup> groups,
        IReadOnlyDictionary<Guid, string>? keepers = null,
        CancellationToken cancellationToken = default);
}
