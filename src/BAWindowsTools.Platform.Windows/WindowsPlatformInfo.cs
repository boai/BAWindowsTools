using System.Runtime.InteropServices;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Platform.Windows;

public sealed class WindowsPlatformInfo : IPlatformInfo
{
    public string OsDescription => RuntimeInformation.OSDescription;

    public Version OsVersion => Environment.OSVersion.Version;

    public bool IsWindows => OperatingSystem.IsWindows();
}
