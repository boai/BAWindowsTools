namespace BAWindowsTools.Sdk;

public sealed record QuarantineItem
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string OriginalPath { get; init; }

    public required string QuarantinedPath { get; init; }

    public required string ModuleId { get; init; }

    public long SizeBytes { get; init; }

    public DateTimeOffset QuarantinedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
