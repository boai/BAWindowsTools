using System.Security.Cryptography;
using System.Text;

namespace BAWindowsTools.Core.Ipc;

public static class HelperPipeNames
{
    public static string Default { get; } = CreateDefault();

    private static string CreateDefault()
    {
        var user = Environment.UserName;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user)))[..8]
            .ToLowerInvariant();
        return $"bawt.helper.{hash}";
    }
}
