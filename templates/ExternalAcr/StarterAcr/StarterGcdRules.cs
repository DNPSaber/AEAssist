using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace StarterAcr;

/// <summary>示例循环 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class StarterGcdRules
{
    private static readonly PriorityRule<StarterContext>[] FillerRules =
    [
        new("starter.gcd.heavy-shot", GcdHeavyShot),
    ];

    private static readonly PriorityPhase<StarterContext>[] Phases =
    [
        PriorityPhase<StarterContext>.Rule("starter.gcd.burst-shot", GcdBurstShot, guard: CanUseBurstShot),
        PriorityPhase<StarterContext>.Table(guard: null, FillerRules),
    ];

    /// <summary>按分层优先级链评估 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in StarterContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static bool CanUseBurstShot(in StarterContext ctx) =>
        StarterPackage.TryReadyOnTarget(ctx.Frame, StarterPackage.BurstShot, ctx.NativeTargetObjectId);

    private static ResolverResult GcdBurstShot(in StarterContext ctx) =>
        IntentBuild.Gcd(StarterPackage.BurstShot.Key, ctx.ActionTarget);

    private static ResolverResult GcdHeavyShot(in StarterContext ctx) =>
        StarterPackage.TryReadyOnTarget(ctx.Frame, StarterPackage.HeavyShot, ctx.NativeTargetObjectId)
            ? IntentBuild.Gcd(StarterPackage.HeavyShot.Key, ctx.ActionTarget)
            : ResolverResult.NoDecision;
}
