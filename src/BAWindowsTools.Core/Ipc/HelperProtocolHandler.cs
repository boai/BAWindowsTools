using System.Text.Json;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Ipc;

public sealed class HelperProtocolHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new();

    public HelperProtocolHandler(IPlatformInfo platform)
    {
        Platform = platform ?? throw new ArgumentNullException(nameof(platform));
    }

    public IPlatformInfo Platform { get; }

    public ValueTask<HelperResponse> HandleAsync(
        HelperRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Command))
        {
            return ValueTask.FromResult(
                new HelperResponse(request.Id, Success: false, Error: "Command is required."));
        }

        var response = request.Command switch
        {
            "ping" => new HelperResponse(request.Id, Success: true, Payload: "pong"),
            "platform.info" => new HelperResponse(
                request.Id,
                Success: true,
                Payload: JsonSerializer.Serialize(
                    new PlatformInfoPayload(
                        Platform.OsDescription,
                        Platform.OsVersion.ToString(),
                        Platform.IsWindows),
                    JsonOptions)),
            _ => new HelperResponse(
                request.Id,
                Success: false,
                Error: $"Unknown command: {request.Command}")
        };

        return ValueTask.FromResult(response);
    }

    private sealed record PlatformInfoPayload(string Os, string Version, bool Windows);
}
