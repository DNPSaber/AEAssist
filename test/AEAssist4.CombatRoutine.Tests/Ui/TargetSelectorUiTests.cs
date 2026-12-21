using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Ui;

/// <summary>
/// 验证目标选择器内置副本规则的展示元数据、本地化词条完整性、排序、区域高亮与搜索过滤行为。
/// </summary>
public sealed class TargetSelectorUiTests
{
    [Fact]
    public void BuiltInDutyTargetRulesExposeCompleteUniqueMetadataAndLocalizedStrings()
    {
        IDutyTargetRule[] rules =
        [
            new WindurstAlexanderTargetRule(),
            new MesoTerminalTargetRule(),
            new PilgrimsTraverseTargetRule(),
            new MandragoraCrewTargetRule(),
            new TitanHardTargetRule(),
        ];

        var zh = LoadEmbeddedLoc("zh-cn.json");
        var en = LoadEmbeddedLoc("en.json");
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rule in rules)
        {
            Assert.True(rule.Info.HasValue, $"{rule.GetType().Name} must expose DutyTargetRuleInfo.");
            var info = rule.Info!.Value;

            Assert.False(string.IsNullOrWhiteSpace(info.Id));
            Assert.True(seenIds.Add(info.Id), $"Duplicate DutyTargetRuleInfo.Id: {info.Id}");
            Assert.NotEmpty(rule.TerritoryIds);

            AssertLocKey(info.NameKey, zh, en);
            AssertLocKey(info.CategoryKey, zh, en);
            AssertLocKey(info.ScopeKey, zh, en);
            AssertLocKey(info.RuleSummaryKey, zh, en);
            if (info.DetailKey is not null)
                AssertLocKey(info.DetailKey, zh, en);
        }
    }

    [Fact]
    public void OrderDutyRulesSkipsRulesWithoutInfoAndSortsByDisplayOrderThenId()
    {
        IDutyTargetRule[] rules =
        [
            new StubRule([1u], null),
            new StubRule([2u], new DutyTargetRuleInfo("b_rule", "n", "c", "s", "r", DisplayOrder: 20)),
            new StubRule([3u], new DutyTargetRuleInfo("a_rule", "n", "c", "s", "r", DisplayOrder: 20)),
            new StubRule([4u], new DutyTargetRuleInfo("first", "n", "c", "s", "r", DisplayOrder: 10)),
        ];

        var ordered = TargetSelectorModule.OrderDutyRules(rules);

        Assert.Equal(["first", "a_rule", "b_rule"], ordered.Select(x => x.Info.Id).ToArray());
    }

    [Fact]
    public void IsRuleActiveForTerritoryRejectsZeroAndMatchesConfiguredTerritories()
    {
        var mandragora = new MandragoraCrewTargetRule();
        Assert.False(TargetSelectorModule.IsRuleActiveForTerritory(mandragora, 0));
        Assert.True(TargetSelectorModule.IsRuleActiveForTerritory(mandragora, 558));
        Assert.False(TargetSelectorModule.IsRuleActiveForTerritory(mandragora, 1292));

        var meso = new MesoTerminalTargetRule();
        Assert.True(TargetSelectorModule.IsRuleActiveForTerritory(meso, 1292));
        Assert.False(TargetSelectorModule.IsRuleActiveForTerritory(meso, 293));
    }

    [Fact]
    public void MatchesDutySearchFiltersAcrossAllFieldsCaseInsensitively()
    {
        const string name = "The Meso Terminal";
        const string category = "Dungeon";
        const string scope = "2nd Boss Headsmen";
        const string summary = "Targets assigned headsman and Hellmaker";
        const string detail = "Skips captors temporarily";

        Assert.True(TargetSelectorModule.MatchesDutySearch(string.Empty, name, category, scope, summary, detail));
        Assert.True(TargetSelectorModule.MatchesDutySearch("   ", name, category, scope, summary, detail));
        Assert.True(TargetSelectorModule.MatchesDutySearch("meso", name, category, scope, summary, detail));
        Assert.True(TargetSelectorModule.MatchesDutySearch("DUNGEON", name, category, scope, summary, detail));
        Assert.True(TargetSelectorModule.MatchesDutySearch("headsmen", name, category, scope, summary, detail));
        Assert.True(TargetSelectorModule.MatchesDutySearch("hellmaker", name, category, scope, summary, detail));
        Assert.True(TargetSelectorModule.MatchesDutySearch("captors", name, category, scope, summary, detail));
        Assert.False(TargetSelectorModule.MatchesDutySearch("alexander", name, category, scope, summary, detail));
        Assert.False(TargetSelectorModule.MatchesDutySearch("captors", name, category, scope, summary, null));
    }

    private static void AssertLocKey(string key, Dictionary<string, string> zh, Dictionary<string, string> en)
    {
        Assert.True(zh.TryGetValue(key, out var zhValue) && !string.IsNullOrWhiteSpace(zhValue), $"Missing/empty zh-cn key: {key}");
        Assert.True(en.TryGetValue(key, out var enValue) && !string.IsNullOrWhiteSpace(enValue), $"Missing/empty en key: {key}");
    }

    private static Dictionary<string, string> LoadEmbeddedLoc(string fileName)
    {
        var assembly = typeof(TargetSelectorModule).Assembly;
        using var stream = assembly.GetManifestResourceStream($"AEAssist4.Config.loc.{fileName}");
        Assert.NotNull(stream);
        using var doc = JsonDocument.Parse(stream!);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var prop in doc.RootElement.EnumerateObject())
            map[prop.Name] = prop.Value.GetString() ?? string.Empty;
        return map;
    }

    private sealed class StubRule(IReadOnlyCollection<uint> territoryIds, DutyTargetRuleInfo? info) : IDutyTargetRule
    {
        public IReadOnlyCollection<uint> TerritoryIds { get; } = territoryIds;
        public DutyTargetRuleInfo? Info { get; } = info;
        public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate) => 0;
    }
}
