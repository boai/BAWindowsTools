namespace BAWindowsTools.Sdk;

public sealed record FileScanProgress(
    string Message,
    int FilesScanned,
    int GroupsFound);

public sealed record FileScanResult(
    IReadOnlyList<FileDuplicateGroup> Groups,
    int FilesScanned,
    int ExactGroupCount,
    int SimilarImageGroupCount,
    long PotentialReclaimableBytes);

public sealed record FileMergeResult(
    int MergedGroups,
    int QuarantinedFiles,
    long QuarantinedBytes,
    int FailedFiles,
    IReadOnlyList<Guid> ChangeRecordIds);
