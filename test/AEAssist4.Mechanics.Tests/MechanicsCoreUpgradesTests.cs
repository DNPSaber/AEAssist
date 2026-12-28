using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Behavioral tests for LineOfSight shelter (radial/rect), ProtectObstacles (spread/line stack + covered skip),
// multi-hole arenas (13 rocks) + ArenaObstacleTracker, SplitLeftRight knockback & Composite/ConvexPolygon pre-image,
// landing-hazard avoidance, Unavoidable stability damping, ForcedMarch optimal facing, MultiBossEncounterScript,
// RegisterOwnedIds auto-registration, BattleNpcNameId propagation, and BMR-parity components.
public sealed class MechanicsCoreUpgradesTests
{
    private const uint RockBigDataId = 0x4851u;
    private const uint RockMedDataId = 0x4843u;
    private const uint RockSmallDataId = 0x4842u;
    private const uint GroundAoeActionId = 43332u;
    private const uint SpreadActionId = 43333u;
    private const uint BedevilingLightId = 43330u;
    private const uint RayOfLightningIconId = 524u;
    private const uint RayOfLightningActionId = 43334u;

    [Fact]
    public void RadialLineOfSightAoeMovesBehindSurvivingRockAndIgnoresDestroyedRock()
    {
        var center = new Vector2(84f, 370f);
        var rockPos = new Vector2(90.5f, 370f);
        var arenaSpec = ArenaBoundsSpec.Rect(center, 19.5f, 19.5f);
        var domain = WalkableDomain.FromArena(arenaSpec.ToArenaBounds());

        var module = new TestEncounterModule(arenaSpec);
        var los = new LineOfSightAoeComponent(
            module,
            actionId: BedevilingLightId,
            maxRangeYalms: 30f,
            blockerDataIds: [RockBigDataId, RockMedDataId, RockSmallDataId],
            mode: LineOfSightMode.Radial,
            safeInsideHitbox: false,
            blockersImpassable: true,
            defaultDurationSec: 7f);
        module.ActivateStageComponent(los);

        var boss = new EncounterActor { EntityId = 10UL, DataId = 0x4841u, PositionYalms = new Vector3(center.X, 0f, center.Y), IsHostile = true };
        var rock = new EncounterActor { EntityId = 20UL, DataId = RockMedDataId, PositionYalms = new Vector3(rockPos.X, 0f, rockPos.Y), HitboxRadius = 2.0f };
        var cast = new ActorCastInfo { ActionId = BedevilingLightId, LocationXZ = center, HasLocation = true, EndSec = 7f };

        los.OnCastStarted(in boss, in cast, nowSec: 0f);
        var world = new EncounterWorldView
        {
            NowSec = 0.5f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(88f, 0f, 373f) },
            Actors = [boss, rock],
            Arena = arenaSpec,
            RunState = module.RunState
        };

        var sink = new RecordingMechanicSink();
        module.Emit(in world, sink);

        Assert.Contains(BedevilingLightId, sink.OwnedActionIds);
        var shelter = Assert.Single(sink.LineOfSightShelters);
        Assert.Equal((byte)1, shelter.BlockerCount);

        var losHazard = shelter.ToHazardPrimitive();
        Assert.Equal(HazardKind.LineOfSight, losHazard.Kind);

