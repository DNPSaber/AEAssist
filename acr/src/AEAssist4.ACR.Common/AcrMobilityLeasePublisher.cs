using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 面向带威力位移/突进技能的零分配位移租约发布器（纯静态无状态 helper，供各职业 ACR 在 <c>OnUpdate</c> 调用）。
/// </summary>
public static class AcrMobilityLeasePublisher
{
    /// <summary>常规爆发前预留突进充能的前瞻窗口（毫秒）。</summary>
    public const long BurstReserveHorizonMs = 5_000L;

    /// <summary>
    /// 按统一爆发窗口快照为多充能或可机动消费的带威力突进发布租约：
    /// 禁用爆发、时间轴禁爆发或临近爆发前预留窗口内发布 <see cref="MobilityLease.Revoke"/>（不阻断 <see cref="MobilityUrgency.MandatoryHard"/> 救命越权）；
    /// 其余战斗窗口发布 <see cref="MobilityLease.Grant"/> 并按 <paramref name="minChargesToReserveOutsideBurst"/> 保留底仓。
    /// </summary>
    public static void PublishDamagingGapCloserPolicy(
        ICombatFrame frame,
        ICallbackContext context,
        in BurstWindowSnapshot burst,
        uint actionId,
        byte minChargesToReserveOutsideBurst = 1,
        bool allowEarlyWhenCappedOrOutOfMelee = true,
        int leaseWindowMs = 600,
        MobilityUsageFlags allowedUsage = MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var windowMs = Math.Max(1, leaseWindowMs);
        var nowMs = frame.Header.SampledAtMs;
        var reserveForBurst = frame.BurstDisabled
            || burst.IsTimelineForbidden
            || (!burst.InActiveBurst && burst.ExpectedInMs is >= 0 and <= BurstReserveHorizonMs);

        if (reserveForBurst)
        {
            context.PublishMobilityLease(MobilityLease.Revoke(
                actionId: actionId,
                validWindowMs: windowMs,
                issuedAtMs: nowMs));
            return;
        }

        context.PublishMobilityLease(MobilityLease.Grant(
            actionId: actionId,
            allowedUsage: allowedUsage,
            validWindowMs: windowMs,
            issuedAtMs: nowMs,
            maxChargesToConsume: 1,
            minChargesToReserve: minChargesToReserveOutsideBurst,
            maxAllowedTier: MobilityTier.Tier2Damaging,
            allowEarlyDamagingConsumption: allowEarlyWhenCappedOrOutOfMelee,
            allowLastCharge: false,
            allowEmergencyOnly: false,
            priority: 1));
    }

    /// <summary>
    /// 按布尔预留标志为纯爆发冷却位移或量谱受限突进发布租约：
    /// <paramref name="reserveNow"/> 为 <c>true</c> 时撤销非紧急调度（保留 <see cref="MobilityUrgency.MandatoryHard"/> 救命越权）；
    /// 否则签发允许非常规避险消费的保守租约（不开放常规提前泄伤）。
    /// </summary>
    public static void PublishBurstPoolOnlyRevoke(
        ICombatFrame frame,
        ICallbackContext context,
        bool reserveNow,
        uint actionId,
        int leaseWindowMs = 600,
        MobilityUsageFlags allowedUsage = MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade)
    {
        if (frame.Encounter.InCombat != true)
        {
            context.ClearMobilityLease();
            return;
        }

        var windowMs = Math.Max(1, leaseWindowMs);
        var nowMs = frame.Header.SampledAtMs;
        if (reserveNow)
        {
            context.PublishMobilityLease(MobilityLease.Revoke(
                actionId: actionId,
                validWindowMs: windowMs,
                issuedAtMs: nowMs));
            return;
        }

        context.PublishMobilityLease(MobilityLease.Grant(
            actionId: actionId,
            allowedUsage: allowedUsage,
            validWindowMs: windowMs,
            issuedAtMs: nowMs,
            maxChargesToConsume: 1,
            minChargesToReserve: 0,
            maxAllowedTier: MobilityTier.Tier2Damaging,
            allowEarlyDamagingConsumption: false,
            allowLastCharge: false,
            allowEmergencyOnly: false,
            priority: 1));
    }
}
