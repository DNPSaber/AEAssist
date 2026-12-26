using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 近战身位与全局真北契约（<see cref="MeleePositionalPlan"/>、<see cref="MeleePositionalFeedback"/>、
/// <see cref="TimelinePositionalGuidanceSnapshot"/> 与 <see cref="JobActionPositional"/>）的 ABI 尺寸、
/// 零分配值相等语义与向后兼容性测试。
/// </summary>
public sealed class MeleePositionalContractsTests
{
    [Fact]
    public void ValueStructSizesMatchNaturalAlignedAbiBudget()
    {
        Assert.Equal(12, Unsafe.SizeOf<MeleePositionalStep>());
        Assert.Equal(96, Unsafe.SizeOf<MeleePositionalStepBuffer8>());
        Assert.Equal(112, Unsafe.SizeOf<MeleePositionalPlan>());
        Assert.Equal(40, Unsafe.SizeOf<MeleePositionalFeedback>());
        Assert.Equal(24, Unsafe.SizeOf<TimelinePositionalLockWindow>());
        Assert.Equal(16, Unsafe.SizeOf<TimelineTrueNorthReservation>());
        Assert.Equal(280, Unsafe.SizeOf<TimelinePositionalGuidanceSnapshot>());
    }

    [Fact]
    public void MeleePositionalPlanInlineArraySupportsValueEqualityAndFactories()
    {
        ReadOnlySpan<MeleePositionalStep> steps =
        [
            new MeleePositionalStep(0, JobActionPositional.Rear, 50, JobActionPositional.Flank, 0, MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.WeaveCongested),
            new MeleePositionalStep(2_500, JobActionPositional.Flank, 50, JobActionPositional.Rear, 0, MeleePositionalStepFlags.AllowsTrueNorth)
        ];

        var a = MeleePositionalPlan.Create(
            targetObjectId: 1001UL,
            publishedAtMs: 5_000,
            flags: MeleePositionalPlanFlags.HasReorderableCombo | MeleePositionalPlanFlags.RangeUnconstrainedForecast,
            steps);
        var b = MeleePositionalPlan.Create(
            targetObjectId: 1001UL,
            publishedAtMs: 5_000,
            flags: MeleePositionalPlanFlags.HasReorderableCombo | MeleePositionalPlanFlags.RangeUnconstrainedForecast,
            steps);
        var c = MeleePositionalPlan.FromSingleSide(1001UL, JobActionPositional.Rear, etaMs: 0, missedPotency: 50, publishedAtMs: 5_000);

        Assert.True(a.Equals(b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.False(a.Equals(c));
        Assert.True(a.HasSteps);
        Assert.True(a.HasAnyPositional);
        Assert.True(a.HasReorderableCombo);
        Assert.True(a.RangeUnconstrainedForecast);
        Assert.Equal(JobActionPositional.Rear, a.Primary.RequiredSide);
        Assert.Equal(JobActionPositional.Flank, a.Primary.AlternateSide);
        Assert.True(a.Primary.HasAlternate);
        Assert.True(a.TryGetStep(1, out var step1));
        Assert.Equal(2_500, step1.EtaMs);
        Assert.False(a.TryGetStep(2, out _));

        var empty = MeleePositionalPlan.FromSingleSide(1001UL, JobActionPositional.None);
        Assert.False(empty.HasSteps);
        Assert.False(empty.HasAnyPositional);
    }

    [Fact]
    public void TimelinePositionalGuidanceSnapshotSupportsZeroAllocValueEquality()
    {
        ReadOnlySpan<TimelinePositionalLockWindow> locks =
        [
            new TimelinePositionalLockWindow(12_000, 8_000, PositionalLockMode.FrontOnly, requiredCharges: 1, potencyWeight: 150, phaseBound: true)
        ];
        ReadOnlySpan<TimelineTrueNorthReservation> res =
        [
            new TimelineTrueNorthReservation(minCharges: 1, untilPhaseOffsetMs: 25_000, priorityPotency: 120, phaseBound: true)
        ];

        var s1 = TimelinePositionalGuidanceSnapshot.Create(TimelineTrueNorthPolicy.Conserve, 30_000L, true, 2L, locks, res);
        var s2 = TimelinePositionalGuidanceSnapshot.Create(TimelineTrueNorthPolicy.Conserve, 30_000L, true, 2L, locks, res);
        var s3 = TimelinePositionalGuidanceSnapshot.Create(TimelineTrueNorthPolicy.Default, 0L, false, 2L, locks, res);

        Assert.True(s1.Equals(s2));
        Assert.Equal(s1.GetHashCode(), s2.GetHashCode());
        Assert.False(s1.Equals(s3));
        Assert.True(s1.HasGuidance);
        Assert.Equal(PositionalLockMode.FrontOnly, s1.GetLockWindow(0).Mode);
        Assert.Equal(20_000L, s1.GetLockWindow(0).EndPhaseOffsetMs);
        Assert.Equal(1, s1.GetReservation(0).MinCharges);
    }

    [Fact]
    public void WorldHintsDefaultsMeleePositionalSafelyAndSectorHelpersMatchLeftRightConvention()
    {
        WorldHints hints = default;
        Assert.False(hints.MeleePositional.IsAvailable);
        Assert.Equal(TrueNorthDirectiveMode.None, hints.MeleePositional.TrueNorthDirective);
        Assert.Equal(PositionalLockReason.None, hints.MeleePositional.LockReason);

        var bossFacingSouth = new EntitySnapshot(
            2001UL, 100u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f), 3f, 0f,
            false, false, null, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null);

        Assert.Equal(PositionalSectorMask.Front, JobActionPositional.EvaluateSectorMaskAt(new Vector3(100f, 0f, 105f), in bossFacingSouth));
        Assert.Equal(PositionalSectorMask.Rear, JobActionPositional.EvaluateSectorMaskAt(new Vector3(100f, 0f, 95f), in bossFacingSouth));
        Assert.Equal(PositionalSectorMask.LeftFlank, JobActionPositional.EvaluateSectorMaskAt(new Vector3(105f, 0f, 100f), in bossFacingSouth));
        Assert.Equal(PositionalSectorMask.RightFlank, JobActionPositional.EvaluateSectorMaskAt(new Vector3(95f, 0f, 100f), in bossFacingSouth));

        Assert.True(JobActionPositional.ContainsSide(PositionalSectorMask.LeftFlank, JobActionPositional.Flank));
        Assert.True(JobActionPositional.ContainsSide(PositionalSectorMask.RightFlank, JobActionPositional.Flank));
        Assert.False(JobActionPositional.ContainsSide(PositionalSectorMask.Rear, JobActionPositional.Flank));
        Assert.Equal(JobActionPositional.Flank, JobActionPositional.OppositePositionalSide(JobActionPositional.Rear));
        Assert.Equal(45_000, JobActionPositional.TrueNorthRechargeMs);
        Assert.Equal(10_000, JobActionPositional.TrueNorthDurationMs);
        Assert.Equal(2, JobActionPositional.TrueNorthMaxCharges);
    }

    [Fact]
    public void WorldHintsIncomingDamageAndFeedbackHorizonHelpersBehaveConsistently()
    {
        var raidOnly = new WorldHints { IsAvailable = true, NextRaidwideInMs = 2_400 };
        Assert.Equal(2_400L, raidOnly.NextGuaranteedSelfDamageInMs);

        var personalOnly = new WorldHints { IsAvailable = true, NextPersonalDamageInMs = 1_800 };
        Assert.Equal(1_800L, personalOnly.NextGuaranteedSelfDamageInMs);

        var both = new WorldHints { IsAvailable = true, NextRaidwideInMs = 3_100, NextPersonalDamageInMs = 1_500, NextTankBusterInMs = 4_000 };
        Assert.Equal(1_500L, both.NextGuaranteedSelfDamageInMs);
        Assert.Equal(4_000L, both.NextTankBusterInMs);

        var fb = new MeleePositionalFeedback
        {
            Flags = MeleePositionalFeedbackFlags.IsAvailable,
            SafeSectorsAtHorizonMask = PositionalSectorMask.LeftFlank,
            HorizonRecommendedSide = JobActionPositional.Flank,
            StepSafeMask = 0b0010_0101,
            HorizonPositionalEtaMs = 4_300
        };
        Assert.True(fb.IsSideSafeAtHorizon(JobActionPositional.Flank));
        Assert.False(fb.IsSideSafeAtHorizon(JobActionPositional.Rear));
        Assert.True(fb.IsStepSafe(0));
        Assert.False(fb.IsStepSafe(1));
        Assert.True(fb.IsStepSafe(2));
        Assert.True(fb.IsStepSafe(5));
        Assert.False(fb.IsStepSafe(7));
        Assert.False(fb.IsStepSafe(8));
        Assert.Equal(4_300, fb.HorizonPositionalEtaMs);
    }
}
