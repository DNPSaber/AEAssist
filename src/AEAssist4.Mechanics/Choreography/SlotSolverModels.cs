using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>8 人组合槽位求解模式。</summary>
public enum SlotSolveMode : byte
{
    /// <summary>独立槽位匈牙利算法全局最优解。</summary>
    HungarianIndependent = 0
}

/// <summary>防双人礼让死锁的三阶段重绑定门控状态。</summary>
public enum RebindGatePhase : byte
{
    /// <summary>启动保护期。</summary>
    StartupProtection = 0,
    /// <summary>被动补位期。</summary>
    PassiveFillWindow = 1,
    /// <summary>承诺锁死期。</summary>
    CommitLocked = 2
}

/// <summary>重绑定决策原因码。</summary>
public enum SlotRebindReason : byte
{
    /// <summary>保持承诺槽位。</summary>
    None = 0,
    /// <summary>首帧初始化标准槽位。</summary>
    InitialAssignment = 1,
    /// <summary>队友阵亡立即补位。</summary>
    AllyDiedImmediateFill = 2,
    /// <summary>队友稳定占用后单向补位。</summary>
    AllyConfirmedOccupancyFill = 3,
    /// <summary>启动保护期屏蔽。</summary>
    BlockedByStartupProtection = 4,
    /// <summary>承诺锁死期屏蔽。</summary>
    BlockedByCommitLock = 5,
    /// <summary>Tabu 禁回退锁期屏蔽。</summary>
    BlockedByTabuLock = 6,
    /// <summary>队友高速路过拒绝误让。</summary>
    RejectedHighSpeedPassThrough = 7,
    /// <summary>队友驻留不足。</summary>
    RejectedInsufficientDwell = 8,
    /// <summary>空槽可达余量不足。</summary>
    RejectedInsufficientReachMargin = 9,
    TowerOccupancyChanged = 10
}

/// <summary>8 人槽位求解器的单名成员实时输入态。</summary>
public readonly struct SlotMemberState
{
    /// <summary>构造默认成员状态（真实小队槽位索引默认为 -1，未显式提供时回退数组下标）。</summary>
    public SlotMemberState() { }

    /// <summary>成员实体 ID。</summary>
    public ulong EntityId { get; init; }
    /// <summary>成员在小队中的真实槽位索引（0..7；小于 0 时回退输入数组下标以兼容旧调用方）。</summary>
    public int PartySlotIndex { get; init; } = -1;
    /// <summary>队内职能站位。</summary>
    public PartyPosition PartyPosition { get; init; }
    /// <summary>职能大类。</summary>
    public JobRole Role { get; init; }
    /// <summary>世界 XZ 坐标。</summary>
    public Vector2 PositionXZ { get; init; }
    /// <summary>平滑速度向量。</summary>
    public Vector2 VelocityXZ { get; init; }
    /// <summary>是否存活。</summary>
    public bool IsAlive { get; init; }
    /// <summary>是否失能。</summary>
    public bool IsIncapacitated { get; init; }
    /// <summary>Distinguish a missing observation from a valid position at the origin.</summary>
    public bool PositionUnavailable { get; init; }
    /// <summary>有效移速。</summary>
    public float MoveSpeedYalmsPerSec { get; init; }
    /// <summary>配对符号。</summary>
    public PairSymbol Symbol { get; init; }
    /// <summary>分组标签。</summary>
    public SlotGroupTag GroupTag { get; init; }
    /// <summary>是否为本机玩家。</summary>
    public bool IsSelf { get; init; }
    /// <summary>是否正在读条。</summary>
    public bool IsCasting { get; init; }
    /// <summary>是否存在活跃己方驻留锚点。</summary>
    public bool HasActiveStationAnchor { get; init; }
    /// <summary>活跃己方驻留锚点圆心坐标（X, Z）。</summary>
    public Vector2 ActiveStationCenterXZ { get; init; }
    /// <summary>活跃己方驻留锚点有效半径（yalms；&lt;= 0 时由调用方或默认值决定）。</summary>
    public float ActiveStationRadiusYalms { get; init; }
    /// <summary>离开活跃驻留锚点的惩罚代价。</summary>
    public float StationLeavePenalty { get; init; }
    /// <summary>有效移速（默认 6.0y/s）。</summary>
    public float EffectiveMoveSpeed => MoveSpeedYalmsPerSec > 0.1f ? MoveSpeedYalmsPerSec : 6.0f;
}

/// <summary>8 人槽位分配结果条目。</summary>
public readonly struct SlotAssignmentEntry
{
    /// <summary>成员实体 ID。</summary>
    public ulong EntityId { get; init; }
    /// <summary>分配到的槽位索引。</summary>
    public int SlotIndex { get; init; }
    /// <summary>槽位世界锚点。</summary>
    public Vector2 AnchorXZ { get; init; }
    /// <summary>所属阶段序号（0..7）。</summary>
    public byte StageIndex { get; init; }
    /// <summary>是否已锁死。</summary>
    public bool IsLocked { get; init; }
}

/// <summary>8 条分配结果定长内联缓冲。</summary>
[InlineArray(8)]
public struct SlotAssignmentEntryBuffer8 { private SlotAssignmentEntry _element0; }

/// <summary>8 人组合槽位与防震荡重绑定求解结果。</summary>
public readonly struct SlotSolveResult
{
    private readonly SlotAssignmentEntryBuffer8 _entries;

    internal SlotSolveResult(SlotAssignmentEntryBuffer8 entries, int count, SlotSolveMode mode,
        RebindGatePhase gatePhase, SlotRebindReason reason, bool didRebindSelf, bool isSelfLocked,
        int selfSlot, int stdSelfSlot, Vector2 selfAnchor, int totalRebinds, float totalCost, byte stageIndex)
    {
        _entries = entries; AssignmentCount = count; Mode = mode; GatePhase = gatePhase;
        RebindReason = reason; DidRebindSelf = didRebindSelf; IsSelfLocked = isSelfLocked;
        SelfSlotIndex = selfSlot; StandardSelfSlotIndex = stdSelfSlot; SelfAnchorXZ = selfAnchor;
        TotalSelfRebinds = totalRebinds; TotalCost = totalCost; StageIndex = stageIndex;
    }

    /// <summary>求解模式。</summary>
    public SlotSolveMode Mode { get; }
    /// <summary>门控状态。</summary>
    public RebindGatePhase GatePhase { get; }
    /// <summary>重绑定原因码。</summary>
    public SlotRebindReason RebindReason { get; }
    /// <summary>是否触发本机重绑定。</summary>
    public bool DidRebindSelf { get; }
    /// <summary>本机是否已承诺锁死。</summary>
    public bool IsSelfLocked { get; }
    /// <summary>本机当前槽位索引。</summary>
    public int SelfSlotIndex { get; }
    /// <summary>本机标准槽位索引。</summary>
    public int StandardSelfSlotIndex { get; }
    /// <summary>本机槽位锚点。</summary>
    public Vector2 SelfAnchorXZ { get; }
    /// <summary>累计本机重绑定次数。</summary>
    public int TotalSelfRebinds { get; }
    /// <summary>全局总代价值。</summary>
    public float TotalCost { get; }
    /// <summary>所属阶段索引。</summary>
    public byte StageIndex { get; }
    /// <summary>有效分配条目数。</summary>
    public int AssignmentCount { get; }

    /// <summary>按索引读取条目。</summary>
    public SlotAssignmentEntry GetAssignment(int index) => (uint)index < (uint)AssignmentCount ? _entries[index] : default;
}
