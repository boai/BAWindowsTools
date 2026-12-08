namespace BAWindowsTools.Sdk;

public interface IQuarantineService
{
    ValueTask<QuarantineItem> QuarantineAsync(string path, string moduleId, CancellationToken cancellationToken = default);

    ValueTask RestoreAsync(Guid id, CancellationToken cancellationToken = default);

    ValueTask<IReadOnlyList<QuarantineItem>> ListAsync(CancellationToken cancellationToken = default);

    ValueTask<int> PurgeAsync(DateTimeOffset olderThanUtc, CancellationToken cancellationToken = default);
}
