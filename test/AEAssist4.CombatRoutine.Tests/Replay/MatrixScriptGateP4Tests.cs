using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Optimize;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Replay;

/// <summary>
/// P4 回归测试：验证 <see cref="TriAxisMatrixRunner.RunTrainHoldout"/> 在启用时间轴且提供职业脚本时，
/// 若任意回放 <c>TimelineLoaded == false</c>，硬门禁必须置 <c>AllScriptsLoaded = false</c>、
/// <c>OverfitAlert = true</c>、<c>Promoted = false</c>（<c>"holdout-script-not-loaded"</c>）。
/// </summary>
public sealed class MatrixScriptGateP4Tests
{
    private static EncounterTape MakeTape(string key) => new()
    {
        EncounterKey = "fru",
        Timeline = new ReplayFightTimeline
        {
            FightKey = key,
            DurationMs = 10_000L,
            Actors = [],
            Events = []
        }
    };

    private static TriEngineReplayReport MakeReport(bool timelineLoaded, bool scriptLoaded, double epps = 200.0) => new()
    {
        TimelineLoaded = timelineLoaded,
        TimelineScriptLoaded = scriptLoaded,
        TimelineScriptTripped = false,
        Scorecard = new FourDimScorecard
        {
            UnplannedHits = 0,
            FatalViolations = 0,
            UnforcedCastInterrupts = 0,
            EffectivePotencyPerSec = epps,
            LeyLinesSpatialHasteEfficiency = 1.0,
            StationaryTimeRatio = 0.9,
            ActiveGcdUptime = 0.98
        }
    };

    [Fact]
    public void RunTrainHoldoutRejectsUnloadedTimelineOnHoldoutWithExplicitReason()
    {
        var trainTapes = new[] { MakeTape("TRAIN_1") };
        var holdoutTapes = new[] { MakeTape("HOLDOUT_1") };
        var variant = new MatrixVariantSpec(
            "fru-blm",
            new TriEngineReplayOptions
            {
                EnableTimeline = true,
                JobTimelineJson = "data/packs/_official/duties/fru/timeline/jobs/ai.blm/fru.job.json"
            });

        var runner = new TriAxisMatrixRunner((tape, _) =>
            string.Equals(tape.Timeline.FightKey, "TRAIN_1", StringComparison.Ordinal)
                ? MakeReport(timelineLoaded: true, scriptLoaded: true)
                : MakeReport(timelineLoaded: false, scriptLoaded: false));

        var report = runner.RunTrainHoldout("strategy", trainTapes, holdoutTapes, [variant]);
        var winner = Assert.Single(report.Variants);

        Assert.True(winner.AllScriptsLoaded);
        Assert.NotNull(winner.HoldoutSummary);
        Assert.False(winner.HoldoutSummary.AllScriptsLoaded);
        Assert.True(winner.OverfitAlert);
        Assert.True(report.OverfitAlert);
        Assert.False(report.Promoted);
        Assert.Equal("holdout-script-not-loaded", winner.RejectionReason);
        Assert.Equal("holdout-script-not-loaded", report.WinnerReason);
    }

    [Fact]
    public void RunTrainHoldoutRejectsUnloadedTimelineOnTrainToo()
    {
        var trainTapes = new[] { MakeTape("TRAIN_1") };
        var holdoutTapes = new[] { MakeTape("HOLDOUT_1") };
        var variant = new MatrixVariantSpec(
            "fru-blm",
            new TriEngineReplayOptions
            {
                EnableTimeline = true,
                JobTimelineJson = "data/packs/_official/duties/fru/timeline/jobs/ai.blm/fru.job.json"
            });

        var runner = new TriAxisMatrixRunner((tape, _) =>
            string.Equals(tape.Timeline.FightKey, "TRAIN_1", StringComparison.Ordinal)
                ? MakeReport(timelineLoaded: false, scriptLoaded: false)
                : MakeReport(timelineLoaded: true, scriptLoaded: true));

        var report = runner.RunTrainHoldout("strategy", trainTapes, holdoutTapes, [variant]);
        var winner = Assert.Single(report.Variants);

        Assert.False(winner.AllScriptsLoaded);
        Assert.NotNull(winner.HoldoutSummary);
        Assert.True(winner.HoldoutSummary.AllScriptsLoaded);
        Assert.False(winner.OverfitAlert);
        Assert.False(report.Promoted);
        Assert.Equal("train-script-not-loaded", report.WinnerReason);
    }

