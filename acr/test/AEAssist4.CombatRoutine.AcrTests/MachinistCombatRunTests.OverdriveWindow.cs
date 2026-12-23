using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证打桩枪和王室对撞机之间转场时，超档能否挽回末击。</summary>
public sealed partial class MachinistCombatRunTests
{
    [Theory]
    // 召唤后 9.9 或 10.7 秒下令，按最多放弃两拳估算。下一插在 1.5 秒后。
    [InlineData(9_900, 14_000, true)]
    [InlineData(9_900, 14_500, true)]
    [InlineData(9_900, 15_200, true)]
    [InlineData(9_900, 15_299, true)]
    [InlineData(9_900, 15_300, false)]
    [InlineData(10_700, 15_200, true)]
    [InlineData(10_700, 15_600, false)]
    [InlineData(10_700, 16_000, false)]
    [InlineData(9_500, 15_000, false)] // 下一插仍来得及打完双收尾。
    [InlineData(10_700, 14_500, false)] // 现在下令也来不及。
    public void QueenOverdriveTradesPunchesOnlyForAMissedCollider(int deployedMs, int lossAtMs, bool use)
    {
        var robotMs = (int)MachinistJobFacts.QueenDurationMs - deployedMs;
        AssertOverdriveOrder(robotMs, 80_000, use,
            new TimelineSegment(OverdriveNow + lossAtMs - deployedMs, OverdriveNow + 16_000,
                TimelineWindowFlags.Untargetable));
    }

    [Fact]
    public void QueenOverdrivePreservesPunchesWhenTargetReturnsBeforeCollider()
    {
        // 召唤后 14.5 秒转场，14.9 秒已经回场，人偶仍能自然收尾。
        AssertOverdriveOrder(2_100, 80_000, false,
            new TimelineSegment(OverdriveNow + 4_600, OverdriveNow + 5_000, TimelineWindowFlags.Invulnerable));
    }

