using System.Text.Json;
using System.Text.Json.Serialization;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Debloat;

public sealed class JsonDebloatItemStore : IDebloatItemStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public JsonDebloatItemStore(string filePath)
    {
        FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
    }

    public string FilePath { get; }

    public async ValueTask<IReadOnlyList<DebloatItem>> GetItemsAsync(
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(FilePath))
        {
            throw new FileNotFoundException("Debloat items file was not found.", FilePath);
        }

        var json = await File.ReadAllTextAsync(FilePath, cancellationToken).ConfigureAwait(false);

        ItemFile? itemFile;
        try
        {
            itemFile = JsonSerializer.Deserialize<ItemFile>(json, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Debloat items file contains invalid JSON.", exception);
        }

        if (itemFile is null)
        {
            throw new InvalidDataException("Debloat items file is empty.");
        }

        if (itemFile.SchemaVersion != 1)
        {
            throw new InvalidDataException(
                $"Unsupported debloat items schema version {itemFile.SchemaVersion}.");
        }

        var items = itemFile.Items ?? [];
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Id) ||
                item.Apply.Count == 0 ||
                item.Restore.Count == 0)
            {
                throw new InvalidDataException(
                    "Each debloat item needs an id, apply operations and restore operations.");
            }

            if (!ids.Add(item.Id))
            {
                throw new InvalidDataException($"Duplicate debloat item id: {item.Id}.");
            }

            foreach (var operation in item.Apply.Concat(item.Restore))
            {
                if (string.IsNullOrWhiteSpace(operation.Path))
                {
                    throw new InvalidDataException(
                        $"Debloat item '{item.Id}' has an operation without a registry path.");
                }

                if (operation.Kind == DebloatOperationKind.RegistrySet &&
                    (string.IsNullOrWhiteSpace(operation.Name) || operation.Value is null))
                {
                    throw new InvalidDataException(
                        $"Debloat item '{item.Id}' has a RegistrySet operation without a name or value.");
                }

                if (operation.Kind == DebloatOperationKind.RegistryDelete &&
                    string.IsNullOrWhiteSpace(operation.Name))
                {
                    throw new InvalidDataException(
                        $"Debloat item '{item.Id}' has a RegistryDelete operation without a name.");
                }

                if (operation.Hive == RegistryHiveKind.LocalMachine && !item.RequiresElevation)
                {
                    throw new InvalidDataException(
                        $"Debloat item '{item.Id}' writes to LocalMachine but is not marked as requiring elevation.");
                }
            }

            foreach (var check in item.Verify)
            {
                if (string.IsNullOrWhiteSpace(check.Path) ||
                    string.IsNullOrWhiteSpace(check.Name) ||
                    string.IsNullOrEmpty(check.ExpectedValue))
                {
                    throw new InvalidDataException(
                        $"Debloat item '{item.Id}' has an invalid verification entry.");
                }
            }
        }

        return items;
    }

    private sealed record ItemFile
    {
        public int SchemaVersion { get; init; }

        public string? ItemsetVersion { get; init; }

        public IReadOnlyList<DebloatItem>? Items { get; init; }
    }
}
