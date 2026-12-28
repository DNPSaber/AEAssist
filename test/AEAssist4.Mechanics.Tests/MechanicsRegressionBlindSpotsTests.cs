using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Targeted regression tests for AEAssist4.Mechanics audit blind spots (MECH-001, MECH-004, MECH-009, MECH-011, MECH-012).
[Collection(AllocationMeasurementCollection.Name)]
public sealed class MechanicsRegressionBlindSpotsTests
{
    [Fact]
    public void CompositeArenaWithConvexPolygonHoleProjectsInteriorPointOutward()
    {
        var outer = ArenaBounds.CreateRect(Vector2.Zero, halfWidthYalms: 20f, halfLengthYalms: 20f, playerEdgeInsetYalms: 0.5f);
        ReadOnlySpan<Vector2> holeVerts =
        [
            new(-4f, -4f),
            new(4f, -4f),
            new(4f, 4f),
            new(-4f, 4f)
        ];
        var hole = ArenaBounds.CreateConvexPolygon(holeVerts, playerEdgeInsetYalms: 0f);
        var composite = ArenaBounds.CreateComposite(outer, [hole]);

        // Interior point inside the polygon hole must be pushed outside the hole with player edge inset clearance.
        var interiorPoint = new Vector2(1.5f, 0.5f);
        var clamped = composite.ClampInside(interiorPoint, applyPlayerInset: true, extraMargin: 0f);
        Assert.True(
            hole.SignedDistanceInside(clamped, applyPlayerInset: false, extraMargin: 0f) <= -0.49f,
            $"Expected clamped point {clamped} to be pushed outside polygon hole with inset margin.");
        Assert.True(composite.ContainsWalkable(clamped, nowSec: 0f));

        // Direct ProjectToBoundary on an interior point of a convex polygon must move it onto the perimeter.
        var projected = hole.ProjectToBoundary(Vector2.Zero, applyPlayerInset: false, extraMargin: 0f);
        Assert.InRange(MathF.Abs(hole.SignedDistanceInside(projected, applyPlayerInset: false, extraMargin: 0f)), 0f, 0.01f);
    }

    [Fact]
    public void CombinatorialSlotSolverSelectsEligibleMembersAndSelfWhenSlotCountLessThanParty()
    {
        var slots = default(SlotCandidateBuffer8);
        for (byte i = 0; i < 4; i++)
        {
            slots[i] = new SlotCandidateSpec
            {
                SlotIndex = i,
                AnchorXZ = new Vector2(i * 4f, 0f),
                CoreRadiusYalms = 1.5f,
                AllowedPositions = PartyPositionMask.All
            };
        }

        var rule = new SlotAssignmentSpec
        {
            RuleId = 9001u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 4,
            ResolveAtSec = 10f,
            Slots = slots,
            AllowedPartyMask = new PartyBitMask(0xF0UL) // Only party slots 4..7 are eligible.
        };

        SlotMemberState[] party =
        [
            new() { EntityId = 1UL, PartySlotIndex = 0, PositionXZ = new Vector2(0f, 0f), IsAlive = true, Role = JobRole.Tank },
            new() { EntityId = 2UL, PartySlotIndex = 1, PositionXZ = new Vector2(4f, 0f), IsAlive = true, Role = JobRole.Tank },
            new() { EntityId = 3UL, PartySlotIndex = 2, PositionXZ = new Vector2(8f, 0f), IsAlive = true, Role = JobRole.Healer },
            new() { EntityId = 4UL, PartySlotIndex = 3, PositionXZ = new Vector2(12f, 0f), IsAlive = true, Role = JobRole.Healer },
            new() { EntityId = 5UL, PartySlotIndex = 4, PositionXZ = new Vector2(0f, 1f), IsAlive = true, Role = JobRole.MeleeDps },
            new() { EntityId = 6UL, PartySlotIndex = 5, PositionXZ = new Vector2(4f, 1f), IsAlive = true, Role = JobRole.MeleeDps },
            new() { EntityId = 7UL, PartySlotIndex = 6, PositionXZ = new Vector2(8f, 1f), IsAlive = true, Role = JobRole.RangedDps },
            new() { EntityId = 8UL, PartySlotIndex = 7, PositionXZ = new Vector2(12f, 1f), IsAlive = true, IsSelf = true, Role = JobRole.MagicDps }
        ];

        var solver = new CombinatorialSlotSolver();
        var result = solver.Solve(in rule, DutyStrategyRuntime.Default, party, nowSec: 0f);

        Assert.InRange(result.SelfSlotIndex, 0, 3);
        Assert.Equal(3, result.SelfSlotIndex);
        Assert.True(result.TotalCost < 100f, $"Expected eligible party slots 4..7 without penalty, got TotalCost={result.TotalCost}.");
    }

