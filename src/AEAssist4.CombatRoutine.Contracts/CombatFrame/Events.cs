using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;
/// <summary>战斗事件种类（宿主从网络/战斗日志提取）。</summary>
public enum CombatEventKind : byte
{
    /// <summary>动作请求被宿主接受。</summary>
    RequestAccepted,
    /// <summary>动作产生效果（战果）。</summary>
    ActionEffect,
    /// <summary>开始咏唱。</summary>
    CastStarted,
    /// <summary>咏唱取消。</summary>
    CastCancelled,
    /// <summary>动作请求被拒绝。</summary>
    ActionRejected,
    /// <summary>状态被施加。</summary>
    StatusApplied,
    /// <summary>状态被移除。</summary>
    StatusRemoved,
    /// <summary>咏唱完成。</summary>
    CastFinished,
    /// <summary>头顶标点（Headmarker / TargetIcon）。</summary>
    Headmarker,
    /// <summary>连线建立（Tether）。</summary>
    Tether,
    /// <summary>连线断开。</summary>
    TetherBroken,
    /// <summary>场地机关/地形变化（MapEffect）。</summary>
    MapEffect,
    /// <summary>副本导演状态更新（DirectorUpdate）。</summary>
    DirectorUpdate,
    /// <summary>播放动作时间轴（PlayActionTimeline）。</summary>
    PlayActionTimeline,
    /// <summary>场内事件对象状态变化（EventObjectState）。</summary>
    EventObjectState,
    /// <summary>场内事件对象动画（EventObjectAnimation）。</summary>
    EventObjectAnimation,
    /// <summary>NPC 喊话（NpcYell）。</summary>
    NpcYell,
    /// <summary>点名/锁敌特效事件（EventVfx，对应 BossMod <c>OnEventVFX</c>）。</summary>
    EventVfx,
    /// <summary>旧版多字节地图机关事件（LegacyMapEffect，对应 <c>OnLegacyMapEffect</c>）。</summary>
    LegacyMapEffect,
    /// <summary>系统日志消息事件（SystemLogMessage）。</summary>
    SystemLogMessage,
    /// <summary>目标特效事件（TargetVfx）。</summary>
    TargetVfx,
    /// <summary>动作效果结算事件（EffectResult）。</summary>
    EffectResult,
    /// <summary>FATE 信息更新事件（FateInfo）。</summary>
    FateInfo,
    /// <summary>运行时字符串表数据事件（RsvData）。</summary>
    RsvData
}

/// <summary>单个战斗事件。</summary>
public readonly record struct CombatEvent(
    // 事件种类。
    CombatEventKind Kind,
    // 动作主体（施放者）ObjectId。
    ulong ActorObjectId,
    // 动作 id。
    uint ActionId,
    // 观测时刻毫秒。
    long ObservedAtMs,
    // 来源序号（同帧事件排序用）。
    ushort SourceOrdinal,
    // 来源唯一序号（事件去重用）。
    ulong SourceSequence,
    // 目标 ObjectId。
    ulong? TargetObjectId = null,
    // 拒绝/错误码；无错误为 None。
    ErrorCode ErrorCode = ErrorCode.None,
    // 附加参数值（如状态层数/参数、MapEffect 索引或 DirectorUpdate 参数 1）。
    uint AuxiliaryValue = 0)
{
    /// <summary>附加参数 2（多字段事件负载，如 SystemLogMessage / EffectResult / FateInfo）。</summary>
    public uint Param2 { get; init; }

    /// <summary>附加参数 3（多字段事件负载）。</summary>
    public uint Param3 { get; init; }

    /// <summary>附加参数 4（多字段事件负载）。</summary>
    public uint Param4 { get; init; }

    /// <summary>技能效果施放坐标（yalms，部分多目标/地面 AoE 效果由客户端提供）；不可用时为 null。</summary>
    public Vector3? EffectPositionYalms { get; init; }

    /// <summary>本事件的作用目标列表是否命中本地玩家（多目标 ActionEffect 扫描全部目标位）。</summary>
    public bool TargetsLocalPlayer { get; init; }
}

/// <summary>事件批的完整性。</summary>
public enum EventLossKind : byte
{
    /// <summary>无丢失，批完整。</summary>
    Complete,
    /// <summary>部分丢失（原因见 EventLoss.Reason）。</summary>
    Partial,
    /// <summary>事件来源整体不可用。</summary>
    Unavailable
}

/// <summary>事件批丢失说明。</summary>
public readonly record struct EventLoss(
    // 丢失程度。
    EventLossKind Kind,
    // 丢失原因标识（如 "SequenceGap"）；可为 null。
    string? Reason);

/// <summary>一个时间窗内的战斗事件批。</summary>
public readonly record struct CombatEventBatch(
    // 窗口起点毫秒（与上一批无缝衔接）。
    long WindowStartMs,
    // 窗口终点毫秒。
    long WindowEndMs,
    // 本批完整性。
    EventLoss Loss,
    // 事件内容；仅当前 callback 内有效。
    ReadOnlyMemory<CombatEvent> Events);
