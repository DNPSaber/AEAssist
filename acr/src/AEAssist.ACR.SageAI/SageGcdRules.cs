using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Sage.SageActions;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者 GCD 顶层分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class SageGcdRules
{
    private const long PrePullLeadMs = 1_500;

    public static readonly PriorityPhase<SageContext>[] Phases =
    [
        PriorityPhase<SageContext>.Rule("sge.gcd.pre-pull", PrePull, CanEvaluatePrePull),
        PriorityPhase<SageContext>.Rule("sge.gcd.heal-emergency", HealEmergency, CanHeal),
        PriorityPhase<SageContext>.Rule("sge.gcd.esuna", Cleanse, CanEsuna),
        PriorityPhase<SageContext>.Rule("sge.gcd.heal", HealNormal, CanHeal),
        PriorityPhase<SageContext>.SubChain(null, DamageGcd, "sge.gcd.damage"),
        PriorityPhase<SageContext>.Rule("sge.gcd.idle-heal", IdleHealOgcd, CanEvaluateIdleOgcdFallback),
        PriorityPhase<SageContext>.SubChain(CanEvaluateIdleOgcdFallback, IdleDamageOgcd, "sge.gcd.idle-damage"),
    ];

    public static ResolverResult Evaluate(in SageContext ctx, out string? matchedRuleId)
    {
        if (CanEvaluatePrePull(in ctx))
            return PriorityChain.EvaluatePhases<SageContext>(Phases, in ctx, out matchedRuleId);

        if (ctx.Frame.ExecutionWindow.CanSubmitOgcd
            && SageHealing.Ogcd(ctx.Frame, ctx.Level, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.AutoKardia, urgentOnly: true, ctx.Timeline, ctx.TimelineNowMs, ctx.DungeonSaveBurst) is not null)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<SageContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool CanEvaluatePrePull(in SageContext ctx) =>
        ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0 && ctx.Frame.Encounter.InCombat != true;

    private static ResolverResult PrePull(in SageContext ctx)
    {
        if (ctx.Frame.ExecutionWindow.PrePullOpenMs is not (> 0 and var countdown))
            return ResolverResult.NoDecision;

        if (FrameQuery.IsCurrentTargetInCombat(ctx.Frame))
            return ResolverResult.NoDecision;

        if (!ctx.CountdownPull
            || countdown > PrePullLeadMs
            || ctx.Frame.Player.IsMoving == true
            || ctx.Frame.Player.IsCasting == true
            || FrameQuery.CannotHardcast(ctx.Frame)
            || SagePolicy.IsEukrasiaActive(ctx.Frame, ctx.Gauge))
        {
            return ResolverResult.StopLane;
        }

        if (!TargetQuery.TryAttackTarget(ctx.Frame, out var target, out var nativeTarget, AttackRange))
            return ResolverResult.StopLane;

        var fillerState = FrameQuery.Action(ctx.Frame, Dosis.Key);
        if (fillerState is { CastTimeMs: 0 }
            || !ActionReadyQuery.TryReadyResolved(fillerState, Dosis, ctx.Frame.AoeDisabled, out _)
            || !ActionReadyQuery.AcceptsNativeTarget(fillerState, nativeTarget))
        {
            return ResolverResult.StopLane;
        }

        return IntentBuild.Gcd(Dosis.Key, ActionTarget.ForObjectId(target.ObjectId), prePull: true);
    }

    private static bool CanHeal(in SageContext ctx) => ctx.Heal;

    private static bool CanEsuna(in SageContext ctx) => ctx.Esuna;

    private static bool CanEvaluateIdleOgcdFallback(in SageContext ctx) =>
        ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false };

    private static ResolverResult HealEmergency(in SageContext ctx) =>
        SageHealing.Gcd(ctx.Frame, ctx.Level, ctx.Allies, ctx.Gauge, emergencyOnly: true, ctx.Timeline, ctx.TimelineNowMs)
        ?? ResolverResult.NoDecision;

    private static ResolverResult Cleanse(in SageContext ctx) =>
        SageCleanse.Select(ctx.Frame, ctx.Allies)
        ?? ResolverResult.NoDecision;

    private static ResolverResult HealNormal(in SageContext ctx) =>
        SageHealing.Gcd(ctx.Frame, ctx.Level, ctx.Allies, ctx.Gauge, emergencyOnly: false, ctx.Timeline, ctx.TimelineNowMs, ctx.AimedAt)
        ?? ResolverResult.NoDecision;

    private static ResolverResult DamageGcd(in SageContext ctx, out string? subRuleId) =>
        SageDamage.Gcd(
            ctx.Frame,
            ctx.Level,
            ctx.Gauge,
            ctx.Timeline,
            ctx.Tracker,
            ctx.DungeonSaveBurst,
            out subRuleId,
            ctx.AimedAt);

    private static ResolverResult IdleHealOgcd(in SageContext ctx) =>
        SageHealing.Ogcd(ctx.Frame, ctx.Level, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.AutoKardia, urgentOnly: false, ctx.Timeline, ctx.TimelineNowMs, ctx.DungeonSaveBurst) is { Outcome: ResolverOutcome.Execute } idleHeal
            ? ResolverResult.Execute(idleHeal.Intent with { AllowIdleOgcd = true })
            : ResolverResult.NoDecision;

    private static ResolverResult IdleDamageOgcd(in SageContext ctx, out string? subRuleId)
    {
        var rawResult = SageDamage.Ogcd(
            ctx.Frame,
            ctx.Level,
            ctx.Timeline,
            ctx.Tracker,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out var rawRuleId);
        var idleCandidate = rawResult.Outcome == ResolverOutcome.Execute
            ? ResolverResult.Execute(rawResult.Intent with { AllowIdleOgcd = true })
            : rawResult;
        return AcrResolverRouter.FilterIdleOgcd(in idleCandidate, rawRuleId, out subRuleId);
    }
}
