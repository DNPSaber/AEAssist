using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Repository;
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
            timelinesDir: @"C:\Timelines",
            acrDir: @"C:\ACR",
            encounterPath: @"C:\Timelines\m9s.encounter.json",
            jobPath: null,
            uiLanguage: uiLanguage);

        Assert.Equal("--lang", args[0]);
        Assert.Equal(expectedLang, args[1]);
        Assert.Contains("--timelines-dir", args);
        Assert.Contains("--acr-dir", args);
        Assert.Contains("--encounter", args);
        Assert.DoesNotContain("--job", args);
    }

    [Fact]
    public void LoaderDiscoversLocalizedEncounterAndJobTitlesWithRepositoryDisplayNameI18n()
    {
        using var dir = new TemporaryDirectory();
        var baselinesDir = Path.Combine(dir.Path, "Timelines", "_baseline");
        var customRepoDir = Path.Combine(dir.Path, "Timelines", "raidteam");
        Directory.CreateDirectory(Path.Combine(baselinesDir, "encounters", "savage"));
        Directory.CreateDirectory(Path.Combine(baselinesDir, "jobs", "savage", "ai.bard"));
        Directory.CreateDirectory(Path.Combine(customRepoDir, "jobs", "savage", "ai.bard"));

        File.WriteAllText(
            Path.Combine(baselinesDir, "timeline-repo.json"),
            """
            {
              "schema": "aeassist4-timeline-repo-v1",
              "id": "_baseline",
              "displayName": "AEAssist4 Official",
              "displayNameI18n": { "zh-CN": "AE4-ZH-Repo", "en": "AE4-EN-Repo" },
              "official": true,
              "version": "1.0.0"
            }
            """);

        File.WriteAllText(
            Path.Combine(customRepoDir, "timeline-repo.json"),
            """
            {
              "schema": "aeassist4-timeline-repo-v1",
              "id": "raidteam",
              "displayName": "RaidTeam-Default",
              "displayNameI18n": { "zh-CN": "Team-ZH", "en": "Team-EN" },
              "official": false,
              "version": "1.0.0"
            }
            """);

        const string encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "m9s",
              "territoryId": 1321,
              "title": "M9S-Fallback",
              "titleI18n": { "zh-CN": "M9S-ZH", "en": "AAC Heavyweight M1 (Savage)" },
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "name": "P1-Fallback",
                      "nameI18n": { "zh-CN": "P1-ZH", "en": "P1 Opener" }
                    }
                  ]
                }
              }
            }
            """;
        var encounterPath = Path.Combine(baselinesDir, "encounters", "savage", "m9s.encounter.json");
        File.WriteAllText(encounterPath, encounterJson);
        using var doc = JsonDocument.Parse(encounterJson);
        var hash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encounterPath));

        // 官方职业轴不写 titleI18n：应自动继承关联副本轴的 titleI18n。
        File.WriteAllText(
            Path.Combine(baselinesDir, "jobs", "savage", "ai.bard", "m9s.job.json"),
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "ai.bard",
              "encounterId": "m9s",
              "encounterHash": "{{hash}}"
            }
            """);

        // 第三方职业轴声明独立 titleI18n：展示名应附带本地化仓库名。
        File.WriteAllText(
            Path.Combine(customRepoDir, "jobs", "savage", "ai.bard", "m9s.job.json"),
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "ai.bard",
              "encounterId": "m9s",
              "encounterHash": "{{hash}}",
              "title": "Custom-Fallback",
              "titleI18n": { "zh-CN": "Custom-ZH", "en": "Custom Bard M9S" }
            }
            """);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1321, "ai.bard");
        Assert.Equal(2, candidates.Count);

        var official = candidates[0];
        Assert.Equal("m9s.job", official.Name);
        Assert.Equal(1321u, official.TerritoryId);
        Assert.Equal("M9S-ZH", official.GetDisplayName("zh-CN"));
        Assert.Equal("AAC Heavyweight M1 (Savage)", official.GetDisplayName("en"));

        var thirdParty = candidates[1];
        Assert.Equal("m9s.job@raidteam", thirdParty.Name);
        Assert.Equal("Custom-ZH (@Team-ZH)", thirdParty.GetDisplayName("zh-CN"));
        Assert.Equal("Custom Bard M9S (@Team-EN)", thirdParty.GetDisplayName("en"));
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
    public void RepositorySourceStateResolvesLocalizedDisplayName()
    {
        var source = new TimelineRepositorySourceState(
            "https://github.com/example/timelines",
            "UserLabel",
            "example",
            "DefaultRepoName",
            "1.0.0",
            "1.0.0",
            Installed: true,
            HasUpdate: false,
            TimelineRepositoryState.Installed,
            Error: null,
            DisplayNameI18n: TimelineLocale.CreateBilingualMap("Repo-ZH", "Repo-EN"));

        Assert.Equal("Repo-ZH", source.GetDisplayName("zh-CN"));
        Assert.Equal("Repo-EN", source.GetDisplayName("en"));

        var fallbackOnly = source with { DisplayName = null, DisplayNameI18n = null };
        Assert.Equal("UserLabel", fallbackOnly.GetDisplayName("en"));
    }

    [Fact]
    public void TimelineUiLocalizerAndRecapLocalizeErrorsOutcomesAndMarkdown()
    {
        var enTable = LoadHostLocTable("en.json");
        var zhTable = LoadHostLocTable("zh-cn.json");
        Func<string, object?[], string> enLoc = (key, args) => Format(enTable, key, args);
        Func<string, object?[], string> zhLoc = (key, args) => Format(zhTable, key, args);

        var dupEn = TimelineUiLocalizer.LocalizeRepositoryError("Repository URL is already configured.", enLoc);
        var dupZh = TimelineUiLocalizer.LocalizeRepositoryError("Repository URL is already configured.", zhLoc);
        Assert.Equal(enTable["combat.timeline_repo_err_duplicate_url"], dupEn);
        Assert.Equal(zhTable["combat.timeline_repo_err_duplicate_url"], dupZh);
        Assert.NotEqual(dupEn, dupZh);

        var conflictZh = TimelineUiLocalizer.LocalizeRepositoryError("repository id 'demo' is already used by 'https://a'", zhLoc);
        Assert.Contains("demo", conflictZh, StringComparison.Ordinal);
        Assert.Contains("https://a", conflictZh, StringComparison.Ordinal);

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
