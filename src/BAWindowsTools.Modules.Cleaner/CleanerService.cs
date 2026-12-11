using System.IO.Enumeration;
using System.Text.Json;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Modules.Cleaner;

public sealed class CleanerService : ICleanerService
{
    public const string ModuleId = "com.bawindowstools.cleaner";
    public const string UndoKind = "cleaner.quarantine";

    private static readonly JsonSerializerOptions JsonOptions = new();

    public CleanerService(
        IRuleStore ruleStore,
        IQuarantineService quarantine,
        IChangeJournal changeJournal,
        IPlatformInfo platform,
        ModuleChannel channel,
        IModuleLogger logger)
    {
        RuleStore = ruleStore ?? throw new ArgumentNullException(nameof(ruleStore));
        Quarantine = quarantine ?? throw new ArgumentNullException(nameof(quarantine));
        ChangeJournal = changeJournal ?? throw new ArgumentNullException(nameof(changeJournal));
        Platform = platform ?? throw new ArgumentNullException(nameof(platform));
        Channel = channel;
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ChangeJournal.RegisterUndoHandler(UndoKind, RestoreQuarantinedAsync);
    }

    public IRuleStore RuleStore { get; }

    public IQuarantineService Quarantine { get; }

    public IChangeJournal ChangeJournal { get; }

    public IPlatformInfo Platform { get; }

    public ModuleChannel Channel { get; }

    public IModuleLogger Logger { get; }

    public ValueTask<CleanupScanResult> ScanAsync(
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        // 扫描会遍历大量目录，放到线程池执行，避免占用 UI 线程。
        return new ValueTask<CleanupScanResult>(
            Task.Run(() => ScanCoreAsync(progress, cancellationToken), cancellationToken));
    }

    private async Task<CleanupScanResult> ScanCoreAsync(
        IProgress<CleanupProgress>? progress,
        CancellationToken cancellationToken)
    {
        var rules = await GetApplicableRulesAsync(cancellationToken).ConfigureAwait(false);
        var results = new List<CleanupRuleScanResult>();
        var totalFiles = 0;
        var totalBytes = 0L;
        var now = DateTimeOffset.UtcNow;

        foreach (var rule in rules)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var files = EnumerateCandidates(rule, now).ToList();
            if (files.Count == 0)
            {
                continue;
            }

            var bytes = files.Sum(file => file.Length);
            results.Add(new CleanupRuleScanResult(
                rule,
                files.Count,
                bytes,
                files.Take(5).Select(file => file.Path).ToArray()));

            totalFiles += files.Count;
            totalBytes += bytes;

            progress?.Report(new CleanupProgress(
                rule.Id,
                $"扫描完成：{files.Count} 个文件",
                files.Count,
                bytes));
        }

