namespace BAWindowsTools.Sdk;

public sealed record HelperRequest(Guid Id, string Command, string? Payload = null);

public sealed record HelperResponse(Guid Id, bool Success, string? Payload = null, string? Error = null);
