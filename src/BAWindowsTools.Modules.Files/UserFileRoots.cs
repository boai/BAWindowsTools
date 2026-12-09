namespace BAWindowsTools.Modules.Files;

public static class UserFileRoots
{
    public static IReadOnlyList<string> GetDefault()
    {
        var roots = new List<string>();
        Add(roots, Environment.SpecialFolder.MyPictures);
        Add(roots, Environment.SpecialFolder.MyDocuments);
        Add(roots, Environment.SpecialFolder.MyMusic);
        Add(roots, Environment.SpecialFolder.MyVideos);
        Add(roots, Environment.SpecialFolder.DesktopDirectory);

        var downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads");
        if (Directory.Exists(downloads))
        {
            roots.Add(downloads);
        }

        var comparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

        var distinct = roots
            .Where(Directory.Exists)
            .Distinct(comparer)
            .ToArray();

        return distinct.Length > 0
            ? distinct
            : [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)];
    }

    private static void Add(List<string> roots, Environment.SpecialFolder folder)
    {
        var path = Environment.GetFolderPath(folder);
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            roots.Add(path);
        }
    }
}
