using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// 阶段规格 C# DSL（方案一）、副本感知脚本 L1–L5 校验与变量分支仿真（方案二）、
/// 以及 <c>sync-encounter</c> 受控刷新命令（方案三）的端到端回归测试。
/// </summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class PhaseSpecDslAndSyncTests
{
    [Fact]
    public void BuilderAndTriggerSpecCoverAllKindsAndSemanticHelpers()
    {
        var spec = new EncounterPhaseSpecBuilder()
            .Encounter("dsl-test", "DSL Test Encounter")
            .Author("tester")
            .Notes("unit coverage")
            .Phase("p1", "Phase 1")
                .Rationale("opening phase")
                .WindowActor(12)
                .WindowActor(13)
                .KeepActions(1001, 1002)
                .TransitionTo("p2", TriggerSpec.GuardedRetire(12_000, 11347, hpPercent: 1.5), priority: 10)
                .TransitionTo("p3", TriggerSpec.PacketWithFallback(
                    TriggerSpec.Headmarker(0x123, entityDataId: 9001, occurrence: 2),
                    TriggerSpec.Any(TriggerSpec.Cast(2000), TriggerSpec.Effect(2001))), priority: 5)
            .Phase("p2", "Phase 2")
                .Pool("mid")
                .StartOnRetirementBeforeCast(2000, 13, optional: true)
                .Optional()
                .TransitionTo("p3", TriggerSpec.RetireByName(54321, 2.0))
            .Phase("p3", "Phase 3")
                .Pool("mid")
                .StartOnStatus(2218, entityDataId: 9001, occurrence: 1, optional: true)
                .Reentrant()
                .WindowActors()
                .TransitionTo("p4", TriggerSpec.All(
                    TriggerSpec.Time(5_000),
                    TriggerSpec.HpBelow(50.0, 9001),
                    TriggerSpec.CastFinish(3000),
                    TriggerSpec.ActorSpawn(nameId: 777),
                    TriggerSpec.ActorDespawn(entityDataId: 888, allCleared: true),
                    TriggerSpec.VoiceLine("burn", yellId: 42),
                    TriggerSpec.StatusGained(100, minStacks: 2),
                    TriggerSpec.StatusLost(100),
                    TriggerSpec.Tether(55, active: false),
                    TriggerSpec.MapEffect(2, 0x00020001),
                    TriggerSpec.DirectorUpdate(0x80000001, 0x10),
                    TriggerSpec.ActionTimeline(99),
                    TriggerSpec.Variable("route", "a")))
            .Phase("p4", "Phase 4")
                .StartAtTime(120_000, toleranceMs: 4_000)
            .Build();

        Assert.Equal(1, spec.SchemaVersion);
        Assert.Equal("dsl-test", spec.EncounterId);
        Assert.Equal(4, spec.Phases.Count);
        Assert.Equal([12L, 13L], spec.Phases[0].WindowGameIds);
        Assert.NotNull(spec.Phases[0].KeepActions);
        Assert.Equal([1001u, 1002u], spec.Phases[0].KeepActions!);
        Assert.Empty(spec.Phases[2].WindowGameIds!);
        Assert.True(spec.Phases[2].Reentrant);
        Assert.Equal("status", spec.Phases[2].Start?.EventKind);
        Assert.Equal(120_000L, spec.Phases[3].Start?.AtMs);

        var guarded = spec.Phases[0].Transitions![0].Trigger;
        Assert.Equal("all", guarded.Kind);
        Assert.Equal("time", guarded.Children![0].Kind);
        Assert.Equal("all", guarded.Children[1].Kind);
        Assert.Equal("hp-below", guarded.Children[1].Children![0].Kind);
        Assert.Equal("targetable-changed", guarded.Children[1].Children![1].Kind);
        Assert.False(guarded.Children[1].Children![1].Targetable);

        Assert.Throws<ArgumentException>(() =>
            TriggerSpec.PacketWithFallback(TriggerSpec.Time(1000), TriggerSpec.Cast(2000)));
        Assert.Throws<ArgumentException>(() =>
            TriggerSpec.PacketWithFallback(TriggerSpec.Headmarker(10), TriggerSpec.Time(1000)));
    }

    [Fact]
    [Trait("suite", "slow")]
    public void PhaseSpecScriptCompilerProducesMatchingEncounterAndUnloadsAlc()
    {
        const string scriptSource = """
            using AEAssist4.Timeline.Validator.Generation.Encounter;

            namespace SampleSpecs;

            public sealed class TwoPhaseSpecScript : IEncounterPhaseSpecScript
            {
                public void Configure(EncounterPhaseSpecBuilder spec)
                {
                    spec.Encounter("two-phase-fight", "Two Phase Fight")
                        .Author("dsl-author")
                        .Phase("p1", "P1")
                            .Rationale("Opening")
                            .TransitionTo("p2", TriggerSpec.Cast(2000, bnpcNameId: 12345))
                        .Phase("p2", "P2")
                            .Rationale("Second")
                            .StartOnCast(2000, occurrence: 1);
                }
            }
            """;

        var dir = CreateTempDir();
        try
        {
            var (dslDoc, weakRef) = CompileAndCollectAlc(scriptSource, Path.Combine(dir, "two-phase.phases.cs"), TestContext.Current.CancellationToken);
            for (var attempt = 0; attempt < 12 && weakRef.IsAlive; attempt++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            Assert.False(weakRef.IsAlive);

            var analysis = BuildTwoPhaseAnalysis();
            var analysisPath = Path.Combine(dir, "two-phase.analysis.json");
            File.WriteAllText(analysisPath, EncounterAuthoringJson.Serialize(analysis));

            var scriptPath = Path.Combine(dir, "two-phase.phases.cs");
            File.WriteAllText(scriptPath, scriptSource);

            var jsonSpecPath = Path.Combine(dir, "two-phase.phases.json");
            File.WriteAllText(jsonSpecPath, EncounterAuthoringJson.Serialize(dslDoc));

            var outFromScript = Path.Combine(dir, "from-script.encounter.json");
            var outFromJson = Path.Combine(dir, "from-json.encounter.json");
            var emittedSpecPath = Path.Combine(dir, "emitted.phases.json");

            var dll = ResolveValidatorCliDll();
            var (codeScript, out1, err1) = RunCli(dll, $"compose-encounter --analysis \"{analysisPath}\" --phase-script \"{scriptPath}\" --emit-phase-json \"{emittedSpecPath}\" --out \"{outFromScript}\"");
            Assert.True(codeScript == 0, $"stdout={out1} stderr={err1}");

            var (codeJson, out2, err2) = RunCli(dll, $"compose-encounter --analysis \"{analysisPath}\" --phase-spec \"{jsonSpecPath}\" --out \"{outFromJson}\"");
            Assert.True(codeJson == 0, $"stdout={out2} stderr={err2}");

            Assert.Equal(File.ReadAllText(outFromJson), File.ReadAllText(outFromScript));
            Assert.True(File.Exists(emittedSpecPath));
            var roundTripped = EncounterAuthoringJson.Deserialize<EncounterPhaseSpecDocument>(File.ReadAllText(emittedSpecPath));
            Assert.Equal(dslDoc.EncounterId, roundTripped.EncounterId);
            Assert.Equal(dslDoc.Phases.Count, roundTripped.Phases.Count);

            // --phase-spec <path.cs> 自动路由；同时传 --phase-spec 和 --phase-script 返回 2。
            var outAuto = Path.Combine(dir, "from-auto.encounter.json");
            var (codeAuto, out3, err3) = RunCli(dll, $"compose-encounter --analysis \"{analysisPath}\" --phase-spec \"{scriptPath}\" --out \"{outAuto}\"");
            Assert.True(codeAuto == 0, $"stdout={out3} stderr={err3}");
            Assert.Equal(File.ReadAllText(outFromJson), File.ReadAllText(outAuto));

            var (codeConflict, _, _) = RunCli(dll, $"compose-encounter --analysis \"{analysisPath}\" --phase-spec \"{jsonSpecPath}\" --phase-script \"{scriptPath}\" --out \"{outAuto}\"");
            Assert.Equal(2, codeConflict);
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Theory]
    [InlineData("using System.IO; public class Good : IEncounterPhaseSpecScript { public void Configure(EncounterPhaseSpecBuilder s) { _ = File.Exists(\"a\"); s.Encounter(\"ok\", \"Ok\").Phase(\"p1\", \"P1\"); } }")]
    [InlineData("public sealed class Good : IEncounterPhaseSpecScript { public unsafe void Configure(EncounterPhaseSpecBuilder s) { int x = 0; int* p = &x; *p = 1; s.Encounter(\"ok\", \"Ok\").Phase(\"p1\", \"P1\"); } }")]
    [InlineData("public sealed class Good : IEncounterPhaseSpecScript { public void Configure(EncounterPhaseSpecBuilder s) { var sum = 0; for (var i = 0; i < 150_000; i++) sum += i & 1; s.Encounter(\"ok\", \"Ok\").Phase(\"p1\", \"P1\"); } }")]
    public void PhaseSpecScriptCompilerAllowsUnrestrictedApisAndUnsafeCode(string body)
    {
        var code = "using AEAssist4.Timeline.Validator.Generation.Encounter;\n" + body;
        var doc = PhaseSpecScriptCompiler.CompileAndBuildFromSource(code, "good.phases.cs", TestContext.Current.CancellationToken);
        Assert.Equal("ok", doc.EncounterId);
    }

    [Fact]
    [Trait("suite", "slow")]
    public void SensorEncounterWithVariableBranchesPassesAllValidationLevelsAndRejectsInvalidVariables()
    {
        const string sensorSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestSensors;

            public sealed class ArenaPatternSensor : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1", "p2_in", "p2_out");
                    plan.DeclareVariable("arena_pattern", "unknown", "in", "out", "unknown");
                    plan.DeclareFlag("saw_effect", false);

                    plan.OnPhaseEnter("p1").SetVariable("arena_pattern", "unknown");
                    plan.OnCombatEvent("p1", CombatEventKind.MapEffect).Observe(OnMapChange);
                }

                private static void OnMapChange(in CombatFrame frame, ITimelineEncounterContext context)
                {
                    foreach (ref readonly var ev in frame.Events.Events.Span)
                    {
                        if (ev.Kind == CombatEventKind.MapEffect && ev.AuxiliaryValue == 1)
                        {
                            context.SetFlag("saw_effect", true);
                            if (ev.ActionId == 1)
                                context.SetVariable("arena_pattern", "in");
                            else
                                context.SetVariable("arena_pattern", "out");
                        }
                    }
                }
            }
            """;

        var dir = CreateTempDir();
        try
        {
            var scriptsDir = Path.Combine(dir, "scripts");
            Directory.CreateDirectory(scriptsDir);
            File.WriteAllText(Path.Combine(scriptsDir, "ArenaSensor.cs"), sensorSource);

            var p1 = new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [
                    new TimelineEncounterEvent("p1_rw", 4_000, 1001, "Opening AoE", 2_500, 2_500, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                ],
                [
                    new TimelinePhaseTransition("p2_in", TimelinePhaseTrigger.Variable("arena_pattern", "in"), Priority: 10),
                    new TimelinePhaseTransition("p2_out", TimelinePhaseTrigger.All([
                        TimelinePhaseTrigger.Time(2_000),
                        TimelinePhaseTrigger.Variable("arena_pattern", "out"),
                    ]), Priority: 5),
                ],
                [])
            {
                ExpectedDurationMs = 6_000,
            };
            var p2In = new TimelinePhase("p2_in", "In Branch", null, [], [], [], []);
            var p2Out = new TimelinePhase("p2_out", "Out Branch", null, [], [], [], []);

            var enc = BuildEncounter("sensor-branch", 30_000, new TimelinePhaseGraph("p1", [p1, p2In, p2Out]));
            var encJson = InjectScriptsIntoEncounterJson(MultiLogPhaseAnalyzer.SerializeEncounterJson(enc), ["scripts/ArenaSensor.cs"]);
            var encPath = Path.Combine(dir, "sensor-branch.encounter.json");
            File.WriteAllText(encPath, encJson);

            // 1. Standalone encounter: L1 + L2 + L4 (ALC unload) + L5 (all branches complete)
            var standaloneReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                Level = "all",
            });

            Assert.True(standaloneReport.Passed, standaloneReport.Summary + " | " + string.Join("; ", standaloneReport.Findings.Select(f => $"{f.Code}:{f.Message}")));
            Assert.NotNull(standaloneReport.Metrics);
            Assert.Equal(1.0, standaloneReport.Metrics!["l4AlcUnloaded"]);
            Assert.DoesNotContain(standaloneReport.Findings, static f => f.Code == "L5-PHASE-TRACKER-STUCK");

            // 2. Paired job + sensor encounter: L1-L5 all pass
            var profile = JobProfileLoader.Load("bard");
            var jobPath = Path.Combine(dir, "sensor-branch.job.json");
            JobTimelineGenerator.GenerateFiles(encJson, profile, jobPath, new JobGenerationOptions { EncounterId = "sensor-branch" });

            var pairedReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "all",
                FastSimulation = true,
            });
            Assert.True(pairedReport.Passed, pairedReport.Summary + " | " + string.Join("; ", pairedReport.Findings.Select(f => $"{f.Code}:{f.Message}")));

            // 3. L2 catches undeclared variable and invalid variable value
            var badValPhase = new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                p1.Events,
                [
                    new TimelinePhaseTransition("p2_in", TimelinePhaseTrigger.Variable("arena_pattern", "bogus_val")),
                    new TimelinePhaseTransition("p2_out", TimelinePhaseTrigger.Variable("missing_var", "x")),
                ],
                []);
            var badEnc = BuildEncounter("sensor-bad-var", 30_000, new TimelinePhaseGraph("p1", [badValPhase, p2In, p2Out]));
            var badEncJson = InjectScriptsIntoEncounterJson(MultiLogPhaseAnalyzer.SerializeEncounterJson(badEnc), ["scripts/ArenaSensor.cs"]);
            var badEncPath = Path.Combine(dir, "sensor-bad-var.encounter.json");
            File.WriteAllText(badEncPath, badEncJson);

            var badReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = badEncPath,
                Level = "L1,L2",
            });
            Assert.False(badReport.Passed);
            Assert.Contains(badReport.Findings, static f => f.Code == "L2-INVALID-ENCOUNTER-VARIABLE-VALUE");
            Assert.Contains(badReport.Findings, static f => f.Code == "L2-UNDECLARED-ENCOUNTER-VARIABLE");

            // 4. L1 catches invalid/missing encounter script paths; L4 catches forbidden API (SEC*).
            var traversalEnc = InjectScriptsIntoEncounterJson(MultiLogPhaseAnalyzer.SerializeEncounterJson(enc), ["../escape.cs"]);
            var traversalPath = Path.Combine(dir, "traversal.encounter.json");
            File.WriteAllText(traversalPath, traversalEnc);
            var traversalReport = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = traversalPath, Level = "L1" });
            Assert.Contains(traversalReport.Findings, static f => f.Code == "L1-INVALID-SCRIPT-PATH");

            var missingEnc = InjectScriptsIntoEncounterJson(MultiLogPhaseAnalyzer.SerializeEncounterJson(enc), ["scripts/DoesNotExist.cs"]);
            var missingPath = Path.Combine(dir, "missing.encounter.json");
            File.WriteAllText(missingPath, missingEnc);
            var missingReport = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = missingPath, Level = "L1" });
            Assert.Contains(missingReport.Findings, static f => f.Code == "L1-SCRIPT-NOT-FOUND");

            const string ioSensor = """
                using System.IO;
                using AEAssist4.CombatRoutine.Contracts;
                public class UnrestrictedSensor : ITimelineEncounterScript
                {
                    public void Configure(ITimelineEncounterPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseEnter("p1").Observe(Hit);
                    }
                    private static void Hit(in CombatFrame f, ITimelineEncounterContext c) { _ = File.Exists("x"); }
                }
                """;
            File.WriteAllText(Path.Combine(scriptsDir, "UnrestrictedSensor.cs"), ioSensor);
            var ioEnc = InjectScriptsIntoEncounterJson(MultiLogPhaseAnalyzer.SerializeEncounterJson(enc), ["scripts/UnrestrictedSensor.cs"]);
            var ioPath = Path.Combine(dir, "unrestricted.encounter.json");
            File.WriteAllText(ioPath, ioEnc);
            var ioReport = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = ioPath, Level = "L4" });
            Assert.False(ioReport.Passed);
            Assert.Contains(ioReport.Findings, static f => f.Level == ValidationLevel.L4 && f.Code == "L4-SCRIPT-COMPILE" && f.Message.Contains("SSEC003", StringComparison.Ordinal));
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void SyncEncounterRefreshesValidJobAndPreservesDiskOnBrokenJob()
    {
        var dir = CreateTempDir();
        try
        {
            var dutyTimelineDir = Path.Combine(dir, "pack", "duties", "sync-fight", "timeline");
            var jobDir = Path.Combine(dutyTimelineDir, "jobs", "ai.bard");
            Directory.CreateDirectory(dutyTimelineDir);
            Directory.CreateDirectory(jobDir);

            var p1 = new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [
                    new TimelineEncounterEvent("p1_rw", 10_000, 1001, "Raidwide A", 3_000, 3_000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                    new TimelineEncounterEvent("p1_filler", 25_000, 1002, "Filler AoE", 2_000, 2_000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.Low, "p1"),
                ],
                [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.Time(35_000))],
                []);
            var p2 = new TimelinePhase("p2", "Phase 2", null, [], [], [], []);

            var enc1 = BuildEncounter("sync-fight", 60_000, new TimelinePhaseGraph("p1", [p1, p2]));
            var enc1Json = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc1);
            var encPath = Path.Combine(dutyTimelineDir, "encounter.json");
            File.WriteAllText(encPath, enc1Json);

            var profile = JobProfileLoader.Load("bard");
            var jobPath = Path.Combine(jobDir, "sync-fight.job.json");
            JobTimelineGenerator.GenerateFiles(enc1Json, profile, jobPath, new JobGenerationOptions { EncounterId = "sync-fight" });

            var backupPath = Path.Combine(jobDir, "sync-fight.job.json.bak");
            File.WriteAllText(backupPath, File.ReadAllText(jobPath));

            // 1. Benign timing shift on p1_filler (p1_rw remains intact) -> hash changes, job stays valid.
            var p1Edited = new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [
                    p1.Events[0],
                    new TimelineEncounterEvent("p1_filler", 26_500, 1002, "Filler AoE", 2_000, 2_000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.Low, "p1"),
                ],
                p1.Transitions,
                []);
            var enc2 = BuildEncounter("sync-fight", 60_000, new TimelinePhaseGraph("p1", [p1Edited, p2]));
            File.WriteAllText(encPath, MultiLogPhaseAnalyzer.SerializeEncounterJson(enc2));

            // Dry-run must not write disk.
            var beforeDryRun = File.ReadAllText(jobPath);
            var dll = ResolveValidatorCliDll();
            var (dryCode, dryOut, dryErr) = RunCli(dll, $"sync-encounter --encounter \"{encPath}\" --dry-run");
            Assert.True(dryCode == 0, $"stdout={dryOut} stderr={dryErr}");
            Assert.Equal(beforeDryRun, File.ReadAllText(jobPath));

            // Real run updates disk and returns Updated, then second run returns AlreadyUpToDate.
            var reportPath = Path.Combine(dir, "sync-report.json");
            var (syncCode, syncOut, syncErr) = RunCli(dll, $"sync-encounter --encounter \"{encPath}\" --json \"{reportPath}\"");
            Assert.True(syncCode == 0, $"stdout={syncOut} stderr={syncErr}");

            using (var repDoc = JsonDocument.Parse(File.ReadAllText(reportPath)))
            {
                Assert.True(repDoc.RootElement.GetProperty("encounterValid").GetBoolean());
                Assert.Equal(1, repDoc.RootElement.GetProperty("matchedCount").GetInt32());
                Assert.Equal(1, repDoc.RootElement.GetProperty("updatedCount").GetInt32());
                Assert.Equal(0, repDoc.RootElement.GetProperty("brokenCount").GetInt32());
                var jobEntry = repDoc.RootElement.GetProperty("jobs")[0];
                Assert.Equal("Updated", jobEntry.GetProperty("outcome").GetString());
                Assert.True(jobEntry.GetProperty("writtenToDisk").GetBoolean());
            }

            // Confirm updated pair now passes L1-L3 cleanly and *.bak* was untouched.
            var postSyncVal = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L1,L2,L3",
            });
            Assert.True(postSyncVal.Passed, postSyncVal.Summary);
            Assert.Equal(beforeDryRun, File.ReadAllText(backupPath));

            var (noopCode, noopReport) = SyncEncounterCommand.Run(new SyncEncounterOptions { EncounterPath = encPath });
            Assert.Equal(0, noopCode);
            Assert.NotNull(noopReport);
            Assert.Equal(1, noopReport!.AlreadyUpToDateCount);
            Assert.Equal(0, noopReport.UpdatedCount);

            // 2. Breaking encounter change: remove anchored mechanic 'p1_rw' -> job becomes Broken, disk preserved!
            var p1Broken = new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [p1.Events[1]],
                p1.Transitions,
                []);
            var enc3 = BuildEncounter("sync-fight", 60_000, new TimelinePhaseGraph("p1", [p1Broken, p2]));
            File.WriteAllText(encPath, MultiLogPhaseAnalyzer.SerializeEncounterJson(enc3));

            var jobDiskBeforeBrokenSync = File.ReadAllText(jobPath);
            var (brokenCode, brokenReport) = SyncEncounterCommand.Run(new SyncEncounterOptions
            {
                EncounterPath = encPath,
                JsonReportPath = reportPath,
            });
            Assert.Equal(1, brokenCode);
            Assert.NotNull(brokenReport);
            Assert.Equal(1, brokenReport!.BrokenCount);
            Assert.Equal(0, brokenReport.UpdatedCount);
            Assert.Equal(SyncJobOutcome.Broken, Assert.Single(brokenReport.Jobs).Outcome);
            Assert.False(brokenReport.Jobs[0].WrittenToDisk);
            Assert.NotEmpty(brokenReport.Jobs[0].Errors);
            Assert.Equal(jobDiskBeforeBrokenSync, File.ReadAllText(jobPath));

            // 3. Invalid encounter exits 1 without touching disk; missing args exit 2.
            File.WriteAllText(encPath, "{ invalid json");
            var (invalidCode, _, _) = RunCli(dll, $"sync-encounter --encounter \"{encPath}\"");
            Assert.Equal(1, invalidCode);
            Assert.Equal(jobDiskBeforeBrokenSync, File.ReadAllText(jobPath));

            var (badArgCode, _, _) = RunCli(dll, "sync-encounter");
            Assert.Equal(2, badArgCode);
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (EncounterPhaseSpecDocument Doc, WeakReference WeakRef) CompileAndCollectAlc(string source, string path, CancellationToken cancellationToken) =>
        PhaseSpecScriptCompiler.CompileAndBuildWithWeakRef(source, path, cancellationToken);

    private static string InjectScriptsIntoEncounterJson(string encJson, string[] scripts)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(encJson)!.AsObject();
        var arr = new System.Text.Json.Nodes.JsonArray();
        foreach (var s in scripts)
            arr.Add(s);
        node["scripts"] = arr;
        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static EncounterAnalysisDocument BuildTwoPhaseAnalysis() =>
        new(
            EncounterAnalysisDocument.SchemaId,
            "two-phase-fight",
            "Two Phase Fight",
            777,
            null,
            1074,
            50,
            null,
            300_000,
            3_000,
            30_000,
            [],
            [],
            [
                new EncounterAnalysisFight("CODE-A", 1, 300_000, "Fast", []),
                new EncounterAnalysisFight("CODE-B", 2, 300_000, "Slow", []),
            ],
            [],
            [],
            [
                new EncounterAnalysisEvent(1000, 1, "开场机制", "Mechanic", "Physical", "Low", 0, 0, null, [5_000L, 5_200L]),
                new EncounterAnalysisEvent(2000, 1, "Boss 更替", "Mechanic", "Physical", "Low", 0, 0, null, [60_000L, 62_000L]),
                new EncounterAnalysisEvent(3000, 1, "中段机制", "Mechanic", "Magical", "Low", 0, 0, null, [90_000L, 93_000L]),
                new EncounterAnalysisEvent(4000, 1, "尾段机制", "Raidwide", "Magical", "Lethal", 0, 0, null, [150_000L, 155_000L]),
            ],
            []);

    private static EncounterGenerationResult BuildEncounter(string id, long lengthMs, TimelinePhaseGraph graph)
    {
        var schedule = new TimelineSchedule(
            lengthMs,
            [],
            [],
            [new TimelineTarget("boss", 19287, TimelineTargetRole.Focus, 0, null, [], 54321, "Boss")],
            [],
            [],
            graph);
        return new EncounterGenerationResult(id, id, 1228, 992, 101, 73, "7.5", schedule, [], []);
    }

    private static string ResolveValidatorCliDll()
    {
        var cursor = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !string.IsNullOrEmpty(cursor); i++)
        {
            var candidate = Path.Combine(cursor, "Output", "Tools", "Timeline.Validator", "AEAssist4.Timeline.Validator.dll");
            if (File.Exists(candidate))
                return candidate;
            cursor = Path.GetDirectoryName(cursor);
        }

        throw new FileNotFoundException("AEAssist4.Timeline.Validator.dll not found under Output/Tools/Timeline.Validator.");
    }

    private static (int ExitCode, string StdOut, string StdErr) RunCli(string dllPath, string arguments)
    {
        var psi = new ProcessStartInfo("dotnet", $"\"{dllPath}\" {arguments}")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var proc = Process.Start(psi)!;
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        return (proc.ExitCode, stdout, stderr);
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "ae-dsl-sync-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteTempDir(string path)
    {
        if (Directory.Exists(path))
        {
            try { Directory.Delete(path, recursive: true); }
            catch { }
        }
    }
}
