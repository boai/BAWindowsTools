using BAWindowsTools.App.Icons;
using BAWindowsTools.Core.Modules;
using BAWindowsTools.Sdk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BAWindowsTools.App.ViewModels;

public sealed class ModuleItemViewModel
{
    public ModuleItemViewModel(ModuleRuntime runtime)
    {
        Runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        Manifest = runtime.Module.Manifest;
        Page = runtime.Module.Pages.FirstOrDefault();

        Icon = GetIcon(Manifest.Id);
    }

    public ModuleRuntime Runtime { get; }

    public ModuleManifest Manifest { get; }

    public ModulePage? Page { get; }

    public string Id => Manifest.Id;

    public string Name => Manifest.Name;

    public string Description => Manifest.Description ?? string.Empty;

    public string VersionText => $"v{Manifest.Version}";

    public AppIcon Icon { get; }

    public string StateText => Runtime.State switch
    {
        ModuleState.Loaded => "已加载",
        ModuleState.Rejected => "不兼容",
        ModuleState.Failed => "加载失败",
        ModuleState.Stopped => "已停止",
        _ => "加载中"
    };

    public string StoreText => Manifest.StoreSafe ? "Store 可用" : "仅完整版";

    public string PermissionsText => Manifest.Permissions.Count == 0
        ? "无额外权限"
        : string.Join(" · ", Manifest.Permissions);

    public bool IsLoaded => Runtime.State == ModuleState.Loaded;

    public bool IsProblem => Runtime.State is ModuleState.Rejected or ModuleState.Failed or ModuleState.Stopped;

    private static AppIcon GetIcon(string id)
    {
        return id switch
        {
            "com.bawindowstools.cleaner" => AppIcon.Spark,
            "com.bawindowstools.debloat" => AppIcon.Shield,
            "com.bawindowstools.files" => AppIcon.Files,
            "com.bawindowstools.disk" => AppIcon.Pie,
            _ => AppIcon.Grid
        };
    }
}

public partial class MainWindowViewModel : ObservableObject
{
    private readonly IPageViewModelFactory _pageFactory;
    private readonly AboutPageViewModel _aboutPage;
    private readonly QuarantinePageViewModel _quarantinePage;

    [ObservableProperty]
    private ModuleItemViewModel? selectedModule;

    [ObservableProperty]
    private object? currentPage;

    public MainWindowViewModel(
        IReadOnlyList<ModuleRuntime> modules,
        IPlatformInfo platform,
        string channelName,
        IPageViewModelFactory pageFactory,
        AboutPageViewModel aboutPage,
        QuarantinePageViewModel quarantinePage)
    {
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentException.ThrowIfNullOrWhiteSpace(channelName);
        _pageFactory = pageFactory ?? throw new ArgumentNullException(nameof(pageFactory));
        _aboutPage = aboutPage ?? throw new ArgumentNullException(nameof(aboutPage));
        _quarantinePage = quarantinePage ?? throw new ArgumentNullException(nameof(quarantinePage));
        OpenQuarantinePageCommand = new RelayCommand(OpenQuarantinePage);

        Modules = modules.Select(runtime => new ModuleItemViewModel(runtime)).ToArray();
        SelectedModule = Modules.FirstOrDefault();
        PlatformText = $"{platform.OsDescription} · {platform.OsVersion}";
        ChannelText = channelName;
        ModuleCountText = $"{Modules.Count} 个模块";
    }

    public IReadOnlyList<ModuleItemViewModel> Modules { get; }

    public string ModuleCountText { get; }

    public string PlatformText { get; }

    public string ChannelText { get; }

    public string VersionText => _aboutPage.VersionText;

    public IRelayCommand OpenQuarantinePageCommand { get; }

    public bool IsQuarantineOpen => ReferenceEquals(CurrentPage, _quarantinePage);

    [RelayCommand]
    private void OpenAboutPage()
    {
        SelectedModule = null;
        CurrentPage = _aboutPage;
    }

    private void OpenQuarantinePage()
    {
        SelectedModule = null;
        CurrentPage = _quarantinePage;
        _ = _quarantinePage.LoadAsync();
    }

    partial void OnCurrentPageChanged(object? value)
    {
        OnPropertyChanged(nameof(IsQuarantineOpen));
    }

    partial void OnSelectedModuleChanged(ModuleItemViewModel? value)
    {
        CurrentPage = _pageFactory.Create(value);
    }
}
