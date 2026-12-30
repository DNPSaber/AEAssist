namespace AEAssist4.Mechanics;

/// <summary>副本专属选敌规则适用区域与内容范围。</summary>
public readonly record struct DutyTargetScope(uint TerritoryId, uint ContentId = 0u);

/// <summary>副本专属选敌规则界面展示元数据（复用既有本地化键）。</summary>
public readonly record struct DutyTargetRuleMetadata(
    string RuleId,
    string NameKey,
    string CategoryKey,
    string ScopeKey,
    string DescKey,
    string? DetailDescKey = null,
    int DisplayOrder = 0);

/// <summary>
/// 通用状态偏移配对选敌规则（如极恩欧「强制死斗」5357..5364 ↔「死斗」5365..5372）。
/// 玩家持源状态时独占锁定配对敌方目标并排除其余，目标死亡或 1 HP 时抑制空独占；未持有时排除全部敌方目标状态怪。
/// </summary>
public sealed class StatusPairTargetRule
{
    /// <summary>玩家源状态起始 ID（为空则按 <see cref="PlayerStatusGroup"/> 解析）。</summary>
    public uint PlayerStatusStart { get; init; }
    /// <summary>敌方配对目标状态起始 ID（为空则按 <see cref="EnemyStatusGroup"/> 解析）。</summary>
    public uint EnemyStatusStart { get; init; }
    /// <summary>连续状态区间长度（默认 1）。</summary>
    public uint RangeLen { get; init; } = 1u;
    /// <summary>玩家源状态语义组 ID（ECS 蓝图模式用）。</summary>
    public ushort PlayerStatusGroup { get; init; }
    /// <summary>敌方配对状态语义组 ID（ECS 蓝图模式用）。</summary>
    public ushort EnemyStatusGroup { get; init; }
    /// <summary>命中配对目标时发出的指令。</summary>
    public TargetDirectiveKind MatchedDirective { get; init; } = TargetDirectiveKind.Exclusive;
    /// <summary>玩家携带源状态期间对未配对敌人的指令。</summary>
    public TargetDirectiveKind UnmatchedWhenActive { get; init; } = TargetDirectiveKind.Forbidden;
    /// <summary>未携带源状态时是否自动排除全部带目标状态的小怪。</summary>
    public bool ExcludeWhenInactive { get; init; } = true;
    /// <summary>是否逐实体放行通用 StatusDamageGate。</summary>
    public bool BypassStatusDamageGate { get; init; }
    /// <summary>是否排除 1 HP 配对目标防止独占锁空（默认 true）。</summary>
    public bool ExcludeAtOneHp { get; init; } = true;
    /// <summary>指令优先级。</summary>
    public short Priority { get; init; } = 100;
    /// <summary>原因语义标签 ID。</summary>
    public ushort ReasonTag { get; init; }
    /// <summary>切换防抖毫秒数。</summary>
    public float SwitchHysteresisMs { get; init; } = 150f;
}

/// <summary>
/// 通用 DataId 选敌规则（覆盖泰坦花岗石牢、温达斯亚历山大绝对防御、朝圣交错路光暗回音）。
/// </summary>
public sealed class DataIdTargetRule
{
    /// <summary>目标实体 DataId。</summary>
    public uint DataId { get; init; }
    /// <summary>命中时返回的优先级（0 无偏好，正数优先，负数降序）。</summary>
    public int Priority { get; init; }
    /// <summary>是否允许脱离敌对标志与敌对列表参与筛选。</summary>
    public bool IsMechanicTarget { get; init; }
    /// <summary>若目标持有该状态 ID 则排除（0 表示不检查）。</summary>
    public uint ExcludeIfTargetHasStatusId { get; init; }
    /// <summary>Mechanic adds allowed to replace this target while its exclusion status is active.</summary>
    public uint[] ReplacementAddDataIds { get; init; } = [];
    /// <summary>玩家必须持有该状态 ID 才能攻击（0 表示不检查）。</summary>
    public uint RequirePlayerStatusId { get; init; }
    /// <summary>若目标锁在 1 HP 则排除。</summary>
    public bool ExcludeAtOneHp { get; init; }
    /// <summary>满足条件时是否逐实体放行通用 StatusDamageGate。</summary>
    public bool BypassStatusDamageGate { get; init; }
}

