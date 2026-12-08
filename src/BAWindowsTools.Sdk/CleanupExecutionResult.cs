namespace BAWindowsTools.Sdk;

public sealed record CleanupExecutionResult(
    int QuarantinedFiles,
    long QuarantinedBytes,
    int FailedFiles,
    IReadOnlyList<Guid> QuarantineIds,
    IReadOnlyList<Guid> ChangeRecordIds);
