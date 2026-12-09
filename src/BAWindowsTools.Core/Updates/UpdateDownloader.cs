using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace BAWindowsTools.Core.Updates;

/// <summary>
/// 下载更新包，并通过 SHA-256 校验完整性。
/// </summary>
public sealed class UpdateDownloader : IUpdateDownloader
{
    private const int BufferSize = 81920;
    private const int Sha256HexLength = 64;
    private const string Sha256Prefix = "sha256:";
    private const string MissingChecksumMessage = "发布缺少 SHA-256 校验信息，已拒绝下载";

    private static readonly TimeSpan ChecksumsTimeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _httpClient;
    private readonly UpdateOptions _options;

    public UpdateDownloader(HttpClient httpClient, UpdateOptions options)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<UpdateDownloadResult> DownloadAndVerifyAsync(
        UpdateRelease release,
        string destinationDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        var asset = release.FindAsset(_options.AssetName);
        if (asset is null)
        {
            return Failure($"发布中未找到更新包 {_options.AssetName}。");
        }

        if (!IsHttps(asset.DownloadUrl))
        {
            return Failure("更新包下载地址不是 HTTPS，已拒绝下载。");
        }

        var fileName = Path.GetFileName(asset.Name);
        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName is "." or ".." ||
            fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return Failure("更新包文件名无效，已拒绝下载。");
        }

        var fullDestination = Path.GetFullPath(destinationDirectory);
        var destinationRoot = fullDestination
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (destinationRoot.Length == 0)
        {
            destinationRoot = fullDestination;
        }

        var finalPath = Path.GetFullPath(Path.Combine(destinationRoot, fileName));
        var finalDirectory = Path.GetDirectoryName(finalPath)?
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (finalDirectory is null ||
            !string.Equals(finalDirectory, destinationRoot, PathComparison))
        {
            return Failure("更新包路径不在下载目录内，已拒绝下载。");
        }

        var tempPath = $"{finalPath}.{Guid.NewGuid():N}.download";

