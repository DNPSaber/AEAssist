using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 面向治疗职业的零分配前瞻威胁查询：合并 <see cref="AcrTimelineView"/> 机制事件与当前帧敌方实时读条，
/// 统一识别即将落地的全屏/多段/流血伤害以及指向坦克的死刑读条。
/// </summary>
public static class HealerThreatQuery
{
    private const long LiveImpactMarginMs = 650;

    /// <summary>
    /// 检测在 <paramref name="withinMs"/> 毫秒内是否即将落地团队伤害（含时间轴预测与实时敌方读条）。
    /// </summary>
    public static bool HasIncomingPartyDamage(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        out long soonestImpactInMs,
        out TimelineEncounterEventKind kind,
        out TimelineEventSeverity severity,
        TimelineEventSeverity minSeverity = TimelineEventSeverity.Low)
    {
        var damage = NextPartyDamage(frame, timeline, timelineNowMs, withinMs, out soonestImpactInMs, minSeverity);
        kind = damage?.Kind ?? TimelineEncounterEventKind.Raidwide;
        severity = damage?.Severity ?? TimelineEventSeverity.Low;
        return damage is not null;
    }

    /// <summary>返回最早落地的团伤定义及其实际剩余时间，保留用于关联减伤请求的敌方动作 ID。</summary>
    public static TimelineEncounterEvent? NextPartyDamage(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        out long soonestImpactInMs,
        TimelineEventSeverity minSeverity = TimelineEventSeverity.Low) =>
        NextPartyDamage(frame, timeline, timelineNowMs, withinMs, out soonestImpactInMs, minSeverity, LiveImpactMarginMs);

    /// <summary>按指定施放提前量查询团伤。保留治疗资源时传 0，覆盖已来不及插入减伤的读条末段。</summary>
    public static TimelineEncounterEvent? NextPartyDamage(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        out long soonestImpactInMs,
        TimelineEventSeverity minSeverity,
        long minLeadMs)
    {
        soonestImpactInMs = long.MaxValue;
        if (timeline is null)
            return null;

        var tlRemain = timeline.NextEncounterEventInMs(
            timelineNowMs,
            TimelineEventKindMask.PartyDamage,
            out var tlEvent,
            minSeverity);

        var tlSupersededByLiveCast = false;
        TimelineEncounterEvent? bestLiveEvent = null;
        var bestLiveRemain = long.MaxValue;

        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is not
                {
                    ObjectId: > 0,
                    Category: CombatEntityCategory.Hostile,
                    IsHostile: true,
                    IsDead: false,
                    IsDummy: not true,
                    IsCasting: true,
                    CastActionId: > 0 and var actionId,
                    CastRemainingMs: > 0 and var castRemain
                })
            {
                continue;
            }

            TimelineEncounterEvent? castEvent;
            if (tlEvent is not null && tlEvent.MatchesActionId(actionId))
            {
                tlSupersededByLiveCast = true;
                castEvent = tlEvent;
            }
            else if (!timeline.TryMatchCastEvent(actionId, out castEvent) || castEvent is null)
            {
                continue;
            }

            if (castEvent.Severity < minSeverity)
                continue;

            if (castEvent.Kind is not (TimelineEncounterEventKind.Raidwide
                or TimelineEncounterEventKind.MultiHit
                or TimelineEncounterEventKind.Bleed
                or TimelineEncounterEventKind.Stack
                or TimelineEncounterEventKind.Spread))
            {
                continue;
            }

