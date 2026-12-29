using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.ContentPacks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Pack v2 时间轴文件挑选与加载测试：只从官方内容包 <c>Packs/_official/duties/&lt;dutyKey&gt;/timeline/</c>
/// 的 <c>jobAxis</c> 条目按 <c>acrId</c>/<c>territoryId</c> 过滤候选（<c>Name</c> 为文件 stem），
/// 校验双文件关联哈希、响应窗口贴回、伴随 <c>forecast.json</c>、<c>phaseBound</c> 阶段图约束，
/// 以及直连/传递副作用白名单引用拒绝。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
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
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        WriteJobPackage(dir.Path, "m2s", "bard", "m2s.job.json", "m2s", hash, DefaultScript, territoryId: 1122u);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard");

        var candidate = Assert.Single(candidates);
        Assert.Equal("m2s", candidate.Name);
        Assert.Equal(TimelineRepositoryLayout.BaselineRepositoryId, candidate.RepositoryId);
        Assert.Contains("m2s", candidate.FilePath, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(new EncounterTimelineLoader().FindCandidates(dir.Path, 9999, "bard"));
    }

    [Fact]
    public void FallsBackToDefaultWhenTerritoryFolderMissing()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1u);
        WriteJobPackage(dir.Path, "m2s", "bard", "bard.job.json", "m2s", hash, DefaultScript, territoryId: null);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 9999, "bard");

        var candidate = Assert.Single(candidates);
        Assert.Equal("bard", candidate.Name);
        Assert.Contains("bard.job.json", candidate.FilePath, StringComparison.OrdinalIgnoreCase);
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
        var encRel = "duties/uwu/timeline/encounter.json";
        var encDir = Path.Combine(PackRoot(dir.Path), "duties", "uwu", "timeline");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, "encounter.json");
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

        // 放上 duties/uwu/timeline/jobs/bard/uwu.job.json（jobAxis 未写 territoryId，通配匹配；加载时按 encounterId 解析副本轴）。
        WriteJobPackage(
            dir.Path,
            "uwu",
            "bard",
            "uwu.job.json",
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
            """,
            territoryId: null);

        var jobCandidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 777, "bard");
        var jobCandidate = Assert.Single(jobCandidates);
        Assert.Equal("uwu", jobCandidate.Name);

        var loaded = LoadFrom(dir.Path, jobCandidate.FilePath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        Assert.NotNull(loaded.Publication?.Schedule);
        Assert.Single(loaded.Publication!.Schedule!.BurstWindows);
        loaded.CompiledScript?.Dispose();
    }

    [Fact]
    public void CandidateNameIsIrrelevantAsLongAsAcrIdMatches()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1u);
        WriteJobPackage(dir.Path, "m2s", "bard", "anything-at-all.job.json", "m2s", hash, DefaultScript, territoryId: null);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard");

        Assert.Single(candidates);
    }

    [Fact]
    public void IgnoresTimelinesDeclaringAnotherAcr()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1u);
        WriteJobPackage(dir.Path, "m2s", "some.other.acr", "other.job.json", "m2s", hash, DefaultScript, territoryId: null);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard");

        Assert.DoesNotContain(candidates, static c => c.AcrId == "some.other.acr" || c.Name == "other.job");
    }

    [Fact]
    public void ReturnsEveryCandidateForTheSameScenarioAndAcr()
    {
        using var dir = new TemporaryDirectory();
        // 同一场景/职业可有多份候选：来自不同 dutyKey/encounterId 的 jobAxis（同 encounterId+acrId 只允许唯一轴）。
        var hashA = WriteEncounter(dir.Path, "m2sa", territoryId: 1122u);
        WriteJobPackage(dir.Path, "m2sa", "bard", "b.job.json", "m2sa", hashA, DefaultScript, territoryId: 1122u);
        var hashB = WriteEncounter(dir.Path, "m2sb", territoryId: 1122u);
        WriteJobPackage(dir.Path, "m2sb", "bard", "a.job.json", "m2sb", hashB, DefaultScript, territoryId: 1122u);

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
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        WriteJobPackage(dir.Path, "m2s", "bard", "bard.job.json", "m2s", hash, DefaultScript, territoryId: 1122u);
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
        var jobDir = Path.Combine(PackRoot(dir.Path), "duties", "m2s", "timeline", "jobs", "bard");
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
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        var jobPath = WriteJobPackage(dir.Path, "m2s", "bard", "bad-spec.job.json", "m2s", hash, badDirectArgScript, territoryId: 1122u);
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
        var jobDir = Path.Combine(PackRoot(dir.Path), "duties", "m2s", "timeline", "jobs", "bard");
        Directory.CreateDirectory(jobDir);
        var jobPath = Path.Combine(jobDir, "legacy.job.json");
        File.WriteAllText(jobPath, $$"""{"schemaVersion":{{version}},"kind":"job","acrId":"bard","encounterId":"m2s","encounterHash":"0123456789abcdef","scripts":["S.cs"]}""");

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
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        var encPath = Path.Combine(PackRoot(dir.Path), "duties", "m2s", "timeline", "encounter.json");
        var respDir = Path.Combine(PackRoot(dir.Path), "duties", "m2s", "timeline", "responses");
        Directory.CreateDirectory(respDir);
        File.WriteAllText(
            Path.Combine(respDir, "encounter.json"),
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
        _ = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        var encPath = Path.Combine(PackRoot(dir.Path), "duties", "m2s", "timeline", "encounter.json");
        var respDir = Path.Combine(PackRoot(dir.Path), "duties", "m2s", "timeline", "responses");
        Directory.CreateDirectory(respDir);
        File.WriteAllText(
            Path.Combine(respDir, "encounter.json"),
            """{"schemaVersion":1,"fightId":"synthetic","scheduleHash":"0000000000000000","lengthMs":60000,"burstWindows":[]}""");

        var result = LoadFrom(dir.Path, encPath);

        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, result.Outcome);
        Assert.Contains("was solved for schedule", result.Diagnostic);
    }

    [Fact]
    public void JobPhaseBoundRequiresCompanionEncounterPhaseGraph()
    {
        using var dir = new TemporaryDirectory();
        var encDir = Path.Combine(PackRoot(dir.Path), "duties", "phase-bound", "timeline");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, "encounter.json");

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
        RegisterEncounter(dir.Path, "phase-bound", "phase-bound", noGraphEnc, territoryId: 1228u);
        using var noGraphDoc = JsonDocument.Parse(noGraphEnc);
        var noGraphHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(noGraphDoc.RootElement.GetProperty("schedule"), encPath));

        var jobPath = WriteJobPackage(dir.Path, "phase-bound", "bard", "phase-bound.job.json", "phase-bound", noGraphHash, boundScript, territoryId: 1228u);
        var rejected = LoadFrom(dir.Path, jobPath);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, rejected.Outcome);
        Assert.Contains("TLPL014", rejected.Diagnostic);

        // 补上 phaseGraph 后重新绑定 hash 即可加载。
        const string withGraphEnc = """{"schemaVersion":4,"kind":"encounter","id":"phase-bound","schedule":{"lengthMs":60000,"segments":[],"phaseGraph":{"initialPhaseId":"p1","phases":[{"id":"p1"}]}}}""";
        File.WriteAllText(encPath, withGraphEnc);
        RegisterEncounter(dir.Path, "phase-bound", "phase-bound", withGraphEnc, territoryId: 1228u);
        using var withGraphDoc = JsonDocument.Parse(withGraphEnc);
        var withGraphHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(withGraphDoc.RootElement.GetProperty("schedule"), encPath));

        WriteJobPackage(dir.Path, "phase-bound", "bard", "phase-bound.job.json", "phase-bound", withGraphHash, boundScript, territoryId: 1228u);
        var loaded = LoadFrom(dir.Path, jobPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        loaded.CompiledScript?.Dispose();
    }

    [Fact]
    public void LoadsDualFileEncounterAndJobTimelinesAndRejectsEncounterHashMismatch()
    {
        using var dir = new TemporaryDirectory();
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1228u, withPhaseGraph: true);
        var jobPath = WriteJobPackage(
            dir.Path,
            "m2s",
            "bard",
            "m2s.job.json",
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
            """,
            territoryId: 1228u);

        var candidate = Assert.Single(new EncounterTimelineLoader().FindCandidates(dir.Path, 1228, "bard"));
        Assert.Equal(jobPath, candidate.FilePath);

        var loaded = LoadFrom(dir.Path, candidate.FilePath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        Assert.NotNull(loaded.Publication?.Schedule);
        Assert.Single(loaded.Publication!.Schedule!.BurstWindows);
        loaded.CompiledScript?.Dispose();

        // 篡改 encounterHash 后必须拒绝加载。
        WriteJobPackage(dir.Path, "m2s", "bard", "m2s.job.json", "m2s", "deadbeef00000000", DefaultScript, territoryId: 1228u);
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
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        var jobPath = WriteJobPackage(dir.Path, "m2s", "bard", "face-away.job.json", "m2s", hash, script, territoryId: 1122u);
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
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        var jobPath = WriteJobPackage(dir.Path, "m2s", "bard", "bard.job.json", "m2s", hash, DefaultScript, territoryId: 1122u);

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
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        var jobPath = WriteJobPackage(dir.Path, "m2s", "bard", "bard.job.json", "m2s", hash, DefaultScript, territoryId: 1122u);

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
    public void Dsw2EncounterResolvesCanonicalDutyKeyForCompanionForecast()
    {
        using var dir = new TemporaryDirectory();
        const string dsw2EncounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "dsw2",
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

        var encDir = Path.Combine(PackRoot(dir.Path), "duties", "dsw2", "timeline");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, "encounter.json");
        File.WriteAllText(encPath, dsw2EncounterJson);

        using var encDoc = JsonDocument.Parse(dsw2EncounterJson);
        var dsw2Hash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        // Pack v2 统一规范化：encounterId/dutyKey 均为 dsw2，伴随 forecast.json 位于同目录。
        var forecastPath = Path.Combine(encDir, "forecast.json");
        File.WriteAllText(forecastPath, $$"""
            {
              "schemaVersion": 1,
              "dutyKey": "dsw2",
              "encounterId": "dsw2",
              "encounterHash": "{{dsw2Hash}}",
              "coverage": [ { "phaseId": "p1", "kind": "move", "slots": ["D4"], "startMs": 0, "endMs": 60000 } ],
              "windows": [ { "id": "w1", "phaseId": "p1", "kind": "move", "slots": ["D4"], "startMs": 8000, "endMs": 12000, "deadlineMs": 11000, "distanceYalms": 6, "continuous": false } ]
            }
            """);

        UpsertEntries(dir.Path, "dsw2", acrId: null,
        [
            ContentPackTestFixtures.Entry("dsw2", ContentPackRoles.EncounterAxis, "dsw2", "bundle", "duties/dsw2/timeline/encounter.json", ContentPackPathPolicy.Sha256File(encPath), e =>
            {
                e["encounterId"] = "dsw2";
                e["territoryId"] = 968u;
                e["cfcId"] = 788u;
            }),
            ContentPackTestFixtures.Entry("dsw2", ContentPackRoles.Forecast, "dsw2", "bundle", "duties/dsw2/timeline/forecast.json", ContentPackPathPolicy.Sha256File(forecastPath), e =>
            {
                e["encounterId"] = "dsw2";
                e["encounterHash"] = dsw2Hash;
            }),
        ]);

        // 1) 独立加载 encounter-only（duties/dsw2/timeline/encounter.json）应绑定 dutyKey=dsw2 的伴随 forecast.json。
        var encLoaded = LoadFrom(dir.Path, encPath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, encLoaded.Outcome);
        Assert.Null(encLoaded.Publication?.ForecastIsolationReason);
        Assert.NotNull(encLoaded.Publication?.ForecastAnnotation);
        Assert.Equal("dsw2", encLoaded.Publication!.ForecastAnnotation!.DutyKey);

        // 2) 加载引用 encounterId=dsw2 的 job 时间轴也应解析到 dutyKey=dsw2。
        var jobPath = WriteJobPackage(dir.Path, "dsw2", "bard", "dsw2.job.json", "dsw2", dsw2Hash, DefaultScript, territoryId: 968u);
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
        var hash = WriteEncounter(dir.Path, "m2s", territoryId: 1122u);
        var jobPath = WriteJobPackage(dir.Path, "m2s", "bard", "test.job.json", "m2s", hash, scriptSource, territoryId: 1122u);
        return LoadFrom(dir.Path, jobPath);
    }

    private static EncounterTimelineLoadResult LoadFrom(string root, string filePath) =>
        new EncounterTimelineLoader().Load(filePath, PackageSessionKey.Create("bard"), MutKeys, CmdNames, HkKeys, ActionKeys, FactNames);

    private static string WriteEncounter(string root, string dutyKey, uint territoryId = 1u, bool withPhaseGraph = false)
    {
        var encDir = Path.Combine(PackRoot(root), "duties", dutyKey, "timeline");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, "encounter.json");
        var json = withPhaseGraph
            ? $$"""
                {
                  "schemaVersion": 4,
                  "kind": "encounter",
                  "id": "{{dutyKey}}",
                  "territoryId": {{territoryId}},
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
            : $$$"""{"schemaVersion":4,"kind":"encounter","id":"{{{dutyKey}}}","territoryId":{{{territoryId}}},"schedule":{"lengthMs":60000,"segments":[]}}""";

        File.WriteAllText(encPath, json);
        RegisterEncounter(root, dutyKey, dutyKey, json, territoryId);
        using var doc = JsonDocument.Parse(json);
        return TimelineScheduleHash.Of(TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encPath));
    }

    /// <summary>把已写入的副本轴注册到临时 Pack v2 官方包的 <c>encounterAxis</c> 条目。</summary>
    private static void RegisterEncounter(string root, string dutyKey, string encounterId, string json, uint? territoryId = null)
    {
        var encRelative = $"duties/{dutyKey}/timeline/encounter.json";
        var encPath = Path.Combine(PackRoot(root), encRelative.Replace('/', Path.DirectorySeparatorChar));
        var effectiveTerritory = territoryId ?? ReadJsonUInt(json, "territoryId") ?? 1u;
        var cfcId = ReadJsonUInt(json, "contentId") ?? 1u;
        UpsertEntries(root, encounterId, acrId: null,
        [
            ContentPackTestFixtures.Entry(dutyKey, ContentPackRoles.EncounterAxis, encounterId, "bundle", encRelative, ContentPackPathPolicy.Sha256File(encPath), e =>
            {
                e["encounterId"] = encounterId;
                e["territoryId"] = effectiveTerritory;
                e["cfcId"] = cfcId;
            }),
        ]);
    }

    private static string WriteJobPackage(
        string root,
        string dutyKey,
        string acrId,
        string fileName,
        string encounterId,
        string encounterHash,
        string scriptSource,
        uint? territoryId)
    {
        var jobDir = Path.Combine(PackRoot(root), "duties", dutyKey, "timeline", "jobs", acrId);
        Directory.CreateDirectory(jobDir);
        var scriptFile = Path.GetFileNameWithoutExtension(fileName) + ".cs";
        var scriptPath = Path.Combine(jobDir, scriptFile);
        File.WriteAllText(scriptPath, scriptSource);

        var jobPath = Path.Combine(jobDir, fileName);
        File.WriteAllText(jobPath, $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "{{acrId}}",
              "encounterId": "{{encounterId}}",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "{{scriptFile}}" ]
            }
            """);

        // Pack v2：职业阶段脚本平铺于同目录并折叠进 jobAxis.files[]。
        var jobRelative = $"duties/{dutyKey}/timeline/jobs/{acrId}/{fileName}";
        var scriptRelative = $"duties/{dutyKey}/timeline/jobs/{acrId}/{scriptFile}";
        UpsertEntries(root, encounterId, acrId,
        [
            ContentPackTestFixtures.Entry(dutyKey, ContentPackRoles.JobAxis, acrId, "bundle", jobRelative, ContentPackPathPolicy.Sha256File(jobPath), e =>
            {
                e["encounterId"] = encounterId;
                e["acrId"] = acrId;
                e["encounterHash"] = encounterHash;
                e["files"] = new JsonArray(ContentPackTestFixtures.JobAxisFile(scriptRelative, ContentPackPathPolicy.Sha256File(scriptPath)));
                if (territoryId is { } tid)
                    e["territoryId"] = tid;
            }),
        ]);
        return jobPath;
    }

    private static string PackRoot(string root) => Path.Combine(root, "Packs", "_official");

    private static void UpsertEntries(string root, string encounterId, string? acrId, IEnumerable<JsonObject> newEntries)
    {
        var packRoot = PackRoot(root);
        Directory.CreateDirectory(packRoot);
        var existing = ReadExistingPackEntries(packRoot);

        for (var i = existing.Count - 1; i >= 0; i--)
        {
            var entry = existing[i];
            var role = entry["role"]?.GetValue<string>();
            var entryEncounter = entry["encounterId"]?.GetValue<string>();
            var entryAcr = entry["acrId"]?.GetValue<string>();
            var remove = acrId is null
                ? role is ContentPackRoles.EncounterAxis or ContentPackRoles.Forecast
                    && string.Equals(entryEncounter, encounterId, StringComparison.OrdinalIgnoreCase)
                : role == ContentPackRoles.JobAxis
                    && string.Equals(entryEncounter, encounterId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(entryAcr, acrId, StringComparison.OrdinalIgnoreCase);
            if (remove)
                existing.RemoveAt(i);
        }

        foreach (var entry in newEntries)
            existing.Add(entry);

        ContentPackTestFixtures.WritePackV2(packRoot, "_official", "official", "_official", existing, forceDutyIndex: true);
    }

    private static List<JsonObject> ReadExistingPackEntries(string packRoot)
    {
        var result = new List<JsonObject>();
        var packPath = Path.Combine(packRoot, "pack.json");
        if (!File.Exists(packPath))
            return result;

        var rootDoc = JsonNode.Parse(File.ReadAllText(packPath))?.AsObject();
        if (rootDoc is null)
            return result;

        if (rootDoc["static"] is JsonArray staticArr)
        {
            foreach (var node in staticArr)
            {
                if (node is JsonObject obj)
                    result.Add((JsonObject)obj.DeepClone());
            }
        }

        if (rootDoc["dutyIndexes"] is JsonArray dutyArr)
        {
            foreach (var desc in dutyArr)
            {
                var relPath = desc?["path"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(relPath))
                    continue;
                var fullPath = Path.Combine(packRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(fullPath))
                    continue;
                var dutyDoc = JsonNode.Parse(File.ReadAllText(fullPath))?.AsObject();
                if (dutyDoc?["entries"] is JsonArray entries)
                {
                    foreach (var node in entries)
                    {
                        if (node is JsonObject obj)
                            result.Add((JsonObject)obj.DeepClone());
                    }
                }

                if (dutyDoc?["jobShards"] is JsonArray jobShards)
                {
                    foreach (var jsDesc in jobShards)
                    {
                        var jsPath = jsDesc?["path"]?.GetValue<string>();
                        if (string.IsNullOrWhiteSpace(jsPath))
                            continue;
                        var jsFull = Path.Combine(packRoot, jsPath.Replace('/', Path.DirectorySeparatorChar));
                        if (!File.Exists(jsFull))
                            continue;
                        var jsDoc = JsonNode.Parse(File.ReadAllText(jsFull))?.AsObject();
                        if (jsDoc?["entries"] is JsonArray jsEntries)
                        {
                            foreach (var node in jsEntries)
                            {
                                if (node is JsonObject obj)
                                    result.Add((JsonObject)obj.DeepClone());
                            }
                        }
                    }
                }
            }
        }

        if (rootDoc["dutyBuckets"] is JsonArray bucketArr)
        {
            foreach (var desc in bucketArr)
            {
                var relPath = desc?["path"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(relPath))
                    continue;
                var fullPath = Path.Combine(packRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(fullPath))
                    continue;
                var bucketDoc = JsonNode.Parse(File.ReadAllText(fullPath))?.AsObject();
                if (bucketDoc?["entries"] is JsonArray entries)
                {
                    foreach (var node in entries)
                    {
                        if (node is JsonObject obj)
                            result.Add((JsonObject)obj.DeepClone());
                    }
                }
            }
        }

        return result;
    }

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
