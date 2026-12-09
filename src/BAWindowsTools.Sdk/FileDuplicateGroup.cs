namespace BAWindowsTools.Sdk;

public sealed record FileDuplicateGroup
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required FileDuplicateKind Kind { get; init; }

    public required IReadOnlyList<DuplicateFileEntry> Files { get; init; }

    public string? Note { get; init; }

    public long TotalBytes => Files.Sum(file => file.SizeBytes);

    public long ReclaimableBytes => Files
        .Where(file => !file.IsRecommended)
        .Sum(file => file.SizeBytes);

    public DuplicateFileEntry Recommended => Files.First(file => file.IsRecommended);
}
