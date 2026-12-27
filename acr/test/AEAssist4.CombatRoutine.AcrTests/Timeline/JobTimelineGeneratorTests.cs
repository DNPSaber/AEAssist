using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using AEAssist.ACR.BardAI;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>
/// 职业时间轴多 <c>.cs</c> 脚手架生成器与审阅器回归测试：
/// 覆盖 7 个职业档案（诗人/机工/战士/白魔/学者/占星/贤者）、爆发停手延后判定、60s 小爆发排窗、
/// 减伤互斥组与阶段图最短路径 CD 可达性、空微阶段折叠、零 Lambda 约束、
/// <see cref="JobPlanProjector"/> 与 <see cref="TimelineInspector"/>，以及 <see cref="EncounterTimelineLoader"/> 端到端加载。
/// </summary>
public sealed class JobTimelineGeneratorTests
{
    [Fact]
    public void SkippedTailCannotFundAnotherPartyCooldown()
    {
        static TimelineEncounterEvent Hit(string id, long at, string phase, bool optional = false) =>
            new(id, at, 201, id, 3000, 3000, TimelineEncounterEventKind.Raidwide,
                TimelineDamageType.Magical, TimelineEventSeverity.High, phase, optional);
        var graph = new TimelinePhaseGraph("a", [
            new("a", null, null, [], [Hit("first", 5000, "a"), Hit("tail", 130000, "a", true)],
                [new("b", TimelinePhaseTrigger.AbilityCast(202))], []),
            new("b", null, null, [], [Hit("next", 5000, "b")], [], []),
        ]);
        var schedule = new TimelineSchedule(180000, [], [], [], [], [], graph);
        var (jobDoc, scripts) = JobTimelineGenerator.GenerateScriptFiles(
            schedule, JobProfileLoader.Load("bard"), new JobGenerationOptions { EncounterId = "fast-phase" });

        var plan = CompileAndExtract(scripts, schedule);
        var projection = JobPlanProjector.Project(schedule, plan, manifest: null, profile: null);
        Assert.Single(projection.MechanicWatches, m => m.EventId is "first" or "next" && m.DirectCommand == "mit.party.troubadour");
        Assert.Equal(jobDoc.Scripts.Count, scripts.Count);
    }

