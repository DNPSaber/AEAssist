using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace StarterAcr;

/// <summary>示例循环 oGCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class StarterOgcdRules
{
    private const int SecondWindHpThresholdPercent = 50;

    private static readonly PriorityPhase<StarterContext>[] Phases =
    [
        PriorityPhase<StarterContext>.Rule(
            "starter.ogcd.second-wind",
            OgcdSecondWind,
            guard: NeedSecondWind),
    ];

    /// <summary>按分层优先级链评估 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in StarterContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static bool NeedSecondWind(in StarterContext ctx) =>
        FrameQuery.HpPercent(ctx.Frame.Player) is <= SecondWindHpThresholdPercent;

    private static ResolverResult OgcdSecondWind(in StarterContext ctx)
    {
        var state = FrameQuery.Action(ctx.Frame, StarterPackage.SecondWind.Key);
        return ActionReadyQuery.TryReadyResolved(state, StarterPackage.SecondWind, ctx.Frame.AoeDisabled, out _)
            ? IntentBuild.Ogcd(StarterPackage.SecondWind.Key, target: ActionTarget.Self)
            : ResolverResult.NoDecision;
    }
}
