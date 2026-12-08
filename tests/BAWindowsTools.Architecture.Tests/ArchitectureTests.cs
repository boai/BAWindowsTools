using System.Reflection;
using System.Runtime.InteropServices;

using BAWindowsTools.Core.Modules;
using BAWindowsTools.Modules.Cleaner;
using BAWindowsTools.Modules.Debloat;
using BAWindowsTools.Modules.Disk;
using BAWindowsTools.Modules.Photos;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Architecture.Tests;

public sealed class ArchitectureTests
{
    private static readonly Assembly[] ModuleAssemblies =
    [
        typeof(CleanerModule).Assembly,
        typeof(DebloatModule).Assembly,
        typeof(PhotosModule).Assembly,
        typeof(DiskModule).Assembly
    ];

    private static readonly string[] ModuleNames =
    [
        "BAWindowsTools.Modules.Cleaner",
        "BAWindowsTools.Modules.Debloat",
        "BAWindowsTools.Modules.Photos",
        "BAWindowsTools.Modules.Disk"
    ];

    [Fact]
    public void Modules_only_reference_sdk()
    {
        var forbidden = new HashSet<string>(StringComparer.Ordinal)
        {
            "BAWindowsTools.Core",
            "BAWindowsTools.App",
            "BAWindowsTools.Platform.Windows",
            "BAWindowsTools.Platform.Mac",
            "Avalonia",
            "Avalonia.Controls"
        };

        forbidden.UnionWith(ModuleNames);

        foreach (var assembly in ModuleAssemblies)
        {
            var references = assembly.GetReferencedAssemblies()
                .Select(reference => reference.Name)
                .OfType<string>()
                .ToArray();

            var violations = references.Where(forbidden.Contains).ToArray();
            Assert.True(
                violations.Length == 0,
                $"{assembly.GetName().Name} references forbidden assemblies: {string.Join(", ", violations)}");
        }
    }

    [Fact]
    public void Sdk_does_not_reference_ui_core_or_platform()
    {
        var references = typeof(IModule).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .OfType<string>()
            .ToArray();

        Assert.DoesNotContain("Avalonia", references);
        Assert.DoesNotContain("BAWindowsTools.Core", references);
        Assert.DoesNotContain("BAWindowsTools.Platform.Windows", references);
        Assert.DoesNotContain("BAWindowsTools.Platform.Mac", references);
    }

    [Fact]
    public void Core_does_not_reference_ui()
    {
        var references = typeof(ModuleHost).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .OfType<string>()
            .ToArray();

        Assert.DoesNotContain("Avalonia", references);
        Assert.DoesNotContain("BAWindowsTools.App", references);
    }

    [Fact]
    public void DllImport_is_only_used_by_windows_platform_assembly()
    {
        var assemblies = new[]
        {
            typeof(IModule).Assembly,
            typeof(ModuleHost).Assembly,
            typeof(CleanerModule).Assembly,
            typeof(DebloatModule).Assembly,
            typeof(PhotosModule).Assembly,
            typeof(DiskModule).Assembly,
            typeof(BAWindowsTools.Platform.Mac.MacPlatformInfo).Assembly
        };

        foreach (var assembly in assemblies)
        {
            foreach (var type in assembly.GetTypes())
            {
                foreach (var method in type.GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (method.GetCustomAttribute<DllImportAttribute>() is not null)
                    {
                        Assert.Fail(
                            $"{assembly.GetName().Name}.{type.FullName}.{method.Name} uses DllImport outside the Windows platform assembly.");
                    }
                }
            }
        }
    }
}
