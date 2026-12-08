using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Core.Modules;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public void Selects_first_module_and_exposes_count()
    {
        var modules = new[]
        {
            CreateRuntime("com.bawindowstools.cleaner", "清理"),
            CreateRuntime("com.bawindowstools.debloat", "去广告")
        };

        var viewModel = new MainWindowViewModel(modules, new StubPlatform(), "完整版", new StubPageFactory());

        Assert.Equal(2, viewModel.Modules.Count);
        Assert.NotNull(viewModel.SelectedModule);
        Assert.Equal("清理", viewModel.SelectedModule!.Name);
        Assert.Equal("2 个模块", viewModel.ModuleCountText);
        Assert.Contains("test platform", viewModel.PlatformText, StringComparison.Ordinal);
        Assert.Equal("完整版", viewModel.ChannelText);
        Assert.NotNull(viewModel.CurrentPage);
    }

    [Fact]
    public void Empty_module_list_is_supported()
    {
        var viewModel = new MainWindowViewModel([], new StubPlatform(), "完整版", new StubPageFactory());

        Assert.Empty(viewModel.Modules);
        Assert.Null(viewModel.SelectedModule);
        Assert.Null(viewModel.CurrentPage);
        Assert.Equal("0 个模块", viewModel.ModuleCountText);
    }

    private static ModuleRuntime CreateRuntime(string id, string name)
    {
        return new ModuleRuntime
        {
            Module = new FakeModule(id, name),
            State = ModuleState.Loaded
        };
    }

    private sealed class FakeModule : IModule
    {
        public FakeModule(string id, string name)
        {
            Manifest = new ModuleManifest
            {
                Id = id,
                Name = name,
                Version = "1.0.0",
                SdkVersion = "1.0",
                EntryAssembly = "Test.dll",
                EntryType = "Test.Module",
                Description = $"{name} description",
                Capabilities = [ModuleCapabilities.NavigationPage],
                Permissions = [],
                StoreSafe = true,
                Channels = [ModuleChannel.Full, ModuleChannel.Store]
            };
        }

        public ModuleManifest Manifest { get; }

        public IReadOnlyList<ModulePage> Pages => [new("page", "页面", "icon", 10)];

        public ValueTask InitializeAsync(IModuleContext context, CancellationToken cancellationToken)
            => ValueTask.CompletedTask;

        public ValueTask ShutdownAsync(CancellationToken cancellationToken)
            => ValueTask.CompletedTask;
    }

    private sealed class StubPageFactory : IPageViewModelFactory
    {
        private readonly object _page = new();

        public object? Create(ModuleItemViewModel? module)
            => module is null ? null : _page;
    }

    private sealed class StubPlatform : IPlatformInfo
    {
        public string OsDescription => "test platform";

        public Version OsVersion => new(10, 0, 22621);

        public bool IsWindows => false;
    }
}
