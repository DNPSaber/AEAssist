using System.Numerics;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Movement;

/// <summary>Macro navigation execution status.</summary>
public enum MacroNavigationStatus : byte
{
    /// <summary>Idle with no active destination.</summary>
    Idle = 0,

    /// <summary>Planning a path.</summary>
    Planning = 1,

    /// <summary>Moving along an active Navex path.</summary>
    Moving = 2,

    /// <summary>Navigation paused.</summary>
    Paused = 3,

    /// <summary>Arrived at destination.</summary>
    Arrived = 4,

    /// <summary>Path planning or execution failed.</summary>
    Failed = 5,

    /// <summary>Degraded straight-line hint when Navex is unavailable or not ready.</summary>
    DegradedStraightLine = 6,

    /// <summary>Canceled by user manual override or movement arbitration preemption.</summary>
    UserCanceled = 7,

    /// <summary>Aborted due to being stuck.</summary>
    StuckAborted = 8
}

/// <summary>Single-frame macro navigation snapshot.</summary>
public readonly record struct MacroNavigationStep(
    MacroNavigationStatus Status,
    bool IsDegraded,
    Vector3? Destination,
    ulong ActivePlanId,
    int WaypointCount,
    Vector3 FallbackDirection,
    bool SessionEpochChanged);

/// <summary>
/// Macro navigation controller wrapping <see cref="IMemApiNavigation"/>.
/// Explicitly tracks arbitration preemptions so proactive MoveStop() calls are never
/// misclassified as <see cref="MacroNavigationStatus.Failed"/>.
/// </summary>
public sealed class MacroNavexController
{
    /// <summary>Destination changes below this distance keep the running plan instead of restarting it.</summary>
    public const float RetargetThresholdYalms = 0.5f;

    /// <summary>Minimum interval between planning attempts after a failed or prematurely finished plan.</summary>
    public const float RetryIntervalSec = 1.0f;

    /// <summary>Height difference beyond which a horizontally close point still belongs to another floor.</summary>
    public const float MaxArrivalHeightDeltaYalms = 5.0f;

    private readonly IMemApiNavigation _navigation;
    private ulong _activePlanId;
    private Vector3? _destination;
    private NavigationMoveMode _moveMode = NavigationMoveMode.Ground;
    private float _arrivalToleranceYalms = 0.35f;
    private long _lastSessionEpoch;
    private bool _hasSessionEpoch;
    private bool _isPaused;
    private bool _preemptedByArbiter;
    private float _nowSec;
    private float _nextRetrySec = float.NegativeInfinity;
    private MacroNavigationStatus _status = MacroNavigationStatus.Idle;

    /// <summary>Constructs the macro navigation controller.</summary>
    public MacroNavexController(IMemApiNavigation navigation)
    {
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _lastSessionEpoch = _navigation.IsAvailable ? _navigation.SessionEpoch : 0L;
        _hasSessionEpoch = _navigation.IsAvailable;
    }

    /// <summary>Active Navex plan ID, or 0 when idle/degraded.</summary>
    public ulong ActivePlanId => _activePlanId;

    /// <summary>Current destination in world space, or null when idle.</summary>
    public Vector3? CurrentDestination => _destination;

    /// <summary>Last observed Navex session epoch.</summary>
    public long LastKnownSessionEpoch => _lastSessionEpoch;

    /// <summary>Current macro navigation status.</summary>
    public MacroNavigationStatus Status => _status;

    /// <summary>Whether currently in degraded straight-line fallback mode.</summary>
    public bool IsDegradedMode => _status == MacroNavigationStatus.DegradedStraightLine;

    /// <summary>Whether navigation is paused.</summary>
    public bool IsPaused => _isPaused;

    /// <summary>Effective arrival tolerance in yalms.</summary>
    public float ArrivalToleranceYalms => _arrivalToleranceYalms;

