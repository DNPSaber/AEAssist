using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>同一场战斗中新目标组的血量观测与爆发选择。</summary>
public sealed partial class MachinistCombatRunTests
{
    // 2026-12-20、21 国服 Debug/x64 的八组野火提交前快照。每对数值为距提交毫秒数和当时 HP。
    // 末次快照至提交保持最后读数。仅重建血量和敌人数，假定资源、插槽足以立即开野火。
    [Theory]
    [InlineData(true, 2, 1721, 216358, 720, 216358)]
    [InlineData(true, 2, 1325, 183585, 315, 183585)]
    [InlineData(false, 2, 7685, 321993, 6683, 233611, 5679, 215637, 4676, 215637,
        3670, 120508, 2664, 103152, 1664, 25767, 659, 25767)]
    [InlineData(false, 2, 5575, 321993, 4575, 233477, 3572, 214981, 2570, 214981, 1569, 140540, 562, 140540)]
    [InlineData(true, 2, 3384, 321993, 2382, 312267, 1380, 248353, 374, 248353)]
    [InlineData(true, 1, 1283, 221467, 280, 221467)]
    [InlineData(false, 2, 5822, 321993, 4816, 316132, 3810, 202769, 2803, 202769, 1800, 122731, 799, 93218)]
    [InlineData(false, 2, 2959, 297425, 1954, 233822, 951, 216254)]
    public void WildfireRechecksTheCurrentEnemyAfterABossTransition(bool use, int enemies, params int[] samples)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire);
            var frame = ObserveEnemyGroup(rotation, states, enemies, samples);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (use)
                Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        });
    }

    // 同类不同对象不能共用掉血速度。持续掉血超过一个野火窗口也要复查，停滞或回血则释放。
    [Theory]
    [InlineData(false, 25_000, 100, false)]
    [InlineData(true, 25_000, 100, true)]
    [InlineData(false, 205_000, 100, true)]
    [InlineData(false, 25_000, 2_501, true)]
    public void WildfireDoesNotCarryDamageAcrossEnemiesOrStaleSamples(
        bool switchEnemy, uint hp, int gapMs, bool use)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire);
            var frame = ObserveEnemyGroup(rotation, states, 2,
                [11000, 321993, 9000, 300000, 7000, 255000, 5000, 203000, 3000, 140540, 1000, 25767]);
            var target = frame.Entities.Span[switchEnemy ? 1 : 0] with { CurrentHp = hp };
            var next = SingleTargetFrame(120_000 + gapMs, 1_440, states, 50) with
            {
                CurrentTarget = new CurrentTargetSnapshot(target.ObjectId), Entities = new[] { target }
            };
            rotation.OnUpdate(next, 1);
            Assert.Equal(use, rotation.Resolve(next, ogcdKey, 1).Intent.ActionKey == MachinistActions.Wildfire.Key);
        });
    }

    // 保留可及时消耗的电量，但不能为躲避短怪让下一发锚溢电。
    [Theory]
    [InlineData(RookAutoturret, 196_726, false, false)]
    [InlineData(RookAutoturret, 196_726, true, true)]
    [InlineData(BarrelStabilizer, 25_767, false, false)]
    [InlineData(Reassemble, 25_767, false, false)]
    [InlineData(Reassemble, 196_726, false, true)]
    public void TransientEnemiesDoNotWasteResourcesOrForceBatteryLoss(
        uint ability, uint last, bool anchor, bool use)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id == ability || id == SplitShot || (anchor && id == HotShot)
                    || (ability == Reassemble && id == Drill));
            var frame = ObserveEnemyGroup(rotation, states, 2, [2583, 321993, 1580, 219481, 575, (int)last]);
            Assert.Equal(use, rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey ==
                states.Single(state => state.CanonicalId == ability).ActionKey);
        });
    }

    // 暂缓对短命目标放野火时，仍给下一次爆发留一层整备。整备能及时回层则可给本拍空气锚。
    [Theory]
    [InlineData(0, null, 30_000, false)]
    [InlineData(0, null, 0, true)]
    [InlineData(0, 110_000, 30_000, true)]
    [InlineData(1, null, 30_000, false)]
    [InlineData(15_000, null, 30_000, false)]
    [InlineData(0, 135_000, 30_000, false)]  // 野火已就绪，等 15 秒后开窗。
    [InlineData(0, 135_000, 15_001, false)]
    [InlineData(0, 135_000, 15_000, true)]
    [InlineData(15_000, null, 0, true)]      // 已满两层。
    [InlineData(15_000, 110_000, 30_000, true)] // 仍在当前爆发窗。
    [InlineData(15_000, null, 30_000, true, 144_999)] // 终战前无法完整结算下一次野火。
    public void ShortLivedEnemiesKeepTheLastReassembleForWildfire(
        int cooldownMs, int? windowStartMs, int nextChargeMs, bool spend, int fightEndMs = 0)
    {
        var timeline = new TimelineSchedule(fightEndMs, [], [], [],
            windowStartMs is { } start ? [new TimelineBurstWindow(start, 175_000, TimelineBurstMode.Allowed)] : []);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Reassemble or HotShot or SplitShot or Wildfire or Hypercharge or HeatBlast,
                state => state.CanonicalId switch
                {
                    Reassemble => state with
                    {
                        CurrentCharges = nextChargeMs == 0 ? (byte)2 : (byte)1,
                        MaximumCharges = 2, NextChargeRemainingMs = nextChargeMs,
                    },
                    Wildfire when cooldownMs > 0 => state with
                    {
                        IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = cooldownMs,
                    },
                    _ => state,
                });
            var frame = ObserveEnemyGroup(rotation, states, 2, [2959, 297425, 1954, 233822, 951, 216254]);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (spend)
                Assert.Equal(MachinistActions.Reassemble.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        }, timeline);
    }

    // 暂缓新的野火也不能让免费超荷抢跑。若已交野火，继续消费配对机会。
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(7_500, false, false)]
    [InlineData(7_501, false, true)]
    [InlineData(119_700, true, true)]
    [InlineData(7_501, false, false, false)]
    public void ShortLivedEnemiesKeepTheWildfirePairAndRawCooldownGuard(
        int cdMs, bool pending, bool heat, bool free = true)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire,
                state => state.CanonicalId == Wildfire
                    ? state with { CooldownRemainingMs = cdMs, IsOffCooldown = cdMs == 0, IsUsable = cdMs == 0 }
                    : state);
            var frame = ObserveEnemyGroup(rotation, states, 2, [2959, 297425, 1954, 233822, 951, 216254]);
            var player = frame.Player.ObjectId;
            var next = SingleTargetFrame(120_010, 1_430, states, 50) with
            {
                Entities = frame.Entities,
                Statuses = free ? new[] { new StatusSnapshot(player, Hypercharged, player, 550, 0) } : default,
                ExecutionHistory = pending
                    ? new ExecutionHistory(new[] { Confirmed(1, MachinistActions.Wildfire, DummyId, 119_710) })
                    : default
            };
            rotation.OnUpdate(next, 1);
            var result = rotation.Resolve(next, ogcdKey, 1);
            if (heat)
                Assert.Equal(MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        });
    }

    private static CombatFrame ObserveEnemyGroup(
        IRotationCallbackHost rotation, ActionStateSnapshot[] states, int enemies, int[] samples)
    {
        var boss = EnemyEntity(20, new(0, 0, 3)).Snapshot with
        {
            IsBoss = true, IsDummy = false, CurrentHp = 50_000_000, MaxHp = 92_718_920
        };
        foreach (var now in new[] { 100_000, 102_500 })
            rotation.OnUpdate(SingleTargetFrame(now, 1_440, states, 50) with
            {
                CurrentTarget = new CurrentTargetSnapshot(boss.ObjectId), Entities = new[] { boss }
            }, 1);

        CombatFrame frame = default;
        for (var i = 0; i <= samples.Length; i += 2)
        {
            var nowMs = 120_000 - (i == samples.Length ? 0 : samples[i]);
            var hp = (uint)(i == samples.Length ? samples[^1] : samples[i + 1]);
            var target = boss with { ObjectId = DummyId, DataId = 21, CurrentHp = hp, MaxHp = 321_993 };
            frame = SingleTargetFrame(nowMs, 1_440, states, 50) with
            {
                Entities = enemies == 1 ? new[] { target } : new[] { target, target with { ObjectId = DummyId + 1 } },
                JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Heat = 50, Battery = 100 }
                }
            };
            rotation.OnUpdate(frame, 1);
        }
        return frame;
    }
}
