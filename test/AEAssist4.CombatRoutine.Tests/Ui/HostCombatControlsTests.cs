using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证 ACR 自绘面板的宿主全局开关与副本模式双向同步接口：
// 覆盖 7 个布尔开关 + DutyMode、暂停可读、时间轴/命令/依赖受限态不绕过、幂等写盘、作用域与会话校验及端到端代理调用。
public sealed class HostCombatControlsTests
{
    private const uint TestTerritoryId = 1234u;

    [Fact]
    public void DefaultPanelContextsReturnUnavailableHostControls()
    {
        var tabCtx = new CustomUiTabContext();
        var panelCtx = new AcrPanelContext(isPoppedOut: true);

        Assert.False(tabCtx.HostControls.IsAvailable);
        Assert.False(panelCtx.HostControls.IsAvailable);
        Assert.False(tabCtx.HostControls.TryReadToggle(HostCombatToggle.Burst, out _));
        Assert.False(panelCtx.HostControls.TryReadDutyMode(out _));
        Assert.Equal(HostSettingWriteOutcome.Unavailable, tabCtx.HostControls.SetToggle(HostCombatToggle.Burst, false).Outcome);
        Assert.Equal(HostSettingWriteOutcome.Unavailable, panelCtx.HostControls.SetDutyMode(CombatDutyMode.HighEnd).Outcome);
    }

