using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;
using AEAssist4.TargetSelector;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

namespace AEAssist4.Mechanics;

/// <summary>单帧机制感知管线的只读输出快照（纯值类型、零堆分配，供后续目标构造与求解复用）。</summary>
public readonly struct PerceptionFrameSnapshot
{
    /// <summary>当前模块是否处于有效激活态。</summary>
    public bool IsActive { get; init; }
    /// <summary>本帧是否可执行后续求解（排除死亡、切图、过场占用与坐标缺失）。</summary>
    public bool IsFrameExecutable { get; init; }
    /// <summary>本帧是否触发了切区、换会话、团灭或脱战重置。</summary>
    public bool DidResetRun { get; init; }
    /// <summary>本帧是否因非平面落地完成而需要失效旧求解纪元。</summary>
    public bool TransitLandedEpochReset { get; init; }
    /// <summary>玩家当前是否处于战斗中。</summary>
    public bool InCombat { get; init; }
    /// <summary>本帧是否允许接管移动控制与对外发布世界提示。</summary>
    public bool ControlMovement { get; init; }
    /// <summary>当前场景是否存在活跃副本机制引擎或自定义脚本。</summary>
    public bool HasEncounterEngine { get; init; }
    /// <summary>当前逻辑时刻（秒）。</summary>
    public float NowSec { get; init; }
    /// <summary>当前单调帧时间戳（毫秒）。</summary>
    public long NowMs { get; init; }
    /// <summary>当前配置的硬安全边距（yalms）。</summary>
    public float SafetyMarginYalms { get; init; }
    /// <summary>玩家 3D 世界坐标。</summary>
    public Vector3 PlayerPos3D { get; init; }
    /// <summary>玩家平面坐标 XZ。</summary>
    public Vector2 PlayerXZ { get; init; }
    /// <summary>平滑限幅后的玩家平面速度向量 XZ。</summary>
    public Vector2 SelfVelocityXZ { get; init; }
    /// <summary>玩家当前朝向弧度。</summary>
    public float SelfFacingRad { get; init; }
    /// <summary>本地玩家在 8 人小队中的确定性槽位下标。</summary>
    public int LocalPlayerSlot { get; init; }
    /// <summary>当前活跃副本阶段标识（非首领交战或无声明式阶段时为空串）。</summary>
    public string CurrentStageId { get; init; }
    /// <summary>经 <see cref="BossArenaGate"/> 门控后的有效场地边界。</summary>
    public ArenaBounds Arena { get; init; }
    /// <summary>本帧运行时在线学习到的逻辑即死边界（默认 Unbounded）。</summary>
    public ArenaBounds LearnedDeathwall { get; init; }
    /// <summary>含可选走廊滚动补丁与即死边界的有效可行走域。</summary>
    public WalkableDomain Domain { get; init; }
    /// <summary>确定性小队职能站位快照。</summary>
    public PartyRosterSnapshot PartyRoster { get; init; }
    /// <summary>本地玩家当前 8 人职能位（缺失时按有效职能确定性映射）。</summary>
    public PartyPosition LocalPartyPosition { get; init; }
    /// <summary>当前帧合并后的基础危险原语数量（尚未注入击退逆像）。</summary>
    public int BaseHazardCount { get; init; }
    /// <summary>当前帧采样的队友瞬时位姿数量。</summary>
    public int AllyPoseCount { get; init; }
    /// <summary>玩家当前是否持有防击退免疫 Buff。</summary>
    public bool HasAntiKnockbackImmunity { get; init; }
    /// <summary>已观测防击退免疫剩余秒数。</summary>
    public float AntiKnockbackRemainingSec { get; init; }
    /// <summary>玩家当前是否持有冲刺状态。</summary>
    public bool HasSprintStatus { get; init; }
    /// <summary>通用空间价值区集合（由职业驻留锚点与友方增益阵数据驱动生成）。</summary>
    public SpatialValueZoneSet ValueZones { get; init; }
    /// <summary>是否存在活跃的自身核心驻留锚点。</summary>
    public bool HasActiveStationAnchor { get; init; }
    /// <summary>自身核心驻留锚点圆心坐标 XZ。</summary>
    public Vector2 ActiveStationCenterXZ { get; init; }
    /// <summary>自身核心驻留锚点有效求解半径（yalms）。</summary>
    public float ActiveStationRadiusYalms { get; init; }
    /// <summary>自身核心驻留锚点安全前瞻窗（秒）。</summary>
    public float ActiveStationSafeHorizonSec { get; init; }
}

/// <summary>动态物理地面采样与脚本交叉验证只读诊断快照。</summary>
public readonly record struct DynamicFloorDebugInfo(
    bool Available,
    bool HasData,
    int WalkableCells,
    int BlockedCells,
    int ReachableCells,
    int DisconnectedCells,
    uint TopologyVersion,
    int LastFrameRays,
    int MismatchCount,
    string LastMismatchKind);

