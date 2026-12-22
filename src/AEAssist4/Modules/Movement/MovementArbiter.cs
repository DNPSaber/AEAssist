using System.Numerics;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Movement;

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

    /// <summary>Minimum allowed arrival deadband (0.25y).</summary>
    public const float MinArrivalDeadbandYalms = 0.25f;

    /// <summary>Maximum allowed arrival deadband (0.40y).</summary>
    public const float MaxArrivalDeadbandYalms = 0.40f;

    /// <summary>Default arrival deadband (0.30y).</summary>
    public const float DefaultArrivalDeadbandYalms = 0.30f;

    private readonly IMemApiMovement _movement;
    private readonly IMemApiNavigation _navigation;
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
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _macroController = macroController ?? new MacroNavexController(navigation);
    }

    /// <summary>Current movement owner.</summary>
    public MovementOwner Owner => _owner;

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
        if (_navigation.IsAvailable && _navigation.CurrentPlanId != 0)
        {
            _macroController.NotifyArbitrationPreempted();
            _navigation.MoveStop();
        }

        ReleaseMacroTarget();
        _owner = MovementOwner.None;
        _userOverrideUntilSec = float.NegativeInfinity;
        _microHoldUntilSec = float.NegativeInfinity;
    }

    /// <summary>Executes single-frame movement and facing arbitration.</summary>
    public MovementArbiterDecision Update(
        Vector3 playerPos3D,
        in MicroMovementRequest micro,
        in MacroMovementRequest macro,
        float nowSec)
    {
        // 1. Highest priority: user manual movement input + hysteresis lock.
        if (_movement.IsManualMovementActive())
        {
            _userOverrideUntilSec = nowSec + _userOverrideHysteresisSec;
            var navexStopped = ReleaseAllAutomatedMovement();
            _owner = MovementOwner.UserManualOverride;
            return new MovementArbiterDecision(
                _owner,
                LocalMovementActive: false,
                NavexStopRequested: navexStopped,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: _userOverrideHysteresisSec);
        }

        if (_owner == MovementOwner.UserManualOverride && nowSec < _userOverrideUntilSec)
        {
            _movement.Stop();
            return new MovementArbiterDecision(
                _owner,
                LocalMovementActive: false,
                NavexStopRequested: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: MathF.Max(0f, _userOverrideUntilSec - nowSec));
        }

        if (_owner == MovementOwner.UserManualOverride)
            _owner = MovementOwner.None;

        var wantsFacing = micro.LockedFacingRad is { } faceRad && float.IsFinite(faceRad);
        var wantsMicro = micro.IsActive || wantsFacing;

        // 2. HandoverPending: wait until Navex clears CurrentPlanId before touching local movement.
        if (_owner == MovementOwner.HandoverPending)
        {
            if (_navigation.IsAvailable && _navigation.CurrentPlanId != 0)
            {
                _movement.Stop();
                return new MovementArbiterDecision(
                    MovementOwner.HandoverPending,
                    LocalMovementActive: false,
                    NavexStopRequested: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f);
            }

            _owner = MovementOwner.MicroSolver;
            _microHoldUntilSec = nowSec + _microHoldAfterClearSec;
            return DriveMicroMovement(playerPos3D, in micro, nowSec);
        }

        // 3. Micro solver movement or facing lock preempts macro navigation.
        if (wantsMicro)
        {
            if (!macro.IsActive)
                ReleaseMacroTarget();

            var navexHasPlan = _navigation.IsAvailable && _navigation.CurrentPlanId != 0;
            if (_owner == MovementOwner.MacroNavex || navexHasPlan)
            {
                _movement.Stop();
                var navexStopped = false;
                if (navexHasPlan)
                {
                    _macroController.NotifyArbitrationPreempted();
                    _navigation.MoveStop();
                    navexStopped = true;
                }

                _owner = MovementOwner.HandoverPending;
                return new MovementArbiterDecision(
                    MovementOwner.HandoverPending,
                    LocalMovementActive: false,
                    NavexStopRequested: navexStopped,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f);
            }

            if (_owner != MovementOwner.MicroSolver)
            {
                _owner = MovementOwner.MicroSolver;
                _microHoldUntilSec = nowSec + _microHoldAfterClearSec;
            }

            if (micro.HasActiveHazard)
                _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + _microHoldAfterClearSec);

            return DriveMicroMovement(playerPos3D, in micro, nowSec);
        }

        // 4. Active hazard while stationary keeps ownership briefly without issuing fake movement.
        if (_owner == MovementOwner.MicroSolver)
        {
            if (micro.HasActiveHazard)
                _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + _microHoldAfterClearSec);

            var remainingHold = _microHoldUntilSec - nowSec;
            if (remainingHold > 1e-4f)
            {
                _movement.Stop();
                return new MovementArbiterDecision(
                    MovementOwner.MicroSolver,
                    LocalMovementActive: false,
                    NavexStopRequested: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: remainingHold);
            }

            _movement.Stop();
            _owner = MovementOwner.None;
        }

        // 5. Macro navigation (Navex or degraded straight line). The arbiter is the only caller that starts plans.
        if (macro.IsActive)
        {
            var stopDistance = MathF.Max(_arrivalDeadbandYalms, macro.StopDistanceYalms);
            _owner = MovementOwner.MacroNavex;
            var step = _macroController.Follow(playerPos3D, macro.Destination3D, stopDistance, macro.ForceReplan, nowSec);

            if (step.Status == MacroNavigationStatus.Arrived
                && MacroNavexController.IsWithinArrival(playerPos3D, macro.Destination3D, stopDistance))
            {
                _movement.Stop();
                return new MovementArbiterDecision(
                    MovementOwner.MacroNavex,
                    LocalMovementActive: false,
                    NavexStopRequested: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: 0f);
            }

            if (step.IsDegraded)
            {
                if (macro.DeflectDirection3D.LengthSquared() > 1e-6f)
                    _movement.MoveInDirection(macro.DeflectDirection3D);
                else
                    _movement.MoveTowards(macro.Destination3D, stopDistance);
            }
            else
            {
                _movement.Stop();
            }

            if (macro.ShouldJump)
                _movement.TryJump();

            return new MovementArbiterDecision(
                MovementOwner.MacroNavex,
                LocalMovementActive: _movement.IsOverrideActive,
                NavexStopRequested: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: 0f);
        }

        // 6. Idle: release all movement overrides and the plan this arbiter started.
        ReleaseMacroTarget();
        _movement.Stop();
        _owner = MovementOwner.None;
        return new MovementArbiterDecision(
            MovementOwner.None,
            LocalMovementActive: false,
            NavexStopRequested: false,
            WithinArrivalDeadband: true,
            RemainingHysteresisSec: 0f);
    }

    private MovementArbiterDecision DriveMicroMovement(Vector3 playerPos3D, in MicroMovementRequest micro, float nowSec)
    {
        if (micro.HasActiveHazard)
            _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + _microHoldAfterClearSec);

        var facingApplied = false;
        if (micro.LockedFacingRad is { } lockedFacing && float.IsFinite(lockedFacing))
        {
            _movement.SetFacing(lockedFacing);
            facingApplied = true;
        }

        var remaining = MathF.Max(0f, _microHoldUntilSec - nowSec);
        if (!micro.IsActive)
        {
            _movement.Stop();
            return new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                NavexStopRequested: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied);
        }

        var dist = HorizontalDistance(playerPos3D, micro.TargetPoint3D);
        if (dist <= _arrivalDeadbandYalms)
        {
            if (micro.FallbackDirection3D.LengthSquared() > 1e-6f)
            {
                _movement.MoveInDirection(micro.FallbackDirection3D);
                return new MovementArbiterDecision(
                    MovementOwner.MicroSolver,
                    LocalMovementActive: _movement.IsOverrideActive,
                    NavexStopRequested: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: remaining,
                    FacingApplied: facingApplied);
            }

            _movement.Stop();
            return new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                NavexStopRequested: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied);
        }

        _movement.MoveTowards(micro.TargetPoint3D, _arrivalDeadbandYalms);
        return new MovementArbiterDecision(
            MovementOwner.MicroSolver,
            LocalMovementActive: _movement.IsOverrideActive,
            NavexStopRequested: false,
            WithinArrivalDeadband: false,
            RemainingHysteresisSec: remaining,
            FacingApplied: facingApplied);
    }

    private void ReleaseMacroTarget()
    {
        if (_macroController.CurrentDestination is not null)
            _macroController.Stop();
    }

    private bool ReleaseAllAutomatedMovement()
    {
        _movement.Stop();
        var stoppedNavex = false;
        if (_navigation.IsAvailable && _navigation.CurrentPlanId != 0)
        {
            _macroController.NotifyArbitrationPreempted();
            _navigation.MoveStop();
            stoppedNavex = true;
        }

        return stoppedNavex;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }
}
