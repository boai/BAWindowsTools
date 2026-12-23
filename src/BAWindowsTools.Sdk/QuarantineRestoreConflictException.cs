namespace BAWindowsTools.Sdk;

public sealed class QuarantineRestoreConflictException : IOException
{
    public QuarantineRestoreConflictException(string originalPath)
        : base($"Restore target already exists: {originalPath}")
    {
        OriginalPath = originalPath;
    }

    public string OriginalPath { get; }
}
