using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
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
/// 战术双通道执行桥接器（单线程、热路径零堆分配）：
/// 统一编排步行/面向/StopFlush（<see cref="MovementArbiter"/>）、非平面跳板与交互（<see cref="MechanicsActuationCoordinator"/>）、
/// 三档非阻塞冲刺调度、主动离散位移闭环（支持 <c>ExecuteAtSec &gt; nowSec</c> 延迟返场安全复核、
/// <c>RequiresPreFacing</c> 预转向容差门控与 <see cref="CombatScheduler.RequestMobilityActionScheduled"/>）以及
/// <see cref="MechanicsWorldHintsChannel"/> 发布与几何安全探针。
/// </summary>
public sealed class TacticalActuationBridge
{
    /// <summary>机制协调器提交非阻塞冲刺预约时使用的稳定来源标识。</summary>
    internal const string MechanicsSprintSource = "mechanics.sprint";

    /// <summary>前冲/后跳类位移技能施放前允许的最大朝向偏差容差（弧度，约 8.6°）。</summary>
    internal const float PreFacingToleranceRad = 0.15f;

    /// <summary>延迟返场执行前提前启动预转向的窗口（秒）。</summary>
    private const float DelayedPreFacingLeadSec = 0.35f;

    /// <summary>延迟返场到达触发时刻的容忍提前量（秒）。</summary>
    private const float ExecuteAtArrivalEpsilonSec = 0.03f;

    /// <summary>延迟返场计划过期超时宽限（秒）。</summary>
    private const float DelayedPlanExpiryGraceSec = 0.50f;

    /// <summary>位移到点复核落点安全性的最小驻留视野（秒）。</summary>
    private const float MobilityLandingSafetyHorizonSec = 0.65f;

    /// <summary>滑步线段安全复核视野（秒）。</summary>
    private const float MobilitySlideSegmentSafetyHorizonSec = 0.35f;

    private const float KnockbackTakeoverLeadSec = 2.5f;
    private const float MultiWavePreOpenDistanceYalms = 14.0f;
    private const float MultiWavePreOpenHorizonSec = 10.0f;
    private const float UptimeSprintMinDistanceYalms = 6.0f;
    private const float MovePlanEdgeDistanceYalms = 0.5f;
    private const float EmergencyArrivalToleranceYalms = 0.08f;
    private const float NormalMoveSpeedYalmsPerSec = 6.0f;
    private const float SprintMoveSpeedYalmsPerSec = 7.8f;
    private const float SafetyProbeHorizonSec = 1.5f;
    private const float EffectiveLeyLinesRadiusYalms = 2.85f;
    private const float LeyLinesDisplacedResetRadiusYalms = 3.0f;
    private const float LeyLinesCenterSafeHorizonSec = 1.5f;
    private const float MaxAetherialManipRangeYalms = 25.0f;
    private const float MinTeleportTriggerDistYalms = 4.0f;
    private const float MinTeleportGainYalms = 3.0f;
    private const float TeleportLandingLeadSec = 0.8f;
    private const float TeleportLandingDwellSec = 1.0f;
    private const float TeleportCastOverheadPenaltyYalms = 1.5f;
    private const float TeleportMovingAwaySpeedThresholdYps = 2.0f;
    private const float TeleportMovingAwayPenaltyYalms = 3.0f;
    private const float TeleportPreferredTieBreakBonus = 1.0f;

    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly MechanicsWorldHintsChannel _hintsChannel;
    private readonly MechanicsActuationCoordinator? _actuationCoordinator;
    private readonly MovementArbiter? _movementArbiter;
    private readonly CombatTimelineService? _timelineSnapshot;
    private readonly IServiceProvider? _services;

    private readonly Func<Vector3, bool> _positionSafeProbe;
    private readonly Func<Vector3, Vector3, bool> _dashSafeProbe;

    // 探针专用最新帧只读引用（由 Execute 同帧更新，避免捕获闭包分配）。
    private CombatObjectiveBuilder? _probeObjectiveBuilder;
    private WalkableDomain _probeDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
    private float _probeSampledSec;
    private float _probeSafetyMargin = 0.25f;

    private ICombatRoutineService? _combatRoutine;
    private ICombatRoutineService? _combatRoutineOverride;
    private CombatScheduler? _combatSchedulerOverride;

    private bool _probesRegistered;
    private bool _hasActiveSprintSchedule;
    private SprintSchedulePriority _prevSprintPriority;
    private bool _hasActiveMobilitySchedule;
    private PlannedMobilityAction _pendingDelayedMobility;
    private ulong _pendingDelayedTargetId;
    private float _pendingDelayedExpiresAtSec;
    private uint _lastObservedConfirmedMobilityActionId;
    private long _lastObservedConfirmedMobilityAtMs = long.MinValue;
    private long _localMobilityDedupUntilMs = long.MinValue;

    private bool _prevNeedsMove;
    private bool _prevWantSprint;
    private bool _isLeyLinesDisplaced;
    private long _leyLinesDisplacedSinceMs;
    private Vector2 _prevTargetXZ;

    private bool _hasLoggedContext;
    private CombatLogSession? _lastLoggedContextSession;
    private string? _lastLoggedContextFile;
    private string _lastLoggedDutyKey = string.Empty;
    private EncounterScriptState _lastLoggedScriptState;
    private string _lastLoggedActiveModule = string.Empty;
    private string _lastLoggedStageId = string.Empty;
    private bool _lastLoggedControlMove;
    private bool _lastLoggedBossEngaged;
    private bool _lastLoggedArenaGateAllows;
    private ArenaBoundsKind _lastLoggedArenaKind;
    private Vector2 _lastLoggedArenaCenter;
    private float _lastLoggedArenaP1;
    private float _lastLoggedArenaP2;
    private float _lastLoggedArenaRot;
    private int _lastLoggedArenaHoleCount;

