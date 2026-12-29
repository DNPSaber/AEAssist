using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Timeline;

/// <summary>
/// <see cref="TimelineSessionCoordinator"/> 进本提前预热（<see cref="TimelineSessionCoordinator.PrewarmScope"/>）、
/// 后台计划提取/引用校验、切图取消过期代次与首帧亚毫秒挂载测试。
/// </summary>
public sealed class TimelineAsyncPrewarmTests
{
    private const uint TerritoryA = 1234u;
    private const uint TerritoryB = 1235u;

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"ae4-tl-prewarm-{Guid.NewGuid():N}");

        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                    Directory.Delete(Path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ignore transient file locks on Windows.
            }
        }
    }

    private sealed class StubRotation(IReadOnlyList<Command> commands) : IRotationCallbackHost
    {
        public string Name => "prewarm-timeline-test";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public IReadOnlyList<Command> NamedCommands { get; } = commands;
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("bard");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private sealed class RecordingDispatcher : IBindingDispatcher
    {
        public List<string> DispatchedCommands { get; } = [];

        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
        {
            DispatchedCommands.Add(binding.Name);
            return new(BindingDispatchOutcome.Accepted);
        }

        public BindingDispatchResult Dispatch(
            Binding binding,
            PackageSessionKey? sessionKey,
            string? invokerKey,
            IReadOnlyDictionary<string, TimelineValue>? arguments)
        {
            DispatchedCommands.Add(binding.Name);
            return new(BindingDispatchOutcome.Accepted);
        }

        public BindingDispatchResult Dispatch(
            PriorityRequestTemplate template,
            InvocationKind sourceKind,
            string sourceKey,
            PackageSessionKey? sessionKey = null)
            => new(BindingDispatchOutcome.Accepted);
    }

    private static IDalamudPluginInterface CreatePluginInterface(FileInfo assemblyLocation, string configDir) =>
        DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => assemblyLocation,
            "GetPluginConfigDirectory" => configDir,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    private static void WriteDutyTimeline(
        string configDir,
        string dutyKey,
        uint territoryId,
        string jobCommandName,
        uint sensorActionId)
    {
        var encDir = TimelinePackTestFixture.DutyTimelineDir(configDir, dutyKey);
        var encScriptsDir = Path.Combine(encDir, "scripts");
        Directory.CreateDirectory(encScriptsDir);

        File.WriteAllText(Path.Combine(encScriptsDir, "Sensor.cs"), $$"""
            using AEAssist4.CombatRoutine.Contracts;

            namespace PrewarmTimelineTests;

            public sealed class Sensor_{{dutyKey}} : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.DeclareVariable("route", "none", "go");
                    plan.OnCombatEvent("p1", CombatEventKind.ActionEffect, actionId: {{sensorActionId}}u).SetVariable("route", "go");
                }
            }
            """);

        var encPath = Path.Combine(encDir, "encounter.json");
        var encJson = $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "{{dutyKey}}",
              "territoryId": {{territoryId}},
              "scripts": [ "scripts/Sensor.cs" ],
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "transitions": [
                        { "targetPhaseId": "p2", "priority": 10, "trigger": { "kind": "Variable", "variableName": "route", "variableValue": "go" } }
                      ]
                    },
                    { "id": "p2" }
                  ]
                }
              }
            }
            """;
        File.WriteAllText(encPath, encJson);
        using var encDoc = JsonDocument.Parse(encJson);
        var encHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        var jobDir = TimelinePackTestFixture.JobDir(configDir, dutyKey, "bard");
        var jobScriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(jobScriptsDir);
        File.WriteAllText(Path.Combine(jobScriptsDir, "Job.cs"), $$"""
            using AEAssist4.CombatRoutine.Contracts;

            namespace PrewarmTimelineTests;

            public sealed class Job_{{dutyKey}} : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseEnter("p2").UseCommand("{{jobCommandName}}");
                }
            }
            """);

        File.WriteAllText(Path.Combine(jobDir, $"{dutyKey}.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "territoryId": {{territoryId}},
              "encounterId": "{{dutyKey}}",
              "encounterHash": "{{encHash}}",
              "scripts": [ "scripts/Job.cs" ]
            }
            """);
    }

    private static CombatFrame MakeFrame(long nowMs, uint territoryId, ulong sessionId = 1UL, CombatEvent[]? events = null) => new()
    {
        Header = new CombatFrameHeader(nowMs, 1, sessionId) { TerritoryId = territoryId },
        Encounter = new EncounterSnapshot(true, nowMs - 1_000, null, territoryId, 1, DutyState.InProgress, 1, false, true, false, 100),
        Player = new PlayerSnapshot { ObjectId = 1UL, InCombat = true },
        Events = new CombatEventBatch(nowMs, nowMs, default, events ?? [])
    };

    [Fact]
    public async Task PrewarmScopeCompilesAndExtractsOffThreadBeforeFirstFrameAndMountsImmediatelyOnTick()
    {
        using var dir = new TemporaryDirectory();
        var configDir = Path.Combine(dir.Path, "config");
        WriteDutyTimeline(configDir, "duty_a", TerritoryA, "cmd.north", 51001u);
        TimelinePackTestFixture.EnsureIndex(configDir);

        var pluginBin = Path.Combine(dir.Path, "bin", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(pluginBin)!);
        var pluginInterface = CreatePluginInterface(new FileInfo(pluginBin), configDir);
        var layout = TimelinePackTestFixture.CreateLayout(configDir);

        var frameworkDispatcher = new FrameworkDispatcher();
        frameworkDispatcher.MarkFrameworkThread();

        var timelineSnapshot = new CombatTimelineService();
        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(pluginInterface, layout),
            pluginInterface,
            timelineSnapshot,
            frameworkDispatcher,
            new Clock(),
            pathLayout: layout);

        var identity = new RotationIdentity(new("pkg"), new("bard"));
        var rotation = new StubRotation([new Command("cmd.north")]);
        var uiService = new RotationUiService();
        await using var uiSession = uiService.CreateSession(
            identity,
            rotation.SessionKey,
            Path.Combine(configDir, "settings"),
            new RotationUi([], [], []),
            new HashSet<string>(["cmd.north"], StringComparer.Ordinal));
        var active = new LoadedRotation("pkg", "pkg.dll", rotation, uiSession, identity, rotation.SessionKey);

        // 在任何帧 Tick 之前（模拟 TerritoryChanged 且 LocalPlayer == null）提前启动后台预热。
        coordinator.PrewarmScope(TerritoryA, active);
        var prewarmTask = coordinator.ActivePrewarmTaskForTest;
        Assert.NotNull(prewarmTask);
        await prewarmTask!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        frameworkDispatcher.OnFrameworkUpdate();
        Assert.True(coordinator.HasReadyPrewarmForTest);

        // 首帧直接原子采纳已编译并提取完毕的时间轴产物：脚本立即处于 Active，无需再次编译。
        var interpreter = new TimelineInterpreter();
        var bindingDispatcher = new RecordingDispatcher();
        var f1 = MakeFrame(1_000, TerritoryA);
        coordinator.Tick(in f1, active, interpreter, bindingDispatcher);

        var status = coordinator.GetStatus();
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, status.LoadOutcome);
        Assert.Equal(TimelineScriptRuntimeState.Active, status.ScriptState);
        Assert.Equal("duty_a", status.ActiveName);

        // 触发副本感知脚本切至 p2，校验职业脚本命令正常派发。
        var f2 = MakeFrame(1_500, TerritoryA, events: [new CombatEvent(CombatEventKind.ActionEffect, 100UL, 51001u, 1_500L, 1, 1UL, TargetObjectId: 1UL)]);
        coordinator.Tick(in f2, active, interpreter, bindingDispatcher);
        var f3 = MakeFrame(1_600, TerritoryA);
        coordinator.Tick(in f3, active, interpreter, bindingDispatcher);

        Assert.Equal("p2", coordinator.GetStatus().CurrentPhaseId);
        Assert.Contains("cmd.north", bindingDispatcher.DispatchedCommands);
    }

    [Fact]
    public async Task RapidPrewarmScopeSwitchCancelsStalePrewarmAndMountsOnlyLatestScope()
    {
        using var dir = new TemporaryDirectory();
        var configDir = Path.Combine(dir.Path, "config");
        WriteDutyTimeline(configDir, "duty_a", TerritoryA, "cmd.a", 52001u);
        WriteDutyTimeline(configDir, "duty_b", TerritoryB, "cmd.b", 52002u);
        TimelinePackTestFixture.EnsureIndex(configDir);

        var pluginBin = Path.Combine(dir.Path, "bin", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(pluginBin)!);
        var pluginInterface = CreatePluginInterface(new FileInfo(pluginBin), configDir);
        var layout = TimelinePackTestFixture.CreateLayout(configDir);

        var frameworkDispatcher = new FrameworkDispatcher();
        frameworkDispatcher.MarkFrameworkThread();

        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(pluginInterface, layout),
            pluginInterface,
            new CombatTimelineService(),
            frameworkDispatcher,
            new Clock(),
            pathLayout: layout);

        var identity = new RotationIdentity(new("pkg"), new("bard"));
        var rotation = new StubRotation([new Command("cmd.a"), new Command("cmd.b")]);
        var uiService = new RotationUiService();
        await using var uiSession = uiService.CreateSession(
            identity,
            rotation.SessionKey,
            Path.Combine(configDir, "settings"),
            new RotationUi([], [], []),
            new HashSet<string>(["cmd.a", "cmd.b"], StringComparer.Ordinal));
        var active = new LoadedRotation("pkg", "pkg.dll", rotation, uiSession, identity, rotation.SessionKey);

        coordinator.PrewarmScope(TerritoryA, active);
        var firstTask = coordinator.ActivePrewarmTaskForTest;
        coordinator.PrewarmScope(TerritoryB, active);
        var secondTask = coordinator.ActivePrewarmTaskForTest;

        if (firstTask is not null)
            await firstTask.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.NotNull(secondTask);
        await secondTask!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        frameworkDispatcher.OnFrameworkUpdate();

        var interpreter = new TimelineInterpreter();
        var bindingDispatcher = new RecordingDispatcher();
        var frameB = MakeFrame(1_000, TerritoryB);
        coordinator.Tick(in frameB, active, interpreter, bindingDispatcher);

        var status = coordinator.GetStatus();
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, status.LoadOutcome);
        Assert.Equal(TimelineScriptRuntimeState.Active, status.ScriptState);
        Assert.Equal("duty_b", status.ActiveName);
    }

    [Fact]
    public async Task InvalidJobScriptReferenceFailsCleanlyOffThreadInsideAsyncCoordinator()
    {
        using var dir = new TemporaryDirectory();
        var configDir = Path.Combine(dir.Path, "config");
        WriteDutyTimeline(configDir, "duty_badref", TerritoryA, "cmd.undeclared_missing", 53001u);
        TimelinePackTestFixture.EnsureIndex(configDir);

        var pluginBin = Path.Combine(dir.Path, "bin", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(pluginBin)!);
        var pluginInterface = CreatePluginInterface(new FileInfo(pluginBin), configDir);
        var layout = TimelinePackTestFixture.CreateLayout(configDir);

        var frameworkDispatcher = new FrameworkDispatcher();
        frameworkDispatcher.MarkFrameworkThread();

        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(pluginInterface, layout),
            pluginInterface,
            new CombatTimelineService(),
            frameworkDispatcher,
            new Clock(),
            pathLayout: layout);

        var identity = new RotationIdentity(new("pkg"), new("bard"));
        var rotation = new StubRotation([new Command("cmd.declared_only")]);
        var uiService = new RotationUiService();
        await using var uiSession = uiService.CreateSession(
            identity,
            rotation.SessionKey,
            Path.Combine(configDir, "settings"),
            new RotationUi([], [], []),
            new HashSet<string>(["cmd.declared_only"], StringComparer.Ordinal));
        var active = new LoadedRotation("pkg", "pkg.dll", rotation, uiSession, identity, rotation.SessionKey);

        // 1) 通过 PrewarmScope 后台校验无效引用。
        coordinator.PrewarmScope(TerritoryA, active);
        var prewarmTask = coordinator.ActivePrewarmTaskForTest;
        Assert.NotNull(prewarmTask);
        await prewarmTask!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        frameworkDispatcher.OnFrameworkUpdate();

        var interpreter = new TimelineInterpreter();
        var bindingDispatcher = new RecordingDispatcher();
        var frame = MakeFrame(1_000, TerritoryA);
        coordinator.Tick(in frame, active, interpreter, bindingDispatcher);

        var status = coordinator.GetStatus();
        Assert.Equal(EncounterTimelineLoadOutcome.InvalidReference, status.LoadOutcome);
        Assert.Contains("cmd.undeclared_missing", status.LastDiagnostic ?? string.Empty);
        Assert.Equal(TimelineScriptRuntimeState.None, status.ScriptState);
    }

    [Fact]
    public async Task PrewarmPostFailureClearsInFlightFlagAndAllowsTickRecovery()
    {
        using var dir = new TemporaryDirectory();
        var configDir = Path.Combine(dir.Path, "config");
        WriteDutyTimeline(configDir, "duty_a", TerritoryA, "cmd.recover_a", 54001u);
        WriteDutyTimeline(configDir, "duty_b", TerritoryB, "cmd.recover_b", 54002u);
        TimelinePackTestFixture.EnsureIndex(configDir);

        var pluginBin = Path.Combine(dir.Path, "bin", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(pluginBin)!);
        var pluginInterface = CreatePluginInterface(new FileInfo(pluginBin), configDir);
        var layout = TimelinePackTestFixture.CreateLayout(configDir);

        var identity = new RotationIdentity(new("pkg"), new("bard"));
        var rotation = new StubRotation([new Command("cmd.recover_a"), new Command("cmd.recover_b")]);
        var uiService = new RotationUiService();
        await using var uiSession = uiService.CreateSession(
            identity,
            rotation.SessionKey,
            Path.Combine(configDir, "settings"),
            new RotationUi([], [], []),
            new HashSet<string>(["cmd.recover_a", "cmd.recover_b"], StringComparer.Ordinal));
        var active = new LoadedRotation("pkg", "pkg.dll", rotation, uiSession, identity, rotation.SessionKey);

        // 场景 A：FrameworkDispatcher 尚未标记线程，PrewarmScope 后台 Post 抛 InvalidOperationException；
        // 后台 finally 必须原子清零在途标记，随后首帧 Tick 自动回退并正常加载，不永久卡死在 None。
        var unmarkedDispatcherA = new FrameworkDispatcher();
        using (var coordinatorA = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(pluginInterface, layout),
            pluginInterface,
            new CombatTimelineService(),
            unmarkedDispatcherA,
            new Clock(),
            pathLayout: layout))
        {
            coordinatorA.PrewarmScope(TerritoryA, active);
            var prewarmTaskA = coordinatorA.ActivePrewarmTaskForTest;
            Assert.NotNull(prewarmTaskA);
            await prewarmTaskA!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            Assert.False(coordinatorA.HasReadyPrewarmForTest);

            unmarkedDispatcherA.MarkFrameworkThread();
            var interpreterA = new TimelineInterpreter();
            var bindingDispatcherA = new RecordingDispatcher();
            var frameA = MakeFrame(1_000, TerritoryA);
            coordinatorA.Tick(in frameA, active, interpreterA, bindingDispatcherA);

            var statusA = coordinatorA.GetStatus();
            Assert.Equal(EncounterTimelineLoadOutcome.Loaded, statusA.LoadOutcome);
            Assert.Equal("duty_a", statusA.ActiveName);
        }

        // 场景 B：首帧 Tick 在预热在途时先进入 deferred 等待态，随后后台 Post 失败；
        // 下一帧 Tick 必须检测到在途标记已归零并自动恢复加载，而非因 needReload=false 永久卡死。
        var unmarkedDispatcherB = new FrameworkDispatcher();
        using (var coordinatorB = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(pluginInterface, layout),
            pluginInterface,
            new CombatTimelineService(),
            unmarkedDispatcherB,
            new Clock(),
            pathLayout: layout))
        {
            var interpreterB = new TimelineInterpreter();
            var bindingDispatcherB = new RecordingDispatcher();

            coordinatorB.PrewarmScope(TerritoryB, active);
            var prewarmTaskB = coordinatorB.ActivePrewarmTaskForTest;
            Assert.NotNull(prewarmTaskB);

            // 在后台预热尚未完成时触发首帧 Tick，进入 _deferredPrewarmScopeKey 分支。
            var frameB1 = MakeFrame(2_000, TerritoryB);
            coordinatorB.Tick(in frameB1, active, interpreterB, bindingDispatcherB);

            await prewarmTaskB!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            unmarkedDispatcherB.MarkFrameworkThread();
            var frameB2 = MakeFrame(2_100, TerritoryB);
            coordinatorB.Tick(in frameB2, active, interpreterB, bindingDispatcherB);

            var statusB = coordinatorB.GetStatus();
            Assert.Equal(EncounterTimelineLoadOutcome.Loaded, statusB.LoadOutcome);
            Assert.Equal("duty_b", statusB.ActiveName);
        }
    }
}
