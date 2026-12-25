using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>危险原语规约与基础机制组件的 ActionId 归因透传测试。</summary>
public sealed class HazardActionIdAttributionTests
{
    [Fact]
    public void HazardSpecFactories_DefaultToZeroAndPropagateExplicitActionId()
    {
        ReadOnlySpan<Vector2> poly = [new(-1f, -1f), new(1f, -1f), new(1f, 1f), new(-1f, 1f)];

        Assert.Equal(0u, HazardSpec.Circle(Vector2.Zero, 5f, 0f, 2f).ActionId);
        Assert.Equal(0u, HazardSpec.Donut(Vector2.Zero, 3f, 8f, 0f, 2f).ActionId);
        Assert.Equal(0u, HazardSpec.Cone(Vector2.Zero, 0f, 10f, 0.5f, 0f, 2f).ActionId);
        Assert.Equal(0u, HazardSpec.Rect(Vector2.Zero, 0f, 12f, 3f, 0f, 2f).ActionId);
        Assert.Equal(0u, HazardSpec.Cross(Vector2.Zero, 0f, 12f, 2f, 0f, 2f).ActionId);
        Assert.Equal(0u, HazardSpec.Polygon(poly, 0f, 2f).ActionId);

        Assert.Equal(40101u, HazardSpec.Circle(Vector2.Zero, 5f, 0f, 2f, actionId: 40101u).ActionId);
        Assert.Equal(40102u, HazardSpec.Donut(Vector2.Zero, 3f, 8f, 0f, 2f, actionId: 40102u).ActionId);
        Assert.Equal(40103u, HazardSpec.Cone(Vector2.Zero, 0f, 10f, 0.5f, 0f, 2f, actionId: 40103u).ActionId);
        Assert.Equal(40104u, HazardSpec.Rect(Vector2.Zero, 0f, 12f, 3f, 0f, 2f, actionId: 40104u).ActionId);
        Assert.Equal(40105u, HazardSpec.Cross(Vector2.Zero, 0f, 12f, 2f, 0f, 2f, actionId: 40105u).ActionId);
        Assert.Equal(40106u, HazardSpec.Polygon(poly, 0f, 2f, actionId: 40106u).ActionId);
    }

    [Theory]
    [InlineData(HazardShape.Circle)]
    [InlineData(HazardShape.Donut)]
    [InlineData(HazardShape.Cone)]
    [InlineData(HazardShape.DonutSector)]
    [InlineData(HazardShape.Rect)]
    [InlineData(HazardShape.Cross)]
    [InlineData(HazardShape.Capsule)]
    public void SimpleAoeComponent_EmitsActionIdOnAllShapes(HazardShape shape)
    {
        const uint actionId = 31555u;
        var module = new TestEncounterModule();
        var comp = new SimpleAoeComponent(module, actionId, shape, param1: 12f, param2: 4f, param3: 2f);
        var caster = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero };
        var cast = new ActorCastInfo
        {
            ActionId = actionId,
            LocationXZ = new Vector2(2f, 3f),
            HasLocation = true,
            RotationRad = 0.5f,
            EndSec = 4f
        };

