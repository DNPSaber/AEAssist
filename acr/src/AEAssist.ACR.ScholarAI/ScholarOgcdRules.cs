using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者 oGCD 顶层分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class ScholarOgcdRules
{
    public static readonly PriorityPhase<ScholarContext>[] Phases =
    [
        PriorityPhase<ScholarContext>.Rule("sch.ogcd.heal", HealOgcd),
        PriorityPhase<ScholarContext>.Rule("sch.ogcd.dissolve-union", DissolveUnionOgcd),
        PriorityPhase<ScholarContext>.SubChain(null, DamageOgcd, "sch.ogcd.damage"),
        PriorityPhase<ScholarContext>.Rule("sch.ogcd.aetherpact", AetherpactOgcd),
    ];

    public static ResolverResult Evaluate(in ScholarContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<ScholarContext>(Phases, in ctx, out matchedRuleId);

    private static ResolverResult HealOgcd(in ScholarContext ctx) =>
        ScholarHealing.Ogcd(ctx.Frame, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs, ctx.IsSoilSettled)
        ?? ResolverResult.NoDecision;

    private static ResolverResult DissolveUnionOgcd(in ScholarContext ctx) =>
        ScholarHealing.TryDissolveFeyUnion(ctx.Frame, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs)
        ?? ResolverResult.NoDecision;

    private static ResolverResult AetherpactOgcd(in ScholarContext ctx) =>
        ScholarHealing.TryAetherpact(ctx.Frame, ctx.Allies, ctx.Gauge, ctx.Heal, ctx.Timeline, ctx.TimelineNowMs)
        ?? ResolverResult.NoDecision;

    private static ResolverResult DamageOgcd(in ScholarContext ctx, out string? subRuleId) =>
        ScholarDamage.Ogcd(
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
            out subRuleId,
            ctx.AimedAt);
}
