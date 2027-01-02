using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Reaper;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客统一控制面减伤、真北、防击退与显式位移命名命令。</summary>
internal static class ReaperCommands
{
    public const string CommandMitPartyFeint = "mit.party.feint";
    public const string CommandMitSelfArcaneCrest = "mit.self.arcane_crest";
    public const string CommandUtilTrueNorth = "util.true_north";
    public const string CommandUtilAntiKb = "util.anti_kb";
    public const string CommandUtilHellsIngress = "util.hells_ingress";
    public const string CommandUtilHellsEgress = "util.hells_egress";
    public const string CommandUtilRegress = "util.regress";

    public static readonly CommandSpec SpecMitPartyFeint = AcrCommonCommands.MitigationSpec(
        "Cast Feint on the current attack target to reduce physical and magical damage dealt.",
        CommandMitPartyFeint);

    public static readonly CommandSpec SpecMitSelfArcaneCrest = AcrCommonCommands.MitigationSpec(
        "Cast Arcane Crest for a 10% max-HP barrier (evolves to Crest of Time Returned at Lv84+).",
        CommandMitSelfArcaneCrest);

    public static readonly CommandSpec SpecUtilTrueNorth = AcrCommonCommands.UtilitySpec(
        "Cast True North to ignore positional requirements for 10s.",
        CommandUtilTrueNorth);

    public static readonly CommandSpec SpecUtilAntiKb = AcrCommonCommands.UtilitySpec(
        "Cast Arm's Length to gain knockback immunity.",
        CommandUtilAntiKb);

    public static readonly CommandSpec SpecUtilHellsIngress = AcrCommonCommands.UtilitySpec(
        "Dash 15 yalms forward with Hell's Ingress and grant Enhanced Harpe.",
        CommandUtilHellsIngress);

    public static readonly CommandSpec SpecUtilHellsEgress = AcrCommonCommands.UtilitySpec(
        "Dash 15 yalms backward with Hell's Egress and grant Enhanced Harpe.",
        CommandUtilHellsEgress);

    public static readonly CommandSpec SpecUtilRegress = AcrCommonCommands.UtilitySpec(
        "Teleport back to the active Hellsgate when Threshold is active.",
        CommandUtilRegress);

    public static NamedCommandResult MitPartyFeint(ICombatFrame frame, INamedCommandContext context)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Reaper, MinLevel, MaxLevel, out var level)
            || level < FeintLevel)
        {
            return NamedCommandResult.Rejected;
        }

        return MeleeMitigationQuery.TryExecuteFeintCommand(frame, in Feint, FeintRange);
    }

    public static NamedCommandResult MitSelfArcaneCrest(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, in ArcaneCrest, JobId.Reaper, ArcaneCrestLevel, MaxLevel);

    public static NamedCommandResult UtilTrueNorth(ICombatFrame frame, INamedCommandContext context)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Reaper, MinLevel, MaxLevel, out var level)
            || level < TrueNorthLevel)
        {
            return NamedCommandResult.Rejected;
        }

        return MeleeMitigationQuery.TryExecuteTrueNorth(frame, in TrueNorth, TrueNorthStatus);
    }

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, in ArmsLength, JobId.Reaper, ArmsLengthLevel, MaxLevel);

    public static NamedCommandResult UtilHellsIngress(ICombatFrame frame, INamedCommandContext context)
    {
        if (FrameQuery.Action(frame, HellsIngress.Key)?.ResolvedId != HellsIngressId)
            return NamedCommandResult.Rejected;

        return AcrCommonCommands.ExecuteSelfOgcd(frame, in HellsIngress, JobId.Reaper, HellsIngressLevel, MaxLevel);
    }

    public static NamedCommandResult UtilHellsEgress(ICombatFrame frame, INamedCommandContext context)
    {
        if (FrameQuery.Action(frame, HellsEgress.Key)?.ResolvedId != HellsEgressId)
            return NamedCommandResult.Rejected;

        return AcrCommonCommands.ExecuteSelfOgcd(frame, in HellsEgress, JobId.Reaper, HellsIngressLevel, MaxLevel);
    }

    public static NamedCommandResult UtilRegress(ICombatFrame frame, INamedCommandContext context)
    {
        if (!ReaperPolicy.HasStatus(frame, ThresholdStatus))
            return NamedCommandResult.Rejected;

        var direct = AcrCommonCommands.ExecuteSelfOgcd(frame, in Regress, JobId.Reaper, RegressLevel, MaxLevel);
        if (direct.Outcome == NamedCommandOutcome.Execute)
            return direct;

        if (!RoutineGuard.TryActiveLevel(frame, JobId.Reaper, RegressLevel, MaxLevel, out _))
            return NamedCommandResult.Rejected;

        // 真机客户端持有阈值时，客户端会将地狱入境/出境槽位替换为回归（RegressId）
        if (FrameQuery.Action(frame, HellsIngress.Key)?.ResolvedId == RegressId
            && ActionReadyQuery.IsOffCooldownForCommand(frame, HellsIngress))
        {
            return NamedCommandResult.Execute(IntentBuild.Ogcd(HellsIngress.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        }

        if (FrameQuery.Action(frame, HellsEgress.Key)?.ResolvedId == RegressId
            && ActionReadyQuery.IsOffCooldownForCommand(frame, HellsEgress))
        {
            return NamedCommandResult.Execute(IntentBuild.Ogcd(HellsEgress.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        }

        return NamedCommandResult.Rejected;
    }
}
