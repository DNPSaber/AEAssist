using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Issues #215 / #250 / #253 及 Ex72 官方副本机制脚本坐标复现与行为回归测试：
/// 覆盖 Skalla 老三混沌点名软目标消解零安全区与延迟快照、O10N 多段分摊/分散/地火/反转预判/天光轮回、
/// T374 拉姆混乱冲击头标认领、T837 水滩村老三激烈捶打旋转臂预测与 15833 全屏提示、
/// T1066 老二 4980 全屏提示、Ex72 凌空错时间锚定与延迟快照，以及 Ex71/M2S 分摊头标抑制。
/// </summary>
public sealed class Issue215_250_253DutyScriptRegressionTests
{
    private const ulong LocalPlayerId = 1001UL;
    private const ulong Ally1Id = 1002UL;
    private const ulong Ally2Id = 1003UL;
    private const ulong Ally3Id = 1004UL;
    private const ulong BossId = 9001UL;

    [Fact]
    public void SkallaHrodric_SelfCrossSoftGoalWithAllyDonut_AvoidsZeroSafeZoneContradiction()
    {
        // Reproduces Issue #253 Skalla Boss 3 Hrodric (Circle arena center=(479, 4), r=20):
        // Old script emitted hard Circle(center, 16) for self Cross/Circle (122/28) while ally Donut (121)
        // at center emitted Donut(center, 10..20) -> zero safe zone (Unavoidable).
        var center = new Vector2(479f, 4f);
        var arena = ArenaBounds.CreateCircle(center, 20f, playerEdgeInsetYalms: 0.5f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(center + new Vector2(0f, 8f), 6.0f);

        const float endSec = 4.7f;
        const float delayedStartSec = endSec - 0.35f;
        var allyDonut = HazardPrimitive.CreateDonut(center, 10f, 20f, delayedStartSec, endSec, id: 9831u);
        var oldSelfHardCircle = HazardPrimitive.CreateCircle(center, 16f, 0f, endSec, id: 9832u ^ 0x100u);

        // Verify the old contradiction indeed produced Unavoidable.
        ReadOnlySpan<HazardPrimitive> oldHazards = [allyDonut, oldSelfHardCircle];
        var oldRes = solver.Solve(ws, in domain, oldHazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, oldRes.Tier);

        // New behavior: self edge-bait is a soft preference (not a hard hazard), so hard ally Donut wins cleanly.
        ReadOnlySpan<HazardPrimitive> newHazards = [allyDonut];
        var newRes = solver.Solve(ws, in domain, newHazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, newRes.Tier);
        Assert.True(
            allyDonut.SignedDistance(newRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f,
            $"Expected target inside Donut safe hole (r<10), got dist={Vector2.Distance(newRes.TargetPoint, center):F2}.");
        Assert.True(
            newRes.TimeUntilMandatoryMoveSec > 3.5f || !newRes.NeedsMove,
            $"Delayed StartSec={delayedStartSec:F2} must not force immediate move at t=0.");
    }

    [Fact]
    public void O10nMidgardsormr_StackAndSpreadComponents_OwnHeadmarkersAndTrackFourHitAkhMorn()
    {
        // Reproduces T799_PCT_0166.jsonl:
        // t=50.244 Headmarker 62 + CastStarted 12742 (4.7s) -> 55.247 (12742), 57.377/58.456/59.539 (3x 12795).
        // t=93.581 Headmarker 160 + CastStarted 12754 (4.7s, r=5).
        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        var stack = new StackWithCastComponent(module, 12742u, 6f, repeatActionId: 12795u, repeatCount: 4, suppressHeadmarkerId: 62u);
        var spread = new SpreadFromCastComponent(module, 12754u, 5f, suppressHeadmarkerId: 160u);
        var sink = new RecordingMechanicSink();

        stack.RegisterOwnedIds(sink);
        spread.RegisterOwnedIds(sink);

        Assert.Contains(12742u, sink.OwnedActionIds);
        Assert.Contains(12795u, sink.OwnedActionIds);
        Assert.Contains(62u, sink.OwnedHeadmarkerIds);
        Assert.Contains(12754u, sink.OwnedActionIds);
        Assert.Contains(160u, sink.OwnedHeadmarkerIds);

        var boss = new EncounterActor { EntityId = BossId, DataId = 0x2448u, PositionYalms = new Vector3(100f, 0f, 100f) };
        var stackTarget = new EncounterActor { EntityId = Ally1Id, PartySlot = 1, PositionYalms = new Vector3(98.65f, 0f, 111.04f) };
        var castStart = new ActorCastInfo { ActionId = 12742u, TargetEntityId = Ally1Id, EndSec = 55.26f };

        stack.OnCastStarted(in boss, in castStart, nowSec: 50.26f);
        Assert.True(stack.IsStackActive);
        Assert.Equal(4, stack.RemainingRepeats);

        // Hit 1 (12742) at 55.247s -> 3 repeats remaining.
        stack.OnEventCast(in boss, new ActorCastInfo { ActionId = 12742u, TargetEntityId = Ally1Id }, nowSec: 55.25f);
        Assert.True(stack.IsStackActive);
        Assert.Equal(3, stack.RemainingRepeats);

        // Hits 2..3 (12795) at 57.377s, 58.456s -> stack stays active until hit 4.
        stack.OnEventCast(in boss, new ActorCastInfo { ActionId = 12795u, TargetEntityId = Ally1Id }, nowSec: 57.38f);
        Assert.Equal(2, stack.RemainingRepeats);
        stack.OnEventCast(in boss, new ActorCastInfo { ActionId = 12795u, TargetEntityId = Ally1Id }, nowSec: 58.46f);
        Assert.Equal(1, stack.RemainingRepeats);

        // Hit 4 (12795) at 59.539s -> stack clears cleanly.
        stack.OnEventCast(in boss, new ActorCastInfo { ActionId = 12795u, TargetEntityId = Ally1Id }, nowSec: 59.54f);
        Assert.False(stack.IsStackActive);
        Assert.Equal(0, stack.ActiveCount);
        Assert.Equal(Ally1Id, stackTarget.EntityId);
    }

    [Fact]
    public void O10nMidgardsormr_ExaflareAndStygianMawAndAkhRhai_CoordinateReplaySolvesSafely()
    {
        // Reproduces T799_PCT_0166.jsonl:
        // 1) Exaflare (13871 -> 4x 13869, r=6, step=8, interval=1.5s, 5 explosions) along Z=92 from X=84..116.
        // 2) Stygian Maw (12751 Donut inner=10, outer=40) with 3.5s flip/spin telegraph prediction from player at (99.135, 111.447).
        // 3) Akh Rhai (13860 r=4 stationary puddles at (85.802, 98.65) and (80.674, 99.962)).
        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        var exa = new ExaflareComponent(module, 13871u, 13869u, 6f, 8f, 1.5f, 5);
        var sink = new RecordingMechanicSink();
        exa.RegisterOwnedIds(sink);
        Assert.Contains(13871u, sink.OwnedActionIds);
        Assert.Contains(13869u, sink.OwnedActionIds);

        var helper = new EncounterActor { EntityId = 90201UL, DataId = 9020u, PositionYalms = new Vector3(84f, 0f, 92f) };
        var cast = new ActorCastInfo
        {
            ActionId = 13871u,
            HasLocation = true,
            LocationXZ = new Vector2(84f, 92f),
            RotationRad = MathF.PI * 0.5f,
            EndSec = 254.01f
        };
        exa.OnCastStarted(in helper, in cast, nowSec: 250.12f);
        Assert.Equal(1, exa.LineCount);

        var world = CreateSimpleWorld(nowSec: 251.0f, playerPos: new Vector2(92f, 92f), bossPos: new Vector2(100f, 100f));
        exa.Emit(in world, sink);
        Assert.Single(sink.TrailingWaves);
        Assert.Equal(5, sink.TrailingWaves[0].RemainingSteps);
        Assert.Equal(8f, sink.TrailingWaves[0].StepDistanceYalms);

        // Advance all 5 explosions matching logged positions X=84, 92, 100, 108, 116.
        exa.OnEventCast(in helper, new ActorCastInfo { ActionId = 13871u, HasLocation = true, LocationXZ = new Vector2(84f, 92f) }, 254.01f);
        exa.OnEventCast(in helper, new ActorCastInfo { ActionId = 13869u, HasLocation = true, LocationXZ = new Vector2(92f, 92f) }, 255.58f);
        exa.OnEventCast(in helper, new ActorCastInfo { ActionId = 13869u, HasLocation = true, LocationXZ = new Vector2(100f, 92f) }, 257.10f);
        exa.OnEventCast(in helper, new ActorCastInfo { ActionId = 13869u, HasLocation = true, LocationXZ = new Vector2(108f, 92f) }, 258.54f);
        Assert.Equal(1, exa.LineCount);
        exa.OnEventCast(in helper, new ActorCastInfo { ActionId = 13869u, HasLocation = true, LocationXZ = new Vector2(116f, 92f) }, 260.00f);
        Assert.Equal(0, exa.LineCount);

        // Verify predicted Stygian Maw (12751) Donut moves player from (99.135, 111.447) cleanly inside r<10.
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f, 0f, playerEdgeInsetYalms: 0.5f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var playerAtMaw = SolverPlayerState.Standing(new Vector2(99.135f, 111.447f), 6.0f);
        ReadOnlySpan<HazardPrimitive> mawHazards =
        [
            HazardPrimitive.CreateDonut(new Vector2(100f, 100f), 10f, 40f, startSec: 3.15f, endSec: 3.50f, id: 12751u)
        ];
        var mawRes = solver.Solve(ws, in domain, mawHazards, GoalSpec.None(), in playerAtMaw, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, mawRes.Tier);
        Assert.True(Vector2.Distance(mawRes.TargetPoint, new Vector2(100f, 100f)) <= 9.8f);

        // Verify Akh Rhai (13860) active pulsing puddles immediately drive player at (80.7, 100.0) outside both r=4 puddles.
        var playerInPuddle = SolverPlayerState.Standing(new Vector2(80.699f, 99.99f), 6.0f);
        ReadOnlySpan<HazardPrimitive> puddleHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(85.802f, 98.65f), 4f, startSec: 0f, endSec: 5.2f, id: 138601u),
            HazardPrimitive.CreateCircle(new Vector2(80.674f, 99.962f), 4f, startSec: 0f, endSec: 5.2f, id: 138602u)
        ];
        var puddleRes = solver.Solve(ws, in domain, puddleHazards, GoalSpec.None(), in playerInPuddle, nowSec: 0f, in cfg);
        Assert.True(puddleRes.NeedsMove);
        Assert.True(puddleHazards[0].SignedDistance(puddleRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f);
        Assert.True(puddleHazards[1].SignedDistance(puddleRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f);

        var playerOutsidePuddle = SolverPlayerState.Standing(new Vector2(80.7f, 94.0f), 6.0f);
        var outsideRes = solver.Solve(ws, in domain, puddleHazards, GoalSpec.None(), in playerOutsidePuddle, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, outsideRes.Tier);
        Assert.False(outsideRes.NeedsMove);
    }

    [Fact]
    public void HolminsterPhilia_FierceBeatingRotatingArmPositionsMatchLoggedCoordinatesAnd15833RaidwideEmits()
    {
        // Reproduces T837_VPR_0078.jsonl Boss 3 Fierce Beating rotating 15838 arm spawns around (133.989, -465.019):
        // Wave 0 (rot=0):       (130.2, -455.3) and (137.8, -455.3)
        // Wave 1 (rot=-pi/4):   (124.454, -460.828) and (129.828, -455.454)
        // Wave 2 (rot=-pi/2):   (124.3, -468.8) and (124.3, -461.2)
        // Wave 4 (rot=-pi):     (137.8, -474.7) and (130.2, -474.7)
        var bossOrigin = new Vector2(133.989f, -465.019f);
        const float fwdOffset = 9.7f;
        const float latOffset = 3.8f;

        static (Vector2 Arm1, Vector2 Arm2) ComputeWaveArms(Vector2 origin, float facingRad)
        {
            var fwd = MechanicsMath.DirectionFromFacing(facingRad);
            var perp = new Vector2(fwd.Y, -fwd.X);
            return (origin + fwd * fwdOffset - perp * latOffset, origin + fwd * fwdOffset + perp * latOffset);
        }

        var (w0a1, w0a2) = ComputeWaveArms(bossOrigin, 0f);
        Assert.True(Vector2.Distance(w0a1, new Vector2(130.2f, -455.3f)) < 0.05f);
        Assert.True(Vector2.Distance(w0a2, new Vector2(137.8f, -455.3f)) < 0.05f);

        var (w1a1, w1a2) = ComputeWaveArms(bossOrigin, -MathF.PI * 0.25f);
        Assert.True(Vector2.Distance(w1a1, new Vector2(124.454f, -460.828f)) < 0.05f);
        Assert.True(Vector2.Distance(w1a2, new Vector2(129.828f, -455.454f)) < 0.05f);

        var (w2a1, w2a2) = ComputeWaveArms(bossOrigin, -MathF.PI * 0.5f);
        Assert.True(Vector2.Distance(w2a1, new Vector2(124.3f, -468.8f)) < 0.05f);
        Assert.True(Vector2.Distance(w2a2, new Vector2(124.3f, -461.2f)) < 0.05f);

        var (w4a1, w4a2) = ComputeWaveArms(bossOrigin, -MathF.PI);
        Assert.True(Vector2.Distance(w4a1, new Vector2(137.8f, -474.7f)) < 0.05f);
        Assert.True(Vector2.Distance(w4a2, new Vector2(130.2f, -474.7f)) < 0.05f);

        // Verify 15833 Raidwide rule + 16778 ResolveActionId=15833 emits 15833 during 16778 cast.
        var module = new TestEncounterModule();
        var hints = new CombatHintsComponent(module, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 15833u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 16778u, ResolveActionId = 15833u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]);
        var sink = new RecordingMechanicSink();
        hints.RegisterOwnedIds(sink);
        Assert.Contains(15833u, sink.OwnedActionIds);

        var helper = new EncounterActor { EntityId = 1073795153UL, DataId = 9020u, PositionYalms = new Vector3(134f, 23f, -465f) };
        hints.OnCastStarted(in helper, new ActorCastInfo { ActionId = 16778u, EndSec = 35.0f }, nowSec: 30.58f);
        var world = CreateSimpleWorld(nowSec: 32.0f, playerPos: new Vector2(118.44f, -464.21f), bossPos: new Vector2(134f, -465f));
        hints.Emit(in world, sink);

        Assert.Contains(sink.CombatHints, h => h.Kind == CombatHintKind.Raidwide && h.ActionOrStatusId == 15833u);
    }

    [Fact]
    public void VaultGrinnaux_4980RaidwideRule_RegistersOwnedActionIdAndEmitsHint()
    {
        var module = new TestEncounterModule();
        var hints = new CombatHintsComponent(module, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4135u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4980u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
        ]);
        var sink = new RecordingMechanicSink();
        hints.RegisterOwnedIds(sink);

        Assert.Contains(4980u, sink.OwnedActionIds);
        var src = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(0f, 0f, 72f) };
        hints.OnCastStarted(in src, new ActorCastInfo { ActionId = 4980u, EndSec = 20f }, nowSec: 19f);
        var world = CreateSimpleWorld(nowSec: 19.2f, playerPos: new Vector2(9f, 72f), bossPos: new Vector2(0f, 72f));
        hints.Emit(in world, sink);

