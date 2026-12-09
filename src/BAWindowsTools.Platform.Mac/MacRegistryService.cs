using System.Collections.Concurrent;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Platform.Mac;

/// <summary>
/// Development-only in-memory registry so the UI can be exercised on macOS.
/// Windows uses the real registry implementation.
/// </summary>
public sealed class MacRegistryService : IRegistryService
{
    private readonly ConcurrentDictionary<string, RegistryValue> _values = new(StringComparer.OrdinalIgnoreCase);

    public RegistryValue? ReadValue(RegistryHiveKind hive, string path, string name)
        => _values.TryGetValue(Key(hive, path, name), out var value) ? value : null;

    public void WriteValue(RegistryHiveKind hive, string path, string name, RegistryValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _values[Key(hive, path, name)] = value;
    }

    public void DeleteValue(RegistryHiveKind hive, string path, string name)
        => _values.TryRemove(Key(hive, path, name), out _);

    public bool KeyExists(RegistryHiveKind hive, string path)
    {
        var prefix = Prefix(hive, path);
        return _values.Keys.Any(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private static string Key(RegistryHiveKind hive, string path, string name)
        => $"{Prefix(hive, path)}{name.ToLowerInvariant()}";

    private static string Prefix(RegistryHiveKind hive, string path)
        => $"{hive}\\{path.ToLowerInvariant()}\\";
}
