using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

public sealed class HuntEncounterTests
{
    private static readonly EntitySnapshot Mark = new()
    {
        ObjectId = 2, DataId = 0x2854, BattleNpcNameId = 8897, Category = CombatEntityCategory.Hostile,
        IsHostile = true, InCombat = true, CurrentHp = 500, IsHuntMark = true
    };

    private static CombatFrame Frame(params EntitySnapshot[] actors) => new()
    {
        Encounter = new EncounterSnapshot { TerritoryId = 815 },
        Player = new PlayerSnapshot { ObjectId = 1, InCombat = true },
        CurrentTarget = new(2),
        Entities = actors
    };

    [Fact]
    public void AllKnownMarksResolveToLiveMechanics()
    {
        (uint dataId, uint nameId)[] marks =
        [
            (0x4396, 13436), (0x416E, 13157), (0x43DC, 13401), (0x452C, 13362), (0x4580, 13443), (0x452B, 13361),
            (0x4232, 12753), (0x4395, 13435), (0x41FC, 12692), (0x457F, 13442), (0x416F, 13158), (0x43DB, 13400),
            (0x4544, 13406), (0x416D, 13156), (0x4571, 13407), (0x4582, 13444), (0x452A, 13360), (0x4233, 12754),
            (0x43DD, 13399), (0x4397, 13437), (0x3671, 10628), (0x35C0, 10634), (0x35C1, 10633), (0x361B, 10631),
            (0x35DD, 10624), (0x35DF, 10629), (0x3609, 10627), (0x360B, 10630), (0x35FB, 10632), (0x35DE, 10623),
            (0x35FC, 10626), (0x35BF, 10625), (0x35BE, 10619), (0x360A, 10617), (0x35CF, 10615), (0x3672, 10616),
            (0x35DB, 10622), (0x35DC, 10621), (0x35BD, 10620), (0x3670, 10618), (0x2854, 8897), (0x283A, 8892),
            (0x28B5, 8912), (0x28B4, 8911), (0x2874, 8901), (0x2890, 8907), (0x288F, 8906), (0x2820, 8655),
            (0x2853, 8896), (0x2875, 8902), (0x2839, 8891), (0x281F, 8654), (0x281E, 8653), (0x2A03, 8916),
            (0x298A, 8910), (0x28B6, 8915), (0x2852, 8895), (0x2838, 8890), (0x2873, 8900), (0x288E, 8905),
            (0x1AC0, 5999), (0x1ABF, 5998), (0x1AB5, 5988), (0x1AB2, 5985), (0x1AB1, 5984), (0x1AB3, 5986)
        ];
        foreach (var (dataId, nameId) in marks)
        {
            var sample = Frame(Mark with { DataId = dataId, BattleNpcNameId = nameId, IsHuntMark = null });
            var active = HuntEncounterModule.Resolve(sample, null);
            Assert.NotNull(active);
            Assert.Same(active, HuntEncounterModule.Resolve(sample, active));
            var sink = new RecordingMechanicSink();
            active.Emit(new EncounterWorldView { RunState = active.RunState }, sink);
            Assert.NotEmpty(sink.OwnedActionIds);
        }
    }

