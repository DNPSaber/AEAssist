using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.ScholarAI.ScholarPolicy;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者 GCD 顶层分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class ScholarGcdRules
{
    private const string HealRuleId = "sch.gcd.heal";
    private const string HealEmergencyRuleId = "sch.gcd.heal-emergency";
    private const string SummonEosRuleId = "sch.gcd.summon-eos";

    internal static bool IsSupportRule(string rule) =>
        rule is HealRuleId or HealEmergencyRuleId or SummonEosRuleId;

    private const long PrePullLeadMs = 1_500;

    public static readonly PriorityPhase<ScholarContext>[] Phases =
    [
        PriorityPhase<ScholarContext>.Rule("sch.gcd.pre-pull", PrePull, CanEvaluatePrePull),
        PriorityPhase<ScholarContext>.Rule("sch.gcd.urgent-idle-heal", UrgentIdleHeal, CanEvaluateUrgentIdleHeal),
        PriorityPhase<ScholarContext>.Rule(HealEmergencyRuleId, HealEmergency, CanHeal),
        PriorityPhase<ScholarContext>.Rule(SummonEosRuleId, SummonEosRule, CanAutoFairy),
        PriorityPhase<ScholarContext>.Rule(HealRuleId, HealNormal, CanHeal),
        PriorityPhase<ScholarContext>.SubChain(null, DamageGcd, "sch.gcd.damage"),
        PriorityPhase<ScholarContext>.Rule("sch.gcd.idle-heal", IdleHealOgcd, CanEvaluateIdleOgcdFallback),
        PriorityPhase<ScholarContext>.Rule("sch.gcd.idle-dissolve-union", IdleDissolveUnionOgcd, CanEvaluateIdleOgcdFallback),
        PriorityPhase<ScholarContext>.SubChain(CanEvaluateIdleOgcdFallback, IdleDamageOgcd, "sch.gcd.idle-damage"),
        PriorityPhase<ScholarContext>.Rule("sch.gcd.idle-aetherpact", IdleAetherpactOgcd, CanEvaluateIdleOgcdFallback),
    ];

    public static ResolverResult Evaluate(in ScholarContext ctx, out string? matchedRuleId)
    {
        if (CanEvaluatePrePull(in ctx))
            return PriorityChain.EvaluatePhases<ScholarContext>(Phases, in ctx, out matchedRuleId);

        if (ctx.Frame.ExecutionWindow.CanSubmitOgcd
            && ScholarHealing.Ogcd(ctx.Frame, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs, ctx.IsSoilSettled) is not null)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<ScholarContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool CanEvaluatePrePull(in ScholarContext ctx) =>
        ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0 && ctx.Frame.Encounter.InCombat != true;

    private static ResolverResult PrePull(in ScholarContext ctx)
    {
        if (ctx.Frame.ExecutionWindow.PrePullOpenMs is not (> 0 and var countdown))
            return ResolverResult.NoDecision;

        if (FrameQuery.IsCurrentTargetInCombat(ctx.Frame))
            return ResolverResult.NoDecision;

        if (countdown > PrePullLeadMs
            || ctx.Frame.Player.IsMoving == true
            || ctx.Frame.Player.IsCasting == true
            || FrameQuery.CannotHardcast(ctx.Frame))
        {
            return ResolverResult.StopLane;
        }

        if (!TargetQuery.TryAttackTarget(ctx.Frame, out var target, out var nativeTarget, AttackRange))
            return ResolverResult.StopLane;

        var fillerState = FrameQuery.Action(ctx.Frame, Filler.Key);
        if (fillerState is { CastTimeMs: 0 }
            || !ActionReadyQuery.TryReadyResolved(fillerState, Filler, ctx.Frame.AoeDisabled, out _)
            || !ActionReadyQuery.AcceptsNativeTarget(fillerState, nativeTarget))
        {
            return ResolverResult.StopLane;
        }

        return IntentBuild.Gcd(Filler.Key, ActionTarget.ForObjectId(target.ObjectId), prePull: true);
    }

    private static bool CanHeal(in ScholarContext ctx) => ctx.Heal;

    private static bool CanAutoFairy(in ScholarContext ctx) => ctx.AutoFairy;

    private static bool CanEvaluateIdleOgcdFallback(in ScholarContext ctx) =>
        ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false };

    private static bool CanEvaluateUrgentIdleHeal(in ScholarContext ctx) =>
        CanEvaluateIdleOgcdFallback(in ctx)
        && ctx.Heal
        && (ctx.Allies.LowestWithoutLivingDead is { Hp: <= 35 } || ctx.Allies.WalkingDead is not null);

    private static ResolverResult UrgentIdleHeal(in ScholarContext ctx) =>
        ScholarHealing.Ogcd(ctx.Frame, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs, ctx.IsSoilSettled) is { Outcome: ResolverOutcome.Execute } urgentIdleHeal
            ? ResolverResult.Execute(urgentIdleHeal.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : ResolverResult.NoDecision;

    private static ResolverResult HealEmergency(in ScholarContext ctx) =>
        ScholarHealing.Gcd(ctx.Frame, ctx.Allies, ctx.Gauge, emergencyOnly: true, ctx.Timeline, ctx.TimelineNowMs)
        ?? ResolverResult.NoDecision;

    private static ResolverResult SummonEosRule(in ScholarContext ctx) =>
        IsFairyMissing(ctx.Frame, ctx.Level, ctx.Gauge) && CanCast(ctx.Frame, SummonEos)
            ? IntentBuild.Gcd(SummonEos.Key, ActionTarget.Self)
            : ResolverResult.NoDecision;

    private static ResolverResult HealNormal(in ScholarContext ctx) =>
        ScholarHealing.Gcd(ctx.Frame, ctx.Allies, ctx.Gauge, emergencyOnly: false, ctx.Timeline, ctx.TimelineNowMs)
        ?? ResolverResult.NoDecision;

    private static ResolverResult DamageGcd(in ScholarContext ctx, out string? subRuleId) =>
        ScholarDamage.Gcd(
            ctx.Frame,
            ctx.Level,
            ctx.Gauge,
            ctx.Timeline,
            ctx.Tracker,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out subRuleId);

    private static ResolverResult IdleHealOgcd(in ScholarContext ctx) =>
        ScholarHealing.Ogcd(ctx.Frame, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs, ctx.IsSoilSettled) is { Outcome: ResolverOutcome.Execute } idleHeal
            ? ResolverResult.Execute(idleHeal.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : ResolverResult.NoDecision;

    private static ResolverResult IdleDissolveUnionOgcd(in ScholarContext ctx) =>
        ScholarHealing.TryDissolveFeyUnion(ctx.Frame, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs) is { Outcome: ResolverOutcome.Execute } dissolve
            ? ResolverResult.Execute(dissolve.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : ResolverResult.NoDecision;

    private static ResolverResult IdleAetherpactOgcd(in ScholarContext ctx) =>
        ScholarHealing.TryAetherpact(ctx.Frame, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs) is { Outcome: ResolverOutcome.Execute } aetherpact
            ? ResolverResult.Execute(aetherpact.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : ResolverResult.NoDecision;

    private static ResolverResult IdleDamageOgcd(in ScholarContext ctx, out string? subRuleId)
    {
        var rawResult = ScholarDamage.Ogcd(
            ctx.Frame,
            ctx.Level,
            ctx.Gauge,
            ctx.Allies,
            ctx.Heal,
            ctx.AetherflowReserveMode,
            ctx.Counters,
            ctx.Timeline,
            ctx.Tracker,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out var rawRuleId,
            ctx.AimedAt);
        var idleCandidate = rawResult.Outcome == ResolverOutcome.Execute
            ? ResolverResult.Execute(rawResult.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : rawResult;
        return AcrResolverRouter.FilterIdleOgcd(in idleCandidate, rawRuleId, out subRuleId);
    }
}
