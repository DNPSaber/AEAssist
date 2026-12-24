using System.Numerics;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Movement;

/// <summary>Human-readable reason why <see cref="MovementArbiter"/> currently holds ownership.</summary>
public enum MovementLockReason : byte
{
    /// <summary>No automated movement lock active.</summary>
    Idle = 0,
    /// <summary>User is actively providing manual movement input.</summary>
    ManualOverride = 1,
    /// <summary>Waiting for manual-override release hysteresis.</summary>
    ManualHysteresis = 2,
    /// <summary>Micro avoidance solver is actively driving movement.</summary>
    MicroHazard = 4,
    /// <summary>Micro avoidance solver is holding a facing lock.</summary>
    MicroFacing = 5,
    /// <summary>Brief hold window after hazard clearance.</summary>
    MicroHoldClear = 6,
    /// <summary>Macro navigation (DutyFlow / Navex) holds ownership.</summary>
    MacroNavex = 7,
    /// <summary>Pre-cast stop flush active to zero velocity before next hardcast GCD.</summary>
    MicroStopFlush = 8,
    /// <summary>In-combat positioning driving local direct movement.</summary>
    CombatPositioningDirect = 9,
    /// <summary>In-combat positioning following Navex waypoints.</summary>
    CombatPositioningNavex = 10,
    /// <summary>In-combat positioning paused to protect an active cast.</summary>
    CombatPositioningCastHold = 11,
    /// <summary>Macro navigation paused to protect an active cast.</summary>
    MacroCastHold = 12
}

/// <summary>
/// Unified movement sovereignty arbiter enforcing strict priority:
/// <c>UserManualOverride</c> (0.4s hysteresis) &gt; <c>MicroSolver</c> (0.5s clear hold) &gt; <c>MacroNavex</c>.
/// Wires native <see cref="IMemApiMovement.SetFacing"/> for gaze/forced-march/return facing locks,
/// uses <see cref="IMemApiMovement.IsManualMovementActive"/>, and explicitly notifies
/// <see cref="MacroNavexController"/> on arbitration preemption so canceled plans are never marked failed.
/// </summary>
public sealed class MovementArbiter
{
    /// <summary>Default hysteresis duration after user releases manual input (0.4s).</summary>
    public const float DefaultUserOverrideHysteresisSec = 0.4f;

    /// <summary>Minimum hold duration in micro ownership after clearing hazards (0.5s).</summary>
    public const float DefaultMicroHoldAfterClearSec = 0.5f;

    /// <summary>Shorter clear hold duration for caster turret mode (0.15s).</summary>
    public const float DefaultTurretMicroHoldAfterClearSec = 0.15f;

    /// <summary>Minimum allowed arrival deadband (0.25y).</summary>
    public const float MinArrivalDeadbandYalms = 0.25f;

    /// <summary>Maximum allowed arrival deadband (0.40y).</summary>
    public const float MaxArrivalDeadbandYalms = 0.40f;

    /// <summary>Default arrival deadband (0.30y).</summary>
    public const float DefaultArrivalDeadbandYalms = 0.30f;

    /// <summary>Default stop-flush lead margin before the next hardcast GCD (60ms).</summary>
    public const int DefaultStopFlushMarginMs = 60;

    /// <summary>Minimum allowed stop-flush lead margin (35ms).</summary>
    public const int MinStopFlushMarginMs = 35;

    /// <summary>Maximum allowed stop-flush lead margin (100ms).</summary>
    public const int MaxStopFlushMarginMs = 100;

    /// <summary>Clamps stop-flush margin to [35, 100] milliseconds.</summary>
    public static int ClampStopFlushMarginMs(int marginMs) =>
        Math.Clamp(marginMs, MinStopFlushMarginMs, MaxStopFlushMarginMs);

    private readonly IMemApiMovement _movement;
    private readonly MacroNavexController _macroController;

