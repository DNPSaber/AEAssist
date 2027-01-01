using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Movement;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Mechanics;

/// <summary>单帧战术执行桥接的只读结果摘要（供非计划吃伤统计与诊断读取）。</summary>
public readonly struct TacticalActuationFrameResult
{
    /// <summary>本帧是否接管移动控制。</summary>
    public bool TakeoverActive { get; init; }
    /// <summary>本帧接管移动控制的原因。</summary>
    public MechanicsTakeoverReason TakeoverReason { get; init; }
    /// <summary>本帧是否处于静止/热病/加速度炸弹急停锁。</summary>
    public bool StillnessEnforced { get; init; }
    /// <summary>本帧发布的世界提示是否要求暂停读条。</summary>
    public bool HoldCasts { get; init; }
}

/// <summary>
/// 战术双通道执行瘦门面（单线程、热路径零堆分配）：
/// 依次编排 5 个正交 Actuation Systems（<see cref="StopAndGuardGateSystem"/> → <see cref="MobilityFsmSystem"/> →
/// <see cref="SprintReservationSystem"/> → <see cref="WalkAndFacingArbiterSystem"/> → <see cref="WorldHintsAndEdgeLogSystem"/>），
/// 跨帧会话状态全部显式封装在纯值状态结构体中。
/// </summary>
public sealed class TacticalActuationBridge
{
    /// <summary>机制协调器提交非阻塞冲刺预约时使用的稳定来源标识。</summary>
    internal const string MechanicsSprintSource = SprintReservationSystem.MechanicsSprintSource;
    /// <summary>预转向容差弧度。</summary>
    internal const float PreFacingToleranceRad = MobilityFsmSystem.PreFacingToleranceRad;

    private const float KnockbackTakeoverLeadSec = 2.5f;
    private const float SafetyProbeHorizonSec = 1.5f;

    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly MechanicsWorldHintsChannel _hintsChannel;
    private readonly MechanicsActuationCoordinator? _actuationCoordinator;
    private readonly MovementArbiter? _movementArbiter;
    private readonly CombatTimelineService? _timelineSnapshot;
    private readonly IServiceProvider? _services;

    private readonly Func<Vector3, bool> _positionSafeProbe;
    private readonly Func<Vector3, Vector3, bool, bool> _slideDashSafeProbe;
    private readonly Func<Vector3, Vector3, bool> _blinkDashSafeProbe;
    private readonly Func<Vector3, bool> _guardPositionSafeProbe;
    private readonly Func<Vector3, Vector3, float, Vector3> _targetDashDestResolver;

    // 探针专用最新帧只读引用（由 Execute 同帧更新，避免捕获闭包分配）。
    private CombatObjectiveBuilder? _probeObjectiveBuilder;
    private TacticalPlannerRuntime? _probePlannerRuntime;
    private EncounterMechanicSink? _probeSink;
    private CombatObjectiveFrameOutput _probeObjective;
    private WalkableDomain _probeDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
    private float _probeSampledSec;
    private float _probeSafetyMargin = 0.25f;
    private float _probeHorizonSec = SafetyProbeHorizonSec;
    private float _probeSnapshotCushionSec;

    private ICombatRoutineService? _combatRoutine;
    private ICombatRoutineService? _combatRoutineOverride;
    private CombatScheduler? _combatSchedulerOverride;
    private bool _probesRegistered;

    // 显式外置的 5 份纯值会话状态。
    private MobilitySessionState _mobilityState = MobilitySessionState.CreateDefault();
    private SprintSessionState _sprintState;
    private StationDwellState _stationDwellState;
    private FreezingOrbitState _freezingOrbitState;
    private TrustLogEdgeState _logState = new()
    {
        LastDutyKey = string.Empty,
        LastActiveModule = string.Empty,
        LastStageId = string.Empty
    };

    /// <summary>构造战术双通道执行门面。</summary>
    public TacticalActuationBridge(
        Configuration configuration,
        EncounterHost encounterHost,
        MechanicsWorldHintsChannel hintsChannel,
        MechanicsActuationCoordinator? actuationCoordinator = null,
        MovementArbiter? movementArbiter = null,
        CombatTimelineService? timelineSnapshot = null,
        IServiceProvider? services = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _encounterHost = encounterHost ?? throw new ArgumentNullException(nameof(encounterHost));
        _hintsChannel = hintsChannel ?? throw new ArgumentNullException(nameof(hintsChannel));
        _actuationCoordinator = actuationCoordinator;
        _movementArbiter = movementArbiter;
        _timelineSnapshot = timelineSnapshot;
        _services = services;
        _positionSafeProbe = ProbeIsPositionSafe;
        _slideDashSafeProbe = ProbeIsSlideDashSafe;
        _blinkDashSafeProbe = ProbeIsBlinkDashSafe;
        _guardPositionSafeProbe = ProbeGuardIsPositionSafe;
        _targetDashDestResolver = ResolveWallSafeTargetDashDestination;
    }

