using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>占星术士 GCD 顶层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class AstrologianGcdRules
{
    private const string HealRuleId = "ast.gcd.heal";
    private const string HealEmergencyRuleId = "ast.gcd.heal-emergency";

    internal static bool IsSupportRule(string rule) =>
        rule is HealRuleId or HealEmergencyRuleId;

    private const long PrePullLeadMs = 1_500;
    private const string PrePullRuleId = "ast.gcd.pre-pull";
    private const string ChannelHoldRuleId = "ast.gcd.channel-hold";
    private const string IdleHealRuleId = "ast.gcd.idle-heal";
    private const string DamageFallbackRuleId = "ast.gcd.damage";
    private const string IdleDamageFallbackRuleId = "ast.gcd.idle-damage";

    private static readonly PriorityRule<AstrologianContext>[] HealRules =
    [
        new(HealEmergencyRuleId, HealEmergency),
        new(HealRuleId, HealNormal),
    ];

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<AstrologianContext>[] Phases =
    [
        PriorityPhase<AstrologianContext>.Rule(PrePullRuleId, PrePull, guard: CanEvaluatePrePull),
        PriorityPhase<AstrologianContext>.Table(guard: null, HealRules),
        PriorityPhase<AstrologianContext>.SubChain(guard: null, DamageGcd, DamageFallbackRuleId),
        PriorityPhase<AstrologianContext>.Rule(IdleHealRuleId, IdleHealOgcd, guard: CanSubmitIdleOgcd),
        PriorityPhase<AstrologianContext>.SubChain(guard: CanSubmitIdleOgcd, IdleDamageOgcd, IdleDamageFallbackRuleId),
    ];

    public static ResolverResult Evaluate(in AstrologianContext ctx, out string? matchedRuleId)
    {
        if (AstrologianPolicy.IsCollectiveUnconsciousPending(ctx.Frame))
        {
            matchedRuleId = ChannelHoldRuleId;
            return ResolverResult.StopLane;
        }

        if (CanEvaluatePrePull(in ctx))
            return PriorityChain.EvaluatePhases<AstrologianContext>(Phases, in ctx, out matchedRuleId);

        if (ctx.Frame.ExecutionWindow.CanSubmitOgcd
            && AstrologianHealing.Ogcd(ctx.Frame, ctx.Allies, ctx.Heal, ctx.Star, ctx.Timeline, ctx.TimelineNowMs, ctx.HoldDungeonBurst) is not null)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<AstrologianContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool CanEvaluatePrePull(in AstrologianContext ctx) =>
        ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0 && ctx.Frame.Encounter.InCombat != true;

    private static ResolverResult PrePull(in AstrologianContext ctx)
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

    private static bool CanSubmitIdleOgcd(in AstrologianContext ctx) =>
        ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false };

    private static ResolverResult HealEmergency(in AstrologianContext ctx) =>
        ctx.Heal
            ? AstrologianHealing.Gcd(ctx.Frame, ctx.Allies, emergencyOnly: true, ctx.Timeline, ctx.TimelineNowMs) ?? ResolverResult.NoDecision
            : ResolverResult.NoDecision;

    private static ResolverResult HealNormal(in AstrologianContext ctx) =>
        ctx.Heal
            ? AstrologianHealing.Gcd(ctx.Frame, ctx.Allies, emergencyOnly: false, ctx.Timeline, ctx.TimelineNowMs) ?? ResolverResult.NoDecision
            : ResolverResult.NoDecision;

    private static ResolverResult DamageGcd(in AstrologianContext ctx, out string? subRuleId) =>
        AstrologianDamage.Gcd(
            ctx.Frame,
            ctx.Level,
            ctx.Timeline,
            ctx.Tracker,
            ctx.SaveDungeonBurst,
            out subRuleId,
            ctx.AimedAt);

    private static ResolverResult IdleHealOgcd(in AstrologianContext ctx)
    {
        var raw = AstrologianHealing.Ogcd(
            ctx.Frame,
            ctx.Allies,
            ctx.Heal,
            ctx.Star,
            ctx.Timeline,
            ctx.TimelineNowMs,
            ctx.HoldDungeonBurst)
            ?? AstrologianHealing.OgcdSupportCards(ctx.Frame, ctx.Allies, ctx.Heal);
        if (raw is not { Outcome: ResolverOutcome.Execute } idleHeal)
            return ResolverResult.NoDecision;

        var idle = ResolverResult.Execute(idleHeal.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        return AcrResolverRouter.FilterIdleOgcd(in idle, IdleHealRuleId, out _);
    }

    private static ResolverResult IdleDamageOgcd(in AstrologianContext ctx, out string? subRuleId)
    {
        var raw = AstrologianDamage.Ogcd(
            ctx.Frame,
            ctx.Star,
            ctx.Level,
            ctx.Timeline,
            ctx.Tracker,
            ctx.SaveDungeonBurst,
            ctx.Potion,
            out var ogcdRuleId);
        var idle = raw.Outcome == ResolverOutcome.Execute
            ? ResolverResult.Execute(raw.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : raw;
        return AcrResolverRouter.FilterIdleOgcd(in idle, ogcdRuleId, out subRuleId);
    }
}
