using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>以停手前真实可见的提示、战技冷却和回场首拍重建自动召唤选择。</summary>
public sealed partial class MachinistCombatRunTests
{
    // 终战不能带电，但即使将要溢电，也不应让打不出首击的召唤抢掉最后一个插槽。
    [Theory]
    [InlineData(1_222, 0, false)]
    [InlineData(6_000, 0, false)]
    [InlineData(6_001, 0, true)]
    [InlineData(6_100, 100, false)]
    [InlineData(6_101, 100, true)]
    public void QueenAtFightEndNeedsTimeForTheFirstHit(int remainingMs, int latencyMs, bool summon)
    {
        var schedule = new TimelineSchedule(100_000 + remainingMs, [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or HotShot or SplitShot);
            var frame = SingleTargetFrame(100_000, 1_300, states, 0);
            frame = frame with
            {
                JobGauge = BatteryGauge(GaugeMax),
                ExecutionWindow = frame.ExecutionWindow with { EstimatedLatencyMs = latencyMs, SafetyMarginMs = 0 }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        }, schedule);
    }

    // 只剩七秒能打首击，真正终战仍要用掉人偶，暂离则带电回场。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void QueenDistinguishesSevenSecondsUntilFightEndFromIntermission(bool terminal)
    {
        var schedule = terminal
            ? new TimelineSchedule(107_000, [], [], [], [])
            : new TimelineSchedule(180_000,
                [new TimelineSegment(107_000, 125_000, TimelineWindowFlags.Untargetable)], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot);
            var frame = SingleTargetFrame(100_000, 1_300, states, 0) with
            {
                Party = BuildMachinistBardParty(),
                JobGauge = BatteryGauge(60)
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(terminal, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        }, schedule);
    }

