using System.Text.Json;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Simulation;
using AEAssist4.Studio;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>Covers import, phase timing, and job window adjustments.</summary>
public sealed partial class CombatReplayAndStudioTests
{
    private const string TwoPhaseCache = """
        {
          "cacheSchemaVersion":2,"reportCode":"report","fightId":1,"territoryId":733,
          "startTime":200000,"endTime":380000,
          "phaseTransitions":[{"id":1,"startTime":200000},{"id":2,"startTime":290000}],
          "actors":[
            {"id":1,"name":"P1","type":"Player","subType":"Bard"},
            {"id":2,"name":"P2","type":"Player","subType":"Warrior"},
            {"id":3,"gameID":8159,"name":"Boss","type":"Boss"},
            {"id":4,"gameID":13117,"name":"Ally","type":"NPC","subType":"NPC"}
          ],
          "events":[
            {"timestamp":210000,"type":"begincast","sourceID":3,"abilityGameID":708,"duration":4000},
            {"timestamp":210500,"type":"damage","sourceID":3,"targetID":4,"abilityGameID":710,"amount":10000},
            {"timestamp":211000,"type":"begincast","sourceID":4,"targetID":3,"abilityGameID":711,"duration":2000},
            {"timestamp":214000,"type":"damage","sourceID":3,"targetID":1,"abilityGameID":708,"amount":60000,"targetMaxHitPoints":100000},
            {"timestamp":214050,"type":"damage","sourceID":3,"targetID":2,"abilityGameID":708,"amount":56000,"targetMaxHitPoints":120000},
            {"timestamp":230000,"type":"damage","sourceID":2,"targetID":3,"abilityGameID":999,"amount":850000},
            {"timestamp":298000,"type":"begincast","sourceID":3,"abilityGameID":709,"duration":3000},
            {"timestamp":301000,"type":"damage","sourceID":3,"targetID":2,"abilityGameID":709,"amount":99000,"targetMaxHitPoints":120000}
          ]
        }
        """;

    [Fact]
    public void CachedReportUsesPullRelativePhasesAndGroupsRaidDamage()
    {
        var draft = StudioTimelineAnalyzer.Analyze(ReplayInputLoader.LoadFromFflogsJson(TwoPhaseCache));
        Assert.Equal([0L, 90000L], draft.Phases.Select(p => p.AtMs));
        Assert.Collection(draft.Events,
            raid =>
            {
                Assert.Equal("Raidwide", raid.Kind);
                Assert.Equal("High", raid.Severity);
                Assert.Equal(60000L, raid.PeakDamage);
                Assert.Equal(2, raid.Targets);
                Assert.Equal(10000L, raid.AtMs);
                Assert.Equal(4000L, raid.ImpactOffsetMs);
            },
            tank => Assert.Equal("TankBuster", tank.Kind));

        draft.Events[1] = draft.Events[1] with { AtMs = 98500L };
        var encounter = StudioTimelineComposer.Compose(draft);
        using var document = JsonDocument.Parse(encounter.Json);
        var schedule = document.RootElement.GetProperty("schedule");
        var second = schedule.GetProperty("phaseGraph").GetProperty("phases")[1];
        Assert.Equal(8500L, second.GetProperty("events")[0].GetProperty("offsetMs").GetInt64());
        Assert.Equal(8500L, second.GetProperty("syncPoints")[0].GetProperty("expectedOffsetMs").GetInt64());
        Assert.Equal(180000L, TimelineScheduleReader.Read(schedule, "test").LengthMs);

        draft.Phases[1] = draft.Phases[1] with { AtMs = 0L };
        Assert.Throws<InvalidDataException>(() => StudioTimelineComposer.Compose(draft));
    }

    [Fact]
    public void FriendlyNpcCastsStayOutOfDraftAndPreview()
    {
        var tape = ReplayInputLoader.LoadFromFflogsJson(TwoPhaseCache);
        Assert.True(Assert.Single(tape.Actors, a => a.ActorId == 4).IsFriendlyNpc);
        Assert.Contains(tape.Events, e => e.ActionId == 711 && e.SourceDataId == 13117);
        Assert.Equal([708u, 709u], StudioTimelineAnalyzer.Analyze(tape).Events.Select(e => e.ActionId));
        Assert.Equal([10000L, 98000L], StudioReplayTape.Build(tape, null).CastTrack.Select(c => c.StartMs));
    }

    [Fact]
    public void CachedDamageUsesTheActorMaximumWhenTheHitOmitsIt()
    {
        var input = TwoPhaseCache.Replace("\"amount\":99000,\"targetMaxHitPoints\":120000", "\"amount\":99000");
        var tape = ReplayInputLoader.LoadFromFflogsJson(input);
        var hit = Assert.Single(StudioTimelineAnalyzer.Analyze(tape).Events, e => e.ActionId == 709);
        Assert.Equal("High", hit.Severity);
        Assert.Equal("damage", hit.Evidence);
    }

