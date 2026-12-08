using BAWindowsTools.Core.Ipc;
using BAWindowsTools.Platform.Mac;
using BAWindowsTools.Platform.Windows;
using BAWindowsTools.Sdk;

IPlatformInfo platform = OperatingSystem.IsWindows()
    ? new WindowsPlatformInfo()
    : new MacPlatformInfo();

var handler = new HelperProtocolHandler(platform);
var server = new NamedPipeHelperServer(HelperPipeNames.Default, handler);

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

Console.WriteLine($"BAWindowsTools.Helper listening on pipe '{HelperPipeNames.Default}'.");

try
{
    await server.RunAsync(cancellation.Token);
}
catch (OperationCanceledException)
{
    // Normal shutdown.
}
