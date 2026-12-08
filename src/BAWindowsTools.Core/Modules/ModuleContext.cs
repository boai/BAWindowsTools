using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Modules;

internal sealed class ModuleContext : IModuleContext
{
    public ModuleContext(
        IServiceProvider services,
        IModuleLogger log,
        IModuleSettings settings,
        IPlatformInfo platform)
    {
        Services = services;
        Log = log;
        Settings = settings;
        Platform = platform;
    }

    public IServiceProvider Services { get; }

    public IModuleLogger Log { get; }

    public IModuleSettings Settings { get; }

    public IPlatformInfo Platform { get; }
}