    [Fact]
    public void TowersPerTowerForbiddenMaskKeepsSelfEligibleForOtherTowers()
    {
        var module = new TestEncounterModule();
        var towers = new Towers(module, actionId: 777u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1);

        // Self (slot 0) is forbidden from tower 0 only; towers 1 and 2 remain soakable.
        towers.AddTower(new TowerSpec
        {
            SourceEntityId = 10UL,
            PosXZ = new Vector2(-8f, 0f),
            RadiusYalms = 3f,
            MinSoakers = 1,
            MaxSoakers = 1,
            ForbiddenSoakers = PartyBitMask.FromSlot(0),
            ResolveAtSec = 10f
        });
        towers.AddTower(new TowerSpec
        {
            SourceEntityId = 11UL,
            PosXZ = new Vector2(0f, 0f),
            RadiusYalms = 3f,
            MinSoakers = 1,
            MaxSoakers = 1,
            ForbiddenSoakers = PartyBitMask.Empty,
            ResolveAtSec = 10f
        });
        towers.AddTower(new TowerSpec
        {
            SourceEntityId = 12UL,
            PosXZ = new Vector2(8f, 0f),
            RadiusYalms = 3f,
            MinSoakers = 1,
            MaxSoakers = 1,
            ForbiddenSoakers = PartyBitMask.Empty,
            ResolveAtSec = 10f
        });

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 1f, PlayerSlot = 0, RunState = module.RunState };
        towers.Emit(in world, sink);

        var assignment = Assert.Single(sink.SlotAssignments);
        Assert.True(assignment.AllowedPartyMask.Has(0));
        Assert.True(assignment.Slots[0].ForbiddenPartyMask.Has(0));
        Assert.False(assignment.Slots[1].ForbiddenPartyMask.Has(0));
        Assert.False(assignment.Slots[2].ForbiddenPartyMask.Has(0));

        // Hazard is emitted only for the tower forbidding self.
        var hazard = Assert.Single(sink.Hazards);
        Assert.Equal(new Vector2(-8f, 0f), hazard.OriginXZ);

        // When forbidden from ALL towers, global AllowedPartyMask excludes self.
        var allForbiddenModule = new TestEncounterModule();
        var allForbiddenTowers = new Towers(allForbiddenModule, actionId: 778u, defaultRadiusYalms: 3f);
        allForbiddenTowers.AddTower(new TowerSpec { SourceEntityId = 20UL, PosXZ = new Vector2(-4f, 0f), RadiusYalms = 3f, ForbiddenSoakers = PartyBitMask.FromSlot(0), ResolveAtSec = 10f });
        allForbiddenTowers.AddTower(new TowerSpec { SourceEntityId = 21UL, PosXZ = new Vector2(4f, 0f), RadiusYalms = 3f, ForbiddenSoakers = PartyBitMask.FromSlot(0), ResolveAtSec = 10f });

