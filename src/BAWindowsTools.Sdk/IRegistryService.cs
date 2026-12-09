namespace BAWindowsTools.Sdk;

public interface IRegistryService
{
    RegistryValue? ReadValue(RegistryHiveKind hive, string path, string name);

    void WriteValue(RegistryHiveKind hive, string path, string name, RegistryValue value);

    void DeleteValue(RegistryHiveKind hive, string path, string name);

    bool KeyExists(RegistryHiveKind hive, string path);
}
