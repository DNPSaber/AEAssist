using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>单帧战斗目标构造器的只读输出快照（纯值类型、零堆分配，串联硬约束、输出价值场、防击退仲裁与离散位移能力）。</summary>
public readonly struct CombatObjectiveFrameOutput
{
    /// <summary>多层机制硬约束缓冲（支持并发踩塔、分摊、定向格挡与凝视背对求交集）。</summary>
    public HardConstraintBuffer HardConstraints { get; init; }
    /// <summary>当前战斗目标对应的完整连续战斗输出价值场（供诊断与仲裁参考）。</summary>
    public CombatValueField EffectiveCombatValue { get; init; }
    /// <summary>实际送入避险求解器的连续战斗输出价值场（纯安全空转帧关闭以防无故劫持移动）。</summary>
    public CombatValueField SolverCombatValue { get; init; }
    /// <summary>1:1 映射自 <see cref="JobMobilityProfile"/> 的零分配可用离散位移能力缓冲。</summary>
    public MobilityOptionBuffer MobilityOptions { get; init; }
    /// <summary>兼容诊断与传统路径的有效目标规约。</summary>
    public GoalSpec EffectiveGoal { get; init; }
    /// <summary>送入求解器的主目标规约。</summary>
    public GoalSpec SolverGoal { get; init; }
    /// <summary>当前是否存在强制性硬目标。</summary>
    public bool GoalIsMandatory { get; init; }
    /// <summary>当前硬目标的绝对截止时刻（秒；无截止为正无穷）。</summary>
    public float GoalDeadlineSec { get; init; }
    /// <summary>统一防击退仲裁器产出的双方案评估结果。</summary>
    public KnockbackArbitrationPlan KnockbackPlan { get; init; }
    /// <summary>对外广播的防击退协同规划模式。</summary>
    public AntiKnockbackPlanMode AntiKnockbackPlan { get; init; }
    /// <summary>距离下一次可防击退结算的剩余秒数。</summary>
    public float? EffectiveNextKnockbackInSec { get; init; }
    /// <summary>Plan A 抑制击退移动接管的剩余秒数阈值（未抑制时为正无穷）。</summary>
    public float SuppressBlockableKnockbackTakeoverBeyondSec { get; init; }
    /// <summary>当前是否存在未免疫且需要预定位的本地击退。</summary>
    public bool HasActiveUnexemptLocalKnockback { get; init; }
    /// <summary>是否处于法系/治疗炮台读条门控模式。</summary>
    public bool IsTurretMode { get; init; }
    /// <summary>玩家当前是否正在读条。</summary>
    public bool IsCasting { get; init; }
    /// <summary>当前有效 GCD 时长（秒）。</summary>
    public float EffectiveGcdSec { get; init; }
    /// <summary>玩家当前有效移速（yalms/s）。</summary>
    public float MoveSpeedYalmsPerSec { get; init; }
    /// <summary>当前帧是否存在可攻击的战斗目标。</summary>
    public bool HasValidTarget { get; init; }
    /// <summary>目标可攻击性标志位。</summary>
    public TargetabilityFlags TargetabilityFlags { get; init; }
    /// <summary>当前帧定向格挡提示是否处于激活态。</summary>
    public bool DirectionalParryActive { get; init; }
    /// <summary>玩家当前是否位于目标定向格挡扇区内。</summary>
    public bool IsPlayerInDirectionalParryArc { get; init; }
    /// <summary>时间轴法系站桩软引导模式。</summary>
    public TimelineTurretHoldMode HoldPolicyMode { get; init; }
    /// <summary>是否存在时间轴优先以太步队友提示。</summary>
    public bool HasPreferredAm { get; init; }
    /// <summary>时间轴优先以太步队友提示。</summary>
    public PreferredAmAlliesHint PreferredAmHint { get; init; }
    /// <summary>是否存在有效法系下一步读条承诺。</summary>
    public bool HasCommitment { get; init; }
    /// <summary>法系下一步读条刹停承诺。</summary>
    public CasterMoveCommitment Commitment { get; init; }
    /// <summary>送入求解器的完整玩家瞬时状态。</summary>
    public SolverPlayerState PlayerState { get; init; }
    /// <summary>最高优先级锁向目标弧度（凝视/强制移动/回返锚点；无锁向时为 null）。</summary>
    public float? EffectiveLockedFacingRad { get; init; }
    /// <summary>当前是否处于任一面向预锁窗内。</summary>
    public bool FacingPreLockActive { get; init; }
    /// <summary>是否命中凝视背对锁向。</summary>
    public bool GazeFacingLocked { get; init; }
    /// <summary>是否命中强制移动锁向。</summary>
    public bool ForcedMarchLocked { get; init; }
    /// <summary>是否命中时间回返锚点锁向。</summary>
    public bool TemporalAnchorLocked { get; init; }
    /// <summary>当前对本地玩家生效的静止/热病/加速度炸弹时间窗。</summary>
    public StillnessWindowSpec EffectiveStillness { get; init; }
    /// <summary>含非抑制击退逆像的合并威胁数量。</summary>
    public int MergedHazardCount { get; init; }
    /// <summary>经 SRD 协同展开后的活跃威胁数量。</summary>
    public int ResolvedHazardCount { get; init; }
    /// <summary>后续阶段槽位前瞻锚点数量。</summary>
    public int NextStageSlotCount { get; init; }
    /// <summary>活跃凝视与禁止朝向弧段数量。</summary>
    public int ForbiddenArcCount { get; init; }
    /// <summary>目标是否处于攻击环内。</summary>
    public bool TargetInAttackRing { get; init; }
    /// <summary>当前是否复用到了有效的 ACR 位移租约。</summary>
    public bool HasActiveMobilityLease { get; init; }
    /// <summary>本帧生效的 ACR 位移租约。</summary>
    public MobilityLease ActiveMobilityLease { get; init; }
    /// <summary>当前帧是否因战斗超距触发主动步行贴近攻击环（无活跃机制威胁与硬约束，归属机制避险模块）。</summary>
    public bool IsCombatRangeApproach { get; init; }
    /// <summary>当前帧是否因阶段编排软漂移开启求解价值场（无活跃机制威胁与硬约束）。</summary>
    public bool IsSoftChoreographyDrift { get; init; }
    /// <summary>当前帧阶段编排规划评估结果。</summary>
    public PhaseChoreographyEvaluation Choreography { get; init; }
    /// <summary>当前帧是否由阶段编排提供了分支极小极大安全区。</summary>
    public bool HasChoreographyBranchRegions { get; init; }
    /// <summary>阶段编排生成的分支安全区缓冲（最多 8 分支）。</summary>
    public BranchSafeRegionBuffer8 ChoreographyBranchRegions { get; init; }
    /// <summary>阶段编排生成的分支位掩码。</summary>
    public byte ChoreographyBranchMask { get; init; }
    /// <summary>当前帧是否仅因近战存在已授权返场位移技能而开启求解价值场（无活跃机制威胁、无硬约束、非步行贴近）。</summary>
    public bool IsMobilityReEngageOnly { get; init; }
    /// <summary>调度器最近是否提交了任意主动位移技（含 ACR 发起的以太步/魔纹步，用于滑行期间抑制非生存疾跑）。</summary>
    public bool HasRecentMobilityAction { get; init; }
    /// <summary>当前帧是否因平静帧近战身位微调开启求解价值场（无活跃机制威胁与硬约束）。</summary>
    public bool IsCalmPositionalSteer { get; init; }
    /// <summary>当前帧本地玩家是否处于移动即打断的引导/定身态（如忍者天地人、武士默想或提交宽限窗）。</summary>
    public bool IsMovementCancellingChannelActive { get; init; }
    /// <summary>当前帧宿主与机制协同产出的近战身位可行性与真北规划反馈。</summary>
    public MeleePositionalFeedback MeleePositionalFeedback { get; init; }
}

/// <summary>
/// 选敌后战斗目标与约束构造器（单线程、热路径零堆分配）：
/// 在 <c>ApplyTargetSelection</c> 之后读取当帧已确认目标，复用 <see cref="MeleePositionalSnapshotChannel"/> 与真北可用状态、
/// <see cref="ICasterMoveCommitmentChannel"/>、有益地面锚点（黑魔纹/庇护所等）与精确 <c>DirectionalParries</c> 弧段，
/// 统一构造 <see cref="HardConstraintBuffer"/>、<see cref="CombatValueField"/>、<see cref="KnockbackArbitrator"/> 仲裁方案
/// 与 1:1 零分配 <see cref="MobilityOptionBuffer"/>。
/// </summary>
public sealed class CombatObjectiveBuilder
{
    private const float DirectionalParryFrontHalfAngleRad = MathF.PI * 0.25f;
    private const float NormalMoveSpeedYalmsPerSec = 6.0f;
    private const float SprintMoveSpeedYalmsPerSec = 7.8f;
    private const long SlidecastWindowMaxMs = 450L;
    private const float DefaultGazeForbiddenHalfAngleRad = MathF.PI * 0.40f;
    private const float InvertGazeForbiddenHalfAngleRad = MathF.PI * 0.80f;
    private const uint DirectionalParryConstraintIdBase = 0x4450_0000u;
    private const uint GazeConstraintIdBase = 0x475A_0000u;
    private const float BossFacingJitterThresholdRad = 0.2617994f;
    private const long BossFacingJitterSustainMs = 150L;
    private const long CornerSwitchDwellMs = 700L;
    private const float BossRelocationSpeedThresholdYps = 2.5f;
    private const long BossSpinDoubleTurnWindowMs = 300L;
    private const long BossMotionTransientHoldMs = 250L;
    private const float PrePositionNextSlotGcdMultiplier = 1.6f;
    private const float SecondaryPositionalWeight = 2.6f;

    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly MeleePositionalSnapshotChannel? _positionalChannel;
    private readonly IMeleePositionalPlanChannel? _positionalPlanChannel;
    private readonly ITimelinePositionalGuidanceChannel? _positionalGuidance;
    private readonly ITimelineTurretGuidanceChannel? _turretGuidance;
    private readonly ICasterMoveCommitmentChannel? _moveCommitment;
    private readonly CombatPositioningGoalChannel? _combatGoalChannel;
    private readonly IMemApiAction? _actions;
    private readonly IMemApiAura? _auras;
    private readonly MovementArbiter? _movementArbiter;
    private readonly CombatTimelineService? _timelineSnapshot;
    private readonly IServiceProvider? _services;
    private ICombatPositioningDutyContextSource? _dutyContextSource;
    private bool _dutyContextResolved;

    private readonly CombinatorialSlotSolver _slotSolver = new();
    private readonly CooperativeHazardResolver _coopResolver = new();
    private readonly HazardPrimitive[] _mergedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _mergedHazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _resolvedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _mergedFutureHazardsScratch = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
    private readonly CooperativeHazardVisual[] _coopVisuals = new CooperativeHazardVisual[SolverWorkspace.MaxHazards];
    private readonly SlotMemberState[] _slotMembers = new SlotMemberState[CombinatorialSlotSolver.MaxSize];
    private readonly SlotDebugEntry[] _slotDebugEntries = new SlotDebugEntry[CombinatorialSlotSolver.MaxStages];
    private readonly Vector2[] _nextStageSlotAnchors = new Vector2[TacticalInputSlot.MaxNextStageSlots];
    private readonly float[] _nextStageSlotDeadlines = new float[TacticalInputSlot.MaxNextStageSlots];
    private readonly ForbiddenFacingArc[] _forbiddenArcs = new ForbiddenFacingArc[EncounterMechanicSink.MaxGazes + EncounterMechanicSink.MaxForbiddenFacingArcs];

    private int _mergedHazardCount;
    private int _resolvedHazardCount;
    private int _slotDebugCount;
    private int _nextStageSlotCount;
    private int _forbiddenArcCount;
    private long _schedulerHintsSampledAtMs = long.MinValue;
    private bool _hasPendingQueuedHardcast;
    private long _pendingQueuedCastTotalMs;
    private long _pendingQueuedCastRemainingMs;
    private bool _hasRecentMobilityAction;
    private bool _hasRecentChannelAction;
    private ulong _facingHysteresisTargetId;
    private float _stabilizedTargetFacingRad;
    private float _pendingFacingRad;
    private long _pendingFacingSinceMs = long.MinValue;
    private int _preferredCornerSign;
    private long _preferredCornerSignSinceMs = long.MinValue;
    private ulong _bossMotionTargetId;
    private Vector2 _lastBossPosXZ;
    private long _lastBossSampleMs = long.MinValue;
    private float _lastBossObservedFacingRad;
    private long _lastDiscreteBossTurnMs = long.MinValue;
    private long _bossMotionTransientUntilMs = long.MinValue;

    /// <summary>构造选敌后战斗目标与约束构造器。</summary>
    public CombatObjectiveBuilder(
        Configuration configuration,
        EncounterHost encounterHost,
        MeleePositionalSnapshotChannel? positionalChannel = null,
        ITimelineTurretGuidanceChannel? turretGuidance = null,
        ICasterMoveCommitmentChannel? moveCommitment = null,
        CombatPositioningGoalChannel? combatGoalChannel = null,
        IMemApiAction? actions = null,
        IMemApiAura? auras = null,
        MovementArbiter? movementArbiter = null,
        CombatTimelineService? timelineSnapshot = null,
        IServiceProvider? services = null,
        IMeleePositionalPlanChannel? positionalPlanChannel = null,
        ITimelinePositionalGuidanceChannel? positionalGuidance = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _encounterHost = encounterHost ?? throw new ArgumentNullException(nameof(encounterHost));
        _positionalChannel = positionalChannel;
        _positionalPlanChannel = positionalPlanChannel;
        _positionalGuidance = positionalGuidance;
        _turretGuidance = turretGuidance;
        _moveCommitment = moveCommitment;
        _combatGoalChannel = combatGoalChannel;
        _actions = actions;
        _auras = auras;
        _movementArbiter = movementArbiter;
        _timelineSnapshot = timelineSnapshot;
        _services = services;
    }

    internal void SetDutyContextSourceForTest(ICombatPositioningDutyContextSource? source)
    {
        _dutyContextSource = source;
        _dutyContextResolved = true;
    }

    private ICombatPositioningDutyContextSource? ResolveDutyContextSource()
    {
        if (!_dutyContextResolved)
        {
            _dutyContextResolved = true;
            _dutyContextSource = _services?.GetService(typeof(ICombatPositioningDutyContextSource)) as ICombatPositioningDutyContextSource;
        }
        return _dutyContextSource;
    }

    /// <summary>最近一帧合并后的全部活跃威胁切片（含非抑制击退逆像，零堆分配）。</summary>
    public ReadOnlySpan<HazardPrimitive> MergedHazards => _mergedHazards.AsSpan(0, _mergedHazardCount);

    /// <summary>最近一帧合并后的全部活跃威胁元数据切片（零堆分配）。</summary>
    public ReadOnlySpan<HazardMetadata> MergedHazardMeta => _mergedHazardMeta.AsSpan(0, _mergedHazardCount);

    /// <summary>最近一帧经 SRD 协同展开后的活跃威胁切片（零堆分配）。</summary>
    public ReadOnlySpan<HazardPrimitive> ResolvedHazards => _resolvedHazards.AsSpan(0, _resolvedHazardCount);

    /// <summary>最近一帧后续阶段槽位前瞻锚点切片。</summary>
    public ReadOnlySpan<Vector2> NextStageSlotAnchors => _nextStageSlotAnchors.AsSpan(0, _nextStageSlotCount);

    /// <summary>最近一帧后续阶段槽位前瞻截止时刻切片。</summary>
    public ReadOnlySpan<float> NextStageSlotDeadlines => _nextStageSlotDeadlines.AsSpan(0, _nextStageSlotCount);

    /// <summary>最近一帧活跃凝视与禁止朝向弧段切片。</summary>
    public ReadOnlySpan<ForbiddenFacingArc> ForbiddenArcs => _forbiddenArcs.AsSpan(0, _forbiddenArcCount);

    /// <summary>最近一帧组合槽位求解诊断条目切片。</summary>
    public ReadOnlySpan<SlotDebugEntry> SlotDebugEntries => _slotDebugEntries.AsSpan(0, _slotDebugCount);

    /// <summary>最近一帧构造的硬约束缓冲。</summary>
    public HardConstraintBuffer LastHardConstraints { get; private set; } = HardConstraintBuffer.Empty;

    /// <summary>最近一帧构造的连续战斗输出价值场。</summary>
    public CombatValueField LastCombatValueField { get; private set; } = CombatValueField.None;

    /// <summary>最近一帧构造的离散位移能力缓冲。</summary>
    public MobilityOptionBuffer LastMobilityOptions { get; private set; } = MobilityOptionBuffer.Empty;

    /// <summary>最近一帧防击退仲裁结果。</summary>
    public KnockbackArbitrationPlan LastKnockbackPlan { get; private set; }

    /// <summary>最近一帧有效目标规约。</summary>
    public GoalSpec LastEffectiveGoal { get; private set; } = GoalSpec.None();

    /// <summary>最近一帧防击退协同模式。</summary>
    public AntiKnockbackPlanMode LastAntiKnockbackPlan { get; private set; } = AntiKnockbackPlanMode.None;

    /// <summary>最近一帧阶段编排规划评估结果。</summary>
    public PhaseChoreographyEvaluation LastChoreographyEvaluation { get; private set; }

    /// <summary>最近一帧宿主与机制协同产出的近战身位可行性与真北规划反馈。</summary>
    public MeleePositionalFeedback LastMeleePositionalFeedback { get; private set; } = MeleePositionalFeedback.None;

    /// <summary>最近一帧本地玩家是否处于移动即打断的引导/定身态（供运动仲裁抑制非紧急微步）。</summary>
    public bool LastChannelFreezeActive { get; private set; }

    /// <summary>复制活跃合并危险及诊断元数据。</summary>
    public int CopyActiveHazards(Span<RadarHazardItem> destination, float sampledSec)
    {
        var n = Math.Min(_mergedHazardCount, destination.Length);
        for (var i = 0; i < n; i++)
        {
            ref readonly var h = ref _mergedHazards[i];
            ref readonly var m = ref _mergedHazardMeta[i];
            destination[i] = new RadarHazardItem(h, MathF.Max(0f, h.EndSec - sampledSec), m.ActionId, m.RuleId, m.Source);
        }
        return n;
    }

    /// <summary>复制 SRD 展开后的活跃危险原语。</summary>
    public int CopyResolvedHazardPrimitives(Span<HazardPrimitive> destination)
    {
        var n = Math.Min(_resolvedHazardCount, destination.Length);
        if (n > 0)
            _resolvedHazards.AsSpan(0, n).CopyTo(destination);
        return n;
    }

    /// <summary>复制组合槽位求解诊断条目。</summary>
    public int CopySlotDebugEntries(Span<SlotDebugEntry> destination)
    {
        var n = Math.Min(_slotDebugCount, destination.Length);
        for (var i = 0; i < n; i++)
            destination[i] = _slotDebugEntries[i];
        return n;
    }

