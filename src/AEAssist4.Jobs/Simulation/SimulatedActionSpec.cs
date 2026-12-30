namespace AEAssist4.Jobs;

/// <summary>模拟世界中的动作类别，决定复唱规则走动作冷却还是道具倒计时。</summary>
public enum SimulatedActionKind : byte
{
    /// <summary>战技或魔法（GCD）。</summary>
    Gcd,
    /// <summary>能力技（oGCD）。</summary>
    Ogcd,
    /// <summary>普通道具。</summary>
    Item,
    /// <summary>药水。</summary>
    Potion
}

/// <summary>
/// 动作在模拟世界中的固有属性表行：定义复唱、充能、射程、消耗、前置条件与结算效果。
/// 与 <see cref="CanonicalId"/> 不同时表示存在等级替换关系；未声明的动作一律按不可用处理。
/// </summary>
public readonly record struct SimulatedActionSpec(
    // 动作/物品 id（技能表主键）。
    uint ActionId,
    // catalog 声明的规范 id；0 表示与 ActionId 相同，不同时建立 CanonicalId → ActionId 替换边。
    uint CanonicalId,
    // 类别，决定复唱走哪套规则。
    SimulatedActionKind Kind,
    // 单次复唱时长毫秒（一层）。
    float RecastMs,
    // 满充能层数。无充能动作是 1。
    byte Charges,
    // 射程（yalms），用于目标距离校验。
    float RangeYalms,
    // 魔力消耗。
    uint ResourceCost,
    // 无条件单步替换目标 id（对应真机 GetAdjustedActionId）；0 表示无替换，多步链由世界防环展开。
    uint ReplacementInto,
    // 咏唱时长毫秒；瞬发为 0。
    long CastMs,
    // 动画锁毫秒；0 表示瞬间解锁。
    float AnimationLockMs,
    // 复唱组下标；null 表示独占一组。所有 GCD 共用 SimulatedActionTiming.GcdRecastGroup。
    ushort? RecastGroup,
    // 学会该动作所需等级（对应真机 IMemApiAction.GetActionStatus != 559）；模拟侧最大充能数统一取 Charges 常量而不按等级缩放（区别于 IMemApiAction.GetMaxCharges）。
    byte Level = 1,
    // 替换边生效的最低等级；0 表示无条件生效。
    byte ReplacementMinLevel = 0,
    // 可用性前提；null 表示无前提（避免列表分配）。
    IReadOnlyList<SimulatedActionCondition>? Preconditions = null,
    // 成功提交时施加的状态列表；null 表示不施加状态。
    IReadOnlyList<SimulatedAppliedStatus>? AppliedStatuses = null,
    // 成功提交时施加的量谱效果（施加顺序：状态 → 量谱效果 → 累积规则，仅成功路径生效）；null 表示无效果。
    IReadOnlyList<SimulatedGaugeEffect>? GaugeEffects = null,
    // 成功提交时从自身消耗的状态 id；在伤害结算之后判定并移除，以免影响当次威力/段数取档；null 表示不消耗。
    IReadOnlyList<uint>? ConsumedStatuses = null,
    // 为 true 时按列表顺序仅消耗首个存在的状态，其余保留；默认全部消耗。
    bool ConsumeOnlyFirstAvailableStatus = false)
{
    /// <summary>100 级口径动作威力（0 表示无直伤）；仅用于世界结算与 DoT 快照，不进入 <see cref="ActionStateSnapshot"/>。</summary>
    public float Potency { get; init; }
    /// <summary>此战技耗自己的复唱或充能，同时启动和受公共 GCD 限制。</summary>
    public bool UsesAdditionalGlobalCooldown { get; init; }
    /// <summary>附加公共冷却的固定时长（毫秒）。0 表示沿用受速度影响的常规 GCD，不改变技能独立复唱。</summary>
    public long FixedAdditionalGcdMs { get; init; }
    /// <summary>此魔法的 GCD 复唱按场景的咏唱速度缩放。</summary>
    public bool UsesSpellSpeed { get; init; }
    /// <summary>AoE 半径（yalms，0 为单体）；非零时对主目标以外半径内的可选中敌对实体结算范围伤害。</summary>
    public float AoeRadiusYalms { get; init; }
    /// <summary>范围直伤在次要目标上的威力倍率。</summary>
    public float AoeSecondaryPotencyMultiplier { get; init; } = 1f;
    /// <summary>以自身为圆心，只对命中的敌人结算直伤。</summary>
    public bool AoeFromSelf { get; init; }
    /// <summary>非零时使用以玩家为原点、朝向主目标的扇形；半径沿用 AoeRadiusYalms。</summary>
    public float AoeConeHalfAngleRadians { get; init; }
    /// <summary>非零时使用从玩家朝主目标延伸的矩形；长度沿用 AoeRadiusYalms。</summary>
    public float AoeLineHalfWidthYalms { get; init; }
    /// <summary>把目标侧状态同时施加到范围内的其余敌人；自身状态仍只施加一次。</summary>
    public bool AoeAppliesTargetStatuses { get; init; }
    /// <summary>非零时，此动作出手后用实际动作 id 刷新连击，时长为此值（毫秒）。</summary>
    public long ComboDurationMs { get; init; }
    /// <summary>此动作出手后结束连击。未声明刷新或结束的动作会保留当前连击。</summary>
    public bool BreaksCombo { get; init; }
    /// <summary>指定上一段连击仍生效时改用连击威力。</summary>
    public uint ComboFromActionId { get; init; }
    /// <summary>满足连击条件时的威力。</summary>
    public float ComboPotency { get; init; }
    /// <summary>只能选中倒地的小队成员。</summary>
    public bool RequiresDeadPartyMember { get; init; }
    /// <summary>只能选中倒地的友方玩家。</summary>
    public bool RequiresDeadPlayer { get; init; }
    /// <summary>成功时驱散目标身上一条可驱散状态。</summary>
    public bool DispelsTargetStatus { get; init; }
    /// <summary>成功时恢复自身最大 MP 的百分比。</summary>
    public byte RestoreMpPercent { get; init; }
    /// <summary>自身存在此状态时免除本次咏唱并消耗状态；0 表示无。</summary>
    public uint InstantCastStatus { get; init; }
    /// <summary>自身存在此状态时免除本次 MP 消耗并消耗状态；0 表示无。</summary>
    public uint FreeResourceStatus { get; init; }
    /// <summary>成功时消耗指定自身状态的一层；0 表示无。</summary>
    public uint ConsumedStatusStack { get; init; }
    /// <summary>非零时，本次命中推进指定动作的充能进度。</summary>
    public uint ReducedRecastActionId { get; init; }
    /// <summary>推进的充能毫秒数。</summary>
    public long RecastReductionMs { get; init; }

    /// <summary>命中必定暴击且直击；如指定状态，则仅在该状态存在时生效。</summary>
    public bool GuaranteedCriticalDirectHit { get; init; }
    /// <summary>必定暴击且直击所需的自身状态，0 表示无条件。</summary>
    public uint GuaranteedCriticalDirectHitStatus { get; init; }
    /// <summary>仅保证暴击的自身状态，0 表示无此效果。直击仍按原概率独立判定。</summary>
    public uint GuaranteedCriticalHitStatus { get; init; }
    /// <summary>直伤必定暴击，直击仍按常规规则判定。</summary>
    public bool GuaranteedCriticalHit { get; init; }
    /// <summary>构造 GCD 动作规格：默认 2.5 秒共享复唱组、瞬发、600ms 动画锁。</summary>
    public static SimulatedActionSpec Gcd(
        uint actionId,
        uint canonicalId = 0,
        float recastMs = SimulatedActionTiming.GcdRecastMs,
        float rangeYalms = 25f,
        uint replacementInto = 0,
        ushort? recastGroup = SimulatedActionTiming.GcdRecastGroup,
        long castMs = 0,
        float animationLockMs = SimulatedActionTiming.DefaultAnimationLockMs) =>
        new(actionId, canonicalId, SimulatedActionKind.Gcd, recastMs, 1, rangeYalms, 0, replacementInto, castMs,
            animationLockMs, recastGroup);

    /// <summary>oGCD：自带一个独占复唱组（真机上每个能力技有各自的复唱组）。</summary>
    public static SimulatedActionSpec Ogcd(
        uint actionId,
        uint canonicalId = 0,
        float recastMs = SimulatedActionTiming.OgcdRecastMs,
        float rangeYalms = 25f,
        uint replacementInto = 0,
        long castMs = 0,
        float animationLockMs = SimulatedActionTiming.DefaultAnimationLockMs) =>
        new(actionId, canonicalId, SimulatedActionKind.Ogcd, recastMs, 1, rangeYalms, 0, replacementInto, castMs,
            animationLockMs, null);

    /// <summary>构造道具/药水规格：普通倒计时且无充能层数，默认动画锁 0ms（爆发药由职业定义显式声明）。</summary>
    public static SimulatedActionSpec Item(
        uint itemId,
        SimulatedActionKind kind = SimulatedActionKind.Potion,
        float recastMs = SimulatedActionTiming.ItemRecastMs,
        float animationLockMs = 0f) =>
        new(itemId, 0, kind, recastMs, 1, 0, 0, 0, 0, animationLockMs, null);
}