    /// <summary>Consecutive failed pathfinding attempts for the current destination.</summary>
    public int ConsecutiveFailures { get; private set; }

    /// <summary>Last Navex pathfinding status code reported by <see cref="IMemApiNavigation.PlanGetInfo"/>.</summary>
    public int LastPathStatus { get; private set; }

    /// <summary>Most recent destination whose navigation plan failed.</summary>
    public Vector3? LastFailedDestination { get; private set; }

    /// <summary>Whether there is an active unreached target.</summary>
    public bool HasActiveTarget => _destination.HasValue
        && _status is MacroNavigationStatus.Planning
            or MacroNavigationStatus.Moving
            or MacroNavigationStatus.Paused
            or MacroNavigationStatus.DegradedStraightLine;

    /// <summary>
    /// Notifies this controller that <see cref="MovementArbiter"/> proactively called MoveStop()
    /// due to user manual input or micro-solver preemption. Prevents the resulting Canceled
    /// state from being misreported as <see cref="MacroNavigationStatus.Failed"/>.
    /// </summary>
    public void NotifyArbitrationPreempted()
    {
        _preemptedByArbiter = true;
        if (_status is MacroNavigationStatus.Moving or MacroNavigationStatus.Planning)
            _status = MacroNavigationStatus.UserCanceled;
    }

    /// <summary>
    /// Follows <paramref name="destination"/> for the current frame. Repeating the same destination keeps the running plan,
    /// so callers can submit their target every frame; failed plans are retried at <see cref="RetryIntervalSec"/>.
    /// </summary>
    public MacroNavigationStep Follow(
        Vector3 currentPos,
        Vector3 destination,
        float toleranceYalms,
        bool forceReplan,
        float nowSec)
    {
        _nowSec = nowSec;
        if (!IsFinite(destination))
        {
            Stop();
            return Update(currentPos, nowSec);
        }

        var retargeted = _destination is not { } current
            || Vector3.DistanceSquared(current, destination) > RetargetThresholdYalms * RetargetThresholdYalms;
        var needsRestart = _status switch
        {
            MacroNavigationStatus.Idle or MacroNavigationStatus.UserCanceled => true,
            MacroNavigationStatus.Failed or MacroNavigationStatus.StuckAborted => nowSec >= _nextRetrySec,
            MacroNavigationStatus.Arrived => nowSec >= _nextRetrySec
                && !IsWithinArrival(currentPos, destination, _arrivalToleranceYalms),
            _ => false
        };

        var started = false;
        if (retargeted || forceReplan || needsRestart)
        {
            StartMoveTo(destination, NavigationMoveMode.Ground, toleranceYalms);
            started = true;
        }

        return UpdateCore(currentPos, nowSec, alreadyPolledThisFrame: started);
    }

