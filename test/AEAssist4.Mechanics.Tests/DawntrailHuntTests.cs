using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

public sealed class DawntrailHuntTests
{
    private static EncounterActor Mark(HuntEncounterModule module) => new()
    {
        EntityId = 101, DataId = module.DataId, IsTargetable = true, IsHostile = true, PartySlot = -1
    };

    private static ActorCastInfo Cast(uint id, float end = 0, ulong target = 0) =>
        new() { ActionId = id, EndSec = end, TargetEntityId = target };

    private static RecordingMechanicSink Step(HuntEncounterModule module, float now,
        uint status = 0, float remaining = 1, float allyX = 10)
    {
        var boss = Mark(module);
        var player = new EncounterActor { EntityId = 1, IsPlayer = true, PositionYalms = new(0, 0, 18) };
        var ally = new EncounterActor { EntityId = 2, IsPlayer = true, PartySlot = 1, PositionYalms = new(allyX, 0, 0) };
        var world = new EncounterWorldView
        {
            NowSec = now, Player = player, PrimaryBoss = boss, HasPrimaryBoss = true,
            Actors = [boss, player, ally], Party = [player, ally],
            Statuses = [new EncounterStatus { TargetEntityId = 1, StatusId = status, RemainingSec = remaining }],
            Arena = module.CurrentBounds, RunState = module.RunState
        };
        var sink = new RecordingMechanicSink();
        module.Update(world);
        module.Emit(world, sink);
        return sink;
    }

    [Theory]
    [InlineData(0x416E, 39099, HazardShape.Cone, 50)]
    [InlineData(0x43DC, 38648, HazardShape.Rect, 20)]
    [InlineData(0x452C, 39493, HazardShape.Cone, 30)]
    [InlineData(0x4580, 39797, HazardShape.Circle, 12)]
    [InlineData(0x452B, 39483, HazardShape.Donut, 40)]
    [InlineData(0x4232, 37165, HazardShape.Cone, 25)]
    [InlineData(0x4395, 38457, HazardShape.Circle, 10)]
    [InlineData(0x41FC, 37039, HazardShape.Donut, 25)]
    [InlineData(0x457F, 39750, HazardShape.Circle, 12)]
    [InlineData(0x416F, 39111, HazardShape.Circle, 20)]
    [InlineData(0x43DB, 38636, HazardShape.Cone, 40)]
    [InlineData(0x4544, 39509, HazardShape.Cone, 40)]
    [InlineData(0x416D, 39003, HazardShape.Cone, 40)]
    [InlineData(0x4571, 39624, HazardShape.Cone, 40)]
    [InlineData(0x4582, 39773, HazardShape.Cone, 40)]
    [InlineData(0x452A, 39466, HazardShape.Cone, 40)]
    [InlineData(0x4233, 37376, HazardShape.Cone, 40)]
    [InlineData(0x43DD, 39289, HazardShape.Cone, 40)]
    [InlineData(0x4397, 38528, HazardShape.Rect, 40)]
    public void CastProducesExpectedShapeAndResets(int mark, int id, HazardShape shape, int range)
    {
        var module = new HuntEncounterModule((uint)mark);
        module.DispatchCastStarted(Mark(module), Cast((uint)id, 6), 1);
        var hazard = Assert.Single(Step(module, 2).Hazards);
        Assert.Equal(shape, hazard.Shape);
        Assert.Equal((float)range, hazard.Param1);
        module.ResetRun();
        var step = Step(module, 3);
        Assert.Empty(step.Hazards);
        Assert.Empty(step.FutureHazards);
    }

