using System.Text.Json;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Ipc;

public static class HelperProtocolService
{
    private static readonly JsonSerializerOptions JsonOptions = new();

    public static async Task ProcessAsync(
        TextReader input,
        TextWriter output,
        HelperProtocolHandler handler,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(handler);

        while (true)
        {
            var line = await input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            HelperResponse response;
            try
            {
                var request = JsonSerializer.Deserialize<HelperRequest>(line, JsonOptions);
                response = request is null
                    ? new HelperResponse(Guid.Empty, Success: false, Error: "Invalid request.")
                    : await handler.HandleAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException exception)
            {
                response = new HelperResponse(
                    Guid.Empty,
                    Success: false,
                    Error: $"Invalid JSON: {exception.Message}");
            }

            var json = JsonSerializer.Serialize(response, JsonOptions);
            await output.WriteLineAsync(json).ConfigureAwait(false);
            await output.FlushAsync().ConfigureAwait(false);
        }
    }
}
