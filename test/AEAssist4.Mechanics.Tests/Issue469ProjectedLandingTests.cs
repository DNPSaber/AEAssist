using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>校验场边障碍物与射线交汇时按投影实际落点判定安全性的单元测试。</summary>
public sealed class Issue469ProjectedLandingTests
{
    [Theory]
    [InlineData(7.5f, false)]
    [InlineData(6.5f, true)]
    public void DelayedBeams_UseTheNarrowPocketOnlyWhenTheLandingIsSafe(float obstacleZ, bool pocketOpen)
    {
        var outer = ArenaBounds.CreateRect(Vector2.Zero, 10f, 15f);
        var obstacle = ArenaBounds.CreateRect(new Vector2(-7.5f, obstacleZ), 2.5f, 2.5f);
        var arena = ArenaBounds.CreateComposite(outer, [obstacle]);
        var domain = WalkableDomain.FromArena(arena);
        var player = SolverPlayerState.Standing(new Vector2(-5f, 12f));
        var config = SolverConfig.Default;
        HazardPrimitive[] beams =
        [
            HazardPrimitive.CreateRect(new Vector2(15f, 12.5f), -MathF.PI / 2f, 25f, 2.5f, 0f, 5f, 5.35f, id: 1u),
            HazardPrimitive.CreateRect(new Vector2(15f, 7.5f), -MathF.PI / 2f, 20f, 2.5f, 0f, 5f, 5.35f, id: 2u),
            HazardPrimitive.CreateRect(new Vector2(15f, 2.5f), -MathF.PI / 2f, 25f, 2.5f, 0f, 5f, 5.35f, id: 3u)
        ];

        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, beams,
            GoalSpec.None(), in player, 0f, in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(result.EstimatedTravelSec < beams[0].StartSec);
        Assert.True(arena.ContainsPlayer(result.TargetPoint));
        Assert.All(beams, beam => Assert.True(beam.SignedDistance(result.TargetPoint) >= config.SafetyMarginYalms,
            $"The target {result.TargetPoint} is inside a beam at impact."));
        // 最近的空旷格中心落在箱子内部，其投影落点可能被推入上方射线。
        if (pocketOpen)
            Assert.InRange(result.TargetPoint.Y, 9.5f, 10f);
        else
            Assert.True(result.TargetPoint.Y < 0f, $"Expected a detour around the obstacle, got {result.TargetPoint}.");
    }
}
