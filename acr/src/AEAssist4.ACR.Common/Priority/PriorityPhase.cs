using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>分层阶段守卫委托；支持 <c>ref struct</c> 帧上下文以实现零堆分配热路径。</summary>
public delegate bool PriorityPhaseGuard<TContext>(in TContext context)
    where TContext : allows ref struct;

/// <summary>子优先级链求值委托；支持 <c>ref struct</c> 帧上下文并输出命中的规则标识。</summary>
public delegate ResolverResult PrioritySubChainEvaluator<TContext>(
    in TContext context,
    out string? matchedRuleId)
    where TContext : allows ref struct;

/// <summary>
/// 分层模态规则路由节点：可为带守卫的规则表（<see cref="Table"/>）、子优先级链（<see cref="SubChain"/>）
/// 或单条命名规则（<see cref="Rule"/>），用于零堆分配地组合多阶段决策树。
/// </summary>
public readonly struct PriorityPhase<TContext>
    where TContext : allows ref struct
{
    private enum PhaseKind : byte
    {
        None = 0,
        Table = 1,
        SubChain = 2,
        Rule = 3,
    }

    private readonly PhaseKind _kind;
    private readonly PriorityPhaseGuard<TContext>? _guard;
    private readonly PriorityRule<TContext>[]? _rules;
    private readonly PrioritySubChainEvaluator<TContext>? _subChain;
    private readonly PriorityRuleEvaluator<TContext>? _rule;
    private readonly string? _ruleId;

    private PriorityPhase(
        PhaseKind kind,
        PriorityPhaseGuard<TContext>? guard,
        PriorityRule<TContext>[]? rules,
        PrioritySubChainEvaluator<TContext>? subChain,
        PriorityRuleEvaluator<TContext>? rule,
        string? ruleId)
    {
        _kind = kind;
        _guard = guard;
        _rules = rules;
        _subChain = subChain;
        _rule = rule;
        _ruleId = ruleId;
    }

    /// <summary>创建受可选守卫保护的规则表阶段。</summary>
    public static PriorityPhase<TContext> Table(
        PriorityPhaseGuard<TContext>? guard,
        PriorityRule<TContext>[] rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return new PriorityPhase<TContext>(PhaseKind.Table, guard, rules, null, null, null);
    }

    /// <summary>创建受可选守卫保护的子优先级链阶段；子链未提供规则标识时回退至 <paramref name="fallbackRuleId"/>。</summary>
    public static PriorityPhase<TContext> SubChain(
        PriorityPhaseGuard<TContext>? guard,
        PrioritySubChainEvaluator<TContext> evaluator,
        string? fallbackRuleId = null)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        return new PriorityPhase<TContext>(PhaseKind.SubChain, guard, null, evaluator, null, fallbackRuleId);
    }

    /// <summary>创建受可选守卫保护的单条命名规则阶段。</summary>
    public static PriorityPhase<TContext> Rule(
        string id,
        PriorityRuleEvaluator<TContext> evaluate,
        PriorityPhaseGuard<TContext>? guard = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(evaluate);
        return new PriorityPhase<TContext>(PhaseKind.Rule, guard, null, null, evaluate, id);
    }

    internal bool TryEvaluate(
        in TContext context,
        out ResolverResult result,
        out string? matchedRuleId)
    {
        if (_guard is not null && !_guard(in context))
        {
            result = ResolverResult.NoDecision;
            matchedRuleId = null;
            return false;
        }

        switch (_kind)
        {
            case PhaseKind.Table when _rules is not null:
                result = PriorityChain.Evaluate(_rules, in context, out matchedRuleId);
                return result.Outcome != ResolverOutcome.NoDecision;

            case PhaseKind.SubChain when _subChain is not null:
                result = _subChain(in context, out var subRuleId);
                if (result.Outcome == ResolverOutcome.NoDecision)
                {
                    matchedRuleId = null;
                    return false;
                }

                matchedRuleId = string.IsNullOrEmpty(subRuleId) ? _ruleId : subRuleId;
                return true;

            case PhaseKind.Rule when _rule is not null:
                result = _rule(in context);
                if (result.Outcome == ResolverOutcome.NoDecision)
                {
                    matchedRuleId = null;
                    return false;
                }

                matchedRuleId = _ruleId;
                return true;

            default:
                result = ResolverResult.NoDecision;
                matchedRuleId = null;
                return false;
        }
    }
}
