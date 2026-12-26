using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士统一控制面减伤与防击退命名命令。</summary>
internal static class MachinistCommands
{
    public static readonly CommandSpec SpecTactician = AcrCommonCommands.MitigationSpec(
        "Trigger Tactician party mitigation (15% damage reduction for 15s).", "mit.party.tactician");

    public static readonly CommandSpec SpecDismantle = AcrCommonCommands.MitigationSpec(
        "Apply Dismantle to the current hostile target (10% damage dealt reduction for 10s).", "mit.party.dismantle");

    public static readonly CommandSpec SpecAntiKb = AcrCommonCommands.UtilitySpec(
        "Trigger Arm's Length for knockback and draw-in immunity.", "util.anti_kb");

    public static readonly CommandSpec SpecUtilInterrupt = AcrCommonCommands.UtilitySpec(
        "Interrupt the current or nearest interruptible hostile cast with Head Graze within the next oGCD weave window.", "util.interrupt");

    public static NamedCommandResult MitPartyTactician(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(
            frame, MachinistActions.Tactician, JobId.Machinist, MachinistJobFacts.MinLevel, MachinistJobFacts.MaxLevel);

    public static NamedCommandResult MitPartyDismantle(ICombatFrame frame, INamedCommandContext context)
    {
        if (!MachinistPolicy.TryReadLevel(frame, out _)
            || !ActionReadyQuery.IsOffCooldownForCommand(frame, MachinistActions.Dismantle)
            || !TargetQuery.TryHostileTarget(frame, out var target, out var native, MachinistJobFacts.WeaponRangeYalms)
            || !TargetQuery.CanReach(frame, MachinistActions.Dismantle.Key, in target, MachinistJobFacts.WeaponRangeYalms)
            || !ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, MachinistActions.Dismantle.Key), native))
        {
            return NamedCommandResult.Rejected;
        }

        return NamedCommandResult.Execute(
            IntentBuild.Ogcd(MachinistActions.Dismantle.Key, target: ActionTarget.ForObjectId(target.ObjectId)).Intent);
    }

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(
            frame, MachinistActions.ArmsLength, JobId.Machinist, MachinistJobFacts.MinLevel, MachinistJobFacts.MaxLevel);

    public static NamedCommandResult UtilInterrupt(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteInterrupt(
            frame, MachinistActions.HeadGraze, MachinistJobFacts.WeaponRangeYalms,
            JobId.Machinist, MachinistJobFacts.MinLevel, MachinistJobFacts.MaxLevel);
}
