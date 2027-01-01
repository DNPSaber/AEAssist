using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>Radar cues reflect active mechanics and the current party only.</summary>
public sealed class RadarGuideBuilderTests
{
    private static CombatFrame Frame(long time = 1000, params CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(time, 123, 1),
        Player = new PlayerSnapshot { ObjectId = 1, PositionYalms = new Vector3(3, 0, 5) },
        Entities = new EntitySnapshot[]
        {
            new() { ObjectId = 2, Category = CombatEntityCategory.Hostile, IsBoss = true, IsTargetable = true, PositionYalms = new Vector3(2, 0, 7) },
            new() { ObjectId = 3, Category = CombatEntityCategory.Friendly, PositionYalms = new Vector3(4, 0, 6) }
        },
        Party = new PartyMemberSnapshot[]
        {
            new() { ObjectId = 1 },
            new() { ObjectId = 4, Role = JobRole.Healer, ResolvedPartyPosition = PartyPosition.H2, PositionYalms = new Vector3(5, 0, 9) },
            new() { ObjectId = 5, Role = JobRole.Tank, PositionYalms = new Vector3(5, 0, 9) }
        },
        Events = new CombatEventBatch(time - 1, time, default, events)
    };

    [Fact]
    public void CurrentRosterOverridesPresetPositionOnlyForItsOwnFrame()
    {
        var snapshot = new RadarRenderSnapshot();
        var builder = new RadarGuideBuilder();
        var frame = Frame();
        var overrides = new PartyPositionOverrideTable();
        overrides.ExplicitRosterByEntityId[4] = PartyPosition.H1;
        var roster = PartyPositionResolver.ResolveDeterministic(in frame, overrides);
        builder.Populate(in frame, new EncounterMechanicSink(), snapshot, in roster);
        var actors = snapshot.Entities[..snapshot.EntityCount];
        Assert.Contains(actors, e => MechanicsRadarOverlayRenderer.PartyLabel(in e) == "H1");
        snapshot.ClearForReuse();
        builder.Populate(in frame, new EncounterMechanicSink(), snapshot);
        actors = snapshot.Entities[..snapshot.EntityCount];
        Assert.Contains(actors, e => MechanicsRadarOverlayRenderer.PartyLabel(in e) == "H2");
        Assert.DoesNotContain(actors, e => MechanicsRadarOverlayRenderer.PartyLabel(in e) == "H1");
    }

    [Fact]
    public void RolesFollowCurrentPartyAndClearBetweenFrames()
    {
        var snapshot = new RadarRenderSnapshot();
        var builder = new RadarGuideBuilder();
        builder.Populate(Frame(), new EncounterMechanicSink(), snapshot);
        var actors = snapshot.Entities[..snapshot.EntityCount];
        Assert.Single(actors, e => e.IsSelf);
        Assert.Equal(2, actors.Count(e => e.IsParty && !e.IsSelf));
        Assert.Contains(actors, e => MechanicsRadarOverlayRenderer.PartyLabel(in e) == "H2");
        Assert.Contains(actors, e => MechanicsRadarOverlayRenderer.PartyLabel(in e) == "T");
        Assert.True(float.IsNaN(Assert.Single(actors, e => e.IsBoss).FacingRad));
        snapshot.FieldWaymarks = default(FieldWaymarkSnapshot).With(FieldWaymarkSlot.Four, Vector3.UnitZ);
        snapshot.ClearForReuse();
        Assert.Equal(0, snapshot.FieldWaymarks.Count);
        Assert.Equal(0, snapshot.EntityCount);
    }

    [Fact]
    public void LabelsSpreadAroundStackedActors()
    {
        Span<Vector2> centers = stackalloc Vector2[8];
        for (var i = 0; i < centers.Length; i++)
        {
            var center = MechanicsRadarOverlayRenderer.PlaceRoleLabel(Vector2.Zero, 1.5f, centers[..i]);
            foreach (var previous in centers[..i])
                Assert.True(Vector2.Distance(center, previous) > 20f);
            centers[i] = center;
        }
    }

