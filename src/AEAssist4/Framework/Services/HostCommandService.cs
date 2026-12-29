using System.Globalization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Windows;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.Services;

/// <summary>
/// 宿主斜杠命令服务：注册 <c>/ae</c> 并按子命令分发（主窗体 / ACR 总览 / 启动 / 暂停 / 停止 / 设置 / 目标选择器 / 战斗日志打包）。
/// </summary>
[Service]
internal sealed class HostCommandService : IDisposable
{
    public const string MainCommand = "/ae";
    internal const int MinPackLogCount = 3;
    internal const int DefaultPackLogCount = 10;
    internal const int MaxPackLogCount = 100;
    internal const int MinGeneralLogCount = 0;
    internal const int DefaultGeneralLogCount = 10;
    internal const int MaxGeneralLogCount = 100;
    private static readonly TargetSelectorPriority[] Priorities = Enum.GetValues<TargetSelectorPriority>();

    private readonly ICommandManager _commandManager;
    private readonly IChatGui _chatGui;
    private readonly ILocalization _localization;
    private readonly MainWindow _mainWindow;
    private readonly ICombatRoutineService _combatRoutine;
    private readonly IRotationUiService _rotationUiService;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly CombatLogToolsLauncher _logTools;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly DutyFlowService? _dutyFlowService;
    private readonly MechanicsCoordinator? _mechanicsCoordinator;
    private readonly DutyCycleOrchestrator? _dutyCycle;
    private readonly DutyFlowEngine? _flowEngine;
    private readonly MovementArbiter? _movementArbiter;
    private readonly EncounterHost? _encounterHost;
    private readonly MechanicsPluginConflictGuard? _mechanicsConflictGuard;
    private bool _registered;
    private bool _disposed;

    public HostCommandService(
        ICommandManager commandManager,
        IChatGui chatGui,
        ILocalization localization,
        MainWindow mainWindow,
        ICombatRoutineService combatRoutine,
        IRotationUiService rotationUiService,
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        CombatLogToolsLauncher logTools,
        RuntimePathLayout? pathLayout = null,
        DutyFlowService? dutyFlowService = null,
        MechanicsCoordinator? mechanicsCoordinator = null,
        DutyCycleOrchestrator? dutyCycle = null,
        DutyFlowEngine? flowEngine = null,
        MovementArbiter? movementArbiter = null,
        EncounterHost? encounterHost = null,
        MechanicsPluginConflictGuard? mechanicsConflictGuard = null)
    {
        _commandManager = commandManager;
        _chatGui = chatGui;
        _localization = localization;
        _mainWindow = mainWindow;
        _combatRoutine = combatRoutine;
        _rotationUiService = rotationUiService;
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _logTools = logTools;
        _pathLayout = pathLayout;
        _dutyFlowService = dutyFlowService;
        _mechanicsCoordinator = mechanicsCoordinator;
        _dutyCycle = dutyCycle;
        _flowEngine = flowEngine;
        _movementArbiter = movementArbiter;
        _encounterHost = encounterHost;
        _mechanicsConflictGuard = mechanicsConflictGuard;
    }

    /// <summary>向 Dalamud 命令管理器注册宿主命令。</summary>
    public void Register()
    {
        if (_disposed || _registered)
            return;

        _commandManager.AddHandler(MainCommand, new CommandInfo(OnCommand)
        {
            HelpMessage = _localization.Translate("command.ae_help"), // AEAssist4 主命令帮助
            ShowInHelp = true,
        });
        _registered = true;
    }

    private void OnCommand(string _, string arguments) => Dispatch(arguments);

