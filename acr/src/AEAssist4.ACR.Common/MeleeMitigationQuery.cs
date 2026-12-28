using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>近战六职业共用的团队牵制、个人减伤与职能命令零堆分配查询原语。</summary>
public static class MeleeMitigationQuery
{
    /// <summary>减伤效果生效判定余量（毫秒）：命中前剩余时间不高于此值时不再补交减伤。</summary>
    public const long MitigationApplicationMs = 650;

    /// <summary>
    /// 尝试为团队伤害选择牵制（严格先于个人减伤/护盾判定，绝不受个人护盾或残影阻断）：
    /// 校验命中时间窗、施法者尚未被牵制覆盖、准入、可达性、技能就绪与原生目标兼容性；
    /// 当本命中还计划后续穿插个人减伤（如神秘纹/心眼/金刚极意/残影）时，置 <paramref name="isPreparation"/> 为 true 以允许宿主二次回调。
    /// </summary>
    public static bool TrySelectFeint(
        ICombatFrame frame,
        in MitigationRequest request,
        in ActionCatalogEntry feint,
        float feintRange,
        uint feintStatusId,
        out MitigationAction action,
        bool isPreparation = false)
    {
        if (!TargetedMitigationHelper.TrySelectHostileDebuff(
                frame, in request, in feint, feintRange, feintStatusId, MitigationApplicationMs, out action))
        {
            return false;
        }

        if (isPreparation)
            action = action with { IsPreparation = true };

        return true;
    }

    /// <summary>
    /// 聚合三层必吃伤害信号（零堆分配），用于独立于自动减伤开关的主动个人减伤/收益技能（心眼/天眼通、神秘纹、金刚极意）：
    /// 1) 宿主 WorldHints（NextGuaranteedSelfDamageInMs / NextMitigationInMs）；
    /// 2) 副本时间轴 PartyDamage 事件（全屏/分摊/分散/多段）；
    /// 3) 无脚本兜底：存活敌对目标正在直接点名本地玩家读条。
    /// </summary>
    public static bool TryGetGuaranteedIncomingHitMs(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long nowMs,
        long minLeadMs,
        long maxLeadMs,
        out long timeToImpactMs)
    {
        if (maxLeadMs < minLeadMs)
        {
            timeToImpactMs = long.MaxValue;
            return false;
        }

        var best = long.MaxValue;
        var hints = frame.WorldHints;
        if (hints.IsAvailable)
        {
            if (hints.NextGuaranteedSelfDamageInMs is { } dmgMs
                && dmgMs >= minLeadMs
                && dmgMs <= maxLeadMs
                && dmgMs < best)
            {
                best = dmgMs;
            }

            if (hints.NextMitigationInMs is { } mitMs
                && mitMs >= minLeadMs
                && mitMs <= maxLeadMs
                && mitMs < best)
            {
                best = mitMs;
            }
        }

        var selfId = frame.Player.ObjectId;
        var hasTimelineFacts = timeline is { HasFacts: true };
        if (selfId != 0 || hasTimelineFacts)
        {
            foreach (ref readonly var entity in frame.Entities.Span)
            {
                if (entity.IsHostile != true || entity.IsDead == true || entity.IsCasting != true)
                    continue;

                if (selfId != 0
                    && entity.CastTargetObjectId == selfId
                    && entity.CastRemainingMs is { } directRem
                    && directRem >= minLeadMs
                    && directRem <= maxLeadMs
                    && directRem < best)
                {
                    best = directRem;
                }

                // 实时敌方读条匹配时间轴团伤事件时以实测剩余时间为准（覆盖面向自身/无指向全屏 AoE）。
                if (hasTimelineFacts
                    && AcrTimelineView.TryReadHostileCast(in entity, out var actionId, out var liveRem)
                    && liveRem >= minLeadMs
                    && liveRem <= maxLeadMs
                    && liveRem < best
                    && timeline!.TryMatchCastEvent(actionId, out var castEvent)
                    && castEvent is { Kind: TimelineEncounterEventKind.Raidwide
                        or TimelineEncounterEventKind.MultiHit
                        or TimelineEncounterEventKind.Bleed
                        or TimelineEncounterEventKind.Stack
                        or TimelineEncounterEventKind.Spread })
                {
                    best = liveRem;
                }
            }
        }

        if (hasTimelineFacts)
        {
            // 传入 minLeadMs 与当前实时读条集合：避免早于 minLeadMs 的即将落地事件遮蔽后续独立团伤，
            // 并跳过已被实时读条取代的同源计划事件。
            var timelineMs = timeline!.NextEncounterEventInMs(
                nowMs,
                TimelineEventKindMask.PartyDamage,
                out var tlEvent,
                TimelineEventSeverity.Low,
                frame.Entities.Span,
                minLeadMs);
            if (tlEvent is not null && timelineMs >= minLeadMs && timelineMs <= maxLeadMs && timelineMs < best)
                best = timelineMs;
        }

        if (best <= maxLeadMs)
        {
            timeToImpactMs = best;
            return true;
        }

        timeToImpactMs = long.MaxValue;
        return false;
    }

    /// <summary>执行自身目标的减伤、增益或防击退职能命令（冷却与资源就绪即返回执行意图）。</summary>
    public static NamedCommandResult TryExecuteSelfDefense(ICombatFrame frame, in ActionCatalogEntry action) =>
        TargetedMitigationHelper.TryExecuteSelfOgcd(frame, in action);

    /// <summary>执行对当前合法可攻击目标施放牵制的职能命令。</summary>
    public static NamedCommandResult TryExecuteFeintCommand(
        ICombatFrame frame,
        in ActionCatalogEntry feint,
        float range) =>
        TargetedMitigationHelper.TryExecuteHostileCommand(frame, in feint, range);

    /// <summary>执行真北职能命令；若自身已有激活中的真北状态则拒绝重复施放。</summary>
    public static NamedCommandResult TryExecuteTrueNorth(
        ICombatFrame frame,
        in ActionCatalogEntry trueNorth,
        uint trueNorthStatusId)
    {
        if (trueNorthStatusId != 0
            && StatusQuery.HasActiveStatus(frame, frame.Player.ObjectId, trueNorthStatusId))
        {
            return NamedCommandResult.Rejected;
        }

        return TryExecuteSelfDefense(frame, in trueNorth);
    }
}
