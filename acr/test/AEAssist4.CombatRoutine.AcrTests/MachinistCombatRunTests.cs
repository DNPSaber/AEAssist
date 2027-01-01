using System.Numerics;
using System.Reflection;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Bard;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using static AEAssist4.Jobs.Machinist.MachinistJobFacts;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过生产包加载、决策、提交与确认验收机工的单体、AoE循环和等级同步。</summary>
[Collection("CoreLogger Dalamud sink")]
public sealed partial class MachinistCombatRunTests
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

    [Theory]
    [InlineData(true, BlazingShot)]
    [InlineData(false, FullMetalField)]
    public void ProactiveAttackUsesResidualResourcesWithoutOpeningAnotherBurst(bool overheated, uint first)
    {
        var trace = Run(900, true, proactiveAttack: true, potion: true, prepare: world =>
        {
            var enemy = EnemyEntity(DummyId, new(0, 0, 3));
            world.SetEntities([PlayerEntity(), enemy with { Snapshot = enemy.Snapshot with { IsBoss = true, IsDummy = false } }]);
            world.Declare(SimulatedPotions.Dexterity);
            world.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
            world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, DutyState = DutyState.InProgress });
            world.PutOnRecast(SplitShot, BaseGcdMs);
            if (overheated)
            {
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { IsOverheated = true, OverheatRemainingMs = OverheatDurationMs }
                });
            }
            else
            {
                var player = SimulatedPlayer.Default.ObjectId;
                world.SetStatuses([new StatusSnapshot(player, FullMetalMachinist, player, 2_000, 0)]);
            }
        });
        Assert.Equal(first, Assert.Single(trace, x => x.Kind == SimulatedActionKind.Gcd).Id);
        Assert.DoesNotContain(trace, x => x.Id is BarrelStabilizer or Wildfire or Reassemble or SimulatedPotions.DexterityPotionItemId);
    }

    private static void SetupProactivePackWorld(SimulatedCombatWorld world, bool isLevel18)
    {
        world.SetHeader(70, 1);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, DutyState = DutyState.InProgress });
        world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new(-6, 0, 0)), EnemyEntity(11, new(0, 0, 8)),
            EnemyEntity(12, new(3, 0, 9)), EnemyEntity(13, new(-3, 0, 9))]);
        world.PutOnRecast(SplitShot, BaseGcdMs);
        if (isLevel18)
            world.PutOnRecast(HotShot, 0);
    }

    [Fact]
    public void ProactiveAttackUsesTheSelectedEnemyWhenAnotherPackHasBetterCoverage()
    {
        var trace = Run(1_000, enableBurst: true, level: 18, proactiveAttack: true,
            prepare: world => SetupProactivePackWorld(world, isLevel18: true),
            inspect: world =>
            {
                Assert.Equal(DummyId, world.CurrentTargetObjectId);
                var snapshot = App.Resolve<ICombatRoutineService>().Snapshot;
                Assert.Equal(DummyId, Assert.Single(snapshot.Attempts, x => x.ActualId == SplitShot).TargetObjectId);
            });
        Assert.Equal(SplitShot, Assert.Single(trace, x => x.Kind == SimulatedActionKind.Gcd).Id);
    }

    // 脱战主动攻击下，即使宿主帧携带指向另一只怪的 AoE 建议，也不得越过主目标导致宿主过滤卡住首发。
    [Fact]
    public void ProactiveAttackFallsBackToCurrentTargetWhenAoeTargetingSuggestsAnotherEnemy()
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var entries = rotation.ActionCatalog.Entries;
            var spreadKey = entries.Single(e => e.CanonicalId == SpreadShot).Key;
            var anchorKey = entries.Single(e => e.CanonicalId == HotShot).Key;
            var states = BuildAvailableStates(entries, id => id is SpreadShot or HotShot or SplitShot);

            var frame = SingleTargetFrame(1_000, 0, states, 0, gcdCycle: 1) with
            {
                Encounter = default(EncounterSnapshot) with { InCombat = false, DutyState = DutyState.InProgress },
                Entities = new[]
                {
                    EnemyEntity(DummyId, new(-6, 0, 0)).Snapshot,
                    EnemyEntity(11, new(0, 0, 8)).Snapshot,
                    EnemyEntity(12, new(2, 0, 9)).Snapshot,
                    EnemyEntity(13, new(-2, 0, 9)).Snapshot
                },
                AoeTargeting = new AoeTargetingDecision(11, spreadKey, 500, 3),
            };

            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(anchorKey, result.Intent.ActionKey);
            Assert.Equal(ActionTargetKind.CurrentTarget, result.Intent.Target.Kind);
        });

        // 满级副本开启自动选敌 + 主动攻击，另一堆怪 AoE 覆盖更优时仍立即打当前主目标。
        var trace = Run(1_000, enableBurst: true, proactiveAttack: true,
            prepare: world => SetupProactivePackWorld(world, isLevel18: false),
            targeting: settings => settings.Enabled = true,
            inspect: world =>
            {
                Assert.Equal(DummyId, world.CurrentTargetObjectId);
                var snapshot = App.Resolve<ICombatRoutineService>().Snapshot;
                Assert.Equal(DummyId, Assert.Single(snapshot.Attempts, x => x.ActualId == AirAnchor).TargetObjectId);
            });
        Assert.Equal(AirAnchor, Assert.Single(trace, x => x.Kind == SimulatedActionKind.Gcd).Id);
    }

    // 热病停手期间零提交，热病结束后立即恢复首拍且不丢循环状态。
    [Fact]
    public void WorldHintsPyreticSuppressesRotationAndResumesCleanly()
    {
        var specialModeType = 0;
        var specialModeIn = float.MaxValue;
        var trace = Run(14_000, enableBurst: true, prepare: world =>
        {
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsPvp = false });
        }, onFrame: (_, elapsed) =>
        {
            if (elapsed is >= 4_000 and < 7_000)
            {
                specialModeType = 1; // Pyretic
                specialModeIn = 0.2f;
            }
            else
            {
                specialModeType = 0;
                specialModeIn = float.MaxValue;
            }
        }, worldHintsHooks: new WorldHintsHooks(() => specialModeType, () => specialModeIn, () => float.MaxValue));

        Assert.Contains(trace, x => x.Ms < 4_000 && x.Kind == SimulatedActionKind.Gcd);
        Assert.DoesNotContain(trace, x => x.Ms is >= 4_100 and < 7_000);
        var resumed = trace.First(x => x.Ms >= 7_000 && x.Kind == SimulatedActionKind.Gcd);
        Assert.InRange(resumed.Ms, 7_000, 7_300);
    }

    private static void PrepareWildfireOnlyWeave(SimulatedCombatWorld world, bool inDuty = false)
    {
        if (inDuty)
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsPvp = false });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge { Heat = HeatCost }
        });
        // 只保留野火、超荷、亲疏自行与基础填充，确保第 1 个普通战技后即进入野火双插窗。
        foreach (var action in new[] { AirAnchor, Drill, ChainSaw, BarrelStabilizer, Reassemble })
            world.PutOnRecast(action, 0);
        world.PutOnRecast(GaussRound, ChargeShotRecastMs);
        world.PutOnRecast(Ricochet, ChargeShotRecastMs);
        world.PutOnRecast(SplitShot, BaseGcdMs);
    }

    private static (long Ms, uint Id, SimulatedActionKind Kind)[] AssertSixWildfireHitsWithAntiKb(
        (long Ms, uint Id, SimulatedActionKind Kind)[] trace,
        int stepMs,
        out (long Ms, uint Id, SimulatedActionKind Kind) armsLength,
        out (long Ms, uint Id, SimulatedActionKind Kind) wildfire,
        out (long Ms, uint Id, SimulatedActionKind Kind) hypercharge)
    {
        armsLength = Assert.Single(trace, x => x.Id == ArmsLength);
        wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        hypercharge = trace.First(x => x.Id == Hypercharge);
        Assert.True(wildfire.Ms < hypercharge.Ms, $"Expected Wildfire ({wildfire.Ms}) before Hypercharge ({hypercharge.Ms}).");

        var wfMs = wildfire.Ms;
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        var preceding = gcds.Last(x => x.Ms < wfMs);
        var hits = gcds.Where(x => x.Ms > wfMs).Take(6).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.InRange(hits[0].Ms - preceding.Ms, BaseGcdMs - stepMs, BaseGcdMs + stepMs);
        Assert.True(hits[5].Ms - wfMs < WildfireDurationMs,
            $"KB={armsLength.Ms}, WF={wfMs}, HC={hypercharge.Ms}, 6th={hits[5].Ms}, end={wfMs + WildfireDurationMs}");
        return hits;
    }

    // 击退提示分别在野火前、野火后到达，亲疏自行必须及时生效且只放一次。
    [Theory]
    [InlineData(100, 2_500, false, 16)]
    [InlineData(800, 3_300, false, 16)]
    [InlineData(1_000, 3_500, false, 16)]
    [InlineData(1_250, 3_750, true, 16)]
    [InlineData(1_250, 3_750, true, 33)]
    [InlineData(1_250, 3_750, true, 100)]
    [InlineData(1_250, 3_750, true, 16, 450)]
    [InlineData(1_250, 3_750, true, 16, 550)]
    [InlineData(1_250, 3_750, true, 16, 650)]
    [InlineData(1_250, 3_750, true, 18, 620)]
    public void WorldHintsAutoAntiKnockbackWeavesAroundWildfireWithoutStalling(
        int hintMs, int knockbackMs, bool betweenActions, int stepMs, int? lockMs = null)
    {
        var trace = RunWildfireWithKnockbackHint(hintMs, knockbackMs, stepMs, lockMs);
        var hits = AssertSixWildfireHitsWithAntiKb(trace, stepMs, out var armsLength, out var wildfire, out var hypercharge);
        if (betweenActions)
            Assert.Equal(5, hits.Count(x => x.Id == BlazingShot));
        Assert.InRange(armsLength.Ms, (long)hintMs, knockbackMs - 1L);
        Assert.True((armsLength.Ms > wildfire.Ms) == betweenActions && armsLength.Ms < hypercharge.Ms,
            $"KB={armsLength.Ms}, WF={wildfire.Ms}, HC={hypercharge.Ms}");
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"KB={armsLength.Ms}, WF={wildfire.Ms}, HC={hypercharge.Ms}, first={hits[0].Ms}, sixth={hits[5].Ms}, end={wildfire.Ms + WildfireDurationMs}");
    }

    // 长锁下野火已提交才收到击退提示。第二插须让给亲疏自行，跨拍后仍要立即接上超荷和五发烈焰弹。
    // 此处首插至少 720 ms，第二插还需 780 ms。普通战技到第五发烈焰弹又需 2,500 + 4 × 1,500 ms，
    // 合计至少 10 秒，不能保证第六发赶在野火结束前。默认锁和短锁仍由上面的六发断言覆盖。
    [Theory]
    [InlineData(720)]
    [InlineData(750)]
    [InlineData(780)]
    public void LateKnockbackTakesSecondWeaveWithoutStallingLongLockWildfire(int lockMs)
    {
        const int hintMs = 1_250, knockbackMs = 3_750, stepMs = 16;
        var trace = RunWildfireWithKnockbackHint(hintMs, knockbackMs, stepMs, lockMs);
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var armsLength = Assert.Single(trace, x => x.Id == ArmsLength);
        var hypercharge = trace.First(x => x.Id == Hypercharge);
        Assert.True(wildfire.Ms < hintMs);
        Assert.InRange(armsLength.Ms, (long)hintMs, knockbackMs - 1L);

        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        var preceding = gcds.Last(x => x.Ms < wildfire.Ms);
        var hits = gcds.Where(x => x.Ms > wildfire.Ms).Take(6).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.True(armsLength.Ms < hits[0].Ms && hits[0].Ms < hypercharge.Ms && hypercharge.Ms < hits[1].Ms);
        Assert.InRange(hits[0].Ms - preceding.Ms, BaseGcdMs - stepMs, BaseGcdMs + stepMs);
        Assert.True(hits[4].Ms - wildfire.Ms < WildfireDurationMs);
        for (var i = 1; i < hits.Length; i++)
        {
            Assert.Equal(BlazingShot, hits[i].Id);
            var recastMs = i == 1 ? BaseGcdMs : BlazingGcdMs;
            Assert.InRange(hits[i].Ms - hits[i - 1].Ms, recastMs - stepMs, recastMs + stepMs);
        }
    }

    private static (long Ms, uint Id, SimulatedActionKind Kind)[] RunWildfireWithKnockbackHint(
        int hintMs, int knockbackMs, int stepMs, int? lockMs)
    {
        var kbIn = float.MaxValue;
        return Run(22_000, enableBurst: true, stepMs: stepMs, autoAntiKnockback: true,
            prepare: world =>
            {
                world.SetDefaultAnimationLockMs(lockMs);
                PrepareWildfireOnlyWeave(world, inDuty: true);
            },
            onFrame: (_, elapsed) =>
            {
                kbIn = elapsed >= hintMs && elapsed < knockbackMs ? (knockbackMs - elapsed) / 1000f : float.MaxValue;
            },
            worldHintsHooks: new WorldHintsHooks(() => 0, () => float.MaxValue, () => kbIn));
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
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void DutyTargetingOutlinesTheSeparateAoeTargetAndOnlyResortsTheHardTargetWhenEnabled(bool autoSelect, bool highEnd)
    {
        var outline = new RecordingTargetOutline();
        var trace = Run(4_600, enableBurst: false, level: 18, prepare: world =>
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsHighEndDuty = highEnd });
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
            if (!autoSelect || highEnd || elapsed <= 800 || elapsed >= 1_000)
                Assert.Equal(autoSelect && !highEnd && elapsed >= 1_000 ? 14UL : 10UL, world.CurrentTargetObjectId);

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

    [Theory]
    [InlineData(499)]
    [InlineData(0)]
    public void WildfireDoesNotDisplaceAReadyOrImminentWeapon(int remainingMs)
    {
        const int stepMs = 16;
        var trace = Run(12_000, true, stepMs: stepMs, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = 50 }
            });
            world.PutOnRecast(SplitShot, BaseGcdMs - remainingMs);
            world.PutOnRecast(BarrelStabilizer, 0);
            world.PutOnRecast(Reassemble, 0);
        });
        Assert.Equal(AirAnchor, trace[0].Id);
        Assert.InRange(trace[0].Ms, remainingMs, remainingMs + stepMs);
        Assert.True(Assert.Single(trace, x => x.Id == Wildfire).Ms > trace[0].Ms);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(33)]
    [InlineData(100)]
    public void WildfireLeavesTimeForTheSixthHitWithoutDelayingTheFirstHeatShot(int stepMs)
    {
        var trace = Run(35_000, true, stepMs: stepMs);
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var hypercharge = trace.First(x => x.Ms > wildfire.Ms);
        Assert.Equal(Hypercharge, hypercharge.Id);
        var attacks = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        var preceding = attacks.Last(x => x.Ms < wildfire.Ms);
        var hits = attacks.Where(x => x.Ms > wildfire.Ms).Take(6).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.Equal(BlazingShot, hits[0].Id);
        Assert.InRange(hits[0].Ms - preceding.Ms, BaseGcdMs - stepMs, BaseGcdMs + stepMs);
        // 同一轮双插内推迟野火，给末发钻头的落地留时间，不能用推迟战技换取余量。
        Assert.InRange(hits[0].Ms - wildfire.Ms, 1_300, 1_800 + stepMs);
        Assert.True(hits[5].Ms - wildfire.Ms <= 9_300 + 6 * stepMs);
    }

    // 排队窗（499ms）、复唱归零（0/2500）与空闲（0/0）均不得由野火截胡首发战技。
    [Theory]
    [InlineData(499, 2_500)]
    [InlineData(0, 2_500)]
    [InlineData(0, 0)]
    public void WildfireDoesNotFireDuringQueuedReadyOrIdleGcdWindow(int remainingMs, int durationMs)
    {
        InMachinistRotation((rotation, gcdKey, ogcdKey) =>
        {
            var entries = rotation.ActionCatalog.Entries;
            var states = BuildAvailableStates(entries, id => id is Wildfire or Hypercharge or HotShot or SplitShot);
            var frame = SingleTargetFrame(1_500, remainingMs, states, HeatCost, gcdCycle: 12, gcdDurationMs: durationMs);
            Assert.True(frame.ExecutionWindow.CanSubmitGcd);

            var gcdResult = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, gcdResult.Outcome);
            Assert.Equal(AirAnchor, states.Single(s => s.ActionKey == gcdResult.Intent.ActionKey).ResolvedId);

            var ogcdResult = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.NoDecision, ogcdResult.Outcome);

            var paired = frame with
            {
                Statuses = new[] { new StatusSnapshot(DummyId, WildfireStatus, SimulatedPlayer.Default.ObjectId, 9_000, 1) }
            };
            rotation.OnUpdate(paired, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(paired, ogcdKey, 1).Outcome);
        });
    }

    [Fact]
    public void WildfireRecoversWhenAntiKnockbackTakesTheFirstWeaveSlot()
    {
        const int stepMs = 16;
        var requested = false;
        var trace = Run(22_000, enableBurst: true, stepMs: stepMs,
            prepare: world => PrepareWildfireOnlyWeave(world),
            onAction: (_, actionId) =>
            {
                if (!requested && actionId == HeatedSplitShot)
                {
                    requested = true;
                    var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
                    var dispatcher = App.Resolve<IBindingDispatcher>();
                    Assert.True(dispatcher.Dispatch(new Binding(BindingKind.Command, "util.anti_kb"), ui.SessionKey, "util.anti_kb").Accepted);
                }
            });

        var hits = AssertSixWildfireHitsWithAntiKb(trace, stepMs, out var armsLength, out var wildfire, out var hypercharge);
        Assert.True(armsLength.Ms < wildfire.Ms, $"Expected ArmsLength ({armsLength.Ms}) before Wildfire ({wildfire.Ms}).");
        var firstBlazing = hits.First(x => x.Id == BlazingShot);
        Assert.True(firstBlazing.Ms > hypercharge.Ms);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CountdownPreparesOneReassembleAndOpensAtZeroWithTheSecondInBurst(bool skipZeroFrame)
    {
        const int countdownMs = 15_000;
        const int stepMs = 100;
        var trace = Run(45_000, enableBurst: true, stepMs: stepMs, prepare: world => PrepareCountdown(world, countdownMs),
            onFrame: (world, elapsed) =>
            {
                // 真机可能从最后一个正数直接变为无倒计时，下一次推进到归零时还未收到进战标记。
                if (skipZeroFrame && elapsed == countdownMs - stepMs)
                    world.SetEncounter(world.Encounter with { CountdownRemainingMs = null });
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

    [Theory]
    [InlineData(3_000)]
    [InlineData(2_000)]
    [InlineData(1_400)]
    [InlineData(1_400, true)]
    [InlineData(1_100)]
    [InlineData(1_000)]
    [InlineData(500)]
    public void CancellingTheCountdownAfterPreparationDoesNotPull(int remainingMs, bool proactiveAttack = false)
    {
        var trace = Run(22_000, enableBurst: true, proactiveAttack: proactiveAttack, prepare: world => PrepareCountdown(world, 15_000),
            onFrame: (world, elapsed) =>
            {
                if (elapsed == 15_000 - remainingMs)
                    world.SetEncounter(world.Encounter with { CountdownRemainingMs = null });
            });
        Assert.Equal(Reassemble, Assert.Single(trace).Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void CancelledPullResumesWhenPlayerOrTargetEntersCombat(bool playerEngages, bool proactiveAttack = false)
    {
        var trace = Run(19_000, enableBurst: true, proactiveAttack: proactiveAttack, prepare: world => PrepareCountdown(world, 15_000),
            onFrame: (world, elapsed) =>
            {
                if (elapsed == 13_600)
                    world.SetEncounter(world.Encounter with { CountdownRemainingMs = null });
                if (elapsed != 14_500)
                    return;
                if (playerEngages)
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                else
                {
                    Assert.True(world.TryGetEntity(DummyId, out var target));
                    world.SetEntities([PlayerEntity(), target with { Snapshot = target.Snapshot with { InCombat = true } }]);
                }
            });
        Assert.Equal(Reassemble, Assert.Single(trace, action => action.Ms < 14_500).Id);
        Assert.InRange(trace.First(x => x.Kind == SimulatedActionKind.Gcd).Ms, 14_500, 14_700);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestartingACancelledCountdownCanPrepareAndPullAgain(bool proactiveAttack)
    {
        var trace = Run(33_000, enableBurst: true, proactiveAttack: proactiveAttack, prepare: world => PrepareCountdown(world, 15_000),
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEarlyEngagedTargetHandsTheCountdownBackToTheNormalRotation(bool proactiveAttack)
    {
        var trace = Run(20_000, enableBurst: true, proactiveAttack: proactiveAttack, prepare: world => PrepareCountdown(world, 15_000),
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

    [Theory]
    [InlineData(DutyState.InProgress, true)]
    [InlineData(DutyState.None, false)]
    public void CountdownWithoutTargetPreparesReassembleOnlyInsideAnActiveDuty(DutyState dutyState, bool expectReassemble)
    {
        const int countdownMs = 15_000;
        var trace = Run(20_000, enableBurst: true, stepMs: 100, prepare: world =>
        {
            PrepareCountdown(world, countdownMs);
            world.SetEncounter(world.Encounter with { DutyState = dutyState });
            world.SetCurrentTarget(null);
            world.SetEntities([PlayerEntity()]);
        }, onFrame: (world, elapsed) =>
        {
            if (elapsed == countdownMs - 1_000)
            {
                world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 3))]);
                world.SetCurrentTarget(DummyId);
            }
            if (elapsed == countdownMs)
                world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
        });

        Assert.Equal(expectReassemble, trace.Any(x => x.Ms < countdownMs && x.Id == Reassemble));
        if (expectReassemble)
            Assert.InRange(countdownMs - trace.First(x => x.Id == Reassemble).Ms, 4_000, 4_500);
        Assert.InRange(trace.First(x => x.Kind == SimulatedActionKind.Gcd).Ms, countdownMs, countdownMs + 100);
    }

    [Fact]
    public void CountdownWaitsForTransientReassembleLockThenPrepares()
    {
        const int countdownMs = 15_000;
        const int lockEndMs = 11_000;
        var trace = Run(20_000, enableBurst: true, stepMs: 100, prepare: world =>
        {
            PrepareCountdown(world, countdownMs);
            world.SetEncounter(world.Encounter with { DutyState = DutyState.InProgress });
        }, onFrame: (world, elapsed) =>
        {
            if (elapsed == 10_400)
                Assert.True(world.TryUseAction(Tactician, MemActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
            if (elapsed == countdownMs)
                world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
        });

        var prep = Assert.Single(trace, x => x.Ms < countdownMs && x.Id == Reassemble);
        Assert.InRange(prep.Ms, lockEndMs, countdownMs - 1);
        Assert.InRange(trace.First(x => x.Kind == SimulatedActionKind.Gcd).Ms, countdownMs, countdownMs + 100);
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
    public void ExpiringWildfireDoesNotSpendReassembleOnAnotherHypercharge()
    {
        var trace = Run(4_000, enableBurst: true, prepare: world =>
        {
            // 野火尾段残留时已整备，下一拍钻头可用：不得把整备浪费在二次超荷上。
            var player = SimulatedPlayer.Default.ObjectId;
            world.SetStatuses([
                new StatusSnapshot(DummyId, WildfireStatus, player, 430, 5),
                new StatusSnapshot(player, Reassembled, player, 4_500, 0),
            ]);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = 70 }
            });
            foreach (var action in new[] { AirAnchor, ChainSaw, Wildfire, BarrelStabilizer, Reassemble })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(SplitShot, BaseGcdMs - 1_600);
        });

        var firstGcd = trace.First(x => x.Kind == SimulatedActionKind.Gcd);
        Assert.Equal(Drill, firstGcd.Id);
        Assert.DoesNotContain(trace, x => x.Id == Hypercharge && x.Ms < firstGcd.Ms);
    }

    // 整备等待状态时保护下一发战技，失败、超时或手动消费后及时放行。
    [Fact]
    public void ReassemblePendingProtectionCoversStatusDelayWithoutStallingAfterRejectionOrManualConsume()
    {
        InMachinistRotation((rotation, gcdKey, ogcdKey) =>
        {
            var playerId = SimulatedPlayer.Default.ObjectId;
            var entries = rotation.ActionCatalog.Entries;
            var reassembleKey = entries.Single(e => e.CanonicalId == Reassemble).Key;
            var hyperchargeKey = entries.Single(e => e.CanonicalId == Hypercharge).Key;
            var scatterKey = entries.Single(e => e.CanonicalId == SpreadShot).Key;

            CombatFrame MakeFrame(long nowMs, long gcdCycle, int gcdRemMs, ulong targetId,
                StatusSnapshot[] statuses, ExecutionHistoryEntry[] history, bool pack = false)
            {
                var entities = pack
                    ? new[] { EnemyEntity(DummyId, new(0, 0, 3)).Snapshot, EnemyEntity(DummyId + 1, new(1, 0, 3.2f)).Snapshot, EnemyEntity(DummyId + 2, new(-1, 0, 3.4f)).Snapshot }
                    : new[] { EnemyEntity(DummyId, new(0, 0, 3)).Snapshot, EnemyEntity(DummyId + 1, new(1, 0, 5)).Snapshot };
                var states = BuildAvailableStates(entries,
                    id => id is Hypercharge or Reassemble or SpreadShot or SplitShot or Drill,
                    customize: state => state.CanonicalId == Drill
                        ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 5_000 }
                        : state.CanonicalId == Reassemble
                            ? state with { CurrentCharges = 1, MaximumCharges = 2 }
                            : state);
                return SingleTargetFrame(nowMs, gcdRemMs, states, 70, gcdCycle) with
                {
                    CurrentTarget = new CurrentTargetSnapshot(targetId),
                    Entities = entities,
                    Statuses = statuses,
                    ExecutionHistory = new ExecutionHistory(history)
                };
            }

            // 1. 整备被拒：不得触发延迟保护，超荷与霰弹枪均不被阻拦。
            var rejected = new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, reassembleKey, Reassemble,
                    playerId, playerId, null, 1_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted),
                new ExecutionHistoryEntry(2, new AttemptId(1, 1), null, reassembleKey, Reassemble,
                    playerId, playerId, null, 1_050, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.HostCancellation)
            };
            var f1 = MakeFrame(1_100, gcdCycle: 5, gcdRemMs: 1_800, DummyId, [], rejected, pack: true);
            rotation.OnUpdate(f1, 1);
            Assert.Equal(hyperchargeKey, rotation.Resolve(f1, ogcdKey, 1).Intent.ActionKey);
            var f1Gcd = MakeFrame(1_150, gcdCycle: 5, gcdRemMs: 200, DummyId, [], rejected, pack: true);
            rotation.OnUpdate(f1Gcd, 1);
            Assert.Equal(scatterKey, rotation.Resolve(f1Gcd, gcdKey, 1).Intent.ActionKey);

            var timedOut = new[]
            {
                new ExecutionHistoryEntry(3, new AttemptId(1, 2), null, reassembleKey, Reassemble,
                    playerId, playerId, null, 1_200, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted),
                new ExecutionHistoryEntry(4, new AttemptId(1, 2), null, reassembleKey, Reassemble,
                    playerId, playerId, null, 1_550, ExecutionHistoryState.TimedOut, ExecutionEvidenceKind.HostTimeout)
            };
            var afterTimeout = MakeFrame(1_600, 5, 1_300, DummyId, [], timedOut, pack: true);
            rotation.OnUpdate(afterTimeout, 1);
            Assert.Equal(hyperchargeKey, rotation.Resolve(afterTimeout, ogcdKey, 1).Intent.ActionKey);

            // 2. 整备已确认但状态晚 2 帧到达：期间即使目标残留野火或切目标，也不得开超荷、连按整备或打霰弹枪。
            var confirmed = new[]
            {
                new ExecutionHistoryEntry(5, new AttemptId(1, 3), null, reassembleKey, Reassemble,
                    playerId, playerId, null, 2_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
                { EffectiveAtMs = 2_000 }
            };
            var wfLingering = new[] { new StatusSnapshot(DummyId, WildfireStatus, playerId, 1_500, 0) };
            var f2 = MakeFrame(2_100, gcdCycle: 6, gcdRemMs: 1_800, DummyId, wfLingering, confirmed, pack: true);
            rotation.OnUpdate(f2, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(f2, ogcdKey, 1).Outcome);

            // 双插期间切换目标，自身整备状态尚未到达仍须保护。
            var f3 = MakeFrame(2_200, gcdCycle: 6, gcdRemMs: 1_700, DummyId + 1, [], confirmed, pack: true);
            rotation.OnUpdate(f3, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(f3, ogcdKey, 1).Outcome);
            var f3Gcd = MakeFrame(2_250, gcdCycle: 6, gcdRemMs: 200, DummyId + 1, [], confirmed, pack: true);
            rotation.OnUpdate(f3Gcd, 1);
            Assert.NotEqual(scatterKey, rotation.Resolve(f3Gcd, gcdKey, 1).Intent.ActionKey);

            // 3. 整备状态到达后被手动战技立刻消费（下一帧状态消失且 GcdCycle 前进）：立刻解除保护，不滞留。
            var f4 = MakeFrame(2_300, gcdCycle: 6, gcdRemMs: 1_600, DummyId,
                [new StatusSnapshot(playerId, Reassembled, playerId, 4_700, 0)], confirmed);
            rotation.OnUpdate(f4, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(f4, ogcdKey, 1).Outcome);

            var f5 = MakeFrame(2_400, gcdCycle: 7, gcdRemMs: 1_900, DummyId, [], confirmed);
            rotation.OnUpdate(f5, 1);
            Assert.Equal(hyperchargeKey, rotation.Resolve(f5, ogcdKey, 1).Intent.ActionKey);

            // 同一 AttemptId 的迟到 Confirmed 以更高 Sequence 落入历史时，不得重新拉起已结算的整备保护。
            var lateConfirmed = new[]
            {
                confirmed[0],
                new ExecutionHistoryEntry(6, new AttemptId(1, 3), null, reassembleKey, Reassemble,
                    playerId, playerId, null, 2_450, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.Status)
                { EffectiveAtMs = 2_000 }
            };
            var f5LateConfirmed = MakeFrame(2_450, gcdCycle: 7, gcdRemMs: 1_850, DummyId, [], lateConfirmed);
            rotation.OnUpdate(f5LateConfirmed, 1);
            Assert.Equal(hyperchargeKey, rotation.Resolve(f5LateConfirmed, ogcdKey, 1).Intent.ActionKey);

            // 4. 整备状态临期过期（剩余 100ms < 下一发 GCD 1600ms）：不阻止超荷，也不重复补整备。
            var f6 = MakeFrame(3_000, gcdCycle: 8, gcdRemMs: 1_600, DummyId,
                [new StatusSnapshot(playerId, Reassembled, playerId, 100, 0)], confirmed);
            rotation.OnUpdate(f6, 1);
            Assert.Equal(hyperchargeKey, rotation.Resolve(f6, ogcdKey, 1).Intent.ActionKey);
        });
    }

    // 每次野火只保留一次优先配对机会；配对完成后残留野火必须回退到独立超荷判断（工具/连击/清层/安全续热）。
    [Theory]
    [InlineData(3_000L, 20_000L, (byte)1, 0u, 0u)]
    [InlineData(25_000L, 20_000L, (byte)1, HeatedSplitShot, 0u)]
    [InlineData(25_000L, 0L, (byte)3, 0u, DoubleCheck)]
    [InlineData(25_000L, 20_000L, (byte)1, 0u, Hypercharge)]
    public void WildfireOnlyGrantsOnePriorityHyperchargeAndRequiresStandaloneChecksAfterward(
        long anchorCdMs, long chargeCdMs, byte chargeCount, uint comboLastActionId, uint expectedAction)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var playerId = SimulatedPlayer.Default.ObjectId;
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or HotShot or SplitShot or SlugShot or GaussRound or Ricochet,
                customize: state =>
                {
                    long cd = state.CanonicalId switch
                    {
                        HotShot => anchorCdMs,
                        GaussRound or Ricochet => chargeCdMs,
                        _ => 0L
                    };
                    byte? charges = state.CanonicalId is GaussRound or Ricochet ? chargeCount : null;
                    byte? maxCharges = state.CanonicalId is GaussRound or Ricochet ? (byte)3 : null;
                    var usable = cd == 0 && (charges is null || charges > 0);
                    return state with
                    {
                        IsUsable = usable,
                        IsOffCooldown = cd == 0,
                        CooldownRemainingMs = cd,
                        CurrentCharges = charges,
                        MaximumCharges = maxCharges
                    };
                });

            var frame = SingleTargetFrame(9_500, 900, states, HeatCost, gcdCycle: 20);
            frame = frame with
            {
                Player = frame.Player with { Combo = new ComboSnapshot(comboLastActionId, comboLastActionId == 0 ? 0 : 5_000) },
                Statuses = new[] { new StatusSnapshot(DummyId, WildfireStatus, playerId, 1_500, 5) },
                ExecutionHistory = WildfireHistory(paired: true)
            };
            Assert.True(frame.ExecutionWindow.CanSubmitOgcd);

            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (expectedAction == 0)
            {
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            }
            else
            {
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal(expectedAction, states.Single(s => s.ActionKey == result.Intent.ActionKey).ResolvedId);
            }
        });
    }

    // 先超荷后野火、手动超荷、拒绝/超时保留机会、重复历史、切目标返回与死亡重置。
    [Fact]
    public void WildfirePairingHandlesOrderRejectionTargetSwapAndDeathReset()
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var playerId = SimulatedPlayer.Default.ObjectId;
            var entries = rotation.ActionCatalog.Entries;
            var wfKey = entries.Single(e => e.CanonicalId == Wildfire).Key;
            var hcKey = entries.Single(e => e.CanonicalId == Hypercharge).Key;
            var states = WildfirePairStates(entries);

            CombatFrame MakeFrame(long nowMs, ulong targetId, bool overheated, bool isDead,
                StatusSnapshot[] statuses, ExecutionHistoryEntry[] history, int gcdRemMs = 1_800)
            {
                var frame = SingleTargetFrame(nowMs, gcdRemMs, states, HeatCost, gcdCycle: 30);
                return frame with
                {
                    Player = frame.Player with { IsDead = isDead },
                    CurrentTarget = new CurrentTargetSnapshot(targetId),
                    Entities = new[] { EnemyEntity(DummyId, new(0, 0, 3)).Snapshot, EnemyEntity(DummyId + 1, new(1, 0, 4)).Snapshot },
                    Statuses = statuses,
                    ExecutionHistory = new ExecutionHistory(history),
                    JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                    {
                        Machinist = new MachinistGauge { Heat = HeatCost, IsOverheated = overheated }
                    }
                };
            }

            // 1. 先超荷后野火：野火确认时已处于过热态，过热结束后残留野火不得再走优先配对。
            ExecutionHistoryEntry[] wfFirst = [Confirmed(1, MachinistActions.Wildfire, DummyId, 1_000)];
            var fOverheated = MakeFrame(1_100, DummyId, overheated: true, isDead: false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 9_900, 0)], wfFirst);
            rotation.OnUpdate(fOverheated, 1);

            var fAfterOverheat = MakeFrame(9_000, DummyId, overheated: false, isDead: false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 2_000, 4)], wfFirst);
            rotation.OnUpdate(fAfterOverheat, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(fAfterOverheat, ogcdKey, 1).Outcome);

            // 2. 新一轮野火确认 -> 超荷被拒绝/超时：不得消耗配对机会，下一帧仍走优先配对。
            var wfSecond = new[]
            {
                new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, wfKey, Wildfire,
                    playerId, DummyId, null, 121_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
                { EffectiveAtMs = 121_000 },
                new ExecutionHistoryEntry(3, new AttemptId(1, 3), null, hcKey, Hypercharge,
                    playerId, playerId, null, 121_300, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.HostCancellation),
                new ExecutionHistoryEntry(4, new AttemptId(1, 4), null, hcKey, Hypercharge,
                    playerId, playerId, null, 121_500, ExecutionHistoryState.TimedOut, ExecutionEvidenceKind.HostTimeout)
            };
            var fRetry = MakeFrame(121_600, DummyId, overheated: false, isDead: false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 9_400, 0)], wfSecond);
            rotation.OnUpdate(fRetry, 1);
            Assert.Equal(hcKey, rotation.Resolve(fRetry, ogcdKey, 1).Intent.ActionKey);

            // 1.5s 防抖窗内短暂切到无野火目标时不得借兜底强开超荷；切回原目标后仍保持本次配对机会。
            var fSwapImmediate = MakeFrame(121_700, DummyId + 1, overheated: false, isDead: false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 9_300, 0)], wfSecond);
            rotation.OnUpdate(fSwapImmediate, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(fSwapImmediate, ogcdKey, 1).Outcome);

            var fSwapBackEarly = MakeFrame(121_800, DummyId, overheated: false, isDead: false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 9_200, 0)], wfSecond);
            rotation.OnUpdate(fSwapBackEarly, 1);
            Assert.Equal(hcKey, rotation.Resolve(fSwapBackEarly, ogcdKey, 1).Intent.ActionKey);

            // 3. 玩家手动超荷（无 ACR 超荷确认记录，仅量谱进入过热）消耗配对；
            //    之后切目标再切回，以及重复相同 AttemptId 的野火记录，均不得重新开启优先配对。
            var fManualOverheat = MakeFrame(122_000, DummyId, overheated: true, isDead: false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 9_000, 0)], wfSecond);
            rotation.OnUpdate(fManualOverheat, 1);

            var fSwapAway = MakeFrame(129_500, DummyId + 1, overheated: false, isDead: false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 1_500, 4)], wfSecond);
            rotation.OnUpdate(fSwapAway, 1);

            var wfDuplicate = new[]
            {
                wfSecond[0],
                new ExecutionHistoryEntry(5, new AttemptId(1, 2), null, wfKey, Wildfire,
                    playerId, DummyId, null, 129_600, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.Status)
                { EffectiveAtMs = 121_000 }
            };
            var fSwapBack = MakeFrame(129_700, DummyId, overheated: false, isDead: false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 1_300, 4)], wfDuplicate, gcdRemMs: 900);
            Assert.True(fSwapBack.ExecutionWindow.CanSubmitOgcd);
            rotation.OnUpdate(fSwapBack, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(fSwapBack, ogcdKey, 1).Outcome);

            // 再次切走，超过确认后 10 秒才切回。野火状态延迟消失，够打一发也不能重新配对。
            rotation.OnUpdate(MakeFrame(130_900, DummyId + 1, false, false, [], wfDuplicate), 1);
            var lateReturn = MakeFrame(131_100, DummyId, false, false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 1_100, null)], wfDuplicate, gcdRemMs: 900);
            Assert.True(lateReturn.ExecutionWindow.CanSubmitOgcd);
            rotation.OnUpdate(lateReturn, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(lateReturn, ogcdKey, 1).Outcome);

            // 4. 新野火待配对期间死亡后复活：旧野火记忆必须清空，不得残留强制超荷。
            var wfThird = new[]
            {
                new ExecutionHistoryEntry(6, new AttemptId(1, 5), null, wfKey, Wildfire,
                    playerId, DummyId, null, 241_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
                { EffectiveAtMs = 241_000 }
            };
            var fBeforeDeath = MakeFrame(241_200, DummyId, overheated: false, isDead: false, [], wfThird);
            rotation.OnUpdate(fBeforeDeath, 1);
            Assert.Equal(hcKey, rotation.Resolve(fBeforeDeath, ogcdKey, 1).Intent.ActionKey);

            var fDead = MakeFrame(241_500, DummyId, overheated: false, isDead: true, [], wfThird);
            rotation.OnUpdate(fDead, 1);

            var fRevived = MakeFrame(242_000, DummyId, overheated: false, isDead: false, [], wfThird);
            rotation.OnUpdate(fRevived, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(fRevived, ogcdKey, 1).Outcome);

            var residual = MakeFrame(242_100, DummyId, false, false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 8_900, 1)], wfThird);
            rotation.OnUpdate(residual, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(residual, ogcdKey, 1).Outcome);

            var delayed = MakeFrame(242_200, DummyId, false, false, [],
                [new ExecutionHistoryEntry(7, new AttemptId(1, 5), null, wfKey, Wildfire,
                    playerId, DummyId, null, 242_200, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.Status)
                    { EffectiveAtMs = 241_000 }]);
            rotation.OnUpdate(delayed, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(delayed, ogcdKey, 1).Outcome);

            var fresh = MakeFrame(361_200, DummyId, false, false,
                [new StatusSnapshot(DummyId, WildfireStatus, playerId, 9_800, 0)], wfThird);
            rotation.OnUpdate(fresh, 1);
            Assert.Equal(hcKey, rotation.Resolve(fresh, ogcdKey, 1).Intent.ActionKey);
        });
    }

    private static ActionStateSnapshot[] BuildAvailableStates(
        IReadOnlyList<ActionCatalogEntry> entries,
        Func<uint, bool> filter,
        Func<ActionStateSnapshot, ActionStateSnapshot>? customize = null) =>
        entries
            .Where(e => filter(e.CanonicalId))
            .Select(e =>
            {
                var state = default(ActionStateSnapshot) with
                {
                    ActionKey = e.Key,
                    Availability = Availability.Available,
                    CanonicalId = e.CanonicalId,
                    ResolvedId = UpgradeOf(e.CanonicalId),
                    IsUnlocked = true,
                    IsUsable = true,
                    IsOffCooldown = true,
                    CooldownRemainingMs = 0,
                };
                return customize is null ? state : customize(state);
            })
            .ToArray();

    // 空气锚在 3 秒后就绪，排除独立超荷，只允许野火优先配对。
    private static ActionStateSnapshot[] WildfirePairStates(IReadOnlyList<ActionCatalogEntry> entries) =>
        BuildAvailableStates(entries, id => id is Hypercharge or HeatBlast or HotShot or SplitShot,
            state => state.CanonicalId == HotShot
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 3_000 }
                : state);

    private static ExecutionHistoryEntry Confirmed(long sequence, ActionCatalogEntry action, ulong target, long atMs) =>
        new(sequence, new AttemptId(1, sequence), null, action.Key, action.CanonicalId,
            SimulatedPlayer.Default.ObjectId, target, null, atMs, ExecutionHistoryState.Confirmed,
            ExecutionEvidenceKind.ActionEffect) { EffectiveAtMs = atMs };

    private static ExecutionHistory WildfireHistory(bool paired)
    {
        var wildfire = Confirmed(1, MachinistActions.Wildfire, DummyId, 1_000);
        return new ExecutionHistory(paired
            ? new[] { wildfire, Confirmed(2, MachinistActions.Hypercharge, SimulatedPlayer.Default.ObjectId, 1_600) }
            : new[] { wildfire });
    }

    private static CombatFrame SingleTargetFrame(long nowMs, int gcdRemainingMs, ActionStateSnapshot[] states, byte heat,
        long gcdCycle = 10, long gcdDurationMs = BaseGcdMs) =>
        default(CombatFrame) with
        {
            Header = new(nowMs, 10, 1),
            Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = nowMs },
            Player = default(PlayerSnapshot) with
            {
                JobId = JobId.Machinist, IsDead = false, ObjectId = SimulatedPlayer.Default.ObjectId,
                Level = MaxLevel, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f,
                Combo = new ComboSnapshot(0, 0)
            },
            CurrentTarget = new CurrentTargetSnapshot(DummyId),
            Entities = new[] { EnemyEntity(DummyId, new(0, 0, 3)).Snapshot },
            ExecutionWindow = new CombatScheduler().CalculateWindow(
                new ExecutionHostState(nowMs, 1, gcdRemainingMs, gcdDurationMs, 0, false, GcdCycle: gcdCycle)),
            ActionStates = states,
            JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = heat }
            }
        };

    private static void InMachinistRotation(Action<IRotationCallbackHost, string, string> run, TimelineSchedule? timeline = null)
        => InMachinistRotation(run, timeline is null ? null : new MachinistLiveTimeline(timeline));

    private static void InMachinistRotation(Action<IRotationCallbackHost, string, string> run, ICombatTimeline? timeline)
    {
        var world = new SimulatedCombatWorld();
        Seed(world);
        using var directory = new TemporaryDirectory();
        using var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            if (timeline is not null)
            {
                overrides.RemoveAll<ICombatTimeline>();
                overrides.AddSingleton<ICombatTimeline>(timeline);
            }
        });

        var manager = App.Resolve<RotationManager>();
        PackageSessionTests.TestPackage.FromMachinist().InstallInto(manager.AcrRootDirectory, PackageFolder);
        manager.ReloadAll();
        Assert.True(manager.SelectRotationByKey(RotationKey));
        var rotation = Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation;
        var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd).Key;
        var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
        run(rotation, gcdKey, ogcdKey);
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
    [InlineData(20, 7_000, 4_000, true)]
    [InlineData(50, 12_000, 20_000, false)]
    public void ReservesFreeHyperchargeWhenSpendingItWouldDelayWildfire(
        byte heat, long wildfireCooldownMs, long freeHeatRemainingMs, bool reserve)
    {
        var rebuildHeat = heat < HeatCost && freeHeatRemainingMs < wildfireCooldownMs;
        var trace = Run(rebuildHeat ? 28_000 : 25_000, enableBurst: true, prepare: world =>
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
        if (rebuildHeat)
        {
            // 免费状态在野火前消失，需先从 20 热打完两套连击攒到 50 热。
            Assert.Equal(6, trace.Count(x => x.Ms < wildfire.Ms && ComboActions.Contains(x.Id)));
            Assert.InRange(wildfire.Ms, 6 * BaseGcdMs, 7 * BaseGcdMs);
        }
        else
        {
            Assert.InRange(wildfire.Ms, wildfireCooldownMs, wildfireCooldownMs + BaseGcdMs);
        }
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

    // 回场时分别覆盖很快满层、接近过热末尾满层和可以留给第六发的钻头。
    [Theory]
    [InlineData(3_289, true)]
    [InlineData(8_000, true)]
    [InlineData(10_000, false)]
    public void ReturningBossPlansDrillBeforeWildfireWhenSecondChargeWouldCap(int remainingAtHeatMs, bool drillFirst)
    {
        // 输入是实战开超荷时的剩余时间，夹具从预计开超荷前约 1 秒的普通双插窗开始。
        var capMs = remainingAtHeatMs + 1_000;
        var trace = Run(17_000, true, stepMs: 33, prepare: world =>
        {
            PrepareBurstWeave(world);
            world.PutOnRecast(Drill, 2 * DrillRecastMs - capMs);
        });
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        var drill = trace.First(x => x.Id == Drill);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(" ", trace.Select(x => $"{x.Id}@{x.Ms}")));
        Assert.Equal(drillFirst, drill.Ms < wildfire.Ms);
        Assert.True(drill.Ms < capMs);
        Assert.InRange(wildfire.Ms, 0, BaseGcdMs + 1_000);
        Assert.Equal(Hypercharge, trace.First(x => x.Ms > wildfire.Ms).Id);
        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd && x.Ms > wildfire.Ms).Take(6).ToArray();
        Assert.Equal(6, hits.Length);
        Assert.All(hits.Take(5), x => Assert.Equal(BlazingShot, x.Id));
        // 第 6 发过热后战技必须留出状态同步与判定落地余量，落在野火 10s 到期前。
        Assert.True(hits[5].Ms + 600 < wildfire.Ms + WildfireDurationMs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReturningBossKeepsLastBurstWhenDrillWouldCostWildfireOrFreeHeat(bool fightEnding)
    {
        var trace = Run(12_000, true, stepMs: 16,
            timeline: new TimelineSchedule(fightEnding ? 142_000 : 240_000, [], [], [], []),
            prepare: world =>
            {
                PrepareBurstWeave(world);
                world.PutOnRecast(Drill, 2 * DrillRecastMs - 5_000);
                if (!fightEnding)
                {
                    var me = SimulatedPlayer.Default.ObjectId;
                    world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                    {
                        Machinist = new MachinistGauge { Heat = 0 }
                    });
                    world.SetStatuses([new StatusSnapshot(me, Hypercharged, me, 2_000, 0)]);
                }
            }, onFrame: (world, ms) => world.SetEncounter(world.Encounter with { CombatElapsedMs = 130_000 + ms }));
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.True(wildfire.Ms < 1_800);
        Assert.Equal(Hypercharge, trace.First(x => x.Ms > wildfire.Ms).Id);
        Assert.Equal(5, trace.Count(x => x.Id == BlazingShot));
    }

    // 回场同时面临钻头与两项能力技充能压力，按实机采样间隔核对第六发的效果余量。
    [Theory]
    [InlineData(55)]
    [InlineData(56)]
    [InlineData(57)]
    [InlineData(58)]
    [InlineData(59)]
    [InlineData(60)]
    public void ReturningBossClearsChargePressureWithoutLosingDrillImpact(int stepMs)
    {
        var trace = Run(16_000, true, stepMs: stepMs, prepare: world =>
        {
            PrepareBurstWeave(world);
            world.PutOnRecast(Drill, 2 * DrillRecastMs - 4_289);
            world.PutOnRecast(GaussRound, 3 * ChargeShotRecastMs - 28_000);
            world.PutOnRecast(Ricochet, 3 * ChargeShotRecastMs - 27_000);
        }, onAction: AssertChargesBelowCapAfterBlazingShot);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(" ", trace.Select(x => $"{x.Id}@{x.Ms}")));
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.Equal(Drill, trace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);
        Assert.True(trace.First(x => x.Id == Drill).Ms < wildfire.Ms);
        Assert.InRange(wildfire.Ms, 1_800, 3_500);
        Assert.Equal(Hypercharge, trace.First(x => x.Ms > wildfire.Ms).Id);
        var hits = trace.Where(x => x.Kind == SimulatedActionKind.Gcd && x.Ms > wildfire.Ms).Take(6).ToArray();
        Assert.Equal(Enumerable.Repeat(BlazingShot, OverheatStacks).Append(Drill), hits.Select(x => x.Id));
        Assert.InRange(hits[0].Ms - trace.First(x => x.Id == Drill).Ms, BaseGcdMs - stepMs, BaseGcdMs + stepMs);
        Assert.True(hits[5].Ms + 600 < wildfire.Ms + WildfireDurationMs);
    }

    private static void AssertChargesBelowCapAfterBlazingShot(SimulatedCombatWorld world, uint id)
    {
        if (id != BlazingShot)
            return;
        Assert.True(world.CurrentCharges(GaussRound) < 3);
        Assert.True(world.CurrentCharges(Ricochet) < 3);
    }

    private static void PrepareBurstWeave(SimulatedCombatWorld world, byte level = MaxLevel)
    {
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 130_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge { Heat = HeatCost }
        });
        world.PutOnRecast(level >= AirAnchorLevel ? AirAnchor : HotShot, 0);
        world.PutOnRecast(Reassemble, 0);
        world.PutOnRecast(GaussRound, 0);
        if (level >= RicochetLevel)
            world.PutOnRecast(Ricochet, 0);
        if (level >= DrillLevel)
            world.PutOnRecast(Drill, 0);
        if (level >= BarrelStabilizerLevel)
            world.PutOnRecast(BarrelStabilizer, 0);
        if (level >= ChainSawLevel)
            world.PutOnRecast(ChainSaw, 0);
        world.PutOnRecast(SplitShot, BaseGcdMs - 1_800);
    }

    // 首插后宿主仍可能放行下一次请求。最后一发退热也必须守住 1.5 秒短窗，普通战技仍可双插。
    [Theory]
    [InlineData(BlazingShot, true, false, 4_000, 16_000, DoubleCheck)]
    [InlineData(BlazingShot, true, true, 16_000, 4_000, Checkmate)]
    [InlineData(BlazingShot, false, false, 8_000, 8_000, DoubleCheck)]
    [InlineData(HeatedSplitShot, false, false, 16_000, 4_000, Checkmate)]
    public void HeatShotWeavesOnlyTheChargeNearestToCap(
        uint gcd, bool overheated, bool pending, int doubleMs, int mateMs, uint expected)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is GaussRound or Ricochet,
                state => state with
                {
                    CurrentCharges = 2, MaximumCharges = 3,
                    NextChargeRemainingMs = state.CanonicalId == GaussRound ? doubleMs : mateMs
                });
            var shortGcd = gcd == BlazingShot;
            var duration = shortGcd ? BlazingGcdMs : BaseGcdMs;
            var shot = Confirmed(1, shortGcd ? MachinistActions.HeatShot : MachinistActions.Split, DummyId, 10_000)
                with { ActualId = gcd };
            var frame = SingleTargetFrame(10_600, (int)duration - 600, states, 0, gcdDurationMs: duration) with
            {
                ExecutionHistory = new ExecutionHistory(new[] { shot }),
                JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { IsOverheated = overheated, OverheatRemainingMs = overheated ? 6_000 : 0 }
                }
            };
            rotation.OnUpdate(frame, 1);
            var first = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, first.Outcome);
            Assert.Equal(expected, states.Single(s => s.ActionKey == first.Intent.ActionKey).ResolvedId);

            var weave = Confirmed(2, expected == DoubleCheck ? MachinistActions.Gauss : MachinistActions.Ricochet,
                DummyId, 10_600) with { ActualId = expected };
            if (pending)
                weave = weave with { State = ExecutionHistoryState.Submitted, Evidence = ExecutionEvidenceKind.RequestAccepted };
            // 模拟动画锁采样已清零，但同一 GCD 周期的插槽已被占用。
            var second = frame with
            {
                Header = frame.Header with { SampledAtMs = 10_650 },
                ExecutionHistory = new ExecutionHistory(new[] { shot, weave }),
                ActionStates = states.Select(s => s.ResolvedId == expected ? s with { CurrentCharges = 1 } : s).ToArray(),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    GcdRemainingMs = duration - 650, AllowedWeaves = 2, RemainingWeaveCapacity = 1,
                    ConfirmedWeaveCount = pending ? 0 : 1, SubmittedWeaveReservations = pending ? 1 : 0,
                    SubmittedReservations = pending ? 1 : 0
                }
            };
            Assert.True(second.ExecutionWindow.CanSubmitOgcd);
            rotation.OnUpdate(second, 1);
            var next = rotation.Resolve(second, ogcdKey, 1);
            if (shortGcd)
                Assert.Equal(ResolverOutcome.NoDecision, next.Outcome);
            else
            {
                Assert.Equal(ResolverOutcome.Execute, next.Outcome);
                Assert.Equal(MachinistActions.Gauss.Key, next.Intent.ActionKey);
            }
        });
    }

    // 两侧相继接近满层，首个短复唱只能插一个能力。单侧压力可控时不推迟野火。
    [Theory]
    [InlineData(27_000, 28_000, true)]
    [InlineData(28_000, 27_000, true)]
    [InlineData(90_000, 14_000, true)]
    [InlineData(50_000, 21_000, true)]
    [InlineData(26_000, 50_000, false)]
    [InlineData(18_000, 90_000, false)]
    public void PreparesPairedChargeShotsBeforeAcceleratedRecasts(int doubleMs, int mateMs, bool drain)
    {
        var trace = Run(15_000, true, stepMs: 16, prepare: world =>
        {
            PrepareBurstWeave(world);
            world.PutOnRecast(GaussRound, 3 * ChargeShotRecastMs - doubleMs);
            world.PutOnRecast(Ricochet, 3 * ChargeShotRecastMs - mateMs);
        }, onAction: AssertChargesBelowCapAfterBlazingShot);
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(" ", trace.Select(x => $"{x.Id}@{x.Ms}")));
        Assert.Equal(drain, trace.Any(x => x.Ms < wildfire.Ms && x.Id is DoubleCheck or Checkmate));
        if (drain)
            Assert.Equal(doubleMs < mateMs ? DoubleCheck : Checkmate, trace[0].Id);
        Assert.Equal(Hypercharge, trace.First(x => x.Ms > wildfire.Ms).Id);
        Assert.Equal(5, trace.Count(x => x.Id == BlazingShot));
        Assert.Equal(6, trace.Count(x => x.Kind == SimulatedActionKind.Gcd
            && x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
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

    [Fact]
    public void OverheatUsesBestReachableClusterInsteadOfAutoCrossbowOnIsolatedTarget()
    {
        const ulong bossId = DummyId;
        const ulong coreId = DummyId + 1;
        const ulong tailId = DummyId + 2;
        var playerPos = new Vector3(13.428f, 0, -7.462f);
        var bossPos = new Vector3(29.99f, 0, 0);
        var corePos = new Vector3(36.99f, 0, 0.001f);
        var tailPos = new Vector3(0, 0, 10f);

        static SimEntity MakeEnemy(ulong id, Vector3 pos, float hitbox, bool isBoss = false) => new(
            new EntitySnapshot(id, (uint)id, CombatEntityCategory.Hostile, pos, hitbox, 0,
                false, false, null, null, true, true, false, true, 1_000_000, 1_000_000, 0, 0, null)
            { IsBoss = isBoss },
            $"Enemy-{id}");

        var trace = Run(8_000, enableBurst: true, prepare: world =>
        {
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
            world.SetEntities([
                new(new EntitySnapshot(SimulatedPlayer.Default.ObjectId, 0, CombatEntityCategory.Friendly,
                    playerPos, 0.5f, 0, false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
                MakeEnemy(bossId, bossPos, 22f, isBoss: true),
                MakeEnemy(coreId, corePos, 15f),
                MakeEnemy(tailId, tailPos, 17.94f),
            ]);
            world.SetCurrentTarget(bossId);
            world.SetEnemyList([bossId, coreId, tailId]);
            world.SetStatuses([
                new StatusSnapshot(SimulatedPlayer.Default.ObjectId, OverheatedStatus, SimulatedPlayer.Default.ObjectId, 10_000, OverheatStacks),
                new StatusSnapshot(bossId, WildfireStatus, SimulatedPlayer.Default.ObjectId, 9_000, 1),
            ]);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { IsOverheated = true, OverheatRemainingMs = 10_000 }
            });
            world.PutOnRecast(AirAnchor, 30_000);
            world.PutOnRecast(Drill, 15_000);
            world.PutOnRecast(ChainSaw, 50_000);
            world.PutOnRecast(Wildfire, 110_000);
            world.PutOnRecast(BarrelStabilizer, 110_000);
            world.PutOnRecast(Reassemble, 50_000);
        });

        Assert.DoesNotContain(trace, x => x.Id == AutoCrossbow);
        Assert.Contains(trace, x => x.Id == BlazingShot);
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
        Assert.Contains(pack, action => action.Id is DoubleCheck or Checkmate);
        Assert.DoesNotContain(pack, action => action.Id is Scattergun or AutoCrossbow or Bioblaster);
    }

    [Theory]
    [InlineData(91, true)]
    [InlineData(92, false)]
    public void DisablingFrameworkAoeDistinguishesGaussRoundFromDoubleCheck(byte level, bool usesGauss)
    {
        var trace = Run(12_000, enableBurst: false, level: level, enableAoe: false);

        Assert.Equal(usesGauss, trace.Any(action => action.Id == GaussRound));
        Assert.Equal(!usesGauss, trace.Any(action => action.Id == DoubleCheck));
        Assert.DoesNotContain(trace, action => action.Id is Scattergun or AutoCrossbow or Bioblaster);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(91, false)]
    [InlineData(92, true)]
    [InlineData(100, false)]
    [InlineData(100, true)]
    public void NoSplashKeepsSingleTargetShotsAndToolsInAPack(byte level, bool aoe)
    {
        var trace = Run(30_000, enableBurst: true, level: level, enableAoe: aoe, noSplash: true,
            prepare: world => world.SetEntities(Pack()));

        Assert.DoesNotContain(trace, x => x.Id is SpreadShot or Scattergun or Bioblaster or AutoCrossbow
            or Flamethrower or Ricochet or DoubleCheck or Checkmate or ChainSaw or Excavator or FullMetalField);
        Assert.Equal(level < ChargeShotMasteryLevel, trace.Any(x => x.Id == GaussRound));
        Assert.Contains(trace, x => x.Id == Drill);
        if (level >= AirAnchorLevel)
            Assert.Contains(trace, x => x.Id == AirAnchor);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(92)]
    public void NoSplashRechecksNearbyEnemiesOnSyncedDummyWithLongAnimationLocks(byte level)
    {
        const int leaveMs = 25_000, returnMs = 50_000;
        var trace = Run(75_000, enableBurst: true, level: level, noSplash: true, stepMs: 20, prepare: world =>
        {
            // 普通战技 2.48 秒，过热保持 1.50 秒。两次 800 毫秒动作锁只能放进普通战技窗口。
            world.SetSkillSpeed(600);
            world.SetDefaultAnimationLockMs(800);
            world.DeclareRange(JobCatalog.For(JobId.Machinist)!.World.ActionsForLevel(level));
            world.SetEntities(Pack(2));
        }, onFrame: (world, elapsed) =>
        {
            if (elapsed == leaveMs)
                world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 3)),
                    EnemyEntity(DummyId + 1, new Vector3(9, 0, 3))]);
            if (elapsed == returnMs)
                world.SetEntities(Pack(2));
        });

        var restricted = trace.Where(x => x.Ms <= leaveMs || x.Ms > returnMs).ToArray();
        Assert.Contains(restricted, x => x.Id == BlazingShot);
        Assert.DoesNotContain(restricted, x => x.Id is Ricochet or Checkmate or DoubleCheck or ChainSaw);
        Assert.Equal(level < ChargeShotMasteryLevel, restricted.Any(x => x.Id == GaussRound));
        var isolated = trace.Where(x => x.Ms > leaveMs && x.Ms <= returnMs).ToArray();
        Assert.Contains(isolated, x => x.Id == (level < ChargeShotMasteryLevel ? GaussRound : DoubleCheck));
        Assert.Contains(isolated, x => x.Id == (level < ChargeShotMasteryLevel ? Ricochet : Checkmate));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoSplashAllowsSingleTargetSplashOnAnIsolatedDummy(bool aoe)
    {
        var trace = Run(45_000, enableBurst: true, enableAoe: aoe, noSplash: true);
        Assert.Contains(trace, x => x.Id == DoubleCheck);
        Assert.Contains(trace, x => x.Id == Checkmate);
        Assert.Contains(trace, x => x.Id == ChainSaw);
        Assert.Contains(trace, x => x.Id == Excavator);
        Assert.Contains(trace, x => x.Id == FullMetalField);
    }

    [Theory]
    [InlineData(5.5f, 3f, false, true, false)]
    [InlineData(6f, 3f, true, true, false)]
    [InlineData(2.5f, 15f, true, false, false)]
    [InlineData(3f, 15f, true, true, false)]
    [InlineData(12f, 2.5f, true, false, true)]
    [InlineData(12f, 2.51f, true, true, true)]
    public void NoSplashChecksCircleAndLineSeparatelyForUnengagedEnemies(
        float x, float z, bool circleSafe, bool lineSafe, bool faceEast)
    {
        var trace = Run(45_000, enableBurst: true, noSplash: true, prepare: world =>
        {
            // 主目标距玩家 3 码，副目标碰撞半径 0.5 码。沿不同方向投影时，相切都算命中。
            var target = faceEast ? new Vector3(3, 0, 0) : new Vector3(0, 0, 3);
            var extra = TrashEnemy(DummyId + 1, new Vector3(x, 0, z), 100, 100);
            world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, target),
                extra with { Snapshot = extra.Snapshot with { InCombat = false } }]);
            world.SetEnemyList([DummyId]);
        });

        Assert.Equal(circleSafe, trace.Any(a => a.Id == DoubleCheck));
        Assert.Equal(circleSafe, trace.Any(a => a.Id == Checkmate));
        Assert.Equal(circleSafe, trace.Any(a => a.Id == FullMetalField));
        Assert.Equal(lineSafe, trace.Any(a => a.Id == ChainSaw));
        Assert.Equal(lineSafe && circleSafe, trace.Any(a => a.Id == Excavator));
    }

    [Theory]
    [InlineData("dead", true)]
    [InlineData("friendly", true)]
    [InlineData("unknown-position", false)]
    [InlineData("unknown-hitbox", false)]
    public void NoSplashDistinguishesHarmlessEntitiesFromMissingGeometry(string layout, bool safe)
    {
        var trace = Run(30_000, enableBurst: true, noSplash: true, prepare: world =>
        {
            var entities = Pack(2);
            var extra = entities[2].Snapshot;
            entities[2] = entities[2] with { Snapshot = layout switch
            {
                "dead" => extra with { IsDead = true },
                "friendly" => extra with { IsHostile = false, Category = CombatEntityCategory.Friendly },
                "unknown-position" => extra with { PositionYalms = null },
                "unknown-hitbox" => extra with { PositionYalms = new Vector3(6, 0, 3), HitboxRadiusYalms = null },
                _ => throw new ArgumentOutOfRangeException(nameof(layout)),
            }};
            world.SetEntities(entities);
        });

        Assert.Contains(trace, x => x.Id == Drill);
        Assert.Equal(safe, trace.Any(x => x.Id == DoubleCheck));
        Assert.Equal(safe, trace.Any(x => x.Id == ChainSaw));
    }

    [Fact]
    public void NoSplashCountdownUsesReassembleOnSingleTargetInAPack()
    {
        const int countdownMs = 5_000;
        var trace = Run(8_000, enableBurst: true, noSplash: true, prepare: world =>
        {
            PrepareCountdown(world, countdownMs);
            world.SetEntities(Pack());
        }, onFrame: (world, elapsed) =>
        {
            if (elapsed == countdownMs)
                world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
        });

        Assert.Equal(Reassemble, Assert.Single(trace, x => x.Ms < countdownMs).Id);
        var opener = trace.First(x => x.Kind == SimulatedActionKind.Gcd);
        Assert.InRange(opener.Ms, countdownMs, countdownMs + 100);
        Assert.Equal(AirAnchor, opener.Id);
    }

    [Fact]
    public void NoSplashPreservesReassembleAndSixHitWildfireWithCappedCharges()
    {
        var trace = Run(45_000, enableBurst: true, noSplash: true, prepare: world => world.SetEntities(Pack(2)));
        Assert.DoesNotContain(trace, x => x.Id is DoubleCheck or Checkmate or ChainSaw or Excavator or FullMetalField);
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Contains(trace, x => x.Id == Reassemble);
        foreach (var buff in trace.Where(x => x.Id == Reassemble))
        {
            var next = gcds.First(x => x.Ms > buff.Ms);
            Assert.True(next.Id is AirAnchor or Drill);
            Assert.True(next.Ms < buff.Ms + ReassembleDurationMs);
        }

        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.Equal(6, gcds.Count(x => x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
        var heat = trace.First(x => x.Id == Hypercharge);
        Assert.Equal(Enumerable.Repeat(BlazingShot, 5), gcds.Where(x => x.Ms > heat.Ms).Take(5).Select(x => x.Id));
    }

    [Fact]
    public void TurningOffNoSplashRestoresSplashShotsWithoutEnablingFrameworkAoe()
    {
        const int toggleMs = 10_000;
        var trace = Run(20_000, enableBurst: false, enableAoe: false, noSplash: true, prepare: world =>
        {
            var me = SimulatedPlayer.Default.ObjectId;
            world.SetStatuses([new StatusSnapshot(me, ExcavatorReady, me, ReadyDurationMs, 1),
                new StatusSnapshot(me, FullMetalMachinist, me, ReadyDurationMs, 1)]);
            world.SetEntities(Pack());
        }, onFrame: (_, elapsed) =>
        {
            if (elapsed != toggleMs)
                return;
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetControl("no-splash", SettingValue.FromBool(false)));
            ui.PublishFrame();
        });

        Assert.Contains(trace, x => x.Ms <= toggleMs && x.Kind == SimulatedActionKind.Gcd);
        Assert.DoesNotContain(trace, x => x.Ms <= toggleMs && x.Id is Excavator or FullMetalField or ChainSaw or DoubleCheck or Checkmate);
        Assert.Contains(trace, x => x.Ms > toggleMs && x.Id == DoubleCheck);
        Assert.Contains(trace, x => x.Ms > toggleMs && x.Id == Checkmate);
        Assert.DoesNotContain(trace, x => x.Id is Scattergun or Bioblaster or AutoCrossbow);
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
    public void ReassembleSurvivesAbilitiesAndFullMetalFieldAndGuaranteesOnlyTheNextWeaponskill()
    {
        var world = new SimulatedCombatWorld();
        Seed(world);
        world.SetHitRates(new(0, 1.4, 0, 1.25));
        var player = (uint)world.Player.ObjectId;
        var self = ResolvedActionTarget.ForObjectId(player);
        var enemy = ResolvedActionTarget.ForObjectId(DummyId);
        world.SetStatuses([new StatusSnapshot(player, FullMetalMachinist, player, 20_000, 1)]);
        world.Advance(BaseGcdMs);

        Assert.True(world.TryUseAction(Reassemble, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(800);
        Assert.True(world.TryUseAction(DoubleCheck, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.False(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);
        Assert.True(world.TryGetStatus(Reassembled, player, out _));

        world.Advance(800);
        Assert.True(world.TryUseAction(FullMetalField, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.True(world.LastDamageWasCritical);
        Assert.True(world.LastDamageWasDirectHit);
        Assert.True(world.TryGetStatus(Reassembled, player, out _));
        Assert.False(world.TryGetStatus(FullMetalMachinist, player, out _));

        world.Advance(BaseGcdMs);
        Assert.True(world.TryUseAction(Bioblaster, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.True(world.LastDamageWasCritical);
        Assert.True(world.LastDamageWasDirectHit);
        Assert.False(world.TryGetStatus(Reassembled, player, out _));

        world.Advance(3_000);
        Assert.Contains(world.DamageLog, hit => hit.IsDot && hit.SourceId == BioblasterStatus);
        Assert.False(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);
        Assert.True(world.TryUseAction(Drill, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.False(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);
    }

    [Theory]
    [InlineData(10, SplitShot)]
    [InlineData(54, HeatedSplitShot)]
    [InlineData(81, SpreadShot)]
    [InlineData(82, Scattergun)]
    public void LevelSyncedWeaponskillVariantsConsumeReassembleAndGuaranteeBothHits(byte level, uint actionId)
    {
        var world = new SimulatedCombatWorld();
        Seed(world, level);
        world.SetHitRates(new(0, 1.4, 0, 1.25));
        var player = (uint)world.Player.ObjectId;

        Assert.True(world.TryUseAction(Reassemble, MemActionKind.Action,
            ResolvedActionTarget.ForObjectId(player)).Succeeded, world.LastFailureReason);
        world.Advance(BaseGcdMs);
        Assert.True(world.TryUseAction(actionId, MemActionKind.Action,
            ResolvedActionTarget.ForObjectId(DummyId)).Succeeded, world.LastFailureReason);
        Assert.True(world.LastDamageWasCritical);
        Assert.True(world.LastDamageWasDirectHit);
        Assert.False(world.TryGetStatus(Reassembled, player, out _));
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

        var trace = Run(34_000, enableBurst: true, timeline: schedule,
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
    public void FiveSecondsRemainingSeparatesFightEndDowntimeTargetDespawnAndUnknown()
    {
        var party = BuildMachinistBardParty();

        void SetupCommon(SimulatedCombatWorld world, bool twoTargets = false, bool lowHp = false)
        {
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
            var primary = EnemyEntity(DummyId, new(0, 0, 3));
            if (lowHp)
                primary = primary with { Snapshot = primary.Snapshot with { CurrentHp = 5, MaxHp = 100 } };
            if (twoTargets)
            {
                var other = EnemyEntity(DummyId + 1, new(0, 0, 5));
                world.SetEntities([PlayerEntity(), primary, other]);
            }
            else
            {
                world.SetEntities([PlayerEntity(), primary]);
            }
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Battery = 60, Heat = HeatCost }
            });
            foreach (var action in new[] { AirAnchor, Drill, ChainSaw, Reassemble, BarrelStabilizer })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(GaussRound, ChargeShotRecastMs);
            world.PutOnRecast(Ricochet, ChargeShotRecastMs);
        }

        // 1. 已知终战剩 5s 时人偶首击来不及，保留直伤插槽，允许部分过热，不开野火。
        var fightEndSchedule = new TimelineSchedule(5_000, [], [], [], []);
        var fightEndTrace = Run(4_800, enableBurst: true, party: party, timeline: fightEndSchedule,
            prepare: w => SetupCommon(w),
            onFrame: (w, _) => w.SetEncounter(w.Encounter with { CombatElapsedMs = w.MonotonicTimeMs }));
        Assert.DoesNotContain(fightEndTrace, x => x.Id == Wildfire);
        Assert.DoesNotContain(fightEndTrace, x => x.Id == AutomatonQueen);
        Assert.Contains(fightEndTrace, x => x.Id == Hypercharge);
        Assert.Contains(fightEndTrace, x => x.Id == DoubleCheck);
        Assert.Contains(fightEndTrace, x => x.Id == Checkmate);

        // 2. Boss 暂离剩 5s 但战斗继续（240s）：保留热量（<7.5s）与电量（<=7.5s），不开野火。
        var downtimeSchedule = new TimelineSchedule(240_000,
            [new TimelineSegment(105_000, 120_000, TimelineWindowFlags.Untargetable)], [], [], []);
        var downtimeTrace = Run(4_800, enableBurst: true, party: party, timeline: downtimeSchedule,
            prepare: w =>
            {
                SetupCommon(w);
                w.SetEncounter(w.Encounter with { InCombat = true, CombatElapsedMs = 100_000 });
            },
            onFrame: (w, _) => w.SetEncounter(w.Encounter with { CombatElapsedMs = 100_000 + w.MonotonicTimeMs }));
        Assert.DoesNotContain(downtimeTrace, x => x.Id == Wildfire);
        Assert.DoesNotContain(downtimeTrace, x => x.Id == AutomatonQueen);
        Assert.DoesNotContain(downtimeTrace, x => x.Id == Hypercharge);

        // 3. 当前目标 5s 后退场、但另一只目标仍存活至 120s：禁止对退场目标开野火，但允许超荷（可跨目标续打），且不提前恐慌倾泻人偶。
        var despawnSchedule = new TimelineSchedule(120_000, [], [],
            [
                new TimelineTarget("add", (uint)DummyId, TimelineTargetRole.Focus, 0, 5_000, []),
                new TimelineTarget("boss", (uint)(DummyId + 1), TimelineTargetRole.Focus, 0, 120_000, [])
            ], []);
        var despawnTrace = Run(4_500, enableBurst: true, party: party, timeline: despawnSchedule,
            prepare: w => SetupCommon(w, twoTargets: true),
            onFrame: (w, _) => w.SetEncounter(w.Encounter with { CombatElapsedMs = w.MonotonicTimeMs }));
        Assert.DoesNotContain(despawnTrace, x => x.Id == Wildfire);
        Assert.Contains(despawnTrace, x => x.Id == Hypercharge);
        Assert.DoesNotContain(despawnTrace, x => x.Id == AutomatonQueen);

        // 4. 无时间轴（剩余时间未知，即使目标低血量）：按常规爆发逻辑执行，不因低血量禁野火或锁资源。
        var unknownTrace = Run(4_800, enableBurst: true, party: party, timeline: null,
            prepare: w => SetupCommon(w, lowHp: true),
            onFrame: (w, _) => w.SetEncounter(w.Encounter with { CombatElapsedMs = w.MonotonicTimeMs }));
        Assert.Contains(unknownTrace, x => x.Id == Wildfire);
        Assert.Contains(unknownTrace, x => x.Id == Hypercharge);
    }

    [Fact]
    public void TwoTargetReassembledPrioritizesChainSawAndThreeTargetPrefersMaxChargeBioblaster()
    {
        // 1. 双目标携带整备且空气锚与回转飞锯同就绪时，优先整备群体回转飞锯（1155p > 660p）。
        var twoTargetTrace = Run(3_000, enableBurst: true, enableAoe: true,
            prepare: w =>
            {
                w.SetEntities([
                    PlayerEntity(),
                    EnemyEntity(DummyId, new Vector3(0, 0, 3)),
                    EnemyEntity(DummyId + 1, new Vector3(0, 0, 5)),
                ]);
                w.SetStatuses([new StatusSnapshot(w.Player.ObjectId, Reassembled, w.Player.ObjectId, 5_000, 1)]);
                w.PutOnRecast(BarrelStabilizer, 10_000);
                w.PutOnRecast(Wildfire, 10_000);
            });
        Assert.Equal(ChainSaw, twoTargetTrace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);

        // 2. 三目标毒菌冲击满 2/2 层时优先于空气锚出手，立即起转充能计时器。
        var threeTargetTrace = Run(3_000, enableBurst: true, enableAoe: true,
            prepare: w =>
            {
                w.SetEntities(Pack(3));
                w.PutOnRecast(ChainSaw, 10_000);
                w.PutOnRecast(BarrelStabilizer, 10_000);
                w.PutOnRecast(Wildfire, 10_000);
                w.PutOnRecast(Reassemble, 5_000);
            });
        Assert.Equal(Bioblaster, threeTargetTrace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);
    }

    [Fact]
    public void FullMetalFieldSqueezesIntoMedicatedTailAndCountdownUsesPrePullPotion()
    {
        // 1. 强化药剩余 <= 2 个 GCD 时，全金属爆发（900p 必暴直）抢先于满层钻头/空气锚打出吃满药效。
        var tailTrace = Run(3_000, enableBurst: true,
            prepare: w =>
            {
                w.SetStatuses([
                    new StatusSnapshot(w.Player.ObjectId, FullMetalMachinist, w.Player.ObjectId, 20_000, 1),
                    new StatusSnapshot(w.Player.ObjectId, SimulatedPotions.MedicatedStatusId, w.Player.ObjectId, 3_500, 1),
                ]);
                w.PutOnRecast(ChainSaw, 10_000);
                w.PutOnRecast(BarrelStabilizer, 10_000);
                w.PutOnRecast(Wildfire, 10_000);
                w.PutOnRecast(Reassemble, 5_000);
            });
        Assert.Equal(FullMetalField, tailTrace.First(x => x.Kind == SimulatedActionKind.Gcd).Id);

        // 2. 倒计时开启爆发药时在 -4.5s 整备之后、开怪之前自动预喝巧力药。
        var countdownTrace = Run(5_500, enableBurst: true, potion: true,
            prepare: w =>
            {
                w.Declare(SimulatedPotions.Dexterity);
                w.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
                PrepareCountdown(w, 5_000);
            },
            onFrame: (w, elapsed) =>
            {
                var rem = 5_000 - elapsed;
                if (rem > 0)
                    w.SetEncounter(w.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = rem });
                else if (w.Encounter.InCombat != true)
                    w.SetEncounter(w.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
            });
        var potIndex = Array.FindIndex(countdownTrace, x => x.Id == SimulatedPotions.DexterityPotionItemId);
        var pullIndex = Array.FindIndex(countdownTrace, x => x.Id == AirAnchor);
        Assert.True(potIndex >= 0, "Expected pre-pull Dexterity Potion during countdown.");
        Assert.True(pullIndex > potIndex, "Expected Air Anchor pull after pre-pull potion.");

        // 3. 终战剩余不足 2.5s 时放弃召唤 0 收益人偶，把插槽留给双虹/将军令。
        var fightEndShortSchedule = new TimelineSchedule(2_000, [], [], [], []);
        var shortEndTrace = Run(1_800, enableBurst: true, timeline: fightEndShortSchedule,
            prepare: w =>
            {
                w.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = 100, Heat = 0 }
                });
                w.PutOnRecast(AirAnchor, 30_000);
                w.PutOnRecast(Drill, 15_000);
                w.PutOnRecast(ChainSaw, 50_000);
                w.PutOnRecast(BarrelStabilizer, 100_000);
                w.PutOnRecast(Wildfire, 100_000);
                w.PutOnRecast(Reassemble, 50_000);
            },
            onFrame: (w, _) => w.SetEncounter(w.Encounter with { CombatElapsedMs = w.MonotonicTimeMs }));
        Assert.DoesNotContain(shortEndTrace, x => x.Id == AutomatonQueen);
        Assert.Contains(shortEndTrace, x => x.Id == DoubleCheck || x.Id == Checkmate);
    }

    // 无团辅、无野火时仍须区分暂离与终战。单层即使马上回一层也不会满，双层则看距满层是否在 15s 内。
    [Theory]
    [InlineData(true, GaussRound, (byte)1, 1_000, false)]
    [InlineData(false, Ricochet, (byte)1, 1_000, false)]
    [InlineData(true, Ricochet, (byte)2, 15_000, true)]
    [InlineData(false, GaussRound, (byte)2, 15_000, true)]
    [InlineData(false, GaussRound, (byte)2, 15_001, false)]
    public void ImminentDowntimeOnlySpendsChargeShotsNearCap(
        bool useTimeline, uint shot, byte charges, int nextChargeMs, bool spend)
    {
        var schedule = useTimeline
            ? new TimelineSchedule(240_000, [new TimelineSegment(105_000, 120_000, TimelineWindowFlags.Untargetable)], [], [], [])
            : null;
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id == shot,
                state => state with { CurrentCharges = charges, MaximumCharges = 3, NextChargeRemainingMs = nextChargeMs });
            var frame = SingleTargetFrame(100_000, 900, states, 0) with
            {
                WorldHints = useTimeline ? default : new WorldHints { IsAvailable = true, NextDowntimeInMs = 5_000 }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(spend ? ResolverOutcome.Execute : ResolverOutcome.NoDecision, result.Outcome);
            if (spend)
                Assert.Equal(shot == GaussRound ? MachinistActions.Gauss.Key : MachinistActions.Ricochet.Key, result.Intent.ActionKey);
        }, schedule);
    }

    [Theory]
    [InlineData(false, 5_000, Wildfire)]
    [InlineData(true, -1, Wildfire)]
    [InlineData(true, 5_000, null)]
    [InlineData(true, 9_999, Hypercharge)]
    [InlineData(true, 10_000, Wildfire)]
    public void WildfireRequiresTenSecondsOfUptimeFromAvailableWorldHintsWithoutTimeline(
        bool available, int downtimeInMs, uint? expected)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or SplitShot);
            var frame = SingleTargetFrame(100_000, 900, states, HeatCost) with
            {
                WorldHints = new WorldHints { IsAvailable = available, NextDowntimeInMs = downtimeInMs }
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(expected.HasValue ? ResolverOutcome.Execute : ResolverOutcome.NoDecision, result.Outcome);
            if (expected.HasValue)
                Assert.Equal(expected == Wildfire ? MachinistActions.Wildfire.Key : MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
        });
    }

    // 副目标必须在射程内且能覆盖剩下的过热战技，才允许跨目标开超荷。
    [Theory]
    [InlineData(6_000, 5, false)]
    [InlineData(120_000, 75, false)]
    [InlineData(120_000, 5, true)]
    public void AlternateTargetMustCoverHeatShotsInRange(long despawnMs, int distance, bool canHeat)
    {
        var schedule = new TimelineSchedule(120_000, [], [],
            [
                new TimelineTarget("add", (uint)DummyId, TimelineTargetRole.Focus, 0, 5_000, []),
                new TimelineTarget("boss", (uint)(DummyId + 1), TimelineTargetRole.Focus, 0, despawnMs, [])
            ], []);
        var trace = Run(4_500, enableBurst: true, timeline: schedule, prepare: world =>
        {
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
            world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new(0, 0, 3)),
                EnemyEntity(DummyId + 1, new(0, 0, distance))]);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            foreach (var action in new[] { AirAnchor, Drill, ChainSaw, Reassemble, BarrelStabilizer })
                world.PutOnRecast(action, 0);
            world.PutOnRecast(GaussRound, ChargeShotRecastMs);
            world.PutOnRecast(Ricochet, ChargeShotRecastMs);
        }, onFrame: (world, _) => world.SetEncounter(world.Encounter with { CombatElapsedMs = world.MonotonicTimeMs }));
        Assert.DoesNotContain(trace, x => x.Id == Wildfire);
        Assert.Equal(canHeat, trace.Any(x => x.Id == Hypercharge));
    }

    // 终战可以只打部分过热，暂离前需计入下一次战技的等待时间。
    [Theory]
    [InlineData(true, 1_500, false, false)]
    [InlineData(true, 3_400, false, false)]
    [InlineData(true, 3_500, true, false)]
    [InlineData(true, 5_000, true, false)]
    [InlineData(true, 9_900, true, false)]
    [InlineData(true, 10_100, true, true)]
    [InlineData(false, 5_000, false, false)]
    [InlineData(false, 7_400, false, false)]
    [InlineData(false, 7_600, false, false)]
    [InlineData(false, 8_000, false, false)]
    [InlineData(false, 8_300, true, false)]
    [InlineData(false, 9_900, true, false)]
    [InlineData(false, 10_100, true, true)]
    public void StandaloneHeatAndWildfireRespectExactRemainingTimeThresholds(
        bool isFightEnd, long remainingMs, bool expectsHypercharge, bool expectsWildfire)
    {
        var schedule = isFightEnd
            ? new TimelineSchedule(remainingMs, [], [], [], [])
            : new TimelineSchedule(120_000, [new TimelineSegment(remainingMs, remainingMs + 15_000, TimelineWindowFlags.Untargetable)], [], [], []);

        var trace = Run((int)remainingMs - 100, enableBurst: true, stepMs: 100, timeline: schedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Heat = HeatCost }
                });
                foreach (var action in new[] { AirAnchor, Drill, ChainSaw, Reassemble, BarrelStabilizer })
                    world.PutOnRecast(action, 0);
                world.PutOnRecast(GaussRound, ChargeShotRecastMs);
                world.PutOnRecast(Ricochet, ChargeShotRecastMs);
                world.PutOnRecast(SplitShot, BaseGcdMs - 2_000);
            },
            onFrame: (world, _) => world.SetEncounter(world.Encounter with { CombatElapsedMs = world.MonotonicTimeMs }));

        Assert.Equal(expectsWildfire, trace.Any(x => x.Id == Wildfire));
        Assert.Equal(expectsHypercharge, trace.Any(x => x.Id == Hypercharge));
        if (!isFightEnd && expectsHypercharge)
            Assert.Equal((int)OverheatStacks, trace.Count(x => x.Id == BlazingShot && x.Ms < remainingMs));
    }

    // Boss 暂离返回后，立即在首个可打 GCD 恢复输出并把保留的热量打出完整过热。
    [Fact]
    public void BossDowntimePreservesHeatAndResumesImmediatelyOnReturn()
    {
        const long downtimeStart = 5_000;
        const long downtimeEnd = 15_000;
        var schedule = new TimelineSchedule(120_000,
            [new TimelineSegment(downtimeStart, downtimeEnd, TimelineWindowFlags.Untargetable)], [], [], []);

        var trace = Run(32_000, enableBurst: false, timeline: schedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = 60, Heat = HeatCost }
                });
                foreach (var action in new[] { AirAnchor, Drill, ChainSaw, Reassemble, BarrelStabilizer })
                    world.PutOnRecast(action, 0);
                world.PutOnRecast(GaussRound, ChargeShotRecastMs);
                world.PutOnRecast(Ricochet, ChargeShotRecastMs);
            },
            onFrame: (world, _) =>
            {
                var now = world.MonotonicTimeMs;
                world.SetEncounter(world.Encounter with { CombatElapsedMs = now });
                var untargetable = now >= downtimeStart && now < downtimeEnd;
                var enemy = EnemyEntity(DummyId, new(0, 0, 3));
                world.SetEntities([PlayerEntity(), enemy with { Snapshot = enemy.Snapshot with { IsTargetable = !untargetable } }]);
            });

        // 暂离前不开超荷、不浪费人偶；回归后首拍恢复输出并完整打出 5 发烈焰弹。
        Assert.DoesNotContain(trace, x => x.Ms < downtimeStart && x.Id is Hypercharge or AutomatonQueen);
        var resumeGcd = trace.First(x => x.Ms >= downtimeEnd && x.Kind == SimulatedActionKind.Gcd);
        Assert.InRange(resumeGcd.Ms, downtimeEnd, downtimeEnd + 200);
        var hypercharge = trace.First(x => x.Ms >= downtimeEnd && x.Id == Hypercharge);
        Assert.Equal(OverheatStacks, trace.Count(x => x.Ms > hypercharge.Ms && x.Id == BlazingShot));
    }

    // 从目标团辅窗前 10 秒开始，先铺好各一层钻头、双将和将死，再按场景调整资源或实际团辅。
    private static (long Ms, uint Id, SimulatedActionKind Kind)[] RunBeforeSupport(
        int delayMs = 10_000, int durationMs = 28_000, Action<SimulatedCombatWorld>? prepare = null)
    {
        var startMs = 115_000 + delayMs;
        var schedule = delayMs == 0 ? null : CreateDelayedSupportSchedule(startMs);
        return Run(durationMs, enableBurst: true, party: BuildMachinistBardParty(), timeline: schedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = startMs });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = 70, Heat = HeatCost }
                });
                world.PutOnRecast(Drill, DrillRecastMs);
                world.PutOnRecast(GaussRound, ChargeShotRecastMs);
                world.PutOnRecast(Ricochet, ChargeShotRecastMs);
                world.PutOnRecast(BarrelStabilizer, BurstRecastMs - 5_000);
                world.PutOnRecast(Wildfire, BurstRecastMs - 15_000);
                foreach (var action in new[] { AirAnchor, ChainSaw, Reassemble })
                    world.PutOnRecast(action, 0);
                prepare?.Invoke(world);
            },
            onFrame: (world, elapsed) => world.SetEncounter(world.Encounter with { CombatElapsedMs = startMs + elapsed }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10_000)]
    [InlineData(20_000)]
    public void PartyBufferPoolsDrillAndChargeShotsIntoSupportWindowAndAlignsQueen(int delayMs)
    {
        var trace = RunBeforeSupport(delayMs);
        Assert.InRange(Assert.Single(trace, x => x.Id == AutomatonQueen).Ms, 10_000, 15_000);
        Assert.InRange(trace.First(x => x.Id == Drill).Ms, 10_000, 15_000);
        Assert.InRange(trace.First(x => x.Id == DoubleCheck).Ms, 10_000, 15_000);
    }

    [Fact]
    public void EarlyActualRaidBuffReleasesPooledResourcesAndQueenBeforeDelayedWindow()
    {
        // 实际团辅提前时人偶和充能跟进，枪管加热与野火仍服从时间轴。
        var trace = RunBeforeSupport(prepare: world =>
        {
            world.SetStatuses([new StatusSnapshot(SimulatedPlayer.Default.ObjectId, BardJobStatusIds.BattleVoice, 1002, 20_000, 0)]);
            world.PutOnRecast(Reassemble, ReassembleRecastMs);
        });

        Assert.InRange(Assert.Single(trace, x => x.Id == AutomatonQueen).Ms, 0, 5_000);
        Assert.InRange(trace.First(x => x.Id == Drill).Ms, 0, 5_000);
        Assert.InRange(trace.First(x => x.Id == DoubleCheck).Ms, 0, 5_000);
        Assert.InRange(trace.First(x => x.Id == Reassemble).Ms, 0, 5_000);
        Assert.True(Assert.Single(trace, x => x.Id == BarrelStabilizer).Ms >= 10_000);
        Assert.True(Assert.Single(trace, x => x.Id == Wildfire).Ms >= 10_000);
    }

    [Fact]
    public void ExpiringActualRaidBuffDoesNotSummonQueenBeforeDelayedWindow()
    {
        var trace = RunBeforeSupport(prepare: world =>
            world.SetStatuses([new StatusSnapshot(SimulatedPlayer.Default.ObjectId, BardJobStatusIds.BattleVoice, 1002, 3_000, 0)]));
        Assert.InRange(Assert.Single(trace, x => x.Id == AutomatonQueen).Ms, 10_000, 15_000);
    }

    [Fact]
    public void DelayedSupportWindowSpendsNearCapResourcesBeforeOvercapping()
    {
        // 电能、钻头、双将和将死都将溢出，先泄层仍须保住开窗后的六发野火。
        var trace = RunBeforeSupport(durationMs: 34_000, prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Battery = 90, Heat = GaugeMax }
            });
            world.PutOnRecast(AirAnchor, AirAnchorRecastMs);
            world.PutOnRecast(Drill, 2 * DrillRecastMs - 5_000);
            world.PutOnRecast(GaussRound, 3 * ChargeShotRecastMs - 5_000);
            world.PutOnRecast(Ricochet, 3 * ChargeShotRecastMs - 5_000);
            world.PutOnRecast(Wildfire, BurstRecastMs - 19_000);
        });

        Assert.InRange(trace.First(x => x.Id == AutomatonQueen).Ms, 0, 5_000);
        Assert.InRange(trace.First(x => x.Id == Drill).Ms, 0, 5_000);
        Assert.InRange(trace.First(x => x.Id == DoubleCheck).Ms, 0, 5_000);
        Assert.InRange(trace.First(x => x.Id == Checkmate).Ms, 0, 5_000);
        Assert.InRange(trace.First(x => x.Id == Hypercharge).Ms, 0, 10_000);

        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.InRange(wildfire.Ms, 19_000, 22_500);
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        Assert.Equal(6, gcds.Count(x => x.Ms > wildfire.Ms && x.Ms < wildfire.Ms + WildfireDurationMs));
    }

    [Fact]
    public void FullHeatNearWildfireCutoffDoesNotDrainChargeShotsForAbortedHypercharge()
    {
        // 先双插清层会跨过野火留热门槛，常规超荷无法启动。
        var trace = RunBeforeSupport(prepare: world =>
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Battery = 70, Heat = GaugeMax }
            });
            world.PutOnRecast(GaussRound, 2 * ChargeShotRecastMs);
            world.PutOnRecast(Ricochet, 2 * ChargeShotRecastMs);
            world.PutOnRecast(Wildfire, BurstRecastMs - 11_000);
        });

        Assert.InRange(trace.First(x => x.Id == DoubleCheck).Ms, 10_000, 20_000);
        Assert.InRange(trace.First(x => x.Id == Checkmate).Ms, 10_000, 20_000);
        Assert.True(trace.First(x => x.Id == Hypercharge).Ms >= 10_000);
    }

    // 本拍只能清一层，下一拍第一插清另一层，第二插才能超荷。
    [Theory]
    [InlineData(11_800, false)]
    [InlineData(12_099, false)]
    [InlineData(12_100, true)]
    public void ChargeDrainAccountsForBothLocksWhenHeatNeedsTheNextSecondWeave(int wildfireMs, bool shouldDrain)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or HeatBlast or SplitShot or GaussRound or Ricochet or Wildfire,
                state => state.CanonicalId switch
                {
                    GaussRound or Ricochet => state with { CurrentCharges = 2, MaximumCharges = 3, NextChargeRemainingMs = 22_000 },
                    Wildfire => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = wildfireMs },
                    _ => state,
                });
            var frame = SingleTargetFrame(113_200, 900, states, GaugeMax);
            frame = frame with
            {
                Party = BuildMachinistBardParty(),
                ExecutionWindow = frame.ExecutionWindow with
                {
                    ConfirmedWeaveCount = 1, RemainingWeaveCapacity = 1, WeaveLockBudgetMs = 600,
                },
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (shouldDrain)
            {
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Contains(states.Single(s => s.ActionKey == result.Intent.ActionKey).ResolvedId, new uint?[] { DoubleCheck, Checkmate });
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            }
        });
    }

    // 团辅前最后一个可用插槽：能恰好补满就等，下一发会截断时先召唤。
    [Theory]
    [InlineData(80, AirAnchor, false)]
    [InlineData(90, AirAnchor, true)]
    [InlineData(90, ChainSaw, true)]
    [InlineData(100, AirAnchor, true)]
    public void QueenProtectsBatteryBeforeImminentSupport(byte battery, uint tool, bool summonFirst)
    {
        var party = BuildMachinistBardParty();

        var schedule = new TimelineSchedule(
            lengthMs: 240_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new TimelineBurstWindow(125_000, 145_000, TimelineBurstMode.Allowed)]);
        const long startMs = 122_000; // 距 125_000 团辅窗仅 3 秒。
        var trace = Run(6_000, enableBurst: true, party: party, timeline: schedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = startMs });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge { Battery = battery }
                });
                world.PutOnRecast(SplitShot, BaseGcdMs - 1_000);
                foreach (var action in new[] { Drill, ChainSaw, AirAnchor, Reassemble, Wildfire, BarrelStabilizer })
                    world.PutOnRecast(action, 0);
                world.PutOnRecast(tool, (tool == AirAnchor ? AirAnchorRecastMs : ChainSawRecastMs) - 1_000);
                if (summonFirst)
                    world.PutOnRecast(BarrelStabilizer, BurstRecastMs);
                world.PutOnRecast(GaussRound, ChargeShotRecastMs);
                world.PutOnRecast(Ricochet, ChargeShotRecastMs);
            },
            onFrame: (world, elapsed) =>
            {
                world.SetEncounter(world.Encounter with { CombatElapsedMs = startMs + elapsed });
                if (elapsed == 3_000)
                    world.SetStatuses([new StatusSnapshot(SimulatedPlayer.Default.ObjectId, 141, 1002, 20_000, 0)]);
            });

        var queen = Assert.Single(trace, x => x.Id == AutomatonQueen);
        var producer = Assert.Single(trace, x => x.Id == tool);
        Assert.Equal(summonFirst, queen.Ms < producer.Ms);
        if (!summonFirst)
            Assert.InRange(queen.Ms, 3_000, 5_000);
        AssertNoBatteryWaste(trace, battery);
    }

    [Theory]
    [InlineData(90, false, false)]
    [InlineData(100, false, true)]
    [InlineData(90, true, false)]
    public void QueenAccountsForComboFinisherAtSupport(byte battery, bool activeBuff, bool summonFirst)
    {
        var start = activeBuff ? 125_000 : 121_000;
        var trace = Run(6_000, true, party: BuildMachinistBardParty(), prepare: world =>
        {
            PrepareBatteryCombo(world, battery);
            if (activeBuff)
                world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, 141, 1002, 20_000, 0)]);
        }, onFrame: (world, elapsed) =>
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = start + elapsed }));

        var clean = trace.First(x => x.Id == HeatedCleanShot);
        var queen = Assert.Single(trace, x => x.Id == AutomatonQueen);
        Assert.Equal(summonFirst, queen.Ms < clean.Ms);
    }

    // 飞锯后仍保有第二段连击时，掘地可顺延一拍先补满电量；整备或临期掘地不可让位。
    [Theory]
    [InlineData(20_000, false, true, "auto")]
    [InlineData(3_000, false, false, "auto")]
    [InlineData(20_000, true, false, "auto")]
    [InlineData(20_000, false, false, "90")]
    public void QueenFillsWithCleanBeforeSafeExcavatorOnly(int procMs, bool reassembled, bool fill, string mode)
    {
        var trace = Run(6_000, false, robotBattery: mode, prepare: world =>
        {
            PrepareBatteryCombo(world, 70);
            world.PutOnRecast(ChainSaw, ChainSawRecastMs);
            world.Advance(BaseGcdMs);
            Assert.True(world.TryUseAction(ChainSaw, MemActionKind.Action, ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
            // 先让飞锯的延迟状态生效，再设置待测的掘地剩余时间。
            world.Advance(600);
            var player = world.Player.ObjectId;
            var proc = new StatusSnapshot(player, ExcavatorReady, player, procMs, 1);
            world.SetStatuses(reassembled ? [proc, new StatusSnapshot(player, Reassembled, player, 5_000, 1)] : [proc]);
        });

        var queen = Assert.Single(trace, x => x.Id == AutomatonQueen);
        var clean = trace.First(x => x.Id == HeatedCleanShot);
        var excavator = Assert.Single(trace, x => x.Id == Excavator);
        Assert.True(queen.Ms < excavator.Ms);
        Assert.Equal(fill, clean.Ms < queen.Ms);
        Assert.Equal(fill, clean.Ms < excavator.Ms);
    }

    // 真实团辅将在补满后下一拍前过期时，不把高威力掘地飞轮挪到连击三段之后。
    [Theory]
    [InlineData(2_400, false)]
    [InlineData(10_000, true)]
    public void QueenDoesNotSwapCleanBeforeExcavatorWhenRaidBuffWouldExpire(int buffMs, bool swapCleanFirst)
    {
        var trace = Run(6_000, true, party: BuildMachinistBardParty(), prepare: world =>
        {
            PrepareBatteryCombo(world, 70);
            world.PutOnRecast(ChainSaw, ChainSawRecastMs);
            world.Advance(BaseGcdMs);
            Assert.True(world.TryUseAction(ChainSaw, MemActionKind.Action, ResolvedActionTarget.ForObjectId(DummyId)).Succeeded);
            world.Advance(600);
            var player = world.Player.ObjectId;
            world.SetStatuses([
                new StatusSnapshot(player, ExcavatorReady, player, 20_000, 1),
                new StatusSnapshot(player, 141, 1002, buffMs, 0)
            ]);
        });

        var queen = Assert.Single(trace, x => x.Id == AutomatonQueen);
        var clean = trace.First(x => x.Id == HeatedCleanShot);
        var excavator = Assert.Single(trace, x => x.Id == Excavator);
        Assert.True(queen.Ms < excavator.Ms);
        Assert.Equal(swapCleanFirst, clean.Ms < excavator.Ms);
    }

    // 奇数分钟 50 电且下轮锚/锯能对上 2 分钟团辅时提前召唤，禁爆发或目标提前退场时保持不动。
    [Theory]
    [InlineData(true, 220_000, true)]
    [InlineData(true, 140_000, false)]
    [InlineData(false, 220_000, false)]
    public void QueenRebuildsAtFiftyBatteryBeforeTwoMinuteSupportWindow(bool enableBurst, long fightDurationMs, bool expectsSummon)
    {
        const long startMs = 83_000;
        var schedule = new TimelineSchedule(fightDurationMs, [], [], [], []);
        var trace = Run(2_000, enableBurst, party: BuildMachinistBardParty(), timeline: schedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = startMs });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge { Battery = 50 } });
                world.PutOnRecast(SplitShot, 1_000);
                foreach (var action in new[] { Drill, Reassemble, AirAnchor, Wildfire, BarrelStabilizer, GaussRound, Ricochet })
                    world.PutOnRecast(action, 0);
                world.PutOnRecast(BarrelStabilizer, BurstRecastMs - (42_000 - 4_300));
                world.PutOnRecast(ChainSaw, ChainSawRecastMs - 42_000);
            },
            onFrame: (world, elapsed) => world.SetEncounter(world.Encounter with { CombatElapsedMs = startMs + elapsed }));

        Assert.Equal(expectsSummon, trace.Any(x => x.Id == AutomatonQueen));
    }

    // 90 电且下一拍将打空气锚时：爆发药可用则优先保住人偶防溢出，无爆发药时双插窗可先枪管后人偶。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OvercapQueenWinsBeforePotionAndBarrelInTwoWeaveWindow(bool autoPotion)
    {
        const long startMs = 4_500; // 距 1_000 + 4_000 = 5_000 团辅仅 500ms（<= 600ms 单插预算），双插窗充裕。
        var schedule = new TimelineSchedule(
            lengthMs: 240_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new TimelineBurstWindow(1_000, 25_000, TimelineBurstMode.Allowed)]);
        var trace = Run(4_000, enableBurst: true, party: BuildMachinistBardParty(), timeline: schedule, potion: autoPotion,
            prepare: world =>
            {
                var enemy = EnemyEntity(DummyId, new(0, 0, 3));
                world.SetEntities([PlayerEntity(), enemy with { Snapshot = enemy.Snapshot with { IsBoss = true, IsDummy = false } }]);
                world.Declare(SimulatedPotions.Dexterity);
                world.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = startMs, DutyState = DutyState.InProgress });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge { Battery = 90 } });
                world.PutOnRecast(SplitShot, 500);
                foreach (var action in new[] { Drill, ChainSaw, Reassemble, GaussRound, Ricochet })
                    world.PutOnRecast(action, 0);
                world.PutOnRecast(BarrelStabilizer, BurstRecastMs);
                world.PutOnRecast(AirAnchor, AirAnchorRecastMs - 2_000);
                world.PutOnRecast(Wildfire, BurstRecastMs - 4_000);
            },
            onFrame: (world, elapsed) =>
            {
                world.SetEncounter(world.Encounter with { CombatElapsedMs = startMs + elapsed });
                if (elapsed == 500)
                    world.SetStatuses([new StatusSnapshot(SimulatedPlayer.Default.ObjectId, 141, 1002, 20_000, 0)]);
            });

        var queen = Assert.Single(trace, x => x.Id == AutomatonQueen);
        var anchor = Assert.Single(trace, x => x.Id == AirAnchor);
        Assert.True(queen.Ms < anchor.Ms);
        AssertNoBatteryWaste(trace, 90);
        if (autoPotion)
        {
            Assert.DoesNotContain(trace, x => x.Ms < queen.Ms && x.Id is SimulatedPotions.DexterityPotionItemId or BarrelStabilizer);
        }
        else
        {
            var barrel = Assert.Single(trace, x => x.Id == BarrelStabilizer);
            Assert.True(barrel.Ms < queen.Ms);
        }
    }

    private static void AssertNoBatteryWaste((long Ms, uint Id, SimulatedActionKind Kind)[] trace, int initialBattery)
    {
        var battery = initialBattery;
        foreach (var (ms, id, _) in trace)
        {
            if (id is AutomatonQueen or RookAutoturret)
                battery = 0;
            else if (id is AirAnchor or ChainSaw or Excavator or HotShot)
                battery += ToolBattery;
            else if (id is CleanShot or HeatedCleanShot)
                battery += ComboBattery;

            Assert.True(battery <= GaugeMax, $"Battery overcap at {ms}ms after action {id}: {battery}.");
        }
    }

    private static void PrepareBatteryCombo(SimulatedCombatWorld world, byte battery)
    {
        var target = ResolvedActionTarget.ForObjectId(DummyId);
        world.PutOnRecast(SplitShot, BaseGcdMs);
        Assert.True(world.TryUseAction(HeatedSplitShot, MemActionKind.Action, target).Succeeded);
        world.Advance(BaseGcdMs);
        Assert.True(world.TryUseAction(HeatedSlugShot, MemActionKind.Action, target).Succeeded);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
        {
            Machinist = new MachinistGauge { Battery = battery }
        });
        foreach (var action in new[] { Drill, ChainSaw, AirAnchor, Reassemble, Wildfire, BarrelStabilizer })
            world.PutOnRecast(action, 0);
    }

    // 距团辅 30–45s 且该团辅窗未被时间轴禁止时，双将／将死保留 1 层提前入团辅；若时间轴禁止该窗则不提前留层。
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ChargeShotReservesOneChargeEarlyOnlyWhenUpcomingSupportIsAllowed(bool windowAllowed, bool expectsImmediateSpend)
    {
        var party = BuildMachinistBardParty();

        const long startMs = 85_000; // 距 125_000 团辅窗正好 40 秒（处于 30-45s 提前留 1 层区间）。
        var schedule = windowAllowed
            ? new TimelineSchedule(240_000, [], [], [], [new TimelineBurstWindow(122_000, 145_000, TimelineBurstMode.Allowed)])
            : new TimelineSchedule(240_000, [], [], [], [new TimelineBurstWindow(155_000, 180_000, TimelineBurstMode.Allowed)]);
        var trace = Run(2_000, enableBurst: true, party: party, timeline: schedule,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = startMs });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge { Heat = 0, Battery = 0 } });
                world.PutOnRecast(SplitShot, BaseGcdMs - 1_800);
                foreach (var action in new[] { AirAnchor, Drill, ChainSaw, Reassemble, Wildfire, BarrelStabilizer })
                    world.PutOnRecast(action, 0);
                // 恰好 1 层双将、0 层将死。
                world.PutOnRecast(GaussRound, ChargeShotRecastMs);
                world.PutOnRecast(Ricochet, 0);
            },
            onFrame: (world, elapsed) => world.SetEncounter(world.Encounter with { CombatElapsedMs = startMs + elapsed }));

        Assert.Equal(expectsImmediateSpend, trace.Any(x => x.Id == DoubleCheck));
    }

    // 660 秒长测（覆盖 0/2/4/6/8/10 分钟 6 轮爆发）与关键野火插槽处注入 500ms 单次掉帧，验证无失败、无永久锁热、六发野火稳定。
    [Fact]
    public void LongFightSixSixtySecondsAndLagSpikePreserveSixWildfiresWithoutStall()
    {
        var party = BuildMachinistBardParty();
        var schedule = new TimelineSchedule(660_000, [], [], [], []);
        var trace = Run(660_000, enableBurst: true, stepMs: 100, party: party, timeline: schedule,
            prepare: world => world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 }),
            onFrame: (world, elapsed) =>
            {
                // 在第 2 分钟爆发窗口前注入一次 500ms 模拟卡顿，观察是否仍能恢复并打满后续全部爆发。
                if (elapsed == 125_000)
                    world.Advance(400);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.MonotonicTimeMs });
            });

        var wildfires = trace.Where(x => x.Id == Wildfire).ToArray();
        Assert.Equal(6, wildfires.Length);
        var gcds = trace.Where(x => x.Kind == SimulatedActionKind.Gcd).ToArray();
        foreach (var wf in wildfires)
        {
            var hits = gcds.Count(x => x.Ms > wf.Ms && x.Ms < wf.Ms + WildfireDurationMs);
            Assert.Equal(6, hits);
        }
        Assert.True(trace.Count(x => x.Id == AirAnchor) >= 16);
        Assert.True(trace.Count(x => x.Id == ChainSaw) >= 11);
        AssertNoBatteryWaste(trace, 0);
    }

    // 野火在 1s 确认，实际状态延迟到 12.1s 才消失。超过名义到期时间后只允许未配对的一组开超荷。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WildfireStatusTailOnlyAllowsAnUnspentPair(bool paired)
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = WildfirePairStates(rotation.ActionCatalog.Entries);
            var history = WildfireHistory(paired);
            CombatFrame At(long nowMs, int gcdRemMs) => SingleTargetFrame(nowMs, gcdRemMs, states, HeatCost, gcdCycle: 22) with
            {
                Statuses = new[] { new StatusSnapshot(DummyId, WildfireStatus, SimulatedPlayer.Default.ObjectId, 12_100 - nowMs, 4) },
                ExecutionHistory = history
            };

            rotation.OnUpdate(At(9_800, 2_200), 1);
            var tail = At(11_100, 900);
            Assert.True(tail.ExecutionWindow.CanSubmitOgcd);
            rotation.OnUpdate(tail, 1);
            var result = rotation.Resolve(tail, ogcdKey, 1);
            if (paired)
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            else
            {
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal(MachinistActions.Hypercharge.Key, result.Intent.ActionKey);
            }
        });
    }

    // 同一拍对照能力技与排队决策。能配野火时留足 7.5s 过热和 180ms 余量，否则临近团辅仍须守住 4s 满层边界。
    [Theory]
    [InlineData(true, 0, 7_300, true)]
    [InlineData(true, 0, 7_680, true)]
    [InlineData(true, 0, 7_681, false)]
    [InlineData(true, 8_000, 6_000, false)]
    [InlineData(false, 0, 4_000, true)]
    [InlineData(false, 0, 4_001, false)]
    public void DrillDeferralMatchesBetweenOgcdAndQueuedGcdWindow(
        bool wildfireReady, int hyperchargeCooldownMs, int capAfterGcdMs, bool drillFirst)
    {
        InMachinistRotation((rotation, gcdKey, ogcdKey) =>
        {
            var canPair = wildfireReady && hyperchargeCooldownMs == 0;
            CombatFrame At(int gcdRemMs)
            {
                var gcdAtMs = canPair ? 115_400 : 120_000;
                var nowMs = gcdAtMs - gcdRemMs;
                var barrelCdMs = Math.Max(0, 125_000 - nowMs - 4_300);
                var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                    id => id is Drill or HotShot or ChainSaw or SplitShot or BarrelStabilizer || (wildfireReady && id is Wildfire or Hypercharge or HeatBlast),
                    state => state.CanonicalId switch
                    {
                        Drill => state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = capAfterGcdMs + gcdRemMs },
                        BarrelStabilizer => state with { IsUsable = barrelCdMs == 0, IsOffCooldown = barrelCdMs == 0, CooldownRemainingMs = barrelCdMs },
                        Hypercharge when hyperchargeCooldownMs > 0 => state with
                        {
                            IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = hyperchargeCooldownMs + gcdRemMs
                        },
                        HotShot or ChainSaw => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 20_000 },
                        _ => state,
                    });
                return SingleTargetFrame(nowMs, gcdRemMs, states, HeatCost) with { Party = BuildMachinistBardParty() };
            }

            var weave = At(900);
            Assert.True(weave.ExecutionWindow.CanSubmitOgcd);
            rotation.OnUpdate(weave, 1);
            var ogcd = rotation.Resolve(weave, ogcdKey, 1);
            if (!canPair || drillFirst)
                Assert.Equal(ResolverOutcome.NoDecision, ogcd.Outcome);
            else
            {
                Assert.Equal(ResolverOutcome.Execute, ogcd.Outcome);
                Assert.Equal(MachinistActions.Wildfire.Key, ogcd.Intent.ActionKey);
            }

            var queued = At(400);
            Assert.True(queued.ExecutionWindow.CanSubmitGcd);
            rotation.OnUpdate(queued, 1);
            var gcd = rotation.Resolve(queued, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
            Assert.Equal(drillFirst ? MachinistActions.Drill.Key : MachinistActions.Split.Key, gcd.Intent.ActionKey);
        });
    }

    private static CombatFrame SingleChargeDrillFrame(IRotationCallbackHost rotation, int nowMs)
    {
        var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is Drill or SplitShot,
            state => state.CanonicalId == Drill
                ? state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 19_000 }
                : state);
        return SingleTargetFrame(nowMs, 0, states, 0) with { Party = BuildMachinistBardParty() };
    }

    // 时间轴爆发窗自 125s 开启，已生效的 25s 易伤在 115s 直接放行钻头；未易伤时则保留至 125s 爆发窗。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActiveWorldVulnerabilityReleasesDrillBeforeExpectedPartyBuff(bool vulnerable)
    {
        var schedule = new TimelineSchedule(240_000, [], [], [],
            [new TimelineBurstWindow(125_000, 145_000, TimelineBurstMode.Allowed)]);
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var frame = SingleChargeDrillFrame(rotation, 115_000) with
            {
                WorldHints = vulnerable
                    ? new WorldHints { IsAvailable = true, NextVulnerableInMs = 0, NextVulnerableEndInMs = 25_000 }
                    : default
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(vulnerable ? MachinistActions.Drill.Key : MachinistActions.Split.Key, result.Intent.ActionKey);
        }, schedule);
    }

    // 125–145s 的团辅顺延到 145–165s，开窗后单层钻头不再等 160s 易伤。实测首轮晚 10s 时整组后移。
    [Theory]
    [InlineData(144_999, 160_000, 0, false)]
    [InlineData(145_000, 160_000, 0, true)]
    [InlineData(147_000, null, 0, true)]
    [InlineData(147_000, 160_000, 0, true)]
    [InlineData(165_000, 180_000, 0, false)]
    [InlineData(157_000, 170_000, 10_000, true)]
    public void DelayedPartyBuffReleasesDrillDespiteFutureWorldVulnerability(
        int nowMs, int? vulnerableAtMs, int driftMs, bool expectDrill)
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            if (driftMs > 0)
            {
                var opener = SingleChargeDrillFrame(rotation, 5_000 + driftMs);
                var buff = new StatusSnapshot(opener.Player.ObjectId, BardJobStatusIds.BattleVoice, 1002, 20_000, 0);
                rotation.OnUpdate(opener with { Statuses = new[] { buff } }, 1);
            }

            var frame = SingleChargeDrillFrame(rotation, nowMs) with
            {
                WorldHints = vulnerableAtMs is { } start
                    ? new WorldHints { IsAvailable = true, NextVulnerableInMs = start - nowMs, NextVulnerableEndInMs = start + 20_000 - nowMs }
                    : default
            };
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expectDrill ? MachinistActions.Drill.Key : MachinistActions.Split.Key, result.Intent.ActionKey);
        }, CreateDelayedSupportSchedule(135_000 + driftMs));
    }

    // 野火在 106s 转好，目标能否撑到 116s 与同一发 GCD 在排队窗内的采样时间无关。
    [Theory]
    [InlineData(115_999, Drill)]
    [InlineData(116_000, HeatedSplitShot)]
    [InlineData(116_200, HeatedSplitShot)]
    public void SoloDrillReserveUsesTheSameWildfireDeadlineThroughoutTheQueue(int despawnMs, uint expected)
    {
        var schedule = new TimelineSchedule(240_000, [], [],
            [new TimelineTarget("boss", (uint)DummyId, TimelineTargetRole.Focus, 0, despawnMs, [])], []);
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            foreach (var elapsed in new[] { 0, 200, 400 })
            {
                var states = BuildAvailableStates(rotation.ActionCatalog.Entries, id => id is Drill or Wildfire or SplitShot,
                    state => state.CanonicalId switch
                    {
                        Drill => state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 18_000 - elapsed },
                        Wildfire => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 6_000 - elapsed },
                        _ => state,
                    });
                var frame = SingleTargetFrame(100_000 + elapsed, 400 - elapsed, states, HeatCost);
                rotation.OnUpdate(frame, 1);
                var result = rotation.Resolve(frame, gcdKey, 1);
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal(expected, states.Single(s => s.ActionKey == result.Intent.ActionKey).ResolvedId);
            }
        }, schedule);
    }

    // 整备确认后状态尚未到达的空隙内，即使 AoeTargeting 缓存建议了毒菌冲击，也必须拦截不得消耗整备。
    [Fact]
    public void ReassemblePendingGapBlocksAoeTargetingBioblaster()
    {
        InMachinistRotation((rotation, gcdKey, _) =>
        {
            var entries = rotation.ActionCatalog.Entries;
            var bioblasterKey = entries.Single(e => e.CanonicalId == Bioblaster).Key;
            var confirmed = Confirmed(1, MachinistActions.Reassemble, SimulatedPlayer.Default.ObjectId, 2_000);
            var states = BuildAvailableStates(
                entries,
                id => id is Reassemble or Bioblaster or SpreadShot or SplitShot or Drill,
                customize: state => state.CanonicalId == Drill
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 5_000 }
                    : state);

            var frame = SingleTargetFrame(2_100, 200, states, 20, gcdCycle: 6) with
            {
                Entities = new[]
                {
                    EnemyEntity(DummyId, new(0, 0, 3)).Snapshot,
                    EnemyEntity(DummyId + 1, new(1, 0, 3.2f)).Snapshot,
                    EnemyEntity(DummyId + 2, new(-1, 0, 3.4f)).Snapshot,
                },
                AoeTargeting = new AoeTargetingDecision(DummyId, bioblasterKey, 500, 3),
                ExecutionHistory = new ExecutionHistory(new[] { confirmed })
            };

            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.NotEqual(bioblasterKey, result.Intent.ActionKey);
        });
    }

    // 80 级单体和满级三目标仍用过热弹，充能接近满层时须在野火前预先清一层。
    [Theory]
    [InlineData((byte)80, 1, GaussRound)]
    [InlineData((byte)100, 3, DoubleCheck)]
    public void PreWildfireChargePrepUsesTheAvailableShotForLevelAndPack(byte level, int targets, uint shot)
    {
        var trace = Run(15_000, true, level: level, stepMs: 16, prepare: world =>
        {
            PrepareBurstWeave(world, level);
            if (targets > 1)
                world.SetEntities(Pack(targets));
            world.PutOnRecast(GaussRound, 3 * ChargeShotRecastMs - 2_000);
            world.PutOnRecast(Ricochet, 0);
        });
        var wildfire = Assert.Single(trace, x => x.Id == Wildfire);
        Assert.Contains(trace, x => x.Ms < wildfire.Ms && x.Id == shot);
    }

    // 推迟野火等待双插末尾时若会跨出时间轴允许爆发窗，应立刻施放野火而不是等到被禁止。
    [Fact]
    public void LateWildfireWaitDoesNotCrossTimelineBurstEnd()
    {
        var schedule = new TimelineSchedule(60_000, [], [], [],
            [new TimelineBurstWindow(0, 1_750, TimelineBurstMode.Allowed)]);
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Wildfire or Hypercharge or HeatBlast or HotShot or ChainSaw or Drill or Reassemble or BarrelStabilizer,
                state => state.CanonicalId is HotShot or ChainSaw or Drill or Reassemble or BarrelStabilizer
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 20_000 }
                    : state);
            var frame = SingleTargetFrame(1_500, 1_800, states, HeatCost, gcdCycle: 3);
            rotation.OnUpdate(frame, 1);
            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(MachinistActions.Wildfire.Key, result.Intent.ActionKey);
        }, schedule);
    }

    // 整备到达空隙期间：全金属爆发不消耗整备（继续保护），掘地飞轮消耗整备（立刻放行）。
    [Fact]
    public void ReassemblePendingClearsOnExcavatorActualIdButNotFullMetalField()
    {
        InMachinistRotation((rotation, _, ogcdKey) =>
        {
            var states = BuildAvailableStates(rotation.ActionCatalog.Entries,
                id => id is Hypercharge or Reassemble or SplitShot or HeatBlast);
            CombatFrame MakeFrame(long nowMs, params ExecutionHistoryEntry[] history) =>
                SingleTargetFrame(nowMs, 1_800, states, HeatCost) with { ExecutionHistory = new ExecutionHistory(history) };

            var reassemble = Confirmed(1, MachinistActions.Reassemble, SimulatedPlayer.Default.ObjectId, 2_000);
            var fullMetal = Confirmed(2, MachinistActions.FullMetal, DummyId, 2_100);
            var afterFullMetal = MakeFrame(2_150, reassemble, fullMetal);
            rotation.OnUpdate(afterFullMetal, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(afterFullMetal, ogcdKey, 1).Outcome);

            var afterExcavator = MakeFrame(2_250, reassemble, fullMetal, Confirmed(3, MachinistActions.Excavator, DummyId, 2_200));
            rotation.OnUpdate(afterExcavator, 1);
            var afterResult = rotation.Resolve(afterExcavator, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, afterResult.Outcome);
            Assert.Equal(MachinistActions.Hypercharge.Key, afterResult.Intent.ActionKey);
        });
    }

    private static PartyMemberSnapshot[] BuildMachinistBardParty() =>
    [
        new(1, SimulatedPlayer.Default.ObjectId, JobId.Machinist, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        new(2, 1002, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
    ];

    private static TimelineSchedule CreateDelayedSupportSchedule(long startMs) => new(
        lengthMs: 240_000,
        segments: [],
        dotBlacklist: [],
        targets: [],
        burstWindows: [new TimelineBurstWindow(startMs + 10_000, startMs + 30_000, TimelineBurstMode.Allowed)]);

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
    public void SummonAndOverdriveUseOneRecastWithoutSpendingNewBattery()
    {
        var world = new SimulatedCombatWorld();
        Seed(world);
        world.SetGauge(BatteryGauge(80));
        world.Advance(BaseGcdMs);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(DummyId);
        Assert.True(world.TryUseAction(AutomatonQueen, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        Assert.Equal(QueenRecastMs, world.GetCooldownMs(QueenOverdrive));
        world.Advance(BaseGcdMs);
        Assert.True(world.TryUseAction(AirAnchor, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(QueenRecastMs - BaseGcdMs);
        Assert.True(world.TryUseAction(QueenOverdrive, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.Equal(OverdriveRecastMs, world.GetCooldownMs(AutomatonQueen));
        world.Advance(1_000);
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.False(gauge.Machinist!.Value.IsRobotActive);
        Assert.Equal(ToolBattery, gauge.Machinist.Value.Battery);
        Assert.Equal(80, gauge.Machinist.Value.LastSummonBatteryPower);
        Assert.False(world.TryUseAction(QueenOverdrive, MemActionKind.Action, enemy).Succeeded);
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

            spendResult = gcdHandler(framed with { DungeonSaveBurstDisabled = true }, new ResolverContext(1, default));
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
        Assert.DoesNotContain("dungeon-save-burst", controlsPane.ItemKeys);
        Assert.DoesNotContain(ui.Controls, control => control.Key == "dungeon-save-burst");
        Assert.DoesNotContain("potion", controlsPane.ItemKeys);
        Assert.DoesNotContain(ui.Controls, control => control.Key == "potion");
        Assert.DoesNotContain("wildfire-boss-only", ui.Panes.SelectMany(static p => p.ItemKeys));
        Assert.True(frozen.CommandHandlers.ContainsKey("util.interrupt"));
    }

    [Fact]
    public void PotionSettingIsOptInAndConsumesDexterityPotionOnceInBurst()
    {
        static void Prepare(SimulatedCombatWorld world)
        {
            world.Declare(SimulatedPotions.Dexterity);
            world.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        }

        var disabledTrace = Run(20_000, enableBurst: true, potion: false, prepare: Prepare);
        Assert.DoesNotContain(disabledTrace, x => x.Id == SimulatedPotions.DexterityPotionItemId);

        var enabledTrace = Run(20_000, enableBurst: true, potion: true, prepare: Prepare,
            inspect: world => Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out _)));
        Assert.Single(enabledTrace, x => x.Id == SimulatedPotions.DexterityPotionItemId);
    }

    [Fact]
    public void PotionYieldsToOverheatWildfirePairingAndSecondWeaveSlot()
    {
        var scenario = new PotionScenario();

        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            var window = OpenMachinistWindow() with { GcdRemainingMs = 1_200 };
            var baseline = frame with { ExecutionWindow = window };
            var result = scenario.Resolve(baseline);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal("potion", result.Intent.ActionKey.Value);

            void AssertNoPotion(CombatFrame candidate) =>
                Assert.NotEqual("potion", scenario.Resolve(candidate).Intent.ActionKey.Value);

            AssertNoPotion(baseline with { ExecutionWindow = window with { GcdRemainingMs = 600 } });
            AssertNoPotion(baseline with { ExecutionWindow = window with { ConfirmedWeaveCount = 1 } });
            AssertNoPotion(baseline with { ExecutionWindow = window with { SubmittedWeaveReservations = 1 } });
            AssertNoPotion(baseline with { ExecutionWindow = window with { GcdDurationMs = BlazingGcdMs } });
            AssertNoPotion(baseline with
            {
                JobGauge = new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
                {
                    Machinist = new MachinistGauge(0, 0, true, false, 6_000, 0, 0)
                }
            });
            AssertNoPotion(baseline with
            {
                Statuses = new[] { new StatusSnapshot(DummyId, WildfireStatus, frame.Player.ObjectId, 8_000, 0) },
                StatusIndex = default
            });
        }));

        scenario.PrepareWildfirePair(airAnchorRemainingMs: AirAnchorRecastMs);
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            var window = OpenMachinistWindow() with { GcdRemainingMs = 1_200 };
            var result = scenario.Resolve(frame with { ExecutionWindow = window });
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal("wildfire", result.Intent.ActionKey.Value);
        }));
    }

    // 旧职业开关与宿主相反。空气锚阻止野火配对时，只有宿主开关能允许第一插喝药。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PotionCanUseFirstWeaveWhenAirAnchorPreventsWildfirePairing(bool autoPotion)
    {
        var scenario = new PotionScenario(legacyPotion: !autoPotion);
        scenario.PrepareWildfirePair(airAnchorRemainingMs: 3_000);
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            var window = OpenMachinistWindow() with { GcdRemainingMs = 1_200 };
            var result = scenario.Resolve(frame with { ExecutionWindow = window }, autoPotion);
            Assert.Equal(autoPotion, result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey == MachinistActions.Potion.Key);
        }));
    }

    [Fact]
    public void SoloPotionWindowFollowsDelayedWildfireInsteadOfCombatStart()
    {
        var scenario = new PotionScenario();
        scenario.World.PutOnRecast(Wildfire, 0);
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            static CombatFrame WithCooldowns(CombatFrame source, long wildfireCdMs, long barrelCdMs)
            {
                var copy = source.ActionStates.ToArray();
                for (var i = 0; i < copy.Length; i++)
                {
                    if (copy[i].CanonicalId == Wildfire)
                        copy[i] = copy[i] with { IsUsable = wildfireCdMs == 0, IsOffCooldown = wildfireCdMs == 0, CooldownRemainingMs = wildfireCdMs };
                    else if (copy[i].CanonicalId == BarrelStabilizer)
                        copy[i] = copy[i] with { IsUsable = barrelCdMs == 0, IsOffCooldown = barrelCdMs == 0, CooldownRemainingMs = barrelCdMs };
                }

                return source with { ActionStates = copy };
            }

            scenario.Observe(PotionScenario.At(frame, 65_000,
                new StatusSnapshot(DummyId, WildfireStatus, frame.Player.ObjectId, 10_000, 0)));
            // 以 65 秒的野火为锚，覆盖本轮 22 秒尾界与后续基于自身真实冷却的 2.5 秒开窗边界。
            var coolingFrame = WithCooldowns(frame, wildfireCdMs: 60_000, barrelCdMs: 60_000);
            Assert.True(scenario.WouldUsePotionAt(coolingFrame, 87_000));
            Assert.False(scenario.WouldUsePotionAt(coolingFrame, 87_001));
            Assert.False(scenario.WouldUsePotionAt(coolingFrame, 125_000));
            Assert.False(scenario.WouldUsePotionAt(WithCooldowns(frame, wildfireCdMs: 2_501, barrelCdMs: 2_501), 182_499));
            Assert.True(scenario.WouldUsePotionAt(WithCooldowns(frame, wildfireCdMs: 2_500, barrelCdMs: 2_500), 182_500));
        }));
    }

    [Fact]
    public void PartyPotionTracksActualBuffStartAndWaitsForDriftedReapplication()
    {
        var scenario = new PotionScenario();
        scenario.World.SetParty(BuildMachinistBardParty());
        scenario.World.PutOnRecast(Wildfire, 0);
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            static CombatFrame WithCooldowns(CombatFrame source, long wildfireCdMs, long barrelCdMs)
            {
                var copy = source.ActionStates.ToArray();
                for (var i = 0; i < copy.Length; i++)
                {
                    if (copy[i].CanonicalId == Wildfire)
                        copy[i] = copy[i] with { IsUsable = wildfireCdMs == 0, IsOffCooldown = wildfireCdMs == 0, CooldownRemainingMs = wildfireCdMs };
                    else if (copy[i].CanonicalId == BarrelStabilizer)
                        copy[i] = copy[i] with { IsUsable = barrelCdMs == 0, IsOffCooldown = barrelCdMs == 0, CooldownRemainingMs = barrelCdMs };
                }

                return source with { ActionStates = copy };
            }

            var buff = new StatusSnapshot(frame.Player.ObjectId, BardJobStatusIds.BattleVoice, 1002, 20_000, 0);
            scenario.Observe(PotionScenario.At(frame, 65_000, buff));
            // 零取模与不盲信队友周期漂移：窗外无真实团辅且自身爆发在冷却时不喝药，自身枪管临近（<=5s）或真实团辅落地时立即喝药。
            var coolingFrame = WithCooldowns(frame, wildfireCdMs: 60_000, barrelCdMs: 60_000);
            Assert.False(scenario.WouldUsePotionAt(coolingFrame, 125_000));
            Assert.True(scenario.WouldUsePotionAt(WithCooldowns(frame, wildfireCdMs: 5_000, barrelCdMs: 700), 182_500));
            Assert.False(scenario.WouldUsePotionAt(coolingFrame, 185_100));
            Assert.True(scenario.WouldUsePotionAt(coolingFrame, 187_000, buff));
        }));
    }

    [Fact]
    public void PotionWaitsForWildfireToExpireAcrossTargetSwaps()
    {
        var scenario = new PotionScenario();
        scenario.World.SetEntities(Pack(2));
        scenario.World.PutOnRecast(Wildfire, 0);
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            var active = frame with
            {
                Header = new(5_000, 1, 1),
                ExecutionWindow = OpenMachinistWindow() with { GcdRemainingMs = 1_200 },
                Statuses = new[] { new StatusSnapshot(DummyId, WildfireStatus, frame.Player.ObjectId, 8_000, 0) },
                StatusIndex = default,
            };
            scenario.Observe(active);
            Assert.NotEqual("potion", scenario.Resolve(active).Intent.ActionKey.Value);

            // 切走后原目标的状态暂时不在快照里，已观测的野火仍应阻止喝药。
            var away = active with
            {
                Header = new(5_050, 2, 1), CurrentTarget = new CurrentTargetSnapshot(DummyId + 1), Statuses = default,
            };
            scenario.Observe(away);
            Assert.NotEqual("potion", scenario.Resolve(away).Intent.ActionKey.Value);
            var back = active with
            {
                Header = new(5_100, 3, 1),
                Statuses = new[] { new StatusSnapshot(DummyId, WildfireStatus, frame.Player.ObjectId, 7_900, 0) },
            };
            scenario.Observe(back);
            Assert.NotEqual("potion", scenario.Resolve(back).Intent.ActionKey.Value);

            var expired = away with { Header = new(13_000, 4, 1) };
            scenario.Observe(expired);
            Assert.Equal("potion", scenario.Resolve(expired).Intent.ActionKey.Value);
        }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PotionOnlyRespectsOwnManualWildfireOnAnotherTarget(bool mine)
    {
        var scenario = new PotionScenario();
        scenario.World.SetEntities(Pack(2));
        scenario.World.PutOnRecast(Wildfire, 0);
        var source = mine ? SimulatedPlayer.Default.ObjectId : 1002UL;
        scenario.World.SetStatuses([new StatusSnapshot(DummyId + 1, WildfireStatus, source, 8_000, 0)]);
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            var current = frame with { ExecutionWindow = OpenMachinistWindow() with { GcdRemainingMs = 1_200 } };
            scenario.Observe(current);
            Assert.Equal(!mine, scenario.Resolve(current).Intent.ActionKey.Value == "potion");
        }));
    }

    [Fact]
    public void PotionWaitsForPendingWildfireOnAnotherTargetUntilRejected()
    {
        var scenario = new PotionScenario();
        scenario.World.SetEntities(Pack(2));
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            var submitted = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, MachinistActions.Wildfire.Key,
                Wildfire, frame.Player.ObjectId, DummyId + 1, null, 4_900, ExecutionHistoryState.Submitted,
                ExecutionEvidenceKind.RequestAccepted);
            var pending = frame with
            {
                Header = new(5_000, 1, 1),
                ExecutionWindow = OpenMachinistWindow() with { GcdRemainingMs = 1_200 },
                ExecutionHistory = new ExecutionHistory(new[] { submitted }),
            };
            // 在追踪器观测前，提交历史也应保护刚切走的野火。
            Assert.NotEqual("potion", scenario.Resolve(pending).Intent.ActionKey.Value);
            var rejected = new ExecutionHistoryEntry(2, submitted.AttemptId, null, MachinistActions.Wildfire.Key,
                Wildfire, frame.Player.ObjectId, DummyId + 1, null, 5_050, ExecutionHistoryState.Rejected,
                ExecutionEvidenceKind.HostCancellation);
            var retry = pending with
            {
                Header = new(5_100, 2, 1),
                ExecutionHistory = new ExecutionHistory(new[] { submitted, rejected }),
            };
            scenario.Observe(retry);
            Assert.Equal("potion", scenario.Resolve(retry).Intent.ActionKey.Value);
        }));
    }

    [Theory]
    [InlineData(8_900, true, false)]  // 生效于 1_000ms，早于死亡。
    [InlineData(9_400, true, false)]  // 生效于 1_500ms，与死亡同帧。
    [InlineData(9_800, false, false)] // 复活后手动施放。
    [InlineData(8_900, true, true)]
    [InlineData(9_800, false, true)]
    public void PotionIgnoresOnlyWildfireAppliedBeforeOrAtDeath(int remainingMs, bool canUsePotion, bool switched)
    {
        var scenario = new PotionScenario();
        scenario.World.SetEntities(Pack(2));
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            scenario.Observe(frame with { Header = new(1_500, 1, 1), Player = frame.Player with { IsDead = true } });
        }));
        if (switched)
            scenario.World.SetCurrentTarget(DummyId + 1);
        scenario.World.SetStatuses([new StatusSnapshot(DummyId, WildfireStatus, SimulatedPlayer.Default.ObjectId, remainingMs, 0)]);
        Assert.True(scenario.Publisher.TryPublish(frame =>
        {
            var revived = frame with
            {
                Header = new(2_100, 2, 1),
                ExecutionWindow = OpenMachinistWindow() with { GcdRemainingMs = 1_200 },
            };
            scenario.Observe(revived);
            var result = scenario.Resolve(revived);
            Assert.Equal(canUsePotion, result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey.Value == "potion");
        }));
    }

    // 每个场景独立加载策略，避免上次死亡或野火记忆影响下一次决策。
    private sealed class PotionScenario
    {
        private readonly FrozenRotation _rotation = LoadFrozenMachinistRotation();
        private readonly ResolverCallback _ogcd;
        private readonly ResolverContext _context;

        public SimulatedCombatWorld World { get; } = new();
        public CombatFramePublisher Publisher { get; }

        public PotionScenario(bool? legacyPotion = null)
        {
            _context = legacyPotion is { } enabled
                ? new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
                {
                    ["potion"] = SettingValue.FromBool(enabled),
                })
                : new ResolverContext(1, default);
            var ogcdKey = _rotation.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key;
            _ogcd = _rotation.ResolverHandlers[ogcdKey];
            Seed(World);
            World.Declare(SimulatedPotions.Dexterity);
            World.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
            World.PutOnRecast(BarrelStabilizer, 0);
            World.SetEncounter(World.Encounter with { InCombat = true, CombatElapsedMs = 5_000 });
            Publisher = new CombatFramePublisher(World, new TargetMemory());
            Publisher.ConfigureActions([.. _rotation.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
                e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        }

        public void PrepareWildfirePair(long airAnchorRemainingMs)
        {
            World.SetGauge(new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge { Heat = HeatCost }
            });
            World.PutOnRecast(AirAnchor, AirAnchorRecastMs - airAnchorRemainingMs);
            World.PutOnRecast(ChainSaw, 0);
            World.PutOnRecast(Drill, 0);
            World.PutOnRecast(GaussRound, ChargeShotRecastMs);
            World.PutOnRecast(Ricochet, ChargeShotRecastMs);
        }

        public static CombatFrame At(CombatFrame frame, long ms, params StatusSnapshot[] statuses) => frame with
        {
            Header = frame.Header with { SampledAtMs = ms },
            Encounter = frame.Encounter with { CombatElapsedMs = ms },
            ExecutionWindow = OpenMachinistWindow() with { GcdRemainingMs = 1_200 },
            Statuses = statuses,
            StatusIndex = default
        };

        public bool WouldUsePotionAt(CombatFrame frame, long ms, params StatusSnapshot[] statuses)
        {
            var current = At(frame, ms, statuses);
            Observe(current);
            var result = Resolve(current);
            return result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey.Value == "potion";
        }

        public void Observe(CombatFrame frame) => _rotation.Update?.Invoke(frame, new LifecycleContext(1, default));
        public ResolverResult Resolve(CombatFrame frame, bool autoPotion = true) =>
            _ogcd(frame with { AutoPotionEnabled = autoPotion }, _context);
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
        bool potion = false, bool proactiveAttack = false,
        WorldHintsHooks? worldHintsHooks = null, bool autoAntiKnockback = false, bool noSplash = false)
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
            if (worldHintsHooks is not null)
                overrides.AddSingleton<IWorldHintsProvider>(new DelegateWorldHintsProvider(worldHintsHooks));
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

                overrides.AddSingleton<ICombatTimeline>(new MachinistLiveTimeline(timeline));
            }
        });
        try
        {
            var config = App.Resolve<Configuration>();
            config.CombatRoutine.SecondWindHpThresholdPercent = secondWindHp;
            config.CombatRoutine.AutoAntiKnockback = autoAntiKnockback;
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
            combat.IsProactiveAttackEnabled = proactiveAttack;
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
            if (noSplash)
                Assert.True(ui.SetControl("no-splash", SettingValue.FromBool(true)));
            config.CombatRoutine.AutoPotion = potion;
            ui.PublishFrame();
            targeting?.Invoke(targetSettings);
            combat.IsEnabled = schedulerEnabled;

            var trace = new List<(long, uint, SimulatedActionKind)>();
            // 起始连击等预置动作已执行，只记录本次调度期间的新请求。
            var recorded = world.ActionRequests;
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
            combat.IsProactiveAttackEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            ui.SetSetting("wildfire-boss-only", SettingValue.FromBool(false));
            config.CombatRoutine.SecondWindHpThresholdPercent = null;
            config.CombatRoutine.AutoAntiKnockback = false;
            ui.SetControl("robot-battery", SettingValue.FromOptionKey("auto"));
            if (noSplash)
                ui.SetControl("no-splash", SettingValue.FromBool(false));
            config.CombatRoutine.AutoPotion = false;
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

    private sealed class MachinistLiveTimeline(
        TimelineSchedule? current, TimelineBurstState state = default, long? hpForecastMs = null) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
        public TimelineBurstState BurstState { get; set; } = state;
        public TimelineDowntimeForecast DowntimeForecast { get; } = hpForecastMs is { } at
            ? new TimelineDowntimeForecast
            {
                IsValid = true,
                DowntimeAtMs = at,
                WindowFlags = TimelineWindowFlags.Untargetable,
                Source = TimelineDowntimeForecastSource.HpThreshold,
                TargetPhaseId = "retire",
            }
            : default;
    }

    private sealed record WorldHintsHooks(Func<int> SpecialModeType, Func<float> SpecialModeIn, Func<float> PredictedKnockbackIn);

    private sealed class DelegateWorldHintsProvider(WorldHintsHooks hooks) : IWorldHintsProvider
    {
        public bool IsActiveFor(in CombatFrame frame)
            => frame.Encounter is { DutyState: DutyState.InProgress, IsPvp: false };

        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
        {
            var modeType = hooks.SpecialModeType();
            var modeIn = hooks.SpecialModeIn();
            var suppress = modeType is 1 or 3 && float.IsFinite(modeIn) && modeIn <= 1.0f;
            var kbIn = hooks.PredictedKnockbackIn();
            long? kbAtMs = float.IsFinite(kbIn) && kbIn >= 0f && kbIn < 30f
                ? frame.Header.SampledAtMs + (long)Math.Round(kbIn * 1000f)
                : null;
            return new WorldHintsFrameOutput(
                WorldHints: new WorldHints
                {
                    IsAvailable = suppress || kbAtMs.HasValue,
                    ImminentSpecialMode = modeType switch
                    {
                        1 => WorldSpecialMode.Pyretic,
                        2 => WorldSpecialMode.NoMovement,
                        3 => WorldSpecialMode.Freezing,
                        _ => WorldSpecialMode.None,
                    },
                },
                SuppressActions: suppress,
                ForceCancelCast: suppress,
                KnockbackAtMs: kbAtMs);
        }
    }

    private class FuncDispatchProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?>? Handler { get; set; }
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => targetMethod is null ? null : Handler?.Invoke(targetMethod, args);
    }
}