    [Theory]
    [InlineData(38515, 0)]
    [InlineData(39668, 1)]
    public void GazeTracksAnotherPlayerOnly(int id, int inverted)
    {
        var module = new HuntEncounterModule(0x4396);
        module.DispatchCastStarted(Mark(module), Cast((uint)id, 6, 2), 1);
        var gaze = Assert.Single(Step(module, 2).Kinematics);
        Assert.Equal(KinematicsKind.Gaze, gaze.Kind);
        Assert.Equal(inverted, gaze.ExtraParam);
        Assert.Equal(new Vector2(10, 0), gaze.OriginXZ);
        Assert.Equal(new Vector2(6, 0), Assert.Single(Step(module, 3, allyX: 6).Kinematics).OriginXZ);
        module.DispatchCastStarted(Mark(module), Cast((uint)id, 10, 1), 5);
        Assert.Empty(Step(module, 6).Kinematics);
    }

    [Fact]
    public void SambaKeepsTheFullSoftAnchorThroughTheCone()
    {
        var module = new HuntEncounterModule(0x4580);
        var boss = Mark(module);
        module.DispatchCastStarted(boss, Cast(39797, 6), 1);
        Assert.Equal(14f, Assert.Single(Step(module, 3).Goals).DeadbandYalms);
        module.DispatchCastFinished(boss, Cast(39755), 7.7f);
        var anchor = Assert.Single(Step(module, 8).Goals);
        Assert.Equal(GoalHintKind.PointAnchor, anchor.Kind);
        Assert.False(anchor.IsMandatory);
        Assert.Equal(14f, anchor.DeadbandYalms);
        Assert.Empty(Step(module, 12).Goals);
    }

