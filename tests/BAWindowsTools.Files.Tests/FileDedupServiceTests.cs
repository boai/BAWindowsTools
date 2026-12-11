using BAWindowsTools.Core.ChangeJournal;
using BAWindowsTools.Core.Quarantine;
using BAWindowsTools.Modules.Files;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Files.Tests;

public sealed class FileDedupServiceTests
{
    [Fact]
    public async Task Exact_duplicates_with_different_names_are_grouped()
    {
        var root = CreateTempDirectory();
        try
        {
            WriteFile(root, "Documents/report.docx", "same-content");
            WriteFile(root, "Downloads/renamed-copy.bin", "same-content");
            WriteFile(root, "Documents/unique.txt", "different-content");

            var service = CreateService(root);
            var result = await service.ScanAsync(new FileScanOptions
            {
                Roots = [root],
                IncludeSimilarImages = false
            });

            var group = Assert.Single(result.Groups);
            Assert.Equal(FileDuplicateKind.Exact, group.Kind);
            Assert.Equal(2, group.Files.Count);
            Assert.Contains(group.Files, file => file.Path.EndsWith("report.docx", StringComparison.Ordinal));
            Assert.Contains(group.Files, file => file.Path.EndsWith("renamed-copy.bin", StringComparison.Ordinal));
            Assert.Contains("Documents", group.Recommended.Path, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Exact_duplicates_work_across_office_audio_and_video_extensions()
    {
        var root = CreateTempDirectory();
        try
        {
            WriteFile(root, "Documents/plan.docx", "same-binary");
            WriteFile(root, "Music/song.mp3", "same-binary");
            WriteFile(root, "Videos/movie.mp4", "same-binary");

            var service = CreateService(root);
            var result = await service.ScanAsync(new FileScanOptions
            {
                Roots = [root],
                IncludeSimilarImages = false
            });

            var group = Assert.Single(result.Groups);
            Assert.Equal(3, group.Files.Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Files_larger_than_max_hash_size_are_skipped()
    {
        var root = CreateTempDirectory();
        try
        {
            WriteFile(root, "Videos/movie-a.mp4", "same-binary-content");
            WriteFile(root, "Videos/movie-b.mp4", "same-binary-content");

            var service = CreateService(root);
            var result = await service.ScanAsync(new FileScanOptions
            {
                Roots = [root],
                IncludeSimilarImages = false,
                MaxHashFileSizeBytes = 4
            });

            Assert.Empty(result.Groups);
            Assert.Equal(2, result.FilesScanned);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Merge_keeps_recommended_file_and_undo_restores_others()
    {
        var root = CreateTempDirectory();
        try
        {
            var kept = WriteFile(root, "Documents/report.txt", "same-content");
            var removed = WriteFile(root, "Downloads/report.txt", "same-content");

            var journal = new FileChangeJournal(Path.Combine(root, "changes.jsonl"));
            var quarantine = new FileQuarantineService(Path.Combine(root, "quarantine"));
            var service = new FileDedupService(quarantine, journal, new StubPlatform(), new StubLogger());

            var scan = await service.ScanAsync(new FileScanOptions
            {
                Roots = [root],
                IncludeSimilarImages = false
            });
            var group = Assert.Single(scan.Groups);

            var result = await service.MergeAsync([group]);

            Assert.Equal(1, result.MergedGroups);
            Assert.Equal(1, result.QuarantinedFiles);
            Assert.True(File.Exists(kept));
            Assert.False(File.Exists(removed));
            Assert.Single(await quarantine.ListAsync());

            var record = Assert.Single(await journal.ListAsync());
            Assert.True(await journal.UndoAsync(record.Id));
            Assert.True(File.Exists(removed));
            Assert.Empty(await quarantine.ListAsync());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Similar_images_are_grouped_and_best_is_recommended()
    {
        var root = CreateTempDirectory();
        try
        {
            WriteBmp(root, "Pictures/photo-a.bmp", 64, 64, SimilarPattern);
            WriteBmp(root, "Pictures/photo-b.bmp", 64, 64, SimilarPatternVariant);
            WriteBmp(root, "Pictures/photo-c.bmp", 64, 64, DistinctPattern);

            var service = CreateService(root);
            var result = await service.ScanAsync(new FileScanOptions
            {
                Roots = [root],
                IncludeSimilarImages = true
            });

            var group = Assert.Single(result.Groups);
            Assert.Equal(FileDuplicateKind.SimilarImage, group.Kind);
            Assert.Equal(2, group.Files.Count);
            Assert.True(group.Recommended.IsRecommended);
            Assert.False(string.IsNullOrWhiteSpace(group.Recommended.RecommendationReason));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static FileDedupService CreateService(string root)
    {
        return new FileDedupService(
            new FileQuarantineService(Path.Combine(root, "quarantine")),
            new FileChangeJournal(Path.Combine(root, "changes.jsonl")),
            new StubPlatform(),
            new StubLogger());
    }

    private static string WriteFile(string root, string relativePath, string contents)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
        return path;
    }

    private static (byte R, byte G, byte B) SimilarPattern(int x, int y)
    {
        var value = (byte)((x * 13 + y * 7) % 256);
        return (value, (byte)(255 - value), (byte)((value * 3) % 256));
    }

    private static (byte R, byte G, byte B) SimilarPatternVariant(int x, int y)
    {
        return x == 0 && y == 0
            ? ((byte)255, (byte)255, (byte)255)
            : SimilarPattern(x, y);
    }

    private static (byte R, byte G, byte B) DistinctPattern(int x, int y)
    {
        return ((x + y) % 2 == 0) ? ((byte)255, (byte)0, (byte)0) : ((byte)0, (byte)0, (byte)255);
    }

    private static void WriteBmp(
        string root,
        string relativePath,
        int width,
        int height,
        Func<int, int, (byte R, byte G, byte B)> pixel)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var rowSize = (width * 3 + 3) & ~3;
        var dataSize = rowSize * height;
        var fileSize = 54 + dataSize;

        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        writer.Write((byte)'B');
        writer.Write((byte)'M');
        writer.Write(fileSize);
        writer.Write(0);
        writer.Write(54);

        writer.Write(40);
        writer.Write(width);
        writer.Write(height);
        writer.Write((short)1);
        writer.Write((short)24);
        writer.Write(0);
        writer.Write(dataSize);
        writer.Write(2835);
        writer.Write(2835);
        writer.Write(0);
        writer.Write(0);

        for (var y = height - 1; y >= 0; y--)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = pixel(x, y);
                writer.Write(b);
                writer.Write(g);
                writer.Write(r);
            }

            for (var padding = width * 3; padding < rowSize; padding++)
            {
                writer.Write((byte)0);
            }
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-files-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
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
