using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>相同战斗信号在不同副本和对象编号下应产生相同决策。</summary>
public sealed partial class MachinistCombatRunTests
{
    // 以十场实机间隔构造有预告的对照帧。仅有首领读条的原始场次不等同于已知退场时间。
    [Theory]
    [InlineData(1296, 18699, 44575, 649, 70, true, 17_649, 1954)]
    [InlineData(1295, 123, 54321, 456, 70, true, 17_456, 1953)]
    [InlineData(1296, 18699, 44575, 146, 70, true, 17_146, 2005)]
    [InlineData(1295, 123, 54321, 646, 70, true, 17_646, 1897)]
    [InlineData(1296, 18699, 44575, 618, 70, true, 17_618, 2037)]
    [InlineData(1295, 123, 54321, 268, 70, true, 17_268, 1936)]
    [InlineData(1296, 18699, 44575, 726, 70, true, 17_726, 1945)]
    [InlineData(1295, 123, 54321, 834, 70, true, 17_834, 1919)]
    [InlineData(1296, 18699, 44575, 20, 70, true, 17_020, 1939)]
    [InlineData(1295, 123, 54321, 674, 70, true, 17_674, 2127)]
    [InlineData(1296, 18699, 44575, 610, 60, false, 17_610)]
    [InlineData(1296, 18699, 44575, 610, 70, true, 17_610)]
    [InlineData(1295, 123, 54321, 610, 70, true, 17_610)]
    [InlineData(1296, 18699, 44575, 610, 70, false, 30_000)]
    [InlineData(1296, 18699, 44575, 610, 70, false)]
    [InlineData(1296, 18699, 44576, 610, 70, false)]
    [InlineData(1296, 18705, 44575, 610, 70, false)]
    [InlineData(1295, 18699, 44575, 610, 70, false)]
    public void QueenUsesTheActualWarningAcrossTerritories(
        uint zone, uint enemy, uint cast, int castMs, byte battery, bool summon, int hint = -1, int gcdMs = 1_880)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or ChainSaw or SplitShot);
            var frame = SingleTargetFrame(183_450, gcdMs, states, 0);
            var boss = frame.Entities.Span[0] with
            {
                DataId = enemy, IsBoss = true, IsDummy = false,
                IsCasting = true, CastActionId = cast, CastRemainingMs = castMs
            };
            frame = frame with
            {
                Header = frame.Header with { TerritoryId = zone },
                Entities = new[] { boss }, JobGauge = BatteryGauge(battery),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = hint }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    // 有明确停手预告时可以带电回场。首领回场后重新核算，不把之前看到电量当作一次待执行的召唤。
    [Theory]
    [InlineData(1296, 18701, 50, 70, false, false)]
    [InlineData(1296, 18701, 70, 90, false, false)]
    [InlineData(1296, 18701, 80, 100, false, true)]
    [InlineData(1296, 18701, 50, 70, true, true)]
    [InlineData(900, 77, 50, 70, false, false)]
    [InlineData(900, 77, 50, 70, true, true)]
    public void QueenRechecksBatteryAndBuffsOnReturn(
        uint zone, uint enemy, byte battery, byte afterAnchor, bool buff, bool summon)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is RookAutoturret or SplitShot);
            var frame = EncounterFrame(263_500, states, enemy, battery, zone);
            var player = frame.Player.ObjectId;
            frame = frame with
            {
                Statuses = new[] { new StatusSnapshot(player, Hypercharged, player, 8_800, 0) },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 12_000, NextDowntimeEndInMs = 34_000 }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, ogcdKey, 1).Outcome);
            var second = EncounterFrame(268_100, states, enemy, battery, zone);
            var other = second.Entities.Span[0] with { ObjectId = DummyId + 1 };
            second = second with
            {
                CurrentTarget = new CurrentTargetSnapshot(other.ObjectId), Entities = new[] { other },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 7_400, NextDowntimeEndInMs = 29_400 }
            };
            rotation.OnUpdate(second, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(second, ogcdKey, 1).Outcome);
            rotation.OnUpdate(frame with
            {
                Header = frame.Header with { SampledAtMs = 284_500 }, CurrentTarget = default,
                Entities = default, WorldHints = default, Statuses = default
            }, 1);
            var boss = EncounterFrame(298_040, states, 18699, afterAnchor, zone) with
            {
                Statuses = buff ? new[] { new StatusSnapshot(player, Hypercharged, player, 20_000, 0) } : default
            };
            rotation.OnUpdate(boss, 1);
            Assert.Equal(summon, rotation.Resolve(boss, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    private static CombatFrame EncounterFrame(long now, ActionStateSnapshot[] states, uint enemy, byte battery, uint zone)
    {
        var frame = SingleTargetFrame(now, 1_800, states, 0);
        var target = frame.Entities.Span[0] with { DataId = enemy, IsBoss = true, IsDummy = false };
        return frame with
        {
            Header = frame.Header with { TerritoryId = zone },
            Entities = new[] { target }, JobGauge = BatteryGauge(battery)
        };
    }

    [Theory]
    [InlineData(1296, 18701, 100, false, 0, true)]
    [InlineData(1296, 18701, 80, true, 0, false)]  // 补满而不溢出。
    [InlineData(1296, 18701, 90, true, 0, true)]
    [InlineData(1296, 18705, 100, false, 0, true)]
    [InlineData(1296, 18701, 100, false, 15_998, true)]
    [InlineData(1296, 18701, 100, false, 16_000, true)]
    [InlineData(1296, 18701, 100, false, 0, true, 25_000)]
    [InlineData(1296, 18701, 100, false, 0, false, 12_000)]
    [InlineData(900, 77, 100, false, 0, false, 12_000)]
    [InlineData(900, 77, 90, true, 0, true, 12_000)]
    public void QueenNeverInfersAnIntermissionFromEnemyIdentity(
        uint zone, uint enemy, byte battery, bool anchor, int elapsed, bool summon, int hint = -1)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is RookAutoturret or SplitShot || (anchor && id == HotShot));
            rotation.OnUpdate(EncounterFrame(263_500, states, enemy, battery, zone), 1);
            var frame = EncounterFrame(263_501 + elapsed, states, enemy, battery, zone) with
            {
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = hint }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(summon, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Robot.Key);
        });
    }

    // 只改变首次选中目标的时间和对象编号，不能提前泄掉免费超荷或停止野火。
    [Theory]
    [InlineData(1296, 18701, 3_700, 1_800, Wildfire)]
    [InlineData(1296, 18701, 6_000, 1_800, Wildfire)]
    [InlineData(1296, 18701, 6_001, 1_800, Wildfire)]
    [InlineData(900, 77, 6_001, 1_800, Wildfire)]
    // 默认两插至少需要 1,380 ms。即使插槽计数仍为 2，剩余 1,360 ms 也不能提前交野火。
    [InlineData(1296, 18701, 6_001, 1_800, 0, false, 0, -1, 1_360)]
    [InlineData(900, 77, 6_001, 1_800, 0, false, 0, -1, 1_360)]
    [InlineData(1296, 18701, 6_001, 1_800, 0, false, 902)]
    [InlineData(1296, 18701, 6_001, 1_800, Wildfire, false, 0, 30_000)]
    [InlineData(1296, 18701, 8_200, 21_799, Wildfire)]
    [InlineData(1296, 18701, 8_200, 21_801, Wildfire)]
    [InlineData(1296, 18701, 8_200, 0, Wildfire)]
    [InlineData(1296, 18701, 12_501, 900, Wildfire)]
    [InlineData(1296, 18701, 12_500, 900, Wildfire)]
    [InlineData(1296, 18701, 7_000, 1_800, Hypercharge, true)]
    [InlineData(900, 77, 7_000, 1_800, Hypercharge, true)]
    public void WildfireDoesNotChangeAtAnArbitraryTimeAfterTargetSelection(
        uint zone, uint enemy, int elapsed, int freeMs, uint expected,
        bool pending = false, int cooldownMs = 0, int hint = -1, int gcdMs = 1_400)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire,
                state => state.CanonicalId == Wildfire && cooldownMs > 0
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = cooldownMs }
                    : state);
            const int start = 263_000;
            rotation.OnUpdate(EncounterFrame(start, states, enemy, 0, zone), 1);
            var frame = EncounterFrame(start + elapsed, states, enemy, 0, zone);
            var player = frame.Player.ObjectId;
            frame = frame with
            {
                JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Heat = HeatCost }
                },
                ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = gcdMs, RemainingWeaveCapacity = 2 },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = hint },
                Statuses = freeMs > 0 ? new[] { new StatusSnapshot(player, Hypercharged, player, freeMs, 0) } : default,
                ExecutionHistory = pending
                    ? new ExecutionHistory(new[] { Confirmed(1, MachinistActions.Wildfire, DummyId, start + elapsed - 300) })
                    : default
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (expected == 0)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
                Assert.Equal(states.Single(s => s.CanonicalId == expected).ActionKey, result.Intent.ActionKey);
        });
    }

    // 停手前不足十秒。本例回场首拍后 600ms 可开野火、1200ms 可配对。按实际复唱和状态判断。
    [Theory]
    [InlineData(1296, 8_200, 15_000, 50, 0, false)]
    [InlineData(900, 8_200, 15_000, 50, 0, false)]
    [InlineData(900, 8_200, 15_000, 100, 0, true)]
    [InlineData(900, 8_200, 8_700, 100, 0, false)] // 等超荷转好后，野火与超荷两插卡在下一拍边界。
    [InlineData(900, 8_200, 8_701, 100, 0, true)]
    [InlineData(900, 8_200, 8_799, 100, 0, true)]
    [InlineData(900, 8_200, 8_800, 100, 0, true)]
    [InlineData(900, 8_200, 8_800, 100, 0, false, 19_999)] // 延迟到复唱结束后开野火，来不及引爆。
    [InlineData(900, 8_200, 8_800, 100, 0, true, 20_000)]
    [InlineData(900, 8_200, 15_000, 50, 21_000, true)]
    [InlineData(900, 8_200, 15_000, 10, 16_200, true)]
    [InlineData(900, 8_200, 15_000, 10, 16_201, false)]
    [InlineData(1296, 8_200, 15_000, 10, 16_201, false)]
    [InlineData(900, 8_200, 22_000, 10, 16_201, true)]
    [InlineData(900, 8_200, 8_000, 50, 0, true)] // 无效结束预告。
    [InlineData(900, 8_200, null, 50, 0, true)]
    [InlineData(900, 3_499, 15_000, 10, 1_000, false)]
    [InlineData(900, 3_500, 15_000, 10, 1_000, true)]
    [InlineData(900, 8_200, 15_000, 50, 0, true, 23_000)] // 回场不足以引爆。
    [InlineData(900, 8_200, 15_000, 50, 0, false, 35_000)]
    [InlineData(900, 8_200, 15_000, 50, 0, true, 35_000, 25_599)]
    [InlineData(900, 8_200, 15_000, 50, 0, false, 35_000, 25_600)]
    [InlineData(900, 8_200, 15_000, 50, 0, true, 35_000, null, true)]
    // 前一段内的退场预测不改变回场后引爆野火所需的最后一毫秒。
    [InlineData(900, 8_200, 15_000, 50, 0, true, 35_000, 25_599, false, 110_000)]
    [InlineData(900, 8_200, 15_000, 50, 0, false, 35_000, 25_600, false, 110_000)]
    public void ShortWindowProtectsOnlyThePaymentNeededForTheReturningPair(
        uint zone, int stop, int? resume, byte heat, int freeMs, bool spend, int? fightEnd = null,
        int? secondStop = null, bool forbidden = false, int? forecastMs = null)
    {
        const int now = 100_000;
        TimelineSchedule? timeline = null;
        if (fightEnd is { } end && resume is { } back)
        {
            var segments = new List<TimelineSegment>
            {
                new TimelineSegment(now + stop, now + back, TimelineWindowFlags.Untargetable)
            };
            if (secondStop is { } again)
                segments.Add(new TimelineSegment(now + again, now + end, TimelineWindowFlags.Invulnerable));
            timeline = new TimelineSchedule(now + end, segments, [], [],
                forbidden ? [new TimelineBurstWindow(now + back, now + end, TimelineBurstMode.Forbidden)] : []);
        }
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire);
            var frame = EncounterFrame(now, states, 18701, 0, zone);
            var player = frame.Player.ObjectId;
            frame = frame with
            {
                JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Heat = heat }
                },
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = 0, SafetyMarginMs = 0
                },
                WorldHints = new WorldHints
                {
                    IsAvailable = true, NextDowntimeInMs = stop, NextDowntimeEndInMs = resume
                },
                Statuses = freeMs == 0 ? default : new[] { new StatusSnapshot(player, Hypercharged, player, freeMs, 0) }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (spend)
                Assert.Equal(MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        }, timeline is null ? null : new MachinistLiveTimeline(timeline, hpForecastMs: forecastMs));
    }

    // 0012，旧目标上的双将 3002ms 后超时，1954ms 时已能向新目标提交。只认当前动作状态。
    [Theory]
    [InlineData(1_954, true)]
    [InlineData(1_954, false)]
    [InlineData(3_100, true)]
    [InlineData(3_100, false)]
    public void DoubleCheckOnTheNewHandUsesLiveChargesAcrossAnOldTimeout(int elapsed, bool ready)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            const int submit = 269_522;
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is GaussRound or SplitShot,
                s => s.CanonicalId == GaussRound ? s with
                {
                    CurrentCharges = ready ? (byte)1 : (byte)0, MaximumCharges = 3,
                    NextChargeRemainingMs = 15_000, CooldownRemainingMs = ready ? 0 : 15_000,
                    IsUsable = ready, IsOffCooldown = ready
                } : s);
            var frame = EncounterFrame(submit + elapsed, states, 18701, 0, 1296);
            var hand = frame.Entities.Span[0] with { ObjectId = DummyId + 1 };
            var sent = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, MachinistActions.Gauss.Key,
                DoubleCheck, frame.Player.ObjectId, DummyId, null, submit, ExecutionHistoryState.Submitted,
                ExecutionEvidenceKind.RequestAccepted);
            var timeout = new ExecutionHistoryEntry(2, new AttemptId(1, 1), null, MachinistActions.Gauss.Key,
                DoubleCheck, frame.Player.ObjectId, DummyId, null, submit + 3_002, ExecutionHistoryState.TimedOut,
                ExecutionEvidenceKind.HostTimeout);
            frame = frame with
            {
                CurrentTarget = new CurrentTargetSnapshot(hand.ObjectId), Entities = new[] { hand },
                ExecutionHistory = new ExecutionHistory(elapsed < 3_002 ? new[] { sent } : new[] { sent, timeout })
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (ready)
                Assert.Equal(MachinistActions.Gauss.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        });
    }
}
