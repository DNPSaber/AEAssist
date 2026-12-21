using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.DarkKnightAI.DarkKnightPolicy;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>暗黑骑士 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class DarkKnightGcdRules
{
    private const long UnmendLeadMs = 500;

    internal static readonly PriorityRule<DarkKnightGcdContext>[] DeliriumAndDisesteemRules =
    [
        new("drk.gcd.disesteem-urgent", GcdDisesteemUrgent),
        new("drk.gcd.delirium-urgent", GcdDeliriumUrgent),
        new("drk.gcd.disesteem-dump", GcdDisesteemDump),
        new("drk.gcd.delirium-combo", GcdDeliriumCombo),
        new("drk.gcd.disesteem", GcdDisesteem),
        new("drk.gcd.delirium-legacy", GcdDeliriumLegacy),
    ];

    internal static readonly PriorityRule<DarkKnightGcdContext>[] BloodSpenderRules =
    [
        new("drk.gcd.blood-spender", GcdBloodSpender),
    ];

    internal static readonly PriorityRule<DarkKnightGcdContext>[] ComboAndUnmendRules =
    [
        new("drk.gcd.combo", GcdCombo),
        new("drk.gcd.ranged-fallback", GcdRangedFallback),
    ];

    internal static readonly PriorityPhase<DarkKnightGcdContext>[] Phases =
    [
        PriorityPhase<DarkKnightGcdContext>.Rule("drk.gcd.countdown-pull", GcdCountdownPull, CanEvaluateCountdownPull),
        PriorityPhase<DarkKnightGcdContext>.Rule(
            "drk.gcd.residual-override",
            DarkKnightResidualOverride.EvaluateGcd,
            guard: static (in DarkKnightGcdContext ctx) => DarkKnightResidualOverride.IsActive && IsResidualGcdEnabled(in ctx)),
        PriorityPhase<DarkKnightGcdContext>.Table(CanEvaluateDeliriumOrDisesteem, DeliriumAndDisesteemRules),
        PriorityPhase<DarkKnightGcdContext>.Table(CanEvaluateBloodSpender, BloodSpenderRules),
        PriorityPhase<DarkKnightGcdContext>.Table(null, ComboAndUnmendRules),
    ];

    private static bool IsResidualGcdEnabled(in DarkKnightGcdContext ctx) =>
        ctx.Level >= MaxLevel
        && !ctx.Frame.BurstDisabled
        && ctx.Target is { } resTarget
        && (resTarget.IsDummy == true || !ctx.Pack.IsDungeonTrash);

    /// <summary>按分层优先级阶段评估暗黑骑士 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in DarkKnightGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<DarkKnightGcdContext>(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateCountdownPull(in DarkKnightGcdContext ctx) =>
        ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0;

    private static bool CanEvaluateDeliriumOrDisesteem(in DarkKnightGcdContext ctx) =>
        ctx.DeliriumNewStacks > 0 || ctx.DeliriumOldStacks > 0 || HasStatus(ctx.Frame, ScornStatus);

    private static bool CanEvaluateBloodSpender(in DarkKnightGcdContext ctx) =>
        ctx.Blood >= BloodCost && ctx.DeliriumNewStacks == 0 && !ctx.DeliriumPending;

    private static ResolverResult GcdCountdownPull(in DarkKnightGcdContext ctx)
    {
        if (ctx.Frame.ExecutionWindow.PrePullOpenMs is not (> 0 and { } countdown))
            return ResolverResult.NoDecision;

        return countdown <= UnmendLeadMs
            && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, ctx.Target)
            && SettingQuery.ReadBoolOrDefault(ctx.Context, DarkKnightSettings.CountdownPull, false)
            && ReadyOnTarget(ctx.Frame, Unmend, ctx.Target, ctx.WithinRangedReach)
            ? IntentBuild.Gcd(Unmend.Key, ctx.Hostile, prePull: true)
            : ResolverResult.StopLane;
    }

    private static ResolverResult GcdDisesteemUrgent(in DarkKnightGcdContext ctx) =>
        ctx.DisesteemReady && ctx.ScornRemainingMs <= ctx.GcdMs + ProcMarginMs
            ? IntentBuild.Gcd(Disesteem.Key, ctx.Hostile)
            : ResolverResult.NoDecision;

    private static ResolverResult GcdDeliriumUrgent(in DarkKnightGcdContext ctx) =>
        ctx.DeliriumNewStacks > 0
        && ctx.Delirium3Step is { } deliriumGcd
        && ctx.DeliriumNewRemainingMs <= ctx.DeliriumNewStacks * ctx.GcdMs + ProcMarginMs
            ? WeaponSkill(deliriumGcd, ctx.Hostile)
            : ResolverResult.NoDecision;

    private static ResolverResult GcdDisesteemDump(in DarkKnightGcdContext ctx)
    {
        if (ctx.DisesteemReady)
        {
            var burstRemaining = ctx.BurstClock.RemainingMs;
            var canLeadDeliriumInBurst = burstRemaining > ProcMarginMs
                && (ctx.DeliriumNewStacks == 0
                    || ctx.DeliriumNewRemainingMs is null
                    || ctx.DeliriumNewRemainingMs > (ctx.DeliriumNewStacks + 1) * ctx.GcdMs + ProcMarginMs);
            if (ctx.DumpBeforeFightEnd
                || ctx.DowntimeSoon && ctx.ScornRemainingMs <= 18_000
                || canLeadDeliriumInBurst)
            {
                return IntentBuild.Gcd(Disesteem.Key, ctx.Hostile);
            }
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdDeliriumCombo(in DarkKnightGcdContext ctx) =>
        ctx.DeliriumNewStacks > 0 && ctx.Delirium3Step is { } activeDeliriumGcd
            ? WeaponSkill(activeDeliriumGcd, ctx.Hostile)
            : ResolverResult.NoDecision;

    private static ResolverResult GcdDisesteem(in DarkKnightGcdContext ctx)
    {
        if (ctx.DisesteemReady)
        {
            var burst = ctx.BurstClock;
            if (burst.RemainingMs > ProcMarginMs
                || burst.ExpectedInMs is null
                || !burst.CanCarry(ctx.ScornRemainingMs, ctx.GcdMs + ProcMarginMs))
            {
                return IntentBuild.Gcd(Disesteem.Key, ctx.Hostile);
            }
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdDeliriumLegacy(in DarkKnightGcdContext ctx) =>
        ctx.DeliriumOldStacks > 0 && ctx.BloodSpender is { } oldDeliriumSpend
            ? WeaponSkill(oldDeliriumSpend, ctx.Hostile)
            : ResolverResult.NoDecision;

    private static ResolverResult GcdBloodSpender(in DarkKnightGcdContext ctx)
    {
        if (ctx.DeliriumPending)
            return ResolverResult.NoDecision;

        if (ctx.Blood >= BloodCost && ctx.DeliriumNewStacks == 0
            && ctx.BloodSpender is { } spender)
        {
            var isSingleTargetQuietus = spender == Quietus && ctx.Hits < 2;
            var mustAvoidOverflow = ctx.ComboBloodOverflow || ctx.BloodWeaponOverflow || ctx.DumpBeforeFightEnd;
            if (isSingleTargetQuietus && !mustAvoidOverflow)
                return ResolverResult.NoDecision;

            var mini = ctx.BuildMiniState();
            if (mustAvoidOverflow
                || ctx.RoomBeforeBurst
                || DarkKnightMicroRollout.ShouldUseBloodSpenderInEndWindow(in mini)
                || (!ctx.HoldBurstForDyingTrash
                    && ((mini.RaidBurstRemainingMs > ProcMarginMs && (!ctx.ExpectedSoon || mini.RaidBurstRemainingMs > 0))
                        || ctx.SoloCasualBurst)))
            {
                return WeaponSkill(spender, ctx.Hostile);
            }
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdCombo(in DarkKnightGcdContext ctx) =>
        !ctx.DeliriumPending && ctx.Combo is { } comboAction ? WeaponSkill(comboAction, ctx.Hostile) : ResolverResult.NoDecision;

    private static ResolverResult GcdRangedFallback(in DarkKnightGcdContext ctx) =>
        !ctx.DeliriumPending && ReadyOnTarget(ctx.Frame, Unmend, ctx.Target, ctx.WithinRangedReach)
            ? IntentBuild.Gcd(Unmend.Key, ctx.Hostile)
            : ResolverResult.NoDecision;
}