    internal void ObserveDisplacementBeforeSolve(
        in CombatFrame frame,
        in PerceptionFrameSnapshot perception,
        in CombatObjectiveFrameOutput objective,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards)
    {
        if (_actuationCoordinator is not { } coordinator
            || (!coordinator.HasDisplacementExpectation && !coordinator.LastDisplacementReanchorAllowed))
            return;

        coordinator.ObservePendingMovementFailure(in frame);
        if (!coordinator.HasDisplacementExpectation && !coordinator.LastDisplacementReanchorAllowed)
            return;

        var player = perception.PlayerXZ;
        var now = perception.NowSec;
        var coop = _configuration.Mechanics.Coop;
        var walkable = perception.Domain.ContainsWalkable(player, now);
        var safe = walkable && !objective.PlayerState.TraversalState.IsAirborneOrLocked
            && WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(
                activeHazards, player, now, now + 0.65f, coop.SafetyMarginYalms, coop.SnapshotCushionSec) >= 0f
            && WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(
                futureHazards, player, now, now + 0.65f, coop.SafetyMarginYalms, coop.SnapshotCushionSec) >= 0f;
        coordinator.ObserveDisplacement(perception.NowMs, unchecked((long)frame.Header.RuntimeSessionId),
            coordinator.MobilityGeneration, player, walkable, safe, objective.HasActiveUnexemptLocalKnockback);
    }

    /// <summary>最近一帧提交给 <see cref="MovementArbiter"/> 的微移动与锁向请求。</summary>
    public MicroMovementRequest LatestMicroRequest { get; private set; } = MicroMovementRequest.None;
    /// <summary>最近一帧是否接管移动控制。</summary>
    public bool LastTakeoverActive { get; private set; }
    /// <summary>最近一帧接管移动控制原因。</summary>
    public MechanicsTakeoverReason LastTakeoverReason { get; private set; } = MechanicsTakeoverReason.None;
    /// <summary>最近一帧下发的冲刺预约请求。</summary>
    public SprintScheduleRequest? LastSprintRequest => _sprintState.LastRequest;
    /// <summary>最近一帧下发的离散位移调度请求。</summary>
    public MobilityScheduleRequest? LastMobilityRequest => _mobilityState.LastRequest;
    /// <summary>是否正在等待离散位移预转向对齐。</summary>
    public bool IsAwaitingMobilityPreFacing => _mobilityState.IsAwaitingPreFacing;
    /// <summary>是否处于延迟位移执行等待期。</summary>
    public bool IsDelayingMobilityExecution => _mobilityState.IsDelayingExecution;
    /// <summary>当前挂起的延迟位移计划。</summary>
    public PlannedMobilityAction PendingDelayedMobility => _mobilityState.PendingDelayedMobility;
    /// <summary>最近一次位移归属观测结果（仅匹配落点且安全时允许重锚）。</summary>
    public DisplacementAttributionOutcome LastDisplacementOutcome => _actuationCoordinator?.LastDisplacementOutcome ?? DisplacementAttributionOutcome.None;
    /// <summary>当前是否允许按实测位置重锚。</summary>
    public bool LastDisplacementReanchorAllowed => _actuationCoordinator?.LastDisplacementReanchorAllowed ?? false;
    /// <summary>允许重锚时使用的实测位置 XZ。</summary>
    public Vector2 LastDisplacementReanchorPositionXZ => _actuationCoordinator?.LastDisplacementReanchorPositionXZ ?? default;
    /// <summary>当前位移归属阶段。</summary>
    public DisplacementAttributionPhase DisplacementPhase => _actuationCoordinator?.DisplacementPhase ?? DisplacementAttributionPhase.None;
    /// <summary>是否仍跟踪在途位移预期。</summary>
    public bool HasDisplacementExpectation => _actuationCoordinator?.HasDisplacementExpectation ?? false;

    internal void SetCombatRoutineServiceForTest(ICombatRoutineService? combatRoutine)
    {
        _combatRoutineOverride = combatRoutine;
        _combatRoutine = combatRoutine;
    }

    internal void SetCombatSchedulerForTest(CombatScheduler? scheduler) => _combatSchedulerOverride = scheduler;

    internal bool IsCombatRoutineEnabled() => ResolveCombatRoutineService()?.IsEnabled != false;

    /// <summary>处理控制移动开关由开转关时的即时释放。</summary>
    public void HandleControlMovementDisabled()
    {
        _freezingOrbitState.Reset();
        LatestMicroRequest = MicroMovementRequest.None;
        _hintsChannel.Deactivate();
        SprintReservationSystem.Cancel(ref _sprintState, ResolveCachedCombatRoutineService());
        MobilityFsmSystem.CancelAll(ref _mobilityState, _actuationCoordinator, _combatSchedulerOverride);
        _probesRegistered = false;
        LastTakeoverActive = false;
        LastTakeoverReason = MechanicsTakeoverReason.VisualAssistOnly;
    }

    /// <summary>切区/团灭/脱战复位瞬态执行状态。</summary>
    public void ResetTransient()
    {
        _actuationCoordinator?.Reset();
        _stationDwellState.Reset();
        _freezingOrbitState.Reset();
        _logState.PrevNeedsMove = false;
        _sprintState.PrevWantSprint = false;
        MobilityFsmSystem.CancelAll(ref _mobilityState, _actuationCoordinator, _combatSchedulerOverride);
        _mobilityState.LastObservedConfirmedActionId = 0u;
        _mobilityState.LastObservedConfirmedAtMs = long.MinValue;
        _mobilityState.LocalDedupUntilMs = long.MinValue;
    }

    /// <summary>在跳帧或不可执行帧立即释放移动意图、冲刺/位移预约与世界提示通道。</summary>
    public void ClearForUnavailableFrame(bool resetActuationCoordinator)
    {
        _freezingOrbitState.Reset();
        LatestMicroRequest = MicroMovementRequest.None;
        LastTakeoverActive = false;
        LastTakeoverReason = MechanicsTakeoverReason.None;
        _probesRegistered = false;
        _logState.ResetContextEdge();
        _hintsChannel.Deactivate();
        SprintReservationSystem.Cancel(ref _sprintState, ResolveCachedCombatRoutineService());
        MobilityFsmSystem.CancelAll(ref _mobilityState, _actuationCoordinator, _combatSchedulerOverride);
        if (resetActuationCoordinator)
            _actuationCoordinator?.Reset();
    }

