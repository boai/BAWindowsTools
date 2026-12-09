namespace BAWindowsTools.Sdk;

public sealed record DebloatCheck
{
    public required RegistryHiveKind Hive { get; init; }

    public required string Path { get; init; }

    public required string Name { get; init; }

    public RegistryValueType ValueType { get; init; } = RegistryValueType.Dword;

    public required string ExpectedValue { get; init; }
}
