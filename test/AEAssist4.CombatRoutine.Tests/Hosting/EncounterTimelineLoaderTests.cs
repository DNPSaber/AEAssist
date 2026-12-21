using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 时间轴文件挑选与加载测试：按场景目录/分类子目录与顶层 <c>acrId</c> 过滤候选，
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
        Assert.Equal("bard.job", candidate.Name);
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
        var encDir = Path.Combine(dir.Path, "Timelines", "_baseline", "encounters", "ultimate");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, "uwu.encounter.json");
        File.WriteAllText(encPath, uwuEncounterJson);
        File.WriteAllText(
            Path.Combine(dir.Path, "Timelines", "_baseline", "timeline-repo.json"),
            """{"schema":"aeassist4-timeline-repo-v1","id":"_baseline","displayName":"AEAssist4","official":true}""");

        using var encDoc = JsonDocument.Parse(uwuEncounterJson);
        var uwuHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        // 无 job 文件时，分类子目录下的独立副本轴按 territoryId=777 命中。
        var encOnlyCandidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 777, "bard");
        Assert.Equal("uwu.encounter", Assert.Single(encOnlyCandidates).Name);
        Assert.Empty(new EncounterTimelineLoader().FindCandidates(dir.Path, 999, "bard"));

        // 放上 jobs/ultimate/bard/uwu.job.json（未重复写 territoryId，通过关联 uwu.encounter.json 的 territoryId=777 匹配）。
        WriteJobPackage(
            dir.Path,
            "_baseline/jobs/ultimate/bard",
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
        Assert.Equal("uwu.job", jobCandidate.Name);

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
        var hash = WriteEncounter(dir.Path, "default", "m2s");
        WriteJobPackage(dir.Path, "jobs/default/bard", "b.job.json", "bard", "m2s", hash, DefaultScript);
        WriteJobPackage(dir.Path, "jobs/default/bard", "a.job.json", "bard", "m2s", hash, DefaultScript);

        var candidates = new EncounterTimelineLoader().FindCandidates(dir.Path, 1122, "bard");

        Assert.Equal(["a.job", "b.job"], candidates.Select(candidate => candidate.Name));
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
        var jobDir = Path.Combine(dir.Path, "Timelines", "jobs", "default", "bard");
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
        var jobDir = Path.Combine(dir.Path, "Timelines", "jobs", "default", "bard");
        Directory.CreateDirectory(jobDir);
        var jobPath = Path.Combine(jobDir, "legacy.job.json");
        File.WriteAllText(jobPath, $$"""{"schemaVersion":{{version}},"kind":"job","acrId":"bard","encounterId":"m2s","encounterHash":"0123456789abcdef","scripts":["scripts/S.cs"]}""");

        var result = LoadFrom(dir.Path, jobPath);

        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, result.Outcome);
        Assert.Contains("schemaVersion", result.Diagnostic);
    }

    [Fact]
    public void QuotedSchemaVersionDoesNotEscapeTheCandidateScan()
    {
        using var dir = new TemporaryDirectory();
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
        var encPath = Path.Combine(dir.Path, "Timelines", "encounters", "default", "m2s.encounter.json");
        var respDir = Path.Combine(dir.Path, "Timelines", "encounters", "default", "responses");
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
        var encPath = Path.Combine(dir.Path, "Timelines", "encounters", "default", "m2s.encounter.json");
        var respDir = Path.Combine(dir.Path, "Timelines", "encounters", "default", "responses");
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
        var encDir = Path.Combine(dir.Path, "Timelines", "encounters", "default");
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
        using var noGraphDoc = JsonDocument.Parse(noGraphEnc);
        var noGraphHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(noGraphDoc.RootElement.GetProperty("schedule"), encPath));

        var jobPath = WriteJobPackage(dir.Path, "jobs/1228/bard", "phase-bound.job.json", "bard", "phase-bound", noGraphHash, boundScript);
        var rejected = LoadFrom(dir.Path, jobPath);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, rejected.Outcome);
        Assert.Contains("TLPL014", rejected.Diagnostic);

        // 补上 phaseGraph 后重新绑定 hash 即可加载。
        const string withGraphEnc = """{"schemaVersion":4,"kind":"encounter","id":"phase-bound","schedule":{"lengthMs":60000,"segments":[],"phaseGraph":{"initialPhaseId":"p1","phases":[{"id":"p1"}]}}}""";
        File.WriteAllText(encPath, withGraphEnc);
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
        var encDir = Path.Combine(root, "Timelines", "encounters", zone);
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
        using var doc = JsonDocument.Parse(json);
        return TimelineScheduleHash.Of(TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encPath));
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
        var jobDir = Path.Combine(root, "Timelines", relativeJobDir.Replace('/', Path.DirectorySeparatorChar));
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        var scriptFile = Path.GetFileNameWithoutExtension(fileName) + ".cs";
        File.WriteAllText(Path.Combine(scriptsDir, scriptFile), scriptSource);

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
        return jobPath;
    }

    private static readonly IReadOnlySet<string> MutKeys = new HashSet<string>(["burst.on", "songs.on"], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> CmdNames = new HashSet<string>(["cmd"], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> HkKeys = new HashSet<string>(["hotkey.opener"], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> ActionKeys = new HashSet<string>(["heavy-shot"], StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> FactNames = new HashSet<string>(["burst.ready"], StringComparer.Ordinal);
}
