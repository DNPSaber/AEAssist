using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Ui;

/// <summary>
/// 验证目标选择器内置副本规则的展示元数据、排序、区域高亮与搜索过滤行为。
/// </summary>
public sealed class TargetSelectorUiTests
{
    [Fact]
    public void BuiltInDutyTargetRulesExposeCompleteUniqueMetadata()
    {
        IDutyTargetRule[] rules = BuiltInDutyTargetRuleCatalog.CreateAll();

        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rule in rules)
        {
            Assert.True(rule.Info.HasValue, $"{rule.GetType().Name} must expose DutyTargetRuleInfo.");
            var info = rule.Info!.Value;

            Assert.False(string.IsNullOrWhiteSpace(info.Id));
            Assert.True(seenIds.Add(info.Id), $"Duplicate DutyTargetRuleInfo.Id: {info.Id}");
            Assert.NotEmpty(rule.TerritoryIds);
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
        var mandragora = BuiltInDutyTargetRuleCatalog.CreateMandragoraCrew();
        Assert.False(TargetSelectorModule.IsRuleActiveForTerritory(mandragora, 0));
        Assert.True(TargetSelectorModule.IsRuleActiveForTerritory(mandragora, 558));
        Assert.False(TargetSelectorModule.IsRuleActiveForTerritory(mandragora, 1292));

        var meso = BuiltInDutyTargetRuleCatalog.CreateMesoTerminal();
        Assert.True(TargetSelectorModule.IsRuleActiveForTerritory(meso, 1292));
        Assert.False(TargetSelectorModule.IsRuleActiveForTerritory(meso, 293));

        var enuo = BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme();
        Assert.True(TargetSelectorModule.IsRuleActiveForTerritory(enuo, 1362));
        Assert.False(TargetSelectorModule.IsRuleActiveForTerritory(enuo, 1361));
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

    private sealed class StubRule(IReadOnlyCollection<uint> territoryIds, DutyTargetRuleInfo? info) : IDutyTargetRule
    {
        public IReadOnlyCollection<uint> TerritoryIds { get; } = territoryIds;
        public DutyTargetRuleInfo? Info { get; } = info;
        public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate) => 0;
    }
}
