using BAWindowsTools.App.Icons;
using BAWindowsTools.App.Services;
using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Core.Modules;
using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Core.Updates;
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

        var viewModel = new MainWindowViewModel(
            modules,
            new StubPlatform(),
            "完整版",
            new StubPageFactory(),
            CreateAboutPage(),
            CreateQuarantinePage());

        Assert.Equal(2, viewModel.Modules.Count);
        Assert.NotNull(viewModel.SelectedModule);
        Assert.Equal("清理", viewModel.SelectedModule!.Name);
        Assert.Equal("2 个模块", viewModel.ModuleCountText);
        Assert.Contains("test platform", viewModel.PlatformText, StringComparison.Ordinal);
        Assert.Equal("完整版", viewModel.ChannelText);
        Assert.Equal("v1.0.0", viewModel.VersionText);
        Assert.NotNull(viewModel.CurrentPage);
    }

    [Fact]
    public void Modules_expose_vector_icons()
    {
        var modules = new[]
        {
            CreateRuntime("com.bawindowstools.cleaner", "清理"),
            CreateRuntime("com.bawindowstools.files", "文件管理")
        };

        var viewModel = new MainWindowViewModel(
            modules, new StubPlatform(), "完整版", new StubPageFactory(), CreateAboutPage(), CreateQuarantinePage());

        Assert.Equal(AppIcon.Spark, viewModel.Modules[0].Icon);
        Assert.Equal(AppIcon.Files, viewModel.Modules[1].Icon);
    }

    [Fact]
    public void Empty_module_list_is_supported()
    {
        var viewModel = new MainWindowViewModel(
            [],
            new StubPlatform(),
            "完整版",
            new StubPageFactory(),
            CreateAboutPage(),
            CreateQuarantinePage());

        Assert.Empty(viewModel.Modules);
        Assert.Null(viewModel.SelectedModule);
        Assert.Null(viewModel.CurrentPage);
        Assert.Equal("0 个模块", viewModel.ModuleCountText);
    }

    [Fact]
    public void Open_about_page_clears_selected_module_and_shows_about_page()
    {
        var modules = new[] { CreateRuntime("com.bawindowstools.cleaner", "清理") };
        var aboutPage = CreateAboutPage();
        var viewModel = new MainWindowViewModel(
            modules,
            new StubPlatform(),
            "完整版",
            new StubPageFactory(),
            aboutPage,
            CreateQuarantinePage());

        viewModel.OpenAboutPageCommand.Execute(null);

        Assert.Null(viewModel.SelectedModule);
        Assert.Same(aboutPage, viewModel.CurrentPage);
    }

    [Fact]
    public void Open_quarantine_page_clears_selected_module_and_loads()
    {
        var modules = new[] { CreateRuntime("com.bawindowstools.cleaner", "清理") };
        var service = new StubQuarantineService();
        var quarantinePage = CreateQuarantinePage(service);
        var viewModel = new MainWindowViewModel(
            modules, new StubPlatform(), "完整版", new StubPageFactory(), CreateAboutPage(), quarantinePage);

        viewModel.OpenQuarantinePageCommand.Execute(null);

        Assert.Null(viewModel.SelectedModule);
        Assert.Same(quarantinePage, viewModel.CurrentPage);
        Assert.True(viewModel.IsQuarantineOpen);
        Assert.Equal(1, service.ListCallCount);
    }

    [Fact]
    public void Selecting_module_closes_quarantine_flag()
    {
        var modules = new[] { CreateRuntime("com.bawindowstools.cleaner", "清理") };
        var viewModel = new MainWindowViewModel(
            modules, new StubPlatform(), "完整版", new StubPageFactory(), CreateAboutPage(), CreateQuarantinePage());
        viewModel.OpenQuarantinePageCommand.Execute(null);
        Assert.True(viewModel.IsQuarantineOpen);

        viewModel.SelectedModule = viewModel.Modules[0];

        Assert.False(viewModel.IsQuarantineOpen);
    }

    [Fact]
    public void Open_about_page_clears_quarantine_flag()
    {
        var modules = new[] { CreateRuntime("com.bawindowstools.cleaner", "清理") };
        var viewModel = new MainWindowViewModel(
            modules, new StubPlatform(), "完整版", new StubPageFactory(), CreateAboutPage(), CreateQuarantinePage());
        viewModel.OpenQuarantinePageCommand.Execute(null);

        viewModel.OpenAboutPageCommand.Execute(null);

        Assert.False(viewModel.IsQuarantineOpen);
        Assert.Null(viewModel.SelectedModule);
    }

    private static QuarantinePageViewModel CreateQuarantinePage(StubQuarantineService? service = null)
    {
        return new QuarantinePageViewModel(
            service ?? new StubQuarantineService(),
            new QuarantinePreferences(new StubModuleSettings()));
    }

    private static AboutPageViewModel CreateAboutPage()
    {
        return new AboutPageViewModel(
            new StubUpdateService(),
            new StubPlatform(),
            ModuleChannel.Full,
            new StubUserShell(),
            Path.Combine(Path.GetTempPath(), "bawindowstools-tests", "updates"));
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

    private sealed class StubUpdateService : IUpdateService
    {
        public SemanticVersion CurrentVersion => new(1, 0, 0);

        public Task<UpdateCheckResult> CheckForUpdatesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new UpdateCheckResult(
                UpdateCheckStatus.UpToDate,
                CurrentVersion,
                null,
                "已是最新版本"));
        }

        public Task<UpdateDownloadResult> DownloadUpdateAsync(
            UpdateRelease release,
            string destinationDirectory,
            IProgress<double>? progress = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new UpdateDownloadResult(false, null, "未实现"));
        }
    }

    private sealed class StubUserShell : IUserShell
    {
        public void OpenUrl(string url)
        {
        }

        public void OpenFolder(string path)
        {
        }
    }

    private sealed class StubPlatform : IPlatformInfo
    {
        public string OsDescription => "test platform";

        public Version OsVersion => new(10, 0, 22621);

        public bool IsWindows => false;
    }

    private sealed class StubQuarantineService : IQuarantineService
    {
        public int ListCallCount { get; private set; }

        public ValueTask<QuarantineItem> QuarantineAsync(string path, string moduleId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public ValueTask RestoreAsync(Guid id, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;

        public ValueTask<string> RestoreAsync(Guid id, QuarantineRestoreMode mode, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(false);

        public ValueTask<IReadOnlyList<QuarantineItem>> ListAsync(CancellationToken cancellationToken = default)
        {
            ListCallCount++;
            IReadOnlyList<QuarantineItem> items = [];
            return ValueTask.FromResult(items);
        }

        public ValueTask<int> PurgeAsync(DateTimeOffset olderThanUtc, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(0);
    }

    private sealed class StubModuleSettings : IModuleSettings
    {
        public ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<T?>(default);

        public ValueTask SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }
}
