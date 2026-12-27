using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class HuntHostTests
{
    private static readonly EntitySnapshot Mark = new()
    {
        ObjectId = 42, DataId = 0x416E, BattleNpcNameId = 13157, Category = CombatEntityCategory.Hostile,
        IsHostile = true, InCombat = true, CurrentHp = 50_000, IsTargetable = true,
        PositionYalms = new Vector3(10, 0, 20), IsCasting = true, CastActionId = 39099, CastRemainingMs = 2800
    };

    private static readonly EntitySnapshot Tarchia = Mark with
    {
        DataId = 0x2873, BattleNpcNameId = 8900, IsCasting = false, CastActionId = null, CastRemainingMs = null
    };

    private static CombatFrame Frame(EntitySnapshot actor, params CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(1000, 1187, 1),
        Player = new PlayerSnapshot(1, JobId.BlackMage, 100, Vector3.Zero, 0, 100, 100, 100, 100, InCombat: true),
        Encounter = new EncounterSnapshot { TerritoryId = 1187 },
        CurrentTarget = new(actor.ObjectId),
        Entities = new[] { actor },
        Events = new CombatEventBatch(990, 1000, new EventLoss(EventLossKind.Complete, null), events)
    };

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void JoinsSpinshockWithOneActiveConeAndTwoForecasts(bool castEvent, bool statusEvent)
    {
        using var host = new EncounterHost(new Configuration());
        var sink = new EncounterMechanicSink();
        var events = new List<CombatEvent>();
        if (statusEvent) events.Add(new(CombatEventKind.StatusApplied, 42, 3979, 1000, 1, 1, TargetObjectId: 42));
        if (castEvent) events.Add(new(CombatEventKind.CastStarted, 42, 39099, 1000, 1, 2));
        var frame = Frame(Mark, events.ToArray()) with
        {
            Statuses = new[] { new StatusSnapshot(42, 3979, 42, 12000, 3) { ExtraParam = 3 } }
        };
        sink.BeginFrame(1f);
        Assert.True(host.EvaluateFrame(frame, 1, 1, sink));
        Assert.True(host.HasActiveEncounterEngine);
        Assert.False(host.IsCustomScriptActive);
        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(39099u, sink.HazardMeta[0].ActionId);
        Assert.Equal(2, sink.FutureHazardCount);
        sink.BeginFrame(2);
        var next = frame with { Header = new(2000, 1187, 1), Events = default, CurrentTarget = new(88) };
        Assert.True(host.EvaluateFrame(next, 2, 1, sink));
        Assert.Equal(2, sink.FutureHazardCount);
        sink.BeginFrame(3);
        Assert.False(host.EvaluateFrame(next with { Player = frame.Player with { InCombat = false } }, 3, 1, sink));
        Assert.False(host.HasActiveEncounterEngine);
        Assert.Null(host.ActiveDutyKey);
        Assert.Equal(0, sink.Hazards.Length);
    }

    [Fact]
    public void SpinshockUsesInitialStatusEvenWhenTheCastIsPublishedFirst()
    {
        using var host = new EncounterHost(new Configuration());
        var sink = new EncounterMechanicSink();
        var frame = Frame(Mark,
            new CombatEvent(CombatEventKind.CastStarted, 42, 39099, 1000, 3, 1),
            new CombatEvent(CombatEventKind.StatusApplied, 42, 3979, 1000, 3, 2, TargetObjectId: 42)) with
        {
            Statuses = new[] { new StatusSnapshot(42, 3979, 42, 12000, 3) { ExtraParam = 3 } }
        };
        sink.BeginFrame(1);
        Assert.True(host.EvaluateFrame(frame, 1, 1, sink));
        Assert.Equal(2, sink.FutureHazardCount);
    }

    [Fact]
    public void LateCastAndStatusEventsDoNotRestartOrRearmRecoveredSpinshock()
    {
        using var host = new EncounterHost(new Configuration());
        var sink = new EncounterMechanicSink();
        var first = Frame(Mark) with
        {
            Statuses = new[] { new StatusSnapshot(42, 3979, 42, 12000, 3) { ExtraParam = 3 } }
        };
        sink.BeginFrame(1);
        Assert.True(host.EvaluateFrame(first, 1, 1, sink));
        Assert.Equal(2, sink.FutureHazardCount);
        var delayed = Frame(Mark with { CastRemainingMs = 2784 },
            new CombatEvent(CombatEventKind.CastStarted, 42, 39099, 1001, 3, 1),
            new CombatEvent(CombatEventKind.StatusApplied, 42, 3979, 1002, 3, 2, TargetObjectId: 42)) with
        {
            Header = new(1016, 1187, 1), Statuses = first.Statuses
        };
        sink.BeginFrame(1.016f);
        Assert.True(host.EvaluateFrame(delayed, 1.016f, 1, sink));
        Assert.Equal(2, sink.FutureHazardCount);
        var restart = Frame(Mark,
            new CombatEvent(CombatEventKind.CastCancelled, 42, 39099, 1100, 3, 3),
            new CombatEvent(CombatEventKind.CastStarted, 42, 39099, 1200, 3, 4)) with { Header = new(1200, 1187, 1) };
        sink.BeginFrame(1.2f);
        Assert.True(host.EvaluateFrame(restart, 1.2f, 1, sink));
        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(0, sink.FutureHazardCount);
    }

    [Theory]
    [InlineData(false, CombatEventKind.StatusApplied, 1422u)]
    [InlineData(false, CombatEventKind.StatusApplied, 2973u)]
    [InlineData(true, CombatEventKind.StatusApplied, 2973u)]
    [InlineData(true, CombatEventKind.StatusRemoved, 1422u)]
    public void TarchiaIgnoresOtherPlayersMisdirection(bool localActive, CombatEventKind kind, uint statusId)
    {
        using var host = new EncounterHost(new Configuration());
        var sink = new EncounterMechanicSink();
        var other = new EntitySnapshot { ObjectId = 50, Category = CombatEntityCategory.Friendly, IsPlayerCharacter = true };
        var frame = Frame(Tarchia, new CombatEvent(kind, 42, statusId, 1000, 1, 1, TargetObjectId: 50)) with
        {
            Entities = new[] { Tarchia, other },
            Statuses = localActive ? new[] { new StatusSnapshot(1, 1422, 42, 4000, 1) } : default
        };
        sink.BeginFrame(1);
        Assert.True(host.EvaluateFrame(frame, 1, 1, sink));
        Assert.Equal(localActive ? 1 : 0, sink.Misdirections.Length);
        if (localActive)
            Assert.Equal(1422, sink.Misdirections[0].ExtraParam);
    }

    [Fact]
    public void TarchiaTracksLocalSpinningOutsideTheFirstPartySlot()
    {
        using var host = new EncounterHost(new Configuration());
        var sink = new EncounterMechanicSink();
        var frame = Frame(Tarchia,
            new CombatEvent(CombatEventKind.StatusApplied, 42, 2973, 1000, 1, 1, TargetObjectId: 1),
            new CombatEvent(CombatEventKind.StatusApplied, 42, 1422, 1000, 1, 2, TargetObjectId: 50)) with
        {
            Party = new[] { new PartyMemberSnapshot { ObjectId = 50, Slot = 1 }, new PartyMemberSnapshot { ObjectId = 1, Slot = 2 } }
        };
        sink.BeginFrame(1);
        Assert.True(host.EvaluateFrame(frame, 1, 1, sink));
        Assert.Equal(1, sink.Misdirections.Length);
        Assert.Equal(2973, sink.Misdirections[0].ExtraParam);
        Assert.Equal(PartyBitMask.FromSlot(1), sink.Misdirections[0].TargetPartyMask);

        var next = Frame(Tarchia, new CombatEvent(CombatEventKind.StatusRemoved, 42, 2973, 1200, 1, 3, TargetObjectId: 1))
            with { Header = new(1200, 1187, 1), Party = frame.Party };
        sink.BeginFrame(1.2f);
        Assert.True(host.EvaluateFrame(next, 1.2f, 1, sink));
        Assert.Equal(0, sink.Misdirections.Length);
    }

    [Fact]
    public void ChangingMarksDropsPreviousWavesAndKeepsTheCorrectPrimaryActor()
    {
        using var host = new EncounterHost(new Configuration());
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(1);
        Assert.True(host.EvaluateFrame(Frame(Mark), 1, 1, sink));
        var other = Mark with
        {
            ObjectId = 99, DataId = 0x3671, BattleNpcNameId = 10628, IsCasting = false,
            CastActionId = null, CastRemainingMs = null, CurrentTargetObjectId = 55
        };
        var next = Frame(other) with
        {
            Header = new(2000, 1187, 1),
            Entities = new[] { Mark with { IsBoss = true, IsCasting = false, CurrentTargetObjectId = 1 }, other }
        };
        sink.BeginFrame(2);
        Assert.True(host.EvaluateFrame(next, 2, 1, sink));
        Assert.False(sink.ContainsOwnedActionId(39099));
        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(27711u, sink.HazardMeta[0].ActionId);
        Assert.Equal(0, sink.FutureHazardCount);
    }
}
