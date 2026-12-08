using BAWindowsTools.Sdk;

namespace BAWindowsTools.Modules.Disk;

public sealed class DiskModule : IModule
{
    public ModuleManifest Manifest { get; } = new()
    {
        Id = "com.bawindowstools.disk",
        Name = "磁盘",
        Version = "1.0.0",
        SdkVersion = "1.0",
        EntryAssembly = "BAWindowsTools.Modules.Disk.dll",
        EntryType = typeof(DiskModule).FullName!,
        Description = "磁盘空间可视化；完整版可直读 NTFS MFT，Store 版降级为目录遍历。",
        Author = "BAWindowsTools",
        Capabilities =
        [
            ModuleCapabilities.NavigationPage,
            ModuleCapabilities.DashboardCard
        ],
        Permissions =
        [
            ModulePermissions.FileSystemRead
        ],
        StoreSafe = true,
        Channels = [ModuleChannel.Full, ModuleChannel.Store]
    };

    public IReadOnlyList<ModulePage> Pages { get; } =
    [
        new("disk", "磁盘", "drive", 40)
    ];

    public ValueTask InitializeAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        context.Log.Info("Disk module initialized.");
        return ValueTask.CompletedTask;
    }

    public ValueTask ShutdownAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
