using System.Text.Json;
using System.Text.Json.Serialization;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Modules.Debloat;

public sealed class DebloatService : IDebloatService
{
    public const string ModuleId = "com.bawindowstools.debloat";
    public const string RestoreUndoKind = "debloat.restore";
    public const string ReapplyUndoKind = "debloat.reapply";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public DebloatService(
        IDebloatItemStore itemStore,
        IRegistryService registry,
        IChangeJournal changeJournal,
        IPlatformInfo platform,
        ModuleChannel channel,
        IModuleLogger logger)
    {
        ItemStore = itemStore ?? throw new ArgumentNullException(nameof(itemStore));
        Registry = registry ?? throw new ArgumentNullException(nameof(registry));
        ChangeJournal = changeJournal ?? throw new ArgumentNullException(nameof(changeJournal));
        Platform = platform ?? throw new ArgumentNullException(nameof(platform));
        Channel = channel;
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ChangeJournal.RegisterUndoHandler(RestoreUndoKind, RestoreCapturedValuesAsync);
        ChangeJournal.RegisterUndoHandler(ReapplyUndoKind, ReapplyItemAsync);
    }

    public IDebloatItemStore ItemStore { get; }

    public IRegistryService Registry { get; }

    public IChangeJournal ChangeJournal { get; }

    public IPlatformInfo Platform { get; }

    public ModuleChannel Channel { get; }

    public IModuleLogger Logger { get; }

    public async ValueTask<IReadOnlyList<DebloatItem>> GetItemsAsync(
        CancellationToken cancellationToken = default)
    {
        var items = await ItemStore.GetItemsAsync(cancellationToken).ConfigureAwait(false);
        return items.Where(IsApplicable).ToArray();
    }

    public ValueTask<IReadOnlyList<DebloatItemStateResult>> GetStatesAsync(
        CancellationToken cancellationToken = default)
    {
        // 逐项读取注册表状态，放到线程池执行，避免阻塞 UI 线程。
        return new ValueTask<IReadOnlyList<DebloatItemStateResult>>(
            Task.Run(() => GetStatesCoreAsync(cancellationToken), cancellationToken));
    }

    private async Task<IReadOnlyList<DebloatItemStateResult>> GetStatesCoreAsync(
        CancellationToken cancellationToken)
    {
        var items = await GetItemsAsync(cancellationToken).ConfigureAwait(false);
        var results = new List<DebloatItemStateResult>(items.Count);

        foreach (var item in items)
        {
            if (item.Verify.Count == 0)
            {
                results.Add(new DebloatItemStateResult(item, DebloatItemState.Unknown));
                continue;
            }

            var matches = item.Verify.Count(Matches);
            var state = matches == item.Verify.Count
                ? DebloatItemState.Applied
                : matches == 0
                    ? DebloatItemState.NotApplied
                    : DebloatItemState.Mixed;

            results.Add(new DebloatItemStateResult(item, state));
        }

        return results;
    }

    public ValueTask<DebloatResult> ApplyAsync(
        IReadOnlyList<DebloatItem> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        // 注册表写入与校验放到线程池执行，避免阻塞 UI。
        return new ValueTask<DebloatResult>(
            Task.Run(() => ApplyCoreAsync(items, cancellationToken), cancellationToken));
    }

    private async Task<DebloatResult> ApplyCoreAsync(
        IReadOnlyList<DebloatItem> items,
        CancellationToken cancellationToken)
    {
        var applied = 0;
        var failed = 0;
        var changeRecordIds = new List<Guid>();

        foreach (var item in items.Where(IsApplicable))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var undoValues = new List<RegistryUndoValue>();

            try
            {
                foreach (var operation in item.Apply)
                {
                    var before = Registry.ReadValue(operation.Hive, operation.Path, operation.Name ?? string.Empty);
                    undoValues.Add(new RegistryUndoValue(
                        operation.Hive,
                        operation.Path,
                        operation.Name ?? string.Empty,
                        before));
                    ApplyOperation(operation);
                }

                if (!VerifyItem(item))
                {
                    throw new InvalidOperationException(
                        $"Verification failed after applying debloat item '{item.Id}'.");
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                RestoreCapturedValues(undoValues);
                failed++;
                Logger.Warn($"Failed to apply debloat item '{item.Id}': {exception.Message}");
                continue;
            }

            var record = new ChangeRecord
            {
                ModuleId = ModuleId,
                Action = "debloat.apply",
                Target = item.Id,
                Before = item.Name,
                After = "applied",
                UndoKind = RestoreUndoKind,
                UndoPayload = JsonSerializer.Serialize(undoValues, JsonOptions)
            };

            await ChangeJournal.RecordAsync(record, cancellationToken).ConfigureAwait(false);
            changeRecordIds.Add(record.Id);
            applied++;
        }

        return new DebloatResult(applied, failed, changeRecordIds);
    }

