using System.IO.Pipes;
using System.Text;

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
        await using var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        var serverTask = Task.Run(async () =>
        {
            await server.WaitForConnectionAsync().ConfigureAwait(false);

            using var reader = new StreamReader(
                server,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: false,
                leaveOpen: true);
            using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true)
            {
                AutoFlush = true
            };

            await HelperProtocolService
                .ProcessAsync(reader, writer, handler)
                .ConfigureAwait(false);
        });

        try
        {
            var client = new NamedPipeHelperClient(pipeName);
            var response = await client
                .ExecuteAsync(new HelperRequest(Guid.NewGuid(), "ping"))
                .AsTask()
                .WaitAsync(TimeSpan.FromSeconds(10));

            Assert.NotNull(response);
            Assert.True(response.Success);
            Assert.Equal("pong", response.Payload);
        }
        finally
        {
            try
            {
                server.Disconnect();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                // 服务器可能尚未连接或已经断开。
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
            catch (InvalidOperationException)
            {
                // 服务器可能尚未开始等待连接。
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
