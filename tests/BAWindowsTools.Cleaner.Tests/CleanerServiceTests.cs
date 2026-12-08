using BAWindowsTools.Core.ChangeJournal;
using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Modules.Cleaner;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Cleaner.Tests;

public sealed class CleanerServiceTests
{
    private static readonly IPlatformInfo Platform = new StubPlatform();
    private static readonly IModuleLogger Logger = new StubLogger();

    [Fact]
    public async Task Scan_finds_old_matching_files_and_ignores_young_and_excluded()
    {
        var root = CreateTempDirectory();
        try
        {
            var oldFile = CreateFile(root, "old.tmp", "x", DateTime.UtcNow.AddDays(-10));
            CreateFile(root, "young.tmp", "x", DateTime.UtcNow);
            CreateFile(root, "keep.tmp", "x", DateTime.UtcNow.AddDays(-10));

            var rule = CreateRule(roots: [root], include: ["*.tmp"], exclude: ["keep*"], fileAgeDays: 1);
            var service = CreateService(root, [rule]);

            var result = await service.ScanAsync();

            var scan = Assert.Single(result.Rules);
            Assert.Equal(1, scan.FileCount);
            Assert.Equal(new FileInfo(oldFile).Length, scan.TotalBytes);
            Assert.Contains(oldFile, scan.SampleFiles);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Store_channel_only_scans_store_safe_non_elevated_rules()
    {
        var root = CreateTempDirectory();
        try
        {
            CreateFile(root, "a.tmp", "x", DateTime.UtcNow.AddDays(-10));

            var safe = CreateRule(id: "safe", roots: [root], include: ["*.tmp"], fileAgeDays: 1);
            var notSafe = safe with { Id = "not.safe", StoreSafe = false };
            var elevated = safe with { Id = "elevated", RequiresElevation = true, StoreSafe = false };

            var service = CreateService(root, [safe, notSafe, elevated], ModuleChannel.Store);

            var result = await service.ScanAsync();

            var scan = Assert.Single(result.Rules);
            Assert.Equal("safe", scan.Rule.Id);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Execute_quarantines_files_records_change_and_undo_restores()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = CreateFile(root, "old.tmp", "payload", DateTime.UtcNow.AddDays(-10));
            var rule = CreateRule(roots: [root], include: ["*.tmp"], fileAgeDays: 1);

            var journal = new FileChangeJournal(Path.Combine(root, "changes.jsonl"));
            var quarantine = new FileQuarantineService(Path.Combine(root, "quarantine"));
            var service = new CleanerService(
                new FakeRuleStore([rule]),
                quarantine,
                journal,
                Platform,
                ModuleChannel.Full,
                Logger);

            var result = await service.ExecuteAsync([rule]);

            Assert.Equal(1, result.QuarantinedFiles);
            Assert.False(File.Exists(file));
            Assert.Single(await quarantine.ListAsync());

            var record = Assert.Single(await journal.ListAsync());
            var undone = await journal.UndoAsync(record.Id);

            Assert.True(undone);
            Assert.True(File.Exists(file));
            Assert.Empty(await quarantine.ListAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Protected_rules_are_not_scanned_or_executed()
    {
        var root = CreateTempDirectory();
        try
        {
            var file = CreateFile(root, "protected.tmp", "x", DateTime.UtcNow.AddDays(-10));
            var rule = CreateRule(roots: [root], include: ["*.tmp"], fileAgeDays: 1)
                with
            { Risk = CleanupRisk.Protected };

            var service = CreateService(root, [rule]);

            var scan = await service.ScanAsync();
            var result = await service.ExecuteAsync([rule]);

            Assert.Empty(scan.Rules);
            Assert.Equal(0, result.QuarantinedFiles);
            Assert.True(File.Exists(file));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_roots_are_skipped()
    {
        var root = CreateTempDirectory();
        try
        {
            var rule = CreateRule(
                roots: [Path.Combine(root, "does-not-exist")],
                include: ["*"]);
            var service = CreateService(root, [rule]);

            var result = await service.ScanAsync();

            Assert.Empty(result.Rules);
            Assert.Equal(0, result.TotalFileCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static CleanerService CreateService(
        string testRoot,
        IReadOnlyList<CleanupRule> rules,
        ModuleChannel channel = ModuleChannel.Full)
    {
        return new CleanerService(
            new FakeRuleStore(rules),
            new FileQuarantineService(Path.Combine(testRoot, "quarantine")),
            new FileChangeJournal(Path.Combine(testRoot, "changes.jsonl")),
            Platform,
            channel,
            Logger);
    }

    private static CleanupRule CreateRule(
        string id = "test.rule",
        IReadOnlyList<string>? roots = null,
        IReadOnlyList<string>? include = null,
        IReadOnlyList<string>? exclude = null,
        int fileAgeDays = 1)
    {
        return new CleanupRule
        {
            Id = id,
            Name = "测试规则",
            Risk = CleanupRisk.Safe,
            Roots = roots ?? [],
            IncludePatterns = include ?? ["*"],
            ExcludePatterns = exclude ?? [],
            FileAgeDays = fileAgeDays,
            StoreSafe = true,
            DeleteMode = CleanupDeleteMode.Quarantine
        };
    }

    private static string CreateFile(string root, string name, string contents, DateTime lastWriteUtc)
    {
        var path = Path.Combine(root, name);
        File.WriteAllText(path, contents);
        File.SetLastWriteTimeUtc(path, lastWriteUtc);
        return path;
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-cleaner-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private sealed class FakeRuleStore : IRuleStore
    {
        private readonly IReadOnlyList<CleanupRule> _rules;

        public FakeRuleStore(IReadOnlyList<CleanupRule> rules)
        {
            _rules = rules;
        }

        public ValueTask<IReadOnlyList<CleanupRule>> GetRulesAsync(CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_rules);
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
