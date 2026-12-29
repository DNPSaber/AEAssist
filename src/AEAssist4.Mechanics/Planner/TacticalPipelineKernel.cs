using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>单阶段/多阶段战术求解管线内核（实现 <see cref="ITacticalSolveKernel"/>，零 Dalamud/Core 依赖）。</summary>
public sealed class TacticalPipelineKernel : ITacticalSolveKernel
{
    /// <summary>多段前瞻默认时间视野（秒）。</summary>
    public const float DefaultLookaheadHorizonSec = 4.8f;

    private const int MaxFutureLogicalStages = 2;
    private const int MaxFuturePreviewWaypoints = 8;
    private const float MinFutureMoveDistanceYalms = 1.25f;
    private const float MinFutureHazardMoveDistanceYalms = 0.50f;
    private const float FutureTargetHysteresisYalms = 1.0f;
    private const float FutureTargetHysteresisWindowSec = 3.0f;
    private const int FutureSippMaxNodes = 256;

    private readonly HybridAvoidanceSolver _solver = new();
    private readonly SolverWorkspace _workspace = new();
    private readonly MacroTransitionWorkspace _macroWorkspace = new();
    private readonly IComputeClock _clock;
    private readonly HazardPrimitive[] _lookaheadHazards = new HazardPrimitive[TacticalInputSlot.MaxHazards + TacticalInputSlot.MaxFutureHazards];
    private readonly HazardPrimitive[] _stageHazards = new HazardPrimitive[TacticalInputSlot.MaxHazards + TacticalInputSlot.MaxFutureHazards];
    private readonly Vector2[] _lastFutureTargets = new Vector2[MaxFutureLogicalStages];
    private readonly float[] _lastFutureTargetTimes = new float[MaxFutureLogicalStages];
    private readonly bool[] _hasLastFutureTarget = new bool[MaxFutureLogicalStages];

    /// <summary>构造战术求解管线内核。</summary>
    public TacticalPipelineKernel(IComputeClock? computeClock = null)
    {
        _clock = computeClock ?? StopwatchComputeClock.Shared;
    }

    /// <summary>清空内核持有的安全目标、应急逃生目标与多段前瞻迟滞缓存（供空闲/纪元失效复位）。</summary>
    public void ResetHysteresis()
    {
        _solver.ResetHysteresis();
        ClearFutureHysteresis(fromIndex: 0);
    }

    /// <inheritdoc />
    public void Solve(TacticalInputSlot input, CommittedTrajectoryPlan output, ref SolveCancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (cancel.IsCancellationRequested)
        {
            output.WasPreempted = true;
            output.IsValid = false;
            return;
        }

        var startSec = input.HasExplicitSolveOrigin ? input.SolveOriginTimeSec : input.NowSec;

        // M-05: 静止/热病/冻结/加速度炸弹保护窗内强制输出急停轨迹，绝不产生逃逸位移。
        if (input.StillnessWindow.IsEnforcedAt(input.NowSec, in input.LatencyBudget)
            || input.StillnessWindow.IsEnforcedAt(startSec, in input.LatencyBudget))
        {
            EmitStillnessStopPlan(input, output, startSec);
            return;
        }

        // M-03: 消费外部显式承诺提示，使同步核与异步核共享唯一权威目标承诺源（含 Wait 与层级状态）。
        if (input.HasCommittedTarget || input.HasCommittedEmergencyTarget)
        {
            _solver.ApplyExternalCommitment(
                input.HasCommittedTarget,
                input.CommittedTargetXZ,
                input.CommittedTargetTimestampSec,
                input.HasCommittedEmergencyTarget,
                input.CommittedEmergencyTargetXZ,
                input.CommittedEmergencyTimestampSec,
                input.CommittedTargetHasWait,
                input.CommittedTargetTier);
        }

        var player = input.ToSolverPlayerState(useExtrapolatedPosition: true);
        var hazards = input.Hazards.AsSpan(0, Math.Clamp(input.HazardCount, 0, TacticalInputSlot.MaxHazards));

        // 严格 0 ns / 0 B 旁路：单岛、无交互物、无状态条件危险且目标无岛屿/状态约束时直接走原微层管线。
        var hasStateConditionedHazards = false;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (hazards[i].StateCondition.HasAnyCondition)
            {
                hasStateConditionedHazards = true;
                break;
            }
        }
        var bypassMacro = input.PlatformIslandCount <= 1
            && input.AffordanceCount == 0
            && !hasStateConditionedHazards
            && !input.Goal.HasIslandOrStateRequirement
            && !input.HardConstraints.HasIslandOrStateRequirement;

        WalkableDomain domain;
        var currentIslandId = input.TraversalState.CurrentIslandId;
        var currentElevationY = input.TraversalState.ElevationY;
        var hasMatchedIsland = false;
        PlatformIslandSpec matchedIsland = default;

