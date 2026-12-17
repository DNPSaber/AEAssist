using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>白魔法师 GCD 顶层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class WhiteMageGcdRules
{
    private const string PlenaryHealRuleId = "whm.gcd.plenary-heal";
    private const string IdleHealRuleId = "whm.gcd.idle-heal";
    private const string DamageFallbackRuleId = "whm.gcd.damage";
    private const string IdleDamageFallbackRuleId = "whm.gcd.idle-damage";

    private static readonly PriorityRule<WhiteMageContext>[] HealAndCleanseRules =
    [
        new("whm.gcd.heal-emergency", HealEmergency),
        new("whm.gcd.esuna", Cleanse),
        new("whm.gcd.heal", HealNormal),
    ];

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<WhiteMageContext>[] Phases =
    [
        PriorityPhase<WhiteMageContext>.Table(guard: null, HealAndCleanseRules),
        PriorityPhase<WhiteMageContext>.SubChain(guard: null, DamageGcd, DamageFallbackRuleId),
        PriorityPhase<WhiteMageContext>.Rule(IdleHealRuleId, IdleHealOgcd, guard: CanSubmitIdleOgcd),
        PriorityPhase<WhiteMageContext>.SubChain(guard: CanSubmitIdleOgcd, IdleDamageOgcd, IdleDamageFallbackRuleId),
    ];

    public static ResolverResult Evaluate(in WhiteMageContext ctx, out string? matchedRuleId)
    {
        // 全大赦期间优先把群疗落在伤害之后，保留濒死目标和死而不僵队友的急救优先级。
        if (ctx.Heal
            && ctx.Allies.WalkingDead is null
            && ctx.Allies.LowestWithoutLivingDead is not { Hp: <= WhiteMageHealing.CriticalHp }
            && ctx.Healing.StackPlenary.GroupHeal(ctx.Frame, ctx.Allies) is { Outcome: not ResolverOutcome.NoDecision } groupHeal)
        {
            matchedRuleId = PlenaryHealRuleId;
            return groupHeal;
        }

        if (ctx.Frame.ExecutionWindow.CanSubmitOgcd
            && ctx.Healing.Ogcd(ctx.Frame, ctx.Allies, ctx.Heal, ctx.DelayCaress, ctx.Timeline, ctx.TimelineNowMs) is not null)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<WhiteMageContext>(Phases, in ctx, out matchedRuleId);
    }

    private static bool CanSubmitIdleOgcd(in WhiteMageContext ctx) =>
        ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false };

    private static ResolverResult HealEmergency(in WhiteMageContext ctx) =>
        ctx.Heal
            ? WhiteMageHealing.Gcd(ctx.Frame, ctx.Allies, ctx.Lilies, emergencyOnly: true, ctx.Timeline, ctx.TimelineNowMs) ?? ResolverResult.NoDecision
            : ResolverResult.NoDecision;

    private static ResolverResult Cleanse(in WhiteMageContext ctx) =>
        ctx.Esuna
            ? WhiteMageCleanse.Select(ctx.Frame, ctx.Allies) ?? ResolverResult.NoDecision
            : ResolverResult.NoDecision;

    private static ResolverResult HealNormal(in WhiteMageContext ctx) =>
        ctx.Heal
            ? WhiteMageHealing.Gcd(ctx.Frame, ctx.Allies, ctx.Lilies, emergencyOnly: false, ctx.Timeline, ctx.TimelineNowMs) ?? ResolverResult.NoDecision
            : ResolverResult.NoDecision;

    private static ResolverResult DamageGcd(in WhiteMageContext ctx, out string? subRuleId) =>
        WhiteMageDamage.Gcd(
            ctx.Frame,
            ctx.Level,
            ctx.Lilies,
            ctx.Timeline,
            ctx.TimelineNowMs,
            ctx.AllowLilyForDamage,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out subRuleId);

    private static ResolverResult IdleHealOgcd(in WhiteMageContext ctx)
    {
        var raw = ctx.Healing.Ogcd(ctx.Frame, ctx.Allies, ctx.Heal, ctx.DelayCaress, ctx.Timeline, ctx.TimelineNowMs);
        if (raw is not { Outcome: ResolverOutcome.Execute } idleHeal)
            return ResolverResult.NoDecision;

        var idle = ResolverResult.Execute(idleHeal.Intent with { AllowIdleOgcd = true });
        return AcrResolverRouter.FilterIdleOgcd(in idle, IdleHealRuleId, out _);
    }

    private static ResolverResult IdleDamageOgcd(in WhiteMageContext ctx, out string? subRuleId)
    {
        var raw = WhiteMageDamage.Ogcd(
            ctx.Frame,
            ctx.Level,
            ctx.Timeline,
            ctx.TimelineNowMs,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out var ogcdRuleId);
        var idle = raw.Outcome == ResolverOutcome.Execute
            ? ResolverResult.Execute(raw.Intent with { AllowIdleOgcd = true })
            : raw;
        return AcrResolverRouter.FilterIdleOgcd(in idle, ogcdRuleId, out subRuleId);
    }
}
