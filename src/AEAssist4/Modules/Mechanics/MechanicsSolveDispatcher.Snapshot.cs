using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="MechanicsSolveDispatcher"/> 的输入快照填充、同步求解调度与轨迹结果构建分部。
/// </summary>
public sealed partial class MechanicsSolveDispatcher
{
    private bool _committedTargetHasWait;
    private SolveTier _committedTargetTier;

    private void SubmitAsyncSnapshot(
        in WalkableDomain domain,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        in SolverConfig config,
        in LatencyBudgetModel budget,
        float nowSec,
        long sampledAtMs,
        Vector2 selfVelocityXZ,
        float selfFacingRad,
        ReadOnlySpan<TacticalAllyPose> allies,
        bool playerInDangerHint,
        bool forceP0Edge,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        float goalDeadlineSec,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<Vector2> nextStageSlotAnchors,
        ReadOnlySpan<float> nextStageSlotDeadlines,
        in StillnessWindowSpec stillnessWindow,
        ReadOnlySpan<PlatformIslandSpec> platformIslands,
        ReadOnlySpan<AffordanceSpec> affordances,
        bool hasResolvedBranch,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in MobilityOptionBuffer mobilityOptions)
    {
        var slot = _asyncHost!.BeginSubmit();
        PopulateInputSlot(
            slot,
            in domain,
            in arena,
            hazards,
            in goal,
            in player,
            in config,
            in budget,
            selfVelocityXZ,
            selfFacingRad,
            allies,
            branchRegions,
            activeBranchMask,
            resolvedBranchId,
            forbiddenArcs,
            goalDeadlineSec,
            futureHazards,
            nextStageSlotAnchors,
            nextStageSlotDeadlines,
            in stillnessWindow,
            platformIslands,
            affordances,
            hasResolvedBranch,
            in hardConstraints,
            in combatValue,
            in mobilityOptions);

        // M-04: 使用顺序无关边沿哈希，且仅在安全->危险上升沿/拓扑边沿/熔断边沿触发 P0Critical，
        // 持续逃离期走 P1Cooperative 避免每帧抢占取消在途异步求解。
        var fullEdgeHash = slot.ComputePreemptionEdgeHash(includeFloorGrid: true);
        var coreEdgeHash = slot.ComputePreemptionEdgeHash(includeFloorGrid: false);
        slot.PrecomputedEdgeHash = fullEdgeHash;
        slot.PrecomputedCoreEdgeHash = coreEdgeHash;
        slot.HasPrecomputedEdgeHash = true;
        var enteredDangerEdge = playerInDangerHint && !_prevPlayerInDanger;
        _prevPlayerInDanger = playerInDangerHint;
        var priority = (fullEdgeHash != _lastEdgeHash || enteredDangerEdge || forceP0Edge)
            ? ComputeTriggerPriority.P0Critical
            : (playerInDangerHint ? ComputeTriggerPriority.P1Cooperative : ComputeTriggerPriority.P2Periodic);
        _lastEdgeHash = fullEdgeHash;
        LastSubmittedPriority = priority;
        _asyncHost.CommitSubmit(priority, sampledAtMs, nowSec);
    }

