using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 覆盖 NyaDraw 移植的 Omen 路径几何解析与 AutoHazardSensor 读条几何推导准确率回归测试。
/// </summary>
public sealed class AutoHazardOmenAndGeometryTests
{
    private const ulong LocalPlayerId = 1001UL;
    private const ulong Ally1Id = 1002UL;
    private const ulong BossId = 2001UL;

    [Theory]
    [InlineData("gl_fan060_1bf", 30f)]
    [InlineData("gl_fan80_o0g", 40f)]
    [InlineData("gl_fan180_1bf", 90f)]
    [InlineData("gl_fan270_1bf", 135f)]
    [InlineData("m0611_fan_60x", 30f)]
    [InlineData("c0501_fin240_01m1", 120f)]
    [InlineData("z6r3_b4_fan_d60_20_k2", 30f)]
    [InlineData("m0070_fan360_0a1", 180f)]
    [InlineData("gl_fan010_o0x1", 5f)]
    public void OmenGeometryParser_ParsesFanAngles(string omenPath, float expectedHalfDeg)
    {
        var info = OmenGeometryParser.Parse(omenPath);
        Assert.True(info.HasOmenPath);
        Assert.Equal(expectedHalfDeg * (MathF.PI / 180f), info.ConeHalfAngleRad, precision: 4);
    }

    [Theory]
    [InlineData("z5fd_fan01_o0a1")]
    [InlineData("m0532om_fan01x")]
    [InlineData("m0777fan_a_o0c")]
    public void OmenGeometryParser_IgnoresNonAngleFanSequenceNumbers(string omenPath)
    {
        var info = OmenGeometryParser.Parse(omenPath);
        Assert.True(info.HasOmenPath);
        Assert.Equal(0f, info.ConeHalfAngleRad);
    }

    [Theory]
    [InlineData("gl_sircle_1005bf", 5f / 10f)]
    [InlineData("gl_sircle_3020bf", 20f / 30f)]
    [InlineData("er_sicle_1811t", 11f / 18f)]
    [InlineData("m0611_don_1907x", 7f / 19f)]
    [InlineData("gl_circle4006_o0g", 6f / 40f)]
    [InlineData("gl_dnt_6005ar2", 5f / 60f)]
    [InlineData("gl_donut3016_o0r1", 16f / 30f)]
    [InlineData("m0820_d3010_01k1", 10f / 30f)]
    [InlineData("m0295_fire_sircle_h30m10_01i", 10f / 30f)]
    [InlineData("firedonuts_30m6m0p", 6f / 30f)]
    [InlineData("m0830_donut50_7_dark_01k1", 7f / 50f)]
    [InlineData("m0830_donut9_2_dark_01k1", 2f / 9f)]
    public void OmenGeometryParser_ParsesDonutInnerRatios(string omenPath, float expectedRatio)
    {
        var info = OmenGeometryParser.Parse(omenPath);
        Assert.True(info.HasOmenPath);
        Assert.Equal(expectedRatio, info.DonutInnerRatio, precision: 4);
    }

    [Theory]
    [InlineData("gl_sircle_1034bf")]
    [InlineData("m0347_sircle_01m1")]
    [InlineData("gl_fan270_0100af")]
    public void OmenGeometryParser_RejectsInvalidDonutRatios(string omenPath)
    {
        var info = OmenGeometryParser.Parse(omenPath);
        Assert.True(info.HasOmenPath);
        Assert.Equal(0f, info.DonutInnerRatio);
    }

    [Theory]
    [InlineData("gl_fan180_4010c", 90f, 10f / 40f)]
    [InlineData("gl_fan270_1005af", 135f, 5f / 10f)]
    [InlineData("gl_fan_o60h30m6p", 30f, 6f / 30f)]
    [InlineData("m0943_fan90_14_9_t1", 45f, 9f / 14f)]
    [InlineData("gl_fan90r_1005_x1", 45f, 5f / 10f)]
    [InlineData("m0055_fan240r_2620_e1", 120f, 20f / 26f)]
    public void OmenGeometryParser_ParsesDonutSectorPaths(string omenPath, float expectedHalfDeg, float expectedRatio)
    {
        var info = OmenGeometryParser.Parse(omenPath);
        Assert.True(info.HasOmenPath);
        Assert.Equal(expectedHalfDeg * (MathF.PI / 180f), info.ConeHalfAngleRad, precision: 4);
        Assert.Equal(expectedRatio, info.DonutInnerRatio, precision: 4);
    }

