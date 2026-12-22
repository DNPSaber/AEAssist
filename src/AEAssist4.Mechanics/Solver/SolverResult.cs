using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>混合几何求解器最终命中的求解层级。</summary>
public enum SolveTier : byte
{
    /// <summary>未执行或无效求解。</summary>
    None = 0,
    /// <summary>L0 原地安全驻留。</summary>
    L0Stay = 1,
    /// <summary>L0 解析直解。</summary>
    L0Analytic = 2,
    /// <summary>L1 粗栅格 SIPP 时空走廊。</summary>
    L1CoarseSipp = 3,
    /// <summary>L2 局部解析精修与切线拉直。</summary>
    L2AnalyticRefined = 4,
    /// <summary>无可行步行逃生解。</summary>
    Unavoidable = 5
}

/// <summary>混合求解器静态配置参数。</summary>
public readonly struct SolverConfig
{
    /// <summary>默认配置。</summary>
    public static SolverConfig Default => new()
    {
        SafetyMarginYalms = 0.25f,
        SoftMarginYalms = 0.75f,
        DefaultPlayerSpeedYalmsPerSec = 6.0f,
        SprintSpeedYalmsPerSec = 7.8f,
        SnapshotCushionSec = 0.45f,
        L0HorizonSafeSec = 6.0f,
        L0MinDwellSec = 1.5f,
        TerminalDwellSec = 1.5f,
        CoarseResolutionYalms = 1.5f,
        TimeStepSec = 0.25f,
        ArrivalDeadbandYalms = 0.25f,
        MaxNarrowGapRetries = 2,
        MaxSippExpandedNodes = 2048
    };

    /// <summary>硬安全裕度。</summary>
    public float SafetyMarginYalms { get; init; }
    /// <summary>贴边软安全裕度。</summary>
    public float SoftMarginYalms { get; init; }
    /// <summary>常速（yalms/s）。</summary>
    public float DefaultPlayerSpeedYalmsPerSec { get; init; }
    /// <summary>疾跑速度（yalms/s）。</summary>
    public float SprintSpeedYalmsPerSec { get; init; }
    /// <summary>快照缓冲时长（秒）。</summary>
    public float SnapshotCushionSec { get; init; }
    /// <summary>L0 原地驻留安全视野（秒）。</summary>
    public float L0HorizonSafeSec { get; init; }
    /// <summary>L0 直解落点最小驻留（秒）。</summary>
    public float L0MinDwellSec { get; init; }
    /// <summary>L1/L2 终点最小驻留（秒）。</summary>
    public float TerminalDwellSec { get; init; }
    /// <summary>粗栅格基础步长（yalms）。</summary>
    public float CoarseResolutionYalms { get; init; }
    /// <summary>时空位图单 bit 时间步长（秒）。</summary>
    public float TimeStepSec { get; init; }
    /// <summary>到达死区半径（yalms）。</summary>
    public float ArrivalDeadbandYalms { get; init; }
    /// <summary>窄缝验证失败最大重搜次数。</summary>
    public int MaxNarrowGapRetries { get; init; }
    /// <summary>单次 SIPP 最大展开节点上限。</summary>
    public int MaxSippExpandedNodes { get; init; }
}

/// <summary>求解器输入的玩家瞬时状态。</summary>
public readonly struct SolverPlayerState
{
    /// <summary>当前世界坐标（X, Z）。</summary>
    public Vector2 Position { get; init; }
    /// <summary>有效移速。</summary>
    public float MoveSpeedYalmsPerSec { get; init; }
    /// <summary>是否正在读条。</summary>
    public bool IsCasting { get; init; }
    /// <summary>剩余读条秒数。</summary>
    public float RemainingCastSec { get; init; }
    /// <summary>是否处于滑步窗口。</summary>
    public bool SlidecastWindowActive { get; init; }
    /// <summary>是否已真实观测到防击退免疫 Buff。</summary>
    public bool HasObservedAntiKnockbackImmunity { get; init; }
    /// <summary>防击退免疫剩余秒数。</summary>
    public float AntiKnockbackImmunityRemainingSec { get; init; }

    /// <summary>快速构造静止玩家状态。</summary>
    public static SolverPlayerState Standing(Vector2 position, float moveSpeedYalmsPerSec = 6.0f) =>
        new() { Position = position, MoveSpeedYalmsPerSec = moveSpeedYalmsPerSec };
}

/// <summary>混合几何求解器单帧输出。</summary>
public readonly struct SolverResult
{
    /// <summary>是否需要移动。</summary>
    public bool NeedsMove { get; init; }
    /// <summary>最终目标安全点。</summary>
    public Vector2 TargetPoint { get; init; }
    /// <summary>第一步航点。</summary>
    public Vector2 NextWaypoint { get; init; }
    /// <summary>精修航点总数。</summary>
    public int WaypointCount { get; init; }
    /// <summary>是否包含原地等待。</summary>
    public bool HasSippWait { get; init; }
    /// <summary>等待点坐标。</summary>
    public Vector2 WaitPoint { get; init; }
    /// <summary>等待时长（秒）。</summary>
    public float WaitDurationSec { get; init; }
    /// <summary>距必须移动的宽裕秒数。</summary>
    public float TimeUntilMandatoryMoveSec { get; init; }
    /// <summary>推荐滑步方向。</summary>
    public Vector2 PreferredSlidecastDir { get; init; }
    /// <summary>是否必须打断当前读条。</summary>
    public bool MustInterruptCast { get; init; }
    /// <summary>是否建议防击退。</summary>
    public bool WantAntiKnockback { get; init; }
    /// <summary>是否建议疾跑。</summary>
    public bool WantSprint { get; init; }
    /// <summary>命中层级。</summary>
    public SolveTier Tier { get; init; }
    /// <summary>目标点最小危险 SDF。</summary>
    public float TargetMinHazardSdf { get; init; }
    /// <summary>评估候选点数。</summary>
    public int EvaluatedCandidates { get; init; }
    /// <summary>展开 SIPP 节点数。</summary>
    public int ExpandedSippNodes { get; init; }
    /// <summary>窄缝重搜次数。</summary>
    public int NarrowGapRetries { get; init; }
    /// <summary>耗时（微秒）。</summary>
    public long ElapsedMicroseconds { get; init; }
}
