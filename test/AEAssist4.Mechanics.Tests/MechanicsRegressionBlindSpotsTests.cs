using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Targeted regression tests for AEAssist4.Mechanics audit blind spots (MECH-001, MECH-004, MECH-009, MECH-011, MECH-012).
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
        // 1. DeclarativeEncounterEngine preserves explicit (0, 0) EffectPositionYalms when caster stands at (15, 0).
        const ulong bossId = 0x100UL;
        var doc = new DutyMechanicsDocument
        {
            DutyKey = "zero_origin_blindspot",
            TerritoryId = 9998u,
            DefaultArena = new ArenaBoundsDto { Shape = ArenaShape.Circle, CenterX = 0f, CenterZ = 0f, HalfWidthOrRadius = 25f },
            Stages =
            [
                new MechanicStageDef
                {
                    StageId = "P1",
                    Rules =
                    [
                        new MechanicRuleDef
                        {
                            RuleId = "circle_at_zero",
                            Trigger = new MechanicTriggerDef { Kind = MechanicTriggerKind.CastStarted, Id = 9001u },
                            Action = MechanicActionKind.Hazard,
                            Shape = MechanicShapeKind.Circle,
                            OriginSource = MechanicOriginSource.CastLocation,
                            Param1 = 4f,
                            DurationSec = 5f
                        }
                    ]
                }
            ]
        };

        var engine = new DeclarativeEncounterEngine(doc);
        var sink = new RecordingMechanicSink();
        var boss = new EncounterActor { EntityId = bossId, PositionYalms = new Vector3(15f, 0f, 0f), IsHostile = true };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1_000L, TerritoryId = 9998u },
            Events = new CombatEventBatch
            {
                Events = new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, bossId, 9001u, 1_000L, 1, 1)
                    {
                        EffectPositionYalms = Vector3.Zero
                    }
                }
            }
        };
        var world = new EncounterWorldView { NowSec = 1f, TerritoryId = 9998u, Actors = [boss], RunState = new EncounterRunState() };

        sink.Clear();
        engine.ProcessFrame(in frame, in world);
        engine.Emit(in world, sink);
        var declHazard = Assert.Single(sink.Hazards);
        Assert.Equal(Vector2.Zero, declHazard.OriginXZ);

        // 2. Voidzone respects ActorCastInfo.HasLocation == true for (0, 0) while falling back when false.
        var module = new TestEncounterModule();
        var voidzone = new Voidzone(module, radiusYalms: 4f, dropActionId: 777u, dropDurationSec: 20f);
        var explicitZero = new ActorCastInfo { ActionId = 777u, LocationXZ = Vector2.Zero, HasLocation = true };
        voidzone.OnEventCast(in boss, in explicitZero, nowSec: 1f);
        sink.Clear();
        var wzWorld = new EncounterWorldView { NowSec = 2f, RunState = module.RunState };
        voidzone.Emit(in wzWorld, sink);
        Assert.Equal(Vector2.Zero, Assert.Single(sink.Hazards).OriginXZ);
    }
}
