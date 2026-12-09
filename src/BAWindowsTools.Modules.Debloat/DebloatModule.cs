using BAWindowsTools.Sdk;

namespace BAWindowsTools.Modules.Debloat;

public sealed class DebloatModule : IModule
{
    public DebloatModule(DebloatService service)
    {
        Service = service ?? throw new ArgumentNullException(nameof(service));
    }

    public DebloatService Service { get; }

    public ModuleManifest Manifest { get; } = new()
    {
        Id = "com.bawindowstools.debloat",
        Name = "去广告",
        Version = "1.0.0",
        SdkVersion = "1.0",
        EntryAssembly = "BAWindowsTools.Modules.Debloat.dll",
        EntryType = typeof(DebloatModule).FullName!,
        Description = "关闭 Windows 广告与推荐位，逐项可恢复；Store 版仅处理用户级设置。",
        Author = "BAWindowsTools",
        Capabilities =
        [
            ModuleCapabilities.NavigationPage,
            ModuleCapabilities.DashboardCard
        ],
        Permissions =
        [
            ModulePermissions.RegistryRead,
            ModulePermissions.RegistryWrite
        ],
        StoreSafe = true,
        Channels = [ModuleChannel.Full, ModuleChannel.Store]
    };

    public IReadOnlyList<ModulePage> Pages { get; } =
    [
        new("debloat", "去广告", "shield", 20)
    ];

    public ValueTask InitializeAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        context.Log.Info($"Debloat module initialized ({Service.Channel} channel).");
        return ValueTask.CompletedTask;
    }

    public ValueTask ShutdownAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
