using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 验证 <see cref="EncounterWorldTracker"/> 在小队全部槽位（0..7）下保持
/// <c>PlayerSlot</c>、<c>Player.PartySlot</c>、<c>Party[slot].PartySlot</c> 以及事件回调中的 <c>actor.PartySlot</c> 严格一致，
/// 杜绝本地玩家非 0 槽位时回落到 0 号槽位导致与 1 号队友状态冲突。
/// </summary>
public sealed class EncounterWorldTrackerPartySlotTests
{
    private sealed class EventPartySlotRecorder(EncounterModule module) : EncounterComponent(module)
    {
        public List<(string EventName, ulong EntityId, int PartySlot)> Events { get; } = [];

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec) =>
            Events.Add((nameof(OnStatusGain), actor.EntityId, actor.PartySlot));

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec) =>
            Events.Add((nameof(OnStatusLose), actor.EntityId, actor.PartySlot));

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec) =>
            Events.Add((nameof(OnTethered), source.EntityId, source.PartySlot));

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec) =>
            Events.Add((nameof(OnUntethered), source.EntityId, source.PartySlot));
    }

    private sealed class RecordingModule : EncounterModule
    {
        public EventPartySlotRecorder Recorder { get; }

        public RecordingModule() : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
        {
            Recorder = new EventPartySlotRecorder(this);
            ActivatePersistentComponent(Recorder);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void LocalPlayerPartySlotMatchesRosterAcrossAllEightSlotsAndAllEventCallbacks(int expectedSlot)
    {
        const ulong baseMemberId = 10_000UL;
        const ulong bossId = 90_000UL;
        var selfId = baseMemberId + (ulong)expectedSlot;
        var slot0Id = expectedSlot == 0 ? baseMemberId + 1UL : baseMemberId;

        var party = new PartyMemberSnapshot[8];
        for (var i = 0; i < 8; i++)
        {
            var id = baseMemberId + (ulong)i;
            party[i] = new PartyMemberSnapshot(
                Slot: (byte)(i + 1),
                ObjectId: id,
                JobId: i < 2 ? JobId.Paladin : i < 4 ? JobId.WhiteMage : JobId.BlackMage,
                Level: 100,
                CurrentHp: 100_000u,
                MaxHp: 100_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsDead: false)
            {
                Role = i < 2 ? JobRole.Tank : i < 4 ? JobRole.Healer : JobRole.MagicDps,
                PositionYalms = new Vector3(100f + i, 0f, 100f)
            };
        }

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(SampledAtMs: 1_000L, TerritoryId: 1362u, RuntimeSessionId: 1UL),
            Player = new PlayerSnapshot(
                selfId,
                JobId.BlackMage,
                100,
                new Vector3(100f + expectedSlot, 0f, 100f),
                0f,
                100_000u,
                100_000u,
                10_000u,
                10_000u,
                InCombat: true,
                IsDead: false)
            {
                Role = expectedSlot < 2 ? JobRole.Tank : expectedSlot < 4 ? JobRole.Healer : JobRole.MagicDps
            },
            Party = party,
            Entities = new[]
            {
                new EntitySnapshot(
                    bossId, 1001u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f), 4f, 0f,
                    false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
                {
                    IsBoss = true
                }
            },
            Events = new CombatEventBatch(
                980L,
                1_000L,
                new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.StatusApplied, bossId, 5364u, 1_000L, 1, 1, TargetObjectId: selfId),
                    new(CombatEventKind.StatusApplied, bossId, 5357u, 1_000L, 1, 2, TargetObjectId: slot0Id),
                    new(CombatEventKind.StatusRemoved, bossId, 5364u, 1_000L, 1, 3, TargetObjectId: selfId),
                    new(CombatEventKind.Tether, selfId, 430u, 1_000L, 1, 4, TargetObjectId: bossId),
                    new(CombatEventKind.TetherBroken, selfId, 430u, 1_000L, 1, 5, TargetObjectId: bossId)
                })
        };

        var module = new RecordingModule();
        var tracker = new EncounterWorldTracker();
        var world = tracker.ProcessFrame(in frame, module, primaryBossDataId: 1001u);

        Assert.Equal(expectedSlot, world.PlayerSlot);
        Assert.Equal(expectedSlot, world.Player.PartySlot);
        Assert.Equal(selfId, world.Party[expectedSlot].EntityId);
        Assert.Equal(expectedSlot, world.Party[expectedSlot].PartySlot);

        var expectedSlot0Index = expectedSlot == 0 ? 1 : 0;
        Assert.Equal(expectedSlot0Index, world.Party[expectedSlot0Index].PartySlot);

        var events = module.Recorder.Events;
        Assert.Equal(5, events.Count);
        Assert.Equal((nameof(EventPartySlotRecorder.OnStatusGain), selfId, expectedSlot), events[0]);
        Assert.Equal((nameof(EventPartySlotRecorder.OnStatusGain), slot0Id, expectedSlot0Index), events[1]);
        Assert.Equal((nameof(EventPartySlotRecorder.OnStatusLose), selfId, expectedSlot), events[2]);
        Assert.Equal((nameof(EventPartySlotRecorder.OnTethered), selfId, expectedSlot), events[3]);
        Assert.Equal((nameof(EventPartySlotRecorder.OnUntethered), selfId, expectedSlot), events[4]);
    }
}
