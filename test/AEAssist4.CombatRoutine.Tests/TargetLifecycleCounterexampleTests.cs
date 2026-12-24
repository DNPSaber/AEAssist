using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
// 两个同名枚举数值不同，不能混：Contracts 那个是 catalog 声明，MemApi 那个是提交时告诉宿主的种类。
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;

namespace AEAssist4.CombatRoutine.Tests;

// 目标实例生命周期的手算反例测试：boss 交替、add 重入与逐目标可选中。
// 与 `SimulatedCombatWorldTimelineTests` 分工：前者验证边沿是否按声明发生，本类验证事件与威力归属。
public sealed class TargetLifecycleCounterexampleTests
{
    private const uint CausticBiteId = 7_406;
    private const uint CausticStatusId = 1_200;
    private const uint CausticPotency = 150;
    private const float CausticTick = 20f;
    private const uint FirstBossDataId = 101;
    private const uint SecondBossDataId = 102;
    private const uint AddDataId = 201;

    private static readonly TimelineInterval[] WholeFight = [];

    /// <summary>
    /// 两个 boss 交替（A `[0,8000)`、B `[8000,20000)`）：各自保留独立 DoT 跳伤（A=40、B=20、总计=60）。
    /// </summary>
    [Fact]
    public void TwoBossesAlternateAndEachKeepsItsOwnDots()
    {
        var world = WorldWith(
            new TimelineSchedule(
                20_000,
                [],
                [],
                [
                    new TimelineTarget("a", FirstBossDataId, TimelineTargetRole.Focus, 0, 8_000, WholeFight),
                    new TimelineTarget("b", SecondBossDataId, TimelineTargetRole.Focus, 8_000, 20_000, WholeFight),
                ],
                []),
            DotAction());
        world.SetDotTickPhase(0);

        var first = world.TimelineTargets[0].ObjectId;
        Assert.NotEqual(0UL, first);
        Assert.Equal(0UL, world.TimelineTargets[1].ObjectId);          // B 还没出现

        Assert.True(Dot(world, first));
        world.Advance(3_000);                                          // t=3000：A 跳 20
        world.Advance(3_000);                                          // t=6000：A 再跳 20
        Assert.Equal(40d, world.PotencyByStatus.GetValueOrDefault(CausticStatusId), 3);

        world.Advance(2_000);                                          // t=8000：A 离场、B 上场
        Assert.False(world.TimelineTargets[0].IsPresent);
        var second = world.TimelineTargets[1].ObjectId;
        Assert.NotEqual(0UL, second);
        Assert.NotEqual(first, second);                                 // 两个独立实例，不是同一个 id 复用
        Assert.True(world.TryGetEntity(second, out _));

        Assert.True(Dot(world, second));
        world.Advance(1_000);                                          // t=9000：只有 B 跳 20

        Assert.Equal(60d, world.PotencyByStatus.GetValueOrDefault(CausticStatusId), 3);
        Assert.Equal(40d, DotPotencyOn(world, first), 3);
        Assert.Equal(20d, DotPotencyOn(world, second), 3);
    }