    /// <summary>停用并释放全部执行通道与日志状态。</summary>
    public void DeactivateAndRelease()
    {
        _stationDwellState.Reset();
        _freezingOrbitState.Reset();
        _logState.ResetAll();
        _probesRegistered = false;
        _probeObjectiveBuilder = null;
        _probePlannerRuntime = null;
        _probeSink = null;
        _probeObjective = default;
        _probeDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
        _probeHorizonSec = SafetyProbeHorizonSec;
        _probeSnapshotCushionSec = 0f;
        LatestMicroRequest = MicroMovementRequest.None;
        LastTakeoverActive = false;
        LastTakeoverReason = MechanicsTakeoverReason.None;
        SprintReservationSystem.Cancel(ref _sprintState, ResolveCachedCombatRoutineService());
        MobilityFsmSystem.CancelAll(ref _mobilityState, _actuationCoordinator, _combatSchedulerOverride);
        _hintsChannel.Deactivate();
        _actuationCoordinator?.Reset();
    }

    /// <summary>执行单帧双通道战术输出（无状态兼容重载）。</summary>
    public TacticalActuationFrameResult Execute(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        in PerceptionFrameSnapshot perception,
        CombatObjectiveBuilder objectiveBuilder,
        in CombatObjectiveFrameOutput objective,
        TacticalPlannerRuntime plannerRuntime,
        in TacticalSolveFrameOutput solveOut,
        bool controlMove,
        bool isCombatPaused,
        bool isCombatStopped)
    {
        var freezingPreferredDir = Vector2.Zero;
        return Execute(
            in frame,
            perceptionPipeline,
            in perception,
            objectiveBuilder,
            in objective,
            plannerRuntime,
            in solveOut,
            controlMove,
            isCombatPaused,
            isCombatStopped,
            ref freezingPreferredDir);
    }

