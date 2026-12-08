namespace BAWindowsTools.Sdk;

public sealed record CleanupRule
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public CleanupRisk Risk { get; init; } = CleanupRisk.Caution;

    public required IReadOnlyList<string> Roots { get; init; }

    public IReadOnlyList<string> IncludePatterns { get; init; } = ["*"];

    public IReadOnlyList<string> ExcludePatterns { get; init; } = [];

    public int FileAgeDays { get; init; } = 1;

    public long? MaxFileSizeBytes { get; init; }

    public bool RequiresElevation { get; init; }

    public bool StoreSafe { get; init; } = true;

    public CleanupDeleteMode DeleteMode { get; init; } = CleanupDeleteMode.Quarantine;

    public string? Description { get; init; }
}
