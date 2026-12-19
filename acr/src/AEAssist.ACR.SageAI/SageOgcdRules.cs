using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者 oGCD 顶层分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class SageOgcdRules
{
    public static readonly PriorityPhase<SageContext>[] Phases =
    [
        PriorityPhase<SageContext>.Rule("sge.ogcd.heal", HealOgcd),
        PriorityPhase<SageContext>.SubChain(null, DamageOgcd, "sge.ogcd.damage"),
        PriorityPhase<SageContext>.Rule("sge.ogcd.addersgall", AddersgallOgcd),
    ];

    public static ResolverResult Evaluate(in SageContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<SageContext>(Phases, in ctx, out matchedRuleId);

    private static ResolverResult HealOgcd(in SageContext ctx) =>
        SageHealing.Ogcd(ctx.Frame, ctx.Level, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.AutoKardia, urgentOnly: false, ctx.Timeline, ctx.TimelineNowMs, ctx.DungeonSaveBurst, includeNonUrgentAddersgall: false)
        ?? ResolverResult.NoDecision;

    private static ResolverResult AddersgallOgcd(in SageContext ctx) =>
        SageHealing.OgcdAddersgallMaintenance(ctx.Frame, ctx.Level, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs, ctx.DungeonSaveBurst)
        ?? ResolverResult.NoDecision;

    private static ResolverResult DamageOgcd(in SageContext ctx, out string? subRuleId) =>
        SageDamage.Ogcd(
            ctx.Frame,
            ctx.Level,
            ctx.Timeline,
            ctx.Tracker,
            ctx.DungeonSaveBurst,
            ctx.Potion,
            out subRuleId,
            ctx.AimedAt);
}