    [Fact]
    public void DenseEncounterKeepsEverySyncPointAndCalibratesLateCastsInBothPhases()
    {
        static StudioDraftEvent Cast(long at, uint action) =>
            new(at, action, $"Cast {action}", 500, 500, "Mechanic", "Low", "cast");

        var casts = Enumerable.Range(1, 43).Select(i => Cast(i * 1000, (uint)(1000 + i)))
            .Concat(Enumerable.Range(1, 46).Select(i => Cast(51000, (uint)(2000 + i))))
            .Append(Cast(97000, 2047)).ToArray();
        var draft = new StudioTimelineDraft(733, 100000,
            [new StudioDraftPhase(0, "pull"), new StudioDraftPhase(50000, "recorded")], casts);
        using var document = JsonDocument.Parse(StudioTimelineComposer.Compose(draft).Json);
        var schedule = TimelineScheduleReader.Read(document.RootElement.GetProperty("schedule"), "dense encounter");
        var phases = schedule.PhaseGraph!.Phases;
        Assert.Equal([43, 47], phases.Select(phase => phase.SyncPoints.Count));
        Assert.Equal([43, 47], phases.Select(phase => phase.Events.Count));

        var world = new SimulatedCombatWorld();
        var boss = new EntitySnapshot(7, 100, CombatEntityCategory.Hostile, System.Numerics.Vector3.Zero,
            1, 0, null, null, null, null, true, true, false, true, 10000, 10000, null, null, null) { IsBoss = true };
        world.SetEntities([new SimEntity(boss, "Boss")]);
        world.SetSchedule(new FightSchedule(schedule));
        world.Advance(42000);
        world.StartNpcCast(7, 1043, 500);
        world.Advance(1);
        Assert.InRange(world.PhaseElapsedMs, 43000L, 43001L);
        world.Advance(50000 - world.PhaseElapsedMs);
        Assert.Equal("p2", world.CurrentPhaseId);
        world.Advance(46000);
        world.StartNpcCast(7, 2047, 500);
        world.Advance(1);
        Assert.InRange(world.PhaseElapsedMs, 47000L, 47001L);
    }

    [Fact]
    public void RepeatedCastsRetainMechanicsAndUseDisjointInclusiveWindows()
    {
        var times = new long[] { 1000, 1000, 1001, 1003, 6003, 16000 };
        var draft = new StudioTimelineDraft(733, 30000, [new StudioDraftPhase(0, "pull")],
            times.Select(t => new StudioDraftEvent(t, 101, "Repeated cast", 500, 500, "Mechanic", "Low", "cast")).ToArray());
        using var document = JsonDocument.Parse(StudioTimelineComposer.Compose(draft).Json);
        var schedule = TimelineScheduleReader.Read(document.RootElement.GetProperty("schedule"), "repeated actions");
        var phase = Assert.Single(schedule.PhaseGraph!.Phases);
        Assert.Equal(times.Length, phase.Events.Count);
        Assert.Equal(times.Distinct(), phase.SyncPoints.Select(p => p.ExpectedOffsetMs));
        for (var i = 1; i < phase.SyncPoints.Count; i++)
        {
            var left = phase.SyncPoints[i - 1];
            var right = phase.SyncPoints[i];
            Assert.True(left.ExpectedOffsetMs + left.WindowAfterMs < right.ExpectedOffsetMs - right.WindowBeforeMs);
        }
        Assert.Equal(2500L, phase.SyncPoints[^1].WindowBeforeMs);
    }

