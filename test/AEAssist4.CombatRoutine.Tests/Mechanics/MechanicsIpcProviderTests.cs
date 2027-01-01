using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>验证机制避险 IPC 端点的开关读写、JSON 配置局部更新原子校验、冲突守卫拦截、运行态摘要与部分注册失败降级。</summary>
public sealed class MechanicsIpcProviderTests
{
    private sealed class FakeClock(long startMs = 0L) : IClock, AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMs { get; set; } = startMs;
        public long ElapsedMicroseconds => ElapsedMs * 1_000L;
    }

    [Fact]
    public void EnabledAndControlMovementIpcReadWriteAndPersist()
    {
        var config = new Configuration
        {
            Mechanics = new MechanicsSettings
            {
                Enabled = false,
                ControlMovement = false,
                MobilityPolicy = (MobilityExecutionPolicy)99,
                OverworldMaturity = (OverworldMaturityPolicy)99,
            }
        };
        var hub = new MechanicsIpcHub();
        using var provider = new MechanicsIpcProvider(hub.Plugins, config);

        Assert.False(hub.GetEnabled());
        Assert.False(hub.GetControlMovement());

        // 幂等写入同值不落盘。
        Assert.True(hub.SetEnabled(false));
        Assert.True(hub.SetControlMovement(false));
        Assert.Equal(0, hub.SaveCalls);

        // 变更写入落盘，重复写入不重复落盘。
        Assert.True(hub.SetEnabled(true));
        Assert.True(hub.GetEnabled());
        Assert.True(config.Mechanics.Enabled);
        Assert.Equal(1, hub.SaveCalls);
        Assert.True(hub.SetEnabled(true));
        Assert.Equal(1, hub.SaveCalls);

        Assert.True(hub.SetControlMovement(true));
        Assert.True(hub.GetControlMovement());
        Assert.True(config.Mechanics.ControlMovement);
        Assert.Equal(2, hub.SaveCalls);
        Assert.True(hub.SetControlMovement(true));
        Assert.Equal(2, hub.SaveCalls);

        // 非法持久化枚举值在 GetConfig / GetState 读取时归一化。
        using (var doc = JsonDocument.Parse(hub.GetConfig()))
        {
            Assert.Equal((int)MobilityExecutionPolicy.Conservative, doc.RootElement.GetProperty("mobilityPolicy").GetInt32());
            Assert.Equal((int)OverworldMaturityPolicy.VerifiedOnly, doc.RootElement.GetProperty("overworldMaturity").GetInt32());
        }
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.Equal((int)MobilityExecutionPolicy.Conservative, doc.RootElement.GetProperty("mobilityPolicy").GetInt32());
            Assert.Equal("Conservative", doc.RootElement.GetProperty("mobilityPolicyName").GetString());
            Assert.Equal((int)OverworldMaturityPolicy.VerifiedOnly, doc.RootElement.GetProperty("overworldMaturity").GetInt32());
            Assert.Equal("VerifiedOnly", doc.RootElement.GetProperty("overworldMaturityName").GetString());
        }

        var savesBeforeDispose = hub.SaveCalls;
        provider.Dispose();
        provider.Dispose(); // 幂等

        // 全部 7 个通道注销且卸载后拒绝读写。
        Assert.Equal(7, hub.UnregisteredChannels.Count);
        Assert.Contains(MechanicsIpcProvider.GetEnabledChannel, hub.UnregisteredChannels);
        Assert.Contains(MechanicsIpcProvider.SetEnabledChannel, hub.UnregisteredChannels);
        Assert.Contains(MechanicsIpcProvider.GetControlMovementChannel, hub.UnregisteredChannels);
        Assert.Contains(MechanicsIpcProvider.SetControlMovementChannel, hub.UnregisteredChannels);
        Assert.Contains(MechanicsIpcProvider.GetConfigChannel, hub.UnregisteredChannels);
        Assert.Contains(MechanicsIpcProvider.SetConfigChannel, hub.UnregisteredChannels);
        Assert.Contains(MechanicsIpcProvider.GetStateChannel, hub.UnregisteredChannels);

        Assert.False(hub.GetEnabled());
        Assert.False(hub.GetControlMovement());
        Assert.Equal("{}", hub.GetConfig());
        Assert.Equal("{}", hub.GetState());
        Assert.False(hub.SetEnabled(false));
        Assert.False(hub.SetControlMovement(false));
        Assert.False(hub.SetConfig("""{"enabled":false}"""));
        Assert.True(config.Mechanics.Enabled);
        Assert.Equal(savesBeforeDispose, hub.SaveCalls);
    }

    [Fact]
    public void ConfigJsonIpcSupportsRoundTripPartialPatchCaseInsensitiveKeysAndAtomicValidation()
    {
        var config = new Configuration
        {
            Mechanics = new MechanicsSettings()
        };
        var hub = new MechanicsIpcHub();
        using var provider = new MechanicsIpcProvider(hub.Plugins, config);

        // 初始配置往返回传应成功且不落盘。
        var initialJson = hub.GetConfig();
        using (var doc = JsonDocument.Parse(initialJson))
        {
            Assert.Equal(19, doc.RootElement.EnumerateObject().Count());
            Assert.False(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("controlMovement").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("radarEnabled").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("sceneGuideEnabled").GetBoolean());
            Assert.Equal((int)MobilityExecutionPolicy.Conservative, doc.RootElement.GetProperty("mobilityPolicy").GetInt32());
            Assert.Equal(MechanicsSettings.StrategyProfileGame8, doc.RootElement.GetProperty("activeStrategyProfileId").GetString());
            Assert.Equal((int)OverworldMaturityPolicy.VerifiedOnly, doc.RootElement.GetProperty("overworldMaturity").GetInt32());
        }
        Assert.True(hub.SetConfig(initialJson));
        Assert.Equal(0, hub.SaveCalls);

        // 空对象幂等返回 true 且不落盘。
        Assert.True(hub.SetConfig("{}"));
        Assert.Equal(0, hub.SaveCalls);

        // 大小写不敏感局部更新 + 枚举字符串/下划线/横线 + 策略名归一化。
        Assert.True(hub.SetConfig(
            """{"Enabled":true,"control_movement":false,"ControlMovement":true,"mobilityPolicy":"aggressive","overworldMaturity":"include_all_wip","activeStrategyProfileId":"wild-unified"}"""
            .Replace("\"control_movement\":false,", string.Empty)));
        Assert.Equal(1, hub.SaveCalls);
        Assert.True(config.Mechanics.Enabled);
        Assert.True(config.Mechanics.ControlMovement);
        Assert.Equal(MobilityExecutionPolicy.Aggressive, config.Mechanics.MobilityPolicy);
        Assert.Equal(OverworldMaturityPolicy.IncludeAllWip, config.Mechanics.OverworldMaturity);
        Assert.Equal(MechanicsSettings.StrategyProfileWildUnified, config.Mechanics.ActiveStrategyProfileId);

        // 其余 10 个字段全覆盖更新并往返核对。
        var fullPatch = """
            {
              "enabled": true,
              "controlMovement": true,
              "radarEnabled": true,
              "sceneGuideEnabled": false,
              "autoSprintEnabled": false,
              "autoApproachTargetInCombat": false,
              "enableTimelineChoreography": false,
              "autoInteractInCombat": true,
              "autoUseMechanicDutyActions": true,
              "asyncSolverEnabled": false,
              "mobilityPolicy": 2,
              "activeStrategyProfileId": "na-pf",
              "enableOverworldEncounters": false,
              "overworldMaturity": 1,
              "preferBuiltInHunts": false
            }
            """;
        Assert.True(hub.SetConfig(fullPatch));
        Assert.Equal(2, hub.SaveCalls);
        using (var doc = JsonDocument.Parse(hub.GetConfig()))
        {
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("controlMovement").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("radarEnabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("sceneGuideEnabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("autoSprintEnabled").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("autoApproachTargetInCombat").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("enableTimelineChoreography").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("autoInteractInCombat").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("autoUseMechanicDutyActions").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("asyncSolverEnabled").GetBoolean());
            Assert.Equal((int)MobilityExecutionPolicy.Disabled, doc.RootElement.GetProperty("mobilityPolicy").GetInt32());
            Assert.Equal(MechanicsSettings.StrategyProfileNaPf, doc.RootElement.GetProperty("activeStrategyProfileId").GetString());
            Assert.False(doc.RootElement.GetProperty("enableOverworldEncounters").GetBoolean());
            Assert.Equal((int)OverworldMaturityPolicy.IncludeContributed, doc.RootElement.GetProperty("overworldMaturity").GetInt32());
            Assert.False(doc.RootElement.GetProperty("preferBuiltInHunts").GetBoolean());
        }

        // 各类非法输入必须原子拒绝：不改字段、不落盘。
        var savesBeforeInvalid = hub.SaveCalls;
        string?[] invalidInputs =
        [
            null,
            "",
            "   ",
            "{invalid",
            "[]",
            "\"text\"",
            "true",
            """{"enabled":"true"}""",
            """{"radarEnabled":1}""",
            """{"mobilityPolicy":3}""",
            """{"mobilityPolicy":-1}""",
            """{"mobilityPolicy":"invalid_policy"}""",
            """{"mobilityPolicy":true}""",
            """{"overworldMaturity":3}""",
            """{"overworldMaturity":"unknown"}""",
            """{"activeStrategyProfileId":""}""",
            """{"activeStrategyProfileId":"   "}""",
            """{"activeStrategyProfileId":123}""",
            """{"enabled":false,"unknownField":true}""",
            """{"autoSprintEnabled":true,"mobilityPolicy":99}""",
        ];
        foreach (var invalid in invalidInputs)
        {
            Assert.False(hub.SetConfig(invalid!));
            Assert.Equal(savesBeforeInvalid, hub.SaveCalls);
            Assert.True(config.Mechanics.Enabled);
            Assert.False(config.Mechanics.AutoSprintEnabled);
            Assert.Equal(MobilityExecutionPolicy.Disabled, config.Mechanics.MobilityPolicy);
        }
    }

    [Fact]
    public void ConflictGuardBlocksEnablingThroughAllWriteChannelsAndReportsState()
    {
        var hub = new MechanicsIpcHub();
        var clock = new FakeClock(0);
        using var guard = new MechanicsPluginConflictGuard(hub.Plugins, clock);
        var config = new Configuration
        {
            Mechanics = new MechanicsSettings
            {
                Enabled = true,
                ControlMovement = true,
                AutoSprintEnabled = true,
                Radar = new RadarUiSettings { Enabled = true },
            }
        };
        using var provider = new MechanicsIpcProvider(hub.Plugins, config, conflictGuard: guard);

        hub.SetPlugins([new MockExposedPlugin("BossModReborn", "BossModReborn", isLoaded: true)], notify: true);

        // 查询总开关触发自动关断与落盘。
        Assert.False(hub.GetEnabled());
        Assert.False(config.Mechanics.Enabled);
        Assert.False(config.Mechanics.Radar.Enabled);
        Assert.Equal(1, hub.SaveCalls);

        // 冲突存在时拒绝开启，关闭幂等返回 true。
        Assert.False(hub.SetEnabled(true));
        Assert.False(hub.SetControlMovement(true));
        Assert.True(hub.SetEnabled(false));
        Assert.Equal(1, hub.SaveCalls);

        // SetConfig 若请求开启 enabled/controlMovement/radarEnabled，整体原子拒绝（含混合合法字段）。
        Assert.False(hub.SetConfig("""{"autoSprintEnabled":false,"enabled":true}"""));
        Assert.False(hub.SetConfig("""{"autoSprintEnabled":false,"controlMovement":true}"""));
        Assert.False(hub.SetConfig("""{"autoSprintEnabled":false,"radarEnabled":true}"""));
        Assert.True(config.Mechanics.AutoSprintEnabled);
        Assert.Equal(1, hub.SaveCalls);

        // 不涉及开启开关的配置更新允许正常保存。
        Assert.True(hub.SetConfig("""{"autoSprintEnabled":false}"""));
        Assert.False(config.Mechanics.AutoSprintEnabled);
        Assert.Equal(2, hub.SaveCalls);

        // 状态上报冲突信息。
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.True(doc.RootElement.GetProperty("pluginConflictBlocked").GetBoolean());
            Assert.Equal("BossModReborn", doc.RootElement.GetProperty("conflictingPlugin").GetString());
            Assert.Equal("ConflictBlocked", doc.RootElement.GetProperty("mode").GetString());
            Assert.False(doc.RootElement.GetProperty("effectivelyActive").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isTakeoverConfigured").GetBoolean());
        }

        // 卸除冲突插件并触发事件后恢复可开启。
        hub.SetPlugins([], notify: true);
        Assert.True(hub.SetEnabled(true));
        Assert.True(hub.GetEnabled());
        Assert.True(config.Mechanics.Enabled);
    }

    [Fact]
    public void StateJsonReflectsModesCoordinatorAndMovementArbiter()
    {
        var hub = new MechanicsIpcHub();
        var clock = new FakeClock(0);
        var config = new Configuration
        {
            Mechanics = new MechanicsSettings
            {
                Enabled = false,
                ControlMovement = false,
                AsyncSolverEnabled = true,
                Radar = new RadarUiSettings { Enabled = false, ShowWorld3DOverlay = true },
            }
        };
        using var guard = new MechanicsPluginConflictGuard(hub.Plugins, clock);
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var sensor = new AutoHazardSensor(new MockMemApiData());
        var hints = new MechanicsWorldHintsChannel();
        var unplanned = new MechanicsUnplannedHitTracker();
        var arbiter = new MovementArbiter(
            DispatchProxyStub.Create<IMemApiMovement>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            DispatchProxyStub.Create<IMemApiNavigation>((method, _) => DispatchProxyStub.Default(method.ReturnType)));
        using var coordinator = new MechanicsCoordinator(
            config, host, sensor, dispatcher, hints, unplanned,
            movementArbiter: arbiter,
            conflictGuard: guard);
        using var provider = new MechanicsIpcProvider(hub.Plugins, config, coordinator, arbiter, guard);

        // Idle 模式。
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.Equal("Idle", doc.RootElement.GetProperty("mode").GetString());
            Assert.False(doc.RootElement.GetProperty("effectivelyActive").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isTakeoverConfigured").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("pluginConflictBlocked").GetBoolean());
            Assert.Equal(0u, doc.RootElement.GetProperty("territoryId").GetUInt32());
            Assert.Equal(string.Empty, doc.RootElement.GetProperty("dutyKey").GetString());
            Assert.Equal(0, doc.RootElement.GetProperty("activeHazardCount").GetInt32());
            Assert.False(doc.RootElement.GetProperty("takeoverActive").GetBoolean());
            Assert.Equal("None", doc.RootElement.GetProperty("takeoverReason").GetString());
            Assert.Equal("None", doc.RootElement.GetProperty("arbiterOwner").GetString());
            Assert.False(doc.RootElement.GetProperty("asyncThreadRunning").GetBoolean());
            Assert.True(doc.RootElement.TryGetProperty("config", out var cfg));
            Assert.Equal(19, cfg.EnumerateObject().Count());
        }

        // VisualAssist 模式（仅开启 2D 雷达），并确认变更触发 InvalidateEpoch（显式启动异步宿主以观测 Epoch 递增）。
        dispatcher.EnsureStarted();
        var epochBefore = coordinator.GetSolveStats().Epoch;
        Assert.True(hub.SetConfig("""{"radarEnabled":true}"""));
        Assert.True(coordinator.GetSolveStats().Epoch > epochBefore);
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.Equal("VisualAssist", doc.RootElement.GetProperty("mode").GetString());
            Assert.True(doc.RootElement.GetProperty("effectivelyActive").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isTakeoverConfigured").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("asyncThreadRunning").GetBoolean());
        }

        // 视觉细节变更同样失效求解 epoch，但幂等补丁不重复失效或保存。
        epochBefore = coordinator.GetSolveStats().Epoch;
        var savesBeforeVisual = hub.SaveCalls;
        const string visualPatch = """{"showFuturePathSegments":false,"showKnockbackChevrons":false,"showTraversalGuides":false,"showBossHitboxRings":false}""";
        Assert.True(hub.SetConfig(visualPatch));
        Assert.True(coordinator.GetSolveStats().Epoch > epochBefore);
        epochBefore = coordinator.GetSolveStats().Epoch;
        Assert.True(hub.SetConfig(visualPatch));
        Assert.Equal(epochBefore, coordinator.GetSolveStats().Epoch);
        Assert.Equal(savesBeforeVisual + 1, hub.SaveCalls);
        Assert.False(config.Mechanics.Enabled);
        Assert.False(config.Mechanics.ControlMovement);

        // Takeover 模式（开启总开关与移动控制）。
        epochBefore = coordinator.GetSolveStats().Epoch;
        Assert.True(hub.SetEnabled(true));
        Assert.True(coordinator.GetSolveStats().Epoch > epochBefore);
        epochBefore = coordinator.GetSolveStats().Epoch;
        Assert.True(hub.SetControlMovement(true));
        Assert.True(coordinator.GetSolveStats().Epoch > epochBefore);
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.Equal("Takeover", doc.RootElement.GetProperty("mode").GetString());
            Assert.True(doc.RootElement.GetProperty("effectivelyActive").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isTakeoverConfigured").GetBoolean());
        }

        // ConflictBlocked 模式。
        hub.SetPlugins([new MockExposedPlugin("BossMod", "BossMod", isLoaded: true)], notify: true);
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.Equal("ConflictBlocked", doc.RootElement.GetProperty("mode").GetString());
            Assert.True(doc.RootElement.GetProperty("pluginConflictBlocked").GetBoolean());
            Assert.Equal("BossMod", doc.RootElement.GetProperty("conflictingPlugin").GetString());
            Assert.False(doc.RootElement.GetProperty("effectivelyActive").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isTakeoverConfigured").GetBoolean());
        }
        // DeactivateIfConflictBlocked 仅在 _wasActive==true 时停线程；测试收尾显式停用。
        dispatcher.StopAndRelease();
        Assert.False(dispatcher.IsAsyncThreadRunning);
    }

    [Fact]
    public void DuplicateConfigKeysKeepLegacyLastValueSemanticsAndValidateEveryOccurrence()
    {
        var config = new Configuration();
        var hub = new MechanicsIpcHub();
        using var provider = new MechanicsIpcProvider(hub.Plugins, config);

        Assert.True(hub.SetConfig("""{"enabled":true,"Enabled":false}"""));
        Assert.False(config.Mechanics.Enabled);
        Assert.Equal(0, hub.SaveCalls);
        Assert.True(hub.SetConfig("""{"enabled":false,"Enabled":true}"""));
        Assert.True(config.Mechanics.Enabled);
        Assert.Equal(1, hub.SaveCalls);
        Assert.True(hub.SetConfig("""{"enabled":false,"enabled":true}"""));
        Assert.True(config.Mechanics.Enabled);
        Assert.Equal(1, hub.SaveCalls);
        Assert.False(hub.SetConfig("""{"enabled":"invalid","Enabled":false}"""));
        Assert.True(config.Mechanics.Enabled);
        Assert.Equal(1, hub.SaveCalls);
        Assert.False(hub.SetConfig("""{"enabled":false,"Enabled":"invalid"}"""));
        Assert.True(config.Mechanics.Enabled);
        Assert.Equal(1, hub.SaveCalls);
        Assert.False(hub.SetConfig("""{"enabled":true,"Enabled":false,"unknown":false}"""));
        Assert.True(config.Mechanics.Enabled);
        Assert.Equal(1, hub.SaveCalls);
    }

    [Fact]
    public void PanelAndIpcShareBackendWhileProviderDisposalOnlyClosesIpc()
    {
        var config = new Configuration();
        var hub = new MechanicsIpcHub();
        var controls = new MechanicsControlService(hub.Plugins, config);
        using var provider = new MechanicsIpcProvider(hub.Plugins, config, controls: controls);
        var panel = new HostMechanicsControlsFacade(controls);
        using var scope = panel.BeginScope(PackageSessionKey.Create("mechanics-shared"), "test::rotation");

        Assert.True(panel.SetConfig("""{"showTraversalGuides":false}""").Accepted);
        using (var document = JsonDocument.Parse(hub.GetConfig()))
            Assert.False(document.RootElement.GetProperty("showTraversalGuides").GetBoolean());
        Assert.True(hub.SetConfig("""{"showBossHitboxRings":false}"""));
        using (var document = JsonDocument.Parse(panel.GetConfig()))
            Assert.False(document.RootElement.GetProperty("showBossHitboxRings").GetBoolean());

        provider.Dispose();
        Assert.False(hub.SetConfig("""{"enabled":true}"""));
        Assert.Equal("{}", hub.GetState());
        Assert.True(panel.IsAvailable);
        Assert.True(panel.SetConfig("""{"showFuturePathSegments":false}""").Accepted);
        Assert.Equal(3, hub.SaveCalls);
        Assert.Equal(7, hub.UnregisteredChannels.Count);
    }

    [Fact]
    public void VisualConfigPatchRoundTripsWithoutEnablingMovementAndRejectsInvalidBundles()
    {
        var config = new Configuration { Mechanics = new MechanicsSettings() };
        var hub = new MechanicsIpcHub();
        using var provider = new MechanicsIpcProvider(hub.Plugins, config);
        const string patch = """{"showFuturePathSegments":false,"showKnockbackChevrons":false,"showTraversalGuides":false,"showBossHitboxRings":false}""";

        Assert.True(hub.SetConfig(patch));
        Assert.Equal(1, hub.SaveCalls);
        using (var document = JsonDocument.Parse(hub.GetConfig()))
        using (var state = JsonDocument.Parse(hub.GetState()))
        {
            foreach (var key in new[] { "showFuturePathSegments", "showKnockbackChevrons", "showTraversalGuides", "showBossHitboxRings" })
            {
                Assert.False(document.RootElement.GetProperty(key).GetBoolean());
                Assert.False(state.RootElement.GetProperty("config").GetProperty(key).GetBoolean());
                Assert.False(hub.SetConfig($"{{\"enabled\":true,\"{key}\":1}}"));
            }
        }
        Assert.False(config.Mechanics.Enabled);
        Assert.False(config.Mechanics.ControlMovement);
        Assert.False(config.Mechanics.Radar.Enabled);
        Assert.True(hub.SetConfig(patch));
        Assert.Equal(1, hub.SaveCalls);
    }

    [Fact]
    public void PartialIpcRegistrationFailureDoesNotBreakOtherChannels()
    {
        var config = new Configuration { Mechanics = new MechanicsSettings() };
        var hub = new MechanicsIpcHub(failChannel: MechanicsIpcProvider.GetConfigChannel);
        using var provider = new MechanicsIpcProvider(hub.Plugins, config);

        Assert.Null(hub.RawGetConfig);
        Assert.True(hub.SetEnabled(true));
        Assert.True(hub.GetEnabled());
        Assert.True(hub.SetControlMovement(true));
        Assert.True(hub.GetControlMovement());
        Assert.True(hub.SetConfig("""{"autoSprintEnabled":false}"""));
        Assert.False(config.Mechanics.AutoSprintEnabled);
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
        }

        provider.Dispose();
        Assert.Equal(6, hub.UnregisteredChannels.Count);
        Assert.DoesNotContain(MechanicsIpcProvider.GetConfigChannel, hub.UnregisteredChannels);
    }

    private sealed class MechanicsIpcHub
    {
        private IReadOnlyList<IExposedPlugin> _currentPlugins = [];
        private IDalamudPluginInterface.ActivePluginsChangedDelegate? _pluginsChanged;

        public Func<bool>? RawGetEnabled { get; private set; }
        public Func<bool, bool>? RawSetEnabled { get; private set; }
        public Func<bool>? RawGetControlMovement { get; private set; }
        public Func<bool, bool>? RawSetControlMovement { get; private set; }
        public Func<string>? RawGetConfig { get; private set; }
        public Func<string, bool>? RawSetConfig { get; private set; }
        public Func<string>? RawGetState { get; private set; }
        public int SaveCalls { get; private set; }
        public List<string> UnregisteredChannels { get; } = [];
        public IDalamudPluginInterface Plugins { get; }

        public MechanicsIpcHub(string? failChannel = null)
        {
            var getEnabled = FuncProvider<bool>(MechanicsIpcProvider.GetEnabledChannel, f => RawGetEnabled = f);
            var setEnabled = Func1Provider<bool, bool>(MechanicsIpcProvider.SetEnabledChannel, f => RawSetEnabled = f);
            var getControlMovement = FuncProvider<bool>(MechanicsIpcProvider.GetControlMovementChannel, f => RawGetControlMovement = f);
            var setControlMovement = Func1Provider<bool, bool>(MechanicsIpcProvider.SetControlMovementChannel, f => RawSetControlMovement = f);
            var getConfig = FuncProvider<string>(MechanicsIpcProvider.GetConfigChannel, f => RawGetConfig = f);
            var setConfig = Func1Provider<string, bool>(MechanicsIpcProvider.SetConfigChannel, f => RawSetConfig = f);
            var getState = FuncProvider<string>(MechanicsIpcProvider.GetStateChannel, f => RawGetState = f);

            Plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
            {
                "GetPluginConfigDirectory" => Path.GetTempPath(),
                "SavePluginConfig" => RecordSave(),
                "get_InstalledPlugins" => _currentPlugins,
                "add_ActivePluginsChanged" => AddChanged((IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!),
                "remove_ActivePluginsChanged" => RemoveChanged((IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!),
                "GetIpcProvider" => ResolveProvider((string)args![0]!, failChannel, getEnabled, setEnabled, getControlMovement, setControlMovement, getConfig, setConfig, getState),
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
        }

        public void SetPlugins(IReadOnlyList<IExposedPlugin> plugins, bool notify)
        {
            _currentPlugins = plugins;
            if (notify)
                _pluginsChanged?.Invoke(null!);
        }

        private object? AddChanged(IDalamudPluginInterface.ActivePluginsChangedDelegate handler)
        {
            _pluginsChanged += handler;
            return null;
        }

        private object? RemoveChanged(IDalamudPluginInterface.ActivePluginsChangedDelegate handler)
        {
            _pluginsChanged -= handler;
            return null;
        }

        private object? RecordSave()
        {
            SaveCalls++;
            return null;
        }

        private static object ResolveProvider(
            string channel,
            string? failChannel,
            ICallGateProvider<bool> getEnabled,
            ICallGateProvider<bool, bool> setEnabled,
            ICallGateProvider<bool> getControlMovement,
            ICallGateProvider<bool, bool> setControlMovement,
            ICallGateProvider<string> getConfig,
            ICallGateProvider<string, bool> setConfig,
            ICallGateProvider<string> getState)
        {
            if (string.Equals(channel, failChannel, StringComparison.Ordinal))
                throw new InvalidOperationException($"simulated failure for {channel}");

            return channel switch
            {
                MechanicsIpcProvider.GetEnabledChannel => getEnabled,
                MechanicsIpcProvider.SetEnabledChannel => setEnabled,
                MechanicsIpcProvider.GetControlMovementChannel => getControlMovement,
                MechanicsIpcProvider.SetControlMovementChannel => setControlMovement,
                MechanicsIpcProvider.GetConfigChannel => getConfig,
                MechanicsIpcProvider.SetConfigChannel => setConfig,
                MechanicsIpcProvider.GetStateChannel => getState,
                _ => throw new NotImplementedException(),
            };
        }

        private ICallGateProvider<TRet> FuncProvider<TRet>(string channel, Action<Func<TRet>> register) =>
            DispatchProxyStub.Create<ICallGateProvider<TRet>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterFunc":
                        register((Func<TRet>)args![0]!);
                        return true;
                    case "UnregisterFunc":
                        UnregisteredChannels.Add(channel);
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

        private ICallGateProvider<T1, TRet> Func1Provider<T1, TRet>(string channel, Action<Func<T1, TRet>> register) =>
            DispatchProxyStub.Create<ICallGateProvider<T1, TRet>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterFunc":
                        register((Func<T1, TRet>)args![0]!);
                        return true;
                    case "UnregisterFunc":
                        UnregisteredChannels.Add(channel);
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

        public bool GetEnabled() => RawGetEnabled!.Invoke();
        public bool SetEnabled(bool enabled) => RawSetEnabled!.Invoke(enabled);
        public bool GetControlMovement() => RawGetControlMovement!.Invoke();
        public bool SetControlMovement(bool controlMovement) => RawSetControlMovement!.Invoke(controlMovement);
        public string GetConfig() => RawGetConfig!.Invoke();
        public bool SetConfig(string json) => RawSetConfig!.Invoke(json);
        public string GetState() => RawGetState!.Invoke();
    }
}
