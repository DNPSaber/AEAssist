using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

// 校验 AEAssist4 对外暴露的反向联动 IPC 通道：自动循环活跃态、期望身位广播去重、外部定时停手/解除以及外部背对触发/结束。
public sealed class CombatRoutineIpcProviderTests
{
    [Fact]
    public void ExposesAutorotationActiveAndPublishesPositionalChangesWithoutSteadyStateDuplicates()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            Level = 100
        });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var target = player with
        {
            ObjectId = 9,
            DataId = 200,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            PositionYalms = Vector3.UnitZ,
            FacingRadians = MathF.PI / 2,
            HitboxRadiusYalms = 1f,
            IsTargetable = true,
            IsDead = false,
            InCombat = true
        };
        world.SetEntities([new(player, "Player"), new(target, "Boss")]);
        world.SetCurrentTarget(9);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(SamuraiActions.Jinpu.CanonicalId, rangeYalms: 3f) with { ComboDurationMs = 30_000 },
            SimulatedActionSpec.Gcd(SamuraiActions.Shifu.CanonicalId, rangeYalms: 3f) with { ComboDurationMs = 30_000 }
        ]);
        Assert.True(world.TryUseAction(SamuraiActions.Jinpu.CanonicalId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(9)).Succeeded);

        var ipc = new InMemoryIpcHub();
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, ShowMeleePositionalIndicator = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, ipc.Plugins,
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), worldProjection: new FixedWorldProjection());
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 尚未加载 ACR 时 AutorotationActive 为 false，且不对外广播身位。
        Assert.False(ipc.InvokeAutorotationActive());
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MeleePositionalAdvisor.None, ipc.InvokeGetDesiredPositional());
        Assert.Empty(ipc.PositionalChanges);

        InstallDummyRotation(service, JobId.Samurai);
        Assert.True(ipc.InvokeAutorotationActive());

        // 首帧变为 Rear (1)，随后稳态帧不再重复发变更事件。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MeleePositionalAdvisor.Rear, ipc.InvokeGetDesiredPositional());
        Assert.Equal(new byte[] { MeleePositionalAdvisor.Rear }, ipc.PositionalChanges);

        // 连击变为 Shifu 后切换为 Flank (2)。
        world.Advance(2_500);
        Assert.True(world.TryUseAction(SamuraiActions.Shifu.CanonicalId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(9)).Succeeded);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MeleePositionalAdvisor.Flank, ipc.InvokeGetDesiredPositional());
        Assert.Equal(new byte[] { MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Flank }, ipc.PositionalChanges);

        Assert.Equal(MeleePositionalAdvisor.Flank, service.PositionalHint?.Desired);
        config.CombatRoutine.MeleePositionalStyle.AttackRange.Enabled = true;
        AdvanceFrame();
        Assert.NotNull(service.PositionalGuides?.Target);
        config.CombatRoutine.ShowMeleePositionalIndicator = false;
        AdvanceFrame();
        Assert.Null(service.PositionalHint);
        Assert.Null(service.PositionalGuides);
        config.CombatRoutine.ShowMeleePositionalIndicator = true;
        AdvanceFrame();
        Assert.NotNull(service.PositionalHint);

        // 暂停后 AutorotationActive 为 false，同时对外归零并推送 0。
        service.IsPaused = true;
        Assert.False(ipc.InvokeAutorotationActive());
        Assert.Null(service.PositionalGuides);
        Assert.Equal(MeleePositionalAdvisor.None, ipc.InvokeGetDesiredPositional());
        Assert.Equal(new byte[] { MeleePositionalAdvisor.Rear, MeleePositionalAdvisor.Flank, MeleePositionalAdvisor.None }, ipc.PositionalChanges);
        Assert.Null(service.PositionalHint);
        AdvanceFrame();
        Assert.Null(service.PositionalHint);
        Assert.NotNull(service.PositionalGuides?.Target);

        service.IsPaused = false;
        AdvanceFrame();
        Assert.NotNull(service.PositionalHint);
        service.IsStopped = true;
        Assert.Null(service.PositionalHint);
        Assert.Null(service.PositionalGuides);

        service.IsStopped = false;
        AdvanceFrame();
        Assert.NotNull(service.PositionalHint);
        service.IsEnabled = false;
        Assert.Null(service.PositionalHint);
        Assert.Null(service.PositionalGuides);

        service.IsEnabled = true;
        AdvanceFrame();
        Assert.NotNull(service.PositionalHint);
        service.Dispose();
        Assert.Null(service.PositionalHint);
        Assert.Null(service.PositionalGuides);

        void AdvanceFrame()
        {
            world.Advance(100);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
        }
    }

    [Fact]
    public void TriggerNoCastingSuppressesActionsUntilDurationExpiresOrEndNoCastingAndDoesNotMutateUserPause()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Samurai, Role = JobRole.MeleeDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var target = player with
        {
            ObjectId = 9,
            DataId = 200,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            InCombat = true
        };
        world.SetEntities([new(player, "Player"), new(target, "Boss")]);
        world.SetCurrentTarget(9);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.Declare(SimulatedActionSpec.Gcd(SamuraiActions.Hakaze.CanonicalId, rangeYalms: 3f));

        var suppressCalls = 0;
        IMemApiAction worldActions = world;
        var countingActions = DispatchProxyStub.Create<IMemApiAction>((method, args) =>
        {
            if (method.Name == nameof(IMemApiAction.SuppressCombatActions))
            {
                suppressCalls++;
                return null;
            }
            return method.Invoke(worldActions, args);
        });

        var ipc = new InMemoryIpcHub();
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            countingActions, auras, CombatRoutineServiceStubs.Client(), world, config, ipc.Plugins,
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras));
        service.IsEnabled = true;

        InstallSamuraiGcdRotation(service);
        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 非法或 0 时长不触发停手。
        ipc.InvokeTriggerNoCasting(0f);
        ipc.InvokeTriggerNoCasting(float.NaN);
        ipc.InvokeTriggerNoCasting(-1f);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.ExternalNoCasting);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.Equal(0, suppressCalls);

        // 触发 0.5s 停手：不改动用户 IsPaused，抑制动作执行并调用 SuppressCombatActions。
        var requestsBefore = world.ActionRequests;
        ipc.InvokeTriggerNoCasting(0.5f);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.IsPaused);
        Assert.True(ipc.InvokeAutorotationActive());
        Assert.True(service.Snapshot.HostState.ExternalNoCasting);
        Assert.True(service.Snapshot.HostState.ActionsSuppressed);
        Assert.Equal(requestsBefore, world.ActionRequests);
        Assert.Equal(1, suppressCalls);

        // EndNoCasting 立即解除外部停手；推进 GCD 冷却后可正常出手。
        ipc.InvokeEndNoCasting();
        world.Advance(2_500);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.ExternalNoCasting);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.True(world.ActionRequests > requestsBefore);

        // 重新触发 0.3s 后推进时间超过窗口，自动恢复。
        ipc.InvokeTriggerNoCasting(0.3f);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.HostState.ExternalNoCasting);

        world.Advance(300);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.ExternalNoCasting);

        // PvP 下不触发外部停手。
        ipc.InvokeTriggerNoCasting(2.0f);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = true, DutyState = DutyState.InProgress });
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.ExternalNoCasting);
    }

    [Fact]
    public void TriggerFaceAwayIpcFacesAwayUntilEndedOrExpired()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(1238, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = Vector3.Zero,
            FacingRadians = 0f,
        });
        var target = CombatRoutineServiceFixture.Enemy(9, 200) with
        {
            InCombat = true,
            PositionYalms = new Vector3(0, 0, 3),
        };
        world.SetEntities([new(target, "Boss")]);
        world.SetCurrentTarget(9);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });

        var ipc = new InMemoryIpcHub();
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true },
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            ipc.Plugins,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras),
            combat: new MockMemApiCombat(world));
        service.IsEnabled = true;
        InstallDummyRotation(service, JobId.Samurai);
        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        service.ProcessFrame(hotkeys, timeline, dispatcher);
        ipc.InvokeTriggerFaceAway(0.5f);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);

        ipc.InvokeEndFaceAway();
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0f, world.Player.FacingRadians);

        ipc.InvokeTriggerFaceAway(0.4f);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(400);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0f, world.Player.FacingRadians);
    }

    [Fact]
    public void ProactiveAttackIpcGetsSetsPersistsAndControlsOutOfCombatEngagement()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Samurai, Role = JobRole.MeleeDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var target = player with
        {
            ObjectId = 9,
            DataId = 200,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsTargetable = true,
            IsDead = false,
            InCombat = false,
            CurrentHp = 100,
            MaxHp = 100,
            PositionYalms = new Vector3(0f, 0f, 2f),
        };
        world.SetEntities([new(player, "Player"), new(target, "Dummy")]);
        world.SetCurrentTarget(9);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = false, IsPvp = false, DutyState = DutyState.None });
        world.Declare(SimulatedActionSpec.Gcd(SamuraiActions.Hakaze.CanonicalId, rangeYalms: 3f));

        var ipc = new InMemoryIpcHub();
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, ProactiveAttackEnabled = false }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, ipc.Plugins,
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras));
        service.IsEnabled = true;

        Assert.False(ipc.InvokeGetProactiveAttackEnabled());
        Assert.Equal(0, ipc.SaveConfigCalls);

        // 未加载 ACR 时 autorotationActive 与 isActive 均为 false。
        using (var doc = JsonDocument.Parse(ipc.InvokeGetProactiveAttackState()))
        {
            Assert.False(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("autorotationActive").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isEnabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isPaused").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isStopped").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isActive").GetBoolean());
        }

        InstallSamuraiGcdRotation(service);
        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 脱战且主动攻击关闭时，不发起攻击。
        var requestsBefore = world.ActionRequests;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(requestsBefore, world.ActionRequests);

        // 幂等写 false 不触发写盘。
        ipc.InvokeSetProactiveAttackEnabled(false);
        Assert.Equal(0, ipc.SaveConfigCalls);

        // 通过 IPC 开启主动攻击后应写盘且不影响运行态，下一脱战帧立即出手。
        ipc.InvokeSetProactiveAttackEnabled(true);
        Assert.True(ipc.InvokeGetProactiveAttackEnabled());
        Assert.True(config.CombatRoutine.ProactiveAttackEnabled);
        Assert.Equal(1, ipc.SaveConfigCalls);
        ipc.InvokeSetProactiveAttackEnabled(true);
        Assert.Equal(1, ipc.SaveConfigCalls);

        using (var doc = JsonDocument.Parse(ipc.InvokeGetProactiveAttackState()))
        {
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("autorotationActive").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isActive").GetBoolean());
        }

        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(world.ActionRequests > requestsBefore);

        // 暂停与停止不污染 enabled，但会使 autorotationActive 与 isActive 为 false。
        service.IsPaused = true;
        using (var doc = JsonDocument.Parse(ipc.InvokeGetProactiveAttackState()))
        {
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("autorotationActive").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isPaused").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isActive").GetBoolean());
        }

        service.IsPaused = false;
        service.IsStopped = true;
        using (var doc = JsonDocument.Parse(ipc.InvokeGetProactiveAttackState()))
        {
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("autorotationActive").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isStopped").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isActive").GetBoolean());
        }

        // Dispose 后正确注销全部主动攻击通道。
        service.Dispose();
        Assert.False(ipc.IsRegistered(CombatRoutineIpcProvider.GetProactiveAttackEnabledChannel));
        Assert.False(ipc.IsRegistered(CombatRoutineIpcProvider.SetProactiveAttackEnabledChannel));
        Assert.False(ipc.IsRegistered(CombatRoutineIpcProvider.GetProactiveAttackStateChannel));
    }

    [Fact]
    public void TargetSelectorIpcRegisteredAndDisposedWithCombatRoutineService()
    {
        var world = new SimulatedCombatWorld();
        var ipc = new InMemoryIpcHub();
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true },
            TargetSelector = new TargetSelectorSettings { Enabled = false, Priority = TargetSelectorPriority.Nearest },
        };
        var targetApi = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name switch
        {
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var selector = new TargetSelectorService(config, targetApi, []);
        var auras = CombatRoutineServiceStubs.Aura();
        var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, ipc.Plugins,
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras),
            targetSelector: selector);

        Assert.True(ipc.IsRegistered(TargetSelectorIpcProvider.GetEnabledChannel));
        Assert.True(ipc.IsRegistered(TargetSelectorIpcProvider.SetEnabledChannel));
        Assert.True(ipc.IsRegistered(TargetSelectorIpcProvider.GetPriorityChannel));
        Assert.True(ipc.IsRegistered(TargetSelectorIpcProvider.SetPriorityChannel));
        Assert.True(ipc.IsRegistered(TargetSelectorIpcProvider.GetConfigChannel));
        Assert.True(ipc.IsRegistered(TargetSelectorIpcProvider.SetConfigChannel));
        Assert.True(ipc.IsRegistered(TargetSelectorIpcProvider.GetStateChannel));

        Assert.False(ipc.InvokeGetTargetSelectorEnabled());
        ipc.InvokeSetTargetSelectorEnabled(true);
        Assert.True(config.TargetSelector.Enabled);
        Assert.True(ipc.InvokeSetTargetSelectorPriority((int)TargetSelectorPriority.LowestCurrentHp));
        Assert.Equal((int)TargetSelectorPriority.LowestCurrentHp, ipc.InvokeGetTargetSelectorPriority());

        selector.SetExternalSuspendAutoTarget(true);
        using (var doc = JsonDocument.Parse(ipc.InvokeGetTargetSelectorState()))
        {
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isExternalSuspended").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isSuspended").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isActive").GetBoolean());
            Assert.Equal("LowestCurrentHp", doc.RootElement.GetProperty("priorityName").GetString());
        }

        service.Dispose();
        Assert.False(ipc.IsRegistered(TargetSelectorIpcProvider.GetEnabledChannel));
        Assert.False(ipc.IsRegistered(TargetSelectorIpcProvider.SetEnabledChannel));
        Assert.False(ipc.IsRegistered(TargetSelectorIpcProvider.GetPriorityChannel));
        Assert.False(ipc.IsRegistered(TargetSelectorIpcProvider.SetPriorityChannel));
        Assert.False(ipc.IsRegistered(TargetSelectorIpcProvider.GetConfigChannel));
        Assert.False(ipc.IsRegistered(TargetSelectorIpcProvider.SetConfigChannel));
        Assert.False(ipc.IsRegistered(TargetSelectorIpcProvider.GetStateChannel));
    }

    private sealed class FixedWorldProjection : IMemApiWorldProjection
    {
        public bool TryGetProjection(out WorldProjection projection)
        {
            projection = new WorldProjection(Matrix4x4.Identity, new Vector2(800, 600));
            return true;
        }
    }

    private static void InstallDummyRotation(CombatRoutineService service, JobId job)
    {
        var sessionKey = PackageSessionKey.Create("ipc-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([]);
        ResolverCallback resolve = (_, _) => ResolverResult.NoDecision;
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "noop", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("ipc.test"), new RotationId("ipc.test.rot")),
            "ipc-test",
            "test",
            [job],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { ["Gcd:noop"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve) },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("ipc-test", "ipc-test.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private static void InstallSamuraiGcdRotation(CombatRoutineService service)
    {
        var sessionKey = PackageSessionKey.Create("ipc-sam");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var intent = new ActionIntent(SamuraiActions.Hakaze.Key, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test");
        var catalog = new ActionCatalog([
            new(SamuraiActions.Hakaze.Key, ContractActionKind.Gcd, SamuraiActions.Hakaze.CanonicalId, ActionTargetCompatibility.Hostile, false)
        ]);
        ResolverCallback resolve = (_, _) => ResolverResult.Execute(intent);
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "rule", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("ipc.sam"), new RotationId("ipc.sam.rot")),
            "ipc-sam",
            "test",
            [JobId.Samurai],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { ["Gcd:rule"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve) },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("ipc-sam", "ipc-sam.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private static CombatRoutineHotkeys CreateHotkeys(RecordingDispatcher dispatcher) =>
        new(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());

    private sealed class InMemoryIpcHub
    {
        private Func<bool>? _autorotationActive;
        private Func<byte>? _getDesiredPositional;
        private Action<float>? _triggerNoCasting;
        private Action? _endNoCasting;
        private Action<float>? _triggerFaceAway;
        private Action? _endFaceAway;
        private Func<bool>? _getProactiveAttackEnabled;
        private Action<bool>? _setProactiveAttackEnabled;
        private Func<string>? _getProactiveAttackState;
        private Func<bool>? _getTargetSelectorEnabled;
        private Action<bool>? _setTargetSelectorEnabled;
        private Func<int>? _getTargetSelectorPriority;
        private Func<int, bool>? _setTargetSelectorPriority;
        private Func<string>? _getTargetSelectorConfig;
        private Func<string, bool>? _setTargetSelectorConfig;
        private Func<string>? _getTargetSelectorState;

        public int SaveConfigCalls { get; private set; }
        public List<byte> PositionalChanges { get; } = [];
        public IDalamudPluginInterface Plugins { get; }

        public bool IsRegistered(string channel) => channel switch
        {
            CombatRoutineIpcProvider.AutorotationActiveChannel => _autorotationActive is not null,
            CombatRoutineIpcProvider.GetDesiredPositionalChannel => _getDesiredPositional is not null,
            CombatRoutineIpcProvider.TriggerNoCastingChannel => _triggerNoCasting is not null,
            CombatRoutineIpcProvider.EndNoCastingChannel => _endNoCasting is not null,
            CombatRoutineIpcProvider.TriggerFaceAwayChannel => _triggerFaceAway is not null,
            CombatRoutineIpcProvider.EndFaceAwayChannel => _endFaceAway is not null,
            CombatRoutineIpcProvider.GetProactiveAttackEnabledChannel => _getProactiveAttackEnabled is not null,
            CombatRoutineIpcProvider.SetProactiveAttackEnabledChannel => _setProactiveAttackEnabled is not null,
            CombatRoutineIpcProvider.GetProactiveAttackStateChannel => _getProactiveAttackState is not null,
            TargetSelectorIpcProvider.GetEnabledChannel => _getTargetSelectorEnabled is not null,
            TargetSelectorIpcProvider.SetEnabledChannel => _setTargetSelectorEnabled is not null,
            TargetSelectorIpcProvider.GetPriorityChannel => _getTargetSelectorPriority is not null,
            TargetSelectorIpcProvider.SetPriorityChannel => _setTargetSelectorPriority is not null,
            TargetSelectorIpcProvider.GetConfigChannel => _getTargetSelectorConfig is not null,
            TargetSelectorIpcProvider.SetConfigChannel => _setTargetSelectorConfig is not null,
            TargetSelectorIpcProvider.GetStateChannel => _getTargetSelectorState is not null,
            _ => false,
        };

        public InMemoryIpcHub()
        {
            var autorotationProvider = DispatchProxyStub.Create<ICallGateProvider<bool>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterFunc":
                        _autorotationActive = (Func<bool>)args![0]!;
                        return true;
                    case "UnregisterFunc":
                        _autorotationActive = null;
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
            var getPositionalProvider = DispatchProxyStub.Create<ICallGateProvider<byte>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterFunc":
                        _getDesiredPositional = (Func<byte>)args![0]!;
                        return true;
                    case "UnregisterFunc":
                        _getDesiredPositional = null;
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
            var changedProvider = DispatchProxyStub.Create<ICallGateProvider<byte, object?>>((method, args) =>
            {
                if (method.Name == "SendMessage")
                    PositionalChanges.Add((byte)args![0]!);
                return null;
            });
            var triggerProvider = DispatchProxyStub.Create<ICallGateProvider<float, object?>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterAction":
                        _triggerNoCasting = (Action<float>)args![0]!;
                        return true;
                    case "UnregisterAction":
                        _triggerNoCasting = null;
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
            var endProvider = DispatchProxyStub.Create<ICallGateProvider<object?>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterAction":
                        _endNoCasting = (Action)args![0]!;
                        return true;
                    case "UnregisterAction":
                        _endNoCasting = null;
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
            var triggerFaceAwayProvider = DispatchProxyStub.Create<ICallGateProvider<float, object?>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterAction":
                        _triggerFaceAway = (Action<float>)args![0]!;
                        return true;
                    case "UnregisterAction":
                        _triggerFaceAway = null;
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
            var endFaceAwayProvider = DispatchProxyStub.Create<ICallGateProvider<object?>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterAction":
                        _endFaceAway = (Action)args![0]!;
                        return true;
                    case "UnregisterAction":
                        _endFaceAway = null;
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });
            var getProactiveAttackProvider = CreateFuncProvider<bool>(f => _getProactiveAttackEnabled = f, () => _getProactiveAttackEnabled = null);
            var setProactiveAttackProvider = CreateActionProvider<bool>(a => _setProactiveAttackEnabled = a, () => _setProactiveAttackEnabled = null);
            var getProactiveAttackStateProvider = CreateFuncProvider<string>(f => _getProactiveAttackState = f, () => _getProactiveAttackState = null);
            var getTargetSelectorEnabledProvider = CreateFuncProvider<bool>(f => _getTargetSelectorEnabled = f, () => _getTargetSelectorEnabled = null);
            var setTargetSelectorEnabledProvider = CreateActionProvider<bool>(a => _setTargetSelectorEnabled = a, () => _setTargetSelectorEnabled = null);
            var getTargetSelectorPriorityProvider = CreateFuncProvider<int>(f => _getTargetSelectorPriority = f, () => _getTargetSelectorPriority = null);
            var setTargetSelectorPriorityProvider = CreateFunc1Provider<int, bool>(f => _setTargetSelectorPriority = f, () => _setTargetSelectorPriority = null);
            var getTargetSelectorConfigProvider = CreateFuncProvider<string>(f => _getTargetSelectorConfig = f, () => _getTargetSelectorConfig = null);
            var setTargetSelectorConfigProvider = CreateFunc1Provider<string, bool>(f => _setTargetSelectorConfig = f, () => _setTargetSelectorConfig = null);
            var getTargetSelectorStateProvider = CreateFuncProvider<string>(f => _getTargetSelectorState = f, () => _getTargetSelectorState = null);

            Plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
            {
                "GetPluginConfigDirectory" => Path.GetTempPath(),
                "get_InstalledPlugins" => Array.Empty<IExposedPlugin>(),
                "SavePluginConfig" => RecordSave(),
                "GetIpcProvider" => args?[0] switch
                {
                    CombatRoutineIpcProvider.AutorotationActiveChannel => autorotationProvider,
                    CombatRoutineIpcProvider.GetDesiredPositionalChannel => getPositionalProvider,
                    CombatRoutineIpcProvider.DesiredPositionalChangedChannel => changedProvider,
                    CombatRoutineIpcProvider.TriggerNoCastingChannel => triggerProvider,
                    CombatRoutineIpcProvider.EndNoCastingChannel => endProvider,
                    CombatRoutineIpcProvider.TriggerFaceAwayChannel => triggerFaceAwayProvider,
                    CombatRoutineIpcProvider.EndFaceAwayChannel => endFaceAwayProvider,
                    CombatRoutineIpcProvider.GetProactiveAttackEnabledChannel => getProactiveAttackProvider,
                    CombatRoutineIpcProvider.SetProactiveAttackEnabledChannel => setProactiveAttackProvider,
                    CombatRoutineIpcProvider.GetProactiveAttackStateChannel => getProactiveAttackStateProvider,
                    TargetSelectorIpcProvider.GetEnabledChannel => getTargetSelectorEnabledProvider,
                    TargetSelectorIpcProvider.SetEnabledChannel => setTargetSelectorEnabledProvider,
                    TargetSelectorIpcProvider.GetPriorityChannel => getTargetSelectorPriorityProvider,
                    TargetSelectorIpcProvider.SetPriorityChannel => setTargetSelectorPriorityProvider,
                    TargetSelectorIpcProvider.GetConfigChannel => getTargetSelectorConfigProvider,
                    TargetSelectorIpcProvider.SetConfigChannel => setTargetSelectorConfigProvider,
                    TargetSelectorIpcProvider.GetStateChannel => getTargetSelectorStateProvider,
                    _ => throw new NotImplementedException()
                },
                _ => DispatchProxyStub.Default(method.ReturnType)
            });
        }

        private object? RecordSave()
        {
            SaveConfigCalls++;
            return null;
        }

        private static ICallGateProvider<TRet> CreateFuncProvider<TRet>(Action<Func<TRet>> register, Action unregister) =>
            DispatchProxyStub.Create<ICallGateProvider<TRet>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterFunc":
                        register((Func<TRet>)args![0]!);
                        return true;
                    case "UnregisterFunc":
                        unregister();
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

        private static ICallGateProvider<T1, TRet> CreateFunc1Provider<T1, TRet>(Action<Func<T1, TRet>> register, Action unregister) =>
            DispatchProxyStub.Create<ICallGateProvider<T1, TRet>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterFunc":
                        register((Func<T1, TRet>)args![0]!);
                        return true;
                    case "UnregisterFunc":
                        unregister();
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

        private static ICallGateProvider<T1, object?> CreateActionProvider<T1>(Action<Action<T1>> register, Action unregister) =>
            DispatchProxyStub.Create<ICallGateProvider<T1, object?>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterAction":
                        register((Action<T1>)args![0]!);
                        return true;
                    case "UnregisterAction":
                        unregister();
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

        public bool InvokeAutorotationActive() => _autorotationActive?.Invoke() ?? false;
        public byte InvokeGetDesiredPositional() => _getDesiredPositional?.Invoke() ?? 0;
        public void InvokeTriggerNoCasting(float duration) => _triggerNoCasting?.Invoke(duration);
        public void InvokeEndNoCasting() => _endNoCasting?.Invoke();
        public void InvokeTriggerFaceAway(float durationSeconds) => _triggerFaceAway?.Invoke(durationSeconds);
        public void InvokeEndFaceAway() => _endFaceAway?.Invoke();
        public bool InvokeGetProactiveAttackEnabled() => _getProactiveAttackEnabled?.Invoke() ?? false;
        public void InvokeSetProactiveAttackEnabled(bool enabled) => _setProactiveAttackEnabled?.Invoke(enabled);
        public string InvokeGetProactiveAttackState() => _getProactiveAttackState?.Invoke() ?? "{}";
        public bool InvokeGetTargetSelectorEnabled() => _getTargetSelectorEnabled?.Invoke() ?? false;
        public void InvokeSetTargetSelectorEnabled(bool enabled) => _setTargetSelectorEnabled?.Invoke(enabled);
        public int InvokeGetTargetSelectorPriority() => _getTargetSelectorPriority?.Invoke() ?? 0;
        public bool InvokeSetTargetSelectorPriority(int priority) => _setTargetSelectorPriority?.Invoke(priority) ?? false;
        public string InvokeGetTargetSelectorConfig() => _getTargetSelectorConfig?.Invoke() ?? "{}";
        public bool InvokeSetTargetSelectorConfig(string json) => _setTargetSelectorConfig?.Invoke(json) ?? false;
        public string InvokeGetTargetSelectorState() => _getTargetSelectorState?.Invoke() ?? "{}";
    }
}
