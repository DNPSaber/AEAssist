using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

/// <summary>Execution mode used to produce the latest <see cref="SolverResult"/>.</summary>
public enum MechanicsSolveMode : byte
{
    /// <summary>Solver has not run yet or is released.</summary>
    Idle = 0,
    /// <summary>Synchronous single-frame solve (<c>AsyncSolverEnabled == false</c>).</summary>
    SyncDirect = 1,
    /// <summary>Consumed a committed trajectory from <see cref="AsyncTacticalComputeHost"/>.</summary>
    AsyncCommitted = 2,
    /// <summary>Async thread is running, but fell back to synchronous solve for bootstrap or guard breach.</summary>
    AsyncBootstrapFallback = 3
}

/// <summary>Read-only diagnostic snapshot of <see cref="MechanicsSolveDispatcher"/>.</summary>
public readonly record struct SolveDispatchStats(
    bool IsWorkspaceAllocated,
    bool IsAsyncThreadRunning,
    MechanicsSolveMode SolveMode,
    ulong Epoch,
    long LatestGeneration,
    long CompletedSolveCount,
    long PreemptedSolveCount,
    long FailedSolveCount,
    bool IsP0InFlight,
    long LastSolveDurationUs,
    float EstimatedSolveLatencyMs,
    RealtimeGuardReason LastGuardReason,
    int GuardFallbackCount,
    SolverResult LastResult);

/// <summary>
/// Manages lazy initialization and shutdown of the tactical solver workspace,
/// <see cref="HybridAvoidanceSolver"/>, <see cref="SyncRealtimeGuard"/>, and optional
/// background <see cref="AsyncTacticalComputeHost"/> thread.
/// Zero background threads and zero large workspace allocations exist while disabled.
/// </summary>
public sealed class MechanicsSolveDispatcher : IDisposable
{
    private const float SafeCommitmentHysteresisWindowSec = 1.5f;
    private const float EmergencyCommitmentHysteresisWindowSec = 1.0f;

    private readonly Configuration _configuration;
    private readonly IComputeClock _computeClock;
    private readonly Vector2[] _lastWaypoints = new Vector2[SolverWorkspace.MaxWaypoints];
    private readonly Vector2[] _lastCorridorCenters = new Vector2[CommittedTrajectoryPlan.MaxCorridorCenters];
    private readonly TrajectorySegment[] _lastSegments = new TrajectorySegment[CommittedTrajectoryPlan.MaxSegments];

    private SyncRealtimeGuard? _guard;
    private TacticalPipelineKernel? _syncKernel;
    private TacticalInputSlot? _syncInputSlot;
    private CommittedTrajectoryPlan? _syncPlan;
    private TacticalPipelineKernel? _kernel;
    private ResettableSolveKernelProxy? _asyncKernelProxy;
    private AsyncTacticalComputeHost? _asyncHost;
    private ulong _lastEdgeHash;
    private bool _prevPlayerInDanger;
    private bool _hasCommittedTarget;
    private Vector2 _committedTargetXZ;
    private float _committedTargetTimestampSec;
    private bool _hasCommittedEmergencyTarget;
    private Vector2 _committedEmergencyTargetXZ;
    private float _committedEmergencyTimestampSec;
    private bool _wasInGuardFallback;
    private bool _wasSafeIdle;
    private int _guardFallbackCount;
    private int _lastWaypointCount;
    private int _lastCorridorCenterCount;
    private int _lastSegmentCount;
    private long _lastSolveDurationUs;
    private bool _disposed;

