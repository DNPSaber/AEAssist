using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mobility;

/// <summary>
/// <see cref="MobilityLease"/> 契约与 <see cref="MobilityLeaseArbiter"/> 授权仲裁逻辑测试：
/// 覆盖保守默认策略、激进可选策略、ACR 租约窗口/充能预算/撤销，以及 <see cref="MobilityUrgency.MandatoryHard"/> 救命越权。
/// </summary>
public sealed class MobilityLeaseArbiterTests
{
    [Fact]
    public void DefaultMobilityLeaseIsCompactAndDegradesSafelyToConservative()
    {
        Assert.Equal(24, Unsafe.SizeOf<MobilityLease>());

        MobilityLease empty = default;
        Assert.False(empty.IsActive);
        Assert.False(empty.IsRevoked);
        Assert.False(empty.AllowEarlyDamagingConsumption);
        Assert.Equal((byte)0, empty.MaxChargesToConsume);

        // 骑士调停 (16461, Tier 2) 在默认无租约 + 保守模式 + 常规/一般避险下均被拒绝。
        var routine = MobilityLeaseArbiter.Evaluate(
            actionId: 16461u,
            tier: MobilityTier.Tier2Damaging,
            actionSupportedUsage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            requestedUsage: MobilityUsageFlags.ReEngage,
            policy: MobilityExecutionPolicy.Conservative,
            urgency: MobilityUrgency.Routine,
            availableCharges: 2,
            maxCharges: 2,
            isUnlockedAndReady: true,
            preconditionsMet: true,
            lease: in empty,
            nowMs: 10_000L);
        Assert.False(routine.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedTier2RequiresLeaseOrEmergency, routine.Reason);

        var normalAvoid = MobilityLeaseArbiter.Evaluate(
            16461u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative, MobilityUrgency.MechanicAvoidance,
            2, 2, true, true, in empty, 10_000L);
        Assert.False(normalAvoid.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedTier2RequiresLeaseOrEmergency, normalAvoid.Reason);

        // MandatoryHard 救命危局允许越权放行 1 层充能保命。
        var emergency = MobilityLeaseArbiter.Evaluate(
            16461u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative, MobilityUrgency.MandatoryHard,
            1, 2, true, true, in empty, 10_000L);
        Assert.True(emergency.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedMandatoryHardOverride, emergency.Reason);
        Assert.Equal((byte)1, emergency.PermittedChargesToSpend);
        Assert.True(emergency.IsEmergencyOverride);
        Assert.False(emergency.UsedLease);
    }

    [Fact]
    public void Tier0AutoAllowsAndTier1RespectsReserveChargeThresholdUnderConservative()
    {
        MobilityLease empty = default;

        // Tier 0 舞者前冲步：保守模式下自动放行。
        var tier0 = MobilityLeaseArbiter.Evaluate(
            16010u, MobilityTier.Tier0PureUtility, MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage,
            MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 2, maxCharges: 3, isUnlockedAndReady: true, preconditionsMet: true, in empty, 5_000L);
        Assert.True(tier0.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedTier0Auto, tier0.Reason);
        Assert.Equal((byte)2, tier0.PermittedChargesToSpend);

        // Tier 1 暗骑暗影步（默认保留 1 层充能）：满 2 层常规返场可花 1 层，仅剩 1 层时常规拒花、避险放行。
        var drkAtTwo = MobilityLeaseArbiter.Evaluate(
            36926u, MobilityTier.Tier1Conditional, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 2, maxCharges: 2, true, true, in empty, 5_000L, defaultMinReserveCharges: 1);
        Assert.True(drkAtTwo.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedTier1Conditional, drkAtTwo.Reason);
        Assert.Equal((byte)1, drkAtTwo.PermittedChargesToSpend);

        var drkAtOneRoutine = MobilityLeaseArbiter.Evaluate(
            36926u, MobilityTier.Tier1Conditional, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 1, maxCharges: 2, true, true, in empty, 5_000L, defaultMinReserveCharges: 1);
        Assert.False(drkAtOneRoutine.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedChargeBudgetExceeded, drkAtOneRoutine.Reason);

        var drkAtOneAvoid = MobilityLeaseArbiter.Evaluate(
            36926u, MobilityTier.Tier1Conditional, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative, MobilityUrgency.MechanicAvoidance,
            availableCharges: 1, maxCharges: 2, true, true, in empty, 5_000L, defaultMinReserveCharges: 1);
        Assert.True(drkAtOneAvoid.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedTier1Conditional, drkAtOneAvoid.Reason);
    }

