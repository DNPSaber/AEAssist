using System.Text.Json;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// FFLogs 多日志副本轴生成器回归测试：覆盖纯定时轴、70% 血量转阶段、双门控转阶段、
/// 互斥随机分支（Fire/Ice）、乱序池（A/B 互换收敛到 C）、慢速尾段跳过、
/// 单人死亡防假停手、Lumina 字典补全以及离线缓存与分桶采样。
/// </summary>
public sealed class EncounterGeneratorTests
{
    private static readonly IReadOnlyList<FflogsEncounterActor> StandardActors =
    [
        new(1, 0, "TankOne", "Player", "Warrior"),
        new(2, 0, "HealerOne", "Player", "WhiteMage"),
        new(3, 0, "DpsOne", "Player", "Bard"),
        new(4, 0, "DpsTwo", "Player", "Machinist"),
        new(99, 12345, "Synthetic Boss", "NPC", "Boss"),
    ];

    [Fact]
    public void ReplayUsesObservedStartsNotCompletionsAndChecksRecoveryClock()
    {
        var fight = BuildTimedFight("replay", 1, 120000, 0);
        var oracle = new ReplayOracle(101, ["replay_1"], new() { [12345] = 12345 }, [new("a"), new("b", 10001, Recovery: 10002)]);
        static TimelinePhaseGraph Graph(long recovery) => new("a", [
            new("a", null, null, [], [], [new("b", TimelinePhaseTrigger.AbilityCast(10001)),
                new("b", TimelinePhaseTrigger.AbilityCast(10002)) { EntryOffsetMs = recovery }], []),
            new("b", null, null, [], [], [], []),
        ]);
        Assert.True(EncounterReplay.Replay(Graph(0), oracle, fight).Passed);
        Assert.False(EncounterReplay.Replay(Graph(0), oracle, fight, 10001).Passed);
        Assert.True(EncounterReplay.Replay(Graph(20000), oracle, fight, 10001).Passed);
    }

