using BAWindowsTools.Sdk;

namespace BAWindowsTools.Modules.Files;

public sealed class FilesModule : IModule
{
    public FilesModule(FileDedupService service)
    {
        Service = service ?? throw new ArgumentNullException(nameof(service));
    }

    public FileDedupService Service { get; }

    public ModuleManifest Manifest { get; } = new()
    {
        Id = "com.bawindowstools.files",
        Name = "文件管理",
        Version = "1.0.0",
        SdkVersion = "1.0",
        EntryAssembly = "BAWindowsTools.Modules.Files.dll",
        EntryType = typeof(FilesModule).FullName!,
        Description = "跨格式重复文件识别、相似图片最佳选择；支持一键合并全部或按组单独合并。",
        Author = "BAWindowsTools",
        Capabilities =
        [
            ModuleCapabilities.NavigationPage,
            ModuleCapabilities.DashboardCard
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
        new("files", "文件管理", "folder", 30)
    ];

    public ValueTask InitializeAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        context.Log.Info("Files module initialized.");
        return ValueTask.CompletedTask;
    }
    public ValueTask ShutdownAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