        if (bypassMacro && input.PlatformIslandCount == 0)
        {
            var corridor = input.ArenaSummary.HasCorridorPatch && input.CorridorPatch.HasAnchor ? input.CorridorPatch : null;
            var floorGrid = input.ArenaSummary.HasFloorGrid && input.FloorGrid.HasData ? input.FloorGrid : null;
            var learned = input.ArenaSummary.LearnedDeathwall;
            domain = corridor is not null || floorGrid is not null || !learned.IsUnbounded
                ? new WalkableDomain(input.ArenaSummary.Arena, corridor, floorGrid, learned)
                : WalkableDomain.FromArena(input.ArenaSummary.Arena);
        }
        else
        {
            currentIslandId = TacticalTransitionPlanner.ResolveCurrentIsland(
                input,
                player.Position,
                out domain,
                out currentElevationY,
                out hasMatchedIsland,
                out matchedIsland,
                _macroWorkspace);
            if (currentIslandId != player.TraversalState.CurrentIslandId)
            {
                var updatedState = player.TraversalState;
                updatedState.CurrentIslandId = currentIslandId;
                updatedState.ElevationY = currentElevationY;
                player = player with { TraversalState = updatedState };
            }
        }

        ReadOnlySpan<BranchSafeRegion> branches = input.BranchRegions;
        var futureCount = Math.Clamp(input.FutureHazardCount, 0, TacticalInputSlot.MaxFutureHazards);
        var futureHazards = input.FutureHazards.AsSpan(0, futureCount);
        var useLayeredObjective = !input.HardConstraints.IsEmpty || input.CombatValue.IsActive;
        var effectiveHardConstraints = !input.HardConstraints.IsEmpty
            ? input.HardConstraints
            : HardConstraintBuffer.FromGoal(in input.Goal);
        var effectiveGoal = !input.HardConstraints.IsEmpty ? input.HardConstraints.PrimaryGoal : input.Goal;
        var res = _solver.SolveInternal(
            _workspace,
            in domain,
            hazards,
            in effectiveGoal,
            in effectiveHardConstraints,
            in input.CombatValue,
            useLayeredObjective,
            futureHazards,
            in input.MobilityOptions,
            in player,
            startSec,
            in input.SolverConfig,
            _clock,
            branches,
            input.ActiveBranchMask,
            input.ResolvedBranchId,
            input.GoalDeadlineSec,
            in input.LatencyBudget,
            updateHysteresis: true,
            hasResolvedBranch: input.HasResolvedBranch);

        if (cancel.IsCancellationRequested)
        {
            output.WasPreempted = true;
            output.IsValid = false;
            return;
        }

        output.HasActiveTransitionAction = false;
        output.ActiveTransitionSegment = default;

        if (!bypassMacro && input.AffordanceCount > 0)
        {
            var islandUnwalkableOrCollapsing = hasMatchedIsland
                && (!matchedIsland.IsWalkableNow
                    || !matchedIsland.IsWalkableAt(startSec + MathF.Max(input.SolverConfig.L0HorizonSafeSec, 2.0f)));
            var goalViolatesNonPlanar = !input.Goal.IsStateAndIslandSatisfied(currentIslandId, player.TraversalState.ActiveMask)
                || !input.HardConstraints.IsStateAndIslandSatisfied(currentIslandId, player.TraversalState.ActiveMask);
            var curTraversal = player.TraversalState;
            var expiringImmunity = TacticalTransitionPlanner.HasExpiringImmunityThreat(
                hazards,
                currentIslandId,
                in curTraversal,
                startSec,
                startSec + MathF.Max(input.SolverConfig.L0HorizonSafeSec, 6.0f));
            var hasForceAffordance = false;
            var affCount = Math.Clamp(input.AffordanceCount, 0, TacticalInputSlot.MaxAffordances);
            for (var i = 0; i < affCount; i++)
            {
                if (input.Affordances[i].ForceExecute && input.Affordances[i].IsValidAt(startSec))
                {
                    hasForceAffordance = true;
                    break;
                }
            }

            if (res.Tier == SolveTier.Unavoidable
                || goalViolatesNonPlanar
                || islandUnwalkableOrCollapsing
                || expiringImmunity
                || hasForceAffordance)
            {
                output.StillnessWindow = input.StillnessWindow;
                output.ForbiddenArcCount = Math.Clamp(input.ForbiddenArcCount, 0, CommittedTrajectoryPlan.MaxForbiddenArcs);
                if (output.ForbiddenArcCount > 0)
                    Array.Copy(input.ForbiddenArcs, output.ForbiddenArcs, output.ForbiddenArcCount);

                if (TacticalTransitionPlanner.TryPlan(
                    _macroWorkspace,
                    _solver,
                    _workspace,
                    input,
                    hazards,
                    in player,
                    currentIslandId,
                    currentElevationY,
                    startSec,
                    output,
                    ref cancel))
                {
                    return;
                }
            }
        }

