using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师统一控制面减伤、防击退与 12 条参数化炮台机动命名命令。</summary>
internal sealed class BlackMageCommands(BlackMageTracker tracker)
{
    public const string CommandMitPartyAddle = "mit.party.addle";
    public const string CommandMitSelfManaward = "mit.self.manaward";
    public const string CommandUtilAntiKb = "util.anti_kb";

    public const string CommandReserveInstants = "blm.reserve_instants";
    public const string CommandReleaseReserve = "blm.release_reserve";
    public const string CommandHoldLeyLines = "blm.hold_leylines";
    public const string CommandReleaseLeyLines = "blm.release_leylines";
    public const string CommandUseLeyLines = "blm.use_leylines";
    public const string CommandSetRetracePolicy = "blm.set_retrace_policy";
    public const string CommandUseRetrace = "blm.use_retrace";
    public const string CommandUseBtl = "blm.use_btl";
    public const string CommandSetAmPolicy = "blm.set_am_policy";
    public const string CommandSetTurretMode = "blm.set_turret_mode";
    public const string CommandSetAddRetargetMode = "blm.set_add_retarget_mode";
    public const string CommandRestoreDefaults = "blm.restore_defaults";

    public static readonly CommandSpec SpecMitPartyAddle = AcrCommonCommands.MitigationSpec(
        "Cast Addle on the current attack target to mitigate magic and physical damage.", CommandMitPartyAddle);

    public static readonly CommandSpec SpecMitSelfManaward = AcrCommonCommands.MitigationSpec(
        "Cast Manaward on self for a 30% max-HP damage barrier.", CommandMitSelfManaward);

    public static readonly CommandSpec SpecUtilAntiKb = AcrCommonCommands.UtilitySpec(
        "Cast Surecast to gain knockback immunity and uninterruptible casting.", CommandUtilAntiKb);

