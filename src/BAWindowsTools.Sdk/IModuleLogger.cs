namespace BAWindowsTools.Sdk;

public interface IModuleLogger
{
    void Info(string message);

    void Warn(string message);

    void Error(string message, Exception? exception = null);
}
