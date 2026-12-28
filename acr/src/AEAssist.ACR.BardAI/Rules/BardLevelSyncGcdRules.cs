using AEAssist.ACR.BardAI.Core;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BardAI.Rules;

/// <summary>
/// 1–99 级等级同步 GCD 回退链：按当前已解锁/已替换的动作自动换用低级形态，
/// 覆盖 DoT、群攻、爆发填充与 80 级后的绝峰/爆裂/共鸣箭；100 级仍走 <see cref="BardGcdRules"/>。
/// </summary>
internal static class BardLevelSyncGcdRules
{
    private const long PrePullLeadWindowMs = 800;
    private const long NormalDotRefreshMs = 4_500;
    private const long MinDotApplyLifeMs = 12_000;
    private const long MinDotApplyBeforeDowntimeMs = 9_000;
    private const long ApexHighSoulVoice = 80;
    private const long ApexLowSoulVoice = 20;
    private const long ApexFightEndMs = 8_000;
    private const long ApexDowntimeMs = 6_000;

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<BardContext>[] Phases =
    [
        PriorityPhase<BardContext>.Rule(
            "level.gcd.pre-pull-guard",
            PrePullGuard,
            guard: static (in BardContext ctx) => ctx.IsPrePull),
        PriorityPhase<BardContext>.Rule("level.gcd.barrage-empower", BarrageEmpower),
        PriorityPhase<BardContext>.Rule("level.gcd.blast-arrow", BlastArrow),
        PriorityPhase<BardContext>.Rule("level.gcd.resonant-arrow", ResonantArrow),
        PriorityPhase<BardContext>.Rule("level.gcd.apex-arrow", ApexArrow),
        PriorityPhase<BardContext>.Rule("level.gcd.dot-maintenance", DotMaintenance, guard: CanMaintainDots),
        PriorityPhase<BardContext>.Rule("level.gcd.aoe", Aoe),
        PriorityPhase<BardContext>.Rule("level.gcd.proc", ProcFiller),
        PriorityPhase<BardContext>.Rule("level.gcd.filler", Filler),
    ];

    /// <summary>按分层优先级阶段评估 1–99 级 GCD 动作并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in BardContext ctx, out string? matchedRuleId)
    {
        if ((!ctx.Forecast && !ctx.CanSubmitGcd) || !ctx.Targets.HasPrimary)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<BardContext>(Phases, in ctx, out matchedRuleId);
    }

    private static ResolverResult PrePullGuard(in BardContext ctx)
    {
        if (ctx.PrePullOpenMs is > PrePullLeadWindowMs)
            return ResolverResult.StopLane;

        var targetId = ctx.Targets.Primary.ObjectId;
        if (ctx.IsReady(BardAction.BurstShot))
            return ctx.Gcd(BardAction.BurstShot, targetId, prePull: true);
        if (ctx.IsReady(BardAction.HeavyShot))
            return ctx.Gcd(BardAction.HeavyShot, targetId, prePull: true);
        return ResolverResult.StopLane;
    }

    // 纷乱箭生效时优先兑现强化后的单体/群攻战技，避免被普通填充吃掉。
    private static ResolverResult BarrageEmpower(in BardContext ctx)
    {
        if (!ctx.HasBarrage)
            return ResolverResult.NoDecision;

        var targetId = ctx.Targets.Primary.ObjectId;
        if (!ctx.Frame.AoeDisabled && ctx.Targets.AoeCircleCount >= 2)
        {
            if (ctx.IsReady(BardAction.Shadowbite))
                return ctx.Gcd(BardAction.Shadowbite, targetId);
            if (ctx.IsReady(BardAction.WideVolley))
                return ctx.Gcd(BardAction.WideVolley, targetId);
        }

        if (ctx.IsReady(BardAction.RefulgentArrow))
            return ctx.Gcd(BardAction.RefulgentArrow, targetId);
        if (ctx.IsReady(BardAction.StraightShot))
            return ctx.Gcd(BardAction.StraightShot, targetId);
        return ResolverResult.NoDecision;
    }

    private static ResolverResult BlastArrow(in BardContext ctx) =>
        ctx.IsReady(BardAction.BlastArrow)
            ? ctx.Gcd(BardAction.BlastArrow, ctx.Targets.Primary.ObjectId)
            : ResolverResult.NoDecision;

