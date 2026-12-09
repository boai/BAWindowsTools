using System.IO.Pipes;

using BAWindowsTools.Core.Ipc;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Tests;

public sealed class NamedPipeHelperTests
{
    [Fact(Timeout = 30_000)]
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

            // Windows 上 WaitForConnectionAsync 对取消的支持不可靠，主动连接一次唤醒服务器。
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
                // 测试进程退出时管道等待会被回收，避免测试挂起。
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
