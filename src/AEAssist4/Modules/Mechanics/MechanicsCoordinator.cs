using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.Movement;
using Dalamud.Plugin.Services;

namespace AEAssist4.Mechanics;

/// <summary>Reason why <see cref="MechanicsCoordinator"/> requested movement takeover this frame.</summary>
public enum MechanicsTakeoverReason : byte
{
    /// <summary>No movement takeover requested.</summary>
    None = 0,
    /// <summary>Pure visual-assist mode (<c>ControlMovement == false</c>).</summary>
    VisualAssistOnly = 1,
    /// <summary>Active hazard or arena-edge escape required.</summary>
    HazardAvoidance = 2,
    /// <summary>Mandatory stack/spread/tower/move-to goal unsatisfied.</summary>
    MandatoryGoal = 3,
    /// <summary>Un-immunized imminent knockback pre-positioning window.</summary>
    KnockbackPrePosition = 4,
    /// <summary>Gaze or forced-march facing lock active.</summary>
    FacingLock = 5,
    /// <summary>Calm-frame melee positional micro-steering without active hazards.</summary>
    PositionalSteer = 6,
    /// <summary>Non-hazard combat attack-ring walk approach.</summary>
    CombatApproach = 7
}

/// <summary>Read-only diagnostic entry for a single combinatorial slot solver stage.</summary>
public readonly record struct SlotDebugEntry(
    byte StageIndex,
    uint RuleId,
    int SelfSlotIndex,
    int StandardSelfSlotIndex,
    RebindGatePhase GatePhase,
    SlotRebindReason RebindReason,
    bool IsSelfLocked,
    int TotalSelfRebinds,
    byte TabuMask,
    Vector2 SelfAnchorXZ);

/// <summary>
/// 机制避险瘦协调门面（单线程、严格惰性）：
/// 将机制避险管线拆解为 4 个职责单一的协作组件——
/// <see cref="EncounterPerceptionPipeline"/>（选敌前置感知与 16 槽优先目标）、
/// <see cref="CombatObjectiveBuilder"/>（选敌后多层硬约束、连续输出价值场、防击退仲裁与位移能力映射）、
/// <see cref="TacticalPlannerRuntime"/>（多波前瞻与求解运行时、雷达快照与吃伤统计）、
/// <see cref="TacticalActuationBridge"/>（双通道移动/面向/冲刺/主动离散位移/世界提示执行桥接），
/// 同时 100% 兼容既有公开 API、DI 注册与回归测试。
/// </summary>
public sealed class MechanicsCoordinator : ICombatFrameConsumer, IMicroMovementSource, IMechanicsRadarStateSource, IDisposable
{
    /// <summary>机制协调器提交非阻塞冲刺预约时使用的稳定来源标识。</summary>
    internal const string MechanicsSprintSource = TacticalActuationBridge.MechanicsSprintSource;

    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly EncounterPerceptionPipeline _perception;
    private readonly CombatObjectiveBuilder _objectiveBuilder;
    private readonly TacticalPlannerRuntime _plannerRuntime;
    private readonly TacticalActuationBridge _actuationBridge;
    private readonly IMobilityLeaseChannel? _mobilityLeaseChannel;
    private readonly MechanicsPluginConflictGuard? _conflictGuard;
    private readonly bool _ownsPlannerRuntime;

    private MobilityLease _mobilityLease;
    private bool _hasManualMobilityLeaseOverride;
    private Vector2 _freezingPreferredDir;
    private bool _wasActive;
    private bool _wasControllingMovement;
    private bool _lastRaisePositionUnsafe;
    private long? _lastRaiseNextAoeInMs;
    private CombatLogSession? _lastInactiveLogSession;
    private string? _lastInactiveLogFile;
    private byte _lastLoggedInactiveSignature;
    private bool _disposed;

