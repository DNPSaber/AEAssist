using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.TargetSelector;

// 泰坦歼灭战：优先击破花岗石牢，即使石牢未标为敌对或未进入敌对列表。
[Service(typeof(IDutyTargetRule))]
internal sealed class TitanHardTargetRule : IDutyTargetRule
{
    private const uint TerritoryId = 293;
    private const uint ContentId = 60;
    private const uint GraniteGaolDataId = 1505;

    private static readonly DutyTargetRuleInfo RuleInfo = new(
        "titan_hard",
        "target_selector.duty_rules.titan_hard.name", // 泰坦歼灭战
        "target_selector.duty_category.trial", // 讨伐歼灭战
        "target_selector.duty_rules.titan_hard.scope", // 花岗石牢
        "target_selector.duty_rules.titan_hard.desc", // 花岗石牢进入可选状态后优先击破
        DisplayOrder: 50);

    public IReadOnlyCollection<uint> TerritoryIds { get; } = [TerritoryId];

    public DutyTargetRuleInfo? Info => RuleInfo;

    public bool IsMechanicTarget(in CombatFrame frame, in EntitySnapshot candidate) =>
        frame.Header.TerritoryId == TerritoryId && frame.Encounter.ContentId is null or ContentId
        && candidate.DataId == GraniteGaolDataId;

    public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate) =>
        IsMechanicTarget(frame, candidate) ? 1 : 0;
}