    private void PopulateInputSlot(
        TacticalInputSlot slot,
        in WalkableDomain domain,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        in SolverConfig config,
        in LatencyBudgetModel budget,
        Vector2 selfVelocityXZ,
        float selfFacingRad,
        ReadOnlySpan<TacticalAllyPose> allies,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        float goalDeadlineSec,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<Vector2> nextStageSlotAnchors,
        ReadOnlySpan<float> nextStageSlotDeadlines,
        in StillnessWindowSpec stillnessWindow,
        ReadOnlySpan<PlatformIslandSpec> platformIslands,
        ReadOnlySpan<AffordanceSpec> affordances,
        bool hasResolvedBranch,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in MobilityOptionBuffer mobilityOptions)
    {
        var hasCorridorPatch = domain.CorridorPatch is { HasAnchor: true };
        var hasFloorGrid = domain.FloorGrid is { HasData: true };
        slot.ArenaSummary = new TacticalArenaSummary
        {
            Arena = arena,
            HasCorridorPatch = hasCorridorPatch,
            HasFloorGrid = hasFloorGrid,
            LearnedDeathwall = domain.LearnedDeathwall
        };
        if (hasCorridorPatch)
        {
            var srcPatch = domain.CorridorPatch!;
            if (slot.CachedCorridorPatchVersion != srcPatch.Version
                || !slot.CorridorPatch.HasAnchor
                || slot.CorridorPatch.OriginMin != srcPatch.OriginMin)
            {
                slot.CorridorPatch.CopyFrom(srcPatch);
                slot.CachedCorridorPatchVersion = srcPatch.Version;
            }
        }
        else if (slot.CachedCorridorPatchVersion != int.MinValue || slot.CorridorPatch.HasAnchor)
        {
            slot.CorridorPatch.Reset();
            slot.CachedCorridorPatchVersion = int.MinValue;
        }
        if (hasFloorGrid)
        {
            var srcFloor = domain.FloorGrid!;
            var srcVer = (ulong)srcFloor.TopologyVersion;
            var srcHash = srcFloor.TopologyHash;
            if (slot.CachedFloorTopologyVersion != srcVer
                || slot.CachedFloorTopologyHash != srcHash
                || !slot.FloorGrid.HasData
                || slot.FloorGrid.CenterXZ != srcFloor.CenterXZ)
            {
                slot.FloorGrid.CopyFrom(srcFloor);
                slot.CachedFloorTopologyVersion = srcVer;
                slot.CachedFloorTopologyHash = srcHash;
            }
        }
        else if (slot.CachedFloorTopologyVersion != ulong.MaxValue || slot.FloorGrid.HasData)
        {
            slot.FloorGrid.Reset();
            slot.CachedFloorTopologyVersion = ulong.MaxValue;
            slot.CachedFloorTopologyHash = 0UL;
        }

        slot.Goal = goal;
        slot.HardConstraints = hardConstraints;
        slot.CombatValue = combatValue;
        slot.MobilityOptions = mobilityOptions;
        slot.GoalDeadlineSec = goalDeadlineSec;
        slot.SolverConfig = config;
        slot.LatencyBudget = budget;
        slot.StillnessWindow = stillnessWindow;
        slot.SelfPositionXZ = player.Position;
        slot.SelfVelocityXZ = selfVelocityXZ;
        slot.SelfFacingRad = selfFacingRad;
        slot.MoveSpeedYalmsPerSec = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : config.DefaultPlayerSpeedYalmsPerSec;
        slot.IsCasting = player.IsCasting;
        slot.RemainingCastSec = player.RemainingCastSec;
        slot.SlidecastWindowActive = player.SlidecastWindowActive;
        slot.HasObservedAntiKnockbackImmunity = player.HasObservedAntiKnockbackImmunity;
        slot.AntiKnockbackImmunityRemainingSec = player.AntiKnockbackImmunityRemainingSec;
        slot.EffectiveGcdSec = player.EffectiveGcdSec > 0.1f ? player.EffectiveGcdSec : 2.5f;
        slot.ValueZones = player.ValueZones;
        slot.CurrentCastTotalSec = player.CurrentCastTotalSec;
        slot.NextCastDurationSec = player.NextCastDurationSec;
        slot.NextCastSlidecastEligible = player.NextCastSlidecastEligible;
        slot.StopFlushMarginSec = player.StopFlushMarginSec;
        slot.TraversalState = player.TraversalState;

        var ic = Math.Min(platformIslands.Length, TacticalInputSlot.MaxPlatformIslands);
        for (var i = 0; i < ic; i++)
            slot.PlatformIslands[i] = platformIslands[i];
        slot.PlatformIslandCount = ic;

        var afc = Math.Min(affordances.Length, TacticalInputSlot.MaxAffordances);
        for (var i = 0; i < afc; i++)
            slot.Affordances[i] = affordances[i];
        slot.AffordanceCount = afc;

        // M-03: 向同步/异步双核统一透传唯一权威意图承诺源（含 Wait 与层级状态，避免双核每 250ms 互覆乒乓）。
        if (!_hasCommittedTarget)
        {
            _committedTargetHasWait = false;
            _committedTargetTier = SolveTier.None;
        }
        else if (LastResult.PlanNeedsMove
            && LastResult.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined
            && Vector2.DistanceSquared(LastResult.TargetPoint, _committedTargetXZ) <= 0.01f)
        {
            _committedTargetHasWait = LastResult.HasSippWait || LastResult.UsedAftermathCandidate;
            _committedTargetTier = LastResult.Tier;
        }

        slot.HasCommittedTarget = _hasCommittedTarget;
        slot.CommittedTargetXZ = _committedTargetXZ;
        slot.CommittedTargetTimestampSec = _committedTargetTimestampSec;
        slot.CommittedTargetHasWait = _hasCommittedTarget && _committedTargetHasWait;
        slot.CommittedTargetTier = _hasCommittedTarget ? _committedTargetTier : SolveTier.None;
        slot.HasCommittedEmergencyTarget = _hasCommittedEmergencyTarget;
        slot.CommittedEmergencyTargetXZ = _committedEmergencyTargetXZ;
        slot.CommittedEmergencyTimestampSec = _committedEmergencyTimestampSec;

        var hc = Math.Min(hazards.Length, TacticalInputSlot.MaxHazards);
        for (var i = 0; i < hc; i++)
            slot.Hazards[i] = hazards[i];
        slot.HazardCount = hc;

        var fhc = Math.Min(futureHazards.Length, TacticalInputSlot.MaxFutureHazards);
        for (var i = 0; i < fhc; i++)
            slot.FutureHazards[i] = futureHazards[i];
        slot.FutureHazardCount = fhc;

        var nsc = Math.Min(Math.Min(nextStageSlotAnchors.Length, nextStageSlotDeadlines.Length), TacticalInputSlot.MaxNextStageSlots);
        for (var i = 0; i < nsc; i++)
        {
            slot.NextStageSlotAnchors[i] = nextStageSlotAnchors[i];
            slot.NextStageSlotDeadlines[i] = nextStageSlotDeadlines[i];
        }
        slot.NextStageSlotCount = nsc;

        var ac = Math.Min(allies.Length, TacticalInputSlot.MaxAllies);
        for (var i = 0; i < ac; i++)
            slot.Allies[i] = allies[i];
        slot.AllyCount = ac;

        var bc = Math.Min(branchRegions.Length, TacticalInputSlot.MaxBranches);
        for (var i = 0; i < bc; i++)
            slot.BranchRegions[i] = branchRegions[i];
        slot.ActiveBranchMask = activeBranchMask;
        slot.HasResolvedBranch = hasResolvedBranch;
        slot.ResolvedBranchId = resolvedBranchId;

        var fc = Math.Min(forbiddenArcs.Length, TacticalInputSlot.MaxForbiddenArcs);
        for (var i = 0; i < fc; i++)
            slot.ForbiddenArcs[i] = forbiddenArcs[i];
        slot.ForbiddenArcCount = fc;
    }

