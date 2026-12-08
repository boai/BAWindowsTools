namespace BAWindowsTools.Sdk;

public interface IModuleSettings
{
    ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);

    ValueTask SetAsync<T>(string key, T value, CancellationToken cancellationToken = default);
}
