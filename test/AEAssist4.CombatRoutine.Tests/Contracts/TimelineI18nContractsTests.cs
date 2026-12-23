using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 时间轴多语言契约回归测试：覆盖 <see cref="TimelineLocale"/>、schema v4 原生 <c>*I18n</c> 解析与校验、
/// <see cref="TimelineScheduleHash"/> 对展示名脱敏、双语脚本 <c>.Note(zhCn, en)</c> 提取、
/// 仓库清单 <c>displayNameI18n</c> 以及 <see cref="AcrTimelineApiDocument"/> 标签键导出。
/// </summary>
public sealed class TimelineI18nContractsTests
{
    [Theory]
    [InlineData("zh", "zh-CN")]
    [InlineData("zh-cn", "zh-CN")]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh-Hans-CN", "zh-CN")]
    [InlineData("ja", "ja")]
    [InlineData("ja-JP", "ja")]
    [InlineData("en", "en")]
    [InlineData("en-US", "en")]
    [InlineData("fr-FR", "en")]
    [InlineData("", "en")]
    [InlineData(null, "en")]
    public void NormalizeMapsLanguageTagsDeterministically(string? raw, string expected)
    {
        Assert.Equal(expected, TimelineLocale.Normalize(raw));
    }

    [Fact]
    public void ResolveFollowsTargetThenEnThenZhCnThenFallbackChain()
    {
        var bilingual = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["zh-cn"] = "\u9B45\u4EA1\u4E4B\u97F3",
            ["en"] = "Killer Voice",
        };

        Assert.Equal("\u9B45\u4EA1\u4E4B\u97F3", TimelineLocale.Resolve(bilingual, "fallback", "zh-CN"));
        Assert.Equal("\u9B45\u4EA1\u4E4B\u97F3", TimelineLocale.Resolve(bilingual, "fallback", "zh-cn"));
        Assert.Equal("Killer Voice", TimelineLocale.Resolve(bilingual, "fallback", "en-US"));
        // Missing ja falls back to en before zh-CN.
        Assert.Equal("Killer Voice", TimelineLocale.Resolve(bilingual, "fallback", "ja"));

