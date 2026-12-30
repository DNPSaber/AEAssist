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
public readonly record struct HazardMetadata(uint ActionId, uint RuleId, HazardSourceKind Source)
{
    /// <summary>该危险原语是否仅在击退实际生效时成立（Plan A 防击退或已免疫时自动抑制，确认窗超时自动回退恢复）。</summary>
    public bool KnockbackDependent { get; init; }
}

/// <summary>遍历状态位与游戏内 StatusId 的绑定条目（零堆分配）。</summary>
public readonly record struct TraversalStateBinding(TraversalStateMask State, uint StatusId);

/// <summary>
/// Zero-allocation frame-local <see cref="IMechanicSink"/> collecting pure C# ECS blueprint and encounter script outputs:
/// hazards, arena bounds, goals, facing locks / special modes, combat hints (raidwide / tank buster / cleanse masks),
/// priority target recommendations, sprint windows, and radar markers.
/// </summary>
public sealed partial class EncounterMechanicSink : IMechanicSink, IMechanicPriorityTargetSource
{
    /// <summary>单帧最多保留的优先目标数量（零堆分配固定容量）。</summary>
    public const int MaxPriorityTargets = 16;
    private const int MaxDirectionalParries = 8;
    /// <summary>Maximum knockback specs retained per frame.</summary>
    public const int MaxKnockbacks = 8;
    /// <summary>Maximum gaze specs retained per frame.</summary>
    public const int MaxGazes = 8;
    private const int MaxForcedMarches = 4;
    private const int MaxThinIces = 4;
    private const int MaxMisdirections = 4;
    private const int MaxTemporalAnchors = 4;
    /// <summary>Maximum engine-owned action IDs tracked for per-ID Layer A suppression.</summary>
    public const int MaxEngineOwnedActionIds = 256;
    private const int MaxKnownRaidwideActionIds = 64;
    private const float KnownRaidwideGraceSec = 4.0f;
    private const int MaxActiveTankBusterTargets = 8;
    private const float TankBusterTargetGraceSec = 1.5f;
    private const int MaxEnemySpikesTargets = 8;
    private const int MaxStatusesToCancel = 8;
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
    private readonly KinematicsSpec[] _thinIces = new KinematicsSpec[MaxThinIces];
    private readonly KinematicsSpec[] _misdirections = new KinematicsSpec[MaxMisdirections];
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
    private readonly ulong[] _liveTankBusterTargetIds = new ulong[MaxActiveTankBusterTargets];
    private readonly float[] _liveTankBusterTriggerAtSec = new float[MaxActiveTankBusterTargets];
    private readonly ulong[] _enemySpikesTargetIds = new ulong[MaxEnemySpikesTargets];
    private readonly uint[] _statusesToCancel = new uint[MaxStatusesToCancel];
    private float _expectedSoakExpirySec = float.NegativeInfinity;
    private int _localPlayerSlot = -1;
    private ulong _localPlayerEntityId;
    private readonly ulong[] _framePartyEntityIds = new ulong[8];
    private readonly Vector2[] _framePartyPositions = new Vector2[8];
    private int _framePartyCount;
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
    private int _partySoakHintCount;
    private ulong _observedPartyStackTarget;
    private float _partyStackFirstSeenSec;
    private int _knockbackCount;
    private int _gazeCount;
    private int _forcedMarchCount;
    private int _thinIceCount;
    private int _misdirectionCount;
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
    private int _liveTankBusterTargetCount;
    private int _enemySpikesTargetCount;
    private int _statusesToCancelCount;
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

    /// <summary>本帧发射的冰面滑行（ThinIce）规约集合。</summary>
    public ReadOnlySpan<KinematicsSpec> ThinIces => _thinIces.AsSpan(0, _thinIceCount);

    /// <summary>本帧发射的错乱指路/旋转指针（Misdirection/Spinning）规约集合。</summary>
    public ReadOnlySpan<KinematicsSpec> Misdirections => _misdirections.AsSpan(0, _misdirectionCount);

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

    /// <summary>扩展预期分摊/多塔踩塔承伤窗口（供槽位分配器在本地玩家确已分配到塔/双人分摊槽时调用）。</summary>
    internal void RecordExpectedSoakUntil(float endSec)
    {
        var soakEnd = float.IsFinite(endSec) && endSec > 0f ? MathF.Max(endSec, _nowSec) : _nowSec;
        var expiry = soakEnd + 1.0f;
        if (expiry > _expectedSoakExpirySec)
            _expectedSoakExpirySec = expiry;
    }

    /// <summary>当前帧脚本已提交危险的归属实体 ID 切片（零堆分配，供自动传感抑制重复头标避让圈）。</summary>
    public ReadOnlySpan<ulong> ActiveScriptHazardOwnerIds => _activeScriptHazardOwnerIds.AsSpan(0, _activeScriptHazardOwnerCount);

    /// <summary>当前活跃或刚结算的脚本 TankBuster 目标实体 ID 切片（零堆分配，供自动传感抑制未注册的死刑头标假 5y 圆）。</summary>
    public ReadOnlySpan<ulong> ActiveTankBusterTargetIds => _activeTankBusterTargetIds.AsSpan(0, _activeTankBusterTargetCount);