    /// <summary>构造瘦机制避险协调门面（DI 与直接单元测试共用同一入口，零破坏兼容）。</summary>
    public MechanicsCoordinator(
        Configuration configuration,
        EncounterHost encounterHost,
        AutoHazardSensor hazardSensor,
        MechanicsSolveDispatcher solveDispatcher,
        MechanicsWorldHintsChannel hintsChannel,
        MechanicsUnplannedHitTracker unplannedHits,
        ITimelineTurretGuidanceChannel? turretGuidance = null,
        ICasterMoveCommitmentChannel? moveCommitment = null,
        RollingWalkablePatch? corridorPatch = null,
        CombatPositioningGoalChannel? combatGoalChannel = null,
        RollingPatchSampler? patchSampler = null,
        ICondition? condition = null,
        IMemApiAura? auras = null,
        IMemApiAction? actions = null,
        MovementArbiter? movementArbiter = null,
        MechanicsActuationCoordinator? actuationCoordinator = null,
        IServiceProvider? services = null,
        CombatTimelineService? timelineSnapshot = null,
        MeleePositionalSnapshotChannel? positionalChannel = null,
        EncounterPerceptionPipeline? perceptionPipeline = null,
        CombatObjectiveBuilder? objectiveBuilder = null,
        TacticalPlannerRuntime? plannerRuntime = null,
        TacticalActuationBridge? actuationBridge = null,
        IMobilityLeaseChannel? mobilityLeaseChannel = null,
        IMeleePositionalPlanChannel? positionalPlanChannel = null,
        ITimelinePositionalGuidanceChannel? positionalGuidance = null,
        MechanicsPluginConflictGuard? conflictGuard = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _encounterHost = encounterHost ?? throw new ArgumentNullException(nameof(encounterHost));
        _mobilityLeaseChannel = mobilityLeaseChannel;
        _conflictGuard = conflictGuard;
        ArgumentNullException.ThrowIfNull(hazardSensor);
        ArgumentNullException.ThrowIfNull(solveDispatcher);
        ArgumentNullException.ThrowIfNull(hintsChannel);
        ArgumentNullException.ThrowIfNull(unplannedHits);

        _perception = perceptionPipeline ?? new EncounterPerceptionPipeline(
            configuration,
            encounterHost,
            hazardSensor,
            hintsChannel,
            corridorPatch,
            patchSampler,
            condition,
            auras,
            movementArbiter,
            conflictGuard: conflictGuard);

        _objectiveBuilder = objectiveBuilder ?? new CombatObjectiveBuilder(
            configuration,
            encounterHost,
            positionalChannel,
            turretGuidance,
            moveCommitment,
            combatGoalChannel,
            actions,
            auras,
            movementArbiter,
            timelineSnapshot,
            services,
            positionalPlanChannel,
            positionalGuidance);

        _ownsPlannerRuntime = plannerRuntime is null;
        _plannerRuntime = plannerRuntime ?? new TacticalPlannerRuntime(
            configuration,
            encounterHost,
            solveDispatcher,
            unplannedHits,
            patchSampler,
            movementArbiter);

        _actuationBridge = actuationBridge ?? new TacticalActuationBridge(
            configuration,
            encounterHost,
            hintsChannel,
            actuationCoordinator,
            movementArbiter,
            timelineSnapshot,
            services);
    }

    /// <summary>选敌前置机制感知管线组件。</summary>
    public EncounterPerceptionPipeline Perception => _perception;

    /// <summary>选敌后战斗目标与硬约束构造器组件。</summary>
    public CombatObjectiveBuilder ObjectiveBuilder => _objectiveBuilder;

    /// <summary>战术求解与雷达快照运行时组件。</summary>
    public TacticalPlannerRuntime PlannerRuntime => _plannerRuntime;

    /// <summary>双通道执行与主动离散位移桥接组件。</summary>
    public TacticalActuationBridge ActuationBridge => _actuationBridge;

    /// <summary>供单元测试注入替代 <see cref="ICombatRoutineService"/>。</summary>
    internal void SetCombatRoutineServiceForTest(ICombatRoutineService? combatRoutine)
        => _actuationBridge.SetCombatRoutineServiceForTest(combatRoutine);

    /// <summary>供单元测试直接注入 <see cref="CombatScheduler"/> 验证主动离散位移闭环。</summary>
    internal void SetCombatSchedulerForTest(CombatScheduler? scheduler)
        => _actuationBridge.SetCombatSchedulerForTest(scheduler);

    /// <summary>设置当前帧生效的 ACR 位移租约（显式覆写通道仲裁，供宿主桥接或回归测试使用）。</summary>
    public void SetMobilityLease(in MobilityLease lease)
    {
        _mobilityLease = lease;
        _hasManualMobilityLeaseOverride = true;
    }

    /// <summary>最近一帧向战斗调度器提交的冲刺预约请求（无预约时为 null）。</summary>
    public SprintScheduleRequest? LastSprintRequest => _actuationBridge.LastSprintRequest;

