using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.Movement;

/// <summary>副本流程向战斗走位提供的当前节点与拴绳上下文（零分配值类型）。</summary>
public readonly record struct CombatPositioningDutyContext(
    bool IsDutyFlowEnabled,
    bool IsActive,
    bool IsNonBossCombatHold,
    bool IsBossArena,
    bool IsInsideBossArena,
    Vector3 AnchorPosition,
    float LeashRadiusYalms)
{
    /// <summary>副本流程本帧是否正主动发布宏观移动/驻点请求（例如 Wait 节点 HoldPositionDuringWait 或走廊拉怪推进中）。</summary>
    public bool IsMacroMovementActive { get; init; }

    /// <summary>空上下文。</summary>
    public static CombatPositioningDutyContext None => default;
}

/// <summary>
/// 机制避险模块当前帧的平面控制上下文（零分配值类型），
/// 供 <see cref="CombatPositioningController"/> 判定礼让平面机制站位还是主导 3D 走廊/LoS 寻路。
/// </summary>
public readonly record struct CombatPositioningMechanicsContext(
    bool IsControlMovementEnabled,
    bool IsMicroActivelyDriving,
    bool IsBossEngaged,
    bool HasActiveBoundedArena,
    bool HasActivePlanarGoal)
{
    /// <summary>机制未接管移动时的空上下文。</summary>
    public static CombatPositioningMechanicsContext None => default;

    /// <summary>脚下地面存疑时，接近目标也要在选点阶段启用寻路并稳定落点。</summary>
    internal bool RequiresVerifiedPath { get; init; }

    /// <summary>机制避险当前是否已进入首领平面控制态（首领已交战或有界首领场地已门控生效）。</summary>
    public bool IsPlanarBossControlActive =>
        IsControlMovementEnabled && (IsBossEngaged || HasActiveBoundedArena);
}

/// <summary>战斗循环上报的超距或视线受阻反馈（零分配值类型）。</summary>
public readonly record struct CombatPositioningRangeFeedback(
    ulong TargetObjectId,
    bool IsOutOfRange,
    bool IsLineOfSightBlocked,
    long AtMs)
{
    /// <summary>空反馈。</summary>
    public static CombatPositioningRangeFeedback None => default;
}

/// <summary>战斗走位专用 Navex 控制器的只读执行回执（零分配值类型）。</summary>
public readonly record struct CombatPositioningNavexFeedback(
    MacroNavigationStatus Status,
    int ConsecutiveFailures,
    Vector3? CurrentDestination)
{
    /// <summary>空回执。</summary>
    public static CombatPositioningNavexFeedback None => default;

    /// <summary>当前是否处于寻路失败、卡死中止或仅到达吸附短停点的不可达态。</summary>
    public bool HasPathFailure => ConsecutiveFailures > 0
        && Status is MacroNavigationStatus.Failed
            or MacroNavigationStatus.PartialArrived
            or MacroNavigationStatus.StuckAborted;
}

/// <summary>战斗内走位与接敌请求（仲裁优先级严格位于微观避险与宏观寻路之间）。</summary>
public readonly record struct CombatPositioningRequest(
    bool IsActive,
    Vector3 Destination3D,
    float ArrivalToleranceYalms,
    bool PreferNavex,
    bool RequireCastProtection,
    string Reason,
    bool SuppressMacroFallback = false)
{
    /// <summary>空请求（允许下层宏观寻路接管）。</summary>
    public static CombatPositioningRequest None => new(false, Vector3.Zero, 0f, false, false, string.Empty, false);

    /// <summary>原地保持战斗站位并抑制仲裁器穿透至下层宏观寻路（用于已到位、停稳锁或接敌环被 AoE 封锁）。</summary>
    public static CombatPositioningRequest HoldPosition(string reason) =>
        new(false, Vector3.Zero, 0f, false, false, reason, SuppressMacroFallback: true);
}

/// <summary>战斗走位控制器最近一次评估的零分配诊断快照（供 Debug RPC 与边缘日志观测）。</summary>
public readonly record struct CombatPositioningDiagnostics(
    bool Enabled,
    bool HasCapturedFrame,
    int CapturedHostileCount,
    bool PartyOrPlayerInCombat,
    JobRole EffectiveRole,
    bool IsActive,
    string SkipReason,
    string Reason,
    ulong SelectedTargetId,
    float TargetDistanceYalms,
    Vector3 Destination3D,
    bool PreferNavex,
    CombatPositioningDutyContext DutyContext)
{
    /// <summary>空诊断快照。</summary>
    public static CombatPositioningDiagnostics None => new(
        Enabled: false,
        HasCapturedFrame: false,
        CapturedHostileCount: 0,
        PartyOrPlayerInCombat: false,
        EffectiveRole: JobRole.None,
        IsActive: false,
        SkipReason: "None",
        Reason: string.Empty,
        SelectedTargetId: 0UL,
        TargetDistanceYalms: float.NaN,
        Destination3D: Vector3.Zero,
        PreferNavex: false,
        DutyContext: CombatPositioningDutyContext.None);
}

/// <summary>向战斗走位提供副本流程当前战斗锚点上下文的可选数据源。</summary>
public interface ICombatPositioningDutyContextSource
{
    /// <summary>当前帧副本流程战斗锚点上下文。</summary>
    CombatPositioningDutyContext CurrentDutyContext { get; }
}

/// <summary>向战斗走位提供技能超距与视线受阻反馈的可选数据源。</summary>
public interface ICombatPositioningRangeFeedbackSource
{
    /// <summary>最近一次技能超距或视线受阻反馈。</summary>
    CombatPositioningRangeFeedback LatestRangeFeedback { get; }
}

/// <summary>战斗走位移动意图来源；只声明意图，由 <see cref="MovementService"/> 交由 <see cref="MovementArbiter"/> 统一仲裁执行。</summary>
public interface ICombatPositioningSource
{
    /// <summary>当帧战斗走位请求。</summary>
    CombatPositioningRequest LatestCombatPositioningRequest { get; }
}

/// <summary>
/// 近距离战斗走位目标规约共享槽：由 <see cref="CombatPositioningController"/> 写入，
/// 供 <see cref="MechanicsCoordinator"/> 在存在走廊 AoE 时将接敌环与避险求解融合（避免循环 DI）。
/// </summary>
public sealed class CombatPositioningGoalChannel
{
    private const long StaleTimeoutMs = 500L;

    private bool _hasGoal;
    private long _publishedAtMs;
    private GoalSpec _goal = GoalSpec.None();

    /// <summary>发布当前帧近距离接敌目标规约。</summary>
    public void Publish(in GoalSpec goal, long nowMs)
    {
        _goal = goal;
        _publishedAtMs = nowMs;
        _hasGoal = goal.Kind != GoalKind.None;
    }

    /// <summary>清除当前接敌目标规约。</summary>
    public void Clear()
    {
        _hasGoal = false;
        _publishedAtMs = 0L;
        _goal = GoalSpec.None();
    }

    /// <summary>读取未过期的近距离接敌目标规约。</summary>
    public bool TryGetActive(long nowMs, out GoalSpec goal)
    {
        if (_hasGoal && (nowMs - _publishedAtMs) is >= 0L and <= StaleTimeoutMs)
        {
            goal = _goal;
            return true;
        }

        goal = GoalSpec.None();
        return false;
    }
}
