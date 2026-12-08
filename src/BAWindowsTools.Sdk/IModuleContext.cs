namespace BAWindowsTools.Sdk;

public interface IModuleContext
{
    IServiceProvider Services { get; }

    IModuleLogger Log { get; }

    IModuleSettings Settings { get; }

    IPlatformInfo Platform { get; }
}
