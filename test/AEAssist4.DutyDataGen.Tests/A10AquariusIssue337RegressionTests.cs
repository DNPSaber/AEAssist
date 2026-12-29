using System.Collections.Frozen;
using System.Numerics;
using System.Reflection;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// Regression tests for GitHub Issue #337 (a10aquarius, Jeuno: The First Walk, Territory 1248).
/// Compiles the real duty script via Roslyn and replays logged boss events and coordinates
/// through HybridAvoidanceSolver across all four bosses.
/// </summary>
public sealed class A10AquariusIssue337RegressionTests
{
    private const float DegToRad = MathF.PI / 180f;

    [Fact]
    public void Prishe_KnuckleSandwich_EmitsExactDonutFutureAndAvoidsOscillation()
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x4673u);
        var center = new Vector2(800f, 400f);

        m.DispatchCastStarted(
            new EncounterActor { EntityId = 201UL, DataId = 0x233Cu, PositionYalms = new(center.X, 0f, center.Y) },
            new ActorCastInfo { ActionId = 40940u, HasLocation = true, LocationXZ = center, EndSec = 32.47f },
            nowSec: 19.51f);
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 202UL, DataId = 0x233Cu, PositionYalms = new(center.X, 0f, center.Y) },
            new ActorCastInfo { ActionId = 40943u, HasLocation = true, LocationXZ = center, EndSec = 33.91f },
            nowSec: 19.51f);

        var sink = Step(m, time: 28.0f, x: 808.4f, z: 403.4f);
        Assert.Contains(40940u, sink.OwnedActionIds);
        Assert.Contains(40943u, sink.OwnedActionIds);
        Assert.Single(sink.Hazards);
        Assert.Equal(40940u, sink.Hazards[0].ActionId);
        Assert.Single(sink.FutureHazards);
        Assert.Equal(40943u, sink.FutureHazards[0].ActionId);
        Assert.Equal(18f, sink.FutureHazards[0].Param2);
        Assert.Single(sink.Goals);

        var domain = WalkableDomain.FromArena(m.CurrentBounds.ToArenaBounds());
        var res = Solve(in domain, sink.Hazards, new Vector2(808.4f, 403.4f), nowSec: 28.0f);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        var distFromCenter = Vector2.Distance(res.TargetPoint, center);
        Assert.True(distFromCenter >= 18.2f, $"Expected target outside r=18 circle, got {distFromCenter:F2}");
    }

    [Fact]
    public void Prishe_CrystallineThornsAndAuroralUppercut_FindsSafeDiagonalLandingPoint()
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x4673u);
        var center = new Vector2(800f, 400f);

        // Activate thorn state A (0x00200010u).
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00200010u, ObservedAtSec = 107.38f });
        var arenaA = m.CurrentBounds.ToArenaBounds();
        Assert.True(arenaA.SignedDistanceInside(center, applyPlayerInset: false) > 4.0f,
            "Middle polygon union must have no false internal seam wall at center (800, 400).");
        Assert.True(arenaA.SignedDistanceInside(new Vector2(830f, 420f), applyPlayerInset: false) > 3.5f);
        Assert.True(arenaA.SignedDistanceInside(new Vector2(770f, 380f), applyPlayerInset: false) > 3.5f);
        Assert.True(arenaA.SignedDistanceInside(new Vector2(830f, 380f), applyPlayerInset: false) < 0f);

        foreach (var (aid, kbDist) in new[] { (40950u, 12f), (40951u, 25f), (40952u, 38f) })
        {
            var boss = new EncounterActor { EntityId = 10UL, DataId = 0x4673u, PositionYalms = new(center.X, 0f, center.Y), IsHostile = true, IsTargetable = true, CurrentHp = 100 };
            m.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = aid, EndSec = 121.76f }, nowSec: 110.58f);
            var sink = Step(m, time: 112.0f, x: 801f, z: 401f);

            var kb = Assert.Single(sink.Kinematics);
            Assert.Equal(KinematicsKind.Knockback, kb.Kind);
            Assert.Equal(kbDist, kb.DistanceYalms);
            Assert.False(kb.ImmuneCanNegate);

            var goal = Assert.Single(sink.Goals);
            var dir = Vector2.Normalize(goal.TargetXZ - center);
            var landing = goal.TargetXZ + (dir * kbDist);
            Assert.True(arenaA.SignedDistanceInside(goal.TargetXZ, applyPlayerInset: true) > 0f,
                $"AID {aid} launch {goal.TargetXZ} must be inside thorn arena.");
            Assert.True(arenaA.SignedDistanceInside(landing, applyPlayerInset: true) > 0f,
                $"AID {aid} (kb={kbDist}) landing {landing} from launch {goal.TargetXZ} must be inside thorn arena.");

            m.DispatchStatusLose(new EncounterActor { EntityId = 1UL }, new ActorStatusEvent { StatusId = 3517u }, nowSec: 123.36f);
            var after = Step(m, time: 123.5f, x: landing.X, z: landing.Y);
            Assert.Empty(after.Kinematics);
        }

        // Restore full 35x35 square.
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00080004u, ObservedAtSec = 128.36f });
        Assert.True(m.CurrentBounds.ToArenaBounds().SignedDistanceInside(new Vector2(830f, 380f), applyPlayerInset: false) > 4f);
    }

    [Fact]
    public void Prishe_BanishStorm_SpawnsAndAdvancesOrbs()
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x4673u);

        // Rod 0x0A spawns at (815, 415) with first direction (0, 4).
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x0A, State = 0x00020001u, ObservedAtSec = 80.0f });
        var sink = Step(m, time: 86.0f, x: 815f, z: 415f);
        Assert.Contains(40947u, sink.OwnedActionIds);
        Assert.Contains(sink.Hazards, h => h.ActionId == 40947u && Vector2.Distance(h.OriginXZ, new Vector2(815f, 415f)) < 0.2f);
        Assert.NotEmpty(sink.FutureHazards);

        m.DispatchEventCast(
            new EncounterActor { EntityId = 301UL, PositionYalms = new(815f, 0f, 415f) },
            new ActorCastInfo { ActionId = 40947u },
            nowSec: 89.1f);
        var advanced = Step(m, time: 89.2f, x: 815f, z: 415f);
        Assert.Contains(advanced.Hazards, h => h.ActionId == 40947u && Vector2.Distance(h.OriginXZ, new Vector2(815f, 419f)) < 0.2f);
    }

    [Fact]
    public void Fafnir_DragonBreathAndArenaShrinkAndHurricaneWing_SolveSafely()
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x41E5u);
        var center = new Vector2(-500f, 600f);

        m.DispatchMapEffect(new MapEffectEvent { Index = 0x22, State = 0x00020001u, ObservedAtSec = 10.58f });
        Assert.Equal(30f, m.CurrentBounds.HalfWidthOrRadius);

        // Dragon Breath cast (40814) emits 16-30 donut (40815) pushing logged hit (-505.1, 616.2) inside r=16.
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 10UL, DataId = 0x41E5u, PositionYalms = new(center.X, 0f, center.Y) },
            new ActorCastInfo { ActionId = 40814u, EndSec = 42.85f },
            nowSec: 33.75f);
        var sink = Step(m, time: 43.0f, x: -505.1f, z: 616.2f);
        var breath = Assert.Single(sink.Hazards, h => h.ActionId == 40815u);
        Assert.Equal(16f, breath.Param2);
        Assert.Equal(30f, breath.Param1);

        var domain = WalkableDomain.FromArena(m.CurrentBounds.ToArenaBounds());
        var res = Solve(in domain, sink.Hazards, new Vector2(-505.1f, 616.2f), nowSec: 43.0f);
        Assert.True(Vector2.Distance(res.TargetPoint, center) <= 15.8f,
            $"DragonBreath solver target must be inside r=16, got {Vector2.Distance(res.TargetPoint, center):F2}");

        // FireVoidzone EAnim 0x00010002u shrinks arena to r=16; 0x00040008u clears donut and begins expansion.
        var vz = new EncounterActor { EntityId = 500UL, DataId = 0x1EBCCBu, PositionYalms = new(center.X, 0f, center.Y), FacingRad = 0f };
        m.DispatchActorEAnim(in vz, 0x0001, 0x0002, nowSec: 43.41f);
        Assert.Equal(16f, m.CurrentBounds.HalfWidthOrRadius);

        m.DispatchActorEAnim(in vz, 0x0004, 0x0008, nowSec: 54.47f);
        var afterClear = Step(m, time: 54.6f, x: -500f, z: 600f);
        Assert.DoesNotContain(afterClear.Hazards, h => h.ActionId == 40815u);
        Step(m, time: 67.0f, x: -500f, z: 600f);
        Assert.Equal(30f, m.CurrentBounds.HalfWidthOrRadius);

        // Hurricane Wing rings + raidwide ownership.
        Assert.Contains(40817u, sink.OwnedActionIds);
        Assert.Contains(40818u, sink.OwnedActionIds);
        Assert.Contains(41305u, sink.OwnedActionIds);

        m.DispatchCastStarted(new EncounterActor { EntityId = 601UL }, new ActorCastInfo { ActionId = 40829u, HasLocation = true, LocationXZ = center, EndSec = 134.45f }, 129.45f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 602UL }, new ActorCastInfo { ActionId = 40830u, HasLocation = true, LocationXZ = center, EndSec = 136.45f }, 129.45f);
        var hwSink = Step(m, time: 130.0f, x: -500f, z: 600f);
        Assert.Equal(40829u, Assert.Single(hwSink.Hazards, h => h.ActionId == 40829u).ActionId);
        Assert.Contains(hwSink.FutureHazards, h => h.ActionId == 40830u && h.Param2 == 9f && h.Param1 == 16f);
    }

    [Fact]
    public void ArkAngels_All5Oids_FenceClamp_RampagePersist_AndGuillotineGoesWest()
    {
        using var duty = new Duty("a10aquarius");
        foreach (var oid in new[] { 0x4681u, 0x4682u, 0x4683u, 0x4684u, 0x4685u })
        {
            var stage = duty.Stage(oid);
            Assert.NotNull(stage);
        }

        var m = duty.Stage(0x4685u);
        var center = new Vector2(865f, -820f);

        // Electric fence shrink (MapEffect 0x00, 0x00020001u).
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x00, State = 0x00020001u, ObservedAtSec = 14.22f });
        Assert.Equal(24.5f, m.CurrentBounds.HalfWidthOrRadius);
        var domain = WalkableDomain.FromArena(m.CurrentBounds.ToArenaBounds());

        // Replay logged Rampage preview casts (156.62s - 160.72s).
        m.DispatchCastStarted(new EncounterActor { EntityId = 1UL, PositionYalms = new(865.0f, 0f, -848.0f) },
            new ActorCastInfo { ActionId = 41073u, HasLocation = true, LocationXZ = new(865.0f, -792.0f), EndSec = 159.63f }, 156.62f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 2UL, PositionYalms = new(865.0f, 0f, -792.0f) },
            new ActorCastInfo { ActionId = 41073u, HasLocation = true, LocationXZ = new(840.1f, -830.2f), EndSec = 160.72f }, 157.65f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 3UL, PositionYalms = new(840.1f, 0f, -830.2f) },
            new ActorCastInfo { ActionId = 41073u, HasLocation = true, LocationXZ = new(890.9f, -809.3f), EndSec = 161.66f }, 158.67f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 4UL, PositionYalms = new(890.9f, 0f, -809.3f) },
            new ActorCastInfo { ActionId = 41073u, HasLocation = true, LocationXZ = new(854.3f, -845.9f), EndSec = 162.69f }, 159.69f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 5UL, PositionYalms = new(855.0f, 0f, -830.0f) },
            new ActorCastInfo { ActionId = 41074u, HasLocation = true, LocationXZ = new(855.0f, -830.0f), EndSec = 163.75f }, 160.72f);

        // Preview casts finished at 163.75s, yet hazards MUST persist at 165.0s!
        m.DispatchCastFinished(new EncounterActor { EntityId = 1UL }, new ActorCastInfo { ActionId = 41073u }, 159.63f);
        m.DispatchCastFinished(new EncounterActor { EntityId = 3UL }, new ActorCastInfo { ActionId = 41073u }, 161.66f);
        m.DispatchCastFinished(new EncounterActor { EntityId = 5UL }, new ActorCastInfo { ActionId = 41074u }, 163.75f);

        var rampageSink = Step(m, time: 165.0f, x: 872.7f, z: -819.8f);
        Assert.Equal(5, rampageSink.Hazards.Count);
        var rampageRes = Solve(in domain, rampageSink.Hazards, new Vector2(872.7f, -819.8f), nowSec: 165.0f);
        Assert.NotEqual(SolveTier.Unavoidable, rampageRes.Tier);
        Assert.True(Vector2.Distance(rampageRes.TargetPoint, center) <= 24.05f,
            $"Rampage target {rampageRes.TargetPoint} must stay inside electric fence (r<=24.0).");

        // Dequeue all 4 charges + final circle.
        for (var i = 0; i < 4; i++)
            m.DispatchEventCast(new EncounterActor { EntityId = 10UL }, new ActorCastInfo { ActionId = 41075u }, 165.0f + i);
        m.DispatchEventCast(new EncounterActor { EntityId = 10UL }, new ActorCastInfo { ActionId = 41077u }, 169.91f);
        Assert.Empty(Step(m, time: 170.0f, x: 865f, z: -820f).Hazards);

        // Replay logged Guillotine (41063) at (850, -820) facing East (+PI/2).
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 20UL, DataId = 0x4683u, PositionYalms = new(850f, 0f, -820f) },
            new ActorCastInfo { ActionId = 41063u, HasLocation = true, LocationXZ = new(850f, -820f), RotationRad = MathF.PI * 0.5f, EndSec = 186.54f },
            nowSec: 176.08f);

        // During cast (177.0s, plenty of time to walk behind boss): solver sends player WEST behind (850, -820) inside electric fence.
        var guilEarlySink = Step(m, time: 177.0f, x: 860.9f, z: -835.5f);
        Assert.Single(guilEarlySink.Hazards, h => h.ActionId == 41063u);
        var guilEarlyRes = Solve(in domain, guilEarlySink.Hazards, new Vector2(860.9f, -835.5f), nowSec: 177.0f);
        Assert.NotEqual(SolveTier.Unavoidable, guilEarlyRes.Tier);
        Assert.True(guilEarlyRes.TargetPoint.X < 850f, $"Guillotine target must be WEST behind boss (x<850), got {guilEarlyRes.TargetPoint}");
        Assert.True(Vector2.Distance(guilEarlyRes.TargetPoint, center) <= 24.05f,
            $"Guillotine target {guilEarlyRes.TargetPoint} must stay inside electric fence (r<=24.0).");

        // Must STILL be active at 187.5s after cast finished (until 41065).
        m.DispatchCastFinished(new EncounterActor { EntityId = 20UL }, new ActorCastInfo { ActionId = 41063u }, 186.54f);
        var guilLateSink = Step(m, time: 187.5f, x: 860.9f, z: -835.5f);
        Assert.Single(guilLateSink.Hazards, h => h.ActionId == 41063u);
        var guilLateRes = Solve(in domain, guilLateSink.Hazards, new Vector2(860.9f, -835.5f), nowSec: 187.5f);
        Assert.True(guilLateRes.TargetPoint.X < 850f || guilLateRes.TargetPoint.X < 860.9f,
            $"Late Guillotine fallback must move WEST toward behind boss, got {guilLateRes.TargetPoint}");
        Assert.True(Vector2.Distance(guilLateRes.TargetPoint, center) <= 24.05f,
            $"Late Guillotine target {guilLateRes.TargetPoint} must stay inside electric fence (r<=24.0).");

        m.DispatchEventCast(new EncounterActor { EntityId = 20UL }, new ActorCastInfo { ActionId = 41065u }, 190.53f);
        Assert.Empty(Step(m, time: 190.6f, x: 845f, z: -820f).Hazards);

        // Verify Havoc Spiral CW rotation emits 3 cones + future rotated cones.
        m.DispatchEventIcon(new EncounterActor { EntityId = 30UL }, 167u, 30UL, 59.7f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 31UL }, new ActorCastInfo { ActionId = 41070u, RotationRad = 0f, EndSec = 65.2f }, 59.72f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 32UL }, new ActorCastInfo { ActionId = 41070u, RotationRad = 2.094f, EndSec = 65.2f }, 59.72f);
        m.DispatchCastStarted(new EncounterActor { EntityId = 33UL }, new ActorCastInfo { ActionId = 41070u, RotationRad = -2.094f, EndSec = 65.2f }, 59.72f);
        var spiralSink = Step(m, time: 62.0f, x: 865f, z: -810f);
        Assert.Equal(3, spiralSink.Hazards.Count(h => h.ActionId == 41071u));
        Assert.Equal(3, spiralSink.FutureHazards.Count(h => h.ActionId == 41071u));
    }

    [Fact]
    public void ShadowLord_GigaSlash_Implosion_CthonicFury_UmbraWave_SolveSafely()
    {
        using var duty = new Duty("a10aquarius");
        var m = duty.Stage(0x4657u);
        var center = new Vector2(150f, 800f);

        // GigaSlash L->R (40766) pre-emits slash 1 active + slash 2 future + near-center pre-position goal.
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 10UL, DataId = 0x4657u, PositionYalms = new(150.1f, 0f, 802.8f) },
            new ActorCastInfo { ActionId = 40766u, HasLocation = true, LocationXZ = new(150.1f, 802.8f), RotationRad = -3.11f, EndSec = 21.0f },
            nowSec: 9.30f);

        // Concurrent Implosion Large (40776) must be queued in FutureHazards while GigaSlash is pending.
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 11UL, DataId = 0x233Cu, PositionYalms = new(center.X, 0f, center.Y) },
            new ActorCastInfo { ActionId = 40776u, HasLocation = true, LocationXZ = center, RotationRad = MathF.PI, EndSec = 26.0f },
            nowSec: 18.0f);

        var gigaSink = Step(m, time: 18.5f, x: 148.8f, z: 805.5f);
        Assert.Single(gigaSink.Hazards, h => h.ActionId == 40768u);
        Assert.Contains(gigaSink.FutureHazards, h => h.ActionId == 40769u && MathF.Abs(h.Param2 - (135f * DegToRad)) < 0.01f);
        Assert.Contains(gigaSink.FutureHazards, h => h.ActionId == 40776u && h.Param1 == 90f);
        var prePos = Assert.Single(gigaSink.Goals);
        Assert.True(Vector2.Distance(prePos.TargetXZ, new Vector2(150.1f, 802.8f)) <= 3.5f,
            $"Expected near-boss pre-position goal, got {prePos.TargetXZ}");

        // Finish both GigaSlash cleaves -> Implosion Large (90f 90 deg) becomes active and pushes (154.9, 779.8) South (z > 800).
        m.DispatchCastFinished(new EncounterActor { EntityId = 10UL }, new ActorCastInfo { ActionId = 40768u }, 21.30f);
        m.DispatchCastFinished(new EncounterActor { EntityId = 10UL }, new ActorCastInfo { ActionId = 40769u }, 23.34f);

        var impSink = Step(m, time: 24.0f, x: 154.9f, z: 779.8f);
        var imp = Assert.Single(impSink.Hazards, h => h.ActionId == 40776u);
        Assert.Equal(90f, imp.Param1);
        var arena = WalkableDomain.FromArena(m.CurrentBounds.ToArenaBounds());
        var impRes = Solve(in arena, impSink.Hazards, new Vector2(154.9f, 779.8f), nowSec: 24.0f);
        Assert.True(impRes.TargetPoint.Y > 800f, $"Implosion facing North must push player South (z>800), got {impRes.TargetPoint}");
        m.DispatchCastFinished(new EncounterActor { EntityId = 11UL }, new ActorCastInfo { ActionId = 40776u }, 26.0f);

        // UmbraSmash (40797) spawns two sideways UmbraWaves at (150, 770).
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 12UL, PositionYalms = new(150f, 0f, 800f) },
            new ActorCastInfo { ActionId = 40797u, RotationRad = MathF.PI, EndSec = 34.37f },
            nowSec: 29.95f);
        var umbraSink = Step(m, time: 33.5f, x: 150f, z: 800f);
        Assert.Contains(umbraSink.Hazards, h => h.ActionId == 40797u);
        Assert.Equal(2, umbraSink.Hazards.Count(h => h.ActionId == 40801u));

        // Cthonic Fury 4-island + 4-bridge arena has zero false internal seams and open center hole.
        m.DispatchCastFinished(new EncounterActor { EntityId = 10UL }, new ActorCastInfo { ActionId = 40778u }, 89.38f);
        var cf = m.CurrentBounds.ToArenaBounds();
        Assert.True(cf.SignedDistanceInside(new Vector2(166.251f, 800f), applyPlayerInset: false) > 7.5f);
        Assert.True(cf.SignedDistanceInside(new Vector2(133.788f, 800f), applyPlayerInset: false) > 7.5f);
        Assert.True(cf.SignedDistanceInside(new Vector2(150f, 816.227f), applyPlayerInset: false) > 7.5f);
        Assert.True(cf.SignedDistanceInside(new Vector2(150f, 783.812f), applyPlayerInset: false) > 7.5f);
        Assert.True(cf.SignedDistanceInside(new Vector2(158.125f, 808.113f), applyPlayerInset: false) > 1.5f);
        Assert.True(cf.SignedDistanceInside(center, applyPlayerInset: false) < -5.0f, "Center void must be outside Cthonic Fury arena.");

        // Bridge-to-island junction must also be strictly interior (no false seam wall).
        Assert.True(cf.SignedDistanceInside(new Vector2(160.6f, 805.6f), applyPlayerInset: false) > 1.2f);

        m.DispatchCastFinished(new EncounterActor { EntityId = 10UL }, new ActorCastInfo { ActionId = 40779u }, 171.12f);
        Assert.Equal(30f, m.CurrentBounds.HalfWidthOrRadius);

        // DarkNebula emits split left/right knockback 20f.
        m.DispatchCastStarted(
            new EncounterActor { EntityId = 15UL, PositionYalms = new(150f, 0f, 800f) },
            new ActorCastInfo { ActionId = 40785u, HasLocation = true, LocationXZ = new(150f, 800f), RotationRad = 45f * DegToRad, EndSec = 135.0f },
            nowSec: 122.0f);
        var dnSink = Step(m, time: 123.0f, x: 155f, z: 800f);
        var kb = Assert.Single(dnSink.Kinematics);
        Assert.True(kb.IsSplitLeftRight);
        Assert.Equal(20f, kb.DistanceYalms);
    }

    [Fact]
    public void MultiHitStacks_EchoesOfAgonyAndArroganceIncarnate_PersistAcrossFiveHits()
    {
        using var duty = new Duty("a10aquarius");

        // Shadow Lord: Echoes of Agony (icon 545, action 41900, 5 hits) targeting ally 2UL.
        var sl = duty.Stage(0x4657u);
        sl.DispatchEventIcon(new EncounterActor { EntityId = 2UL }, 545u, 2UL, 160.0f);
        for (var hit = 1; hit <= 4; hit++)
        {
            sl.DispatchEventCast(new EncounterActor { EntityId = 9UL }, new ActorCastInfo { ActionId = 41900u, TargetEntityId = 2UL }, 160.0f + hit);
            Assert.NotEmpty(Step(sl, 160.1f + hit, 150f, 800f, allyPos: new Vector2(155f, 805f)).Goals);
        }
        sl.DispatchEventCast(new EncounterActor { EntityId = 9UL }, new ActorCastInfo { ActionId = 41900u, TargetEntityId = 2UL }, 165.0f);
        Assert.Empty(Step(sl, 165.1f, 150f, 800f, allyPos: new Vector2(155f, 805f)).Goals);

        // Ark Angels: Arrogance Incarnate (icon 305, action 41096, 5 hits) targeting ally 2UL.
        var aa = duty.Stage(0x4685u);
        aa.DispatchEventIcon(new EncounterActor { EntityId = 2UL }, 305u, 2UL, 80.0f);
        for (var hit = 1; hit <= 4; hit++)
        {
            aa.DispatchEventCast(new EncounterActor { EntityId = 9UL }, new ActorCastInfo { ActionId = 41096u, TargetEntityId = 2UL }, 80.0f + hit);
            Assert.NotEmpty(Step(aa, 80.1f + hit, 865f, -820f, allyPos: new Vector2(870f, -815f)).Goals);
        }
        aa.DispatchEventCast(new EncounterActor { EntityId = 9UL }, new ActorCastInfo { ActionId = 41096u, TargetEntityId = 2UL }, 85.0f);
        Assert.Empty(Step(aa, 85.1f, 865f, -820f, allyPos: new Vector2(870f, -815f)).Goals);
    }

    private static SolverResult Solve(in WalkableDomain domain, List<HazardSpec> specs, Vector2 playerPos, float nowSec)
    {
        var haz = new HazardPrimitive[specs.Count];
        for (var i = 0; i < specs.Count; i++)
            haz[i] = specs[i].ToPrimitive();
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(playerPos, 6.0f);
        return solver.Solve(ws, in domain, haz, GoalSpec.None(), in player, nowSec, in cfg);
    }

    private static RecordingSink Step(EncounterModule m, float time, float x, float z, Vector2? allyPos = null)
    {
        var player = new EncounterActor { EntityId = 1UL, PartySlot = 0, PositionYalms = new(x, 0f, z) };
        EncounterActor[] actors = allyPos is { } ap
            ? [player, new EncounterActor { EntityId = 2UL, PartySlot = 1, PositionYalms = new(ap.X, 0f, ap.Y) }]
            : [player];
        var view = new EncounterWorldView { Player = player, PlayerSlot = 0, Actors = actors, NowSec = time, Arena = m.CurrentBounds, RunState = m.RunState };
        m.Update(view);
        var sink = new RecordingSink();
        m.Emit(view, sink);
        return sink;
    }

    private sealed class Duty : IDisposable
    {
        private readonly RoslynScriptCompileResult _result;
        private readonly IEncounterScript _script;

        public Duty(string key)
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
                root = root.Parent ?? throw new DirectoryNotFoundException();
            var dir = Path.Combine(root.FullName, "data", "packs", "_official", "duties", key, "scripts");
            var sources = Directory.GetFiles(dir, "*.cs").Order().Select(p => new ScriptSource(Path.GetFileName(p), p, File.ReadAllText(p))).ToArray();
            var mechanics = typeof(EncounterModule).Assembly;
            _result = new RoslynScriptCompiler().CompileOrLoadFromCache(sources, Path.Combine(root.FullName, "artifacts", "script-validate-cache"),
                new RoslynScriptCompileOptions
                {
                    CacheVersionSalt = "encounter-script-v1",
                    AssemblyNamePrefix = "EncScript_",
                    LoadContextPrefix = "EncScript",
                    SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
                    ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
                    ExtraSharedAssemblies = new Dictionary<string, Assembly> { [mechanics.GetName().Name!] = mechanics }.ToFrozenDictionary()
                });
            Assert.True(_result.Success, string.Join("\n", _result.Diagnostics.Select(d => d.ToString())));
            var type = _result.Assembly!.GetExportedTypes().Single(t => typeof(IEncounterScript).IsAssignableFrom(t) && !t.IsAbstract);
            _script = (IEncounterScript)Activator.CreateInstance(type)!;
        }

        public EncounterModule Stage(uint dataId)
        {
            var boss = new EncounterActor { EntityId = 100UL, DataId = dataId, IsHostile = true };
            var m = Assert.IsAssignableFrom<EncounterModule>(((MultiBossEncounterScript)_script).SyncActiveBoss(new EncounterWorldView { Actors = [boss] }));
            m.ResetRun();
            return m;
        }

        public void Dispose() => _result.LoadContext?.Unload();
    }

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<HazardSpec> FutureHazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<KinematicsSpec> Kinematics { get; } = [];
        public HashSet<uint> OwnedActionIds { get; } = [];

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SubmitFutureHazard(in HazardSpec hazard) => FutureHazards.Add(hazard);
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) => Kinematics.Add(kinematics);
        public void RegisterOwnedActionId(uint actionId) => OwnedActionIds.Add(actionId);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }
}
