namespace BAWindowsTools.Sdk;

public interface IModuleLoggerFactory
{
    IModuleLogger Create(string moduleId);
}