    /// <summary>最近一帧向战斗调度器提交的主动离散位移预约请求（无预约时为 null）。</summary>
    public MobilityScheduleRequest? LastMobilityRequest => _actuationBridge.LastMobilityRequest;

    /// <summary>最近一次位移归属观测结果（仅匹配落点且安全时允许重锚）。</summary>
    public DisplacementAttributionOutcome LastDisplacementOutcome => _actuationBridge.LastDisplacementOutcome;

    /// <summary>当前是否允许按实测位置重锚。</summary>
    public bool LastDisplacementReanchorAllowed => _actuationBridge.LastDisplacementReanchorAllowed;

    /// <summary>允许重锚时使用的实测位置 XZ。</summary>
    public Vector2 LastDisplacementReanchorPositionXZ => _actuationBridge.LastDisplacementReanchorPositionXZ;

    /// <summary>当前位移归属阶段。</summary>
    public DisplacementAttributionPhase DisplacementPhase => _actuationBridge.DisplacementPhase;

    /// <summary>是否仍跟踪在途位移预期。</summary>
    public bool HasDisplacementExpectation => _actuationBridge.HasDisplacementExpectation;

    /// <summary>最近一帧构造的活跃凝视与禁止朝向弧段切片。</summary>
    public ReadOnlySpan<ForbiddenFacingArc> LastForbiddenArcs => _objectiveBuilder.ForbiddenArcs;

    /// <summary>最近一帧有效方向约束快照（多眼/反向/薄冰/强制移动/显式锁向/格挡/全局禁向）。</summary>
    public FacingConstraintSnapshot LastFacingGate => _objectiveBuilder.LastFacingGate;

    /// <summary>最近一帧求得的有效目标规约。</summary>
    public GoalSpec LastEffectiveGoal => _objectiveBuilder.LastEffectiveGoal;

    /// <summary>最近一帧构造的多层硬约束缓冲。</summary>
    public HardConstraintBuffer LastHardConstraints => _objectiveBuilder.LastHardConstraints;

    /// <summary>最近一帧构造的全职业连续战斗输出价值场。</summary>
    public CombatValueField LastCombatValueField => _objectiveBuilder.LastCombatValueField;

    /// <summary>最近一帧宿主与机制协同产出的近战身位可行性与真北规划反馈。</summary>
    public MeleePositionalFeedback LastMeleePositionalFeedback => _objectiveBuilder.LastMeleePositionalFeedback;

    /// <summary>最近一帧近战身位执行协调状态机终态。</summary>
    public PositionalExecutionState LastPositionalExecutionState => _objectiveBuilder.LastPositionalExecutionState;

    /// <summary>最近一帧本地玩家是否处于移动即打断的引导/定身态（如忍者天地人、武士默想）。</summary>
    internal bool LastChannelFreezeActive => _objectiveBuilder.LastChannelFreezeActive;

    /// <summary>最近一帧映射的可用离散位移能力缓冲。</summary>
    public MobilityOptionBuffer LastMobilityOptions => _objectiveBuilder.LastMobilityOptions;

    /// <summary>最近一帧防击退统一仲裁结果。</summary>
    public KnockbackArbitrationPlan LastKnockbackPlan => _objectiveBuilder.LastKnockbackPlan;

    /// <summary>最近一帧阶段编排规划评估结果。</summary>
    public PhaseChoreographyEvaluation LastChoreographyEvaluation => _objectiveBuilder.LastChoreographyEvaluation;

    /// <summary>最近一帧机制求解器与宿主防击退之间的协同模式。</summary>
    public AntiKnockbackPlanMode LastAntiKnockbackPlan => _objectiveBuilder.LastAntiKnockbackPlan;

    /// <summary>最近一帧实际送入求解器的未来前瞻威胁数量。</summary>
    public int LastFutureHazardCount => _plannerRuntime.LastFutureHazardCount;

    /// <summary>最近一帧求解器产出的离散位移边动作。</summary>
    public PlannedMobilityAction LastPlannedMobility => _plannerRuntime.LastPlannedMobility;

    /// <summary>最近一帧动态收敛后实际体现的额外安全余量（yalms）。</summary>
    public float LastEffectiveExtraClearanceYalms => _plannerRuntime.LastEffectiveExtraClearanceYalms;

    /// <summary>Latest micro-movement and facing-lock request for <see cref="MovementArbiter"/>.</summary>
    public MicroMovementRequest LatestMicroRequest => _actuationBridge.LatestMicroRequest;

