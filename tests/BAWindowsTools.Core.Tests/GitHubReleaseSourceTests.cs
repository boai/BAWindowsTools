using BAWindowsTools.Core.Updates;

namespace BAWindowsTools.Core.Tests;

public sealed class GitHubReleaseSourceTests
{
    private const string Sha256Digest =
        "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private const string StableReleaseJson = """
        [
          {
            "tag_name": "v1.2.3",
            "name": "BAWindowsTools 1.2.3",
            "body": "本次更新内容",
            "html_url": "https://github.com/boai/BAWindowsTools/releases/tag/v1.2.3",
            "published_at": "2026-12-01T08:30:00Z",
            "draft": false,
            "prerelease": false,
            "assets": [
              {
                "name": "BAWindowsTools-win-x64.zip",
                "browser_download_url": "https://github.com/boai/BAWindowsTools/releases/download/v1.2.3/BAWindowsTools-win-x64.zip",
                "size": 12345678,
                "digest": "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
              },
              {
                "name": "SHA256SUMS",
                "browser_download_url": "https://github.com/boai/BAWindowsTools/releases/download/v1.2.3/SHA256SUMS",
                "size": 128
              }
            ]
          }
        ]
        """;

    [Fact]
    public async Task Stable_channel_uses_releases_list_and_parses_release()
    {
        var handler = new FakeHttpMessageHandler(
            (_, _) => Task.FromResult(FakeHttpMessageHandler.JsonResponse(StableReleaseJson)));
        using var httpClient = new HttpClient(handler);
        var source = new GitHubReleaseSource(httpClient, new UpdateOptions());

        var release = await source.GetLatestReleaseAsync(includePrereleases: false);

        Assert.Equal(new SemanticVersion(1, 2, 3), release.Version);
        Assert.Equal("v1.2.3", release.TagName);
        Assert.Equal("BAWindowsTools 1.2.3", release.Title);
        Assert.Equal("本次更新内容", release.Notes);
        Assert.Equal(
            "https://github.com/boai/BAWindowsTools/releases/tag/v1.2.3",
            release.HtmlUrl);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero),
            release.PublishedAt);

        Assert.Equal(2, release.Assets.Count);

        var archive = release.Assets[0];
        Assert.Equal("BAWindowsTools-win-x64.zip", archive.Name);
        Assert.Equal(
            "https://github.com/boai/BAWindowsTools/releases/download/v1.2.3/BAWindowsTools-win-x64.zip",
            archive.DownloadUrl.AbsoluteUri);
        Assert.Equal(12345678, archive.Size);
        Assert.Equal(Sha256Digest, archive.Sha256Digest);

        Assert.Null(release.Assets[1].Sha256Digest);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://api.github.com/repos/boai/BAWindowsTools/releases?per_page=100",
            request.RequestUri?.AbsoluteUri);
        Assert.Equal("BAWindowsTools", request.UserAgent);
        Assert.Contains("application/vnd.github+json", request.Accept);
    }

    [Fact]
    public async Task Stable_channel_skips_prereleases_drafts_and_releases_without_update_asset()
    {
        const string releasesJson = """
            [
              {
                "tag_name": "v2.0.0-beta.1",
                "name": "2.0.0 beta",
                "draft": false,
                "prerelease": true,
                "assets": [
                  {
                    "name": "BAWindowsTools-win-x64.zip",
                    "browser_download_url": "https://github.com/boai/BAWindowsTools/releases/download/v2.0.0-beta.1/BAWindowsTools-win-x64.zip",
                    "size": 10
                  }
                ]
              },
              {
                "tag_name": "v1.5.0",
                "name": "1.5.0 draft",
                "draft": true,
                "prerelease": false,
                "assets": []
              },
              {
                "tag_name": "v1.4.0",
                "name": "1.4.0 没有更新包",
                "draft": false,
                "prerelease": false,
                "assets": []
              },
              {
                "tag_name": "v1.3.0",
                "name": "1.3.0",
                "draft": false,
                "prerelease": false,
                "assets": [
                  {
                    "name": "BAWindowsTools-win-x64.zip",
                    "browser_download_url": "https://github.com/boai/BAWindowsTools/releases/download/v1.3.0/BAWindowsTools-win-x64.zip",
                    "size": 10
                  }
                ]
              }
            ]
            """;

        var handler = new FakeHttpMessageHandler(
            (_, _) => Task.FromResult(FakeHttpMessageHandler.JsonResponse(releasesJson)));
        using var httpClient = new HttpClient(handler);
        var source = new GitHubReleaseSource(httpClient, new UpdateOptions());

        var release = await source.GetLatestReleaseAsync(includePrereleases: false);

        Assert.Equal(new SemanticVersion(1, 3, 0), release.Version);
    }

    [Fact]
    public async Task Prerelease_channel_skips_drafts_and_unparseable_tags()
    {
        const string releasesJson = """
            [
              {
                "tag_name": "v9.9.9",
                "name": "草稿版本",
                "draft": true,
                "assets": []
              },
              {
                "tag_name": "nightly-build",
                "name": "每夜构建",
                "draft": false,
                "assets": []
              },
              {
                "tag_name": "1.0.0-beta.2",
                "name": "",
                "draft": false,
                "published_at": "2026-12-05T10:00:00Z",
                "assets": [
                  {
                    "name": "BAWindowsTools-win-x64.zip",
                    "browser_download_url": "https://github.com/boai/BAWindowsTools/releases/download/1.0.0-beta.2/BAWindowsTools-win-x64.zip",
                    "size": 2048
                  }
                ]
              },
              {
                "tag_name": "v0.9.0",
                "draft": false,
                "assets": []
              }
            ]
            """;

        var handler = new FakeHttpMessageHandler(
            (_, _) => Task.FromResult(FakeHttpMessageHandler.JsonResponse(releasesJson)));
        using var httpClient = new HttpClient(handler);
        var source = new GitHubReleaseSource(httpClient, new UpdateOptions());

        var release = await source.GetLatestReleaseAsync(includePrereleases: true);

        Assert.Equal(new SemanticVersion(1, 0, 0, "beta.2"), release.Version);
        Assert.Equal("1.0.0-beta.2", release.TagName);
        Assert.Equal("1.0.0-beta.2", release.Title);
        Assert.Equal(string.Empty, release.Notes);
        Assert.Single(release.Assets);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://api.github.com/repos/boai/BAWindowsTools/releases?per_page=100",
            request.RequestUri?.AbsoluteUri);
        Assert.Equal("BAWindowsTools", request.UserAgent);
    }

    [Fact]
    public async Task Prerelease_channel_selects_highest_version_not_newest_release()
    {
        const string releasesJson = """
            [
              {
                "tag_name": "v1.0.0",
                "name": "1.0.0",
                "draft": false,
                "assets": [
                  {
                    "name": "BAWindowsTools-win-x64.zip",
                    "browser_download_url": "https://example.test/1.0.0/BAWindowsTools-win-x64.zip",
                    "size": 10
                  }
                ]
              },
              {
                "tag_name": "v1.1.0",
                "name": "1.1.0",
                "draft": false,
                "assets": [
                  {
                    "name": "BAWindowsTools-win-x64.zip",
                    "browser_download_url": "https://example.test/1.1.0/BAWindowsTools-win-x64.zip",
                    "size": 10
                  }
                ]
              },
              {
                "tag_name": "v0.9.1",
                "name": "0.9.1",
                "draft": false,
                "assets": [
                  {
                    "name": "BAWindowsTools-win-x64.zip",
                    "browser_download_url": "https://example.test/0.9.1/BAWindowsTools-win-x64.zip",
                    "size": 10
                  }
                ]
              }
            ]
            """;

        var handler = new FakeHttpMessageHandler(
            (_, _) => Task.FromResult(FakeHttpMessageHandler.JsonResponse(releasesJson)));
        using var httpClient = new HttpClient(handler);
        var source = new GitHubReleaseSource(httpClient, new UpdateOptions());

        var release = await source.GetLatestReleaseAsync(includePrereleases: true);

        Assert.Equal(new SemanticVersion(1, 1, 0), release.Version);
    }

    [Fact]
    public void Rejects_non_https_api_base_uri()
    {
        using var httpClient = new HttpClient(new FakeHttpMessageHandler(
            (_, _) => Task.FromResult(FakeHttpMessageHandler.JsonResponse("[]"))));
        var options = new UpdateOptions { ApiBaseUri = new Uri("http://api.example.test/") };

        Assert.Throws<ArgumentException>(() => new GitHubReleaseSource(httpClient, options));
    }

    [Fact]
    public async Task Rejects_redirect_to_non_https_endpoint()
    {
        var handler = new FakeHttpMessageHandler((request, _) =>
        {
            var response = FakeHttpMessageHandler.JsonResponse("[]");
            response.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "http://example.test/");
            return Task.FromResult(response);
        });
        using var httpClient = new HttpClient(handler);
        var source = new GitHubReleaseSource(httpClient, new UpdateOptions());

        await Assert.ThrowsAsync<InvalidDataException>(
            () => source.GetLatestReleaseAsync(includePrereleases: false));
    }

    [Theory]
    [InlineData("http://example.test/BAWindowsTools-win-x64.zip")]
    [InlineData("ftp://example.test/BAWindowsTools-win-x64.zip")]
    public async Task Rejects_non_https_asset_urls(string downloadUrl)
    {
        var json = $$"""
            [
              {
                "tag_name": "v1.0.0",
                "name": "1.0.0",
                "draft": false,
                "assets": [
                  {
                    "name": "BAWindowsTools-win-x64.zip",
                    "browser_download_url": "{{downloadUrl}}",
                    "size": 1
                  }
                ]
              }
            ]
            """;

        var handler = new FakeHttpMessageHandler(
            (_, _) => Task.FromResult(FakeHttpMessageHandler.JsonResponse(json)));
        using var httpClient = new HttpClient(handler);
        var source = new GitHubReleaseSource(httpClient, new UpdateOptions());

        await Assert.ThrowsAsync<UpdateNotAvailableException>(
            () => source.GetLatestReleaseAsync(includePrereleases: false));
    }

    [Fact]
    public async Task Stable_channel_rejects_unparseable_tag()
    {
        const string json = """
            [
              {
                "tag_name": "nightly-build",
                "name": "每夜构建",
                "draft": false,
                "assets": []
              }
            ]
            """;

        var handler = new FakeHttpMessageHandler(
            (_, _) => Task.FromResult(FakeHttpMessageHandler.JsonResponse(json)));
        using var httpClient = new HttpClient(handler);
        var source = new GitHubReleaseSource(httpClient, new UpdateOptions());

        await Assert.ThrowsAsync<UpdateNotAvailableException>(
            () => source.GetLatestReleaseAsync(includePrereleases: false));
    }

    [Fact]
    public async Task Propagates_cancellation()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        var handler = new FakeHttpMessageHandler(static (_, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(FakeHttpMessageHandler.JsonResponse("{}"));
        });
        using var httpClient = new HttpClient(handler);
        var source = new GitHubReleaseSource(httpClient, new UpdateOptions());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => source.GetLatestReleaseAsync(
                includePrereleases: false,
                cancellationTokenSource.Token));
    }
}