    private MovementOwner _owner = MovementOwner.None;
    private float _userOverrideUntilSec = float.NegativeInfinity;
    private float _microHoldUntilSec = float.NegativeInfinity;
    private float _arrivalDeadbandYalms = DefaultArrivalDeadbandYalms;
    private float _userOverrideHysteresisSec = DefaultUserOverrideHysteresisSec;
    private float _microHoldAfterClearSec = DefaultMicroHoldAfterClearSec;

    /// <summary>Constructs the movement arbiter.</summary>
    public MovementArbiter(
        IMemApiMovement movement,
        IMemApiNavigation navigation,
        MacroNavexController? macroController = null)
    {
        _movement = movement ?? throw new ArgumentNullException(nameof(movement));
        ArgumentNullException.ThrowIfNull(navigation);
        _macroController = macroController ?? new MacroNavexController(navigation);
    }

    /// <summary>Current movement owner.</summary>
    public MovementOwner Owner => _owner;

    /// <summary>Latest arbitration decision recorded on the most recent frame update.</summary>
    public MovementArbiterDecision LastDecision { get; private set; }

    /// <summary>Reason corresponding to the current <see cref="Owner"/> lock.</summary>
    public MovementLockReason LastLockReason { get; private set; } = MovementLockReason.Idle;

    /// <summary>Whether pre-cast stop flush is actively halting movement this frame.</summary>
    public bool IsStopFlushActive { get; private set; }

    /// <summary>Arrival deadband radius clamped to [0.25, 0.40] yalms.</summary>
    public float ArrivalDeadbandYalms
    {
        get => _arrivalDeadbandYalms;
        set => _arrivalDeadbandYalms = float.IsFinite(value)
            ? Math.Clamp(value, MinArrivalDeadbandYalms, MaxArrivalDeadbandYalms)
            : DefaultArrivalDeadbandYalms;
    }

    /// <summary>Manual override release hysteresis in seconds.</summary>
    public float UserOverrideHysteresisSec
    {
        get => _userOverrideHysteresisSec;
        set => _userOverrideHysteresisSec = float.IsFinite(value) ? Math.Clamp(value, 0f, 3.0f) : DefaultUserOverrideHysteresisSec;
    }

    /// <summary>Micro hold duration after hazard clear in seconds.</summary>
    public float MicroHoldAfterClearSec
    {
        get => _microHoldAfterClearSec;
        set => _microHoldAfterClearSec = float.IsFinite(value) ? Math.Clamp(value, 0f, 3.0f) : DefaultMicroHoldAfterClearSec;
    }

    /// <summary>Resets arbitration state and immediately stops all automated movement.</summary>
    public void Reset()
    {
        _movement.Stop();
        ReleaseMacroTarget();
        _owner = MovementOwner.None;
        _userOverrideUntilSec = float.NegativeInfinity;
        _microHoldUntilSec = float.NegativeInfinity;
        LastDecision = default;
        LastLockReason = MovementLockReason.Idle;
        IsStopFlushActive = false;
    }

    /// <summary>
    /// Immediately releases micro-solver ownership without disturbing manual input or macro navigation.
    /// Safe to call on a mid-fight <c>ControlMovement</c> toggle off edge.
    /// </summary>
    public void ReleaseMicroOwnership()
    {
        if (_owner != MovementOwner.MicroSolver)
            return;

        _movement.Stop();
        _owner = MovementOwner.None;
        _microHoldUntilSec = float.NegativeInfinity;
        LastDecision = default;
        LastLockReason = MovementLockReason.Idle;
        IsStopFlushActive = false;
    }

    /// <summary>Executes single-frame movement and facing arbitration.</summary>
    public MovementArbiterDecision Update(
        Vector3 playerPos3D,
        in MicroMovementRequest micro,
        in MacroMovementRequest macro,
        float nowSec,
        bool isCastingOutsideSlidecast = false,
        float gcdRemainingMs = float.PositiveInfinity) =>
        Update(
            playerPos3D,
            in micro,
            CombatPositioningRequest.None,
            in macro,
            nowSec,
            isCastingOutsideSlidecast,
            gcdRemainingMs);

