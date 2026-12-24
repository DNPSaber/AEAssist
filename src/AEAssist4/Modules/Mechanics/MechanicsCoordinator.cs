using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.Movement;
using Dalamud.Game.ClientState.Conditions;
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
    FacingLock = 5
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
/// Slim orchestrator replacing the former 2,438-line TrustCombatCoordinator god class.
/// Strictly lazy: when <see cref="MechanicsSettings.ComputeIsEffectivelyActive"/> is false
/// (disabled with standalone radar off, OR enabled with movement control, 2D radar, and 3D scene guides all off),
/// zero background threads are spawned, zero JSON catalogs are loaded, and zero solver
/// workspaces are allocated.
/// </summary>
public sealed class MechanicsCoordinator : ICombatFrameConsumer, IMicroMovementSource, IMechanicsRadarStateSource, IDisposable
{
    private const float KnockbackTakeoverLeadSec = 2.5f;
    private const float MovePlanEdgeDistanceYalms = 0.5f;
    private const float EmergencyArrivalToleranceYalms = 0.08f;
    private const float MaxVelocityClampYalmsPerSec = 10.0f;
    private const float VelocityTeleportResetDistSq = 25.0f;
    private const float VelocitySmoothingTimeConstSec = 0.08f;
    private const uint DirectorUpdateWipeFadeOut = 0x40000005u;
    private const uint DirectorUpdateWipeRecommenceAlt = 0x4000000Fu;
    private const uint DirectorUpdateWipeRecommence = 0x40000010u;
    private const float NormalMoveSpeedYalmsPerSec = 6.0f;
    private const float SprintMoveSpeedYalmsPerSec = 7.8f;
    private const long SlidecastWindowMaxMs = 450L;
    private const uint StatusSprint = 50u;
    private const uint StatusLeyLines = 737u;
    private const float DefaultGazeForbiddenHalfAngleRad = MathF.PI * 0.40f;
    private const float InvertGazeForbiddenHalfAngleRad = MathF.PI * 0.80f;
    private const float SafetyProbeHorizonSec = 1.5f;
    private const uint EntityDataIdLeyLines = 0x179u;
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
    private readonly AutoHazardSensor _hazardSensor;
    private readonly MechanicsSolveDispatcher _solveDispatcher;
    private readonly MechanicsWorldHintsChannel _hintsChannel;
    private readonly MechanicsUnplannedHitTracker _unplannedHits;
    private readonly ITimelineTurretGuidanceChannel? _turretGuidance;
    private readonly ICasterMoveCommitmentChannel? _moveCommitment;
    private readonly RollingWalkablePatch? _corridorPatch;
    private readonly CombatPositioningGoalChannel? _combatGoalChannel;
    private readonly RollingPatchSampler? _patchSampler;
    private readonly ICondition? _condition;
    private readonly IMemApiAura? _auras;
    private readonly IMemApiAction? _actions;
    private readonly MovementArbiter? _movementArbiter;
    private readonly MechanicsActuationCoordinator? _actuationCoordinator;
    private readonly EncounterMechanicSink _sink = new();
    private readonly BossArenaGate _arenaGate = new();
    private readonly CombinatorialSlotSolver _slotSolver = new();
    private readonly AllyKinematicsTracker _allyKinematics = new();
    private readonly CooperativeHazardResolver _coopResolver = new();
    private readonly HazardPrimitive[] _mergedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _resolvedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly CooperativeHazardVisual[] _coopVisuals = new CooperativeHazardVisual[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _mergedHazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _sensedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _sensedHazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly AllySnapshot[] _allySnapshots = new AllySnapshot[AllyKinematicsTracker.MaxTrackedAllies];
    private readonly TacticalAllyPose[] _allyPoses = new TacticalAllyPose[TacticalInputSlot.MaxAllies];
    private readonly SlotMemberState[] _slotMembers = new SlotMemberState[CombinatorialSlotSolver.MaxSize];
    private readonly SlotDebugEntry[] _slotDebugEntries = new SlotDebugEntry[CombinatorialSlotSolver.MaxStages];
    private readonly HazardPrimitive[] _futureHazards = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
    private readonly Vector2[] _nextStageSlotAnchors = new Vector2[TacticalInputSlot.MaxNextStageSlots];
    private readonly float[] _nextStageSlotDeadlines = new float[TacticalInputSlot.MaxNextStageSlots];
    private readonly KinematicsSpec[] _sortedKnockbacks = new KinematicsSpec[EncounterMechanicSink.MaxKnockbacks];
    private readonly RadarRenderSnapshot[] _radarBuffers = [new(), new()];
    private readonly Func<Vector3, bool> _positionSafeProbe;
    private readonly Func<Vector3, Vector3, bool> _dashSafeProbe;
    private int _mergedHazardCount;
    private int _resolvedHazardCount;
    private int _slotDebugCount;
    private int _readRadarIndex;
    private bool _hasRadarSnapshot;
    private bool _probesRegistered;
    private bool _wasActive;
    private bool _wasControllingMovement;
    private bool _wasInCombat;
    private bool _prevNeedsMove;
    private bool _prevWantSprint;
    private bool _isLeyLinesDisplaced;
    private long _leyLinesDisplacedSinceMs;
    private Vector2 _prevTargetXZ;
    private string _lastStageId = string.Empty;
    private Vector2 _lastPlayerXZ;
    private Vector2 _smoothedVelocityXZ;
    private float _lastSampledSec;
    private float _lastSafetyMargin = 0.25f;
    private bool _hasLastPlayerPos;
    private bool _playerDiedDuringCombat;
    private uint _lastTerritoryId;
    private ulong _lastRuntimeSessionId;
    private ArenaBounds _lastArenaBounds = ArenaBounds.CreateUnbounded();
    private WalkableDomain _lastDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
    private long _lastObservedTransitLandedAtMs;
    private bool _disposed;

    /// <summary>Constructs the slim mechanics coordinator.</summary>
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
        MechanicsActuationCoordinator? actuationCoordinator = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _encounterHost = encounterHost ?? throw new ArgumentNullException(nameof(encounterHost));
        _hazardSensor = hazardSensor ?? throw new ArgumentNullException(nameof(hazardSensor));
        _solveDispatcher = solveDispatcher ?? throw new ArgumentNullException(nameof(solveDispatcher));
        _hintsChannel = hintsChannel ?? throw new ArgumentNullException(nameof(hintsChannel));
        _unplannedHits = unplannedHits ?? throw new ArgumentNullException(nameof(unplannedHits));
        _turretGuidance = turretGuidance;
        _moveCommitment = moveCommitment;
        _corridorPatch = corridorPatch;
        _combatGoalChannel = combatGoalChannel;
        _patchSampler = patchSampler;
        _condition = condition;
        _auras = auras;
        _actions = actions;
        _movementArbiter = movementArbiter;
        _actuationCoordinator = actuationCoordinator;
        _positionSafeProbe = ProbeIsPositionSafe;
        _dashSafeProbe = ProbeIsDashSafe;
    }

    /// <summary>Latest micro-movement and facing-lock request for <see cref="MovementArbiter"/>.</summary>
    public MicroMovementRequest LatestMicroRequest { get; private set; } = MicroMovementRequest.None;

    /// <summary>Whether the last evaluated frame considered the player position safe.</summary>
    public bool LastPlayerThoughtSafe { get; private set; } = true;

    /// <summary>Last solved hazard count.</summary>
    public int LastHazardCount { get; private set; }

    /// <summary>Last combat-frame hostile presence flag (for DutyFlow).</summary>
    public bool LastHasNearbyHostiles { get; private set; }

    /// <summary>Whether the last frame actively requested movement takeover.</summary>
    public bool LastTakeoverActive { get; private set; }

    /// <summary>Reason corresponding to <see cref="LastTakeoverActive"/>.</summary>
    public MechanicsTakeoverReason LastTakeoverReason { get; private set; } = MechanicsTakeoverReason.None;

    /// <summary>Last effective arena bounds after <see cref="BossArenaGate"/> gating.</summary>
    public ArenaBounds LastArenaBounds => _lastArenaBounds;

    /// <summary>Boss arena gate diagnostic state.</summary>
    public bool IsBossEngaged => _arenaGate.IsBossEngaged;

    /// <summary>Whether the boss arena gate allowed bounds on the last frame.</summary>
    public bool LastArenaGateAllows => _arenaGate.LastAllows;

    /// <summary>Last signed distance inside the arena bounds (positive inside).</summary>
    public float LastArenaSignedDistanceInside => _arenaGate.LastSignedDistanceInside;

    /// <summary>Last published monotonic timestamp in seconds.</summary>
    public float LastSampledSec => _lastSampledSec;

    /// <summary>Read-only access to the encounter host diagnostics.</summary>
    public EncounterDebugInfo GetEncounterDebugInfo() => _encounterHost.GetDebugInfo();

    /// <summary>Read-only access to the solve dispatcher diagnostics.</summary>
    public SolveDispatchStats GetSolveStats() => _solveDispatcher.GetStats();

    /// <summary>Read-only access to recent unplanned hit records.</summary>
    public int CopyRecentUnplannedHits(Span<UnplannedHitRecord> destination) => _unplannedHits.CopyRecent(destination);

    /// <summary>Total unplanned hits observed.</summary>
    public int TotalUnplannedHitCount => _unplannedHits.TotalHitCount;

    /// <summary>Clears in-memory unplanned hit history.</summary>
    public void ClearUnplannedHitHistory() => _unplannedHits.ClearHistory();

