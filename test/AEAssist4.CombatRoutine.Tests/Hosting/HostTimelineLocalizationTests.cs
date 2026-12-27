using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.ContentPacks;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 宿主时间轴与职业多语言回归测试：覆盖 loc 键全量对称性、Host → Timeline Studio `--lang` 传递、
/// 候选时间轴/阶段/仓库显示名动态切换、诊断与仓库错误本地化以及全部职业显示名映射。
/// </summary>
public sealed class HostTimelineLocalizationTests
{
    [Fact]
    public void HostLocalizationTablesHaveExactKeyParityAndNonEmptyValues()
    {
        var en = LoadHostLocTable("en.json");
        var zh = LoadHostLocTable("zh-cn.json");

        foreach (var (key, value) in en)
        {
            Assert.False(string.IsNullOrWhiteSpace(value), $"en.json key '{key}' is empty.");
            Assert.True(zh.TryGetValue(key, out var zhValue), $"zh-cn.json is missing key '{key}'.");
            Assert.False(string.IsNullOrWhiteSpace(zhValue), $"zh-cn.json key '{key}' is empty.");
        }

        foreach (var (key, value) in zh)
        {
            Assert.False(string.IsNullOrWhiteSpace(value), $"zh-cn.json key '{key}' is empty.");
            Assert.True(en.ContainsKey(key), $"en.json is missing key '{key}'.");
        }
    }

    [Theory]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh-cn", "zh-CN")]
    [InlineData("en", "en")]
    [InlineData("en-US", "en")]
    [InlineData("", "en")]
    [InlineData(null, "en")]
    [InlineData("ja", "ja")]
    public void AppendTimelineStudioArgumentsAlwaysPassesNormalizedLang(string? uiLanguage, string expectedLang)
    {
        var args = new List<string>();
        RotationPanel.AppendTimelineStudioArguments(
            args,
            packsDir: @"C:\Packs",
            acrDir: @"C:\ACR",
            encounterPath: @"C:\Packs\m9s.encounter.json",
            jobPath: null,
            uiLanguage: uiLanguage);

        Assert.Equal("--lang", args[0]);
        Assert.Equal(expectedLang, args[1]);
        Assert.Contains("--packs-dir", args);
        Assert.DoesNotContain("--timelines-dir", args);
        Assert.Contains("--acr-dir", args);
        Assert.Contains("--encounter", args);
        Assert.DoesNotContain("--job", args);
    }

    [Fact]
    public void LoaderDiscoversLocalizedEncounterAndJobTitlesWithRepositoryDisplayNameI18n()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("hostloc");
        var packDir = Path.Combine(temp.Path, "Packs", "_official");
        var jobRelative = "timeline/jobs/savage/ai.bard/m9s.job.json";
        var scriptRelative = "timeline/jobs/savage/ai.bard/scripts/m9s/P01.cs";
        var jobSha = ContentPackTestFixtures.WriteFile(packDir, jobRelative, """
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "ai.bard",
              "encounterId": "m9s",
              "territoryId": 1321,
              "title": "M9S-Fallback",
              "titleI18n": { "zh-CN": "M9S-ZH", "en": "AAC Heavyweight M1 (Savage)" }
            }
            """);
        var scriptSha = ContentPackTestFixtures.WriteFile(packDir, scriptRelative, "// host localization probe\n");
        ContentPackTestFixtures.WritePackFile(packDir, ContentPackTestFixtures.PackDocument("_official", "official", null,
        [
            ContentPackTestFixtures.Entry("m9s", ContentPackRoles.JobAxis, "ai.bard", "bundle", jobRelative, jobSha, e =>
            {
                e["territoryId"] = 1321u;
                e["encounterId"] = "m9s";
                e["acrId"] = "ai.bard";
                e["encounterHash"] = "0123456789abcdef";
                e["scripts"] = new JsonArray(scriptRelative);
            }),
            ContentPackTestFixtures.Entry("m9s", ContentPackRoles.JobScript, "ai.bard/P01", "bundle", scriptRelative, scriptSha, e =>
            {
                e["encounterId"] = "m9s";
                e["acrId"] = "ai.bard";
            }),
        ]));

