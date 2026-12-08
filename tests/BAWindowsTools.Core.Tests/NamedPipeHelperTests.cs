using BAWindowsTools.Core.Ipc;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Tests;

public sealed class NamedPipeHelperTests
{
    [Fact]
    public async Task Client_and_server_round_trip_ping()
    {
        var pipeName = "bawt.test." + Guid.NewGuid().ToString("N")[..8];
        var handler = new HelperProtocolHandler(new StubPlatform());
        var server = new NamedPipeHelperServer(pipeName, handler);

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var serverTask = Task.Run(() => server.RunAsync(cancellation.Token), cancellation.Token);

        try
        {
            var client = new NamedPipeHelperClient(pipeName);
            HelperResponse? response = null;

            for (var attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    response = await client.ExecuteAsync(
                        new HelperRequest(Guid.NewGuid(), "ping"),
                        cancellation.Token);
                    break;
                }
                catch (Exception exception) when (exception is IOException or TimeoutException)
                {
                    await Task.Delay(50, cancellation.Token);
                }
            }

            Assert.NotNull(response);
            Assert.True(response.Success);
            Assert.Equal("pong", response.Payload);
        }
        finally
        {
            cancellation.Cancel();

            try
            {
                await serverTask;
            }
            catch (OperationCanceledException)
            {
                // Expected when the test cancels the server.
            }
            catch (IOException)
            {
                // The pipe may be torn down while the server is waiting for a client.
            }
        }
    }

    private sealed class StubPlatform : IPlatformInfo
    {
        public string OsDescription => "test platform";

        public Version OsVersion => new(10, 0, 22621);

        public bool IsWindows => false;
    }
}
