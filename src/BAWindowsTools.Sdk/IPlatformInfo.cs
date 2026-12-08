namespace BAWindowsTools.Sdk;

public interface IPlatformInfo
{
    string OsDescription { get; }

    Version OsVersion { get; }

    bool IsWindows { get; }
}
