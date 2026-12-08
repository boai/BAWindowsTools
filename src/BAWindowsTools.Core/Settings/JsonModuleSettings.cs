using System.Text.Json;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Settings;

public sealed class JsonModuleSettings : IModuleSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Dictionary<string, JsonElement>? _values;

    public JsonModuleSettings(string filePath)
    {
        FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
    }

    public string FilePath { get; }

    public async ValueTask<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var values = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (!values.TryGetValue(key, out var element))
            {
                return default;
            }

            return element.Deserialize<T>(JsonOptions);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask SetAsync<T>(
        string key,
        T value,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var values = await LoadAsync(cancellationToken).ConfigureAwait(false);
            values[key] = JsonSerializer.SerializeToElement(value, JsonOptions);
            await SaveAsync(values, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async ValueTask<Dictionary<string, JsonElement>> LoadAsync(CancellationToken cancellationToken)
    {
        if (_values is not null)
        {
            return _values;
        }

        if (!File.Exists(FilePath))
        {
            _values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            return _values;
        }

        var json = await File.ReadAllTextAsync(FilePath, cancellationToken).ConfigureAwait(false);
        _values = string.IsNullOrWhiteSpace(json)
            ? new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions)
                ?? new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        return _values;
    }

    private async ValueTask SaveAsync(
        Dictionary<string, JsonElement> values,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = FilePath + ".tmp";
        var json = JsonSerializer.Serialize(values, JsonOptions);
        await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
        File.Move(tempPath, FilePath, overwrite: true);
    }
}
