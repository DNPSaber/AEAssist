using System.Diagnostics;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// ImGui 自动化探针与纯托管布局审计逻辑单元测试（无需 ImGui 上下文与 OpenGL）。
public sealed class UiAutomationTests
{
    [Fact]
    public void StripLabelRemovesTripleAndDoubleHashSuffixesWithoutTouchingVisibleText()
    {
        Assert.Equal(string.Empty, UiAutomationProbe.StripLabel(null));
        Assert.Equal(string.Empty, UiAutomationProbe.StripLabel(string.Empty));
        Assert.Equal("Settings", UiAutomationProbe.StripLabel("Settings"));
        Assert.Equal("Settings", UiAutomationProbe.StripLabel("Settings##home-open-settings"));
        Assert.Equal("AEAssist4", UiAutomationProbe.StripLabel("AEAssist4##MainWindow"));
        Assert.Equal("ACR 总览 - Bard", UiAutomationProbe.StripLabel("ACR 总览 - Bard###acr-hub-ai.bard"));
        Assert.Equal(string.Empty, UiAutomationProbe.StripLabel("##SearchInput"));
    }

    [Fact]
    public void LooksLikeUnresolvedLocKeyFlagsRawKeysAndIgnoresFilesOrKnownTokens()
    {
        Assert.True(UiLayoutAuditor.LooksLikeUnresolvedLocKey("combat.tab_overview"));
        Assert.True(UiLayoutAuditor.LooksLikeUnresolvedLocKey("[ai.bard.opener]"));
        Assert.True(UiLayoutAuditor.LooksLikeUnresolvedLocKey("actions.queue_manual"));

        Assert.False(UiLayoutAuditor.LooksLikeUnresolvedLocKey("Settings"));
        Assert.False(UiLayoutAuditor.LooksLikeUnresolvedLocKey("校验是否正常"));
        Assert.False(UiLayoutAuditor.LooksLikeUnresolvedLocKey("BardAI.dll"));
        Assert.False(UiLayoutAuditor.LooksLikeUnresolvedLocKey("timeline-api.json"));
        Assert.True(UiLayoutAuditor.LooksLikeUnresolvedLocKey("bard.cut_song"));
        Assert.True(UiLayoutAuditor.LooksLikeUnresolvedLocKey("bard.active_song"));
        Assert.False(UiLayoutAuditor.LooksLikeUnresolvedLocKey("bard.cut_song", ["bard."]));
        Assert.False(UiLayoutAuditor.LooksLikeUnresolvedLocKey("bard.active_song", ["bard."]));
        Assert.False(UiLayoutAuditor.LooksLikeUnresolvedLocKey("v0.0.0.1"));
        Assert.False(UiLayoutAuditor.LooksLikeUnresolvedLocKey("Lv.100 | Brd"));
    }

