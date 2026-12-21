using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.TargetSelector;

// 挖宝副本的蔓德拉战队按洋葱、茄子、蒜头、番茄、王后的顺序处理。
[Service(typeof(IDutyTargetRule))]
internal sealed class MandragoraCrewTargetRule : IDutyTargetRule
{
    private const uint CrewSize = 5;

    // 各副本的五个 BNpcName 行均连续，首行是洋葱。
    private static readonly Dictionary<uint, uint> FirstNameIdByTerritory = new()
    {
        [558] = 5090,   // 水城宝物库
        [712] = 6847,   // 运河宝物库
        [725] = 6847,   // 运河宝物库深层
        [794] = 7604,   // 运河宝物库神殿
        [879] = 8684,   // 梦羽宝境
        [924] = 9801,   // 梦羽宝殿
        [1000] = 10835, // 惊奇百宝城
        [1123] = 12036, // 厄尔庇斯育体宝殿
        [1209] = 13242, // 加加财富天坑
        [1279] = 14016, // 巡梦金库
    };

    private static readonly DutyTargetRuleInfo RuleInfo = new(
        "mandragora_crew",
        "target_selector.duty_rules.mandragora_crew.name", // 挖宝副本 · 蔓德拉战队
        "target_selector.duty_category.treasure_dungeon", // 寻宝迷宫
        "target_selector.duty_rules.mandragora_crew.scope", // 10 个宝物库
        "target_selector.duty_rules.mandragora_crew.desc", // 按洋葱 → 茄子 → 蒜头 → 番茄 → 王后顺序独占锁定
        "target_selector.duty_rules.mandragora_crew.detail_desc", // 覆盖 10 个寻宝迷宫清单
        DisplayOrder: 40);

    public IReadOnlyCollection<uint> TerritoryIds => FirstNameIdByTerritory.Keys;

    public DutyTargetRuleInfo? Info => RuleInfo;

    public bool IsMechanicTarget(in CombatFrame frame, in EntitySnapshot candidate) =>
        FirstNameIdByTerritory.TryGetValue(frame.Header.TerritoryId, out var firstNameId)
        && CrewNameId(candidate, firstNameId).HasValue;

    public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate) => 0;

    public ulong? GetExclusiveTarget(in CombatFrame frame)
    {
        if (!FirstNameIdByTerritory.TryGetValue(frame.Header.TerritoryId, out var firstNameId))
            return null;

        ulong? best = null;
        var bestNameId = firstNameId + CrewSize;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == 0 || entity.IsDead == true || entity.CurrentHp == 0
                || CrewNameId(entity, firstNameId) is not { } nameId)
                continue;
            if (nameId < bestNameId || nameId == bestNameId && entity.ObjectId < best)
                (best, bestNameId) = (entity.ObjectId, nameId);
        }
        return best;
    }

    private static uint? CrewNameId(in EntitySnapshot entity, uint firstNameId) =>
        entity.Category is CombatEntityCategory.Hostile or CombatEntityCategory.Friendly
        && entity.BattleNpcNameId is { } nameId && nameId >= firstNameId && nameId < firstNameId + CrewSize ? nameId : null;
}
