using System.IO.Pipes;
using System.Text;
using System.Text.Json;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Ipc;

public sealed class NamedPipeHelperClient : IElevationBroker
{
    private static readonly JsonSerializerOptions JsonOptions = new();
    private static readonly Encoding PipeEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public NamedPipeHelperClient(string pipeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        PipeName = pipeName;
    }

    public string PipeName { get; }

    public async ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var client = CreateClient();
            await client.ConnectAsync(250, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or OperationCanceledException)
        {
            return false;
        }
    }

    public async ValueTask<HelperResponse> ExecuteAsync(
        HelperRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await using var client = CreateClient();
        await client.ConnectAsync(1000, cancellationToken).ConfigureAwait(false);

        using var reader = new StreamReader(client, PipeEncoding, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        using var writer = new StreamWriter(client, PipeEncoding, leaveOpen: true)
        {
            AutoFlush = true
        };

        var requestJson = JsonSerializer.Serialize(request, JsonOptions);
        await writer.WriteLineAsync(requestJson).ConfigureAwait(false);
        await writer.FlushAsync().ConfigureAwait(false);

        var responseJson = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new IOException("Helper closed the connection without a response.");
        return JsonSerializer.Deserialize<HelperResponse>(responseJson, JsonOptions)
            ?? throw new InvalidDataException("Helper returned an invalid response.");
    }

    private NamedPipeClientStream CreateClient()
    {
        return new NamedPipeClientStream(
            ".",
            PipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);
    }
}
