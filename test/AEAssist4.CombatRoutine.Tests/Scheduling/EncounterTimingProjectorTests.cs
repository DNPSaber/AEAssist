using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>宿主单点时序投影器 <see cref="EncounterTimingProjector"/> 行为与零分配回归测试。</summary>
public sealed class EncounterTimingProjectorTests
{
    private sealed class StubTimeline(TimelineSchedule? schedule, TimelinePhaseState phaseState = default, TimelineDowntimeForecast forecast = default) : ICombatTimeline
    {
        public TimelineSchedule? Current { get; } = schedule;
        public TimelinePhaseState PhaseState { get; } = phaseState;
        public TimelineDowntimeForecast DowntimeForecast { get; } = forecast;
    }

    private static CombatFrame FrameWith(long elapsedMs, EntitySnapshot[] entities, WorldHints hints = default) => new()
    {
        Header = new CombatFrameHeader(elapsedMs, 1000, 1),
        Player = default(PlayerSnapshot) with { ObjectId = 1 },
        Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = elapsedMs },
        Entities = entities,
        WorldHints = hints
    };

    private static EntitySnapshot LiveHostile(ulong id) => new()
    {
        ObjectId = id,
        Category = CombatEntityCategory.Hostile,
        IsHostile = true,
        IsDead = false,
        CurrentHp = 100,
        IsTargetable = true,
        IsInvincible = false
    };

    [Fact]
    public void UntargetablePrimaryWithLiveHostileSkipsZeroDowntimeAndIgnoresZeroHint()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new("p1", null, null,
                [
                    new(0, 5_000, TimelineWindowFlags.Untargetable),
                    new(6_000, 3_000, TimelineWindowFlags.ActionLocked)
                ],
                [new TimelineEncounterEvent("enrage", 12_000, 999, "Enrage", 0, 0, TimelineEncounterEventKind.Enrage, TimelineDamageType.Magical, TimelineEventSeverity.Lethal, "p1")],
                [], [])
        ]);
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], graph);
        var timeline = new StubTimeline(schedule, new("p1", 2_000, 0));
        var zeroHint = new WorldHints { IsAvailable = true, NextDowntimeInMs = 0 };
        var frame = FrameWith(2_000, [LiveHostile(20)], zeroHint);

        Assert.True(EncounterTimingProjector.ShouldSuppressZeroDowntimeWorldHint(in frame, timeline));
        var projection = EncounterTimingProjector.Project(in frame, timeline, in zeroHint);
        Assert.True(projection.IsProjected);
        Assert.True(projection.IsPhaseGraphActive);
        Assert.True(projection.HasAttackableTarget);
        Assert.Equal(0L, projection.PrimaryTargetUntargetableInMs);
        Assert.Equal(4_000L, projection.GlobalActionLockInMs);
        Assert.False(projection.IsGlobalDowntime);
        Assert.Equal(4_000L, projection.EffectiveDowntimeInMs);
        // 相位图模式下 FightRemainingMs 只认当前阶段 Enrage（12_000 - 2_000 = 10_000），忽略静态 lengthMs=60_000。
        Assert.Equal(10_000L, projection.FightRemainingMs);
    }

    [Fact]
    public void ActionLockedIsAlwaysGlobalDowntimeAndZeroAllocOnHotPath()
    {
        var graph = new TimelinePhaseGraph("locked",
        [
            new("locked", null, null, [new(0, 10_000, TimelineWindowFlags.ActionLocked)], [], [], [])
        ]);
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], graph);
        var timeline = new StubTimeline(schedule, new("locked", 2_000, 0));
        var frame = FrameWith(2_000, [LiveHostile(20)]);
        var hints = default(WorldHints);

        Assert.False(EncounterTimingProjector.ShouldSuppressZeroDowntimeWorldHint(in frame, timeline));
        var projection = EncounterTimingProjector.Project(in frame, timeline, in hints);
        Assert.True(projection.IsGlobalDowntime);
        Assert.Equal(0L, projection.GlobalActionLockInMs);
        Assert.Equal(0L, projection.EffectiveDowntimeInMs);
        Assert.Equal(long.MaxValue, projection.FightRemainingMs);

        for (var i = 0; i < 64; i++)
            _ = EncounterTimingProjector.Project(in frame, timeline, in hints);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_000; i++)
            _ = EncounterTimingProjector.Project(in frame, timeline, in hints);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
