using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Modules;

public sealed class ModuleHost
{
    private readonly List<ModuleRuntime> _modules = [];

    public ModuleHost(
        IServiceProvider services,
        IModuleLoggerFactory loggerFactory,
        IModuleSettingsFactory settingsFactory,
        IPlatformInfo platform,
        ModuleChannel channel,
        Version hostSdkVersion)
    {
        Services = services ?? throw new ArgumentNullException(nameof(services));
        LoggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        SettingsFactory = settingsFactory ?? throw new ArgumentNullException(nameof(settingsFactory));
        Platform = platform ?? throw new ArgumentNullException(nameof(platform));
        Channel = channel;
        HostSdkVersion = hostSdkVersion ?? throw new ArgumentNullException(nameof(hostSdkVersion));
    }

    public IServiceProvider Services { get; }

    public IModuleLoggerFactory LoggerFactory { get; }

    public IModuleSettingsFactory SettingsFactory { get; }

    public IPlatformInfo Platform { get; }

    public ModuleChannel Channel { get; }

    public Version HostSdkVersion { get; }

    public IReadOnlyList<ModuleRuntime> Modules => _modules;

    public async ValueTask LoadAsync(
        IEnumerable<IModule> modules,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(modules);

        foreach (var module in modules)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var validationErrors = ModuleManifestValidator.Validate(
                module.Manifest,
                Channel,
                HostSdkVersion);

            if (validationErrors.Count > 0)
            {
                _modules.Add(new ModuleRuntime
                {
                    Module = module,
                    State = ModuleState.Rejected,
                    ValidationErrors = validationErrors
                });
                continue;
            }

            var runtime = new ModuleRuntime { Module = module };

            try
            {
                var context = new ModuleContext(
                    Services,
                    LoggerFactory.Create(module.Manifest.Id),
                    SettingsFactory.Create(module.Manifest.Id),
                    Platform);

                await module.InitializeAsync(context, cancellationToken).ConfigureAwait(false);
                runtime.State = ModuleState.Loaded;
            }
            catch (Exception exception)
            {
                runtime.State = ModuleState.Failed;
                runtime.Failure = exception;
            }

            _modules.Add(runtime);
        }
    }

    public async ValueTask ShutdownAsync(CancellationToken cancellationToken = default)
    {
        foreach (var runtime in _modules)
        {
            if (runtime.State != ModuleState.Loaded)
            {
                continue;
            }

            try
            {
                await runtime.Module.ShutdownAsync(cancellationToken).ConfigureAwait(false);
                runtime.State = ModuleState.Stopped;
            }
            catch (Exception exception)
            {
                runtime.State = ModuleState.Failed;
                runtime.Failure = exception;
            }
        }
    }
}