    private SolverResult SolveSync(
        in WalkableDomain domain,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec,
        long sampledAtMs,
        Vector2 selfVelocityXZ,
        float selfFacingRad,
        ReadOnlySpan<TacticalAllyPose> allies,
        in SolverConfig config,
        MechanicsSolveMode mode,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        float goalDeadlineSec,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<Vector2> nextStageSlotAnchors,
        ReadOnlySpan<float> nextStageSlotDeadlines,
        in StillnessWindowSpec stillnessWindow,
        ReadOnlySpan<PlatformIslandSpec> platformIslands,
        ReadOnlySpan<AffordanceSpec> affordances,
        bool hasResolvedBranch,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in MobilityOptionBuffer mobilityOptions)
    {
        var budget = new LatencyBudgetModel(_configuration.Mechanics.NetworkLatencyCapMs, hasRttSample: true);
        var slot = _syncInputSlot!;
        slot.ClearForReuse();
        PopulateInputSlot(
            slot,
            in domain,
            in arena,
            hazards,
            in goal,
            in player,
            in config,
            in budget,
            selfVelocityXZ,
            selfFacingRad,
            allies,
            branchRegions,
            activeBranchMask,
            resolvedBranchId,
            forbiddenArcs,
            goalDeadlineSec,
            futureHazards,
            nextStageSlotAnchors,
            nextStageSlotDeadlines,
            in stillnessWindow,
            platformIslands,
            affordances,
            hasResolvedBranch,
            in hardConstraints,
            in combatValue,
            in mobilityOptions);
        slot.NowSec = nowSec;
        slot.InputSampledAtMs = sampledAtMs;
        slot.SolveOriginTimeSec = nowSec;
        slot.ExtrapolatedSelfXZ = player.Position;
        slot.HasExplicitSolveOrigin = true;
        slot.Epoch = _asyncHost?.CurrentEpoch ?? 0UL;
        slot.Generation = _asyncHost?.LatestGeneration ?? 0L;

        var plan = _syncPlan!;
        plan.Clear();
        plan.Epoch = slot.Epoch;
        plan.Generation = slot.Generation;
        plan.InputSampledAtMs = sampledAtMs;
        plan.SolvedAtSec = nowSec;
        plan.CommitAtSec = nowSec;
        var startUs = _computeClock.ElapsedMicroseconds;
        var cancel = SolveCancellationToken.None;
        _syncKernel!.Solve(slot, plan, ref cancel);
        var elapsedUs = Math.Max(0L, _computeClock.ElapsedMicroseconds - startUs);
        plan.SolveDurationMicroseconds = elapsedUs;

        CopyPlanDiagnostics(plan);
        var res = BuildResultFromSyncPlan(plan, _lastWaypointCount);
        RecordCommitmentFromResult(in res, nowSec);
        _lastSolveDurationUs = elapsedUs;
        LastSolveMode = mode;
        LastResult = res;
        return res;
    }