    [Fact]
    public void RejectsUnrelatedEnemiesInstancesAndOutOfCombatFrames()
    {
        var valid = Frame(Mark);
        var active = HuntEncounterModule.Resolve(valid, null);
        Assert.NotNull(active);
        Assert.Null(HuntEncounterModule.Resolve(Frame(Mark with { BattleNpcNameId = 777 }), active));
        Assert.Null(HuntEncounterModule.Resolve(Frame(Mark with { DataId = 12345 }), active));
        Assert.Null(HuntEncounterModule.Resolve(Frame(Mark with { FateId = 1 }), active));
        Assert.Null(HuntEncounterModule.Resolve(Frame(Mark with { InCombat = false }), active));
        Assert.Null(HuntEncounterModule.Resolve(Frame(Mark with { CurrentHp = 0 }), active));
        Assert.Null(HuntEncounterModule.Resolve(Frame(Mark with { IsHostile = false }), active));
        Assert.Null(HuntEncounterModule.Resolve(valid with { Player = valid.Player with { InCombat = false } }, active));
        Assert.Null(HuntEncounterModule.Resolve(valid with { Encounter = valid.Encounter with { ContentId = 99 } }, active));
        Assert.Null(HuntEncounterModule.Resolve(valid with { CurrentTarget = default }, null));
        Assert.Same(active, HuntEncounterModule.Resolve(valid with { CurrentTarget = default }, active));
        var other = Mark with { ObjectId = 3, DataId = 0x1AB1, BattleNpcNameId = 5984, CurrentTargetObjectId = 1 };
        Assert.Equal(3UL, HuntEncounterModule.Resolve(Frame(other), null)?.ObjectId);
        Assert.Equal(3UL, HuntEncounterModule.Resolve(Frame(Mark, other) with { CurrentTarget = new(3) }, active)?.ObjectId);
    }

    private static readonly EncounterActor Source = new() { EntityId = 2, IsHostile = true };
    private static RecordingMechanicSink Sample(HuntEncounterModule module, float time, float distance = 3, uint status = 0)
    {
        var view = new EncounterWorldView
        {
            NowSec = time, PrimaryBoss = Source, HasPrimaryBoss = true, RunState = module.RunState,
            Player = new EncounterActor { EntityId = 1, IsPlayer = true, PositionYalms = new Vector3(0, 0, distance) },
            Actors = [Source, new EncounterActor { EntityId = 3, PositionYalms = new Vector3(5, 0, 1) }],
            Statuses = [new EncounterStatus { TargetEntityId = 1, StatusId = status }]
        };
        module.Update(view);
        var sink = new RecordingMechanicSink();
        module.Emit(view, sink);
        return sink;
    }

    [Theory]
    [InlineData(0x1AC0, 8190, HazardShape.Circle, 9.4)]
    [InlineData(0x1ABF, 8188, HazardShape.Cone, 8.23)]
    [InlineData(0x1AB5, 7924, HazardShape.Cone, 14.2)]
    [InlineData(0x1AB2, 7914, HazardShape.Circle, 5)]
    [InlineData(0x1AB1, 7996, HazardShape.Donut, 60)]
    [InlineData(0x1AB3, 7997, HazardShape.Rect, 55.04)]
    [InlineData(0x2854, 17956, HazardShape.Cone, 12)]
    [InlineData(0x283A, 17861, HazardShape.Circle, 5)]
    [InlineData(0x28B5, 17498, HazardShape.Donut, 20)]
    [InlineData(0x28B4, 17492, HazardShape.Circle, 8)]
    [InlineData(0x2874, 18022, HazardShape.Rect, 20)]
    [InlineData(0x2890, 16970, HazardShape.Cone, 12)]
    [InlineData(0x288F, 16967, HazardShape.Circle, 8)]
    [InlineData(0x2820, 16831, HazardShape.Cone, 34.025)]
    [InlineData(0x2853, 17368, HazardShape.Rect, 12)]
    [InlineData(0x2875, 18016, HazardShape.Cone, 18)]
    [InlineData(0x281F, 16826, HazardShape.Circle, 8)]
    [InlineData(0x281E, 16824, HazardShape.Circle, 16.2)]
    [InlineData(0x2A03, 17043, HazardShape.Circle, 5)]
    [InlineData(0x298A, 17446, HazardShape.Cone, 60)]
    [InlineData(0x28B6, 17628, HazardShape.Cone, 40)]
    [InlineData(0x2852, 17357, HazardShape.Rect, 40)]
    [InlineData(0x2838, 17846, HazardShape.Circle, 18)]
    [InlineData(0x2873, 18023, HazardShape.Donut, 40)]
    [InlineData(0x288E, 16962, HazardShape.Circle, 9)]
    public void MarkTelegraphHasExpectedRangeAndResets(uint dataId, uint action, HazardShape shape, float range)
    {
        var module = new HuntEncounterModule(dataId);
        var cast = new ActorCastInfo { ActionId = action, EndSec = 5, HasLocation = true, LocationXZ = new(2, 5) };
        module.DispatchCastStarted(Source, cast, 0);
        var hit = Assert.Single(Sample(module, 1).Hazards, h => h.ActionId == action);
        Assert.Equal(shape, hit.Shape);
        Assert.Equal(range, hit.Param1, 3);
        if (action == 16826) Assert.Equal(Source.PosXZ, hit.OriginXZ);
        module.ResetTransientCombatState();
        var reset = Sample(module, 2);
        Assert.Empty(reset.Hazards);
        Assert.Empty(reset.FutureHazards);
    }

