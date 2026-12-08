namespace BAWindowsTools.Sdk;

public interface IModuleSettingsFactory
{
    IModuleSettings Create(string moduleId);
}
