using System.Net;
using System.Security.Cryptography;
using System.Text;

using BAWindowsTools.Core.Updates;

namespace BAWindowsTools.Core.Tests;

public sealed class UpdateDownloaderTests
{
    private const string ZipName = "BAWindowsTools-win-x64.zip";
    private const string ChecksumsName = "SHA256SUMS";

    private static readonly byte[] Payload =
        Encoding.UTF8.GetBytes("BAWindowsTools 更新包内容，用于下载与校验测试。");

    [Fact]
    public async Task Downloads_and_verifies_with_checksums_file()
    {
        var directory = CreateTempDirectory();
        try
        {
            var hash = ComputeHash(Payload);
            var release = CreateRelease(digest: null, includeChecksums: true);
            var handler = CreateHandler(ZipName, content =>
                content.EndsWith(ChecksumsName, StringComparison.Ordinal)
                    ? $"{hash}  {ZipName}\n"
                    : null);
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());
            var progress = new ProgressRecorder();

            var result = await downloader.DownloadAndVerifyAsync(release, directory, progress);

            Assert.True(result.Success);
            var expectedPath = Path.GetFullPath(Path.Combine(directory, ZipName));
            Assert.Equal(expectedPath, result.FilePath);
            Assert.True(File.Exists(expectedPath));
            Assert.Equal(Payload, await File.ReadAllBytesAsync(expectedPath));
            Assert.False(
                File.Exists(expectedPath + ".download"),
                "校验通过后不应残留临时文件。");
            Assert.NotEmpty(progress.Values);
            Assert.Equal(1d, progress.Values[^1]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("{0}  {1}")]
    [InlineData("{0} *{1}")]
    [InlineData("{0}")]
    public async Task Accepts_supported_checksum_formats(string format)
    {
        var directory = CreateTempDirectory();
        try
        {
            var hash = ComputeHash(Payload);
            var checksumText = format
                .Replace("{0}", hash, StringComparison.Ordinal)
                .Replace("{1}", ZipName, StringComparison.Ordinal)
                + "\n";
            var release = CreateRelease(digest: null, includeChecksums: true);
            var handler = CreateHandler(ZipName, content =>
                content.EndsWith(ChecksumsName, StringComparison.Ordinal)
                    ? checksumText
                    : null);
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.True(result.Success, result.Message);
            Assert.True(File.Exists(Path.Combine(directory, ZipName)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Prefers_asset_digest_over_checksums_file()
    {
        var directory = CreateTempDirectory();
        try
        {
            var digest = "SHA256:" + ComputeHash(Payload).ToUpperInvariant();
            var release = CreateRelease(digest, includeChecksums: true);

            var handler = new FakeHttpMessageHandler((request, _) =>
            {
                var path = request.RequestUri!.AbsolutePath;
                if (path.EndsWith(ChecksumsName, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("存在资产 digest 时不应读取校验文件。");
                }

                return Task.FromResult(FakeHttpMessageHandler.BinaryResponse(Payload));
            });
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.True(result.Success, result.Message);
            var request = Assert.Single(handler.Requests);
            Assert.EndsWith(ZipName, request.RequestUri!.AbsolutePath, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Hash_mismatch_fails_without_leaving_files()
    {
        var directory = CreateTempDirectory();
        try
        {
            var expectedHash = new string('0', 64);
            var actualHash = ComputeHash(Payload);
            var release = CreateRelease("sha256:" + expectedHash, includeChecksums: false);
            var handler = CreateHandler(ZipName, _ => null);
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.False(result.Success);
            Assert.Null(result.FilePath);
            Assert.Contains(expectedHash, result.Message, StringComparison.Ordinal);
            Assert.Contains(actualHash, result.Message, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Rejects_download_when_no_sha256_information_exists()
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease(digest: null, includeChecksums: false);
            var handler = CreateHandler(ZipName, _ => null);
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.False(result.Success);
            Assert.Null(result.FilePath);
            Assert.Equal("发布缺少 SHA-256 校验信息，已拒绝下载", result.Message);
            Assert.Empty(handler.Requests);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Http_failure_returns_failed_result_and_cleans_temp_file()
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease("sha256:" + ComputeHash(Payload), includeChecksums: false);
            var handler = new FakeHttpMessageHandler(
                (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.False(result.Success);
            Assert.Null(result.FilePath);
            Assert.Equal("下载更新包失败，请检查网络后重试。", result.Message);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Idle_download_times_out_and_cleans_temp_file()
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease("sha256:" + ComputeHash(Payload), includeChecksums: false);
            var handler = new FakeHttpMessageHandler((_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(new BlockingReadStream())
                }));
            using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            var options = new UpdateOptions { DownloadIdleTimeout = TimeSpan.FromMilliseconds(50) };
            var downloader = new UpdateDownloader(httpClient, options);

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.False(result.Success);
            Assert.Equal("下载更新超时，请稍后重试。", result.Message);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task User_cancellation_is_propagated_and_cleans_temp_file()
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease("sha256:" + ComputeHash(Payload), includeChecksums: false);
            var handler = new FakeHttpMessageHandler((_, _) =>
                Task.FromResult(FakeHttpMessageHandler.BinaryResponse(Payload)));
            using var httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());
            using var cancellationSource = new CancellationTokenSource();
            await cancellationSource.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => downloader.DownloadAndVerifyAsync(
                    release,
                    directory,
                    cancellationToken: cancellationSource.Token));

            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Checksums_file_with_bom_and_path_prefix_is_accepted()
    {
        var directory = CreateTempDirectory();
        try
        {
            var hash = ComputeHash(Payload);
            var checksumText = "\uFEFF" + hash + "  dist/" + ZipName + "\n";
            var release = CreateRelease(digest: null, includeChecksums: true);
            var handler = CreateHandler(ZipName, content =>
                content.EndsWith(ChecksumsName, StringComparison.Ordinal)
                    ? checksumText
                    : null);
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.True(result.Success, result.Message);
            Assert.True(File.Exists(Path.Combine(directory, ZipName)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Rejects_invalid_digest_without_downloading()
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease("sha256:not-a-hash", includeChecksums: true);
            var handler = CreateHandler(ZipName, _ => null);
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.False(result.Success);
            Assert.Contains("格式无效", result.Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public async Task Rejects_dot_asset_names(string assetName)
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease(
                "sha256:" + ComputeHash(Payload),
                includeChecksums: false,
                zipName: assetName);
            var handler = CreateHandler(ZipName, _ => null);
            using var httpClient = new HttpClient(handler);
            var options = new UpdateOptions { AssetName = assetName };
            var downloader = new UpdateDownloader(httpClient, options);

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.False(result.Success);
            Assert.Contains("文件名无效", result.Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Rejects_non_https_download_url()
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease(
                "sha256:" + ComputeHash(Payload),
                includeChecksums: false);
            var insecureRelease = release with
            {
                Assets =
                [
                    new UpdateAsset(
                        ZipName,
                        new Uri("http://example.test/" + ZipName),
                        Payload.Length,
                        release.Assets[0].Sha256Digest)
                ]
            };
            var handler = CreateHandler(ZipName, _ => null);
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(insecureRelease, directory);

            Assert.False(result.Success);
            Assert.Contains("不是 HTTPS", result.Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Checksums_download_failure_has_specific_message()
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease(digest: null, includeChecksums: true);
            var handler = new FakeHttpMessageHandler(
                (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.False(result.Success);
            Assert.Equal("获取 SHA-256 校验信息失败，请稍后重试。", result.Message);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Timeout_returns_failed_result_and_cleans_temp_file()
    {
        var directory = CreateTempDirectory();
        try
        {
            var release = CreateRelease("sha256:" + ComputeHash(Payload), includeChecksums: false);
            var handler = new FakeHttpMessageHandler(
                (_, _) => Task.FromException<HttpResponseMessage>(
                    new TaskCanceledException("请求超时")));
            using var httpClient = new HttpClient(handler);
            var downloader = new UpdateDownloader(httpClient, new UpdateOptions());

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.False(result.Success);
            Assert.Null(result.FilePath);
            Assert.Equal("下载更新超时，请稍后重试。", result.Message);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Strips_path_components_from_asset_name()
    {
        var directory = CreateTempDirectory();
        try
        {
            var assetName = "../" + ZipName;
            var release = CreateRelease(
                "sha256:" + ComputeHash(Payload),
                includeChecksums: false,
                zipName: assetName);
            var handler = CreateHandler(ZipName, _ => null);
            using var httpClient = new HttpClient(handler);
            var options = new UpdateOptions { AssetName = assetName };
            var downloader = new UpdateDownloader(httpClient, options);

            var result = await downloader.DownloadAndVerifyAsync(release, directory);

            Assert.True(result.Success, result.Message);
            var expectedPath = Path.GetFullPath(Path.Combine(directory, ZipName));
            Assert.Equal(expectedPath, result.FilePath);
            Assert.True(File.Exists(expectedPath));
            var outsidePath = Path.GetFullPath(Path.Combine(directory, "..", ZipName));
            Assert.False(File.Exists(outsidePath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static FakeHttpMessageHandler CreateHandler(
        string zipName,
        Func<string, string?> checksumsContent)
    {
        return new FakeHttpMessageHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            var content = checksumsContent(path);
            if (content is not null)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(content, Encoding.UTF8)
                });
            }

            if (path.EndsWith(zipName, StringComparison.Ordinal))
            {
                return Task.FromResult(FakeHttpMessageHandler.BinaryResponse(Payload));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });
    }

    private static UpdateRelease CreateRelease(
        string? digest,
        bool includeChecksums,
        string zipName = ZipName)
    {
        var assets = new List<UpdateAsset>
        {
            new(
                zipName,
                new Uri("https://example.test/releases/" + Path.GetFileName(zipName)),
                Payload.Length,
                digest)
        };

        if (includeChecksums)
        {
            assets.Add(new UpdateAsset(
                ChecksumsName,
                new Uri("https://example.test/releases/" + ChecksumsName),
                0,
                null));
        }

        return new UpdateRelease(
            new SemanticVersion(1, 0, 0),
            "v1.0.0",
            "BAWindowsTools 1.0.0",
            string.Empty,
            "https://example.test/releases/v1.0.0",
            null,
            assets);
    }

    private static string ComputeHash(byte[] content)
    {
        return Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-update-download-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private sealed class ProgressRecorder : IProgress<double>
    {
        public List<double> Values { get; } = [];

        public void Report(double value)
        {
            Values.Add(value);
        }
    }

    private sealed class BlockingReadStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        public override void SetLength(long value)
            => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();
    }
}