    [Theory]
    [InlineData("x6d3_b2_triangle30_p1", 15f)]
    [InlineData("x6d3_b2_triangle60_p1", 30f)]
    [InlineData("x6d3_b2_triangle90_p1", 45f)]
    public void OmenGeometryParser_ParsesTriangleAngles(string omenPath, float expectedHalfDeg)
    {
        var info = OmenGeometryParser.Parse(omenPath);
        Assert.True(info.HasOmenPath);
        Assert.Equal(expectedHalfDeg * (MathF.PI / 180f), info.ConeHalfAngleRad, precision: 4);
    }

    [Fact]
    public void OmenGeometryParser_DetectsBidirectionalRectAndHandlesEmpty()
    {
        Assert.True(OmenGeometryParser.Parse("general_x02f").IsBidirectionalRect);
        Assert.True(OmenGeometryParser.Parse("er_general_x02t").IsBidirectionalRect);
        Assert.False(OmenGeometryParser.Parse("general02xf").IsBidirectionalRect);

        var empty = OmenGeometryParser.Parse(null);
        Assert.False(empty.HasOmenPath);
        Assert.Equal(0f, empty.ConeHalfAngleRad);
        Assert.Equal(0f, empty.DonutInnerRatio);
        Assert.False(empty.IsBidirectionalRect);
    }

    [Fact]
    public void AutoHazardSensor_AddsHitboxRadiusOnlyForCastTypes3And4And5()
    {
        var data = new StubGeometryData(
            (301u, new ActionGeometryInfo(CastType: 3, EffectRange: 10, XAxisModifier: 0)),
            (401u, new ActionGeometryInfo(CastType: 4, EffectRange: 12, XAxisModifier: 6)),
            (501u, new ActionGeometryInfo(CastType: 5, EffectRange: 8, XAxisModifier: 0)),
            (201u, new ActionGeometryInfo(CastType: 2, EffectRange: 8, XAxisModifier: 0)),
            (1201u, new ActionGeometryInfo(CastType: 12, EffectRange: 12, XAxisModifier: 6)),
            (1301u, new ActionGeometryInfo(CastType: 13, EffectRange: 10, XAxisModifier: 0)));
        var sensor = new AutoHazardSensor(data);
        const float hitbox = 3.5f;

        var frame = MakeFrame(
            MakeCaster(2001UL, 301u, Vector3.Zero, hitboxRadius: hitbox),
            MakeCaster(2002UL, 401u, Vector3.Zero, hitboxRadius: hitbox),
            MakeCaster(2003UL, 501u, Vector3.Zero, hitboxRadius: hitbox),
            MakeCaster(2004UL, 201u, Vector3.Zero, hitboxRadius: hitbox),
            MakeCaster(2005UL, 1201u, Vector3.Zero, hitboxRadius: hitbox),
            MakeCaster(2006UL, 1301u, Vector3.Zero, hitboxRadius: hitbox));

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        var n = sensor.SenseHazards(in frame, dest, nowSec: 10f);

        Assert.Equal(6, n);
        Assert.Equal(13.5f, dest[0].Param1, precision: 4); // CastType 3: +hitbox
        Assert.Equal(15.5f, dest[1].Param1, precision: 4); // CastType 4: length +hitbox
        Assert.Equal(3.0f, dest[1].Param2, precision: 4);  // CastType 4: halfWidth unchanged
        Assert.Equal(11.5f, dest[2].Param1, precision: 4); // CastType 5: +hitbox
        Assert.Equal(8.0f, dest[3].Param1, precision: 4);  // CastType 2: unchanged
        Assert.Equal(12.0f, dest[4].Param1, precision: 4); // CastType 12: unchanged
        Assert.Equal(10.0f, dest[5].Param1, precision: 4); // CastType 13: unchanged
    }

