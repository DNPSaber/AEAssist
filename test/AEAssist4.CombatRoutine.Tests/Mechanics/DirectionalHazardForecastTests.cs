using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>宿主合并同源预告时按定向几何区分不同射线，兼顾旋转对称与跨零角度。</summary>
public sealed class DirectionalHazardForecastTests
{
    [Theory]
    [InlineData(HazardKind.Cone)]
    [InlineData(HazardKind.DonutSector)]
    [InlineData(HazardKind.Rect)]
    [InlineData(HazardKind.ArcCapsule)]
    [InlineData(HazardKind.LineOfSight)]
    public void OppositeWavesSurviveExplicitAndDeferredMerge(HazardKind kind)
    {
        var first = kind switch
        {
            HazardKind.Cone => HazardPrimitive.CreateCone(Vector2.Zero, MathF.PI, 12f, 0.25f, 4f, 4.35f),
            HazardKind.DonutSector => HazardPrimitive.CreateDonutSector(Vector2.Zero, MathF.PI, 2f, 12f, 0.25f, 4f, 4.35f),
            HazardKind.Rect => HazardPrimitive.CreateRect(Vector2.Zero, MathF.PI, 12f, 1f, 0f, 4f, 4.35f),
            HazardKind.ArcCapsule => HazardPrimitive.CreateArcCapsule(Vector2.Zero, MathF.PI, 8f, 0.3f, 1f, 4f, 4.35f),
            _ => HazardPrimitive.CreateLineOfSight(new LineOfSightShelterSpec
            {
                Mode = LineOfSightMode.Rect, FacingRad = MathF.PI, MaxRangeYalms = 12f,
                HalfWidthYalms = 1f, StartSec = 4f, EndSec = 4.35f
            })
        };
        first = first with { Id = 1 };
        var opposite = first with { Id = 2, FacingRadians = 0f };
        var sameRay = first with { Id = 3, FacingRadians = -MathF.PI };
        var active = HazardPrimitive.CreateCircle(Vector2.Zero, 1f, 0f, 1f);
        var result = new HazardPrimitive[8];
        var count = TacticalPlannerRuntime.CollectFutureHazards(
            [first, opposite], [active, sameRay, opposite], 0f, result);

        Assert.Equal(2, count);
        Assert.True(MathF.Cos(result[0].FacingRadians - result[1].FacingRadians) < -0.999f);
    }

    [Fact]
    public void RotatingBeamsCompareAtACommonTimeAndPreserveOppositeSpin()
    {
        var beam = HazardPrimitive.CreateCone(Vector2.Zero, 0f, 8f, 0.25f, 4f, 5f, id: 1, angularVelocityRadPerSec: 1f);
        var same = beam.AtTime(1f) with { Id = 2 };
        var reverse = beam with { AngularVelocityRadPerSec = -1f };
        var result = new HazardPrimitive[4];
        var count = TacticalPlannerRuntime.CollectFutureHazards([beam, same, reverse], [], 0f, result);

        Assert.Equal(2, count);
        Assert.Equal(-result[0].AngularVelocityRadPerSec, result[1].AngularVelocityRadPerSec);
    }

    [Fact]
    public void EquivalentRotationsDoNotOccupyExtraSlots()
    {
        var circle = HazardPrimitive.CreateCircle(Vector2.Zero, 2f, 4f, 5f);
        var cross = HazardPrimitive.CreateCross(Vector2.Zero, 0f, 12f, 1f, 4f, 5f);
        var rect = HazardPrimitive.CreateRect(Vector2.Zero, 0f, 6f, 1f, 6f, 4f, 5f);
        var result = new HazardPrimitive[8];
        var count = TacticalPlannerRuntime.CollectFutureHazards(
            [circle, circle with { FacingRadians = 1f }, cross, cross with { FacingRadians = MathF.PI / 2f },
                cross with { FacingRadians = MathF.PI / 4f }, rect, rect with { FacingRadians = MathF.PI }],
            [], 0f, result);

        Assert.Equal(4, count);
        Assert.Equal(2, result[..count].Count(h => h.Kind == HazardKind.Cross));
    }
}
