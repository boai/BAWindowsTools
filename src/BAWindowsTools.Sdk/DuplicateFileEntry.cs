namespace BAWindowsTools.Sdk;

public sealed record DuplicateFileEntry
{
    public required string Path { get; init; }

    public long SizeBytes { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime LastWriteAtUtc { get; init; }

    public double Score { get; init; }

    public bool IsRecommended { get; init; }

    public string? RecommendationReason { get; init; }
}