    /// <summary>读取当前帧机制感知的站位危险与必吃 AoE 倒计时（供无移动接管时的复活无敌保护复用）。</summary>
    internal void ReadRaiseDangerHints(out bool isPositionUnsafe, out long? nextAoeInMs)
    {
        if (!_wasActive || _disposed)
        {
            isPositionUnsafe = false;
            nextAoeInMs = null;
            return;
        }

        isPositionUnsafe = _lastRaisePositionUnsafe;
        nextAoeInMs = _lastRaiseNextAoeInMs;
    }

    /// <summary>Whether the last evaluated frame considered the player position safe.</summary>
    public bool LastPlayerThoughtSafe => _plannerRuntime.LastPlayerThoughtSafe;

    /// <summary>Last solved hazard count.</summary>
    public int LastHazardCount => _objectiveBuilder.MergedHazards.Length;

    /// <summary>Last combat-frame hostile presence flag (for DutyFlow).</summary>
    public bool LastHasNearbyHostiles => _perception.LastHasNearbyHostiles;

    /// <summary>Whether the last frame actively requested movement takeover.</summary>
    public bool LastTakeoverActive => _actuationBridge.LastTakeoverActive;

    /// <summary>Reason corresponding to <see cref="LastTakeoverActive"/>.</summary>
    public MechanicsTakeoverReason LastTakeoverReason => _actuationBridge.LastTakeoverReason;

    /// <summary>Last effective arena bounds after <see cref="BossArenaGate"/> gating.</summary>
    public ArenaBounds LastArenaBounds => _perception.LastArenaBounds;

    /// <summary>Boss arena gate diagnostic state.</summary>
    public bool IsBossEngaged => _perception.IsBossEngaged;

    /// <summary>Whether the boss arena gate allowed bounds on the last frame.</summary>
    public bool LastArenaGateAllows => _perception.LastArenaGateAllows;

    /// <summary>Last signed distance inside the arena bounds (positive inside).</summary>
    public float LastArenaSignedDistanceInside => _perception.LastArenaSignedDistanceInside;

    /// <summary>Last published monotonic timestamp in seconds.</summary>
    public float LastSampledSec => _perception.LastSampledSec;

    /// <summary>Read-only access to the encounter host diagnostics.</summary>
    public EncounterDebugInfo GetEncounterDebugInfo() => _encounterHost.GetDebugInfo();

    /// <summary>获取动态物理地面采样与脚本交叉验证只读诊断快照。</summary>
    public DynamicFloorDebugInfo GetDynamicFloorDebugInfo() => _perception.GetDynamicFloorDebugInfo();

    /// <summary>Read-only access to the solve dispatcher diagnostics.</summary>
    public SolveDispatchStats GetSolveStats() => _plannerRuntime.GetSolveStats();

    /// <summary>Read-only access to recent unplanned hit records.</summary>
    public int CopyRecentUnplannedHits(Span<UnplannedHitRecord> destination) => _plannerRuntime.CopyRecentUnplannedHits(destination);

    /// <summary>Total unplanned hits observed.</summary>
    public int TotalUnplannedHitCount => _plannerRuntime.TotalUnplannedHitCount;

    /// <summary>Clears in-memory unplanned hit history.</summary>
    public void ClearUnplannedHitHistory() => _plannerRuntime.ClearUnplannedHitHistory();

    /// <summary>Copies the active merged hazards and metadata for diagnostics (zero allocation).</summary>
    public int CopyActiveHazards(Span<RadarHazardItem> destination) => _objectiveBuilder.CopyActiveHazards(destination, _perception.LastSampledSec);

    /// <summary>Copies the active resolved hazard primitives for movement safety checks (zero allocation).</summary>
    public int CopyResolvedHazardPrimitives(Span<HazardPrimitive> destination) => _objectiveBuilder.CopyResolvedHazardPrimitives(destination);

    /// <summary>Copies active combinatorial slot solver diagnostics (zero allocation).</summary>
    public int CopySlotDebugEntries(Span<SlotDebugEntry> destination) => _objectiveBuilder.CopySlotDebugEntries(destination);

