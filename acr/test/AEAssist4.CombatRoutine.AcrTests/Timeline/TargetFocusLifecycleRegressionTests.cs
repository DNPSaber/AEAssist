using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// 目标生命周期与 focus 并发降级回归测试：覆盖随机分波小怪联合包络覆盖、多小怪并发波次对称降级、
/// L1 部分覆盖 focus 重叠告警，以及官方基线副本轴（含 ex75）L1 校验与 Wave 2 覆盖不变量。
/// </summary>
public sealed class TargetFocusLifecycleRegressionTests
{
    private const uint EnuoDataId = 19905;
    private const uint LoomingShadowDataId = 19911;
    private const uint ProtectiveShadowDataId = 19912;
    private const uint AggressiveShadowDataId = 19913;
    private const uint SoothingShadowDataId = 19914;
    private const uint BeaconInTheDarkDataId = 19915;

    [Fact]
    public void MultiWaveRandomizedAddUsesUnionEnvelopeInsteadOfMedianTruncation()
    {
        var fights = new[]
        {
            CreateMultiWaveFight("W1A", 1, aggressiveWave1: true, includeBothWavesInSinglePull: false),
            CreateMultiWaveFight("W1B", 2, aggressiveWave1: true, includeBothWavesInSinglePull: false),
            CreateMultiWaveFight("W2A", 3, aggressiveWave1: false, includeBothWavesInSinglePull: false),
        };

        var analysis = MultiLogPhaseAnalyzer.BuildAnalysis(
            fights,
            LuminaLookupAdapter.Empty,
            new EncounterAnalysisOptions
            {
                EncounterId = "multi-wave-union",
                AllowUnverifiedGameIdFallback = true,
            });

        var aggressive = Assert.Single(analysis.Targets, static t => t.DataId == AggressiveShadowDataId);
        Assert.True(aggressive.SpawnMs <= 185_500, $"Expected Wave 1 start to be covered, got {aggressive.SpawnMs}.");
        Assert.True((aggressive.DespawnMs ?? long.MaxValue) >= 239_000, $"Expected Wave 2 end to be covered, got {aggressive.DespawnMs}.");
        Assert.Contains(aggressive.Targetable, static iv => iv.StartMs <= 186_000 && iv.EndMs >= 239_000);
    }

    [Fact]
    public void MultiWaveMixedSingleAndDoubleIntervalFallbackCoversAllWaves()
    {
        var fights = new[]
        {
            CreateMultiWaveFight("M1", 1, aggressiveWave1: true, includeBothWavesInSinglePull: true),
            CreateMultiWaveFight("M2", 2, aggressiveWave1: true, includeBothWavesInSinglePull: false),
            CreateMultiWaveFight("M3", 3, aggressiveWave1: false, includeBothWavesInSinglePull: false),
        };

        var analysis = MultiLogPhaseAnalyzer.BuildAnalysis(
            fights,
            LuminaLookupAdapter.Empty,
            new EncounterAnalysisOptions
            {
                EncounterId = "multi-wave-mixed",
                AllowUnverifiedGameIdFallback = true,
            });

        var aggressive = Assert.Single(analysis.Targets, static t => t.DataId == AggressiveShadowDataId);
        Assert.True(aggressive.SpawnMs <= 185_500, $"Expected earliest wave start to be covered, got {aggressive.SpawnMs}.");
        Assert.True((aggressive.DespawnMs ?? long.MaxValue) >= 239_000, $"Expected latest wave end to be covered, got {aggressive.DespawnMs}.");
    }

