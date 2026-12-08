using BAWindowsTools.Core.Rules;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.Core.Tests;

public sealed class JsonRuleStoreTests
{
    [Fact]
    public async Task Loads_rules_from_json()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "rules.json");
            await File.WriteAllTextAsync(path, """
                {
                  "schemaVersion": 1,
                  "rulesetVersion": "2026.12.1",
                  "rules": [
                    {
                      "id": "system.temp.user",
                      "name": "用户临时文件",
                      "risk": "Safe",
                      "roots": ["%TEMP%"],
                      "includePatterns": ["*"],
                      "excludePatterns": [],
                      "fileAgeDays": 1,
                      "storeSafe": true,
                      "deleteMode": "Quarantine"
                    }
                  ]
                }
                """);

            var store = new JsonRuleStore(path);
            var rules = await store.GetRulesAsync();

            var rule = Assert.Single(rules);
            Assert.Equal("system.temp.user", rule.Id);
            Assert.Equal(CleanupRisk.Safe, rule.Risk);
            Assert.Equal(CleanupDeleteMode.Quarantine, rule.DeleteMode);
            Assert.Equal(["%TEMP%"], rule.Roots);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_file_throws()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new JsonRuleStore(Path.Combine(directory, "missing.json"));

            await Assert.ThrowsAsync<FileNotFoundException>(
                async () => await store.GetRulesAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Rule_without_roots_is_rejected()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "rules.json");
            await File.WriteAllTextAsync(path, """
                {
                  "schemaVersion": 1,
                  "rules": [
                    {
                      "id": "bad.rule",
                      "name": "Bad",
                      "risk": "Safe",
                      "roots": []
                    }
                  ]
                }
                """);

            var store = new JsonRuleStore(path);

            await Assert.ThrowsAsync<InvalidDataException>(
                async () => await store.GetRulesAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Duplicate_ids_are_rejected()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "rules.json");
            await File.WriteAllTextAsync(path, """
                {
                  "schemaVersion": 1,
                  "rules": [
                    {
                      "id": "duplicate.rule",
                      "name": "First",
                      "risk": "Safe",
                      "roots": ["%TEMP%"]
                    },
                    {
                      "id": "duplicate.rule",
                      "name": "Second",
                      "risk": "Safe",
                      "roots": ["%TEMP%"]
                    }
                  ]
                }
                """);

            var store = new JsonRuleStore(path);

            await Assert.ThrowsAsync<InvalidDataException>(
                async () => await store.GetRulesAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-rule-store-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
