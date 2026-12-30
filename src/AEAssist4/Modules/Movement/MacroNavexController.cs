using System.Numerics;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Movement;

/// <summary>Macro navigation execution status.</summary>
public enum MacroNavigationStatus : byte
{
    /// <summary>Idle with no active destination.</summary>
    Idle = 0,

    /// <summary>Waiting for Navex asynchronous waypoint planning.</summary>
    Planning = 1,

    /// <summary>Following cached waypoints locally via <see cref="IMemApiMovement"/>.</summary>
    Moving = 2,

    /// <summary>Navigation paused.</summary>
    Paused = 3,

    /// <summary>Arrived at destination.</summary>
    Arrived = 4,

    /// <summary>Path planning failed or timed out.</summary>
    Failed = 5,

    /// <summary>Degraded straight-line hint when Navex is unavailable or not ready.</summary>
    DegradedStraightLine = 6,

    /// <summary>Canceled by user manual override or movement arbitration preemption.</summary>
    UserCanceled = 7,

    /// <summary>Aborted due to being stuck.</summary>
    StuckAborted = 8,

    /// <summary>Reached a snapped or pulled-back final waypoint while still outside the requested destination.</summary>
    PartialArrived = 9
}

/// <summary>Single-frame macro navigation snapshot.</summary>
public readonly record struct MacroNavigationStep(
    MacroNavigationStatus Status,
    bool IsDegraded,
    Vector3? Destination,
    ulong ActivePlanId,
    int WaypointCount,
    Vector3 FallbackDirection,
    bool SessionEpochChanged,
    Vector3? NextWaypoint = null,
    bool IsFinalWaypoint = false);

/// <summary>
/// Pure waypoint-planning macro navigation controller wrapping <see cref="IMemApiNavigation"/>.
/// Uses <c>Navex.Plan.Create</c> -> poll <c>Navex.Plan.GetInfo</c> -> copy waypoints -> <c>Navex.Plan.Release</c>,
/// never invoking Navex movement execution. All physical movement is driven locally by <see cref="MovementArbiter"/>.
/// </summary>
public sealed class MacroNavexController
{
    /// <summary>Destination changes below this distance keep the running path instead of replanning.</summary>
    public const float RetargetThresholdYalms = 0.5f;

    /// <summary>Minimum interval between dynamic retarget replans to prevent target-drift PlanCreate storms.</summary>
    public const float RetargetMinIntervalSec = 0.40f;

    /// <summary>Minimum destination jump required to cancel and recreate an in-flight Planning request.</summary>
    public const float InFlightRetargetThresholdYalms = 3.0f;

    /// <summary>Single-frame player displacement above which cached same-zone waypoints are invalidated.</summary>
    public const float TeleportJumpThresholdYalms = 12.0f;

    /// <summary>Minimum allowed arrival tolerance in yalms.</summary>
    public const float MinArrivalToleranceYalms = 0.25f;

    /// <summary>Maximum allowed arrival tolerance in yalms (aligned with local MoveTowards clamp).</summary>
    public const float MaxArrivalToleranceYalms = 10.0f;

    /// <summary>Minimum interval between planning attempts after a failed or prematurely finished plan.</summary>
    public const float RetryIntervalSec = 1.0f;

    /// <summary>Upper cap for exponential failure retry backoff in seconds.</summary>
    public const float MaxRetryBackoffSec = 4.0f;

    /// <summary>Height difference beyond which a horizontally close point still belongs to another floor.</summary>
    public const float MaxArrivalHeightDeltaYalms = 5.0f;

    /// <summary>Horizontal radius within which an intermediate waypoint advances to the next segment.</summary>
    public const float IntermediateWaypointToleranceYalms = 0.85f;

    /// <summary>Pure-pursuit lookahead distance along remaining segments to smooth wall-hugging corners.</summary>
    public const float LookaheadDistanceYalms = 1.25f;

    /// <summary>Smaller <see cref="IMemApiMovement.MoveTowards"/> tolerance for intermediate waypoints to avoid corner braking.</summary>
    public const float IntermediateWaypointMoveTowardsToleranceYalms = 0.15f;

    /// <summary>Tighter arrival tolerance applied when Navex snapped the final waypoint away from the requested destination.</summary>
    public const float FinalWaypointTightToleranceYalms = 0.35f;

    /// <summary>Vertical guard preventing intermediate waypoint skips across stacked floors.</summary>
    public const float MaxWaypointHeightDeltaYalms = 3.0f;

    /// <summary>Maximum horizontal distance from an intermediate waypoint for overshoot advancement.</summary>
    public const float WaypointOvershootMaxDistYalms = 1.5f;

    /// <summary>Maximum destination shift for which old cached waypoints are kept if a background replan fails.</summary>
    private const float PreserveCachedOnFailureMaxShiftYalms = 8.0f;

    /// <summary>Minimum forward alignment cosine required to keep rolling cached waypoints while a far (&gt;8y) replan is asynchronously Planning.</summary>
    private const float ForwardPreserveWhilePlanningMinCos = 0.5f;

    private const float EffectiveOvershootMaxDistYalms = 1.0f;
    private const float SharpTurnLookaheadCos = 0.70710678f;

    /// <summary>Timeout after which a stalled Navex <c>Planning</c> request is released and marked failed.</summary>
    public const float PlanningTimeoutSec = 5.0f;

    /// <summary>Maximum horizontal offset allowed when snapping an off-mesh same-floor target onto the navmesh.</summary>
    public const float SameFloorSnapMaxHorizontalYalms = 3.0f;

    /// <summary>Maximum vertical span allowed for connected slope/hill target snapping and pullback (still rejects cross-submap jumps).</summary>
    public const float MaxConnectedSlopeHeightDeltaYalms = 25.0f;

    private const float MinSnapDelta3DSquaredYalms = 0.01f;
    private const float ConvexHillPullbackLiftYalms = 6.0f;
    private static readonly Vector3 SameFloorSnapHalfExtents = new(3.0f, 4.0f, 3.0f);
    private static readonly float[] DisconnectedPullbackDistancesYalms = [2.0f, 4.0f, 6.0f, 10.0f, 15.0f];