    private static SolverResult BuildIdleSafeResult(in SolverPlayerState player) => new()
    {
        NeedsMove = false,
        PlanNeedsMove = false,
        MovePermittedNow = false,
        Regime = CasterMovementRegime.TurretHold,
        SlackToDeadlineSec = float.PositiveInfinity,
        EarliestThreatSec = float.PositiveInfinity,
        UrgencyTier = GuideUrgencyTier.None,
        Urgency01 = 0f,
        TargetPoint = player.Position,
        NextWaypoint = player.Position,
        TimeUntilMandatoryMoveSec = float.PositiveInfinity,
        Tier = SolveTier.L0Stay,
        TargetMinHazardSdf = float.PositiveInfinity
    };

    private static SolverResult BuildCompletedSafeResult(in SolverPlayerState player, in RealtimeGuardDecision guard) => new()
    {
        NeedsMove = false,
        PlanNeedsMove = false,
        MovePermittedNow = false,
        Regime = CasterMovementRegime.TurretHold,
        SlackToDeadlineSec = float.PositiveInfinity,
        EarliestThreatSec = float.PositiveInfinity,
        UrgencyTier = GuideUrgencyTier.None,
        Urgency01 = 0f,
        TargetPoint = player.Position,
        NextWaypoint = player.Position,
        TimeUntilMandatoryMoveSec = float.PositiveInfinity,
        WantAntiKnockback = guard.WantAntiKnockback,
        Tier = SolveTier.L0Stay,
        TargetMinHazardSdf = float.PositiveInfinity
    };

    private static SolverResult BuildStillnessStopResult(in SolverPlayerState player, in RealtimeGuardDecision guard) => new()
    {
        NeedsMove = false,
        PlanNeedsMove = false,
        MovePermittedNow = false,
        Regime = CasterMovementRegime.TurretHold,
        SlackToDeadlineSec = float.PositiveInfinity,
        EarliestThreatSec = float.PositiveInfinity,
        UrgencyTier = GuideUrgencyTier.None,
        Urgency01 = 0f,
        TargetPoint = player.Position,
        NextWaypoint = player.Position,
        TimeUntilMandatoryMoveSec = float.PositiveInfinity,
        MustInterruptCast = guard.ForceCancelCast,
        WantAntiKnockback = guard.WantAntiKnockback,
        WantSprint = false,
        Tier = SolveTier.L0Stay,
        TargetMinHazardSdf = float.PositiveInfinity
    };

