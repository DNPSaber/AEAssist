using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>占星术士 oGCD 顶层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class AstrologianOgcdRules
{
    private const string DamageFallbackRuleId = "ast.ogcd.damage";

    /// <summary>分层路由求值的静态 oGCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<AstrologianContext>[] Phases =
    [
        PriorityPhase<AstrologianContext>.Rule("ast.ogcd.channel-hold", ChannelHold),
        PriorityPhase<AstrologianContext>.Rule("ast.ogcd.heal", HealOgcd),
        PriorityPhase<AstrologianContext>.SubChain(guard: null, DamageOgcd, DamageFallbackRuleId),
    ];

    public static ResolverResult Evaluate(in AstrologianContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<AstrologianContext>(Phases, in ctx, out matchedRuleId);

    private static ResolverResult ChannelHold(in AstrologianContext ctx) =>
        ChannelGuard.HoldIfChannelingOrStarting(ctx.Frame, ChannelGuard.AstrologianCollectiveUnconsciousStatus, CollectiveUnconscious.Key)
        ?? ResolverResult.NoDecision;

    private static ResolverResult HealOgcd(in AstrologianContext ctx) =>
        AstrologianHealing.Ogcd(ctx.Frame, ctx.Allies, ctx.Heal, ctx.Star, ctx.Timeline, ctx.TimelineNowMs, ctx.HoldDungeonBurst)
        ?? ResolverResult.NoDecision;

    private static ResolverResult DamageOgcd(in AstrologianContext ctx, out string? subRuleId) =>
        AstrologianDamage.Ogcd(
            ctx.Frame,
            ctx.Star,
            ctx.Level,
            ctx.Timeline,
            ctx.Tracker,
            ctx.SaveDungeonBurst,
            ctx.Potion,
            out subRuleId,
            ctx.AimedAt);
}
