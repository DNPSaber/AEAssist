using AEAssist.ACR.BardAI.Core;
using AEAssist.ACR.BardAI.Rules;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI;

/// <summary>诗人控制面与时间轴命名命令：参数化控制、宏命令与防御请求。</summary>
public sealed class BardAiCommands
{
    public const string CommandSuppressBurst = "bard.suppress_burst";
    public const string CommandSuppressDot = "bard.suppress_dot";
    public const string CommandCutSong = "bard.cut_song";
    public const string CommandSetSongMode = "bard.set_song_mode";
    public const string CommandSetSongDurations = "bard.set_song_durations";
    public const string CommandHoldAction = "bard.hold_action";
    public const string CommandUseBuff = "bard.use_buff";
    public const string CommandSetBurstMode = "bard.set_burst_mode";
    public const string CommandForceIronJaws = "bard.force_iron_jaws";
    public const string CommandDumpApex = "bard.dump_apex";
    public const string CommandPoolHeartbreak = "bard.pool_heartbreak";
    public const string CommandSetOpener = "bard.set_opener";
    public const string CommandSetDotMode = "bard.set_dot_mode";
    public const string CommandHoldApex = "bard.hold_apex";
    public const string CommandEmergencyCeasefire = "bard.emergency_ceasefire";
    public const string CommandRestoreDefaults = "bard.restore_defaults";
    public const string CommandPotion = "bard.potion";
    public const string CommandTroubadour = "mit.party.troubadour";
    public const string CommandNaturesMinne = "mit.party.natures_minne";
    public const string CommandWardensPaean = "util.cleanse.wardens_paean";
    public const string CommandArmsLength = "util.anti_kb";
    public const string CommandInterrupt = "util.interrupt";

    private const long PotionRequestWindowMs = 3_000;
    private const long SongCutRequestWindowMs = 3_000;
    private const long ForceIronJawsRequestWindowMs = 3_000;
    private const long ApexDumpRequestWindowMs = 5_000;
    private const long DefaultLockSeconds = 60;
    private const long DefaultApexDumpMinSoulVoice = 60;

    /// <summary>命令规格：<c>bard.cut_song</c>。</summary>
    public static readonly CommandSpec SpecCutSong = new(
        "Flush Pitch Perfect in Wanderer's Minuet if needed and cut to the specified or next song.",
        Category: "song",
        Parameters:
        [
            new CommandParameterSpec(
                "target",
                TimelineValueKind.Utf8String,
                Required: false,
                DefaultValue: TimelineValue.FromUtf8String("next"),
                AllowedValues: ["next", "wm", "mb", "ap"],
                Description: "Target song: next in cycle, wm (Wanderer's Minuet), mb (Mage's Ballad), or ap (Army's Paeon).")
        ],
        UsageExample: "context.InvokeCommand(\"bard.cut_song\", \"target\", TimelineValue.FromUtf8String(\"next\"));");

