using System.IO.Pipes;
using System.Text;

namespace BAWindowsTools.Core.Ipc;

public sealed class NamedPipeHelperServer
{
    private static readonly Encoding PipeEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public NamedPipeHelperServer(string pipeName, HelperProtocolHandler handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        PipeName = pipeName;
        Handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    public string PipeName { get; }

    public HelperProtocolHandler Handler { get; }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await using var server = new NamedPipeServerStream(
                PipeName,
                PipeDirection.InOut,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous);

            await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

            using var reader = new StreamReader(server, PipeEncoding, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            using var writer = new StreamWriter(server, PipeEncoding, leaveOpen: true)
            {
                AutoFlush = true
            };

            await HelperProtocolService.ProcessAsync(reader, writer, Handler, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
