using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.DutyState;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 宿主「背对」能力回归：租约时限/目标锁定/参数解析，以及经真实
/// <see cref="CombatRoutineService"/> 帧序从时间轴脚本、直接上下文接口、<see cref="IFaceAwayControl"/>
/// 到本地玩家朝向的完整链路。
/// </summary>
public sealed class TimelineFaceAwayTests
{
    private const ulong TargetObjectId = 7;
    private const uint TestTerritoryId = 1238;

    [Fact]
    public void FrameworkHostCommandsExposesFaceAwaySpec()
    {
        Assert.Contains(FrameworkHostCommands.FaceAway, FrameworkHostCommands.All);
        Assert.True(FrameworkHostCommands.IsCommand(FrameworkHostCommands.FaceAway));
        var spec = FrameworkHostCommands.TryGetSpec(FrameworkHostCommands.FaceAway);
        Assert.NotNull(spec);
        var parameter = Assert.Single(spec!.Parameters!);
        Assert.Equal(FrameworkHostCommands.FaceAwayDurationArgument, parameter.Name);
        Assert.Equal(TimelineValueKind.DurationMs, parameter.Kind);
        Assert.False(parameter.Required);
        Assert.Equal(FrameworkHostCommands.FaceAwayDefaultDurationMs, parameter.DefaultValue!.Value.Int64);
    }

    [Fact]
    public void HostServicesExposesFaceAwayControl()
    {
        var control = DispatchProxyStub.Create<IFaceAwayControl>((method, _) =>
            DispatchProxyStub.Default(method.ReturnType));
        using var services = new ServiceCollection()
            .AddSingleton<IClock, Clock>()
            .AddSingleton(control)
            .BuildServiceProvider();
        using var pluginInterface = new MockPluginInterface(new MockUiBuilder());
        using var host = new CombatRoutineHostAbilitiesFacade(
            "test",
            new MockCommandManager(),
            new MockChatGui(),
            new MockToastGui(),
            pluginInterface,
            services);

        Assert.Same(control, host.Services.Get<IFaceAwayControl>());
    }

