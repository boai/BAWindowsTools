using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Modules;

public sealed class ModuleRuntime
{
    public required IModule Module { get; init; }

    public ModuleState State { get; set; } = ModuleState.Loading;

    public IReadOnlyList<string> ValidationErrors { get; init; } = [];

    public Exception? Failure { get; set; }
}