    [Fact]
    public void AutoHazardSensor_HandlesCastType8WithZeroEffectRangeAndSkipsSelfTrackingCharge()
    {
        var data = new StubGeometryData(
            (801u, new ActionGeometryInfo(CastType: 8, EffectRange: 0, XAxisModifier: 6, Range: 100, TargetArea: false)),
            (802u, new ActionGeometryInfo(CastType: 8, EffectRange: 0, XAxisModifier: 6, Range: 100, TargetArea: true)));
        var sensor = new AutoHazardSensor(data);

        // 1. Charge targeting ally with EffectRange=0 and stale CastLocation: origin must be caster, end must follow ally.
        var ally = new PartyMemberSnapshot(1, Ally1Id, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = new Vector3(0f, 0f, 20f),
            IsTargetable = true
        };
        var frameAlly = MakeFrame(
            MakeCaster(BossId, 801u, new Vector3(0f, 0f, 0f), targetId: Ally1Id, castLoc: new Vector3(99f, 0f, 99f)),
            ally: ally);

        Span<HazardPrimitive> dest = new HazardPrimitive[4];
        var nAlly = sensor.SenseHazards(in frameAlly, dest, nowSec: 10f);
        Assert.Equal(1, nAlly);
        Assert.Equal(HazardKind.Rect, dest[0].Kind);
        Assert.Equal(Vector2.Zero, dest[0].Origin);
        Assert.Equal(20f, dest[0].Param1, precision: 3);
        Assert.Equal(3f, dest[0].Param2, precision: 3);
        Assert.Equal(0f, dest[0].Param3, precision: 3);
        Assert.Equal(0f, dest[0].FacingRadians, precision: 3);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, dest[0].Certainty);
        Assert.Equal(Ally1Id, dest[0].OwnerEntityId);

        // 2. Non-ground charge targeting local player (e.g. 39713 Charge): endpoint tracks player live and is unavoidable,
        //    so it must be skipped instead of emitting a self-chasing DeterministicStatic rect.
        var frameSelf = MakeFrame(
            MakeCaster(2002UL, 801u, new Vector3(0f, 0f, 0f), targetId: LocalPlayerId),
            playerPos: new Vector3(10f, 0f, 0f));
        var nSelf = sensor.SenseHazards(in frameSelf, dest, nowSec: 10f);
        Assert.Equal(0, nSelf);

        // 3. Charge without entity target: fallback to CastLocation endpoint.
        var frameLoc = MakeFrame(
            MakeCaster(2003UL, 801u, new Vector3(1f, 0f, 2f), castLoc: new Vector3(1f, 0f, 17f)));
        var nLoc = sensor.SenseHazards(in frameLoc, dest, nowSec: 10f);
        Assert.Equal(1, nLoc);
        Assert.Equal(HazardKind.Rect, dest[0].Kind);
        Assert.Equal(new Vector2(1f, 2f), dest[0].Origin);
        Assert.Equal(15f, dest[0].Param1, precision: 3);

