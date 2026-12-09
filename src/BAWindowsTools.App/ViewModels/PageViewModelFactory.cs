using BAWindowsTools.Modules.Cleaner;
using BAWindowsTools.Modules.Debloat;
using BAWindowsTools.Modules.Disk;
using BAWindowsTools.Modules.Files;

namespace BAWindowsTools.App.ViewModels;

public interface IPageViewModelFactory
{
    object? Create(ModuleItemViewModel? module);
}

public sealed class PageViewModelFactory : IPageViewModelFactory
{
    private readonly CleanerPageViewModel _cleanerPage;
    private readonly DebloatPageViewModel _debloatPage;
    private readonly FilesPageViewModel _filesPage;
    private readonly DiskPageViewModel _diskPage;
    private readonly Dictionary<string, object> _cache = new(StringComparer.Ordinal);

    public PageViewModelFactory(
        CleanerPageViewModel cleanerPage,
        DebloatPageViewModel debloatPage,
        FilesPageViewModel filesPage,
        DiskPageViewModel diskPage)
    {
        _cleanerPage = cleanerPage ?? throw new ArgumentNullException(nameof(cleanerPage));
        _debloatPage = debloatPage ?? throw new ArgumentNullException(nameof(debloatPage));
        _filesPage = filesPage ?? throw new ArgumentNullException(nameof(filesPage));
        _diskPage = diskPage ?? throw new ArgumentNullException(nameof(diskPage));
    }

    public object? Create(ModuleItemViewModel? module)
    {
        if (module is null)
        {
            return null;
        }

        if (_cache.TryGetValue(module.Id, out var cached))
        {
            return cached;
        }

        object page = module.Id switch
        {
            CleanerService.ModuleId => _cleanerPage,
            DebloatService.ModuleId => _debloatPage,
            FileDedupService.ModuleId => _filesPage,
            DiskUsageService.ModuleId => _diskPage,
            _ => new ModuleOverviewViewModel(module)
        };

        _cache[module.Id] = page;
        return page;
    }
}

public sealed class ModuleOverviewViewModel
{
    public ModuleOverviewViewModel(ModuleItemViewModel module)
    {
        Module = module ?? throw new ArgumentNullException(nameof(module));
    }

    public ModuleItemViewModel Module { get; }
}
