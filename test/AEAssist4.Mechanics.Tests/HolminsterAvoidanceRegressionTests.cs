using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 71 级副本水滩村（d01holminster / T837）一号首领实战日志复现回归测试：
/// 覆盖重叠长短读条联合视界、切线拉直等待运动学可行性、不可逆危险禁止原地罚站、
/// 多重叠未来十字安全象限梯度与携带离散位移短距计划保活。
/// </summary>
public sealed class HolminsterAvoidanceRegressionTests
{
    private static ArenaBounds CreateD011Arena()
    {
        var outer = ArenaBounds.CreateCircle(new Vector2(-15f, 240f), 19.5f, playerEdgeInsetYalms: 0.5f);
        ReadOnlySpan<ArenaBounds> holes =
        [
            ArenaBounds.CreateRect(new Vector2(-15f, 259.689f), 20f, 1.062f, rotationRadians: 0f, playerEdgeInsetYalms: 0f),
            ArenaBounds.CreateRect(new Vector2(-15f, 220.127f), 20f, 1.062f, rotationRadians: 0f, playerEdgeInsetYalms: 0f),
        ];
        return ArenaBounds.CreateComposite(outer, holes);
    }

    private static HazardPrimitive[] CreateFourHereticCrosses(float startSec, float endSec) =>
    [
        HazardPrimitive.CreateCross(new Vector2(-32.029f, 240.986f), 0f, 40f, 3f, startSec, endSec, id: 158221u),
        HazardPrimitive.CreateCross(new Vector2(-26.017f, 234.974f), 0f, 40f, 3f, startSec, endSec, id: 158222u),
        HazardPrimitive.CreateCross(new Vector2(-20.005f, 228.992f), 0f, 40f, 3f, startSec, endSec, id: 158223u),
        HazardPrimitive.CreateCross(new Vector2(-14.023f, 222.980f), 0f, 40f, 3f, startSec, endSec, id: 158224u),
    ];

    [Fact]
    public void OverlappingDiagonalChargeAndFourCrosses_MovesDirectlyToJointSafeQuadrantWithoutSwDetour()
    {
        // Reproduces T837 Boss 1 02:14.93: player is inside 15814 diagonal charge (Start=4.37, End=4.72)
        // AND four overlapping 15822 crosses (Start=6.06, End=6.41). Joint safe region is NE (x > -11, z > 244).
        var arena = CreateD011Arena();
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(new Vector2(-23.961f, 232.996f), 6.0f);

        var crosses = CreateFourHereticCrosses(startSec: 6.06f, endSec: 6.41f);
        var charge = HazardPrimitive.CreateRect(
            new Vector2(-28.763f, 226.245f),
            facingRadians: 0.786f,
            lengthYalms: 38.8f,
            halfWidthYalms: 4f,
            backLengthYalms: 0f,
            startSec: 4.37f,
            endSec: 4.72f,
            id: 15814u);

        ReadOnlySpan<HazardPrimitive> hazards = [crosses[0], crosses[1], crosses[2], crosses[3], charge];
        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(
            res.TargetPoint.X > -11.0f && res.TargetPoint.Y > 244.0f,
            $"Expected target in NE joint safe quadrant (x>-11, z>244), got {res.TargetPoint} (tier={res.Tier}).");

        for (var i = 0; i < hazards.Length; i++)
        {
            Assert.True(
                hazards[i].SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f,
                $"Target {res.TargetPoint} must be outside hazard {hazards[i].Id}, sdf={hazards[i].SignedDistance(res.TargetPoint):F3}.");
        }
    }

    [Fact]
    public void OverlappingBeamsAndCone_NoPingPongBackIntoConeWhenTouchingBeamEdge()
    {
        // Reproduces T837 Boss 1 00:36.45: four 15819 beams (Start=1.68, End=2.03) overlap 15815 90-deg Cone
        // (Start=4.07, End=4.42). Touching a beam edge must NOT blind the solver to the Cone.
        var arena = CreateD011Arena();
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };

