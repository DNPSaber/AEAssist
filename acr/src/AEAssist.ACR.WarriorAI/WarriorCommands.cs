using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>处理战士手动触发的技能与统一控制面减伤/防击退命名命令。</summary>
internal static class WarriorCommands
{
    public static readonly CommandSpec SpecShirkOtherTank = new(
        "Shirk 25% enmity to the highest-priority reachable co-tank in combat.",
        Category: "enmity",
        UsageExample: "context.InvokeCommand(\"ShirkOtherTank\");");

    public static readonly CommandSpec SpecMitPartyReprisal = AcrCommonCommands.MitigationSpec(
        "Request Reprisal party mitigation within the next oGCD weave window.",
        "mit.party.reprisal");

    public static readonly CommandSpec SpecMitPartyShakeItOff = AcrCommonCommands.MitigationSpec(
        "Request Shake It Off party barrier within the next oGCD weave window.",
        "mit.party.shake_it_off");

    public static readonly CommandSpec SpecMitSelfRampart = AcrCommonCommands.MitigationSpec(
        "Request Rampart personal mitigation within the next oGCD weave window.",
        "mit.self.rampart");

    public static readonly CommandSpec SpecMitSelfVengeance = AcrCommonCommands.MitigationSpec(
        "Request Vengeance or Damnation personal mitigation within the next oGCD weave window.",
        "mit.self.vengeance");

    public static readonly CommandSpec SpecMitSelfBloodwhetting = AcrCommonCommands.MitigationSpec(
        "Request Raw Intuition or Bloodwhetting personal mitigation within the next oGCD weave window.",
        "mit.self.bloodwhetting");

    public static readonly CommandSpec SpecMitSelfThrill = AcrCommonCommands.MitigationSpec(
        "Request Thrill of Battle personal HP boost and heal within the next oGCD weave window.",
        "mit.self.thrill");

    public static readonly CommandSpec SpecMitSelfHolmgang = AcrCommonCommands.MitigationSpec(
        "Request Holmgang invulnerability within the next oGCD weave window.",
        "mit.self.holmgang");

    public static readonly CommandSpec SpecMitAllyNascentFlash = AcrCommonCommands.AllyMitigationSpec(
        "Request Nascent Flash on the explicit friendly target, co-tank, or specified target mode.",
        "mit.ally.nascent_flash",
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
        AcrCommonCommands.ExecuteShirkCoTank(frame, Shirk, ShirkRange, JobId.Warrior);

    public static NamedCommandResult MitPartyReprisal(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Reprisal, JobId.Warrior);

    public static NamedCommandResult MitPartyShakeItOff(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Shake, JobId.Warrior);

    public static NamedCommandResult MitSelfRampart(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Rampart, JobId.Warrior);

    public static NamedCommandResult MitSelfVengeance(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Vengeance, JobId.Warrior);

    public static NamedCommandResult MitSelfBloodwhetting(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Intuition, JobId.Warrior);

    public static NamedCommandResult MitSelfThrill(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Thrill, JobId.Warrior);

    public static NamedCommandResult MitSelfHolmgang(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Holmgang, JobId.Warrior);

    public static NamedCommandResult MitAllyNascentFlash(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, NascentFlash, NascentFlashRange, JobId.Warrior, actionMinLevel: NascentFlashLevel, context: context, preferCoTankFallback: true);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, ArmsLength, JobId.Warrior);

    public static NamedCommandResult UtilInterrupt(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteInterrupt(frame, Interject, MeleeRange, JobId.Warrior);

    public static NamedCommandResult UtilProvoke(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteProvoke(frame, Provoke, ProvokeRange, JobId.Warrior);
}
