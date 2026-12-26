using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>处理骑士手动触发的技能与统一控制面减伤/防击退命名命令。</summary>
internal static class PaladinCommands
{
    public static readonly CommandSpec SpecShirkOtherTank = new(
        "Shirk 25% enmity to the highest-priority reachable co-tank in combat.",
        Category: "enmity",
        UsageExample: "context.InvokeCommand(\"ShirkOtherTank\");");

    public static readonly CommandSpec SpecMitPartyReprisal = AcrCommonCommands.MitigationSpec(
        "Request Reprisal party mitigation within the next oGCD weave window.",
        "mit.party.reprisal");

    public static readonly CommandSpec SpecMitPartyDivineVeil = AcrCommonCommands.MitigationSpec(
        "Request Divine Veil party barrier within the next oGCD weave window.",
        "mit.party.divine_veil");

    public static readonly CommandSpec SpecMitPartyPassageOfArms = AcrCommonCommands.MitigationSpec(
        "Request Passage of Arms party mitigation cone within the next oGCD weave window.",
        "mit.party.passage_of_arms");

    public static readonly CommandSpec SpecMitSelfRampart = AcrCommonCommands.MitigationSpec(
        "Request Rampart self mitigation within the next oGCD weave window.",
        "mit.self.rampart");

    public static readonly CommandSpec SpecMitSelfSentinel = AcrCommonCommands.MitigationSpec(
        "Request Sentinel or Guardian self mitigation within the next oGCD weave window.",
        "mit.self.sentinel");

    public static readonly CommandSpec SpecMitSelfSheltron = AcrCommonCommands.MitigationSpec(
        "Request Sheltron or Holy Sheltron self mitigation within the next oGCD weave window.",
        "mit.self.sheltron");

    public static readonly CommandSpec SpecMitSelfBulwark = AcrCommonCommands.MitigationSpec(
        "Request Bulwark guaranteed block self mitigation within the next oGCD weave window.",
        "mit.self.bulwark");

    public static readonly CommandSpec SpecMitSelfHallowedGround = AcrCommonCommands.MitigationSpec(
        "Request Hallowed Ground invulnerability within the next oGCD weave window.",
        "mit.self.hallowed_ground");

    public static readonly CommandSpec SpecMitAllyIntervention = AcrCommonCommands.AllyMitigationSpec(
        "Request Intervention on the explicit friendly target, co-tank, or specified target mode.",
        "mit.ally.intervention",
        tankDefaultCoTank: true);

    public static readonly CommandSpec SpecMitAllyCover = AcrCommonCommands.AllyMitigationSpec(
        "Request Cover on the explicit friendly target, co-tank, or specified target mode.",
        "mit.ally.cover",
        tankDefaultCoTank: true);

    public static readonly CommandSpec SpecUtilAntiKb = AcrCommonCommands.UtilitySpec(
        "Request Arm's Length knockback immunity within the next oGCD weave window.",
        "util.anti_kb");

    public static readonly CommandSpec SpecUtilInterrupt = AcrCommonCommands.UtilitySpec(
        "Interrupt the current or nearest interruptible hostile cast with Interject within the next oGCD weave window.",
        "util.interrupt");

    public static readonly CommandSpec SpecUtilProvoke = AcrCommonCommands.UtilitySpec(
        "Provoke the current or nearest admitted hostile target within range within the next oGCD weave window.",
        "util.provoke");

    public static NamedCommandResult ShirkOtherTank(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteShirkCoTank(frame, Shirk, ShirkRange, JobId.Paladin);

    public static NamedCommandResult MitPartyReprisal(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Reprisal, JobId.Paladin);

    public static NamedCommandResult MitPartyDivineVeil(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, DivineVeil, JobId.Paladin);

    public static NamedCommandResult MitPartyPassageOfArms(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, PassageOfArms, JobId.Paladin);

    public static NamedCommandResult MitSelfRampart(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Rampart, JobId.Paladin);

    public static NamedCommandResult MitSelfSentinel(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Sentinel, JobId.Paladin);

    public static NamedCommandResult MitSelfSheltron(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Sheltron, JobId.Paladin);

    public static NamedCommandResult MitSelfBulwark(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Bulwark, JobId.Paladin);

    public static NamedCommandResult MitSelfHallowedGround(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, HallowedGround, JobId.Paladin);

    public static NamedCommandResult MitAllyIntervention(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Intervention, InterventionRange, JobId.Paladin, actionMinLevel: InterventionLevel, context: context, preferCoTankFallback: true);

    public static NamedCommandResult MitAllyCover(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Cover, CoverRange, JobId.Paladin, actionMinLevel: CoverLevel, context: context, preferCoTankFallback: true);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, ArmsLength, JobId.Paladin);

    public static NamedCommandResult UtilInterrupt(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteInterrupt(frame, Interject, MeleeRange, JobId.Paladin);

    public static NamedCommandResult UtilProvoke(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteProvoke(frame, Provoke, ProvokeRange, JobId.Paladin, minLevel: ProvokeLevel);
}