    /// <summary>Copies the active merged hazards and metadata for diagnostics (zero allocation).</summary>
    public int CopyActiveHazards(Span<RadarHazardItem> destination)
    {
        var n = Math.Min(_mergedHazardCount, destination.Length);
        for (var i = 0; i < n; i++)
        {
            ref readonly var h = ref _mergedHazards[i];
            ref readonly var m = ref _mergedHazardMeta[i];
            destination[i] = new RadarHazardItem(h, MathF.Max(0f, h.EndSec - _lastSampledSec), m.ActionId, m.RuleId, m.Source);
        }

        return n;
    }

    /// <summary>Copies the active resolved hazard primitives for movement safety checks (zero allocation).</summary>
    public int CopyResolvedHazardPrimitives(Span<HazardPrimitive> destination)
    {
        var n = Math.Min(_resolvedHazardCount, destination.Length);
        if (n > 0)
            _resolvedHazards.AsSpan(0, n).CopyTo(destination);
        return n;
    }

    /// <summary>Copies active combinatorial slot solver diagnostics (zero allocation).</summary>
    public int CopySlotDebugEntries(Span<SlotDebugEntry> destination)
    {
        var n = Math.Min(_slotDebugCount, destination.Length);
        for (var i = 0; i < n; i++)
            destination[i] = _slotDebugEntries[i];
        return n;
    }

    /// <inheritdoc />
    public bool RequiresFullFrameSampling => _configuration.Mechanics.ComputeIsEffectivelyActive();

    /// <inheritdoc />
    public bool IsRadarVisible => _configuration.Mechanics.Radar.Enabled && _hasRadarSnapshot;

    /// <inheritdoc />
    public bool Is3DProjectionEnabled =>
        _configuration.Mechanics.Enabled && _configuration.Mechanics.Radar.ShowWorld3DOverlay && _hasRadarSnapshot;

    /// <inheritdoc />
    public RadarOrientationMode OrientationMode => _configuration.Mechanics.Radar.Orientation;

    /// <inheritdoc />
    public float ZoomScale => _configuration.Mechanics.Radar.ZoomScale;

    /// <inheritdoc />
    public bool TryGetSnapshot(out RadarRenderSnapshot snapshot)
    {
        if (!_hasRadarSnapshot)
        {
            snapshot = null!;
            return false;
        }

        snapshot = _radarBuffers[_readRadarIndex];
        return true;
    }

