using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Scripting;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 副本机制感知脚本运行时端到端行为测试：
/// 覆盖独立 <c>.encounter.json</c> 感知同帧迁移、双文件配对（副本感知 + 职业脚本）全链路调度、
/// 脱战/复位恢复默认值、独立熔断器隔离（异常/初始化/耗时）与 <see cref="TimelineSessionCoordinator"/> 异步编译挂载。
/// </summary>
public sealed class EncounterSensorRuntimeTests
{
    private const uint TestTerritoryId = 1;

    private readonly HeadlessCombatHarness _harness = new();

    [Fact]
    public void StandaloneEncounterWithSensorScriptTransitionsPhaseOnExactSameFrame()
    {
        using var dir = new TemporaryDirectory();
        var encDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "encounters", "default");
        var scriptsDir = Path.Combine(encDir, "scripts");
        Directory.CreateDirectory(scriptsDir);

        File.WriteAllText(Path.Combine(scriptsDir, "RouteSensor.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace EncounterSensorTests;

            public sealed class StandaloneRouteSensor : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1", "p2_north", "p2_south");
                    plan.DeclareVariable("route", "none", "north", "south");
                    plan.OnCombatEvent("p1", CombatEventKind.ActionEffect, actionId: 30001u).Observe(OnSplitCast);
                }

                private static void OnSplitCast(in CombatFrame frame, ITimelineEncounterContext context)
                {
                    context.SetVariable("route", "north");
                }
            }
            """);

        // 故意省略顶层 kind，验证仅含 schedule + scripts（无 acrId）时仍正确识别为 encounter-only。
        var encPath = Path.Combine(encDir, "split.encounter.json");
        File.WriteAllText(encPath, """
            {
              "schemaVersion": 4,
              "id": "split",
              "scripts": [ "scripts/RouteSensor.cs" ],
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "transitions": [
                        { "targetPhaseId": "p2_north", "priority": 10, "trigger": { "kind": "Variable", "variableName": "route", "variableValue": "north" } },
                        { "targetPhaseId": "p2_south", "priority": 10, "trigger": { "kind": "Variable", "variableName": "route", "variableValue": "south" } }
                      ]
                    },
                    { "id": "p2_north" },
                    { "id": "p2_south" }
                  ]
                }
              }
            }
            """);

        var sessionKey = PackageSessionKey.Create("bard");
        var result = new EncounterTimelineLoader().Load(
            encPath,
            sessionKey,
            EmptySet,
            EmptySet,
            EmptySet,
            EmptySet,
            EmptySet);

        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, result.Outcome);
        Assert.NotNull(result.Publication);
        Assert.NotNull(result.Publication!.EncounterPlan);
        Assert.NotNull(result.CompiledEncounterScript);
        Assert.Null(result.CompiledScript);

        using var compiledEnc = result.CompiledEncounterScript!;
        using var sensorHost = new EncounterSensorHost(compiledEnc, result.Publication.EncounterPlan, result.Publication.Schedule);
        var interpreter = new TimelineInterpreter();
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(result.Publication, sessionKey));

        Assert.Equal("none", interpreter.Variables["route"].Utf8String);

        // Frame 0：进战，进入初始阶段 p1。
        _harness.Events.Clear();
        Tick(interpreter, 1000, sensorHost: sensorHost);
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.Equal(0, interpreter.PhaseState.TransitionCount);

        // Frame 1：出现 30001 ActionEffect，感知回调在 _phaseTracker.Tick 之前写入 route=north，同一帧立即迁入 p2_north（零 1 帧延迟）。
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 10, 30001u, 1100, 1, 1));
        Tick(interpreter, 1100, sensorHost: sensorHost);
        Assert.Equal("p2_north", interpreter.PhaseState.PhaseId);
        Assert.Equal(1, interpreter.PhaseState.TransitionCount);
        Assert.Equal("north", interpreter.Variables["route"].Utf8String);
    }

    [Fact]
    public void PairedEncounterSensorAndJobOnMechanicDispatchCommandEndToEnd()
    {
        using var dir = new TemporaryDirectory();
        var encDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "encounters", "default");
        var encScriptsDir = Path.Combine(encDir, "scripts");
        Directory.CreateDirectory(encScriptsDir);

        File.WriteAllText(Path.Combine(encScriptsDir, "DualRouteSensor.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace PairedSensorTests;

            public sealed class DualRouteSensor : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1", "p2_north", "p2_south");
                    plan.DeclareVariable("route", "none", "north", "south");
                    plan.OnCombatEvent("p1", CombatEventKind.ActionEffect, actionId: 40001u).SetVariable("route", "north");
                }
            }
            """);

        var encPath = Path.Combine(encDir, "dual-route.encounter.json");
        var encJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "dual-route",
              "scripts": [ "scripts/DualRouteSensor.cs" ],
              "schedule": {
                "lengthMs": 90000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "transitions": [
                        { "targetPhaseId": "p2_north", "priority": 10, "trigger": { "kind": "Variable", "variableName": "route", "variableValue": "north" } },
                        { "targetPhaseId": "p2_south", "priority": 10, "trigger": { "kind": "Variable", "variableName": "route", "variableValue": "south" } }
                      ]
                    },
                    {
                      "id": "p2_north",
                      "events": [
                        { "id": "north-tb", "offsetMs": 1000, "kind": "TankBuster", "severity": "High" }
                      ]
                    },
                    {
                      "id": "p2_south",
                      "events": [
                        { "id": "south-tb", "offsetMs": 1000, "kind": "TankBuster", "severity": "High" }
                      ]
                    }
                  ]
                }
              }
            }
            """;
        File.WriteAllText(encPath, encJson);

        using var encDoc = JsonDocument.Parse(encJson);
        var encHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        // 职业轴位于完全不同的目录 jobs/1228/bard/，验证副本脚本路径相对 .encounter.json 解析而非 .job.json 目录。
        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(dir.Path), "jobs", "1228", "bard");
        var jobScriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(jobScriptsDir);

        File.WriteAllText(Path.Combine(jobScriptsDir, "DualJob.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace PairedSensorTests;

            public sealed class DualRouteJobScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2_north", "p2_south");
                    plan.OnMechanic("p2_north", "north-tb", TimelineAnchor.Start, leadMs: 1000, windowMs: 1000).UseCommand("cmd.north");
                    plan.OnMechanic("p2_south", "south-tb", TimelineAnchor.Start, leadMs: 1000, windowMs: 1000).UseCommand("cmd.south");
                }
            }
            """);

        var jobPath = Path.Combine(jobDir, "dual-route.job.json");
        File.WriteAllText(jobPath, $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "dual-route",
              "encounterHash": "{{encHash}}",
              "scripts": [ "scripts/DualJob.cs" ]
            }
            """);
        TimelinePackTestFixture.EnsureIndex(dir.Path);

        var sessionKey = PackageSessionKey.Create("bard");
        var cmdNames = new HashSet<string>(["cmd.north", "cmd.south"], StringComparer.Ordinal);
        var loaded = new EncounterTimelineLoader().Load(
            jobPath,
            sessionKey,
            EmptySet,
            cmdNames,
            EmptySet,
            EmptySet,
            EmptySet);

        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loaded.Outcome);
        Assert.NotNull(loaded.Publication);
        Assert.NotNull(loaded.CompiledEncounterScript);
        Assert.NotNull(loaded.CompiledScript);

        using var compiledEnc = loaded.CompiledEncounterScript!;
        using var compiledJob = loaded.CompiledScript!;
        using var sensorHost = new EncounterSensorHost(compiledEnc, loaded.Publication!.EncounterPlan, loaded.Publication.Schedule);
        using var jobHost = new TimelineScriptHost(compiledJob, loaded.Publication.JobPlan, loaded.Publication.Schedule, EmptySet, cmdNames, EmptySet);

        var interpreter = new TimelineInterpreter();
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(loaded.Publication, sessionKey));

        // Frame 0：进入 p1。
        _harness.Events.Clear();
        Assert.Empty(Tick(interpreter, 1000, jobHost, sensorHost));
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);

        // Frame 1：副本感知器设置 route=north -> 同帧迁入 p2_north（elapsed=0 命中 [0, 1000) 窗口）-> 同帧派发 cmd.north！
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 10, 40001u, 1100, 1, 1));
        var dispatched = Tick(interpreter, 1100, jobHost, sensorHost);
        Assert.Equal("p2_north", interpreter.PhaseState.PhaseId);
        Assert.Equal(["cmd.north"], dispatched.OfType<NamedCommandInvocationAction>().Select(static a => a.Name).ToArray());
    }

    [Fact]
    public void LeavingCombatAndResetRunRestoreSensorVariablesFlagsIntsAndDropInvalidWrites()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ResetSensorTests;

            public sealed class StateSensorScript : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1");
                    plan.DeclareVariable("route", "none", "north", "south");
                    plan.DeclareFlag("seen_marker", false);
                    plan.DeclareInt("marker_count", 0);
                    plan.OnPhaseEnter("p1").Observe(OnEnter);
                }

                private static void OnEnter(in CombatFrame frame, ITimelineEncounterContext context)
                {
                    context.SetVariable("route", "north");
                    context.SetFlag("seen_marker", true);
                    context.SetInt("marker_count", context.GetInt("marker_count") + 2);
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));

        using var compiled = CompileEncounterScript(source, out var plan, schedule);
        var warnings = new List<string>();
        using var sensorHost = new EncounterSensorHost(compiled, plan, schedule, logWarning: warnings.Add);

        var sessionKey = PackageSessionKey.Create("test");
        var interpreter = new TimelineInterpreter();
        var pub = new TimelinePublication(sessionKey, schedule, EncounterScriptPaths: ["Sensor.cs"], EncounterPlan: plan, CompiledEncounterScript: compiled);
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(pub, sessionKey));

        // 进战触发 OnPhaseEnter。
        Tick(interpreter, 1000, sensorHost: sensorHost);
        Assert.Equal("north", interpreter.Variables["route"].Utf8String);
        Assert.Equal("north", sensorHost.Variables["route"].Utf8String);
        Assert.True(sensorHost.Variables["seen_marker"].Bool);
        Assert.Equal(2L, sensorHost.Variables["marker_count"].Int64);

        // 运行期双保险：即使绕过静态提取检查直接调用 SetVariable 传入未声明变量或越界值，也必须拦截并限流告警且不污染状态。
        sensorHost.Context.SetVariable("route", "west");
        sensorHost.Context.SetVariable("undeclared_var", "north");
        Assert.Equal("north", sensorHost.Variables["route"].Utf8String);
        Assert.Equal(2, warnings.Count);

        // 脱战立即复位全部变量、标志与整数。
        Tick(interpreter, 1100, inCombat: false, sensorHost: sensorHost);
        Assert.Equal("none", interpreter.Variables["route"].Utf8String);
        Assert.Equal("none", sensorHost.Variables["route"].Utf8String);
        Assert.False(sensorHost.Variables["seen_marker"].Bool);
        Assert.Equal(0L, sensorHost.Variables["marker_count"].Int64);

        // 二次进战从默认值重新开始，计数仍为 2 而非 4。
        Tick(interpreter, 2000, inCombat: true, sensorHost: sensorHost);
        Assert.Equal("north", interpreter.Variables["route"].Utf8String);
        Assert.Equal(2L, sensorHost.Variables["marker_count"].Int64);
    }

    [Fact]
    public void SensorCircuitBreakerTripsOnlyEncounterSensorHostWithoutInterruptingPhaseTrackerDowntimeOrJobScript()
    {
        const string encSource = """
            using System;
            using AEAssist4.CombatRoutine.Contracts;

            namespace BreakerSensorTests;

            public sealed class ThrowingSensorScript : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.DeclareVariable("route", "default_north", "alt_south");
                    plan.OnPhaseFrame("p1").Observe(ThrowOnFrame);
                }

                private static void ThrowOnFrame(in CombatFrame frame, ITimelineEncounterContext context)
                    => throw new InvalidOperationException("simulated sensor exception");
            }
            """;

        const string jobSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace BreakerSensorTests;

            public sealed class HealthyJobScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseEnter("p2").Run(OnEnterP2);
                }

                private static void OnEnterP2(in CombatFrame frame, ITimelineJobContext context)
                    => context.InvokeCommand("cmd.p2");
            }
            """;

        var schedule = new TimelineSchedule(
            60_000,
            [new TimelineSegment(2000, 5000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "P1", null, [], [], [new("p2", TimelinePhaseTrigger.Time(500))], []),
                new TimelinePhase("p2", "P2", null, [], [], [], []),
            ]));

        using var compiledEnc = CompileEncounterScript(encSource, out var encPlan, schedule);
        using var compiledJob = CompileJobScript(jobSource, out var jobPlan, schedule);

        var sensorWarnings = new List<string>();
        using var sensorHost = new EncounterSensorHost(compiledEnc, encPlan, schedule, logWarning: sensorWarnings.Add);
        var cmdNames = new HashSet<string>(["cmd.p2"], StringComparer.Ordinal);
        using var jobHost = new TimelineScriptHost(compiledJob, jobPlan, schedule, EmptySet, cmdNames, EmptySet);

        var sessionKey = PackageSessionKey.Create("test");
        var interpreter = new TimelineInterpreter();
        var pub = new TimelinePublication(
            sessionKey,
            schedule,
            ["Job.cs"],
            jobPlan,
            compiledJob,
            ["Sensor.cs"],
            encPlan,
            compiledEnc);
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(pub, sessionKey));

        // 第 1、2 帧抛异常：尚未熔断。
        Tick(interpreter, 1000, jobHost, sensorHost);
        Assert.False(sensorHost.IsTripped);
        Tick(interpreter, 1100, jobHost, sensorHost);
        Assert.False(sensorHost.IsTripped);

        // 第 3 帧连续第 3 次抛异常：仅 EncounterSensorHost 熔断，默认变量与职业脚本宿保持完好。
        Tick(interpreter, 1200, jobHost, sensorHost);
        Assert.True(sensorHost.IsTripped);
        Assert.False(sensorHost.IsActive);
        Assert.Contains("consecutive exceptions (3)", sensorHost.TripReason, StringComparison.Ordinal);
        Assert.False(jobHost.IsTripped);
        Assert.True(jobHost.IsActive);
        Assert.Equal("default_north", interpreter.Variables["route"].Utf8String);
        Assert.Single(schedule.Segments);

        // 第 4 帧（elapsed=500ms）：EncounterPhaseTracker 照常迁入 p2，职业脚本照常派发 cmd.p2。
        var dispatched = Tick(interpreter, 1500, jobHost, sensorHost);
        Assert.Equal("p2", interpreter.PhaseState.PhaseId);
        Assert.Equal(["cmd.p2"], dispatched.OfType<NamedCommandInvocationAction>().Select(static a => a.Name).ToArray());

        // 验证初始化异常 1 次即熔断，以及连续 5 帧超时熔断。
        using var initTripped = EncounterSensorHost.CreateWithInitializer(
            static () => throw new InvalidOperationException("ctor boom"),
            schedule);
        Assert.True(initTripped.IsTripped);
        Assert.Contains("initialization exception", initTripped.TripReason, StringComparison.Ordinal);

        using var slowHost = new EncounterSensorHost(compiledEnc, encPlan, schedule);
        var sw = new Stopwatch();
        for (var i = 0; i < EncounterSensorHost.MaxConsecutiveSlowFrames; i++)
        {
            Assert.True(_harness.Publish(frame =>
            {
                slowHost.BeginFrame(in frame, new TimelinePhaseState("p1", i * 16, 0));
                slowHost.InvokeObserve((in CombatFrame _, ITimelineEncounterContext _) =>
                {
                    sw.Restart();
                    while (sw.Elapsed.TotalMilliseconds < 2.5)
                    {
                    }
                }, in frame);
                slowHost.EndFrame();
            }));
        }
        Assert.True(slowHost.IsTripped);
        Assert.Contains("consecutive frames", slowHost.TripReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TimelineSessionCoordinatorMountsEncounterAndJobScriptsAsynchronously()
    {
        using var dir = new TemporaryDirectory();
        var configDir = Path.Combine(dir.Path, "config");
        var encDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(configDir), "encounters", TestTerritoryId.ToString());
        var encScriptsDir = Path.Combine(encDir, "scripts");
        Directory.CreateDirectory(encScriptsDir);

        File.WriteAllText(Path.Combine(encScriptsDir, "AsyncSensor.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AsyncSensorTests;

            public sealed class AsyncRouteSensor : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1", "p2_north");
                    plan.DeclareVariable("route", "none", "north");
                    plan.OnCombatEvent("p1", CombatEventKind.ActionEffect, actionId: 50001u).SetVariable("route", "north");
                }
            }
            """);

        var encPath = Path.Combine(encDir, "async-dual.encounter.json");
        var encJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "async-dual",
              "scripts": [ "scripts/AsyncSensor.cs" ],
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "transitions": [
                        { "targetPhaseId": "p2_north", "priority": 10, "trigger": { "kind": "Variable", "variableName": "route", "variableValue": "north" } }
                      ]
                    },
                    { "id": "p2_north" }
                  ]
                }
              }
            }
            """;
        File.WriteAllText(encPath, encJson);
        using var encDoc = JsonDocument.Parse(encJson);
        var encHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        var jobDir = Path.Combine(TimelinePackTestFixture.TimelineRoot(configDir), "jobs", TestTerritoryId.ToString(), "bard");
        var jobScriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(jobScriptsDir);
        File.WriteAllText(Path.Combine(jobScriptsDir, "AsyncJob.cs"), """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AsyncSensorTests;

            public sealed class AsyncJobScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2_north");
                    plan.OnPhaseEnter("p2_north").UseCommand("cmd.north");
                }
            }
            """);

        File.WriteAllText(Path.Combine(jobDir, "async-dual.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "async-dual",
              "encounterHash": "{{encHash}}",
              "scripts": [ "scripts/AsyncJob.cs" ]
            }
            """);
        TimelinePackTestFixture.EnsureIndex(configDir);

        var pluginBin = Path.Combine(dir.Path, "bin", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(pluginBin)!);
        var pluginInterface = CreatePluginInterface(new FileInfo(pluginBin), configDir);

        var frameworkDispatcher = new FrameworkDispatcher();
        frameworkDispatcher.MarkFrameworkThread();

        var timelineSnapshot = new CombatTimelineService();
        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(pluginInterface),
            pluginInterface,
            timelineSnapshot,
            frameworkDispatcher,
            new Clock());
        var identity = new RotationIdentity(new("pkg"), new("bard"));
        var rotation = new StubRotation([new Command("cmd.north")]);
        var uiService = new RotationUiService();
        var uiSession = uiService.CreateSession(
            identity,
            rotation.SessionKey,
            Path.Combine(configDir, "settings"),
            new RotationUi([], [], []),
            new HashSet<string>(["cmd.north"], StringComparer.Ordinal));
        var active = new LoadedRotation("pkg", "pkg.dll", rotation, uiSession, identity, rotation.SessionKey);
        var interpreter = new TimelineInterpreter();
        var dispatcher = new RecordingDispatcher();

        try
        {
            // 第 1 帧：时间轴已可同步可见，异步编译在后台启动。
            _harness.NowMs = 1000;
            _harness.Encounter = new EncounterSnapshot(true, 0, null, TestTerritoryId, 1, DutyState.InProgress, 1, false, true, false, 100);
            Assert.True(_harness.Publish(frame => coordinator.Tick(in frame, active, interpreter, dispatcher)));
            Assert.Equal("p1", interpreter.PhaseState.PhaseId);

            // 排空后台编译任务直至两者均挂载。
            for (var i = 0; i < 400 && coordinator.GetStatus().ScriptState != TimelineScriptRuntimeState.Active; i++)
            {
                await Task.Delay(25, TestContext.Current.CancellationToken);
                frameworkDispatcher.OnFrameworkUpdate();
            }

            Assert.Equal(TimelineScriptRuntimeState.Active, coordinator.GetStatus().ScriptState);

            // 异步挂载重新 Publish 后首帧进入 p1。
            _harness.NowMs = 1050;
            _harness.Encounter = new EncounterSnapshot(true, 50, null, TestTerritoryId, 1, DutyState.InProgress, 1, false, true, false, 100);
            _harness.Events.Clear();
            Assert.True(_harness.Publish(frame => coordinator.Tick(in frame, active, interpreter, dispatcher)));
            Assert.Equal("p1", interpreter.PhaseState.PhaseId);

            // 触发 CombatEvent -> 副本感知写 route=north -> 同帧转入 p2_north -> 职业脚本派发 cmd.north。
            _harness.NowMs = 1100;
            _harness.Encounter = new EncounterSnapshot(true, 100, null, TestTerritoryId, 1, DutyState.InProgress, 1, false, true, false, 100);
            _harness.Events.Clear();
            _harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 10, 50001u, 1100, 1, 1));
            Assert.True(_harness.Publish(frame => coordinator.Tick(in frame, active, interpreter, dispatcher)));

            Assert.Equal("p2_north", interpreter.PhaseState.PhaseId);
            Assert.Contains(dispatcher.Dispatched, static d => d.Name == "cmd.north");
        }
        finally
        {
            await uiSession.DisposeAsync();
        }
    }

    [Fact]
    public void SteadyStateTickWithActiveEncounterSensorAllocatesZeroBytes()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace PerfSensorTests;

            public sealed class ZeroAllocSensorScript : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1");
                    plan.DeclareVariable("route", "none", "north");
                    plan.DeclareFlag("seen", false);
                    plan.DeclareInt("frames", 0);
                    plan.OnPhaseFrame("p1").Observe(OnFrame);
                }

                private static void OnFrame(in CombatFrame frame, ITimelineEncounterContext context)
                {
                    context.SetFlag("seen", true);
                    context.SetInt("frames", context.GetInt("frames") + 1);
                    if (context.GetInt("frames") == 1)
                        context.SetVariable("route", "north");
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));

        using var compiled = CompileEncounterScript(source, out var plan, schedule);
        using var sensorHost = new EncounterSensorHost(compiled, plan, schedule);
        var sessionKey = PackageSessionKey.Create("test");
        var interpreter = new TimelineInterpreter();
        var pub = new TimelinePublication(sessionKey, schedule, EncounterScriptPaths: ["Sensor.cs"], EncounterPlan: plan, CompiledEncounterScript: compiled);
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(pub, sessionKey));

        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(10, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = true });
        _harness.Encounter = new EncounterSnapshot(true, 0, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);

        for (var i = 0; i < 64; i++)
        {
            _harness.NowMs += 16;
            Assert.True(_harness.Publish(frame =>
            {
                interpreter.Tick(in frame, null, null, sensorHost);
                _ = interpreter.DrainDispatched();
            }));
        }

        var minAllocated = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            long allocated = 0;
            Assert.True(_harness.Publish(frame =>
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 100; i++)
                {
                    interpreter.Tick(in frame, null, null, sensorHost);
                    _ = interpreter.DrainDispatched();
                }
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            }));
            minAllocated = Math.Min(minAllocated, allocated);
        }

        Assert.Equal(0, minAllocated);
        Assert.Equal("north", interpreter.Variables["route"].Utf8String);
    }

    private TimelineTriggerAction[] Tick(
        TimelineInterpreter interpreter,
        long nowMs,
        TimelineScriptHost? jobHost = null,
        EncounterSensorHost? sensorHost = null,
        bool inCombat = true)
    {
        _harness.NowMs = nowMs;
        _harness.Encounter = new EncounterSnapshot(inCombat, Math.Max(0, nowMs - 1000), null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        TimelineTriggerAction[] result = [];
        Assert.True(_harness.Publish(frame =>
        {
            interpreter.Tick(in frame, null, jobHost, sensorHost);
            var actions = new List<TimelineTriggerAction>(interpreter.DrainDispatched().ToArray());
            if (jobHost is not null)
            {
                for (var i = 0; i < jobHost.PendingCommands.Count; i++)
                    actions.Add(new NamedCommandInvocationAction(jobHost.PendingCommands[i]));
                jobHost.ClearBufferedOutputs();
            }
            result = actions.ToArray();
        }));
        return result;
    }

    private static CompiledTimelineScript CompileEncounterScript(
        string source,
        out TimelineCompiledEncounterPlan plan,
        TimelineSchedule? schedule = null)
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "Sensor.cs");
        File.WriteAllText(path, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Sensor.cs", path, source)],
            Path.Combine(temp.Path, ".cache"),
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        var extraction = TimelineEncounterPlanExtractor.Extract(compile.Compiled!, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        plan = extraction.Plan!;
        return compile.Compiled!;
    }

    private static CompiledTimelineScript CompileJobScript(
        string source,
        out TimelineCompiledJobPlan plan,
        TimelineSchedule? schedule = null)
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "Job.cs");
        File.WriteAllText(path, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Job.cs", path, source)],
            Path.Combine(temp.Path, ".cache"),
            TimelineScriptKind.Job,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        plan = extraction.Plan!;
        return compile.Compiled!;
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

    private sealed class StubRotation(IReadOnlyList<Command> namedCommands) : IRotationCallbackHost
    {
        public string Name => "sensor-test";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public IReadOnlyList<Command> NamedCommands { get; } = namedCommands;
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("sensor-test");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private static readonly IReadOnlySet<string> EmptySet = new HashSet<string>(StringComparer.Ordinal);
}