        try
        {
            string expectedHash;
            if (!string.IsNullOrWhiteSpace(asset.Sha256Digest))
            {
                var digestHash = NormalizeSha256(asset.Sha256Digest);
                if (digestHash is null)
                {
                    return Failure("发布提供的 SHA-256 校验信息格式无效，已拒绝下载。");
                }

                expectedHash = digestHash;
            }
            else
            {
                var checksumsAsset = release.FindAsset(_options.ChecksumsAssetName);
                if (checksumsAsset is null)
                {
                    return Failure(MissingChecksumMessage);
                }

                if (!IsHttps(checksumsAsset.DownloadUrl))
                {
                    return Failure("校验文件下载地址不是 HTTPS，已拒绝下载。");
                }

                string checksumText;
                try
                {
                    checksumText = await DownloadStringAsync(
                        checksumsAsset.DownloadUrl,
                        cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (TaskCanceledException)
                {
                    return Failure("获取 SHA-256 校验信息超时，请稍后重试。");
                }
                catch (HttpRequestException)
                {
                    return Failure("获取 SHA-256 校验信息失败，请稍后重试。");
                }
                catch (InvalidDataException exception)
                {
                    return Failure(exception.Message);
                }

                var checksumHash = FindChecksum(checksumText, fileName);
                if (checksumHash is null)
                {
                    return Failure(MissingChecksumMessage);
                }

                expectedHash = checksumHash;
            }

            Directory.CreateDirectory(destinationRoot);
            var actualHash = await DownloadFileAsync(
                asset,
                tempPath,
                progress,
                cancellationToken).ConfigureAwait(false);

            progress?.Report(1d);

            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                return Failure($"更新包校验失败：期望 SHA-256 {expectedHash}，实际 {actualHash}。");
            }

            File.Move(tempPath, finalPath, overwrite: true);
            return new UpdateDownloadResult(true, finalPath, "更新包已下载并通过 SHA-256 校验。");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            return Failure("下载更新超时，请稍后重试。");
        }
        catch (OperationCanceledException)
        {
            return Failure("下载更新超时，请稍后重试。");
        }
        catch (HttpRequestException)
        {
            return Failure("下载更新包失败，请检查网络后重试。");
        }
        catch (InvalidDataException exception)
        {
            return Failure(exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Failure("下载或保存更新包失败，请检查网络、磁盘空间和权限。");
        }
        finally
        {
            DeleteTempFile(tempPath);
        }
    }

    private async Task<string> DownloadFileAsync(
        UpdateAsset asset,
        string tempPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        using var idleSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var idleTimeout = _options.DownloadIdleTimeout > TimeSpan.Zero
            ? _options.DownloadIdleTimeout
            : TimeSpan.FromSeconds(60);
        idleSource.CancelAfter(idleTimeout);
        var token = idleSource.Token;

        using var request = new HttpRequestMessage(HttpMethod.Get, asset.DownloadUrl);
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        EnsureHttpsResponse(response, "更新包下载");

        var totalLength = response.Content.Headers.ContentLength;
        if (totalLength is null or <= 0)
        {
            totalLength = asset.Size > 0 ? asset.Size : null;
        }

        await using var source = await response.Content
            .ReadAsStreamAsync(token)
            .ConfigureAwait(false);
        await using var destination = new FileStream(
            tempPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferSize];
        long totalRead = 0;
        while (true)
        {
            int read;
            try
            {
                idleSource.CancelAfter(idleTimeout);
                read = await source
                    .ReadAsync(buffer.AsMemory(), token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TaskCanceledException("更新包下载超时。");
            }

            if (read <= 0)
            {
                break;
            }

            hash.AppendData(buffer, 0, read);
            await destination
                .WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                .ConfigureAwait(false);
            totalRead += read;

            if (progress is not null && totalLength is > 0)
            {
                progress.Report(Math.Clamp((double)totalRead / totalLength.Value, 0d, 1d));
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private async Task<string> DownloadStringAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(ChecksumsTimeout);
        var token = timeoutSource.Token;

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseContentRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        EnsureHttpsResponse(response, "校验文件下载");

        return await response.Content
            .ReadAsStringAsync(token)
            .ConfigureAwait(false);
    }

    private static string? FindChecksum(string contents, string fileName)
    {
        var text = contents.TrimStart('\uFEFF');
        var lines = text.Split(
            '\n',
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (lines.Length == 1 && IsSha256Hex(lines[0]))
        {
            return lines[0].ToLowerInvariant();
        }

        foreach (var line in lines)
        {
            if (TryParseChecksumLine(line, out var hash, out var entryFileName) &&
                entryFileName is not null &&
                string.Equals(
                    GetFileNameFromChecksumEntry(entryFileName),
                    fileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                return hash;
            }
        }

        return null;
    }

    private static string GetFileNameFromChecksumEntry(string entry)
    {
        var normalized = entry.Replace('\\', '/');
        var separatorIndex = normalized.LastIndexOf('/');
        return separatorIndex >= 0 ? normalized[(separatorIndex + 1)..] : normalized;
    }

    private static bool TryParseChecksumLine(
        string line,
        out string hash,
        [NotNullWhen(true)] out string? fileName)
    {
        hash = string.Empty;
        fileName = null;

        if (line.Length <= Sha256HexLength || !IsSha256Hex(line[..Sha256HexLength]))
        {
            return false;
        }

        var remainder = line[Sha256HexLength..];
        if (remainder[0] != ' ' && remainder[0] != '\t')
        {
            return false;
        }

        var entry = remainder.TrimStart(' ', '\t');
        if (entry.StartsWith('*'))
        {
            entry = entry[1..];
        }

        entry = entry.Trim();
        if (entry.Length == 0)
        {
            return false;
        }

        hash = line[..Sha256HexLength].ToLowerInvariant();
        fileName = entry;
        return true;
    }

    private static bool IsSha256Hex(string value)
    {
        if (value.Length != Sha256HexLength)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    private static string? NormalizeSha256(string value)
    {
        var text = value.Trim();
        if (text.StartsWith(Sha256Prefix, StringComparison.OrdinalIgnoreCase))
        {
            text = text[Sha256Prefix.Length..];
        }

        return IsSha256Hex(text) ? text.ToLowerInvariant() : null;
    }

    private static bool IsHttps(Uri uri)
    {
        return uri.Scheme == Uri.UriSchemeHttps;
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    private static void EnsureHttpsResponse(HttpResponseMessage response, string description)
    {
        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is not null && finalUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidDataException($"{description}被重定向到非 HTTPS 地址，已拒绝。");
        }
    }

    private static void DeleteTempFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // 临时文件清理失败不影响下载结果。
        }
        catch (UnauthorizedAccessException)
        {
            // 临时文件清理失败不影响下载结果。
        }
    }

    private static UpdateDownloadResult Failure(string message)
    {
        return new UpdateDownloadResult(false, null, message);
    }
}