    [Fact]
    public void AuditDetectsOutOfViewportZeroSizeOverflowOverlapAndLocKeyLeak()
    {
        var win = new UiWindowAuditInfo(
            "AEAssist4##MainWindow",
            new Vector2(20f, 20f),
            new Vector2(500f, 400f),
            new Vector2(28f, 48f),
            new Vector2(512f, 412f),
            new Vector2(0f, 120f),
            Visible: true,
            IsChild: false,
            IsPopup: false);

        var offscreenWin = new UiWindowAuditInfo(
            "Offscreen###off",
            new Vector2(1200f, 100f),
            new Vector2(400f, 200f),
            new Vector2(1208f, 128f),
            new Vector2(1592f, 292f),
            Vector2.Zero,
            Visible: true,
            IsChild: false,
            IsPopup: false);

        var nodes = new[]
        {
            MakeNode(0, win.Name, UiWidgetRole.Button, "tiny##1", new Vector2(40f, 60f), new Vector2(41f, 61f)),
            MakeNode(1, win.Name, UiWidgetRole.Button, "overflow##2", new Vector2(450f, 90f), new Vector2(560f, 114f)),
            MakeNode(2, win.Name, UiWidgetRole.Checkbox, "left##3", new Vector2(40f, 140f), new Vector2(140f, 164f)),
            MakeNode(3, win.Name, UiWidgetRole.Checkbox, "overlap##4", new Vector2(45f, 142f), new Vector2(145f, 166f)),
            MakeNode(4, win.Name, UiWidgetRole.Text, "combat.missing_key", new Vector2(40f, 200f), new Vector2(200f, 218f)),
            // Card 与 Text 为非交互/容器角色，不参与重叠告警
            MakeNode(5, win.Name, UiWidgetRole.Card, "card##c1", new Vector2(36f, 136f), new Vector2(200f, 230f)),
        };

        var findings = UiLayoutAuditor.Audit([win, offscreenWin], nodes, 1440, 900);

        Assert.Contains(findings, f => f.Rule == "WindowOutOfViewport" && f.WindowName == "Offscreen###off");
        Assert.Contains(findings, f => f.Rule == "ZeroSizeWidget" && f.Message.Contains("tiny##1"));
        Assert.Contains(findings, f => f.Rule == "HorizontalOverflow" && f.Message.Contains("overflow##2"));
        Assert.Contains(findings, f => f.Rule == "SiblingOverlap" && f.Message.Contains("left##3") && f.Message.Contains("overlap##4"));
        Assert.Contains(findings, f => f.Rule == "UnresolvedLocKey" && f.Message.Contains("combat.missing_key"));
    }

    private static UiWidgetNode MakeNode(int idx, string win, UiWidgetRole role, string rawId, Vector2 min, Vector2 max)
        => new(
            idx,
            win,
            win,
            role,
            rawId,
            UiAutomationProbe.StripLabel(rawId),
            (uint)(idx + 100),
            min,
            max,
            new Vector2(28f, 48f),
            new Vector2(512f, 412f),
            Hovered: false,
            Active: false,
            Visible: true,
            Enabled: true,
            Checked: null,
            ValueText: null,
            IsPopup: false);