    [Theory]
    [InlineData("recorded", "party-hp-delta", "Medium")]
    [InlineData("peak", "party-hp-peak", "High")]
    [InlineData("ambiguous", "cast", "Low")]
    [InlineData("missing", "cast", "Low")]
    [InlineData("death", "cast", "Low")]
    [InlineData("phase", "cast", "Low")]
    [InlineData("late", "cast", "Low")]
    public void DelayedPartyHpUsesOnlyUnambiguousRecentCasts(string mode, string evidence, string severity)
    {
        var rows = new List<string>
        {
            """{"t":0,"ev":"combat.start","d":{"territoryId":733,"durationMs":9000}}""",
            """{"t":0,"ev":"enc.target_seen","d":{"actorId":7,"entityKind":"Boss","dataId":8159,"x":0,"z":0}}""",
            """{"t":100,"ev":"enc.event","d":{"actorId":7,"kind":"CastStarted","actionId":707,"castTotalMs":2000}}""",
        };
        void Frame(long t, int hp, int count = 4)
        {
            var actors = Enumerable.Range(1, count).Select(id => new
            {
                id, hp, kind = "player", x = id, z = 0, maxHp = mode == "recorded" ? 100000 : 0,
            });
            rows.Add(JsonSerializer.Serialize(new { t, ev = "frame.actors", d = new { actors } }));
        }
        Frame(1900, 80000);
        rows.Add("""{"t":2100,"ev":"enc.event","d":{"actorId":7,"kind":"ActionEffect","actionId":707,"targetId":1}}""");
        if (mode == "ambiguous")
            rows.Add("""{"t":2110,"ev":"enc.event","d":{"actorId":7,"kind":"ActionEffect","actionId":708,"targetId":2}}""");
        if (mode == "phase")
            rows.Add("""{"t":2200,"ev":"enc.phase.transition","d":{"toPhase":"two"}}""");
        Frame(2400, mode == "death" ? 0 : 80000, mode == "missing" ? 1 : 4);
        Frame(2900, 80000);
        Frame(mode == "late" ? 3700 : 3450, 50000);
        rows.Add("""{"t":9000,"ev":"combat.end","d":{"durationMs":9000}}""");
        var tape = ReplayInputLoader.LoadFromCombatLogJsonl(string.Join('\n', rows));
        var item = Assert.Single(StudioTimelineAnalyzer.Analyze(tape).Events);
        Assert.Equal(evidence, item.Evidence);
        Assert.Equal(severity, item.Severity);
        Assert.Equal(evidence == "cast" ? 0 : 4, item.Targets);
        Assert.Equal(evidence == "cast" ? 0L : 30000L, item.PeakDamage);
    }

    [Fact]
    public void GeneratedWindowsFollowEditedPhaseTimesAndRejectCrossPhaseMoves()
    {
        var draft = StudioTimelineAnalyzer.Analyze(ReplayInputLoader.LoadFromFflogsJson(TwoPhaseCache));
        var encounter = StudioTimelineComposer.Compose(draft);
        const string script = """
            public class Plan
            {
                public void Configure(dynamic plan)
                {
                    plan.AllowBurstWindow("p2", 5000, 25000);
                    plan.OnMechanic("p2_709_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                        .UseCommand("mit.party.example");
                }
            }
            """;
        var first = new StudioGeneratedPlan(encounter);
        first.Read(script, []);
        Assert.Equal([95000L, 98000L], first.Windows.Select(w => w.AtMs));
        var edited = new StudioGeneratedPlan(encounter).Read(script, new()
        {
            [first.Windows[0].Key] = 96000L,
            [first.Windows[1].Key] = 98500L,
        });
        var reopened = new StudioGeneratedPlan(encounter);
        reopened.Read(edited, []);
        Assert.Equal([96000L, 98500L], reopened.Windows.Select(w => w.AtMs));
        Assert.Equal([20000L, 2000L], reopened.Windows.Select(w => w.DurationMs));
        Assert.Throws<InvalidDataException>(() =>
            new StudioGeneratedPlan(encounter).Read(script, new() { [first.Windows[0].Key] = 89999L }));
    }

    [Fact]
    public void TapePreviewInterpolatesTheRequestedPlayerAndKeepsOriginalHitTimes()
    {
        var input = TwoPhaseCache
            .Replace("\"amount\":60000", "\"amount\":60000,\"targetResources\":{\"x\":10000,\"y\":10200}")
            .Replace("\"amount\":56000", "\"amount\":56000,\"targetResources\":{\"x\":9900,\"y\":10000}")
            .Replace("\"amount\":99000", "\"amount\":99000,\"targetResources\":{\"x\":10300,\"y\":10000}");
        var timeline = ReplayInputLoader.LoadFromFflogsJson(input);
        var tank = Assert.Single(timeline.Actors, actor => actor.JobId == JobId.Warrior);
        var tape = StudioReplayTape.Build(timeline, tank.PartyPosition.ToString());
        Assert.Equal(tank.PartyPosition.ToString(), tape.PartyPosition);
        Assert.Equal([0L, 90000L], tape.PhaseTrack.Select(b => b.StartMs));
        Assert.Equal([14000L, 14050L, 101000L], tape.DamageTrack.Select(b => b.StartMs));
        Assert.Equal(180000L, tape.Frames[^1].AtMs);
        var sample = Assert.Single(tape.Frames, f => f.AtMs == 50000L);
        tank.SamplePoseAt(sample.AtMs, out var pose, out _, out _, out _);
        Assert.Equal(pose.X, sample.ClientX);
        Assert.True(sample.ClientX > tape.Frames[0].ClientX && sample.ClientX < tape.Frames[^1].ClientX);
    }

