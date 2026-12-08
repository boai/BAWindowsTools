using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.ChangeJournal;

public sealed class FileChangeJournal : IChangeJournal
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<string, Func<ChangeRecord, CancellationToken, ValueTask>> _handlers = new(StringComparer.Ordinal);

    public FileChangeJournal(string filePath)
    {
        FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
    }

    public string FilePath { get; }

    public async ValueTask<ChangeRecord> RecordAsync(
        ChangeRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureDirectory();
            var line = JsonSerializer.Serialize(record, JsonOptions);
            await File.AppendAllTextAsync(
                FilePath,
                line + Environment.NewLine,
                Encoding.UTF8,
                cancellationToken).ConfigureAwait(false);
            return record;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask<IReadOnlyList<ChangeRecord>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ReadAllAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask<bool> UndoAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var records = (await ReadAllAsync(cancellationToken).ConfigureAwait(false)).ToList();
            var index = records.FindIndex(record => record.Id == id);
            if (index < 0)
            {
                return false;
            }

            var record = records[index];
            if (!_handlers.TryGetValue(record.UndoKind, out var handler))
            {
                throw new InvalidOperationException(
                    $"No undo handler is registered for '{record.UndoKind}'.");
            }

            await handler(record, cancellationToken).ConfigureAwait(false);
            records[index] = record with { Status = ChangeStatus.Undone };
            await WriteAllAsync(records, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void RegisterUndoHandler(
        string kind,
        Func<ChangeRecord, CancellationToken, ValueTask> handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(handler);
        _handlers[kind] = handler;
    }

    private async ValueTask<IReadOnlyList<ChangeRecord>> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        var lines = await File.ReadAllLinesAsync(FilePath, cancellationToken).ConfigureAwait(false);
        var records = new List<ChangeRecord>(lines.Length);

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var record = JsonSerializer.Deserialize<ChangeRecord>(line, JsonOptions)
                ?? throw new InvalidDataException("Change journal contains an empty record.");
            records.Add(record);
        }

        return records;
    }

    private async ValueTask WriteAllAsync(
        IReadOnlyList<ChangeRecord> records,
        CancellationToken cancellationToken)
    {
        EnsureDirectory();
        var tempPath = FilePath + ".tmp";
        var contents = new StringBuilder();

        foreach (var record in records)
        {
            contents.AppendLine(JsonSerializer.Serialize(record, JsonOptions));
        }

        await File.WriteAllTextAsync(tempPath, contents.ToString(), Encoding.UTF8, cancellationToken)
            .ConfigureAwait(false);
        File.Move(tempPath, FilePath, overwrite: true);
    }

    private void EnsureDirectory()
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
