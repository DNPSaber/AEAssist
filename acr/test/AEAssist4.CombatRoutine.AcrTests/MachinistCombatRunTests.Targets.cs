using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>野火期间分别验证自动范围选优和玩家主动更换硬目标。</summary>
public sealed partial class MachinistCombatRunTests
{
    [Theory]
    [InlineData(1, 1_900, true)]
    [InlineData(3, 1_900, false)]
    [InlineData(1, 450, false)]
    [InlineData(28, 1_900, false)]
    [InlineData(1, 9_900, true, true)] // 缓存后才挂上本人野火
    [InlineData(1, 1_900, false, false, true)] // 死亡目标仍有野火残留
    public void CachedFullMetalAimFallsBackWhenWildfireTargetLeavesTheSplash(
        int currentZ, int wildfireMs, bool fallback, bool newlyMarked = false, bool dead = false)
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is FullMetalField or SplitShot or Wildfire,
                state => state with { TargetCompatibility = ActionTargetCompatibility.Hostile });
            CombatFrame At(int elapsedMs, float primaryZ)
            {
                var frame = SingleTargetFrame(100_000 + elapsedMs, 550 - elapsedMs, states, 0);
                var player = frame.Player.ObjectId;
                var ready = new StatusSnapshot(player, FullMetalMachinist, player, 20_000 - elapsedMs, 1);
                var wildfire = new StatusSnapshot(DummyId, WildfireStatus, player, wildfireMs + 100 - elapsedMs,
                    newlyMarked ? (byte)0 : (byte)5);
                return frame with
                {
                    EnemyList = new(Availability.Available, new[]
                    {
                        new EnemyListEntry(DummyId, 100), new EnemyListEntry(11, 100), new EnemyListEntry(12, 100)
                    }),
                    Entities = new[]
                    {
                        EnemyEntity(DummyId, new(0, 0, primaryZ)).Snapshot with { IsDead = dead && elapsedMs > 0 },
                        EnemyEntity(11, new(0, 0, 7)).Snapshot,
                        EnemyEntity(12, new(0, 0, 11)).Snapshot
                    },
                    Statuses = newlyMarked && elapsedMs == 0 ? new[] { ready } : new[] { ready, wildfire }
                };
            }

            // 首帧 10、11、12 分别位于 3、7、11 码，宿主缓存以 11 为圆心的三目标建议 150 ms。
            rotation.OnUpdate(At(0, 3), 1);
            var cached = new AoeTargetingDecision(11, MachinistActions.FullMetal.Key, 500, 3);
            var moved = At(100, currentZ) with { AoeTargeting = cached };
            rotation.OnUpdate(moved, 1);
            var result = rotation.Resolve(moved, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(MachinistActions.FullMetal.Key, result.Intent.ActionKey);
            if (fallback)
                Assert.Equal(ActionTargetKind.CurrentTarget, result.Intent.Target.Kind);
            else
                Assert.Equal(ActionTarget.ForObjectId(11), result.Intent.Target);
        });
    }

    [Theory]
    [InlineData(true, 2_000, false, 10UL)]
    [InlineData(true, 2_000, true, 11UL)]
    [InlineData(false, 2_000, false, 12UL)]
    [InlineData(true, 250, false, 12UL)]
    public void WildfireSixthHitKeepsTheMarkedEnemyInFullMetalSplash(
        bool mine, int wildfireMs, bool overlapping, ulong expectedTarget)
    {
        var trace = Run(1_000, enableBurst: true, stepMs: 50, prepare: world =>
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
            // 当前目标在另一组敌人之外，或只有以 11 为圆心才能同时命中 10、11、12。
            var primary = EnemyEntity(DummyId, new(0, 0, 3));
            world.SetEntities(overlapping
                ? [PlayerEntity(), primary, EnemyEntity(11, new(0, 0, 7)), EnemyEntity(12, new(0, 0, 11))]
                : [PlayerEntity(), primary, EnemyEntity(11, new(8, 0, 10)), EnemyEntity(12, new(12, 0, 10)),
                    EnemyEntity(13, new(16, 0, 10))]);
            var player = world.Player.ObjectId;
            world.SetStatuses([
                new StatusSnapshot(player, FullMetalMachinist, player, 20_000, 1),
                new StatusSnapshot(DummyId, WildfireStatus, mine ? player : player + 1, wildfireMs, 5)
            ]);
            world.PutOnRecast(SplitShot, BaseGcdMs - 400);
            foreach (var action in new[] { AirAnchor, Drill, ChainSaw })
                world.PutOnRecast(action, 0);
        }, targeting: settings => settings.Enabled = true, inspect: world =>
        {
            Assert.Equal(DummyId, world.CurrentTargetObjectId);
            var attempts = App.Resolve<ICombatRoutineService>().Snapshot.Attempts;
            Assert.Equal(expectedTarget, Assert.Single(attempts, a => a.ActualId == FullMetalField).TargetObjectId);
        });
        Assert.Equal(FullMetalField, trace.First(a => a.Kind == SimulatedActionKind.Gcd).Id);
    }

    // 飞锯指向另一侧三人时会漏掉当前目标。若野火目标已出射程，则仍可打另一侧。
    [Theory]
    [InlineData(6, 10UL)]
    [InlineData(28, 11UL)]
    public void WildfireOnlyRestrictsChainSawWhenOriginalTargetIsReachable(int distance, ulong expectedTarget)
    {
        var trace = Run(1_000, enableBurst: true, prepare: world =>
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
            world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new(-distance, 0, 0)), EnemyEntity(11, new(0, 0, 8)),
                EnemyEntity(12, new(0.5f, 0, 12)), EnemyEntity(13, new(-0.5f, 0, 16))]);
            world.SetStatuses([new StatusSnapshot(DummyId, WildfireStatus, world.Player.ObjectId, 2_000, 5)]);
            world.PutOnRecast(SplitShot, BaseGcdMs);
            world.PutOnRecast(AirAnchor, 0);
            world.PutOnRecast(Drill, 0);
        }, targeting: settings => settings.Enabled = false, inspect: world =>
        {
            Assert.Equal(DummyId, world.CurrentTargetObjectId);
            var attempts = App.Resolve<ICombatRoutineService>().Snapshot.Attempts;
            Assert.Equal(expectedTarget, Assert.Single(attempts, a => a.ActualId == ChainSaw).TargetObjectId);
        });
        Assert.Equal(ChainSaw, trace.First(a => a.Kind == SimulatedActionKind.Gcd).Id);
    }

    // 第 12、13 场分别在第一发后、第一发前换目标。用显式切换模拟同一现象，不假定实战由谁切换。
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(6)]
    public void WildfireDoesNotOverrideManualTargetChangesDuringFiveShots(int hitsBeforeSwitch)
    {
        var shots = 0;
        var trace = Run(11_000, enableBurst: true, stepMs: 33, prepare: world =>
        {
            PrepareWildfireOnlyWeave(world, inDuty: true);
            world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new(0, 0, 3)), EnemyEntity(DummyId + 1, new(-8, 0, 0))]);
        }, onAction: (world, action) =>
        {
            if (action == BlazingShot)
                shots++;
            if (action is Hypercharge or BlazingShot && hitsBeforeSwitch == shots)
                world.SetCurrentTarget(DummyId + 1);
        }, inspect: _ =>
        {
            var attempts = App.Resolve<ICombatRoutineService>().Snapshot.Attempts;
            var wildfire = Assert.Single(attempts, a => a.ActualId == Wildfire);
            Assert.Equal(DummyId, wildfire.TargetObjectId);
            var hits = attempts.Where(a => a.SubmittedAtMs > wildfire.SubmittedAtMs &&
                (a.ActualId == BlazingShot || ComboActions.Contains(a.ActualId))).ToArray();
            Assert.Equal(6, hits.Length);
            Assert.All(hits.Take(hitsBeforeSwitch), a => Assert.Equal(DummyId, a.TargetObjectId));
            Assert.All(hits.Skip(hitsBeforeSwitch), a => Assert.Equal(DummyId + 1, a.TargetObjectId));
        });
        var wildfireMs = Assert.Single(trace, a => a.Id == Wildfire).Ms;
        Assert.True(Assert.Single(trace, a => a.Id == Hypercharge).Ms > wildfireMs);
        Assert.Equal(5, shots);
        Assert.Equal(6, trace.Count(a => a.Kind == SimulatedActionKind.Gcd &&
            a.Ms > wildfireMs && a.Ms < wildfireMs + WildfireDurationMs));
    }
}
