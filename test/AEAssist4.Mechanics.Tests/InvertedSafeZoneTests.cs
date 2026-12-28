using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>验证安全区落点和随时间变化的避险路径。</summary>
public sealed class InvertedSafeZoneTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CircleProjectionRespectsTheSafeSideAndClearance(bool inverted)
    {
        var circle = HazardPrimitive.CreateCircle(Vector2.Zero, 5f, 0f, 5f) with { IsInvertedSafeZone = inverted };
        var unsafePoint = new Vector2(inverted ? 9f : 1f, 0f);
        var safePoint = new Vector2(inverted ? 1f : 9f, 0f);

        var target = circle.ProjectOutside(unsafePoint, 0.5f);

        Assert.Equal(new Vector2(inverted ? 4.5f : 5.5f, 0f), target);
        Assert.Equal(0.5f, circle.SignedDistance(target));
        Assert.Equal(safePoint, circle.ProjectOutside(safePoint, 0.5f));
    }

    [Theory]
    [InlineData(4f, 8f, 4f, 4.5f)]
    [InlineData(12f, 2f, 8.5f, 2f)]
    public void MovingCapsuleProjectsBothFlankAndEndCapInside(float x, float z, float expectedX, float expectedZ)
    {
        var zone = HazardPrimitive.CreateCapsule(Vector2.Zero, new Vector2(6f, 0f), 3f, 0f, 5f,
            linearVelocity: Vector2.UnitY) with { IsInvertedSafeZone = true };
        var capsule = zone.AtTime(2f);
        var player = new Vector2(x, z);
        Span<Vector2> candidates = stackalloc Vector2[8];

        var count = capsule.EmitEscapeProjections(player, 0.5f, candidates);

        Assert.True(count > 0);
        for (var i = 0; i < count; i++)
            Assert.True(zone.SignedDistanceAt(candidates[i], 2f) >= 0.5f);
        Assert.Equal(new Vector2(expectedX, expectedZ), capsule.ProjectOutside(player, 0.5f));
    }

    [Fact]
    public void OversizedClearanceReturnsTheDeepestAvailablePoint()
    {
        var circle = HazardPrimitive.CreateCircle(Vector2.Zero, 1f, 0f, 5f) with { IsInvertedSafeZone = true };
        var capsule = HazardPrimitive.CreateCapsule(Vector2.Zero, new Vector2(6f, 0f), 1f, 0f, 5f)
            with { IsInvertedSafeZone = true };
        var player = new Vector2(4f, 5f);

        Assert.Equal(Vector2.Zero, circle.ProjectOutside(player, 2f));
        Assert.Equal(new Vector2(4f, 0f), capsule.ProjectOutside(player, 2f));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SolverEntersAnUpcomingSafeZoneAndReleasesItAtExpiry(bool moving)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 16f));
        var player = SolverPlayerState.Standing(new Vector2(9f, 0f), 6f);
        var shape = moving
            ? HazardPrimitive.CreateCapsule(new Vector2(0f, -2f), new Vector2(0f, 2f), 5f, 10f, 12f,
                linearVelocity: new Vector2(0.25f, 0f), motionRefSec: 10f)
            : HazardPrimitive.CreateCircle(Vector2.Zero, 5f, 10f, 12f);
        var zone = shape with { IsInvertedSafeZone = true };
        var config = SolverConfig.Default;
        var goal = GoalSpec.None();

        var distant = solver.Solve(workspace, in domain, [zone], in goal, in player, 0f, in config);
        Assert.False(distant.PlanNeedsMove);

        var upcoming = solver.Solve(workspace, in domain, [zone], in goal, in player, 8f, in config);
        Assert.True(upcoming.PlanNeedsMove);
        Assert.True(zone.SignedDistanceAt(upcoming.TargetPoint, zone.StartSec) >= config.SafetyMarginYalms);

        var expired = solver.Solve(workspace, in domain, [zone], in goal, in player, zone.EndSec, in config);
        Assert.False(expired.PlanNeedsMove);
        Assert.Equal(player.Position, expired.TargetPoint);
    }

    [Fact]
    public void EscapeFitsTheOverlapBetweenAnInvertedCircleAndADonutHole()
    {
        var solver = new HybridAvoidanceSolver();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 16f));
        var player = SolverPlayerState.Standing(new Vector2(0f, 11f), 6f);
        var zone = HazardPrimitive.CreateCircle(new Vector2(-4.75f, 0f), 5.5f, 0f, 4f)
            with { IsInvertedSafeZone = true };
        var donut = HazardPrimitive.CreateDonut(new Vector2(4.75f, 0f), 5.5f, 30f, 0f, 4f);
        var config = SolverConfig.Default;

        var result = solver.Solve(new SolverWorkspace(), in domain, [zone, donut], GoalSpec.None(), in player, 0f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(zone.SignedDistance(result.TargetPoint) >= config.SafetyMarginYalms);
        Assert.True(donut.SignedDistance(result.TargetPoint) >= config.SafetyMarginYalms);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoSafePathThroughUnreachableZoneExteriorBeforeExpiry(bool moving)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 16f, 16f));
        var player = SolverPlayerState.Standing(new Vector2(12f, 0f), 6f);
        var zone = HazardPrimitive.CreateCircle(Vector2.Zero, 3f, 0f, 1f,
            linearVelocity: moving ? -Vector2.UnitX : Vector2.Zero) with { IsInvertedSafeZone = true };
        var goal = GoalSpec.CreatePointAnchor(new Vector2(40f, 0f), deadbandYalms: 1f);
        var config = SolverConfig.Default with { CoarseResolutionYalms = 1f, SafetyMarginYalms = 0.25f };

        var result = solver.Solve(workspace, in domain, [zone], in goal, in player, 0f, in config);

        Assert.True(result.ExpandedSippNodes > 0);
        Span<Vector2> corridor = stackalloc Vector2[SolverWorkspace.MaxCorridorLength];
        Assert.Equal(0, workspace.CopyCorridorCenters(corridor));
    }
}