    [Fact]
    public void SupayGazeTracksTheCaster()
    {
        var module = new HuntEncounterModule(0x2839);
        module.DispatchCastStarted(Source, new ActorCastInfo { ActionId = 17856, EndSec = 5 }, 0);
        var gaze = Assert.Single(Sample(module, 1).Kinematics);
        Assert.Equal(KinematicsKind.Gaze, gaze.Kind);
        Assert.Equal(Source.EntityId, gaze.SourceEntityId);
    }

    [Fact]
    public void OkinaDisplacesOnlyInsideImpactAndCancelsCleanly()
    {
        var module = new HuntEncounterModule(0x1AB1);
        var cast = new ActorCastInfo { ActionId = 7995, EndSec = 5 };
        module.DispatchCastStarted(Source, cast, 0);
        Assert.Equal(30f, Assert.Single(Sample(module, 1).Kinematics).DistanceYalms);
        var outside = Sample(module, 2, 15);
        Assert.Empty(outside.Kinematics);
        Assert.Equal(14f, Assert.Single(outside.Hazards).Param1);
        module.DispatchCastCancelled(Source, cast, 3);
        Assert.Empty(Sample(module, 3).Kinematics);
        Assert.Empty(Sample(module, 3).Hazards);
    }

    private static readonly EncounterActor Local = new() { EntityId = 1, IsPlayer = true, PositionYalms = new(0, 0, 12) };
    private static readonly EncounterActor Nearby = new() { EntityId = 3, IsPlayer = true, PartySlot = -1 };

    private static RecordingMechanicSink SampleStatus(HuntEncounterModule module, float now,
        ReadOnlySpan<EncounterStatus> statuses, uint action = 0, float facing = 0)
    {
        var view = new EncounterWorldView
        {
            NowSec = now, RunState = module.RunState, Arena = module.CurrentBounds, HasPrimaryBoss = true,
            PrimaryBoss = Source with { CastActionId = action, IsCasting = action != 0 },
            Player = Local with { FacingRad = facing }, Actors = [Source, Nearby], Statuses = statuses
        };
        var sink = new RecordingMechanicSink();
        module.Update(view);
        module.Emit(view, sink);
        return sink;
    }

    [Theory]
    [InlineData(0x1AB2, 960, KinematicsKind.Pyretic)]
    [InlineData(0x28B6, 1960, KinematicsKind.ForcedMarch)]
    public void NearbyStatusCannotStartOrCancelLocalMechanic(uint mark, uint status, KinematicsKind kind)
    {
        var module = new HuntEncounterModule(mark);
        var gain = new ActorStatusEvent { StatusId = status, RemainingSec = 3 };
        var other = new EncounterStatus { TargetEntityId = Nearby.EntityId, StatusId = status, RemainingSec = 1 };
        var self = other with { TargetEntityId = Local.EntityId, RemainingSec = 3 };
        module.DispatchStatusGain(Nearby, gain, 1);
        Assert.Empty(SampleStatus(module, 1, [other]).Kinematics);
        module.DispatchStatusGain(Local, gain, 2);
        var active = Assert.Single(SampleStatus(module, 2, [other, self]).Kinematics);
        Assert.Equal(kind, active.Kind);
        Assert.Equal(PartyBitMask.FromSlot(0), active.TargetPartyMask);
        Assert.Equal(5f, active.EndSec);
        module.DispatchStatusLose(Nearby, gain, 3);
        Assert.Equal(kind, Assert.Single(SampleStatus(module, 3, [self with { RemainingSec = 2 }]).Kinematics).Kind);
        Assert.Empty(SampleStatus(module, 5, [other]).Kinematics);
    }

