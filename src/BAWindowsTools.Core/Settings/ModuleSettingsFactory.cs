using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Settings;

public sealed class ModuleSettingsFactory : IModuleSettingsFactory
{
    private readonly string _directory;

    public ModuleSettingsFactory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    public IModuleSettings Create(string moduleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        return new JsonModuleSettings(Path.Combine(_directory, moduleId + ".json"));
    }
}
