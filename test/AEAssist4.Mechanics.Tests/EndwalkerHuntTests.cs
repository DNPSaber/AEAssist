using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

public sealed class EndwalkerHuntTests
{
    private static EncounterActor Boss(uint dataId) => new()
    {
        DataId = dataId,
        EntityId = 5,
        PositionYalms = new(70, 1, 80),
        IsHostile = true,
        IsTargetable = true,
        PartySlot = -1
    };

    private static readonly EncounterActor Player = new()
    {
        EntityId = 1, PositionYalms = new(73, 1, 80), IsPlayer = true, PartySlot = 0
    };

    private static RecordingMechanicSink Step(HuntEncounterModule module, float time, EncounterActor boss, EncounterActor ally = default,
        ReadOnlySpan<EncounterStatus> statuses = default)
    {
        var view = new EncounterWorldView
        {
            Player = Player, PrimaryBoss = boss, HasPrimaryBoss = true,
            Party = [Player, ally], Actors = [boss, Player, ally], NowSec = time,
            Arena = module.CurrentBounds, RunState = module.RunState, Statuses = statuses
        };
        module.Update(view);
        var sink = new RecordingMechanicSink();
        module.Emit(view, sink);
        return sink;
    }

    [Theory]
    [InlineData(0x3671, 27708, HazardShape.Circle, 10)]
    [InlineData(0x35C0, 27269, HazardShape.Rect, 40)]
    [InlineData(0x35C1, 27373, HazardShape.Rect, 30)]
    [InlineData(0x361B, 27493, HazardShape.Cone, 30)]
    [InlineData(0x35DD, 27076, HazardShape.Donut, 50)]
    [InlineData(0x35DF, 27371, HazardShape.Donut, 40)]
    [InlineData(0x3609, 27301, HazardShape.Cone, 60)]
    [InlineData(0x360B, 27321, HazardShape.Circle, 9)]
    [InlineData(0x35FB, 27068, HazardShape.Circle, 13)]
    [InlineData(0x35DE, 27358, HazardShape.Donut, 40)]
    [InlineData(0x35FC, 27221, HazardShape.Donut, 30)]
    [InlineData(0x35BF, 27231, HazardShape.Circle, 18)]
    [InlineData(0x35BE, 27472, HazardShape.Cross, 50)]
    [InlineData(0x360A, 27309, HazardShape.Cone, 40)]
    [InlineData(0x35CF, 27659, HazardShape.Donut, 40)]
    [InlineData(0x3672, 27724, HazardShape.Rect, 60)]
    [InlineData(0x35DB, 27331, HazardShape.Circle, 10)]
    [InlineData(0x35DC, 27346, HazardShape.Donut, 40)]
    [InlineData(0x35BD, 26878, HazardShape.Circle, 8)]
    [InlineData(0x3670, 27626, HazardShape.Cone, 40)]
    public void MarkUsesItsOwnGeometryAndClearsOnReset(int dataId, int action, HazardShape shape, int radius)
    {
        var module = new HuntEncounterModule((uint)dataId);
        var boss = Boss(module.DataId);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = (uint)action, EndSec = 6 }, 0);
        var sample = Step(module, 1f, boss);
        var hit = Assert.Single(sample.Hazards, h => h.ActionId == (uint)action);
        Assert.Equal(shape, hit.Shape);
        Assert.Equal((float)radius, hit.Param1);
        module.ResetTransientCombatState();
        var reset = Step(module, 2f, boss);
        Assert.Empty(reset.Hazards);
        Assert.Empty(reset.FutureHazards);
    }

    [Fact]
    public void MiniLightUsesLocalMarchOffsetAndIgnoresOtherPlayers()
    {
        var module = new HuntEncounterModule(0x35BF);
        var boss = Boss(module.DataId);
        var other = new EncounterStatus { TargetEntityId = 2, StatusId = 1959, RemainingSec = 1 };
        Assert.Empty(Step(module, 1, boss, statuses: [other]).Kinematics);
        var march = new EncounterStatus { TargetEntityId = 1, StatusId = 1960, RemainingSec = 3 };
        var locked = Assert.Single(Step(module, 2, boss, statuses: [other, march]).Kinematics);
        Assert.Equal(0f, locked.DirectionRad, 3);
        Assert.Equal(5f, locked.EndSec);
    }

    [Fact]
    public void PyreticSuppressesActionsOnlyNearTheHitAndWhileAppliedLocally()
    {
        var module = new HuntEncounterModule(0x35CF);
        var boss = Boss(module.DataId);
        var flare = new ActorCastInfo { ActionId = 27704, EndSec = 6 };
        module.DispatchCastStarted(boss, flare, 0);
        Assert.Empty(Step(module, 2, boss).Kinematics);
        Assert.Equal(KinematicsKind.Pyretic, Assert.Single(Step(module, 5.9f, boss).Kinematics).Kind);
        module.DispatchEventCast(boss, flare, 6);
        var status = new EncounterStatus { TargetEntityId = 2, StatusId = 960, RemainingSec = 2 };
        Assert.Empty(Step(module, 6.1f, boss, statuses: [status]).Kinematics);
        Assert.Equal(KinematicsKind.Pyretic, Assert.Single(Step(module, 6.2f, boss,
            statuses: [status with { TargetEntityId = 1 }]).Kinematics).Kind);
        Assert.Empty(Step(module, 8.2f, boss).Kinematics);
    }

    [Fact]
    public void CompressorReversesAfterFifthCross()
    {
        var module = new HuntEncounterModule(0x35BE);
        var boss = Boss(module.DataId);
        module.DispatchEventCast(boss, new ActorCastInfo { ActionId = 27471 }, 0);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 27472, EndSec = 6 }, 0);
        var now = 6f;
        for (var i = 0; i < 10; ++i)
        {
            var hit = Assert.Single(Step(module, now - 0.1f, boss).Hazards);
            Assert.Equal(Math.Min(i, 10 - i) * MathF.PI / 6f, hit.FacingRad, 3);
            Assert.Equal(now, hit.EndSec, 3);
            module.DispatchEventCast(boss, new ActorCastInfo { ActionId = hit.ActionId }, now);
            now += i == 4 ? 3.6f : 2.1f;
        }
        Assert.Empty(Step(module, now, boss).Hazards);
    }

    [Fact]
    public void RuminatorReversesRecordedShapesAndConsumesOnePerHit()
    {
        var module = new HuntEncounterModule(0x35BD);
        var boss = Boss(module.DataId);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 26874 }, 0);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 26876 }, 4);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 26877 }, 7);
        Assert.Empty(Step(module, 8, boss).Hazards);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 26916, EndSec = 13 }, 10);
        Assert.Equal(HazardShape.Donut, Assert.Single(Step(module, 11, boss).Hazards).Shape);
        module.DispatchEventCast(boss, new ActorCastInfo { ActionId = 26916 }, 13);
        Assert.Equal(26167u, Assert.Single(Step(module, 13.5f, boss).Hazards).ActionId);
        module.DispatchEventCast(boss, new ActorCastInfo { ActionId = 26167 }, 15);
        Assert.Empty(Step(module, 15.1f, boss).Hazards);
    }

    [Fact]
    public void ThrenodyPreviewsStatusDirectionThenUsesFinalCast()
    {
        var module = new HuntEncounterModule(0x360B);
        var boss = Boss(module.DataId);
        module.DispatchStatusGain(boss, new ActorStatusEvent { StatusId = 2840 }, 0);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 27318, EndSec = 5 }, 1);
        var first = Assert.Single(Step(module, 1.1f, boss).Hazards);
        Assert.Equal(-MathF.PI / 2f, first.FacingRad, 3);
        Assert.Equal(7f, first.EndSec);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 27319, RotationRad = -1.4f, EndSec = 7.2f }, 6.2f);
        Assert.Equal(-1.4f, Assert.Single(Step(module, 6.3f, boss).Hazards).FacingRad, 3);
        module.DispatchActorDeath(boss, 6.4f);
        Assert.Empty(Step(module, 6.5f, boss).Hazards);
    }

    [Fact]
    public void MissileTracksMarkedAllyThenLocksToGround()
    {
        var module = new HuntEncounterModule(0x3609);
        var boss = Boss(module.DataId);
        var ally = Player with { EntityId = 2, PartySlot = 1 };
        var warning = new ActorCastInfo { ActionId = 27518, TargetEntityId = 2, EndSec = 6.5f };
        module.DispatchCastStarted(boss, warning, 0);
        Assert.Equal(ally.PosXZ, Assert.Single(Step(module, 1f, boss, ally).Hazards).OriginXZ);
        module.DispatchCastFinished(boss, warning, 6.5f);
        var pos = new Vector2(72f, 77f);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 27300, HasLocation = true, LocationXZ = pos, EndSec = 10 }, 6.5f);
        var hit = Assert.Single(Step(module, 7, boss, ally).Hazards);
        Assert.Equal(pos, hit.OriginXZ);
        Assert.Equal(6f, hit.Param2);
    }

    [Fact]
    public void TwisterPushesOtherSoakersOnly()
    {
        var module = new HuntEncounterModule(0x35FC);
        var boss = Boss(module.DataId);
        var ally = Player with { EntityId = 2, PartySlot = 1, PositionYalms = new(75, 1, 80) };
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 27219, TargetEntityId = 2, EndSec = 5 }, 0);
        Assert.Equal(20f, Assert.Single(Step(module, 1f, boss, ally).Kinematics).DistanceYalms);
        Assert.Empty(Step(module, 2f, boss, ally with { PositionYalms = new(90, 1, 80) }).Kinematics);
        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 27219, TargetEntityId = 1, EndSec = 10 }, 5);
        Assert.Empty(Step(module, 6f, boss, ally).Kinematics);
    }
}