    /// <summary>Starts or switches macro navigation toward <paramref name="destination"/>.</summary>
    public bool StartMoveTo(
        Vector3 destination,
        NavigationMoveMode mode = NavigationMoveMode.Ground,
        float toleranceYalms = 0.35f)
    {
        if (!IsFinite(destination))
            return false;

        var clampedTolerance = float.IsFinite(toleranceYalms) ? Math.Clamp(toleranceYalms, 0.25f, 4.0f) : 0.35f;
        ReleaseActivePlan(stopNavigation: true);

        _destination = destination;
        _moveMode = mode;
        _arrivalToleranceYalms = clampedTolerance;
        _isPaused = false;
        _preemptedByArbiter = false;
        _nextRetrySec = _nowSec + RetryIntervalSec;

        if (!_navigation.IsAvailable || !_navigation.IsGroundReady)
        {
            _status = MacroNavigationStatus.DegradedStraightLine;
            return true;
        }

        _lastSessionEpoch = _navigation.SessionEpoch;
        _hasSessionEpoch = true;

        var planId = _navigation.MoveTo(destination, mode, clampedTolerance);
        if (planId == 0)
        {
            _status = MacroNavigationStatus.Failed;
            LastPathStatus = -1;
            LastFailedDestination = destination;
            ConsecutiveFailures++;
            return false;
        }

        _activePlanId = planId;
        var info = _navigation.PlanGetInfo(planId);
        if (info is { } snap)
        {
            LastPathStatus = snap.PathStatus;
            _status = MapPlanState(snap.State, preemptedByArbiter: false);
            if (_status is MacroNavigationStatus.Failed or MacroNavigationStatus.StuckAborted)
            {
                _navigation.PlanRelease(planId);
                _activePlanId = 0;
                LastFailedDestination = destination;
                ConsecutiveFailures++;
                return false;
            }

            if (_status == MacroNavigationStatus.Arrived)
            {
                _navigation.PlanRelease(planId);
                _activePlanId = 0;
                ConsecutiveFailures = 0;
                return true;
            }

            if (_status == MacroNavigationStatus.Moving)
                ConsecutiveFailures = 0;
        }
        else
        {
            _status = _navigation.CurrentPlanId == planId
                ? MacroNavigationStatus.Moving
                : MacroNavigationStatus.Planning;
        }

        return true;
    }

    /// <summary>Replans the current destination (used after stuck recovery, epoch changes, or micro handover).</summary>
    public bool Replan(Vector3 currentPos)
    {
        if (_destination is not { } dest)
            return false;

        if (IsWithinArrival(currentPos, dest, _arrivalToleranceYalms))
        {
            ReleaseActivePlan(stopNavigation: true);
            _preemptedByArbiter = false;
            _status = MacroNavigationStatus.Arrived;
            return true;
        }

        return StartMoveTo(dest, _moveMode, _arrivalToleranceYalms);
    }

    /// <summary>Pauses active macro navigation while keeping the destination.</summary>
    public void Pause()
    {
        if (!HasActiveTarget || _isPaused)
            return;

        _isPaused = true;
        if (_activePlanId != 0 && _navigation.IsAvailable)
            _navigation.MoveSetPaused(true);

        if (_status is MacroNavigationStatus.Moving or MacroNavigationStatus.Planning)
            _status = MacroNavigationStatus.Paused;
    }

    /// <summary>Resumes previously paused macro navigation.</summary>
    public void Resume()
    {
        if (!_isPaused)
            return;

        _isPaused = false;
        _preemptedByArbiter = false;
        if (!_destination.HasValue)
        {
            _status = MacroNavigationStatus.Idle;
            return;
        }

        if (_activePlanId != 0 && _navigation.IsAvailable && _navigation.IsGroundReady)
        {
            _navigation.MoveSetPaused(false);
            _status = MacroNavigationStatus.Moving;
            return;
        }

        _status = _navigation.IsAvailable && _navigation.IsGroundReady
            ? MacroNavigationStatus.Moving
            : MacroNavigationStatus.DegradedStraightLine;
    }

    /// <summary>Stops macro navigation and clears all retained target state.</summary>
    public void Stop()
    {
        ReleaseActivePlan(stopNavigation: true);
        _destination = null;
        _isPaused = false;
        _preemptedByArbiter = false;
        _status = MacroNavigationStatus.Idle;
        ConsecutiveFailures = 0;
        LastPathStatus = 0;
        LastFailedDestination = null;
    }

    /// <summary>Advances macro navigation state for the current frame.</summary>
    public MacroNavigationStep Update(Vector3 currentPos, float nowSec) =>
        UpdateCore(currentPos, nowSec, alreadyPolledThisFrame: false);

