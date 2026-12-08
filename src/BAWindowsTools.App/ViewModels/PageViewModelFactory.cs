using BAWindowsTools.Modules.Cleaner;

namespace BAWindowsTools.App.ViewModels;

public interface IPageViewModelFactory
{
    object? Create(ModuleItemViewModel? module);
}

public sealed class PageViewModelFactory : IPageViewModelFactory
{
    private readonly CleanerPageViewModel _cleanerPage;
    private readonly Dictionary<string, object> _cache = new(StringComparer.Ordinal);

    public PageViewModelFactory(CleanerPageViewModel cleanerPage)
    {
        _cleanerPage = cleanerPage ?? throw new ArgumentNullException(nameof(cleanerPage));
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

        object page = module.Id == CleanerService.ModuleId
            ? _cleanerPage
            : new ModuleOverviewViewModel(module);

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
