using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>回放四分钟转场预告与连续回电工具之间的最后一次召唤机会。</summary>
public sealed partial class MachinistCombatRunTests
{
    [Theory]
    [InlineData(60, 1_200, false)]
    [InlineData(70, 1_200, true)]
    [InlineData(80, 1_200, true)]
    [InlineData(80, 600, false)]
    [InlineData(90, 600, true)]
    public void QueenProtectsBothGainsOnlyWhenSawLeavesNoWeave(byte battery, int lockMs, bool beforeSaw)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is ChainSaw or RookAutoturret or SplitShot);
            var frame = SingleTargetFrame(121_500, 1_550, states, 0);
            frame = frame with
            {
                Party = BuildMachinistBardParty(),
                JobGauge = BatteryGauge(battery),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = lockMs, EstimatedLatencyMs = 100, SafetyMarginMs = 50,
                    RemainingWeaveCapacity = 1,
                }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(beforeSaw, result.Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    [Theory]
    [InlineData(60)]
    [InlineData(70)]
    [InlineData(80)]
    [InlineData(90)]
    public void QueenFitsBetweenSawAndExcavatorWhenPossible(byte battery)
    {
        var trace = Run(8_000, enableBurst: false, prepare: world =>
        {
            world.SetGauge(BatteryGauge(battery));
            world.PutOnRecast(SplitShot, BaseGcdMs - 1_500);
            world.PutOnRecast(AirAnchor, 0);
            world.PutOnRecast(Drill, 0);
        });
        var saw = Assert.Single(trace, x => x.Id == ChainSaw);
        var excavator = Assert.Single(trace, x => x.Id == Excavator);
        var queen = Assert.Single(trace, x => x.Id == AutomatonQueen);
        Assert.True(saw.Ms < excavator.Ms);
        Assert.Equal(battery > 80, queen.Ms < saw.Ms);
        Assert.Equal(battery > 60, queen.Ms < excavator.Ms);
        AssertNoBatteryWaste(trace, battery);
    }

    // 第 3、4、6、8–12、14 场召唤时距预告停手时间，毫秒。另测 7.5 秒边界与无预告。
    [Theory]
    [InlineData(5_489, false)]
    [InlineData(4_711, false)]
    [InlineData(3_206, false)]
    [InlineData(4_175, false)]
    [InlineData(4_551, false)]
    [InlineData(1_577, false)]
    [InlineData(1_222, false)]
    [InlineData(3_254, false)]
    [InlineData(2_699, false)]
    [InlineData(7_500, false)]
    [InlineData(7_501, true)]
    [InlineData(-1, true)]
    public void QueenUsesObservedDowntimeBeforeSpendingBattery(int downtimeMs, bool summon)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or HotShot or SplitShot);
            var frame = SingleTargetFrame(245_809, 1_300, states, 0) with
            {
                JobGauge = BatteryGauge(GaugeMax),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = downtimeMs },
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(summon, result.Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    [Fact]
    public void QueenDoesNotSpendBeforeAnEarlierIntermission()
    {
        // 终战还有 14 秒，但 1.2 秒后先转场，回场时仍可攻击 10 秒。
        var timeline = new TimelineSchedule(114_000,
            [new TimelineSegment(101_200, 104_000, TimelineWindowFlags.Untargetable)], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot);
            foreach (var now in new[] { 100_000, 104_000 })
            {
                var frame = SingleTargetFrame(now, 1_250, states, 0) with { JobGauge = BatteryGauge(80) };
                rotation.OnUpdate(frame, 1);
                var result = rotation.Resolve(frame, ogcdKey, 1);
                Assert.Equal(now == 104_000, result.Intent.ActionKey == MachinistActions.Robot.Key);
            }
        }, timeline);
    }

    [Theory]
    [InlineData(1, 1_350, true)]
    [InlineData(2, 1_250, true)]
    [InlineData(2, 2_000, false)]
    public void QueenPrioritizesTheOnlyReliableWeaveBeforeAnchor(int slots, int gcdMs, bool summon)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or HotShot or BarrelStabilizer or SplitShot);
            var frame = SingleTargetFrame(4_500, gcdMs, states, 0);
            frame = frame with
            {
                JobGauge = BatteryGauge(90),
                Party = BuildMachinistBardParty(),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 40, SafetyMarginMs = 10,
                    RemainingWeaveCapacity = slots,
                }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(summon ? MachinistActions.Robot.Key : MachinistActions.Barrel.Key, result.Intent.ActionKey);
        });
    }

    // 当前只剩晚插位，野火能配对时普通召唤不占用它，已挂野火的配对超荷仍在所有召唤之前。
    [Theory]
    [InlineData(false, 70)]
    [InlineData(false, 100)]
    [InlineData(true, 100)]
    public void QueenLeavesTheLastWeaveForWildfireAndItsPair(bool wildfireUp, byte battery)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or Wildfire or Hypercharge or SplitShot or HeatBlast);
            var frame = SingleTargetFrame(1_500, 900, states, HeatCost) with
            {
                JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = battery, Heat = HeatCost }
                },
                ExecutionHistory = wildfireUp ? WildfireHistory(false) : default
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(wildfireUp ? MachinistActions.Hypercharge.Key : MachinistActions.Wildfire.Key,
                result.Intent.ActionKey);
        });
    }

    // 满电接连击 3 会溢 10 电。最后一轮野火只有在下一次合法插入已放不下十秒时才抢防溢位。
    [Theory]
    [InlineData(9_999, 900, false)]
    [InlineData(10_300, 900, true)]
    [InlineData(11_499, 900, true)]
    [InlineData(11_500, 900, false)]
    [InlineData(45_000, 900, false)]
    [InlineData(10_300, 1_800, true)]
    [InlineData(10_599, 1_800, true)]
    [InlineData(10_600, 1_800, true)]
    [InlineData(10_700, 1_800, true)]
    [InlineData(10_799, 1_800, true)]
    [InlineData(10_800, 1_800, false)]
    [InlineData(10_900, 1_800, false)]
    [InlineData(10_824, 1_800, true, 33)]
    [InlineData(10_825, 1_800, false, 33)]
    public void QueenOnlyYieldsOvercapWeaveForLastCompleteWildfire(int remainingMs, int gcdMs, bool wildfire,
        int sampleMs = 0)
    {
        var timeline = new TimelineSchedule(100_000 + remainingMs, [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or Wildfire or Hypercharge or SplitShot or CleanShot or HeatBlast);
            var frame = SingleTargetFrame(100_000, gcdMs, states, HeatCost);
            frame = frame with
            {
                Player = frame.Player with { Combo = new ComboSnapshot(HeatedSlugShot, 20_000) },
                JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = GaugeMax, Heat = HeatCost }
                },
                ExecutionWindow = frame.ExecutionWindow with { WeaveLockBudgetMs = 600 }
            };
            if (sampleMs > 0)
                rotation.OnUpdate(SingleTargetFrame(100_000 - sampleMs, gcdMs + sampleMs, states, HeatCost), 1);
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(wildfire ? MachinistActions.Wildfire.Key : MachinistActions.Robot.Key,
                result.Intent.ActionKey);
        }, timeline);
    }

    [Theory]
    [InlineData(10_599, Wildfire)]
    [InlineData(10_600, Wildfire)]
    [InlineData(10_700, Wildfire)]
    [InlineData(10_799, Wildfire)]
    [InlineData(10_800, AutomatonQueen)]
    [InlineData(10_900, AutomatonQueen)]
    public void LastWildfireStillPairsWhenQueenWouldDelayItUntilTheSecondHalf(int remainingMs, uint first)
    {
        const int stepMs = 50;
        long startMs = 0;
        var trace = Run(remainingMs, enableBurst: true, stepMs: stepMs,
            timeline: new TimelineSchedule(130_000 + remainingMs, [], [], [], []),
            prepare: world =>
            {
                PrepareBatteryCombo(world, GaugeMax);
                world.Advance(700);
                PrepareBurstWeave(world);
                world.PutOnRecast(Wildfire, BurstRecastMs);
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = GaugeMax, Heat = HeatCost }
                });
                startMs = world.MonotonicTimeMs;
            },
            // Run 在推进时钟前调用 onFrame，调度器取的是推进后的 GCD 和战斗时刻。
            onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = 130_000 + ms + stepMs }));

        Assert.Equal(first, trace[0].Id);
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.True(wildfire.Ms - startMs + WildfireDurationMs <= remainingMs);
        Assert.InRange(Assert.Single(trace, x => x.Id == Hypercharge).Ms,
            wildfire.Ms + 1, wildfire.Ms + WildfireDurationMs - 1);
    }

    [Theory]
    [InlineData(600, false)]
    [InlineData(1_200, true)]
    public void QueenRequiresAWeaveBetweenCleanShotAndExcavator(int lockMs, bool summonNow)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or CleanShot or Excavator);
            var frame = SingleTargetFrame(121_500, 1_550, states, 0);
            var player = frame.Player.ObjectId;
            frame = frame with
            {
                Party = BuildMachinistBardParty(),
                Player = frame.Player with { Combo = new ComboSnapshot(HeatedSlugShot, 20_000) },
                Statuses = new[] { new StatusSnapshot(player, ExcavatorReady, player, 20_000, 1) },
                JobGauge = BatteryGauge(90),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = lockMs, EstimatedLatencyMs = 100, SafetyMarginMs = 50,
                    RemainingWeaveCapacity = 1,
                }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(summonNow, result.Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    private static JobGaugePayload BatteryGauge(byte battery) => new(JobGaugeKind.Machinist, 1, null)
    {
        Machinist = new MachinistGauge { Battery = battery },
    };
}