    /// <summary>执行单帧双通道战术输出（支持持久化冻结防冻移动方向）。</summary>
    public TacticalActuationFrameResult Execute(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        in PerceptionFrameSnapshot perception,
        CombatObjectiveBuilder objectiveBuilder,
        in CombatObjectiveFrameOutput objective,
        TacticalPlannerRuntime plannerRuntime,
        in TacticalSolveFrameOutput solveOut,
        bool controlMove,
        bool isCombatPaused,
        bool isCombatStopped,
        ref Vector2 freezingPreferredDir)
    {
        var settings = _configuration.Mechanics;
        var sink = perceptionPipeline.Sink;
        var nowSec = perception.NowSec;
        var nowMs = perception.NowMs;
        var playerPos3D = perception.PlayerPos3D;
        var playerXZ = perception.PlayerXZ;
        var arena = perception.Arena;
        var domain = solveOut.Domain;
        var result = solveOut.Result;
        var goal = objective.SolverGoal;
        var activeHazards = objectiveBuilder.ResolvedHazards;
        var rawActiveHazards = objectiveBuilder.MergedHazards;
        var futureHazards = plannerRuntime.LastFutureHazards;
        var forbiddenArcs = objectiveBuilder.ForbiddenArcs;
        var latencyBudget = new LatencyBudgetModel(settings.NetworkLatencyCapMs, hasRttSample: true);
        var modeTag = controlMove ? "takeover" : "assist_only";

        var probeSolverCfg = settings.Coop.ToSolverConfig();
        _probeObjectiveBuilder = objectiveBuilder;
        _probePlannerRuntime = plannerRuntime;
        _probeSink = sink;
        _probeObjective = objective;
        _probeDomain = domain;
        _probeSampledSec = nowSec;
        _probeSafetyMargin = settings.Coop.SafetyMarginYalms;
        _probeHorizonSec = MathF.Max(SafetyProbeHorizonSec, probeSolverCfg.L0HorizonSafeSec);
        _probeSnapshotCushionSec = probeSolverCfg.SnapshotCushionSec;

        // 0. 单线程非平面执行协调器。
        MechanicsActuationOutput actuationOut = default;
        if (_actuationCoordinator is not null)
        {
            var curTargetId = frame.CurrentTarget.ObjectId;
            var curTargetDataId = curTargetId is > 0UL && FrameQuery.TryFindEntity(frame, curTargetId.Value, out var curTargetEnt)
                ? curTargetEnt.DataId
                : 0u;
            var gcdRemMs = frame.ExecutionWindow.GcdRemainingMs is { } gr && gr > 0L ? (float)gr : 0f;
            var actInput = new MechanicsActuationFrameInput
            {
                NowMs = nowMs,
                NowSec = nowSec,
                EstimatedRttMs = settings.NetworkLatencyCapMs,
                PlayerPos3D = playerPos3D,
                PlayerObjectId = frame.Player.ObjectId,
                CurrentTargetObjectId = curTargetId,
                CurrentTargetDataId = curTargetDataId,
                IsPlayerCasting = objective.IsCasting,
                IsActionsSuppressed = sink.SuppressActions,
                ImminentSpecialMode = sink.ImminentSpecialMode,
                ControlMovement = controlMove,
                AutoInteractInCombat = settings.Enabled && settings.AutoInteractInCombat,
                AutoUseMechanicDutyActions = settings.Enabled && settings.AutoUseMechanicDutyActions,
                IsUserManualOverride = _movementArbiter?.Owner == MovementOwner.UserManualOverride,
                IsInTransitLockout = _movementArbiter?.IsInTransitLockout == true || objective.PlayerState.TraversalState.IsAirborneOrLocked,
                LastTransitLandedAtMs = _movementArbiter?.LastTransitLandedAtMs ?? 0L,
                HasActiveTransition = plannerRuntime.LastHasActiveTransitionAction,
                ActiveTransitionSegment = plannerRuntime.LastActiveTransitionSegment,
                TraversalState = objective.PlayerState.TraversalState,
                GcdRemainingMs = gcdRemMs
            };
            actuationOut = _actuationCoordinator.Update(in actInput);
        }

        // 更新通用驻留锚点离区计时。
        var stationResetRadius = perception.ActiveStationRadiusYalms > 0f ? perception.ActiveStationRadiusYalms + 0.15f : 3.0f;
        var stationDisplacedDurationMs = _stationDwellState.Update(
            perception.HasActiveStationAnchor,
            playerXZ,
            perception.ActiveStationCenterXZ,
            stationResetRadius,
            nowMs);

        // System 1：急停门控系统。
        var effectiveStillness = objective.EffectiveStillness;
        var gate = StopAndGuardGateSystem.Evaluate(
            in effectiveStillness,
            sink.ImminentSpecialMode,
            sink.SuppressActions,
            plannerRuntime.LastGuardReason,
            nowSec,
            in latencyBudget,
            _movementArbiter);
        if (gate.EffectiveSpecialMode != WorldSpecialMode.Freezing)
        {
            freezingPreferredDir = Vector2.Zero;
            _freezingOrbitState.Reset();
        }
        else if (freezingPreferredDir.LengthSquared() < 1e-4f)
        {
            // 调用方显式清空方向（含首次进入冻结）时同步复位局部绕圈圆心。
            _freezingOrbitState.Reset();
        }
        else if (!_freezingOrbitState.HasOrbitAnchor)
        {
            _freezingOrbitState.PreferredDir = freezingPreferredDir;
        }

        // System 2：离散位移状态机系统。
        if (_actuationCoordinator is not null
            && _actuationCoordinator.LastConfirmedMobilityActionId == 0u
            && _mobilityState.LastObservedConfirmedActionId != 0u)
        {
            _mobilityState.LastObservedConfirmedActionId = 0u;
            _mobilityState.LastObservedConfirmedAtMs = long.MinValue;
            _mobilityState.LocalDedupUntilMs = long.MinValue;
        }
        var suppressKbDrivenMoveResources = objective.AntiKnockbackPlan == AntiKnockbackPlanMode.PlanAUseAntiKnockback
            && objective.EffectiveNextKnockbackInSec is { } kbRemSec
            && float.IsFinite(kbRemSec)
            && kbRemSec > Actions.FrameworkActionDecision.AntiKnockbackConfirmWindowSec
            && activeHazards.IsEmpty
            && !objective.GoalIsMandatory;
        var effectiveLockedFacingRad = solveOut.EffectiveLockedFacingRad;
        var inPostManualMobilitySettle = _movementArbiter?.IsInPostManualWindow(nowSec, MobilityFsmSystem.PostManualSettleSec) == true;
        var inPostManualTeleportWindow = _movementArbiter?.IsInPostManualWindow(nowSec, WorldHintsAndEdgeLogSystem.PostManualTeleportSuppressSec) == true;
        MobilityFsmSystem.Process(
            ref _mobilityState,
            in frame,
            in perception,
            in objective,
            in result,
            in domain,
            objectiveBuilder.MobilityProbeHazards,
            futureHazards,
            forbiddenArcs,
            in latencyBudget,
            in gate,
            settings,
            controlMove,
            isCombatStopped,
            sink.SuppressActions,
            _actuationCoordinator,
            _combatSchedulerOverride,
            ref effectiveLockedFacingRad,
            out var mobilityRequestedPreFacing,
            out var holdPositionForPreFacing,
            suppressKbDrivenMobility: suppressKbDrivenMoveResources,
            inPostManualSettle: inPostManualMobilitySettle);

        var inMobilityPostSubmitSlide = _mobilityState.LastObservedConfirmedActionId != 0u
            && nowMs < _mobilityState.LocalDedupUntilMs;
        var hasOptionalFreeWeaveMobility = _mobilityState.LastRequest is { RequiresFreeWeave: true, IsSurvivalMandatory: false };
        var mobilityHandlingMoveNow = (_mobilityState.LastRequest.HasValue && !hasOptionalFreeWeaveMobility)
            || _mobilityState.IsAwaitingPreFacing
            || _mobilityState.IsDelayingExecution
            || inMobilityPostSubmitSlide;
        var mobilityRejectedByFsm = result.PlannedMobility.HasAction
            && !mobilityHandlingMoveNow
            && !hasOptionalFreeWeaveMobility;

        // 移动接管仲裁。
        var hasActiveHazardOrBranch = activeHazards.Length > 0
            || sink.ActiveBranchMask != 0
            || plannerRuntime.LastHasActiveTransitionAction
            || sink.Affordances.Length > 0;
        var playerState = objective.PlayerState;
        var takeoverReason = MechanicsTakeoverReason.None;
        var takeoverActive = !gate.StillnessEnforced && ShouldTakeOverMovement(
            controlMove,
            objective.IsTurretMode,
            in result,
            in goal,
            objective.GoalIsMandatory,
            playerXZ,
            in playerState,
            hasActiveHazardOrBranch,
            domain.Arena.IsUnbounded,
            effectiveLockedFacingRad,
            sink.Knockbacks,
            nowSec,
            perception.LocalPlayerSlot,
            out takeoverReason,
            suppressBlockableKnockbackBeyondSec: objective.SuppressBlockableKnockbackTakeoverBeyondSec,
            suppressPureWalkTakeover: !objective.IsCombatRangeApproach && !objective.IsCalmPositionalSteer && objective.IsMobilityReEngageOnly && !result.PlannedMobility.HasAction,
            isCombatRangeApproach: objective.IsCombatRangeApproach,
            isCalmPositionalSteer: objective.IsCalmPositionalSteer);
        LastTakeoverActive = takeoverActive;
        LastTakeoverReason = takeoverReason;

        // System 3：三档非阻塞冲刺预约系统。
        // 手动移动期间仅抑制 UptimeOptimization，但存在活跃危险/地火追踪/脚本疾跑诉求时仍允许 MandatoryHard / ContingencySafety 生存疾跑（支持手操风筝追尾地火）。
        var allowSprintDuringManual = activeHazards.Length > 0
            || sink.WantSprint
            || sink.HasActiveTrailingOrChasingHazard(nowSec);
        var sprintAllowed = controlMove
            && settings.AutoSprintEnabled
            && !isCombatStopped
            && (!gate.ManualOverrideActive || allowSprintDuringManual)
            && !perception.HasSprintStatus
            && !gate.SprintBlockedBySpecialMode
            && !mobilityHandlingMoveNow
            && !suppressKbDrivenMoveResources;
        var suppressUptimeSprint = gate.ManualOverrideActive
            || plannerRuntime.LastGuardReason == RealtimeGuardReason.TrackingDeviationFallback
            || objective.HasRecentMobilityAction
            || hasOptionalFreeWeaveMobility;
        SprintReservationSystem.Update(
            ref _sprintState,
            in frame,
            in result,
            in goal,
            objective.GoalIsMandatory,
            sink.WantSprint,
            sink.SuppressActions,
            plannerRuntime.LastSegments,
            nowSec,
            nowMs,
            perception.InCombat,
            objective.IsTurretMode,
            isCombatPaused,
            settings.AutoSprintEnabled,
            sprintAllowed,
            takeoverActive,
            _mobilityState.IsDelayingExecution,
            objective.IsMobilityReEngageOnly,
            objective.IsCombatRangeApproach,
            objective.IsSoftChoreographyDrift || objective.IsCalmPositionalSteer,
            HasUpcomingSprintReservation(in frame, perception.CurrentStageId),
            playerXZ,
            ResolveCombatRoutineService(),
            suppressUptimeSprint,
            mobilityRejectedByFsm);

        // System 4：步行与锁向仲裁系统。
        LatestMicroRequest = WalkAndFacingArbiterSystem.BuildMicroRequest(
            in perception,
            in objective,
            in solveOut,
            in domain,
            activeHazards,
            forbiddenArcs,
            in latencyBudget,
            in gate,
            in actuationOut,
            controlMove,
            takeoverActive,
            hasActiveHazardOrBranch,
            sink.ActiveBranchMask != 0,
            mobilityRequestedPreFacing,
            holdPositionForPreFacing,
            effectiveLockedFacingRad,
            settings.Coop.SafetyMarginYalms,
            ref _freezingOrbitState);
        if (gate.EffectiveSpecialMode == WorldSpecialMode.Freezing)
            freezingPreferredDir = _freezingOrbitState.PreferredDir;

        // System 5：日志边沿记录与世界提示发布系统。
        WorldHintsAndEdgeLogSystem.LogMoveAndContextEdges(
            ref _logState,
            _encounterHost,
            perceptionPipeline.ArenaGate,
            in perception,
            in arena,
            in result,
            activeHazards,
            objectiveBuilder.MergedHazardMeta,
            modeTag,
            takeoverReason,
            _movementArbiter?.Owner.ToString(),
            gate.StillnessEnforced);
        var positionalFeedbackForLog = objective.MeleePositionalFeedback;
        WorldHintsAndEdgeLogSystem.LogPositionalPlanEdge(
            ref _logState,
            in positionalFeedbackForLog,
            objective.IsCalmPositionalSteer);

        if (controlMove)
        {
            var isNonHazardApproachOrDrift = (objective.IsCombatRangeApproach
                    || objective.IsSoftChoreographyDrift
                    || objective.IsCalmPositionalSteer
                    || objective.IsMobilityReEngageOnly)
                && !hasActiveHazardOrBranch
                && !objective.GoalIsMandatory
                && !effectiveLockedFacingRad.HasValue;
            var hintsCtx = WorldHintsAndEdgeLogSystem.BuildHintsContext(
                in frame,
                perceptionPipeline,
                in perception,
                in objective,
                in solveOut,
                sink,
                objectiveBuilder.MobilityProbeHazards,
                rawActiveHazards,
                futureHazards,
                in gate,
                in probeSolverCfg,
                settings.Coop.SafetyMarginYalms,
                takeoverActive,
                isNonHazardApproachOrDrift,
                stationDisplacedDurationMs,
                3_000L,
                5_000L,
                5_000L,
                null,
                inPostManualTeleportWindow: inPostManualTeleportWindow,
                allowPartyStackTeleport: settings.MobilityPolicy != MobilityExecutionPolicy.Disabled && !isCombatStopped && !isCombatPaused
                    && (!objective.EffectiveGoal.IsPartyStack || _movementArbiter?.HasLiveManualInput() != true),
                autoWalking: LatestMicroRequest.IsActive && _movementArbiter is
                    { Owner: MovementOwner.MicroSolver, IsAutoDriving: true, LastDecision.LocalMovementActive: true });

            if (!_probesRegistered)
            {
                _hintsChannel.SetSolverGeometrySafetyProbes(
                    _positionSafeProbe,
                    _slideDashSafeProbe,
                    _guardPositionSafeProbe,
                    _blinkDashSafeProbe,
                    _targetDashDestResolver);
                _probesRegistered = true;
            }

            _hintsChannel.PublishFromSolver(
                in result,
                in hintsCtx,
                plannerRuntime.LastSegments,
                sink.PriorityTarget,
                sink.ForbiddenTargets,
                sink.ForbidAllTargets);
            if (actuationOut.RequestHoldCasts && !_hintsChannel.LatestOutput.HoldCasts)
            {
                var held = _hintsChannel.LatestOutput with { HoldCasts = true };
                _hintsChannel.Publish(in held, nowMs, sink.PriorityTarget, sink.ForbiddenTargets, sink.ForbidAllTargets);
            }
        }
        else
        {
            _hintsChannel.Deactivate();
        }

        return new TacticalActuationFrameResult
        {
            TakeoverActive = takeoverActive,
            TakeoverReason = takeoverReason,
            StillnessEnforced = gate.StillnessEnforced,
            HoldCasts = _hintsChannel.LatestOutput.HoldCasts
        };
    }

