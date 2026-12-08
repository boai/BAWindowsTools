using System.Text.Json;
using System.Text.Json.Serialization;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Rules;

public sealed class JsonRuleStore : IRuleStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public JsonRuleStore(string filePath)
    {
        FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
    }

    public string FilePath { get; }

    public async ValueTask<IReadOnlyList<CleanupRule>> GetRulesAsync(
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(FilePath))
        {
            throw new FileNotFoundException("Cleanup rules file was not found.", FilePath);
        }

        var json = await File.ReadAllTextAsync(FilePath, cancellationToken).ConfigureAwait(false);

        RuleFile? ruleFile;
        try
        {
            ruleFile = JsonSerializer.Deserialize<RuleFile>(json, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Cleanup rules file contains invalid JSON.", exception);
        }

        if (ruleFile is null)
        {
            throw new InvalidDataException("Cleanup rules file is empty.");
        }

        if (ruleFile.SchemaVersion != 1)
        {
            throw new InvalidDataException(
                $"Unsupported cleanup rules schema version {ruleFile.SchemaVersion}.");
        }

        var rules = ruleFile.Rules ?? [];
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Id) || rule.Roots.Count == 0)
            {
                throw new InvalidDataException(
                    "Each cleanup rule needs an id and at least one root.");
            }

            if (!ids.Add(rule.Id))
            {
                throw new InvalidDataException($"Duplicate cleanup rule id: {rule.Id}.");
            }
        }

        return rules;
    }

    private sealed record RuleFile
    {
        public int SchemaVersion { get; init; }

        public string? RulesetVersion { get; init; }

        public IReadOnlyList<CleanupRule>? Rules { get; init; }
    }
}
