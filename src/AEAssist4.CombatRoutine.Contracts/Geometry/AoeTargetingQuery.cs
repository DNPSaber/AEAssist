namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>用预先过滤的实体计算一发AoE的威力，不重新遍历游戏对象或排序。</summary>
public static class AoeTargetingQuery
{
    /// <summary>计算一发AoE的收益；命中副本排除的敌人、主目标不在范围内或不足两个目标时不产生建议。</summary>
    public static AoeTargetingDecision Score<TFrame, TShape>(in TFrame frame, in AoeTargetingContext targets,
        in AoeTargetCandidate primary, ActionCatalogKey actionKey, in TShape shape, in AoeTargetDamage damage)
        where TFrame : ICombatFrame where TShape : struct, IAoeShape
    {
        if (!shape.Contains(primary.Entity) || !double.IsFinite(damage.PrimaryPotency) || !double.IsFinite(damage.SecondaryPotency)
            || damage.PrimaryPotency < 0 || damage.SecondaryPotency < 0)
            return default;
        foreach (ref readonly var excluded in targets.ExcludedEnemies.Span)
            if (shape.Contains(excluded))
                return default;

        var hits = 0;
        var potency = 0d;
        var primaryHit = false;
        foreach (ref readonly var enemy in targets.Enemies.Span)
        {
            if (!shape.Contains(enemy))
                continue;
            hits++;
            primaryHit |= enemy.ObjectId == primary.Entity.ObjectId;
            potency += enemy.ObjectId == primary.Entity.ObjectId ? damage.PrimaryPotency : damage.SecondaryPotency;
            if (damage.DotStatusId == 0 || damage.DotDurationMs <= 0 || damage.DotTickMs <= 0 || damage.DotPotency <= 0)
                continue;
            var remaining = Math.Clamp(FrameQuery.OwnedStatusRemaining(frame, enemy.ObjectId, damage.DotStatusId) ?? 0, 0, damage.DotDurationMs);
            potency += (damage.DotDurationMs - remaining) / (double)damage.DotTickMs * damage.DotPotency;
        }
        var decision = new AoeTargetingDecision(primary.Entity.ObjectId, actionKey, potency, hits);
        return primaryHit && decision.IsValid ? decision : default;
    }

    /// <summary>收益相同时保留当前目标，再按用户优先级和实体 ID 决胜。</summary>
    public static bool IsBetter(in AoeTargetingDecision candidate, in AoeTargetCandidate target,
        in AoeTargetingDecision incumbent, double incumbentPriority, ulong? currentTargetObjectId)
    {
        if (!candidate.IsValid || !double.IsFinite(candidate.EstimatedPotency)) return false;
        if (!incumbent.IsValid || !double.IsFinite(incumbent.EstimatedPotency)) return true;
        if (candidate.EstimatedPotency != incumbent.EstimatedPotency)
            return candidate.EstimatedPotency > incumbent.EstimatedPotency;
        if (candidate.ObjectId == currentTargetObjectId || incumbent.ObjectId == currentTargetObjectId)
            return candidate.ObjectId == currentTargetObjectId;

        var candidateFinite = double.IsFinite(target.PriorityScore);
        var incumbentFinite = double.IsFinite(incumbentPriority);
        if (candidateFinite != incumbentFinite)
            return candidateFinite;
        if (candidateFinite && target.PriorityScore != incumbentPriority)
            return target.PriorityScore > incumbentPriority;
        return candidate.ObjectId < incumbent.ObjectId;
    }
}