    [Fact]
    public async Task HostCommandServiceRegistersSlashAeAndDispatchesSubcommandsAndUnregistersOnDispose()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);

        using var provider = services.BuildServiceProvider();
        var commands = (MockCommandManager)provider.GetRequiredService<ICommandManager>();
        var mainWindow = provider.GetRequiredService<MainWindow>();
        var combat = provider.GetRequiredService<ICombatRoutineService>();
        var uiService = provider.GetRequiredService<IRotationUiService>();
        var hostCommands = provider.GetRequiredService<HostCommandService>();

        hostCommands.Register();
        Assert.True(commands.Commands.ContainsKey(HostCommandService.MainCommand));

        // /ae -> toggle MainWindow
        mainWindow.IsOpen = true;
        Assert.True(commands.ProcessCommand("/ae"));
        Assert.False(mainWindow.IsOpen);
        Assert.True(commands.ProcessCommand("/ae"));
        Assert.True(mainWindow.IsOpen);

        // /ae config -> 主窗口切到宿主设置页，再来一次退回模块页（主窗口本来就开着，所以不关）
        Assert.True(commands.ProcessCommand("/ae config"));
        Assert.True(mainWindow.SettingsShowing);
        Assert.True(commands.ProcessCommand("/ae config"));
        Assert.False(mainWindow.SettingsShowing);
        Assert.True(mainWindow.IsOpen);

        // 主窗口关着时 /ae config 顺带打开它；再来一次连窗口一起关上
        mainWindow.IsOpen = false;
        Assert.True(commands.ProcessCommand("/ae config"));
        Assert.True(mainWindow.SettingsShowing);
        Assert.True(commands.ProcessCommand("/ae config"));
        Assert.False(mainWindow.IsOpen);
        mainWindow.IsOpen = true;

        // /ae pause -> toggle pause, /ae stop -> stop, /ae start (run/resume) -> running
        combat.IsStopped = false;
        combat.IsPaused = false;
        combat.IsEnabled = true;
        Assert.True(commands.ProcessCommand("/ae pause"));
        Assert.True(combat.IsEnabled && combat.IsPaused && !combat.IsStopped);
        Assert.True(commands.ProcessCommand("/ae pause"));
        Assert.True(combat.IsEnabled && !combat.IsPaused && !combat.IsStopped);
        Assert.True(commands.ProcessCommand("/ae stop"));
        Assert.True(!combat.IsEnabled && combat.IsStopped);

        // From Stopped -> /ae start switches to Running, and is idempotent when already Running
        Assert.True(commands.ProcessCommand("/ae start"));
        Assert.True(combat.IsEnabled && !combat.IsPaused && !combat.IsStopped);
        Assert.True(commands.ProcessCommand("/ae start"));
        Assert.True(combat.IsEnabled && !combat.IsPaused && !combat.IsStopped);

        // From Paused -> /ae start switches to Running
        Assert.True(commands.ProcessCommand("/ae pause"));
        Assert.True(combat.IsEnabled && combat.IsPaused && !combat.IsStopped);
        Assert.True(commands.ProcessCommand("/ae start"));
        Assert.True(combat.IsEnabled && !combat.IsPaused && !combat.IsStopped);

        // Aliases & casing: /ae run from Stopped, /ae RESUME from Paused
        Assert.True(commands.ProcessCommand("/ae stop"));
        Assert.True(!combat.IsEnabled && combat.IsStopped);
        Assert.True(commands.ProcessCommand("/ae run"));
        Assert.True(combat.IsEnabled && !combat.IsPaused && !combat.IsStopped);
        Assert.True(commands.ProcessCommand("/ae pause"));
        Assert.True(combat.IsPaused);
        Assert.True(commands.ProcessCommand("/ae RESUME"));
        Assert.True(combat.IsEnabled && !combat.IsPaused && !combat.IsStopped);

        var loc = provider.GetRequiredService<ILocalization>();
        Assert.Contains("start", loc.Translate("command.ae_help"), StringComparison.Ordinal);
        Assert.Contains("start", loc.Translate("command.ae_usage"), StringComparison.Ordinal);

        // /ae hub -> toggle AcrHubWindow on active IRotationUiSession
        using var dir = new TemporaryDirectory();
        var identity = new RotationIdentity(new("demo"), new("rot"));
        var uiDef = new RotationUi([], [], []);
        await using var uiSession = uiService.CreateSession(
            identity,
            PackageSessionKey.Create("demo"),
            dir.Path,
            uiDef,
            new HashSet<string>());
        uiService.SetCurrent(uiSession);
        try
        {
            Assert.False(uiSession.OverlayLayout.HubOpen);
            Assert.True(commands.ProcessCommand("/ae hub"));
            Assert.True(uiSession.OverlayLayout.HubOpen);
            Assert.True(commands.ProcessCommand("/ae hub"));
            Assert.False(uiSession.OverlayLayout.HubOpen);
        }
        finally
        {
            uiService.SetCurrent(null);
        }

        hostCommands.Dispose();
        Assert.False(commands.Commands.ContainsKey(HostCommandService.MainCommand));
    }

    [Fact]
    public void HostCommandServiceTargetSelectorCommandsTogglePersistAndSwitchPriority()
    {
        using var dir = new TemporaryDirectory();
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world, dir.Path);
        var chatGui = new RecordingChatGui();
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        services.AddSingleton<IChatGui>(chatGui);

        using var provider = services.BuildServiceProvider();
        var commands = (MockCommandManager)provider.GetRequiredService<ICommandManager>();
        var config = provider.GetRequiredService<Configuration>();
        var loc = provider.GetRequiredService<ILocalization>();
        var hostCommands = provider.GetRequiredService<HostCommandService>();

        config.TargetSelector.KeepCurrentTarget = true;
        hostCommands.Register();

        try
        {
            // /ae target -> toggle Enabled (false -> true -> false) and persist without losing other settings
            Assert.False(config.TargetSelector.Enabled);
            Assert.True(commands.ProcessCommand("/ae target"));
            Assert.True(config.TargetSelector.Enabled);
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.target_enabled")}", chatGui.Messages[^1]);
            using var reloadedHost = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path);
            var reloaded = Assert.IsType<Configuration>(reloadedHost.PluginInterface.GetPluginConfig());
            Assert.True(reloaded.TargetSelector.Enabled);
            Assert.True(reloaded.TargetSelector.KeepCurrentTarget);

            Assert.True(commands.ProcessCommand("/ae   TARGET  "));
            Assert.False(config.TargetSelector.Enabled);
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.target_disabled")}", chatGui.Messages[^1]);

            // /ae target on / off / toggle (including idempotent calls)
            Assert.True(commands.ProcessCommand("/ae target on"));
            Assert.True(config.TargetSelector.Enabled);
            Assert.True(commands.ProcessCommand("/ae target on"));
            Assert.True(config.TargetSelector.Enabled);
            Assert.True(commands.ProcessCommand("/ae target off"));
            Assert.False(config.TargetSelector.Enabled);
            Assert.True(commands.ProcessCommand("/ae target toggle"));
            Assert.True(config.TargetSelector.Enabled);

            // /ae target priority & next/prev cycle through all 5 enum values
            Assert.Equal(TargetSelectorPriority.Nearest, config.TargetSelector.Priority);
            TargetSelectorPriority[] expectedOrder =
            [
                TargetSelectorPriority.HighestMaxHp,
                TargetSelectorPriority.LowestMaxHp,
                TargetSelectorPriority.HighestCurrentHp,
                TargetSelectorPriority.LowestCurrentHp,
                TargetSelectorPriority.Nearest,
            ];

            for (var i = 0; i < expectedOrder.Length; i++)
            {
                var cmd = i % 2 == 0 ? "/ae target priority" : "/ae target priority next";
                Assert.True(commands.ProcessCommand(cmd));
                Assert.Equal(expectedOrder[i], config.TargetSelector.Priority);
                var expectedPriorityLabel = loc.Translate(expectedOrder[i].ToLocalizationKey());
                Assert.Equal(
                    $"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.target_priority", expectedPriorityLabel)}",
                    chatGui.Messages[^1]);
            }

            Assert.True(commands.ProcessCommand("/ae target priority prev"));
            Assert.Equal(TargetSelectorPriority.LowestCurrentHp, config.TargetSelector.Priority);
            Assert.True(commands.ProcessCommand("/ae target priority prev"));
            Assert.Equal(TargetSelectorPriority.HighestCurrentHp, config.TargetSelector.Priority);

            // /ae target priority <mode> supports aliases, casing, dashes/underscores and persists
            (string Mode, TargetSelectorPriority Expected)[] explicitModes =
            [
                ("nearest", TargetSelectorPriority.Nearest),
                ("highest_max_hp", TargetSelectorPriority.HighestMaxHp),
                ("lowest-max-hp", TargetSelectorPriority.LowestMaxHp),
                ("HighestCurrentHp", TargetSelectorPriority.HighestCurrentHp),
                ("lowest_current_hp", TargetSelectorPriority.LowestCurrentHp),
                ("near", TargetSelectorPriority.Nearest),
            ];
            foreach (var (mode, expected) in explicitModes)
            {
                Assert.True(commands.ProcessCommand($"/ae target priority {mode}"));
                Assert.Equal(expected, config.TargetSelector.Priority);
            }

            Assert.True(commands.ProcessCommand("/ae target priority highest_max_hp"));
            using var reloadedPriorityHost = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path);
            var reloadedPriority = Assert.IsType<Configuration>(reloadedPriorityHost.PluginInterface.GetPluginConfig());
            Assert.Equal(TargetSelectorPriority.HighestMaxHp, reloadedPriority.TargetSelector.Priority);

            // Chinese localization feedback
            config.UiLanguage = "zh-CN";
            loc.Reload();
            Assert.True(commands.ProcessCommand("/ae target off"));
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} 自动选择敌人：已关闭", chatGui.Messages[^1]);
            Assert.True(commands.ProcessCommand("/ae target priority lowest_current_hp"));
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} 固定选敌优先级：当前生命值最低", chatGui.Messages[^1]);

            // Invalid/extra arguments do not mutate settings and print command.target_usage
            var countBeforeInvalid = chatGui.Messages.Count;
            string[] invalidCommands =
            [
                "/ae target bogus",
                "/ae target on extra",
                "/ae target priority bogus",
                "/ae target priority 99",
                "/ae target priority nearest extra",
            ];
            foreach (var invalid in invalidCommands)
            {
                Assert.True(commands.ProcessCommand(invalid));
                Assert.False(config.TargetSelector.Enabled);
                Assert.Equal(TargetSelectorPriority.LowestCurrentHp, config.TargetSelector.Priority);
                Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.target_usage")}", chatGui.Messages[^1]);
            }
            Assert.Equal(countBeforeInvalid + invalidCommands.Length, chatGui.Messages.Count);
        }
        finally
        {
            hostCommands.Dispose();
        }
    }

    [Fact]
    public void HostCommandServiceLogCommandValidatesRangeAndLaunchesPacker()
    {
        using var dir = new TemporaryDirectory();
        var runtimeRoot = Path.Combine(dir.Path, "runtime");
        var coreDir = Path.Combine(runtimeRoot, "Core");
        var logDir = Path.Combine(dir.Path, "Log");
        Directory.CreateDirectory(coreDir);
        var scriptPath = Path.Combine(runtimeRoot, "pack-combat-logs.bat");
        File.WriteAllText(scriptPath, "@echo off\r\n");

        var capturedProcesses = new List<ProcessStartInfo>();
        var returnNullProcess = false;
        var launcher = new CombatLogToolsLauncher(psi =>
        {
            capturedProcesses.Add(psi);
            return returnNullProcess ? null : new Process();
        });
        var pathLayout = new RuntimePathLayout(
            runtimeRoot,
            coreDir,
            Path.Combine(coreDir, "Resources"),
            Path.Combine(runtimeRoot, "ACR"),
            Path.Combine(runtimeRoot, "TimelineSkills"),
            Path.Combine(runtimeRoot, "Timelines"),
            logDir);

        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world, dir.Path);
        var chatGui = new RecordingChatGui();
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        services.AddSingleton<IChatGui>(chatGui);
        services.AddSingleton(launcher);
        services.AddSingleton(pathLayout);

        using var provider = services.BuildServiceProvider();
        var commands = (MockCommandManager)provider.GetRequiredService<ICommandManager>();
        var config = provider.GetRequiredService<Configuration>();
        var loc = provider.GetRequiredService<ILocalization>();
        var hostCommands = provider.GetRequiredService<HostCommandService>();

        hostCommands.Register();
        try
        {
            // /ae log & /ae LOG -> default count 10, generalLogCount 10
            Assert.True(commands.ProcessCommand("/ae log"));
            Assert.Single(capturedProcesses);
            var defaultPsi = capturedProcesses[^1];
            Assert.Equal("powershell.exe", defaultPsi.FileName);
            Assert.False(defaultPsi.UseShellExecute);
            Assert.True(defaultPsi.CreateNoWindow);
            Assert.Equal(scriptPath, defaultPsi.Environment["AE_SELF_PATH"]);
            Assert.Equal("6", defaultPsi.Environment["AE_ARGC"]);
            Assert.Equal("--log-dir", defaultPsi.Environment["AE_ARG_0"]);
            Assert.Equal(logDir, defaultPsi.Environment["AE_ARG_1"]);
            Assert.Equal("--count", defaultPsi.Environment["AE_ARG_2"]);
            Assert.Equal("10", defaultPsi.Environment["AE_ARG_3"]);
            Assert.Equal("--select", defaultPsi.Environment["AE_ARG_4"]);
            Assert.Equal("--no-pause", defaultPsi.Environment["AE_ARG_5"]);
            Assert.Contains("-Command", defaultPsi.ArgumentList);
            Assert.DoesNotContain(scriptPath, defaultPsi.Arguments, StringComparison.Ordinal);
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.log_pack_started", 10, 10)}", chatGui.Messages[^1]);

            Assert.True(commands.ProcessCommand("/ae   LOG  "));
            Assert.Equal(2, capturedProcesses.Count);
            Assert.Equal("6", capturedProcesses[^1].Environment["AE_ARGC"]);
            Assert.Equal("10", capturedProcesses[^1].Environment["AE_ARG_3"]);
            Assert.False(capturedProcesses[^1].Environment.ContainsKey("AE_ARG_6"));

            // Explicit counts within [3, 100]
            foreach (var count in new[] { 3, 25, 100 })
            {
                Assert.True(commands.ProcessCommand($"/ae log {count}"));
                Assert.Equal("6", capturedProcesses[^1].Environment["AE_ARGC"]);
                Assert.Equal(count.ToString(), capturedProcesses[^1].Environment["AE_ARG_3"]);
                Assert.False(capturedProcesses[^1].Environment.ContainsKey("AE_ARG_6"));
                Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.log_pack_started", count, count)}", chatGui.Messages[^1]);
            }

            // Explicit 2-arg form: /ae log <combatCount 3..100> <generalLogCount 0..100>
            Assert.True(commands.ProcessCommand("/ae log 15 5"));
            Assert.Equal("8", capturedProcesses[^1].Environment["AE_ARGC"]);
            Assert.Equal("--count", capturedProcesses[^1].Environment["AE_ARG_2"]);
            Assert.Equal("15", capturedProcesses[^1].Environment["AE_ARG_3"]);
            Assert.Equal("--log-count", capturedProcesses[^1].Environment["AE_ARG_4"]);
            Assert.Equal("5", capturedProcesses[^1].Environment["AE_ARG_5"]);
            Assert.Equal("--select", capturedProcesses[^1].Environment["AE_ARG_6"]);
            Assert.Equal("--no-pause", capturedProcesses[^1].Environment["AE_ARG_7"]);
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.log_pack_started", 15, 5)}", chatGui.Messages[^1]);

            Assert.True(commands.ProcessCommand("/ae log 10 0"));
            Assert.Equal("8", capturedProcesses[^1].Environment["AE_ARGC"]);
            Assert.Equal("--count", capturedProcesses[^1].Environment["AE_ARG_2"]);
            Assert.Equal("10", capturedProcesses[^1].Environment["AE_ARG_3"]);
            Assert.Equal("--log-count", capturedProcesses[^1].Environment["AE_ARG_4"]);
            Assert.Equal("0", capturedProcesses[^1].Environment["AE_ARG_5"]);
            Assert.Equal("--select", capturedProcesses[^1].Environment["AE_ARG_6"]);
            Assert.Equal("--no-pause", capturedProcesses[^1].Environment["AE_ARG_7"]);
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.log_pack_started", 10, 0)}", chatGui.Messages[^1]);

            // Chinese localization feedback
            config.UiLanguage = "zh-CN";
            loc.Reload();
            Assert.True(commands.ProcessCommand("/ae log 15"));
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} 已开始打包最近 15 场战斗日志与 15 份常规日志，完成后将自动定位压缩包。", chatGui.Messages[^1]);

            // Out-of-range, non-numeric, or extra tokens must not launch packer and must print usage
            var launchCountBeforeInvalid = capturedProcesses.Count;
            string[] invalidCommands =
            [
                "/ae log 0",
                "/ae log 2",
                "/ae log -5",
                "/ae log +10",
                "/ae log 101",
                "/ae log 999999999999",
                "/ae log abc",
                "/ae log 10 -1",
                "/ae log 10 101",
                "/ae log 10 extra",
                "/ae log 10 5 1",
            ];
            foreach (var invalid in invalidCommands)
            {
                Assert.True(commands.ProcessCommand(invalid));
                Assert.Equal(launchCountBeforeInvalid, capturedProcesses.Count);
                Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.log_usage")}", chatGui.Messages[^1]);
            }

            // Launcher failure prints PrintError with localized failure message
            returnNullProcess = true;
            Assert.True(commands.ProcessCommand("/ae log 5"));
            Assert.Single(chatGui.ErrorMessages);
            Assert.Equal(
                $"{HostChatFormatter.PrefixGlyphs} {loc.Translate("config.combat_log_action_failed", "Failed to start pack-combat-logs process.")}",
                chatGui.ErrorMessages[^1]);
        }
        finally
        {
            hostCommands.Dispose();
        }
    }

    [Fact]
    public void HostCommandServicePosCommandOverridesQueriesResetsAndRejectsInvalidArgs()
    {
        using var dir = new TemporaryDirectory();
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Role = JobRole.RangedDps });
        using var host = new MockDalamudHost(world, dir.Path);
        var chatGui = new RecordingChatGui();
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        services.AddSingleton<IChatGui>(chatGui);

        using var provider = services.BuildServiceProvider();
        var commands = (MockCommandManager)provider.GetRequiredService<ICommandManager>();
        var loc = provider.GetRequiredService<ILocalization>();
        var combat = provider.GetRequiredService<ICombatRoutineService>();
        var hostCommands = provider.GetRequiredService<HostCommandService>();

        hostCommands.Register();
        try
        {
            Assert.True(commands.ProcessCommand("/ae pos st"));
            Assert.Equal(PartyPosition.ST, combat.PartyPositionOverride);
            Assert.Equal(PartyPosition.ST, combat.PartyPosition);
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.pos_set", "ST")}", chatGui.Messages[^1]);

            Assert.True(commands.ProcessCommand("/ae pos"));
            var expectedCurrent = loc.Translate("combat.party_position.override_quick", "ST");
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.pos_current", expectedCurrent)}", chatGui.Messages[^1]);

            Assert.True(commands.ProcessCommand("/ae pos reset"));
            Assert.Null(combat.PartyPositionOverride);
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.pos_reset", combat.PartyPosition.ToShortCode())}", chatGui.Messages[^1]);

            Assert.True(commands.ProcessCommand("/ae pos invalid"));
            Assert.Equal($"{HostChatFormatter.PrefixGlyphs} {loc.Translate("command.pos_usage")}", chatGui.Messages[^1]);
        }
        finally
        {
            hostCommands.Dispose();
        }
    }

    private sealed class RecordingChatGui : MockChatGui, IChatGui
    {
        public List<string> Messages { get; } = [];
        public List<string> ErrorMessages { get; } = [];

        void IChatGui.Print(SeString message, string? messageTag, ushort? tagColor) =>
            Messages.Add(message.TextValue);

        void IChatGui.Print(string message, string? messageTag, ushort? tagColor) =>
            Messages.Add(message);

        void IChatGui.PrintError(SeString message, string? messageTag, ushort? tagColor)
        {
            Messages.Add(message.TextValue);
            ErrorMessages.Add(message.TextValue);
        }

        void IChatGui.PrintError(string message, string? messageTag, ushort? tagColor)
        {
            Messages.Add(message);
            ErrorMessages.Add(message);
        }
    }
}
