using System.Diagnostics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Scripting;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// 五级时间轴校验与能力清单导出回归测试：
/// 覆盖 <c>export-capabilities</c> 与 <c>validate --level=L1|L2|L3|L5|all</c> 的正反用例
/// （不可达阶段、不可逃逸环、命令拼写错误、CD 冲突、伤害属性错配、快杀卡死等待/分支回退、哈希错配）。
/// </summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class TimelineFiveLevelValidationTests
{
    [Fact]
    public void L5RejectsEncounterStuckInInitialPhase()
    {
        var dir = CreateTempDir();
        try
        {
            var path = Path.Combine(dir, "stuck.encounter.json");
            File.WriteAllText(path, """
                {"schemaVersion":4,"kind":"encounter","id":"stuck","title":"Stuck","territoryId":777,
                 "schedule":{"lengthMs":60000,"segments":[],"targets":[],"dotBlacklist":[],
                   "phaseGraph":{"initialPhaseId":"a","phases":[{"id":"a","transitions":[
                   {"targetPhaseId":"b","trigger":{"kind":"time","atMs":90000}}]},{"id":"b"}]}}}
                """);
            var report = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = path, Level = "L5" });
            Assert.Contains(report.Findings, f => f.Code == "L5-PHASE-TRACKER-STUCK");
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    public void L5CanRetireAfterAnInitialTargetabilityGuard()
    {
        var dir = CreateTempDir();
        try
        {
            var path = Path.Combine(dir, "guarded.encounter.json");
            var retirement = TimelinePhaseTrigger.All([
                TimelinePhaseTrigger.Time(12000),
                TimelinePhaseTrigger.All([TimelinePhaseTrigger.HpBelow(1, 11347),
                    TimelinePhaseTrigger.TargetableChanged(false, 11347)])]);
            var graph = new TimelinePhaseGraph("a", [
                new("a", null, null, [], [], [new("b", retirement)], []),
                new("b", null, null, [], [], [], []),
            ]);
            File.WriteAllText(path, MultiLogPhaseAnalyzer.SerializeEncounterJson(BuildEncounter("guarded", 60000, graph)));
            var report = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = path, Level = "L5" });
            Assert.True(report.Passed, string.Join("; ", report.Findings.Select(f => f.Message)));
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    public void ExportCapabilitiesExportsAllFourRealAcrManifests()
    {
        var acrDir = CapabilitiesCommand.TryResolveAcrDirectory(null);
        Assert.NotNull(acrDir);
        Assert.Equal(Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR"), acrDir, ignoreCase: true);

        var tempDir = CreateTempDir();
        try
        {
            var exported = CapabilitiesCommand.ExportFromAcrDirectory(acrDir!);
            Assert.True(exported.Count >= 4);

            var ids = exported.Select(static e => e.Manifest.AcrId).OrderBy(static x => x, StringComparer.Ordinal).ToArray();
            Assert.Contains("ai.bard", ids);
            Assert.Contains("ai.mch", ids);
            Assert.Contains("ai.war", ids);
            Assert.Contains("ai.whm", ids);

            foreach (var item in exported)
            {
                var path = Path.Combine(tempDir, $"acr-capabilities.{item.Manifest.AcrId}.json");
                var json = CapabilitiesCommand.SerializeManifest(item.Manifest);
                File.WriteAllText(path, json);

                var roundTrip = CapabilitiesCommand.DeserializeManifest(File.ReadAllText(path));
                Assert.Equal(item.Manifest.AcrId, roundTrip.AcrId);
                Assert.NotEmpty(roundTrip.ActionKeys);
                if (roundTrip.AcrId is "ai.bard" or "ai.mch" or "ai.war" or "ai.whm")
                    Assert.NotEmpty(roundTrip.CommandNames);
                Assert.Contains(FrameworkBurst.Enable, roundTrip.MutationKeys);
                Assert.Contains(FrameworkBurst.Disable, roundTrip.MutationKeys);
            }
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData("L1")]
    [InlineData("L2")]
    [InlineData("L3")]
    [InlineData("L4")]
    [InlineData("L5")]
    [InlineData("all")]
    public void ValidEncounterAndJobPassEveryValidationLevel(string level)
    {
        var tempDir = CreateTempDir();
        try
        {
            var (encPath, jobPath, _) = CreateValidPair(tempDir, "bard");
            var reportPath = Path.Combine(tempDir, "report.json");

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = level,
                JsonReportPath = reportPath,
            });

            Assert.True(report.Passed, report.Summary + " | " + string.Join("; ", report.Findings.Select(static f => $"{f.Code}:{f.Message}")));
            Assert.DoesNotContain(report.Findings, static f => f.Severity == ValidationSeverity.Error);
            Assert.True(File.Exists(reportPath));

            using var jsonDoc = JsonDocument.Parse(File.ReadAllText(reportPath));
            Assert.True(jsonDoc.RootElement.GetProperty("passed").GetBoolean());
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L1RejectsEncounterHashMismatch()
    {
        var tempDir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(tempDir, "bard");
            var brokenJob = jobDoc with { EncounterHash = "0000000000000000" };
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(brokenJob));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L1",
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L1 && f.Code == "L1-ENCOUNTER-HASH-MISMATCH");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L2RequiresCompanionPhaseGraphForPhaseBoundScopes()
    {
        var tempDir = CreateTempDir();
        try
        {
            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));

            // 无 phaseGraph 的副本轴：phaseBound 作用域引用不到任何阶段代次，L2 发布校验必须拒绝。
            var plainPath = Path.Combine(tempDir, "phase-bound-plain.encounter.json");
            File.WriteAllText(plainPath, """
                {"schemaVersion":4,"kind":"encounter","id":"phase-bound-plain","title":"Plain","territoryId":777,
                 "schedule":{"lengthMs":60000,"segments":[],"targets":[],"dotBlacklist":[],"events":[]}}
                """);
            File.WriteAllText(Path.Combine(tempDir, "scripts", "PhaseBoundPlain.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class PhaseBoundPlainScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("*");
                        plan.OnPhaseEnter("*").HoldBurst(4000, phaseBound: true);
                    }
                }
                """);
            var plainJobPath = Path.Combine(tempDir, "phase-bound-plain.job.json");
            File.WriteAllText(plainJobPath, PhaseBoundJobJson("phase-bound-plain", ScheduleHash(plainPath), "scripts/PhaseBoundPlain.cs"));

            var rejected = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = plainPath,
                JobPath = plainJobPath,
                Level = "L2",
            });

            Assert.False(rejected.Passed);
            Assert.Contains(rejected.Findings, static f =>
                f.Level == ValidationLevel.L2
                && f.Code == "TLPL014");

            // 同一份阶段绑定脚本配上带 phaseGraph 的副本轴即可通过。
            var graphPath = Path.Combine(tempDir, "phase-bound-graph.encounter.json");
            File.WriteAllText(graphPath, """
                {"schemaVersion":4,"kind":"encounter","id":"phase-bound-graph","title":"Graph","territoryId":777,
                 "schedule":{"lengthMs":60000,"segments":[],"targets":[],"dotBlacklist":[],"events":[],
                   "phaseGraph":{"initialPhaseId":"p1","phases":[{"id":"p1"}]}}}
                """);
            File.WriteAllText(Path.Combine(tempDir, "scripts", "PhaseBoundGraph.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class PhaseBoundGraphScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseEnter("p1").HoldBurst(4000, phaseBound: true);
                    }
                }
                """);
            var graphJobPath = Path.Combine(tempDir, "phase-bound-graph.job.json");
            File.WriteAllText(graphJobPath, PhaseBoundJobJson("phase-bound-graph", ScheduleHash(graphPath), "scripts/PhaseBoundGraph.cs"));

            var accepted = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = graphPath,
                JobPath = graphJobPath,
                Level = "L2",
            });

            Assert.True(accepted.Passed, accepted.Summary);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void InterpreterPublishRequiresCompanionPhaseGraphForPhaseBoundScopes()
    {
        var tempDir = CreateTempDir();
        try
        {
            const string scriptSource = """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class PhaseBoundPublishScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("*");
                        plan.OnPhaseEnter("*").HoldBurst(4000, phaseBound: true);
                    }
                }
                """;
            var compileResult = TimelineScriptCompiler.CompileOrLoadFromCache(
                [new TimelineScriptSource("scripts/PhaseBoundPublish.cs", Path.Combine(tempDir, "PhaseBoundPublish.cs"), scriptSource)],
                Path.Combine(tempDir, "cache"),
                bypassCache: true,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(compileResult.Success);
            using var compiled = compileResult.Compiled!;

            var extraction = TimelineScriptPlanExtractor.Extract(compiled);
            Assert.True(extraction.Success);
            Assert.NotNull(extraction.Plan);

            var sessionKey = PackageSessionKey.Create("ai.bard");
            var withoutGraph = new TimelineSchedule(60_000, [], [], [], [], []);
            var interpreter = new TimelineInterpreter();
            var rejection = interpreter.Publish(
                new TimelinePublication(sessionKey, withoutGraph, ["scripts/PhaseBoundPublish.cs"], extraction.Plan!, compiled),
                sessionKey);
            Assert.Equal(TimelineRejectionReason.InvalidValue, rejection);

            var withGraph = new TimelineSchedule(
                60_000,
                [],
                [],
                [],
                [],
                [],
                new TimelinePhaseGraph("p1", [new TimelinePhase("p1", null, null, [], [], [], [])]));
            var accepted = interpreter.Publish(
                new TimelinePublication(sessionKey, withGraph, ["scripts/PhaseBoundPublish.cs"], extraction.Plan!, compiled),
                sessionKey);
            Assert.Equal(TimelineRejectionReason.None, accepted);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L2RejectsUnreachableDeadPhase()
    {
        var tempDir = CreateTempDir();
        try
        {
            var p1 = new TimelinePhase("p1", "Main", null, [], [], [], []);
            var orphan = new TimelinePhase("orphan", "Dead Phase", null, [], [], [], []);
            var enc = BuildEncounter("unreachable", 60_000, new TimelinePhaseGraph("p1", [p1, orphan]));

            var encPath = Path.Combine(tempDir, "unreachable.encounter.json");
            File.WriteAllText(encPath, MultiLogPhaseAnalyzer.SerializeEncounterJson(enc));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                Level = "L2",
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L2 && f.Code == "L2-UNREACHABLE-PHASE");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L2RejectsInescapableCycle()
    {
        var tempDir = CreateTempDir();
        try
        {
            var p1 = new TimelinePhase("p1", "Start", null, [], [], [new("a", TimelinePhaseTrigger.Time(10_000))], []);
            var a = new TimelinePhase("a", "Loop A", null, [], [], [new("b", TimelinePhaseTrigger.Time(10_000))], [], reentrant: true);
            var b = new TimelinePhase("b", "Loop B", null, [], [], [new("a", TimelinePhaseTrigger.Time(10_000))], [], reentrant: true);
            var enc = BuildEncounter("cycle", 60_000, new TimelinePhaseGraph("p1", [p1, a, b]));

            var encPath = Path.Combine(tempDir, "cycle.encounter.json");
            File.WriteAllText(encPath, MultiLogPhaseAnalyzer.SerializeEncounterJson(enc));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                Level = "L2",
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L2 && f.Code == "L2-INESCAPABLE-CYCLE");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L3RejectsMisspelledCommandName()
    {
        var tempDir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(tempDir, "bard");
            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));
            File.WriteAllText(Path.Combine(tempDir, "scripts", "Typo.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class TypoMitigationScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                            .UseCommand("mit.party.troubador_typo");
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/Typo.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L3 && f.Code == "L3-UNKNOWN-COMMAND");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData("FrameworkHostCommands.FaceAway, FrameworkHostCommands.FaceAwayDurationArgument, TimelineValue.FromDurationMs(3000)", true)]
    [InlineData("FrameworkHostCommands.FaceAway, \"duration\", TimelineValue.FromDurationMs(3000)", false)]
    [InlineData("FrameworkHostCommands.FaceAway, FrameworkHostCommands.FaceAwayDurationArgument, TimelineValue.FromBool(true)", false)]
    public void L3ValidatesFrameworkFaceAwayCommandArguments(string commandArguments, bool expectedPass)
    {
        var tempDir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(tempDir, "bard");
            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));
            File.WriteAllText(Path.Combine(tempDir, "scripts", "FaceAwayArgs.cs"), $$"""
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class FaceAwayArgsScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
                            .UseCommand({{commandArguments}});
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/FaceAwayArgs.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });

            if (expectedPass)
            {
                Assert.True(report.Passed, string.Join("; ", report.Findings.Select(static f => $"{f.Code}:{f.Message}")));
            }
            else
            {
                Assert.False(report.Passed);
                Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L3 && f.Code == "L3-INVALID-COMMAND-ARGS");
            }
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L3RejectsConfirmOnFrameworkFaceAway()
    {
        var tempDir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(tempDir, "bard");
            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));
            File.WriteAllText(Path.Combine(tempDir, "scripts", "FaceAwayConfirm.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class FaceAwayConfirmScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
                            .UseCommand(
                                FrameworkHostCommands.FaceAway,
                                FrameworkHostCommands.FaceAwayDurationArgument,
                                TimelineValue.FromDurationMs(3000))
                            .Confirm("heavy-shot", phaseBound: false);
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/FaceAwayConfirm.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L3 && f.Code == "L3-HOST-COMMAND-CONFIRM");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L5AcceptsScheduledFrameworkFaceAwayCommand()
    {
        var tempDir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(tempDir, "bard");
            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));
            File.WriteAllText(Path.Combine(tempDir, "scripts", "FaceAwayL5.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class FaceAwayL5Script : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
                            .UseCommand(
                                FrameworkHostCommands.FaceAway,
                                FrameworkHostCommands.FaceAwayDurationArgument,
                                TimelineValue.FromDurationMs(500));
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/FaceAwayL5.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L5",
                FastSimulation = true,
            });

            Assert.True(report.Passed, string.Join("; ", report.Findings.Select(static f => $"{f.Code}:{f.Message}")));
            Assert.DoesNotContain(report.Findings, static f => f.Code == "L5-MITIGATION-NOT-FIRED");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L3BurstWarningsUseTheTypicalPathProjection()
    {
        var dir = CreateTempDir();
        try
        {
            var graph = new TimelinePhaseGraph("a", [
                new("a", null, null, [], [], [new("gap", TimelinePhaseTrigger.Time(10000), 3),
                    new("b", TimelinePhaseTrigger.AbilityCast(42))], []),
                new("gap", null, null, [], [], [new("b", TimelinePhaseTrigger.Time(10000))], []),
                new("b", null, null, [new(0, 5000, TimelineWindowFlags.Untargetable)], [], [], []),
            ]);
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(BuildEncounter("gap", 60000, graph));
            var encPath = Path.Combine(dir, "gap.encounter.json");
            var jobPath = Path.Combine(dir, "gap.job.json");
            File.WriteAllText(encPath, encJson);
            var (jobDoc, _) = JobTimelineGenerator.GenerateFiles(
                encJson,
                JobProfileLoader.Load("bard"),
                jobPath,
                new JobGenerationOptions { EncounterId = "gap" });

            Directory.CreateDirectory(Path.Combine(dir, "scripts"));
            File.WriteAllText(Path.Combine(dir, "scripts", "GapBurst.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class GapBurstScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("a", "b");
                        plan.AllowBurstWindow("a", 10_000, 15_000);
                        plan.AllowBurstWindow("b", 10_000, 15_000);
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/GapBurst.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = encPath, JobPath = jobPath, Level = "L3" });
            // 典型路径 a→gap→b 把 b 的起点投影到 20000ms：b 本地 10s~15s 的允许窗（绝对 30s~35s）不与停手窗 20s~25s 重叠。
            Assert.DoesNotContain(report.Findings, static f => f.Code == "L3-BURST-DOWNTIME-OVERLAP");

            // 允许窗落进 b 自己的停手窗时仍要告警：按阶段本地窗口比对，不受绝对投影口径影响。
            File.WriteAllText(Path.Combine(dir, "scripts", "GapBurst.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class GapBurstScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("a", "b");
                        plan.AllowBurstWindow("a", 10_000, 15_000);
                        plan.AllowBurstWindow("b", 1_000, 6_000);
                    }
                }
                """);
            report = TimelineValidatorRunner.Run(new ValidationRequest { EncounterPath = encPath, JobPath = jobPath, Level = "L3" });
            var warning = Assert.Single(report.Findings, static f => f.Code == "L3-BURST-DOWNTIME-OVERLAP");
            Assert.Contains("phase 'b'", warning.Message);
            Assert.Contains("[1000,6000)", warning.Message);
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    public void L3RejectsCooldownConflictAcrossShortestPath()
    {
        var tempDir = CreateTempDir();
        try
        {
            var p1 = new TimelinePhase(
                "p1",
                "Main",
                null,
                [],
                [
                    new TimelineEncounterEvent("rw1", 10_000, 1001, "AoE 1", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                    new TimelineEncounterEvent("rw2", 30_000, 1002, "AoE 2", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                ],
                [],
                []);
            var enc = BuildEncounter("cd-conflict", 60_000, new TimelinePhaseGraph("p1", [p1]));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
            var encPath = Path.Combine(tempDir, "cd-conflict.encounter.json");
            File.WriteAllText(encPath, encJson);

            var profile = JobProfileLoader.Load("bard");
            var jobPath = Path.Combine(tempDir, "cd-conflict.job.json");
            var (jobDoc, _) = JobTimelineGenerator.GenerateFiles(
                encJson,
                profile,
                jobPath,
                new JobGenerationOptions { EncounterId = "cd-conflict" });

            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));
            File.WriteAllText(Path.Combine(tempDir, "scripts", "Conflict.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class CooldownConflictScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.troubadour");
                        plan.OnMechanic("p1", 1002, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.troubadour");
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/Conflict.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L3 && f.Code == "L3-CD-CONFLICT");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L3AllowsDisjointPartyPositionsAndFlagsOverlappingPositions()
    {
        var tempDir = CreateTempDir();
        try
        {
            var phase = new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [
                    new TimelineEncounterEvent("ev1", 10_000, 1001, "AoE 1", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                    new TimelineEncounterEvent("ev2", 20_000, 1002, "AoE 2", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                ],
                [],
                []);
            var enc = BuildEncounter("pos-cd", 40_000, new TimelinePhaseGraph("p1", [phase]));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
            var encPath = Path.Combine(tempDir, "pos-cd.encounter.json");
            File.WriteAllText(encPath, encJson);

            var profile = JobProfileLoader.Load("bard");
            var jobPath = Path.Combine(tempDir, "pos-cd.job.json");
            var (jobDoc, _) = JobTimelineGenerator.GenerateFiles(
                encJson,
                profile,
                jobPath,
                new JobGenerationOptions { EncounterId = "pos-cd" });

            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));

            // 1. 互斥位置（D3 vs D4）复用 90s 冷却团减：不报 L3-CD-CONFLICT。
            File.WriteAllText(Path.Combine(tempDir, "scripts", "Positions.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class DisjointPositionsScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .ForPositions(PartyPosition.D3)
                            .UseCommand("mit.party.troubadour");
                        plan.OnMechanic("p1", 1002, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .ForPositions(PartyPosition.D4)
                            .UseCommand("mit.party.troubadour");
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/Positions.cs"] }));
            var disjointReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });
            Assert.DoesNotContain(disjointReport.Findings, static f => f.Code == "L3-CD-CONFLICT");

            // 2. 重叠位置（D3 vs Ranged）复用 90s 冷却团减：必须报 L3-CD-CONFLICT。
            File.WriteAllText(Path.Combine(tempDir, "scripts", "Positions.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class OverlappingPositionsScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .ForPositions(PartyPosition.D3)
                            .UseCommand("mit.party.troubadour");
                        plan.OnMechanic("p1", 1002, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .ForPositions(PartyPositionMask.Ranged)
                            .UseCommand("mit.party.troubadour");
                    }
                }
                """);
            var overlapReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });
            Assert.Contains(overlapReport.Findings, static f => f.Level == ValidationLevel.L3 && f.Code == "L3-CD-CONFLICT");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L3SuppressesCooldownConflictForMonotonicOnceGuardInRandomPoolButFlagsUnguardedOrCleared()
    {
        var tempDir = CreateTempDir();
        try
        {
            // 构造双阶段随机互转池 (pool-a <-> pool-b)，间隔仅 20s（远小于行吟/恋歌 CD）。
            var pA = new TimelinePhase(
                "pool-a",
                "Pool A",
                null,
                [],
                [new TimelineEncounterEvent("ev_a", 10_000, 1001, "AoE A", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "pool-a")],
                [new TimelinePhaseTransition("pool-b", TimelinePhaseTrigger.AbilityCast(1002, occurrence: 1))],
                [])
            {
                ExpectedDurationMs = 20_000,
            };
            var pB = new TimelinePhase(
                "pool-b",
                "Pool B",
                null,
                [],
                [new TimelineEncounterEvent("ev_b", 10_000, 1002, "AoE B", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "pool-b")],
                [new TimelinePhaseTransition("pool-a", TimelinePhaseTrigger.AbilityCast(1001, occurrence: 1))],
                [])
            {
                ExpectedDurationMs = 20_000,
            };

            var enc = BuildEncounter("random-pool-once", 60_000, new TimelinePhaseGraph("pool-a", [pA, pB]));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
            var encPath = Path.Combine(tempDir, "random-pool-once.encounter.json");
            File.WriteAllText(encPath, encJson);

            var profile = JobProfileLoader.Load("bard");
            var jobPath = Path.Combine(tempDir, "random-pool-once.job.json");
            var (jobDoc, _) = JobTimelineGenerator.GenerateFiles(
                encJson,
                profile,
                jobPath,
                new JobGenerationOptions { EncounterId = "random-pool-once" });
            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));

            // 1. 单调 false->true 门闩保护的共享回调：零 L3-CD-CONFLICT。
            File.WriteAllText(Path.Combine(tempDir, "scripts", "GuardedPool.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class GuardedPoolScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("pool-a", "pool-b");
                        plan.DeclareFlag("minneUsed", false);
                        plan.OnMechanic("pool-a", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .Run(UseMinneOnce);
                        plan.OnMechanic("pool-b", 1002, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .Run(UseMinneOnce);
                    }

                    private static void UseMinneOnce(in CombatFrame frame, ITimelineJobContext ctx)
                    {
                        if (ctx.GetFlag("minneUsed"))
                            return;

                        ctx.SetFlag("minneUsed", true);
                        ctx.InvokeCommand("mit.party.natures_minne");
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/GuardedPool.cs"] }));

            var guardedReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });
            Assert.DoesNotContain(guardedReport.Findings, static f => f.Code == "L3-CD-CONFLICT");

            // 2. 其他脚本清零同一标志后，不再视为单调门闩，仍需给出 L3-CD-CONFLICT 告警。
            File.WriteAllText(Path.Combine(tempDir, "scripts", "GuardedPool.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class NonMonotonicPoolScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("pool-a", "pool-b");
                        plan.DeclareFlag("minneUsed", false);
                        plan.OnMechanic("pool-a", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .Run(UseMinneOnce);
                        plan.OnMechanic("pool-b", 1002, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .Run(UseMinneOnce);
                        plan.OnPhaseEnter("pool-b").Run(ResetFlag);
                    }

                    private static void UseMinneOnce(in CombatFrame frame, ITimelineJobContext ctx)
                    {
                        if (ctx.GetFlag("minneUsed"))
                            return;

                        ctx.SetFlag("minneUsed", true);
                        ctx.InvokeCommand("mit.party.natures_minne");
                    }

                    private static void ResetFlag(in CombatFrame frame, ITimelineJobContext ctx)
                        => ctx.SetFlag("minneUsed", false);
                }
                """);

            var clearedReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });
            Assert.Contains(clearedReport.Findings, static f => f.Level == ValidationLevel.L3 && f.Severity == ValidationSeverity.Warning && f.Code == "L3-CD-CONFLICT");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L3RejectsDamageTypeMismatchWhenPhysicalMitigationTargetsMagicalAoe()
    {
        var tempDir = CreateTempDir();
        try
        {
            var p1 = new TimelinePhase(
                "p1",
                "Main",
                null,
                [],
                [
                    new TimelineEncounterEvent("mag_rw", 15_000, 1001, "Magical Raidwide", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                ],
                [],
                []);
            var enc = BuildEncounter("dmg-mismatch", 60_000, new TimelinePhaseGraph("p1", [p1]));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
            var encPath = Path.Combine(tempDir, "dmg-mismatch.encounter.json");
            File.WriteAllText(encPath, encJson);

            // 自定义职业档案将技能标记为仅物理有效（Physical），用于验证对 Magical 团伤的 L3 拒收。
            var customProfilePath = Path.Combine(tempDir, "phys-warrior.json");
            File.WriteAllText(customProfilePath, """
                {
                  "acrId": "ai.war",
                  "jobName": "Warrior",
                  "role": "Tank",
                  "mitigationProfile": [
                    {
                      "command": "mit.party.reprisal",
                      "actionKey": "reprisal",
                      "cooldownMs": 60000,
                      "durationMs": 15000,
                      "leadMs": 3000,
                      "scope": "party",
                      "effectiveAgainst": ["Raidwide"],
                      "effectiveDamageTypes": ["Physical"]
                    }
                  ]
                }
                """);

            var warProfile = JobProfileLoader.Load("warrior");
            var jobPath = Path.Combine(tempDir, "dmg-mismatch.job.json");
            var (jobDoc, _) = JobTimelineGenerator.GenerateFiles(
                encJson,
                warProfile,
                jobPath,
                new JobGenerationOptions { EncounterId = "dmg-mismatch" });

            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));
            File.WriteAllText(Path.Combine(tempDir, "scripts", "Mismatch.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class DamageTypeMismatchScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.reprisal");
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/Mismatch.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
                ProfileNameOrPath = customProfilePath,
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L3 && f.Code == "L3-DAMAGE-TYPE-MISMATCH");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Theory]
    [Trait("suite", "slow")]
    [InlineData(false, "mit.party.troubadour", null)]
    [InlineData(false, "bard.potion", "L5-UNCONFIRMED-COMMAND")]
    [InlineData(true, "mit.party.troubadour", "L5-MITIGATION-REJECTED")]
    [InlineData(false, "bard.set_dot_mode", "L5-INTERPRETER-REJECTED")]
    public void L5DistinguishesScopeDispatchFromObservedExecution(bool onCooldown, string command, string? failure)
    {
        var dir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(dir, "bard");
            Directory.CreateDirectory(Path.Combine(dir, "scripts"));

            // bard.potion 写入喝药请求并返回 Completed（派发已接受，但未触发行吟确认 -> L5-UNCONFIRMED-COMMAND）；
            // 冷却中的 mit.party.troubadour 在运行期返回 Rejected（-> L5-MITIGATION-REJECTED）；
            // 缺参的 bard.set_dot_mode 在发布期即被 ValidateJobPlanReferences 拒绝（-> L5-INTERPRETER-REJECTED）。
            var preUse = onCooldown
                ? """
                        plan.AtPhaseTime("p1", 2_000, windowMs: 1_000).UseCommand("mit.party.troubadour");
                """
                : string.Empty;

            File.WriteAllText(Path.Combine(dir, "scripts", "ScopeCheck.cs"), $$"""
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class ScopeCheckScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1", "p2");
                {{preUse}}
                        plan.OnMechanic("p2", 1002, 1, TimelineAnchor.Start, leadMs: 0, windowMs: 1_000)
                            .UseCommand("{{command}}")
                            .Confirm("troubadour", timeoutMs: 4_000, phaseBound: false);
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/ScopeCheck.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L5",
                FastSimulation = true,
            });
            if (failure is not null)
            {
                Assert.False(report.Passed);
                Assert.Contains(report.Findings, f => f.Code == failure);
                if (failure == "L5-UNCONFIRMED-COMMAND")
                    Assert.Equal(1, report.Metrics!["normal.unconfirmedCommands"]);
            }
            else
            {
                Assert.True(report.Passed, report.Summary);
                Assert.Equal(1, report.Metrics!["normal.confirmations"]);
                Assert.Equal(0, report.Metrics["normal.unconfirmedCommands"]);
            }
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void L5TracksRejectedCommandAndUndecidableLongConfirmationsFromJobScript()
    {
        var dir = CreateTempDir();
        try
        {
            var p1 = new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [
                    new TimelineEncounterEvent("p1_rw", 8_000, 1001, "Opening AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                ],
                [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.HpBelow(75f), Priority: 10)],
                []);
            var p2 = new TimelinePhase(
                "p2",
                "Phase 2",
                null,
                [],
                [
                    new TimelineEncounterEvent("p2_rw", 6_000, 1002, "Second AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p2"),
                ],
                [],
                []);

            var enc = BuildEncounter("long-confirm", 150_000, new TimelinePhaseGraph("p1", [p1, p2]));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
            var encPath = Path.Combine(dir, "long-confirm.encounter.json");
            File.WriteAllText(encPath, encJson);

            var hash = TimelineScheduleHash.Of(enc.Schedule);
            Directory.CreateDirectory(Path.Combine(dir, "scripts"));

            File.WriteAllText(Path.Combine(dir, "scripts", "LongConfirm.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class LongConfirmScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1", "p2");
                        plan.AtPhaseTime("p1", 2_000, windowMs: 1_000).UseCommand("mit.party.troubadour");
                        plan.OnMechanic("p2", 1002, 1, TimelineAnchor.Start, leadMs: 0, windowMs: 1_000)
                            .UseCommand("mit.party.troubadour");
                        plan.OnMechanic("p2", 1002, 1, TimelineAnchor.Start, leadMs: 0, windowMs: 1_000)
                            .UseCommand("mit.party.natures_minne")
                            .Confirm("troubadour", timeoutMs: 120_000, phaseBound: false);
                    }
                }
                """);
            var jobPath = Path.Combine(dir, "long-confirm.job.json");
            File.WriteAllText(jobPath, $$"""
                {
                  "schemaVersion": 4,
                  "kind": "job",
                  "acrId": "ai.bard",
                  "id": "bard-long-confirm",
                  "encounterId": "long-confirm",
                  "encounterHash": "{{hash}}",
                  "scripts": ["scripts/LongConfirm.cs"]
                }
                """);

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L5",
                FastSimulation = true,
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Code == "L5-MITIGATION-REJECTED");
            Assert.Single(report.Findings, static f => f.Severity == ValidationSeverity.Error);
            // 确认查询撞上历史裁剪：只暴露未知计数与告警，不能升级成失败或漏确认错误。
            Assert.True(report.Metrics!["normal.undecidableConfirmations"] >= 1);
            Assert.Contains(report.Findings, static f =>
                f.Code == "L5-CONFIRMATION-UNDECIDABLE" && f.Severity == ValidationSeverity.Warning);
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void L5VerifiesPhaseTimeCommandAndConfirmationAcrossSimulation()
    {
        var dir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(dir, "bard");
            Directory.CreateDirectory(Path.Combine(dir, "scripts"));

            File.WriteAllText(Path.Combine(dir, "scripts", "PhaseTimeConfirm.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class PhaseTimeConfirmScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.AtPhaseTime("p1", 3_000, windowMs: 1_000)
                            .UseCommand("mit.party.troubadour")
                            .Confirm("troubadour", timeoutMs: 4_000, phaseBound: false);
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/PhaseTimeConfirm.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L5",
                FastSimulation = true,
            });

            Assert.True(report.Passed, report.Summary);
            Assert.Equal(1, report.Metrics!["normal.confirmations"]);
            Assert.Equal(0, report.Metrics["normal.unconfirmedCommands"]);
            Assert.Equal(0, report.Metrics["normal.undecidableConfirmations"]);
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    public void L5ReportsPhaseBoundScopeExitMetric()
    {
        var dir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(dir, "bard");
            Directory.CreateDirectory(Path.Combine(dir, "scripts"));

            // phaseBound 作用域在阶段代次变化时提前结束：原因要作为 L5 轨迹指标暴露，不能混进超时或失败。
            File.WriteAllText(Path.Combine(dir, "scripts", "PhaseBoundExit.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class PhaseBoundExitScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseEnter("p1").HoldBurst(120_000, phaseBound: true);
                    }
                }
                """);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/PhaseBoundExit.cs"] }));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L5",
                FastSimulation = true,
            });

            Assert.True(report.Passed, report.Summary);
            Assert.Equal(1, report.Metrics!["normal.phaseBoundScopeExits"]);
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void L5DetectsFastKillCooldownRejectionAcrossPhases()
    {
        var tempDir = CreateTempDir();
        try
        {
            // p1 在 HP<70% 时切入 p2（正常击杀约在 95s 后切 p2，快杀在 19s 切 p2）：
            // 若 p1@5s 与 p2@5s 同时使用 90s CD 的行吟，正常轨迹可通过，快杀轨迹下 p2@5s 必被拒绝！
            var p1 = new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [
                    new TimelineEncounterEvent("p1_rw", 8_000, 1001, "P1 Raidwide", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                ],
                [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.HpBelow(70f), Priority: 10)],
                []);
            var p2 = new TimelinePhase(
                "p2",
                "Phase 2",
                null,
                [],
                [
                    new TimelineEncounterEvent("p2_rw", 8_000, 1002, "P2 Raidwide", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p2"),
                ],
                [],
                []);

            var enc = BuildEncounter("fastkill-cd", 120_000, new TimelinePhaseGraph("p1", [p1, p2]));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
            var encPath = Path.Combine(tempDir, "fastkill-cd.encounter.json");
            File.WriteAllText(encPath, encJson);

            var hash = TimelineScheduleHash.Of(enc.Schedule);
            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));
            File.WriteAllText(Path.Combine(tempDir, "scripts", "FastKillCd.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class FastKillCdScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1", "p2");
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.troubadour");
                        plan.OnMechanic("p2", 1002, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.troubadour");
                    }
                }
                """);
            var jobPath = Path.Combine(tempDir, "fastkill-cd.job.json");
            File.WriteAllText(jobPath, $$"""
                {
                  "schemaVersion": 4,
                  "kind": "job",
                  "acrId": "ai.bard",
                  "id": "bard-fastkill-cd",
                  "encounterId": "fastkill-cd",
                  "encounterHash": "{{hash}}",
                  "scripts": ["scripts/FastKillCd.cs"]
                }
                """);

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L5",
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L5 && f.Code == "L5-MITIGATION-REJECTED");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void L5DetectsBranchRegressionAndCooldownRejectionAcrossBranches()
    {
        var tempDir = CreateTempDir();
        try
        {
            var pre = new TimelinePhase(
                "pre",
                "Pre",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition("b1", TimelinePhaseTrigger.AbilityCast(101), Priority: 10),
                    new TimelinePhaseTransition("b2", TimelinePhaseTrigger.AbilityCast(102), Priority: 5),
                ],
                []);
            var b1 = new TimelinePhase(
                "b1",
                "Branch 1",
                null,
                [],
                [new TimelineEncounterEvent("b1_rw", 8_000, 1001, "B1 AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "b1")],
                [new TimelinePhaseTransition("b2", TimelinePhaseTrigger.Time(15_000), Priority: 10)],
                []);
            var b2 = new TimelinePhase(
                "b2",
                "Branch 2",
                null,
                [],
                [new TimelineEncounterEvent("b2_rw", 8_000, 1002, "B2 AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "b2")],
                [],
                []);

            var enc = BuildEncounter("branch-reg", 60_000, new TimelinePhaseGraph("pre", [pre, b1, b2]));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
            var encPath = Path.Combine(tempDir, "branch-reg.encounter.json");
            File.WriteAllText(encPath, encJson);

            var hash = TimelineScheduleHash.Of(enc.Schedule);
            Directory.CreateDirectory(Path.Combine(tempDir, "scripts"));
            File.WriteAllText(Path.Combine(tempDir, "scripts", "BranchReg.cs"), """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class BranchRegressionScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("b1", "b2");
                        plan.OnMechanic("b1", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.reprisal");
                        plan.OnMechanic("b2", 1002, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.reprisal");
                    }
                }
                """);
            var warJobJson = $$"""
                {
                  "schemaVersion": 4,
                  "kind": "job",
                  "acrId": "ai.war",
                  "id": "war-branch-reg",
                  "encounterId": "branch-reg",
                  "encounterHash": "{{hash}}",
                  "scripts": ["scripts/BranchReg.cs"]
                }
                """;
            var jobPath = Path.Combine(tempDir, "branch-reg.job.json");
            File.WriteAllText(jobPath, warJobJson);

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L5",
            });

            Assert.False(report.Passed);
            Assert.Contains(report.Findings, static f => f.Level == ValidationLevel.L5 && f.Code == "L5-MITIGATION-REJECTED");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void ValidatorCliSupportsExportCapabilitiesAndValidateSubcommandExitCodes()
    {
        var tempDir = CreateTempDir();
        try
        {
            var cliDll = ResolveValidatorCliDll();
            var capsDir = Path.Combine(tempDir, "caps");

            var (exportCode, exportOut, exportErr) = RunCli(cliDll, $"export-capabilities --out-dir \"{capsDir}\"");
            Assert.True(exportCode == 0, $"export-capabilities failed ({exportCode}): {exportOut}\n{exportErr}");
            Assert.True(File.Exists(Path.Combine(capsDir, "acr-capabilities.ai.bard.json")));
            Assert.True(File.Exists(Path.Combine(capsDir, "acr-capabilities.ai.war.json")));

            var (encPath, jobPath, jobDoc) = CreateValidPair(tempDir, "warrior");
            var reportPath = Path.Combine(tempDir, "cli-report.json");
            var (valCode, valOut, valErr) = RunCli(
                cliDll,
                $"validate --level=all --encounter \"{encPath}\" --job \"{jobPath}\" --capabilities \"{capsDir}\" --json \"{reportPath}\"");
            Assert.True(valCode == 0, $"validate failed ({valCode}): {valOut}\n{valErr}");
            Assert.True(File.Exists(reportPath));

            // 破坏哈希后 CLI validate 必须返回退出码 1。
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { EncounterHash = "deadbeef00000000" }));
            var (failCode, _, _) = RunCli(cliDll, $"validate --level=L1 --encounter \"{encPath}\" --job \"{jobPath}\"");
            Assert.Equal(1, failCode);

            // 缺失文件必须返回退出码 2。
            var (missingCode, _, _) = RunCli(cliDll, $"validate --level=L1 --encounter \"{Path.Combine(tempDir, "missing.json")}\"");
            Assert.Equal(2, missingCode);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void L4AndAllLevelsPassWithControlledCSharpScriptsIncludingCheatsheetExamples()
    {
        var tempDir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(tempDir, "bard");
            var scriptsDir = Path.Combine(tempDir, "scripts");
            Directory.CreateDirectory(scriptsDir);

            const string partyVarianceScript = """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class PartyVarianceMitigation : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1", "p2");
                        plan.DeclareFlag("varianceMinneUsed", false);
                        plan.OnPhaseFrame("p1").Run(MitigateUnevenPartyHp);
                        plan.OnPhaseFrame("p2").Run(MitigateUnevenPartyHp);
                    }

                    private static void MitigateUnevenPartyHp(in CombatFrame frame, ITimelineJobContext ctx)
                    {
                        if (ctx.GetFlag("varianceMinneUsed"))
                            return;

                        if (frame.CountInjuredParty(0.80, out var spread) >= 1 && spread >= 0.20)
                        {
                            ctx.SetFlag("varianceMinneUsed", true);
                            ctx.InvokeCommand("mit.party.natures_minne");
                            ctx.LogInfo("Triggered Nature's Minne on uneven party HP spread.");
                        }
                    }
                }
                """;

            const string debuffUtilityScript = """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class DebuffUtilityHook : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1", "p2");
                        plan.OnStatusApplied("p1", 1001, TimelineStatusScope.AnyParty, minStacks: 1, minRemainingMs: 1_500)
                            .Run(CleanseCriticalDebuff);
                        plan.OnMechanic("p1", 1001, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.troubadour")
                            .Confirm("troubadour", timeoutMs: 4_000, phaseBound: true);
                        plan.OnMechanic("p2", 1002, 1, TimelineAnchor.Impact, leadMs: 3_000, windowMs: 2_000)
                            .UseCommand("mit.party.natures_minne")
                            .Confirm("natures-minne", timeoutMs: 4_000, phaseBound: true);
                    }

                    private static void CleanseCriticalDebuff(in CombatFrame frame, ITimelineJobContext ctx)
                    {
                        ctx.InvokeCommand("util.cleanse.wardens_paean");
                    }
                }
                """;

            File.WriteAllText(Path.Combine(scriptsDir, "PartyVarianceMitigation.cs"), partyVarianceScript);
            File.WriteAllText(Path.Combine(scriptsDir, "DebuffUtilityHook.cs"), debuffUtilityScript);

            var updated = jobDoc with { Scripts = ["scripts/PartyVarianceMitigation.cs", "scripts/DebuffUtilityHook.cs"] };
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(updated));

            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "all",
            });

            Assert.True(report.Passed, report.Summary + " | " + string.Join("; ", report.Findings.Select(static f => $"{f.Code}:{f.Message}")));
            Assert.Equal(["L1", "L2", "L3", "L4", "L5"], report.Levels.Select(static l => l.Level).ToArray());
            Assert.NotNull(report.Metrics);
            Assert.Equal(2.0, report.Metrics!["l4ScriptCount"]);
            Assert.Equal(1.0, report.Metrics["l4AlcUnloaded"]);
            Assert.True(report.Metrics["l4AvgFrameMs"] < TimelineL4Validator.MaxAverageFrameMs);

            var cliDll = ResolveValidatorCliDll();
            var (cliCode, cliOut, cliErr) = RunCli(cliDll, $"validate --level=all --encounter \"{encPath}\" --job \"{jobPath}\"");
            Assert.True(cliCode == 0, $"CLI validate --level=all failed ({cliCode}): {cliOut}\n{cliErr}");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void L4RejectsForbiddenApiAndRuntimeExceptions()
    {
        var tempDir = CreateTempDir();
        try
        {
            var (encPath, jobPath, jobDoc) = CreateValidPair(tempDir, "bard");
            var scriptsDir = Path.Combine(tempDir, "scripts");
            Directory.CreateDirectory(scriptsDir);
            File.WriteAllText(jobPath, JobTimelineSerializer.Serialize(jobDoc with { Scripts = ["scripts/Bad.cs"] }));

            // 1. M2 沙箱门禁：受限的 IO/unsafe API 在 L4 被拒绝（SSEC003/SSEC001）；缺失入口类触发 L4-SCRIPT-ENTRY。
            File.WriteAllText(Path.Combine(scriptsDir, "Bad.cs"), """
                using System.IO;
                using AEAssist4.CombatRoutine.Contracts;

                public class ForbiddenApi : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseEnter("p1").Run(OnEnter);
                    }

                    private static unsafe void OnEnter(in CombatFrame f, ITimelineJobContext c)
                    {
                        _ = File.Exists("x");
                        int v = 1;
                        int* p = &v;
                        *p = 2;
                    }
                }
                """);

            var forbiddenReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L4",
            });
            Assert.False(forbiddenReport.Passed);
            Assert.Contains(forbiddenReport.Findings, static f => f.Level == ValidationLevel.L4 && f.Code == "L4-SCRIPT-COMPILE" && f.Message.Contains("SSEC003", StringComparison.Ordinal));
            Assert.Contains(forbiddenReport.Findings, static f => f.Level == ValidationLevel.L4 && f.Code == "L4-SCRIPT-COMPILE" && f.Message.Contains("SSEC001", StringComparison.Ordinal));

            File.WriteAllText(Path.Combine(scriptsDir, "Bad.cs"), """
                public sealed class MissingInterface { }
                """);

            var secReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L4",
            });
            Assert.False(secReport.Passed);
            Assert.Contains(secReport.Findings, static f => f.Level == ValidationLevel.L4 && f.Code == "L4-SCRIPT-ENTRY");

            // 2. 运行期异常触发 L4-RUNTIME-EXCEPTION。
            File.WriteAllText(Path.Combine(scriptsDir, "Bad.cs"), """
                using System;
                using AEAssist4.CombatRoutine.Contracts;

                public sealed class Bad : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseFrame("p1").Run(OnBadFrame);
                    }

                    private static void OnBadFrame(in CombatFrame f, ITimelineJobContext c)
                    {
                        throw new InvalidOperationException("bad frame");
                    }
                }
                """);

            var runtimeReport = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L4",
            });
            Assert.False(runtimeReport.Passed);
            Assert.Contains(runtimeReport.Findings, static f => f.Level == ValidationLevel.L4 && f.Code == "L4-RUNTIME-EXCEPTION");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void UwuBardBaselinePilotPassesAllFiveValidationLevels()
    {
        var encPath = RepositoryRoots.DutyEncounterPath("uwu");
        var jobPath = RepositoryRoots.DutyJobPath("uwu", "ai.bard");

        var report = TimelineValidatorRunner.Run(new ValidationRequest
        {
            EncounterPath = encPath,
            JobPath = jobPath,
            Level = "all",
        });

        Assert.True(report.Passed, report.Summary + " | " + string.Join("; ", report.Findings.Select(static f => $"{f.Level}/{f.Code}:{f.Message}")));
        Assert.Equal(["L1", "L2", "L3", "L4", "L5"], report.Levels.Select(static l => l.Level).ToArray());
        Assert.NotNull(report.Metrics);
        Assert.Equal(5.0, report.Metrics!["l4ScriptCount"]);
        Assert.Equal(1.0, report.Metrics["l4AlcUnloaded"]);
        Assert.True(report.Metrics["l4AvgFrameMs"] < TimelineL4Validator.MaxAverageFrameMs);
        Assert.True(report.Metrics["potencyRatio"] >= 0.50);
    }

    [Fact]
    public void L3ValidatesThirtyUseTwoChargeGroupWithinBudget()
    {
        var tempDir = CreateTempDir();
        try
        {
            const int phaseCount = 15;
            var phases = new List<TimelinePhase>(phaseCount);
            for (var i = 0; i < phaseCount; i++)
            {
                var transitions = i + 1 < phaseCount
                    ? new List<TimelinePhaseTransition>
                    {
                        new($"p{i + 1}", TimelinePhaseTrigger.Time(70_000), Priority: 1),
                        new($"p{i + 1}", TimelinePhaseTrigger.HpBelow(Math.Max(5f, 95f - i * 6f)), Priority: 2),
                    }
                    : [];
                var events = new List<TimelineEncounterEvent>
                {
                    new($"tb_{i}_a", 10_000, (uint)(2000 + i * 2), "Buster A", 3_000, 3_000, TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, $"p{i}"),
                    new($"tb_{i}_b", 45_000, (uint)(2001 + i * 2), "Buster B", 3_000, 3_000, TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, $"p{i}"),
                };
                phases.Add(new TimelinePhase($"p{i}", $"Phase {i}", null, [], events, transitions, []));
            }

            var enc = BuildEncounter("bench-2charge", phaseCount * 70_000L, new TimelinePhaseGraph("p0", phases));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
            var encPath = Path.Combine(tempDir, "bench-2charge.encounter.json");
            File.WriteAllText(encPath, encJson);

            var profile = JobProfileLoader.Load("whitemage");
            var jobPath = Path.Combine(tempDir, "bench-2charge.job.json");
            JobTimelineGenerator.GenerateFiles(encJson, profile, jobPath, new JobGenerationOptions { EncounterId = "bench-2charge" });

            var sw = Stopwatch.StartNew();
            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = "L3",
            });
            sw.Stop();

            Assert.True(report.Passed, string.Join("; ", report.Findings.Select(f => $"{f.Code}:{f.Message}")));
            Assert.True(sw.ElapsedMilliseconds < 2_500, $"L3 validation took {sw.ElapsedMilliseconds}ms (>= 2500ms budget).");
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    private static (string EncPath, string JobPath, JobTimelineDocument JobDoc) CreateValidPair(string dir, string profileName)
    {
        var p1 = new TimelinePhase(
            "p1",
            "Phase 1",
            null,
            [],
            [
                new TimelineEncounterEvent("p1_rw", 8_000, 1001, "Opening AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
            ],
            [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.HpBelow(75f), Priority: 10)],
            []);
        var p2 = new TimelinePhase(
            "p2",
            "Phase 2",
            null,
            [],
            [
                new TimelineEncounterEvent("p2_rw", 6_000, 1002, "Second AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p2"),
            ],
            [],
            []);

        var enc = BuildEncounter("valid-sim", 60_000, new TimelinePhaseGraph("p1", [p1, p2]));
        var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(enc);
        var encPath = Path.Combine(dir, "valid-sim.encounter.json");
        File.WriteAllText(encPath, encJson);

        var profile = JobProfileLoader.Load(profileName);
        var jobPath = Path.Combine(dir, "valid-sim.job.json");
        var (jobDoc, _) = JobTimelineGenerator.GenerateFiles(encJson, profile, jobPath, new JobGenerationOptions { EncounterId = "valid-sim" });
        return (encPath, jobPath, jobDoc);
    }

    // 只要作用域带 phaseBound，它的可满足性完全取决于配套副本轴是否真有阶段图。
    private static string PhaseBoundJobJson(string encounterId, string encounterHash, string scriptPath) => $$"""
        {"schemaVersion":4,"kind":"job","acrId":"ai.bard","id":"bard-phase-bound","encounterId":"{{encounterId}}",
         "encounterHash":"{{encounterHash}}","scripts":["{{scriptPath}}"]}
        """;

    private static string ScheduleHash(string encounterPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(encounterPath));
        return TimelineScheduleHash.Of(TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encounterPath));
    }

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
        var path = Path.Combine(Path.GetTempPath(), "ae-tl-v5-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteTempDir(string path)
    {
        if (Directory.Exists(path))
        {
            try { Directory.Delete(path, recursive: true); }
            catch { /* ignore cleanup lock */ }
        }
    }
}
