namespace BAWindowsTools.Sdk;

public sealed record DiskVolumeInfo(
    string Name,
    string RootPath,
    long TotalBytes,
    long FreeBytes,
    string FileSystem,
    string DriveType);

public sealed record DiskUsageNode
{
    public required string Name { get; init; }

    public required string FullPath { get; init; }

    public bool IsDirectory { get; init; }

    public long SizeBytes { get; init; }

    public IReadOnlyList<DiskUsageNode> Children { get; init; } = [];
}

public sealed record DiskScanProgress(
    string Message,
    int FilesScanned,
    long BytesScanned);

public sealed record DiskScanResult(
    DiskUsageNode Root,
    int FilesScanned,
    int DirectoriesScanned,
    TimeSpan Duration);
