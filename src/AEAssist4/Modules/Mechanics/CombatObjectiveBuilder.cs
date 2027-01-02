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
    private readonly HazardMetadata[] _mergedHazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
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
    private bool _meleeApproachTuckLatched;
    private ulong _meleeApproachTuckTargetId;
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

    /// <summary>最近一帧合并后的全部活跃威胁元数据切片（零堆分配）。</summary>
    public ReadOnlySpan<HazardMetadata> MergedHazardMeta => _mergedHazardMeta.AsSpan(0, _mergedHazardCount);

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
        _meleeApproachTuckLatched = false;
        _meleeApproachTuckTargetId = 0UL;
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
            out var nextStageSlotCount,
            sink);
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
        var isPlayerInDirectionalParryArc = IsPlayerInAnyDirectionalParryArc(
            in frame,
            sink.DirectionalParries,
            directionalParryActive,
            playerXZ);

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
        var pendingAntiKnockbacks = 0u;
        var currentLiveKbCount = 0;

        if (sink.Knockbacks.Length > 0)
        {
            var kbs = sink.Knockbacks;
            // 仅将非击退依赖型并发 AoE 传入 KnockbackArbitrator，避免脚本的击退预定位辅助墙误判为 Plan A 必躲并发威胁。
            var concurrentNonKbCount = 0;
            for (var h = 0; h < mergedCount; h++)
            {
                if (!_mergedHazardMeta[h].KnockbackDependent)
                    _concurrentKbHazards[concurrentNonKbCount++] = _mergedHazards[h];
            }
            var concurrentBase = _concurrentKbHazards.AsSpan(0, concurrentNonKbCount);
            var hasNextSafeZone = nextStageSlotCount > 0;
            var nextSafeZoneCenter = hasNextSafeZone ? _nextStageSlotAnchors[0] : Vector2.Zero;
            var alreadySpentMoveResource = perception.HasSprintStatus || hasRecentMobilityAction;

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
                    IsCasting = effectiveIsCasting,
                    RemainingCastSec = effectiveRemainingCastSec,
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
                {
                    if (currentLiveKbCount < _currentLiveKnockbacks.Length)
                        _currentLiveKnockbacks[currentLiveKbCount++] = new TrackedLiveKnockback { Spec = kbs[i], WasExempt = true };
                    continue;
                }

                // 若玩家已通过疾跑或离散位移到达击退安全起跳位（Plan B 当前无需额外移动且落点安全），
                // 则直接按 Plan B 主动走位处理，避免再浪费 120s 防击退冷却形成三花资源。
                var alreadySafeViaMoveResource = alreadySpentMoveResource
                    && kbPlan.PlanBFeasible
                    && kbPlan.PlanBPreMoveDistanceYalms <= 0.5f
                    && kbPlan.PlanBLandingSafety == KnockbackLandingSafety.Safe;

                if (!alreadySafeViaMoveResource
                    && kbPlan.SuppressKnockbackPreImage
                    && kbPlan.Mode == KnockbackArbitrationMode.PlanA_UseAntiKnockback)
                {
                    anyPlanASuppressed = true;
                    if (!arena.IsUnbounded)
                        pendingAntiKnockbacks |= 1u << i;
                    if (currentLiveKbCount < _currentLiveKnockbacks.Length)
                        _currentLiveKnockbacks[currentLiveKbCount++] = new TrackedLiveKnockback { Spec = kbs[i], WasExempt = true };
                    continue;
                }

                hasActiveUnexemptLocalKb = true;
                if (currentLiveKbCount < _currentLiveKnockbacks.Length)
                    _currentLiveKnockbacks[currentLiveKbCount++] = new TrackedLiveKnockback { Spec = kbs[i], WasExempt = false };
                if (!kbs[i].ImmuneCanNegate || alreadySafeViaMoveResource || kbPlan.Mode == KnockbackArbitrationMode.PlanB_RideKnockback)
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

        // 在读条结束至服务器实际位移生效的延迟窗内保活未豁免击退逆像，避免角色提前向外跑。
        UpdatePostCastKnockbackHold(in frame, in perception, currentLiveKbCount, ref mergedCount, ref hasActiveUnexemptLocalKb);

        // 当全部本地击退已被 Plan A 防击退或免疫 Buff 豁免时，剔除脚本标记为 KnockbackDependent 的击退辅助危险；
        // 一旦进入 <= 1.2s 回退窗或 Plan B 走位，hasActiveUnexemptLocalKb 变为 true，辅助危险自动保留生效。
        var suppressKnockbackDependent = hasAnyLocalKb
            ? !hasActiveUnexemptLocalKb
            : perception.HasAntiKnockbackImmunity;
        if (suppressKnockbackDependent && mergedCount > 0)
        {
            var write = 0;
            for (var h = 0; h < mergedCount; h++)
            {
                if (_mergedHazardMeta[h].KnockbackDependent)
                    continue;
                if (write != h)
                {
                    _mergedHazards[write] = _mergedHazards[h];
                    _mergedHazardMeta[write] = _mergedHazardMeta[h];
                }
                write++;
            }
            mergedCount = write;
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
            _resolvedHazards.AsSpan(0, SolverWorkspace.MaxHazards),
            _coopVisuals,
            selfEntityId: frame.Player.ObjectId);
        _resolvedHazardCount = coopOut.ResolvedHazardCount;
        _pendingAntiKnockbackCount = 0;
        // 仅保留本地玩家等待免疫的条目。普通走位仍使用上面的 Plan A 仲裁结果。
        for (var i = 0; pendingAntiKnockbacks != 0; i++, pendingAntiKnockbacks >>= 1)
        {
            if ((pendingAntiKnockbacks & 1) != 0)
                _resolvedHazards[_resolvedHazardCount + _pendingAntiKnockbackCount++] =
                    sink.Knockbacks[i].ToKnockbackPreImage().ToHazardPrimitive(in arena, id: unchecked(0x4B42_0000u ^ (uint)i));
        }
        var activeHazards = _resolvedHazards.AsSpan(0, _resolvedHazardCount);

        // 7. 构造凝视禁止弧与预锁向窗（M-07）。
        var forbiddenArcCount = BuildGazeForbiddenArcs(sink.Gazes, playerXZ, _forbiddenArcs);
        var gazeArcCount = forbiddenArcCount;
        var sinkForbiddenArcs = sink.ForbiddenFacingArcs;
        for (var i = 0; i < sinkForbiddenArcs.Length && forbiddenArcCount < _forbiddenArcs.Length; i++)
            _forbiddenArcs[forbiddenArcCount++] = sinkForbiddenArcs[i];
        TightenCombinedGazeArcs(_forbiddenArcs.AsSpan(0, forbiddenArcCount));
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
            playerXZ,
            selfFacingRad,
            in domain,
            activeHazards,
            nowSec,
            settings.Coop.SafetyMarginYalms,
            in latencyBudget,
            out var forcedMarchFacingRad);
        var temporalAnchorLocked = TryResolvePreLockTemporalAnchorFacing(
            sink.TemporalAnchors,
            nowSec,
            in latencyBudget,
            out var temporalAnchorFacingRad);
        var thinIceLocked = TryResolveThinIceFacingConstraint(
            sink.ThinIces,
            localPlayerSlot,
            playerXZ,
            selfFacingRad,
            in domain,
            activeHazards,
            nowSec,
            settings.Coop.SafetyMarginYalms,
            in latencyBudget,
            out var thinIceFacingRad,
            out var thinIceLandingXZ,
            out _);
        var misdirectionActive = false;
        var misdirectionIsSpinning = false;
        var misdirectionPointerAngleRad = 0f;
        var sinkMisdirections = sink.Misdirections;
        for (var i = 0; i < sinkMisdirections.Length; i++)
        {
            ref readonly var md = ref sinkMisdirections[i];
            if (!md.TargetPartyMask.IsEmpty && !md.TargetPartyMask.Has(localPlayerSlot))
                continue;
            var untimed = md.EndSec <= 0f || !float.IsFinite(md.EndSec);
            if (!untimed && nowSec > md.EndSec + 0.25f)
                continue;
            misdirectionActive = true;
            misdirectionIsSpinning = md.ExtraParam != 0;
            misdirectionPointerAngleRad = float.IsFinite(md.DirectionRad) ? md.DirectionRad : 0f;
            break;
        }
        var effectiveLockedFacingRad = temporalAnchorLocked
            ? temporalAnchorFacingRad
            : (forcedMarchLocked
                ? forcedMarchFacingRad
                : (thinIceLocked
                    ? thinIceFacingRad
                    : (gazeFacingLocked
                        ? solvedGazeFacing
                        : (sink.LockedFacingRad is { } forcedFace && float.IsFinite(forcedFace) ? forcedFace : (float?)null))));
        var facingPreLockActive = temporalAnchorLocked
            || forcedMarchLocked
            || thinIceLocked
            || gazeFacingLocked
            || effectiveLockedFacingRad.HasValue;
        BeginFacingGate(
            in frame,
            sink,
            playerXZ,
            selfFacingRad,
            in domain,
            activeHazards,
            nowSec,
            settings.Coop.SafetyMarginYalms,
            perception.LocalPlayerSlot,
            in latencyBudget,
            _forbiddenArcs.AsSpan(0, gazeArcCount),
            _forbiddenArcs.AsSpan(gazeArcCount, forbiddenArcCount - gazeArcCount),
            thinIceLocked,
            thinIceFacingRad,
            forcedMarchLocked,
            forcedMarchFacingRad,
            temporalAnchorLocked,
            temporalAnchorFacingRad);

        var effectiveStillness = sink.StillnessWindow.IsActive
            && (sink.StillnessTargetPartyMask.IsEmpty || sink.StillnessTargetPartyMask.Has(localPlayerSlot))
            ? sink.StillnessWindow
            : default;

        // 8. 统一构造多槽 HardConstraintBuffer（取代单槽 GoalSpec 互相覆盖）与兼容主 GoalSpec。
        var hardConstraints = HardConstraintBuffer.Empty;
        var hasEffectiveSinkGoal = sink.HasGoal && !(suppressKnockbackDependent && sink.GoalIsKnockbackDependent);
        var goal = hasEffectiveSinkGoal ? sink.Goal : GoalSpec.None(settings.Coop.SoftMarginYalms);
        var goalIsMandatory = hasEffectiveSinkGoal && sink.GoalIsMandatory;
        var goalDeadlineSec = hasEffectiveSinkGoal ? sink.GoalDeadlineSec : float.PositiveInfinity;
        var hasSoftSinkAnchor = false;

        if (hasEffectiveSinkGoal)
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
            var bothMandatory = hasEffectiveSinkGoal && sink.GoalIsMandatory && slotGoalMandatory;
            if (bothMandatory && AreSpatialGoalsDisjoint(in goal, in slotGoal))
            {
                // 两个强制空间目标互不相交（如并发双 TowerComponent 分别提交 SubmitGoal 与 SubmitSlotAssignment）时，
                // 避免同时以 Critical 注入导致交集无解：先结算者保持 Critical，后结算（或并列时的槽位）降为 Normal。
                if (float.IsFinite(slotGoalDeadlineSec)
                    && (!float.IsFinite(goalDeadlineSec) || slotGoalDeadlineSec + 0.15f < goalDeadlineSec))
                {
                    hardConstraints.Clear();
                    hardConstraints.TryAddGoal(in slotGoal, HardConstraintPriority.Critical, id: 2u);
                    hardConstraints.TryAddGoal(in goal, HardConstraintPriority.Normal, id: 1u);
                    goal = slotGoal;
                    goalIsMandatory = slotGoalMandatory;
                    goalDeadlineSec = slotGoalDeadlineSec;
                }
                else
                {
                    hardConstraints.TryAddGoal(in slotGoal, HardConstraintPriority.Normal, id: 2u);
                }
            }
            else
            {
                hardConstraints.TryAddGoal(in slotGoal, slotPriority, id: 2u);

                if (!sink.HasGoal || !sink.GoalIsMandatory)
                {
                    goal = slotGoal;
                    goalIsMandatory = slotGoalMandatory;
                    goalDeadlineSec = slotGoalDeadlineSec;
                }
            }
        }

        if (goal.DeadlineSec > 0f && float.IsFinite(goal.DeadlineSec))
            goalDeadlineSec = float.IsFinite(goalDeadlineSec) ? MathF.Min(goalDeadlineSec, goal.DeadlineSec) : goal.DeadlineSec;

        // 将精确 DirectionalParries 扇区注入 HardConstraintBuffer（高优先级，低于必踩塔/分摊 Critical）以驱动空间绕背。
        // 注意：DirectionalParry 中心角是敌人自身朝向（敌方正面招架扇区），不是玩家禁向；注入 _facingGate 会导致面向角反相 180°。
        // 动作级定向格挡拦截由 IsPlayerInDirectionalParryArc / SuppressTargetFacingActions 按玩家相对格挡源的位置与当前目标判定。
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
        _facingGate.Seal(latencyBudget);

        // 9. 读取法系时间轴软引导（HoldPolicy / PrePosition / PreferredAM）与停机场地内收。
        var isInsideActiveStationAnchor = perception.ValueZones.IsInsideAnyGoalRelaxingZone(playerXZ, nowSec);
        EvaluateTurretGuidanceHints(
            sink,
            hasSlotGoal,
            isInsideActiveStationAnchor,
            isTurretMode,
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

        var stillnessEnforcedNow = effectiveStillness.IsEnforcedAt(nowSec, in latencyBudget);
        var movementSuppressedNow = stillnessEnforcedNow
            || sink.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic;

        // 9b. 声明式阶段编排规划（SoftDrift 软引力 / HardCommit 硬目标 / BranchMinimax 多分支前瞻）。
        var choreography = EvaluatePhaseChoreographyStage(
            in frame,
            in perception,
            sink,
            hasSlotGoal,
            isStillnessActiveOrImminent: movementSuppressedNow || effectiveStillness.IsActive,
            in domain,
            activeHazards,
            settings,
            moveSpeed,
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
            || hasActiveUnexemptLocalKb
            || !playerWithinArena
            || sink.Affordances.Length > 0
            || !hardConstraints.IsEmpty;
        var hasActiveAvoidanceContext = hasActiveMechanicOrConstraint || sink.FutureHazardCount > 0;
        var slidecastWindowActive = isCasting && castRemainingMs is > 0 and <= SlidecastWindowMaxMs;
        var isCastingOutsideSlidecast = effectiveIsCasting && !slidecastWindowActive;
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

        // 9c. 近战身位几何可行性 + 执行状态机 + 宿主全局真北协同规划（Boss 面向抖动迟滞、真挂墙 vs 贴墙分离、4 人本小怪静默、手动让权）。
        // 平面首领场地与 DutyFlow 3D 走廊非首领驻守/宏观推进门控提前求值：
        // 避免走廊清怪期平静身位抢占 CorridorNavexRouter，也避免 Wait（HoldPositionDuringWait）或拉怪行进期
        // 由平面 CombatApproach 抢锁跑向敌群、到位释放后又被宏观 SetPos/Navex 拉回造成反复拉扯。
        var inPlanarBossArena = !domain.Arena.IsUnbounded || perceptionPipeline.IsBossEngaged;
        var dutyCtx = _configuration.DutyFlow.Enabled
            ? (ResolveDutyContextSource()?.CurrentDutyContext ?? CombatPositioningDutyContext.None)
            : CombatPositioningDutyContext.None;
        var dutyFlowHoldingCorridor = _configuration.DutyFlow.Enabled
            && dutyCtx.IsDutyFlowEnabled
            && ((dutyCtx.IsActive && dutyCtx.IsNonBossCombatHold) || dutyCtx.IsMacroMovementActive);
        var canDrivePlanarCombatApproach = inPlanarBossArena || (!dutyFlowHoldingCorridor && perception.InCombat);

        var meleePositionalFeedback = MeleePositionalFeedback.None;
        var positionalState = PositionalExecutionState.Idle;
        var coordAllowCalmWalk = false;
        var mechanicsWillWalkWhenDue = false;
        var calmPositionalTargetSide = PositionalSide.Any;
        var calmPositionalTargetFacing = 0f;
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
            && !isUserManualOverride;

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
            var isTargetOmni = JobActionPositional.IsTargetOmnidirectional(in frame, in posTarget);
            var rawTargetFacing = posTarget.FacingRadians is { } tf && float.IsFinite(tf) ? tf : 0f;
            var bossMotionTransient = UpdateBossMotionTransient(
                posTargetId,
                effectiveCombatValue.TargetPositionXZ,
                rawTargetFacing,
                posTarget.IsCasting == true,
                nowMs);
            var stabilizedFacing = StabilizeTargetFacing(posTargetId, rawTargetFacing, posTarget.IsCasting == true, nowMs);
            var positionalPlan = ResolveMeleePositionalPlan(in frame, posTargetId, _positionalPlanChannel, _positionalChannel,
                out var hasTrueNorthBuff, out var hasImpactTime);

            var mergedFutureCount = TacticalPlannerRuntime.CollectFutureHazards(
                sink.FutureHazards,
                activeHazards,
                nowSec,
                _mergedFutureHazardsScratch);
            var mergedFutureHazards = _mergedFutureHazardsScratch.AsSpan(0, mergedFutureCount);

            var execWindow = frame.ExecutionWindow;
            var facingForecast = directionalParryActive || isTargetOmni || bossMotionTransient
                ? default
                : PredictPositionalFacing(in posTarget, in execWindow, nowMs);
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
                isTargetOmni,
                in positionalPlan,
                _preferredCornerSign,
                in traversalState,
                facingForecast);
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

            ReadTrueNorthRuntime(in frame, _actions, out var tnCharges, out var tnNextRechargeMs);
            var recentlyUsedTrueNorth = IsRecentActiveTrueNorth(in frame);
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

            var impactFacing = feasibility.HorizonNextPosStepIndex is >= 0 and <= 2
                ? facingForecast.At(feasibility.HorizonPositionalEtaMs, stabilizedFacing)
                : stabilizedFacing;
            var impactTarget = impactFacing == rawTargetFacing ? posTarget : posTarget with { FacingRadians = impactFacing };
            var playerCurrentSide = JobActionPositional.EvaluatePlayerSector(frame.Player, in impactTarget);
            var evalPrimarySide = positionalPlan.Primary.HasPositional
                ? CombatValueField.PositionalSideFromByte(positionalPlan.Primary.RequiredSide)
                : PositionalSide.Any;
            var sectorProbeField = CombatValueField.CreateMelee(
                effectiveCombatValue.TargetPositionXZ,
                effectiveCombatValue.TargetHitboxRadiusYalms,
                impactFacing,
                evalPrimarySide,
                meleeReachYalms: effectiveCombatValue.MeleeReachYalms,
                targetIsOmnidirectional: isTargetOmni || feasibility.IsTrulyOmnidirectional);
            var isNonBossDungeonTrash = (posTarget.IsBoss == false && posTarget.IsDummy != true)
                || (frame.Encounter.IsDungeon == true
                    && frame.Encounter.InBossBattle != true
                    && posTarget.IsBoss != true
                    && posTarget.IsDummy != true)
                || (domain.Arena.IsUnbounded
                    && !perceptionPipeline.IsBossEngaged
                    && posTarget.IsBoss != true
                    && posTarget.IsDummy != true);

            var autoTrueNorthActive = hasImpactTime && _configuration.CombatRoutine.IsAutoTrueNorthActive(frame.Encounter);
            var coordInput = new PositionalCoordinatorInput
            {
                NowMs = nowMs,
                TargetObjectId = posTargetId,
                IsTrulyOmnidirectional = isTargetOmni || feasibility.IsTrulyOmnidirectional,
                TrueNorthBuffActive = hasTrueNorthBuff,
                RecentlyUsedTrueNorth = recentlyUsedTrueNorth,
                CanUseTrueNorth = autoTrueNorthActive && tnCharges > 0,
                IsUserManualOverride = isUserManualOverride,
                HasActiveHazardOrHardConstraint = hasActiveMechanicOrConstraint,
                HasFutureHazards = mergedFutureCount > 0,
                HasUnexemptKnockbackOrMandatoryGoal = hasActiveUnexemptLocalKb || goalIsMandatory,
                IsCastingOutsideSlidecast = isCastingOutsideSlidecast,
                IsCasting = effectiveIsCasting,
                IsMovementCancellingChannelActive = isMovementCancellingChannelActive,
                MovementOrFacingLocked = movementSuppressedNow || facingPreLockActive || sink.ForbiddenDirectionsActive || holdPolicyMode == TimelineTurretHoldMode.PreferStay,
                CanMechanicsSteerPositional = canMechanicsSteerPositional && hasImpactTime,
                TargetInAttackRing = targetInAttackRing,
                IsNonBossDungeonTrash = isNonBossDungeonTrash,
                BossMotionTransient = bossMotionTransient,
                DirectionalParryActive = directionalParryActive,
                PlayerXZ = playerXZ,
                IsWithinLegalPrimarySector = evalPrimarySide != PositionalSide.Any && sectorProbeField.IsWithinLegalPositionalSector(playerXZ),
                IsWithinSatisfiedPrimarySector = evalPrimarySide != PositionalSide.Any && sectorProbeField.IsWithinSatisfiedPositionalSector(playerXZ),
                PlayerCurrentSide = playerCurrentSide,
                WeaveWindowMs = weaveWindowMs,
                EstimatedRttMs = estimatedRttMs,
                Plan = positionalPlan,
                Feasibility = feasibility
            };
            var coordOut = _positionalCoordinator.Evaluate(in coordInput);
            coordAllowCalmWalk = coordOut.AllowCalmWalk;
            mechanicsWillWalkWhenDue = coordOut.MechanicsWillWalkWhenDue;

            var plannerInput = new GlobalTrueNorthPlannerInput
            {
                TargetObjectId = posTargetId,
                TargetIsOmnidirectional = isTargetOmni,
                IsWallOrGeometricallyOmni = feasibility.IsTrulyOmnidirectional,
                IsRearWallBlocked = feasibility.IsRearWallBlocked,
                DeferToUserManualInput = coordOut.DeferToUserManualInput,
                MechanicsWillWalkWhenDue = coordOut.MechanicsWillWalkWhenDue,
                AutoTrueNorthEnabled = autoTrueNorthActive,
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
                IsActivelyMovingToPositional = coordOut.IsActivelyWalkingToPositional,
                IsPrePositioningNextSlot = coordOut.IsPrePositioningNextSlot,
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
            _positionalCoordinator.RecordPlannerFeedback(in meleePositionalFeedback, nowMs);
            positionalState = _positionalCoordinator.State;

            var fieldDesiredSide = directionalParryActive
                ? PositionalSide.Rear
                : (meleePositionalFeedback.IsWallOrGeometricallyOmni || positionalState == PositionalExecutionState.AcceptMiss
                    ? PositionalSide.Any
                    : CombatValueField.PositionalSideFromByte(meleePositionalFeedback.EffectiveDesiredSide));
            var fieldTrueNorthSuppressed = !directionalParryActive && meleePositionalFeedback.TrueNorthActiveOrCommitted;
            var fieldSecondarySide = !hasActiveMechanicOrConstraint
                && fieldDesiredSide == PositionalSide.Any
                && !fieldTrueNorthSuppressed
                && !meleePositionalFeedback.IsWallOrGeometricallyOmni
                ? coordOut.EffectiveSecondarySide
                : PositionalSide.Any;
            var fieldSecondaryWeight = fieldSecondarySide != PositionalSide.Any ? coordOut.EffectiveSecondaryWeight : 0f;
            // 活跃机制、分支、硬约束、出界或交互物期间将身位统一降格为纯同安全平手微调（权重 0.8 + 总代价硬帽 1.2y），绝不与保命避险争夺目标点。
            var dynamicPositionalWeight = directionalParryActive
                ? 6.0f
                : (hasActiveMechanicOrConstraint
                    ? 0.8f
                    : (mergedFutureCount == 0 ? 6.0f : 4.2f));
            var maxPositionalCostCap = hasActiveMechanicOrConstraint ? 1.2f : float.PositiveInfinity;
            calmPositionalTargetSide = fieldDesiredSide != PositionalSide.Any ? fieldDesiredSide : fieldSecondarySide;
            calmPositionalTargetFacing = impactFacing;

            var updatedField = CombatValueField.CreateMelee(
                effectiveCombatValue.TargetPositionXZ,
                effectiveCombatValue.TargetHitboxRadiusYalms,
                impactFacing,
                fieldDesiredSide,
                trueNorthAvailableWeight: hasTrueNorthBuff ? 1.0f : 0f,
                meleeReachYalms: effectiveCombatValue.MeleeReachYalms,
                targetIsOmnidirectional: isTargetOmni || meleePositionalFeedback.IsWallOrGeometricallyOmni,
                softMarginYalms: effectiveCombatValue.SoftMarginYalms,
                valueZones: effectiveCombatValue.ValueZones,
                trueNorthSuppressed: fieldTrueNorthSuppressed,
                secondaryPositional: fieldSecondarySide,
                secondaryPositionalWeight: fieldSecondaryWeight,
                preferredCornerSign: _preferredCornerSign) with
            {
                BasePositionalWeight = dynamicPositionalWeight,
                MaxPositionalCostCap = maxPositionalCostCap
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

            // 活跃机制/分支/硬约束期间 defaultCombatGoal 保持 MeleeTargetRing，避免 SyncRealtimeGuard 因身位未满足而拒绝安全死区停步；
            // 定向格挡（硬机制绕背）或无活跃机制时保留 PositionalSector 供 EffectiveGoal/诊断读取，而 SolverGoal 仅在 needsCalmPositionalSteer 或定向格挡时下发 PositionalSector。
            if ((directionalParryActive || !hasActiveMechanicOrConstraint) && fieldDesiredSide != PositionalSide.Any)
            {
                defaultCombatGoal = GoalSpec.CreatePositionalSector(
                    effectiveCombatValue.TargetPositionXZ,
                    impactFacing,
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
                goalIsMandatory || !hardConstraints.IsEmpty || hasActiveUnexemptLocalKb || facingPreLockActive || choreographyBranchMask != 0,
                settings.Coop.ToSolverConfig().L0HorizonSafeSec,
                effectiveGoal: goal,
                goalIsMandatory: goalIsMandatory,
                hardConstraints: hardConstraints,
                selfPartyPosition: perception.LocalPartyPosition,
                suppressPartyStack: isCombatPaused || hasActiveUnexemptLocalKb || facingPreLockActive || choreographyBranchMask != 0
                    || isUserManualOverride || inPostManualSettle || isCastingOutsideSlidecast || isMovementCancellingChannelActive
                    || effectiveStillness.IsActive || misdirectionActive || forbiddenArcCount != 0 || hasRecentMobilityAction,
                partyRoster: perception.PartyRoster);

        var needsReEngageMobility = effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && effectiveCombatValue.HasCombatTarget
            && !effectiveCombatValue.IsWithinAttackRange(playerXZ)
            && HasAuthorizedReEngageOption(in mobilityOptions);

        // 近战回归进出双阈值迟滞内收：一旦站到未内收攻击环外（> 2.85y），锁存内收目标直至进入内收深度（<= 2.40y）
        // 或活跃危险挡住内收点（此时解除锁存，让近战安全停在 2.65~2.85y 边缘输出）。
        var currentCombatTargetId = hasValidTarget ? (frame.CurrentTarget.ObjectId ?? 0UL) : 0UL;
        var meleeTargetValid = hasValidTarget
            && hasDefaultCombatGoal
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && effectiveCombatValue.HasCombatTarget
            && currentCombatTargetId != 0UL;
        var tuckedMeleeGoal = defaultCombatGoal;
        var tuckedMeleeCombatValue = effectiveCombatValue;
        if (!meleeTargetValid || isUserManualOverride || currentCombatTargetId != _meleeApproachTuckTargetId)
        {
            _meleeApproachTuckLatched = false;
            _meleeApproachTuckTargetId = meleeTargetValid ? currentCombatTargetId : 0UL;
        }
        if (meleeTargetValid)
        {
            ComputeTuckedApproachGoal(
                in defaultCombatGoal,
                in effectiveCombatValue,
                settings.Coop.ArrivalDeadbandYalms,
                out tuckedMeleeGoal,
                out tuckedMeleeCombatValue);
            if (!effectiveCombatValue.IsWithinAttackRange(playerXZ))
            {
                _meleeApproachTuckLatched = true;
                _meleeApproachTuckTargetId = currentCombatTargetId;
            }
            else if (_meleeApproachTuckLatched)
            {
                if (tuckedMeleeCombatValue.IsWithinAttackRange(playerXZ))
                {
                    _meleeApproachTuckLatched = false;
                }
                else
                {
                    var fromTarget = playerXZ - effectiveCombatValue.TargetPositionXZ;
                    var distFromTarget = fromTarget.Length();
                    if (distFromTarget > 1e-4f)
                    {
                        var inwardR = MathF.Min(distFromTarget, tuckedMeleeCombatValue.EffectiveMaxAttackRangeYalms);
                        var inwardPt = effectiveCombatValue.TargetPositionXZ + ((fromTarget / distFromTarget) * inwardR);
                        if (!domain.ContainsWalkable(inwardPt, nowSec))
                        {
                            _meleeApproachTuckLatched = false;
                        }
                        else
                        {
                            for (var hi = 0; hi < activeHazards.Length; hi++)
                            {
                                ref readonly var h = ref activeHazards[hi];
                                if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f || h.EndSec <= nowSec)
                                    continue;
                                var evalSec = MathF.Max(nowSec, h.StartSec);
                                if (h.SignedDistanceAt(inwardPt, evalSec) < settings.Coop.SafetyMarginYalms)
                                {
                                    _meleeApproachTuckLatched = false;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
        }
        var meleeApproachTuckActive = meleeTargetValid && _meleeApproachTuckLatched;

        // 战斗超距自动贴近完全归属机制避险模块（不依赖 DutyFlow）：
        // 增加手动移动 0.8s 让权冷却，消除玩家手控移动与自动贴近之间的拉锯，同时进入攻击环后即刻解除接管。
        var canApproach = !hasActiveAvoidanceContext
            && !hasActiveUnexemptLocalKb
            && !isUserManualOverride
            && !inPostManualSettle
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
            && !movementSuppressedNow
            && !facingPreLockActive
            && !sink.ForbiddenDirectionsActive
            && !isCastingOutsideSlidecast
            && !isMovementCancellingChannelActive
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay;

        var approachGoal = defaultCombatGoal;
        var approachCombatValue = effectiveCombatValue;
        // A recent line-of-sight rejection can leave a ranged player idle at the edge of the attack ring.
        var recoverSight = canApproach && !frame.BlockedTargets.IsEmpty
            && !inPlanarBossArena && frame.Encounter is { IsDungeon: true, InBossBattle: not true }
            && !effectiveCombatValue.IsMelee
            && FrameQuery.TryCurrentEntity(in frame, out var blockedTarget)
            && blockedTarget is { InCombat: true, IsBoss: not true, IsInvincible: false }
            && TargetSelection.Admit(in frame, blockedTarget.ObjectId) == TargetAdmission.Blocked;
        if (recoverSight)
        {
            approachCombatValue = effectiveCombatValue with
            {
                RangedMaxRangeYalms = MathF.Min(effectiveCombatValue.RangedMaxRangeYalms, CombatPositioningController.DefaultRangedStopRangeYalms)
            };
            approachGoal = defaultCombatGoal with { MaxRangeYalms = approachCombatValue.EffectiveMaxAttackRangeYalms };
        }
        var needsCombatRangeApproach = canApproach
            && (!approachCombatValue.IsWithinAttackRange(playerXZ) || meleeApproachTuckActive);
        if (needsCombatRangeApproach && !recoverSight)
            ComputeTuckedApproachGoal(in defaultCombatGoal, in effectiveCombatValue, settings.Coop.ArrivalDeadbandYalms, out approachGoal, out approachCombatValue);

        var needsSoftDriftCheck = ShouldTriggerSoftDriftCheck(in choreography, in effectiveCombatValue, hasSoftSinkAnchor, playerXZ);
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

        // 平静帧近战身位解锁严格受 PositionalExecutionCoordinator 状态机（CommittedWalk）控制，
        // 主身位与状态机的 4.5° 滞回停步线对齐（在 3°..4.5° 收尾带内继续驱动求解器完成微步），
        // 允许在仅存在未来预告危险（无活跃危险与硬约束）时以 2.0y 紧上限微步入安全扇区。
        var wantsCalmPrimaryPositional = effectiveCombatValue.ComputeEffectivePositionalWeight() > 0.5f
            && !effectiveCombatValue.IsWithinSatisfiedPositionalSector(playerXZ);
        var wantsCalmSecondaryPositional = !wantsCalmPrimaryPositional
            && effectiveCombatValue.ComputeEffectiveSecondaryPositionalWeight() > 0.5f
            && !effectiveCombatValue.IsWithinLegalSecondaryPositionalSector(playerXZ);
        var needsCalmPositionalSteer = !hasActiveMechanicOrConstraint
            && !hasActiveUnexemptLocalKb
            && !needsCombatRangeApproach
            && !isSoftChoreographyDrift
            && coordAllowCalmWalk
            && positionalState == PositionalExecutionState.CommittedWalk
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
            if (hasActiveMechanicOrConstraint)
                goal = meleeApproachTuckActive ? tuckedMeleeGoal : defaultCombatGoal;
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
            else if (hasActiveAvoidanceContext)
            {
                var avoidanceBaseGoal = meleeApproachTuckActive ? tuckedMeleeGoal : defaultCombatGoal;
                goal = avoidanceBaseGoal.Kind == GoalKind.PositionalSector
                    ? GoalSpec.CreateMeleeTargetRing(
                        avoidanceBaseGoal.TargetPosition,
                        avoidanceBaseGoal.MinRangeYalms,
                        avoidanceBaseGoal.MaxRangeYalms,
                        avoidanceBaseGoal.UptimeWeight) with
                    {
                        SoftMarginYalms = avoidanceBaseGoal.SoftMarginYalms,
                        EdgeSoftWeight = avoidanceBaseGoal.EdgeSoftWeight
                    }
                    : avoidanceBaseGoal;
            }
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

        var centerDriftFutureCount = TacticalPlannerRuntime.CollectFutureHazards(
            sink.FutureHazards,
            activeHazards,
            nowSec,
            _mergedFutureHazardsScratch);
        var centerDriftFutureHazards = _mergedFutureHazardsScratch.AsSpan(0, centerDriftFutureCount);
        var activeBranchMaskForCenterDrift = (byte)(sink.ActiveBranchMask | choreographyBranchMask);
        var leavingDungeonArena = !hasValidTarget
            && goal.Kind == GoalKind.None
            && !sink.HasGoal && !hasSlotGoal && !goalIsMandatory
            && !hasActiveUnexemptLocalKb && !movementSuppressedNow
            && !facingPreLockActive && !sink.ForbiddenDirectionsActive
            && IsPartyLeavingDungeonArena(in frame, in arena, playerXZ, requireBossGone: !playerWithinArena);
        if (!hasValidTarget
            && playerWithinArena
            && !leavingDungeonArena
            && goal.Kind == GoalKind.None
            && settings.Enabled
            && settings.ControlMovement
            && !isCombatStopped
            && !isCombatPaused
            && IsUpcomingWindowSafeForCenterDrift(
                in domain,
                playerXZ,
                activeHazards,
                centerDriftFutureHazards,
                _nextStageSlotDeadlines.AsSpan(0, _nextStageSlotCount),
                nowSec,
                settings.Coop.SafetyMarginYalms,
                settings.Coop.SnapshotCushionSec,
                hasSinkGoal: sink.HasGoal,
                hasSlotGoal: hasSlotGoal,
                goalIsMandatory: goalIsMandatory,
                in hardConstraints,
                activeBranchMask: activeBranchMaskForCenterDrift,
                movementSuppressed: movementSuppressedNow,
                stillnessActive: effectiveStillness.IsActive,
                facingPreLockActive: facingPreLockActive,
                forbiddenDirectionsActive: sink.ForbiddenDirectionsActive,
                hasActiveUnexemptLocalKb: hasActiveUnexemptLocalKb,
                isUserManualOverride: isUserManualOverride,
                inPostManualSettle: inPostManualSettle,
                isInsideActiveStationAnchor: isInsideActiveStationAnchor,
                isCastingOutsideSlidecast: isCastingOutsideSlidecast,
                isMovementCancellingChannelActive: isMovementCancellingChannelActive,
                holdPolicyMode: holdPolicyMode,
                stochasticWindowHorizonMs: frame.WorldHints.CasterMobility.StochasticWindowHorizonMs,
                out var centerDriftDeadbandYalms))
        {
            goal = GoalSpec.CreatePointAnchor(domain.Arena.Center, deadbandYalms: centerDriftDeadbandYalms, anchorWeight: 1.0f);
            effectiveGoal = goal;
            isSoftChoreographyDrift = true;
        }

        // 10. 构造法系下一步读条承诺与非平面遍历状态快照。
        CasterMoveCommitment commitment = default;
        var hasCommitment = _moveCommitment is not null
            && isTurretMode
            && _moveCommitment.TryGetLatest(nowMs, out commitment)
            && commitment.IsValid;

        // v3 纯前瞻只读“下一发读条”预告：仅在无已受理承诺、当前未读条、无排队硬读条时作为求解器前瞻提示；
        // 不写 CasterMoveCommitment、不给滑步信用、不把 IsCasting 置真（不证明已停稳）。
        var outlookPreview = default(OutlookCastPreview);
        var hasOutlookPreview = false;
        if (!hasCommitment
            && !isCasting
            && !hasPendingQueuedHardcast
            && ResolveOutlookPreviewChannel() is { } previewChannel
            && previewChannel.TryGetLatest(nowMs, out outlookPreview)
            && outlookPreview.IsValid
            && outlookPreview.CastTimeMs > 0
            && outlookPreview.TargetObjectId == (frame.CurrentTarget.ObjectId ?? 0UL))
        {
            hasOutlookPreview = true;
        }
        LastHasOutlookCastPreview = hasOutlookPreview;
        LastOutlookCastPreview = hasOutlookPreview ? outlookPreview : default;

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
            NextCastDurationSec = hasCommitment
                ? Math.Max(0, commitment.PlannedNextCastMs) / 1000f
                : hasOutlookPreview ? outlookPreview.CastTimeMs / 1000f : null,
            NextCastSlidecastEligible = hasCommitment && commitment.RequestSlidecastAdvance,
            StopFlushMarginSec = hasCommitment && commitment.StopFlushMarginMs > 0
                ? commitment.StopFlushMarginMs / 1000f
                : hasOutlookPreview && outlookPreview.StopFlushMarginMs > 0
                    ? outlookPreview.StopFlushMarginMs / 1000f
                    : 0f,
            TraversalState = traversalState
        };

        // 11. 汇总求解器战斗输出价值场与纯位移返场标志。
        var isMobilityReEngageOnly = !hasActiveAvoidanceContext
            && !needsCombatRangeApproach
            && !isSoftChoreographyDrift
            && !needsCalmPositionalSteer
            && needsReEngageMobility;
        var futureOnlySuppressPositional = !hasActiveMechanicOrConstraint
            && hasActiveAvoidanceContext
            && !needsCalmPositionalSteer
            && !directionalParryActive
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee;
        var baseAvoidanceCombatValue = meleeApproachTuckActive ? tuckedMeleeCombatValue : effectiveCombatValue;
        var solverCombatValue = hasActiveAvoidanceContext
            ? (futureOnlySuppressPositional
                ? baseAvoidanceCombatValue with { BasePositionalWeight = 0f, SecondaryPositionalWeight = 0f }
                : baseAvoidanceCombatValue)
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
        LastPositionalExecutionState = positionalState;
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
            ThinIceLocked = thinIceLocked,
            ThinIceLandingXZ = thinIceLandingXZ,
            MisdirectionActive = misdirectionActive,
            MisdirectionIsSpinning = misdirectionIsSpinning,
            MisdirectionPointerAngleRad = misdirectionPointerAngleRad,
            EffectiveStillness = effectiveStillness,
            MergedHazardCount = _mergedHazardCount,
            ResolvedHazardCount = _resolvedHazardCount,
            NextStageSlotCount = _nextStageSlotCount,
            ForbiddenArcCount = _forbiddenArcCount,
            TargetInAttackRing = targetInAttackRing,
            MeleeApproachTuckActive = meleeApproachTuckActive,
            HasActiveMobilityLease = mobilityLease.IsActive && !mobilityLease.IsExpiredAt(nowMs),
            ActiveMobilityLease = mobilityLease,
            IsCombatRangeApproach = needsCombatRangeApproach,
            IsSoftChoreographyDrift = isSoftChoreographyDrift,
            AllowDungeonExitIdle = !playerWithinArena && leavingDungeonArena,
            Choreography = choreography,
            HasChoreographyBranchRegions = hasChoreographyBranchRegions,
            ChoreographyBranchRegions = choreographyBranchRegions,
            ChoreographyBranchMask = choreographyBranchMask,
            IsMobilityReEngageOnly = isMobilityReEngageOnly,
            HasRecentMobilityAction = hasRecentMobilityAction,
            IsCalmPositionalSteer = needsCalmPositionalSteer,
            IsMovementCancellingChannelActive = isMovementCancellingChannelActive,
            MeleePositionalFeedback = meleePositionalFeedback,
            PositionalExecutionState = positionalState,
            MechanicsWillWalkWhenDue = mechanicsWillWalkWhenDue,
            FacingGate = _facingGate,
            HasOutlookCastPreview = hasOutlookPreview,
            OutlookCastPreview = hasOutlookPreview ? outlookPreview : default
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
