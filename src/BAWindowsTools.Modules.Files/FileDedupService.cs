using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

using BAWindowsTools.Sdk;

using StbImageSharp;

namespace BAWindowsTools.Modules.Files;

public sealed class FileDedupService : IFileDedupService
{
    public const string ModuleId = "com.bawindowstools.files";
    public const string MergeUndoKind = "files.merge";

    private const int MaxScanParallelism = 2;

    private static readonly JsonSerializerOptions JsonOptions = new();
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".bmp", ".gif"];
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    public FileDedupService(
        IQuarantineService quarantine,
        IChangeJournal changeJournal,
        IPlatformInfo platform,
        IModuleLogger logger)
    {
        Quarantine = quarantine ?? throw new ArgumentNullException(nameof(quarantine));
        ChangeJournal = changeJournal ?? throw new ArgumentNullException(nameof(changeJournal));
        Platform = platform ?? throw new ArgumentNullException(nameof(platform));
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ChangeJournal.RegisterUndoHandler(MergeUndoKind, RestoreMergedAsync);
    }

    public IQuarantineService Quarantine { get; }

    public IChangeJournal ChangeJournal { get; }

    public IPlatformInfo Platform { get; }

    public IModuleLogger Logger { get; }

    public ValueTask<FileScanResult> ScanAsync(
        FileScanOptions options,
        IProgress<FileScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        // 扫描需要遍历目录并计算哈希，放到线程池执行，避免占用 UI 线程。
        return new ValueTask<FileScanResult>(
            Task.Run(() => ScanCoreAsync(options, progress, cancellationToken), cancellationToken));
    }

    private async Task<FileScanResult> ScanCoreAsync(
        FileScanOptions options,
        IProgress<FileScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var roots = ResolveRoots(options.Roots);
        var candidates = EnumerateCandidates(roots, options.MinFileSizeBytes, progress, cancellationToken);

        var maxHashSize = options.MaxHashFileSizeBytes > 0
            ? options.MaxHashFileSizeBytes
            : long.MaxValue;
        var hashableCandidates = candidates
            .Where(candidate => candidate.SizeBytes <= maxHashSize)
            .ToList();

        var skippedLargeFiles = candidates.Count - hashableCandidates.Count;
        if (skippedLargeFiles > 0)
        {
            Logger.Info(
                $"Skipped {skippedLargeFiles} file(s) larger than {maxHashSize} bytes during dedup scan.");
        }

        var sizeCandidates = hashableCandidates
            .GroupBy(candidate => candidate.SizeBytes)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group)
            .ToArray();

        var hashes = new ConcurrentBag<(FileCandidate Candidate, string Hash)>();
        // 扫描属于后台任务：限制并发，避免抢占前台应用的资源。
        var parallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, MaxScanParallelism);

        await Parallel.ForEachAsync(
            sizeCandidates,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = parallelism,
                CancellationToken = cancellationToken
            },
            async (candidate, token) =>
            {
                var hash = await HashFileAsync(candidate.Path, token).ConfigureAwait(false);
                if (hash is not null)
                {
                    hashes.Add((candidate, hash));
                }
            }).ConfigureAwait(false);

        var exactGroups = new List<FileDuplicateGroup>();
        foreach (var hashGroup in hashes.GroupBy(item => item.Hash).Where(group => group.Count() > 1))
        {
            var files = ScoreExactGroup(hashGroup.Select(item => item.Candidate).ToArray());
            exactGroups.Add(new FileDuplicateGroup
            {
                Kind = FileDuplicateKind.Exact,
                Files = files,
                Note = "内容完全一致（文件名/扩展名可以不同）"
            });
        }

        var exactPaths = exactGroups
            .SelectMany(group => group.Files)
            .Select(file => file.Path)
            .ToHashSet(PathComparer);

        var similarGroups = new List<FileDuplicateGroup>();
        if (options.IncludeSimilarImages)
        {
            var imageCandidates = hashableCandidates
                .Where(candidate => IsImage(candidate.Path) && !exactPaths.Contains(candidate.Path))
                .ToArray();

            var analyzed = new ConcurrentBag<AnalyzedImage>();

            await Parallel.ForEachAsync(
                imageCandidates,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = parallelism,
                    CancellationToken = cancellationToken
                },
                (candidate, _) =>
                {
                    var image = AnalyzeImage(candidate);
                    if (image is not null)
                    {
                        analyzed.Add(image);
                    }

                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);

            var images = analyzed
                .OrderBy(image => image.Candidate.Path, StringComparer.Ordinal)
                .ToArray();

            foreach (var indices in GroupSimilarImages(images, options.SimilarityThreshold))
            {
                var groupImages = indices.Select(index => images[index]).ToArray();
                similarGroups.Add(new FileDuplicateGroup
                {
                    Kind = FileDuplicateKind.SimilarImage,
                    Files = ScoreSimilarGroup(groupImages),
                    Note = "视觉相似（dHash）"
                });
            }
        }

        var groups = exactGroups
            .Concat(similarGroups)
            .OrderByDescending(group => group.ReclaimableBytes)
            .ToArray();

        var result = new FileScanResult(
            groups,
            candidates.Count,
            exactGroups.Count,
            similarGroups.Count,
            groups.Sum(group => group.ReclaimableBytes));

        progress?.Report(new FileScanProgress("扫描完成", candidates.Count, groups.Length));
        return result;
    }

    public ValueTask<FileMergeResult> MergeAsync(
        IReadOnlyList<FileDuplicateGroup> groups,
        IReadOnlyDictionary<Guid, string>? keepers = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(groups);

        // 合并涉及大量文件移动，放到线程池执行，避免阻塞 UI。
        return new ValueTask<FileMergeResult>(
            Task.Run(() => MergeCoreAsync(groups, keepers, cancellationToken), cancellationToken));
    }

    private async Task<FileMergeResult> MergeCoreAsync(
        IReadOnlyList<FileDuplicateGroup> groups,
        IReadOnlyDictionary<Guid, string>? keepers,
        CancellationToken cancellationToken)
    {
        var mergedGroups = 0;
        var quarantinedFiles = 0;
        var quarantinedBytes = 0L;
        var failedFiles = 0;
        var changeRecordIds = new List<Guid>();

        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var existing = group.Files
                .Where(file => File.Exists(file.Path))
                .ToArray();

            if (existing.Length < 2)
            {
                continue;
            }

            var keeperPath = ResolveKeeper(group, existing, keepers);
            var quarantineIds = new List<Guid>();
            var groupBytes = 0L;

            foreach (var file in existing)
            {
                if (PathComparer.Equals(file.Path, keeperPath))
                {
                    continue;
                }

                try
                {
                    var item = await Quarantine.QuarantineAsync(file.Path, ModuleId, cancellationToken)
                        .ConfigureAwait(false);
                    quarantineIds.Add(item.Id);
                    groupBytes += item.SizeBytes;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    failedFiles++;
                    Logger.Warn($"Failed to quarantine '{file.Path}': {exception.Message}");
                }
            }

            if (quarantineIds.Count == 0)
            {
                continue;
            }

            var record = new ChangeRecord
            {
                ModuleId = ModuleId,
                Action = "merge",
                Target = group.Id.ToString("N"),
                Before = $"{group.Files.Count} files / {group.TotalBytes} bytes",
                After = $"kept {keeperPath}",
                UndoKind = MergeUndoKind,
                UndoPayload = JsonSerializer.Serialize(quarantineIds, JsonOptions)
            };

            await ChangeJournal.RecordAsync(record, cancellationToken).ConfigureAwait(false);
            changeRecordIds.Add(record.Id);
            mergedGroups++;
            quarantinedFiles += quarantineIds.Count;
            quarantinedBytes += groupBytes;
        }

        return new FileMergeResult(
            mergedGroups,
            quarantinedFiles,
            quarantinedBytes,
            failedFiles,
            changeRecordIds);
    }

    private static IReadOnlyList<string> ResolveRoots(IReadOnlyList<string> roots)
    {
        var source = roots.Count > 0 ? roots : UserFileRoots.GetDefault();
        var resolved = new List<string>();

        foreach (var root in source)
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                continue;
            }

            var expanded = Environment.ExpandEnvironmentVariables(root);
            if (expanded.Contains('%'))
            {
                continue;
            }

            try
            {
                var fullPath = Path.GetFullPath(expanded);
                if (Directory.Exists(fullPath))
                {
                    resolved.Add(fullPath);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Skip invalid roots.
            }
        }

        return resolved
            .Distinct(PathComparer)
            .ToArray();
    }

    private List<FileCandidate> EnumerateCandidates(
        IReadOnlyList<string> roots,
        long minFileSize,
        IProgress<FileScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var candidates = new List<FileCandidate>();
        var seen = new HashSet<string>(PathComparer);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System,
            ReturnSpecialDirectories = false
        };

        foreach (var root in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                foreach (var path in Directory.EnumerateFiles(root, "*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!seen.Add(path))
                    {
                        continue;
                    }

                    FileInfo info;
                    try
                    {
                        info = new FileInfo(path);
                        if (!info.Exists || info.Length < minFileSize)
                        {
                            continue;
                        }
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        continue;
                    }

                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }

                    candidates.Add(new FileCandidate(
                        path,
                        info.Length,
                        info.CreationTimeUtc,
                        info.LastWriteTimeUtc));

                    if (candidates.Count % 250 == 0)
                    {
                        progress?.Report(new FileScanProgress(
                            "正在枚举文件…",
                            candidates.Count,
                            GroupsFound: 0));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Logger.Warn($"Failed to enumerate '{root}': {exception.Message}");
            }
        }

        return candidates;
    }

    private static async ValueTask<string?> HashFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 1024 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexString(hash);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static IReadOnlyList<DuplicateFileEntry> ScoreExactGroup(
        IReadOnlyList<FileCandidate> candidates)
    {
        var oldest = candidates.Min(candidate => candidate.CreatedAtUtc);
        var newest = candidates.Max(candidate => candidate.CreatedAtUtc);

        var scored = candidates.Select(candidate =>
        {
            var pathScore = PathPriority(candidate.Path);
            var nameScore = NameScore(candidate.Path);
            var ageScore = AgeScore(candidate.CreatedAtUtc, oldest, newest);
            return new ScoredFile(
                candidate,
                pathScore + nameScore + ageScore,
                BuildExactReason(pathScore, nameScore, ageScore));
        }).ToArray();

        var recommended = scored
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Candidate.Path, PathComparer)
            .First();

        return scored.Select(item => new DuplicateFileEntry
        {
            Path = item.Candidate.Path,
            SizeBytes = item.Candidate.SizeBytes,
            CreatedAtUtc = item.Candidate.CreatedAtUtc,
            LastWriteAtUtc = item.Candidate.LastWriteAtUtc,
            Score = Math.Round(item.Score, 1),
            IsRecommended = PathComparer.Equals(item.Candidate.Path, recommended.Candidate.Path),
            RecommendationReason = item.Reason
        }).ToArray();
    }

    private static IReadOnlyList<DuplicateFileEntry> ScoreSimilarGroup(
        IReadOnlyList<AnalyzedImage> images)
    {
        var scored = images.Select(image => new ScoredImage(
            image,
            image.QualityScore + PathPriority(image.Candidate.Path) * 0.1)).ToArray();

        var recommended = scored
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Image.Candidate.Path, PathComparer)
            .First();

        return scored.Select(item => new DuplicateFileEntry
        {
            Path = item.Image.Candidate.Path,
            SizeBytes = item.Image.Candidate.SizeBytes,
            CreatedAtUtc = item.Image.Candidate.CreatedAtUtc,
            LastWriteAtUtc = item.Image.Candidate.LastWriteAtUtc,
            Score = Math.Round(item.Score, 1),
            IsRecommended = PathComparer.Equals(item.Image.Candidate.Path, recommended.Image.Candidate.Path),
            RecommendationReason = item.Image.QualityReason
        }).ToArray();
    }

    private static IReadOnlyList<int[]> GroupSimilarImages(
        IReadOnlyList<AnalyzedImage> images,
        int threshold)
    {
        if (images.Count < 2)
        {
            return [];
        }

        var parent = Enumerable.Range(0, images.Count).ToArray();

        int Find(int index)
        {
            while (parent[index] != index)
            {
                parent[index] = parent[parent[index]];
                index = parent[index];
            }

            return index;
        }

        void Union(int left, int right)
        {
            var leftRoot = Find(left);
            var rightRoot = Find(right);
            if (leftRoot != rightRoot)
            {
                parent[rightRoot] = leftRoot;
            }
        }

        for (var i = 0; i < images.Count; i++)
        {
            for (var j = i + 1; j < images.Count; j++)
            {
                if (BitOperations.PopCount(images[i].Hash ^ images[j].Hash) <= threshold)
                {
                    Union(i, j);
                }
            }
        }

        return Enumerable.Range(0, images.Count)
            .GroupBy(Find)
            .Where(group => group.Count() > 1)
            .Select(group => group.ToArray())
            .ToArray();
    }

    private static AnalyzedImage? AnalyzeImage(FileCandidate candidate)
    {
        try
        {
            using var stream = new FileStream(
                candidate.Path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);
            var image = ImageResult.FromStream(stream, ColorComponents.Grey);
            if (image is null || image.Width < 8 || image.Height < 8)
            {
                return null;
            }

            var hash = ComputeDHash(image.Data, image.Width, image.Height);
            var (sharpness, exposure) = ComputeQuality(image.Data, image.Width, image.Height);
            var resolution = Math.Clamp((double)image.Width * image.Height / 12_000_000.0, 0, 1);
            var quality = 1000 * (0.5 * sharpness + 0.25 * exposure + 0.25 * resolution);
            var reason = $"清晰度 {sharpness:P0} · 曝光 {exposure:P0} · {image.Width}×{image.Height}";

            return new AnalyzedImage(candidate, hash, quality, reason);
        }
        catch
        {
            return null;
        }
    }

    private static ulong ComputeDHash(byte[] data, int width, int height)
    {
        var hash = 0UL;
        var bit = 0;

        for (var y = 0; y < 8; y++)
        {
            var sampleY = y * (height - 1) / 7;

            for (var x = 0; x < 8; x++)
            {
                var leftX = x * (width - 1) / 8;
                var rightX = (x + 1) * (width - 1) / 8;
                var left = data[sampleY * width + leftX];
                var right = data[sampleY * width + rightX];

                if (left < right)
                {
                    hash |= 1UL << bit;
                }

                bit++;
            }
        }

        return hash;
    }

    private static (double Sharpness, double Exposure) ComputeQuality(
        byte[] data,
        int width,
        int height)
    {
        var sampleWidth = Math.Min(128, width);
        var sampleHeight = Math.Min(128, height);

        if (sampleWidth < 3 || sampleHeight < 3)
        {
            return (0, 0);
        }

        var samples = new double[sampleWidth * sampleHeight];

        for (var y = 0; y < sampleHeight; y++)
        {
            var sourceY = y * (height - 1) / (sampleHeight - 1);

            for (var x = 0; x < sampleWidth; x++)
            {
                var sourceX = x * (width - 1) / (sampleWidth - 1);
                samples[y * sampleWidth + x] = data[sourceY * width + sourceX];
            }
        }

        var clipped = 0;
        foreach (var sample in samples)
        {
            if (sample < 8 || sample > 247)
            {
                clipped++;
            }
        }

        var exposure = 1 - (double)clipped / samples.Length;
        var sum = 0.0;
        var sumSquares = 0.0;
        var count = 0;

        for (var y = 1; y < sampleHeight - 1; y++)
        {
            for (var x = 1; x < sampleWidth - 1; x++)
            {
                var index = y * sampleWidth + x;
                var laplacian = 4 * samples[index]
                    - samples[index - 1]
                    - samples[index + 1]
                    - samples[index - sampleWidth]
                    - samples[index + sampleWidth];

                sum += laplacian;
                sumSquares += laplacian * laplacian;
                count++;
            }
        }

        var sharpness = 0.0;
        if (count > 0)
        {
            var mean = sum / count;
            var variance = sumSquares / count - mean * mean;
            sharpness = Math.Clamp(variance / 500.0, 0, 1);
        }

        return (sharpness, Math.Clamp(exposure, 0, 1));
    }

    private static double PathPriority(string path)
    {
        var normalized = path.Replace('\\', '/');

        if (ContainsFolder(normalized, "Documents") ||
            ContainsFolder(normalized, "Pictures") ||
            ContainsFolder(normalized, "Music") ||
            ContainsFolder(normalized, "Videos"))
        {
            return 1000;
        }

        if (ContainsFolder(normalized, "Desktop"))
        {
            return 800;
        }

        if (ContainsFolder(normalized, "Downloads"))
        {
            return 500;
        }

        if (normalized.Contains("/AppData/", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("/Temp/", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("/ProgramData/", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("/Windows/", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("/Program Files", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return 300;
    }

    private static double NameScore(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);

        if (ContainsAny(name, "copy", "副本", "(1)", "- 复制", " - copy"))
        {
            return 0;
        }

        return 100 + Math.Clamp(50 - name.Length, 0, 50);
    }

    private static double AgeScore(DateTime created, DateTime oldest, DateTime newest)
    {
        if (newest <= oldest)
        {
            return 50;
        }

        var range = (newest - oldest).TotalSeconds;
        if (range <= 0)
        {
            return 50;
        }

        return (newest - created).TotalSeconds / range * 100;
    }

    private static string BuildExactReason(double pathScore, double nameScore, double ageScore)
    {
        var reasons = new List<string>();

        if (pathScore >= 1000)
        {
            reasons.Add("位置优先");
        }
        else if (pathScore >= 800)
        {
            reasons.Add("桌面目录");
        }
        else if (pathScore >= 500)
        {
            reasons.Add("下载目录");
        }

        if (nameScore >= 100)
        {
            reasons.Add("文件名干净");
        }

        if (ageScore >= 60)
        {
            reasons.Add("创建较早");
        }

        return reasons.Count > 0
            ? string.Join(" + ", reasons)
            : "综合评分";
    }

    private static string ResolveKeeper(
        FileDuplicateGroup group,
        IReadOnlyList<DuplicateFileEntry> existing,
        IReadOnlyDictionary<Guid, string>? keepers)
    {
        if (keepers is not null &&
            keepers.TryGetValue(group.Id, out var requested) &&
            existing.Any(file => PathComparer.Equals(file.Path, requested)))
        {
            return requested;
        }

        var recommended = group.Recommended.Path;
        if (existing.Any(file => PathComparer.Equals(file.Path, recommended)))
        {
            return recommended;
        }

        return existing[0].Path;
    }

    private static bool ContainsFolder(string path, string folder)
        => path.Contains($"/{folder}/", StringComparison.OrdinalIgnoreCase);

    private static bool ContainsAny(string value, params string[] tokens)
        => tokens.Any(token => value.Contains(token, StringComparison.OrdinalIgnoreCase));

    private static bool IsImage(string path)
        => ImageExtensions.Any(extension =>
            path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    private async ValueTask RestoreMergedAsync(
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

    private sealed record FileCandidate(
        string Path,
        long SizeBytes,
        DateTime CreatedAtUtc,
        DateTime LastWriteAtUtc);

    private sealed record AnalyzedImage(
        FileCandidate Candidate,
        ulong Hash,
        double QualityScore,
        string QualityReason)
    {
        public string Path => Candidate.Path;

        public long SizeBytes => Candidate.SizeBytes;

        public DateTime CreatedAtUtc => Candidate.CreatedAtUtc;

        public DateTime LastWriteAtUtc => Candidate.LastWriteAtUtc;
    }

    private sealed record ScoredFile(FileCandidate Candidate, double Score, string Reason);

    private sealed record ScoredImage(AnalyzedImage Image, double Score);
}
