using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>按实战排队帧还原钻头第二层、全金属预备和飞锯回转的冲突。</summary>
public sealed partial class MachinistCombatRunTests
{
    [Theory]
    [InlineData(4_860, false)]
    [InlineData(4_900, true)]
    public void ReassembleNeedsAnOpenSampleAfterTheFirstLock(int secondLockMs, bool use)
    {
        // 80ms 采样下，4830ms 解锁后的首个可用帧在 4880ms。
        var timeline = new TimelineSchedule(180_000, [
            new TimelineSegment(101_000, 104_830, TimelineWindowFlags.Untargetable),
            new TimelineSegment(100_000 + secondLockMs, 106_000, TimelineWindowFlags.ActionLocked)
        ], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is Reassemble or Drill or SplitShot);
            for (var offset = 160; offset >= 0; offset -= 80)
            {
                var frame = SingleTargetFrame(100_000 - offset, 2_170 + offset, states, 0);
                frame = frame with
                {
                    ExecutionWindow = frame.ExecutionWindow with { EstimatedLatencyMs = 40, SafetyMarginMs = 10 }
                };
                rotation.OnUpdate(frame, 1);
                if (offset == 0)
                    Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Reassemble.Key);
            }
        }, timeline);
    }

    [Theory]
    [InlineData(3_800, true)]
    [InlineData(4_990, false)]
    [InlineData(6_000, false)]
    public void ReassembleChecksTheIntermissionCoveringTheTool(int returnMs, bool use)
    {
        var timeline = new TimelineSchedule(180_000, [
            new TimelineSegment(101_000, 101_400, TimelineWindowFlags.Untargetable),
            new TimelineSegment(102_000, 100_000 + returnMs, TimelineWindowFlags.ActionLocked)
        ], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is Reassemble or Drill or SplitShot);
            var frame = SingleTargetFrame(100_000, 2_170, states, 0);
            frame = frame with { ExecutionWindow = frame.ExecutionWindow with { EstimatedLatencyMs = 80 } };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Reassemble.Key);
        }, timeline);
    }

    // 第一插时下一发工具尚未出手，停手若覆盖消费整备的整段窗口就留给回场。
    [Theory]
    [InlineData(1_450, 18_000, false)]
    [InlineData(2_170, null, false)]
    [InlineData(1_450, 4_000, true)]
    [InlineData(2_600, 18_000, true)]
    [InlineData(null, null, true)]
    public void ReassembleNeedsAUsableWeaponskillBeforeExpiry(int? stopMs, int? resumeMs, bool use)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Reassemble or Drill or SplitShot,
                state => state.CanonicalId is Reassemble or Drill
                    ? state with { CurrentCharges = 2, MaximumCharges = 2 }
                    : state);
            var frame = SingleTargetFrame(280_577, 2_170, states, 0) with
            {
                WorldHints = new WorldHints
                {
                    IsAvailable = true, NextDowntimeInMs = stopMs, NextDowntimeEndInMs = resumeMs
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Reassemble.Key);
        });
    }

    // 最后一发单层钻头在整备转好前 600ms 到达。只在没有后续工具时借一拍，不为等整备空转。
    [Theory]
    [InlineData(17_900, 600, false, false, true)]
    [InlineData(17_900, 600, true, false, false)]
    [InlineData(17_900, 600, false, true, false)]
    [InlineData(17_900, 2_300, false, false, false)]
    [InlineData(2_000, 600, false, false, false)]
    [InlineData(6_500, 600, false, false, false, 50)]
    public void FinalSingleDrillCanTradeOneFillerForReassemble(int fightMs, int reassembleMs,
        bool fullDrill, bool anchorLater, bool defer, byte heat = 0)
    {
        var trace = Run(Math.Min(fightMs, 4_000), enableBurst: true, stepMs: 50,
            timeline: new TimelineSchedule(100_000 + fightMs, [], [], [], []),
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 100_000 });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Heat = heat }
                });
                world.PutOnRecast(SplitShot, BaseGcdMs);
                world.PutOnRecast(Drill, fullDrill ? 2 * DrillRecastMs : DrillRecastMs);
                world.PutOnRecast(AirAnchor, anchorLater ? AirAnchorRecastMs - 6_000 : 0);
                world.PutOnRecast(Reassemble, ReassembleRecastMs - reassembleMs);
                foreach (var id in new[] { ChainSaw, Wildfire, BarrelStabilizer, GaussRound, Ricochet })
                    world.PutOnRecast(id, 0);
            },
            onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = 100_000 + ms }));
        var first = trace.First(x => x.Kind == SimulatedActionKind.Gcd);
        Assert.InRange(first.Ms, 0, 50);
        Assert.Equal(defer ? HeatedSplitShot : Drill, first.Id);
        if (defer)
        {
            var drill = Assert.Single(trace, x => x.Id == Drill);
            Assert.InRange(drill.Ms - first.Ms, BaseGcdMs, BaseGcdMs + 50);
            Assert.InRange(Assert.Single(trace, x => x.Id == Reassemble).Ms, reassembleMs, drill.Ms - 1);
        }
    }

    // 野火只剩晚插，免费超荷需覆盖下一发战技的锁。钻头不产热，连击却能把 45 热补到 50。
    [Theory]
    [InlineData(20, 0, false, false)]
    [InlineData(20, 200, false, false)]
    [InlineData(20, 600, false, false)]
    [InlineData(20, 601, true, true)]
    [InlineData(20, 608, false, false, 16)]
    [InlineData(20, 609, true, true, 16)]
    [InlineData(20, 2_000, true, true)]
    [InlineData(45, 200, true, false)]
    [InlineData(50, 0, false, true)]
    [InlineData(20, 200, false, true, 0, 4_000)]
    [InlineData(20, 200, false, false, 0, 4_001)]
    [InlineData(45, 200, true, false, 0, 6_000, true)]
    [InlineData(45, 608, true, false, 16, 6_000, true)]
    [InlineData(45, 609, true, true, 16, 6_000, true)]
    [InlineData(50, 200, true, true, 16, 6_000, true)]
    [InlineData(45, 609, true, false, 16, 6_000, true, 17, 17)]
    [InlineData(45, 609, true, true, 17, 6_000, true, 16, 16)]
    [InlineData(45, 609, true, true, 16, 6_000, true, 16, 17, false)]
    [InlineData(50, 609, true, true, 16, 6_000, true, 16, 17)]
    public void DrillReservesOverheatTimeOnlyWhenThePairCanAffordHypercharge(
        byte heat, int freeAfterGcdMs, bool wildfire, bool drill, int sampleMs = 0, int capAfterGcdMs = 6_000,
        bool confirmWildfire = false, int queueSampleMs = 0, int lockSampleMs = 0, bool pairAtUnlock = true)
    {
        InMachinistRotation((rotation, gcdKey, ogcdKey) =>
        {
            CombatFrame At(int remainingMs, bool confirmed = false)
            {
                var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                    id => id is Drill or SplitShot or BarrelStabilizer or Wildfire or Hypercharge or HeatBlast,
                    state => state.CanonicalId switch
                    {
                        Wildfire when confirmed => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 119_200 + remainingMs },
                        Drill => state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = remainingMs + capAfterGcdMs },
                        BarrelStabilizer => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = remainingMs + 700 },
                        _ => state,
                    });
                var frame = SingleTargetFrame(120_000 - remainingMs, remainingMs, states, heat);
                var player = frame.Player.ObjectId;
                return frame with
                {
                    Party = BuildMachinistBardParty(),
                    ExecutionHistory = confirmed
                        ? new ExecutionHistory(new[] { Confirmed(1, MachinistActions.Wildfire, DummyId, 119_200) })
                        : default,
                    Statuses = freeAfterGcdMs == 0 ? default
                        : new[] { new StatusSnapshot(player, Hypercharged, player, remainingMs + freeAfterGcdMs, 0) },
                    ExecutionWindow = frame.ExecutionWindow with { WeaveLockBudgetMs = 600 },
                };
            }

            var weave = At(896);
            if (sampleMs > 0)
                rotation.OnUpdate(At(896 + sampleMs), 1);
            rotation.OnUpdate(weave, 1);
            var ogcd = rotation.Resolve(weave, ogcdKey, 1);
            if (wildfire)
                Assert.Equal(MachinistActions.Wildfire.Key, ogcd.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, ogcd.Outcome);

            var queueMs = queueSampleMs == 17 ? 408 : 400;
            var queued = At(queueMs, confirmWildfire);
            var gap = queueSampleMs == 0 ? sampleMs : queueSampleMs;
            if (gap > 0)
                rotation.OnUpdate(At(queueMs + gap, confirmWildfire), 1);
            rotation.OnUpdate(queued, 1);
            var gcd = rotation.Resolve(queued, gcdKey, 1);
            Assert.Equal(drill ? MachinistActions.Drill.Key : MachinistActions.Split.Key, gcd.Intent.ActionKey);

            if (confirmWildfire)
            {
                // 排队后按实际战技结算热量。只在锁结束的第一个采样帧尝试配对。
                var split = gcd.Intent.ActionKey == MachinistActions.Split.Key;
                var actualHeat = (byte)(heat + (split ? ComboHeat : 0));
                var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is SplitShot or Hypercharge or HeatBlast);
                var history = new ExecutionHistory(new[]
                {
                    Confirmed(1, MachinistActions.Wildfire, DummyId, 119_200),
                    Confirmed(2, split ? MachinistActions.Split : MachinistActions.Drill, DummyId, 120_000),
                });
                var step = lockSampleMs == 0 ? 16 : lockSampleMs;
                for (var elapsed = 0; ; elapsed += step)
                {
                    var after = SingleTargetFrame(120_000 + elapsed, 2_500 - elapsed, states, actualHeat, gcdCycle: 11);
                    var player = after.Player.ObjectId;
                    after = after with
                    {
                        ExecutionHistory = history,
                        Statuses = elapsed >= freeAfterGcdMs ? default
                            : new[] { new StatusSnapshot(player, Hypercharged, player, freeAfterGcdMs - elapsed, 0) },
                        ExecutionWindow = after.ExecutionWindow with { CanSubmitOgcd = elapsed >= 600 },
                    };
                    rotation.OnUpdate(after, 1);
                    if (elapsed < 600)
                        continue;
                    var result = rotation.Resolve(after, ogcdKey, 1);
                    if (pairAtUnlock)
                        Assert.Equal(MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
                    else
                    {
                        Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
                        // 钻头提交后才变帧，错过首插。下一拍补热仍须兑现原目标的野火配对。
                        var retry = SingleTargetFrame(122_100, 400, states, actualHeat, gcdCycle: 11) with
                        {
                            ExecutionHistory = history,
                        };
                        rotation.OnUpdate(retry, 1);
                        Assert.Equal(MachinistActions.Split.Key, rotation.Resolve(retry, gcdKey, 1).Intent.ActionKey);
                        var paid = SingleTargetFrame(123_112, 1_888, states, (byte)(actualHeat + ComboHeat), gcdCycle: 12) with
                        {
                            ExecutionHistory = new ExecutionHistory(new[]
                            {
                                Confirmed(1, MachinistActions.Wildfire, DummyId, 119_200),
                                Confirmed(2, MachinistActions.Drill, DummyId, 120_000),
                                Confirmed(3, MachinistActions.Split, DummyId, 122_500),
                            }),
                        };
                        rotation.OnUpdate(paid, 1);
                        Assert.Equal(MachinistActions.Hypercharge.Key, rotation.Resolve(paid, ogcdKey, 1).Intent.ActionKey);
                    }
                    break;
                }
            }
        });
    }

    // 团辅在能力技插槽后、飞锯实际出手前开启。整备已满，无需拖到下一件工具。
    [Theory]
    [InlineData(1_100, true)]
    [InlineData(900, false)]
    public void ReassembleChecksWhenTheToolLandsInsteadOfWhenTheWeaveStarts(int gcdMs, bool useNow)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Reassemble or ChainSaw or SplitShot,
                state => state.CanonicalId == Reassemble
                    ? state with { CurrentCharges = 2, MaximumCharges = 2 }
                    : state);
            var frame = SingleTargetFrame(4_000, gcdMs, states, 0) with { Party = BuildMachinistBardParty() };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(useNow, result.Intent.ActionKey == MachinistActions.Reassemble.Key);
        });
    }

    // 第 3 场 04:25.944 满层早于出手 26 ms，第 4 场 04:26.112 晚于出手 416 ms。
    // 分别覆盖剩最后一拍、还能安全补全金属，以及下拍恰好满层。
    [Theory]
    [InlineData(444, 418, 5_253, 1_800, Drill)]
    [InlineData(449, 865, 5_369, 1_800, FullMetalField)]
    [InlineData(449, 865, 5_369, 18_000, Drill)]
    [InlineData(400, 0, 1_000, 18_000, Drill)]
    [InlineData(400, 399, 1_000, 18_000, Drill)]
    [InlineData(400, 400, 1_000, 18_000, Drill)]
    [InlineData(400, 401, 1_000, 18_000, FullMetalField)]
    [InlineData(400, 2_899, 20_000, 18_000, Drill)]
    [InlineData(400, 2_900, 20_000, 18_000, FullMetalField)]
    [InlineData(400, 2_901, 20_000, 18_000, FullMetalField)]
    public void QueuedFullMetalRespectsDrillReadyAtExecution(
        int gcdMs, int capMs, int procMs, int downtimeMs, uint expected)
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var player = SimulatedPlayer.Default.ObjectId;
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Drill or FullMetalField or SplitShot or SpreadShot,
                state => state.CanonicalId == Drill
                    ? state with { CurrentCharges = (byte)(capMs == 0 ? 2 : 1), MaximumCharges = 2, NextChargeRemainingMs = capMs }
                    : state);
            var frame = SingleTargetFrame(265_944, gcdMs, states, 0) with
            {
                Entities = Pack(2).Select(x => x.Snapshot).ToArray(),
                Statuses = new[] { new StatusSnapshot(player, FullMetalMachinist, player, procMs, 1) },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = downtimeMs }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, states.Single(s => s.ActionKey == result.Intent.ActionKey).ResolvedId);
        });
    }

    // 第 3 场 02:02.111 与 06:00.398。连击尚可续时先消耗钻头，真正临期只在满层前抢救。
    [Theory]
    [InlineData(260, 20_000, Drill)]
    [InlineData(2_845, 20_000, Drill)]
    [InlineData(446, 2_000, Drill)]
    [InlineData(447, 2_000, HeatedSlugShot)]
    public void ComboAndDrillUseTheSameExecutionDeadline(int capMs, int comboMs, uint expected)
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Drill or ChainSaw or SplitShot or SlugShot,
                state => state.CanonicalId switch
                {
                    Drill => state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = capMs },
                    ChainSaw => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_851 },
                    _ => state,
                });
            var frame = SingleTargetFrame(122_111, 446, states, 0);
            frame = frame with
            {
                Player = frame.Player with { Combo = new ComboSnapshot(HeatedSplitShot, comboMs) },
                Party = BuildMachinistBardParty()
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, states.Single(s => s.ActionKey == result.Intent.ActionKey).ResolvedId);
        });
    }

    // 第 3 场 02:02 飞锯下拍可用。第 4 场 05:19 则是第一层钻头将回、飞锯在两拍之间转好。
    [Theory]
    [InlineData(446, 260, 2_851, true)]
    [InlineData(442, 402, 1_752, false)]
    [InlineData(442, 402, 1_062, false)]
    public void DrillKeepsTheFirstLegalChainSawSlot(int gcdMs, int chargeMs, int sawMs, bool secondCharge)
    {
        var trace = Run(4_000, enableBurst: false, stepMs: 10, prepare: world =>
        {
            world.PutOnRecast(AirAnchor, 0);
            world.PutOnRecast(Drill, (secondCharge ? 2 : 1) * DrillRecastMs - chargeMs);
            world.PutOnRecast(ChainSaw, ChainSawRecastMs - sawMs);
            world.PutOnRecast(SplitShot, BaseGcdMs - gcdMs);
        });
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(new[] { Drill, ChainSaw }, gcds.Select(x => x.Id));
        Assert.InRange(gcds[0].Ms, gcdMs, gcdMs + 10);
        Assert.InRange(gcds[1].Ms - gcds[0].Ms, BaseGcdMs, BaseGcdMs + 10);
    }

    // 同一绝对出手时间，先观察整备预判，再观察两个排队帧。第一层恢复或不可施放不触发满层保护。
    [Theory]
    [InlineData(1, -26, true, true)]
    [InlineData(1, 416, true, true)]
    [InlineData(1, 2_500, true, false)]
    [InlineData(0, -26, true, false)]
    [InlineData(1, -26, false, false)]
    public void DrillAndReassembleAgreeWhenFullMetalIsAvailable(
        byte startingCharges, int chargeOffsetMs, bool usable, bool drillFirst)
    {
        InMachinistRotation((rotation, gcdKey, ogcdKey) =>
        {
            var player = SimulatedPlayer.Default.ObjectId;
            foreach (var gcdMs in new[] { 900, 444, 0 })
            {
                var untilCharge = chargeOffsetMs + gcdMs;
                var charges = (byte)(startingCharges + (untilCharge <= 0 ? 1 : 0));
                var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                    id => id is Drill or FullMetalField or SplitShot or Reassemble,
                    state => state.CanonicalId == Drill
                        ? state with
                        {
                            CurrentCharges = charges, MaximumCharges = 2,
                            IsUsable = usable && charges > 0, IsResourceSufficient = usable,
                            IsOffCooldown = charges > 0, CooldownRemainingMs = charges > 0 ? 0 : untilCharge,
                            NextChargeRemainingMs = untilCharge > 0 ? untilCharge : charges == 2 ? 0 : untilCharge + DrillRecastMs,
                        }
                        : state);
                var frame = SingleTargetFrame(266_388 - gcdMs, gcdMs, states, 0) with
                {
                    Statuses = new[] { new StatusSnapshot(player, FullMetalMachinist, player, 4_809 + gcdMs, 1) },
                };
                rotation.OnUpdate(frame, 1);
                if (gcdMs == 900)
                {
                    var weave = rotation.Resolve(frame, ogcdKey, 1);
                    Assert.Equal(drillFirst ? ResolverOutcome.Execute : ResolverOutcome.NoDecision, weave.Outcome);
                    if (drillFirst)
                        Assert.Equal(MachinistActions.Reassemble.Key, weave.Intent.ActionKey);
                }
                else
                {
                    var result = rotation.Resolve(frame, gcdKey, 1);
                    Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                    Assert.Equal(drillFirst ? MachinistActions.Drill.Key : MachinistActions.FullMetal.Key, result.Intent.ActionKey);
                }
            }
        });
    }

    [Theory]
    [InlineData(418, 2_000, 0, Excavator)]
    [InlineData(418, 12_000, 0, Drill)]
    [InlineData(865, 2_000, 0, Excavator)]
    [InlineData(865, 12_000, 0, Drill)]
    [InlineData(865, 12_000, HotShot, AirAnchor)]
    [InlineData(865, 0, ChainSaw, ChainSaw)]
    [InlineData(418, 0, ChainSaw, Drill)]
    public void CappingDrillRespectsToolDeadlines(int capMs, int procMs, uint otherTool, uint expected)
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var player = SimulatedPlayer.Default.ObjectId;
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Drill or FullMetalField || id == otherTool || (id == Excavator && procMs > 0),
                state => state.CanonicalId == Drill
                    ? state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = capMs }
                    : state);
            var frame = SingleTargetFrame(265_944, 444, states, 0) with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(player, FullMetalMachinist, player, 5_253, 1),
                    new StatusSnapshot(player, ExcavatorReady, player, procMs, 1)
                }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, states.Single(s => s.ActionKey == result.Intent.ActionKey).ResolvedId);
        });
    }
}
