using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>静态危险原语连续线段最小 SDF 与统一位移耗时模型回归测试。</summary>
public sealed class HazardSegmentGeometryTests
{
    [Fact]
    public void MobilityTransitModel_MatchesShortMidAndLongSlideDashDurations()
    {
        Assert.Equal(0.08f, MobilityTransitModel.ComputeSlideDashDurationSec(1.0f), precision: 4);
        Assert.Equal(2.4f / 28.0f, MobilityTransitModel.ComputeSlideDashDurationSec(2.4f), precision: 5);
        Assert.True(MobilityTransitModel.ComputeSlideDashDurationSec(2.4f) < 0.100f);
        Assert.Equal(14.0f / 28.0f, MobilityTransitModel.ComputeSlideDashDurationSec(14.0f), precision: 5);
        Assert.Equal(0.65f, MobilityTransitModel.ComputeSlideDashDurationSec(25.0f), precision: 4);
        Assert.Equal(0.08f, MobilityTransitModel.ComputeTransitDurationSec(20.0f, isBlink: true), precision: 4);
    }

    [Fact]
    public void RectCornerGrazing_ComputesExactPenetrationAndClearance()
    {
        // Fire rect covering x in [0, 12], z in [-2, 2].
        var rect = HazardPrimitive.CreateRect(new(6f, 0f), MathF.PI * 0.5f, 6f, 2f, 6f, 0f, 5f);
        var grazeStart = new Vector2(11.77f, 2.02f);
        var grazeEnd = new Vector2(17.77f, -2.48f);
        Assert.Equal(-0.08714f, HazardSegmentGeometry.ComputeMinSignedDistance(in rect, grazeStart, grazeEnd), precision: 3);

        // Strictly outside segment passing closest to corner (12, 2): distance from (12, 2) to line x + z = 14.5 is 0.5 / sqrt(2) = 0.35355y.
        var clearDist = HazardSegmentGeometry.ComputeMinSignedDistance(in rect, new(11.5f, 3.0f), new(13.0f, 1.5f));
        Assert.Equal(0.5f / MathF.Sqrt(2f), clearDist, precision: 3);

        // Starting on raw boundary and moving strictly outward stays non-negative.
        Assert.Equal(0f, HazardSegmentGeometry.ComputeMinSignedDistance(in rect, new(12f, 0f), new(15f, 0f)), precision: 4);

        // MobilityEdgePlanner / AnalyticRefiner rejects the corner-grazing SlideDash even under survival trap,
        // while allowing a clean outward SlideDash from the same starting point.
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var trap = HazardPrimitive.CreateCircle(grazeStart, 5f, 0.3f, 2f);
        var player = SolverPlayerState.Standing(grazeStart, 6f);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var grazeDir = Vector2.Normalize(grazeEnd - grazeStart);
        var grazeOpts = MobilityOptionBuffer.Empty;
        grazeOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 34646u,
            TargetEntityId = 2UL,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            FixedTargetPosXZ = grazeEnd + (grazeDir * 0.5f),
            TargetHitboxRadiusYalms = 0.5f,
            MaxRangeYalms = 20f,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 0.8f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });
        var grazeRes = solver.Solve(ws, in domain, [rect, trap], HardConstraintBuffer.Empty,
            CombatValueField.None, in player, 0f, SolverConfig.Default, [], in grazeOpts);
        Assert.False(grazeRes.PlannedMobility.HasAction);

        solver.ResetHysteresis();
        var safeOpts = MobilityOptionBuffer.Empty;
        safeOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 34646u,
            TargetEntityId = 3UL,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            FixedTargetPosXZ = new(11.77f, 8.5f),
            TargetHitboxRadiusYalms = 0.5f,
            MaxRangeYalms = 20f,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 0.8f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });
        var safeRes = solver.Solve(ws, in domain, [rect, trap], HardConstraintBuffer.Empty,
            CombatValueField.None, in player, 0f, SolverConfig.Default, [], in safeOpts);
        Assert.True(safeRes.PlannedMobility.HasAction);
        Assert.Equal(3UL, safeRes.PlannedMobility.TargetEntityId);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1.2f)]
    public void InvertedArcChecksTheGapBetweenEndCaps(float facing)
    {
        var center = new Vector2(10f, -6f);
        var rotation = Matrix3x2.CreateRotation(-facing);
        var a = center + Vector2.Transform(new Vector2(-4f, -4f), rotation);
        var b = center + Vector2.Transform(new Vector2(2.5f, -5.3f), rotation);
        var arc = HazardPrimitive.CreateArcCapsule(center, facing, 6f, 2.8f, 2f, 9f, 15f)
            with { IsInvertedSafeZone = true };

        Assert.True(arc.SignedDistance(a) > 0.25f && arc.SignedDistance(b) > 0.25f);
        Assert.Equal(-0.18357f, HazardSegmentGeometry.ComputeMinSignedDistance(in arc, a, b), precision: 4);
        var wide = arc with { Param3 = 2.6f };
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in wide, a, b) > 0.25f);
    }

    [Fact]
    public void StaticShapes_CatchThinMidSegmentCrossingsBetweenDiscreteSamples()
    {
        // Circle, Donut, Cross, Capsule, Cone, DonutSector, Polygon, ArcCapsule.
        var circle = HazardPrimitive.CreateCircle(new(5f, 0f), 0.10f, 0f, 5f);
        Assert.Equal(-0.10f, HazardSegmentGeometry.ComputeMinSignedDistance(in circle, new(0f, 0f), new(10f, 0f)), precision: 4);

        var donut = HazardPrimitive.CreateDonut(Vector2.Zero, 4.9f, 5.1f, 0f, 5f);
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in donut, new(0f, 0f), new(10f, 0f)) < -0.09f);
        Assert.Equal(0.9f, HazardSegmentGeometry.ComputeMinSignedDistance(in donut, new(-4f, 0f), new(4f, 0f)), precision: 3);

        var cross = HazardPrimitive.CreateCross(Vector2.Zero, 0f, 8f, 0.12f, 0f, 5f);
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in cross, new(-5f, 5f), new(5f, 5f)) < -0.10f);

        var capsule = HazardPrimitive.CreateCapsule(new(5f, -5f), new(5f, 5f), 0.08f, 0f, 5f);
        Assert.Equal(-0.08f, HazardSegmentGeometry.ComputeMinSignedDistance(in capsule, new(0f, 0f), new(10f, 0f)), precision: 4);

        var cone = HazardPrimitive.CreateCone(Vector2.Zero, 0f, 10f, 0.05f, 0f, 5f);
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in cone, new(-5f, 5f), new(5f, 5f)) < -0.1f);
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in cone, new(-5f, -2f), new(5f, -2f)) > 1.9f);

        var sector = HazardPrimitive.CreateDonutSector(Vector2.Zero, 0f, 4.9f, 5.1f, 0.25f, 0f, 5f);
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in sector, new(-2f, 5f), new(2f, 5f)) < -0.05f);

        var tri = HazardPrimitive.CreatePolygon([new(5f, 0.15f), new(4.85f, -0.15f), new(5.15f, -0.15f)], 0f, 5f);
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in tri, new(0f, 0f), new(10f, 0f)) < -0.05f);

        var arc = HazardPrimitive.CreateArcCapsule(Vector2.Zero, 0f, 5f, 0.3f, 0.1f, 0f, 5f);
        Assert.True(HazardSegmentGeometry.ComputeMinSignedDistance(in arc, new(0f, 0f), new(0f, 10f)) < -0.09f);

        // Inverted safe circle: segment staying inside stays positive; chord exiting outside becomes negative.
        var safeCircle = HazardPrimitive.CreateCircle(Vector2.Zero, 5f, 0f, 5f) with { IsInvertedSafeZone = true };
        Assert.Equal(1f, HazardSegmentGeometry.ComputeMinSignedDistance(in safeCircle, new(-4f, 0f), new(4f, 0f)), precision: 4);
        Assert.Equal(-1f, HazardSegmentGeometry.ComputeMinSignedDistance(in safeCircle, new(0f, 0f), new(6f, 0f)), precision: 4);
    }
}
