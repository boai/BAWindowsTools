namespace BAWindowsTools.Sdk;

public interface IElevationBroker
{
    ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default);

    ValueTask<HelperResponse> ExecuteAsync(HelperRequest request, CancellationToken cancellationToken = default);
}