        // Open arena is unsafe (negative SDF); behind rock is safe (positive SDF).
        Assert.True(losHazard.SignedDistance(new Vector2(84f, 380f)) < 0f);
        Assert.True(losHazard.SignedDistance(new Vector2(96f, 370f)) > 0f);
        // Inside impassable rock disk is unsafe.
        Assert.True(losHazard.SignedDistance(rockPos) < 0f);

        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var player = SolverPlayerState.Standing(new Vector2(88f, 373f), 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards = [losHazard];

        var res = solver.Solve(workspace, in domain, hazards, GoalSpec.None(), in player, nowSec: 0.5f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(res.TargetPoint.X > rockPos.X + 1.5f, $"Expected player behind rock (X>{rockPos.X + 1.5f:F1}), got {res.TargetPoint}");
        Assert.True(losHazard.SignedDistance(res.TargetPoint) >= 0f);

        // When rock is destroyed (absent from world.Actors), BlockerCount drops to 0 and shadow vanishes.
        sink.Clear();
        var worldNoRock = new EncounterWorldView
        {
            NowSec = 1.0f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(88f, 0f, 373f) },
            Actors = [boss],
            Arena = arenaSpec,
            RunState = module.RunState
        };
        module.Emit(in worldNoRock, sink);
        var noRockShelter = Assert.Single(sink.LineOfSightShelters);
        Assert.Equal((byte)0, noRockShelter.BlockerCount);
        Assert.True(noRockShelter.ToHazardPrimitive().SignedDistance(new Vector2(96f, 370f)) < 0f);
    }

    [Fact]
    public void RectLineOfSightShelterProtectsBehindBlockerAlongFacingDirection()
    {
        var spec = new LineOfSightShelterSpec
        {
            Id = 27836u,
            ActionId = 37836u,
            Mode = LineOfSightMode.Rect,
            OriginXZ = new Vector2(0f, -20f),
            FacingRad = 0f, // +Z direction
            MaxRangeYalms = 40f,
            HalfWidthYalms = 20f,
            StartSec = 5.65f,
            EndSec = 6f,
            SafeInsideHitbox = false,
            BlockersImpassable = true,
            BlockerCount = 1
        };
        Assert.Equal(27836u, spec.Id);
        Assert.Equal(37836u, spec.ActionId);
        var blockers = default(LineOfSightBlockerBuffer16);
        blockers[0] = new LineOfSightBlocker(new Vector2(5f, 0f), 2.5f);
        spec = spec with { Blockers = blockers };

        var hazard = spec.ToHazardPrimitive();
        // Behind blocker along +Z is safe.
        Assert.True(hazard.SignedDistance(new Vector2(5f, 8f)) > 0f);
        // To the side of blocker is unsafe.
        Assert.True(hazard.SignedDistance(new Vector2(12f, 8f)) < 0f);
        // In front of blocker is unsafe.
        Assert.True(hazard.SignedDistance(new Vector2(5f, -8f)) < 0f);
        // Inside impassable blocker is unsafe.
        Assert.True(hazard.SignedDistance(new Vector2(5f, 0f)) < 0f);

        var arena = ArenaBounds.CreateRect(Vector2.Zero, 19.5f, 19.5f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var player = SolverPlayerState.Standing(new Vector2(0f, 5f), 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, SolverConfig.Default);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(hazard.SignedDistance(res.TargetPoint) >= 0f);
        Assert.InRange(res.TargetPoint.X, 2.5f, 7.5f);
        Assert.True(res.TargetPoint.Y > 2.5f);
    }

    [Fact]
    public void SpreadAndLineStackProtectIntactRocksWhileSkippingRocksCoveredByActiveGroundAoe()
    {
        var module = new TestEncounterModule();
        var spread = new SpreadFromCastComponent(
            module,
            actionId: SpreadActionId,
            radiusYalms: 5f,
            suppressHeadmarkerId: 641u,
            protectObstacleDataIds: [RockMedDataId],
            skipCoveredByActionIds: [GroundAoeActionId],
            skipCoveringRadiusYalms: 5f);
        module.ActivateStageComponent(spread);

        var player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(0f, 0f, 0f) };
        var boss = new EncounterActor { EntityId = 10UL, PositionYalms = new Vector3(0f, 0f, -10f), IsHostile = true };
        var intactRock = new EncounterActor { EntityId = 21UL, DataId = RockMedDataId, PositionYalms = new Vector3(10f, 0f, 0f), HitboxRadius = 1.5f };
        var doomedRock = new EncounterActor { EntityId = 22UL, DataId = RockMedDataId, PositionYalms = new Vector3(-10f, 0f, 0f), HitboxRadius = 1.5f };
        var helperOnDoomed = new EncounterActor
        {
            EntityId = 30UL,
            IsCasting = true,
            CastActionId = GroundAoeActionId,
            CastLocationXZ = new Vector2(-10f, 0f),
            HasCastLocation = true
        };

        var spreadCast = new ActorCastInfo { ActionId = SpreadActionId, TargetEntityId = 1UL, EndSec = 5f };
        spread.OnCastStarted(in boss, in spreadCast, nowSec: 0f);

        var world = new EncounterWorldView
        {
            NowSec = 1f,
            Player = player,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Actors = [player, boss, intactRock, doomedRock, helperOnDoomed],
            RunState = module.RunState
        };

        var sink = new RecordingMechanicSink();
        module.Emit(in world, sink);

        Assert.Contains(SpreadActionId, sink.OwnedActionIds);
        Assert.Contains(641u, sink.OwnedHeadmarkerIds);

        // Only the intact rock should get a 1.5 + 5.0 = 6.5y exclusion circle; the doomed rock is skipped!
        var exclusion = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Circle, exclusion.Shape);
        Assert.Equal(new Vector2(10f, 0f), exclusion.OriginXZ);
        Assert.Equal(6.5f, exclusion.Param1);