        return new CleanupScanResult(results, totalFiles, totalBytes);
    }

    public ValueTask<CleanupExecutionResult> ExecuteAsync(
        IReadOnlyList<CleanupRule> rules,
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rules);

        // 隔离文件涉及大量磁盘操作，放到线程池执行，避免阻塞 UI。
        return new ValueTask<CleanupExecutionResult>(
            Task.Run(() => ExecuteCoreAsync(rules, progress, cancellationToken), cancellationToken));
    }

    private async Task<CleanupExecutionResult> ExecuteCoreAsync(
        IReadOnlyList<CleanupRule> rules,
        IProgress<CleanupProgress>? progress,
        CancellationToken cancellationToken)
    {
        var applicableRules = rules.Where(IsApplicable).ToArray();
        var allQuarantineIds = new List<Guid>();
        var changeRecordIds = new List<Guid>();
        var totalFiles = 0;
        var totalBytes = 0L;
        var failedFiles = 0;
        var now = DateTimeOffset.UtcNow;

        foreach (var rule in applicableRules)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ruleQuarantineIds = new List<Guid>();
            var ruleBytes = 0L;

            foreach (var file in EnumerateCandidates(rule, now))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var item = await Quarantine.QuarantineAsync(file.Path, ModuleId, cancellationToken)
                        .ConfigureAwait(false);
                    ruleQuarantineIds.Add(item.Id);
                    allQuarantineIds.Add(item.Id);
                    totalFiles++;
                    totalBytes += item.SizeBytes;
                    ruleBytes += item.SizeBytes;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failedFiles++;
                    Logger.Warn($"Failed to quarantine '{file.Path}': {exception.Message}");
                }
            }

            if (ruleQuarantineIds.Count > 0)
            {
                var changeRecord = new ChangeRecord
                {
                    ModuleId = ModuleId,
                    Action = "quarantine",
                    Target = rule.Id,
                    Before = $"{ruleQuarantineIds.Count} files / {ruleBytes} bytes",
                    After = "quarantined",
                    UndoKind = UndoKind,
                    UndoPayload = JsonSerializer.Serialize(ruleQuarantineIds, JsonOptions)
                };

                await ChangeJournal.RecordAsync(changeRecord, cancellationToken).ConfigureAwait(false);
                changeRecordIds.Add(changeRecord.Id);
            }

            progress?.Report(new CleanupProgress(
                rule.Id,
                $"已隔离 {ruleQuarantineIds.Count} 个文件",
                totalFiles,
                totalBytes));
        }

        return new CleanupExecutionResult(
            totalFiles,
            totalBytes,
            failedFiles,
            allQuarantineIds,
            changeRecordIds);
    }

    private async ValueTask<IReadOnlyList<CleanupRule>> GetApplicableRulesAsync(
        CancellationToken cancellationToken)
    {
        var rules = await RuleStore.GetRulesAsync(cancellationToken).ConfigureAwait(false);
        return rules.Where(IsApplicable).ToArray();
    }

    private bool IsApplicable(CleanupRule rule)
    {
        if (rule.Risk == CleanupRisk.Protected)
        {
            return false;
        }

        if (rule.DeleteMode != CleanupDeleteMode.Quarantine)
        {
            return false;
        }

        if (Channel == ModuleChannel.Store && (!rule.StoreSafe || rule.RequiresElevation))
        {
            return false;
        }

        return true;
    }

    private IEnumerable<FileCandidate> EnumerateCandidates(CleanupRule rule, DateTimeOffset now)
    {
        var comparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        var seen = new HashSet<string>(comparer);

        foreach (var rootTemplate in rule.Roots)
        {
            var root = TryExpandRoot(rootTemplate);
            if (root is null || !Directory.Exists(root))
            {
                continue;
            }

            foreach (var filePath in EnumerateMatchingFiles(root, rule))
            {
                if (!seen.Add(filePath))
                {
                    continue;
                }

                FileInfo info;
                try
                {
                    info = new FileInfo(filePath);
                    if (!info.Exists)
                    {
                        continue;
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                if (rule.MaxFileSizeBytes is { } maxSize && info.Length > maxSize)
                {
                    continue;
                }

                if (rule.FileAgeDays > 0 &&
                    info.LastWriteTimeUtc > now.AddDays(-rule.FileAgeDays).UtcDateTime)
                {
                    continue;
                }

                yield return new FileCandidate(filePath, info.Length);
            }
        }
    }

    private static IReadOnlyList<string> EnumerateMatchingFiles(string root, CleanupRule rule)
    {
        var results = new List<string>();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false
        };

        try
        {
            foreach (var filePath in Directory.EnumerateFiles(root, "*", options))
            {
                var fileName = Path.GetFileName(filePath);

                if (!MatchesInclude(rule.IncludePatterns, fileName))
                {
                    continue;
                }

                if (MatchesExclude(rule.ExcludePatterns, fileName))
                {
                    continue;
                }

                if (!IsUnderRoot(filePath, root))
                {
                    continue;
                }

                results.Add(filePath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Ignore inaccessible roots/files and keep whatever was found.
        }

        return results;
    }

    private static bool MatchesInclude(IReadOnlyList<string> patterns, string fileName)
    {
        return patterns.Count == 0 ||
            patterns.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, fileName, ignoreCase: true));
    }

    private static bool MatchesExclude(IReadOnlyList<string> patterns, string fileName)
    {
        return patterns.Count > 0 &&
            patterns.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, fileName, ignoreCase: true));
    }

    private static string? TryExpandRoot(string root)
    {
        var expanded = Environment.ExpandEnvironmentVariables(root);

        expanded = expanded
            .Replace("%TEMP%", Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)
            .Replace("%USERPROFILE%", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase)
            .Replace("%LOCALAPPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), StringComparison.OrdinalIgnoreCase)
            .Replace("%APPDATA%", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), StringComparison.OrdinalIgnoreCase);

        if (expanded.Contains("%SystemRoot%", StringComparison.OrdinalIgnoreCase))
        {
            if (!OperatingSystem.IsWindows())
            {
                return null;
            }

            expanded = expanded.Replace(
                "%SystemRoot%",
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                StringComparison.OrdinalIgnoreCase);
        }

        if (expanded.Contains('%'))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(expanded);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool IsUnderRoot(string filePath, string root)
    {
        var rootFull = Path.GetFullPath(root);
        var fileFull = Path.GetFullPath(filePath);
        var prefix = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;

        return fileFull.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private async ValueTask RestoreQuarantinedAsync(
        ChangeRecord record,
        CancellationToken cancellationToken)
    {
        var ids = JsonSerializer.Deserialize<List<Guid>>(
            record.UndoPayload ?? "[]",
            JsonOptions) ?? [];

        foreach (var id in ids)
        {
            await Quarantine.RestoreAsync(id, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record FileCandidate(string Path, long Length);
}