    [Fact]
    public void ActiveLeaseControlsTier2EarlyConsumptionWindowBudgetAndReserve()
    {
        // 1. 允许提前消费带威力突进的租约（战士猛攻 7386，窗口 [1000, 4000]，最多消费 1 层、至少保留 1 层）。
        var earlyLease = MobilityLease.GrantDamagingEarly(
            actionId: 7386u,
            allowedUsage: MobilityUsageFlags.ReEngage,
            validWindowMs: 3_000,
            issuedAtMs: 1_000L,
            maxChargesToConsume: 1,
            minChargesToReserve: 1);

        var ok = MobilityLeaseArbiter.Evaluate(
            7386u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 2, maxCharges: 3, true, true, in earlyLease, nowMs: 2_500L);
        Assert.True(ok.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedByLease, ok.Reason);
        Assert.True(ok.UsedLease);
        Assert.Equal((byte)1, ok.PermittedChargesToSpend);

        // 预算已用满（chargesAlreadySpentOnLease == 1）时拒绝继续消耗。
        var budgetSpent = MobilityLeaseArbiter.Evaluate(
            7386u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 2, maxCharges: 3, true, true, in earlyLease, nowMs: 2_600L, chargesAlreadySpentOnLease: 1);
        Assert.False(budgetSpent.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedChargeBudgetExceeded, budgetSpent.Reason);

        // 仅剩 1 层且未置 AllowLastCharge，触及 MinChargesToReserve 下限被拒绝。
        var reserveHit = MobilityLeaseArbiter.Evaluate(
            7386u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 1, maxCharges: 3, true, true, in earlyLease, nowMs: 2_600L);
        Assert.False(reserveHit.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedChargeBudgetExceeded, reserveHit.Reason);

        // 超出有效时间窗（4_001ms > 1_000 + 3_000）报 DeniedLeaseExpired。
        var expired = MobilityLeaseArbiter.Evaluate(
            7386u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 3, maxCharges: 3, true, true, in earlyLease, nowMs: 4_001L);
        Assert.False(expired.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedLeaseExpired, expired.Reason);

        // 2. 未开放 AllowEarlyDamagingConsumption 的普通租约：非满层 Routine 拒绝，但满层防溢出或 MechanicAvoidance 放行。
        var conservativeLease = MobilityLease.Grant(
            actionId: 7506u,
            allowedUsage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            validWindowMs: 5_000,
            issuedAtMs: 1_000L,
            maxChargesToConsume: 1,
            allowEarlyDamagingConsumption: false);

        var nonCappedRoutine = MobilityLeaseArbiter.Evaluate(
            7506u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 1, maxCharges: 2, true, true, in conservativeLease, nowMs: 2_000L);
        Assert.False(nonCappedRoutine.IsAllowed);

        var cappedRoutine = MobilityLeaseArbiter.Evaluate(
            7506u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Conservative, MobilityUrgency.Routine,
            availableCharges: 2, maxCharges: 2, true, true, in conservativeLease, nowMs: 2_000L);
        Assert.True(cappedRoutine.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedByLease, cappedRoutine.Reason);

        var nonCappedAvoid = MobilityLeaseArbiter.Evaluate(
            7506u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative, MobilityUrgency.MechanicAvoidance,
            availableCharges: 1, maxCharges: 2, true, true, in conservativeLease, nowMs: 2_000L);
        Assert.True(nonCappedAvoid.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedByLease, nonCappedAvoid.Reason);
    }

