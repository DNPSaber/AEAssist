using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 宿主全局真北规划器（<see cref="GlobalTrueNorthPlanner"/>）、时间轴真北引导通道
/// （<see cref="TimelinePositionalGuidanceChannel"/>）、<see cref="TimelineScriptHost"/> 新方法、
/// <see cref="TimelineScriptShapeAnalyzer"/> 副作用识别与 <c>.encounter.json</c> 锁窗解析综合回归测试。
/// </summary>
public sealed class GlobalTrueNorthPlannerTests
{
    private const ulong BossId = 9001UL;

    [Fact]
    public void EdfReservation_HoldsScarceChargeForHigherPotencyUpcomingLock_AndSpendsExcessCharge()
    {
        var singleGekko = MeleePositionalPlan.FromSingleSide(
            BossId, JobActionPositional.Rear, etaMs: 400, missedPotency: 50,
            stepFlags: MeleePositionalStepFlags.AllowsTrueNorth);

        ReadOnlySpan<TimelinePositionalLockWindow> futureLocks =
        [
            new TimelinePositionalLockWindow(
                startPhaseOffsetMs: 25_000,
                durationMs: 8_000,
                mode: PositionalLockMode.FrontOnly,
                requiredCharges: 1,
                potencyWeight: 150,
                phaseBound: true)
        ];
        var guidance = TimelinePositionalGuidanceSnapshot.Create(
            TimelineTrueNorthPolicy.Default, 0L, false, 1L, futureLocks, ReadOnlySpan<TimelineTrueNorthReservation>.Empty);

        // 1. 仅剩 1 层且下层冷却还剩 35s（晚于 20s 后到达的 150p 锁窗）：单发 50p < 150p -> 保留充能！
        var scarce = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = 35_000,
            PhaseElapsedMs = 5_000,
            CombatElapsedMs = 5_000,
            GcdRemainingMs = 400,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            MechanicsLockReason = PositionalLockReason.ActiveHazard,
            Plan = singleGekko,
            TimelineGuidance = guidance
        });
        Assert.True(scarce.IsAvailable);
        Assert.Equal(TrueNorthDirectiveMode.HoldReservedForUpcomingLock, scarce.TrueNorthDirective);
        Assert.Equal((byte)1, scarce.ReservedTrueNorthCharges);
        Assert.True(scarce.HasUpcomingHardLock);
        Assert.Equal(20_000, scarce.NextPositionalLockInMs);

        // 2. 满 2 层充能：花 1 层仍剩 1 层覆盖 20s 后的 150p 锁窗 -> 多余层直接消费（WeaveNow）！
        var excessFull = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            NextChargeRemainingMs = 0,
            PhaseElapsedMs = 5_000,
            CombatElapsedMs = 5_000,
            GcdRemainingMs = 400,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            MechanicsLockReason = PositionalLockReason.ActiveHazard,
            Plan = singleGekko,
            TimelineGuidance = guidance
        });
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, excessFull.TrueNorthDirective);
        Assert.Equal((byte)0, excessFull.ReservedTrueNorthCharges);
        Assert.True(excessFull.TrueNorthActiveOrCommitted);

        // 3. 1 层充能但 10s 内就能转好下一层（早于 20s 后的锁窗）-> 多余层直接消费！
        var excessFastRecharge = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = 10_000,
            PhaseElapsedMs = 5_000,
            CombatElapsedMs = 5_000,
            GcdRemainingMs = 400,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            MechanicsLockReason = PositionalLockReason.ActiveHazard,
            Plan = singleGekko,
            TimelineGuidance = guidance
        });
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, excessFastRecharge.TrueNorthDirective);
    }

    [Fact]
    public void IntermissionDowntime45sResetsHorizon_AndImminentJumpSuppressesTrueNorth()
    {
        var singleGekko = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 400, missedPotency: 50);
        ReadOnlySpan<TimelinePositionalLockWindow> postIntermissionLock =
        [
            new TimelinePositionalLockWindow(startPhaseOffsetMs: 65_000, durationMs: 8_000, mode: PositionalLockMode.FrontOnly, requiredCharges: 1, potencyWeight: 200)
        ];
        var guidance = TimelinePositionalGuidanceSnapshot.Create(
            TimelineTrueNorthPolicy.Default, 0L, false, 1L, postIntermissionLock, ReadOnlySpan<TimelineTrueNorthReservation>.Empty);

        // 5s 后进入长达 50s 的不可选中转场（>= 45s 真北必回满 1 层），65s 的锁窗不再阻碍当前 50p 消费。
        var beforeIntermission = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = 35_000,
            PhaseElapsedMs = 0,
            CombatElapsedMs = 0,
            GcdRemainingMs = 400,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            NextDowntimeInMs = 5_000,
            NextDowntimeEndInMs = 55_000,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            MechanicsLockReason = PositionalLockReason.ActiveHazard,
            Plan = singleGekko,
            TimelineGuidance = guidance
        });
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, beforeIntermission.TrueNorthDirective);

        // 若 Boss 在 800ms 后上天（< Slot[0].EtaMs 400 + 500 = 900ms），必须抑制真北防浪费。
        var imminentJump = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            NextChargeRemainingMs = 0,
            GcdRemainingMs = 400,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            NextDowntimeInMs = 800,
            NextDowntimeEndInMs = 15_000,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = singleGekko,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });
        Assert.Equal(TrueNorthDirectiveMode.SuppressDowntimeOrOmni, imminentJump.TrueNorthDirective);
    }

    [Fact]
    public void TenSecondMultiGcdPackingAndBurstCongestionEmitEarlyWeaveNow()
    {
        // 明镜双身位爆发窗口（0s 月光 50p + 2.2s 花车 50p + 4.4s 月光 50p = 150p >= 120p 后续锁窗，且插槽拥挤）。
        ReadOnlySpan<MeleePositionalStep> meikyoSteps =
        [
            new MeleePositionalStep(1_600, JobActionPositional.Rear, 50, flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.BurstCritical | MeleePositionalStepFlags.WeaveCongested),
            new MeleePositionalStep(3_800, JobActionPositional.Flank, 50, flags: MeleePositionalStepFlags.AllowsTrueNorth),
            new MeleePositionalStep(6_000, JobActionPositional.Rear, 50, flags: MeleePositionalStepFlags.AllowsTrueNorth)
        ];
        var burstPlan = MeleePositionalPlan.Create(
            BossId, 10_000, MeleePositionalPlanFlags.BurstWeaveCongested, meikyoSteps);

        ReadOnlySpan<TimelinePositionalLockWindow> laterLock =
        [
            new TimelinePositionalLockWindow(startPhaseOffsetMs: 25_000, durationMs: 6_000, mode: PositionalLockMode.FrontOnly, requiredCharges: 1, potencyWeight: 120)
        ];
        var guidance = TimelinePositionalGuidanceSnapshot.Create(
            TimelineTrueNorthPolicy.Default, 0L, false, 1L, laterLock, ReadOnlySpan<TimelineTrueNorthReservation>.Empty);

        var fb = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = 35_000,
            PhaseElapsedMs = 0,
            CombatElapsedMs = 0,
            GcdRemainingMs = 1_600, // 远早于 950ms 末段窗
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 2,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            MechanicsLockReason = PositionalLockReason.HardConstraintSlot,
            Plan = burstPlan,
            TimelineGuidance = guidance
        });

        Assert.Equal(TrueNorthDirectiveMode.EarlyWeaveNow, fb.TrueNorthDirective);
        Assert.True(fb.TrueNorthActiveOrCommitted);
    }

    [Fact]
    public void HoldMechanicsWillArrive_PreventsWalkVsTrueNorthRace_AndSafeReorderSavesTrueNorth()
    {
        var singleRear = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_200, missedPotency: 50);

        // 1. 机制正在走位，抵达背面需 450ms（450 + 250 + 50 RTT = 750ms < 1200ms ETA）-> HoldMechanicsWillArrive！
        var walkWins = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            GcdRemainingMs = 1_200,
            WeaveWindowMs = 950,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Flank,
            IsActivelyMovingToPositional = true,
            SafeSectorsNowMask = PositionalSectorMask.Rear | PositionalSectorMask.Flank,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Rear | PositionalSectorMask.Flank,
            TimeToReachRequiredMs = 450,
            TimeToReachAlternateMs = 0,
            MechanicsNextLockInMs = -1,
            Plan = singleRear,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });
        Assert.Equal(TrueNorthDirectiveMode.HoldMechanicsWillArrive, walkWins.TrueNorthDirective);
        Assert.False(walkWins.TrueNorthActiveOrCommitted);

        // 2. 背面被半场刀封锁（TimeToReachRequiredMs = -1），但备选侧面安全且零损 -> RecommendedSide=Flank, CanReorderSafely=true, 0 真北！
        ReadOnlySpan<MeleePositionalStep> reorderSteps =
        [
            new MeleePositionalStep(800, JobActionPositional.Rear, 50, alternateSide: JobActionPositional.Flank, alternatePenaltyPotency: 0)
        ];
        var reorderPlan = MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.HasReorderableCombo, reorderSteps);

        var reordered = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            GcdRemainingMs = 800,
            WeaveWindowMs = 950,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Flank,
            SafeSectorsNowMask = PositionalSectorMask.Flank,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Flank,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = 0,
            MechanicsNextLockInMs = -1,
            MechanicsLockReason = PositionalLockReason.FutureHazard,
            MechanicsRecommendedSide = JobActionPositional.Flank,
            Plan = reorderPlan,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });
        Assert.True(reordered.CanReorderSafely);
        Assert.Equal(JobActionPositional.Flank, reordered.RecommendedSide);
        Assert.Equal(JobActionPositional.Flank, reordered.EffectiveDesiredSide);
        Assert.Equal(TrueNorthDirectiveMode.None, reordered.TrueNorthDirective);
    }

    [Fact]
    public void RecentlyUsedTrueNorthPreservesCommittedFlagAndTightLastWeaveTriggersWeaveNow()
    {
        var singleRear = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 880, missedPotency: 50);

        // 1. 真北刚提交但状态尚未回包（RecentlyUsedTrueNorth=true）：必须保持 TrueNorthActiveOrCommitted=true，防 RTT 空档走位反扑。
        var rttPending = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            TrueNorthBuffActive = false,
            RecentlyUsedTrueNorth = true,
            GcdRemainingMs = 880,
            WeaveWindowMs = 950,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = singleRear,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });
        Assert.True(rttPending.TrueNorthActiveOrCommitted);
        Assert.Equal(TrueNorthDirectiveMode.None, rttPending.TrueNorthDirective);

        // 2. 复现 T995 09:21：处于末段插槽窗（880ms <= 950ms）且步行耗时 420ms + 400ms 安全垫 + 50ms RTT + 150ms 末窗护栏 = 1020ms >= 880ms，
        //    不得误报 HoldMechanicsWillArrive，必须果断触发 WeaveNow！
        var tightWalk = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            GcdRemainingMs = 880,
            WeaveWindowMs = 950,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Flank,
            IsActivelyMovingToPositional = true,
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            TimeToReachRequiredMs = 420,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = singleRear,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, tightWalk.TrueNorthDirective);
        Assert.True(tightWalk.TrueNorthActiveOrCommitted);
    }

    [Fact]
    public void PhysicallyUnreachableWalkCommitsTrueNorthEarlyAndStep1CongestedLockEmitsEarlyWeaveNow()
    {
        // 1. 距落点 1800ms，但步行需 2400ms（物理不可达）：立即标记 TrueNorthActiveOrCommitted 停止无效预走，并等待末段插槽交真北。
        var farRear = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 1_800, missedPotency: 50);
        var unreachableWalk = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            GcdRemainingMs = 1_800,
            WeaveWindowMs = 950,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            IsActivelyMovingToPositional = true,
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            TimeToReachRequiredMs = 2_400,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = farRear,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });
        Assert.True(unreachableWalk.TrueNorthActiveOrCommitted);
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, unreachableWalk.TrueNorthDirective);

        // 2. Step[0]=非身位填充/读条，Step[1]=爆发插槽拥挤且受锁背面 -> 在 Step[0] 窗口即下发 EarlyWeaveNow 提前开真北！
        ReadOnlySpan<MeleePositionalStep> step1Congested =
        [
            new MeleePositionalStep(300, JobActionPositional.None, 0),
            new MeleePositionalStep(
                2_450,
                JobActionPositional.Rear,
                50,
                flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.BurstCritical | MeleePositionalStepFlags.WeaveCongested)
        ];
        var step1Plan = MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.BurstWeaveCongested, step1Congested);
        var step1Fb = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            GcdRemainingMs = 1_200,
            WeaveWindowMs = 950,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = 0,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = 1_500,
            MechanicsNextLockDurationMs = 3_000,
            MechanicsLockReason = PositionalLockReason.FutureHazard,
            HasHorizonFeedback = true,
            SafeSectorsAtHorizonMask = PositionalSectorMask.Front,
            MechanicsHorizonRecommendedSide = JobActionPositional.Rear,
            StepSafeMask = 0b0000_0001,
            HorizonPositionalEtaMs = 2_450,
            TimeToReachHorizonRequiredMs = -1,
            TimeToReachHorizonAlternateMs = -1,
            Plan = step1Plan,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });
        Assert.Equal(TrueNorthDirectiveMode.EarlyWeaveNow, step1Fb.TrueNorthDirective);
        Assert.True(step1Fb.TrueNorthActiveOrCommitted);
        Assert.Equal((ushort)2_450, step1Fb.HorizonPositionalEtaMs);
        Assert.Equal(JobActionPositional.Rear, step1Fb.HorizonRecommendedSide);
    }

    [Fact]
    public void EarlyWeaveAnchorsTenSecondHorizonAtActivationTime_AndHandlesStepSafeMaskZeroAcrossMeleeJobs()
    {
        // 1. 蝰蛇 3.0s 盘蛇早插：Step[0]=无身位(300ms)，Step[1]=侧面(2800ms, 50p, 拥挤)，Step[2]=背面(5800ms, 50p)，Step[3]=侧面(10500ms, 60p)。
        //    t=0 开出的 10s 真北仅覆盖到 9500ms，绝不可把 10500ms 的 Step[3] 计入打包威力（100p < 140p 远期锁窗 -> HoldReservedForUpcomingLock）！
        ReadOnlySpan<MeleePositionalStep> vprSteps =
        [
            new MeleePositionalStep(300, JobActionPositional.None, 0),
            new MeleePositionalStep(2_800, JobActionPositional.Flank, 50, flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.WeaveCongested),
            new MeleePositionalStep(5_800, JobActionPositional.Rear, 50, flags: MeleePositionalStepFlags.AllowsTrueNorth),
            new MeleePositionalStep(10_500, JobActionPositional.Flank, 60, flags: MeleePositionalStepFlags.AllowsTrueNorth)
        ];
        var vprPlan = MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.BurstWeaveCongested, vprSteps);
        ReadOnlySpan<TimelinePositionalLockWindow> vprFutureLock =
        [
            new TimelinePositionalLockWindow(startPhaseOffsetMs: 25_000, durationMs: 6_000, mode: PositionalLockMode.FrontOnly, requiredCharges: 1, potencyWeight: 140)
        ];
        var vprGuidance = TimelinePositionalGuidanceSnapshot.Create(
            TimelineTrueNorthPolicy.Default, 0L, false, 1L, vprFutureLock, ReadOnlySpan<TimelineTrueNorthReservation>.Empty);

        var vprFb = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = 35_000,
            PhaseElapsedMs = 0,
            CombatElapsedMs = 0,
            GcdRemainingMs = 1_500,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            HasHorizonFeedback = true,
            SafeSectorsAtHorizonMask = PositionalSectorMask.Front,
            StepSafeMask = 0b0000_0001,
            HorizonPositionalEtaMs = 2_800,
            TimeToReachHorizonRequiredMs = -1,
            TimeToReachHorizonAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = vprPlan,
            TimelineGuidance = vprGuidance
        });
        Assert.Equal(TrueNorthDirectiveMode.HoldReservedForUpcomingLock, vprFb.TrueNorthDirective);

        // 2. 龙骑双背连发（樱花 40p + 山境酷刑 40p = 80p）且全步受封（StepSafeMask == 0，HasHorizonFeedback == true）：
        //    不得把 StepSafeMask == 0 误作未填充哨兵，必须计入两步总计 80p >= 75p 后续锁窗 -> 消费真北！
        ReadOnlySpan<MeleePositionalStep> drgSteps =
        [
            new MeleePositionalStep(400, JobActionPositional.Rear, 40, flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.Committed),
            new MeleePositionalStep(2_900, JobActionPositional.Rear, 40, flags: MeleePositionalStepFlags.AllowsTrueNorth | MeleePositionalStepFlags.Committed)
        ];
        var drgPlan = MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.None, drgSteps);
        ReadOnlySpan<TimelinePositionalLockWindow> drgFutureLock =
        [
            new TimelinePositionalLockWindow(startPhaseOffsetMs: 25_000, durationMs: 5_000, mode: PositionalLockMode.FrontOnly, requiredCharges: 1, potencyWeight: 75)
        ];
        var drgGuidance = TimelinePositionalGuidanceSnapshot.Create(
            TimelineTrueNorthPolicy.Default, 0L, false, 1L, drgFutureLock, ReadOnlySpan<TimelineTrueNorthReservation>.Empty);

        var drgFb = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = 35_000,
            PhaseElapsedMs = 0,
            CombatElapsedMs = 0,
            GcdRemainingMs = 400,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All, // Step[0] 仅靠 StepSafeMask=0 判定受封
            HasHorizonFeedback = true,
            SafeSectorsAtHorizonMask = PositionalSectorMask.Front,
            StepSafeMask = 0,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = drgPlan,
            TimelineGuidance = drgGuidance
        });
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, drgFb.TrueNorthDirective);

        // 3. 武僧 1.94s GCD 双猛豹打包（Step[0] 400ms 侧 60p + Step[3] 6220ms 背 60p = 120p <= 9500ms，胜过 110p 远期锁窗）。
        ReadOnlySpan<MeleePositionalStep> mnkSteps =
        [
            new MeleePositionalStep(400, JobActionPositional.Flank, 60, flags: MeleePositionalStepFlags.AllowsTrueNorth),
            new MeleePositionalStep(2_340, JobActionPositional.None, 0),
            new MeleePositionalStep(4_280, JobActionPositional.None, 0),
            new MeleePositionalStep(6_220, JobActionPositional.Rear, 60, flags: MeleePositionalStepFlags.AllowsTrueNorth)
        ];
        var mnkPlan = MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.None, mnkSteps);
        ReadOnlySpan<TimelinePositionalLockWindow> mnkFutureLock =
        [
            new TimelinePositionalLockWindow(startPhaseOffsetMs: 25_000, durationMs: 5_000, mode: PositionalLockMode.FrontOnly, requiredCharges: 1, potencyWeight: 110)
        ];
        var mnkGuidance = TimelinePositionalGuidanceSnapshot.Create(
            TimelineTrueNorthPolicy.Default, 0L, false, 1L, mnkFutureLock, ReadOnlySpan<TimelineTrueNorthReservation>.Empty);

        var mnkFb = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = 35_000,
            PhaseElapsedMs = 0,
            CombatElapsedMs = 0,
            GcdRemainingMs = 400,
            WeaveWindowMs = 850,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            HasHorizonFeedback = true,
            SafeSectorsAtHorizonMask = PositionalSectorMask.Front,
            StepSafeMask = 0,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = mnkPlan,
            TimelineGuidance = mnkGuidance
        });
        Assert.Equal(TrueNorthDirectiveMode.WeaveNow, mnkFb.TrueNorthDirective);
    }

    [Fact]
    public void ComplementaryAlternatingPair_FlipsStep0ToAltWhenStep1IsUnsafeInStepSafeMask()
    {
        // 钐镰客无强化 2 层妖异之镰/处刑人：Step[0]=背(0损备选侧), Step[1]=侧；Step[0] 两侧安全，但 Step[1] 侧面将在 2.5s 后被封锁！
        ReadOnlySpan<MeleePositionalStep> rprPair =
        [
            new MeleePositionalStep(1_200, JobActionPositional.Rear, 60, alternateSide: JobActionPositional.Flank, alternatePenaltyPotency: 0),
            new MeleePositionalStep(3_700, JobActionPositional.Flank, 60)
        ];
        var plan = MeleePositionalPlan.Create(BossId, 10_000, MeleePositionalPlanFlags.HasReorderableCombo, rprPair);

        var fb = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            GcdRemainingMs = 1_200,
            WeaveWindowMs = 950,
            EstimatedLatencyMs = 50,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Rear,
            SafeSectorsNowMask = PositionalSectorMask.All,
            SafeSectorsAtNextPosMask = PositionalSectorMask.All,
            HasHorizonFeedback = true,
            SafeSectorsAtHorizonMask = PositionalSectorMask.All,
            StepSafeMask = 0b0000_0001, // Step[0] 安全，Step[1] 侧面不安全！
            TimeToReachRequiredMs = 0,
            TimeToReachAlternateMs = 300, // 300 + 400 + 50 = 750 < 1200 可达
            MechanicsNextLockInMs = 3_000,
            MechanicsNextLockDurationMs = 2_000,
            Plan = plan,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty
        });

        Assert.True(fb.CanReorderSafely);
        Assert.Equal(JobActionPositional.Flank, fb.RecommendedSide);
        Assert.Equal(JobActionPositional.Flank, fb.EffectiveDesiredSide);
        Assert.Equal(TrueNorthDirectiveMode.None, fb.TrueNorthDirective);
    }

    [Fact]
    public void WallBossAndEncounterJsonLocksAndTagFallbacksDriveGlobalPlanner()
    {
        const string json = """
            {
              "lengthMs": 120000,
              "positionalLocks": [
                { "offsetMs": 22000, "durationMs": 8000, "mode": "frontOnly", "requiredCharges": 1, "potencyWeight": 160 }
              ],
              "events": [
                { "id": "e1", "offsetMs": 10000, "actionId": 1001, "castMs": 5000, "impactOffsetMs": 5000, "kind": "mechanic", "damageType": "magical", "severity": "high", "tags": ["front-only"] },
                { "id": "e2", "offsetMs": 80000, "actionId": 1002, "castMs": 10000, "impactOffsetMs": 10000, "kind": "mechanic", "damageType": "magical", "severity": "low", "tags": ["wall-boss"] }
              ]
            }
            """;
        using var doc = JsonDocument.Parse(json);
        var schedule = TimelineScheduleReader.Read(doc.RootElement, "test.encounter.json");
        Assert.Single(schedule.PositionalLocks);
        Assert.Equal(PositionalLockMode.FrontOnly, schedule.PositionalLocks[0].Mode);

        var singleRear = MeleePositionalPlan.FromSingleSide(BossId, JobActionPositional.Rear, etaMs: 400, missedPotency: 50);

        // t=11s: 处于 front-only 标签事件内，仅 1 层且 22s 还有 160p 锁窗 -> HoldReservedForUpcomingLock！
        var atTagLock = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 1,
            NextChargeRemainingMs = 35_000,
            CombatElapsedMs = 11_000,
            GcdRemainingMs = 400,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = singleRear,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty,
            TimelineSchedule = schedule
        });
        Assert.Equal(PositionalLockReason.Timeline, atTagLock.LockReason);
        Assert.Equal(TrueNorthDirectiveMode.HoldReservedForUpcomingLock, atTagLock.TrueNorthDirective);

        // t=82s: 处于 wall-boss 标签事件窗口内 -> IsWallOrGeometricallyOmni + SuppressDowntimeOrOmni！
        var atWallBoss = GlobalTrueNorthPlanner.Evaluate(new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = BossId,
            AutoTrueNorthEnabled = true,
            TrueNorthCharges = 2,
            CombatElapsedMs = 82_000,
            GcdRemainingMs = 400,
            WeaveWindowMs = 950,
            RemainingWeaveCapacity = 1,
            PlayerCurrentSide = JobActionPositional.Front,
            SafeSectorsNowMask = PositionalSectorMask.Front,
            SafeSectorsAtNextPosMask = PositionalSectorMask.Front,
            TimeToReachRequiredMs = -1,
            TimeToReachAlternateMs = -1,
            MechanicsNextLockInMs = -1,
            Plan = singleRear,
            TimelineGuidance = TimelinePositionalGuidanceSnapshot.Empty,
            TimelineSchedule = schedule
        });
        Assert.True(atWallBoss.IsWallOrGeometricallyOmni);
        Assert.Equal(PositionalLockReason.ArenaWall, atWallBoss.LockReason);
        Assert.Equal(TrueNorthDirectiveMode.SuppressDowntimeOrOmni, atWallBoss.TrueNorthDirective);
    }

    [Fact]
    public void TimelinePositionalGuidanceChannelAndHostDiWorkWithoutCircularDependency()
    {
        var channel = new TimelinePositionalGuidanceChannel();
        channel.ReserveTrueNorth(new TimelineTrueNorthReservation(1, 30_000, 150, phaseBound: true), nowMs: 1_000, runGeneration: 1);
        channel.PlanTrueNorthWindow(new TimelinePositionalLockWindow(20_000, 6_000, PositionalLockMode.RearLocked, 1, 120, phaseBound: false), nowMs: 1_000, runGeneration: 1);
        channel.SetTrueNorthPolicy(TimelineTrueNorthPolicy.Conserve, expiresAtMs: 5_000, phaseBound: true, nowMs: 1_000, runGeneration: 1);

        var snap = channel.GetSnapshot(nowMs: 2_000);
        Assert.Equal(TimelineTrueNorthPolicy.Conserve, snap.Policy);
        Assert.Equal((byte)1, snap.ReservationCount);
        Assert.Equal((byte)1, snap.LockWindowCount);

        // 策略超时后自动回退 Default。
        var expired = channel.GetSnapshot(nowMs: 6_000);
        Assert.Equal(TimelineTrueNorthPolicy.Default, expired.Policy);

        // 切阶段仅清除 phaseBound == true 的条目，保留 phaseBound == false 的锁窗。
        channel.OnPhaseChanged(transitionCount: 1);
        var afterPhase = channel.GetSnapshot(nowMs: 7_000);
        Assert.Equal((byte)0, afterPhase.ReservationCount);
        Assert.Equal((byte)1, afterPhase.LockWindowCount);

        channel.ResetRun(clearedByCircuitBreaker: true);
        Assert.True(channel.ClearedByCircuitBreaker);
        Assert.False(channel.GetSnapshot(nowMs: 8_000).HasGuidance);

        // 真实宿主 DI 容器解析全部新通道与核心服务无循环依赖。
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(new Configuration { Probe = new ProbeSettings { Enabled = false } });
        using var provider = services.BuildServiceProvider();

        Assert.IsType<MeleePositionalPlanChannel>(provider.GetRequiredService<IMeleePositionalPlanChannel>());
        Assert.IsType<TimelinePositionalGuidanceChannel>(provider.GetRequiredService<ITimelinePositionalGuidanceChannel>());
        Assert.NotNull(provider.GetRequiredService<CombatRoutineService>());
        Assert.NotNull(provider.GetRequiredService<MechanicsCoordinator>());
        Assert.NotNull(provider.GetRequiredService<TimelineSessionCoordinator>());
    }

    [Fact]
    [Trait("suite", "slow")]
    public void TimelineScriptHostAndShapeAnalyzerSupportReservePlanAndSetTrueNorthPolicy()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace PositionalGuidanceScriptTests;

            public sealed class PositionalGuidanceScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseFrame("p1").Run(OnFrame);
                }

                private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
                {
                    var elapsed = frame.Encounter.CombatElapsedMs;
                    if (elapsed == 0)
                    {
                        context.ReserveTrueNorth(minCharges: 1, untilPhaseOffsetMs: 30_000, priorityPotency: 150, phaseBound: true);
                        context.PlanTrueNorthWindow(startOffsetMs: 25_000, durationMs: 8_000, mode: PositionalLockMode.FrontOnly, requiredCharges: 1, potencyWeight: 180, phaseBound: true);
                        context.SetTrueNorthPolicy(TimelineTrueNorthPolicy.Conserve, ttlMs: 999_999, phaseBound: false);
                    }
                    else if (elapsed == 100)
                    {
                        // 非法入参必须被丢弃，不得污染有效缓冲。
                        context.ReserveTrueNorth(minCharges: 0, untilPhaseOffsetMs: 10_000);
                        context.ReserveTrueNorth(minCharges: 3, untilPhaseOffsetMs: 10_000);
                        context.PlanTrueNorthWindow(startOffsetMs: -1, durationMs: 5_000);
                        context.PlanTrueNorthWindow(startOffsetMs: 10_000, durationMs: 0);
                        context.SetTrueNorthPolicy((TimelineTrueNorthPolicy)99, ttlMs: 5_000);
                        context.SetTrueNorthPolicy(TimelineTrueNorthPolicy.Greedy, ttlMs: 0);
                    }
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-pos-script-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var scriptPath = Path.Combine(tempDir, "PositionalGuidanceScript.cs");
            File.WriteAllText(scriptPath, source);
            var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
                [new TimelineScriptSource("PositionalGuidanceScript.cs", scriptPath, source)],
                Path.Combine(tempDir, ".cache"),
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
            var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
            Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics.Select(d => d.Message)));

            using var host = new TimelineScriptHost(
                compile.Compiled!,
                extraction.Plan!,
                schedule,
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal));
            var interpreter = new TimelineInterpreter();
            var sessionKey = PackageSessionKey.Create("pos-guidance-script-test");
            Assert.Equal(
                TimelineRejectionReason.None,
                interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, extraction.Plan!, compile.Compiled!), sessionKey));

            interpreter.Tick(MakeSamFrame(1_000, 0), null, host);
            Assert.Equal(1, host.PendingTrueNorthReservations.Length);
            Assert.Equal((byte)1, host.PendingTrueNorthReservations[0].MinCharges);
            Assert.Equal(30_000L, host.PendingTrueNorthReservations[0].UntilPhaseOffsetMs);
            Assert.Equal(1, host.PendingPositionalLockWindows.Length);
            Assert.Equal(PositionalLockMode.FrontOnly, host.PendingPositionalLockWindows[0].Mode);
            Assert.Equal(TimelineTrueNorthPolicy.Conserve, host.PendingTrueNorthPolicy);
            Assert.Equal(TimelineScriptHost.MaxGuidanceTtlMs, host.PendingTrueNorthPolicyTtlMs);
            Assert.False(host.PendingTrueNorthPolicyPhaseBound);

            host.ClearBufferedOutputs();
            interpreter.Tick(MakeSamFrame(1_100, 100), null, host);
            Assert.Equal(0, host.PendingTrueNorthReservations.Length);
            Assert.Equal(0, host.PendingPositionalLockWindows.Length);
            Assert.Null(host.PendingTrueNorthPolicy);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static CombatFrame MakeSamFrame(long atMs, long combatElapsedMs)
    {
        var encounter = new EncounterSnapshot(true, combatElapsedMs, null, 1200u, 1, DutyState.InProgress, 1, false, true, false, 100)
        {
            IsDutyStarted = true,
            IsHighEndDuty = true
        };
        return new CombatFrame(
            new CombatFrameHeader(atMs, 1200u, 1),
            new PlayerSnapshot(1, JobId.Samurai, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000, IsDead: false, InCombat: true)
            {
                Role = JobRole.MeleeDps
            },
            default,
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            ReadOnlyMemory<EntitySnapshot>.Empty,
            ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            encounter,
            default,
            new CombatEventBatch(atMs, atMs, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty),
            default,
            default,
            default);
    }
}