    private static ResolverResult ResonantArrow(in BardContext ctx) =>
        ctx.IsReady(BardAction.ResonantArrow)
            ? ctx.Gcd(BardAction.ResonantArrow, ctx.Targets.Primary.ObjectId)
            : ResolverResult.NoDecision;

    private static ResolverResult ApexArrow(in BardContext ctx)
    {
        if (ctx.HoldApex || !ctx.IsReady(BardAction.ApexArrow))
            return ResolverResult.NoDecision;

        var soulVoice = ctx.SoulVoice;
        var ending = ctx.FightRemainingMs <= ApexFightEndMs || ctx.NextDowntimeInMs <= ApexDowntimeMs;
        if (soulVoice < ApexHighSoulVoice && !(ending && soulVoice >= ApexLowSoulVoice))
            return ResolverResult.NoDecision;

        return ctx.Gcd(BardAction.ApexArrow, ctx.Targets.Primary.ObjectId);
    }

    private static bool CanMaintainDots(in BardContext ctx) =>
        !ctx.DotBlocked && !ctx.SaveBurstOnDyingTrash && !ctx.SkipDotOnLargeTrashPack;

    private static bool CanMaintainSecondaryDot(in BardContext ctx) =>
        !ctx.SecondaryDotBlocked
        && ctx.Targets.HasSecondaryDotTarget
        && (ctx.Frame.AoeDisabled
            || ctx.Targets.AoeCircleCount <= 2
            || (ctx.Targets.Primary.IsBoss == true && ctx.Targets.SecondaryDotTarget.IsBoss == true));

    private static int EffectiveAoeCount(in BardContext ctx) =>
        ctx.Frame.AoeDisabled ? 1 : Math.Max(ctx.Targets.AoeCircleCount, ctx.Targets.AoeConeCount);

    private static long TargetDespawnRemainingMs(in BardContext ctx, uint dataId) =>
        ctx.Timeline.TargetDespawnMs(dataId, ctx.TimelineNowMs) is { } despawnMs
            ? Math.Max(0L, despawnMs - ctx.TimelineNowMs)
            : long.MaxValue;

    private static ResolverResult DotMaintenance(in BardContext ctx)
    {
        var effectiveRemainingMs = Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs);
        if (ctx.FightRemainingMs < MinDotApplyLifeMs || ctx.NextDowntimeInMs < MinDotApplyBeforeDowntimeMs)
            return ResolverResult.NoDecision;

        var aoeCount = EffectiveAoeCount(in ctx);
        if (aoeCount >= 5)
            return ResolverResult.NoDecision;

        if (!ctx.Targets.PrimaryDotBlacklisted && !ctx.Targets.PrimaryDying)
        {
            var primaryLifeMs = Math.Min(effectiveRemainingMs, TargetDespawnRemainingMs(in ctx, ctx.Targets.Primary.DataId));
            var primary = TryMaintainDots(
                in ctx,
                ctx.Targets.Primary.ObjectId,
                ctx.Targets.PrimaryCausticRemainingMs,
                ctx.Targets.PrimaryStormRemainingMs,
                aoeCount,
                primaryLifeMs);
            if (primary.Outcome != ResolverOutcome.NoDecision)
                return primary;
        }