    [Theory]
    [InlineData("paladin")]
    [InlineData("warrior")]
    [InlineData("darkknight")]
    [InlineData("gunbreaker")]
    public void TankProfilesNeverGenerateTimelineInvulnerabilityCommands(string profileName)
    {
        static TimelineEncounterEvent TankBuster(string id, long at) =>
            new(id, at, 202, id, 3000, 3000, TimelineEncounterEventKind.TankBuster,
                TimelineDamageType.Physical, TimelineEventSeverity.High, "a");

        var events = Enumerable.Range(0, 8).Select(i => TankBuster($"tb{i}", 10_000 + i * 2_000)).ToArray();
        var graph = new TimelinePhaseGraph("a", [
            new("a", null, null, [], events, [], []),
        ]);
        var schedule = new TimelineSchedule(120_000, [], [], [], [], [], graph);
        var (_, scripts) = JobTimelineGenerator.GenerateScriptFiles(
            schedule, JobProfileLoader.Load(profileName), new JobGenerationOptions { EncounterId = "invuln" });

        Assert.DoesNotContain(scripts, static script =>
            script.Content.Contains("UseCommand(\"mit.self.hallowed_ground\")", StringComparison.Ordinal)
            || script.Content.Contains("UseCommand(\"mit.self.holmgang\")", StringComparison.Ordinal)
            || script.Content.Contains("UseCommand(\"mit.self.superbolide\")", StringComparison.Ordinal)
            || script.Content.Contains("UseCommand(\"mit.self.living_dead\")", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("bard")]
    [InlineData("machinist")]
    [InlineData("warrior")]
    [InlineData("whitemage")]
    [InlineData("scholar")]
    [InlineData("astrologian")]
    [InlineData("sage")]
    public void AllSevenProfilesGenerateValidJobTimelinesAndMatchRealAcrCommands(string profileName)
    {
        var profile = JobProfileLoader.Load(profileName);
        var (expectedCommands, expectedActions) = GetRealAcrManifest(profile.AcrId);

        foreach (var mit in profile.MitigationProfile)
        {
            Assert.Contains(mit.Command, expectedCommands);
            Assert.Contains(mit.ActionKey, expectedActions);
        }

        var encounterResult = CreateRichEncounter();
        var encounterJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(encounterResult);
        TimelineDocumentValidator.Validate(encounterJson, "rich.encounter.json", requireAcrId: false);

        var (jobDoc, scripts) = JobTimelineGenerator.GenerateScriptFilesFromEncounterJson(
            encounterJson,
            profile,
            new JobGenerationOptions { ObservedBurstCastMs = [5_000L, 145_000L] },
            "rich.encounter.json");

        var jobJson = JobTimelineSerializer.Serialize(jobDoc);

        // 1. 必须通过共享 schema v4 校验器（requireAcrId: true），且脚手架脚本无任何内联 Lambda。
        TimelineDocumentValidator.Validate(jobJson, $"{profileName}.job.json", requireAcrId: true);
        Assert.NotEmpty(jobDoc.Scripts);
        Assert.Equal(jobDoc.Scripts.Count, scripts.Count);
        Assert.All(scripts, s => Assert.DoesNotContain("=>", s.Content, StringComparison.Ordinal));

        // 2. 必须通过脚本编译 + TimelineScriptPlanExtractor 提取 + JobPlanProjector 投影。
        var plan = CompileAndExtract(scripts, encounterResult.Schedule);
        var projection = JobPlanProjector.Project(encounterResult.Schedule, plan, manifest: null, profile: profile, encounterId: jobDoc.EncounterId, encounterHash: jobDoc.EncounterHash, acrId: profile.AcrId);
        Assert.NotEmpty(projection.BurstWindows);
        Assert.NotEmpty(plan.ProjectedBurstWindows);

        // 3. 校验引用一致性（经宿主 EncounterTimelineLoader 双文件 + scripts/*.cs 布局端到端加载校验）。
        var tempRoot = Path.Combine(Path.GetTempPath(), "ae-tl-e2e-" + Guid.NewGuid().ToString("N"));
        try
        {
            var encDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(tempRoot), "encounters", "default");
            var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(tempRoot), "jobs", "default", profile.AcrId);
            Directory.CreateDirectory(encDir);
            Directory.CreateDirectory(jobDir);
            File.WriteAllText(Path.Combine(encDir, $"{encounterResult.EncounterId}.encounter.json"), encounterJson);
            var jobFilePath = Path.Combine(jobDir, $"{encounterResult.EncounterId}.job.json");
            var (_, written) = JobTimelineGenerator.GenerateFiles(
                encounterJson,
                profile,
                jobFilePath,
                new JobGenerationOptions { ObservedBurstCastMs = [5_000L, 145_000L] },
                "rich.encounter.json");
            Assert.True(written.Count >= 2);
            TimelinePackTestFixture.EnsureIndex(tempRoot);

            var loader = new EncounterTimelineLoader();
            var candidates = loader.FindCandidates(tempRoot, 1228, profile.AcrId);
            var candidate = Assert.Single(candidates);

            var mutationKeys = new HashSet<string>([FrameworkBurst.Enable, FrameworkBurst.Disable], StringComparer.Ordinal);
            var loaded = loader.Load(
                candidate.FilePath,
                PackageSessionKey.Create(profile.AcrId),
                mutationKeys,
                expectedCommands,
                new HashSet<string>(StringComparer.Ordinal),
                expectedActions,
                new HashSet<string>(StringComparer.Ordinal));

            Assert.True(loaded.Outcome == EncounterTimelineLoadOutcome.Loaded, loaded.Diagnostic);
            Assert.NotNull(loaded.Publication);
            Assert.NotNull(loaded.Publication!.Schedule);
            Assert.NotNull(loaded.Publication.JobPlan);
            Assert.NotNull(loaded.Publication.CompiledScript);
            loaded.Publication.CompiledScript!.Dispose();
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void DelaysBurstAcrossDowntimeWhenTotalBurstCountIsPreserved()
    {
        var profile = JobProfileLoader.Load("bard");
        // 战斗长 300s，循环 120s：正常第 2 轮爆发在 125s，正好撞上 [120s, 140s) 停手窗口；
        // 延后到 140s（总爆发仍为 5s, 140s, 260s 共 3 轮，不减少次数）-> 必须发射 HoldBurstWindow + AllowBurstWindow！
        var schedule = new TimelineSchedule(
            300_000,
            [new TimelineSegment(120_000, 140_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            []);

        var (jobDoc, scripts) = JobTimelineGenerator.GenerateScriptFiles(schedule, profile, new JobGenerationOptions
        {
            EncounterId = "downtime-hold",
            FastKillDurationMs = 285_000,
            MedianKillDurationMs = 295_000,
        });

        var plan = CompileAndExtract(scripts, schedule);
        Assert.Contains(plan.PhaseBurstWindows, w => w.Mode == TimelineBurstMode.Forbidden && w.StartMs == 120_000 && w.EndMs == 140_000);
        Assert.Contains(plan.PhaseBurstWindows, w => w.Mode == TimelineBurstMode.Allowed && w.StartMs == 140_000);

        var jobJson = JobTimelineSerializer.Serialize(jobDoc);
        TimelineDocumentValidator.Validate(jobJson, "hold.job.json", requireAcrId: true);
        Assert.Contains(plan.ProjectedBurstWindows, b => b.Mode == TimelineBurstMode.Forbidden && b.StartMs == 120_000);
    }

    [Fact]
    public void SixtySecondJobsKeepTheOneHundredTwentySecondMainCycleAndPlaceMiniBurstsInBetween()
    {
        // 三个 60s 小爆发职业（武士/骑士/战士）的主循环仍是 120s，60s 只是两次主爆发之间的小开窗。
        foreach (var name in new[] { "samurai", "paladin", "warrior" })
        {
            var profile = JobProfileLoader.Load(name);
            Assert.Equal(120_000L, profile.BurstProfile.CycleMs);
            Assert.Equal(60_000L, profile.BurstProfile.MinorCycleMs);

            var schedule = new TimelineSchedule(300_000, [], [], [], []);
            var (jobDoc, scripts) = JobTimelineGenerator.GenerateScriptFiles(schedule, profile, new JobGenerationOptions
            {
                EncounterId = "mini-burst",
                FastKillDurationMs = 300_000,
                MedianKillDurationMs = 300_000,
            });

            var plan = CompileAndExtract(scripts, schedule);
            var allowed = plan.PhaseBurstWindows.Where(static w => w.Mode == TimelineBurstMode.Allowed).OrderBy(static w => w.StartMs).ToList();
            Assert.True(allowed.Count >= 4, $"{name}: expected main + mini burst windows, got {allowed.Count}");

            // 主/小爆发窗均按 60s 交替排布，有序且互不重叠。
            Assert.Contains(allowed, w => w.StartMs == 5_000);
            Assert.Contains(allowed, w => w.StartMs == 65_000);
            Assert.Contains(allowed, w => w.StartMs == 125_000);
            for (var index = 1; index < allowed.Count; index++)
            {
                Assert.True(allowed[index].StartMs >= allowed[index - 1].EndMs,
                    $"{name}: overlapping burst windows [{allowed[index - 1].StartMs},{allowed[index - 1].EndMs}) and [{allowed[index].StartMs},{allowed[index].EndMs})");
            }

            TimelineDocumentValidator.Validate(JobTimelineSerializer.Serialize(jobDoc), $"{name}-mini.job.json", requireAcrId: true);
        }
    }

    [Fact]
    public void EnforcesWarriorExclusivityGroupBranchCooldownReachabilityAndMicroPhaseFolding()
    {
        var warrior = JobProfileLoader.Load("warrior");
        var bard = JobProfileLoader.Load("bard");

        // 场景 A：战士在 t=30s 遇死刑并开了个人减伤，紧接着 t=32s 全屏团伤：
        // Shake It Off 与个人减伤同属 war-shake-personal 互斥组，不得在重叠窗口同时排出！
        var p1 = new TimelinePhase(
            "p1",
            "Main",
            null,
            [],
            [
                new TimelineEncounterEvent("tb1", 30_000, 1001, "Buster", 3000, 3000, TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, "p1"),
                new TimelineEncounterEvent("rw1", 32_000, 1002, "Raidwide", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
            ],
            [],
            []);
        var warSchedule = new TimelineSchedule(120_000, [], [], [], [], [], new TimelinePhaseGraph("p1", [p1]));
        var (_, warScripts) = JobTimelineGenerator.GenerateScriptFiles(warSchedule, warrior, new JobGenerationOptions { EncounterId = "war-excl" });
        var warPlan = CompileAndExtract(warScripts, warSchedule);
        var warProjection = JobPlanProjector.Project(warSchedule, warPlan, manifest: null, profile: warrior);

        var tbMit = warProjection.MechanicWatches.FirstOrDefault(m => m.EventId == "tb1");
        var rwMit = warProjection.MechanicWatches.FirstOrDefault(m => m.EventId == "rw1");
        Assert.NotNull(tbMit);
        Assert.NotNull(rwMit);
        Assert.NotEqual("mit.party.shake_it_off", rwMit!.DirectCommand);

        // 场景 B：互斥分支（Fire / Ice）均可用同一 90s 减伤，且空微阶段 wind-end 自动折叠进前驱阶段脚本。
        var branchPre = new TimelinePhase("pre", "Pre", null, [], [],
            [
                new("b1", TimelinePhaseTrigger.AbilityCast(101), 10),
                new("b2", TimelinePhaseTrigger.AbilityCast(102), 10),
            ], []);
        var branch1 = new TimelinePhase("b1", "Fire", null, [],
            [new("b1_rw", 5_000, 201, "Fire RW", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "b1")],
            [new("wind-end", TimelinePhaseTrigger.Time(10_000), 10)], []);
        var microEnd = new TimelinePhase("wind-end", "Wind End", null, [new(0, 5_000, TimelineWindowFlags.Untargetable)], [], [], []);
        var branch2 = new TimelinePhase("b2", "Ice", null, [],
            [new("b2_rw", 5_000, 202, "Ice RW", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "b2")], [], []);

        var branchSchedule = new TimelineSchedule(120_000, [], [], [], [], [], new TimelinePhaseGraph("pre", [branchPre, branch1, microEnd, branch2]));
        var (brdBranchDoc, brdBranchScripts) = JobTimelineGenerator.GenerateScriptFiles(branchSchedule, bard, new JobGenerationOptions { EncounterId = "branches" });
        // pre, b1(+wind-end folded), b2 => 3 个脚本，microEnd 被折叠进 b1。
        Assert.Equal(3, brdBranchDoc.Scripts.Count);

        var brdBranchPlan = CompileAndExtract(brdBranchScripts, branchSchedule);
        var brdBranchProj = JobPlanProjector.Project(branchSchedule, brdBranchPlan, manifest: null, profile: bard);
        var b1Script = Assert.Single(brdBranchProj.Scripts, s => s.DeclaredPhases.Contains("b1"));
        Assert.Contains("wind-end", b1Script.DeclaredPhases);

        var b1Mit = Assert.Single(brdBranchProj.MechanicWatches, m => m.EventId == "b1_rw");
        var b2Mit = Assert.Single(brdBranchProj.MechanicWatches, m => m.EventId == "b2_rw");
        Assert.Equal("mit.party.troubadour", b1Mit.DirectCommand);
        Assert.Equal("mit.party.troubadour", b2Mit.DirectCommand);

        // 乱序池：pool_a 与 pool_b 互可达且各仅 15s，Troubadour (90s CD) 不能在两边重复使用。
        var hub = new TimelinePhase("hub", "Hub", null, [], [],
            [
                new("pa", TimelinePhaseTrigger.AbilityCast(301), 10),
                new("pb", TimelinePhaseTrigger.AbilityCast(302), 10),
                new("pc", TimelinePhaseTrigger.All([TimelinePhaseTrigger.Variable("done_pa", "true"), TimelinePhaseTrigger.Variable("done_pb", "true")]), 20),
            ], [], reentrant: true);
        var pa = new TimelinePhase("pa", "Pool A", null, [],
            [new("pa_rw", 10_000, 301, "A RW", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "pa")],
            [new("pb", TimelinePhaseTrigger.AbilityCast(302), 10), new("hub", TimelinePhaseTrigger.Time(15_000), 5)], []);
        var pb = new TimelinePhase("pb", "Pool B", null, [],
            [new("pb_rw", 10_000, 302, "B RW", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "pb")],
            [new("pa", TimelinePhaseTrigger.AbilityCast(301), 10), new("hub", TimelinePhaseTrigger.Time(15_000), 5)], []);
        var pc = new TimelinePhase("pc", "Converge", null, [], [], [], []);

        var poolSchedule = new TimelineSchedule(120_000, [], [], [], [], [], new TimelinePhaseGraph("hub", [hub, pa, pb, pc]));
        var (_, brdPoolScripts) = JobTimelineGenerator.GenerateScriptFiles(poolSchedule, bard, new JobGenerationOptions { EncounterId = "pool" });
        var brdPoolPlan = CompileAndExtract(brdPoolScripts, poolSchedule);
        var brdPoolProj = JobPlanProjector.Project(poolSchedule, brdPoolPlan, manifest: null, profile: bard);

        var paMit = Assert.Single(brdPoolProj.MechanicWatches, m => m.EventId == "pa_rw");
        var pbMit = Assert.Single(brdPoolProj.MechanicWatches, m => m.EventId == "pb_rw");
        Assert.NotEqual(paMit.DirectCommand, pbMit.DirectCommand);
    }

    [Fact]
    public void InspectorOutputsMarkdownTablesWithScriptsSpansCdMarginAndUncoveredHighSeverityWarnings()
    {
        var profile = JobProfileLoader.Load("bard");
        var p1 = new TimelinePhase(
            "p1",
            "Main",
            null,
            [new TimelinePhaseScript(60_000, 10_000, TimelineWindowFlags.Untargetable)],
            [
                new TimelineEncounterEvent("ev1", 15_000, 101, "Opening AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                new TimelineEncounterEvent("ev2", 25_000, 102, "Second AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                new TimelineEncounterEvent("ev3", 130_000, 103, "Late AoE", 3000, 3000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
            ],
            [],
            []);
        var schedule = new TimelineSchedule(180_000, [], [], [], [], [], new TimelinePhaseGraph("p1", [p1]));
        var (jobDoc, scripts) = JobTimelineGenerator.GenerateScriptFiles(schedule, profile, new JobGenerationOptions { EncounterId = "inspect-test" });

        // 仅保留 ev1/ev2 脚本覆盖，让 ev3 保持未覆盖高危 Raidwide。
        const string trimmedSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TimelineScripts;

            public sealed class P01_P1Script : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnMechanic("p1", "ev1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                        .UseCommand("mit.party.troubadour")
                        .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
                    plan.OnMechanic("p1", "ev2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                        .UseCommand("mit.party.natures_minne")
                        .Confirm("natures_minne", timeoutMs: 4000, phaseBound: true);
                }
            }
            """;
        var trimmedScripts = new List<(string RelativePath, string Content)> { (scripts[0].RelativePath, trimmedSource) };
        var plan = CompileAndExtract(trimmedScripts, schedule);

        var markdown = TimelineInspector.Inspect(schedule, jobDoc, profile, "inspect-test", compiledPlan: plan);

        Assert.Contains("## Scripts & Owned Phases", markdown, StringComparison.Ordinal);
        Assert.Contains("## Phase `p1 (Main)`", markdown, StringComparison.Ordinal);
        Assert.Contains("| Local Offset | Ref Abs Time | Mechanic | Kind / DamageType / Severity |", markdown, StringComparison.Ordinal);
        Assert.Contains("Opening AoE", markdown, StringComparison.Ordinal);
        Assert.Contains("scripts/", markdown, StringComparison.Ordinal);
        Assert.Contains("Uncovered High Raidwide", markdown, StringComparison.Ordinal);
        Assert.Contains("## Warnings", markdown, StringComparison.Ordinal);
    }

    private static TimelineCompiledJobPlan CompileAndExtract(
        IReadOnlyList<(string RelativePath, string Content)> scripts,
        TimelineSchedule? schedule)
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae-jtg-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var sources = scripts
                .Select(static s => new TimelineScriptSource(s.RelativePath, s.RelativePath, s.Content))
                .ToArray();
            var compile = TimelineScriptCompiler.CompileOrLoadFromCache(sources, cacheDir, bypassCache: true);
            Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
            var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
            Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
            compile.Compiled!.Dispose();
            return extraction.Plan!;
        }
        finally
        {
            if (Directory.Exists(cacheDir))
            {
                try { Directory.Delete(cacheDir, recursive: true); }
                catch { }
            }
        }
    }

    private static EncounterGenerationResult CreateRichEncounter()
    {
        var p1 = new TimelinePhase(
            "p1",
            "Phase 1",
            null,
            [new TimelinePhaseScript(120_000, 15_000, TimelineWindowFlags.Untargetable)],
            [
                new TimelineEncounterEvent("p1_rw1", 15_000, 10001, "Opening Raidwide", 4000, 4000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                new TimelineEncounterEvent("p1_tb1", 30_000, 10002, "Tank Buster", 3000, 3000, TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, "p1"),
                new TimelineEncounterEvent("p1_kb1", 45_000, 10003, "Gale Push", 4000, 4000, TimelineEncounterEventKind.Knockback, TimelineDamageType.Magical, TimelineEventSeverity.Medium, "p1"),
                new TimelineEncounterEvent("p1_mh1", 150_000, 10004, "Multi Stack", 4000, 4000, TimelineEncounterEventKind.MultiHit, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
            ],
            [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.HpBelow(70f), Priority: 10)],
            [new TimelinePhaseSyncPoint(15_000, 3000, 3000, TimelinePhaseTrigger.AbilityCast(10001))]);

        var p2 = new TimelinePhase(
            "p2",
            "Phase 2",
            null,
            [],
            [
                new TimelineEncounterEvent("p2_bleed", 20_000, 20001, "Toxic Bleed", 3000, 3000, TimelineEncounterEventKind.Bleed, TimelineDamageType.Darkness, TimelineEventSeverity.High, "p2"),
            ],
            [],
            []);

        var schedule = new TimelineSchedule(
            300_000,
            [new TimelineSegment(120_000, 135_000, TimelineWindowFlags.Untargetable)],
            [],
            [new TimelineTarget("boss", 19287, TimelineTargetRole.Focus, 0, null, [], 54321, "Synthetic Boss")],
            [],
            [],
            new TimelinePhaseGraph("p1", [p1, p2]));

        return new EncounterGenerationResult(
            "rich-encounter",
            "Rich Synthetic Encounter",
            1228,
            992,
            101,
            73,
            "7.5",
            schedule,
            [],
            []);
    }

    private static (HashSet<string> Commands, HashSet<string> Actions) GetRealAcrManifest(string acrId)
    {
        if (acrId == "ai.bard")
        {
            var bardRotation = new BardAiRotationEntry().Create();
            var info = new RotationInfo(new RotationId("ai.bard"), "Bard", "AEAssist4", [JobId.Bard]);
            return ExtractManifest(info, bardRotation);
        }

        var folder = acrId switch
        {
            "ai.mch" => "MachinistAI",
            "ai.war" => "WarriorAI",
            "ai.whm" => "WhiteMageAI",
            "ai.sch" => "ScholarAI",
            "ai.ast" => "AstrologianAI",
            "ai.sge" => "SageAI",
            _ => throw new ArgumentOutOfRangeException(nameof(acrId), acrId, null),
        };

        var dllPath = FindBuiltAcrDll(folder);
        var alc = new AcrManifestLoadContext(Path.GetDirectoryName(dllPath)!);
        try
        {
            var asm = alc.LoadFromAssemblyPath(dllPath);
            var pkgType = asm.GetTypes().Single(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract);
            var pkg = (IRoutinePackage)Activator.CreateInstance(pkgType)!;
            var info = pkg.GetRotations().Single(r => r.RotationId.Value == acrId);
            var rotation = pkg.CreateRotation(info.RotationId);
            return ExtractManifest(info, rotation);
        }
        finally
        {
            alc.Unload();
        }
    }

    private static (HashSet<string> Commands, HashSet<string> Actions) ExtractManifest(RotationInfo info, Rotation rotation)
    {
        var manifest = AcrCapabilityManifest.FromRotation(info, rotation);
        return (
            new HashSet<string>(manifest.CommandNames, StringComparer.Ordinal),
            new HashSet<string>(manifest.ActionKeys, StringComparer.Ordinal));
    }

    private static string FindBuiltAcrDll(string folder)
    {
#if DEBUG
        var configs = new[] { "Debug", "Release" };
#else
        var configs = new[] { "Release", "Debug" };
#endif
        var cursor = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !string.IsNullOrEmpty(cursor); i++)
        {
            foreach (var config in configs)
            {
                var candidate = Path.Combine(cursor, "Output", config, "ACR", folder, folder + ".dll");
                if (File.Exists(candidate))
                    return candidate;
            }
            cursor = Path.GetDirectoryName(cursor);
        }

        throw new FileNotFoundException($"Built ACR assembly not found for '{folder}'.");
    }

    private sealed class AcrManifestLoadContext(string acrDir) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            foreach (var loaded in Default.Assemblies)
            {
                if (string.Equals(loaded.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase))
                    return loaded;
            }

            var candidate = Path.Combine(acrDir, assemblyName.Name + ".dll");
            if (File.Exists(candidate))
                return LoadFromAssemblyPath(candidate);

            return null;
        }
    }
}
