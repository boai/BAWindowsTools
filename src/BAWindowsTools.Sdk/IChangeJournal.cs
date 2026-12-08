namespace BAWindowsTools.Sdk;

public interface IChangeJournal
{
    ValueTask<ChangeRecord> RecordAsync(ChangeRecord record, CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<ChangeRecord>> ListAsync(CancellationToken cancellationToken = default);

    ValueTask<bool> UndoAsync(Guid id, CancellationToken cancellationToken = default);

    void RegisterUndoHandler(string kind, Func<ChangeRecord, CancellationToken, ValueTask> handler);
}
