using System.Diagnostics;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Modules.Disk;

public sealed class DiskUsageService : IDiskUsageService
{
    public const string ModuleId = "com.bawindowstools.disk";

    public DiskUsageService(IPlatformInfo platform, IModuleLogger logger)
    {
        Platform = platform ?? throw new ArgumentNullException(nameof(platform));
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public IPlatformInfo Platform { get; }

    public IModuleLogger Logger { get; }

    public ValueTask<IReadOnlyList<DiskVolumeInfo>> GetVolumesAsync(
        CancellationToken cancellationToken = default)
    {
        // 读取卷信息可能访问网络盘，放到线程池执行，避免阻塞 UI 线程。
        return new ValueTask<IReadOnlyList<DiskVolumeInfo>>(
            Task.Run(() => GetVolumes(cancellationToken), cancellationToken));
    }

    private IReadOnlyList<DiskVolumeInfo> GetVolumes(CancellationToken cancellationToken)
    {
        var volumes = new List<DiskVolumeInfo>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (!drive.IsReady)
                {
                    continue;
                }

                volumes.Add(new DiskVolumeInfo(
                    drive.Name,
                    drive.RootDirectory.FullName,
                    drive.TotalSize,
                    drive.AvailableFreeSpace,
                    drive.DriveFormat,
                    drive.DriveType.ToString()));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Logger.Warn($"Failed to read volume '{drive.Name}': {exception.Message}");
            }
        }

        return volumes.OrderBy(volume => volume.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public ValueTask<DiskScanResult> ScanAsync(
        string rootPath,
        IProgress<DiskScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        // 目录扫描可能遍历数十万文件，必须放到线程池执行，避免冻结 UI。
        return new ValueTask<DiskScanResult>(
            Task.Run(() => ScanCore(rootPath, progress, cancellationToken), cancellationToken));
    }

    private DiskScanResult ScanCore(
        string rootPath,
        IProgress<DiskScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var rootFull = Path.GetFullPath(rootPath);
        if (!Directory.Exists(rootFull))
        {
            throw new DirectoryNotFoundException($"Directory was not found: {rootFull}");
        }

        var stopwatch = Stopwatch.StartNew();
        var filesScanned = 0;
        var directoriesScanned = 1;
        var totalBytes = 0L;
        var children = new List<DiskUsageNode>();

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false
        };

        foreach (var entry in Directory.EnumerateFileSystemEntries(rootFull, "*", options))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (Directory.Exists(entry))
                {
                    directoriesScanned++;
                    var size = MeasureDirectory(
                        entry,
                        ref filesScanned,
                        ref directoriesScanned,
                        progress,
                        cancellationToken);

                    totalBytes += size;
                    children.Add(new DiskUsageNode
                    {
                        Name = GetDirectoryName(entry),
                        FullPath = entry,
                        IsDirectory = true,
                        SizeBytes = size
                    });
                }
                else if (File.Exists(entry))
                {
                    var info = new FileInfo(entry);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }

                    filesScanned++;
                    totalBytes += info.Length;
                    children.Add(new DiskUsageNode
                    {
                        Name = info.Name,
                        FullPath = entry,
                        IsDirectory = false,
                        SizeBytes = info.Length
                    });
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Logger.Warn($"Failed to inspect '{entry}': {exception.Message}");
            }
        }

        stopwatch.Stop();

        var root = new DiskUsageNode
        {
            Name = GetDirectoryName(rootFull),
            FullPath = rootFull,
            IsDirectory = true,
            SizeBytes = totalBytes,
            Children = children
                .OrderByDescending(child => child.SizeBytes)
                .ToArray()
        };

        return new DiskScanResult(
            root,
            filesScanned,
            directoriesScanned,
            stopwatch.Elapsed);
    }

    private long MeasureDirectory(
        string path,
        ref int filesScanned,
        ref int directoriesScanned,
        IProgress<DiskScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var size = 0L;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false
        };

        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var info = new FileInfo(file);
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }

                    size += info.Length;
                    filesScanned++;

                    if (filesScanned % 500 == 0)
                    {
                        progress?.Report(new DiskScanProgress(
                            $"已扫描 {filesScanned} 个文件…",
                            filesScanned,
                            size));
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Skip inaccessible files.
                    _ = exception;
                }
            }

            foreach (var _ in Directory.EnumerateDirectories(path, "*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                directoriesScanned++;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Logger.Warn($"Failed to measure '{path}': {exception.Message}");
        }

        return size;
    }

    private static string GetDirectoryName(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) ? path : name;
    }
}
