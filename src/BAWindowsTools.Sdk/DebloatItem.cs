namespace BAWindowsTools.Sdk;

public sealed record DebloatItem
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string? Category { get; init; }

    public CleanupRisk Risk { get; init; } = CleanupRisk.Caution;

    public bool StoreSafe { get; init; } = true;

    public bool RequiresElevation { get; init; }

    public required IReadOnlyList<DebloatOperation> Apply { get; init; }

    public required IReadOnlyList<DebloatOperation> Restore { get; init; }

    public IReadOnlyList<DebloatCheck> Verify { get; init; } = [];

    public string? Description { get; init; }

    public string? Notes { get; init; }
}