        // LineStack emits a Cone shadow behind intact rock (skipping doomed rock) when player is target.
        var lineStack = new LineStackComponent(
            module,
            iconId: RayOfLightningIconId,
            resolveActionId: RayOfLightningActionId,
            lengthYalms: 50f,
            halfWidthYalms: 2.5f,
            durationSec: 6.2f,
            protectObstacleDataIds: [RockMedDataId],
            skipCoveredByActionIds: [GroundAoeActionId],
            skipCoveringRadiusYalms: 5f);
        lineStack.OnEventIcon(in boss, RayOfLightningIconId, player.EntityId, nowSec: 0f);

        sink.Clear();
        lineStack.RegisterOwnedIds(sink);
        lineStack.Emit(in world, sink);

        Assert.Contains(RayOfLightningIconId, sink.OwnedHeadmarkerIds);
        Assert.Contains(RayOfLightningActionId, sink.OwnedActionIds);
        var cone = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Cone, cone.Shape);
        Assert.Equal(boss.PosXZ, cone.OriginXZ);
        Assert.Equal(intactRock.EntityId, cone.OwnerEntityId);
    }

    [Fact]
    public void MultiHoleArenaAndArenaObstacleTrackerHandleThirteenRocksAndDynamicRemoval()
    {
        var center = new Vector2(84f, 370f);
        var outer = ArenaBoundsSpec.Rect(center, 19.5f, 19.5f);
        ArenaObstacleCutoutDef[] rocks =
        [
            ArenaObstacleCutoutDef.Rock(0x07, new Vector2(72f, 357.5f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x08, new Vector2(84f, 359f), 1.5f),
            ArenaObstacleCutoutDef.Rock(0x09, new Vector2(86f, 359f), 1.5f),
            ArenaObstacleCutoutDef.Rock(0x0A, new Vector2(94f, 355f), 2.5f),
            ArenaObstacleCutoutDef.Rock(0x0B, new Vector2(97f, 363f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x0C, new Vector2(71.5f, 370f), 1.5f),
            ArenaObstacleCutoutDef.Rock(0x0D, new Vector2(74.5f, 368f), 1.5f),
            ArenaObstacleCutoutDef.Rock(0x0E, new Vector2(90.5f, 370f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x0F, new Vector2(93f, 372f), 1.5f),
            ArenaObstacleCutoutDef.Rock(0x10, new Vector2(75f, 378f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x11, new Vector2(89.5f, 380f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x12, new Vector2(71.5f, 383f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x13, new Vector2(97.5f, 383f), 2.5f)
        ];

        var module = new TestEncounterModule(outer);
        var tracker = new ArenaObstacleTracker(module, outer, [RockBigDataId, RockMedDataId, RockSmallDataId], rocks);
        module.ActivatePersistentComponent(tracker);

        Assert.Equal(13, tracker.ActiveCutoutCount);
        var bounds13 = tracker.CurrentBounds.ToArenaBounds();
        Assert.Equal(ArenaBoundsKind.Composite, bounds13.Kind);
        Assert.Equal(14, bounds13.Holes.Length); // 1 outer + 13 holes
        Assert.False(bounds13.ContainsPlayer(new Vector2(89.5f, 380f))); // inside rock 0x11
        Assert.False(bounds13.ContainsPlayer(new Vector2(97.5f, 383f))); // inside rock 0x13
        Assert.True(bounds13.ContainsPlayer(center));

        // Destroy rock 0x11 via MapEffect -> now walkable!
        tracker.OnMapEffect(new MapEffectEvent { Index = 0x11, State = 0x00020001u });
        Assert.Equal(12, tracker.ActiveCutoutCount);
        var bounds12 = tracker.CurrentBounds.ToArenaBounds();
        Assert.Equal(13, bounds12.Holes.Length);
        Assert.True(bounds12.ContainsPlayer(new Vector2(89.5f, 380f)));
        Assert.False(bounds12.ContainsPlayer(new Vector2(97.5f, 383f)));

        // Corner rock area (97.5, 383) exists inside Square(19.5) but would be clipped outside Circle(19.5).
        Assert.True(bounds12.SignedDistanceInside(new Vector2(101f, 385f), applyPlayerInset: false) > 0f);
    }

    [Fact]
    public void SplitLeftRightKnockbackAndCompositePreImageAvoidLandingInHazards()
    {
        var center = Vector2.Zero;
        var splitKb = KnockbackPreImage.CreateSplitLeftRight(center, referenceFacingRad: 0f, distanceYalms: 12f, impactSec: 4f);

        // Facing 0 (+Z): +90 deg is (+X), -90 deg is (-X).
        var rightLanding = splitKb.ComputeLandingPoint(new Vector2(2f, 0f));
        var leftLanding = splitKb.ComputeLandingPoint(new Vector2(-2f, 0f));
        Assert.True(Vector2.Distance(new Vector2(14f, 0f), rightLanding) < 1e-4f, $"Got {rightLanding}");
        Assert.True(Vector2.Distance(new Vector2(-14f, 0f), leftLanding) < 1e-4f, $"Got {leftLanding}");

        // Composite arena with a hole at (14, 0): right-side launch lands in hole (unsafe), left-side is safe!
        var outer = ArenaBounds.CreateCircle(center, 20f);
        var hole = ArenaBounds.CreateCircle(new Vector2(14f, 0f), 3f, playerEdgeInsetYalms: 0f);
        ArenaBounds[] holes = [hole];
        var composite = ArenaBounds.CreateComposite(outer, holes);

        var kbPrim = splitKb.ToHazardPrimitive(in composite, id: 47022u);
        Assert.Equal(KnockbackPreImageMode.SplitLeftRight, kbPrim.KnockbackMode);
        Assert.Equal(ArenaBoundsKind.Composite, kbPrim.PreImageArena.Kind);
        Assert.True(kbPrim.SignedDistance(new Vector2(2f, 0f)) < 0f);
        Assert.True(kbPrim.SignedDistance(new Vector2(-2f, 0f)) > 0f);

        // Solver chooses left half-plane when right side landing hits a concurrent AoE hazard.
        var circleArena = ArenaBounds.CreateCircle(center, 20f);
        var domain = WalkableDomain.FromArena(circleArena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var player = SolverPlayerState.Standing(new Vector2(1f, 0f), 6.0f);
        var rightLandingHazard = HazardPrimitive.CreateCircle(new Vector2(13f, 0f), radiusYalms: 4f, startSec: 3.8f, endSec: 5.0f, id: 9001u);
        var circleKbPrim = splitKb.ToHazardPrimitive(in circleArena, id: 47022u);
        ReadOnlySpan<HazardPrimitive> hazards = [circleKbPrim, rightLandingHazard];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, SolverConfig.Default);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        var projectedLanding = splitKb.ComputeLandingPoint(res.TargetPoint);
        Assert.True(rightLandingHazard.SignedDistance(projectedLanding) >= 0f);
        Assert.True(circleArena.ContainsPlayer(projectedLanding));
    }

    [Fact]
    public void UnavoidableStabilityDampingPreventsLargeJumpTieFlippingOscillation()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        // Frame 1: huge unavoidable circle centered slightly at (-0.1, 0) -> flees toward +X wall.
        ReadOnlySpan<HazardPrimitive> h1 =
        [
            HazardPrimitive.CreateCircle(new Vector2(-0.1f, 0f), 30f, startSec: 0.2f, endSec: 2.0f, id: 1u)
        ];
        var res1 = solver.Solve(ws, in domain, h1, GoalSpec.None(), in player, nowSec: 1.00f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, res1.Tier);

        // Frame 2 (16ms later): slight tie shift to (+0.1, 0) -> must NOT flip 30+ yalms to -X wall!
        ReadOnlySpan<HazardPrimitive> h2 =
        [
            HazardPrimitive.CreateCircle(new Vector2(0.1f, 0f), 30f, startSec: 0.2f, endSec: 2.0f, id: 1u)
        ];
        var res2 = solver.Solve(ws, in domain, h2, GoalSpec.None(), in player, nowSec: 1.016f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, res2.Tier);
        Assert.True(
            Vector2.Distance(res1.TargetPoint, res2.TargetPoint) < 1.0f,
            $"Expected Unavoidable damping to prevent flip, got {res1.TargetPoint} -> {res2.TargetPoint}");
    }

    [Fact]
    public void ForcedMarchSolvesOptimalSafeFacingInsideArena()
    {
        var arena = ArenaBoundsSpec.Circle(Vector2.Zero, 15f);
        var module = new TestEncounterModule(arena);
        var march = new ForcedMarch(module, forwardStatusId: 1257u, marchDistanceYalms: 12f);

        // Player near +X wall facing +X (0.5*PI): marching forward would run straight off the cliff!
        var player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(10f, 0f, 0f), FacingRad = MathF.PI * 0.5f, IsPlayer = true, IsLocalPlayer = true };
        var status = new ActorStatusEvent { StatusId = 1257u, RemainingSec = 4f };
        march.OnStatusGain(in player, in status, nowSec: 0f);

        var world = new EncounterWorldView { NowSec = 0.5f, Player = player, PlayerSlot = 0, Arena = arena, RunState = module.RunState };
        var sink = new RecordingMechanicSink();
        march.Emit(in world, sink);

        var kin = Assert.Single(sink.Kinematics);
        Assert.Equal(KinematicsKind.ForcedMarch, kin.Kind);
        var landing = player.PosXZ + (MechanicsMath.DirectionFromFacing(kin.DirectionRad) * kin.DistanceYalms);
        Assert.True(arena.ToArenaBounds().ContainsPlayer(landing), $"Expected march landing inside arena, got {landing}");
    }

    private sealed class StubBossModule : EncounterModule
    {
        public int CastStartedCount { get; private set; }
        public int MapEffectCount { get; private set; }
        public int ResetCount { get; private set; }

        public StubBossModule(ArenaBoundsSpec bounds) : base(bounds) { }

        protected override void OnInitializeComponents()
        {
            ActivatePersistentComponent(new CounterComponent(this));
        }

        public override void ResetRun()
        {
            ResetCount++;
            base.ResetRun();
        }

        private sealed class CounterComponent(StubBossModule owner) : EncounterComponent(owner)
        {
            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => owner.CastStartedCount++;
            public override void OnMapEffect(in MapEffectEvent mapEffect) => owner.MapEffectCount++;
        }
    }

    private sealed class StubMultiBossScript : MultiBossEncounterScript
    {
        public StubBossModule Boss1 { get; } = new(ArenaBoundsSpec.Rect(new Vector2(84f, 370f), 19.5f, 19.5f));
        public StubBossModule Boss2 { get; } = new(ArenaBoundsSpec.Circle(new Vector2(281f, -285f), 19.5f));

        public StubMultiBossScript()
        {
            RegisterBoss(Boss1, 18497u);
            RegisterBoss(Boss2, 19001u);
        }

        public override string DutyKey => "stub_multi";
        public override uint TerritoryId => 1314u;
    }

    private static EntitySnapshot MakeEntitySnap(ulong id, uint dataId, CombatEntityCategory cat, Vector3 pos, uint battleNpcNameId = 0u, bool isHostile = false, bool isDead = false) =>
        new(id, dataId, cat, pos, HitboxRadiusYalms: 1.5f, FacingRadians: 0f, IsMoving: null, IsCasting: false,
            CastActionId: 0u, CastRemainingMs: 0L, IsTargetable: true, IsHostile: isHostile, IsDead: isDead,
            InCombat: true, CurrentHp: 100u, MaxHp: 100u, CurrentMp: 0u, MaxMp: 0u, CurrentTargetObjectId: 0UL)
        {
            BattleNpcNameId = battleNpcNameId != 0u ? battleNpcNameId : null
        };

    [Fact]
    public void MultiBossEncounterScriptSwitchesByBossDataIdAndForwardsAllEvents()
    {
        var script = new StubMultiBossScript();
        var tracker = new EncounterWorldTracker();

        var boss1Frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1000L, TerritoryId = 1314u },
            Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(84f, 0f, 375f), 0f, 100, 100, 10_000, 10_000),
            Entities = new EntitySnapshot[]
            {
                MakeEntitySnap(10UL, 18497u, CombatEntityCategory.Hostile, new Vector3(84f, 0f, 370f), isHostile: true, isDead: false)
            },
            Events = new CombatEventBatch(984L, 1000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, 10UL, 43330u, 1000L, 1, 1UL),
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 1000L, 0, 2UL, AuxiliaryValue: 0x11u)
            })
        };

        var active = script.SyncActiveBoss(in boss1Frame);
        Assert.Same(script.Boss1, active);
        tracker.ProcessFrame(in boss1Frame, active);

        Assert.Equal(1, script.Boss1.CastStartedCount);
        Assert.Equal(1, script.Boss1.MapEffectCount);
        Assert.Equal(0, script.Boss2.CastStartedCount);

        // Switching to Boss 2 resets Boss 2 and routes subsequent events exclusively to Boss 2.
        var boss2Frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 5000L, TerritoryId = 1314u },
            Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(281f, 0f, -280f), 0f, 100, 100, 10_000, 10_000),
            Entities = new EntitySnapshot[]
            {
                MakeEntitySnap(20UL, 19001u, CombatEntityCategory.Hostile, new Vector3(281f, 0f, -285f), isHostile: true, isDead: false)
            },
            Events = new CombatEventBatch(4984L, 5000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, 20UL, 45353u, 5000L, 1, 3UL)
            })
        };

        var active2 = script.SyncActiveBoss(in boss2Frame);
        Assert.Same(script.Boss2, active2);
        Assert.Equal(1, script.Boss2.ResetCount);
        tracker.ProcessFrame(in boss2Frame, active2);
        Assert.Equal(1, script.Boss2.CastStartedCount);
        Assert.Equal(1, script.Boss1.CastStartedCount);
    }

    [Fact]
    public void EncounterActorPropagatesBattleNpcNameIdAndComponentsCoverCorePatterns()
    {
        var snap = MakeEntitySnap(50UL, 18497u, CombatEntityCategory.Hostile, Vector3.Zero, battleNpcNameId: 14270u, isHostile: true);
        var actor = new EncounterActor(in snap);
        Assert.Equal(14270u, actor.BattleNpcNameId);

        var module = new TestEncounterModule();
        var stack = new StackWithCastComponent(module, actionId: 45353u, radiusYalms: 6f, repeatActionId: 45354u, repeatCount: 3);
        var stayMove = new StayMoveComponent(module, pyreticStatusId: 100u, freezingStatusId: 200u);
        var hints = new CombatHintsComponent(module, [new CombatHintRule { Kind = CombatHintKind.HealCheck, ActionId = 9999u, Severity = 5, HintCode = "heal_check" }]);
        module.ActivateStageComponent(stack);
        module.ActivateStageComponent(stayMove);
        module.ActivateStageComponent(hints);

        var boss = new EncounterActor { EntityId = 10UL, PositionYalms = Vector3.Zero, IsHostile = true };
        var ally = new EncounterActor { EntityId = 2UL, PositionYalms = new Vector3(4f, 0f, 0f) };
        var player = new EncounterActor { EntityId = 1UL, PositionYalms = Vector3.Zero, IsPlayer = true, IsLocalPlayer = true };

        stack.OnCastStarted(in boss, new ActorCastInfo { ActionId = 45353u, TargetEntityId = 2UL, EndSec = 5f }, nowSec: 0f);
        Assert.Equal(3, stack.RemainingRepeats);
        stack.OnEventCast(in boss, new ActorCastInfo { ActionId = 45353u }, nowSec: 5f);
        Assert.Equal(2, stack.RemainingRepeats);
        stack.OnEventCast(in boss, new ActorCastInfo { ActionId = 45354u }, nowSec: 6f);
        Assert.Equal(1, stack.RemainingRepeats);
        stack.OnEventCast(in boss, new ActorCastInfo { ActionId = 45354u }, nowSec: 7f);
        Assert.False(stack.IsStackActive);

        stayMove.OnStatusGain(in player, new ActorStatusEvent { StatusId = 200u, RemainingSec = 3f }, nowSec: 1f);
        hints.OnCastStarted(in boss, new ActorCastInfo { ActionId = 9999u, EndSec = 6f }, nowSec: 1f);

        var world = new EncounterWorldView { NowSec = 1.5f, Player = player, PlayerSlot = 0, Actors = [player, ally, boss], RunState = module.RunState };
        var sink = new RecordingMechanicSink();
        module.Emit(in world, sink);

        Assert.Contains(45353u, sink.OwnedActionIds);
        Assert.Contains(45354u, sink.OwnedActionIds);
        Assert.Contains(9999u, sink.OwnedActionIds);
        Assert.Equal(KinematicsKind.Freezing, Assert.Single(sink.Kinematics).Kind);
        Assert.Equal(CombatHintKind.HealCheck, Assert.Single(sink.CombatHints).Kind);
    }

    [Fact]
    public void RadialLineOfSightWithOriginInsideBlockerRadiusStillProtectsBehindBlocker()
    {
        var origin = new Vector2(84.76f, 99.78f);
        var blockerCenter = new Vector2(86.19f, 100.08f);
        const float blockerRadius = 2.88f; // dist(origin, blockerCenter) ~ 1.46 < 2.88

        var blockers = default(LineOfSightBlockerBuffer16);
        blockers[0] = new LineOfSightBlocker(blockerCenter, blockerRadius);
        var hazard = new LineOfSightShelterSpec
        {
            Id = 18482u,
            ActionId = 18482u,
            Mode = LineOfSightMode.Radial,
            OriginXZ = origin,
            MaxRangeYalms = 50f,
            StartSec = 0f,
            EndSec = 6f,
            SafeInsideHitbox = false,
            BlockersImpassable = true,
            DangerWeight = 8f,
            BlockerCount = 1,
            Blockers = blockers
        }.ToHazardPrimitive();

        // Point directly behind blocker outside its impassable collision radius is safe.
        var behind = new Vector2(92.0f, 101.2f);
        Assert.True(hazard.SignedDistance(behind) > 0f);
        // Point off to the side is unsafe.
        Assert.True(hazard.SignedDistance(new Vector2(100.0f, 88.0f)) < 0f);

        Span<Vector2> features = stackalloc Vector2[8];
        var featCount = hazard.EmitAnalyticalFeaturePoints(new Vector2(98f, 95f), 0.3f, features);
        Assert.True(featCount > 0);
        var anySafeFeature = false;
        for (var i = 0; i < featCount; i++)
        {
            if (hazard.SignedDistance(features[i]) > 0f)
                anySafeFeature = true;
        }
        Assert.True(anySafeFeature);

        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var player = SolverPlayerState.Standing(new Vector2(98f, 95f), 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, 0f, SolverConfig.Default);
        Assert.True(res.NeedsMove);
        Assert.True(hazard.SignedDistance(res.TargetPoint) > 0f);
    }

    [Fact]
    public void WallBackedHalfArenaConeEscapesToOuterArc()
    {
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var cone = HazardSpec.Cone(new Vector2(100f, 85f), 0f, 24.8f, MathF.PI * 0.5f, 0f, 7f, id: 70401u, dangerWeight: 4.5f, actionId: 36812u)
            .ToPrimitive();

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var player = SolverPlayerState.Standing(new Vector2(98.5f, 85.5f), 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards = [cone];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, 0f, SolverConfig.Default);
        Assert.True(res.NeedsMove);
        Assert.True(res.TargetMinHazardSdf > 0f);
        Assert.True(Vector2.Distance(res.TargetPoint, new Vector2(100f, 85f)) > 24.8f);

        var delayedCone = HazardSpec.Cone(new Vector2(100f, 85f), 0f, 24.8f, MathF.PI * 0.5f, 5.0f, 5.5f, id: 70401u, dangerWeight: 4.5f, actionId: 36812u)
            .ToPrimitive();
        ReadOnlySpan<HazardPrimitive> delayedHazards = [delayedCone];
        var resDelayed = solver.Solve(ws, in domain, delayedHazards, GoalSpec.None(), in player, 0f, SolverConfig.Default);
        Assert.True(resDelayed.NeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, resDelayed.Tier);
        Assert.True(resDelayed.TargetMinHazardSdf > 0f);
        Assert.True(Vector2.Distance(resDelayed.TargetPoint, new Vector2(100f, 85f)) > 24.8f);
    }

    [Fact]
    public void OffArenaDonutAndCentralCircleEscapesViaPairwiseIntersection()
    {
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var domain = WalkableDomain.FromArena(arena);
        var donutCenter = new Vector2(71.7f, 128.3f);
        var bossCenter = new Vector2(100f, 100f);
        var donut = HazardSpec.Donut(donutCenter, 40f, 80f, 0f, 7f, id: 49978u, dangerWeight: 2.0f, actionId: 49978u).ToPrimitive();
        var circle = HazardSpec.Circle(bossCenter, 12f, 0f, 7f, id: 49979u, dangerWeight: 2.0f, actionId: 49979u).ToPrimitive();

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var player = SolverPlayerState.Standing(new Vector2(107.5f, 91.9f), 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards = [donut, circle];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, 0f, SolverConfig.Default);
        Assert.True(res.NeedsMove);
        Assert.True(res.TargetMinHazardSdf > 0f);
        Assert.True(Vector2.Distance(res.TargetPoint, donutCenter) < 40f);
        Assert.True(Vector2.Distance(res.TargetPoint, bossCenter) > 12f);

        var delayedDonut = HazardSpec.Donut(donutCenter, 40f, 80f, 5.0f, 5.5f, id: 49978u, dangerWeight: 2.0f, actionId: 49978u).ToPrimitive();
        var delayedCircle = HazardSpec.Circle(bossCenter, 12f, 5.0f, 5.5f, id: 49979u, dangerWeight: 2.0f, actionId: 49979u).ToPrimitive();
        ReadOnlySpan<HazardPrimitive> delayedHazards = [delayedDonut, delayedCircle];
        var resDelayed = solver.Solve(ws, in domain, delayedHazards, GoalSpec.None(), in player, 0f, SolverConfig.Default);
        Assert.True(resDelayed.NeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, resDelayed.Tier);
        Assert.True(resDelayed.TargetMinHazardSdf > 0f);
        Assert.True(Vector2.Distance(resDelayed.TargetPoint, donutCenter) < 40f);
        Assert.True(Vector2.Distance(resDelayed.TargetPoint, bossCenter) > 12f);
    }
}