    private MacroNavigationStep UpdateCore(Vector3 currentPos, float nowSec, bool alreadyPolledThisFrame)
    {
        _nowSec = nowSec;
        var epochChanged = !alreadyPolledThisFrame && CheckSessionEpochChanged();

        if (_destination is not { } dest)
        {
            _status = MacroNavigationStatus.Idle;
            return new MacroNavigationStep(_status, false, null, 0UL, 0, Vector3.Zero, epochChanged);
        }

        if (IsWithinArrival(currentPos, dest, _arrivalToleranceYalms))
        {
            ReleaseActivePlan(stopNavigation: true);
            _isPaused = false;
            _preemptedByArbiter = false;
            _status = MacroNavigationStatus.Arrived;
            ConsecutiveFailures = 0;
            return new MacroNavigationStep(_status, false, dest, 0UL, 0, Vector3.Zero, epochChanged);
        }

        if (!_navigation.IsAvailable || !_navigation.IsGroundReady)
        {
            ReleaseActivePlan(stopNavigation: false);
            _status = MacroNavigationStatus.DegradedStraightLine;
            var fallbackDir = _isPaused ? Vector3.Zero : ComputeHorizontalUnitDirection(currentPos, dest);
            return new MacroNavigationStep(_status, true, dest, 0UL, 0, fallbackDir, epochChanged);
        }

        if (epochChanged)
        {
            ReleaseActivePlan(stopNavigation: true);
            if (!_isPaused)
                StartMoveTo(dest, _moveMode, _arrivalToleranceYalms);
            else
                _status = MacroNavigationStatus.Paused;
        }
        else if (_status == MacroNavigationStatus.DegradedStraightLine && !_isPaused && nowSec >= _nextRetrySec)
        {
            StartMoveTo(dest, _moveMode, _arrivalToleranceYalms);
        }

        if (_activePlanId == 0)
        {
            var degradedDir = _isPaused ? Vector3.Zero : ComputeHorizontalUnitDirection(currentPos, dest);
            return new MacroNavigationStep(
                _status,
                _status == MacroNavigationStatus.DegradedStraightLine,
                dest,
                0UL,
                0,
                degradedDir,
                epochChanged);
        }

        if (alreadyPolledThisFrame)
        {
            return new MacroNavigationStep(
                _status,
                false,
                dest,
                _activePlanId,
                0,
                Vector3.Zero,
                epochChanged);
        }

        var info = _navigation.PlanGetInfo(_activePlanId);
        if (info is null)
        {
            // 若 Navex 仍在执行当前计划（例如 Plan.GetInfo 通道暂时未就绪或签名异常），不要误判失败并中止移动。
            if (_navigation.CurrentPlanId == _activePlanId)
            {
                _status = _isPaused ? MacroNavigationStatus.Paused : MacroNavigationStatus.Moving;
                ConsecutiveFailures = 0;
                return new MacroNavigationStep(_status, false, dest, _activePlanId, 0, Vector3.Zero, epochChanged);
            }

            _activePlanId = 0;
            _status = _preemptedByArbiter ? MacroNavigationStatus.UserCanceled : MacroNavigationStatus.Failed;
            _preemptedByArbiter = false;
            if (_status == MacroNavigationStatus.Failed)
            {
                LastFailedDestination = dest;
                ConsecutiveFailures++;
            }
            return new MacroNavigationStep(_status, false, dest, 0UL, 0, Vector3.Zero, epochChanged);
        }

        LastPathStatus = info.Value.PathStatus;
        _status = MapPlanState(info.Value.State, _preemptedByArbiter);
        if (_status is MacroNavigationStatus.Moving or MacroNavigationStatus.Arrived)
            ConsecutiveFailures = 0;
        else if (_status is MacroNavigationStatus.Failed or MacroNavigationStatus.StuckAborted)
        {
            LastFailedDestination = dest;
            ConsecutiveFailures++;
        }

        if (_status is MacroNavigationStatus.Arrived
            or MacroNavigationStatus.Failed
            or MacroNavigationStatus.UserCanceled
            or MacroNavigationStatus.StuckAborted)
        {
            var finishedPlanId = _activePlanId;
            _navigation.PlanRelease(finishedPlanId);
            _activePlanId = 0;
            _preemptedByArbiter = false;
            return new MacroNavigationStep(_status, false, dest, 0UL, 0, Vector3.Zero, epochChanged);
        }

        return new MacroNavigationStep(
            _status,
            false,
            dest,
            _activePlanId,
            info.Value.Waypoints.Count,
            Vector3.Zero,
            epochChanged);
    }

