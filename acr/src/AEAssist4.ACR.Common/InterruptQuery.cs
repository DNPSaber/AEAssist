using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>可打断读条目标扫描与自动打断意图构造（零堆分配）。</summary>
public static class InterruptQuery
{
    /// <summary>
    /// 扫描周围进战可打断读条的已准入敌对目标：优先当前硬目标，其次选剩余读条最短者（并列取较小 ObjectId）。
    /// </summary>
    public static ResolverResult? TryInterrupt(
        ICombatFrame frame,
        in ActionCatalogEntry interruptAction,
        float maxRangeYalms,
        long maxRemainingMs = long.MaxValue)
    {
        if (frame.Encounter.InCombat != true || !ActionReadyQuery.IsOffCooldownForCommand(frame, interruptAction))
            return null;

        var currentTargetId = frame.CurrentTarget.ObjectId ?? 0UL;
        var bestId = 0UL;
        var bestIsCurrent = false;
        var bestRemainingMs = long.MaxValue;

        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is not
                {
                    ObjectId: > 0,
                    IsHostile: true,
                    IsTargetable: true,
                    IsDead: false,
                    InCombat: true,
                    IsCasting: true,
                    IsCastInterruptible: true,
                    CastActionId: > 0,
                    CastRemainingMs: > 0 and var remaining
                }
                || remaining > maxRemainingMs
                || TargetSelection.Admit(frame, enemy.ObjectId) != TargetAdmission.Admitted
                || !TargetQuery.CanReach(frame, interruptAction.Key, in enemy, maxRangeYalms))
            {
                continue;
            }

            var isCurrent = currentTargetId != 0 && enemy.ObjectId == currentTargetId;
            var better = bestId == 0
                || (isCurrent && !bestIsCurrent)
                || (isCurrent == bestIsCurrent
                    && (remaining < bestRemainingMs || (remaining == bestRemainingMs && enemy.ObjectId < bestId)));

            if (!better)
                continue;

            bestId = enemy.ObjectId;
            bestIsCurrent = isCurrent;
            bestRemainingMs = remaining;
        }

        if (bestId == 0)
            return null;

        var intent = IntentBuild.Ogcd(interruptAction.Key, target: ActionTarget.ForObjectId(bestId)).Intent;
        return ResolverResult.Execute(intent with { AllowInvincibleTarget = true });
    }

    /// <summary>查询小队内是否存在任意一名打断技能已就绪的存活成员。</summary>
    public static bool AnyPartyInterruptReady(ICombatFrame frame) => frame.AnyPartyInterruptReady;

    /// <summary>读取遭遇战下一次打断窗口剩余毫秒；无提示时返回 null。</summary>
    public static long? NextInterruptInMs(ICombatFrame frame) => EncounterCombatHints.From(frame).NextInterruptInMs;
}
