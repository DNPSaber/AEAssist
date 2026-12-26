using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>处理暗黑骑士手动触发的技能与统一控制面减伤/防击退命名命令。</summary>
internal static class DarkKnightCommands
{
    public static readonly CommandSpec SpecShirkOtherTank = new(
        "Shirk 25% of current enmity to the highest-priority reachable co-tank in combat.",
        Category: "enmity",
        UsageExample: "context.InvokeCommand(\"ShirkOtherTank\");");

    public static readonly CommandSpec SpecMitPartyReprisal = AcrCommonCommands.MitigationSpec(
        "Use Reprisal to reduce nearby enemies' damage dealt.",
        "mit.party.reprisal");

    public static readonly CommandSpec SpecMitPartyDarkMissionary = AcrCommonCommands.MitigationSpec(
        "Use Dark Missionary to mitigate party-wide physical and magic damage.",
        "mit.party.dark_missionary");

    public static readonly CommandSpec SpecMitSelfRampart = AcrCommonCommands.MitigationSpec(
        "Use Rampart to reduce personal damage taken.",
        "mit.self.rampart");

    public static readonly CommandSpec SpecMitSelfShadowWall = AcrCommonCommands.MitigationSpec(
        "Use Shadow Wall (or Shadowed Vigil) to reduce personal damage taken.",
        "mit.self.shadow_wall");

    public static readonly CommandSpec SpecMitSelfDarkMind = AcrCommonCommands.MitigationSpec(
        "Use Dark Mind to reduce personal physical and magic damage taken.",
        "mit.self.dark_mind");

    public static readonly CommandSpec SpecMitSelfOblation = AcrCommonCommands.MitigationSpec(
        "Use Oblation on self to reduce damage taken by 10%.",
        "mit.self.oblation");

    public static readonly CommandSpec SpecMitSelfBlackestNight = AcrCommonCommands.MitigationSpec(
        "Use The Blackest Night on self to grant a 25% max HP barrier.",
        "mit.self.blackest_night");

    public static readonly CommandSpec SpecMitSelfLivingDead = AcrCommonCommands.MitigationSpec(
        "Use Living Dead to survive fatal damage.",
        "mit.self.living_dead");

    public static readonly CommandSpec SpecMitAllyBlackestNight = AcrCommonCommands.AllyMitigationSpec(
        "Use The Blackest Night on the explicit friendly target, co-tank, or specified target mode.",
        "mit.ally.blackest_night",
        tankDefaultCoTank: true);

    public static readonly CommandSpec SpecMitAllyOblation = AcrCommonCommands.AllyMitigationSpec(
        "Use Oblation on the explicit friendly target, co-tank, or specified target mode.",
        "mit.ally.oblation",
        tankDefaultCoTank: true);

    public static readonly CommandSpec SpecUtilAntiKb = AcrCommonCommands.UtilitySpec(
        "Use Arm's Length to prevent most knockback and draw-in effects.",
        "util.anti_kb");

    public static readonly CommandSpec SpecUtilInterrupt = AcrCommonCommands.UtilitySpec(
        "Interrupt the current or nearest interruptible hostile cast with Interject within the next oGCD weave window.",
        "util.interrupt");

    public static readonly CommandSpec SpecUtilProvoke = AcrCommonCommands.UtilitySpec(
        "Provoke the current or nearest admitted hostile target within range within the next oGCD weave window.",
        "util.provoke");

    public static NamedCommandResult ShirkOtherTank(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteShirkCoTank(frame, Shirk, ShirkRange, JobId.DarkKnight);

    public static NamedCommandResult MitPartyReprisal(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Reprisal, JobId.DarkKnight);

    public static NamedCommandResult MitPartyDarkMissionary(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, DarkMissionary, JobId.DarkKnight);

    public static NamedCommandResult MitSelfRampart(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Rampart, JobId.DarkKnight);

    public static NamedCommandResult MitSelfShadowWall(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, ShadowWall, JobId.DarkKnight);

    public static NamedCommandResult MitSelfDarkMind(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, DarkMind, JobId.DarkKnight);

    public static NamedCommandResult MitSelfOblation(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Oblation, JobId.DarkKnight, targetPlayerObjectId: true);

    public static NamedCommandResult MitSelfBlackestNight(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, TheBlackestNight, JobId.DarkKnight, targetPlayerObjectId: true);

    public static NamedCommandResult MitSelfLivingDead(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, LivingDead, JobId.DarkKnight);

    public static NamedCommandResult MitAllyBlackestNight(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, TheBlackestNight, SupportRange, JobId.DarkKnight, actionMinLevel: TheBlackestNightLevel, context: context, preferCoTankFallback: true);

    public static NamedCommandResult MitAllyOblation(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Oblation, SupportRange, JobId.DarkKnight, actionMinLevel: OblationLevel, context: context, preferCoTankFallback: true);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, ArmsLength, JobId.DarkKnight);

    public static NamedCommandResult UtilInterrupt(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteInterrupt(frame, Interject, MeleeRange, JobId.DarkKnight);

    public static NamedCommandResult UtilProvoke(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteProvoke(frame, Provoke, ProvokeRange, JobId.DarkKnight, minLevel: ProvokeLevel);
}