    private static SolverResult BuildResultFromSyncPlan(CommittedTrajectoryPlan plan, int stage0WaypointCount) => new()
    {
        NeedsMove = plan.NeedsMove,
        PlanNeedsMove = plan.PlanNeedsMove,
        MovePermittedNow = plan.MovePermittedNow,
        Regime = plan.Regime,
        SlidecastStepsPlanned = plan.SlidecastStepsPlanned,
        SlackToDeadlineSec = plan.SlackToDeadlineSec,
        EarliestThreatSec = plan.EarliestThreatSec,
        ArenaReturnThreatSec = plan.ArenaReturnThreatSec,
        PathLengthYalms = plan.PathLengthYalms,
        EstimatedTravelSec = plan.EstimatedTravelSec,
        UrgencyTier = plan.UrgencyTier,
        Urgency01 = plan.Urgency01,
        RequiredMoveDistanceYalms = plan.RequiredMoveDistanceYalms,
        PreferredSlidecastDir = plan.PreferredSlidecastDir,
        StayedInStationAnchor = plan.StayedInStationAnchor,
        HasStochasticPrior = plan.HasStochasticPrior,
        StochasticMoveProb = plan.StochasticMoveProb,
        StochasticMoveDistanceP95Yalms = plan.StochasticMoveDistanceP95Yalms,
        StochasticMoveDemandCvarGcds = plan.StochasticMoveDemandCvarGcds,
        StochasticStationDwellProb = plan.StochasticStationDwellProb,
        ExpectedInstantDemandMeanGcds = plan.ExpectedInstantDemandMeanGcds,
        StochasticWindowHorizonMs = plan.StochasticWindowHorizonMs,
        TargetPoint = plan.TargetPointXZ,
        NextWaypoint = plan.NextWaypointXZ,
        WaypointCount = plan.NeedsMove ? stage0WaypointCount : 0,
        HasSippWait = plan.HasSippWait,
        WaitPoint = plan.WaitPointXZ,
        WaitDurationSec = plan.WaitDurationSec,
        TimeUntilMandatoryMoveSec = plan.TimeUntilMandatoryMoveSec,
        MustInterruptCast = plan.MustInterruptCast,
        WantAntiKnockback = plan.WantAntiKnockback,
        WantSprint = plan.WantSprint,
        Tier = plan.Tier,
        TargetMinHazardSdf = plan.TargetMinHazardSdf,
        EvaluatedCandidates = plan.EvaluatedCandidates,
        ExpandedSippNodes = plan.ExpandedSippNodes,
        NarrowGapRetries = plan.NarrowGapRetries,
        ElapsedMicroseconds = plan.SolveDurationMicroseconds,
        UsedAftermathCandidate = plan.UsedAftermathCandidate,
        Stage1CostToGoYalms = plan.Stage1CostToGoYalms,
        SatisfiedHardConstraintCount = plan.SatisfiedHardConstraintCount,
        TotalHardConstraintCount = plan.TotalHardConstraintCount,
        CombatValueCost = plan.CombatValueCost,
        PlannedMobility = plan.PlannedMobility
    };

