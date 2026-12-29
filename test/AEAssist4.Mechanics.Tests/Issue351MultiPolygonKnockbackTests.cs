using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Issue #351 纯库回归测试：验证分离多外环复杂多边形场地（如荆棘环/多岛屿）上
/// 无停墙径向击退的 SDF 与投影不会因首段射线出口而误拒合法跨隙落点，并保持单轮廓与停墙行为不变。
/// </summary>
public sealed class Issue351MultiPolygonKnockbackTests
{
    private static readonly Vector2 Center = new(800f, 400f);

    // 复现朱诺老一 Prishe 金刚棘状态 B（中心岛 + 东北/西南 L 型外岛，中间存在荆棘间隙）。
    private static readonly ComplexPolygonArena ThornStateB = ComplexPolygonArena.Create(
    [
        [
            new(785f, 385f), new(805f, 385f), new(805f, 395f), new(815f, 395f),
            new(815f, 415f), new(795f, 415f), new(795f, 405f), new(785f, 405f)
        ],
        [
            new(805f, 365f), new(835f, 365f), new(835f, 405f),
            new(825f, 405f), new(825f, 375f), new(805f, 375f)
        ],
        [
            new(765f, 395f), new(775f, 395f), new(775f, 425f),
            new(795f, 425f), new(795f, 435f), new(765f, 435f)
        ]
    ]);

    [Theory]
    [InlineData(25f, 801.5f, 400.0f)]
    [InlineData(38f, 801.2f, 399.2f)]
    public void DisjointMultiPolygon_RadialKnockback_AcceptsValidGapCrossingLanding(float kbDist, float launchX, float launchZ)
    {
        var arena = ArenaBounds.CreateComplexPolygon(ThornStateB);
        var preImage = KnockbackPreImage.CreateRadial(Center, kbDist, impactSec: 122.1f);
        var prim = preImage.ToHazardPrimitive(in arena, id: 1u);

        var launch = new Vector2(launchX, launchZ);
        var dir = Vector2.Normalize(launch - Center);
        var landing = launch + (dir * kbDist);
        Assert.True(arena.SignedDistanceInside(launch, applyPlayerInset: false) > 0f);
        Assert.True(arena.SignedDistanceInside(landing, applyPlayerInset: false) > 0f);

        // 修复前 TryRaycastExit 会在中心岛边界（r=9..15y）截断并误返负值；修复后必须精确判安全。
        var sdf = prim.SignedDistance(launch);
        Assert.True(sdf > 0f, $"Expected positive SDF for valid gap-crossing radial KB ({kbDist}y), got {sdf:F2}.");

        // 落点位于空隙或场外的起跳点仍必须被判为不安全。
        var unsafeLaunch = Center + new Vector2(0f, 3f);
        Assert.True(prim.SignedDistance(unsafeLaunch) < 0f,
            "Launch point pushing straight South off the arena must still be rejected.");
    }

    [Fact]
    public void DisjointMultiPolygon_RadialKnockback_ProjectsAndSolvesToSafeOuterIslandLanding()
    {
        var arena = ArenaBounds.CreateComplexPolygon(ThornStateB);
        var preImage = KnockbackPreImage.CreateRadial(Center, 25f, impactSec: 122.1f);
        var prim = preImage.ToHazardPrimitive(in arena, id: 2u);

        // 复现日志 #351 中玩家站在中心岛偏北不安全方向时的起跳求解。
        var playerPos = new Vector2(803.7f, 394.3f);
        Span<Vector2> proj = stackalloc Vector2[4];
        var projCount = prim.EmitEscapeProjections(playerPos, margin: 0.5f, proj);
        Assert.True(projCount > 0);
        var projected = proj[0];
        var projDir = Vector2.Normalize(projected - Center);
        Assert.True(arena.SignedDistanceInside(projected, applyPlayerInset: false) >= 0f);
        Assert.True(arena.SignedDistanceInside(projected + (projDir * 25f), applyPlayerInset: false) >= 0f);

        var domain = WalkableDomain.FromArena(arena);
        var hazards = new[] { prim };
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(playerPos, 6.0f);
        var result = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 112.0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
        var resDir = Vector2.Normalize(result.TargetPoint - Center);
        var resLanding = result.TargetPoint + (resDir * 25f);
        Assert.True(arena.SignedDistanceInside(result.TargetPoint, applyPlayerInset: true) >= 0f,
            $"Solver launch {result.TargetPoint} must stay inside arena.");
        Assert.True(arena.SignedDistanceInside(resLanding, applyPlayerInset: false) >= 0f,
            $"Solver landing {resLanding} from {result.TargetPoint} must stay inside outer island.");
    }

    [Fact]
    public void SinglePolygonCircleAndRect_RadialKnockback_BehaviorUnchanged()
    {
        var circle = ArenaBounds.CreateCircle(new Vector2(100f, 100f), radiusYalms: 20f);
        var circleKb = KnockbackPreImage.CreateRadial(new Vector2(100f, 100f), 12f, impactSec: 10f)
            .ToHazardPrimitive(in circle, id: 10u);
        // 圆形场地内缩后半径 19.5，击退 12 -> 合法最大起跳半径 7.5。
        Assert.True(circleKb.SignedDistance(new Vector2(106f, 100f)) > 0f);
        Assert.True(circleKb.SignedDistance(new Vector2(110f, 100f)) < 0f);

        var rect = ArenaBounds.CreateRect(new Vector2(100f, 100f), halfWidthYalms: 20f, halfLengthYalms: 20f);
        var rectKb = KnockbackPreImage.CreateRadial(new Vector2(100f, 100f), 10f, impactSec: 10f)
            .ToHazardPrimitive(in rect, id: 11u);
        Assert.True(rectKb.SignedDistance(new Vector2(108f, 100f)) > 0f);
        Assert.True(rectKb.SignedDistance(new Vector2(112f, 100f)) < 0f);
    }

    [Fact]
    public void StopAtWall_OnDisjointMultiPolygon_KeepsWallClampPath()
    {
        var arena = ArenaBounds.CreateComplexPolygon(ThornStateB);
        var preImage = KnockbackPreImage.CreateRadial(Center, 25f, impactSec: 10f) with
        {
            StopAtWall = true
        };
        var prim = preImage.ToHazardPrimitive(in arena, id: 12u);
        // 启用停墙时继续走 ComputeEffectiveLandingPoint 路径，在中心岛边界被墙挡住而非负值。
        var sdf = prim.SignedDistance(Center + new Vector2(0f, 3f));
        Assert.True(sdf >= 0f, $"StopAtWall must clamp at wall with non-negative SDF, got {sdf:F2}.");
    }
}
