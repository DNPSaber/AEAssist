namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 宿主每帧发布的不可变数据面（采样不连贯时整帧跳过）；除 <see cref="EnemyList"/> 外无分区可用性，
/// 集合仅在当次 callback 返回前有效。
/// </summary>
public readonly record struct CombatFrame(
    // 帧头（采样时刻/会话/generation）。
    CombatFrameHeader Header,
    // 本地玩家快照；未登录时整帧不会发布。
    PlayerSnapshot Player,
    // 当前目标快照；ObjectId 为 null 表示当前无目标。
    CurrentTargetSnapshot CurrentTarget,
    // 小队成员表（含单人 fallback 的玩家自身）；仅在当前 callback 内有效。
    ReadOnlyMemory<PartyMemberSnapshot> Party,
    // 实体表；仅在当前 callback 内有效。
    ReadOnlyMemory<EntitySnapshot> Entities,
    // 状态表；仅在当前 callback 内有效。
    ReadOnlyMemory<StatusSnapshot> Statuses,
    // 职业量谱载荷；null 表示当前职业量谱不可读或不受支持。
    JobGaugePayload? JobGauge,
    // 动作状态表（每条目自带 Availability）；仅在当前 callback 内有效。
    ReadOnlyMemory<ActionStateSnapshot> ActionStates,
    // 遭遇状态；逐事实可空。
    EncounterSnapshot Encounter,
    // GCD/插槽执行窗口（宿主在本帧提交判定时计算）。
    ExecutionWindow ExecutionWindow,
    // 事件批（窗口 + Loss + 事件缓冲）。
    CombatEventBatch Events,
    // 执行历史（scheduler 记录的提交/确认状态机）。
    ExecutionHistory ExecutionHistory,
    // 优先级请求历史（scheduler 记录）。
    PriorityRequestHistory PriorityRequestHistory,
    // 目标记忆（敌对/小队/友好三类最近一次用户选中）。
    TargetMemorySnapshot TargetMemory,
    // 动作状态索引（宿主在装载 catalog 时建一次）。默认值表示这一帧没有索引，查询方回退线扫。
    ActionStateIndex ActionIndex = default,
    // 状态索引（宿主每帧重建）。默认值表示这一帧没有索引，查询方回退线扫。
    StatusIndex StatusIndex = default) : ICombatFrame
{
    /// <summary>敌对列表（默认不可用；新增字段须用具名 <c>init</c>，不修改主构造签名）。</summary>
    public EnemyListSnapshot EnemyList { get; init; } = default;

    /// <summary>刚被游戏以视线阻挡（562）拒绝过的目标；过期后自动失效。</summary>
    public ReadOnlyMemory<BlockedTarget> BlockedTargets { get; init; }

    /// <summary>当前 ACR 的 AoE 目标推荐，绑定动作键与主目标。</summary>
    public AoeTargetingDecision AoeTargeting { get; init; }

    /// <summary>宿主发布的全局自动减伤开关。</summary>
    public bool AutoMitigationEnabled { get; init; }
    /// <summary>宿主发布的全局自动爆发药开关（默认 false）。</summary>
    public bool AutoPotionEnabled { get; init; }
    /// <summary>宿主发布的全局自动真北开关。</summary>
    public bool AutoTrueNorthEnabled { get; init; }
    /// <summary>框架当前禁止 ACR 开启爆发或使用爆发药。</summary>
    public bool BurstDisabled { get; init; }
    /// <summary>框架当前禁止有范围伤害的动作和AoE目标推荐。</summary>
    public bool AoeDisabled { get; init; }
    /// <summary>框架当前关闭四人本道中残血留爆发（默认 false 表示开启留爆发）。</summary>
    public bool DungeonSaveBurstDisabled { get; init; }
    /// <summary>宿主发布的自动带伤害目标突进技能最大距离（yalms）；null 或 0 表示不限制。</summary>
    public float? DamageDashMaxRangeYalms { get; init; }

    /// <summary>当前职业开启保留最后一层充能的突进动作，0 表示未开启。仅供宿主规划与提交使用。</summary>
    internal uint ReservedDashActionId { get; init; }

    /// <summary>实体索引（宿主每帧原址重建）。默认值表示这一帧没有索引，查询方回退线扫。</summary>
    public EntityIndex EntityIndex { get; init; }

    /// <summary>外部世界机制提示（来源不可用时为默认值；新增字段须用具名 <c>init</c>，不修改主构造签名）。</summary>
    public WorldHints WorldHints { get; init; }

    /// <summary>宿主每帧一次性计算的停手与终战时序投影（零堆分配）。</summary>
    public EncounterTimingProjection TimingProjection { get; init; }

    /// <summary>当前帧因移动断条防抖或外部机制禁止发起新读条（与物理移动解耦）。</summary>
    public bool HoldCasts { get; init; }

    /// <summary>全场是否存在可驱散状态的预聚合提示；null 表示未预聚合。</summary>
    public bool? HasAnyDispellableStatus { get; init; }

    /// <summary>场地标点快照（A–D、1–4 共 8 槽，零堆分配）。</summary>
    public FieldWaymarkSnapshot FieldWaymarks { get; init; }

    /// <summary>目标头顶标记快照（17 槽，零堆分配）。</summary>
    public TargetSignSnapshot TargetSigns { get; init; }

    /// <summary>小队下一次团辅预计就绪的剩余毫秒；未知或队内无团辅时为 null。</summary>
    public long? NextPartyRaidBuffInMs { get; init; }

    /// <summary>小队内是否存在任意一名打断技能已就绪的存活成员。</summary>
    public bool AnyPartyInterruptReady { get; init; }
}
