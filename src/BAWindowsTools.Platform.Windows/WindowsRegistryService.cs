using System.Globalization;
using System.Runtime.Versioning;

using BAWindowsTools.Sdk;

using Microsoft.Win32;

namespace BAWindowsTools.Platform.Windows;

public sealed class WindowsRegistryService : IRegistryService
{
    public RegistryValue? ReadValue(RegistryHiveKind hive, string path, string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var baseKey = GetBaseKey(hive);
        using var key = baseKey.OpenSubKey(path, writable: false);
        if (key is null)
        {
            return null;
        }

        var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (raw is null)
        {
            return null;
        }

        var type = key.GetValueKind(name) switch
        {
            RegistryValueKind.DWord => RegistryValueType.Dword,
            RegistryValueKind.QWord => RegistryValueType.QWord,
            RegistryValueKind.ExpandString => RegistryValueType.ExpandString,
            _ => RegistryValueType.String
        };

        return new RegistryValue(
            type,
            Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty);
    }

    public void WriteValue(RegistryHiveKind hive, string path, string name, RegistryValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The Windows registry is only available on Windows.");
        }

        var baseKey = GetBaseKey(hive);
        using var key = baseKey.CreateSubKey(path, writable: true)
            ?? throw new InvalidOperationException($"Could not open registry key '{path}'.");

        object raw = value.Type switch
        {
            RegistryValueType.Dword => int.Parse(value.Value, CultureInfo.InvariantCulture),
            RegistryValueType.QWord => long.Parse(value.Value, CultureInfo.InvariantCulture),
            _ => value.Value
        };

        key.SetValue(name, raw, value.Type switch
        {
            RegistryValueType.Dword => RegistryValueKind.DWord,
            RegistryValueType.QWord => RegistryValueKind.QWord,
            RegistryValueType.ExpandString => RegistryValueKind.ExpandString,
            _ => RegistryValueKind.String
        });
    }

    public void DeleteValue(RegistryHiveKind hive, string path, string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The Windows registry is only available on Windows.");
        }

        var baseKey = GetBaseKey(hive);
        using var key = baseKey.OpenSubKey(path, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }

    public bool KeyExists(RegistryHiveKind hive, string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var baseKey = GetBaseKey(hive);
        using var key = baseKey.OpenSubKey(path, writable: false);
        return key is not null;
    }

    [SupportedOSPlatform("windows")]
    private static RegistryKey GetBaseKey(RegistryHiveKind hive)
    {
        return hive switch
        {
            RegistryHiveKind.CurrentUser => Registry.CurrentUser,
            RegistryHiveKind.LocalMachine => Registry.LocalMachine,
            _ => throw new ArgumentOutOfRangeException(nameof(hive), hive, null)
        };
    }
}
