using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class DebloatPageViewModelTests
{
    [Fact]
    public async Task Refresh_loads_items_and_selects_safe_by_default()
    {
        var fake = new FakeDebloatService();
        fake.Items.Add(CreateItem("safe.item", CleanupRisk.Safe));
        fake.Items.Add(CreateItem("caution.item", CleanupRisk.Caution));
        var viewModel = new DebloatPageViewModel(fake);

        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(2, viewModel.Items.Count);
        Assert.True(viewModel.Items[0].IsSelected);
        Assert.False(viewModel.Items[1].IsSelected);
        Assert.Equal("未启用", viewModel.Items[0].StateText);
        Assert.Contains("2", viewModel.SummaryText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_executes_selected_items_and_refreshes_state()
    {
        var fake = new FakeDebloatService();
        fake.Items.Add(CreateItem("safe.item", CleanupRisk.Safe));
        var viewModel = new DebloatPageViewModel(fake);
        await viewModel.RefreshCommand.ExecuteAsync(null);

        await viewModel.ApplyCommand.ExecuteAsync(null);

        var applied = Assert.Single(fake.AppliedItems);
        Assert.Equal("safe.item", applied.Id);
        Assert.Equal("已启用", viewModel.Items[0].StateText);
        Assert.Contains("应用", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_executes_selected_items_and_refreshes_state()
    {
        var fake = new FakeDebloatService();
        var item = CreateItem("safe.item", CleanupRisk.Safe);
        fake.Items.Add(item);
        fake.States[item.Id] = DebloatItemState.Applied;
        var viewModel = new DebloatPageViewModel(fake);
        await viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("已启用", viewModel.Items[0].StateText);

        await viewModel.RestoreCommand.ExecuteAsync(null);

        var restored = Assert.Single(fake.RestoredItems);
        Assert.Equal("safe.item", restored.Id);
        Assert.Equal("未启用", viewModel.Items[0].StateText);
        Assert.Contains("恢复", viewModel.StatusText, StringComparison.Ordinal);
    }

    private static DebloatItem CreateItem(string id, CleanupRisk risk)
    {
        return new DebloatItem
        {
            Id = id,
            Name = id,
            Risk = risk,
            StoreSafe = true,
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
            ],
            Description = "test item"
        };
    }

    private sealed class FakeDebloatService : IDebloatService
    {
        public List<DebloatItem> Items { get; } = [];

        public Dictionary<string, DebloatItemState> States { get; } = new(StringComparer.Ordinal);

        public List<DebloatItem> AppliedItems { get; } = [];

        public List<DebloatItem> RestoredItems { get; } = [];

        public ValueTask<IReadOnlyList<DebloatItem>> GetItemsAsync(
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IReadOnlyList<DebloatItem>>(Items);

        public ValueTask<IReadOnlyList<DebloatItemStateResult>> GetStatesAsync(
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<IReadOnlyList<DebloatItemStateResult>>(
                Items.Select(item => new DebloatItemStateResult(
                    item,
                    States.TryGetValue(item.Id, out var state)
                        ? state
                        : DebloatItemState.NotApplied))
                .ToArray());
        }

        public ValueTask<DebloatResult> ApplyAsync(
            IReadOnlyList<DebloatItem> items,
            CancellationToken cancellationToken = default)
        {
            AppliedItems.AddRange(items);
            foreach (var item in items)
            {
                States[item.Id] = DebloatItemState.Applied;
            }

            return ValueTask.FromResult(new DebloatResult(items.Count, 0, []));
        }

        public ValueTask<DebloatResult> RestoreAsync(
            IReadOnlyList<DebloatItem> items,
            CancellationToken cancellationToken = default)
        {
            RestoredItems.AddRange(items);
            foreach (var item in items)
            {
                States[item.Id] = DebloatItemState.NotApplied;
            }

            return ValueTask.FromResult(new DebloatResult(items.Count, 0, []));
        }
    }
}
