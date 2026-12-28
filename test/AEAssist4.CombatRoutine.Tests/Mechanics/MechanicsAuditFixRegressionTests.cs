using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 跨副本机制组件与引擎回归测试：覆盖 EventObj/移动实体 Voidzone 实时追踪与去重、
/// AddsPriorityComponent 优先目标、MaxEngineOwnedActionIds 扩容、径向吸引安全逆像以及头标按 ID 抑制。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class MechanicsAuditFixRegressionTests
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong AllyId = 1073781916UL;
    private const ulong BossId = 1073782428UL;

    private static CombatFrame MakeFrame(long sampledAtMs, uint territoryId, EntitySnapshot[] entities, params CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader { SampledAtMs = sampledAtMs, TerritoryId = territoryId, RuntimeSessionId = 1UL },
        Encounter = new EncounterSnapshot { TerritoryId = territoryId },
        Player = new PlayerSnapshot(
            LocalPlayerId, JobId.Bard, 100, new Vector3(0f, 0f, 0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u,
            IsDead: false, InCombat: true, IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            CurrentTargetObjectId: BossId)
        {
            HitboxRadiusYalms = 0.5f
        },
        Entities = entities,
        Events = events.Length > 0
            ? new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
            : default
    };

    private sealed class VoidzoneMod : EncounterModule
    {
        public VoidzoneMod(float radius, uint entityDataId, uint dropActionId, ushort despawnState = 7)
            : base(ArenaBoundsSpec.Circle(Vector2.Zero, 30f))
        {
            ActivatePersistentComponent(new VoidzoneComponent(
                this, radiusYalms: radius, entityDataId: entityDataId, dropActionId: dropActionId,
                dropDurationSec: 24f, despawnEventState: despawnState));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void EventObjVoidzoneSpawnsTracksAndDespawnsOnEventState7WithZeroAllocation()
    {
        var module = new VoidzoneMod(radius: 4f, entityDataId: 0x1E9E3Cu, dropActionId: 36460u, despawnState: 7);
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var puddlePos1 = new Vector3(-92f, -120f, -185f);
        var puddlePos2 = new Vector3(-84f, -120f, -176f);
        var bossSnap = new EntitySnapshot(
            BossId, 0x4185u, CombatEntityCategory.Hostile, new Vector3(-88f, -120f, -180f), 8.4f, 0f,
            false, true, 36460u, 4200L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastTotalMs = 4200L
        };

        var eobj1 = new EntitySnapshot(
            0xE0000000UL, 0x1E9E3Cu, CombatEntityCategory.Friendly, puddlePos1, 0.5f, 0f,
            false, false, null, null, false, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };
        var eobj2 = new EntitySnapshot(
            0xE0000000UL, 0x1E9E3Cu, CombatEntityCategory.Friendly, puddlePos2, 0.5f, 0f,
            false, false, null, null, false, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };

        var fLive = MakeFrame(14_200L, 1208u, [bossSnap, eobj1, eobj2]);
        var wLive = tracker.ProcessFrame(in fLive, activeModule: module);
        sink.BeginFrame(wLive.NowSec);
        module.Update(in wLive);
        module.Emit(in wLive, sink);
        Assert.Equal(2, sink.Hazards.Length);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
        {
            sink.BeginFrame(wLive.NowSec);
            module.Update(in wLive);
            module.Emit(in wLive, sink);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        var eobj1Despawn = eobj1 with { EventState = 7 };
        var fDespawn = MakeFrame(20_000L, 1208u, [bossSnap, eobj1Despawn, eobj2]);
        var wDespawn = tracker.ProcessFrame(in fDespawn, activeModule: module);
        sink.BeginFrame(wDespawn.NowSec);
        module.Update(in wDespawn);
        module.Emit(in wDespawn, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(puddlePos2.X, puddlePos2.Z), sink.Hazards[0].Origin);
    }

    [Fact]
    public void EncounterWorldTrackerSkipsSentinelEventObjDiffTrackingWithoutDroppingActors()
    {
        var tracker = new EncounterWorldTracker();
        var module = new SentinelSpyEncounterModule();
        var eobjActive = new EntitySnapshot(
            0xE0000000UL, 0x1E9E3Cu, CombatEntityCategory.Friendly, new Vector3(-92f, 0f, -185f), 0.5f, 0f,
            false, false, null, null, false, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };
        var eobjDespawned = eobjActive with { PositionYalms = new Vector3(-84f, 0f, -176f), EventState = 7 };

        var f1 = MakeFrame(1_000L, 1208u, [eobjActive, eobjDespawned]);
        var w1 = tracker.ProcessFrame(in f1, module);
        var f2 = MakeFrame(1_016L, 1208u, [eobjActive, eobjDespawned]);
        var w2 = tracker.ProcessFrame(in f2, module);

        Assert.Equal(2, w1.Actors.Length);
        Assert.Equal(2, w2.Actors.Length);
        Assert.Equal(0, tracker.TrackedCount);
        Assert.Equal(0, module.Spy.EventStateChangeCount);
    }

    private sealed class SentinelSpyEncounterModule : EncounterModule
    {
        public EventStateSpyComponent Spy { get; }

        public SentinelSpyEncounterModule()
            : base(ArenaBoundsSpec.Circle(Vector2.Zero, 30f))
        {
            Spy = ActivatePersistentComponent(new EventStateSpyComponent(this));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var builder = new EncounterStateMachineBuilder();
            builder.Phase("P1", b => b.Timeout(1u, 999f, "idle"));
            return builder.Build();
        }
    }

    private sealed class EventStateSpyComponent(EncounterModule module) : EncounterComponent(module)
    {
        public int EventStateChangeCount { get; private set; }

        public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec) =>
            EventStateChangeCount++;
    }

    [Fact]
    public void MovingActorVoidzoneTracksLivePositionAndClearsWhenActorDespawns()
    {
        var module = new VoidzoneMod(radius: 5f, entityDataId: 0x4160u, dropActionId: 0u, despawnState: 7);
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var wind1 = new EntitySnapshot(
            0x4000_0100UL, 0x4160u, CombatEntityCategory.Hostile, new Vector3(-48f, 0f, -190f), 1f, 0f,
            false, false, null, null, false, true, false, true, 100u, 100u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            EventState = 0
        };

        var f1 = MakeFrame(1_000L, 1193u, [wind1]);
        var w1 = tracker.ProcessFrame(in f1, activeModule: module);
        sink.BeginFrame(w1.NowSec);
        module.Update(in w1);
        module.Emit(in w1, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(-48f, -190f), sink.Hazards[0].Origin);
        Assert.Equal(5f, sink.Hazards[0].Param1);
        var initialId = sink.Hazards[0].Id;

        var windMoved = wind1 with { PositionYalms = new Vector3(-42f, 0f, -186f) };
        var f2 = MakeFrame(1_500L, 1193u, [windMoved]);
        var w2 = tracker.ProcessFrame(in f2, activeModule: module);
        sink.BeginFrame(w2.NowSec);
        module.Update(in w2);
        module.Emit(in w2, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(-42f, -186f), sink.Hazards[0].Origin);
        Assert.Equal(initialId, sink.Hazards[0].Id);

        var windGone = windMoved with { EventState = 7 };
        var f3 = MakeFrame(2_000L, 1193u, [windGone]);
        var w3 = tracker.ProcessFrame(in f3, activeModule: module);
        sink.BeginFrame(w3.NowSec);
        module.Update(in w3);
        module.Emit(in w3, sink);
        Assert.Equal(0, sink.Hazards.Length);
    }

    private sealed class PriorityAddModule : EncounterModule
    {
        public const uint AddDataId = 0x1001u;

        public PriorityAddModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 30f))
        {
            ActivatePersistentComponent(new AddsPriorityComponent(this, [AddDataId]));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void AddsPriorityComponentEmitsForAliveHostileAddAndIgnoresDeadOrUntargetable()
    {
        var module = new PriorityAddModule();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var aliveAdd = new EntitySnapshot(
            0x4000_0500UL, PriorityAddModule.AddDataId, CombatEntityCategory.Hostile, new Vector3(10f, 0f, 10f), 1f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            10_000u, 10_000u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc
        };

        var fAlive = MakeFrame(1_000L, 1036u, [aliveAdd]);
        var wAlive = tracker.ProcessFrame(in fAlive, activeModule: module);
        sink.BeginFrame(wAlive.NowSec);
        module.Update(in wAlive);
        module.Emit(in wAlive, sink);

        Assert.True(sink.PriorityTarget.HasValue);
        Assert.Equal(aliveAdd.ObjectId, sink.PriorityTarget!.Value.EntityId);
        Assert.Equal(PriorityAddModule.AddDataId, sink.PriorityTarget.Value.DataId);
        Assert.Equal(PriorityTargetKind.FocusAdd, sink.PriorityTarget.Value.Kind);

        var deadAdd = aliveAdd with { IsDead = true, CurrentHp = 0u };
        var untargetableAdd = aliveAdd with { ObjectId = 0x4000_0501UL, IsTargetable = false };
        var fInactive = MakeFrame(2_000L, 1036u, [deadAdd, untargetableAdd]);
        var wInactive = tracker.ProcessFrame(in fInactive, activeModule: module);
        sink.BeginFrame(wInactive.NowSec);
        module.Update(in wInactive);
        module.Emit(in wInactive, sink);

        Assert.False(sink.PriorityTarget.HasValue);
    }

    [Fact]
    public void MaxEngineOwnedActionIdsSupports256EntriesWithoutTruncation()
    {
        Assert.True(EncounterMechanicSink.MaxEngineOwnedActionIds >= 256);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(0f);

        for (uint i = 1; i <= 200; i++)
            sink.RegisterOwnedActionId(10000u + i);
        Assert.Equal(200, sink.EngineOwnedActionIds.Length);
    }

    [Fact]
    public void RadialDrawInKnockbackClampsLandingAtOriginAndNeverOverflowsPreImage()
    {
        var origin = new Vector2(100f, 100f);
        var arena = ArenaBounds.CreateCircle(origin, 20f);
        var drawIn = KnockbackPreImage.CreateRadial(origin, -50f, impactSec: 5f);

        var launch = new Vector2(112f, 100f);
        var landing = drawIn.ComputeLandingPoint(launch);
        Assert.Equal(origin, landing);

        var sdf = drawIn.SignedDistanceToSafePreImage(launch, in arena);
        Assert.True(sdf > 15f, $"Expected positive safe SDF inside arena for draw-in, got {sdf}.");
        var projected = drawIn.ProjectToSafeLaunchPoint(launch, in arena);
        Assert.True(arena.ContainsWalkable(projected, 0f));

        var prim = drawIn.ToHazardPrimitive(in arena);
        Assert.True(prim.SignedDistance(launch) > 15f);
    }

    [Fact]
    public void StackIconHeadmarkerSuppressionPreventsAutoHazardSensorSelfSabotage()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(5f);
        sink.RegisterOwnedHeadmarkerId(62u);

        var ally = new EntitySnapshot(
            AllyId, 0u, CombatEntityCategory.PartyMember, new Vector3(5f, 0f, 5f), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null);
        var frame = MakeFrame(
            5_000L, 823u, [ally],
            new CombatEvent(CombatEventKind.Headmarker, AllyId, 62u, 5_000L, 1, 1, TargetObjectId: AllyId));

        var sensor = new AutoHazardSensor(new MockMemApiData());
        Span<HazardPrimitive> sensed = new HazardPrimitive[16];
        var sensedCount = sensor.SenseHazards(
            in frame, sensed, Span<HazardMetadata>.Empty, nowSec: 5f,
            suppressGenericEventHazards: false,
            engineOwnedActionIds: sink.EngineOwnedActionIds,
            engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds);

        Assert.Equal(0, sensedCount);
    }
}
