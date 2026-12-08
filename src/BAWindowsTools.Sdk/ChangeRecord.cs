namespace BAWindowsTools.Sdk;

public sealed record ChangeRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;

    public required string ModuleId { get; init; }

    public required string Action { get; init; }

    public required string Target { get; init; }

    public string? Before { get; init; }

    public string? After { get; init; }

    public required string UndoKind { get; init; }

    public string? UndoPayload { get; init; }

    public ChangeStatus Status { get; init; } = ChangeStatus.Applied;
}