    /// <summary>Constructs the lazy solve dispatcher.</summary>
    public MechanicsSolveDispatcher(Configuration configuration, IComputeClock computeClock)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _computeClock = computeClock ?? throw new ArgumentNullException(nameof(computeClock));
    }

    /// <summary>Whether the background tactical compute thread is currently running.</summary>
    public bool IsAsyncThreadRunning => _asyncHost?.IsRunning == true;

    /// <summary>Whether the solver workspace has been lazily allocated.</summary>
    public bool IsWorkspaceAllocated => _syncKernel is not null;

    /// <summary>Execution mode of the most recent solve.</summary>
    public MechanicsSolveMode LastSolveMode { get; private set; } = MechanicsSolveMode.Idle;

    /// <summary>Most recent realtime guard decision reason.</summary>
    public RealtimeGuardReason LastGuardReason { get; private set; } = RealtimeGuardReason.IdleSafe;

    /// <summary>Most recent realtime guard decision snapshot.</summary>
    public RealtimeGuardDecision LastGuardDecision { get; private set; }

    /// <summary>Most recent solver output.</summary>
    public SolverResult LastResult { get; private set; }

    /// <summary>Total realtime guard fallback events recorded since startup or reset.</summary>
    public int GuardFallbackCount => _guardFallbackCount;

    /// <summary>最近一次提交给异步求解器的触发优先级（诊断与回归测试使用）。</summary>
    internal ComputeTriggerPriority LastSubmittedPriority { get; private set; } = ComputeTriggerPriority.P2Periodic;

    /// <summary>当前调度器持有的唯一权威安全目标承诺是否激活。</summary>
    internal bool HasCommittedTarget => _hasCommittedTarget;

    /// <summary>当前调度器持有的唯一权威安全目标坐标 XZ。</summary>
    internal Vector2 CommittedTargetXZ => _committedTargetXZ;

    /// <summary>当前调度器持有的唯一权威应急逃生目标承诺是否激活。</summary>
    internal bool HasCommittedEmergencyTarget => _hasCommittedEmergencyTarget;

    /// <summary>当前调度器持有的唯一权威应急逃生目标坐标 XZ。</summary>
    internal Vector2 CommittedEmergencyTargetXZ => _committedEmergencyTargetXZ;

    /// <summary>同步求解预分配输入槽（仅供回归测试核验地形缓存复用与清理行为）。</summary>
    internal TacticalInputSlot? SyncInputSlot => _syncInputSlot;

    /// <summary>Refined waypoints produced on the last solve (zero allocation).</summary>
    public ReadOnlySpan<Vector2> LastWaypoints => _lastWaypoints.AsSpan(0, _lastWaypointCount);

    /// <summary>L1 SIPP corridor cell centers captured on the last solve (zero allocation).</summary>
    public ReadOnlySpan<Vector2> LastCorridorCenters => _lastCorridorCenters.AsSpan(0, _lastCorridorCenterCount);

    /// <summary>最近一次求解产出的完整时间参数化轨迹段（含 Stage 0 与后续虚线前瞻，零堆分配）。</summary>
    public ReadOnlySpan<TrajectorySegment> LastSegments => _lastSegments.AsSpan(0, _lastSegmentCount);

    /// <summary>最近一次求解产出的轨迹段数量。</summary>
    public int LastSegmentCount => _lastSegmentCount;

    /// <summary>最近一次求解的 Stage 0 是否包含活跃非平面过渡动作。</summary>
    public bool LastHasActiveTransitionAction { get; private set; }

    /// <summary>最近一次求解的 Stage 0 首个非平面过渡动作段。</summary>
    public TrajectorySegment LastActiveTransitionSegment { get; private set; }

    /// <summary>Returns a lightweight read-only diagnostic snapshot.</summary>
    public SolveDispatchStats GetStats() => new(
        IsWorkspaceAllocated: _syncKernel is not null,
        IsAsyncThreadRunning: _asyncHost?.IsRunning == true,
        SolveMode: LastSolveMode,
        Epoch: _asyncHost?.CurrentEpoch ?? 0UL,
        LatestGeneration: _asyncHost?.LatestGeneration ?? 0L,
        CompletedSolveCount: _asyncHost?.CompletedSolveCount ?? 0L,
        PreemptedSolveCount: _asyncHost?.PreemptedSolveCount ?? 0L,
        FailedSolveCount: _asyncHost?.FailedSolveCount ?? 0L,
        IsP0InFlight: _asyncHost?.IsP0InFlight == true,
        LastSolveDurationUs: _lastSolveDurationUs,
        EstimatedSolveLatencyMs: _asyncHost?.EstimatedSolveLatencyMs ?? 0f,
        LastGuardReason: LastGuardReason,
        GuardFallbackCount: _guardFallbackCount,
        LastResult: LastResult);

    /// <summary>Ensures solver primitives are allocated and starts the background thread only if enabled.</summary>
    public void EnsureStarted()
    {
        if (_disposed)
            return;

        _guard ??= new SyncRealtimeGuard();
        _syncKernel ??= new TacticalPipelineKernel(_computeClock);
        _syncInputSlot ??= new TacticalInputSlot();
        _syncPlan ??= new CommittedTrajectoryPlan();

        if (_configuration.Mechanics.AsyncSolverEnabled)
        {
            _kernel ??= new TacticalPipelineKernel(_computeClock);
            _asyncKernelProxy ??= new ResettableSolveKernelProxy(_kernel);
            _asyncHost ??= new AsyncTacticalComputeHost(_asyncKernelProxy, _computeClock);
            _asyncHost.Start();
        }
        else if (_asyncHost is { IsRunning: true })
        {
            _asyncHost.Stop();
        }
    }

    /// <summary>Executes single-frame avoidance solving (zero allocation after lazy initialization).</summary>
    public SolverResult SolveFrame(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec)
    {
        var unbounded = ArenaBounds.CreateUnbounded();
        return SolveFrame(
            in domain,
            in unbounded,
            hazards,
            in goal,
            in player,
            nowSec,
            sampledAtMs: (long)(nowSec * 1000f),
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: false);
    }

    /// <summary>
    /// Executes single-frame avoidance solving using the configured sync or async tactical pipeline.
    /// In async mode, submits to <see cref="AsyncTacticalComputeHost"/>, evaluates <see cref="SyncRealtimeGuard"/>,
    /// and falls back cleanly to synchronous solving on bootstrap or guard breach.
    /// </summary>
    public SolverResult SolveFrame(
        in WalkableDomain domain,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec,
        long sampledAtMs,
        Vector2 selfVelocityXZ,
        float selfFacingRad,
        ReadOnlySpan<TacticalAllyPose> allies,
        bool playerInDangerHint,
        bool turretModeEnabled = false,
        ReadOnlySpan<BranchSafeRegion> branchRegions = default,
        byte activeBranchMask = 0,
        byte resolvedBranchId = 0,
        TimelineTurretHoldMode holdPolicyMode = TimelineTurretHoldMode.Default,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs = default,
        float goalDeadlineSec = float.PositiveInfinity,
        ReadOnlySpan<HazardPrimitive> futureHazards = default,
        ReadOnlySpan<Vector2> nextStageSlotAnchors = default,
        ReadOnlySpan<float> nextStageSlotDeadlines = default,
        StillnessWindowSpec stillnessWindow = default,
        ReadOnlySpan<PlatformIslandSpec> platformIslands = default,
        ReadOnlySpan<AffordanceSpec> affordances = default,
        bool hasResolvedBranch = false,
        HardConstraintBuffer hardConstraints = default,
        CombatValueField combatValue = default,
        MobilityOptionBuffer mobilityOptions = default)
    {
        EnsureStarted();
        ExpireStaleCommitments(nowSec);
        var config = _configuration.Mechanics.Coop.ToSolverConfig();
        if (turretModeEnabled)
            config = config with { TurretModeEnabled = true, SlidecastWindowSec = 0.45f, MaxRatchetSteps = 4, HoldPolicyMode = holdPolicyMode };

        // Fast safe-idle path when there are no hazards, no future lookahead inputs, no active goal/hard constraints,
        // no melee re-engage mobility opportunity, no forbidden arcs, no stillness window, no unresolved stochastic branch,
        // and no multi-island/affordance/state requirement.
        // 走廊（无界场地）下不以 1.5y 粗格中心的 CorridorPatch 探针破坏安全空转判定，避免贴墙/拐角时不断触发异步求解并抢占寻路。
        // 动态物理地面仅在玩家明确站在已证实 Blocked 格时退出安全空转（不因 Unknown 格打断）。
        var playerWithinArena = domain.Arena.IsUnbounded || domain.Arena.ContainsPlayer(player.Position);
        var playerOnBlockedFloor = domain.FloorGrid is { HasData: true }
            && domain.FloorGrid.GetCellState(player.Position) == DynamicFloorCellState.Blocked;
        var needsReEngageMobility = combatValue.IsActive
            && combatValue.IsMelee
            && combatValue.HasCombatTarget
            && !combatValue.IsWithinAttackRange(player.Position)
            && !mobilityOptions.IsEmpty;
        var needsCalmPositional = combatValue.IsActive
            && combatValue.IsMelee
            && combatValue.HasCombatTarget
            && !combatValue.TargetIsOmnidirectional
            && ((combatValue.ComputeEffectivePositionalWeight() > 0.5f && !combatValue.IsWithinLegalPositionalSector(player.Position))
                || (combatValue.ComputeEffectiveSecondaryPositionalWeight() > 0.5f && !combatValue.IsWithinLegalSecondaryPositionalSector(player.Position)));
        var isSafeIdle = hazards.IsEmpty
            && futureHazards.IsEmpty
            && nextStageSlotAnchors.IsEmpty
            && goal.Kind == GoalKind.None
            && !goal.HasIslandOrStateRequirement
            && hardConstraints.IsEmpty
            && !needsReEngageMobility
            && !needsCalmPositional
            && !(combatValue.IsActive && combatValue.ValueZones.TryGetSoftDriftZone(out var sd) && !sd.Contains(player.Position))
            && affordances.IsEmpty
            && platformIslands.Length <= 1
            && activeBranchMask == 0
            && forbiddenArcs.IsEmpty
            && !stillnessWindow.IsActive
            && playerWithinArena
            && !playerOnBlockedFloor;

        if (!_configuration.Mechanics.AsyncSolverEnabled || _asyncHost is null)
        {
            LastGuardDecision = default;
            if (isSafeIdle)
            {
                _wasSafeIdle = true;
                ClearCommitmentAndResetHysteresis();
                _prevPlayerInDanger = false;
                _lastEdgeHash = 0UL;
                _wasInGuardFallback = false;
                _lastWaypointCount = 0;
                _lastCorridorCenterCount = 0;
                _lastSegmentCount = 0;
                LastHasActiveTransitionAction = false;
                LastActiveTransitionSegment = default;
                var syncStay = BuildIdleSafeResult(in player);
                LastSolveMode = MechanicsSolveMode.SyncDirect;
                LastGuardReason = RealtimeGuardReason.IdleSafe;
                LastResult = syncStay;
                _lastSolveDurationUs = 0L;
                return syncStay;
            }

            _wasSafeIdle = false;
            return SolveSync(
                in domain,
                in arena,
                hazards,
                in goal,
                in player,
                nowSec,
                sampledAtMs,
                selfVelocityXZ,
                selfFacingRad,
                allies,
                in config,
                MechanicsSolveMode.SyncDirect,
                branchRegions,
                activeBranchMask,
                resolvedBranchId,
                forbiddenArcs,
                goalDeadlineSec,
                futureHazards,
                nextStageSlotAnchors,
                nextStageSlotDeadlines,
                in stillnessWindow,
                platformIslands,
                affordances,
                hasResolvedBranch,
                in hardConstraints,
                in combatValue,
                in mobilityOptions);
        }

        if (isSafeIdle)
        {
            if (!_wasSafeIdle)
            {
                _wasSafeIdle = true;
                _asyncHost.InvalidateEpoch();
            }
            _guard?.Reset();
            ClearCommitmentAndResetHysteresis();
            _lastEdgeHash = 0UL;
            _prevPlayerInDanger = false;
            _wasInGuardFallback = false;
            _lastWaypointCount = 0;
            _lastCorridorCenterCount = 0;
            _lastSegmentCount = 0;
            LastHasActiveTransitionAction = false;
            LastActiveTransitionSegment = default;
            var stay = BuildIdleSafeResult(in player);
            LastSolveMode = MechanicsSolveMode.AsyncCommitted;
            LastGuardReason = RealtimeGuardReason.IdleSafe;
            LastGuardDecision = default;
            LastResult = stay;
            _lastSolveDurationUs = 0L;
            return stay;
        }

        _wasSafeIdle = false;

        var budget = new LatencyBudgetModel(_configuration.Mechanics.NetworkLatencyCapMs, hasRttSample: true);
        var effectiveMoveSpeed = player.MoveSpeedYalmsPerSec > 0.1f
            ? player.MoveSpeedYalmsPerSec
            : config.DefaultPlayerSpeedYalmsPerSec;

        // 1. Consume latest completed trajectory plan (if any) and run realtime guard first so
        //    bootstrap / fallback SolveSync can update the shared commitment before async submit.
        var hasFresh = _asyncHost.TryConsumeLatestPlan(out var freshPlan);
        var guardInput = new RealtimeGuardInput
        {
            CurrentEpoch = _asyncHost.CurrentEpoch,
            SampledAtMs = sampledAtMs,
            NowSec = nowSec,
            SelfPositionXZ = player.Position,
            SelfFacingRad = selfFacingRad,
            MoveSpeedYalmsPerSec = effectiveMoveSpeed,
            IsCasting = player.IsCasting,
            RemainingCastSec = player.RemainingCastSec,
            SlidecastWindowActive = player.SlidecastWindowActive,
            StillnessWindow = stillnessWindow,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = goal,
            TurretModeEnabled = turretModeEnabled,
            SolverConfig = config,
            TraversalState = player.TraversalState,
            SkipReflexSolve = true
        };
        var guardDecision = _guard!.Evaluate(
            in guardInput,
            hazards,
            forbiddenArcs,
            hasFresh ? freshPlan : null);
        LastGuardReason = guardDecision.Reason;
        LastGuardDecision = guardDecision;

        // M-05: 静止/热病/冻结/加速度炸弹护栏急停，显式消费并直接返回急停结果，绝不跌入 SolveSync。
        if (guardDecision.Reason == RealtimeGuardReason.StillnessEmergencyStop)
        {
            _wasInGuardFallback = false;
            _lastWaypointCount = 0;
            _lastCorridorCenterCount = 0;
            _lastSegmentCount = 0;
            SubmitAsyncSnapshot(
                in domain,
                in arena,
                hazards,
                in goal,
                in player,
                in config,
                in budget,
                nowSec,
                sampledAtMs,
                selfVelocityXZ,
                selfFacingRad,
                allies,
                playerInDangerHint,
                forceP0Edge: false,
                branchRegions,
                activeBranchMask,
                resolvedBranchId,
                forbiddenArcs,
                goalDeadlineSec,
                futureHazards,
                nextStageSlotAnchors,
                nextStageSlotDeadlines,
                in stillnessWindow,
                platformIslands,
                affordances,
                hasResolvedBranch,
                in hardConstraints,
                in combatValue,
                in mobilityOptions);
            var stillnessStop = BuildStillnessStopResult(in player, in guardDecision);
            LastSolveMode = MechanicsSolveMode.AsyncCommitted;
            LastResult = stillnessStop;
            _lastSolveDurationUs = 0L;
            return stillnessStop;
        }

        // M-01: 轨迹自然执行结束且当前安全，直接返回安全停步结果，绝不误跌入 AsyncBootstrapFallback。
        if (guardDecision.Reason == RealtimeGuardReason.CompletedSafe)
        {
            _wasInGuardFallback = false;
            _lastWaypointCount = 0;
            _lastCorridorCenterCount = 0;
            _lastSegmentCount = 0;
            SubmitAsyncSnapshot(
                in domain,
                in arena,
                hazards,
                in goal,
                in player,
                in config,
                in budget,
                nowSec,
                sampledAtMs,
                selfVelocityXZ,
                selfFacingRad,
                allies,
                playerInDangerHint,
                forceP0Edge: false,
                branchRegions,
                activeBranchMask,
                resolvedBranchId,
                forbiddenArcs,
                goalDeadlineSec,
                futureHazards,
                nextStageSlotAnchors,
                nextStageSlotDeadlines,
                in stillnessWindow,
                platformIslands,
                affordances,
                hasResolvedBranch,
                in hardConstraints,
                in combatValue,
                in mobilityOptions);
            var completedSafe = BuildCompletedSafeResult(in player, in guardDecision);
            LastSolveMode = MechanicsSolveMode.AsyncCommitted;
            LastResult = completedSafe;
            _lastSolveDurationUs = 0L;
            return completedSafe;
        }

        if (guardDecision.GuardFallbackActive)
        {
            var fallbackEdge = !_wasInGuardFallback;
            if (fallbackEdge)
            {
                _wasInGuardFallback = true;
                _guardFallbackCount++;
                CombatLog.TrustGuardFallback(
                    guardDecision.Reason.ToString(),
                    _asyncHost.LastSolveDurationMicroseconds / 1000.0,
                    budget.EffectiveRttMs,
                    _guardFallbackCount,
                    fallbackLevel: "sync_bootstrap",
                    src: nameof(MechanicsSolveDispatcher));
            }

            var fallbackRes = SolveSync(
                in domain,
                in arena,
                hazards,
                in goal,
                in player,
                nowSec,
                sampledAtMs,
                selfVelocityXZ,
                selfFacingRad,
                allies,
                in config,
                MechanicsSolveMode.AsyncBootstrapFallback,
                branchRegions,
                activeBranchMask,
                resolvedBranchId,
                forbiddenArcs,
                goalDeadlineSec,
                futureHazards,
                nextStageSlotAnchors,
                nextStageSlotDeadlines,
                in stillnessWindow,
                platformIslands,
                affordances,
                hasResolvedBranch,
                in hardConstraints,
                in combatValue,
                in mobilityOptions);
            if (_syncPlan is { IsValid: true })
                _guard!.AdoptSyncPlan(_syncPlan, _asyncHost.CurrentEpoch);

            SubmitAsyncSnapshot(
                in domain,
                in arena,
                hazards,
                in goal,
                in player,
                in config,
                in budget,
                nowSec,
                sampledAtMs,
                selfVelocityXZ,
                selfFacingRad,
                allies,
                playerInDangerHint,
                forceP0Edge: fallbackEdge,
                branchRegions,
                activeBranchMask,
                resolvedBranchId,
                forbiddenArcs,
                goalDeadlineSec,
                futureHazards,
                nextStageSlotAnchors,
                nextStageSlotDeadlines,
                in stillnessWindow,
                platformIslands,
                affordances,
                hasResolvedBranch,
                in hardConstraints,
                in combatValue,
                in mobilityOptions);

            return fallbackRes;
        }

        _wasInGuardFallback = false;

        if (guardDecision.Reason == RealtimeGuardReason.TrackingCommittedPlan
            && _guard!.TryGetActivePlan(out var activePlan)
            && activePlan.Epoch == _asyncHost.CurrentEpoch
            && activePlan.IsValid)
        {
            var asyncResult = BuildResultFromPlan(activePlan, in guardDecision, in player, nowSec);
            RecordCommitmentFromResult(in asyncResult, nowSec);
            CopyPlanDiagnostics(activePlan);
            LastSolveMode = MechanicsSolveMode.AsyncCommitted;
            LastResult = asyncResult;
            _lastSolveDurationUs = activePlan.SolveDurationMicroseconds;

            SubmitAsyncSnapshot(
                in domain,
                in arena,
                hazards,
                in goal,
                in player,
                in config,
                in budget,
                nowSec,
                sampledAtMs,
                selfVelocityXZ,
                selfFacingRad,
                allies,
                playerInDangerHint,
                forceP0Edge: false,
                branchRegions,
                activeBranchMask,
                resolvedBranchId,
                forbiddenArcs,
                goalDeadlineSec,
                futureHazards,
                nextStageSlotAnchors,
                nextStageSlotDeadlines,
                in stillnessWindow,
                platformIslands,
                affordances,
                hasResolvedBranch,
                in hardConstraints,
                in combatValue,
                in mobilityOptions);

            return asyncResult;
        }

        // Bootstrap frame before the first async plan finishes committing:
        // solve synchronously first so the authoritative commitment is populated for the async worker on frame 0.
        var bootstrapRes = SolveSync(
            in domain,
            in arena,
            hazards,
            in goal,
            in player,
            nowSec,
            sampledAtMs,
            selfVelocityXZ,
            selfFacingRad,
            allies,
            in config,
            MechanicsSolveMode.AsyncBootstrapFallback,
            branchRegions,
            activeBranchMask,
            resolvedBranchId,
            forbiddenArcs,
            goalDeadlineSec,
            futureHazards,
            nextStageSlotAnchors,
            nextStageSlotDeadlines,
            in stillnessWindow,
            platformIslands,
            affordances,
            hasResolvedBranch,
            in hardConstraints,
            in combatValue,
            in mobilityOptions);
        if (_syncPlan is { IsValid: true })
            _guard!.AdoptSyncPlan(_syncPlan, _asyncHost.CurrentEpoch);

        SubmitAsyncSnapshot(
            in domain,
            in arena,
            hazards,
            in goal,
            in player,
            in config,
            in budget,
            nowSec,
            sampledAtMs,
            selfVelocityXZ,
            selfFacingRad,
            allies,
            playerInDangerHint,
            forceP0Edge: false,
            branchRegions,
            activeBranchMask,
            resolvedBranchId,
            forbiddenArcs,
            goalDeadlineSec,
            futureHazards,
            nextStageSlotAnchors,
            nextStageSlotDeadlines,
            in stillnessWindow,
            platformIslands,
            affordances,
            hasResolvedBranch,
            in hardConstraints,
            in combatValue,
            in mobilityOptions);

        return bootstrapRes;
    }

    /// <summary>Clears the guard circuit-breaker and invalidates any in-flight async epoch (called on wipe/zone change/strategy switch).</summary>
    public void ResetTransientAndInvalidateEpoch()
    {
        _guard?.Reset();
        _asyncHost?.InvalidateEpoch();
        ClearCommitmentAndResetHysteresis();
        _lastEdgeHash = 0UL;
        _prevPlayerInDanger = false;
        _wasSafeIdle = false;
        _wasInGuardFallback = false;
        _lastWaypointCount = 0;
        _lastCorridorCenterCount = 0;
        _lastSegmentCount = 0;
        LastHasActiveTransitionAction = false;
        LastActiveTransitionSegment = default;
        LastGuardReason = RealtimeGuardReason.IdleSafe;
        LastGuardDecision = default;
    }

    /// <summary>Stops background compute thread and drops allocated solver workspace when disabled.</summary>
    public void StopAndRelease()
    {
        _guard?.Reset();
        ClearCommitmentAndResetHysteresis();
        if (_asyncHost is not null)
        {
            _asyncHost.Stop();
            _asyncHost.Dispose();
            _asyncHost = null;
        }

        _asyncKernelProxy = null;
        _kernel = null;
        _syncKernel = null;
        _syncInputSlot = null;
        _syncPlan = null;
        _guard = null;
        _lastEdgeHash = 0UL;
        _prevPlayerInDanger = false;
        _wasInGuardFallback = false;
        _guardFallbackCount = 0;
        _lastWaypointCount = 0;
        _lastCorridorCenterCount = 0;
        _lastSegmentCount = 0;
        LastHasActiveTransitionAction = false;
        LastActiveTransitionSegment = default;
        _lastSolveDurationUs = 0L;
        LastSubmittedPriority = ComputeTriggerPriority.P2Periodic;
        LastSolveMode = MechanicsSolveMode.Idle;
        LastGuardReason = RealtimeGuardReason.IdleSafe;
        LastGuardDecision = default;
        LastResult = default;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopAndRelease();
    }

    private void SubmitAsyncSnapshot(
        in WalkableDomain domain,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        in SolverConfig config,
        in LatencyBudgetModel budget,
        float nowSec,
        long sampledAtMs,
        Vector2 selfVelocityXZ,
        float selfFacingRad,
        ReadOnlySpan<TacticalAllyPose> allies,
        bool playerInDangerHint,
        bool forceP0Edge,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        float goalDeadlineSec,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<Vector2> nextStageSlotAnchors,
        ReadOnlySpan<float> nextStageSlotDeadlines,
        in StillnessWindowSpec stillnessWindow,
        ReadOnlySpan<PlatformIslandSpec> platformIslands,
        ReadOnlySpan<AffordanceSpec> affordances,
        bool hasResolvedBranch,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in MobilityOptionBuffer mobilityOptions)
    {
        var slot = _asyncHost!.BeginSubmit();
        PopulateInputSlot(
            slot,
            in domain,
            in arena,
            hazards,
            in goal,
            in player,
            in config,
            in budget,
            selfVelocityXZ,
            selfFacingRad,
            allies,
            branchRegions,
            activeBranchMask,
            resolvedBranchId,
            forbiddenArcs,
            goalDeadlineSec,
            futureHazards,
            nextStageSlotAnchors,
            nextStageSlotDeadlines,
            in stillnessWindow,
            platformIslands,
            affordances,
            hasResolvedBranch,
            in hardConstraints,
            in combatValue,
            in mobilityOptions);

        // M-04: 使用顺序无关边沿哈希，且仅在安全->危险上升沿/拓扑边沿/熔断边沿触发 P0Critical，
        // 持续逃离期走 P1Cooperative 避免每帧抢占取消在途异步求解。
        var fullEdgeHash = slot.ComputePreemptionEdgeHash(includeFloorGrid: true);
        var coreEdgeHash = slot.ComputePreemptionEdgeHash(includeFloorGrid: false);
        slot.PrecomputedEdgeHash = fullEdgeHash;
        slot.PrecomputedCoreEdgeHash = coreEdgeHash;
        slot.HasPrecomputedEdgeHash = true;
        var enteredDangerEdge = playerInDangerHint && !_prevPlayerInDanger;
        _prevPlayerInDanger = playerInDangerHint;
        var priority = (fullEdgeHash != _lastEdgeHash || enteredDangerEdge || forceP0Edge)
            ? ComputeTriggerPriority.P0Critical
            : (playerInDangerHint ? ComputeTriggerPriority.P1Cooperative : ComputeTriggerPriority.P2Periodic);
        _lastEdgeHash = fullEdgeHash;
        LastSubmittedPriority = priority;
        _asyncHost.CommitSubmit(priority, sampledAtMs, nowSec);
    }

    private void PopulateInputSlot(
        TacticalInputSlot slot,
        in WalkableDomain domain,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        in SolverConfig config,
        in LatencyBudgetModel budget,
        Vector2 selfVelocityXZ,
        float selfFacingRad,
        ReadOnlySpan<TacticalAllyPose> allies,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        float goalDeadlineSec,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<Vector2> nextStageSlotAnchors,
        ReadOnlySpan<float> nextStageSlotDeadlines,
        in StillnessWindowSpec stillnessWindow,
        ReadOnlySpan<PlatformIslandSpec> platformIslands,
        ReadOnlySpan<AffordanceSpec> affordances,
        bool hasResolvedBranch,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in MobilityOptionBuffer mobilityOptions)
    {
        var hasCorridorPatch = domain.CorridorPatch is { HasAnchor: true };
        var hasFloorGrid = domain.FloorGrid is { HasData: true };
        slot.ArenaSummary = new TacticalArenaSummary
        {
            Arena = arena,
            HasCorridorPatch = hasCorridorPatch,
            HasFloorGrid = hasFloorGrid,
            LearnedDeathwall = domain.LearnedDeathwall
        };
        if (hasCorridorPatch)
        {
            var srcPatch = domain.CorridorPatch!;
            if (slot.CachedCorridorPatchVersion != srcPatch.Version
                || !slot.CorridorPatch.HasAnchor
                || slot.CorridorPatch.OriginMin != srcPatch.OriginMin)
            {
                slot.CorridorPatch.CopyFrom(srcPatch);
                slot.CachedCorridorPatchVersion = srcPatch.Version;
            }
        }
        else if (slot.CachedCorridorPatchVersion != int.MinValue || slot.CorridorPatch.HasAnchor)
        {
            slot.CorridorPatch.Reset();
            slot.CachedCorridorPatchVersion = int.MinValue;
        }
        if (hasFloorGrid)
        {
            var srcFloor = domain.FloorGrid!;
            var srcVer = (ulong)srcFloor.TopologyVersion;
            var srcHash = srcFloor.TopologyHash;
            if (slot.CachedFloorTopologyVersion != srcVer
                || slot.CachedFloorTopologyHash != srcHash
                || !slot.FloorGrid.HasData
                || slot.FloorGrid.CenterXZ != srcFloor.CenterXZ)
            {
                slot.FloorGrid.CopyFrom(srcFloor);
                slot.CachedFloorTopologyVersion = srcVer;
                slot.CachedFloorTopologyHash = srcHash;
            }
        }
        else if (slot.CachedFloorTopologyVersion != ulong.MaxValue || slot.FloorGrid.HasData)
        {
            slot.FloorGrid.Reset();
            slot.CachedFloorTopologyVersion = ulong.MaxValue;
            slot.CachedFloorTopologyHash = 0UL;
        }

        slot.Goal = goal;
        slot.HardConstraints = hardConstraints;
        slot.CombatValue = combatValue;
        slot.MobilityOptions = mobilityOptions;
        slot.GoalDeadlineSec = goalDeadlineSec;
        slot.SolverConfig = config;
        slot.LatencyBudget = budget;
        slot.StillnessWindow = stillnessWindow;
        slot.SelfPositionXZ = player.Position;
        slot.SelfVelocityXZ = selfVelocityXZ;
        slot.SelfFacingRad = selfFacingRad;
        slot.MoveSpeedYalmsPerSec = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : config.DefaultPlayerSpeedYalmsPerSec;
        slot.IsCasting = player.IsCasting;
        slot.RemainingCastSec = player.RemainingCastSec;
        slot.SlidecastWindowActive = player.SlidecastWindowActive;
        slot.HasObservedAntiKnockbackImmunity = player.HasObservedAntiKnockbackImmunity;
        slot.AntiKnockbackImmunityRemainingSec = player.AntiKnockbackImmunityRemainingSec;
        slot.EffectiveGcdSec = player.EffectiveGcdSec > 0.1f ? player.EffectiveGcdSec : 2.5f;
        slot.ValueZones = player.ValueZones;
        slot.CurrentCastTotalSec = player.CurrentCastTotalSec;
        slot.NextCastDurationSec = player.NextCastDurationSec;
        slot.StopFlushMarginSec = player.StopFlushMarginSec;
        slot.TraversalState = player.TraversalState;

        var ic = Math.Min(platformIslands.Length, TacticalInputSlot.MaxPlatformIslands);
        for (var i = 0; i < ic; i++)
            slot.PlatformIslands[i] = platformIslands[i];
        slot.PlatformIslandCount = ic;

        var afc = Math.Min(affordances.Length, TacticalInputSlot.MaxAffordances);
        for (var i = 0; i < afc; i++)
            slot.Affordances[i] = affordances[i];
        slot.AffordanceCount = afc;

        // M-03: 向同步/异步双核统一透传唯一权威意图承诺源。
        slot.HasCommittedTarget = _hasCommittedTarget;
        slot.CommittedTargetXZ = _committedTargetXZ;
        slot.CommittedTargetTimestampSec = _committedTargetTimestampSec;
        slot.HasCommittedEmergencyTarget = _hasCommittedEmergencyTarget;
        slot.CommittedEmergencyTargetXZ = _committedEmergencyTargetXZ;
        slot.CommittedEmergencyTimestampSec = _committedEmergencyTimestampSec;

        var hc = Math.Min(hazards.Length, TacticalInputSlot.MaxHazards);
        for (var i = 0; i < hc; i++)
            slot.Hazards[i] = hazards[i];
        slot.HazardCount = hc;

        var fhc = Math.Min(futureHazards.Length, TacticalInputSlot.MaxFutureHazards);
        for (var i = 0; i < fhc; i++)
            slot.FutureHazards[i] = futureHazards[i];
        slot.FutureHazardCount = fhc;

        var nsc = Math.Min(Math.Min(nextStageSlotAnchors.Length, nextStageSlotDeadlines.Length), TacticalInputSlot.MaxNextStageSlots);
        for (var i = 0; i < nsc; i++)
        {
            slot.NextStageSlotAnchors[i] = nextStageSlotAnchors[i];
            slot.NextStageSlotDeadlines[i] = nextStageSlotDeadlines[i];
        }
        slot.NextStageSlotCount = nsc;

        var ac = Math.Min(allies.Length, TacticalInputSlot.MaxAllies);
        for (var i = 0; i < ac; i++)
            slot.Allies[i] = allies[i];
        slot.AllyCount = ac;

        var bc = Math.Min(branchRegions.Length, TacticalInputSlot.MaxBranches);
        for (var i = 0; i < bc; i++)
            slot.BranchRegions[i] = branchRegions[i];
        slot.ActiveBranchMask = activeBranchMask;
        slot.HasResolvedBranch = hasResolvedBranch;
        slot.ResolvedBranchId = resolvedBranchId;

        var fc = Math.Min(forbiddenArcs.Length, TacticalInputSlot.MaxForbiddenArcs);
        for (var i = 0; i < fc; i++)
            slot.ForbiddenArcs[i] = forbiddenArcs[i];
        slot.ForbiddenArcCount = fc;
    }

    private SolverResult SolveSync(
        in WalkableDomain domain,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec,
        long sampledAtMs,
        Vector2 selfVelocityXZ,
        float selfFacingRad,
        ReadOnlySpan<TacticalAllyPose> allies,
        in SolverConfig config,
        MechanicsSolveMode mode,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        float goalDeadlineSec,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<Vector2> nextStageSlotAnchors,
        ReadOnlySpan<float> nextStageSlotDeadlines,
        in StillnessWindowSpec stillnessWindow,
        ReadOnlySpan<PlatformIslandSpec> platformIslands,
        ReadOnlySpan<AffordanceSpec> affordances,
        bool hasResolvedBranch,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in MobilityOptionBuffer mobilityOptions)
    {
        var budget = new LatencyBudgetModel(_configuration.Mechanics.NetworkLatencyCapMs, hasRttSample: true);
        var slot = _syncInputSlot!;
        slot.ClearForReuse();
        PopulateInputSlot(
            slot,
            in domain,
            in arena,
            hazards,
            in goal,
            in player,
            in config,
            in budget,
            selfVelocityXZ,
            selfFacingRad,
            allies,
            branchRegions,
            activeBranchMask,
            resolvedBranchId,
            forbiddenArcs,
            goalDeadlineSec,
            futureHazards,
            nextStageSlotAnchors,
            nextStageSlotDeadlines,
            in stillnessWindow,
            platformIslands,
            affordances,
            hasResolvedBranch,
            in hardConstraints,
            in combatValue,
            in mobilityOptions);
        slot.NowSec = nowSec;
        slot.InputSampledAtMs = sampledAtMs;
        slot.SolveOriginTimeSec = nowSec;
        slot.ExtrapolatedSelfXZ = player.Position;
        slot.HasExplicitSolveOrigin = true;
        slot.Epoch = _asyncHost?.CurrentEpoch ?? 0UL;
        slot.Generation = _asyncHost?.LatestGeneration ?? 0L;

        var plan = _syncPlan!;
        plan.Clear();
        plan.Epoch = slot.Epoch;
        plan.Generation = slot.Generation;
        plan.InputSampledAtMs = sampledAtMs;
        plan.SolvedAtSec = nowSec;
        plan.CommitAtSec = nowSec;
        var startUs = _computeClock.ElapsedMicroseconds;
        var cancel = SolveCancellationToken.None;
        _syncKernel!.Solve(slot, plan, ref cancel);
        var elapsedUs = Math.Max(0L, _computeClock.ElapsedMicroseconds - startUs);
        plan.SolveDurationMicroseconds = elapsedUs;

        CopyPlanDiagnostics(plan);
        var res = BuildResultFromSyncPlan(plan, _lastWaypointCount);
        RecordCommitmentFromResult(in res, nowSec);
        _lastSolveDurationUs = elapsedUs;
        LastSolveMode = mode;
        LastResult = res;
        return res;
    }

    private void ExpireStaleCommitments(float nowSec)
    {
        var expiredAny = false;
        if (_hasCommittedTarget
            && (nowSec < _committedTargetTimestampSec - 0.1f
                || (nowSec - _committedTargetTimestampSec) > SafeCommitmentHysteresisWindowSec))
        {
            _hasCommittedTarget = false;
            _committedTargetXZ = Vector2.Zero;
            _committedTargetTimestampSec = 0f;
            expiredAny = true;
        }

        if (_hasCommittedEmergencyTarget
            && (nowSec < _committedEmergencyTimestampSec - 0.1f
                || (nowSec - _committedEmergencyTimestampSec) > EmergencyCommitmentHysteresisWindowSec))
        {
            _hasCommittedEmergencyTarget = false;
            _committedEmergencyTargetXZ = Vector2.Zero;
            _committedEmergencyTimestampSec = 0f;
            expiredAny = true;
        }

        if (expiredAny && !_hasCommittedTarget && !_hasCommittedEmergencyTarget)
        {
            _syncKernel?.ResetHysteresis();
            RequestAsyncKernelHysteresisReset();
        }
    }

    private void RecordCommitmentFromResult(in SolverResult res, float nowSec)
    {
        if (res.Tier == SolveTier.Unavoidable && res.PlanNeedsMove)
        {
            _hasCommittedEmergencyTarget = true;
            _committedEmergencyTargetXZ = res.TargetPoint;
            _committedEmergencyTimestampSec = nowSec;
        }
        else if (res.PlanNeedsMove && res.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined)
        {
            var clearedEmergency = _hasCommittedEmergencyTarget;
            _hasCommittedTarget = true;
            _committedTargetXZ = res.TargetPoint;
            _committedTargetTimestampSec = nowSec;
            _hasCommittedEmergencyTarget = false;
            _committedEmergencyTargetXZ = Vector2.Zero;
            _committedEmergencyTimestampSec = 0f;
            if (clearedEmergency)
            {
                _syncKernel?.ResetHysteresis();
                RequestAsyncKernelHysteresisReset();
            }
        }
    }

    private void ClearCommitmentAndResetHysteresis()
    {
        _hasCommittedTarget = false;
        _committedTargetXZ = Vector2.Zero;
        _committedTargetTimestampSec = 0f;
        _hasCommittedEmergencyTarget = false;
        _committedEmergencyTargetXZ = Vector2.Zero;
        _committedEmergencyTimestampSec = 0f;
        _syncKernel?.ResetHysteresis();
        RequestAsyncKernelHysteresisReset();
    }

    private void RequestAsyncKernelHysteresisReset()
    {
        if (_asyncKernelProxy is null)
            return;

        if (IsAsyncThreadRunning)
            _asyncKernelProxy.RequestHysteresisReset();
        else
            _asyncKernelProxy.ResetHysteresisDirect();
    }

    private static SolverResult BuildIdleSafeResult(in SolverPlayerState player) => new()
    {
        NeedsMove = false,
        PlanNeedsMove = false,
        MovePermittedNow = false,
        Regime = CasterMovementRegime.TurretHold,
        SlackToDeadlineSec = float.PositiveInfinity,
        EarliestThreatSec = float.PositiveInfinity,
        UrgencyTier = GuideUrgencyTier.None,
        Urgency01 = 0f,
        TargetPoint = player.Position,
        NextWaypoint = player.Position,
        TimeUntilMandatoryMoveSec = float.PositiveInfinity,
        Tier = SolveTier.L0Stay,
        TargetMinHazardSdf = float.PositiveInfinity
    };

    private static SolverResult BuildCompletedSafeResult(in SolverPlayerState player, in RealtimeGuardDecision guard) => new()
    {
        NeedsMove = false,
        PlanNeedsMove = false,
        MovePermittedNow = false,
        Regime = CasterMovementRegime.TurretHold,
        SlackToDeadlineSec = float.PositiveInfinity,
        EarliestThreatSec = float.PositiveInfinity,
        UrgencyTier = GuideUrgencyTier.None,
        Urgency01 = 0f,
        TargetPoint = player.Position,
        NextWaypoint = player.Position,
        TimeUntilMandatoryMoveSec = float.PositiveInfinity,
        WantAntiKnockback = guard.WantAntiKnockback,
        Tier = SolveTier.L0Stay,
        TargetMinHazardSdf = float.PositiveInfinity
    };

    private static SolverResult BuildStillnessStopResult(in SolverPlayerState player, in RealtimeGuardDecision guard) => new()
    {
        NeedsMove = false,
        PlanNeedsMove = false,
        MovePermittedNow = false,
        Regime = CasterMovementRegime.TurretHold,
        SlackToDeadlineSec = float.PositiveInfinity,
        EarliestThreatSec = float.PositiveInfinity,
        UrgencyTier = GuideUrgencyTier.None,
        Urgency01 = 0f,
        TargetPoint = player.Position,
        NextWaypoint = player.Position,
        TimeUntilMandatoryMoveSec = float.PositiveInfinity,
        MustInterruptCast = guard.ForceCancelCast,
        WantAntiKnockback = guard.WantAntiKnockback,
        WantSprint = false,
        Tier = SolveTier.L0Stay,
        TargetMinHazardSdf = float.PositiveInfinity
    };

    /// <summary>线程安全的异步求解核代理：按纪元切换或主线程复位请求在工作线程侧清空内部迟滞，避免跨线程数据竞争。</summary>
    private sealed class ResettableSolveKernelProxy(TacticalPipelineKernel inner) : ITacticalSolveKernel
    {
        private int _pendingReset;
        private ulong _lastEpoch;

        public void RequestHysteresisReset() => Volatile.Write(ref _pendingReset, 1);

        public void ResetHysteresisDirect()
        {
            Volatile.Write(ref _pendingReset, 0);
            inner.ResetHysteresis();
        }

        public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
        {
            var epochChanged = input.Epoch != _lastEpoch;
            if (Interlocked.Exchange(ref _pendingReset, 0) != 0 || epochChanged)
            {
                inner.ResetHysteresis();
                _lastEpoch = input.Epoch;
            }

            inner.Solve(input, output, ref cancel);
        }
    }

    private static SolverResult BuildResultFromSyncPlan(CommittedTrajectoryPlan plan, int stage0WaypointCount) => new()
    {
        NeedsMove = plan.NeedsMove,
        PlanNeedsMove = plan.PlanNeedsMove,
        MovePermittedNow = plan.MovePermittedNow,
        Regime = plan.Regime,
        SlidecastStepsPlanned = plan.SlidecastStepsPlanned,
        SlackToDeadlineSec = plan.SlackToDeadlineSec,
        EarliestThreatSec = plan.EarliestThreatSec,
        PathLengthYalms = plan.PathLengthYalms,
        EstimatedTravelSec = plan.EstimatedTravelSec,
        UrgencyTier = plan.UrgencyTier,
        Urgency01 = plan.Urgency01,
        RequiredMoveDistanceYalms = plan.RequiredMoveDistanceYalms,
        PreferredSlidecastDir = plan.PreferredSlidecastDir,
        StayedInStationAnchor = plan.StayedInStationAnchor,
        HasStochasticPrior = plan.HasStochasticPrior,
        StochasticMoveProb = plan.StochasticMoveProb,
        StochasticMoveDistanceP95Yalms = plan.StochasticMoveDistanceP95Yalms,
        StochasticMoveDemandCvarGcds = plan.StochasticMoveDemandCvarGcds,
        StochasticStationDwellProb = plan.StochasticStationDwellProb,
        ExpectedInstantDemandMeanGcds = plan.ExpectedInstantDemandMeanGcds,
        TargetPoint = plan.TargetPointXZ,
        NextWaypoint = plan.NextWaypointXZ,
        WaypointCount = plan.NeedsMove ? stage0WaypointCount : 0,
        HasSippWait = plan.HasSippWait,
        WaitPoint = plan.WaitPointXZ,
        WaitDurationSec = plan.WaitDurationSec,
        TimeUntilMandatoryMoveSec = plan.TimeUntilMandatoryMoveSec,
        MustInterruptCast = plan.MustInterruptCast,
        WantAntiKnockback = plan.WantAntiKnockback,
        WantSprint = plan.WantSprint,
        Tier = plan.Tier,
        TargetMinHazardSdf = plan.TargetMinHazardSdf,
        EvaluatedCandidates = plan.EvaluatedCandidates,
        ExpandedSippNodes = plan.ExpandedSippNodes,
        NarrowGapRetries = plan.NarrowGapRetries,
        ElapsedMicroseconds = plan.SolveDurationMicroseconds,
        UsedAftermathCandidate = plan.UsedAftermathCandidate,
        Stage1CostToGoYalms = plan.Stage1CostToGoYalms,
        SatisfiedHardConstraintCount = plan.SatisfiedHardConstraintCount,
        TotalHardConstraintCount = plan.TotalHardConstraintCount,
        CombatValueCost = plan.CombatValueCost,
        PlannedMobility = plan.PlannedMobility
    };

    internal static SolverResult BuildResultFromPlan(
        CommittedTrajectoryPlan plan,
        in RealtimeGuardDecision guard,
        in SolverPlayerState player,
        float nowSec)
    {
        var stage0Count = plan.GetStage0SegmentCount();
        var planNeedsMove = guard.NeedsMove || plan.PlanNeedsMove;
        var target = stage0Count > 0 && planNeedsMove
            ? plan.Segments[stage0Count - 1].EndXZ
            : plan.TargetPointXZ;
        var elapsedSec = MathF.Max(0f, nowSec - plan.SolvedAtSec);
        var hasFinitePlanDeadline = float.IsFinite(plan.EarliestThreatSec)
            || float.IsFinite(plan.SlackToDeadlineSec)
            || plan.Regime == CasterMovementRegime.EmergencyBreak;
        var timeUntilMandatory = guard.ForceCancelCast
            ? 0f
            : (float.IsFinite(plan.TimeUntilMandatoryMoveSec)
                ? MathF.Max(0f, plan.TimeUntilMandatoryMoveSec - elapsedSec)
                : (guard.NeedsMove && hasFinitePlanDeadline ? 0f : float.PositiveInfinity));
        var slackSec = float.IsFinite(plan.SlackToDeadlineSec)
            ? plan.SlackToDeadlineSec - elapsedSec
            : float.PositiveInfinity;
        var liveForceCancelCast = false;
        if (guard.NeedsMove && player.IsCasting && !player.SlidecastWindowActive)
        {
            const float SlidecastWindowSec = 0.45f;
            var castWaitSec = MathF.Max(0f, player.RemainingCastSec - SlidecastWindowSec);
            if (plan.Tier == SolveTier.Unavoidable)
            {
                liveForceCancelCast = true;
            }
            else if (float.IsFinite(slackSec) && slackSec < castWaitSec)
            {
                liveForceCancelCast = true;
            }
            else if (float.IsFinite(plan.EarliestThreatSec))
            {
                var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : 6.0f;
                var liveTravelSec = Vector2.Distance(player.Position, target) / speed;
                if ((plan.EarliestThreatSec - nowSec) < castWaitSec + liveTravelSec)
                    liveForceCancelCast = true;
            }
        }
        var forceCancelCast = guard.ForceCancelCast || liveForceCancelCast;
        var regime = forceCancelCast ? CasterMovementRegime.EmergencyBreak : plan.Regime;
        var emergencyAllowed = forceCancelCast || regime == CasterMovementRegime.EmergencyBreak || plan.Tier == SolveTier.Unavoidable;
        var castBlocksMove = player.IsCasting && !player.SlidecastWindowActive && !emergencyAllowed;
        // M-01: TrackingCommittedPlan 下以 guard.NeedsMove 为当帧唯一移动权威，禁止 || plan.NeedsMove 覆写，
        // 并在停止/等待帧将 NextWaypoint 保持在玩家当前位置，绝不回退 plan.Segments[0].EndXZ。
        var needsMove = guard.NeedsMove && !castBlocksMove;
        var movePermittedNow = (guard.NeedsMove || forceCancelCast) && !castBlocksMove;
        var nextWp = needsMove ? guard.TargetPointXZ : player.Position;
        if (!planNeedsMove)
            target = player.Position;
        var liveRemainingDist = Vector2.Distance(player.Position, target);
        var requiredMoveDist = !planNeedsMove
            ? 0f
            : (!guard.NeedsMove || stage0Count <= 1
                ? liveRemainingDist
                : MathF.Max(liveRemainingDist, plan.RequiredMoveDistanceYalms));

        var urgencyTier = plan.UrgencyTier;
        var urgency01 = plan.Urgency01;
        if (!planNeedsMove)
        {
            urgencyTier = GuideUrgencyTier.None;
            urgency01 = 0f;
        }
        else if (!needsMove)
        {
            urgencyTier = GuideUrgencyTier.PreviewHold;
        }
        else if (forceCancelCast && urgencyTier < GuideUrgencyTier.Critical)
        {
            urgencyTier = GuideUrgencyTier.Critical;
            urgency01 = MathF.Max(urgency01, 0.9f);
        }

        var effectiveTimeUntilMandatory = forceCancelCast ? 0f : timeUntilMandatory;

        return new SolverResult
        {
            NeedsMove = needsMove,
            PlanNeedsMove = planNeedsMove,
            MovePermittedNow = movePermittedNow,
            Regime = regime,
            SlidecastStepsPlanned = plan.SlidecastStepsPlanned,
            SlackToDeadlineSec = slackSec,
            EarliestThreatSec = plan.EarliestThreatSec,
            PathLengthYalms = plan.PathLengthYalms,
            EstimatedTravelSec = plan.EstimatedTravelSec,
            UrgencyTier = urgencyTier,
            Urgency01 = urgency01,
            RequiredMoveDistanceYalms = requiredMoveDist,
            PreferredSlidecastDir = plan.PreferredSlidecastDir,
            StayedInStationAnchor = plan.StayedInStationAnchor,
            HasStochasticPrior = plan.HasStochasticPrior,
            StochasticMoveProb = plan.StochasticMoveProb,
            StochasticMoveDistanceP95Yalms = plan.StochasticMoveDistanceP95Yalms,
            StochasticMoveDemandCvarGcds = plan.StochasticMoveDemandCvarGcds,
            StochasticStationDwellProb = plan.StochasticStationDwellProb,
            ExpectedInstantDemandMeanGcds = plan.ExpectedInstantDemandMeanGcds,
            TargetPoint = target,
            NextWaypoint = needsMove ? nextWp : player.Position,
            WaypointCount = needsMove ? stage0Count : 0,
            HasSippWait = plan.HasSippWait,
            WaitPoint = plan.WaitPointXZ,
            WaitDurationSec = plan.WaitDurationSec,
            TimeUntilMandatoryMoveSec = effectiveTimeUntilMandatory,
            MustInterruptCast = forceCancelCast || plan.MustInterruptCast,
            WantAntiKnockback = guard.WantAntiKnockback || plan.WantAntiKnockback,
            WantSprint = guard.WantSprint || plan.WantSprint,
            Tier = plan.Tier,
            TargetMinHazardSdf = plan.TargetMinHazardSdf,
            EvaluatedCandidates = plan.EvaluatedCandidates,
            ExpandedSippNodes = plan.ExpandedSippNodes,
            NarrowGapRetries = plan.NarrowGapRetries,
            ElapsedMicroseconds = plan.SolveDurationMicroseconds,
            UsedAftermathCandidate = plan.UsedAftermathCandidate,
            Stage1CostToGoYalms = plan.Stage1CostToGoYalms,
            SatisfiedHardConstraintCount = plan.SatisfiedHardConstraintCount,
            TotalHardConstraintCount = plan.TotalHardConstraintCount,
            CombatValueCost = plan.CombatValueCost,
            PlannedMobility = plan.PlannedMobility
        };
    }

    private void CopyPlanDiagnostics(CommittedTrajectoryPlan plan)
    {
        var sc = Math.Min(plan.SegmentCount, _lastSegments.Length);
        if (sc > 0)
            Array.Copy(plan.Segments, _lastSegments, sc);
        _lastSegmentCount = sc;
        LastHasActiveTransitionAction = plan.HasActiveTransitionAction;
        LastActiveTransitionSegment = plan.HasActiveTransitionAction ? plan.ActiveTransitionSegment : default;

        // 保持 LastWaypoints 仅包含 Stage 0 航点，避免后续虚线前瞻污染旧调用方。
        var stage0Count = plan.GetStage0SegmentCount();
        var wc = 0;
        if (plan.PlanNeedsMove)
        {
            for (var i = 0; i < stage0Count && wc < _lastWaypoints.Length; i++)
            {
                ref readonly var seg = ref plan.Segments[i];
                if (seg.MoveMode == TrajectoryMoveMode.Stop)
                    continue;
                if (seg.MoveMode == TrajectoryMoveMode.Wait && wc > 0 && Vector2.DistanceSquared(_lastWaypoints[wc - 1], seg.EndXZ) <= 1e-6f)
                    continue;
                _lastWaypoints[wc++] = seg.EndXZ;
            }
        }
        _lastWaypointCount = wc;

        var cc = Math.Min(plan.CorridorCenterCount, _lastCorridorCenters.Length);
        if (cc > 0)
            Array.Copy(plan.CorridorCenters, _lastCorridorCenters, cc);
        _lastCorridorCenterCount = cc;
    }
}