    /// <summary>当前帧尚未结算的脚本 TankBuster 目标实体 ID 切片（不含供传感器使用的结算后 1.5s 历史缓存）。</summary>
    public ReadOnlySpan<ulong> LiveTankBusterTargetIds => _liveTankBusterTargetIds.AsSpan(0, _liveTankBusterTargetCount);

    /// <summary>查询指定实体在 <paramref name="nowSec"/> 时刻是否仍持有尚未结算的脚本 TankBuster 点名（不命中结算后 1.5s 传感器缓存）。</summary>
    public bool HasLiveTankBusterTarget(ulong entityId, float nowSec)
    {
        if (entityId == 0UL)
            return false;
        for (var i = 0; i < _liveTankBusterTargetCount; i++)
        {
            if (_liveTankBusterTargetIds[i] != entityId)
                continue;
            var triggerAtSec = _liveTankBusterTriggerAtSec[i];
            if (!float.IsFinite(triggerAtSec) || triggerAtSec >= nowSec)
                return true;
        }
        return false;
    }

    /// <summary>查询指定实体在 <paramref name="nowSec"/> 时刻是否仍持有本帧活跃的分散类圆/胶囊危险（不命中结算后 1.5s 受击追踪缓存）。</summary>
    public bool HasLiveSpreadOwner(ulong entityId, float nowSec)
    {
        if (entityId == 0UL)
            return false;
        for (var i = 0; i < _hazardCount; i++)
        {
            ref readonly var h = ref _hazards[i];
            if (h.OwnerEntityId == entityId
                && h.Kind is HazardKind.Circle or HazardKind.Capsule
                && h.DangerWeight > 0f
                && h.EndSec > nowSec)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>当前帧上报存在反伤刺（EnemySpikes）状态的目标实体 ID 切片（仅抑制自动攻击）。</summary>
    public ReadOnlySpan<ulong> EnemySpikesTargetIds => _enemySpikesTargetIds.AsSpan(0, _enemySpikesTargetCount);

    /// <summary>当前帧请求主动取消的自身状态 ID 切片（零堆分配）。</summary>
    public ReadOnlySpan<uint> StatusesToCancel => _statusesToCancel.AsSpan(0, _statusesToCancelCount);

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

    /// <summary>Tracks a party stack even if another assignment replaces or disqualifies it this frame.</summary>
    internal bool HasPartyStackSubmission { get; private set; }

    /// <summary>Latest goal specification emitted this frame.</summary>
    public GoalSpec Goal { get; private set; } = GoalSpec.None();

    /// <summary>显式目标规约的绝对截止时刻（秒；无截止时为正无穷）。</summary>
    public float GoalDeadlineSec { get; private set; } = float.PositiveInfinity;

    /// <summary>Whether the submitted goal is mandatory (stack/spread/tower/move-to).</summary>
    public bool GoalIsMandatory { get; private set; }

    /// <summary>Whether the submitted goal is only active when knockback is not negated by Plan A / immunity.</summary>
    public bool GoalIsKnockbackDependent { get; private set; }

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

    /// <summary>当前帧本地玩家是否带有分散点名预警（用于禁止借队友位移把分散圈带到队友脸上，不与分摊混淆）。</summary>
    public bool HasLocalSpreadMarker { get; private set; }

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

    private float ShiftTime(float timeSec)
    {
        if (!float.IsFinite(timeSec))
            return timeSec;
        var shifted = timeSec + _timeOffsetSec;
        // 消除 world.NowSec（* 0.001f）与 coordinatorNowSec（/ 1000f）之间的浮点 1-ULP 舍入越界；
        // 严格小于 1ms（< 1e-3f）才对齐至 _nowSec，避免影响任何 >= 1ms 的真实时间偏移。
        return MathF.Abs(shifted - _nowSec) < 1e-3f ? _nowSec : shifted;
    }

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
        if (_hazardCount >= _hazards.Length || ExcludesLocalPlayer(spec.TargetPartyMask))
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
        _localPlayerSlot = -1;
        _localPlayerEntityId = 0UL;
        _framePartyCount = 0;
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

        if (!HasPartyStackSubmission || nowSec < _nowSec)
            _observedPartyStackTarget = 0UL;
        _nowSec = nowSec;
        _timeOffsetSec = 0f;
        _hazardCount = 0;
        _futureHazardCount = 0;
        _radarMarkerCount = 0;
        _slotAssignmentCount = 0;
        _partySoakHintCount = 0;
        _knockbackCount = 0;
        _gazeCount = 0;
        _forcedMarchCount = 0;
        _thinIceCount = 0;
        _misdirectionCount = 0;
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
        _liveTankBusterTargetCount = 0;
        _enemySpikesTargetCount = 0;
        _statusesToCancelCount = 0;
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
        HasPartyStackSubmission = false;
        Goal = GoalSpec.None();
        GoalDeadlineSec = float.PositiveInfinity;
        GoalIsMandatory = false;
        GoalIsKnockbackDependent = false;
        LastGoalHintKind = GoalHintKind.PointAnchor;
        LockedFacingRad = null;
        SuppressActions = false;
        SuppressTargetFacingActions = false;
        ImminentSpecialMode = WorldSpecialMode.None;
        ForbiddenDirectionsActive = false;
        WantSprint = false;
        NextRaidwideInSec = null;
        NextPersonalDamageInSec = null;
        HasLocalSpreadMarker = false;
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
}