    /// <summary>复位槽位、协同解析与单帧缓冲（切区/团灭/脱战/停用时调用）。</summary>
    public void Reset()
    {
        _slotSolver.ResetAllStages();
        _coopResolver.Reset();
        _mergedHazardCount = 0;
        _resolvedHazardCount = 0;
        _slotDebugCount = 0;
        _nextStageSlotCount = 0;
        _forbiddenArcCount = 0;
        LastHardConstraints = HardConstraintBuffer.Empty;
        LastCombatValueField = CombatValueField.None;
        LastMobilityOptions = MobilityOptionBuffer.Empty;
        LastKnockbackPlan = default;
        LastEffectiveGoal = GoalSpec.None();
        LastAntiKnockbackPlan = AntiKnockbackPlanMode.None;
        LastChoreographyEvaluation = default;
        LastMeleePositionalFeedback = MeleePositionalFeedback.None;
        LastChannelFreezeActive = false;
        _schedulerHintsSampledAtMs = long.MinValue;
        _hasPendingQueuedHardcast = false;
        _pendingQueuedCastTotalMs = 0L;
        _pendingQueuedCastRemainingMs = 0L;
        _hasRecentMobilityAction = false;
        _hasRecentChannelAction = false;
        _facingHysteresisTargetId = 0UL;
        _stabilizedTargetFacingRad = 0f;
        _pendingFacingRad = 0f;
        _pendingFacingSinceMs = long.MinValue;
        _preferredCornerSign = 0;
        _preferredCornerSignSinceMs = long.MinValue;
        _bossMotionTargetId = 0UL;
        _lastBossPosXZ = Vector2.Zero;
        _lastBossSampleMs = long.MinValue;
        _lastBossObservedFacingRad = 0f;
        _lastDiscreteBossTurnMs = long.MinValue;
        _bossMotionTransientUntilMs = long.MinValue;
    }

    /// <summary>在跳帧或不可执行帧快速清空瞬态计数与目标状态。</summary>
    public void ClearFrameTransient()
    {
        _mergedHazardCount = 0;
        _resolvedHazardCount = 0;
        _nextStageSlotCount = 0;
        _forbiddenArcCount = 0;
        LastHardConstraints = HardConstraintBuffer.Empty;
        LastCombatValueField = CombatValueField.None;
        LastMobilityOptions = MobilityOptionBuffer.Empty;
        LastKnockbackPlan = default;
        LastEffectiveGoal = GoalSpec.None();
        LastAntiKnockbackPlan = AntiKnockbackPlanMode.None;
        LastChoreographyEvaluation = default;
        LastMeleePositionalFeedback = MeleePositionalFeedback.None;
        LastChannelFreezeActive = false;
        _schedulerHintsSampledAtMs = long.MinValue;
        _hasPendingQueuedHardcast = false;
        _pendingQueuedCastTotalMs = 0L;
        _pendingQueuedCastRemainingMs = 0L;
        _hasRecentMobilityAction = false;
        _hasRecentChannelAction = false;
    }

    /// <summary>同步当帧战斗调度器的原生排队读条、近期位移与引导定身提交快照（零堆分配，严格按帧时间戳生效）。</summary>
    internal void UpdateSchedulerRuntimeHints(
        long sampledAtMs,
        bool hasPendingQueuedHardcast,
        long pendingCastTotalMs,
        long pendingCastRemainingMs,
        bool hasRecentMobilityAction,
        bool hasRecentChannelAction = false)
    {
        _schedulerHintsSampledAtMs = sampledAtMs;
        _hasPendingQueuedHardcast = hasPendingQueuedHardcast && pendingCastRemainingMs > 0L;
        _pendingQueuedCastTotalMs = Math.Max(0L, pendingCastTotalMs);
        _pendingQueuedCastRemainingMs = Math.Max(0L, pendingCastRemainingMs);
        _hasRecentMobilityAction = hasRecentMobilityAction;
        _hasRecentChannelAction = hasRecentChannelAction;
    }