/// <summary>
/// 连续 BNpcNameId 顺位独占选敌规则（覆盖挖宝副本蔓德拉战队洋葱→茄子→蒜头→番茄→王后）。
/// </summary>
public sealed class BattleNpcNameOrderRule
{
    /// <summary>各副本 TerritoryId 与首名 BNpcNameId 映射表。</summary>
    public (uint TerritoryId, uint FirstNameId)[] TerritoryFirstNameIds { get; init; } = [];
    /// <summary>连续顺位数量（如蔓德拉战队为 5）。</summary>
    public uint CrewSize { get; init; }
    /// <summary>是否标为机制目标（脱离敌对列表限制）。</summary>
    public bool IsMechanicTarget { get; init; } = true;
}

/// <summary>
/// 玩家状态偏移映射目标 DataId 及邻近牢狱刑具优先规则（覆盖永久幽界中央终端老二处刑人/焦热刑具）。
/// </summary>
public sealed class StatusToDataIdCellRule
{
    /// <summary>玩家罪犯状态起始 ID（如 4542..4545）。</summary>
    public uint PlayerStatusStart { get; init; }
    /// <summary>与玩家状态偏移一一配对的敌方 DataId 列表。</summary>
    public uint[] PairedDataIds { get; init; } = [];
    /// <summary>敌方对应捉拿标记状态 ID 列表（开场未分配状态时跳过已带标记目标）。</summary>
    public uint[] EnemyCaptorStatusIds { get; init; } = [];
    /// <summary>破狱/全豁免玩家状态 ID（0 表示无）。</summary>
    public uint BypassAllPlayerStatusId { get; init; }
    /// <summary>关联牢狱旁优先刑具 DataId（0 表示无）。</summary>
    public uint ProximityAddDataId { get; init; }
    /// <summary>刑具与配对处刑人的最大归属距离（yalms）。</summary>
    public float ProximityRangeYalms { get; init; } = 12f;
    /// <summary>归属刑具的优先级加成。</summary>
    public int ProximityAddPriority { get; init; } = 1;
    public bool AllowProximityAddWhileTargetLocked { get; init; }
    /// <summary>是否对配对处刑人/刑具/破狱态逐实体放行通用 StatusDamageGate。</summary>
    public bool BypassStatusDamageGateForMatched { get; init; } = true;
}

/// <summary>
/// 统一副本选敌规则规约（由 ECS 蓝图与宿主 TargetSelector 共同消费，单一真源）。
/// </summary>
public sealed class DutyTargetRuleSpec
{
    /// <summary>适用地图与内容 ID 列表。</summary>
    public DutyTargetScope[] Scopes { get; init; } = [];
    /// <summary>UI 展示元数据（可选）。</summary>
    public DutyTargetRuleMetadata? Metadata { get; init; }
    /// <summary>状态偏移配对规则集合。</summary>
    public List<StatusPairTargetRule> StatusPairs { get; init; } = [];
    /// <summary>DataId 优先级与状态门控规则集合。</summary>
    public List<DataIdTargetRule> DataIdRules { get; init; } = [];
    /// <summary>BNpcName 连续顺位规则集合。</summary>
    public List<BattleNpcNameOrderRule> NameOrderRules { get; init; } = [];
    /// <summary>状态→DataId 牢狱刑具规则集合。</summary>
    public List<StatusToDataIdCellRule> StatusToDataIdCellRules { get; init; } = [];

    /// <summary>判断给定区域与内容 ID 是否命中本规则范围。</summary>
    public bool MatchesScope(uint territoryId, uint? contentId)
    {
        for (var i = 0; i < Scopes.Length; i++)
        {
            var s = Scopes[i];
            if (s.TerritoryId == territoryId && (s.ContentId == 0u || contentId is null || contentId.Value == s.ContentId))
                return true;
        }
        return false;
    }
}