    [Fact]
    public void AllTogglesAndDutyModeSyncBidirectionallyWithNativeServiceAndSkipRedundantSaves()
    {
        var saveCount = 0;
        var isHighEnd = true;
        var pluginInterface = CreateCountingPluginInterface(() => saveCount++);
        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) => method.Name == nameof(IMemApiDuty.IsHighEndDuty) ? isHighEnd : null);
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };

        using var env = CreateService(config, pluginInterface, duty: duty);
        var facade = new HostCombatControlsFacade(env.Service);
        var sessionKey = PackageSessionKey.Create("host-controls-sync");

        // 7 个布尔开关逐项双向同步（覆盖原生改写 -> 面板读取、面板改写 -> 原生读取、幂等写入不重复存盘）。
        (HostCombatToggle Toggle, Func<bool> ReadNative, Action<bool> WriteNative)[] cases =
        [
            (HostCombatToggle.Burst, () => env.Service.IsBurstEnabled, v => env.Service.IsBurstEnabled = v),
            (HostCombatToggle.Aoe, () => env.Service.IsAoeEnabled, v => env.Service.IsAoeEnabled = v),
            (HostCombatToggle.AutoInterrupt, () => env.Service.IsAutoInterruptEnabled, v => env.Service.IsAutoInterruptEnabled = v),
            (HostCombatToggle.AutoMitigation, () => env.Service.IsAutoMitigationEnabled, v => env.Service.IsAutoMitigationEnabled = v),
            (HostCombatToggle.AutoPotion, () => env.Service.IsAutoPotionEnabled, v => env.Service.IsAutoPotionEnabled = v),
            (HostCombatToggle.DungeonSaveBurst, () => env.Service.IsDungeonSaveBurstEnabled, v => env.Service.IsDungeonSaveBurstEnabled = v),
            (HostCombatToggle.AutoPeloton, () => env.Service.IsAutoPelotonEnabled, v => env.Service.IsAutoPelotonEnabled = v),
        ];

        foreach (var (toggle, readNative, writeNative) in cases)
        {
            var initial = readNative();
            var flipped = !initial;

            // 原生写入 -> 面板同步读取。
            writeNative(flipped);
            using (facade.BeginScope(sessionKey, "test::rot"))
            {
                Assert.True(facade.TryReadToggle(toggle, out var state));
                Assert.Equal(flipped, state.Setting);

                // 幂等写入相同值不触发额外写盘。
                var savesBefore = saveCount;
                var idempotent = facade.SetToggle(toggle, flipped);
                Assert.True(idempotent.Accepted);
                Assert.Equal(savesBefore, saveCount);
            }

            // 面板写入 -> 原生同步读取并落盘。
            using (facade.BeginScope(sessionKey, "test::rot"))
            {
                var savesBefore = saveCount;
                var written = facade.SetToggle(toggle, initial);
                Assert.True(written.Accepted);
                Assert.Equal(initial, readNative());
                Assert.Equal(savesBefore + 1, saveCount);
            }
        }

        // DutyMode 在 Auto 下实时反映 IMemApiDuty.IsHighEndDuty()，切换 Casual / HighEnd 正确持久化。
        using (facade.BeginScope(sessionKey, "test::rot"))
        {
            Assert.True(facade.TryReadDutyMode(out var autoHigh));
            Assert.Equal(CombatDutyMode.Auto, autoHigh.Mode);
            Assert.True(autoHigh.EffectiveIsHighEnd);

            isHighEnd = false;
            Assert.True(facade.TryReadDutyMode(out var autoCasual));
            Assert.Equal(CombatDutyMode.Auto, autoCasual.Mode);
            Assert.False(autoCasual.EffectiveIsHighEnd);

            var savesBefore = saveCount;
            Assert.True(facade.SetDutyMode(CombatDutyMode.HighEnd).Accepted);
            Assert.Equal(CombatDutyMode.HighEnd, env.Service.DutyMode);
            Assert.Equal(savesBefore + 1, saveCount);
            Assert.True(facade.TryReadDutyMode(out var forcedHigh));
            Assert.Equal(CombatDutyMode.HighEnd, forcedHigh.Mode);
            Assert.True(forcedHigh.EffectiveIsHighEnd);

            Assert.Equal(HostSettingWriteOutcome.InvalidValue, facade.SetDutyMode((CombatDutyMode)99).Outcome);
        }

        using (facade.BeginScope(sessionKey, "test::rot"))
        {
            Assert.True(facade.SetDutyMode(CombatDutyMode.Casual).Accepted);
            Assert.Equal(CombatDutyMode.Casual, env.Service.DutyMode);
            Assert.True(facade.TryReadDutyMode(out var forcedCasual));
            Assert.False(forcedCasual.EffectiveIsHighEnd);
        }
    }

    [Fact]
    public void ControlsRemainReadableAndWritableWhilePausedStoppedOrDisabled()
    {
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        using var env = CreateService(config, CombatRoutineServiceStubs.PluginInterface());
        var facade = new HostCombatControlsFacade(env.Service);
        var sessionKey = PackageSessionKey.Create("host-controls-paused");

        env.Service.IsPaused = true;
        env.Service.IsStopped = true;
        env.Service.IsEnabled = false;

        using (facade.BeginScope(sessionKey, "test::rot"))
        {
            Assert.True(facade.IsAvailable);
            Assert.Equal(new HostCombatRunState(IsEnabled: false, IsPaused: true, IsStopped: true), facade.RunState);
            Assert.True(facade.TryReadToggle(HostCombatToggle.Aoe, out var before));
            Assert.True(before.Setting);
            Assert.True(facade.SetToggle(HostCombatToggle.Aoe, false).Accepted);
            Assert.False(env.Service.IsAoeEnabled);
            Assert.True(facade.TryReadToggle(HostCombatToggle.Aoe, out var after));
            Assert.False(after.Setting);
            Assert.False(after.Effective);
        }
    }

    [Fact]
    public void RunControlsUseNativeStateAndRejectRepeatedFlipsOrStaleSessions()
    {
        var saveCount = 0;
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        using var env = CreateService(config, CreateCountingPluginInterface(() => saveCount++));
        var key = PackageSessionKey.Create("run-controls");
        IRotationUiSession? current = CreateUiSessionStub(key);
        var original = current;
        var ui = DispatchProxyStub.Create<IRotationUiService>((method, _) =>
            method.Name == "get_Current" ? current : null);
        var facade = new HostCombatControlsFacade(env.Service, ui);

        Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetEnabled(true).Outcome);
        using (facade.BeginScope(key, "test::rot"))
        {
            var enabled = !env.Service.IsEnabled;
            var before = saveCount;
            Assert.True(facade.SetEnabled(enabled).Accepted);
            Assert.Equal(enabled, env.Service.IsEnabled);
            Assert.Equal(before + 1, saveCount);
            Assert.True(facade.SetEnabled(enabled).Accepted);
            Assert.Equal(before + 1, saveCount);
            Assert.Equal(HostSettingWriteOutcome.RateLimited, facade.SetEnabled(!enabled).Outcome);

            Assert.True(facade.SetPaused(true).Accepted);
            Assert.True(facade.SetPaused(true).Accepted);
            Assert.Equal(HostSettingWriteOutcome.RateLimited, facade.SetPaused(false).Outcome);
            Assert.True(facade.SetStopped(true).Accepted);
            Assert.True(facade.SetStopped(true).Accepted);
            Assert.Equal(HostSettingWriteOutcome.RateLimited, facade.SetStopped(false).Outcome);
            Assert.Equal(new HostCombatRunState(enabled, true, true), facade.RunState);

            // 同包同会话键也不能把旧会话对象的权限转交给新对象。
            current = CreateUiSessionStub(key);
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetPaused(false).Outcome);
            current = original;
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetStopped(false).Outcome);
        }

        var expired = facade.BeginScope(key, "test::rot");
        expired.Dispose();
        using (facade.BeginScope(key, "test::rot"))
        {
            expired.Dispose();
            Assert.True(facade.SetPaused(false).Accepted);
            Assert.False(env.Service.IsPaused);
        }
        Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetStopped(false).Outcome);

        using (facade.BeginScope(key, "test::other"))
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetEnabled(true).Outcome);
    }

    [Fact]
    public void ResumingPreservesExternalNoCastingAndCombatSuppressionWhileStoppingUsesNativeCleanup()
    {
        Action<float>? triggerNoCasting = null;
        var provider = DispatchProxyStub.Create<ICallGateProvider<float, object?>>((method, args) =>
        {
            if (method.Name == "RegisterAction")
                triggerNoCasting = (Action<float>)args![0]!;
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) =>
            method.Name == "GetIpcProvider" && args?[0] is string channel
                && channel == CombatRoutineIpcProvider.TriggerNoCastingChannel
                ? provider : DispatchProxyStub.Default(method.ReturnType));
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        using var env = CreateService(config, plugins);
        env.Service.IsEnabled = true;
        env.Service.IsStopped = false;
        var dispatcher = new NoOpDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new NoOpHotkeyInput(), new HotkeyCapture());
        var timeline = new TimelineInterpreter();
        env.Tick(hotkeys, timeline, dispatcher, inCombat: true, advanceMs: 100);
        Assert.NotNull(triggerNoCasting);
        triggerNoCasting(10f);
        env.Service.IsPaused = true;
        var facade = new HostCombatControlsFacade(env.Service);
        var key = PackageSessionKey.Create("run-restrictions");
        using (facade.BeginScope(key, null))
        {
            Assert.True(facade.SetPaused(false).Accepted);
            Assert.True(facade.SetStopped(false).Accepted);
        }
        env.Tick(hotkeys, timeline, dispatcher, inCombat: true, advanceMs: 100);
        Assert.True(env.Service.Snapshot.HostState.ExternalNoCasting);

        env.Service.SetExternalCombatSuppressed(true);
        env.Service.IsPaused = true;
        using (facade.BeginScope(key, null))
        {
            Assert.True(facade.SetPaused(false).Accepted);
            Assert.True(facade.SetStopped(false).Accepted);
        }
        Assert.True(env.Service.IsExternalCombatSuppressed);
        env.Tick(hotkeys, timeline, dispatcher, inCombat: true, advanceMs: 100);
        Assert.True(env.Service.Snapshot.HostState.ExternalNoCasting);

        using (facade.BeginScope(key, null))
            Assert.True(facade.SetStopped(true).Accepted);
        Assert.False(env.Service.IsExternalCombatSuppressed);
        using (facade.BeginScope(key, null))
            Assert.True(facade.SetStopped(false).Accepted);
        env.Tick(hotkeys, timeline, dispatcher, inCombat: true, advanceMs: 100);
        Assert.False(env.Service.Snapshot.HostState.ExternalNoCasting);
    }

    [Fact]
    public void RestrictionsDistinguishTimelineCommandAndDependencyAndPanelWritesDoNotBypassLimits()
    {
        using var dir = new TempDirectory();
        var encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "ctrl-hold",
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "name": "P1" }
                  ]
                }
              }
            }
            """;
        var encounterDir = TimelinePackTestFixture.DutyTimelineDir(dir.Path, "ctrl-hold");
        Directory.CreateDirectory(encounterDir);
        var encPath = Path.Combine(encounterDir, "encounter.json");
        File.WriteAllText(encPath, encounterJson);
        using var encDoc = JsonDocument.Parse(encounterJson);
        var hash = TimelineScheduleHash.Of(
            TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        var jobDir = TimelinePackTestFixture.JobDir(dir.Path, "ctrl-hold", "bard");
        Directory.CreateDirectory(jobDir);
        File.WriteAllText(Path.Combine(jobDir, "HoldAll.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace HostControlsHoldScripts;
            public sealed class HoldAllScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.AtPhaseTime("p1", 100, windowMs: 1000).ApplyMutation("burst.off");
                    plan.AtPhaseTime("p1", 100, windowMs: 1000).ApplyMutation("aoe.off");
                    plan.AtPhaseTime("p1", 100, windowMs: 1000).ApplyMutation("interrupt.off");
                }
            }
            """);
        File.WriteAllText(Path.Combine(jobDir, "ctrl-hold.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "ctrl-hold",
              "encounterHash": "{{hash}}",
              "scripts": [ "HoldAll.cs" ]
            }
            """);
        TimelinePackTestFixture.EnsureIndex(dir.Path, TestTerritoryId);

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.CombatRoutine.BurstEnabled = true;
        config.CombatRoutine.AoeEnabled = true;
        config.CombatRoutine.AutoInterrupt = true;
        config.CombatRoutine.AutoPotion = true;

        var pluginInterface = CombatRoutineServiceStubs.PluginInterface();
        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(),
            pluginInterface,
            configuration: config,
            pathLayout: TimelinePackTestFixture.CreateLayout(dir.Path));

        using var env = CreateService(config, pluginInterface, timelineCoordinator: coordinator);

        var rotation = CreateLoadedRotation(dir.Path, "suppress-burst", (_, _) => NamedCommandResult.SuppressBurstFor(10_000));
        ((ICombatRoutineHost)env.Service).SetCurrentRotation(rotation);

        var dispatcher = new NoOpDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new NoOpHotkeyInput(), new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        env.Tick(hotkeys, timeline, dispatcher, inCombat: true, advanceMs: 100);
        env.Tick(hotkeys, timeline, dispatcher, inCombat: true, advanceMs: 200);

        Assert.True(coordinator.HoldsBurst);
        Assert.True(coordinator.HoldsAoe);
        Assert.True(coordinator.HoldsInterrupt);

        // 同时触发命名命令爆发抑制。
        Assert.True(env.Service.InvokeNamedCommand("suppress-burst"));

        var facade = new HostCombatControlsFacade(env.Service);
        var sessionKey = PackageSessionKey.Create("host-controls-restrictions");
        env.Service.IsPaused = true;

        using (facade.BeginScope(sessionKey, rotation.Key))
        {
            Assert.True(facade.SetPaused(false).Accepted);
            Assert.True(facade.SetStopped(false).Accepted);
            Assert.True(facade.TryReadToggle(HostCombatToggle.Burst, out var burst));
            Assert.True(burst.Setting);
            Assert.False(burst.Effective);
            Assert.True(burst.IsRestricted);
            Assert.Equal(HostToggleRestriction.Timeline | HostToggleRestriction.CommandSuppression, burst.Restrictions);

            Assert.True(facade.TryReadToggle(HostCombatToggle.Aoe, out var aoe));
            Assert.True(aoe.Setting);
            Assert.False(aoe.Effective);
            Assert.Equal(HostToggleRestriction.Timeline, aoe.Restrictions);

            Assert.True(facade.TryReadToggle(HostCombatToggle.AutoInterrupt, out var interrupt));
            Assert.True(interrupt.Setting);
            Assert.False(interrupt.Effective);
            Assert.Equal(HostToggleRestriction.Timeline, interrupt.Restrictions);

            // AutoPotion 因 Burst 当前未生效而标记 DependencyDisabled。
            Assert.True(facade.TryReadToggle(HostCombatToggle.AutoPotion, out var potion));
            Assert.True(potion.Setting);
            Assert.False(potion.Effective);
            Assert.Equal(HostToggleRestriction.DependencyDisabled, potion.Restrictions);

            // 面板写入 Burst = true 不得清除时间轴暂缓或命令爆发抑制。
            Assert.True(facade.SetToggle(HostCombatToggle.Burst, true).Accepted);
            Assert.True(facade.TryReadToggle(HostCombatToggle.Burst, out var burstAfterTrue));
            Assert.False(burstAfterTrue.Effective);
            Assert.Equal(HostToggleRestriction.Timeline | HostToggleRestriction.CommandSuppression, burstAfterTrue.Restrictions);
        }

        // 即使面板先关再开 Burst（跨两个作用域避免单帧防抖），时间轴与命令抑制依然保留。
        using (facade.BeginScope(sessionKey, rotation.Key))
        {
            Assert.True(facade.SetToggle(HostCombatToggle.Burst, false).Accepted);
        }

        using (facade.BeginScope(sessionKey, rotation.Key))
        {
            Assert.True(facade.SetToggle(HostCombatToggle.Burst, true).Accepted);
            Assert.True(facade.TryReadToggle(HostCombatToggle.Burst, out var burstStillHeld));
            Assert.True(burstStillHeld.Setting);
            Assert.False(burstStillHeld.Effective);
            Assert.Equal(HostToggleRestriction.Timeline | HostToggleRestriction.CommandSuppression, burstStillHeld.Restrictions);
        }

        // 脱战后时间轴 hold 与战斗内命令抑制自动复位。
        env.Tick(hotkeys, timeline, dispatcher, inCombat: false, advanceMs: 100);
        Assert.False(coordinator.HoldsBurst);

        // 纯命令抑制场景下，先关再开 Burst 同样不会清除限制。
        Assert.True(env.Service.InvokeNamedCommand("suppress-burst"));
        using (facade.BeginScope(sessionKey, rotation.Key))
        {
            Assert.True(facade.SetToggle(HostCombatToggle.Burst, false).Accepted);
        }

        using (facade.BeginScope(sessionKey, rotation.Key))
        {
            Assert.True(facade.SetToggle(HostCombatToggle.Burst, true).Accepted);
            Assert.True(facade.TryReadToggle(HostCombatToggle.Burst, out var burstAfterReenable));
            Assert.True(burstAfterReenable.Setting);
            Assert.False(burstAfterReenable.Effective);
            Assert.Equal(HostToggleRestriction.CommandSuppression, burstAfterReenable.Restrictions);
        }
    }

    [Fact]
    public void ScopeSessionAndRateLimitGuardsRejectInvalidOrOscillatingWrites()
    {
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        using var env = CreateService(config, CombatRoutineServiceStubs.PluginInterface());

        var sessionKey = PackageSessionKey.Create("session-a");
        var otherKey = PackageSessionKey.Create("session-b");
        IRotationUiSession? activeSession = CreateUiSessionStub(sessionKey);
        var uiService = DispatchProxyStub.Create<IRotationUiService>((method, _) =>
            method.Name == "get_" + nameof(IRotationUiService.Current) ? activeSession : null);

        var facade = new HostCombatControlsFacade(env.Service, uiService);

        // 作用域外不可读写。
        Assert.False(facade.IsAvailable);
        Assert.False(facade.TryReadToggle(HostCombatToggle.Burst, out _));
        Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetToggle(HostCombatToggle.Burst, false).Outcome);

        // 单次 Draw 内对同一开关写入相反值触发 RateLimited，不覆盖第一次写入。
        using (facade.BeginScope(sessionKey, "test::rot"))
        {
            Assert.True(facade.IsAvailable);
            Assert.True(facade.SetToggle(HostCombatToggle.Aoe, false).Accepted);
            Assert.True(facade.SetToggle(HostCombatToggle.Aoe, false).Accepted);
            Assert.Equal(HostSettingWriteOutcome.RateLimited, facade.SetToggle(HostCombatToggle.Aoe, true).Outcome);
            Assert.False(env.Service.IsAoeEnabled);

            Assert.True(facade.SetDutyMode(CombatDutyMode.HighEnd).Accepted);
            Assert.Equal(HostSettingWriteOutcome.RateLimited, facade.SetDutyMode(CombatDutyMode.Casual).Outcome);
            Assert.Equal(CombatDutyMode.HighEnd, env.Service.DutyMode);

            // 会话键被热重载替换后，旧作用域立刻失效。
            activeSession = CreateUiSessionStub(otherKey);
            Assert.False(facade.IsAvailable);
            Assert.False(facade.TryReadToggle(HostCombatToggle.Burst, out _));
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetToggle(HostCombatToggle.Burst, false).Outcome);
            Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetDutyMode(CombatDutyMode.Auto).Outcome);
        }

        // 脱离作用域后即使会话恢复也不可再写。
        activeSession = CreateUiSessionStub(sessionKey);
        Assert.False(facade.IsAvailable);
        Assert.Equal(HostSettingWriteOutcome.SessionInactive, facade.SetToggle(HostCombatToggle.Burst, false).Outcome);
    }

    [Fact]
    public void ProxyPassesHostControlsToStandalonePanelAndCustomUiTab()
    {
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        using var env = CreateService(config, CombatRoutineServiceStubs.PluginInterface());

        var panel = new ProbePanel();
        var tab = new ProbeTab();
        var frozen = Rotation.Create()
            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .StandalonePanels(panel)
            .CustomUi(tab)
            .Freeze();

        var sessionKey = PackageSessionKey.Create("proxy-host-controls");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });

        var panelCallback = registry.Register(sessionKey, PackageCallbackKind.StandalonePanel, (Action<IAcrPanelContext>)panel.Draw);
        var tabCallback = registry.Register(sessionKey, PackageCallbackKind.CustomUiTab, (Action<ICustomUiTabContext>)tab.Draw);

        var metadata = new RotationMetadata(
            new(new("pkg"), new("rot")),
            "test",
            "author",
            [JobId.Bard],
            100,
            100,
            "Combat",
            frozen.Resolvers,
            frozen.Plans,
            frozen.Commands,
            frozen.ActionCatalog);

        var proxy = new PackageRotationProxy(
            registry,
            sessionKey,
            metadata,
            new PackageCallbackMap
            {
                Resolvers = [],
                Commands = [],
                Plans = [],
                StandalonePanels = [new StandalonePanelDescriptor(panel.PanelKey, panel.TitleKey, true, false)],
                StandalonePanelCallbacks = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { [panel.PanelKey] = panelCallback },
                CustomUiTabKeys = [tab.TabNameKey],
                CustomUiTabs = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { [tab.TabNameKey] = tabCallback },
            },
            new RotationFactStore([], new TimelineInterpreter()));

        var facade = new HostCombatControlsFacade(env.Service);
        var panelCtx = new AcrPanelContext(isPoppedOut: false, facade);
        var tabCtx = new CustomUiTabContext(facade);

        using (facade.BeginScope(sessionKey, "pkg::rot"))
        {
            proxy.DrawStandalonePanel(panel.PanelKey, panelCtx);
        }
        Assert.True(panel.WasAvailable);
        Assert.False(env.Service.IsAutoPelotonEnabled);
        Assert.True(panel.WroteOk);

        using (facade.BeginScope(sessionKey, "pkg::rot"))
        {
            proxy.DrawCustomUiTab(tab.TabNameKey, tabCtx);
        }
        Assert.True(tab.WasAvailable);
        Assert.True(env.Service.IsAutoPelotonEnabled);
        Assert.True(tab.WroteOk);

        // 缓存的上下文在作用域结束后立即失效。
        Assert.False(panel.CachedControls!.IsAvailable);
        Assert.Equal(HostSettingWriteOutcome.SessionInactive, panel.CachedControls.SetToggle(HostCombatToggle.Burst, false).Outcome);

        frozen.ClearDelegates();
        registry.Close(sessionKey);
    }

    private static IDalamudPluginInterface CreateCountingPluginInterface(Action onSave)
        => DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) =>
        {
            if (method.Name == nameof(IDalamudPluginInterface.SavePluginConfig))
                onSave();
            return null;
        });

    private static IRotationUiSession CreateUiSessionStub(PackageSessionKey sessionKey)
        => DispatchProxyStub.Create<IRotationUiSession>((method, _) =>
            method.Name switch
            {
                "get_" + nameof(IRotationUiSession.SessionKey) => sessionKey,
                "get_" + nameof(IRotationUiSession.Owner) => new SettingsOwner(new(new("test"), new("rot"))),
                _ => null,
            });

    private static LoadedRotation CreateLoadedRotation(string rootDir, string commandName, NamedCommandCallback command)
    {
        var identity = new RotationIdentity(new("test"), new("bard"));
        var sessionKey = PackageSessionKey.Create("test-bard-session");
        var frozen = Rotation.Create()
            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .Command(commandName, command)
            .Freeze();
        var host = new InProcessRotationHost(frozen, sessionKey);
        var uiService = new RotationUiService();
        var uiSession = uiService.CreateSession(
            identity,
            sessionKey,
            Path.Combine(rootDir, "settings", "bard"),
            new RotationUi([], [], []),
            new HashSet<string>([commandName], StringComparer.Ordinal));
        uiService.SetCurrent(uiSession);
        return new LoadedRotation("test-bard", string.Empty, host, uiSession, identity, sessionKey);
    }

    private static ServiceEnv CreateService(
        Configuration config,
        IDalamudPluginInterface pluginInterface,
        TimelineSessionCoordinator? timelineCoordinator = null,
        IMemApiDuty? duty = null)
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(TestTerritoryId, 1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps });
        world.SetEncounter(world.Encounter with
        {
            InCombat = true,
            TerritoryId = TestTerritoryId,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
            IsPvp = false,
            IsHighEndDuty = true,
        });
        var auras = CombatRoutineServiceStubs.Aura();
        var service = CombatRoutineTestHost.Create(
            world,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            pluginInterface,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, world, auras),
            timelineCoordinator: timelineCoordinator,
            duty: duty);
        return new ServiceEnv(world, service);
    }

    private sealed class ServiceEnv(SimulatedCombatWorld world, CombatRoutineService service) : IDisposable
    {
        private long _combatElapsedMs;

        public SimulatedCombatWorld World { get; } = world;
        public CombatRoutineService Service { get; } = service;

        public void Tick(CombatRoutineHotkeys hotkeys, TimelineInterpreter timeline, IBindingDispatcher dispatcher, bool inCombat, long advanceMs)
        {
            _combatElapsedMs = inCombat ? _combatElapsedMs + advanceMs : 0;
            World.SetEncounter(World.Encounter with
            {
                InCombat = inCombat,
                CombatElapsedMs = inCombat ? _combatElapsedMs : null,
                TerritoryId = TestTerritoryId,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true,
                IsPvp = false,
                IsHighEndDuty = true,
            });
            World.Advance(advanceMs);
            Service.ProcessFrame(hotkeys, timeline, dispatcher);
        }

        public void Dispose() => Service.Dispose();
    }

    private sealed class InProcessRotationHost(FrozenRotation frozen, PackageSessionKey sessionKey) : IRotationCallbackHost
    {
        public string Name => "bard";
        public string Author => "author";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public IReadOnlyList<Command> NamedCommands => frozen.Commands;
        public PackageSessionKey SessionKey => sessionKey;

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
            => frozen.ResolverHandlers[resolverKey](frame, new ResolverContext(epoch, default));

        public NamedCommandResult InvokeNamedCommand(ICombatFrame frame, string commandName, long epoch)
            => frozen.CommandHandlers[commandName](frame, new NamedCommandContext(epoch, default));

        public void Dispose() { }
    }

    private sealed class ProbePanel : IAcrStandalonePanel
    {
        public string PanelKey => "probe.panel";
        public string TitleKey => "probe.title";
        public bool DefaultOpen => true;
        public bool DefaultPoppedOut => false;
        public bool WasAvailable { get; private set; }
        public bool WroteOk { get; private set; }
        public IHostCombatControls? CachedControls { get; private set; }

        public void Draw(IAcrPanelContext context)
        {
            CachedControls = context.HostControls;
            WasAvailable = context.HostControls.IsAvailable;
            WroteOk = context.HostControls.SetToggle(HostCombatToggle.AutoPeloton, false).Accepted;
        }
    }

    private sealed class ProbeTab : ICustomUiTab
    {
        public string TabNameKey => "probe.tab";
        public bool WasAvailable { get; private set; }
        public bool WroteOk { get; private set; }

        public void Draw(ICustomUiTabContext context)
        {
            WasAvailable = context.HostControls.IsAvailable;
            WroteOk = context.HostControls.SetToggle(HostCombatToggle.AutoPeloton, true).Accepted;
        }
    }

    private sealed class NoOpDispatcher : IBindingDispatcher
    {
        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
            => new(BindingDispatchOutcome.Accepted);
        public BindingDispatchResult Dispatch(PriorityRequestTemplate template, InvocationKind sourceKind, string sourceKey, PackageSessionKey? sessionKey = null)
            => new(BindingDispatchOutcome.Accepted);
    }

    private sealed class NoOpHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> EmptyKeys = [];

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: EmptyKeys, Control: false, Shift: false, Alt: false);
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ae4-host-controls-" + Guid.NewGuid().ToString("N"));
        public TempDirectory() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); } catch { }
        }
    }
}
