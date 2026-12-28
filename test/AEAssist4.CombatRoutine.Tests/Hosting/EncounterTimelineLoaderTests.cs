using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.ContentPacks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 时间轴文件挑选与加载测试（S2 全量 bundle）：只从官方内容包 <c>Packs/_official</c> 的 <c>jobAxis</c> 条目按
/// <c>acrId</c>/<c>territoryId</c> 过滤候选（<c>Name</c> 为文件 stem），
/// 校验双文件关联哈希、响应窗口贴回、<c>phaseBound</c> 阶段图约束，以及直连/传递副作用白名单引用拒绝。
/// </summary>
public sealed class EncounterTimelineLoaderTests
{
    private const string DefaultScript = """
        using AEAssist4.CombatRoutine.Contracts;
        public sealed class ValidJobScript : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("*");
                plan.OnPhaseEnter("*").ApplyMutation("burst.on");
                plan.OnPhaseEnter("*").UseHotkey("hotkey.opener");
            }
        }
        """;

    [Fact]
    public void FindsTerritorySpecificCandidate()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        WriteJobPackage(dir.Path, "jobs/1122/bard", "bard.job.json", "bard", "m2s", hash, DefaultScript);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard");

        var candidate = Assert.Single(candidates);
        Assert.Equal("bard", candidate.Name);
        Assert.Equal(TimelineRepositoryLayout.BaselineRepositoryId, candidate.RepositoryId);
        Assert.Contains("1122", candidate.FilePath);
    }

    [Fact]
    public void FallsBackToDefaultWhenTerritoryFolderMissing()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        WriteJobPackage(dir.Path, "jobs/default/bard", "bard.job.json", "bard", "m2s", hash, DefaultScript);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 9999, "bard");

        var candidate = Assert.Single(candidates);
        Assert.Equal("bard", candidate.Name);
        Assert.Contains("default", candidate.FilePath);
    }

    [Fact]
    public void FindsCategorySubdirectoryEncounterAndJobCandidatesByTerritoryId()
    {
        using var dir = new TemporaryDirectory();
        const string uwuEncounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "uwu",
              "territoryId": 777,
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "events": [ { "id": "rw-1", "offsetMs": 10000, "kind": "Raidwide" } ] }
                  ]
                }
              }
            }
            """;
        var encRel = "timeline/encounters/ultimate/uwu.encounter.json";
        var encDir = Path.Combine(PackRoot(dir.Path), "timeline", "encounters", "ultimate");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, "uwu.encounter.json");
        File.WriteAllText(encPath, uwuEncounterJson);
        UpsertEntries(dir.Path, "uwu", acrId: null,
        [
            ContentPackTestFixtures.Entry("uwu", ContentPackRoles.EncounterAxis, "uwu", "bundle", encRel, ContentPackPathPolicy.Sha256File(encPath), e =>
            {
                e["encounterId"] = "uwu";
                e["territoryId"] = 777u;
                e["cfcId"] = 1u;
            }),
        ]);

        using var encDoc = JsonDocument.Parse(uwuEncounterJson);
        var uwuHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        // 无 job 轴时，独立副本轴（encounterAxis）按 territoryId=777 成为 encounter-only 候选。
        var encounterOnly = Assert.Single(new EncounterTimelineLoader().FindCandidates(dir.Path, 777, "bard"));
        Assert.Equal("uwu", encounterOnly.Name);
        Assert.Equal("bard", encounterOnly.AcrId);
        Assert.Empty(new EncounterTimelineLoader().FindCandidates(dir.Path, 999, "bard"));

        // 放上 jobs/ultimate/bard/uwu.job.json（jobAxis 未写 territoryId，通配匹配；加载时按 encounterId 解析副本轴）。
        WriteJobPackage(
            dir.Path,
            "jobs/ultimate/bard",
            "uwu.job.json",
            "bard",
            "uwu",
            uwuHash,
            """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class UwuScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.AllowBurstWindow("p1", 1000, 15000);
                    plan.OnMechanic("rw-1").UseCommand("cmd");
                }
            }
            """);

        var jobCandidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 777, "bard");
        var jobCandidate = Assert.Single(jobCandidates);
        Assert.Equal("uwu", jobCandidate.Name);

        var loaded = LoadFrom(dir.Path, jobCandidate.FilePath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        Assert.NotNull(loaded.Publication?.Schedule);
        Assert.Single(loaded.Publication!.Schedule!.BurstWindows);
    }

    [Fact]
    public void CandidateNameIsIrrelevantAsLongAsAcrIdMatches()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        WriteJobPackage(dir.Path, "jobs/default/bard", "anything-at-all.job.json", "bard", "m2s", hash, DefaultScript);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard");

        Assert.Single(candidates);
    }

    [Fact]
    public void IgnoresTimelinesDeclaringAnotherAcr()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        WriteJobPackage(dir.Path, "jobs/default/bard", "other.job.json", "some.other.acr", "m2s", hash, DefaultScript);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard");

        Assert.DoesNotContain(candidates, static c => c.AcrId == "some.other.acr" || c.Name == "other.job");
    }

    [Fact]
    public void ReturnsEveryCandidateForTheSameScenarioAndAcr()
    {
        using var dir = new TemporaryDirectory();
        // 同一场景/职业可有多份候选：来自不同 encounterId 的 jobAxis（同 encounterId+acrId 只允许唯一轴）。
        var hashA = WriteEncounter(dir.Path, "default", "m2s-a");
        WriteJobPackage(dir.Path, "jobs/1122/bard", "b.job.json", "bard", "m2s-a", hashA, DefaultScript);
        var hashB = WriteEncounter(dir.Path, "default", "m2s-b");
        WriteJobPackage(dir.Path, "jobs/1122/bard", "a.job.json", "bard", "m2s-b", hashB, DefaultScript);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard");

        Assert.Equal(["a", "b"], candidates.Select(candidate => candidate.Name));
    }

    [Fact]
    public void ReturnsNoCandidateWhenNothingExists()
    {
        using var dir = new TemporaryDirectory();
        Assert.Empty(new EncounterTimelineLoader().FindCandidates(dir.Path, 9999, "bard"));
    }

    [Fact]
    public void LoadsACandidateJobPackageAndCompilesPlan()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        WriteJobPackage(dir.Path, "jobs/default/bard", "bard.job.json", "bard", "m2s", hash, DefaultScript);
        var candidate = Assert.Single(new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard"));

        var result = LoadFrom(dir.Path, candidate.FilePath);

        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, result.Outcome);
        Assert.NotNull(result.Publication);
        Assert.NotNull(result.Publication!.JobPlan);
        Assert.NotNull(result.CompiledScript);
        result.CompiledScript!.Dispose();
    }

    [Fact]
    public void RejectsInvalidJson()
    {
        using var dir = new TemporaryDirectory();
        var jobDir = Path.Combine(PackRoot(dir.Path), "timeline", "jobs", "default", "bard");
        Directory.CreateDirectory(jobDir);
        var path = Path.Combine(jobDir, "bard.job.json");
        File.WriteAllText(path, "{ invalid json }");

        var result = LoadFrom(dir.Path, path);

        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, result.Outcome);
    }

    [Theory]
    [InlineData("plan.OnPhaseEnter(\"*\").ApplyMutation(\"undeclared.mutation\");", "undeclared mutation")]
    [InlineData("plan.OnPhaseEnter(\"*\").UseHotkey(\"hotkey.unknown\");", "undeclared hotkey")]
    [InlineData("plan.OnPhaseEnter(\"*\").UseCommand(\"undeclared.cmd\");", "undeclared command")]
    [InlineData("plan.OnPhaseEnter(\"*\").UseCommand(\"cmd\").Confirm(\"no.such.action\", phaseBound: false);", "undeclared action")]
    [InlineData("plan.OnPhaseEnter(\"*\").Run(UseMissingFact);", "undeclared rotation fact")]
    [InlineData("plan.OnPhaseEnter(\"*\").Run(CallMissingHelper);", "undeclared command")]
    public void RejectsDirectAndTransitiveUndeclaredReferencesAtLoadTime(string configureLine, string expectedDiagnostic)
    {
        var script = $$"""
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class BadRefScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    {{configureLine}}
                }

                private static void UseMissingFact(in CombatFrame frame, ITimelineJobContext ctx)
                    => _ = ctx.TryGetFact("no.such.fact", out _);

                private static void CallMissingHelper(in CombatFrame frame, ITimelineJobContext ctx)
                    => HelperInvoke(ctx);

                private static void HelperInvoke(ITimelineJobContext ctx)
                    => ctx.InvokeCommand("helper.undeclared");
            }
            """;

        var result = LoadJobScript(script);

        Assert.Equal(EncounterTimelineLoadOutcome.InvalidReference, result.Outcome);
        Assert.Contains(expectedDiagnostic, result.Diagnostic, StringComparison.Ordinal);
        Assert.Null(result.CompiledScript);
    }

    [Fact]
    public void RejectsInvalidCommandSpecArgumentsAtLoadTime()
    {
        var specs = new Dictionary<string, CommandSpec>(StringComparer.Ordinal)
        {
            ["strict"] = new CommandSpec("Strict", Parameters:
            [
                new CommandParameterSpec("mode", TimelineValueKind.Utf8String, Required: true, AllowedValues: ["fast", "safe"]),
            ]),
        };

        const string badDirectArgScript = """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class BadDirectArgScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseEnter("*").UseCommand("strict", "mode", TimelineValue.FromUtf8String("greedy"));
                }
            }
            """;

        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        var jobPath = WriteJobPackage(dir.Path, "jobs/default/bard", "bad-spec.job.json", "bard", "m2s", hash, badDirectArgScript);
        var result = new EncounterTimelineLoader().Load(
            jobPath,
            PackageSessionKey.Create("bard"),
            MutKeys,
            new HashSet<string>(["strict"], StringComparer.Ordinal),
            HkKeys,
            ActionKeys,
            FactNames,
            specs);

        Assert.Equal(EncounterTimelineLoadOutcome.InvalidReference, result.Outcome);
        Assert.Contains("AllowedValues", result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void AcceptsDeclaredReferencesAcrossWatchAndHandlerHelpers()
    {
        const string script = """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class ValidAllRefsScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseEnter("*").ApplyMutation("burst.on");
                    plan.OnPhaseEnter("*").UseHotkey("hotkey.opener");
                    plan.OnPhaseEnter("*").UseCommand("cmd").Confirm("heavy-shot", phaseBound: false);
                    plan.OnPhaseFrame("*").Run(CheckFact);
                }

                private static void CheckFact(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    if (ctx.TryGetFact("burst.ready", out var val) && val.Bool)
                        ctx.InvokeCommand("cmd");
                }
            }
            """;

        var result = LoadJobScript(script);

        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, result.Outcome);
        result.CompiledScript?.Dispose();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RejectsLegacySchemaVersions(int version)
    {
        using var dir = new TemporaryDirectory();
        var jobDir = Path.Combine(PackRoot(dir.Path), "timeline", "jobs", "default", "bard");
        Directory.CreateDirectory(jobDir);
        var jobPath = Path.Combine(jobDir, "legacy.job.json");
        File.WriteAllText(jobPath, $$"""{"schemaVersion":{{version}},"kind":"job","acrId":"bard","encounterId":"m2s","encounterHash":"0123456789abcdef","scripts":["scripts/S.cs"]}""");

        var result = LoadFrom(dir.Path, jobPath);

        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, result.Outcome);
        Assert.Contains("schemaVersion", result.Diagnostic);
    }

    [Fact]
    public void LegacyLooseTimelineFilesAreNotScannedAsCandidates()
    {
        using var dir = new TemporaryDirectory();
        // 旧 Timelines/ 布局残留（含看似可解析的 job 文件）不再是候选来源；只有包内 jobAxis 条目会被发现。
        var jobDir = Path.Combine(dir.Path, "Timelines", "jobs", "default", "bard");
        Directory.CreateDirectory(jobDir);
        File.WriteAllText(Path.Combine(jobDir, "bard.job.json"), "{\"schemaVersion\":\"4\",\"acrId\":\"bard\"}");
        Assert.Empty(new EncounterTimelineLoader().FindCandidates(dir.Path, 1, "bard"));
    }

    [Fact]
    public void LoadsTheResponseAxisBesideTheEncounterSchedule()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        var encPath = Path.Combine(PackRoot(dir.Path), "timeline", "encounters", "default", "m2s.encounter.json");
        var respDir = Path.Combine(PackRoot(dir.Path), "timeline", "encounters", "default", "responses");
        Directory.CreateDirectory(respDir);
        File.WriteAllText(
            Path.Combine(respDir, "m2s.encounter.json"),
            $$"""{"schemaVersion":1,"fightId":"synthetic","scheduleHash":"{{hash}}","lengthMs":60000,"burstWindows":[{"startMs":100,"endMs":900}]}""");

        var result = LoadFrom(dir.Path, encPath);

        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, result.Outcome);
        var schedule = Assert.IsType<TimelineSchedule>(result.Publication?.Schedule);
        Assert.Single(schedule.BurstWindows);
        Assert.Equal(100, schedule.BurstWindows[0].StartMs);
        Assert.NotNull(schedule.ResponsePayload);
        Assert.Equal(hash, schedule.ResponsePayload.ScheduleHash);
    }

    [Fact]
    public void RejectsAResponseAxisSolvedForAnotherSchedule()
    {
        using var dir = new TemporaryDirectory();
        _ = WriteEncounter(dir.Path, "default", "m2s");
        var encPath = Path.Combine(PackRoot(dir.Path), "timeline", "encounters", "default", "m2s.encounter.json");
        var respDir = Path.Combine(PackRoot(dir.Path), "timeline", "encounters", "default", "responses");
        Directory.CreateDirectory(respDir);
        File.WriteAllText(
            Path.Combine(respDir, "m2s.encounter.json"),
            """{"schemaVersion":1,"fightId":"synthetic","scheduleHash":"0000000000000000","lengthMs":60000,"burstWindows":[]}""");

        var result = LoadFrom(dir.Path, encPath);

        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, result.Outcome);
        Assert.Contains("was solved for schedule", result.Diagnostic);
    }

    [Fact]
    public void JobPhaseBoundRequiresCompanionEncounterPhaseGraph()
    {
        using var dir = new TemporaryDirectory();
        var encDir = Path.Combine(PackRoot(dir.Path), "timeline", "encounters", "default");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, "phase-bound.encounter.json");

        const string boundScript = """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class PhaseBoundScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseEnter("*").UseCommand("cmd").Confirm("heavy-shot", 4000, phaseBound: true);
                }
            }
            """;

        const string noGraphEnc = """{"schemaVersion":4,"kind":"encounter","id":"phase-bound","schedule":{"lengthMs":60000,"segments":[]}}""";
        File.WriteAllText(encPath, noGraphEnc);
        RegisterEncounter(dir.Path, "default", "phase-bound", noGraphEnc);
        using var noGraphDoc = JsonDocument.Parse(noGraphEnc);
        var noGraphHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(noGraphDoc.RootElement.GetProperty("schedule"), encPath));

        var jobPath = WriteJobPackage(dir.Path, "jobs/1228/bard", "phase-bound.job.json", "bard", "phase-bound", noGraphHash, boundScript);
        var rejected = LoadFrom(dir.Path, jobPath);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, rejected.Outcome);
        Assert.Contains("TLPL014", rejected.Diagnostic);

        // 补上 phaseGraph 后重新绑定 hash 即可加载。
        const string withGraphEnc = """{"schemaVersion":4,"kind":"encounter","id":"phase-bound","schedule":{"lengthMs":60000,"segments":[],"phaseGraph":{"initialPhaseId":"p1","phases":[{"id":"p1"}]}}}""";
        File.WriteAllText(encPath, withGraphEnc);
        RegisterEncounter(dir.Path, "default", "phase-bound", withGraphEnc);
        using var withGraphDoc = JsonDocument.Parse(withGraphEnc);
        var withGraphHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(withGraphDoc.RootElement.GetProperty("schedule"), encPath));

        WriteJobPackage(dir.Path, "jobs/1228/bard", "phase-bound.job.json", "bard", "phase-bound", withGraphHash, boundScript);
        var loaded = LoadFrom(dir.Path, jobPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        loaded.CompiledScript?.Dispose();
    }

    [Fact]
    public void LoadsDualFileEncounterAndJobTimelinesAndRejectsEncounterHashMismatch()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s", withPhaseGraph: true);
        var jobPath = WriteJobPackage(
            dir.Path,
            "jobs/1228/bard",
            "m2s.job.json",
            "bard",
            "m2s",
            hash,
            """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class DualScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.AllowBurstWindow("p1", 2000, 22000);
                    plan.OnMechanic("rw-1", leadMs: 3000).UseCommand("cmd");
                }
            }
            """);

        var candidate = Assert.Single(new EncounterTimelineLoader().FindCandidates(dir.Path, 1228, "bard"));
        Assert.Equal(jobPath, candidate.FilePath);

        var loaded = LoadFrom(dir.Path, candidate.FilePath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        Assert.NotNull(loaded.Publication?.Schedule);
        Assert.Single(loaded.Publication!.Schedule!.BurstWindows);
        loaded.CompiledScript?.Dispose();

        // 篡改 encounterHash 后必须拒绝加载。
        WriteJobPackage(dir.Path, "jobs/1228/bard", "m2s.job.json", "bard", "m2s", "deadbeef00000000", DefaultScript);
        var mismatched = LoadFrom(dir.Path, jobPath);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, mismatched.Outcome);
        Assert.Contains("Encounter hash mismatch", mismatched.Diagnostic);
    }

    [Fact]
    public void RejectsConfirmOnFrameworkFaceAwayCommand()
    {
        const string script = """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class FaceAwayConfirmScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseEnter("*")
                        .UseCommand(
                            FrameworkHostCommands.FaceAway,
                            FrameworkHostCommands.FaceAwayDurationArgument,
                            TimelineValue.FromDurationMs(3000))
                        .Confirm("heavy-shot", phaseBound: false);
                }
            }
            """;

        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        var jobPath = WriteJobPackage(dir.Path, "jobs/default/bard", "face-away.job.json", "bard", "m2s", hash, script);
        var specs = new Dictionary<string, CommandSpec>(StringComparer.Ordinal)
        {
            [FrameworkHostCommands.FaceAway] = FrameworkHostCommands.TryGetSpec(FrameworkHostCommands.FaceAway)!,
        };
        var result = new EncounterTimelineLoader().Load(
            jobPath,
            PackageSessionKey.Create("bard"),
            MutKeys,
            new HashSet<string>([FrameworkHostCommands.FaceAway], StringComparer.Ordinal),
            HkKeys,
            ActionKeys,
            FactNames,
            specs);

        Assert.Equal(EncounterTimelineLoadOutcome.InvalidReference, result.Outcome);
        Assert.Contains("cannot use Confirm", result.Diagnostic, StringComparison.Ordinal);
        Assert.Null(result.CompiledScript);
    }

    [Fact]
    public void PackLocatorCachesUnchangedManifestAndInvalidatesOnChangeAndExplicitInvalidate()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        var jobPath = WriteJobPackage(dir.Path, "jobs/1122/bard", "bard.job.json", "bard", "m2s", hash, DefaultScript);

        Assert.True(ContentPackLocator.TryCreate(dir.Path, out var first));
        Assert.True(ContentPackLocator.TryCreate(dir.Path, out var second));
        Assert.Same(first, second);

        var loader = new EncounterTimelineLoader();
        var candidates = loader.FindCandidates(dir.Path, 1122, "bard");
        Assert.Single(candidates);
        var loaded = loader.Load(jobPath, PackageSessionKey.Create("bard"), MutKeys, CmdNames, HkKeys, ActionKeys, FactNames);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        loaded.CompiledScript?.Dispose();
        Assert.True(ContentPackLocator.TryCreate(dir.Path, out var afterLoad));
        Assert.Same(first, afterLoad);

        // 修改 pack.json 内容与时间戳后缓存必须立即失效并重新校验。
        var packPath = Path.Combine(PackRoot(dir.Path), "pack.json");
        var content = File.ReadAllText(packPath) + " \n";
        File.WriteAllText(packPath, content);
        File.SetLastWriteTimeUtc(packPath, File.GetLastWriteTimeUtc(packPath).AddSeconds(2));
        Assert.True(ContentPackLocator.TryCreate(dir.Path, out var afterEdit));
        Assert.NotSame(first, afterEdit);

        // 显式 InvalidateCache() 后即使文件未变更也必须重新校验。
        ContentPackLocator.InvalidateCache();
        Assert.True(ContentPackLocator.TryCreate(dir.Path, out var afterInvalidate));
        Assert.NotSame(afterEdit, afterInvalidate);
    }

    [Fact]
    public void CorruptedPackSurfacesLoadIssuesInLoaderDiagnostics()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        var jobPath = WriteJobPackage(dir.Path, "jobs/1122/bard", "bard.job.json", "bard", "m2s", hash, DefaultScript);

        var packPath = Path.Combine(PackRoot(dir.Path), "pack.json");
        File.WriteAllText(packPath, "{ not valid json");
        File.SetLastWriteTimeUtc(packPath, File.GetLastWriteTimeUtc(packPath).AddSeconds(2));

        var loader = new EncounterTimelineLoader();
        Assert.Empty(loader.FindCandidates(dir.Path, 1122, "bard"));
        Assert.False(string.IsNullOrWhiteSpace(loader.LastPackLoadDiagnostic));
        Assert.Contains("issue(s):", loader.LastPackLoadDiagnostic, StringComparison.Ordinal);

        var loaded = loader.Load(jobPath, PackageSessionKey.Create("bard"), MutKeys, CmdNames, HkKeys, ActionKeys, FactNames);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, loaded.Outcome);
        Assert.Contains("failed validation", loaded.Diagnostic, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("issue(s):", loaded.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void DsrEncounterResolvesCanonicalDutyKeyForCompanionForecast()
    {
        using var dir = new TemporaryDirectory();
        const string dsrEncounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "dsr",
              "territoryId": 968,
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "events": [ { "id": "rw-1", "offsetMs": 10000, "kind": "Raidwide" } ] }
                  ]
                }
              }
            }
            """;

        var encDir = Path.Combine(PackRoot(dir.Path), "timeline", "encounters", "ultimate");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, "dsr.encounter.json");
        File.WriteAllText(encPath, dsrEncounterJson);

        using var encDoc = JsonDocument.Parse(dsrEncounterJson);
        var dsrHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        // 模拟官方 pack.json：encounterId/variant 为 dsr，但规范 dutyKey 为 dsw2。
        UpsertEntries(dir.Path, "dsr", acrId: null,
        [
            ContentPackTestFixtures.Entry("dsw2", ContentPackRoles.EncounterAxis, "dsr", "bundle", "timeline/encounters/ultimate/dsr.encounter.json", ContentPackPathPolicy.Sha256File(encPath), e =>
            {
                e["encounterId"] = "dsr";
                e["territoryId"] = 968u;
                e["cfcId"] = 788u;
            }),
        ]);

        var forecastPath = Path.Combine(encDir, "dsr.forecast.json");
        File.WriteAllText(forecastPath, $$"""
            {
              "schemaVersion": 1,
              "dutyKey": "dsw2",
              "encounterId": "dsr",
              "encounterHash": "{{dsrHash}}",
              "coverage": [ { "phaseId": "p1", "kind": "move", "slots": ["D4"], "startMs": 0, "endMs": 60000 } ],
              "windows": [ { "id": "w1", "phaseId": "p1", "kind": "move", "slots": ["D4"], "startMs": 8000, "endMs": 12000, "deadlineMs": 11000, "distanceYalms": 6, "continuous": false } ]
            }
            """);

        // 1) 独立加载 encounter-only（dsr.encounter.json）应绑定 dutyKey=dsw2 的伴随 forecast。
        var encLoaded = LoadFrom(dir.Path, encPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, encLoaded.Outcome);
        Assert.Null(encLoaded.Publication?.ForecastIsolationReason);
        Assert.NotNull(encLoaded.Publication?.ForecastAnnotation);
        Assert.Equal("dsw2", encLoaded.Publication!.ForecastAnnotation!.DutyKey);

        // 2) 加载引用 encounterId=dsr 的 job 时间轴也应解析到 dutyKey=dsw2。
        var jobPath = WriteJobPackage(dir.Path, "jobs/ultimate/bard", "dsr.job.json", "bard", "dsr", dsrHash, DefaultScript);
        var jobLoaded = LoadFrom(dir.Path, jobPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, jobLoaded.Outcome);
        Assert.Null(jobLoaded.Publication?.ForecastIsolationReason);
        Assert.NotNull(jobLoaded.Publication?.ForecastAnnotation);
        Assert.Equal("dsw2", jobLoaded.Publication!.ForecastAnnotation!.DutyKey);
        jobLoaded.CompiledScript?.Dispose();
    }

    private static EncounterTimelineLoadResult LoadJobScript(string scriptSource)
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        var jobPath = WriteJobPackage(dir.Path, "jobs/default/bard", "test.job.json", "bard", "m2s", hash, scriptSource);
        return LoadFrom(dir.Path, jobPath);
    }

    private static EncounterTimelineLoadResult LoadFrom(string root, string filePath) =>
        new EncounterTimelineLoader().Load(filePath, PackageSessionKey.Create("bard"), MutKeys, CmdNames, HkKeys, ActionKeys, FactNames);

    private static string WriteEncounter(string root, string zone, string id, bool withPhaseGraph = false)
    {
        var encDir = Path.Combine(PackRoot(root), "timeline", "encounters", zone);
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, id + ".encounter.json");
        var json = withPhaseGraph
            ? $$"""
                {
                  "schemaVersion": 4,
                  "kind": "encounter",
                  "id": "{{id}}",
                  "schedule": {
                    "lengthMs": 120000,
                    "phaseGraph": {
                      "initialPhaseId": "p1",
                      "phases": [
                        {
                          "id": "p1",
                          "events": [
                            { "id": "rw-1", "offsetMs": 15000, "kind": "Raidwide", "severity": "High" }
                          ]
                        }
                      ]
                    }
                  }
                }
                """
            : $$$"""{"schemaVersion":4,"kind":"encounter","id":"{{{id}}}","schedule":{"lengthMs":60000,"segments":[]}}""";

        File.WriteAllText(encPath, json);
        RegisterEncounter(root, zone, id, json);
        using var doc = JsonDocument.Parse(json);
        return TimelineScheduleHash.Of(TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encPath));
    }

    /// <summary>把已写入的副本轴注册到临时官方包的 <c>encounterAxis</c> 条目（territoryId/cfcId 由 JSON 或场景目录推导）。</summary>
    private static void RegisterEncounter(string root, string zone, string id, string json)
    {
        var encRelative = $"timeline/encounters/{zone}/{id}.encounter.json";
        var encPath = Path.Combine(PackRoot(root), encRelative.Replace('/', Path.DirectorySeparatorChar));
        var territoryId = ParseNumericDirectory(zone) ?? ReadJsonUInt(json, "territoryId") ?? 1u;
        var cfcId = ReadJsonUInt(json, "contentId") ?? 1u;
        UpsertEntries(root, id, acrId: null,
        [
            ContentPackTestFixtures.Entry(id, ContentPackRoles.EncounterAxis, id, "bundle", encRelative, ContentPackPathPolicy.Sha256File(encPath), e =>
            {
                e["encounterId"] = id;
                e["territoryId"] = territoryId;
                e["cfcId"] = cfcId;
            }),
        ]);
    }

    private static string WriteJobPackage(
        string root,
        string relativeJobDir,
        string fileName,
        string acrId,
        string encounterId,
        string encounterHash,
        string scriptSource)
    {
        var jobRelativeDir = relativeJobDir.Replace('\\', '/').Trim('/');
        var jobDir = Path.Combine(PackRoot(root), "timeline", jobRelativeDir.Replace('/', Path.DirectorySeparatorChar));
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        var scriptFile = Path.GetFileNameWithoutExtension(fileName) + ".cs";
        var scriptPath = Path.Combine(scriptsDir, scriptFile);
        File.WriteAllText(scriptPath, scriptSource);

        var jobPath = Path.Combine(jobDir, fileName);
        File.WriteAllText(jobPath, $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "{{acrId}}",
              "encounterId": "{{encounterId}}",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/{{scriptFile}}" ]
            }
            """);

        // 注册 jobAxis 与其闭合的 jobScript 条目（bundle 相对路径）；territoryId 由场景目录（如 1122）推导，非数字场景通配。
        var jobRelative = $"timeline/{jobRelativeDir}/{fileName}";
        var scriptRelative = $"timeline/{jobRelativeDir}/scripts/{scriptFile}";
        var zone = jobRelativeDir.Split('/') is [_, var zoneDir, ..] ? zoneDir : string.Empty;
        var scriptStem = Path.GetFileNameWithoutExtension(scriptFile);
        UpsertEntries(root, encounterId, acrId,
        [
            ContentPackTestFixtures.Entry(encounterId, ContentPackRoles.JobAxis, acrId, "bundle", jobRelative, ContentPackPathPolicy.Sha256File(jobPath), e =>
            {
                e["encounterId"] = encounterId;
                e["acrId"] = acrId;
                e["encounterHash"] = encounterHash;
                e["scripts"] = new JsonArray(scriptRelative);
                if (ParseNumericDirectory(zone) is { } territoryId)
                    e["territoryId"] = territoryId;
            }),
            ContentPackTestFixtures.Entry(encounterId, ContentPackRoles.JobScript, $"{acrId}/{scriptStem}", "bundle", scriptRelative, ContentPackPathPolicy.Sha256File(scriptPath), e =>
            {
                e["encounterId"] = encounterId;
                e["acrId"] = acrId;
            }),
        ]);
        return jobPath;
    }

    private static string PackRoot(string root) => Path.Combine(root, "Packs", "_official");

    private static void UpsertEntries(string root, string encounterId, string? acrId, IEnumerable<JsonObject> entries)
    {
        var packRoot = PackRoot(root);
        Directory.CreateDirectory(packRoot);
        var packPath = Path.Combine(packRoot, "pack.json");
        var document = File.Exists(packPath)
            ? JsonNode.Parse(File.ReadAllText(packPath))!.AsObject()
            : ContentPackTestFixtures.PackDocument("_official", "official", null, []);
        var array = document["entries"]!.AsArray();
        for (var i = array.Count - 1; i >= 0; i--)
        {
            var entry = array[i]!.AsObject();
            var role = entry["role"]?.GetValue<string>();
            var entryEncounter = entry["encounterId"]?.GetValue<string>();
            var entryAcr = entry["acrId"]?.GetValue<string>();
            var remove = acrId is null
                ? role == ContentPackRoles.EncounterAxis && string.Equals(entryEncounter, encounterId, StringComparison.OrdinalIgnoreCase)
                : string.Equals(entryEncounter, encounterId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(entryAcr, acrId, StringComparison.OrdinalIgnoreCase)
                    && role is ContentPackRoles.JobAxis or ContentPackRoles.JobScript;
            if (remove)
                array.RemoveAt(i);
        }

        foreach (var entry in entries)
            array.Add(entry);
        ContentPackTestFixtures.WritePackFile(packRoot, document);
    }

    private static uint? ParseNumericDirectory(string value)
        => uint.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;

    private static uint? ReadJsonUInt(string json, string propertyName)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(propertyName, out var element)
                && element.ValueKind == JsonValueKind.Number
                && element.TryGetUInt32(out var value)
                ? value
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly IReadOnlySet<string> MutKeys = new HashSet<string>(["burst.on", "songs.on"], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> CmdNames = new HashSet<string>(["cmd"], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> HkKeys = new HashSet<string>(["hotkey.opener"], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> ActionKeys = new HashSet<string>(["heavy-shot"], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> FactNames = new HashSet<string>(["burst.ready"], StringComparer.Ordinal);
}
