using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>飞锯的合法出手时点、团辅顺延和转场回归。</summary>
public sealed partial class MachinistCombatRunTests
{
    // 独立 CD 已进客户端排队窗也可能晚于这一拍。整备不能让填充停到未来的飞锯转好。
    [Theory]
    [InlineData(400, 400, false, ChainSaw)]
    [InlineData(400, 401, false, HeatedSplitShot)]
    [InlineData(0, 300, false, HeatedSplitShot)]
    [InlineData(400, 1_710, true, HeatedSplitShot)]
    public void SawNeverHoldsTheGcdForItsOwnRecast(int gcdMs, int sawMs, bool reassembled, uint expected)
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is ChainSaw or SplitShot,
                s => s.CanonicalId == ChainSaw
                    ? s with { IsUsable = sawMs <= 450, CooldownRemainingMs = sawMs }
                    : s);
            var frame = SingleTargetFrame(319_800, gcdMs, states, 0);
            if (reassembled)
            {
                var player = frame.Player.ObjectId;
                frame = frame with { Statuses = new[] { new StatusSnapshot(player, Reassembled, player, 4_000, 1) } };
            }
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, states.Single(x => x.ActionKey == result.Intent.ActionKey).ResolvedId);
        });
    }

    // 飞锯比其他工具更早恢复，整备不能因为远处还有锚或第一层钻头就空等飞锯。
    [Theory]
    [InlineData(3_200, 20_000)]
    [InlineData(3_900, 20_000)]
    [InlineData(12_000, 3_200)]
    public void ReassembleDoesNotWaitForSawWhenAnotherToolRecoversLater(int anchorMs, int drillMs)
    {
        var trace = Run(3_100, enableBurst: false, stepMs: 10, prepare: world =>
        {
            var player = world.Player.ObjectId;
            world.SetStatuses([new StatusSnapshot(player, Reassembled, player, 4_000, 1)]);
            world.PutOnRecast(SplitShot, BaseGcdMs - 400);
            world.PutOnRecast(ChainSaw, ChainSawRecastMs - 1_710);
            world.PutOnRecast(AirAnchor, AirAnchorRecastMs - anchorMs);
            world.PutOnRecast(Drill, DrillRecastMs - drillMs);
        }, onAction: (world, id) =>
        {
            if (id == HeatedSplitShot)
                Assert.False(world.TryGetStatus(Reassembled, (uint)world.Player.ObjectId, out _));
        });
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(new[] { HeatedSplitShot, ChainSaw }, gcds.Select(x => x.Id));
        Assert.InRange(gcds[0].Ms, 400, 410);
        Assert.InRange(gcds[1].Ms - gcds[0].Ms, BaseGcdMs, BaseGcdMs + 10);
    }

    // 团辅 2 秒后开。若下拍要打锚，或推迟后在停手前少一轮锯／掘地，就用本拍启动复唱。
    [Theory]
    [InlineData(90_000, 12_000, true, HeatedSplitShot)]
    [InlineData(90_000, 2_500, true, ChainSaw)]
    [InlineData(90_000, 12_000, false, ChainSaw)]
    [InlineData(61_000, 12_000, true, ChainSaw)]
    [InlineData(63_500, 12_000, true, ChainSaw)]
    [InlineData(66_000, 12_000, true, HeatedSplitShot)]
    [InlineData(90_000, 12_000, true, ChainSaw, 4_900)]
    public void SawDefersForSupportOnlyWithASafeNextSlot(
        int uptimeMs, int anchorMs, bool filler, uint expected, int fullMetalMs = 0)
    {
        const int at = 123_000;
        var timeline = new TimelineSchedule(250_000,
            [new TimelineSegment(at + uptimeMs, at + uptimeMs + 10_000, TimelineWindowFlags.Untargetable)],
            [], [], [new TimelineBurstWindow(125_000, 145_000, TimelineBurstMode.Allowed)]);
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            foreach (var gcdMs in new[] { 400, 0 })
            {
                var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                    id => id is ChainSaw or HotShot || (id == SplitShot && filler) || (id == FullMetalField && fullMetalMs > 0),
                    s => s.CanonicalId == HotShot
                        ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = gcdMs + anchorMs }
                        : s);
                var frame = SingleTargetFrame(at - gcdMs, gcdMs, states, 0) with { Party = BuildMachinistBardParty() };
                if (fullMetalMs > 0)
                {
                    var player = frame.Player.ObjectId;
                    frame = frame with
                    {
                        Statuses = new[] { new StatusSnapshot(player, FullMetalMachinist, player, gcdMs + fullMetalMs, 1) }
                    };
                }
                rotation.OnUpdate(frame, 1);
                var result = rotation.Resolve(frame, gcdKey, 1);
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal(expected, states.Single(x => x.ActionKey == result.Intent.ActionKey).ResolvedId);
            }
        }, timeline);
    }

    // 团辅前 2 秒开始，锚和钻头错开飞锯，关闭量谱以固定普通战技节拍。最后一拍恰逢终战时不计入。
    [Theory]
    [InlineData(60_000, 1, 1, true, true)]
    [InlineData(61_000, 2, 1, false, false)]
    [InlineData(63_500, 2, 2, true, false)]
    [InlineData(65_000, 2, 2, true, false)]
    [InlineData(66_000, 2, 2, true, true)]
    [InlineData(121_000, 3, 2, false, false)]
    [InlineData(123_500, 3, 3, true, false)]
    [InlineData(181_000, 4, 3, false, false)]
    public void SawDefersForSupportOnlyWhenAllUsesFit(
        int uptimeMs, int saws, int excavators, bool deferAt90, bool deferWithExcavator)
    {
        AssertSawUses(90, uptimeMs, saws, 0, deferAt90);
        AssertSawUses(96, uptimeMs, saws, excavators, deferWithExcavator);
        AssertSawUses(100, uptimeMs, saws, excavators, deferWithExcavator);
    }

    // 58–59 秒的短暂停手没有挡住第 60 秒的飞锯。无敌覆盖两条路径的第二轮时，回场可以同步。
    [Theory]
    [InlineData(121_000, 59_000, 0, 0, 3, 2, false)]
    [InlineData(123_500, 59_000, 0, 0, 3, 3, false)]
    [InlineData(121_000, 64_000, 0, 0, 2, 2, true, TimelineWindowFlags.Invulnerable)]
    [InlineData(121_000, 90_000, 0, 0, 2, 2, true)]
    [InlineData(181_000, 59_000, 118_000, 119_000, 4, 3, false)]
    [InlineData(121_000, 59_000, 118_000, 121_000, 2, 2, true)]
    [InlineData(110_000, 59_000, 63_500, 65_000, 2, 2, true)]
    [InlineData(110_000, 59_000, 63_500, 96_000, 2, 2, false)]
    public void SawComparesUsesAcrossKnownIntermissions(
        int fightMs, int resumeMs, int secondStopMs, int secondResumeMs, int saws, int excavators, bool defer,
        TimelineWindowFlags firstStop = TimelineWindowFlags.Untargetable)
    {
        var first = new TimelineSegment(SawStartMs + 58_000, SawStartMs + resumeMs, firstStop);
        AssertSawUses(100, fightMs, saws, excavators, defer, secondStopMs == 0 ? [first] :
            [first, new(SawStartMs + secondStopMs, SawStartMs + secondResumeMs, TimelineWindowFlags.Invulnerable)]);
    }

    private const int SawStartMs = 123_000;

    // 141–151 秒退场内的血量预测不应遮住回场后的下一次退场。
    // 184 秒再退场时，立即用锯能在 183.5 秒再打一发，等团辅则要到 186 秒。
    [Theory]
    [InlineData(142_000, false, HeatedSplitShot)]
    [InlineData(142_000, true, ChainSaw)]
    [InlineData(151_000, true, ChainSaw)]
    public void SawRechecksLaterStopsAfterOverlappingHpForecast(long forecastMs, bool finalStop, uint expected)
    {
        var stops = new List<TimelineSegment> { new(141_000, 151_000, TimelineWindowFlags.Untargetable) };
        if (finalStop)
            stops.Add(new(184_000, 250_000, TimelineWindowFlags.Invulnerable));
        var schedule = new TimelineSchedule(250_000, stops, [], [],
            [new TimelineBurstWindow(125_000, 145_000, TimelineBurstMode.Allowed)]);
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is ChainSaw or SplitShot or HotShot,
                s => s.CanonicalId == HotShot
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 12_000 }
                    : s);
            var frame = SingleTargetFrame(SawStartMs, 0, states, 0) with { Party = BuildMachinistBardParty() };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, states.Single(x => x.ActionKey == result.Intent.ActionKey).ResolvedId);
        }, new MachinistLiveTimeline(schedule, hpForecastMs: forecastMs));
    }

    // 首次调度在模拟时钟第 100ms，对应时间轴 SawStartMs。终战前 100ms 结束以排除终战当拍。
    private static void AssertSawUses(
        byte level, int fightMs, int saws, int excavators, bool defer, params TimelineSegment[] stops)
    {
        const int stepMs = 100;
        var schedule = new TimelineSchedule(SawStartMs + fightMs, stops, [], [],
            [new TimelineBurstWindow(125_000, 145_000, TimelineBurstMode.Allowed)]);
        Run(fightMs, enableBurst: false, level: level, hasGauge: false, stepMs: stepMs,
            timeline: schedule, party: BuildMachinistBardParty(),
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = SawStartMs - stepMs });
                world.PutOnRecast(SplitShot, BaseGcdMs);
                world.PutOnRecast(AirAnchor, AirAnchorRecastMs - 12_000);
                world.PutOnRecast(Drill, DrillRecastMs - 7_000);
            },
            onFrame: (world, elapsed) =>
            {
                var nowMs = SawStartMs + elapsed;
                world.SetEncounter(world.Encounter with { CombatElapsedMs = nowMs });
                foreach (var stop in stops)
                {
                    if (nowMs != stop.StartMs && nowMs != stop.EndMs)
                        continue;
                    var enemy = EnemyEntity(DummyId, new(0, 0, 3));
                    world.SetEntities([PlayerEntity(), enemy with { Snapshot = enemy.Snapshot with { IsTargetable = nowMs == stop.EndMs } }]);
                }
            },
            inspect: world =>
            {
                var uses = world.UseLog;
                Assert.Equal(saws, uses.Count(x => x.ActionId == ChainSaw));
                Assert.Equal(excavators, uses.Count(x => x.ActionId == Excavator));
                Assert.Equal(stepMs + (defer ? BaseGcdMs : 0), uses.First(x => x.ActionId == ChainSaw).AtMs);
            });
    }

    // 2415ms 一拍时，每轮复唱要走完 25 拍。转场或终战恰在 120750ms 时，第三轮飞锯不能出手。
    [Theory]
    [InlineData(2_415, 60_375, TimelineWindowFlags.Untargetable, HeatedSplitShot)]
    [InlineData(2_415, 117_000, TimelineWindowFlags.Untargetable, ChainSaw, 57_960)]
    [InlineData(2_415, 120_750, TimelineWindowFlags.Untargetable, HeatedSplitShot)]
    [InlineData(2_415, 120_751, TimelineWindowFlags.Untargetable, ChainSaw)]
    [InlineData(2_415, 125_580, TimelineWindowFlags.Invulnerable, ChainSaw)]
    [InlineData(2_415, 125_581, TimelineWindowFlags.Invulnerable, HeatedSplitShot)]
    [InlineData(2_500, 121_000, TimelineWindowFlags.Untargetable, ChainSaw)]
    [InlineData(2_500, 123_500, TimelineWindowFlags.Invulnerable, ChainSaw)]
    [InlineData(2_500, 0, TimelineWindowFlags.None, HeatedSplitShot)]
    public void SawCountsOnlyReachableGcdSlotsBeforeTheNextStop(
        int gcdMs, int uptimeMs, TimelineWindowFlags flags, uint expected, int recastMs = 0)
    {
        const int at = 123_000;
        var timeline = new TimelineSchedule(0,
            uptimeMs == 0 ? [] : [new TimelineSegment(at + uptimeMs, at + uptimeMs + 10_000, flags)],
            [], [], [new TimelineBurstWindow(125_000, 145_000, TimelineBurstMode.Allowed)]);
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is ChainSaw or SplitShot,
                s => s.CanonicalId == ChainSaw ? s with { CooldownDurationMs = recastMs } : s);
            var frame = SingleTargetFrame(at - 400, 400, states, 0, gcdDurationMs: gcdMs) with
            {
                Party = BuildMachinistBardParty()
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, states.Single(x => x.ActionKey == result.Intent.ActionKey).ResolvedId);
        }, timeline);
    }

    // 剩 61 秒时晚一拍会少打一发锯，满钻同样少一发时仍按原顺序。剩 63.5 秒则只有掘地会少一发。
    [Theory]
    [InlineData(61_000, HotShot, ChainSaw)]
    [InlineData(61_000, Drill, Drill)]
    [InlineData(63_500, Drill, ChainSaw)]
    [InlineData(66_000, Drill, Drill)]
    [InlineData(66_000, HotShot, AirAnchor)]
    [InlineData(121_000, HotShot, AirAnchor)]
    [InlineData(123_500, Drill, Drill)]
    public void SawProtectsAnExtraCastBeforeDowntime(int uptimeMs, uint otherTool, uint expected)
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is ChainSaw or SplitShot || id == otherTool,
                s => s.CanonicalId == Drill ? s with { CurrentCharges = 2, MaximumCharges = 2 } : s);
            var frame = SingleTargetFrame(100_000, 400, states, 0) with
            {
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = uptimeMs + 400 },
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, states.Single(x => x.ActionKey == result.Intent.ActionKey).ResolvedId);
        });
    }

    // 第 3、4 场回场分别距飞锯转好约 20.63、23.86 秒。五发过热占三个普通 GCD 的时间。
    [Theory]
    [InlineData(300_763, 20_625, false)]
    [InlineData(297_699, 23_860, true)]
    public void SawReturnsOnFirstFreeGcdAfterTheIntermission(int startMs, int remainingMs, bool wildfire)
    {
        var trace = Run(29_000, enableBurst: true, stepMs: 25, prepare: world =>
        {
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = startMs });
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            world.PutOnRecast(SplitShot, BaseGcdMs);
            world.PutOnRecast(ChainSaw, ChainSawRecastMs - remainingMs);
            world.PutOnRecast(Wildfire, wildfire ? BurstRecastMs : 0);
            foreach (var id in new[] { BarrelStabilizer, GaussRound, Ricochet })
                world.PutOnRecast(id, 0);
        }, onFrame: (world, elapsed) => world.SetEncounter(world.Encounter with { CombatElapsedMs = startMs + elapsed }));
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(AirAnchor, gcds[0].Id);
        Assert.InRange(gcds[0].Ms, 0, 25);
        var saw = Assert.Single(gcds, x => x.Id == ChainSaw);
        Assert.Equal(5, gcds.Count(x => x.Id == BlazingShot && x.Ms < saw.Ms));
        Assert.InRange(saw.Ms, remainingMs, remainingMs + BaseGcdMs - 1);
        Assert.Equal(ChainSaw, gcds.First(x => x.Ms >= remainingMs).Id);
        Assert.Equal(Excavator, gcds.First(x => x.Ms > saw.Ms).Id);
        foreach (var (previous, next) in gcds.Zip(gcds.Skip(1)))
        {
            var duration = previous.Id == BlazingShot ? BlazingGcdMs : BaseGcdMs;
            Assert.InRange(next.Ms - previous.Ms, duration, duration + 25);
        }
    }
}
