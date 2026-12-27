using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 时间轴热重载、诊断展示、实测复盘缓冲、<see cref="RotationLoadState.Failed"/> 拒载诊断及本地化键对称性回归测试。
/// </summary>
public sealed class TimelineHotReloadAndRecapTests
{
    private const uint TestTerritoryId = 1228;

    private const string ThrowingScriptSource = """
        using System;
        using AEAssist4.CombatRoutine.Contracts;

        namespace TestHotReloadScripts;

        public sealed class FaultyRecapScript : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("p1", "p2");
                plan.OnPhaseEnter("p1").ApplyMutation("burst.off");
                plan.OnPhaseEnter("p1").UseCommand("cmd1");
                plan.OnPhaseEnter("p1").UseHotkey("hk.valid");
                plan.OnPhaseEnter("p1").UseHotkey("hk.broken_req");
                plan.OnPhaseFrame("p2").Run(ThrowOnP2Frame);
            }

            private static void ThrowOnP2Frame(in CombatFrame frame, ITimelineJobContext context)
                => throw new InvalidOperationException("simulated script frame failure");
        }
        """;

    [Fact]
    public async Task ReloadTimelineReloadsModifiedFilesAndRecoversFromInvalidJson()
    {
        using var dir = new TemporaryDirectory();
        var (encounterPath, encounterHash) = WriteEncounterFile(dir.Path, "m2s");
        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "jobs", TestTerritoryId.ToString(), "bard");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);

        File.WriteAllText(Path.Combine(scriptsDir, "Cmd1.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace TestHotReloadScripts;
            public sealed class Cmd1Script : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseEnter("p1").UseCommand("cmd1");
                }
            }
            """);

        var jobPath = WriteJobFile(
            dir.Path,
            "m2s.job.json",
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/Cmd1.cs" ]
            }
            """);

        Assert.True(File.Exists(encounterPath));
        await using var harness = await CreateTimelineServiceHarnessAsync(dir.Path);

        // 首帧加载有效时间轴并派发 cmd1。
        harness.StepFrame(inCombat: true, combatElapsedMs: 100);
        Assert.Equal("m2s", harness.Service.TimelineStatus.ActiveName);
        Assert.Equal(jobPath, harness.Service.TimelineStatus.ActiveFilePath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, harness.Service.TimelineStatus.LoadOutcome);
        Assert.Null(harness.Service.TimelineStatus.LastDiagnostic);
        Assert.Contains(harness.Dispatcher.Dispatched, static d => d.Name == "cmd1");

        // 磁盘上改成非法字段/校验错误 JSON：不点重载时仍沿用旧轴；调用 ReloadTimeline 后下一帧暴露 InvalidJson 诊断。
        File.WriteAllText(
            jobPath,
            """
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "bad-hash-value",
              "scripts": [ "scripts/Cmd1.cs" ]
            }
            """);
        TimelinePackTestFixture.EnsureIndex(dir.Path);
        harness.Dispatcher.Dispatched.Clear();
        harness.StepFrame(inCombat: true, combatElapsedMs: 200);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, harness.Service.TimelineStatus.LoadOutcome);

        harness.Service.ReloadTimeline();
        harness.StepFrame(inCombat: true, combatElapsedMs: 300);
        Assert.Null(harness.Service.TimelineStatus.ActiveName);
        Assert.Equal(jobPath, harness.Service.TimelineStatus.ActiveFilePath);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidJson, harness.Service.TimelineStatus.LoadOutcome);
        Assert.False(string.IsNullOrWhiteSpace(harness.Service.TimelineStatus.LastDiagnostic));

        // 修复为合法 JSON（脚本改为 cmd2）并再次 ReloadTimeline：恢复为 Loaded 且 LastDiagnostic 清空。
        File.WriteAllText(Path.Combine(scriptsDir, "Cmd2.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace TestHotReloadScripts;
            public sealed class Cmd2Script : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseEnter("p1").UseCommand("cmd2");
                }
            }
            """);
        WriteJobFile(
            dir.Path,
            "m2s.job.json",
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/Cmd2.cs" ]
            }
            """);

        harness.Service.ReloadTimeline();
        harness.StepFrame(inCombat: true, combatElapsedMs: 400);
        Assert.Equal("m2s", harness.Service.TimelineStatus.ActiveName);
        Assert.Equal(jobPath, harness.Service.TimelineStatus.ActiveFilePath);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, harness.Service.TimelineStatus.LoadOutcome);
        Assert.Null(harness.Service.TimelineStatus.LastDiagnostic);
        Assert.Contains(harness.Dispatcher.Dispatched, static d => d.Name == "cmd2");
    }

    [Fact]
    public async Task InvalidReferenceSetsLoadOutcomeAndNonEmptyDiagnostic()
    {
        using var dir = new TemporaryDirectory();
        var (_, encounterHash) = WriteEncounterFile(dir.Path, "m2s");
        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "jobs", TestTerritoryId.ToString(), "bard");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "BrokenRef.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace TestHotReloadScripts;
            public sealed class BrokenRefScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseEnter("p1").UseCommand("undeclared.command");
                }
            }
            """);

        var jobPath = WriteJobFile(
            dir.Path,
            "broken-ref.job.json",
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/BrokenRef.cs" ]
            }
            """);

        await using var harness = await CreateTimelineServiceHarnessAsync(dir.Path);
        harness.StepFrame(inCombat: true, combatElapsedMs: 50);

        var status = harness.Service.TimelineStatus;
        Assert.Null(status.ActiveName);
        Assert.Equal(jobPath, status.ActiveFilePath);
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidReference, status.LoadOutcome);
        Assert.False(string.IsNullOrWhiteSpace(status.LastDiagnostic));
        Assert.Contains("undeclared.command", status.LastDiagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void FightRecapTrackerPreservesChronologicalOrderWithinCapacityAndBuildsMarkdown()
    {
        var tracker = new TimelineFightRecapTracker(capacity: 3);
        tracker.Reset("m2s", "bard", TestTerritoryId);

        tracker.RecordPhaseTransition(0, null, "p1");
        tracker.RecordActionDispatched(100, "p1", "mutation", "burst.on");
        tracker.RecordActionDropped(200, "p1", "hk.missing", "unresolved-request-template");
        tracker.RecordScriptTripped(300, "p2", "consecutive exceptions (3)");

        // 容量 3 挤掉最早的 PhaseTransition(0)，保留后 3 条按时间顺序排列。
        Assert.Equal(3, tracker.Count);
        var status = new TimelineRuntimeStatus(
            "m2s",
            "C:\\Timelines\\m2s.job.json",
            EncounterTimelineLoadOutcome.Loaded,
            null,
            "p2",
            100,
            TimelineScriptRuntimeState.Tripped,
            "consecutive exceptions (3)",
            "C:\\Timelines",
            tracker.Count);

        var markdown = tracker.BuildMarkdownSummary(status);
        Assert.Contains("# Timeline Fight Recap", markdown, StringComparison.Ordinal);
        Assert.Contains("- Timeline: m2s", markdown, StringComparison.Ordinal);
        Assert.Contains("- ACR: bard", markdown, StringComparison.Ordinal);
        Assert.Contains("- Territory: 1228", markdown, StringComparison.Ordinal);
        Assert.Contains("- ScriptState: Tripped (consecutive exceptions (3))", markdown, StringComparison.Ordinal);

        var i1 = markdown.IndexOf("100 | ActionDispatched | p1 | burst.on | mutation", StringComparison.Ordinal);
        var i2 = markdown.IndexOf("200 | ActionDropped | p1 | hk.missing | unresolved-request-template", StringComparison.Ordinal);
        var i3 = markdown.IndexOf("300 | ScriptTripped | p2 | script | consecutive exceptions (3)", StringComparison.Ordinal);
        Assert.True(i1 >= 0 && i2 > i1 && i3 > i2, markdown);

        tracker.Reset("m2s", "bard", TestTerritoryId);
        Assert.Equal(0, tracker.Count);
        Assert.Contains("_No events recorded._", tracker.BuildMarkdownSummary(status with { RecapEventCount = 0 }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ServiceRecapCapturesPhaseActionDropAndScriptTripAndResetsOnNewFight()
    {
        using var dir = new TemporaryDirectory();
        var (_, encounterHash) = WriteEncounterFile(dir.Path, "m2s");

        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "jobs", "1228", "bard");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "Faulty.cs"), ThrowingScriptSource);

        WriteJobFile(
            dir.Path,
            "m2s.job.json",
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/Faulty.cs" ]
            }
            """);

        await using var harness = await CreateTimelineServiceHarnessAsync(dir.Path);

        // 第 1-5 帧推进战斗：第 1 帧进入 p1 并派发 setting/command/hotkey/丢弃坏热键；
        // 第 3-5 帧转入 p2 后连续 3 次 ThrowOnP2Frame 异常触发熔断。
        harness.StepFrame(inCombat: true, combatElapsedMs: 50);
        harness.StepFrame(inCombat: true, combatElapsedMs: 150);
        harness.StepFrame(inCombat: true, combatElapsedMs: 300);
        harness.StepFrame(inCombat: true, combatElapsedMs: 400);
        harness.StepFrame(inCombat: true, combatElapsedMs: 500);

        var status = harness.Service.TimelineStatus;
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, status.LoadOutcome);
        Assert.Equal("p2", status.CurrentPhaseId);
        Assert.Equal(TimelineScriptRuntimeState.Tripped, status.ScriptState);
        Assert.False(string.IsNullOrWhiteSpace(status.ScriptTripReason));
        Assert.True(status.RecapEventCount >= 7);

        var markdown = harness.Service.BuildTimelineRecapMarkdown();
        Assert.Contains("PhaseTransition | p1 | - | p1", markdown, StringComparison.Ordinal);
        Assert.Contains("ActionDispatched | p1 | burst.off | mutation", markdown, StringComparison.Ordinal);
        Assert.Contains("ActionDispatched | p1 | cmd1 | command", markdown, StringComparison.Ordinal);
        Assert.Contains("ActionDispatched | p1 | hk.valid | hotkey", markdown, StringComparison.Ordinal);
        Assert.Contains("ActionDropped | p1 | hk.broken_req | unresolved-request-template", markdown, StringComparison.Ordinal);
        Assert.Contains("PhaseTransition | p2 | p1 | p2", markdown, StringComparison.Ordinal);
        Assert.Contains("ScriptTripped | p2 | script |", markdown, StringComparison.Ordinal);

        // 脱战（RunGeneration 递增）清空旧场次复盘；再次开战从零开始记录新场次。
        harness.StepFrame(inCombat: false, combatElapsedMs: 0);
        Assert.Equal(0, harness.Service.TimelineStatus.RecapEventCount);

        harness.StepFrame(inCombat: true, combatElapsedMs: 0);
        Assert.True(harness.Service.TimelineStatus.RecapEventCount >= 1);
    }

    [Fact]
    public void RotationManagerSnapshotExposesFailedLoadRecordForBrokenAcrFolder()
    {
        using var dir = new TemporaryDirectory();
        var pluginDir = Path.Combine(dir.Path, "bin", "plugin");
        Directory.CreateDirectory(pluginDir);
        var pluginInterface = CreatePluginInterface(new FileInfo(Path.Combine(pluginDir, "AEAssist4.dll")), Path.Combine(dir.Path, "config"));
        var (manager, services) = CreateRotationManager(pluginInterface);
        using var _servicesScope = services;
        using var _managerScope = manager;

        // 构造一个缺少入口程序集 DLL 的损坏 ACR 目录。
        var brokenDir = Path.Combine(manager.AcrRootDirectory, "BrokenAcr");
        Directory.CreateDirectory(brokenDir);

        manager.ReloadAll();

        var record = Assert.Single(manager.Snapshot.Records, static r => r.FolderName == "BrokenAcr");
        Assert.Equal(RotationLoadState.Failed, record.State);
        Assert.Equal(PackageResultReason.PrepareFailed, record.Reason);
        Assert.False(string.IsNullOrWhiteSpace(record.Message));
    }

    [Fact]
    [Trait("suite", "slow")]
    public async Task AsyncScriptCompilationMountsPlanAndBurstWindowsWithoutBlockingEncounterSchedule()
    {
        using var dir = new TemporaryDirectory();
        var (_, encounterHash) = WriteEncounterFile(dir.Path, "m2s");

        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "jobs", TestTerritoryId.ToString(), "bard");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);

        const string sampleScript = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestHotReloadScripts;

            public sealed class DeferredMountScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.AllowBurstWindow("p1", 1000, 15000);
                    plan.OnPhaseFrame("p1").Run(InvokeCmd2Once);
                }

                private static void InvokeCmd2Once(in CombatFrame frame, ITimelineJobContext context)
                {
                    if (frame.Encounter.CombatElapsedMs >= 150)
                        context.InvokeCommand("cmd2");
                }
            }
            """;
        File.WriteAllText(Path.Combine(scriptsDir, "Deferred.cs"), sampleScript);

        WriteJobFile(
            dir.Path,
            "m2s.job.json",
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/Deferred.cs" ]
            }
            """);

        var frameworkDispatcher = new FrameworkDispatcher();
        frameworkDispatcher.MarkFrameworkThread();

        await using var harness = await CreateTimelineServiceHarnessAsync(dir.Path, frameworkDispatcher);

        // 首帧副本时间轴快照立即可用，不阻塞等待冷 Roslyn 编译；脚本此时尚未挂载。
        harness.StepFrame(inCombat: true, combatElapsedMs: 50);
        Assert.Equal("m2s", harness.Service.TimelineStatus.ActiveName);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, harness.Service.TimelineStatus.LoadOutcome);
        Assert.Equal(TimelineScriptRuntimeState.None, harness.Service.TimelineStatus.ScriptState);
        Assert.NotNull(harness.TimelineSnapshot.Current);
        Assert.Empty(harness.TimelineSnapshot.Current!.BurstWindows);
        Assert.DoesNotContain(harness.Dispatcher.Dispatched, static d => d.Name == "cmd2");

        // 轮询排空框架线程调度器直至后台编译完成并提取/挂载计划。
        for (var i = 0; i < 400 && harness.Service.TimelineStatus.ScriptState != TimelineScriptRuntimeState.Active; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            frameworkDispatcher.OnFrameworkUpdate();
        }

        Assert.Equal(TimelineScriptRuntimeState.Active, harness.Service.TimelineStatus.ScriptState);
        Assert.Single(harness.TimelineSnapshot.Current!.BurstWindows);

        harness.Dispatcher.Dispatched.Clear();
        harness.StepFrame(inCombat: true, combatElapsedMs: 150);
        Assert.Contains(harness.Dispatcher.Dispatched, static d => d.Name == "cmd2");
    }

    [Fact]
    [Trait("suite", "slow")]
    public async Task AsyncScriptCompilationRejectsInvalidReferenceOnMount()
    {
        using var dir = new TemporaryDirectory();
        var (_, encounterHash) = WriteEncounterFile(dir.Path, "m2s");

        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "jobs", TestTerritoryId.ToString(), "bard");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);

        File.WriteAllText(Path.Combine(scriptsDir, "BadAsyncRef.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestHotReloadScripts;

            public sealed class BadAsyncRefScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseEnter("p1").Run(Helper);
                }

                private static void Helper(in CombatFrame frame, ITimelineJobContext context)
                    => context.InvokeCommand("undeclared.async.cmd");
            }
            """);

        WriteJobFile(
            dir.Path,
            "m2s.job.json",
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/BadAsyncRef.cs" ]
            }
            """);

        var frameworkDispatcher = new FrameworkDispatcher();
        frameworkDispatcher.MarkFrameworkThread();

        await using var harness = await CreateTimelineServiceHarnessAsync(dir.Path, frameworkDispatcher);
        harness.StepFrame(inCombat: true, combatElapsedMs: 50);

        for (var i = 0; i < 400 && harness.Service.TimelineStatus.LoadOutcome == EncounterTimelineLoadOutcome.Loaded; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            frameworkDispatcher.OnFrameworkUpdate();
        }

        var status = harness.Service.TimelineStatus;
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidReference, status.LoadOutcome);
        Assert.Null(status.ActiveName);
        Assert.Contains("undeclared.async.cmd", status.LastDiagnostic, StringComparison.Ordinal);
        Assert.Null(harness.TimelineSnapshot.Current);
    }

    [Fact]
    [Trait("suite", "slow")]
    public async Task AsyncScriptCompilationCancelsAndDisposesStaleCompileOnReload()
    {
        using var dir = new TemporaryDirectory();
        var (_, encounterHash) = WriteEncounterFile(dir.Path, "m2s");

        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "jobs", TestTerritoryId.ToString(), "bard");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);

        const string scriptA = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestHotReloadScripts;

            public sealed class StaleScriptA : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseFrame("p1").UseCommand("cmd1");
                }
            }
            """;

        const string scriptB = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestHotReloadScripts;

            public sealed class FreshScriptB : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseFrame("p2").UseCommand("cmd2");
                }
            }
            """;

        File.WriteAllText(Path.Combine(scriptsDir, "ScriptA.cs"), scriptA);
        File.WriteAllText(Path.Combine(scriptsDir, "ScriptB.cs"), scriptB);

        WriteJobFile(
            dir.Path,
            "m2s.job.json",
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/ScriptA.cs" ]
            }
            """);

        var frameworkDispatcher = new FrameworkDispatcher();
        frameworkDispatcher.MarkFrameworkThread();

        await using var harness = await CreateTimelineServiceHarnessAsync(dir.Path, frameworkDispatcher);

        // 首帧触发 ScriptA 后台编译后，不等其完成便切换到 ScriptB 并重载。
        harness.StepFrame(inCombat: true, combatElapsedMs: 50);

        WriteJobFile(
            dir.Path,
            "m2s.job.json",
            $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "scripts/ScriptB.cs" ]
            }
            """);

        harness.Service.ReloadTimeline();
        harness.StepFrame(inCombat: true, combatElapsedMs: 100);

        // 排空后仅允许最新代次的 ScriptB 挂载，旧代次 ScriptA 的 cmd1 绝不可出现。
        var ct = TestContext.Current.CancellationToken;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (harness.Service.TimelineStatus.ScriptState != TimelineScriptRuntimeState.Active && sw.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(25, ct);
            frameworkDispatcher.OnFrameworkUpdate();
        }

        Assert.Equal(TimelineScriptRuntimeState.Active, harness.Service.TimelineStatus.ScriptState);

        // 多帧持续排空与推进，确保任何迟到的旧代次编译结果均被丢弃（cmd1 永不触发，cmd2 正常生效）。
        harness.Dispatcher.Dispatched.Clear();
        var settle = System.Diagnostics.Stopwatch.StartNew();
        var tick = 0;
        while (settle.Elapsed < TimeSpan.FromMilliseconds(300))
        {
            frameworkDispatcher.OnFrameworkUpdate();
            harness.StepFrame(inCombat: true, combatElapsedMs: 250 + (tick++ * 50));
            await Task.Delay(20, ct);
        }

        Assert.Equal(TimelineScriptRuntimeState.Active, harness.Service.TimelineStatus.ScriptState);
        Assert.Contains(harness.Dispatcher.Dispatched, static d => d.Name == "cmd2");
        Assert.DoesNotContain(harness.Dispatcher.Dispatched, static d => d.Name == "cmd1");
    }

    // ─────────────────────────── 夹具与辅助 ───────────────────────────

    private static (string EncounterPath, string EncounterHash) WriteEncounterFile(string configRoot, string id)
    {
        const string encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "m2s",
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "transitions": [
                        {
                          "targetPhaseId": "p2",
                          "priority": 10,
                          "trigger": { "kind": "time", "atMs": 200 }
                        }
                      ]
                    },
                    {
                      "id": "p2"
                    }
                  ]
                }
              }
            }
            """;

        var encDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(configRoot), "encounters", "default");
        Directory.CreateDirectory(encDir);
        var encPath = Path.Combine(encDir, id + ".encounter.json");
        File.WriteAllText(encPath, encounterJson);
        TimelinePackTestFixture.EnsureIndex(configRoot);

        using var doc = JsonDocument.Parse(encounterJson);
        var schedule = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encPath);
        return (encPath, TimelineScheduleHash.Of(schedule));
    }

    private static string WriteJobFile(string configRoot, string fileName, string content)
    {
        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(configRoot), "jobs", TestTerritoryId.ToString(), "bard");
        Directory.CreateDirectory(jobDir);
        var path = Path.Combine(jobDir, fileName);
        File.WriteAllText(path, content);
        TimelinePackTestFixture.EnsureIndex(configRoot);
        return path;
    }

    private static async Task<TimelineServiceHarness> CreateTimelineServiceHarnessAsync(
        string configDir,
        FrameworkDispatcher? frameworkDispatcher = null)
    {
        var pluginDir = Path.Combine(configDir, "plugin");
        Directory.CreateDirectory(pluginDir);
        var pluginInterface = CreatePluginInterface(
            new FileInfo(Path.Combine(pluginDir, "AEAssist4.dll")),
            configDir);
        var source = new MutableSnapshotSource();
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var actions = CombatRoutineServiceStubs.Action();
        var auras = DispatchProxyStub.Create<IMemApiAura>((method, _) =>
            method.Name == "IsInCombat" ? source.InCombat : DispatchProxyStub.Default(method.ReturnType));
        var client = CombatRoutineServiceStubs.Client();

        var timelineSnapshot = new CombatTimelineService();
        var service = new CombatRoutineService(
            actions,
            auras,
            client,
            source,
            config,
            pluginInterface,
            new EncounterTimelineLoader(pluginInterface),
            timelineSnapshot,
            new WorldProbe(config, actions, auras),
            frameworkDispatcher: frameworkDispatcher);
        service.IsEnabled = true;

        var identity = new RotationIdentity(new("package"), new("bard"));
        var rotation = new TestRotation(
            [new Command("cmd1"), new Command("cmd2")]);
        var uiService = new RotationUiService();
        var uiDefinition = new RotationUi(
            [],
            [],
            [
                new RotationHotkey("hk.valid", "hotkey.valid", new(65), new Binding(BindingKind.Command, "cmd1"))
            ]);
        var uiSession = uiService.CreateSession(
            identity,
            rotation.SessionKey,
            Path.Combine(configDir, "settings"),
            uiDefinition,
            new HashSet<string>(["cmd1", "cmd2"], StringComparer.Ordinal));
        uiService.SetCurrent(uiSession);

        var extendedDefinition = uiDefinition with
        {
            Hotkeys =
            [
                .. uiDefinition.Hotkeys,
                new RotationHotkey("hk.broken_req", "hotkey.broken_req", new(66), new Binding(BindingKind.PriorityRequest, "missing.template"))
            ]
        };
        var wrappedUi = new OverrideDefinitionUiSession(uiSession, extendedDefinition);

        ((ICombatRoutineHost)service).SetCurrentRotation(
            new LoadedRotation("package", "package.dll", rotation, wrappedUi, identity, rotation.SessionKey));

        var dispatcher = new RecordingDispatcher();
        var input = new RecordingInput
        {
            State = new(
                IsFocused: true,
                IsTyping: false,
                IsPaused: false,
                InCombat: false,
                PressedKeys: new HashSet<int>(),
                Control: false,
                Shift: false,
                Alt: false)
        };
        var hotkeys = new CombatRoutineHotkeys(uiService, dispatcher, input, new HotkeyCapture());
        var interpreter = new TimelineInterpreter();

        return new TimelineServiceHarness(service, timelineSnapshot, source, hotkeys, interpreter, dispatcher, uiSession);
    }

    private sealed class TimelineServiceHarness(
        CombatRoutineService service,
        CombatTimelineService timelineSnapshot,
        MutableSnapshotSource source,
        CombatRoutineHotkeys hotkeys,
        TimelineInterpreter interpreter,
        RecordingDispatcher dispatcher,
        IRotationUiSession uiSession) : IAsyncDisposable
    {
        public CombatRoutineService Service { get; } = service;
        public CombatTimelineService TimelineSnapshot { get; } = timelineSnapshot;
        public RecordingDispatcher Dispatcher { get; } = dispatcher;

        public void StepFrame(bool inCombat, long combatElapsedMs)
        {
            source.NowMs += 100;
            source.InCombat = inCombat;
            source.CombatElapsedMs = inCombat ? combatElapsedMs : null;
            Service.ProcessFrame(hotkeys, interpreter, Dispatcher);
        }

        public async ValueTask DisposeAsync()
        {
            Service.Dispose();
            await uiSession.DisposeAsync();
        }
    }

    private sealed class MutableSnapshotSource : ICombatFrameSnapshotSource
    {
        public long NowMs { get; set; } = 1000;
        public bool InCombat { get; set; }
        public long? CombatElapsedMs { get; set; }
        public uint TerritoryId { get; set; } = TestTerritoryId;

        public long MonotonicTimeMs => NowMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, TerritoryId, 1);
        public PlayerSnapshot? ReadPlayer() => new(1, JobId.Bard, 100, default, 0, 100, 100, 10_000, 10_000, IsDead: false, InCombat: InCombat);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; }
        public int CopyEvents(long startExclusiveMs, long endInclusiveMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = new(EventLossKind.Complete, null);
            return 0;
        }
        public bool TryReadEncounter(out EncounterSnapshot encounter)
        {
            encounter = new(
                InCombat,
                CombatElapsedMs,
                null,
                TerritoryId,
                1,
                DutyState.InProgress,
                1,
                false,
                true,
                false,
                100);
            return true;
        }
    }

    private sealed class OverrideDefinitionUiSession(IRotationUiSession inner, RotationUi definitionOverride) : IRotationUiSession
    {
        public SettingsOwner Owner => inner.Owner;
        public PackageSessionKey SessionKey => inner.SessionKey;
        public RotationUi Definition => definitionOverride;
        public ActionCatalog Catalog => inner.Catalog;
        public RotationUiSnapshot Snapshot => inner.Snapshot;
        public RotationUiPersistence Persistence => inner.Persistence;
        public IReadOnlyList<AuthoringMigrationDiagnostic> MigrationDiagnostics => inner.MigrationDiagnostics;
        public bool SetControl(string key, SettingValue value) => inner.SetControl(key, value);
        public bool SetSetting(string key, SettingValue value) => inner.SetSetting(key, value);
        public bool ApplyMutation(string key) => inner.ApplyMutation(key);
        public bool ApplyPreset(string key) => inner.ApplyPreset(key);
        public bool IsApplicable(string key) => inner.IsApplicable(key);
        public bool SetHotkey(string key, bool enabled, HotkeyChord chord) => inner.SetHotkey(key, enabled, chord);
        public bool ClearHotkey(string key) => inner.ClearHotkey(key);
        public (bool Enabled, HotkeyChord Chord) ReadHotkey(string key) => inner.ReadHotkey(key);
        public HostPreferenceRead ReadPreference(HostPreferenceKey key, SettingValueKind kind) => inner.ReadPreference(key, kind);
        public bool SetPreference(HostPreferenceKey key, SettingValue value) => inner.SetPreference(key, value);
        public void PublishFrame() => inner.PublishFrame();
        public HotkeyDispatch EvaluateHotkey(HostInputState input) => inner.EvaluateHotkey(input);
        public bool EvaluateHotkeys(HostInputState input, Func<HotkeyDispatch, bool> dispatch) => inner.EvaluateHotkeys(input, dispatch);
        public IReadOnlyDictionary<string, SettingValue> ContractSettings => inner.ContractSettings;
        public IReadOnlyList<OverlayPane> Panes => inner.Panes;
        public OverlayLayout OverlayLayout => inner.OverlayLayout;
        public bool ApplyOverlayLayout(OverlayLayout mutated) => inner.ApplyOverlayLayout(mutated);
        public bool InvokeHotkey(string key, Func<HotkeyDispatch, bool> dispatch) => inner.InvokeHotkey(key, dispatch);
        public void Close() => inner.Close();
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private sealed class TestRotation(IReadOnlyList<Command> namedCommands) : IRotationCallbackHost
    {
        public string Name => "timeline-test";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public IReadOnlyList<Command> NamedCommands { get; } = namedCommands;
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("timeline-test");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private static (RotationManager Manager, ServiceProvider Services) CreateRotationManager(IDalamudPluginInterface pluginInterface)
    {
        var combatRoutine = (CombatRoutineService)RuntimeHelpers.GetUninitializedObject(typeof(CombatRoutineService));
        typeof(CombatRoutineService).GetField("_execution", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new CombatScheduler());
        typeof(CombatRoutineService).GetField("_frames", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new CombatFramePublisher(new MutableSnapshotSource(), new TargetMemory()));
        typeof(CombatRoutineService).GetField("_rejections", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new TargetRejectionMemory());
        typeof(CombatRoutineService).GetField("_targetAdmissionLog", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new TargetSelectionLog());

        var client = DispatchProxyStub.Create<IMemApiClient>((method, _) =>
            method.Name == "get_CurrentJob" ? (JobId?)JobId.Bard : DispatchProxyStub.Default(method.ReturnType));
        var commands = DispatchProxyStub.Create<ICommandManager>((method, _) =>
            method.Name is "AddHandler" or "RemoveHandler" ? false : DispatchProxyStub.Default(method.ReturnType));
        var chatGui = DispatchProxyStub.Create<IChatGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var toastGui = DispatchProxyStub.Create<IToastGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var services = new ServiceCollection().AddSingleton<IClock>(new Clock()).BuildServiceProvider();

        var manager = new RotationManager(
            combatRoutine,
            client,
            new RotationUiService(),
            new StubLocalization(),
            pluginInterface,
            commands,
            chatGui,
            toastGui,
            new Configuration(),
            services,
            new TimelineInterpreter());
        return (manager, services);
    }

    private static IDalamudPluginInterface CreatePluginInterface(FileInfo assemblyLocation, string configDir)
    {
        Directory.CreateDirectory(configDir);
        return DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => assemblyLocation,
            "GetPluginConfigDirectory" => configDir,
            "SavePluginConfig" => null,
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
    }
}
