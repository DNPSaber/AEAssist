using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者时间轴的伶俐管理、减伤与通用命令。</summary>
internal static class DancerCommands
{
    public const string SetSaberDanceThreshold = "dnc.set_saber_dance_threshold";
    public const string RestoreThreshold = "restore";

    public static readonly CommandSpec SpecSaberDanceThreshold = new(
        "Temporarily override the non-burst Saber Dance threshold for the current combat phase. Does not change saved settings.",
        Category: "gauge",
        Parameters:
        [
            new CommandParameterSpec("value", TimelineValueKind.Utf8String,
                AllowedValues: [.. DancerSettings.SaberDanceOptions.Select(static option => option.Key), RestoreThreshold],
                Description: "50 to 90 in steps of 5, auto for automatic pooling, or restore to use the player's current setting.")
        ],
        UsageExample: "context.InvokeCommand(\"dnc.set_saber_dance_threshold\", \"value\", TimelineValue.FromUtf8String(\"50\"));");

    public static readonly CommandSpec SpecShieldSamba = AcrCommonCommands.MitigationSpec(
        "Trigger Shield Samba party mitigation (15% damage reduction for 15s).", "mit.party.shield_samba");

    public static readonly CommandSpec SpecImprovisation = AcrCommonCommands.MitigationSpec(
        "Trigger Improvisation HoT channel, or Improvised Finish party barrier when already channeling.", "mit.party.improvisation");

    public static readonly CommandSpec SpecCuringWaltz = AcrCommonCommands.MitigationSpec(
        "Trigger Curing Waltz AoE heal around self and Dance Partner.", "mit.party.curing_waltz");

    public static readonly CommandSpec SpecArmsLength = AcrCommonCommands.UtilitySpec(
        "Request Arm's Length knockback immunity.", "util.anti_kb");

    public static readonly CommandSpec SpecInterrupt = AcrCommonCommands.UtilitySpec(
        "Interrupt the current or nearest interruptible hostile cast with Head Graze within 25 yalms.", "util.interrupt");

    public static NamedCommandResult MitPartyShieldSamba(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, ShieldSamba, JobId.Dancer, MinLevel, MaxLevel);

    public static NamedCommandResult MitPartyImprovisation(ICombatFrame frame, INamedCommandContext context)
    {
        if (!DancerPolicy.TryState(frame, out _, out var gauge))
            return NamedCommandResult.Rejected;

        if (DancerPolicy.HasStatus(frame, ImprovisationStatus))
        {
            if (ActionReadyQuery.IsOffCooldownForCommand(frame, ImprovisedFinish))
                return NamedCommandResult.Execute(IntentBuild.Ogcd(ImprovisedFinish.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
            if (FrameQuery.Action(frame, Improvisation.Key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: ImprovisedFinishId })
                return NamedCommandResult.Execute(IntentBuild.Ogcd(Improvisation.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
            return NamedCommandResult.Rejected;
        }

        if (gauge.IsDancing || !ActionReadyQuery.IsOffCooldownForCommand(frame, Improvisation))
            return NamedCommandResult.Rejected;

        return NamedCommandResult.Execute(IntentBuild.Ogcd(Improvisation.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    public static NamedCommandResult MitPartyCuringWaltz(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, CuringWaltz, JobId.Dancer, MinLevel, MaxLevel);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, ArmsLength, JobId.Dancer, MinLevel, MaxLevel);

    public static NamedCommandResult UtilInterrupt(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteInterrupt(frame, HeadGraze, AttackRange, JobId.Dancer, HeadGrazeLevel, MaxLevel);
}
