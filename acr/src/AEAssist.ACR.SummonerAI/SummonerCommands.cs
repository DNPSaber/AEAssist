using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师统一控制面与时间轴命名命令（附带 <see cref="CommandSpec"/> 声明）。</summary>
internal static class SummonerCommands
{
    public static readonly CommandSpec SpecAddle = AcrCommonCommands.MitigationSpec(
        "Apply Addle to the current hostile target within 25 yalms to reduce physical damage by 5% and magic damage by 10%.", "mit.party.addle");

    public static readonly CommandSpec SpecRadiantAegis = AcrCommonCommands.MitigationSpec(
        "Order Carbuncle to cast Radiant Aegis, granting a self barrier equal to 20% of maximum HP.", "mit.self.radiant_aegis");

    public static readonly CommandSpec SpecSurecast = AcrCommonCommands.UtilitySpec(
        "Activate Surecast for knockback immunity and uninterruptible spellcasting.", "util.anti_kb");

    public static NamedCommandResult MitPartyAddle(ICombatFrame frame, INamedCommandContext context) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Summoner, MinLevel, MaxLevel, out _)
            ? CasterMitigationQuery.TryExecuteAddleCommand(frame, in Addle, AttackRange)
            : NamedCommandResult.Rejected;

    // 三蛮神显现或亚灵神召出期间宝石兽离场，守护之光在离场窗内不可用。
    private const long PrimalDismissWindowMs = 7_500;

    public static NamedCommandResult MitSelfRadiantAegis(ICombatFrame frame, INamedCommandContext context)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Summoner, RadiantAegisLevel, MaxLevel, out _)
            || !ActionReadyQuery.IsOffCooldownForCommand(frame, RadiantAegis))
        {
            return NamedCommandResult.Rejected;
        }

        if (frame.JobGauge?.Summoner is { } gauge && (!gauge.HasCarbuncle || gauge.SummonRemainingMs > 0))
            return NamedCommandResult.Rejected;

        var state = FrameQuery.Action(frame, RadiantAegis.Key);
        if (state?.IsUsable != true)
        {
            // 非读条、非动画锁状态下仍报不可用，或刚召出蛮神/亚灵神导致宝石兽离场时拒绝，
            // 让时间轴在窗口内继续重试而非立刻入队触发 ActionUnavailable 与 4 秒确认超时。
            var inTemporaryLock = frame.Player.IsCasting == true
                || frame.ExecutionWindow.AnimationLockRemainingMs is > 0;
            if (!inTemporaryLock || IsPrimalRecentlySummoned(frame))
                return NamedCommandResult.Rejected;
        }

        return NamedCommandResult.Execute(IntentBuild.Ogcd(RadiantAegis.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    private static bool IsPrimalRecentlySummoned(ICombatFrame frame) =>
        FrameQuery.RecentlyUsedAction(frame, SummonRuby.Key, PrimalDismissWindowMs)
        || FrameQuery.RecentlyUsedAction(frame, SummonTopaz.Key, PrimalDismissWindowMs)
        || FrameQuery.RecentlyUsedAction(frame, SummonEmerald.Key, PrimalDismissWindowMs)
        || FrameQuery.RecentlyUsedAction(frame, SummonBahamut.Key, PrimalDismissWindowMs)
        || FrameQuery.RecentlyUsedAction(frame, SummonPhoenix.Key, PrimalDismissWindowMs)
        || FrameQuery.RecentlyUsedAction(frame, SummonSolarBahamut.Key, PrimalDismissWindowMs);

    public static NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, Surecast, JobId.Summoner, MinLevel, MaxLevel);
}
