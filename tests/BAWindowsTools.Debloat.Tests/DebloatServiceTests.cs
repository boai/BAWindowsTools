using BAWindowsTools.Core.ChangeJournal;
using BAWindowsTools.Modules.Debloat;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Debloat.Tests;

public sealed class DebloatServiceTests
{
    private static readonly IPlatformInfo Platform = new StubPlatform();
    private static readonly IModuleLogger Logger = new StubLogger();

    [Fact]
    public async Task Apply_sets_value_records_change_and_undo_restores_absence()
    {
        var root = CreateTempDirectory();
        try
        {
            var item = CreateItem();
            var registry = new FakeRegistryService();
            var journal = new FileChangeJournal(Path.Combine(root, "changes.jsonl"));
            var service = new DebloatService(
                new FakeStore([item]),
                registry,
                journal,
                Platform,
                ModuleChannel.Full,
                Logger);

            var items = await service.GetItemsAsync();
            var result = await service.ApplyAsync(items);

            Assert.Equal(1, result.AppliedItems);
            Assert.Equal(0, result.FailedItems);
            Assert.Equal("0", registry.ReadValue(RegistryHiveKind.CurrentUser, "Software\\Test", "Value")!.Value);

            var record = Assert.Single(await journal.ListAsync());
            Assert.True(await journal.UndoAsync(record.Id));
            Assert.Null(registry.ReadValue(RegistryHiveKind.CurrentUser, "Software\\Test", "Value"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Restore_writes_defaults_and_undo_reapplies()
    {
        var root = CreateTempDirectory();
        try
        {
            var item = CreateItem();
            var registry = new FakeRegistryService();
            var journal = new FileChangeJournal(Path.Combine(root, "changes.jsonl"));
            var service = new DebloatService(
                new FakeStore([item]),
                registry,
                journal,
                Platform,
                ModuleChannel.Full,
                Logger);

            await service.ApplyAsync([item]);
            var restoreResult = await service.RestoreAsync([item]);

            Assert.Equal(1, restoreResult.AppliedItems);
            Assert.Equal("1", registry.ReadValue(RegistryHiveKind.CurrentUser, "Software\\Test", "Value")!.Value);

            var restoreRecord = (await journal.ListAsync()).Last();
            Assert.True(await journal.UndoAsync(restoreRecord.Id));
            Assert.Equal("0", registry.ReadValue(RegistryHiveKind.CurrentUser, "Software\\Test", "Value")!.Value);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Store_channel_filters_non_store_safe_and_elevated_items()
    {
        var root = CreateTempDirectory();
        try
        {
            var safe = CreateItem(id: "safe.item");
            var notStoreSafe = CreateItem(id: "not.store.safe", storeSafe: false);
            var elevated = CreateItem(id: "elevated.item", requiresElevation: true, storeSafe: false);
            var registry = new FakeRegistryService();
            var journal = new FileChangeJournal(Path.Combine(root, "changes.jsonl"));
            var service = new DebloatService(
                new FakeStore([safe, notStoreSafe, elevated]),
                registry,
                journal,
                Platform,
                ModuleChannel.Store,
                Logger);

            var items = await service.GetItemsAsync();
            var result = await service.ApplyAsync([safe, notStoreSafe, elevated]);

            var item = Assert.Single(items);
            Assert.Equal("safe.item", item.Id);
            Assert.Equal(1, result.AppliedItems);
            Assert.Equal("0", registry.ReadValue(RegistryHiveKind.CurrentUser, "Software\\Test", "Value")!.Value);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task States_report_applied_not_applied_and_mixed()
    {
        var root = CreateTempDirectory();
        try
        {
            var item = CreateItem();
            var registry = new FakeRegistryService();
            var journal = new FileChangeJournal(Path.Combine(root, "changes.jsonl"));
            var service = new DebloatService(
                new FakeStore([item]),
                registry,
                journal,
                Platform,
                ModuleChannel.Full,
                Logger);

            var notApplied = Assert.Single(await service.GetStatesAsync());
            Assert.Equal(DebloatItemState.NotApplied, notApplied.State);

            registry.WriteValue(
                RegistryHiveKind.CurrentUser,
                "Software\\Test",
                "Value",
                new RegistryValue(RegistryValueType.Dword, "0"));

            var applied = Assert.Single(await service.GetStatesAsync());
            Assert.Equal(DebloatItemState.Applied, applied.State);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static DebloatItem CreateItem(
        string id = "ads.test",
        bool storeSafe = true,
        bool requiresElevation = false)
    {
        return new DebloatItem
        {
            Id = id,
            Name = id,
            Risk = CleanupRisk.Safe,
            StoreSafe = storeSafe,
            RequiresElevation = requiresElevation,
            Apply =
            [
                new DebloatOperation
                {
                    Kind = DebloatOperationKind.RegistrySet,
                    Hive = RegistryHiveKind.CurrentUser,
                    Path = "Software\\Test",
                    Name = "Value",
                    ValueType = RegistryValueType.Dword,
                    Value = "0"
                }
            ],
            Restore =
            [
                new DebloatOperation
                {
                    Kind = DebloatOperationKind.RegistrySet,
                    Hive = RegistryHiveKind.CurrentUser,
                    Path = "Software\\Test",
                    Name = "Value",
                    ValueType = RegistryValueType.Dword,
                    Value = "1"
                }
            ],
            Verify =
            [
                new DebloatCheck
                {
                    Hive = RegistryHiveKind.CurrentUser,
                    Path = "Software\\Test",
                    Name = "Value",
                    ValueType = RegistryValueType.Dword,
                    ExpectedValue = "0"
                }
            ]
        };
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-debloat-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private sealed class FakeStore : IDebloatItemStore
    {
        private readonly IReadOnlyList<DebloatItem> _items;

        public FakeStore(IReadOnlyList<DebloatItem> items)
        {
            _items = items;
        }

        public ValueTask<IReadOnlyList<DebloatItem>> GetItemsAsync(CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items);
    }

    private sealed class FakeRegistryService : IRegistryService
    {
        private readonly Dictionary<string, RegistryValue> _values = new(StringComparer.OrdinalIgnoreCase);

        public RegistryValue? ReadValue(RegistryHiveKind hive, string path, string name)
            => _values.TryGetValue(Key(hive, path, name), out var value) ? value : null;

        public void WriteValue(RegistryHiveKind hive, string path, string name, RegistryValue value)
            => _values[Key(hive, path, name)] = value;

        public void DeleteValue(RegistryHiveKind hive, string path, string name)
            => _values.Remove(Key(hive, path, name));

        public bool KeyExists(RegistryHiveKind hive, string path)
        {
            var prefix = $"{hive}\\{path}\\";
            return _values.Keys.Any(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }

        private static string Key(RegistryHiveKind hive, string path, string name)
            => $"{hive}\\{path}\\{name}";
    }

    private sealed class StubPlatform : IPlatformInfo
    {
        public string OsDescription => "test platform";

        public Version OsVersion => new(10, 0, 22621);

        public bool IsWindows => false;
    }

    private sealed class StubLogger : IModuleLogger
    {
        public void Info(string message)
        {
        }

        public void Warn(string message)
        {
        }

        public void Error(string message, Exception? exception = null)
        {
        }
    }
}
