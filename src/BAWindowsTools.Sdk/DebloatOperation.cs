namespace BAWindowsTools.Sdk;

public sealed record DebloatOperation
{
    public required DebloatOperationKind Kind { get; init; }

    public required RegistryHiveKind Hive { get; init; }

    public required string Path { get; init; }

    public string? Name { get; init; }

    public RegistryValueType ValueType { get; init; } = RegistryValueType.Dword;

    public string? Value { get; init; }
}
