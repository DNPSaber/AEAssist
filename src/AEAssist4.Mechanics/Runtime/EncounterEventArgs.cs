using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>实体咏唱或瞬发技能事件载荷。</summary>
public readonly struct ActorCastInfo
{
    /// <summary>技能动作 ID。</summary>
    public uint ActionId { get; init; }
    /// <summary>目标实体 ID。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>地面目标 XZ 坐标。</summary>
    public Vector2 LocationXZ { get; init; }
    /// <summary>是否显式提供了地面目标坐标（允许真实原点 <c>(0, 0)</c>）。</summary>
    public bool HasLocation { get; init; }
    /// <summary>锁定朝向弧度。</summary>
    public float RotationRad { get; init; }
    /// <summary>开始时刻（秒）。</summary>
    public float StartSec { get; init; }
    /// <summary>预计有效判定结束时刻（秒，NPC 含服务端尾延迟）。</summary>
    public float EndSec { get; init; }
    /// <summary>读条本体结束时刻（秒，不含 NPC 判定尾延迟；未显式提供时为 0）。</summary>
    public float RawCastEndSec { get; init; }
    /// <summary>返回读条本体结束时刻；未显式提供时回退至 <see cref="EndSec"/>。</summary>
    public float EffectiveRawCastEndSec => RawCastEndSec > 0f ? RawCastEndSec : EndSec;
    /// <summary>是否可打断。</summary>
    public bool IsInterruptible { get; init; }
    /// <summary>总咏唱时长（秒）。</summary>
    public float DurationSec => MathF.Max(0f, EndSec - StartSec);
}

/// <summary>实体状态获得/移除事件载荷。</summary>
public readonly struct ActorStatusEvent
{
    /// <summary>状态 ID。</summary>
    public uint StatusId { get; init; }
    /// <summary>施加者实体 ID。</summary>
    public ulong SourceEntityId { get; init; }
    /// <summary>剩余秒数。</summary>
    public float RemainingSec { get; init; }
    /// <summary>层数。</summary>
    public byte Stacks { get; init; }
    /// <summary>附加参数。</summary>
    public ushort ExtraParam { get; init; }
    /// <summary>是否可驱散。</summary>
    public bool CanDispel { get; init; }
}

/// <summary>实体连线建立/断开事件载荷。</summary>
public readonly struct ActorTetherEvent
{
    /// <summary>另一端目标实体 ID。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>连线类型 ID。</summary>
    public uint TetherId { get; init; }
}

/// <summary>场地环境机关变化（MapEffect）事件载荷。</summary>
public readonly struct MapEffectEvent
{
    /// <summary>机关槽位索引。</summary>
    public byte Index { get; init; }
    /// <summary>状态字。</summary>
    public uint State { get; init; }
    /// <summary>低 16 位标志。</summary>
    public ushort Flags { get; init; }
    /// <summary>观测时刻（秒）。</summary>
    public float ObservedAtSec { get; init; }
}

/// <summary>副本导演更新（DirectorUpdate）事件载荷。</summary>
public readonly struct DirectorUpdateEvent
{
    /// <summary>导演 ID。</summary>
    public uint DirectorId { get; init; }
    /// <summary>更新命令 ID。</summary>
    public uint UpdateId { get; init; }
    /// <summary>参数 1。</summary>
    public uint Param1 { get; init; }
    /// <summary>参数 2。</summary>
    public uint Param2 { get; init; }
    /// <summary>参数 3。</summary>
    public uint Param3 { get; init; }
    /// <summary>参数 4。</summary>
    public uint Param4 { get; init; }
    /// <summary>观测时刻（秒）。</summary>
    public float ObservedAtSec { get; init; }
}

/// <summary>系统日志消息（SystemLogMessage）事件载荷。</summary>
public readonly struct SystemLogMessageEvent
{
    /// <summary>消息 ID。</summary>
    public uint MessageId { get; init; }
    /// <summary>参数 1。</summary>
    public uint Param1 { get; init; }
    /// <summary>参数 2。</summary>
    public uint Param2 { get; init; }
    /// <summary>参数 3。</summary>
    public uint Param3 { get; init; }
    /// <summary>观测时刻（秒）。</summary>
    public float ObservedAtSec { get; init; }
}
