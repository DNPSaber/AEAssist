using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.Movement;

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
    private float _lastSampledSec;
    private float _lastSafetyMargin = 0.25f;
    private bool _hasLastPlayerPos;
    private uint _lastTerritoryId;
    private ArenaBounds _lastArenaBounds = ArenaBounds.CreateUnbounded();
    private WalkableDomain _lastDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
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
        CombatPositioningGoalChannel? combatGoalChannel = null)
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
        var inCombat = frame.Player.InCombat == true;

        // 切区完全复位（回 Stages[0]）；同区脱战仅清理瞬态效果，保留多阶段副本当前阶段以免小怪脱战把后续首领阶段重置。
        var territoryChanged = territoryId != _lastTerritoryId;
        if (territoryChanged || (_wasInCombat && !inCombat))
        {
            _lastTerritoryId = territoryId;
            _encounterHost.ResetRun(preserveStage: !territoryChanged);
            _hazardSensor.ResetTransientEvents();
            _solveDispatcher.ResetTransientAndInvalidateEpoch();
            _unplannedHits.Reset();
            _arenaGate.Reset();
            _slotSolver.ResetAllStages();
            _allyKinematics.Reset();
            _coopResolver.Reset();
            _moveCommitment?.Clear();
            _isLeyLinesDisplaced = false;
            _leyLinesDisplacedSinceMs = 0L;
            _slotDebugCount = 0;
            _mergedHazardCount = 0;
            _resolvedHazardCount = 0;
            _lastStageId = string.Empty;
            _prevNeedsMove = false;
            _prevWantSprint = false;
            _hasLastPlayerPos = false;
        }

        var prevSampledSec = _lastSampledSec;
        _wasInCombat = inCombat;
        _lastSampledSec = nowSec;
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
        var playerPos3D = frame.Player.PositionYalms ?? Vector3.Zero;
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var selfVelocityXZ = Vector2.Zero;
        var dt = nowSec - prevSampledSec;
        if (_hasLastPlayerPos && dt is > 0.005f and < 0.5f)
        {
            // Keep velocity estimate bounded for async extrapolation (0 when stationary or teleported).
            var delta = playerXZ - _lastPlayerXZ;
            if (delta.LengthSquared() is > 1e-6f and < 100f)
                selfVelocityXZ = delta / dt;
        }
        _lastPlayerXZ = playerXZ;
        _hasLastPlayerPos = true;

        var arena = _sink.HasArenaBounds ? _sink.ArenaBounds : ArenaBounds.CreateUnbounded();
        if (!_arenaGate.Allows(in arena, playerXZ))
            arena = ArenaBounds.CreateUnbounded();
        _lastArenaBounds = arena;
        var activeCorridorPatch = arena.IsUnbounded && _corridorPatch is { HasAnchor: true, HasNavexSupport: true }
            ? _corridorPatch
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

        if (!arena.IsUnbounded && _sink.Knockbacks.Length > 0)
        {
            var kbs = _sink.Knockbacks;
            for (var i = 0; i < kbs.Length && mergedCount < _mergedHazards.Length; i++)
            {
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
            out var slotGoalMandatory);
        var goalIsMandatory = _sink.GoalIsMandatory;
        if (hasSlotGoal && (!_sink.HasGoal || !_sink.GoalIsMandatory))
        {
            goal = slotGoal;
            goalIsMandatory = slotGoalMandatory;
        }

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
                : 0f
        };
        // 凝视禁止弧：按玩家到凝视原点的实时方位构建禁止朝向弧，经 SyncRealtimeGuard 求解最小转角安全朝向。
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
        var effectiveLockedFacingRad = _sink.LockedFacingRad is { } forcedFace && float.IsFinite(forcedFace)
            ? forcedFace
            : (gazeFacingLocked ? solvedGazeFacing : (float?)null);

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
            holdPolicyMode: holdPolicyMode,
            forbiddenArcs: forbiddenArcs[..forbiddenArcCount]);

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
        var hasActiveHazardOrBranch = activeHazards.Length > 0 || _sink.ActiveBranchMask != 0;
        var takeoverActive = ShouldTakeOverMovement(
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
            out var takeoverReason);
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

        if (controlMove)
        {
            if (takeoverActive)
            {
                LatestMicroRequest = MicroMovementRequest.FromSolverResult(
                    in result,
                    playerPos3D.Y,
                    hasActiveHazard: true,
                    lockedFacingRad: effectiveLockedFacingRad,
                    isTurretMode: isTurretMode,
                    needStopBeforeNextCast: reqNeedStop,
                    stopFlushMarginMs: reqMarginMs,
                    plannedNextCastMs: reqPlannedCastMs);
            }
            else
            {
                LatestMicroRequest = MicroMovementRequest.None;
            }

            var movementProhibited = _sink.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing;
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
                IsMovingToSafety = takeoverActive && (isTurretMode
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
                SuppressActions = _sink.SuppressActions,
                SuppressTargetFacingActions = _sink.SuppressTargetFacingActions,
                ImminentSpecialMode = _sink.ImminentSpecialMode,
                ForbiddenDirectionsActive = _sink.ForbiddenDirectionsActive,
                HasActiveModule = hasEncounterEngine || mergedCount > 0,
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
                _mergedHazardMeta.AsSpan(0, mergedCount),
                in result,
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
        _probesRegistered = false;
        _hintsChannel.Deactivate();
        _hazardSensor.ResetTransientEvents();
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

    private bool ShouldTakeOverMovement(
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

        if (movePermitted
            && !playerState.HasObservedAntiKnockbackImmunity
            && _sink.NextKnockbackInSec is { } kbSec
            && kbSec >= 0f
            && kbSec <= KnockbackTakeoverLeadSec)
        {
            reason = MechanicsTakeoverReason.KnockbackPrePosition;
            return true;
        }

        reason = MechanicsTakeoverReason.None;
        return false;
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

    private static void ReadPlayerMobilityStatuses(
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
                var rem = st.RemainingMs is { } ms && ms > 0 ? ms / 1000f : 0f;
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

    private bool EvaluateSlots(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        Vector2 playerXZ,
        float nowSec,
        bool selfIsCasting,
        bool selfHasActiveLeyLines,
        Vector2 selfLeyLinesCenterXZ,
        out GoalSpec slotGoal,
        out bool slotGoalMandatory)
    {
        slotGoal = GoalSpec.None();
        slotGoalMandatory = false;
        var specs = _sink.SlotAssignments;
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
        var hasSlotGoal = false;
        var written = 0;
        for (var i = 0; i < specs.Length && written < _slotDebugEntries.Length; i++)
        {
            ref readonly var rule = ref specs[i];
            var sr = _slotSolver.Solve(in rule, DutyStrategyRuntime.Default, _slotMembers.AsSpan(0, memberCount), nowSec);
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

            if (!hasSlotGoal && (uint)sr.SelfSlotIndex < rule.SlotCount)
            {
                var assignedSlot = rule.Slots[sr.SelfSlotIndex];
                var isVital = assignedSlot.IsVitalSlot;
                var deadband = MathF.Max(0.35f, assignedSlot.CoreRadiusYalms);
                var weight = sr.IsSelfLocked ? 6.0f : (isVital ? 4.0f : 2.5f);
                slotGoal = GoalSpec.CreatePointAnchor(sr.SelfAnchorXZ, deadband, anchorWeight: weight, requiresExactOccupancy: isVital);
                slotGoalMandatory = isVital;
                hasSlotGoal = true;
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

    private int FillSlotMembers(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        Vector2 playerXZ,
        bool selfIsCasting,
        bool selfHasActiveLeyLines,
        Vector2 selfLeyLinesCenterXZ,
        Span<SlotMemberState> dest)
    {
        var count = 0;
        if (count < dest.Length)
        {
            var selfPos = partyRoster.SelfPosition != PartyPosition.None
                ? partyRoster.SelfPosition
                : frame.Player.PartyPosition;
            dest[count++] = new SlotMemberState
            {
                EntityId = frame.Player.ObjectId,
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
        for (var i = 0; i < party.Length && count < dest.Length; i++)
        {
            ref readonly var p = ref party[i];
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
        _lastTerritoryId = 0u;
        _lastStageId = string.Empty;
        _prevNeedsMove = false;
        _prevWantSprint = false;
        _isLeyLinesDisplaced = false;
        _leyLinesDisplacedSinceMs = 0L;
        _hasLastPlayerPos = false;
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
        _hazardSensor.ResetTransientEvents();
        _unplannedHits.Reset();
        _solveDispatcher.StopAndRelease();
        _encounterHost.ReleaseAll();
    }

    private void PublishVisualSnapshot(
        in CombatFrame frame,
        Vector3 playerPos3D,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardMetadata> hazardMeta,
        in SolverResult result,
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
        for (var i = 0; i < hazards.Length && writtenHazards < RadarRenderSnapshot.MaxHazards; i++)
        {
            // 击退逆像已通过 snap.Knockbacks[] 渲染，跳过以免 2D 雷达回退绘制误导圆圈。
            if (hazards[i].Kind == HazardKind.KnockbackPreImage)
                continue;

            var meta = i < hazardMeta.Length ? hazardMeta[i] : default;
            snap.Hazards[writtenHazards++] = new RadarHazardItem(
                hazards[i],
                MathF.Max(0f, hazards[i].EndSec - nowSec),
                meta.ActionId,
                meta.RuleId,
                meta.Source,
                playerPos3D.Y);
        }
        snap.HazardCount = writtenHazards;

        var kbs = _sink.Knockbacks;
        var kc = Math.Min(kbs.Length, RadarRenderSnapshot.MaxKnockbacks);
        for (var i = 0; i < kc; i++)
        {
            ref readonly var kb = ref kbs[i];
            snap.Knockbacks[i] = new KnockbackGuideItem(
                kb.OriginXZ,
                kb.DirectionRad,
                kb.DistanceYalms,
                kb.IsRadial,
                MathF.Max(0f, kb.EndSec - nowSec),
                kb.ImmuneCanNegate);
        }
        snap.KnockbackCount = kc;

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
}
