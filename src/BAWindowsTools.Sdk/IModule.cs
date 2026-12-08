namespace BAWindowsTools.Sdk;

public interface IModule
{
    ModuleManifest Manifest { get; }

    IReadOnlyList<ModulePage> Pages { get; }

    ValueTask InitializeAsync(IModuleContext context, CancellationToken cancellationToken);

    ValueTask ShutdownAsync(CancellationToken cancellationToken);
}
