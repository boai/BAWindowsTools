using BAWindowsTools.Sdk;

namespace BAWindowsTools.Modules.Cleaner;

public sealed class CleanerModule : IModule
{
    public CleanerModule(CleanerService service)
    {
        Service = service ?? throw new ArgumentNullException(nameof(service));
    }

    public CleanerService Service { get; }

    public ModuleManifest Manifest { get; } = new()
    {
        Id = "com.bawindowstools.cleaner",
        Name = "清理",
        Version = "1.0.0",
        SdkVersion = "1.0",
        EntryAssembly = "BAWindowsTools.Modules.Cleaner.dll",
        EntryType = typeof(CleanerModule).FullName!,
        Description = "扫描系统与应用缓存，删除项进入隔离区，可恢复。",
        Author = "BAWindowsTools",
        Capabilities =
        [
            ModuleCapabilities.NavigationPage,
            ModuleCapabilities.DashboardCard,
            ModuleCapabilities.RulePack
        ],
        Permissions =
        [
            ModulePermissions.FileSystemRead,
            ModulePermissions.FileSystemDelete
        ],
        StoreSafe = true,
        Channels = [ModuleChannel.Full, ModuleChannel.Store]
    };

    public IReadOnlyList<ModulePage> Pages { get; } =
    [
        new("cleaner", "清理", "broom", 10)
    ];

    public ValueTask InitializeAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        context.Log.Info($"Cleaner module initialized ({Service.Channel} channel).");
        return ValueTask.CompletedTask;
    }

    public ValueTask ShutdownAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
