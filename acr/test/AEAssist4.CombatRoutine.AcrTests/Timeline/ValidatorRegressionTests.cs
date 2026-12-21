using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// Validator 回归测试：覆盖多语言/多段自动攻击前置过滤、规格 <c>excludeActions</c>、
/// 防击退 Tier-2 读条覆盖优先归因与重复防御施法去重，以及 <see cref="JobTimelineGenerator"/>
/// 的伤害属性过滤、防击退窗口上限和全局停手段避让。
/// </summary>
public sealed class ValidatorRegressionTests
{
    private static readonly string AutoAttackZh = new(['\u653b', '\u51fb']);
    private static readonly string AutoAttackZhFull = new(['\u81ea', '\u52a8', '\u653b', '\u51fb']);
    private static readonly string AutoAttackJa = new(['\u653b', '\u6483']);

    private static readonly IReadOnlyList<FflogsEncounterActor> StandardActors =
    [
        new(1, 0, "MainTank", "Player", "Warrior"),
        new(2, 0, "OffTank", "Player", "Paladin"),
        new(3, 0, "Healer", "Player", "Sage"),
        new(4, 0, "DpsOne", "Player", "Bard"),
        new(99, 12345, "Boss", "NPC", "Boss"),
    ];

    [Theory]
    [InlineData(7u, "Custom", null, true)]
    [InlineData(870u, "Slash", null, true)]
    [InlineData(874u, null, null, true)]
    [InlineData(48639u, "Attack", null, true)]
    [InlineData(48639u, "auto-attack", null, true)]
    [InlineData(48639u, "Melee", null, true)]
    [InlineData(48639u, "Shot", null, true)]
    [InlineData(40176u, "Unknown", "Attack", true)]
    [InlineData(9909u, "Bahamut's Claw", null, false)]
    [InlineData(18871u, "Fluid Strike", null, false)]
    public void IsAutoAttackActionMatchesIdsAndPrimaryOrFallbackNames(
        uint actionId,
        string? primaryName,
        string? fallbackName,
        bool expected)
    {
        Assert.Equal(expected, MultiLogPhaseAnalyzer.IsAutoAttackAction(actionId, primaryName, fallbackName));
    }

    [Fact]
    public void IsAutoAttackActionMatchesChineseAndJapaneseTokens()
    {
        Assert.True(MultiLogPhaseAnalyzer.IsAutoAttackAction(48639, AutoAttackZh));
        Assert.True(MultiLogPhaseAnalyzer.IsAutoAttackAction(48639, AutoAttackZhFull));
        Assert.True(MultiLogPhaseAnalyzer.IsAutoAttackAction(40176, AutoAttackJa));
        Assert.True(MultiLogPhaseAnalyzer.IsAutoAttackAction(40176, "Unknown", AutoAttackJa));
    }

