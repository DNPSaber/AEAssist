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

    /// <summary>User manual movement input preempts all automation (with 0.4s release hysteresis).</summary>
    UserManualOverride = 4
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
    int PlannedNextCastMs = 0)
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
        int plannedNextCastMs = 0) =>
        new(
            IsActive: isTurretMode ? result.MovePermittedNow : result.NeedsMove,
            HasActiveHazard: hasActiveHazard,
            TargetPoint3D: new Vector3(result.NextWaypoint.X, playerY, result.NextWaypoint.Y),
            FallbackDirection3D: Vector3.Zero,
            LockedFacingRad: lockedFacingRad,
            AllowMoveWhileCasting: !isTurretMode || result.MovePermittedNow,
            IsTurretMode: isTurretMode,
            AllowEmergencyBreak: !isTurretMode || result.Regime == CasterMovementRegime.EmergencyBreak || result.MustInterruptCast,
            NeedStopBeforeNextCast: needStopBeforeNextCast,
            StopFlushMarginMs: stopFlushMarginMs,
            PlannedNextCastMs: plannedNextCastMs);
}

/// <summary>Macro navigation movement request submitted to <see cref="MovementArbiter"/> (zero allocation).</summary>
/// <param name="IsActive">Whether macro movement is wanted this frame.</param>
/// <param name="Destination3D">World-space destination.</param>
/// <param name="StopDistanceYalms">Arrival distance; the arbiter deadband applies when smaller.</param>
/// <param name="ForceReplan">Discard the running plan and plan again.</param>
/// <param name="ShouldJump">Try one jump this frame to get unstuck.</param>
/// <param name="DeflectDirection3D">Sidestep direction applied during macro movement (both Navex waypoint following and degraded straight-line mode).</param>
public readonly record struct MacroMovementRequest(
    bool IsActive,
    Vector3 Destination3D,
    float StopDistanceYalms = 0f,
    bool ForceReplan = false,
    bool ShouldJump = false,
    Vector3 DeflectDirection3D = default)
{
    /// <summary>Empty macro movement request.</summary>
    public static MacroMovementRequest None => default;
}

/// <summary>Single-frame summary produced by <see cref="MovementArbiter"/>.</summary>
public readonly record struct MovementArbiterDecision(
    MovementOwner Owner,
    bool LocalMovementActive,
    bool WithinArrivalDeadband,
    float RemainingHysteresisSec,
    bool FacingApplied = false,
    bool StopFlushActive = false);