        output.Tier = res.Tier;
        output.NeedsMove = res.NeedsMove;
        output.PlanNeedsMove = res.PlanNeedsMove;
        output.MovePermittedNow = res.MovePermittedNow;
        output.Regime = res.Regime;
        output.SlidecastStepsPlanned = res.SlidecastStepsPlanned;
        output.TimeUntilMandatoryMoveSec = res.TimeUntilMandatoryMoveSec;
        output.SlackToDeadlineSec = res.SlackToDeadlineSec;
        output.EarliestThreatSec = res.EarliestThreatSec;
        output.ArenaReturnThreatSec = res.ArenaReturnThreatSec;
        output.PathLengthYalms = res.PathLengthYalms;
        output.EstimatedTravelSec = res.EstimatedTravelSec;
        output.UrgencyTier = res.UrgencyTier;
        output.Urgency01 = res.Urgency01;
        output.RequiredMoveDistanceYalms = res.RequiredMoveDistanceYalms;
        output.PreferredSlidecastDir = res.PreferredSlidecastDir;
        output.StayedInStationAnchor = res.StayedInStationAnchor;
        output.HasStochasticPrior = res.HasStochasticPrior;
        output.StochasticMoveProb = res.StochasticMoveProb;
        output.StochasticMoveDistanceP95Yalms = res.StochasticMoveDistanceP95Yalms;
        output.StochasticMoveDemandCvarGcds = res.StochasticMoveDemandCvarGcds;
        output.StochasticStationDwellProb = res.StochasticStationDwellProb;
        output.ExpectedInstantDemandMeanGcds = res.ExpectedInstantDemandMeanGcds;
        output.StochasticWindowHorizonMs = res.StochasticWindowHorizonMs;
        output.TargetPointXZ = res.TargetPoint;
        output.NextWaypointXZ = res.NextWaypoint;
        output.HasSippWait = res.HasSippWait;
        output.WaitPointXZ = res.WaitPoint;
        output.WaitDurationSec = res.WaitDurationSec;
        output.TargetMinHazardSdf = res.TargetMinHazardSdf;
        output.EvaluatedCandidates = res.EvaluatedCandidates;
        output.ExpandedSippNodes = res.ExpandedSippNodes;
        output.NarrowGapRetries = res.NarrowGapRetries;
        output.UsedAftermathCandidate = res.UsedAftermathCandidate;
        output.Stage1CostToGoYalms = res.Stage1CostToGoYalms;
        output.SatisfiedHardConstraintCount = res.SatisfiedHardConstraintCount;
        output.TotalHardConstraintCount = res.TotalHardConstraintCount;
        output.CombatValueCost = res.CombatValueCost;
        output.PlannedMobility = res.PlannedMobility;
        output.CorridorCenterCount = _workspace.CopyCorridorCenters(output.CorridorCenters);
        output.WantSprint = res.WantSprint;
        output.WantAntiKnockback = res.WantAntiKnockback;
        output.MustInterruptCast = res.MustInterruptCast;
        output.SpecialModeFlags = TacticalSpecialModeFlags.None;
        output.StillnessWindow = input.StillnessWindow;
        output.ForbiddenArcCount = Math.Clamp(input.ForbiddenArcCount, 0, CommittedTrajectoryPlan.MaxForbiddenArcs);
        if (output.ForbiddenArcCount > 0)
            Array.Copy(input.ForbiddenArcs, output.ForbiddenArcs, output.ForbiddenArcCount);

        var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : 6.0f;
        var prevPt = player.Position;
        var curSec = startSec;
        var segCount = 0;

        if (!res.PlanNeedsMove)
        {
            output.Segments[segCount++] = new TrajectorySegment
            {
                StartXZ = prevPt,
                EndXZ = prevPt,
                ArriveAtSec = curSec,
                DepartAtSec = curSec + 0.5f,
                MoveMode = TrajectoryMoveMode.Stop,
                StageIndex = 0,
                DeadlineSec = res.EarliestThreatSec,
                SlackSec = res.SlackToDeadlineSec,
                Flags = TrajectorySegmentFlags.IsTerminalOfStage
            };
        }
        else
        {
            var stage0Flags = TrajectorySegmentFlags.None;
            if (!res.NeedsMove)
                stage0Flags |= TrajectorySegmentFlags.IsPreviewOnly;
            if (res.Tier == SolveTier.Unavoidable)
                stage0Flags |= TrajectorySegmentFlags.IsUnavoidableFallback;

            if (_workspace.WaypointCount == 0)
            {
                if (Vector2.Distance(prevPt, res.TargetPoint) > 1e-3f)
                {
                    var dt = Vector2.Distance(prevPt, res.TargetPoint) / speed;
                    var arriveSec = curSec + dt;
                    output.Segments[segCount++] = new TrajectorySegment
                    {
                        StartXZ = prevPt,
                        EndXZ = res.TargetPoint,
                        ArriveAtSec = arriveSec,
                        DepartAtSec = arriveSec,
                        MoveMode = TrajectoryMoveMode.Run,
                        StageIndex = 0,
                        RequiresSprint = res.WantSprint,
                        DeadlineSec = res.EarliestThreatSec,
                        SlackSec = res.SlackToDeadlineSec,
                        Flags = stage0Flags | TrajectorySegmentFlags.IsTerminalOfStage
                    };
                    prevPt = res.TargetPoint;
                    curSec = arriveSec;
                }
                else
                {
                    output.Segments[segCount++] = new TrajectorySegment
                    {
                        StartXZ = prevPt,
                        EndXZ = prevPt,
                        ArriveAtSec = curSec,
                        DepartAtSec = curSec + 0.5f,
                        MoveMode = TrajectoryMoveMode.Stop,
                        StageIndex = 0,
                        DeadlineSec = res.EarliestThreatSec,
                        SlackSec = res.SlackToDeadlineSec,
                        Flags = stage0Flags | TrajectorySegmentFlags.IsTerminalOfStage
                    };
                }
            }
            else
            {
                segCount = EmitWorkspaceSegments(
                    _workspace,
                    output.Segments,
                    segCount,
                    prevPt,
                    startSec,
                    speed,
                    stageIndex: 0,
                    requiresSprint: res.WantSprint,
                    deadlineSec: res.EarliestThreatSec,
                    slackSec: res.SlackToDeadlineSec,
                    baseFlags: stage0Flags,
                    maxWaypointsToEmit: CommittedTrajectoryPlan.MaxSegments,
                    out prevPt,
                    out curSec);
            }
        }

