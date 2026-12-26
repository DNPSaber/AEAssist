using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.TargetSelector;

namespace AEAssist4.Mechanics;

/// <summary>Origin source classification for an active hazard primitive.</summary>
public enum HazardSourceKind : byte
{
    /// <summary>Emitted by a pure C# ECS encounter blueprint.</summary>
    Declarative = 0,
    /// <summary>Emitted by a custom C# encounter script.</summary>
    Script = 1,
    /// <summary>Sensed automatically from an entity cast.</summary>
    AutoCast = 2,
    /// <summary>Sensed automatically from a generic combat event.</summary>
    AutoEvent = 3
}

/// <summary>Lightweight diagnostic metadata paired with a <see cref="HazardPrimitive"/>.</summary>
public readonly record struct HazardMetadata(uint ActionId, uint RuleId, HazardSourceKind Source);

/// <summary>遍历状态位与游戏内 StatusId 的绑定条目（零堆分配）。</summary>
public readonly record struct TraversalStateBinding(TraversalStateMask State, uint StatusId);

/// <summary>
/// Zero-allocation frame-local <see cref="IMechanicSink"/> collecting pure C# ECS blueprint and encounter script outputs:
/// hazards, arena bounds, goals, facing locks / special modes, combat hints (raidwide / tank buster / cleanse masks),
/// priority target recommendations, sprint windows, and radar markers.
/// </summary>
public sealed class EncounterMechanicSink : IMechanicSink, IMechanicPriorityTargetSource
{
    /// <summary>单帧最多保留的优先目标数量（零堆分配固定容量）。</summary>
    public const int MaxPriorityTargets = 16;
    private const int MaxDirectionalParries = 8;
    /// <summary>Maximum knockback specs retained per frame.</summary>
    public const int MaxKnockbacks = 8;
    /// <summary>Maximum gaze specs retained per frame.</summary>
    public const int MaxGazes = 8;
    private const int MaxForcedMarches = 4;
    private const int MaxTemporalAnchors = 4;
    /// <summary>Maximum engine-owned action IDs tracked for per-ID Layer A suppression.</summary>
    public const int MaxEngineOwnedActionIds = 256;
    private const int MaxKnownRaidwideActionIds = 64;
    private const float KnownRaidwideGraceSec = 4.0f;
    private const int MaxActiveTankBusterTargets = 8;
    private const float TankBusterTargetGraceSec = 1.5f;
    private const int MaxCoupledBands = 8;
    private const int MaxCloneProjections = 8;
    private const int MaxDebuffWaves = 8;
    private const int MaxTrailingWaves = 8;
    /// <summary>单帧最多保留的离散平台岛屿数量。</summary>
    public const int MaxPlatformIslands = TacticalInputSlot.MaxPlatformIslands;
    /// <summary>单帧最多保留的非平面交互物数量。</summary>
    public const int MaxAffordances = TacticalInputSlot.MaxAffordances;
    private const int MaxStateBindings = 16;
    /// <summary>单帧最多保留的禁止攻击目标数量。</summary>
    public const int MaxForbiddenTargets = 16;
    /// <summary>单帧最多保留的任意禁止朝向弧段数量。</summary>
    public const int MaxForbiddenFacingArcs = 8;
    /// <summary>单帧最多保留的后续波次未来前瞻威胁数量。</summary>
    public const int MaxFutureHazards = TacticalInputSlot.MaxFutureHazards;
    private const int MaxTrailingWaveStepsEmitted = 6;
    private const float TrailingWavePreSnapshotSec = 0.35f;
    private const float TrailingWavePostHitSec = 0.15f;

    private readonly HazardPrimitive[] _hazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _hazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _futureHazards = new HazardPrimitive[MaxFutureHazards];
    private readonly RadarMarkerSpec[] _radarMarkers = new RadarMarkerSpec[32];
    private readonly SlotAssignmentSpec[] _slotAssignments = new SlotAssignmentSpec[8];
    private readonly KinematicsSpec[] _knockbacks = new KinematicsSpec[MaxKnockbacks];
    private readonly KinematicsSpec[] _gazes = new KinematicsSpec[MaxGazes];
    private readonly KinematicsSpec[] _forcedMarches = new KinematicsSpec[MaxForcedMarches];
    private readonly TemporalAnchorSpec[] _temporalAnchors = new TemporalAnchorSpec[MaxTemporalAnchors];
    private readonly CoupledBandSpec[] _coupledBands = new CoupledBandSpec[MaxCoupledBands];
    private readonly CloneProjectionSpec[] _cloneProjections = new CloneProjectionSpec[MaxCloneProjections];
    private readonly DebuffWaveSpec[] _debuffWaves = new DebuffWaveSpec[MaxDebuffWaves];
    private readonly TrailingWaveSpec[] _trailingWaves = new TrailingWaveSpec[MaxTrailingWaves];
    private readonly uint[] _engineOwnedActionIds = new uint[MaxEngineOwnedActionIds];
    private readonly uint[] _engineOwnedHeadmarkerIds = new uint[MaxEngineOwnedActionIds];
    private readonly uint[] _engineOwnedTetherIds = new uint[MaxEngineOwnedActionIds];
    private const int MaxKnownSpreadActionIds = 16;
    private const int MaxRecentAvoidableHazardActionIds = 64;
    private const int MaxActiveScriptHazardOwners = 32;
    private readonly uint[] _knownRaidwideActionIds = new uint[MaxKnownRaidwideActionIds];
    private readonly float[] _knownRaidwideExpirySec = new float[MaxKnownRaidwideActionIds];
    private readonly uint[] _knownSpreadActionIds = new uint[MaxKnownSpreadActionIds];
    private readonly ulong[] _knownSpreadOwnerIds = new ulong[MaxKnownSpreadActionIds];
    private readonly float[] _knownSpreadExpirySec = new float[MaxKnownSpreadActionIds];
    private readonly uint[] _recentAvoidableHazardActionIds = new uint[MaxRecentAvoidableHazardActionIds];
    private readonly float[] _recentAvoidableHazardExpirySec = new float[MaxRecentAvoidableHazardActionIds];
    private readonly ulong[] _activeScriptHazardOwnerIds = new ulong[MaxActiveScriptHazardOwners];
    private readonly ulong[] _activeTankBusterTargetIds = new ulong[MaxActiveTankBusterTargets];
    private readonly float[] _activeTankBusterExpirySec = new float[MaxActiveTankBusterTargets];
    private float _expectedSoakExpirySec = float.NegativeInfinity;
    private readonly PlatformIslandSpec[] _platformIslands = new PlatformIslandSpec[MaxPlatformIslands];
    private readonly AffordanceSpec[] _affordances = new AffordanceSpec[MaxAffordances];
    private readonly TraversalStateBinding[] _stateBindings = new TraversalStateBinding[MaxStateBindings];
    private readonly PriorityTargetSpec[] _priorityTargets = new PriorityTargetSpec[MaxPriorityTargets];
    private readonly PriorityTargetSpec[] _forbiddenTargets = new PriorityTargetSpec[MaxForbiddenTargets];
    private readonly CombatHintSpec[] _directionalParries = new CombatHintSpec[MaxDirectionalParries];
    private readonly ForbiddenFacingArc[] _forbiddenFacingArcs = new ForbiddenFacingArc[MaxForbiddenFacingArcs];
    private BranchSafeRegionBuffer8 _branchRegions;
    private int _hazardCount;
    private int _futureHazardCount;
    private int _radarMarkerCount;
    private int _slotAssignmentCount;
    private int _knockbackCount;
    private int _gazeCount;
    private int _forcedMarchCount;
    private int _temporalAnchorCount;
    private int _coupledBandCount;
    private int _cloneProjectionCount;
    private int _debuffWaveCount;
    private int _trailingWaveCount;
    private int _engineOwnedActionIdCount;
    private int _engineOwnedHeadmarkerIdCount;
    private int _engineOwnedTetherIdCount;
    private int _knownRaidwideCount;
    private int _knownSpreadCount;
    private int _recentAvoidableHazardCount;
    private int _activeScriptHazardOwnerCount;
    private int _activeTankBusterTargetCount;
    private int _platformIslandCount;
    private int _affordanceCount;
    private int _stateBindingCount;
    private int _priorityTargetCount;
    private ulong _priorityTargetsFingerprint;
    private ulong _committedPriorityTargetsFingerprint;
    private ulong _committedPriorityTargetsGeneration;
    private int _forbiddenTargetCount;
    private int _directionalParryCount;
    private int _forbiddenFacingArcCount;
    private HazardSourceKind _activeSource = HazardSourceKind.Declarative;

    /// <summary>Current frame hazards emitted by the encounter engine/script.</summary>
    public ReadOnlySpan<HazardPrimitive> Hazards => _hazards.AsSpan(0, _hazardCount);

    /// <summary>Parallel diagnostic metadata for <see cref="Hazards"/>.</summary>
    public ReadOnlySpan<HazardMetadata> HazardMeta => _hazardMeta.AsSpan(0, _hazardCount);