    internal static bool ShouldTakeOverMovement(
        bool controlMove,
        bool isTurretMode,
        in SolverResult result,
        in GoalSpec goal,
        bool goalIsMandatory,
        Vector2 playerXZ,
        in SolverPlayerState playerState,
        bool hasActiveHazardOrBranch,
        bool isUnboundedArena,
        float? lockedFacingRad,
        ReadOnlySpan<KinematicsSpec> knockbacks,
        float nowSec,
        int localPlayerSlot,
        out MechanicsTakeoverReason reason,
        float suppressBlockableKnockbackBeyondSec = float.PositiveInfinity,
        bool suppressPureWalkTakeover = false,
        bool isCombatRangeApproach = false,
        bool isCalmPositionalSteer = false)
    {
        if (!controlMove)
        {
            reason = MechanicsTakeoverReason.VisualAssistOnly;
            return false;
        }

        if (lockedFacingRad is { } locked && float.IsFinite(locked))
        {
            reason = MechanicsTakeoverReason.FacingLock;
            return true;
        }

        var movePermitted = !isTurretMode || result.MovePermittedNow;

        if (goalIsMandatory && !goal.IsSatisfiedAt(playerXZ, playerState.HasActiveStationAnchor) && movePermitted)
        {
            reason = MechanicsTakeoverReason.MandatoryGoal;
            return true;
        }

        var allowHazardTakeover = !suppressPureWalkTakeover
            && (hasActiveHazardOrBranch || !isUnboundedArena || goal.Kind != GoalKind.None || isCombatRangeApproach || isCalmPositionalSteer);
        if (allowHazardTakeover && movePermitted && result.NeedsMove && result.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined or SolveTier.Unavoidable)
        {
            if (!hasActiveHazardOrBranch && isCalmPositionalSteer)
                reason = MechanicsTakeoverReason.PositionalSteer;
            else if (!hasActiveHazardOrBranch && isCombatRangeApproach)
                reason = MechanicsTakeoverReason.CombatApproach;
            else
                reason = MechanicsTakeoverReason.HazardAvoidance;
            return true;
        }

        if (movePermitted && HasImminentUnexemptKnockback(knockbacks, in playerState, nowSec, localPlayerSlot, suppressBlockableKnockbackBeyondSec))
        {
            reason = MechanicsTakeoverReason.KnockbackPrePosition;
            return true;
        }

        reason = MechanicsTakeoverReason.None;
        return false;
    }

