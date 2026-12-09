using System.Diagnostics;

namespace BAWindowsTools.App.Services;

public interface IUserShell
{
    void OpenUrl(string url);

    void OpenFolder(string path);
}

public sealed class UserShell : IUserShell
{
    public void OpenUrl(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("只允许打开 HTTP/HTTPS 链接。", nameof(url));
        }

        Start(url);
    }

    public void OpenFolder(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Start(path);
    }

    private static void Start(string target)
    {
        using var process = Process.Start(new ProcessStartInfo(target)
        {
            UseShellExecute = true
        });
    }
}

public static class UserFolders
{
    public static string GetDownloadsDirectory()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, "Downloads", "BAWindowsTools Updates");
    }
}
