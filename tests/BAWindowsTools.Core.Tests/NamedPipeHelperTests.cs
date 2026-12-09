using System.IO.Pipes;

using BAWindowsTools.Core.Ipc;
using BAWindowsTools.Sdk;

using Xunit.Abstractions;

namespace BAWindowsTools.Core.Tests;

public sealed class NamedPipeHelperTests
{
    private readonly ITestOutputHelper _output;

    public NamedPipeHelperTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact(Timeout = 30_000)]
    public async Task Client_and_server_round_trip_ping()
    {
        var pipeName = "bawt.test." + Guid.NewGuid().ToString("N")[..8];
        var handler = new HelperProtocolHandler(new StubPlatform());
        var server = new NamedPipeHelperServer(pipeName, handler);

        using var cancellation = new CancellationTokenSource();
        var serverTask = Task.Run(() => server.RunAsync(cancellation.Token));

        try
        {
            _output.WriteLine("client: start");
            var client = new NamedPipeHelperClient(pipeName);
            var response = await client
                .ExecuteAsync(new HelperRequest(Guid.NewGuid(), "ping"))
                .AsTask()
                .WaitAsync(TimeSpan.FromSeconds(10));

            _output.WriteLine($"client: response success={response.Success}");
            Assert.NotNull(response);
            Assert.True(response.Success);
            Assert.Equal("pong", response.Payload);
        }
        catch (Exception exception)
        {
            _output.WriteLine($"client failed: {exception}");
            _output.WriteLine($"server status: {serverTask.Status}");
            if (serverTask.IsFaulted)
            {
                _output.WriteLine($"server fault: {serverTask.Exception}");
            }

            throw;
        }
        finally
        {
            cancellation.Cancel();

            // Windows 上 WaitForConnectionAsync 关闭时可能不会立即响应取消，主动连接一次唤醒服务器。
            try
            {
                using var wakeup = new NamedPipeClientStream(
                    ".",
                    pipeName,
                    PipeDirection.InOut,
                    PipeOptions.Asynchronous);
                wakeup.Connect(250);
            }
            catch (Exception exception) when (
                exception is IOException or TimeoutException or OperationCanceledException)
            {
                // 服务器可能已经退出，或管道已不可用。
            }

            try
            {
                await serverTask.WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (OperationCanceledException)
            {
                // Expected when the test cancels the server.
            }
            catch (IOException)
            {
                // The pipe may be torn down while the server is waiting for a client.
            }
            catch (TimeoutException)
            {
                // 避免在 Windows 上因管道等待不响应取消而挂起。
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