    /// <summary>Copies remaining active plan waypoints projected onto the XZ plane.</summary>
    public int CopyActiveWaypointsXZ(Span<Vector2> destination)
    {
        if (destination.IsEmpty || _activePlanId == 0 || !_navigation.IsAvailable)
            return 0;

        var info = _navigation.PlanGetInfo(_activePlanId);
        if (info is null || info.Value.Waypoints.Count == 0)
            return 0;

        var waypoints = info.Value.Waypoints;
        var start = Math.Clamp(info.Value.CurrentStep, 0, waypoints.Count - 1);
        var written = 0;
        for (var i = start; i < waypoints.Count && written < destination.Length; i++)
        {
            var wp = waypoints[i];
            destination[written++] = new Vector2(wp.X, wp.Z);
        }

        return written;
    }

    private bool CheckSessionEpochChanged()
    {
        if (!_navigation.IsAvailable)
            return false;

        var currentEpoch = _navigation.SessionEpoch;
        if (!_hasSessionEpoch)
        {
            _lastSessionEpoch = currentEpoch;
            _hasSessionEpoch = true;
            return false;
        }

        if (currentEpoch == _lastSessionEpoch)
            return false;

        _lastSessionEpoch = currentEpoch;
        return true;
    }

    private void ReleaseActivePlan(bool stopNavigation)
    {
        if (stopNavigation && _navigation.IsAvailable && (_activePlanId != 0 || _navigation.CurrentPlanId != 0))
            _navigation.MoveStop();

        if (_activePlanId != 0)
        {
            if (_navigation.IsAvailable)
                _navigation.PlanRelease(_activePlanId);
            _activePlanId = 0;
        }
    }

    private static MacroNavigationStatus MapPlanState(NavigationPlanState state, bool preemptedByArbiter) => state switch
    {
        NavigationPlanState.Planning or NavigationPlanState.Ready => MacroNavigationStatus.Planning,
        NavigationPlanState.Moving => MacroNavigationStatus.Moving,
        NavigationPlanState.Paused => MacroNavigationStatus.Paused,
        NavigationPlanState.Arrived => MacroNavigationStatus.Arrived,
        NavigationPlanState.UserCanceled => MacroNavigationStatus.UserCanceled,
        NavigationPlanState.Canceled => preemptedByArbiter ? MacroNavigationStatus.UserCanceled : MacroNavigationStatus.Failed,
        NavigationPlanState.StuckAborted => MacroNavigationStatus.StuckAborted,
        NavigationPlanState.PlanFailed or NavigationPlanState.Invalid => MacroNavigationStatus.Failed,
        _ => MacroNavigationStatus.Failed
    };

    /// <summary>Whether <paramref name="position"/> is close enough to <paramref name="destination"/> on the same floor.</summary>
    internal static bool IsWithinArrival(Vector3 position, Vector3 destination, float toleranceYalms) =>
        HorizontalDistance(position, destination) <= toleranceYalms
        && MathF.Abs(position.Y - destination.Y) <= MaxArrivalHeightDeltaYalms;

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }

    private static Vector3 ComputeHorizontalUnitDirection(Vector3 from, Vector3 to)
    {
        var dx = to.X - from.X;
        var dz = to.Z - from.Z;
        var lenSq = (dx * dx) + (dz * dz);
        if (lenSq < 1e-6f)
            return Vector3.Zero;
        var invLen = 1f / MathF.Sqrt(lenSq);
        return new Vector3(dx * invLen, 0f, dz * invLen);
    }

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
