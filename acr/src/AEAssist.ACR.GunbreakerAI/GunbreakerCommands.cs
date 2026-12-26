using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>处理绝枪战士手动触发技能与统一控制面减伤/防击退命名命令。</summary>
internal static class GunbreakerCommands
{
    public static readonly CommandSpec SpecShirkOtherTank = new(
        "Shirk 25% enmity to the highest-priority reachable co-tank while in combat.",
        Category: "enmity",
        UsageExample: "context.InvokeCommand(\"ShirkOtherTank\");");

    public static readonly CommandSpec SpecMitPartyReprisal = AcrCommonCommands.MitigationSpec(
        "Use Reprisal party damage reduction on nearby enemies.",
        "mit.party.reprisal");

    public static readonly CommandSpec SpecMitPartyHeartOfLight = AcrCommonCommands.MitigationSpec(
        "Use Heart of Light party mitigation.",
        "mit.party.heart_of_light");

    public static readonly CommandSpec SpecMitSelfRampart = AcrCommonCommands.MitigationSpec(
        "Use Rampart personal mitigation.",
        "mit.self.rampart");

    public static readonly CommandSpec SpecMitSelfNebula = AcrCommonCommands.MitigationSpec(
        "Use Nebula or Great Nebula personal mitigation.",
        "mit.self.nebula");

    public static readonly CommandSpec SpecMitSelfCamouflage = AcrCommonCommands.MitigationSpec(
        "Use Camouflage personal mitigation.",
        "mit.self.camouflage");

    public static readonly CommandSpec SpecMitSelfHeartOfCorundum = AcrCommonCommands.MitigationSpec(
        "Use Heart of Stone or Heart of Corundum on self.",
        "mit.self.heart_of_corundum");

    public static readonly CommandSpec SpecMitSelfAurora = AcrCommonCommands.MitigationSpec(
        "Use Aurora regeneration on self.",
        "mit.self.aurora");

    public static readonly CommandSpec SpecMitSelfSuperbolide = AcrCommonCommands.MitigationSpec(
        "Use Superbolide invulnerability on self.",
        "mit.self.superbolide");

    public static readonly CommandSpec SpecMitAllyHeartOfCorundum = AcrCommonCommands.AllyMitigationSpec(
        "Use Heart of Stone or Heart of Corundum on the explicit friendly target, co-tank, or specified target mode.",
        "mit.ally.heart_of_corundum",
        tankDefaultCoTank: true);

    public static readonly CommandSpec SpecMitAllyAurora = AcrCommonCommands.AllyMitigationSpec(
        "Use Aurora regeneration on the explicit friendly target, co-tank, or specified target mode.",
        "mit.ally.aurora",
        tankDefaultCoTank: true);

    public static readonly CommandSpec SpecUtilAntiKb = AcrCommonCommands.UtilitySpec(
        "Use Arm's Length knockback immunity.",
        "util.anti_kb");

    public static readonly CommandSpec SpecUtilInterrupt = AcrCommonCommands.UtilitySpec(
        "Interrupt the current or nearest interruptible hostile cast with Interject within the next oGCD weave window.",
        "util.interrupt");

    public static readonly CommandSpec SpecUtilProvoke = AcrCommonCommands.UtilitySpec(
        "Provoke the current or nearest admitted hostile target within range within the next oGCD weave window.",
        "util.provoke");

    public static NamedCommandResult ShirkOtherTank(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteShirkCoTank(frame, Shirk, ShirkRange, JobId.Gunbreaker);

    public static NamedCommandResult MitPartyReprisal(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Reprisal, JobId.Gunbreaker);

    public static NamedCommandResult MitPartyHeartOfLight(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, HeartOfLight, JobId.Gunbreaker);

    public static NamedCommandResult MitSelfRampart(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Rampart, JobId.Gunbreaker);

    public static NamedCommandResult MitSelfNebula(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Nebula, JobId.Gunbreaker);

    public static NamedCommandResult MitSelfCamouflage(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Camouflage, JobId.Gunbreaker);

    public static NamedCommandResult MitSelfHeartOfCorundum(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, HeartOfStone, JobId.Gunbreaker);

    public static NamedCommandResult MitSelfAurora(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Aurora, JobId.Gunbreaker);

    public static NamedCommandResult MitSelfSuperbolide(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Superbolide, JobId.Gunbreaker);

    public static NamedCommandResult MitAllyHeartOfCorundum(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, HeartOfStone, FriendlyRange, JobId.Gunbreaker, actionMinLevel: HeartOfStoneLevel, context: context, preferCoTankFallback: true);

    public static NamedCommandResult MitAllyAurora(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Aurora, FriendlyRange, JobId.Gunbreaker, actionMinLevel: AuroraLevel, context: context, preferCoTankFallback: true);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, ArmsLength, JobId.Gunbreaker);

    public static NamedCommandResult UtilInterrupt(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteInterrupt(frame, Interject, MeleeRange, JobId.Gunbreaker);

    public static NamedCommandResult UtilProvoke(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteProvoke(frame, Provoke, ProvokeRange, JobId.Gunbreaker, minLevel: ProvokeLevel);
}
