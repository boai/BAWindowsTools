using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class CleanerPageViewModelTests
{
    [Fact]
    public async Task Scan_populates_rules_and_selects_safe_rules_by_default()
    {
        var fake = new FakeCleanerService
        {
            ScanResult = new CleanupScanResult(
                [
                    new CleanupRuleScanResult(CreateRule("safe.rule", CleanupRisk.Safe), 3, 300, []),
                    new CleanupRuleScanResult(CreateRule("caution.rule", CleanupRisk.Caution), 2, 200, [])
                ],
                5,
                500)
        };
        var viewModel = new CleanerPageViewModel(fake);

        await viewModel.ScanCommand.ExecuteAsync(null);

        Assert.Equal(2, viewModel.Rules.Count);
        Assert.True(viewModel.Rules[0].IsSelected);
        Assert.False(viewModel.Rules[1].IsSelected);
        Assert.True(viewModel.HasResults);
        Assert.Contains("500", viewModel.SummaryText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Clean_executes_selected_rules_and_removes_results()
    {
        var rule = CreateRule("safe.rule", CleanupRisk.Safe);
        var fake = new FakeCleanerService
        {
            ScanResult = new CleanupScanResult([new CleanupRuleScanResult(rule, 2, 1024, [])], 2, 1024),
            ExecutionResult = new CleanupExecutionResult(2, 1024, 0, [], [])
        };
        var viewModel = new CleanerPageViewModel(fake);
        await viewModel.ScanCommand.ExecuteAsync(null);

        await viewModel.CleanCommand.ExecuteAsync(null);

        Assert.NotNull(fake.ExecutedRules);
        var executed = Assert.Single(fake.ExecutedRules!);
        Assert.Equal(rule.Id, executed.Id);
        Assert.Empty(viewModel.Rules);
        Assert.Contains("已隔离", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Clean_with_nothing_selected_does_not_execute()
    {
        var rule = CreateRule("caution.rule", CleanupRisk.Caution);
        var fake = new FakeCleanerService
        {
            ScanResult = new CleanupScanResult([new CleanupRuleScanResult(rule, 1, 100, [])], 1, 100)
        };
        var viewModel = new CleanerPageViewModel(fake);
        await viewModel.ScanCommand.ExecuteAsync(null);

        await viewModel.CleanCommand.ExecuteAsync(null);

        Assert.Null(fake.ExecutedRules);
    }

    private static CleanupRule CreateRule(string id, CleanupRisk risk)
    {
        return new CleanupRule
        {
            Id = id,
            Name = id,
            Risk = risk,
            Roots = ["%TEMP%"],
            IncludePatterns = ["*"],
            StoreSafe = true,
            DeleteMode = CleanupDeleteMode.Quarantine,
            Description = "test rule"
        };
    }

    private sealed class FakeCleanerService : ICleanerService
    {
        public CleanupScanResult ScanResult { get; set; } = CleanupScanResult.Empty;

        public CleanupExecutionResult ExecutionResult { get; set; } = new(0, 0, 0, [], []);

        public IReadOnlyList<CleanupRule>? ExecutedRules { get; private set; }

        public ValueTask<CleanupScanResult> ScanAsync(
            IProgress<CleanupProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(ScanResult);

        public ValueTask<CleanupExecutionResult> ExecuteAsync(
            IReadOnlyList<CleanupRule> rules,
            IProgress<CleanupProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            ExecutedRules = rules;
            return ValueTask.FromResult(ExecutionResult);
        }
    }
}
