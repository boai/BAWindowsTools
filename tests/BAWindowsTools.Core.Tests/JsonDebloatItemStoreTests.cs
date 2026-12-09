using BAWindowsTools.Core.Debloat;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Tests;

public sealed class JsonDebloatItemStoreTests
{
    [Fact]
    public async Task Loads_items_from_json()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "debloat.json");
            await File.WriteAllTextAsync(path, ValidJson());

            var store = new JsonDebloatItemStore(path);
            var items = await store.GetItemsAsync();

            var item = Assert.Single(items);
            Assert.Equal("ads.startmenu", item.Id);
            Assert.Equal(CleanupRisk.Safe, item.Risk);
            var operation = Assert.Single(item.Apply);
            Assert.Equal(DebloatOperationKind.RegistrySet, operation.Kind);
            Assert.Equal(RegistryHiveKind.CurrentUser, operation.Hive);
            Assert.Equal("0", operation.Value);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_file_throws()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new JsonDebloatItemStore(Path.Combine(directory, "missing.json"));

            await Assert.ThrowsAsync<FileNotFoundException>(
                async () => await store.GetItemsAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Duplicate_ids_are_rejected()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "debloat.json");
            var item = SingleItemJson("duplicate.id");
            await File.WriteAllTextAsync(path, $$"""
                {
                  "schemaVersion": 1,
                  "items": [{{item}}, {{item}}]
                }
                """);

            var store = new JsonDebloatItemStore(path);

            await Assert.ThrowsAsync<InvalidDataException>(
                async () => await store.GetItemsAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Item_without_apply_operations_is_rejected()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "debloat.json");
            await File.WriteAllTextAsync(path, """
                {
                  "schemaVersion": 1,
                  "items": [
                    {
                      "id": "bad.item",
                      "name": "Bad",
                      "apply": [],
                      "restore": []
                    }
                  ]
                }
                """);

            var store = new JsonDebloatItemStore(path);

            await Assert.ThrowsAsync<InvalidDataException>(
                async () => await store.GetItemsAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Machine_hive_requires_elevation_flag()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "debloat.json");
            await File.WriteAllTextAsync(path, """
                {
                  "schemaVersion": 1,
                  "items": [
                    {
                      "id": "machine.item",
                      "name": "Machine",
                      "requiresElevation": false,
                      "apply": [
                        {
                          "kind": "RegistrySet",
                          "hive": "LocalMachine",
                          "path": "Software\\Test",
                          "name": "Value",
                          "valueType": "Dword",
                          "value": "0"
                        }
                      ],
                      "restore": [
                        {
                          "kind": "RegistrySet",
                          "hive": "LocalMachine",
                          "path": "Software\\Test",
                          "name": "Value",
                          "valueType": "Dword",
                          "value": "1"
                        }
                      ]
                    }
                  ]
                }
                """);

            var store = new JsonDebloatItemStore(path);

            await Assert.ThrowsAsync<InvalidDataException>(
                async () => await store.GetItemsAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string ValidJson()
    {
        return """
            {
              "schemaVersion": 1,
              "itemsetVersion": "2026.12.1",
              "items": [
                {
                  "id": "ads.startmenu",
                  "name": "开始菜单推荐",
                  "risk": "Safe",
                  "storeSafe": true,
                  "apply": [
                    {
                      "kind": "RegistrySet",
                      "hive": "CurrentUser",
                      "path": "Software\\Test",
                      "name": "Value",
                      "valueType": "Dword",
                      "value": "0"
                    }
                  ],
                  "restore": [
                    {
                      "kind": "RegistrySet",
                      "hive": "CurrentUser",
                      "path": "Software\\Test",
                      "name": "Value",
                      "valueType": "Dword",
                      "value": "1"
                    }
                  ],
                  "verify": [
                    {
                      "hive": "CurrentUser",
                      "path": "Software\\Test",
                      "name": "Value",
                      "valueType": "Dword",
                      "expectedValue": "0"
                    }
                  ]
                }
              ]
            }
            """;
    }

    private static string SingleItemJson(string id)
    {
        return $$"""
            {
              "id": "{{id}}",
              "name": "Duplicate",
              "apply": [
                {
                  "kind": "RegistrySet",
                  "hive": "CurrentUser",
                  "path": "Software\\Test",
                  "name": "Value",
                  "valueType": "Dword",
                  "value": "0"
                }
              ],
              "restore": [
                {
                  "kind": "RegistrySet",
                  "hive": "CurrentUser",
                  "path": "Software\\Test",
                  "name": "Value",
                  "valueType": "Dword",
                  "value": "1"
                }
              ]
            }
            """;
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-debloat-store-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
