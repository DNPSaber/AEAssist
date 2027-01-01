using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证动画锁、采样间隔和宿主安全余量共同限制野火插入时机。</summary>
public sealed partial class MachinistCombatRunTests
{
    // 满电接连击第三段会溢电。只有下一拍放不下最后一次完整野火时，人偶才须让出本拍。
    [Theory]
    [InlineData(10_464, 740, 16, 1_450, 464)]
    [InlineData(10_600, 740, 16, 1_450, 464)]
    [InlineData(11_400, 740, 16, 1_450, 464)]
    [InlineData(11_400, 600, 33, 1_400, 429)]
    [InlineData(14_000, 740, 16, 1_450, 0)]
    public void OvercapQueenReservesLateWeaveOnlyForLastWildfire(
        int remainingMs, int lockMs, int stepMs, int remain, int submitMs)
    {
        const int now = 100_000;
        var schedule = new TimelineSchedule(now + remainingMs, [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or Wildfire or Hypercharge or SplitShot or CleanShot or HeatBlast);
            ObserveVanillaWildfireLock(rotation, states, now, remain, lockMs, stepMs);

            // 等到第一个 GCD 剩余时间不超过 1,000 ms 的采样帧，或在非末轮立即召唤人偶。
            for (var offset = 0; offset <= submitMs; offset += stepMs)
            {
                var frame = WildfireLockFrame(states, now + offset, remain - offset, 0, 11);
                frame = frame with
                {
                    Player = frame.Player with { Combo = new ComboSnapshot(HeatedSlugShot, 20_000) },
                    JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                    {
                        Machinist = new MachinistGauge { Heat = HeatCost, Battery = GaugeMax }
                    }
                };
                rotation.OnUpdate(frame, 1);
                var result = rotation.Resolve(frame, ogcdKey, 1);
                if (offset < submitMs)
                    Assert.True(result.Outcome == ResolverOutcome.NoDecision,
                        $"offset={offset}, actual={result.Intent.ActionKey.Value}");
                else
                    Assert.Equal(submitMs > 0 ? MachinistActions.Wildfire.Key : MachinistActions.Robot.Key,
                        result.Intent.ActionKey);
            }
        }, schedule);
    }

    // 只有提前单插能挽回第二次野火时，才缩短常规落地余量。
    [Theory]
    [InlineData(240_100, false, false)]
    [InlineData(240_300, true, true)]
    [InlineData(240_300, true, true, true)]
    [InlineData(240_700, false, true)]
    // 33 ms 采样时，120 s 复唱落在两帧之间。下一帧恰逢关窗时须早插，晚关 1 ms 即可按常规余量出手。
    [InlineData(240_450, true, true, false, 33)]
    [InlineData(240_450, true, true, true, 33)]
    [InlineData(240_451, false, true, false, 33)]
    [InlineData(240_252, false, false, false, 33)]
    [InlineData(240_253, true, true, false, 33)]
    [InlineData(240_402, true, true, false, 18)]
    public void WildfireSingleWeaveKeepsNextBurstBeforeItsWindowCloses(
        int secondEndMs, bool useTightWindow, bool expectSecond, bool priorWeave = false, int stepMs = 16)
    {
        const int now = 120_000;
        const int firstEndMs = 120_500;
        const int remain = 1_400;
        var schedule = new TimelineSchedule(300_000, [], [], [], [
            new TimelineBurstWindow(118_000, firstEndMs, TimelineBurstMode.Allowed),
            new TimelineBurstWindow(239_000, secondEndMs, TimelineBurstMode.Allowed),
        ]);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or SplitShot);
            ObserveVanillaWildfireLock(rotation, states, now, remain, priorWeave ? 600 : 740, stepMs);

            for (var offset = 0; now + offset < firstEndMs; offset += stepMs)
            {
                var frame = WildfireLockFrame(states, now + offset, remain - offset, 0, 11);
                if (priorWeave)
                    frame = frame with
                    {
                        ExecutionWindow = frame.ExecutionWindow with { ConfirmedWeaveCount = 1, RemainingWeaveCapacity = 1 }
                    };
                rotation.OnUpdate(frame, 1);
                var result = rotation.Resolve(frame, ogcdKey, 1);
                if (result.Outcome == ResolverOutcome.NoDecision)
                    continue;

                Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
                var recastFrames = (BurstRecastMs + stepMs - 1) / stepMs;
                var nextFrameMs = now + offset + recastFrames * stepMs;
                TestContext.Current.TestOutputHelper?.WriteLine($"WF=+{offset}, next={nextFrameMs}, end={secondEndMs}");
                Assert.InRange(offset, useTightWindow ? 192 : 400, firstEndMs - now - 1);
                Assert.True((nextFrameMs < secondEndMs) == expectSecond,
                    $"WF=+{offset}, next={nextFrameMs}, end={secondEndMs}");
                if (!expectSecond)
                    return;

                // 按首发的实际时刻推进复唱，下一轮在后半拍解锁，必须能在关窗前再交一次。
                var second = WildfireLockFrame(states, nextFrameMs, 992, 0, 11 + BurstRecastMs / BaseGcdMs);
                rotation.OnUpdate(second, 1);
                Assert.Equal(MachinistActions.Wildfire.Key, rotation.Resolve(second, ogcdKey, 1).Intent.ActionKey);
                return;
            }
            Assert.Fail("Wildfire missed its first burst window.");
        }, schedule);
    }

    // 宿主按理论锁给出两插。实测解锁后的第一帧仍能插入超荷时，末轮野火才可以当帧出手。
    [Theory]
    [InlineData(740, 1_450, 16, 100, 2_000, false)]
    [InlineData(740, 1_550, 16, 250, 0, false)]
    [InlineData(600, 1_400, 33, 100, 0, false)]
    [InlineData(600, 1_411, 33, 100, 0, true)]
    [InlineData(600, 1_407, 33, 100, 0, true)]
    [InlineData(600, 1_406, 33, 100, 0, false)]
    [InlineData(740, 1_532, 16, 100, 0, true)]
    [InlineData(740, 1_531, 16, 100, 0, false)]
    [InlineData(600, 1_396, 16, 100, 0, true)]
    [InlineData(600, 1_388, 16, 100, 0, true)]
    [InlineData(600, 1_387, 16, 100, 0, false)]
    public void WildfirePairRequiresASecondWeaveAtTheFirstUnlockedFrame(
        int lockMs, int remainMs, int stepMs, int safetyMs, int freeMs, bool canPair)
    {
        const int now = 100_000;
        var schedule = new TimelineSchedule(now + (canPair ? WildfireDurationMs : 60_000), [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or SplitShot);
            ObserveVanillaWildfireLock(rotation, states, now, remainMs, lockMs, stepMs);

            var frame = SingleTargetFrame(now, remainMs, states, HeatCost, gcdCycle: 11);
            var player = frame.Player.ObjectId;
            frame = frame with
            {
                Statuses = freeMs > 0 ? new[] { new StatusSnapshot(player, Hypercharged, player, freeMs, 0) } : [],
                ExecutionWindow = new CombatScheduler().CalculateWindow(new ExecutionHostState(
                    now, player, remainMs, BaseGcdMs, 0, false, SafetyMarginMs: safetyMs, GcdCycle: 11)),
            };
            Assert.Equal(2, frame.ExecutionWindow.RemainingWeaveCapacity);
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (canPair)
                Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
            else
                Assert.True(result.Outcome == ResolverOutcome.NoDecision,
                    $"gcd={remainMs}, lock={lockMs}, actual={result.Intent.ActionKey.Value}");
        }, schedule);
    }

    // 副本内亲疏自行可用，普通攻击实测锁比预算略长。野火这一插再长 35 ms 仍应能同拍接超荷。
    [Theory]
    [InlineData(620, 25, 0)]
    [InlineData(620, 25, 35)]
    [InlineData(630, 33, 35)]
    [InlineData(650, 16, 35)]
    public void WildfireAllowsForLockJitterWhenArmsLengthIsReady(int lockMs, int stepMs, int extraMs)
    {
        var trace = Run(16_000, enableBurst: true, stepMs: stepMs, prepare: world =>
        {
            world.SetDefaultAnimationLockMs(lockMs);
            PrepareWildfireOnlyWeave(world, inDuty: true);
        }, onAction: (world, id) =>
        {
            if (id == HeatedSplitShot)
                world.SetDefaultAnimationLockMs(lockMs + extraMs);
            if (id == Wildfire)
                world.SetDefaultAnimationLockMs(lockMs);
        });
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var heat = trace.First(x => x.Id == Hypercharge);
        var first = trace.First(x => x.Kind == SimulatedActionKind.Gcd && x.Ms > wildfire.Ms);
        Assert.True(wildfire.Ms < heat.Ms && heat.Ms < first.Ms,
            $"WF={wildfire.Ms}, HC={heat.Ms}, first={first.Ms}");
        AssertFullWildfire(trace, wildfire.Ms);
    }

    // 后半拍已经开启，全金属是下一发战技，跨拍所需余量还要计入自定义安全值。
    [Theory]
    [InlineData(100, 0)]
    [InlineData(120, 16)]
    [InlineData(150, 48)]
    // 250 ms 安全余量时，单插至少要留 930 ms。静态窄窗仍可晚插时也须保留一帧余量。
    [InlineData(250, 0, 940, 64)]
    [InlineData(250, 16, 972, 64)]
    [InlineData(250, 32, 988, 64)]
    public void WildfireReservesFullMetalWeaveUntilLandingFits(
        int safetyMs, int expectedWaitMs, int gcdMs = 996, int windowMs = 120)
    {
        const int now = 120_000;
        var schedule = new TimelineSchedule(240_000, [], [], [], [
            new TimelineBurstWindow(now - 2_000, now + windowMs, TimelineBurstMode.Allowed),
        ]);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or FullMetalField or SplitShot or GaussRound,
                state => state.CanonicalId == GaussRound
                    ? state with { CurrentCharges = 3, MaximumCharges = 3 } : state);
            var scheduler = new CombatScheduler();
            for (var offset = -16; offset <= expectedWaitMs; offset += 16)
            {
                var frame = SingleTargetFrame(now + offset, gcdMs - offset, states, HeatCost);
                var player = frame.Player.ObjectId;
                frame = frame with
                {
                    Statuses = new[] { new StatusSnapshot(player, FullMetalMachinist, player, 2_000 - offset, 0) },
                    ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(
                        now + offset, player, gcdMs - offset, BaseGcdMs, 0, false, SafetyMarginMs: safetyMs)),
                };
                rotation.OnUpdate(frame, 1);
                if (offset < 0)
                    continue;
                Assert.Equal(1, frame.ExecutionWindow.RemainingWeaveCapacity);
                var result = rotation.Resolve(frame, ogcdKey, 1);
                if (offset < expectedWaitMs)
                    Assert.True(result.Outcome == ResolverOutcome.NoDecision,
                        $"offset={offset}, actual={result.Intent.ActionKey.Value}");
                else
                    Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
            }
        }, schedule);
    }
}
