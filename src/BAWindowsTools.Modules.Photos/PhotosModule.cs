using BAWindowsTools.Sdk;

namespace BAWindowsTools.Modules.Photos;

public sealed class PhotosModule : IModule
{
    public ModuleManifest Manifest { get; } = new()
    {
        Id = "com.bawindowstools.photos",
        Name = "图片",
        Version = "1.0.0",
        SdkVersion = "1.0",
        EntryAssembly = "BAWindowsTools.Modules.Photos.dll",
        EntryType = typeof(PhotosModule).FullName!,
        Description = "重复/相似图片分组，AI 质量评分与最佳照片建议；默认本地推理。",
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
        new("photos", "图片", "image", 30)
    ];

    public ValueTask InitializeAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        context.Log.Info("Photos module initialized.");
        return ValueTask.CompletedTask;
    }

    public ValueTask ShutdownAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
}
