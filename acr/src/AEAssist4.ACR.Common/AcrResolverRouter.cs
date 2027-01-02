using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>ACR 公共决策路由与空闲能力技适配辅助。</summary>
public static class AcrResolverRouter
{
    /// <summary>
    /// 过滤空闲 oGCD 决策：仅当结果为 <see cref="ResolverOutcome.Execute"/> 且意图声明
    /// <see cref="ActionIntent.OgcdWeavePolicy"/> 时保留并透传 <paramref name="ogcdRuleId"/>，
    /// 否则归零为 <see cref="ResolverResult.NoDecision"/> 并清空 <paramref name="matchedRuleId"/>。
    /// </summary>
    public static ResolverResult FilterIdleOgcd(
        in ResolverResult ogcdResult,
        string? ogcdRuleId,
        out string? matchedRuleId)
    {
        if (ogcdResult.Outcome == ResolverOutcome.Execute && ogcdResult.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle)
        {
            matchedRuleId = ogcdRuleId;
            return ogcdResult;
        }

        matchedRuleId = null;
        return ResolverResult.NoDecision;
    }
}