    [Theory]
    [InlineData(5_100, 20_100, TimelineWindowFlags.Untargetable, 40, true)]
    [InlineData(5_100, 20_100, TimelineWindowFlags.Untargetable, 50, false)]
    [InlineData(5_100, 5_900, TimelineWindowFlags.Untargetable, 0, false)]
    [InlineData(5_100, 20_100, TimelineWindowFlags.ActionLocked, 0, false)]
    [InlineData(5_600, 20_100, TimelineWindowFlags.Untargetable, 0, false)]
    public void QueenOverdriveCountsTheBriefReturnBeforeAnotherLoss(
        int secondStop, int secondReturn, TimelineWindowFlags flags, byte battery, bool use)
    {
        // 14.5s 失效、14.9s 回场。若 15s 再次失效，仍须为中间可打的一拍留电。
        var timeline = new TimelineSchedule(180_000, [
            new TimelineSegment(OverdriveNow + 4_600, OverdriveNow + 5_000, TimelineWindowFlags.Invulnerable),
            new TimelineSegment(OverdriveNow + secondStop, OverdriveNow + secondReturn, flags),
        ], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 2_100) with
            {
                JobGauge = ActiveQueen(2_100, battery)
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    [Theory]
    // 两组临近末击的预告与一次正常双收尾对照。回场时刻未知时保留自然收尾。
    [InlineData(10_559, 4_674, null, false)]
    [InlineData(10_559, 4_674, 16_000, true)]
    [InlineData(10_500, 4_700, null, false)]
    [InlineData(10_500, 4_700, 16_000, true)]
    [InlineData(10_777, 4_814, 16_000, false)]
    public void QueenOverdriveRechecksObservedWarningsAtTheLastWeave(
        int deployedMs, int warningMs, int? returnMs, bool use)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var robotMs = (int)MachinistJobFacts.QueenDurationMs - deployedMs;
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, robotMs, latencyMs: 50) with
            {
                WorldHints = new WorldHints
                {
                    IsAvailable = true, NextDowntimeInMs = warningMs, NextDowntimeEndInMs = returnMs
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Overdrive.Key);
        });
    }

    [Theory]
    [InlineData(4_750, 1)]
    [InlineData(5_600, 0)]
    public void QueenOverdriveIsIssuedOnceOnlyWhenTheColliderIsAtRisk(int warningMs, int expected)
    {
        var timeline = new TimelineSchedule(180_000,
            [new TimelineSegment(OverdriveNow + warningMs, OverdriveNow + 16_000, TimelineWindowFlags.Untargetable)],
            [], [], []);
        var trace = Run(3_000, enableBurst: true, timeline: timeline,
            prepare: world =>
            {
                world.SetGauge(ActiveQueen(2_000));
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = OverdriveNow });
                world.PutOnRecast(MachinistJobFacts.SplitShot, MachinistJobFacts.BaseGcdMs - 1_050);
            },
            onFrame: (world, _) => world.SetEncounter(world.Encounter with
                { CombatElapsedMs = OverdriveNow + world.MonotonicTimeMs }));
        Assert.Equal(expected, trace.Count(x => x.Id == MachinistJobFacts.QueenOverdrive));
    }

    [Theory]
    [InlineData(16_000, 0, true)]
    [InlineData(null, 0, false)]
    [InlineData(int.MaxValue, 0, false)]
    [InlineData(11_000, 20, true)]
    [InlineData(11_000, 30, false)]
    public void QueenOverdriveRequiresKnownReturnAndBatteryRoomAfterColliderLoss(
        int? returnMs, byte battery, bool use)
    {
        // 15.2 秒转场。若 11 秒后回场，共享复唱期间转场前后各有两次回电机会。
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 2_100) with
            {
                JobGauge = ActiveQueen(2_100, battery),
                WorldHints = new WorldHints
                {
                    IsAvailable = true, NextDowntimeInMs = 5_300, NextDowntimeEndInMs = returnMs
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Overdrive.Key);
        });
    }

    [Theory]
    [InlineData(2_100, 5_300, 99, 900, true)]
    [InlineData(2_100, 5_300, 100, 900, false)]
    [InlineData(2_500, 5_600, 0, 1_100, true)]
    [InlineData(2_501, 5_600, 0, 1_100, false)]
    [InlineData(3_000, 5_600, 0, 1_100, false)]
    [InlineData(3_001, 5_600, 0, 1_100, false)]
    public void QueenOverdriveProtectsColliderTimingAndLimitsLostPunches(
        int robotMs, int stopMs, int latencyMs, int gcdMs, bool use)
    {
        // 第二组下一插已来不及。召唤后第 9 秒仍可能剩三拳，为拳击调度预留半秒。
        var timeline = new TimelineSchedule(180_000,
            [new TimelineSegment(OverdriveNow + stopMs, OverdriveNow + 16_000, TimelineWindowFlags.Untargetable)],
            [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, robotMs, latencyMs, gcdMs);
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    [Theory]
    [InlineData(9_828, 5_410, 2_066, 2, false)]
    [InlineData(10_042, 5_158, 2_022, 2, false)]
    [InlineData(10_932, 4_659, 1_044, 1, false)]
    [InlineData(10_932, 4_268, 1_044, 1, true)]
    public void QueenOverdriveKeepsTheFirstSlotAndReassessesTheLast(
        int deployedMs, int warningMs, int gcdMs, int slots, bool use)
    {
        // 复用三处空插的时序，补入完整转场。前两处仍可等，第三处对比正常收尾与更早停手。
        var timeline = new TimelineSchedule(180_000,
            [new TimelineSegment(OverdriveNow + warningMs, OverdriveNow + 16_000, TimelineWindowFlags.Untargetable)],
            [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var robotMs = (int)MachinistJobFacts.QueenDurationMs - deployedMs;
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, robotMs, latencyMs: 50, gcdMs: gcdMs);
            frame = frame with { ExecutionWindow = frame.ExecutionWindow with { RemainingWeaveCapacity = slots } };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    [Theory]
    [InlineData(2_300, 5_500, 20, false)]
    [InlineData(2_300, 5_500, 80, true)]
    [InlineData(2_100, 5_500, 80, false)]
    [InlineData(2_500, 5_700, 80, true)]
    [InlineData(2_500, 5_760, 80, false)]
    public void QueenOverdriveWaitsOnlyWhenNextSampledWeaveCanLandBothHits(
        int robotMs, int warningMs, int sampleMs, bool use)
    {
        // 20ms 采样时下一插恰好在 1500ms。80ms 采样时战技和动作锁分别需 960ms、640ms。
        // 后两例在 1600ms 和 1680ms 各有一段行动锁，第一帧可下令时间推迟至 1760ms。
        var timeline = new TimelineSchedule(180_000, [
            new TimelineSegment(OverdriveNow + 1_590, OverdriveNow + 1_610, TimelineWindowFlags.ActionLocked),
            new TimelineSegment(OverdriveNow + 1_670, OverdriveNow + 1_690, TimelineWindowFlags.ActionLocked),
            new TimelineSegment(OverdriveNow + warningMs, OverdriveNow + 16_000, TimelineWindowFlags.Untargetable),
        ], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, robotMs);
            frame = frame with { ExecutionWindow = frame.ExecutionWindow with { RemainingWeaveCapacity = 1 } };
            for (var offset = 2 * sampleMs; offset > 0; offset -= sampleMs)
            {
                var now = OverdriveNow - offset;
                rotation.OnUpdate(frame with
                {
                    Header = new(now, 10, 1),
                    Encounter = frame.Encounter with { CombatElapsedMs = now },
                    ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 900 + offset },
                    JobGauge = ActiveQueen(robotMs + offset)
                }, 1);
            }
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    [Fact]
    public void QueenOverdriveDoesNotTradePunchesForOneTargetDespawnBeforeCollider()
    {
        var timeline = new TimelineSchedule(180_000, [], [],
            [new TimelineTarget("add", (uint)DummyId, TimelineTargetRole.Focus, 0, OverdriveNow + 5_300, [])], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 2_100) with
            {
                Entities = new[]
                {
                    EnemyEntity(DummyId, new(0, 0, 3)).Snapshot,
                    EnemyEntity(DummyId + 1, new(0, 0, 5)).Snapshot,
                }
            };
            rotation.OnUpdate(frame, 1);
            Assert.NotEqual(MachinistActions.Overdrive.Key, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        }, timeline);
    }
}