    internal static bool HasImminentUnexemptKnockback(
        ReadOnlySpan<KinematicsSpec> knockbacks,
        in SolverPlayerState playerState,
        float nowSec,
        int localPlayerSlot,
        float suppressBlockableKnockbackBeyondSec = float.PositiveInfinity)
    {
        for (var i = 0; i < knockbacks.Length; i++)
        {
            ref readonly var kb = ref knockbacks[i];
            if (!kb.TargetPartyMask.IsEmpty && !kb.TargetPartyMask.Has(localPlayerSlot))
                continue;

            var kbRemSec = kb.EndSec - nowSec;
            if (kbRemSec < 0f || kbRemSec > KnockbackTakeoverLeadSec)
                continue;

            if (kb.ImmuneCanNegate && kbRemSec > suppressBlockableKnockbackBeyondSec)
                continue;

            var state = KnockbackPreImage.EvaluateImmunityState(
                kb.ImmuneCanNegate,
                playerState.HasObservedAntiKnockbackImmunity,
                playerState.AntiKnockbackImmunityRemainingSec,
                kbRemSec,
                latencyBufferSec: 0.30f);
            if (state != KnockbackImmunityState.ImmuneCovered)
                return true;
        }

        return false;
    }

    internal static bool TryBuildSprintScheduleRequest(
        in CombatFrame frame,
        in SolverResult result,
        in GoalSpec goal,
        bool goalIsMandatory,
        bool sinkWantSprint,
        ReadOnlySpan<TrajectorySegment> trajectorySegments,
        float nowSec,
        long nowMs,
        bool inCombat,
        bool isTurretMode,
        bool hasTimelineOrStrategySprintReserve,
        out SprintScheduleRequest request) =>
        SprintReservationSystem.TryBuildSprintScheduleRequest(
            in frame, in result, in goal, goalIsMandatory, sinkWantSprint, trajectorySegments,
            nowSec, nowMs, inCombat, isTurretMode, hasTimelineOrStrategySprintReserve, out request);