        sink.Clear();
        allForbiddenTowers.Emit(in world, sink);
        Assert.False(Assert.Single(sink.SlotAssignments).AllowedPartyMask.Has(0));
    }

    [Theory]
    [InlineData(float.NaN, 0f, 10f)]
    [InlineData(float.PositiveInfinity, 0f, 10f)]
    [InlineData(float.NegativeInfinity, 0f, 10f)]
    [InlineData(0f, float.NaN, 10f)]
    [InlineData(0f, 0f, float.NaN)]
    [InlineData(0f, 0f, float.PositiveInfinity)]
    public void KnockbackPreImageRejectsNaNAndInfinityInsteadOfReportingSafe(float originX, float originZ, float distanceYalms)
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var kb = KnockbackPreImage.CreateRadial(new Vector2(originX, originZ), distanceYalms, impactSec: 5f);

        var safety = KnockbackPreImage.EvaluateLandingSafety(
            in kb,
            originPlayerPos: new Vector2(5f, 0f),
            in arena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec: 1.0,
            out _,
            out _);

        Assert.NotEqual(KnockbackLandingSafety.Safe, safety);
        Assert.Equal(KnockbackLandingSafety.AmbiguousOrigin, safety);
    }

    [Fact]
    public void ExplicitZeroZeroCastLocationIsPreservedInsteadOfSnappingToCaster()
    {
        const ulong bossId = 0x100UL;
        var boss = new EncounterActor { EntityId = bossId, PositionYalms = new Vector3(15f, 0f, 0f), IsHostile = true };
        var sink = new RecordingMechanicSink();

        // Voidzone respects ActorCastInfo.HasLocation == true for (0, 0) while falling back when false.
        var module = new TestEncounterModule();
        var voidzone = new Voidzone(module, radiusYalms: 4f, dropActionId: 777u, dropDurationSec: 20f);
        var explicitZero = new ActorCastInfo { ActionId = 777u, LocationXZ = Vector2.Zero, HasLocation = true };
        voidzone.OnEventCast(in boss, in explicitZero, nowSec: 1f);
        sink.Clear();
        var wzWorld = new EncounterWorldView { NowSec = 2f, RunState = module.RunState };
        voidzone.Emit(in wzWorld, sink);
        Assert.Equal(Vector2.Zero, Assert.Single(sink.Hazards).OriginXZ);
    }

    private sealed class VoidzoneRegressionModule : EncounterModule
    {
        public VoidzoneRegressionModule(float radius, uint entityDataId, uint dropActionId, ushort despawnState = 7)
            : base(ArenaBoundsSpec.Circle(Vector2.Zero, 40f))
        {
            ActivatePersistentComponent(new VoidzoneComponent(
                this, radiusYalms: radius, entityDataId: entityDataId, dropActionId: dropActionId,
                dropDurationSec: 20f, despawnEventState: despawnState));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void ActionEffectPropagatesHasLocationForExplicitCoordinatesAndFallbackWhenNull()
    {
        var module = new VoidzoneRegressionModule(radius: 4f, entityDataId: 0u, dropActionId: 36460u);
        var tracker = new EncounterWorldTracker();
        var sink = new RecordingMechanicSink();

        var boss = new EntitySnapshot(
            0x4000_0010UL, 0x4185u, CombatEntityCategory.Hostile, new Vector3(15f, 0f, -12f), 5f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1208u, 1UL),
            Entities = new[] { boss },
            Events = new CombatEventBatch(
                9_984L,
                10_000L,
                new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, boss.ObjectId, 36460u, 10_000L, 1, 1) { EffectPositionYalms = Vector3.Zero },
                    new(CombatEventKind.ActionEffect, boss.ObjectId, 36460u, 10_000L, 1, 2) { EffectPositionYalms = new Vector3(-92f, 0f, -180f) },
                    new(CombatEventKind.ActionEffect, boss.ObjectId, 36460u, 10_000L, 1, 3) { EffectPositionYalms = null }
                })
        };

        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.Clear();
        module.Update(in world);
        module.Emit(in world, sink);

        Assert.Equal(3, sink.Hazards.Count);
        Assert.Equal(Vector2.Zero, sink.Hazards[0].OriginXZ);
        Assert.Equal(new Vector2(-92f, -180f), sink.Hazards[1].OriginXZ);
        Assert.Equal(new Vector2(15f, -12f), sink.Hazards[2].OriginXZ);
    }

    [Fact]
    public void VoidzoneTracksSentinelEventObjsAndLiveActorEventState7WithZeroAllocation()
    {
        var module = new VoidzoneRegressionModule(radius: 4f, entityDataId: 0x1E9E3Cu, dropActionId: 0u, despawnState: 7);
        var tracker = new EncounterWorldTracker();
        var sink = new RecordingMechanicSink();

        var eobj1 = new EntitySnapshot(
            0xE0000000UL, 0x1E9E3Cu, CombatEntityCategory.Friendly, new Vector3(-10f, 0f, -5f), 0.5f, 0f,
            false, false, null, null, false, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };
        var eobj2 = eobj1 with { PositionYalms = new Vector3(8f, 0f, 6f) };
        var liveActor = new EntitySnapshot(
            0x4000_0100UL, 0x1E9E3Cu, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 3f), 1f, 0f,
            false, false, null, null, false, true, false, true, 100u, 100u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            EventState = 0
        };

        var f1 = new CombatFrame { Header = new CombatFrameHeader(1_000L, 1208u, 1UL), Entities = new[] { eobj1, eobj2, liveActor } };
        var w1 = tracker.ProcessFrame(in f1, activeModule: module);
        sink.Clear();
        module.Update(in w1);
        module.Emit(in w1, sink);
        Assert.Equal(3, sink.Hazards.Count);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
        {
            sink.Clear();
            module.Update(in w1);
            module.Emit(in w1, sink);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        var f2 = new CombatFrame
        {
            Header = new CombatFrameHeader(2_000L, 1208u, 1UL),
            Entities = new[] { eobj1 with { EventState = 7 }, eobj2, liveActor with { EventState = 7 } }
        };
        var w2 = tracker.ProcessFrame(in f2, activeModule: module);
        sink.Clear();
        module.Update(in w2);
        module.Emit(in w2, sink);

        Assert.Single(sink.Hazards);
        Assert.Equal(new Vector2(8f, 6f), sink.Hazards[0].OriginXZ);

        var f3 = new CombatFrame { Header = new CombatFrameHeader(3_000L, 1208u, 1UL), Entities = Array.Empty<EntitySnapshot>() };
        var w3 = tracker.ProcessFrame(in f3, activeModule: module);
        sink.Clear();
        module.Update(in w3);
        module.Emit(in w3, sink);
        Assert.Empty(sink.Hazards);
    }
}
