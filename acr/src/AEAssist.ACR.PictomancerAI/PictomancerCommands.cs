using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>绘灵法师统一控制面减伤与防击退命名命令。</summary>
internal static class PictomancerCommands
{
    public const string CommandMitPartyAddle = "mit.party.addle";
    public const string CommandMitPartyTemperaGrassa = "mit.party.tempera_grassa";
    public const string CommandMitSelfTemperaCoat = "mit.self.tempera_coat";
    public const string CommandUtilAntiKb = "util.anti_kb";

    public static readonly CommandSpec SpecAddle = AcrCommonCommands.MitigationSpec(
        "Cast Addle on the current hostile target for 10% magic and 5% physical damage reduction.", CommandMitPartyAddle);

    public static readonly CommandSpec SpecTemperaGrassa = AcrCommonCommands.MitigationSpec(
        "Break Tempera Coat into Tempera Grassa party barrier, or cast Tempera Coat first when inactive.", CommandMitPartyTemperaGrassa);

    public static readonly CommandSpec SpecTemperaCoat = AcrCommonCommands.MitigationSpec(
        "Cast Tempera Coat on self for a personal damage barrier.", CommandMitSelfTemperaCoat);

    public static readonly CommandSpec SpecAntiKb = AcrCommonCommands.UtilitySpec(
        "Cast Surecast for knockback immunity and uninterruptible casting.", CommandUtilAntiKb);

    public static NamedCommandResult MitPartyAddle(ICombatFrame frame, INamedCommandContext context) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Pictomancer, MinLevel, MaxLevel, out _)
            ? CasterMitigationQuery.TryExecuteAddleCommand(frame, in Addle, AttackRange)
            : NamedCommandResult.Rejected;

    public static NamedCommandResult MitPartyTemperaGrassa(ICombatFrame frame, INamedCommandContext context)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Pictomancer, MinLevel, MaxLevel, out var level)
            || level < TemperaGrassaLevel)
        {
            return NamedCommandResult.Rejected;
        }

        if (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, TemperaCoatStatus) > 0)
        {
            if (ActionReadyQuery.IsOffCooldownForCommand(frame, TemperaGrassa))
                return NamedCommandResult.Execute(IntentBuild.Ogcd(TemperaGrassa.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
            if (FrameQuery.Action(frame, TemperaCoat.Key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: 34686u } coatState
                && (coatState.IsUsable == true || (coatState.IsOffCooldown == true && coatState.IsResourceSufficient != false)))
                return NamedCommandResult.Execute(IntentBuild.Ogcd(TemperaCoat.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
            return NamedCommandResult.Rejected;
        }

        if (ActionReadyQuery.IsOffCooldownForCommand(frame, TemperaCoat))
            return NamedCommandResult.Execute(IntentBuild.Ogcd(TemperaCoat.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });

        return NamedCommandResult.Rejected;
    }

    public static NamedCommandResult MitSelfTemperaCoat(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, TemperaCoat, JobId.Pictomancer, MinLevel, MaxLevel);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Surecast, JobId.Pictomancer, MinLevel, MaxLevel);
}
