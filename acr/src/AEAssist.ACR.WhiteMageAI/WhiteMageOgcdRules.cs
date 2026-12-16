using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>白魔法师 oGCD 顶层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class WhiteMageOgcdRules
{
    private const string DamageFallbackRuleId = "whm.ogcd.damage";

    /// <summary>分层路由求值的静态 oGCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<WhiteMageContext>[] Phases =
    [
        PriorityPhase<WhiteMageContext>.Rule("whm.ogcd.heal", HealOgcd),
        PriorityPhase<WhiteMageContext>.SubChain(guard: null, DamageOgcd, DamageFallbackRuleId),
    ];

    public static ResolverResult Evaluate(in WhiteMageContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<WhiteMageContext>(Phases, in ctx, out matchedRuleId);

    private static ResolverResult HealOgcd(in WhiteMageContext ctx) =>
        ctx.Healing.Ogcd(ctx.Frame, ctx.Allies, ctx.Heal, ctx.DelayCaress, ctx.Timeline, ctx.TimelineNowMs)
        ?? ResolverResult.NoDecision;

    private static ResolverResult DamageOgcd(in WhiteMageContext ctx, out string? subRuleId) =>
        WhiteMageDamage.Ogcd(
            ctx.Frame,
            ctx.Level,
            ctx.Timeline,
            ctx.TimelineNowMs,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out subRuleId);
}