    [Fact]
    public void MidFightBigMobWithConcurrentMultiAddsDemotesWaveSymmetricallyToAoe()
    {
        var fight = CreateMultiWaveFight("WAVE", 1, aggressiveWave1: true, includeBothWavesInSinglePull: false, overlapAllAdds: true);

        var analysis = MultiLogPhaseAnalyzer.BuildAnalysis(
            [fight],
            LuminaLookupAdapter.Empty,
            new EncounterAnalysisOptions
            {
                EncounterId = "multi-add-symmetry",
                AllowUnverifiedGameIdFallback = true,
            });

        var looming = Assert.Single(analysis.Targets, static t => t.DataId == LoomingShadowDataId);
        var protective = Assert.Single(analysis.Targets, static t => t.DataId == ProtectiveShadowDataId);
        var aggressive = Assert.Single(analysis.Targets, static t => t.DataId == AggressiveShadowDataId);
        var soothing = Assert.Single(analysis.Targets, static t => t.DataId == SoothingShadowDataId);

        Assert.Equal(TimelineTargetRole.Aoe, looming.Role);
        Assert.Equal(TimelineTargetRole.Aoe, protective.Role);
        Assert.Equal(TimelineTargetRole.Aoe, aggressive.Role);
        Assert.Equal(TimelineTargetRole.Aoe, soothing.Role);
    }