        // 确保携带离散位移计划（如 TargetAlly 以太步救命或 AnchorReturn）的短距轨迹不会因 EndSec 过短在下一帧被护栏提前过期清除。
        if (res.PlannedMobility.HasAction && segCount > 0)
        {
            var minMobilityEndSec = MathF.Max(startSec + 0.5f, res.PlannedMobility.ExecuteAtSec + 0.5f);
            if (output.Segments[segCount - 1].DepartAtSec < minMobilityEndSec)
            {
                output.Segments[segCount - 1] = output.Segments[segCount - 1] with { DepartAtSec = minMobilityEndSec };
                if (curSec < minMobilityEndSec)
                    curSec = minMobilityEndSec;
            }
        }

        // 多段链式前瞻（Stage +1 / +2）：仅在 4.8s 视野内存在后续威胁、延迟序列波、次阶段槽位或击退落点时触发。
        segCount = AppendFutureLookaheadStages(
            input,
            in domain,
            in player,
            hazards,
            startSec,
            prevPt,
            curSec,
            speed,
            output.Segments,
            segCount,
            ref cancel);

        output.SegmentCount = segCount;
        output.CommitAtSec = startSec;
        output.SolvedAtSec = input.NowSec;
        output.IsValid = segCount > 0;
    }

    private static void EmitStillnessStopPlan(TacticalInputSlot input, CommittedTrajectoryPlan output, float startSec)
    {
        var effectiveMode = input.StillnessWindow.Mode != AEAssist4.CombatRoutine.Contracts.WorldSpecialMode.None
            ? input.StillnessWindow.Mode
            : AEAssist4.CombatRoutine.Contracts.WorldSpecialMode.Pyretic;
        var suppressActions = effectiveMode == AEAssist4.CombatRoutine.Contracts.WorldSpecialMode.Pyretic;
        var flags = TacticalSpecialModeFlags.Stillness | TacticalSpecialModeFlags.HoldCasts;
        if (effectiveMode == AEAssist4.CombatRoutine.Contracts.WorldSpecialMode.Pyretic)
            flags |= TacticalSpecialModeFlags.Pyretic;
        else if (effectiveMode == AEAssist4.CombatRoutine.Contracts.WorldSpecialMode.Freezing)
            flags |= TacticalSpecialModeFlags.DeepFreeze;
        if (suppressActions)
            flags |= TacticalSpecialModeFlags.SuppressActions | TacticalSpecialModeFlags.StopAutoAttack;

        var holdPos = input.SelfPositionXZ;
        var stopUntil = MathF.Max(startSec + 0.5f, input.StillnessWindow.ScheduledEndSec + LatencyBudgetModel.StillnessReleaseFallbackSec);
        output.Tier = SolveTier.L0Stay;
        output.NeedsMove = false;
        output.PlanNeedsMove = false;
        output.MovePermittedNow = false;
        output.Regime = AEAssist4.CombatRoutine.Contracts.CasterMovementRegime.TurretHold;
        output.TimeUntilMandatoryMoveSec = float.PositiveInfinity;
        output.SlackToDeadlineSec = float.PositiveInfinity;
        output.EarliestThreatSec = float.PositiveInfinity;
        output.ArenaReturnThreatSec = null;
        output.UrgencyTier = GuideUrgencyTier.None;
        output.Urgency01 = 0f;
        output.TargetPointXZ = holdPos;
        output.NextWaypointXZ = holdPos;
        output.MustInterruptCast = input.IsCasting && suppressActions;
        output.SpecialModeFlags = flags;
        output.StillnessWindow = input.StillnessWindow;
        output.ForbiddenArcCount = Math.Clamp(input.ForbiddenArcCount, 0, CommittedTrajectoryPlan.MaxForbiddenArcs);
        if (output.ForbiddenArcCount > 0)
            Array.Copy(input.ForbiddenArcs, output.ForbiddenArcs, output.ForbiddenArcCount);
        output.Segments[0] = new TrajectorySegment
        {
            StartXZ = holdPos,
            EndXZ = holdPos,
            ArriveAtSec = startSec,
            DepartAtSec = stopUntil,
            MoveMode = TrajectoryMoveMode.Stop,
            StageIndex = 0,
            DeadlineSec = float.PositiveInfinity,
            SlackSec = float.PositiveInfinity,
            Flags = TrajectorySegmentFlags.IsTerminalOfStage
        };
        output.SegmentCount = 1;
        output.CommitAtSec = startSec;
        output.SolvedAtSec = input.NowSec;
        output.IsValid = true;
    }

    private static int EmitWorkspaceSegments(
        SolverWorkspace ws,
        TrajectorySegment[] dest,
        int segCount,
        Vector2 startPt,
        float stageOriginSec,
        float speed,
        byte stageIndex,
        bool requiresSprint,
        float deadlineSec,
        float slackSec,
        TrajectorySegmentFlags baseFlags,
        int maxWaypointsToEmit,
        out Vector2 endPt,
        out float endSec)
    {
        var prevPt = startPt;
        var curSec = stageOriginSec;
        var wpCount = Math.Min(ws.WaypointCount, maxWaypointsToEmit);
        var startSegCount = segCount;

        for (var i = 0; i < wpCount && segCount < CommittedTrajectoryPlan.MaxSegments; i++)
        {
            var wp = ws.Waypoints[i];
            var wpArrAbs = stageOriginSec + ws.WaypointArriveTimes[i];
            var wpDepAbs = stageOriginSec + ws.WaypointDepartTimes[i];
            var wpMode = ws.WaypointModes[i];
            var dist = Vector2.Distance(prevPt, wp);

            if (wpMode == TrajectoryMoveMode.Wait && dist <= 1e-3f)
            {
                var waitEnd = MathF.Max(curSec, wpDepAbs);
                dest[segCount++] = new TrajectorySegment
                {
                    StartXZ = prevPt,
                    EndXZ = prevPt,
                    ArriveAtSec = curSec,
                    DepartAtSec = waitEnd,
                    MoveMode = TrajectoryMoveMode.Wait,
                    StageIndex = stageIndex,
                    RequiresSprint = false,
                    DeadlineSec = deadlineSec,
                    SlackSec = slackSec,
                    Flags = baseFlags
                };
                curSec = waitEnd;
                continue;
            }

            var minMoveSec = dist / speed;
            var arriveSec = MathF.Max(curSec + minMoveSec, wpArrAbs);
            var departSec = MathF.Max(arriveSec, wpDepAbs);
            var hasWaitAfter = departSec > arriveSec + 0.05f;

            dest[segCount++] = new TrajectorySegment
            {
                StartXZ = prevPt,
                EndXZ = wp,
                ArriveAtSec = arriveSec,
                DepartAtSec = hasWaitAfter ? arriveSec : departSec,
                MoveMode = TrajectoryMoveMode.Run,
                StageIndex = stageIndex,
                RequiresSprint = requiresSprint,
                DeadlineSec = deadlineSec,
                SlackSec = slackSec,
                Flags = baseFlags
            };

            if (hasWaitAfter && segCount < CommittedTrajectoryPlan.MaxSegments)
            {
                dest[segCount++] = new TrajectorySegment
                {
                    StartXZ = wp,
                    EndXZ = wp,
                    ArriveAtSec = arriveSec,
                    DepartAtSec = departSec,
                    MoveMode = TrajectoryMoveMode.Wait,
                    StageIndex = stageIndex,
                    RequiresSprint = false,
                    DeadlineSec = deadlineSec,
                    SlackSec = slackSec,
                    Flags = baseFlags
                };
            }

            prevPt = wp;
            curSec = departSec;
        }

        if (segCount > startSegCount)
        {
            var lastIdx = segCount - 1;
            dest[lastIdx] = dest[lastIdx] with { Flags = dest[lastIdx].Flags | TrajectorySegmentFlags.IsTerminalOfStage };
        }

        endPt = prevPt;
        endSec = curSec;
        return segCount;
    }

    private int AppendFutureLookaheadStages(
        TacticalInputSlot input,
        in WalkableDomain domain,
        in SolverPlayerState basePlayer,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float startSec,
        Vector2 curAnchor,
        float curAnchorSec,
        float speed,
        TrajectorySegment[] dest,
        int segCount,
        ref SolveCancellationToken cancel)
    {
        var horizonEndSec = startSec + DefaultLookaheadHorizonSec;
        var totalLookaheadHazards = 0;
        var traversalState = basePlayer.TraversalState;

        for (var i = 0; i < activeHazards.Length && totalLookaheadHazards < _lookaheadHazards.Length; i++)
        {
            if (activeHazards[i].DangerWeight > 0f
                && activeHazards[i].EndSec > curAnchorSec
                && HybridAvoidanceSolver.TryFilterHazardForState(in activeHazards[i], curAnchorSec, in traversalState, out var filtered))
            {
                _lookaheadHazards[totalLookaheadHazards++] = filtered;
            }
        }

        var futureCount = Math.Clamp(input.FutureHazardCount, 0, TacticalInputSlot.MaxFutureHazards);
        for (var i = 0; i < futureCount && totalLookaheadHazards < _lookaheadHazards.Length; i++)
        {
            ref readonly var fh = ref input.FutureHazards[i];
            if (fh.DangerWeight > 0f
                && fh.EndSec > curAnchorSec
                && HybridAvoidanceSolver.TryFilterHazardForState(in fh, curAnchorSec, in traversalState, out var filtered))
            {
                _lookaheadHazards[totalLookaheadHazards++] = filtered;
            }
        }

        var slotCount = Math.Clamp(input.NextStageSlotCount, 0, TacticalInputSlot.MaxNextStageSlots);
        if (totalLookaheadHazards == 0 && slotCount == 0)
        {
            ClearFutureHysteresis(fromIndex: 0);
            return segCount;
        }

        // 若存在未免疫击退在视野内结算，先将 Stage 0 终点经击退强制位移桥接至落点，再从落点规划后续前瞻。
        var handledKbIndex = -1;
        var earliestKbSec = float.PositiveInfinity;
        for (var i = 0; i < totalLookaheadHazards; i++)
        {
            ref readonly var h = ref _lookaheadHazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage
                && h.StartSec >= startSec
                && h.StartSec <= horizonEndSec
                && h.StartSec < earliestKbSec)
            {
                earliestKbSec = h.StartSec;
                handledKbIndex = i;
            }
        }

        var previewWaypointsUsed = 0;
        if (handledKbIndex >= 0 && segCount < CommittedTrajectoryPlan.MaxSegments)
        {
            ref readonly var kb = ref _lookaheadHazards[handledKbIndex];
            var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in kb, curAnchor);
            if (!domain.Arena.IsUnbounded)
                landing = domain.Arena.ClampInside(landing, applyPlayerInset: true);
            if (Vector2.Distance(curAnchor, landing) > 0.5f)
            {
                var kbArriveSec = MathF.Max(curAnchorSec, kb.StartSec) + 0.40f;
                dest[segCount++] = new TrajectorySegment
                {
                    StartXZ = curAnchor,
                    EndXZ = landing,
                    ArriveAtSec = kbArriveSec,
                    DepartAtSec = kbArriveSec,
                    MoveMode = TrajectoryMoveMode.Knockback,
                    StageIndex = 1,
                    RequiresSprint = false,
                    DeadlineSec = kb.StartSec,
                    SlackSec = float.PositiveInfinity,
                    Flags = TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsTerminalOfStage
                };
                previewWaypointsUsed++;
                curAnchor = landing;
                curAnchorSec = kbArriveSec + 0.05f;
            }
        }

        var safetyMargin = input.SolverConfig.SafetyMarginYalms;
        var completedStages = 0;

        for (byte stageIdx = 1; stageIdx <= MaxFutureLogicalStages; stageIdx++)
        {
            if (cancel.IsCancellationRequested
                || curAnchorSec >= horizonEndSec
                || segCount >= CommittedTrajectoryPlan.MaxSegments
                || previewWaypointsUsed >= MaxFuturePreviewWaypoints)
            {
                break;
            }

            var hasNextSlot = (stageIdx - 1) < slotCount
                && input.NextStageSlotDeadlines[stageIdx - 1] > curAnchorSec
                && input.NextStageSlotDeadlines[stageIdx - 1] <= horizonEndSec
                && Vector2.Distance(curAnchor, input.NextStageSlotAnchors[stageIdx - 1]) >= MinFutureMoveDistanceYalms;

            var nextThreatSec = float.PositiveInfinity;
            for (var i = 0; i < totalLookaheadHazards; i++)
            {
                if (i == handledKbIndex)
                    continue;
                ref readonly var h = ref _lookaheadHazards[i];
                if (h.Kind == HazardKind.KnockbackPreImage || h.EndSec <= curAnchorSec || h.StartSec > horizonEndSec)
                    continue;
                if (TryFindHazardHitTime(in h, curAnchor, curAnchorSec, horizonEndSec, safetyMargin, in traversalState, out var hitSec)
                    && hitSec < nextThreatSec)
                {
                    nextThreatSec = hitSec;
                }
            }

            if (!float.IsFinite(nextThreatSec) && !hasNextSlot)
            {
                ClearFutureHysteresis(fromIndex: stageIdx - 1);
                break;
            }

            var stageGoal = hasNextSlot
                ? GoalSpec.CreatePointAnchor(input.NextStageSlotAnchors[stageIdx - 1], deadbandYalms: 0.5f, anchorWeight: 4.0f)
                : GoalSpec.None(input.SolverConfig.SoftMarginYalms);
            var stageGoalDeadline = hasNextSlot ? input.NextStageSlotDeadlines[stageIdx - 1] : float.PositiveInfinity;
            var triggerSec = float.IsFinite(nextThreatSec)
                ? (hasNextSlot ? MathF.Min(nextThreatSec, stageGoalDeadline) : nextThreatSec)
                : stageGoalDeadline;

            // 若上一阶段的危险在 triggerSec 前已经消散且当前锚点保持安全，将本前瞻阶段的起算时刻推进至其消散后，
            // 避免旧阶段尚未结束的 AoE 阻塞下一阶段的目标区（如交替左右半场或次阶段槽位）。
            var stageSolveSec = curAnchorSec;
            var latestSafeDepartSec = triggerSec - MathF.Max(0.50f, input.SolverConfig.SnapshotCushionSec + 0.05f);
            if (latestSafeDepartSec > stageSolveSec)
            {
                for (var i = 0; i < totalLookaheadHazards; i++)
                {
                    if (i == handledKbIndex)
                        continue;
                    ref readonly var h = ref _lookaheadHazards[i];
                    if (h.Kind == HazardKind.KnockbackPreImage || h.EndSec <= stageSolveSec || h.EndSec >= latestSafeDepartSec)
                        continue;
                    if (!TryFindHazardHitTime(in h, curAnchor, curAnchorSec, h.EndSec, safetyMargin, in traversalState, out _))
                        stageSolveSec = MathF.Max(stageSolveSec, MathF.Min(h.EndSec + 0.05f, latestSafeDepartSec));
                }
            }

            // 仅装入本前瞻阶段相关窗口的危险，避免再下一波（Stage +2）把当前波（Stage +1）的安全区误判覆盖。
            var stageWindowEnd = MathF.Min(horizonEndSec + 1.0f, triggerSec + 1.25f);
            var stageHazardCount = 0;
            for (var i = 0; i < totalLookaheadHazards && stageHazardCount < _stageHazards.Length; i++)
            {
                if (i == handledKbIndex)
                    continue;
                ref readonly var h = ref _lookaheadHazards[i];
                if (h.Kind == HazardKind.KnockbackPreImage || h.EndSec <= stageSolveSec || h.StartSec > stageWindowEnd)
                    continue;
                _stageHazards[stageHazardCount++] = h;
            }

            var stagePlayer = basePlayer with
            {
                Position = curAnchor,
                IsCasting = false,
                RemainingCastSec = 0f,
                SlidecastWindowActive = false
            };
            var stageCfg = input.SolverConfig with
            {
                TurretModeEnabled = false,
                ExtraSafetyClearanceYalms = 0f,
                MaxSippExpandedNodes = FutureSippMaxNodes,
                MaxNarrowGapRetries = 0,
                L0HorizonSafeSec = MathF.Max(1.0f, (triggerSec - stageSolveSec) + 0.6f),
                L0MinDwellSec = 0.8f,
                TerminalDwellSec = 0.8f
            };

            var stageSpan = _stageHazards.AsSpan(0, stageHazardCount);
            var stageRes = _solver.Solve(
                _workspace,
                in domain,
                stageSpan,
                in stageGoal,
                in stagePlayer,
                stageSolveSec,
                in stageCfg,
                computeClock: null,
                ReadOnlySpan<BranchSafeRegion>.Empty,
                activeBranchMask: 0,
                resolvedBranchId: 0,
                stageGoalDeadline,
                in input.LatencyBudget,
                updateHysteresis: false);

            if (!stageRes.PlanNeedsMove || stageRes.Tier == SolveTier.Unavoidable)
            {
                ClearFutureHysteresis(fromIndex: stageIdx - 1);
                break;
            }

            var minStageMoveDist = float.IsFinite(nextThreatSec)
                ? MinFutureHazardMoveDistanceYalms
                : MinFutureMoveDistanceYalms;

            // 对未来阶段施加更强目标迟滞（>= 1.0y 才切换），抑制虚线终点在对称点间高频抖动。
            var slotHystIdx = stageIdx - 1;
            var chosenTarget = stageRes.TargetPoint;
            var usedHysteresisPrev = false;
            if (_hasLastFutureTarget[slotHystIdx]
                && startSec >= _lastFutureTargetTimes[slotHystIdx] - 0.1f
                && (startSec - _lastFutureTargetTimes[slotHystIdx]) <= FutureTargetHysteresisWindowSec)
            {
                var prevFuture = _lastFutureTargets[slotHystIdx];
                var prevDist = Vector2.Distance(curAnchor, prevFuture);
                var newDist = Vector2.Distance(curAnchor, chosenTarget);
                var prevArriveSec = stageSolveSec + (prevDist / speed);
                if (prevDist >= minStageMoveDist
                    && newDist + FutureTargetHysteresisYalms >= prevDist
                    && stageGoal.IsSatisfiedAt(prevFuture)
                    && domain.ContainsWalkable(prevFuture, prevArriveSec)
                    && IsPointSafeAgainst(stageSpan, prevFuture, prevArriveSec, MathF.Max(prevArriveSec + 0.8f, triggerSec + 0.1f), safetyMargin, in traversalState)
                    && AnalyticRefiner.IsSegmentClear(_workspace, in domain, curAnchor, prevFuture, stageSolveSec, prevArriveSec, in stageCfg))
                {
                    chosenTarget = prevFuture;
                    usedHysteresisPrev = true;
                }
            }

            if (Vector2.Distance(curAnchor, chosenTarget) < minStageMoveDist)
            {
                ClearFutureHysteresis(fromIndex: slotHystIdx);
                break;
            }

            _hasLastFutureTarget[slotHystIdx] = true;
            _lastFutureTargets[slotHystIdx] = chosenTarget;
            _lastFutureTargetTimes[slotHystIdx] = startSec;

            var remainingWpBudget = MaxFuturePreviewWaypoints - previewWaypointsUsed;
            var beforeSegCount = segCount;
            if (usedHysteresisPrev || _workspace.WaypointCount == 0)
            {
                var moveSec = Vector2.Distance(curAnchor, chosenTarget) / speed;
                var arriveSec = stageSolveSec + moveSec;
                dest[segCount++] = new TrajectorySegment
                {
                    StartXZ = curAnchor,
                    EndXZ = chosenTarget,
                    ArriveAtSec = arriveSec,
                    DepartAtSec = arriveSec,
                    MoveMode = TrajectoryMoveMode.Run,
                    StageIndex = stageIdx,
                    RequiresSprint = stageRes.WantSprint,
                    DeadlineSec = stageRes.EarliestThreatSec,
                    SlackSec = stageRes.SlackToDeadlineSec,
                    Flags = TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsTerminalOfStage
                };
                curAnchor = chosenTarget;
                curAnchorSec = arriveSec;
            }
            else
            {
                segCount = EmitWorkspaceSegments(
                    _workspace,
                    dest,
                    segCount,
                    curAnchor,
                    stageSolveSec,
                    speed,
                    stageIndex: stageIdx,
                    requiresSprint: stageRes.WantSprint,
                    deadlineSec: stageRes.EarliestThreatSec,
                    slackSec: stageRes.SlackToDeadlineSec,
                    baseFlags: TrajectorySegmentFlags.IsFutureLookahead,
                    maxWaypointsToEmit: remainingWpBudget,
                    out curAnchor,
                    out curAnchorSec);
            }

            previewWaypointsUsed += Math.Max(1, segCount - beforeSegCount);
            completedStages++;
            // 下一次前瞻从本威胁结算后继续推进，避免重复命中同一波危险。
            curAnchorSec = MathF.Max(curAnchorSec, triggerSec + 0.15f);
        }

        if (completedStages < MaxFutureLogicalStages)
            ClearFutureHysteresis(fromIndex: completedStages);

        return segCount;
    }

    private void ClearFutureHysteresis(int fromIndex)
    {
        for (var i = fromIndex; i < MaxFutureLogicalStages; i++)
            _hasLastFutureTarget[i] = false;
    }

    private static bool TryFindHazardHitTime(
        in HazardPrimitive h,
        Vector2 point,
        float fromSec,
        float toSec,
        float safetyMargin,
        in TraversalStateSnapshot traversalState,
        out float hitSec)
    {
        hitSec = float.PositiveInfinity;
        if (!HybridAvoidanceSolver.TryFilterHazardForState(in h, fromSec, in traversalState, out var filtered))
            return false;

        var winStart = MathF.Max(fromSec, filtered.StartSec);
        var winEnd = MathF.Min(toSec, filtered.EndSec);
        if (winEnd < winStart)
            return false;

        if (filtered.IsMovingOrRotating && winEnd > winStart + 1e-4f)
        {
            var sweepSdf = HazardSweep.EvaluateMinSdf(in filtered, point, winStart, winEnd, safetyMargin, out var firstHitSec) - safetyMargin;
            if (!float.IsNaN(sweepSdf) && sweepSdf >= 0f)
                return false;
            hitSec = float.IsFinite(firstHitSec) ? firstHitSec : winStart;
            return true;
        }

        var sdf = filtered.SignedDistanceAt(point, winStart) - safetyMargin;
        if (float.IsNaN(sdf) || sdf < 0f)
        {
            hitSec = winStart;
            return true;
        }

        return false;
    }

    private static bool IsPointSafeAgainst(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 point,
        float fromSec,
        float toSec,
        float safetyMargin,
        in TraversalStateSnapshot traversalState)
    {
        for (var i = 0; i < hazards.Length; i++)
        {
            if (TryFindHazardHitTime(in hazards[i], point, fromSec, toSec, safetyMargin, in traversalState, out _))
                return false;
        }
        return true;
    }
}
