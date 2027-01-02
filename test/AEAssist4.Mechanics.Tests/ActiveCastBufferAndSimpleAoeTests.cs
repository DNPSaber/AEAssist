using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 覆盖 ActiveCastBuffer 零分配增删查裁剪、SimpleAoeComponent 多动作 ID 归属与匹配，
/// 以及 EncounterWorldTracker / Gaze 对 RawCastEndSec 与 EndSec 的显式分离契约。
/// </summary>
public sealed class ActiveCastBufferAndSimpleAoeTests
{
    private struct TestPayload
    {
        public int Tag;
    }

    private sealed class CastSpyComponent : EncounterComponent
    {
        public ActorCastInfo LastCastStarted;
        public int CastStartedCount;

        public CastSpyComponent(EncounterModule module) : base(module) { }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            LastCastStarted = cast;
            CastStartedCount++;
        }
    }

    private static EncounterWorldView BuildWorld(
        EncounterModule module,
        float nowSec,
        in EncounterActor self,
        EncounterActor[] party,
        EncounterActor[] actors) =>
        new()
        {
            NowSec = nowSec,
            Player = self,
            PlayerSlot = self.PartySlot,
            PrimaryBoss = actors.Length > 0 ? actors[0] : default,
            HasPrimaryBoss = actors.Length > 0,
            Party = party,
            Actors = actors,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

    [Fact]
    public void ActiveCastBuffer_SupportsAddFindRemovePreserveOrderSwapBackPruneAndZeroAlloc()
    {
        var buffer = new ActiveCastBuffer<TestPayload>(capacity: 4);
        Assert.Equal(4, buffer.Capacity);
        Assert.Equal(0, buffer.Count);

        Assert.True(buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 1, ActionId = 10, StartSec = 0f, EndSec = 2f, Payload = new TestPayload { Tag = 101 } }));
        Assert.True(buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 2, ActionId = 20, StartSec = 0f, EndSec = 5f, Payload = new TestPayload { Tag = 102 } }));
        Assert.True(buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 1, ActionId = 30, StartSec = 0f, EndSec = 6f, Payload = new TestPayload { Tag = 103 } }));
        Assert.True(buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 3, ActionId = 40, StartSec = 0f, EndSec = 8f, Payload = new TestPayload { Tag = 104 } }));
        Assert.False(buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 4, ActionId = 50, StartSec = 0f, EndSec = 9f, Payload = new TestPayload { Tag = 105 } }));

        Assert.True(buffer.TryFind(1, 30, out var idx));
        Assert.Equal(2, idx);
        Assert.True(buffer.TryFindByCaster(2, out var casterIdx));
        Assert.Equal(1, casterIdx);

        buffer.RemoveAtPreserveOrder(1);
        Assert.Equal(3, buffer.Count);
        Assert.Equal(101, buffer[0].Payload.Tag);
        Assert.Equal(103, buffer[1].Payload.Tag);
        Assert.Equal(104, buffer[2].Payload.Tag);

        buffer.RemoveAtSwapBack(0);
        Assert.Equal(2, buffer.Count);
        Assert.Equal(104, buffer[0].Payload.Tag);
        Assert.Equal(103, buffer[1].Payload.Tag);

        Assert.Equal(1, buffer.RemoveByCasterAndAction(1, 30));
        Assert.Equal(1, buffer.Count);
        Assert.Equal(104, buffer[0].Payload.Tag);

        Assert.True(buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 5, ActionId = 55, StartSec = 0f, EndSec = 1f, Payload = new TestPayload { Tag = 105 } }));
        Assert.Equal(1, buffer.PruneExpired(nowSec: 1.5f, graceSec: 0.25f));
        Assert.Equal(1, buffer.Count);
        Assert.Equal(104, buffer[0].Payload.Tag);

        buffer.Clear();
        Assert.Equal(0, buffer.Count);

        // Warm up once, then verify steady-state add/find/prune/clear performs zero managed allocations.
        buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 9, ActionId = 99, StartSec = 1f, EndSec = 2f, Payload = new TestPayload { Tag = 1 } });
        buffer.TryFind(9, 99, out _);
        buffer.PruneExpired(3f);
        buffer.Clear();

        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
        {
            buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 10, ActionId = 100, StartSec = 1f, EndSec = 2f, Payload = new TestPayload { Tag = i } });
            buffer.TryAdd(new ActiveCastSlot<TestPayload> { CasterId = 11, ActionId = 101, StartSec = 1f, EndSec = 5f, Payload = new TestPayload { Tag = i + 1 } });
            buffer.TryFind(11, 101, out _);
            buffer.TryFindByCaster(10, out _);
            buffer.RemoveByCasterAndAction(10, 100);
            buffer.PruneExpired(6f);
        }
        var afterBytes = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, afterBytes - beforeBytes);
    }

    [Fact]
    public void SimpleAoeComponent_MultiActionIds_MatchesRegistersAndTracksEachCastSeparately()
    {
        var module = new MultiAoeHostModule();
        module.ResetRun();
        var comp = module.Comp;

        Assert.Equal(1001u, comp.ActionId);
        Assert.Equal(2, comp.ActionIds.Length);
        Assert.Equal(1001u, comp.ActionIds[0]);
        Assert.Equal(1002u, comp.ActionIds[1]);
        Assert.True(comp.MatchesActionId(1001u));
        Assert.True(comp.MatchesActionId(1002u));
        Assert.False(comp.MatchesActionId(0u));
        Assert.False(comp.MatchesActionId(1003u));

        var ownedSink = new RecordingMechanicSink();
        comp.RegisterOwnedIds(ownedSink);
        Assert.Contains(1001u, ownedSink.OwnedActionIds);
        Assert.Contains(1002u, ownedSink.OwnedActionIds);
        Assert.Contains(1099u, ownedSink.OwnedActionIds);

        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = Vector3.Zero, IsHostile = true, PartySlot = -1 };
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.MagicDps, PartySlot = 0 };

        // Voidzone suppresses duplicate telegraphs for every ID owned by SimpleAoeComponent (1001u and 1002u), but not 1003u.
        var voidzone = module.SiblingVoidzone;
        voidzone.OnCastStarted(in boss, new ActorCastInfo { ActionId = 1001u, EndSec = 13.0f, LocationXZ = new Vector2(-5f, 0f), HasLocation = true }, nowSec: 10.0f);
        voidzone.OnCastStarted(in boss, new ActorCastInfo { ActionId = 1002u, EndSec = 14.0f, LocationXZ = new Vector2(5f, 0f), HasLocation = true }, nowSec: 10.1f);
        voidzone.OnCastStarted(in boss, new ActorCastInfo { ActionId = 1003u, EndSec = 15.0f, LocationXZ = new Vector2(0f, 5f), HasLocation = true }, nowSec: 10.2f);
        var vzSink = new RecordingMechanicSink();
        voidzone.Emit(BuildWorld(module, 10.5f, self, [self], [boss, self]), vzSink);
        Assert.Equal(1003u, Assert.Single(vzSink.Hazards).ActionId);

        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 1001u, EndSec = 13.0f, LocationXZ = new Vector2(-5f, 0f), HasLocation = true }, nowSec: 10.0f);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 1002u, EndSec = 14.0f, LocationXZ = new Vector2(5f, 0f), HasLocation = true }, nowSec: 10.1f);
        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 9999u, EndSec = 15.0f }, nowSec: 10.2f);
        Assert.Equal(2, comp.ActiveCount);

        var sink = new RecordingMechanicSink();
        comp.Emit(BuildWorld(module, 10.5f, self, [self], [boss, self]), sink);
        Assert.Equal(2, sink.Hazards.Count);
        Assert.Equal(1001u, sink.Hazards[0].ActionId);
        Assert.Equal(1002u, sink.Hazards[1].ActionId);

        // FIFO clear removes 1001u first, leaving 1002u intact.
        comp.OnEventCast(in boss, new ActorCastInfo { ActionId = 1099u }, nowSec: 13.1f);
        Assert.Equal(1, comp.ActiveCount);
        var afterPopSink = new RecordingMechanicSink();
        comp.Emit(BuildWorld(module, 13.2f, self, [self], [boss, self]), afterPopSink);
        Assert.Equal(1002u, Assert.Single(afterPopSink.Hazards).ActionId);

        // Cancelling 1001u must not drop the unrelated 1002u cast from the same caster.
        comp.OnCastCancelled(in boss, new ActorCastInfo { ActionId = 1001u }, nowSec: 13.3f);
        Assert.Equal(1, comp.ActiveCount);
        comp.OnCastCancelled(in boss, new ActorCastInfo { ActionId = 1002u }, nowSec: 13.4f);
        Assert.Equal(0, comp.ActiveCount);
    }

    [Fact]
    public void EncounterWorldTracker_PopulatesBothRawCastEndSecAndEffectiveResolveEndSec()
    {
        var tracker = new EncounterWorldTracker();

        var bossSnap = new EntitySnapshot(
            ObjectId: 900UL,
            DataId: 1234u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(0f, 0f, -5f),
            HitboxRadiusYalms: 2f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: true,
            CastActionId: 36297u,
            CastRemainingMs: 4600L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 1000u,
            MaxHp: 1000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: 100UL)
        {
            CastTotalMs = 4700L,
            EffectiveResolveRemainingMs = 4900L
        };
        var player = new PlayerSnapshot(
            ObjectId: 100UL,
            JobId: JobId.Summoner,
            Level: 100,
            PositionYalms: Vector3.Zero,
            FacingRadians: 0f,
            CurrentHp: 1000u,
            MaxHp: 1000u,
            CurrentMp: 10000u,
            MaxMp: 10000u,
            InCombat: true);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(SampledAtMs: 10_000L, TerritoryId: 1u, RuntimeSessionId: 1UL),
            Player = player,
            Entities = new EntitySnapshot[] { bossSnap },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[] { new(CombatEventKind.CastStarted, 900UL, 36297u, 10_000L, 0, 1UL) })
        };

        // Ensure module owns spy component via public ActivatePersistentComponent path.
        var hostModule = new SpyHostModule();
        hostModule.ResetRun();
        tracker.ProcessFrame(in frame, hostModule);
        Assert.Equal(1, hostModule.Spy.CastStartedCount);
        Assert.Equal(4.6f, hostModule.Spy.LastCastStarted.RawCastEndSec, precision: 3);
        Assert.Equal(4.9f, hostModule.Spy.LastCastStarted.EndSec, precision: 3);
        Assert.Equal(4.6f, hostModule.Spy.LastCastStarted.EffectiveRawCastEndSec, precision: 3);

        // Verify mid-cast synthesis path also populates both timestamps distinctly.
        var trackerMid = new EncounterWorldTracker();
        var hostModuleMid = new SpyHostModule();
        hostModuleMid.ResetRun();
        var frameMid = frame with { Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty) };
        trackerMid.ProcessFrame(in frameMid, hostModuleMid);
        Assert.Equal(1, hostModuleMid.Spy.CastStartedCount);
        Assert.Equal(4.6f, hostModuleMid.Spy.LastCastStarted.RawCastEndSec, precision: 3);
        Assert.Equal(4.9f, hostModuleMid.Spy.LastCastStarted.EndSec, precision: 3);
    }

    private sealed class MultiAoeHostModule : EncounterModule
    {
        public SimpleAoeComponent Comp { get; private set; } = null!;
        public Voidzone SiblingVoidzone { get; private set; } = null!;

        public MultiAoeHostModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }

        protected override void OnInitializeComponents()
        {
            Comp = ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                actionIds: [1001u, 1002u, 0u, 1001u],
                shape: HazardShape.Circle,
                param1: 8f,
                defaultDurationSec: 3.5f,
                clearOnEventCastActionId: 1099u));
            SiblingVoidzone = ActivatePersistentComponent(new Voidzone(
                this,
                radiusYalms: 5f,
                dropActionIds: [1001u, 1002u, 1003u]));
        }
    }

    private sealed class SpyHostModule : EncounterModule
    {
        public CastSpyComponent Spy { get; private set; } = null!;

        public SpyHostModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }

        protected override void OnInitializeComponents()
        {
            Spy = ActivatePersistentComponent(new CastSpyComponent(this));
        }
    }
}