    /// <summary>
    /// Executes single-frame movement and facing arbitration enforcing strict priority:
    /// <c>UserManualOverride</c> &gt; <c>MicroSolver</c> &gt; <c>CombatPositioning</c> &gt; <c>MacroNavex</c> &gt; <c>Idle</c>.
    /// </summary>
    public MovementArbiterDecision Update(
        Vector3 playerPos3D,
        in MicroMovementRequest micro,
        in CombatPositioningRequest combatPositioning,
        in MacroMovementRequest macro,
        float nowSec,
        bool isCastingOutsideSlidecast = false,
        float gcdRemainingMs = float.PositiveInfinity,
        bool needStopBeforeNextCast = false,
        int stopFlushMarginMs = DefaultStopFlushMarginMs,
        int plannedNextCastMs = 0)
    {
        IsStopFlushActive = false;

        // 1. Highest priority: user manual movement input + hysteresis lock.
        if (_movement.IsManualMovementActive())
        {
            _userOverrideUntilSec = nowSec + _userOverrideHysteresisSec;
            _movement.Stop();
            _macroController.NotifyArbitrationPreempted();
            _owner = MovementOwner.UserManualOverride;
            return Record(new MovementArbiterDecision(
                _owner,
                LocalMovementActive: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: _userOverrideHysteresisSec), MovementLockReason.ManualOverride);
        }

        if (_owner == MovementOwner.UserManualOverride && nowSec < _userOverrideUntilSec)
        {
            _movement.Stop();
            return Record(new MovementArbiterDecision(
                _owner,
                LocalMovementActive: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: MathF.Max(0f, _userOverrideUntilSec - nowSec)), MovementLockReason.ManualHysteresis);
        }

        if (_owner == MovementOwner.UserManualOverride)
            _owner = MovementOwner.None;

        var wantsFacing = micro.LockedFacingRad is { } faceRad && float.IsFinite(faceRad);
        var wantsMicro = micro.IsActive || wantsFacing;
        var holdAfterClearSec = micro.IsTurretMode ? DefaultTurretMicroHoldAfterClearSec : _microHoldAfterClearSec;

        // 2. Micro solver movement or facing lock preempts combat positioning and macro navigation on the same frame
        //    (all movement is executed locally via IMemApiMovement, so no handover wait is needed).
        if (wantsMicro)
        {
            if (!macro.IsActive && !combatPositioning.IsActive)
                ReleaseMacroTarget();
            else if (_owner is MovementOwner.MacroNavex or MovementOwner.CombatPositioning)
                _macroController.NotifyArbitrationPreempted();

            if (_owner != MovementOwner.MicroSolver)
            {
                _owner = MovementOwner.MicroSolver;
                _microHoldUntilSec = nowSec + holdAfterClearSec;
            }

            if (micro.HasActiveHazard)
                _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + holdAfterClearSec);

            return DriveMicroMovement(playerPos3D, in micro, nowSec, holdAfterClearSec, isCastingOutsideSlidecast, gcdRemainingMs);
        }

        // 3. Active hazard while stationary keeps ownership briefly without issuing fake movement.
        if (_owner == MovementOwner.MicroSolver)
        {
            if (micro.HasActiveHazard)
                _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + holdAfterClearSec);

            var remainingHold = _microHoldUntilSec - nowSec;
            if (remainingHold > 1e-4f)
            {
                _movement.Stop();
                return Record(new MovementArbiterDecision(
                    MovementOwner.MicroSolver,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: remainingHold), MovementLockReason.MicroHoldClear);
            }

