namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 回调期只读帧面，避免大结构体按值拷贝；已发布的帧保证采样连贯，集合仅在当次回调内有效。
/// </summary>
public interface ICombatFrame
{
    /// <summary>帧头（采样时刻/会话/generation）。</summary>
    CombatFrameHeader Header { get; }
    /// <summary>本地玩家快照。</summary>
    PlayerSnapshot Player { get; }
    /// <summary>当前目标快照（ObjectId 可空）。</summary>
    CurrentTargetSnapshot CurrentTarget { get; }
    /// <summary>小队成员表；仅在当前 callback 内有效。</summary>
    ReadOnlyMemory<PartyMemberSnapshot> Party { get; }
    /// <summary>实体表；仅在当前 callback 内有效。</summary>
    ReadOnlyMemory<EntitySnapshot> Entities { get; }
    /// <summary>状态表；仅在当前 callback 内有效。</summary>
    ReadOnlyMemory<StatusSnapshot> Statuses { get; }
    /// <summary>职业量谱载荷；null 表示不可读或不受支持。</summary>
    JobGaugePayload? JobGauge { get; }
    /// <summary>动作状态表；仅在当前 callback 内有效。</summary>
    ReadOnlyMemory<ActionStateSnapshot> ActionStates { get; }
    /// <summary>当前回调内查询已声明动作对指定对象的原生射程和视线。无法提供查询时返回 null。</summary>
    bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => null;
    /// <summary>常规 GCD 回调内，该动作对指定目标是否因连续本地拒绝而短暂让位。未提供反馈时返回 false。</summary>
    bool IsGcdRetryDeferred(ActionCatalogKey action, ulong targetObjectId) => false;
    /// <summary>遭遇状态（逐事实可空）。</summary>
    EncounterSnapshot Encounter { get; }
    /// <summary>GCD/插槽执行窗口。</summary>
    ExecutionWindow ExecutionWindow { get; }
    /// <summary>事件批（窗口 + Loss + 事件缓冲）。</summary>
    CombatEventBatch Events { get; }
    /// <summary>执行历史。</summary>
    ExecutionHistory ExecutionHistory { get; }
    /// <summary>优先级请求历史。</summary>
    PriorityRequestHistory PriorityRequestHistory { get; }
    /// <summary>目标记忆。</summary>
    TargetMemorySnapshot TargetMemory { get; }
    /// <summary>动作状态索引。为空表示这一帧没有索引（手工构造的帧），查询方回退线扫。</summary>
    ActionStateIndex ActionIndex { get; }
    /// <summary>状态索引。为空表示这一帧没有索引，查询方回退线扫。</summary>
    StatusIndex StatusIndex { get; }
    /// <summary>实体索引。为空表示这一帧没有索引，查询方回退线扫。</summary>
    EntityIndex EntityIndex => default;
    /// <summary>敌对列表（游戏"敌人列表"）。Unavailable 表示来源不支持报这张表，不是"没有敌人"。</summary>
    EnemyListSnapshot EnemyList { get; }
    /// <summary>刚被游戏以视线阻挡拒绝过的目标；只在当前 callback 内有效。</summary>
    ReadOnlyMemory<BlockedTarget> BlockedTargets { get; }
    /// <summary>宿主批准的AoE建议，当前帧无建议时为默认值。</summary>
    AoeTargetingDecision AoeTargeting => default;
    /// <summary>宿主的全局自动减伤开关，供职业的自动防护规则读取。</summary>
    bool AutoMitigationEnabled => false;
    /// <summary>宿主的全局自动爆发药开关（默认 false）。</summary>
    bool AutoPotionEnabled => false;
    /// <summary>宿主的全局自动真北总开关是否启用。</summary>
    bool AutoTrueNorthEnabled => false;
    /// <summary>框架当前禁止 ACR 开启爆发或使用爆发药。</summary>
    bool BurstDisabled => false;
    /// <summary>框架当前禁止有范围伤害的动作和AoE目标推荐。</summary>
    bool AoeDisabled => false;
    /// <summary>框架当前关闭四人本道中残血留爆发（默认 false 表示开启留爆发）。</summary>
    bool DungeonSaveBurstDisabled => false;
    /// <summary>宿主发布的自动带伤害目标突进技能最大距离（yalms）；null 或 0 表示不限制。</summary>
    float? DamageDashMaxRangeYalms => null;
    /// <summary>双方脱战且宿主授权当前目标的常规决策。仅在常规解析器回调期间为真，不改变战斗事实或计时。</summary>
    bool IsProactiveAttack => false;
    /// <summary>外部世界机制提示；来源不可用时保持默认安全降级。</summary>
    WorldHints WorldHints => default;
    /// <summary>宿主每帧一次性计算的停手与终战时序投影；未由宿主填充时 <see cref="EncounterTimingProjection.IsProjected"/> 为 false。</summary>
    EncounterTimingProjection TimingProjection => default;
    /// <summary>当前帧因移动断条防抖或外部机制禁止发起新读条（与物理移动解耦）。</summary>
    bool HoldCasts => false;
    /// <summary>全场是否存在可驱散状态；null 表示手工构造帧未预聚合（查询方回退线扫），false 表示宿主已确认全场无 CanDispel == true 状态。</summary>
    bool? HasAnyDispellableStatus => null;
    /// <summary>场地标点快照（A–D、1–4 共 8 槽，零堆分配）。</summary>
    FieldWaymarkSnapshot FieldWaymarks => default;
    /// <summary>目标头顶标记快照（17 槽，零堆分配）。</summary>
    TargetSignSnapshot TargetSigns => default;
    /// <summary>小队下一次团辅预计就绪的剩余毫秒；未知或队内无团辅时为 null。</summary>
    long? NextPartyRaidBuffInMs => null;
    /// <summary>小队内是否存在任意一名打断技能已就绪的存活成员。</summary>
    bool AnyPartyInterruptReady => false;
}
