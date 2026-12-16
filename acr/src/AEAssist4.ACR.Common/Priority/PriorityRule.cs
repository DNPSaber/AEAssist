using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>纯优先级规则求值委托；支持 <c>ref struct</c> 帧上下文以实现零堆分配热路径。</summary>
public delegate ResolverResult PriorityRuleEvaluator<TContext>(in TContext context)
    where TContext : allows ref struct;

/// <summary>单条命名优先级规则：稳定的诊断规则标识与无捕获求值委托。</summary>
public readonly record struct PriorityRule<TContext>(
    string Id,
    PriorityRuleEvaluator<TContext> Evaluate)
    where TContext : allows ref struct;

/// <summary>自顶向下顺序求值的零分配优先级链执行器。</summary>
public static class PriorityChain
{
    /// <summary>
    /// 按声明顺序依次求值 <paramref name="rules"/>；首个返回非 <see cref="ResolverOutcome.NoDecision"/>
    /// 结果的规则立即胜出，输出其 <paramref name="matchedRuleId"/>。全部未命中时返回 <see cref="ResolverResult.NoDecision"/>。
    /// </summary>
    public static ResolverResult Evaluate<TContext>(
        ReadOnlySpan<PriorityRule<TContext>> rules,
        in TContext context,
        out string? matchedRuleId)
        where TContext : allows ref struct
    {
        for (var index = 0; index < rules.Length; index++)
        {
            ref readonly var rule = ref rules[index];
            var result = rule.Evaluate(in context);
            if (result.Outcome == ResolverOutcome.NoDecision)
                continue;

            matchedRuleId = rule.Id;
            return result;
        }

        matchedRuleId = null;
        return ResolverResult.NoDecision;
    }

    /// <summary>
    /// 按声明顺序依次求值分层阶段 <paramref name="phases"/>；守卫为 <c>null</c> 或返回 <c>true</c> 时进入对应阶段，
    /// 首个返回非 <see cref="ResolverOutcome.NoDecision"/> 结果的节点立即胜出并输出对应 <paramref name="matchedRuleId"/>。
    /// 全部未命中时返回 <see cref="ResolverResult.NoDecision"/>。
    /// </summary>
    public static ResolverResult EvaluatePhases<TContext>(
        ReadOnlySpan<PriorityPhase<TContext>> phases,
        in TContext context,
        out string? matchedRuleId)
        where TContext : allows ref struct
    {
        for (var index = 0; index < phases.Length; index++)
        {
            ref readonly var phase = ref phases[index];
            if (phase.TryEvaluate(in context, out var result, out matchedRuleId))
                return result;
        }

        matchedRuleId = null;
        return ResolverResult.NoDecision;
    }
}
