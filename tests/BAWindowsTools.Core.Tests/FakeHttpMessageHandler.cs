using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace BAWindowsTools.Core.Tests;

/// <summary>
/// 可编程的假 HTTP 处理器，测试中不访问真实网络。
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

    public FakeHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    public List<FakeHttpRequest> Requests { get; } = [];

    public static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    public static HttpResponseMessage BinaryResponse(byte[] content)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(content)
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return response;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests.Add(new FakeHttpRequest(
            request.Method,
            request.RequestUri,
            GetHeader(request, "User-Agent"),
            GetHeader(request, "Accept")));

        return _handler(request, cancellationToken);
    }

    private static string GetHeader(HttpRequestMessage request, string name)
    {
        return request.Headers.TryGetValues(name, out var values)
            ? string.Join(",", values)
            : string.Empty;
    }

    internal sealed record FakeHttpRequest(
        HttpMethod Method,
        Uri? RequestUri,
        string UserAgent,
        string Accept);
}