    internal static bool IsSolverLeavingStationAnchor(
        in SolverResult result,
        Vector2 stationCenterXZ,
        float effectiveRadiusYalms) =>
        WorldHintsAndEdgeLogSystem.IsSolverLeavingStationAnchor(in result, stationCenterXZ, effectiveRadiusYalms);

    internal static bool IsSegmentSafeForTeleport(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float toSec,
        float margin) =>
        WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, ReadOnlySpan<HazardPrimitive>.Empty, startXZ, endXZ, fromSec, toSec, margin, snapshotCushionSec: 0f, isBlink: false);

    internal static bool IsSegmentSafeForTeleport(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float toSec,
        float margin,
        float snapshotCushionSec = 0f,
        bool isBlink = false) =>
        WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            in domain, hazards, futureHazards, startXZ, endXZ, fromSec, toSec, margin, snapshotCushionSec, isBlink);

    internal static float EvaluateMinHazardSdfOverWindow(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin,
        float snapshotCushionSec = 0f) =>
        WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(hazards, pointXZ, fromSec, toSec, margin, snapshotCushionSec);

    private ICombatRoutineService? ResolveCachedCombatRoutineService() =>
        _combatRoutineOverride ?? _combatRoutine;

    private ICombatRoutineService? ResolveCombatRoutineService() =>
        _combatRoutineOverride ?? (_combatRoutine ??= _services?.GetService<ICombatRoutineService>());

    private bool ProbeIsPositionSafe(Vector3 destination)
    {
        var dstXZ = new Vector2(destination.X, destination.Z);
        if (!_probeDomain.ContainsWalkable(dstXZ, _probeSampledSec))
            return false;

        var horizon = MathF.Max(SafetyProbeHorizonSec, _probeHorizonSec);
        if (!_probeDomain.ContainsWalkable(dstXZ, _probeSampledSec + horizon))
            return false;

        if (_probeObjectiveBuilder is null)
            return true;

        if (!WorldHintsAndEdgeLogSystem.AreMandatorySpatialConstraintsSatisfied(in _probeObjective, dstXZ, _probeSampledSec)
            || !WorldHintsAndEdgeLogSystem.AreActiveBranchesSatisfied(_probeSink, in _probeObjective, dstXZ))
        {
            return false;
        }

        var resolved = _probeObjectiveBuilder.MobilityProbeHazards;
        if (!WorldHintsAndEdgeLogSystem.IsKnockbackLaunchSafe(resolved, dstXZ, dstXZ, _probeSampledSec, _probeSampledSec + horizon, _probeSafetyMargin))
            return false;
        if (!resolved.IsEmpty
            && WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(resolved, dstXZ, _probeSampledSec, _probeSampledSec + horizon, _probeSafetyMargin, _probeSnapshotCushionSec) < 0f)
        {
            return false;
        }

        var future = _probePlannerRuntime is not null ? _probePlannerRuntime.LastFutureHazards : ReadOnlySpan<HazardPrimitive>.Empty;
        if (!WorldHintsAndEdgeLogSystem.IsKnockbackLaunchSafe(future, dstXZ, dstXZ, _probeSampledSec, _probeSampledSec + horizon, _probeSafetyMargin))
            return false;
        if (!future.IsEmpty
            && WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(future, dstXZ, _probeSampledSec, _probeSampledSec + horizon, _probeSafetyMargin, _probeSnapshotCushionSec) < 0f)
        {
            return false;
        }

        return true;
    }

    private Vector3 ResolveWallSafeTargetDashDestination(Vector3 playerPos, Vector3 targetPos, float targetHitboxRadius) =>
        MovementActionCatalog.ComputeWallSafeTargetDashDestination(
            playerPos,
            targetPos,
            targetHitboxRadius,
            in _probeDomain,
            _probeSampledSec);

    private bool ProbeGuardIsPositionSafe(Vector3 destination)
    {
        var dstXZ = new Vector2(destination.X, destination.Z);
        var landingToSec = _probeSampledSec + SafetyProbeHorizonSec;
        if (!_probeDomain.ContainsWalkable(dstXZ, _probeSampledSec)
            || !_probeDomain.ContainsWalkable(dstXZ, landingToSec))
        {
            return false;
        }

        if (_probeObjectiveBuilder is null)
            return true;

        var raw = _probeObjectiveBuilder.MergedHazards;
        return WorldHintsAndEdgeLogSystem.IsKnockbackLaunchSafe(raw, dstXZ, dstXZ, _probeSampledSec, landingToSec, _probeSafetyMargin)
            && WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(
                raw, dstXZ, _probeSampledSec, landingToSec, _probeSafetyMargin, _probeSnapshotCushionSec) >= 0f;
    }

    private bool ProbeIsSlideDashSafe(Vector3 from, Vector3 to, bool allowOccupiedCircleExit)
    {
        // Both sources must agree on a safe landing before any occupied circle can be ignored.
        if (allowOccupiedCircleExit && ProbeDashCore(from, to, isBlink: false, allowOccupiedCircleExit: true))
            return true;

        return ProbeDashCore(from, to, isBlink: false, allowOccupiedCircleExit: false);
    }

    private bool ProbeIsBlinkDashSafe(Vector3 from, Vector3 to) =>
        ProbeDashCore(from, to, isBlink: true, allowOccupiedCircleExit: false);

    private bool ProbeDashCore(Vector3 from, Vector3 to, bool isBlink, bool allowOccupiedCircleExit)
    {
        var fromXZ = new Vector2(from.X, from.Z);
        var toXZ = new Vector2(to.X, to.Z);
        var landingToSec = _probeSampledSec + SafetyProbeHorizonSec;
        if (!isBlink && _probeObjectiveBuilder is { } builder)
        {
            var raw = builder.MergedHazards;
            if (!raw.IsEmpty && !WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
                    in _probeDomain, raw, [], fromXZ, toXZ, _probeSampledSec, landingToSec,
                    _probeSafetyMargin, _probeSnapshotCushionSec, allowStrictSurvivalProgress: !allowOccupiedCircleExit,
                    allowOccupiedCircleExit: allowOccupiedCircleExit))
                return false;
        }

        var resolved = _probeObjectiveBuilder is null ? ReadOnlySpan<HazardPrimitive>.Empty : _probeObjectiveBuilder.MobilityProbeHazards;
        var future = _probePlannerRuntime is not null ? _probePlannerRuntime.LastFutureHazards : ReadOnlySpan<HazardPrimitive>.Empty;
        // 修复 P1 #5 与 Blink 豁免：直线滑行采用短穿越窗 + 1.5s 落点驻留窗，Blink 瞬移（缩地/回归）豁免中间段地面危险。
        if (!WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
                in _probeDomain,
                resolved,
                future,
                fromXZ,
                toXZ,
                _probeSampledSec,
                landingToSec,
                _probeSafetyMargin,
                _probeSnapshotCushionSec,
                isBlink: isBlink,
                allowStrictSurvivalProgress: !allowOccupiedCircleExit,
                allowOccupiedCircleExit: allowOccupiedCircleExit))
        {
            return false;
        }

        // S2：全职业突进/瞬移/回归实测执行门统一校验空间硬约束，严禁把玩家带离已满足的强制分摊/踩塔/分散区域。
        return _probeObjectiveBuilder is null
            || WorldHintsAndEdgeLogSystem.IsDisplacementDestinationAllowedBySpatialConstraints(
                in _probeObjective,
                _probeSink,
                fromXZ,
                toXZ,
                _probeSampledSec,
                allowProgressTowardUnsatisfied: true);
    }

    private bool HasUpcomingSprintReservation(in CombatFrame frame, string curStageId)
    {
        if (_timelineSnapshot?.Current is { } schedule)
        {
            var phaseState = _timelineSnapshot!.PhaseState;
            if (schedule.PhaseGraph is { Phases: { Count: > 0 } phases }
                && !string.IsNullOrWhiteSpace(phaseState.PhaseId)
                && phaseState.PhaseElapsedMs >= 0)
            {
                for (var i = 0; i < phases.Count; i++)
                {
                    var phase = phases[i];
                    if (!string.Equals(phase.Id, phaseState.PhaseId, StringComparison.Ordinal))
                        continue;
                    if (HasReservedSprintInTimelineEvents(phase.Events, phaseState.PhaseElapsedMs))
                        return true;
                    break;
                }
            }

            if (frame.Encounter.CombatElapsedMs is { } combatElapsedMs
                && combatElapsedMs >= 0
                && HasReservedSprintInTimelineEvents(schedule.Events, combatElapsedMs))
            {
                return true;
            }
        }

        var catalog = _encounterHost.ActiveStrategies;
        if (catalog.HasStrategies
            && (catalog.TryGetProfile(_encounterHost.ActiveStrategyId, out var profile)
                || (profile = catalog.DefaultProfile!) is not null)
            && profile.SprintWindows is { Count: > 0 } windows)
        {
            var elapsedMs = frame.Encounter.CombatElapsedMs ?? -1L;
            var phaseElapsedMs = _timelineSnapshot?.PhaseState.PhaseElapsedMs ?? -1L;
            for (var i = 0; i < windows.Count; i++)
            {
                var w = windows[i];
                if (!w.IsMandatory)
                    continue;

                long refElapsed;
                if (!string.IsNullOrWhiteSpace(w.PhaseId))
                {
                    if (!string.Equals(w.PhaseId, curStageId, StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(w.PhaseId, _timelineSnapshot?.PhaseState.PhaseId, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    refElapsed = phaseElapsedMs >= 0 ? phaseElapsedMs : elapsedMs;
                }
                else
                {
                    refElapsed = elapsedMs;
                }

                if (refElapsed < 0)
                    continue;

                var deltaMs = w.OffsetMs - refElapsed;
                if (deltaMs > 0L && deltaMs <= CombatScheduler.TimelineSprintReservationWindowMs)
                    return true;
            }
        }

        return false;
    }

    private static bool HasReservedSprintInTimelineEvents(IReadOnlyList<TimelineEncounterEvent> events, long elapsedMs)
    {
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.Skippable)
                continue;

            var isSprintEvent = false;
            var tags = ev.Tags;
            for (var t = 0; t < tags.Count; t++)
            {
                if (tags[t].Contains("sprint", StringComparison.OrdinalIgnoreCase))
                {
                    isSprintEvent = true;
                    break;
                }
            }

            if (!isSprintEvent)
                continue;

            var deltaMs = ev.OffsetMs - elapsedMs;
            if (deltaMs > 0L && deltaMs <= CombatScheduler.TimelineSprintReservationWindowMs)
                return true;
        }

        return false;
    }
}
