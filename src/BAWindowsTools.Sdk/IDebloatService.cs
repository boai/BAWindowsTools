namespace BAWindowsTools.Sdk;

public interface IDebloatService
{
    ValueTask<IReadOnlyList<DebloatItem>> GetItemsAsync(CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<DebloatItemStateResult>> GetStatesAsync(CancellationToken cancellationToken = default);

    ValueTask<DebloatResult> ApplyAsync(
        IReadOnlyList<DebloatItem> items,
        CancellationToken cancellationToken = default);

    ValueTask<DebloatResult> RestoreAsync(
        IReadOnlyList<DebloatItem> items,
        CancellationToken cancellationToken = default);
}
