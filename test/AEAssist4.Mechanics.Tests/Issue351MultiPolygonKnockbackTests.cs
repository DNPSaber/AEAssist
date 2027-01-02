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

    [Fact]
    public void CompositeChasmArena_NeoBombarianKnockback_PreservesInsetAndSolvesNorthLaunchToP2()
    {
        Span<ArenaCutout> cutouts = stackalloc ArenaCutout[3];
        cutouts[0] = ArenaCutout.Rect(new Vector2(83.75f, 5f), 3.75f, 25f);
        cutouts[1] = ArenaCutout.Rect(new Vector2(116.25f, 5f), 3.75f, 25f);
        cutouts[2] = ArenaCutout.Rect(new Vector2(100f, 55f), 20f, 25f);
        var neoSpec = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 50f), 20f, 70f, cutouts);
        var arena = neoSpec.ToArenaBounds();
        var origin = new Vector2(100f, 100f);
        var preImage = KnockbackPreImage.CreateRadial(origin, distanceYalms: 58f, impactSec: 124.7f, canBePreventedByAntiKnockback: false);
        var prim = preImage.ToHazardPrimitive(in arena, id: 42287u);

        // 验证内缩生效未被抹零：launch (100, 84) -> landing (100, 26) 在 P2 内；
        // launch (100, 87.8) -> landing (100, 29.8) > P2 北/南缘内缩边界 29.5，必须判负。
        Assert.True(prim.SignedDistance(new Vector2(100f, 84f)) > 0f);
        Assert.True(prim.SignedDistance(new Vector2(100f, 87.8f)) < 0f);
        Assert.True(preImage.SignedDistanceToSafePreImage(new Vector2(100f, 84f), in arena) > 0f);
        Assert.True(preImage.SignedDistanceToSafePreImage(new Vector2(100f, 87.8f), in arena) < 0f);

        // 验证投影与仲裁器均返回合法 P1 北侧起跳位。
        var playerPos = new Vector2(104.063f, 99.208f);
        var projected = preImage.ProjectToSafeLaunchPoint(playerPos, in arena, safetyMarginYalms: 0.25f);
        var projLanding = preImage.ComputeLandingPoint(projected);
        Assert.True(arena.ContainsPlayer(projected));
        Assert.True(arena.ContainsPlayer(projLanding));
        Assert.InRange(projLanding.X, 88f, 112f);
        Assert.InRange(projLanding.Y, -19.5f, 29.5f);

        var arbPlan = KnockbackArbitrator.Evaluate(new KnockbackArbitrationInput
        {
            Knockback = preImage,
            PlayerPositionXZ = playerPos,
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 118.28f,
            SafetyMarginYalms = 0.25f
        }, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.True(arbPlan.PlanBFeasible);
        Assert.Equal(KnockbackLandingSafety.Safe, arbPlan.PlanBLandingSafety);

        // 验证 HybridAvoidanceSolver 求解到安全起跳位。
        var domain = WalkableDomain.FromArena(arena);
        var hazards = new[] { prim };
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(playerPos, 6.0f);
        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 118.28f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        var resLanding = preImage.ComputeLandingPoint(res.TargetPoint);
        Assert.True(res.TargetPoint.Y < 88f, $"Expected north launch inside P1, got {res.TargetPoint}");
        Assert.InRange(resLanding.X, 88f, 112f);
        Assert.InRange(resLanding.Y, -19.5f, 29.5f);

        // 验证端到端 TacticalPipelineKernel.Solve（带 2 个平台岛）。
        var kernel = new TacticalPipelineKernel(new StopwatchComputeClock());
        var input = new TacticalInputSlot();
        input.ArenaSummary = new TacticalArenaSummary { Arena = arena };
        input.PlatformIslands[0] = new PlatformIslandSpec
        {
            IslandId = 0,
            Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f),
            ElevationY = 0f,
            IsWalkableNow = true
        };
        input.PlatformIslands[1] = new PlatformIslandSpec
        {
            IslandId = 1,
            Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 5f), 12.5f, 25f),
            ElevationY = 0f,
            IsWalkableNow = true
        };
        input.PlatformIslandCount = 2;
        input.NowSec = 118.28f;
        input.SelfPositionXZ = playerPos;
        input.ExtrapolatedSelfXZ = playerPos;
        input.MoveSpeedYalmsPerSec = 6.0f;
        input.Hazards[0] = prim;
        input.HazardCount = 1;
        input.Goal = GoalSpec.None();
        input.SolverConfig = cfg;
        input.TraversalState = new TraversalStateSnapshot { CurrentIslandId = 0, ElevationY = 0f };
        var output = new CommittedTrajectoryPlan();
        var cancel = new SolveCancellationToken();
        kernel.Solve(input, output, ref cancel);
        Assert.True(output.IsValid);
        Assert.NotEqual(SolveTier.Unavoidable, output.Tier);
        var kLanding = preImage.ComputeLandingPoint(output.TargetPointXZ);
        Assert.InRange(kLanding.X, 88f, 112f);
        Assert.InRange(kLanding.Y, -19.5f, 29.5f);
    }
}
