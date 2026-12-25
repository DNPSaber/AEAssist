using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>四轴评测输入中的单帧世界采样点。</summary>
public readonly record struct FourAxisFrameSample(
    long AtMs,
    long StepMs,
    float PlayerX,
    float PlayerZ,
    float PlayerFacingRad = 0f,
    bool BossTargetable = true,
    bool GcdActiveThisFrame = false,
    bool IsMeleeRole = false,
    bool OutOfMeleeRange = false,
    bool SprintActive = false,
    bool RequireStayStill = false,
    long StayStillWindowId = 0,
    bool ActedWhileStayStill = false,
    bool RequireLookAway = false,
    float GazeOriginX = 0f,
    float GazeOriginZ = 0f,
    float GazeHalfConeRad = 0f,
    long LookAwayWindowId = 0,
    bool ExplicitLookAwayViolated = false,
    ulong? CurrentTargetObjectId = null);

/// <summary>第一轴机制离散判定事件类别。</summary>
public enum FourAxisMechanicEventKind : byte
{
    /// <summary>可规避非预期受击。</summary>
    UnplannedHit = 0,

    /// <summary>致死级非预期受击（同时计入非预期受击与致死违例）。</summary>
    FatalHit = 1,

    /// <summary>强制目标（踩塔/分摊/必站位）成功。</summary>
    MandatoryGoalSucceeded = 2,

    /// <summary>强制目标（踩塔/分摊/必站位）失败。</summary>
    MandatoryGoalFailed = 3,

    /// <summary>静止/热病机制违规。</summary>
    StayStillViolation = 4,

    /// <summary>背对/凝视机制违规。</summary>
    LookAwayViolation = 5,
}

/// <summary>第一轴机制离散判定事件。</summary>
public readonly record struct FourAxisMechanicEvent(
    long AtMs,
    FourAxisMechanicEventKind Kind,
    long WindowId = 0,
    string? Label = null);

/// <summary>第二轴读条中断离散事件。</summary>
public readonly record struct FourAxisCastInterruptEvent(
    long AtMs,
    bool IsInvoluntary = true,
    bool IsUnforced = true);

/// <summary>第二轴近战身位判定离散事件。</summary>
public readonly record struct FourAxisPositionalEvent(
    long AtMs,
    uint ActionId,
    bool HitNaturally,
    bool CoveredByTrueNorth);

/// <summary>第三轴优先转火目标状态流转事件类别。</summary>
public enum FourAxisPriorityTargetEventKind : byte
{
    /// <summary>优先目标进入可攻击态。</summary>
    BecameAttackable = 0,

    /// <summary>玩家将硬目标切换至该优先目标。</summary>
    SwitchedTo = 1,

    /// <summary>玩家对该优先目标造成首次有效命中。</summary>
    FirstEffectiveHit = 2,

    /// <summary>优先目标死亡、消失或退出可攻击态。</summary>
    Ended = 3,
}

/// <summary>第三轴优先转火离散事件。</summary>
public readonly record struct FourAxisPriorityTargetEvent(
    long AtMs,
    ulong TargetObjectId,
    FourAxisPriorityTargetEventKind Kind,
    uint ActionId = 0,
    string? Label = null);

/// <summary>第四轴冲刺或职业位移技能触发事件。</summary>
public readonly record struct FourAxisMobilityEvent(
    long AtMs,
    uint ActionId,
    bool IsSprint,
    MobilityTier Tier,
    float DistanceYalms,
    bool WasWasted = false,
    float? NewPlayerX = null,
    float? NewPlayerZ = null);

/// <summary>供批量离线计算或单测使用的完整四轴合成回放序列。</summary>
public sealed class FourAxisReplaySequence
{
    /// <summary>战斗唯一标识。</summary>
    public string FightKey { get; init; } = string.Empty;

    /// <summary>副本键名。</summary>
    public string EncounterKey { get; init; } = string.Empty;

    /// <summary>受测职业名（纯 ASCII）。</summary>
    public string PerspectiveJob { get; init; } = string.Empty;

    /// <summary>攻略预设 ID。</summary>
    public string StrategyPresetId { get; init; } = string.Empty;

    /// <summary>用于估算挽回 GCD 数的标准 GCD 时长（秒，默认 2.5s）。</summary>
    public double StandardGcdSec { get; init; } = FourAxisMetricsTracker.DefaultStandardGcdSec;

    /// <summary>完成的 GCD 技能总数。</summary>
    public int CompletedGcdCount { get; init; }

    /// <summary>按时间升序排列的单帧采样序列。</summary>
    public IReadOnlyList<FourAxisFrameSample> Frames { get; init; } = [];

    /// <summary>机制判定离散事件集合。</summary>
    public IReadOnlyList<FourAxisMechanicEvent> MechanicEvents { get; init; } = [];

    /// <summary>读条中断事件集合。</summary>
    public IReadOnlyList<FourAxisCastInterruptEvent> CastInterruptEvents { get; init; } = [];

    /// <summary>近战身位判定事件集合。</summary>
    public IReadOnlyList<FourAxisPositionalEvent> PositionalEvents { get; init; } = [];

    /// <summary>优先转火目标流转事件集合。</summary>
    public IReadOnlyList<FourAxisPriorityTargetEvent> PriorityTargetEvents { get; init; } = [];

    /// <summary>冲刺与职业位移触发事件集合。</summary>
    public IReadOnlyList<FourAxisMobilityEvent> MobilityEvents { get; init; } = [];
}