    /// <summary>当前帧提交的后续波次（Stage +1/+2）未来前瞻威胁切片（零堆分配）。</summary>
    public ReadOnlySpan<HazardPrimitive> FutureHazards => _futureHazards.AsSpan(0, _futureHazardCount);

    /// <summary>当前帧提交的后续波次未来前瞻威胁数量。</summary>
    public int FutureHazardCount => _futureHazardCount;

    /// <summary>Current frame radar markers emitted by the encounter engine/script.</summary>
    public ReadOnlySpan<RadarMarkerSpec> RadarMarkers => _radarMarkers.AsSpan(0, _radarMarkerCount);

    /// <summary>Current frame slot assignments emitted by the encounter engine/script.</summary>
    public ReadOnlySpan<SlotAssignmentSpec> SlotAssignments => _slotAssignments.AsSpan(0, _slotAssignmentCount);

    /// <summary>Active knockback specs emitted this frame.</summary>
    public ReadOnlySpan<KinematicsSpec> Knockbacks => _knockbacks.AsSpan(0, _knockbackCount);

    /// <summary>Active gaze specs emitted this frame.</summary>
    public ReadOnlySpan<KinematicsSpec> Gazes => _gazes.AsSpan(0, _gazeCount);

    /// <summary>本帧发射的强制移动锁向规约集合。</summary>
    public ReadOnlySpan<KinematicsSpec> ForcedMarches => _forcedMarches.AsSpan(0, _forcedMarchCount);

    /// <summary>本帧发射的时间回返锚点规约集合。</summary>
    public ReadOnlySpan<TemporalAnchorSpec> TemporalAnchors => _temporalAnchors.AsSpan(0, _temporalAnchorCount);

    /// <summary>本帧发射的静止/热病/冻结/加速度炸弹急停时间窗。</summary>
    public StillnessWindowSpec StillnessWindow { get; private set; }

    /// <summary>静止保护窗受影响小队成员位掩码（空掩码表示全员或本机生效）。</summary>
    public PartyBitMask StillnessTargetPartyMask { get; private set; }

    /// <summary>Active coupled band specs emitted this frame.</summary>
    public ReadOnlySpan<CoupledBandSpec> CoupledBands => _coupledBands.AsSpan(0, _coupledBandCount);

    /// <summary>Active clone projection specs emitted this frame.</summary>
    public ReadOnlySpan<CloneProjectionSpec> CloneProjections => _cloneProjections.AsSpan(0, _cloneProjectionCount);

    /// <summary>Active debuff wave specs emitted this frame.</summary>
    public ReadOnlySpan<DebuffWaveSpec> DebuffWaves => _debuffWaves.AsSpan(0, _debuffWaveCount);

    /// <summary>Active trailing wave specs emitted this frame.</summary>
    public ReadOnlySpan<TrailingWaveSpec> TrailingWaves => _trailingWaves.AsSpan(0, _trailingWaveCount);

    /// <summary>Fixed-capacity table of engine-owned ActionIds used for per-ID Layer A suppression.</summary>
    public ReadOnlySpan<uint> EngineOwnedActionIds => _engineOwnedActionIds.AsSpan(0, _engineOwnedActionIdCount);

    /// <summary>Fixed-capacity table of engine-owned Headmarker IDs used for Layer A generic headmarker suppression.</summary>
    public ReadOnlySpan<uint> EngineOwnedHeadmarkerIds => _engineOwnedHeadmarkerIds.AsSpan(0, _engineOwnedHeadmarkerIdCount);

    /// <summary>Fixed-capacity table of engine-owned Tether IDs used for Layer A generic tether suppression.</summary>
    public ReadOnlySpan<uint> EngineOwnedTetherIds => _engineOwnedTetherIds.AsSpan(0, _engineOwnedTetherIdCount);

    /// <summary>已声明全屏伤害（Raidwide）且未过期缓冲窗口的技能 ActionId 切片（零堆分配）。</summary>
    public ReadOnlySpan<uint> KnownRaidwideActionIds => _knownRaidwideActionIds.AsSpan(0, _knownRaidwideCount);

    /// <summary>已声明为实体系圆圈（供受击追踪器按小队归属识别分散圈）且未过期的技能 ActionId 切片（零堆分配）。</summary>
    public ReadOnlySpan<uint> KnownSpreadActionIds => _knownSpreadActionIds.AsSpan(0, _knownSpreadCount);

    /// <summary>与 <see cref="KnownSpreadActionIds"/> 一一对应的归属实体 ID 切片（零堆分配）。</summary>
    public ReadOnlySpan<ulong> KnownSpreadOwnerIds => _knownSpreadOwnerIds.AsSpan(0, _knownSpreadCount);

    /// <summary>近期通过 <see cref="SubmitHazard"/> 提交过的可躲避伤害危险技能 ActionId 切片（防止活跃分摊窗误吞并发可躲避 AoE 吃伤）。</summary>
    public ReadOnlySpan<uint> RecentAvoidableHazardActionIds => _recentAvoidableHazardActionIds.AsSpan(0, _recentAvoidableHazardCount);

    /// <summary>当前或刚结算完是否处于脚本声明的分摊/直线分摊/必踩塔目标承伤窗口内。</summary>
    public bool IsExpectedSoakActive(float nowSec) => nowSec <= _expectedSoakExpirySec;

    /// <summary>当前帧脚本已提交危险的归属实体 ID 切片（零堆分配，供自动传感抑制重复头标避让圈）。</summary>
    public ReadOnlySpan<ulong> ActiveScriptHazardOwnerIds => _activeScriptHazardOwnerIds.AsSpan(0, _activeScriptHazardOwnerCount);

    /// <summary>当前活跃或刚结算的脚本 TankBuster 目标实体 ID 切片（零堆分配，供自动传感抑制未注册的死刑头标假 5y 圆）。</summary>
    public ReadOnlySpan<ulong> ActiveTankBusterTargetIds => _activeTankBusterTargetIds.AsSpan(0, _activeTankBusterTargetCount);

    /// <summary>当前帧脚本已声明的分摊/直线分摊目标实体 ID（0 表示无活跃分摊目标，供自动传感抑制冲突头标避让圈）。</summary>
    public ulong ActiveStackGoalTargetId { get; private set; }

    /// <summary>当前帧提交的离散平台岛屿集合（零堆分配）。</summary>
    public ReadOnlySpan<PlatformIslandSpec> PlatformIslands => _platformIslands.AsSpan(0, _platformIslandCount);

    /// <summary>当前帧提交的非平面交互物集合（零堆分配）。</summary>
    public ReadOnlySpan<AffordanceSpec> Affordances => _affordances.AsSpan(0, _affordanceCount);

    /// <summary>当前帧注册的遍历状态与 StatusId 绑定集合（零堆分配）。</summary>
    public ReadOnlySpan<TraversalStateBinding> StateBindings => _stateBindings.AsSpan(0, _stateBindingCount);

    /// <summary>Active stochastic branch safe regions (fixed length 8).</summary>
    public ReadOnlySpan<BranchSafeRegion> BranchRegions => _branchRegions;

    /// <summary>Current unresolved stochastic branch bitmask (bit b corresponds to branch b).</summary>
    public byte ActiveBranchMask { get; private set; }

    /// <summary>Whether a stochastic branch has explicitly collapsed/resolved (distinguishes branch 0 from unresolved).</summary>
    public bool HasResolvedBranch { get; private set; }

    /// <summary>Collapsed/resolved stochastic branch identifier (valid only when <see cref="HasResolvedBranch"/> is true).</summary>
    public byte ResolvedBranchId { get; private set; }

    /// <summary>Whether any arena bounds were submitted this frame.</summary>
    public bool HasArenaBounds { get; private set; }

    /// <summary>Latest arena bounds emitted this frame.</summary>
    public ArenaBounds ArenaBounds { get; private set; } = ArenaBounds.CreateUnbounded();

    /// <summary>Whether any explicit goal hint was submitted this frame.</summary>
    public bool HasGoal { get; private set; }

    /// <summary>Latest goal specification emitted this frame.</summary>
    public GoalSpec Goal { get; private set; } = GoalSpec.None();

    /// <summary>显式目标规约的绝对截止时刻（秒；无截止时为正无穷）。</summary>
    public float GoalDeadlineSec { get; private set; } = float.PositiveInfinity;

    /// <summary>Whether the submitted goal is mandatory (stack/spread/tower/move-to).</summary>
    public bool GoalIsMandatory { get; private set; }

    /// <summary>Original goal hint kind submitted this frame.</summary>
    public GoalHintKind LastGoalHintKind { get; private set; }

    /// <summary>Locked facing direction (radians) emitted by gaze/forced-march/return mechanics.</summary>
    public float? LockedFacingRad { get; private set; }