    [Fact]
    public void LinkEndpointsFollowMovingActorsUntilBrokenWithoutChangingPreviousBuffer()
    {
        var builder = new RadarGuideBuilder();
        var sink = new EncounterMechanicSink();
        var first = new RadarRenderSnapshot();
        var second = new RadarRenderSnapshot();
        var tether = new CombatEvent(CombatEventKind.Tether, 2, 8, 1000, 0, 1, 4);
        builder.Populate(Frame(1000, tether, tether), sink, first);
        Assert.Equal(1, first.TetherCount);
        Assert.Equal(new Vector2(2, 7), first.Tethers[0].Source);
        var moved = Frame(1050) with { Party = new PartyMemberSnapshot[] { new() { ObjectId = 4, PositionYalms = Vector3.One } } };
        builder.Populate(in moved, sink, second);
        Assert.Equal(1, second.TetherCount);
        Assert.Equal(Vector2.One, second.Tethers[0].Target);
        Assert.Equal(new Vector2(5, 9), first.Tethers[0].Target);
        builder.Populate(Frame(1100, tether with { Kind = CombatEventKind.TetherBroken, TargetObjectId = null }), sink, first);
        Assert.Equal(0, first.TetherCount);
    }

    [Fact]
    public void BreakingFromEitherEndpointKeepsUnrelatedAndReboundTethers()
    {
        var builder = new RadarGuideBuilder();
        var sink = new EncounterMechanicSink();
        var snapshot = new RadarRenderSnapshot();
        var link = new CombatEvent(CombatEventKind.Tether, 2, 8, 1000, 0, 1, 4);
        var broken = link with { Kind = CombatEventKind.TetherBroken };
        builder.Populate(Frame(1000, link), sink, snapshot);
        builder.Populate(Frame(1010, broken with { ActorObjectId = 4, ActionId = 9, TargetObjectId = null }), sink, snapshot);
        Assert.Equal(1, snapshot.TetherCount);
        builder.Populate(Frame(1020, broken with { ActorObjectId = 4, TargetObjectId = null }), sink, snapshot);
        Assert.Equal(0, snapshot.TetherCount);

        builder.Populate(Frame(1030, link, link with { TargetObjectId = 5 }), sink, snapshot);
        builder.Populate(Frame(1040, broken), sink, snapshot);
        Assert.Equal(1, snapshot.TetherCount);
        builder.Populate(Frame(1050, broken with { ActorObjectId = 5, TargetObjectId = 2 }), sink, snapshot);
        Assert.Equal(0, snapshot.TetherCount);
    }

    [Theory]
    [InlineData(7000L, 123u, 1ul)]
    [InlineData(1001L, 321u, 1ul)]
    [InlineData(1001L, 123u, 2ul)]
    [InlineData(990L, 123u, 1ul)]
    public void StaleOrCrossSessionLinksExpire(long time, uint territory, ulong session)
    {
        var builder = new RadarGuideBuilder();
        var sink = new EncounterMechanicSink();
        var snapshot = new RadarRenderSnapshot();
        builder.Populate(Frame(1000, new CombatEvent(CombatEventKind.Tether, 2, 8, 1000, 0, 1, 1)), sink, snapshot);
        Assert.Equal(1, snapshot.TetherCount);
        builder.Populate(Frame(time) with { Header = new CombatFrameHeader(time, territory, session) }, sink, snapshot);
        Assert.Equal(0, snapshot.TetherCount);
    }

    [Fact]
    public void StackGuideUsesSoakDiskOrNearestLinePointAndStopsAtSettlement()
    {
        var builder = new RadarGuideBuilder();
        var sink = new EncounterMechanicSink();
        var snapshot = new RadarRenderSnapshot { SelfPosition = new Vector2(3, 5), NowSec = 1f };
        sink.BeginFrame(1f);
        var goal = new GoalHintSpec { Kind = GoalHintKind.StackOnAlly, TargetXZ = new Vector2(10, 0), RadiusYalms = 6, EndSec = 5f };
        sink.SubmitGoal(in goal);
        builder.Populate(Frame(), sink, snapshot);
        Assert.Equal(goal.TargetXZ, snapshot.StackPoint);
        Assert.Equal(6f, snapshot.StackRadius);

        sink.BeginFrame(2f);
        sink.SubmitGoal(goal with { Kind = GoalHintKind.LineStack, OriginXZ = Vector2.Zero, LengthYalms = 20, RadiusYalms = 1f });
        builder.Populate(Frame(2000), sink, snapshot);
        Assert.True(snapshot.StackPoint.HasValue);
        Assert.True(Vector2.Distance(snapshot.StackPoint.Value, new Vector2(3f, 0f)) < 0.001f);
        Assert.Equal(0f, snapshot.StackRadius);
        snapshot.NowSec = 5f;
        builder.Populate(Frame(5000), sink, snapshot);
        Assert.Null(snapshot.StackPoint);
    }
}
