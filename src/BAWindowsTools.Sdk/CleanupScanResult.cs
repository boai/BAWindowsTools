namespace BAWindowsTools.Sdk;

public sealed record CleanupRuleScanResult(
    CleanupRule Rule,
    int FileCount,
    long TotalBytes,
    IReadOnlyList<string> SampleFiles);

public sealed record CleanupScanResult(
    IReadOnlyList<CleanupRuleScanResult> Rules,
    int TotalFileCount,
    long TotalBytes)
{
    public static CleanupScanResult Empty { get; } = new([], 0, 0);
}

public sealed record CleanupProgress(
    string RuleId,
    string Message,
    int FilesProcessed,
    long BytesProcessed);
