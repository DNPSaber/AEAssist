using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>贴墙火圈的撤离目标不能因预计到达时已结算而落回圈内。</summary>
public sealed class WallCircleEscapeRegressionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LateWallCircleEscape_HeadsOutsideWithOrWithoutPreviousTarget(bool hasPreviousTarget)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var combatValue = CombatValueField.CreateRanged(Vector2.Zero, maxRangeYalms: 25f);
        var config = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 0f,
            SnapshotCushionSec = 0.45f,
            TurretModeEnabled = true
        };
        var center = new Vector2(-17.777f, 5.203f);
        const float radius = 8f;
        const float nowSec = 20f;
        var position = new Vector2(-17.90f, 5.56f);
        const float speed = 6f;
        const float frameSec = 0.02f;
        HazardPrimitive[] hazards = [HazardPrimitive.CreateCircle(center, radius, nowSec + 0.05f, nowSec + 0.13f)];
        if (hasPreviousTarget)
            solver.ApplyExternalCommitment(true, center + new Vector2(4.5f, 7.2f), nowSec - 0.1f);

        Vector2? previousDestination = null;
        for (var frame = 0; frame < 6; frame++)
        {
            var player = SolverPlayerState.Standing(position, speed);
            var frameNowSec = nowSec + (frame * frameSec);
            var result = solver.Solve(workspace, in domain, hazards, HardConstraintBuffer.Empty, in combatValue, in player, frameNowSec, in config);

            Assert.True(result.PlanNeedsMove);
            Assert.False(result.HasSippWait);
            Assert.Equal(SolveTier.Unavoidable, result.Tier);
            Assert.True(domain.ContainsWalkable(result.NextWaypoint, frameNowSec));
            Assert.True(Vector2.Distance(result.TargetPoint, center) >= radius, $"Frame {frame}: destination {result.TargetPoint} remained inside the circle.");
            Assert.True(Vector2.Distance(result.NextWaypoint, center) >= radius, $"Frame {frame}: waypoint {result.NextWaypoint} remained inside the circle.");
            if (previousDestination is { } previous)
                Assert.InRange(Vector2.Distance(previous, result.TargetPoint), 0f, 2f);

            previousDestination = result.TargetPoint;
            var step = Vector2.Normalize(result.NextWaypoint - position) * (speed * frameSec);
            position += step;
        }
    }

    [Fact]
    public void EmergencyEscape_DoesNotReusePreviousTargetThroughNewCircle()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var config = SolverConfig.Default with { ExtraSafetyClearanceYalms = 0f };
        var position = new Vector2(-17.90f, 5.56f);
        const float nowSec = 20f;
        const float speed = 6f;
        var player = SolverPlayerState.Standing(position, speed);
        var center = new Vector2(-17.777f, 5.203f);
        var blockingCenter = position + Vector2.UnitX;
        const float blockingRadius = 0.65f;
        var previousTarget = new Vector2(-8.5f, position.Y);
        solver.ApplyExternalCommitment(true, previousTarget, nowSec - 0.1f);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(center, 8f, nowSec, nowSec + 0.13f),
            HazardPrimitive.CreateCircle(blockingCenter, blockingRadius, nowSec, nowSec + 0.13f)
        ];
        var goal = GoalSpec.None();

        var result = solver.Solve(workspace, in domain, hazards, in goal, in player, nowSec, in config);

        Assert.Equal(SolveTier.Unavoidable, result.Tier);
        Assert.True(result.PlanNeedsMove);
        Assert.NotEqual(previousTarget, result.NextWaypoint);
        var delta = result.NextWaypoint - position;
        var stepAtExpiry = Vector2.Normalize(delta) * MathF.Min(delta.Length(), speed * 0.13f);
        Assert.True(Vector2.Distance(position + stepAtExpiry, blockingCenter) >= blockingRadius);
    }

    [Fact]
    public void BlockedRadialEscape_AvoidsSecondCircleThatActivatesDuringWalk()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var config = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 0f,
            SnapshotCushionSec = 0.45f, TurretModeEnabled = true
        };
        var player = SolverPlayerState.Standing(new Vector2(-17.90f, 5.56f), 6f);
        var combatValue = CombatValueField.CreateRanged(Vector2.Zero, maxRangeYalms: 25f);
        var first = HazardPrimitive.CreateCircle(new Vector2(-17.777f, 5.203f), 8f, 20.05f, 20.13f);
        // 第二个圆在第一个圆快照时还没生效，约半秒后会覆盖斜向出口的路径。
        var second = HazardPrimitive.CreateCircle(new Vector2(-16.58f, 8.27f), 1.8f, 20.53f, 22f);
        var result = solver.Solve(workspace, in domain, [first, second], HardConstraintBuffer.Empty,
            in combatValue, in player, 20f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(first.SignedDistance(result.NextWaypoint) >= 0f);
        var delta = result.NextWaypoint - player.Position;
        var atSecondSnapshot = player.Position + Vector2.Normalize(delta) * MathF.Min(6f * 0.53f, delta.Length());
        Assert.True(second.SignedDistance(atSecondSnapshot) >= config.SafetyMarginYalms,
            $"Escape to {result.NextWaypoint} crosses the second circle at {atSecondSnapshot}.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ObsoleteInsideTarget_DoesNotOverrideAnAvailableExit(bool emergency)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var config = SolverConfig.Default with { SnapshotCushionSec = 0.45f, ExtraSafetyClearanceYalms = 0f };
        var player = SolverPlayerState.Standing(new Vector2(-17.90f, 5.56f), 6f);
        var circle = HazardPrimitive.CreateCircle(new Vector2(-17.777f, 5.203f), 8f, 20.05f, 20.13f);
        var previous = circle.Origin + new Vector2(5f, 4f);
        solver.ApplyExternalCommitment(!emergency, previous, 19.9f, emergency, previous, 19.9f);

        var result = solver.Solve(workspace, in domain, [circle], GoalSpec.None(), in player, 20f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(circle.SignedDistance(result.TargetPoint) >= 0f);
    }

    [Theory]
    [InlineData(18f, 19.99f)]
    [InlineData(35f, 36f)]
    public void CircleOutsidePlanningWindow_DoesNotForceAnExit(float start, float end)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var config = SolverConfig.Default;
        var player = SolverPlayerState.Standing(new Vector2(-17.90f, 5.56f), 6f);
        var circle = HazardPrimitive.CreateCircle(player.Position, 8f, start, end);

        var result = solver.Solve(workspace, in domain, [circle], GoalSpec.None(), in player, 20f, in config);

        Assert.False(result.PlanNeedsMove);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void MovingCircleOrUrgentSoak_PreservesReachableGoalAfterExpiry(bool moving, bool urgent)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var config = SolverConfig.Default with { SnapshotCushionSec = 0.45f, ExtraSafetyClearanceYalms = 0f };
        var player = SolverPlayerState.Standing(new Vector2(-17.90f, 5.56f), 6f);
        var circle = HazardPrimitive.CreateCircle(new Vector2(-17.777f, 5.203f), 8f, 20.05f, 20.13f,
            linearVelocity: moving ? -5f * Vector2.UnitX : Vector2.Zero, motionRefSec: 20f);
        var center = player.Position + 2f * Vector2.UnitX;
        var goal = GoalSpec.CreateSoakDisk(center, 0.6f) with { DeadlineSec = urgent ? 20.5f : float.PositiveInfinity };

        var result = solver.Solve(workspace, in domain, [circle], in goal, in player, 20f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.InRange(Vector2.Distance(result.TargetPoint, center), 0f, 0.6f);
    }

    [Theory]
    [InlineData(1f, 0.44f)]
    [InlineData(0.5f, 0f)]
    public void CircleArena_EscapeFromTheWallUsesAnIntersectionWhenTangentsAreClamped(float inset, float delay)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f, inset);
        var domain = WalkableDomain.FromArena(arena);
        var config = SolverConfig.Default with { ExtraSafetyClearanceYalms = 0f, SnapshotCushionSec = 0.45f };
        var center = new Vector2(-14.481f, 5.356f);
        var position = Vector2.Normalize(center) * (20f - inset);
        var player = SolverPlayerState.Standing(position, 6f);
        var circle = HazardPrimitive.CreateCircle(center, 8f, 20f + delay, 20.30f + delay);

        var result = solver.Solve(workspace, in domain, [circle], GoalSpec.None(), in player, 20f, in config);

        Assert.Equal(SolveTier.Unavoidable, result.Tier);
        Assert.True(result.PlanNeedsMove);
        Assert.True(domain.ContainsWalkable(result.NextWaypoint, 20f));
        Assert.True(circle.SignedDistance(result.TargetPoint) >= config.SafetyMarginYalms);
        Assert.True(circle.SignedDistance(result.NextWaypoint) >= config.SafetyMarginYalms);
    }

    [Theory]
    [InlineData(true, 0.58f)]
    [InlineData(false, 0.58f)]
    [InlineData(false, 0.53f)]
    public void CurvedWall_PrefersTheExitThatAvoidsTheNextWave(bool preview, float delay)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f, 1f));
        var config = SolverConfig.Default with { ExtraSafetyClearanceYalms = 0f, SnapshotCushionSec = 0.45f };
        var player = SolverPlayerState.Standing(new Vector2(-17.846f, 6.520f), 6f);
        var combat = CombatValueField.CreateRanged(Vector2.Zero, maxRangeYalms: 25f);
        var first = HazardPrimitive.CreateCircle(new Vector2(-14.481f, 5.356f), 8f, 20.05f, 20.13f);
        var next = HazardPrimitive.CreateCircle(new Vector2(-17.8f, 3.4f), 1.6f, 20f + delay, 22f);

        var result = solver.Solve(workspace, in domain, preview ? [first] : [first, next],
            HardConstraintBuffer.Empty, in combat, in player, 20f, in config, futureHazards: preview ? [next] : []);

        Assert.True(result.PlanNeedsMove);
        Assert.True(first.SignedDistance(result.NextWaypoint) >= config.SafetyMarginYalms);
        var direction = Vector2.Normalize(result.NextWaypoint - player.Position);
        Assert.True(next.SignedDistance(player.Position + direction * (6f * delay)) >= config.SafetyMarginYalms);
    }

    [Fact]
    public void TranslatedArena_ExitIsInsideTheInsetWhenThePlayerStartsInTheEdgeBand()
    {
        var origin = new Vector2(100f, 100f);
        var arena = ArenaBounds.CreateCircle(origin, 20f, 0.5f);
        // 该角度下直接求边界交点会因单精度舍入退回火圈内。
        const float angle = MathF.PI * 79f / 180f;
        var radial = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        VerifyEdgeBandExit(in arena, radial);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void CircularOuterBoundary_AvoidsTheHoleOnTheWayToTheExit(float blockedSide)
    {
        var origin = new Vector2(100f, 100f);
        var outer = ArenaBounds.CreateCircle(origin, 20f, 0.5f);
        var hole = ArenaBounds.CreateCircle(origin + new Vector2(18f, blockedSide * 4f), 1f);
        var arena = ArenaBounds.CreateComposite(outer, [hole]);

        var exit = VerifyEdgeBandExit(in arena, Vector2.UnitX);

        Assert.True((exit.Y - origin.Y) * blockedSide < 0f);
    }

    private static Vector2 VerifyEdgeBandExit(in ArenaBounds arena, Vector2 radial)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(arena);
        var config = SolverConfig.Default with { ExtraSafetyClearanceYalms = 0f, SnapshotCushionSec = 0.45f };
        var position = arena.Center + radial * 19.6f;
        var player = SolverPlayerState.Standing(position, 6f);
        var circle = HazardPrimitive.CreateCircle(arena.Center + radial * 15.5f, 8f, 20f, 20.3f);
        Assert.True(arena.SignedDistanceInside(position, applyPlayerInset: false) > 0f);
        Assert.False(domain.ContainsWalkable(position, 20f));

        var result = solver.Solve(workspace, in domain, [circle], GoalSpec.None(), in player, 20f, in config);

        Assert.Equal(SolveTier.Unavoidable, result.Tier);
        Assert.True(result.PlanNeedsMove);
        Assert.True(domain.ContainsWalkable(result.NextWaypoint, 20f));
        Assert.True(arena.SignedDistanceInside(result.NextWaypoint) > 0f);
        Assert.True(circle.SignedDistance(result.NextWaypoint) >= config.SafetyMarginYalms);
        Assert.True(circle.SignedDistance(result.TargetPoint) >= config.SafetyMarginYalms);
        return result.NextWaypoint;
    }

    [Fact]
    public void LateCircleWithoutWalkableExit_StillImprovesClearance()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 5f));
        var config = SolverConfig.Default;
        var player = SolverPlayerState.Standing(Vector2.UnitX, 6f);
        var center = new Vector2(2f, 0f);
        ReadOnlySpan<HazardPrimitive> hazards = [HazardPrimitive.CreateCircle(center, 10f, 0f, 0.1f)];
        var goal = GoalSpec.None();

        var result = solver.Solve(workspace, in domain, hazards, in goal, in player, 0f, in config);

        Assert.Equal(SolveTier.Unavoidable, result.Tier);
        Assert.True(result.PlanNeedsMove);
        Assert.True(domain.ContainsWalkable(result.NextWaypoint, 0f));
        Assert.True(result.TargetMinHazardSdf < 0f);
        Assert.True(Vector2.Distance(result.NextWaypoint, center) > Vector2.Distance(player.Position, center));
    }
}