    /// <summary>命令规格：<c>bard.suppress_burst</c> / <c>SuppressBurst</c>。</summary>
    public static readonly CommandSpec SpecSuppressBurst = new(
        "Temporarily suppress burst cooldowns for the given seconds (defaults to lock_seconds setting).",
        Category: "burst",
        Parameters:
        [
            new CommandParameterSpec(
                "seconds",
                TimelineValueKind.Int64,
                Required: false,
                Description: "Suppression duration in seconds (> 0); defaults to lock_seconds setting.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.suppress_burst\", \"seconds\", TimelineValue.FromInt64(15));");

    /// <summary>命令规格：<c>bard.suppress_dot</c> / <c>SuppressDot</c>。</summary>
    public static readonly CommandSpec SpecSuppressDot = new(
        "Temporarily suppress DoT application and refresh for the given seconds (defaults to lock_seconds setting).",
        Category: "dot",
        Parameters:
        [
            new CommandParameterSpec(
                "seconds",
                TimelineValueKind.Int64,
                Required: false,
                Description: "Suppression duration in seconds (> 0); defaults to lock_seconds setting.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.suppress_dot\", \"seconds\", TimelineValue.FromInt64(15));");

    /// <summary>命令规格：<c>bard.set_dot_mode</c>。</summary>
    public static readonly CommandSpec SpecSetDotMode = new(
        "Set DoT maintenance mode: normal (primary + 2nd target), single (primary only), or off.",
        Category: "dot",
        Parameters:
        [
            new CommandParameterSpec(
                "mode",
                TimelineValueKind.Utf8String,
                Required: true,
                AllowedValues: ["normal", "single", "off"],
                Description: "DoT maintenance mode.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.set_dot_mode\", \"mode\", TimelineValue.FromUtf8String(\"single\"));");

    /// <summary>命令规格：<c>bard.hold_apex</c>。</summary>
    public static readonly CommandSpec SpecHoldApex = new(
        "Override whether Apex Arrow should be held instead of spent.",
        Category: "gauge",
        Parameters:
        [
            new CommandParameterSpec(
                "hold",
                TimelineValueKind.Bool,
                Required: true,
                Description: "True to hold Apex Arrow; false to allow normal spending.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.hold_apex\", \"hold\", TimelineValue.FromBool(true));");

    /// <summary>命令规格：<c>bard.emergency_ceasefire</c>。</summary>
    public static readonly CommandSpec SpecEmergencyCeasefire = new(
        "Composite macro: temporarily suppress both burst and DoT upkeep.",
        Category: "control",
        UsageExample: "context.InvokeCommand(\"bard.emergency_ceasefire\");");

    /// <summary>命令规格：<c>bard.restore_defaults</c>。</summary>
    public static readonly CommandSpec SpecRestoreDefaults = new(
        "Restore default DoT mode and clear temporary suppressions, overrides, and active bans.",
        Category: "control",
        UsageExample: "context.InvokeCommand(\"bard.restore_defaults\");");

    /// <summary>命令规格：<c>bard.potion</c>。</summary>
    public static readonly CommandSpec SpecPotion = new(
        "Request burst potion consumption within the next oGCD weave window.",
        Category: "burst",
        UsageExample: "context.InvokeCommand(\"bard.potion\");");

    /// <summary>命令规格：<c>mit.party.troubadour</c> / <c>Troubadour</c>。</summary>
    public static readonly CommandSpec SpecTroubadour = new(
        "Request Troubadour party mitigation within the next oGCD weave window.",
        Category: "mitigation",
        UsageExample: "context.InvokeCommand(\"mit.party.troubadour\");");

    /// <summary>命令规格：<c>mit.party.natures_minne</c> / <c>NaturesMinne</c>。</summary>
    public static readonly CommandSpec SpecNaturesMinne = new(
        "Request Nature's Minne healing boost within the next oGCD weave window.",
        Category: "mitigation",
        UsageExample: "context.InvokeCommand(\"mit.party.natures_minne\");");

    /// <summary>命令规格：<c>bard.set_song_mode</c>。</summary>
    public static readonly CommandSpec SpecSetSongMode = new(
        "Pause or resume automatic song starting/cutting while still honoring explicit bard.cut_song commands.",
        Category: "song",
        Parameters:
        [
            new CommandParameterSpec(
                "mode",
                TimelineValueKind.Utf8String,
                Required: true,
                AllowedValues: ["auto", "hold"],
                Description: "Automatic song mode: auto (normal) or hold (pause automatic song casts/cuts).")
        ],
        UsageExample: "context.InvokeCommand(\"bard.set_song_mode\", \"mode\", TimelineValue.FromUtf8String(\"hold\"));");

    /// <summary>命令规格：<c>bard.set_song_durations</c>。</summary>
    public static readonly CommandSpec SpecSetSongDurations = new(
        "Override per-song target durations in seconds (1..45) for Wanderer's Minuet, Mage's Ballad, and Army's Paeon.",
        Category: "song",
        Parameters:
        [
            new CommandParameterSpec(
                "wm_sec",
                TimelineValueKind.Int64,
                Required: true,
                Description: "Wanderer's Minuet duration in seconds (1..45)."),
            new CommandParameterSpec(
                "mb_sec",
                TimelineValueKind.Int64,
                Required: true,
                Description: "Mage's Ballad duration in seconds (1..45)."),
            new CommandParameterSpec(
                "ap_sec",
                TimelineValueKind.Int64,
                Required: true,
                Description: "Army's Paeon duration in seconds (1..45).")
        ],
        UsageExample: "context.InvokeCommand(\"bard.set_song_durations\", (\"wm_sec\", TimelineValue.FromInt64(43)), (\"mb_sec\", TimelineValue.FromInt64(39)), (\"ap_sec\", TimelineValue.FromInt64(45)));");

    /// <summary>命令规格：<c>bard.hold_action</c>。</summary>
    public static readonly CommandSpec SpecHoldAction = new(
        "Hold or release an individual Bard action in automatic priority rules (resets on combat exit or restore_defaults).",
        Category: "control",
        Parameters:
        [
            new CommandParameterSpec(
                "action",
                TimelineValueKind.Utf8String,
                Required: true,
                AllowedValues: ["raging-strikes", "battle-voice", "radiant-finale", "barrage", "empyreal-arrow", "sidewinder", "armys-paeon"],
                Description: "Action key to hold or release."),
            new CommandParameterSpec(
                "hold",
                TimelineValueKind.Bool,
                Required: true,
                Description: "True to hold the action in automatic rules; false to release it.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.hold_action\", (\"action\", TimelineValue.FromUtf8String(\"barrage\")), (\"hold\", TimelineValue.FromBool(true)));");

    /// <summary>命令规格：<c>bard.use_buff</c>。</summary>
    public static readonly CommandSpec SpecUseBuff = new(
        "Explicitly trigger Barrage or Radiant Finale (optionally allowing downtime pre-pop without a primary target).",
        Category: "burst",
        Parameters:
        [
            new CommandParameterSpec(
                "action",
                TimelineValueKind.Utf8String,
                Required: true,
                AllowedValues: ["barrage", "radiant-finale"],
                Description: "Buff action to execute: barrage or radiant-finale."),
            new CommandParameterSpec(
                "allow_downtime",
                TimelineValueKind.Bool,
                Required: false,
                DefaultValue: TimelineValue.FromBool(false),
                Description: "True to bypass primary target and downtime checks for downtime pre-pop.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.use_buff\", (\"action\", TimelineValue.FromUtf8String(\"barrage\")), (\"allow_downtime\", TimelineValue.FromBool(true)));");

    /// <summary>命令规格：<c>bard.set_burst_mode</c>。</summary>
    public static readonly CommandSpec SpecSetBurstMode = new(
        "Configure burst alignment/compression mode: standard, compress_1g, or strict_wm.",
        Category: "burst",
        Parameters:
        [
            new CommandParameterSpec(
                "mode",
                TimelineValueKind.Utf8String,
                Required: true,
                AllowedValues: ["standard", "compress_1g", "strict_wm"],
                Description: "Burst alignment mode.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.set_burst_mode\", \"mode\", TimelineValue.FromUtf8String(\"compress_1g\"));");

    /// <summary>命令规格：<c>bard.force_iron_jaws</c>。</summary>
    public static readonly CommandSpec SpecForceIronJaws = new(
        "Force an Iron Jaws refresh in the next GCD window when the primary target has both DoTs active.",
        Category: "dot",
        UsageExample: "context.InvokeCommand(\"bard.force_iron_jaws\");");

    /// <summary>命令规格：<c>bard.dump_apex</c>。</summary>
    public static readonly CommandSpec SpecDumpApex = new(
        "Request an immediate Apex Arrow dump as soon as Soul Voice reaches min_soul_voice (60..100, default 60).",
        Category: "gauge",
        Parameters:
        [
            new CommandParameterSpec(
                "min_soul_voice",
                TimelineValueKind.Int64,
                Required: false,
                DefaultValue: TimelineValue.FromInt64(DefaultApexDumpMinSoulVoice),
                Description: "Minimum Soul Voice required to dump Apex Arrow (60..100, default 60).")
        ],
        UsageExample: "context.InvokeCommand(\"bard.dump_apex\", \"min_soul_voice\", TimelineValue.FromInt64(60));");

    /// <summary>命令规格：<c>bard.pool_heartbreak</c>。</summary>
    public static readonly CommandSpec SpecPoolHeartbreak = new(
        "Override Heartbreak Shot / Rain of Death pooling (true = pool charges except overcap/end, false = dump immediately).",
        Category: "gauge",
        Parameters:
        [
            new CommandParameterSpec(
                "pool",
                TimelineValueKind.Bool,
                Required: true,
                Description: "True to pool charges; false to dump immediately.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.pool_heartbreak\", \"pool\", TimelineValue.FromBool(false));");

    /// <summary>命令规格：<c>bard.set_opener</c>。</summary>
    public static readonly CommandSpec SpecSetOpener = new(
        "Override opener party-buff landing preset for the current pull (1g100, 2g100, 3g100, or 4g100).",
        Category: "burst",
        Parameters:
        [
            new CommandParameterSpec(
                "preset",
                TimelineValueKind.Utf8String,
                Required: true,
                AllowedValues: ["1g100", "2g100", "3g100", "4g100"],
                Description: "Opener preset key.")
        ],
        UsageExample: "context.InvokeCommand(\"bard.set_opener\", \"preset\", TimelineValue.FromUtf8String(\"2g100\"));");

    /// <summary>命令规格：<c>util.cleanse.wardens_paean</c> / <c>WardensPaean</c>。</summary>
    public static readonly CommandSpec SpecWardensPaean = new(
        "Request The Warden's Paean cleanse/ward within the next oGCD weave window.",
        Category: "utility",
        Parameters:
        [
            new CommandParameterSpec(
                "target",
                TimelineValueKind.Utf8String,
                Required: false,
                DefaultValue: TimelineValue.FromUtf8String("auto"),
                AllowedValues: ["auto", "self", "target_of_target", "mt", "st", "slot"],
                Description: "Target mode: auto (dispellable ally or self), self, target_of_target, mt, st, or slot."),
            new CommandParameterSpec(
                "slot",
                TimelineValueKind.Int64,
                Required: false,
                Description: "1-based party slot (1..8) when target is slot.")
        ],
        UsageExample: "context.InvokeCommand(\"util.cleanse.wardens_paean\", \"target\", TimelineValue.FromUtf8String(\"target_of_target\"));");

    /// <summary>命令规格：<c>util.anti_kb</c> / <c>ArmsLength</c>。</summary>
    public static readonly CommandSpec SpecArmsLength = new(
        "Request Arm's Length knockback immunity within the next oGCD weave window.",
        Category: "utility",
        UsageExample: "context.InvokeCommand(\"util.anti_kb\");");

    /// <summary>命令规格：<c>util.interrupt</c> / <c>HeadGraze</c>。</summary>
    public static readonly CommandSpec SpecInterrupt = new(
        "Interrupt the current or nearest interruptible hostile cast with Head Graze within the next oGCD weave window.",
        Category: "utility",
        UsageExample: "context.InvokeCommand(\"util.interrupt\");");

    private readonly BardControl _control;
    private readonly ICombatRoutineHostAbilities? _host;
    private readonly AcrTimelineView? _timeline;
    private readonly BardRuntimeState? _runtime;

    /// <summary>构造命令处理器；<paramref name="host"/> 为 null 时跳过聊天/日志输出。</summary>
    public BardAiCommands(
        BardControl control,
        ICombatRoutineHostAbilities? host,
        AcrTimelineView? timeline = null,
        BardRuntimeState? runtime = null)
    {
        _control = control;
        _host = host;
        _timeline = timeline;
        _runtime = runtime;
    }

    /// <summary>热键/时间轴命令：临时抑制爆发（支持可选参数 <c>seconds</c>，缺省取设置时长）。</summary>
    public NamedCommandResult SuppressBurst(ICombatFrame frame, INamedCommandContext context)
    {
        if (frame.Header.RuntimeSessionId == 0)
            return NamedCommandResult.Rejected;

        if (!TryReadSecondsOrLockSetting(context, out var seconds))
            return NamedCommandResult.Rejected;

        _control.SuppressBurst(seconds * 1_000, frame.Header.SampledAtMs);
        _host?.Chat.Print($"ai.bard: burst suppressed for {seconds}s");
        return NamedCommandResult.SuppressBurstFor(seconds * 1_000);
    }

    /// <summary>热键/时间轴命令：临时抑制 DoT 维持（支持可选参数 <c>seconds</c>，缺省取设置时长）。</summary>
    public NamedCommandResult SuppressDot(ICombatFrame frame, INamedCommandContext context)
    {
        if (!TryReadSecondsOrLockSetting(context, out var seconds))
            return NamedCommandResult.Rejected;

        _control.SuppressDot(seconds * 1_000, frame.Header.SampledAtMs);
        _host?.Chat.Print($"ai.bard: dots suppressed for {seconds}s");
        _host?.Log.Info($"manual suppression: dots {seconds}s");
        return NamedCommandResult.Completed;
    }

    /// <summary>热键/时间轴命令：在放浪神中按需先泄完美音调，再切至指定或下一首战歌。</summary>
    public NamedCommandResult CutSong(ICombatFrame frame, INamedCommandContext context)
    {
        var targetName = "next";
        if (context.TryGetArgument("target", out var targetArg))
        {
            if (targetArg.Kind != TimelineValueKind.Utf8String || string.IsNullOrWhiteSpace(targetArg.Utf8String))
                return NamedCommandResult.Rejected;
            targetName = targetArg.Utf8String;
        }

        BardSong targetSong;
        switch (targetName)
        {
            case "next":
                targetSong = BardSong.None;
                break;
            case "wm":
                targetSong = BardSong.WanderersMinuet;
                break;
            case "mb":
                targetSong = BardSong.MagesBallad;
                break;
            case "ap":
                targetSong = BardSong.ArmysPaeon;
                break;
            default:
                return NamedCommandResult.Rejected;
        }

        var currentSong = frame.JobGauge?.Bard?.ActiveSong ?? BardSong.None;
        _control.RequestSongCut(targetSong, currentSong, SongCutRequestWindowMs, frame.Header.SampledAtMs);
        _host?.Log.Info($"song cut requested: target={targetName}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：设置 DoT 维护模式（<c>normal</c> / <c>single</c> / <c>off</c>）。</summary>
    public NamedCommandResult SetDotMode(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("mode", out var modeArg)
            || modeArg.Kind != TimelineValueKind.Utf8String
            || string.IsNullOrWhiteSpace(modeArg.Utf8String))
        {
            return NamedCommandResult.Rejected;
        }

        BardDotMode mode;
        switch (modeArg.Utf8String)
        {
            case "normal":
                mode = BardDotMode.Normal;
                break;
            case "single":
                mode = BardDotMode.Single;
                break;
            case "off":
                mode = BardDotMode.Off;
                break;
            default:
                return NamedCommandResult.Rejected;
        }

        _control.SetDotMode(mode);
        _host?.Log.Info($"dot mode set: {modeArg.Utf8String}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：覆盖留绝峰开关（参数 <c>hold: bool</c>）。</summary>
    public NamedCommandResult HoldApex(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("hold", out var holdArg) || holdArg.Kind != TimelineValueKind.Bool)
            return NamedCommandResult.Rejected;

        _control.SetHoldApexOverride(holdArg.Bool);
        _host?.Log.Info($"hold apex override: {holdArg.Bool}");
        return NamedCommandResult.Completed;
    }

    /// <summary>宏命令：紧急停火（一键同时抑制爆发与 DoT 维持）。</summary>
    public NamedCommandResult EmergencyCeasefire(ICombatFrame frame, INamedCommandContext context)
    {
        if (!TryReadSecondsOrLockSetting(context, out var seconds))
            return NamedCommandResult.Rejected;

        var durationMs = seconds * 1_000;
        _control.SuppressBurst(durationMs, frame.Header.SampledAtMs);
        _control.SuppressDot(durationMs, frame.Header.SampledAtMs);
        _host?.Chat.Print($"ai.bard: emergency ceasefire for {seconds}s");
        _host?.Log.Info($"emergency ceasefire: {seconds}s");

        return frame.Header.RuntimeSessionId != 0
            ? NamedCommandResult.SuppressBurstFor(durationMs)
            : NamedCommandResult.Completed;
    }

    /// <summary>宏命令：恢复默认控制（恢复 DoT 模式并清空限时抑制、覆盖与禁用）。</summary>
    public NamedCommandResult RestoreDefaults(ICombatFrame frame, INamedCommandContext context)
    {
        _control.RestoreDefaults();
        _host?.Chat.Print("ai.bard: defaults restored");
        _host?.Log.Info("defaults restored via command");
        return NamedCommandResult.Completed;
    }

    /// <summary>热键/时间轴命令：请求在下一可用能力技窗口喝爆发药。</summary>
    public NamedCommandResult Potion(ICombatFrame frame, INamedCommandContext context)
    {
        _control.RequestPotion(PotionRequestWindowMs, frame.Header.SampledAtMs);
        _host?.Log.Info("manual potion requested");
        return NamedCommandResult.Completed;
    }

    /// <summary>宿主自动减伤回调转发至防御规则层。</summary>
    internal static MitigationAction? SelectMitigation(
        ICombatFrame frame,
        ICallbackContext context,
        MitigationRequest request) =>
        BardDefensiveRules.SelectMitigation(frame, context, request);

    /// <summary>时间轴/热键命令：立即请求执行行吟。</summary>
    public NamedCommandResult Troubadour(ICombatFrame frame, INamedCommandContext context) =>
        ExecuteDefensive(frame, BardAction.Troubadour, ActionTarget.Self);

    /// <summary>时间轴/热键命令：立即请求执行大地神的抒情恋歌。</summary>
    public NamedCommandResult NaturesMinne(ICombatFrame frame, INamedCommandContext context) =>
        ExecuteDefensive(frame, BardAction.NaturesMinne, ActionTarget.Self);

    /// <summary>时间轴命令：暂停或恢复战歌自动开唱与切歌（显式 <c>bard.cut_song</c> 仍生效）。</summary>
    public NamedCommandResult SetSongMode(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("mode", out var modeArg)
            || modeArg.Kind != TimelineValueKind.Utf8String
            || string.IsNullOrWhiteSpace(modeArg.Utf8String))
        {
            return NamedCommandResult.Rejected;
        }

        BardSongMode mode;
        switch (modeArg.Utf8String)
        {
            case "auto":
                mode = BardSongMode.Auto;
                break;
            case "hold":
                mode = BardSongMode.Hold;
                break;
            default:
                return NamedCommandResult.Rejected;
        }

        _control.SetSongMode(mode);
        _host?.Log.Info($"song mode set: {modeArg.Utf8String}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：覆写三首战歌持续秒数（1..45，脱战或恢复默认时重置）。</summary>
    public NamedCommandResult SetSongDurations(ICombatFrame frame, INamedCommandContext context)
    {
        if (!TryReadBoundedInt64(context, "wm_sec", 1, 45, out var wmSec)
            || !TryReadBoundedInt64(context, "mb_sec", 1, 45, out var mbSec)
            || !TryReadBoundedInt64(context, "ap_sec", 1, 45, out var apSec))
        {
            return NamedCommandResult.Rejected;
        }

        _control.SetSongDurations(wmSec * 1_000, mbSec * 1_000, apSec * 1_000);
        _host?.Log.Info($"song durations set: {wmSec}/{mbSec}/{apSec}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：在自动规则中单独暂缓或放行指定技能。</summary>
    public NamedCommandResult HoldAction(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("action", out var actionArg)
            || actionArg.Kind != TimelineValueKind.Utf8String
            || !context.TryGetArgument("hold", out var holdArg)
            || holdArg.Kind != TimelineValueKind.Bool)
        {
            return NamedCommandResult.Rejected;
        }

        if (!TryParseHoldableAction(actionArg.Utf8String, out var action))
            return NamedCommandResult.Rejected;

        _control.SetActionHold(action, holdArg.Bool);
        _host?.Log.Info($"action hold set: {actionArg.Utf8String}={holdArg.Bool}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：显式释放纷乱箭或光明神的最终乐章（<c>allow_downtime=true</c> 时允许上天无目标预开）。</summary>
    public NamedCommandResult UseBuff(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("action", out var actionArg)
            || actionArg.Kind != TimelineValueKind.Utf8String)
        {
            return NamedCommandResult.Rejected;
        }

        BardAction action;
        switch (actionArg.Utf8String)
        {
            case "barrage":
                action = BardAction.Barrage;
                break;
            case "radiant-finale":
                action = BardAction.RadiantFinale;
                break;
            default:
                return NamedCommandResult.Rejected;
        }

        var allowDowntime = false;
        if (context.TryGetArgument("allow_downtime", out var downtimeArg))
        {
            if (downtimeArg.Kind != TimelineValueKind.Bool)
                return NamedCommandResult.Rejected;
            allowDowntime = downtimeArg.Bool;
        }

        if (!RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out _))
            return NamedCommandResult.Rejected;

        if (action == BardAction.RadiantFinale && (frame.JobGauge?.Bard?.CodaCount() ?? 0) < 1)
            return NamedCommandResult.Rejected;

        ref readonly var entry = ref BardActions.EntryOf(action);
        if (!ActionReadyQuery.IsOffCooldownForCommand(frame, entry))
            return NamedCommandResult.Rejected;

        if (!allowDowntime)
        {
            if (!TargetQuery.TryAttackTarget(frame, out _, out _, BardTargetAnalyzer.WeaponRangeYalms))
                return NamedCommandResult.Rejected;

            if (_timeline is not null && _runtime is not null
                && _timeline.IsGlobalDowntimeAt(_runtime.GetTimelineNowMs(frame), hasAttackableTarget: true))
            {
                return NamedCommandResult.Rejected;
            }
        }

        _host?.Log.Info($"buff command: {entry.Key.Value} (allowDowntime={allowDowntime})");
        return NamedCommandResult.Execute(IntentBuild.Ogcd(entry.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    /// <summary>时间轴命令：设置爆发对齐/压缩模式（<c>standard</c> / <c>compress_1g</c> / <c>strict_wm</c>）。</summary>
    public NamedCommandResult SetBurstMode(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("mode", out var modeArg)
            || modeArg.Kind != TimelineValueKind.Utf8String
            || string.IsNullOrWhiteSpace(modeArg.Utf8String))
        {
            return NamedCommandResult.Rejected;
        }

        BardBurstMode mode;
        switch (modeArg.Utf8String)
        {
            case "standard":
                mode = BardBurstMode.Standard;
                break;
            case "compress_1g":
                mode = BardBurstMode.Compress1G;
                break;
            case "strict_wm":
                mode = BardBurstMode.StrictWm;
                break;
            default:
                return NamedCommandResult.Rejected;
        }

        _control.SetBurstMode(mode);
        _host?.Log.Info($"burst mode set: {modeArg.Utf8String}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：请求在下一可用 GCD 窗口强制刷新伶牙俐齿。</summary>
    public NamedCommandResult ForceIronJaws(ICombatFrame frame, INamedCommandContext context)
    {
        _control.RequestForceIronJaws(ForceIronJawsRequestWindowMs, frame.Header.SampledAtMs);
        _host?.Log.Info("force iron jaws requested");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：请求在灵魂之声达到阈值（60..100，默认 60）时立即泻出绝峰箭。</summary>
    public NamedCommandResult DumpApex(ICombatFrame frame, INamedCommandContext context)
    {
        var minSoulVoice = DefaultApexDumpMinSoulVoice;
        if (context.TryGetArgument("min_soul_voice", out _))
        {
            if (!TryReadBoundedInt64(context, "min_soul_voice", 60, 100, out minSoulVoice))
                return NamedCommandResult.Rejected;
        }

        _control.RequestApexDump((byte)minSoulVoice, ApexDumpRequestWindowMs, frame.Header.SampledAtMs);
        _host?.Log.Info($"dump apex requested: minSv={minSoulVoice}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：覆盖碎心箭/死亡箭雨攒层或立即倾泻策略。</summary>
    public NamedCommandResult PoolHeartbreak(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("pool", out var poolArg) || poolArg.Kind != TimelineValueKind.Bool)
            return NamedCommandResult.Rejected;

        _control.SetPoolHeartbreakOverride(poolArg.Bool);
        _host?.Log.Info($"pool heartbreak override: {poolArg.Bool}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴命令：覆盖当前拉怪起手序列预设（<c>1g100</c> / <c>2g100</c> / <c>3g100</c> / <c>4g100</c>）。</summary>
    public NamedCommandResult SetOpener(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("preset", out var presetArg)
            || presetArg.Kind != TimelineValueKind.Utf8String
            || string.IsNullOrWhiteSpace(presetArg.Utf8String))
        {
            return NamedCommandResult.Rejected;
        }

        byte burstStartGcd;
        switch (presetArg.Utf8String)
        {
            case "1g100":
                burstStartGcd = 1;
                break;
            case "2g100":
                burstStartGcd = 2;
                break;
            case "3g100":
                burstStartGcd = 3;
                break;
            case "4g100":
                burstStartGcd = 4;
                break;
            default:
                return NamedCommandResult.Rejected;
        }

        _control.SetOpenerOverride(burstStartGcd);
        _host?.Log.Info($"opener override set: {presetArg.Utf8String}");
        return NamedCommandResult.Completed;
    }

    /// <summary>时间轴/热键命令：立即请求执行光阴神的礼赞凯歌（支持可选参数 <c>target</c> 与 <c>slot</c>，默认 auto）。</summary>
    public NamedCommandResult WardensPaean(ICombatFrame frame, INamedCommandContext context)
    {
        var targetMode = "auto";
        if (context.TryGetArgument("target", out var targetArg))
        {
            if (targetArg.Kind != TimelineValueKind.Utf8String || string.IsNullOrWhiteSpace(targetArg.Utf8String))
                return NamedCommandResult.Rejected;
            targetMode = targetArg.Utf8String;
        }

        int? slot = null;
        if (context.TryGetArgument("slot", out _))
        {
            if (!TryReadBoundedInt64(context, "slot", 1, 8, out var slotVal))
                return NamedCommandResult.Rejected;
            slot = (int)slotVal;
        }

        if (!BardDefensiveRules.TrySelectWardensPaeanTarget(frame, targetMode, slot, out var target))
            return NamedCommandResult.Rejected;

        return ExecuteDefensive(frame, BardAction.WardensPaean, target);
    }

    /// <summary>时间轴/热键命令：立即请求执行亲疏自行。</summary>
    public NamedCommandResult ArmsLength(ICombatFrame frame, INamedCommandContext context) =>
        ExecuteDefensive(frame, BardAction.ArmsLength, ActionTarget.Self);

    /// <summary>时间轴/热键命令：立即打断当前或最近的可打断敌对读条（伤头）。</summary>
    public NamedCommandResult Interrupt(ICombatFrame frame, INamedCommandContext context)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out _)
            || InterruptQuery.TryInterrupt(
                frame,
                BardActions.EntryOf(BardAction.HeadGraze),
                BardTargetAnalyzer.WeaponRangeYalms) is not { Outcome: ResolverOutcome.Execute } interrupt)
        {
            return NamedCommandResult.Rejected;
        }

        _host?.Log.Info($"interrupt command: {interrupt.Intent.ActionKey.Value}");
        return NamedCommandResult.Execute(interrupt.Intent);
    }

    private NamedCommandResult ExecuteDefensive(ICombatFrame frame, BardAction action, ActionTarget target)
    {
        ref readonly var entry = ref BardActions.EntryOf(action);
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out _)
            || !ActionReadyQuery.IsOffCooldownForCommand(frame, entry))
        {
            return NamedCommandResult.Rejected;
        }

        _host?.Log.Info($"defensive command: {entry.Key.Value}");
        return NamedCommandResult.Execute(IntentBuild.Ogcd(entry.Key, target: target).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    private static bool TryParseHoldableAction(string? key, out BardAction action)
    {
        switch (key)
        {
            case "raging-strikes":
                action = BardAction.RagingStrikes;
                return true;
            case "battle-voice":
                action = BardAction.BattleVoice;
                return true;
            case "radiant-finale":
                action = BardAction.RadiantFinale;
                return true;
            case "barrage":
                action = BardAction.Barrage;
                return true;
            case "empyreal-arrow":
                action = BardAction.EmpyrealArrow;
                return true;
            case "sidewinder":
                action = BardAction.Sidewinder;
                return true;
            case "armys-paeon":
                action = BardAction.ArmysPaeon;
                return true;
            default:
                action = default;
                return false;
        }
    }

    private static bool TryReadBoundedInt64(
        INamedCommandContext context,
        string name,
        long min,
        long max,
        out long value)
    {
        if (context.TryGetArgument(name, out var arg) && arg.TryAsInt64(out var parsed) && parsed >= min && parsed <= max)
        {
            value = parsed;
            return true;
        }

        value = 0;
        return false;
    }

    private static bool TryReadSecondsOrLockSetting(INamedCommandContext context, out long seconds)
    {
        if (context.TryGetArgument("seconds", out var secArg))
        {
            if (secArg.TryAsInt64(out var intSec))
            {
                seconds = intSec;
                return seconds > 0;
            }

            if (secArg.Kind == TimelineValueKind.FiniteDouble && double.IsFinite(secArg.FiniteDouble))
            {
                seconds = (long)Math.Round(secArg.FiniteDouble);
                return seconds > 0;
            }

            seconds = 0;
            return false;
        }

        if (context.TryGetSetting(BardAiSettings.LockSeconds, out var setting)
            && setting.Kind == SettingValueKind.FiniteDouble
            && double.IsFinite(setting.Number))
        {
            seconds = Math.Max(1L, (long)Math.Round(setting.Number));
            return true;
        }

        seconds = DefaultLockSeconds;
        return true;
    }
}
