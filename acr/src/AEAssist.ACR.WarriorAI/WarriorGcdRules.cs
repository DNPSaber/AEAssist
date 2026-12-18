using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.WarriorAI.WarriorPolicy;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>战士 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class WarriorGcdRules
{
    private const long TomahawkLeadMs = 500;

    internal static readonly PriorityRule<WarriorGcdContext>[] ReleaseAndPrimalRules =
    [
        new("war.gcd.expiring-release", GcdExpiringRelease),
        new("war.gcd.expiring-procs", GcdExpiringProcs),
        new("war.gcd.tempest-setup", GcdTempestSetup),
        new("war.gcd.burst-primal-early", GcdBurstPrimalEarly),
        new("war.gcd.inner-chaos", GcdInnerChaos),
        new("war.gcd.dump-procs", GcdDumpProcs),
        new("war.gcd.release-spender", GcdReleaseSpender),
        new("war.gcd.burst-procs", GcdBurstProcs),
    ];

    internal static readonly PriorityRule<WarriorGcdContext>[] BeastSpenderRules =
    [
        new("war.gcd.beast-spender", GcdBeastSpender),
    ];

    internal static readonly PriorityRule<WarriorGcdContext>[] ComboAndTomahawkRules =
    [
        new("war.gcd.combo", GcdCombo),
        new("war.gcd.ranged-fallback", GcdRangedFallback),
    ];

    internal static readonly PriorityPhase<WarriorGcdContext>[] Phases =
    [
        PriorityPhase<WarriorGcdContext>.Rule("war.gcd.countdown-pull", GcdCountdownPull, CanEvaluateCountdownPull),
        PriorityPhase<WarriorGcdContext>.Rule(
            "war.gcd.residual-override",
            WarriorResidualOverride.EvaluateGcd,
            guard: static (in WarriorGcdContext ctx) => WarriorResidualOverride.IsActive && IsResidualGcdEnabled(in ctx)),
        PriorityPhase<WarriorGcdContext>.Table(null, ReleaseAndPrimalRules),
        PriorityPhase<WarriorGcdContext>.Table(CanEvaluateBeastSpender, BeastSpenderRules),
        PriorityPhase<WarriorGcdContext>.Rule("war.gcd.non-burst-procs", GcdNonBurstProcs, CanEvaluateNonBurstProcs),
        PriorityPhase<WarriorGcdContext>.Table(null, ComboAndTomahawkRules),
    ];

    private static bool IsResidualGcdEnabled(in WarriorGcdContext ctx) =>
        !ctx.BurstTransitionPending
        && ctx.Level >= RuinationLevel
        && ctx.Hits <= 2
        && !ctx.Frame.BurstDisabled
        && !ctx.HoldBurstForDyingTrash;

    /// <summary>按分层优先级阶段评估战士 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in WarriorGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateCountdownPull(in WarriorGcdContext ctx) =>
        ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0;

    private static bool CanEvaluateBeastSpender(in WarriorGcdContext ctx) =>
        ctx.Beast is >= BeastCost || ctx.ReleaseStacks > 0;

    private static bool CanEvaluateNonBurstProcs(in WarriorGcdContext ctx) =>
        HasStatus(ctx.Frame, RuinationReadyStatus) || HasStatus(ctx.Frame, RendReadyStatus);

    private static ResolverResult GcdCountdownPull(in WarriorGcdContext ctx)
    {
        if (ctx.Frame.ExecutionWindow.PrePullOpenMs is not (> 0 and { } countdown))
            return ResolverResult.NoDecision;

        return countdown <= TomahawkLeadMs
            && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, ctx.Target)
            && SettingQuery.ReadBoolOrDefault(ctx.Context, WarriorSettings.CountdownPull, false)
            && ReadyOnTarget(ctx.Frame, Tomahawk, ctx.Target, ctx.WithinRangedReach)
            ? IntentBuild.Gcd(Tomahawk.Key, ctx.Hostile, prePull: true)
            : ResolverResult.StopLane;
    }

    private static ResolverResult GcdExpiringRelease(in WarriorGcdContext ctx)
    {
        if (ctx.ReleaseStacks <= 0)
            return ResolverResult.NoDecision;

        var releaseDeadline = ctx.ReleaseStacks * ctx.GcdMs + ProcMarginMs;
        if (ctx.Spender is { } urgentSpender && ctx.ReleaseRemainingMs <= releaseDeadline)
            return WeaponSkill(urgentSpender, ctx.Hostile);

        // 混沌可能把两个消费按钮都替换掉，先留一拍解锁剩余的免费消费。
        if (ctx.Spender is null && ctx.Chaos is { } clearChaos && ctx.ReleaseRemainingMs <= releaseDeadline + ctx.GcdMs)
            return WeaponSkill(clearChaos, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdExpiringProcs(in WarriorGcdContext ctx)
    {
        if (ctx.RuinationReady && ctx.RuinationRemainingMs <= ctx.GcdMs + ProcMarginMs)
            return IntentBuild.Gcd(Ruination.Key, ctx.Hostile);

        if (ctx.RendReady && ctx.RendRemainingMs <= ctx.GcdMs + ProcMarginMs)
            return IntentBuild.Gcd(Rend.Key, ctx.Hostile);

        if (ctx.Chaos is { } urgentChaos && ctx.ChaosRemainingMs <= ctx.GcdMs + ProcMarginMs)
            return WeaponSkill(urgentChaos, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdTempestSetup(in WarriorGcdContext ctx)
    {
        // 先完成能建立战场风暴的连击，并在有余裕时把混沌留到团辅。
        if (ctx.TempestRemainingMs == 0 && !ctx.Overflow && ctx.Combo is { } setup && (setup == StormsEye || setup == Tempest))
            return WeaponSkill(setup, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdBurstPrimalEarly(in WarriorGcdContext ctx)
    {
        var mini = WarriorMicroRollout.FromGcdContext(in ctx);
        if (!WarriorMicroRollout.ShouldPrioritizeBurstPrimalOverSpenders(in mini))
            return ResolverResult.NoDecision;

        if (ctx.RuinationReady)
            return IntentBuild.Gcd(Ruination.Key, ctx.Hostile);

        if (ctx.RendReady && !ctx.HoldNonExpiringRend)
            return IntentBuild.Gcd(Rend.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdInnerChaos(in WarriorGcdContext ctx)
    {
        if (ctx.Chaos is { } chaosAction)
        {
            var mini = WarriorMicroRollout.FromGcdContext(in ctx);
            var dumpBeforeEnd = WarriorMicroRollout.ShouldDumpBeforeFightEnd(in mini);
            var spendForInfuriateCap = WarriorMicroRollout.ShouldSpendChaosForInfuriateCap(in mini);
            var burst = ctx.BurstClock;

            var carryOverflow = ctx.ReleaseStacks == 0
                && ctx.TempestRemainingMs > 0
                && !ctx.BurstTransitionPending
                && !spendForInfuriateCap
                && ctx.Spender is not null
                && (ctx.Level >= InnerChaosLevel || ctx.Hits >= 3)
                && !dumpBeforeEnd
                && !(ctx.DowntimeSoon && ctx.ChaosRemainingMs <= 18_000)
                && burst.CanCarry(ctx.ChaosRemainingMs, ctx.GcdMs + ProcMarginMs);

            var deferForEndingBurstProcs = ctx.ReleaseStacks == 0
                && !ctx.Overflow
                && !dumpBeforeEnd
                && !(ctx.DowntimeSoon && ctx.ChaosRemainingMs <= 18_000)
                && burst.RemainingMs > ProcMarginMs
                && burst.RemainingMs <= 2 * ctx.GcdMs + ProcMarginMs
                && (ctx.RuinationReady || ctx.RendReady && !ctx.HoldNonExpiringRend)
                && !NearChargeCap(FrameQuery.Action(ctx.Frame, Infuriate.Key), InfuriateCapHorizon(ctx.Level, ctx.GcdMs));

            if (!deferForEndingBurstProcs
                && ((ctx.Overflow && !carryOverflow) || dumpBeforeEnd || spendForInfuriateCap
                    || ctx.DowntimeSoon && ctx.ChaosRemainingMs <= 18_000
                    || ctx.TempestRemainingMs > 0 && (burst.RemainingMs > ProcMarginMs || !burst.CanCarry(ctx.ChaosRemainingMs, ctx.GcdMs + ProcMarginMs))))
            {
                return WeaponSkill(chaosAction, ctx.Hostile);
            }
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdDumpProcs(in WarriorGcdContext ctx)
    {
        var mini = WarriorMicroRollout.FromGcdContext(in ctx);
        var dumpBeforeEnd = WarriorMicroRollout.ShouldDumpBeforeFightEnd(in mini);
        if ((dumpBeforeEnd || ctx.DowntimeSoon && ctx.RuinationRemainingMs <= 18_000) && ctx.RuinationReady)
            return IntentBuild.Gcd(Ruination.Key, ctx.Hostile);

        if ((dumpBeforeEnd || ctx.DowntimeSoon && ctx.RendRemainingMs <= 18_000) && ctx.RendReady)
            return IntentBuild.Gcd(Rend.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdReleaseSpender(in WarriorGcdContext ctx) =>
        // 解放期间先打完免费消费以提前解锁 700 威力蛮荒怒震并加速战嚎回转。
        ctx.ReleaseStacks > 0 && ctx.Spender is { } releaseSpend
            ? WeaponSkill(releaseSpend, ctx.Hostile)
            : ResolverResult.NoDecision;

    private static ResolverResult GcdBurstProcs(in WarriorGcdContext ctx)
    {
        var burstRemainingMs = ctx.BurstClock.RemainingMs;
        if (burstRemainingMs > ProcMarginMs && ctx.RuinationReady)
            return IntentBuild.Gcd(Ruination.Key, ctx.Hostile);

        if (burstRemainingMs > ProcMarginMs && ctx.RendReady && !ctx.HoldNonExpiringRend)
            return IntentBuild.Gcd(Rend.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdBeastSpender(in WarriorGcdContext ctx)
    {
        if (ctx.BurstTransitionPending)
            return ResolverResult.NoDecision;

        var mini = WarriorMicroRollout.FromGcdContext(in ctx);
        var dumpBeforeEnd = WarriorMicroRollout.ShouldDumpBeforeFightEnd(in mini);

        // 狂暴的每一层都会被普通战技消耗；解放解锁前优先把已有兽魂打进狂暴。
        if (ctx.Spender is { } spend && (HasStatus(ctx.Frame, BerserkStatus) || ctx.Overflow || ctx.RoomBeforeRelease
            || ctx.SpendBeforeReleaseCombo || dumpBeforeEnd
            || ctx.TempestRemainingMs > 0 && (ctx.BurstClock.RemainingMs > ProcMarginMs || ctx.InfuriateAtMax || ctx.InfuriateNeedsRoom && !ctx.ExpectedSoon)))
        {
            return WeaponSkill(spend, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdNonBurstProcs(in WarriorGcdContext ctx)
    {
        var burst = ctx.BurstClock;
        if (ctx.RuinationReady && !burst.CanCarry(ctx.RuinationRemainingMs, ctx.GcdMs + ProcMarginMs))
            return IntentBuild.Gcd(Ruination.Key, ctx.Hostile);

        if (ctx.RendReady && !ctx.HoldNonExpiringRend && !burst.CanCarry(ctx.RendRemainingMs, ctx.GcdMs + ProcMarginMs))
            return IntentBuild.Gcd(Rend.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdCombo(in WarriorGcdContext ctx) =>
        !ctx.HoldComboForBurstTransition && ctx.Combo is { } comboAction ? WeaponSkill(comboAction, ctx.Hostile) : ResolverResult.NoDecision;

    private static ResolverResult GcdRangedFallback(in WarriorGcdContext ctx) =>
        (!ctx.HoldComboForBurstTransition || !ctx.WithinCombatReach)
        && ReadyOnTarget(ctx.Frame, Tomahawk, ctx.Target, ctx.WithinRangedReach)
            ? IntentBuild.Gcd(Tomahawk.Key, ctx.Hostile)
            : ResolverResult.NoDecision;
}
