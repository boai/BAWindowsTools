using System.Net;
using System.Text.Json;

using BAWindowsTools.Core.Updates;

namespace BAWindowsTools.Core.Tests;

public sealed class UpdateServiceTests
{
    [Fact]
    public async Task Newer_version_reports_update_available()
    {
        var currentVersion = SemanticVersion.Parse("1.0.0-beta.1");
        var release = CreateRelease("1.0.0-beta.2");
        var source = new FakeUpdateSource((_, _) => Task.FromResult(release));
        var service = new UpdateService(
            source,
            new FakeUpdateDownloader(),
            currentVersion,
            includePrereleases: true);

        var result = await service.CheckForUpdatesAsync();

        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
        Assert.True(result.IsUpdateAvailable);
        Assert.Same(release, result.Release);
        Assert.Equal(
            "发现新版本 v1.0.0-beta.2（当前 v1.0.0-beta.1）",
            result.Message);
        Assert.Equal(currentVersion, result.CurrentVersion);
    }

    [Fact]
    public async Task Same_version_reports_up_to_date()
    {
        var service = CreateService(
            CreateRelease("1.0.0"),
            currentVersion: "1.0.0");

        var result = await service.CheckForUpdatesAsync();

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        Assert.False(result.IsUpdateAvailable);
        Assert.Equal("已是最新版本", result.Message);
    }

    [Fact]
    public async Task Older_version_reports_up_to_date()
    {
        var service = CreateService(
            CreateRelease("0.9.0"),
            currentVersion: "1.0.0");

        var result = await service.CheckForUpdatesAsync();

        Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        Assert.False(result.IsUpdateAvailable);
        Assert.Equal("已是最新版本", result.Message);
    }

    [Fact]
    public async Task Http_failure_maps_to_connection_error_message()
    {
        await AssertFailedAsync(
            new HttpRequestException("连接失败"),
            "无法连接更新服务器，请稍后重试。");
    }

    [Fact]
    public async Task Timeout_maps_to_timeout_message()
    {
        await AssertFailedAsync(
            new TaskCanceledException("请求超时"),
            "检查更新超时，请稍后重试。");
    }

    [Fact]
    public async Task NotFound_maps_to_no_release_message()
    {
        await AssertFailedAsync(
            new HttpRequestException("not found", null, HttpStatusCode.NotFound),
            "更新源暂无可用发布版本。");
    }

    [Fact]
    public async Task RateLimited_maps_to_rejection_message()
    {
        await AssertFailedAsync(
            new HttpRequestException("forbidden", null, HttpStatusCode.Forbidden),
            "更新源暂时拒绝请求，请稍后重试。");
        await AssertFailedAsync(
            new HttpRequestException("too many requests", null, HttpStatusCode.TooManyRequests),
            "更新源暂时拒绝请求，请稍后重试。");
    }

    [Fact]
    public async Task Empty_release_list_maps_to_no_release_message()
    {
        await AssertFailedAsync(
            new UpdateNotAvailableException("更新源未返回可用的发布版本。"),
            "更新源暂无可用发布版本。");
    }

    [Fact]
    public async Task Invalid_source_data_maps_to_parse_error_message()
    {
        await AssertFailedAsync(
            new InvalidDataException("bad data"),
            "更新源返回的数据无法解析。");
        await AssertFailedAsync(
            new JsonException("bad json"),
            "更新源返回的数据无法解析。");
    }

