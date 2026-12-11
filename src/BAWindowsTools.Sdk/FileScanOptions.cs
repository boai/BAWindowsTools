namespace BAWindowsTools.Sdk;

public sealed record FileScanOptions
{
    public required IReadOnlyList<string> Roots { get; init; }

    public bool IncludeSimilarImages { get; init; } = true;

    public int SimilarityThreshold { get; init; } = 8;

    public long MinFileSizeBytes { get; init; } = 1;

    /// <summary>
    /// 超过此大小的文件不做全量哈希，避免扫描大文件时占用过多磁盘与 CPU。默认 4 GiB。
    /// </summary>
    public long MaxHashFileSizeBytes { get; init; } = 4L * 1024 * 1024 * 1024;
}