    /// <summary>解析并分发 <c>/ae</c> 后的子命令参数。</summary>
    internal void Dispatch(string arguments)
    {
        var tokens = (arguments ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            _mainWindow.IsOpen = !_mainWindow.IsOpen;
            return;
        }

        var subcommand = tokens[0];

        if (string.Equals(subcommand, "hub", StringComparison.OrdinalIgnoreCase))
        {
            var ui = _rotationUiService.Current;
            if (ui is null)
            {
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("command.no_active_acr")); // 当前未加载或未选中任何 ACR
                return;
            }

            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetHubOpen(ui.OverlayLayout, !ui.OverlayLayout.HubOpen));
            return;
        }

        if (string.Equals(subcommand, "start", StringComparison.OrdinalIgnoreCase)
            || string.Equals(subcommand, "run", StringComparison.OrdinalIgnoreCase)
            || string.Equals(subcommand, "resume", StringComparison.OrdinalIgnoreCase))
        {
            _combatRoutine.IsStopped = false;
            _combatRoutine.IsPaused = false;
            _combatRoutine.IsEnabled = true;
            return;
        }

        if (string.Equals(subcommand, "pause", StringComparison.OrdinalIgnoreCase))
        {
            if (_combatRoutine.IsPaused)
            {
                _combatRoutine.IsStopped = false;
                _combatRoutine.IsPaused = false;
                _combatRoutine.IsEnabled = true;
            }
            else
            {
                _combatRoutine.IsStopped = false;
                _combatRoutine.IsEnabled = true;
                _combatRoutine.IsPaused = true;
            }
            return;
        }

        if (string.Equals(subcommand, "stop", StringComparison.OrdinalIgnoreCase))
        {
            _combatRoutine.IsPaused = false;
            _combatRoutine.IsStopped = true;
            _combatRoutine.IsEnabled = false;
            return;
        }

        if (string.Equals(subcommand, "config", StringComparison.OrdinalIgnoreCase))
        {
            _mainWindow.ToggleSettings();
            return;
        }

        if (string.Equals(subcommand, "target", StringComparison.OrdinalIgnoreCase))
        {
            HandleTargetCommand(tokens.AsSpan(1));
            return;
        }

        if (string.Equals(subcommand, "log", StringComparison.OrdinalIgnoreCase))
        {
            HandleLogCommand(tokens.AsSpan(1));
            return;
        }

        if (string.Equals(subcommand, "pos", StringComparison.OrdinalIgnoreCase)
            || string.Equals(subcommand, "position", StringComparison.OrdinalIgnoreCase))
        {
            HandlePartyPositionCommand(tokens.AsSpan(1));
            return;
        }

        if (string.Equals(subcommand, "trust", StringComparison.OrdinalIgnoreCase))
        {
            HandleTrustCommand(tokens.AsSpan(1));
            return;
        }

        HostChatFormatter.Print(_chatGui, _localization.Translate("command.ae_usage")); // 命令行用法提示
    }

    private void HandleLogCommand(ReadOnlySpan<string> args)
    {
        int count;
        int generalLogCount;
        if (args.Length == 0)
        {
            count = DefaultPackLogCount;
            generalLogCount = DefaultGeneralLogCount;
        }
        else if (args.Length == 1
            && int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= MinPackLogCount
            && parsed <= MaxPackLogCount)
        {
            count = parsed;
            generalLogCount = parsed;
        }
        else if (args.Length == 2
            && int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedCombat)
            && parsedCombat >= MinPackLogCount
            && parsedCombat <= MaxPackLogCount
            && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedGeneral)
            && parsedGeneral >= MinGeneralLogCount
            && parsedGeneral <= MaxGeneralLogCount)
        {
            count = parsedCombat;
            generalLogCount = parsedGeneral;
        }
        else
        {
            PrintLogUsage();
            return;
        }

        var result = _logTools.LaunchPackRecentLogs(
            ResolveLogDirectory(),
            ResolveRuntimeRoot(),
            ResolveCoreDirectory(),
            count,
            generalLogCount);
        if (result.Ok)
        {
            HostChatFormatter.Print(
                _chatGui,
                _localization.Translate("command.log_pack_started", count, generalLogCount)); // 已开始打包最近 {0} 场战斗日志与 {1} 份常规日志，完成后将自动定位压缩包。
        }
        else
        {
            HostChatFormatter.PrintError(
                _chatGui,
                _localization.Translate("config.combat_log_action_failed", result.Error ?? string.Empty)); // 日志操作失败：{0}
        }
    }

    private void PrintLogUsage() =>
        HostChatFormatter.Print(_chatGui, _localization.Translate("command.log_usage")); // 战斗日志打包命令用法提示

    private void HandleTrustCommand(ReadOnlySpan<string> args)
    {
        var mechSettings = _configuration.Mechanics ??= new MechanicsSettings();
        var flowSettings = _configuration.DutyFlow ??= new DutyFlowSettings();
        mechSettings.Normalize();
        flowSettings.Normalize();

        if (args.Length == 0 || (args.Length == 1 && string.Equals(args[0], "status", StringComparison.OrdinalIgnoreCase)))
        {
            PrintTrustStatus(mechSettings, flowSettings);
            return;
        }

        var action = args[0];
        if (args.Length == 1 && (string.Equals(action, "on", StringComparison.OrdinalIgnoreCase)
            || string.Equals(action, "start", StringComparison.OrdinalIgnoreCase)
            || string.Equals(action, "1", StringComparison.Ordinal)))
        {
            var mechBlocked = _mechanicsConflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true;
            if (mechBlocked)
            {
                _mechanicsCoordinator?.DeactivateIfConflictBlocked();
                HostChatFormatter.PrintError(
                    _chatGui,
                    _localization.Translate("command.trust_mechanics_blocked_by_plugin", _mechanicsConflictGuard!.ConflictingPluginName)); // 检测到已启用冲突插件 {0}，不允许开启机制避险，已自动关闭。
            }
            else
            {
                mechSettings.Enabled = true;
            }

            if (_dutyFlowService is not null)
                _dutyFlowService.StartCycle();
            else
                flowSettings.Enabled = true;

            _configuration.Save(_pluginInterface);
            if (!mechBlocked)
                HostChatFormatter.Print(_chatGui, _localization.Translate("command.trust_enabled")); // 副本流程与自动避险：已开启
            return;
        }

        if (args.Length == 1 && (string.Equals(action, "off", StringComparison.OrdinalIgnoreCase)
            || string.Equals(action, "stop", StringComparison.OrdinalIgnoreCase)
            || string.Equals(action, "0", StringComparison.Ordinal)))
        {
            mechSettings.Enabled = false;
            if (_dutyFlowService is not null)
            {
                _dutyFlowService.StopCycle();
            }
            else
            {
                flowSettings.Enabled = false;
                _dutyCycle?.Stop();
                _flowEngine?.Stop();
                _movementArbiter?.Reset();
            }

            _configuration.Save(_pluginInterface);
            HostChatFormatter.Print(_chatGui, _localization.Translate("command.trust_disabled")); // 副本流程与自动避险：已关闭
            return;
        }

        if (string.Equals(action, "radar", StringComparison.OrdinalIgnoreCase))
        {
            bool nextRadar;
            if (args.Length == 1 || (args.Length == 2 && string.Equals(args[1], "toggle", StringComparison.OrdinalIgnoreCase)))
                nextRadar = !mechSettings.Radar.Enabled;
            else if (args.Length == 2 && (string.Equals(args[1], "on", StringComparison.OrdinalIgnoreCase) || string.Equals(args[1], "1", StringComparison.Ordinal)))
                nextRadar = true;
            else if (args.Length == 2 && (string.Equals(args[1], "off", StringComparison.OrdinalIgnoreCase) || string.Equals(args[1], "0", StringComparison.Ordinal)))
                nextRadar = false;
            else
            {
                PrintTrustUsage();
                return;
            }

            if (nextRadar && _mechanicsConflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true)
            {
                _mechanicsCoordinator?.DeactivateIfConflictBlocked();
                HostChatFormatter.PrintError(
                    _chatGui,
                    _localization.Translate("command.trust_mechanics_blocked_by_plugin", _mechanicsConflictGuard!.ConflictingPluginName)); // 检测到已启用冲突插件 {0}，不允许开启机制避险，已自动关闭。
                return;
            }

            mechSettings.Radar.Enabled = nextRadar;
            _configuration.Save(_pluginInterface);
            HostChatFormatter.Print(
                _chatGui,
                _localization.Translate(nextRadar ? "command.trust_radar_enabled" : "command.trust_radar_disabled")); // 2D 战术雷达开关提示
            return;
        }

        if (args.Length == 1 && string.Equals(action, "pause", StringComparison.OrdinalIgnoreCase))
        {
            if (_dutyFlowService is not null)
            {
                _dutyFlowService.PauseCycle();
                HostChatFormatter.Print(_chatGui, _localization.Translate("command.trust_paused")); // 副本流程已暂停
            }
            else
            {
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("command.trust_service_unavailable")); // 副本流程服务当前不可用
            }
            return;
        }

        if (args.Length == 1 && string.Equals(action, "resume", StringComparison.OrdinalIgnoreCase))
        {
            if (_dutyFlowService is not null)
            {
                _dutyFlowService.ResumeCycle();
                HostChatFormatter.Print(_chatGui, _localization.Translate("command.trust_resumed")); // 副本流程已恢复
            }
            else
            {
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("command.trust_service_unavailable")); // 副本流程服务当前不可用
            }
            return;
        }

        if (args.Length == 1 && string.Equals(action, "reload", StringComparison.OrdinalIgnoreCase))
        {
            if (_dutyFlowService is not null)
            {
                if (_dutyFlowService.ReloadAndResume(DutyFlowResumeMode.ByOriginalNodeId, -1, out var reloadMsg))
                    HostChatFormatter.Print(_chatGui, _localization.Translate("command.trust_reloaded", reloadMsg)); // 已重载并恢复：{0}
                else
                    HostChatFormatter.PrintError(_chatGui, _localization.Translate("command.trust_reload_failed", reloadMsg)); // 重载失败：{0}
            }
            else
            {
                HostChatFormatter.PrintError(_chatGui, _localization.Translate("command.trust_service_unavailable")); // 副本流程服务当前不可用
            }
            return;
        }

        if (args.Length == 2 && string.Equals(action, "step", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var stepIndex))
        {
            if (_dutyFlowService is not null && _dutyFlowService.JumpToNode(stepIndex, out var stepMsg))
            {
                HostChatFormatter.Print(_chatGui, _localization.Translate("command.trust_step_ok", stepMsg)); // 已跳转节点：{0}
                return;
            }

            var total = _flowEngine?.TotalNodes ?? 0;
            HostChatFormatter.PrintError(
                _chatGui,
                _localization.Translate("command.trust_step_failed", stepIndex, total)); // 无法跳转至目标节点
            return;
        }

        if (string.Equals(action, "strat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(action, "strategy", StringComparison.OrdinalIgnoreCase))
        {
            HandleTrustStratCommand(mechSettings, args[1..]);
            return;
        }

        PrintTrustUsage();
    }

    private void HandleTrustStratCommand(MechanicsSettings settings, ReadOnlySpan<string> args)
    {
        const string GlobalBuiltInList = "Game8, Moogle, WildUnified, NaPf";

        if (args.Length > 1)
        {
            HostChatFormatter.Print(_chatGui, _localization.Translate("command.trust_strat_usage")); // 副本攻略命令用法提示
            return;
        }

        var dutyKey = _encounterHost?.ActiveDutyKey;
        if (!string.IsNullOrWhiteSpace(dutyKey) && _encounterHost is { ActiveStrategies.Profiles.Count: > 0 })
        {
            var profiles = _encounterHost.ActiveStrategies.Profiles;
            var presetIds = new string[profiles.Count];
            for (var i = 0; i < profiles.Count; i++)
                presetIds[i] = profiles[i].StrategyId;
            var availableList = string.Join(", ", presetIds);

            if (args.Length == 0)
            {
                var current = settings.GetEffectiveSelection(dutyKey).StrategyId;
                HostChatFormatter.Print(
                    _chatGui,
                    _localization.Translate("command.trust_strat_current", dutyKey, current, availableList)); // 当前副本攻略状态
                return;
            }

            var target = args[0];
            if (string.Equals(target, "reset", StringComparison.OrdinalIgnoreCase)
                || string.Equals(target, "default", StringComparison.OrdinalIgnoreCase))
            {
                settings.ResetEncounterStrategy(dutyKey);
                _mechanicsCoordinator?.InvalidateEpoch();
                _configuration.Save(_pluginInterface);
                HostChatFormatter.Print(
                    _chatGui,
                    _localization.Translate("command.trust_strat_reset", dutyKey, settings.ActiveStrategyProfileId)); // 已恢复默认副本攻略
                return;
            }

            var matched = false;
            for (var i = 0; i < profiles.Count; i++)
            {
                if (string.Equals(profiles[i].StrategyId, target, StringComparison.OrdinalIgnoreCase))
                {
                    target = profiles[i].StrategyId;
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                HostChatFormatter.PrintError(
                    _chatGui,
                    _localization.Translate("command.trust_strat_unknown", target, dutyKey, availableList)); // 未知攻略预设
                return;
            }

            var selection = settings.GetOrCreateEncounterSelection(dutyKey);
            selection.StrategyId = target;
            _mechanicsCoordinator?.InvalidateEpoch();
            _configuration.Save(_pluginInterface);
            HostChatFormatter.Print(
                _chatGui,
                _localization.Translate("command.trust_strat_switched", dutyKey, target, target)); // 已切换当前副本攻略
            return;
        }

        if (args.Length == 0)
        {
            HostChatFormatter.Print(
                _chatGui,
                _localization.Translate("command.trust_strat_global_current", settings.ActiveStrategyProfileId, GlobalBuiltInList)); // 全局攻略状态
            return;
        }

        var globalArg = args[0];
        if (string.Equals(globalArg, "reset", StringComparison.OrdinalIgnoreCase)
            || string.Equals(globalArg, "default", StringComparison.OrdinalIgnoreCase))
        {
            settings.ActiveStrategyProfileId = MechanicsSettings.StrategyProfileGame8;
            _mechanicsCoordinator?.InvalidateEpoch();
            _configuration.Save(_pluginInterface);
            HostChatFormatter.Print(
                _chatGui,
                _localization.Translate("command.trust_strat_global_reset", settings.ActiveStrategyProfileId)); // 已恢复全局默认攻略
            return;
        }

        string? canonicalGlobal = globalArg.ToLowerInvariant() switch
        {
            "game8" => MechanicsSettings.StrategyProfileGame8,
            "moogle" => MechanicsSettings.StrategyProfileMoogle,
            "wildunified" or "wild" => MechanicsSettings.StrategyProfileWildUnified,
            "napf" or "na" => MechanicsSettings.StrategyProfileNaPf,
            _ => null
        };
        if (canonicalGlobal is null)
        {
            HostChatFormatter.PrintError(
                _chatGui,
                _localization.Translate("command.trust_strat_unknown", globalArg, "global", GlobalBuiltInList)); // 未知全局攻略预设
            return;
        }

        settings.ActiveStrategyProfileId = canonicalGlobal;
        _mechanicsCoordinator?.InvalidateEpoch();
        _configuration.Save(_pluginInterface);
        HostChatFormatter.Print(
            _chatGui,
            _localization.Translate("command.trust_strat_global_switched", settings.ActiveStrategyProfileId)); // 已切换全局攻略
    }

    private void PrintTrustStatus(MechanicsSettings mechSettings, DutyFlowSettings flowSettings)
    {
        var enabledText = mechSettings.Enabled || flowSettings.Enabled ? "ON" : "OFF";
        var radarText = mechSettings.Radar.Enabled ? "ON" : "OFF";
        var cycleState = _dutyCycle?.State.ToString() ?? "Stopped";
        var owner = _movementArbiter?.Owner.ToString() ?? "None";
        var mode = mechSettings.Coop.ForceHumanPartyMode ? "Human" : "Auto";
        var stepText = _flowEngine is { TotalNodes: > 0 }
            ? string.Create(CultureInfo.InvariantCulture, $"{_flowEngine.CurrentNodeIndex}/{_flowEngine.TotalNodes}")
            : "0/0";
        HostChatFormatter.Print(
            _chatGui,
            _localization.Translate("command.trust_status", enabledText, radarText, mode, cycleState, stepText, owner)); // 机制避险与流程状态摘要
    }

    private void PrintTrustUsage() =>
        HostChatFormatter.Print(_chatGui, _localization.Translate("command.trust_usage")); // 亲信战友命令用法提示

    private void HandlePartyPositionCommand(ReadOnlySpan<string> args)
    {
        if (args.Length == 0)
        {
            var effective = _combatRoutine.PartyPosition;
            var posLabel = effective != PartyPosition.None
                ? effective.ToShortCode()
                : _localization.Translate("combat.party_position.none"); // 未指定
            var modeLabel = _combatRoutine.PartyPositionOverride.HasValue
                ? _localization.Translate("combat.party_position.override_quick", posLabel) // {0} (临时)
                : _localization.Translate("combat.party_position.default_quick", posLabel); // 默认 ({0})
            HostChatFormatter.Print(_chatGui, _localization.Translate("command.pos_current", modeLabel)); // 当前队内位置：{0}
            return;
        }

        if (args.Length != 1)
        {
            HostChatFormatter.Print(_chatGui, _localization.Translate("command.pos_usage")); // 队内位置命令用法提示
            return;
        }

        var token = args[0];
        if (string.Equals(token, "reset", StringComparison.OrdinalIgnoreCase)
            || string.Equals(token, "auto", StringComparison.OrdinalIgnoreCase)
            || string.Equals(token, "default", StringComparison.OrdinalIgnoreCase)
            || string.Equals(token, "clear", StringComparison.OrdinalIgnoreCase))
        {
            _combatRoutine.PartyPositionOverride = null;
            var restored = _combatRoutine.PartyPosition;
            var restoredLabel = restored != PartyPosition.None
                ? restored.ToShortCode()
                : _localization.Translate("combat.party_position.none"); // 未指定
            HostChatFormatter.Print(_chatGui, _localization.Translate("command.pos_reset", restoredLabel)); // 已恢复跟随职业偏好位置：{0}
            return;
        }

        if (PartyPositionExtensions.TryParse(token, out var parsed))
        {
            _combatRoutine.PartyPositionOverride = parsed;
            HostChatFormatter.Print(_chatGui, _localization.Translate("command.pos_set", parsed.ToShortCode())); // 已临时切换队内位置为：{0}
            return;
        }

        HostChatFormatter.Print(_chatGui, _localization.Translate("command.pos_usage")); // 队内位置命令用法提示
    }

    private string ResolveLogDirectory()
        => !string.IsNullOrWhiteSpace(_pathLayout?.LogDirectory)
            ? _pathLayout.LogDirectory
            : App.LogDirectory;

    private string? ResolveRuntimeRoot()
        => !string.IsNullOrWhiteSpace(_pathLayout?.RuntimeRoot)
            ? _pathLayout.RuntimeRoot
            : string.IsNullOrWhiteSpace(App.BaseDirectory)
                ? null
                : App.BaseDirectory;

    private string? ResolveCoreDirectory()
        => !string.IsNullOrWhiteSpace(_pathLayout?.CoreDirectory)
            ? _pathLayout.CoreDirectory
            : string.IsNullOrWhiteSpace(App.CoreDirectory)
                ? null
                : App.CoreDirectory;

    private void HandleTargetCommand(ReadOnlySpan<string> args)
    {
        var settings = _configuration.TargetSelector ??= new TargetSelectorSettings();

        if (args.Length == 0)
        {
            SetTargetEnabled(settings, !settings.Enabled);
            return;
        }

        if (args.Length == 1)
        {
            var arg = args[0];
            if (string.Equals(arg, "toggle", StringComparison.OrdinalIgnoreCase))
            {
                SetTargetEnabled(settings, !settings.Enabled);
                return;
            }

            if (string.Equals(arg, "on", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "1", StringComparison.Ordinal))
            {
                SetTargetEnabled(settings, true);
                return;
            }

            if (string.Equals(arg, "off", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "false", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "0", StringComparison.Ordinal))
            {
                SetTargetEnabled(settings, false);
                return;
            }

            if (string.Equals(arg, "priority", StringComparison.OrdinalIgnoreCase))
            {
                CyclePriority(settings, 1);
                return;
            }

            PrintTargetUsage();
            return;
        }

        if (args.Length == 2 && string.Equals(args[0], "priority", StringComparison.OrdinalIgnoreCase))
        {
            var mode = args[1];
            if (string.Equals(mode, "next", StringComparison.OrdinalIgnoreCase))
            {
                CyclePriority(settings, 1);
                return;
            }

            if (string.Equals(mode, "prev", StringComparison.OrdinalIgnoreCase))
            {
                CyclePriority(settings, -1);
                return;
            }

            if (TryParsePriority(mode, out var priority))
            {
                SetTargetPriority(settings, priority);
                return;
            }
        }

        PrintTargetUsage();
    }

    private void SetTargetEnabled(TargetSelectorSettings settings, bool enabled)
    {
        if (settings.Enabled != enabled)
        {
            settings.Enabled = enabled;
            _configuration.Save(_pluginInterface);
        }

        HostChatFormatter.Print(
            _chatGui,
            _localization.Translate(enabled ? "command.target_enabled" : "command.target_disabled")); // 自动选择敌人开关提示
    }

    private void CyclePriority(TargetSelectorSettings settings, int delta)
    {
        var index = Array.IndexOf(Priorities, settings.Priority);
        var next = index < 0
            ? (delta >= 0 ? Priorities[0] : Priorities[^1])
            : Priorities[(index + delta + Priorities.Length) % Priorities.Length];
        SetTargetPriority(settings, next);
    }

    private void SetTargetPriority(TargetSelectorSettings settings, TargetSelectorPriority priority)
    {
        if (settings.Priority != priority)
        {
            settings.Priority = priority;
            _configuration.Save(_pluginInterface);
        }

        var priorityLabel = _localization.Translate(priority.ToLocalizationKey());
        HostChatFormatter.Print(
            _chatGui,
            _localization.Translate("command.target_priority", priorityLabel)); // 固定选敌优先级提示
    }

    private void PrintTargetUsage() =>
        HostChatFormatter.Print(_chatGui, _localization.Translate("command.target_usage")); // 目标选择器命令用法提示

    private static bool TryParsePriority(string token, out TargetSelectorPriority priority)
    {
        var normalized = token
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        switch (normalized)
        {
            case "nearest":
            case "near":
                priority = TargetSelectorPriority.Nearest;
                return true;
            case "highestmaxhp":
                priority = TargetSelectorPriority.HighestMaxHp;
                return true;
            case "lowestmaxhp":
                priority = TargetSelectorPriority.LowestMaxHp;
                return true;
            case "highestcurrenthp":
                priority = TargetSelectorPriority.HighestCurrentHp;
                return true;
            case "lowestcurrenthp":
                priority = TargetSelectorPriority.LowestCurrentHp;
                return true;
            default:
                priority = default;
                return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_registered)
        {
            _registered = false;
            try
            {
                _commandManager.RemoveHandler(MainCommand);
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Failed to remove command handler '{MainCommand}': {ex.Message}");
            }
        }
    }
}
