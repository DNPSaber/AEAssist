using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>实机野火冷却、免费超荷与过热尾发事件顺序的回归。</summary>
public sealed partial class MachinistCombatRunTests
{
    // 相同的累计掉血和最终血量。双首领、长时间不掉血后刚恢复、以及回血都不能当作终战。
    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, false, false, false, null, false)] // 另一首领暂时无法选中。
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, false, 120_000)] // 已知战斗还很长，实测掉血不能覆盖时间轴。
    [InlineData(false, true, false, true, 45_000)]    // 终战时间可直接使用。
    [InlineData(false, false, false, false, null, true, 38_000)] // 预计击杀落在已知转场中，不能当作终战。
    public void BossHeatEstimateNeedsContinuousSingleTargetDamage(
        bool otherBoss, bool pause, bool heal, bool reserve, int? fightRemaining = null,
        bool targetable = true, int? stop = null)
    {
        const int now = 110_000;
        var schedule = fightRemaining.HasValue
            ? new TimelineSchedule(now + fightRemaining.Value, [], [], [], []) : null;
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire,
                state => state.CanonicalId == Wildfire
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 25_300 } : state);
            CombatFrame frame = default;
            for (var tick = 0; tick <= 10; tick++)
            {
                frame = SingleTargetFrame(now - 10_000 + tick * 1_000, 1_800, states, HeatCost);
                var hp = 11_000 - tick * 200;
                if (pause && tick is >= 4 and < 10)
                    hp = 10_400;
                if (heal && tick == 8)
                    hp = 10_000;
                var boss = frame.Entities.Span[0] with
                {
                    IsDummy = false, IsBoss = true, CurrentHp = (uint)hp, MaxHp = 100_000
                };
                frame = frame with
                {
                    WorldHints = new WorldHints
                    {
                        IsAvailable = stop.HasValue, NextDowntimeInMs = stop, NextDowntimeEndInMs = stop + 12_000
                    },
                    Entities = otherBoss
                        ? new[] { boss, boss with { ObjectId = DummyId + 1, CurrentHp = 90_000, IsTargetable = targetable } }
                        : new[] { boss }
                };
                rotation.OnUpdate(frame, 1);
            }
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (reserve)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
                Assert.Equal(MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
        }, schedule);
    }

    // 0005，407.69 秒刚攒到 50 热。只用此刻之前的首领快照，野火约 25.3 秒后转好。
    [Theory]
    [InlineData(50, 11_507_715, true)]
    [InlineData(60, 11_507_715, true)]
    [InlineData(65, 11_507_715, false)] // 七次普通战技足以补齐。
    [InlineData(50, 9_500_000, false)]  // 估算连野火引爆都来不及。
    [InlineData(50, 12_000_000, false)] // 回热时间充裕。
    [InlineData(50, 11_507_715, false, 20_000)] // 枪管能在野火前恢复。
    [InlineData(50, 11_507_715, false, 75_000, true)] // 中途换目标。
    public void LastWildfireReservesOnlyTheHeatThatCannotBeRebuilt(
        byte heat, uint hp, bool reserve, int barrelMs = 75_000, bool switchTarget = false)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire or BarrelStabilizer,
                state => state.CanonicalId is Wildfire or BarrelStabilizer ? state with
                {
                    IsUsable = false, IsOffCooldown = false,
                    CooldownRemainingMs = state.CanonicalId == Wildfire ? 25_300 : barrelMs
                } : state);
            CombatFrame frame = default;
            foreach (var (ms, current) in new (int, uint)[]
            {
                (396_756, 14_082_752), (398_769, 13_541_622), (400_774, 12_958_461),
                (402_787, 12_670_921), (404_797, 12_101_435), (406_805, hp), (407_690, hp)
            })
            {
                frame = SingleTargetFrame(ms, 1_800, states, heat);
                var boss = frame.Entities.Span[0] with
                {
                    IsDummy = false, IsBoss = true, CurrentHp = current, MaxHp = 92_718_920,
                    ObjectId = switchTarget && ms == 407_690 ? DummyId + 1 : DummyId
                };
                frame = frame with { CurrentTarget = new CurrentTargetSnapshot(boss.ObjectId), Entities = new[] { boss } };
                rotation.OnUpdate(frame, 1);
            }
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (reserve)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
                Assert.Equal(MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
        });
    }

    // 第六场 06:29.238，野火还差约 902 ms，免费超荷约剩 1615 ms。
    [Theory]
    [InlineData(902, 55, true, false)]
    [InlineData(null, 100, true, false)]
    [InlineData(0, 100, true, false)]
    [InlineData(1, 100, true, false)]
    [InlineData(7_499, 100, true, false)]
    [InlineData(7_500, 100, true, false)]
    [InlineData(7_501, 100, true, true)]
    [InlineData(902, 55, false, true)]
    public void ExpiringFreeHeatRespectsRawWildfireCooldown(int? cooldownMs, byte heat, bool unlocked, bool expectHeat)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire,
                state => state.CanonicalId == Wildfire
                    ? state with
                    {
                        IsUnlocked = unlocked, IsUsable = false, IsOffCooldown = cooldownMs is null or 0,
                        CooldownRemainingMs = cooldownMs,
                    }
                    : state);
            var player = SimulatedPlayer.Default.ObjectId;
            var frame = SingleTargetFrame(389_238, 2_048, states, heat) with
            {
                Statuses = new[] { new StatusSnapshot(player, Hypercharged, player, 1_615, 0) },
            };
            Assert.True(frame.ExecutionWindow.CanSubmitOgcd);
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (expectHeat)
                Assert.Equal(MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        });
    }

    // 野火占晚插时，免费超荷须撑过下一发战技的锁；连击产热可在这段时间补足 50 热。
    [Theory]
    [InlineData(20, 992, 559, false)]
    [InlineData(40, 992, 559, false)]
    [InlineData(45, 992, 559, true)]
    [InlineData(45, 992, 559, false, true)]
    [InlineData(50, 992, 559, true)]
    [InlineData(55, 992, 559, true)]
    [InlineData(20, 992, 1_591, false)]
    [InlineData(20, 992, 1_592, false)]
    [InlineData(20, 992, 1_593, true)]
    [InlineData(20, 1_600, 599, false)]
    [InlineData(20, 1_600, 600, false)]
    [InlineData(20, 1_600, 601, true)]
    [InlineData(20, 1_600, 608, false, false, 16)]
    [InlineData(20, 1_600, 609, true, false, 16)]
    [InlineData(20, 1_600, 609, false, false, 16, 350)]
    public void WildfireRequiresHeatAtTheNextHyperchargeWeave(byte heat, int gcdMs, int freeMs, bool wildfire,
        bool drillReady = false, int sampleMs = 0, int latencyMs = 80)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire || (drillReady && id == Drill),
                state => state.CanonicalId == Drill
                    ? state with { CurrentCharges = 2, MaximumCharges = 2 }
                    : state);
            var player = SimulatedPlayer.Default.ObjectId;
            var frame = SingleTargetFrame(390_294, gcdMs, states, heat);
            frame = frame with
            {
                Statuses = new[] { new StatusSnapshot(player, Hypercharged, player, freeMs, 0) },
                ExecutionWindow = frame.ExecutionWindow with
                {
                    WeaveLockBudgetMs = 600, EstimatedLatencyMs = latencyMs, SafetyMarginMs = 100,
                },
            };
            Assert.True(frame.ExecutionWindow.CanSubmitOgcd);
            if (sampleMs > 0)
                rotation.OnUpdate(SingleTargetFrame(390_294 - sampleMs, gcdMs + sampleMs, states, heat), 1);
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (wildfire)
                Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        });
    }

    [Fact]
    public void WildfirePairsAfterExpiringFreeHeatWithoutLosingAnyOfTheSixWeaponskills()
    {
        var trace = Run(13_000, enableBurst: true, stepMs: 16, prepare: world =>
        {
            PrepareBurstWeave(world);
            var player = world.Player.ObjectId;
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = 55 },
            });
            world.SetStatuses([new StatusSnapshot(player, Hypercharged, player, 1_615, 0)]);
            world.PutOnRecast(Wildfire, BurstRecastMs - 902);
            world.PutOnRecast(SplitShot, BaseGcdMs - 2_048);
        });
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var heat = trace.First(x => x.Id == Hypercharge);
        Assert.InRange(wildfire.Ms, 902, 2_048 + BaseGcdMs);
        Assert.True(wildfire.Ms < heat.Ms);
        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.Equal(5, hits.Count(x => x.Id == BlazingShot));
    }

    // 16 ms 采样时，跨拍的 900 ms 和两段 600 ms 锁分别对齐成 912、608、608 ms。
    [Theory]
    [InlineData(9_600, false)]
    [InlineData(9_601, true)]
    [InlineData(9_600, false, 16)]
    [InlineData(9_601, false, 16)]
    [InlineData(9_628, false, 16)]
    [InlineData(9_629, true, 16)]
    [InlineData(9_601, true, 101)] // 过长的帧间隔不参与预测。
    [InlineData(8_108, false, 16, 1_600, 2, 1)] // 只清一层，超荷可在同拍第二插出手。
    [InlineData(8_109, true, 16, 1_600, 2, 1)]
    [InlineData(9_708, false, 16, 1_600, 2)]    // 两插均用于清层，超荷等到下一拍第一插。
    [InlineData(9_709, true, 16, 1_600, 2)]
    [InlineData(9_500, false, 16, 1_384, 2, 1)] // 计数还有两插，但采样后同拍已放不下超荷。
    [InlineData(9_501, true, 16, 1_384, 2, 1)]
    [InlineData(11_916, false, 16, 1_100, 1, 2, 800)] // 每拍只够一插，须等 1104 + 2512 + 800 ms。
    [InlineData(11_917, true, 16, 1_100, 1, 2, 800)]
    public void ChargeDrainUsesRawWildfireCooldownAfterBothWeaveLocks(
        int cooldownMs, bool expectDrain, int sampleMs = 0, int gcdMs = 900, int slots = 1,
        byte secondCharges = 2, int lockMs = 600)
    {
        WithChargeDrainFrame(GaugeMax, 0, gcdMs, sampleMs, cooldownMs, (rotation, key, frame) =>
        {
            var result = rotation.Resolve(frame, key, 1);
            if (expectDrain)
                Assert.Contains(result.Intent.ActionKey, new[] { MachinistActions.Gauss.Key, MachinistActions.Ricochet.Key });
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        }, slots, secondCharges, lockMs);
    }

    [Theory]
    [InlineData(20, 607, false)]
    [InlineData(20, 608, false)]
    [InlineData(20, 609, true)]
    [InlineData(50, 608, true)]
    [InlineData(45, 608, false)]
    [InlineData(45, 608, true, 900)] // 跨过一发分裂弹才能补足热量。
    [InlineData(20, 608, false, 900)]
    public void ChargeDrainRequiresHeatAtUnlock(byte heat, int freeMs, bool drain, int gcdMs = 1_600)
    {
        WithChargeDrainFrame(heat, freeMs, gcdMs, 16, 10_000, (rotation, key, frame) =>
        {
            var result = rotation.Resolve(frame, key, 1);
            if (drain)
                Assert.Equal(MachinistActions.Gauss.Key, result.Intent.ActionKey);
            else
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        }, slots: gcdMs == 900 ? 1 : 2);
    }

    [Theory]
    [InlineData(600, true)]
    [InlineData(649, false)]
    public void ChargeDrainRechecksWildfireOnActualUnlock(int unlockMs, bool canHeat)
    {
        WithChargeDrainFrame(GaugeMax, 0, 1_600, 50, 8_120, (rotation, key, frame) =>
        {
            Assert.Equal(MachinistActions.Gauss.Key, rotation.Resolve(frame, key, 1).Intent.ActionKey);
            // 两条路径在清层时完全相同。599 ms 仍锁定，下一帧已落入野火保护区。
            foreach (var elapsed in Enumerable.Range(1, 11).Select(i => i * 50)
                         .Concat(unlockMs == 600 ? new[] { 600 } : new[] { 599, 649 }))
            {
                var states = frame.ActionStates.Span.ToArray().Select(state => state.CanonicalId switch
                {
                    GaussRound => state with { CurrentCharges = 1 },
                    Wildfire => state with { CooldownRemainingMs = 8_120 - elapsed },
                    _ => state,
                }).ToArray();
                var next = SingleTargetFrame(113_200 + elapsed, 1_600 - elapsed, states, GaugeMax);
                next = next with
                {
                    Party = frame.Party,
                    ExecutionHistory = new ExecutionHistory(new[] { Confirmed(1, MachinistActions.Gauss, DummyId, 113_200) }),
                    ExecutionWindow = next.ExecutionWindow with
                    {
                        ConfirmedWeaveCount = 1, RemainingWeaveCapacity = 1, CanSubmitOgcd = elapsed == unlockMs,
                    },
                };
                rotation.OnUpdate(next, 1);
                var result = rotation.Resolve(next, key, 1);
                if (elapsed == unlockMs && canHeat)
                    Assert.Equal(MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
                else
                    Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            }
        });
    }

    private static void WithChargeDrainFrame(byte heat, int freeMs, int gcdMs, int sampleMs, int cooldownMs,
        Action<IRotationCallbackHost, string, CombatFrame> check, int slots = 2, byte secondCharges = 1, int lockMs = 600)
    {
        var timeline = new TimelineSchedule(240_000, [], [], [],
            [new TimelineBurstWindow(140_000, 180_000, TimelineBurstMode.Allowed)]);
        InMachinistRotation((rotation, _, key) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or Wildfire or GaussRound or Ricochet,
                state => state.CanonicalId switch
                {
                    GaussRound or Ricochet => state with
                    {
                        CurrentCharges = state.CanonicalId == Ricochet ? secondCharges : (byte)2,
                        MaximumCharges = 3, NextChargeRemainingMs = 22_000
                    },
                    Wildfire => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = cooldownMs },
                    _ => state,
                });
            var frame = SingleTargetFrame(113_200, gcdMs, states, heat);
            var player = frame.Player.ObjectId;
            frame = frame with
            {
                Party = BuildMachinistBardParty(),
                Statuses = freeMs == 0 ? default : new[] { new StatusSnapshot(player, Hypercharged, player, freeMs, 0) },
                ExecutionWindow = frame.ExecutionWindow with
                {
                    RemainingWeaveCapacity = slots, ConfirmedWeaveCount = 2 - slots,
                    WeaveLockBudgetMs = lockMs, EstimatedLatencyMs = 80, SafetyMarginMs = 100,
                },
            };
            if (sampleMs > 0)
                rotation.OnUpdate(SingleTargetFrame(113_200 - sampleMs, gcdMs + sampleMs, states, heat), 1);
            rotation.OnUpdate(frame, 1);
            check(rotation, key, frame);
        }, timeline);
    }

    // 第六场 00:16.865 第四发确认比过热降到一层晚约 52 ms。以动作尝试区分确认和新提交。
    [Theory]
    [InlineData(52)]
    [InlineData(0)]
    [InlineData(-52)]
    public void LastHeatShotDistinguishesFourthConfirmationFromFifthSubmission(int confirmationOffsetMs)
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var player = SimulatedPlayer.Default.ObjectId;
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is HeatBlast or Drill or SplitShot);
            CombatFrame At(long nowMs, byte stacks, params ExecutionHistoryEntry[] history) =>
                SingleTargetFrame(nowMs, 420, states, 0, gcdDurationMs: BlazingGcdMs) with
                {
                    Statuses = new[] { new StatusSnapshot(player, OverheatedStatus, player, 3_200, stacks) },
                    JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                    {
                        Machinist = new MachinistGauge(0, 0, true, false, 3_200, 0, 0),
                    },
                    ExecutionHistory = new ExecutionHistory(history),
                };
            ExecutionHistoryEntry Submitted(long sequence, long atMs) =>
                new(sequence, new AttemptId(1, sequence), null, MachinistActions.HeatShot.Key,
                    BlazingShot, player, DummyId, null, atMs, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);

            var fourth = Submitted(4, 16_200);
            var confirmed = Confirmed(5, MachinistActions.HeatShot, DummyId, 16_813 + confirmationOffsetMs)
                with { AttemptId = fourth.AttemptId, ActualId = BlazingShot };
            rotation.OnUpdate(At(16_300, 2, fourth), 1);
            if (confirmationOffsetMs < 0)
                rotation.OnUpdate(At(16_761, 2, fourth, confirmed), 1);
            if (confirmationOffsetMs > 0)
                rotation.OnUpdate(At(16_813, 1, fourth), 1);
            rotation.OnUpdate(At(16_813 + Math.Max(0, confirmationOffsetMs), 1, fourth, confirmed), 1);

            var next = At(17_794, 1, fourth, confirmed);
            rotation.OnUpdate(next, 1);
            Assert.Equal(MachinistActions.HeatShot.Key, rotation.Resolve(next, gcdKey, 1).Intent.ActionKey);
            var pending = At(17_840, 1, fourth, confirmed, Submitted(6, 17_794));
            rotation.OnUpdate(pending, 1);
            Assert.NotEqual(MachinistActions.HeatShot.Key, rotation.Resolve(pending, gcdKey, 1).Intent.ActionKey);
        });
    }
}
