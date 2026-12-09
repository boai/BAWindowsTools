namespace BAWindowsTools.Sdk;

public sealed record FileScanOptions
{
    public required IReadOnlyList<string> Roots { get; init; }

    public bool IncludeSimilarImages { get; init; } = true;

    public int SimilarityThreshold { get; init; } = 8;

    public long MinFileSizeBytes { get; init; } = 1;
}