    [Fact]
    public void RevokeBlocksNonEmergencyEvenInAggressivePolicyWhileMandatoryHardOverridesRevoke()
    {
        var revoke = MobilityLease.Revoke(actionId: 0u, validWindowMs: 4_000, issuedAtMs: 10_000L);

        // 窗口内撤销同时拦住 Tier 0 与激进模式下的 Tier 2。
        var blockedTier0 = MobilityLeaseArbiter.Evaluate(
            16010u, MobilityTier.Tier0PureUtility, MobilityUsageFlags.Evade,
            MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative, MobilityUrgency.MechanicAvoidance,
            3, 3, true, true, in revoke, nowMs: 12_000L);
        Assert.False(blockedTier0.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedLeaseRevoked, blockedTier0.Reason);

        var blockedAggressive = MobilityLeaseArbiter.Evaluate(
            7386u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Aggressive, MobilityUrgency.Routine,
            3, 3, true, true, in revoke, nowMs: 12_000L);
        Assert.False(blockedAggressive.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedLeaseRevoked, blockedAggressive.Reason);

        // MandatoryHard 救命危局覆盖撤销，优先保证存活。
        var lifeSave = MobilityLeaseArbiter.Evaluate(
            7386u, MobilityTier.Tier2Damaging, MobilityUsageFlags.Evade | MobilityUsageFlags.ReEngage,
            MobilityUsageFlags.Evade, MobilityExecutionPolicy.Conservative, MobilityUrgency.MandatoryHard,
            1, 3, true, true, in revoke, nowMs: 12_000L);
        Assert.True(lifeSave.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedMandatoryHardOverride, lifeSave.Reason);
        Assert.True(lifeSave.IsEmergencyOverride);

        // 撤销过期后，激进策略恢复自动放行 Tier 2。
        var afterExpiry = MobilityLeaseArbiter.Evaluate(
            7386u, MobilityTier.Tier2Damaging, MobilityUsageFlags.ReEngage,
            MobilityUsageFlags.ReEngage, MobilityExecutionPolicy.Aggressive, MobilityUrgency.Routine,
            2, 3, true, true, in revoke, nowMs: 15_000L);
        Assert.True(afterExpiry.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedAggressivePolicy, afterExpiry.Reason);
        Assert.Equal((byte)2, afterExpiry.PermittedChargesToSpend);

        // Disabled 策略无条件禁用一切自动位移（含 MandatoryHard）。
        MobilityLease empty = default;
        var disabled = MobilityLeaseArbiter.Evaluate(
            16010u, MobilityTier.Tier0PureUtility, MobilityUsageFlags.Evade,
            MobilityUsageFlags.Evade, MobilityExecutionPolicy.Disabled, MobilityUrgency.MandatoryHard,
            3, 3, true, true, in empty, nowMs: 15_000L);
        Assert.False(disabled.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedDisabled, disabled.Reason);
    }

    [Fact]
    public void SingleChargeTier2_ConservativeLease_DeniedOnRoutine_AllowedOnMechanicAvoidanceAndMandatoryHard()
    {
        var conservativeLease = MobilityLease.Grant(
            actionId: 96u,
            allowedUsage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            validWindowMs: 5_000,
            issuedAtMs: 1_000L,
            maxChargesToConsume: 1,
            allowEarlyDamagingConsumption: false);

        // 单充能（1/1）爆发技能不得在 Routine 场景被视作多充能满层防溢出提前消耗。
        var routine = MobilityLeaseArbiter.Evaluate(
            actionId: 96u,
            tier: MobilityTier.Tier2Damaging,
            actionSupportedUsage: MobilityUsageFlags.ReEngage,
            requestedUsage: MobilityUsageFlags.ReEngage,
            policy: MobilityExecutionPolicy.Conservative,
            urgency: MobilityUrgency.Routine,
            availableCharges: 1,
            maxCharges: 1,
            isUnlockedAndReady: true,
            preconditionsMet: true,
            lease: in conservativeLease,
            nowMs: 2_000L);
        Assert.False(routine.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.DeniedTier2RequiresLeaseOrEmergency, routine.Reason);

        var mechanicAvoid = MobilityLeaseArbiter.Evaluate(
            actionId: 96u,
            tier: MobilityTier.Tier2Damaging,
            actionSupportedUsage: MobilityUsageFlags.ReEngage,
            requestedUsage: MobilityUsageFlags.ReEngage,
            policy: MobilityExecutionPolicy.Conservative,
            urgency: MobilityUrgency.MechanicAvoidance,
            availableCharges: 1,
            maxCharges: 1,
            isUnlockedAndReady: true,
            preconditionsMet: true,
            lease: in conservativeLease,
            nowMs: 2_000L);
        Assert.True(mechanicAvoid.IsAllowed);
        Assert.Equal(MobilityAuthorizationReason.AllowedByLease, mechanicAvoid.Reason);

        var mandatoryHard = MobilityLeaseArbiter.Evaluate(
            actionId: 96u,
            tier: MobilityTier.Tier2Damaging,
            actionSupportedUsage: MobilityUsageFlags.ReEngage | MobilityUsageFlags.Evade,
            requestedUsage: MobilityUsageFlags.Evade,
            policy: MobilityExecutionPolicy.Conservative,
            urgency: MobilityUrgency.MandatoryHard,
            availableCharges: 1,
            maxCharges: 1,
            isUnlockedAndReady: true,
            preconditionsMet: true,
            lease: in conservativeLease,
            nowMs: 2_000L);
        Assert.True(mandatoryHard.IsAllowed);
    }
}