    [Fact]
    public void ReplayEntersCheckpointPhaseOnThePullFrameThroughActorSpawn()
    {
        const long start = 1_000_000;
        var fight = new FflogsCachedFightBundle
        {
            ReportCode = "checkpoint",
            FightId = 1,
            EncounterId = 101,
            StartTime = start,
            EndTime = start + 30_000,
            Actors = StandardActors,
            Events =
            [
                new() { Timestamp = start + 4_000, Type = "begincast", SourceId = 99, AbilityGameId = 20001, AbilityName = "Opening" },
                new() { Timestamp = start + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 20002, AbilityName = "Next" },
            ],
        };
        // 检查点重开的日志只保留检查点后的轨迹，且骑神的首个敌方事件晚于开战约 4 秒：
        // 由 initialDataIds 预置骑神实体，首个 Tick 经 spawn 同刻进入检查点阶段。
        var oracle = new ReplayOracle(101, ["checkpoint_1"], new() { [12345] = 12345 },
            [new("p1"), new("p2", 20002)], InitialDataIds: [12345]);
        var withoutEntity = new ReplayOracle(101, ["checkpoint_1"], new() { [12345] = 12345 },
            [new("p1"), new("p2", 20002)]);
        var graph = new TimelinePhaseGraph("door", [
            new("door", null, null, [], [], [new("p1", TimelinePhaseTrigger.ActorSpawn(0, 12345))], []),
            new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.AbilityCast(20002))], []),
            new("p2", null, null, [], [], [], []),
        ]);
        var result = EncounterReplay.Replay(graph, oracle, fight);
        Assert.True(result.Passed, string.Join(" ", result.Actual.Select(v => $"{v.Phase}@{v.AtMs}")));
        Assert.False(EncounterReplay.Replay(graph, withoutEntity, fight).Passed);
        Assert.Throws<FormatException>(() => EncounterReplay.Replay(graph, oracle with { InitialDataIds = [99999u] }, fight));
    }

    [Fact]
    public void DsrReplayOraclePreseedsTheCheckpointBoss()
    {
        var path = Path.Combine(RepositoryRoots.Find(), "config", "timelines", "tools", "specs", "ultimate", "dsr.replay.json");
        var oracle = EncounterAuthoringJson.Deserialize<ReplayOracle>(File.ReadAllText(path));
        Assert.NotNull(oracle.InitialDataIds);
        Assert.Equal([12604u], oracle.InitialDataIds);
        Assert.Equal("p1", oracle.Boundaries[0].Phase);
        Assert.Equal(12604u, oracle.DataIds[12604]);
    }

    [Fact]
    public void PureTimedFightClassifiesDamagePopulatesLuminaAndEmitsSyncPoints()
    {
        var luminaDir = Path.Combine(Path.GetTempPath(), "ae-lumina-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(luminaDir);
        try
        {
            var luminaPath = Path.Combine(luminaDir, "lumina.json");
            File.WriteAllText(luminaPath, """
                {
                  "actions": {
                    "10001": { "name": "Opening Raidwide", "castMs": 4000, "damageType": "Magical" },
                    "10002": { "name": "Heavy Buster", "castMs": 3000, "damageType": "Physical" },
                    "10003": { "name": "Multi Stack", "castMs": 4000, "damageType": "Magical" },
                    "10004": { "name": "Toxic Bleed", "castMs": 3000, "damageType": "Darkness", "isBleed": true },
                    "10005": { "name": "Gale Push", "castMs": 4000, "damageType": "Magical", "isKnockback": true }
                  },
                  "bnpcs": {
                    "12345": { "dataId": 19287, "bnpcNameId": 54321, "name": "Synthetic Boss" }
                  }
                }
                """);
            var lumina = LuminaLookupAdapter.LoadFromJsonFile(luminaPath);

            var fights = new[]
            {
                BuildTimedFight("FAST1", 1, 180_000, jitterMs: 0),
                BuildTimedFight("MED1", 2, 200_000, jitterMs: 250),
                BuildTimedFight("SLOW1", 3, 220_000, jitterMs: 500),
            };

            var result = MultiLogPhaseAnalyzer.Analyze(fights, lumina, new EncounterAnalysisOptions
            {
                EncounterId = "pure-timed",
                Title = "Pure Timed",
            });

            var json = MultiLogPhaseAnalyzer.SerializeEncounterJson(result);
            TimelineDocumentValidator.Validate(json, "pure-timed.encounter.json", requireAcrId: false);

            var target = Assert.Single(result.Schedule.Targets);
            Assert.Equal(19287u, target.DataId);
            Assert.Equal(54321u, target.BnpcNameId);

            var graph = Assert.IsType<TimelinePhaseGraph>(result.Schedule.PhaseGraph);
            var p1 = Assert.Single(graph.Phases);
            Assert.Equal("p1", p1.Id);
            Assert.NotEmpty(p1.SyncPoints);

            Assert.Contains(p1.Events, e => e.ActionId == 10001 && e.Kind == TimelineEncounterEventKind.Raidwide && e.DamageType == TimelineDamageType.Magical && e.Severity == TimelineEventSeverity.High);
            Assert.Contains(p1.Events, e => e.ActionId == 10002 && e.Kind == TimelineEncounterEventKind.TankBuster && e.DamageType == TimelineDamageType.Physical && e.Severity == TimelineEventSeverity.High);
            Assert.Contains(p1.Events, e => e.ActionId == 10003 && e.Kind == TimelineEncounterEventKind.MultiHit);
            Assert.Contains(p1.Events, e => e.ActionId == 10004 && e.Kind == TimelineEncounterEventKind.Bleed && e.DamageType == TimelineDamageType.Darkness);
            Assert.Contains(p1.Events, e => e.ActionId == 10005 && e.Kind == TimelineEncounterEventKind.Knockback);

            // 缺失 Lumina 时应产生 honest unresolved[] 记录。
            var noLuminaResult = MultiLogPhaseAnalyzer.Analyze(fights, LuminaLookupAdapter.Empty);
            Assert.Empty(noLuminaResult.Schedule.Targets);
            Assert.Contains(noLuminaResult.Unresolved, u => u.Kind == "missing-data-id");
        }
        finally
        {
            Directory.Delete(luminaDir, recursive: true);
        }
    }

    [Fact]
    public void Detects70PercentHpPhaseTransitionWithAbilityCastFallback()
    {
        // Fast: P2 在 42s（Boss HP 69.8%）开始；Median: 55s（69.9%）；Slow: 72s（69.7%）。
        // 绝对时间 sigma_t > 5000ms，但以 E* (actionId=20001) 重锚后后续技能偏移均收敛。
        var fights = new[]
        {
            BuildHpSplitFight("F1", 1, durationMs: 140_000, p2StartMs: 42_000, hpAtSplit: 69.8),
            BuildHpSplitFight("M1", 2, durationMs: 165_000, p2StartMs: 55_000, hpAtSplit: 69.9),
            BuildHpSplitFight("S1", 3, durationMs: 190_000, p2StartMs: 72_000, hpAtSplit: 69.7),
        };

        var result = MultiLogPhaseAnalyzer.Analyze(fights, LuminaLookupAdapter.Empty, new EncounterAnalysisOptions
        {
            EncounterId = "hp-split",
        });

        var json = MultiLogPhaseAnalyzer.SerializeEncounterJson(result);
        TimelineDocumentValidator.Validate(json, "hp-split.encounter.json", requireAcrId: false);

        var graph = Assert.IsType<TimelinePhaseGraph>(result.Schedule.PhaseGraph);
        Assert.Equal(2, graph.Phases.Count);
        var p1 = graph.Phases[0];
        var p2 = graph.Phases[1];

        var hpTransition = Assert.Single(p1.Transitions, t => t.Trigger.Kind == TimelinePhaseTriggerKind.HpBelow);
        Assert.Equal("p2", hpTransition.TargetPhaseId);
        Assert.InRange(hpTransition.Trigger.HpPercent, 69.0f, 71.0f);

        var castFallback = Assert.Single(p1.Transitions, t => t.Trigger.Kind == TimelinePhaseTriggerKind.AbilityCast);
        Assert.Equal(20001u, castFallback.Trigger.ActionId);
        Assert.Equal("p2", castFallback.TargetPhaseId);

        Assert.Contains(p2.Events, e => e.ActionId == 20002 && e.OffsetMs == 10_000);
    }

    [Fact]
    public void DetectsDualGatedHpOrTimePhaseTransition()
    {
        // Fast 桶（2 份）在 40s/48s 达 70% HP 转阶段；Slow 桶（2 份）未打下 70% HP（分别为 76%/82%），但在 80s 硬时间轴切入 P2。
        var fights = new[]
        {
            BuildHpSplitFight("F1", 1, durationMs: 130_000, p2StartMs: 40_000, hpAtSplit: 69.8, bucket: "Fast"),
            BuildHpSplitFight("F2", 2, durationMs: 138_000, p2StartMs: 48_000, hpAtSplit: 69.6, bucket: "Fast"),
            BuildHpSplitFight("S1", 3, durationMs: 190_000, p2StartMs: 80_000, hpAtSplit: 76.0, bucket: "Slow"),
            BuildHpSplitFight("S2", 4, durationMs: 200_000, p2StartMs: 80_200, hpAtSplit: 82.0, bucket: "Slow"),
        };

        var result = MultiLogPhaseAnalyzer.Analyze(fights, LuminaLookupAdapter.Empty, new EncounterAnalysisOptions
        {
            EncounterId = "dual-gate",
        });

        var json = MultiLogPhaseAnalyzer.SerializeEncounterJson(result);
        TimelineDocumentValidator.Validate(json, "dual-gate.encounter.json", requireAcrId: false);

        var p1 = result.Schedule.PhaseGraph!.Phases[0];
        var anyTrans = Assert.Single(p1.Transitions, t => t.Trigger.Kind == TimelinePhaseTriggerKind.Any);
        Assert.Contains(anyTrans.Trigger.Children, c => c.Kind == TimelinePhaseTriggerKind.HpBelow);
        Assert.Contains(anyTrans.Trigger.Children, c => c.Kind == TimelinePhaseTriggerKind.Time && c.AtMs >= 79_000);
    }

    [Fact]
    public void DetectsMutuallyExclusiveFireIceRandomBranchesWithFirstWins()
    {
        var fights = new[]
        {
            BuildBranchFight("FIRE1", 1, useFire: true, durationMs: 120_000),
            BuildBranchFight("ICE1", 2, useFire: false, durationMs: 122_000),
            BuildBranchFight("FIRE2", 3, useFire: true, durationMs: 124_000),
            BuildBranchFight("ICE2", 4, useFire: false, durationMs: 126_000),
        };

        var result = MultiLogPhaseAnalyzer.Analyze(fights, LuminaLookupAdapter.Empty, new EncounterAnalysisOptions
        {
            EncounterId = "fire-ice",
        });

        var json = MultiLogPhaseAnalyzer.SerializeEncounterJson(result);
        TimelineDocumentValidator.Validate(json, "fire-ice.encounter.json", requireAcrId: false);

        var graph = result.Schedule.PhaseGraph!;
        var pre = graph.Phases.First(p => p.Id == graph.InitialPhaseId);
        Assert.Equal(2, pre.Transitions.Count);
        Assert.Contains(pre.Transitions, t => t.Trigger.Kind == TimelinePhaseTriggerKind.AbilityCast && t.Trigger.ActionId == 30101);
        Assert.Contains(pre.Transitions, t => t.Trigger.Kind == TimelinePhaseTriggerKind.AbilityCast && t.Trigger.ActionId == 30201);

        // 两分支均有自己的事件并收敛到 p1_post。
        Assert.Contains(graph.Phases, p => p.Id.Contains("branch", StringComparison.Ordinal) && p.Events.Any(e => e.ActionId == 30101));
        Assert.Contains(graph.Phases, p => p.Id.Contains("branch", StringComparison.Ordinal) && p.Events.Any(e => e.ActionId == 30201));
        Assert.Contains(graph.Phases, p => p.Id == "p1_post" && p.Events.Any(e => e.ActionId == 30900));
    }

    [Fact]
    public void DetectsOutOfOrderSubBlockPoolAndReentrantConvergence()
    {
        var fights = new[]
        {
            BuildPoolFight("AB1", 1, blockAFirst: true, durationMs: 130_000),
            BuildPoolFight("BA1", 2, blockAFirst: false, durationMs: 131_000),
            BuildPoolFight("AB2", 3, blockAFirst: true, durationMs: 132_000),
            BuildPoolFight("BA2", 4, blockAFirst: false, durationMs: 133_000),
        };

        var result = MultiLogPhaseAnalyzer.Analyze(fights, LuminaLookupAdapter.Empty, new EncounterAnalysisOptions
        {
            EncounterId = "ab-pool",
        });

        var json = MultiLogPhaseAnalyzer.SerializeEncounterJson(result);
        TimelineDocumentValidator.Validate(json, "ab-pool.encounter.json", requireAcrId: false);

        var graph = result.Schedule.PhaseGraph!;
        var hub = Assert.Single(graph.Phases, p => p.Reentrant);
        Assert.Contains(hub.Transitions, t => t.TargetPhaseId == "p1_converge");
        Assert.Contains(graph.Phases, p => p.Id == "p1_pool_a" && p.Events.Any(e => e.ActionId == 40101));
        Assert.Contains(graph.Phases, p => p.Id == "p1_pool_b" && p.Events.Any(e => e.ActionId == 40201));
        Assert.Contains(graph.Phases, p => p.Id == "p1_converge" && p.Events.Any(e => e.ActionId == 40900));
    }

    [Fact]
    public void MarksSlowBucketTailEventsSkippable()
    {
        // Fast 桶在 90s 结束战斗（无 110s 机制）；Slow 桶打到 125s 并出现 110s 尾段机制 50999。
        var fights = new[]
        {
            BuildTailFight("F1", 1, durationMs: 90_000, includeTail: false, bucket: "Fast"),
            BuildTailFight("M1", 2, durationMs: 112_000, includeTail: true, bucket: "Median"),
            BuildTailFight("S1", 3, durationMs: 125_000, includeTail: true, bucket: "Slow"),
        };

        var result = MultiLogPhaseAnalyzer.Analyze(fights, LuminaLookupAdapter.Empty, new EncounterAnalysisOptions
        {
            EncounterId = "tail-skip",
        });

        var json = MultiLogPhaseAnalyzer.SerializeEncounterJson(result);
        TimelineDocumentValidator.Validate(json, "tail-skip.encounter.json", requireAcrId: false);

        var p1 = Assert.Single(result.Schedule.PhaseGraph!.Phases);
        var tail = Assert.Single(p1.Events, e => e.ActionId == 50999);
        Assert.True(tail.Skippable);

        var early = Assert.Single(p1.Events, e => e.ActionId == 50001);
        Assert.False(early.Skippable);
    }

    [Fact]
    public void IgnoresSinglePlayerDeathGapAndDetectsTrueAllPartyDowntime()
    {
        // 缺少 targetabilityupdate：
        // - 20s..40s 期间 DpsOne(3) 死亡没有伤害事件，但其余 3 名队友每 2.5s 都在攻击（不能误判停手！）；
        // - 60s..70s 全队同时停手 10000ms >= 4000ms（必须识别出真实停手窗口）。
        const long start = 1_000_000;
        var events = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 60001, AbilityName = "Raidwide" },
            new() { Timestamp = start + 13_000, Type = "cast", SourceId = 99, AbilityGameId = 60001, AbilityName = "Raidwide" },
            new() { Timestamp = start + 13_050, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 60001, Amount = 30_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 13_050, Type = "damage", SourceId = 99, TargetId = 2, AbilityGameId = 60001, Amount = 30_000, TargetMaxHitPoints = 80_000 },
            new() { Timestamp = start + 13_050, Type = "damage", SourceId = 99, TargetId = 3, AbilityGameId = 60001, Amount = 30_000, TargetMaxHitPoints = 80_000 },
            new() { Timestamp = start + 13_050, Type = "damage", SourceId = 99, TargetId = 4, AbilityGameId = 60001, Amount = 30_000, TargetMaxHitPoints = 80_000 },
        };

        for (long t = 0; t <= 100_000; t += 2_500)
        {
            if (t > 60_000 && t < 70_000)
                continue; // 全队真实停手

            events.Add(new FflogsEncounterEvent { Timestamp = start + t, Type = "cast", SourceId = 1, TargetId = 99, AbilityGameId = 31 });
            events.Add(new FflogsEncounterEvent { Timestamp = start + t + 200, Type = "cast", SourceId = 2, TargetId = 99, AbilityGameId = 119 });
            if (t < 20_000 || t > 40_000)
                events.Add(new FflogsEncounterEvent { Timestamp = start + t + 400, Type = "cast", SourceId = 3, TargetId = 99, AbilityGameId = 97 });
        }

        var fight = new FflogsCachedFightBundle
        {
            ReportCode = "DEATH1",
            FightId = 1,
            EncounterId = 999,
            StartTime = start,
            EndTime = start + 100_000,
            Actors = StandardActors,
            Events = events,
        };

        var result = MultiLogPhaseAnalyzer.Analyze([fight], LuminaLookupAdapter.Empty);
        var seg = Assert.Single(result.Schedule.Segments);
        Assert.InRange(seg.StartMs, 59_500, 61_000);
        Assert.InRange(seg.EndMs, 69_000, 70_500);
        Assert.Contains(result.Unresolved, u => u.Kind == "downtime-source");
    }

    [Fact]
    public async Task SamplerLoadsDeterministicCacheDirAndBucketsRankingsCorrectly()
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae-fflogs-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cacheDir);
        try
        {
            var f1 = BuildTimedFight("R1", 1, 180_000, 0) with { CacheSchemaVersion = FflogsCachedFightBundle.CurrentCacheSchemaVersion };
            var f2 = BuildTimedFight("R2", 2, 200_000, 100) with { CacheSchemaVersion = FflogsCachedFightBundle.CurrentCacheSchemaVersion };
            var f3 = BuildTimedFight("R3", 3, 220_000, 200) with { CacheSchemaVersion = FflogsCachedFightBundle.CurrentCacheSchemaVersion };
            File.WriteAllText(Path.Combine(cacheDir, "R1_1.json"), JsonSerializer.Serialize(f1));
            File.WriteAllText(Path.Combine(cacheDir, "R2_2.json"), JsonSerializer.Serialize(f2));
            File.WriteAllText(Path.Combine(cacheDir, "R3_3.json"), JsonSerializer.Serialize(f3));

            var sampler = new FflogsEncounterSampler();
            var loaded = await sampler.SampleAsync(
                new FflogsEncounterSampleRequest { CacheDir = cacheDir },
                TestContext.Current.CancellationToken);

            Assert.Equal(3, loaded.Count);
            Assert.Equal(["R1", "R2", "R3"], loaded.Select(static x => x.ReportCode));

            // 验证排行榜分桶采样 P5-P15 / P40-P60 / P85-P95。
            var rows = Enumerable.Range(1, 20)
                .Select(i => ($"C{i:00}", i, 150_000L + i * 5_000L))
                .ToList();
            var picked = FflogsEncounterSampler.BucketRankingRows(rows, samplesPerBucket: 2);
            Assert.Equal(6, picked.Count);
            Assert.Equal(2, picked.Count(p => p.BucketHint == KillTimeBucket.Fast));
            Assert.Equal(2, picked.Count(p => p.BucketHint == KillTimeBucket.Median));
            Assert.Equal(2, picked.Count(p => p.BucketHint == KillTimeBucket.Slow));
        }
        finally
        {
            Directory.Delete(cacheDir, recursive: true);
        }
    }

    private static FflogsCachedFightBundle BuildTimedFight(string code, int fightId, long durationMs, long jitterMs)
    {
        const long start = 1_000_000;
        var events = new List<FflogsEncounterEvent>
        {
            // 1. 全屏 AoE (10001)：命中 4 名玩家，60% 最大生命值 -> 高危
            new() { Timestamp = start + 10_000 + jitterMs, Type = "begincast", SourceId = 99, AbilityGameId = 10001, AbilityName = "Opening Raidwide" },
            new() { Timestamp = start + 14_000 + jitterMs, Type = "cast", SourceId = 99, AbilityGameId = 10001, AbilityName = "Opening Raidwide" },
            new() { Timestamp = start + 14_050 + jitterMs, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 10001, UnmitigatedAmount = 60_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 14_050 + jitterMs, Type = "damage", SourceId = 99, TargetId = 2, AbilityGameId = 10001, UnmitigatedAmount = 48_000, TargetMaxHitPoints = 80_000 },
            new() { Timestamp = start + 14_050 + jitterMs, Type = "damage", SourceId = 99, TargetId = 3, AbilityGameId = 10001, UnmitigatedAmount = 48_000, TargetMaxHitPoints = 80_000 },
            new() { Timestamp = start + 14_050 + jitterMs, Type = "damage", SourceId = 99, TargetId = 4, AbilityGameId = 10001, UnmitigatedAmount = 48_000, TargetMaxHitPoints = 80_000 },

            // 2. 死刑 (10002)：命中坦克 1，75% 最大生命值 -> 高危
            new() { Timestamp = start + 30_000 + jitterMs, Type = "begincast", SourceId = 99, AbilityGameId = 10002, AbilityName = "Heavy Buster" },
            new() { Timestamp = start + 33_000 + jitterMs, Type = "cast", SourceId = 99, AbilityGameId = 10002, AbilityName = "Heavy Buster" },
            new() { Timestamp = start + 33_050 + jitterMs, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 10002, UnmitigatedAmount = 75_000, TargetMaxHitPoints = 100_000 },

            // 3. 多段分摊 (10003)：全队 3 波，间隔 600ms
            new() { Timestamp = start + 50_000 + jitterMs, Type = "begincast", SourceId = 99, AbilityGameId = 10003, AbilityName = "Multi Stack" },
            new() { Timestamp = start + 54_000 + jitterMs, Type = "cast", SourceId = 99, AbilityGameId = 10003, AbilityName = "Multi Stack" },
            new() { Timestamp = start + 54_050 + jitterMs, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 10003, PacketId = 1, UnmitigatedAmount = 30_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 54_050 + jitterMs, Type = "damage", SourceId = 99, TargetId = 2, AbilityGameId = 10003, PacketId = 1, UnmitigatedAmount = 25_000, TargetMaxHitPoints = 80_000 },
            new() { Timestamp = start + 54_700 + jitterMs, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 10003, PacketId = 2, UnmitigatedAmount = 30_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 54_700 + jitterMs, Type = "damage", SourceId = 99, TargetId = 2, AbilityGameId = 10003, PacketId = 2, UnmitigatedAmount = 25_000, TargetMaxHitPoints = 80_000 },
            new() { Timestamp = start + 55_400 + jitterMs, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 10003, PacketId = 3, UnmitigatedAmount = 30_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 55_400 + jitterMs, Type = "damage", SourceId = 99, TargetId = 2, AbilityGameId = 10003, PacketId = 3, UnmitigatedAmount = 25_000, TargetMaxHitPoints = 80_000 },

            // 4. 流血 (10004)
            new() { Timestamp = start + 75_000 + jitterMs, Type = "begincast", SourceId = 99, AbilityGameId = 10004, AbilityName = "Toxic Bleed" },
            new() { Timestamp = start + 78_000 + jitterMs, Type = "cast", SourceId = 99, AbilityGameId = 10004, AbilityName = "Toxic Bleed" },
            new() { Timestamp = start + 78_100 + jitterMs, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 10004, Tick = true, UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },

            // 5. 击退 (10005)
            new() { Timestamp = start + 100_000 + jitterMs, Type = "begincast", SourceId = 99, AbilityGameId = 10005, AbilityName = "Gale Push", Knockback = true },
            new() { Timestamp = start + 104_000 + jitterMs, Type = "cast", SourceId = 99, AbilityGameId = 10005, AbilityName = "Gale Push", Knockback = true },
        };

        return new FflogsCachedFightBundle
        {
            ReportCode = code,
            FightId = fightId,
            EncounterId = 101,
            EncounterName = "Synthetic Timed",
            StartTime = start,
            EndTime = start + durationMs,
            Actors = StandardActors,
            Events = events,
        };
    }

    private static FflogsCachedFightBundle BuildHpSplitFight(
        string code,
        int fightId,
        long durationMs,
        long p2StartMs,
        double hpAtSplit,
        string? bucket = null)
    {
        const long start = 1_000_000;
        var hpLong = (long)Math.Round(hpAtSplit * 10_000);
        var events = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 20000, AbilityName = "P1 Opener", SourceHitPoints = 950_000, SourceMaxHitPoints = 1_000_000 },
            new() { Timestamp = start + 13_000, Type = "cast", SourceId = 99, AbilityGameId = 20000 },
            new() { Timestamp = start + 25_000, Type = "begincast", SourceId = 99, AbilityGameId = 20003, AbilityName = "P1 Tankbuster", SourceHitPoints = 820_000, SourceMaxHitPoints = 1_000_000 },
            new() { Timestamp = start + 28_000, Type = "cast", SourceId = 99, AbilityGameId = 20003 },
            // 转阶段点 E* (20001)
            new() { Timestamp = start + p2StartMs - 100, Type = "damage", SourceId = 1, TargetId = 99, AbilityGameId = 31, TargetHitPoints = hpLong, TargetMaxHitPoints = 1_000_000 },
            new() { Timestamp = start + p2StartMs, Type = "begincast", SourceId = 99, AbilityGameId = 20001, AbilityName = "Phase Transition", SourceHitPoints = hpLong, SourceMaxHitPoints = 1_000_000 },
            new() { Timestamp = start + p2StartMs + 4_000, Type = "cast", SourceId = 99, AbilityGameId = 20001 },
            // 转阶段后固定偏移 +10s
            new() { Timestamp = start + p2StartMs + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 20002, AbilityName = "P2 Raidwide", SourceHitPoints = hpLong - 50_000, SourceMaxHitPoints = 1_000_000 },
            new() { Timestamp = start + p2StartMs + 14_000, Type = "cast", SourceId = 99, AbilityGameId = 20002 },
        };

        return new FflogsCachedFightBundle
        {
            ReportCode = code,
            FightId = fightId,
            EncounterId = 102,
            StartTime = start,
            EndTime = start + durationMs,
            Bucket = bucket,
            Actors = StandardActors,
            Events = events,
        };
    }

    private static FflogsCachedFightBundle BuildBranchFight(string code, int fightId, bool useFire, long durationMs)
    {
        const long start = 1_000_000;
        var events = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 30001, AbilityName = "Opening Cast" },
            new() { Timestamp = start + 13_000, Type = "cast", SourceId = 99, AbilityGameId = 30001 },
        };

        if (useFire)
        {
            events.Add(new() { Timestamp = start + 30_000, Type = "begincast", SourceId = 99, AbilityGameId = 30101, AbilityName = "Fire Pattern" });
            events.Add(new() { Timestamp = start + 34_000, Type = "cast", SourceId = 99, AbilityGameId = 30101 });
            events.Add(new() { Timestamp = start + 42_000, Type = "begincast", SourceId = 99, AbilityGameId = 30102, AbilityName = "Fire Followup" });
            events.Add(new() { Timestamp = start + 45_000, Type = "cast", SourceId = 99, AbilityGameId = 30102 });
        }
        else
        {
            events.Add(new() { Timestamp = start + 30_000, Type = "begincast", SourceId = 99, AbilityGameId = 30201, AbilityName = "Ice Pattern" });
            events.Add(new() { Timestamp = start + 34_000, Type = "cast", SourceId = 99, AbilityGameId = 30201 });
            events.Add(new() { Timestamp = start + 42_000, Type = "begincast", SourceId = 99, AbilityGameId = 30202, AbilityName = "Ice Followup" });
            events.Add(new() { Timestamp = start + 45_000, Type = "cast", SourceId = 99, AbilityGameId = 30202 });
        }

        // 收敛块 C
        events.Add(new() { Timestamp = start + 65_000, Type = "begincast", SourceId = 99, AbilityGameId = 30900, AbilityName = "Convergence Raidwide" });
        events.Add(new() { Timestamp = start + 69_000, Type = "cast", SourceId = 99, AbilityGameId = 30900 });

        return new FflogsCachedFightBundle
        {
            ReportCode = code,
            FightId = fightId,
            EncounterId = 103,
            StartTime = start,
            EndTime = start + durationMs,
            Actors = StandardActors,
            Events = events,
        };
    }

    private static FflogsCachedFightBundle BuildPoolFight(string code, int fightId, bool blockAFirst, long durationMs)
    {
        const long start = 1_000_000;
        var events = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 40001, AbilityName = "Intro" },
            new() { Timestamp = start + 13_000, Type = "cast", SourceId = 99, AbilityGameId = 40001 },
        };

        var tA = blockAFirst ? 25_000L : 55_000L;
        var tB = blockAFirst ? 55_000L : 25_000L;

        var blockA = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + tA, Type = "begincast", SourceId = 99, AbilityGameId = 40101, AbilityName = "Block A1" },
            new() { Timestamp = start + tA + 3_000, Type = "cast", SourceId = 99, AbilityGameId = 40101 },
            new() { Timestamp = start + tA + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 40102, AbilityName = "Block A2" },
            new() { Timestamp = start + tA + 13_000, Type = "cast", SourceId = 99, AbilityGameId = 40102 },
        };

        var blockB = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + tB, Type = "begincast", SourceId = 99, AbilityGameId = 40201, AbilityName = "Block B1" },
            new() { Timestamp = start + tB + 3_000, Type = "cast", SourceId = 99, AbilityGameId = 40201 },
            new() { Timestamp = start + tB + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 40202, AbilityName = "Block B2" },
            new() { Timestamp = start + tB + 13_000, Type = "cast", SourceId = 99, AbilityGameId = 40202 },
        };

        if (blockAFirst)
        {
            events.AddRange(blockA);
            events.AddRange(blockB);
        }
        else
        {
            events.AddRange(blockB);
            events.AddRange(blockA);
        }

        events.Add(new() { Timestamp = start + 90_000, Type = "begincast", SourceId = 99, AbilityGameId = 40900, AbilityName = "Final Enrage" });
        events.Add(new() { Timestamp = start + 95_000, Type = "cast", SourceId = 99, AbilityGameId = 40900 });

        return new FflogsCachedFightBundle
        {
            ReportCode = code,
            FightId = fightId,
            EncounterId = 104,
            StartTime = start,
            EndTime = start + durationMs,
            Actors = StandardActors,
            Events = events,
        };
    }

    private static FflogsCachedFightBundle BuildTailFight(
        string code,
        int fightId,
        long durationMs,
        bool includeTail,
        string bucket)
    {
        const long start = 1_000_000;
        var events = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + 15_000, Type = "begincast", SourceId = 99, AbilityGameId = 50001, AbilityName = "Early Raidwide" },
            new() { Timestamp = start + 19_000, Type = "cast", SourceId = 99, AbilityGameId = 50001 },
        };

        if (includeTail)
        {
            events.Add(new() { Timestamp = start + 110_000, Type = "begincast", SourceId = 99, AbilityGameId = 50999, AbilityName = "Slow Tail Raidwide" });
            events.Add(new() { Timestamp = start + 114_000, Type = "cast", SourceId = 99, AbilityGameId = 50999 });
        }

        return new FflogsCachedFightBundle
        {
            ReportCode = code,
            FightId = fightId,
            EncounterId = 105,
            StartTime = start,
            EndTime = start + durationMs,
            Bucket = bucket,
            Actors = StandardActors,
            Events = events,
        };
    }
}