    [Fact]
    public void BuildFromFflogsExcludesInactivePhantomNonPlayerActorsWhenEventsExist()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "TEST",
            FightId = 1,
            StartTime = 0L,
            EndTime = 10_000L,
            Actors =
            [
                new FflogsEncounterActor(1L, 0L, "Hero", "Player", "BlackMage"),
                new FflogsEncounterActor(10L, 17822L, "Fatebreaker", "NPC", "Boss"),
                new FflogsEncounterActor(99L, 8888L, "Kefka", "NPC", "Boss"),
                new FflogsEncounterActor(100L, 9999L, "Promise of Eden", "NPC", "NPC"),
                new FflogsEncounterActor(101L, 17823L, "AugmentHelper", "NPC", "NPC")
            ],
            Events =
            [
                new FflogsEncounterEvent
                {
                    Timestamp = 1_000L,
                    Type = "cast",
                    SourceId = 10L,
                    TargetId = 1L,
                    AbilityGameId = 40144u,
                    AbilityName = "Burnished Glory"
                }
            ]
        };

        var augment = new ReplayAugmentDocument
        {
            InitialEntities =
            [
                new ReplayAugmentEntitySpec
                {
                    ActorId = 101L,
                    DataId = 17823u,
                    Name = "AugmentHelper",
                    Kind = "Helper",
                    X = 100f,
                    Z = 100f,
                    IsTargetable = false
                }
            ]
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle, augment);

        Assert.Contains(timeline.Actors, a => a.ActorId == 1L);
        Assert.Contains(timeline.Actors, a => a.ActorId == 10L);
        Assert.Contains(timeline.Actors, a => a.ActorId == 101L);
        Assert.DoesNotContain(timeline.Actors, a => a.ActorId == 99L);
        Assert.DoesNotContain(timeline.Actors, a => a.ActorId == 100L);
    }

    [Fact]
    public void BuildFromFflogsExcludesPetSourcedCastEvents()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "TEST",
            FightId = 1,
            StartTime = 0L,
            EndTime = 10_000L,
            Actors =
            [
                new FflogsEncounterActor(1L, 0L, "Hero", "Player", "Scholar"),
                new FflogsEncounterActor(10L, 17822L, "Fatebreaker", "NPC", "Boss"),
                new FflogsEncounterActor(225L, 1008L, "Eos", "Pet", "Pet"),
                new FflogsEncounterActor(300L, 0L, "Limit Break", "NPC", "LimitBreak")
            ],
            Events =
            [
                new FflogsEncounterEvent
                {
                    Timestamp = 1_000L,
                    Type = "cast",
                    SourceId = 10L,
                    TargetId = 1L,
                    AbilityGameId = 40144u,
                    AbilityName = "Burnished Glory"
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 2_000L,
                    Type = "cast",
                    SourceId = 225L,
                    TargetId = 1L,
                    AbilityGameId = 802u,
                    AbilityName = "Embrace"
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 3_000L,
                    Type = "begincast",
                    SourceId = 300L,
                    TargetId = 10L,
                    AbilityGameId = 199u,
                    AbilityName = "Shield Wall"
                }
            ]
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);

        Assert.Contains(timeline.Events, e => e.ActionId == 40144u && e.Kind == ReplayTimelineEventKind.ActionEffect);
        Assert.DoesNotContain(timeline.Events, e => e.ActionId == 802u);
        Assert.DoesNotContain(timeline.Events, e => e.ActionId == 199u);
    }
}
