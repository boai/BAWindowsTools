using System.Runtime.InteropServices;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Platform.Mac;

public sealed class MacPlatformInfo : IPlatformInfo
{
    public string OsDescription => RuntimeInformation.OSDescription;

    public Version OsVersion => Environment.OSVersion.Version;

    public bool IsWindows => false;
}