    private readonly IMemApiNavigation _navigation;
    private readonly List<Vector3> _waypoints = [];
    private int _waypointIndex;
    private Vector3 _segmentStart;
    private Vector3 _lastPlayerPos;
    private bool _hasLastPlayerPos;
    private ulong _pendingPlanId;
    private float _planStartedAtSec;
    private float _lastPlanRequestSec = float.NegativeInfinity;
    private bool _preservingCachedWaypoints;
    private bool _preserveCachedOnFailure;
    private bool _wasGroundReady;
    private Vector3? _destination;
    private Vector3? _verifiedWaypointDestination;
    private bool _verifiedWaypointsOnly;
    private NavigationMoveMode _moveMode = NavigationMoveMode.Ground;
    private float _arrivalToleranceYalms = 0.35f;
    private long _lastSessionEpoch;
    private bool _hasSessionEpoch;
    private bool _isPaused;
    private float _nowSec;
    private float _nextRetrySec = float.NegativeInfinity;
    private bool _triedNearestPointSnap;
    private MacroNavigationStatus _status = MacroNavigationStatus.Idle;

    /// <summary>Constructs the macro navigation controller.</summary>
    public MacroNavexController(IMemApiNavigation navigation)
    {
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _lastSessionEpoch = _navigation.IsAvailable ? _navigation.SessionEpoch : 0L;
        _hasSessionEpoch = _navigation.IsAvailable;
        _wasGroundReady = _navigation.IsAvailable && _navigation.IsGroundReady;
    }

    /// <summary>统一钳位到达容差至 [0.25, 10.0] yalms，供控制器与仲裁器共用。</summary>
    internal static float ClampTolerance(float toleranceYalms) =>
        float.IsFinite(toleranceYalms) ? Math.Clamp(toleranceYalms, MinArrivalToleranceYalms, MaxArrivalToleranceYalms) : 0.35f;

    /// <summary>Pending Navex planning request ID while waiting for waypoints, or 0 once released.</summary>
    public ulong ActivePlanId => _pendingPlanId;

    /// <summary>Total number of cached waypoints in the current path.</summary>
    public int WaypointCount => _waypoints.Count;

    /// <summary>Number of remaining waypoints while actively following the local path.</summary>
    public int RemainingWaypointCount =>
        _status == MacroNavigationStatus.Moving ? Math.Max(0, _waypoints.Count - _waypointIndex) : 0;

    /// <summary>Zero-based index of the current target waypoint inside the cached path.</summary>
    public int CurrentWaypointIndex => _waypointIndex;

    /// <summary>Current target waypoint being followed locally, or null when not moving along a path.</summary>
    public Vector3? CurrentWaypoint =>
        _status == MacroNavigationStatus.Moving && (uint)_waypointIndex < (uint)_waypoints.Count
            ? _waypoints[_waypointIndex]
            : null;

    /// <summary>Current destination in world space, or null when idle.</summary>
    public Vector3? CurrentDestination => _destination;

    /// <summary>Last observed Navex session epoch.</summary>
    public long LastKnownSessionEpoch => _lastSessionEpoch;

    /// <summary>Current macro navigation status.</summary>
    public MacroNavigationStatus Status => _status;

    /// <summary>Whether currently in degraded straight-line fallback mode.</summary>
    public bool IsDegradedMode => _status == MacroNavigationStatus.DegradedStraightLine;

    /// <summary>当前是否因吸附/回拉短停在原始目标外（尚未真正到达）。</summary>
    public bool IsArrivedShort => _status == MacroNavigationStatus.PartialArrived;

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
    /// Notifies this controller that <see cref="MovementArbiter"/> preempted macro navigation
    /// due to user manual input or micro-solver takeover. Releases any pending plan and drops cached
    /// waypoints so navigation replans cleanly from the new player position when resumed.
    /// </summary>
    public void NotifyArbitrationPreempted()
    {
        ReleasePendingPlan(cancelFirst: true);
        _preservingCachedWaypoints = false;
        _preserveCachedOnFailure = false;
        ClearWaypoints();
        if (_status is MacroNavigationStatus.Moving or MacroNavigationStatus.Planning)
            _status = MacroNavigationStatus.UserCanceled;
    }

    /// <summary>
    /// 读条保护期间的只读挂起计划轮询：仅消费就绪或超时的在途计划并释放句柄，不驱动移动或重规划。
    /// </summary>
    public void PollPendingPlanOnly(Vector3 currentPos, float nowSec)
    {
        _nowSec = nowSec;
        if (_pendingPlanId == 0 || _isPaused || !_navigation.IsAvailable || !_navigation.IsGroundReady)
            return;

        PollPendingPlan(currentPos, nowSec);
    }

    /// <summary>
    /// Follows <paramref name="destination"/> for the current frame. Repeating the same destination keeps the running plan
    /// or cached waypoints, so callers can submit their target every frame; failed plans are retried with backoff.
    /// </summary>
    public MacroNavigationStep Follow(
        Vector3 currentPos,
        Vector3 destination,
        float toleranceYalms,
        bool forceReplan,
        float nowSec) =>
        FollowCore(currentPos, destination, toleranceYalms, forceReplan, nowSec, verifiedWaypointsOnly: false);

    /// <summary>推进算路，只允许消费同一目标的真实 Navex 路点。</summary>
    internal MacroNavigationStep FollowVerifiedWaypoints(
        Vector3 currentPos,
        Vector3 destination,
        float toleranceYalms,
        bool forceReplan,
        float nowSec)
    {
        var step = FollowCore(currentPos, destination, toleranceYalms, forceReplan, nowSec, verifiedWaypointsOnly: true);
        if (step.Status == MacroNavigationStatus.Moving)
        {
            if (HasVerifiedWaypoints(destination, ClampTolerance(toleranceYalms)))
                return step with { NextWaypoint = CurrentWaypoint };

            if (step.ActivePlanId == 0 && _destination == destination)
            {
                RejectUnverifiedPath(nowSec);
                return step with { Status = _status, WaypointCount = 0, NextWaypoint = null, IsFinalWaypoint = false };
            }
        }
        return step with { NextWaypoint = null };
    }

    private bool HasVerifiedWaypoints(Vector3 destination, float toleranceYalms) =>
        _verifiedWaypointDestination == destination && HasFollowableWaypoints()
        && IsWithinArrival(_waypoints[^1], destination, toleranceYalms);