    [Theory]
    [InlineData(1958, 0)]
    [InlineData(1959, 180)]
    [InlineData(1960, 90)]
    [InlineData(1961, -90)]
    public void RebellionKeepsTheLockedFacingAcrossFrames(uint status, int offsetDegrees)
    {
        var module = new HuntEncounterModule(0x28B6);
        var march = new EncounterStatus { TargetEntityId = Local.EntityId, StatusId = status, RemainingSec = 0.1f };
        module.DispatchStatusGain(Local, new ActorStatusEvent { StatusId = status, RemainingSec = 0.1f }, 1);
        var first = Assert.Single(SampleStatus(module, 1, [march], 17601).Kinematics);
        var next = Assert.Single(SampleStatus(module, 1.016f, [march with { RemainingSec = 0.084f }], 17601,
            first.DirectionRad).Kinematics);
        Assert.Equal(first.DirectionRad, next.DirectionRad, 4);
        var offset = float.DegreesToRadians(offsetDegrees);
        var inward = MechanicsMath.DirectionFromFacing(next.DirectionRad + offset);
        Assert.True((Local.PosXZ + inward * next.DistanceYalms).Length() < 5);
        var away = Assert.Single(SampleStatus(module, 1.032f, [march], 17600, next.DirectionRad).Kinematics);
        Assert.Equal(1f, MechanicsMath.DirectionFromFacing(away.DirectionRad + offset).Y, 4);
    }

    [Theory]
    [InlineData(0x1AB5, 7919, 3)]
    [InlineData(0x1AB1, 7995, 3)]
    [InlineData(0x1AB1, 7993, 4)]
    [InlineData(0x2853, 17366, 4)]
    [InlineData(0x2875, 18100, 5)]
    [InlineData(0x2875, 18101, 5)]
    [InlineData(0x281E, 18056, 3)]
    [InlineData(0x2873, 18029, 3)]
    public void MissingCastEndUsesActionDurationForDisplacement(uint data, uint action, float duration)
    {
        var module = new HuntEncounterModule(data);
        var cast = new ActorCastInfo { ActionId = action };
        module.DispatchCastStarted(Source, cast, 10);
        var frame = Sample(module, 11);
        var hit = Assert.Single(frame.Kinematics);
        Assert.Equal(action, hit.ActionId);
        Assert.Equal(Source.EntityId, hit.SourceEntityId);
        Assert.Equal(10 + duration, hit.EndSec);
        if (action is 7919 or 7995)
            Assert.Equal(hit.EndSec, Assert.Single(frame.Hazards).EndSec);
        if (action == 17366)
            Assert.Equal(hit.EndSec + 3.6f, Assert.Single(frame.Hazards).EndSec, 3);
        Assert.Empty(Sample(module, 10.1f + duration).Kinematics);
        module.DispatchCastStarted(Source, cast with { EndSec = 22 }, 20);
        Assert.Equal(22f, Assert.Single(Sample(module, 21).Kinematics).EndSec);
        module.DispatchCastStarted(Source, cast with { EndSec = 30 }, 30);
        var immediate = Sample(module, 31);
        Assert.Equal(30 + duration, Assert.Single(immediate.Kinematics).EndSec);
        if (action is 7919 or 7995)
            Assert.Equal(30 + duration, Assert.Single(immediate.Hazards).EndSec);
    }