        if (CanMaintainSecondaryDot(in ctx))
        {
            var secondaryId = ctx.Targets.SecondaryDotTarget.ObjectId;
            var secondaryLifeMs = Math.Min(effectiveRemainingMs, TargetDespawnRemainingMs(in ctx, ctx.Targets.SecondaryDotTarget.DataId));
            var secondary = TryMaintainDots(
                in ctx,
                secondaryId,
                ctx.Targets.SecondaryCausticRemainingMs,
                ctx.Targets.SecondaryStormRemainingMs,
                aoeCount,
                secondaryLifeMs);
            if (secondary.Outcome != ResolverOutcome.NoDecision)
                return secondary;
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult TryMaintainDots(
        in BardContext ctx,
        ulong targetId,
        long venomMs,
        long windMs,
        int aoeCount,
        long targetLifeMs)
    {
        if (venomMs > 0 && windMs > 0)
        {
            if (Math.Min(venomMs, windMs) > NormalDotRefreshMs)
                return ResolverResult.NoDecision;

            if (ctx.IsReady(BardAction.IronJaws, targetId))
                return ctx.Gcd(BardAction.IronJaws, targetId);

            // 56 级前没有伶牙俐齿：按剩余更短的一条优先手动补 DoT。
            var windFirst = windMs <= venomMs;
            var refreshed = windFirst
                ? TryApplyWindOrStorm(in ctx, targetId)
                : TryApplyVenomOrCaustic(in ctx, targetId);
            if (refreshed.Outcome != ResolverOutcome.NoDecision)
                return refreshed;
            return windFirst
                ? TryApplyVenomOrCaustic(in ctx, targetId)
                : TryApplyWindOrStorm(in ctx, targetId);
        }

        // 4+ 目标群怪新铺单毒收益恒负。
        if (aoeCount >= 4)
            return ResolverResult.NoDecision;

        if (windMs == 0 && targetLifeMs >= MinDotApplyLifeMs)
        {
            var wind = TryApplyWindOrStorm(in ctx, targetId);
            if (wind.Outcome != ResolverOutcome.NoDecision)
                return wind;
        }

        if (venomMs == 0 && targetLifeMs >= MinDotApplyLifeMs)
            return TryApplyVenomOrCaustic(in ctx, targetId);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult TryApplyWindOrStorm(in BardContext ctx, ulong targetId)
    {
        if (ctx.IsReady(BardAction.Stormbite, targetId))
            return ctx.Gcd(BardAction.Stormbite, targetId);
        if (ctx.IsReady(BardAction.Windbite, targetId))
            return ctx.Gcd(BardAction.Windbite, targetId);
        return ResolverResult.NoDecision;
    }

    private static ResolverResult TryApplyVenomOrCaustic(in BardContext ctx, ulong targetId)
    {
        if (ctx.IsReady(BardAction.CausticBite, targetId))
            return ctx.Gcd(BardAction.CausticBite, targetId);
        if (ctx.IsReady(BardAction.VenomousBite, targetId))
            return ctx.Gcd(BardAction.VenomousBite, targetId);
        return ResolverResult.NoDecision;
    }

    private static ResolverResult Aoe(in BardContext ctx)
    {
        if (ctx.Frame.AoeDisabled)
            return ResolverResult.NoDecision;

        var targetId = ctx.Targets.Primary.ObjectId;
        if (ctx.Targets.AoeCircleCount >= 2)
        {
            if (ctx.IsReady(BardAction.Shadowbite))
                return ctx.Gcd(BardAction.Shadowbite, targetId);
            if (ctx.IsReady(BardAction.WideVolley))
                return ctx.Gcd(BardAction.WideVolley, targetId);
        }

        if (ctx.Targets.AoeConeCount >= 2)
        {
            if (ctx.IsReady(BardAction.Ladonsbite))
                return ctx.Gcd(BardAction.Ladonsbite, targetId);
            if (ctx.IsReady(BardAction.QuickNock))
                return ctx.Gcd(BardAction.QuickNock, targetId);
        }

        return ResolverResult.NoDecision;
    }

    // 鹰眼/纷乱箭触发的单体强化战技：70 级前直线射击，70 级起辉煌箭。
    private static ResolverResult ProcFiller(in BardContext ctx)
    {
        if (!ctx.HasHawksEye && !ctx.HasBarrage)
            return ResolverResult.NoDecision;

        var targetId = ctx.Targets.Primary.ObjectId;
        if (ctx.IsReady(BardAction.RefulgentArrow))
            return ctx.Gcd(BardAction.RefulgentArrow, targetId);
        if (ctx.IsReady(BardAction.StraightShot))
            return ctx.Gcd(BardAction.StraightShot, targetId);
        return ResolverResult.NoDecision;
    }

    // 填充：76 级前强力射击，76 级起爆发射击。
    private static ResolverResult Filler(in BardContext ctx)
    {
        var targetId = ctx.Targets.Primary.ObjectId;
        if (ctx.IsReady(BardAction.BurstShot))
            return ctx.Gcd(BardAction.BurstShot, targetId);
        if (ctx.IsReady(BardAction.HeavyShot))
            return ctx.Gcd(BardAction.HeavyShot, targetId);
        return ResolverResult.NoDecision;
    }
}
