using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>占星术士统一控制面减伤与防击退命名命令。</summary>
internal static class AstrologianCommands
{
    public static readonly CommandSpec SpecCollectiveUnconscious = AcrCommonCommands.MitigationSpec(
        "Trigger Collective Unconscious party mitigation and HoT.",
        "mit.party.collective_unconscious");

    public static readonly CommandSpec SpecNeutralSect = AcrCommonCommands.MitigationSpec(
        "Trigger Neutral Sect healing boost and barrier mode.",
        "mit.party.neutral_sect");

    public static readonly CommandSpec SpecMacrocosmos = AcrCommonCommands.MitigationSpec(
        "Trigger Macrocosmos AoE damage and party damage-accumulation heal.",
        "mit.party.macrocosmos");

    public static readonly CommandSpec SpecEarthlyStar = AcrCommonCommands.MitigationSpec(
        "Place Earthly Star at the current enemy or trigger a mature star outside Divination-linked mode.",
        "mit.party.earthly_star");

    public static readonly CommandSpec SpecDetonateStar = AcrCommonCommands.UtilitySpec(
        "Detonate an existing Earthly Star in either phase. Never places a new star.",
        "ast.detonate_star");

    public static readonly CommandSpec SpecExaltation = AcrCommonCommands.AllyMitigationSpec(
        "Apply Exaltation single-target mitigation and delayed heal to the explicit party target, boss target, or specified target mode.",
        "mit.ally.exaltation",
        tankDefaultCoTank: false);

    public static readonly CommandSpec SpecCelestialIntersection = AcrCommonCommands.AllyMitigationSpec(
        "Apply Celestial Intersection heal and barrier to the explicit party target, boss target, or specified target mode.",
        "mit.ally.celestial_intersection",
        tankDefaultCoTank: false);

    public static readonly CommandSpec SpecSurecast = AcrCommonCommands.UtilitySpec(
        "Request Surecast knockback immunity.",
        "util.anti_kb");

    public static NamedCommandResult MitPartyCollectiveUnconscious(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, CollectiveUnconscious, JobId.Astrologian);

    public static NamedCommandResult MitPartyNeutralSect(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, NeutralSect, JobId.Astrologian);

    public static NamedCommandResult MitPartyMacrocosmos(ICombatFrame frame, INamedCommandContext context)
    {
        if (!AstrologianPolicy.TryLevel(frame, out _)
            || !ActionReadyQuery.IsOffCooldownForCommand(frame, Macrocosmos)
            || AstrologianPolicy.HasStatus(frame, frame.Player.ObjectId, MacrocosmosStatus))
        {
            return NamedCommandResult.Rejected;
        }

        return NamedCommandResult.Execute(IntentBuild.Gcd(Macrocosmos.Key, target: ActionTarget.Self).Intent);
    }

    public static NamedCommandResult MitPartyEarthlyStar(ICombatFrame frame, INamedCommandContext context, bool waitOnTrash)
    {
        if (!AstrologianPolicy.TryLevel(frame, out _))
            return NamedCommandResult.Rejected;

        if (SettingQuery.ReadBoolOrDefault(context, AstrologianSettings.DivinationStar, false))
            return NamedCommandResult.Rejected;
        if (AstrologianHealing.HasStarStatus(frame))
            return AstrologianPolicy.HasStatus(frame, frame.Player.ObjectId, GiantDominanceStatus)
                ? DetonateStar(frame, context) : NamedCommandResult.Rejected;

        if (!ActionReadyQuery.IsOffCooldownForCommand(frame, EarthlyStar)
            || FrameQuery.Action(frame, EarthlyStar.Key)?.ResolvedId != EarthlyStar.CanonicalId
            || AstrologianStar.TargetPosition(frame, waitOnTrash, forHealing: true) is not { } pos)
            return NamedCommandResult.Rejected;

        return NamedCommandResult.Execute(IntentBuild.Ogcd(EarthlyStar.Key, target: ActionTarget.ForLocation(pos)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    public static NamedCommandResult DetonateStar(ICombatFrame frame, INamedCommandContext context)
    {
        if (!AstrologianPolicy.TryLevel(frame, out _) || !AstrologianHealing.HasStarStatus(frame))
            return NamedCommandResult.Rejected;

        if (ActionReadyQuery.IsOffCooldownForCommand(frame, StellarDetonation))
            return NamedCommandResult.Execute(IntentBuild.Ogcd(StellarDetonation.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        if (FrameQuery.Action(frame, EarthlyStar.Key)?.ResolvedId == StellarDetonationId
            && ActionReadyQuery.IsOffCooldownForCommand(frame, EarthlyStar))
            return NamedCommandResult.Execute(IntentBuild.Ogcd(EarthlyStar.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        return NamedCommandResult.Rejected;
    }

    public static NamedCommandResult MitAllyExaltation(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, Exaltation, HealRange, JobId.Astrologian, preferTankAndSelfFallback: true, context: context);

    public static NamedCommandResult MitAllyCelestialIntersection(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteAllyMitigation(frame, CelestialIntersection, HealRange, JobId.Astrologian, preferTankAndSelfFallback: true, context: context);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Surecast, JobId.Astrologian);
}
