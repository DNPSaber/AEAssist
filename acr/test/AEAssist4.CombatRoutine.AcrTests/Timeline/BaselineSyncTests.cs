using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>用真实副本基准轴检验阶段时钟在重复读条、分支技能和机制跳过时的校时行为。</summary>
public sealed class BaselineSyncTests
{
    [Fact]
    public void TopP1RepeatedFlamethrowersAndMissilesKeepClockWithinHalfASecond()
    {
        var tracker = LoadTracker("ultimate", "top");
        Assert.Equal("p1", Tick(tracker, 0).PhaseId);
        Tick(tracker, 10_799, 31491);
        Tick(tracker, 20_924, 31495);
        Tick(tracker, 64_132, 31499);
        Tick(tracker, 73_273, 32368);
        Tick(tracker, 75_300, 32368);

        // 一场实录的导弹读条，每轮取第一条，保留实际轮间隔。
        long[] missileCasts = [78_840, 80_856, 82_861, 84_869, 86_878, 88_881, 90_844, 92_851, 94_861, 96_867];
        foreach (var at in missileCasts)
            Tick(tracker, at, 31500);

        var end = Tick(tracker, 108_000);
        Assert.Equal("p1", end.PhaseId);
        Assert.InRange(end.PhaseElapsedMs, 107_500, 108_500);
    }

    [Theory]
    [InlineData(46299u, 46298u)]
    [InlineData(46298u, 46299u)]
    public void M12sP3EachRoundUsesOneSyncAcrossCastVariants(uint firstVariant, uint otherVariant)
    {
        var tracker = LoadTracker("savage", "m12s");
        Assert.Equal("p1", Tick(tracker, 0).PhaseId);
        var entry = Tick(tracker, 11_000, 46376);
        Assert.Equal("p3", entry.PhaseId);
        Assert.Equal(0, entry.PhaseElapsedMs);

        Assert.Equal(25_100, Tick(tracker, 36_100, 46300).PhaseElapsedMs);
        Assert.Equal(25_978, Tick(tracker, 36_400, firstVariant).PhaseElapsedMs);
        Assert.Equal(26_228, Tick(tracker, 36_650, otherVariant).PhaseElapsedMs);

        Assert.Equal(47_420, Tick(tracker, 57_600, otherVariant, firstVariant).PhaseElapsedMs);
        Assert.Equal(47_670, Tick(tracker, 57_850, firstVariant, otherVariant).PhaseElapsedMs);
    }

    [Theory]
    // 跳过中间连击的实录、普通第二轮（漏掉第一轮）、以及超过窗口的迟到记录。
    [InlineData(234_971L, 257_313L, 279_320L)]
    [InlineData(null, 280_173L, 279_320L)]
    [InlineData(234_971L, 284_321L, 284_321L)]
    public void TeaP6SecondIrresistibleGraceSyncsWithinItsWindow(long? firstCastAt, long secondCastAt, long expectedElapsed)
    {
        var tracker = LoadTracker("ultimate", "tea", initialPhaseId: "p6");
        Assert.Equal("p6", Tick(tracker, 0).PhaseId);
        if (firstCastAt is { } first)
            Assert.Equal(first, Tick(tracker, first, 18580).PhaseElapsedMs);

        Assert.Equal(expectedElapsed, Tick(tracker, secondCastAt, 18580).PhaseElapsedMs);
        Assert.Equal(expectedElapsed + 1_000, Tick(tracker, secondCastAt + 1_000, 18580).PhaseElapsedMs);
    }

    private static EncounterPhaseTracker LoadTracker(string category, string encounter, string? initialPhaseId = null)
    {
        var path = Path.Combine(RepositoryRoots.Find(), "config", "timelines", "_baseline", "encounters", category,
            $"{encounter}.encounter.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var schedule = TimelineScheduleReader.Read(document.RootElement.GetProperty("schedule"), path);
        var graph = schedule.PhaseGraph;
        Assert.NotNull(graph);
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(initialPhaseId is null ? graph : new TimelinePhaseGraph(initialPhaseId, graph.Phases));
        return tracker;
    }

    private static TimelinePhaseState Tick(EncounterPhaseTracker tracker, long at, params uint[] casts)
    {
        var events = casts.Select((action, index) => new CombatEvent(
            CombatEventKind.CastStarted, (ulong)index + 1, action, at, 1, (ulong)at + (ulong)index)).ToArray();
        var frame = default(CombatFrame) with
        {
            Header = new CombatFrameHeader(at, 0, 1),
            Encounter = default(EncounterSnapshot) with { InCombat = true },
            Events = new CombatEventBatch(at, at, default, events)
        };
        return tracker.Tick(in frame);
    }
}