        var zhOnly = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["zh-CN"] = "\u5F00\u573A",
        };
        Assert.Equal("\u5F00\u573A", TimelineLocale.Resolve(zhOnly, "fallback", "en"));

        Assert.Equal("fallback", TimelineLocale.Resolve(null, "fallback", "en"));
        Assert.Equal(string.Empty, TimelineLocale.Resolve(null, null, "en"));
    }

    [Theory]
    [InlineData(" EN ", "ja", "Target")]
    [InlineData("en-US", "en", "Target")]
    [InlineData(" En_gb ", "ja", "Target")]
    [InlineData("zh-Hans", "en", "Target")]
    [InlineData("ja-JP", "ja", "Target")]
    [InlineData("de", "en", "fallback")]
    [InlineData("english", "ja", "fallback")]
    public void ResolveDoesNotTreatUnknownMapKeysAsEnglish(string locale, string language, string expected)
    {
        var map = new Dictionary<string, string>
        {
            ["fr-FR"] = "French",
            [locale] = "Target",
        };

        Assert.Equal(expected, TimelineLocale.Resolve(map, "fallback", language));
    }

    [Fact]
    public void EncounterAndJobSchemaV4AcceptAndResolveI18nFields()
    {
        const string encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "m9s",
              "title": "\u91CD\u91CF\u7EA71",
              "titleI18n": {
                "zh-CN": "\u91CD\u91CF\u7EA71",
                "en": "AAC Heavyweight M1 (Savage)"
              },
              "territoryId": 1321,
              "schedule": {
                "lengthMs": 120000,
                "dotBlacklist": [
                  {
                    "dataId": 9001,
                    "name": "\u76FE\u724C",
                    "nameI18n": { "zh-CN": "\u76FE\u724C", "en": "Shield" }
                  }
                ],
                "targets": [
                  {
                    "id": "boss",
                    "dataId": 19167,
                    "name": "Vamp Fatale",
                    "nameI18n": { "zh-CN": "\u81F4\u547D\u866B\u540E", "en": "Vamp Fatale" },
                    "role": "focus",
                    "spawnMs": 0
                  }
                ],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "name": "P1 \u5F00\u573A",
                      "nameI18n": { "zh-CN": "P1 \u5F00\u573A", "en": "P1 Opener" },
                      "events": [
                        {
                          "id": "p1_45956_1",
                          "offsetMs": 6000,
                          "actionId": 45956,
                          "name": "\u9B45\u4EA1\u4E4B\u97F3",
                          "nameI18n": { "zh-CN": "\u9B45\u4EA1\u4E4B\u97F3", "en": "Killer Voice" },
                          "castMs": 5000,
                          "impactOffsetMs": 5000,
                          "kind": "Raidwide",
                          "damageType": "Magical",
                          "severity": "High"
                        }
                      ]
                    }
                  ]
                }
              }
            }
            """;

        TimelineDocumentValidator.Validate(encounterJson, "m9s.encounter.json", requireAcrId: false);

        using var doc = JsonDocument.Parse(encounterJson);
        Assert.Equal("AAC Heavyweight M1 (Savage)", TimelineLocale.GetDisplayTitle(doc.RootElement, "en"));
        Assert.Equal("\u91CD\u91CF\u7EA71", TimelineLocale.GetDisplayTitle(doc.RootElement, "zh-CN"));

        var schedule = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), "m9s.encounter.json");

        var dot = Assert.Single(schedule.DotBlacklist);
        Assert.Equal("Shield", dot.GetDisplayName("en"));
        Assert.Equal("\u76FE\u724C", dot.GetDisplayName("zh-CN"));

        var target = Assert.Single(schedule.Targets);
        Assert.Equal("Vamp Fatale", target.GetDisplayName("en"));
        Assert.Equal("\u81F4\u547D\u866B\u540E", target.GetDisplayName("zh-CN"));
        var boundTarget = target.BindTo(12345UL);
        Assert.Equal("\u81F4\u547D\u866B\u540E", boundTarget.GetDisplayName("zh-CN"));

        var phase = Assert.Single(schedule.PhaseGraph!.Phases);
        Assert.Equal("P1 Opener", phase.GetDisplayName("en"));
        Assert.Equal("P1 \u5F00\u573A", phase.GetDisplayName("zh-CN"));

        var ev = Assert.Single(phase.Events);
        Assert.Equal("Killer Voice", ev.GetDisplayName("en"));
        Assert.Equal("\u9B45\u4EA1\u4E4B\u97F3", ev.GetDisplayName("zh-CN"));

        const string jobJson = """
            {
              "schemaVersion": 4,
              "kind": "job",
              "id": "bard-m9s",
              "title": "M9S Bard",
              "titleI18n": { "zh-CN": "\u91CD\u91CF\u7EA71 \u00B7 \u541F\u6E38\u8BD7\u4EBA", "en": "M9S - Bard" },
              "territoryId": 1321,
              "acrId": "ai.bard",
              "encounterId": "m9s",
              "encounterHash": "0123456789abcdef",
              "scripts": [ "scripts/P01_P1.cs" ]
            }
            """;

        TimelineDocumentValidator.Validate(jobJson, "m9s.job.json", requireAcrId: true);
        using var jobDoc = JsonDocument.Parse(jobJson);
        Assert.Equal("M9S - Bard", TimelineLocale.GetDisplayTitle(jobDoc.RootElement, "en"));
    }

    [Theory]
    [InlineData("""123""")]
    [InlineData("""[]""")]
    [InlineData("""{ "": "bad" }""")]
    [InlineData("""{ "en": "" }""")]
    [InlineData("""{ "en": 42 }""")]
    [InlineData("""{ "en": "A", "EN": "B" }""")]
    public void RejectsMalformedI18nMapsInEncounterAndJobDocuments(string invalidMapJson)
    {
        var encJson = $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "titleI18n": {{invalidMapJson}},
              "schedule": { "lengthMs": 60000 }
            }
            """;
        Assert.Throws<FormatException>(() => TimelineDocumentValidator.Validate(encJson, "bad-enc.json", requireAcrId: false));

        var phaseJson = $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [ { "id": "p1", "nameI18n": {{invalidMapJson}} } ]
                }
              }
            }
            """;
        Assert.Throws<FormatException>(() => TimelineDocumentValidator.Validate(phaseJson, "bad-phase.json", requireAcrId: false));

        var jobJson = $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "titleI18n": {{invalidMapJson}},
              "acrId": "ai.bard",
              "encounterId": "m9s",
              "encounterHash": "0123456789abcdef",
              "scripts": [ "scripts/P01.cs" ]
            }
            """;
        Assert.Throws<FormatException>(() => TimelineDocumentValidator.Validate(jobJson, "bad-job.json", requireAcrId: true));
    }

    [Fact]
    public void ScheduleHashIgnoresDisplayNamesAndI18nButRetainsVoiceLineText()
    {
        const string baseJson = """
            {
              "lengthMs": 120000,
              "targets": [
                { "id": "boss", "dataId": 19167, "name": "Boss A", "role": "focus", "spawnMs": 0 }
              ],
              "phaseGraph": {
                "initialPhaseId": "p1",
                "phases": [
                  {
                    "id": "p1",
                    "name": "Phase One",
                    "events": [
                      {
                        "id": "ev1",
                        "offsetMs": 5000,
                        "actionId": 45956,
                        "name": "Original Mechanic",
                        "castMs": 4000,
                        "impactOffsetMs": 4000,
                        "kind": "Raidwide",
                        "damageType": "Magical",
                        "severity": "High"
                      }
                    ],
                    "transitions": [
                      { "targetPhaseId": "p2", "trigger": { "kind": "voice-line", "text": "Behold!" } }
                    ]
                  },
                  { "id": "p2", "name": "Phase Two" }
                ]
              }
            }
            """;

        const string renamedWithI18nJson = """
            {
              "lengthMs": 120000,
              "targets": [
                {
                  "id": "boss",
                  "dataId": 19167,
                  "name": "Renamed Boss",
                  "nameI18n": { "zh-CN": "\u9996\u9886", "en": "Boss" },
                  "role": "focus",
                  "spawnMs": 0
                }
              ],
              "phaseGraph": {
                "initialPhaseId": "p1",
                "phases": [
                  {
                    "id": "p1",
                    "name": "\u7B2C\u4E00\u9636\u6BB5",
                    "nameI18n": { "zh-CN": "\u7B2C\u4E00\u9636\u6BB5", "en": "Phase 1" },
                    "events": [
                      {
                        "id": "ev1",
                        "offsetMs": 5000,
                        "actionId": 45956,
                        "name": "\u9B45\u4EA1\u4E4B\u97F3",
                        "nameI18n": { "zh-CN": "\u9B45\u4EA1\u4E4B\u97F3", "en": "Killer Voice" },
                        "castMs": 4000,
                        "impactOffsetMs": 4000,
                        "kind": "Raidwide",
                        "damageType": "Magical",
                        "severity": "High"
                      }
                    ],
                    "transitions": [
                      { "targetPhaseId": "p2", "trigger": { "kind": "voice-line", "text": "Behold!" } }
                    ]
                  },
                  { "id": "p2", "name": null, "nameI18n": { "en": "Phase 2" } }
                ]
              }
            }
            """;

        var voiceChangedJson = baseJson.Replace("Behold!", "Tremble!", StringComparison.Ordinal);

        using var baseDoc = JsonDocument.Parse(baseJson);
        using var renamedDoc = JsonDocument.Parse(renamedWithI18nJson);
        using var voiceDoc = JsonDocument.Parse(voiceChangedJson);

        var baseHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(baseDoc.RootElement, "base"));
        var renamedHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(renamedDoc.RootElement, "renamed"));
        var voiceHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(voiceDoc.RootElement, "voice"));

        Assert.Equal(baseHash, renamedHash);
        Assert.NotEqual(baseHash, voiceHash);
    }

    [Fact]
    public void RepositoryManifestAndInfoResolveDisplayNameI18n()
    {
        const string manifestJson = """
            {
              "schema": "aeassist4-timeline-repo-v1",
              "id": "_baseline",
              "displayName": "AEAssist4 Official",
              "displayNameI18n": {
                "zh-CN": "AEAssist4 \u5B98\u65B9\u65F6\u95F4\u8F74",
                "en": "AEAssist4 Official Timelines"
              },
              "official": true,
              "version": "1.0.0"
            }
            """;

        Assert.True(TimelineRepositoryLayout.TryParseManifest(manifestJson, out var manifest, out var error), error);
        Assert.NotNull(manifest);
        Assert.Equal("AEAssist4 Official Timelines", manifest!.GetDisplayName("en"));
        Assert.Equal("AEAssist4 \u5B98\u65B9\u65F6\u95F4\u8F74", manifest.GetDisplayName("zh-CN"));

        using var temp = new TemporaryDirectory();
        var repoDir = Path.Combine(temp.Path, "_baseline");
        Directory.CreateDirectory(repoDir);
        File.WriteAllText(Path.Combine(repoDir, TimelineRepositoryLayout.ManifestFileName), manifestJson, Encoding.UTF8);

        var info = TimelineRepositoryLayout.ReadRepository(repoDir);
        Assert.True(info.IsValid, info.Error);
        Assert.Equal("AEAssist4 Official Timelines", info.GetDisplayName("en"));
        Assert.Equal("AEAssist4 \u5B98\u65B9\u65F6\u95F4\u8F74", info.GetDisplayName("zh-cn"));
    }

    [Fact]
    public void BilingualScriptNoteOverloadsExtractNoteI18nForJobAndEncounterScripts()
    {
        const string jobScriptSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestScripts;

            public sealed class BilingualJobScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseEnter("p1")
                        .Note("\u5F00\u573A\u51CF\u4F24", "Opening mitigation")
                        .UseCommand("mit.party.troubadour");
                    plan.AtPhaseTime("p1", 5000)
                        .Note("Single note")
                        .UseCommand("mit.party.natures_minne");
                }
            }
            """;

        const string encounterScriptSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestEncounterScripts;

            public sealed class BilingualEncounterScript : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1");
                    plan.DeclareVariable("mode", "a", "a", "b");
                    plan.OnPhaseEnter("p1")
                        .Note("\u91CD\u7F6E\u72B6\u6001", "Reset state")
                        .SetVariable("mode", "a");
                }
            }
            """;

        using var temp = new TemporaryDirectory();
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));

        var jobPath = Path.Combine(temp.Path, "BilingualJob.cs");
        File.WriteAllText(jobPath, jobScriptSource);
        var jobCompile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("scripts/BilingualJob.cs", jobPath, jobScriptSource)],
            cacheDir,
            TimelineScriptKind.Job,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(jobCompile.Success, string.Join(" | ", jobCompile.Diagnostics));

        var jobCompiled = jobCompile.Compiled!;
        using (jobCompiled)
        {
            var extracted = TimelineScriptPlanExtractor.Extract(jobCompiled, schedule);
            Assert.True(extracted.Success, string.Join(" | ", extracted.Diagnostics));
            Assert.Equal(2, extracted.Plan!.Watches.Count);

            var bilingualWatch = extracted.Plan.Watches[0];
            Assert.Equal("\u5F00\u573A\u51CF\u4F24", bilingualWatch.Note);
            Assert.NotNull(bilingualWatch.NoteI18n);
            Assert.Equal("Opening mitigation", bilingualWatch.GetDisplayNote("en"));
            Assert.Equal("\u5F00\u573A\u51CF\u4F24", bilingualWatch.GetDisplayNote("zh-CN"));

            var singleWatch = extracted.Plan.Watches[1];
            Assert.Null(singleWatch.NoteI18n);
            Assert.Equal("Single note", singleWatch.GetDisplayNote("en"));
        }

        var encPath = Path.Combine(temp.Path, "BilingualEnc.cs");
        File.WriteAllText(encPath, encounterScriptSource);
        var encCompile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("scripts/BilingualEnc.cs", encPath, encounterScriptSource)],
            cacheDir,
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(encCompile.Success, string.Join(" | ", encCompile.Diagnostics));

        var encCompiled = encCompile.Compiled!;
        using (encCompiled)
        {
            var extracted = TimelineEncounterPlanExtractor.Extract(encCompiled, schedule);
            Assert.True(extracted.Success, string.Join(" | ", extracted.Diagnostics));
            var sensor = Assert.Single(extracted.Plan!.Sensors);
            Assert.Equal("\u91CD\u7F6E\u72B6\u6001", sensor.Note);
            Assert.NotNull(sensor.NoteI18n);
            Assert.Equal("Reset state", sensor.GetDisplayNote("en"));
            Assert.Equal("\u91CD\u7F6E\u72B6\u6001", sensor.GetDisplayNote("zh-CN"));
        }
    }

    [Fact]
    public void AcrTimelineApiDocumentExportsLabelKeysForMutationsAndHotkeys()
    {
        var ui = new RotationUi(
            Controls:
            [
                new UiControl("auto_dot", "ai.demo.control.auto_dot", UiControlKind.Toggle, SettingValue.FromBool(true))
                {
                    ShortLabelKey = "ai.demo.short.auto_dot",
                },
            ],
            Settings: [],
            Hotkeys:
            [
                new RotationHotkey("hk_burst", "ai.demo.hotkey.burst", new HotkeyChord(VirtualKeys.VK_1), new Binding(BindingKind.Command, "demo.burst")),
            ],
            Mutations:
            [
                new NamedSettingMutation("dots.off", "auto_dot", SettingValue.FromBool(false))
                {
                    Summary = "Disable DoT maintenance.",
                },
            ]);

        var rotation = Contracts.Rotation.Create()
            .ActionCatalog(new ActionCatalog([
                new ActionCatalogEntry(new("burst-shot"), ActionKind.Gcd, 1, ActionTargetCompatibility.Hostile, false),
            ]))
            .Resolver(ResolverLane.Always, static (_, _) => ResolverResult.NoDecision)
            .Command("demo.burst", static (_, _) => NamedCommandResult.Completed)
            .Ui(ui);

        var info = new RotationInfo(new RotationId("ai.demo"), "Demo", "AEAssist4", [JobId.Bard], 100, 100);
        var doc = AcrTimelineApiDocument.FromRotation(new PackageId("AEAssist.ACR.Demo"), info, rotation);

        var mutation = Assert.Single(doc.Mutations, static m => m.Key == "dots.off");
        Assert.Equal("ai.demo.control.auto_dot", mutation.LabelKey);
        Assert.Equal("ai.demo.short.auto_dot", mutation.ShortLabelKey);

        var hotkey = Assert.Single(doc.Hotkeys);
        Assert.Equal("ai.demo.hotkey.burst", hotkey.LabelKey);

        var json = doc.ToJson();
        Assert.Contains("\"labelKey\": \"ai.demo.control.auto_dot\"", json, StringComparison.Ordinal);
        Assert.Contains("\"shortLabelKey\": \"ai.demo.short.auto_dot\"", json, StringComparison.Ordinal);
        Assert.Contains("\"labelKey\": \"ai.demo.hotkey.burst\"", json, StringComparison.Ordinal);
    }
}