            if (castRemain > minLeadMs && castRemain <= withinMs && castRemain < bestLiveRemain)
            {
                bestLiveRemain = castRemain;
                bestLiveEvent = castEvent;
            }
        }

        var next = bestLiveEvent;
        soonestImpactInMs = bestLiveRemain;

        if (!tlSupersededByLiveCast
            && tlEvent is not null
            && tlRemain >= minLeadMs
            && tlRemain <= withinMs
            && tlRemain < soonestImpactInMs)
        {
            soonestImpactInMs = tlRemain;
            next = tlEvent;
        }

        return next;
    }

    /// <summary>
    /// 检测在 <paramref name="withinMs"/> 毫秒内是否存在指向可达小队坦克的死刑读条或时间轴死刑事件。
    /// </summary>
    public static bool TryFindIncomingTankBuster(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        float healRangeYalms,
        out ulong targetObjectId,
        out long impactInMs,
        out TimelineDamageType damageType) =>
        TryFindIncomingTankBuster(frame, timeline, timelineNowMs, withinMs, healRangeYalms,
            out targetObjectId, out impactInMs, out damageType, LiveImpactMarginMs);

    /// <summary>按指定施放提前量查询死刑。保留治疗资源时传 0，直至伤害落地。</summary>
    public static bool TryFindIncomingTankBuster(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        float healRangeYalms,
        out ulong targetObjectId,
        out long impactInMs,
        out TimelineDamageType damageType,
        long minLeadMs)
    {
        targetObjectId = 0;
        impactInMs = long.MaxValue;
        damageType = TimelineDamageType.Unknown;

        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is not
                {
                    ObjectId: > 0,
                    Category: CombatEntityCategory.Hostile,
                    IsHostile: true,
                    IsDead: false,
                    IsDummy: not true,
                    IsCasting: true,
                    CastActionId: > 0 and var actionId,
                    CastRemainingMs: > 0 and var castRemain
                }
                || castRemain <= minLeadMs
                || castRemain > withinMs)
            {
                continue;
            }

            var matched = timeline is not null && timeline.TryMatchCastEvent(actionId, out var castEvent) ? castEvent : null;
            if (matched is not null && matched.Kind != TimelineEncounterEventKind.TankBuster)
                continue;

            ulong? candidateTank = null;
            if (enemy.CastTargetObjectId is > 0 and var castTarget
                && castTarget != enemy.ObjectId
                && IsReachableTank(frame, castTarget, healRangeYalms))
            {
                if (matched is not null || (enemy.IsBoss == true && enemy.IsCastInterruptible != true))
                    candidateTank = castTarget;
            }
            else if (matched is not null
                && enemy.IsBoss == true
                && enemy.CurrentTargetObjectId is > 0 and var aggroTarget
                && IsReachableTank(frame, aggroTarget, healRangeYalms))
            {
                candidateTank = aggroTarget;
            }

            if (candidateTank is { } tankId && castRemain < impactInMs)
            {
                targetObjectId = tankId;
                impactInMs = castRemain;
                damageType = matched?.DamageType ?? TimelineDamageType.Unknown;
            }
        }

        if (targetObjectId != 0 || timeline is null)
            return targetObjectId != 0;

        var tlRemain = timeline.NextEncounterEventInMs(
            timelineNowMs,
            TimelineEventKindMask.TankBuster,
            out var tlEvent,
            TimelineEventSeverity.Medium);
        if (tlEvent is null || tlRemain > withinMs || tlRemain < minLeadMs)
            return false;

        var fallbackTank = FindPrimaryTank(frame, healRangeYalms);
        if (fallbackTank == 0)
            return false;

        targetObjectId = fallbackTank;
        impactInMs = tlRemain;
        damageType = tlEvent.DamageType;
        return true;
    }

    private static bool IsReachableTank(ICombatFrame frame, ulong objectId, float healRangeYalms)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == objectId && member.Role == JobRole.Tank)
                return PartyQuery.IsAllyReachable(frame, member, healRangeYalms);
        }

        return false;
    }

    private static ulong FindPrimaryTank(ICombatFrame frame, float healRangeYalms)
    {
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is { IsHostile: true, IsDead: false, IsBoss: true, CurrentTargetObjectId: > 0 and var aggro }
                && IsReachableTank(frame, aggro, healRangeYalms))
            {
                return aggro;
            }
        }

        ulong lowestId = 0;
        var lowestHp = int.MaxValue;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.Role != JobRole.Tank || !PartyQuery.IsAllyReachable(frame, member, healRangeYalms))
                continue;
            var hp = FrameQuery.HpPercent(member) ?? 100;
            if (hp < lowestHp)
            {
                lowestHp = hp;
                lowestId = member.ObjectId;
            }
        }

        return lowestId;
    }
}
