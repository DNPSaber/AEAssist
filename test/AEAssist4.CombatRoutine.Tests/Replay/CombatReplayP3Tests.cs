using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Optimize;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Replay;

/// <summary>
/// P3 CombatReplay 分层候选采样、构建期炮台分析训练集守卫与 V2.0 帕累托 CVaR-20% 比较器回归测试。
/// </summary>
public sealed class CombatReplayP3Tests
{
    [Fact]
    public void StratifyKillCandidatesTrimsOutliersBucketsQuartilesAndCapsPerReport()
    {
        var pool = new List<FflogsRankedFightCandidate>();
        // Add extreme outliers (very fast / very slow) plus 24 normal fights across 12 reports.
        pool.Add(new FflogsRankedFightCandidate { ReportCode = "FASTOUT", FightId = 1, DurationMs = 100_000, JobClass = "BlackMage" });
        pool.Add(new FflogsRankedFightCandidate { ReportCode = "SLOWOUT", FightId = 1, DurationMs = 999_000, JobClass = "BlackMage" });

        for (var r = 0; r < 10; r++)
        {
            var code = $"R{r:00}";
            for (var f = 1; f <= 3; f++)
            {
                pool.Add(new FflogsRankedFightCandidate
                {
                    ReportCode = code,
                    FightId = f,
                    DurationMs = 500_000 + (r * 15_000) + (f * 2_000),
                    JobClass = "BlackMage"
                });
            }
        }

        var (selected, backfill) = FflogsV2Client.StratifyKillCandidates(pool, count: 16, trainRatio: 0.70, maxPerReport: 2, requireRoleFilter: "magic");

        Assert.Equal(16, selected.Count);
        Assert.DoesNotContain(selected, static c => c.ReportCode == "FASTOUT" || c.ReportCode == "SLOWOUT");

        var perReport = selected.GroupBy(static c => c.ReportCode).ToDictionary(g => g.Key, g => g.Count());
        Assert.All(perReport.Values, static cnt => Assert.True(cnt <= 2));

        var buckets = selected.Select(static c => c.Bucket).Distinct().ToList();
        Assert.Equal(4, buckets.Count);

        var trainCount = selected.Count(static c => c.Split == "train");
        var holdoutCount = selected.Count(static c => c.Split == "holdout");
        Assert.True(trainCount >= 10 && holdoutCount >= 4);
        Assert.NotEmpty(backfill);
    }

    [Fact]
    public void TurretAnalysisMinerBlocksHoldoutLeakageAndAggregatesTrainBuckets()
    {
        var track = new ReplayActorTrack
        {
            ActorId = 1,
            ObjectId = 1UL,
            Kind = ReplayEntityKind.Player,
            JobId = JobId.BlackMage,
            Role = JobRole.MagicDps,
            Waypoints =
            [
                new ReplayActorWaypoint(0, 0f, 0f, 0f),
                new ReplayActorWaypoint(1_000, 0.1f, 0f, 0f),
                new ReplayActorWaypoint(2_000, 4.0f, 0f, 0f),
                new ReplayActorWaypoint(3_000, 4.0f, 0f, 0f)
            ]
        };
        var tape = new EncounterTape
        {
            EncounterKey = "fru",
            Timeline = new ReplayFightTimeline
            {
                FightKey = "TEST_1",
                DurationMs = 3_000,
                Actors = [track],
                Events = []
            }
        };
        var phases = new[] { new EncounterPhaseDefinition("p1", 3_000L) };

        // Must reject requested split != train.
        Assert.Throws<InvalidOperationException>(() =>
            TurretAnalysisMiner.Mine(
                "fru",
                "holdout",
                [new TurretAnalysisInputFight(tape, "train", "TEST_1")],
                phases));

        // Must reject any fight tagged holdout even when requestedSplit == train.
        Assert.Throws<InvalidOperationException>(() =>
            TurretAnalysisMiner.Mine(
                "fru",
                "train",
                [new TurretAnalysisInputFight(tape, "holdout", "TEST_1")],
                phases));

        // Valid train-only mining aggregates 1000ms buckets accurately.
        var report = TurretAnalysisMiner.Mine(
            "fru",
            "train",
            [new TurretAnalysisInputFight(tape, "train", "TEST_1")],
            phases,
            bucketMs: 1000L,
            preferredJobId: JobId.BlackMage);

        Assert.True(report.BuildTimeOnly);
        Assert.Equal("train", report.Split);
        Assert.Equal(1, report.TrainFightCount);
        var p1 = Assert.Single(report.Phases);
        Assert.Equal(3, p1.Buckets.Count);
        Assert.Equal(0.0, p1.Buckets[0].MoveProbability, 1e-6);
        Assert.Equal(1.0, p1.Buckets[1].MoveProbability, 1e-6);
        Assert.True(p1.Buckets[1].DisplacementP95Yalms >= 3.5);
    }

    [Fact]
    public void CompareParetoV2AndComputeCvar20EnforceTurretHardGatesBeforeEpps()
    {
        var survivedZeroInterrupt = new MatrixVariantSummary
        {
            Label = "safe",
            AllSurvived = true,
            TotalUnforcedCastInterrupts = 0,
            AnyScriptTripped = false,
            Cvar20EffectivePotencyPerSec = 100.0,
            MeanEffectivePotencyPerSec = 105.0
        };
        var higherEppsWithUnforcedInterrupt = new MatrixVariantSummary
        {
            Label = "greedy-interrupt",
            AllSurvived = true,
            TotalUnforcedCastInterrupts = 1,
            AnyScriptTripped = false,
            Cvar20EffectivePotencyPerSec = 150.0,
            MeanEffectivePotencyPerSec = 160.0
        };
        var trippedScript = new MatrixVariantSummary
        {
            Label = "tripped",
            AllSurvived = true,
            TotalUnforcedCastInterrupts = 0,
            AnyScriptTripped = true,
            Cvar20EffectivePotencyPerSec = 200.0,
            MeanEffectivePotencyPerSec = 210.0
        };

        Assert.True(TriAxisMatrixRunner.CompareParetoV2(survivedZeroInterrupt, higherEppsWithUnforcedInterrupt) < 0);
        Assert.True(TriAxisMatrixRunner.CompareParetoV2(survivedZeroInterrupt, trippedScript) < 0);

        var cvar20 = TriAxisMatrixRunner.ComputeCvar20([50, 100, 100, 100, 100, 100, 100, 100, 100, 100]);
        Assert.Equal(75.0, cvar20, 1e-6);
    }
}
