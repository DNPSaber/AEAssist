using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Systemic Stage 3A mechanics hardening regression tests:
/// 1. VoidzoneComponent(dropActionId != 0) cast-phase telegraph avoidance and sibling deduplication;
/// 2. KnockbackPreImage and solver swept-segment voidzone transit collision (respecting StopAtWall and draw-in);
/// 3. EncounterModule / EcsEncounterModule dynamic arena CurrentBounds auto-reset on combat exit / wipe / boss death.
/// </summary>
public sealed class Stage3AMechanicsHardeningTests
{
    private const ulong PlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0010UL;

    // -------------------------------------------------------------------------
    // 1. VoidzoneComponent cast-phase telegraph avoidance (Pattern #1)
    // -------------------------------------------------------------------------

    private sealed class StandaloneVoidzoneModule : EncounterModule
    {
        public VoidzoneComponent Puddle { get; }

        public StandaloneVoidzoneModule(uint dropActionId = 19146u, float radius = 6f)
            : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
        {
            Puddle = ActivatePersistentComponent(new VoidzoneComponent(
                this,
                radiusYalms: radius,
                entityDataId: 0u,
                dropActionId: dropActionId,
                dropDurationSec: 20f));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    private sealed class SiblingSimpleAoeVoidzoneModule : EncounterModule
    {
        public VoidzoneComponent Puddle { get; }

        public SiblingSimpleAoeVoidzoneModule(uint dropActionId = 15518u, float radius = 6f)
            : base(ArenaBoundsSpec.Rect(new Vector2(17f, -538f), 14.5f, 19.5f))
        {
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, dropActionId, HazardShape.Circle, radius, 0f, 0f,
                AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.7f));
            Puddle = ActivatePersistentComponent(new VoidzoneComponent(
                this, radiusYalms: radius, entityDataId: 2004780u, dropActionId: dropActionId));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void VoidzoneComponent_WithDropActionId_EmitsCastPhaseTelegraphAndTransitionsCleanlyToPersistentPuddle()
    {
        var module = new StandaloneVoidzoneModule(dropActionId: 19146u, radius: 6f);
        var sink = new RecordingMechanicSink();
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(100f, 0f, 95f), IsHostile = true };
        var player = new EncounterActor { EntityId = PlayerId, PositionYalms = new Vector3(106f, 0f, 102f), IsLocalPlayer = true, PartySlot = 0, InCombat = true };
        var dropPos = new Vector2(106f, 102f);

        // Cast starts at t=10s, resolves at t=15s -> must emit a cast-phase 6y circle telegraph!
        var castInfo = new ActorCastInfo
        {
            ActionId = 19146u,
            HasLocation = true,
            LocationXZ = dropPos,
            StartSec = 10f,
            EndSec = 15f
        };
        module.DispatchCastStarted(in boss, in castInfo, nowSec: 10f);
        Assert.Equal(1, module.Puddle.ActiveCastCount);
        Assert.Equal(0, module.Puddle.ZoneCount);

        var worldCast = new EncounterWorldView
        {
            NowSec = 11f,
            Player = player,
            PlayerSlot = 0,
            Actors = [boss, player],
            Party = [player],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        module.Update(in worldCast);
        module.Emit(in worldCast, sink);

        var castHazard = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Circle, castHazard.Shape);
        Assert.Equal(dropPos, castHazard.OriginXZ);
        Assert.Equal(6f, castHazard.Param1);
        Assert.Equal(19146u, castHazard.ActionId);
        Assert.False(castHazard.BlocksKnockbackTransit);
        Assert.True(castHazard.StartSec >= 14.5f && castHazard.EndSec == 15f);

        // When OnEventCast fires at t=15s, cast telegraph clears and persistent ground voidzone replaces it (single hazard, not 2).
        module.DispatchEventCast(in boss, in castInfo, nowSec: 15f);
        Assert.Equal(0, module.Puddle.ActiveCastCount);
        Assert.Equal(1, module.Puddle.ZoneCount);

        sink.Clear();
        var worldDrop = worldCast with { NowSec = 15.1f };
        module.Update(in worldDrop);
        module.Emit(in worldDrop, sink);

        var puddleHazard = Assert.Single(sink.Hazards);
        Assert.Equal(dropPos, puddleHazard.OriginXZ);
        Assert.Equal(6f, puddleHazard.Param1);
        Assert.True(puddleHazard.BlocksKnockbackTransit);
        Assert.True(puddleHazard.StartSec <= 15.1f && puddleHazard.EndSec >= 35f);
    }

