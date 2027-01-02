using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者统一控制面与时间轴命名命令（附带 <see cref="CommandSpec"/> 声明）。</summary>
internal static class ScholarCommands
{
    public static readonly CommandSpec SpecSacredSoil = AcrCommonCommands.MitigationSpec(
        "Place Sacred Soil at the player's current position for 10% party damage reduction and HoT.",
        "mit.party.sacred_soil");

    public static readonly CommandSpec SpecExpedient = AcrCommonCommands.MitigationSpec(
        "Activate Expedient for 10% party damage reduction and movement speed boost.",
        "mit.party.expedient");

    public static readonly CommandSpec SpecFeyIllumination = AcrCommonCommands.MitigationSpec(
        "Activate Fey Illumination for 5% party magic mitigation and 10% healing potency boost.",
        "mit.party.fey_illumination");

    public static readonly CommandSpec SpecSeraph = AcrCommonCommands.MitigationSpec(
        "Summon Seraph to unlock Consolation shields and upgrade fairy heals.",
        "mit.party.seraph");

    public static readonly CommandSpec SpecSeraphism = AcrCommonCommands.MitigationSpec(
        "Activate Seraphism for party HoT, instant Manifestation/Accession, and 1s Emergency Tactics.",
        "mit.party.seraphism");

    public static readonly CommandSpec SpecExcogitation = AcrCommonCommands.AllyMitigationSpec(
        "Apply Excogitation to the explicit party target, boss target, or specified target mode.",
        "mit.ally.excogitation",
        tankDefaultCoTank: false);

    public static readonly CommandSpec SpecProtraction = AcrCommonCommands.AllyMitigationSpec(
        "Apply Protraction to the explicit party target, boss target, or specified target mode.",
        "mit.ally.protraction",
        tankDefaultCoTank: false);

    public static readonly CommandSpec SpecSurecast = AcrCommonCommands.UtilitySpec(
        "Activate Surecast for knockback immunity and uninterruptible casting.",
        "util.anti_kb");

    public static NamedCommandResult MitPartySacredSoil(ICombatFrame frame, INamedCommandContext context)
    {
        if (!ScholarPolicy.TryLevel(frame, out _)
            || !ActionReadyQuery.IsOffCooldownForCommand(frame, SacredSoil)
            || frame.Player.PositionYalms is not { } pos
            || !Geometry.IsFinite(pos))
        {
            return NamedCommandResult.Rejected;
        }

        return NamedCommandResult.Execute(IntentBuild.Ogcd(SacredSoil.Key, target: ActionTarget.ForLocation(pos)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    public static NamedCommandResult MitPartyExpedient(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Expedient, JobId.Scholar, MinLevel, MaxLevel);

    public static NamedCommandResult MitPartyFeyIllumination(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, FeyIllumination, JobId.Scholar, MinLevel, MaxLevel);

    public static NamedCommandResult MitPartySeraph(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, SummonSeraph, JobId.Scholar, MinLevel, MaxLevel);

    public static NamedCommandResult MitPartySeraphism(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Seraphism, JobId.Scholar, MinLevel, MaxLevel);

    public static NamedCommandResult MitAllyExcogitation(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Excogitation, HealRange, JobId.Scholar, minLevel: MinLevel, maxLevel: MaxLevel, preferTankAndSelfFallback: true, context: context);

    public static NamedCommandResult MitAllyProtraction(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Protraction, HealRange, JobId.Scholar, minLevel: MinLevel, maxLevel: MaxLevel, preferTankAndSelfFallback: true, context: context);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Surecast, JobId.Scholar, MinLevel, MaxLevel);
}