    /// <summary>Whether actions should be suppressed (pyretic/freezing).</summary>
    public bool SuppressActions { get; private set; }

    /// <summary>Whether target-facing actions should be suppressed (gaze).</summary>
    public bool SuppressTargetFacingActions { get; private set; }

    /// <summary>Imminent special mode (pyretic/no-movement/freezing).</summary>
    public WorldSpecialMode ImminentSpecialMode { get; private set; }

    /// <summary>Whether forbidden directions (gaze) are active.</summary>
    public bool ForbiddenDirectionsActive { get; private set; }

    /// <summary>Whether an upcoming sprint window was requested.</summary>
    public bool WantSprint { get; private set; }

    /// <summary>Seconds until the next raidwide impact.</summary>
    public float? NextRaidwideInSec { get; private set; }

    /// <summary>距离下次自身必吃伤害（自身点名分散/必承伤分摊）的剩余秒数（无预警时为 null）。</summary>
    public float? NextPersonalDamageInSec { get; private set; }

    /// <summary>Seconds until the next tank buster impact.</summary>
    public float? NextTankBusterInSec { get; private set; }

    /// <summary>Seconds until the next knockback impact.</summary>
    public float? NextKnockbackInSec { get; private set; }

    /// <summary>Seconds until the next tank swap hint.</summary>
    public float? NextTankSwapInSec { get; private set; }

    /// <summary>Seconds until the next interrupt hint.</summary>
    public float? NextInterruptInSec { get; private set; }

    /// <summary>Seconds until the next enemy dispel hint.</summary>
    public float? NextDispelInSec { get; private set; }

    /// <summary>Seconds until the next directional parry warning.</summary>
    public float? NextDirectionalParryInSec { get; private set; }

    /// <summary>Seconds until the next heal check / doom-to-full hint.</summary>
    public float? NextHealCheckInSec { get; private set; }

    /// <summary>Seconds until the next generic mitigation hint.</summary>
    public float? NextMitigationInSec { get; private set; }

    /// <summary>Bitmask of party slots requiring cleanse/Esuna.</summary>
    public byte ShouldCleanseMask { get; private set; }

    /// <summary>Bitmask of party slots targeted by an imminent tank buster.</summary>
    public byte TankBusterPlayersMask { get; private set; }

    /// <summary>Bitmask of party slots targeted by a heal check.</summary>
    public byte HealCheckPlayersMask { get; private set; }

    /// <summary>Latest priority target recommendation emitted this frame (highest-priority slot).</summary>
    public PriorityTargetSpec? PriorityTarget => _priorityTargetCount > 0 ? _priorityTargets[0] : null;

    /// <summary>当前帧激活的优先目标数量（0..16）。</summary>
    public int PriorityTargetCount => _priorityTargetCount;

    /// <summary>按优先级降序排列的只读优先目标集合（零堆分配）。</summary>
    public ReadOnlySpan<PriorityTargetSpec> PriorityTargets => _priorityTargets.AsSpan(0, _priorityTargetCount);