    /// <summary>基于当帧已确认目标与感知快照，统一构造硬约束、输出价值场、防击退仲裁与可用离散位移能力（零堆分配）。</summary>
    public CombatObjectiveFrameOutput Build(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        in PerceptionFrameSnapshot perception,
        bool isCombatPaused,
        bool isCombatStopped,
        bool combatRoutineEnabled,
        in MobilityLease mobilityLease)
    {
        var settings = _configuration.Mechanics;
        var sink = perceptionPipeline.Sink;
        var nowSec = perception.NowSec;
        var nowMs = perception.NowMs;
        var playerPos3D = perception.PlayerPos3D;
        var playerXZ = perception.PlayerXZ;
        var arena = perception.Arena;
        var domain = perception.Domain;
        var inCombat = perception.InCombat;
        var entities = frame.Entities.Span;
        var localPlayerSlot = perception.LocalPlayerSlot;

        var moveSpeed = perception.HasSprintStatus ? SprintMoveSpeedYalmsPerSec : NormalMoveSpeedYalmsPerSec;
        var isTurretMode = frame.Player.Role is JobRole.MagicDps or JobRole.Healer;
        var isCasting = frame.Player.IsCasting == true;
        var castRemainingMs = frame.Player.CastRemainingMs;
        var remainingCastSec = castRemainingMs is { } rem && rem > 0 ? rem / 1000f : 0f;
        var hasSchedulerHintsForFrame = _schedulerHintsSampledAtMs == nowMs;
        var hasPendingQueuedHardcast = !isCasting && hasSchedulerHintsForFrame && _hasPendingQueuedHardcast && _pendingQueuedCastRemainingMs > 0L;
        var effectiveIsCasting = isCasting || hasPendingQueuedHardcast;
        var effectiveRemainingCastSec = isCasting
            ? remainingCastSec
            : (hasPendingQueuedHardcast ? _pendingQueuedCastRemainingMs / 1000f : 0f);
        var hasRecentMobilityAction = hasSchedulerHintsForFrame && _hasRecentMobilityAction;
        var hasRecentChannelAction = hasSchedulerHintsForFrame && _hasRecentChannelAction;
        var isMovementCancellingChannelActive = SprintJobGuardrails.HasActiveMovementCancellingChannel(in frame)
            || hasRecentChannelAction;
        var effectiveGcdSec = frame.ExecutionWindow.GcdDurationMs is { } gcdMs && gcdMs > 100
            ? gcdMs / 1000f
            : 2.5f;

        // 1. 拷贝基础威胁至工作缓冲（供 KnockbackArbitrator 评估并发威胁及后续按需追加击退逆像）。
        var baseHazards = perceptionPipeline.BaseHazards;
        var baseMeta = perceptionPipeline.BaseHazardMeta;
        var mergedCount = Math.Min(baseHazards.Length, _mergedHazards.Length);
        if (mergedCount > 0)
        {
            baseHazards[..mergedCount].CopyTo(_mergedHazards);
            baseMeta[..mergedCount].CopyTo(_mergedHazardMeta);
        }

        // 2. 评估组合槽位（Stage 0 主槽位 + Stage +1/+2 前瞻锚点）。
        var partyRoster = perception.PartyRoster;
        var hasSlotGoal = EvaluateSlotsForSpecs(
            sink.SlotAssignments,
            in frame,
            in partyRoster,
            perceptionPipeline.AllyKinematics,
            playerXZ,
            nowSec,
            isCasting,
            perception.HasActiveStationAnchor,
            perception.ActiveStationCenterXZ,
            perception.ActiveStationRadiusYalms,
            out var slotGoal,
            out var slotGoalMandatory,
            out var slotGoalDeadlineSec,
            _nextStageSlotAnchors,
            _nextStageSlotDeadlines,
            out var nextStageSlotCount);
        _nextStageSlotCount = nextStageSlotCount;

        // 3. 多槽并存空间价值区集合（直接继承感知层通用采集的自身驻留锚点与友方增益阵，彻底消除单槽覆盖）。
        var baseValueZones = perception.ValueZones;

        var directionalParryActive = sink.NextDirectionalParryInSec is { } parrySec
            && float.IsFinite(parrySec)
            && parrySec >= 0f;
        var hasExactParryArc = TryResolveDirectionalParryArc(
            in frame,
            sink.DirectionalParries,
            directionalParryActive,
            out var parrySourceXZ,
            out var parryCenterAngleRad,
            out var parryHalfAngleRad);
        var isPlayerInDirectionalParryArc = hasExactParryArc
            && IsPointInsideDirectionalArc(playerXZ, parrySourceXZ, parryCenterAngleRad, parryHalfAngleRad);

        // 4. 基于当帧已确认目标构造连续战斗输出价值场（复用 MeleePositionalSnapshotChannel 与真北可用度）。
        var hasValidTarget = FrameQuery.HasAttackableTarget(in frame, includeInvincible: true);
        var hasAttackableHostile = hasValidTarget || HasAnyAttackableHostile(entities);
        var currentlyUntargetable = inCombat && !hasAttackableHostile;
        var targetabilityFlags = TargetabilityFlags.None;
        if (hasValidTarget)
            targetabilityFlags |= TargetabilityFlags.HasValidTarget;
        if (currentlyUntargetable)
            targetabilityFlags |= TargetabilityFlags.CurrentlyUntargetable;

        var hasDefaultCombatGoal = TryBuildCombatValueAndGoal(
            in frame,
            inCombat,
            directionalParryActive,
            hasExactParryArc,
            parrySourceXZ,
            parryCenterAngleRad,
            parryHalfAngleRad,
            effectiveIsCasting,
            effectiveRemainingCastSec,
            moveSpeed,
            in baseValueZones,
            settings.Coop.SoftMarginYalms,
            _positionalChannel,
            _actions,
            out var effectiveCombatValue,
            out var defaultCombatGoal,
            out var targetInAttackRing);

        // 5. 统一防击退仲裁（KnockbackArbitrator.Evaluate 替代手写 Plan A/B 启发式）。
        var latencyBudget = new LatencyBudgetModel(settings.NetworkLatencyCapMs, hasRttSample: true);
        var canUsePlanAAntiKb = !isCombatPaused
            && !isCombatStopped
            && !sink.SuppressActions
            && combatRoutineEnabled;
        var hasAnyLocalKb = false;
        var hasAnyPreventableKb = false;
        var anyPlanASuppressed = false;
        var anyPlanBFallback = false;
        var anyPlanBIntentional = false;
        var hasActiveUnexemptLocalKb = false;
        float? earliestPreventableKbRemSec = null;
        KnockbackArbitrationPlan primaryKbPlan = default;
        var hasPrimaryKbPlan = false;

        if (sink.Knockbacks.Length > 0)
        {
            var kbs = sink.Knockbacks;
            var concurrentBase = _mergedHazards.AsSpan(0, mergedCount);
            var hasNextSafeZone = nextStageSlotCount > 0;
            var nextSafeZoneCenter = hasNextSafeZone ? _nextStageSlotAnchors[0] : Vector2.Zero;

            for (var i = 0; i < kbs.Length; i++)
            {
                if (!kbs[i].TargetPartyMask.IsEmpty && !kbs[i].TargetPartyMask.Has(localPlayerSlot))
                    continue;

                var kbRemSec = kbs[i].EndSec - nowSec;
                if (!float.IsFinite(kbRemSec) || kbRemSec < 0f)
                    continue;

                hasAnyLocalKb = true;
                if (kbs[i].ImmuneCanNegate)
                {
                    hasAnyPreventableKb = true;
                    earliestPreventableKbRemSec = earliestPreventableKbRemSec.HasValue
                        ? MathF.Min(earliestPreventableKbRemSec.Value, kbRemSec)
                        : kbRemSec;
                }

                var preImage = kbs[i].ToKnockbackPreImage();
                var planAAvailable = kbs[i].ImmuneCanNegate
                    && canUsePlanAAntiKb
                    && FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(in frame, _configuration.CombatRoutine, _actions, kbRemSec);
                var antiKbInFlightOrReadyBelowThreshold = kbs[i].ImmuneCanNegate
                    && canUsePlanAAntiKb
                    && kbRemSec <= FrameworkActionDecision.AntiKnockbackConfirmWindowSec
                    && FrameworkActionDecision.IsAntiKnockbackPlanAAvailable(
                        in frame,
                        _configuration.CombatRoutine,
                        _actions,
                        FrameworkActionDecision.AntiKnockbackConfirmWindowSec + 0.5f);

                var kbInput = new KnockbackArbitrationInput
                {
                    Knockback = preImage,
                    PlayerPositionXZ = playerXZ,
                    PlayerMoveSpeedYps = moveSpeed,
                    EffectiveGcdSec = effectiveGcdSec,
                    NowSec = nowSec,
                    HasObservedImmunityBuff = perception.HasAntiKnockbackImmunity,
                    ObservedImmunityRemainingSec = perception.AntiKnockbackRemainingSec,
                    IsAntiKnockbackSkillReady = planAAvailable || antiKbInFlightOrReadyBelowThreshold,
                    IsAntiKnockbackScheduled = planAAvailable || antiKbInFlightOrReadyBelowThreshold,
                    IsCasting = isCasting,
                    RemainingCastSec = remainingCastSec,
                    CombatValue = effectiveCombatValue,
                    HasNextSafeZoneTarget = hasNextSafeZone,
                    NextSafeZoneCenterXZ = nextSafeZoneCenter,
                    NextSafeZoneRadiusYalms = 1.5f,
                    SafetyMarginYalms = settings.Coop.SafetyMarginYalms,
                    FallbackThresholdSec = FrameworkActionDecision.AntiKnockbackConfirmWindowSec,
                    LatencyBufferSec = 0.30f
                };

                var kbPlan = KnockbackArbitrator.Evaluate(in kbInput, in arena, concurrentBase);
                if (!hasPrimaryKbPlan)
                {
                    primaryKbPlan = kbPlan;
                    hasPrimaryKbPlan = true;
                }

                if (kbPlan.Mode == KnockbackArbitrationMode.AlreadyImmuneStay)
                    continue;

                if (kbPlan.SuppressKnockbackPreImage && kbPlan.Mode == KnockbackArbitrationMode.PlanA_UseAntiKnockback)
                {
                    anyPlanASuppressed = true;
                    continue;
                }

                hasActiveUnexemptLocalKb = true;
                if (!kbs[i].ImmuneCanNegate || kbPlan.Mode == KnockbackArbitrationMode.PlanB_RideKnockback)
                    anyPlanBIntentional = true;
                else
                    anyPlanBFallback = true;

                if (!arena.IsUnbounded && mergedCount < _mergedHazards.Length)
                {
                    var kbPrim = preImage.ToHazardPrimitive(in arena, id: unchecked(0x4B42_0000u ^ (uint)i));
                    _mergedHazards[mergedCount] = kbPrim;
                    _mergedHazardMeta[mergedCount] = new HazardMetadata(0u, kbPrim.Id, HazardSourceKind.Declarative);
                    mergedCount++;
                }
            }
        }

        var antiKbPlanMode = !hasAnyLocalKb
            ? AntiKnockbackPlanMode.None
            : (!hasAnyPreventableKb || (anyPlanBIntentional && !anyPlanASuppressed && !anyPlanBFallback)
                ? AntiKnockbackPlanMode.PlanBIntentionalPosition
                : (anyPlanASuppressed && !anyPlanBFallback
                    ? AntiKnockbackPlanMode.PlanAUseAntiKnockback
                    : (anyPlanBFallback ? AntiKnockbackPlanMode.PlanBFallbackPrePosition : AntiKnockbackPlanMode.None)));

        var effectiveNextKnockbackInSec = hasAnyLocalKb
            ? earliestPreventableKbRemSec
            : sink.NextKnockbackInSec;
        var suppressBlockableKbTakeoverBeyondSec = anyPlanASuppressed && !anyPlanBFallback
            ? FrameworkActionDecision.AntiKnockbackConfirmWindowSec
            : float.PositiveInfinity;

        _mergedHazardCount = mergedCount;
        var rawActiveHazards = _mergedHazards.AsSpan(0, mergedCount);

        // 6. 协同 SRD 危险展开。
        var coopOut = _coopResolver.Resolve(
            rawActiveHazards,
            perceptionPipeline.AllyKinematics,
            settings.Coop.ToSrdOptions(),
            playerXZ,
            moveSpeed,
            nowSec,
            settings.Coop.SafetyMarginYalms,
            _resolvedHazards,
            _coopVisuals);
        _resolvedHazardCount = coopOut.ResolvedHazardCount;
        var activeHazards = _resolvedHazards.AsSpan(0, _resolvedHazardCount);

        // 7. 构造凝视禁止弧与预锁向窗（M-07）。
        var forbiddenArcCount = BuildGazeForbiddenArcs(sink.Gazes, playerXZ, _forbiddenArcs);
        var sinkForbiddenArcs = sink.ForbiddenFacingArcs;
        for (var i = 0; i < sinkForbiddenArcs.Length && forbiddenArcCount < _forbiddenArcs.Length; i++)
            _forbiddenArcs[forbiddenArcCount++] = sinkForbiddenArcs[i];
        _forbiddenArcCount = forbiddenArcCount;

        var selfFacingRad = perception.SelfFacingRad;
        var solvedGazeFacing = selfFacingRad;
        var gazeFacingLocked = forbiddenArcCount > 0
            && SyncRealtimeGuard.TrySolveMinimumSafeFacing(
                selfFacingRad,
                nowSec,
                in latencyBudget,
                _forbiddenArcs.AsSpan(0, forbiddenArcCount),
                ReadOnlySpan<ForbiddenFacingArc>.Empty,
                out solvedGazeFacing);
        var forcedMarchLocked = TryResolvePreLockForcedMarchFacing(
            sink.ForcedMarches,
            localPlayerSlot,
            nowSec,
            in latencyBudget,
            out var forcedMarchFacingRad);
        var temporalAnchorLocked = TryResolvePreLockTemporalAnchorFacing(
            sink.TemporalAnchors,
            nowSec,
            in latencyBudget,
            out var temporalAnchorFacingRad);
        var effectiveLockedFacingRad = temporalAnchorLocked
            ? temporalAnchorFacingRad
            : (forcedMarchLocked
                ? forcedMarchFacingRad
                : (gazeFacingLocked
                    ? solvedGazeFacing
                    : (sink.LockedFacingRad is { } forcedFace && float.IsFinite(forcedFace) ? forcedFace : (float?)null)));
        var facingPreLockActive = temporalAnchorLocked
            || forcedMarchLocked
            || gazeFacingLocked
            || effectiveLockedFacingRad.HasValue;

        var effectiveStillness = sink.StillnessWindow.IsActive
            && (sink.StillnessTargetPartyMask.IsEmpty || sink.StillnessTargetPartyMask.Has(localPlayerSlot))
            ? sink.StillnessWindow
            : default;

        // 8. 统一构造多槽 HardConstraintBuffer（取代单槽 GoalSpec 互相覆盖）与兼容主 GoalSpec。
        var hardConstraints = HardConstraintBuffer.Empty;
        var goal = sink.HasGoal ? sink.Goal : GoalSpec.None(settings.Coop.SoftMarginYalms);
        var goalIsMandatory = sink.GoalIsMandatory;
        var goalDeadlineSec = sink.HasGoal ? sink.GoalDeadlineSec : float.PositiveInfinity;
        var hasSoftSinkAnchor = false;

        if (sink.HasGoal)
        {
            // 非强制的软锚点提示（如青之连波潮 stayNear PointAnchor / FollowNpc）绝不写入 HardConstraintBuffer，
            // 避免与活跃硬威胁冲突时破坏 CanStayAtHardMargin / EarliestDeadlineSec 进而误触生存必选 HardMobility。
            var isSoftAdvisorySinkGoal = !sink.GoalIsMandatory
                && !goal.HasIslandOrStateRequirement
                && goal.Kind is GoalKind.PointAnchor or GoalKind.NpcOracleGoal;
            if (isSoftAdvisorySinkGoal)
            {
                goalDeadlineSec = float.PositiveInfinity;
                if (effectiveCombatValue.IsActive)
                {
                    var softRadius = goal.DeadbandYalms > 0.05f
                        ? goal.DeadbandYalms
                        : (goal.MaxRangeYalms > 0.05f ? goal.MaxRangeYalms : 0.35f);
                    var softWeight = Math.Clamp(goal.UptimeWeight > 0f ? goal.UptimeWeight : 1.0f, 0.25f, 2.0f);
                    effectiveCombatValue = effectiveCombatValue.WithSoftDriftZone(
                        JobZoneTags.ChoreographySoftDrift + 1u,
                        goal.TargetPosition,
                        softRadius,
                        slopeWeight: softWeight);
                    goal = GoalSpec.None(settings.Coop.SoftMarginYalms);
                    hasSoftSinkAnchor = true;
                }
                else
                {
                    goal = goal with { DeadlineSec = 0f };
                }
            }
            else
            {
                // 动态移动分摊：仅在玩家当前不在分摊圆内且被点名队友明显移动时，沿其速度方向适度提前量（严限在当前分摊圆内以防骤停过冲）。
                if (goal.Kind == GoalKind.SoakDisk
                    && goal.EntryRadiusYalms > 0f
                    && goal.TargetEntityId != 0UL
                    && !goal.IsSatisfiedAt(playerXZ, perception.ValueZones.IsInsideAnyGoalRelaxingZone(playerXZ, nowSec))
                    && perceptionPipeline.AllyKinematics.TryGetKinematics(goal.TargetEntityId, out var stackAllyKin)
                    && stackAllyKin.HasValidVelocity
                    && stackAllyKin.Speed >= 1.0f)
                {
                    var remainingSec = float.IsFinite(goalDeadlineSec) ? MathF.Max(0f, goalDeadlineSec - nowSec) : 3.0f;
                    var leadSec = Math.Clamp(MathF.Min(0.55f, remainingSec * 0.35f), 0f, 0.55f);
                    var rawLead = stackAllyKin.Velocity * leadSec;
                    var maxLead = MathF.Max(0f, goal.MaxRangeYalms * 0.60f);
                    var rawLeadLen = rawLead.Length();
                    var clampedLead = rawLeadLen > maxLead && rawLeadLen > 1e-4f
                        ? (rawLead / rawLeadLen) * maxLead
                        : rawLead;
                    var predictedCenter = domain.ClampWalkable(goal.TargetPosition + clampedLead, nowSec);
                    if (Vector2.Distance(predictedCenter, goal.TargetPosition) <= goal.MaxRangeYalms * 0.70f
                        && !IsPointInsideAnyHazard(activeHazards, predictedCenter, nowSec, settings.Coop.SafetyMarginYalms))
                    {
                        goal = goal with { TargetPosition = predictedCenter };
                    }
                }

                var sinkPriority = sink.GoalIsMandatory ? HardConstraintPriority.Critical : HardConstraintPriority.Normal;
                hardConstraints.TryAddGoal(in goal, sinkPriority, id: 1u);
            }
        }

        if (hasSlotGoal)
        {
            var slotPriority = slotGoalMandatory ? HardConstraintPriority.Critical : HardConstraintPriority.Normal;
            hardConstraints.TryAddGoal(in slotGoal, slotPriority, id: 2u);

            if (!sink.HasGoal || !sink.GoalIsMandatory)
            {
                goal = slotGoal;
                goalIsMandatory = slotGoalMandatory;
                goalDeadlineSec = slotGoalDeadlineSec;
            }
        }

        if (goal.DeadlineSec > 0f && float.IsFinite(goal.DeadlineSec))
            goalDeadlineSec = float.IsFinite(goalDeadlineSec) ? MathF.Min(goalDeadlineSec, goal.DeadlineSec) : goal.DeadlineSec;

        // 将精确 DirectionalParries 扇区注入 HardConstraintBuffer（高优先级，低于必踩塔/分摊 Critical）以驱动空间绕背。
        var parryCount = sink.DirectionalParries.Length;
        for (var i = 0; i < parryCount; i++)
        {
            ref readonly var parry = ref sink.DirectionalParries[i];
            if (!TryExtractParryArcForHint(in frame, in parry, out var srcXZ, out var centerRad, out var halfRad))
                continue;
            var parryArc = new ForbiddenFacingArc
            {
                CenterAngleRad = centerRad,
                HalfAngleRad = halfRad,
                ActivateAtSec = nowSec,
                ExpireAtSec = float.IsFinite(parry.TriggerAtSec) && parry.TriggerAtSec > nowSec ? parry.TriggerAtSec : nowSec + 2.0f
            };
            hardConstraints.TryAddDirectionalParryExclusion(srcXZ, in parryArc, HardConstraintPriority.High, id: DirectionalParryConstraintIdBase + (uint)i);
        }

        // 将活跃凝视禁止弧一并注入 HardConstraintBuffer（不覆盖更高优先级空间硬目标）。
        for (var i = 0; i < forbiddenArcCount && hardConstraints.Count < HardConstraintBuffer.MaxConstraints; i++)
            hardConstraints.TryAddForbiddenFacing(in _forbiddenArcs[i], HardConstraintPriority.Normal, id: GazeConstraintIdBase + (uint)i);

        // 9. 读取法系时间轴软引导（HoldPolicy / PrePosition / PreferredAM）与停机场地内收。
        var holdPolicyMode = TimelineTurretHoldMode.Default;
        var hasPreferredAm = false;
        PreferredAmAlliesHint preferredAmHint = default;
        var isInsideActiveStationAnchor = perception.ValueZones.IsInsideAnyGoalRelaxingZone(playerXZ, nowSec);

        if (_turretGuidance is not null)
        {
            if (_turretGuidance.TryGetHoldPolicy(nowMs, out var holdPolicy))
                holdPolicyMode = holdPolicy.Mode;

            if (!sink.HasGoal
                && !hasSlotGoal
                && !isInsideActiveStationAnchor
                && holdPolicyMode != TimelineTurretHoldMode.PreferStay
                && _turretGuidance.TryGetPrePosition(nowMs, out var prePos)
                && prePos.Active)
            {
                var anchorXZ = new Vector2(prePos.AnchorYalms.X, prePos.AnchorYalms.Z);
                var anchorDist = Vector2.Distance(playerXZ, anchorXZ);
                var withinDetour = prePos.MaxDetourYalms <= 0f || anchorDist <= prePos.MaxDetourYalms;
                if (withinDetour
                    && domain.ContainsWalkable(anchorXZ, nowSec)
                    && !IsPointInsideAnyHazard(activeHazards, anchorXZ, nowSec, settings.Coop.SafetyMarginYalms))
                {
                    var weight = holdPolicyMode == TimelineTurretHoldMode.ImmediateMove ? 4.0f : 1.5f;
                    goal = GoalSpec.CreatePointAnchor(anchorXZ, MathF.Max(0.35f, prePos.ToleranceYalms), anchorWeight: weight);
                    hardConstraints.TryAddGoal(in goal, HardConstraintPriority.Low, id: 3u);
                }
            }

            if (isTurretMode)
                hasPreferredAm = _turretGuidance.TryGetPreferredAmAllies(nowMs, out preferredAmHint);
        }

        // 9b. 声明式阶段编排规划（SoftDrift 软引力 / HardCommit 硬目标 / BranchMinimax 多分支前瞻）。
        PhaseChoreographyEvaluation choreography = default;
        var hasChoreographyBranchRegions = false;
        BranchSafeRegionBuffer8 choreographyBranchRegions = default;
        byte choreographyBranchMask = 0;

        if (settings.EnableTimelineChoreography && _encounterHost.ActiveStrategyRuntime.HasChoreographyCues)
        {
            var hasChoreoTarget = TryGetPrimaryTargetPose(
                in frame,
                out var choreoTargetXZ,
                out var choreoTargetFacingRad,
                out var choreoTargetHitboxRadius);
            var phaseState = _timelineSnapshot?.PhaseState ?? default;
            var choreoInput = new PhaseChoreographyInput
            {
                NowSec = nowSec,
                CombatElapsedMs = frame.Encounter.CombatElapsedMs ?? -1L,
                TimelinePhaseId = phaseState.PhaseId,
                TimelinePhaseElapsedMs = string.IsNullOrEmpty(phaseState.PhaseId) ? -1L : phaseState.PhaseElapsedMs,
                EncounterStageId = perception.CurrentStageId,
                LocalPartyPosition = perception.LocalPartyPosition,
                PlayerXZ = playerXZ,
                MoveSpeedYalmsPerSec = moveSpeed,
                SnapshotCushionSec = settings.Coop.SnapshotCushionSec,
                SafetyMarginYalms = settings.Coop.SafetyMarginYalms,
                ArenaCenterXZ = domain.Arena.IsUnbounded ? Vector2.Zero : domain.Arena.Center,
                HasTarget = hasChoreoTarget,
                TargetXZ = choreoTargetXZ,
                TargetFacingRad = choreoTargetFacingRad,
                TargetHitboxRadiusYalms = choreoTargetHitboxRadius,
                HasDynamicSlotOrGoal = sink.HasGoal || hasSlotGoal,
                ActiveDynamicBranchMask = sink.ActiveBranchMask
            };

            choreography = PhaseChoreographyPlanner.Evaluate(
                _encounterHost.ActiveStrategyRuntime,
                in choreoInput,
                in domain,
                activeHazards);

            if (choreography.Stage == ChoreographyStage.HardCommit)
            {
                var hardGoal = choreography.HardGoal;
                hardConstraints.TryAddGoal(in hardGoal, HardConstraintPriority.Normal, id: 4u);
                if (!sink.HasGoal && !hasSlotGoal)
                    goal = hardGoal;
                if (hardGoal.DeadlineSec > 0f && float.IsFinite(hardGoal.DeadlineSec))
                    goalDeadlineSec = float.IsFinite(goalDeadlineSec) ? MathF.Min(goalDeadlineSec, hardGoal.DeadlineSec) : hardGoal.DeadlineSec;
                if (choreography.TimeToResolveSec <= 2.2f)
                    goalIsMandatory = true;
            }
            else if (choreography.Stage == ChoreographyStage.BranchMinimax && sink.ActiveBranchMask == 0 && choreography.BranchMask != 0)
            {
                hasChoreographyBranchRegions = true;
                choreographyBranchRegions = choreography.BranchRegions;
                choreographyBranchMask = choreography.BranchMask;
            }
            else if (choreography.Stage == ChoreographyStage.SoftDrift && effectiveCombatValue.IsActive)
            {
                effectiveCombatValue = effectiveCombatValue.WithSoftDriftZone(
                    JobZoneTags.ChoreographySoftDrift,
                    choreography.ResolvedAnchorXZ,
                    choreography.ToleranceYalms,
                    choreography.EffectiveSoftWeight);
            }
        }

        var playerWithinArena = domain.Arena.IsUnbounded || domain.Arena.ContainsPlayer(playerXZ);
        var hasActiveAvoidanceContext = activeHazards.Length > 0
            || sink.FutureHazardCount > 0
            || sink.ActiveBranchMask != 0
            || hasChoreographyBranchRegions
            || hasActiveUnexemptLocalKb
            || !playerWithinArena
            || sink.Affordances.Length > 0
            || !hardConstraints.IsEmpty;

        var stillnessEnforcedNow = effectiveStillness.IsEnforcedAt(nowSec, in latencyBudget);
        var movementSuppressedNow = stillnessEnforcedNow
            || sink.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic;
        var slidecastWindowActive = isCasting && castRemainingMs is > 0 and <= SlidecastWindowMaxMs;
        var isCastingOutsideSlidecast = effectiveIsCasting && !slidecastWindowActive;
        var traversalState = BuildTraversalStateSnapshot(
            in frame,
            playerPos3D,
            nowSec,
            sink.StateBindings,
            sink.PlatformIslands);

        // 9c. 近战身位几何可行性 + 宿主全局真北协同规划（Boss 面向抖动迟滞、挂墙几何检测、Slot[1] 预站位与平静帧解锁）。
        // 平面首领场地与 DutyFlow 3D 走廊非首领驻守门控提前求值，避免走廊清怪期平静身位抢占 CorridorNavexRouter 或误报 HoldMechanicsWillArrive。
        var inPlanarBossArena = !domain.Arena.IsUnbounded || perceptionPipeline.IsBossEngaged;
        var dutyCtx = _configuration.DutyFlow.Enabled
            ? (ResolveDutyContextSource()?.CurrentDutyContext ?? CombatPositioningDutyContext.None)
            : CombatPositioningDutyContext.None;
        var dutyFlowHoldingCorridor = _configuration.DutyFlow.Enabled
            && dutyCtx.IsDutyFlowEnabled
            && dutyCtx.IsActive
            && dutyCtx.IsNonBossCombatHold;
        var canDrivePlanarCombatApproach = inPlanarBossArena || (!dutyFlowHoldingCorridor && perception.InCombat);

        var meleePositionalFeedback = MeleePositionalFeedback.None;
        var calmPositionalTargetSide = PositionalSide.Any;
        var calmPositionalTargetFacing = 0f;
        var suppressCalmSteerForBossMotion = false;
        var canMechanicsSteerPositional = settings.Enabled
            && settings.ControlMovement
            && canDrivePlanarCombatApproach
            && !isCombatStopped
            && !isCombatPaused
            && !movementSuppressedNow
            && !facingPreLockActive
            && !sink.ForbiddenDirectionsActive
            && !isCastingOutsideSlidecast
            && !isMovementCancellingChannelActive
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay
            && _movementArbiter?.Owner != MovementOwner.UserManualOverride;

        var playerRole = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role);
        if (inCombat
            && frame.Encounter.IsPvp != true
            && frame.Player.IsDead != true
            && playerRole == JobRole.MeleeDps
            && hasValidTarget
            && hasDefaultCombatGoal
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && frame.CurrentTarget.ObjectId is > 0UL and var posTargetId
            && FrameQuery.TryFindEntity(in frame, posTargetId, out var posTarget)
            && !posTarget.IsInvincible)
        {
            var rawTargetFacing = posTarget.FacingRadians is { } tf && float.IsFinite(tf) ? tf : 0f;
            var bossMotionTransient = UpdateBossMotionTransient(
                posTargetId,
                effectiveCombatValue.TargetPositionXZ,
                rawTargetFacing,
                posTarget.IsCasting == true,
                nowMs);
            var stabilizedFacing = StabilizeTargetFacing(posTargetId, rawTargetFacing, posTarget.IsCasting == true, nowMs);
            var positionalPlan = ResolveMeleePositionalPlan(in frame, posTargetId, _positionalPlanChannel, _positionalChannel, out var hasTrueNorthBuff);
            suppressCalmSteerForBossMotion = bossMotionTransient
                && (!positionalPlan.Primary.HasPositional || positionalPlan.Primary.EtaMs > 1_100);

            var mergedFutureCount = TacticalPlannerRuntime.CollectFutureHazards(
                sink.FutureHazards,
                activeHazards,
                nowSec,
                _mergedFutureHazardsScratch);
            var mergedFutureHazards = _mergedFutureHazardsScratch.AsSpan(0, mergedFutureCount);

            var feasibility = MeleePositionalFeasibilityEvaluator.Evaluate(
                in domain,
                activeHazards,
                mergedFutureHazards,
                in hardConstraints,
                effectiveCombatValue.TargetPositionXZ,
                stabilizedFacing,
                effectiveCombatValue.TargetHitboxRadiusYalms,
                effectiveCombatValue.MeleeReachYalms,
                playerXZ,
                moveSpeed,
                nowSec,
                settings.Coop.SafetyMarginYalms,
                settings.Coop.SnapshotCushionSec,
                effectiveCombatValue.TargetIsOmnidirectional,
                in positionalPlan,
                _preferredCornerSign,
                in traversalState);
            var nextCornerSign = feasibility.BestCornerSign;
            if (nextCornerSign != 0)
            {
                if (_preferredCornerSign == 0)
                {
                    _preferredCornerSign = nextCornerSign;
                    _preferredCornerSignSinceMs = nowMs;
                }
                else if (nextCornerSign != _preferredCornerSign)
                {
                    var heldCornerFeasible = _preferredCornerSign < 0
                        ? feasibility.LeftCornerFeasible
                        : feasibility.RightCornerFeasible;
                    var nextCornerFeasible = nextCornerSign < 0
                        ? feasibility.LeftCornerFeasible
                        : feasibility.RightCornerFeasible;
                    var dwellExpired = _preferredCornerSignSinceMs == long.MinValue
                        || nowMs < _preferredCornerSignSinceMs
                        || nowMs - _preferredCornerSignSinceMs >= CornerSwitchDwellMs;
                    if ((!heldCornerFeasible && nextCornerFeasible) || dwellExpired)
                    {
                        _preferredCornerSign = nextCornerSign;
                        _preferredCornerSignSinceMs = nowMs;
                    }
                }
            }

            var secondaryPositional = PositionalSide.Any;
            var secondaryWeight = 0f;
            var isPrePositioningNextSlot = false;
            if (!positionalPlan.Primary.HasPositional
                && !bossMotionTransient
                && !feasibility.IsWallOrGeometricallyOmni
                && !hasTrueNorthBuff)
            {
                var prePosIdx = feasibility.HorizonNextPosStepIndex >= 1 ? feasibility.HorizonNextPosStepIndex : 1;
                if (positionalPlan.TryGetStep(prePosIdx, out var nextStep)
                    && nextStep.HasPositional
                    && nextStep.EtaMs <= (int)MathF.Ceiling(effectiveGcdSec * PrePositionNextSlotGcdMultiplier * 1000f))
                {
                    var desiredSecByte = feasibility.HorizonRecommendedSide is JobActionPositional.Rear or JobActionPositional.Flank
                        ? feasibility.HorizonRecommendedSide
                        : nextStep.RequiredSide;
                    if (IsSideAllowedByMask(desiredSecByte, feasibility.SafeSectorsAtHorizonMask))
                    {
                        secondaryPositional = CombatValueField.PositionalSideFromByte(desiredSecByte);
                        if (secondaryPositional != PositionalSide.Any)
                        {
                            secondaryWeight = SecondaryPositionalWeight;
                            isPrePositioningNextSlot = canMechanicsSteerPositional && targetInAttackRing;
                        }
                    }
                }
            }

            ReadTrueNorthRuntime(in frame, _actions, out var tnCharges, out var tnNextRechargeMs);
            var recentlyUsedTrueNorth = IsRecentActiveTrueNorth(in frame);
            var execWindow = frame.ExecutionWindow;
            var gcdRemMs = (int)Math.Max(0L, execWindow.GcdRemainingMs ?? 0L);
            var weaveWindowMs = (int)Math.Clamp(JobActionPositional.ComputeTrueNorthWeaveWindowMs(in execWindow), 0L, int.MaxValue);
            var estimatedRttMs = (int)Math.Clamp(MathF.Round(settings.NetworkLatencyCapMs), 0f, 300f);
            var timelineGuidance = _positionalGuidance?.GetSnapshot(nowMs) ?? TimelinePositionalGuidanceSnapshot.Empty;
            var timelineSchedule = _timelineSnapshot?.Current;
            var timelinePhase = _timelineSnapshot?.PhaseState ?? default;
            var combatElapsedMs = frame.Encounter.CombatElapsedMs ?? 0L;
            var phaseElapsedMs = string.IsNullOrEmpty(timelinePhase.PhaseId) ? combatElapsedMs : timelinePhase.PhaseElapsedMs;
            var nextDowntimeInMs = frame.WorldHints.NextDowntimeInMs;
            var nextDowntimeEndInMs = frame.WorldHints.NextDowntimeEndInMs;
            if (!nextDowntimeInMs.HasValue
                && _timelineSnapshot?.DowntimeForecast is { IsValid: true } dtForecast
                && dtForecast.DowntimeAtMs >= combatElapsedMs)
            {
                nextDowntimeInMs = dtForecast.DowntimeAtMs - combatElapsedMs;
            }

            var playerCurrentSide = JobActionPositional.EvaluatePlayerSector(frame.Player, in posTarget);
            var mechanicsCanWalkRequired = canMechanicsSteerPositional
                && targetInAttackRing
                && !feasibility.IsWallOrGeometricallyOmni
                && !hasTrueNorthBuff
                && positionalPlan.Primary.HasPositional
                && feasibility.TimeToReachRequiredMs > 0;

            var plannerInput = new GlobalTrueNorthPlannerInput
            {
                TargetObjectId = posTargetId,
                TargetIsOmnidirectional = effectiveCombatValue.TargetIsOmnidirectional,
                IsWallOrGeometricallyOmni = feasibility.IsWallOrGeometricallyOmni,
                AutoTrueNorthEnabled = _configuration.CombatRoutine.AutoTrueNorth,
                TrueNorthCharges = tnCharges,
                NextChargeRemainingMs = tnNextRechargeMs,
                TrueNorthBuffActive = hasTrueNorthBuff,
                RecentlyUsedTrueNorth = recentlyUsedTrueNorth,
                NowMs = nowMs,
                PhaseElapsedMs = phaseElapsedMs,
                CombatElapsedMs = combatElapsedMs,
                GcdRemainingMs = gcdRemMs,
                WeaveWindowMs = weaveWindowMs,
                EstimatedLatencyMs = estimatedRttMs,
                RemainingWeaveCapacity = execWindow.RemainingWeaveCapacity,
                NextDowntimeInMs = nextDowntimeInMs,
                NextDowntimeEndInMs = nextDowntimeEndInMs,
                PlayerCurrentSide = playerCurrentSide,
                IsPlayerCastingOutsideSlidecast = isCastingOutsideSlidecast || isMovementCancellingChannelActive,
                IsActivelyMovingToPositional = mechanicsCanWalkRequired,
                IsPrePositioningNextSlot = isPrePositioningNextSlot,
                SafeSectorsNowMask = feasibility.SafeSectorsNowMask,
                SafeSectorsAtNextPosMask = feasibility.SafeSectorsAtNextPosMask,
                TimeToReachRequiredMs = feasibility.TimeToReachRequiredMs,
                TimeToReachAlternateMs = feasibility.TimeToReachAlternateMs,
                MechanicsNextLockInMs = feasibility.NextLockInMs,
                MechanicsNextLockDurationMs = feasibility.NextLockDurationMs,
                MechanicsLockReason = feasibility.LockReason,
                MechanicsRecommendedSide = feasibility.RecommendedSide,
                HasHorizonFeedback = true,
                SafeSectorsAtHorizonMask = feasibility.SafeSectorsAtHorizonMask,
                MechanicsHorizonRecommendedSide = feasibility.HorizonRecommendedSide,
                StepSafeMask = feasibility.StepSafeMask,
                HorizonPositionalEtaMs = feasibility.HorizonPositionalEtaMs,
                TimeToReachHorizonRequiredMs = feasibility.TimeToReachHorizonRequiredMs,
                TimeToReachHorizonAlternateMs = feasibility.TimeToReachHorizonAlternateMs,
                Plan = positionalPlan,
                TimelineGuidance = timelineGuidance,
                TimelineSchedule = timelineSchedule,
                CurrentPhaseId = timelinePhase.PhaseId
            };
            meleePositionalFeedback = GlobalTrueNorthPlanner.Evaluate(in plannerInput);

            var fieldDesiredSide = directionalParryActive
                ? PositionalSide.Rear
                : (meleePositionalFeedback.IsWallOrGeometricallyOmni
                    ? PositionalSide.Any
                    : CombatValueField.PositionalSideFromByte(meleePositionalFeedback.EffectiveDesiredSide));
            var fieldTrueNorthSuppressed = !directionalParryActive && meleePositionalFeedback.TrueNorthActiveOrCommitted;
            var fieldSecondarySide = fieldDesiredSide == PositionalSide.Any
                && !fieldTrueNorthSuppressed
                && !meleePositionalFeedback.IsWallOrGeometricallyOmni
                ? secondaryPositional
                : PositionalSide.Any;
            var fieldSecondaryWeight = fieldSecondarySide != PositionalSide.Any ? secondaryWeight : 0f;
            var dynamicPositionalWeight = activeHazards.Length == 0 && mergedFutureCount == 0
                ? 6.0f
                : (activeHazards.Length == 0
                    ? 4.2f
                    : (tnCharges > 0 && _configuration.CombatRoutine.AutoTrueNorth ? 2.2f : 3.6f));
            calmPositionalTargetSide = fieldDesiredSide != PositionalSide.Any ? fieldDesiredSide : fieldSecondarySide;
            calmPositionalTargetFacing = stabilizedFacing;

            var updatedField = CombatValueField.CreateMelee(
                effectiveCombatValue.TargetPositionXZ,
                effectiveCombatValue.TargetHitboxRadiusYalms,
                stabilizedFacing,
                fieldDesiredSide,
                trueNorthAvailableWeight: hasTrueNorthBuff ? 1.0f : 0f,
                meleeReachYalms: effectiveCombatValue.MeleeReachYalms,
                targetIsOmnidirectional: effectiveCombatValue.TargetIsOmnidirectional || meleePositionalFeedback.IsWallOrGeometricallyOmni,
                softMarginYalms: effectiveCombatValue.SoftMarginYalms,
                valueZones: effectiveCombatValue.ValueZones,
                trueNorthSuppressed: fieldTrueNorthSuppressed,
                secondaryPositional: fieldSecondarySide,
                secondaryPositionalWeight: fieldSecondaryWeight,
                preferredCornerSign: _preferredCornerSign) with
            {
                BasePositionalWeight = dynamicPositionalWeight
            };
            if (effectiveCombatValue.IsCasting)
            {
                updatedField = updatedField with
                {
                    IsCasting = true,
                    RemainingCastSec = effectiveCombatValue.RemainingCastSec,
                    SlidecastReachYalms = effectiveCombatValue.SlidecastReachYalms,
                    CastInterruptPenalty = effectiveCombatValue.CastInterruptPenalty
                };
            }
            if (hasExactParryArc)
                updatedField = updatedField.WithDirectionalParry(parrySourceXZ, parryCenterAngleRad, parryHalfAngleRad);
            effectiveCombatValue = updatedField;

            if (fieldDesiredSide != PositionalSide.Any)
            {
                defaultCombatGoal = GoalSpec.CreatePositionalSector(
                    effectiveCombatValue.TargetPositionXZ,
                    stabilizedFacing,
                    defaultCombatGoal.MinRangeYalms,
                    defaultCombatGoal.MaxRangeYalms,
                    fieldDesiredSide,
                    uptimeWeight: 3.0f,
                    positionalWeight: directionalParryActive ? 2.5f : 1.5f) with
                {
                    SoftMarginYalms = settings.Coop.SoftMarginYalms,
                    EdgeSoftWeight = 0.5f
                };
            }
            else if (defaultCombatGoal.Kind == GoalKind.PositionalSector)
            {
                defaultCombatGoal = GoalSpec.CreateMeleeTargetRing(
                    effectiveCombatValue.TargetPositionXZ,
                    defaultCombatGoal.MinRangeYalms,
                    defaultCombatGoal.MaxRangeYalms,
                    uptimeWeight: 3.0f) with
                {
                    SoftMarginYalms = settings.Coop.SoftMarginYalms,
                    EdgeSoftWeight = 0.5f
                };
            }
        }