    private MacroNavigationStep FollowCore(
        Vector3 currentPos,
        Vector3 destination,
        float toleranceYalms,
        bool forceReplan,
        float nowSec,
        bool verifiedWaypointsOnly)
    {
        _nowSec = nowSec;
        if (!IsFinite(destination))
        {
            Stop();
            return Update(currentPos, nowSec);
        }

        _verifiedWaypointsOnly = verifiedWaypointsOnly;
        if (_verifiedWaypointsOnly)
            _preserveCachedOnFailure = false;

        var effectiveTolerance = ClampTolerance(toleranceYalms);
        var toleranceNarrowed = effectiveTolerance < _arrivalToleranceYalms - 1e-3f;
        if (toleranceNarrowed)
            _arrivalToleranceYalms = effectiveTolerance;

        var retargetDistSq = _destination is { } current
            ? Vector3.DistanceSquared(current, destination)
            : float.PositiveInfinity;
        var waitingForRetry = nowSec < _nextRetrySec
            && _status is MacroNavigationStatus.Failed or MacroNavigationStatus.PartialArrived;
        // 在失败退避期内没有可复用的路径，站位微调不能提前重试。到期后按最新目标重新规划。
        var retargeted = !_destination.HasValue
            || (verifiedWaypointsOnly && !waitingForRetry && _destination != destination)
            || retargetDistSq > RetargetThresholdYalms * RetargetThresholdYalms;
        var teleported = _hasLastPlayerPos
            && _status == MacroNavigationStatus.Moving
            && Vector3.DistanceSquared(currentPos, _lastPlayerPos) > TeleportJumpThresholdYalms * TeleportJumpThresholdYalms;

        var needsRestart = _status switch
        {
            MacroNavigationStatus.Idle or MacroNavigationStatus.UserCanceled => true,
            MacroNavigationStatus.Failed or MacroNavigationStatus.StuckAborted or MacroNavigationStatus.PartialArrived => nowSec >= _nextRetrySec,
            MacroNavigationStatus.Moving when verifiedWaypointsOnly && _pendingPlanId == 0
                && !HasVerifiedWaypoints(destination, effectiveTolerance) => nowSec >= _nextRetrySec,
            MacroNavigationStatus.Arrived => !IsWithinArrival(currentPos, destination, effectiveTolerance)
                && (toleranceNarrowed
                    || nowSec >= _nextRetrySec
                    || HorizontalDistance(currentPos, destination) > effectiveTolerance + 0.5f
                    || MathF.Abs(currentPos.Y - destination.Y) > MaxArrivalHeightDeltaYalms),
            _ => false
        };

        var shouldStart = false;
        // 等待核验期间，同一目标的看门狗脉冲不能丢弃在途结果或跳过失败退避。
        var deferForcedReplan = verifiedWaypointsOnly && !retargeted && (_pendingPlanId != 0 || waitingForRetry);
        if (!_destination.HasValue || (forceReplan && !deferForcedReplan) || needsRestart || teleported)
        {
            shouldStart = true;
        }
        else if (retargeted)
        {
            var elapsedSinceLastPlan = nowSec - _lastPlanRequestSec;
            var majorShift = retargetDistSq >= InFlightRetargetThresholdYalms * InFlightRetargetThresholdYalms;
            // 在途规划中禁止因 0.5y 抖动斩杀计划：仅目标大偏移 (>= 3.0y) 且满最小间隔后才取消重建；
            // 已在 Moving 态则满足大偏移或最小重规划间隔 (0.40s) 时后台无停顿重规划。
            shouldStart = _pendingPlanId != 0
                ? majorShift && elapsedSinceLastPlan >= RetargetMinIntervalSec
                : majorShift || elapsedSinceLastPlan >= RetargetMinIntervalSec;
        }

        var started = false;
        if (shouldStart)
        {
            // 同方向/邻近目标（<= 8y）微调重规划时：规划期间与失败后均保留缓存路点继续平稳前行；
            // 远距离前向点位切换（> 8y、同楼层且与当前路点方向夹角 <= 60°）：仅在异步 Planning 期间保持续走防顿挫，若新算路失败则立刻清空不走旧区。
            var canKeepWhilePlanning = !verifiedWaypointsOnly && retargeted
                && !forceReplan
                && !needsRestart
                && !teleported
                && _status == MacroNavigationStatus.Moving
                && HasFollowableWaypoints();
            var nearShift = retargetDistSq <= PreserveCachedOnFailureMaxShiftYalms * PreserveCachedOnFailureMaxShiftYalms;
            var forwardSameFloorShift = !nearShift
                && canKeepWhilePlanning
                && MathF.Abs(destination.Y - currentPos.Y) <= MaxArrivalHeightDeltaYalms
                && IsForwardAlignedWithCurrentWaypoint(currentPos, destination);
            var preserveWhilePlanning = canKeepWhilePlanning && (nearShift || forwardSameFloorShift);
            var preserveOnFailure = canKeepWhilePlanning && nearShift;
            StartMoveToCore(currentPos, destination, NavigationMoveMode.Ground, effectiveTolerance,
                preserveWhilePlanning, preserveOnFailure);
            started = true;
        }

        return UpdateCore(currentPos, nowSec, alreadyPolledThisFrame: started);
    }

    /// <summary>Starts or switches pure waypoint planning toward <paramref name="destination"/> from <paramref name="currentPos"/>.</summary>
    public bool StartMoveTo(
        Vector3 currentPos,
        Vector3 destination,
        NavigationMoveMode mode = NavigationMoveMode.Ground,
        float toleranceYalms = 0.35f)
    {
        if (!IsFinite(currentPos) || !IsFinite(destination))
            return false;

        _verifiedWaypointsOnly = false;
        return StartMoveToCore(currentPos, destination, mode, toleranceYalms,
            preserveWaypointsWhilePlanning: false, preserveWaypointsOnFailure: false);
    }