    [Fact]
    public void ChargeFollowsTargetAndStopsOnDeath()
    {
        var module = new HuntEncounterModule(0x43DD);
        module.DispatchCastStarted(Mark(module), Cast(39285, 6, 2), 1);
        var path = Assert.Single(Step(module, 2, allyX: 17).Hazards);
        Assert.Equal(17f, path.Param1);
        Assert.Equal(3f, path.Param2);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, path.Certainty);
        module.DispatchActorDeath(new EncounterActor { EntityId = 2 }, 3);
        Assert.Empty(Step(module, 4).Hazards);
    }

    [Theory]
    [InlineData(39109, 4071, 10, HazardShape.Circle)]
    [InlineData(39110, 4072, -10, HazardShape.Donut)]
    [InlineData(39111, 4071, -10, HazardShape.Circle)]
    [InlineData(39112, 4072, 10, HazardShape.Donut)]
    public void PolarityAffectsPushAndPull(int id, int status, int distance, HazardShape shape)
    {
        var module = new HuntEncounterModule(0x416F);
        module.DispatchCastStarted(Mark(module), Cast((uint)id, 7), 1);
        Assert.Empty(Step(module, 2).Kinematics);
        var active = Step(module, 3, (uint)status);
        Assert.Equal((float)distance, Assert.Single(active.Kinematics).DistanceYalms);
        Assert.Equal(shape, Assert.Single(active.Hazards).Shape);
        Assert.Empty(Step(module, 7.1f, (uint)status).Kinematics);
        Assert.Empty(Step(module, 10).Hazards);
    }

    [Theory]
    [InlineData(0x4544, 4141, 960, KinematicsKind.Pyretic)]
    [InlineData(0x4544, 4142, 2540, KinematicsKind.Freezing)]
    [InlineData(0x43DD, 4140, 960, KinematicsKind.Pyretic)]
    public void TemperatureChangeOnlyActivatesNearExpiry(int id, int precursor, int status, KinematicsKind kind)
    {
        var module = new HuntEncounterModule((uint)id);
        Assert.Empty(Step(module, 2, (uint)precursor, 4).Kinematics);
        Assert.Equal(kind, Assert.Single(Step(module, 5.8f, (uint)precursor, 0.2f).Kinematics).Kind);
        Assert.Equal(kind, Assert.Single(Step(module, 6, (uint)status).Kinematics).Kind);
        Assert.Empty(Step(module, 7).Kinematics);
    }

    [Theory]
    [InlineData(2161, 0)]
    [InlineData(2162, 180)]
    [InlineData(2163, 90)]
    [InlineData(2164, -90)]
    public void MarchEndsInsideSafeRingAndResolvesOnStatusLoss(int status, int offsetDegrees)
    {
        var module = new HuntEncounterModule(0x452B);
        module.DispatchCastStarted(Mark(module), Cast(39483, 5), 1);
        var active = Step(module, 1.5f, (uint)status);
        var march = Assert.Single(active.Kinematics);
        var direction = march.DirectionRad + float.DegreesToRadians(offsetDegrees);
        var landing = march.OriginXZ + march.DistanceYalms * MechanicsMath.DirectionFromFacing(direction);
        Assert.True(landing.Length() < 10f);
        module.DispatchCastFinished(Mark(module), Cast(39483, 5), 5);
        Assert.Single(Step(module, 5.1f).Hazards);
        module.DispatchStatusLose(Mark(module), new ActorStatusEvent { StatusId = 4148 }, 5.7f);
        Assert.Empty(Step(module, 5.71f).Hazards);
    }

    [Fact]
    public void SlideProjectsRingAheadAndIgnoresDuplicateHits()
    {
        var module = new HuntEncounterModule(0x43DC);
        var boss = Mark(module);
        module.DispatchCastStarted(boss, Cast(38648, 6), 1);
        var ring = Assert.Single(Step(module, 3).FutureHazards);
        Assert.Equal(new Vector2(0, 20), ring.OriginXZ);
        Assert.Equal(8.8f, ring.EndSec, 2);
        module.DispatchEventCast(boss, Cast(39559), 6.2f);
        module.DispatchEventCast(boss, Cast(39559), 6.21f);
        Assert.Equal(HazardShape.Donut, Assert.Single(Step(module, 6.3f).Hazards).Shape);
        module.DispatchActorDestroyed(boss, 7);
        Assert.Empty(Step(module, 7.1f).Hazards);
    }

    [Fact]
    public void StoredSmogAndForecastClearWhenInterrupted()
    {
        var module = new HuntEncounterModule(0x4582);
        var boss = Mark(module);
        module.DispatchCastStarted(boss, Cast(39779, 5), 1);
        module.DispatchCastStarted(boss, Cast(39773, 14), 6);
        var next = Assert.Single(Step(module, 7).FutureHazards);
        Assert.Equal(HazardShape.Donut, next.Shape);
        Assert.Equal(8f, next.Param2);
        module.DispatchCastCancelled(boss, Cast(39773, 14), 8);
        var step = Step(module, 9);
        Assert.Empty(step.Hazards);
        Assert.Empty(step.FutureHazards);
        module.DispatchCastStarted(boss, Cast(39773, 18), 10);
        Assert.Empty(Step(module, 11).FutureHazards);
    }

    [Fact]
    public void ClimateChangeReplacesOnlyAffectedWeather()
    {
        var module = new HuntEncounterModule(0x4397);
        var boss = Mark(module);
        module.DispatchCastStarted(boss, Cast(38520, 8), 1);
        module.DispatchCastStarted(boss, Cast(39125, 12), 9);
        module.DispatchCastStarted(boss, Cast(38524, 18), 13);
        var step = Step(module, 14);
        Assert.Equal(HazardShape.Donut, Assert.Single(step.Hazards).Shape);
        Assert.Equal(HazardShape.Circle, step.FutureHazards[0].Shape);
        Assert.Equal(HazardShape.Donut, step.FutureHazards[1].Shape);
        module.DispatchEventCast(boss, Cast(38524), 18);
        module.DispatchEventCast(boss, Cast(38527), 21.1f);
        Assert.Equal(24.1f, Assert.Single(Step(module, 22).Hazards).EndSec, 2);
        Assert.Empty(Step(module, 25).Hazards);
    }

    [Fact]
    public void ReverseCodeReplaysInReverseOrder()
    {
        var module = new HuntEncounterModule(0x4395);
        var boss = Mark(module);
        module.DispatchCastStarted(boss, Cast(38454, 3), 1);
        module.DispatchCastStarted(boss, Cast(38455, 6), 4);
        module.DispatchCastStarted(boss, Cast(38456, 9), 7);
        Assert.Empty(Step(module, 8).Hazards);
        module.DispatchCastStarted(boss, Cast(38460, 15), 10);
        var step = Step(module, 11);
        var first = Assert.Single(step.Hazards);
        Assert.Equal(HazardShape.Cross, first.Shape);
        Assert.Equal(MathF.PI / 4, first.FacingRad, 3);
        Assert.Equal(HazardShape.Donut, step.FutureHazards[0].Shape);
        Assert.Equal(HazardShape.Circle, step.FutureHazards[1].Shape);
        Assert.Empty(Step(module, 21).Hazards);
    }

    [Fact]
    public void BreathOrderUsesNpcYellsAndSurvivesMissingEffects()
    {
        var module = new HuntEncounterModule(0x416D);
        var boss = Mark(module);
        module.DispatchActorNpcYell(boss, 16904, 1);
        module.DispatchActorNpcYell(boss, 16874, 2);
        module.DispatchActorNpcYell(boss, 16875, 3);
        module.DispatchActorNpcYell(boss, 16876, 4);
        module.DispatchCastStarted(boss, Cast(39003, 10), 5);
        var step = Step(module, 6);
        Assert.Equal(-MathF.Tau / 3, step.FutureHazards[0].FacingRad, 3);
        Assert.Equal(MathF.Tau / 3, step.FutureHazards[1].FacingRad, 3);
        Assert.Equal(39011u, Assert.Single(Step(module, 13).Hazards).ActionId);
        module.DispatchEventCast(boss, Cast(39011), 14.6f);
        Assert.Empty(Step(module, 14.7f).Hazards);
    }

    [Theory]
    [InlineData(39099, -1, 3977, 0)]
    [InlineData(39100, 1, 3978, 45)]
    public void SpinCountDeterminesFinalCross(int action, int sign, int status, int degrees)
    {
        var module = new HuntEncounterModule(0x416E);
        var boss = Mark(module);
        module.DispatchCastStarted(boss, Cast(39095, 3), 1);
        module.DispatchStatusGain(boss, new ActorStatusEvent { StatusId = (uint)status }, 3);
        module.DispatchCastStarted(boss, Cast((uint)action, 9), 4);
        var opening = Step(module, 5);
        Assert.Equal(sign * MathF.PI / 2, opening.FutureHazards[0].FacingRad, 3);
        module.DispatchCastFinished(boss, Cast((uint)action, 9), 9);
        module.DispatchCastFinished(boss, Cast(39101), 11.7f);
        module.DispatchCastFinished(boss, Cast(39101), 14.4f);
        var cross = Assert.Single(Step(module, 14.5f).Hazards);
        Assert.Equal(HazardShape.Cross, cross.Shape);
        Assert.Equal(float.DegreesToRadians(degrees), cross.FacingRad, 3);
    }

    [Fact]
    public void RaintrillerRealignsFollowUpOnActualCast()
    {
        var module = new HuntEncounterModule(0x457F);
        var boss = Mark(module);
        module.DispatchActorNpcYell(boss, 17721, 1);
        module.DispatchCastStarted(boss, Cast(39749, 10), 2.5f);
        Assert.Equal(HazardShape.Donut, Step(module, 8).FutureHazards[0].Shape);
        module.DispatchCastStarted(boss, Cast(39750, 11.4f), 10.4f);
        module.DispatchCastFinished(boss, Cast(39750), 11.4f);
        var next = Step(module, 11.5f);
        Assert.Equal(14.6f, Assert.Single(next.Hazards).EndSec, 2);
        Assert.Equal(HazardShape.Cone, Assert.Single(next.FutureHazards).Shape);
    }
}
