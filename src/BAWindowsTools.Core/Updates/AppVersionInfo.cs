using System.Reflection;

namespace BAWindowsTools.Core.Updates;

public static class AppVersionInfo
{
    public static SemanticVersion GetCurrentVersion(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var informationalVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;

        if (SemanticVersion.TryParse(informationalVersion, out var parsed))
        {
            return new SemanticVersion(parsed.Major, parsed.Minor, parsed.Patch, parsed.Prerelease);
        }

        var assemblyVersion = assembly.GetName().Version;
        return assemblyVersion is null
            ? new SemanticVersion(0, 0, 0)
            : new SemanticVersion(
                assemblyVersion.Major,
                Math.Max(0, assemblyVersion.Minor),
                Math.Max(0, assemblyVersion.Build));
    }
}