    [Fact]
    public async Task User_cancellation_is_propagated()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        var source = new FakeUpdateSource((_, cancellationToken) =>
            Task.FromException<UpdateRelease>(new OperationCanceledException(cancellationToken)));
        var service = new UpdateService(
            source,
            new FakeUpdateDownloader(),
            SemanticVersion.Parse("1.0.0"),
            includePrereleases: false);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.CheckForUpdatesAsync(cancellationTokenSource.Token));
    }

    [Fact]
    public async Task Include_prereleases_is_forwarded_to_source()
    {
        var prereleaseSource = new FakeUpdateSource(
            (_, _) => Task.FromResult(CreateRelease("1.0.0")));
        var prereleaseService = new UpdateService(
            prereleaseSource,
            new FakeUpdateDownloader(),
            SemanticVersion.Parse("1.0.0"),
            includePrereleases: true);

        await prereleaseService.CheckForUpdatesAsync();

        Assert.True(prereleaseSource.LastIncludePrereleases);

        var stableSource = new FakeUpdateSource(
            (_, _) => Task.FromResult(CreateRelease("1.0.0")));
        var stableService = new UpdateService(
            stableSource,
            new FakeUpdateDownloader(),
            SemanticVersion.Parse("1.0.0"),
            includePrereleases: false);

        await stableService.CheckForUpdatesAsync();

        Assert.False(stableSource.LastIncludePrereleases);
    }

    [Fact]
    public async Task Download_update_is_delegated_to_downloader()
    {
        var release = CreateRelease("1.1.0");
        var expectedResult = new UpdateDownloadResult(true, "/tmp/update.zip", "下载成功");
        var progress = new Progress<double>();
        using var cancellationTokenSource = new CancellationTokenSource();
        var downloader = new FakeUpdateDownloader
        {
            Handler = (_, _, _, _) => Task.FromResult(expectedResult)
        };
        var service = new UpdateService(
            new FakeUpdateSource((_, _) => Task.FromResult(release)),
            downloader,
            SemanticVersion.Parse("1.0.0"),
            includePrereleases: false);

        var result = await service.DownloadUpdateAsync(
            release,
            "/tmp/destination",
            progress,
            cancellationTokenSource.Token);

        Assert.Same(expectedResult, result);
        Assert.Same(release, downloader.LastRelease);
        Assert.Equal("/tmp/destination", downloader.LastDestinationDirectory);
        Assert.Same(progress, downloader.LastProgress);
        Assert.Equal(cancellationTokenSource.Token, downloader.LastCancellationToken);
    }

    private static async Task AssertFailedAsync(Exception exception, string expectedMessage)
    {
        var source = new FakeUpdateSource(
            (_, _) => Task.FromException<UpdateRelease>(exception));
        var service = new UpdateService(
            source,
            new FakeUpdateDownloader(),
            SemanticVersion.Parse("1.0.0"),
            includePrereleases: false);

        var result = await service.CheckForUpdatesAsync();

        Assert.Equal(UpdateCheckStatus.Failed, result.Status);
        Assert.False(result.IsUpdateAvailable);
        Assert.Null(result.Release);
        Assert.Equal(SemanticVersion.Parse("1.0.0"), result.CurrentVersion);
        Assert.Equal(expectedMessage, result.Message);
    }

    private static UpdateService CreateService(
        UpdateRelease release,
        string currentVersion)
    {
        var source = new FakeUpdateSource((_, _) => Task.FromResult(release));
        return new UpdateService(
            source,
            new FakeUpdateDownloader(),
            SemanticVersion.Parse(currentVersion),
            includePrereleases: false);
    }

    private static UpdateRelease CreateRelease(string version)
    {
        return new UpdateRelease(
            SemanticVersion.Parse(version),
            "v" + version,
            "BAWindowsTools " + version,
            string.Empty,
            "https://example.test/releases/v" + version,
            null,
            []);
    }

    private sealed class FakeUpdateSource : IUpdateSource
    {
        private readonly Func<bool, CancellationToken, Task<UpdateRelease>> _handler;

        public FakeUpdateSource(Func<bool, CancellationToken, Task<UpdateRelease>> handler)
        {
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        }

        public bool? LastIncludePrereleases { get; private set; }

        public Task<UpdateRelease> GetLatestReleaseAsync(
            bool includePrereleases,
            CancellationToken cancellationToken = default)
        {
            LastIncludePrereleases = includePrereleases;
            return _handler(includePrereleases, cancellationToken);
        }
    }

    private sealed class FakeUpdateDownloader : IUpdateDownloader
    {
        public Func<
            UpdateRelease,
            string,
            IProgress<double>?,
            CancellationToken,
            Task<UpdateDownloadResult>> Handler
        { get; set; } =
            (_, _, _, _) => Task.FromException<UpdateDownloadResult>(
                new InvalidOperationException("测试未配置下载器。"));

        public UpdateRelease? LastRelease { get; private set; }

        public string? LastDestinationDirectory { get; private set; }

        public IProgress<double>? LastProgress { get; private set; }

        public CancellationToken LastCancellationToken { get; private set; }

        public Task<UpdateDownloadResult> DownloadAndVerifyAsync(
            UpdateRelease release,
            string destinationDirectory,
            IProgress<double>? progress = null,
            CancellationToken cancellationToken = default)
        {
            LastRelease = release;
            LastDestinationDirectory = destinationDirectory;
            LastProgress = progress;
            LastCancellationToken = cancellationToken;
            return Handler(release, destinationDirectory, progress, cancellationToken);
        }
    }
}