        // 按 MechanicsSettings.MobilityPolicy（默认 Conservative）+ MobilityLease 1:1 映射零分配 MobilityOptionBuffer。
        // 先于战斗步行贴近求值，确保已授权近战返场突进（如金刚极意/带租约晓天）优先执行而不被步行目标覆盖。
        var mobilityBlocked = movementSuppressedNow
            || sink.SuppressActions
            || isCombatStopped;
        var mobilityOptions = mobilityBlocked
            ? MobilityOptionBuffer.Empty
            : BuildMobilityOptions(
                in frame,
                playerXZ,
                in domain,
                activeHazards,
                nowSec,
                settings.Coop.SafetyMarginYalms,
                settings.MobilityPolicy,
                hasActiveAvoidanceContext,
                in mobilityLease,
                _actions,
                perceptionPipeline.AllyKinematics,
                sink);

        var needsReEngageMobility = effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && effectiveCombatValue.HasCombatTarget
            && !effectiveCombatValue.IsWithinAttackRange(playerXZ)
            && HasAuthorizedReEngageOption(in mobilityOptions);

        // 战斗超距自动贴近完全归属机制避险模块（不依赖 DutyFlow）：
        // 在平面首领场地内，或未处于 DutyFlow 激活态 3D 走廊清怪期时，无活跃危险/硬约束/未免疫击退且满足读条/静止/凝视/PreferStay 保护时主动走入攻击环；
        // 不再因存在已授权突进（needsReEngageMobility）而关闭步行贴近，确保突进因短距被 MobilityEdgePlanner 拒绝时无缝回退步行走入 3y 攻击环。
        var needsCombatRangeApproach = !hasActiveAvoidanceContext
            && !hasActiveUnexemptLocalKb
            && settings.Enabled
            && settings.ControlMovement
            && settings.AutoApproachTargetInCombat
            && !isCombatStopped
            && !isCombatPaused
            && canDrivePlanarCombatApproach
            && hasValidTarget
            && hasDefaultCombatGoal
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.HasCombatTarget
            && !effectiveCombatValue.IsWithinAttackRange(playerXZ)
            && !movementSuppressedNow
            && !facingPreLockActive
            && !sink.ForbiddenDirectionsActive
            && !isCastingOutsideSlidecast
            && !isMovementCancellingChannelActive
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay;

        var needsSoftDriftCheck = (choreography.Stage == ChoreographyStage.SoftDrift
                && (effectiveCombatValue.IsActive && effectiveCombatValue.ValueZones.TryGetSoftDriftZone(out var softDriftZone)
                    ? !softDriftZone.Contains(playerXZ)
                    : Vector2.Distance(playerXZ, choreography.ResolvedAnchorXZ) > choreography.ToleranceYalms + 0.02f))
            || (hasSoftSinkAnchor
                && effectiveCombatValue.IsActive
                && effectiveCombatValue.ValueZones.TryGetSoftDriftZone(out var sinkSoftZone)
                && !sinkSoftZone.Contains(playerXZ));
        var isSoftChoreographyDrift = !hasActiveAvoidanceContext
            && settings.Enabled
            && settings.ControlMovement
            && !isCombatStopped
            && !isCombatPaused
            && !movementSuppressedNow
            && !facingPreLockActive
            && !sink.ForbiddenDirectionsActive
            && !isCastingOutsideSlidecast
            && !isMovementCancellingChannelActive
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay
            && needsSoftDriftCheck;

        var approachGoal = defaultCombatGoal;
        var approachCombatValue = effectiveCombatValue;
        if (needsCombatRangeApproach)
        {
            // 略微内收到达死区余量，避免 MovementArbiter 提前停步在攻击环外缘导致贴近不足或边界抖动。
            var deadband = Math.Clamp(settings.Coop.ArrivalDeadbandYalms, 0.25f, 0.40f);
            if (effectiveCombatValue.IsMelee)
            {
                var tuck = MathF.Max(0.45f, deadband + 0.20f);
                var minSafeMaxR = MathF.Max(defaultCombatGoal.MinRangeYalms + 0.10f, effectiveCombatValue.TargetHitboxRadiusYalms + 0.50f);
                var tuckedMaxR = MathF.Max(minSafeMaxR, defaultCombatGoal.MaxRangeYalms - tuck);
                var tuckedReach = MathF.Max(0.50f, effectiveCombatValue.MeleeReachYalms - tuck);
                approachGoal = defaultCombatGoal with { MaxRangeYalms = tuckedMaxR };
                approachCombatValue = effectiveCombatValue with { MeleeReachYalms = tuckedReach };
            }
            else
            {
                var tuck = MathF.Max(1.0f, deadband + 0.50f);
                var minSafeMaxR = MathF.Max(5.0f, effectiveCombatValue.TargetHitboxRadiusYalms + 5.0f);
                var tuckedMaxR = MathF.Max(minSafeMaxR, defaultCombatGoal.MaxRangeYalms - tuck);
                var tuckedReach = MathF.Max(5.0f, effectiveCombatValue.RangedMaxRangeYalms - tuck);
                approachGoal = defaultCombatGoal with { MaxRangeYalms = tuckedMaxR };
                approachCombatValue = effectiveCombatValue with { RangedMaxRangeYalms = tuckedReach };
            }
        }

        // 走廊活跃 AoE 时兼容融合近距战斗走位通道目标。
        if (!sink.HasGoal
            && !hasSlotGoal
            && goal.Kind == GoalKind.None
            && activeHazards.Length > 0
            && _combatGoalChannel is not null
            && _combatGoalChannel.TryGetActive(nowMs, out var closeCombatGoal))
        {
            goal = closeCombatGoal.Kind == GoalKind.MeleeTargetRing
                && hasDefaultCombatGoal
                && defaultCombatGoal.Kind == GoalKind.PositionalSector
                ? defaultCombatGoal
                : closeCombatGoal;
        }

        // 平静帧近战身位解锁提前于 goal 终态计算，确保 SolverGoal 同步携带 PositionalSector 避免异步护栏 CompletedSafe 提前停步。
        var wantsCalmPrimaryPositional = effectiveCombatValue.ComputeEffectivePositionalWeight() > 0.5f
            && !effectiveCombatValue.IsWithinLegalPositionalSector(playerXZ);
        var wantsCalmSecondaryPositional = !wantsCalmPrimaryPositional
            && effectiveCombatValue.ComputeEffectiveSecondaryPositionalWeight() > 0.5f
            && !effectiveCombatValue.IsWithinLegalSecondaryPositionalSector(playerXZ);
        var needsCalmPositionalSteer = !hasActiveAvoidanceContext
            && !hasActiveUnexemptLocalKb
            && !needsCombatRangeApproach
            && !isSoftChoreographyDrift
            && !suppressCalmSteerForBossMotion
            && canMechanicsSteerPositional
            && hasValidTarget
            && hasDefaultCombatGoal
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && targetInAttackRing
            && !meleePositionalFeedback.IsWallOrGeometricallyOmni
            && !meleePositionalFeedback.TrueNorthActiveOrCommitted
            && (wantsCalmPrimaryPositional || wantsCalmSecondaryPositional);

        GoalSpec effectiveGoal;
        if (!sink.HasGoal && !hasSlotGoal && goal.Kind == GoalKind.None && hasDefaultCombatGoal)
        {
            effectiveGoal = defaultCombatGoal;
            if (hasActiveAvoidanceContext)
                goal = defaultCombatGoal;
            else if (needsCombatRangeApproach)
                // 当存在已授权近战返场位移（needsReEngageMobility）时，保持 legacy goal 为 None，
                // 避免 MobilityEdgePlanner.TryPlanEvadeOrAnchorEdge 把纯近战追击误判为 Evade-Edge（破坏 ReEngage 租约校验）；
                // 此时仍由 approachCombatValue（内收攻击环）驱动无缝步行回退与突进规划。
                goal = needsReEngageMobility ? GoalSpec.None(settings.Coop.SoftMarginYalms) : approachGoal;
            else if (isSoftChoreographyDrift)
                goal = defaultCombatGoal;
            else if (needsCalmPositionalSteer)
                goal = defaultCombatGoal.Kind == GoalKind.PositionalSector
                    ? defaultCombatGoal
                    : (calmPositionalTargetSide != PositionalSide.Any
                        ? GoalSpec.CreatePositionalSector(
                            effectiveCombatValue.TargetPositionXZ,
                            calmPositionalTargetFacing,
                            defaultCombatGoal.MinRangeYalms,
                            defaultCombatGoal.MaxRangeYalms,
                            calmPositionalTargetSide,
                            uptimeWeight: 3.0f,
                            positionalWeight: 1.5f) with
                        {
                            SoftMarginYalms = settings.Coop.SoftMarginYalms,
                            EdgeSoftWeight = 0.5f
                        }
                        : defaultCombatGoal);
        }
        else if (!sink.HasGoal && !hasSlotGoal && goal.Kind == GoalKind.None && isSoftChoreographyDrift)
        {
            goal = GoalSpec.CreatePointAnchor(
                choreography.ResolvedAnchorXZ,
                choreography.ToleranceYalms,
                anchorWeight: choreography.EffectiveSoftWeight);
            effectiveGoal = goal;
        }
        else
        {
            effectiveGoal = goal;
        }

        if (isTurretMode
            && !hasValidTarget
            && !sink.HasGoal
            && !hasSlotGoal
            && goal.Kind == GoalKind.None
            && !isInsideActiveStationAnchor
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay
            && activeHazards.Length == 0
            && !domain.Arena.IsUnbounded
            && domain.Arena.SignedDistanceInside(playerXZ, applyPlayerInset: true) < 3.5f)
        {
            goal = GoalSpec.CreatePointAnchor(domain.Arena.Center, deadbandYalms: 11.5f, anchorWeight: 1.0f);
            effectiveGoal = goal;
        }

        // 10. 构造法系下一步读条承诺与非平面遍历状态快照。
        CasterMoveCommitment commitment = default;
        var hasCommitment = _moveCommitment is not null
            && isTurretMode
            && _moveCommitment.TryGetLatest(nowMs, out commitment)
            && commitment.IsValid;

        var castTotalSec = 0f;
        if (isCasting && FrameQuery.TryFindEntity(frame, frame.Player.ObjectId, out var selfEnt) && selfEnt.CastTotalMs is { } totMs && totMs > 0)
            castTotalSec = totMs / 1000f;
        else if (hasPendingQueuedHardcast && _pendingQueuedCastTotalMs > 0L)
            castTotalSec = _pendingQueuedCastTotalMs / 1000f;

        var playerState = new SolverPlayerState
        {
            Position = playerXZ,
            MoveSpeedYalmsPerSec = moveSpeed,
            IsCasting = effectiveIsCasting,
            RemainingCastSec = effectiveRemainingCastSec,
            SlidecastWindowActive = slidecastWindowActive,
            HasObservedAntiKnockbackImmunity = perception.HasAntiKnockbackImmunity,
            AntiKnockbackImmunityRemainingSec = perception.AntiKnockbackRemainingSec,
            EffectiveGcdSec = effectiveGcdSec,
            ValueZones = effectiveCombatValue.IsActive ? effectiveCombatValue.ValueZones : baseValueZones,
            CurrentCastTotalSec = castTotalSec,
            NextCastDurationSec = hasCommitment ? Math.Max(0, commitment.PlannedNextCastMs) / 1000f : null,
            StopFlushMarginSec = hasCommitment && commitment.StopFlushMarginMs > 0
                ? commitment.StopFlushMarginMs / 1000f
                : 0f,
            TraversalState = traversalState
        };

        // 11. 汇总求解器战斗输出价值场与纯位移返场标志。
        var isMobilityReEngageOnly = !hasActiveAvoidanceContext
            && !needsCombatRangeApproach
            && !isSoftChoreographyDrift
            && !needsCalmPositionalSteer
            && needsReEngageMobility;
        var solverCombatValue = hasActiveAvoidanceContext
            ? effectiveCombatValue
            : (needsCombatRangeApproach
                ? approachCombatValue
                : ((isSoftChoreographyDrift || needsCalmPositionalSteer || needsReEngageMobility)
                    ? effectiveCombatValue
                    : CombatValueField.None));

        LastHardConstraints = hardConstraints;
        LastCombatValueField = effectiveCombatValue;
        LastMobilityOptions = mobilityOptions;
        LastKnockbackPlan = primaryKbPlan;
        LastEffectiveGoal = effectiveGoal;
        LastAntiKnockbackPlan = antiKbPlanMode;
        LastChoreographyEvaluation = choreography;
        LastMeleePositionalFeedback = meleePositionalFeedback;
        LastChannelFreezeActive = isMovementCancellingChannelActive;

