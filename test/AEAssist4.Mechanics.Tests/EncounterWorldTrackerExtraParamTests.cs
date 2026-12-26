using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// EncounterWorldTracker 状态 ExtraParam 原位变更派发，以及分散/分摊组件
/// 玩家碰撞体半径补偿与 PersonalDamage 提示回归测试。
/// </summary>
public sealed class EncounterWorldTrackerExtraParamTests
{
    private const ulong SelfId = 100UL;
    private const ulong AllyId = 201UL;
    private const ulong BossId = 900UL;

    private sealed class RecordingStatusComponent(EncounterModule module) : EncounterComponent(module)
    {
        public List<(ulong TargetId, uint StatusId, ushort ExtraParam, float NowSec)> Gains { get; } = [];

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec) =>
            Gains.Add((actor.EntityId, status.StatusId, status.ExtraParam, nowSec));
    }

    private sealed class StatusProbeModule : EncounterModule
    {
        public RecordingStatusComponent Probe { get; }

        public StatusProbeModule() : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
        {
            Probe = ActivatePersistentComponent(new RecordingStatusComponent(this));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("p1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    private static CombatFrame BuildStatusFrame(
        long sampledMs,
        StatusSnapshot[] statuses,
        CombatEvent[]? events = null)
    {
        var boss = new EntitySnapshot(
            BossId, 0x34EAu, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f), 5f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, SelfId)
        {
            IsBoss = true,
            ObjectKind = EntityObjectKind.BattleNpc
        };
        return new CombatFrame
        {
            Header = new CombatFrameHeader(sampledMs, 995u, 1UL),
            Player = new PlayerSnapshot(SelfId, JobId.Samurai, 90, new Vector3(100f, 0f, 108f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true)
            {
                Role = JobRole.MeleeDps
            },
            Entities = new[] { boss },
            Statuses = statuses,
            Events = new CombatEventBatch(
                sampledMs - 16L, sampledMs, new EventLoss(EventLossKind.Complete, null), events ?? Array.Empty<CombatEvent>())
        };
    }

    [Fact]
    public void InPlaceExtraParamChangeDispatchesStatusGainOnceWithoutDoubleDispatch()
    {
        var tracker = new EncounterWorldTracker();
        var module = new StatusProbeModule();

        // Frame 1: Initial StatusApplied + snapshot ExtraParam=0x1B5 -> exactly 1 dispatch (no duplicate).
        var f1 = BuildStatusFrame(
            1_000L,
            new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_999_000L, 255) { ExtraParam = 0x1B5 } },
            new[] { new CombatEvent(CombatEventKind.StatusApplied, BossId, 2273u, 1_000L, 1, 1, TargetObjectId: BossId, AuxiliaryValue: 255u) });
        tracker.ProcessFrame(in f1, module);
        var g1 = Assert.Single(module.Probe.Gains);
        Assert.Equal(2273u, g1.StatusId);
        Assert.Equal((ushort)0x1B5, g1.ExtraParam);

        // Frame 2: Unchanged ExtraParam=0x1B5 -> 0 new dispatches.
        var f2 = BuildStatusFrame(
            2_000L,
            new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_998_000L, 255) { ExtraParam = 0x1B5 } });
        tracker.ProcessFrame(in f2, module);
        Assert.Single(module.Probe.Gains);

        // Frame 3: In-place ExtraParam flip 0x1B5 -> 0x1B4 with NO StatusApplied event -> 1 new dispatch with 0x1B4.
        var f3 = BuildStatusFrame(
            3_000L,
            new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_997_000L, 255) { ExtraParam = 0x1B4 } });
        tracker.ProcessFrame(in f3, module);
        Assert.Equal(2, module.Probe.Gains.Count);
        Assert.Equal((ushort)0x1B4, module.Probe.Gains[1].ExtraParam);

        // Frame 4: Still 0x1B4 -> 0 new dispatches.
        var f4 = BuildStatusFrame(
            4_000L,
            new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_996_000L, 255) { ExtraParam = 0x1B4 } });
        tracker.ProcessFrame(in f4, module);
        Assert.Equal(2, module.Probe.Gains.Count);

        // Frame 5: In-place ExtraParam flip back 0x1B4 -> 0x1B5 with NO event -> 1 new dispatch with 0x1B5.
        var f5 = BuildStatusFrame(
            5_000L,
            new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_995_000L, 255) { ExtraParam = 0x1B5 } });
        tracker.ProcessFrame(in f5, module);
        Assert.Equal(3, module.Probe.Gains.Count);
        Assert.Equal((ushort)0x1B5, module.Probe.Gains[2].ExtraParam);

        // Frame 6: Status removed -> swept cleanly.
        var f6 = BuildStatusFrame(6_000L, Array.Empty<StatusSnapshot>());
        tracker.ProcessFrame(in f6, module);
        Assert.Equal(3, module.Probe.Gains.Count);

        // Frame 7: Re-applied with StatusApplied event -> exactly 1 dispatch (not duplicated).
        var f7 = BuildStatusFrame(
            7_000L,
            new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_999_000L, 255) { ExtraParam = 0x1B4 } },
            new[] { new CombatEvent(CombatEventKind.StatusApplied, BossId, 2273u, 7_000L, 1, 2, TargetObjectId: BossId, AuxiliaryValue: 255u) });
        tracker.ProcessFrame(in f7, module);
        Assert.Equal(4, module.Probe.Gains.Count);
        Assert.Equal((ushort)0x1B4, module.Probe.Gains[3].ExtraParam);
    }

    [Fact]
    public void SpreadFromCastComponentAddsPlayerHitboxClearanceAndEmitsPersonalDamageOnlyWhenSelfTargeted()
    {
        var module = new TestEncounterModule();
        var spread = new SpreadFromCastComponent(module, actionId: 27738u, radiusYalms: 5f, suppressHeadmarkerId: 96u);
        var sink = new RecordingMechanicSink();

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 100f), Role = JobRole.MeleeDps };
        var ally = new EncounterActor { EntityId = AllyId, PositionYalms = new Vector3(105.2f, 0f, 100f), Role = JobRole.Healer };
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(100f, 0f, 92f), IsHostile = true };

        // 1. Ally-only spread: radius includes +0.5y player hitbox clearance (5.5y), NO PersonalDamage hint.
        spread.OnCastStarted(in boss, new ActorCastInfo { ActionId = 27738u, TargetEntityId = AllyId, EndSec = 15.0f }, nowSec: 10.0f);
        var world = new EncounterWorldView
        {
            NowSec = 11.0f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, ally],
            Actors = [self, ally, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        spread.Emit(in world, sink);

        var allyHazard = Assert.Single(sink.Hazards);
        Assert.Equal(5.5f, allyHazard.Param1, precision: 3);
        Assert.Empty(sink.CombatHints);

        // 2. Self-targeted spread added -> PersonalDamage hint emitted for self slot.
        sink.Clear();
        spread.OnCastStarted(in boss, new ActorCastInfo { ActionId = 27738u, TargetEntityId = SelfId, EndSec = 15.0f }, nowSec: 10.0f);
        spread.Emit(in world, sink);

        var hint = Assert.Single(sink.CombatHints);
        Assert.Equal(CombatHintKind.PersonalDamage, hint.Kind);
        Assert.Equal(SelfId, hint.TargetEntityId);
        Assert.Equal(27738u, hint.ActionOrStatusId);
        Assert.Equal(PartyBitMask.FromSlot(0), hint.TargetPartyMask);
        Assert.Equal(15.0f, hint.TriggerAtSec, precision: 3);

        // 3. Opt-out includePlayerHitbox: false preserves exact raw radius.
        var rawSpread = new SpreadFromCastComponent(module, actionId: 27738u, radiusYalms: 5f, includePlayerHitbox: false);
        rawSpread.OnCastStarted(in boss, new ActorCastInfo { ActionId = 27738u, TargetEntityId = AllyId, EndSec = 15.0f }, nowSec: 10.0f);
        sink.Clear();
        rawSpread.Emit(in world, sink);
        Assert.Equal(5.0f, Assert.Single(sink.Hazards).Param1, precision: 3);
    }

    [Fact]
    public void SpreadFromIconComponentEmitsPersonalDamageOnlyWhenSelfTargeted()
    {
        var module = new TestEncounterModule();
        var spread = new SpreadFromIconComponent(module, iconId: 376u, radiusYalms: 5.5f, durationSec: 5.3f, clearActionId: 37752u);
        var sink = new RecordingMechanicSink();

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 100f), Role = JobRole.MeleeDps };
        var ally = new EncounterActor { EntityId = AllyId, PositionYalms = new Vector3(108f, 0f, 100f), Role = JobRole.Healer };
        var world = new EncounterWorldView
        {
            NowSec = 11.0f,
            Player = self,
            PlayerSlot = 2,
            Party = [self, ally],
            Actors = [self, ally],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        spread.OnEventIcon(in ally, 376u, AllyId, nowSec: 10.0f);
        spread.Emit(in world, sink);
        Assert.Empty(sink.CombatHints);

        sink.Clear();
        spread.OnEventIcon(in self, 376u, SelfId, nowSec: 10.0f);
        spread.Emit(in world, sink);
        var hint = Assert.Single(sink.CombatHints);
        Assert.Equal(CombatHintKind.PersonalDamage, hint.Kind);
        Assert.Equal(SelfId, hint.TargetEntityId);
        Assert.Equal(37752u, hint.ActionOrStatusId);
        Assert.Equal(PartyBitMask.FromSlot(2), hint.TargetPartyMask);
    }

    [Fact]
    public void StackAndLineStackComponentsEmitPersonalDamageForBothAllyAndSelfTargets()
    {
        var module = new TestEncounterModule();
        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 100f), Role = JobRole.MeleeDps };
        var ally = new EncounterActor { EntityId = AllyId, PositionYalms = new Vector3(104f, 0f, 100f), Role = JobRole.Healer };
        var boss = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(100f, 0f, 90f), IsHostile = true };
        var world = new EncounterWorldView
        {
            NowSec = 11.0f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, ally],
            Actors = [self, ally, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        // 1. StackWithCast: self target still emits PersonalDamage(All8) without self StackOnAlly goal.
        var castStack = new StackWithCastComponent(module, actionId: 27737u, radiusYalms: 6f, suppressHeadmarkerId: 161u);
        var sink = new RecordingMechanicSink();
        castStack.OnCastStarted(in boss, new ActorCastInfo { ActionId = 27737u, TargetEntityId = SelfId, EndSec = 15.0f }, nowSec: 10.0f);
        castStack.Emit(in world, sink);
        Assert.Empty(sink.Goals);
        var h1 = Assert.Single(sink.CombatHints);
        Assert.Equal(CombatHintKind.PersonalDamage, h1.Kind);
        Assert.Equal(SelfId, h1.TargetEntityId);
        Assert.Equal(PartyBitMask.All8, h1.TargetPartyMask);

        // 2. StackWithIcon: ally target emits BOTH PersonalDamage(All8) AND StackOnAlly goal.
        var iconStack = new StackWithIconComponent(module, iconId: 161u, resolveActionId: 27737u, radiusYalms: 6f, durationSec: 5f);
        sink.Clear();
        iconStack.OnEventIcon(in ally, 161u, AllyId, nowSec: 10.0f);
        iconStack.Emit(in world, sink);
        Assert.Single(sink.Goals);
        var h2 = Assert.Single(sink.CombatHints);
        Assert.Equal(CombatHintKind.PersonalDamage, h2.Kind);
        Assert.Equal(AllyId, h2.TargetEntityId);
        Assert.Equal(PartyBitMask.All8, h2.TargetPartyMask);

        // 3. LineStack: self target emits PersonalDamage(All8) without self LineStack goal.
        var lineStack = new LineStackComponent(module, iconId: 999u, resolveActionId: 37750u);
        sink.Clear();
        lineStack.OnEventIcon(in boss, 999u, SelfId, nowSec: 10.0f);
        lineStack.Emit(in world, sink);
        Assert.Empty(sink.Goals);
        var h3 = Assert.Single(sink.CombatHints);
        Assert.Equal(CombatHintKind.PersonalDamage, h3.Kind);
        Assert.Equal(SelfId, h3.TargetEntityId);
        Assert.Equal(PartyBitMask.All8, h3.TargetPartyMask);
    }
}
