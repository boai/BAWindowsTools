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
        var itemDirectory = GetItemDirectory(id);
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
        await RestoreAsync(id, QuarantineRestoreMode.FailIfExists, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<string> RestoreAsync(
        Guid id,
        QuarantineRestoreMode mode,
        CancellationToken cancellationToken = default)
    {
        var item = await ReadItemAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Quarantine item {id} was not found.");

        var originalDirectory = Path.GetDirectoryName(item.OriginalPath);
        if (!string.IsNullOrEmpty(originalDirectory))
        {
            Directory.CreateDirectory(originalDirectory);
        }

        var destination = item.OriginalPath;
        if (PathOccupied(destination))
        {
            if (mode == QuarantineRestoreMode.Rename)
            {
                destination = FindAvailableRestorePath(destination);
            }
            else
            {
                throw new QuarantineRestoreConflictException(destination);
            }
        }

        if (!File.Exists(item.QuarantinedPath))
        {
            throw new FileNotFoundException("Quarantined file was not found.", item.QuarantinedPath);
        }

        MoveOrCopy(item.QuarantinedPath, destination);

        var itemDirectory = GetItemDirectory(id);
        if (Directory.Exists(itemDirectory))
        {
            Directory.Delete(itemDirectory, recursive: true);
        }

        return destination;
    }

    public ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var itemDirectory = GetItemDirectory(id);
        if (!Directory.Exists(itemDirectory))
        {
            return ValueTask.FromResult(false);
        }

        Directory.Delete(itemDirectory, recursive: true);
        return ValueTask.FromResult(true);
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
        if (!Directory.Exists(QuarantineRoot))
        {
            return 0;
        }

        var purged = 0;

        foreach (var directory in Directory.EnumerateDirectories(QuarantineRoot).ToArray())
        {
            var manifestPath = Path.Combine(directory, ManifestFileName);
            var item = await ReadManifestAsync(manifestPath, cancellationToken).ConfigureAwait(false);
            if (item is null || item.QuarantinedAtUtc >= olderThanUtc)
            {
                continue;
            }

            Directory.Delete(directory, recursive: true);
            purged++;
        }

        return purged;
    }

    private string GetItemDirectory(Guid id) => Path.Combine(QuarantineRoot, id.ToString("N"));

    private static bool PathOccupied(string path) => File.Exists(path) || Directory.Exists(path);

    private static string FindAvailableRestorePath(string originalPath)
    {
        var directory = Path.GetDirectoryName(originalPath) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(originalPath);
        var extension = Path.GetExtension(originalPath);

        var index = 1;
        while (true)
        {
            var candidate = Path.Combine(directory, $"{name} ({index}){extension}");
            if (!PathOccupied(candidate))
            {
                return candidate;
            }

            index++;
        }
    }

    private ValueTask<QuarantineItem?> ReadItemAsync(Guid id, CancellationToken cancellationToken)
    {
        var manifestPath = Path.Combine(GetItemDirectory(id), ManifestFileName);
        return ReadManifestAsync(manifestPath, cancellationToken);
    }

    private static async ValueTask<QuarantineItem?> ReadManifestAsync(
        string manifestPath,
        CancellationToken cancellationToken)
    {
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