/// <summary>
/// 选敌前置机制感知管线（严格零循环依赖、单线程零堆分配）：
/// 实现 <see cref="IPreTargetFrameConsumer"/> 在 <c>CombatRoutineService.ApplyTargetSelection</c> 之前同帧推进
/// <see cref="EncounterHost"/> 与 <see cref="AutoHazardSensor"/>，并通过 <see cref="IMechanicPriorityTargetSource"/>
/// 实时向 <see cref="TargetSelectorService"/> 暴露多槽 <c>PriorityTargets[16]</c>、禁打目标、停手信号、
/// 凝视禁向与精确 <c>DirectionalParries</c> 弧段，彻底消除机制感知落后选敌 1 帧的滞后。
/// </summary>
public sealed partial class EncounterPerceptionPipeline : IPreTargetFrameConsumer, IMechanicPriorityTargetSource
{
    private const float MaxVelocityClampYalmsPerSec = 10.0f;
    private const float VelocityTeleportResetDistSq = 25.0f;
    private const float VelocitySmoothingTimeConstSec = 0.08f;
    private const uint DirectorUpdateWipeFadeOut = 0x40000005u;
    private const uint DirectorUpdateWipeRecommenceAlt = 0x4000000Fu;
    private const uint DirectorUpdateWipeRecommence = 0x40000010u;
    private const uint StatusSprint = 50u;
    private const uint StatusCutsceneDownForTheCount = 2408u;

    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly AutoHazardSensor _hazardSensor;
    private readonly MechanicsWorldHintsChannel? _hintsChannel;
    private readonly RollingWalkablePatch? _corridorPatch;
    private readonly RollingPatchSampler? _patchSampler;
    private readonly ICondition? _condition;
    private readonly IMemApiAura? _auras;
    private readonly MovementArbiter? _movementArbiter;
    private readonly DynamicFloorSampler? _dynamicFloorSampler;
    private readonly ArenaPhysicsValidator? _arenaPhysicsValidator;
    private readonly RuntimeDeathwallLearner? _deathwallLearner;
    private readonly MechanicsPluginConflictGuard? _conflictGuard;

    private readonly EncounterMechanicSink _sink = new();
    private readonly PartyPositionOverrideTable _partyPositionOverrides = new();
    private readonly BossArenaGate _arenaGate = new();
    private readonly AllyKinematicsTracker _allyKinematics = new();
    private readonly HazardPrimitive[] _baseHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _baseHazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _sensedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _sensedHazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly AllySnapshot[] _allySnapshots = new AllySnapshot[AllyKinematicsTracker.MaxTrackedAllies];
    private readonly TacticalAllyPose[] _allyPoses = new TacticalAllyPose[TacticalInputSlot.MaxAllies];

    private int _baseHazardCount;
    private int _allyPoseCount;
    private bool _wasInCombat;
    private bool _playerDiedDuringCombat;
    private uint _lastTerritoryId;
    private ulong _lastRuntimeSessionId;
    private string _lastStageId = string.Empty;
    private Vector2 _lastPlayerXZ;
    private Vector2 _smoothedVelocityXZ;
    private float _lastSampledSec;
    private bool _hasLastPlayerPos;
    private ArenaBounds _lastArenaBounds = ArenaBounds.CreateUnbounded();
    private WalkableDomain _lastDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
    private ulong _lastArenaFingerprint;
    private bool _hasLastArenaFingerprint;
    private long _lastObservedTransitLandedAtMs;

    private bool _exposePriorityTargetSource;
    private bool _isAntiKnockbackPlanned;
    private long _preTargetSampledAtMs = long.MinValue;
    private ulong _preTargetSessionId;
    private bool _preTargetConsumed = true;
    private PerceptionFrameSnapshot _lastSnapshot;

    /// <summary>构造选敌前置机制感知管线。</summary>
    public EncounterPerceptionPipeline(
        Configuration configuration,
        EncounterHost encounterHost,
        AutoHazardSensor hazardSensor,
        MechanicsWorldHintsChannel? hintsChannel = null,
        RollingWalkablePatch? corridorPatch = null,
        RollingPatchSampler? patchSampler = null,
        ICondition? condition = null,
        IMemApiAura? auras = null,
        MovementArbiter? movementArbiter = null,
        DynamicFloorSampler? dynamicFloorSampler = null,
        ArenaPhysicsValidator? arenaPhysicsValidator = null,
        RuntimeDeathwallLearner? deathwallLearner = null,
        MechanicsPluginConflictGuard? conflictGuard = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _encounterHost = encounterHost ?? throw new ArgumentNullException(nameof(encounterHost));
        _hazardSensor = hazardSensor ?? throw new ArgumentNullException(nameof(hazardSensor));
        _hintsChannel = hintsChannel;
        _corridorPatch = corridorPatch;
        _patchSampler = patchSampler;
        _condition = condition;
        _auras = auras;
        _movementArbiter = movementArbiter;
        _dynamicFloorSampler = dynamicFloorSampler;
        _arenaPhysicsValidator = arenaPhysicsValidator;
        _deathwallLearner = deathwallLearner;
        _conflictGuard = conflictGuard;
    }

