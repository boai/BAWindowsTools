namespace BAWindowsTools.Sdk;

public static class ModulePermissions
{
    public const string FileSystemRead = "filesystem.read";
    public const string FileSystemDelete = "filesystem.delete";
    public const string RegistryRead = "registry.read";
    public const string RegistryWrite = "registry.write";
    public const string Elevation = "elevation";
    public const string Network = "network";
    public const string BackgroundTask = "background.task";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        FileSystemRead,
        FileSystemDelete,
        RegistryRead,
        RegistryWrite,
        Elevation,
        Network,
        BackgroundTask
    };
}
