using BAWindowsTools.App.Services;
using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Core.Updates;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class AboutPageViewModelTests
{
    private static readonly string DownloadDirectory =
        Path.Combine(Path.GetTempPath(), "bawindowstools-tests", "updates");

    [Fact]
    public void Initial_state_does_not_check_for_updates()
    {
        var service = new FakeUpdateService();

        var viewModel = CreateViewModel(service);

        Assert.Equal(0, service.CheckCallCount);
        Assert.False(viewModel.HasUpdate);
        Assert.False(viewModel.IsChecking);
        Assert.False(viewModel.IsDownloading);
        Assert.Equal(0, viewModel.DownloadProgress);
        Assert.Equal("v1.0.0", viewModel.VersionText);
        Assert.Equal("完整版", viewModel.ChannelText);
        Assert.True(viewModel.IsUpdateSupported);
        Assert.Equal(string.Empty, viewModel.SupportMessage);
        Assert.Equal("尚未检查更新。点击“检查更新”获取最新版本。", viewModel.StatusText);
        Assert.True(viewModel.CheckForUpdatesCommand.CanExecute(null));
        Assert.False(viewModel.DownloadUpdateCommand.CanExecute(null));
        Assert.False(viewModel.OpenReleasePageCommand.CanExecute(null));
        Assert.False(viewModel.OpenDownloadFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task Check_reports_available_update()
    {
        const string message = "发现新版本 v2.0.0（当前 v1.0.0）";
        var release = CreateRelease("新增功能");
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, message)
        };
        var viewModel = CreateViewModel(service);

        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.Equal(1, service.CheckCallCount);
        Assert.True(viewModel.HasUpdate);
        Assert.Equal("v2.0.0", viewModel.ReleaseTitle);
        Assert.Equal("新增功能", viewModel.ReleaseNotes);
        Assert.Equal(message, viewModel.StatusText);
        Assert.False(viewModel.IsChecking);
        Assert.True(viewModel.DownloadUpdateCommand.CanExecute(null));
        Assert.True(viewModel.OpenReleasePageCommand.CanExecute(null));
    }

    [Fact]
    public async Task Check_uses_placeholder_when_release_has_no_notes()
    {
        var release = CreateRelease("   ");
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本")
        };
        var viewModel = CreateViewModel(service);

        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.Equal("该版本没有发布说明。", viewModel.ReleaseNotes);
    }

    [Fact]
    public async Task Check_reports_up_to_date()
    {
        var service = new FakeUpdateService
        {
            CheckResult = new UpdateCheckResult(
                UpdateCheckStatus.UpToDate,
                new SemanticVersion(1, 0, 0),
                null,
                "已是最新版本")
        };
        var viewModel = CreateViewModel(service);

        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasUpdate);
        Assert.Equal(string.Empty, viewModel.ReleaseTitle);
        Assert.Equal(string.Empty, viewModel.ReleaseNotes);
        Assert.Equal("已是最新版本", viewModel.StatusText);
        Assert.False(viewModel.DownloadUpdateCommand.CanExecute(null));
        Assert.False(viewModel.OpenReleasePageCommand.CanExecute(null));
    }

    [Fact]
    public async Task Check_reports_failure()
    {
        var service = new FakeUpdateService
        {
            CheckResult = new UpdateCheckResult(
                UpdateCheckStatus.Failed,
                new SemanticVersion(1, 0, 0),
                null,
                "无法连接更新服务器，请稍后重试。")
        };
        var viewModel = CreateViewModel(service);

        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasUpdate);
        Assert.Equal("无法连接更新服务器，请稍后重试。", viewModel.StatusText);
        Assert.True(viewModel.CheckForUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task Check_exception_sets_status_and_recovers()
    {
        var service = new FakeUpdateService
        {
            CheckException = new InvalidOperationException("boom")
        };
        var viewModel = CreateViewModel(service);

        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.Equal("检查更新失败：boom", viewModel.StatusText);
        Assert.False(viewModel.IsChecking);
        Assert.False(viewModel.HasUpdate);
        Assert.True(viewModel.CheckForUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task Commands_are_disabled_while_checking()
    {
        var gate = new TaskCompletionSource<UpdateCheckResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new FakeUpdateService { CheckGate = gate };
        var viewModel = CreateViewModel(service);

        var execution = viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsChecking);
        Assert.False(viewModel.CheckForUpdatesCommand.CanExecute(null));
        Assert.False(viewModel.DownloadUpdateCommand.CanExecute(null));

        gate.SetResult(new UpdateCheckResult(
            UpdateCheckStatus.UpToDate,
            new SemanticVersion(1, 0, 0),
            null,
            "已是最新版本"));
        await execution;

        Assert.False(viewModel.IsChecking);
        Assert.True(viewModel.CheckForUpdatesCommand.CanExecute(null));
    }

    [Fact]
    public async Task Commands_are_disabled_while_downloading()
    {
        var release = CreateRelease();
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本")
        };
        var viewModel = CreateViewModel(service);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        var gate = new TaskCompletionSource<UpdateDownloadResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        service.DownloadGate = gate;

        var execution = viewModel.DownloadUpdateCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsDownloading);
        Assert.False(viewModel.CheckForUpdatesCommand.CanExecute(null));
        Assert.False(viewModel.DownloadUpdateCommand.CanExecute(null));

        gate.SetResult(new UpdateDownloadResult(true, "/tmp/update.zip", "更新包已下载并通过 SHA-256 校验。"));
        await execution;

        Assert.False(viewModel.IsDownloading);
        Assert.True(viewModel.CheckForUpdatesCommand.CanExecute(null));
        Assert.True(viewModel.DownloadUpdateCommand.CanExecute(null));
    }

    [Fact]
    public async Task Download_success_sets_path_and_progress()
    {
        var release = CreateRelease();
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本"),
            DownloadResult = new UpdateDownloadResult(
                true,
                "/tmp/updates/BAWindowsTools-win-x64.zip",
                "更新包已下载并通过 SHA-256 校验。"),
            DownloadProgressReport = 0.5
        };
        var viewModel = CreateViewModel(service);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        await viewModel.DownloadUpdateCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => viewModel.DownloadProgress > 0);

        Assert.Equal(50d, viewModel.DownloadProgress, 6);
        Assert.Equal("/tmp/updates/BAWindowsTools-win-x64.zip", viewModel.DownloadPath);
        Assert.Contains("SHA-256", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Same(release, service.LastRelease);
        Assert.Equal(DownloadDirectory, service.LastDestinationDirectory);
        Assert.False(viewModel.IsDownloading);
        Assert.True(viewModel.OpenDownloadFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task Download_failure_keeps_retry_state()
    {
        var release = CreateRelease();
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本"),
            DownloadResult = new UpdateDownloadResult(false, null, "更新包校验失败。")
        };
        var viewModel = CreateViewModel(service);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        await viewModel.DownloadUpdateCommand.ExecuteAsync(null);

        Assert.Equal("更新包校验失败。", viewModel.StatusText);
        Assert.Equal(string.Empty, viewModel.DownloadPath);
        Assert.False(viewModel.IsDownloading);
        Assert.True(viewModel.DownloadUpdateCommand.CanExecute(null));
        Assert.False(viewModel.OpenDownloadFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task Download_exception_sets_status_and_recovers()
    {
        var release = CreateRelease();
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本"),
            DownloadException = new InvalidOperationException("disk full")
        };
        var viewModel = CreateViewModel(service);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        await viewModel.DownloadUpdateCommand.ExecuteAsync(null);

        Assert.Equal("下载更新失败：disk full", viewModel.StatusText);
        Assert.Equal(string.Empty, viewModel.DownloadPath);
        Assert.False(viewModel.IsDownloading);
        Assert.True(viewModel.DownloadUpdateCommand.CanExecute(null));
    }

    [Fact]
    public void Check_is_unsupported_off_windows()
    {
        var service = new FakeUpdateService();
        var viewModel = CreateViewModel(service, isWindows: false);

        Assert.False(viewModel.IsUpdateSupported);
        Assert.Equal("更新检查仅支持 Windows 完整版。", viewModel.SupportMessage);
        Assert.False(viewModel.CheckForUpdatesCommand.CanExecute(null));
        Assert.Equal(0, service.CheckCallCount);
    }

    [Fact]
    public void Check_is_unsupported_for_store_channel()
    {
        var service = new FakeUpdateService();
        var viewModel = CreateViewModel(service, channel: ModuleChannel.Store);

        Assert.False(viewModel.IsUpdateSupported);
        Assert.Equal("Store 版由 Microsoft Store 管理更新。", viewModel.SupportMessage);
        Assert.Equal("Store 版", viewModel.ChannelText);
        Assert.False(viewModel.CheckForUpdatesCommand.CanExecute(null));
        Assert.Equal(0, service.CheckCallCount);
    }

    [Fact]
    public async Task Unsupported_check_does_not_call_update_service()
    {
        var service = new FakeUpdateService();
        var viewModel = CreateViewModel(service, isWindows: false);

        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.Equal(0, service.CheckCallCount);
    }

    [Fact]
    public async Task Open_release_page_calls_shell()
    {
        var release = CreateRelease();
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本")
        };
        var shell = new FakeUserShell();
        var viewModel = CreateViewModel(service, userShell: shell);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        viewModel.OpenReleasePageCommand.Execute(null);

        var url = Assert.Single(shell.OpenedUrls);
        Assert.Equal(release.HtmlUrl, url);
    }

    [Fact]
    public async Task Open_download_folder_calls_shell()
    {
        var release = CreateRelease();
        var path = "/tmp/updates/BAWindowsTools-win-x64.zip";
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本"),
            DownloadResult = new UpdateDownloadResult(true, path, "更新包已下载并通过 SHA-256 校验。")
        };
        var shell = new FakeUserShell();
        var viewModel = CreateViewModel(service, userShell: shell);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);
        await viewModel.DownloadUpdateCommand.ExecuteAsync(null);

        viewModel.OpenDownloadFolderCommand.Execute(null);

        var folder = Assert.Single(shell.OpenedFolders);
        Assert.Equal(Path.GetDirectoryName(path), folder);
    }

    [Fact]
    public async Task Open_release_page_shell_failure_sets_status()
    {
        var release = CreateRelease();
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本")
        };
        var shell = new FakeUserShell
        {
            UrlException = new InvalidOperationException("没有可用的浏览器")
        };
        var viewModel = CreateViewModel(service, userShell: shell);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        viewModel.OpenReleasePageCommand.Execute(null);

        Assert.Equal("无法打开发布页：没有可用的浏览器", viewModel.StatusText);
    }

    [Fact]
    public async Task Open_download_folder_shell_failure_sets_status()
    {
        var release = CreateRelease();
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本"),
            DownloadResult = new UpdateDownloadResult(true, "/tmp/updates/update.zip", "已下载")
        };
        var shell = new FakeUserShell
        {
            FolderException = new InvalidOperationException("路径不存在")
        };
        var viewModel = CreateViewModel(service, userShell: shell);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);
        await viewModel.DownloadUpdateCommand.ExecuteAsync(null);

        viewModel.OpenDownloadFolderCommand.Execute(null);

        Assert.Equal("无法打开下载文件夹：路径不存在", viewModel.StatusText);
    }

    [Fact]
    public async Task Download_can_be_cancelled()
    {
        var release = CreateRelease();
        var service = new FakeUpdateService
        {
            CheckResult = Available(release, "发现新版本"),
            DownloadWaitsForCancellation = true
        };
        var viewModel = CreateViewModel(service);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        var execution = viewModel.DownloadUpdateCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsDownloading);
        viewModel.DownloadUpdateCommand.Cancel();
        await execution;

        Assert.Equal("已取消下载。", viewModel.StatusText);
        Assert.False(viewModel.IsDownloading);
        Assert.True(viewModel.DownloadUpdateCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/file")]
    public void User_shell_rejects_non_http_urls(string url)
    {
        var shell = new UserShell();

        Assert.Throws<ArgumentException>(() => shell.OpenUrl(url));
    }

    private static AboutPageViewModel CreateViewModel(
        FakeUpdateService updateService,
        bool isWindows = true,
        ModuleChannel channel = ModuleChannel.Full,
        FakeUserShell? userShell = null)
    {
        return new AboutPageViewModel(
            updateService,
            new StubPlatform(isWindows),
            channel,
            userShell ?? new FakeUserShell(),
            DownloadDirectory);
    }

    private static UpdateCheckResult Available(UpdateRelease release, string message)
    {
        return new UpdateCheckResult(
            UpdateCheckStatus.UpdateAvailable,
            new SemanticVersion(1, 0, 0),
            release,
            message);
    }

    private static UpdateRelease CreateRelease(string notes = "新增功能")
    {
        return new UpdateRelease(
            new SemanticVersion(2, 0, 0),
            "v2.0.0",
            "v2.0.0",
            notes,
            "https://example.com/releases/v2.0.0",
            DateTimeOffset.UtcNow,
            []);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
    }

    private sealed class FakeUpdateService : IUpdateService
    {
        public SemanticVersion CurrentVersion { get; set; } = new(1, 0, 0);

        public UpdateCheckResult CheckResult { get; set; } = new(
            UpdateCheckStatus.UpToDate,
            new SemanticVersion(1, 0, 0),
            null,
            "已是最新版本");

        public UpdateDownloadResult DownloadResult { get; set; } = new(
            true,
            "/tmp/update.zip",
            "更新包已下载并通过 SHA-256 校验。");

        public double? DownloadProgressReport { get; set; }

        public Exception? CheckException { get; set; }

        public Exception? DownloadException { get; set; }

        public bool DownloadWaitsForCancellation { get; set; }

        public TaskCompletionSource<UpdateCheckResult>? CheckGate { get; set; }

        public TaskCompletionSource<UpdateDownloadResult>? DownloadGate { get; set; }

        public int CheckCallCount { get; private set; }

        public int DownloadCallCount { get; private set; }

        public UpdateRelease? LastRelease { get; private set; }

        public string? LastDestinationDirectory { get; private set; }

        public Task<UpdateCheckResult> CheckForUpdatesAsync(
            CancellationToken cancellationToken = default)
        {
            CheckCallCount++;

            if (CheckException is not null)
            {
                return Task.FromException<UpdateCheckResult>(CheckException);
            }

            return CheckGate?.Task ?? Task.FromResult(CheckResult);
        }

        public Task<UpdateDownloadResult> DownloadUpdateAsync(
            UpdateRelease release,
            string destinationDirectory,
            IProgress<double>? progress = null,
            CancellationToken cancellationToken = default)
        {
            DownloadCallCount++;
            LastRelease = release;
            LastDestinationDirectory = destinationDirectory;

            if (DownloadProgressReport is { } value)
            {
                progress?.Report(value);
            }

            if (DownloadException is not null)
            {
                return Task.FromException<UpdateDownloadResult>(DownloadException);
            }

            if (DownloadWaitsForCancellation)
            {
                return WaitForCancellationAsync(cancellationToken);
            }

            return DownloadGate?.Task ?? Task.FromResult(DownloadResult);
        }

        private static async Task<UpdateDownloadResult> WaitForCancellationAsync(
            CancellationToken cancellationToken)
        {
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, cancellationToken);
            return new UpdateDownloadResult(false, null, "已取消");
        }
    }

    private sealed class FakeUserShell : IUserShell
    {
        public List<string> OpenedUrls { get; } = [];

        public List<string> OpenedFolders { get; } = [];

        public Exception? UrlException { get; set; }

        public Exception? FolderException { get; set; }

        public void OpenUrl(string url)
        {
            if (UrlException is not null)
            {
                throw UrlException;
            }

            OpenedUrls.Add(url);
        }

        public void OpenFolder(string path)
        {
            if (FolderException is not null)
            {
                throw FolderException;
            }

            OpenedFolders.Add(path);
        }
    }

    private sealed class StubPlatform : IPlatformInfo
    {
        public StubPlatform(bool isWindows)
        {
            IsWindows = isWindows;
        }

        public string OsDescription => "Windows 11";

        public Version OsVersion => new(10, 0, 22631);

        public bool IsWindows { get; }
    }
}
