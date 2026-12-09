using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace BAWindowsTools.Core.Updates;

/// <summary>
/// 通过 GitHub Releases API 获取最新发布信息。
/// </summary>
public sealed class GitHubReleaseSource : IUpdateSource
{
    private const string GitHubUserAgent = "BAWindowsTools";
    private const string GitHubAccept = "application/vnd.github+json";

    private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _httpClient;
    private readonly UpdateOptions _options;

    public GitHubReleaseSource(HttpClient httpClient, UpdateOptions options)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));

        if (_options.ApiBaseUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("更新 API 地址必须使用 HTTPS。", nameof(options));
        }
    }

    public async Task<UpdateRelease> GetLatestReleaseAsync(
        bool includePrereleases,
        CancellationToken cancellationToken = default)
    {
        const string relativePath = "releases?per_page=100";

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(ApiTimeout);
        var token = timeoutSource.Token;

        var requestUri = BuildUri($"repos/{_options.RepositorySlug}/{relativePath}");
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.TryAddWithoutValidation("User-Agent", GitHubUserAgent);
        request.Headers.TryAddWithoutValidation("Accept", GitHubAccept);

        using var response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        EnsureHttpsResponse(response);

        await using var stream = await response.Content
            .ReadAsStreamAsync(token)
            .ConfigureAwait(false);
        using var document = await JsonDocument
            .ParseAsync(stream, cancellationToken: token)
            .ConfigureAwait(false);

        return ParseLatestFromList(document.RootElement, includePrereleases);
    }

    private UpdateRelease ParseLatestFromList(JsonElement root, bool includePrereleases)
    {
        if (root.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("更新源返回的发布列表格式不正确。");
        }

        UpdateRelease? latest = null;
        foreach (var element in root.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object || IsTrue(element, "draft"))
            {
                continue;
            }

            if (!TryParseTag(GetOptionalString(element, "tag_name"), out var version))
            {
                continue;
            }

            if (!includePrereleases &&
                (version.IsPrerelease || IsTrue(element, "prerelease")))
            {
                continue;
            }

            var release = ParseReleaseOrNull(element);
            if (release is null)
            {
                continue;
            }

            if (release.FindAsset(_options.AssetName) is null)
            {
                continue;
            }

            if (latest is null || release.Version > latest.Version)
            {
                latest = release;
            }
        }

        return latest ?? throw new UpdateNotAvailableException("更新源未返回可用的发布版本。");
    }

    private static UpdateRelease? ParseReleaseOrNull(JsonElement element)
    {
        try
        {
            return ParseRelease(element);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static UpdateRelease ParseRelease(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("更新源返回的发布数据格式不正确。");
        }

        var tagName = GetRequiredString(element, "tag_name");
        if (!TryParseTag(tagName, out var version))
        {
            throw new InvalidDataException($"无法解析发布版本号：{tagName}");
        }

        var title = GetOptionalString(element, "name");
        if (string.IsNullOrWhiteSpace(title))
        {
            title = tagName;
        }

        var notes = GetOptionalString(element, "body") ?? string.Empty;
        var htmlUrl = GetOptionalString(element, "html_url") ?? string.Empty;

        return new UpdateRelease(
            version,
            tagName,
            title,
            notes,
            htmlUrl,
            ParsePublishedAt(element),
            ParseAssets(element));
    }

    private static IReadOnlyList<UpdateAsset> ParseAssets(JsonElement releaseElement)
    {
        if (!releaseElement.TryGetProperty("assets", out var assetsElement) ||
            assetsElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var assets = new List<UpdateAsset>();
        foreach (var assetElement in assetsElement.EnumerateArray())
        {
            if (assetElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("更新源返回的资产数据格式不正确。");
            }

            var name = GetRequiredString(assetElement, "name");
            var urlText = GetRequiredString(assetElement, "browser_download_url");
            if (!Uri.TryCreate(urlText, UriKind.Absolute, out var downloadUrl) ||
                downloadUrl.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidDataException($"更新资产 {name} 的下载地址不是 HTTPS。");
            }

            var size = assetElement.TryGetProperty("size", out var sizeElement) &&
                sizeElement.TryGetInt64(out var parsedSize)
                ? parsedSize
                : 0L;

            assets.Add(new UpdateAsset(
                name,
                downloadUrl,
                size,
                GetOptionalString(assetElement, "digest")));
        }

        return assets;
    }

    private static DateTimeOffset? ParsePublishedAt(JsonElement element)
    {
        var text = GetOptionalString(element, "published_at");
        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var publishedAt)
            ? publishedAt
            : null;
    }

    private static bool TryParseTag(
        [NotNullWhen(true)] string? tagName,
        [NotNullWhen(true)] out SemanticVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(tagName))
        {
            return false;
        }

        var text = tagName.Trim();
        if (text.Length > 1 && (text[0] == 'v' || text[0] == 'V') && char.IsAsciiDigit(text[1]))
        {
            text = text[1..];
        }

        if (!SemanticVersion.TryParse(text, out var parsed))
        {
            return false;
        }

        version = parsed;
        return true;
    }

    private static bool IsTrue(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) &&
            value.ValueKind == JsonValueKind.True;
    }

    private static string GetRequiredString(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var value) &&
            value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        throw new InvalidDataException($"更新源返回的数据缺少字段 {propertyName}。");
    }

    private static string? GetOptionalString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) &&
            value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static void EnsureHttpsResponse(HttpResponseMessage response)
    {
        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is not null && finalUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidDataException("更新请求被重定向到非 HTTPS 地址，已拒绝。");
        }
    }

    private Uri BuildUri(string relativePath)
    {
        var baseText = _options.ApiBaseUri.AbsoluteUri;
        if (!baseText.EndsWith("/", StringComparison.Ordinal))
        {
            baseText += "/";
        }

        return new Uri(new Uri(baseText, UriKind.Absolute), relativePath);
    }
}
