using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Regression tests for EncounterModule lifetime/pool expansion, Towers, Voidzone, Knockback, Polygon SDF,
// TargetPartyMask preservation, and EncounterWorldTracker MaxStatuses=512 & relative timestamp precision.
public sealed class EncounterModuleAndComponentsTests
{
    private sealed class PersistentMarkerComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
    }

    private sealed class StageScopedMarkerComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.StageScoped;
    }

    [Fact]
    public void PhaseTransitionPreservesPersistentComponentsAndDropsStageScopedComponents()
    {
        var module = new TestEncounterModule();
        module.StateMachine.Start(module, nowSec: 0f);
        var persistent = module.ActivateComponent(new PersistentMarkerComponent(module));
        var staged = module.ActivateComponent(new StageScopedMarkerComponent(module));

        Assert.Equal(1, module.PersistentComponentCount);
        Assert.Equal(1, module.StageComponentCount);

        module.StateMachine.ForcePhase("P2", module, nowSec: 10f);

        Assert.True(persistent.IsActive);
        Assert.False(staged.IsActive);
        Assert.Equal(1, module.PersistentComponentCount);
        Assert.Equal(0, module.StageComponentCount);
        Assert.NotNull(module.FindComponent<PersistentMarkerComponent>());
        Assert.Null(module.FindComponent<StageScopedMarkerComponent>());
    }

    [Fact]
    public void ComponentPoolExpandsBeyond64WithWarningAndThrowsAtHardLimitInsteadOfDropping()
    {
        var module = new TestEncounterModule();
        var warnings = new List<string>();
        module.ComponentPoolWarning += (pool, cap) => warnings.Add($"{pool}:{cap}");

        // Exceed default pool (32) and old silent cap (64) by registering 70 stage components.
        for (var i = 0; i < 70; i++)
            module.ActivateStageComponent(new StageScopedMarkerComponent(module));

        Assert.Equal(70, module.StageComponentCount);
        Assert.NotEmpty(warnings);

        // Registering past HardPoolCapacityLimit (256) must throw explicitly, never silently drop.
        Assert.Throws<InvalidOperationException>(() =>
        {
            for (var i = 70; i <= EncounterModule.HardPoolCapacityLimit + 1; i++)
                module.ActivateStageComponent(new StageScopedMarkerComponent(module));
        });
    }

    [Fact]
    public void TowersCastFinishedRemovesOnlyMatchingTowerAndMultiTowerEmitsOnlySlotAssignment()
    {
        var module = new TestEncounterModule();
        var towers = new Towers(module, actionId: 5001u, defaultRadiusYalms: 3f, stageIndex: 3);
        var sink = new RecordingMechanicSink();

        var casterA = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(-8f, 0f, 0f) };
        var casterB = new EncounterActor { EntityId = 102UL, PositionYalms = new Vector3(8f, 0f, 0f) };
        var castInfo = new ActorCastInfo { ActionId = 5001u, EndSec = 10f };

        towers.OnCastStarted(in casterA, in castInfo, nowSec: 2f);
        towers.OnCastStarted(in casterB, in castInfo, nowSec: 2f);
        Assert.Equal(2, towers.TowerCount);

        var world = new EncounterWorldView
        {
            NowSec = 3f,
            PlayerSlot = 0,
            RunState = module.RunState
        };

        // Multi-tower must emit SlotAssignment with real StageIndex=3 and NO competing SoakDisk goal.
        towers.Emit(in world, sink);
        Assert.Empty(sink.Goals);
        var slotSpec = Assert.Single(sink.SlotAssignments);
        Assert.Equal((byte)3, slotSpec.StageIndex);
        Assert.Equal((byte)2, slotSpec.SlotCount);
        Assert.Equal(PartyBitMask.All8, slotSpec.AllowedPartyMask);

        // Finishing casterA must remove ONLY tower A, keeping tower B alive.
        towers.OnCastFinished(in casterA, in castInfo, nowSec: 4f);
        Assert.Equal(1, towers.TowerCount);

        sink.Clear();
        towers.Emit(in world, sink);
        Assert.Empty(sink.SlotAssignments);
        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.SoakDisk, goal.Kind);
        Assert.Equal(new Vector2(8f, 0f), goal.TargetXZ);
        Assert.Equal(PartyBitMask.All8, goal.TargetPartyMask);
    }

    [Fact]
    public void VoidzoneFallsBackToCasterPositionWhenCastLocationIsZero()
    {
        var module = new TestEncounterModule();
        var voidzone = new Voidzone(module, radiusYalms: 4f, dropActionId: 777u, dropDurationSec: 20f);
        var caster = new EncounterActor { EntityId = 55UL, PositionYalms = new Vector3(11f, 0f, -7f) };
        var cast = new ActorCastInfo { ActionId = 777u, LocationXZ = Vector2.Zero };

        voidzone.OnEventCast(in caster, in cast, nowSec: 1f);
        Assert.Equal(1, voidzone.ZoneCount);

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 2f, RunState = module.RunState };
        voidzone.Emit(in world, sink);

        var hazard = Assert.Single(sink.Hazards);
        Assert.Equal(new Vector2(11f, -7f), hazard.OriginXZ);
        Assert.Equal(4f, hazard.Param1);
    }

    [Fact]
    public void KnockbackPreservesDirectionalVsRadialSemanticsAndTargetPartyMask()
    {
        var module = new TestEncounterModule();
        var caster = new EncounterActor { EntityId = 10UL, PositionYalms = Vector3.Zero };
        var cast = new ActorCastInfo { ActionId = 8001u, LocationXZ = Vector2.Zero, RotationRad = MathF.PI * 0.5f, EndSec = 8f };
        var world = new EncounterWorldView { NowSec = 2f, RunState = module.RunState };
        var sink = new RecordingMechanicSink();

        var directional = new Knockback(module, actionId: 8001u, distanceYalms: 15f, isRadial: false, fixedDirectionRad: 1.25f);
        directional.OnCastStarted(in caster, in cast, nowSec: 1f);
        directional.Emit(in world, sink);
        var dirKb = Assert.Single(sink.Kinematics);
        Assert.False(dirKb.IsRadial);
        Assert.Equal(1.25f, dirKb.DirectionRad);
        Assert.Equal(PartyBitMask.All8, dirKb.TargetPartyMask);

        sink.Clear();
        var radial = new Knockback(module, actionId: 8001u, distanceYalms: 12f, isRadial: true);
        radial.OnCastStarted(in caster, in cast, nowSec: 1f);
        radial.Emit(in world, sink);
        var radKb = Assert.Single(sink.Kinematics);
        Assert.True(radKb.IsRadial);
        Assert.Equal(12f, radKb.DistanceYalms);
    }

    [Fact]
    public void PolygonHazardUsesExactPolygonSdfNotBoundingCircle()
    {
        // L-shaped concave polygon: bounding circle contains (8, 8), but the polygon itself does NOT!
        ReadOnlySpan<Vector2> concave =
        [
            new Vector2(0f, 0f),
            new Vector2(10f, 0f),
            new Vector2(10f, 3f),
            new Vector2(3f, 3f),
            new Vector2(3f, 10f),
            new Vector2(0f, 10f)
        ];

        var hazard = HazardPrimitive.CreatePolygon(concave, startSec: 0f, endSec: 5f, id: 42u);
        Assert.Equal(HazardKind.Polygon, hazard.Kind);
        Assert.Equal((byte)6, hazard.VertexCount);

        // Inside bottom arm -> negative signed distance (inside hazard).
        Assert.True(hazard.SignedDistance(new Vector2(5f, 1.5f)) < 0f);
        // Inside concave cutout (8, 8) -> positive signed distance (SAFE), unlike bounding circle!
        Assert.True(hazard.SignedDistance(new Vector2(8f, 8f)) > 0f);
    }

    [Fact]
    public void FallbackHullKeepsAll64ConvexVerticesWithoutRepeatingTheStart()
    {
        var patch = new RollingWalkablePatch { HasNavexSupport = false };
        var points = new Vector2[64];
        for (var i = 0; i < points.Length; i++)
            points[i] = new Vector2(i, i * i);

        Assert.Equal(points.Length, patch.UpdateFallbackEntityHull(points, 0f));
        foreach (var point in points)
            Assert.True(patch.FallbackHullVertices.Contains(point));
        Assert.True(patch.ContainsWalkable(new Vector2(1f, 5f), 0f));
        Assert.False(patch.ContainsWalkable(new Vector2(1f, 0f), 0f));
    }

    [Fact]
    public void RollingPatchKeepsOverlappingCellsAndOnlyProbesUnknownCellsAfterShift()
    {
        var patch = new RollingWalkablePatch();
        patch.UpdateAnchor(Vector2.Zero, 1);
        var blocked = patch.GetCellCenter(8, 8);
        patch.MarkBlockedAt(blocked);
        patch.UpdateAnchor(new Vector2(RollingWalkablePatch.CellSizeYalms, 0f), 1);

        Assert.Equal(WalkableCellState.Blocked, patch.GetCellState(blocked));
        var focus = patch.GetCellCenter(RollingWalkablePatch.GridSide - 1, 8);
        var probes = new Vector2[RollingWalkablePatch.CellCount + 1];
        var count = patch.CollectDirtyProbeCells(focus, probes, int.MaxValue);
        Assert.Equal(RollingWalkablePatch.CellCount - 1, count);
        Assert.Equal(focus, probes[0]);
        Assert.False(probes.AsSpan(0, count).Contains(blocked));
    }

    [Fact]
    public void EncounterWorldTrackerSupports512StatusesAndUsesRelativeTimestamps()
    {
        var tracker = new EncounterWorldTracker();
        var statuses = new StatusSnapshot[512];
        for (var i = 0; i < statuses.Length; i++)
            statuses[i] = new StatusSnapshot(TargetObjectId: 1UL, StatusId: (uint)(1000 + i), Stacks: 1, RemainingMs: 10_000, SourceObjectId: 2UL);

        const long hugeOriginMs = 10_000_000_000L; // > 115 days uptime would wreck raw float32 seconds.
        var frame1 = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = hugeOriginMs },
            Player = new PlayerSnapshot(1UL, JobId.Warrior, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000),
            Statuses = statuses
        };
        var frame2 = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = hugeOriginMs + 16L },
            Player = new PlayerSnapshot(1UL, JobId.Warrior, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000),
            Statuses = statuses
        };

        var view1 = tracker.ProcessFrame(in frame1, activeModule: null);
        Assert.Equal(512, view1.Statuses.Length);
        Assert.False(tracker.LastStatusOverflowed);
        Assert.Equal(0f, view1.NowSec);

        var view2 = tracker.ProcessFrame(in frame2, activeModule: null);
        Assert.InRange(view2.NowSec, 0.0159f, 0.0161f);
        Assert.InRange(view2.DeltaSec, 0.0159f, 0.0161f);
    }
}
