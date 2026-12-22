using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>
/// Slim orchestrator replacing the former 2,438-line TrustCombatCoordinator god class.
/// Strictly lazy: when <c>Mechanics.Enabled == false &amp;&amp; Radar.Enabled == false</c>,
/// zero background threads are spawned, zero JSON catalogs are loaded, and zero solver
/// workspaces are allocated. Releasing either toggle cleanly tears down owned resources.
/// </summary>
public sealed class MechanicsCoordinator : ICombatFrameConsumer, IMicroMovementSource, IMechanicsRadarStateSource, IDisposable
{
    private readonly Configuration _configuration;
    private readonly EncounterHost _encounterHost;
    private readonly AutoHazardSensor _hazardSensor;
    private readonly MechanicsSolveDispatcher _solveDispatcher;
    private readonly MechanicsWorldHintsChannel _hintsChannel;
    private readonly MechanicsUnplannedHitTracker _unplannedHits;
    private readonly EncounterMechanicSink _sink = new();
    private readonly BossArenaGate _arenaGate = new();
    private readonly HazardPrimitive[] _mergedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _sensedHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly RadarRenderSnapshot[] _radarBuffers = [new(), new()];
    private int _readRadarIndex;
    private bool _hasRadarSnapshot;
    private bool _wasActive;
    private bool _wasInCombat;
    private uint _lastTerritoryId;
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

    /// <inheritdoc />
    public bool RequiresFullFrameSampling => _configuration.Mechanics.Enabled || _configuration.Mechanics.Radar.Enabled;

    /// <inheritdoc />
    public bool IsRadarVisible => _configuration.Mechanics.Radar.Enabled && _hasRadarSnapshot;

    /// <inheritdoc />
    public bool Is3DProjectionEnabled => _configuration.Mechanics.Radar.ShowWorld3DOverlay;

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
        var active = settings.Enabled || settings.Radar.Enabled;
        if (!active || frame.Encounter.IsPvp == true)
        {
            if (_wasActive)
                DeactivateAndRelease();
            return;
        }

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
        }

        _wasInCombat = inCombat;
        _arenaGate.Observe(in frame);
        LastHasNearbyHostiles = HasAnyHostile(in frame);

        // 1. Evaluate active declarative duty engine or custom script (private EncounterRunState).
        _sink.BeginFrame(nowSec);
        var hasEncounterEngine = _encounterHost.EvaluateFrame(in frame, nowSec, frame.Header.SampledAtMs, _sink);

        // 2. Sense automatic hazards (suppressing generic Headmarker/Tether/MapEffect when engine/script owns the duty).
        var sensedCount = _hazardSensor.SenseHazards(
            in frame,
            _sensedHazards,
            nowSec,
            suppressGenericEventHazards: hasEncounterEngine);

        // 3. Merge encounter hazards + sensed cast hazards.
        var mergedCount = 0;
        var encounterHazards = _sink.Hazards;
        for (var i = 0; i < encounterHazards.Length && mergedCount < _mergedHazards.Length; i++)
            _mergedHazards[mergedCount++] = encounterHazards[i];
        for (var i = 0; i < sensedCount && mergedCount < _mergedHazards.Length; i++)
            _mergedHazards[mergedCount++] = _sensedHazards[i];
        LastHazardCount = mergedCount;

        var activeHazards = _mergedHazards.AsSpan(0, mergedCount);
        var goal = _sink.HasGoal ? _sink.Goal : GoalSpec.None(settings.Coop.SoftMarginYalms);
        var playerPos3D = frame.Player.PositionYalms ?? Vector3.Zero;
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var arena = _sink.HasArenaBounds ? _sink.ArenaBounds : ArenaBounds.CreateUnbounded();
        if (!_arenaGate.Allows(in arena, playerXZ))
            arena = ArenaBounds.CreateUnbounded();
        var domain = WalkableDomain.FromArena(arena);

        SolverResult result = default;
        if (settings.Enabled)
        {
            var playerState = new SolverPlayerState
            {
                Position = playerXZ,
                MoveSpeedYalmsPerSec = 6.0f,
                IsCasting = frame.Player.IsCasting == true,
                RemainingCastSec = frame.Player.CastRemainingMs is { } rem && rem > 0 ? rem / 1000f : 0f
            };
            result = _solveDispatcher.SolveFrame(in domain, activeHazards, in goal, in playerState, nowSec);

            LatestMicroRequest = MicroMovementRequest.FromSolverResult(
                in result,
                playerPos3D.Y,
                hasActiveHazard: mergedCount > 0,
                lockedFacingRad: _sink.LockedFacingRad);

            var hintsCtx = new MechanicsSolverHintsContext
            {
                SampledAtMs = frame.Header.SampledAtMs,
                IsMovingToSafety = result.NeedsMove,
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
            LastPlayerThoughtSafe = !result.NeedsMove && result.Tier != SolveTier.Unavoidable;
            _unplannedHits.ObserveFrame(in frame, LastPlayerThoughtSafe);
        }
        else
        {
            LatestMicroRequest = MicroMovementRequest.None;
            _hintsChannel.Deactivate();
            _solveDispatcher.StopAndRelease();
        }

        if (settings.Radar.Enabled)
            PublishRadarSnapshot(in frame, playerXZ, in arena, activeHazards, in result, nowSec, hasEncounterEngine);
    }

    /// <inheritdoc />
    public void OnFrameUnavailable()
    {
        LatestMicroRequest = MicroMovementRequest.None;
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

    private void DeactivateAndRelease()
    {
        _wasActive = false;
        _wasInCombat = false;
        _lastTerritoryId = 0u;
        _arenaGate.Reset();
        _hasRadarSnapshot = false;
        LatestMicroRequest = MicroMovementRequest.None;
        LastHazardCount = 0;
        LastHasNearbyHostiles = false;
        _hintsChannel.Deactivate();
        _hazardSensor.ResetTransientEvents();
        _unplannedHits.Reset();
        _solveDispatcher.StopAndRelease();
        _encounterHost.ReleaseAll();
    }

    private void PublishRadarSnapshot(
        in CombatFrame frame,
        Vector2 playerXZ,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        in SolverResult result,
        float nowSec,
        bool hasEncounterEngine)
    {
        var writeIdx = 1 - _readRadarIndex;
        var snap = _radarBuffers[writeIdx];
        snap.Clear();
        snap.NowSec = nowSec;
        snap.SelfPosition = playerXZ;
        snap.SelfFacingRad = frame.Player.FacingRadians ?? 0f;
        snap.Arena = arena;
        snap.NeedsMove = result.NeedsMove;
        snap.TargetPointXZ = result.TargetPoint;
        snap.HasEncounterEngine = hasEncounterEngine;
        snap.ActiveDutyKey = _encounterHost.ActiveDutyKey ?? string.Empty;

        var hc = Math.Min(hazards.Length, RadarRenderSnapshot.MaxHazards);
        for (var i = 0; i < hc; i++)
            snap.Hazards[i] = new RadarHazardItem(hazards[i], MathF.Max(0f, hazards[i].EndSec - nowSec));
        snap.HazardCount = hc;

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