    [Fact]
    public void DurationArgumentsRequireKnownNonNegativeIntegerKind()
    {
        Assert.True(FrameworkHostCommands.TryResolveFaceAwayDuration(null, out var defaultValue));
        Assert.Equal(FrameworkHostCommands.FaceAwayDefaultDurationMs, defaultValue);
        Assert.True(FrameworkHostCommands.TryResolveFaceAwayDuration(
            new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                [FrameworkHostCommands.FaceAwayDurationArgument] = TimelineValue.FromDurationMs(1500),
            },
            out var duration));
        Assert.Equal(1500, duration);
        Assert.False(FrameworkHostCommands.TryResolveFaceAwayDuration(
            new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["duration"] = TimelineValue.FromDurationMs(1500),
            },
            out _));
        Assert.False(FrameworkHostCommands.TryResolveFaceAwayDuration(
            new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                [FrameworkHostCommands.FaceAwayDurationArgument] = TimelineValue.FromBool(true),
            },
            out _));
        Assert.False(FrameworkHostCommands.TryResolveFaceAwayDuration(
            new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                [FrameworkHostCommands.FaceAwayDurationArgument] = TimelineValue.FromInt64(-1),
            },
            out _));
    }

    [Fact]
    public void LeaseRefacesEveryFrameUntilDurationExpires()
    {
        var rotations = new List<float>();
        var controller = new TimelineFaceAwayController(CreateCombat(rotations));
        controller.Arm(1000, 500, TargetObjectId);

        controller.Tick(Frame(1000));
        Assert.True(controller.IsActive);
        Assert.Equal(MathF.PI, Assert.Single(rotations), 3);

        rotations.Clear();
        controller.Tick(Frame(1499));
        Assert.Equal(MathF.PI, Assert.Single(rotations), 3);

        rotations.Clear();
        controller.Tick(Frame(1500));
        Assert.False(controller.IsActive);
        Assert.Empty(rotations);
    }

    [Fact]
    public void OverlappingArmOnlyExtendsAndKeepsLockedTarget()
    {
        var rotations = new List<float>();
        var controller = new TimelineFaceAwayController(CreateCombat(rotations));
        controller.Arm(1000, 5000, TargetObjectId);
        controller.Arm(2000, 1000, 99);

        controller.Tick(Frame(
            5999,
            currentTarget: 99,
            entities: [Enemy(TargetObjectId, new Vector3(0, 0, 3)), Enemy(99, new Vector3(3, 0, 3))]));
        Assert.True(controller.IsActive);
        Assert.Equal(MathF.PI, Assert.Single(rotations), 3);

        rotations.Clear();
        controller.Tick(Frame(6000));
        Assert.False(controller.IsActive);
        Assert.Empty(rotations);
    }

    [Fact]
    public void LeaseStopsOnOutOfCombatDeathOrDisallowedTick()
    {
        var rotations = new List<float>();
        var controller = new TimelineFaceAwayController(CreateCombat(rotations));

        controller.Arm(1000, 500, TargetObjectId);
        controller.Tick(Frame(1000), allowed: false);
        Assert.False(controller.IsActive);

        controller.Arm(1000, 500, TargetObjectId);
        controller.Tick(Frame(1000, inCombat: false));
        Assert.False(controller.IsActive);

        controller.Arm(1000, 500, TargetObjectId);
        controller.Tick(Frame(1000, dead: true));
        Assert.False(controller.IsActive);
        Assert.Empty(rotations);
    }

    [Fact]
    public void ArmRejectsMissingCombatAndStopClearsLease()
    {
        var controller = new TimelineFaceAwayController(null);
        Assert.False(controller.Arm(1000, 500, TargetObjectId));
        Assert.False(controller.IsActive);
    }

    [Fact]
    public async Task ExternalArmUsesMonotonicClockBeforeFirstFrameAndReportsAccepted()
    {
        using var dir = new TemporaryDirectory();
        var timelinesRoot = TimelinePackTestFixture.TimelineRoot(dir.Path);
        Directory.CreateDirectory(timelinesRoot);
        var (service, world, uiSession, hotkeys, timeline, dispatcher) = CreateServiceHarness(dir.Path, timelinesRoot);
        await using var _ = uiSession;
        using var __ = service;

        var control = Assert.IsAssignableFrom<IFaceAwayControl>(service);
        world.Advance(1000);
        Assert.True(control.FaceAway(500));
        Assert.True(control.IsFaceAwayActive);

        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);
    }

    [Fact]
    public async Task FaceAwayReportsNotAcceptedWithoutCombat()
    {
        using var dir = new TemporaryDirectory();
        var timelinesRoot = TimelinePackTestFixture.TimelineRoot(dir.Path);
        Directory.CreateDirectory(timelinesRoot);
        var (service, _, uiSession, _, _, _) = CreateServiceHarness(
            dir.Path,
            timelinesRoot,
            withCombat: false);
        await using var _ = uiSession;
        using var __ = service;

        var control = Assert.IsAssignableFrom<IFaceAwayControl>(service);
        Assert.False(control.FaceAway(500));
        Assert.False(control.IsFaceAwayActive);
    }

    [Fact]
    public async Task TimelineCleanupPathsStopFaceAwayLease()
    {
        using var dir = new TemporaryDirectory();
        var timelinesRoot = TimelinePackTestFixture.TimelineRoot(dir.Path);
        WriteFaceAwayTimeline(timelinesRoot);
        TimelinePackTestFixture.EnsureIndex(dir.Path);
        var dutyState = new StubDutyState();
        var (service, _, uiSession, hotkeys, timeline, dispatcher) = CreateServiceHarness(
            dir.Path,
            timelinesRoot,
            dutyState);
        await using var _ = uiSession;
        using var __ = service;
        var control = Assert.IsAssignableFrom<IFaceAwayControl>(service);

        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(control.IsFaceAwayActive);

        service.SelectTimeline(null);
        Assert.False(control.IsFaceAwayActive);

        Assert.True(control.FaceAway(5000));
        service.ReloadTimeline();
        Assert.False(control.IsFaceAwayActive);

        Assert.True(control.FaceAway(5000));
        Assert.True(service.TryDebugJumpToPhase("p1", 0));
        Assert.False(control.IsFaceAwayActive);

        Assert.True(control.FaceAway(5000));
        dutyState.RaiseWiped(new StubDutyEventArgs());
        Assert.False(control.IsFaceAwayActive);
    }

    [Fact]
    public async Task TimelineCommandRunsThroughServiceFrameAndStopsWhenDisabled()
    {
        using var dir = new TemporaryDirectory();
        var timelinesRoot = TimelinePackTestFixture.TimelineRoot(dir.Path);
        WriteFaceAwayTimeline(timelinesRoot);
        TimelinePackTestFixture.EnsureIndex(dir.Path);
        var (service, world, uiSession, hotkeys, timeline, dispatcher) = CreateServiceHarness(dir.Path, timelinesRoot);
        await using var _ = uiSession;
        using var __ = service;

        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal("face-away", service.ActiveTimelineName);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);

        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(100);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 100 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);

        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(500);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 600 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0f, world.Player.FacingRadians);

        // 阶段时间触发的脚本直接调用 ctx.FaceAway(400)，不经过 UseCommand 字符串。
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(400);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1000 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);

        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(100);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1100 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);

        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(300);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1400 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0f, world.Player.FacingRadians);

        // 直接接口 IFaceAwayControl；暂停期间已在途租约继续生效，StopFaceAway 立即停止。
        var control = Assert.IsAssignableFrom<IFaceAwayControl>(service);
        Assert.True(control.FaceAway(5000));
        Assert.True(control.IsFaceAwayActive);
        service.IsPaused = true;
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(100);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1500 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);

        control.StopFaceAway();
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(100);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1600 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0f, world.Player.FacingRadians);

        // 停用循环立即取消任何残留租约。
        var args = new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
        {
            [FrameworkHostCommands.FaceAwayDurationArgument] = TimelineValue.FromDurationMs(5000),
        };
        Assert.True(service.InvokeNamedCommand(FrameworkHostCommands.FaceAway, "test", args));
        service.IsPaused = false;
        service.IsEnabled = false;
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(100);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1700 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0f, world.Player.FacingRadians);
    }

    private static IMemApiCombat CreateCombat(List<float> rotations) =>
        DispatchProxyStub.Create<IMemApiCombat>((method, args) =>
        {
            if (method.Name == nameof(IMemApiCombat.SetRotation)
                && args is { Length: 1 }
                && args[0] is float rotation)
            {
                rotations.Add(rotation);
                return null;
            }

            return DispatchProxyStub.Default(method.ReturnType);
        });

    private static CombatFrame Frame(
        long atMs,
        bool inCombat = true,
        bool dead = false,
        ulong? currentTarget = TargetObjectId,
        EntitySnapshot[]? entities = null)
    {
        var list = entities ?? [Enemy(TargetObjectId, new Vector3(0, 0, 3))];
        var encounter = new EncounterSnapshot(
            inCombat,
            inCombat ? Math.Max(0, atMs - 1000) : null,
            null,
            1,
            1,
            DutyState.InProgress,
            1,
            false,
            true,
            false,
            100);
        return new CombatFrame(
            new CombatFrameHeader(atMs, 1, 1),
            new PlayerSnapshot(1, JobId.Bard, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000, IsDead: dead, InCombat: inCombat)
            {
                CurrentTargetObjectId = currentTarget,
            },
            new CurrentTargetSnapshot(currentTarget),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            list,
            ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            encounter,
            default,
            new CombatEventBatch(atMs, atMs, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty),
            default,
            default,
            default);
    }

    private static EntitySnapshot Enemy(ulong objectId, Vector3 position) =>
        new(objectId, 100, CombatEntityCategory.Hostile, position, 1f, 0f, null, false, null, null,
            true, true, false, true, 10_000, 10_000, null, null, null);

    private static void WriteFaceAwayTimeline(string timelinesRoot)
    {
        const string encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "face-away",
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [ { "id": "p1", "name": "P1" } ]
                }
              }
            }
            """;
        var encounterDir = Path.Combine(timelinesRoot, "encounters", "default");
        Directory.CreateDirectory(encounterDir);
        var encounterPath = Path.Combine(encounterDir, "face-away.encounter.json");
        File.WriteAllText(encounterPath, encounterJson);
        using var doc = JsonDocument.Parse(encounterJson);
        var hash = TimelineScheduleHash.Of(
            TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encounterPath));

        var jobDir = Path.Combine(timelinesRoot, "jobs", TestTerritoryId.ToString(), "mch");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "FaceAway.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace HostFaceAwayScripts;
            public sealed class FaceAwayScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseEnter("p1").UseCommand(
                        FrameworkHostCommands.FaceAway,
                        FrameworkHostCommands.FaceAwayDurationArgument,
                        TimelineValue.FromDurationMs(500));
                    plan.AtPhaseTime("p1", 1000, windowMs: 200).Run(OnSecondSignal);
                }

                private static void OnSecondSignal(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.FaceAway(400);
                }
            }
            """);
        File.WriteAllText(Path.Combine(jobDir, "face-away.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "mch",
              "encounterId": "face-away",
              "encounterHash": "{{hash}}",
              "scripts": [ "scripts/FaceAway.cs" ]
            }
            """);
    }

    private static (
        CombatRoutineService Service,
        SimulatedCombatWorld World,
        IRotationUiSession UiSession,
        CombatRoutineHotkeys Hotkeys,
        TimelineInterpreter Timeline,
        IBindingDispatcher Dispatcher) CreateServiceHarness(
            string rootDir,
            string timelinesRoot,
            IDutyState? dutyState = null,
            bool withCombat = true)
    {
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings
            {
                IsEnabled = true,
                BurstEnabled = true,
                AoeEnabled = true,
            },
        };
        var world = new SimulatedCombatWorld();
        world.SetHeader(TestTerritoryId, 1);
        world.SetPlayer(SimulatedPlayer.Default with
        {
            Job = JobId.Machinist,
            Role = JobRole.RangedDps,
            Level = 100,
            PositionYalms = Vector3.Zero,
            FacingRadians = 0f,
        });
        world.SetEntities([new SimEntity(Enemy(TargetObjectId, new Vector3(0, 0, 3)), "Boss")]);
        world.SetCurrentTarget(TargetObjectId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = TestTerritoryId,
            InCombat = true,
            CountdownRemainingMs = null,
            CombatElapsedMs = 0,
            IsPvp = false,
            DutyState = DutyState.InProgress,
        });

        var actions = CombatRoutineServiceStubs.Action();
        var auras = CombatRoutineServiceStubs.Aura();
        var timelineSnapshot = new CombatTimelineService();
        var service = new CombatRoutineService(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            timelineSnapshot,
            new WorldProbe(config, actions, auras),
            dutyState: dutyState,
            pathLayout: TimelinePackTestFixture.CreateLayout(rootDir),
            combat: withCombat ? new MockMemApiCombat(world) : null);

        var identity = new RotationIdentity(new("face-away-pkg"), new("mch"));
        var rotation = new EmptyRotationHost();
        var uiService = new RotationUiService();
        var uiSession = uiService.CreateSession(
            identity,
            rotation.SessionKey,
            Path.Combine(rootDir, "settings", "mch"),
            new RotationUi([], [], []),
            new HashSet<string>(StringComparer.Ordinal));
        uiService.SetCurrent(uiSession);
        ((ICombatRoutineHost)service).SetCurrentRotation(
            new LoadedRotation("face-away-pkg", "face-away-pkg.dll", rotation, uiSession, identity, rotation.SessionKey));

        var dispatcher = new BindingDispatcher(service, uiService);
        var hotkeys = new CombatRoutineHotkeys(
            new RotationUiService(),
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());
        var timeline = new TimelineInterpreter();
        return (service, world, uiSession, hotkeys, timeline, dispatcher);
    }

    private sealed class EmptyRotationHost : IRotationCallbackHost
    {
        public string Name => "face-away-empty";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Machinist];
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("face-away-empty");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private sealed class StubDutyState : IDutyState
    {
        public bool IsDutyStarted => true;
        public RowRef<Lumina.Excel.Sheets.ContentFinderCondition> ContentFinderCondition => default;
        public event IDutyState.DutyStartedDelegate DutyStarted { add { } remove { } }
        public event IDutyState.DutyWipedDelegate? DutyWiped;
        public event IDutyState.DutyRecommencedDelegate DutyRecommenced { add { } remove { } }
        public event IDutyState.DutyCompletedDelegate DutyCompleted { add { } remove { } }
        public void RaiseWiped(IDutyStateEventArgs args) => DutyWiped?.Invoke(args);
    }

    private sealed class StubDutyEventArgs : IDutyStateEventArgs
    {
        public RowRef<Lumina.Excel.Sheets.TerritoryType> TerritoryType => default;
        public RowRef<Lumina.Excel.Sheets.ContentFinderCondition> ContentFinderCondition => default;
        public uint EventHandlerId => 0;
    }
}