        // 4. Ground-targeted charge (TargetArea=true) still uses fixed CastLocation even if CurrentTarget is local player.
        var frameGround = MakeFrame(
            MakeCaster(2004UL, 802u, new Vector3(0f, 0f, 0f), targetId: LocalPlayerId, castLoc: new Vector3(10f, 0f, 0f)),
            playerPos: new Vector3(10f, 0f, 0f));
        var nGround = sensor.SenseHazards(in frameGround, dest, nowSec: 10f);
        Assert.Equal(1, nGround);
        Assert.Equal(HazardKind.Rect, dest[0].Kind);
        Assert.Equal(10f, dest[0].Param1, precision: 3);
        Assert.Equal(MathF.PI * 0.5f, dest[0].FacingRadians, precision: 3);
        Assert.Equal(HazardCertainty.DeterministicStatic, dest[0].Certainty);
        Assert.Equal(2004UL, dest[0].OwnerEntityId);
    }

    [Fact]
    public void AutoHazardSensor_AllowsLargeNonCircleActionsAndFiltersLargeCircles()
    {
        var data = new StubGeometryData(
            (4001u, new ActionGeometryInfo(CastType: 4, EffectRange: 92, XAxisModifier: 6, OmenId: 2)),
            (11001u, new ActionGeometryInfo(CastType: 11, EffectRange: 100, XAxisModifier: 7, OmenId: 2)),
            (13001u, new ActionGeometryInfo(CastType: 13, EffectRange: 60, XAxisModifier: 0)),
            (10001u, new ActionGeometryInfo(CastType: 10, EffectRange: 66, XAxisModifier: 0)),
            (2001u, new ActionGeometryInfo(CastType: 2, EffectRange: 50, XAxisModifier: 0, OmenId: 1, HasOmenPath: true)),
            (5001u, new ActionGeometryInfo(CastType: 5, EffectRange: 55, XAxisModifier: 0, OmenId: 1, HasOmenPath: true)),
            (7001u, new ActionGeometryInfo(CastType: 7, EffectRange: 50, XAxisModifier: 0, TargetArea: true, OmenId: 1, HasOmenPath: true)));
        var sensor = new AutoHazardSensor(data);

        var frame = MakeFrame(
            MakeCaster(1UL, 4001u, Vector3.Zero),
            MakeCaster(2UL, 11001u, Vector3.Zero),
            MakeCaster(3UL, 13001u, Vector3.Zero),
            MakeCaster(4UL, 10001u, Vector3.Zero),
            MakeCaster(5UL, 2001u, Vector3.Zero),
            MakeCaster(6UL, 5001u, Vector3.Zero),
            MakeCaster(7UL, 7001u, Vector3.Zero));

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        var n = sensor.SenseHazards(in frame, dest, nowSec: 10f);

        Assert.Equal(4, n);
        Assert.Equal(HazardKind.Rect, dest[0].Kind);
        Assert.Equal(92f, dest[0].Param1);
        Assert.Equal(HazardKind.Cross, dest[1].Kind);
        Assert.Equal(100f, dest[1].Param1);
        Assert.Equal(HazardKind.Cone, dest[2].Kind);
        Assert.Equal(60f, dest[2].Param1);
        Assert.Equal(HazardKind.Donut, dest[3].Kind);
        Assert.Equal(66f, dest[3].Param1);
    }

    [Fact]
    public void AutoHazardSensor_UsesOmenInfoForConeDonutDonutSectorBidirectionalRectAndTriangle()
    {
        var fan180 = OmenGeometryParser.Parse("gl_fan180_1bf");
        var fanDonut = OmenGeometryParser.Parse("gl_fan180_4010c");
        var donut = OmenGeometryParser.Parse("gl_sircle_3020bf");
        var biRect = OmenGeometryParser.Parse("general_x02f");
        var tri = OmenGeometryParser.Parse("x6d3_b2_triangle90_p1");

        var data = new StubGeometryData(
            (3001u, new ActionGeometryInfo(CastType: 13, EffectRange: 20, XAxisModifier: 0, OmenId: 10,
                ConeHalfAngleRad: fan180.ConeHalfAngleRad, HasOmenPath: true)),
            (3002u, new ActionGeometryInfo(CastType: 13, EffectRange: 40, XAxisModifier: 0, OmenId: 11,
                ConeHalfAngleRad: fanDonut.ConeHalfAngleRad, DonutInnerRatio: fanDonut.DonutInnerRatio, HasOmenPath: true)),
            (3003u, new ActionGeometryInfo(CastType: 10, EffectRange: 30, XAxisModifier: 0, OmenId: 12,
                DonutInnerRatio: donut.DonutInnerRatio, HasOmenPath: true)),
            (3004u, new ActionGeometryInfo(CastType: 10, EffectRange: 40, XAxisModifier: 0, OmenId: 13,
                ConeHalfAngleRad: fanDonut.ConeHalfAngleRad, DonutInnerRatio: fanDonut.DonutInnerRatio, HasOmenPath: true)),
            (3005u, new ActionGeometryInfo(CastType: 12, EffectRange: 20, XAxisModifier: 6, OmenId: 14,
                IsBidirectionalRect: biRect.IsBidirectionalRect, HasOmenPath: true)),
            (3006u, new ActionGeometryInfo(CastType: 14, EffectRange: 20, XAxisModifier: 0, OmenId: 15,
                ConeHalfAngleRad: tri.ConeHalfAngleRad, HasOmenPath: true)));
        var sensor = new AutoHazardSensor(data);

        var frame = MakeFrame(
            MakeCaster(1UL, 3001u, Vector3.Zero, facing: 0f),
            MakeCaster(2UL, 3002u, Vector3.Zero, facing: 0f),
            MakeCaster(3UL, 3003u, Vector3.Zero, facing: 0f),
            MakeCaster(4UL, 3004u, Vector3.Zero, facing: 0f),
            MakeCaster(5UL, 3005u, Vector3.Zero, facing: 0f),
            MakeCaster(6UL, 3006u, Vector3.Zero, facing: 0f));

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        var n = sensor.SenseHazards(in frame, dest, nowSec: 10f);

        Assert.Equal(6, n);
        // 180-degree cone -> halfAngle = PI/2
        Assert.Equal(HazardKind.Cone, dest[0].Kind);
        Assert.Equal(MathF.PI * 0.5f, dest[0].Param2, precision: 4);
        // CastType 13 + fan-donut Omen -> DonutSector (outer=40, inner=10, halfAngle=PI/2)
        Assert.Equal(HazardKind.DonutSector, dest[1].Kind);
        Assert.Equal(40f, dest[1].Param1, precision: 3);
        Assert.Equal(10f, dest[1].Param2, precision: 3);
        Assert.Equal(MathF.PI * 0.5f, dest[1].Param3, precision: 4);
        // CastType 10 + donut ratio 20/30 -> inner=20
        Assert.Equal(HazardKind.Donut, dest[2].Kind);
        Assert.Equal(30f, dest[2].Param1, precision: 3);
        Assert.Equal(20f, dest[2].Param2, precision: 3);
        // CastType 10 + fan-donut Omen -> DonutSector
        Assert.Equal(HazardKind.DonutSector, dest[3].Kind);
        Assert.Equal(40f, dest[3].Param1, precision: 3);
        Assert.Equal(10f, dest[3].Param2, precision: 3);
        Assert.Equal(MathF.PI * 0.5f, dest[3].Param3, precision: 4);
        // CastType 12 + general_x02 -> bidirectional rect
        Assert.Equal(HazardKind.Rect, dest[4].Kind);
        Assert.Equal(20f, dest[4].Param1, precision: 3);
        Assert.Equal(20f, dest[4].Param3, precision: 3);
        // CastType 14 + triangle90 -> 3-vertex polygon SDF verification
        Assert.Equal(HazardKind.Polygon, dest[5].Kind);
        Assert.Equal(3, dest[5].VertexCount);
        Assert.True(dest[5].SignedDistance(new Vector2(0f, 10f)) < 0f);
        Assert.True(dest[5].SignedDistance(new Vector2(0f, -5f)) > 0f);
        Assert.True(dest[5].SignedDistance(new Vector2(12f, 5f)) > 0f);
    }

    [Fact]
    public void AutoHazardSensor_FollowsAllyOnCastType2WithCastLocation_AndPinsCasterOnDirectionalCast()
    {
        var data = new StubGeometryData(
            (210u, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: false)),
            (310u, new ActionGeometryInfo(CastType: 3, EffectRange: 15, XAxisModifier: 0, Range: 15, TargetArea: false)));
        var sensor = new AutoHazardSensor(data);

        var ally = new PartyMemberSnapshot(1, Ally1Id, JobId.Sage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = new Vector3(14f, 0f, 6f),
            IsTargetable = true
        };

        var frame = MakeFrame(
            MakeCaster(2001UL, 210u, new Vector3(0f, 0f, 0f), targetId: Ally1Id, castLoc: new Vector3(99f, 0f, 99f)),
            MakeCaster(2002UL, 310u, new Vector3(2f, 0f, 3f), targetId: Ally1Id, castLoc: new Vector3(88f, 0f, 88f), castRotation: null),
            ally: ally);

        Span<HazardPrimitive> dest = new HazardPrimitive[4];
        var n = sensor.SenseHazards(in frame, dest, nowSec: 10f);

        Assert.Equal(2, n);
        // CastType 2 follows ally even when CastLocation is populated.
        Assert.Equal(HazardKind.Circle, dest[0].Kind);
        Assert.Equal(new Vector2(14f, 6f), dest[0].Origin);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, dest[0].Certainty);
        // CastType 3 targeting ally stays rooted at caster origin and aims toward ally when CastRotation is missing.
        Assert.Equal(HazardKind.Cone, dest[1].Kind);
        Assert.Equal(new Vector2(2f, 3f), dest[1].Origin);
        Assert.Equal(MathF.Atan2(12f, 3f), dest[1].FacingRadians, precision: 4);
        Assert.Equal(HazardCertainty.DeterministicStatic, dest[1].Certainty);
    }

    [Fact]
    public void AutoHazardSensor_DefaultsConeTo180DegreesAndKeepsTriangleAt90DegreesWhenOmenAngleMissing()
    {
        var data = new StubGeometryData(
            (313u, new ActionGeometryInfo(CastType: 3, EffectRange: 20, XAxisModifier: 0)),
            (1313u, new ActionGeometryInfo(CastType: 13, EffectRange: 50, XAxisModifier: 0)),
            (1414u, new ActionGeometryInfo(CastType: 14, EffectRange: 20, XAxisModifier: 0)));
        var sensor = new AutoHazardSensor(data);

        var frame = MakeFrame(
            MakeCaster(1UL, 313u, Vector3.Zero, facing: 0f),
            MakeCaster(2UL, 1313u, Vector3.Zero, facing: 0f),
            MakeCaster(3UL, 1414u, Vector3.Zero, facing: 0f));

        Span<HazardPrimitive> dest = new HazardPrimitive[4];
        var n = sensor.SenseHazards(in frame, dest, nowSec: 10f);

        Assert.Equal(3, n);
        // Missing Omen angle on cones defaults to 180° full angle (90° half-angle = PI/2).
        Assert.Equal(HazardKind.Cone, dest[0].Kind);
        Assert.Equal(MathF.PI * 0.5f, dest[0].Param2, precision: 4);
        Assert.Equal(HazardKind.Cone, dest[1].Kind);
        Assert.Equal(MathF.PI * 0.5f, dest[1].Param2, precision: 4);
        // Missing Omen angle on CastType 14 triangle stays at 90° (non-degenerate polygon).
        Assert.Equal(HazardKind.Polygon, dest[2].Kind);
        Assert.Equal(3, dest[2].VertexCount);
        Assert.True(dest[2].SignedDistance(new Vector2(0f, 10f)) < 0f);
        Assert.True(dest[2].SignedDistance(new Vector2(0f, -5f)) > 0f);
        Assert.True(dest[2].SignedDistance(new Vector2(12f, 5f)) > 0f);
    }

    private static EntitySnapshot MakeCaster(
        ulong objectId,
        uint actionId,
        Vector3 position,
        float hitboxRadius = 0f,
        ulong? targetId = null,
        Vector3? castLoc = null,
        float facing = 0f,
        float? castRotation = 0f) =>
        new(
            ObjectId: objectId,
            DataId: 1000u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: position,
            HitboxRadiusYalms: hitboxRadius,
            FacingRadians: facing,
            IsMoving: false,
            IsCasting: true,
            CastActionId: actionId,
            CastRemainingMs: 3000L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: targetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastTargetObjectId = targetId,
            CastLocation = castLoc,
            CastRotation = castRotation,
            CastTotalMs = 3000L
        };

    private static CombatFrame MakeFrame(
        params EntitySnapshot[] entities) =>
        MakeFrame(entities, ally: null, playerPos: Vector3.Zero);

    private static CombatFrame MakeFrame(
        EntitySnapshot singleEntity,
        PartyMemberSnapshot? ally = null,
        Vector3? playerPos = null) =>
        MakeFrame([singleEntity], ally, playerPos);

    private static CombatFrame MakeFrame(
        EntitySnapshot first,
        EntitySnapshot second,
        PartyMemberSnapshot? ally = null,
        Vector3? playerPos = null) =>
        MakeFrame([first, second], ally, playerPos);

    private static CombatFrame MakeFrame(
        EntitySnapshot[] entities,
        PartyMemberSnapshot? ally,
        Vector3? playerPos) =>
        new()
        {
            Header = new CombatFrameHeader(10_000L, 0u, 1UL),
            Player = new PlayerSnapshot(
                LocalPlayerId, JobId.Samurai, 100, playerPos ?? Vector3.Zero, 0f,
                100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = entities,
            Party = ally is null ? Array.Empty<PartyMemberSnapshot>() : new[] { ally.Value }
        };

    private sealed class StubGeometryData(params (uint Id, ActionGeometryInfo Info)[] entries) : IMemApiData
    {
        private readonly Dictionary<uint, ActionGeometryInfo> _map = entries.ToDictionary(x => x.Id, x => x.Info);

        public string? GetActionName(uint actionId) => null;
        public string? GetStatusName(uint statusId) => null;
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info) =>
            _map.TryGetValue(actionId, out info);
    }
}
