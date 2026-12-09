namespace BAWindowsTools.Core.Updates;

/// <summary>
/// 更新源当前没有任何可用发布版本。
/// </summary>
public sealed class UpdateNotAvailableException : Exception
{
    public UpdateNotAvailableException(string message)
        : base(message)
    {
    }
}