    [Fact]
    public void CombatLogEstimatesOnlyUnambiguousHpDrops()
    {
        var timeline = ReplayInputLoader.LoadFromCombatLogJsonl("""
            {"t":0,"ev":"combat.start","d":{"territoryId":733,"durationMs":60000}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":7,"entityKind":"Boss","dataId":8159,"x":0,"z":0}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":1,"entityKind":"Player","partyPos":"MT","jobId":"Warrior","x":7,"z":2,"maxHp":100000}}
            {"t":1000,"ev":"frame.actors","d":{"actors":[{"id":1,"kind":"player","x":7,"z":2,"hp":100000}]}}
            {"t":1200,"ev":"enc.event","d":{"actorId":7,"kind":"ActionEffect","actionId":709,"targetId":1}}
            {"t":1500,"ev":"frame.actors","d":{"actors":[{"id":1,"kind":"player","x":7,"z":2,"hp":45000}]}}
            {"t":1600,"ev":"enc.event","d":{"actorId":7,"kind":"ActionEffect","actionId":710,"targetId":1}}
            {"t":1700,"ev":"enc.event","d":{"actorId":7,"kind":"ActionEffect","actionId":711,"targetId":1}}
            {"t":2000,"ev":"frame.actors","d":{"actors":[{"id":1,"kind":"player","x":7,"z":2,"hp":1}]}}
            {"t":50000,"ev":"enc.phase.transition","d":{"toPhase":"two"}}
            {"t":60000,"ev":"combat.end","d":{"durationMs":60000}}
            """);
        var draft = StudioTimelineAnalyzer.Analyze(timeline);
        Assert.Equal(50000L, draft.Phases[1].AtMs);
        var hit = Assert.Single(draft.Events);
        Assert.Equal(709u, hit.ActionId);
        Assert.Equal(55000L, hit.PeakDamage);
        Assert.Equal("hp-delta", hit.Evidence);
    }

    [Theory]
    [InlineData(100000, 60000, "Medium", "damage")]
    [InlineData(0, 60000, "High", "damage")]
    [InlineData(0, 0, "Lethal", "damage-peak")]
    public void RecordedDamagePrefersHitMaximumThenActorMaximumThenObservedPeak(
        int hitMax, int actorMax, string severity, string evidence)
    {
        var log = $$$"""
            {"t":0,"ev":"combat.start","d":{"territoryId":733,"durationMs":5000}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":7,"entityKind":"Boss","dataId":8159,"x":0,"z":0}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":1,"entityKind":"Player","jobId":"Warrior","partyPos":"MT","x":7,"z":2}}
            {"t":1000,"ev":"frame.actors","d":{"actors":[{"id":1,"kind":"player","x":7,"z":2,"maxHp":{{{actorMax}}},"hp":32000}]}}
            {"t":1200,"ev":"enc.event","d":{"actorId":7,"kind":"ActionEffect","actionId":709,"targetId":1,"targetMaxHp":{{{hitMax}}},"amount":30000}}
            {"t":5000,"ev":"combat.end","d":{"durationMs":5000}}
            """;
        var tape = ReplayInputLoader.LoadFromCombatLogJsonl(log);
        var hit = Assert.Single(StudioTimelineAnalyzer.Analyze(tape).Events);
        Assert.Equal(30000L, hit.PeakDamage);
        Assert.Equal(severity, hit.Severity);
        Assert.Equal(evidence, hit.Evidence);
        var alias = log.Replace("targetMaxHp", "targetMaxHitPoints", StringComparison.Ordinal);
        var slice = ExportReviewSlice(alias, 0, 5000);
        var fromSlice = Assert.Single(StudioTimelineAnalyzer.Analyze(ReplayInputLoader.LoadFromCombatLogJsonl(slice)).Events);
        Assert.Equal((severity, evidence), (fromSlice.Severity, fromSlice.Evidence));
    }

    [Fact]
    public void FailedEarlyValidationPreservesFindingsWithoutMetrics()
    {
        using var report = JsonDocument.Parse("""
            {
                "passed": false, "summary": "L1 failed", "levels": [{"level":"L1","passed":false}],
                "findings": [{"level":"L1","message":"Invalid phase"}]
            }
            """);
        var validation = StudioTimelineTools.ReadValidationReport(report.RootElement, 1);
        Assert.False(validation.GetProperty("passed").GetBoolean());
        Assert.False(validation.GetProperty("complete").GetBoolean());
        Assert.Equal("L1 failed", validation.GetProperty("summary").GetString());
        Assert.Equal("Invalid phase", validation.GetProperty("findings")[0].GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, validation.GetProperty("metrics").ValueKind);
    }
}
