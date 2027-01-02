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

/// <summary>宏观移动的互斥通行模式（替代原多个布尔标志的非法组合空间）。</summary>
public enum MacroTravelMode : byte
{
    /// <summary>常规 Navex 寻路规划。</summary>
    NavexPath = 0,

    /// <summary>Auto 模式启发式斜坡直走（遇到 RequireVerifiedPath 时回退至 Navex 核验路点）。</summary>
    AutoSlopeDirect = 1,

    /// <summary>显式直走/脱离模式（存疑地面禁止直走，等待流程超时退出）。</summary>
    DirectWalkExplicit = 2,

    /// <summary>显式离网步行转场节点，仍优先走 Navex 规划（携带 DirectMoveDirection3D 时脱战无危险可豁免纯地格保守停步）。</summary>
    OffMeshTransitionNavex = 3,

    /// <summary>显式离网步行转场节点，直接执行本地直行或方向脱离。</summary>
    OffMeshTransitionDirect = 4,

    /// <summary>副本内直接坐标传送（SetPos，非高空持位）。</summary>
    SetPosTeleport = 5,

    /// <summary>副本内高空悬停/定点持位（SetPos，收紧垂直死区与抗重力重钉冷却）。</summary>
    SetPosHover = 6,

    /// <summary>非 SetPos 的定点持位请求。</summary>
    DirectHoldPosition = 7
}

/// <summary>微观避险/战斗目标的互斥意图分类（统一供仲裁、执行桥与世界提示消费）。</summary>
public enum MicroIntentKind : byte
{
    /// <summary>无特殊微观意图。</summary>
    None = 0,

    /// <summary>活跃机制危险、不可豁免击退、出界或硬约束避险。</summary>
    HazardAvoidance = 1,

    /// <summary>强制朝向或预锁向（凝视/强制移动/时间回返/薄冰滑行）。</summary>
    ForcedFacingOrLock = 2,

    /// <summary>无危险情况下的战斗超距主动贴近攻击环。</summary>
    CombatRangeApproach = 3,

    /// <summary>无危险情况下的平静帧近战身位微调。</summary>
    CalmPositionalSteer = 4,

    /// <summary>无危险情况下的阶段编排或场中软靠拢漂移。</summary>
    SoftChoreographyDrift = 5,

    /// <summary>无危险情况下仅因近战存在已授权返场位移技能而开启价值场。</summary>
    MobilityReEngageOnly = 6,

    /// <summary>脱战且无危险/锁向/硬约束，仅因脚下动态地格探测不通过触发的保守停步。</summary>
    IdleFloorHold = 7
}

/// <summary>微观地面探测对路径来源的互斥约束等级。</summary>
public enum MicroFloorConstraint : byte
{
    /// <summary>无额外地面路径核验约束。</summary>
    None = 0,

    /// <summary>战斗中无危险走廊地面存疑：仅允许 CombatPositioning 沿已核验 Navex 路径移动，不得放行给脱战宏导航。</summary>
    CombatNavexOnly = 1,

    /// <summary>脱战走廊脚下地面存疑：仅允许跟随已核验的寻路结果，本身不请求避险接管。</summary>
    RequireVerifiedPath = 2,

    /// <summary>脱战且无任何危险、锁向或移动约束，仅因脚下动态地面探测不通过触发的保守停步（可供 SetPos 或显式离网步行转场豁免）。</summary>
    IdleFloorOnlyHold = 3
}

/// <summary>Micro-solver movement and facing request submitted to <see cref="MovementArbiter"/> (zero allocation).</summary>
/// <remarks>
/// <paramref name="HoldPosition"/> 与 <see cref="IntentKind"/> 正交：
/// 当 <paramref name="IsActive"/> 为 false（例如已安全站定、静止约束、读条保护暂缓起步）时，仍可独立表达是否持锁停步以抑制下层宏观/战斗走位。
/// </remarks>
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
    bool PreferFacingOverMove = false,
    MicroFloorConstraint FloorConstraint = MicroFloorConstraint.None,
    MicroIntentKind IntentKind = MicroIntentKind.None)
{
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
        bool preferFacingOverMove = false,
        MicroFloorConstraint floorConstraint = MicroFloorConstraint.None,
        MicroIntentKind intentKind = MicroIntentKind.None) =>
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
            PreferFacingOverMove: preferFacingOverMove,
            FloorConstraint: floorConstraint,
            IntentKind: intentKind);
}

/// <summary>Macro navigation movement request submitted to <see cref="MovementArbiter"/> (zero allocation).</summary>
/// <param name="IsActive">Whether macro movement is wanted this frame.</param>
/// <param name="Destination3D">World-space destination.</param>
/// <param name="StopDistanceYalms">Arrival distance; the arbiter deadband applies when smaller.</param>
/// <param name="ForceReplan">Discard the running plan and plan again.</param>
/// <param name="ShouldJump">Try one jump this frame to get unstuck.</param>
/// <param name="DeflectDirection3D">Sidestep direction applied during macro movement (both Navex waypoint following and degraded straight-line mode).</param>
/// <param name="DirectMoveDirection3D">直行脱离模式下的世界空间移动方向（非零时优先于 Destination3D 直行）。</param>
/// <param name="SetPosCooldownSec">SetPos 两次传送之间的最小冷却秒数。</param>
/// <param name="TravelMode">宏观移动的互斥通行模式。</param>
public readonly record struct MacroMovementRequest(
    bool IsActive,
    Vector3 Destination3D,
    float StopDistanceYalms = 0f,
    bool ForceReplan = false,
    bool ShouldJump = false,
    Vector3 DeflectDirection3D = default,
    Vector3 DirectMoveDirection3D = default,
    float SetPosCooldownSec = 0.25f,
    MacroTravelMode TravelMode = MacroTravelMode.NavexPath)
{
    /// <summary>当前模式是否走副本内 SetPos 坐标传送（含普通传送与高空悬停持位）。</summary>
    public bool UsesSetPos => TravelMode is MacroTravelMode.SetPosTeleport or MacroTravelMode.SetPosHover;

    /// <summary>当前模式是否为悬停/定点持位请求（SetPos 高空持位或非 SetPos 定点持位）。</summary>
    public bool IsHoverHold => TravelMode is MacroTravelMode.SetPosHover or MacroTravelMode.DirectHoldPosition;

    /// <summary>当前模式是否跳过 Navex 寻路规划并走本地直行或定点持位。</summary>
    public bool BypassesNavmesh => TravelMode is MacroTravelMode.AutoSlopeDirect
        or MacroTravelMode.DirectWalkExplicit
        or MacroTravelMode.OffMeshTransitionDirect
        or MacroTravelMode.DirectHoldPosition;

    /// <summary>当前模式是否由 Auto 模式启发式斜坡直走触发（遇 RequireVerifiedPath 时回退 Navex 核验路点）。</summary>
    public bool IsAutoSlopeDirect => TravelMode == MacroTravelMode.AutoSlopeDirect;

    /// <summary>当前模式是否为显式离网步行转场节点。</summary>
    public bool AllowsOffMeshTransition => TravelMode is MacroTravelMode.OffMeshTransitionNavex
        or MacroTravelMode.OffMeshTransitionDirect;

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
