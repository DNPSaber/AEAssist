using System.Text.Json.Nodes;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>
/// Read-only diagnostics projection exposing the <c>mechanics</c> section over the local Debug RPC endpoint.
/// Runs on the framework thread: zero blocking, zero disk I/O, bounded arrays, enum names instead of numeric codes.
/// </summary>
[Service(typeof(IDebugStateProvider))]
internal sealed class MechanicsDebugStateProvider(
    Configuration configuration,
    MechanicsCoordinator coordinator,
    MovementArbiter movementArbiter,
    MechanicsPluginConflictGuard? conflictGuard = null) : IDebugStateProvider
{
    private const string MechanicsSection = "mechanics";
    private readonly RadarHazardItem[] _hazardBuffer = new RadarHazardItem[RadarRenderSnapshot.MaxHazards];
    private readonly SlotDebugEntry[] _slotBuffer = new SlotDebugEntry[CombinatorialSlotSolver.MaxStages];
    private readonly UnplannedHitRecord[] _hitBuffer = new UnplannedHitRecord[MechanicsUnplannedHitTracker.RingCapacity];

    /// <inheritdoc />
    public IReadOnlyList<DebugSectionInfo> Sections { get; } =
    [
        new(MechanicsSection, "Mechanics avoidance solver, switches, arena gate, active hazards, slots, movement arbitration, and unplanned hits.")
    ];

    /// <inheritdoc />
    public bool Project(string section, JsonObject target, DebugProjectionLimits limits)
    {
        if (section != MechanicsSection)
            return false;

        var settings = configuration.Mechanics;
        var enc = coordinator.GetEncounterDebugInfo();
        var stats = coordinator.GetSolveStats();
        var res = stats.LastResult;

        var conflictBlocked = conflictGuard?.IsBlocked == true;
        target["config"] = new JsonObject
        {
            ["enabled"] = settings.Enabled,
            ["controlMovement"] = settings.ControlMovement,
            ["radarEnabled"] = settings.Radar.Enabled,
            ["sceneGuideEnabled"] = settings.Radar.ShowWorld3DOverlay,
            ["asyncSolverEnabled"] = settings.AsyncSolverEnabled,
            ["autoSprintEnabled"] = settings.AutoSprintEnabled,
            ["pluginConflictBlocked"] = conflictBlocked,
            ["conflictingPlugin"] = conflictGuard?.ConflictingPluginName ?? string.Empty,
            ["effectivelyActive"] = !conflictBlocked && settings.ComputeIsEffectivelyActive()
        };

        target["engine"] = new JsonObject
        {
            ["territoryId"] = enc.TerritoryId,
            ["dutyKey"] = enc.DutyKey,
            ["dutiesDirectory"] = enc.DutiesDirectory,
            ["catalogLoaded"] = enc.CatalogLoaded,
            ["loadedDutyCount"] = enc.LoadedDutyCount,
            ["activeStageId"] = enc.ActiveStageId,
            ["declarativeRuleCount"] = enc.DeclarativeRuleCount,
            ["activeEffectCount"] = enc.ActiveEffectCount,
            ["activeStrategyId"] = enc.ActiveStrategyId,
            ["hasScript"] = enc.HasScript,
            ["scriptState"] = enc.ScriptState.ToString(),
            ["scriptErrorSummary"] = enc.ScriptErrorSummary,
            ["negativeCacheCount"] = enc.NegativeCacheCount,
            ["prewarmingTerritoryId"] = enc.PrewarmingTerritoryId
        };

        target["arenaGate"] = new JsonObject
        {
            ["bossEngaged"] = coordinator.IsBossEngaged,
            ["allows"] = coordinator.LastArenaGateAllows,
            ["signedDistanceInside"] = Finite(coordinator.LastArenaSignedDistanceInside),
            ["arenaKind"] = coordinator.LastArenaBounds.Kind.ToString()
        };

        var floor = coordinator.GetDynamicFloorDebugInfo();
        target["dynamicFloor"] = new JsonObject
        {
            ["available"] = floor.Available,
            ["hasData"] = floor.HasData,
            ["walkableCells"] = floor.WalkableCells,
            ["blockedCells"] = floor.BlockedCells,
            ["reachableCells"] = floor.ReachableCells,
            ["disconnectedCells"] = floor.DisconnectedCells,
            ["topologyVersion"] = floor.TopologyVersion,
            ["lastFrameRays"] = floor.LastFrameRays,
            ["mismatchCount"] = floor.MismatchCount,
            ["lastMismatchKind"] = floor.LastMismatchKind
        };

        target["solver"] = new JsonObject
        {
            ["mode"] = stats.SolveMode.ToString(),
            ["workspaceAllocated"] = stats.IsWorkspaceAllocated,
            ["asyncThreadRunning"] = stats.IsAsyncThreadRunning,
            ["epoch"] = stats.Epoch,
            ["generation"] = stats.LatestGeneration,
            ["completedCount"] = stats.CompletedSolveCount,
            ["preemptedCount"] = stats.PreemptedSolveCount,
            ["failedCount"] = stats.FailedSolveCount,
            ["p0InFlight"] = stats.IsP0InFlight,
            ["lastDurationUs"] = stats.LastSolveDurationUs,
            ["estimatedLatencyMs"] = Finite(stats.EstimatedSolveLatencyMs),
            ["guardReason"] = stats.LastGuardReason.ToString(),
            ["guardFallbackCount"] = stats.GuardFallbackCount,
            ["tier"] = res.Tier.ToString(),
            ["needsMove"] = res.NeedsMove,
            ["targetX"] = Finite(res.TargetPoint.X),
            ["targetZ"] = Finite(res.TargetPoint.Y),
            ["nextWaypointX"] = Finite(res.NextWaypoint.X),
            ["nextWaypointZ"] = Finite(res.NextWaypoint.Y),
            ["minHazardSdf"] = Finite(res.TargetMinHazardSdf),
            ["evaluatedCandidates"] = res.EvaluatedCandidates,
            ["expandedSippNodes"] = res.ExpandedSippNodes,
            ["narrowGapRetries"] = res.NarrowGapRetries,
            ["wantSprint"] = res.WantSprint,
            ["wantAntiKnockback"] = res.WantAntiKnockback,
            ["mustInterruptCast"] = res.MustInterruptCast
        };

        var hazardCap = Math.Clamp(limits.MaxCollectionItems, 0, RadarRenderSnapshot.MaxHazards);
        var hazardCount = coordinator.CopyActiveHazards(_hazardBuffer.AsSpan(0, hazardCap));
        var hazardArr = new JsonArray();
        for (var i = 0; i < hazardCount; i++)
        {
            ref readonly var h = ref _hazardBuffer[i];
            hazardArr.Add(new JsonObject
            {
                ["id"] = h.Primitive.Id,
                ["actionId"] = h.ActionId,
                ["ruleId"] = h.RuleId,
                ["kind"] = h.Primitive.Kind.ToString(),
                ["certainty"] = h.Primitive.Certainty.ToString(),
                ["remainingMs"] = (int)MathF.Max(0f, h.RemainingSec * 1000f),
                ["source"] = h.Source.ToString()
            });
        }
        target["hazards"] = hazardArr;

        var slotCount = coordinator.CopySlotDebugEntries(_slotBuffer);
        var slotArr = new JsonArray();
        for (var i = 0; i < slotCount; i++)
        {
            ref readonly var s = ref _slotBuffer[i];
            slotArr.Add(new JsonObject
            {
                ["stageIndex"] = s.StageIndex,
                ["ruleId"] = s.RuleId,
                ["selfSlot"] = s.SelfSlotIndex,
                ["standardSelfSlot"] = s.StandardSelfSlotIndex,
                ["gatePhase"] = s.GatePhase.ToString(),
                ["rebindReason"] = s.RebindReason.ToString(),
                ["selfLocked"] = s.IsSelfLocked,
                ["totalRebinds"] = s.TotalSelfRebinds,
                ["tabuMask"] = s.TabuMask
            });
        }
        target["slots"] = slotArr;

        var decision = movementArbiter.LastDecision;
        target["movement"] = new JsonObject
        {
            ["controlEnabled"] = settings.Enabled && settings.ControlMovement,
            ["takeoverActive"] = coordinator.LastTakeoverActive,
            ["takeoverReason"] = coordinator.LastTakeoverReason.ToString(),
            ["arbiterOwner"] = movementArbiter.Owner.ToString(),
            ["lockReason"] = movementArbiter.LastLockReason.ToString(),
            ["localMovementActive"] = decision.LocalMovementActive,
            ["withinArrivalDeadband"] = decision.WithinArrivalDeadband,
            ["remainingHysteresisSec"] = Finite(decision.RemainingHysteresisSec),
            ["facingApplied"] = decision.FacingApplied
        };

        var hitCap = Math.Clamp(limits.MaxCollectionItems, 0, MechanicsUnplannedHitTracker.RingCapacity);
        var hitCount = coordinator.CopyRecentUnplannedHits(_hitBuffer.AsSpan(0, hitCap));
        var hitArr = new JsonArray();
        for (var i = 0; i < hitCount; i++)
        {
            ref readonly var hit = ref _hitBuffer[i];
            hitArr.Add(new JsonObject
            {
                ["sampledAtMs"] = hit.SampledAtMs,
                ["actionId"] = hit.ActionId,
                ["sourceEntityId"] = hit.SourceEntityId,
                ["damage"] = hit.Damage,
                ["playerX"] = Finite(hit.PlayerX),
                ["playerZ"] = Finite(hit.PlayerZ),
                ["hint"] = hit.Hint
            });
        }

        target["unplannedHits"] = new JsonObject
        {
            ["total"] = coordinator.TotalUnplannedHitCount,
            ["recent"] = hitArr
        };

        return true;
    }

    private static float? Finite(float value) => float.IsFinite(value) ? value : null;
}