    /// <inheritdoc />
    public bool RequiresFullFrameSampling =>
        _conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) != true
        && _configuration.Mechanics.ComputeIsEffectivelyActive();

    /// <summary>队内站位覆写表（支持显式指定队友 MT..D4 映射）。</summary>
    public PartyPositionOverrideTable PartyPositionOverrides => _partyPositionOverrides;

    /// <summary>当前帧收集到的机制接收槽只读引用。</summary>
    internal EncounterMechanicSink Sink => _sink;

    /// <summary>当前帧队友运动学追踪器引用。</summary>
    internal AllyKinematicsTracker AllyKinematics => _allyKinematics;

    /// <summary>当前帧首领场地门控器引用。</summary>
    internal BossArenaGate ArenaGate => _arenaGate;

    /// <summary>本帧基础合并危险原语切片（不含击退逆像与 SRD 展开，零堆分配）。</summary>
    public ReadOnlySpan<HazardPrimitive> BaseHazards => _baseHazards.AsSpan(0, _baseHazardCount);

    /// <summary>本帧基础合并危险元数据切片（零堆分配）。</summary>
    public ReadOnlySpan<HazardMetadata> BaseHazardMeta => _baseHazardMeta.AsSpan(0, _baseHazardCount);

    /// <summary>本帧队友瞬时位姿切片（零堆分配）。</summary>
    public ReadOnlySpan<TacticalAllyPose> AllyPoses => _allyPoses.AsSpan(0, _allyPoseCount);

    /// <summary>最近一帧的有效场地边界。</summary>
    public ArenaBounds LastArenaBounds => _lastArenaBounds;

    /// <summary>最近一帧的有效可行走域。</summary>
    public WalkableDomain LastDomain => _lastDomain;

    /// <summary>最近一帧的采样逻辑时刻（秒）。</summary>
    public float LastSampledSec => _lastSampledSec;

    /// <summary>最近一帧是否检测到附近存活敌对单位（供 DutyFlow 消费）。</summary>
    public bool LastHasNearbyHostiles { get; private set; }

    /// <summary>首领交战状态诊断。</summary>
    public bool IsBossEngaged => _arenaGate.IsBossEngaged;

    /// <summary>最近一帧首领场地门控是否放行。</summary>
    public bool LastArenaGateAllows => _arenaGate.LastAllows;

    /// <summary>最近一帧玩家相对场地边界的有符号内距。</summary>
    public float LastArenaSignedDistanceInside => _arenaGate.LastSignedDistanceInside;

    /// <summary>最近一次已执行的机制感知帧输出快照。</summary>
    public PerceptionFrameSnapshot LastSnapshot => _lastSnapshot;

    /// <summary>关联的动态地面物理采样器（未注入时为 null）。</summary>
    internal DynamicFloorSampler? DynamicFloorSampler => _dynamicFloorSampler;

    /// <summary>关联的脚本与物理地面交叉验证器（未注入时为 null）。</summary>
    internal ArenaPhysicsValidator? ArenaPhysicsValidator => _arenaPhysicsValidator;

    /// <summary>获取动态地面采样与脚本交叉验证的只读诊断快照。</summary>
    public DynamicFloorDebugInfo GetDynamicFloorDebugInfo()
    {
        if (_dynamicFloorSampler is null)
            return default;

        var grid = _dynamicFloorSampler.Grid;
        return new DynamicFloorDebugInfo(
            Available: _dynamicFloorSampler.IsCollisionAvailable,
            HasData: grid.HasData,
            WalkableCells: grid.WalkableCellCount,
            BlockedCells: grid.BlockedCellCount,
            ReachableCells: grid.ReachableCellCount,
            DisconnectedCells: grid.DisconnectedWalkableCellCount,
            TopologyVersion: grid.TopologyVersion,
            LastFrameRays: _dynamicFloorSampler.LastFrameStats.RaysIssued,
            MismatchCount: _arenaPhysicsValidator?.MismatchCount ?? 0,
            LastMismatchKind: _arenaPhysicsValidator?.LastMismatchKind ?? string.Empty);
    }

    /// <summary>本帧是否已通过 <see cref="OnPreTargetFrame"/> 提前完成机制感知且尚未被后续消费。</summary>
    internal bool HasUnconsumedPreTargetPerception => !_preTargetConsumed;

    #region IMechanicPriorityTargetSource

    public bool IsHighEndDuty(uint territoryId, uint? contentId) =>
        _encounterHost.IsHighEndDuty(territoryId, contentId);

    public DutyEcsBlueprint? GetTargetBlueprint(uint territoryId) =>
        _exposePriorityTargetSource ? _encounterHost.GetTargetBlueprint(territoryId) : null;

    /// <inheritdoc />
    public int PriorityTargetCount => _exposePriorityTargetSource ? _sink.PriorityTargetCount : 0;

    /// <inheritdoc />
    public ReadOnlySpan<PriorityTargetSpec> PriorityTargets =>
        _exposePriorityTargetSource ? _sink.PriorityTargets : ReadOnlySpan<PriorityTargetSpec>.Empty;

    /// <inheritdoc />
    public PriorityTargetSpec GetPriorityTarget(int index)
    {
        if (!_exposePriorityTargetSource)
            throw new ArgumentOutOfRangeException(nameof(index));
        return _sink.GetPriorityTarget(index);
    }

    /// <inheritdoc />
    public ulong PriorityTargetsFingerprint => _exposePriorityTargetSource ? _sink.PriorityTargetsFingerprint : 0UL;

    /// <inheritdoc />
    public ulong PriorityTargetsGeneration => _exposePriorityTargetSource ? _sink.PriorityTargetsGeneration : 0UL;

    /// <inheritdoc />
    public bool ForbidAllTargets => _exposePriorityTargetSource && _sink.ForbidAllTargets;

    /// <inheritdoc />
    public ReadOnlySpan<PriorityTargetSpec> ForbiddenTargets =>
        _exposePriorityTargetSource ? _sink.ForbiddenTargets : ReadOnlySpan<PriorityTargetSpec>.Empty;

    /// <inheritdoc />
    public bool SuppressActions => _exposePriorityTargetSource && _sink.SuppressActions;

    /// <inheritdoc />
    public bool ForbiddenDirectionsActive => _exposePriorityTargetSource && _sink.ForbiddenDirectionsActive;

    /// <inheritdoc />
    public ReadOnlySpan<CombatHintSpec> DirectionalParries =>
        _exposePriorityTargetSource ? _sink.DirectionalParries : ReadOnlySpan<CombatHintSpec>.Empty;

    #endregion

    /// <inheritdoc />
    public void OnPreTargetFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped)
    {
        var snapshot = ExecutePerception(in frame);
        _lastSnapshot = snapshot;
        _preTargetSampledAtMs = frame.Header.SampledAtMs;
        _preTargetSessionId = frame.Header.RuntimeSessionId;
        _preTargetConsumed = false;

        // 当内置机制通道已处于独占激活态时，在选敌前同步更新停手/凝视/优先与禁打目标门控，避免 1 帧滞后。
        if (_exposePriorityTargetSource && _hintsChannel is { IsMechanicsSolverActive: true })
        {
            var latest = _hintsChannel.LatestOutput;
            var needSync = latest.SuppressActions != _sink.SuppressActions
                || latest.WorldHints.ForbiddenDirectionsActive != _sink.ForbiddenDirectionsActive
                || _hintsChannel.ForbidAllTargets != _sink.ForbidAllTargets
                || !ArePriorityTargetListsEqual(_hintsChannel.LatestForbiddenTargets, _sink.ForbiddenTargets);
            if (needSync)
            {
                var updated = latest with
                {
                    SuppressActions = _sink.SuppressActions,
                    WorldHints = latest.WorldHints with
                    {
                        ForbiddenDirectionsActive = _sink.ForbiddenDirectionsActive
                    }
                };
                _hintsChannel.Publish(
                    in updated,
                    frame.Header.SampledAtMs,
                    _sink.PriorityTarget,
                    _sink.ForbiddenTargets,
                    _sink.ForbidAllTargets);
            }
        }
    }

    /// <summary>
    /// 确保当前帧已完成机制感知：若同帧已在 <see cref="OnPreTargetFrame"/> 执行过则直接复用结果（零重复推进），
    /// 否则立即执行一次感知（100% 兼容直接调用 <c>MechanicsCoordinator.OnCombatFrame</c> 的无头与单元测试）。
    /// </summary>
    public PerceptionFrameSnapshot EnsurePerceivedForFrame(in CombatFrame frame)
    {
        if (!_preTargetConsumed
            && _preTargetSampledAtMs == frame.Header.SampledAtMs
            && _preTargetSessionId == frame.Header.RuntimeSessionId)
        {
            _preTargetConsumed = true;
            return _lastSnapshot;
        }

        _preTargetConsumed = true;
        _lastSnapshot = ExecutePerception(in frame);
        return _lastSnapshot;
    }

    /// <inheritdoc />
    public void OnFrameUnavailable()
    {
        _exposePriorityTargetSource = false;
        _preTargetConsumed = true;
        _baseHazardCount = 0;
        _allyPoseCount = 0;
        _hasLastPlayerPos = false;
        _smoothedVelocityXZ = Vector2.Zero;
        _sink.BeginFrame(_lastSampledSec);
        // M-06: 瞬时跳帧不清空 AutoHazardSensor._lastSeqBySource（防重复摄入旧事件重置计时）。
        _hazardSensor.ResetTransientEvents(preserveSequenceCursors: true);
        _lastSnapshot = default;
    }

    /// <summary>当前帧运行时即死边界自学习器引用（供测试与诊断）。</summary>
    internal RuntimeDeathwallLearner? DeathwallLearner => _deathwallLearner;

    /// <summary>停用感知管线并释放全部瞬态缓冲与遇敌状态。</summary>
    public void DeactivateAndRelease()
    {
        _exposePriorityTargetSource = false;
        _isAntiKnockbackPlanned = false;
        _preTargetConsumed = true;
        _wasInCombat = false;
        _playerDiedDuringCombat = false;
        _lastTerritoryId = 0u;
        _lastRuntimeSessionId = 0UL;
        _lastStageId = string.Empty;
        _hasLastPlayerPos = false;
        _smoothedVelocityXZ = Vector2.Zero;
        _lastArenaBounds = ArenaBounds.CreateUnbounded();
        _lastDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
        _lastArenaFingerprint = 0UL;
        _hasLastArenaFingerprint = false;
        _baseHazardCount = 0;
        _allyPoseCount = 0;
        LastHasNearbyHostiles = false;
        _arenaGate.Reset();
        _allyKinematics.Reset();
        _dynamicFloorSampler?.Reset();
        _arenaPhysicsValidator?.Reset();
        _deathwallLearner?.Reset();
        _sink.BeginFrame(0f);
        _hazardSensor.ResetTransientEvents();
        _encounterHost.ReleaseAll();
        _lastSnapshot = default;
    }

    /// <summary>同步上一帧防击退 Plan A 规划态，供本帧副本脚本通过 <see cref="EncounterWorldView.IsAntiKnockbackPlanned"/> 读取。</summary>
    internal void SetAntiKnockbackPlanned(bool planned) => _isAntiKnockbackPlanned = planned;

    /// <summary>当前帧上报存在反伤刺（EnemySpikes）状态的目标实体 ID 切片（仅抑制自动攻击）。</summary>
    internal ReadOnlySpan<ulong> EnemySpikesTargetIds => _sink.EnemySpikesTargetIds;

    /// <summary>当前帧请求主动取消的自身状态 ID 切片。</summary>
    internal ReadOnlySpan<uint> StatusesToCancel => _sink.StatusesToCancel;

    /// <summary>将底层采集到的扩展原生事件转发至活跃副本模块并返回是否触发团灭。</summary>
    internal bool DispatchExtendedNativeEvent(in ExtendedCombatEvent ev, float nowSec, out bool signalsWipe)
    {
        if (_conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true
            || !_configuration.Mechanics.ComputeIsEffectivelyActive())
        {
            signalsWipe = false;
            return false;
        }

        return _encounterHost.DispatchExtendedNativeEvent(in ev, nowSec, out signalsWipe);
    }

    /// <summary>更新当前有效可行走域（供无界走廊 L0 落点兜底校验回写）。</summary>
    internal void UpdateLastDomain(in WalkableDomain domain) => _lastDomain = domain;

    /// <summary>应用当前攻略选择。</summary>
    internal void ApplyCurrentStrategySelection() => _encounterHost.ApplyCurrentStrategySelection();

    private PerceptionFrameSnapshot ExecutePerception(in CombatFrame frame)
    {
        var settings = _configuration.Mechanics;
        var isConflictBlocked = _conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true;
        var active = !isConflictBlocked && settings.ComputeIsEffectivelyActive();
        if (!active || frame.Encounter.IsPvp == true)
        {
            _exposePriorityTargetSource = false;
            _baseHazardCount = 0;
            _allyPoseCount = 0;
            return new PerceptionFrameSnapshot { IsActive = false, IsFrameExecutable = false };
        }

        var controlMove = settings.Enabled && settings.ControlMovement;
        var nowMs = frame.Header.SampledAtMs;
        var nowSec = nowMs / 1000f;
        var territoryId = frame.Encounter.TerritoryId ?? 0u;
        var runtimeSessionId = frame.Header.RuntimeSessionId;
        var inCombat = frame.Player.InCombat == true;
        var isDead = frame.Player.IsDead == true;
        var locoFlags = _auras?.ReadLocomotionFlags() ?? PlayerLocomotionFlags.None;
        var isBetweenAreas = frame.Encounter.IsBetweenAreas == true
            || (locoFlags & PlayerLocomotionFlags.IsBetweenAreas) != 0
            || (_condition is not null && (_condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51]));
        var hasCutsceneKnockdown = frame.Player.ObjectId != 0UL
            && FrameQuery.Status(in frame, frame.Player.ObjectId, StatusCutsceneDownForTheCount) is not null;
        var isOccupied = hasCutsceneKnockdown
            || (locoFlags & PlayerLocomotionFlags.IsOccupied) != 0
            || (_condition is not null && (_condition[ConditionFlag.WatchingCutscene]
                || _condition[ConditionFlag.WatchingCutscene78]
                || _condition[ConditionFlag.OccupiedInCutSceneEvent]
                || _condition[ConditionFlag.OccupiedInQuestEvent]
                || _condition[ConditionFlag.OccupiedInEvent]));

        var territoryChanged = territoryId != _lastTerritoryId;
        var sessionChanged = runtimeSessionId != 0UL && _lastRuntimeSessionId != 0UL && runtimeSessionId != _lastRuntimeSessionId;
        var wipeDirectorUpdate = HasWipeDirectorUpdate(frame.Events.Events.Span);

        if (isDead && (_wasInCombat || inCombat || _arenaGate.IsBossEngaged))
            _playerDiedDuringCombat = true;

        var combatEnded = _wasInCombat && !inCombat;
        var didResetRun = false;
        if (territoryChanged || sessionChanged || wipeDirectorUpdate || combatEnded)
        {
            didResetRun = true;
            _isAntiKnockbackPlanned = false;
            var isFullReset = territoryChanged || sessionChanged || wipeDirectorUpdate;
            var isWipeReset = isFullReset || _playerDiedDuringCombat || isDead || IsAllPartyDead(in frame);
            var hadPriorTerritory = _lastTerritoryId != 0u;
            _lastTerritoryId = territoryId;
            _lastRuntimeSessionId = runtimeSessionId;
            _encounterHost.ResetRun(preserveStage: !isWipeReset);
            _hazardSensor.ResetTransientEvents(preserveSequenceCursors: !isFullReset);
            _arenaGate.Reset();
            _allyKinematics.Reset();
            _dynamicFloorSampler?.Reset();
            _arenaPhysicsValidator?.Reset();
            _deathwallLearner?.Reset();
            if (hadPriorTerritory && (territoryChanged || sessionChanged))
                (_corridorPatch ?? _patchSampler?.Patch)?.Reset();
            _baseHazardCount = 0;
            _allyPoseCount = 0;
            _lastStageId = string.Empty;
            _lastArenaBounds = ArenaBounds.CreateUnbounded();
            _lastDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
            _lastArenaFingerprint = 0UL;
            _hasLastArenaFingerprint = false;
            _hasLastPlayerPos = false;
            _smoothedVelocityXZ = Vector2.Zero;
            if (!inCombat || isWipeReset)
                _playerDiedDuringCombat = false;
        }
        else if (_lastRuntimeSessionId == 0UL && runtimeSessionId != 0UL)
        {
            _lastRuntimeSessionId = runtimeSessionId;
        }

        // M-06: 死亡、读图、过场占用或坐标缺失时立即释放通道并早退，绝不回退 Vector3.Zero 原点求解。
        if (isDead || isBetweenAreas || isOccupied || frame.Player.PositionYalms is not { } playerPos3D)
        {
            // 读图/过场期间兜底触发机制脚本后台预热，确保即便未收到 TerritoryChanged 也不拖延至出过场或首次开怪。
            if (territoryId != 0u && !isDead)
                _encounterHost.PrewarmTerritoryAsync(territoryId);
            // 本地玩家在首领战中踩边摔死或阵亡时（含坠崖瞬间的 BetweenAreas / Occupied 状态，排除切图/团灭/脱战重置），
            // 早退前仍向即死边界自学习器上报本帧死亡边沿，避免对自身摔落完全失明。
            if (!didResetRun && isDead && inCombat && _arenaGate.IsBossEngaged && _deathwallLearner is not null)
            {
                var deadPosXZ = frame.Player.PositionYalms is { } deadPos3D
                    ? new Vector2(deadPos3D.X, deadPos3D.Z)
                    : new Vector2(float.NaN, float.NaN);
                var activeFloor = _dynamicFloorSampler is { Grid.HasData: true }
                    ? _dynamicFloorSampler.Grid
                    : null;
                _deathwallLearner.Observe(
                    in frame,
                    in _lastArenaBounds,
                    activeFloor,
                    _baseHazards.AsSpan(0, _baseHazardCount),
                    deadPosXZ,
                    nowSec,
                    inCombat,
                    _arenaGate.IsBossEngaged);
            }

            _wasInCombat = inCombat;
            _lastSampledSec = nowSec;
            _baseHazardCount = 0;
            _allyPoseCount = 0;
            _hasLastPlayerPos = false;
            _smoothedVelocityXZ = Vector2.Zero;
            _exposePriorityTargetSource = false;
            _sink.BeginFrame(nowSec, in frame);
            if (!didResetRun && (isDead || isOccupied) && !isBetweenAreas)
            {
                // 玩家阵亡或处于战中过场/击倒占用态（但未切图）时继续推进脚本事件观测（仅跳过运动与避险接管），
                // 避免复活等待或首领转阶段过场期间漏掉 CastStarted/MapEffect/ArenaChanges/Icon 导致恢复后场地与机制失明。
                _encounterHost.EvaluateFrame(in frame, nowSec, unchecked((long)frame.Header.RuntimeSessionId), _sink);
            }
            var earlyLearnedDeathwall = _deathwallLearner is { HasLearnedBounds: true }
                ? _deathwallLearner.LearnedBounds
                : ArenaBounds.CreateUnbounded();
            return new PerceptionFrameSnapshot
            {
                IsActive = true,
                IsFrameExecutable = false,
                DidResetRun = didResetRun,
                InCombat = inCombat,
                ControlMovement = controlMove,
                NowSec = nowSec,
                NowMs = nowMs,
                SafetyMarginYalms = settings.Coop.SafetyMarginYalms,
                CurrentStageId = string.Empty,
                Arena = ArenaBounds.CreateUnbounded(),
                LearnedDeathwall = earlyLearnedDeathwall,
                Domain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded())
            };
        }

        // 战中成功复活并继续作战时清除阵亡标记，避免后续正常击杀首领误判团灭。
        if (inCombat)
            _playerDiedDuringCombat = false;

        var prevSampledSec = _lastSampledSec;
        _wasInCombat = inCombat;
        _lastSampledSec = nowSec;

        var transitLandedReset = false;
        if (_movementArbiter is not null && _movementArbiter.LastTransitLandedAtMs > _lastObservedTransitLandedAtMs)
        {
            _lastObservedTransitLandedAtMs = _movementArbiter.LastTransitLandedAtMs;
            transitLandedReset = true;
        }

        _arenaGate.Observe(in frame);
        LastHasNearbyHostiles = HasAnyHostile(in frame);

        // 1. 推进活跃副本声明式引擎或自定义 C# 脚本（严格早于自动选敌）。
        _encounterHost.SetPartyPositionOverrides(_partyPositionOverrides);
        _sink.BeginFrame(nowSec, in frame);
        var hasEncounterEngine = _encounterHost.EvaluateFrame(
            in frame,
            nowSec,
            unchecked((long)frame.Header.RuntimeSessionId),
            _sink,
            isAntiKnockbackPlanned: _isAntiKnockbackPlanned);
        var curStageId = inCombat && _arenaGate.IsBossEngaged ? _encounterHost.ActiveStageId : string.Empty;
        var prevStageId = _lastStageId;
        var stageChanged = !string.Equals(curStageId, _lastStageId, StringComparison.Ordinal);
        if (stageChanged)
        {
            if (!string.IsNullOrEmpty(curStageId))
                CombatLog.TrustPhase(_lastStageId.Length == 0 ? null : _lastStageId, curStageId, trigger: "stage_change", src: nameof(MechanicsCoordinator));
            if (prevStageId.Length > 0 && curStageId.Length > 0)
                _deathwallLearner?.Reset();
            _lastStageId = curStageId;
        }

        // 先完成场地边界门控以便自动传感知晓当前是否处于无界场地（野外/挖宝/深宫小怪层需裁掉百米外远距施法者）。
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var rawArena = _sink.HasArenaBounds ? _sink.ArenaBounds : ArenaBounds.CreateUnbounded();
        var arena = rawArena;
        if (!_arenaGate.Allows(in arena, playerXZ, allowOverworldUnengaged: _encounterHost.IsOverworldScriptActive))
            arena = ArenaBounds.CreateUnbounded();
        _lastArenaBounds = arena;

        // 2. 自动传感通用读条与事件威胁（按脚本已认领 ActionId/Headmarker/Tether 与实体归属逐项去重）。
        var sensedCount = _hazardSensor.SenseHazards(
            in frame,
            _sensedHazards,
            _sensedHazardMeta,
            nowSec,
            suppressGenericEventHazards: false,
            engineOwnedActionIds: _sink.EngineOwnedActionIds,
            engineOwnedHeadmarkerIds: _sink.EngineOwnedHeadmarkerIds,
            engineOwnedTetherIds: _sink.EngineOwnedTetherIds,
            activeStackGoalTargetId: _sink.ActiveStackGoalTargetId,
            activeScriptHazardOwnerIds: _sink.ActiveScriptHazardOwnerIds,
            activeTankBusterTargetIds: _sink.ActiveTankBusterTargetIds,
            cullFarCasters: arena.IsUnbounded);

        // 2b. 转发自动凝视读条生成的禁止朝向弧段与运动学规约至本帧接收槽。
        var autoGazeArcs = _hazardSensor.AutoGazeArcs;
        var autoGazeSpecs = _hazardSensor.AutoGazeSpecs;
        for (var i = 0; i < autoGazeArcs.Length; i++)
            _sink.SubmitForbiddenFacingArc(in autoGazeArcs[i]);
        for (var i = 0; i < autoGazeSpecs.Length; i++)
            _sink.SubmitKinematicsOverride(in autoGazeSpecs[i]);

        // 2c. 当副本脚本未下发任何目标/分摊时，为通用分摊头标注入安全的 StackOnAlly 承伤目标，避免未脚本化副本漏分摊。
        var earlyPartyRoster = PartyPositionResolver.ResolveDeterministic(in frame, _partyPositionOverrides);
        if (!_sink.HasGoal
            && _sink.ActiveStackGoalTargetId == 0UL
            && _hazardSensor.TryBuildAutoStackGoal(in frame, nowSec, out var autoStackGoal, in earlyPartyRoster, _sink))
        {
            _sink.SubmitGoal(in autoStackGoal);
        }

        // 3. 合并副本引擎威胁与自动传感威胁。
        var baseCount = 0;
        var encounterHazards = _sink.Hazards;
        var encounterMeta = _sink.HazardMeta;
        for (var i = 0; i < encounterHazards.Length && baseCount < _baseHazards.Length; i++)
        {
            _baseHazards[baseCount] = encounterHazards[i];
            _baseHazardMeta[baseCount] = encounterMeta[i];
            baseCount++;
        }

        for (var i = 0; i < sensedCount && baseCount < _baseHazards.Length; i++)
        {
            _baseHazards[baseCount] = _sensedHazards[i];
            _baseHazardMeta[baseCount] = _sensedHazardMeta[i];
            baseCount++;
        }
        _baseHazardCount = baseCount;

        // 4. 玩家平面速度 EMA 平滑限幅估计。
        var dt = nowSec - prevSampledSec;
        if (frame.Player.IsMoving == false || !_hasLastPlayerPos || dt is <= 0.005f or >= 0.5f)
        {
            _smoothedVelocityXZ = Vector2.Zero;
        }
        else
        {
            var delta = playerXZ - _lastPlayerXZ;
            var deltaSq = delta.LengthSquared();
            if (deltaSq <= 1e-6f || deltaSq >= VelocityTeleportResetDistSq)
            {
                _smoothedVelocityXZ = Vector2.Zero;
            }
            else
            {
                var rawVel = delta / dt;
                var rawSpeedSq = rawVel.LengthSquared();
                if (rawSpeedSq > MaxVelocityClampYalmsPerSec * MaxVelocityClampYalmsPerSec)
                    rawVel *= MaxVelocityClampYalmsPerSec / MathF.Sqrt(rawSpeedSq);

                var alpha = Math.Clamp(dt / VelocitySmoothingTimeConstSec, 0.20f, 0.65f);
                _smoothedVelocityXZ = Vector2.Lerp(_smoothedVelocityXZ, rawVel, alpha);
                var smoothSpeedSq = _smoothedVelocityXZ.LengthSquared();
                if (smoothSpeedSq > MaxVelocityClampYalmsPerSec * MaxVelocityClampYalmsPerSec)
                    _smoothedVelocityXZ *= MaxVelocityClampYalmsPerSec / MathF.Sqrt(smoothSpeedSq);
            }
        }
        var selfVelocityXZ = _smoothedVelocityXZ;
        _lastPlayerXZ = playerXZ;
        _hasLastPlayerPos = true;

        // 5. 动态物理地面采样与走廊滚动补丁按需预热（arena 已在步骤 2 前经门控求值）。
        // 战中场地形状/中心/尺寸切换或有界<->无界切换时清空旧即死学习边界，防止跨阶段沿用旧墙。
        if (!arena.IsUnbounded)
        {
            var arenaFingerprint = ComputeArenaFingerprint(in arena);
            if (_hasLastArenaFingerprint && arenaFingerprint != _lastArenaFingerprint)
                _deathwallLearner?.Reset();
            _lastArenaFingerprint = arenaFingerprint;
            _hasLastArenaFingerprint = true;
        }
        else if (_hasLastArenaFingerprint)
        {
            _deathwallLearner?.Reset();
            _lastArenaFingerprint = 0UL;
            _hasLastArenaFingerprint = false;
        }

        var entities = frame.Entities.Span;
        var corridorPatch = _corridorPatch ?? _patchSampler?.Patch;
        if (arena.IsUnbounded
            && _patchSampler is not null
            && corridorPatch is not null
            && !corridorPatch.HasAnchor
            && baseCount > 0)
        {
            Span<Vector2> fallbackEntities = stackalloc Vector2[16];
            var fallbackCount = CollectFallbackEntityPositions(entities, frame.Player.ObjectId, fallbackEntities);
            _patchSampler.UpdateFrame(playerPos3D, nowSec, fallbackEntitiesXZ: fallbackEntities[..fallbackCount]);
        }
        var activeCorridorPatch = arena.IsUnbounded && corridorPatch is { HasAnchor: true }
            ? corridorPatch
            : null;
        var inDuty = frame.Encounter.DutyState == DutyState.InProgress
            || frame.Encounter.InMission == true
            || frame.Encounter.InDeepDungeon == true
            || frame.Encounter.IsDutyStarted == true
            || frame.Encounter.IsDungeon == true
            || frame.Encounter.InBossBattle == true
            || frame.Encounter.IsHighEndDuty == true
            || (frame.Encounter.ContentId is > 0u)
            || (_condition is not null && (_condition[ConditionFlag.BoundByDuty]
                || _condition[ConditionFlag.BoundByDuty56]
                || _condition[ConditionFlag.BoundByDuty95]));
        var shouldSampleDynamicFloor = inCombat
            || baseCount > 0
            || !arena.IsUnbounded
            || hasEncounterEngine
            || inDuty;

        DynamicFloorGrid? activeFloorGrid = null;
        if (shouldSampleDynamicFloor)
        {
            _dynamicFloorSampler?.UpdateFrame(
                in frame,
                in arena,
                playerPos3D,
                nowSec,
                _encounterHost.ActiveDutyKey,
                curStageId,
                didResetRun,
                stageChanged);
            activeFloorGrid = _dynamicFloorSampler is { Grid.HasData: true }
                ? _dynamicFloorSampler.Grid
                : null;
        }
        else if (_dynamicFloorSampler is { Grid.HasAnchor: true } or { Grid.HasData: true })
        {
            _dynamicFloorSampler.Reset();
        }
        var learnedDeathwall = ArenaBounds.CreateUnbounded();
        if (_deathwallLearner is not null)
        {
            _deathwallLearner.Observe(
                in frame,
                in arena,
                activeFloorGrid,
                _baseHazards.AsSpan(0, baseCount),
                playerXZ,
                nowSec,
                inCombat,
                _arenaGate.IsBossEngaged);
            if (_deathwallLearner.HasLearnedBounds)
                learnedDeathwall = _deathwallLearner.LearnedBounds;
        }
        var domain = new WalkableDomain(arena, activeCorridorPatch, activeFloorGrid, learnedDeathwall);
        _lastDomain = domain;

        // 在动态地面采样与即死边界自学习更新完成后，再过滤覆盖闭合物理台面/学习边界或无界大圆的不可规避 AutoCast 全屏 AoE。
        if (baseCount > 0)
        {
            var writeIdx = 0;
            for (var i = 0; i < baseCount; i++)
            {
                if ((!arena.IsUnbounded && IsUnavoidableFullArenaAutoCircle(in _baseHazards[i], in _baseHazardMeta[i], in arena))
                    || (arena.IsUnbounded && IsUnsafeUnboundedAutoRaidwideCircle(
                        in _baseHazards[i],
                        in _baseHazardMeta[i],
                        in arena,
                        hasPlayerPos: true,
                        playerXZ,
                        activeFloorGrid,
                        hasLearnedDeathwall: _deathwallLearner is { HasLearnedBounds: true },
                        in learnedDeathwall)))
                {
                    continue;
                }
                if (writeIdx != i)
                {
                    _baseHazards[writeIdx] = _baseHazards[i];
                    _baseHazardMeta[writeIdx] = _baseHazardMeta[i];
                }
                writeIdx++;
            }
            baseCount = writeIdx;
            _baseHazardCount = baseCount;
        }

        if (activeFloorGrid is not null)
        {
            // 脚本预热时，未生效的默认场地可能属于另一位首领；
            // 深层迷宫非首领层（X1–X9）尚未进入 X0 首领房时同样校验门控后的 Unbounded 场地，避免对远端首领房误报 arena_mismatch。
            var useGatedArenaForValidation = !hasEncounterEngine
                || (frame.Encounter.InDeepDungeon == true && (!_arenaGate.IsBossEngaged || !_arenaGate.LastAllows));
            ref readonly var validationArena = ref (useGatedArenaForValidation ? ref arena : ref rawArena);
            var suppressOutsideFallback = HasLocalPlayerBoundaryDot(in frame)
                || (_deathwallLearner is { HasLearnedBounds: true });
            _arenaPhysicsValidator?.Observe(
                in validationArena,
                activeFloorGrid,
                playerXZ,
                nowSec,
                inCombat,
                _arenaGate.IsBossEngaged,
                _encounterHost.ActiveDutyKey,
                curStageId,
                _baseHazards.AsSpan(0, baseCount),
                suppressOutsideFallback: suppressOutsideFallback);

            if (activeFloorGrid is { HasData: true, HasCompletedInitialScan: true }
                && !arena.IsUnbounded
                && _arenaPhysicsValidator is { IsScriptBoundsFallbackActive: true })
            {
                arena = ArenaBounds.CreateUnbounded();
                _lastArenaBounds = arena;
                domain = new WalkableDomain(arena, activeCorridorPatch, activeFloorGrid, learnedDeathwall);
                _lastDomain = domain;

                if (baseCount > 0)
                {
                    var writeIdx = 0;
                    for (var i = 0; i < baseCount; i++)
                    {
                        if (IsUnsafeUnboundedAutoRaidwideCircle(
                            in _baseHazards[i],
                            in _baseHazardMeta[i],
                            in arena,
                            hasPlayerPos: true,
                            playerXZ,
                            activeFloorGrid,
                            hasLearnedDeathwall: _deathwallLearner is { HasLearnedBounds: true },
                            in learnedDeathwall))
                        {
                            continue;
                        }
                        if (writeIdx != i)
                        {
                            _baseHazards[writeIdx] = _baseHazards[i];
                            _baseHazardMeta[writeIdx] = _baseHazardMeta[i];
                        }
                        writeIdx++;
                    }
                    baseCount = writeIdx;
                    _baseHazardCount = baseCount;
                }
            }
        }

        // 6. 读取玩家免疫/冲刺状态、通用空间驻留锚点/增益阵与队友运动学快照。
        ReadPlayerMobilityStatuses(
            in frame,
            out var hasAntiKb,
            out var antiKbRemSec,
            out var hasSprint);
        var valueZones = CollectStationValueZones(in frame, entities, playerPos3D);
        var hasStationAnchor = valueZones.TryGetPrimarySelfAnchor(out var primaryStation);

        var partyRoster = earlyPartyRoster;
        var effectiveRole = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role);
        var localPartyPos = ResolveLocalPartyPosition(partyRoster.SelfPosition, effectiveRole);
        UpdateAllyKinematics(in frame, entities, nowSec);
        _allyPoseCount = FillAllyPoses(in frame, in partyRoster, _allyPoses);
        var localPlayerSlot = ResolveLocalPlayerPartySlot(in frame);

        // 仅在启用且允许机制接管时对外暴露选敌优先目标/禁打/停手/定向格挡信号（纯视觉辅助模式不干扰选敌）。
        _exposePriorityTargetSource = controlMove;

        return new PerceptionFrameSnapshot
        {
            IsActive = true,
            IsFrameExecutable = true,
            DidResetRun = didResetRun,
            TransitLandedEpochReset = transitLandedReset,
            InCombat = inCombat,
            ControlMovement = controlMove,
            HasEncounterEngine = hasEncounterEngine,
            NowSec = nowSec,
            NowMs = nowMs,
            SafetyMarginYalms = settings.Coop.SafetyMarginYalms,
            PlayerPos3D = playerPos3D,
            PlayerXZ = playerXZ,
            SelfVelocityXZ = selfVelocityXZ,
            SelfFacingRad = frame.Player.FacingRadians ?? 0f,
            LocalPlayerSlot = localPlayerSlot,
            CurrentStageId = curStageId,
            Arena = arena,
            LearnedDeathwall = learnedDeathwall,
            Domain = domain,
            PartyRoster = partyRoster,
            LocalPartyPosition = localPartyPos,
            BaseHazardCount = baseCount,
            AllyPoseCount = _allyPoseCount,
            HasAntiKnockbackImmunity = hasAntiKb,
            AntiKnockbackRemainingSec = antiKbRemSec,
            HasSprintStatus = hasSprint,
            ValueZones = valueZones,
            HasActiveStationAnchor = hasStationAnchor,
            ActiveStationCenterXZ = hasStationAnchor ? primaryStation.CenterXZ : Vector2.Zero,
            ActiveStationRadiusYalms = hasStationAnchor ? primaryStation.Param1 : 0f,
            ActiveStationSafeHorizonSec = hasStationAnchor ? primaryStation.SafeHorizonSec : 0f
        };
    }
}
