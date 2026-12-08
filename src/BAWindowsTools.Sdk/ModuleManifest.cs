namespace BAWindowsTools.Sdk;

public sealed record ModuleManifest
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Version { get; init; }

    public required string SdkVersion { get; init; }

    public required string EntryAssembly { get; init; }

    public required string EntryType { get; init; }

    public string? Description { get; init; }

    public string? Author { get; init; }

    public IReadOnlyList<string> Capabilities { get; init; } = [];

    public IReadOnlyList<string> Permissions { get; init; } = [];

    public bool StoreSafe { get; init; }

    public IReadOnlyList<ModuleChannel> Channels { get; init; } = [];
}
