using System.IO.Pipes;
using System.Text;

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
        await using var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1);

        var serverTask = Task.Run(() =>
        {
            _output.WriteLine("server: waiting for connection");
            server.WaitForConnection();
            _output.WriteLine("server: connected");
            _output.WriteLine("server: creating reader");

            using var reader = new StreamReader(
                server,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: false,
                leaveOpen: true);
            _output.WriteLine("server: reader created");
            _output.WriteLine("server: creating writer");

            using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true)
            {
                AutoFlush = true
            };
            _output.WriteLine("server: writer created");

            _output.WriteLine("server: processing");
            HelperProtocolService
                .ProcessAsync(reader, writer, handler)
                .GetAwaiter()
                .GetResult();
            _output.WriteLine("server: done");
        });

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
