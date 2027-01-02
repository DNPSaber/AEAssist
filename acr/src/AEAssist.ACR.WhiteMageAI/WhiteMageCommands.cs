using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActions;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>白魔法师统一控制面减伤与防击退命名命令。</summary>
internal static class WhiteMageCommands
{
    public static readonly CommandSpec SpecTemperance = AcrCommonCommands.MitigationSpec(
        "Activate Temperance for 10% party damage reduction and 20% healing magic potency boost.",
        "mit.party.temperance");

    public static readonly CommandSpec SpecLiturgy = AcrCommonCommands.MitigationSpec(
        "Place Liturgy of the Bell at the player's current position, or detonate an active bell early.",
        "mit.party.liturgy");

    public static readonly CommandSpec SpecPlenary = AcrCommonCommands.MitigationSpec(
        "Activate Plenary Indulgence to grant Confession stacks for bonus AoE healing.",
        "mit.party.plenary");

    public static readonly CommandSpec SpecBenison = AcrCommonCommands.AllyMitigationSpec(
        "Apply Divine Benison shield to the explicit party target, boss target, or specified target mode.",
        "mit.ally.benison",
        tankDefaultCoTank: false);

    public static readonly CommandSpec SpecAquaveil = AcrCommonCommands.AllyMitigationSpec(
        "Apply Aquaveil 15% damage reduction to the explicit party target, boss target, or specified target mode.",
        "mit.ally.aquaveil",
        tankDefaultCoTank: false);

    public static readonly CommandSpec SpecAntiKb = AcrCommonCommands.UtilitySpec(
        "Activate Surecast for knockback immunity and uninterruptible casting.",
        "util.anti_kb");

    public static NamedCommandResult MitPartyTemperance(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Temperance, JobId.WhiteMage);

    public static NamedCommandResult MitPartyLiturgy(ICombatFrame frame, INamedCommandContext context)
    {
        if (!WhiteMagePolicy.TryLevel(frame, out _))
            return NamedCommandResult.Rejected;

        var state = FrameQuery.Action(frame, Bell.Key);
        if (WhiteMagePolicy.HasStatus(frame, frame.Player.ObjectId, BellStatus)
            && ActionReadyQuery.TryReadyResolved(state, Bell, frame.AoeDisabled, out var resolved)
            && resolved != Bell.CanonicalId)
        {
            return NamedCommandResult.Execute(IntentBuild.Ogcd(Bell.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        }

        if (!ActionReadyQuery.IsOffCooldownForCommand(frame, Bell)
            || state?.ResolvedId != Bell.CanonicalId
            || frame.Player.PositionYalms is not { } pos
            || !Geometry.IsFinite(pos))
        {
            return NamedCommandResult.Rejected;
        }

        return NamedCommandResult.Execute(IntentBuild.Ogcd(Bell.Key, target: ActionTarget.ForLocation(pos)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    public static NamedCommandResult MitPartyPlenary(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Plenary, JobId.WhiteMage);

    public static NamedCommandResult MitAllyBenison(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Benison, HealRange, JobId.WhiteMage, preferTankAndSelfFallback: true, context: context);

    public static NamedCommandResult MitAllyAquaveil(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Aquaveil, HealRange, JobId.WhiteMage, preferTankAndSelfFallback: true, context: context);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Surecast, JobId.WhiteMage);
}