    [Fact]
    public void TarchiaPromotesTheCircleOnlyAfterTheDonut()
    {
        var module = new HuntEncounterModule(0x2873);
        var cast = new ActorCastInfo { ActionId = 18023, EndSec = 5 };
        module.DispatchCastStarted(Source, cast, 0);
        var before = Sample(module, 4);
        var ring = Assert.Single(before.Hazards);
        Assert.Equal(18023u, ring.ActionId);
        Assert.Equal(HazardShape.Donut, ring.Shape);
        Assert.Equal(5f, ring.Param2);
        var circle = Assert.Single(before.FutureHazards);
        Assert.Equal(18093u, circle.ActionId);
        Assert.Equal(HazardShape.Circle, circle.Shape);
        Assert.Equal(14f, circle.Param1);
        Assert.Equal(9f, circle.EndSec);
        module.DispatchEventCast(Source, cast, 5);
        module.DispatchCastFinished(Source, cast, 5);
        var after = Sample(module, 5.1f);
        Assert.Empty(after.FutureHazards);
        Assert.Equal(18093u, Assert.Single(after.Hazards).ActionId);
        module.DispatchEventCast(Source, new ActorCastInfo { ActionId = 18093 }, 9);
        Assert.Empty(Sample(module, 9.1f).Hazards);
        module.DispatchCastStarted(Source, cast with { EndSec = 15 }, 10);
        module.DispatchCastCancelled(Source, cast, 11);
        var cancelled = Sample(module, 12);
        Assert.Empty(cancelled.Hazards);
        Assert.Empty(cancelled.FutureHazards);
    }

    [Fact]
    public void BaalSwingsBackOnlyOnceAfterMultiTargetHit()
    {
        var module = new HuntEncounterModule(0x2854);
        var cast = new ActorCastInfo { ActionId = 17423, EndSec = 5 };
        module.DispatchCastStarted(Source, cast, 0);
        var first = Sample(module, 2);
        Assert.Equal(17423u, Assert.Single(first.Hazards).ActionId);
        Assert.Equal(17422u, Assert.Single(first.FutureHazards).ActionId);
        module.DispatchEventCast(Source, cast, 5);
        module.DispatchCastFinished(Source, cast, 5);
        var next = Assert.Single(Sample(module, 5.1f).Hazards);
        Assert.Equal(MathF.PI, MathF.Abs(next.FacingRad), 4);
        Assert.Equal(7.3f, next.EndSec, 3);
        Assert.Empty(Sample(module, 8).Hazards);
    }

    [Theory]
    [InlineData(0x2890, 16971, 1435, 6)]
    [InlineData(0x2852, 17361, 1138, 10)]
    public void ForbiddenStatusTurnsStackIntoExclusion(uint data, uint action, uint forbidden, float radius)
    {
        var module = new HuntEncounterModule(data);
        var cast = new ActorCastInfo { ActionId = action, TargetEntityId = 3, EndSec = 5 };
        if (data == 0x2890) module.DispatchCastStarted(Source, cast, 0);
        else module.DispatchEventIcon(Source, 93, 3, 0);
        var soak = Sample(module, 1);
        Assert.Contains(data == 0x2890 ? 62u : 93u, soak.OwnedHeadmarkerIds);
        Assert.Equal(3UL, Assert.Single(soak.Goals).TargetEntityId);
        Assert.Empty(soak.Hazards);
        var avoid = Sample(module, 2, status: forbidden);
        Assert.Empty(avoid.Goals);
        Assert.Equal(radius, Assert.Single(avoid.Hazards).Param1);
        module.DispatchEventCast(Source, cast, 5);
        Assert.Empty(Sample(module, 5, status: forbidden).Hazards);
    }

    [Fact]
    public void IxtabDualcastArmsOnlyOneFollowUp()
    {
        var module = new HuntEncounterModule(0x2838);
        module.DispatchCastStarted(Source, new ActorCastInfo { ActionId = 18077, EndSec = 3 }, 0);
        var cast = new ActorCastInfo { ActionId = 17843, HasLocation = true, LocationXZ = new(12, 10), EndSec = 9 };
        module.DispatchCastStarted(Source, cast, 4);
        var echo = Assert.Single(Sample(module, 5).FutureHazards);
        Assert.Equal(HazardShape.Donut, echo.Shape);
        Assert.Equal(8f, echo.Param2);
        Assert.Equal(cast.LocationXZ, echo.OriginXZ);
        Assert.Equal(14.1f, echo.EndSec, 3);
        module.DispatchCastStarted(Source, cast with { EndSec = 20 }, 15);
        Assert.Empty(Sample(module, 16).FutureHazards);
    }
}