    public static readonly CommandSpec SpecReserveInstants = new(
        "Reserve instant-cast charges for upcoming movement or random mechanics.",
        Category: "movement",
        Parameters:
        [
            new CommandParameterSpec("min_charges", TimelineValueKind.Int64, Required: true,
                Description: "Minimum instant charges to reserve (0..5)."),
            new CommandParameterSpec("duration_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(15_000),
                Description: "Reservation TTL in milliseconds (1..60000)."),
            new CommandParameterSpec("prefer", TimelineValueKind.Utf8String, Required: false,
                DefaultValue: TimelineValue.FromUtf8String("any"),
                AllowedValues: ["any", "xenoglossy", "triple", "swift"],
                Description: "Preferred instant resource to preserve."),
            new CommandParameterSpec("allow_poly_overcap", TimelineValueKind.Bool, Required: false,
                DefaultValue: TimelineValue.FromBool(true),
                Description: "Allow spending one Polyglot when about to overcap during reservation."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.reserve_instants\", (\"min_charges\", TimelineValue.FromInt64(2)));");

    public static readonly CommandSpec SpecReleaseReserve = new(
        "Clear any active instant-cast reservation lease.",
        Category: "movement",
        UsageExample: "context.InvokeCommand(\"blm.release_reserve\");");

    public static readonly CommandSpec SpecHoldLeyLines = new(
        "Suppress automatic Ley Lines placement for the specified duration.",
        Category: "burst",
        Parameters:
        [
            new CommandParameterSpec("duration_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(20_000),
                Description: "Hold duration in milliseconds (1..90000)."),
            new CommandParameterSpec("reason", TimelineValueKind.Utf8String, Required: false,
                DefaultValue: TimelineValue.FromUtf8String("mechanic"),
                AllowedValues: ["movement", "downtime", "mechanic", "phase"],
                Description: "Diagnostic reason for holding Ley Lines."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.hold_leylines\", (\"duration_ms\", TimelineValue.FromInt64(18000)));");

    public static readonly CommandSpec SpecReleaseLeyLines = new(
        "Clear any active Ley Lines hold lease.",
        Category: "burst",
        UsageExample: "context.InvokeCommand(\"blm.release_leylines\");");

    public static readonly CommandSpec SpecUseLeyLines = new(
        "Request a one-shot Ley Lines cast within the given window.",
        Category: "burst",
        Parameters:
        [
            new CommandParameterSpec("window_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(3_000),
                Description: "Request window in milliseconds (1..10000)."),
            new CommandParameterSpec("force_over_hold", TimelineValueKind.Bool, Required: false,
                DefaultValue: TimelineValue.FromBool(false),
                Description: "Bypass an active blm.hold_leylines lease."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.use_leylines\", (\"window_ms\", TimelineValue.FromInt64(3000)));");

    public static readonly CommandSpec SpecSetRetracePolicy = new(
        "Configure Retrace behavior policy when displaced from Ley Lines.",
        Category: "leylines",
        Parameters:
        [
            new CommandParameterSpec("mode", TimelineValueKind.Utf8String, Required: true,
                AllowedValues: ["auto", "hold", "prefer_move", "disabled"],
                Description: "Retrace policy mode."),
            new CommandParameterSpec("min_remaining_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(5_000),
                Description: "Minimum remaining Ley Lines duration in milliseconds (0..20000)."),
            new CommandParameterSpec("duration_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(20_000),
                Description: "Policy lease duration in milliseconds (1..60000)."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.set_retrace_policy\", (\"mode\", TimelineValue.FromUtf8String(\"prefer_move\")));");

    public static readonly CommandSpec SpecUseRetrace = new(
        "Request a one-shot Retrace cast to relocate Ley Lines to the current safe position.",
        Category: "leylines",
        Parameters:
        [
            new CommandParameterSpec("window_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(3_000),
                Description: "Request window in milliseconds (1..8000)."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.use_retrace\");");

    public static readonly CommandSpec SpecUseBtl = new(
        "Request a one-shot Between the Lines cast when the Ley Lines center and path are safe.",
        Category: "leylines",
        Parameters:
        [
            new CommandParameterSpec("window_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(3_000),
                Description: "Request window in milliseconds (1..8000)."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.use_btl\");");

    public static readonly CommandSpec SpecSetAmPolicy = new(
        "Configure Aetherial Manipulation policy (never overrides safety, gaze, or NoMovement gates).",
        Category: "movement",
        Parameters:
        [
            new CommandParameterSpec("mode", TimelineValueKind.Utf8String, Required: true,
                AllowedValues: ["auto", "conservative", "aggressive", "disabled"],
                Description: "Aetherial Manipulation policy mode."),
            new CommandParameterSpec("min_distance_yalms", TimelineValueKind.FiniteDouble, Required: false,
                DefaultValue: TimelineValue.FromFiniteDouble(6.0),
                Description: "Minimum teleport distance gain in yalms (0..25)."),
            new CommandParameterSpec("duration_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(20_000),
                Description: "Policy lease duration in milliseconds (1..60000)."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.set_am_policy\", (\"mode\", TimelineValue.FromUtf8String(\"conservative\")));");

    public static readonly CommandSpec SpecSetTurretMode = new(
        "Set the turret risk profile (defaults to conservative).",
        Category: "turret",
        Parameters:
        [
            new CommandParameterSpec("mode", TimelineValueKind.Utf8String, Required: true,
                AllowedValues: ["normal", "conservative", "greedy", "mobile"],
                Description: "Turret risk profile mode."),
            new CommandParameterSpec("duration_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(30_000),
                Description: "Mode lease duration in milliseconds (1..120000)."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.set_turret_mode\", (\"mode\", TimelineValue.FromUtf8String(\"conservative\")));");

    public static readonly CommandSpec SpecSetAddRetargetMode = new(
        "Set the non-boss add retargeting policy for BlackMageTargeting.",
        Category: "targeting",
        Parameters:
        [
            new CommandParameterSpec("mode", TimelineValueKind.Utf8String, Required: true,
                AllowedValues: ["default", "lazy", "eager", "boss_only"],
                Description: "Add retargeting policy mode."),
            new CommandParameterSpec("duration_ms", TimelineValueKind.Int64, Required: false,
                DefaultValue: TimelineValue.FromInt64(30_000),
                Description: "Policy lease duration in milliseconds (1..120000)."),
        ],
        UsageExample: "context.InvokeCommand(\"blm.set_add_retarget_mode\", (\"mode\", TimelineValue.FromUtf8String(\"lazy\")));");

    public static readonly CommandSpec SpecRestoreDefaults = new(
        "Reset all blm.* script lease overrides back to defaults without resetting combat gauge tracking.",
        Category: "control",
        UsageExample: "context.InvokeCommand(\"blm.restore_defaults\");");

    public static NamedCommandResult MitPartyAddle(ICombatFrame frame, INamedCommandContext context) =>
        RoutineGuard.TryActiveLevel(frame, JobId.BlackMage, MinLevel, MaxLevel, out _)
            ? CasterMitigationQuery.TryExecuteAddleCommand(frame, in Addle, AttackRange)
            : NamedCommandResult.Rejected;

    public static NamedCommandResult MitSelfManaward(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Manaward, JobId.BlackMage, MinLevel, MaxLevel);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Surecast, JobId.BlackMage, MinLevel, MaxLevel);

    public NamedCommandResult ReserveInstants(ICombatFrame frame, INamedCommandContext context)
    {
        if (!TryReadRequiredInt64(context, "min_charges", 0, 5, out var minCharges))
            return NamedCommandResult.Rejected;
        if (!TryReadOptionalInt64(context, "duration_ms", 1, 60_000, 15_000, out var durationMs))
            return NamedCommandResult.Rejected;
        if (!TryReadOptionalBool(context, "allow_poly_overcap", true, out var allowPolyOvercap))
            return NamedCommandResult.Rejected;

        var prefer = BlmReservePrefer.Any;
        if (context.TryGetArgument("prefer", out var preferArg))
        {
            if (preferArg.Kind != TimelineValueKind.Utf8String || string.IsNullOrWhiteSpace(preferArg.Utf8String))
                return NamedCommandResult.Rejected;
            switch (preferArg.Utf8String)
            {
                case "any": prefer = BlmReservePrefer.Any; break;
                case "xenoglossy": prefer = BlmReservePrefer.Xenoglossy; break;
                case "triple": prefer = BlmReservePrefer.Triple; break;
                case "swift": prefer = BlmReservePrefer.Swift; break;
                default: return NamedCommandResult.Rejected;
            }
        }

        tracker.SetReserveInstants(frame.Header.SampledAtMs, (int)minCharges, durationMs, prefer, allowPolyOvercap);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult ReleaseReserve(ICombatFrame frame, INamedCommandContext context)
    {
        tracker.ReleaseReserve();
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult HoldLeyLines(ICombatFrame frame, INamedCommandContext context)
    {
        if (!TryReadOptionalInt64(context, "duration_ms", 1, 90_000, 20_000, out var durationMs))
            return NamedCommandResult.Rejected;

        if (context.TryGetArgument("reason", out var reasonArg))
        {
            if (reasonArg.Kind != TimelineValueKind.Utf8String || string.IsNullOrWhiteSpace(reasonArg.Utf8String))
                return NamedCommandResult.Rejected;
            switch (reasonArg.Utf8String)
            {
                case "movement":
                case "downtime":
                case "mechanic":
                case "phase":
                    break;
                default:
                    return NamedCommandResult.Rejected;
            }
        }

        tracker.HoldLeyLines(frame.Header.SampledAtMs, durationMs);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult ReleaseLeyLines(ICombatFrame frame, INamedCommandContext context)
    {
        tracker.ReleaseLeyLines();
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult UseLeyLines(ICombatFrame frame, INamedCommandContext context)
    {
        if (!TryReadOptionalInt64(context, "window_ms", 1, 10_000, 3_000, out var windowMs))
            return NamedCommandResult.Rejected;
        if (!TryReadOptionalBool(context, "force_over_hold", false, out var forceOverHold))
            return NamedCommandResult.Rejected;

        tracker.RequestLeyLines(frame.Header.SampledAtMs, windowMs, forceOverHold);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult SetRetracePolicy(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("mode", out var modeArg)
            || modeArg.Kind != TimelineValueKind.Utf8String
            || string.IsNullOrWhiteSpace(modeArg.Utf8String))
        {
            return NamedCommandResult.Rejected;
        }

        BlmRetraceMode mode;
        switch (modeArg.Utf8String)
        {
            case "auto": mode = BlmRetraceMode.Auto; break;
            case "hold": mode = BlmRetraceMode.Hold; break;
            case "prefer_move": mode = BlmRetraceMode.PreferMove; break;
            case "disabled": mode = BlmRetraceMode.Disabled; break;
            default: return NamedCommandResult.Rejected;
        }

        long minRemainingMs = -1;
        if (context.TryGetArgument("min_remaining_ms", out var remArg))
        {
            if (remArg.Kind != TimelineValueKind.Int64 || remArg.Int64 is < 0 or > 20_000)
                return NamedCommandResult.Rejected;
            minRemainingMs = remArg.Int64;
        }

        if (!TryReadOptionalInt64(context, "duration_ms", 1, 60_000, 20_000, out var durationMs))
            return NamedCommandResult.Rejected;

        tracker.SetRetracePolicy(frame.Header.SampledAtMs, mode, minRemainingMs, durationMs);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult UseRetrace(ICombatFrame frame, INamedCommandContext context)
    {
        if (!TryReadOptionalInt64(context, "window_ms", 1, 8_000, 3_000, out var windowMs))
            return NamedCommandResult.Rejected;

        tracker.RequestRetrace(frame.Header.SampledAtMs, windowMs);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult UseBtl(ICombatFrame frame, INamedCommandContext context)
    {
        if (!TryReadOptionalInt64(context, "window_ms", 1, 8_000, 3_000, out var windowMs))
            return NamedCommandResult.Rejected;

        tracker.RequestBtl(frame.Header.SampledAtMs, windowMs);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult SetAmPolicy(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("mode", out var modeArg)
            || modeArg.Kind != TimelineValueKind.Utf8String
            || string.IsNullOrWhiteSpace(modeArg.Utf8String))
        {
            return NamedCommandResult.Rejected;
        }

        BlmAmMode mode;
        switch (modeArg.Utf8String)
        {
            case "auto": mode = BlmAmMode.Auto; break;
            case "conservative": mode = BlmAmMode.Conservative; break;
            case "aggressive": mode = BlmAmMode.Aggressive; break;
            case "disabled": mode = BlmAmMode.Disabled; break;
            default: return NamedCommandResult.Rejected;
        }

        var minDistanceYalms = float.NaN;
        if (context.TryGetArgument("min_distance_yalms", out var distArg))
        {
            if (distArg.Kind != TimelineValueKind.FiniteDouble
                || !double.IsFinite(distArg.FiniteDouble)
                || distArg.FiniteDouble is < 0.0 or > 25.0)
            {
                return NamedCommandResult.Rejected;
            }
            minDistanceYalms = (float)distArg.FiniteDouble;
        }

        if (!TryReadOptionalInt64(context, "duration_ms", 1, 60_000, 20_000, out var durationMs))
            return NamedCommandResult.Rejected;

        tracker.SetAmPolicy(frame.Header.SampledAtMs, mode, minDistanceYalms, durationMs);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult SetTurretMode(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("mode", out var modeArg)
            || modeArg.Kind != TimelineValueKind.Utf8String
            || string.IsNullOrWhiteSpace(modeArg.Utf8String))
        {
            return NamedCommandResult.Rejected;
        }

        BlmTurretMode mode;
        switch (modeArg.Utf8String)
        {
            case "normal": mode = BlmTurretMode.Normal; break;
            case "conservative": mode = BlmTurretMode.Conservative; break;
            case "greedy": mode = BlmTurretMode.Greedy; break;
            case "mobile": mode = BlmTurretMode.Mobile; break;
            default: return NamedCommandResult.Rejected;
        }

        if (!TryReadOptionalInt64(context, "duration_ms", 1, 120_000, 30_000, out var durationMs))
            return NamedCommandResult.Rejected;

        tracker.SetTurretMode(frame.Header.SampledAtMs, mode, durationMs);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult SetAddRetargetMode(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("mode", out var modeArg)
            || modeArg.Kind != TimelineValueKind.Utf8String
            || string.IsNullOrWhiteSpace(modeArg.Utf8String))
        {
            return NamedCommandResult.Rejected;
        }

        BlmAddRetargetMode mode;
        switch (modeArg.Utf8String)
        {
            case "default": mode = BlmAddRetargetMode.Default; break;
            case "lazy": mode = BlmAddRetargetMode.Lazy; break;
            case "eager": mode = BlmAddRetargetMode.Eager; break;
            case "boss_only": mode = BlmAddRetargetMode.BossOnly; break;
            default: return NamedCommandResult.Rejected;
        }

        if (!TryReadOptionalInt64(context, "duration_ms", 1, 120_000, 30_000, out var durationMs))
            return NamedCommandResult.Rejected;

        tracker.SetAddRetargetMode(frame.Header.SampledAtMs, mode, durationMs);
        return NamedCommandResult.Completed;
    }

    public NamedCommandResult RestoreDefaults(ICombatFrame frame, INamedCommandContext context)
    {
        tracker.RestoreScriptDefaults();
        return NamedCommandResult.Completed;
    }

    private static bool TryReadRequiredInt64(
        INamedCommandContext context,
        string name,
        long min,
        long max,
        out long value)
    {
        if (context.TryGetArgument(name, out var arg)
            && arg.Kind == TimelineValueKind.Int64
            && arg.Int64 >= min
            && arg.Int64 <= max)
        {
            value = arg.Int64;
            return true;
        }

        value = 0;
        return false;
    }

    private static bool TryReadOptionalInt64(
        INamedCommandContext context,
        string name,
        long min,
        long max,
        long fallback,
        out long value)
    {
        if (!context.TryGetArgument(name, out var arg))
        {
            value = fallback;
            return true;
        }

        if (arg.Kind == TimelineValueKind.Int64 && arg.Int64 >= min && arg.Int64 <= max)
        {
            value = arg.Int64;
            return true;
        }

        value = 0;
        return false;
    }

    private static bool TryReadOptionalBool(
        INamedCommandContext context,
        string name,
        bool fallback,
        out bool value)
    {
        if (!context.TryGetArgument(name, out var arg))
        {
            value = fallback;
            return true;
        }

        if (arg.Kind == TimelineValueKind.Bool)
        {
            value = arg.Bool;
            return true;
        }

        value = false;
        return false;
    }
}