    [Fact]
    public void VoidzoneComponent_TracksTargetEntityCastAndClearsOnCancelOrDeath()
    {
        var module = new StandaloneVoidzoneModule(dropActionId: 33137u, radius: 5f);
        var sink = new RecordingMechanicSink();
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(100f, 0f, 95f), IsHostile = true };
        var player = new EncounterActor { EntityId = PlayerId, PositionYalms = new Vector3(95f, 0f, 100f), IsLocalPlayer = true, PartySlot = 0, InCombat = true };
        var ally = new EncounterActor { EntityId = AllyId, PositionYalms = new Vector3(108f, 0f, 104f), PartySlot = 1 };

        var targetedCast = new ActorCastInfo
        {
            ActionId = 33137u,
            HasLocation = false,
            TargetEntityId = AllyId,
            StartSec = 20f,
            EndSec = 24f
        };
        module.DispatchCastStarted(in boss, in targetedCast, nowSec: 20f);
        Assert.Equal(1, module.Puddle.ActiveCastCount);

        var world = new EncounterWorldView
        {
            NowSec = 21f,
            Player = player,
            PlayerSlot = 0,
            Actors = [boss, player, ally],
            Party = [player, ally],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        module.Update(in world);
        module.Emit(in world, sink);

        var hz = Assert.Single(sink.Hazards);
        Assert.Equal(new Vector2(108f, 104f), hz.OriginXZ);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, hz.Certainty);
        Assert.Equal(AllyId, hz.OwnerEntityId);

        // CastCancelled removes the cast telegraph immediately.
        module.DispatchCastCancelled(in boss, in targetedCast, nowSec: 21.5f);
        Assert.Equal(0, module.Puddle.ActiveCastCount);
        sink.Clear();
        module.Emit(in world, sink);
        Assert.Empty(sink.Hazards);
    }

    [Fact]
    public void VoidzoneComponent_WithSiblingSimpleAoe_DoesNotDoubleEmitDuringCast()
    {
        var module = new SiblingSimpleAoeVoidzoneModule(dropActionId: 15518u, radius: 6f);
        var sink = new RecordingMechanicSink();
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(17f, 0f, -540f), IsHostile = true };
        var player = new EncounterActor { EntityId = PlayerId, PositionYalms = new Vector3(17f, 0f, -530f), IsLocalPlayer = true, PartySlot = 0, InCombat = true };

        var cast = new ActorCastInfo
        {
            ActionId = 15518u,
            HasLocation = true,
            LocationXZ = new Vector2(17f, -538f),
            StartSec = 43.5f,
            EndSec = 49.2f
        };
        module.DispatchCastStarted(in boss, in cast, nowSec: 43.5f);
        Assert.Equal(0, module.Puddle.ActiveCastCount);

        var world = new EncounterWorldView
        {
            NowSec = 44.0f,
            Player = player,
            PlayerSlot = 0,
            Actors = [boss, player],
            Party = [player],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        module.Update(in world);
        module.Emit(in world, sink);

        Assert.Single(sink.Hazards);
    }

    // -------------------------------------------------------------------------
    // 2. KnockbackPreImage swept-segment voidzone check (Pattern #6)
    // -------------------------------------------------------------------------

    [Fact]
    public void KnockbackPreImage_RejectsSlidePathCrossingPersistentVoidzone_EvenWhenLandingIsSafe()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        // Directional push +X by 16y: start (-8, 0) -> landing (+8, 0), passing straight through voidzone at (0, 0) radius 4y.
        var kb = KnockbackPreImage.CreateDirectional(new Vector2(1f, 0f), distanceYalms: 16f, impactSec: 3.0f);
        var voidzoneSpec = HazardSpec.Circle(Vector2.Zero, 4.0f, startSec: 0f, endSec: 30f, id: 100u, dangerWeight: 5.0f, actionId: 15518u) with
        {
            BlocksKnockbackTransit = true
        };
        ReadOnlySpan<HazardPrimitive> voidzone = [voidzoneSpec.ToPrimitive()];

        var throughPuddle = KnockbackPreImage.EvaluateLandingSafety(
            in kb,
            originPlayerPos: new Vector2(-8f, 0f),
            in arena,
            voidzone,
            nowSec: 1.0,
            out var landingThrough,
            out _);
        Assert.Equal(new Vector2(8f, 0f), landingThrough);
        Assert.Equal(KnockbackLandingSafety.LandsInHazard, throughPuddle);