    private bool StartMoveToCore(
        Vector3 currentPos,
        Vector3 destination,
        NavigationMoveMode mode,
        float toleranceYalms,
        bool preserveWaypointsWhilePlanning,
        bool preserveWaypointsOnFailure)
    {
        if (!IsFinite(currentPos) || !IsFinite(destination))
            return false;

        var clampedTolerance = ClampTolerance(toleranceYalms);
        var keepWaypoints = preserveWaypointsWhilePlanning && HasFollowableWaypoints();
        ReleasePendingPlan(cancelFirst: true);
        if (!keepWaypoints)
        {
            ClearWaypoints();
            _segmentStart = currentPos;
        }

        _preservingCachedWaypoints = keepWaypoints;
        _preserveCachedOnFailure = keepWaypoints && preserveWaypointsOnFailure;
        _lastPlayerPos = currentPos;
        _hasLastPlayerPos = true;
        _destination = destination;
        _moveMode = mode;
        _arrivalToleranceYalms = clampedTolerance;
        _isPaused = false;
        _lastPlanRequestSec = _nowSec;
        _nextRetrySec = _nowSec + RetryIntervalSec;

        if (IsWithinArrival(currentPos, destination, clampedTolerance))
        {
            _preservingCachedWaypoints = false;
            ClearWaypoints();
            _status = MacroNavigationStatus.Arrived;
            ConsecutiveFailures = 0;
            return true;
        }

        var groundReady = _navigation.IsAvailable && _navigation.IsGroundReady;
        _wasGroundReady = groundReady;
        if (!groundReady)
        {
            _preservingCachedWaypoints = false;
            ClearWaypoints();
            _status = MacroNavigationStatus.DegradedStraightLine;
            return true;
        }

        _lastSessionEpoch = _navigation.SessionEpoch;
        _hasSessionEpoch = true;
        _triedNearestPointSnap = false;

        var planId = _navigation.PlanCreate(currentPos, destination, mode, clampedTolerance);
        if (planId == 0 && TryCreateSameFloorSnappedPlan(currentPos, destination, mode, clampedTolerance, out planId))
            _triedNearestPointSnap = true;
        if (planId == 0)
        {
            LastPathStatus = -1;
            LastFailedDestination = destination;
            ConsecutiveFailures++;
            _nextRetrySec = _nowSec + ComputeRetryDelaySec(ConsecutiveFailures);
            if (_preserveCachedOnFailure && HasFollowableWaypoints())
            {
                _preservingCachedWaypoints = false;
                _preserveCachedOnFailure = false;
                _status = MacroNavigationStatus.Moving;
                return true;
            }

            _preservingCachedWaypoints = false;
            _preserveCachedOnFailure = false;
            ClearWaypoints();
            _status = MacroNavigationStatus.Failed;
            return false;
        }

        _pendingPlanId = planId;
        _planStartedAtSec = _nowSec;
        _status = keepWaypoints
            ? MacroNavigationStatus.Moving
            : MacroNavigationStatus.Planning;
        return PollPendingPlan(currentPos, _nowSec);
    }

    /// <summary>Replans the current destination from <paramref name="currentPos"/>.</summary>
    public bool Replan(Vector3 currentPos)
    {
        if (_destination is not { } dest)
            return false;

        if (IsWithinArrival(currentPos, dest, _arrivalToleranceYalms))
        {
            ReleasePendingPlan(cancelFirst: true);
            _preservingCachedWaypoints = false;
            ClearWaypoints();
            _status = MacroNavigationStatus.Arrived;
            ConsecutiveFailures = 0;
            return true;
        }

        return StartMoveToCore(currentPos, dest, _moveMode, _arrivalToleranceYalms,
            preserveWaypointsWhilePlanning: false, preserveWaypointsOnFailure: false);
    }

    /// <summary>Pauses active macro navigation while keeping the destination and cached waypoints.</summary>
    public void Pause()
    {
        if (!HasActiveTarget || _isPaused)
            return;

        _isPaused = true;
        if (_status is MacroNavigationStatus.Moving or MacroNavigationStatus.Planning)
            _status = MacroNavigationStatus.Paused;
    }

    /// <summary>Resumes previously paused macro navigation.</summary>
    public void Resume()
    {
        if (!_isPaused)
            return;

        _isPaused = false;
        if (!_destination.HasValue)
        {
            _status = MacroNavigationStatus.Idle;
            return;
        }

        if (_pendingPlanId != 0)
        {
            _status = MacroNavigationStatus.Planning;
            return;
        }

        if (_waypoints.Count > 0 && _waypointIndex < _waypoints.Count)
        {
            _status = MacroNavigationStatus.Moving;
            return;
        }

        _status = _navigation.IsAvailable && _navigation.IsGroundReady
            ? MacroNavigationStatus.UserCanceled
            : MacroNavigationStatus.DegradedStraightLine;
    }

    /// <summary>Stops macro navigation, releases any pending plan, and clears all retained target state.</summary>
    public void Stop()
    {
        ReleasePendingPlan(cancelFirst: true);
        _preservingCachedWaypoints = false;
        ClearWaypoints();
        _destination = null;
        _verifiedWaypointsOnly = false;
        _isPaused = false;
        _hasLastPlayerPos = false;
        _triedNearestPointSnap = false;
        _lastPlanRequestSec = float.NegativeInfinity;
        _status = MacroNavigationStatus.Idle;
        ConsecutiveFailures = 0;
        LastPathStatus = 0;
        LastFailedDestination = null;
    }

    /// <summary>Advances macro navigation state for the current frame.</summary>
    public MacroNavigationStep Update(Vector3 currentPos, float nowSec) =>
        UpdateCore(currentPos, nowSec, alreadyPolledThisFrame: false);