    public ValueTask<DebloatResult> RestoreAsync(
        IReadOnlyList<DebloatItem> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        // 注册表还原放到线程池执行，避免阻塞 UI。
        return new ValueTask<DebloatResult>(
            Task.Run(() => RestoreCoreAsync(items, cancellationToken), cancellationToken));
    }

    private async Task<DebloatResult> RestoreCoreAsync(
        IReadOnlyList<DebloatItem> items,
        CancellationToken cancellationToken)
    {
        var applied = 0;
        var failed = 0;
        var changeRecordIds = new List<Guid>();

        foreach (var item in items.Where(IsApplicable))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                foreach (var operation in item.Restore)
                {
                    ApplyOperation(operation);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed++;
                Logger.Warn($"Failed to restore debloat item '{item.Id}': {exception.Message}");
                continue;
            }

            var record = new ChangeRecord
            {
                ModuleId = ModuleId,
                Action = "debloat.restore",
                Target = item.Id,
                Before = "applied",
                After = "restored",
                UndoKind = ReapplyUndoKind,
                UndoPayload = item.Id
            };

            await ChangeJournal.RecordAsync(record, cancellationToken).ConfigureAwait(false);
            changeRecordIds.Add(record.Id);
            applied++;
        }

        return new DebloatResult(applied, failed, changeRecordIds);
    }

    private bool IsApplicable(DebloatItem item)
    {
        if (item.Risk == CleanupRisk.Protected)
        {
            return false;
        }

        var usesMachine = item.Apply
            .Concat(item.Restore)
            .Any(operation => operation.Hive == RegistryHiveKind.LocalMachine);

        if (Channel == ModuleChannel.Store &&
            (!item.StoreSafe || item.RequiresElevation || usesMachine))
        {
            return false;
        }

        return true;
    }

    private bool VerifyItem(DebloatItem item)
    {
        return item.Verify.Count == 0 || item.Verify.All(Matches);
    }

    private bool Matches(DebloatCheck check)
    {
        var value = Registry.ReadValue(check.Hive, check.Path, check.Name);
        return value is not null &&
            string.Equals(value.Value, check.ExpectedValue, StringComparison.Ordinal);
    }

    private void ApplyOperation(DebloatOperation operation)
    {
        switch (operation.Kind)
        {
            case DebloatOperationKind.RegistrySet:
                if (string.IsNullOrWhiteSpace(operation.Name) || operation.Value is null)
                {
                    throw new InvalidOperationException(
                        "RegistrySet requires a value name and value.");
                }

                Registry.WriteValue(
                    operation.Hive,
                    operation.Path,
                    operation.Name,
                    new RegistryValue(operation.ValueType, operation.Value));
                break;

            case DebloatOperationKind.RegistryDelete:
                if (string.IsNullOrWhiteSpace(operation.Name))
                {
                    throw new InvalidOperationException(
                        "RegistryDelete requires a value name.");
                }

                Registry.DeleteValue(operation.Hive, operation.Path, operation.Name);
                break;

            default:
                throw new NotSupportedException(
                    $"Unsupported debloat operation kind: {operation.Kind}.");
        }
    }

    private ValueTask RestoreCapturedValuesAsync(
        ChangeRecord record,
        CancellationToken cancellationToken)
    {
        var values = JsonSerializer.Deserialize<List<RegistryUndoValue>>(
            record.UndoPayload ?? "[]",
            JsonOptions) ?? [];

        RestoreCapturedValues(values);
        return ValueTask.CompletedTask;
    }

    private async ValueTask ReapplyItemAsync(
        ChangeRecord record,
        CancellationToken cancellationToken)
    {
        var itemId = record.UndoPayload;
        if (string.IsNullOrWhiteSpace(itemId))
        {
            throw new InvalidOperationException("Reapply record has no debloat item id.");
        }

        var items = await ItemStore.GetItemsAsync(cancellationToken).ConfigureAwait(false);
        var item = items.FirstOrDefault(candidate => candidate.Id == itemId)
            ?? throw new InvalidOperationException($"Debloat item '{itemId}' was not found.");

        foreach (var operation in item.Apply)
        {
            ApplyOperation(operation);
        }
    }

    private void RestoreCapturedValues(IReadOnlyList<RegistryUndoValue> values)
    {
        foreach (var value in values)
        {
            try
            {
                if (value.Before is null)
                {
                    Registry.DeleteValue(value.Hive, value.Path, value.Name);
                }
                else
                {
                    Registry.WriteValue(value.Hive, value.Path, value.Name, value.Before);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Logger.Warn(
                    $"Failed to restore registry value '{value.Path}\\{value.Name}': {exception.Message}");
            }
        }
    }

    private sealed record RegistryUndoValue(
        RegistryHiveKind Hive,
        string Path,
        string Name,
        RegistryValue? Before);
}