        // Parallel path shifted north to Y=-6y (distance 6y > radius 4y + margin 0.25y) is clean and Safe!
        var clearSide = KnockbackPreImage.EvaluateLandingSafety(
            in kb,
            originPlayerPos: new Vector2(-8f, -6f),
            in arena,
            voidzone,
            nowSec: 1.0,
            out var landingClear,
            out _);
        Assert.Equal(new Vector2(8f, -6f), landingClear);
        Assert.Equal(KnockbackLandingSafety.Safe, clearSide);
    }

    [Fact]
    public void KnockbackPreImage_RespectsStopAtWallAndDrawInForSweptVoidzoneCheck()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        // StopAtWall=true: push +X by 30y from (8, 0) stops at wall (~14.5, 0) BEFORE reaching any hazard at x > 15;
        // whereas voidzone at (11, 0) radius 2y lies ON the clamped [8 -> 14.5] slide path -> LandsInHazard.
        var kbWall = KnockbackPreImage.CreateDirectional(new Vector2(1f, 0f), distanceYalms: 30f, impactSec: 3.0f) with
        {
            StopAtWall = true
        };
        ReadOnlySpan<HazardPrimitive> onClampedPath =
        [
            HazardPrimitive.CreateCircle(new Vector2(11f, 0f), 2.0f, startSec: 0f, endSec: 25f, id: 101u, dangerWeight: 5.0f) with
            {
                BlocksKnockbackTransit = true
            }
        ];
        var hitOnClamped = KnockbackPreImage.EvaluateLandingSafety(
            in kbWall,
            originPlayerPos: new Vector2(8f, 0f),
            in arena,
            onClampedPath,
            nowSec: 1.0,
            out var clampedLanding,
            out _);
        Assert.True(clampedLanding.X > 13.5f && clampedLanding.X <= 15f);
        Assert.Equal(KnockbackLandingSafety.LandsInHazard, hitOnClamped);

        // Radial draw-in (negative distance): pull from (0, 12) to origin (0, -10) through poison pool at (0, 0) r=4y.
        var drawIn = KnockbackPreImage.CreateRadial(new Vector2(0f, -10f), distanceYalms: -50f, impactSec: 3.0f) with
        {
            StopAtWall = true
        };
        ReadOnlySpan<HazardPrimitive> centerPool =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 4.0f, startSec: 0f, endSec: 25f, id: 102u, dangerWeight: 5.0f) with
            {
                BlocksKnockbackTransit = true
            }
        ];
        var drawThrough = KnockbackPreImage.EvaluateLandingSafety(
            in drawIn,
            originPlayerPos: new Vector2(0f, 12f),
            in arena,
            centerPool,
            nowSec: 1.0,
            out var drawLanding,
            out _);
        Assert.Equal(new Vector2(0f, -10f), drawLanding);
        Assert.Equal(KnockbackLandingSafety.LandsInHazard, drawThrough);

        // Future transient AoE telegraph (StartSec > impactSec) does NOT block transit if landing is outside it.
        ReadOnlySpan<HazardPrimitive> futureAoe =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 4.0f, startSec: 3.15f, endSec: 3.50f, id: 103u, dangerWeight: 1.0f)
        ];
        var overFutureTelegraph = KnockbackPreImage.EvaluateLandingSafety(
            in drawIn,
            originPlayerPos: new Vector2(0f, 12f),
            in arena,
            futureAoe,
            nowSec: 1.0,
            out _,
            out _);
        Assert.Equal(KnockbackLandingSafety.Safe, overFutureTelegraph);
    }

    [Fact]
    public void HybridAvoidanceSolver_AvoidsKnockbackLaunchPointWhoseSlideCrossesGroundVoidzone()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 16f, 16f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };

        // Player at (-8, 0), directional push +X by 16y at t=3.5s, poison pool at (0, 0) r=4y.
        var kb = KnockbackPreImage.CreateDirectional(new Vector2(1f, 0f), distanceYalms: 16f, impactSec: 3.5f);
        var kbPrim = kb.ToHazardPrimitive(in arena, id: 500u);
        var pool = HazardPrimitive.CreateCircle(Vector2.Zero, 4.0f, startSec: 0f, endSec: 30f, id: 501u, dangerWeight: 5.0f) with
        {
            BlocksKnockbackTransit = true
        };
        ReadOnlySpan<HazardPrimitive> hazards = [kbPrim, pool];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), SolverPlayerState.Standing(new Vector2(-8f, 0f), 6.0f), nowSec: 1.0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);

        var finalSafety = KnockbackPreImage.EvaluateLandingSafety(
            in kb, res.TargetPoint, in arena, [pool], nowSec: 1.0, out _, out _, cfg.SafetyMarginYalms);
        Assert.Equal(KnockbackLandingSafety.Safe, finalSafety);
        Assert.True(MathF.Abs(res.TargetPoint.Y) >= 4.2f, $"Expected solver to sidestep voidzone slide corridor, got {res.TargetPoint}.");
    }

    // -------------------------------------------------------------------------
    // 3. Engine-level dynamic arena CurrentBounds auto-reset (Pattern #9)
    // -------------------------------------------------------------------------

    private sealed class DynamicArenaPlainModule : EncounterModule
    {
        public static readonly ArenaBoundsSpec BaseSpec = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f);
        public static readonly ArenaBoundsSpec ShrunkSpec = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 10f);

        public DynamicArenaPlainModule() : base(BaseSpec) { }

        public void ApplyShrunkDirect() => SetCurrentBounds(ShrunkSpec);

        public void ApplyShrunkModifier() =>
            SetArenaModifier(modifierId: 1, priority: 10, ArenaModifierOp.ReplaceOuter, in ShrunkSpec);
    }

    private sealed class DynamicArenaEcsModule : EcsEncounterModule
    {
        public static readonly ArenaBoundsSpec BaseSpec = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f);
        public static readonly ArenaBoundsSpec ShrunkSpec = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 10f, 10f);

        public DynamicArenaEcsModule() : base(BaseSpec) { }

        public override string DutyKey => "test_dynamic_ecs";
        public override uint TerritoryId => 9999u;

        protected override void BuildBlueprint(DutyEcsBuilder builder)
        {
            builder.BaseArena(BaseSpec);
        }

        public void ApplyShrunkModifier() =>
            SetArenaModifier(modifierId: 1, priority: 10, ArenaModifierOp.ReplaceOuter, in ShrunkSpec);
    }

    [Fact]
    public void EncounterModule_AutoRestoresCurrentBoundsOnCombatExitBossDeathAndDeadOutOfCombat_WhilePreservingPrePullAndMidFightRaise()
    {
        var module = new DynamicArenaPlainModule();

        // 1) Pre-pull dynamic bounds (never entered combat, player alive, no dead boss) must NOT be prematurely wiped.
        module.ApplyShrunkModifier();
        var prePullWorld = new EncounterWorldView
        {
            NowSec = 1f,
            Player = new EncounterActor { EntityId = PlayerId, InCombat = false, IsDead = false },
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        module.Update(in prePullWorld);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

        // 2) Enter combat -> dynamic bounds remain active, including while player is dead mid-fight awaiting raise.
        var inCombatWorld = prePullWorld with
        {
            NowSec = 5f,
            Player = new EncounterActor { EntityId = PlayerId, InCombat = true, IsDead = false }
        };
        module.Update(in inCombatWorld);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

        var deadMidFightWorld = inCombatWorld with
        {
            NowSec = 6f,
            Player = new EncounterActor { EntityId = PlayerId, InCombat = true, IsDead = true }
        };
        module.Update(in deadMidFightWorld);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

        // 3) Combat exits (InCombat: true -> false) -> CurrentBounds automatically restores to DefaultBounds.
        var combatExitWorld = inCombatWorld with
        {
            NowSec = 10f,
            Player = new EncounterActor { EntityId = PlayerId, InCombat = false, IsDead = false }
        };
        module.Update(in combatExitWorld);
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);
        Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

        // 4) Direct SetCurrentBounds + boss death -> auto-restores DefaultBounds.
        module.ApplyShrunkDirect();
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
        var bossDeadWorld = inCombatWorld with
        {
            NowSec = 15f,
            HasPrimaryBoss = true,
            PrimaryBoss = new EncounterActor { EntityId = BossId, IsHostile = true, IsDead = true }
        };
        module.Update(in bossDeadWorld);
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);

        // 5) ResetTransientCombatState also clears modifiers and restores DefaultBounds.
        module.ApplyShrunkModifier();
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
        module.ResetTransientCombatState();
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);

        // 6) Player dead while out of combat (wipe state) auto-restores DefaultBounds even without prior InCombat frame.
        module.ApplyShrunkDirect();
        var deadOutOfCombatWorld = new EncounterWorldView
        {
            NowSec = 20f,
            Player = new EncounterActor { EntityId = PlayerId, InCombat = false, IsDead = true },
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        module.Update(in deadOutOfCombatWorld);
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);
    }

    [Fact]
    public void EcsEncounterModule_AutoRestoresDynamicArenaModifiersOnCombatExit()
    {
        var module = new DynamicArenaEcsModule();
        var inCombat = new EncounterWorldView
        {
            NowSec = 5f,
            Player = new EncounterActor { EntityId = PlayerId, InCombat = true, IsDead = false },
            Actors = [new EncounterActor { EntityId = PlayerId, InCombat = true }],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        module.ApplyShrunkModifier();
        module.Update(in inCombat);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

        var outOfCombat = inCombat with
        {
            NowSec = 12f,
            Player = new EncounterActor { EntityId = PlayerId, InCombat = false, IsDead = false }
        };
        module.Update(in outOfCombat);
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);
        Assert.Equal(0, module.MechWorld.ArenaModifiers.Count);
    }
}
