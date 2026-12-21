using System.Globalization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Windows;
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
        RuntimePathLayout? pathLayout = null)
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

        HostChatFormatter.Print(_chatGui, _localization.Translate("command.ae_usage")); // 命令行用法提示
    }

    private void HandleLogCommand(ReadOnlySpan<string> args)
    {
        int count;
        if (args.Length == 0)
        {
            count = DefaultPackLogCount;
        }
        else if (args.Length == 1
            && int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            && parsed >= MinPackLogCount
            && parsed <= MaxPackLogCount)
        {
            count = parsed;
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
            count);
        if (result.Ok)
        {
            HostChatFormatter.Print(
                _chatGui,
                _localization.Translate("command.log_pack_started", count)); // 已开始打包战斗日志提示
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
            _commandManager.RemoveHandler(MainCommand);
        }
    }
}