        var candidates = new EncounterTimelineLoader().FindCandidates(packDir, 1321, "ai.bard");
        var official = Assert.Single(candidates);
        Assert.Equal("m9s", official.Name);
        Assert.Equal(1321u, official.TerritoryId);
        Assert.Equal("M9S-ZH", official.GetDisplayName("zh-CN"));
        Assert.Equal("AAC Heavyweight M1 (Savage)", official.GetDisplayName("en"));
    }

    [Fact]
    public void RuntimeStatusAndTimelineServiceResolvePhaseAndTitleDynamicallyByLanguage()
    {
        var phase = new TimelinePhase("p1", "P1-Fallback", null, [], [], [], [])
        {
            NameI18n = TimelineLocale.CreateBilingualMap("P1-ZH", "Phase 1 Opener"),
        };
        var schedule = new TimelineSchedule(
            120_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1", [phase]));

        var timelineService = new CombatTimelineService();
        timelineService.Set(schedule);
        timelineService.SetPhaseState(new TimelinePhaseState("p1", 15_000, 0));

        Assert.Equal("P1-ZH", timelineService.GetCurrentPhaseDisplayName("zh-CN"));
        Assert.Equal("Phase 1 Opener", timelineService.GetCurrentPhaseDisplayName("en"));

        var status = new TimelineRuntimeStatus(
            "m9s.job",
            @"C:\Timelines\m9s.job.json",
            EncounterTimelineLoadOutcome.Loaded,
            null,
            "p1",
            15_000,
            TimelineScriptRuntimeState.Active,
            null,
            @"C:\Timelines",
            1,
            ActiveTitle: "M9S-Default",
            ActiveTitleI18n: TimelineLocale.CreateBilingualMap("M9S-ZH", "M9S-EN"),
            ActiveTerritoryId: 1321,
            CurrentPhaseName: phase.Name,
            CurrentPhaseNameI18n: phase.NameI18n);

        Assert.Equal("M9S-ZH", status.GetDisplayName("zh-CN"));
        Assert.Equal("M9S-EN", status.GetDisplayName("en"));
        Assert.Equal("P1-ZH", status.GetCurrentPhaseDisplayName("zh-CN"));
        Assert.Equal("Phase 1 Opener", status.GetCurrentPhaseDisplayName("en"));
    }

    [Fact]
    public void TimelineUiLocalizerAndRecapLocalizeErrorsOutcomesAndMarkdown()
    {
        var enTable = LoadHostLocTable("en.json");
        var zhTable = LoadHostLocTable("zh-cn.json");
        Func<string, object?[], string> enLoc = (key, args) => Format(enTable, key, args);
        Func<string, object?[], string> zhLoc = (key, args) => Format(zhTable, key, args);

        var diagZh = TimelineUiLocalizer.LocalizeTimelineDiagnostic("Timeline watch references undeclared command 'foo.bar'.", zhLoc);
        Assert.Contains("foo.bar", diagZh, StringComparison.Ordinal);
        Assert.NotEqual("Timeline watch references undeclared command 'foo.bar'.", diagZh);

        Assert.Equal(zhTable["combat.timeline_outcome_loaded"], TimelineUiLocalizer.LocalizeLoadOutcome(EncounterTimelineLoadOutcome.Loaded, zhLoc));
        Assert.Equal(zhTable["combat.timeline_script_active"], TimelineUiLocalizer.LocalizeScriptState(TimelineScriptRuntimeState.Active, zhLoc));

        var tracker = new TimelineFightRecapTracker();
        tracker.Reset("m9s.job", "ai.bard", 1321);
        tracker.RecordPhaseTransition(0, null, "p1");
        var status = new TimelineRuntimeStatus(
            "m9s.job",
            @"C:\Timelines\m9s.job.json",
            EncounterTimelineLoadOutcome.Loaded,
            null,
            "p1",
            500,
            TimelineScriptRuntimeState.Active,
            null,
            @"C:\Timelines",
            tracker.Count,
            ActiveTitle: "M9S",
            ActiveTitleI18n: TimelineLocale.CreateBilingualMap("M9S-ZH", "M9S-EN"),
            CurrentPhaseName: "P1",
            CurrentPhaseNameI18n: TimelineLocale.CreateBilingualMap("P1-ZH", "P1-EN"));

        var zhRecap = tracker.BuildMarkdownSummary(status, zhLoc, "zh-CN");
        Assert.Contains(zhTable["combat.recap_title"], zhRecap, StringComparison.Ordinal);
        Assert.Contains("M9S-ZH", zhRecap, StringComparison.Ordinal);
        Assert.Contains("P1-ZH", zhRecap, StringComparison.Ordinal);

        var enRecap = tracker.BuildMarkdownSummary(status, enLoc, "en");
        Assert.Contains(enTable["combat.recap_title"], enRecap, StringComparison.Ordinal);
        Assert.Contains("M9S-EN", enRecap, StringComparison.Ordinal);
        Assert.Contains("P1-EN", enRecap, StringComparison.Ordinal);
    }

    [Fact]
    public void JobLocalizationCoversEveryJobIdInBothLanguages()
    {
        var enTable = LoadHostLocTable("en.json");
        var zhTable = LoadHostLocTable("zh-cn.json");
        Func<string, object?[], string> enLoc = (key, args) => Format(enTable, key, args);
        Func<string, object?[], string> zhLoc = (key, args) => Format(zhTable, key, args);

        foreach (var job in Enum.GetValues<JobId>())
        {
            var key = JobLocalization.GetKey(job);
            Assert.NotNull(key);
            Assert.True(enTable.ContainsKey(key!), $"Missing en.json entry for {job} ({key}).");
            Assert.True(zhTable.ContainsKey(key!), $"Missing zh-cn.json entry for {job} ({key}).");

            var enName = JobLocalization.GetDisplayName(job, enLoc);
            var zhName = JobLocalization.GetDisplayName(job, zhLoc);
            Assert.False(string.IsNullOrWhiteSpace(enName));
            Assert.False(string.IsNullOrWhiteSpace(zhName));
            Assert.NotEqual(key, enName);
            Assert.NotEqual(key, zhName);
            Assert.NotEqual(enName, zhName);
        }
    }

    private static Dictionary<string, string> LoadHostLocTable(string fileName)
    {
        var assembly = typeof(LocalizationService).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourcePaths.LocPrefix + fileName)
            ?? throw new InvalidOperationException($"Missing embedded loc resource '{fileName}'.");
        using var doc = JsonDocument.Parse(stream);
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var prop in doc.RootElement.EnumerateObject())
            dict[prop.Name] = prop.Value.GetString() ?? string.Empty;
        return dict;
    }

    private static string Format(Dictionary<string, string> table, string key, object?[] args)
    {
        var template = table.GetValueOrDefault(key, key);
        return args.Length == 0 ? template : string.Format(template, args);
    }
}
