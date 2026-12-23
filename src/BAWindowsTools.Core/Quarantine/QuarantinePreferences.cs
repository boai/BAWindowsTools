using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Quarantine;

public sealed class QuarantinePreferences
{
    public const string RetentionDaysKey = "retentionDays";
    public const int DefaultRetentionDays = 30;
    public const int MinRetentionDays = 1;
    public const int MaxRetentionDays = 365;

    public static IReadOnlyList<int> RetentionDayOptions { get; } = [7, 14, 30, 60, 90];

    private readonly IModuleSettings _settings;

    public QuarantinePreferences(IModuleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    public async ValueTask<int> GetRetentionDaysAsync(CancellationToken cancellationToken = default)
    {
        var days = await _settings.GetAsync<int?>(RetentionDaysKey, cancellationToken).ConfigureAwait(false);
        return days is >= MinRetentionDays and <= MaxRetentionDays
            ? days.Value
            : DefaultRetentionDays;
    }

    public ValueTask SetRetentionDaysAsync(int days, CancellationToken cancellationToken = default)
    {
        if (days is < MinRetentionDays or > MaxRetentionDays)
        {
            throw new ArgumentOutOfRangeException(nameof(days));
        }

        return _settings.SetAsync(RetentionDaysKey, days, cancellationToken);
    }
}