    /// <summary>构造战术双通道执行桥接器。</summary>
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
        _dashSafeProbe = ProbeIsDashSafe;
    }

    /// <summary>最近一帧提交给 <see cref="MovementArbiter"/> 的微移动与锁向请求。</summary>
    public MicroMovementRequest LatestMicroRequest { get; private set; } = MicroMovementRequest.None;

    /// <summary>最近一帧是否接管移动控制。</summary>
    public bool LastTakeoverActive { get; private set; }

    /// <summary>最近一帧接管移动控制的原因。</summary>
    public MechanicsTakeoverReason LastTakeoverReason { get; private set; } = MechanicsTakeoverReason.None;

    /// <summary>最近一帧向战斗调度器提交的冲刺预约请求（无预约时为 null）。</summary>
    public SprintScheduleRequest? LastSprintRequest { get; private set; }

    /// <summary>最近一帧向战斗调度器提交的主动离散位移预约请求（无预约时为 null）。</summary>
    public MobilityScheduleRequest? LastMobilityRequest { get; private set; }

    /// <summary>当前是否正在等待前冲/后跳位移的预转向对齐（尚未提交施放）。</summary>
    public bool IsAwaitingMobilityPreFacing { get; private set; }

    /// <summary>当前是否处于延迟返场等待（<c>ExecuteAtSec &gt; nowSec</c>）。</summary>
    public bool IsDelayingMobilityExecution { get; private set; }

    /// <summary>当前挂起的延迟返场位移计划。</summary>
    public PlannedMobilityAction PendingDelayedMobility => _pendingDelayedMobility;

    /// <summary>供单元测试注入替代 <see cref="ICombatRoutineService"/>（生产经 <see cref="IServiceProvider"/> 惰性解析）。</summary>
    internal void SetCombatRoutineServiceForTest(ICombatRoutineService? combatRoutine)
    {
        _combatRoutineOverride = combatRoutine;
        _combatRoutine = combatRoutine;
    }

    /// <summary>供单元测试直接注入 <see cref="CombatScheduler"/> 验证主动离散位移闭环。</summary>
    internal void SetCombatSchedulerForTest(CombatScheduler? scheduler)
    {
        _combatSchedulerOverride = scheduler;
    }

    /// <summary>惰性解析当前 <see cref="ICombatRoutineService"/> 是否启用。</summary>
    internal bool IsCombatRoutineEnabled() => ResolveCombatRoutineService()?.IsEnabled != false;

    /// <summary>处理控制移动开关由开转关时的即时释放。</summary>
    public void HandleControlMovementDisabled()
    {
        LatestMicroRequest = MicroMovementRequest.None;
        _hintsChannel.Deactivate();
        CancelMechanicsSprint();
        CancelMechanicsMobility();
        _probesRegistered = false;
        LastTakeoverActive = false;
        LastTakeoverReason = MechanicsTakeoverReason.VisualAssistOnly;
    }

    /// <summary>切区/团灭/脱战复位瞬态执行状态。</summary>
    public void ResetTransient()
    {
        _actuationCoordinator?.Reset();
        _isLeyLinesDisplaced = false;
        _leyLinesDisplacedSinceMs = 0L;
        _prevNeedsMove = false;
        _prevWantSprint = false;
        CancelMechanicsMobility();
        _lastObservedConfirmedMobilityActionId = 0u;
        _lastObservedConfirmedMobilityAtMs = long.MinValue;
        _localMobilityDedupUntilMs = long.MinValue;
    }

    /// <summary>在跳帧或不可执行帧立即释放移动意图、冲刺/位移预约与世界提示通道。</summary>
    public void ClearForUnavailableFrame(bool resetActuationCoordinator)
    {
        LatestMicroRequest = MicroMovementRequest.None;
        LastTakeoverActive = false;
        LastTakeoverReason = MechanicsTakeoverReason.None;
        _probesRegistered = false;
        ResetContextLogEdge();
        _hintsChannel.Deactivate();
        CancelMechanicsSprint();
        CancelMechanicsMobility();
        if (resetActuationCoordinator)
            _actuationCoordinator?.Reset();
    }

    /// <summary>停用并释放全部执行通道与日志状态。</summary>
    public void DeactivateAndRelease()
    {
        _prevNeedsMove = false;
        _prevWantSprint = false;
        _isLeyLinesDisplaced = false;
        _leyLinesDisplacedSinceMs = 0L;
        _probesRegistered = false;
        _probeObjectiveBuilder = null;
        _probeDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
        LatestMicroRequest = MicroMovementRequest.None;
        LastTakeoverActive = false;
        LastTakeoverReason = MechanicsTakeoverReason.None;
        ResetContextLogEdge();
        CancelMechanicsSprint();
        CancelMechanicsMobility();
        _hintsChannel.Deactivate();
        _actuationCoordinator?.Reset();
    }

    /// <summary>执行单帧双通道战术输出：非平面交互/特殊技能、三档冲刺、主动离散位移、微移动/面向控制与世界提示发布。</summary>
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

        _probeObjectiveBuilder = objectiveBuilder;
        _probeDomain = domain;
        _probeSampledSec = nowSec;
        _probeSafetyMargin = settings.Coop.SafetyMarginYalms;

        // 1. 单线程非平面执行协调器（全部开关关闭时严格干跑顾问模式）。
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

        // 2. 追踪玩家离开己方黑魔纹的连续时长。
        if (!perception.HasLeyLinesCenter
            || Vector2.Distance(playerXZ, perception.LeyLinesCenterXZ) <= LeyLinesDisplacedResetRadiusYalms)
        {
            _isLeyLinesDisplaced = false;
            _leyLinesDisplacedSinceMs = 0L;
        }
        else if (!_isLeyLinesDisplaced)
        {
            _isLeyLinesDisplaced = true;
            _leyLinesDisplacedSinceMs = nowMs;
        }
        var leyLinesDisplacedDurationMs = _isLeyLinesDisplaced
            ? (int)Math.Clamp(nowMs - _leyLinesDisplacedSinceMs, 0L, int.MaxValue)
            : 0;

        // 3. 静止保护窗与三档非阻塞冲刺调度。
        var stillnessEnforced = objective.EffectiveStillness.IsEnforcedAt(nowSec, in latencyBudget)
            || plannerRuntime.LastGuardReason == RealtimeGuardReason.StillnessEmergencyStop;
        var effectiveSpecialMode = stillnessEnforced && objective.EffectiveStillness.Mode != WorldSpecialMode.None
            ? objective.EffectiveStillness.Mode
            : sink.ImminentSpecialMode;
        var sprintBlockedBySpecialMode = stillnessEnforced
            || sink.SuppressActions
            || effectiveSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing;
        var hasTimelineOrStrategySprintReserve = HasUpcomingSprintReservation(in frame, perception.CurrentStageId);

        // 3. 主动离散位移闭环：优先消费 PlannedMobility（延迟 ExecuteAtSec 安全复核 + RequiresPreFacing 预转向对齐 + 保守策略门控），
        //    确保已由离散位移（如雷鸣脚/前冲/缩地）直接解决的位移不会重复消耗 60s 冲刺。
        var effectiveLockedFacingRad = solveOut.EffectiveLockedFacingRad;
        var mobilityRequestedPreFacing = false;
        ProcessPlannedMobility(
            in frame,
            in perception,
            in objective,
            in result,
            in domain,
            activeHazards,
            futureHazards,
            forbiddenArcs,
            in latencyBudget,
            controlMove,
            isCombatStopped,
            stillnessEnforced,
            effectiveSpecialMode,
            sink.SuppressActions,
            ref effectiveLockedFacingRad,
            out mobilityRequestedPreFacing);

        var mobilityHandlingMoveNow = LastMobilityRequest.HasValue || IsAwaitingMobilityPreFacing;

        // 4. 严格移动接管门控（防玩家与 DutyFlow 饥饿，先于冲刺调度以防止非接管纯返场帧误开冲刺）。
        var hasActiveHazardOrBranch = activeHazards.Length > 0
            || sink.ActiveBranchMask != 0
            || plannerRuntime.LastHasActiveTransitionAction
            || sink.Affordances.Length > 0;
        var playerState = objective.PlayerState;
        var takeoverReason = MechanicsTakeoverReason.None;
        var takeoverActive = !stillnessEnforced && ShouldTakeOverMovement(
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
            suppressPureWalkTakeover: objective.IsMobilityReEngageOnly && !result.PlannedMobility.HasAction);
        LastTakeoverActive = takeoverActive;
        LastTakeoverReason = takeoverReason;

        // 5. 静止保护窗与三档非阻塞冲刺调度（仅在确实由机制接管步行且非纯位移返场帧时允许 UptimeOptimization）。
        var combatRoutine = ResolveCombatRoutineService();
        SprintScheduleRequest sprintRequest = default;
        var wantsScheduledSprint = controlMove
            && settings.AutoSprintEnabled
            && !isCombatStopped
            && !perception.HasSprintStatus
            && !sprintBlockedBySpecialMode
            && !mobilityHandlingMoveNow
            && TryBuildSprintScheduleRequest(
                in frame,
                in result,
                in goal,
                objective.GoalIsMandatory,
                sink.WantSprint,
                plannerRuntime.LastSegments,
                nowSec,
                nowMs,
                perception.InCombat,
                objective.IsTurretMode,
                hasTimelineOrStrategySprintReserve,
                out sprintRequest)
            && !(sprintRequest.Priority == SprintSchedulePriority.UptimeOptimization
                && (IsDelayingMobilityExecution || !takeoverActive || objective.IsMobilityReEngageOnly));

        if (wantsScheduledSprint)
        {
            combatRoutine?.RequestSprintScheduled(in sprintRequest);
            if (isCombatPaused && (sprintRequest.Priority == SprintSchedulePriority.MandatoryHard || sink.WantSprint))
                combatRoutine?.TryExecutePausedSprintDirect(in sprintRequest, sink.SuppressActions, imminentSpecialBlocksAction: false);

            LastSprintRequest = sprintRequest;
            _hasActiveSprintSchedule = true;
            if (!_prevWantSprint || _prevSprintPriority != sprintRequest.Priority)
            {
                _prevWantSprint = true;
                _prevSprintPriority = sprintRequest.Priority;
                CombatLog.TrustSprintPlan(
                    "request",
                    Vector2.Distance(playerXZ, result.TargetPoint),
                    float.IsFinite(result.TimeUntilMandatoryMoveSec) ? result.TimeUntilMandatoryMoveSec : -1.0,
                    hasSprintReady: settings.AutoSprintEnabled,
                    reason: sprintRequest.Priority switch
                    {
                        SprintSchedulePriority.MandatoryHard => "survival",
                        SprintSchedulePriority.ContingencySafety => "window_preopen",
                        _ => "uptime"
                    },
                    src: nameof(MechanicsCoordinator));
            }
        }
        else
        {
            if (_hasActiveSprintSchedule)
                CancelMechanicsSprint();
            LastSprintRequest = null;
            if (_prevWantSprint)
            {
                _prevWantSprint = false;
                CombatLog.TrustSprintPlan(
                    "clear",
                    Vector2.Distance(playerXZ, result.TargetPoint),
                    float.IsFinite(result.TimeUntilMandatoryMoveSec) ? result.TimeUntilMandatoryMoveSec : -1.0,
                    hasSprintReady: settings.AutoSprintEnabled,
                    reason: modeTag,
                    src: nameof(MechanicsCoordinator));
            }
        }

        // 6. 战斗结构化日志边沿记录。
        if (CombatLog.IsActive)
        {
            var encounterInfo = _encounterHost.GetDebugInfo();
            var activeModuleName = _encounterHost.ActiveModuleName;
            MaybeLogTrustContext(in encounterInfo, activeModuleName, perception.CurrentStageId, controlMove, in arena, perceptionPipeline.ArenaGate);

            if (result.NeedsMove != _prevNeedsMove
                || (result.NeedsMove && Vector2.Distance(result.TargetPoint, _prevTargetXZ) > MovePlanEdgeDistanceYalms))
            {
                _prevNeedsMove = result.NeedsMove;
                _prevTargetXZ = result.TargetPoint;
                var topHazardActionId = FindTopHazardActionId(activeHazards, objectiveBuilder.MergedHazardMeta, playerXZ, nowSec);
                CombatLog.TrustMovePlan(
                    result.Tier.ToString(),
                    result.TargetPoint.X,
                    result.TargetPoint.Y,
                    Vector2.Distance(playerXZ, result.TargetPoint),
                    urgency: float.IsFinite(result.TimeUntilMandatoryMoveSec) ? Math.Max(0.0, 10.0 - result.TimeUntilMandatoryMoveSec) : 0.0,
                    reason: modeTag,
                    src: nameof(MechanicsCoordinator),
                    playerX: playerXZ.X,
                    playerZ: playerXZ.Y,
                    activeHazardCount: activeHazards.Length,
                    topHazardActionId: topHazardActionId,
                    takeoverReason: takeoverReason.ToString(),
                    movementOwner: _movementArbiter?.Owner.ToString(),
                    stillnessEnforced: stillnessEnforced);
            }
        }
        else
        {
            ResetContextLogEdge();
            if (result.NeedsMove != _prevNeedsMove
                || (result.NeedsMove && Vector2.Distance(result.TargetPoint, _prevTargetXZ) > MovePlanEdgeDistanceYalms))
            {
                _prevNeedsMove = result.NeedsMove;
                _prevTargetXZ = result.TargetPoint;
            }
        }

        // 7. 构造 MovementArbiter 微移动/面向/StopFlush 请求与发布 WorldHints。
        var emergencyVeto = result.Regime == CasterMovementRegime.EmergencyBreak
            || result.MustInterruptCast
            || result.SlackToDeadlineSec < 0f;
        var reqNeedStop = !emergencyVeto
            && objective.HasCommitment
            && objective.Commitment.NeedStopBeforeNextCast
            && objective.Commitment.PlannedNextCastMs > 0;
        var reqMarginMs = reqNeedStop ? objective.Commitment.StopFlushMarginMs : 60;
        var reqPlannedCastMs = reqNeedStop ? objective.Commitment.PlannedNextCastMs : 0;

        var isHardDanger = solveOut.PlayerInDangerHint
            || (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(playerXZ))
            || result.Tier == SolveTier.Unavoidable;
        var willMoveThisFrame = !stillnessEnforced && (objective.IsTurretMode ? result.MovePermittedNow : result.NeedsMove);

        var preferFacingOverMove = mobilityRequestedPreFacing;
        if (!preferFacingOverMove && effectiveLockedFacingRad is { } lockedFace && float.IsFinite(lockedFace))
        {
            if (objective.TemporalAnchorLocked || objective.ForcedMarchLocked)
            {
                preferFacingOverMove = true;
            }
            else if (objective.GazeFacingLocked)
            {
                if (!willMoveThisFrame || !isHardDanger)
                {
                    preferFacingOverMove = true;
                }
                else
                {
                    var moveDelta = result.NextWaypoint - playerXZ;
                    if (moveDelta.LengthSquared() <= 1e-4f
                        || IsDirectionInsideActiveForbiddenArc(
                            MathF.Atan2(moveDelta.X, moveDelta.Y),
                            forbiddenArcs,
                            nowSec,
                            in latencyBudget))
                    {
                        preferFacingOverMove = true;
                    }
                }
            }
        }

        var isDutyFlowApproachOnly = objective.IsDutyFlowAttackRangeApproach
            && !hasActiveHazardOrBranch
            && !objective.GoalIsMandatory
            && !effectiveLockedFacingRad.HasValue;

        if (controlMove)
        {
            if (stillnessEnforced)
            {
                LatestMicroRequest = new MicroMovementRequest(
                    IsActive: false,
                    HasActiveHazard: true,
                    TargetPoint3D: playerPos3D,
                    LockedFacingRad: effectiveLockedFacingRad,
                    AllowMoveWhileCasting: false,
                    IsTurretMode: objective.IsTurretMode,
                    AllowEmergencyBreak: false,
                    HoldPosition: true,
                    PreferFacingOverMove: preferFacingOverMove);
            }
            else if (sink.ImminentSpecialMode == WorldSpecialMode.Freezing
                && !result.NeedsMove
                && TryPickContinuousMoveTarget(
                    in domain,
                    activeHazards,
                    playerXZ,
                    nowSec,
                    settings.Coop.SafetyMarginYalms,
                    out var freezeMoveTarget))
            {
                LatestMicroRequest = new MicroMovementRequest(
                    IsActive: true,
                    HasActiveHazard: true,
                    TargetPoint3D: new Vector3(freezeMoveTarget.X, playerPos3D.Y, freezeMoveTarget.Y),
                    LockedFacingRad: effectiveLockedFacingRad,
                    AllowMoveWhileCasting: true,
                    IsTurretMode: objective.IsTurretMode,
                    AllowEmergencyBreak: false,
                    HoldPosition: false,
                    PreferFacingOverMove: preferFacingOverMove);
            }
            else if (takeoverActive && actuationOut.RequestStopMove)
            {
                LatestMicroRequest = new MicroMovementRequest(
                    IsActive: false,
                    HasActiveHazard: true,
                    TargetPoint3D: playerPos3D,
                    LockedFacingRad: effectiveLockedFacingRad,
                    AllowMoveWhileCasting: false,
                    IsTurretMode: objective.IsTurretMode,
                    AllowEmergencyBreak: false,
                    HoldPosition: true,
                    PreferFacingOverMove: preferFacingOverMove);
            }
            else if (mobilityRequestedPreFacing && effectiveLockedFacingRad.HasValue)
            {
                // 前冲/后跳预转向期：由 MovementArbiter 纯转向至 RequiredPreFacingRad，避免同帧位移向量覆盖角色朝向。
                LatestMicroRequest = new MicroMovementRequest(
                    IsActive: false,
                    HasActiveHazard: true,
                    TargetPoint3D: playerPos3D,
                    LockedFacingRad: effectiveLockedFacingRad,
                    AllowMoveWhileCasting: false,
                    IsTurretMode: objective.IsTurretMode,
                    AllowEmergencyBreak: result.PlannedMobility.IsSurvivalMandatory,
                    HoldPosition: true,
                    PreferFacingOverMove: true);
            }
            else if (takeoverActive)
            {
                var emergencyTol = isHardDanger && willMoveThisFrame
                    ? EmergencyArrivalToleranceYalms
                    : (float?)null;
                LatestMicroRequest = MicroMovementRequest.FromSolverResult(
                    in result,
                    playerPos3D.Y,
                    hasActiveHazard: !isDutyFlowApproachOnly,
                    lockedFacingRad: effectiveLockedFacingRad,
                    isTurretMode: objective.IsTurretMode,
                    needStopBeforeNextCast: reqNeedStop,
                    stopFlushMarginMs: reqMarginMs,
                    plannedNextCastMs: reqPlannedCastMs,
                    holdPosition: !willMoveThisFrame && (hasActiveHazardOrBranch || objective.GoalIsMandatory || effectiveLockedFacingRad.HasValue),
                    arrivalToleranceYalms: emergencyTol,
                    preferFacingOverMove: preferFacingOverMove);
            }
            else if (result.PlanNeedsMove
                || (objective.GoalIsMandatory && !goal.IsSatisfiedAt(playerXZ, objective.PlayerState.HasActiveLeyLines))
                || sink.ActiveBranchMask != 0
                || CombatObjectiveBuilder.IsPointInsideAnyHazard(
                    activeHazards,
                    playerXZ,
                    nowSec,
                    settings.Coop.SafetyMarginYalms + solveOut.EffectiveExtraClearanceYalms + 1.5f))
            {
                LatestMicroRequest = new MicroMovementRequest(
                    IsActive: false,
                    HasActiveHazard: true,
                    TargetPoint3D: playerPos3D,
                    LockedFacingRad: effectiveLockedFacingRad,
                    AllowMoveWhileCasting: false,
                    IsTurretMode: objective.IsTurretMode,
                    AllowEmergencyBreak: false,
                    NeedStopBeforeNextCast: reqNeedStop,
                    StopFlushMarginMs: reqMarginMs,
                    PlannedNextCastMs: reqPlannedCastMs,
                    HoldPosition: true,
                    PreferFacingOverMove: preferFacingOverMove);
            }
            else
            {
                LatestMicroRequest = MicroMovementRequest.None;
            }

            var movementProhibited = stillnessEnforced
                || effectiveSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic;
            var wouldMissSprintDeadline = float.IsFinite(result.TimeUntilMandatoryMoveSec)
                && result.TimeUntilMandatoryMoveSec >= 0f
                && (result.RequiredMoveDistanceYalms / SprintMoveSpeedYalmsPerSec) > result.TimeUntilMandatoryMoveSec;

            var recAllyId = 0UL;
            var teleportGain = 0f;
            var teleportSafe = false;
            if (objective.IsTurretMode
                && !movementProhibited
                && (activeHazards.Length > 0 || objective.GoalIsMandatory)
                && result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak
                && (result.RequiredMoveDistanceYalms >= MinTeleportTriggerDistYalms || wouldMissSprintDeadline))
            {
                var partyRoster = perception.PartyRoster;
                var preferredAmHint = objective.PreferredAmHint;
                teleportSafe = TrySelectRecommendedTeleportAlly(
                    in frame,
                    in partyRoster,
                    perceptionPipeline.AllyKinematics,
                    in domain,
                    playerXZ,
                    result.TargetPoint,
                    activeHazards,
                    rawActiveHazards,
                    nowSec,
                    settings.Coop.SafetyMarginYalms,
                    objective.MoveSpeedYalmsPerSec,
                    wouldMissSprintDeadline,
                    result.TimeUntilMandatoryMoveSec,
                    objective.HasPreferredAm,
                    in preferredAmHint,
                    out recAllyId,
                    out teleportGain);
            }

            var leyLinesSafetyHorizonSec = MathF.Max(
                LeyLinesCenterSafeHorizonSec,
                settings.Coop.ToSolverConfig().L0HorizonSafeSec);
            var solverLeavingLeyLines = perception.HasLeyLinesCenter
                && IsSolverLeavingLeyLines(in result, perception.LeyLinesCenterXZ, EffectiveLeyLinesRadiusYalms);
            var isLeyLinesCenterSafe = perception.HasLeyLinesCenter
                && domain.ContainsWalkable(perception.LeyLinesCenterXZ, nowSec)
                && EvaluateMinHazardSdfOverWindow(activeHazards, perception.LeyLinesCenterXZ, nowSec, nowSec + leyLinesSafetyHorizonSec, settings.Coop.SafetyMarginYalms) >= 0f;
            var isBetweenTheLinesPathSafe = perception.HasLeyLinesCenter
                && isLeyLinesCenterSafe
                && !movementProhibited
                && !solverLeavingLeyLines
                && IsSegmentSafeForTeleport(
                    in domain,
                    activeHazards,
                    playerXZ,
                    perception.LeyLinesCenterXZ,
                    nowSec,
                    nowSec + leyLinesSafetyHorizonSec,
                    settings.Coop.SafetyMarginYalms);

            var hintsCtx = new MechanicsSolverHintsContext
            {
                SampledAtMs = nowMs,
                SolvedNowSec = nowSec,
                IsMovingToSafety = !isDutyFlowApproachOnly && !stillnessEnforced && takeoverActive && (objective.IsTurretMode
                    ? (result.MovePermittedNow && result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak)
                    : result.NeedsMove),
                IsMoveToAddOnly = isDutyFlowApproachOnly,
                NextKnockbackInSec = objective.EffectiveNextKnockbackInSec,
                KnockbackLeadMs = Math.Max(3_000L, _configuration.CombatRoutine.EffectiveBossModKnockbackLeadMs),
                NextRaidwideInSec = sink.NextRaidwideInSec,
                RaidwideLeadMs = Math.Max(5_000L, _configuration.CombatRoutine.EffectiveBossModRaidwideLeadMs),
                NextTankBusterInSec = sink.NextTankBusterInSec,
                TankBusterLeadMs = Math.Max(5_000L, _configuration.CombatRoutine.EffectiveBossModTankbusterLeadMs),
                ShouldCleanseMask = sink.ShouldCleanseMask,
                TankBusterPlayersMask = sink.TankBusterPlayersMask,
                NextDirectionalParryInSec = sink.NextDirectionalParryInSec,
                NextTankSwapInSec = sink.NextTankSwapInSec,
                NextInterruptInSec = sink.NextInterruptInSec,
                NextDispelInSec = sink.NextDispelInSec,
                NextHealCheckInSec = sink.NextHealCheckInSec,
                NextMitigationInSec = sink.NextMitigationInSec,
                HealCheckPlayersMask = sink.HealCheckPlayersMask,
                IsPlayerInDirectionalParryArc = objective.IsPlayerInDirectionalParryArc,
                AntiKnockbackPlan = objective.AntiKnockbackPlan,
                SuppressActions = sink.SuppressActions
                    || (stillnessEnforced && effectiveSpecialMode == WorldSpecialMode.Pyretic),
                SuppressTargetFacingActions = objective.FacingPreLockActive,
                ImminentSpecialMode = effectiveSpecialMode,
                ForbiddenDirectionsActive = objective.FacingPreLockActive || sink.ForbiddenDirectionsActive,
                HasActiveModule = perception.HasEncounterEngine || objective.MergedHazardCount > 0 || objective.EffectiveStillness.IsActive,
                IsTurretMode = objective.IsTurretMode,
                EffectiveMoveSpeedYalmsPerSec = objective.MoveSpeedYalmsPerSec,
                RecommendedTeleportAllyObjectId = recAllyId,
                TeleportGainYalms = teleportGain,
                IsTeleportLandingSafe = teleportSafe,
                HasActiveLeyLinesCenter = perception.HasLeyLinesCenter,
                ActiveLeyLinesCenterXZ = perception.LeyLinesCenterXZ,
                ActiveLeyLinesRadiusYalms = EffectiveLeyLinesRadiusYalms,
                IsLeyLinesCenterSafe = isLeyLinesCenterSafe,
                IsBetweenTheLinesPathSafe = isBetweenTheLinesPathSafe,
                LeyLinesDisplacedDurationMs = leyLinesDisplacedDurationMs,
                NextUntargetableInMs = frame.WorldHints.NextDowntimeInMs is { } dtIn && dtIn >= 0L
                    ? (int)Math.Min(int.MaxValue, dtIn)
                    : -1,
                NextUntargetableDurationMs = frame.WorldHints.NextDowntimeInMs is { } dtStart
                    && frame.WorldHints.NextDowntimeEndInMs is { } dtEnd
                    && dtEnd > dtStart
                    ? (int)Math.Min(int.MaxValue, dtEnd - dtStart)
                    : 0,
                TargetabilityFlags = objective.TargetabilityFlags
            };

            if (!_probesRegistered)
            {
                _hintsChannel.SetGeometrySafetyProbes(_positionSafeProbe, _dashSafeProbe);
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
            LatestMicroRequest = MicroMovementRequest.None;
            _hintsChannel.Deactivate();
            _probesRegistered = false;
        }

        return new TacticalActuationFrameResult
        {
            TakeoverActive = takeoverActive,
            TakeoverReason = takeoverReason,
            StillnessEnforced = stillnessEnforced,
            HoldCasts = controlMove && _hintsChannel.LatestOutput.HoldCasts
        };
    }

    private void ProcessPlannedMobility(
        in CombatFrame frame,
        in PerceptionFrameSnapshot perception,
        in CombatObjectiveFrameOutput objective,
        in SolverResult result,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        in LatencyBudgetModel latencyBudget,
        bool controlMove,
        bool isCombatStopped,
        bool stillnessEnforced,
        WorldSpecialMode effectiveSpecialMode,
        bool sinkSuppressActions,
        ref float? effectiveLockedFacingRad,
        out bool mobilityRequestedPreFacing)
    {
        mobilityRequestedPreFacing = false;
        IsAwaitingMobilityPreFacing = false;
        IsDelayingMobilityExecution = false;

        var settings = _configuration.Mechanics;
        var nowSec = perception.NowSec;
        var nowMs = perception.NowMs;

        // 同步调度器回执的在途防重复施放锁。
        if (_actuationCoordinator is not null
            && _actuationCoordinator.LastConfirmedMobilityAtMs > _lastObservedConfirmedMobilityAtMs)
        {
            _lastObservedConfirmedMobilityAtMs = _actuationCoordinator.LastConfirmedMobilityAtMs;
            _lastObservedConfirmedMobilityActionId = _actuationCoordinator.LastConfirmedMobilityActionId;
            _localMobilityDedupUntilMs = checked(_lastObservedConfirmedMobilityAtMs + 900L);
            _pendingDelayedMobility = PlannedMobilityAction.None;
            _hasActiveMobilitySchedule = false;
            LastMobilityRequest = null;
        }

        var blocked = !controlMove
            || isCombatStopped
            || stillnessEnforced
            || sinkSuppressActions
            || effectiveSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic
            || settings.MobilityPolicy == MobilityExecutionPolicy.Disabled
            || _movementArbiter?.Owner == MovementOwner.UserManualOverride;
        if (blocked)
        {
            CancelMechanicsMobility();
            return;
        }

        // 选择本帧活跃离散位移计划：优先采用求解器新产出的 PlannedMobility；否则延续尚未到点或刚到点的延迟返场计划。
        var planned = result.PlannedMobility;
        var currentTargetId = frame.CurrentTarget.ObjectId ?? 0UL;
        if (planned.HasAction)
        {
            if (planned.ExecuteAtSec > nowSec + ExecuteAtArrivalEpsilonSec)
            {
                _pendingDelayedMobility = planned;
                _pendingDelayedTargetId = currentTargetId;
                _pendingDelayedExpiresAtSec = planned.ExecuteAtSec + DelayedPlanExpiryGraceSec;
            }
            else if (_pendingDelayedMobility.HasAction
                && (_pendingDelayedMobility.ActionId != planned.ActionId
                    || _pendingDelayedMobility.EdgeKind != planned.EdgeKind))
            {
                _pendingDelayedMobility = PlannedMobilityAction.None;
            }
        }
        else if (_pendingDelayedMobility.HasAction)
        {
            var expired = nowSec > _pendingDelayedExpiresAtSec;
            var targetSwitchedAway = _pendingDelayedMobility.EdgeKind == PlannedMobilityEdgeKind.ReEngage
                && _pendingDelayedTargetId != 0UL
                && currentTargetId != _pendingDelayedTargetId;
            if (expired || targetSwitchedAway)
            {
                _pendingDelayedMobility = PlannedMobilityAction.None;
            }
            else
            {
                planned = _pendingDelayedMobility;
            }
        }

        if (!planned.HasAction || planned.ActionId == 0u)
        {
            CancelMechanicsMobility();
            return;
        }

        // 已处于攻击环内时取消不再需要的返场突进。
        if (planned.EdgeKind == PlannedMobilityEdgeKind.ReEngage
            && objective.EffectiveCombatValue.IsActive
            && objective.EffectiveCombatValue.IsWithinAttackRange(perception.PlayerXZ))
        {
            CancelMechanicsMobility();
            return;
        }

        // 核对同技能在途防重复施放锁。
        if (_lastObservedConfirmedMobilityActionId == planned.ActionId && nowMs < _localMobilityDedupUntilMs)
        {
            LastMobilityRequest = null;
            _actuationCoordinator?.ClearMobilityBridgeFlags();
            return;
        }

        var hasSpec = JobMobilityProfile.TryGetAbility(planned.ActionId, out var abilitySpec);
        var tier = hasSpec ? abilitySpec.Tier : MobilityTier.Tier0PureUtility;
        var usage = MapEdgeKindToUsage(planned.EdgeKind, hasSpec ? abilitySpec.Usage : MobilityUsageFlags.Evade);
        var hasMatchingLease = objective.HasActiveMobilityLease
            && objective.ActiveMobilityLease.MatchesAction(planned.ActionId)
            && tier <= objective.ActiveMobilityLease.MaxAllowedTier
            && objective.ActiveMobilityLease.MatchesUsage(usage);

        // 保守默认策略终审：Tier 2 带威力突进无有效租约且非救命危局时严禁下发。
        if (settings.MobilityPolicy == MobilityExecutionPolicy.Conservative
            && tier == MobilityTier.Tier2Damaging
            && !hasMatchingLease
            && !planned.IsSurvivalMandatory)
        {
            CancelMechanicsMobility();
            return;
        }

        // 1. 延迟执行门控（ExecuteAtSec > nowSec）：未到点绝不提前抢交，临近 350ms 时可提前对齐朝向。
        if (planned.ExecuteAtSec > nowSec + ExecuteAtArrivalEpsilonSec)
        {
            IsDelayingMobilityExecution = true;
            if (_hasActiveMobilitySchedule)
                CancelPendingScheduleOnly();

            if (planned.RequiresPreFacing
                && float.IsFinite(planned.RequiredPreFacingRad)
                && (planned.ExecuteAtSec - nowSec) <= DelayedPreFacingLeadSec
                && effectiveLockedFacingRad is null
                && !IsDirectionInsideActiveForbiddenArc(planned.RequiredPreFacingRad, forbiddenArcs, nowSec, in latencyBudget))
            {
                effectiveLockedFacingRad = planned.RequiredPreFacingRad;
                mobilityRequestedPreFacing = true;
                IsAwaitingMobilityPreFacing = true;
            }
            return;
        }

        // 2. 到点安全复核（延迟返场与瞬时躲避统一执行落点与滑步线段复核，绝不盲目冲入新刷威胁）。
        var isBlink = hasSpec && abilitySpec.IsBlink;
        if (!IsMobilityExecutionSafeNow(
                in domain,
                activeHazards,
                futureHazards,
                perception.PlayerXZ,
                planned.LandingPosXZ,
                isBlink,
                nowSec,
                settings.Coop.SafetyMarginYalms))
        {
            CancelMechanicsMobility();
            return;
        }

        // 3. 预转向容差门控（SelfForward / SelfBackward 必须先通过 MovementArbiter 对准 RequiredPreFacingRad 且落入容差内再施放）。
        if (planned.RequiresPreFacing && float.IsFinite(planned.RequiredPreFacingRad))
        {
            if (IsDirectionInsideActiveForbiddenArc(planned.RequiredPreFacingRad, forbiddenArcs, nowSec, in latencyBudget))
            {
                CancelMechanicsMobility();
                return;
            }

            if (effectiveLockedFacingRad is { } higherLock
                && MathF.Abs(MechanicsMath.WrapAngleRad(higherLock - planned.RequiredPreFacingRad)) > PreFacingToleranceRad)
            {
                CancelMechanicsMobility();
                return;
            }

            var angleErr = MathF.Abs(MechanicsMath.WrapAngleRad(perception.SelfFacingRad - planned.RequiredPreFacingRad));
            if (angleErr > PreFacingToleranceRad)
            {
                if (_hasActiveMobilitySchedule)
                    CancelPendingScheduleOnly();
                effectiveLockedFacingRad = planned.RequiredPreFacingRad;
                mobilityRequestedPreFacing = true;
                IsAwaitingMobilityPreFacing = true;
                return;
            }

            // 已在容差内：持续钉住朝向防止施放同帧漂移。
            effectiveLockedFacingRad ??= planned.RequiredPreFacingRad;
        }

        // 4. 构造零分配 MobilityScheduleRequest 并下发至调度器。
        var isGroundTarget = hasSpec && abilitySpec.TargetMode == MobilityTargetMode.GroundTarget;
        var targetEntityId = isGroundTarget
            ? 0UL
            : (planned.TargetEntityId != 0UL
                ? planned.TargetEntityId
                : (hasSpec && abilitySpec.TargetMode == MobilityTargetMode.TargetEnemy
                    ? currentTargetId
                    : frame.Player.ObjectId));
        if (!isGroundTarget && targetEntityId == 0UL)
        {
            CancelMechanicsMobility();
            return;
        }

        var ponrMs = planned.IsSurvivalMandatory
            ? nowMs
            : checked(nowMs + 800L);
        var deadlineMs = planned.IsSurvivalMandatory
            ? checked(nowMs + 1_500L)
            : checked(nowMs + 2_000L);
        var minReserve = hasMatchingLease
            ? objective.ActiveMobilityLease.MinChargesToReserve
            : (hasSpec ? abilitySpec.DefaultMinReserveCharges : (byte)0);
        var allowLast = planned.IsSurvivalMandatory || (hasMatchingLease && objective.ActiveMobilityLease.AllowLastCharge);
        var maxConsume = hasMatchingLease ? objective.ActiveMobilityLease.MaxChargesToConsume : (byte)1;
        var animLockMs = hasSpec && abilitySpec.AnimationLockMs > 0 ? abilitySpec.AnimationLockMs : 600;

        var req = new MobilityScheduleRequest(
            ActionId: planned.ActionId,
            Tier: tier,
            Usage: usage,
            Policy: settings.MobilityPolicy,
            EarliestMs: nowMs,
            PonrMs: ponrMs,
            DeadlineMs: deadlineMs,
            TargetObjectId: targetEntityId,
            IsTargetArea: isGroundTarget,
            TargetLocation: isGroundTarget ? new Vector3(planned.LandingPosXZ.X, perception.PlayerPos3D.Y, planned.LandingPosXZ.Y) : default,
            IsSurvivalMandatory: planned.IsSurvivalMandatory,
            HasActiveLease: hasMatchingLease,
            MaxChargesToConsume: maxConsume,
            MinChargesToReserve: minReserve,
            AllowLastCharge: allowLast,
            AnimationLockMs: animLockMs,
            Source: MobilityScheduleRequest.DefaultMechanicsSource);

        _pendingDelayedMobility = PlannedMobilityAction.None;
        _hasActiveMobilitySchedule = true;
        LastMobilityRequest = req;
        _actuationCoordinator?.PublishPendingMobility(in req);
        _combatSchedulerOverride?.RequestMobilityActionScheduled(in req);
    }

    private static bool IsMobilityExecutionSafeNow(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 playerXZ,
        Vector2 landingXZ,
        bool isBlink,
        float nowSec,
        float safetyMargin)
    {
        if (!domain.ContainsWalkable(landingXZ, nowSec))
            return false;

        var landHorizon = nowSec + MobilityLandingSafetyHorizonSec;
        if (EvaluateMinHazardSdfOverWindow(activeHazards, landingXZ, nowSec, landHorizon, safetyMargin) < 0f)
            return false;
        if (!futureHazards.IsEmpty
            && EvaluateMinHazardSdfOverWindow(futureHazards, landingXZ, nowSec, landHorizon, safetyMargin) < 0f)
        {
            return false;
        }

        if (!isBlink)
        {
            var dist = Vector2.Distance(playerXZ, landingXZ);
            var dashDurationSec = Math.Clamp(dist / 30.0f, 0.12f, MobilitySlideSegmentSafetyHorizonSec);
            var endSec = nowSec + dashDurationSec;
            if (!IsSlideDashSegmentSafe(in domain, activeHazards, playerXZ, landingXZ, nowSec, endSec, safetyMargin, checkWalkable: true))
                return false;
            if (!futureHazards.IsEmpty
                && !IsSlideDashSegmentSafe(in domain, futureHazards, playerXZ, landingXZ, nowSec, endSec, safetyMargin, checkWalkable: false))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 滑步位移线段复核（与 <see cref="MobilityEdgePlanner"/> 运动学语义一致）：
    /// 全程禁止穿越空洞/死亡墙及起点未占用的威胁，同时允许单调逃离起点已身处的尚未结算预告威胁。
    /// </summary>
    private static bool IsSlideDashSegmentSafe(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float startTimeSec,
        float endTimeSec,
        float safetyMargin,
        bool checkWalkable)
    {
        const float ClearThreshold = -0.01f;
        const float SnapshotCushionSec = 0.10f;
        var dist = Vector2.Distance(startXZ, endXZ);
        if (!float.IsFinite(dist))
            return false;

        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);
        var count = Math.Min(hazards.Length, 64);
        var startOccupiedMask = 0UL;
        Span<float> startOccSdf = stackalloc float[64];
        Span<float> prevOccSdf = stackalloc float[64];

        for (var i = 0; i < count; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= startTimeSec || h.StartSec - SnapshotCushionSec > startTimeSec)
                continue;

            var sdf0 = h.SignedDistanceAt(startXZ, startTimeSec) - safetyMargin;
            if (sdf0 < ClearThreshold)
            {
                startOccupiedMask |= 1UL << i;
                startOccSdf[i] = sdf0;
                prevOccSdf[i] = sdf0;
            }
        }

        var activeOccupiedMask = startOccupiedMask;
        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = Vector2.Lerp(startXZ, endXZ, t);
            var evalSec = startTimeSec + ((endTimeSec - startTimeSec) * t);

            if (checkWalkable && !domain.ContainsWalkable(p, evalSec))
                return false;

            for (var i = 0; i < count; i++)
            {
                ref readonly var h = ref hazards[i];
                if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                    continue;
                if (h.EndSec <= evalSec || h.StartSec - SnapshotCushionSec > evalSec)
                    continue;

                var sdf = h.SignedDistanceAt(p, evalSec) - safetyMargin;
                var bit = 1UL << i;
                if ((activeOccupiedMask & bit) == 0UL)
                {
                    if (float.IsNaN(sdf) || sdf < ClearThreshold)
                        return false;
                }
                else
                {
                    if (s > 0 && (float.IsNaN(sdf) || sdf < prevOccSdf[i] - 0.02f))
                        return false;
                    prevOccSdf[i] = sdf;
                    if (sdf >= ClearThreshold)
                        activeOccupiedMask &= ~bit;
                }
            }
        }

        if (activeOccupiedMask != 0UL)
        {
            for (var i = 0; i < count; i++)
            {
                var bit = 1UL << i;
                if ((activeOccupiedMask & bit) != 0UL && prevOccSdf[i] <= startOccSdf[i] + 0.05f)
                    return false;
            }
        }

        return true;
    }

    private static MobilityUsageFlags MapEdgeKindToUsage(PlannedMobilityEdgeKind edgeKind, MobilityUsageFlags fallback) => edgeKind switch
    {
        PlannedMobilityEdgeKind.ReEngage => MobilityUsageFlags.ReEngage,
        PlannedMobilityEdgeKind.AnchorReturn => MobilityUsageFlags.ReturnToAnchor,
        PlannedMobilityEdgeKind.Evade => (fallback & (MobilityUsageFlags.Evade | MobilityUsageFlags.Backstep | MobilityUsageFlags.AllySnap)) != 0
            ? (fallback & (MobilityUsageFlags.Evade | MobilityUsageFlags.Backstep | MobilityUsageFlags.AllySnap))
            : MobilityUsageFlags.Evade,
        _ => fallback
    };

    private ICombatRoutineService? ResolveCombatRoutineService()
        => _combatRoutine ??= _combatRoutineOverride ?? _services?.GetService<ICombatRoutineService>();

    private void CancelMechanicsSprint()
    {
        if (!_hasActiveSprintSchedule && !LastSprintRequest.HasValue)
            return;

        ResolveCombatRoutineService()?.CancelScheduledSprint(MechanicsSprintSource);
        _hasActiveSprintSchedule = false;
        LastSprintRequest = null;
    }

    private void CancelPendingScheduleOnly()
    {
        _hasActiveMobilitySchedule = false;
        LastMobilityRequest = null;
        _actuationCoordinator?.RequestCancelPendingMobility();
        _combatSchedulerOverride?.CancelScheduledMobilityAction(MobilityScheduleRequest.DefaultMechanicsSource);
    }

    private void CancelMechanicsMobility()
    {
        _pendingDelayedMobility = PlannedMobilityAction.None;
        _pendingDelayedTargetId = 0UL;
        _pendingDelayedExpiresAtSec = 0f;
        IsAwaitingMobilityPreFacing = false;
        IsDelayingMobilityExecution = false;

        if (!_hasActiveMobilitySchedule && !LastMobilityRequest.HasValue)
        {
            _actuationCoordinator?.ClearMobilityBridgeFlags();
            return;
        }

        CancelPendingScheduleOnly();
    }

    private bool ProbeIsPositionSafe(Vector3 destination)
    {
        var destXZ = new Vector2(destination.X, destination.Z);
        if (!_probeDomain.ContainsWalkable(destXZ, _probeSampledSec))
            return false;
        if (_probeObjectiveBuilder is null)
            return true;

        var resolved = _probeObjectiveBuilder.ResolvedHazards;
        if (resolved.IsEmpty)
            return true;

        return EvaluateMinHazardSdfOverWindow(
            resolved,
            destXZ,
            _probeSampledSec,
            _probeSampledSec + SafetyProbeHorizonSec,
            _probeSafetyMargin) >= 0f;
    }

    private bool ProbeIsDashSafe(Vector3 from, Vector3 to)
    {
        var fromXZ = new Vector2(from.X, from.Z);
        var toXZ = new Vector2(to.X, to.Z);
        if (_probeObjectiveBuilder is null)
            return _probeDomain.ContainsWalkable(toXZ, _probeSampledSec);

        var resolved = _probeObjectiveBuilder.ResolvedHazards;
        if (resolved.IsEmpty)
            return _probeDomain.ContainsWalkable(toXZ, _probeSampledSec);

        return IsSegmentSafeForTeleport(
            in _probeDomain,
            resolved,
            fromXZ,
            toXZ,
            _probeSampledSec,
            _probeSampledSec + SafetyProbeHorizonSec,
            _probeSafetyMargin);
    }

    /// <summary>判断是否应由机制避险接管移动仲裁（防玩家与 DutyFlow 饥饿）。</summary>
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
        bool suppressPureWalkTakeover = false)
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

        if (goalIsMandatory && !goal.IsSatisfiedAt(playerXZ, playerState.HasActiveLeyLines) && movePermitted)
        {
            reason = MechanicsTakeoverReason.MandatoryGoal;
            return true;
        }

        var allowHazardTakeover = !suppressPureWalkTakeover
            && (hasActiveHazardOrBranch || !isUnboundedArena || goal.Kind != GoalKind.None);
        if (allowHazardTakeover && movePermitted && result.NeedsMove && result.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined or SolveTier.Unavoidable)
        {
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
                latencyBufferSec: 0f);
            if (state != KnockbackImmunityState.ImmuneCovered)
                return true;
        }

        return false;
    }

    /// <summary>按三档诉求构建非阻塞冲刺预约请求（零堆分配）。</summary>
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
        out SprintScheduleRequest request)
    {
        request = default;

        var walkMissesMandatoryDeadline = result.PlanNeedsMove
            && result.RequiredMoveDistanceYalms > 0.1f
            && float.IsFinite(result.TimeUntilMandatoryMoveSec)
            && result.TimeUntilMandatoryMoveSec >= 0f
            && (result.RequiredMoveDistanceYalms / NormalMoveSpeedYalmsPerSec) > result.TimeUntilMandatoryMoveSec + 0.10f
            && (result.RequiredMoveDistanceYalms / SprintMoveSpeedYalmsPerSec) <= result.TimeUntilMandatoryMoveSec + 0.60f;
        var isSurvivalSprint = (result.WantSprint
            && (result.UrgencyTier is GuideUrgencyTier.SprintRequired or GuideUrgencyTier.Unavoidable
                || result.MustInterruptCast
                || result.Regime == CasterMovementRegime.EmergencyBreak
                || (float.IsFinite(result.SlackToDeadlineSec) && result.SlackToDeadlineSec <= 0.35f)
                || (goalIsMandatory && result.UrgencyTier >= GuideUrgencyTier.Critical)))
            || walkMissesMandatoryDeadline;

        if (isSurvivalSprint)
        {
            long ponrOffsetMs;
            if (result.MustInterruptCast
                || result.Regime == CasterMovementRegime.EmergencyBreak
                || (float.IsFinite(result.SlackToDeadlineSec) && result.SlackToDeadlineSec <= 0f))
            {
                ponrOffsetMs = 0L;
            }
            else if (float.IsFinite(result.SlackToDeadlineSec))
            {
                ponrOffsetMs = (long)Math.Clamp(result.SlackToDeadlineSec * 1000f, 0f, 3_000f);
            }
            else if (float.IsFinite(result.TimeUntilMandatoryMoveSec) && result.TimeUntilMandatoryMoveSec >= 0f)
            {
                ponrOffsetMs = (long)Math.Clamp(result.TimeUntilMandatoryMoveSec * 1000f, 0f, 2_000f);
            }
            else
            {
                ponrOffsetMs = 500L;
            }

            var deadlineOffsetMs = float.IsFinite(result.EarliestThreatSec) && result.EarliestThreatSec > nowSec
                ? (long)Math.Clamp((result.EarliestThreatSec - nowSec) * 1000f, 1_500f, 6_000f)
                : Math.Max(ponrOffsetMs + 1_000L, 2_500L);

            var ponrMs = nowMs + ponrOffsetMs;
            var deadlineMs = Math.Max(ponrMs + 500L, nowMs + deadlineOffsetMs);
            request = new SprintScheduleRequest(
                EarliestMs: nowMs,
                PonrMs: ponrMs,
                DeadlineMs: deadlineMs,
                Priority: SprintSchedulePriority.MandatoryHard,
                Source: MechanicsSprintSource);
            return true;
        }

        var multiWaveRequiresSprint = false;
        var multiWaveCount = 0;
        var multiWaveTotalDist = 0f;
        var earliestWaveDelaySec = float.PositiveInfinity;
        var latestWaveEndSec = nowSec;
        var lastCountedStage = -1;
        var horizonEndSec = nowSec + MultiWavePreOpenHorizonSec;

        for (var i = 0; i < trajectorySegments.Length; i++)
        {
            ref readonly var seg = ref trajectorySegments[i];
            if (seg.MoveMode is TrajectoryMoveMode.Wait or TrajectoryMoveMode.Stop)
                continue;

            var segDist = Vector2.Distance(seg.StartXZ, seg.EndXZ);
            if (segDist < 0.25f)
                continue;

            var segEndSec = float.IsFinite(seg.ArriveAtSec) ? seg.ArriveAtSec : nowSec;
            var segStartSec = MathF.Max(nowSec, segEndSec - (segDist / NormalMoveSpeedYalmsPerSec));
            if (segStartSec > horizonEndSec)
                continue;

            if (seg.RequiresSprint)
                multiWaveRequiresSprint = true;
            if (seg.StageIndex != lastCountedStage)
            {
                lastCountedStage = seg.StageIndex;
                multiWaveCount++;
            }
            multiWaveTotalDist += segDist;
            var delaySec = MathF.Max(0f, segStartSec - nowSec);
            if (delaySec < earliestWaveDelaySec)
                earliestWaveDelaySec = delaySec;
            if (segEndSec > latestWaveEndSec)
                latestWaveEndSec = segEndSec;
        }

        var isMultiWavePreOpen = multiWaveRequiresSprint
            || (multiWaveCount >= 2 && multiWaveTotalDist >= MultiWavePreOpenDistanceYalms);
        if (sinkWantSprint || result.WantSprint || isMultiWavePreOpen)
        {
            var preOpenLeadOffsetMs = (!sinkWantSprint && !result.WantSprint && float.IsFinite(earliestWaveDelaySec) && earliestWaveDelaySec > 4.0f)
                ? (long)Math.Clamp((earliestWaveDelaySec - 2.0f) * 1000f, 0f, 6_000f)
                : 0L;
            var earliestMs = nowMs + preOpenLeadOffsetMs;
            var waveSpanMs = latestWaveEndSec > nowSec
                ? (long)Math.Clamp((latestWaveEndSec - nowSec) * 1000f, 3_000f, 10_000f)
                : 4_000L;
            var deadlineMs = Math.Max(earliestMs + 3_000L, nowMs + waveSpanMs);
            var ponrMs = Math.Min(deadlineMs, earliestMs + 2_000L);
            request = new SprintScheduleRequest(
                EarliestMs: earliestMs,
                PonrMs: ponrMs,
                DeadlineMs: deadlineMs,
                Priority: SprintSchedulePriority.ContingencySafety,
                Source: MechanicsSprintSource);
            return true;
        }

        if (!inCombat || hasTimelineOrStrategySprintReserve || !result.PlanNeedsMove || result.RequiredMoveDistanceYalms < UptimeSprintMinDistanceYalms)
            return false;

        var role = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role);
        var meleeUptimeBenefit = (role is JobRole.MeleeDps or JobRole.Tank
                || goal.Kind is GoalKind.MeleeTargetRing or GoalKind.PositionalSector)
            && FrameQuery.HasAttackableTarget(in frame);
        var casterUptimeBenefit = isTurretMode
            && result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.SlidecastRatchet;

        if (!meleeUptimeBenefit && !casterUptimeBenefit)
            return false;

        request = new SprintScheduleRequest(
            EarliestMs: nowMs,
            PonrMs: nowMs + 2_500L,
            DeadlineMs: nowMs + 3_500L,
            Priority: SprintSchedulePriority.UptimeOptimization,
            Source: MechanicsSprintSource);
        return true;
    }

    internal static bool IsSolverLeavingLeyLines(
        in SolverResult result,
        Vector2 leyLinesCenterXZ,
        float effectiveRadiusYalms) =>
        (result.PlanNeedsMove || result.NeedsMove || result.Regime != CasterMovementRegime.TurretHold)
        && Vector2.Distance(result.TargetPoint, leyLinesCenterXZ) > effectiveRadiusYalms;

    internal static bool IsSegmentSafeForTeleport(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float toSec,
        float margin)
    {
        if (!domain.ContainsWalkable(endXZ, fromSec))
            return false;

        var dist = Vector2.Distance(startXZ, endXZ);
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.5f), 2, 64);
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var p = Vector2.Lerp(startXZ, endXZ, t);
            if (!domain.ContainsWalkable(p, fromSec))
                return false;
            if (EvaluateMinHazardSdfOverWindow(hazards, p, fromSec, toSec, margin) < 0f)
                return false;
        }

        return true;
    }

    internal static float EvaluateMinHazardSdfOverWindow(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin)
    {
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.EndSec <= fromSec || h.StartSec > toSec || h.DangerWeight <= 0f)
                continue;

            var tStart = MathF.Max(fromSec, h.StartSec);
            var tEnd = MathF.Min(toSec, h.EndSec);
            var sdf = h.SignedDistanceAt(pointXZ, tStart) - margin;
            if (sdf < minSdf)
                minSdf = sdf;

            if (h.IsMovingOrRotating && tEnd > tStart + 1e-4f)
            {
                var tMid = (tStart + tEnd) * 0.5f;
                var midSdf = h.SignedDistanceAt(pointXZ, tMid) - margin;
                if (midSdf < minSdf)
                    minSdf = midSdf;
                var endSdf = h.SignedDistanceAt(pointXZ, tEnd) - margin;
                if (endSdf < minSdf)
                    minSdf = endSdf;
            }
        }

        return minSdf;
    }

    private static bool TryPickContinuousMoveTarget(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        float safetyMargin,
        out Vector2 targetXZ)
    {
        const float StepYalms = 1.2f;
        var baseIdx = ((int)MathF.Floor(nowSec / 0.35f)) & 3;
        for (var i = 0; i < 4; i++)
        {
            var dirIdx = (baseIdx + i) & 3;
            var offset = dirIdx switch
            {
                0 => new Vector2(StepYalms, 0f),
                1 => new Vector2(0f, StepYalms),
                2 => new Vector2(-StepYalms, 0f),
                _ => new Vector2(0f, -StepYalms)
            };
            var cand = playerXZ + offset;
            if (domain.ContainsWalkable(cand, nowSec)
                && !CombatObjectiveBuilder.IsPointInsideAnyHazard(activeHazards, cand, nowSec, safetyMargin))
            {
                targetXZ = cand;
                return true;
            }
        }

        targetXZ = playerXZ;
        return false;
    }

    private static bool TrySelectRecommendedTeleportAlly(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        AllyKinematicsTracker allyKinematics,
        in WalkableDomain domain,
        Vector2 playerXZ,
        Vector2 targetXZ,
        ReadOnlySpan<HazardPrimitive> resolvedHazards,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        float nowSec,
        float safetyMargin,
        float moveSpeed,
        bool wouldMissSprintDeadline,
        float timeUntilMandatoryMoveSec,
        bool hasPreferredMask,
        in PreferredAmAlliesHint preferredHint,
        out ulong bestAllyId,
        out float bestGainYalms)
    {
        bestAllyId = 0UL;
        bestGainYalms = 0f;
        var bestScore = float.NegativeInfinity;
        var bestLandingXZ = Vector2.Zero;
        var walkDist = Vector2.Distance(playerXZ, targetXZ);
        var landingSec = nowSec + TeleportLandingLeadSec;
        var dwellEndSec = landingSec + TeleportLandingDwellSec;
        var playerId = frame.Player.ObjectId;
        var party = frame.Party.Span;

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL
                || m.ObjectId == playerId
                || m.IsDead == true
                || m.IsTargetable == false
                || m.PositionYalms is not { } mp)
                continue;

            var allyXZ = new Vector2(mp.X, mp.Z);
            if (Vector2.Distance(playerXZ, allyXZ) > MaxAetherialManipRangeYalms)
                continue;

            var allyVel = Vector2.Zero;
            if (allyKinematics.TryGetKinematics(m.ObjectId, out var kin) && kin.HasValidVelocity && !kin.IsIncapacitated)
                allyVel = kin.Velocity;

            var landingXZ = allyXZ + (allyVel * TeleportLandingLeadSec);
            if (!domain.ContainsWalkable(landingXZ, landingSec))
                continue;
            if (EvaluateMinHazardSdfOverWindow(resolvedHazards, landingXZ, landingSec, dwellEndSec, safetyMargin) < 0f)
                continue;
            if (IsInsideOwnerSpreadHazard(rawHazards, m.ObjectId, landingXZ, landingSec, dwellEndSec, safetyMargin))
                continue;

            var toAllyFromTarget = landingXZ - targetXZ;
            var remDist = toAllyFromTarget.Length();
            var movingAwaySpeed = remDist > 1e-4f
                ? Vector2.Dot(allyVel, toAllyFromTarget / remDist)
                : 0f;

            var gain = walkDist
                - remDist
                - TeleportCastOverheadPenaltyYalms
                - (movingAwaySpeed > TeleportMovingAwaySpeedThresholdYps ? TeleportMovingAwayPenaltyYalms : 0f);

            var resolvedPos = partyRoster.GetPosition(m.ObjectId);
            if (resolvedPos == PartyPosition.None)
                resolvedPos = m.ResolvedPartyPosition;
            var isPreferred = hasPreferredMask
                && preferredHint.PreferredMask != PartyPositionMask.None
                && preferredHint.PreferredMask.Matches(resolvedPos);

            var score = gain + (isPreferred ? TeleportPreferredTieBreakBonus : 0f);
            if (score > bestScore)
            {
                bestScore = score;
                bestAllyId = m.ObjectId;
                bestGainYalms = gain;
                bestLandingXZ = landingXZ;
            }
        }

        if (bestAllyId == 0UL)
            return false;

        var rescuesTimeout = wouldMissSprintDeadline
            && bestGainYalms > 0f
            && (TeleportLandingLeadSec + (Vector2.Distance(bestLandingXZ, targetXZ) / MathF.Max(0.1f, moveSpeed))) <= timeUntilMandatoryMoveSec;
        if (bestGainYalms >= MinTeleportGainYalms || rescuesTimeout)
            return true;

        bestAllyId = 0UL;
        bestGainYalms = 0f;
        return false;
    }

    private static bool IsInsideOwnerSpreadHazard(
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ulong ownerEntityId,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin)
    {
        if (ownerEntityId == 0UL)
            return false;
        for (var i = 0; i < rawHazards.Length; i++)
        {
            ref readonly var h = ref rawHazards[i];
            if (h.OwnerEntityId != ownerEntityId || h.DangerWeight <= 0f || h.EndSec <= fromSec || h.StartSec > toSec)
                continue;
            var t = MathF.Max(fromSec, h.StartSec);
            if (h.SignedDistanceAt(pointXZ, t) < margin)
                return true;
        }

        return false;
    }

    private static bool IsDirectionInsideActiveForbiddenArc(
        float directionRad,
        ReadOnlySpan<ForbiddenFacingArc> arcs,
        float nowSec,
        in LatencyBudgetModel budget)
    {
        for (var i = 0; i < arcs.Length; i++)
        {
            ref readonly var arc = ref arcs[i];
            if (arc.HalfAngleRad <= 1e-5f)
                continue;
            var preLockSec = budget.ComputeFacingPreLockSec(arc.IsReturnStun);
            if (nowSec < arc.ActivateAtSec - preLockSec || nowSec > arc.ExpireAtSec)
                continue;

            var diff = MathF.Abs(MechanicsMath.WrapAngleRad(directionRad - arc.CenterAngleRad));
            if (diff <= arc.HalfAngleRad + 0.02f)
                return true;
        }

        return false;
    }

    private bool HasUpcomingSprintReservation(in CombatFrame frame, string curStageId)
    {
        var schedule = _timelineSnapshot?.Current;
        if (schedule is not null)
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

    private void ResetContextLogEdge()
    {
        _hasLoggedContext = false;
        _lastLoggedContextSession = null;
        _lastLoggedContextFile = null;
    }

    private void MaybeLogTrustContext(
        in EncounterDebugInfo encounterInfo,
        string? activeModuleName,
        string stageId,
        bool controlMove,
        in ArenaBounds arena,
        BossArenaGate arenaGate)
    {
        var session = CombatLog.Current;
        var activeFile = session?.ActiveFilePath;
        var dutyKey = encounterInfo.DutyKey ?? string.Empty;
        var scriptState = encounterInfo.ScriptState;
        var modName = activeModuleName ?? string.Empty;
        var curStage = stageId ?? string.Empty;
        var bossEngaged = arenaGate.IsBossEngaged;
        var gateAllows = arenaGate.LastAllows;
        var holeCount = arena.Kind == ArenaBoundsKind.Composite && arena.Holes.Length > 1
            ? arena.Holes.Length - 1
            : 0;

        var unchanged = _hasLoggedContext
            && ReferenceEquals(session, _lastLoggedContextSession)
            && string.Equals(activeFile, _lastLoggedContextFile, StringComparison.Ordinal)
            && string.Equals(dutyKey, _lastLoggedDutyKey, StringComparison.Ordinal)
            && scriptState == _lastLoggedScriptState
            && string.Equals(modName, _lastLoggedActiveModule, StringComparison.Ordinal)
            && string.Equals(curStage, _lastLoggedStageId, StringComparison.Ordinal)
            && controlMove == _lastLoggedControlMove
            && bossEngaged == _lastLoggedBossEngaged
            && gateAllows == _lastLoggedArenaGateAllows
            && arena.Kind == _lastLoggedArenaKind
            && MathF.Abs(arena.Center.X - _lastLoggedArenaCenter.X) <= 0.05f
            && MathF.Abs(arena.Center.Y - _lastLoggedArenaCenter.Y) <= 0.05f
            && MathF.Abs(arena.Param1 - _lastLoggedArenaP1) <= 0.05f
            && MathF.Abs(arena.Param2 - _lastLoggedArenaP2) <= 0.05f
            && MathF.Abs(arena.RotationRadians - _lastLoggedArenaRot) <= 0.01f
            && holeCount == _lastLoggedArenaHoleCount;

        if (unchanged)
            return;

        _hasLoggedContext = true;
        _lastLoggedContextSession = session;
        _lastLoggedContextFile = activeFile;
        _lastLoggedDutyKey = dutyKey;
        _lastLoggedScriptState = scriptState;
        _lastLoggedActiveModule = modName;
        _lastLoggedStageId = curStage;
        _lastLoggedControlMove = controlMove;
        _lastLoggedBossEngaged = bossEngaged;
        _lastLoggedArenaGateAllows = gateAllows;
        _lastLoggedArenaKind = arena.Kind;
        _lastLoggedArenaCenter = arena.Center;
        _lastLoggedArenaP1 = arena.Param1;
        _lastLoggedArenaP2 = arena.Param2;
        _lastLoggedArenaRot = arena.RotationRadians;
        _lastLoggedArenaHoleCount = holeCount;

        var arenaFields = MechanicsUnplannedHitTracker.BuildArenaFields(in arena);
        CombatLog.TrustContext(
            dutyKey.Length == 0 ? null : dutyKey,
            scriptState.ToString(),
            modName.Length == 0 ? null : modName,
            curStage.Length == 0 ? null : curStage,
            controlMove,
            bossEngaged,
            gateAllows,
            arenaFields,
            src: nameof(MechanicsCoordinator));
    }

    private static uint? FindTopHazardActionId(
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardMetadata> metas,
        Vector2 playerXZ,
        float nowSec)
    {
        var count = Math.Min(hazards.Length, metas.Length);
        uint bestActionId = 0u;
        var bestSdf = float.PositiveInfinity;
        for (var i = 0; i < count; i++)
        {
            var aid = metas[i].ActionId;
            if (aid == 0u)
                continue;

            var sdf = hazards[i].SignedDistanceAt(playerXZ, nowSec);
            if (!float.IsFinite(sdf))
                continue;

            if (bestActionId == 0u || sdf < bestSdf)
            {
                bestActionId = aid;
                bestSdf = sdf;
            }
        }

        return bestActionId > 0u ? bestActionId : null;
    }
}