    [Fact]
    public void PrimaryEncounterBossStaysFocusWhileConcurrentAddsDemoteSymmetricallyToAoe()
    {
        const long start = 100_000;
        var actors = new List<FflogsEncounterActor>
        {
            new(1, 0, "MainTank", "Player", "Warrior"),
            new(10, EnuoDataId, "Main Boss", "NPC", "Boss"),
            new(21, ProtectiveShadowDataId, "Add A", "NPC", "Add"),
            new(22, AggressiveShadowDataId, "Add B", "NPC", "Add"),
            new(23, SoothingShadowDataId, "Add C", "NPC", "Add"),
        };
        var events = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + 100, Type = "targetabilityupdate", TargetId = 10, Targetable = 1 },
            new() { Timestamp = start + 1_000, Type = "cast", SourceId = 10, AbilityGameId = 1001, AbilityName = "Opener" },
            new() { Timestamp = start + 20_000, Type = "targetabilityupdate", TargetId = 21, Targetable = 1 },
            new() { Timestamp = start + 20_000, Type = "targetabilityupdate", TargetId = 22, Targetable = 1 },
            new() { Timestamp = start + 20_000, Type = "targetabilityupdate", TargetId = 23, Targetable = 1 },
            new() { Timestamp = start + 25_000, Type = "cast", SourceId = 22, AbilityGameId = 1002, AbilityName = "Add Cast" },
            new() { Timestamp = start + 40_000, Type = "death", TargetId = 21 },
            new() { Timestamp = start + 42_000, Type = "death", TargetId = 22 },
            new() { Timestamp = start + 45_000, Type = "death", TargetId = 23 },
            new() { Timestamp = start + 90_000, Type = "death", TargetId = 10 },
        };

        var fight = new FflogsCachedFightBundle
        {
            CacheSchemaVersion = FflogsCachedFightBundle.CurrentCacheSchemaVersion,
            ReportCode = "BOSS",
            FightId = 1,
            EncounterId = 1084,
            StartTime = start,
            EndTime = start + 95_000,
            Actors = actors,
            Events = events,
        };

        var analysis = MultiLogPhaseAnalyzer.BuildAnalysis(
            [fight],
            LuminaLookupAdapter.Empty,
            new EncounterAnalysisOptions
            {
                EncounterId = "boss-with-adds",
                AllowUnverifiedGameIdFallback = true,
            });

        Assert.Equal(TimelineTargetRole.Focus, Assert.Single(analysis.Targets, static t => t.DataId == EnuoDataId).Role);
        Assert.Equal(TimelineTargetRole.Aoe, Assert.Single(analysis.Targets, static t => t.DataId == ProtectiveShadowDataId).Role);
        Assert.Equal(TimelineTargetRole.Aoe, Assert.Single(analysis.Targets, static t => t.DataId == AggressiveShadowDataId).Role);
        Assert.Equal(TimelineTargetRole.Aoe, Assert.Single(analysis.Targets, static t => t.DataId == SoothingShadowDataId).Role);
    }

    [Fact]
    public void L1WarnsOnPartialPeerFocusOverlappingAoeAddsWithoutFailingValidation()
    {
        const string json = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "partial-focus-warning",
              "title": "Partial Focus Warning",
              "territoryId": 1362,
              "schedule": {
                "lengthMs": 300000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [
                  {
                    "id": "looming_shadow",
                    "dataId": 19911,
                    "role": "focus",
                    "spawnMs": 175704,
                    "despawnMs": 235507,
                    "targetable": [[175704, 235507]]
                  },
                  {
                    "id": "aggressive_shadow",
                    "dataId": 19913,
                    "role": "focus",
                    "spawnMs": 186564,
                    "despawnMs": 208040,
                    "targetable": [[186564, 208040]]
                  },
                  {
                    "id": "protective_shadow",
                    "dataId": 19912,
                    "role": "aoe",
                    "spawnMs": 207889,
                    "despawnMs": 218401,
                    "targetable": [[207889, 218401]]
                  }
                ]
              }
            }
            """;

        var report = TimelineValidatorRunner.Run(new ValidationRequest
        {
            EncounterJson = json,
            EncounterPath = "partial-focus-warning.encounter.json",
            Level = "L1",
        });

        Assert.True(report.Passed);
        Assert.Contains(
            report.Findings,
            static f => f.Level == ValidationLevel.L1
                && f.Severity == ValidationSeverity.Warning
                && f.Code == "L1-FOCUS-PARTIAL-ADD-OVERLAP");
    }

    [Fact]
    public void AllBaselineEncountersPassL1WithoutFocusPartialOverlapWarnings()
    {
        var encountersRoot = Path.Combine(RepositoryRoots.Find(), "config", "timelines", "_baseline", "encounters");
        var files = Directory.EnumerateFiles(encountersRoot, "*.encounter.json", SearchOption.AllDirectories)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.True(files.Length >= 13);

        foreach (var file in files)
        {
            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = file,
                Level = "L1",
            });

            Assert.True(
                report.Passed,
                $"{Path.GetFileName(file)} failed L1: {string.Join("; ", report.Findings.Select(static f => $"{f.Code}:{f.Message}"))}");
            Assert.DoesNotContain(
                report.Findings,
                static f => f.Code == "L1-FOCUS-PARTIAL-ADD-OVERLAP");
        }
    }

    [Fact]
    public void Ex75BaselineCoversWave2AggressiveShadowWithoutLoomingShadowFocusOverride()
    {
        var ex75Path = Path.Combine(
            RepositoryRoots.Find(), "config", "timelines", "_baseline", "encounters", "extreme", "ex75.encounter.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(ex75Path));
        var schedule = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), ex75Path);

        var looming = Assert.Single(schedule.Targets, static t => t.DataId == LoomingShadowDataId);
        var aggressive = Assert.Single(schedule.Targets, static t => t.DataId == AggressiveShadowDataId);
        var protective = Assert.Single(schedule.Targets, static t => t.DataId == ProtectiveShadowDataId);
        var soothing = Assert.Single(schedule.Targets, static t => t.DataId == SoothingShadowDataId);
        var beacon = Assert.Single(schedule.Targets, static t => t.DataId == BeaconInTheDarkDataId);

        Assert.Equal(TimelineTargetRole.Aoe, looming.Role);
        Assert.Equal(TimelineTargetRole.Aoe, aggressive.Role);
        Assert.Equal(TimelineTargetRole.Aoe, protective.Role);
        Assert.Equal(TimelineTargetRole.Aoe, soothing.Role);
        Assert.Equal(TimelineTargetRole.Focus, beacon.Role);

        // Wave 2 aggressive_shadow window (t=217s..240s) must be covered and unshadowed by a lone focus target.
        Assert.Contains(aggressive.Targetable, static iv => iv.StartMs <= 186_000 && iv.EndMs >= 239_000);
        Assert.DoesNotContain(
            schedule.Targets,
            static t => t.DataId == LoomingShadowDataId
                && t.Role == TimelineTargetRole.Focus
                && t.Targetable.Any(static iv => iv.StartMs < 240_000 && iv.EndMs > 217_000));
        Assert.Contains(protective.Targetable, static iv => iv.StartMs <= 186_000 && iv.EndMs >= 220_000);
        Assert.Contains(soothing.Targetable, static iv => iv.StartMs <= 186_000 && iv.EndMs >= 220_000);
    }

    private static FflogsCachedFightBundle CreateMultiWaveFight(
        string reportCode,
        int fightId,
        bool aggressiveWave1,
        bool includeBothWavesInSinglePull,
        bool overlapAllAdds = false)
    {
        const long start = 1_000_000;
        var actors = new List<FflogsEncounterActor>
        {
            new(1, 0, "MainTank", "Player", "Warrior"),
            new(10, EnuoDataId, "Enuo", "NPC", "Boss"),
            new(11, LoomingShadowDataId, "Looming Shadow", "NPC", "Boss"),
            new(12, ProtectiveShadowDataId, "Protective Shadow", "NPC", "Add"),
            new(13, AggressiveShadowDataId, "Aggressive Shadow", "NPC", "Add"),
            new(14, SoothingShadowDataId, "Soothing Shadow", "NPC", "Add"),
        };

        var events = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + 100, Type = "targetabilityupdate", TargetId = 10, Targetable = 1 },
            new() { Timestamp = start + 1_000, Type = "cast", SourceId = 10, AbilityGameId = 50049, AbilityName = "Meteorain" },
            new() { Timestamp = start + 155_000, Type = "targetabilityupdate", TargetId = 10, Targetable = 0 },
            new() { Timestamp = start + 175_000, Type = "targetabilityupdate", TargetId = 11, Targetable = 1 },
            new() { Timestamp = start + 177_000, Type = "cast", SourceId = 11, AbilityGameId = 50013, AbilityName = "Empty Shadow" },
        };

        if (overlapAllAdds)
        {
            AddWindow(events, start, 12, 185_500, 218_500);
            AddWindow(events, start, 13, 185_500, 222_000);
            AddWindow(events, start, 14, 185_500, 220_000);
            events.Add(new() { Timestamp = start + 190_000, Type = "cast", SourceId = 13, AbilityGameId = 50012, AbilityName = "Add Cast" });
            events.Add(new() { Timestamp = start + 192_000, Type = "cast", SourceId = 13, AbilityGameId = 50012, AbilityName = "Add Cast" });
        }
        else if (includeBothWavesInSinglePull)
        {
            AddWindow(events, start, 13, 185_400, 201_500);
            AddWindow(events, start, 13, 217_600, 239_700);
            AddWindow(events, start, 12, 185_400, 201_500);
            AddWindow(events, start, 14, 210_200, 226_900);
        }
        else if (aggressiveWave1)
        {
            AddWindow(events, start, 13, 185_400, 201_600);
            AddWindow(events, start, 12, 185_400, 200_000);
            AddWindow(events, start, 14, 210_200, 226_900);
        }
        else
        {
            AddWindow(events, start, 12, 185_500, 198_000);
            AddWindow(events, start, 14, 185_500, 208_500);
            AddWindow(events, start, 13, 217_600, 239_700);
        }

        events.Add(new() { Timestamp = start + 235_500, Type = "death", TargetId = 11 });
        events.Add(new() { Timestamp = start + 251_800, Type = "targetabilityupdate", TargetId = 10, Targetable = 1 });
        events.Add(new() { Timestamp = start + 498_000, Type = "death", TargetId = 10 });

        return new FflogsCachedFightBundle
        {
            CacheSchemaVersion = FflogsCachedFightBundle.CurrentCacheSchemaVersion,
            ReportCode = reportCode,
            FightId = fightId,
            EncounterId = 1084,
            StartTime = start,
            EndTime = start + 505_000,
            Actors = actors,
            Events = events,
        };
    }

    private static void AddWindow(List<FflogsEncounterEvent> events, long start, long targetId, long openMs, long closeMs)
    {
        events.Add(new() { Timestamp = start + openMs, Type = "targetabilityupdate", TargetId = targetId, Targetable = 1 });
        events.Add(new() { Timestamp = start + closeMs, Type = "death", TargetId = targetId });
    }
}