    /// <summary>按索引读取只读优先目标规约。</summary>
    public PriorityTargetSpec GetPriorityTarget(int index)
    {
        if ((uint)index >= (uint)_priorityTargetCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        return _priorityTargets[index];
    }

    /// <summary>优先目标表内容指纹（空表为 0；同内容跨帧保持不变，新增/移除/改权即变化）。</summary>
    public ulong PriorityTargetsFingerprint => _priorityTargetsFingerprint;

    /// <summary>
    /// 优先目标表的跨帧状态代次（单调递增）：仅在当帧最终目标集与上一帧最终集合（<see cref="PriorityTargetsFingerprint"/>）
    /// 不同时递增；跨帧重复提交相同目标集合时保持不变。帧内细分变更请直接比较 <see cref="PriorityTargetsFingerprint"/>。
    /// </summary>
    public ulong PriorityTargetsGeneration =>
        _priorityTargetsFingerprint == _committedPriorityTargetsFingerprint
            ? _committedPriorityTargetsGeneration
            : _committedPriorityTargetsGeneration + 1UL;

    /// <summary>本帧是否禁止攻击所有敌对目标。</summary>
    public bool ForbidAllTargets { get; private set; }

    /// <summary>本帧发射的禁止攻击目标规约集合（零堆分配）。</summary>
    public ReadOnlySpan<PriorityTargetSpec> ForbiddenTargets => _forbiddenTargets.AsSpan(0, _forbiddenTargetCount);

    /// <summary>本帧发射的定向格挡/反击护盾提示集合（零堆分配）。</summary>
    public ReadOnlySpan<CombatHintSpec> DirectionalParries => _directionalParries.AsSpan(0, _directionalParryCount);

    /// <summary>本帧发射的任意禁止朝向弧段集合（零堆分配）。</summary>
    public ReadOnlySpan<ForbiddenFacingArc> ForbiddenFacingArcs => _forbiddenFacingArcs.AsSpan(0, _forbiddenFacingArcCount);

    private bool _hasCachedArenaBounds;
    private ArenaBoundsSpec _cachedArenaBoundsSpec;
    private ArenaBounds _cachedArenaBounds = ArenaBounds.CreateUnbounded();
    private float _nowSec;
    private float _timeOffsetSec;

    /// <summary>Sets the active source classification for subsequent submissions in this frame.</summary>
    public void SetActiveSource(HazardSourceKind source) => _activeSource = source;

    /// <summary>
    /// Sets the additive offset (<c>coordinatorNowSec - worldNowSec</c>) used to translate
    /// encounter-epoch timestamps into the coordinator clock epoch for the current frame.
    /// </summary>
    public void SetEncounterTimeOffset(float offsetSec) =>
        _timeOffsetSec = float.IsFinite(offsetSec) ? offsetSec : 0f;

    private float ShiftTime(float timeSec) =>
        float.IsFinite(timeSec) ? timeSec + _timeOffsetSec : timeSec;

    private float ShiftOptionalTime(float timeSec) =>
        timeSec > 0f && float.IsFinite(timeSec) ? timeSec + _timeOffsetSec : timeSec;

    /// <inheritdoc />
    public void RegisterOwnedActionId(uint actionId) => RegisterEngineOwnedActionId(actionId);

    /// <inheritdoc />
    public void RegisterOwnedHeadmarkerId(uint headmarkerId) => RegisterEngineOwnedHeadmarkerId(headmarkerId);

    /// <inheritdoc />
    public void RegisterOwnedTetherId(uint tetherId) => RegisterEngineOwnedTetherId(tetherId);

    /// <inheritdoc />
    public void SubmitLineOfSightShelter(in LineOfSightShelterSpec spec)
    {
        if (_hazardCount >= _hazards.Length)
            return;

        var prim = spec.ToHazardPrimitive();
        if (_timeOffsetSec != 0f)
        {
            prim = prim with
            {
                StartSec = ShiftTime(prim.StartSec),
                EndSec = ShiftTime(prim.EndSec),
                MotionRefSec = prim.IsMovingOrRotating ? ShiftTime(prim.MotionRefSec) : prim.MotionRefSec
            };
        }

        _hazards[_hazardCount] = prim;
        var actionId = spec.ActionId != 0u ? spec.ActionId : MatchRegisteredActionId(spec.Id);
        _hazardMeta[_hazardCount] = new HazardMetadata(actionId, spec.Id, _activeSource);
        _hazardCount++;
    }

    private uint MatchRegisteredActionId(uint ruleId)
    {
        if (ruleId == 0u)
            return 0u;
        for (var i = 0; i < _engineOwnedActionIdCount; i++)
        {
            if (_engineOwnedActionIds[i] == ruleId)
                return ruleId;
        }
        return 0u;
    }

    /// <summary>Registers a non-zero encounter-owned ActionId for per-ID suppression in Layer A sensing.</summary>
    public void RegisterEngineOwnedActionId(uint actionId)
    {
        if (actionId == 0u || _engineOwnedActionIdCount >= _engineOwnedActionIds.Length)
            return;

        for (var i = 0; i < _engineOwnedActionIdCount; i++)
        {
            if (_engineOwnedActionIds[i] == actionId)
                return;
        }

        _engineOwnedActionIds[_engineOwnedActionIdCount++] = actionId;
    }

    /// <summary>Clears all registered encounter-owned ActionIds.</summary>
    public void ClearEngineOwnedActionIds()
    {
        _engineOwnedActionIdCount = 0;
        _engineOwnedHeadmarkerIdCount = 0;
        _engineOwnedTetherIdCount = 0;
    }

    /// <summary>查询指定 ActionId 是否已被当前帧机制模块认领。</summary>
    public bool ContainsOwnedActionId(uint actionId)
    {
        if (actionId == 0u)
            return false;
        for (var i = 0; i < _engineOwnedActionIdCount; i++)
        {
            if (_engineOwnedActionIds[i] == actionId)
                return true;
        }
        return false;
    }

    /// <summary>Registers a non-zero encounter-owned Headmarker ID for generic headmarker suppression.</summary>
    public void RegisterEngineOwnedHeadmarkerId(uint headmarkerId)
    {
        if (headmarkerId == 0u || _engineOwnedHeadmarkerIdCount >= _engineOwnedHeadmarkerIds.Length)
            return;

        for (var i = 0; i < _engineOwnedHeadmarkerIdCount; i++)
        {
            if (_engineOwnedHeadmarkerIds[i] == headmarkerId)
                return;
        }

        _engineOwnedHeadmarkerIds[_engineOwnedHeadmarkerIdCount++] = headmarkerId;
    }

    /// <summary>Registers a non-zero encounter-owned Tether ID for generic tether suppression.</summary>
    public void RegisterEngineOwnedTetherId(uint tetherId)
    {
        if (tetherId == 0u || _engineOwnedTetherIdCount >= _engineOwnedTetherIds.Length)
            return;

        for (var i = 0; i < _engineOwnedTetherIdCount; i++)
        {
            if (_engineOwnedTetherIds[i] == tetherId)
                return;
        }

        _engineOwnedTetherIds[_engineOwnedTetherIdCount++] = tetherId;
    }

    /// <summary>Stores a safe region descriptor for a stochastic branch (0..7).</summary>
    public void SubmitBranchSafeRegion(in BranchSafeRegion region)
    {
        if (region.BranchId < TacticalInputSlot.MaxBranches)
            _branchRegions[region.BranchId] = region;
    }

    /// <inheritdoc />
    public void SubmitPlatformIsland(in PlatformIslandSpec spec)
    {
        var shifted = _timeOffsetSec == 0f
            ? spec
            : spec with { CollapseAtSec = ShiftOptionalTime(spec.CollapseAtSec) };

        for (var i = 0; i < _platformIslandCount; i++)
        {
            if (_platformIslands[i].IslandId == shifted.IslandId)
            {
                _platformIslands[i] = shifted;
                return;
            }
        }

        if (_platformIslandCount < _platformIslands.Length)
            _platformIslands[_platformIslandCount++] = shifted;
    }

    /// <inheritdoc />
    public void SubmitAffordance(in AffordanceSpec spec)
    {
        var shifted = _timeOffsetSec == 0f
            ? spec
            : spec with
            {
                ValidFromSec = ShiftOptionalTime(spec.ValidFromSec),
                ValidUntilSec = ShiftOptionalTime(spec.ValidUntilSec)
            };

        if (shifted.Id != 0u)
        {
            for (var i = 0; i < _affordanceCount; i++)
            {
                if (_affordances[i].Id == shifted.Id)
                {
                    _affordances[i] = shifted;
                    return;
                }
            }
        }

        if (_affordanceCount < _affordances.Length)
            _affordances[_affordanceCount++] = shifted;
    }

    /// <inheritdoc />
    public void RegisterStateBinding(TraversalStateMask state, uint statusId)
    {
        if (state == TraversalStateMask.None || statusId == 0u)
            return;

        for (var i = 0; i < _stateBindingCount; i++)
        {
            if (_stateBindings[i].State == state && _stateBindings[i].StatusId == statusId)
                return;
        }

        if (_stateBindingCount < _stateBindings.Length)
            _stateBindings[_stateBindingCount++] = new TraversalStateBinding(state, statusId);
    }

    /// <summary>Clears all frame-local buffers before calling Emit/ProcessFrame.</summary>
    public void BeginFrame(float nowSec)
    {
        if (nowSec <= 0f || nowSec < _nowSec - 1f)
        {
            _knownRaidwideCount = 0;
            _knownSpreadCount = 0;
            _recentAvoidableHazardCount = 0;
            _activeTankBusterTargetCount = 0;
            _expectedSoakExpirySec = float.NegativeInfinity;
        }
        else
        {
            var r = 0;
            while (r < _knownRaidwideCount)
            {
                if (_knownRaidwideExpirySec[r] < nowSec)
                {
                    _knownRaidwideCount--;
                    _knownRaidwideActionIds[r] = _knownRaidwideActionIds[_knownRaidwideCount];
                    _knownRaidwideExpirySec[r] = _knownRaidwideExpirySec[_knownRaidwideCount];
                    continue;
                }

                r++;
            }

            var s = 0;
            while (s < _knownSpreadCount)
            {
                if (_knownSpreadExpirySec[s] < nowSec)
                {
                    _knownSpreadCount--;
                    _knownSpreadActionIds[s] = _knownSpreadActionIds[_knownSpreadCount];
                    _knownSpreadOwnerIds[s] = _knownSpreadOwnerIds[_knownSpreadCount];
                    _knownSpreadExpirySec[s] = _knownSpreadExpirySec[_knownSpreadCount];
                    continue;
                }

                s++;
            }

            var a = 0;
            while (a < _recentAvoidableHazardCount)
            {
                if (_recentAvoidableHazardExpirySec[a] < nowSec)
                {
                    _recentAvoidableHazardCount--;
                    _recentAvoidableHazardActionIds[a] = _recentAvoidableHazardActionIds[_recentAvoidableHazardCount];
                    _recentAvoidableHazardExpirySec[a] = _recentAvoidableHazardExpirySec[_recentAvoidableHazardCount];
                    continue;
                }

                a++;
            }

            var tb = 0;
            while (tb < _activeTankBusterTargetCount)
            {
                if (_activeTankBusterExpirySec[tb] < nowSec)
                {
                    _activeTankBusterTargetCount--;
                    _activeTankBusterTargetIds[tb] = _activeTankBusterTargetIds[_activeTankBusterTargetCount];
                    _activeTankBusterExpirySec[tb] = _activeTankBusterExpirySec[_activeTankBusterTargetCount];
                    continue;
                }

                tb++;
            }
        }

        _nowSec = nowSec;
        _timeOffsetSec = 0f;
        _hazardCount = 0;
        _futureHazardCount = 0;
        _radarMarkerCount = 0;
        _slotAssignmentCount = 0;
        _knockbackCount = 0;
        _gazeCount = 0;
        _forcedMarchCount = 0;
        _temporalAnchorCount = 0;
        StillnessWindow = default;
        StillnessTargetPartyMask = default;
        _coupledBandCount = 0;
        _cloneProjectionCount = 0;
        _debuffWaveCount = 0;
        _trailingWaveCount = 0;
        _engineOwnedActionIdCount = 0;
        _engineOwnedHeadmarkerIdCount = 0;
        _engineOwnedTetherIdCount = 0;
        _activeScriptHazardOwnerCount = 0;
        ActiveStackGoalTargetId = 0UL;
        _platformIslandCount = 0;
        _affordanceCount = 0;
        _stateBindingCount = 0;
        _forbiddenTargetCount = 0;
        ForbidAllTargets = false;
        _forbiddenFacingArcCount = 0;
        _branchRegions = default;
        ActiveBranchMask = 0;
        HasResolvedBranch = false;
        ResolvedBranchId = 0;
        _activeSource = HazardSourceKind.Declarative;
        HasArenaBounds = false;
        ArenaBounds = ArenaBounds.CreateUnbounded();
        HasGoal = false;
        Goal = GoalSpec.None();
        GoalDeadlineSec = float.PositiveInfinity;
        GoalIsMandatory = false;
        LastGoalHintKind = GoalHintKind.PointAnchor;
        LockedFacingRad = null;
        SuppressActions = false;
        SuppressTargetFacingActions = false;
        ImminentSpecialMode = WorldSpecialMode.None;
        ForbiddenDirectionsActive = false;
        WantSprint = false;
        NextRaidwideInSec = null;
        NextPersonalDamageInSec = null;
        NextTankBusterInSec = null;
        NextKnockbackInSec = null;
        NextTankSwapInSec = null;
        NextInterruptInSec = null;
        NextDispelInSec = null;
        NextDirectionalParryInSec = null;
        NextHealCheckInSec = null;
        NextMitigationInSec = null;
        ShouldCleanseMask = 0;
        TankBusterPlayersMask = 0;
        HealCheckPlayersMask = 0;
        if (_priorityTargetsFingerprint != _committedPriorityTargetsFingerprint)
        {
            _committedPriorityTargetsGeneration++;
            _committedPriorityTargetsFingerprint = _priorityTargetsFingerprint;
        }
        _priorityTargetCount = 0;
        _priorityTargetsFingerprint = 0UL;
        _directionalParryCount = 0;
    }

    /// <inheritdoc />
    public void SubmitHazard(in HazardSpec hazard)
    {
        if (_hazardCount >= _hazards.Length)
            return;

        if (_timeOffsetSec == 0f)
        {
            AddHazardCore(in hazard);
            return;
        }

        var shifted = hazard with
        {
            StartSec = ShiftTime(hazard.StartSec),
            EndSec = ShiftTime(hazard.EndSec),
            MotionRefSec = hazard.IsMovingOrRotating ? ShiftTime(hazard.MotionRefSec) : hazard.MotionRefSec,
            ActionEffectConfirmedAtSec = ShiftOptionalTime(hazard.ActionEffectConfirmedAtSec)
        };
        AddHazardCore(in shifted);
    }

    private void AddHazardCore(in HazardSpec hazard)
    {
        if (_hazardCount >= _hazards.Length)
            return;

        _hazards[_hazardCount] = hazard.ToPrimitive();
        var actionId = hazard.ActionId != 0u ? hazard.ActionId : MatchRegisteredActionId(hazard.Id);
        _hazardMeta[_hazardCount] = new HazardMetadata(actionId, hazard.Id, _activeSource);
        _hazardCount++;
        if (hazard.OwnerEntityId != 0UL)
            AddActiveScriptHazardOwner(hazard.OwnerEntityId);
        if (actionId != 0u && hazard.DangerWeight > 0f)
            RecordRecentAvoidableHazard(actionId, MathF.Max(hazard.EndSec, _nowSec) + 2.0f);
        if (actionId != 0u
            && hazard.Shape is HazardShape.Circle or HazardShape.Capsule
            && hazard.OwnerEntityId != 0UL)
            RecordKnownSpread(actionId, hazard.OwnerEntityId, MathF.Max(hazard.EndSec, _nowSec) + 1.5f);
    }

    /// <summary>提交后续波次（Stage +1/+2）的未来威胁，供多波 Cost-to-Go 前瞻与延迟位移校验使用（零堆分配）。</summary>
    public void SubmitFutureHazard(in HazardSpec hazard)
    {
        if (_futureHazardCount >= _futureHazards.Length)
            return;

        if (_timeOffsetSec == 0f)
        {
            _futureHazards[_futureHazardCount++] = hazard.ToPrimitive();
            return;
        }

        var shifted = hazard with
        {
            StartSec = ShiftTime(hazard.StartSec),
            EndSec = ShiftTime(hazard.EndSec),
            MotionRefSec = hazard.IsMovingOrRotating ? ShiftTime(hazard.MotionRefSec) : hazard.MotionRefSec,
            ActionEffectConfirmedAtSec = ShiftOptionalTime(hazard.ActionEffectConfirmedAtSec)
        };
        _futureHazards[_futureHazardCount++] = shifted.ToPrimitive();
    }

    /// <inheritdoc />
    public void SetArenaBounds(in ArenaBoundsSpec bounds)
    {
        HasArenaBounds = true;
        if (_hasCachedArenaBounds && _cachedArenaBoundsSpec.GeometricallyEquals(in bounds))
        {
            ArenaBounds = _cachedArenaBounds;
            return;
        }

        var built = bounds.ToArenaBounds();
        _cachedArenaBoundsSpec = bounds;
        _cachedArenaBounds = built;
        _hasCachedArenaBounds = true;
        ArenaBounds = built;
    }

    /// <inheritdoc />
    public void SubmitGoal(in GoalHintSpec goal)
    {
        if (_timeOffsetSec == 0f)
        {
            SetGoalCore(in goal);
            return;
        }

        var shifted = goal with
        {
            StartSec = ShiftTime(goal.StartSec),
            EndSec = ShiftTime(goal.EndSec)
        };
        SetGoalCore(in shifted);
    }

    private void SetGoalCore(in GoalHintSpec goal)
    {
        HasGoal = true;
        GoalIsMandatory = goal.IsMandatory;
        var requiresExactOccupancy = goal.RequiresExactOccupancy ?? true;
        LastGoalHintKind = goal.Kind;
        GoalDeadlineSec = goal.EndSec > 0f && float.IsFinite(goal.EndSec)
            ? goal.EndSec
            : float.PositiveInfinity;
        if (goal.Kind is GoalHintKind.StackOnAlly or GoalHintKind.LineStack
            || (goal.Kind == GoalHintKind.SoakDisk && goal.IsMandatory))
        {
            if (goal.Kind is GoalHintKind.StackOnAlly or GoalHintKind.LineStack && goal.TargetEntityId != 0UL)
                ActiveStackGoalTargetId = goal.TargetEntityId;
            var soakEnd = float.IsFinite(GoalDeadlineSec) ? MathF.Max(GoalDeadlineSec, _nowSec) : _nowSec;
            var expiry = soakEnd + 1.0f;
            if (expiry > _expectedSoakExpirySec)
                _expectedSoakExpirySec = expiry;
        }
        var deadline = float.IsFinite(GoalDeadlineSec) ? GoalDeadlineSec : 0f;
        Goal = (goal.Kind switch
        {
            GoalHintKind.SoakDisk => GoalSpec.CreateSoakDisk(goal.TargetXZ, MathF.Max(0.5f, goal.RadiusYalms), goal.Weight > 0f ? goal.Weight : 12f),
            GoalHintKind.StackOnAlly => GoalSpec.CreateStackDisk(
                goal.TargetXZ,
                MathF.Max(1.0f, goal.RadiusYalms),
                soakWeight: goal.Weight > 0f ? goal.Weight : 8f,
                targetEntityId: goal.TargetEntityId),
            GoalHintKind.LineStack => GoalSpec.CreateLineStackCorridor(
                goal.OriginXZ,
                goal.TargetXZ,
                MathF.Max(1.0f, goal.RadiusYalms),
                goal.LengthYalms,
                goal.MinAlongYalms > 0f ? goal.MinAlongYalms : 1.5f,
                soakWeight: goal.Weight > 0f ? goal.Weight : 8f,
                targetEntityId: goal.TargetEntityId),
            GoalHintKind.StayOutside => GoalSpec.CreateStayOutside(
                goal.TargetXZ,
                MathF.Max(0.5f, goal.RadiusYalms),
                weight: goal.Weight > 0f ? goal.Weight : 8f,
                targetEntityId: goal.TargetEntityId),
            GoalHintKind.FollowNpc => GoalSpec.CreateNpcOracleGoal(
                goal.TargetXZ,
                oracleWeight: goal.Weight > 0f ? goal.Weight : 0.35f,
                deadbandYalms: goal.DeadbandYalms > 0f ? goal.DeadbandYalms : 2.0f),
            _ => GoalSpec.CreatePointAnchor(
                goal.TargetXZ,
                goal.DeadbandYalms > 0f ? goal.DeadbandYalms : 0.35f,
                goal.Weight > 0f ? goal.Weight : 2.5f,
                requiresExactOccupancy: requiresExactOccupancy)
        }) with
        {
            DeadlineSec = deadline,
            RequiredIslandIdPlusOne = goal.RequiredIslandIdPlusOne,
            RequiredStateMask = goal.RequiredStateMask,
            ForbiddenStateMask = goal.ForbiddenStateMask
        };
    }

    /// <inheritdoc />
    public void SubmitSlotAssignment(in SlotAssignmentSpec assignment)
    {
        if (_slotAssignmentCount >= _slotAssignments.Length)
            return;

        _slotAssignments[_slotAssignmentCount++] = _timeOffsetSec == 0f
            ? assignment
            : assignment with { ResolveAtSec = ShiftTime(assignment.ResolveAtSec) };
    }

    /// <inheritdoc />
    public void SubmitCoupledBand(in CoupledBandSpec band)
    {
        var shifted = _timeOffsetSec == 0f
            ? band
            : band with
            {
                StartSec = ShiftTime(band.StartSec),
                EndSec = ShiftTime(band.EndSec)
            };

        if (_coupledBandCount < _coupledBands.Length)
            _coupledBands[_coupledBandCount++] = shifted;

        var startSec = shifted.EndSec > shifted.StartSec ? shifted.StartSec : _nowSec;
        var endSec = shifted.EndSec > startSec ? shifted.EndSec : startSec + 1.0f;
        var snapshotStartSec = MathF.Max(_nowSec, endSec - 0.35f);
        var dangerWeight = shifted.Weight > 0f ? shifted.Weight : 1f;

        var radius = shifted.Kind switch
        {
            CoupledBandKind.AllyCrystalMinkowski => shifted.ExclusionRadiusYalms > 0f
                ? shifted.ExclusionRadiusYalms
                : MathF.Max(0f, shifted.MinDistanceYalms),
            CoupledBandKind.ExtremumBait => MathF.Max(shifted.ExclusionRadiusYalms, shifted.MinDistanceYalms),
            _ => MathF.Max(0f, shifted.MinDistanceYalms) + MathF.Max(0f, shifted.ExclusionRadiusYalms)
        };

        if (radius > 0.05f)
        {
            AddHazardCore(HazardSpec.Circle(
                shifted.AnchorXZ,
                radius,
                snapshotStartSec,
                endSec,
                certainty: HazardCertainty.DeterministicStatic,
                ownerEntityId: shifted.PartnerEntityId,
                id: shifted.RuleId,
                dangerWeight: dangerWeight));
        }

        if (shifted.Kind == CoupledBandKind.PairDistanceBand && shifted.MaxDistanceYalms > radius + 0.1f && !HasGoal)
        {
            SetGoalCore(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = shifted.AnchorXZ,
                RadiusYalms = shifted.MaxDistanceYalms,
                TargetEntityId = shifted.PartnerEntityId,
                Weight = dangerWeight,
                StartSec = startSec,
                EndSec = endSec,
                IsMandatory = false
            });
        }
    }