    [Fact]
    public void MultiHitClusteredLocalizedAutosAreDroppedBeforeAttachPlayerResponses()
    {
        const long start = 100_000;
        var luminaDir = Path.Combine(Path.GetTempPath(), "ae-aa-filter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(luminaDir);

        try
        {
            var luminaPath = Path.Combine(luminaDir, "lumina.json");
            var luminaJson = JsonSerializer.Serialize(new
            {
                actions = new Dictionary<string, object>
                {
                    ["48639"] = new { name = AutoAttackZh, castMs = 0, damageType = "Physical" },
                    ["40176"] = new { name = AutoAttackJa, castMs = 0, damageType = "Physical" },
                    ["46540"] = new { name = "RealCast", castMs = 4000, damageType = "Magical" },
                },
            });
            File.WriteAllText(luminaPath, luminaJson);
            var lumina = LuminaLookupAdapter.LoadFromJsonFile(luminaPath);

            var events = new List<FflogsEncounterEvent>
            {
                // 真实读条（Lumina 缺 isKnockback），玩家在读条期间按防击退
                new() { Timestamp = start + 10_000, Type = "begincast", SourceId = 99, AbilityGameId = 46540, AbilityName = "RealCast" },
                new() { Timestamp = start + 14_000, Type = "cast", SourceId = 99, AbilityGameId = 46540, AbilityName = "RealCast" },
                new() { Timestamp = start + 11_500, Type = "cast", SourceId = 1, AbilityGameId = 7548 },
                new() { Timestamp = start + 11_500, Type = "cast", SourceId = 1, AbilityGameId = 7548 }, // duplicate row
                new() { Timestamp = start + 14_020, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 46540, UnmitigatedAmount = 30_000, TargetMaxHitPoints = 100_000 },

                // 多段聚合平砍（CN 攻击，3 连击在 2.5s 内，且正好落在防击退后）
                new() { Timestamp = start + 12_000, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 48639, AbilityName = "Attack", UnmitigatedAmount = 15_000, TargetMaxHitPoints = 100_000 },
                new() { Timestamp = start + 12_800, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 48639, AbilityName = "Attack", UnmitigatedAmount = 15_000, TargetMaxHitPoints = 100_000 },
                new() { Timestamp = start + 13_600, Type = "damage", SourceId = 99, TargetId = 2, AbilityGameId = 48639, AbilityName = "Attack", UnmitigatedAmount = 15_000, TargetMaxHitPoints = 100_000 },

                // JP 攻撃 多段平砍
                new() { Timestamp = start + 20_000, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 40176, AbilityName = "Attack", UnmitigatedAmount = 12_000, TargetMaxHitPoints = 100_000 },
                new() { Timestamp = start + 21_000, Type = "damage", SourceId = 99, TargetId = 2, AbilityGameId = 40176, AbilityName = "Attack", UnmitigatedAmount = 12_000, TargetMaxHitPoints = 100_000 },
            };

            var fight = new FflogsCachedFightBundle
            {
                CacheSchemaVersion = FflogsCachedFightBundle.CurrentCacheSchemaVersion,
                ReportCode = "TEST1",
                FightId = 1,
                EncounterId = 999,
                StartTime = start,
                EndTime = start + 40_000,
                Actors = StandardActors,
                Events = events,
            };

            var analysis = MultiLogPhaseAnalyzer.BuildAnalysis([fight], lumina, new EncounterAnalysisOptions { EncounterId = "aa-test" });

            Assert.DoesNotContain(analysis.Events, static e => e.ActionId is 48639 or 40176);
            var realCast = Assert.Single(analysis.Events, static e => e.ActionId == 46540);
            Assert.True(realCast.AntiKnockbackRate >= 1.0);
        }
        finally
        {
            if (Directory.Exists(luminaDir))
                Directory.Delete(luminaDir, recursive: true);
        }
    }

    [Fact]
    public void AttachPlayerResponsesPrefersCoveringCastOverInstantHitAndStillHandlesStandaloneInstantKb()
    {
        const long start = 200_000;
        var events = new List<FflogsEncounterEvent>
        {
            // UCOB/DSR 模式：无 Lumina isKnockback 的读条技能，中途夹杂瞬发伤害（且有前驱多段瞬发尾跳 spanEnd 达 40_000ms 伸入防击退窗）
            new() { Timestamp = start + 36_000, Type = "damage", SourceId = 99, TargetId = 3, AbilityGameId = 25577, AbilityName = "Holy Comet", UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 38_000, Type = "damage", SourceId = 99, TargetId = 3, AbilityGameId = 25577, AbilityName = "Holy Comet", UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 40_000, Type = "damage", SourceId = 99, TargetId = 4, AbilityGameId = 25577, AbilityName = "Holy Comet", UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 38_640, Type = "begincast", SourceId = 99, AbilityGameId = 9906, AbilityName = "Tempest Wing" },
            new() { Timestamp = start + 42_619, Type = "cast", SourceId = 99, AbilityGameId = 9906, AbilityName = "Tempest Wing" },
            new() { Timestamp = start + 40_100, Type = "cast", SourceId = 1, AbilityGameId = 7548 },
            new() { Timestamp = start + 41_412, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 9950, AbilityName = "Megaflare", UnmitigatedAmount = 50_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 42_619, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 9906, AbilityName = "Tempest Wing", UnmitigatedAmount = 25_000, TargetMaxHitPoints = 100_000 },

            // 独立瞬发击退（UWU 火神爆裂模式）：无读条覆盖时仍应由 Tier 3 归因
            new() { Timestamp = start + 60_000, Type = "cast", SourceId = 4, AbilityGameId = 7548 },
            new() { Timestamp = start + 62_500, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 11095, AbilityName = "Vulcan Burst", UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 62_500, Type = "damage", SourceId = 99, TargetId = 2, AbilityGameId = 11095, AbilityName = "Vulcan Burst", UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },
        };

        var fight = new FflogsCachedFightBundle
        {
            CacheSchemaVersion = FflogsCachedFightBundle.CurrentCacheSchemaVersion,
            ReportCode = "TEST2",
            FightId = 2,
            EncounterId = 998,
            StartTime = start,
            EndTime = start + 80_000,
            Actors = StandardActors,
            Events = events,
        };

        var analysis = MultiLogPhaseAnalyzer.BuildAnalysis([fight], LuminaLookupAdapter.Empty, new EncounterAnalysisOptions { EncounterId = "kb-tier-test" });

        var tempest = Assert.Single(analysis.Events, static e => e.ActionId == 9906);
        var megaflare = Assert.Single(analysis.Events, static e => e.ActionId == 9950);
        var comet = Assert.Single(analysis.Events, static e => e.ActionId == 25577);
        var vulcan = Assert.Single(analysis.Events, static e => e.ActionId == 11095);

        Assert.Equal(1.0, tempest.AntiKnockbackRate);
        Assert.Equal(0.0, megaflare.AntiKnockbackRate);
        Assert.Equal(0.0, comet.AntiKnockbackRate);
        Assert.Equal(1.0, vulcan.AntiKnockbackRate);
    }

    [Fact]
    public void ComposeFromSpecHonorsTopLevelAndPerPhaseExcludeActions()
    {
        const long start = 300_000;
        var events = new List<FflogsEncounterEvent>
        {
            new() { Timestamp = start + 5_000, Type = "begincast", SourceId = 99, AbilityGameId = 1001, AbilityName = "Opener" },
            new() { Timestamp = start + 8_000, Type = "cast", SourceId = 99, AbilityGameId = 1001, AbilityName = "Opener" },
            new() { Timestamp = start + 10_000, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 45716, AbilityName = "unknown_b294", UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 15_000, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 40115, AbilityName = "unknown_9cb3", UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },
            new() { Timestamp = start + 25_000, Type = "begincast", SourceId = 99, AbilityGameId = 2001, AbilityName = "PhaseTwo" },
            new() { Timestamp = start + 28_000, Type = "cast", SourceId = 99, AbilityGameId = 2001, AbilityName = "PhaseTwo" },
            new() { Timestamp = start + 30_000, Type = "damage", SourceId = 99, TargetId = 1, AbilityGameId = 40115, AbilityName = "unknown_9cb3", UnmitigatedAmount = 20_000, TargetMaxHitPoints = 100_000 },
        };

        var fight = new FflogsCachedFightBundle
        {
            CacheSchemaVersion = FflogsCachedFightBundle.CurrentCacheSchemaVersion,
            ReportCode = "TEST3",
            FightId = 3,
            EncounterId = 997,
            StartTime = start,
            EndTime = start + 45_000,
            Actors = StandardActors,
            Events = events,
        };

        var analysis = MultiLogPhaseAnalyzer.BuildAnalysis([fight], LuminaLookupAdapter.Empty, new EncounterAnalysisOptions { EncounterId = "excl-test" });
        var spec = new EncounterPhaseSpecBuilder("excl-test")
            .ExcludeActions(45716)
            .Phase("p1")
                .ExcludeActions(40115)
            .Phase("p2")
                .StartOnCast(2001)
            .Build();

        var composed = MultiLogPhaseAnalyzer.ComposeFromSpec(
            analysis,
            spec,
            new EncounterAnalysisOptions
            {
                EncounterId = "excl-test",
                EventFilterMode = EncounterEventFilterMode.StructuralAll,
            });

        var p1 = Assert.Single(composed.Schedule.PhaseGraph!.Phases, static p => p.Id == "p1");
        var p2 = Assert.Single(composed.Schedule.PhaseGraph!.Phases, static p => p.Id == "p2");

        Assert.DoesNotContain(p1.Events, static e => e.ActionId is 45716 or 40115);
        Assert.DoesNotContain(p1.SyncPoints, static s => s.Trigger.ActionId is 45716 or 40115);
        Assert.DoesNotContain(p2.Events, static e => e.ActionId == 45716);
        Assert.Contains(p2.Events, static e => e.ActionId == 40115);
    }

    [Fact]
    public void JobTimelineGeneratorFiltersDamageTypesCapsAntiKbWindowAndChecksFlatDowntime()
    {
        var graph = new TimelinePhaseGraph("p1", [
            new TimelinePhase("p1", "P1", null, [], [
                new TimelineEncounterEvent("rw_mag", 15_000, 1001, "MagicRaid", 3_000, 3_000,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                new TimelineEncounterEvent("rw_phys", 120_000, 1002, "PhysRaid", 3_000, 3_000,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Physical, TimelineEventSeverity.High, "p1"),
                new TimelineEncounterEvent("kb1", 40_000, 1003, "Push", 4_000, 4_000,
                    TimelineEncounterEventKind.Knockback, TimelineDamageType.Magical, TimelineEventSeverity.Medium, "p1"),
            ], [], []),
        ]);
        var schedule = new TimelineSchedule(180_000, [], [], [], [], [], graph);

        // Dragoon Feint is Physical-only: must NOT target Magical rw_mag, must target Physical rw_phys.
        var (_, drgScripts) = JobTimelineGenerator.GenerateScriptFiles(schedule, JobProfileLoader.Load("dragoon"));
        var drgCode = string.Join('\n', drgScripts.Select(static s => s.Content));
        Assert.DoesNotContain("OnMechanic(\"rw_mag\"", drgCode, StringComparison.Ordinal);
        Assert.Contains("OnMechanic(\"rw_phys\"", drgCode, StringComparison.Ordinal);
        Assert.Contains("OnMechanic(\"kb1\", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)", drgCode, StringComparison.Ordinal);

        // BlackMage Addle is Magical-only: must target Magical rw_mag, must NOT target Physical rw_phys.
        var (_, blmScripts) = JobTimelineGenerator.GenerateScriptFiles(schedule, JobProfileLoader.Load("blackmage"));
        var blmCode = string.Join('\n', blmScripts.Select(static s => s.Content));
        Assert.Contains("OnMechanic(\"rw_mag\"", blmCode, StringComparison.Ordinal);
        Assert.DoesNotContain("OnMechanic(\"rw_phys\"", blmCode, StringComparison.Ordinal);
        Assert.Contains("OnMechanic(\"kb1\", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)", blmCode, StringComparison.Ordinal);

        // Flat timeline with schedule.Segments downtime covering retry window tail of rw_mag (trigger at 15000, tail at 17000).
        var flatSchedule = new TimelineSchedule(
            60_000,
            [new TimelineSegment(16_000, 20_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("rw_flat", 15_000, 1004, "MagicRaid", 3_000, 3_000,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, null),
            ]);
        var (_, flatBlmScripts) = JobTimelineGenerator.GenerateScriptFiles(flatSchedule, JobProfileLoader.Load("blackmage"));
        var flatBlmCode = string.Join('\n', flatBlmScripts.Select(static s => s.Content));
        Assert.DoesNotContain("UseCommand(\"mit.party.addle\")", flatBlmCode, StringComparison.Ordinal);
    }
}
