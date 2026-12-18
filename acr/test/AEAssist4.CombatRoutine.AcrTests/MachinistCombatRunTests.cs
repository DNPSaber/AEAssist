using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过生产包加载、决策、提交与确认验收机工的单体、AoE循环和等级同步。</summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class MachinistCombatRunTests
{
    private const ulong DummyId = 10;
    private const string PackageFolder = "MachinistAI";
    // 文件夹/程序集名是短名（宿主按它找入口 dll）；rotation 的键仍是 `PackageId::RotationId`，
    // PackageId 声明在包里，与文件夹名无关。
    private const string RotationKey = "AEAssist.ACR.MachinistAI::ai.mch";
    private static readonly uint[] ComboActions = [SplitShot, SlugShot, CleanShot, HeatedSplitShot, HeatedSlugShot, HeatedCleanShot];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUnflaggedCurrentTargetRequiresNativeApprovalForEachAttack(bool accepted)
    {
        var trace = Run(2_300, enableBurst: false, prepare: world =>
        {
            var target = EnemyEntity(DummyId, new(0, 0, 3)).Snapshot with
            {
                DataId = 19902,
                Category = CombatEntityCategory.Friendly,
                IsHostile = false,
                IsDummy = false,
                InCombat = true,
            };
            world.SetEntities([PlayerEntity(), new(target, "Mechanic target")]);
            world.DeclareActionUsableOnTarget(DummyId, AirAnchor, false);
            world.DeclareActionUsableOnTarget(DummyId, HeatedSplitShot, accepted);
            world.DeclareActionUsableOnTarget(DummyId, Checkmate, accepted);
            // 其他实体的原生结果不得用于当前目标。
            world.DeclareActionUsableOnTarget(DummyId + 1, HeatedSplitShot, true);
            world.PutOnRecast(SplitShot, BaseGcdMs);
        });

        if (accepted)
            Assert.Equal(new[] { HeatedSplitShot, Checkmate }, trace.Select(x => x.Id).Distinct());
        else
            Assert.Empty(trace);
    }

    [Theory]
    [InlineData(true, true, false, SpreadShot, 11UL)]
    [InlineData(true, false, false, SplitShot, 10UL)]
    [InlineData(true, true, true, SpreadShot, 11UL)]
    [InlineData(false, true, false, SpreadShot, 11UL)]
    [InlineData(false, false, false, SplitShot, 10UL)]
    public void DutyTargetingFindsTheConePackAndRespectsTheFrameworkAoeSwitch(
        bool targeting, bool aoe, bool keep, uint firstGcd, ulong target)
    {
        var trace = Run(1_000, enableBurst: false, level: 18, enableAoe: aoe, prepare: world =>
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
            world.SetEntities([PlayerEntity(), EnemyEntity(10, new(-6, 0, 0)), EnemyEntity(11, new(0, 0, 8)),
                EnemyEntity(12, new(3, 0, 9)), EnemyEntity(13, new(-3, 0, 9))]);
            world.PutOnRecast(SplitShot, BaseGcdMs);
            world.PutOnRecast(HotShot, 0);
        }, targeting: settings => { settings.Enabled = targeting; settings.KeepCurrentTarget = keep; },
        inspect: world =>
        {
            var snapshot = App.Resolve<ICombatRoutineService>().Snapshot;
            Assert.Equal(10UL, world.CurrentTargetObjectId);
            Assert.Equal(10UL, snapshot.LastFrame.CurrentTarget.ObjectId);
            Assert.Equal(target, Assert.Single(snapshot.Attempts, x => x.ActualId == firstGcd).TargetObjectId);
        });
        Assert.Equal(firstGcd, trace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);
    }

    [Fact]
    public void DutyTargetingCentersFullMetalOnTheMiddleOfThePack()
    {
        ulong? actualTarget = null;
        var trace = Run(1_000, enableBurst: false, prepare: world =>
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
            world.SetEntities([PlayerEntity(), EnemyEntity(10, new(0, 0, 3)), EnemyEntity(11, new(8, 0, 10)),
                EnemyEntity(12, new(12, 0, 10)), EnemyEntity(13, new(16, 0, 10))]);
            var player = world.Player.ObjectId;
            world.SetStatuses([new StatusSnapshot(player, FullMetalMachinist, player, 20_000, 1)]);
            world.PutOnRecast(SplitShot, BaseGcdMs);
            foreach (var action in new[] { AirAnchor, Drill, ChainSaw }) world.PutOnRecast(action, 0);
        }, targeting: settings => settings.Enabled = true, inspect: world =>
        {
            Assert.Equal(10UL, world.CurrentTargetObjectId);
            actualTarget = Assert.Single(App.Resolve<ICombatRoutineService>().Snapshot.Attempts,
                x => x.ActualId == FullMetalField).TargetObjectId;
        });
        Assert.Equal(FullMetalField, trace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);
        Assert.Equal(12UL, actualTarget);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DutyTargetingOutlinesTheSeparateAoeTargetAndOnlyResortsTheHardTargetWhenEnabled(bool autoSelect)
    {
        var outline = new RecordingTargetOutline();
        var trace = Run(4_600, enableBurst: false, level: 18, prepare: world =>
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
            var initialTarget = EnemyEntity(10, new(-6, 0, 0));
            var nearest = EnemyEntity(14, new(-4, 0, 0));
            world.SetEntities([PlayerEntity(), initialTarget with { Snapshot = initialTarget.Snapshot with { CurrentHp = 20_000, MaxHp = 20_000 } },
                EnemyEntity(11, new(0, 0, 8)), EnemyEntity(12, new(3, 0, 9)), EnemyEntity(13, new(-3, 0, 9)),
                nearest with { Snapshot = nearest.Snapshot with { CurrentHp = 10_000, MaxHp = 10_000 } }]);
            world.PutOnRecast(HotShot, 0);
        }, targeting: settings =>
        {
            settings.Enabled = autoSelect;
            settings.Priority = TargetSelectorPriority.HighestMaxHp;
        }, outline: outline, onFrame: (world, elapsed) =>
        {
            if (elapsed == 800)
                App.Resolve<Configuration>().TargetSelector.Priority = TargetSelectorPriority.Nearest;
            if (!autoSelect || elapsed <= 800 || elapsed >= 1_000)
                Assert.Equal(autoSelect && elapsed >= 1_000 ? 14UL : 10UL, world.CurrentTargetObjectId);

            // 描边生命周期自预入队提交时刻（ObserveSubmitted）起维持 2500ms，而非排队释放时刻（onAction）。
            var spreadAttempts = App.Resolve<ICombatRoutineService>().Snapshot.Attempts
                .Where(x => x.ActualId == SpreadShot);
            long? submittedAt = spreadAttempts.Any() ? spreadAttempts.Max(x => x.SubmittedAtMs) : null;
            var expected = submittedAt is { } at && world.MonotonicTimeMs < at + 2_500 ? 11UL : (ulong?)null;
            Assert.Equal(expected, outline.TargetId);
        }, onAction: (world, action) =>
        {
            if (action == SpreadShot)
            {
                Assert.Equal(11UL, outline.TargetId);
            }
            else if (action == GaussRound)
            {
                var snapshot = App.Resolve<ICombatRoutineService>().Snapshot;
                Assert.Equal(world.CurrentTargetObjectId, snapshot.Attempts.Last(x => x.ActualId == GaussRound).TargetObjectId);
            }
        });
        Assert.Equal(SpreadShot, trace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);
        Assert.Null(outline.TargetId);
    }

    [Fact]
    public void DutyTargetingAimsChainSawAlongTheLinePack()
    {
        ulong? actualTarget = null;
        var trace = Run(1_000, enableBurst: false, prepare: world =>
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
            world.SetEntities([PlayerEntity(), EnemyEntity(10, new(-6, 0, 0)), EnemyEntity(11, new(0, 0, 8)),
                EnemyEntity(12, new(0.5f, 0, 12)), EnemyEntity(13, new(-0.5f, 0, 16))]);
            world.PutOnRecast(SplitShot, BaseGcdMs);
            world.PutOnRecast(AirAnchor, 0);
            world.PutOnRecast(Drill, 0);
        }, targeting: settings => settings.Enabled = true, inspect: world =>
        {
            Assert.Equal(10UL, world.CurrentTargetObjectId);
            actualTarget = Assert.Single(App.Resolve<ICombatRoutineService>().Snapshot.Attempts,
                x => x.ActualId == ChainSaw).TargetObjectId;
        });
        Assert.Equal(ChainSaw, trace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);
        Assert.Equal(11UL, actualTarget);
    }

    [Fact]
    public void CountdownPreparesOneReassembleAndOpensAtZeroWithTheSecondInBurst()
    {
        const int countdownMs = 15_000;
        var trace = Run(45_000, enableBurst: true, prepare: world => PrepareCountdown(world, countdownMs),
            onFrame: (world, elapsed) =>
            {
                if (elapsed == countdownMs)
                    world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
            });

        var prep = Assert.Single(trace, x => x.Ms < countdownMs);
        Assert.Equal(Reassemble, prep.Id);
        Assert.InRange(countdownMs - prep.Ms, 4_000, 4_500);
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.InRange(gcds[0].Ms, countdownMs, countdownMs + 100);
        Assert.True(prep.Ms + ReassembleDurationMs > gcds[0].Ms);
        Assert.Equal(new[] { AirAnchor, Drill, ChainSaw, Excavator, FullMetalField }, gcds.Take(5).Select(x => x.Id));
        var secondReassemble = trace.First(x => x.Id == Reassemble && x.Ms >= countdownMs);
        Assert.InRange(secondReassemble.Ms, countdownMs + 5_000, trace.First(x => x.Id == Excavator).Ms - 1);
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.Equal(6, gcds.Count(x => x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
    }

    [Fact]
    public void CountdownAndCombatStartLeaveDisabledSchedulingOff()
    {
        var trace = Run(10_000, enableBurst: true, schedulerEnabled: false,
            prepare: world => PrepareCountdown(world, 5_000),
            onFrame: (world, elapsed) =>
            {
                if (elapsed == 5_000)
                    world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
            },
            inspect: _ => Assert.False(App.Resolve<ICombatRoutineService>().IsEnabled));

        Assert.Empty(trace);
    }

    [Theory]
    [InlineData((byte)1, SplitShot, false)]
    [InlineData((byte)9, HotShot, false)]
    [InlineData((byte)10, HotShot, true)]
    [InlineData((byte)26, HotShot, true)]
    [InlineData((byte)58, Drill, true)]
    [InlineData((byte)76, AirAnchor, true)]
    [InlineData((byte)84, AirAnchor, true)]
    [InlineData((byte)100, AirAnchor, true)]
    public void CountdownUsesEffectiveLevelForPreparationAndTheFirstWeapon(byte level, uint firstWeapon, bool prepareReassemble)
    {
        const int countdownMs = 15_000;
        var trace = Run(20_000, enableBurst: true, level, hasGauge: level >= HyperchargeLevel,
            prepare: world => PrepareCountdown(world, countdownMs), onFrame: (world, elapsed) =>
            {
                if (elapsed == countdownMs)
                    world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
            });

        Assert.Equal(prepareReassemble, trace.Any(x => x.Ms < countdownMs && x.Id == Reassemble));
        Assert.DoesNotContain(trace, x => x.Ms < countdownMs && x.Id != Reassemble);
        Assert.Equal(firstWeapon, trace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);
    }

    [Fact]
    public void CancellingTheCountdownAfterPreparationDoesNotPull()
    {
        var trace = Run(22_000, enableBurst: true, prepare: world => PrepareCountdown(world, 15_000),
            onFrame: (world, elapsed) =>
            {
                if (elapsed == 12_000)
                    world.SetEncounter(world.Encounter with { CountdownRemainingMs = null });
            });
        Assert.Equal(Reassemble, Assert.Single(trace).Id);
    }

    [Fact]
    public void RestartingACancelledCountdownCanPrepareAndPullAgain()
    {
        var trace = Run(33_000, enableBurst: true, prepare: world => PrepareCountdown(world, 15_000),
            onFrame: (world, elapsed) =>
            {
                if (elapsed == 12_000)
                    world.SetEncounter(world.Encounter with { CountdownRemainingMs = null });
                if (elapsed == 13_000)
                    world.SetEncounter(world.Encounter with { CountdownRemainingMs = 15_000 });
                if (elapsed == 28_000)
                    world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
            });
        Assert.Equal(2, trace.Count(x => x.Id == Reassemble && x.Ms < 28_000));
        Assert.InRange(trace.First(x => x.Kind == SimulatedActionKind.Gcd).Ms, 28_000, 28_100);
    }

    [Theory]
    [InlineData(true, 500)]
    [InlineData(false, 15_000)]
    public void CountdownSkipsPreparationWhenBurstIsOffOrThereIsNoAnimationLockBudget(bool burst, int countdownMs)
    {
        var trace = Run(countdownMs + 5_000, burst, prepare: world => PrepareCountdown(world, countdownMs),
            onFrame: (world, elapsed) =>
            {
                if (elapsed == countdownMs)
                    world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
            });
        Assert.DoesNotContain(trace, x => x.Ms < countdownMs);
        Assert.InRange(trace.First(x => x.Kind == SimulatedActionKind.Gcd).Ms, countdownMs, countdownMs + 100);
    }

    [Fact]
    public void AnEarlyEngagedTargetHandsTheCountdownBackToTheNormalRotation()
    {
        var trace = Run(20_000, enableBurst: true, prepare: world => PrepareCountdown(world, 15_000),
            onFrame: (world, elapsed) =>
            {
                if (elapsed != 10_000)
                    return;
                Assert.True(world.TryGetEntity(DummyId, out var target));
                world.SetEntities([PlayerEntity(), target with { Snapshot = target.Snapshot with { InCombat = true } }]);
            });
        Assert.InRange(trace.First(x => x.Kind == SimulatedActionKind.Gcd).Ms, 10_000, 10_200);
        Assert.DoesNotContain(trace, x => x.Ms < 10_000);
    }

    [Fact]
    public void CountdownWithUnavailableReassembleStillPullsAtZero()
    {
        var trace = Run(20_000, enableBurst: true, prepare: world =>
        {
            PrepareCountdown(world, 15_000);
            world.PutOnRecast(Reassemble, 0);
        }, onFrame: (world, elapsed) =>
        {
            if (elapsed == 15_000)
                world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
        });
        Assert.DoesNotContain(trace, x => x.Ms < 15_000);
        Assert.InRange(trace.First(x => x.Kind == SimulatedActionKind.Gcd).Ms, 15_000, 15_100);
    }

    [Fact]
    public void LosingTheCountdownTargetDoesNotKeepAStaleOpenerAfterCombatResumes()
    {
        var trace = Run(26_000, enableBurst: true, prepare: world => PrepareCountdown(world, 15_000),
            onFrame: (world, elapsed) =>
            {
                if (elapsed == 12_000)
                {
                    world.SetCurrentTarget(null);
                    world.SetEntities([PlayerEntity()]);
                }
                if (elapsed == 20_000)
                {
                    world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 3))]);
                    world.SetCurrentTarget(DummyId);
                    world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
                }
            });
        Assert.Equal(Reassemble, Assert.Single(trace, x => x.Ms < 20_000).Id);
        Assert.InRange(trace.First(x => x.Kind == SimulatedActionKind.Gcd).Ms, 20_000, 20_200);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    [InlineData(false, null, false)]
    [InlineData(null, null, true)]
    [InlineData(true, false, true)]
    public void StartsTheComboWheneverTheFrameworkAdmitsTheFrame(
        bool? playerInCombat, bool? targetInCombat, bool shouldAttack)
    {
        var trace = Run(8_000, enableBurst: false, level: CleanShotLevel, prepare: world =>
        {
            world.SetEncounter(world.Encounter with { InCombat = playerInCombat, CombatElapsedMs = null });
            world.PutOnRecast(HotShot, 0);
            Assert.True(world.TryGetEntity(DummyId, out var target));
            world.SetEntities([PlayerEntity(), target with { Snapshot = target.Snapshot with { InCombat = targetInCombat } }]);
        }, inspect: world => Assert.Equal(playerInCombat, world.ReadPlayer()!.Value.InCombat));

        if (shouldAttack)
            Assert.Equal(new[] { SplitShot, SlugShot, CleanShot },
                trace.Where(x => x.Kind == SimulatedActionKind.Gcd).Take(3).Select(x => x.Id));
        else
            Assert.Empty(trace);
    }

    [Fact]
    public void FollowsTheFrameworkPullWindowAndKeepsTheConfirmedComboBeforeCombatFlagsArrive()
    {
        var trace = Run(8_000, enableBurst: false, level: CleanShotLevel, prepare: world =>
        {
            world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 250 });
            world.PutOnRecast(HotShot, 0);
            world.PutOnRecast(SplitShot, BaseGcdMs);
            Assert.True(world.TryGetEntity(DummyId, out var target));
            world.SetEntities([PlayerEntity(), target with { Snapshot = target.Snapshot with { InCombat = false } }]);
        }, onFrame: (world, elapsed) =>
        {
            if (elapsed == 200)
                world.SetEncounter(world.Encounter with { CountdownRemainingMs = null });
        }, inspect: world => Assert.False(world.ReadPlayer()!.Value.InCombat));

        // 玩家与目标均未进战，开怪窗口内仍能接上连击；窗口到期后由框架停手。
        Assert.Equal(new[] { SplitShot, SlugShot },
            trace.Where(x => x.Kind == SimulatedActionKind.Gcd).Select(x => x.Id));
        Assert.All(trace, action => Assert.InRange(action.Ms, 0, 3_200));
    }

    [Theory]
    [InlineData(8, 300u, 30, true, false, true)]
    [InlineData(8, 301u, 30, true, false, false)]
    [InlineData(100, 550u, 55, true, false, true)]
    [InlineData(100, 100u, 0, true, false, false)]
    [InlineData(7, 100u, 30, true, false, false)]
    [InlineData(100, 100u, 30, false, false, false)]
    [InlineData(100, 100u, 30, true, true, false)]
    [InlineData(100, 0u, 30, true, false, false)]
    public void UsesSecondWindOnSelfAtTheConfiguredHpThreshold(
        byte level, uint currentHp, int threshold, bool inCombat, bool onCooldown, bool usesSecondWind)
    {
        var trace = Run(1_800, enableBurst: false, level: level, secondWindHp: threshold, prepare: world =>
        {
            world.SetPlayer(world.Player with { CurrentHp = currentHp, MaxHp = 1_000, IsDead = currentHp == 0 });
            world.SetEncounter(world.Encounter with { InCombat = inCombat });
            world.SetCurrentTarget(null);
            world.PutOnRecast(SplitShot, 0);
            if (onCooldown)
                world.PutOnRecast(SecondWind, 0);
        }, inspect: world =>
        {
            if (!usesSecondWind)
                return;

            var attempts = App.Resolve<ICombatRoutineService>().Snapshot.Attempts;
            Assert.Equal(world.Player.ObjectId, Assert.Single(attempts, x => x.ActualId == SecondWind).TargetObjectId);
        });

        if (usesSecondWind)
            Assert.Equal(SecondWind, Assert.Single(trace).Id);
        else
            Assert.Empty(trace);
    }

    [Fact]
    public void RunsTheSingleTargetLoopThroughTheProductionScheduler()
    {
        var free = Run(120_000, enableBurst: true);
        var repeated = Run(120_000, enableBurst: true);
        Assert.Equal(free, repeated);

        var gcds = free.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.True(gcds.Length >= 48, $"GCDs: {gcds.Length}. Trace: {string.Join(", ", free.Select(x => $"{x.Id}@{x.Ms}"))}");
        Assert.Equal(new[] { HeatedSplitShot, HeatedSlugShot, HeatedCleanShot },
            gcds.Where(x => x.Id is HeatedSplitShot or HeatedSlugShot or HeatedCleanShot).Take(3).Select(x => x.Id));
        foreach (var required in new[] { Drill, AirAnchor, ChainSaw, Excavator, FullMetalField, BlazingShot,
                     BarrelStabilizer, Hypercharge, Wildfire, AutomatonQueen, Reassemble, DoubleCheck, Checkmate })
            Assert.True(free.Any(x => x.Id == required), $"Missing action {required}.");

        var wildfire = free.First(x => x.Id == Wildfire);
        Assert.Equal(6, gcds.Count(x => x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));

        var firstHeat = Array.FindIndex(free, x => x.Id == Hypercharge);
        var fiveGcds = free.Skip(firstHeat + 1).Where(x => x.Kind == SimulatedActionKind.Gcd).Take(5).ToArray();
        Assert.Equal(Enumerable.Repeat(BlazingShot, 5), fiveGcds.Select(x => x.Id));
        for (var i = 1; i < fiveGcds.Length; i++)
            Assert.InRange(fiveGcds[i].Ms - fiveGcds[i - 1].Ms, BlazingGcdMs, BlazingGcdMs + 100);

        var held = Run(120_000, enableBurst: false);
        Assert.DoesNotContain(held, x => x.Id is Wildfire or BarrelStabilizer or Reassemble);
        Assert.Contains(held, x => x.Id == Drill);
        Assert.Contains(held, x => x.Id == DoubleCheck);
        Assert.Contains(held, x => x.Id == Hypercharge);
        Assert.Contains(held, x => x.Id == AutomatonQueen);
    }

    [Fact]
    public void BurstDisabledDoesNotLetAnActiveWildfireBypassChargeDrainBeforeHypercharge()
    {
        var trace = Run(20_000, enableBurst: false, prepare: world =>
        {
            // 关闭爆发后野火仍可能挂在目标上（刚打出的野火或时间轴暂缓爆发）。
            // 此时野火分支不得越过「先清伤害能力技」的普通热量前置，直接抢超荷。
            var player = SimulatedPlayer.Default.ObjectId;
            world.SetStatuses([new StatusSnapshot(DummyId, WildfireStatus, player, WildfireDurationMs, 0)]);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            foreach (var action in new[] { Drill, AirAnchor, ChainSaw, Reassemble, BarrelStabilizer })
            {
                if (world.IsDeclared(action, out _))
                    world.PutOnRecast(action, 0);
            }
        });

        var beforeHeat = trace.TakeWhile(x => x.Id != Hypercharge).ToArray();
        Assert.True(beforeHeat.Count(x => x.Id == DoubleCheck) >= 2,
            $"Expected both DoubleCheck charges before Hypercharge. Trace: {string.Join(", ", trace.Select(x => $"{x.Id}@{x.Ms}"))}");
        Assert.True(beforeHeat.Count(x => x.Id == Checkmate) >= 2,
            $"Expected both Checkmate charges before Hypercharge. Trace: {string.Join(", ", trace.Select(x => $"{x.Id}@{x.Ms}"))}");
        Assert.Contains(trace, x => x.Id == Hypercharge);
    }

    [Theory]
    [InlineData(28_000, 0, AirAnchor, ChainSaw)]
    [InlineData(2_000, 0, FullMetalField, AirAnchor)]
    [InlineData(28_000, 2_000, FullMetalField, AirAnchor)]
    public void FitsAirAnchorAndFullMetalIntoTheBurstWithoutLosingWildfireHits(
        long fullMetalRemainingMs, long airAnchorRemainingMs, uint firstGcd, uint secondGcd)
    {
        var trace = Run(24_000, enableBurst: true, prepare: world =>
        {
            // 复现两分钟爆发中的抉择：刚插枪管加热，野火与回转飞锯即将转好。
            var playerId = SimulatedPlayer.Default.ObjectId;
            world.SetStatuses([
                new StatusSnapshot(playerId, FullMetalMachinist, playerId, fullMetalRemainingMs, 0),
                new StatusSnapshot(playerId, Hypercharged, playerId, ReadyDurationMs, 0),
            ]);
            world.PutOnRecast(BarrelStabilizer, 2_000);
            world.PutOnRecast(Drill, DrillRecastMs - 5_000);
            world.PutOnRecast(Reassemble, 0);
            world.PutOnRecast(AirAnchor, AirAnchorRecastMs - airAnchorRemainingMs);
            world.PutOnRecast(ChainSaw, ChainSawRecastMs - 2_400);
            world.PutOnRecast(Wildfire, BurstRecastMs - 5_100);
            world.PutOnRecast(SplitShot, BaseGcdMs - 150);
        });

        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(new[] { firstGcd, secondGcd }, gcds.Take(2).Select(x => x.Id));
        Assert.InRange(gcds[0].Ms, 150, 250);
        Assert.InRange(gcds[1].Ms - gcds[0].Ms, BaseGcdMs, BaseGcdMs + 100);
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var toolsFinishedMs = Math.Max(gcds.First(x => x.Id == FullMetalField).Ms, gcds.First(x => x.Id == Excavator).Ms);
        Assert.InRange(wildfire.Ms, 5_100, Math.Max(5_100, toolsFinishedMs) + BaseGcdMs);
        Assert.True(wildfire.Ms + WildfireDurationMs < 24_000);
        Assert.Equal(6, gcds.Count(x => x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
    }

    [Theory]
    [InlineData(50, 17_000, true, true)]
    [InlineData(100, 2_300, true, true)]
    [InlineData(100, 17_000, true, false)]
    [InlineData(50, 27_000, true, false)]
    [InlineData(50, 17_000, false, false)]
    public void ReservesHeatForAnImminentWildfireUnlessThereIsEnoughToSpend(
        byte heat, long wildfireCooldownMs, bool enableBurst, bool reserve)
    {
        var trace = Run(29_000, enableBurst, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = heat }
            });
            foreach (var action in new[] { Drill, AirAnchor, ChainSaw, Reassemble, BarrelStabilizer })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(GaussRound, ChargeShotRecastMs);
            world.PutOnRecast(Ricochet, ChargeShotRecastMs);
            world.PutOnRecast(Wildfire, BurstRecastMs - wildfireCooldownMs);
        });

        var firstHeat = trace.First(x => x.Id == Hypercharge);
        if (!reserve)
        {
            Assert.InRange(firstHeat.Ms, 0, BaseGcdMs);
            return;
        }

        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.InRange(wildfire.Ms, wildfireCooldownMs, wildfireCooldownMs + BaseGcdMs);
        Assert.InRange(firstHeat.Ms - wildfire.Ms, 1, 1_000);
        Assert.Equal(6, trace.Count(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
    }

    [Theory]
    [InlineData(20, 2_300, 20_000, true)]
    [InlineData(50, 7_000, 20_000, true)]
    [InlineData(20, 12_000, 20_000, true)]
    [InlineData(20, 7_000, 4_000, false)]
    [InlineData(50, 12_000, 20_000, false)]
    public void ReservesFreeHyperchargeWhenSpendingItWouldDelayWildfire(
        byte heat, long wildfireCooldownMs, long freeHeatRemainingMs, bool reserve)
    {
        var trace = Run(25_000, enableBurst: true, prepare: world =>
        {
            var player = SimulatedPlayer.Default.ObjectId;
            world.SetStatuses([new StatusSnapshot(player, Hypercharged, player, freeHeatRemainingMs, 0)]);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = heat }
            });
            foreach (var action in new[] { Drill, AirAnchor, ChainSaw, Reassemble, BarrelStabilizer })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(GaussRound, ChargeShotRecastMs);
            world.PutOnRecast(Ricochet, ChargeShotRecastMs);
            world.PutOnRecast(Wildfire, BurstRecastMs - wildfireCooldownMs);
        });

        var firstHeat = trace.First(x => x.Id == Hypercharge);
        if (!reserve)
        {
            Assert.InRange(firstHeat.Ms, 0, BaseGcdMs);
            return;
        }

        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.InRange(wildfire.Ms, wildfireCooldownMs, wildfireCooldownMs + BaseGcdMs);
        Assert.InRange(firstHeat.Ms - wildfire.Ms, 1, 1_000);
        Assert.Equal(6, trace.Count(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, null, false)]
    public void RestrictsWildfireAndItsResourcePoolingToTheCurrentBoss(
        bool bossOnly, bool? currentTargetIsBoss, bool usesWildfire)
    {
        const long wildfireCooldownMs = 17_000;
        var trace = Run(24_000, enableBurst: true, wildfireBossOnly: bossOnly, prepare: world =>
        {
            var current = EnemyEntity(DummyId, new(0, 0, 3));
            var otherBoss = EnemyEntity(DummyId + 1, new(0, 0, 5));
            world.SetEntities([PlayerEntity(),
                current with { Snapshot = current.Snapshot with { IsBoss = currentTargetIsBoss, IsDummy = false } },
                otherBoss with { Snapshot = otherBoss.Snapshot with { IsBoss = true, IsDummy = false } }]);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            foreach (var action in new[] { Drill, AirAnchor, ChainSaw, Reassemble, BarrelStabilizer })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(GaussRound, ChargeShotRecastMs);
            world.PutOnRecast(Ricochet, ChargeShotRecastMs);
            world.PutOnRecast(Wildfire, BurstRecastMs - wildfireCooldownMs);
        }, inspect: _ =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.DoesNotContain("wildfire-boss-only", ui.Panes.SelectMany(pane => pane.ItemKeys));
        });

        var firstHeat = trace.First(x => x.Id == Hypercharge);
        if (usesWildfire)
        {
            var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
            Assert.InRange(wildfire.Ms, wildfireCooldownMs, wildfireCooldownMs + BaseGcdMs);
            Assert.InRange(firstHeat.Ms - wildfire.Ms, 1, 1_000);
            return;
        }

        Assert.DoesNotContain(trace, x => x.Id == Wildfire);
        Assert.InRange(firstHeat.Ms, 0, BaseGcdMs);
        Assert.Contains(trace, x => x.Id == DoubleCheck && x.Ms < wildfireCooldownMs);
        Assert.Contains(trace, x => x.Id == Checkmate && x.Ms < wildfireCooldownMs);
    }

    [Theory]
    [InlineData(Drill, 50)]
    [InlineData(AirAnchor, 50)]
    [InlineData(ChainSaw, 50)]
    [InlineData(AirAnchor, 100)]
    public void FinishesAnImminentToolBeforeStartingAnUnpairedHypercharge(uint tool, byte heat)
    {
        var trace = Run(22_000, enableBurst: false, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = heat }
            });
            foreach (var action in new[] { Drill, AirAnchor, ChainSaw })
            {
                if (world.IsDeclared(action, out _))
                    world.PutOnRecast(action, 0);
            }
            var recast = tool == Drill ? DrillRecastMs : tool == AirAnchor ? AirAnchorRecastMs : ChainSawRecastMs;
            world.PutOnRecast(tool, recast - 5_000);
        });

        var firstTool = trace.First(x => x.Id == tool);
        Assert.InRange(firstTool.Ms, 5_000, 5_100);
        Assert.True(trace.First(x => x.Id == Hypercharge).Ms > firstTool.Ms);
    }

    [Theory]
    [InlineData(MaxLevel, 1, AirAnchor, AirAnchorRecastMs, BlazingShot)]
    [InlineData(MaxLevel, 6, AirAnchor, AirAnchorRecastMs, AutoCrossbow)]
    [InlineData(80, 1, Drill, DrillRecastMs, BlazingShot)]
    [InlineData(MaxLevel, 1, Drill, DrillRecastMs, BlazingShot)]
    [InlineData(MaxLevel, 1, ChainSaw, ChainSawRecastMs, BlazingShot)]
    [InlineData(MaxLevel, 6, ChainSaw, ChainSawRecastMs, AutoCrossbow)]
    public void KeepsToolsAheadOfHyperchargeWhenOverheatWeaponsReportInsufficientResources(
        byte level, int targets, uint tool, long toolRecast, uint heatWeapon)
    {
        var trace = Run(24_000, enableBurst: false, level, prepare: world =>
        {
            world.SetPlayer(world.Player with { CurrentMp = 0 });
            world.SetEntities(Pack(targets));
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            foreach (var action in new[] { Drill, AirAnchor, ChainSaw })
            {
                if (world.IsDeclared(action, out _))
                    world.PutOnRecast(action, 0);
            }
            world.PutOnRecast(tool, toolRecast - 5_000);

            // 用模拟器的 MP 门槛复现真机读数：开超荷后，两种过热战技才报告资源充足。
            var specs = MachinistActionSpecs.ForLevel(level);
            foreach (var spec in specs.Where(x => x.ActionId is BlazingShot or AutoCrossbow))
                world.Declare(spec with { ResourceCost = 2_000 });
            world.Declare(specs.Single(x => x.ActionId == Hypercharge) with { RestoreMpPercent = 100 });
        });

        var firstTool = trace.First(x => x.Id == tool);
        Assert.InRange(firstTool.Ms, 5_000, 5_100);
        var hypercharge = trace.First(x => x.Id == Hypercharge);
        Assert.True(hypercharge.Ms > firstTool.Ms);
        if (tool == ChainSaw)
            Assert.InRange(trace.First(x => x.Id == Excavator).Ms, firstTool.Ms + 1, hypercharge.Ms - 1);
        Assert.Equal(Enumerable.Repeat(heatWeapon, OverheatStacks),
            trace.Where(x => x.Ms > hypercharge.Ms && x.Kind == SimulatedActionKind.Gcd)
                .Take(OverheatStacks).Select(x => x.Id));
    }

    [Fact]
    public void UsesADrillThatReturnsDuringTheLastOverheatGcdAsTheSixthWildfireHitAtLevel80()
    {
        var trace = Run(20_000, enableBurst: true, level: 80, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            foreach (var action in new[] { AirAnchor, BarrelStabilizer, Reassemble, SplitShot })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(Drill, DrillRecastMs - 8_700);
        });

        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs).Select(x => x.Id);
        Assert.Equal(Enumerable.Repeat(BlazingShot, OverheatStacks).Append(Drill), hits);
    }

    [Fact]
    public void ReducesBothAbilityChargesBeforeAnUnpairedHypercharge()
    {
        var trace = Run(20_000, enableBurst: false, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            foreach (var action in new[] { Drill, AirAnchor, ChainSaw })
            {
                if (world.IsDeclared(action, out _))
                    world.PutOnRecast(action, 0);
            }
        });

        var beforeHeat = trace.TakeWhile(x => x.Id != Hypercharge).ToArray();
        Assert.True(beforeHeat.Count(x => x.Id == DoubleCheck) >= 2);
        Assert.True(beforeHeat.Count(x => x.Id == Checkmate) >= 2);
        Assert.Contains(trace, x => x.Id == Hypercharge);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void PoolsOneAbilityChargeForWildfireAndSpendsTheExcess(int initialCharges)
    {
        var trace = Run(30_000, enableBurst: true, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            foreach (var action in new[] { Drill, AirAnchor, ChainSaw, Reassemble, BarrelStabilizer })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(GaussRound, initialCharges * ChargeShotRecastMs);
            world.PutOnRecast(Ricochet, initialCharges * ChargeShotRecastMs);
            world.PutOnRecast(Wildfire, BurstRecastMs - 17_000);
        });

        var beforeWildfire = trace.TakeWhile(x => x.Id != Wildfire).ToArray();
        Assert.Equal(initialCharges - 1, beforeWildfire.Count(x => x.Id == DoubleCheck));
        Assert.Equal(initialCharges - 1, beforeWildfire.Count(x => x.Id == Checkmate));
        Assert.Contains(trace, x => x.Id == Wildfire);
        Assert.Contains(trace, x => x.Id == BlazingShot);
    }

    [Fact]
    public void HoldsTheLastReassembleForBurstWhenItsNextChargeCannotOvercap()
    {
        var trace = Run(35_000, enableBurst: true, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            foreach (var action in new[] { Drill, ChainSaw, BarrelStabilizer })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(Reassemble, ReassembleRecastMs);
            world.PutOnRecast(Wildfire, BurstRecastMs - 17_000);
        });

        Assert.True(trace.First(x => x.Id == Reassemble).Ms > trace.First(x => x.Id == Wildfire).Ms);
    }

    [Fact]
    public void UsesBarrelStabilizerDuringAnExistingOverheatWithoutInterruptingTheFiveShots()
    {
        var trace = Run(20_000, enableBurst: true, prepare: world =>
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { IsOverheated = true, OverheatRemainingMs = OverheatDurationMs }
            }));

        var firstFive = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).Take(5).ToArray();
        Assert.Equal(Enumerable.Repeat(BlazingShot, OverheatStacks), firstFive.Select(x => x.Id));
        Assert.InRange(trace.First(x => x.Id == BarrelStabilizer).Ms, 0, BaseGcdMs);
    }

    [Fact]
    public void OpensWithAirAnchorAndFinishesTheBatteryToolsBeforeFullMetal()
    {
        var trace = Run(27_000, enableBurst: true);
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(new[] { AirAnchor, Drill, ChainSaw, Excavator, FullMetalField }, gcds.Take(5).Select(x => x.Id));

        var queen = trace.First(x => x.Id == AutomatonQueen);
        var excavator = trace.First(x => x.Id == Excavator);
        Assert.InRange(queen.Ms - excavator.Ms, 1, 1_500);
        Assert.True(queen.Ms < trace.First(x => x.Id == Wildfire).Ms);
        var wildfire = trace.First(x => x.Id == Wildfire);
        Assert.Equal(6, gcds.Count(x => x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
    }

    [Theory]
    [InlineData(80, false)]
    [InlineData(90, true)]
    public void SummonsBeforeTheNextBatteryToolOnlyWhenItWouldOvercap(byte battery, bool beforeAnchor)
    {
        var trace = Run(8_000, enableBurst: false, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Battery = battery }
            });
            foreach (var action in new[] { Drill, ChainSaw })
                world.PutOnRecast(action, 0);
        });

        var queen = trace.First(x => x.Id == AutomatonQueen);
        var anchor = trace.First(x => x.Id == AirAnchor);
        Assert.Equal(beforeAnchor, queen.Ms < anchor.Ms);
    }

    [Theory]
    [InlineData(MaxLevel, false, 70, "70", AirAnchor, AutomatonQueen, true)]
    [InlineData(MaxLevel, false, 70, "80", AirAnchor, AutomatonQueen, false)]
    [InlineData(MaxLevel, false, 90, "100", AirAnchor, AutomatonQueen, false)]
    [InlineData(MaxLevel, true, 90, "100", AirAnchor, AutomatonQueen, false)]
    [InlineData(RookAutoturretLevel, false, 50, "50", HotShot, RookAutoturret, true)]
    public void FixedSummonBatteryWaitsForTheConfiguredThreshold(byte level, bool burst, byte battery,
        string robotBattery, uint batteryTool, uint robot, bool beforeTool)
    {
        var trace = Run(8_000, burst, level, robotBattery: robotBattery, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Battery = battery }
            });
            if (world.IsDeclared(Drill, out _))
                world.PutOnRecast(Drill, 0);
            if (world.IsDeclared(ChainSaw, out _))
                world.PutOnRecast(ChainSaw, 0);
        });

        var summon = trace.First(x => x.Id == robot);
        var tool = trace.First(x => x.Id == batteryTool);
        Assert.Equal(beforeTool, summon.Ms < tool.Ms);
    }

    [Fact]
    public void AReadyAirAnchorDoesNotTriggerQueenBeforeAFullMetalFieldThatTakesPriority()
    {
        var trace = Run(12_000, enableBurst: false, prepare: world =>
        {
            world.SetEntities(Pack());
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Battery = 90 }
            });
            var player = world.Player.ObjectId;
            world.SetStatuses([new StatusSnapshot(player, FullMetalMachinist, player, 20_000, 1)]);
            world.PutOnRecast(AirAnchor, AirAnchorRecastMs);
            world.PutOnRecast(ChainSaw, 0);
        });

        var firstGcd = trace.First(x => x.Kind == SimulatedActionKind.Gcd);
        Assert.Equal(FullMetalField, firstGcd.Id);
        Assert.True(trace.First(x => x.Id == AutomatonQueen).Ms > firstGcd.Ms);
    }

    [Theory]
    [InlineData(51, HeatBlast, true)]
    [InlineData(52, AutoCrossbow, false)]
    public void ChargeDrainMatchesTheOverheatGcdAtTheAutoCrossbowUnlock(byte level, uint heatGcd, bool drainBeforeHeat)
    {
        var trace = Run(15_000, enableBurst: false, level, prepare: world =>
        {
            world.SetEntities(Pack(6));
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            world.PutOnRecast(HotShot, 0);
        });

        var hypercharge = Array.FindIndex(trace, x => x.Id == Hypercharge);
        Assert.True(hypercharge >= 0);
        Assert.Equal(heatGcd, trace.Skip(hypercharge + 1).First(x => x.Kind == SimulatedActionKind.Gcd).Id);
        Assert.Equal(drainBeforeHeat, trace.Take(hypercharge).Any(x => x.Id is GaussRound or Ricochet));
    }

    [Theory]
    [InlineData(420u, 100)]
    [InlineData(1_162u, 25)]
    public void PreservesComboAndSixHitWildfiresThroughRepeatedBurstWindows(uint skillSpeed, int stepMs)
    {
        const int durationMs = 480_000;
        var trace = Run(durationMs, enableBurst: true, stepMs: stepMs, prepare: world =>
        {
            world.SetSkillSpeed(skillSpeed);
            world.DeclareRange(JobCatalog.For(JobId.Machinist)!.World.ActionsForLevel(MaxLevel));
        });
        var fillers = trace.Where(x => ComboActions.Contains(x.Id)).Select(x => x.Id).ToArray();
        var combo = new[] { HeatedSplitShot, HeatedSlugShot, HeatedCleanShot };
        Assert.Equal(Enumerable.Range(0, fillers.Length).Select(i => combo[i % combo.Length]), fillers);

        var wildfires = trace.Where(x => x.Id == Wildfire && x.Ms + WildfireDurationMs < durationMs).ToArray();
        Assert.True(wildfires.Length >= 4);
        Assert.All(wildfires, wildfire => Assert.True(6 == trace.Count(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs),
            $"Wildfire at {wildfire.Ms}: {string.Join(", ", trace.Where(x => x.Ms >= wildfire.Ms - 3_000
                && x.Ms < wildfire.Ms + 12_000).Select(x => $"{x.Id}@{x.Ms}"))}"));
        foreach (var tool in new[] { AirAnchor, ChainSaw })
        {
            var uses = trace.Where(x => x.Id == tool).ToArray();
            var recast = tool == AirAnchor ? AirAnchorRecastMs : ChainSawRecastMs;
            Assert.True(uses.Length >= durationMs / recast);
            for (var i = 1; i < uses.Length; i++)
                // 两个工具同时就绪可以占相邻两拍，但不能因超荷额外空转一整段 7.5 秒。
                Assert.True(uses[i].Ms - uses[i - 1].Ms <= recast + 2 * BaseGcdMs + stepMs,
                    $"Tool {tool}: {uses[i - 1].Ms} -> {uses[i].Ms}. {string.Join(", ", trace.Where(x =>
                        x.Ms >= uses[i].Ms - 12_000 && x.Ms <= uses[i].Ms + 3_000).Select(x => $"{x.Id}@{x.Ms}"))}");
        }
    }

    [Fact]
    public void DrillConsumesOneChargeAndSharesOnlyTheGlobalLockoutWithFiller()
    {
        var world = new SimulatedCombatWorld();
        Seed(world);
        world.Advance(BaseGcdMs);
        var target = ResolvedActionTarget.ForObjectId(DummyId);
        Assert.True(world.TryUseAction(Drill, MemActionKind.Action, target).Succeeded);
        Assert.Equal(1u, world.CurrentCharges(Drill));
        Assert.Equal(BaseGcdMs, world.GetRemainingGCDMs());
        Assert.Equal(BaseGcdMs, world.GetCooldownMs(HeatedSplitShot));
        Assert.Equal(BaseGcdMs, world.GetCooldownMs(Drill));
        world.Advance(BaseGcdMs);
        Assert.True(world.TryUseAction(Drill, MemActionKind.Action, target).Succeeded);
        Assert.Equal(0u, world.CurrentCharges(Drill));
        world.Advance(BaseGcdMs);
        Assert.True(world.TryUseAction(HeatedSplitShot, MemActionKind.Action, target).Succeeded);
        Assert.True(world.GetCooldownMs(Drill) > BaseGcdMs);
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.Equal(ComboHeat, gauge.Machinist!.Value.Heat);
    }

    // 每个动作或特性解锁前后都跑生产包，并纳入常见的训练假人挑战等级。
    public static IEnumerable<object[]> SyncLevels()
        => new byte[] { 1, 2, 3, 4, 9, 10, 14, 15, 25, 26, 29, 30, 34, 35, 39, 40, 44, 45, 49, 50,
            53, 54, 57, 58, 59, 60, 63, 64, 65, 66, 67, 68, 70, 73, 74, 75, 76, 79, 80, 83, 84,
            89, 90, 91, 92, 93, 94, 95, 96, 99, 100 }.Select(level => new object[] { level });

    [Theory]
    [MemberData(nameof(SyncLevels))]
    public void UsesTheActionsAndComboForTheEffectiveLevel(byte level)
    {
        var trace = Run(120_000, enableBurst: true, level, hasGauge: level >= 30);
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.True(gcds.Length >= 47, $"Lv.{level}: {gcds.Length} GCDs.");

        var combo = new List<uint> { level >= 54 ? HeatedSplitShot : SplitShot };
        if (level >= 2)
            combo.Add(level >= 60 ? HeatedSlugShot : SlugShot);
        if (level >= 26)
            combo.Add(level >= 64 ? HeatedCleanShot : CleanShot);
        var fillers = gcds.Where(x => ComboActions.Contains(x.Id)).Select(x => x.Id).ToArray();
        Assert.True(fillers.Length >= combo.Count * 2);
        Assert.Equal(Enumerable.Range(0, fillers.Length).Select(i => combo[i % combo.Count]), fillers);

        var expected = new HashSet<uint>(combo);
        if (level >= 4) expected.Add(level >= 76 ? AirAnchor : HotShot);
        if (level >= 10) expected.Add(Reassemble);
        if (level >= 15) expected.Add(level >= 92 ? DoubleCheck : GaussRound);
        if (level >= 30) expected.Add(Hypercharge);
        if (level >= 35) expected.Add(level >= 68 ? BlazingShot : HeatBlast);
        if (level >= 40) expected.Add(level >= 80 ? AutomatonQueen : RookAutoturret);
        if (level >= 45) expected.Add(Wildfire);
        if (level >= 50) expected.Add(level >= 92 ? Checkmate : Ricochet);
        if (level >= 58) expected.Add(Drill);
        if (level >= 66) expected.Add(BarrelStabilizer);
        if (level >= 90) expected.Add(ChainSaw);
        if (level >= 96) expected.Add(Excavator);
        if (level >= 100) expected.Add(FullMetalField);
        Assert.Equal(expected.Order(), trace.Select(x => x.Id).Distinct().Order());

        if (level >= 35)
        {
            var firstHeat = Array.FindIndex(trace, x => x.Id == Hypercharge);
            var nextFive = trace.Skip(firstHeat + 1).Where(x => x.Kind == SimulatedActionKind.Gcd).Take(5);
            Assert.Equal(Enumerable.Repeat(level >= 68 ? BlazingShot : HeatBlast, 5), nextFive.Select(x => x.Id));
        }
        if (level >= 45)
        {
            var wildfire = trace.First(x => x.Id == Wildfire);
            Assert.Equal(6, gcds.Count(x => x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
        }
    }

    [Theory]
    [InlineData(58, 1, 2, 1)]
    [InlineData(73, 1, 2, 1)]
    [InlineData(74, 1, 3, 1)]
    [InlineData(83, 1, 3, 1)]
    [InlineData(84, 1, 3, 2)]
    [InlineData(93, 1, 3, 2)]
    [InlineData(94, 2, 3, 2)]
    public void EffectiveLevelSetsTheChargeCaps(byte level, int drill, int chargeShot, int reassemble)
    {
        var world = new SimulatedCombatWorld();
        Seed(world, level);
        Assert.Equal(drill, world.MaxCharges(Drill));
        Assert.Equal(chargeShot, world.MaxCharges(GaussRound));
        Assert.Equal(chargeShot, world.MaxCharges(Ricochet));
        Assert.Equal(reassemble, world.MaxCharges(Reassemble));
    }

    [Fact]
    public void MissingGaugeDoesNotBlockLearnedAttacks()
    {
        var trace = Run(15_000, enableBurst: true, level: 60, hasGauge: false);
        Assert.Contains(trace, x => x.Id == HeatedSplitShot);
        Assert.Contains(trace, x => x.Id == HeatedSlugShot);
        Assert.Contains(trace, x => x.Id == CleanShot);
        Assert.Contains(trace, x => x.Id == GaussRound);
        Assert.DoesNotContain(trace, x => x.Id is Hypercharge or RookAutoturret);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    [InlineData(26)]
    [InlineData(30)]
    [InlineData(51)]
    [InlineData(52)]
    [InlineData(58)]
    [InlineData(71)]
    [InlineData(72)]
    [InlineData(81)]
    [InlineData(82)]
    [InlineData(93)]
    [InlineData(94)]
    [InlineData(100)]
    public void UsesAreaAttacksAtTheirEffectiveUnlockLevels(byte level)
    {
        var trace = Run(120_000, enableBurst: true, level, hasGauge: level >= HyperchargeLevel,
            prepare: world => world.SetEntities(Pack()));
        Assert.True(trace.Count(x => x.Kind == SimulatedActionKind.Gcd) >= 47);
        Assert.Equal(level >= SpreadShotLevel, trace.Any(x => x.Id is SpreadShot or Scattergun));
        Assert.DoesNotContain(trace, x => x.Id == AutoCrossbow);
        Assert.Equal(level >= BioblasterLevel, trace.Any(x => x.Id == Bioblaster));
        if (level >= BioblasterLevel)
            Assert.DoesNotContain(trace, x => x.Id == Drill);
        Assert.DoesNotContain(trace, x => x.Id == (level >= ScattergunLevel ? SpreadShot : Scattergun));
        if (level >= SpreadShotLevel)
            Assert.DoesNotContain(trace, x => ComboActions.Contains(x.Id));

        if (level >= AutoCrossbowLevel)
        {
            var firstHeat = Array.FindIndex(trace, x => x.Id == Hypercharge);
            Assert.Equal(Enumerable.Repeat(level >= BlazingShotLevel ? BlazingShot : HeatBlast, OverheatStacks),
                trace.Skip(firstHeat + 1).Where(x => x.Kind == SimulatedActionKind.Gcd).Take(OverheatStacks).Select(x => x.Id));
        }

        foreach (var reassemble in trace.Where(x => x.Id == Reassemble))
            Assert.NotEqual(Bioblaster, trace.First(x => x.Ms > reassemble.Ms && x.Kind == SimulatedActionKind.Gcd).Id);
    }

    [Theory]
    [InlineData(52, 3, false)]
    [InlineData(52, 4, true)]
    [InlineData(91, 3, false)]
    [InlineData(91, 4, true)]
    [InlineData(92, 6, false)]
    [InlineData(93, 24, true)]
    [InlineData(94, 5, false)]
    [InlineData(94, 6, true)]
    [InlineData(100, 3, false)]
    [InlineData(100, 5, false)]
    [InlineData(100, 6, true)]
    public void ComparesCrossbowAgainstTheShotAndRenewedAbilitySplash(byte level, int targets, bool useCrossbow)
    {
        var trace = Run(60_000, enableBurst: true, level, prepare: world => world.SetEntities(Pack(targets)));
        Assert.Equal(useCrossbow, trace.Any(x => x.Id == AutoCrossbow));
        if (useCrossbow)
        {
            var heat = Array.FindIndex(trace, x => x.Id == Hypercharge);
            Assert.Equal(Enumerable.Repeat(AutoCrossbow, OverheatStacks),
                trace.Skip(heat + 1).Where(x => x.Kind == SimulatedActionKind.Gcd).Take(OverheatStacks).Select(x => x.Id));
        }
    }

    [Theory]
    [InlineData(5f, 8f, true)]
    [InlineData(1f, 2f, false)]
    public void CrossbowCountsAbilitySplashOnEnemiesOutsideTheEnemyList(float x, float z, bool useCrossbow)
    {
        var trace = Run(30_000, enableBurst: true, prepare: world =>
        {
            world.SetEntities([
                PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 1)),
                EnemyEntity(DummyId + 1, new Vector3(-x, 0, z)), EnemyEntity(DummyId + 2, new Vector3(x, 0, z))]);
            world.SetEnemyList([DummyId]);
        });
        Assert.Equal(useCrossbow, trace.Any(action => action.Id == AutoCrossbow));
        Assert.Contains(trace, action => action.Id == (useCrossbow ? AutoCrossbow : BlazingShot));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    public void AirAnchorKeepsCyclingInALargePack(int targets)
    {
        var trace = Run(95_000, enableBurst: true, prepare: world => world.SetEntities(Pack(targets)));
        var anchors = trace.Where(x => x.Id == AirAnchor).Select(x => x.Ms).ToArray();
        Assert.True(anchors.Length >= 2, "Air Anchor should start and complete another recast in a sustained pack.");
        Assert.InRange(anchors[0], 0, 20_000);
        Assert.InRange(anchors[1] - anchors[0], AirAnchorRecastMs, AirAnchorRecastMs + 15_000);
        Assert.Contains(trace, x => x.Id == Scattergun);
    }

    [Fact]
    public void TurningOffAoeKeepsTheSingleTargetLoopInAPack()
    {
        var single = Run(120_000, enableBurst: true, enableAoe: false);
        var pack = Run(120_000, enableBurst: true, prepare: world => world.SetEntities(Pack()), enableAoe: false);
        Assert.Equal(single, pack);
        Assert.Contains(pack, action => action.Id == HeatedCleanShot);
        Assert.DoesNotContain(pack, action => action.Id is Scattergun or AutoCrossbow or Bioblaster
            or ChainSaw or Excavator or FullMetalField or DoubleCheck or Checkmate);
    }

    [Theory]
    [InlineData(91, true)]
    [InlineData(92, false)]
    public void DisablingFrameworkAoeDistinguishesGaussRoundFromDoubleCheck(byte level, bool usesGauss)
    {
        var trace = Run(12_000, enableBurst: false, level: level, enableAoe: false);

        Assert.Equal(usesGauss, trace.Any(action => action.Id == GaussRound));
        Assert.DoesNotContain(trace, action => action.Id is DoubleCheck or Ricochet or Checkmate);
    }

    [Theory]
    [InlineData("two")]
    [InlineData("behind")]
    [InlineData("side")]
    [InlineData("far")]
    [InlineData("dead")]
    [InlineData("friendly")]
    [InlineData("untargetable")]
    [InlineData("unknown-position")]
    [InlineData("unknown-hitbox")]
    [InlineData("distant-target")]
    public void FallsBackToSingleTargetWhenTheConeCannotHitThreeEnemies(string layout)
    {
        var trace = Run(30_000, enableBurst: true, prepare: world =>
        {
            var entities = Pack();
            var extra = entities[3].Snapshot;
            entities[3] = entities[3] with { Snapshot = layout switch
            {
                "two" => extra with { IsHostile = false },
                "behind" => extra with { PositionYalms = new Vector3(0, 0, -4) },
                "side" => extra with { PositionYalms = new Vector3(8, 0, 1) },
                "far" => extra with { PositionYalms = new Vector3(0, 0, 20) },
                "dead" => extra with { IsDead = true },
                "friendly" => extra with { IsHostile = false, Category = CombatEntityCategory.Friendly },
                "untargetable" => extra with { IsTargetable = false },
                "unknown-position" => extra with { PositionYalms = null },
                "unknown-hitbox" => extra with { HitboxRadiusYalms = null },
                _ => extra,
            }};
            if (layout == "distant-target")
                entities[1] = entities[1] with { Snapshot = entities[1].Snapshot with { PositionYalms = new Vector3(0, 0, 20) } };
            world.SetEntities(entities);
        });
        Assert.Contains(trace, x => ComboActions.Contains(x.Id));
        Assert.DoesNotContain(trace, x => x.Id is SpreadShot or Scattergun or AutoCrossbow or Bioblaster);
    }

    [Fact]
    public void ConfirmedSpreadShotsResetTheSingleTargetComboWhenThePackDisappears()
    {
        var trace = Run(18_000, enableBurst: false, level: CleanShotLevel,
            prepare: world => world.PutOnRecast(HotShot, 0),
            onFrame: (world, elapsed) => world.SetEntities(elapsed is >= 6_000 and < 11_000 ? Pack() : Pack(1)));
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(new[] { SplitShot, SlugShot }, gcds.Take(2).Select(x => x.Id));
        Assert.Contains(gcds, x => x.Id == SpreadShot);
        Assert.Equal(SplitShot, gcds.First(x => x.Ms >= 11_000).Id);
    }

    [Theory]
    [InlineData(81, SpreadShot, true)]
    [InlineData(82, Scattergun, false)]
    public void AreaFillerOnlyPreparesReassembleBeforeScattergunUnlocks(byte level, uint filler, bool prepares)
    {
        var trace = Run(3_000, enableBurst: true, level, prepare: world =>
        {
            world.SetEntities(Pack());
            foreach (var action in new[] { Drill, AirAnchor, BarrelStabilizer })
                world.PutOnRecast(action, 0);
        });

        Assert.Equal(filler, trace.First(action => action.Kind == SimulatedActionKind.Gcd).Id);
        Assert.Equal(prepares, trace.Any(action => action.Id == Reassemble));
    }

    [Theory]
    [InlineData(true, 4_000, Drill)]
    [InlineData(true, 8_000, HeatedSplitShot)]
    [InlineData(false, 4_000, Drill)]
    [InlineData(false, 8_000, HeatedSplitShot)]
    public void ActiveReassembleUsesAnAvailableToolBeforeItExpires(bool packDisappears, int drillReadyAt, uint expected)
    {
        var trace = Run(6_000, enableBurst: false, prepare: world =>
        {
            world.SetEntities(Pack());
            world.PutOnRecast(Drill, DrillRecastMs - drillReadyAt);
            foreach (var action in new[] { AirAnchor, ChainSaw, BarrelStabilizer })
                world.PutOnRecast(action, 0);
        }, onFrame: (world, elapsed) =>
        {
            if (elapsed == 0)
                Assert.True(world.TryUseAction(Reassemble, MemActionKind.Action,
                    ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        }, onAction: (world, action) =>
        {
            if (packDisappears && action == Reassemble)
                world.SetEntities(Pack(1));
        });

        var reassemble = Assert.Single(trace, action => action.Id == Reassemble);
        var nextGcd = trace.First(action => action.Ms > reassemble.Ms && action.Kind == SimulatedActionKind.Gcd);
        Assert.Equal(expected, nextGcd.Id);
        Assert.InRange(nextGcd.Ms - reassemble.Ms, 1, ReassembleDurationMs - 1);
        if (expected == Drill)
            Assert.True(nextGcd.Ms >= drillReadyAt);
        else
        {
            Assert.True(nextGcd.Ms <= BaseGcdMs + 100);
            if (!packDisappears)
                Assert.Contains(trace, action => action.Id == Scattergun && action.Ms > nextGcd.Ms);
        }
    }

    [Theory]
    [InlineData(CleanShot)]
    [InlineData(SpreadShot)]
    public void AComboEndingActionWithoutAMatchedAttemptRestartsTheCombo(uint externalAction)
    {
        var usedExternally = false;
        var trace = Run(13_000, enableBurst: false, level: CleanShotLevel, enableAoe: false,
            prepare: world => world.PutOnRecast(HotShot, 0),
            onFrame: (world, _) =>
            {
                // 在客户端 500ms 预入队窗口打开前的最后一帧（剩余 600ms）推进至复唱就绪并注入外部 GCD，确保无已提交尝试与其关联。
                if (usedExternally || world.LastSuccessfulActionId != SlugShot
                    || world.GetRemainingGCDMs() > SimulatedCombatWorld.QueueWindowMs + 100)
                    return;
                world.Advance((long)world.GetRemainingGCDMs());
                Assert.True(world.TryUseAction(externalAction, MemActionKind.Action,
                    ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
                usedExternally = true;
            });

        Assert.True(usedExternally);
        Assert.Equal(new[] { SplitShot, SlugShot, externalAction, SplitShot },
            trace.Where(x => x.Kind == SimulatedActionKind.Gcd).Take(4).Select(x => x.Id));
    }

    [Theory]
    [InlineData(CleanShotLevel, SplitShot, SlugShot, false)]
    [InlineData(CleanShotLevel, SlugShot, CleanShot, false)]
    [InlineData(HeatedCleanShotLevel, HeatedSplitShot, HeatedSlugShot, false)]
    [InlineData(HeatedCleanShotLevel, HeatedSlugShot, HeatedCleanShot, false)]
    [InlineData(CleanShotLevel, SplitShot, SplitShot, true)]
    public void FollowsManuallyUsedComboActions(byte level, uint manualAction, uint nextAction, bool expiresBeforeNextGcd)
    {
        var manualFirst = manualAction is SplitShot or HeatedSplitShot;
        var usedManually = false;
        var trace = Run(8_000, enableBurst: false, level: level, enableAoe: false,
            prepare: world =>
            {
                world.PutOnRecast(HotShot, 0);
                if (world.IsDeclared(Drill, out _))
                    world.PutOnRecast(Drill, 0);
            },
            onFrame: (world, _) =>
            {
                if (usedManually || (!manualFirst && world.ReadCombo()?.LastActionId is not (SplitShot or HeatedSplitShot)))
                    return;

                world.Advance((long)world.GetRemainingGCDMs());
                Assert.True(world.TryUseAction(manualAction, MemActionKind.Action,
                    ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
                if (expiresBeforeNextGcd)
                {
                    // 采样时仍有连击，但下一发出手前就会过期。
                    world.Advance(ComboDurationMs - 200);
                    world.PutOnRecast(SplitShot, BaseGcdMs - 400);
                    world.PutOnRecast(HotShot, 0);
                }
                usedManually = true;
            });

        Assert.True(usedManually);
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).Select(x => x.Id);
        Assert.Equal(new[] { manualAction, nextAction }, gcds.Skip(manualFirst ? 0 : 1).Take(2));
    }

    [Theory]
    [InlineData(true, "1")]
    [InlineData(false, "0")]
    public void AoeProbePreservesRejectedEntitiesAndSeparatesTheObservedShotFrame(bool enableAoe, string expected)
    {
        var log = new RecordingPluginLog();
        var usedExternally = false;
        Run(6_000, enableBurst: false, level: CleanShotLevel, probeLog: log, enableAoe: enableAoe,
            prepare: world =>
            {
                var pack = Pack();
                pack[2] = pack[2] with { Snapshot = pack[2].Snapshot with
                {
                    IsTargetable = false,
                    PositionYalms = new Vector3(0.12345678f, 0, 3.2f),
                } };
                pack[3] = pack[3] with { Snapshot = pack[3].Snapshot with { HitboxRadiusYalms = null } };
                world.SetEntities(pack);
                world.PutOnRecast(HotShot, 0);
            },
            onFrame: (world, _) =>
            {
                // 在下一发 GCD 进入 500ms 预入队窗口（触发第二次 source=use 探针）前推进至就绪并手动施放散射。
                if (usedExternally || world.LastSuccessfulActionId != SplitShot
                    || world.GetRemainingGCDMs() > SimulatedCombatWorld.QueueWindowMs + 100)
                    return;
                world.SetEntities(Pack());
                world.Advance((long)world.GetRemainingGCDMs());
                Assert.True(world.TryUseAction(SpreadShot, MemActionKind.Action,
                    ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
                usedExternally = true;
            });

        var use = Assert.Single(log.InfosMatching("WORLD mchAoe"), line => line.Contains(" | source=use | "));
        Assert.Contains(" | key=heated-split-shot | id=2866 | ", use);
        Assert.Contains($" | aoe={expected} | ", use);
        Assert.Contains("11:11:Hostile:1:0:0:0.12345678,0,3.2:0.5:-", use);
        Assert.Contains("12:12:Hostile:1:1:0:0,0,3.4:-:-", use);

        var observed = Assert.Single(log.InfosMatching("WORLD mchAoe"), line => line.Contains(" | source=observed | "));
        Assert.Contains(" | id=2870 | ", observed);
        Assert.Contains($" | aoe={expected} | ", observed);
        Assert.Contains("11:11:Hostile:1:1:0:1,0,3.2:0.5:-", observed);
        Assert.Contains("12:12:Hostile:1:1:0:0,0,3.4:0.5:-", observed);
    }

    [Fact]
    public void BioblasterRefreshesOurDotsWithoutSpendingTheSavedChargeOnDrill()
    {
        var trace = Run(45_000, enableBurst: false, prepare: world =>
        {
            world.SetEntities(Pack());
            // 别的机工上的毒菌不能被误认作自己的覆盖。
            world.SetStatuses(Enumerable.Range(0, 3).Select(i =>
                new StatusSnapshot(DummyId + (ulong)i, BioblasterStatus, 99, BioblasterDurationMs, 1)).ToArray());
        }, inspect: world =>
        {
            var targets = world.DamageLog.Where(x => x.IsDot && x.SourceId == BioblasterStatus)
                .Select(x => x.TargetObjectId).Distinct().Order();
            Assert.Equal(new[] { DummyId, DummyId + 1, DummyId + 2 }, targets);
        });
        var bio = trace.Where(x => x.Id == Bioblaster).ToArray();
        Assert.True(bio.Length >= 2);
        Assert.InRange(bio[0].Ms, BaseGcdMs, BioblasterDurationMs - BioblasterRefreshMs - 1);
        for (var i = 1; i < bio.Length; i++)
            Assert.True(bio[i].Ms - bio[i - 1].Ms >= BioblasterDurationMs - BioblasterRefreshMs);
        Assert.DoesNotContain(trace, x => x.Id == Drill);
    }

    [Fact]
    public void BioblasterSharesDrillChargesAndAppliesDamageAndDotsOnlyInsideItsCone()
    {
        var world = new SimulatedCombatWorld();
        Seed(world);
        world.SetEntities([.. Pack(), EnemyEntity(20, new Vector3(0, 0, -3)), EnemyEntity(21, new Vector3(10, 0, 2)),
            EnemyEntity(22, new Vector3(0, 0, 20))]);
        world.Advance(BaseGcdMs);
        Assert.True(world.TryUseAction(Bioblaster, MemActionKind.Action, ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
        Assert.Equal(1u, world.CurrentCharges(Drill));
        Assert.Equal(1u, world.CurrentCharges(Bioblaster));
        Assert.Equal(BaseGcdMs, world.GetRemainingGCDMs());
        Assert.Equal(new[] { DummyId, DummyId + 1, DummyId + 2 },
            world.DamageLog.Where(x => x.SourceId == Bioblaster).Select(x => x.TargetObjectId).Order());
        world.Advance(3_000);
        Assert.Equal(3 * BioblasterDotPotency, world.DotPotency);
        Assert.True(world.TryUseAction(Drill, MemActionKind.Action, ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
        Assert.Equal(0u, world.CurrentCharges(Bioblaster));
    }

    [Fact]
    public void AutoCrossbowConsumesFiveStacksWithoutAdvancingChargeShotRecasts()
    {
        var world = new SimulatedCombatWorld();
        Seed(world);
        world.SetEntities(Pack());
        world.Advance(BaseGcdMs);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge { Heat = HeatCost }
        });
        world.PutOnRecast(GaussRound, 0);
        world.PutOnRecast(Ricochet, 0);
        Assert.True(world.TryUseAction(Hypercharge, MemActionKind.Action,
            ResolvedActionTarget.ForObjectId(SimulatedPlayer.Default.ObjectId)).Succeeded);
        world.Advance(600);
        for (var i = 0; i < OverheatStacks; i++)
        {
            if (i > 0)
                world.Advance(BlazingGcdMs);
            Assert.True(world.TryUseAction(AutoCrossbow, MemActionKind.Action, ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
        }
        Assert.True(world.TryReadGauge(out var payload));
        Assert.False(payload.Machinist!.Value.IsOverheated);
        Assert.Equal(ChargeShotRecastMs - 600 - (OverheatStacks - 1) * BlazingGcdMs, world.GetNextChargeMs(GaussRound));
        Assert.Equal(world.GetNextChargeMs(GaussRound), world.GetNextChargeMs(Ricochet));
        Assert.Equal(OverheatStacks * 3, world.DamageLog.Count(x => x.SourceId == AutoCrossbow));
        Assert.Equal(OverheatStacks * 3 * AutoCrossbowPotency, world.DirectPotency);
    }

    [Fact]
    public void AoeStatusCapacityFailureLeavesTheSharedChargesAndGlobalCooldownUntouched()
    {
        var world = new SimulatedCombatWorld();
        Seed(world);
        world.SetEntities(Pack());
        world.SetStatuses(Enumerable.Range(0, SimulatedCombatWorld.StatusCapacity - 2)
            .Select(i => new StatusSnapshot(DummyId, (uint)(10_000 + i),
                SimulatedPlayer.Default.ObjectId, 100_000, 1)).ToArray());
        world.Advance(BaseGcdMs);
        Assert.False(world.TryUseAction(Bioblaster, MemActionKind.Action, ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
        Assert.Equal(2u, world.CurrentCharges(Drill));
        Assert.Equal(2u, world.CurrentCharges(Bioblaster));
        Assert.Equal(0, world.GetRemainingGCDMs());
        Assert.Equal(0, world.ActionRequests);
        Assert.Empty(world.DamageLog);
        var statuses = new StatusSnapshot[SimulatedCombatWorld.StatusCapacity];
        Assert.True(world.TryCopyStatuses(statuses, out var count));
        Assert.Equal(SimulatedCombatWorld.StatusCapacity - 2, count);
    }

    [Fact]
    public void TimelineBurstWindowsHoldWildfireAndBarrelUntilAllowedWindow()
    {
        var schedule = new TimelineSchedule(
            lengthMs: 60_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new TimelineBurstWindow(12_000, 35_000, TimelineBurstMode.Allowed)]);

        var trace = Run(28_000, enableBurst: true, timeline: schedule,
            prepare: world => world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 }),
            onFrame: (world, _) => world.SetEncounter(world.Encounter with { CombatElapsedMs = world.MonotonicTimeMs }));

        var barrel = Assert.Single(trace, x => x.Id == BarrelStabilizer);
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.InRange(barrel.Ms, 12_000, 16_000);
        Assert.InRange(wildfire.Ms, 12_000, 22_000);
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(6, gcds.Count(x => x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
    }

    [Fact]
    public void TimelineFightEndDumpsQueenAndChargesAndSkipsLateBioblaster()
    {
        var schedule = new TimelineSchedule(
            lengthMs: 12_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);

        var trace = Run(12_000, enableBurst: false, timeline: schedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = 60, Heat = 50 }
                });
                foreach (var action in new[] { AirAnchor, ChainSaw })
                    world.PutOnRecast(action, 0);
                // 距终战 12s 内应立即倾泻人偶、充能与超荷，而不是保留资源。
                world.PutOnRecast(GaussRound, ChargeShotRecastMs);
                world.PutOnRecast(Ricochet, ChargeShotRecastMs);
            },
            onFrame: (world, _) => world.SetEncounter(world.Encounter with { CombatElapsedMs = world.MonotonicTimeMs }));

        Assert.InRange(trace.First(x => x.Id == AutomatonQueen).Ms, 0, 1_500);
        Assert.InRange(trace.First(x => x.Id == DoubleCheck).Ms, 0, 4_000);
        Assert.InRange(trace.First(x => x.Id == Checkmate).Ms, 0, 4_000);
        Assert.Contains(trace, x => x.Id == Hypercharge && x.Ms < 6_000);

        var aoeSchedule = new TimelineSchedule(
            lengthMs: 8_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);
        var aoeTrace = Run(8_000, enableBurst: false, timeline: aoeSchedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                world.SetEntities(Pack());
                foreach (var action in new[] { AirAnchor, ChainSaw })
                    world.PutOnRecast(action, 0);
            },
            onFrame: (world, _) => world.SetEncounter(world.Encounter with { CombatElapsedMs = world.MonotonicTimeMs }));

        Assert.DoesNotContain(aoeTrace, x => x.Id == Bioblaster);
        Assert.Equal(Drill, aoeTrace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);
    }

    [Fact]
    public void TimelineDotBlacklistSkipsBioblaster()
    {
        var schedule = new TimelineSchedule(
            lengthMs: 30_000,
            segments: [],
            dotBlacklist: [new TimelineDotBlacklistEntry((uint)DummyId)],
            targets: [],
            burstWindows: []);

        var trace = Run(12_000, enableBurst: false, timeline: schedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                var pack = Pack();
                for (var i = 1; i < pack.Length; i++)
                    pack[i] = pack[i] with { Snapshot = pack[i].Snapshot with { DataId = (uint)DummyId } };
                world.SetEntities(pack);
            },
            onFrame: (world, _) => world.SetEncounter(world.Encounter with { CombatElapsedMs = world.MonotonicTimeMs }));

        Assert.DoesNotContain(trace, x => x.Id == Bioblaster);
        Assert.Contains(trace, x => x.Id == Drill);
    }

    [Fact]
    public void PartyBufferPoolsDrillAndChargeShotsIntoSupportWindowAndAlignsQueen()
    {
        PartyMemberSnapshot[] party =
        [
            new(1, SimulatedPlayer.Default.ObjectId, JobId.Machinist, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
            new(2, 1002, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        ];

        // 模拟 t=115s..143s（距 125s..145s 2m 团辅窗仅剩 10s）：
        // 1 层钻头、双将／将死、以及 120s 枪管加热后的人偶应当对齐进 125s 团辅窗而不空转溢出。
        var trace = Run(28_000, enableBurst: true, party: party,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 115_000 });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = 70, Heat = 50 }
                });
                world.PutOnRecast(Drill, DrillRecastMs);
                world.PutOnRecast(GaussRound, ChargeShotRecastMs);
                world.PutOnRecast(Ricochet, ChargeShotRecastMs);
                world.PutOnRecast(BarrelStabilizer, BurstRecastMs - 5_000);
                world.PutOnRecast(Wildfire, BurstRecastMs - 15_000);
                foreach (var action in new[] { AirAnchor, ChainSaw, Reassemble })
                    world.PutOnRecast(action, 0);
            },
            onFrame: (world, elapsed) =>
            {
                world.SetEncounter(world.Encounter with { CombatElapsedMs = 115_000 + elapsed });
            });

        var queen = Assert.Single(trace, x => x.Id == AutomatonQueen);
        Assert.InRange(queen.Ms, 10_000, 15_000);

        var firstDrill = trace.First(x => x.Id == Drill);
        Assert.InRange(firstDrill.Ms, 10_000, 15_000);

        var firstDoubleCheck = trace.First(x => x.Id == DoubleCheck);
        Assert.InRange(firstDoubleCheck.Ms, 10_000, 15_000);
    }

    [Theory]
    [InlineData("scattergun", false, (byte)18)]
    [InlineData("scattergun", false, (byte)100)]
    [InlineData("bioblaster", false, (byte)100)]
    [InlineData("auto-crossbow", true, (byte)100)]
    public void CachedTwelveYalmAoeDecisionFallsBackToTwentyFiveYalmActionAtFifteenYalms(
        string cachedActionKey,
        bool overheated,
        byte level)
    {
        var frozen = LoadFrozenMachinistRotation();
        var gcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key;
        var gcdHandler = frozen.ResolverHandlers[gcdKey];

        var world = new SimulatedCombatWorld();
        Seed(world, level);
        world.PutOnRecast(SplitShot, BaseGcdMs);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        world.SetEntities([
            PlayerEntity(),
            EnemyEntity(DummyId, new Vector3(0, 0, 16.5f)),
            EnemyEntity(DummyId + 1, new Vector3(0.5f, 0, 17f)),
            EnemyEntity(DummyId + 2, new Vector3(-0.5f, 0, 17f)),
        ]);
        if (overheated)
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = 50, IsOverheated = true, OverheatRemainingMs = 8_000 }
            });
        }
        else
        {
            foreach (var cdAction in new[] { HotShot, AirAnchor, ChainSaw, Drill }.Where(id => world.IsDeclared(id, out _)))
                world.PutOnRecast(cdAction, 0);
        }

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult result = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with
            {
                ExecutionWindow = OpenMachinistWindow(),
                AoeTargeting = new AoeTargetingDecision(DummyId, new ActionCatalogKey(cachedActionKey), 100, 3),
            };
            result = gcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.NotEqual(cachedActionKey, result.Intent.ActionKey.Value);
        Assert.Equal(overheated ? "blazing-shot" : "heated-split-shot", result.Intent.ActionKey.Value);
    }

    [Fact]
    public void NativeUnreachableBlocksTwelveYalmConeAoeAndDismantle()
    {
        var frozen = LoadFrozenMachinistRotation();
        var gcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key;
        var gcdHandler = frozen.ResolverHandlers[gcdKey];

        var world = new SimulatedCombatWorld();
        Seed(world, MaxLevel);
        world.PutOnRecast(SplitShot, BaseGcdMs);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        world.SetEntities(Pack(3));
        foreach (var cdAction in new[] { AirAnchor, ChainSaw, Drill, Tactician })
            world.PutOnRecast(cdAction, 0);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult gcdResult = ResolverResult.NoDecision;
        MitigationAction? blockedDismantle = null;
        MitigationAction? reachableDismantle = null;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with
            {
                ExecutionWindow = OpenMachinistWindow(),
                AutoMitigationEnabled = true,
                AoeTargeting = new AoeTargetingDecision(DummyId, new ActionCatalogKey("scattergun"), 100, 3),
            };
            var blockedFrame = new MachinistReachabilitySpyFrame(framed, (key, _) =>
                key.Value is "scattergun" or "bioblaster" or "auto-crossbow" or "dismantle" ? false : null);
            gcdResult = gcdHandler(blockedFrame, new ResolverContext(1, default));

            var request = new MitigationRequest(DummyId, 1, framed.Header.SampledAtMs + 2_000);
            blockedDismantle = frozen.Mitigation!(blockedFrame, new EmptyCallbackContext(), request);
            reachableDismantle = frozen.Mitigation!(framed, new EmptyCallbackContext(), request);
        }));

        Assert.Equal(ResolverOutcome.Execute, gcdResult.Outcome);
        Assert.Equal("heated-split-shot", gcdResult.Intent.ActionKey.Value);
        Assert.Null(blockedDismantle);
        Assert.NotNull(reachableDismantle);
        Assert.Equal("dismantle", reachableDismantle!.Value.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashSavesBurstOnDyingPackAndKeepsOneChargeOfDrillAndReassembleForBoss()
    {
        var frozen = LoadFrozenMachinistRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        // 1. 4 人本残血小怪（20% 血量）：保留 Wildfire / BarrelStabilizer / AutomatonQueen / Hypercharge / Bioblaster，
        //    且双充能 Drill / Reassemble 仅剩 1 层时保留给 Boss；new ResolverContext(1, default) 不抛异常。
        var world = new SimulatedCombatWorld();
        Seed(world, MaxLevel);
        world.PutOnRecast(SplitShot, BaseGcdMs);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = false, InCombat = true, CombatElapsedMs = 15_000 });
        world.SetEntities([
            PlayerEntity(),
            TrashEnemy(DummyId, new Vector3(0, 0, 3), hp: 20_000, maxHp: 100_000),
            TrashEnemy(DummyId + 1, new Vector3(1, 0, 3), hp: 20_000, maxHp: 100_000),
            TrashEnemy(DummyId + 2, new Vector3(-1, 0, 3), hp: 20_000, maxHp: 100_000),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge { Heat = 50, Battery = 80 }
        });
        world.PutOnRecast(AirAnchor, 0);
        world.PutOnRecast(ChainSaw, 0);
        world.PutOnRecast(Drill, DrillRecastMs + 5_000);           // 1 层可用，下层还剩 15s
        world.PutOnRecast(Reassemble, ReassembleRecastMs + 10_000); // 1 层可用，下层还剩 45s
        world.PutOnRecast(GaussRound, 0);
        world.PutOnRecast(Ricochet, 0);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult dyingGcd = ResolverResult.NoDecision;
        ResolverResult dyingOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            var emptyCtx = new ResolverContext(1, default);
            dyingGcd = gcdHandler(framed, emptyCtx);
            dyingOgcd = ogcdHandler(framed, emptyCtx);
        }));

        Assert.Equal(ResolverOutcome.Execute, dyingGcd.Outcome);
        Assert.Equal("scattergun", dyingGcd.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, dyingOgcd.Outcome);

        // 2. 4 人本健康小怪波次且 Drill / Reassemble 均为满 2 层：交 1 层留 1 层；降至 1 层后保留给 Boss。
        world.Advance(100);
        world.SetEntities([
            PlayerEntity(),
            TrashEnemy(DummyId, new Vector3(0, 0, 3), hp: 100_000, maxHp: 100_000),
            TrashEnemy(DummyId + 1, new Vector3(1, 0, 3), hp: 100_000, maxHp: 100_000),
        ]);
        world.PutOnRecast(Drill, 2 * DrillRecastMs);
        world.PutOnRecast(Reassemble, 2 * ReassembleRecastMs);
        world.PutOnRecast(Wildfire, 0);
        world.PutOnRecast(BarrelStabilizer, 0);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge { Heat = 0, Battery = 0 } });

        ResolverResult twoChargeGcd = ResolverResult.NoDecision;
        ResolverResult twoChargeOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            var emptyCtx = new ResolverContext(1, default);
            twoChargeGcd = gcdHandler(framed, emptyCtx);
            twoChargeOgcd = ogcdHandler(framed, emptyCtx);
        }));

        Assert.Equal("drill", twoChargeGcd.Intent.ActionKey.Value);
        Assert.Equal("reassemble", twoChargeOgcd.Intent.ActionKey.Value);

        world.Advance(100);
        world.PutOnRecast(Drill, DrillRecastMs + 5_000);
        world.PutOnRecast(Reassemble, ReassembleRecastMs + 10_000);
        ResolverResult oneChargeGcd = ResolverResult.NoDecision;
        ResolverResult oneChargeOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            var emptyCtx = new ResolverContext(1, default);
            oneChargeGcd = gcdHandler(framed, emptyCtx);
            oneChargeOgcd = ogcdHandler(framed, emptyCtx);
        }));

        Assert.NotEqual("drill", oneChargeGcd.Intent.ActionKey.Value);
        Assert.NotEqual("reassemble", oneChargeOgcd.Intent.ActionKey.Value);

        // 3. 副本 Boss 战即便残血（20% HP）也正常释放爆发与 1 层充能。
        world.Advance(100);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = true, InCombat = true, CombatElapsedMs = 15_000 });
        world.SetEntities([
            PlayerEntity(),
            TrashEnemy(DummyId, new Vector3(0, 0, 3), hp: 20_000, maxHp: 100_000) with
            {
                Snapshot = TrashEnemy(DummyId, new Vector3(0, 0, 3), hp: 20_000, maxHp: 100_000).Snapshot with { IsBoss = true }
            },
        ]);
        world.PutOnRecast(Drill, DrillRecastMs + 5_000);
        world.PutOnRecast(Wildfire, BurstRecastMs);
        world.PutOnRecast(BarrelStabilizer, BurstRecastMs);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge { Heat = 50, Battery = 80 } });

        ResolverResult bossGcd = ResolverResult.NoDecision;
        ResolverResult bossOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            var emptyCtx = new ResolverContext(1, default);
            bossGcd = gcdHandler(framed, emptyCtx);
            bossOgcd = ogcdHandler(framed, emptyCtx);
        }));

        Assert.Equal("drill", bossGcd.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, bossOgcd.Outcome);
        Assert.True(bossOgcd.Intent.ActionKey.Value is "barrel-stabilizer" or "wildfire" or "automaton-queen" or "hypercharge");
    }

    [Fact]
    public void JobWorldExposesPotionLookupAndUpdatedSimulationSpecs()
    {
        var pack = JobCatalog.For(JobId.Machinist)!;
        Assert.Equal(SimulatedPotions.Dexterity, pack.World.Potion);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);
        Assert.True(pack.World.TryGetActionId("drill", out var drillId) && drillId == Drill);
        Assert.True(pack.World.TryGetActionId("potion", out var potionId) && potionId is null);
        Assert.False(pack.World.TryGetActionId("nonexistent-action", out _));

        var specs = pack.World.ActionsForLevel(MaxLevel).ToDictionary(s => s.ActionId);
        Assert.True(specs.ContainsKey(HeadGraze));
        Assert.True(specs.ContainsKey(Flamethrower));
        Assert.True(specs.ContainsKey(RookOverdrive));
        Assert.True(specs.ContainsKey(QueenOverdrive));
        Assert.True(specs.ContainsKey(Detonator));

        Assert.True(specs[Flamethrower].AoeFromSelf);
        Assert.Equal(AoeRangeYalms, specs[Flamethrower].AoeRadiusYalms);
        Assert.Equal(AoeHalfAngleRadians, specs[Flamethrower].AoeConeHalfAngleRadians);
        Assert.Contains(specs[Flamethrower].AppliedStatuses!, s => s.StatusId == FlamethrowerStatus && s.DurationMs == FlamethrowerDurationMs);

        Assert.Equal((uint)RookOverdrive, specs[QueenOverdrive].CanonicalId);
        Assert.Equal(AutomatonQueenLevel, specs[QueenOverdrive].ReplacementMinLevel);
        Assert.Equal(OverdriveRangeYalms, specs[QueenOverdrive].RangeYalms);

        Assert.Equal(WeaponRangeYalms, specs[ChainSaw].AoeRadiusYalms);
        Assert.Equal(ChainSawHalfWidthYalms, specs[ChainSaw].AoeLineHalfWidthYalms);
        Assert.Equal(ToolSplashMultiplier, specs[ChainSaw].AoeSecondaryPotencyMultiplier);
        Assert.Equal(AbilityAoeRadiusYalms, specs[Excavator].AoeRadiusYalms);
        Assert.Equal(ToolSplashMultiplier, specs[Excavator].AoeSecondaryPotencyMultiplier);
        Assert.Equal(AbilityAoeRadiusYalms, specs[FullMetalField].AoeRadiusYalms);
        Assert.Equal(ToolSplashMultiplier, specs[FullMetalField].AoeSecondaryPotencyMultiplier);
        Assert.True(specs[FullMetalField].GuaranteedCriticalDirectHit);

        Assert.Contains(specs[ArmsLength].AppliedStatuses!, s => s.StatusId == ArmsLengthStatus && s.DurationMs == ArmsLengthDurationMs);
        Assert.Contains(specs[Wildfire].AppliedStatuses!, s => s.StatusId == WildfireSelfStatus && s.Side == SimulatedStatusSide.Self);
        Assert.Contains(specs[Wildfire].AppliedStatuses!, s => s.StatusId == WildfireStatus && s.Side == SimulatedStatusSide.Target);
        Assert.Equal(OverheatedStatus, specs[BlazingShot].ConsumedStatusStack);
        Assert.Equal(OverheatedStatus, specs[AutoCrossbow].ConsumedStatusStack);

        // 验证超荷赋予 5 层 2688 状态，且每次烈焰弹消耗 1 层。
        var world = new SimulatedCombatWorld();
        Seed(world, MaxLevel);
        world.Advance(2_500);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge { Heat = HeatCost } });
        Assert.True(world.TryUseAction(Hypercharge, MemActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded, world.LastFailureReason);
        world.Advance(1_000);
        var statuses = new StatusSnapshot[32];
        Assert.True(world.TryCopyStatuses(statuses, out var beforeCount));
        Assert.Contains(statuses.Take(beforeCount), s => s.StatusId == OverheatedStatus && s.TargetObjectId == world.Player.ObjectId && s.Stacks == OverheatStacks);
        Assert.True(world.TryUseAction(BlazingShot, MemActionKind.Action, ResolvedActionTarget.ForObjectId(DummyId)).Succeeded, world.LastFailureReason);
        Assert.True(world.TryCopyStatuses(statuses, out var afterCount));
        Assert.Contains(statuses.Take(afterCount), s => s.StatusId == OverheatedStatus && s.TargetObjectId == world.Player.ObjectId && s.Stacks == OverheatStacks - 1);
    }

    [Fact]
    public void FlamethrowerChannelGuardStopsGcdAndOgcdLanes()
    {
        var frozen = LoadFrozenMachinistRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = new SimulatedCombatWorld();
        Seed(world, MaxLevel);
        world.PutOnRecast(SplitShot, BaseGcdMs);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        world.SetEntities(new[] { PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 3)) });
        var playerId = SimulatedPlayer.Default.ObjectId;
        world.SetStatuses(new[] { new StatusSnapshot(playerId, 1205u, playerId, 5_000, 0) });

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult gcdWhileChanneling = ResolverResult.NoDecision;
        ResolverResult ogcdWhileChanneling = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            var emptyCtx = new ResolverContext(1, default);
            gcdWhileChanneling = gcdHandler(framed, emptyCtx);
            ogcdWhileChanneling = ogcdHandler(framed, emptyCtx);
        }));

        Assert.Equal(ResolverOutcome.StopLane, gcdWhileChanneling.Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcdWhileChanneling.Outcome);

        world.Advance(100);
        world.SetStatuses(Array.Empty<StatusSnapshot>());
        ResolverResult gcdAfterChannel = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            gcdAfterChannel = gcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, gcdAfterChannel.Outcome);
    }

    [Fact]
    public void HyperchargeReassembleWildfireFlamethrowerAndLastBlazingShotGuardsWork()
    {
        var frozen = LoadFrozenMachinistRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];
        var emptyCtx = new ResolverContext(1, default);

        var world = new SimulatedCombatWorld();
        Seed(world, MaxLevel);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge(50, 0, false, false, 0, 0, 0) });

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        // 1. Hypercharge submitted without IsOverheated yet -> holds 2.5s regular GCDs; Wildfire Submitted triggers Hypercharge on oGCD.
        ResolverResult gcdUnderHypercharge = ResolverResult.NoDecision;
        ResolverResult ogcdUnderWildfire = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var baseFrame = frame with { ExecutionWindow = OpenMachinistWindow() };
            var hyperPendingFrame = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new(1, 1), null, new("hypercharge"), Hypercharge, 1, 1, null,
                        baseFrame.Header.SampledAtMs - 200, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            gcdUnderHypercharge = gcdHandler(hyperPendingFrame, emptyCtx);

            var wildfireSubmittedFrame = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(2, new(1, 2), null, new("wildfire"), Wildfire, 1, DummyId, null,
                        baseFrame.Header.SampledAtMs - 200, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            ogcdUnderWildfire = ogcdHandler(wildfireSubmittedFrame, emptyCtx);
        }));
        Assert.Equal(ResolverOutcome.NoDecision, gcdUnderHypercharge.Outcome);
        Assert.Equal(ResolverOutcome.Execute, ogcdUnderWildfire.Outcome);
        Assert.Equal("hypercharge", ogcdUnderWildfire.Intent.ActionKey.Value);

        // 2. Reassemble submitted without Reassembled status -> blocks FillerRule, ComboSaveRule, SpreadRule, and Bioblaster.
        world.SetEntities(Pack());
        world.PutOnRecast(AirAnchor, 30_000);
        world.PutOnRecast(ChainSaw, 30_000);
        world.PutOnRecast(Drill, DrillRecastMs * 2);
        ResolverResult aoeGcdUnderReassemble = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var reassembleEntry = new ExecutionHistoryEntry(3, new(1, 3), null, new("reassemble"), Reassemble, 1, 1, null,
                frame.Header.SampledAtMs - 200, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var aoeFrame = frame with
            {
                ExecutionWindow = OpenMachinistWindow(),
                ExecutionHistory = new ExecutionHistory(new[] { reassembleEntry })
            };
            aoeGcdUnderReassemble = gcdHandler(aoeFrame, emptyCtx);
        }));
        Assert.Equal(ResolverOutcome.NoDecision, aoeGcdUnderReassemble.Outcome);

        world.SetEntities(new[] { PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 3)) });
        ResolverResult singleFillerUnderReassemble = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var reassembleEntry = new ExecutionHistoryEntry(3, new(1, 3), null, new("reassemble"), Reassemble, 1, 1, null,
                frame.Header.SampledAtMs - 200, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var singleFrame = frame with
            {
                ExecutionWindow = OpenMachinistWindow(),
                ExecutionHistory = new ExecutionHistory(new[] { reassembleEntry })
            };
            singleFillerUnderReassemble = gcdHandler(singleFrame, emptyCtx);
        }));
        Assert.Equal(ResolverOutcome.NoDecision, singleFillerUnderReassemble.Outcome);

        // 3. Flamethrower starting (ExecutionHistory before status lands) -> ChannelGuard stops both GCD and oGCD lanes.
        ResolverResult gcdFlamethrowerStart = ResolverResult.NoDecision;
        ResolverResult ogcdFlamethrowerStart = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var flameFrame = frame with
            {
                ExecutionWindow = OpenMachinistWindow(),
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(4, new(1, 4), null, new("flamethrower"), Flamethrower, 1, 1, null,
                        frame.Header.SampledAtMs - 200, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            gcdFlamethrowerStart = gcdHandler(flameFrame, emptyCtx);
            ogcdFlamethrowerStart = ogcdHandler(flameFrame, emptyCtx);
        }));
        Assert.Equal(ResolverOutcome.StopLane, gcdFlamethrowerStart.Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcdFlamethrowerStart.Outcome);

        // 4. Last Overheated stack (Stacks=1) with recent BlazingShot submitted -> does not over-queue a 6th BlazingShot.
        world.SetEntities(new[] { PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 3)) });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge(0, 0, true, false, 1_500, 0, 0)
        });
        world.SetStatuses(new[]
        {
            new StatusSnapshot(SimulatedPlayer.Default.ObjectId, OverheatedStatus, SimulatedPlayer.Default.ObjectId, 1_500, 1)
        });
        ResolverResult sixthBlazingDecision = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var lastStackFrame = frame with
            {
                ExecutionWindow = OpenMachinistWindow(),
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(5, new(1, 5), null, new("blazing-shot"), BlazingShot, 1, DummyId, null,
                        frame.Header.SampledAtMs - 200, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            sixthBlazingDecision = gcdHandler(lastStackFrame, emptyCtx);
        }));
        Assert.NotEqual("blazing-shot", sixthBlazingDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void UtilInterruptCommandFiresHeadGrazeOnInterruptibleTargetAndRejectsNonInterruptible()
    {
        var frozen = LoadFrozenMachinistRotation();
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = new SimulatedCombatWorld();
        Seed(world, MaxLevel);
        world.Declare(SimulatedActionSpec.Ogcd(7551, recastMs: 30_000, rangeYalms: 25f) with { Level = 24 });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        var castingEnemy = EnemyEntity(DummyId, new Vector3(0, 0, 3)).Snapshot with
        {
            InCombat = true,
            IsCasting = true,
            IsCastInterruptible = true,
            CastActionId = 1000,
            CastRemainingMs = 2_000,
        };
        world.SetEntities(new[] { PlayerEntity(), new SimEntity(castingEnemy, "Casting Enemy") });

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult defaultOgcd = ResolverResult.NoDecision;
        NamedCommandResult commandOk = NamedCommandResult.Rejected;
        NamedCommandResult commandRejected = NamedCommandResult.Rejected;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            defaultOgcd = ogcdHandler(framed, new ResolverContext(1, default));

            commandOk = frozen.CommandHandlers["util.interrupt"](framed, new NamedCommandContext(1, default));
            var nonInterruptible = framed with
            {
                Entities = new[]
                {
                    framed.Entities.Span[0],
                    framed.Entities.Span[1] with { IsCastInterruptible = false },
                },
            };
            commandRejected = frozen.CommandHandlers["util.interrupt"](nonInterruptible, new NamedCommandContext(1, default));
        }));

        Assert.NotEqual("head-graze", defaultOgcd.Intent.ActionKey.Value);

        Assert.Equal(NamedCommandOutcome.Execute, commandOk.Outcome);
        Assert.Equal("head-graze", commandOk.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(DummyId), commandOk.Intent.Target);

        Assert.Equal(NamedCommandOutcome.Rejected, commandRejected.Outcome);
    }

    [Fact]
    public void BioblasterSkipsDyingDungeonTrashPackUpToThirtyFivePercentHp()
    {
        var frozen = LoadFrozenMachinistRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];

        var world = new SimulatedCombatWorld();
        Seed(world, MaxLevel);
        world.PutOnRecast(SplitShot, BaseGcdMs);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = false, InCombat = true, CombatElapsedMs = 15_000 });
        world.SetEntities(new[]
        {
            PlayerEntity(),
            TrashEnemy(DummyId, new Vector3(0, 0, 3), hp: 33_000, maxHp: 100_000),
            TrashEnemy(DummyId + 1, new Vector3(1, 0, 3), hp: 33_000, maxHp: 100_000),
            TrashEnemy(DummyId + 2, new Vector3(-1, 0, 3), hp: 33_000, maxHp: 100_000),
        });
        world.PutOnRecast(AirAnchor, 0);
        world.PutOnRecast(ChainSaw, 0);
        world.PutOnRecast(Drill, DrillRecastMs + 5_000);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult saveResult = ResolverResult.NoDecision;
        ResolverResult spendResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            saveResult = gcdHandler(framed, new ResolverContext(1, default));

            var spendCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
            {
                ["dungeon-save-burst"] = SettingValue.FromBool(false),
            });
            spendResult = gcdHandler(framed, spendCtx);
        }));

        Assert.Equal(ResolverOutcome.Execute, saveResult.Outcome);
        Assert.Equal("scattergun", saveResult.Intent.ActionKey.Value);

        Assert.Equal(ResolverOutcome.Execute, spendResult.Outcome);
        Assert.Equal("bioblaster", spendResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level94LastChargeDrillYieldsToImminentWildfireWithoutOvercapWhenSolo()
    {
        var frozen = LoadFrozenMachinistRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];

        var world = new SimulatedCombatWorld();
        Seed(world, MaxLevel);
        world.PutOnRecast(SplitShot, BaseGcdMs);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 114_000 });
        world.PutOnRecast(AirAnchor, 0);
        world.PutOnRecast(ChainSaw, 0);
        world.PutOnRecast(Wildfire, BurstRecastMs - 6_000);
        world.PutOnRecast(Drill, DrillRecastMs + 2_000);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult result = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenMachinistWindow() };
            result = gcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("heated-split-shot", result.Intent.ActionKey.Value);
    }

    [Fact]
    public void UiDeclaresPresetsOverlayControlsAndKeepsWildfireBossOnlyPrivate()
    {
        var frozen = LoadFrozenMachinistRotation();
        Assert.NotNull(frozen.Ui);
        var ui = frozen.Ui!;

        Assert.Contains(ui.Presets, static p => p.Key == "preset.high_end");
        Assert.Contains(ui.Presets, static p => p.Key == "preset.dungeon");
        var controlsPane = Assert.Single(ui.Panes, static p => p.Key == "controls");
        Assert.DoesNotContain("auto-interrupt", controlsPane.ItemKeys);
        Assert.Contains("dungeon-save-burst", controlsPane.ItemKeys);
        Assert.Contains("potion", controlsPane.ItemKeys);
        Assert.DoesNotContain("wildfire-boss-only", ui.Panes.SelectMany(static p => p.ItemKeys));
        Assert.True(frozen.CommandHandlers.ContainsKey("util.interrupt"));
    }

    [Fact]
    public void PotionSettingIsOptInAndConsumesDexterityPotionInBurstWhenWeaveRoomAllows()
    {
        var defaultTrace = Run(20_000, enableBurst: true, prepare: static world =>
        {
            world.Declare(SimulatedPotions.Dexterity);
            world.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        });
        Assert.DoesNotContain(defaultTrace, static x => x.Id == SimulatedPotions.DexterityPotionItemId);

        var potionUsedInBurst = false;
        var medicatedApplied = false;
        var enabledTrace = Run(20_000, enableBurst: true, potion: true,
            prepare: static world =>
            {
                world.Declare(SimulatedPotions.Dexterity);
                world.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
            },
            inspect: world =>
            {
                medicatedApplied = world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out _);
            });
        potionUsedInBurst = enabledTrace.Any(static x => x.Id == SimulatedPotions.DexterityPotionItemId);
        Assert.True(potionUsedInBurst, "Expected Dexterity Potion to be consumed when potion=true.");
        Assert.True(medicatedApplied || enabledTrace.Count(static x => x.Id == SimulatedPotions.DexterityPotionItemId) == 1);
        Assert.Equal(1, enabledTrace.Count(static x => x.Id == SimulatedPotions.DexterityPotionItemId));

        // Direct weave-room check on loaded oGCD resolver: 600ms remaining blocks potion, 1200ms allows it.
        var frozen = LoadFrozenMachinistRotation();
        var ogcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key;
        var ogcdHandler = frozen.ResolverHandlers[ogcdKey];

        var sim = new SimulatedCombatWorld();
        Seed(sim);
        sim.Declare(SimulatedPotions.Dexterity);
        sim.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        sim.PutOnRecast(BarrelStabilizer, 0);
        sim.SetEncounter(sim.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
        });

        ResolverResult tightResult = ResolverResult.NoDecision;
        ResolverResult openResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var tightWindow = OpenMachinistWindow() with { GcdRemainingMs = 600 };
            tightResult = ogcdHandler(frame with { ExecutionWindow = tightWindow }, potionCtx);

            var openWindow = OpenMachinistWindow() with { GcdRemainingMs = 1_200 };
            openResult = ogcdHandler(frame with { ExecutionWindow = openWindow }, potionCtx);
        }));

        Assert.NotEqual("potion", tightResult.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, openResult.Outcome);
        Assert.Equal("potion", openResult.Intent.ActionKey.Value);
    }

    private static FrozenRotation LoadFrozenMachinistRotation()
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        var assemblyPath = Path.Combine(packageDir, "MachinistAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var asm = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = asm.GetTypes().Single(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static SimEntity TrashEnemy(ulong id, Vector3 position, uint hp, uint maxHp) => new(new EntitySnapshot(
        id, (uint)id, CombatEntityCategory.Hostile, position, 0.5f, 0,
        false, false, null, null, true, true, false, true, hp, maxHp, 0, 0, null, IsDummy: false) { IsBoss = false }, "Dungeon Trash");

    private static ExecutionWindow OpenMachinistWindow() => new(
        GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
        ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
        RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
        CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

    private sealed class EmptyCallbackContext : ICallbackContext
    {
        public long ExecutionEpoch => 1;
        public InvocationIdentity Invocation => default;
        public bool TryGetSetting(string key, out SettingValue value)
        {
            value = default;
            return false;
        }
    }

    private sealed class MachinistReachabilitySpyFrame(CombatFrame inner, Func<ActionCatalogKey, ulong, bool?> reachability) : ICombatFrame
    {
        public CombatFrameHeader Header => inner.Header;
        public PlayerSnapshot Player => inner.Player;
        public CurrentTargetSnapshot CurrentTarget => inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => inner.Party;
        public ReadOnlyMemory<EntitySnapshot> Entities => inner.Entities;
        public ReadOnlyMemory<StatusSnapshot> Statuses => inner.Statuses;
        public JobGaugePayload? JobGauge => inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => inner.ActionStates;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => reachability(action, targetObjectId);
        public EncounterSnapshot Encounter => inner.Encounter;
        public ExecutionWindow ExecutionWindow => inner.ExecutionWindow;
        public CombatEventBatch Events => inner.Events;
        public ExecutionHistory ExecutionHistory => inner.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => inner.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => inner.TargetMemory;
        public ActionStateIndex ActionIndex => inner.ActionIndex;
        public StatusIndex StatusIndex => inner.StatusIndex;
        public EntityIndex EntityIndex => inner.EntityIndex;
        public EnemyListSnapshot EnemyList => inner.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => inner.BlockedTargets;
        public AoeTargetingDecision AoeTargeting => inner.AoeTargeting;
        public bool AutoMitigationEnabled => inner.AutoMitigationEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
        public bool IsProactiveAttack => ((ICombatFrame)inner).IsProactiveAttack;
    }

    private static (long Ms, uint Id, SimulatedActionKind Kind)[] Run(
        int durationMs, bool enableBurst, byte level = MaxLevel, bool hasGauge = true,
        Action<SimulatedCombatWorld>? prepare = null, bool enableAoe = true,
        Action<SimulatedCombatWorld, int>? onFrame = null, Action<SimulatedCombatWorld>? inspect = null,
        RecordingPluginLog? probeLog = null, int stepMs = 100, Action<TargetSelectorSettings>? targeting = null,
        Action<SimulatedCombatWorld, uint>? onAction = null, IMemApiTargetOutline? outline = null,
        string robotBattery = "auto", bool wildfireBossOnly = false,
        int? secondWindHp = null, bool schedulerEnabled = true,
        TimelineSchedule? timeline = null, PartyMemberSnapshot[]? party = null,
        bool potion = false)
    {
        var world = new SimulatedCombatWorld();
        Seed(world, level, hasGauge);
        if (party is not null)
            world.SetParty(party);
        prepare?.Invoke(world);
        using var directory = new TemporaryDirectory();
        using var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            if (outline is not null)
                overrides.AddSingleton(outline);
            if (timeline is not null)
            {
                for (var i = overrides.Count - 1; i >= 0; i--)
                {
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                }

                overrides.AddSingleton<ICombatTimeline>(new StaticCombatTimeline(timeline));
            }
        });
        try
        {
            var config = App.Resolve<Configuration>();
            config.CombatRoutine.SecondWindHpThresholdPercent = secondWindHp;
            if (probeLog is not null)
            {
                config.Probe.Enabled = true;
                config.CombatRoutine.VerboseLog = true;
                CoreLogger.SetDalamudLog(probeLog.Log);
            }

            var targetSettings = App.Resolve<Configuration>().TargetSelector;
            // 模拟器会加载其他用例留下的设置；在第一帧前归零，避免它们改掉本用例的起始目标。
            targetSettings.Enabled = false;
            targetSettings.PrioritizeAttackMarkers = false;
            targetSettings.KeepCurrentTarget = false;
            targetSettings.ExcludeTrainingDummies = false;
            targetSettings.Priority = TargetSelectorPriority.Nearest;

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = enableBurst;
            combat.IsAoeEnabled = enableAoe;
            // 先触发首帧在空临时目录上消耗掉一次性 _autoLoaded，再直接加载构建产物单包。
            host.MockFramework.TriggerFrame();

            var manager = App.Resolve<RotationManager>();
            var root = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
            manager.ReloadAll([root]);
            Assert.True(manager.SelectRotationByKey(RotationKey));
            host.MockFramework.TriggerFrame();
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetSetting("wildfire-boss-only", SettingValue.FromBool(wildfireBossOnly)));
            Assert.True(ui.SetControl("robot-battery", SettingValue.FromOptionKey(robotBattery)));
            Assert.True(ui.SetControl("potion", SettingValue.FromBool(potion)));
            ui.PublishFrame();
            targeting?.Invoke(targetSettings);
            combat.IsEnabled = schedulerEnabled;

            var trace = new List<(long, uint, SimulatedActionKind)>();
            int recorded = 0;
            var hasPending = false;
            var canFastForward = onFrame is null && outline is null && probeLog is null && targeting is null
                && timeline is null && schedulerEnabled;
            for (var elapsed = 0; elapsed < durationMs;)
            {
                onFrame?.Invoke(world, elapsed);
                RecordAction();
                var advance = stepMs;
                if (canFastForward && !hasPending && world.Encounter.CountdownRemainingMs is null && world.AnimationLock > stepMs)
                {
                    var lockSteps = (int)MathF.Ceiling(world.AnimationLock / stepMs);
                    advance = Math.Min(lockSteps * stepMs, durationMs - elapsed);
                }
                world.Advance(advance);
                elapsed += advance;
                var hadPending = hasPending;
                var beforeRequests = world.ActionRequests;
                var beforeTarget = world.CurrentTargetObjectId;
                host.MockFramework.TriggerFrame();
                RecordAction();
                if (hadPending
                    || world.ActionRequests != beforeRequests
                    || world.LastFailureActionId != 0
                    || world.CurrentTargetObjectId != beforeTarget
                    || outline is not null
                    || probeLog is not null)
                {
                    host.MockFramework.TriggerFrame();
                    RecordAction();
                    hasPending = HasSubmittedAttempt(combat.Snapshot.Attempts);
                }
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts, x => x.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            inspect?.Invoke(world);
            world.SetCurrentTarget(null);
            world.SetEntities([PlayerEntity()]);
            for (var i = 0; i < 20; i++)
            {
                world.Advance(200);
                host.MockFramework.TriggerFrame();
            }
            Assert.Equal(recorded, world.ActionRequests);
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            ui.SetSetting("wildfire-boss-only", SettingValue.FromBool(false));
            config.CombatRoutine.SecondWindHpThresholdPercent = null;
            ui.SetControl("robot-battery", SettingValue.FromOptionKey("auto"));
            ui.SetControl("potion", SettingValue.FromBool(false));
            return trace.ToArray();

            void RecordAction()
            {
                if (world.ActionRequests == recorded)
                    return;
                Assert.Equal(recorded + 1, world.ActionRequests);
                recorded = world.ActionRequests;
                var actionId = world.LastSuccessfulActionId;
                Assert.True(world.IsDeclared(actionId, out var kind));
                trace.Add((world.MonotonicTimeMs, actionId, kind));
                onAction?.Invoke(world, actionId);
            }
        }
        finally
        {
            core.Dispose();
        }
    }

    private static bool HasSubmittedAttempt(IReadOnlyList<ActionAttempt> attempts)
    {
        for (var i = attempts.Count - 1; i >= 0; i--)
        {
            if (attempts[i].State == ActionAttemptState.Submitted)
                return true;
        }
        return false;
    }

    // 捕获宿主交给游戏适配器的目标，以验证描边跟随实际提交并按时撤下。
    private sealed class RecordingTargetOutline : IMemApiTargetOutline
    {
        public Vector2? MarkerPosition => null;
        public ulong? TargetId { get; private set; }
        public void Update((ulong ObjectId, uint DataId)? target) => TargetId = target?.ObjectId;
    }

    private static void Seed(SimulatedCombatWorld world, byte level = MaxLevel, bool hasGauge = true)
    {
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Machinist, Level = MaxLevel, Role = JobRole.RangedDps });
        if (level != MaxLevel)
            world.SetEncounter(world.Encounter with { IsLevelSynced = true, SyncedLevel = level });
        world.SetCurrentTarget(DummyId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, DummyId, CombatEntityCategory.Hostile);
        world.SetEntities([PlayerEntity(), new(new EntitySnapshot(DummyId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3),
            1, 0, false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Training Dummy")]);
        if (hasGauge)
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = default(MachinistGauge) });
        world.DeclareRange(JobCatalog.For(JobId.Machinist)!.World.ActionsForLevel(level));
        world.PutOnRecast(SplitShot, 0);
    }

    private static void PrepareCountdown(SimulatedCombatWorld world, int remainingMs)
    {
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = remainingMs });
        world.PutOnRecast(SplitShot, BaseGcdMs);
    }

    private static SimEntity PlayerEntity() => new(new EntitySnapshot(SimulatedPlayer.Default.ObjectId, 0,
        CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0, false, false, null, null,
        true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer");

    private static SimEntity EnemyEntity(ulong id, Vector3 position) => new(new EntitySnapshot(id, (uint)id,
        CombatEntityCategory.Hostile, position, 0.5f, 0, false, false, null, null,
        true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Training Dummy");

    private static SimEntity[] Pack(int count = 3)
        => [PlayerEntity(), .. Enumerable.Range(0, count).Select(i =>
            EnemyEntity(DummyId + (ulong)i, new Vector3(i % 2, 0, 3 + i * 0.2f)))];

    /// <summary>无头跑道没有 ImGui 焦点或键盘事件。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }

    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }
}
