using System.Numerics;
using System.Runtime.Loader;
using System.Text.Json;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.RedMage;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>经宿主加载赤魔法师 ACR 与职业定义，检验起手、魔元平衡、近战/收尾连击、等级同步、控制面与减伤。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class RedMageCombatRunTests
{
    private const ulong Dummy = 10;
    private const ulong worldSelfId = 1;
    private const int FrameMs = 50;
    private const string PackageFolder = "RedMageAI";
    private const string RotationKey = "AEAssist.ACR.RedMageAI::ai.rdm";

    private const uint JoltId = 7503;
    private const uint VerthunderId = 7505;
    private const uint VeraeroId = 7507;
    private const uint ScatterId = 7509;
    private const uint VerthunderIIId = 16524;
    private const uint ImpactId = 16526;
    private const uint VerthunderIIIId = 25855;
    private const uint VeraeroIIIId = 25856;
    private const uint JoltIIIId = 37004;
    private const uint EnchantedRiposteId = 7527;
    private const uint EnchantedZwerchhauId = 7528;
    private const uint EnchantedRedoublementId = 7529;
    private const uint EnchantedMoulinetId = 7530;
    private const uint EnchantedMoulinetDeuxId = 37002;
    private const uint VerflareId = 7525;
    private const uint VerholyId = 7526;
    private const uint ScorchId = 16530;
    private const uint ResolutionId = 25858;
    private const uint GrandImpactId = 37006;
    private const uint FlecheId = 7517;
    private const uint ContreSixteId = 7519;
    private const uint EmboldenId = 7520;
    private const uint ManaficationId = 7521;
    private const uint ViceOfThornsId = 37005;
    private const uint PrefulgenceId = 37007;
    private const uint MagickBarrierId = 25857;
    private const uint AddleId = 7560;
    private const uint VercureId = 7514;
    private const uint VerraiseId = 7523;
    private const uint SwiftcastId = 7561;
    private const ulong InjuredAlly = 50;
    private const ulong DeadAlly = 60;
    private const uint EmboldenPartyStatusId = 1297;

    [Fact]
    public void ManaficationEnablesAllThreeBladesAtMaxRange()
    {
        var attempts = Run(100, 1, 32_000, countdownMs: 15_000, distance: 25f);
        var blades = attempts.Where(x => x.ActualId is ManaficationId or 45960 or 45961 or 45962
            or EnchantedRiposteId or EnchantedZwerchhauId or EnchantedRedoublementId).Select(x => x.ActualId).Take(4).ToArray();
        Assert.Equal(new uint[] { ManaficationId, 45960, 45961, 45962 }, blades);
    }

    [Theory]
    [InlineData(15000)]
    [InlineData(20000)]
    public void CountdownPrecastsVerthunderIIIAndExecutesBurstWithFinisherCombo(int countdown)
    {
        var attempts = Run(100, enemyCount: 1, duration: countdown + 33_000, countdownMs: countdown,
            expectCompletedOpener: true);
        var gcds = attempts.Where(x => x.ActionKind == ActionKind.Gcd).ToArray();

        uint[] expected = [7518, VerthunderIIIId, VeraeroIIIId, FlecheId, GrandImpactId, ContreSixteId, 7561, VeraeroIIIId, EmboldenId, ManaficationId, 45960, 7506, 45961, 16527, 45962, VerflareId, 16527, 7506, ScorchId, PrefulgenceId, ViceOfThornsId, ResolutionId];
        Assert.True(attempts.Select(a => a.ActualId).Take(expected.Length).SequenceEqual(expected), string.Join(", ", attempts.Take(23).Select(a => $"{a.ActualId}@{a.SubmittedAtMs}")));
        Assert.InRange(attempts[1].SubmittedAtMs, countdown - 4_500L, countdown - 4_500L + 10);

        Assert.Contains(attempts, x => x.ActualId == EmboldenId);
        Assert.Contains(attempts, x => x.ActualId == ManaficationId);
        Assert.Contains(attempts, x => x.ActualId == ViceOfThornsId);
        Assert.Contains(attempts, x => x.ActualId == PrefulgenceId);
        Assert.Contains(attempts, x => x.ActualId == FlecheId);
        Assert.Contains(attempts, x => x.ActualId == ContreSixteId);
        Assert.Contains(gcds, x => x.ActualId == 45960);
        Assert.Contains(gcds, x => x.ActualId == 45961);
        Assert.Contains(gcds, x => x.ActualId == 45962);
        Assert.Contains(gcds, x => x.ActualId is VerflareId or VerholyId);
        Assert.Contains(gcds, x => x.ActualId == ScorchId);
        Assert.Contains(gcds, x => x.ActualId == ResolutionId);
        Assert.Contains(gcds, x => x.ActualId == GrandImpactId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EarlyPullReleasesTheCountdownAndResumesDamageBeforeTheOriginalPrecast(bool playerInCombat)
    {
        const int earlyMs = 2_000;
        var attempts = Run(100, enemyCount: 1, duration: 8_000, countdownMs: 15_000,
            expectCompletedOpener: true, earlyPull: (earlyMs, playerInCombat));

        var gcd = Assert.Single(attempts, a => a.SubmittedAtMs < earlyMs + 1_500 && a.ActionKind == ActionKind.Gcd);
        Assert.InRange(gcd.SubmittedAtMs, earlyMs, earlyMs + 1_500);
        Assert.Equal(Dummy, gcd.TargetObjectId);
    }

    [Fact]
    public void PullWindowOpenWithoutCountdownPullUnblocksOpeningAttack()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var noCountdownPullCtx = new ResolverContext(1, default);
        var dummy = new EntitySnapshot[]
        {
            new(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5f), 0.5f, 0f,
                false, false, null, null, true, true, false, false, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];

        var idleFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: false, entities: dummy);
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(idleFrame, noCountdownPullCtx).Outcome);

        var activeCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 100 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 100 }
        };
        frozen.Update?.Invoke(activeCountdownFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(activeCountdownFrame, noCountdownPullCtx).Outcome);

        var pullWindowFrame = idleFrame with
        {
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = null }
        };
        frozen.Update?.Invoke(pullWindowFrame, lifecycleCtx);
        var decision = gcd(pullWindowFrame, noCountdownPullCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("jolt-iii", decision.Intent.ActionKey.Value);

        var zeroCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 0 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 0 }
        };
        frozen.Update?.Invoke(zeroCountdownFrame, lifecycleCtx);
        var zeroDecision = gcd(zeroCountdownFrame, noCountdownPullCtx);
        Assert.Equal(ResolverOutcome.Execute, zeroDecision.Outcome);
        Assert.Equal("jolt-iii", zeroDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void PrecombatEngagesPulledTargetImmediatelyAndUsesEnchantedRepriseWhileMoving()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];

        var pulledBoss = new EntitySnapshot[]
        {
            new EntitySnapshot(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 15f), 5.0f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, 901UL)
            {
                IsBoss = true
            }
        };
        var unpulledBoss = new EntitySnapshot[]
        {
            pulledBoss[0] with { InCombat = false, CurrentTargetObjectId = null }
        };

        // 1. 他人开怪后自身脱战且站稳：立即读激荡起手。
        var standingFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: false, entities: pulledBoss);
        frozen.Update?.Invoke(standingFrame, lifecycleCtx);
        var standingDecision = gcd(standingFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, standingDecision.Outcome);
        Assert.Equal("jolt-iii", standingDecision.Intent.ActionKey.Value);

        var interrupted = standingFrame with { Encounter = standingFrame.Encounter with { CountdownRemainingMs = 8_000 } };
        frozen.Update?.Invoke(interrupted, lifecycleCtx);
        Assert.Equal(standingDecision.Intent, gcd(interrupted, resolverCtx).Intent);

        // 2. 他人开怪后自身移动且持有魔元 >= 5/5：瞬发魔续斩立刻参战，不原地发愣。
        var movingWithMana = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(10, 10, 0), inCombat: false, entities: pulledBoss);
        movingWithMana = movingWithMana with { Player = movingWithMana.Player with { IsMoving = true } };
        frozen.Update?.Invoke(movingWithMana, lifecycleCtx);
        var movingDecision = gcd(movingWithMana, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, movingDecision.Outcome);
        Assert.Equal("enchanted-reprise", movingDecision.Intent.ActionKey.Value);

        // 3. 他人开怪后自身移动且魔元不足：不发硬读条。
        var movingNoMana = standingFrame with { Player = standingFrame.Player with { IsMoving = true } };
        frozen.Update?.Invoke(movingNoMana, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(movingNoMana, resolverCtx).Outcome);

        // 4. 目标未开怪时即便持有魔元移动也不得误开怪。
        var unpulledMoving = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(50, 50, 0), inCombat: false, entities: unpulledBoss);
        unpulledMoving = unpulledMoving with { Player = unpulledMoving.Player with { IsMoving = true } };
        frozen.Update?.Invoke(unpulledMoving, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(unpulledMoving, resolverCtx).Outcome);
    }

    [Theory]
    [InlineData(true, false, 1, 2)]
    [InlineData(false, true, 2, 1)]
    [InlineData(true, true, 1, 1)]
    public void OpenerSkipsReservedChargesAndCompletes(bool corps, bool displace, int dashes, int engagements)
    {
        var attempts = Run(100, 1, 45_000, countdownMs: 15_000, expectCompletedOpener: true, configure: ui =>
        {
            Assert.True(ui.SetSetting("reserve-corps", SettingValue.FromBool(corps)));
            Assert.True(ui.SetSetting("reserve-displacement", SettingValue.FromBool(displace)));
        });
        Assert.Equal(dashes, attempts.Count(x => x.ActualId == 7506));
        Assert.Equal(engagements, attempts.Count(x => x.ActualId == 16527));
        Assert.Contains(attempts, x => x.ActualId == ResolutionId);
    }

    [Fact]
    public void RegularBurstReservesDashAndSharedBackstepCharge()
    {
        var attempts = Run(100, 1, 20_000, configure: ui =>
        {
            Assert.True(ui.SetControl("auto-displacement", SettingValue.FromBool(true)));
            Assert.True(ui.SetSetting("reserve-corps", SettingValue.FromBool(true)));
            Assert.True(ui.SetSetting("reserve-displacement", SettingValue.FromBool(true)));
        });
        Assert.Single(attempts, x => x.ActualId == 7506);
        Assert.Equal(16527u, Assert.Single(attempts, x => x.ActualId is 16527 or 7515).ActualId);
    }

    [Theory]
    [InlineData(15, 1, false, new uint[] { JoltId, VeraeroId, JoltId })]
    [InlineData(50, 1, false, new uint[] { JoltId, VeraeroId, VerthunderId })]
    [InlineData(100, 1, false, new uint[] { JoltIIIId, VeraeroIIIId, 45960 })]
    [InlineData(100, 3, false, new uint[] { VerthunderIIId, ImpactId })]
    [InlineData(100, 3, true, new uint[] { JoltIIIId, VeraeroIIIId, 45960 })]
    public void FillerFollowsEffectiveLevelAndAoeSwitch(byte level, int enemyCount, bool disableAoe, uint[] expected)
    {
        var attempts = Run(level, enemyCount, duration: 10_000, disableAoe: disableAoe,
            prepare: world => world.SetEnemyList([Dummy]));
        var gcds = attempts.Where(x => x.ActionKind == ActionKind.Gcd).Select(x => x.ActualId).ToArray();
        Assert.Equal(expected, gcds.Take(expected.Length));
    }

    [Theory]
    [InlineData(45, 40, VerfireReadyStatus, AccelerationStatus, VeraeroIIIId)]
    [InlineData(40, 45, VerstoneReadyStatus, SwiftcastStatus, VerthunderIIIId)]
    [InlineData(33, 10, VerfireReadyStatus, DualcastStatus, VeraeroIIIId)]
    [InlineData(34, 10, VerfireReadyStatus, DualcastStatus, VerthunderIIIId)]
    [InlineData(90, 94, VerstoneReadyStatus, DualcastStatus, VerthunderIIIId)]
    [InlineData(90, 95, VerstoneReadyStatus, DualcastStatus, VeraeroIIIId)]
    public void BurstInstantAvoidsOverwritingSingleProcUnlessManaWouldImbalanceOrOverflow(
        byte white, byte black, uint proc, uint instant, uint expected)
    {
        var attempts = Run(100, enemyCount: 1, duration: 2_000, prepare: world =>
        {
            var self = world.Player.ObjectId;
            world.SetGauge(new(JobGaugeKind.RedMage, 1, null) { RedMage = new(white, black, 0) });
            world.SetStatuses([new(self, EmboldenSelfStatus, self, 15_000, 1),
                new(self, proc, self, 25_000, 1), new(self, instant, self, 8_000, 1)]);
        });

        Assert.Equal(expected, attempts.First(x => x.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Theory]
    [InlineData(28, 10, 1234u, VerholyId)]
    [InlineData(29, 10, 1234u, VerflareId)]
    [InlineData(10, 28, 1235u, VerflareId)]
    [InlineData(10, 29, 1235u, VerholyId)]
    public void FinisherAvoidsOverwritingSingleProcUnlessItWouldImbalanceMana(
        byte white, byte black, uint proc, uint expected)
    {
        var attempts = Run(100, enemyCount: 1, duration: 2_000, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.RedMage, 1, null) { RedMage = new(white, black, 3) });
            world.SetStatuses([new(world.Player.ObjectId, proc, world.Player.ObjectId, 25_000, 1)]);
        });

        Assert.Equal(expected, attempts.First(x => x.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void AoeDisabledDoesNotDeadlockWhenFinisherManaStacksOrComboAreActive()
    {
        var attempts = Run(100, enemyCount: 1, duration: 10_000, disableAoe: true, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.RedMage, 1, null) { RedMage = new(50, 50, 3) });
        });

        var gcds = attempts.Where(x => x.ActionKind == ActionKind.Gcd).Select(x => x.ActualId).ToArray();
        Assert.NotEmpty(gcds);
        Assert.Contains(gcds, id => id is VerflareId or VerholyId);
        Assert.Contains(gcds, id => id == ScorchId);
        Assert.Contains(gcds, id => id == ResolutionId);
        Assert.DoesNotContain(gcds, id => id is ScatterId or ImpactId or VerthunderIIId or EnchantedMoulinetId || id == RedMageActions.VeraeroII.CanonicalId);
    }

    [Fact]
    public void SustainedShortCooldownWeaveDelay()
    {
        // 850 咏速下 GCD 为 2450ms，硬读条 1960ms 加 100ms 读条后硬直共占 2060ms（仅余 390ms < 600ms，无插槽）：
        // 短冷却能力技若在前一发瞬发织入窗刚关闭（剩余 ~700ms）后转好，需跨过整发硬读条并等下一发连续咏唱瞬发 600ms 动画锁结束（~3750ms，同窗第二插槽 ~4350ms <= 4500ms）；
        // 二剑（1500ms）尾段转好并遇三剑（2200ms）鼓励 + 魔元化双插满载时同理（~3500..4100ms <= 4500ms），且全程总施放次数不减。
        var attempts = Run(100, 1, 295_000, countdownMs: 15_000);
        var delays = new List<string>();
        foreach (var (id, cooldown, minUses) in new[] { (FlecheId, 25_000, 10), (ContreSixteId, 35_000, 7) })
        {
            var uses = attempts.Where(a => a.ActualId == id).Select(a => a.SubmittedAtMs).ToArray();
            Assert.True(uses.Length >= minUses, $"Expected >= {minUses} uses of {id}, actual {uses.Length}.");
            foreach (var (before, after) in uses.Zip(uses.Skip(1)))
            {
                if (after < 45_000) continue;
                var delay = after - before - cooldown;
                if (delay > 4_500) delays.Add($"{id} at {after}: {delay} ms");
            }
        }
        Assert.Empty(delays);
    }

    [Fact]
    public void SustainedMaxRangeDoesNotBlockTheNextEmboldenAndManafication()
    {
        var attempts = Run(100, 1, 165_000, countdownMs: 15_000, distance: 25f);
        var repeat = attempts.Where(action => action.SubmittedAtMs >= 120_000).ToArray();
        Assert.Contains(repeat, action => action.ActualId == EmboldenId);
        Assert.Contains(repeat, action => action.ActualId == ManaficationId);
        Assert.Contains(repeat, action => action.ActualId == 45962);
    }

    [Fact]
    public void SustainedBurstCoversTwoResolutionsAfterOpener()
    {
        var attempts = Run(100, 1, 295_000, countdownMs: 15_000);
        var windows = attempts.Where(a => a.ActualId == EmboldenId).Skip(1).ToArray();
        Assert.Contains(attempts, a => a.ActualId == 7562 && a.SubmittedAtMs >= 45_000);
        Assert.True(windows.Length >= 2, string.Join(",", windows.Select(a => a.SubmittedAtMs)));
        foreach (var window in windows)
        {
            var previous = attempts.Last(a => a.ActionKind == ActionKind.Gcd && a.SubmittedAtMs < window.SubmittedAtMs);
            var next = attempts.Where(a => a.SubmittedAtMs > window.SubmittedAtMs).Take(2).ToArray();
            if (previous.ActualId == EnchantedZwerchhauId)
            {
                Assert.Equal(EnchantedRedoublementId, next[0].ActualId);
                Assert.Equal(ManaficationId, next[1].ActualId);
            }
            else
            {
                Assert.Equal(EnchantedRedoublementId, previous.ActualId);
                Assert.Equal(ManaficationId, next[0].ActualId);
            }
            var actions = attempts.Where(a => a.SubmittedAtMs >= window.SubmittedAtMs
                && a.SubmittedAtMs < window.SubmittedAtMs + 20_000).ToArray();
            Assert.True(actions.Count(a => a.ActualId == ResolutionId) >= 2,
                string.Join(", ", attempts.Where(a => a.SubmittedAtMs >= window.SubmittedAtMs - 20000 && a.SubmittedAtMs < window.SubmittedAtMs + 20000).Select(a => $"{a.ActualId}@{a.SubmittedAtMs - window.SubmittedAtMs}")));
        }
    }

    [Fact]
    public void SustainedCombatMaintainsBalancedManaAndRepeatsEmbolden()
    {
        var attempts = Run(100, enemyCount: 1, duration: 155_000, countdownMs: 15_000,
            inspect: world =>
            {
                Assert.True(world.TryReadGauge(out var payload));
                var gauge = payload.RedMage;
                Assert.NotNull(gauge);
                Assert.True(Math.Abs(gauge.Value.WhiteMana - gauge.Value.BlackMana) < 30,
                    $"Mana imbalance too large: W={gauge.Value.WhiteMana}, B={gauge.Value.BlackMana}");
            });
        var emboldens = attempts.Where(x => x.ActualId == EmboldenId).ToArray();
        Assert.Equal(2, emboldens.Length);
        Assert.InRange(emboldens[1].SubmittedAtMs - emboldens[0].SubmittedAtMs, 119_500, 126_000);
    }

    [Fact]
    public void DoesNotDelayEmboldenWhenPartyRedMageHasActiveEmbolden()
    {
        const ulong partyRedMage = 23;
        const int allyEmboldenExpiresAt = 16_000;
        var attempts = Run(100, enemyCount: 1, duration: 35_000, prepare: world =>
        {
            world.SetParty([new(2, partyRedMage, JobId.RedMage, 100, 100, 100, 10_000, 10_000, false)]);
            world.SetStatuses([new(world.Player.ObjectId, EmboldenPartyStatusId, partyRedMage, allyEmboldenExpiresAt, 1)]);
        });

        var embolden = Assert.Single(attempts, action => action.ActualId == EmboldenId);
        Assert.True(embolden.SubmittedAtMs < allyEmboldenExpiresAt,
            $"Embolden should not wait for ally Embolden; submitted at {embolden.SubmittedAtMs}ms.");
    }

    [Fact]
    public void AreaFillerFindsClusterWhenCurrentTargetIsAlone()
    {
        var attempts = Run(100, enemyCount: 7, duration: 2_000, dutyTargeting: true, frameMs: 10);
        var spell = Assert.Single(attempts, a => a.ActionKind == ActionKind.Gcd);
        Assert.Equal(VerthunderIIId, spell.ActualId);
        Assert.Equal(11ul, spell.TargetObjectId);
    }

    [Fact]
    public void MarkedEnemyExcludesCloserClusterFromAoeTargeting()
    {
        var attempts = Run(100, enemyCount: 10, duration: 2_000, dutyTargeting: true, frameMs: 10);
        var spell = Assert.Single(attempts, a => a.ActionKind == ActionKind.Gcd);
        Assert.Equal(VerthunderIIId, spell.ActualId);
        Assert.Equal(17ul, spell.TargetObjectId);
    }

    [Fact]
    public void AutoHealIsDisabledByDefault()
    {
        var attempts = Run(100, 1, 5_000, prepare: world => world.ApplyDamage(world.Player.ObjectId, 70));

        Assert.DoesNotContain(attempts, a => a.ActualId == VercureId);
    }

    [Fact]
    public void AutoHealCastsVercureOnSelfWhenPlayerCritical()
    {
        var attempts = Run(100, 1, 5_000,
            prepare: world => world.ApplyDamage(world.Player.ObjectId, 70),
            configure: ui => Assert.True(ui.SetControl("heal", SettingValue.FromBool(true))));

        var heal = attempts.First(a => a.ActualId == VercureId);
        Assert.Equal(worldSelfId, heal.TargetObjectId);
    }

    [Fact]
    public void AutoHealTargetsLowestInjuredReachableAlly()
    {
        var attempts = Run(100, 1, 5_000,
            prepare: world => PlaceAllies(world, (InjuredAlly, 30u, 2f), (InjuredAlly + 1, 20u, 3f)),
            configure: ui => Assert.True(ui.SetControl("heal", SettingValue.FromBool(true))));

        var heal = attempts.First(a => a.ActualId == VercureId);
        Assert.Equal(InjuredAlly + 1, heal.TargetObjectId);
    }

    [Theory]
    [InlineData(false, InjuredAlly + 1)]
    [InlineData(null, InjuredAlly)]
    public void AutoHealRespectsNativeVercureReachability(bool? reachable, ulong expectedTarget)
    {
        var frozen = LoadFrozenRotation();
        var context = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["heal"] = SettingValue.FromBool(true)
        });
        var injured = new PartyMemberSnapshot(2, InjuredAlly, JobId.Warrior, 100, 20, 100, 0, 0, false)
        {
            PositionYalms = new Vector3(0, 0, 3), IsTargetable = true
        };
        var frame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: true) with
        {
            Party = new[] { injured, injured with { Slot = 3, ObjectId = InjuredAlly + 1, CurrentHp = 30 } }
        };
        var spy = new ReachabilitySpyFrame(frame,
            (key, id) => key.Value == "vercure" && id == InjuredAlly ? reachable : null);
        frozen.Update?.Invoke(spy, new LifecycleContext(1, default));
        var decision = frozen.ResolverHandlers["Gcd:redmage-gcd"](spy, context);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("vercure", decision.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(expectedTarget), decision.Intent.Target);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutoHealSkipsWhenDisabledOrNoOneBelowThreshold(bool healEnabled)
    {
        var attempts = Run(100, 1, 5_000,
            prepare: world =>
            {
                if (!healEnabled)
                    world.ApplyDamage(world.Player.ObjectId, 70);
            },
            configure: ui => Assert.True(ui.SetControl("heal", SettingValue.FromBool(healEnabled))));

        Assert.DoesNotContain(attempts, a => a.ActualId == VercureId);
    }

    [Fact]
    public void AutoHealIgnoresUnreachableInjuredAlly()
    {
        var attempts = Run(100, 1, 5_000,
            prepare: world => PlaceAllies(world, (InjuredAlly, 30u, 40f)),
            configure: ui => Assert.True(ui.SetControl("heal", SettingValue.FromBool(true))));

        Assert.DoesNotContain(attempts, a => a.ActualId == VercureId);
    }

    [Fact]
    public void AutoHealUsesCustomHigherThreshold()
    {
        // 55% 血量高于默认 40%，但低于自定义 60%，应当触发治疗。
        var attempts = Run(100, 1, 5_000,
            prepare: world => world.ApplyDamage(world.Player.ObjectId, 45),
            configure: ui =>
            {
                Assert.True(ui.SetControl("heal", SettingValue.FromBool(true)));
                Assert.True(ui.SetSetting("heal-threshold", SettingValue.FromFiniteDouble(60)));
            });

        var heal = attempts.First(a => a.ActualId == VercureId);
        Assert.Equal(worldSelfId, heal.TargetObjectId);
    }

    [Fact]
    public void AutoHealUsesCustomLowerThreshold()
    {
        // 30% 血量低于默认 40%，但高于自定义 20%，不应触发治疗。
        var attempts = Run(100, 1, 5_000,
            prepare: world => world.ApplyDamage(world.Player.ObjectId, 70),
            configure: ui =>
            {
                Assert.True(ui.SetControl("heal", SettingValue.FromBool(true)));
                Assert.True(ui.SetSetting("heal-threshold", SettingValue.FromFiniteDouble(20)));
            });

        Assert.DoesNotContain(attempts, a => a.ActualId == VercureId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AutoHealRespectsMovementAndInstantCastStates(bool hasDualcast)
    {
        var attempts = Run(100, 1, 3_000,
            prepare: world =>
            {
                world.SetPlayer(world.Player with { IsMoving = true });
                world.ApplyDamage(world.Player.ObjectId, 70);
                if (hasDualcast)
                    world.SetStatuses([new(world.Player.ObjectId, DualcastStatus, world.Player.ObjectId, 15_000, 0)]);
            },
            configure: ui => Assert.True(ui.SetControl("heal", SettingValue.FromBool(true))));

        if (hasDualcast)
            Assert.Contains(attempts, a => a.ActualId == VercureId && a.TargetObjectId == worldSelfId);
        else
            Assert.DoesNotContain(attempts, a => a.ActualId == VercureId);
    }

    [Fact]
    public void AutoHealWaitsUntilFinisherComboCompletes()
    {
        var attempts = Run(100, 1, 12_000,
            prepare: world =>
            {
                world.SetGauge(new JobGaugePayload { Kind = JobGaugeKind.RedMage, SchemaVersion = 1, RedMage = new RedMageGauge(50, 50, 3) });
                world.ApplyDamage(world.Player.ObjectId, 70);
            },
            configure: ui => Assert.True(ui.SetControl("heal", SettingValue.FromBool(true))));

        var resolution = attempts.First(a => a.ActualId == ResolutionId);
        var heal = attempts.First(a => a.ActualId == VercureId);
        Assert.True(heal.SubmittedAtMs > resolution.SubmittedAtMs);
    }

    [Fact]
    public void AutoHealPrioritizesSelfWhenUntargetedEvenIfAllyHasLowerHp()
    {
        var frozen = LoadFrozenRotation();
        var context = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["heal"] = SettingValue.FromBool(true),
            ["heal-threshold"] = SettingValue.FromFiniteDouble(40)
        });
        var lowerAlly = new PartyMemberSnapshot(2, InjuredAlly, JobId.Warrior, 100, 20, 100, 0, 0, false)
        {
            PositionYalms = new Vector3(0, 0, 3), IsTargetable = true, Role = JobRole.Tank
        };
        var frame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: true, entities: []) with
        {
            CurrentTarget = default,
            Player = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: true).Player with
            {
                CurrentTargetObjectId = null,
                CurrentHp = 35,
                MaxHp = 100
            },
            Party = new[] { lowerAlly }
        };

        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
        var decision = frozen.ResolverHandlers["Gcd:redmage-gcd"](frame, context);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("vercure", decision.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.Self, decision.Intent.Target);
    }

    [Fact]
    public void AutoHealPrioritizesSelfWhenTargetingHostileEvenIfAllyHasLowerHp()
    {
        var attempts = Run(100, 1, 5_000,
            prepare: world =>
            {
                PlaceAllies(world, (InjuredAlly, 20u, 3f));
                world.ApplyDamage(world.Player.ObjectId, 65);
            },
            configure: ui => Assert.True(ui.SetControl("heal", SettingValue.FromBool(true))));

        var heal = attempts.First(a => a.ActualId == VercureId);
        Assert.Equal(worldSelfId, heal.TargetObjectId);
    }

    [Fact]
    public void AutoHealPrefersExplicitlySelectedInjuredFriendlyTargetOverSelf()
    {
        var frozen = LoadFrozenRotation();
        var context = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["heal"] = SettingValue.FromBool(true),
            ["heal-threshold"] = SettingValue.FromFiniteDouble(40)
        });
        var selectedAlly = new PartyMemberSnapshot(2, InjuredAlly, JobId.Warrior, 100, 35, 100, 0, 0, false)
        {
            PositionYalms = new Vector3(0, 0, 3), IsTargetable = true, Role = JobRole.Tank
        };
        var lowerAlly = selectedAlly with { Slot = 3, ObjectId = InjuredAlly + 1, CurrentHp = 20 };
        var baseFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: true);
        var frame = baseFrame with
        {
            CurrentTarget = new CurrentTargetSnapshot(InjuredAlly),
            Player = baseFrame.Player with { CurrentTargetObjectId = InjuredAlly, CurrentHp = 30, MaxHp = 100 },
            Party = new[] { selectedAlly, lowerAlly }
        };

        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
        var decision = frozen.ResolverHandlers["Gcd:redmage-gcd"](frame, context);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("vercure", decision.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(InjuredAlly), decision.Intent.Target);
    }

    [Fact]
    public void AutoRaiseSkipsVerraiseWhenToggleDisabledEvenWithHostAutoRaiseOn()
    {
        var attempts = Run(100, 1, 6_000,
            prepare: world =>
            {
                PlaceDeadAllies(world, (DeadAlly, JobId.WhiteMage, JobRole.Healer, 5f));
                world.SetStatuses([new(world.Player.ObjectId, DualcastStatus, world.Player.ObjectId, 15_000, 0)]);
            },
            configure: ui =>
            {
                Assert.True(ui.SetControl("auto-raise", SettingValue.FromBool(false)));
                Assert.True(ui.SetSetting("raise-delay-sec", SettingValue.FromFiniteDouble(0)));
            });

        Assert.DoesNotContain(attempts, a => a.ActualId == VerraiseId);
    }

    [Fact]
    public void AutoRaiseWaitsForConfiguredDelayBeforeRaising()
    {
        var attempts = Run(100, 1, 8_000,
            prepare: world => PlaceDeadAllies(world, (DeadAlly, JobId.WhiteMage, JobRole.Healer, 5f)),
            configure: ui =>
            {
                Assert.True(ui.SetControl("auto-raise", SettingValue.FromBool(true)));
                Assert.True(ui.SetSetting("raise-delay-sec", SettingValue.FromFiniteDouble(3.0)));
            });

        var raise = Assert.Single(attempts, a => a.ActualId == VerraiseId);
        Assert.Equal(DeadAlly, raise.TargetObjectId);
        Assert.True(raise.SubmittedAtMs >= 3_000, $"Expected Verraise after >=3000ms delay, got {raise.SubmittedAtMs}ms.");
    }

    [Fact]
    public void AutoRaiseDelayResetsAfterAllyRevivesAndDiesAgain()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var context = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-raise"] = SettingValue.FromBool(true),
            ["raise-delay-sec"] = SettingValue.FromFiniteDouble(2.0),
            ["raise-skip-melee-combo"] = SettingValue.FromBool(true)
        });
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];

        var deadAlly = new PartyMemberSnapshot(2, DeadAlly, JobId.WhiteMage, 100, 0, 100, 0, 0, true)
        {
            PositionYalms = new Vector3(0, 0, 5), IsTargetable = true, Role = JobRole.Healer
        };
        var aliveAlly = deadAlly with { CurrentHp = 100, IsDead = false };
        StatusSnapshot[] dualcast = [new(1, DualcastStatus, 1, 15_000, 0)];

        CombatFrame FrameAt(long nowMs, PartyMemberSnapshot member) =>
            BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: true, nowMs: nowMs, statuses: dualcast) with
            {
                Party = new[] { member }
            };

        // 首次观测倒地（t=10s）：尚未到达 2s 延迟，不得拉人。
        var t10 = FrameAt(10_000, deadAlly);
        frozen.Update?.Invoke(t10, lifecycleCtx);
        Assert.NotEqual("verraise", gcd(t10, context).Intent.ActionKey.Value);

        // 队友于 t=12s 复活存活：清空死亡计时。
        var t12 = FrameAt(12_000, aliveAlly);
        frozen.Update?.Invoke(t12, lifecycleCtx);

        // 队友于 t=15s 再次倒地：重新计 2s 延迟。
        var t15 = FrameAt(15_000, deadAlly);
        frozen.Update?.Invoke(t15, lifecycleCtx);
        Assert.NotEqual("verraise", gcd(t15, context).Intent.ActionKey.Value);

        // t=16.5s 仍未满 2s 延迟。
        var t165 = FrameAt(16_500, deadAlly);
        frozen.Update?.Invoke(t165, lifecycleCtx);
        Assert.NotEqual("verraise", gcd(t165, context).Intent.ActionKey.Value);

        // t=17.0s 满 2s 延迟：立即用连续咏唱施放赤复活。
        var t17 = FrameAt(17_000, deadAlly);
        frozen.Update?.Invoke(t17, lifecycleCtx);
        var raised = gcd(t17, context);
        Assert.Equal(ResolverOutcome.Execute, raised.Outcome);
        Assert.Equal("verraise", raised.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(DeadAlly), raised.Intent.Target);
    }

    [Fact]
    public void AutoRaiseDoesNotInterruptMeleeAndFinisherComboByDefault()
    {
        var attempts = Run(100, 1, 18_000,
            prepare: world =>
            {
                PlaceDeadAllies(world, (DeadAlly, JobId.WhiteMage, JobRole.Healer, 5f));
                world.SetGauge(new JobGaugePayload { Kind = JobGaugeKind.RedMage, SchemaVersion = 1, RedMage = new RedMageGauge(50, 50, 0) });
                Assert.True(world.TryUseAction(EnchantedRiposteId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(Dummy)).Succeeded);
                world.Advance(1_600);
            },
            configure: ui =>
            {
                Assert.True(ui.SetControl("auto-raise", SettingValue.FromBool(true)));
                Assert.True(ui.SetSetting("raise-delay-sec", SettingValue.FromFiniteDouble(0)));
                Assert.True(ui.SetSetting("raise-skip-melee-combo", SettingValue.FromBool(true)));
            });

        var zwerchhau = attempts.First(a => a.ActualId == EnchantedZwerchhauId);
        var redoublement = attempts.First(a => a.ActualId == EnchantedRedoublementId);
        var resolution = attempts.First(a => a.ActualId == ResolutionId);
        var raise = Assert.Single(attempts, a => a.ActualId == VerraiseId);

        Assert.True(zwerchhau.SubmittedAtMs < redoublement.SubmittedAtMs);
        Assert.True(redoublement.SubmittedAtMs < resolution.SubmittedAtMs);
        Assert.True(raise.SubmittedAtMs > resolution.SubmittedAtMs,
            $"Expected Verraise ({raise.SubmittedAtMs}ms) after Resolution ({resolution.SubmittedAtMs}ms).");
    }

    [Fact]
    public void AutoRaiseCanInterruptMeleeComboWhenMeleeProtectionDisabled()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var deadAlly = new PartyMemberSnapshot(2, DeadAlly, JobId.WhiteMage, 100, 0, 100, 0, 0, true)
        {
            PositionYalms = new Vector3(0, 0, 5), IsTargetable = true, Role = JobRole.Healer
        };
        var frame = BuildResolverFrame(
            frozen.ActionCatalog,
            new RedMageGauge(50, 50, 1),
            inCombat: true,
            targetDistance: 2.5f,
            statuses: [new(1, SwiftcastStatus, 1, 10_000, 0)],
            combo: new ComboSnapshot(EnchantedRiposteId, 25_000)) with
        {
            Party = new[] { deadAlly }
        };
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var protectedCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-raise"] = SettingValue.FromBool(true),
            ["raise-delay-sec"] = SettingValue.FromFiniteDouble(0),
            ["raise-skip-melee-combo"] = SettingValue.FromBool(true)
        });
        var protectedDecision = frozen.ResolverHandlers["Gcd:redmage-gcd"](frame, protectedCtx);
        Assert.Equal("enchanted-zwerchhau", protectedDecision.Intent.ActionKey.Value);

        var unprotectedCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-raise"] = SettingValue.FromBool(true),
            ["raise-delay-sec"] = SettingValue.FromFiniteDouble(0),
            ["raise-skip-melee-combo"] = SettingValue.FromBool(false)
        });
        var unprotectedDecision = frozen.ResolverHandlers["Gcd:redmage-gcd"](frame, unprotectedCtx);
        Assert.Equal(ResolverOutcome.Execute, unprotectedDecision.Outcome);
        Assert.Equal("verraise", unprotectedDecision.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(DeadAlly), unprotectedDecision.Intent.Target);
    }

    [Fact]
    public void AutoRaiseDoesNotPopSwiftcastDuringMeleeComboWhenProtected()
    {
        var frozen = LoadFrozenRotation();
        var deadAlly = new PartyMemberSnapshot(2, DeadAlly, JobId.WhiteMage, 100, 0, 100, 0, 0, true)
        {
            PositionYalms = new Vector3(0, 0, 5), IsTargetable = true, Role = JobRole.Healer
        };
        var frame = BuildResolverFrame(
            frozen.ActionCatalog,
            new RedMageGauge(50, 50, 2),
            inCombat: true,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            combo: new ComboSnapshot(EnchantedZwerchhauId, 25_000)) with
        {
            Party = new[] { deadAlly }
        };
        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));

        var protectedCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-raise"] = SettingValue.FromBool(true),
            ["raise-delay-sec"] = SettingValue.FromFiniteDouble(0),
            ["raise-skip-melee-combo"] = SettingValue.FromBool(true)
        });
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](frame, protectedCtx);
        Assert.NotEqual("swiftcast", ogcdDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void AutoRaisePrioritizesHealerSkipsPendingRaiseAndCoHealerFinishAndWorksOutOfCombat()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var ctx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-raise"] = SettingValue.FromBool(true),
            ["raise-delay-sec"] = SettingValue.FromFiniteDouble(0)
        });
        var disabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-raise"] = SettingValue.FromBool(false),
            ["raise-delay-sec"] = SettingValue.FromFiniteDouble(0)
        });

        var deadTank = new PartyMemberSnapshot(2, DeadAlly, JobId.Warrior, 100, 0, 100, 0, 0, true)
        {
            PositionYalms = new Vector3(0, 0, 5), IsTargetable = true, Role = JobRole.Tank
        };
        var deadHealer = new PartyMemberSnapshot(3, DeadAlly + 1, JobId.WhiteMage, 100, 0, 100, 0, 0, true)
        {
            PositionYalms = new Vector3(0, 0, 5), IsTargetable = true, Role = JobRole.Healer
        };
        StatusSnapshot[] dualcast = [new(1, DualcastStatus, 1, 15_000, 0)];

        // 1. 治疗优先于坦克。
        var bothDead = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: true, statuses: dualcast) with
        {
            Party = new[] { deadTank, deadHealer }
        };
        frozen.Update?.Invoke(bothDead, lifecycleCtx);
        var pickHealer = frozen.ResolverHandlers["Gcd:redmage-gcd"](bothDead, ctx);
        Assert.Equal("verraise", pickHealer.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(DeadAlly + 1), pickHealer.Intent.Target);

        // 2. 治疗已有待确认复活（148）时改为复活坦克。
        var healerPending = BuildResolverFrame(
            frozen.ActionCatalog,
            new RedMageGauge(0, 0, 0),
            inCombat: true,
            statuses: [dualcast[0], new(DeadAlly + 1, RaisePendingStatus, 99, 60_000, 0)]) with
        {
            Party = new[] { deadTank, deadHealer }
        };
        frozen.Update?.Invoke(healerPending, lifecycleCtx);
        var pickTank = frozen.ResolverHandlers["Gcd:redmage-gcd"](healerPending, ctx);
        Assert.Equal("verraise", pickTank.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(DeadAlly), pickTank.Intent.Target);

        // 3. 搭档正在对唯一倒地队友读条复活且剩余 <= 2.5s 时跳过。
        var coHealerEntity = new EntitySnapshot(
            77, 1, CombatEntityCategory.PartyMember, new Vector3(0, 0, 4), 0.5f, 0f,
            false, true, 125u, 1_500L, true, false, false, true, 100, 100, 10_000, 10_000, null)
        {
            CastTargetObjectId = DeadAlly
        };
        var contested = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: true,
            statuses: dualcast,
            entities:
            [
                new(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                    false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null),
                coHealerEntity
            ]) with
        {
            Party = new[] { deadTank }
        };
        frozen.Update?.Invoke(contested, lifecycleCtx);
        Assert.NotEqual("verraise", frozen.ResolverHandlers["Gcd:redmage-gcd"](contested, ctx).Intent.ActionKey.Value);

        // 4. 战斗中无敌方目标且即刻冷却时，用赤治疗对自己触发连续咏唱准备拉人。
        var downtimeNoSwift = BuildResolverFrame(
            frozen.ActionCatalog,
            new RedMageGauge(0, 0, 0),
            inCombat: true,
            entities: [],
            actionOverride: s => s.ActionKey.Value == "swiftcast"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s) with
        {
            Party = new[] { deadHealer }
        };
        frozen.Update?.Invoke(downtimeNoSwift, lifecycleCtx);
        var procDualcast = frozen.ResolverHandlers["Gcd:redmage-gcd"](downtimeNoSwift, ctx);
        Assert.Equal("vercure", procDualcast.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.Self, procDualcast.Intent.Target);

        // 5. 脱战拉人经 Pull lane 生效并遵守自动赤复活开关。
        var outOfCombat = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 0), inCombat: false,
            statuses: dualcast, entities: []) with
        {
            Party = new[] { deadHealer }
        };
        frozen.Update?.Invoke(outOfCombat, lifecycleCtx);
        var pullRaise = frozen.ResolverHandlers["Pull:redmage-pull-raise"](outOfCombat, ctx);
        Assert.Equal(ResolverOutcome.Execute, pullRaise.Outcome);
        Assert.Equal("verraise", pullRaise.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(DeadAlly + 1), pullRaise.Intent.Target);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Pull:redmage-pull-raise"](outOfCombat, disabledCtx).Outcome);
    }

    [Fact]
    public void JobDefinitionAndAcrSatisfyFactsHashControlSurfaceLocAndDebugPanelContracts()
    {
        var pack = JobCatalog.For(JobId.RedMage)!;
        Assert.Equal("redmage", pack.Id);
        Assert.Equal(JobId.RedMage, pack.Job);
        Assert.Equal(JobGaugeKind.RedMage, pack.GaugeKind);

        Assert.Equal(pack.FactsHash, AEAssist4.Jobs.RedMage.RedMageJobFacts.ComputeFactsHash());

        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        var assemblyPath = Path.Combine(packageDir, PackageFolder + ".dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var zhResource = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith(".loc.zh-CN.json", StringComparison.OrdinalIgnoreCase));
        var enResource = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith(".loc.en.json", StringComparison.OrdinalIgnoreCase));

        using var zhDoc = JsonDocument.Parse(assembly.GetManifestResourceStream(zhResource)!);
        using var enDoc = JsonDocument.Parse(assembly.GetManifestResourceStream(enResource)!);
        var zhKeys = zhDoc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var enKeys = enDoc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Empty(zhKeys.Except(enKeys, StringComparer.Ordinal));
        Assert.Empty(enKeys.Except(zhKeys, StringComparer.Ordinal));

        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        Assert.Equal("ai.rdm", info.RotationId.Value);
        var rotation = package.CreateRotation(info.RotationId);
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        Assert.Contains("mit.party.addle", manifest.CommandNames);
        Assert.Contains("mit.party.magick_barrier", manifest.CommandNames);
        Assert.Contains("util.anti_kb", manifest.CommandNames);
        var gaugeFields = manifest.JobGaugeFields;
        Assert.NotNull(gaugeFields);
        Assert.Contains("whiteMana", gaugeFields);
        Assert.Contains("blackMana", gaugeFields);
        Assert.Contains("manaStacks", gaugeFields);
        Assert.NotNull(frozen.Ui);
        Assert.NotEmpty(frozen.Ui.Changelog);
        Assert.Contains(frozen.Ui.Controls, c => c.Key == "auto-raise" && c.DefaultValue.Bool);
        Assert.Contains(frozen.Ui.Settings, s => s.Key == "raise-delay-sec" && s.DefaultValue.Number == 2d);
        Assert.Contains(frozen.Ui.Settings, s => s.Key == "raise-skip-melee-combo" && s.DefaultValue.Bool);
        Assert.Equal(
            ["mit.party.addle", "mit.party.magick_barrier", "util.anti_kb"],
            frozen.Ui.Hotkeys.Select(h => h.Key).ToArray());
        Assert.Single(frozen.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
        Assert.Contains(frozen.StandalonePanels, p => p is PriorityDebugPanelBase);

        var frame = BuildCommandFrame(frozen.ActionCatalog);
        var emptyCtx = new NamedCommandContext(0, default);

        var addle = frozen.CommandHandlers["mit.party.addle"](frame, emptyCtx);
        Assert.Equal(NamedCommandOutcome.Execute, addle.Outcome);
        Assert.Equal("addle", addle.Intent.ActionKey.Value);

        var barrier = frozen.CommandHandlers["mit.party.magick_barrier"](frame, emptyCtx);
        Assert.Equal(NamedCommandOutcome.Execute, barrier.Outcome);
        Assert.Equal("magick-barrier", barrier.Intent.ActionKey.Value);

        var antiKb = frozen.CommandHandlers["util.anti_kb"](frame, emptyCtx);
        Assert.Equal(NamedCommandOutcome.Execute, antiKb.Outcome);
        Assert.Equal("surecast", antiKb.Intent.ActionKey.Value);

        Assert.NotNull(frozen.Mitigation);
        var mitRequest = new MitigationRequest(7, 1, 10_000) { MarkerKind = DamageMarkerKind.Stack };
        var mitAction = frozen.Mitigation(frame, emptyCtx, mitRequest);
        Assert.NotNull(mitAction);
        Assert.Equal("addle", mitAction.Value.ActionKey.Value);

        var addleActiveFrame = BuildCommandFrame(frozen.ActionCatalog, addleAlreadyCovering: true);
        Assert.Null(frozen.Mitigation(addleActiveFrame, emptyCtx, mitRequest));

        var outOfAddleRangeFrame = BuildCommandFrame(frozen.ActionCatalog, casterDistanceYalms: 28f);
        var barrierFallback = frozen.Mitigation(outOfAddleRangeFrame, emptyCtx, mitRequest);
        Assert.NotNull(barrierFallback);
        Assert.Equal("magick-barrier", barrierFallback.Value.ActionKey.Value);
    }

    [Fact]
    public void WorldSimulationEnforcesGrandImpactMpRangedBladeGateEmboldenSelfAndPotion()
    {
        var pack = JobCatalog.For(JobId.RedMage)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Intelligence.ActionId, potion.ActionId);
        Assert.Contains(pack.World.DamageModifiers, m => m == SimulatedPotions.MedicatedModifier);

        var actions = pack.World.ActionsForLevel(100);
        var grandImpactSpec = actions.Single(a => a.ActionId == GrandImpactId);
        Assert.Contains(GrandImpactReadyStatus, grandImpactSpec.ConsumedStatuses!);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.RedMage, Level = 100, Role = JobRole.MagicDps });
        world.SetSpellSpeed(850);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        world.DeclareRange(actions);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);

        var selfEntity = new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
            0, false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null), "Player");
        var enemyEntity = new SimEntity(new(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f,
            0, false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true), "Dummy");
        world.SetEntities([selfEntity, enemyEntity]);
        world.SetCurrentTarget(Dummy);
        world.SetGauge(new(JobGaugeKind.RedMage, 1, null) { RedMage = new(0, 0, 0) });

        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Dummy);

        // 1. 25y ranged blades require either Magicked Swordplay (3875) or sufficient mana.
        Assert.False(world.IsReady(45960));
        Assert.False(world.IsReady(45961));
        Assert.False(world.IsReady(45962));

        // 2. Grand Impact consumes GrandImpactReady (MP deferred to ACR Lucid timing).
        world.SetStatuses([new(world.Player.ObjectId, GrandImpactReadyStatus, world.Player.ObjectId, 20_000, 1)]);
        Assert.True(world.TryUseAction(GrandImpactId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.False(world.TryGetStatus(GrandImpactReadyStatus, (uint)world.Player.ObjectId, out _));

        // 3. Embolden grants self 1239 + party 1297 totaling 1.10x on self (no 1.10 * 1.05 double-count).
        world.Advance(2_500);
        Assert.True(world.TryUseAction(EmboldenId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.True(world.TryGetStatus(EmboldenSelfStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(EmboldenPartyStatus, (uint)world.Player.ObjectId, out _));
        world.Advance(400);
        // Verify Embolden 1239 + 1297 yields 1.10x on self without double-counting.
        world.SetStatuses([
            new(world.Player.ObjectId, EmboldenSelfStatus, world.Player.ObjectId, 15_000, 1),
            new(world.Player.ObjectId, EmboldenPartyStatus, world.Player.ObjectId, 15_000, 1),
            new(world.Player.ObjectId, DualcastStatus, world.Player.ObjectId, 15_000, 1)
        ]);
        var weightedBefore = world.TotalWeightedPotency;
        Assert.True(world.TryUseAction(JoltIIIId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        var joltWeighted = world.TotalWeightedPotency - weightedBefore;
        Assert.InRange(joltWeighted, 360 * 1.099, 360 * 1.101);

        // 4. Manafication unlocks 45960 even at 0/0 mana, and Intelligence Potion grants 1.10x on top.
        world.Advance(2_500);
        Assert.True(world.TryUseAction(ManaficationId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(600);
        Assert.True(world.IsReady(45960));
        world.Advance(400);
        Assert.True(world.TryUseAction(potion.ActionId, MemApiActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);
    }

    [Fact]
    public void OpenerCompletesWhenManaficationAbsentAndTargetOutOfMeleeRange()
    {
        var frozen = LoadFrozenRotation();
        var opener = Assert.Single(frozen.Plans);
        var frame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(50, 50, 0),
            inCombat: true, targetDistance: 15f);
        var planCtx = new PlanContext(1, default, new ActivationId(1), "burst-8", PlanPreviousOutcome.None, 0);

        var step = opener.Callback!(frame, planCtx);
        Assert.Equal(PlanStepOutcome.Complete, step.Outcome);
    }

    [Fact]
    public void IdleMovementTriggersAccelerationAndSwiftcastViaAlwaysLane()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var accelFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, moving: true, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "engagement" or "displacement" or "corps-a-corps"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(accelFrame, lifecycleCtx);

        var accelDecision = frozen.ResolverHandlers["Always:redmage-idle-ogcd"](accelFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, accelDecision.Outcome);
        Assert.Equal("acceleration", accelDecision.Intent.ActionKey.Value);
        Assert.True(accelDecision.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        var swiftFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, moving: true, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "acceleration" or "engagement" or "displacement" or "corps-a-corps"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(swiftFrame, lifecycleCtx);

        var swiftDecision = frozen.ResolverHandlers["Always:redmage-idle-ogcd"](swiftFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, swiftDecision.Outcome);
        Assert.Equal("swiftcast", swiftDecision.Intent.ActionKey.Value);
        Assert.True(swiftDecision.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    [Fact]
    public void MovementDuringMeleeComboFinisherOrMeleeEntryDoesNotBurnAcceleration()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        static ActionStateSnapshot OnlyMobilityInstantsReady(ActionStateSnapshot state) =>
            state.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "engagement" or "displacement" or "corps-a-corps"
                ? state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : state;

        // 1. Mana finisher (3 ManaStacks) while moving
        var finisherFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(50, 50, 3),
            inCombat: true, moving: true, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, EmboldenSelfStatus, 1, 15_000, 1)],
            actionOverride: OnlyMobilityInstantsReady);
        frozen.Update?.Invoke(finisherFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:redmage-ogcd"](finisherFrame, resolverCtx), "acceleration");
        AssertNotAction(frozen.ResolverHandlers["Ogcd:redmage-ogcd"](finisherFrame, resolverCtx), "swiftcast");

        // 2. Ongoing melee combo while moving within melee range
        var comboFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, moving: true, targetDistance: 2f, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            combo: new ComboSnapshot(EnchantedRiposteId, 20_000),
            actionOverride: OnlyMobilityInstantsReady);
        frozen.Update?.Invoke(comboFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Always:redmage-idle-ogcd"](comboFrame, resolverCtx), "acceleration");
        AssertNotAction(frozen.ResolverHandlers["Always:redmage-idle-ogcd"](comboFrame, resolverCtx), "swiftcast");

        // 3. Ready melee entry in range while moving (Embolden on long CD)
        var meleeEntryFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(60, 60, 0),
            inCombat: true, moving: true, targetDistance: 2f, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "embolden"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 60_000 }
                : OnlyMobilityInstantsReady(s));
        frozen.Update?.Invoke(meleeEntryFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:redmage-ogcd"](meleeEntryFrame, resolverCtx), "acceleration");
        AssertNotAction(frozen.ResolverHandlers["Ogcd:redmage-ogcd"](meleeEntryFrame, resolverCtx), "swiftcast");
    }

    [Fact]
    public void HoldComboOutOfRangeWaitsInsteadOfCastingWhenEnabled()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var defaultCtx = new ResolverContext(1, default);
        var holdCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["hold-combo-out-of-range"] = SettingValue.FromBool(true)
        });
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];

        // 1. 默认关闭：魔回刺后目标在 12y，仍按原逻辑读条兜底（会打断连击）。
        var defaultFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(EnchantedRiposteId, 20_000));
        frozen.Update?.Invoke(defaultFrame, lifecycleCtx);
        var defaultDecision = gcd(defaultFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, defaultDecision.Outcome);
        Assert.Equal("jolt-iii", defaultDecision.Intent.ActionKey.Value);

        // 2. 开启：同一帧空转等待，不出读条也不出其他 GCD。
        var holdFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(EnchantedRiposteId, 20_000));
        frozen.Update?.Invoke(holdFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(holdFrame, holdCtx).Outcome);

        // 魔交击斩阶段同样等待：超距空转，进距后继续魔连攻。
        var zwerchhauFarFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(25, 25, 2),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(EnchantedZwerchhauId, 20_000));
        frozen.Update?.Invoke(zwerchhauFarFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(zwerchhauFarFrame, holdCtx).Outcome);

        // 3. 进入近战距离后立刻继续魔交击斩；进入 2y 后继续魔连攻。
        var zwerchhauFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 2f, combo: new ComboSnapshot(EnchantedRiposteId, 20_000));
        frozen.Update?.Invoke(zwerchhauFrame, lifecycleCtx);
        var zwerchhauDecision = gcd(zwerchhauFrame, holdCtx);
        Assert.Equal(ResolverOutcome.Execute, zwerchhauDecision.Outcome);
        Assert.Equal("enchanted-zwerchhau", zwerchhauDecision.Intent.ActionKey.Value);

        var redoublementFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(25, 25, 2),
            inCombat: true, targetDistance: 2f, combo: new ComboSnapshot(EnchantedZwerchhauId, 20_000));
        frozen.Update?.Invoke(redoublementFrame, lifecycleCtx);
        var redoublementDecision = gcd(redoublementFrame, holdCtx);
        Assert.Equal(ResolverOutcome.Execute, redoublementDecision.Outcome);
        Assert.Equal("enchanted-redoublement", redoublementDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void HoldComboOutOfRangeCoversMoulinetAndManaficationBlade()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var holdCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["hold-combo-out-of-range"] = SettingValue.FromBool(true)
        });
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];

        ResolverResult Decide(
            RedMageGauge gauge,
            float distance,
            ComboSnapshot? combo = null,
            StatusSnapshot[]? statuses = null)
        {
            var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, targetDistance: distance,
                statuses: statuses, combo: combo);
            frozen.Update?.Invoke(frame, lifecycleCtx);
            return gcd(frame, holdCtx);
        }

        // 1. 魔划圆斩连击：12y 超出 8y 空转等待，6y 内继续第二段与第三段。
        var moulinetFar = Decide(new RedMageGauge(30, 30, 1), 12f, new ComboSnapshot(EnchantedMoulinetId, 20_000));
        Assert.Equal(ResolverOutcome.NoDecision, moulinetFar.Outcome);
        var moulinetNear = Decide(new RedMageGauge(30, 30, 1), 6f, new ComboSnapshot(EnchantedMoulinetId, 20_000));
        Assert.Equal(ResolverOutcome.Execute, moulinetNear.Outcome);
        Assert.Equal("enchanted-moulinet-deux", moulinetNear.Intent.ActionKey.Value);

        var moulinetDeuxFar = Decide(new RedMageGauge(15, 15, 2), 12f,
            new ComboSnapshot(EnchantedMoulinetDeuxId, 20_000));
        Assert.Equal(ResolverOutcome.NoDecision, moulinetDeuxFar.Outcome);
        var moulinetDeuxNear = Decide(new RedMageGauge(15, 15, 2), 6f,
            new ComboSnapshot(EnchantedMoulinetDeuxId, 20_000));
        Assert.Equal(ResolverOutcome.Execute, moulinetDeuxNear.Outcome);
        Assert.Equal("enchanted-moulinet-trois", moulinetDeuxNear.Intent.ActionKey.Value);

        // 2. 魔元化远程段：增益生效时 12y 直接打远程魔交击斩；增益消失后按近战段等待。
        var manafication = new StatusSnapshot[] { new(1, ManaficationStatus, 1, 20_000, 1) };
        var ranged = Decide(new RedMageGauge(40, 40, 1), 12f, new ComboSnapshot(EnchantedRiposteId, 20_000),
            manafication);
        Assert.Equal(ResolverOutcome.Execute, ranged.Outcome);
        Assert.Equal("ranged-zwerchhau", ranged.Intent.ActionKey.Value);

        // 远程起手后增益消失：按近战段的 3y 射程判断并等待。
        var rangedExpired = Decide(new RedMageGauge(40, 40, 1), 12f, new ComboSnapshot(45960, 20_000));
        Assert.Equal(ResolverOutcome.NoDecision, rangedExpired.Outcome);
    }

    [Fact]
    public void HoldComboOutOfRangeFallsBackWhenExpiredUnfundedPlainOrBlocked()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var holdCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["hold-combo-out-of-range"] = SettingValue.FromBool(true)
        });
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];

        ResolverResult Decide(
            RedMageGauge gauge,
            float distance,
            ComboSnapshot? combo = null,
            StatusSnapshot[]? statuses = null,
            bool moving = false)
        {
            var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, targetDistance: distance,
                statuses: statuses, combo: combo, moving: moving);
            frozen.Update?.Invoke(frame, lifecycleCtx);
            return gcd(frame, holdCtx);
        }

        // 1. 连击过期、魔元不足（双侧或单侧）、普通未附魔连击（Lv>=68 时 ManaStacks=0）、未在连击时都不拦截，照常兜底。
        var expired = Decide(new RedMageGauge(40, 40, 1), 12f, new ComboSnapshot(EnchantedRiposteId, 0));
        Assert.Equal(ResolverOutcome.Execute, expired.Outcome);
        Assert.Equal("jolt-iii", expired.Intent.ActionKey.Value);
        var poorMana = Decide(new RedMageGauge(10, 10, 2), 12f, new ComboSnapshot(EnchantedZwerchhauId, 20_000));
        Assert.Equal(ResolverOutcome.Execute, poorMana.Outcome);
        var oneSideMana = Decide(new RedMageGauge(25, 10, 2), 12f, new ComboSnapshot(EnchantedZwerchhauId, 20_000));
        Assert.Equal(ResolverOutcome.Execute, oneSideMana.Outcome);
        var plainRiposte = Decide(new RedMageGauge(40, 40, 0), 12f, new ComboSnapshot(7504, 20_000));
        Assert.Equal(ResolverOutcome.Execute, plainRiposte.Outcome);
        Assert.Equal("jolt-iii", plainRiposte.Intent.ActionKey.Value);
        var plainZwerchhau = Decide(new RedMageGauge(40, 40, 0), 12f, new ComboSnapshot(7512, 20_000));
        Assert.Equal(ResolverOutcome.Execute, plainZwerchhau.Outcome);
        Assert.Equal("jolt-iii", plainZwerchhau.Intent.ActionKey.Value);
        var noCombo = Decide(new RedMageGauge(40, 40, 0), 12f);
        Assert.Equal(ResolverOutcome.Execute, noCombo.Outcome);

        // 2. 魔元恰好够或持有魔法剑术（免费施放）时仍然等待。
        var exactMana = Decide(new RedMageGauge(15, 15, 2), 12f, new ComboSnapshot(EnchantedZwerchhauId, 20_000));
        Assert.Equal(ResolverOutcome.NoDecision, exactMana.Outcome);
        var freeSwordplay = Decide(new RedMageGauge(0, 0, 1), 12f, new ComboSnapshot(EnchantedRiposteId, 20_000),
            [new(1, MagickedSwordplayStatus, 1, 20_000, 3)]);
        Assert.Equal(ResolverOutcome.NoDecision, freeSwordplay.Outcome);

        // 3. 连续咏唱、显贵冲击、移动魔续斩等兜底在等待期间都被阻断。
        var dualcast = Decide(new RedMageGauge(40, 40, 1), 12f, new ComboSnapshot(EnchantedRiposteId, 20_000),
            [new(1, DualcastStatus, 1, 10_000, 1)]);
        Assert.Equal(ResolverOutcome.NoDecision, dualcast.Outcome);
        var grandImpact = Decide(new RedMageGauge(40, 40, 1), 12f, new ComboSnapshot(EnchantedRiposteId, 20_000),
            [new(1, GrandImpactReadyStatus, 1, 15_000, 1)]);
        Assert.Equal(ResolverOutcome.NoDecision, grandImpact.Outcome);
        var movingHold = Decide(new RedMageGauge(40, 40, 1), 12f, new ComboSnapshot(EnchantedRiposteId, 20_000),
            moving: true);
        Assert.Equal(ResolverOutcome.NoDecision, movingHold.Outcome);

        // 4. 能力技通道不受影响：开关前后都能交出同一发能力技。
        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(EnchantedRiposteId, 20_000),
            canSubmitGcd: false, canSubmitOgcd: true);
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdHold = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](ogcdFrame, holdCtx);
        var ogcdDefault = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](ogcdFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, ogcdHold.Outcome);
        Assert.Equal("embolden", ogcdHold.Intent.ActionKey.Value);
        Assert.Equal(ogcdDefault.Outcome, ogcdHold.Outcome);
        Assert.Equal(ogcdDefault.Intent.ActionKey, ogcdHold.Intent.ActionKey);
    }

    [Fact]
    public void HoldComboOutOfRangeRespectsAoeDisabledAndForecastWindow()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var holdCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["hold-combo-out-of-range"] = SettingValue.FromBool(true)
        });
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];

        // 1. 禁用 AoE 时魔划圆斩下一段本就不能释放，不得超距空转等待。
        var aoeOffFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(30, 30, 1),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(EnchantedMoulinetId, 20_000)) with
        {
            AoeDisabled = true
        };
        frozen.Update?.Invoke(aoeOffFrame, lifecycleCtx);
        var aoeOffDecision = gcd(aoeOffFrame, holdCtx);
        Assert.Equal(ResolverOutcome.Execute, aoeOffDecision.Outcome);
        Assert.Equal("jolt-iii", aoeOffDecision.Intent.ActionKey.Value);

        // 2. GCD 冷却中（IsUsable/IsOffCooldown 均为 false）的受限前瞻同样保持超距等待，不会预测出被禁止的 AoE 魔法。
        var enemies = new EntitySnapshot[]
        {
            new(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 12f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null),
            new(Dummy + 1, 2, CombatEntityCategory.Hostile, new Vector3(1f, 0, 12.5f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null),
            new(Dummy + 2, 3, CombatEntityCategory.Hostile, new Vector3(-1f, 0, 12.5f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null)
        };
        var forecastFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(EnchantedRiposteId, 20_000),
            canSubmitGcd: false, entities: enemies,
            actionOverride: s => s.ActionKey.Value == "enchanted-zwerchhau"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_200 }
                : s);
        frozen.Update?.Invoke(forecastFrame, lifecycleCtx);
        var candidates = new AoeTargetCandidate[]
        {
            new(enemies[0], 10),
            new(enemies[1], 9),
            new(enemies[2], 8)
        };
        var targetCtx = new AoeTargetingContext(
            candidates,
            enemies,
            ReadOnlyMemory<EntitySnapshot>.Empty,
            Dummy);
        var selector = Assert.IsType<AoeTargetingCallback>(frozen.AoeTargeting);
        Assert.False(selector(forecastFrame, holdCtx, targetCtx).IsValid);

        // 3. 关闭开关时同一帧仍会给出 AoE 建议，确认上面确实由等待逻辑拦截。
        Assert.True(selector(forecastFrame, new ResolverContext(1, default), targetCtx).IsValid);

        // 4. 冷却晚 1ms 赶不上下一发 GCD 时不等待，照常给出 AoE 建议。
        var lateFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(EnchantedRiposteId, 20_000),
            canSubmitGcd: false, entities: enemies,
            actionOverride: s => s.ActionKey.Value == "enchanted-zwerchhau"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_201 }
                : s);
        frozen.Update?.Invoke(lateFrame, lifecycleCtx);
        Assert.True(selector(lateFrame, holdCtx, targetCtx).IsValid);

        // 5. 连击会在下一发 GCD 前过期时不等待。
        var expiringFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(EnchantedRiposteId, 800),
            canSubmitGcd: false, entities: enemies,
            actionOverride: s => s.ActionKey.Value == "enchanted-zwerchhau"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_200 }
                : s);
        frozen.Update?.Invoke(expiringFrame, lifecycleCtx);
        Assert.True(selector(expiringFrame, holdCtx, targetCtx).IsValid);
    }

    [Fact]
    public void HoldComboOutOfRangeDoesNotBurnAccelerationWhileMoving()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var holdCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["hold-combo-out-of-range"] = SettingValue.FromBool(true)
        });

        static ActionStateSnapshot DisableCompetingOgcds(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "fleche" or "contre-sixte" or "embolden" or "manafication" or "engagement" or "displacement" or "corps-a-corps"
                => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 },
            "acceleration" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 30_000 },
            _ => s
        };

        // 1. GCD 冷却中的 oGCD 插槽：移动靠近目标且超距等待时不交促进。
        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, moving: true, combo: new ComboSnapshot(EnchantedRiposteId, 20_000),
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "enchanted-zwerchhau"
                ? DisableCompetingOgcds(s) with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_200 }
                : DisableCompetingOgcds(s));
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:redmage-ogcd"](ogcdFrame, holdCtx), "acceleration");

        // 2. 空闲能力技通道同样不交促进。
        var idleFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, moving: true, combo: new ComboSnapshot(EnchantedRiposteId, 20_000),
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, actionOverride: DisableCompetingOgcds);
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Always:redmage-idle-ogcd"](idleFrame, holdCtx), "acceleration");

        // 3. 默认关闭时同一移动帧仍会交出促进。
        var defaultDecision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](ogcdFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, defaultDecision.Outcome);
        Assert.Equal("acceleration", defaultDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void HoldComboOutOfRangeRecognizesLiveNativeBaseComboIds()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var holdCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["hold-combo-out-of-range"] = SettingValue.FromBool(true)
        });
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:redmage-ogcd"];

        static ActionStateSnapshot OnlyAccelReady(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "fleche" or "contre-sixte" or "embolden" or "manafication" or "engagement" or "displacement" or "corps-a-corps"
                => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 },
            "acceleration" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 30_000 },
            _ => s
        };

        // 1. 真机打完魔回刺/远程魔回刺后 Combo.Action=7504 且 ManaStacks=1：超距静止/移动均空转等待，不打魔续斩也不烧促进。
        var riposteFarStatic = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(7504, 20_000));
        frozen.Update?.Invoke(riposteFarStatic, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(riposteFarStatic, holdCtx).Outcome);

        var riposteFarMoving = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, moving: true, combo: new ComboSnapshot(7504, 20_000),
            actionOverride: OnlyAccelReady);
        frozen.Update?.Invoke(riposteFarMoving, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(riposteFarMoving, holdCtx).Outcome);

        var riposteFarMovingOgcd = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 12f, moving: true, combo: new ComboSnapshot(7504, 20_000),
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: OnlyAccelReady);
        frozen.Update?.Invoke(riposteFarMovingOgcd, lifecycleCtx);
        AssertNotAction(ogcd(riposteFarMovingOgcd, holdCtx), "acceleration");

        var riposteNear = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, targetDistance: 2f, combo: new ComboSnapshot(7504, 20_000));
        frozen.Update?.Invoke(riposteNear, lifecycleCtx);
        var zwerchhauDecision = gcd(riposteNear, holdCtx);
        Assert.Equal(ResolverOutcome.Execute, zwerchhauDecision.Outcome);
        Assert.Equal("enchanted-zwerchhau", zwerchhauDecision.Intent.ActionKey.Value);

        // 2. 真机打完魔交击斩/远程魔交击斩后 Combo.Action=7512 且 ManaStacks=2：超距静止/移动均等待，进近战即打魔连攻。
        var zwerchhauFarMoving = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(25, 25, 2),
            inCombat: true, targetDistance: 12f, moving: true, combo: new ComboSnapshot(7512, 20_000));
        frozen.Update?.Invoke(zwerchhauFarMoving, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(zwerchhauFarMoving, holdCtx).Outcome);

        var zwerchhauNear = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(25, 25, 2),
            inCombat: true, targetDistance: 2f, combo: new ComboSnapshot(7512, 20_000));
        frozen.Update?.Invoke(zwerchhauNear, lifecycleCtx);
        var redoublementDecision = gcd(zwerchhauNear, holdCtx);
        Assert.Equal(ResolverOutcome.Execute, redoublementDecision.Outcome);
        Assert.Equal("enchanted-redoublement", redoublementDecision.Intent.ActionKey.Value);

        // 3. 魔元化 0/0 蓝 + 魔法剑术充能下原生 Combo.Action=7504 且 ManaStacks=1，同样超距等待。
        var swordplayFar = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(0, 0, 1),
            inCombat: true, targetDistance: 12f, moving: true, combo: new ComboSnapshot(7504, 20_000),
            statuses: [new(1, MagickedSwordplayStatus, 1, 20_000, 2)]);
        frozen.Update?.Invoke(swordplayFar, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(swordplayFar, holdCtx).Outcome);

        // 4. 68 级以下无 ManaStacks 特性（Lv50），魔元充足时原生 Combo.Action=7504 同样等待。
        var lv50Far = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(30, 30, 0),
            inCombat: true, targetDistance: 12f, combo: new ComboSnapshot(7504, 20_000), level: 50);
        frozen.Update?.Invoke(lv50Far, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(lv50Far, holdCtx).Outcome);
    }

    [Fact]
    public void RepeatBurstEmboldenFiresWithoutDeadlockAtLowManaOrFinisherAndDoubleWeavesManafication()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:redmage-ogcd"];

        // 先在 5s 记录首轮自身鼓励，随后推进至 125s 进入 IsRepeatBurstWindow（Lv100 且距首轮爆发 >= 55s）。
        var openerBurstFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, nowMs: 5_000, targetDistance: 2f,
            statuses: [new(1, EmboldenSelfStatus, 1, 20_000, 1)]);
        frozen.Update?.Invoke(openerBurstFrame, lifecycleCtx);

        // 1. 复数爆发窗内近战范围且魔元不足 50/50：120s 鼓励转好即开，不死等魔元与第三剑。
        var lowManaMelee = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(30, 30, 0),
            inCombat: true, nowMs: 125_000, targetDistance: 2f, canSubmitGcd: false, canSubmitOgcd: true);
        frozen.Update?.Invoke(lowManaMelee, lifecycleCtx);
        var emboldenLowMana = ogcd(lowManaMelee, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, emboldenLowMana.Outcome);
        Assert.Equal("embolden", emboldenLowMana.Intent.ActionKey.Value);

        // 2. 鼓励刚交出、状态尚未回包（JustEmboldened）且非连击：同 GCD 立刻双插魔元化，不拖到下个 GCD。
        var justEmboldenedFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(30, 30, 0),
            inCombat: true, nowMs: 125_600, targetDistance: 2f, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "embolden"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 119_500 }
                : s);
        frozen.Update?.Invoke(justEmboldenedFrame, lifecycleCtx);
        var manaficationDoubleWeave = ogcd(justEmboldenedFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, manaficationDoubleWeave.Outcome);
        Assert.Equal("manafication", manaficationDoubleWeave.Intent.ActionKey.Value);

        // 3. 已进入收尾段（赤神圣/焦热，ManaStacks=0）：鼓励立刻释放，且魔元化须等收尾连击结束避免断连击。
        var finisherEmboldenFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, nowMs: 245_000, targetDistance: 2f, canSubmitGcd: false, canSubmitOgcd: true,
            combo: new ComboSnapshot(VerholyId, 25_000));
        frozen.Update?.Invoke(finisherEmboldenFrame, lifecycleCtx);
        var emboldenInFinisher = ogcd(finisherEmboldenFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, emboldenInFinisher.Outcome);
        Assert.Equal("embolden", emboldenInFinisher.Intent.ActionKey.Value);

        var finisherManaficationHold = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, nowMs: 245_600, targetDistance: 2f, canSubmitGcd: false, canSubmitOgcd: true,
            combo: new ComboSnapshot(VerholyId, 24_000),
            statuses: [new(1, EmboldenSelfStatus, 1, 19_400, 1)],
            actionOverride: s => s.ActionKey.Value == "embolden"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 119_400 }
                : s);
        frozen.Update?.Invoke(finisherManaficationHold, lifecycleCtx);
        AssertNotAction(ogcd(finisherManaficationHold, resolverCtx), "manafication");

        // 3b. 收尾完成或无未完连击（即使残余 ManaStacks < 3 且 Combo=0）且鼓励已开：立刻允许魔元化，不空等整个爆发窗。
        var noActiveComboManafication = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 1),
            inCombat: true, nowMs: 251_000, targetDistance: 12f, canSubmitGcd: false, canSubmitOgcd: true,
            combo: null,
            statuses: [new(1, EmboldenSelfStatus, 1, 14_000, 1)],
            actionOverride: s => s.ActionKey.Value == "embolden"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 114_000 }
                : s);
        frozen.Update?.Invoke(noActiveComboManafication, lifecycleCtx);
        var manaficationAfterCombo = ogcd(noActiveComboManafication, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, manaficationAfterCombo.Outcome);
        Assert.Equal("manafication", manaficationAfterCombo.Intent.ActionKey.Value);

        // 4. 在近战 1 段且可达有蓝、魔元化就绪时，仍短暂留到第三剑覆盖双决断；但目标超距够不到时立即释放鼓励。
        var midBladeNear = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, nowMs: 365_000, targetDistance: 2f, canSubmitGcd: false, canSubmitOgcd: true,
            combo: new ComboSnapshot(7504, 25_000),
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "engagement" or "corps-a-corps" or "acceleration"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(midBladeNear, lifecycleCtx);
        AssertNotAction(ogcd(midBladeNear, resolverCtx), "embolden");

        var midBladeFar = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(40, 40, 1),
            inCombat: true, nowMs: 365_000, targetDistance: 12f, canSubmitGcd: false, canSubmitOgcd: true,
            combo: new ComboSnapshot(7504, 25_000),
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "engagement" or "corps-a-corps" or "acceleration"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(midBladeFar, lifecycleCtx);
        var emboldenMidBladeFar = ogcd(midBladeFar, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, emboldenMidBladeFar.Outcome);
        Assert.Equal("embolden", emboldenMidBladeFar.Intent.ActionKey.Value);
    }

    [Fact]
    public void AutoRepriseToggleSuppressesMovingAndFightEndRepriseWithoutBlockingHardcastsOrIdleAccel()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var defaultCtx = new ResolverContext(1, default);
        var noRepriseCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-reprise"] = SettingValue.FromBool(false)
        });
        var gcd = frozen.ResolverHandlers["Gcd:redmage-gcd"];

        static ActionStateSnapshot DisableOgcds(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "fleche" or "contre-sixte" or "embolden" or "manafication" or "engagement" or "displacement"
                or "corps-a-corps" or "acceleration" or "swiftcast"
                => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 },
            _ => s
        };

        // 1. 移动且无瞬发兜底时：默认开启打魔续斩，关闭开关后空转不烧魔元。
        var movingFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(30, 30, 0),
            inCombat: true, targetDistance: 12f, moving: true, actionOverride: DisableOgcds);
        frozen.Update?.Invoke(movingFrame, lifecycleCtx);
        var defaultMoving = gcd(movingFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, defaultMoving.Outcome);
        Assert.Equal("enchanted-reprise", defaultMoving.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(movingFrame, noRepriseCtx).Outcome);

        // 2. 关闭魔续斩时，移动空闲窗口仍可交出促进换取瞬发魔法。
        var movingWithAccel = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(30, 30, 0),
            inCombat: true, targetDistance: 12f, moving: true,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: s => s.ActionKey.Value == "acceleration"
                ? s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 30_000 }
                : DisableOgcds(s));
        frozen.Update?.Invoke(movingWithAccel, lifecycleCtx);
        var accelFallback = gcd(movingWithAccel, noRepriseCtx);
        Assert.Equal(ResolverOutcome.Execute, accelFallback.Outcome);
        Assert.Equal("acceleration", accelFallback.Intent.ActionKey.Value);

        // 3. 终战关闭魔续斩：不打魔续斩，且不得压制站定读条（仍正常打出激荡等常规 GCD）。
        var timeline = new TimelineSchedule(7_000, [], [], [], []);
        var fightEndAttempts = Run(100, enemyCount: 1, duration: 7_000, timeline: timeline,
            prepare: world => world.SetGauge(new(JobGaugeKind.RedMage, 1, null) { RedMage = new(30, 30, 0) }),
            configure: ui => ui.SetSetting("auto-reprise", SettingValue.FromBool(false)));
        Assert.DoesNotContain(fightEndAttempts, a => a.ActualId == RedMageActions.EnchantedReprise.CanonicalId);
        Assert.Contains(fightEndAttempts, a => a.ActionKind == ActionKind.Gcd && a.ActualId == JoltIIIId);
    }

    [Fact]
    public void DungeonTrashDyingPackHoldsEmboldenManaficationMeleeAndAccelerationWithEmptyContext()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);

        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(60, 60, 0),
            inCombat: true, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 20_000 }
                : s);
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](ogcdFrame, resolverCtx);
        AssertNotAction(ogcdDecision, "embolden");
        AssertNotAction(ogcdDecision, "manafication");
        AssertNotAction(ogcdDecision, "acceleration");

        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(60, 60, 0),
            inCombat: true, canSubmitGcd: true, canSubmitOgcd: false,
            isDungeon: true, inBossBattle: false, entities: dyingPack);
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:redmage-gcd"](gcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        AssertNotAction(gcdDecision, "enchanted-riposte");
        AssertNotAction(gcdDecision, "enchanted-moulinet");
    }

    [Fact]
    public void MovingHoldsCorpsAndDisplacementWhileAllowingEngagement()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyCtx = new ResolverContext(1, default);
        var allowMovingCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["hold-displacement-moving"] = SettingValue.FromBool(false)
        });

        // 1. 移动中且在近战距离内：默认 hold-displacement-moving=true，原地交剑仍可正常释放。
        var movingWithEngageFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, targetDistance: 2f, moving: true, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, EmboldenSelfStatus, 1, 15_000, 1) },
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "acceleration" or "swiftcast"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(movingWithEngageFrame, lifecycleCtx);
        var engageDecision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](movingWithEngageFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, engageDecision.Outcome);
        Assert.Equal("engagement", engageDecision.Intent.ActionKey.Value);

        // 2. 交剑在冷却、短兵相接与移转就绪时：移动中默认同时锁住短兵相接与移转。
        var movingDashOnlyFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, targetDistance: 2f, moving: true, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, EmboldenSelfStatus, 1, 15_000, 1) },
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "acceleration" or "swiftcast" or "engagement"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(movingDashOnlyFrame, lifecycleCtx);
        var heldDecision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](movingDashOnlyFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.NoDecision, heldDecision.Outcome);

        // 3. 关闭 hold-displacement-moving 私有开关后，移动中允许释放短兵相接。
        var allowedDecision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](movingDashOnlyFrame, allowMovingCtx);
        Assert.Equal(ResolverOutcome.Execute, allowedDecision.Outcome);
        Assert.Equal("corps-a-corps", allowedDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MovementForecastAndStationaryInstantGcdSkipAccelerationAndSwiftcast()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcdKeys = frozen.ActionCatalog.Entries
            .Where(e => e.Kind == ActionKind.Gcd)
            .Select(e => e.Key.Value)
            .ToHashSet(StringComparer.Ordinal);

        ActionStateSnapshot GcdOnRecastOnlyMobilityBuffsReady(ActionStateSnapshot state) =>
            gcdKeys.Contains(state.ActionKey.Value)
                ? state with
                {
                    IsUsable = false,
                    IsOffCooldown = false,
                    CooldownDurationMs = 2_380,
                    CooldownRemainingMs = 1_200,
                    CastTimeMs = state.ActionKey.Value is "enchanted-riposte" or "ranged-riposte" or "resolution" or "grand-impact" ? 0 : 2_000
                }
                : state.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                    or "engagement" or "displacement" or "corps-a-corps"
                    ? state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                    : state;

        // 1. P-13：GCD 复唱转圈中（IsUsable=false, CooldownRemainingMs=1200）移动且下一发是瞬发决断，不抢交促进/即刻。
        var finisherRecastFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(50, 50, 0),
            inCombat: true, moving: true, canSubmitGcd: false, canSubmitOgcd: true,
            combo: new ComboSnapshot(ScorchId, 20_000),
            statuses: new StatusSnapshot[] { new(1, EmboldenSelfStatus, 1, 15_000, 1) },
            actionOverride: GcdOnRecastOnlyMobilityBuffsReady);
        frozen.Update?.Invoke(finisherRecastFrame, lifecycleCtx);
        var finisherOgcd = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](finisherRecastFrame, resolverCtx);
        AssertNotAction(finisherOgcd, "acceleration");
        AssertNotAction(finisherOgcd, "swiftcast");

        // 2. P-06：移动中已持有连续咏唱，不抢交促进/即刻。
        var dualcastMovingFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, moving: true, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, DualcastStatus, 1, 15_000, 1), new(1, EmboldenSelfStatus, 1, 15_000, 1) },
            actionOverride: GcdOnRecastOnlyMobilityBuffsReady);
        frozen.Update?.Invoke(dualcastMovingFrame, lifecycleCtx);
        var dualcastOgcd = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](dualcastMovingFrame, resolverCtx);
        AssertNotAction(dualcastOgcd, "acceleration");
        AssertNotAction(dualcastOgcd, "swiftcast");

        // 3. P-13：站定且下一发预测 GCD 本身是瞬发魔回刺（CastTimeMs=0），oGCD 不空交即刻咏唱。
        var stationaryMeleeFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(60, 60, 0),
            inCombat: true, targetDistance: 2f, moving: false, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, EmboldenSelfStatus, 1, 15_000, 1) },
            actionOverride: s => s.ActionKey.Value == "acceleration"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 55_000 }
                : GcdOnRecastOnlyMobilityBuffsReady(s));
        frozen.Update?.Invoke(stationaryMeleeFrame, lifecycleCtx);
        var stationaryOgcd = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](stationaryMeleeFrame, resolverCtx);
        AssertNotAction(stationaryOgcd, "swiftcast");
    }

    [Fact]
    public void BuffTailPrioritizesPrefulgenceOverFleche()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var frame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, moving: false, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[]
            {
                new(1, EmboldenSelfStatus, 1, 1_800, 1),
                new(1, PrefulgenceReadyStatus, 1, 12_000, 1),
            },
            actionOverride: s => s.ActionKey.Value is "fleche" or "prefulgence"
                ? s
                : s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 });
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("prefulgence", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void SwiftcastUpgradesJoltAt35sEmboldenCooldown()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcdKeys = frozen.ActionCatalog.Entries
            .Where(e => e.Kind == ActionKind.Gcd)
            .Select(e => e.Key.Value)
            .ToHashSet(StringComparer.Ordinal);

        var frame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, moving: false, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s =>
            {
                if (gcdKeys.Contains(s.ActionKey.Value))
                    return s with { CastTimeMs = s.ActionKey.Value == "jolt-iii" ? 2_000 : 0 };
                if (s.ActionKey.Value == "swiftcast")
                    return s;
                if (s.ActionKey.Value == "embolden")
                    return s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 35_000 };
                return s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 };
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("swiftcast", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void FightEndLiquidatesLeftoverManaWithEnchantedRepriseWhenMeleeUnreachable()
    {
        var timeline = new TimelineSchedule(7_000, [], [], [], []);
        var attempts = Run(100, enemyCount: 1, duration: 7_000, timeline: timeline, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.RedMage, 1, null) { RedMage = new(30, 30, 0) });
        });

        var firstGcd = attempts.First(x => x.ActionKind == ActionKind.Gcd);
        Assert.Equal(RedMageActions.EnchantedReprise.CanonicalId, firstGcd.ActualId);
    }

    [Fact]
    public void DungeonTrashDyingPackHoldsViceOfThornsAndPrefulgenceUnlessHealthyOrHighEnd()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);

        ActionStateSnapshot OnlyProcsReady(ActionStateSnapshot state) =>
            state.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                ? state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : state;

        var dyingFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            statuses: new StatusSnapshot[]
            {
                new(1, ThornedFlourishStatus, 1, 20_000, 1),
                new(1, PrefulgenceReadyStatus, 1, 20_000, 1)
            },
            actionOverride: OnlyProcsReady);
        frozen.Update?.Invoke(dyingFrame, lifecycleCtx);

        var held = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](dyingFrame, emptyCtx);
        AssertNotAction(held, "vice-of-thorns");
        AssertNotAction(held, "prefulgence");

        var highEndRelease = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](dyingFrame with { DungeonSaveBurstDisabled = true }, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, highEndRelease.Outcome);
        Assert.Equal("vice-of-thorns", highEndRelease.Intent.ActionKey.Value);

        var bossFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: true, entities: dyingPack,
            statuses: new StatusSnapshot[]
            {
                new(1, ThornedFlourishStatus, 1, 20_000, 1),
                new(1, PrefulgenceReadyStatus, 1, 20_000, 1)
            },
            actionOverride: OnlyProcsReady);
        frozen.Update?.Invoke(bossFrame, lifecycleCtx);
        var bossRelease = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](bossFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, bossRelease.Outcome);
        Assert.Equal("vice-of-thorns", bossRelease.Intent.ActionKey.Value);
    }

    [Fact]
    public void NativeUnreachableBlocksMeleeEntryAndEngagementWhileFallingBackToRanged()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. 距离仅 2m，但原生返回魔回刺不可达：拦截近战并退回远程常规魔法激荡。
        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(60, 60, 0),
            inCombat: true, targetDistance: 2f, canSubmitGcd: true, canSubmitOgcd: false);
        var unreachableBladeFrame = new ReachabilitySpyFrame(gcdFrame, (key, _) => key.Value == "enchanted-riposte" ? false : null);
        frozen.Update?.Invoke(unreachableBladeFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:redmage-gcd"](unreachableBladeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("jolt-iii", gcdDecision.Intent.ActionKey.Value);

        // 2. 交剑原生不可达时（即使距目标 2m）不提交交剑。
        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, targetDistance: 2f, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, EmboldenSelfStatus, 1, 15_000, 1) },
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "acceleration" or "swiftcast" or "corps-a-corps" or "displacement"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        var unreachableEngageFrame = new ReachabilitySpyFrame(ogcdFrame, (key, _) => key.Value == "engagement" ? false : null);
        frozen.Update?.Invoke(unreachableEngageFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](unreachableEngageFrame, resolverCtx);
        AssertNotAction(ogcdDecision, "engagement");
    }

    [Fact]
    public void AccelerationRespectsSwiftcastAndMutualDebounceAndManaficationHoldsJolt()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. Swiftcast active -> AccelerationRule does not stack Acceleration on top of Swiftcast while moving.
        var swiftMovingFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, moving: true, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, SwiftcastStatus, 1, 10_000, 1) },
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "engagement" or "displacement" or "corps-a-corps"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(swiftMovingFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:redmage-ogcd"](swiftMovingFrame, resolverCtx), "acceleration");

        // 2. Acceleration recently submitted (2 charges) -> blocks duplicate Acceleration and mutual Swiftcast.
        var accelHistory = new ExecutionHistoryEntry(
            1, new(1, 1), null, new("acceleration"), 7518u, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var accelPendingOgcd = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, nowMs: 5_000, moving: true, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "acceleration" => s with { CurrentCharges = 2, MaximumCharges = 2 },
                "fleche" or "contre-sixte" or "embolden" or "manafication"
                    or "engagement" or "displacement" or "corps-a-corps"
                    => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 },
                _ => s
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { accelHistory })
        };
        frozen.Update?.Invoke(accelPendingOgcd, lifecycleCtx);
        var ogcdPending = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](accelPendingOgcd, resolverCtx);
        AssertNotAction(ogcdPending, "acceleration");
        AssertNotAction(ogcdPending, "swiftcast");

        // 3. Manafication recently submitted -> GCD holds Jolt until Magicked Swordplay / Manafication lands.
        var manaficationHistory = new ExecutionHistoryEntry(
            2, new(1, 2), null, new("manafication"), ManaficationId, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var manaPendingGcd = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { manaficationHistory })
        };
        frozen.Update?.Invoke(manaPendingGcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:redmage-gcd"](manaPendingGcd, resolverCtx), "jolt-iii");
    }

    [Fact]
    public void DualcastPendingSurvivesSlidecastAndBlocksIdleOgcdAndShortGcdReJolt()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var castingJolt = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, nowMs: 5_000, canSubmitGcd: false, moving: false);
        castingJolt = castingJolt with
        {
            Player = castingJolt.Player with { IsCasting = true, CastActionId = JoltIIIId, CastRemainingMs = 250 }
        };
        frozen.Update?.Invoke(castingJolt, lifecycleCtx);

        // Slidecast completes while moving, Dualcast status delayed, GcdRemainingMs <= 150, IdleOgcd open.
        var slidecastDone = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, nowMs: 5_300, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, moving: true,
            actionOverride: s => s.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "engagement" or "displacement" or "corps-a-corps"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        slidecastDone = slidecastDone with
        {
            ExecutionWindow = slidecastDone.ExecutionWindow with { GcdRemainingMs = 100 }
        };
        frozen.Update?.Invoke(slidecastDone, lifecycleCtx);

        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:redmage-gcd"](slidecastDone, resolverCtx).Outcome);
        var idleOgcd = frozen.ResolverHandlers["Always:redmage-idle-ogcd"](slidecastDone, resolverCtx);
        AssertNotAction(idleOgcd, "acceleration");
        AssertNotAction(idleOgcd, "swiftcast");
    }

    [Fact]
    public void DualPresetsAndSettingsIsolateHighEndDungeonAndMovementHold()
    {
        var frozen = LoadFrozenRotation();
        var ui = Assert.IsType<RotationUi>(frozen.Ui);
        Assert.Equal("7.58.3", ui.Changelog[0].Version);

        var holdSetting = Assert.Single(ui.Settings, s => s.Key == "hold-displacement-moving");
        Assert.True(holdSetting.DefaultValue.Bool);
        Assert.DoesNotContain(ui.Controls, c => c.Key == "hold-displacement-moving");
        var comboRangeSetting = Assert.Single(ui.Settings, s => s.Key == "hold-combo-out-of-range");
        Assert.False(comboRangeSetting.DefaultValue.Bool);
        var autoRepriseSetting = Assert.Single(ui.Settings, s => s.Key == "auto-reprise");
        Assert.True(autoRepriseSetting.DefaultValue.Bool);

        var mutations = ui.Mutations.ToDictionary(m => m.Key, StringComparer.Ordinal);
        var highEnd = Assert.Single(ui.Presets, p => p.Key == "preset.high_end");
        var dungeon = Assert.Single(ui.Presets, p => p.Key == "preset.dungeon");

        var highEndValues = highEnd.MutationKeys.ToDictionary(
            k => mutations[k].SettingKey,
            k => mutations[k].Value.Bool,
            StringComparer.Ordinal);
        Assert.True(highEndValues["custom-opener"]);
        Assert.True(highEndValues["hold-displacement-moving"]);
        Assert.False(highEndValues["heal"]);

        var dungeonValues = dungeon.MutationKeys.ToDictionary(
            k => mutations[k].SettingKey,
            k => mutations[k].Value.Bool,
            StringComparer.Ordinal);
        Assert.False(dungeonValues["custom-opener"]);
        Assert.True(dungeonValues["hold-displacement-moving"]);
        Assert.False(dungeonValues["heal"]);
    }

    [Fact]
    public void PotionToggleUsesIntelligencePotionInOpenerAndSustainedBurstAndDefaultsOff()
    {
        var defaultAttempts = Run(100, enemyCount: 1, duration: 25_000);
        Assert.DoesNotContain(defaultAttempts, a => a.ActionKind == ActionKind.Potion);

        var openerPotionUsed = false;
        var openerAttempts = Run(100, enemyCount: 1, duration: 48_000, countdownMs: 15_000, expectCompletedOpener: true,
            configure: _ => App.Resolve<Configuration>().CombatRoutine.AutoPotion = true,
            inspect: world => openerPotionUsed = world.UseLog.Any(u => u.ActionId == SimulatedPotions.Intelligence.ActionId));
        Assert.Contains(openerAttempts, a => a.ActionKind == ActionKind.Potion && a.ActualId == SimulatedPotions.Intelligence.ActionId);
        Assert.Contains(openerAttempts, a => a.ActualId == ResolutionId);
        Assert.True(openerPotionUsed);

        var sustainedPotionUsed = false;
        var sustainedAttempts = Run(100, enemyCount: 1, duration: 25_000,
            configure: _ => App.Resolve<Configuration>().CombatRoutine.AutoPotion = true,
            inspect: world => sustainedPotionUsed = world.UseLog.Any(u => u.ActionId == SimulatedPotions.Intelligence.ActionId));
        Assert.Contains(sustainedAttempts, a => a.ActionKind == ActionKind.Potion && a.ActualId == SimulatedPotions.Intelligence.ActionId);
        Assert.Contains(sustainedAttempts, a => a.ActualId == EmboldenId);
        Assert.True(sustainedPotionUsed);

        var potionAttempt = sustainedAttempts.First(a => a.ActionKind == ActionKind.Potion);
        var emboldenAttempt = sustainedAttempts.First(a => a.ActualId == EmboldenId);
        Assert.True(potionAttempt.SubmittedAtMs < emboldenAttempt.SubmittedAtMs);
    }

    [Fact]
    public void ShiftedBurstAfter35SecondDowntimeHasZeroFailedActionsAndReengagesBurst()
    {
        var attempts = Run(100, enemyCount: 1, duration: 190_000,
            prepare: world => world.SetSchedule(new FightSchedule(
            [
                new FightSegment(95_000, 130_000, FightWindow.Untargetable)
            ])),
            configure: _ => App.Resolve<Configuration>().CombatRoutine.AutoPotion = true);

        Assert.Contains(attempts, a => a.ActualId == EmboldenId && a.SubmittedAtMs >= 130_000);
        Assert.Contains(attempts, a => a.ActualId == ManaficationId && a.SubmittedAtMs >= 130_000);
        Assert.Contains(attempts, a => a.ActualId == ResolutionId && a.SubmittedAtMs >= 130_000);
    }

    [Fact]
    public void AccelerationNearCapFiresEvenWhenShortCdApproachingWithin12Seconds()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var nearCapFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(20, 20, 0),
            inCombat: true, nowMs: 45_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state => state.ActionKey.Value switch
            {
                "acceleration" => state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 3_500 },
                "fleche" => state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 8_000 },
                "contre-sixte" or "embolden" or "manafication" or "engagement" or "displacement" or "corps-a-corps"
                    => state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 },
                _ => state
            });
        frozen.Update?.Invoke(nearCapFrame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](nearCapFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("acceleration", decision.Intent.ActionKey.Value);
    }

    private sealed class ReachabilitySpyFrame(CombatFrame inner, Func<ActionCatalogKey, ulong, bool?> reachability) : ICombatFrame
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
        public WorldHints WorldHints => inner.WorldHints;
    }

    private static void AssertNotAction(ResolverResult decision, string unexpectedKey)
    {
        if (decision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(unexpectedKey, decision.Intent.ActionKey.Value);
    }

    private static EntitySnapshot[] BuildHostilePack(int count, bool inCombat, uint hp = 10_000_000, uint maxHp = 10_000_000) =>
        Enumerable.Range(0, count).Select(i => new EntitySnapshot(
            (ulong)(Dummy + (ulong)i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(i, 0, 2f), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, hp, maxHp, 0, 0, null, IsDummy: false)).ToArray();

    private static FrozenRotation LoadFrozenRotation()
    {
        var assemblyPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageFolder + ".dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static CombatFrame BuildResolverFrame(
        ActionCatalog catalog,
        RedMageGauge gauge,
        bool inCombat,
        long nowMs = 5_000,
        float targetDistance = 5f,
        StatusSnapshot[]? statuses = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        bool moving = false,
        bool? ogcdQueueOpen = null,
        ComboSnapshot? combo = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        bool isDungeon = false,
        bool inBossBattle = false,
        EntitySnapshot[]? entities = null,
        byte level = 100)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        var resolvedEntities = entities ??
        [
            new EntitySnapshot(
                Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, targetDistance), 0.5f, 0f,
                false, false, null, null, true, true, false, inCombat, 10_000_000, 10_000_000, 0, 0, null)
        ];
        var targetId = resolvedEntities.Length > 0 ? resolvedEntities[0].ObjectId : (ulong?)null;
        harness.CurrentTarget = targetId is { } id ? new CurrentTargetSnapshot(id) : default;
        harness.Player = new PlayerSnapshot(
            1, JobId.RedMage, level, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: targetId)
        {
            Combo = combo
        };
        harness.Gauge = new(JobGaugeKind.RedMage, 1, null) { RedMage = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? nowMs : null, null, 1, 1,
            DutyState.InProgress, 1, false, !isDungeon, level < 100, level)
        {
            IsDungeon = isDungeon,
            InBossBattle = inBossBattle
        };
        harness.Entities.Clear();
        harness.Entities.AddRange(resolvedEntities);
        harness.Statuses.Clear();
        if (statuses is not null)
            harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_380,
                GcdRemainingMs: canSubmitGcd ? 0 : 1_200,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: canSubmitOgcd ? 2 : 0,
                AllowedWeaves: canSubmitOgcd ? 2 : 0,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: canSubmitOgcd ? 2 : 0,
                CanSubmitGcd: canSubmitGcd,
                OgcdQueueOpen: ogcdQueueOpen ?? canSubmitOgcd,
                CanSubmitOgcd: canSubmitOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false)
        };
    }

    private static ActionAttempt[] Run(
        byte level,
        int enemyCount,
        int duration,
        int? countdownMs = null,
        bool disableAoe = false,
        bool dutyTargeting = false,
        Action<SimulatedCombatWorld>? prepare = null,
        Action<SimulatedCombatWorld>? inspect = null, float distance = 2.5f, bool expectCompletedOpener = false,
        Action<IRotationUiSession>? configure = null, int frameMs = FrameMs, TimelineSchedule? timeline = null,
        (int AtMs, bool PlayerInCombat)? earlyPull = null)
    {
        var redMagePack = JobCatalog.For(JobId.RedMage)!;
        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.RedMage, Level = 100, Role = JobRole.MagicDps });
        world.SetSpellSpeed(850);
        var inCombat = countdownMs is null;
        world.SetEncounter(world.Encounter with
        {
            InCombat = inCombat,
            CombatElapsedMs = inCombat ? 0 : null,
            CountdownRemainingMs = countdownMs,
            IsLevelSynced = level < 100,
            SyncedLevel = level < 100 ? level : null
        });
        world.DeclareRange(redMagePack.World.ActionsForLevel(level));
        if (redMagePack.World.Potion is { } potion)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }
        world.DeclareDamageModifiers([.. redMagePack.World.DamageModifiers]);
        world.SetGauge(redMagePack.World.CreateGaugeModel().GetPayload());
        if (enemyCount > 0)
        {
            world.SetCurrentTarget(Dummy);
            world.SetUserTargetObservation(TargetObservationOrigin.User, Dummy, CombatEntityCategory.Hostile);
        }

        var hostiles = Enumerable.Range(0, enemyCount).Select(index => new SimEntity(
            new((ulong)index + Dummy, (uint)index + 1, CombatEntityCategory.Hostile,
                dutyTargeting ? PackPosition(index) : new Vector3(0, 0, distance + index * 0.2f), 0.5f,
                0, false, false, null, null, true, true, false, inCombat, 10_000_000, 10_000_000,
                0, 0, null, IsDummy: !dutyTargeting && index == 0)
            { HasIgnoreMarker = dutyTargeting && enemyCount == 10 && index == 3 }, $"Enemy {index}"));
        var self = new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
            0, false, false, null, null, true, false, false, inCombat, 100_000, 100_000, 10_000, 10_000, null), "Player");
        world.SetEntities([self, .. hostiles]);

        if (dutyTargeting)
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { DutyState = DutyState.InProgress });
            world.SetEnemyList(Enumerable.Range(0, enemyCount).Select(index => Dummy + (ulong)index).ToArray());
        }

        prepare?.Invoke(world);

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
            var manager = App.Resolve<RotationManager>();
            InstallBuiltPackage(manager.AcrRootDirectory, PackageFolder);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            var settings = App.Resolve<AEAssist4.Config.Configuration>().TargetSelector;
            settings.Enabled = dutyTargeting;
            settings.KeepCurrentTarget = true;
            settings.ExcludeIgnoreMarkedTargets = true;

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            if (configure != null)
            {
                var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
                configure(ui);
                ui.PublishFrame();
            }
            combat.IsEnabled = true;
            combat.IsAoeEnabled = !disableAoe;
            combat.IsBurstEnabled = !dutyTargeting;

            var confirmed = new Dictionary<AttemptId, ActionAttempt>();
            for (var elapsed = 0; elapsed < duration; elapsed += frameMs)
            {
                world.Advance(frameMs);
                if (timeline is not null && world.Encounter.InCombat == true)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                if (earlyPull is { } early && elapsed < early.AtMs && elapsed + frameMs >= early.AtMs)
                {
                    Assert.True(world.TryUpdateEntity(Dummy, e => e with { Snapshot = e.Snapshot with { InCombat = true } }));
                    if (early.PlayerInCombat)
                        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                }
                if (countdownMs is { } countdown && elapsed < countdown && elapsed + frameMs >= countdown)
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });

                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                foreach (var attempt in combat.Snapshot.Attempts)
                {
                    if (attempt.State == ActionAttemptState.Confirmed)
                        confirmed.TryAdd(attempt.Id, attempt);
                }
            }

            if (expectCompletedOpener)
                Assert.Equal(PlanState.Completed, combat.Snapshot.PlanState);
            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                action => action.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            inspect?.Invoke(world);
            return confirmed.Values.OrderBy(x => x.SubmittedAtMs).ToArray();
        }
        finally
        {
            core.Dispose();
        }
    }

    internal static void InstallBuiltPackage(string acrRootDirectory, string folder)
    {
        var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyName = folder + ".dll";
        if (!File.Exists(Path.Combine(sourceRoot, assemblyName)))
            throw new FileNotFoundException($"Built package '{folder}' not found.", Path.Combine(sourceRoot, assemblyName));

        var destination = Path.Combine(acrRootDirectory, folder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var destFile = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
            File.Copy(source, destFile, overwrite: true);
        }
    }

    private static CombatFrame BuildCommandFrame(ActionCatalog catalog, bool addleAlreadyCovering = false, float casterDistanceYalms = 5f)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.RedMage, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: 7)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Gauge = new JobGaugePayload(JobGaugeKind.RedMage, 1, null)
        {
            RedMage = new RedMageGauge(50, 50, 0)
        };
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            7, 100, CombatEntityCategory.Hostile, new Vector3(0, 0, casterDistanceYalms), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000, 1_000_000, 0, 0, null));
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.RedMage, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true
        });
        if (addleAlreadyCovering)
            harness.Statuses.Add(new StatusSnapshot(7, 1203, 99, 10_000, 1));
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        return captured;
    }

    /// <summary>在 prepare 阶段把受伤队友同时写入队伍表与实体表（目标解析需要实体在场）。</summary>
    private static void PlaceAllies(SimulatedCombatWorld world, params (ulong Id, uint Hp, float X)[] allies)
    {
        var members = new PartyMemberSnapshot[allies.Length];
        var entities = new List<SimEntity>();
        for (var i = 0; i < allies.Length; i++)
        {
            var (id, hp, x) = allies[i];
            members[i] = new PartyMemberSnapshot((byte)(i + 2), id, JobId.Paladin, 100, hp, 100, 10_000, 10_000, false)
            {
                IsTargetable = true, HitboxRadiusYalms = 0.5f,
                PositionYalms = new Vector3(x, 0, 0), Role = JobRole.Tank
            };
            entities.Add(new SimEntity(new(id, 0, CombatEntityCategory.PartyMember, new Vector3(x, 0, 0), 0.5f,
                0, false, false, null, null, true, false, false, true, hp, 100, 10_000, 10_000, null), $"Ally {id}"));
        }

        world.SetParty(members);
        world.SetEntities([
            new SimEntity(new(worldSelfId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
                0, false, false, null, null, true, false, false, true, 100, 100, 10_000, 10_000, null), "Player"),
            new SimEntity(new(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 2.5f), 0.5f,
                0, false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true), "Enemy 0"),
            .. entities
        ]);
    }

    /// <summary>在 prepare 阶段把倒地队友同时写入队伍表与实体表（用于端到端赤复活验证）。</summary>
    private static void PlaceDeadAllies(SimulatedCombatWorld world, params (ulong Id, JobId Job, JobRole Role, float X)[] allies)
    {
        var members = new PartyMemberSnapshot[allies.Length];
        var entities = new List<SimEntity>();
        for (var i = 0; i < allies.Length; i++)
        {
            var (id, job, role, x) = allies[i];
            members[i] = new PartyMemberSnapshot((byte)(i + 2), id, job, 100, 0, 100, 0, 10_000, true)
            {
                IsTargetable = true, HitboxRadiusYalms = 0.5f,
                PositionYalms = new Vector3(x, 0, 0), Role = role
            };
            entities.Add(new SimEntity(new(id, 0, CombatEntityCategory.PartyMember, new Vector3(x, 0, 0), 0.5f,
                0, false, false, null, null, true, false, true, true, 0, 100, 0, 10_000, null)
            {
                Role = role
            }, $"DeadAlly {id}"));
        }

        world.SetParty(members);
        world.SetEntities([
            new SimEntity(new(worldSelfId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
                0, false, false, null, null, true, false, false, true, 100, 100, 10_000, 10_000, null), "Player"),
            new SimEntity(new(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 2.5f), 0.5f,
                0, false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true), "Enemy 0"),
            .. entities
        ]);
    }

    private static Vector3 PackPosition(int index) => index switch
    {
        0 => new(-7, 0, 0),
        1 => new(8, 0, 0),
        2 => new(10, 0, 3.5f),
        3 => new(10, 0, -3.5f),
        4 => new(0, 0, 8),
        5 => new(0.5f, 0, 15),
        6 => new(-0.5f, 0, 22),
        7 => new(0, 0, -12),
        8 => new(3.5f, 0, -14),
        _ => new(-3.5f, 0, -14)
    };

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }

    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    [Fact]
    public void ManaficationHoldsForEmboldenAfterResetAndAtSyncedLevels()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:redmage-ogcd"];

        // 1. 未观测过首轮爆发（模拟四人本跨波脱战或死亡/开关重开）且鼓励尚余 10s 冷却：魔元化必须暂缓等待鼓励对齐。
        var holdFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(30, 30, 0),
            inCombat: true, nowMs: 120_000, targetDistance: 12f, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "embolden"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 10_000 }
                : s);
        frozen.Update?.Invoke(holdFrame, lifecycleCtx);
        AssertNotAction(ogcd(holdFrame, resolverCtx), "manafication");

        // 2. 鼓励刚交出（JustEmboldened）后立即释放魔元化对齐。
        var alignedFrame = BuildResolverFrame(frozen.ActionCatalog, new RedMageGauge(30, 30, 0),
            inCombat: true, nowMs: 130_600, targetDistance: 12f, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "embolden"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 119_500 }
                : s);
        frozen.Update?.Invoke(alignedFrame, lifecycleCtx);
        var manaResult = ogcd(alignedFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, manaResult.Outcome);
        Assert.Equal("manafication", manaResult.Intent.ActionKey.Value);

        // 3. Lv.80 同步本 250s 连续战斗：除起手外魔元化均须与鼓励对齐（不得提前 10s 偷跑）。
        var syncedAttempts = Run(80, 1, 250_000, countdownMs: 15_000);
        var emboldens = syncedAttempts.Where(a => a.ActualId == EmboldenId).ToArray();
        var manafications = syncedAttempts.Where(a => a.ActualId == ManaficationId).ToArray();
        Assert.True(emboldens.Length >= 2 && manafications.Length >= 2,
            $"Expected >=2 bursts at Lv80, emb=[{string.Join(",", emboldens.Select(e => e.SubmittedAtMs))}], mana=[{string.Join(",", manafications.Select(m => m.SubmittedAtMs))}]");
        for (var i = 1; i < manafications.Length; i++)
        {
            var m = manafications[i];
            var nearestEmb = emboldens.OrderBy(e => Math.Abs(e.SubmittedAtMs - m.SubmittedAtMs)).First();
            Assert.True(m.SubmittedAtMs >= nearestEmb.SubmittedAtMs && m.SubmittedAtMs - nearestEmb.SubmittedAtMs <= 15_000,
                $"Lv80 Manafication#{i}@{m.SubmittedAtMs} drifted from Embolden@{nearestEmb.SubmittedAtMs}");
        }
    }
}