    internal static SolverResult BuildResultFromPlan(
        CommittedTrajectoryPlan plan,
        in RealtimeGuardDecision guard,
        in SolverPlayerState player,
        float nowSec)
    {
        var stage0Count = plan.GetStage0SegmentCount();
        var planNeedsMove = guard.NeedsMove || plan.PlanNeedsMove;
        var target = stage0Count > 0 && planNeedsMove
            ? plan.Segments[stage0Count - 1].EndXZ
            : plan.TargetPointXZ;
        var elapsedSec = MathF.Max(0f, nowSec - plan.SolvedAtSec);
        var hasFinitePlanDeadline = float.IsFinite(plan.EarliestThreatSec)
            || float.IsFinite(plan.SlackToDeadlineSec)
            || plan.Regime == CasterMovementRegime.EmergencyBreak;
        var timeUntilMandatory = guard.ForceCancelCast
            ? 0f
            : (float.IsFinite(plan.TimeUntilMandatoryMoveSec)
                ? MathF.Max(0f, plan.TimeUntilMandatoryMoveSec - elapsedSec)
                : (guard.NeedsMove && hasFinitePlanDeadline ? 0f : float.PositiveInfinity));
        var slackSec = float.IsFinite(plan.SlackToDeadlineSec)
            ? plan.SlackToDeadlineSec - elapsedSec
            : float.PositiveInfinity;
        var liveForceCancelCast = false;
        if (guard.NeedsMove && player.IsCasting && !player.SlidecastWindowActive)
        {
            const float SlidecastWindowSec = 0.45f;
            var castWaitSec = MathF.Max(0f, player.RemainingCastSec - SlidecastWindowSec);
            if (plan.Tier == SolveTier.Unavoidable)
            {
                liveForceCancelCast = true;
            }
            else if (float.IsFinite(slackSec) && slackSec < castWaitSec)
            {
                liveForceCancelCast = true;
            }
            else if (float.IsFinite(plan.EarliestThreatSec))
            {
                var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : 6.0f;
                var liveTravelSec = Vector2.Distance(player.Position, target) / speed;
                if ((plan.EarliestThreatSec - nowSec) < castWaitSec + liveTravelSec)
                    liveForceCancelCast = true;
            }
        }
        var forceCancelCast = guard.ForceCancelCast || liveForceCancelCast;
        var regime = forceCancelCast ? CasterMovementRegime.EmergencyBreak : plan.Regime;
        var emergencyAllowed = forceCancelCast || regime == CasterMovementRegime.EmergencyBreak || plan.Tier == SolveTier.Unavoidable;
        var castBlocksMove = player.IsCasting && !player.SlidecastWindowActive && !emergencyAllowed;
        // M-01: TrackingCommittedPlan 下以 guard.NeedsMove 为当帧唯一移动权威，禁止 || plan.NeedsMove 覆写，
        // 并在停止/等待帧将 NextWaypoint 保持在玩家当前位置，绝不回退 plan.Segments[0].EndXZ。
        var needsMove = guard.NeedsMove && !castBlocksMove;
        var movePermittedNow = (guard.NeedsMove || forceCancelCast) && !castBlocksMove;
        var nextWp = needsMove ? guard.TargetPointXZ : player.Position;
        if (!planNeedsMove)
            target = player.Position;
        var liveRemainingDist = Vector2.Distance(player.Position, target);
        var requiredMoveDist = !planNeedsMove
            ? 0f
            : (!guard.NeedsMove || stage0Count <= 1
                ? liveRemainingDist
                : MathF.Max(liveRemainingDist, plan.RequiredMoveDistanceYalms));

        var urgencyTier = plan.UrgencyTier;
        var urgency01 = plan.Urgency01;
        if (!planNeedsMove)
        {
            urgencyTier = GuideUrgencyTier.None;
            urgency01 = 0f;
        }
        else if (!needsMove)
        {
            urgencyTier = GuideUrgencyTier.PreviewHold;
        }
        else if (forceCancelCast && urgencyTier < GuideUrgencyTier.Critical)
        {
            urgencyTier = GuideUrgencyTier.Critical;
            urgency01 = MathF.Max(urgency01, 0.9f);
        }

        var effectiveTimeUntilMandatory = forceCancelCast ? 0f : timeUntilMandatory;

        return new SolverResult
        {
            NeedsMove = needsMove,
            PlanNeedsMove = planNeedsMove,
            MovePermittedNow = movePermittedNow,
            Regime = regime,
            SlidecastStepsPlanned = plan.SlidecastStepsPlanned,
            SlackToDeadlineSec = slackSec,
            EarliestThreatSec = plan.EarliestThreatSec,
            ArenaReturnThreatSec = plan.ArenaReturnThreatSec,
            PathLengthYalms = plan.PathLengthYalms,
            EstimatedTravelSec = plan.EstimatedTravelSec,
            UrgencyTier = urgencyTier,
            Urgency01 = urgency01,
            RequiredMoveDistanceYalms = requiredMoveDist,
            PreferredSlidecastDir = plan.PreferredSlidecastDir,
            StayedInStationAnchor = plan.StayedInStationAnchor,
            HasStochasticPrior = plan.HasStochasticPrior,
            StochasticMoveProb = plan.StochasticMoveProb,
            StochasticMoveDistanceP95Yalms = plan.StochasticMoveDistanceP95Yalms,
            StochasticMoveDemandCvarGcds = plan.StochasticMoveDemandCvarGcds,
            StochasticStationDwellProb = plan.StochasticStationDwellProb,
            ExpectedInstantDemandMeanGcds = plan.ExpectedInstantDemandMeanGcds,
            StochasticWindowHorizonMs = plan.StochasticWindowHorizonMs,
            TargetPoint = target,
            NextWaypoint = needsMove ? nextWp : player.Position,
            WaypointCount = needsMove ? stage0Count : 0,
            HasSippWait = plan.HasSippWait,
            WaitPoint = plan.WaitPointXZ,
            WaitDurationSec = plan.WaitDurationSec,
            TimeUntilMandatoryMoveSec = effectiveTimeUntilMandatory,
            MustInterruptCast = forceCancelCast || plan.MustInterruptCast,
            WantAntiKnockback = guard.WantAntiKnockback || plan.WantAntiKnockback,
            WantSprint = guard.WantSprint || plan.WantSprint,
            Tier = plan.Tier,
            TargetMinHazardSdf = plan.TargetMinHazardSdf,
            EvaluatedCandidates = plan.EvaluatedCandidates,
            ExpandedSippNodes = plan.ExpandedSippNodes,
            NarrowGapRetries = plan.NarrowGapRetries,
            ElapsedMicroseconds = plan.SolveDurationMicroseconds,
            UsedAftermathCandidate = plan.UsedAftermathCandidate,
            Stage1CostToGoYalms = plan.Stage1CostToGoYalms,
            SatisfiedHardConstraintCount = plan.SatisfiedHardConstraintCount,
            TotalHardConstraintCount = plan.TotalHardConstraintCount,
            CombatValueCost = plan.CombatValueCost,
            PlannedMobility = plan.PlannedMobility
        };
    }

