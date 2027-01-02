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
    /// <summary>规划器产出的防击退施放时间窗（仅 Plan A 激活时有效，否则为默认值）。</summary>
    public AntiKnockbackWindow AntiKnockbackWindow { get; init; }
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
    /// <summary>是否命中冰面滑行（ThinIce）面向锁向。</summary>
    public bool ThinIceLocked { get; init; }
    /// <summary>冰面滑行预计落点坐标 XZ（仅 <see cref="ThinIceLocked"/> 为 true 时有效）。</summary>
    public Vector2 ThinIceLandingXZ { get; init; }
    /// <summary>当前帧是否存在激活的错乱指路/旋转指针（Misdirection/Spinning）。</summary>
    public bool MisdirectionActive { get; init; }
    /// <summary>当前错乱指路是否为高速旋转指针（Spinning）。</summary>
    public bool MisdirectionIsSpinning { get; init; }
    /// <summary>当前错乱指路指针方向（弧度）。</summary>
    public float MisdirectionPointerAngleRad { get; init; }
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
    /// <summary>本帧是否处于近战回归内收迟滞锁存态。</summary>
    public bool MeleeApproachTuckActive { get; init; }
    /// <summary>当前是否复用到了有效的 ACR 位移租约。</summary>
    public bool HasActiveMobilityLease { get; init; }
    /// <summary>本帧生效的 ACR 位移租约。</summary>
    public MobilityLease ActiveMobilityLease { get; init; }
    /// <summary>当前帧是否因战斗超距触发主动步行贴近攻击环（无活跃机制威胁与硬约束，归属机制避险模块）。</summary>
    public bool IsCombatRangeApproach { get; init; }
    /// <summary>当前帧是否因阶段编排软漂移开启求解价值场（无活跃机制威胁与硬约束）。</summary>
    public bool IsSoftChoreographyDrift { get; init; }
    internal bool AllowDungeonExitIdle { get; init; }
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
    /// <summary>当前帧近战身位执行协调状态机终态。</summary>
    public PositionalExecutionState PositionalExecutionState { get; init; }
    /// <summary>当前帧虽尚未进入 1.4s 步行触发窗，但到点后将由机制步行安全到位（供世界提示保留 HoldMechanicsWillArrive）。</summary>
    public bool MechanicsWillWalkWhenDue { get; init; }
    /// <summary>最近一帧有效方向约束快照（候选预检与正式提交门同源共享）；无来源时为 null。</summary>
    public FacingConstraintSnapshot? FacingGate { get; init; }
    /// <summary>本帧是否存在来自 v3 纯前瞻的只读下一发读条预告（非受理承诺、不证明已停稳）。</summary>
    public bool HasOutlookCastPreview { get; init; }
    /// <summary>本帧生效的只读下一发读条预告值（仅 <see cref="HasOutlookCastPreview"/> 为真时有效）。</summary>
    public OutlookCastPreview OutlookCastPreview { get; init; }
    /// <summary>当前帧由目标构造器一次计算并发布的微观意图分类。</summary>
    public MicroIntentKind IntentKind { get; init; }
    /// <summary>单次扫描主目标与硬约束得到的紧精确占点到达容差（yalms）；无更紧要求时为 0。</summary>
    public float EffectiveArrivalToleranceYalms { get; init; }
}

