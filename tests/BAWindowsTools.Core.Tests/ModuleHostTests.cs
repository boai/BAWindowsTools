using BAWindowsTools.Core.Modules;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Tests;

public sealed class ModuleHostTests
{
    private static readonly Version HostSdkVersion = new(1, 0);

    [Fact]
    public async Task Valid_module_is_loaded_and_initialized()
    {
        var module = new FakeModule(Manifest());
        var host = CreateHost();

        await host.LoadAsync([module]);

        var runtime = Assert.Single(host.Modules);
        Assert.Equal(ModuleState.Loaded, runtime.State);
        Assert.Equal(1, module.InitializeCalls);
    }

    [Fact]
    public async Task Invalid_module_is_rejected_and_not_initialized()
    {
        var module = new FakeModule(Manifest(id: "bad id"));
        var host = CreateHost();

        await host.LoadAsync([module]);

        var runtime = Assert.Single(host.Modules);
        Assert.Equal(ModuleState.Rejected, runtime.State);
        Assert.NotEmpty(runtime.ValidationErrors);
        Assert.Equal(0, module.InitializeCalls);
    }

    [Fact]
    public async Task Initialize_failure_marks_module_failed_and_continues()
    {
        var failing = new FakeModule(Manifest(id: "com.bawindowstools.cleaner"), throwOnInitialize: true);
        var healthy = new FakeModule(Manifest(id: "com.bawindowstools.debloat"));
        var host = CreateHost();

        await host.LoadAsync([failing, healthy]);

        Assert.Equal(2, host.Modules.Count);
        Assert.Equal(ModuleState.Failed, host.Modules[0].State);
        Assert.NotNull(host.Modules[0].Failure);
        Assert.Equal(ModuleState.Loaded, host.Modules[1].State);
        Assert.Equal(1, healthy.InitializeCalls);
    }

    [Fact]
    public async Task Store_channel_rejects_module_that_requires_elevation()
    {
        var module = new FakeModule(Manifest(permissions: [ModulePermissions.Elevation]));
        var host = CreateHost(ModuleChannel.Store);

        await host.LoadAsync([module]);

        var runtime = Assert.Single(host.Modules);
        Assert.Equal(ModuleState.Rejected, runtime.State);
        Assert.Equal(0, module.InitializeCalls);
    }

    [Fact]
    public async Task Shutdown_stops_loaded_modules()
    {
        var module = new FakeModule(Manifest());
        var host = CreateHost();
        await host.LoadAsync([module]);

        await host.ShutdownAsync();

        Assert.Equal(ModuleState.Stopped, host.Modules[0].State);
        Assert.Equal(1, module.ShutdownCalls);
    }

    private static ModuleHost CreateHost(ModuleChannel channel = ModuleChannel.Full)
    {
        return new ModuleHost(
            new StubServiceProvider(),
            new StubLoggerFactory(),
            new StubSettingsFactory(),
            new StubPlatform(),
            channel,
            HostSdkVersion);
    }

    private static ModuleManifest Manifest(
        string id = "com.bawindowstools.cleaner",
        IReadOnlyList<string>? permissions = null)
    {
        return new ModuleManifest
        {
            Id = id,
            Name = "测试模块",
            Version = "1.0.0",
            SdkVersion = "1.0",
            EntryAssembly = "Test.dll",
            EntryType = "Test.Module",
            Capabilities = [ModuleCapabilities.NavigationPage],
            Permissions = permissions ?? [],
            StoreSafe = true,
            Channels = [ModuleChannel.Full, ModuleChannel.Store]
        };
    }

    private sealed class FakeModule : IModule
    {
        private readonly bool _throwOnInitialize;

        public FakeModule(ModuleManifest manifest, bool throwOnInitialize = false)
        {
            Manifest = manifest;
            _throwOnInitialize = throwOnInitialize;
        }

        public ModuleManifest Manifest { get; }

        public IReadOnlyList<ModulePage> Pages => [];

        public int InitializeCalls { get; private set; }

        public int ShutdownCalls { get; private set; }

        public ValueTask InitializeAsync(IModuleContext context, CancellationToken cancellationToken)
        {
            InitializeCalls++;
            if (_throwOnInitialize)
            {
                throw new InvalidOperationException("init failed");
            }

            return ValueTask.CompletedTask;
        }

        public ValueTask ShutdownAsync(CancellationToken cancellationToken)
        {
            ShutdownCalls++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class StubServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private sealed class StubLoggerFactory : IModuleLoggerFactory
    {
        public IModuleLogger Create(string moduleId) => new StubLogger();
    }

    private sealed class StubLogger : IModuleLogger
    {
        public void Info(string message)
        {
        }

        public void Warn(string message)
        {
        }

        public void Error(string message, Exception? exception = null)
        {
        }
    }

    private sealed class StubSettingsFactory : IModuleSettingsFactory
    {
        public IModuleSettings Create(string moduleId) => new StubSettings();
    }

    private sealed class StubSettings : IModuleSettings
    {
        public ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<T?>(default);

        public ValueTask SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }

    private sealed class StubPlatform : IPlatformInfo
    {
        public string OsDescription => "test";

        public Version OsVersion => new(10, 0);

        public bool IsWindows => false;
    }
}
