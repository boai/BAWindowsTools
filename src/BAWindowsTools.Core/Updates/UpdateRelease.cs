namespace BAWindowsTools.Core.Updates;

public sealed record UpdateRelease(
    SemanticVersion Version,
    string TagName,
    string Title,
    string Notes,
    string HtmlUrl,
    DateTimeOffset? PublishedAt,
    IReadOnlyList<UpdateAsset> Assets)
{
    public UpdateAsset? FindAsset(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Assets.FirstOrDefault(asset => string.Equals(asset.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
