using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 避险求解器冻结与目标坍缩回归测试：覆盖 RC-1（Unavoidable 路点写回与内核 Run 段兜底）、
/// RC-2（L1/L2 SIPP 与精修禁止在未来危险内误判安全）、RC-3（危险区内不受到达死区阻断且落点越过死区）、
/// 以及 RC-4（SyncRealtimeGuard 暴露当前活跃轨迹与当前段终点前瞻目标）。
/// </summary>
public sealed class AvoidanceSolverFreezeRegressionTests
{
    private static readonly ArenaBounds HerpekarisArena =
        ArenaBounds.CreateRect(new Vector2(-88f, -180f), halfWidthYalms: 17.5f, halfLengthYalms: 17.5f, rotationRadians: 0f, playerEdgeInsetYalms: 0.5f);

    [Fact]
    public void UnavoidableFallbackPopulatesWorkspaceWaypointsAndKernelEmitsRunSegment()
    {
        var domain = WalkableDomain.FromArena(HerpekarisArena);
        var workspace = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var config = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var playerPos = new Vector2(-76.76f, -177.57f);
        var player = SolverPlayerState.Standing(playerPos, 6.0f);

        // StartSec - SnapshotCushionSec (0.45f) <= nowSec (0f), forcing L0/L1/L2 rejection into Unavoidable.
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-77.0f, -178.0f), radiusYalms: 8.0f, startSec: 0.25f, endSec: 2.0f, id: 36466u)
        ];

        var result = solver.Solve(workspace, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.Equal(SolveTier.Unavoidable, result.Tier);
        Assert.True(result.NeedsMove);
        Assert.Equal(1, workspace.WaypointCount);
        Assert.Equal(result.TargetPoint, workspace.RefinedWaypoints[0]);
        Assert.True(
            Vector2.Distance(playerPos, result.TargetPoint) > 5.0f,
            $"Expected Unavoidable escape target well outside AoE, got dist={Vector2.Distance(playerPos, result.TargetPoint):F3}");

        // TacticalPipelineKernel must emit a Run segment toward fallbackTarget (never a Stop segment at playerPos).
        var kernel = new TacticalPipelineKernel(new StubComputeClock());
        var input = new TacticalInputSlot
        {
            Epoch = 1UL,
            Generation = 1L,
            NowSec = 0f,
            SolveOriginTimeSec = 0f,
            HasExplicitSolveOrigin = true,
            SelfPositionXZ = playerPos,
            ExtrapolatedSelfXZ = playerPos,
            MoveSpeedYalmsPerSec = 6.0f,
            Goal = GoalSpec.None(),
            SolverConfig = config,
            ArenaSummary = new TacticalArenaSummary { Arena = HerpekarisArena },
            HazardCount = 1
        };
        input.Hazards[0] = hazards[0];

        var plan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        kernel.Solve(input, plan, ref cancel);

        Assert.True(plan.IsValid);
        Assert.Equal(SolveTier.Unavoidable, plan.Tier);
        Assert.True(plan.NeedsMove);
        Assert.True(plan.SegmentCount >= 1);
        Assert.Equal(TrajectoryMoveMode.Run, plan.Segments[0].MoveMode);
        Assert.True(
            Vector2.Distance(playerPos, plan.Segments[0].EndXZ) > 5.0f,
            $"Expected Run segment ending outside AoE, got dist={Vector2.Distance(playerPos, plan.Segments[0].EndXZ):F3}");
    }

    [Fact]
    public void CoarseSippAndAnalyticRefinerNeverAcceptUnsafeCellInsideUpcomingHazard()
    {
        var domain = WalkableDomain.FromArena(HerpekarisArena);
        var workspace = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var config = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var playerPos = new Vector2(-76.94f, -177.29f);
        var player = SolverPlayerState.Standing(playerPos, 6.0f);

        // 1.00s until detonation -> StartSec - SnapshotCushionSec = 0.55s: L0 travel (~0.68s) crosses cushion,
        // forcing L1/L2 SIPP. Previously L2 accepted startCell or an unmasked ambiguous neighbor still inside the AoE.
        var hazard = HazardPrimitive.CreateCircle(new Vector2(-79.5f, -175.0f), radiusYalms: 7.0f, startSec: 1.00f, endSec: 2.50f, id: 36466u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];

        var result = solver.Solve(workspace, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(result.NeedsMove);
        Assert.True(
            Vector2.Distance(playerPos, result.TargetPoint) > 1.0f,
            $"Expected real escape target instead of dist=0 collapse, got tier={result.Tier} dist={Vector2.Distance(playerPos, result.TargetPoint):F3}");

        if (result.Tier == SolveTier.L2AnalyticRefined)
        {
            Assert.True(
                hazard.SignedDistanceAt(result.TargetPoint, 1.00f) >= config.SafetyMarginYalms - 1e-3f,
                $"L2AnalyticRefined target must be safe at detonation time, got sdf={hazard.SignedDistanceAt(result.TargetPoint, 1.00f):F3}");
        }

        // Edge case: player is 0.5y inside the AoE (previously -cellRadius < sdf < 0 left cell unmasked as SafeInterval(0, 100)).
        var edgeHazard = HazardPrimitive.CreateCircle(new Vector2(-82.5f, -180.0f), radiusYalms: 6.0f, startSec: 0.95f, endSec: 2.50f, id: 36467u);
        var edgePlayer = SolverPlayerState.Standing(new Vector2(-77.0f, -180.0f), 6.0f);
        ReadOnlySpan<HazardPrimitive> edgeHazards = [edgeHazard];

        var edgeResult = solver.Solve(workspace, in domain, edgeHazards, GoalSpec.None(), in edgePlayer, nowSec: 0f, in config);

        Assert.True(edgeResult.NeedsMove);
        Assert.True(
            edgeHazard.SignedDistanceAt(edgeResult.TargetPoint, 0.95f) >= config.SafetyMarginYalms - 1e-3f,
            $"Edge cell inside AoE must flee outside SafetyMargin, got tier={edgeResult.Tier} sdf={edgeHazard.SignedDistanceAt(edgeResult.TargetPoint, 0.95f):F3}");
    }

    [Fact]
    public void PlayerInsideSafetyMarginNearAoeEdgeStillMovesBeyondArrivalDeadband()
    {
        var domain = WalkableDomain.FromArena(HerpekarisArena);
        var workspace = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var config = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };

        // Circle AoE R = 6.0y; player stands at r = 6.03y (inside R + SafetyMargin = 6.25y, only 0.27y from legacy R + 0.30y).
        var center = new Vector2(-84.29f, -182.00f);
        var playerPos = center + new Vector2(6.03f, 0f);
        var player = SolverPlayerState.Standing(playerPos, 6.0f);

        // 1. L0 horizon scenario (reproducing t=87.777s).
        var futureHazard = HazardPrimitive.CreateCircle(center, radiusYalms: 6.0f, startSec: 4.0f, endSec: 5.0f, id: 38518u);
        ReadOnlySpan<HazardPrimitive> futureHazards = [futureHazard];
        var l0Res = solver.Solve(workspace, in domain, futureHazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(l0Res.NeedsMove);
        Assert.True(
            Vector2.Distance(playerPos, l0Res.TargetPoint) > config.ArrivalDeadbandYalms,
            $"Expected L0 escape distance > ArrivalDeadband ({config.ArrivalDeadbandYalms:F2}), got {Vector2.Distance(playerPos, l0Res.TargetPoint):F3}");
        Assert.True(
            futureHazard.SignedDistanceAt(l0Res.TargetPoint, 4.0f) >= config.SafetyMarginYalms + config.ArrivalDeadbandYalms - 1e-3f,
            $"Expected L0 target strictly past SafetyMargin + ArrivalDeadband, got sdf={futureHazard.SignedDistanceAt(l0Res.TargetPoint, 4.0f):F3}");

        // 2. Urgent cushion / Unavoidable scenario (reproducing t=91.654s).
        var urgentHazard = HazardPrimitive.CreateCircle(center, radiusYalms: 6.0f, startSec: 0.30f, endSec: 1.50f, id: 38518u);
        ReadOnlySpan<HazardPrimitive> urgentHazards = [urgentHazard];
        var urgentRes = solver.Solve(workspace, in domain, urgentHazards, GoalSpec.None(), in player, nowSec: 0f, in config);

        Assert.True(urgentRes.NeedsMove);
        Assert.True(
            Vector2.Distance(playerPos, urgentRes.TargetPoint) > config.ArrivalDeadbandYalms,
            $"Expected urgent escape distance > ArrivalDeadband ({config.ArrivalDeadbandYalms:F2}), got {Vector2.Distance(playerPos, urgentRes.TargetPoint):F3}");
        Assert.True(
            urgentHazard.SignedDistanceAt(urgentRes.TargetPoint, 0.30f) >= config.SafetyMarginYalms + config.ArrivalDeadbandYalms - 1e-3f,
            $"Expected urgent target strictly past SafetyMargin + ArrivalDeadband, got sdf={urgentHazard.SignedDistanceAt(urgentRes.TargetPoint, 0.30f):F3}");
    }

    [Fact]
    public void SyncRealtimeGuardExposesActiveSegmentEndpointAheadOfDeadband()
    {
        var guard = new SyncRealtimeGuard();
        var budget = new LatencyBudgetModel(0f, hasRttSample: true);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));

        // 1. Single-segment Run plan: at nowSec=1.045s, lerped sample.PositionXZ is (0.27, 0) — inside [0.25, 0.30] deadband.
        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            Epoch = 1UL,
            Generation = 7L,
            InputSampledAtMs = 1000L,
            SolvedAtSec = 1.0f,
            CommitAtSec = 1.0f,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            TargetPointXZ = new Vector2(4.0f, 0f),
            NextWaypointXZ = new Vector2(4.0f, 0f),
            SegmentCount = 1
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(4.0f, 0f),
            ArriveAtSec = 1.0f + (4.0f / 6.0f),
            DepartAtSec = 1.0f + (4.0f / 6.0f),
            MoveMode = TrajectoryMoveMode.Run
        };

        // Commit plan cleanly at t=1.000s, then evaluate at t=1.045s where lerped sample.PositionXZ is (0.27, 0)
        // (inside the old [0.25, 0.30] deadband stutter trap, while within MaxTrackingDeviationYalms = 0.60y).
        var commitInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1000L,
            NowSec = 1.0f,
            SelfPositionXZ = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = GoalSpec.None()
        };
        var commitDecision = guard.Evaluate(in commitInput, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, commitDecision.Reason);
        Assert.True(commitDecision.NeedsMove);
        Assert.Equal(new Vector2(4.0f, 0f), commitDecision.TargetPointXZ);

        var input = commitInput with
        {
            SampledAtMs = 1045L,
            NowSec = 1.045f
        };
        var decision = guard.Evaluate(in input, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<ForbiddenFacingArc>.Empty);

        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, decision.Reason);
        Assert.True(decision.NeedsMove);
        Assert.Equal(new Vector2(4.0f, 0f), decision.TargetPointXZ);
        Assert.True(guard.TryGetActivePlan(out var activePlan));
        Assert.Equal(7L, activePlan.Generation);

        // 2. Multi-segment Run plan: on segment 1, guard must expose segment 1's EndXZ (never segment 0's).
        var multiPlan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            Epoch = 1UL,
            Generation = 8L,
            InputSampledAtMs = 1000L,
            SolvedAtSec = 1.0f,
            CommitAtSec = 1.0f,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            TargetPointXZ = new Vector2(2.0f, 4.0f),
            NextWaypointXZ = new Vector2(2.0f, 0f),
            SegmentCount = 2
        };
        multiPlan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(2.0f, 0f),
            ArriveAtSec = 1.333f,
            DepartAtSec = 1.333f,
            MoveMode = TrajectoryMoveMode.Run
        };
        multiPlan.Segments[1] = new TrajectorySegment
        {
            StartXZ = new Vector2(2.0f, 0f),
            EndXZ = new Vector2(2.0f, 4.0f),
            ArriveAtSec = 2.0f,
            DepartAtSec = 2.0f,
            MoveMode = TrajectoryMoveMode.Run
        };

        var seg1Guard = new SyncRealtimeGuard();
        var seg1Input = input with
        {
            SampledAtMs = 1100L,
            NowSec = 1.50f,
            SelfPositionXZ = new Vector2(2.0f, 1.0f)
        };
        var seg1Decision = seg1Guard.Evaluate(in seg1Input, ReadOnlySpan<HazardPrimitive>.Empty, ReadOnlySpan<ForbiddenFacingArc>.Empty, multiPlan);

        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, seg1Decision.Reason);
        Assert.True(seg1Decision.NeedsMove);
        Assert.Equal(new Vector2(2.0f, 4.0f), seg1Decision.TargetPointXZ);
    }
}