/// <summary>
/// 选敌后战斗目标与约束构造器（单线程、热路径零堆分配）：
/// 在 <c>ApplyTargetSelection</c> 之后读取当帧已确认目标，复用 <see cref="MeleePositionalSnapshotChannel"/> 与真北可用状态、
/// <see cref="ICasterMoveCommitmentChannel"/>、有益地面锚点（黑魔纹/庇护所等）与精确 <c>DirectionalParries</c> 弧段，
/// 统一构造 <see cref="HardConstraintBuffer"/>、<see cref="CombatValueField"/>、<see cref="KnockbackArbitrator"/> 仲裁方案
/// 与 1:1 零分配 <see cref="MobilityOptionBuffer"/>。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    private const float DirectionalParryFrontHalfAngleRad = MathF.PI * 0.25f;
    private const float NormalMoveSpeedYalmsPerSec = 6.0f;
    private const float SprintMoveSpeedYalmsPerSec = 7.8f;
    private const long SlidecastWindowMaxMs = 450L;
    private const float DefaultGazeForbiddenHalfAngleRad = MathF.PI * 0.40f;
    private const float TightGazeForbiddenHalfAngleRad = MathF.PI * 0.30f;
    private const float MinimalGazeForbiddenHalfAngleRad = MathF.PI * 0.26f;
    private const float InvertGazeForbiddenHalfAngleRad = MathF.PI * 0.80f;
    private const float FacingPreLockToleranceRad = 0.15f;
    private const uint DirectionalParryConstraintIdBase = 0x4450_0000u;
    private const uint GazeConstraintIdBase = 0x475A_0000u;
    private const float BossFacingJitterThresholdRad = 0.2617994f;
    private const long BossFacingJitterSustainMs = 150L;
    private const long CornerSwitchDwellMs = 700L;
    private const float BossRelocationSpeedThresholdYps = 2.0f;
    private const long BossSpinDoubleTurnWindowMs = 300L;
    private const long BossMotionTransientHoldMs = 350L;
    /// <summary>向场中间软靠拢前要求验证安全的未来前瞻时间窗（秒）。</summary>
    internal const float CenterDriftSafeWindowHorizonSec = 6.0f;
    private const float CenterDriftEdgeTriggerDistanceYalms = 3.5f;
    private const int CenterDriftMinSafeDwellMs = 6_000;

    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly MeleePositionalSnapshotChannel? _positionalChannel;
    private readonly IMeleePositionalPlanChannel? _positionalPlanChannel;
    private readonly ITimelinePositionalGuidanceChannel? _positionalGuidance;
    private readonly ITimelineTurretGuidanceChannel? _turretGuidance;
    private readonly ICasterMoveCommitmentChannel? _moveCommitment;
    private IOutlookCastPreviewChannel? _outlookPreview;
    private bool _outlookPreviewResolved;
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
    private readonly PositionalExecutionCoordinator _positionalCoordinator = new();
    private readonly HazardPrimitive[] _mergedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _concurrentKbHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    // 尾部保留给尚未确认免疫的击退，仅供位移技复核，不增加步行求解器的危险容量。
    private readonly HazardPrimitive[] _resolvedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards + EncounterMechanicSink.MaxKnockbacks];
    private readonly HazardPrimitive[] _mergedFutureHazardsScratch = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
    private readonly CooperativeHazardVisual[] _coopVisuals = new CooperativeHazardVisual[SolverWorkspace.MaxHazards];
    private readonly SlotMemberState[] _slotMembers = new SlotMemberState[CombinatorialSlotSolver.MaxSize];
    private readonly SlotDebugEntry[] _slotDebugEntries = new SlotDebugEntry[CombinatorialSlotSolver.MaxStages];
    private readonly Vector2[] _nextStageSlotAnchors = new Vector2[TacticalInputSlot.MaxNextStageSlots];
    private readonly float[] _nextStageSlotDeadlines = new float[TacticalInputSlot.MaxNextStageSlots];
    private readonly ForbiddenFacingArc[] _forbiddenArcs = new ForbiddenFacingArc[EncounterMechanicSink.MaxGazes + EncounterMechanicSink.MaxForbiddenFacingArcs];
    private readonly FacingConstraintSnapshot _facingGate = new();

    private int _mergedHazardCount;
    private int _resolvedHazardCount;
    private int _pendingAntiKnockbackCount;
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
    private long _lastManualOverrideMs = long.MinValue;
    private MeleeApproachTuckState _meleeApproachTuck;
    /// <summary>最近一帧从纯前瞻预告读取的只读下一发读条（非承诺）；无预告时为 default。</summary>
    public OutlookCastPreview LastOutlookCastPreview { get; private set; }
    /// <summary>最近一帧是否存在有效纯前瞻只读下一发读条预告。</summary>
    public bool LastHasOutlookCastPreview { get; private set; }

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

    internal void SetOutlookPreviewChannelForTest(IOutlookCastPreviewChannel? channel)
    {
        _outlookPreview = channel;
        _outlookPreviewResolved = true;
    }

    private IOutlookCastPreviewChannel? ResolveOutlookPreviewChannel()
    {
        if (!_outlookPreviewResolved)
        {
            _outlookPreviewResolved = true;
            _outlookPreview = _services?.GetService(typeof(IOutlookCastPreviewChannel)) as IOutlookCastPreviewChannel;
        }
        return _outlookPreview;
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

    /// <summary>最近一帧经 SRD 协同展开后的活跃威胁切片（零堆分配）。</summary>
    public ReadOnlySpan<HazardPrimitive> ResolvedHazards => _resolvedHazards.AsSpan(0, _resolvedHazardCount);

    /// <summary>位移不可撤回，防击退只有已确认覆盖结算时才能放过出界落点。</summary>
    public ReadOnlySpan<HazardPrimitive> MobilityProbeHazards =>
        _resolvedHazards.AsSpan(0, _resolvedHazardCount + _pendingAntiKnockbackCount);

    /// <summary>最近一帧后续阶段槽位前瞻锚点切片。</summary>
    public ReadOnlySpan<Vector2> NextStageSlotAnchors => _nextStageSlotAnchors.AsSpan(0, _nextStageSlotCount);

    /// <summary>最近一帧后续阶段槽位前瞻截止时刻切片。</summary>
    public ReadOnlySpan<float> NextStageSlotDeadlines => _nextStageSlotDeadlines.AsSpan(0, _nextStageSlotCount);

    /// <summary>最近一帧活跃凝视与禁止朝向弧段切片。</summary>
    public ReadOnlySpan<ForbiddenFacingArc> ForbiddenArcs => _forbiddenArcs.AsSpan(0, _forbiddenArcCount);
    /// <summary>最近一帧有效方向约束快照（含原因、时窗与去重观测）；停用后为不可用快照。</summary>
    public FacingConstraintSnapshot LastFacingGate => _facingGate;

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

    /// <summary>最近一帧近战身位执行协调状态机终态。</summary>
    public PositionalExecutionState LastPositionalExecutionState { get; private set; } = PositionalExecutionState.Idle;

    /// <summary>最近一帧本地玩家是否处于移动即打断的引导/定身态（供运动仲裁抑制非紧急微步）。</summary>
    public bool LastChannelFreezeActive { get; private set; }

    /// <summary>复制活跃合并危险及诊断元数据。</summary>
    public int CopyActiveHazards(Span<RadarHazardItem> destination, float sampledSec)
    {
        var n = Math.Min(_mergedHazardCount, destination.Length);
        for (var i = 0; i < n; i++)
        {
            ref readonly var h = ref _mergedHazards[i];
            destination[i] = new RadarHazardItem(h, MathF.Max(0f, h.EndSec - sampledSec), h.ActionId, h.Id, h.SourceKind);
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
        _positionalCoordinator.Reset();
        _mergedHazardCount = 0;
        _resolvedHazardCount = 0;
        _pendingAntiKnockbackCount = 0;
        _slotDebugCount = 0;
        _nextStageSlotCount = 0;
        _forbiddenArcCount = 0;
        _facingGate.Clear();
        LastHardConstraints = HardConstraintBuffer.Empty;
        LastCombatValueField = CombatValueField.None;
        LastMobilityOptions = MobilityOptionBuffer.Empty;
        LastKnockbackPlan = default;
        LastEffectiveGoal = GoalSpec.None();
        LastAntiKnockbackPlan = AntiKnockbackPlanMode.None;
        LastChoreographyEvaluation = default;
        LastMeleePositionalFeedback = MeleePositionalFeedback.None;
        LastPositionalExecutionState = PositionalExecutionState.Idle;
        LastChannelFreezeActive = false;
        _schedulerHintsSampledAtMs = long.MinValue;
        _hasPendingQueuedHardcast = false;
        _pendingQueuedCastTotalMs = 0L;
        _pendingQueuedCastRemainingMs = 0L;
        _hasRecentMobilityAction = false;
        _hasRecentChannelAction = false;
        LastHasOutlookCastPreview = false;
        LastOutlookCastPreview = default;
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
        _lastManualOverrideMs = long.MinValue;
        _meleeApproachTuck.Reset();
        ClearKnockbackHoldState();
    }

    /// <summary>在跳帧或不可执行帧快速清空瞬态计数与目标状态。</summary>
    public void ClearFrameTransient()
    {
        _mergedHazardCount = 0;
        _resolvedHazardCount = 0;
        _pendingAntiKnockbackCount = 0;
        _nextStageSlotCount = 0;
        _forbiddenArcCount = 0;
        _facingGate.Clear();
        LastHardConstraints = HardConstraintBuffer.Empty;
        LastCombatValueField = CombatValueField.None;
        LastMobilityOptions = MobilityOptionBuffer.Empty;
        LastKnockbackPlan = default;
        LastEffectiveGoal = GoalSpec.None();
        LastAntiKnockbackPlan = AntiKnockbackPlanMode.None;
        LastChoreographyEvaluation = default;
        LastMeleePositionalFeedback = MeleePositionalFeedback.None;
        LastPositionalExecutionState = PositionalExecutionState.Idle;
        LastChannelFreezeActive = false;
        _schedulerHintsSampledAtMs = long.MinValue;
        _hasPendingQueuedHardcast = false;
        _pendingQueuedCastTotalMs = 0L;
        _pendingQueuedCastRemainingMs = 0L;
        _hasRecentMobilityAction = false;
        _hasRecentChannelAction = false;
        LastHasOutlookCastPreview = false;
        LastOutlookCastPreview = default;
        ClearKnockbackHoldState();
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

        var kin = ResolveCastKinematics(in frame, in perception);

        // 1. 拷贝基础威胁至工作缓冲（供 KnockbackArbitrator 评估并发威胁及后续按需追加击退逆像）。
        var mergedCount = CopyBaseHazards(perceptionPipeline);

        // 2. 评估组合槽位（Stage 0 主槽位 + Stage +1/+2 前瞻锚点）。
        var partyRoster = perception.PartyRoster;
        var hasSlotGoal = EvaluateSlotsForSpecs(
            sink.SlotAssignments,
            in frame,
            in partyRoster,
            perceptionPipeline.AllyKinematics,
            playerXZ,
            nowSec,
            kin.IsCasting,
            perception.HasActiveStationAnchor,
            perception.ActiveStationCenterXZ,
            perception.ActiveStationRadiusYalms,
            out var slotGoal,
            out var slotGoalMandatory,
            out var slotGoalDeadlineSec,
            _nextStageSlotAnchors,
            _nextStageSlotDeadlines,
            out var nextStageSlotCount,
            sink);
        _nextStageSlotCount = nextStageSlotCount;

        // 3. 多槽并存空间价值区集合与定向格挡解析。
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
        var isPlayerInDirectionalParryArc = IsPlayerInAnyDirectionalParryArc(
            in frame,
            sink.DirectionalParries,
            directionalParryActive,
            playerXZ);

        // 4. 基于当帧已确认目标构造连续战斗输出价值场。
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
            kin.EffectiveIsCasting,
            kin.EffectiveRemainingCastSec,
            kin.MoveSpeed,
            in baseValueZones,
            settings.Coop.SoftMarginYalms,
            _positionalChannel,
            _actions,
            out var effectiveCombatValue,
            out var defaultCombatGoal,
            out var targetInAttackRing);

        // 5–6. 统一防击退仲裁、读条后击退在途保活与协同 SRD 危险展开。
        var kbMerge = EvaluateKnockbacksAndResolveHazards(
            in frame,
            perceptionPipeline,
            in perception,
            settings,
            isCombatPaused,
            isCombatStopped,
            combatRoutineEnabled,
            kin.MoveSpeed,
            kin.EffectiveGcdSec,
            kin.EffectiveIsCasting,
            kin.EffectiveRemainingCastSec,
            kin.HasRecentMobilityAction,
            in effectiveCombatValue,
            mergedCount);
        var rawActiveHazards = _mergedHazards.AsSpan(0, kbMerge.MergedCount);
        var activeHazards = _resolvedHazards.AsSpan(0, kbMerge.ResolvedCount);

        // 7. 构造凝视禁止弧、预锁向窗与静止窗约束。
        var latencyBudget = new LatencyBudgetModel(settings.NetworkLatencyCapMs, hasRttSample: true);
        var facingState = EvaluateFacingAndStillnessConstraints(
            in frame,
            sink,
            in perception,
            in domain,
            activeHazards,
            in latencyBudget,
            settings.Coop.SafetyMarginYalms,
            out _,
            out var forbiddenArcCount);

        // 8. 统一构造多槽 HardConstraintBuffer 与兼容主 GoalSpec。
        BuildHardConstraintsAndGoal(
            in frame,
            perceptionPipeline,
            sink,
            in perception,
            in domain,
            activeHazards,
            settings,
            kbMerge.SuppressKnockbackDependent,
            hasSlotGoal,
            in slotGoal,
            slotGoalMandatory,
            slotGoalDeadlineSec,
            forbiddenArcCount,
            in latencyBudget,
            ref effectiveCombatValue,
            out var hardConstraints,
            out var goal,
            out var goalIsMandatory,
            out var goalDeadlineSec,
            out var hasSoftSinkAnchor);

        // 9. 读取法系时间轴软引导（HoldPolicy / PrePosition / PreferredAM）与停机场地内收。
        var isInsideActiveStationAnchor = perception.ValueZones.IsInsideAnyGoalRelaxingZone(playerXZ, nowSec);
        EvaluateTurretGuidanceHints(
            sink,
            hasSlotGoal,
            isInsideActiveStationAnchor,
            kin.IsTurretMode,
            in domain,
            activeHazards,
            playerXZ,
            nowSec,
            nowMs,
            settings.Coop.SafetyMarginYalms,
            ref goal,
            ref hardConstraints,
            out var holdPolicyMode,
            out var hasPreferredAm,
            out var preferredAmHint);

        // 9b. 声明式阶段编排规划（SoftDrift / HardCommit / BranchMinimax）。
        var choreography = EvaluatePhaseChoreographyStage(
            in frame,
            in perception,
            sink,
            hasSlotGoal,
            isStillnessActiveOrImminent: facingState.MovementSuppressedNow || facingState.EffectiveStillness.IsActive,
            in domain,
            activeHazards,
            settings,
            kin.MoveSpeed,
            ref goal,
            ref goalIsMandatory,
            ref goalDeadlineSec,
            ref hardConstraints,
            ref effectiveCombatValue,
            out var hasChoreographyBranchRegions,
            out var choreographyBranchRegions,
            out var choreographyBranchMask);

        var playerWithinArena = domain.Arena.IsUnbounded || domain.Arena.ContainsPlayer(playerXZ);
        var hasActiveMechanicOrConstraint = activeHazards.Length > 0
            || sink.ActiveBranchMask != 0
            || hasChoreographyBranchRegions
            || kbMerge.HasActiveUnexemptLocalKb
            || !playerWithinArena
            || sink.Affordances.Length > 0
            || !hardConstraints.IsEmpty;
        var hasActiveAvoidanceContext = hasActiveMechanicOrConstraint || sink.FutureHazardCount > 0;
        var slidecastWindowActive = kin.IsCasting && kin.CastRemainingMs is > 0 and <= SlidecastWindowMaxMs;
        var isCastingOutsideSlidecast = kin.EffectiveIsCasting && !slidecastWindowActive;
        var isUserManualOverride = _movementArbiter?.Owner == MovementOwner.UserManualOverride;
        if (isUserManualOverride)
            _lastManualOverrideMs = nowMs;
        var inPostManualSettle = _lastManualOverrideMs != long.MinValue
            && nowMs >= _lastManualOverrideMs
            && (nowMs - _lastManualOverrideMs) < PositionalExecutionCoordinator.PostManualSettleMs;
        var traversalState = BuildTraversalStateSnapshot(
            in frame,
            playerPos3D,
            nowSec,
            sink.StateBindings,
            sink.PlatformIslands);

        // 平面首领场地与 DutyFlow 3D 走廊非首领驻守/宏观推进门控。
        var inPlanarBossArena = !domain.Arena.IsUnbounded || perceptionPipeline.IsBossEngaged;
        var dutyCtx = _configuration.DutyFlow.Enabled
            ? (ResolveDutyContextSource()?.CurrentDutyContext ?? CombatPositioningDutyContext.None)
            : CombatPositioningDutyContext.None;
        var dutyFlowHoldingCorridor = _configuration.DutyFlow.Enabled
            && dutyCtx.IsDutyFlowEnabled
            && ((dutyCtx.IsActive && dutyCtx.IsNonBossCombatHold) || dutyCtx.IsMacroMovementActive);
        var canDrivePlanarCombatApproach = inPlanarBossArena || (!dutyFlowHoldingCorridor && perception.InCombat);

        var canMechanicsSteerPositional = settings.Enabled
            && settings.ControlMovement
            && canDrivePlanarCombatApproach
            && !isCombatStopped
            && !isCombatPaused
            && !facingState.MovementSuppressedNow
            && !facingState.FacingPreLockActive
            && !sink.ForbiddenDirectionsActive
            && !isCastingOutsideSlidecast
            && !kin.IsMovementCancellingChannelActive
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay
            && !isUserManualOverride;

        // 9c. 近战身位几何可行性 + 执行状态机 + 宿主全局真北协同规划。
        var posStage = EvaluateMeleePositionalStage(
            in frame,
            perceptionPipeline,
            sink,
            in perception,
            in domain,
            activeHazards,
            in hardConstraints,
            in traversalState,
            settings,
            kin.MoveSpeed,
            hasValidTarget,
            hasDefaultCombatGoal,
            targetInAttackRing,
            directionalParryActive,
            hasExactParryArc,
            parrySourceXZ,
            parryCenterAngleRad,
            parryHalfAngleRad,
            hasActiveMechanicOrConstraint,
            kbMerge.HasActiveUnexemptLocalKb,
            goalIsMandatory,
            facingState.MovementSuppressedNow,
            facingState.FacingPreLockActive,
            isCastingOutsideSlidecast,
            kin.EffectiveIsCasting,
            kin.IsMovementCancellingChannelActive,
            isUserManualOverride,
            canMechanicsSteerPositional,
            ref effectiveCombatValue,
            ref defaultCombatGoal);

        // 9d. 零分配离散位移能力映射（先于战斗步行贴近求值，确保返场突进不被步行目标覆盖）。
        var mobilityBlocked = facingState.MovementSuppressedNow
            || sink.SuppressActions
            || isCombatStopped;
        var mobilityOptions = mobilityBlocked
            ? MobilityOptionBuffer.Empty
            : BuildMobilityOptions(
                in frame,
                playerXZ,
                in domain,
                MobilityProbeHazards,
                nowSec,
                settings.Coop.SafetyMarginYalms,
                settings.MobilityPolicy,
                hasActiveAvoidanceContext,
                in mobilityLease,
                _actions,
                perceptionPipeline.AllyKinematics,
                sink,
                in effectiveCombatValue,
                rawActiveHazards,
                settings.Coop.SnapshotCushionSec,
                goalIsMandatory || !hardConstraints.IsEmpty || kbMerge.HasActiveUnexemptLocalKb || facingState.FacingPreLockActive || choreographyBranchMask != 0,
                settings.Coop.ToSolverConfig().L0HorizonSafeSec,
                effectiveGoal: goal,
                goalIsMandatory: goalIsMandatory,
                hardConstraints: hardConstraints,
                selfPartyPosition: perception.LocalPartyPosition,
                suppressPartyStack: isCombatPaused || kbMerge.HasActiveUnexemptLocalKb || facingState.FacingPreLockActive || choreographyBranchMask != 0
                    || isUserManualOverride || inPostManualSettle || isCastingOutsideSlidecast || kin.IsMovementCancellingChannelActive
                    || facingState.EffectiveStillness.IsActive || facingState.MisdirectionActive || forbiddenArcCount != 0 || kin.HasRecentMobilityAction,
                partyRoster: perception.PartyRoster);

        var needsReEngageMobility = effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && effectiveCombatValue.HasCombatTarget
            && !effectiveCombatValue.IsWithinAttackRange(playerXZ)
            && HasAuthorizedReEngageOption(in mobilityOptions);

        // 9e. 近战回归进出双阈值迟滞内收与战斗贴近/软漂移目标解析。
        var meleeApproachTuckActive = UpdateMeleeApproachTuck(
            hasValidTarget,
            hasDefaultCombatGoal,
            in defaultCombatGoal,
            in effectiveCombatValue,
            in frame,
            isUserManualOverride,
            in domain,
            activeHazards,
            playerXZ,
            nowSec,
            settings.Coop.ArrivalDeadbandYalms,
            settings.Coop.SafetyMarginYalms,
            out var tuckedMeleeGoal,
            out var tuckedMeleeCombatValue);

        var approachDrift = ResolveApproachAndDriftGoals(
            in frame,
            sink,
            in perception,
            in domain,
            in arena,
            activeHazards,
            in hardConstraints,
            in choreography,
            choreographyBranchMask,
            in posStage,
            in effectiveCombatValue,
            in defaultCombatGoal,
            in tuckedMeleeGoal,
            meleeApproachTuckActive,
            hasValidTarget,
            hasDefaultCombatGoal,
            hasSlotGoal,
            hasSoftSinkAnchor,
            targetInAttackRing,
            hasActiveAvoidanceContext,
            hasActiveMechanicOrConstraint,
            kbMerge.HasActiveUnexemptLocalKb,
            goalIsMandatory,
            playerWithinArena,
            inPlanarBossArena,
            canDrivePlanarCombatApproach,
            canMechanicsSteerPositional,
            needsReEngageMobility,
            isCombatStopped,
            isCombatPaused,
            facingState.MovementSuppressedNow,
            facingState.FacingPreLockActive,
            isCastingOutsideSlidecast,
            kin.IsMovementCancellingChannelActive,
            isUserManualOverride,
            inPostManualSettle,
            isInsideActiveStationAnchor,
            holdPolicyMode,
            settings,
            ref goal);

        // 10. 构造法系下一步读条承诺、纯前瞻预告与玩家状态快照。
        var playerState = ResolveCasterCommitmentAndPlayerState(
            in frame,
            in perception,
            in kin,
            in effectiveCombatValue,
            in baseValueZones,
            in traversalState,
            slidecastWindowActive,
            out var hasCommitment,
            out var commitment,
            out var hasOutlookPreview,
            out var outlookPreview);

        // 11. 汇总求解器战斗输出价值场、微观意图分类与紧到达容差。
        var isMobilityReEngageOnly = !hasActiveAvoidanceContext
            && !approachDrift.NeedsCombatRangeApproach
            && !approachDrift.IsSoftChoreographyDrift
            && !approachDrift.NeedsCalmPositionalSteer
            && needsReEngageMobility;
        var futureOnlySuppressPositional = !hasActiveMechanicOrConstraint
            && hasActiveAvoidanceContext
            && !approachDrift.NeedsCalmPositionalSteer
            && !directionalParryActive
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee;
        var baseAvoidanceCombatValue = meleeApproachTuckActive ? tuckedMeleeCombatValue : effectiveCombatValue;
        var solverCombatValue = hasActiveAvoidanceContext
            ? (futureOnlySuppressPositional
                ? baseAvoidanceCombatValue with { BasePositionalWeight = 0f, SecondaryPositionalWeight = 0f }
                : baseAvoidanceCombatValue)
            : (approachDrift.NeedsCombatRangeApproach
                ? approachDrift.ApproachCombatValue
                : ((approachDrift.IsSoftChoreographyDrift || approachDrift.NeedsCalmPositionalSteer || needsReEngageMobility)
                    ? effectiveCombatValue
                    : CombatValueField.None));

        var intentKind = ResolveMicroIntentKind(
            hasActiveMechanicOrConstraint,
            kbMerge.HasActiveUnexemptLocalKb,
            goalIsMandatory,
            facingState.FacingPreLockActive,
            approachDrift.NeedsCombatRangeApproach,
            approachDrift.NeedsCalmPositionalSteer,
            approachDrift.IsSoftChoreographyDrift,
            isMobilityReEngageOnly);
        var effectiveArrivalToleranceYalms = ComputeEffectiveArrivalToleranceYalms(goalIsMandatory, in goal, in hardConstraints);

        LastHardConstraints = hardConstraints;
        LastCombatValueField = effectiveCombatValue;
        LastMobilityOptions = mobilityOptions;
        LastKnockbackPlan = kbMerge.PrimaryPlan;
        LastEffectiveGoal = approachDrift.EffectiveGoal;
        LastAntiKnockbackPlan = kbMerge.PlanMode;
        LastChoreographyEvaluation = choreography;
        LastMeleePositionalFeedback = posStage.Feedback;
        LastPositionalExecutionState = posStage.ExecutionState;
        LastChannelFreezeActive = kin.IsMovementCancellingChannelActive;

        return new CombatObjectiveFrameOutput
        {
            HardConstraints = hardConstraints,
            EffectiveCombatValue = effectiveCombatValue,
            SolverCombatValue = solverCombatValue,
            MobilityOptions = mobilityOptions,
            EffectiveGoal = approachDrift.EffectiveGoal,
            SolverGoal = goal,
            GoalIsMandatory = goalIsMandatory,
            GoalDeadlineSec = goalDeadlineSec,
            KnockbackPlan = kbMerge.PrimaryPlan,
            AntiKnockbackPlan = kbMerge.PlanMode,
            AntiKnockbackWindow = kbMerge.AntiKnockbackWindow,
            EffectiveNextKnockbackInSec = kbMerge.EffectiveNextKnockbackInSec,
            SuppressBlockableKnockbackTakeoverBeyondSec = kbMerge.SuppressBlockableKbTakeoverBeyondSec,
            HasActiveUnexemptLocalKnockback = kbMerge.HasActiveUnexemptLocalKb,
            IsTurretMode = kin.IsTurretMode,
            IsCasting = kin.IsCasting,
            EffectiveGcdSec = kin.EffectiveGcdSec,
            MoveSpeedYalmsPerSec = kin.MoveSpeed,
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
            EffectiveLockedFacingRad = facingState.EffectiveLockedFacingRad,
            FacingPreLockActive = facingState.FacingPreLockActive,
            GazeFacingLocked = facingState.GazeFacingLocked,
            ForcedMarchLocked = facingState.ForcedMarchLocked,
            TemporalAnchorLocked = facingState.TemporalAnchorLocked,
            ThinIceLocked = facingState.ThinIceLocked,
            ThinIceLandingXZ = facingState.ThinIceLandingXZ,
            MisdirectionActive = facingState.MisdirectionActive,
            MisdirectionIsSpinning = facingState.MisdirectionIsSpinning,
            MisdirectionPointerAngleRad = facingState.MisdirectionPointerAngleRad,
            EffectiveStillness = facingState.EffectiveStillness,
            MergedHazardCount = _mergedHazardCount,
            ResolvedHazardCount = _resolvedHazardCount,
            NextStageSlotCount = _nextStageSlotCount,
            ForbiddenArcCount = _forbiddenArcCount,
            TargetInAttackRing = targetInAttackRing,
            MeleeApproachTuckActive = meleeApproachTuckActive,
            HasActiveMobilityLease = mobilityLease.IsActive && !mobilityLease.IsExpiredAt(nowMs),
            ActiveMobilityLease = mobilityLease,
            IsCombatRangeApproach = approachDrift.NeedsCombatRangeApproach,
            IsSoftChoreographyDrift = approachDrift.IsSoftChoreographyDrift,
            AllowDungeonExitIdle = !playerWithinArena && approachDrift.LeavingDungeonArena,
            Choreography = choreography,
            HasChoreographyBranchRegions = hasChoreographyBranchRegions,
            ChoreographyBranchRegions = choreographyBranchRegions,
            ChoreographyBranchMask = choreographyBranchMask,
            IsMobilityReEngageOnly = isMobilityReEngageOnly,
            HasRecentMobilityAction = kin.HasRecentMobilityAction,
            IsCalmPositionalSteer = approachDrift.NeedsCalmPositionalSteer,
            IsMovementCancellingChannelActive = kin.IsMovementCancellingChannelActive,
            MeleePositionalFeedback = posStage.Feedback,
            PositionalExecutionState = posStage.ExecutionState,
            MechanicsWillWalkWhenDue = posStage.MechanicsWillWalkWhenDue,
            FacingGate = _facingGate,
            HasOutlookCastPreview = hasOutlookPreview,
            OutlookCastPreview = hasOutlookPreview ? outlookPreview : default,
            IntentKind = intentKind,
            EffectiveArrivalToleranceYalms = effectiveArrivalToleranceYalms
        };
    }

    /// <summary>
    /// 评估未来 <see cref="CenterDriftSafeWindowHorizonSec"/>（6.0s）时间窗是否完全安全，从而允许从场边向场中间柔和靠拢：
    /// 仅在有界场地、无活跃威胁/强制目标/硬约束/分支/静止/锁向/手动让权、未处于黑魔纹/硬读条/PreferStay、
    /// 且未来 6s 内无前瞻危险覆盖中心或路径、无即将到期的后续阶段槽位且中心安全停留 >= 6s 时返回 true。
    /// </summary>
    internal static bool IsUpcomingWindowSafeForCenterDrift(
        in WalkableDomain domain,
        Vector2 playerXZ,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<float> nextStageSlotDeadlines,
        float nowSec,
        float safetyMarginYalms,
        float snapshotCushionSec,
        bool hasSinkGoal,
        bool hasSlotGoal,
        bool goalIsMandatory,
        in HardConstraintBuffer hardConstraints,
        byte activeBranchMask,
        bool movementSuppressed,
        bool stillnessActive,
        bool facingPreLockActive,
        bool forbiddenDirectionsActive,
        bool hasActiveUnexemptLocalKb,
        bool isUserManualOverride,
        bool inPostManualSettle,
        bool isInsideActiveStationAnchor,
        bool isCastingOutsideSlidecast,
        bool isMovementCancellingChannelActive,
        TimelineTurretHoldMode holdPolicyMode,
        int stochasticWindowHorizonMs,
        out float centerDeadbandYalms)
    {
        centerDeadbandYalms = 11.5f;

        if (domain.Arena.IsUnbounded
            || !activeHazards.IsEmpty
            || hasSinkGoal
            || hasSlotGoal
            || goalIsMandatory
            || !hardConstraints.IsEmpty
            || activeBranchMask != 0
            || movementSuppressed
            || stillnessActive
            || facingPreLockActive
            || forbiddenDirectionsActive
            || hasActiveUnexemptLocalKb
            || isUserManualOverride
            || inPostManualSettle
            || isInsideActiveStationAnchor
            || isCastingOutsideSlidecast
            || isMovementCancellingChannelActive
            || holdPolicyMode == TimelineTurretHoldMode.PreferStay)
        {
            return false;
        }

        if (stochasticWindowHorizonMs > 0 && stochasticWindowHorizonMs < CenterDriftMinSafeDwellMs)
            return false;

        var arena = domain.Arena;
        var edgeDist = arena.SignedDistanceInside(playerXZ, applyPlayerInset: true);
        if (edgeDist < 0f || edgeDist >= CenterDriftEdgeTriggerDistanceYalms)
            return false;

        var arenaRadius = arena.Kind == ArenaBoundsKind.Circle
            ? arena.Param1
            : MathF.Min(arena.Param1, arena.Param2);
        centerDeadbandYalms = arenaRadius > 4.0f
            ? MathF.Min(11.5f, MathF.Max(2.5f, arenaRadius * 0.575f))
            : 2.5f;

        var center = arena.Center;
        if (Vector2.Distance(playerXZ, center) <= centerDeadbandYalms)
            return false;

        var horizonEndSec = nowSec + CenterDriftSafeWindowHorizonSec;

        // 未来 6s 内存在后续阶段槽位预告时，禁止盲目向场中靠拢。
        for (var i = 0; i < nextStageSlotDeadlines.Length; i++)
        {
            var deadline = nextStageSlotDeadlines[i];
            if (float.IsFinite(deadline) && deadline > nowSec && deadline <= horizonEndSec)
                return false;
        }

        // 校验中心点在完整 6s 前瞻窗内持续可行走（含未来场地塌陷/空洞）。
        for (var step = 0; step <= 12; step++)
        {
            var t = nowSec + (step * 0.5f);
            if (!domain.ContainsWalkable(center, t))
                return false;
        }

        // 校验未来 6s 内无前瞻危险覆盖中心点或从当前位置向中心靠拢的直线路径。
        if (!futureHazards.IsEmpty)
        {
            if (!WorldHintsAndEdgeLogSystem.IsKnockbackLaunchSafe(futureHazards, playerXZ, center, nowSec, horizonEndSec, safetyMarginYalms, snapshotCushionSec: snapshotCushionSec))
                return false;
            if (WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(futureHazards, center, nowSec, horizonEndSec, safetyMarginYalms, snapshotCushionSec) < 0f)
                return false;
            var midpoint = (playerXZ + center) * 0.5f;
            if (WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(futureHazards, midpoint, nowSec, horizonEndSec, safetyMarginYalms, snapshotCushionSec) < 0f)
                return false;
        }

        return true;
    }

}
