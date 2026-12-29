namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 位移技能授权仲裁器（纯计算、零堆分配）：
/// 统一裁决保守默认（Conservative）、可选激进（Aggressive）、禁用（Disabled）、
/// ACR <see cref="MobilityLease"/> 租约授权/撤销与 <see cref="MobilityUrgency.MandatoryHard"/> 救命越权。
/// </summary>
public static class MobilityLeaseArbiter
{
    /// <summary>对单个位移技能的当前状态与请求上下文执行授权仲裁。</summary>
    public static MobilityAuthorizationResult Evaluate(
        uint actionId,
        MobilityTier tier,
        MobilityUsageFlags actionSupportedUsage,
        MobilityUsageFlags requestedUsage,
        MobilityExecutionPolicy policy,
        MobilityUrgency urgency,
        byte availableCharges,
        byte maxCharges,
        bool isUnlockedAndReady,
        bool preconditionsMet,
        in MobilityLease lease,
        long nowMs,
        byte defaultMinReserveCharges = 0,
        byte chargesAlreadySpentOnLease = 0)
    {
        if (policy == MobilityExecutionPolicy.Disabled)
            return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedDisabled);

        if (!isUnlockedAndReady || availableCharges == 0)
            return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedNotUnlockedOrUnavailable);

        if (!preconditionsMet)
            return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedConditionNotMet);

        if (requestedUsage == MobilityUsageFlags.None || (actionSupportedUsage & requestedUsage) == 0)
            return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedUsageMismatch);

        var isMandatoryHard = urgency == MobilityUrgency.MandatoryHard;

        // 1. ACR 显式撤销检查：非救命场景严格服从撤销，MandatoryHard 救命危局优先保命。
        if (lease.IsRevoked && lease.MatchesAction(actionId) && !lease.IsExpiredAt(nowMs))
        {
            return isMandatoryHard
                ? MobilityAuthorizationResult.Allow(
                    MobilityAuthorizationReason.AllowedMandatoryHardOverride,
                    permittedChargesToSpend: 1,
                    usedLease: false,
                    isEmergencyOverride: true)
                : MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedLeaseRevoked);
        }

        // 2. 活跃 ACR 租约检查（若匹配当前技能）。
        var matchedExpiredLease = false;
        if (lease.IsActive && lease.MatchesAction(actionId))
        {
            if (lease.IsExpiredAt(nowMs))
            {
                matchedExpiredLease = true;
            }
            else if (tier <= lease.MaxAllowedTier && lease.MatchesUsage(requestedUsage))
            {
                if (lease.AllowEmergencyOnly && !isMandatoryHard)
                {
                    return MobilityAuthorizationResult.Deny(
                        tier == MobilityTier.Tier2Damaging
                            ? MobilityAuthorizationReason.DeniedTier2RequiresLeaseOrEmergency
                            : MobilityAuthorizationReason.DeniedConditionNotMet);
                }

                // 带威力技能在未开放提前消费时，仅限非 Routine 场景或满充能防溢出消费。
                // 仅多充能技能（maxCharges > 1）存在满层溢出问题；单层冷却爆发技能不得在 Routine 场景被视作防溢出提前消耗。
                var isCappedCharges = maxCharges > 1 && availableCharges >= maxCharges;
                if (tier == MobilityTier.Tier2Damaging
                    && urgency == MobilityUrgency.Routine
                    && !lease.AllowEarlyDamagingConsumption
                    && !isCappedCharges)
                {
                    return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedTier2RequiresLeaseOrEmergency);
                }

                var remainingBudget = lease.MaxChargesToConsume > chargesAlreadySpentOnLease
                    ? (byte)(lease.MaxChargesToConsume - chargesAlreadySpentOnLease)
                    : (byte)0;
                var reserveFloor = lease.AllowLastCharge ? (byte)0 : lease.MinChargesToReserve;
                var spendableByReserve = availableCharges > reserveFloor
                    ? (byte)(availableCharges - reserveFloor)
                    : (byte)0;
                var permitted = Math.Min(remainingBudget, spendableByReserve);

                if (permitted > 0)
                {
                    return MobilityAuthorizationResult.Allow(
                        MobilityAuthorizationReason.AllowedByLease,
                        permittedChargesToSpend: permitted,
                        usedLease: true,
                        isEmergencyOverride: false);
                }

                if (isMandatoryHard)
                {
                    return MobilityAuthorizationResult.Allow(
                        MobilityAuthorizationReason.AllowedMandatoryHardOverride,
                        permittedChargesToSpend: 1,
                        usedLease: false,
                        isEmergencyOverride: true);
                }

                return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedChargeBudgetExceeded);
            }
        }

        // 3. 无匹配有效租约时，按分级与执行策略仲裁。
        switch (tier)
        {
            case MobilityTier.Tier0PureUtility:
                return MobilityAuthorizationResult.Allow(
                    MobilityAuthorizationReason.AllowedTier0Auto,
                    permittedChargesToSpend: availableCharges);

            case MobilityTier.Tier1Conditional:
            {
                if (isMandatoryHard)
                {
                    return MobilityAuthorizationResult.Allow(
                        MobilityAuthorizationReason.AllowedMandatoryHardOverride,
                        permittedChargesToSpend: availableCharges,
                        isEmergencyOverride: true);
                }

                // 常规优化下对多充能受限技能（如坦克带仇恨突进）默认保留底仓充能；机制避险或激进策略可释放。
                var reserveFloor = (policy == MobilityExecutionPolicy.Conservative && urgency == MobilityUrgency.Routine)
                    ? defaultMinReserveCharges
                    : (byte)0;

                if (availableCharges > reserveFloor)
                {
                    return MobilityAuthorizationResult.Allow(
                        MobilityAuthorizationReason.AllowedTier1Conditional,
                        permittedChargesToSpend: (byte)(availableCharges - reserveFloor));
                }

                return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedChargeBudgetExceeded);
            }

            case MobilityTier.Tier2Damaging:
            {
                if (isMandatoryHard)
                {
                    return MobilityAuthorizationResult.Allow(
                        MobilityAuthorizationReason.AllowedMandatoryHardOverride,
                        permittedChargesToSpend: 1,
                        isEmergencyOverride: true);
                }

                if (policy == MobilityExecutionPolicy.Aggressive)
                {
                    if (availableCharges > defaultMinReserveCharges)
                    {
                        return MobilityAuthorizationResult.Allow(
                            MobilityAuthorizationReason.AllowedAggressivePolicy,
                            permittedChargesToSpend: (byte)(availableCharges - defaultMinReserveCharges));
                    }

                    return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedChargeBudgetExceeded);
                }

                return MobilityAuthorizationResult.Deny(
                    matchedExpiredLease
                        ? MobilityAuthorizationReason.DeniedLeaseExpired
                        : MobilityAuthorizationReason.DeniedTier2RequiresLeaseOrEmergency);
            }

            default:
                return MobilityAuthorizationResult.Deny(MobilityAuthorizationReason.DeniedConditionNotMet);
        }
    }
}