    private void CopyPlanDiagnostics(CommittedTrajectoryPlan plan)
    {
        var sc = Math.Min(plan.SegmentCount, _lastSegments.Length);
        if (sc > 0)
            Array.Copy(plan.Segments, _lastSegments, sc);
        _lastSegmentCount = sc;
        LastHasActiveTransitionAction = plan.HasActiveTransitionAction;
        LastActiveTransitionSegment = plan.HasActiveTransitionAction ? plan.ActiveTransitionSegment : default;

        // 保持 LastWaypoints 仅包含 Stage 0 航点，避免后续虚线前瞻污染旧调用方。
        var stage0Count = plan.GetStage0SegmentCount();
        var wc = 0;
        if (plan.PlanNeedsMove)
        {
            for (var i = 0; i < stage0Count && wc < _lastWaypoints.Length; i++)
            {
                ref readonly var seg = ref plan.Segments[i];
                if (seg.MoveMode == TrajectoryMoveMode.Stop)
                    continue;
                if (seg.MoveMode == TrajectoryMoveMode.Wait && wc > 0 && Vector2.DistanceSquared(_lastWaypoints[wc - 1], seg.EndXZ) <= 1e-6f)
                    continue;
                _lastWaypoints[wc++] = seg.EndXZ;
            }
        }
        _lastWaypointCount = wc;

        var cc = Math.Min(plan.CorridorCenterCount, _lastCorridorCenters.Length);
        if (cc > 0)
            Array.Copy(plan.CorridorCenters, _lastCorridorCenters, cc);
        _lastCorridorCenterCount = cc;
    }
}