        return new CombatObjectiveFrameOutput
        {
            HardConstraints = hardConstraints,
            EffectiveCombatValue = effectiveCombatValue,
            SolverCombatValue = solverCombatValue,
            MobilityOptions = mobilityOptions,
            EffectiveGoal = effectiveGoal,
            SolverGoal = goal,
            GoalIsMandatory = goalIsMandatory,
            GoalDeadlineSec = goalDeadlineSec,
            KnockbackPlan = primaryKbPlan,
            AntiKnockbackPlan = antiKbPlanMode,
            EffectiveNextKnockbackInSec = effectiveNextKnockbackInSec,
            SuppressBlockableKnockbackTakeoverBeyondSec = suppressBlockableKbTakeoverBeyondSec,
            HasActiveUnexemptLocalKnockback = hasActiveUnexemptLocalKb,
            IsTurretMode = isTurretMode,
            IsCasting = isCasting,
            EffectiveGcdSec = effectiveGcdSec,
            MoveSpeedYalmsPerSec = moveSpeed,
            HasValidTarget = hasValidTarget,
            TargetabilityFlags = targetabilityFlags,
            DirectionalParryActive = directionalParryActive,
            IsPlayerInDirectionalParryArc = isPlayerInDirectionalParryArc,
            HoldPolicyMode = holdPolicyMode,
            HasPreferredAm = hasPreferredAm,
            PreferredAmHint = preferredAmHint,
            HasCommitment = hasCommitment,
            Commitment = commitment,
            PlayerState = playerState,
            EffectiveLockedFacingRad = effectiveLockedFacingRad,
            FacingPreLockActive = facingPreLockActive,
            GazeFacingLocked = gazeFacingLocked,
            ForcedMarchLocked = forcedMarchLocked,
            TemporalAnchorLocked = temporalAnchorLocked,
            EffectiveStillness = effectiveStillness,
            MergedHazardCount = _mergedHazardCount,
            ResolvedHazardCount = _resolvedHazardCount,
            NextStageSlotCount = _nextStageSlotCount,
            ForbiddenArcCount = _forbiddenArcCount,
            TargetInAttackRing = targetInAttackRing,
            HasActiveMobilityLease = mobilityLease.IsActive && !mobilityLease.IsExpiredAt(nowMs),
            ActiveMobilityLease = mobilityLease,
            IsCombatRangeApproach = needsCombatRangeApproach,
            IsSoftChoreographyDrift = isSoftChoreographyDrift,
            Choreography = choreography,
            HasChoreographyBranchRegions = hasChoreographyBranchRegions,
            ChoreographyBranchRegions = choreographyBranchRegions,
            ChoreographyBranchMask = choreographyBranchMask,
            IsMobilityReEngageOnly = isMobilityReEngageOnly,
            HasRecentMobilityAction = hasRecentMobilityAction,
            IsCalmPositionalSteer = needsCalmPositionalSteer,
            IsMovementCancellingChannelActive = isMovementCancellingChannelActive,
            MeleePositionalFeedback = meleePositionalFeedback
        };
    }

    private static bool HasAuthorizedReEngageOption(in MobilityOptionBuffer options)
    {
        for (var i = 0; i < options.Count; i++)
        {
            var opt = options[i];
            if (opt.IsValid
                && !opt.IsSurvivalOnly
                && (opt.UsageFlags & (MobilityEdgeUsageFlags.ReEngage | MobilityEdgeUsageFlags.AnchorReturn)) != 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 从 <see cref="JobMobilityProfile.QueryAvailable"/> 按两段式授权（常规授权 + 仅救命越权）
    /// 1:1 零堆分配映射构造 <see cref="MobilityOptionBuffer"/>。
    /// </summary>
    internal static MobilityOptionBuffer BuildMobilityOptions(
        in CombatFrame frame,
        Vector2 playerXZ,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMargin,
        MobilityExecutionPolicy policy,
        bool hasAvoidanceContext,
        in MobilityLease lease,
        IMemApiAction? actions,
        AllyKinematicsTracker? allyKinematics = null,
        EncounterMechanicSink? sink = null)
    {
        if (policy == MobilityExecutionPolicy.Disabled
            || frame.Player.JobId is not { } job
            || frame.Player.IsDead == true
            || frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
        {
            return MobilityOptionBuffer.Empty;
        }

        var jobAbilities = JobMobilityProfile.ForJob(job);
        if (jobAbilities.IsEmpty)
            return MobilityOptionBuffer.Empty;

        var playerLevel = frame.Player.Level ?? 100;
        var nowMs = frame.Header.SampledAtMs;
        var normalUrgency = hasAvoidanceContext ? MobilityUrgency.MechanicAvoidance : MobilityUrgency.Routine;

        JobMobilityCandidateBuffer8 normalBuf = default;
        JobMobilityCandidateBuffer8 emergencyBuf = default;
        int normalCount;
        int emergencyCount;

        // 优先使用帧内 ActionStates；若部分职业位移技能未在 ACR 目录声明且存在 IMemApiAction，则零分配补读原生冷却与充能。
        var frameStates = frame.ActionStates.Span;
        if (actions is not null && !ContainsAllJobMobilityStates(jobAbilities, frameStates))
        {
            Span<JobMobilityActionRuntime> runtimes = stackalloc JobMobilityActionRuntime[8];
            var runtimeCount = PopulateMobilityRuntimes(jobAbilities, playerLevel, frameStates, actions, runtimes);
            Span<uint> activeStatuses = stackalloc uint[32];
            var statusCount = CollectPlayerStatusIds(in frame, activeStatuses);
            var env = BuildMobilityEnvironment(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, allyKinematics);

            normalCount = JobMobilityProfile.QueryAvailable(
                job, playerLevel, nowMs, MobilityUsageFlags.All, policy, normalUrgency, in lease,
                runtimes[..runtimeCount], activeStatuses[..statusCount], in env, normalBuf, assumeReadyWhenUnlisted: false);
            emergencyCount = JobMobilityProfile.QueryAvailable(
                job, playerLevel, nowMs, MobilityUsageFlags.All, policy, MobilityUrgency.MandatoryHard, in lease,
                runtimes[..runtimeCount], activeStatuses[..statusCount], in env, emergencyBuf, assumeReadyWhenUnlisted: false);
        }
        else
        {
            normalCount = JobMobilityProfile.QueryAvailable(
                in frame, MobilityUsageFlags.All, policy, normalUrgency, in lease, normalBuf, assumeReadyWhenUnlisted: false);
            emergencyCount = JobMobilityProfile.QueryAvailable(
                in frame, MobilityUsageFlags.All, policy, MobilityUrgency.MandatoryHard, in lease, emergencyBuf, assumeReadyWhenUnlisted: false);
        }

        if (normalCount == 0 && emergencyCount == 0)
            return MobilityOptionBuffer.Empty;

        var buffer = MobilityOptionBuffer.Empty;

        for (var i = 0; i < normalCount && buffer.Count < MobilityOptionBuffer.MaxOptions; i++)
            AppendCandidateOptions(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, in lease, in normalBuf[i], isSurvivalOnly: false, allyKinematics, sink, ref buffer);

        for (var i = 0; i < emergencyCount && buffer.Count < MobilityOptionBuffer.MaxOptions; i++)
        {
            var cand = emergencyBuf[i];
            if (ContainsActionId(normalBuf, normalCount, cand.Spec.ActionId))
                continue;
            AppendCandidateOptions(in frame, playerXZ, in domain, activeHazards, nowSec, safetyMargin, in lease, in cand, isSurvivalOnly: true, allyKinematics, sink, ref buffer);
        }

        return buffer;
    }

    private static void AppendCandidateOptions(
        in CombatFrame frame,
        Vector2 playerXZ,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMargin,
        in MobilityLease lease,
        in JobMobilityAbilityCandidate candidate,
        bool isSurvivalOnly,
        AllyKinematicsTracker? allyKinematics,
        EncounterMechanicSink? sink,
        ref MobilityOptionBuffer buffer)
    {
        var spec = candidate.Spec;
        // 充能未知时最多按一层估计，仍允许求解器为强制救命规划这次位移。
        if (frame.ReservedDashActionId == spec.ActionId && candidate.AvailableCharges <= 1)
            isSurvivalOnly = true;
        var kinematics = spec.Kinematics == MobilityKinematicsKind.Blink
            ? MobilityEdgeKinematics.Blink
            : MobilityEdgeKinematics.SlideDash;
        var usageFlags = MapUsageFlags(spec.Usage);
        if (usageFlags == MobilityEdgeUsageFlags.None)
            return;

        var animLockSec = spec.AnimationLockMs > 0 ? spec.AnimationLockMs / 1000f : 0.60f;
        var costPenalty = ComputeMobilityUsageCostPenalty(in candidate, isSurvivalOnly);
        var maxRange = spec.CastRangeYalms > 0f ? spec.CastRangeYalms : spec.TravelDistanceYalms;

        switch (spec.TargetMode)
        {
            case MobilityTargetMode.SelfForward:
                buffer.TryAdd(new MobilityEdgeOption
                {
                    ActionId = spec.ActionId,
                    TargetMode = MobilityEdgeTargetMode.SelfForward,
                    KinematicsKind = kinematics,
                    MaxRangeYalms = spec.TravelDistanceYalms,
                    FixedDistanceYalms = spec.TravelDistanceYalms,
                    AnimationLockSec = animLockSec,
                    UsageCostPenaltyYalms = costPenalty,
                    CanBreakCast = false,
                    IsSurvivalOnly = isSurvivalOnly,
                    UsageFlags = usageFlags
                });
                break;

            case MobilityTargetMode.SelfBackward:
                buffer.TryAdd(new MobilityEdgeOption
                {
                    ActionId = spec.ActionId,
                    TargetMode = MobilityEdgeTargetMode.SelfBackward,
                    KinematicsKind = kinematics,
                    MaxRangeYalms = spec.TravelDistanceYalms,
                    FixedDistanceYalms = spec.TravelDistanceYalms,
                    AnimationLockSec = animLockSec,
                    UsageCostPenaltyYalms = costPenalty,
                    CanBreakCast = false,
                    IsSurvivalOnly = isSurvivalOnly,
                    UsageFlags = usageFlags
                });
                break;

            case MobilityTargetMode.GroundTarget:
                buffer.TryAdd(new MobilityEdgeOption
                {
                    ActionId = spec.ActionId,
                    TargetMode = MobilityEdgeTargetMode.GroundTarget,
                    KinematicsKind = kinematics,
                    MaxRangeYalms = maxRange,
                    FixedDistanceYalms = 0f,
                    AnimationLockSec = animLockSec,
                    UsageCostPenaltyYalms = costPenalty,
                    CanBreakCast = false,
                    IsSurvivalOnly = isSurvivalOnly,
                    UsageFlags = usageFlags
                });
                break;

            case MobilityTargetMode.AnchorReturn:
                if (spec.OwnedAnchorDataId != 0u
                    && TryFindOwnedEntityPosition(frame.Entities.Span, frame.Player.ObjectId, spec.OwnedAnchorDataId, out var anchorPos))
                {
                    // 未获显式 MobilityLease(ReturnToAnchor) 授权时，常规回黑魔纹交由 BlackMageAI 决策（可权衡 BTL 与 Retrace），
                    // 宿主求解器仅在致命生存避险（IsSurvivalOnly）时才考虑 7419。
                    var explicitAnchorLease = lease.IsActive
                        && (lease.ActionId == 0u || lease.ActionId == spec.ActionId)
                        && (lease.AllowedUsage & MobilityUsageFlags.ReturnToAnchor) != 0;
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        FixedTargetPosXZ = anchorPos,
                        TargetMode = MobilityEdgeTargetMode.AnchorReturn,
                        KinematicsKind = kinematics,
                        MaxRangeYalms = maxRange,
                        AnimationLockSec = animLockSec,
                        UsageCostPenaltyYalms = costPenalty,
                        CanBreakCast = false,
                        IsSurvivalOnly = isSurvivalOnly || !explicitAnchorLease,
                        UsageFlags = usageFlags
                    });
                }
                break;

            case MobilityTargetMode.TargetEnemy:
                if (TryGetCurrentAttackableTarget(in frame, out var enemyId, out var enemyPos, out var enemyHitbox, sink))
                {
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        TargetEntityId = enemyId,
                        FixedTargetPosXZ = enemyPos,
                        TargetHitboxRadiusYalms = enemyHitbox,
                        TargetMode = MobilityEdgeTargetMode.TargetEnemy,
                        KinematicsKind = kinematics,
                        MaxRangeYalms = maxRange,
                        FixedDistanceYalms = spec.IsBackward ? spec.TravelDistanceYalms : 0f,
                        AnimationLockSec = animLockSec,
                        UsageCostPenaltyYalms = costPenalty,
                        CanBreakCast = false,
                        IsSurvivalOnly = isSurvivalOnly,
                        UsageFlags = usageFlags
                    });
                }
                break;

            case MobilityTargetMode.TargetAlly:
            {
                // 与魔纹步 7419 对齐：黑魔以太步 155 未获显式 MobilityLease 授权时，常规输出位移交由 BlackMageAI 统一决策，
                // 宿主求解器仅在致命生存避险（IsSurvivalOnly）时越权触发，消除宿主与 ACR 双管线抢占。
                var explicitAllyLease = lease.IsActive
                    && (lease.ActionId == 0u || lease.ActionId == spec.ActionId)
                    && (lease.AllowedUsage & (MobilityUsageFlags.Evade | MobilityUsageFlags.AllySnap)) != 0;
                var effectiveSurvivalOnly = isSurvivalOnly || (spec.ActionId == 155u && !explicitAllyLease);
                var minAllyDist = effectiveSurvivalOnly ? 1.5f : 5.0f;
                Span<ulong> allyIds = stackalloc ulong[3];
                Span<Vector2> allyPositions = stackalloc Vector2[3];
                var allyCount = CollectSafeAlliesForMobility(
                    in frame, playerXZ, minAllyDist, maxRange, in domain, activeHazards, nowSec, safetyMargin, allyKinematics, allyIds, allyPositions);
                for (var ai = 0; ai < allyCount && buffer.Count < MobilityOptionBuffer.MaxOptions; ai++)
                {
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        TargetEntityId = allyIds[ai],
                        FixedTargetPosXZ = allyPositions[ai],
                        TargetMode = MobilityEdgeTargetMode.TargetAlly,
                        KinematicsKind = kinematics,
                        MaxRangeYalms = maxRange,
                        AnimationLockSec = animLockSec,
                        UsageCostPenaltyYalms = effectiveSurvivalOnly ? MathF.Max(costPenalty, 6.0f) : costPenalty,
                        CanBreakCast = false,
                        IsSurvivalOnly = effectiveSurvivalOnly,
                        UsageFlags = usageFlags
                    });
                }
                break;
            }

            case MobilityTargetMode.TargetEnemyOrAlly:
                if (TryGetCurrentAttackableTarget(in frame, out var dualEnemyId, out var dualEnemyPos, out var dualEnemyHitbox, sink))
                {
                    buffer.TryAdd(new MobilityEdgeOption
                    {
                        ActionId = spec.ActionId,
                        TargetEntityId = dualEnemyId,
                        FixedTargetPosXZ = dualEnemyPos,
                        TargetHitboxRadiusYalms = dualEnemyHitbox,
                        TargetMode = MobilityEdgeTargetMode.TargetEnemy,
                        KinematicsKind = kinematics,
                        MaxRangeYalms = maxRange,
                        FixedDistanceYalms = spec.IsBackward ? spec.TravelDistanceYalms : 0f,
                        AnimationLockSec = animLockSec,
                        UsageCostPenaltyYalms = costPenalty,
                        CanBreakCast = false,
                        IsSurvivalOnly = isSurvivalOnly,
                        UsageFlags = usageFlags
                    });
                }

                if (buffer.Count < MobilityOptionBuffer.MaxOptions)
                {
                    var minDualAllyDist = isSurvivalOnly ? 1.5f : 5.0f;
                    Span<ulong> dualAllyIds = stackalloc ulong[3];
                    Span<Vector2> dualAllyPositions = stackalloc Vector2[3];
                    var dualCount = CollectSafeAlliesForMobility(
                        in frame, playerXZ, minDualAllyDist, maxRange, in domain, activeHazards, nowSec, safetyMargin, allyKinematics, dualAllyIds, dualAllyPositions);
                    for (var ai = 0; ai < dualCount && buffer.Count < MobilityOptionBuffer.MaxOptions; ai++)
                    {
                        buffer.TryAdd(new MobilityEdgeOption
                        {
                            ActionId = spec.ActionId,
                            TargetEntityId = dualAllyIds[ai],
                            FixedTargetPosXZ = dualAllyPositions[ai],
                            TargetMode = MobilityEdgeTargetMode.TargetAlly,
                            KinematicsKind = kinematics,
                            MaxRangeYalms = maxRange,
                            AnimationLockSec = animLockSec,
                            UsageCostPenaltyYalms = costPenalty,
                            CanBreakCast = false,
                            IsSurvivalOnly = isSurvivalOnly,
                            UsageFlags = usageFlags
                        });
                    }
                }
                break;
        }
    }

    private static float ComputeMobilityUsageCostPenalty(in JobMobilityAbilityCandidate candidate, bool isSurvivalOnly)
    {
        if (isSurvivalOnly)
            return 6.0f;

        var multiChargeHeadroom = candidate.AvailableCharges >= 2 || (candidate.MaxCharges > 1 && candidate.AvailableCharges >= candidate.MaxCharges);
        return candidate.Spec.Tier switch
        {
            MobilityTier.Tier0PureUtility => multiChargeHeadroom ? 0.8f : 1.5f,
            MobilityTier.Tier1Conditional => multiChargeHeadroom ? 2.0f : 3.0f,
            MobilityTier.Tier2Damaging => multiChargeHeadroom ? 2.5f : 4.0f,
            _ => 2.5f
        };
    }

    private static MobilityEdgeUsageFlags MapUsageFlags(MobilityUsageFlags flags)
    {
        var result = MobilityEdgeUsageFlags.None;
        if ((flags & MobilityUsageFlags.Evade) != 0)
            result |= MobilityEdgeUsageFlags.Evade;
        if ((flags & MobilityUsageFlags.ReEngage) != 0)
            result |= MobilityEdgeUsageFlags.ReEngage;
        if ((flags & MobilityUsageFlags.Backstep) != 0)
            result |= MobilityEdgeUsageFlags.Backstep;
        if ((flags & MobilityUsageFlags.ReturnToAnchor) != 0)
            result |= MobilityEdgeUsageFlags.AnchorReturn;
        if ((flags & MobilityUsageFlags.AllySnap) != 0)
            result |= MobilityEdgeUsageFlags.AllySnap;
        return result;
    }

    private static bool ContainsActionId(in JobMobilityCandidateBuffer8 buffer, int count, uint actionId)
    {
        for (var i = 0; i < count; i++)
        {
            if (buffer[i].Spec.ActionId == actionId)
                return true;
        }
        return false;
    }

    private static bool ContainsAllJobMobilityStates(ReadOnlySpan<JobMobilityAbilitySpec> specs, ReadOnlySpan<ActionStateSnapshot> states)
    {
        for (var i = 0; i < specs.Length; i++)
        {
            var id = specs[i].ActionId;
            var found = false;
            for (var j = 0; j < states.Length; j++)
            {
                if (states[j].CanonicalId == id || states[j].ResolvedId == id)
                {
                    found = true;
                    break;
                }
            }
            if (!found)
                return false;
        }
        return true;
    }

    private static int PopulateMobilityRuntimes(
        ReadOnlySpan<JobMobilityAbilitySpec> specs,
        byte playerLevel,
        ReadOnlySpan<ActionStateSnapshot> frameStates,
        IMemApiAction actions,
        Span<JobMobilityActionRuntime> dest)
    {
        var count = 0;
        for (var i = 0; i < specs.Length && count < dest.Length; i++)
        {
            ref readonly var spec = ref specs[i];
            var foundInFrame = false;
            for (var j = 0; j < frameStates.Length; j++)
            {
                ref readonly var st = ref frameStates[j];
                if (st.CanonicalId != spec.ActionId && st.ResolvedId != spec.ActionId)
                    continue;
                foundInFrame = true;
                if (st.Availability != Availability.Available)
                {
                    dest[count++] = new JobMobilityActionRuntime(spec.ActionId, 0, 0, IsUnlocked: false, IsUsable: false, HasSufficientResource: false);
                    break;
                }

                var cdMs = Math.Max(0L, st.CooldownRemainingMs ?? 0L);
                var charges = st.CurrentCharges ?? (st.IsOffCooldown == true || cdMs <= 0L ? (byte)1 : (byte)0);
                dest[count++] = new JobMobilityActionRuntime(
                    spec.ActionId,
                    charges,
                    cdMs,
                    IsUnlocked: st.IsUnlocked ?? true,
                    IsUsable: st.IsUsable ?? true,
                    HasSufficientResource: st.IsResourceSufficient ?? true);
                break;
            }

            if (foundInFrame)
                continue;

            var unlocked = actions.IsUnlocked(spec.ActionId) && actions.IsLevelEnough(spec.ActionId) && playerLevel >= spec.UnlockLevel;
            var rawCharges = actions.CurrentCharges(spec.ActionId);
            var rawCd = actions.GetCooldownMs(spec.ActionId);
            var cdLong = float.IsFinite(rawCd) && rawCd > 0f ? (long)MathF.Ceiling(rawCd) : 0L;
            var effCharges = rawCharges > 0u
                ? (byte)Math.Min(rawCharges, 255u)
                : (actions.IsActionOffCooldown(spec.ActionId) && cdLong <= 0L ? (byte)1 : (byte)0);
            var resourceOk = actions.IsResourceSufficient(spec.ActionId);
            dest[count++] = new JobMobilityActionRuntime(
                spec.ActionId,
                effCharges,
                cdLong,
                IsUnlocked: unlocked,
                IsUsable: unlocked && effCharges > 0,
                HasSufficientResource: resourceOk);
        }
        return count;
    }

    private static int CollectPlayerStatusIds(in CombatFrame frame, Span<uint> dest)
    {
        var count = 0;
        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length && count < dest.Length; i++)
        {
            if (statuses[i].TargetObjectId == playerId)
                dest[count++] = statuses[i].StatusId;
        }
        return count;
    }

    private static JobMobilityEnvironmentState BuildMobilityEnvironment(
        in CombatFrame frame,
        Vector2 playerXZ,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMargin,
        AllyKinematicsTracker? allyKinematics = null)
    {
        var entities = frame.Entities.Span;
        var playerId = frame.Player.ObjectId;
        var hasEnemy = TryGetCurrentAttackableTarget(in frame, out _, out _, out _);
        Span<ulong> probeIds = stackalloc ulong[1];
        Span<Vector2> probePos = stackalloc Vector2[1];
        var hasSafeAlly = CollectSafeAlliesForMobility(in frame, playerXZ, 1.5f, 25f, in domain, activeHazards, nowSec, safetyMargin, allyKinematics, probeIds, probePos) > 0;
        var hasSelfStationAnchor = TryFindOwnedEntityPosition(entities, playerId, JobStationCatalog.LeyLinesAnchorDataId, out _);
        var hasHellsGate = TryFindOwnedEntityPosition(entities, playerId, JobStationCatalog.HellsGateAnchorDataId, out _);
        var hasLotd = false;
        byte kenki = 0;
        if (frame.JobGauge is { } gauge && frame.Player.JobId is { } jobId)
        {
            if (gauge.Kind == JobGaugeKind.Dragoon
                && JobCatalog.TryReadCustomGaugeField(jobId, in gauge, slot: 2, out var lifeActive))
            {
                hasLotd = lifeActive > 0;
            }
            else if (gauge.Kind == JobGaugeKind.Samurai
                && JobCatalog.TryReadCustomGaugeField(jobId, in gauge, slot: 0, out var kenkiVal))
            {
                kenki = (byte)Math.Clamp(kenkiVal, 0, 100);
            }
        }

        return new JobMobilityEnvironmentState(
            HasValidEnemyTarget: hasEnemy,
            HasSafeAllyTarget: hasSafeAlly,
            HasSelfStationAnchor: hasSelfStationAnchor,
            HasHellsGateAnchor: hasHellsGate,
            IsNoMovementActive: frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement,
            HasLifeOfTheDragon: hasLotd,
            SamuraiKenki: kenki,
            CurrentMp: frame.Player.CurrentMp ?? 10_000u,
            PlayerIsMoving: frame.Player.IsMoving == true);
    }

    private static bool TryGetCurrentAttackableTarget(
        in CombatFrame frame,
        out ulong targetId,
        out Vector2 targetPosXZ,
        out float hitboxRadius,
        EncounterMechanicSink? sink = null)
    {
        targetId = 0UL;
        targetPosXZ = Vector2.Zero;
        hitboxRadius = 0f;

        if (sink?.ForbidAllTargets == true
            || frame.CurrentTarget.ObjectId is not (> 0UL and var id)
            || !FrameQuery.TryFindEntity(in frame, id, out var ent)
            || ent.IsHostile != true
            || ent.IsDead == true
            || ent.IsTargetable == false
            || ent.PositionYalms is not { } pos3D)
        {
            return false;
        }

        if (sink is not null)
        {
            foreach (ref readonly var forbidden in sink.ForbiddenTargets)
                if (forbidden.EntityId != 0UL ? forbidden.EntityId == id : forbidden.DataId == ent.DataId)
                    return false;
        }

        targetId = id;
        targetPosXZ = new Vector2(pos3D.X, pos3D.Z);
        hitboxRadius = ent.HitboxRadiusYalms is { } r && float.IsFinite(r) && r >= 0f ? r : 0f;
        return true;
    }

    private static bool TryGetPrimaryTargetPose(
        in CombatFrame frame,
        out Vector2 targetPosXZ,
        out float targetFacingRad,
        out float hitboxRadius)
    {
        targetPosXZ = Vector2.Zero;
        targetFacingRad = 0f;
        hitboxRadius = 0f;

        if (frame.CurrentTarget.ObjectId is not (> 0UL and var id)
            || !FrameQuery.TryFindEntity(in frame, id, out var ent)
            || ent.IsHostile != true
            || ent.IsDead == true
            || ent.PositionYalms is not { } pos3D)
        {
            return false;
        }

        targetPosXZ = new Vector2(pos3D.X, pos3D.Z);
        targetFacingRad = ent.FacingRadians ?? 0f;
        hitboxRadius = ent.HitboxRadiusYalms is { } r && float.IsFinite(r) && r >= 0f ? r : 0f;
        return true;
    }

    private static int CollectSafeAlliesForMobility(
        in CombatFrame frame,
        Vector2 playerXZ,
        float minRangeYalms,
        float maxRangeYalms,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMargin,
        AllyKinematicsTracker? allyKinematics,
        Span<ulong> outIds,
        Span<Vector2> outPositions)
    {
        const float AllyLeadSec = 0.5f;
        const float AllySafeHorizonSec = 4.0f;
        var cap = Math.Min(outIds.Length, outPositions.Length);
        if (cap <= 0)
            return 0;

        var playerId = frame.Player.ObjectId;
        var minRangeSq = minRangeYalms * minRangeYalms;
        var maxRangeSq = maxRangeYalms * maxRangeYalms;
        var party = frame.Party.Span;
        Span<float> scores = stackalloc float[4];
        var count = 0;
        var maxSlots = Math.Min(cap, scores.Length);

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == playerId || m.IsDead == true || m.IsTargetable == false || m.PositionYalms is not { } pos3D)
                continue;

            var rawPos = new Vector2(pos3D.X, pos3D.Z);
            var rawDistSq = Vector2.DistanceSquared(playerXZ, rawPos);
            if (rawDistSq > maxRangeSq)
                continue;

            var predPos = rawPos;
            if (allyKinematics is not null
                && allyKinematics.TryGetKinematics(m.ObjectId, out var kin)
                && kin.HasValidVelocity
                && !kin.IsIncapacitated)
            {
                predPos = rawPos + (kin.Velocity * AllyLeadSec);
            }

            var distSq = Vector2.DistanceSquared(playerXZ, predPos);
            if (distSq < minRangeSq || distSq > maxRangeSq)
                continue;
            if (!domain.ContainsWalkable(predPos, nowSec) || !domain.ContainsWalkable(predPos, nowSec + AllySafeHorizonSec))
                continue;

            var minSdf = WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(
                activeHazards, predPos, nowSec, nowSec + AllySafeHorizonSec, safetyMargin);
            if (minSdf < 0f)
                continue;

            // 以安全裕度为主、轻微偏好更近的安全队友（严禁奖励超远对岸队友），并保留多个候选供 MobilityEdgePlanner 按综合代价择优。
            var score = MathF.Min(minSdf, 6.0f) - (MathF.Sqrt(distSq) * 0.05f);
            var insertAt = count;
            while (insertAt > 0 && score > scores[insertAt - 1])
                insertAt--;

            if (insertAt >= maxSlots)
                continue;

            var end = Math.Min(count, maxSlots - 1);
            for (var s = end; s > insertAt; s--)
            {
                scores[s] = scores[s - 1];
                outIds[s] = outIds[s - 1];
                outPositions[s] = outPositions[s - 1];
            }
            scores[insertAt] = score;
            outIds[insertAt] = m.ObjectId;
            outPositions[insertAt] = predPos;
            if (count < maxSlots)
                count++;
        }

        return count;
    }

    private static bool TryFindOwnedEntityPosition(
        ReadOnlySpan<EntitySnapshot> entities,
        ulong ownerId,
        uint dataId,
        out Vector2 posXZ)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.DataId == dataId && e.OwnerObjectId == ownerId && e.PositionYalms is { } pos)
            {
                posXZ = new Vector2(pos.X, pos.Z);
                return true;
            }
        }

        posXZ = Vector2.Zero;
        return false;
    }

    /// <summary>
    /// 脱离 DutyFlow 时为当前已确认目标同时构造 <see cref="CombatValueField"/> 与兼容 <see cref="GoalSpec"/>（零堆分配）：
    /// 复用 <see cref="MeleePositionalSnapshotChannel"/> 与真北可用状态、读条滑步预算、多槽 <see cref="SpatialValueZoneSet"/> 及精确 <c>DirectionalParries</c> 弧段。
    /// </summary>
    internal static bool TryBuildCombatValueAndGoal(
        in CombatFrame frame,
        bool inCombat,
        bool directionalParryActive,
        bool hasExactParryArc,
        Vector2 parrySourceXZ,
        float parryCenterAngleRad,
        float parryHalfAngleRad,
        bool isCasting,
        float remainingCastSec,
        float moveSpeedYps,
        in SpatialValueZoneSet valueZones,
        float softMarginYalms,
        MeleePositionalSnapshotChannel? positionalChannel,
        IMemApiAction? actions,
        out CombatValueField combatValue,
        out GoalSpec combatGoal,
        out bool targetInAttackRing)
    {
        combatValue = CombatValueField.None;
        combatGoal = GoalSpec.None(softMarginYalms);
        targetInAttackRing = false;

        if (!inCombat
            || frame.Encounter.IsPvp == true
            || frame.Player.IsDead == true
            || frame.Player.PositionYalms is not { } playerPos3D
            || frame.CurrentTarget.ObjectId is not (> 0UL and var targetId)
            || !FrameQuery.TryFindEntity(in frame, targetId, out var target)
            || target.IsHostile != true
            || target.IsDead == true
            || target.IsTargetable == false
            || target.PositionYalms is not { } targetPos3D)
        {
            return false;
        }

        var role = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role);
        var baseAttackRange = JobRangeFacts.AttackRange(role);
        if (baseAttackRange <= 0f)
            return false;

        var targetRadius = target.HitboxRadiusYalms is { } tr && float.IsFinite(tr) && tr >= 0f ? tr : 0f;
        var playerRadius = frame.Player.HitboxRadiusYalms is { } pr && float.IsFinite(pr) && pr >= 0f ? pr : 0f;
        var combinedHitbox = targetRadius + playerRadius;
        var targetXZ = new Vector2(targetPos3D.X, targetPos3D.Z);
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var centerDist = Vector2.Distance(playerXZ, targetXZ);

        if (role is JobRole.MeleeDps or JobRole.Tank)
        {
            var meleeReach = MathF.Max(0.5f, baseAttackRange - 0.15f);
            var maxRange = combinedHitbox + meleeReach;
            var minRange = MathF.Min(maxRange * 0.6f, MathF.Max(0.5f, targetRadius * 0.45f));
            targetInAttackRing = centerDist <= combinedHitbox + meleeReach + 0.02f;

            var targetFacing = target.FacingRadians is { } tf && float.IsFinite(tf) ? tf : 0f;
            var isOmni = target.IsOmnidirectional == true;
            var desiredSide = PositionalSide.Any;
            var trueNorthWeight = 0f;

            if (role == JobRole.MeleeDps && target.FacingRadians is { } facing && float.IsFinite(facing))
            {
                if (directionalParryActive)
                {
                    desiredSide = PositionalSide.Rear;
                }
                else if (!isOmni && !target.IsInvincible)
                {
                    var posByte = ResolveDesiredPositionalByte(in frame, targetId, positionalChannel, out var hasTrueNorthBuff);
                    desiredSide = posByte switch
                    {
                        MeleePositionalAdvisor.Rear => PositionalSide.Rear,
                        MeleePositionalAdvisor.Flank => PositionalSide.Flank,
                        _ => PositionalSide.Any
                    };
                    trueNorthWeight = EvaluateTrueNorthWeight(in frame, hasTrueNorthBuff, actions);
                }

                if (desiredSide != PositionalSide.Any)
                {
                    combatGoal = GoalSpec.CreatePositionalSector(
                        targetXZ,
                        facing,
                        minRange,
                        maxRange,
                        desiredSide,
                        uptimeWeight: 3.0f,
                        positionalWeight: directionalParryActive ? 2.5f : 1.5f) with
                    {
                        SoftMarginYalms = softMarginYalms,
                        EdgeSoftWeight = 0.5f
                    };
                }
            }

            if (combatGoal.Kind == GoalKind.None)
            {
                combatGoal = GoalSpec.CreateMeleeTargetRing(targetXZ, minRange, maxRange, uptimeWeight: 3.0f) with
                {
                    SoftMarginYalms = softMarginYalms,
                    EdgeSoftWeight = 0.5f
                };
            }

            combatValue = CombatValueField.CreateMelee(
                targetXZ,
                combinedHitbox,
                targetFacing,
                desiredSide,
                trueNorthAvailableWeight: trueNorthWeight,
                meleeReachYalms: meleeReach,
                targetIsOmnidirectional: isOmni,
                softMarginYalms: softMarginYalms,
                valueZones: valueZones);
            if (isCasting)
            {
                var slidecastReach = (SlidecastWindowMaxMs / 1000f) * (moveSpeedYps > 0.1f ? moveSpeedYps : NormalMoveSpeedYalmsPerSec);
                combatValue = combatValue with
                {
                    IsCasting = true,
                    RemainingCastSec = MathF.Max(0f, remainingCastSec),
                    SlidecastReachYalms = slidecastReach,
                    CastInterruptPenalty = CombatValueField.DefaultCastInterruptPenalty
                };
            }
            if (hasExactParryArc)
                combatValue = combatValue.WithDirectionalParry(parrySourceXZ, parryCenterAngleRad, parryHalfAngleRad);
            return true;
        }

        var rangedReach = MathF.Max(5.0f, baseAttackRange - 1.0f);
        var rangedMax = combinedHitbox + rangedReach;
        targetInAttackRing = centerDist <= combinedHitbox + baseAttackRange + 0.25f;
        combatGoal = GoalSpec.CreateRangedCircle(targetXZ, rangedMax, uptimeWeight: 2.0f) with
        {
            SoftMarginYalms = softMarginYalms,
            EdgeSoftWeight = 0.5f
        };

        var isCaster = role is JobRole.MagicDps or JobRole.Healer;
        if (isCaster)
        {
            var slidecastReach = isCasting
                ? (SlidecastWindowMaxMs / 1000f) * (moveSpeedYps > 0.1f ? moveSpeedYps : NormalMoveSpeedYalmsPerSec)
                : 0f;
            combatValue = CombatValueField.CreateCaster(
                targetXZ,
                combinedHitbox,
                isCasting,
                remainingCastSec,
                slidecastReach,
                valueZones,
                maxRangeYalms: rangedReach,
                softMarginYalms: softMarginYalms);
        }
        else
        {
            combatValue = CombatValueField.CreateRanged(
                targetXZ,
                combinedHitbox,
                maxRangeYalms: rangedReach,
                softMarginYalms: softMarginYalms,
                valueZones: valueZones);
            if (isCasting)
            {
                var slidecastReach = (SlidecastWindowMaxMs / 1000f) * (moveSpeedYps > 0.1f ? moveSpeedYps : NormalMoveSpeedYalmsPerSec);
                combatValue = combatValue with
                {
                    IsCasting = true,
                    RemainingCastSec = MathF.Max(0f, remainingCastSec),
                    SlidecastReachYalms = slidecastReach,
                    CastInterruptPenalty = CombatValueField.DefaultCastInterruptPenalty
                };
            }
        }

        if (hasExactParryArc)
            combatValue = combatValue.WithDirectionalParry(parrySourceXZ, parryCenterAngleRad, parryHalfAngleRad);
        return true;
    }

    /// <summary>向后兼容默认战斗目标构造入口。</summary>
    internal static bool TryBuildDefaultCombatGoal(
        in CombatFrame frame,
        bool inCombat,
        bool directionalParryActive,
        float softMarginYalms,
        out GoalSpec combatGoal,
        out bool targetInAttackRing)
    {
        var emptyZones = SpatialValueZoneSet.Empty;
        return TryBuildCombatValueAndGoal(
            in frame,
            inCombat,
            directionalParryActive,
            hasExactParryArc: false,
            Vector2.Zero,
            0f,
            0f,
            isCasting: frame.Player.IsCasting == true,
            remainingCastSec: frame.Player.CastRemainingMs is { } rem && rem > 0 ? rem / 1000f : 0f,
            moveSpeedYps: NormalMoveSpeedYalmsPerSec,
            in emptyZones,
            softMarginYalms,
            positionalChannel: null,
            actions: null,
            out _,
            out combatGoal,
            out targetInAttackRing);
    }

    private bool UpdateBossMotionTransient(ulong targetId, Vector2 targetPosXZ, float rawFacingRad, bool targetIsCasting, long nowMs)
    {
        if (_bossMotionTargetId != targetId
            || _lastBossSampleMs == long.MinValue
            || nowMs <= _lastBossSampleMs
            || nowMs - _lastBossSampleMs > 1_000L)
        {
            _bossMotionTargetId = targetId;
            _lastBossPosXZ = targetPosXZ;
            _lastBossObservedFacingRad = float.IsFinite(rawFacingRad) ? rawFacingRad : 0f;
            _lastBossSampleMs = nowMs;
            _lastDiscreteBossTurnMs = long.MinValue;
            _bossMotionTransientUntilMs = long.MinValue;
            return false;
        }

        var dtSec = (nowMs - _lastBossSampleMs) / 1000f;
        if (dtSec > 0.005f)
        {
            var speed = Vector2.Distance(targetPosXZ, _lastBossPosXZ) / dtSec;
            if (speed > BossRelocationSpeedThresholdYps)
                _bossMotionTransientUntilMs = Math.Max(_bossMotionTransientUntilMs, nowMs + BossMotionTransientHoldMs);
        }

        if (!targetIsCasting && float.IsFinite(rawFacingRad) && float.IsFinite(_lastBossObservedFacingRad))
        {
            var turnDiff = MathF.Abs(MechanicsMath.WrapAngleRad(rawFacingRad - _lastBossObservedFacingRad));
            if (turnDiff >= BossFacingJitterThresholdRad)
            {
                if (_lastDiscreteBossTurnMs != long.MinValue && nowMs - _lastDiscreteBossTurnMs <= BossSpinDoubleTurnWindowMs)
                    _bossMotionTransientUntilMs = Math.Max(_bossMotionTransientUntilMs, nowMs + BossMotionTransientHoldMs);
                _lastDiscreteBossTurnMs = nowMs;
            }
        }

        _lastBossPosXZ = targetPosXZ;
        if (float.IsFinite(rawFacingRad))
            _lastBossObservedFacingRad = rawFacingRad;
        _lastBossSampleMs = nowMs;
        return nowMs < _bossMotionTransientUntilMs;
    }

    private static bool IsSideAllowedByMask(byte side, PositionalSectorMask mask) => side switch
    {
        JobActionPositional.Rear => (mask & PositionalSectorMask.Rear) != 0,
        JobActionPositional.Flank => (mask & (PositionalSectorMask.LeftFlank | PositionalSectorMask.RightFlank)) != 0,
        _ => false
    };

    private float StabilizeTargetFacing(ulong targetId, float rawFacingRad, bool targetIsCasting, long nowMs)
    {
        if (!float.IsFinite(rawFacingRad))
            return 0f;

        if (_facingHysteresisTargetId != targetId)
        {
            _facingHysteresisTargetId = targetId;
            _stabilizedTargetFacingRad = rawFacingRad;
            _pendingFacingRad = rawFacingRad;
            _pendingFacingSinceMs = long.MinValue;
            _preferredCornerSign = 0;
            _preferredCornerSignSinceMs = long.MinValue;
            return rawFacingRad;
        }

        var diff = MathF.Abs(MechanicsMath.WrapAngleRad(rawFacingRad - _stabilizedTargetFacingRad));
        if (diff >= BossFacingJitterThresholdRad)
        {
            _stabilizedTargetFacingRad = rawFacingRad;
            _pendingFacingSinceMs = long.MinValue;
            return rawFacingRad;
        }

        if (targetIsCasting || diff <= 1e-3f)
        {
            _pendingFacingSinceMs = long.MinValue;
            return _stabilizedTargetFacingRad;
        }

        if (_pendingFacingSinceMs == long.MinValue
            || MathF.Abs(MechanicsMath.WrapAngleRad(rawFacingRad - _pendingFacingRad)) > 0.08f)
        {
            _pendingFacingRad = rawFacingRad;
            _pendingFacingSinceMs = nowMs;
            return _stabilizedTargetFacingRad;
        }

        if (nowMs - _pendingFacingSinceMs >= BossFacingJitterSustainMs)
        {
            _stabilizedTargetFacingRad = rawFacingRad;
            _pendingFacingSinceMs = long.MinValue;
        }

        return _stabilizedTargetFacingRad;
    }

    internal static MeleePositionalPlan ResolveMeleePositionalPlan(
        in CombatFrame frame,
        ulong targetId,
        IMeleePositionalPlanChannel? planChannel,
        MeleePositionalSnapshotChannel? snapshotChannel,
        out bool hasTrueNorthBuff)
    {
        hasTrueNorthBuff = frame.Player.ObjectId != 0UL
            && FrameQuery.Status(in frame, frame.Player.ObjectId, JobActionPositional.TrueNorthStatusId) is { RemainingMs: null or > 0 };

        if (planChannel is not null)
        {
            var current = planChannel.Current;
            var matchesTarget = current.TargetObjectId == targetId || (current.TargetObjectId == 0UL && current.HasSteps);
            if (matchesTarget && (current.HasSteps || current.TrueNorthBuffActive || current.PublishedAtMs != 0))
            {
                hasTrueNorthBuff |= current.TrueNorthBuffActive;
                return RebaseOrAdvancePlan(in current, in frame);
            }
        }

        var posByte = ResolveDesiredPositionalByte(in frame, targetId, snapshotChannel, out var snapHasTn);
        hasTrueNorthBuff |= snapHasTn;
        var gcdRemMs = (int)Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        var flags = hasTrueNorthBuff ? MeleePositionalPlanFlags.TrueNorthBuffActive : MeleePositionalPlanFlags.None;
        return MeleePositionalPlan.FromSingleSide(
            targetId,
            posByte,
            etaMs: gcdRemMs,
            missedPotency: posByte is JobActionPositional.Rear or JobActionPositional.Flank ? (ushort)60 : (ushort)0,
            publishedAtMs: unchecked((int)frame.Header.SampledAtMs),
            flags: flags);
    }

    private static MeleePositionalPlan RebaseOrAdvancePlan(in MeleePositionalPlan current, in CombatFrame frame)
    {
        if (!current.HasSteps || current.PublishedAtMs == 0)
            return current;

        var ageMs = unchecked((int)frame.Header.SampledAtMs - current.PublishedAtMs);
        if (ageMs <= 0 || ageMs > 10_000)
            return current;

        var gcdRemMs = frame.ExecutionWindow.GcdRemainingMs;
        var gcdDurMs = frame.ExecutionWindow.GcdDurationMs;
        var rebasedStep0 = Math.Max(0, current.Steps[0].EtaMs - ageMs);
        // 忍者 0.5s 结印（GcdDurationMs <= 600）不触发主连击身位计划左移；
        // 1.5s 疾速 GCD（忍术/夜游魂衣/祖灵降临）与 1.94s–3.0s 常规 GCD 按 GCD 时长自适应跳变阈值识别翻周期。
        var isMudraMiniGcd = gcdDurMs is > 0L and <= 600L;
        var minRolledGcdRemMs = gcdDurMs is >= 1_000L and < 1_800L ? 800L : 1_000L;
        var minJumpMs = gcdDurMs is >= 1_000L and < 1_800L ? 600L : 900L;
        var gcdRolledOver = !isMudraMiniGcd
            && gcdRemMs is { } rem
            && rem >= minRolledGcdRemMs
            && rebasedStep0 <= 500
            && rem > rebasedStep0 + minJumpMs;

        var startIdx = gcdRolledOver ? 1 : 0;
        var count = Math.Min((int)current.Count, MeleePositionalPlan.MaxSteps);
        var newCount = Math.Max(0, count - startIdx);
        MeleePositionalStepBuffer8 buf = default;
        for (var i = 0; i < newCount; i++)
        {
            var step = current.Steps[startIdx + i];
            var rebasedEta = Math.Max(0, step.EtaMs - ageMs);
            if (gcdRolledOver && i == 0 && gcdRemMs.HasValue && !step.HasCastBeforeGcd)
                rebasedEta = Math.Max(rebasedEta, (int)Math.Min(int.MaxValue, gcdRemMs.Value));
            buf[i] = step with { EtaMs = rebasedEta };
        }

        return new MeleePositionalPlan
        {
            TargetObjectId = current.TargetObjectId,
            PublishedAtMs = unchecked((int)frame.Header.SampledAtMs),
            Count = (byte)newCount,
            Flags = current.Flags,
            Steps = buf
        };
    }

    internal static void ReadTrueNorthRuntime(
        in CombatFrame frame,
        IMemApiAction? actions,
        out int charges,
        out int nextChargeRemainingMs)
    {
        var states = frame.ActionStates.Span;
        for (var i = 0; i < states.Length; i++)
        {
            ref readonly var st = ref states[i];
            if (st.CanonicalId != JobActionPositional.TrueNorthActionId && st.ResolvedId != JobActionPositional.TrueNorthActionId)
                continue;
            if (st.Availability != Availability.Available || st.IsUnlocked == false)
            {
                charges = 0;
                nextChargeRemainingMs = 0;
                return;
            }

            if (st.CurrentCharges is { } ch)
            {
                charges = Math.Clamp((int)ch, 0, JobActionPositional.TrueNorthMaxCharges);
                var nextMs = st.NextChargeRemainingMs ?? st.CooldownRemainingMs ?? 0L;
                nextChargeRemainingMs = charges >= JobActionPositional.TrueNorthMaxCharges
                    ? 0
                    : (int)Math.Clamp(nextMs, 0L, JobActionPositional.TrueNorthRechargeMs);
                return;
            }

            if (st.IsOffCooldown == true || (st.CooldownRemainingMs ?? 0L) <= 0L)
            {
                charges = 1;
                nextChargeRemainingMs = (int)Math.Clamp(st.NextChargeRemainingMs ?? 0L, 0L, JobActionPositional.TrueNorthRechargeMs);
            }
            else
            {
                charges = 0;
                var nextMs = st.NextChargeRemainingMs ?? st.CooldownRemainingMs ?? 0L;
                nextChargeRemainingMs = (int)Math.Clamp(nextMs, 0L, JobActionPositional.TrueNorthRechargeMs);
            }
            return;
        }

        if (actions is not null
            && actions.IsUnlocked(JobActionPositional.TrueNorthActionId)
            && actions.IsLevelEnough(JobActionPositional.TrueNorthActionId))
        {
            var rawCharges = actions.CurrentCharges(JobActionPositional.TrueNorthActionId);
            var rawNext = actions.GetNextChargeMs(JobActionPositional.TrueNorthActionId);
            var rawCd = float.IsFinite(rawNext) && rawNext > 0f
                ? rawNext
                : actions.GetCooldownMs(JobActionPositional.TrueNorthActionId);
            var cdMs = float.IsFinite(rawCd) && rawCd > 0f ? (int)MathF.Ceiling(rawCd) : 0;
            charges = Math.Clamp((int)rawCharges, 0, JobActionPositional.TrueNorthMaxCharges);
            nextChargeRemainingMs = charges >= JobActionPositional.TrueNorthMaxCharges
                ? 0
                : Math.Clamp(cdMs, 0, JobActionPositional.TrueNorthRechargeMs);
            return;
        }

        charges = 0;
        nextChargeRemainingMs = 0;
    }

    private static bool IsRecentActiveTrueNorth(in CombatFrame frame)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - JobActionPositional.DefaultTrueNorthDebounceMs;
        var found = false;
        ExecutionHistoryEntry latest = default;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var candidate = ref entries[i];
            if (candidate.ActualId != JobActionPositional.TrueNorthActionId || candidate.OccurredAtMs < sinceMs)
                continue;
            if (!found || candidate.Sequence > latest.Sequence)
            {
                latest = candidate;
                found = true;
            }
        }

        return found && latest.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed;
    }

    /// <summary>优先复用当帧同目标的 <see cref="MeleePositionalSnapshotChannel"/>，缺失时回退至 <see cref="MeleePositionalAdvisor"/>。</summary>
    internal static byte ResolveDesiredPositionalByte(
        in CombatFrame frame,
        ulong targetId,
        MeleePositionalSnapshotChannel? channel,
        out bool hasTrueNorthBuff)
    {
        if (channel is not null)
        {
            var snap = channel.Latest;
            if (snap.SampledAtMs == frame.Header.SampledAtMs && snap.TargetObjectId == targetId)
            {
                if (snap.HasTrueNorth)
                {
                    hasTrueNorthBuff = true;
                    return MeleePositionalAdvisor.None;
                }
                if (snap.IsValid)
                {
                    hasTrueNorthBuff = false;
                    return snap.DesiredPositional;
                }
            }
        }

        hasTrueNorthBuff = frame.Player.ObjectId != 0UL
            && FrameQuery.Status(in frame, frame.Player.ObjectId, JobActionPositional.TrueNorthStatusId) is not null;
        if (hasTrueNorthBuff)
            return MeleePositionalAdvisor.None;

        var evalFrame = frame.Encounter.InCombat == true
            ? frame
            : frame with { Encounter = frame.Encounter with { InCombat = true } };
        return MeleePositionalAdvisor.Evaluate(in evalFrame);
    }

    /// <summary>评估真北可用权重 [0..1]（持有真北 Buff=1.0；2 层充能=0.80；1 层充能=0.50；不可用=0）。</summary>
    internal static float EvaluateTrueNorthWeight(in CombatFrame frame, bool hasTrueNorthBuff, IMemApiAction? actions)
    {
        if (hasTrueNorthBuff)
            return 1.0f;

        var states = frame.ActionStates.Span;
        for (var i = 0; i < states.Length; i++)
        {
            ref readonly var st = ref states[i];
            if (st.CanonicalId != JobActionPositional.TrueNorthActionId && st.ResolvedId != JobActionPositional.TrueNorthActionId)
                continue;
            if (st.Availability != Availability.Available || st.IsUnlocked == false)
                return 0f;
            if (st.CurrentCharges is { } ch)
                return ch >= 2 ? 0.80f : (ch == 1 ? 0.50f : 0f);
            return st.IsOffCooldown == true ? 0.50f : 0f;
        }

        if (actions is not null
            && actions.IsUnlocked(JobActionPositional.TrueNorthActionId)
            && actions.IsLevelEnough(JobActionPositional.TrueNorthActionId))
        {
            var charges = actions.CurrentCharges(JobActionPositional.TrueNorthActionId);
            if (charges >= 2u)
                return 0.80f;
            if (charges == 1u)
                return 0.50f;
        }

        return 0f;
    }

    /// <summary>解析当前目标生效的精确 <see cref="EncounterMechanicSink.DirectionalParries"/> 弧段（无显式弧角时回退正面 ±45°）。</summary>
    internal static bool TryResolveDirectionalParryArc(
        in CombatFrame frame,
        ReadOnlySpan<CombatHintSpec> directionalParries,
        bool directionalParryActive,
        out Vector2 sourceXZ,
        out float centerAngleRad,
        out float halfAngleRad)
    {
        sourceXZ = Vector2.Zero;
        centerAngleRad = 0f;
        halfAngleRad = 0f;

        var currentTargetId = frame.CurrentTarget.ObjectId ?? 0UL;
        for (var i = 0; i < directionalParries.Length; i++)
        {
            ref readonly var parry = ref directionalParries[i];
            if (parry.SourceEntityId != 0UL && currentTargetId != 0UL && parry.SourceEntityId != currentTargetId)
                continue;
            if (TryExtractParryArcForHint(in frame, in parry, out sourceXZ, out centerAngleRad, out halfAngleRad))
                return true;
        }

        if (!directionalParryActive)
            return false;

        if (currentTargetId != 0UL
            && FrameQuery.TryFindEntity(in frame, currentTargetId, out var target)
            && target.IsHostile == true
            && target.IsDead != true
            && target.PositionYalms is { } pos3D
            && target.FacingRadians is { } facing
            && float.IsFinite(facing))
        {
            sourceXZ = new Vector2(pos3D.X, pos3D.Z);
            centerAngleRad = facing;
            halfAngleRad = DirectionalParryFrontHalfAngleRad;
            return true;
        }

        return false;
    }

    private static bool TryExtractParryArcForHint(
        in CombatFrame frame,
        in CombatHintSpec parry,
        out Vector2 sourceXZ,
        out float centerAngleRad,
        out float halfAngleRad)
    {
        sourceXZ = Vector2.Zero;
        centerAngleRad = 0f;
        halfAngleRad = 0f;

        var entityId = parry.SourceEntityId != 0UL ? parry.SourceEntityId : (frame.CurrentTarget.ObjectId ?? 0UL);
        if (entityId == 0UL
            || !FrameQuery.TryFindEntity(in frame, entityId, out var entity)
            || entity.IsHostile != true
            || entity.IsDead == true
            || entity.PositionYalms is not { } pos3D)
        {
            return false;
        }

        sourceXZ = new Vector2(pos3D.X, pos3D.Z);
        if (parry.ArcHalfAngleRad > 1e-4f && float.IsFinite(parry.DirectionRad))
        {
            centerAngleRad = parry.DirectionRad;
            halfAngleRad = Math.Clamp(parry.ArcHalfAngleRad, 0.05f, MathF.PI);
            return true;
        }

        if (entity.FacingRadians is { } facing && float.IsFinite(facing))
        {
            centerAngleRad = facing;
            halfAngleRad = DirectionalParryFrontHalfAngleRad;
            return true;
        }

        return false;
    }

    internal static bool IsPointInsideDirectionalArc(
        Vector2 pointXZ,
        Vector2 sourceXZ,
        float centerAngleRad,
        float halfAngleRad)
    {
        var delta = pointXZ - sourceXZ;
        var distSq = delta.LengthSquared();
        if (distSq <= 1e-4f)
            return false;

        var angle = MathF.Atan2(delta.X, delta.Y);
        var diff = MathF.Abs(MechanicsMath.WrapAngleRad(angle - centerAngleRad));
        return diff <= halfAngleRad;
    }

    /// <summary>向后兼容：判断玩家是否站在当前战斗目标正面 ±45° 招架弧段内。</summary>
    internal static bool IsPlayerInTargetFrontArc(in CombatFrame frame, Vector2 playerXZ)
    {
        if (frame.CurrentTarget.ObjectId is not (> 0UL and var targetId)
            || !FrameQuery.TryFindEntity(in frame, targetId, out var target)
            || target.IsHostile != true
            || target.IsDead == true
            || target.PositionYalms is not { } targetPos3D
            || target.FacingRadians is not { } targetFacing
            || !float.IsFinite(targetFacing))
        {
            return false;
        }

        return IsPointInsideDirectionalArc(playerXZ, new Vector2(targetPos3D.X, targetPos3D.Z), targetFacing, DirectionalParryFrontHalfAngleRad);
    }

    /// <summary>构造凝视禁止朝向弧段集合（零堆分配）。</summary>
    internal static int BuildGazeForbiddenArcs(
        ReadOnlySpan<KinematicsSpec> gazes,
        Vector2 playerXZ,
        Span<ForbiddenFacingArc> dest)
    {
        var count = 0;
        for (var i = 0; i < gazes.Length && count < dest.Length; i++)
        {
            ref readonly var gaze = ref gazes[i];
            var toOrigin = gaze.OriginXZ - playerXZ;
            var angleToOrigin = toOrigin.LengthSquared() > 1e-6f
                ? MathF.Atan2(toOrigin.X, toOrigin.Y)
                : (float.IsFinite(gaze.DirectionRad) ? gaze.DirectionRad : 0f);
            var invertLookAt = gaze.ExtraParam != 0;
            var centerAngle = invertLookAt
                ? MechanicsMath.WrapAngleRad(angleToOrigin + MathF.PI)
                : MechanicsMath.WrapAngleRad(angleToOrigin);
            var halfAngle = invertLookAt
                ? InvertGazeForbiddenHalfAngleRad
                : DefaultGazeForbiddenHalfAngleRad;
            dest[count++] = new ForbiddenFacingArc
            {
                CenterAngleRad = centerAngle,
                HalfAngleRad = halfAngle,
                ActivateAtSec = gaze.EndSec,
                ExpireAtSec = gaze.EndSec + 0.25f,
                IsReturnStun = false
            };
        }

        return count;
    }

    /// <summary>评估多阶段组合槽位并输出主目标与后续阶段前瞻锚点（零堆分配）。</summary>
    internal bool EvaluateSlotsForSpecs(
        ReadOnlySpan<SlotAssignmentSpec> specs,
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        AllyKinematicsTracker allyKinematics,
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
        out int nextStageSlotCount)
    {
        slotGoal = GoalSpec.None();
        slotGoalMandatory = false;
        slotGoalDeadlineSec = float.PositiveInfinity;
        nextStageSlotCount = 0;
        if (specs.IsEmpty)
        {
            _slotDebugCount = 0;
            return false;
        }

        var memberCount = FillSlotMembers(
            in frame,
            in partyRoster,
            allyKinematics,
            playerXZ,
            selfIsCasting,
            selfHasActiveStationAnchor,
            selfStationCenterXZ,
            selfStationRadiusYalms,
            _slotMembers);
        var strategyRuntime = _encounterHost.ActiveStrategyRuntime;
        var specCount = Math.Min(specs.Length, _slotDebugEntries.Length);
        Span<int> sortedOrder = stackalloc int[specCount];
        for (var i = 0; i < specCount; i++)
            sortedOrder[i] = i;

        for (var i = 1; i < specCount; i++)
        {
            var keyIdx = sortedOrder[i];
            ref readonly var keyRule = ref specs[keyIdx];
            var keyResolve = keyRule.ResolveAtSec > 0f && float.IsFinite(keyRule.ResolveAtSec)
                ? keyRule.ResolveAtSec
                : float.PositiveInfinity;
            var j = i - 1;
            while (j >= 0)
            {
                ref readonly var prevRule = ref specs[sortedOrder[j]];
                var prevResolve = prevRule.ResolveAtSec > 0f && float.IsFinite(prevRule.ResolveAtSec)
                    ? prevRule.ResolveAtSec
                    : float.PositiveInfinity;
                if (prevResolve < keyResolve || (prevResolve == keyResolve && prevRule.StageIndex <= keyRule.StageIndex))
                    break;
                sortedOrder[j + 1] = sortedOrder[j];
                j--;
            }
            sortedOrder[j + 1] = keyIdx;
        }

        var hasSlotGoal = false;
        var written = 0;
        var nextCap = Math.Min(nextStageAnchors.Length, nextStageDeadlines.Length);
        for (var ord = 0; ord < specCount && written < _slotDebugEntries.Length; ord++)
        {
            ref readonly var rule = ref specs[sortedOrder[ord]];
            var sr = _slotSolver.Solve(in rule, strategyRuntime, _slotMembers.AsSpan(0, memberCount), nowSec);
            _slotSolver.TryGetStageDebugState(sr.StageIndex, nowSec, out _, out _, out _, out _, out _, out var tabuMask);
            _slotDebugEntries[written++] = new SlotDebugEntry(
                sr.StageIndex,
                rule.RuleId,
                sr.SelfSlotIndex,
                sr.StandardSelfSlotIndex,
                sr.GatePhase,
                sr.RebindReason,
                sr.IsSelfLocked,
                sr.TotalSelfRebinds,
                tabuMask,
                sr.SelfAnchorXZ);

            if ((uint)sr.SelfSlotIndex < rule.SlotCount)
            {
                var resolveAt = rule.ResolveAtSec > 0f && float.IsFinite(rule.ResolveAtSec)
                    ? rule.ResolveAtSec
                    : float.PositiveInfinity;

                if (!hasSlotGoal)
                {
                    var assignedSlot = rule.Slots[sr.SelfSlotIndex];
                    var isVital = assignedSlot.IsVitalSlot;
                    var deadband = MathF.Max(0.35f, assignedSlot.CoreRadiusYalms);
                    var weight = sr.IsSelfLocked ? 6.0f : (isVital ? 4.0f : 2.5f);
                    slotGoal = GoalSpec.CreatePointAnchor(sr.SelfAnchorXZ, deadband, anchorWeight: weight, requiresExactOccupancy: isVital) with
                    {
                        DeadlineSec = float.IsFinite(resolveAt) ? resolveAt : 0f
                    };
                    slotGoalMandatory = isVital;
                    slotGoalDeadlineSec = resolveAt;
                    hasSlotGoal = true;
                }
                else if (float.IsFinite(resolveAt) && resolveAt > nowSec && nextStageSlotCount < nextCap)
                {
                    var insertIdx = nextStageSlotCount;
                    while (insertIdx > 0 && nextStageDeadlines[insertIdx - 1] > resolveAt)
                    {
                        nextStageAnchors[insertIdx] = nextStageAnchors[insertIdx - 1];
                        nextStageDeadlines[insertIdx] = nextStageDeadlines[insertIdx - 1];
                        insertIdx--;
                    }
                    nextStageAnchors[insertIdx] = sr.SelfAnchorXZ;
                    nextStageDeadlines[insertIdx] = resolveAt;
                    nextStageSlotCount++;
                }
            }

            if (sr.RebindReason == SlotRebindReason.InitialAssignment)
            {
                CombatLog.TrustSlotAssign(
                    rule.RuleId.ToString(),
                    sr.SelfSlotIndex,
                    partyRoster.SelfPosition != PartyPosition.None
                        ? partyRoster.SelfPosition.ToString()
                        : frame.Player.PartyPosition.ToString(),
                    rule.AllowedPartyMask.Bits,
                    sr.RebindReason.ToString(),
                    src: nameof(MechanicsCoordinator));
            }
            else if (sr.DidRebindSelf)
            {
                CombatLog.TrustSlotRebind(
                    rule.RuleId.ToString(),
                    sr.StandardSelfSlotIndex,
                    sr.SelfSlotIndex,
                    sr.RebindReason.ToString(),
                    partyRoster.SelfPosition != PartyPosition.None
                        ? partyRoster.SelfPosition.ToString()
                        : frame.Player.PartyPosition.ToString(),
                    src: nameof(MechanicsCoordinator));
            }
        }

        _slotDebugCount = written;
        return hasSlotGoal;
    }

    internal static int FillSlotMembers(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        AllyKinematicsTracker allyKinematics,
        Vector2 playerXZ,
        bool selfIsCasting,
        bool selfHasActiveStationAnchor,
        Vector2 selfStationCenterXZ,
        float selfStationRadiusYalms,
        Span<SlotMemberState> dest)
    {
        var count = 0;
        var selfSlotIndex = EncounterPerceptionPipeline.ResolveLocalPlayerPartySlot(in frame);
        if (count < dest.Length)
        {
            var selfPos = partyRoster.SelfPosition != PartyPosition.None
                ? partyRoster.SelfPosition
                : frame.Player.PartyPosition;
            dest[count++] = new SlotMemberState
            {
                EntityId = frame.Player.ObjectId,
                PartySlotIndex = selfSlotIndex,
                PartyPosition = selfPos,
                Role = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role),
                PositionXZ = playerXZ,
                IsAlive = frame.Player.IsDead != true,
                MoveSpeedYalmsPerSec = NormalMoveSpeedYalmsPerSec,
                IsSelf = true,
                IsCasting = selfIsCasting,
                HasActiveStationAnchor = selfHasActiveStationAnchor,
                ActiveStationCenterXZ = selfStationCenterXZ,
                ActiveStationRadiusYalms = selfStationRadiusYalms
            };
        }

        var party = frame.Party.Span;
        var partySlot = 0;
        for (var i = 0; i < party.Length && count < dest.Length; i++)
        {
            ref readonly var p = ref party[i];
            if (p.ObjectId == 0UL)
                continue;

            var memberSlot = partySlot++;
            if (p.ObjectId == frame.Player.ObjectId)
                continue;
            var pos = p.PositionYalms is { } pp ? new Vector2(pp.X, pp.Z) : Vector2.Zero;
            var partyPos = partyRoster.GetPosition(p.ObjectId);
            if (partyPos == PartyPosition.None)
                partyPos = p.ResolvedPartyPosition;
            var vel = Vector2.Zero;
            if (allyKinematics.TryGetKinematics(p.ObjectId, out var kin) && kin.HasValidVelocity && !kin.IsIncapacitated)
                vel = kin.Velocity;
            dest[count++] = new SlotMemberState
            {
                EntityId = p.ObjectId,
                PartySlotIndex = memberSlot < 8 ? memberSlot : count - 1,
                PartyPosition = partyPos,
                Role = p.Role ?? PartyPositionResolver.InferRole(p.JobId, p.Role),
                PositionXZ = pos,
                VelocityXZ = vel,
                IsAlive = p.IsDead != true,
                MoveSpeedYalmsPerSec = NormalMoveSpeedYalmsPerSec,
                IsSelf = false,
                IsCasting = p.IsCasting == true
            };
        }

        return count;
    }

    /// <summary>向后兼容动态安全余量收敛估算辅助方法（零堆分配）。</summary>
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
        bool targetInAttackRing)
    {
        var configured = float.IsFinite(configuredExtraYalms) ? MathF.Max(0f, configuredExtraYalms) : 0f;
        if (configured <= 1e-3f || activeHazards.IsEmpty)
            return configured;

        var hardMargin = float.IsFinite(hardMarginYalms) ? MathF.Max(0.10f, hardMarginYalms) : 0.25f;
        var playerMinSdf = EvaluateMinHazardSdfAtTime(activeHazards, playerXZ, nowSec);

        if (goal.Kind is GoalKind.MeleeTargetRing or GoalKind.PositionalSector)
        {
            var ringR = MathF.Max(goal.MinRangeYalms, goal.MaxRangeYalms - 0.15f);
            var bestRingSdf = float.NegativeInfinity;
            var bestPositionalSdf = float.NegativeInfinity;
            var hasPositionalTarget = goal.Kind == GoalKind.PositionalSector && goal.DesiredPositional != PositionalSide.Any;

            for (var i = 0; i < 8; i++)
            {
                var angle = i * (MathF.PI * 0.25f);
                var pt = goal.TargetPosition + (new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * ringR);
                var sdf = EvaluateMinHazardSdfAtTime(activeHazards, pt, nowSec);
                if (sdf > bestRingSdf)
                    bestRingSdf = sdf;
                if (hasPositionalTarget && goal.ComputePositionalPenalty(pt) <= 0.05f && sdf > bestPositionalSdf)
                    bestPositionalSdf = sdf;
            }

            if (bestRingSdf < hardMargin)
                return 0f;

            var effectiveSdf = hasPositionalTarget && bestPositionalSdf >= hardMargin
                ? MathF.Min(bestRingSdf, bestPositionalSdf)
                : bestRingSdf;
            var ringPreservingExtra = Math.Clamp(effectiveSdf - hardMargin - 0.10f, 0f, configured);

            if (targetInAttackRing && playerMinSdf < hardMargin + configured)
            {
                var distToTarget = Vector2.Distance(playerXZ, goal.TargetPosition);
                var radialHeadroom = MathF.Max(0f, goal.MaxRangeYalms - distToTarget - 0.15f);
                return MathF.Min(ringPreservingExtra, radialHeadroom);
            }

            return ringPreservingExtra;
        }

        if (goal.Kind == GoalKind.RangedCircle && targetInAttackRing)
        {
            if (isTurretMode)
            {
                if (isCasting || hasActiveStationAnchor || playerMinSdf < hardMargin + configured)
                    return 0f;

                var distToTarget = Vector2.Distance(playerXZ, goal.TargetPosition);
                var radialHeadroom = MathF.Max(0f, goal.MaxRangeYalms - distToTarget - 0.25f);
                return Math.Clamp(radialHeadroom, 0f, configured);
            }

            var rangedDist = Vector2.Distance(playerXZ, goal.TargetPosition);
            if (rangedDist + configured > goal.MaxRangeYalms)
                return Math.Clamp(goal.MaxRangeYalms - rangedDist - 0.15f, 0f, configured);
        }

        return configured;
    }

    private TraversalStateSnapshot BuildTraversalStateSnapshot(
        in CombatFrame frame,
        Vector3 playerPos3D,
        float nowSec,
        ReadOnlySpan<TraversalStateBinding> stateBindings,
        ReadOnlySpan<PlatformIslandSpec> platformIslands)
    {
        var snapshot = TraversalStateSnapshot.Default;
        snapshot.ElevationY = playerPos3D.Y;

        var playerId = frame.Player.ObjectId;
        if (playerId != 0UL && !stateBindings.IsEmpty)
        {
            var statuses = frame.Statuses.Span;
            var activeMask = TraversalStateMask.None;
            for (var i = 0; i < statuses.Length; i++)
            {
                ref readonly var st = ref statuses[i];
                if (st.TargetObjectId != playerId)
                    continue;

                for (var b = 0; b < stateBindings.Length; b++)
                {
                    if (stateBindings[b].StatusId != st.StatusId)
                        continue;

                    var mask = stateBindings[b].State;
                    activeMask |= mask;
                    var absExpiry = st.RemainingMs is { } remMs && remMs > 0L
                        ? nowSec + (remMs / 1000f)
                        : 0f;
                    var bits = (byte)mask;
                    for (var bit = 0; bit < 8; bit++)
                    {
                        if ((bits & (1 << bit)) != 0)
                        {
                            var existing = snapshot.GetStateExpirySec(bit);
                            if (existing <= 0f || absExpiry <= 0f || absExpiry > existing)
                                snapshot.SetStateExpirySec(bit, absExpiry);
                        }
                    }
                }
            }

            snapshot.ActiveMask = activeMask;
        }

        if (!platformIslands.IsEmpty)
        {
            var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
            var matchedIsland = TraversalStateSnapshot.AnyIsland;
            var bestElevationDiff = float.PositiveInfinity;
            for (var i = 0; i < platformIslands.Length; i++)
            {
                ref readonly var island = ref platformIslands[i];
                var dy = MathF.Abs(playerPos3D.Y - island.ElevationY);
                if (dy > island.EffectiveElevationToleranceY)
                    continue;

                var bounds = island.Bounds.ToArenaBounds();
                if (!bounds.IsUnbounded && !bounds.ContainsPlayer(playerXZ))
                    continue;

                if (dy < bestElevationDiff)
                {
                    bestElevationDiff = dy;
                    matchedIsland = island.IslandId;
                }
            }

            snapshot.CurrentIslandId = matchedIsland;
        }

        var locoFlags = _auras?.ReadLocomotionFlags() ?? PlayerLocomotionFlags.None;
        var flagAirborne = locoFlags.HasSpecialJumping() || (locoFlags & PlayerLocomotionFlags.IsBetweenAreas) != 0;
        var arbiterLocked = _movementArbiter?.IsInTransitLockout == true;
        snapshot.IsAirborneOrLocked = flagAirborne || arbiterLocked;
        snapshot.AirborneLockRemainingSec = arbiterLocked
            ? _movementArbiter!.TransitLockoutRemainingSec
            : (flagAirborne ? 0.40f : 0f);

        if (_actions is not null)
        {
            Span<DutyActionSlotSnapshot> dutySlots = stackalloc DutyActionSlotSnapshot[2];
            var count = _actions.ReadDutyActions(dutySlots);
            if (count > 0)
                snapshot.DutyAction0 = ToDutyActionSlotState(in dutySlots[0]);
            if (count > 1)
                snapshot.DutyAction1 = ToDutyActionSlotState(in dutySlots[1]);
        }

        return snapshot;
    }

    private static DutyActionSlotState ToDutyActionSlotState(in DutyActionSlotSnapshot raw) => new()
    {
        ActionId = raw.ActionId,
        AdjustedActionId = raw.AdjustedActionId,
        IsActive = raw.IsActive,
        CurrentCharges = raw.CurrentCharges,
        MaxCharges = raw.MaxCharges,
        CooldownRemainingSec = raw.CooldownRemainingMs > 0f && float.IsFinite(raw.CooldownRemainingMs)
            ? raw.CooldownRemainingMs / 1000f
            : 0f,
        CastTimeSec = raw.CastTimeMs > 0f && float.IsFinite(raw.CastTimeMs)
            ? raw.CastTimeMs / 1000f
            : 0f,
        IsGcd = raw.IsGcd,
        IsTargetArea = raw.IsTargetArea,
        RangeYalms = raw.RangeYalms
    };

    private static bool TryResolvePreLockForcedMarchFacing(
        ReadOnlySpan<KinematicsSpec> forcedMarches,
        int localPlayerSlot,
        float nowSec,
        in LatencyBudgetModel budget,
        out float lockedFacingRad)
    {
        lockedFacingRad = 0f;
        var preLockSec = budget.ComputeFacingPreLockSec(isReturnStun: false);
        var earliestEnd = float.PositiveInfinity;
        var found = false;
        for (var i = 0; i < forcedMarches.Length; i++)
        {
            ref readonly var fm = ref forcedMarches[i];
            if (!float.IsFinite(fm.DirectionRad))
                continue;
            if (!fm.TargetPartyMask.IsEmpty && !fm.TargetPartyMask.Has(localPlayerSlot))
                continue;

            var untimed = fm.EndSec <= 0f || !float.IsFinite(fm.EndSec);
            if (!untimed && (nowSec < fm.EndSec - preLockSec || nowSec > fm.EndSec + 0.25f))
                continue;

            var sortKey = untimed ? nowSec : fm.EndSec;
            if (!found || sortKey < earliestEnd)
            {
                found = true;
                earliestEnd = sortKey;
                lockedFacingRad = fm.DirectionRad;
            }
        }

        return found;
    }

    private static bool TryResolvePreLockTemporalAnchorFacing(
        ReadOnlySpan<TemporalAnchorSpec> anchors,
        float nowSec,
        in LatencyBudgetModel budget,
        out float lockedFacingRad)
    {
        lockedFacingRad = 0f;
        var preLockSec = budget.ComputeFacingPreLockSec(isReturnStun: true);
        var earliestDeadline = float.PositiveInfinity;
        var found = false;
        for (var i = 0; i < anchors.Length; i++)
        {
            ref readonly var anchor = ref anchors[i];
            if (!anchor.HasFacingLock || !float.IsFinite(anchor.LockFacingRad))
                continue;

            var deadline = anchor.FreezeBeforeSec > 0f && float.IsFinite(anchor.FreezeBeforeSec)
                ? anchor.FreezeBeforeSec
                : anchor.ReturnAtSec;
            var untimed = deadline <= 0f || !float.IsFinite(deadline);
            if (!untimed && (nowSec < deadline - preLockSec || nowSec > deadline + 0.25f))
                continue;

            var sortKey = untimed ? nowSec : deadline;
            if (!found || sortKey < earliestDeadline)
            {
                found = true;
                earliestDeadline = sortKey;
                lockedFacingRad = anchor.LockFacingRad;
            }
        }

        return found;
    }

    private static bool HasAnyAttackableHostile(ReadOnlySpan<EntitySnapshot> entities)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.IsHostile == true && e.IsTargetable == true && e.IsDead == false)
                return true;
        }

        return false;
    }

    internal static bool IsPointInsideAnyHazard(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float nowSec,
        float margin,
        float horizonSec = 0f,
        float snapshotCushionSec = 0f)
    {
        var toSec = nowSec + MathF.Max(0f, horizonSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                continue;

            if (horizonSec > 0f)
            {
                if (h.StartSec - snapshotCushionSec > toSec)
                    continue;
                var winStart = MathF.Max(nowSec, h.StartSec);
                var winEnd = MathF.Min(toSec, h.EndSec);
                if (h.IsMovingOrRotating && winEnd > winStart + 1e-4f)
                {
                    var dt = winEnd - winStart;
                    var steps = Math.Clamp((int)MathF.Ceiling(dt * 4f), 4, 16);
                    for (var s = 0; s <= steps; s++)
                    {
                        var t = winStart + (dt * (s / (float)steps));
                        var sdf = h.SignedDistanceAt(pointXZ, t);
                        if (float.IsNaN(sdf) || sdf < margin)
                            return true;
                    }
                    continue;
                }

                var evalSec = MathF.Max(nowSec, MathF.Min(h.StartSec, toSec));
                if (h.SignedDistanceAt(pointXZ, evalSec) < margin)
                    return true;
            }
            else if (h.SignedDistanceAt(pointXZ, nowSec) < margin)
            {
                return true;
            }
        }

        return false;
    }

    internal static float EvaluateMinHazardSdfAtTime(ReadOnlySpan<HazardPrimitive> hazards, Vector2 pointXZ, float nowSec)
    {
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                continue;
            var sdf = h.SignedDistanceAt(pointXZ, nowSec);
            if (sdf < minSdf)
                minSdf = sdf;
        }

        return minSdf;
    }
}
