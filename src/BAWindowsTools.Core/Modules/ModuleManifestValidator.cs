using System.Text.RegularExpressions;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Modules;

public static partial class ModuleManifestValidator
{
    [GeneratedRegex("^[a-z0-9]+(\\.[a-z0-9][a-z0-9-]*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex ModuleIdPattern();

    public static IReadOnlyList<string> Validate(
        ModuleManifest manifest,
        ModuleChannel channel,
        Version hostSdkVersion)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(hostSdkVersion);

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(manifest.Id))
        {
            errors.Add("Id is required.");
        }
        else if (!ModuleIdPattern().IsMatch(manifest.Id))
        {
            errors.Add("Id must be a lowercase reverse-DNS identifier.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Name))
        {
            errors.Add("Name is required.");
        }

        if (!Version.TryParse(manifest.Version, out _))
        {
            errors.Add("Version must be a valid version number.");
        }

        if (!Version.TryParse(manifest.SdkVersion, out var sdkVersion))
        {
            errors.Add("SDK version must be a valid version number.");
        }
        else if (sdkVersion.Major != hostSdkVersion.Major)
        {
            errors.Add($"SDK major version {sdkVersion.Major} is not compatible with host SDK {hostSdkVersion.Major}.");
        }

        if (string.IsNullOrWhiteSpace(manifest.EntryAssembly))
        {
            errors.Add("EntryAssembly is required.");
        }

        if (string.IsNullOrWhiteSpace(manifest.EntryType))
        {
            errors.Add("EntryType is required.");
        }

        if (!manifest.Channels.Contains(channel))
        {
            errors.Add($"Module does not declare channel {channel}.");
        }

        foreach (var permission in manifest.Permissions)
        {
            if (!ModulePermissions.All.Contains(permission))
            {
                errors.Add($"Unknown permission: {permission}.");
            }
        }

        if (channel == ModuleChannel.Store)
        {
            if (!manifest.StoreSafe)
            {
                errors.Add("Module is not marked storeSafe.");
            }

            if (manifest.Permissions.Contains(ModulePermissions.Elevation))
            {
                errors.Add("Store channel does not allow the elevation permission.");
            }
        }

        return errors;
    }
}