            _movement.Stop();
            _owner = MovementOwner.None;
        }

        // 4. In-combat positioning / engagement (strictly between MicroSolver and MacroNavex).
        if (combatPositioning.IsActive)
        {
            if (_owner == MovementOwner.MacroNavex)
                _macroController.NotifyArbitrationPreempted();

            _owner = MovementOwner.CombatPositioning;
            return DriveCombatPositioning(
                playerPos3D,
                in combatPositioning,
                nowSec,
                isCastingOutsideSlidecast,
                gcdRemainingMs,
                needStopBeforeNextCast,
                stopFlushMarginMs,
                plannedNextCastMs);
        }

        // 5. Macro navigation (Navex waypoint planning or degraded straight line), executed 100% locally.
        if (macro.IsActive)
        {
            if (_owner == MovementOwner.CombatPositioning)
                _macroController.NotifyArbitrationPreempted();

            _owner = MovementOwner.MacroNavex;

            if (ShouldStopFlushBeforeCast(needStopBeforeNextCast, plannedNextCastMs, gcdRemainingMs, stopFlushMarginMs))
            {
                _movement.Stop();
                IsStopFlushActive = true;
                return Record(new MovementArbiterDecision(
                    MovementOwner.MacroNavex,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f,
                    StopFlushActive: true), MovementLockReason.MicroStopFlush);
            }

            if (isCastingOutsideSlidecast)
            {
                _movement.Stop();
                return Record(new MovementArbiterDecision(
                    MovementOwner.MacroNavex,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f), MovementLockReason.MacroCastHold);
            }

            var stopDistance = MathF.Max(_arrivalDeadbandYalms, macro.StopDistanceYalms);
            var step = _macroController.Follow(playerPos3D, macro.Destination3D, stopDistance, macro.ForceReplan, nowSec);

            if (step.Status == MacroNavigationStatus.Arrived)
            {
                _movement.Stop();
                return Record(new MovementArbiterDecision(
                    MovementOwner.MacroNavex,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: 0f), MovementLockReason.MacroNavex);
            }

            if (macro.DeflectDirection3D.LengthSquared() > 1e-6f
                && step.Status is MacroNavigationStatus.Moving or MacroNavigationStatus.DegradedStraightLine or MacroNavigationStatus.Failed)
            {
                var deflectDir = ResolveMacroDeflectDirection(playerPos3D, macro.DeflectDirection3D, in step);
                _movement.MoveInDirection(deflectDir);
            }
            else if (step.Status == MacroNavigationStatus.Moving && step.NextWaypoint is { } nextWaypoint)
            {
                if (!step.IsFinalWaypoint)
                {
                    _movement.MoveTowards(nextWaypoint, MacroNavexController.IntermediateWaypointMoveTowardsToleranceYalms);
                }
                else
                {
                    var finalTol = MacroNavexController.HorizontalDistance(nextWaypoint, macro.Destination3D) > 0.1f
                        ? MathF.Min(stopDistance, MacroNavexController.FinalWaypointTightToleranceYalms)
                        : stopDistance;
                    _movement.MoveTowards(nextWaypoint, finalTol);
                }
            }
            else if (step.IsDegraded)
            {
                _movement.MoveTowards(macro.Destination3D, stopDistance);
            }
            else
            {
                _movement.Stop();
            }

            if (macro.ShouldJump)
                _movement.TryJump();

            return Record(new MovementArbiterDecision(
                MovementOwner.MacroNavex,
                LocalMovementActive: _movement.IsOverrideActive,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: 0f), MovementLockReason.MacroNavex);
        }

        // 6. Idle: release all movement overrides and any pending plan started by this arbiter.
        ReleaseMacroTarget();
        _movement.Stop();
        _owner = MovementOwner.None;
        return Record(new MovementArbiterDecision(
            MovementOwner.None,
            LocalMovementActive: false,
            WithinArrivalDeadband: true,
            RemainingHysteresisSec: 0f), MovementLockReason.Idle);
    }

    private static Vector3 ResolveMacroDeflectDirection(Vector3 playerPos3D, Vector3 rawDeflectDir, in MacroNavigationStep step)
    {
        if (step.Status != MacroNavigationStatus.Moving || step.NextWaypoint is not { } nextWaypoint)
            return rawDeflectDir;

        var toWp = new Vector2(nextWaypoint.X - playerPos3D.X, nextWaypoint.Z - playerPos3D.Z);
        var toWpLenSq = toWp.LengthSquared();
        if (!float.IsFinite(toWpLenSq) || toWpLenSq <= 1e-6f)
            return rawDeflectDir;

        var rawXZ = new Vector2(rawDeflectDir.X, rawDeflectDir.Z);
        var rawLenSq = rawXZ.LengthSquared();
        if (!float.IsFinite(rawLenSq) || rawLenSq <= 1e-6f)
            return rawDeflectDir;

        // 原始直线偏转若指向下一路点的反方向（点积 < 0，例如隔墙指向远端终点），改为相对下一路点偏转 ±35°。
        if (Vector2.Dot(rawXZ, toWp) >= 0f)
            return rawDeflectDir;

        const float WaypointDeflectAngleRad = 0.61f;
        var wpUnit = toWp / MathF.Sqrt(toWpLenSq);
        var cross = (wpUnit.X * rawXZ.Y) - (wpUnit.Y * rawXZ.X);
        var sideSign = cross < 0f ? -1f : 1f;
        var angle = sideSign * WaypointDeflectAngleRad;
        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        return new Vector3(
            (wpUnit.X * cos) - (wpUnit.Y * sin),
            0f,
            (wpUnit.X * sin) + (wpUnit.Y * cos));
    }

    private MovementArbiterDecision DriveCombatPositioning(
        Vector3 playerPos3D,
        in CombatPositioningRequest request,
        float nowSec,
        bool isCastingOutsideSlidecast,
        float gcdRemainingMs,
        bool needStopBeforeNextCast,
        int stopFlushMarginMs,
        int plannedNextCastMs)
    {
        if (request.RequireCastProtection)
        {
            if (ShouldStopFlushBeforeCast(needStopBeforeNextCast, plannedNextCastMs, gcdRemainingMs, stopFlushMarginMs))
            {
                _movement.Stop();
                IsStopFlushActive = true;
                return Record(new MovementArbiterDecision(
                    MovementOwner.CombatPositioning,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f,
                    StopFlushActive: true), MovementLockReason.MicroStopFlush);
            }

            if (isCastingOutsideSlidecast)
            {
                _movement.Stop();
                return Record(new MovementArbiterDecision(
                    MovementOwner.CombatPositioning,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f), MovementLockReason.CombatPositioningCastHold);
            }
        }

        var stopDistance = MathF.Max(_arrivalDeadbandYalms, request.ArrivalToleranceYalms);
        if (request.PreferNavex)
        {
            var step = _macroController.Follow(playerPos3D, request.Destination3D, stopDistance, forceReplan: false, nowSec);
            if (step.Status == MacroNavigationStatus.Arrived)
            {
                _movement.Stop();
                return Record(new MovementArbiterDecision(
                    MovementOwner.CombatPositioning,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: 0f), MovementLockReason.CombatPositioningNavex);
            }

            if (step.Status == MacroNavigationStatus.Moving && step.NextWaypoint is { } nextWaypoint)
            {
                if (!step.IsFinalWaypoint)
                {
                    _movement.MoveTowards(nextWaypoint, MacroNavexController.IntermediateWaypointMoveTowardsToleranceYalms);
                }
                else
                {
                    var finalTol = MacroNavexController.HorizontalDistance(nextWaypoint, request.Destination3D) > 0.1f
                        ? MathF.Min(stopDistance, MacroNavexController.FinalWaypointTightToleranceYalms)
                        : stopDistance;
                    _movement.MoveTowards(nextWaypoint, finalTol);
                }
            }
            else if (step.IsDegraded)
            {
                _movement.MoveTowards(request.Destination3D, stopDistance);
            }
            else
            {
                _movement.Stop();
            }

            return Record(new MovementArbiterDecision(
                MovementOwner.CombatPositioning,
                LocalMovementActive: _movement.IsOverrideActive,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: 0f), MovementLockReason.CombatPositioningNavex);
        }

        ReleaseMacroTarget();
        var dist = HorizontalDistance(playerPos3D, request.Destination3D);
        if (dist <= stopDistance)
        {
            _movement.Stop();
            return Record(new MovementArbiterDecision(
                MovementOwner.CombatPositioning,
                LocalMovementActive: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: 0f), MovementLockReason.CombatPositioningDirect);
        }

        _movement.MoveTowards(request.Destination3D, stopDistance);
        return Record(new MovementArbiterDecision(
            MovementOwner.CombatPositioning,
            LocalMovementActive: _movement.IsOverrideActive,
            WithinArrivalDeadband: false,
            RemainingHysteresisSec: 0f), MovementLockReason.CombatPositioningDirect);
    }

    private static bool ShouldStopFlushBeforeCast(
        bool needStopBeforeNextCast,
        int plannedNextCastMs,
        float gcdRemainingMs,
        int stopFlushMarginMs) =>
        needStopBeforeNextCast
        && plannedNextCastMs > 0
        && float.IsFinite(gcdRemainingMs)
        && gcdRemainingMs <= ClampStopFlushMarginMs(stopFlushMarginMs);

    private MovementArbiterDecision Record(MovementArbiterDecision decision, MovementLockReason reason)
    {
        LastDecision = decision;
        LastLockReason = reason;
        return decision;
    }

    private MovementArbiterDecision DriveMicroMovement(
        Vector3 playerPos3D,
        in MicroMovementRequest micro,
        float nowSec,
        float holdAfterClearSec,
        bool isCastingOutsideSlidecast,
        float gcdRemainingMs)
    {
        if (micro.HasActiveHazard)
            _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + holdAfterClearSec);

        var facingApplied = false;
        if (micro.LockedFacingRad is { } lockedFacing && float.IsFinite(lockedFacing))
        {
            _movement.SetFacing(lockedFacing);
            facingApplied = true;
        }

        var remaining = MathF.Max(0f, _microHoldUntilSec - nowSec);
        if (micro.NeedStopBeforeNextCast
            && micro.PlannedNextCastMs > 0
            && !micro.AllowEmergencyBreak
            && float.IsFinite(gcdRemainingMs)
            && gcdRemainingMs <= ClampStopFlushMarginMs(micro.StopFlushMarginMs))
        {
            _movement.Stop();
            IsStopFlushActive = true;
            return Record(new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied,
                StopFlushActive: true), MovementLockReason.MicroStopFlush);
        }

        if (!micro.IsActive
            || !micro.AllowMoveWhileCasting
            || (micro.IsTurretMode && isCastingOutsideSlidecast && !micro.AllowEmergencyBreak))
        {
            _movement.Stop();
            return Record(new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied), facingApplied ? MovementLockReason.MicroFacing : MovementLockReason.MicroHoldClear);
        }

        var dist = HorizontalDistance(playerPos3D, micro.TargetPoint3D);
        if (dist <= _arrivalDeadbandYalms)
        {
            if (micro.FallbackDirection3D.LengthSquared() > 1e-6f)
            {
                _movement.MoveInDirection(micro.FallbackDirection3D);
                return Record(new MovementArbiterDecision(
                    MovementOwner.MicroSolver,
                    LocalMovementActive: _movement.IsOverrideActive,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: remaining,
                    FacingApplied: facingApplied), MovementLockReason.MicroHazard);
            }

            _movement.Stop();
            return Record(new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied), facingApplied ? MovementLockReason.MicroFacing : MovementLockReason.MicroHoldClear);
        }

        _movement.MoveTowards(micro.TargetPoint3D, _arrivalDeadbandYalms);
        return Record(new MovementArbiterDecision(
            MovementOwner.MicroSolver,
            LocalMovementActive: _movement.IsOverrideActive,
            WithinArrivalDeadband: false,
            RemainingHysteresisSec: remaining,
            FacingApplied: facingApplied), MovementLockReason.MicroHazard);
    }

    private void ReleaseMacroTarget()
    {
        if (_macroController.CurrentDestination is not null)
            _macroController.Stop();
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }
}