    /// <inheritdoc />
    public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped)
    {
        if (_disposed)
            return;

        var settings = _configuration.Mechanics;
        var active = settings.ComputeIsEffectivelyActive();
        if (!active || frame.Encounter.IsPvp == true)
        {
            if (_wasActive)
                DeactivateAndRelease();
            return;
        }

        var controlMove = settings.Enabled && settings.ControlMovement;
        if (_wasControllingMovement && !controlMove)
        {
            LatestMicroRequest = MicroMovementRequest.None;
            _hintsChannel.Deactivate();
            _probesRegistered = false;
            LastTakeoverActive = false;
            LastTakeoverReason = MechanicsTakeoverReason.VisualAssistOnly;
        }
        _wasControllingMovement = controlMove;
        _wasActive = true;

        var nowSec = frame.Header.SampledAtMs / 1000f;
        var territoryId = frame.Encounter.TerritoryId ?? 0u;
        var runtimeSessionId = frame.Header.RuntimeSessionId;
        var inCombat = frame.Player.InCombat == true;
        var isDead = frame.Player.IsDead == true;
        var locoFlags = _auras?.ReadLocomotionFlags() ?? PlayerLocomotionFlags.None;
        var isBetweenAreas = frame.Encounter.IsBetweenAreas == true
            || (locoFlags & PlayerLocomotionFlags.IsBetweenAreas) != 0
            || (_condition is not null && (_condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51]));
        var isOccupied = (locoFlags & PlayerLocomotionFlags.IsOccupied) != 0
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

        // 切区/换会话/团灭完全复位（回 Stages[0]）；同区小怪脱战仅清理瞬态并保留阶段。
        var combatEnded = _wasInCombat && !inCombat;
        if (territoryChanged || sessionChanged || wipeDirectorUpdate || combatEnded)
        {
            var isFullReset = territoryChanged || sessionChanged || wipeDirectorUpdate;
            var isWipeReset = isFullReset || _playerDiedDuringCombat || isDead || IsAllPartyDead(in frame);
            var hadPriorTerritory = _lastTerritoryId != 0u;
            _lastTerritoryId = territoryId;
            _lastRuntimeSessionId = runtimeSessionId;
            _encounterHost.ResetRun(preserveStage: !isWipeReset);
            _hazardSensor.ResetTransientEvents(preserveSequenceCursors: !isFullReset);
            _solveDispatcher.ResetTransientAndInvalidateEpoch();
            _unplannedHits.Reset();
            _arenaGate.Reset();
            _slotSolver.ResetAllStages();
            _allyKinematics.Reset();
            _coopResolver.Reset();
            _moveCommitment?.Clear();
            if (hadPriorTerritory && (territoryChanged || sessionChanged))
                (_corridorPatch ?? _patchSampler?.Patch)?.Reset();
            _actuationCoordinator?.Reset();
            _isLeyLinesDisplaced = false;
            _leyLinesDisplacedSinceMs = 0L;
            _slotDebugCount = 0;
            _mergedHazardCount = 0;
            _resolvedHazardCount = 0;
            _lastStageId = string.Empty;
            _prevNeedsMove = false;
            _prevWantSprint = false;
            _hasLastPlayerPos = false;
            _smoothedVelocityXZ = Vector2.Zero;
            if (!inCombat || isWipeReset)
                _playerDiedDuringCombat = false;
        }
        else if (_lastRuntimeSessionId == 0UL && runtimeSessionId != 0UL)
        {
            _lastRuntimeSessionId = runtimeSessionId;
        }

        // M-06: 死亡、读图、过场占用或坐标缺失时立即释放移动意图与通道并早退，绝不回退 Vector3.Zero 原点求解。
        if (isDead || isBetweenAreas || isOccupied || frame.Player.PositionYalms is not { } playerPos3D)
        {
            _wasInCombat = inCombat;
            _lastSampledSec = nowSec;
            LatestMicroRequest = MicroMovementRequest.None;
            LastTakeoverActive = false;
            LastTakeoverReason = MechanicsTakeoverReason.None;
            LastHazardCount = 0;
            _mergedHazardCount = 0;
            _resolvedHazardCount = 0;
            _hintsChannel.Deactivate();
            _probesRegistered = false;
            _hasLastPlayerPos = false;
            _smoothedVelocityXZ = Vector2.Zero;
            _solveDispatcher.ResetTransientAndInvalidateEpoch();
            return;
        }

        // 战中成功复活并继续作战时清除阵亡标记，避免后续正常击杀首领误判团灭。
        if (inCombat)
            _playerDiedDuringCombat = false;

        var prevSampledSec = _lastSampledSec;
        _wasInCombat = inCombat;
        _lastSampledSec = nowSec;
        if (_movementArbiter is not null && _movementArbiter.LastTransitLandedAtMs > _lastObservedTransitLandedAtMs)
        {
            _lastObservedTransitLandedAtMs = _movementArbiter.LastTransitLandedAtMs;
            _solveDispatcher.ResetTransientAndInvalidateEpoch();
        }
        _arenaGate.Observe(in frame);
        LastHasNearbyHostiles = HasAnyHostile(in frame);

        // 1. Evaluate active declarative duty engine or custom script (private EncounterRunState).
        _sink.BeginFrame(nowSec);
        var hasEncounterEngine = _encounterHost.EvaluateFrame(in frame, nowSec, unchecked((long)frame.Header.RuntimeSessionId), _sink);
        // 仅在战斗中且已确认与首领交战时才广播声明式阶段切换，避免小怪脱战重置时把 Stages[0] 误报为首领阶段。
        var curStageId = inCombat && _arenaGate.IsBossEngaged ? _encounterHost.ActiveStageId : string.Empty;
        if (!string.Equals(curStageId, _lastStageId, StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(curStageId))
                CombatLog.TrustPhase(_lastStageId.Length == 0 ? null : _lastStageId, curStageId, trigger: "stage_change", src: nameof(MechanicsCoordinator));
            _lastStageId = curStageId;
        }

        // 2. Sense automatic hazards with per-ID suppression for engine-owned ActionIds and Headmarkers
        // (non-engine-owned generic hazards remain sensed when a declarative engine is active).
        var engineOwnedIds = _sink.EngineOwnedActionIds;
        var engineOwnedHeadmarkers = _sink.EngineOwnedHeadmarkerIds;
        var suppressAllGeneric = hasEncounterEngine && engineOwnedIds.IsEmpty && _encounterHost.IsCustomScriptActive;
        var sensedCount = _hazardSensor.SenseHazards(
            in frame,
            _sensedHazards,
            _sensedHazardMeta,
            nowSec,
            suppressGenericEventHazards: suppressAllGeneric,
            engineOwnedActionIds: engineOwnedIds,
            engineOwnedHeadmarkerIds: engineOwnedHeadmarkers);

        // 3. Merge encounter hazards + sensed cast/event hazards with paired metadata.
        var mergedCount = 0;
        var encounterHazards = _sink.Hazards;
        var encounterMeta = _sink.HazardMeta;
        for (var i = 0; i < encounterHazards.Length && mergedCount < _mergedHazards.Length; i++)
        {
            _mergedHazards[mergedCount] = encounterHazards[i];
            _mergedHazardMeta[mergedCount] = encounterMeta[i];
            mergedCount++;
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < sensedCount && mergedCount < _mergedHazards.Length; i++)
        {
            _mergedHazards[mergedCount] = _sensedHazards[i];
            _mergedHazardMeta[mergedCount] = _sensedHazardMeta[i];
            mergedCount++;
        }

        var goal = _sink.HasGoal ? _sink.Goal : GoalSpec.None(settings.Coop.SoftMarginYalms);
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var dt = nowSec - prevSampledSec;
        // M-04: 轻量 EMA 平滑与限幅速度估计，避免单帧位置跳变或时间戳抖动拉爆异步外推拼接校验。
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

        var arena = _sink.HasArenaBounds ? _sink.ArenaBounds : ArenaBounds.CreateUnbounded();
        if (!_arenaGate.Allows(in arena, playerXZ))
            arena = ArenaBounds.CreateUnbounded();
        _lastArenaBounds = arena;

        // M-08: 移除对 HasNavexSupport == true 的硬过滤，让无 Navex 走廊降级补丁也能生效；首帧无锚点且有危险时按需预热。
        var corridorPatch = _corridorPatch ?? _patchSampler?.Patch;
        if (arena.IsUnbounded
            && _patchSampler is not null
            && corridorPatch is not null
            && !corridorPatch.HasAnchor
            && mergedCount > 0)
        {
            Span<Vector2> fallbackEntities = stackalloc Vector2[16];
            var fallbackCount = CollectFallbackEntityPositions(entities, frame.Player.ObjectId, fallbackEntities);
            _patchSampler.UpdateFrame(playerPos3D, nowSec, fallbackEntitiesXZ: fallbackEntities[..fallbackCount]);
        }
        var activeCorridorPatch = arena.IsUnbounded && corridorPatch is { HasAnchor: true }
            ? corridorPatch
            : null;
        var domain = new WalkableDomain(arena, activeCorridorPatch);
        _lastDomain = domain;
        _lastSafetyMargin = settings.Coop.SafetyMarginYalms;

        // 4. Read mobility/immunity statuses, convert non-exempt knockbacks into solver pre-image hazards,
        //    update ally kinematics, and run cooperative SRD hazard resolution.
        var nowMs = frame.Header.SampledAtMs;
        ReadPlayerMobilityStatuses(
            in frame,
            out var hasAntiKb,
            out var antiKbRemSec,
            out var hasSprint,
            out var hasLeyLinesStatus);

        var localPlayerSlot = ResolveLocalPlayerPartySlot(in frame);
        if (!arena.IsUnbounded && _sink.Knockbacks.Length > 0)
        {
            var kbs = _sink.Knockbacks;
            for (var i = 0; i < kbs.Length && mergedCount < _mergedHazards.Length; i++)
            {
                if (!kbs[i].TargetPartyMask.IsEmpty && !kbs[i].TargetPartyMask.Has(localPlayerSlot))
                    continue;

                var preImage = kbs[i].ToKnockbackPreImage();
                if (preImage.IsExemptByImmunity(hasAntiKb, antiKbRemSec, nowSec))
                    continue;

                var kbPrim = preImage.ToHazardPrimitive(in arena, id: unchecked(0x4B42_0000u ^ (uint)i));
                _mergedHazards[mergedCount] = kbPrim;
                _mergedHazardMeta[mergedCount] = new HazardMetadata(0u, kbPrim.Id, HazardSourceKind.Declarative);
                mergedCount++;
            }
        }

        _mergedHazardCount = mergedCount;
        LastHazardCount = mergedCount;
        var rawActiveHazards = _mergedHazards.AsSpan(0, mergedCount);

        var partyRoster = PartyPositionResolver.ResolveDeterministic(in frame);
        UpdateAllyKinematics(in frame, entities, nowSec);

        var moveSpeed = hasSprint ? SprintMoveSpeedYalmsPerSec : NormalMoveSpeedYalmsPerSec;
        var isTurretMode = frame.Player.Role is JobRole.MagicDps or JobRole.Healer;
        var effectiveGcdSec = frame.ExecutionWindow.GcdDurationMs is { } gcdMs && gcdMs > 100
            ? gcdMs / 1000f
            : 2.5f;
        var leyLinesCenterXZ = Vector2.Zero;
        var hasLeyLinesCenter = hasLeyLinesStatus
            && TryFindPlayerLeyLinesCenter(entities, frame.Player.ObjectId, out leyLinesCenterXZ);
        var isCasting = frame.Player.IsCasting == true;

        var coopOut = _coopResolver.Resolve(
            rawActiveHazards,
            _allyKinematics,
            settings.Coop.ToSrdOptions(),
            playerXZ,
            moveSpeed,
            nowSec,
            settings.Coop.SafetyMarginYalms,
            _resolvedHazards,
            _coopVisuals);
        var activeHazards = _resolvedHazards.AsSpan(0, coopOut.ResolvedHazardCount);
        _resolvedHazardCount = coopOut.ResolvedHazardCount;

        // 5. Solve combinatorial slots if emitted by the active encounter engine/script and feed anchor back into goal.
        var hasSlotGoal = EvaluateSlots(
            in frame,
            in partyRoster,
            playerXZ,
            nowSec,
            isCasting,
            hasLeyLinesCenter,
            leyLinesCenterXZ,
            out var slotGoal,
            out var slotGoalMandatory,
            out var slotGoalDeadlineSec,
            _nextStageSlotAnchors,
            _nextStageSlotDeadlines,
            out var nextStageSlotCount);
        var goalIsMandatory = _sink.GoalIsMandatory;
        var goalDeadlineSec = _sink.HasGoal ? _sink.GoalDeadlineSec : float.PositiveInfinity;
        if (hasSlotGoal && (!_sink.HasGoal || !_sink.GoalIsMandatory))
        {
            goal = slotGoal;
            goalIsMandatory = slotGoalMandatory;
            goalDeadlineSec = slotGoalDeadlineSec;
        }
        if (goal.DeadlineSec > 0f && float.IsFinite(goal.DeadlineSec))
            goalDeadlineSec = float.IsFinite(goalDeadlineSec) ? MathF.Min(goalDeadlineSec, goal.DeadlineSec) : goal.DeadlineSec;

        var futureHazardCount = _encounterHost.CollectDeferredSequenceHazards(
            nowSec,
            TacticalPipelineKernel.DefaultLookaheadHorizonSec,
            _futureHazards);

        // 6. Build ally poses (with real PartyPosition & smoothed velocity), read turret guidance, and solve avoidance.
        var allyCount = FillAllyPoses(in frame, in partyRoster, _allyPoses);

        var holdPolicyMode = TimelineTurretHoldMode.Default;
        var hasPreferredAm = false;
        PreferredAmAlliesHint preferredAmHint = default;
        var isInsideActiveLeyLines = hasLeyLinesCenter
            && Vector2.DistanceSquared(playerXZ, leyLinesCenterXZ)
                <= LeyLinesDisplacedResetRadiusYalms * LeyLinesDisplacedResetRadiusYalms;

        if (_turretGuidance is not null && isTurretMode)
        {
            if (_turretGuidance.TryGetHoldPolicy(nowMs, out var holdPolicy))
                holdPolicyMode = holdPolicy.Mode;

            // Level 0 survival > Level 1 cast integrity > Level 2 script guidance:
            // Only inject a script pre-position anchor when no mandatory encounter/slot goal exists,
            // the player is not inside active Ley Lines, hold mode does not prefer staying,
            // and the anchor is walkable, safe, and within detour cap.
            if (!_sink.HasGoal
                && !hasSlotGoal
                && !isInsideActiveLeyLines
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
                }
            }

            hasPreferredAm = _turretGuidance.TryGetPreferredAmAllies(nowMs, out preferredAmHint);
        }

        var hasValidTarget = FrameQuery.HasAttackableTarget(in frame);
        var hasAttackableHostile = hasValidTarget || HasAnyAttackableHostile(entities);
        var currentlyUntargetable = inCombat && !hasAttackableHostile;
        var targetabilityFlags = TargetabilityFlags.None;
        if (hasValidTarget)
            targetabilityFlags |= TargetabilityFlags.HasValidTarget;
        if (currentlyUntargetable)
            targetabilityFlags |= TargetabilityFlags.CurrentlyUntargetable;

        // 当走廊避险存在活跃 AoE 且无强制机制/槽位目标时，融合近距战斗走位的攻击环 GoalSpec。
        if (!_sink.HasGoal
            && !hasSlotGoal
            && goal.Kind == GoalKind.None
            && activeHazards.Length > 0
            && _combatGoalChannel is not null
            && _combatGoalChannel.TryGetActive(nowMs, out var closeCombatGoal))
        {
            goal = closeCombatGoal;
        }

        // Universal zero-DPS-cost downtime interior recovery: when a turret caster has no valid target,
        // no active hazards/goals/Ley Lines, and is stranded near a bounded arena wall (< 3.5y inset),
        // gently step off the wall back inside healer range (r <= 11.5y).
        if (isTurretMode
            && !hasValidTarget
            && !_sink.HasGoal
            && !hasSlotGoal
            && goal.Kind == GoalKind.None
            && !isInsideActiveLeyLines
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay
            && activeHazards.Length == 0
            && !domain.Arena.IsUnbounded
            && domain.Arena.SignedDistanceInside(playerXZ, applyPlayerInset: true) < 3.5f)
        {
            goal = GoalSpec.CreatePointAnchor(domain.Arena.Center, deadbandYalms: 11.5f, anchorWeight: 1.0f);
        }

        CasterMoveCommitment commitment = default;
        var hasCommitment = _moveCommitment is not null
            && isTurretMode
            && _moveCommitment.TryGetLatest(nowMs, out commitment)
            && commitment.IsValid;

        var castTotalSec = 0f;
        if (isCasting && FrameQuery.TryFindEntity(frame, frame.Player.ObjectId, out var selfEnt) && selfEnt.CastTotalMs is { } totMs && totMs > 0)
            castTotalSec = totMs / 1000f;

        var traversalState = BuildTraversalStateSnapshot(
            in frame,
            playerPos3D,
            nowSec,
            _sink.StateBindings,
            _sink.PlatformIslands);

        var castRemainingMs = frame.Player.CastRemainingMs;
        var playerState = new SolverPlayerState
        {
            Position = playerXZ,
            MoveSpeedYalmsPerSec = moveSpeed,
            IsCasting = isCasting,
            RemainingCastSec = castRemainingMs is { } rem && rem > 0 ? rem / 1000f : 0f,
            SlidecastWindowActive = isCasting && castRemainingMs is > 0 and <= SlidecastWindowMaxMs,
            HasObservedAntiKnockbackImmunity = hasAntiKb,
            AntiKnockbackImmunityRemainingSec = antiKbRemSec,
            EffectiveGcdSec = effectiveGcdSec,
            HasActiveLeyLines = hasLeyLinesCenter,
            ActiveLeyLinesCenterXZ = leyLinesCenterXZ,
            CurrentCastTotalSec = castTotalSec,
            NextCastDurationSec = hasCommitment ? Math.Max(0, commitment.PlannedNextCastMs) / 1000f : null,
            StopFlushMarginSec = hasCommitment && commitment.StopFlushMarginMs > 0
                ? commitment.StopFlushMarginMs / 1000f
                : 0f,
            TraversalState = traversalState
        };
        // 凝视禁止弧、强制移动与回返锚点预锁向窗（M-07）：统一按 ComputeFacingPreLockSec 判定。
        Span<ForbiddenFacingArc> forbiddenArcs = stackalloc ForbiddenFacingArc[EncounterMechanicSink.MaxGazes];
        var forbiddenArcCount = BuildGazeForbiddenArcs(_sink.Gazes, playerXZ, forbiddenArcs);
        var selfFacingRad = frame.Player.FacingRadians ?? 0f;
        var latencyBudget = new LatencyBudgetModel(settings.NetworkLatencyCapMs, hasRttSample: true);
        var solvedGazeFacing = selfFacingRad;
        var gazeFacingLocked = forbiddenArcCount > 0
            && SyncRealtimeGuard.TrySolveMinimumSafeFacing(
                selfFacingRad,
                nowSec,
                in latencyBudget,
                forbiddenArcs[..forbiddenArcCount],
                ReadOnlySpan<ForbiddenFacingArc>.Empty,
                out solvedGazeFacing);
        var forcedMarchLocked = TryResolvePreLockForcedMarchFacing(
            _sink.ForcedMarches,
            localPlayerSlot,
            nowSec,
            in latencyBudget,
            out var forcedMarchFacingRad);
        var temporalAnchorLocked = TryResolvePreLockTemporalAnchorFacing(
            _sink.TemporalAnchors,
            nowSec,
            in latencyBudget,
            out var temporalAnchorFacingRad);
        var effectiveLockedFacingRad = temporalAnchorLocked
            ? temporalAnchorFacingRad
            : (forcedMarchLocked
                ? forcedMarchFacingRad
                : (gazeFacingLocked
                    ? solvedGazeFacing
                    : (_sink.LockedFacingRad is { } forcedFace && float.IsFinite(forcedFace) ? forcedFace : (float?)null)));
        var facingPreLockActive = temporalAnchorLocked
            || forcedMarchLocked
            || gazeFacingLocked
            || effectiveLockedFacingRad.HasValue;

        // M-05: 透传本帧静止/热病/冻结/加速度炸弹时间窗至调度器与护栏。
        var effectiveStillness = _sink.StillnessWindow.IsActive
            && (_sink.StillnessTargetPartyMask.IsEmpty || _sink.StillnessTargetPartyMask.Has(localPlayerSlot))
            ? _sink.StillnessWindow
            : default;

        var playerInDangerHint = IsPointInsideAnyHazard(activeHazards, playerXZ, nowSec, settings.Coop.SafetyMarginYalms);
        var result = _solveDispatcher.SolveFrame(
            in domain,
            in arena,
            activeHazards,
            in goal,
            in playerState,
            nowSec,
            nowMs,
            selfVelocityXZ,
            selfFacingRad,
            _allyPoses.AsSpan(0, allyCount),
            playerInDangerHint,
            turretModeEnabled: isTurretMode,
            branchRegions: _sink.BranchRegions,
            activeBranchMask: _sink.ActiveBranchMask,
            resolvedBranchId: _sink.ResolvedBranchId,
            hasResolvedBranch: _sink.HasResolvedBranch,
            holdPolicyMode: holdPolicyMode,
            forbiddenArcs: forbiddenArcs[..forbiddenArcCount],
            goalDeadlineSec: goalDeadlineSec,
            futureHazards: _futureHazards.AsSpan(0, futureHazardCount),
            nextStageSlotAnchors: _nextStageSlotAnchors.AsSpan(0, nextStageSlotCount),
            nextStageSlotDeadlines: _nextStageSlotDeadlines.AsSpan(0, nextStageSlotCount),
            stillnessWindow: effectiveStillness,
            platformIslands: _sink.PlatformIslands,
            affordances: _sink.Affordances);

        // M-08: 无界走廊 L0 解析落点按需经 RollingPatchSampler.ValidateL0LandingPoint 兜底校验（每帧至多 3 次，严格受控 IPC 预算）。
        if (arena.IsUnbounded && _patchSampler is not null && _patchSampler.Patch.HasAnchor)
        {
            const int MaxL0LandingValidationRetries = 3;
            for (var validationAttempt = 0;
                 validationAttempt < MaxL0LandingValidationRetries
                 && result.NeedsMove
                 && result.Tier == SolveTier.L0Analytic;
                 validationAttempt++)
            {
                if (_patchSampler.ValidateL0LandingPoint(playerPos3D, result.TargetPoint, nowSec))
                    break;

                var blockedVec = result.TargetPoint - playerXZ;
                if (blockedVec.LengthSquared() > 1e-4f)
                    _patchSampler.RecordBlockedDirection(playerXZ, blockedVec, nowSec);

                domain = new WalkableDomain(arena, _patchSampler.Patch);
                _lastDomain = domain;
                _solveDispatcher.ResetTransientAndInvalidateEpoch();
                result = _solveDispatcher.SolveFrame(
                    in domain,
                    in arena,
                    activeHazards,
                    in goal,
                    in playerState,
                    nowSec,
                    nowMs,
                    selfVelocityXZ,
                    selfFacingRad,
                    _allyPoses.AsSpan(0, allyCount),
                    playerInDangerHint,
                    turretModeEnabled: isTurretMode,
                    branchRegions: _sink.BranchRegions,
                    activeBranchMask: _sink.ActiveBranchMask,
                    resolvedBranchId: _sink.ResolvedBranchId,
                    hasResolvedBranch: _sink.HasResolvedBranch,
                    holdPolicyMode: holdPolicyMode,
                    forbiddenArcs: forbiddenArcs[..forbiddenArcCount],
                    goalDeadlineSec: goalDeadlineSec,
                    futureHazards: _futureHazards.AsSpan(0, futureHazardCount),
                    nextStageSlotAnchors: _nextStageSlotAnchors.AsSpan(0, nextStageSlotCount),
                    nextStageSlotDeadlines: _nextStageSlotDeadlines.AsSpan(0, nextStageSlotCount),
                    stillnessWindow: effectiveStillness,
                    platformIslands: _sink.PlatformIslands,
                    affordances: _sink.Affordances);
            }
        }

        // 合并求解器/实时护栏产出的定向弹跳垫锁向（仅当无更高优先级的脚本锁向或凝视锁向时生效）。
        if (effectiveLockedFacingRad is null)
        {
            var guardDec = _solveDispatcher.LastGuardDecision;
            if (guardDec.HasFacingLock && float.IsFinite(guardDec.LockedFacingRad))
            {
                effectiveLockedFacingRad = guardDec.LockedFacingRad;
            }
            else if (_solveDispatcher.LastHasActiveTransitionAction)
            {
                var activeSeg = _solveDispatcher.LastActiveTransitionSegment;
                if (activeSeg.HasFacingLock
                    && (activeSeg.Flags & TrajectorySegmentFlags.RequiresFacingLockForTrigger) != 0
                    && float.IsFinite(activeSeg.LockedFacingRad))
                {
                    effectiveLockedFacingRad = activeSeg.LockedFacingRad;
                }
            }
        }

        // 6.5. 单线程非平面执行协调器（全部自动开关关闭时严格干跑顾问模式，不发起移动/交互/特殊技能）。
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
                IsPlayerCasting = isCasting,
                IsActionsSuppressed = _sink.SuppressActions,
                ImminentSpecialMode = _sink.ImminentSpecialMode,
                ControlMovement = controlMove,
                AutoInteractInCombat = settings.Enabled && settings.AutoInteractInCombat,
                AutoUseMechanicDutyActions = settings.Enabled && settings.AutoUseMechanicDutyActions,
                IsUserManualOverride = _movementArbiter?.Owner == MovementOwner.UserManualOverride,
                IsInTransitLockout = _movementArbiter?.IsInTransitLockout == true || traversalState.IsAirborneOrLocked,
                LastTransitLandedAtMs = _movementArbiter?.LastTransitLandedAtMs ?? 0L,
                HasActiveTransition = _solveDispatcher.LastHasActiveTransitionAction,
                ActiveTransitionSegment = _solveDispatcher.LastActiveTransitionSegment,
                TraversalState = traversalState,
                GcdRemainingMs = gcdRemMs
            };
            actuationOut = _actuationCoordinator.Update(in actInput);
        }

        // Track continuous duration spent outside the active Ley Lines disk.
        if (!hasLeyLinesCenter || Vector2.Distance(playerXZ, leyLinesCenterXZ) <= LeyLinesDisplacedResetRadiusYalms)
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

        // 6. Edge-log move plan & sprint decisions into CombatLog.
        var modeTag = controlMove ? "takeover" : "assist_only";
        if (result.NeedsMove != _prevNeedsMove
            || (result.NeedsMove && Vector2.Distance(result.TargetPoint, _prevTargetXZ) > MovePlanEdgeDistanceYalms))
        {
            _prevNeedsMove = result.NeedsMove;
            _prevTargetXZ = result.TargetPoint;
            CombatLog.TrustMovePlan(
                result.Tier.ToString(),
                result.TargetPoint.X,
                result.TargetPoint.Y,
                Vector2.Distance(playerXZ, result.TargetPoint),
                urgency: float.IsFinite(result.TimeUntilMandatoryMoveSec) ? Math.Max(0.0, 10.0 - result.TimeUntilMandatoryMoveSec) : 0.0,
                reason: modeTag,
                src: nameof(MechanicsCoordinator));
        }

        if (result.WantSprint != _prevWantSprint)
        {
            _prevWantSprint = result.WantSprint;
            CombatLog.TrustSprintPlan(
                result.WantSprint ? "request" : "clear",
                Vector2.Distance(playerXZ, result.TargetPoint),
                float.IsFinite(result.TimeUntilMandatoryMoveSec) ? result.TimeUntilMandatoryMoveSec : -1.0,
                hasSprintReady: settings.AutoSprintEnabled,
                reason: modeTag,
                src: nameof(MechanicsCoordinator));
        }

        // 7. Strict movement takeover gating (anti-starvation for player / DutyFlow).
        var stillnessEnforced = effectiveStillness.IsEnforcedAt(nowSec, in latencyBudget)
            || _solveDispatcher.LastGuardReason == RealtimeGuardReason.StillnessEmergencyStop;
        var hasActiveHazardOrBranch = activeHazards.Length > 0
            || _sink.ActiveBranchMask != 0
            || _solveDispatcher.LastHasActiveTransitionAction
            || _sink.Affordances.Length > 0;
        var takeoverReason = MechanicsTakeoverReason.None;
        var takeoverActive = !stillnessEnforced && ShouldTakeOverMovement(
            controlMove,
            isTurretMode,
            in result,
            in goal,
            goalIsMandatory,
            playerXZ,
            in playerState,
            hasActiveHazardOrBranch,
            domain.Arena.IsUnbounded,
            effectiveLockedFacingRad,
            _sink.Knockbacks,
            nowSec,
            localPlayerSlot,
            out takeoverReason);
        LastTakeoverActive = takeoverActive;
        LastTakeoverReason = takeoverReason;

        // Hard safety invariant: EmergencyBreak (slackSec < 0) unconditionally vetoes CasterMoveCommitment.
        var emergencyVeto = result.Regime == CasterMovementRegime.EmergencyBreak
            || result.MustInterruptCast
            || result.SlackToDeadlineSec < 0f;
        var reqNeedStop = !emergencyVeto
            && hasCommitment
            && commitment.NeedStopBeforeNextCast
            && commitment.PlannedNextCastMs > 0;
        var reqMarginMs = reqNeedStop ? commitment.StopFlushMarginMs : 60;
        var reqPlannedCastMs = reqNeedStop ? commitment.PlannedNextCastMs : 0;

        var isHardDanger = playerInDangerHint
            || (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(playerXZ))
            || result.Tier == SolveTier.Unavoidable;
        var willMoveThisFrame = !stillnessEnforced && (isTurretMode ? result.MovePermittedNow : result.NeedsMove);

        // M-07: 预锁向窗内，强制移动/回返锚点或凝视方向会被位移破坏时优先保朝向，禁止同帧 MoveTowards 覆写 SetFacing。
        var preferFacingOverMove = false;
        if (effectiveLockedFacingRad is { } lockedFace && float.IsFinite(lockedFace))
        {
            if (temporalAnchorLocked || forcedMarchLocked)
            {
                preferFacingOverMove = true;
            }
            else if (gazeFacingLocked)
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
                            forbiddenArcs[..forbiddenArcCount],
                            nowSec,
                            in latencyBudget))
                    {
                        preferFacingOverMove = true;
                    }
                }
            }
        }

        if (controlMove)
        {
            if (stillnessEnforced)
            {
                // M-05: 静止/热病/冻结/加速度炸弹窗内强制锁停移动并占锁保护，绝不穿透给 MacroNavex/CombatPositioning。
                LatestMicroRequest = new MicroMovementRequest(
                    IsActive: false,
                    HasActiveHazard: true,
                    TargetPoint3D: playerPos3D,
                    LockedFacingRad: effectiveLockedFacingRad,
                    AllowMoveWhileCasting: false,
                    IsTurretMode: isTurretMode,
                    AllowEmergencyBreak: false,
                    HoldPosition: true,
                    PreferFacingOverMove: preferFacingOverMove);
            }
            else if (takeoverActive && actuationOut.RequestStopMove)
            {
                // 非平面交互/副本特殊技能触发窗要求急停，保持 Micro 占锁避免穿透给下层寻路。
                LatestMicroRequest = new MicroMovementRequest(
                    IsActive: false,
                    HasActiveHazard: true,
                    TargetPoint3D: playerPos3D,
                    LockedFacingRad: effectiveLockedFacingRad,
                    AllowMoveWhileCasting: false,
                    IsTurretMode: isTurretMode,
                    AllowEmergencyBreak: false,
                    HoldPosition: true,
                    PreferFacingOverMove: preferFacingOverMove);
            }
            else if (takeoverActive)
            {
                // M-02: 真处于硬危险区且需应急脱险时透传 0.08y 紧到达容差，根除 0.05y vs 0.30y 边缘停步死锁。
                var emergencyTol = isHardDanger && willMoveThisFrame
                    ? EmergencyArrivalToleranceYalms
                    : (float?)null;
                LatestMicroRequest = MicroMovementRequest.FromSolverResult(
                    in result,
                    playerPos3D.Y,
                    hasActiveHazard: true,
                    lockedFacingRad: effectiveLockedFacingRad,
                    isTurretMode: isTurretMode,
                    needStopBeforeNextCast: reqNeedStop,
                    stopFlushMarginMs: reqMarginMs,
                    plannedNextCastMs: reqPlannedCastMs,
                    holdPosition: !willMoveThisFrame && (hasActiveHazardOrBranch || goalIsMandatory || effectiveLockedFacingRad.HasValue),
                    arrivalToleranceYalms: emergencyTol,
                    preferFacingOverMove: preferFacingOverMove);
            }
            else if (result.PlanNeedsMove
                || (goalIsMandatory && !goal.IsSatisfiedAt(playerXZ, playerState.HasActiveLeyLines))
                || _sink.ActiveBranchMask != 0
                || IsPointInsideAnyHazard(
                    activeHazards,
                    playerXZ,
                    nowSec,
                    settings.Coop.SafetyMarginYalms + settings.Coop.ExtraSafetyClearanceYalms + 1.5f))
            {
                // M-02: 仅当玩家临近活跃 AoE 边缘、炮台计划待机、必踩目标未满足或处于随机分支时保持 Micro 保锁防乒乓，避免冻结远距安全的战斗走位与拉怪跑图。
                LatestMicroRequest = new MicroMovementRequest(
                    IsActive: false,
                    HasActiveHazard: true,
                    TargetPoint3D: playerPos3D,
                    LockedFacingRad: effectiveLockedFacingRad,
                    AllowMoveWhileCasting: false,
                    IsTurretMode: isTurretMode,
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

            var effectiveSpecialMode = stillnessEnforced && effectiveStillness.Mode != WorldSpecialMode.None
                ? effectiveStillness.Mode
                : _sink.ImminentSpecialMode;
            var movementProhibited = stillnessEnforced
                || effectiveSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing;
            var wouldMissSprintDeadline = float.IsFinite(result.TimeUntilMandatoryMoveSec)
                && result.TimeUntilMandatoryMoveSec >= 0f
                && (result.RequiredMoveDistanceYalms / SprintMoveSpeedYalmsPerSec) > result.TimeUntilMandatoryMoveSec;

            var recAllyId = 0UL;
            var teleportGain = 0f;
            var teleportSafe = false;
            if (isTurretMode
                && !movementProhibited
                && (activeHazards.Length > 0 || goalIsMandatory)
                && result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak
                && (result.RequiredMoveDistanceYalms >= MinTeleportTriggerDistYalms || wouldMissSprintDeadline))
            {
                teleportSafe = TrySelectRecommendedTeleportAlly(
                    in frame,
                    in partyRoster,
                    in domain,
                    playerXZ,
                    result.TargetPoint,
                    activeHazards,
                    rawActiveHazards,
                    nowSec,
                    settings.Coop.SafetyMarginYalms,
                    moveSpeed,
                    wouldMissSprintDeadline,
                    result.TimeUntilMandatoryMoveSec,
                    hasPreferredAm,
                    in preferredAmHint,
                    out recAllyId,
                    out teleportGain);
            }

            // Align Ley Lines center / BtL chord safety window with the solver's L0 lookahead horizon so
            // cast-deferred hazards (e.g., 5.7s Donut casts) cannot look safe to BtL while the solver walks BLM out.
            var leyLinesSafetyHorizonSec = MathF.Max(
                LeyLinesCenterSafeHorizonSec,
                settings.Coop.ToSolverConfig().L0HorizonSafeSec);
            var solverLeavingLeyLines = hasLeyLinesCenter
                && IsSolverLeavingLeyLines(in result, leyLinesCenterXZ, EffectiveLeyLinesRadiusYalms);
            var isLeyLinesCenterSafe = hasLeyLinesCenter
                && domain.ContainsWalkable(leyLinesCenterXZ, nowSec)
                && EvaluateMinHazardSdfOverWindow(activeHazards, leyLinesCenterXZ, nowSec, nowSec + leyLinesSafetyHorizonSec, settings.Coop.SafetyMarginYalms) >= 0f;
            var isBetweenTheLinesPathSafe = hasLeyLinesCenter
                && isLeyLinesCenterSafe
                && !movementProhibited
                && !solverLeavingLeyLines
                && IsSegmentSafeForTeleport(
                    in domain,
                    activeHazards,
                    playerXZ,
                    leyLinesCenterXZ,
                    nowSec,
                    nowSec + leyLinesSafetyHorizonSec,
                    settings.Coop.SafetyMarginYalms);

            var hintsCtx = new MechanicsSolverHintsContext
            {
                SampledAtMs = nowMs,
                IsMovingToSafety = !stillnessEnforced && takeoverActive && (isTurretMode
                    ? (result.MovePermittedNow && result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak)
                    : result.NeedsMove),
                NextKnockbackInSec = _sink.NextKnockbackInSec,
                KnockbackLeadMs = 3_000,
                NextRaidwideInSec = _sink.NextRaidwideInSec,
                RaidwideLeadMs = 5_000,
                NextTankBusterInSec = _sink.NextTankBusterInSec,
                TankBusterLeadMs = 5_000,
                ShouldCleanseMask = _sink.ShouldCleanseMask,
                TankBusterPlayersMask = _sink.TankBusterPlayersMask,
                SuppressActions = _sink.SuppressActions
                    || (stillnessEnforced && effectiveSpecialMode is WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing),
                SuppressTargetFacingActions = facingPreLockActive,
                ImminentSpecialMode = effectiveSpecialMode,
                ForbiddenDirectionsActive = facingPreLockActive || _sink.ForbiddenDirectionsActive,
                HasActiveModule = hasEncounterEngine || mergedCount > 0 || effectiveStillness.IsActive,
                IsTurretMode = isTurretMode,
                EffectiveMoveSpeedYalmsPerSec = moveSpeed,
                RecommendedTeleportAllyObjectId = recAllyId,
                TeleportGainYalms = teleportGain,
                IsTeleportLandingSafe = teleportSafe,
                HasActiveLeyLinesCenter = hasLeyLinesCenter,
                ActiveLeyLinesCenterXZ = leyLinesCenterXZ,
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
                TargetabilityFlags = targetabilityFlags
            };

            if (!_probesRegistered)
            {
                _hintsChannel.SetGeometrySafetyProbes(_positionSafeProbe, _dashSafeProbe);
                _probesRegistered = true;
            }

            _hintsChannel.PublishFromSolver(in result, in hintsCtx, _sink.PriorityTarget);
            if (actuationOut.RequestHoldCasts && !_hintsChannel.LatestOutput.HoldCasts)
            {
                var held = _hintsChannel.LatestOutput with { HoldCasts = true };
                _hintsChannel.Publish(in held, nowMs, _sink.PriorityTarget);
            }
        }
        else
        {
            // Pure visual-assist mode: never emit micro movement and never hold casts or world hints.
            LatestMicroRequest = MicroMovementRequest.None;
            _hintsChannel.Deactivate();
            _probesRegistered = false;
        }

        LastPlayerThoughtSafe = !result.NeedsMove && result.Tier != SolveTier.Unavoidable;
        var hitHint = $"tier={result.Tier},mode={modeTag}";
        _unplannedHits.ObserveFrame(in frame, LastPlayerThoughtSafe, hitHint);

        // 8. Publish shared double-buffered snapshot for 2D radar and/or 3D scene guides.
        var needVisual = settings.Radar.Enabled || (settings.Enabled && settings.Radar.ShowWorld3DOverlay);
        if (needVisual)
        {
            PublishVisualSnapshot(
                in frame,
                playerPos3D,
                in arena,
                rawActiveHazards,
                activeHazards,
                _mergedHazardMeta.AsSpan(0, mergedCount),
                in result,
                in playerState,
                localPlayerSlot,
                nowSec,
                controlMove,
                hasEncounterEngine);
        }
        else
        {
            _hasRadarSnapshot = false;
        }
    }

    /// <inheritdoc />
    public void OnFrameUnavailable()
    {
        LatestMicroRequest = MicroMovementRequest.None;
        LastTakeoverActive = false;
        LastTakeoverReason = MechanicsTakeoverReason.None;
        _mergedHazardCount = 0;
        _resolvedHazardCount = 0;
        LastHazardCount = 0;
        _hasLastPlayerPos = false;
        _smoothedVelocityXZ = Vector2.Zero;
        _probesRegistered = false;
        _hintsChannel.Deactivate();
        // M-06: 瞬时跳帧不清空 AutoHazardSensor._lastSeqBySource（防重复摄入旧事件重置计时），同时复位异步护栏旧计划与非平面执行协调器。
        _actuationCoordinator?.Reset();
        _hazardSensor.ResetTransientEvents(preserveSequenceCursors: true);
        _solveDispatcher.ResetTransientAndInvalidateEpoch();
        _unplannedHits.Reset();
    }

    /// <summary>Invalidates solver epoch after strategy or setting changes.</summary>
    public void InvalidateEpoch()
    {
        _encounterHost.ApplyCurrentStrategySelection();
        _solveDispatcher.ResetTransientAndInvalidateEpoch();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        DeactivateAndRelease();
        _encounterHost.Dispose();
        _solveDispatcher.Dispose();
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
        out MechanicsTakeoverReason reason)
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

        var allowHazardTakeover = hasActiveHazardOrBranch || !isUnboundedArena || goal.Kind != GoalKind.None;
        if (allowHazardTakeover && movePermitted && result.NeedsMove && result.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined or SolveTier.Unavoidable)
        {
            reason = MechanicsTakeoverReason.HazardAvoidance;
            return true;
        }

        if (movePermitted && HasImminentUnexemptKnockback(knockbacks, in playerState, nowSec, localPlayerSlot))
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
        int localPlayerSlot)
    {
        for (var i = 0; i < knockbacks.Length; i++)
        {
            ref readonly var kb = ref knockbacks[i];
            if (!kb.TargetPartyMask.IsEmpty && !kb.TargetPartyMask.Has(localPlayerSlot))
                continue;

            var kbRemSec = kb.EndSec - nowSec;
            if (kbRemSec < 0f || kbRemSec > KnockbackTakeoverLeadSec)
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

    internal static int ResolveLocalPlayerPartySlot(in CombatFrame frame)
    {
        var selfId = frame.Player.ObjectId;
        if (selfId == 0UL)
            return 0;

        var party = frame.Party.Span;
        var count = 0;
        for (var i = 0; i < party.Length && count < 8; i++)
        {
            var id = party[i].ObjectId;
            if (id == 0UL)
                continue;
            if (id == selfId)
                return count;
            count++;
        }

        return count < 8 ? count : 0;
    }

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

    private bool ProbeIsPositionSafe(Vector3 destination)
    {
        var destXZ = new Vector2(destination.X, destination.Z);
        if (!_lastDomain.ContainsWalkable(destXZ, _lastSampledSec))
            return false;
        if (_resolvedHazardCount <= 0)
            return true;

        return EvaluateMinHazardSdfOverWindow(
            _resolvedHazards.AsSpan(0, _resolvedHazardCount),
            destXZ,
            _lastSampledSec,
            _lastSampledSec + SafetyProbeHorizonSec,
            _lastSafetyMargin) >= 0f;
    }

    private bool ProbeIsDashSafe(Vector3 from, Vector3 to)
    {
        var fromXZ = new Vector2(from.X, from.Z);
        var toXZ = new Vector2(to.X, to.Z);
        if (_resolvedHazardCount <= 0)
            return _lastDomain.ContainsWalkable(toXZ, _lastSampledSec);

        return IsSegmentSafeForTeleport(
            in _lastDomain,
            _resolvedHazards.AsSpan(0, _resolvedHazardCount),
            fromXZ,
            toXZ,
            _lastSampledSec,
            _lastSampledSec + SafetyProbeHorizonSec,
            _lastSafetyMargin);
    }

    internal static void ReadPlayerMobilityStatuses(
        in CombatFrame frame,
        out bool hasAntiKb,
        out float antiKbRemainingSec,
        out bool hasSprint,
        out bool hasLeyLines)
    {
        hasAntiKb = false;
        antiKbRemainingSec = 0f;
        hasSprint = false;
        hasLeyLines = false;
        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.TargetObjectId != playerId)
                continue;
            if (KnockbackPreImage.IsAntiKnockbackImmunityStatus(st.StatusId))
            {
                hasAntiKb = true;
                // 剩余时间为 null 表示无上限/持续覆写型免疫，按完整覆盖处理（正无穷）。
                var rem = st.RemainingMs is null
                    ? float.PositiveInfinity
                    : (st.RemainingMs.Value > 0 ? st.RemainingMs.Value / 1000f : 0f);
                if (rem > antiKbRemainingSec)
                    antiKbRemainingSec = rem;
            }
            else if (st.StatusId == StatusSprint)
            {
                hasSprint = true;
            }
            else if (st.StatusId == StatusLeyLines)
            {
                hasLeyLines = true;
            }
        }
    }

    private static bool TryFindPlayerLeyLinesCenter(
        ReadOnlySpan<EntitySnapshot> entities,
        ulong playerId,
        out Vector2 centerXZ)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.DataId == EntityDataIdLeyLines && e.OwnerObjectId == playerId && e.PositionYalms is { } pos)
            {
                centerXZ = new Vector2(pos.X, pos.Z);
                return true;
            }
        }

        centerXZ = Vector2.Zero;
        return false;
    }

    private void UpdateAllyKinematics(in CombatFrame frame, ReadOnlySpan<EntitySnapshot> entities, float nowSec)
    {
        var bossOrigin = Vector2.Zero;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.Category == CombatEntityCategory.Hostile && e.IsBoss == true && e.PositionYalms is { } bp)
            {
                bossOrigin = new Vector2(bp.X, bp.Z);
                break;
            }
        }

        var count = 0;
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length && count < _allySnapshots.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == frame.Player.ObjectId || m.PositionYalms is not { } mp)
                continue;

            _allySnapshots[count++] = new AllySnapshot
            {
                EntityId = m.ObjectId,
                Position = new Vector2(mp.X, mp.Z),
                FacingRadians = m.FacingRadians ?? 0f,
                Role = m.Role ?? PartyPositionResolver.InferRole(m.JobId, m.Role),
                IsNpcBuddy = m.IsNpcBuddy,
                IsCasting = m.IsCasting == true,
                StatusFlags = m.IsDead == true ? AllyStatusFlags.Dead : AllyStatusFlags.None
            };
        }

        _allyKinematics.Update(_allySnapshots.AsSpan(0, count), bossOrigin, nowSec);
    }

    private bool TrySelectRecommendedTeleportAlly(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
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
            if (_allyKinematics.TryGetKinematics(m.ObjectId, out var kin) && kin.HasValidVelocity && !kin.IsIncapacitated)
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

            // Preferred ally is strictly a tie-break bonus; it never bypasses the hard safety gate above.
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

    internal bool EvaluateSlotsForSpecs(
        ReadOnlySpan<SlotAssignmentSpec> specs,
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        Vector2 playerXZ,
        float nowSec,
        bool selfIsCasting,
        bool selfHasActiveLeyLines,
        Vector2 selfLeyLinesCenterXZ,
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
            playerXZ,
            selfIsCasting,
            selfHasActiveLeyLines,
            selfLeyLinesCenterXZ,
            _slotMembers);
        var strategyRuntime = _encounterHost.ActiveStrategyRuntime;
        var specCount = Math.Min(specs.Length, _slotDebugEntries.Length);
        Span<int> sortedOrder = stackalloc int[specCount];
        for (var i = 0; i < specCount; i++)
            sortedOrder[i] = i;

        // M-09: 按 (ResolveAtSec, StageIndex) 升序稳定排序，选取最早活跃阶段作为主 slotGoal（零堆分配）。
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
                    // 按截止时刻升序插入后续阶段槽位锚点（Stage +1/+2 虚线前瞻，零堆分配）。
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

    private bool EvaluateSlots(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        Vector2 playerXZ,
        float nowSec,
        bool selfIsCasting,
        bool selfHasActiveLeyLines,
        Vector2 selfLeyLinesCenterXZ,
        out GoalSpec slotGoal,
        out bool slotGoalMandatory,
        out float slotGoalDeadlineSec,
        Span<Vector2> nextStageAnchors,
        Span<float> nextStageDeadlines,
        out int nextStageSlotCount) =>
        EvaluateSlotsForSpecs(
            _sink.SlotAssignments,
            in frame,
            in partyRoster,
            playerXZ,
            nowSec,
            selfIsCasting,
            selfHasActiveLeyLines,
            selfLeyLinesCenterXZ,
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
        bool selfHasActiveLeyLines,
        Vector2 selfLeyLinesCenterXZ,
        Span<SlotMemberState> dest)
    {
        var count = 0;
        var selfSlotIndex = ResolveLocalPlayerPartySlot(in frame);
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
                MoveSpeedYalmsPerSec = 6.0f,
                IsSelf = true,
                IsCasting = selfIsCasting,
                HasActiveLeyLines = selfHasActiveLeyLines,
                ActiveLeyLinesCenterXZ = selfLeyLinesCenterXZ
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
            if (_allyKinematics.TryGetKinematics(p.ObjectId, out var kin) && kin.HasValidVelocity && !kin.IsIncapacitated)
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
                MoveSpeedYalmsPerSec = 6.0f,
                IsSelf = false,
                IsCasting = p.IsCasting == true
            };
        }

        return count;
    }

    private int FillAllyPoses(in CombatFrame frame, in PartyRosterSnapshot partyRoster, Span<TacticalAllyPose> dest)
    {
        var count = 0;
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length && count < dest.Length; i++)
        {
            ref readonly var p = ref party[i];
            if (p.ObjectId == frame.Player.ObjectId || p.PositionYalms is not { } pp)
                continue;
            var partyPos = partyRoster.GetPosition(p.ObjectId);
            if (partyPos == PartyPosition.None)
                partyPos = p.ResolvedPartyPosition;
            var vel = Vector2.Zero;
            if (_allyKinematics.TryGetKinematics(p.ObjectId, out var kin) && kin.HasValidVelocity && !kin.IsIncapacitated)
                vel = kin.Velocity;
            dest[count++] = new TacticalAllyPose
            {
                EntityId = p.ObjectId,
                PositionXZ = new Vector2(pp.X, pp.Z),
                VelocityXZ = vel,
                FacingRad = p.FacingRadians ?? 0f,
                PartyPosition = partyPos,
                Role = p.Role ?? PartyPositionResolver.InferRole(p.JobId, p.Role),
                IsAlive = p.IsDead != true
            };
        }

        return count;
    }

    private static bool IsPointInsideAnyHazard(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float nowSec,
        float margin)
    {
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                continue;
            if (h.SignedDistanceAt(pointXZ, nowSec) < margin)
                return true;
        }

        return false;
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

    private static float EvaluateMinHazardSdfOverWindow(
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

    private void DeactivateAndRelease()
    {
        _wasActive = false;
        _wasControllingMovement = false;
        _wasInCombat = false;
        _playerDiedDuringCombat = false;
        _lastTerritoryId = 0u;
        _lastRuntimeSessionId = 0UL;
        _lastStageId = string.Empty;
        _prevNeedsMove = false;
        _prevWantSprint = false;
        _isLeyLinesDisplaced = false;
        _leyLinesDisplacedSinceMs = 0L;
        _hasLastPlayerPos = false;
        _smoothedVelocityXZ = Vector2.Zero;
        _lastArenaBounds = ArenaBounds.CreateUnbounded();
        _lastDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
        _arenaGate.Reset();
        _slotSolver.ResetAllStages();
        _allyKinematics.Reset();
        _coopResolver.Reset();
        _slotDebugCount = 0;
        _mergedHazardCount = 0;
        _resolvedHazardCount = 0;
        _hasRadarSnapshot = false;
        _probesRegistered = false;
        LatestMicroRequest = MicroMovementRequest.None;
        LastTakeoverActive = false;
        LastTakeoverReason = MechanicsTakeoverReason.None;
        LastHazardCount = 0;
        LastHasNearbyHostiles = false;
        _hintsChannel.Deactivate();
        _actuationCoordinator?.Reset();
        _hazardSensor.ResetTransientEvents();
        _unplannedHits.Reset();
        _solveDispatcher.StopAndRelease();
        _encounterHost.ReleaseAll();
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

        // 1. 通过声明式 StateBindings 将本地玩家状态映射到 8 位遍历掩码及绝对过期时刻。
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

        // 2. 按玩家 3D 坐标匹配当前所在平台岛屿（同时核对二维边界与高度容差）。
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

        // 3. 采样玩家滞空/跨区状态（仅在 ComputeIsEffectivelyActive() 为真时到达此处，严格惰性；严格排除普通起跳）。
        var locoFlags = _auras?.ReadLocomotionFlags() ?? PlayerLocomotionFlags.None;
        var flagAirborne = locoFlags.HasSpecialJumping() || (locoFlags & PlayerLocomotionFlags.IsBetweenAreas) != 0;
        var arbiterLocked = _movementArbiter?.IsInTransitLockout == true;
        snapshot.IsAirborneOrLocked = flagAirborne || arbiterLocked;
        snapshot.AirborneLockRemainingSec = arbiterLocked
            ? _movementArbiter!.TransitLockoutRemainingSec
            : (flagAirborne ? 0.40f : 0f);

        // 4. 采样副本特殊技能槽位（最多 2 个槽位，零堆分配栈上读取）。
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

    private void PublishVisualSnapshot(
        in CombatFrame frame,
        Vector3 playerPos3D,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ReadOnlySpan<HazardPrimitive> resolvedHazards,
        ReadOnlySpan<HazardMetadata> hazardMeta,
        in SolverResult result,
        in SolverPlayerState playerState,
        int localPlayerSlot,
        float nowSec,
        bool controlMove,
        bool hasEncounterEngine)
    {
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var writeIdx = 1 - _readRadarIndex;
        var snap = _radarBuffers[writeIdx];
        snap.Clear();
        snap.NowSec = nowSec;
        snap.SelfPosition = playerXZ;
        snap.SelfY = playerPos3D.Y;
        snap.SelfFacingRad = frame.Player.FacingRadians ?? 0f;
        snap.Arena = arena;
        snap.NeedsMove = result.NeedsMove;
        snap.PlanNeedsMove = result.PlanNeedsMove;
        snap.MovePermittedNow = result.MovePermittedNow;
        snap.Regime = result.Regime;
        snap.SlackToDeadlineSec = result.SlackToDeadlineSec;
        snap.TimeUntilMandatoryMoveSec = result.TimeUntilMandatoryMoveSec;
        snap.EarliestThreatSec = result.EarliestThreatSec;
        snap.PathLengthYalms = result.PathLengthYalms;
        snap.EstimatedTravelSec = result.EstimatedTravelSec;
        snap.UrgencyTier = result.UrgencyTier;
        snap.Urgency01 = result.Urgency01;
        snap.WantSprint = result.WantSprint;
        snap.WantAntiKnockback = result.WantAntiKnockback;
        snap.MustInterruptCast = result.MustInterruptCast;
        snap.HasAntiKnockbackImmunity = playerState.HasObservedAntiKnockbackImmunity;
        snap.AntiKnockbackImmunityRemainingSec = playerState.AntiKnockbackImmunityRemainingSec;
        snap.MoveSpeedYalmsPerSec = playerState.MoveSpeedYalmsPerSec > 0.1f ? playerState.MoveSpeedYalmsPerSec : NormalMoveSpeedYalmsPerSec;
        snap.LastTier = result.Tier;
        snap.IsUnavoidable = result.Tier == SolveTier.Unavoidable;
        snap.TargetPointXZ = result.TargetPoint;
        snap.NextWaypointXZ = result.NextWaypoint;
        snap.HasSippWait = result.HasSippWait;
        snap.WaitPointXZ = result.WaitPoint;
        snap.WaitDurationSec = result.WaitDurationSec;
        snap.IsControlMovementActive = controlMove;
        snap.HasEncounterEngine = hasEncounterEngine;
        snap.ActiveDutyKey = _encounterHost.ActiveDutyKey ?? string.Empty;

        var writtenHazards = 0;
        for (var i = 0; i < rawHazards.Length && writtenHazards < RadarRenderSnapshot.MaxHazards; i++)
        {
            // 击退逆像已通过 snap.Knockbacks[] 渲染，跳过以免 2D 雷达回退绘制误导圆圈。
            if (rawHazards[i].Kind == HazardKind.KnockbackPreImage)
                continue;

            var meta = i < hazardMeta.Length ? hazardMeta[i] : default;
            snap.Hazards[writtenHazards++] = new RadarHazardItem(
                rawHazards[i],
                MathF.Max(0f, rawHazards[i].EndSec - nowSec),
                meta.ActionId,
                meta.RuleId,
                meta.Source,
                playerPos3D.Y);
        }
        snap.HazardCount = writtenHazards;

        snap.KnockbackCount = PopulateKnockbackGuides(
            _sink.Knockbacks,
            _sortedKnockbacks,
            snap.Knockbacks,
            playerXZ,
            in arena,
            resolvedHazards,
            in result,
            in playerState,
            localPlayerSlot,
            nowSec,
            _lastSafetyMargin);

        var sc = Math.Min(_slotDebugCount, RadarRenderSnapshot.MaxSlotAnchors);
        for (var i = 0; i < sc; i++)
        {
            ref readonly var sd = ref _slotDebugEntries[i];
            snap.SlotAnchors[i] = new SlotAnchorGuideItem(
                sd.StageIndex,
                sd.SelfSlotIndex,
                sd.SelfAnchorXZ,
                IsSelf: true,
                sd.IsSelfLocked,
                sd.GatePhase);
        }
        snap.SlotAnchorCount = sc;

        var wps = _solveDispatcher.LastWaypoints;
        var wc = Math.Min(wps.Length, RadarRenderSnapshot.MaxWaypoints);
        for (var i = 0; i < wc; i++)
            snap.Waypoints[i] = wps[i];
        snap.WaypointCount = wc;

        var segs = _solveDispatcher.LastSegments;
        var segCount = Math.Min(segs.Length, RadarRenderSnapshot.MaxTrajectorySegments);
        for (var i = 0; i < segCount; i++)
            snap.TrajectorySegments[i] = segs[i];
        snap.TrajectorySegmentCount = segCount;
        snap.HasActiveTransitionAction = _solveDispatcher.LastHasActiveTransitionAction;
        snap.ActiveTransitionSegment = _solveDispatcher.LastActiveTransitionSegment;

        var islands = _sink.PlatformIslands;
        var ic = Math.Min(islands.Length, RadarRenderSnapshot.MaxIslands);
        for (var i = 0; i < ic; i++)
        {
            ref readonly var isl = ref islands[i];
            snap.Islands[i] = new RadarIslandFootprint(
                isl.IslandId,
                isl.Bounds.ToArenaBounds(),
                isl.ElevationY,
                isl.IsWalkableNow);
        }
        snap.IslandCount = ic;

        var debug = _configuration.Mechanics.Debug;
        if (debug.ShowCorridorCells || debug.ShowSippPath)
        {
            var cells = _solveDispatcher.LastCorridorCenters;
            var cc = Math.Min(cells.Length, RadarRenderSnapshot.MaxCorridorCenters);
            for (var i = 0; i < cc; i++)
                snap.SippCorridorCenters[i] = cells[i];
            snap.SippCorridorCount = cc;
        }

        var ec = 0;
        snap.Entities[ec++] = new RadarEntityItem(playerXZ, snap.SelfFacingRad, 0.5f, false, true, true);
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length && ec < RadarRenderSnapshot.MaxEntities; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.ObjectId == frame.Player.ObjectId || e.PositionYalms is not { } ep)
                continue;

            if (e.Category == CombatEntityCategory.Hostile || e.Category == CombatEntityCategory.Friendly)
            {
                snap.Entities[ec++] = new RadarEntityItem(
                    new Vector2(ep.X, ep.Z),
                    e.FacingRadians ?? 0f,
                    e.HitboxRadiusYalms ?? 1.0f,
                    e.IsBoss == true,
                    false,
                    e.Category == CombatEntityCategory.Friendly);
            }
        }

        snap.EntityCount = ec;
        _readRadarIndex = writeIdx;
        _hasRadarSnapshot = true;
    }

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
        float safetyMarginYalms)
    {
        var cap = Math.Min(sortScratch.Length, destination.Length);
        var filtered = 0;
        for (var i = 0; i < sourceKnockbacks.Length && filtered < cap; i++)
        {
            ref readonly var kb = ref sourceKnockbacks[i];
            if (!kb.TargetPartyMask.IsEmpty && !kb.TargetPartyMask.Has(localPlayerSlot))
                continue;

            sortScratch[filtered++] = kb;
        }

        // 按剩余结算时间升序就地插入排序（n <= 8，零堆分配）。
        for (var i = 1; i < filtered; i++)
        {
            var key = sortScratch[i];
            var keyRem = MathF.Max(0f, key.EndSec - nowSec);
            var j = i - 1;
            while (j >= 0 && MathF.Max(0f, sortScratch[j].EndSec - nowSec) > keyRem)
            {
                sortScratch[j + 1] = sortScratch[j];
                j--;
            }
            sortScratch[j + 1] = key;
        }

        for (var i = 0; i < filtered; i++)
        {
            ref readonly var kb = ref sortScratch[i];
            var remSec = MathF.Max(0f, kb.EndSec - nowSec);
            var immunityState = KnockbackPreImage.EvaluateImmunityState(
                kb.ImmuneCanNegate,
                playerState.HasObservedAntiKnockbackImmunity,
                playerState.AntiKnockbackImmunityRemainingSec,
                remSec,
                latencyBufferSec: 0.30f);

            var landingSafety = KnockbackPreImage.EvaluateLandingSafety(
                in kb,
                playerXZ,
                in arena,
                activeHazards,
                nowSec,
                out var predictedLanding,
                out var clampedLanding,
                safetyMarginYalms);

            var hasTargetLanding = false;
            var targetLanding = Vector2.Zero;
            if (result.PlanNeedsMove
                && landingSafety is KnockbackLandingSafety.OutOfBounds or KnockbackLandingSafety.LandsInHazard)
            {
                var preImage = kb.ToKnockbackPreImage();
                targetLanding = preImage.ComputeLandingPoint(result.TargetPoint);
                hasTargetLanding = true;
            }

            destination[i] = new KnockbackGuideItem(
                kb.OriginXZ,
                kb.DirectionRad,
                kb.DistanceYalms,
                kb.IsRadial,
                remSec,
                kb.ImmuneCanNegate,
                predictedLanding,
                clampedLanding,
                landingSafety,
                immunityState,
                hasTargetLanding,
                targetLanding);
        }

        return filtered;
    }

    private static bool HasAnyHostile(in CombatFrame frame)
    {
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].Category == CombatEntityCategory.Hostile && entities[i].IsDead != true)
                return true;
        }

        return false;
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

    private static bool HasWipeDirectorUpdate(ReadOnlySpan<CombatEvent> events)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.DirectorUpdate
                && ev.ActionId is DirectorUpdateWipeFadeOut or DirectorUpdateWipeRecommenceAlt or DirectorUpdateWipeRecommence)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAllPartyDead(in CombatFrame frame)
    {
        if (frame.Player.IsDead != true)
            return false;

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == frame.Player.ObjectId)
                continue;
            if (m.IsDead != true)
                return false;
        }

        return true;
    }

    private static int CollectFallbackEntityPositions(
        ReadOnlySpan<EntitySnapshot> entities,
        ulong localPlayerId,
        Span<Vector2> destination)
    {
        var count = 0;
        for (var i = 0; i < entities.Length && count < destination.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.ObjectId == 0UL
                || e.ObjectId == localPlayerId
                || e.IsDead == true
                || e.PositionYalms is not { } pos)
            {
                continue;
            }

            if (e.Category is CombatEntityCategory.Hostile or CombatEntityCategory.PartyMember)
                destination[count++] = new Vector2(pos.X, pos.Z);
        }

        return count;
    }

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
}