        var cone = HazardPrimitive.CreateCone(
            new Vector2(-1.266f, 253.681f),
            facingRadians: -2.355f,
            radiusYalms: 40f,
            halfAngleRadians: 0.785f,
            startSec: 4.07f,
            endSec: 4.42f,
            id: 15815u);

        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateRect(new Vector2(-32.029f, 240.986f), 0.785f, 40f, 2f, 0f, 1.68f, 2.03f, id: 158191u),
            HazardPrimitive.CreateRect(new Vector2(-26.017f, 234.974f), 0.785f, 40f, 2f, 0f, 1.68f, 2.03f, id: 158192u),
            HazardPrimitive.CreateRect(new Vector2(-20.005f, 228.992f), 0.785f, 40f, 2f, 0f, 1.68f, 2.03f, id: 158193u),
            HazardPrimitive.CreateRect(new Vector2(-14.023f, 222.980f), 0.785f, 40f, 2f, 0f, 1.68f, 2.03f, id: 158194u),
            cone
        ];

        var pTouch = SolverPlayerState.Standing(new Vector2(-21.70f, 235.28f), 6.0f);
        var pClear = SolverPlayerState.Standing(new Vector2(-21.66f, 235.28f), 6.0f);

        var rTouch = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in pTouch, nowSec: 0f, in cfg);
        solver.ResetHysteresis();
        var rClear = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in pClear, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, rTouch.Tier);
        Assert.NotEqual(SolveTier.Unavoidable, rClear.Tier);
        Assert.True(rTouch.TargetPoint.Y > 236.0f, $"Touch-edge target must move north out of Cone, got {rTouch.TargetPoint}.");
        Assert.True(
            cone.SignedDistance(rTouch.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f,
            $"Touch-edge target {rTouch.TargetPoint} must not snap back inside Cone 15815.");
        Assert.True(
            cone.SignedDistance(rClear.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f,
            $"Clear-edge target {rClear.TargetPoint} must stay outside Cone 15815.");
        Assert.True(
            Vector2.Distance(rTouch.TargetPoint, rClear.TargetPoint) < 5.0f,
            $"Expected no massive ping-pong between beam edge ({rTouch.TargetPoint}) and clear ({rClear.TargetPoint}).");
    }

    [Fact]
    public void RefineCorridor_DoesNotPullTimedWaitBackToStartWhenCannotReachCandidateAfterDepart()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var startPos = new Vector2(-10f, 0f);
        var player = SolverPlayerState.Standing(startPos, 6.0f);

        // Tall vertical timed wall across x in [-1, 5] until t=2.0s; goal sits behind it at (8, 0).
        // Walking from start (-10, 0) to the wall edge takes ~1.4s, so a timed wait must NOT be pulled back to (-10, 0).
        var blocker = HazardPrimitive.CreateRect(new Vector2(2f, 0f), 0f, 16f, 3f, 16f, startSec: 0f, endSec: 2.0f, id: 9001u);
        var goal = GoalSpec.CreatePointAnchor(new Vector2(8f, 0f), deadbandYalms: 0.5f, anchorWeight: 8f);
        var res = solver.Solve(ws, in domain, [blocker], in goal, in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.False(
            res.HasSippWait && Vector2.Distance(res.WaitPoint, startPos) < 0.5f,
            $"Solver must NOT pull a timed wait back to startPos {startPos}, got waitPt={res.WaitPoint} tier={res.Tier}.");
        Assert.True(
            Vector2.Distance(res.NextWaypoint, startPos) > 0.5f,
            $"First waypoint {res.NextWaypoint} must advance from startPos {startPos} instead of freezing.");
    }

    [Fact]
    public void ImminentUnavoidableCrossCluster_DoesNotEmitWaitInPlaceAtPlayerPosition()
    {
        // Reproduces T837 Boss 1 02:20.950 (#1317): player inside 4x 15822 crosses with only 0.04s to StartSec (0.39s to EndSec).
        var arena = CreateD011Arena();
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var playerPos = new Vector2(-23.431f, 237.624f);
        var player = SolverPlayerState.Standing(playerPos, 7.8f);

        var crosses = CreateFourHereticCrosses(startSec: 0.04f, endSec: 0.39f);
        var res = solver.Solve(ws, in domain, crosses, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.Equal(SolveTier.Unavoidable, res.Tier);
        Assert.False(
            res.HasSippWait && Vector2.Distance(res.WaitPoint, playerPos) < 0.25f,
            $"Unavoidable imminent hazard must NOT emit Wait at player position {playerPos}.");
        Assert.True(
            !res.PlanNeedsMove || Vector2.Distance(res.NextWaypoint, playerPos) > 0.25f,
            $"NextWaypoint {res.NextWaypoint} must not collapse onto playerPos {playerPos}.");
    }

    [Fact]
    public void MultiWaveLookahead_FourOverlappingCrosses_ProvidesDirectionalGradientTowardSafeQuadrant()
    {
        var arena = CreateD011Arena();
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var crosses = CreateFourHereticCrosses(startSec: 4.0f, endSec: 4.35f);
        var noValue = CombatValueField.None;

        var pNearNe = SolverPlayerState.Standing(new Vector2(-14f, 243f), 6.0f);
        var pSwCorner = SolverPlayerState.Standing(new Vector2(-26f, 235f), 6.0f);
        var rNearNe = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in noValue, in pNearNe, nowSec: 0f, in cfg, futureHazards: crosses);
        solver.ResetHysteresis();
        var rSwCorner = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in noValue, in pSwCorner, nowSec: 0f, in cfg, futureHazards: crosses);

        Assert.True(rNearNe.Stage1CostToGoYalms < 16.0f, $"Expected real safe-quadrant cost < 16.0f, got {rNearNe.Stage1CostToGoYalms:F2}.");
        Assert.True(
            rNearNe.Stage1CostToGoYalms < rSwCorner.Stage1CostToGoYalms - 4.0f,
            $"Expected near-NE cost ({rNearNe.Stage1CostToGoYalms:F2}) << SW corner cost ({rSwCorner.Stage1CostToGoYalms:F2}).");
    }

    [Fact]
    public void TacticalPipelineKernel_ShortWalkWithPlannedMobility_KeepsPlanAlivePastGuardTick()
    {
        var arena = CreateD011Arena();
        var kernel = new TacticalPipelineKernel();
        var input = new TacticalInputSlot();
        var plan = new CommittedTrajectoryPlan();
        var cancelSource = new SolveCancellationSource();
        var token = cancelSource.CreateToken(cancelSource.CurrentGeneration);
        var playerPos = new Vector2(-23.431f, 237.624f);
        var safeAllyPos = new Vector2(-9.506f, 257.130f); // 23.97y away in safe NE quadrant

        input.ArenaSummary = new TacticalArenaSummary { Arena = arena };
        input.SolverConfig = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        input.NowSec = 10.0f;
        input.Epoch = 1UL;
        input.InputSampledAtMs = 10_000L;
        input.SelfPositionXZ = playerPos;
        input.ExtrapolatedSelfXZ = playerPos;
        input.MoveSpeedYalmsPerSec = 7.8f;

        var crosses = CreateFourHereticCrosses(startSec: 10.04f, endSec: 10.39f);
        for (var i = 0; i < crosses.Length; i++)
            input.Hazards[i] = crosses[i];
        input.HazardCount = crosses.Length;

        // Use Blink so the test directly exercises TacticalPipelineKernel keeping a short-walk Unavoidable
        // plan alive past the next SyncRealtimeGuard tick when rescued by a TargetAlly mobility edge.
        input.MobilityOptions.TryAdd(new MobilityEdgeOption
        {
            ActionId = 155u,
            TargetEntityId = 1073771939UL,
            FixedTargetPosXZ = safeAllyPos,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 25.0f,
            AnimationLockSec = 0.80f,
            UsageCostPenaltyYalms = 6.0f,
            CanBreakCast = false,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });

        kernel.Solve(input, plan, ref token);
        plan.Epoch = 1UL;
        plan.Generation = 1L;
        plan.InputSampledAtMs = 10_000L;

        Assert.True(plan.IsValid);
        Assert.True(plan.PlannedMobility.HasAction);
        Assert.Equal(155u, plan.PlannedMobility.ActionId);
        Assert.True(plan.EndSec >= input.NowSec + 0.45f, $"Expected plan.EndSec >= {input.NowSec + 0.45f:F2}, got {plan.EndSec:F2}.");

        var guard = new SyncRealtimeGuard();
        var guardInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 10_050L,
            NowSec = 10.05f,
            SelfPositionXZ = playerPos,
            MoveSpeedYalmsPerSec = 7.8f,
            LatencyBudget = LatencyBudgetModel.Default,
            WalkableDomain = WalkableDomain.FromArena(arena),
            Goal = GoalSpec.None(),
            SolverConfig = input.SolverConfig
        };
        var dec = guard.Evaluate(in guardInput, crosses, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.False(dec.GuardFallbackActive, $"Guard should keep short-walk mobility plan alive, got {dec.Reason}.");
    }
}