    private MacroNavigationStep UpdateCore(
        Vector3 currentPos, float nowSec, bool alreadyPolledThisFrame)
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
            ReleasePendingPlan(cancelFirst: true);
            _preservingCachedWaypoints = false;
            ClearWaypoints();
            _isPaused = false;
            _status = MacroNavigationStatus.Arrived;
            _nextRetrySec = nowSec + RetryIntervalSec;
            ConsecutiveFailures = 0;
            _lastPlayerPos = currentPos;
            _hasLastPlayerPos = true;
            return new MacroNavigationStep(_status, false, dest, 0UL, 0, Vector3.Zero, epochChanged);
        }

        var groundReady = _navigation.IsAvailable && _navigation.IsGroundReady;
        var groundReadyRisingEdge = groundReady && !_wasGroundReady;
        _wasGroundReady = groundReady;

        if (!groundReady)
        {
            ReleasePendingPlan(cancelFirst: true);
            _preservingCachedWaypoints = false;
            ClearWaypoints();
            _status = MacroNavigationStatus.DegradedStraightLine;
            var fallbackDir = _isPaused ? Vector3.Zero : ComputeHorizontalUnitDirection(currentPos, dest);
            _lastPlayerPos = currentPos;
            _hasLastPlayerPos = true;
            return new MacroNavigationStep(_status, true, dest, 0UL, 0, fallbackDir, epochChanged);
        }

        var teleportedInSameZone = !alreadyPolledThisFrame
            && _hasLastPlayerPos
            && _status == MacroNavigationStatus.Moving
            && Vector3.DistanceSquared(currentPos, _lastPlayerPos) > TeleportJumpThresholdYalms * TeleportJumpThresholdYalms;

        if (epochChanged || teleportedInSameZone)
        {
            ReleasePendingPlan(cancelFirst: true);
            _preservingCachedWaypoints = false;
            ClearWaypoints();
            if (!_isPaused)
            {
                StartMoveToCore(currentPos, dest, _moveMode, _arrivalToleranceYalms,
                    preserveWaypointsWhilePlanning: false, preserveWaypointsOnFailure: false);
                alreadyPolledThisFrame = true;
            }
            else
            {
                _status = MacroNavigationStatus.Paused;
            }
        }
        else if (_status == MacroNavigationStatus.DegradedStraightLine && !_isPaused && (groundReadyRisingEdge || nowSec >= _nextRetrySec))
        {
            StartMoveToCore(currentPos, dest, _moveMode, _arrivalToleranceYalms,
                preserveWaypointsWhilePlanning: false, preserveWaypointsOnFailure: false);
            alreadyPolledThisFrame = true;
        }

        if (!alreadyPolledThisFrame)
        {
            if (_pendingPlanId != 0 && !_isPaused)
                PollPendingPlan(currentPos, nowSec);
            else if (_status == MacroNavigationStatus.Moving && !_isPaused)
                AdvanceWaypoints(currentPos);
        }

        _lastPlayerPos = currentPos;
        _hasLastPlayerPos = true;

        var isDegraded = _status == MacroNavigationStatus.DegradedStraightLine;
        var degradedDir = isDegraded && !_isPaused ? ComputeHorizontalUnitDirection(currentPos, dest) : Vector3.Zero;
        var hasMovingWp = _status == MacroNavigationStatus.Moving && (uint)_waypointIndex < (uint)_waypoints.Count;
        var isFinalWp = hasMovingWp && _waypointIndex == _waypoints.Count - 1;
        Vector3? nextWp = hasMovingWp ? ComputeSteerTarget(currentPos) : null;

        return new MacroNavigationStep(
            _status,
            isDegraded,
            dest,
            _pendingPlanId,
            _waypoints.Count,
            degradedDir,
            epochChanged,
            nextWp,
            isFinalWp);
    }

    private bool PollPendingPlan(Vector3 currentPos, float nowSec)
    {
        if (_pendingPlanId == 0)
            return false;

        var info = _navigation.PlanGetInfo(_pendingPlanId);
        if (info is null)
        {
            ReleasePendingPlan(cancelFirst: true);
            LastPathStatus = -1;
            LastFailedDestination = _destination;
            ConsecutiveFailures++;
            _nextRetrySec = nowSec + ComputeRetryDelaySec(ConsecutiveFailures);
            if (_preserveCachedOnFailure && HasFollowableWaypoints())
            {
                _preservingCachedWaypoints = false;
                _preserveCachedOnFailure = false;
                _status = MacroNavigationStatus.Moving;
                AdvanceWaypoints(currentPos);
                return true;
            }

            _preservingCachedWaypoints = false;
            _preserveCachedOnFailure = false;
            ClearWaypoints();
            _status = MacroNavigationStatus.Failed;
            return false;
        }

        LastPathStatus = info.Value.PathStatus;
        switch (info.Value.State)
        {
            case NavigationPlanState.Planning:
                if (nowSec - _planStartedAtSec >= PlanningTimeoutSec)
                {
                    ReleasePendingPlan(cancelFirst: true);
                    LastFailedDestination = _destination;
                    ConsecutiveFailures++;
                    _nextRetrySec = nowSec + ComputeRetryDelaySec(ConsecutiveFailures);
                    if (_preserveCachedOnFailure && HasFollowableWaypoints())
                    {
                        _preservingCachedWaypoints = false;
                        _preserveCachedOnFailure = false;
                        _status = MacroNavigationStatus.Moving;
                        AdvanceWaypoints(currentPos);
                        return true;
                    }

                    _preservingCachedWaypoints = false;
                    _preserveCachedOnFailure = false;
                    ClearWaypoints();
                    _status = MacroNavigationStatus.Failed;
                    return false;
                }

                if (_status == MacroNavigationStatus.Moving && HasFollowableWaypoints())
                {
                    AdvanceWaypoints(currentPos);
                    return true;
                }

                _status = MacroNavigationStatus.Planning;
                return true;

            case NavigationPlanState.Ready:
                _preservingCachedWaypoints = false;
                _preserveCachedOnFailure = false;
                CopyFiniteWaypoints(info.Value.Waypoints);
                // Ready 的兼容兜底会在空结果时合成目标点。严格放行只认原始、连续的路点列表。
                _verifiedWaypointDestination = _waypoints.Count > 0 && _waypoints.Count == info.Value.Waypoints.Count
                    ? _destination
                    : null;
                ReleasePendingPlan(cancelFirst: false);
                if (_verifiedWaypointsOnly && (_verifiedWaypointDestination is not { } verifiedDestination
                    || !IsWithinArrival(_waypoints[^1], verifiedDestination, _arrivalToleranceYalms)))
                {
                    RejectUnverifiedPath(nowSec);
                    return false;
                }

                ConsecutiveFailures = 0;

                if (_waypoints.Count == 0)
                {
                    if (_destination is { } dest && IsWithinArrival(currentPos, dest, _arrivalToleranceYalms))
                    {
                        _status = MacroNavigationStatus.Arrived;
                        _nextRetrySec = nowSec + RetryIntervalSec;
                        return true;
                    }

                    if (info.Value.Destination is { } resolved && IsFinite(resolved))
                        _waypoints.Add(resolved);
                    else if (_destination is { } fallbackDest)
                        _waypoints.Add(fallbackDest);
                    else
                    {
                        _status = MacroNavigationStatus.Arrived;
                        _nextRetrySec = nowSec + RetryIntervalSec;
                        return true;
                    }
                }

                _waypointIndex = 0;
                _segmentStart = currentPos;
                _status = MacroNavigationStatus.Moving;
                AdvanceWaypoints(currentPos);
                return true;

            default:
                ReleasePendingPlan(cancelFirst: false);
                if (!_triedNearestPointSnap
                    && _destination is { } failedDest
                    && TryCreateSameFloorSnappedPlan(currentPos, failedDest, _moveMode, _arrivalToleranceYalms, out var snappedPlanId))
                {
                    _triedNearestPointSnap = true;
                    _pendingPlanId = snappedPlanId;
                    _planStartedAtSec = nowSec;
                    _lastPlanRequestSec = nowSec;
                    _status = _preservingCachedWaypoints && HasFollowableWaypoints()
                        ? MacroNavigationStatus.Moving
                        : MacroNavigationStatus.Planning;
                    return PollPendingPlan(currentPos, nowSec);
                }

                LastFailedDestination = _destination;
                ConsecutiveFailures++;
                _nextRetrySec = nowSec + ComputeRetryDelaySec(ConsecutiveFailures);
                if (_preserveCachedOnFailure && HasFollowableWaypoints())
                {
                    _preservingCachedWaypoints = false;
                    _preserveCachedOnFailure = false;
                    _status = MacroNavigationStatus.Moving;
                    AdvanceWaypoints(currentPos);
                    return true;
                }

                _preservingCachedWaypoints = false;
                _preserveCachedOnFailure = false;
                ClearWaypoints();
                _status = MacroNavigationStatus.Failed;
                return false;
        }
    }

    private bool TryCreateSameFloorSnappedPlan(
        Vector3 currentPos,
        Vector3 destination,
        NavigationMoveMode mode,
        float toleranceYalms,
        out ulong planId)
    {
        planId = 0UL;
        // 拒绝跨副地图/超大落差（如不同分区的 |ΔY| > 25y），同时允许连续坡道/山丘上的垂直吸附与连通回拉。
        if (MathF.Abs(destination.Y - currentPos.Y) > MaxConnectedSlopeHeightDeltaYalms)
            return false;

        // 1. 先尝试在目标周围小半径三维吸附（允许仅 Y 修正的垂直吸附），以目标自身高度限幅防叠层误吸，并用连通性校验跨坡可达。
        var snappedOpt = _navigation.QueryGroundNearestPoint(destination, SameFloorSnapHalfExtents);
        if (snappedOpt is { } snapped && IsFinite(snapped))
        {
            var snapDist = HorizontalDistance(snapped, destination);
            var snapDelta3DSq = Vector3.DistanceSquared(snapped, destination);
            if (snapDelta3DSq >= MinSnapDelta3DSquaredYalms
                && snapDist <= SameFloorSnapMaxHorizontalYalms
                && MathF.Abs(snapped.Y - destination.Y) <= SameFloorSnapHalfExtents.Y
                && (!_verifiedWaypointsOnly || IsWithinArrival(snapped, destination, toleranceYalms))
                && _navigation.QueryGroundIsConnected(currentPos, snapped))
            {
                planId = _navigation.PlanCreate(currentPos, snapped, mode, toleranceYalms);
                if (planId != 0UL)
                    return true;
            }
        }

        // 2. 若目标不在网格上或处于孤立网格岛（targetOnMesh=True 但 connected=False），沿 target->currentPos 分步回拉寻最近连通点。
        if (_navigation.QueryGroundIsConnected(currentPos, destination))
            return false;

        var pullX = currentPos.X - destination.X;
        var pullZ = currentPos.Z - destination.Z;
        var horizDist = MathF.Sqrt((pullX * pullX) + (pullZ * pullZ));
        if (!float.IsFinite(horizDist) || horizDist <= 1.0f)
            return false;

        var invDist = 1f / horizDist;
        var dirX = pullX * invDist;
        var dirZ = pullZ * invDist;
        var minForwardDist = MathF.Min(toleranceYalms, 0.5f);

        for (var i = 0; i < DisconnectedPullbackDistancesYalms.Length; i++)
        {
            var pullback = DisconnectedPullbackDistancesYalms[i];
            if (pullback >= horizDist - 0.5f || (_verifiedWaypointsOnly && pullback > toleranceYalms))
                break;

            var t = pullback * invDist;
            var linearProbe = new Vector3(
                destination.X + (dirX * pullback),
                destination.Y + ((currentPos.Y - destination.Y) * t),
                destination.Z + (dirZ * pullback));

            if (TryCreatePullbackCandidatePlan(currentPos, destination, linearProbe, mode, toleranceYalms, minForwardDist, out planId))
                return true;

            // 凸起山丘上，两点线性插值的探针会落到山脊地下超过 ±4y；仅在长坡/凸丘且非严格核验模式时补试山脊抬升探针，
            // 并严格由 QueryGroundIsConnected(currentPos, candidate) 守住不跨孤立叠层。
            if (!_verifiedWaypointsOnly && horizDist >= 10.0f)
            {
                var crestProbe = linearProbe with { Y = linearProbe.Y + ConvexHillPullbackLiftYalms };
                if (TryCreatePullbackCandidatePlan(currentPos, destination, crestProbe, mode, toleranceYalms, minForwardDist, out planId))
                    return true;
            }
        }

        return false;
    }

    private bool TryCreatePullbackCandidatePlan(
        Vector3 currentPos,
        Vector3 destination,
        Vector3 probe,
        NavigationMoveMode mode,
        float toleranceYalms,
        float minForwardDist,
        out ulong planId)
    {
        planId = 0UL;
        var candidateOpt = _navigation.QueryGroundNearestPoint(probe, SameFloorSnapHalfExtents);
        if (candidateOpt is not { } candidate || !IsFinite(candidate))
            return false;

        if (MathF.Abs(candidate.Y - probe.Y) > SameFloorSnapHalfExtents.Y
            || MathF.Abs(candidate.Y - currentPos.Y) > MaxConnectedSlopeHeightDeltaYalms
            || (_verifiedWaypointsOnly && !IsWithinArrival(candidate, destination, toleranceYalms))
            || Vector3.DistanceSquared(candidate, destination) < MinSnapDelta3DSquaredYalms
            || HorizontalDistance(currentPos, candidate) <= minForwardDist)
        {
            return false;
        }

        if (!_navigation.QueryGroundIsConnected(currentPos, candidate))
            return false;

        planId = _navigation.PlanCreate(currentPos, candidate, mode, toleranceYalms);
        return planId != 0UL;
    }

    private bool HasFollowableWaypoints() =>
        _waypoints.Count > 0 && (uint)_waypointIndex < (uint)_waypoints.Count;

    private bool IsForwardAlignedWithCurrentWaypoint(Vector3 currentPos, Vector3 newDestination)
    {
        if (!HasFollowableWaypoints())
            return false;

        var wp = _waypoints[_waypointIndex];
        var toWp = new Vector2(wp.X - currentPos.X, wp.Z - currentPos.Z);
        var toDest = new Vector2(newDestination.X - currentPos.X, newDestination.Z - currentPos.Z);
        var wpLenSq = toWp.LengthSquared();
        var destLenSq = toDest.LengthSquared();
        if (!float.IsFinite(wpLenSq) || !float.IsFinite(destLenSq) || wpLenSq < 0.04f || destLenSq < 0.04f)
            return false;

        var dot = Vector2.Dot(toWp, toDest) / MathF.Sqrt(wpLenSq * destLenSq);
        return float.IsFinite(dot) && dot >= ForwardPreserveWhilePlanningMinCos;
    }

    private Vector3 ComputeSteerTarget(Vector3 currentPos)
    {
        var wp = _waypoints[_waypointIndex];
        if (_waypointIndex >= _waypoints.Count - 1)
            return wp;

        var distToWp = HorizontalDistance(currentPos, wp);
        if (distToWp >= LookaheadDistanceYalms)
            return wp;

        // 发卡弯/门框大转角（> 45°）禁用前瞻，避免零半径 LOS 提前切内弯撞门框。
        var firstNext = _waypoints[_waypointIndex + 1];
        var inVec = new Vector2(wp.X - _segmentStart.X, wp.Z - _segmentStart.Z);
        if (inVec.LengthSquared() < 0.04f)
            inVec = new Vector2(wp.X - currentPos.X, wp.Z - currentPos.Z);
        var outVec = new Vector2(firstNext.X - wp.X, firstNext.Z - wp.Z);
        if (inVec.LengthSquared() >= 0.04f && outVec.LengthSquared() >= 0.04f)
        {
            var cosTurn = Vector2.Dot(Vector2.Normalize(inVec), Vector2.Normalize(outVec));
            if (cosTurn < SharpTurnLookaheadCos)
                return wp;
        }

        // 沿剩余折线前瞻至 LookaheadDistanceYalms，平滑绕过贴墙密拐点；仅在地面 LOS 通畅时生效，绝不切穿墙角。
        var remaining = LookaheadDistanceYalms - distToWp;
        var cursor = wp;
        for (var i = _waypointIndex + 1; i < _waypoints.Count && remaining > 0.05f; i++)
        {
            var next = _waypoints[i];
            if (MathF.Abs(next.Y - cursor.Y) > MaxWaypointHeightDeltaYalms)
                break;

            var segLen = HorizontalDistance(cursor, next);
            if (segLen <= 1e-4f)
            {
                cursor = next;
                continue;
            }

            if (remaining < segLen)
            {
                var t = remaining / segLen;
                cursor = Vector3.Lerp(cursor, next, t);
                remaining = 0f;
                break;
            }

            cursor = next;
            remaining -= segLen;
        }

        if (HorizontalDistance(cursor, wp) <= 0.05f)
            return wp;

        if (_navigation.IsAvailable
            && _navigation.IsGroundReady
            && !_navigation.QueryGroundHasLineOfSight(currentPos, cursor))
        {
            return wp;
        }

        return cursor;
    }

    private void AdvanceWaypoints(Vector3 currentPos)
    {
        if (_waypoints.Count == 0 || _waypointIndex >= _waypoints.Count)
            return;

        var prevPos = _hasLastPlayerPos ? _lastPlayerPos : currentPos;
        var interTolSq = IntermediateWaypointToleranceYalms * IntermediateWaypointToleranceYalms;
        var overshootMaxSq = EffectiveOvershootMaxDistYalms * EffectiveOvershootMaxDistYalms;
        var navGroundReady = _navigation.IsAvailable && _navigation.IsGroundReady;
        var overshootSkipsThisFrame = 0;

        while (_waypointIndex < _waypoints.Count - 1)
        {
            var wp = _waypoints[_waypointIndex];
            var horizDistSq = HorizontalDistanceSquared(currentPos, wp);
            var absDy = MathF.Abs(currentPos.Y - wp.Y);
            if (absDy > MaxWaypointHeightDeltaYalms)
            {
                // 玩家已到 XZ 容差内但高度错层（落差/陡梯/多层）：能向下一路点越过崖边/减高差则推进，否则放弃旧路径重规划，杜绝 2D MoveTowards 死锁。
                if (horizDistSq <= interTolSq)
                {
                    var nextWp = _waypoints[_waypointIndex + 1];
                    var canStepToNext = (wp.Y < currentPos.Y && nextWp.Y <= wp.Y + MaxWaypointHeightDeltaYalms)
                        || MathF.Abs(nextWp.Y - currentPos.Y) < absDy;
                    if (canStepToNext && HorizontalDistanceSquared(currentPos, nextWp) > interTolSq)
                    {
                        _segmentStart = wp;
                        _waypointIndex++;
                        continue;
                    }

                    ClearWaypoints();
                    _status = MacroNavigationStatus.Failed;
                    LastPathStatus = -2;
                    LastFailedDestination = _destination;
                    ConsecutiveFailures++;
                    _nextRetrySec = _nowSec + ComputeRetryDelaySec(ConsecutiveFailures);
                    return;
                }
                break;
            }

            var withinRadius = horizDistSq <= interTolSq;
            var sweptThrough = HorizontalDistanceToSegmentSquared(wp, prevPos, currentPos) <= interTolSq;
            var overshot = false;
            if (!withinRadius
                && !sweptThrough
                && overshootSkipsThisFrame == 0
                && horizDistSq <= overshootMaxSq)
            {
                var segX = wp.X - _segmentStart.X;
                var segZ = wp.Z - _segmentStart.Z;
                var segLenSq = (segX * segX) + (segZ * segZ);
                if (segLenSq > 0.04f)
                {
                    var relX = currentPos.X - wp.X;
                    var relZ = currentPos.Z - wp.Z;
                    var passedHalfPlane = (relX * segX) + (relZ * segZ) >= 0f;
                    if (passedHalfPlane)
                    {
                        var nextWp = _waypoints[_waypointIndex + 1];
                        overshot = !navGroundReady || _navigation.QueryGroundHasLineOfSight(currentPos, nextWp);
                    }
                }
            }

            if (!withinRadius && !sweptThrough && !overshot)
                break;

            if (overshot)
                overshootSkipsThisFrame++;

            _segmentStart = wp;
            _waypointIndex++;
        }

        if (_waypointIndex == _waypoints.Count - 1)
        {
            var finalWp = _waypoints[_waypointIndex];
            var finalWpTol = MathF.Min(_arrivalToleranceYalms, FinalWaypointTightToleranceYalms);
            var reachedDest = _destination is { } dest && IsWithinArrival(currentPos, dest, _arrivalToleranceYalms);
            var reachedFinalWp = IsWithinArrival(currentPos, finalWp, finalWpTol);
            if (reachedDest)
            {
                ReleasePendingPlan(cancelFirst: true);
                _preservingCachedWaypoints = false;
                ClearWaypoints();
                _status = MacroNavigationStatus.Arrived;
                _nextRetrySec = _nowSec + RetryIntervalSec;
                ConsecutiveFailures = 0;
            }
            else if (reachedFinalWp)
            {
                ClearWaypoints();
                if (_pendingPlanId != 0)
                {
                    // 旧路径已走完而新目标计划仍在规划中：等待新计划就绪，避免误报旧点已到达。
                    _preservingCachedWaypoints = false;
                    _status = MacroNavigationStatus.Planning;
                }
                else
                {
                    // 仅抵达吸附/回拉后的短停点，尚未到达原始目标：报 PartialArrived 且保留失败计数避免掩盖不可达。
                    ConsecutiveFailures++;
                    _nextRetrySec = _nowSec + ComputeRetryDelaySec(ConsecutiveFailures);
                    _status = MacroNavigationStatus.PartialArrived;
                }
            }
            else if (HorizontalDistance(currentPos, finalWp) <= finalWpTol
                && MathF.Abs(currentPos.Y - finalWp.Y) > MaxArrivalHeightDeltaYalms)
            {
                // 已停在终点正上方/正下方错层：释放旧路径报 Failed 触发重规划，避免 2D MoveTowards 永久停步死锁。
                ReleasePendingPlan(cancelFirst: true);
                _preservingCachedWaypoints = false;
                ClearWaypoints();
                LastPathStatus = -2;
                LastFailedDestination = _destination;
                ConsecutiveFailures++;
                _nextRetrySec = _nowSec + ComputeRetryDelaySec(ConsecutiveFailures);
                _status = MacroNavigationStatus.Failed;
            }
        }
    }

    private void CopyFiniteWaypoints(IReadOnlyList<Vector3> source)
    {
        _waypoints.Clear();
        for (var i = 0; i < source.Count; i++)
        {
            var wp = source[i];
            if (IsFinite(wp))
                _waypoints.Add(wp);
        }
    }

    /// <summary>Copies remaining cached waypoints projected onto the XZ plane (zero IPC, zero allocation).</summary>
    public int CopyActiveWaypointsXZ(Span<Vector2> destination)
    {
        if (destination.IsEmpty || _status != MacroNavigationStatus.Moving || _waypointIndex >= _waypoints.Count)
            return 0;

        var written = 0;
        for (var i = _waypointIndex; i < _waypoints.Count && written < destination.Length; i++)
        {
            var wp = _waypoints[i];
            destination[written++] = new Vector2(wp.X, wp.Z);
        }

        return written;
    }

    /// <summary>拷贝当前缓存的完整 3D 路点及当前路点下标（零 IPC、零堆分配），供 3D 导航可视化只读消费。</summary>
    public int CopyWaypoints(Span<Vector3> destination, out int currentIndex)
    {
        if (destination.IsEmpty
            || _waypoints.Count == 0
            || _status is not (MacroNavigationStatus.Moving or MacroNavigationStatus.Paused))
        {
            currentIndex = 0;
            return 0;
        }

        var count = Math.Min(_waypoints.Count, destination.Length);
        for (var i = 0; i < count; i++)
            destination[i] = _waypoints[i];

        currentIndex = Math.Clamp(_waypointIndex, 0, count - 1);
        return count;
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

    private void RejectUnverifiedPath(float nowSec)
    {
        _preservingCachedWaypoints = false;
        ClearWaypoints();
        _status = MacroNavigationStatus.Failed;
        LastFailedDestination = _destination;
        ConsecutiveFailures++;
        _nextRetrySec = nowSec + ComputeRetryDelaySec(ConsecutiveFailures);
    }

    private static float ComputeRetryDelaySec(int consecutiveFailures) =>
        MathF.Min(MaxRetryBackoffSec, RetryIntervalSec * MathF.Pow(1.5f, Math.Max(0, consecutiveFailures - 1)));

    private void ReleasePendingPlan(bool cancelFirst)
    {
        if (_pendingPlanId == 0)
            return;

        var planId = _pendingPlanId;
        _pendingPlanId = 0;
        if (_navigation.IsAvailable)
        {
            if (cancelFirst)
                _navigation.PlanCancel(planId);
            _navigation.PlanRelease(planId);
        }
    }

    private void ClearWaypoints()
    {
        _waypoints.Clear();
        _verifiedWaypointDestination = null;
        _waypointIndex = 0;
        _preserveCachedOnFailure = false;
    }

    /// <summary>Whether <paramref name="position"/> is close enough to <paramref name="destination"/> on the same floor.</summary>
    internal static bool IsWithinArrival(Vector3 position, Vector3 destination, float toleranceYalms) =>
        HorizontalDistance(position, destination) <= toleranceYalms
        && MathF.Abs(position.Y - destination.Y) <= MaxArrivalHeightDeltaYalms;

    /// <summary>Computes the XZ-plane Euclidean distance between two world points.</summary>
    internal static float HorizontalDistance(Vector3 a, Vector3 b) =>
        MathF.Sqrt(HorizontalDistanceSquared(a, b));

    private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }

    private static float HorizontalDistanceToSegmentSquared(Vector3 point, Vector3 segStart, Vector3 segEnd)
    {
        var abX = segEnd.X - segStart.X;
        var abZ = segEnd.Z - segStart.Z;
        var abLenSq = (abX * abX) + (abZ * abZ);
        if (abLenSq <= 1e-6f)
            return HorizontalDistanceSquared(point, segStart);

        var t = (((point.X - segStart.X) * abX) + ((point.Z - segStart.Z) * abZ)) / abLenSq;
        t = Math.Clamp(t, 0f, 1f);
        var projX = segStart.X + (abX * t);
        var projZ = segStart.Z + (abZ * t);
        var dx = point.X - projX;
        var dz = point.Z - projZ;
        return (dx * dx) + (dz * dz);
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
