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

    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly AutoHazardSensor _hazardSensor;
    private readonly MechanicsSolveDispatcher _solveDispatcher;
    private readonly MechanicsWorldHintsChannel _hintsChannel;
    private readonly MechanicsUnplannedHitTracker _unplannedHits;
    private readonly EncounterMechanicSink _sink = new();
    private readonly BossArenaGate _arenaGate = new();
    private readonly CombinatorialSlotSolver _slotSolver = new();
    private readonly HazardPrimitive[] _mergedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _mergedHazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _sensedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly TacticalAllyPose[] _allyPoses = new TacticalAllyPose[TacticalInputSlot.MaxAllies];
    private readonly SlotMemberState[] _slotMembers = new SlotMemberState[CombinatorialSlotSolver.MaxSize];
    private readonly SlotDebugEntry[] _slotDebugEntries = new SlotDebugEntry[CombinatorialSlotSolver.MaxStages];
    private readonly RadarRenderSnapshot[] _radarBuffers = [new(), new()];
    private int _mergedHazardCount;
    private int _slotDebugCount;
    private int _readRadarIndex;
    private bool _hasRadarSnapshot;
    private bool _wasActive;
    private bool _wasControllingMovement;
    private bool _wasInCombat;
    private bool _prevNeedsMove;
    private bool _prevWantSprint;
    private Vector2 _prevTargetXZ;
    private string _lastStageId = string.Empty;
    private Vector2 _lastPlayerXZ;
    private float _lastSampledSec;
    private bool _hasLastPlayerPos;
    private uint _lastTerritoryId;
    private ArenaBounds _lastArenaBounds = ArenaBounds.CreateUnbounded();
    private bool _disposed;

    /// <summary>Constructs the slim mechanics coordinator.</summary>
    public MechanicsCoordinator(
        Configuration configuration,
        EncounterHost encounterHost,
        AutoHazardSensor hazardSensor,
        MechanicsSolveDispatcher solveDispatcher,
        MechanicsWorldHintsChannel hintsChannel,
        MechanicsUnplannedHitTracker unplannedHits)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _encounterHost = encounterHost ?? throw new ArgumentNullException(nameof(encounterHost));
        _hazardSensor = hazardSensor ?? throw new ArgumentNullException(nameof(hazardSensor));
        _solveDispatcher = solveDispatcher ?? throw new ArgumentNullException(nameof(solveDispatcher));
        _hintsChannel = hintsChannel ?? throw new ArgumentNullException(nameof(hintsChannel));
        _unplannedHits = unplannedHits ?? throw new ArgumentNullException(nameof(unplannedHits));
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
            LastTakeoverActive = false;
            LastTakeoverReason = MechanicsTakeoverReason.VisualAssistOnly;
        }
        _wasControllingMovement = controlMove;
        _wasActive = true;

        var nowSec = frame.Header.SampledAtMs / 1000f;
        var territoryId = frame.Encounter.TerritoryId ?? 0u;
        var inCombat = frame.Player.InCombat == true;

        // Wipe / zone change resets run state and clears guard circuit breaker atomically.
        if (territoryId != _lastTerritoryId || (_wasInCombat && !inCombat))
        {
            _lastTerritoryId = territoryId;
            _encounterHost.ResetRun();
            _hazardSensor.ResetTransientEvents();
            _solveDispatcher.ResetTransientAndInvalidateEpoch();
            _unplannedHits.Reset();
            _arenaGate.Reset();
            _slotSolver.ResetAllStages();
            _slotDebugCount = 0;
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
        var hasEncounterEngine = _encounterHost.EvaluateFrame(in frame, nowSec, frame.Header.SampledAtMs, _sink);
        var curStageId = _encounterHost.ActiveStageId;
        if (!string.Equals(curStageId, _lastStageId, StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(curStageId))
                CombatLog.TrustPhase(_lastStageId.Length == 0 ? null : _lastStageId, curStageId, trigger: "stage_change", src: nameof(MechanicsCoordinator));
            _lastStageId = curStageId;
        }

        // 2. Sense automatic hazards (suppressing generic Headmarker/Tether/MapEffect when engine/script owns the duty).
        var sensedCount = _hazardSensor.SenseHazards(
            in frame,
            _sensedHazards,
            nowSec,
            suppressGenericEventHazards: hasEncounterEngine);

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
            ref readonly var sh = ref _sensedHazards[i];
            var actionId = ResolveSensedActionId(sh.OwnerEntityId, entities);
            var source = actionId != 0u ? HazardSourceKind.AutoCast : HazardSourceKind.AutoEvent;
            _mergedHazards[mergedCount] = sh;
            _mergedHazardMeta[mergedCount] = new HazardMetadata(actionId, 0u, source);
            mergedCount++;
        }

        _mergedHazardCount = mergedCount;
        LastHazardCount = mergedCount;

        var activeHazards = _mergedHazards.AsSpan(0, mergedCount);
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
        var domain = WalkableDomain.FromArena(arena);

        // 4. Solve combinatorial slots if emitted by the active encounter engine/script.
        EvaluateSlots(in frame, playerXZ, nowSec);

        // 5. Build ally poses and solve avoidance (runs in BOTH takeover and pure visual-assist modes!).
        var allyCount = FillAllyPoses(in frame, _allyPoses);
        var playerState = new SolverPlayerState
        {
            Position = playerXZ,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = frame.Player.IsCasting == true,
            RemainingCastSec = frame.Player.CastRemainingMs is { } rem && rem > 0 ? rem / 1000f : 0f
        };
        var playerInDangerHint = IsPointInsideAnyHazard(activeHazards, playerXZ, nowSec, settings.Coop.SafetyMarginYalms);
        var result = _solveDispatcher.SolveFrame(
            in domain,
            in arena,
            activeHazards,
            in goal,
            in playerState,
            nowSec,
            frame.Header.SampledAtMs,
            selfVelocityXZ,
            frame.Player.FacingRadians ?? 0f,
            _allyPoses.AsSpan(0, allyCount),
            playerInDangerHint);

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
        var takeoverActive = ShouldTakeOverMovement(
            controlMove,
            in result,
            in goal,
            playerXZ,
            in playerState,
            out var takeoverReason);
        LastTakeoverActive = takeoverActive;
        LastTakeoverReason = takeoverReason;

        if (controlMove)
        {
            if (takeoverActive)
            {
                LatestMicroRequest = MicroMovementRequest.FromSolverResult(
                    in result,
                    playerPos3D.Y,
                    hasActiveHazard: true,
                    lockedFacingRad: _sink.LockedFacingRad);
            }
            else
            {
                LatestMicroRequest = MicroMovementRequest.None;
            }

            var hintsCtx = new MechanicsSolverHintsContext
            {
                SampledAtMs = frame.Header.SampledAtMs,
                IsMovingToSafety = takeoverActive && result.NeedsMove,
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
                HasActiveModule = hasEncounterEngine || mergedCount > 0
            };

            _hintsChannel.PublishFromSolver(in result, in hintsCtx, _sink.PriorityTarget);
        }
        else
        {
            // Pure visual-assist mode: never emit micro movement and never hold casts or world hints.
            LatestMicroRequest = MicroMovementRequest.None;
            _hintsChannel.Deactivate();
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
                activeHazards,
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
        in SolverResult result,
        in GoalSpec goal,
        Vector2 playerXZ,
        in SolverPlayerState playerState,
        out MechanicsTakeoverReason reason)
    {
        if (!controlMove)
        {
            reason = MechanicsTakeoverReason.VisualAssistOnly;
            return false;
        }

        if (_sink.LockedFacingRad is { } locked && float.IsFinite(locked))
        {
            reason = MechanicsTakeoverReason.FacingLock;
            return true;
        }

        if (_sink.GoalIsMandatory && !goal.IsSatisfiedAt(playerXZ))
        {
            reason = MechanicsTakeoverReason.MandatoryGoal;
            return true;
        }

        if (result.NeedsMove && result.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined)
        {
            reason = MechanicsTakeoverReason.HazardAvoidance;
            return true;
        }

        if (!playerState.HasObservedAntiKnockbackImmunity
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

    private void EvaluateSlots(in CombatFrame frame, Vector2 playerXZ, float nowSec)
    {
        var specs = _sink.SlotAssignments;
        if (specs.IsEmpty)
        {
            _slotDebugCount = 0;
            return;
        }

        var memberCount = FillSlotMembers(in frame, playerXZ, _slotMembers);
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

            if (sr.RebindReason == SlotRebindReason.InitialAssignment)
            {
                CombatLog.TrustSlotAssign(
                    rule.RuleId.ToString(),
                    sr.SelfSlotIndex,
                    frame.Player.PartyPosition.ToString(),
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
                    frame.Player.PartyPosition.ToString(),
                    src: nameof(MechanicsCoordinator));
            }
        }

        _slotDebugCount = written;
    }

    private static int FillSlotMembers(in CombatFrame frame, Vector2 playerXZ, Span<SlotMemberState> dest)
    {
        var count = 0;
        if (count < dest.Length)
        {
            dest[count++] = new SlotMemberState
            {
                EntityId = frame.Player.ObjectId,
                PartyPosition = frame.Player.PartyPosition,
                Role = frame.Player.Role ?? JobRole.None,
                PositionXZ = playerXZ,
                IsAlive = frame.Player.IsDead != true,
                MoveSpeedYalmsPerSec = 6.0f,
                IsSelf = true
            };
        }

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length && count < dest.Length; i++)
        {
            ref readonly var p = ref party[i];
            if (p.ObjectId == frame.Player.ObjectId)
                continue;
            var pos = p.PositionYalms is { } pp ? new Vector2(pp.X, pp.Z) : Vector2.Zero;
            dest[count++] = new SlotMemberState
            {
                EntityId = p.ObjectId,
                PartyPosition = PartyPosition.None,
                Role = p.Role ?? JobRole.None,
                PositionXZ = pos,
                IsAlive = p.IsDead != true,
                MoveSpeedYalmsPerSec = 6.0f,
                IsSelf = false
            };
        }

        return count;
    }

    private static int FillAllyPoses(in CombatFrame frame, Span<TacticalAllyPose> dest)
    {
        var count = 0;
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length && count < dest.Length; i++)
        {
            ref readonly var p = ref party[i];
            if (p.ObjectId == frame.Player.ObjectId || p.PositionYalms is not { } pp)
                continue;
            dest[count++] = new TacticalAllyPose
            {
                EntityId = p.ObjectId,
                PositionXZ = new Vector2(pp.X, pp.Z),
                FacingRad = p.FacingRadians ?? 0f,
                PartyPosition = PartyPosition.None,
                Role = p.Role ?? JobRole.None,
                IsAlive = p.IsDead != true
            };
        }

        return count;
    }

    private static uint ResolveSensedActionId(ulong ownerEntityId, ReadOnlySpan<EntitySnapshot> entities)
    {
        if (ownerEntityId == 0UL)
            return 0u;
        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].ObjectId == ownerEntityId)
                return entities[i].CastActionId ?? 0u;
        }

        return 0u;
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

    private void DeactivateAndRelease()
    {
        _wasActive = false;
        _wasControllingMovement = false;
        _wasInCombat = false;
        _lastTerritoryId = 0u;
        _lastStageId = string.Empty;
        _prevNeedsMove = false;
        _prevWantSprint = false;
        _hasLastPlayerPos = false;
        _lastArenaBounds = ArenaBounds.CreateUnbounded();
        _arenaGate.Reset();
        _slotSolver.ResetAllStages();
        _slotDebugCount = 0;
        _mergedHazardCount = 0;
        _hasRadarSnapshot = false;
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

        var hc = Math.Min(hazards.Length, RadarRenderSnapshot.MaxHazards);
        for (var i = 0; i < hc; i++)
        {
            var meta = i < hazardMeta.Length ? hazardMeta[i] : default;
            snap.Hazards[i] = new RadarHazardItem(
                hazards[i],
                MathF.Max(0f, hazards[i].EndSec - nowSec),
                meta.ActionId,
                meta.RuleId,
                meta.Source,
                playerPos3D.Y);
        }
        snap.HazardCount = hc;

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
}