    /// <inheritdoc />
    public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor)
    {
        var shifted = _timeOffsetSec == 0f
            ? anchor
            : anchor with
            {
                ReturnAtSec = ShiftOptionalTime(anchor.ReturnAtSec),
                FreezeBeforeSec = ShiftOptionalTime(anchor.FreezeBeforeSec)
            };

        if (_temporalAnchorCount < _temporalAnchors.Length)
            _temporalAnchors[_temporalAnchorCount++] = shifted;

        if (shifted.HasFacingLock && float.IsFinite(shifted.LockFacingRad))
        {
            var lockDeadlineSec = shifted.FreezeBeforeSec > 0f && float.IsFinite(shifted.FreezeBeforeSec)
                ? shifted.FreezeBeforeSec
                : shifted.ReturnAtSec;
            if (IsWithinFacingPreLock(lockDeadlineSec, isReturnStun: true))
            {
                LockedFacingRad = shifted.LockFacingRad;
                SuppressTargetFacingActions = true;
                ForbiddenDirectionsActive = true;
            }
        }
    }

    /// <inheritdoc />
    public void SubmitCloneProjection(in CloneProjectionSpec clone)
    {
        var shifted = _timeOffsetSec == 0f
            ? clone
            : clone with { ResolveAtSec = ShiftTime(clone.ResolveAtSec) };

        if (_cloneProjectionCount < _cloneProjections.Length)
            _cloneProjections[_cloneProjectionCount++] = shifted;

        var ownerId = shifted.CloneEntityId != 0UL ? shifted.CloneEntityId : shifted.SourceEntityId;
        var id = unchecked((uint)(ownerId ^ (ownerId >> 32)) ^ 0x434C_0000u);
        var endSec = shifted.ResolveAtSec > _nowSec ? shifted.ResolveAtSec : _nowSec + 0.5f;
        var startSec = MathF.Max(_nowSec, endSec - 0.35f);

        AddHazardCore(new HazardSpec
        {
            Id = id,
            Shape = shifted.Shape,
            Certainty = HazardCertainty.DeterministicStatic,
            OriginXZ = shifted.OriginXZ,
            FacingRad = shifted.FacingRad,
            Param1 = MathF.Max(0f, shifted.Param1),
            Param2 = MathF.Max(0f, shifted.Param2),
            Param3 = MathF.Max(0f, shifted.Param3),
            OwnerEntityId = ownerId,
            TargetPartyMask = PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = 1f
        });
    }

    /// <inheritdoc />
    public void SubmitDebuffWave(in DebuffWaveSpec wave)
    {
        var shifted = _timeOffsetSec == 0f
            ? wave
            : wave with { ResolveAtSec = ShiftTime(wave.ResolveAtSec) };

        if (_debuffWaveCount < _debuffWaves.Length)
            _debuffWaves[_debuffWaveCount++] = shifted;

        var endSec = shifted.ResolveAtSec > _nowSec ? shifted.ResolveAtSec : _nowSec + 1.0f;
        var startSec = MathF.Max(_nowSec, endSec - 0.35f);

        if (shifted.CleanseRequired)
            ShouldCleanseMask |= (byte)(shifted.AffectedPartyMask.Bits & 0xFFu);

        if (shifted.RequiresSpread && shifted.RadiusYalms > 0f)
        {
            AddHazardCore(HazardSpec.Circle(
                shifted.TargetXZ,
                shifted.RadiusYalms,
                startSec,
                endSec,
                certainty: HazardCertainty.DeterministicStatic,
                id: shifted.WaveId,
                dangerWeight: 1f,
                targetPartyMask: shifted.AffectedPartyMask));
        }

        if (shifted.RequiresStack && !HasGoal)
        {
            SetGoalCore(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = shifted.TargetXZ,
                RadiusYalms = MathF.Max(1.0f, shifted.RadiusYalms),
                TargetPartyMask = shifted.AffectedPartyMask,
                Weight = 5f,
                StartSec = startSec,
                EndSec = endSec,
                IsMandatory = true
            });
        }
    }

    /// <inheritdoc />
    public void SubmitTrailingWave(in TrailingWaveSpec wave)
    {
        var shifted = _timeOffsetSec == 0f
            ? wave
            : wave with
            {
                FirstHitAtSec = ShiftTime(wave.FirstHitAtSec),
                ActionEffectConfirmedAtSec = ShiftOptionalTime(wave.ActionEffectConfirmedAtSec)
            };

        if (_trailingWaveCount < _trailingWaves.Length)
            _trailingWaves[_trailingWaveCount++] = shifted;

        var steps = Math.Clamp(shifted.RemainingSteps, 0, MaxTrailingWaveStepsEmitted);
        if (steps <= 0 || shifted.RadiusYalms <= 0f)
            return;

        var dirLenSq = shifted.DirectionXZ.LengthSquared();
        var dir = dirLenSq > 1e-6f ? shifted.DirectionXZ / MathF.Sqrt(dirLenSq) : Vector2.UnitX;
        var radius = MathF.Max(0.5f, shifted.RadiusYalms);
        var interval = MathF.Max(0.05f, shifted.IntervalSec);
        var stepDist = MathF.Max(0f, shifted.StepDistanceYalms);
        var confirmedSec = shifted.ActionEffectConfirmedAtSec;

        for (var k = 0; k < steps && _hazardCount < _hazards.Length; k++)
        {
            var hitAtSec = shifted.FirstHitAtSec + (interval * k);
            if (confirmedSec > 0f && hitAtSec <= confirmedSec)
                continue;

            var endSec = hitAtSec + TrailingWavePostHitSec;
            if (endSec <= _nowSec)
                continue;

            var startSec = MathF.Max(_nowSec, hitAtSec - TrailingWavePreSnapshotSec);
            var center = shifted.OriginXZ + (dir * (stepDist * k));
            AddHazardCore(HazardSpec.Circle(
                center,
                radius,
                startSec,
                endSec,
                certainty: HazardCertainty.DeterministicStatic,
                id: unchecked(shifted.WaveId + (uint)k),
                dangerWeight: 1f,
                isTrailingWave: true,
                actionEffectConfirmedAtSec: confirmedSec,
                actionId: shifted.ActionId));
        }
    }

    /// <inheritdoc />
    public void SubmitKinematicsOverride(in KinematicsSpec kinematics)
    {
        var shifted = _timeOffsetSec == 0f
            ? kinematics
            : kinematics with
            {
                StartSec = ShiftTime(kinematics.StartSec),
                EndSec = ShiftTime(kinematics.EndSec)
            };

        switch (shifted.Kind)
        {
            case KinematicsKind.Gaze:
                ForbiddenDirectionsActive = true;
                if (IsWithinFacingPreLock(shifted.EndSec, isReturnStun: false))
                    SuppressTargetFacingActions = true;
                if (_gazeCount < _gazes.Length)
                    _gazes[_gazeCount++] = shifted;
                break;
            case KinematicsKind.ForcedMarch:
                if (_forcedMarchCount < _forcedMarches.Length)
                    _forcedMarches[_forcedMarchCount++] = shifted;
                if (float.IsFinite(shifted.DirectionRad) && IsWithinFacingPreLock(shifted.EndSec, isReturnStun: false))
                {
                    LockedFacingRad = shifted.DirectionRad;
                    SuppressTargetFacingActions = true;
                    ForbiddenDirectionsActive = true;
                }
                break;
            case KinematicsKind.Knockback:
                NextKnockbackInSec = MinPositive(NextKnockbackInSec, shifted.EndSec - _nowSec);
                if (_knockbackCount < _knockbacks.Length)
                    _knockbacks[_knockbackCount++] = shifted;
                break;
            case KinematicsKind.Pyretic:
                ImminentSpecialMode = WorldSpecialMode.Pyretic;
                SuppressActions = true;
                UpdateStillnessWindow(WorldSpecialMode.Pyretic, shifted.StartSec, shifted.EndSec, shifted.TargetPartyMask);
                break;
            case KinematicsKind.Freezing:
                // 冻结/冰花要求判定时持续移动，绝不误接入 StillnessWindow 或 SuppressActions。
                ImminentSpecialMode = WorldSpecialMode.Freezing;
                break;
            case KinematicsKind.Acceleration:
                if (ImminentSpecialMode == WorldSpecialMode.None)
                    ImminentSpecialMode = WorldSpecialMode.NoMovement;
                UpdateStillnessWindow(WorldSpecialMode.NoMovement, shifted.StartSec, shifted.EndSec, shifted.TargetPartyMask);
                break;
        }
    }

    private bool IsWithinFacingPreLock(float deadlineSec, bool isReturnStun)
    {
        if (deadlineSec <= 0f || !float.IsFinite(deadlineSec))
            return true;

        var preLockSec = LatencyBudgetModel.Default.ComputeFacingPreLockSec(isReturnStun);
        return _nowSec >= deadlineSec - preLockSec && _nowSec <= deadlineSec + 0.25f;
    }

    private void UpdateStillnessWindow(WorldSpecialMode mode, float startSec, float endSec, PartyBitMask targetPartyMask)
    {
        var effStart = float.IsFinite(startSec) && startSec > 0f ? startSec : _nowSec;
        var effEnd = float.IsFinite(endSec) && endSec > 0f
            ? MathF.Max(effStart, endSec)
            : effStart + 1.0f;

        if (!StillnessWindow.IsActive)
        {
            StillnessWindow = new StillnessWindowSpec
            {
                IsActive = true,
                Mode = mode,
                StartSec = effStart,
                ScheduledEndSec = effEnd,
                StatusRemovedOrResolved = false
            };
            StillnessTargetPartyMask = targetPartyMask;
            return;
        }

        var mergedMode = StillnessWindow.Mode == WorldSpecialMode.Pyretic
            ? StillnessWindow.Mode
            : mode;
        StillnessWindow = new StillnessWindowSpec
        {
            IsActive = true,
            Mode = mergedMode,
            StartSec = MathF.Min(StillnessWindow.StartSec, effStart),
            ScheduledEndSec = MathF.Max(StillnessWindow.ScheduledEndSec, effEnd),
            StatusRemovedOrResolved = false
        };
        if (StillnessTargetPartyMask.IsEmpty || targetPartyMask.IsEmpty)
            StillnessTargetPartyMask = default;
        else
            StillnessTargetPartyMask = new PartyBitMask(StillnessTargetPartyMask.Bits | targetPartyMask.Bits);
    }

    /// <inheritdoc />
    public void SubmitSprintWindow(in SprintWindowSpec sprintWindow)
    {
        WantSprint = true;
    }

    /// <inheritdoc />
    public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget)
    {
        if (priorityTarget.Kind == PriorityTargetKind.Forbidden)
        {
            if (priorityTarget.EntityId == 0UL && priorityTarget.DataId == 0u)
            {
                ForbidAllTargets = true;
                return;
            }

            for (var i = 0; i < _forbiddenTargetCount; i++)
            {
                if (_forbiddenTargets[i].EntityId == priorityTarget.EntityId
                    && _forbiddenTargets[i].DataId == priorityTarget.DataId)
                {
                    return;
                }
            }

            if (_forbiddenTargetCount < _forbiddenTargets.Length)
                _forbiddenTargets[_forbiddenTargetCount++] = priorityTarget;
            return;
        }

        // 同目标去重：EntityId 非零按 EntityId 去重，否则按 DataId 去重，保留更高优先级并维持降序排列。
        for (var i = 0; i < _priorityTargetCount; i++)
        {
            var sameTarget = priorityTarget.EntityId != 0UL
                ? _priorityTargets[i].EntityId == priorityTarget.EntityId
                : _priorityTargets[i].EntityId == 0UL && _priorityTargets[i].DataId == priorityTarget.DataId;
            if (!sameTarget)
                continue;

            if (priorityTarget.Priority <= _priorityTargets[i].Priority)
                return;

            _priorityTargets[i] = priorityTarget;
            var pos = i;
            while (pos > 0 && _priorityTargets[pos - 1].Priority < priorityTarget.Priority)
            {
                _priorityTargets[pos] = _priorityTargets[pos - 1];
                pos--;
            }

            _priorityTargets[pos] = priorityTarget;
            _priorityTargetsFingerprint = ComputePriorityTargetsFingerprint(_priorityTargets.AsSpan(0, _priorityTargetCount));
            return;
        }

        int insertLimit;
        if (_priorityTargetCount < MaxPriorityTargets)
        {
            insertLimit = _priorityTargetCount;
            _priorityTargetCount++;
        }
        else
        {
            if (priorityTarget.Priority <= _priorityTargets[MaxPriorityTargets - 1].Priority)
                return;
            insertLimit = MaxPriorityTargets - 1;
        }

        var insertPos = insertLimit;
        while (insertPos > 0 && _priorityTargets[insertPos - 1].Priority < priorityTarget.Priority)
        {
            _priorityTargets[insertPos] = _priorityTargets[insertPos - 1];
            insertPos--;
        }

        _priorityTargets[insertPos] = priorityTarget;
        _priorityTargetsFingerprint = ComputePriorityTargetsFingerprint(_priorityTargets.AsSpan(0, _priorityTargetCount));
    }

    /// <inheritdoc />
    public void SubmitForbiddenFacingArc(in ForbiddenFacingArc arc)
    {
        var shifted = _timeOffsetSec == 0f
            ? arc
            : arc with
            {
                ActivateAtSec = ShiftTime(arc.ActivateAtSec),
                ExpireAtSec = ShiftTime(arc.ExpireAtSec)
            };

        if (_forbiddenFacingArcCount < _forbiddenFacingArcs.Length)
            _forbiddenFacingArcs[_forbiddenFacingArcCount++] = shifted;

        ForbiddenDirectionsActive = true;
        if (IsWithinFacingPreLock(shifted.ActivateAtSec, shifted.IsReturnStun))
            SuppressTargetFacingActions = true;
    }

    /// <inheritdoc />
    public void SubmitRadarMarker(in RadarMarkerSpec marker)
    {
        if (_radarMarkerCount >= _radarMarkers.Length)
            return;

        _radarMarkers[_radarMarkerCount++] = _timeOffsetSec == 0f
            ? marker
            : marker with { ExpiresAtSec = ShiftOptionalTime(marker.ExpiresAtSec) };
    }

    /// <inheritdoc />
    public void SubmitCombatHint(in CombatHintSpec hint)
    {
        var triggerAtSec = ShiftTime(hint.TriggerAtSec);
        switch (hint.Kind)
        {
            case CombatHintKind.Raidwide:
                NextRaidwideInSec = MinPositive(NextRaidwideInSec, triggerAtSec - _nowSec);
                if (hint.ActionOrStatusId != 0u)
                    RecordKnownRaidwide(hint.ActionOrStatusId, MathF.Max(triggerAtSec, _nowSec) + KnownRaidwideGraceSec);
                break;
            case CombatHintKind.TankBuster:
                NextTankBusterInSec = MinPositive(NextTankBusterInSec, triggerAtSec - _nowSec);
                TankBusterPlayersMask |= (byte)(hint.TargetPartyMask.Bits & 0xFFu);
                if (hint.TargetEntityId != 0UL)
                    RecordActiveTankBusterTarget(hint.TargetEntityId, MathF.Max(triggerAtSec, _nowSec) + TankBusterTargetGraceSec);
                break;
            case CombatHintKind.Cleanse:
                ShouldCleanseMask |= (byte)(hint.TargetPartyMask.Bits & 0xFFu);
                break;
            case CombatHintKind.TankSwap:
                NextTankSwapInSec = MinPositive(NextTankSwapInSec, triggerAtSec - _nowSec);
                break;
            case CombatHintKind.Interrupt:
                NextInterruptInSec = MinPositive(NextInterruptInSec, triggerAtSec - _nowSec);
                break;
            case CombatHintKind.Dispel:
                NextDispelInSec = MinPositive(NextDispelInSec, triggerAtSec - _nowSec);
                break;
            case CombatHintKind.DirectionalParry:
                NextDirectionalParryInSec = MinPositive(NextDirectionalParryInSec, triggerAtSec - _nowSec);
                RecordDirectionalParry(in hint, triggerAtSec);
                break;
            case CombatHintKind.HealCheck:
                NextHealCheckInSec = MinPositive(NextHealCheckInSec, triggerAtSec - _nowSec);
                HealCheckPlayersMask |= (byte)(hint.TargetPartyMask.Bits & 0xFFu);
                break;
            case CombatHintKind.Mitigation:
                NextMitigationInSec = MinPositive(NextMitigationInSec, triggerAtSec - _nowSec);
                break;
            case CombatHintKind.PersonalDamage:
                NextPersonalDamageInSec = MinPositive(NextPersonalDamageInSec, triggerAtSec - _nowSec);
                if (hint.TargetPartyMask.Bits == PartyBitMask.All8.Bits)
                {
                    if (hint.TargetEntityId != 0UL && ActiveStackGoalTargetId == 0UL)
                        ActiveStackGoalTargetId = hint.TargetEntityId;
                    var soakExpiry = MathF.Max(triggerAtSec, _nowSec) + 1.0f;
                    if (soakExpiry > _expectedSoakExpirySec)
                        _expectedSoakExpirySec = soakExpiry;
                }
                break;
        }
    }

    private void AddActiveScriptHazardOwner(ulong ownerEntityId)
    {
        for (var i = 0; i < _activeScriptHazardOwnerCount; i++)
        {
            if (_activeScriptHazardOwnerIds[i] == ownerEntityId)
                return;
        }

        if (_activeScriptHazardOwnerCount < MaxActiveScriptHazardOwners)
            _activeScriptHazardOwnerIds[_activeScriptHazardOwnerCount++] = ownerEntityId;
    }

    private void RecordActiveTankBusterTarget(ulong targetEntityId, float expirySec)
    {
        if (!float.IsFinite(expirySec))
            expirySec = _nowSec + TankBusterTargetGraceSec;

        var earliestIdx = 0;
        var earliestExpiry = float.PositiveInfinity;
        for (var i = 0; i < _activeTankBusterTargetCount; i++)
        {
            if (_activeTankBusterTargetIds[i] == targetEntityId)
            {
                if (expirySec > _activeTankBusterExpirySec[i])
                    _activeTankBusterExpirySec[i] = expirySec;
                return;
            }

            if (_activeTankBusterExpirySec[i] < earliestExpiry)
            {
                earliestExpiry = _activeTankBusterExpirySec[i];
                earliestIdx = i;
            }
        }

        if (_activeTankBusterTargetCount < MaxActiveTankBusterTargets)
        {
            _activeTankBusterTargetIds[_activeTankBusterTargetCount] = targetEntityId;
            _activeTankBusterExpirySec[_activeTankBusterTargetCount] = expirySec;
            _activeTankBusterTargetCount++;
            return;
        }

        _activeTankBusterTargetIds[earliestIdx] = targetEntityId;
        _activeTankBusterExpirySec[earliestIdx] = expirySec;
    }

    private void RecordKnownRaidwide(uint actionId, float expirySec)
    {
        if (!float.IsFinite(expirySec))
            expirySec = _nowSec + KnownRaidwideGraceSec;

        var earliestIdx = 0;
        var earliestExpiry = float.PositiveInfinity;
        for (var i = 0; i < _knownRaidwideCount; i++)
        {
            if (_knownRaidwideActionIds[i] == actionId)
            {
                if (expirySec > _knownRaidwideExpirySec[i])
                    _knownRaidwideExpirySec[i] = expirySec;
                return;
            }

            if (_knownRaidwideExpirySec[i] < earliestExpiry)
            {
                earliestExpiry = _knownRaidwideExpirySec[i];
                earliestIdx = i;
            }
        }

        if (_knownRaidwideCount < MaxKnownRaidwideActionIds)
        {
            _knownRaidwideActionIds[_knownRaidwideCount] = actionId;
            _knownRaidwideExpirySec[_knownRaidwideCount] = expirySec;
            _knownRaidwideCount++;
            return;
        }

        _knownRaidwideActionIds[earliestIdx] = actionId;
        _knownRaidwideExpirySec[earliestIdx] = expirySec;
    }

    private void RecordKnownSpread(uint actionId, ulong ownerEntityId, float expirySec)
    {
        if (!float.IsFinite(expirySec))
            expirySec = _nowSec + 1.5f;

        var earliestIdx = 0;
        var earliestExpiry = float.PositiveInfinity;
        for (var i = 0; i < _knownSpreadCount; i++)
        {
            if (_knownSpreadActionIds[i] == actionId && _knownSpreadOwnerIds[i] == ownerEntityId)
            {
                if (expirySec > _knownSpreadExpirySec[i])
                    _knownSpreadExpirySec[i] = expirySec;
                return;
            }

            if (_knownSpreadExpirySec[i] < earliestExpiry)
            {
                earliestExpiry = _knownSpreadExpirySec[i];
                earliestIdx = i;
            }
        }

        if (_knownSpreadCount < MaxKnownSpreadActionIds)
        {
            _knownSpreadActionIds[_knownSpreadCount] = actionId;
            _knownSpreadOwnerIds[_knownSpreadCount] = ownerEntityId;
            _knownSpreadExpirySec[_knownSpreadCount] = expirySec;
            _knownSpreadCount++;
            return;
        }

        _knownSpreadActionIds[earliestIdx] = actionId;
        _knownSpreadOwnerIds[earliestIdx] = ownerEntityId;
        _knownSpreadExpirySec[earliestIdx] = expirySec;
    }

    private void RecordRecentAvoidableHazard(uint actionId, float expirySec)
    {
        if (!float.IsFinite(expirySec))
            expirySec = _nowSec + 2.0f;

        var earliestIdx = 0;
        var earliestExpiry = float.PositiveInfinity;
        for (var i = 0; i < _recentAvoidableHazardCount; i++)
        {
            if (_recentAvoidableHazardActionIds[i] == actionId)
            {
                if (expirySec > _recentAvoidableHazardExpirySec[i])
                    _recentAvoidableHazardExpirySec[i] = expirySec;
                return;
            }

            if (_recentAvoidableHazardExpirySec[i] < earliestExpiry)
            {
                earliestExpiry = _recentAvoidableHazardExpirySec[i];
                earliestIdx = i;
            }
        }

        if (_recentAvoidableHazardCount < MaxRecentAvoidableHazardActionIds)
        {
            _recentAvoidableHazardActionIds[_recentAvoidableHazardCount] = actionId;
            _recentAvoidableHazardExpirySec[_recentAvoidableHazardCount] = expirySec;
            _recentAvoidableHazardCount++;
            return;
        }

        _recentAvoidableHazardActionIds[earliestIdx] = actionId;
        _recentAvoidableHazardExpirySec[earliestIdx] = expirySec;
    }

    /// <inheritdoc />
    public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId)
    {
        var hasValidResolved = hasResolvedBranch && resolvedBranchId < TacticalInputSlot.MaxBranches;
        HasResolvedBranch = hasValidResolved;
        ResolvedBranchId = hasValidResolved ? resolvedBranchId : (byte)0;
        var effectiveMask = hasValidResolved
            ? (byte)(1 << resolvedBranchId)
            : activeBranchMask;
        ActiveBranchMask = effectiveMask;

        // Collapse stale branch regions that are no longer present in the effective mask.
        for (var b = 0; b < TacticalInputSlot.MaxBranches; b++)
        {
            if ((effectiveMask & (1 << b)) == 0)
                _branchRegions[b] = default;
        }
    }

    private static float? MinPositive(float? current, float candidate)
    {
        if (!float.IsFinite(candidate) || candidate < 0f)
            return current;

        return current.HasValue ? MathF.Min(current.Value, candidate) : candidate;
    }

    private void RecordDirectionalParry(in CombatHintSpec hint, float triggerAtSec)
    {
        if (float.IsFinite(triggerAtSec) && triggerAtSec < _nowSec)
            return;

        var shifted = _timeOffsetSec == 0f ? hint : hint with { TriggerAtSec = triggerAtSec };
        for (var i = 0; i < _directionalParryCount; i++)
        {
            if (_directionalParries[i].SourceEntityId == shifted.SourceEntityId
                && _directionalParries[i].ActionOrStatusId == shifted.ActionOrStatusId)
            {
                _directionalParries[i] = shifted;
                return;
            }
        }

        if (_directionalParryCount < _directionalParries.Length)
            _directionalParries[_directionalParryCount++] = shifted;
    }

    internal static ulong ComputeSinglePriorityTargetFingerprint(in PriorityTargetSpec spec)
    {
        var entry = HashPriorityTargetEntry(in spec);
        var combined = SplitMix64(entry ^ ((0x9E3779B97F4A7C15UL ^ 1UL ^ entry) * 0xBF58476D1CE4E5B9UL) ^ 1UL);
        return combined == 0UL ? 1UL : combined;
    }

    private static ulong ComputePriorityTargetsFingerprint(ReadOnlySpan<PriorityTargetSpec> specs)
    {
        if (specs.IsEmpty)
            return 0UL;

        var sum = 0UL;
        var xor = 0x9E3779B97F4A7C15UL ^ (ulong)specs.Length;
        for (var i = 0; i < specs.Length; i++)
        {
            var entry = HashPriorityTargetEntry(in specs[i]);
            sum = unchecked(sum + entry);
            xor ^= entry;
        }

        var combined = SplitMix64(sum ^ (xor * 0xBF58476D1CE4E5B9UL) ^ (ulong)specs.Length);
        return combined == 0UL ? 1UL : combined;
    }

    private static ulong HashPriorityTargetEntry(in PriorityTargetSpec spec)
    {
        var entry = SplitMix64(spec.EntityId ^ 0xA0761D6478BD642FUL);
        return SplitMix64(entry ^ ((ulong)spec.DataId << 32) ^ ((ulong)spec.Kind << 16) ^ (uint)spec.Priority);
    }

    private static ulong SplitMix64(ulong x)
    {
        x = unchecked(x + 0x9E3779B97F4A7C15UL);
        x = unchecked((x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL);
        x = unchecked((x ^ (x >> 27)) * 0x94D049BB133111EBUL);
        return x ^ (x >> 31);
    }
}
