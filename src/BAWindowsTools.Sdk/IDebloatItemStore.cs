namespace BAWindowsTools.Sdk;

public interface IDebloatItemStore
{
    ValueTask<IReadOnlyList<DebloatItem>> GetItemsAsync(CancellationToken cancellationToken = default);
}
