using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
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
        using var service = new CombatRoutineService(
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
        using var service = new CombatRoutineService(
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
    public void PresetPositionalBridgeDrivesActiveBossModRebornPresetOnlyWhileLoopRuns()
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

        var ipc = new InMemoryIpcHub { BossModLoaded = true };
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, BossModPresetPositionalBridge = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = new CombatRoutineService(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, ipc.Plugins,
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), worldProjection: new FixedWorldProjection());
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        void Frame()
        {
            world.Advance(100);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
        }

        Assert.True(config.CombatRoutine.BossModIntegrationEnabled);
        Assert.True(service.BossModStatus.PluginLoaded);
        Frame();
        InstallDummyRotation(service, JobId.Samurai);
        Frame();
        Frame();
        Assert.Equal(MeleePositionalAdvisor.Rear, ipc.InvokeGetDesiredPositional());
        Assert.Equal(new PresetCall("Add", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", "Rear"), ipc.PresetCalls[^1]);
        var callsAfterRear = ipc.PresetCalls.Count;
        Frame();
        Assert.True(ipc.PresetCalls.Count == callsAfterRear);

        world.Advance(2_500);
        Assert.True(world.TryUseAction(SamuraiActions.Shifu.CanonicalId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(9)).Succeeded);
        Frame();
        Assert.Equal(new PresetCall("Add", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", "Flank"), ipc.PresetCalls[^1]);

        service.IsPaused = true;
        Frame();
        Assert.Equal(new PresetCall("Clear", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", null), ipc.PresetCalls[^1]);

        service.IsPaused = false;
        Frame();
        Frame();
        Assert.Equal(new PresetCall("Add", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", "Flank"), ipc.PresetCalls[^1]);

        // 内置机制移动控制或副本流程启用时互斥关闭 BMR 身位桥接，防止双控抢方向。
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        Frame();
        Assert.Equal(new PresetCall("Clear", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", null), ipc.PresetCalls[^1]);
        config.Mechanics.ControlMovement = false;
        config.Mechanics.Enabled = false;
        Frame();
        Assert.Equal(new PresetCall("Add", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", "Flank"), ipc.PresetCalls[^1]);

        config.DutyFlow.Enabled = true;
        Frame();
        Assert.Equal(new PresetCall("Clear", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", null), ipc.PresetCalls[^1]);
        config.DutyFlow.Enabled = false;
        Frame();
        Assert.Equal(new PresetCall("Add", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", "Flank"), ipc.PresetCalls[^1]);

        config.CombatRoutine.BossModPresetPositionalBridge = false;
        Frame();
        Assert.Equal(new PresetCall("Clear", "Movement Only", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", null), ipc.PresetCalls[^1]);
        var count = ipc.PresetCalls.Count;
        Frame();
        Assert.True(ipc.PresetCalls.Count == count);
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
        using var service = new CombatRoutineService(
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

        public List<byte> PositionalChanges { get; } = [];
        public List<PresetCall> PresetCalls { get; } = [];
        public bool BossModLoaded { get; set; }
        public string? ActivePreset { get; set; } = "Movement Only";
        public IDalamudPluginInterface Plugins { get; }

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
            var bmrPlugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
            {
                "get_InternalName" => "BossModReborn",
                "get_IsLoaded" => true,
                _ => DispatchProxyStub.Default(method.ReturnType)
            });
            var bmrGetActive = DispatchProxyStub.Create<ICallGateSubscriber<string?>>((method, _) => method.Name switch
            {
                "get_HasFunction" => true,
                "InvokeFunc" => ActivePreset,
                _ => DispatchProxyStub.Default(method.ReturnType)
            });
            var bmrAdd = DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, string, bool>>((method, args) => method.Name switch
            {
                "get_HasFunction" => true,
                "InvokeFunc" => RecordPreset("Add", (string)args![0]!, (string)args[1]!, (string)args[2]!, (string)args[3]!),
                _ => DispatchProxyStub.Default(method.ReturnType)
            });
            var bmrClear = DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, bool>>((method, args) => method.Name switch
            {
                "get_HasFunction" => true,
                "InvokeFunc" => RecordPreset("Clear", (string)args![0]!, (string)args[1]!, (string)args[2]!, null),
                _ => DispatchProxyStub.Default(method.ReturnType)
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

            Plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
            {
                "GetPluginConfigDirectory" => Path.GetTempPath(),
                "get_InstalledPlugins" => BossModLoaded ? new[] { bmrPlugin } : Array.Empty<IExposedPlugin>(),
                "GetIpcProvider" => args?[0] switch
                {
                    CombatRoutineIpcProvider.AutorotationActiveChannel => autorotationProvider,
                    CombatRoutineIpcProvider.GetDesiredPositionalChannel => getPositionalProvider,
                    CombatRoutineIpcProvider.DesiredPositionalChangedChannel => changedProvider,
                    CombatRoutineIpcProvider.TriggerNoCastingChannel => triggerProvider,
                    CombatRoutineIpcProvider.EndNoCastingChannel => endProvider,
                    CombatRoutineIpcProvider.TriggerFaceAwayChannel => triggerFaceAwayProvider,
                    CombatRoutineIpcProvider.EndFaceAwayChannel => endFaceAwayProvider,
                    _ => throw new NotImplementedException()
                },
                "GetIpcSubscriber" => args?[0] switch
                {
                    "BossMod.Presets.GetActive" => bmrGetActive,
                    "BossMod.Presets.AddTransientStrategy" => bmrAdd,
                    "BossMod.Presets.ClearTransientStrategy" => bmrClear,
                    _ => DispatchProxyStub.Default(method.ReturnType)
                },
                _ => DispatchProxyStub.Default(method.ReturnType)
            });
        }

        public bool InvokeAutorotationActive() => _autorotationActive?.Invoke() ?? false;
        public byte InvokeGetDesiredPositional() => _getDesiredPositional?.Invoke() ?? 0;
        public void InvokeTriggerNoCasting(float duration) => _triggerNoCasting?.Invoke(duration);
        public void InvokeEndNoCasting() => _endNoCasting?.Invoke();
        public void InvokeTriggerFaceAway(float durationSeconds) => _triggerFaceAway?.Invoke(durationSeconds);
        public void InvokeEndFaceAway() => _endFaceAway?.Invoke();

        private bool RecordPreset(string kind, string preset, string module, string track, string? value)
        {
            PresetCalls.Add(new PresetCall(kind, preset, module, track, value));
            return true;
        }
    }

    private readonly record struct PresetCall(string Kind, string Preset, string Module, string Track, string? Value);
}