    /// <summary>
    /// add 消失后以同 DataId 再次出现视为新实例：两跳分别归属不同 ObjectId（各 20，总计 40）。
    /// </summary>
    [Fact]
    public void AnAddThatDespawnsAndComesBackIsANewInstanceWithItsOwnDots()
    {
        var world = WorldWith(
            new TimelineSchedule(
                20_000,
                [],
                [],
                [
                    new TimelineTarget("add-1", AddDataId, TimelineTargetRole.Focus, 0, 4_000, WholeFight),
                    new TimelineTarget("add-2", AddDataId, TimelineTargetRole.Focus, 6_000, 12_000, WholeFight),
                ],
                []),
            DotAction());
        world.SetDotTickPhase(0);

        var firstInstance = world.TimelineTargets[0].ObjectId;
        Assert.NotEqual(0UL, firstInstance);
        Assert.True(Dot(world, firstInstance));
        world.Advance(3_000);                                          // t=3000：第一只跳 20
        Assert.Equal(20d, DotPotencyOn(world, firstInstance), 3);

        world.Advance(1_000);                                          // t=4000：第一只消失
        Assert.False(world.TimelineTargets[0].IsPresent);
        Assert.False(world.TryGetEntity(firstInstance, out _));

        world.Advance(2_000);                                          // t=6000：第二只出现
        var secondInstance = world.TimelineTargets[1].ObjectId;
        Assert.NotEqual(0UL, secondInstance);
        Assert.NotEqual(firstInstance, secondInstance);
        Assert.True(world.TryGetEntity(secondInstance, out _));

        Assert.True(Dot(world, secondInstance));
        world.Advance(3_000);                                          // t=9000：第二只跳 20

        Assert.Equal(40d, world.PotencyByStatus.GetValueOrDefault(CausticStatusId), 3);
        Assert.Equal(20d, DotPotencyOn(world, firstInstance), 3);
        Assert.Equal(20d, DotPotencyOn(world, secondInstance), 3);
        Assert.Equal(2, world.DamageLog.Count(e => e.IsDot));
    }

    /// <summary>
    /// 可选中为逐目标属性：A 在 `[3000,6000)` 不可选中期间，B 仍保持可选中。
    /// </summary>
    [Fact]
    public void OneTargetCanBeUntargetableWhileTheOtherStaysSelectable()
    {
        var world = WorldWith(
            new TimelineSchedule(
                20_000,
                [],
                [],
                [
                    new TimelineTarget("a", FirstBossDataId, TimelineTargetRole.Focus, 0, 20_000,
                        [new TimelineInterval(0, 3_000), new TimelineInterval(6_000, 20_000)]),
                    new TimelineTarget("b", SecondBossDataId, TimelineTargetRole.Focus, 0, 20_000, WholeFight),
                ],
                []),
            DotAction());

        Assert.True(world.TimelineTargets[0].IsTargetable);
        Assert.True(world.TimelineTargets[1].IsTargetable);
        Assert.False(world.IsTargetInvulnerable);                       // 不可选中与免疫是两件事

        world.Advance(3_000);                                          // t=3000：A 掉可选中，B 不受影响
        Assert.False(world.TimelineTargets[0].IsTargetable);
        Assert.True(world.TimelineTargets[1].IsTargetable);
        Assert.True(world.TimelineTargets[0].IsPresent);                // 只是选不中，人还在

        world.Advance(3_000);                                          // t=6000：A 恢复
        Assert.True(world.TimelineTargets[0].IsTargetable);
        Assert.True(world.TimelineTargets[1].IsTargetable);
    }

    private static bool Dot(SimulatedCombatWorld world, ulong targetObjectId) =>
        world.TryUseAction(CausticBiteId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(targetObjectId))
            .Succeeded;

    // 逐目标读跳伤威力：`PotencyByStatus` 把两个目标加在一起，分不出"这两跳各是谁的"。
    private static double DotPotencyOn(SimulatedCombatWorld world, ulong targetObjectId) =>
        world.DamageLog
            .Where(e => e.IsDot && e.TargetObjectId == targetObjectId)
            .Sum(e => (double)e.Potency);

    private static SimulatedCombatWorld WorldWith(TimelineSchedule timeline, params SimulatedActionSpec[] specs)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayerLevel(100);
        world.SetHitRates(SimulatedHitRates.None);
        world.DeclareRange(specs);
        world.SetSchedule(new FightSchedule(timeline));
        return world;
    }

    private static SimulatedActionSpec DotAction() =>
        SimulatedActionSpec.Gcd(CausticBiteId, recastMs: 1, animationLockMs: 0) with
        {
            Level = 64,
            Potency = CausticPotency,
            AppliedStatuses = [new SimulatedAppliedStatus(CausticStatusId, 45_000, Potency: CausticTick)]
        };
}
