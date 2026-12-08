using System.Text.Json;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Quarantine;

public sealed class FileQuarantineService : IQuarantineService
{
    private const string ManifestFileName = "manifest.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public FileQuarantineService(string quarantineRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(quarantineRoot);
        QuarantineRoot = Path.GetFullPath(quarantineRoot);
    }

    public string QuarantineRoot { get; }

    public async ValueTask<QuarantineItem> QuarantineAsync(
        string path,
        string moduleId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Source file was not found.", path);
        }

        var id = Guid.NewGuid();
        var itemDirectory = Path.Combine(QuarantineRoot, id.ToString("N"));
        Directory.CreateDirectory(itemDirectory);

        var destination = Path.Combine(itemDirectory, Path.GetFileName(path));
        MoveOrCopy(path, destination);

        var item = new QuarantineItem
        {
            Id = id,
            OriginalPath = Path.GetFullPath(path),
            QuarantinedPath = destination,
            ModuleId = moduleId,
            SizeBytes = new FileInfo(destination).Length,
            QuarantinedAtUtc = DateTimeOffset.UtcNow
        };

        await WriteManifestAsync(item, cancellationToken).ConfigureAwait(false);
        return item;
    }

    public async ValueTask RestoreAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var item = await ReadItemAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Quarantine item {id} was not found.");

        var originalDirectory = Path.GetDirectoryName(item.OriginalPath);
        if (!string.IsNullOrEmpty(originalDirectory))
        {
            Directory.CreateDirectory(originalDirectory);
        }

        if (File.Exists(item.OriginalPath))
        {
            throw new IOException($"Restore target already exists: {item.OriginalPath}");
        }

        if (!File.Exists(item.QuarantinedPath))
        {
            throw new FileNotFoundException("Quarantined file was not found.", item.QuarantinedPath);
        }

        MoveOrCopy(item.QuarantinedPath, item.OriginalPath);

        var itemDirectory = Path.GetDirectoryName(item.QuarantinedPath);
        if (!string.IsNullOrEmpty(itemDirectory) && Directory.Exists(itemDirectory))
        {
            Directory.Delete(itemDirectory, recursive: true);
        }
    }

    public async ValueTask<IReadOnlyList<QuarantineItem>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(QuarantineRoot))
        {
            return [];
        }

        var items = new List<QuarantineItem>();

        foreach (var directory in Directory.EnumerateDirectories(QuarantineRoot))
        {
            var manifestPath = Path.Combine(directory, ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                continue;
            }

            var json = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
            var item = JsonSerializer.Deserialize<QuarantineItem>(json, JsonOptions);
            if (item is not null)
            {
                items.Add(item);
            }
        }

        return items.OrderByDescending(item => item.QuarantinedAtUtc).ToArray();
    }

    public async ValueTask<int> PurgeAsync(
        DateTimeOffset olderThanUtc,
        CancellationToken cancellationToken = default)
    {
        var items = await ListAsync(cancellationToken).ConfigureAwait(false);
        var purged = 0;

        foreach (var item in items)
        {
            if (item.QuarantinedAtUtc >= olderThanUtc)
            {
                continue;
            }

            var itemDirectory = Path.GetDirectoryName(item.QuarantinedPath);
            if (!string.IsNullOrEmpty(itemDirectory) && Directory.Exists(itemDirectory))
            {
                Directory.Delete(itemDirectory, recursive: true);
                purged++;
            }
        }

        return purged;
    }

    private async ValueTask<QuarantineItem?> ReadItemAsync(Guid id, CancellationToken cancellationToken)
    {
        var manifestPath = Path.Combine(
            QuarantineRoot,
            id.ToString("N"),
            ManifestFileName);

        if (!File.Exists(manifestPath))
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<QuarantineItem>(json, JsonOptions);
    }

    private async ValueTask WriteManifestAsync(QuarantineItem item, CancellationToken cancellationToken)
    {
        var itemDirectory = Path.GetDirectoryName(item.QuarantinedPath)
            ?? throw new InvalidOperationException("Quarantine item has no directory.");
        var manifestPath = Path.Combine(itemDirectory, ManifestFileName);
        var json = JsonSerializer.Serialize(item, JsonOptions);
        await File.WriteAllTextAsync(manifestPath, json, cancellationToken).ConfigureAwait(false);
    }

    private static void MoveOrCopy(string source, string destination)
    {
        var sourceRoot = Path.GetPathRoot(Path.GetFullPath(source));
        var destinationRoot = Path.GetPathRoot(Path.GetFullPath(destination));

        if (string.Equals(sourceRoot, destinationRoot, StringComparison.OrdinalIgnoreCase))
        {
            File.Move(source, destination);
            return;
        }

        File.Copy(source, destination, overwrite: false);
        File.Delete(source);
    }
}
