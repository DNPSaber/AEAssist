using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Dalamud.Game.DutyState;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ActionTarget = AEAssist4.CombatRoutine.Contracts.ActionTarget;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests.Scheduling;

// CombatLog 与 CombatRoutineService / CombatScheduler / Facade / TargetSelector 集成测试。
[Collection(CombatLogCollection.Name)]
public sealed class CombatLogIntegrationTests : IDisposable
{
    private readonly string _tempDir;

    public CombatLogIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ae4-combatlog-int", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        CombatLog.ClearCurrent();
    }

    public void Dispose()
    {
        CombatLog.ClearCurrent();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void CountdownCancelThenWipeThenKillCreatesSeparateJsonlFilesWithExpectedEndReasons()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = new EntitySnapshot(
            200, 9001, CombatEntityCategory.Hostile, new(0, 0, 5), 1f, 0f,
            null, false, null, null, true, true, false, false, 100_000, 100_000, 0, 0, null);
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemy.ObjectId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            ContentId = 777,
            InCombat = false,
            CountdownRemainingMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });

        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) => method.Name switch
        {
            nameof(IMemApiDuty.DutyName) => "TestDuty",
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var dutyState = new StubDutyState();
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = new CombatRoutineService(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras),
            duty: duty,
            dutyState: dutyState);

        var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 1) Cancelled countdown -> countdown_cancelled
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            ContentId = 777,
            InCombat = false,
            CountdownRemainingMs = 12_000,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Assert.True(session.IsFightActive);

        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            ContentId = 777,
            InCombat = false,
            CountdownRemainingMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Assert.False(session.IsFightActive);

        // 2) Countdown -> pull window -> combat -> wipe
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            ContentId = 777,
            InCombat = false,
            CountdownRemainingMs = 200,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Assert.True(session.IsFightActive);

        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            ContentId = 777,
            InCombat = true,
            CombatElapsedMs = 500,
            CountdownRemainingMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 300, service, hotkeys, timeline, dispatcher);
        Assert.True(session.IsFightActive);

        dutyState.RaiseWiped(new StubDutyEventArgs());
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            ContentId = 777,
            InCombat = false,
            CombatElapsedMs = null,
            CountdownRemainingMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Assert.False(session.IsFightActive);

        // 3) New pull -> combat ended
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            ContentId = 777,
            InCombat = true,
            CombatElapsedMs = 0,
            CountdownRemainingMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Assert.True(session.IsFightActive);

        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            ContentId = 777,
            InCombat = false,
            CombatElapsedMs = null,
            CountdownRemainingMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Assert.False(session.IsFightActive);

        var files = Directory.GetFiles(session.CombatsDirectory, "*.jsonl")
            .OrderBy(static p => p, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(3, files.Length);

        Assert.Equal("countdown_cancelled", ReadEndReason(files[0]));
        Assert.Equal("wipe", ReadEndReason(files[1]));
        Assert.Equal("combat_ended", ReadEndReason(files[2]));

        // Verify start metadata on first fight
        var firstStart = ReadAllRecords(files[0])[0];
        var startData = firstStart.GetProperty("d");
        Assert.Equal("TestDuty", startData.GetProperty("dutyName").GetString());
        Assert.Equal("Bard", startData.GetProperty("jobId").GetString());
        Assert.Equal("BRD", startData.GetProperty("jobCode").GetString());
        Assert.Equal("countdown", startData.GetProperty("trigger").GetString());
    }

    [Fact]
    public void AcrDebugLogWritesToCombatJsonlEvenWhenCoreLoggerMinimumLevelIsInfo()
    {
        var coreLogDir = Path.Combine(_tempDir, "corelog");
        Directory.CreateDirectory(coreLogDir);
        CoreLogger.Initialize(coreLogDir);
        CoreLogger.SetMinimumLevel(LogLevel.Info);

        try
        {
            Assert.Equal(LogLevel.Info, CoreLogger.MinimumLevel);

            var clock = new FakeClock(1_000);
            using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
            CombatLog.SetCurrent(session);
            var start = new CombatLogStartInfo(
                TerritoryId: 900,
                ContentId: null,
                DutyName: null,
                JobId: "Bard",
                JobCode: "BRD",
                RotationKey: "bard-ai",
                RotationName: "BardAI",
                RuntimeSessionId: 1,
                Trigger: CombatStartTrigger.InCombat,
                EncounterTimeline: null,
                JobTimeline: null,
                VerboseLog: false,
                CoreVersion: "1.0.0-test",
                StartedAtMonoMs: 1_000);
            session.BeginFight(in start);
            var filePath = session.ActiveFilePath!;

            using var services = new ServiceCollection()
                .AddSingleton<IClock>(clock)
                .BuildServiceProvider();
            using var pluginInterface = new MockPluginInterface(new MockUiBuilder());
            using var facade = new CombatRoutineHostAbilitiesFacade(
                "BardAI",
                new MockCommandManager(),
                new MockChatGui(),
                new MockToastGui(),
                pluginInterface,
                services);

            // Emit 61 Debug logs within the same 1s window; 60 should land immediately and 1 is suppressed.
            for (var i = 0; i < 61; i++)
                facade.Log.Debug($"dbg-msg-{i}");

            // Advance 1s to open a fresh quota window and verify the suppressed count is reported.
            clock.Advance(1_000);
            facade.Log.Debug("dbg-msg-after-window");

            session.EndFight(CombatEndReason.CombatEnded);

            var records = ReadAllRecords(filePath);
            var acrRecords = records.Where(r => r.GetProperty("ev").GetString() == "acr.log").ToArray();
            Assert.Equal(61, acrRecords.Length);

            var first = acrRecords[0];
            Assert.Equal("acr", first.GetProperty("cat").GetString());
            Assert.Equal("dbg", first.GetProperty("lvl").GetString());
            Assert.Equal("BardAI", first.GetProperty("src").GetString());
            Assert.Equal("dbg-msg-0", first.GetProperty("msg").GetString());

            var last = acrRecords[^1];
            Assert.Equal("dbg-msg-after-window", last.GetProperty("msg").GetString());
            Assert.Equal(1, last.GetProperty("d").GetProperty("suppressed").GetInt32());
        }
        finally
        {
            CoreLogger.ResetMinimumLevel();
            CoreLogger.Shutdown();
        }
    }

    [Fact]
    public void SchedulerMitigationBmrTargetAndEncounterEventsEmitWithoutPerFrameSpam()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Warrior, Role = JobRole.Tank, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));

        const ulong bossId = 300;
        const ulong unattackableFriendlyId = 301;
        const uint heavySwingId = 31;
        const uint vengeanceId = 44;
        const uint unavailableItemId = 9999;

        var boss = new EntitySnapshot(
            bossId, 9100, CombatEntityCategory.Hostile, new(0, 0, 2), 1f, 0f,
            null, true, 7001, 2_000, true, true, false, true, 100_000, 100_000, 0, 0, player.ObjectId)
        {
            IsBoss = true,
            CastTargetObjectId = player.ObjectId
        };
        var friendly = new EntitySnapshot(
            unattackableFriendlyId, 9101, CombatEntityCategory.Friendly, new(1, 0, 2), 1f, 0f,
            null, false, null, null, true, false, false, false, 10_000, 10_000, 0, 0, null);
        world.SetEntities([new(player, "Player"), new(boss, "Boss"), new(friendly, "Npc")]);
        world.SetCurrentTarget(bossId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            InCombat = true,
            CombatElapsedMs = 1_000,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });

        world.DeclareRange(
        [
            SimulatedActionSpec.Gcd(heavySwingId, rangeYalms: 3),
            SimulatedActionSpec.Ogcd(vengeanceId, recastMs: 120_000, rangeYalms: 0)
        ]);

        var bmrMoving = false;
        var bmrRaidwide = 4.0f;
        var plugins = CreateBmrPluginInterface(() => bmrMoving, () => bmrRaidwide);

        var mitInvocations = 0;
        var catalog = new ActionCatalog(
        [
            new(new("heavy_swing"), ContractActionKind.Gcd, heavySwingId, ActionTargetCompatibility.Hostile, false),
            new(new("vengeance"), ContractActionKind.Ogcd, vengeanceId, ActionTargetCompatibility.Self, false),
            new(new("bad_potion"), ContractActionKind.Potion, unavailableItemId, ActionTargetCompatibility.Self, false)
        ]);

        var emitStep = 0;
        ResolverCallback gcdResolver = (_, _) => emitStep switch
        {
            0 => ResolverResult.Execute(new ActionIntent(new("heavy_swing"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test-gcd")),
            1 => ResolverResult.Execute(new ActionIntent(new("heavy_swing"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(unattackableFriendlyId), Source: "test-reject")),
            _ => ResolverResult.Execute(new ActionIntent(new("vengeance"), ContractActionKind.Ogcd, ActionLane.Gcd, ActionTarget.Self, Source: "test-fail"))
        };
        MitigationCallback mitResolver = (_, _, _) =>
        {
            mitInvocations++;
            // First mitigation request declined to trigger req.mit.skip; second returns Vengeance.
            return mitInvocations == 1
                ? null
                : new MitigationAction(new("vengeance"), ActionTarget.Self);
        };

        var sessionKey = PackageSessionKey.Create("test-war");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var frozen = Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "gcd", gcdResolver)
            .Mitigation(mitResolver)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("test.war.pkg"), new RotationId("test.war.rot")),
            "test-war",
            "test",
            [JobId.Warrior],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Gcd:gcd"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, gcdResolver)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Mitigation = registry.Register(sessionKey, PackageCallbackKind.Mitigation, mitResolver)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => method.Name switch
        {
            "get_Definition" => RotationUi.Empty,
            "get_ContractSettings" => new Dictionary<string, SettingValue>(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoMitigation = true },
            TargetSelector = new TargetSelectorSettings { Enabled = true }
        };

        var auras = CombatRoutineServiceStubs.Aura();
        var partialLossSource = new EventOverrideSource(world);
        var memTargets = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                SetWorldTarget((ulong)args![0]!),
            nameof(IMemApiTarget.TryClearTarget) => SetWorldTarget(null),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var targetSelector = new TargetSelectorService(config, memTargets, []);

        bool SetWorldTarget(ulong? id)
        {
            world.SetCurrentTarget(id);
            return true;
        }
        using var service = new CombatRoutineService(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            partialLossSource,
            config,
            plugins,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras),
            targetSelector: targetSelector);
        service.IsEnabled = true;
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("test-war", "test-war.dll", proxy, ui, metadata.Identity, sessionKey));

        var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // Frame 1 (t=1100): Boss casts Raidwide + Headmarker + partial EventLoss; target selector switches from null to boss;
        // BMR hints logged once; mitigation skipped once; GCD heavy_swing submitted ok.
        world.SetCurrentTarget(null);
        partialLossSource.SupportsEnemyListOverride = false;
        partialLossSource.PendingLoss = new EventLoss(EventLossKind.Partial, "SequenceGap");
        partialLossSource.PendingEvents.Add(new CombatEvent(CombatEventKind.CastStarted, bossId, 7001, world.MonotonicTimeMs, 1, 10, player.ObjectId));
        partialLossSource.PendingEvents.Add(new CombatEvent(CombatEventKind.Headmarker, bossId, 0, world.MonotonicTimeMs, 2, 11, player.ObjectId, AuxiliaryValue: 123));
        partialLossSource.PendingEvents.Add(new CombatEvent(CombatEventKind.MapEffect, 0, 0, world.MonotonicTimeMs, 3, 12, AuxiliaryValue: 5));
        // Player auto-attack (id 7) should be filtered out of enc.event.
        partialLossSource.PendingEvents.Add(new CombatEvent(CombatEventKind.ActionEffect, player.ObjectId, 7, world.MonotonicTimeMs, 4, 13, bossId));

        // Frame 1 with BMR raidwide=2.0s (impact=3100ms, within LeadMs=3000) and raidwide hint active.
        bmrRaidwide = 2.0f;
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);

        // Frame 2 (t=1800, +700ms): animation lock cleared while GCD still rolling; same BMR impact (1800+1300=3100ms, no duplicate hint);
        // confirm heavy_swing and emit Vengeance mitigation!
        bmrRaidwide = 1.3f;
        partialLossSource.PendingLoss = new EventLoss(EventLossKind.Complete, null);
        partialLossSource.PendingEvents.Add(new CombatEvent(CombatEventKind.ActionEffect, player.ObjectId, heavySwingId, world.MonotonicTimeMs, 1, 14, bossId));
        Step(world, clock, 700, service, hotkeys, timeline, dispatcher);

        // Frame 3 (t=3700, +1900ms): Toggle BMR HoldCasts=true -> new enc.bmr.hint; after GCD finishes, heavy_swing targets friendly -> target.reject + sched.submit.fail.
        emitStep = 1;
        bmrMoving = true;
        Step(world, clock, 1_900, service, hotkeys, timeline, dispatcher);

        // Frame 4 (t=3800, +100ms): bad_potion fails ValidateLive -> sched.exec.not_usable + sched.submit.fail.
        emitStep = 2;
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);

        // End combat cleanly (Frame 5: out of combat clears BMR hints -> enc.bmr.hint #3 + combat.end).
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            InCombat = false,
            CombatElapsedMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        var activePath = session.ActiveFilePath!;
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Assert.False(session.IsFightActive);

        var records = ReadAllRecords(activePath);
        var eventIds = records.Select(r => r.GetProperty("ev").GetString()).ToArray();

        Assert.Contains("frame.event_loss", eventIds);
        Assert.Contains("target.enemy_list_unavailable", eventIds);
        Assert.Contains("target.switch", eventIds);
        Assert.Contains("target.reject", eventIds);
        Assert.Contains("sched.submit.ok", eventIds);
        Assert.Contains("sched.submit.fail", eventIds);
        Assert.Contains("sched.attempt", eventIds);
        Assert.Contains("sched.exec.not_usable", eventIds);
        Assert.Contains("req.mit.skip", eventIds);
        Assert.Contains("req.mit.trigger", eventIds);

        // BMR hints: Frame 1 emitted once, Frame 2 (same hint) did NOT emit duplicate, Frame 3 (HoldCasts=true) emitted, Frame 4 (same) did NOT emit, Frame 5 (out of combat) cleared raidwideAtMs.
        var bmrHints = records.Where(r => r.GetProperty("ev").GetString() == "enc.bmr.hint").ToArray();
        Assert.Equal(3, bmrHints.Length);
        Assert.False(bmrHints[0].GetProperty("d").GetProperty("holdCasts").GetBoolean());
        Assert.True(bmrHints[1].GetProperty("d").GetProperty("holdCasts").GetBoolean());
        Assert.Equal(JsonValueKind.Null, bmrHints[2].GetProperty("d").GetProperty("raidwideAtMs").ValueKind);

        // Encounter events: CastStarted, Headmarker, MapEffect present; player auto-attack ActionEffect (id=7) filtered out.
        var encEvents = records.Where(r => r.GetProperty("ev").GetString() == "enc.event").ToArray();
        var encKinds = encEvents.Select(e => e.GetProperty("d").GetProperty("kind").GetString()).ToArray();
        Assert.Contains("CastStarted", encKinds);
        Assert.Contains("Headmarker", encKinds);
        Assert.Contains("MapEffect", encKinds);
        Assert.DoesNotContain(encEvents, e => e.GetProperty("d").GetProperty("actionId").GetUInt32() == 7);
    }

    [Fact]
    public void MissingBmrPluginEmitsBmrUnavailableOncePerFight()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            InCombat = true,
            CombatElapsedMs = 100,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = new CombatRoutineService(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras));

        var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);

        var path = session.ActiveFilePath!;
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1234,
            InCombat = false,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);

        var records = ReadAllRecords(path);
        Assert.Single(records, r => r.GetProperty("ev").GetString() == "enc.bmr.unavailable");
    }

    [Fact]
    public void StartAndHeartbeatRecordCombatTogglesAndDutyModeAcrossToggleChanges()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Paladin, Role = JobRole.Tank, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 339,
            InCombat = true,
            CombatElapsedMs = 0,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings
            {
                AoeEnabled = false,
                BurstEnabled = false,
                AutoMitigation = true,
                AutoInterrupt = false,
                ProactiveAttackEnabled = true,
                DutyMode = CombatDutyMode.HighEnd
            }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = new CombatRoutineService(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras));

        var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // First combat frame emits combat.start; second emits initial combat.heartbeat.
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        var path = session.ActiveFilePath!;
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);

        // Toggle AoE back on mid-fight and advance past the 3s heartbeat interval.
        service.IsAoeEnabled = true;
        Step(world, clock, 3_100, service, hotkeys, timeline, dispatcher);

        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 339,
            InCombat = false,
            CombatElapsedMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);

        var records = ReadAllRecords(path);
        var startData = records.First(r => r.GetProperty("ev").GetString() == "combat.start").GetProperty("d");
        Assert.False(startData.GetProperty("aoeEnabled").GetBoolean());
        Assert.False(startData.GetProperty("burstEnabled").GetBoolean());
        Assert.True(startData.GetProperty("autoMitigation").GetBoolean());
        Assert.False(startData.GetProperty("autoInterrupt").GetBoolean());
        Assert.True(startData.GetProperty("proactiveAttack").GetBoolean());
        Assert.Equal("HighEnd", startData.GetProperty("dutyMode").GetString());

        var toggle = records.Single(r => r.GetProperty("ev").GetString() == "combat.toggle").GetProperty("d");
        Assert.Equal("aoe", toggle.GetProperty("toggle").GetString());
        Assert.True(toggle.GetProperty("value").GetBoolean());

        var heartbeats = records.Where(r => r.GetProperty("ev").GetString() == "combat.heartbeat").ToArray();
        Assert.True(heartbeats.Length >= 2);
        Assert.False(heartbeats[0].GetProperty("d").GetProperty("aoeEnabled").GetBoolean());
        Assert.False(heartbeats[0].GetProperty("d").GetProperty("burstEnabled").GetBoolean());
        Assert.True(heartbeats[^1].GetProperty("d").GetProperty("aoeEnabled").GetBoolean());
        Assert.Equal("HighEnd", heartbeats[^1].GetProperty("d").GetProperty("dutyMode").GetString());
    }

    [Fact]
    public void WeatherAndTargetSightingTelemetryEmitsOnEdgeAndResetsAcrossPulls()
    {
        var clock = new FakeClock(2_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));

        var bossUntargetable = new EntitySnapshot(
            200, 17819, CombatEntityCategory.Hostile, new(0, 0, 5), 2f, 0f,
            null, false, null, null, false, true, false, false, 100_000, 100_000, 0, 0, null)
        {
            BattleNpcNameId = 13501
        };
        var bossTargetable = bossUntargetable with { IsTargetable = true };
        var bossCloneSameDataId = bossTargetable with { ObjectId = 201 };
        var addTargetable = new EntitySnapshot(
            202, 17829, CombatEntityCategory.Hostile, new(4, 0, 5), 1f, 0f,
            null, false, null, null, true, true, false, false, 20_000, 20_000, 0, 0, null)
        {
            BattleNpcNameId = 13510
        };

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = new CombatRoutineService(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras));

        var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // Pull 1: start with WeatherId=149, boss untargetable on first frame.
        world.SetEntities([new(player, "Player"), new(bossUntargetable, "Fatebreaker")]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1238,
            InCombat = true,
            CombatElapsedMs = 0,
            WeatherId = 149,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        var pull1Path = session.ActiveFilePath!;

        // Same weather (149) -> no enc.weather; boss becomes targetable -> 1 enc.target_seen.
        world.SetEntities([new(player, "Player"), new(bossTargetable, "Fatebreaker")]);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 500, WeatherId = 149 });
        Step(world, clock, 500, service, hotkeys, timeline, dispatcher);

        // Weather transitions 149 -> 151, second entity with same DataId appears, and a new add DataId appears.
        world.SetEntities([
            new(player, "Player"),
            new(bossTargetable, "Fatebreaker"),
            new(bossCloneSameDataId, "Fatebreaker"),
            new(addTargetable, "Ice Veil")
        ]);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1_500, WeatherId = 151 });
        Step(world, clock, 1_000, service, hotkeys, timeline, dispatcher);

        // Steady frame at WeatherId=151 with same entities -> no duplicate enc.weather or enc.target_seen.
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 2_000, WeatherId = 151 });
        Step(world, clock, 500, service, hotkeys, timeline, dispatcher);

        // End pull 1.
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
        Step(world, clock, 200, service, hotkeys, timeline, dispatcher);
        Assert.False(session.IsFightActive);

        // Pull 2: start with WeatherId=149 and boss immediately targetable -> target_seen resets for new pull!
        world.SetEntities([new(player, "Player"), new(bossTargetable, "Fatebreaker")]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1238,
            InCombat = true,
            CombatElapsedMs = 0,
            WeatherId = 149,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });
        Step(world, clock, 200, service, hotkeys, timeline, dispatcher);
        var pull2Path = session.ActiveFilePath!;
        Assert.NotEqual(pull1Path, pull2Path);

        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
        Step(world, clock, 200, service, hotkeys, timeline, dispatcher);

        // Verify pull 1 records.
        var pull1 = ReadAllRecords(pull1Path);
        var start1 = pull1.Single(r => r.GetProperty("ev").GetString() == "combat.start").GetProperty("d");
        Assert.Equal(149, start1.GetProperty("weatherId").GetInt32());

        var weathers1 = pull1.Where(r => r.GetProperty("ev").GetString() == "enc.weather").ToArray();
        Assert.Single(weathers1);
        Assert.Equal("enc", weathers1[0].GetProperty("cat").GetString());
        Assert.Equal(149, weathers1[0].GetProperty("d").GetProperty("prev").GetInt32());
        Assert.Equal(151, weathers1[0].GetProperty("d").GetProperty("next").GetInt32());

        var targets1 = pull1.Where(r => r.GetProperty("ev").GetString() == "enc.target_seen").ToArray();
        Assert.Equal(2, targets1.Length);
        Assert.Equal(17819, targets1[0].GetProperty("d").GetProperty("dataId").GetInt32());
        Assert.Equal(13501, targets1[0].GetProperty("d").GetProperty("bnpcNameId").GetInt32());
        Assert.Equal("Fatebreaker", targets1[0].GetProperty("d").GetProperty("name").GetString());
        Assert.Equal(17829, targets1[1].GetProperty("d").GetProperty("dataId").GetInt32());
        Assert.Equal(13510, targets1[1].GetProperty("d").GetProperty("bnpcNameId").GetInt32());
        Assert.Equal("Ice Veil", targets1[1].GetProperty("d").GetProperty("name").GetString());

        // Verify pull 2 resets seen targets and emits Fatebreaker again without false weather edges.
        var pull2 = ReadAllRecords(pull2Path);
        var start2 = pull2.Single(r => r.GetProperty("ev").GetString() == "combat.start").GetProperty("d");
        Assert.Equal(149, start2.GetProperty("weatherId").GetInt32());
        Assert.DoesNotContain(pull2, r => r.GetProperty("ev").GetString() == "enc.weather");
        var targets2 = pull2.Where(r => r.GetProperty("ev").GetString() == "enc.target_seen").ToArray();
        Assert.Single(targets2);
        Assert.Equal(17819, targets2[0].GetProperty("d").GetProperty("dataId").GetInt32());
    }

    [Fact]
    public void EnvironmentalStatusesOnLocalPlayerAreLoggedWhileFriendlyPartyAndSelfBuffsRemainFiltered()
    {
        var clock = new FakeClock(3_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0-test", clock);
        CombatLog.SetCurrent(session);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));

        const ulong healerId = 205;
        const ulong bossId = 300;
        const uint puddlePoisonStatusId = 2750;
        const uint sentinelEnvStatusId = 2751;
        const uint healerPanhaimaStatusId = 2610;
        const uint playerSelfSprintStatusId = 50;

        var boss = new EntitySnapshot(
            bossId, 9200, CombatEntityCategory.Hostile, new(0, 0, 5), 2f, 0f,
            null, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, player.ObjectId)
        {
            IsBoss = true
        };
        world.SetEntities([new(player, "Player"), new(boss, "Boss")]);
        world.SetParty(
        [
            new PartyMemberSnapshot(1, player.ObjectId, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false),
            new PartyMemberSnapshot(2, healerId, JobId.Sage, 100, 100_000, 100_000, 10_000, 10_000, false)
        ]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = 1208,
            InCombat = true,
            CombatElapsedMs = 0,
            IsPvp = false,
            DutyState = DutyState.InProgress
        });

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        var eventSource = new EventOverrideSource(world);
        using var service = new CombatRoutineService(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            eventSource,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras));

        var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((_, _) => null);
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // Frame 1: environmental statuses (SourceId == 0 and 0xE0000000) plus friendly party buff & self buff on local player.
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.StatusApplied, 0UL, puddlePoisonStatusId, world.MonotonicTimeMs, 3, 1, player.ObjectId, AuxiliaryValue: 1));
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.StatusApplied, 0xE000_0000UL, sentinelEnvStatusId, world.MonotonicTimeMs, 3, 2, player.ObjectId, AuxiliaryValue: 1));
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.StatusApplied, healerId, healerPanhaimaStatusId, world.MonotonicTimeMs, 3, 3, player.ObjectId, AuxiliaryValue: 5));
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.StatusApplied, player.ObjectId, playerSelfSprintStatusId, world.MonotonicTimeMs, 3, 4, player.ObjectId, AuxiliaryValue: 1));
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        var activePath = session.ActiveFilePath!;

        // Frame 2: removal edges for all four statuses.
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.StatusRemoved, 0UL, puddlePoisonStatusId, world.MonotonicTimeMs, 3, 5, player.ObjectId));
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.StatusRemoved, 0xE000_0000UL, sentinelEnvStatusId, world.MonotonicTimeMs, 3, 6, player.ObjectId));
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.StatusRemoved, healerId, healerPanhaimaStatusId, world.MonotonicTimeMs, 3, 7, player.ObjectId));
        eventSource.PendingEvents.Add(new CombatEvent(CombatEventKind.StatusRemoved, player.ObjectId, playerSelfSprintStatusId, world.MonotonicTimeMs, 3, 8, player.ObjectId));
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);

        // End fight cleanly and flush JSONL.
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
        Step(world, clock, 100, service, hotkeys, timeline, dispatcher);
        Assert.False(session.IsFightActive);

        var encEvents = ReadAllRecords(activePath)
            .Where(r => r.GetProperty("ev").GetString() == "enc.event")
            .ToArray();

        // (a) Environmental statuses on local player are preserved and logged for both Applied and Removed.
        Assert.Contains(encEvents, e =>
            e.GetProperty("d").GetProperty("kind").GetString() == "StatusApplied"
            && e.GetProperty("d").GetProperty("actorId").GetUInt64() == 0UL
            && e.GetProperty("d").GetProperty("targetId").GetUInt64() == player.ObjectId
            && e.GetProperty("d").GetProperty("actionId").GetUInt32() == puddlePoisonStatusId);
        Assert.Contains(encEvents, e =>
            e.GetProperty("d").GetProperty("kind").GetString() == "StatusRemoved"
            && e.GetProperty("d").GetProperty("actorId").GetUInt64() == 0UL
            && e.GetProperty("d").GetProperty("targetId").GetUInt64() == player.ObjectId
            && e.GetProperty("d").GetProperty("actionId").GetUInt32() == puddlePoisonStatusId);
        Assert.Contains(encEvents, e =>
            e.GetProperty("d").GetProperty("kind").GetString() == "StatusApplied"
            && e.GetProperty("d").GetProperty("actorId").GetUInt64() == 0xE000_0000UL
            && e.GetProperty("d").GetProperty("targetId").GetUInt64() == player.ObjectId
            && e.GetProperty("d").GetProperty("actionId").GetUInt32() == sentinelEnvStatusId);
        Assert.Contains(encEvents, e =>
            e.GetProperty("d").GetProperty("kind").GetString() == "StatusRemoved"
            && e.GetProperty("d").GetProperty("actorId").GetUInt64() == 0xE000_0000UL
            && e.GetProperty("d").GetProperty("targetId").GetUInt64() == player.ObjectId
            && e.GetProperty("d").GetProperty("actionId").GetUInt32() == sentinelEnvStatusId);

        // (b) Regular friendly party-member buff and local player self-buff remain filtered out.
        Assert.DoesNotContain(encEvents, e => e.GetProperty("d").GetProperty("actionId").GetUInt32() == healerPanhaimaStatusId);
        Assert.DoesNotContain(encEvents, e => e.GetProperty("d").GetProperty("actionId").GetUInt32() == playerSelfSprintStatusId);
    }

    private static void Step(
        SimulatedCombatWorld world,
        FakeClock clock,
        long advanceMs,
        CombatRoutineService service,
        CombatRoutineHotkeys hotkeys,
        TimelineInterpreter timeline,
        IBindingDispatcher dispatcher)
    {
        clock.Advance(advanceMs);
        world.Advance(advanceMs);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
    }

    private static CombatRoutineHotkeys CreateHotkeys(IBindingDispatcher dispatcher) => new(
        new RotationUiService(),
        dispatcher,
        DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
        new HotkeyCapture());

    private static JsonElement[] ReadAllRecords(string path)
    {
        var lines = File.ReadAllLines(path, Encoding.UTF8);
        var elements = new JsonElement[lines.Length];
        for (var i = 0; i < lines.Length; i++)
        {
            using var doc = JsonDocument.Parse(lines[i]);
            elements[i] = doc.RootElement.Clone();
        }
        return elements;
    }

    private static string? ReadEndReason(string path)
    {
        var records = ReadAllRecords(path);
        return records[^1].GetProperty("d").GetProperty("endReason").GetString();
    }

    private static IDalamudPluginInterface CreateBmrPluginInterface(Func<bool> isMoving, Func<float> nextRaidwide)
    {
        var bmrPlugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var movingGate = DispatchProxyStub.Create<ICallGateSubscriber<bool>>((method, _) => method.Name switch
        {
            "get_HasFunction" => true,
            nameof(ICallGateSubscriber<bool>.InvokeFunc) => isMoving(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var raidwideGate = DispatchProxyStub.Create<ICallGateSubscriber<float>>((method, _) => method.Name switch
        {
            "get_HasFunction" => true,
            nameof(ICallGateSubscriber<float>.InvokeFunc) => nextRaidwide(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var maxCastGate = DispatchProxyStub.Create<ICallGateSubscriber<float>>((method, _) => method.Name switch
        {
            "get_HasFunction" => true,
            nameof(ICallGateSubscriber<float>.InvokeFunc) => float.MaxValue,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var defaultFloatGate = DispatchProxyStub.Create<ICallGateSubscriber<float>>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var defaultBoolGate = DispatchProxyStub.Create<ICallGateSubscriber<bool>>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var defaultIntGate = DispatchProxyStub.Create<ICallGateSubscriber<int>>((method, _) => DispatchProxyStub.Default(method.ReturnType));

        return DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
        {
            nameof(IDalamudPluginInterface.GetPluginConfigDirectory) => Path.GetTempPath(),
            "get_InstalledPlugins" => new[] { bmrPlugin },
            nameof(IDalamudPluginInterface.GetIpcSubscriber) when args is [string channel] => channel switch
            {
                "BossMod.Movement.IsMoving" => movingGate,
                "BossMod.Hints.NextRaidwideDamageIn" => raidwideGate,
                "BossMod.Hints.MaxCastTime" => maxCastGate,
                _ when method.ReturnType == typeof(ICallGateSubscriber<bool>) => defaultBoolGate,
                _ when method.ReturnType == typeof(ICallGateSubscriber<int>) => defaultIntGate,
                _ => defaultFloatGate
            },
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
    }

    private sealed class EventOverrideSource(SimulatedCombatWorld inner) : ICombatFrameSnapshotSource
    {
        public bool? SupportsEnemyListOverride { get; set; }
        public EventLoss PendingLoss { get; set; } = new(EventLossKind.Complete, null);
        public List<CombatEvent> PendingEvents { get; } = [];

        public long MonotonicTimeMs => inner.MonotonicTimeMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => inner.ReadHeader(sampledAtMs);
        public PlayerSnapshot? ReadPlayer() => inner.ReadPlayer();
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) => inner.TryReadCurrentTarget(out target);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) => inner.TryCopyEntities(destination, out count);
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) => inner.TryCopyParty(destination, out count);
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) => inner.TryCopyStatuses(destination, out count);
        public bool TryReadGauge(out JobGaugePayload gauge) => inner.TryReadGauge(out gauge);
        public bool TryReadEncounter(out EncounterSnapshot encounter) => inner.TryReadEncounter(out encounter);
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
            => inner.TryCopyActionStates(entries, destination, out count);
        public bool SupportsEnemyList => SupportsEnemyListOverride ?? inner.SupportsEnemyList;
        public bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count) => inner.TryCopyEnemyList(destination, out count);
        public void OnPublished() => inner.OnPublished();
        public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity) => inner.TryReadLiveEntity(objectId, out entity);

        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = PendingLoss;
            var count = Math.Min(PendingEvents.Count, destination.Length);
            for (var i = 0; i < count; i++)
                destination[i] = PendingEvents[i];
            PendingEvents.Clear();
            return count;
        }
    }

    private sealed class FakeClock(long startMs) : IClock
    {
        private long _elapsedMs = startMs;
        public long ElapsedMs => _elapsedMs;
        public long ElapsedMicroseconds => _elapsedMs * 1_000L;
        public void Advance(long deltaMs) => _elapsedMs += deltaMs;
    }

    private sealed class StubDutyState : IDutyState
    {
        public bool IsDutyStarted => true;
        public RowRef<Lumina.Excel.Sheets.ContentFinderCondition> ContentFinderCondition => default;
        public event IDutyState.DutyStartedDelegate? DutyStarted { add { } remove { } }
        public event IDutyState.DutyWipedDelegate? DutyWiped;
        public event IDutyState.DutyRecommencedDelegate? DutyRecommenced { add { } remove { } }
        public event IDutyState.DutyCompletedDelegate? DutyCompleted { add { } remove { } }
        public void RaiseWiped(IDutyStateEventArgs args) => DutyWiped?.Invoke(args);
    }

    private sealed class StubDutyEventArgs : IDutyStateEventArgs
    {
        public RowRef<Lumina.Excel.Sheets.TerritoryType> TerritoryType => default;
        public RowRef<Lumina.Excel.Sheets.ContentFinderCondition> ContentFinderCondition => default;
        public uint EventHandlerId => 0;
    }
}
