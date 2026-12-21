using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.GunbreakerAI.GunbreakerPolicy;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>绝枪战士 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class GunbreakerOgcdRules
{
    private const long NoMercyHoldWindowMs = 5_000;

    internal static readonly PriorityRule<GunbreakerOgcdContext>[] DefenseAndEnmityRules =
    [
        new("gnb.ogcd.defense-personal", OgcdDefensePersonal),
        new("gnb.ogcd.defense-ally", OgcdDefenseAlly),
        new("gnb.ogcd.trash-mitigation", OgcdTrashMitigation),
        new("gnb.ogcd.enmity", OgcdEnmity),
    ];

    internal static readonly PriorityRule<GunbreakerOgcdContext>[] BurstAndOffensiveRules =
    [
        new("gnb.ogcd.no-mercy", OgcdNoMercy),
        new("gnb.ogcd.potion", OgcdPotion),
        new("gnb.ogcd.bloodfest", OgcdBloodfest),
        new("gnb.ogcd.danger-zone", OgcdDangerZone),
        new("gnb.ogcd.bow-shock", OgcdBowShock),
    ];

    internal static readonly PriorityPhase<GunbreakerOgcdContext>[] Phases =
    [
        PriorityPhase<GunbreakerOgcdContext>.Rule("gnb.ogcd.emergency-invuln", OgcdEmergencyInvuln),
        PriorityPhase<GunbreakerOgcdContext>.Rule("gnb.ogcd.continuation-urgent", OgcdContinuationUrgent, CanEvaluateUrgentContinuation),
        PriorityPhase<GunbreakerOgcdContext>.Table(CanEvaluateNonEmergencyDefense, DefenseAndEnmityRules),
        PriorityPhase<GunbreakerOgcdContext>.Rule("gnb.ogcd.continuation", OgcdContinuation),
        PriorityPhase<GunbreakerOgcdContext>.Table(CanEvaluateOffensiveOgcd, BurstAndOffensiveRules),
    ];

    /// <summary>按分层优先级阶段评估绝枪战士 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in GunbreakerOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<GunbreakerOgcdContext>(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateUrgentContinuation(in GunbreakerOgcdContext ctx) =>
        ctx.Frame.ExecutionWindow.RemainingWeaveCapacity <= 1;

    private static bool CanEvaluateNonEmergencyDefense(in GunbreakerOgcdContext ctx) =>
        !ctx.ReserveWeaveForContinuation;

    private static bool CanEvaluateOffensiveOgcd(in GunbreakerOgcdContext ctx) =>
        !ctx.ReserveWeaveForContinuation && (ctx.Target is not null || ctx.HasSplashTarget);

    private static ResolverResult OgcdEmergencyInvuln(in GunbreakerOgcdContext ctx) =>
        GunbreakerDefense.EmergencyInvuln(ctx.Frame, ctx.Context, ctx.Policy.SuppressAutoInvuln(ctx.Frame, ctx.Timeline))
        ?? ResolverResult.NoDecision;

    // 单插窗口内续剑优先于非无敌自保，避免自保占满双插导致下一发战技顶掉续剑预备。
    private static ResolverResult OgcdContinuationUrgent(in GunbreakerOgcdContext ctx) =>
        ctx.Frame.ExecutionWindow.RemainingWeaveCapacity <= 1 && ctx.Continuation is { } urgentContinuation
            ? urgentContinuation
            : ResolverResult.NoDecision;

    private static ResolverResult OgcdDefensePersonal(in GunbreakerOgcdContext ctx) =>
        GunbreakerDefense.Personal(ctx.Frame, ctx.Context, ctx.Policy.SuppressAutoInvuln(ctx.Frame, ctx.Timeline))
        ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdDefenseAlly(in GunbreakerOgcdContext ctx) =>
        GunbreakerDefense.AllyEmergency(ctx.Frame, ctx.Level) ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdTrashMitigation(in GunbreakerOgcdContext ctx) =>
        GunbreakerDefense.TrashMitigation(ctx.Frame, ctx.IsSettled) ?? ResolverResult.NoDecision;

    private static ResolverResult OgcdEnmity(in GunbreakerOgcdContext ctx) =>
        TankDungeonEnmity.Ogcd(ctx.Frame, ctx.Context, in EnmitySpec) is { Outcome: ResolverOutcome.Execute } enmity
            ? enmity
            : ResolverResult.NoDecision;

    // 1. 续剑 oGCD 永远处于最高攻击优先级，确保绝不丢失或被下一发战技顶掉。
    private static ResolverResult OgcdContinuation(in GunbreakerOgcdContext ctx) =>
        ctx.Continuation ?? ResolverResult.NoDecision;

    // 2. 60 秒核心爆发：无情（默认在 GCD 后半插以覆盖最多高威 GCD；终战仅在 <= 1s 时放弃）。
    private static ResolverResult OgcdNoMercy(in GunbreakerOgcdContext ctx)
    {
        if (ctx.Frame.BurstDisabled || ctx.HoldBurstForDyingTrash || !ctx.HasUptime || ctx.InNoMercy || ctx.NoMercyPending
            || ctx.OpenerWaitingForRaidBuff || ctx.WaitingForImminentRaidBuff
            || ctx.TimelineBurstHold || ctx.DowntimeBurstHold || ctx.FightRemainingMs <= 1_000
            || !Ready(ctx.Frame, NoMercy))
        {
            return ResolverResult.NoDecision;
        }

        var doubleWeaveMinRemainingMs = 600L + BurstPotionGuard.AnimationLockMs
            + Math.Max(0L, ctx.Frame.ExecutionWindow.EstimatedLatencyMs ?? 0)
            + Math.Max(0L, ctx.Frame.ExecutionWindow.SafetyMarginMs ?? 0);
        var shouldDoubleWeavePotion = ctx.Melee
            && IsPotionBurstWindow(in ctx)
            && SettingQuery.ReadBoolOrDefault(ctx.Context, GunbreakerSettings.Potion, false)
            && ctx.Frame.ExecutionWindow.GcdRemainingMs >= doubleWeaveMinRemainingMs
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);

        var weave = ctx.Frame.ExecutionWindow.CanSubmitIdleOgcd || shouldDoubleWeavePotion
            ? WeaveTiming.Asap
            : WeaveTiming.SecondHalf;
        return ResolverResult.Execute(new(NoMercy.Key, ActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.Self, Weave: weave)
        {
            AllowIdleOgcd = true
        });
    }

    // 3. 爆发药（支持无情前 1 GCD 预喝药以保持无情后半插，且 7.58 按 60s 奇偶轮精准锁定双数分钟大爆发）。
    private static ResolverResult OgcdPotion(in GunbreakerOgcdContext ctx)
    {
        var noMercyImminent = !ctx.Frame.BurstDisabled
            && !ctx.HoldBurstForDyingTrash
            && !ctx.OpenerWaitingForRaidBuff
            && !ctx.WaitingForImminentRaidBuff
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && ctx.NoMercyCdMs <= ctx.GcdMs;
        if (ctx.Melee && (ctx.InNoMercy || noMercyImminent)
            && IsPotionBurstWindow(in ctx)
            && SettingQuery.ReadBoolOrDefault(ctx.Context, GunbreakerSettings.Potion, false)
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs))
        {
            return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    private static bool IsPotionBurstWindow(in GunbreakerOgcdContext ctx)
    {
        var burst = ctx.BurstClock;
        if (burst.IsTimelineForbidden)
            return false;

        if (burst.Source == BurstSource.Timeline)
        {
            var preBurstLead = Math.Max(2_500L, 2L * ctx.GcdMs);
            return burst.IsWithinBurstWindow(22_000, preStartMs: preBurstLead);
        }

        if (burst.ActiveRaidBuffRemainingMs > 0)
            return true;

        if (RaidBuffQuery.HasPartyBuffer(ctx.Frame) || AssumesStandardRaidBuffs(ctx.Frame, ctx.Target))
        {
            return burst.InActiveBurst
                || (burst.ExpectedInMs is { } expectedIn && expectedIn <= BurstOptions.OpenerDelayMs);
        }

        return ctx.Policy.BurstCadence.IsCurrentBurstMajorFor60sJob
            && (burst.InActiveBurst || ctx.InOwnBurst || ctx.HasUptime);
    }

    // 4. 血壤：临时增加 2/3 档容量并补充相同数量，无需提前清空。
    private static ResolverResult OgcdBloodfest(in GunbreakerOgcdContext ctx)
    {
        var noMercyWillFitBeforeNextGcd = !ctx.Frame.BurstDisabled
            && !ctx.HoldBurstForDyingTrash
            && !ctx.InNoMercy
            && ctx.NoMercyCdMs <= (ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0);
        var wouldStealNoMercyWeave = noMercyWillFitBeforeNextGcd
            && ctx.Frame.ExecutionWindow.RemainingWeaveCapacity <= 1
            && !ctx.OpenerWaitingForRaidBuff;

        if (!ctx.Frame.BurstDisabled && !ctx.HoldBurstForDyingTrash && !ctx.ReadyToReign && !ctx.TimelineBurstHold
            && !ctx.NoMercyPending && !ctx.BloodfestPending && !wouldStealNoMercyWeave
            && ReadyOnTarget(ctx.Frame, Bloodfest, ctx.Target, ctx.WithinBloodfestRange)
            && (ctx.InNoMercy || ctx.DumpBeforeFightEnd || ctx.NoMercyCdMs <= ctx.GcdMs))
        {
            return IntentBuild.Ogcd(Bloodfest.Key, target: ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 5. 危险领域/爆破领域（30s CD，单体 800p 优先于 60s 弓形冲波 450p；2+ 目标时让位于 900p+ 弓形冲波）。
    private static ResolverResult OgcdDangerZone(in GunbreakerOgcdContext ctx)
    {
        if (ctx.Hits >= 2 && CanCastBowShock(in ctx))
            return ResolverResult.NoDecision;

        return ctx.Melee && !HoldForNoMercy(in ctx) && ReadyOnTarget(ctx.Frame, DangerZone, ctx.Target, ctx.WithinMeleeRange)
            ? IntentBuild.Ogcd(DangerZone.Key, target: ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    // 6. 弓形冲波（60s CD）：尽量吃无情 +20%，同时避免为等待无情而长时间空转。
    private static ResolverResult OgcdBowShock(in GunbreakerOgcdContext ctx) =>
        CanCastBowShock(in ctx)
            ? SelfOgcd(BowShock)
            : ResolverResult.NoDecision;

    private static bool CanCastBowShock(in GunbreakerOgcdContext ctx) =>
        ctx.HasSplashTarget
        && !HoldForNoMercy(in ctx)
        && Ready(ctx.Frame, BowShock)
        && (ctx.InNoMercy || ctx.DumpBeforeFightEnd || ctx.DowntimeSoon || ctx.NoMercyCdMs > 15_000 || ctx.Frame.BurstDisabled);

    private static bool HoldForNoMercy(in GunbreakerOgcdContext ctx) =>
        ctx.NoMercyPending
        || (!ctx.Frame.BurstDisabled && !ctx.DumpBeforeFightEnd && !ctx.InNoMercy
            && ctx.NoMercyCdMs <= NoMercyHoldWindowMs);
}
