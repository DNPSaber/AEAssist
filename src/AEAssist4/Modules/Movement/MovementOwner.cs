using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.Movement;

/// <summary>Single movement sovereignty owner in the arbitration pipeline.</summary>
public enum MovementOwner : byte
{
    /// <summary>No automated movement active; input is completely idle.</summary>
    None = 0,

    /// <summary>Macro navigation (Navex waypoint planning or degraded straight line) holds movement sovereignty.</summary>
    MacroNavex = 1,

    /// <summary>In-combat positioning/engagement holds movement sovereignty (between MicroSolver and MacroNavex).</summary>
    CombatPositioning = 2,

    /// <summary>Micro geometric avoidance solver holds movement sovereignty.</summary>
    MicroSolver = 3,

    /// <summary>空中滞空/跳板飞行/跨区切图安全锁（严格低于用户手动覆写，高于全部自动移动层）。</summary>
    TransitLockout = 4,

    /// <summary>User manual movement input preempts all automation (with 0.4s release hysteresis).</summary>
    UserManualOverride = 5
}

/// <summary>Micro-solver movement and facing request submitted to <see cref="MovementArbiter"/> (zero allocation).</summary>
public readonly record struct MicroMovementRequest(
    bool IsActive,
    bool HasActiveHazard,
    Vector3 TargetPoint3D,
    Vector3 FallbackDirection3D = default,
    float? LockedFacingRad = null,
    bool AllowMoveWhileCasting = true,
    bool IsTurretMode = false,
    bool AllowEmergencyBreak = false,
    bool NeedStopBeforeNextCast = false,
    int StopFlushMarginMs = 60,
    int PlannedNextCastMs = 0,
    bool HoldPosition = false,
    float? ArrivalToleranceYalms = null,
    bool PreferFacingOverMove = false)
{
    /// <summary>脱战走廊脚下地面存疑。仅允许跟随已核验的寻路结果，本身不请求避险接管。</summary>
    internal bool RequiresVerifiedPath { get; init; }

    /// <summary>战斗中无危险走廊地面存疑：仅允许 CombatPositioning 沿已核验路径移动，不得放行给脱战宏导航。</summary>
    internal bool CombatOnlyVerifiedPath { get; init; }

    /// <summary>脱战且无任何危险、锁向或移动约束，仅因脚下动态地面探测不通过触发的保守停步（可供显式离网步行转场豁免）。</summary>
    internal bool IsIdleFloorOnlyHold { get; init; }

    /// <summary>Empty micro movement request.</summary>
    public static MicroMovementRequest None => default;

    /// <summary>
    /// Builds a micro movement request from solver output and current player height.
    /// IsActive is true ONLY when the solver actually requires displacement (never solely because a hazard exists).
    /// </summary>
    public static MicroMovementRequest FromSolverResult(
        in SolverResult result,
        float playerY,
        bool hasActiveHazard,
        float? lockedFacingRad = null,
        bool isTurretMode = false,
        bool needStopBeforeNextCast = false,
        int stopFlushMarginMs = 60,
        int plannedNextCastMs = 0,
        bool holdPosition = false,
        float? arrivalToleranceYalms = null,
        bool preferFacingOverMove = false) =>
        new(
            IsActive: isTurretMode ? result.MovePermittedNow : result.NeedsMove,
            HasActiveHazard: hasActiveHazard,
            TargetPoint3D: new Vector3(result.NextWaypoint.X, playerY, result.NextWaypoint.Y),
            FallbackDirection3D: Vector3.Zero,
            LockedFacingRad: lockedFacingRad,
            AllowMoveWhileCasting: result.MovePermittedNow || (!isTurretMode && result.NeedsMove),
            IsTurretMode: isTurretMode,
            AllowEmergencyBreak: result.Regime == CasterMovementRegime.EmergencyBreak
                || result.MustInterruptCast
                || result.Tier == SolveTier.Unavoidable,
            NeedStopBeforeNextCast: needStopBeforeNextCast,
            StopFlushMarginMs: stopFlushMarginMs,
            PlannedNextCastMs: plannedNextCastMs,
            HoldPosition: holdPosition,
            ArrivalToleranceYalms: arrivalToleranceYalms,
            PreferFacingOverMove: preferFacingOverMove);
}