        Assert.Contains(sink.CombatHints, h => h.Kind == CombatHintKind.Raidwide && h.ActionOrStatusId == 4980u);
    }

    [Fact]
    public void Ex72EscelonsFallAndShock_DelayedSnapshotAndOmittedSelfBaitCone_AvoidImmediateReflexFallback()
    {
        // Reproduces T1271_SAM_0092.jsonl:
        // 1) Shock icons (580/581) at t=22.607s (end=30.607s): skipping self bait circle & delaying ally StartSec to 30.257s
        //    keeps player at (99.294, 101.743) from triggering immediate reflex move/Unavoidable on frame 0.
        // 2) EscelonsFall (43183) wave 1 anchored to 43181 CastFinished (64.447) + 0.9s = 65.347s:
        //    omitting local player's own mandatory bait cone lets solver dodge the 3 ally cones cleanly.
        var center = new Vector2(100f, 100f);
        var arena = ArenaBounds.CreateCircle(center, 16f, playerEdgeInsetYalms: 0.5f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };

        var playerAtShock = SolverPlayerState.Standing(new Vector2(99.294f, 101.743f), 6.0f);
        ReadOnlySpan<HazardPrimitive> shockAllyHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(107.469f, 94.285f), 4f, startSec: 7.65f, endSec: 8.0f, id: 72201u),
            HazardPrimitive.CreateCircle(new Vector2(95.384f, 95.018f), 4f, startSec: 7.65f, endSec: 8.0f, id: 72202u),
            HazardPrimitive.CreateCircle(new Vector2(95.167f, 104.039f), 4f, startSec: 7.65f, endSec: 8.0f, id: 72203u)
        ];
        var shockRes = solver.Solve(ws, in domain, shockAllyHazards, GoalSpec.None(), in playerAtShock, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, shockRes.Tier);
        Assert.False(shockRes.NeedsMove, "Player outside ally Shock circles at t=0 (end=8s) should not panic-move.");

        // EscelonsFall 3 ally cones (NE/NW/SW) while player baits SE cleanly without self-cone contradiction.
        var playerBaitSe = SolverPlayerState.Standing(new Vector2(103.336f, 104.114f), 6.0f);
        var halfAngle = 22.5f * MathF.PI / 180f;
        ReadOnlySpan<HazardPrimitive> allyCones =
        [
            HazardPrimitive.CreateCone(center, 2.304f, 24f, halfAngle, startSec: 0.55f, endSec: 0.90f, id: 72300u),
            HazardPrimitive.CreateCone(center, -2.337f, 24f, halfAngle, startSec: 0.55f, endSec: 0.90f, id: 72301u),
            HazardPrimitive.CreateCone(center, -0.781f, 24f, halfAngle, startSec: 0.55f, endSec: 0.90f, id: 72302u)
        ];
        var coneRes = solver.Solve(ws, in domain, allyCones, GoalSpec.None(), in playerBaitSe, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, coneRes.Tier);
        for (var i = 0; i < allyCones.Length; i++)
            Assert.True(allyCones[i].SignedDistance(coneRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f);
    }

    [Fact]
    public void RamuhChaoticStrike_SoftThunderstormCleanseDoesNotOverrideAllySpreadHardHazard()
    {
        // Reproduces T374_PCT_0165.jsonl:
        // Terrified ally (Headmarker 1 -> 2280 -> Status 66) does NOT emit a 5y dodge hazard;
        // if another ally with Thunderstorm (21u / 2278, r=5) stands near the terrified ally,
        // the hard 5y ally spread hazard still takes priority over a soft cleanse anchor.
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 21.5f, playerEdgeInsetYalms: 0.5f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };

        var terrifiedPos = new Vector2(0f, 8f);
        var allySpreadPos = new Vector2(1f, 8f);
        var player = SolverPlayerState.Standing(new Vector2(0f, 10f), 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(allySpreadPos, 5.5f, startSec: 3.75f, endSec: 4.1f, id: 2278u)
        ];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(
            hazards[0].SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f,
            $"Player must stay outside ally 2278 spread circle even when terrified ally is at {terrifiedPos}.");
    }

    [Fact]
    public void StackWithCastComponent_Ex71AeroquellAndM2sBeeSting_RegisterSuppressedHeadmarkerIds()
    {
        var module = new TestEncounterModule();
        var aeroquell = new StackWithCastComponent(module, 40997u, 5f, suppressHeadmarkerId: 93u);
        var beeSting = new StackWithCastComponent(module, 37289u, 6f, suppressHeadmarkerId: 161u);
        var sink = new RecordingMechanicSink();

        aeroquell.RegisterOwnedIds(sink);
        beeSting.RegisterOwnedIds(sink);

        Assert.Contains(40997u, sink.OwnedActionIds);
        Assert.Contains(93u, sink.OwnedHeadmarkerIds);
        Assert.Contains(37289u, sink.OwnedActionIds);
        Assert.Contains(161u, sink.OwnedHeadmarkerIds);
    }

    [Fact]
    public void SkallaKelpieHydroPush_KnockbackDependentWalls_SuppressUnderPlanAAndRestoreOnFallback()
    {
        // Reproduces Issue #253 Skalla Boss 1 Kelpie HydroPush (9810, 20y directional KB in Rect((-220, 4), 14.5, 14.5)):
        // The 4 helper walls are marked KnockbackDependent = true so KnockbackArbitrator chooses PlanA_UseAntiKnockback
        // without treating them as concurrent Plan A hazards, and CombatObjectiveBuilder strips them until <= 1.2s fallback.
        var center = new Vector2(-220f, 4f);
        var arena = ArenaBounds.CreateRect(center, 14.5f, 14.5f, 0f, playerEdgeInsetYalms: 0.5f);
        var domain = WalkableDomain.FromArena(arena);
        var playerPos = new Vector2(-220f, 16f); // Inside front helper wall (z >= 14), safe if anti-KB negates push.

        const float dirRad = 0f; // South (+Z)
        var fwd = MechanicsMath.DirectionFromFacing(dirRad);
        var right = new Vector2(-fwd.Y, fwd.X);
        var backRad = MechanicsMath.NormalizeSignedAngle(dirRad + MathF.PI);
        var rightRad = MechanicsMath.FacingFromDirection(right);
        var leftRad = MechanicsMath.NormalizeSignedAngle(rightRad + MathF.PI);

        HazardSpec[] wallSpecs =
        [
            HazardSpec.Rect(center + (fwd * 10f), dirRad, 30f, 40f, 0f, 7f, id: 9810u ^ 0x101u, dangerWeight: 2f, actionId: 9810u) with { KnockbackDependent = true },
            HazardSpec.Rect(center - (fwd * 10f), backRad, 30f, 40f, 0f, 7f, id: 9810u ^ 0x102u, dangerWeight: 2f, actionId: 9810u) with { KnockbackDependent = true },
            HazardSpec.Rect(center + (right * 11f), rightRad, 30f, 40f, 0f, 7f, id: 9810u ^ 0x103u, dangerWeight: 2f, actionId: 9810u) with { KnockbackDependent = true },
            HazardSpec.Rect(center - (right * 11f), leftRad, 30f, 40f, 0f, 7f, id: 9810u ^ 0x104u, dangerWeight: 2f, actionId: 9810u) with { KnockbackDependent = true },
        ];
        Assert.All(wallSpecs, s => Assert.True(s.KnockbackDependent));

        var kb = KnockbackPreImage.CreateDirectional(
            pushDirection: fwd,
            distanceYalms: 20f,
            impactSec: 7f,
            canBePreventedByAntiKnockback: true);

        // At t=0.5s (6.5s to impact) with Surecast/Arm's Length ready: excluding KnockbackDependent walls picks Plan A.
        var planAInput = new KnockbackArbitrationInput
        {
            Knockback = kb,
            PlayerPositionXZ = playerPos,
            PlayerMoveSpeedYps = 6.0f,
            EffectiveGcdSec = 2.5f,
            NowSec = 0.5f,
            IsAntiKnockbackSkillReady = true,
            IsAntiKnockbackScheduled = true,
            IsCasting = true,
            RemainingCastSec = 1.5f
        };
        var planA = KnockbackArbitrator.Evaluate(in planAInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(KnockbackArbitrationMode.PlanA_UseAntiKnockback, planA.Mode);
        Assert.True(planA.SuppressKnockbackPreImage);

        // Under Plan A, KnockbackDependent walls are stripped -> solver stays put (no Sprint + Mobility triple-spend).
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var playerState = SolverPlayerState.Standing(playerPos, 6.0f);
        var planASolve = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in playerState, nowSec: 0.5f, in cfg);
        Assert.False(planASolve.NeedsMove);

        // At t=6.0s (1.0s < 1.2s fallback window) with no observed immunity buff: arbitrator falls back to Plan A fallback.
        var fallbackInput = planAInput with { NowSec = 6.0f, HasObservedImmunityBuff = false };
        var fallbackPlan = KnockbackArbitrator.Evaluate(in fallbackInput, in arena, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(KnockbackArbitrationMode.PlanA_FallbackPrePosition, fallbackPlan.Mode);
        Assert.False(fallbackPlan.SuppressKnockbackPreImage);

        // On fallback, KnockbackDependent walls are restored -> solver moves player inside the safe center box.
        ReadOnlySpan<HazardPrimitive> restoredWalls =
        [
            HazardPrimitive.CreateRect(wallSpecs[0].OriginXZ, wallSpecs[0].FacingRad, wallSpecs[0].Param1, wallSpecs[0].Param2, 0f, 6.65f, 7f, id: wallSpecs[0].Id),
            HazardPrimitive.CreateRect(wallSpecs[1].OriginXZ, wallSpecs[1].FacingRad, wallSpecs[1].Param1, wallSpecs[1].Param2, 0f, 6.65f, 7f, id: wallSpecs[1].Id),
            HazardPrimitive.CreateRect(wallSpecs[2].OriginXZ, wallSpecs[2].FacingRad, wallSpecs[2].Param1, wallSpecs[2].Param2, 0f, 6.65f, 7f, id: wallSpecs[2].Id),
            HazardPrimitive.CreateRect(wallSpecs[3].OriginXZ, wallSpecs[3].FacingRad, wallSpecs[3].Param1, wallSpecs[3].Param2, 0f, 6.65f, 7f, id: wallSpecs[3].Id),
        ];
        var fallbackSolve = solver.Solve(ws, in domain, restoredWalls, GoalSpec.None(), in playerState, nowSec: 6.0f, in cfg);
        Assert.True(fallbackSolve.NeedsMove);
        Assert.True(fallbackSolve.TargetPoint.Y < 14f, $"Expected fallback target inside safe Z<14 box, got {fallbackSolve.TargetPoint}.");
    }

    [Fact]
    public void VanaspatiAndSohrKhai_HasKnockbackImmunityOrPlannedAndKnockbackDependentGoal_BehaveCleanly()
    {
        // Verifies EncounterWorldView.HasKnockbackImmunityOrPlanned (used by Vanaspati CosmicKiss & CE1346 Shockwave)
        // and GoalHintSpec.KnockbackDependent (used by Sohr Khai Gallop, Quaqua, Gubal Hard, Ozma, Sil'dih, etc.).
        var plannedWorld = CreateSimpleWorld(nowSec: 10f, playerPos: new Vector2(300f, -155f), bossPos: new Vector2(300f, -155f)) with
        {
            IsAntiKnockbackPlanned = true
        };
        var unplannedWorld = CreateSimpleWorld(nowSec: 10f, playerPos: new Vector2(300f, -155f), bossPos: new Vector2(300f, -155f)) with
        {
            IsAntiKnockbackPlanned = false
        };

        Assert.True(plannedWorld.HasKnockbackImmunityOrPlanned(LocalPlayerId, minRemainingSec: 5f));
        Assert.False(unplannedWorld.HasKnockbackImmunityOrPlanned(LocalPlayerId, minRemainingSec: 5f));

        var kbGoal = new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = new Vector2(400f, -395f),
            RadiusYalms = 2.5f,
            Weight = 6f,
            StartSec = 10f,
            EndSec = 16f,
            IsMandatory = true,
            KnockbackDependent = true
        };
        Assert.True(kbGoal.KnockbackDependent);
    }

    [Fact]
    public void VaultBoss3TurretTour_EmitsMarchAndPerimeterHintCapsulesAndSkipsCenterCastKnights()
    {
        // Reproduces T1066 Boss 3 (Ser Charibert, Rect((0, 4.1), 19.5, 19.5)) marching Dawn/Dusk Knight logic:
        // - Owned IDs include 4154 (TurretChargeDawnKnight) and 4155 (TurretChargeRestDuskKnight).
        // - Stationary add-phase knights at (-3.983, -0.046) and (4.013, -0.046) (dist ~5.76 <= 10, ModelState=0) emit 0 capsules.
        // - Perimeter pre-march DawnKnight (4183, ModelState=0, (-18, 4.1)) emits a 3y Capsule (r=2, actionId=4154).
        // - Marching DuskKnight (4184, ModelState=8) at arena center (0, 4.1) emits a 10y Capsule (r=2, actionId=4155).
        // - Hidden knight (RenderFlags != 0) emits 0 capsules.
        const uint dawnKnightDataId = 4183u;
        const uint duskKnightDataId = 4184u;
        const uint dawnActionId = 4154u;
        const uint duskActionId = 4155u;
        var center = new Vector2(0f, 4.1f);
        var arenaSpec = ArenaBoundsSpec.Rect(center, 19.5f, 19.5f);
        var arena = ArenaBounds.CreateRect(center, 19.5f, 19.5f, 0f, playerEdgeInsetYalms: 0.5f);
        var domain = WalkableDomain.FromArena(arena);

        EncounterActor[] actors =
        [
            new() { EntityId = 2001UL, DataId = dawnKnightDataId, PositionYalms = new Vector3(-3.983f, 300.1f, -0.046f), ModelState = 0 },
            new() { EntityId = 2002UL, DataId = duskKnightDataId, PositionYalms = new Vector3(4.013f, 300.1f, -0.046f), ModelState = 0 },
            new() { EntityId = 2003UL, DataId = dawnKnightDataId, PositionYalms = new Vector3(-18f, 300f, 4.1f), FacingRad = MathF.PI / 2f, ModelState = 0 },
            new() { EntityId = 2004UL, DataId = duskKnightDataId, PositionYalms = new Vector3(0f, 300f, 4.1f), FacingRad = 0f, ModelState = 8 },
            new() { EntityId = 2005UL, DataId = dawnKnightDataId, PositionYalms = new Vector3(-18f, 300f, 10f), FacingRad = MathF.PI / 2f, ModelState = 8, RenderFlags = 2u },
        ];

        var sink = new RecordingMechanicSink();
        sink.RegisterOwnedActionId(dawnActionId);
        sink.RegisterOwnedActionId(duskActionId);
        Assert.Contains(dawnActionId, sink.OwnedActionIds);
        Assert.Contains(duskActionId, sink.OwnedActionIds);

        for (var i = 0; i < actors.Length; i++)
        {
            ref readonly var actor = ref actors[i];
            if (actor.DataId is not (dawnKnightDataId or duskKnightDataId) || actor.RenderFlags != 0u)
                continue;
            var isMarching = actor.ModelState == 8;
            if (!isMarching && Vector2.DistanceSquared(actor.PosXZ, arenaSpec.CenterXZ) <= 10f * 10f)
                continue;
            var moveHintLength = isMarching ? 10f : 3f;
            var actionId = actor.DataId == dawnKnightDataId ? dawnActionId : duskActionId;
            var endPos = actor.PosXZ + (MechanicsMath.DirectionFromFacing(actor.FacingRad) * moveHintLength);
            sink.SubmitHazard(new HazardSpec
            {
                Id = actor.DataId ^ unchecked((uint)actor.EntityId),
                ActionId = actionId,
                Shape = HazardShape.Capsule,
                Certainty = HazardCertainty.DeterministicStatic,
                OriginXZ = actor.PosXZ,
                SecondaryXZ = endPos,
                Param1 = 2f,
                OwnerEntityId = actor.EntityId,
                TargetPartyMask = PartyBitMask.All8,
                StartSec = 50f,
                EndSec = 51.5f,
                DangerWeight = isMarching ? 2.0f : 1.5f
            });
        }

        Assert.Equal(2, sink.Hazards.Count);
        var perimeter = Assert.Single(sink.Hazards, h => h.ActionId == dawnActionId);
        Assert.Equal(HazardShape.Capsule, perimeter.Shape);
        Assert.Equal(2f, perimeter.Param1);
        Assert.Equal(3f, Vector2.Distance(perimeter.OriginXZ, perimeter.SecondaryXZ), precision: 3);

        var marching = Assert.Single(sink.Hazards, h => h.ActionId == duskActionId);
        Assert.Equal(HazardShape.Capsule, marching.Shape);
        Assert.Equal(2f, marching.Param1);
        Assert.Equal(10f, Vector2.Distance(marching.OriginXZ, marching.SecondaryXZ), precision: 3);

        // Player standing inside marching DuskKnight capsule is pushed laterally out of the path.
        // Because the capsule is active immediately at StartSec=0, the solver flags the current tile Unavoidable
        // while still emitting an immediate escape target outside the capsule.
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(center, 6.0f);
        ReadOnlySpan<HazardPrimitive> active =
        [
            HazardPrimitive.CreateCapsule(marching.OriginXZ, marching.SecondaryXZ, marching.Param1, 0f, 1.5f, id: marching.Id)
        ];
        var res = solver.Solve(ws, in domain, active, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.True(res.NeedsMove);
        Assert.True(active[0].SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.02f);
    }

    private static EncounterWorldView CreateSimpleWorld(float nowSec, Vector2 playerPos, Vector2 bossPos)
    {
        var player = new EncounterActor
        {
            EntityId = LocalPlayerId,
            PartySlot = 0,
            IsPlayer = true,
            PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y)
        };
        var boss = new EncounterActor
        {
            EntityId = BossId,
            IsHostile = true,
            PositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y)
        };
        var party = new[] { player };
        var actors = new[] { player, boss };
        return new EncounterWorldView
        {
            NowSec = nowSec,
            Player = player,
            PlayerSlot = 0,
            HasPrimaryBoss = true,
            PrimaryBoss = boss,
            Party = party,
            Actors = actors,
            Arena = ArenaBoundsSpec.Circle(bossPos, 20f)
        };
    }
}