        comp.OnCastStarted(in caster, in cast, nowSec: 0f);
        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 0f, RunState = module.RunState };
        comp.Emit(in world, sink);

        var hazard = Assert.Single(sink.Hazards);
        Assert.Equal(actionId, hazard.ActionId);
        Assert.NotEqual(0u, hazard.Id);
    }

    [Fact]
    public void SimpleAoeComponent_EmitsActionIdOnDelayedFutureHazards()
    {
        const uint actionId = 31560u;
        var module = new TestEncounterModule();
        var comp = new SimpleAoeComponent(
            module, actionId, HazardShape.Rect, param1: 20f, param2: 4f,
            delayAfterCastSec: 1.0f, staggerStepSec: 1.0f);
        var caster1 = new EncounterActor { EntityId = 101UL, PositionYalms = Vector3.Zero };
        var caster2 = new EncounterActor { EntityId = 102UL, PositionYalms = new Vector3(4f, 0f, 0f) };
        var cast = new ActorCastInfo { ActionId = actionId, EndSec = 2f };

        comp.OnCastStarted(in caster1, in cast, nowSec: 0f);
        comp.OnCastStarted(in caster2, in cast, nowSec: 0f);

        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 0f, RunState = module.RunState };
        comp.Emit(in world, sink);

        Assert.Equal(2, sink.Hazards.Count);
        Assert.All(sink.Hazards, h => Assert.Equal(actionId, h.ActionId));
        var future = Assert.Single(sink.FutureHazards);
        Assert.Equal(actionId, future.ActionId);
    }

    [Fact]
    public void ExaflareComponent_EmitsRestActionIdOnFutureHazards_AndFallsBackToFirstActionId()
    {
        var module = new TestEncounterModule();
        var exaWithRest = new ExaflareComponent(module, firstActionId: 40252u, restActionId: 40253u, radiusYalms: 5f, stepDistanceYalms: 5f, intervalSec: 1.5f, totalExplosions: 4);
        var caster = new EncounterActor { EntityId = 10UL, PositionYalms = Vector3.Zero };
        var cast = new ActorCastInfo { ActionId = 40252u, LocationXZ = Vector2.Zero, HasLocation = true, EndSec = 2f };

        exaWithRest.OnCastStarted(in caster, in cast, nowSec: 0f);
        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = 0f, RunState = module.RunState };
        exaWithRest.Emit(in world, sink);

        Assert.Equal(40252u, Assert.Single(sink.TrailingWaves).ActionId);
        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.All(sink.FutureHazards, h => Assert.Equal(40253u, h.ActionId));

        exaWithRest.OnEventCast(in caster, new ActorCastInfo { ActionId = 40252u, LocationXZ = Vector2.Zero, HasLocation = true }, nowSec: 2f);
        sink.Clear();
        exaWithRest.Emit(in world, sink);
        Assert.Equal(40253u, Assert.Single(sink.TrailingWaves).ActionId);

        sink.Clear();
        var exaNoRest = new ExaflareComponent(module, firstActionId: 40254u, restActionId: 0u, radiusYalms: 5f, stepDistanceYalms: 5f, intervalSec: 1.5f, totalExplosions: 4);
        var castNoRest = new ActorCastInfo { ActionId = 40254u, LocationXZ = Vector2.Zero, HasLocation = true, EndSec = 2f };
        exaNoRest.OnCastStarted(in caster, in castNoRest, nowSec: 0f);
        exaNoRest.Emit(in world, sink);

        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.All(sink.FutureHazards, h => Assert.Equal(40254u, h.ActionId));
    }

    [Fact]
    public void MultiWaveAndTargetedComponents_PropagateActionIds()
    {
        var module = new TestEncounterModule();
        var sink = new RecordingMechanicSink();
        var ally = new EncounterActor { EntityId = 201UL, PositionYalms = new Vector3(5f, 0f, 0f) };
        var self = new EncounterActor { EntityId = 200UL, PositionYalms = Vector3.Zero, IsPlayer = true };
        var boss = new EncounterActor { EntityId = 300UL, PositionYalms = new Vector3(0f, 0f, -5f), TargetId = ally.EntityId };
        EncounterActor[] actors = [boss, self, ally];
        EncounterActor[] party = [self, ally];
        var world = new EncounterWorldView { NowSec = 1f, Player = self, Actors = actors, Party = party, RunState = module.RunState };

        var concentric = new ConcentricAoeComponent(module, [11001u, 11002u], [0f, 4f], [6f, 12f], intervalSec: 2f);
        concentric.OnCastStarted(in boss, new ActorCastInfo { ActionId = 11001u, EndSec = 3f }, nowSec: 1f);
        concentric.Emit(in world, sink);
        Assert.Equal(11001u, Assert.Single(sink.Hazards).ActionId);
        Assert.Equal(11002u, Assert.Single(sink.FutureHazards).ActionId);

        sink.Clear();
        var rotating = new RotatingAoeComponent(module, startActionId: 12001u, stepActionId: 12002u, HazardShape.Rect, 20f, 4f, 0.35f, 1.0f, maxRotations: 4);
        rotating.OnCastStarted(in boss, new ActorCastInfo { ActionId = 12001u, EndSec = 2f }, nowSec: 1f);
        rotating.Emit(in world, sink);
        Assert.Equal(12001u, Assert.Single(sink.Hazards).ActionId);
        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.All(sink.FutureHazards, h => Assert.Equal(12002u, h.ActionId));

        sink.Clear();
        var chasing = new ChasingAoeComponent(module, firstActionId: 13001u, repeatActionId: 13002u, radiusYalms: 5f, intervalSec: 1.2f, numHits: 3, iconId: 99u);
        chasing.OnEventIcon(in boss, iconId: 99u, targetEntityId: ally.EntityId, nowSec: 1f);
        chasing.Emit(in world, sink);
        Assert.Equal(13001u, Assert.Single(sink.Hazards).ActionId);
        Assert.Equal(2, sink.FutureHazards.Count);
        Assert.All(sink.FutureHazards, h => Assert.Equal(13002u, h.ActionId));

        sink.Clear();
        var twister = new TwisterComponent(module, castActionId: 14001u, radiusYalms: 2f, durationSec: 4f);
        twister.OnCastFinished(in boss, new ActorCastInfo { ActionId = 14001u }, nowSec: 1f);
        twister.Update(in world);
        twister.Emit(in world, sink);
        Assert.NotEmpty(sink.Hazards);
        Assert.All(sink.Hazards, h => Assert.Equal(14001u, h.ActionId));

        sink.Clear();
        var spread = new SpreadFromCastComponent(module, actionId: 15001u, radiusYalms: 5f);
        spread.OnCastStarted(in boss, new ActorCastInfo { ActionId = 15001u, TargetEntityId = ally.EntityId, EndSec = 4f }, nowSec: 1f);
        spread.Emit(in world, sink);
        Assert.Equal(15001u, Assert.Single(sink.Hazards).ActionId);

        sink.Clear();
        var donutStack = new StackWithCastComponent(module, actionId: 16001u, radiusYalms: 8f, isDonutStack: true, donutInnerRadiusYalms: 4f);
        donutStack.OnCastStarted(in boss, new ActorCastInfo { ActionId = 16001u, TargetEntityId = ally.EntityId, EndSec = 4f }, nowSec: 1f);
        donutStack.Emit(in world, sink);
        Assert.Equal(16001u, Assert.Single(sink.Hazards).ActionId);

        sink.Clear();
        var cleave = new CleaveComponent(module, actionId: 17001u, HazardShape.Cone, 15f, 0.7f);
        cleave.OnCastStarted(in boss, new ActorCastInfo { ActionId = 17001u, EndSec = 4f }, nowSec: 1f);
        cleave.Emit(in world, sink);
        Assert.Equal(17001u, Assert.Single(sink.Hazards).ActionId);

        sink.Clear();
        var protean = new Protean(module, actionId: 18001u, radiusYalms: 20f, halfAngleRad: 0.4f);
        protean.OnCastStarted(in boss, new ActorCastInfo { ActionId = 18001u, EndSec = 4f }, nowSec: 1f);
        protean.Emit(in world, sink);
        Assert.Equal(18001u, Assert.Single(sink.Hazards).ActionId);

        sink.Clear();
        var los = new LineOfSightAoeComponent(module, actionId: 19001u, maxRangeYalms: 40f, blockerDataIds: [555u]);
        los.OnCastStarted(in boss, new ActorCastInfo { ActionId = 19001u, EndSec = 5f }, nowSec: 1f);
        los.Emit(in world, sink);
        Assert.Equal(19001u, Assert.Single(sink.LineOfSightShelters).Id);
    }
}
