namespace BAWindowsTools.Sdk;

public interface IRuleStore
{
    ValueTask<IReadOnlyList<CleanupRule>> GetRulesAsync(CancellationToken cancellationToken = default);
}
