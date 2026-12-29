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
    /// 检测在 <paramref name="withinMs"/> 毫秒内是否即将落地团队伤害（含时间轴预测与实时敌方读条），
    /// 并排除最后 650ms 施放提前量（<see cref="LiveImpactMarginMs"/>），仅供减伤/护盾/预铺判断。
    /// 若需在伤害实际落地前保留资源或避免提前引爆/解除已有增益，请改用 <see cref="HasActivePartyDamageUntilImpact"/>。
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

    /// <summary>
    /// 检测在 <paramref name="withinMs"/> 毫秒内是否存在尚未落地的团队伤害（覆盖至伤害落地 0ms，不排除最后 650ms）。
    /// 适用于保留治疗资源、延后引爆大宇宙/巨星/礼仪之铃或保护转化前仙灵等不可提前释放的判定。
    /// </summary>
    public static bool HasActivePartyDamageUntilImpact(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        out long soonestImpactInMs,
        out TimelineEncounterEventKind kind,
        out TimelineEventSeverity severity,
        TimelineEventSeverity minSeverity = TimelineEventSeverity.Low)
    {
        var damage = NextActivePartyDamageUntilImpact(frame, timeline, timelineNowMs, withinMs, out soonestImpactInMs, minSeverity);
        kind = damage?.Kind ?? TimelineEncounterEventKind.Raidwide;
        severity = damage?.Severity ?? TimelineEventSeverity.Low;
        return damage is not null;
    }

    /// <summary>
    /// 返回最早落地且尚来得及插入减伤/预铺的团伤定义及其剩余时间（排除最后 650ms <see cref="LiveImpactMarginMs"/>）。
    /// 若需持续追踪直至伤害落地（0ms），请改用 <see cref="NextActivePartyDamageUntilImpact"/>。
    /// </summary>
    public static TimelineEncounterEvent? NextPartyDamage(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        out long soonestImpactInMs,
        TimelineEventSeverity minSeverity = TimelineEventSeverity.Low) =>
        NextPartyDamage(frame, timeline, timelineNowMs, withinMs, out soonestImpactInMs, minSeverity, LiveImpactMarginMs);

    /// <summary>
    /// 返回最早落地且尚未结束读条的团伤定义及其剩余时间（覆盖至伤害落地 0ms，不排除最后 650ms）。
    /// 适用于保留治疗资源与防止读条末段误引爆/误解除已有治疗增益。
    /// </summary>
    public static TimelineEncounterEvent? NextActivePartyDamageUntilImpact(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        out long soonestImpactInMs,
        TimelineEventSeverity minSeverity = TimelineEventSeverity.Low) =>
        NextPartyDamage(frame, timeline, timelineNowMs, withinMs, out soonestImpactInMs, minSeverity, minLeadMs: 0);

    /// <summary>
    /// 按自定义施放提前量查询团伤。减伤/预铺优先调用默认 650ms 提前量的重载；
    /// 持续保留至伤害落地请优先调用语义更明确的 <see cref="NextActivePartyDamageUntilImpact"/>。
    /// </summary>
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

        var hasMatchingCast = false;
        TimelineEncounterEvent? bestLiveEvent = null;
        var bestLiveRemain = long.MaxValue;

        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (!AcrTimelineView.TryReadHostileCast(in enemy, out var actionId, out var castRemain))
                continue;

            TimelineEncounterEvent? castEvent;
            if (tlEvent is not null && tlEvent.MatchesActionId(actionId))
            {
                hasMatchingCast = true;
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

        // 实际读条沿用匹配事件的信息，其他预告独立判断。
        if ((hasMatchingCast || tlRemain < minLeadMs) && tlRemain <= withinMs && tlRemain < soonestImpactInMs)
            tlRemain = timeline.NextEncounterEventInMs(
                timelineNowMs, TimelineEventKindMask.PartyDamage, out tlEvent, minSeverity, frame.Entities.Span, minLeadMs);

        if (tlEvent is not null
            && tlRemain <= withinMs
            && tlRemain < soonestImpactInMs)
        {
            soonestImpactInMs = tlRemain;
            next = tlEvent;
        }

        return next;
    }

    /// <summary>
    /// 检测在 <paramref name="withinMs"/> 毫秒内是否存在尚来得及插入减伤/护盾/预连线的死刑读条或时间轴死刑事件
    /// （排除最后 650ms 施放提前量 <see cref="LiveImpactMarginMs"/>）。
    /// 若需在死刑实际落地前持续保留资源或防止提前解除已有增益/连线，请改用 <see cref="TryFindActiveTankBusterUntilImpact"/>。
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

    /// <summary>
    /// 检测在 <paramref name="withinMs"/> 毫秒内是否存在尚未落地的死刑读条或时间轴死刑事件
    /// （覆盖至伤害落地 0ms，不排除最后 650ms 施放提前量）。
    /// 适用于保留以太超流等治疗资源，以及避免在死刑读条末段误解除以太契约连线等已有保护。
    /// </summary>
    public static bool TryFindActiveTankBusterUntilImpact(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long withinMs,
        float healRangeYalms,
        out ulong targetObjectId,
        out long impactInMs,
        out TimelineDamageType damageType) =>
        TryFindIncomingTankBuster(frame, timeline, timelineNowMs, withinMs, healRangeYalms,
            out targetObjectId, out impactInMs, out damageType, minLeadMs: 0);

    /// <summary>
    /// 按自定义施放提前量查询死刑。减伤/预铺优先调用默认 650ms 提前量的重载；
    /// 持续追踪直至伤害落地请优先调用语义更明确的 <see cref="TryFindActiveTankBusterUntilImpact"/>。
    /// </summary>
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
            if (!AcrTimelineView.TryReadHostileCast(in enemy, out var actionId, out var castRemain)
                || castRemain <= minLeadMs || castRemain > withinMs)
                continue;

            var matched = timeline is not null && timeline.TryMatchCastEvent(actionId, out var castEvent) ? castEvent : null;
            if (matched is not null && matched.Kind != TimelineEncounterEventKind.TankBuster)
                continue;

            ulong? candidateTank = null;
            if (enemy.CastTargetObjectId is > 0 and var castTarget && castTarget != enemy.ObjectId)
            {
                if (IsReachableTank(frame, castTarget, healRangeYalms)
                    && (matched is not null || (enemy.IsBoss == true && enemy.IsCastInterruptible != true)))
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
            TimelineEventSeverity.Medium,
            frame.Entities.Span,
            minLeadMs);
        if (tlEvent is null || tlRemain > withinMs)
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
