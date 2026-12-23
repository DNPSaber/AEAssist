using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>人偶已在场时，只在能挽回自然收尾的最后安全插槽使用超档。</summary>
public sealed partial class MachinistCombatRunTests
{
    private const int OverdriveNow = 100_000;

    [Fact]
    public void MissingOverdriveDoesNotBlockTheNextChargedShot()
    {
        var timeline = new TimelineSchedule(OverdriveNow + 6_200, [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            // 满足提前结算窗口，但宿主没有提供超档动作状态，仍须继续评估普通能力技。
            var entries = rotation.ActionCatalog.Entries;
            var frame = OverdriveFrame(entries, 4_500) with
            {
                ActionStates = BuildAvailableStates(entries, id => id is SplitShot or GaussRound,
                    state => state.CanonicalId == GaussRound
                        ? state with { CurrentCharges = 3, MaximumCharges = 3 } : state)
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(MachinistActions.Gauss.Key, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        }, timeline);
    }

    [Theory]
    [InlineData(4_500, 6_200, 0, true)]
    [InlineData(4_500, 6_200, 300, false)]
    [InlineData(4_500, 5_999, 0, false)]
    [InlineData(4_500, 6_500, 0, false)]
    [InlineData(5_500, 6_200, 0, false)]
    [InlineData(0, 6_200, 0, false)]
    public void QueenOverdriveAtFightEndRequiresAPositiveTrade(int robotMs, int remainingMs, int latencyMs, bool use)
    {
        var timeline = new TimelineSchedule(OverdriveNow + remainingMs, [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, robotMs, latencyMs);
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(use, result.Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    [Theory]
    [InlineData(TimelineWindowFlags.Untargetable, 4_300, 15_000, true)]
    [InlineData(TimelineWindowFlags.Invulnerable, 4_300, 15_000, true)]
    [InlineData(TimelineWindowFlags.Untargetable, 4_300, 6_000, false)]
    [InlineData(TimelineWindowFlags.ActionLocked, 4_300, 15_000, false)]
    [InlineData(TimelineWindowFlags.Untargetable, 3_900, 15_000, false)]
    [InlineData(TimelineWindowFlags.Untargetable, 5_000, 15_000, true)]
    [InlineData(TimelineWindowFlags.Untargetable, 6_900, 15_000, false)]
    public void QueenOverdriveRequiresLosingTheNaturalFinisherDuringDowntime(
        TimelineWindowFlags flags, int startMs, int endMs, bool use)
    {
        var timeline = new TimelineSchedule(180_000,
            [new TimelineSegment(OverdriveNow + startMs, OverdriveNow + endMs, flags)], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 5_500);
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(use, result.Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    [Theory]
    [InlineData(5_500, 4_300, 6_000, 5_000, true)]
    [InlineData(5_500, 3_000, 5_000, 5_000, true)]
    [InlineData(5_500, 1_200, 2_000, 5_000, true)]
    [InlineData(5_500, 0, 2_000, 5_000, false)]
    // 目标到 +5800 才无敌，最迟 +1800 下令。下一插在 +1500，锁前或解锁后赶得上就等。
    [InlineData(6_000, 1_501, 6_000, 5_800, false)]
    [InlineData(6_000, 1_500, 6_000, 5_800, true)]
    [InlineData(6_000, 1_200, 1_800, 5_800, false)]
    [InlineData(6_000, 1_200, 1_801, 5_800, true)]
    public void QueenOverdriveSeparatesOrderLocksFromTargetLoss(
        int robotMs, int lockStart, int lockEnd, int targetLoss, bool use)
    {
        AssertOverdriveOrder(robotMs, 80_000, use,
            new TimelineSegment(OverdriveNow + lockStart, OverdriveNow + lockEnd, TimelineWindowFlags.ActionLocked),
            new TimelineSegment(OverdriveNow + targetLoss, OverdriveNow + 16_000, TimelineWindowFlags.Invulnerable));
    }

    [Theory]
    // 单插时先等战技解锁再留 600ms。双插时解锁后还要给下一拍留足出手时间。
    [InlineData(900, 1, 850, 1_200, false)]
    [InlineData(900, 1, 850, 1_201, true)]
    [InlineData(1_800, 2, 500, 1_100, false)]
    [InlineData(1_800, 2, 500, 1_300, true)]
    public void QueenOverdriveWaitsOnlyForAWeaveThatFitsAroundTheWeaponskill(
        int gcdMs, int capacity, int lockStart, int lockEnd, bool use)
    {
        var timeline = new TimelineSchedule(180_000, [
            new TimelineSegment(OverdriveNow + lockStart, OverdriveNow + lockEnd, TimelineWindowFlags.ActionLocked),
            new TimelineSegment(OverdriveNow + 5_800, OverdriveNow + 16_000, TimelineWindowFlags.Invulnerable),
        ], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 6_000, gcdMs: gcdMs);
            frame = frame with
            {
                ExecutionWindow = frame.ExecutionWindow with { RemainingWeaveCapacity = capacity }
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    [Theory]
    [InlineData(TimelineWindowFlags.Untargetable, 8_000, true)]
    [InlineData(TimelineWindowFlags.Invulnerable, 7_900, true)]
    [InlineData(TimelineWindowFlags.ActionLocked, 8_000, false)]
    public void QueenOverdriveChecksEveryLockAndOnlyMergesTargetLosses(TimelineWindowFlags last, int start, bool use)
    {
        // 第一段锁在下一插前已解除，第二段锁覆盖最晚下令点。只有目标持续消失才损失自然末击。
        AssertOverdriveOrder(6_000, 80_000, use,
            new TimelineSegment(OverdriveNow + 1_000, OverdriveNow + 1_100, TimelineWindowFlags.ActionLocked),
            new TimelineSegment(OverdriveNow + 1_400, OverdriveNow + 2_000, TimelineWindowFlags.ActionLocked),
            new TimelineSegment(OverdriveNow + 5_800, OverdriveNow + 8_000, TimelineWindowFlags.Untargetable),
            new TimelineSegment(OverdriveNow + start, OverdriveNow + 16_000, last));
    }

    [Theory]
    [InlineData(7_500, 7_499, true, false)]
    [InlineData(7_500, 7_500, true, true)]
    [InlineData(7_500, 7_501, true, true)]
    [InlineData(7_500, 8_000, true, true)]
    [InlineData(7_500, 9_501, true, true)]
    [InlineData(6_000, 8_000, true, true)]
    [InlineData(5_999, 8_000, true, false)]
    [InlineData(7_500, 8_000, false, false)]
    public void QueenOverdriveRequiresReturnBeforeFightEndToPreserveNaturalFinish(
        int fightMs, int returnMs, bool targetLost, bool use)
    {
        var flags = targetLost ? TimelineWindowFlags.Untargetable : TimelineWindowFlags.ActionLocked;
        AssertOverdriveOrder(5_500, fightMs, use,
            new TimelineSegment(OverdriveNow + 4_300, OverdriveNow + returnMs, flags));
    }

    private static void AssertOverdriveOrder(int robotMs, int fightMs, bool use, params TimelineSegment[] windows)
    {
        var timeline = new TimelineSchedule(OverdriveNow + fightMs, windows, [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, robotMs);
            rotation.OnUpdate(frame, 1);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    // 第 13 场 04:05.426 确认人偶。超档解锁后的四次预告均来不及打完双收尾。
    [Theory]
    [InlineData(7_043, 1_746)]
    [InlineData(7_270, 1_519)]
    [InlineData(7_329, 1_462)]
    [InlineData(7_531, 1_259)]
    public void QueenOverdriveSkipsLateWarningsAfterDeployment(int deployedMs, int warningMs)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, (int)QueenDurationMs - deployedMs) with
            {
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = warningMs }
            };
            rotation.OnUpdate(frame, 1);
            Assert.NotEqual(MachinistActions.Overdrive.Key, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        });
    }

    [Theory]
    [InlineData(4_300, 11_000, 0, true)]
    [InlineData(4_300, 11_000, 50, false)]
    [InlineData(4_300, 16_000, 50, true)]
    [InlineData(4_300, null, 0, false)]
    [InlineData(4_300, int.MaxValue, 0, false)]
    [InlineData(4_300, 5_000, 0, false)]
    [InlineData(null, null, 0, false)]
    public void QueenOverdriveRequiresACompleteExternalHint(int? startMs, int? endMs, byte battery, bool use)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 5_500) with
            {
                JobGauge = ActiveQueen(5_500, battery),
                WorldHints = new WorldHints
                {
                    IsAvailable = true, NextDowntimeInMs = startMs, NextDowntimeEndInMs = endMs
                }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(use, result.Intent.ActionKey == MachinistActions.Overdrive.Key);
        });
    }

    [Theory]
    [InlineData(QueensGambitLevel - 1, QueenOverdrive, true, true)]
    [InlineData(MaxLevel, RookOverdrive, true, true)]
    [InlineData(MaxLevel, QueenOverdrive, false, true)]
    [InlineData(MaxLevel, QueenOverdrive, true, false)]
    public void QueenOverdriveRequiresAnActiveUpgradedQueenAndUsableAction(
        byte level, uint resolved, bool active, bool usable)
    {
        var timeline = new TimelineSchedule(OverdriveNow + 6_200, [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 4_500);
            frame = frame with
            {
                Player = frame.Player with { Level = level },
                JobGauge = active ? frame.JobGauge : BatteryGauge(0),
                ActionStates = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id == RookOverdrive,
                    entry => entry with { ResolvedId = resolved, IsUsable = usable })
            };
            rotation.OnUpdate(frame, 1);
            Assert.NotEqual(MachinistActions.Overdrive.Key, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        }, timeline);
    }

    [Theory]
    [InlineData(ExecutionHistoryState.Submitted, false)]
    [InlineData(ExecutionHistoryState.Confirmed, false)]
    [InlineData(ExecutionHistoryState.Rejected, true)]
    public void QueenOverdriveRetriesOnlyAfterFailure(ExecutionHistoryState state, bool retry)
    {
        var timeline = new TimelineSchedule(OverdriveNow + 6_200, [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var attempt = Confirmed(1, MachinistActions.Overdrive, DummyId, OverdriveNow - 150)
                with { ActualId = QueenOverdrive, State = state };
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 4_500) with
            {
                ExecutionHistory = new ExecutionHistory(new[] { attempt })
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(retry, result.Intent.ActionKey == MachinistActions.Overdrive.Key);
        }, timeline);
    }

    [Fact]
    public void QueenOverdriveYieldsToPairedHypercharge()
    {
        var timeline = new TimelineSchedule(OverdriveNow + 6_200, [], [], [], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 4_500) with
            {
                ExecutionHistory = new ExecutionHistory(new[]
                    { Confirmed(1, MachinistActions.Wildfire, DummyId, OverdriveNow - 750) })
            };
            rotation.OnUpdate(frame, 1);
            Assert.Equal(MachinistActions.Hypercharge.Key, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey);
        }, timeline);
    }

    [Fact]
    public void QueenOverdriveDoesNotTreatOneDespawnAsPartyDowntime()
    {
        var timeline = new TimelineSchedule(180_000, [], [],
            [new TimelineTarget("add", (uint)DummyId, TimelineTargetRole.Focus, 0, OverdriveNow + 4_300, [])], []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var frame = OverdriveFrame(rotation.ActionCatalog.Entries, 5_500) with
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

    [Theory]
    [InlineData("auto", true)]
    [InlineData("100", false)]
    public void QueenOverdriveSendsOneOrderOnlyInAutomaticMode(string robotBattery, bool use)
    {
        var timeline = new TimelineSchedule(180_000,
            [new TimelineSegment(OverdriveNow + 5_300, OverdriveNow + 16_000, TimelineWindowFlags.Untargetable)],
            [], [], []);
        var trace = Run(3_000, enableBurst: true, robotBattery: robotBattery, timeline: timeline,
            prepare: world =>
            {
                world.SetGauge(ActiveQueen(6_000));
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = OverdriveNow });
                world.PutOnRecast(SplitShot, BaseGcdMs - 1_800);
            },
            onFrame: (world, _) => world.SetEncounter(world.Encounter with
                { CombatElapsedMs = OverdriveNow + world.MonotonicTimeMs }));
        Assert.Equal(use ? 1 : 0, trace.Count(x => x.Id == QueenOverdrive));
    }

    private static CombatFrame OverdriveFrame(
        IReadOnlyList<ActionCatalogEntry> entries, int robotMs, int latencyMs = 0, int gcdMs = 900)
    {
        var states = BuildAvailableStates(entries, id => id is RookOverdrive or SplitShot or Hypercharge or HeatBlast);
        var frame = SingleTargetFrame(OverdriveNow, gcdMs, states, HeatCost);
        return frame with
        {
            JobGauge = ActiveQueen(robotMs),
            ExecutionWindow = frame.ExecutionWindow with
            {
                WeaveLockBudgetMs = 600, EstimatedLatencyMs = latencyMs, SafetyMarginMs = 0
            }
        };
    }

    private static JobGaugePayload ActiveQueen(int robotMs, byte battery = 0) => new(JobGaugeKind.Machinist, 1, null)
    {
        Machinist = new MachinistGauge
        {
            Heat = HeatCost, Battery = battery, IsRobotActive = true, RobotRemainingMs = robotMs, LastSummonBatteryPower = 70
        }
    };
}