/// <summary>Macro navigation movement request submitted to <see cref="MovementArbiter"/> (zero allocation).</summary>
/// <param name="IsActive">Whether macro movement is wanted this frame.</param>
/// <param name="Destination3D">World-space destination.</param>
/// <param name="StopDistanceYalms">Arrival distance; the arbiter deadband applies when smaller.</param>
/// <param name="ForceReplan">Discard the running plan and plan again.</param>
/// <param name="ShouldJump">Try one jump this frame to get unstuck.</param>
/// <param name="DeflectDirection3D">Sidestep direction applied during macro movement (both Navex waypoint following and degraded straight-line mode).</param>
/// <param name="BypassNavmesh">是否跳过 Navex 寻路规划，直接执行本地直行或方向脱离移动。</param>
/// <param name="DirectMoveDirection3D">直行脱离模式下的世界空间移动方向（非零时优先于 Destination3D 直行）。</param>
/// <param name="UseSetPos">是否以直接坐标传送（SetPos）方式驱动副本流程宏观移动（仅在副本内且无显式方向向量时生效）。</param>
/// <param name="SetPosCooldownSec">SetPos 两次传送之间的最小冷却秒数。</param>
/// <param name="HoldPosition">是否为高空悬停/定点持位请求（收紧垂直死区以防重力下坠并允许脱离悬停时立即落地）。</param>
/// <param name="AllowOffMeshTransition">是否为显式离网步行转场节点（脱战无危险时豁免纯脚下地格保守停步约束）。</param>
/// <param name="IsAutoSlopeBypass">是否由 Auto 模式启发式斜坡直走触发（遇到 RequiresVerifiedPath 时立即回退 Navex 核验路点）。</param>
public readonly record struct MacroMovementRequest(
    bool IsActive,
    Vector3 Destination3D,
    float StopDistanceYalms = 0f,
    bool ForceReplan = false,
    bool ShouldJump = false,
    Vector3 DeflectDirection3D = default,
    bool BypassNavmesh = false,
    Vector3 DirectMoveDirection3D = default,
    bool UseSetPos = false,
    float SetPosCooldownSec = 0.25f,
    bool HoldPosition = false,
    bool AllowOffMeshTransition = false,
    bool IsAutoSlopeBypass = false)
{
    /// <summary>Empty macro movement request.</summary>
    public static MacroMovementRequest None => default;
}

/// <summary>外部朝向锁定请求（如时间轴背对租约），仲裁优先级严格低于手动输入与微观避险锁向。</summary>
/// <param name="IsActive">当前帧是否要求施加外部朝向锁定。</param>
/// <param name="FacingRadians">目标世界朝向弧度。</param>
/// <param name="SuppressMovementWhileLocked">锁向期间是否抑制下层战斗走位/宏观寻路位移，防止 <c>RMIWalk</c> 覆盖朝向。</param>
public readonly record struct ExternalFacingRequest(
    bool IsActive,
    float FacingRadians,
    bool SuppressMovementWhileLocked = true)
{
    /// <summary>空外部朝向请求。</summary>
    public static ExternalFacingRequest None => default;
}

/// <summary>外部朝向意图来源（可选 DI 注入，供时间轴背对控制器等收口至运动仲裁器）。</summary>
public interface IExternalFacingSource
{
    /// <summary>当帧外部朝向锁定请求。</summary>
    ExternalFacingRequest LatestExternalFacingRequest { get; }
}

/// <summary>宏观寻路阻塞分类（区分外部合法抢占与宏导航自身态，供副本流程看门狗消费）。</summary>
public enum MovementMacroBlockKind : byte
{
    /// <summary>未被阻塞。</summary>
    None = 0,
    /// <summary>被人工输入、滞空转场、微观避险、战斗走位或读条保护等外部原因合法抢占。</summary>
    ExternalPreemption = 1,
    /// <summary>宏观寻路自身正在等待 Navex 异步规划。</summary>
    NavexPlanning = 2,
    /// <summary>宏观寻路自身算路失败或超时。</summary>
    NavexFailed = 3,
    /// <summary>宏观寻路仅抵达吸附/回拉短停点，尚未到达原始目标。</summary>
    NavexPartialArrived = 4
}

/// <summary>运动仲裁器对外暴露的只读宏观导航执行回执（零分配值类型）。</summary>
public readonly record struct MovementMacroFeedback(
    MovementMacroBlockKind BlockKind,
    bool IsMacroArrivedShort,
    int MacroConsecutiveFailures,
    bool WasMacroDrivingMovement,
    bool ShouldHoldCastsForMovement,
    bool WasMacroTeleported = false);

/// <summary>Single-frame summary produced by <see cref="MovementArbiter"/>.</summary>
public readonly record struct MovementArbiterDecision(
    MovementOwner Owner,
    bool LocalMovementActive,
    bool WithinArrivalDeadband,
    float RemainingHysteresisSec,
    bool FacingApplied = false,
    bool StopFlushActive = false,
    bool TeleportApplied = false);
