using System.Numerics;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>验证冲突避险插件守卫对 BossModReborn 等插件的检测、缓存失效、自动关闭与全链路阻断行为。</summary>
public sealed class MechanicsPluginConflictGuardTests
{
    private sealed class FakeClock(long startMs = 0L) : IClock, AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMs { get; set; } = startMs;
        public long ElapsedMicroseconds => ElapsedMs * 1_000L;
    }

    private static IChatGui CreateRecordingChatGui(out List<string> infos, out List<string> errors)
    {
        var infoList = new List<string>();
        var errorList = new List<string>();
        infos = infoList;
        errors = errorList;
        return DispatchProxyStub.Create<IChatGui>((method, args) =>
        {
            if (args is { Length: > 0 })
            {
                var text = args[0] switch
                {
                    string s => s,
                    SeString se => se.TextValue,
                    _ => null
                };
                if (text is not null)
                {
                    if (method.Name == "PrintError")
                        errorList.Add(text);
                    else if (method.Name == "Print")
                        infoList.Add(text);
                }
            }
            return method.ReturnType != typeof(void) && method.ReturnType.IsValueType ? Activator.CreateInstance(method.ReturnType) : null;
        });
    }

    private sealed class KeyLocalization : ILocalization
    {
        public string CurrentLanguage => "zh-CN";
        public event Action? LanguageChanged { add { } remove { } }
        public void Reload() { }
        public void RegisterTranslations(string sourceId, System.Reflection.Assembly assembly) { }
        public void UnregisterTranslations(string sourceId) { }
        public string Translate(string key, params object?[] args) =>
            args.Length == 0 ? key : $"{key}:{string.Join(",", args)}";
    }

    private static IDalamudPluginInterface CreateTrackingProxy(
        out Func<int> getSaveCount,
        out Func<int> getQueryCount,
        out Action<IReadOnlyList<IExposedPlugin>, bool> setPlugins,
        out Action<bool> setThrowOnQuery)
    {
        var saveCount = 0;
        var queryCount = 0;
        var throwOnQuery = false;
        IReadOnlyList<IExposedPlugin> currentPlugins = [];
        IDalamudPluginInterface.ActivePluginsChangedDelegate? changed = null;

        var proxy = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) =>
        {
            switch (method.Name)
            {
                case "get_InstalledPlugins":
                    queryCount++;
                    if (throwOnQuery)
                        throw new InvalidOperationException("plugin query failed");
                    return currentPlugins;
                case "SavePluginConfig":
                    saveCount++;
                    return null;
                case "add_ActivePluginsChanged":
                    changed += (IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!;
                    return null;
                case "remove_ActivePluginsChanged":
                    changed -= (IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!;
                    return null;
                default:
                    return method.ReturnType != typeof(void) && method.ReturnType.IsValueType ? Activator.CreateInstance(method.ReturnType) : null;
            }
        });

        getSaveCount = () => saveCount;
        getQueryCount = () => queryCount;
        setPlugins = (plugins, notify) =>
        {
            currentPlugins = plugins;
            if (notify)
                changed?.Invoke(null!);
        };
        setThrowOnQuery = flag => throwOnQuery = flag;
        return proxy;
    }

    private static CombatFrame CreateActiveCombatFrame(long sampledAtMs = 1_000L) => new()
    {
        Header = new CombatFrameHeader
        {
            SampledAtMs = sampledAtMs,
            RuntimeSessionId = 1UL,
            TerritoryId = 1193u
        },
        Encounter = new EncounterSnapshot
        {
            DutyState = DutyState.InProgress,
            InCombat = true,
            IsPvp = false,
            TerritoryId = 1193u
        },
        Player = new PlayerSnapshot
        {
            ObjectId = 100UL,
            JobId = JobId.BlackMage,
            Level = 100,
            InCombat = true,
            IsDead = false,
            PositionYalms = new Vector3(0f, 0f, 4f)
        },
        Entities = new[]
        {
            new EntitySnapshot(
                ObjectId: 200UL,
                DataId: 9001u,
                Category: CombatEntityCategory.Hostile,
                PositionYalms: Vector3.Zero,
                HitboxRadiusYalms: 2.5f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: true,
                CurrentHp: 1_000_000,
                MaxHp: 1_000_000,
                CurrentMp: 0,
                MaxMp: 0,
                CurrentTargetObjectId: 100UL)
        }
    };

    [Theory]
    [InlineData("BossModReborn", true)]
    [InlineData("bossmodreborn", true)]
    [InlineData("BossMod", true)]
    [InlineData("BossModRebornCN", true)]
    [InlineData("BossModCN", true)]
    [InlineData("BossModLite", true)]
    [InlineData("VBM", true)]
    [InlineData("vbm", true)]
    [InlineData("Navex", false)]
    [InlineData("SomethingElse", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsConflictingInternalNameMatchesKnownAvoidancePlugins(string? internalName, bool expected)
    {
        Assert.Equal(expected, MechanicsPluginConflictGuard.IsConflictingInternalName(internalName));
    }

    [Fact]
    public void GuardIgnoresUnloadedPluginsDedupesMultipleAndHandlesQueryErrors()
    {
        var pluginInterface = CreateTrackingProxy(out _, out _, out var setPlugins, out var setThrow);
        var clock = new FakeClock(100);
        using var guard = new MechanicsPluginConflictGuard(pluginInterface, clock);

        setPlugins([
            new MockExposedPlugin("BossModReborn", "BossModReborn", isLoaded: false),
            new MockExposedPlugin("Navex", "Navex", isLoaded: true)
        ], false);
        Assert.False(guard.IsBlocked);
        Assert.Equal(string.Empty, guard.ConflictingPluginName);

        setPlugins([
            new MockExposedPlugin("BossModReborn", "BossModReborn", isLoaded: true),
            new MockExposedPlugin("bossmodreborn", "BossModReborn", isLoaded: true),
            new MockExposedPlugin("VBM", "Very Boss Mod", isLoaded: true)
        ], true);
        Assert.True(guard.IsBlocked);
        Assert.Equal("BossModReborn, Very Boss Mod", guard.ConflictingPluginName);

        setThrow(true);
        guard.InvalidateCache();
        Assert.False(guard.IsBlocked);
        Assert.Equal(string.Empty, guard.ConflictingPluginName);
    }

    [Fact]
    public void GuardCachesWithinIntervalAndRefreshesOnEventOrClockExpiry()
    {
        var pluginInterface = CreateTrackingProxy(out _, out var getQueryCount, out var setPlugins, out _);
        var clock = new FakeClock(1_000);
        using var guard = new MechanicsPluginConflictGuard(pluginInterface, clock);

        Assert.False(guard.IsBlocked);
        Assert.Equal(1, getQueryCount());

        // 1000ms 内缓存命中，不重复枚举插件列表。
        clock.ElapsedMs = 1_500;
        Assert.False(guard.IsBlocked);
        Assert.Equal(1, getQueryCount());

        // 无事件时超过 1000ms 自动重查并发现晚加载插件。
        setPlugins([new MockExposedPlugin("BossModReborn")], false);
        clock.ElapsedMs = 2_000;
        Assert.True(guard.IsBlocked);
        Assert.Equal("BossModReborn", guard.ConflictingPluginName);
        Assert.Equal(2, getQueryCount());

        // 事件触发立即失效缓存，无需等待重查窗口。
        setPlugins([], true);
        Assert.False(guard.IsBlocked);
        Assert.Equal(3, getQueryCount());
    }

    [Fact]
    public void EnforceAutoDisableTurnsOffEnabledAndRadarSavesOnceAndPreservesControlMovement()
    {
        var pluginInterface = CreateTrackingProxy(out var getSaveCount, out _, out var setPlugins, out _);
        var clock = new FakeClock(0);
        using var guard = new MechanicsPluginConflictGuard(pluginInterface, clock);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.Radar.Enabled = true;

        setPlugins([new MockExposedPlugin("BossModReborn")], true);

        Assert.True(guard.EnforceAutoDisableIfBlocked(config, out var disabledFirst));
        Assert.True(disabledFirst);
        Assert.False(config.Mechanics.Enabled);
        Assert.False(config.Mechanics.Radar.Enabled);
        Assert.True(config.Mechanics.ControlMovement);
        Assert.False(config.Mechanics.ComputeIsEffectivelyActive());
        Assert.Equal(1, getSaveCount());

        // 再次调用不重复落盘。
        Assert.True(guard.EnforceAutoDisableIfBlocked(config, out var disabledSecond));
        Assert.False(disabledSecond);
        Assert.Equal(1, getSaveCount());
    }

    [Fact]
    public void StartupConflictKeepsPipelineAndCoordinatorStrictlyLazy()
    {
        var pluginInterface = CreateTrackingProxy(out var getSaveCount, out _, out var setPlugins, out _);
        setPlugins([new MockExposedPlugin("BossModReborn")], false);
        var clock = new FakeClock(0);
        using var guard = new MechanicsPluginConflictGuard(pluginInterface, clock);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.Radar.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = true;

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var sensor = new AutoHazardSensor(new MockMemApiData());
        var hints = new MechanicsWorldHintsChannel();
        var unplanned = new MechanicsUnplannedHitTracker();
        var perception = new EncounterPerceptionPipeline(config, host, sensor, hints, conflictGuard: guard);
        using var coordinator = new MechanicsCoordinator(
            config, host, sensor, dispatcher, hints, unplanned,
            perceptionPipeline: perception,
            conflictGuard: guard);

        Assert.False(perception.RequiresFullFrameSampling);
        Assert.False(coordinator.RequiresFullFrameSampling);
        Assert.False(coordinator.IsRadarVisible);
        Assert.False(coordinator.Is3DProjectionEnabled);
        Assert.False(config.Mechanics.Enabled);
        Assert.False(config.Mechanics.Radar.Enabled);
        Assert.Equal(1, getSaveCount());

        var frame = CreateActiveCombatFrame(1_000L);
        perception.OnPreTargetFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.False(host.IsCatalogLoaded);
        Assert.False(dispatcher.IsAsyncThreadRunning);
        Assert.False(dispatcher.IsWorkspaceAllocated);
    }

    [Fact]
    public void HotLoadingConflictingPluginStopsRunningMechanicsAndClearsOutputs()
    {
        var pluginInterface = CreateTrackingProxy(out _, out _, out var setPlugins, out _);
        var clock = new FakeClock(0);
        using var guard = new MechanicsPluginConflictGuard(pluginInterface, clock);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.Radar.Enabled = true;
        config.Mechanics.Radar.ShowWorld3DOverlay = true;
        config.Mechanics.AsyncSolverEnabled = false;

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var sensor = new AutoHazardSensor(new MockMemApiData());
        var hints = new MechanicsWorldHintsChannel();
        var unplanned = new MechanicsUnplannedHitTracker();
        var simWorld = new AEAssist4.Simulation.SimulatedCombatWorld();
        var arbiter = new MovementArbiter(new MockMemApiMovement(simWorld), new MockMemApiNavigation(simWorld));
        var perception = new EncounterPerceptionPipeline(config, host, sensor, hints, movementArbiter: arbiter, conflictGuard: guard);
        using var coordinator = new MechanicsCoordinator(
            config, host, sensor, dispatcher, hints, unplanned,
            movementArbiter: arbiter,
            perceptionPipeline: perception,
            conflictGuard: guard);

        var frame1 = CreateActiveCombatFrame(1_000L);
        perception.OnPreTargetFrame(in frame1, isCombatPaused: false, isCombatStopped: false);
        coordinator.OnCombatFrame(in frame1, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coordinator.IsRadarVisible);
        Assert.True(coordinator.Is3DProjectionEnabled);

        // 热启 BossModReborn 并触发事件，验证 OnCombatFrame 路径彻底停机。
        setPlugins([new MockExposedPlugin("BossModReborn")], true);
        var frame2 = CreateActiveCombatFrame(1_100L);
        coordinator.OnCombatFrame(in frame2, isCombatPaused: false, isCombatStopped: false);

        Assert.False(config.Mechanics.Enabled);
        Assert.False(config.Mechanics.Radar.Enabled);
        Assert.False(coordinator.IsRadarVisible);
        Assert.False(coordinator.Is3DProjectionEnabled);
        Assert.False(coordinator.TryGetSnapshot(out _));
        Assert.False(dispatcher.IsAsyncThreadRunning);
        Assert.False(hints.IsMechanicsSolverActive);
        Assert.False(perception.DispatchExtendedNativeEvent(default, 1.1f, out var signalsWipe));
        Assert.False(signalsWipe);

        // 卸载后再开启并热启冲突插件，验证 OnFrameUnavailable 路径同样自动关停。
        setPlugins([], true);
        config.Mechanics.Enabled = true;
        config.Mechanics.Radar.Enabled = true;
        var frame3 = CreateActiveCombatFrame(1_200L);
        perception.OnPreTargetFrame(in frame3, isCombatPaused: false, isCombatStopped: false);
        coordinator.OnCombatFrame(in frame3, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coordinator.IsRadarVisible);

        setPlugins([new MockExposedPlugin("BossModReborn")], true);
        coordinator.OnFrameUnavailable();

        Assert.False(config.Mechanics.Enabled);
        Assert.False(config.Mechanics.Radar.Enabled);
        Assert.False(coordinator.IsRadarVisible);
        Assert.False(coordinator.TryGetSnapshot(out _));
    }

    [Fact]
    public void DebugStateProviderReportsConflictMetadata()
    {
        var pluginInterface = CreateTrackingProxy(out _, out _, out var setPlugins, out _);
        setPlugins([new MockExposedPlugin("BossModReborn")], false);
        var clock = new FakeClock(0);
        using var guard = new MechanicsPluginConflictGuard(pluginInterface, clock);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.Radar.Enabled = true;

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var simWorld = new AEAssist4.Simulation.SimulatedCombatWorld();
        var arbiter = new MovementArbiter(new MockMemApiMovement(simWorld), new MockMemApiNavigation(simWorld));
        using var coordinator = new MechanicsCoordinator(
            config, host, new AutoHazardSensor(new MockMemApiData()),
            dispatcher, new MechanicsWorldHintsChannel(), new MechanicsUnplannedHitTracker(),
            movementArbiter: arbiter, conflictGuard: guard);
        var provider = new MechanicsDebugStateProvider(config, coordinator, arbiter, guard);

        var target = new JsonObject();
        Assert.True(provider.Project("mechanics", target, DebugProjectionLimits.Default));
        var cfg = target["config"]!.AsObject();
        Assert.True(cfg["pluginConflictBlocked"]!.GetValue<bool>());
        Assert.Equal("BossModReborn", cfg["conflictingPlugin"]!.GetValue<string>());
        Assert.False(cfg["effectivelyActive"]!.GetValue<bool>());
    }

    [Fact]
    public void HostCommandServiceRejectsTrustOnAndRadarOnWhenConflictingPluginLoaded()
    {
        var pluginInterface = CreateTrackingProxy(out _, out _, out var setPlugins, out _);
        setPlugins([new MockExposedPlugin("BossModReborn")], false);
        var clock = new FakeClock(0);
        using var guard = new MechanicsPluginConflictGuard(pluginInterface, clock);
        var config = new Configuration();
        var commands = new MockCommandManager();
        var chat = CreateRecordingChatGui(out _, out var errors);
        var loc = new KeyLocalization();
        using var service = new AEAssist4.Framework.Services.HostCommandService(
            commandManager: commands,
            chatGui: chat,
            localization: loc,
            mainWindow: null!,
            combatRoutine: null!,
            rotationUiService: null!,
            configuration: config,
            pluginInterface: pluginInterface,
            logTools: null!,
            mechanicsConflictGuard: guard);
        service.Register();

        commands.ProcessCommand("/ae trust on");
        Assert.False(config.Mechanics.Enabled);
        Assert.Contains(errors, e => e.Contains("command.trust_mechanics_blocked_by_plugin", StringComparison.Ordinal)
            && e.Contains("BossModReborn", StringComparison.Ordinal));

        errors.Clear();
        commands.ProcessCommand("/ae trust radar on");
        Assert.False(config.Mechanics.Radar.Enabled);
        Assert.Contains(errors, e => e.Contains("command.trust_mechanics_blocked_by_plugin", StringComparison.Ordinal)
            && e.Contains("BossModReborn", StringComparison.Ordinal));
    }
}
