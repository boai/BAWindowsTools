using System.Text.Json;

using BAWindowsTools.Core.Ipc;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Tests;

public sealed class HelperProtocolTests
{
    private static readonly StubPlatform Platform = new();

    [Fact]
    public async Task Ping_returns_pong()
    {
        var handler = new HelperProtocolHandler(Platform);
        var request = new HelperRequest(Guid.NewGuid(), "ping");

        var response = await handler.HandleAsync(request);

        Assert.True(response.Success);
        Assert.Equal("pong", response.Payload);
        Assert.Null(response.Error);
    }

    [Fact]
    public async Task Platform_info_returns_platform_description()
    {
        var handler = new HelperProtocolHandler(Platform);
        var request = new HelperRequest(Guid.NewGuid(), "platform.info");

        var response = await handler.HandleAsync(request);

        Assert.True(response.Success);
        Assert.NotNull(response.Payload);
        Assert.Contains("test platform", response.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_command_returns_error()
    {
        var handler = new HelperProtocolHandler(Platform);
        var request = new HelperRequest(Guid.NewGuid(), "does.not.exist");

        var response = await handler.HandleAsync(request);

        Assert.False(response.Success);
        Assert.Contains("does.not.exist", response.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Line_protocol_handles_multiple_requests()
    {
        var handler = new HelperProtocolHandler(Platform);
        var ping = JsonSerializer.Serialize(new HelperRequest(Guid.NewGuid(), "ping"));
        var unknown = JsonSerializer.Serialize(new HelperRequest(Guid.NewGuid(), "unknown"));
        using var input = new StringReader(ping + "\n" + unknown + "\n");
        using var output = new StringWriter();

        await HelperProtocolService.ProcessAsync(input, output, handler);

        var lines = output.ToString()
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);

        var first = JsonSerializer.Deserialize<HelperResponse>(lines[0]);
        var second = JsonSerializer.Deserialize<HelperResponse>(lines[1]);
        Assert.True(first!.Success);
        Assert.Equal("pong", first.Payload);
        Assert.False(second!.Success);
    }

    [Fact]
    public async Task Malformed_json_returns_error_without_crashing()
    {
        var handler = new HelperProtocolHandler(Platform);
        using var input = new StringReader("not-json\n");
        using var output = new StringWriter();

        await HelperProtocolService.ProcessAsync(input, output, handler);

        var line = output.ToString().Trim();
        var response = JsonSerializer.Deserialize<HelperResponse>(line);
        Assert.NotNull(response);
        Assert.False(response.Success);
        Assert.Contains("JSON", response.Error, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubPlatform : IPlatformInfo
    {
        public string OsDescription => "test platform";

        public Version OsVersion => new(10, 0, 22621);

        public bool IsWindows => false;
    }
}
