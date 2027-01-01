using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 通用带圆洞组合场地（Composite）与视线遮挡（LineOfSight）多段绕行及应急切线逃生回归测试（Issue #467）。
/// </summary>
public sealed class Issue467HoleDetourRegressionTests
{
    private static readonly Vector2 ArenaCenter = new(11f, -490f);
    private static readonly Vector2 BossOrigin = new(11f, -510f);

    private static WalkableDomain CreateHoleDomain()
    {
        var outer = ArenaBounds.CreateCircle(ArenaCenter, 19.5f);
        var hole = ArenaBounds.CreateCircle(ArenaCenter, 6.5f);
        ReadOnlySpan<ArenaBounds> holes = [hole];
        return WalkableDomain.FromArena(ArenaBounds.CreateComposite(outer, holes));
    }

    private static HazardPrimitive CreateRadialLosHazard(float startSec, float endSec)
    {
        var blockers = default(LineOfSightBlockerBuffer16);
        blockers[0] = new LineOfSightBlocker(ArenaCenter, 6.5f);
        var spec = new LineOfSightShelterSpec
        {
            Id = 25702u,
            ActionId = 25702u,
            Mode = LineOfSightMode.Radial,
            OriginXZ = BossOrigin,
            MaxRangeYalms = 60f,
            FacingRad = 0f,
            HalfWidthYalms = 0f,
            StartSec = startSec,
            EndSec = endSec,
            SafeInsideHitbox = false,
            BlockersImpassable = true,
            BlockerShadowRadiusScale = 0.55f,
            Blockers = blockers,
            BlockerCount = 1
        };
        return HazardPrimitive.CreateLineOfSight(in spec);
    }

    private static bool IsSegmentWalkable(in WalkableDomain domain, Vector2 a, Vector2 b, float evalSec)
    {
        var steps = Math.Max(4, (int)MathF.Ceiling(Vector2.Distance(a, b) / 0.25f));
        var enteredWalkable = domain.ContainsWalkable(a, evalSec);
        for (var i = 1; i <= steps; i++)
        {
            var p = Vector2.Lerp(a, b, i / (float)steps);
            var walkable = domain.ContainsWalkable(p, evalSec);
            if (enteredWalkable && !walkable)
                return false;
            if (walkable)
                enteredWalkable = true;
        }
        return enteredWalkable;
    }

    [Fact]
    public void CompositeCircleHoleWithLineOfSightFindsDetourWithin256SippNodes()
    {
        var domain = CreateHoleDomain();
        var nowSec = 100f;
        var los = CreateRadialLosHazard(nowSec + 4.45f, nowSec + 4.80f);
        var start = new Vector2(20.627f, -495.416f);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { MaxSippExpandedNodes = 256 };
        var player = SolverPlayerState.Standing(start, 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards = [los];

        var result = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec, in cfg);

        Assert.Equal(SolveTier.L2AnalyticRefined, result.Tier);
        Assert.True(result.ExpandedSippNodes <= 256, $"Expanded nodes exceeded budget: {result.ExpandedSippNodes}");
        Assert.True(los.SignedDistance(result.TargetPoint) >= cfg.SafetyMarginYalms - 0.05f,
            $"Expected safe target behind hole, got {result.TargetPoint} sd={los.SignedDistance(result.TargetPoint):F2}");
        Assert.True(ws.WaypointCount >= 2, "Expected multi-segment detour around center hole.");
    }

    [Fact]
    public void EmergencyEscapeAroundCompositeCircleHoleDetoursTangentiallyInsteadOfStallingOnNorthRim()
    {
        var domain = CreateHoleDomain();
        var nowSec = 100f;
        // 极端超时场景（剩 0.6s 来不及绕完整洞）：应急逃生点也须沿圆洞切线推进，而非被直线裁剪死顶在北沿原点。
        var los = CreateRadialLosHazard(nowSec + 0.25f, nowSec + 0.60f);
        var northRim = new Vector2(16.848f, -493.804f);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { MaxSippExpandedNodes = 256 };
        var player = SolverPlayerState.Standing(northRim, 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards = [los];

        var result = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec, in cfg);

        Assert.Equal(SolveTier.Unavoidable, result.Tier);
        Assert.True(result.PlanNeedsMove, "Emergency escape should move tangentially around the hole rather than stopping on the rim.");
        Assert.True(Vector2.Distance(northRim, result.TargetPoint) > 0.5f,
            $"Expected tangential detour > 0.5y from {northRim}, got {result.TargetPoint}");
        Assert.True(IsSegmentWalkable(in domain, northRim, result.TargetPoint, nowSec + 0.60f),
            $"Detour segment {northRim} -> {result.TargetPoint} must stay walkable.");
    }
}
