using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.TargetSelector;

// 第 99 层、歼灭战和深想战的两名首领各自只接受带对应回音的玩家伤害。
[Service(typeof(IDutyTargetRule))]
internal sealed class PilgrimsTraverseTargetRule : IDutyTargetRule
{
    private static readonly Dictionary<uint, uint> ContentIdsByTerritory = new()
    {
        [1290] = 1041, // 朝圣交错路第 91～100 层
        [1333] = 1065, // 卓异的悲寂歼灭战
        [1311] = 1063  // 卓异的悲寂深想战
    };

    private const uint TraverseEminentGriefDataId = 18666;
    private const uint TraverseDevouredEaterDataId = 18667;
    private const uint QuantumEminentGriefDataId = 18670;
    private const uint QuantumDevouredEaterDataId = 18671;
    private const uint LightVengeanceStatusId = 4560;
    private const uint DarkVengeanceStatusId = 4559;

    private static readonly DutyTargetRuleInfo RuleInfo = new(
        "pilgrims_traverse",
        "target_selector.duty_rules.pilgrims_traverse.name", // 朝圣交错路与卓异的悲寂
        "target_selector.duty_category.deep_dungeon_trial", // 深层迷宫 / 讨伐战
        "target_selector.duty_rules.pilgrims_traverse.scope", // 91–100 层 / 歼灭战 / 深想战
        "target_selector.duty_rules.pilgrims_traverse.desc", // 带「光之回音」打卓异的悲寂，带「暗之回音」打被侵蚀的食罪灵
        DisplayOrder: 30);

    public IReadOnlyCollection<uint> TerritoryIds => ContentIdsByTerritory.Keys;

    public DutyTargetRuleInfo? Info => RuleInfo;

    public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate)
    {
        if (!ContentIdsByTerritory.TryGetValue(frame.Header.TerritoryId, out var expectedContent)
            || frame.Encounter.ContentId is { } content && content != expectedContent)
            return 0;

        var requiredStatus = candidate.DataId switch
        {
            TraverseEminentGriefDataId or QuantumEminentGriefDataId => LightVengeanceStatusId,
            TraverseDevouredEaterDataId or QuantumDevouredEaterDataId => DarkVengeanceStatusId,
            _ => 0u
        };
        if (requiredStatus == 0)
            return 0;

        // 首领在另一只也被击败前会停在 1 HP；这时继续攻击没有收益。
        return candidate.CurrentHp == 1 || FrameQuery.Status(frame, frame.Player.ObjectId, requiredStatus) is null ? null : 0;
    }
}
