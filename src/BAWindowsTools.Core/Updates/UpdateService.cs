using System.Net;
using System.Text.Json;

namespace BAWindowsTools.Core.Updates;

/// <summary>
/// 组合更新源与下载器，提供检查更新和下载更新的统一入口。
/// </summary>
public sealed class UpdateService : IUpdateService
{
    private readonly IUpdateSource _source;
    private readonly IUpdateDownloader _downloader;
    private readonly bool _includePrereleases;

    public UpdateService(
        IUpdateSource source,
        IUpdateDownloader downloader,
        SemanticVersion currentVersion,
        bool includePrereleases)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _downloader = downloader ?? throw new ArgumentNullException(nameof(downloader));
        CurrentVersion = currentVersion ?? throw new ArgumentNullException(nameof(currentVersion));
        _includePrereleases = includePrereleases;
    }

    public SemanticVersion CurrentVersion { get; }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var release = await _source
                .GetLatestReleaseAsync(_includePrereleases, cancellationToken)
                .ConfigureAwait(false);

            if (release.Version > CurrentVersion)
            {
                return new UpdateCheckResult(
                    UpdateCheckStatus.UpdateAvailable,
                    CurrentVersion,
                    release,
                    $"发现新版本 v{release.Version}（当前 v{CurrentVersion}）");
            }

            return new UpdateCheckResult(
                UpdateCheckStatus.UpToDate,
                CurrentVersion,
                release,
                "已是最新版本");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            return Failed("检查更新超时，请稍后重试。");
        }
        catch (OperationCanceledException)
        {
            return Failed("检查更新超时，请稍后重试。");
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return Failed("更新源暂无可用发布版本。");
        }
        catch (HttpRequestException exception) when (
            exception.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            return Failed("更新源暂时拒绝请求，请稍后重试。");
        }
        catch (HttpRequestException)
        {
            return Failed("无法连接更新服务器，请稍后重试。");
        }
        catch (UpdateNotAvailableException)
        {
            return Failed("更新源暂无可用发布版本。");
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException)
        {
            return Failed("更新源返回的数据无法解析。");
        }
    }

    public Task<UpdateDownloadResult> DownloadUpdateAsync(
        UpdateRelease release,
        string destinationDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        return _downloader.DownloadAndVerifyAsync(
            release,
            destinationDirectory,
            progress,
            cancellationToken);
    }

    private UpdateCheckResult Failed(string message)
    {
        return new UpdateCheckResult(
            UpdateCheckStatus.Failed,
            CurrentVersion,
            null,
            message);
    }
}
