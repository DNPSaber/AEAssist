using System.Text.Json;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

public sealed class DutyCollectionTests
{
    private sealed class CollectionClock : IClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1000;
    }

    private const string Report = """
        {"owner":"123","duty":786,"items":[
          {"id":8,"name":"Helm","group":3,"groupName":"Fending","collected":true},
          {"id":9,"name":"Ring","group":1,"groupName":"Healing","collected":false}]}
        """;

    [Fact]
    public void DetailsRequireTheCurrentOwnerAndDutyAndNeverUseAggregateProgress()
    {
        var world = new SimulatedCombatWorld();
        world.SetEncounter(world.Encounter with { InCombat = false });
        var player = new MockPlayerState(world) { ContentId = 123 };
        var clock = new CollectionClock();
        var conditions = new MockCondition(world);
        using var plugins = new MockPluginInterface(null!)
        {
            GlamourCollectionAvailable = true,
            GlamourCollectionQuery = _ => true,
            CrossSortCollectionAvailable = true,
            CrossSortCollectionQuery = _ => "9|9"
        };
        var port = new MemApiDutyLoop(plugins, player, null!, conditions, clock, null!, null!);
        Assert.False(port.TryCollectionItems(786, out _));
        var reads = 0;
        plugins.CrossSortCollectionDetails = request =>
        {
            reads++;
            return request == "123|786" ? Report : "unknown";
        };
        Assert.False(port.TryCollectionItems(786, out _));
        Assert.Equal(0, reads);
        clock.ElapsedMs += 500;
        Assert.True(port.TryCollectionItems(786, out var items));
        Assert.Equal(1, reads);
        Assert.Equal(2, items.Length);
        Assert.True(items[0].Collected);
        Assert.False(items[1].Collected);
        Assert.Equal("Healing", items[1].GroupName);
        plugins.CrossSortCollectionDetails = _ => { player.ContentId = 456; return Report; };
        Assert.False(port.TryCollectionItems(786, out var stale));
        Assert.Empty(stale);
        plugins.CrossSortCollectionDetails = _ => Report;
        Assert.False(port.TryCollectionItems(786, out _));
        player.ContentId = 123;
        Assert.False(port.TryCollectionItems(785, out _));
        conditions.IsBetweenAreas51 = true;
        Assert.False(port.TryCollectionItems(786, out _));
    }

    [Fact]
    public void InvalidDetailsAreUnknownNotAnEmptyOrCompletedSet()
    {
        var player = new MockPlayerState(new SimulatedCombatWorld()) { ContentId = 123 };
        using var plugins = new MockPluginInterface(null!);
        foreach (var value in new[]
        {
            "unknown", "1|1", "{}", """{"owner":"123","duty":786,"items":[]}""",
            Report.Replace("\"id\":8", "\"id\":9"),
            Report.Replace(",\"collected\":false", ""),
            Report.Replace("\"group\":3", "\"group\":0"),
            Report.Replace("\"duty\":786", "\"duty\":0,\"duty\":786")
        })
        {
            plugins.CrossSortCollectionDetails = _ => value;
            Assert.False(MemApiDutyLoop.ReadCollectionItems(plugins, player, 786, out var items));
            Assert.Empty(items);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SelectedGearSurvivesSavingAndIsCopiedIndependently(bool useNewtonsoft)
    {
        var loop = new DutyLoopOptions
        {
            StopCollectionComplete = true,
            CollectionProvider = DutyCollectionProvider.CrossSort,
            CollectionGoal = new() { ConditionId = 786, ItemIds = [8, 9] }
        };
        var snapshot = loop.Clone();
        loop.CollectionGoal.ItemIds[0] = 7;
        var saved = useNewtonsoft
            ? Newtonsoft.Json.JsonConvert.DeserializeObject<DutyLoopOptions>(Newtonsoft.Json.JsonConvert.SerializeObject(snapshot))!
            : JsonSerializer.Deserialize<DutyLoopOptions>(JsonSerializer.Serialize(snapshot))!;
        saved.Normalize();
        Assert.Equal(786u, saved.CollectionGoal!.ConditionId);
        Assert.Equal([8u, 9u], saved.CollectionGoal.ItemIds);
    }

    [Fact]
    public void SavedPreferenceOnlyBreaksTiesAndSurvivesPluginReload()
    {
        var loop = JsonSerializer.Deserialize<DutyLoopOptions>("""{"StopCollectionComplete":true}""")!;
        loop.Normalize();
        Assert.Equal(DutyCollectionProvider.GlamourLog, loop.CollectionProvider);
        loop.CollectionProvider = DutyCollectionProvider.CrossSort;
        var saved = JsonSerializer.Deserialize<DutyLoopOptions>(JsonSerializer.Serialize(loop.Clone()))!;
        saved.Normalize();
        Assert.Equal(DutyCollectionProvider.CrossSort, saved.CollectionProvider);

        var world = new SimulatedCombatWorld();
        world.SetEncounter(world.Encounter with { InCombat = false });
        var player = new MockPlayerState(world) { ContentId = 9876543210123456789UL };
        var requests = new List<string>();
        using var plugins = new MockPluginInterface(null!)
        {
            CrossSortCollectionQuery = input => { requests.Add(input); return "19|20"; },
            GlamourCollectionQuery = id => { requests.Add($"glam:{id}"); return true; }
        };
        var port = new MemApiDutyLoop(plugins, player, null!, new MockCondition(world), null!, null!, null!);
        Assert.False(port.TryCollectionComplete(786, saved.CollectionProvider, out _));
        plugins.GlamourCollectionAvailable = true;
        Assert.True(port.TryCollectionComplete(786, saved.CollectionProvider, out var all));
        Assert.True(all);
        plugins.CrossSortCollectionAvailable = true;
        Assert.True(port.TryCollectionComplete(786, saved.CollectionProvider, out all));
        Assert.False(all);
        Assert.True(port.TryCollectionComplete(786, DutyCollectionProvider.GlamourLog, out all));
        Assert.True(all);
        plugins.GlamourCollectionAvailable = false;
        Assert.True(port.TryCollectionComplete(786, DutyCollectionProvider.GlamourLog, out all));
        Assert.False(all);
        plugins.CrossSortCollectionAvailable = false;
        Assert.False(port.TryCollectionComplete(786, saved.CollectionProvider, out _));
        Assert.Equal(["glam:786", "9876543210123456789|786", "glam:786", "9876543210123456789|786"], requests);
    }

    [Theory]
    [InlineData("20|20", true, true)]
    [InlineData("0|20", true, false)]
    [InlineData("19|20", true, false)]
    [InlineData("unknown", false, false)]
    [InlineData("0|0", false, false)]
    [InlineData("21|20", false, false)]
    [InlineData("-1|20", false, false)]
    [InlineData("20|20|20", false, false)]
    [InlineData("20|", false, false)]
    [InlineData(" 1|1", false, false)]
    [InlineData("1|1\0", false, false)]
    [InlineData("4294967296|4294967296", false, false)]
    public void CrossSortOnlyCompletesWithANonemptyVerifiedSet(string response, bool known, bool expected)
    {
        Assert.Equal(known, MemApiDutyLoop.TryReadCollectionProgress(response, out var complete));
        Assert.Equal(expected, complete);
    }

    [Fact]
    public void InvalidOrInterruptedQueriesNeverFallThroughToADifferentCollection()
    {
        var world = new SimulatedCombatWorld();
        world.SetEncounter(world.Encounter with { InCombat = false });
        var player = new MockPlayerState(world);
        var conditions = new MockCondition(world);
        var glamourReads = 0;
        var queries = 0;
        using var plugins = new MockPluginInterface(null!)
        {
            GlamourCollectionAvailable = true,
            CrossSortCollectionAvailable = true,
            GlamourCollectionQuery = _ => { glamourReads++; return true; },
            CrossSortCollectionQuery = _ => { queries++; return "unknown"; }
        };
        var port = new MemApiDutyLoop(plugins, player, null!, conditions, null!, null!, null!);
        const DutyCollectionProvider source = DutyCollectionProvider.CrossSort;
        Assert.False(port.TryCollectionComplete(786, source, out _));
        player.ContentId = 123;
        Assert.False(port.TryCollectionComplete(0, source, out _));
        conditions.IsBetweenAreas51 = true;
        Assert.False(port.TryCollectionComplete(786, source, out _));
        Assert.Equal(0, queries);
        conditions.IsBetweenAreas51 = false;
        Assert.False(port.TryCollectionComplete(786, source, out _));
        Assert.Equal(1, queries);
        plugins.CrossSortCollectionQuery = _ => throw new ObjectDisposedException("CrossSort");
        Assert.False(port.TryCollectionComplete(786, source, out _));
        plugins.CrossSortCollectionQuery = _ => { player.ContentId = 456; return "20|20"; };
        Assert.False(port.TryCollectionComplete(786, source, out var stale));
        Assert.False(stale);
        plugins.CrossSortCollectionQuery = _ => "20|20";
        Assert.True(port.TryCollectionComplete(786, source, out var complete));
        Assert.True(complete);
        Assert.Equal(0, glamourReads);
    }
}