    /// <inheritdoc />
    public bool RequiresFullFrameSampling =>
        _conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) != true
        && _configuration.Mechanics.ComputeIsEffectivelyActive();

    /// <inheritdoc />
    public bool IsRadarVisible =>
        _conflictGuard?.IsBlocked != true
        && _configuration.Mechanics.Radar.Enabled
        && _plannerRuntime.HasRadarSnapshot;

    /// <inheritdoc />
    public bool Is3DProjectionEnabled =>
        _conflictGuard?.IsBlocked != true
        && _configuration.Mechanics.Enabled
        && _configuration.Mechanics.Radar.ShowWorld3DOverlay
        && _plannerRuntime.HasRadarSnapshot;

    /// <summary>当前是否因冲突避险插件而被阻塞。</summary>
    internal bool IsConflictBlocked => _conflictGuard?.IsBlocked == true;

    /// <summary>当前检测到的冲突避险插件名称（无冲突为空串）。</summary>
    internal string ConflictingPluginName => _conflictGuard?.ConflictingPluginName ?? string.Empty;

    /// <summary>当检测到冲突插件时立即自动关闭开关、释放控制并清空可视快照。</summary>
    internal void DeactivateIfConflictBlocked()
    {
        if (_conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) != true)
            return;

        if (_wasActive)
            DeactivateAndRelease();
        else
            _plannerRuntime.ClearVisualSnapshot();
    }

    /// <inheritdoc />
    public RadarOrientationMode OrientationMode => _configuration.Mechanics.Radar.Orientation;

    /// <inheritdoc />
    public float ZoomScale => _configuration.Mechanics.Radar.ZoomScale;

    /// <inheritdoc />
    public bool TryGetSnapshot(out RadarRenderSnapshot snapshot) => _plannerRuntime.TryGetSnapshot(out snapshot);

    /// <inheritdoc />
    public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped)
    {
        if (_disposed)
            return;

        var settings = _configuration.Mechanics;
        var isConflictBlocked = _conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true;
        var active = !isConflictBlocked && settings.ComputeIsEffectivelyActive();
        var isPvp = frame.Encounter.IsPvp == true;
        if (!active || isPvp)
        {
            var wasActive = _wasActive;
            if (wasActive)
                DeactivateAndRelease();
            else if (isConflictBlocked)
                _plannerRuntime.ClearVisualSnapshot();
            MaybeLogInactiveState(in frame, settings, isPvp, isConflictBlocked, wasActive);
            return;
        }

        if (!_wasActive)
        {
            _lastInactiveLogSession = null;
            _lastInactiveLogFile = null;
            _lastLoggedInactiveSignature = 0;
        }

        var controlMove = settings.Enabled && settings.ControlMovement;
        if (_wasControllingMovement && !controlMove)
        {
            _freezingPreferredDir = Vector2.Zero;
            _actuationBridge.HandleControlMovementDisabled();
        }
        _wasControllingMovement = controlMove;
        _wasActive = true;

        // 1. 感知层：复用同帧 OnPreTargetFrame 结果（若已提前运行）或按需即时感知。
        var perception = _perception.EnsurePerceivedForFrame(in frame);
        if (perception.DidResetRun)
        {
            _freezingPreferredDir = Vector2.Zero;
            _objectiveBuilder.Reset();
            _plannerRuntime.ResetTransientAndInvalidateEpoch(resetUnplannedHits: true);
            _actuationBridge.ResetTransient();
        }
        else if (perception.TransitLandedEpochReset)
        {
            _plannerRuntime.ResetTransientAndInvalidateEpoch(resetUnplannedHits: false);
        }

        if (!perception.IsFrameExecutable)
        {
            _lastRaisePositionUnsafe = false;
            _lastRaiseNextAoeInMs = null;
            _freezingPreferredDir = Vector2.Zero;
            _perception.SetAntiKnockbackPlanned(false);
            _objectiveBuilder.ClearFrameTransient();
            _plannerRuntime.ResetTransientAndInvalidateEpoch(resetUnplannedHits: false);
            _plannerRuntime.ClearVisualSnapshot();
            _actuationBridge.ClearForUnavailableFrame(resetActuationCoordinator: false);
            return;
        }

        // 2. 目标与约束层：基于当帧已确认目标构造 HardConstraintBuffer + CombatValueField + KnockbackArbitrator + MobilityOptionBuffer。
        var effectiveLease = _hasManualMobilityLeaseOverride
            ? _mobilityLease
            : (_mobilityLeaseChannel?.ResolveEffectiveLease(frame.Header.SampledAtMs) ?? default);
        var objective = _objectiveBuilder.Build(
            in frame,
            _perception,
            in perception,
            isCombatPaused,
            isCombatStopped,
            _actuationBridge.IsCombatRoutineEnabled(),
            in effectiveLease);
        _perception.SetAntiKnockbackPlanned(objective.AntiKnockbackPlan == AntiKnockbackPlanMode.PlanAUseAntiKnockback);

        // 3. 求解运行时层：合并 FutureHazards 并驱动同步/异步多层求解器。
        _actuationBridge.ObserveDisplacementBeforeSolve(in frame, in perception, in objective,
            _objectiveBuilder.ResolvedHazards, _perception.Sink.FutureHazards);
        var solveOut = _plannerRuntime.Solve(
            in frame,
            _perception,
            in perception,
            _objectiveBuilder,
            in objective,
            controlMovement: controlMove,
            observedLanding: LastDisplacementReanchorAllowed ? LastDisplacementReanchorPositionXZ : null);

        _lastRaisePositionUnsafe = solveOut.PlayerInDangerHint;
        var activeSink = _perception.Sink;
        float? earliestAoeSec = null;
        if (activeSink.NextRaidwideInSec is { } nextRwSec && float.IsFinite(nextRwSec) && nextRwSec >= 0f)
            earliestAoeSec = nextRwSec;
        if (activeSink.NextPersonalDamageInSec is { } nextPdSec && float.IsFinite(nextPdSec) && nextPdSec >= 0f)
            earliestAoeSec = earliestAoeSec is { } curSec ? MathF.Min(curSec, nextPdSec) : nextPdSec;
        _lastRaiseNextAoeInMs = earliestAoeSec is { } aoeSec ? (long)MathF.Floor(aoeSec * 1000f) : null;

        // 4. 执行桥接层：驱动 MovementArbiter、非平面执行、冲刺预约、主动离散位移闭环与 WorldHints 发布。
        var actuationResult = _actuationBridge.Execute(
            in frame,
            _perception,
            in perception,
            _objectiveBuilder,
            in objective,
            _plannerRuntime,
            in solveOut,
            controlMove,
            isCombatPaused,
            isCombatStopped,
            ref _freezingPreferredDir);

        // 5. 吃伤观测与双缓冲雷达/3D 引导快照发布。
        _plannerRuntime.RecordAndVisualize(
            in frame,
            _perception,
            in perception,
            _objectiveBuilder,
            in objective,
            in solveOut,
            controlMove,
            actuationResult.TakeoverActive,
            actuationResult.TakeoverReason,
            actuationResult.StillnessEnforced,
            actuationResult.HoldCasts);
    }

    /// <inheritdoc />
    public void OnFrameUnavailable()
    {
        if (_conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true && _wasActive)
        {
            DeactivateAndRelease();
            return;
        }

        _lastRaisePositionUnsafe = false;
        _lastRaiseNextAoeInMs = null;
        _freezingPreferredDir = Vector2.Zero;
        _perception.OnFrameUnavailable();
        _objectiveBuilder.ClearFrameTransient();
        _plannerRuntime.ResetTransientAndInvalidateEpoch(resetUnplannedHits: true);
        _plannerRuntime.ClearVisualSnapshot();
        _actuationBridge.ClearForUnavailableFrame(resetActuationCoordinator: true);
    }

    /// <summary>Invalidates solver epoch after strategy or setting changes.</summary>
    public void InvalidateEpoch()
    {
        _perception.ApplyCurrentStrategySelection();
        _plannerRuntime.ResetTransientAndInvalidateEpoch(resetUnplannedHits: false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _lastInactiveLogSession = null;
        _lastInactiveLogFile = null;
        _lastLoggedInactiveSignature = 0;
        DeactivateAndRelease();
        _encounterHost.Dispose();
        if (_ownsPlannerRuntime)
            _plannerRuntime.Dispose();
    }

    private void DeactivateAndRelease()
    {
        _wasActive = false;
        _wasControllingMovement = false;
        _lastRaisePositionUnsafe = false;
        _lastRaiseNextAoeInMs = null;
        _mobilityLease = default;
        _hasManualMobilityLeaseOverride = false;
        _freezingPreferredDir = Vector2.Zero;
        _perception.DeactivateAndRelease();
        _objectiveBuilder.Reset();
        _actuationBridge.DeactivateAndRelease();
        _plannerRuntime.StopAndRelease();
    }

    /// <summary>在机制避险未激活或处于 PvP 跳过时，按战斗日志文件与开关状态变化单次记录原因，避免每帧刷屏。</summary>
    private void MaybeLogInactiveState(
        in CombatFrame frame,
        MechanicsSettings settings,
        bool isPvp,
        bool isConflictBlocked,
        bool wasActive)
    {
        var radarOn = settings.Radar?.Enabled == true;
        var sceneOn = settings.Radar?.ShowWorld3DOverlay == true;
        var signature = (byte)(0x20
            | (settings.Enabled ? 0x01 : 0)
            | (settings.ControlMovement ? 0x02 : 0)
            | (radarOn ? 0x04 : 0)
            | (sceneOn ? 0x08 : 0)
            | (isPvp ? 0x10 : 0)
            | (isConflictBlocked ? 0x40 : 0));

        var session = CombatLog.Current;
        var hasActiveFight = session is { IsFightActive: true };
        var activeFile = hasActiveFight ? session!.ActiveFilePath : null;

        var changedForFight = hasActiveFight
            && (!ReferenceEquals(session, _lastInactiveLogSession)
                || !string.Equals(activeFile, _lastInactiveLogFile, StringComparison.Ordinal)
                || signature != _lastLoggedInactiveSignature);
        var transitionOff = wasActive && signature != _lastLoggedInactiveSignature;
        if (!changedForFight && !transitionOff)
            return;

        _lastInactiveLogSession = hasActiveFight ? session : null;
        _lastInactiveLogFile = activeFile;
        _lastLoggedInactiveSignature = signature;

        var reason = isConflictBlocked
            ? "plugin_conflict"
            : isPvp
                ? "pvp"
                : !settings.Enabled
                    ? "disabled"
                    : "no_output_channel";

        CoreLogger.Info($"Mechanics inactive: reason={reason} enabled={settings.Enabled} controlMove={settings.ControlMovement} radar={radarOn} world3d={sceneOn} pvp={isPvp} wasActive={wasActive} territory={frame.Encounter.TerritoryId ?? 0u}");

        if (hasActiveFight)
        {
            var encounterInfo = _encounterHost.GetDebugInfo();
            CombatLog.TrustContext(
                encounterInfo.DutyKey,
                $"Inactive:{reason}",
                activeModule: null,
                stageId: null,
                controlMovement: settings.Enabled && settings.ControlMovement,
                bossEngaged: false,
                arenaGateAllows: false,
                arenaFields: null,
                src: nameof(MechanicsCoordinator));
        }
    }

    #region Backward-Compatible Internal Forwarding Helpers for Regression Tests

    internal bool EvaluateSlotsForSpecs(
        ReadOnlySpan<SlotAssignmentSpec> specs,
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        Vector2 playerXZ,
        float nowSec,
        bool selfIsCasting,
        bool selfHasActiveStationAnchor,
        Vector2 selfStationCenterXZ,
        float selfStationRadiusYalms,
        out GoalSpec slotGoal,
        out bool slotGoalMandatory,
        out float slotGoalDeadlineSec,
        Span<Vector2> nextStageAnchors,
        Span<float> nextStageDeadlines,
        out int nextStageSlotCount) =>
        _objectiveBuilder.EvaluateSlotsForSpecs(
            specs,
            in frame,
            in partyRoster,
            _perception.AllyKinematics,
            playerXZ,
            nowSec,
            selfIsCasting,
            selfHasActiveStationAnchor,
            selfStationCenterXZ,
            selfStationRadiusYalms,
            out slotGoal,
            out slotGoalMandatory,
            out slotGoalDeadlineSec,
            nextStageAnchors,
            nextStageDeadlines,
            out nextStageSlotCount);

    internal int FillSlotMembers(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        Vector2 playerXZ,
        bool selfIsCasting,
        bool selfHasActiveStationAnchor,
        Vector2 selfStationCenterXZ,
        float selfStationRadiusYalms,
        Span<SlotMemberState> dest) =>
        CombatObjectiveBuilder.FillSlotMembers(
            in frame,
            in partyRoster,
            _perception.AllyKinematics,
            playerXZ,
            selfIsCasting,
            selfHasActiveStationAnchor,
            selfStationCenterXZ,
            selfStationRadiusYalms,
            dest);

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
        float suppressBlockableKnockbackBeyondSec = float.PositiveInfinity) =>
        TacticalActuationBridge.ShouldTakeOverMovement(
            controlMove,
            isTurretMode,
            in result,
            in goal,
            goalIsMandatory,
            playerXZ,
            in playerState,
            hasActiveHazardOrBranch,
            isUnboundedArena,
            lockedFacingRad,
            knockbacks,
            nowSec,
            localPlayerSlot,
            out reason,
            suppressBlockableKnockbackBeyondSec);

    internal static bool HasImminentUnexemptKnockback(
        ReadOnlySpan<KinematicsSpec> knockbacks,
        in SolverPlayerState playerState,
        float nowSec,
        int localPlayerSlot,
        float suppressBlockableKnockbackBeyondSec = float.PositiveInfinity) =>
        TacticalActuationBridge.HasImminentUnexemptKnockback(
            knockbacks,
            in playerState,
            nowSec,
            localPlayerSlot,
            suppressBlockableKnockbackBeyondSec);

    internal static int ResolveLocalPlayerPartySlot(in CombatFrame frame) =>
        EncounterPerceptionPipeline.ResolveLocalPlayerPartySlot(in frame);

    internal static int BuildGazeForbiddenArcs(
        ReadOnlySpan<KinematicsSpec> gazes,
        Vector2 playerXZ,
        Span<ForbiddenFacingArc> dest) =>
        CombatObjectiveBuilder.BuildGazeForbiddenArcs(gazes, playerXZ, dest);

    internal static void ReadPlayerMobilityStatuses(
        in CombatFrame frame,
        out bool hasAntiKb,
        out float antiKbRemainingSec,
        out bool hasSprint) =>
        EncounterPerceptionPipeline.ReadPlayerMobilityStatuses(
            in frame,
            out hasAntiKb,
            out antiKbRemainingSec,
            out hasSprint);

    internal static bool IsSolverLeavingStationAnchor(
        in SolverResult result,
        Vector2 stationCenterXZ,
        float effectiveRadiusYalms) =>
        TacticalActuationBridge.IsSolverLeavingStationAnchor(in result, stationCenterXZ, effectiveRadiusYalms);

    internal static bool IsSegmentSafeForTeleport(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float toSec,
        float margin) =>
        TacticalActuationBridge.IsSegmentSafeForTeleport(in domain, hazards, startXZ, endXZ, fromSec, toSec, margin);

    internal static int PopulateKnockbackGuides(
        ReadOnlySpan<KinematicsSpec> sourceKnockbacks,
        Span<KinematicsSpec> sortScratch,
        Span<KnockbackGuideItem> destination,
        Vector2 playerXZ,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        in SolverResult result,
        in SolverPlayerState playerState,
        int localPlayerSlot,
        float nowSec,
        float safetyMarginYalms) =>
        TacticalPlannerRuntime.PopulateKnockbackGuides(
            sourceKnockbacks,
            sortScratch,
            destination,
            playerXZ,
            in arena,
            activeHazards,
            in result,
            in playerState,
            localPlayerSlot,
            nowSec,
            safetyMarginYalms);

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
        TacticalActuationBridge.TryBuildSprintScheduleRequest(
            in frame,
            in result,
            in goal,
            goalIsMandatory,
            sinkWantSprint,
            trajectorySegments,
            nowSec,
            nowMs,
            inCombat,
            isTurretMode,
            hasTimelineOrStrategySprintReserve,
            out request);

    internal static bool IsPlayerInTargetFrontArc(in CombatFrame frame, Vector2 playerXZ) =>
        CombatObjectiveBuilder.IsPlayerInTargetFrontArc(in frame, playerXZ);

    internal static bool TryBuildDefaultCombatGoal(
        in CombatFrame frame,
        bool inCombat,
        bool directionalParryActive,
        float softMarginYalms,
        out GoalSpec combatGoal,
        out bool targetInAttackRing) =>
        CombatObjectiveBuilder.TryBuildDefaultCombatGoal(
            in frame,
            inCombat,
            directionalParryActive,
            softMarginYalms,
            out combatGoal,
            out targetInAttackRing);

    internal static float ComputeDynamicExtraSafetyClearance(
        in GoalSpec goal,
        Vector2 playerXZ,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float hardMarginYalms,
        float configuredExtraYalms,
        bool isTurretMode,
        bool isCasting,
        bool hasActiveStationAnchor,
        bool targetInAttackRing) =>
        CombatObjectiveBuilder.ComputeDynamicExtraSafetyClearance(
            in goal,
            playerXZ,
            activeHazards,
            nowSec,
            hardMarginYalms,
            configuredExtraYalms,
            isTurretMode,
            isCasting,
            hasActiveStationAnchor,
            targetInAttackRing);

    #endregion
}