    // 飞锯后尚未溢出，但掘地会使 70 电升至 110。第二插仍能完整收尾时，第一插可留给枪管。
    [Theory]
    [InlineData(70, 2, 16_649, true)]
    [InlineData(70, 2, 16_650, false)]
    [InlineData(70, 1, 17_000, true)]
    [InlineData(60, 1, 17_000, false)]
    // 33ms 采样时，下一拍出手和解锁各要向上对齐，实际等 1,518 + 627 毫秒。
    [InlineData(70, 1, 18_150, true, 33)]
    [InlineData(70, 1, 18_194, true, 33)]
    [InlineData(70, 1, 18_195, false, 33)]
    public void QueenReservesTheLastFullFinishWeaveBeforeSawAndExcavator(
        byte battery, int slots, int stopMs, bool summon, int sampleMs = 0)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or ChainSaw or BarrelStabilizer or SplitShot);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0);
            frame = frame with
            {
                JobGauge = BatteryGauge(battery),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = stopMs },
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 40, SafetyMarginMs = 10,
                    RemainingWeaveCapacity = slots,
                }
            };
            if (sampleMs > 0)
                rotation.OnUpdate(SingleTargetFrame(100_000 - sampleMs, 1_500 + sampleMs, states, 0), 1);
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon ? MachinistActions.Robot.Key : MachinistActions.Barrel.Key,
                rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        });
    }

    // 第一插喝药占 800ms，加上 50ms 余量，第二插召唤的人偶到 16.85s 才能收尾。
    [Theory]
    [InlineData(16_750, true)]
    [InlineData(16_850, false)]
    public void QueenChecksPotionLockBeforeGivingUpTheFirstWeave(int stopMs, bool summon)
    {
        var scenario = new PotionScenario();
        scenario.World.SetGauge(BatteryGauge(70));
        scenario.World.PutOnRecast(AirAnchor, 0);
        scenario.World.PutOnRecast(Drill, 0);
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            var next = frame with
            {
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = stopMs },
                ExecutionWindow = OpenMachinistWindow() with
                {
                    GcdRemainingMs = 1_500, EstimatedLatencyMs = 40, SafetyMarginMs = 10,
                }
            };
            scenario.Observe(next);
            Assert.Equal(summon ? MachinistActions.Robot.Key : MachinistActions.Potion.Key,
                scenario.Resolve(next).Intent.ActionKey);
        }));
    }

    // 第一插与第二插的末击预计分别在 +16s 和 +16.6s。只有末击确实会失去目标时才抢第一插。
    [Theory]
    [InlineData(TimelineWindowFlags.ActionLocked, 30_000, false)]
    [InlineData(TimelineWindowFlags.Untargetable, 16_500, false)]
    [InlineData(TimelineWindowFlags.Untargetable, 30_000, true)]
    public void QueenKeepsBarrelFirstWhenOnlyThePlayerWillBeLockedOrTargetsReturnInTime(
        TimelineWindowFlags flags, int returnMs, bool summon)
    {
        var schedule = new TimelineSchedule(300_000,
            [new TimelineSegment(116_200, 100_000 + returnMs, flags)], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or ChainSaw or BarrelStabilizer or SplitShot);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0);
            frame = frame with
            {
                JobGauge = BatteryGauge(70),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 0, SafetyMarginMs = 0,
                    RemainingWeaveCapacity = 2,
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon ? MachinistActions.Robot.Key : MachinistActions.Barrel.Key,
                rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        }, schedule);
    }

    // 70 电进入短接敌，空气锚后 90，下一拍飞锯就会溢出。回场首插在 +30.6s。
    // 若这次被迫召唤无法自然收尾，应在上一段还能完整收尾时放掉。
    [Theory]
    [InlineData(17_000, 42_000, 60_000, TimelineWindowFlags.Untargetable, true)]
    [InlineData(17_000, 46_599, 60_000, TimelineWindowFlags.Invulnerable, true)]
    [InlineData(17_000, 46_600, 60_000, TimelineWindowFlags.Untargetable, false)]
    [InlineData(17_000, 42_000, 44_000, TimelineWindowFlags.Untargetable, false)]
    [InlineData(17_000, 42_000, 60_000, TimelineWindowFlags.ActionLocked, false)]
    [InlineData(12_000, 42_000, 60_000, TimelineWindowFlags.Untargetable, false)]
    // 首段退场已有血量预测，仍须看第二段是否挡住回场人偶的末击。
    [InlineData(17_000, 42_000, 60_000, TimelineWindowFlags.Untargetable, true, 119_000)]
    [InlineData(17_000, 46_600, 60_000, TimelineWindowFlags.Untargetable, false, 130_000)]
    public void QueenComparesFullFinishOpportunitiesAcrossTwoIntermissions(
        int firstStop, int secondStop, int secondReturn, TimelineWindowFlags flags, bool summon, int? forecastMs = null)
    {
        var schedule = new TimelineSchedule(300_000, [
            new TimelineSegment(100_000 + firstStop, 130_000, TimelineWindowFlags.Untargetable),
            new TimelineSegment(100_000 + secondStop, 100_000 + secondReturn, flags),
        ], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or HotShot or ChainSaw or SplitShot,
                state => state.CanonicalId is HotShot or ChainSaw
                    ? state with { IsUsable = false, IsOffCooldown = false,
                        CooldownRemainingMs = state.CanonicalId == HotShot ? 20_000 : 32_500 }
                    : state);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0);
            frame = frame with
            {
                JobGauge = BatteryGauge(70),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 0, SafetyMarginMs = 0
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        }, new MachinistLiveTimeline(schedule, hpForecastMs: forecastMs));
    }

    // 70 电先放，停手前回 40 电、短接敌回 40 电、回场回 20 电。
    [Fact]
    public void QueenSpendsSeventyThenRefillsOnTheReturningAnchorWithoutWaste()
    {
        var schedule = new TimelineSchedule(180_000, [
            new TimelineSegment(17_000, 27_000, TimelineWindowFlags.Untargetable),
            new TimelineSegment(34_000, 54_000, TimelineWindowFlags.Untargetable),
        ], [], [], []);
        var trace = Run(56_000, enableBurst: false, timeline: schedule, stepMs: 50,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                world.SetGauge(BatteryGauge(70));
                world.PutOnRecast(SplitShot, BaseGcdMs);
                world.PutOnRecast(Drill, 0);
                world.PutOnRecast(AirAnchor, AirAnchorRecastMs - 12_000);
                world.PutOnRecast(ChainSaw, ChainSawRecastMs - 27_000);
            },
            onFrame: (world, elapsed) =>
            {
                world.SetEncounter(world.Encounter with { CombatElapsedMs = elapsed });
                var available = elapsed is < 17_000 or >= 27_000 and < 34_000 or >= 54_000;
                var enemy = EnemyEntity(DummyId, new(0, 0, 3));
                world.SetEntities([PlayerEntity(), enemy with { Snapshot = enemy.Snapshot with { IsTargetable = available } }]);
            });

        var gains = trace.Where(x => x.Id is AutomatonQueen or AirAnchor or HeatedCleanShot or ChainSaw or Excavator).ToArray();
        Assert.Equal(new[] { AutomatonQueen, HeatedCleanShot, AirAnchor, HeatedCleanShot,
            ChainSaw, Excavator, AirAnchor, AutomatonQueen }, gains.Select(x => x.Id));
        Assert.InRange(gains[0].Ms, 0, 1_000);
        Assert.InRange(gains[4].Ms, 27_000, 27_200);
        Assert.InRange(gains[6].Ms, 54_000, 54_200);
        AssertNoBatteryWaste(trace, 70);
    }

    // 按可插人偶时已知的停手时间评估，不提前引用之后修订的预告。
    [Theory]
    [InlineData(229_501, 1_845, 10_762, 18_247, 33_455, false)]
    [InlineData(230_000, 2_118, 10_591, 18_069, 33_055, false)]
    [InlineData(229_501, 1_845, 10_762, 18_247, -1, false)]
    [InlineData(229_501, 1_845, 10_762, 18_247, 17_932, true)]
    [InlineData(230_000, 2_118, 10_591, 18_069, 17_370, true)]
    public void QueenOnlyBringsSummonForwardWithAdvanceWarning(
        int now, int gcdMs, int anchorMs, int sawMs, int warningMs, bool summon)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or SlugShot or CleanShot or HotShot or ChainSaw,
                state => state.CanonicalId is HotShot or ChainSaw
                    ? state with { IsUsable = false, IsOffCooldown = false,
                        CooldownRemainingMs = state.CanonicalId == HotShot ? anchorMs : sawMs }
                    : state);
            var frame = SingleTargetFrame(now, gcdMs, states, 0);
            frame = frame with
            {
                Player = frame.Player with { Combo = new ComboSnapshot(HeatedSplitShot, 29_000) },
                JobGauge = BatteryGauge(70),
                Party = BuildMachinistBardParty(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = warningMs },
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    // 预告变更时已过自然末击的安全点。原连击、空气锚及下一套连击共回 40 电。
    [Theory]
    [InlineData(232_531, 1_225, 7_732, 14_902, 70, HeatedSlugShot, true)]
    [InlineData(235_500, 1_426, 5_091, 11_870, 80, 0, true)]
    [InlineData(232_531, 1_225, 7_732, 14_902, 60, HeatedSlugShot, false)]
    [InlineData(235_500, 1_426, 5_091, 11_870, 50, 0, false)]
    public void QueenReevaluatesLateHintsUsingRemainingWeaponskills(
        int now, int gcdMs, int anchorMs, int warningMs, byte battery, uint combo, bool summon)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or SlugShot or CleanShot or HotShot,
                state => state.CanonicalId == HotShot
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = anchorMs }
                    : state);
            var frame = SingleTargetFrame(now, gcdMs, states, 0);
            frame = frame with
            {
                Player = frame.Player with { Combo = new ComboSnapshot(combo, combo == 0 ? 0 : 28_000) },
                JobGauge = BatteryGauge(battery),
                Party = BuildMachinistBardParty(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = warningMs },
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    // +900 分裂弹，+3400 首层钻头，+5900 独头弹。第三段赶不上停手，满电也可以留。
    [Theory]
    [InlineData(1, 1_900, false)]
    [InlineData(2, 1_900, false)]
    [InlineData(1, 6_000, true)]
    public void QueenCountsTheFirstDrillChargeBeforeTheComboFinisher(int targets, int chargeMs, bool summon)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or SlugShot or CleanShot or SpreadShot or Drill or HotShot or ChainSaw,
                state => state.CanonicalId switch
                {
                    Drill => state with
                    {
                        CurrentCharges = 0, MaximumCharges = 2, NextChargeRemainingMs = chargeMs,
                        IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = chargeMs
                    },
                    HotShot or ChainSaw => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 12_000 },
                    _ => state
                });
            var frame = SingleTargetFrame(100_000, 900, states, 0) with
            {
                BurstDisabled = true,
                Entities = Pack(targets).Select(x => x.Snapshot).ToArray(),
                JobGauge = BatteryGauge(GaugeMax),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 8_000 }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    // 三目标先打全金属，飞锯和掘地共回 40 电。满层钻头不会挤掉其中一拍。
    [Theory]
    [InlineData(80, true)]
    [InlineData(60, false)]
    public void QueenCountsBothSawHitsAheadOfFullDrillInAPack(byte battery, bool summon)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or SpreadShot or Drill or HotShot or ChainSaw or FullMetalField,
                state => state.CanonicalId switch
                {
                    Drill => state with { CurrentCharges = 2, MaximumCharges = 2 },
                    HotShot => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 12_000 },
                    _ => state
                });
            var player = SimulatedPlayer.Default.ObjectId;
            var frame = SingleTargetFrame(100_000, 1_500, states, 0) with
            {
                Entities = Pack(3).Select(x => x.Snapshot).ToArray(),
                JobGauge = BatteryGauge(battery),
                Statuses = new[] { new StatusSnapshot(player, FullMetalMachinist, player, 20_000, 1) },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 8_500 }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    // 完整动作表下对照停手前三拍。回场时旧连击已断，锚和下一轮飞锯都还没好。
    [Theory]
    [InlineData(1, 0, 100, HeatedSplitShot, Drill, HeatedSlugShot)]
    [InlineData(2, 1, 100, Drill, HeatedSplitShot, HeatedSlugShot)]
    [InlineData(1, 2, 100, Drill, Drill, HeatedSplitShot)]
    [InlineData(3, 2, 80, FullMetalField, ChainSaw, Excavator)]
    public void QueenDispatchMatchesTheThreeWeaponskillsBeforeDowntime(
        int targets, int charges, byte battery, uint first, uint second, uint third)
    {
        const int stepMs = 50;
        var pack = targets >= 3;
        var stop = pack ? 8_500 : 8_000;
        var schedule = new TimelineSchedule(240_000,
            [new TimelineSegment(100_000 + stop, 137_000, TimelineWindowFlags.Untargetable)], [], [], []);
        var trace = Run(stop, enableBurst: false, timeline: schedule, stepMs: stepMs, prepare: world =>
        {
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 100_000 });
            world.SetEntities(Pack(targets));
            world.SetGauge(BatteryGauge(battery));
            world.PutOnRecast(SplitShot, BaseGcdMs - (pack ? 1_500 : 900));
            world.PutOnRecast(Drill, charges == 0 ? DrillRecastMs - 1_900 : charges * DrillRecastMs);
            world.PutOnRecast(AirAnchor, 0);
            if (pack)
            {
                var player = world.Player.ObjectId;
                world.SetStatuses([new StatusSnapshot(player, FullMetalMachinist, player, 20_000, 1)]);
            }
            else
                world.PutOnRecast(ChainSaw, 0);
        }, onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = 100_000 + ms + stepMs }));

        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(new[] { first, second, third }, gcds.Select(x => x.Id));
        if (pack)
            Assert.True(Assert.Single(trace, x => x.Id == AutomatonQueen).Ms < gcds[0].Ms);
        else
            Assert.DoesNotContain(trace, x => x.Id == AutomatonQueen);
        AssertNoBatteryWaste(trace, battery);
    }

    // 临停前还有十二秒，只能打部分。回场首个 GCD 才能打锚时，也要计入这 20 电。
    [Theory]
    [InlineData(80, 30_000, false)]
    [InlineData(90, 30_000, true)]
    [InlineData(90, 30_001, false)]
    public void QueenCountsTheFirstBatteryGainBeforeTheReturnWeave(byte battery, int anchorMs, bool summon)
    {
        var schedule = new TimelineSchedule(300_000,
            [new TimelineSegment(112_000, 130_000, TimelineWindowFlags.Untargetable)], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or HotShot,
                state => state.CanonicalId == HotShot
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = anchorMs }
                    : state);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0) with { JobGauge = BatteryGauge(battery) };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        }, schedule);
    }

    [Theory]
    [InlineData(80, 121_000, false)]
    [InlineData(90, 121_000, true)]
    [InlineData(90, 121_000, true, 124_000)]
    [InlineData(90, 128_000, false)]
    public void QueenCarriesBatteryPastAShortReengagement(
        byte battery, int secondStopMs, bool summon, int secondReturnMs = 140_000)
    {
        var schedule = new TimelineSchedule(300_000, [
            new TimelineSegment(112_000, 118_000, TimelineWindowFlags.Untargetable),
            new TimelineSegment(secondStopMs, secondReturnMs, TimelineWindowFlags.Untargetable),
        ], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or HotShot,
                state => state.CanonicalId == HotShot
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 22_000 }
                    : state);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0) with { JobGauge = BatteryGauge(battery) };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        }, schedule);
    }

    // 最后一次回场先打空气锚补到 100，600ms 后才能插人偶。首击必须严格早于终战。
    [Theory]
    [InlineData(5_999, false, true)]
    [InlineData(6_000, false, true)]
    [InlineData(6_001, false, true)]
    [InlineData(6_600, false, true)]
    [InlineData(6_601, false, false)]
    [InlineData(6_600, true, true)]
    [InlineData(6_601, true, false)]
    public void QueenChecksTheFirstHitAfterEveryShortReturn(int lastWindowMs, bool extraStops, bool summon)
    {
        var windows = new List<TimelineSegment>
        {
            new(112_000, 118_000, TimelineWindowFlags.Untargetable),
            new(121_000, extraStops ? 124_000 : 140_000, TimelineWindowFlags.Untargetable),
        };
        if (extraStops)
        {
            windows.Add(new(126_000, 128_000, TimelineWindowFlags.Untargetable));
            windows.Add(new(129_000, 140_000, TimelineWindowFlags.Untargetable));
        }
        var schedule = new TimelineSchedule(140_000 + lastWindowMs, windows, [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or HotShot,
                state => state.CanonicalId == HotShot
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
                    : state);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0);
            frame = frame with
            {
                JobGauge = BatteryGauge(80),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 0, SafetyMarginMs = 0
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        }, schedule);
    }

    // 停手持续至终战时仍可利用最后七秒。缺少回场信息时沿用普通暂离保护。
    [Theory]
    [InlineData(7_000, 80, true, true)]
    [InlineData(7_000, 100, true, true)]
    [InlineData(6_000, 100, true, false)]
    [InlineData(7_000, 100, false, false)]
    public void QueenUsesTheLastAttackableSecondsOnlyForKnownFinalDowntime(
        int stopMs, byte battery, bool knownFinal, bool summon)
    {
        var schedule = knownFinal ? new TimelineSchedule(120_000,
            [new TimelineSegment(100_000 + stopMs, 125_000, TimelineWindowFlags.Untargetable)], [], [], []) : null;
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or HotShot);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0) with
            {
                JobGauge = BatteryGauge(battery),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = stopMs }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        }, schedule);
    }

    // +11.5s 打二段，+14s 战技转好。回场三段补满后，下拍空气锚会溢电，须在留电保护前有可靠插槽。
    [Theory]
    [InlineData(18_000, 7_400, 600, true)]
    [InlineData(18_000, 7_500, 600, true)]
    [InlineData(18_000, 7_900, 600, true)]
    // +18.6s 还剩 7.3s。若 +40.6s 已赶不上首击，这一插就是最后机会，可以在空气锚前放掉。
    [InlineData(18_000, 7_900, 600, false, 146_600)]
    [InlineData(18_000, 7_900, 600, true, 146_601)]
    [InlineData(18_000, 8_100, 600, true)]
    [InlineData(18_000, 8_101, 600, false)]
    [InlineData(18_000, 8_500, 600, false)]
    [InlineData(13_600, 8_500, 600, true)]  // 剩 400ms 放不下，等 +14.6s。
    [InlineData(13_600, 8_501, 600, false)]
    [InlineData(13_000, 7_900, 600, false)] // 还有 1s 可以直接插。
    [InlineData(13_400, 7_900, 600, true)]  // 剩余时间须严格大于人偶动作锁和余量之和。
    [InlineData(13_399, 7_900, 600, false)]
    [InlineData(13_300, 7_900, 600, true, 300_000, 100)]
    [InlineData(13_299, 7_900, 600, false, 300_000, 100)]
    [InlineData(12_050, 7_550, 600, true)]  // 上拍战技锁尚余 50ms。
    [InlineData(12_050, 7_551, 600, false)]
    [InlineData(18_000, 9_000, 1_250, true)] // 两次锁占满整拍。
    public void QueenCountsBatteryUntilTheFirstUsableReturnWeave(
        int returnMs, int windowMs, int lockMs, bool summon, int fightEndMs = 300_000, int marginMs = 0)
    {
        var schedule = new TimelineSchedule(fightEndMs, [
            new TimelineSegment(112_000, 100_000 + returnMs, TimelineWindowFlags.Untargetable),
            new TimelineSegment(100_000 + returnMs + windowMs, 140_000, TimelineWindowFlags.Untargetable),
        ], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or SlugShot or CleanShot or HotShot,
                state => state.CanonicalId == HotShot
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = returnMs + 2_500 }
                    : state);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0);
            frame = frame with
            {
                BurstDisabled = true,
                JobGauge = BatteryGauge(80),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = lockMs, EstimatedLatencyMs = 0, SafetyMarginMs = marginMs
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        }, schedule);
    }

    [Theory]
    [InlineData(30_000L, true)]
    [InlineData(29_999L, false)]
    [InlineData(11_999L, false)]
    [InlineData(null, false)]
    public void QueenOnlyProjectsAnObservedReturnWhenItFollowsTheStop(long? endInMs, bool summon)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or HotShot,
                state => state.CanonicalId == HotShot
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                    : state);
            var frame = SingleTargetFrame(100_000, 1_500, states, 0) with
            {
                JobGauge = BatteryGauge(90),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 12_000, NextDowntimeEndInMs = endInMs }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void QueenOnlyCountsTheRemainingShortShotsBeforeReturningToNormalGcd(byte stacks, bool summon)
    {
        // 剩一发时连击落在 2.4/4.9/7.4 秒，剩三发时第三段要到 10.4 秒。
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot or SlugShot or CleanShot or HeatBlast);
            var player = SimulatedPlayer.Default.ObjectId;
            var frame = SingleTargetFrame(100_000, 900, states, 0, gcdDurationMs: BlazingGcdMs) with
            {
                Statuses = new[] { new StatusSnapshot(player, OverheatedStatus, player, 8_000, stacks) },
                JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge(0, GaugeMax, true, false, 8_000, 0, 0),
                },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 9_000 }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    [Theory]
    [InlineData(100_000, false, null)]
    [InlineData(102_000, false, 116_000L)]
    [InlineData(104_000, true, 113_000L)]
    [InlineData(113_000, true, null)]
    [InlineData(114_000, false, 116_000L)]
    [InlineData(115_999, false, 116_000L)]
    [InlineData(116_000, false, null)]
    [InlineData(117_000, false, null)]
    [InlineData(122_000, false, 135_000L)]
    public void DowntimeEndIncludesOnlyContiguousGlobalAndCurrentPhaseWindows(
        long atMs, bool targetOnly, long? expectedEndMs)
    {
        var view = new AcrTimelineView();
        Assert.Null(view.DowntimeEndMs(100_000, atMs, targetOnly));
        // 现在是 100 秒，阶段已过 1 秒。偏移 15 秒的两秒死亡窗应为全局 [114s, 116s)。
        var graph = new TimelinePhaseGraph("p2", [
            new TimelinePhase("p2", null, null, [
                new TimelinePhaseScript(6_000, 5_000, TimelineWindowFlags.Untargetable),
                new TimelinePhaseScript(15_000, 2_000, TimelineWindowFlags.PlayerDead),
                new TimelinePhaseScript(17_000, 10_000, TimelineWindowFlags.Invulnerable, "add"),
            ], [], [], []),
        ]);
        var timeline = new TimelineSchedule(130_000, [
            new TimelineSegment(122_000, 135_000, TimelineWindowFlags.Untargetable),
            new TimelineSegment(113_000, 115_000, TimelineWindowFlags.ActionLocked),
            new TimelineSegment(108_000, 113_000, TimelineWindowFlags.Invulnerable),
            new TimelineSegment(102_000, 105_000, TimelineWindowFlags.Untargetable),
        ], [], [], [], [], graph);
        view.Refresh(new QueenTransitionTimeline(timeline));
        Assert.Equal(expectedEndMs, view.DowntimeEndMs(100_000, atMs, targetOnly));
    }

    private sealed class QueenTransitionTimeline(TimelineSchedule schedule) : ICombatTimeline
    {
        public TimelineSchedule Current => schedule;
        public TimelinePhaseState PhaseState => new("p2", 1_000, 1);
    }
}
