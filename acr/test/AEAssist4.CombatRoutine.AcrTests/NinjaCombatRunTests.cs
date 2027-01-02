using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主加载忍者包并验证循环、结印忍术、天地人、忍气/风缠与减伤命令。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class NinjaCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "NinjaAI";
    private const string RotationKey = "AEAssist.ACR.NinjaAI::ai.nin";

    private const uint SpinningEdgeId = 2240;
    private const uint ShadeShiftId = 2241;
    private const uint GustSlashId = 2242;
    private const uint ThrowingDaggerId = 2247;
    private const uint MugId = 2248;
    private const uint DeathBlossomId = 2254;
    private const uint AeolianEdgeId = 2255;
    private const uint TrickAttackId = 2258;
    private const uint TenId = 2259;
    private const uint NinjutsuId = 2260;
    private const uint ChiId = 2261;
    private const uint JinId = 2263;
    private const uint KassatsuId = 2264;
    private const uint ArmorCrushId = 3563;
    private const uint DreamWithinADreamId = 3566;
    private const uint HellfrogMediumId = 7401;
    private const uint BhavacakraId = 7402;
    private const uint TenChiJinId = 7403;
    private const uint FeintId = 7549;
    private const uint TrueNorthId = 7546;
    private const uint ArmsLengthId = 7548;
    private const uint HakkeMujinsatsuId = 16488;
    private const uint MeisuiId = 16489;
    private const uint BunshinId = 16493;
    private const uint TcjFumaId = 18873;
    private const uint TcjRaitonId = 18877;
    private const uint TcjSuitonId = 18881;
    private const uint PhantomKamaitachiId = 25774;
    private const uint ForkedRaijuId = 25777;
    private const uint FleetingRaijuId = 25778;
    private const uint DokumoriId = 36957;
    private const uint KunaisBaneId = 36958;
    private const uint DeathfrogMediumId = 36959;
    private const uint ZeshoMeppoId = 36960;
    private const uint TenriJindoId = 36961;

    private const uint MudraStatusId = 496;
    private const uint FeintStatusId = 1195;
    private const uint BunshinStatusId = 1954;
    private const uint ShadowWalkerStatusId = 3848;
    private const uint DokumoriStatusId = 3849;
    private const uint HigiStatusId = 3850;
    private const uint KunaisBaneStatusId = 3906;

    [Fact]
    public void JobDefinitionExposesStableFactsHashMatchingOwnFacts()
    {
        var pack = JobCatalog.For(JobId.Ninja)!;
        Assert.Equal("ninja", pack.Id);
        Assert.Equal(JobId.Ninja, pack.Job);
        Assert.Equal(JobGaugeKind.Ninja, pack.GaugeKind);
        Assert.Equal(AEAssist4.Jobs.Ninja.NinjaJobFacts.ComputeFactsHash(), pack.FactsHash);
    }

    [Fact]
    public void ShukuchiTcjVariantsAoeFalloffHideAndPotionAreModeled()
    {
        var pack = JobCatalog.For(JobId.Ninja)!;
        var lv73 = pack.World.ActionsForLevel(73);
        var lv100 = pack.World.ActionsForLevel(100);

        var shukuchi73 = Assert.Single(lv73, a => a.ActionId == 2262);
        Assert.Equal(1, shukuchi73.Charges);
        Assert.Equal(20f, shukuchi73.RangeYalms);
        Assert.Equal(60_000f, shukuchi73.RecastMs);

        var shukuchi100 = Assert.Single(lv100, a => a.ActionId == 2262);
        Assert.Equal(2, shukuchi100.Charges);

        Assert.Equal(1f, Assert.Single(lv100, a => a.ActionId == PhantomKamaitachiId).AoeSecondaryPotencyMultiplier);
        Assert.Equal(1f, Assert.Single(lv100, a => a.ActionId == DokumoriId).AoeSecondaryPotencyMultiplier);

        var world = World(100);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Enemy);

        Assert.True(world.TryUseAction(2245, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(614, (uint)world.Player.ObjectId, out var hideRemaining));
        // 隐遁（614）为无倒计时常驻状态，模拟与真机口径一致上报 RemainingMs = 0 且不随时间过期。
        Assert.Equal(0L, hideRemaining);

        world.SetStatuses([new(world.Player.ObjectId, 1186, world.Player.ObjectId, 6_000, 0)]);
        Assert.True(world.TryUseAction(18874, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(18878, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(18879, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.True(world.TryGetStatus(ShadowWalkerStatusId, (uint)world.Player.ObjectId, out _));

        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Dexterity.ActionId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.Advance(2_000);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_500);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);
    }

    [Theory]
    [InlineData(5, new uint[] { SpinningEdgeId, GustSlashId, SpinningEdgeId }, null)]
    [InlineData(30, new uint[] { SpinningEdgeId, GustSlashId }, NinjutsuId)]
    [InlineData(54, new uint[] { SpinningEdgeId, GustSlashId, ArmorCrushId }, TrickAttackId)]
    [InlineData(100, new uint[] { SpinningEdgeId, GustSlashId, ArmorCrushId }, KunaisBaneId)]
    public void LevelSyncChoosesAvailableComboNinjutsuAndBurstActions(byte level, uint[] expectedCombo, uint? expectedKeyAction)
    {
        // 满级完整爆发含生杀、天地人和雷兽，模拟器中第三段连击在 28.2 秒落位。
        var attempts = Run(World(level), level == 100 ? 30_000 : 26_000);
        var comboActions = attempts.Where(a => a.ActualId is SpinningEdgeId or GustSlashId or AeolianEdgeId or ArmorCrushId);
        Assert.Equal(expectedCombo, comboActions.Take(expectedCombo.Length).Select(a => a.ActualId));
        if (expectedKeyAction is { } expectedId)
            Assert.Contains(attempts, a => a.ActualId == expectedId);
    }

    [Fact]
    public void FullLevel100BurstExecutesKunaiDokumoriKassatsuTcjTenriMeisuiZeshoBunshinAndRaiju()
    {
        var world = World();
        var attempts = Run(world, 30_000);

        Assert.Contains(attempts, a => a.ActualId == DokumoriId);
        Assert.Contains(attempts, a => a.ActualId == KunaisBaneId);
        Assert.Contains(attempts, a => a.ActualId == KassatsuId);
        Assert.Contains(attempts, a => a.ActualId == TenChiJinId);
        Assert.Contains(attempts, a => a.ActualId == TcjFumaId);
        Assert.Contains(attempts, a => a.ActualId == TcjRaitonId);
        Assert.Contains(attempts, a => a.ActualId == TcjSuitonId);
        Assert.Contains(attempts, a => a.ActualId == TenriJindoId);
        Assert.Contains(attempts, a => a.ActualId == MeisuiId);
        Assert.Contains(attempts, a => a.ActualId == ZeshoMeppoId);
        Assert.Contains(attempts, a => a.ActualId == DreamWithinADreamId);
        Assert.Contains(attempts, a => a.ActualId == BunshinId);
        Assert.Contains(attempts, a => a.ActualId == FleetingRaijuId);
        Assert.Contains(attempts, a => a.ActualId == PhantomKamaitachiId);
    }

    [Theory]
    [InlineData(1, TcjFumaId, TcjRaitonId, TcjSuitonId)]
    [InlineData(4, 18875u, 18876u, 18880u)]
    public void TenChiJinFollowsSealsEvenWhenAllStepsAppearReady(int enemies, uint first, uint second, uint third)
    {
        var world = World(enemies: enemies);
        world.SetStatuses([new(world.Player.ObjectId, 1186, world.Player.ObjectId, 6000, 0)]);
        var attempts = Run(world, 3500);
        Assert.Equal(new[] { first, second, third }, attempts.Where(a => a.ActualId is >= 18873 and <= 18881).Select(a => a.ActualId));
    }

    [Theory]
    [InlineData(45, 501u)]
    [InlineData(57, 3848u)]
    public void CompletedMudraUsesClientSealOrder(byte seals, uint status)
    {
        var world = World();
        world.SetStatuses([new(world.Player.ObjectId, MudraStatusId, world.Player.ObjectId, 5000, seals)]);
        var attempts = Run(world, 900);
        Assert.Equal(NinjutsuId, attempts[0].ActualId);
        Assert.True(world.TryGetStatus(status, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void SecondBurstPreparesSuitonAgainAfterFirstShadowWalkerIsConsumed()
    {
        var world = World();
        Run(world, 90_000);
        // 调度快照仅保留最近的尝试，90 秒可能已覆盖第一轮。按完整落地记录核对。
        var ids = world.UseLog.Select(a => a.ActionId).ToArray();
        var first = Array.IndexOf(ids, KunaisBaneId);
        Assert.True(first >= 0);
        var second = Array.IndexOf(ids, KunaisBaneId, first + 1);
        Assert.True(second > first, string.Join(",", ids));
        var seals = ids[(first + 1)..second].Where(id => id is TenId or ChiId or JinId or NinjutsuId);
        Assert.Equal(new[] { TenId, ChiId, JinId, NinjutsuId }, seals.TakeLast(4));
    }

    [Fact]
    public void KassatsuUsesEnhancedMudraWithBothChargesSpent()
    {
        var world = World();
        SpendMudraCharges(world);
        world.SetStatuses([new(Enemy, KunaisBaneStatusId, world.Player.ObjectId, 12_000, 1)]);
        var attempts = Run(world, 8500);
        var index = Array.FindIndex(attempts, a => a.ActualId == KassatsuId);
        Assert.True(index >= 0);
        Assert.Equal(new[] { TenId, JinId, NinjutsuId }, attempts.Skip(index + 1)
            .Where(a => a.ActualId is TenId or ChiId or JinId or NinjutsuId).Take(3).Select(a => a.ActualId));
    }

    [Fact]
    public void KazematoiAndNinkiSimulationGenerateSpendAndEmpowerCorrectly()
    {
        var world = World();

        // 双刃旋 -> 绝风 -> 强甲破点突：获得 5 + 5 + 15 = 25 忍气，2 档风缠。
        Use(world, SpinningEdgeId);
        Use(world, GustSlashId);
        Use(world, ArmorCrushId);
        var afterArmor = ReadGauge(world);
        Assert.Equal(25, afterArmor.Ninki);
        Assert.Equal(2, afterArmor.Kazematoi);

        // 双刃旋 -> 绝风 -> 旋风刃：消耗 1 档风缠，总忍气 25 + 5 + 5 + 15 = 50。
        Use(world, SpinningEdgeId);
        Use(world, GustSlashId);
        Use(world, AeolianEdgeId);
        var aeolianDmg = world.LastDamageAmount;
        var afterAeolian = ReadGauge(world);
        Assert.Equal(50, afterAeolian.Ninki);
        Assert.Equal(1, afterAeolian.Kazematoi);
        Assert.True(aeolianDmg > 0);

        // 分身之术消耗 50 忍气并赋予 5 层分身，战技追击每发 +5 忍气。
        Use(world, BunshinId, self: true);
        Assert.Equal(0, ReadGauge(world).Ninki);
        Assert.True(world.TryGetStatus(BunshinStatusId, (uint)world.Player.ObjectId, out _));
        Use(world, SpinningEdgeId);
        Assert.Equal(10, ReadGauge(world).Ninki);
    }

    [Fact]
    public void MeleeWeaponskillCancelsRaijuAndAreaComboGrantsTenNinki()
    {
        var world = World();
        world.SetStatuses([new(world.Player.ObjectId, 2690, world.Player.ObjectId, 25_000, 2)]);
        Use(world, DeathBlossomId, self: true);
        Assert.False(world.TryGetStatus(2690, (uint)world.Player.ObjectId, out _));
        Use(world, HakkeMujinsatsuId, self: true);
        Assert.Equal(10, ReadGauge(world).Ninki);
    }

    [Theory]
    [InlineData(77, 15)]
    [InlineData(78, 20)]
    [InlineData(84, 25)]
    public void FinisherNinkiTracksSyncedTraits(byte level, int ninki)
    {
        var world = World(level);
        Use(world, SpinningEdgeId);
        Use(world, GustSlashId);
        Use(world, ArmorCrushId);
        Assert.Equal(ninki, ReadGauge(world).Ninki);
    }

    [Fact]
    public void RaijuIsSpentBeforeResumingGustSlashCombo()
    {
        var world = World();
        SpendMudraCharges(world);
        Use(world, SpinningEdgeId);
        Use(world, GustSlashId);
        world.SetStatuses([new(world.Player.ObjectId, 2690, world.Player.ObjectId, 25_000, 1)]);
        var attempts = RunWithFrames(world, 1_000, (_, _) => App.Resolve<ICombatRoutineService>().IsBurstEnabled = false);
        Assert.Equal(FleetingRaijuId, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void FinalComboWithoutKazematoiStillUsesArmorCrush()
    {
        var world = World();
        SpendMudraCharges(world);
        Use(world, SpinningEdgeId);
        Use(world, GustSlashId);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 100_000 });
        var schedule = new TimelineSchedule(lengthMs: 105_000, segments: [], dotBlacklist: [], targets: [], burstWindows: []);
        var attempts = RunWithTimeline(world, schedule, 1_000, (scenario, elapsed) =>
        {
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 100_000 + elapsed });
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsBurstEnabled = false;
        });
        Assert.Equal(ArmorCrushId, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Theory]
    [InlineData(90, false, DeathBlossomId)]
    [InlineData(100, false, SpinningEdgeId)]
    [InlineData(100, true, DeathBlossomId)]
    public void ThreeTargetFillerAccountsForLevelAndDoton(byte level, bool doton, uint expected)
    {
        var world = World(level, enemies: 3);
        SpendMudraCharges(world);
        if (doton)
            world.SetStatuses([new(world.Player.ObjectId, 501, world.Player.ObjectId, 15_000, 1)]);
        var attempts = Run(world, 1_000);
        Assert.Equal(expected, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void AreaPackUsesDeathBlossomHakkeAndHellfrogWhileAoeDisableKeepsSingleTarget()
    {
        var aoeAttempts = Run(World(enemies: 4), 22_000);
        var self = SimulatedPlayer.Default.ObjectId;
        Assert.Contains(aoeAttempts, a => a.ActualId == DeathBlossomId && a.TargetObjectId == self);
        Assert.Contains(aoeAttempts, a => a.ActualId == HakkeMujinsatsuId && a.TargetObjectId == self);
        Assert.Contains(aoeAttempts, a => a.ActualId is HellfrogMediumId or DeathfrogMediumId);
        Assert.DoesNotContain(aoeAttempts, a => a.ActualId is SpinningEdgeId or GustSlashId or AeolianEdgeId);

        var stAttempts = RunWithFrames(World(enemies: 4), 22_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });
        Assert.DoesNotContain(stAttempts, a => a.ActualId is DeathBlossomId or HakkeMujinsatsuId or HellfrogMediumId or DeathfrogMediumId);
        Assert.Contains(stAttempts, a => a.ActualId == SpinningEdgeId && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void OutsideMeleeRangeUsesRangedNinjutsuForkedRaijuAndThrowingDagger()
    {
        var world = World(distance: 12f);
        var attempts = Run(world, 12_000);

        Assert.Contains(attempts, a => a.ActualId == NinjutsuId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == ThrowingDaggerId && a.TargetObjectId == Enemy);
        Assert.DoesNotContain(attempts, a => a.ActualId is SpinningEdgeId or KunaisBaneId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(2_000)]
    [InlineData(2_800)]
    [InlineData(4_200)]
    [InlineData(4_600)]
    public void CountdownSuitonDefaultsOnAndHonorsCancellation(int? cancelAtMs)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { CountdownRemainingMs = 6000, InCombat = false, CombatElapsedMs = null });
        var idleEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            idleEnemy with { Snapshot = idleEnemy.Snapshot with { InCombat = false } }
        ]);

        var attempts = RunWithFrames(world, 6_500, (scenario, elapsed) =>
        {
            if (elapsed == cancelAtMs)
            {
                if (elapsed > 2_500)
                    Assert.True(scenario.TryGetStatus(MudraStatusId, (uint)scenario.Player.ObjectId, out _));
                scenario.SetEncounter(scenario.Encounter with { CountdownRemainingMs = null });
            }
        });

        if (cancelAtMs is null)
        {
            var suiton = Assert.Single(attempts, a => a.ActualId == NinjutsuId && a.SubmittedAtMs < 6000);
            Assert.InRange(suiton.SubmittedAtMs, 4000, 5999);
            Assert.True(world.TryGetStatus(ShadowWalkerStatusId, (uint)world.Player.ObjectId, out _));
        }
        else if (cancelAtMs is > 2_500)
        {
            Assert.Contains(attempts, a => a.ActualId == TenId);
            if (cancelAtMs >= 4_200)
                Assert.Contains(attempts, a => a.ActualId == ChiId);
            if (cancelAtMs == 4_600)
                Assert.Contains(attempts, a => a.ActualId == JinId);
            Assert.DoesNotContain(attempts, a => a.SubmittedAtMs >= cancelAtMs.Value || a.ActualId == NinjutsuId);
        }
        else
        {
            // 最后 100ms 开怪窗口（PullWindowOpen）允许无预拉抢开，仅验证 100ms 之前保持静默。
            Assert.DoesNotContain(attempts, a => a.SubmittedAtMs < 5_900);
        }
    }

    [Theory]
    [InlineData(true, true, 120_000, true)]
    [InlineData(true, true, 60_000, false)]
    [InlineData(false, true, 0, false)]
    [InlineData(true, false, 0, false)]
    public void PotionRequiresOptInConfiguredItemAndEvenMinuteBurst(bool enabled, bool configured, long elapsed, bool expected)
    {
        const uint itemId = 42_022;
        var world = World();
        world.SetEncounter(world.Encounter with { CombatElapsedMs = elapsed });
        if (elapsed == 60_000)
            world.PutOnRecast(DokumoriId, 60_000);
        world.SetStatuses([new(world.Player.ObjectId, ShadowWalkerStatusId, world.Player.ObjectId, 20_000, 1)]);
        if (configured)
        {
            world.SetPotionItemId(itemId);
            world.Declare(SimulatedActionSpec.Item(itemId, recastMs: 270_000, animationLockMs: 1100));
        }

        var attempts = RunWithFrames(world, 20_000, (scenario, stepElapsed) =>
        {
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = elapsed + stepElapsed });
        }, ("potion", enabled));
        if (expected)
        {
            var potion = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
            Assert.Equal(itemId, potion.ActualId);
        }
        else
        {
            Assert.DoesNotContain(attempts, a => a.ActionKind == ActionKind.Potion);
        }
    }

    [Fact]
    public void BurstPotionUsesDexterityPotionInBurstLandsMedicatedNoDoubleDrinkAndRespectsWeaveRoom()
    {
        var pack = JobCatalog.For(JobId.Ninja)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World();
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.SetStatuses([new(world.Player.ObjectId, ShadowWalkerStatusId, world.Player.ObjectId, 20_000, 1)]);

        var medicatedObserved = false;
        var attempts = RunWithFrames(world, 25_000, (scenario, _) =>
        {
            if (scenario.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)scenario.Player.ObjectId, out var rem) && rem > 0)
                medicatedObserved = true;
        }, ("potion", true));

        var potionAttempt = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
        Assert.Equal(potion.ActionId, potionAttempt.ActualId);
        Assert.True(medicatedObserved, "Expected Medicated (49) status to land after drinking Dexterity potion.");

        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var dummyEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: true);
        var readyBase = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0),
            inCombat: true, nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [dummyEntity],
            statuses: [new(7, DokumoriStatusId, 1, 18_000, 1)],
            actionOverride: s => s.ActionKey.Value == "potion"
                ? s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 });

        var shortWeave = readyBase with { ExecutionWindow = readyBase.ExecutionWindow with { GcdRemainingMs = 700 } };
        frozen.Update?.Invoke(shortWeave, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:ninja-ogcd"](shortWeave, potionCtx).Outcome);

        var sufficientWeave = readyBase with { ExecutionWindow = readyBase.ExecutionWindow with { GcdRemainingMs = 1_200 } };
        frozen.Update?.Invoke(sufficientWeave, lifecycleCtx);
        var allowed = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](sufficientWeave with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
        Assert.Equal("potion", allowed.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(5, false, "feint")]
    [InlineData(15, false, "shade-shift")]
    [InlineData(5, true, "shade-shift")]
    public void MitigationPrefersFeintInRangeAndFallsBackToShadeShift(float distance, bool feintCovered, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is FeintId or ShadeShiftId);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Ninja, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000).Snapshot },
                EnemyList = new EnemyListSnapshot(Availability.Available, new[] { new EnemyListEntry(Enemy, 100) }),
                Statuses = feintCovered ? new[] { new StatusSnapshot(Enemy, FeintStatusId, 11, 5000, 1) } : Array.Empty<StatusSnapshot>(),
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key,
                    Availability = Availability.Available,
                    CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true
                }).ToArray()
            };

            var action = rotation.ResolveMitigation(frame, new MitigationRequest(Enemy, 1000, 2500), 1);
            Assert.Equal(expected, action?.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void StandardizedCommandsRegisterSpecsAndExecuteReadyActions()
    {
        using var directory = new TemporaryDirectory();
        InstallBuiltNinjaPackage(directory.Path);
        var assemblyPath = Path.Combine(directory.Path, PackageFolder, "NinjaAI.dll");
        var context = new PackageAssemblyLoadContext(assemblyPath, PackageSessionKey.Create("ninja-cmd-test"));
        try
        {
            var assembly = context.LoadFromAssemblyName(new AssemblyName("NinjaAI"));
            var packageType = assembly.GetTypes()
                .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
            var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
            var info = Assert.Single(package.GetRotations());
            var rotation = package.CreateRotation(info.RotationId);
            var frozen = rotation.Freeze();
            var manifest = AcrCapabilityExporter.FromRotation(info, rotation, JobCatalog.For(JobId.Ninja));
            var apiDoc = AcrCapabilityExporter.ApiDocumentFromRotation(package.PackageId, info, rotation, JobCatalog.For(JobId.Ninja));

            string[] expectedCommands = ["mit.party.feint", "mit.self.shade_shift", "util.true_north", "util.anti_kb"];
            foreach (var cmd in expectedCommands)
            {
                Assert.Contains(cmd, manifest.CommandNames);
                Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler '{cmd}'.");
                Assert.NotNull(apiDoc.Commands.Single(c => c.Name == cmd).Spec);
            }

            var harness = new HeadlessCombatHarness { NowMs = 5_000 };
            harness.Player = new PlayerSnapshot(
                1, JobId.Ninja, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: 7)
            {
                HitboxRadiusYalms = 0.5f
            };
            harness.CurrentTarget = new CurrentTargetSnapshot(7);
            harness.Entities.Clear();
            harness.Entities.Add(Entity(7, CombatEntityCategory.Hostile, new Vector3(3f, 0f, 0f), 100_000).Snapshot);
            harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
            harness.ConfigureActions(frozen.ActionCatalog.Entries.Select(static e =>
                new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

            CombatFrame frame = default;
            Assert.True(harness.Publish(captured => frame = captured));

            var ctx = new NamedCommandContext(0, default);
            Assert.Equal("feint", frozen.CommandHandlers["mit.party.feint"](frame, ctx).Intent.ActionKey.Value);
            Assert.Equal("shade-shift", frozen.CommandHandlers["mit.self.shade_shift"](frame, ctx).Intent.ActionKey.Value);
            Assert.Equal("true-north", frozen.CommandHandlers["util.true_north"](frame, ctx).Intent.ActionKey.Value);
            Assert.Equal("arms-length", frozen.CommandHandlers["util.anti_kb"](frame, ctx).Intent.ActionKey.Value);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void DeferredMudraCommandsReplayInOrderAfterMudraEnds()
    {
        var frozen = LoadFrozenRotation();
        var cmdCtx = new NamedCommandContext(0, default);
        var resolverCtx = new ResolverContext(1, default);
        var locked = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 10_000, statuses: [new(1, MudraStatusId, 1, 5_000, 1)], canSubmitGcd: false, canSubmitOgcd: true);
        var free = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 10_100, statuses: [], canSubmitGcd: false, canSubmitOgcd: true);

        Assert.Equal(NamedCommandOutcome.Completed, frozen.CommandHandlers["mit.self.shade_shift"](locked, cmdCtx).Outcome);
        Assert.Equal(NamedCommandOutcome.Completed, frozen.CommandHandlers["mit.party.feint"](locked, cmdCtx).Outcome);

        var first = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](free, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, first.Outcome);
        Assert.Equal("shade-shift", first.Intent.ActionKey.Value);

        var second = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](free, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, second.Outcome);
        Assert.Equal("feint", second.Intent.ActionKey.Value);
    }

    [Fact]
    public void SingleDeferredCommandConsumedThenRedeferredStillReplays()
    {
        var frozen = LoadFrozenRotation();
        var cmdCtx = new NamedCommandContext(0, default);
        var resolverCtx = new ResolverContext(1, default);
        var locked = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 10_000, statuses: [new(1, MudraStatusId, 1, 5_000, 1)], canSubmitGcd: false, canSubmitOgcd: true);
        var free = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 10_100, statuses: [], canSubmitGcd: false, canSubmitOgcd: true);

        Assert.Equal(NamedCommandOutcome.Completed, frozen.CommandHandlers["util.anti_kb"](locked, cmdCtx).Outcome);
        var first = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](free, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, first.Outcome);
        Assert.Equal("arms-length", first.Intent.ActionKey.Value);

        // 单条补发后立刻再入队：若上一次出队重复扣减计数，这里会丢命令或越界。
        Assert.Equal(NamedCommandOutcome.Completed, frozen.CommandHandlers["mit.self.shade_shift"](locked, cmdCtx).Outcome);
        var next = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](free, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, next.Outcome);
        Assert.Equal("shade-shift", next.Intent.ActionKey.Value);
    }

    [Fact]
    public void NinjaMudraBreaksWhenNonNinjutsuActionIsUsedDuringSeal()
    {
        var world = World();
        world.SetStatuses([new(world.Player.ObjectId, MudraStatusId, world.Player.ObjectId, 5_000, 1)]);

        Use(world, 2241, self: true); // 残影（非忍术能力技）

        Assert.False(world.TryGetStatus(MudraStatusId, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void NinjaTenChiJinIsNotInterruptedByItsOwnActivationWhenEffectLandingIsDelayed()
    {
        var world = World();
        world.EffectLandDelayMs = 500;

        Use(world, 7403, self: true); // 天地人本体：状态落地早于战果结算时，不能把自己清掉

        Assert.True(world.TryGetStatus(1186, (uint)world.Player.ObjectId, out _));

        Use(world, 2241, self: true); // 天地人期间插残影应打断

        Assert.False(world.TryGetStatus(1186, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void NinjaOverlayPanesExposeControlsHotkeysAndDebugPanel()
    {
        var result = InRotation(World(), (_, loaded) =>
        {
            var controlsPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
            var panel = Assert.Single(loaded.Rotation.StandalonePanels);
            return (controlsPane.ItemKeys.ToArray(), hotkeysPane.ItemKeys.ToArray(), panel.PanelKey);
        });

        Assert.DoesNotContain("countdown-pull", result.Item1);
        Assert.DoesNotContain("potion", result.Item1);
        Assert.Contains("host.combat.auto-mitigation", result.Item1);
        Assert.Contains("host.combat.burst", result.Item1);
        Assert.Contains("host.combat.aoe", result.Item1);
        Assert.Contains("host.combat.auto-potion", result.Item1);
        Assert.Equal(4, result.Item2.Length);
        Assert.Equal("nin.debug", result.Item3);
    }

    private static void SpendMudraCharges(SimulatedCombatWorld world)
    {
        for (var i = 0; i < 2; i++)
        {
            Use(world, TenId, self: true);
            Use(world, NinjutsuId);
        }
    }

    private static NinjaGauge ReadGauge(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var gauge));
        return Assert.IsType<NinjaGauge>(gauge.Ninja);
    }

    private static void Use(SimulatedCombatWorld world, uint actionId, bool self = false)
    {
        var target = ResolvedActionTarget.ForObjectId(self ? world.Player.ObjectId : Enemy);
        Assert.True(world.TryUseAction(actionId, MemActionKind.Action, target).Succeeded, world.LastFailureReason);
        world.Advance(2500);
    }

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f, uint hp = 100)
    {
        var pack = JobCatalog.For(JobId.Ninja)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Ninja, Level = 100, Role = JobRole.MeleeDps, CurrentHp = hp });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.DeclareHitScalings([.. pack.World.HitScalings]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        var hostiles = Enumerable.Range(0, enemies).Select(index =>
            Entity(Enemy + (ulong)index, CombatEntityCategory.Hostile, new Vector3(distance, 0, index - 1), 100_000));
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, hp), .. hostiles]);
        return world;
    }

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, false, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: id == Enemy), $"Actor {id}");

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, params (string Key, bool Enabled)[] toggles) =>
        RunWithFrames(world, duration, null, toggles);

    private static ActionAttempt[] RunWithFrames(SimulatedCombatWorld world, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, params (string Key, bool Enabled)[] toggles) =>
        RunWithTimeline(world, null, duration, beforeFrame, toggles);

    private static ActionAttempt[] RunWithTimeline(SimulatedCombatWorld world, TimelineSchedule? timeline, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, params (string Key, bool Enabled)[] toggles) =>
        InRotation(world, (host, loaded) =>
        {
            var ui = loaded.Ui;
            foreach (var (key, enabled) in toggles)
            {
                if (key == "potion")
                    App.Resolve<Configuration>().CombatRoutine.AutoPotion = enabled;
                else if (key == "auto-hide")
                    Assert.True(ui.SetSetting(key, SettingValue.FromBool(enabled)));
                else
                    Assert.True(ui.SetControl(key, SettingValue.FromBool(enabled)));
            }
            ui.PublishFrame();
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                beforeFrame?.Invoke(world, elapsed + 100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts
                .Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted)
                .ToArray();
        }, timeline);

    private static T InRotation<T>(SimulatedCombatWorld world, Func<MockDalamudHost, LoadedRotation, T> run,
        TimelineSchedule? timeline = null)
    {
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            if (timeline is not null)
            {
                for (var i = overrides.Count - 1; i >= 0; i--)
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                overrides.AddSingleton<ICombatTimeline>(new StaticTimeline(timeline));
            }
        });

        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallBuiltNinjaPackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            App.Resolve<Configuration>().TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            return run(host, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation));
        }
        finally
        {
            core.Dispose();
        }
    }

    private static void InstallBuiltNinjaPackage(string acrRootDirectory)
    {
        var sourceRoot = BuiltPackageDirectory();
        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
    }

    private static string BuiltPackageDirectory() =>
        Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);

    [Fact]
    public void PrecombatTeammatePullEngagesImmediatelyInSingleAndAoe()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new NinjaGauge(0, 0);

        static ActionStateSnapshot NoMudraCharges(ActionStateSnapshot state) =>
            state.ActionKey.Value == "ten"
                ? state with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, MaximumCharges = 2, CooldownRemainingMs = 15_000 }
                : state;

        var singleFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false,
            targetInCombat: true, actionOverride: NoMudraCharges);
        frozen.Update?.Invoke(singleFrame, lifecycleCtx);
        var singleDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](singleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, singleDecision.Outcome);
        Assert.Equal("spinning-edge", singleDecision.Intent.ActionKey.Value);

        var packFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false,
            entities: BuildHostilePack(4, inCombat: true), actionOverride: NoMudraCharges);
        frozen.Update?.Invoke(packFrame, lifecycleCtx);
        var packDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](packFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, packDecision.Outcome);
        Assert.Equal("death-blossom", packDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashMovementAndShortStationaryHoldTenChiJinAndDotonForKaton()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new NinjaGauge(0, 0);
        var healthyPack = BuildHostilePack(3, inCombat: true, hp: 100_000, maxHp: 100_000);

        static ActionStateSnapshot SetupCd(ActionStateSnapshot state, bool tcjOnCd = false)
        {
            if (state.ActionKey.Value == "ten")
                return state with { CurrentCharges = 2, MaximumCharges = 2 };
            if (state.ActionKey.Value is "mug" or "trick-attack" or "kassatsu" || (tcjOnCd && state.ActionKey.Value == "ten-chi-jin"))
                return state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 };
            return state;
        }

        var movingOgcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 1_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            moving: true, isDungeon: true, entities: healthyPack, actionOverride: s => SetupCd(s));
        frozen.Update?.Invoke(movingOgcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:ninja-ogcd"](movingOgcd, resolverCtx), "ten-chi-jin");

        var movingGcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 1_000, combatElapsedMs: 10_000, canSubmitGcd: true, canSubmitOgcd: false,
            moving: true, isDungeon: true, entities: healthyPack, actionOverride: s => SetupCd(s));
        frozen.Update?.Invoke(movingGcd, lifecycleCtx);
        var movingGcdDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](movingGcd, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, movingGcdDecision.Outcome);
        Assert.Equal("chi", movingGcdDecision.Intent.ActionKey.Value);

        var stopStart = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 2_000, combatElapsedMs: 11_000, canSubmitGcd: false, canSubmitOgcd: true,
            moving: false, isDungeon: true, entities: healthyPack, actionOverride: s => SetupCd(s));
        frozen.Update?.Invoke(stopStart, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:ninja-ogcd"](stopStart, resolverCtx), "ten-chi-jin");

        var shortWaitOgcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 3_000, combatElapsedMs: 12_000, canSubmitGcd: false, canSubmitOgcd: true,
            moving: false, isDungeon: true, entities: healthyPack, actionOverride: s => SetupCd(s));
        frozen.Update?.Invoke(shortWaitOgcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:ninja-ogcd"](shortWaitOgcd, resolverCtx), "ten-chi-jin");

        var shortWaitGcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 3_000, combatElapsedMs: 12_000, canSubmitGcd: true, canSubmitOgcd: false,
            moving: false, isDungeon: true, entities: healthyPack, actionOverride: s => SetupCd(s));
        frozen.Update?.Invoke(shortWaitGcd, lifecycleCtx);
        var shortWaitGcdDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](shortWaitGcd, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, shortWaitGcdDecision.Outcome);
        Assert.Equal("chi", shortWaitGcdDecision.Intent.ActionKey.Value);

        var settledOgcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 3_500, combatElapsedMs: 12_500, canSubmitGcd: false, canSubmitOgcd: true,
            moving: false, isDungeon: true, entities: healthyPack, actionOverride: s => SetupCd(s));
        frozen.Update?.Invoke(settledOgcd, lifecycleCtx);
        var settledTcj = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](settledOgcd, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, settledTcj.Outcome);
        Assert.Equal("ten-chi-jin", settledTcj.Intent.ActionKey.Value);

        var settledGcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 3_500, combatElapsedMs: 12_500, canSubmitGcd: true, canSubmitOgcd: false,
            moving: false, isDungeon: true, entities: healthyPack, actionOverride: s => SetupCd(s, tcjOnCd: true));
        frozen.Update?.Invoke(settledGcd, lifecycleCtx);
        var settledDoton = frozen.ResolverHandlers["Gcd:ninja-gcd"](settledGcd, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, settledDoton.Outcome);
        Assert.Equal("ten", settledDoton.Intent.ActionKey.Value);
    }

    [Fact]
    public void OutOfCombatPullSubmitsIdleHideWhenBelowTwoMudraChargesAndStopsWhenDutyComplete()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new NinjaGauge(0, 0);

        static ActionStateSnapshot TenCharges(ActionStateSnapshot state, byte charges) =>
            state.ActionKey.Value == "ten"
                ? state with { CurrentCharges = charges, MaximumCharges = 2 }
                : state;

        var readyFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: [],
            actionOverride: s => TenCharges(s, 1));
        frozen.Update?.Invoke(readyFrame, lifecycleCtx);
        var hideDecision = frozen.ResolverHandlers["Pull:ninja-pull"](readyFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, hideDecision.Outcome);
        Assert.Equal("hide", hideDecision.Intent.ActionKey.Value);
        Assert.True(hideDecision.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        var fullChargesFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: [],
            actionOverride: s => TenCharges(s, 2));
        frozen.Update?.Invoke(fullChargesFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Pull:ninja-pull"](fullChargesFrame, resolverCtx).Outcome);

        var completeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, dutyState: DutyState.Complete, entities: [],
            actionOverride: s => TenCharges(s, 1));
        frozen.Update?.Invoke(completeFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Pull:ninja-pull"](completeFrame, resolverCtx).Outcome);

        var disabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            ["auto-hide"] = SettingValue.FromBool(false)
        });
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Pull:ninja-pull"](readyFrame, disabledCtx).Outcome);
    }


    [Fact]
    public void AutoHideCancelOnlyCancelsOwnAutoHideAfterChargesRefresh()
    {
        const uint hideStatusId = AEAssist4.Jobs.Ninja.NinjaJobFacts.HideStatus;
        var control = new RecordingStatusControl();
        var frozen = LoadFrozenRotation(control);
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new NinjaGauge(0, 0);

        CombatFrame Frame(long nowMs, byte charges, bool hidden, bool inCombat = false, long? prePullOpenMs = null, long? countdownMs = null)
        {
            var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: inCombat, nowMs: nowMs,
                canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: [],
                prePullOpenMs: prePullOpenMs,
                statuses: hidden ? [new StatusSnapshot(1, hideStatusId, 1, 0, 1) { IsPermanent = true }] : [],
                actionOverride: state => state.ActionKey.Value == "ten"
                    ? state with { CurrentCharges = charges, MaximumCharges = 2 }
                    : state);
            return countdownMs is null ? frame : frame with { Encounter = frame.Encounter with { CountdownRemainingMs = countdownMs } };
        }

        // 手动隐遁（未经自动 Pull）不干预。
        frozen.Update?.Invoke(Frame(5_000, 2, hidden: true), lifecycleCtx);
        Assert.Empty(control.Cancelled);

        // 自动隐遁命中后，充能未满不取消，回满取消一次。
        var pullFrame = Frame(6_000, 1, hidden: false);
        frozen.Update?.Invoke(pullFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Pull:ninja-pull"](pullFrame, resolverCtx).Outcome);
        frozen.Update?.Invoke(Frame(6_500, 1, hidden: true), lifecycleCtx);
        Assert.Empty(control.Cancelled);
        frozen.Update?.Invoke(Frame(7_000, 2, hidden: true), lifecycleCtx);
        Assert.Equal([hideStatusId], control.Cancelled);
        // 取消成功已清旗标：之后手动隐遁不误杀。
        frozen.Update?.Invoke(Frame(8_000, 2, hidden: true), lifecycleCtx);
        Assert.Single(control.Cancelled);

        // 倒计时/开怪窗清旗标：之后手动隐遁不误杀。
        var pullFrame2 = Frame(10_000, 1, hidden: false);
        frozen.Update?.Invoke(pullFrame2, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Pull:ninja-pull"](pullFrame2, resolverCtx).Outcome);
        frozen.Update?.Invoke(Frame(10_500, 1, hidden: true, prePullOpenMs: 5_000), lifecycleCtx);
        frozen.Update?.Invoke(Frame(11_000, 2, hidden: true), lifecycleCtx);
        Assert.Single(control.Cancelled);

        // 请求超时未落地清旗标：之后手动隐遁不误杀。
        var pullFrame3 = Frame(20_000, 1, hidden: false);
        frozen.Update?.Invoke(pullFrame3, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Pull:ninja-pull"](pullFrame3, resolverCtx).Outcome);
        frozen.Update?.Invoke(Frame(26_000, 1, hidden: false), lifecycleCtx);
        frozen.Update?.Invoke(Frame(27_000, 2, hidden: true), lifecycleCtx);
        Assert.Single(control.Cancelled);

        // 倒计时清旗标、进战清旗标、隐遁中途消失清旗标：之后手动隐遁均不误杀。
        foreach (var (startMs, clearFrame) in new (long, CombatFrame)[]
        {
            (30_000, Frame(30_500, 1, hidden: true, countdownMs: 5_000)),
            (40_000, Frame(40_500, 1, hidden: true, inCombat: true)),
            (50_000, Frame(51_000, 1, hidden: false)),
        })
        {
            var pull = Frame(startMs, 1, hidden: false);
            frozen.Update?.Invoke(pull, lifecycleCtx);
            Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Pull:ninja-pull"](pull, resolverCtx).Outcome);
            if (startMs == 50_000)
                frozen.Update?.Invoke(Frame(50_500, 1, hidden: true), lifecycleCtx);
            frozen.Update?.Invoke(clearFrame, lifecycleCtx);
            frozen.Update?.Invoke(Frame(startMs + 2_000, 2, hidden: true), lifecycleCtx);
            Assert.Single(control.Cancelled);
        }
    }

    [Fact]
    public void AutoHideCancelRetriesThrottledAndRespectsDisabledSetting()
    {
        const uint hideStatusId = AEAssist4.Jobs.Ninja.NinjaJobFacts.HideStatus;
        var control = new RecordingStatusControl { Result = false };
        var frozen = LoadFrozenRotation(control);
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new NinjaGauge(0, 0);

        CombatFrame Frame(long nowMs, byte charges, bool hidden) =>
            BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false, nowMs: nowMs,
                canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: [],
                statuses: hidden ? [new StatusSnapshot(1, hideStatusId, 1, 0, 1) { IsPermanent = true }] : [],
                actionOverride: state => state.ActionKey.Value == "ten"
                    ? state with { CurrentCharges = charges, MaximumCharges = 2 }
                    : state);

        var pullFrame = Frame(5_000, 1, hidden: false);
        frozen.Update?.Invoke(pullFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Pull:ninja-pull"](pullFrame, resolverCtx).Outcome);

        // 取消失败按 1 秒节流重试。
        frozen.Update?.Invoke(Frame(6_000, 2, hidden: true), lifecycleCtx);
        frozen.Update?.Invoke(Frame(6_500, 2, hidden: true), lifecycleCtx);
        Assert.Single(control.Cancelled);
        frozen.Update?.Invoke(Frame(7_100, 2, hidden: true), lifecycleCtx);
        Assert.Equal(2, control.Cancelled.Count);

        // 关闭 auto-hide 清旗标且不取消。
        var disabledCtx = new LifecycleContext(1, default, new Dictionary<string, SettingValue>
        {
            ["auto-hide"] = SettingValue.FromBool(false)
        });
        frozen.Update?.Invoke(Frame(8_500, 2, hidden: true), disabledCtx);
        frozen.Update?.Invoke(Frame(9_500, 2, hidden: true), lifecycleCtx);
        Assert.Equal(2, control.Cancelled.Count);
    }

    [Fact]
    public void PermanentZeroRemainingHideStatusSuppressesPullHideAndAllowsTrickAttack()
    {
        const uint hideStatusId = AEAssist4.Jobs.Ninja.NinjaJobFacts.HideStatus;
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new NinjaGauge(0, 0);

        static ActionStateSnapshot TenSingleCharge(ActionStateSnapshot state) =>
            state.ActionKey.Value == "ten"
                ? state with { CurrentCharges = 1, MaximumCharges = 2 }
                : state;

        // 脱战且隐遁 RemainingMs == 0 时，Pull 阶段必须识别已隐遁，不再重复释放隐遁。
        var hiddenPullFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: [],
            statuses: [new StatusSnapshot(1, hideStatusId, 1, 0, 1) { IsPermanent = true }],
            actionOverride: TenSingleCharge);
        frozen.Update?.Invoke(hiddenPullFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Pull:ninja-pull"](hiddenPullFrame, resolverCtx).Outcome);

        // 战斗中仅靠 RemainingMs == 0 的隐遁状态（无水遁预备）也应允许直接打出攻其不备/百雷铳。
        static ActionStateSnapshot TrickReadyOnly(ActionStateSnapshot state) =>
            state.ActionKey.Value == "trick-attack"
                ? state with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 };

        var trickFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            nowMs: 1_000, combatElapsedMs: 1_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(1, hideStatusId, 1, 0, 1) { IsPermanent = true }],
            actionOverride: TrickReadyOnly);
        frozen.Update?.Invoke(trickFrame, lifecycleCtx);
        var trickDecision = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](trickFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, trickDecision.Outcome);
        Assert.Equal("trick-attack", trickDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void RangedClusterAtFifteenYalmsUsesKatonGokaAndFrogInsteadOfSingleTarget()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var rangedPack = Enumerable.Range(0, 3).Select(i => new EntitySnapshot(
            (ulong)(7 + i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(15f, 0f, i - 1), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null)).ToArray();

        static ActionStateSnapshot RangedSetup(ActionStateSnapshot state, bool putSpendersBlockersOnCd = false)
        {
            if (state.ActionKey.Value == "ten")
                return state with { CurrentCharges = 2, MaximumCharges = 2 };
            if (state.ActionKey.Value == "trick-attack")
                return state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 };
            if (putSpendersBlockersOnCd && state.ActionKey.Value is "mug" or "kassatsu" or "ten-chi-jin" or "bunshin" or "assassinate")
                return state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 };
            return state;
        }

        var katonFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            entities: rangedPack, actionOverride: s => RangedSetup(s));
        frozen.Update?.Invoke(katonFrame, lifecycleCtx);
        var katonDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](katonFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, katonDecision.Outcome);
        Assert.Equal("chi", katonDecision.Intent.ActionKey.Value);

        var gokaFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            statuses: [new(1, 497, 1, 12_000, 1)], entities: rangedPack, actionOverride: s => RangedSetup(s));
        frozen.Update?.Invoke(gokaFrame, lifecycleCtx);
        var gokaDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](gokaFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gokaDecision.Outcome);
        Assert.Equal("chi", gokaDecision.Intent.ActionKey.Value);

        var deathfrogFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(60, 0), inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, HigiStatusId, 1, 15_000, 1)],
            entities: rangedPack, actionOverride: s => RangedSetup(s, putSpendersBlockersOnCd: true));
        frozen.Update?.Invoke(deathfrogFrame, lifecycleCtx);
        var deathfrogDecision = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](deathfrogFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, deathfrogDecision.Outcome);
        Assert.Equal("deathfrog-medium", deathfrogDecision.Intent.ActionKey.Value);

        var hellfrogFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(60, 0), inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true,
            entities: rangedPack, actionOverride: s => RangedSetup(s, putSpendersBlockersOnCd: true));
        frozen.Update?.Invoke(hellfrogFrame, lifecycleCtx);
        var hellfrogDecision = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](hellfrogFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, hellfrogDecision.Outcome);
        Assert.Equal("hellfrog-medium", hellfrogDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void AoeDisabledStillUsesBunshinAtFiveYalms()
    {
        var frozen = LoadFrozenRotation();
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];
        var target = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(4f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);
        var frame = BuildResolverFrame(
            frozen.ActionCatalog,
            new NinjaGauge(80, 0),
            inCombat: true,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            entities: new[] { target },
            actionOverride: state => state.ActionKey.Value == "bunshin"
                ? state with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : state with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, CooldownRemainingMs = 30_000 });
        frame = frame with { AoeDisabled = true };

        var decision = ogcd(frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("bunshin", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void NativeUnreachableBlocksMeleeAndMudraStartAndDyingDungeonTrashHoldsBurst()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var meleeEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);
        var blockedFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            entities: [meleeEntity],
            actionOverride: s => s.ActionKey.Value == "ten" ? s with { CurrentCharges = 2, MaximumCharges = 2 } : s);
        var blockedWrapped = new ReachabilityFrame(blockedFrame, (_, _) => false);
        frozen.Update?.Invoke(blockedWrapped, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:ninja-gcd"](blockedWrapped, resolverCtx).Outcome);

        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);
        var dyingFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(50, 0), inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false,
            statuses: [new(1, ShadowWalkerStatusId, 1, 15_000, 1)],
            entities: dyingPack);
        frozen.Update?.Invoke(dyingFrame, lifecycleCtx);
        var dyingDecision = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](dyingFrame, resolverCtx);
        if (dyingDecision.Outcome == ResolverOutcome.Execute)
        {
            Assert.DoesNotContain(dyingDecision.Intent.ActionKey.Value,
                new[] { "mug", "ten-chi-jin", "meisui", "bunshin", "kassatsu", "assassinate", "trick-attack" });
        }

        var pullFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: [],
            actionOverride: s => s.ActionKey.Value == "ten" ? s with { CurrentCharges = 1, MaximumCharges = 2 } : s);
        frozen.Update?.Invoke(pullFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.Execute, frozen.ResolverHandlers["Pull:ninja-pull"](pullFrame, resolverCtx).Outcome);
    }

    [Fact]
    public void SettledDyingDungeonPackSkipsDotonAndTcjDotonWhileHoldingBurstAndHighEndDisablesHold()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var defaultCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);

        static ActionStateSnapshot SetupMudraReady(ActionStateSnapshot state)
        {
            if (state.ActionKey.Value == "ten")
                return state with { CurrentCharges = 2, MaximumCharges = 2 };
            if (state.ActionKey.Value is "mug" or "trick-attack" or "kassatsu" or "ten-chi-jin")
                return state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 };
            return state;
        }

        // 先移动再停稳满 1.5s：因怪群处于残血收尾阶段，仍应跳过土遁改结火遁，天地人也应走单体水遁路线。
        var moving = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 1_000, combatElapsedMs: 10_000, moving: true, isDungeon: true, entities: dyingPack,
            actionOverride: SetupMudraReady);
        frozen.Update?.Invoke(moving, lifecycleCtx);

        var stopStart = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 2_000, combatElapsedMs: 11_000, moving: false, isDungeon: true, entities: dyingPack,
            actionOverride: SetupMudraReady);
        frozen.Update?.Invoke(stopStart, lifecycleCtx);

        var settledGcd = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 3_600, combatElapsedMs: 12_600, moving: false, isDungeon: true, entities: dyingPack,
            actionOverride: SetupMudraReady);
        frozen.Update?.Invoke(settledGcd, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](settledGcd, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("chi", gcdDecision.Intent.ActionKey.Value);

        var tcjDyingGcd = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 3_700, combatElapsedMs: 12_700, moving: false, isDungeon: true,
            statuses: new[] { new StatusSnapshot(1, 1186, 1, 6_000, 0) },
            entities: dyingPack);
        frozen.Update?.Invoke(tcjDyingGcd, lifecycleCtx);
        var tcjDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](tcjDyingGcd, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, tcjDecision.Outcome);
        Assert.Equal("tcj-fuma-shuriken", tcjDecision.Intent.ActionKey.Value);

        // 残血怪群开启/关闭留爆发对比：默认保留介毒之术，宿主关闭留爆发（DungeonSaveBurstDisabled = true）后立即释放。
        var dyingBurstOgcd = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 3_800, combatElapsedMs: 12_800, canSubmitGcd: false, canSubmitOgcd: true,
            moving: false, isDungeon: true, entities: dyingPack);
        frozen.Update?.Invoke(dyingBurstOgcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:ninja-ogcd"](dyingBurstOgcd, defaultCtx), "mug");
        var unheldDecision = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](dyingBurstOgcd with { DungeonSaveBurstDisabled = true }, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, unheldDecision.Outcome);
        Assert.Equal("mug", unheldDecision.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(62, "hellfrog-medium")]
    [InlineData(100, "bhavacakra")]
    public void PreMugAndPreDokumoriSpendNinkiToPreventOvercap(byte level, string expectedSpender)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(70, 0), inCombat: true,
            level: level, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new[] { new StatusSnapshot(1, ShadowWalkerStatusId, 1, 15_000, 1) });
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:ninja-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal(expectedSpender, decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ReachabilityGateBlocksUnreachableKassatsuTcjFeintAndAllowsLargeHitboxMelee()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var cmdCtx = new NamedCommandContext(0, default);

        var closeEnemy = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);
        var blockedBase = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, entities: new[] { closeEnemy },
            actionOverride: s => s.ActionKey.Value is "mug" or "trick-attack"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        var blockedReach = new ReachabilityFrame(blockedBase, (key, _) =>
            key.Value is "ninjutsu" or "throwing-dagger" or "feint" ? false : null);
        frozen.Update?.Invoke(blockedReach, lifecycleCtx);

        AssertNotAction(frozen.ResolverHandlers["Ogcd:ninja-ogcd"](blockedReach, resolverCtx), "kassatsu");
        Assert.Equal(NamedCommandOutcome.Rejected, frozen.CommandHandlers["mit.party.feint"](blockedReach, cmdCtx).Outcome);

        var tcjBlockedBase = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, entities: new[] { closeEnemy },
            actionOverride: s => s.ActionKey.Value is "mug" or "trick-attack" or "kassatsu"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                : s);
        var tcjBlockedReach = new ReachabilityFrame(tcjBlockedBase, (key, _) =>
            key.Value == "throwing-dagger" ? false : null);
        frozen.Update?.Invoke(tcjBlockedReach, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:ninja-ogcd"](tcjBlockedReach, resolverCtx), "ten-chi-jin");

        var largeBoss = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(6.5f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null)
        {
            IsBoss = true
        };
        var largeHitboxBase = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            entities: new[] { largeBoss },
            actionOverride: s => s.ActionKey.Value == "ten"
                ? s with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, MaximumCharges = 2, CooldownRemainingMs = 15_000 }
                : s);
        var largeHitboxReach = new ReachabilityFrame(largeHitboxBase, (key, _) =>
            key.Value == "spinning-edge" ? true : null);
        frozen.Update?.Invoke(largeHitboxReach, lifecycleCtx);
        var meleeDecision = frozen.ResolverHandlers["Gcd:ninja-gcd"](largeHitboxReach, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, meleeDecision.Outcome);
        Assert.Equal("spinning-edge", meleeDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DualPresetsIsolateHighEndAndDungeonSettingsWithoutChangingHotkeys()
    {
        var result = InRotation(World(), (_, loaded) =>
        {
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");

            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            var highEndAutoHide = loaded.Ui.ContractSettings["auto-hide"].Bool;

            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            var dungeonAutoHide = loaded.Ui.ContractSettings["auto-hide"].Bool;

            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
            Assert.DoesNotContain(loaded.Ui.Definition.Controls, c => c.Key == "auto-true-north");
            Assert.DoesNotContain(loaded.Ui.Definition.Settings, s => s.Key == "auto-true-north");
            return (highEndAutoHide, dungeonAutoHide, hotkeysPane.ItemKeys.Count);
        });

        Assert.True(result.highEndAutoHide);
        Assert.True(result.dungeonAutoHide);
        Assert.Equal(4, result.Count);
    }

    [Fact]
    public void AutoTrueNorthChecksPlayerSectorAndLateWeaveWindow()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];
        // 风缠 1 层 + 绝风连击：下一发为强甲破点突（侧面身位）。
        var gauge = new NinjaGauge(20, 1);

        CombatFrame BuildSectorFrame(float enemyFacingRadians, long gcdRemainingMs)
        {
            var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
                nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
                entities:
                [
                    new EntitySnapshot(
                        7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, enemyFacingRadians,
                        false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null)
                ],
                actionOverride: s => s.ActionKey.Value switch
                {
                    "ten" or "mug" or "trick-attack" or "kassatsu" or "ten-chi-jin" or "bunshin" or "assassinate" or "meisui"
                        => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000 },
                    "true-north" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 30_000, IsUsable = true, IsOffCooldown = true },
                    _ => s
                });
            return frame with
            {
                Player = frame.Player with { Combo = new ComboSnapshot(GustSlashId, 20_000) },
                ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = gcdRemainingMs }
            };
        }

        // 玩家位于 (0,0,0)，目标位于 (+2,0,0)：0 -> 侧面；-pi/2 -> 正面。
        var flankCorrect = BuildSectorFrame(0f, 700);
        frozen.Update?.Invoke(flankCorrect, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(flankCorrect, resolverCtx).Outcome);

        var frontEarly = BuildSectorFrame(-MathF.PI * 0.5f, 1_500);
        frozen.Update?.Invoke(frontEarly, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(frontEarly, resolverCtx).Outcome);

        var frontLate = BuildSectorFrame(-MathF.PI * 0.5f, 700);
        frozen.Update?.Invoke(frontLate, lifecycleCtx);
        var tn = ogcd(frontLate, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tn.Outcome);
        Assert.Equal("true-north", tn.Intent.ActionKey.Value);

        var hostDisabled = frontLate with { AutoTrueNorthEnabled = false };
        frozen.Update?.Invoke(hostDisabled, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(hostDisabled, resolverCtx).Outcome);
    }

    [Fact]
    public void PredictiveMudraAndTcjUseLocalDispatchAdvanceWithin900msAndClearRabbitImmediately()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        // 1. 起手水遁结印（ten）必须使用 ConfirmPolicy.LocalDispatch。
        var startFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000);
        frozen.Update?.Invoke(startFrame, lifecycleCtx);
        var startDecision = gcd(startFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, startDecision.Outcome);
        Assert.Equal("ten", startDecision.Intent.ActionKey.Value);
        Assert.Equal(ConfirmPolicy.LocalDispatch, startDecision.Intent.ConfirmPolicy);

        // 2. 结印状态 496 尚未回包（150ms 后），仍应根据本地派发预测推进至 chi（LocalDispatch），并封锁 oGCD。
        var tenDispatched = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("ten"), TenId,
            1, null, null, 5_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted);
        var step2Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_150, combatElapsedMs: 5_150, canSubmitGcd: true, canSubmitOgcd: true) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { tenDispatched })
        };
        frozen.Update?.Invoke(step2Frame, lifecycleCtx);
        var step2Decision = gcd(step2Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step2Decision.Outcome);
        Assert.Equal("chi", step2Decision.Intent.ActionKey.Value);
        Assert.Equal(ConfirmPolicy.LocalDispatch, step2Decision.Intent.ConfirmPolicy);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(step2Frame, resolverCtx).Outcome);

        // 3. 真实 496 已更新为 1（天印落地），但 chi 已本地派发（5_150）尚未更新时，应直接推进至 jin（水遁第三印），不会重复按 chi 或提前打风魔。
        var chiDispatched = new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("chi"), ChiId,
            1, null, null, 5_150, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted);
        var step3Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_650, combatElapsedMs: 5_650,
            statuses: new StatusSnapshot[] { new(1, MudraStatusId, 1, 5_500, 1) }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { tenDispatched, chiDispatched })
        };
        frozen.Update?.Invoke(step3Frame, lifecycleCtx);
        var step3Decision = gcd(step3Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step3Decision.Outcome);
        Assert.Equal("jin", step3Decision.Intent.ActionKey.Value);
        Assert.Equal(ConfirmPolicy.LocalDispatch, step3Decision.Intent.ConfirmPolicy);

        // 4. 超过 900ms 回滚窗且 496 仍未落地时，干净回退到真实状态。
        var expiredFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 6_050, combatElapsedMs: 6_050, canSubmitGcd: true, canSubmitOgcd: false) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { tenDispatched })
        };
        frozen.Update?.Invoke(expiredFrame, lifecycleCtx);
        var expiredDecision = gcd(expiredFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, expiredDecision.Outcome);
        Assert.NotEqual("chi", expiredDecision.Intent.ActionKey.Value);

        // 5. P0 兔子死锁修复：496 激活但印位异常（255）或解析为通灵之术·兔子（2272）时，立即释放 ninjutsu 清兔。
        var rabbitByStacksFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 6_500, combatElapsedMs: 6_500,
            statuses: new StatusSnapshot[] { new(1, MudraStatusId, 1, 5_000, 255) });
        frozen.Update?.Invoke(rabbitByStacksFrame, lifecycleCtx);
        var clearStacksDecision = gcd(rabbitByStacksFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, clearStacksDecision.Outcome);
        Assert.Equal("ninjutsu", clearStacksDecision.Intent.ActionKey.Value);

        var rabbitByResolvedFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 6_600, combatElapsedMs: 6_600,
            statuses: new StatusSnapshot[] { new(1, MudraStatusId, 1, 5_000, 1) },
            actionOverride: s => s.ActionKey.Value == "ninjutsu" ? s with { ResolvedId = 2272u } : s);
        frozen.Update?.Invoke(rabbitByResolvedFrame, lifecycleCtx);
        var clearResolvedDecision = gcd(rabbitByResolvedFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, clearResolvedDecision.Outcome);
        Assert.Equal("ninjutsu", clearResolvedDecision.Intent.ActionKey.Value);

        // 6. 天地人步进提交 ConfirmPolicy.LocalDispatch，并在状态层数延迟时按本地派发推进至下一步（雷遁）。
        var tcjStartFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 7_000, combatElapsedMs: 7_000,
            statuses: new StatusSnapshot[] { new(1, 1186u, 1, 6_000, 0) });
        frozen.Update?.Invoke(tcjStartFrame, lifecycleCtx);
        var tcjStep1Decision = gcd(tcjStartFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tcjStep1Decision.Outcome);
        Assert.Equal("tcj-fuma-shuriken", tcjStep1Decision.Intent.ActionKey.Value);
        Assert.Equal(ConfirmPolicy.LocalDispatch, tcjStep1Decision.Intent.ConfirmPolicy);

        var tcjFumaDispatched = new ExecutionHistoryEntry(3, new AttemptId(1, 3), null, new("tcj-fuma-shuriken"), TcjFumaId,
            1, 7, null, 7_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted);
        var tcjStep2Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 7_400, combatElapsedMs: 7_400,
            statuses: new StatusSnapshot[] { new(1, 1186u, 1, 5_600, 0) }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { tcjFumaDispatched })
        };
        frozen.Update?.Invoke(tcjStep2Frame, lifecycleCtx);
        var tcjStep2Decision = gcd(tcjStep2Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tcjStep2Decision.Outcome);
        Assert.Equal("tcj-raiton", tcjStep2Decision.Intent.ActionKey.Value);
        Assert.Equal(ConfirmPolicy.LocalDispatch, tcjStep2Decision.Intent.ConfirmPolicy);
    }

    [Fact]
    public void P12GuardsHoldTenChiJinKassatsuMeisuiAndNinkiDoubleSpend()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        // 1. 天地人刚提交未落地时，封锁普通 GCD 与 oGCD。
        var tcjSubmitted = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("ten-chi-jin"), TenChiJinId,
            1, null, null, 5_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var tcjPendingFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_200, combatElapsedMs: 5_200, canSubmitGcd: true, canSubmitOgcd: true) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { tcjSubmitted })
        };
        frozen.Update?.Invoke(tcjPendingFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(tcjPendingFrame, resolverCtx).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(tcjPendingFrame, resolverCtx).Outcome);

        // 2. 生杀予夺刚提交未落地时，禁止起手普通结印。
        var kassatsuSubmitted = new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("kassatsu"), KassatsuId,
            1, null, null, 5_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var kassatsuPendingFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_200, combatElapsedMs: 5_200) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { kassatsuSubmitted })
        };
        frozen.Update?.Invoke(kassatsuPendingFrame, lifecycleCtx);
        var kassatsuGcd = gcd(kassatsuPendingFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, kassatsuGcd.Outcome);
        Assert.NotEqual("ten", kassatsuGcd.Intent.ActionKey.Value);
        Assert.NotEqual("chi", kassatsuGcd.Intent.ActionKey.Value);

        // 3. 百雷铳刚提交但水遁buff尚未清除时，禁止抢发命水；分身术刚提交未扣忍气时，禁止双花忍气。
        var trickSubmitted = new ExecutionHistoryEntry(3, new AttemptId(1, 3), null, new("trick-attack"), KunaisBaneId,
            1, 7, null, 5_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var bunshinSubmitted = new ExecutionHistoryEntry(4, new AttemptId(1, 4), null, new("bunshin"), BunshinId,
            1, null, null, 5_050, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var ogcdGuardFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(60, 2), inCombat: true,
            nowMs: 5_200, combatElapsedMs: 5_200, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: new StatusSnapshot[] { new(1, ShadowWalkerStatusId, 1, 12_000, 1) },
            actionOverride: s => s.ActionKey.Value switch
            {
                "mug" or "trick-attack" or "kassatsu" or "ten-chi-jin" or "bunshin" or "assassinate"
                    => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 },
                _ => s
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { trickSubmitted, bunshinSubmitted })
        };
        frozen.Update?.Invoke(ogcdGuardFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(ogcdGuardFrame, resolverCtx).Outcome);
    }

    [Fact]
    public void PullWindowOpenWithoutPrePullCountdownEngagesDummy()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];

        // 1. 倒计时仍远超 3.5s 结印窗口（PrePullOpenMs == 4000）时，保持脱战静默。
        var stillCountdownFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: false,
            targetInCombat: false, prePullOpenMs: 4_000, pullWindowOpen: true);
        frozen.Update?.Invoke(stillCountdownFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(stillCountdownFrame, resolverCtx).Outcome);

        // 2. 倒计时进最后 100ms 开窗（PullWindowOpen == true 且 PrePullOpenMs is not > 0）：立即接战。
        var pullWindowFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: false,
            targetInCombat: false, prePullOpenMs: null, pullWindowOpen: true);
        frozen.Update?.Invoke(pullWindowFrame, lifecycleCtx);
        var engageDecision = gcd(pullWindowFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, engageDecision.Outcome);
        Assert.Equal("ten", engageDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void BurstPrioritizesZeshoMeppoAndMeisuiBeforeBunshinInsideTrickWindow()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        ActionStateSnapshot SetupBurstWindow(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "mug" or "ten-chi-jin" or "kassatsu" or "assassinate" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 },
            "trick-attack" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 },
            _ => s
        };

        // 1. 百雷铳窗口内持有秘技预备（HasHigi）且分身也可用时，优先打是生灭法（700p）而非被分身抢走忍气。
        var higiVsBunshinFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(60, 0), inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true,
            statuses:
            [
                new StatusSnapshot(7, KunaisBaneStatusId, 1, 12_000, 1),
                new StatusSnapshot(1, HigiStatusId, 1, 20_000, 1),
                new StatusSnapshot(1, ShadowWalkerStatusId, 1, 15_000, 1)
            ],
            actionOverride: SetupBurstWindow);
        frozen.Update?.Invoke(higiVsBunshinFrame, lifecycleCtx);
        var higiDecision = ogcd(higiVsBunshinFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, higiDecision.Outcome);
        Assert.Equal("zesho-meppo", higiDecision.Intent.ActionKey.Value);

        // 2. 秘技已消耗、持有忍隐且百雷铳冷却 > 14s 时，命水优先于分身之术释放（+50 忍气与命水增伤）。
        var meisuiVsBunshinFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(50, 0), inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true,
            statuses:
            [
                new StatusSnapshot(7, KunaisBaneStatusId, 1, 11_000, 1),
                new StatusSnapshot(1, ShadowWalkerStatusId, 1, 14_000, 1)
            ],
            actionOverride: SetupBurstWindow);
        frozen.Update?.Invoke(meisuiVsBunshinFrame, lifecycleCtx);
        var meisuiDecision = ogcd(meisuiVsBunshinFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, meisuiDecision.Outcome);
        Assert.Equal("meisui", meisuiDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OpenerWeavesPotionAndBunshinBeforeKunaisBane()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];
        var bossEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null)
        {
            IsBoss = true
        };

        // 1. 起手首段能力技槽：介毒之术/百雷铳就绪前先穿插爆发药，避免长动画锁被挤到爆发末段。
        var potionOpenerFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(50, 0), inCombat: true,
            nowMs: 3_000, combatElapsedMs: 3_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [bossEntity],
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 15_000, 1)],
            actionOverride: s => s.ActionKey.Value == "potion"
                ? s with { Availability = Availability.Available, ResolvedId = 44162, IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s);
        frozen.Update?.Invoke(potionOpenerFrame, lifecycleCtx);
        var potionDecision = ogcd(potionOpenerFrame with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, potionDecision.Outcome);
        Assert.Equal("potion", potionDecision.Intent.ActionKey.Value);

        // 2. 起手介毒/药后、百雷铳就绪且忍隐充足时，分身之术先于百雷铳开启。
        var bunshinOpenerFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(50, 0), inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: [bossEntity],
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 15_000, 1)],
            actionOverride: s => s.ActionKey.Value is "potion" or "mug"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 115_000 }
                : s);
        frozen.Update?.Invoke(bunshinOpenerFrame, lifecycleCtx);
        var bunshinDecision = ogcd(bunshinOpenerFrame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, bunshinDecision.Outcome);
        Assert.Equal("bunshin", bunshinDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ReserveSuitonHoldsQueuedLastMudraAndPhantomKamaitachiFallsBackAtRange()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];

        // 1. 结印处于 0→1 层预输入队列窗（CurrentCharges=0, CooldownRemainingMs=160）且百雷铳 18.7s 后就绪时，留给水遁不提前打雷遁。
        var reserveQueuedMudraFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 49_300, combatElapsedMs: 49_300, canSubmitGcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "ten" => s with { CurrentCharges = 0, MaximumCharges = 2, IsUnlocked = true, IsUsable = true, IsOffCooldown = false, CooldownRemainingMs = 160, NextChargeRemainingMs = 160 },
                "trick-attack" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 18_700 },
                "mug" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 70_000 },
                _ => s
            });
        frozen.Update?.Invoke(reserveQueuedMudraFrame, lifecycleCtx);
        var holdDecision = gcd(reserveQueuedMudraFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, holdDecision.Outcome);
        Assert.NotEqual("ten", holdDecision.Intent.ActionKey.Value);

        // 2. 脱离近战范围（10m，超过 3m 但 <= 20m）且持有残影镰鼬预备时，优先打残影镰鼬（700 威力）而非飞刀（200 威力）。
        var rangedTarget = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(10f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);
        var rangedKamaitachiFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 25_000, combatElapsedMs: 25_000, canSubmitGcd: true,
            entities: [rangedTarget],
            statuses: [new StatusSnapshot(1, AEAssist4.Jobs.Ninja.NinjaJobFacts.PhantomKamaitachiReadyStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value is "ten" or "phantom-kamaitachi" or "throwing-dagger" or "spinning-edge"
                ? s.ActionKey.Value == "ten"
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 15_000 }
                    : s
                : s);
        frozen.Update?.Invoke(rangedKamaitachiFrame, lifecycleCtx);
        var rangedDecision = gcd(rangedKamaitachiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, rangedDecision.Outcome);
        Assert.Equal("phantom-kamaitachi", rangedDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MitigationRespectsLocalPendingMudraAndTcjAndThreeTargetTcjUsesKatonSuitonWhenDotonActive()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        // 1. P0 实机安全：本地派发天之印/天地人后（服务端 496/1186 状态尚未回包），自动减伤不得抢插牵制或残影打断结印/天地人。
        var pendingMudraMitFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 10_200, combatElapsedMs: 10_200, canSubmitGcd: false, canSubmitOgcd: true) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("ten"), TenId,
                    1, 1, null, 10_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        var mitReq = new MitigationRequest(7, 1_000, 12_500);
        Assert.Null(frozen.Mitigation?.Invoke(pendingMudraMitFrame, resolverCtx, mitReq));

        var pendingTcjMitFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 10_200, combatElapsedMs: 10_200, canSubmitGcd: false, canSubmitOgcd: true) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("ten-chi-jin"), TenChiJinId,
                    1, 1, null, 10_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        Assert.Null(frozen.Mitigation?.Invoke(pendingTcjMitFrame, resolverCtx, mitReq));

        // 2. 3+ 目标且土遁已生效时，天地人走 风魔手里剑(地) -> 火遁(天地人) -> 水遁(天地人)，不退化为单体雷遁。
        var threeEnemies = BuildHostilePack(3, inCombat: true);
        var tcjStep1Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 20_000, combatElapsedMs: 20_000, canSubmitGcd: true, canSubmitOgcd: false,
            entities: threeEnemies,
            statuses: [new StatusSnapshot(1, 1186, 1, 6_000, 0), new StatusSnapshot(1, 501, 1, 15_000, 1)]);
        frozen.Update?.Invoke(tcjStep1Frame, lifecycleCtx);
        var step1 = gcd(tcjStep1Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step1.Outcome);
        Assert.Equal("tcj-fuma-chi", step1.Intent.ActionKey.Value);

        var tcjStep2Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 21_000, combatElapsedMs: 21_000, canSubmitGcd: true, canSubmitOgcd: false,
            entities: threeEnemies,
            statuses: [new StatusSnapshot(1, 1186, 1, 5_000, 2), new StatusSnapshot(1, 501, 1, 14_000, 1)]);
        frozen.Update?.Invoke(tcjStep2Frame, lifecycleCtx);
        var step2 = gcd(tcjStep2Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step2.Outcome);
        Assert.Equal("tcj-katon", step2.Intent.ActionKey.Value);

        var tcjStep3Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 22_000, combatElapsedMs: 22_000, canSubmitGcd: true, canSubmitOgcd: false,
            entities: threeEnemies,
            statuses: [new StatusSnapshot(1, 1186, 1, 4_000, 6), new StatusSnapshot(1, 501, 1, 13_000, 1)]);
        frozen.Update?.Invoke(tcjStep3Frame, lifecycleCtx);
        var step3 = gcd(tcjStep3Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step3.Outcome);
        Assert.Equal("tcj-suiton", step3.Intent.ActionKey.Value);

        // 3. 介毒落地后百雷铳就绪且未临满充能时，WaitForKunaiHead 阻止开启 2.5s 雷遁锁住百雷铳；
        //    百雷铳窗内忍气 <= 50 且双插余裕充足时，命水优先于秘技是生灭法开启（使是生灭法直接吃到 +150 命水增伤）。
        var waitKunaiFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(10, 2), inCombat: true,
            nowMs: 125_000, combatElapsedMs: 125_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses:
            [
                new StatusSnapshot(7, DokumoriStatusId, 1, 19_000, 1),
                new StatusSnapshot(1, ShadowWalkerStatusId, 1, 15_000, 1)
            ],
            actionOverride: s => s.ActionKey.Value switch
            {
                "ten" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 15_000, IsUnlocked = true, IsUsable = true, IsOffCooldown = true },
                "trick-attack" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "mug" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 118_000 },
                _ => s
            });
        frozen.Update?.Invoke(waitKunaiFrame, lifecycleCtx);
        var waitKunaiDecision = gcd(waitKunaiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, waitKunaiDecision.Outcome);
        Assert.NotEqual("ten", waitKunaiDecision.Intent.ActionKey.Value);

        var meisuiFirstFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(50, 0), inCombat: true,
            nowMs: 135_000, combatElapsedMs: 135_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses:
            [
                new StatusSnapshot(7, KunaisBaneStatusId, 1, 10_000, 1),
                new StatusSnapshot(1, HigiStatusId, 1, 20_000, 1),
                new StatusSnapshot(1, ShadowWalkerStatusId, 1, 15_000, 1)
            ],
            actionOverride: s => s.ActionKey.Value switch
            {
                "mug" or "ten-chi-jin" or "kassatsu" or "assassinate" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 45_000 },
                "trick-attack" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 },
                _ => s
            });
        frozen.Update?.Invoke(meisuiFirstFrame, lifecycleCtx);
        var meisuiDecision = ogcd(meisuiFirstFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, meisuiDecision.Outcome);
        Assert.Equal("meisui", meisuiDecision.Intent.ActionKey.Value);
    }

    private static void AssertNotAction(ResolverResult decision, string unexpectedKey)
    {
        if (decision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(unexpectedKey, decision.Intent.ActionKey.Value);
    }

    private static TimelineSchedule AllowedBurstWindow(long startMs, long endMs) =>
        new(300_000, [], [], [], [new TimelineBurstWindow(startMs, endMs, TimelineBurstMode.Allowed)], [], null);

    private static ActionStateSnapshot ReadyAction(ActionStateSnapshot state) => state with
    {
        Availability = Availability.Available,
        IsUnlocked = true,
        IsUsable = true,
        IsOffCooldown = true,
        CooldownRemainingMs = 0
    };

    private static ActionStateSnapshot OnCooldownAction(ActionStateSnapshot state, long remainingMs) => state with
    {
        IsUsable = false,
        IsOffCooldown = false,
        CooldownRemainingMs = remainingMs
    };

    [Fact]
    public void TenChiJinYieldsToTrickAttackThatWillFitNarrowBurstWindow()
    {
        var frozen = LoadFrozenRotationWithTimeline(AllowedBurstWindow(65_000, 73_000));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        ActionStateSnapshot SetupBurstActions(ActionStateSnapshot s, bool kunaiReady) => s.ActionKey.Value switch
        {
            "trick-attack" => kunaiReady ? ReadyAction(s) : OnCooldownAction(s, 2_100),
            "mug" or "assassinate" or "bunshin" or "kassatsu" or "tenri-jindo" or "true-north"
                or "meisui" or "bloodbath" or "feint" or "shade-shift" or "second-wind" or "arms-length"
                => OnCooldownAction(s, 60_000),
            "ten-chi-jin" => ReadyAction(s),
            _ => s
        };

        // 65–73s 窄窗内百雷铳还差 2.1s 转好：天地人此时开启会占满剩下的 5s，必须先让位。
        var yieldingFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 67_580, combatElapsedMs: 67_580, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 10_000, 1)],
            actionOverride: s => SetupBurstActions(s, kunaiReady: false));
        frozen.Update?.Invoke(yieldingFrame, lifecycleCtx);
        AssertNotAction(ogcd(yieldingFrame, resolverCtx), "ten-chi-jin");

        // 百雷铳转好后立刻优先补上，不被天地人挤掉。
        var kunaiReadyFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 69_700, combatElapsedMs: 69_700, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 8_000, 1)],
            actionOverride: s => SetupBurstActions(s, kunaiReady: true));
        frozen.Update?.Invoke(kunaiReadyFrame, lifecycleCtx);
        var kunaiDecision = ogcd(kunaiReadyFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, kunaiDecision.Outcome);
        Assert.Equal("trick-attack", kunaiDecision.Intent.ActionKey.Value);

        // 百雷铳还早（30s）时天地人照常开启。
        var earlyKunaiFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 67_580, combatElapsedMs: 67_580, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 10_000, 1)],
            actionOverride: s => s.ActionKey.Value == "trick-attack"
                ? OnCooldownAction(s, 30_000)
                : SetupBurstActions(s, kunaiReady: false));
        frozen.Update?.Invoke(earlyKunaiFrame, lifecycleCtx);
        var earlyDecision = ogcd(earlyKunaiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, earlyDecision.Outcome);
        Assert.Equal("ten-chi-jin", earlyDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void TenChiJinStillFiresWhenBurstWindowFitsBothTrickAttackAndTenChiJin()
    {
        var frozen = LoadFrozenRotationWithTimeline(AllowedBurstWindow(125_000, 145_000));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];
        var frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 129_500, combatElapsedMs: 129_500, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 10_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "trick-attack" => OnCooldownAction(s, 2_000),
                "mug" or "assassinate" or "bunshin" or "kassatsu" or "tenri-jindo" or "true-north"
                    or "meisui" or "bloodbath" or "feint" or "shade-shift" or "second-wind" or "arms-length"
                    => OnCooldownAction(s, 60_000),
                "ten-chi-jin" => ReadyAction(s),
                _ => s
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var decision = ogcd(frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("ten-chi-jin", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void SuitonPrepStartsOnlyInsideSixSecondKunaiLead()
    {
        var frozen = LoadFrozenRotationWithTimeline(AllowedBurstWindow(125_000, 140_000));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];

        ActionStateSnapshot SetupGcdActions(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "ten" => ReadyAction(s) with
            {
                CurrentCharges = 1,
                MaximumCharges = 2,
                NextChargeRemainingMs = 15_000
            },
            "trick-attack" => ReadyAction(s),
            _ => ReadyAction(s)
        };

        // 距下一允许爆发窗还有 13s（百雷铳本身已转好）：不再提前 14s 铺水遁导致 20s 忍隐空放。
        var earlyFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 112_000, combatElapsedMs: 112_000, canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: SetupGcdActions);
        frozen.Update?.Invoke(earlyFrame, lifecycleCtx);
        var earlyDecision = gcd(earlyFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, earlyDecision.Outcome);
        Assert.Equal("spinning-edge", earlyDecision.Intent.ActionKey.Value);

        // 进入 6s 预备提前量后才起手水遁。
        var prepFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 119_500, combatElapsedMs: 119_500, canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: SetupGcdActions);
        frozen.Update?.Invoke(prepFrame, lifecycleCtx);
        var prepDecision = gcd(prepFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, prepDecision.Outcome);
        Assert.Equal("ten", prepDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashSkipsSuitonPrepAndTrickAttack()
    {
        var frozen = LoadFrozenRotationWithTimeline(AllowedBurstWindow(125_000, 140_000));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        ActionStateSnapshot SetupTrashGcd(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "ten" => ReadyAction(s) with
            {
                CurrentCharges = 1,
                MaximumCharges = 2,
                NextChargeRemainingMs = 15_000
            },
            "trick-attack" => ReadyAction(s),
            _ => ReadyAction(s)
        };

        // 四本道中即使进入百雷铳 6s 提前量，也不为水遁/进攻其不备预铺结印，直接打群体循环。
        var trashGcdFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 119_500, combatElapsedMs: 119_500, canSubmitGcd: true, canSubmitOgcd: false,
            isDungeon: true, actionOverride: SetupTrashGcd);
        frozen.Update?.Invoke(trashGcdFrame, lifecycleCtx);
        var trashGcdDecision = gcd(trashGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, trashGcdDecision.Outcome);
        Assert.NotEqual("ten", trashGcdDecision.Intent.ActionKey.Value);

        // 百雷铳就绪且带忍隐时，道中也不对群怪打单体攻其不备。
        var trashOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 126_000, combatElapsedMs: 126_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true,
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 10_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "trick-attack" => ReadyAction(s),
                "mug" or "assassinate" or "bunshin" or "kassatsu" or "ten-chi-jin" or "tenri-jindo"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozen.Update?.Invoke(trashOgcdFrame, lifecycleCtx);
        AssertNotAction(ogcd(trashOgcdFrame, resolverCtx), "trick-attack");
    }

    [Fact]
    public void DungeonTrashStillOpensTenChiJinAndSpendsMudraAfterKunaiIsSkipped()
    {
        var frozen = LoadFrozenRotationWithTimeline(AllowedBurstWindow(125_000, 131_000));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        // 先观察 2 秒静止，满足四人本小怪天地人的停稳门槛。
        var settleFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 124_000, combatElapsedMs: 124_000, canSubmitGcd: false, canSubmitOgcd: false, isDungeon: true);
        frozen.Update?.Invoke(settleFrame, lifecycleCtx);

        // 窄窗只剩 5 秒且道中百雷铳被跳过：天地人不再为百雷铳让位。
        var tcjFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 126_000, combatElapsedMs: 126_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "ten-chi-jin" or "trick-attack" => ReadyAction(s),
                "mug" or "assassinate" or "bunshin" or "kassatsu" or "tenri-jindo" or "true-north"
                    or "meisui" or "bloodbath" or "feint" or "shade-shift" or "second-wind" or "arms-length"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozen.Update?.Invoke(tcjFrame, lifecycleCtx);
        var tcjDecision = ogcd(tcjFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tcjDecision.Outcome);
        Assert.Equal("ten-chi-jin", tcjDecision.Intent.ActionKey.Value);

        // 道中带忍隐且百雷铳就绪（但被跳过）时，不保留最后一层结印给百雷铳，正常起手雷遁。
        var mudraFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 126_000, combatElapsedMs: 126_000, canSubmitGcd: true, canSubmitOgcd: false,
            isDungeon: true,
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 10_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "ten" => ReadyAction(s) with
                {
                    CurrentCharges = 1,
                    MaximumCharges = 2,
                    NextChargeRemainingMs = 15_000
                },
                "trick-attack" => ReadyAction(s),
                "mug" or "assassinate" or "bunshin" or "kassatsu" or "ten-chi-jin" or "tenri-jindo"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozen.Update?.Invoke(mudraFrame, lifecycleCtx);
        var mudraDecision = gcd(mudraFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, mudraDecision.Outcome);
        Assert.Equal("ten", mudraDecision.Intent.ActionKey.Value);
    }

    private static FrozenRotation LoadFrozenRotationWithTimeline(TimelineSchedule schedule)
    {
        var assemblyPath = Path.Combine(BuiltPackageDirectory(), "NinjaAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        ((ICombatRoutinePackageHost)package).Start(new ProbeHostAbilities(new StaticTimeline(schedule)));
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private sealed class ProbeHostAbilities(ICombatTimeline timeline, IOwnStatusControl? statusControl = null) : ICombatRoutineHostAbilities
    {
        public ICombatRoutineHostServices Services { get; } = new ProbeServices(timeline, statusControl);
        public IChatCommandHost Commands { get; } = new ProbeCommands();
        public IInterPluginHost Ipc { get; } = new ProbeIpc();
        public IGameChatHost Chat { get; } = new ProbeChat();
        public IGameLogHost Log { get; } = new ProbeLog();

        private sealed class ProbeServices(ICombatTimeline timeline, IOwnStatusControl? statusControl) : ICombatRoutineHostServices
        {
            public T? Get<T>() where T : class =>
                typeof(T) == typeof(ICombatTimeline) ? timeline as T
                : typeof(T) == typeof(IOwnStatusControl) ? statusControl as T
                : null;
            public object? Get(Type serviceType) =>
                serviceType == typeof(ICombatTimeline) ? timeline
                : serviceType == typeof(IOwnStatusControl) ? statusControl
                : null;
        }

        private sealed class ProbeCommands : IChatCommandHost
        {
            public ChatCommandRegistration Register(string command, ChatCommandHandler handler) => new ProbeRegistration(command);
            public void Unregister(string command) { }
        }

        private sealed class ProbeRegistration(string command) : ChatCommandRegistration
        {
            public override string Command => command;
            public override void Dispose() { }
        }

        private sealed class ProbeIpc : IInterPluginHost
        {
            public IpcSubscription Subscribe(string channel, IpcMessageHandler handler) => new ProbeSubscription(channel);
            public void Unsubscribe(IpcSubscription subscription) { }
            public void Send(string channel, string message) { }
        }

        private sealed class ProbeSubscription(string channel) : IpcSubscription
        {
            public override string Channel => channel;
            public override void Dispose() { }
        }

        private sealed class ProbeChat : IGameChatHost
        {
            public void Print(string message) { }
            public void ShowError(string message) { }
            public void ShowToast(string message) { }
        }

        private sealed class ProbeLog : IGameLogHost
        {
            public void Debug(string message) { }
            public void Info(string message) { }
            public void Warning(string message) { }
            public void Error(string message) { }
        }
    }

    private static FrozenRotation LoadFrozenRotation() => LoadFrozenRotation(null);

    private static FrozenRotation LoadFrozenRotation(IOwnStatusControl? statusControl)
    {
        var assemblyPath = Path.Combine(BuiltPackageDirectory(), "NinjaAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        if (statusControl is not null)
            ((ICombatRoutinePackageHost)package).Start(new ProbeHostAbilities(new StaticTimeline(new TimelineSchedule(lengthMs: 0, segments: [], dotBlacklist: [], targets: [], burstWindows: [])), statusControl));
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private sealed class RecordingStatusControl : IOwnStatusControl
    {
        public List<uint> Cancelled { get; } = [];
        public bool Result { get; set; } = true;
        public bool CancelOwnStatus(uint statusId)
        {
            Cancelled.Add(statusId);
            return Result;
        }
    }

    private static EntitySnapshot[] BuildHostilePack(int count, bool inCombat, uint hp = 100_000, uint maxHp = 100_000) =>
        Enumerable.Range(0, count).Select(i => new EntitySnapshot(
            (ulong)(7 + i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(2f, 0f, i - 1), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, hp, maxHp, 0, 0, null, IsDummy: false)).ToArray();

    private static CombatFrame BuildResolverFrame(
        ActionCatalog catalog,
        NinjaGauge gauge,
        bool inCombat,
        long nowMs = 5_000,
        StatusSnapshot[]? statuses = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        bool targetInCombat = true,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        bool moving = false,
        bool? ogcdQueueOpen = null,
        DutyState dutyState = DutyState.InProgress,
        bool isDungeon = false,
        bool inBossBattle = false,
        EntitySnapshot[]? entities = null,
        long? combatElapsedMs = null,
        byte level = 100,
        long? prePullOpenMs = null,
        bool pullWindowOpen = false)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        var resolvedEntities = entities ??
        [
            new EntitySnapshot(
                7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, true, true, false, targetInCombat, 100_000, 100_000, 0, 0, null)
        ];
        var targetId = resolvedEntities.Length > 0 ? resolvedEntities[0].ObjectId : (ulong?)null;
        harness.Player = new PlayerSnapshot(
            1, JobId.Ninja, level, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: targetId);
        harness.CurrentTarget = targetId is { } tid ? new CurrentTargetSnapshot(tid) : default;
        harness.Gauge = new(JobGaugeKind.Ninja, 1, null) { Ninja = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? (combatElapsedMs ?? nowMs) : null, prePullOpenMs, 1, 1,
            dutyState, 1, false, !isDungeon, false, level)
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
            AutoTrueNorthEnabled = true,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_120,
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
                ClosedForCycle: false,
                PrePullOpenMs: prePullOpenMs)
            {
                PullWindowOpen = pullWindowOpen
            }
        };
    }

    private sealed class ReachabilityFrame(CombatFrame inner, Func<ActionCatalogKey, ulong, bool?> reachability) : ICombatFrame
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
        public bool AutoTrueNorthEnabled => inner.AutoTrueNorthEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
        public bool IsProactiveAttack => ((ICombatFrame)inner).IsProactiveAttack;
    }

    /// <summary>离线空热键输入替身。</summary>
    private sealed class StaticTimeline(TimelineSchedule schedule) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => default;
    }

    [Fact]
    public void UnlockedSealGatingDowngradesMudraGoalsAndReleasesNinjutsuWithoutStalling()
    {
        var frozen = LoadFrozenRotation();
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        static ActionStateSnapshot LockChiAndJin(ActionStateSnapshot state) =>
            state.ActionKey.Value is "chi" or "jin"
                ? state with { IsUnlocked = false, IsUsable = false }
                : state.ActionKey.Value == "ten"
                    ? state with { CurrentCharges = 2, MaximumCharges = 2 }
                    : state;

        // 1. Lv50 但未解锁地/人印：倒计时不强起预读水遁。
        var bossEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, false, 100_000, 100_000, 0, 0, null, IsDummy: true);
        var prePullLocked = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: false,
            nowMs: 1_000, level: 50, entities: [bossEntity], prePullOpenMs: 3_000, pullWindowOpen: true,
            actionOverride: LockChiAndJin);
        frozen.Update?.Invoke(prePullLocked, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(prePullLocked, resolverCtx).Outcome);

        // 2. 进战后未解锁地/人印：结天印后在 496=1 时直接释放风魔手里剑，不再干等 6 秒超时。
        var startLocked = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, level: 50, entities: [bossEntity],
            actionOverride: LockChiAndJin);
        frozen.Update?.Invoke(startLocked, lifecycleCtx);
        var startDecision = gcd(startLocked, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, startDecision.Outcome);
        Assert.Equal("ten", startDecision.Intent.ActionKey.Value);

        var releaseFumaFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_600, combatElapsedMs: 5_600, level: 50, entities: [bossEntity],
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 5_400, 1)],
            actionOverride: s => LockChiAndJin(s) is var locked && locked.ActionKey.Value == "ninjutsu"
                ? locked with { ResolvedId = 2265u, IsUsable = true }
                : locked);
        frozen.Update?.Invoke(releaseFumaFrame, lifecycleCtx);
        var releaseFumaDecision = gcd(releaseFumaFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, releaseFumaDecision.Outcome);
        Assert.Equal("ninjutsu", releaseFumaDecision.Intent.ActionKey.Value);

        // 3. 仅有天+地印解锁、人印未解锁：若当前已结天->地（496=9，雷遁成形），即便之前目标为水遁也直接释放雷遁而非卡死。
        var frozenNoJin = LoadFrozenRotation();
        var gcdNoJin = frozenNoJin.ResolverHandlers["Gcd:ninja-gcd"];
        static ActionStateSnapshot LockOnlyJin(ActionStateSnapshot state) =>
            state.ActionKey.Value == "jin"
                ? state with { IsUnlocked = false, IsUsable = false }
                : state.ActionKey.Value == "ten"
                    ? state with { CurrentCharges = 2, MaximumCharges = 2 }
                    : state;

        var startRaitonFrame = BuildResolverFrame(frozenNoJin.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, level: 50, entities: [bossEntity],
            actionOverride: LockOnlyJin);
        frozenNoJin.Update?.Invoke(startRaitonFrame, lifecycleCtx);
        Assert.Equal("ten", gcdNoJin(startRaitonFrame, resolverCtx).Intent.ActionKey.Value);

        var secondSealFrame = BuildResolverFrame(frozenNoJin.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 5_600, combatElapsedMs: 5_600, level: 50, entities: [bossEntity],
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 5_400, 1)],
            actionOverride: LockOnlyJin);
        frozenNoJin.Update?.Invoke(secondSealFrame, lifecycleCtx);
        Assert.Equal("chi", gcdNoJin(secondSealFrame, resolverCtx).Intent.ActionKey.Value);

        var releaseRaitonFrame = BuildResolverFrame(frozenNoJin.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 6_200, combatElapsedMs: 6_200, level: 50, entities: [bossEntity],
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 4_800, 9)],
            actionOverride: s => LockOnlyJin(s) is var locked && locked.ActionKey.Value == "ninjutsu"
                ? locked with { ResolvedId = 2267u, IsUsable = true }
                : locked);
        frozenNoJin.Update?.Invoke(releaseRaitonFrame, lifecycleCtx);
        var releaseRaitonDecision = gcdNoJin(releaseRaitonFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, releaseRaitonDecision.Outcome);
        Assert.Equal("ninjutsu", releaseRaitonDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void UnusableChiWithHostFalseUnlockedDowngradesToFumaAndBreaksMidMudraStall()
    {
        // 复现 #388（樵鸣洞 Lv40 同步、未做 35 级职业任务学习地之印）：
        // 宿主将未习得的地之印误报为 IsUnlocked=true、IsUsable=false，此前每次结天印都会卡死 6 秒直到结印过期。
        var frozen = LoadFrozenRotation();
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        static ActionStateSnapshot HostMisreportsUnlearnedChi(ActionStateSnapshot state) =>
            state.ActionKey.Value switch
            {
                "chi" => state with { IsUnlocked = true, IsUsable = false, CooldownRemainingMs = 0 },
                "jin" => state with { IsUnlocked = false, IsUsable = false },
                "ten" => state with { CurrentCharges = 2, MaximumCharges = 2, IsUnlocked = true, IsUsable = true },
                _ => state
            };

        var bossEntity = new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(8f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, false, 47_000, 47_000, 0, 0, null);

        // 1. 远离近战移动触发结印：天之印可用但地之印不可用时，目标自动降级为风魔手里剑，结天印后在忍术队列窗直接出手。
        var startOutOfMelee = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 13_551, combatElapsedMs: 13_551, level: 40, moving: true, entities: [bossEntity],
            actionOverride: HostMisreportsUnlearnedChi);
        frozen.Update?.Invoke(startOutOfMelee, lifecycleCtx);
        var startDecision = gcd(startOutOfMelee, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, startDecision.Outcome);
        Assert.Equal("ten", startDecision.Intent.ActionKey.Value);

        var releaseFumaFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 14_401, combatElapsedMs: 14_401, level: 40, moving: true, entities: [bossEntity],
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 5_650, 1)],
            actionOverride: s => HostMisreportsUnlearnedChi(s) is var patched && patched.ActionKey.Value == "ninjutsu"
                ? patched with { ResolvedId = 2265u, IsUnlocked = true, IsUsable = true }
                : patched);
        frozen.Update?.Invoke(releaseFumaFrame, lifecycleCtx);
        var releaseFumaDecision = gcd(releaseFumaFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, releaseFumaDecision.Outcome);
        Assert.Equal("ninjutsu", releaseFumaDecision.Intent.ActionKey.Value);

        // 2. 即便已处于结印态且未记录目标（例如玩家手动按天印后宿主仍报地印 IsUnlocked=true/IsUsable=false）：
        //    0.5s 结印 GCD 未完时先等待；一旦 GCD 与动画锁归零而地印仍不可用，立即回退释放风魔手里剑而非干等 6 秒。
        var frozenManualTen = LoadFrozenRotation();
        var gcdManualTen = frozenManualTen.ResolverHandlers["Gcd:ninja-gcd"];

        var midMudraWaitingGcd = BuildResolverFrame(frozenManualTen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 20_350, combatElapsedMs: 20_350, level: 40, entities: [bossEntity],
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 5_850, 1)],
            canSubmitGcd: false,
            actionOverride: s => HostMisreportsUnlearnedChi(s) is var patched && patched.ActionKey.Value == "ninjutsu"
                ? patched with { ResolvedId = 2265u, IsUnlocked = true, IsUsable = true }
                : patched);
        midMudraWaitingGcd = midMudraWaitingGcd with
        {
            ExecutionWindow = midMudraWaitingGcd.ExecutionWindow with
            {
                GcdDurationMs = 500,
                GcdRemainingMs = 250,
                AnimationLockRemainingMs = 150,
                CanSubmitGcd = true
            }
        };
        frozenManualTen.Update?.Invoke(midMudraWaitingGcd, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcdManualTen(midMudraWaitingGcd, resolverCtx).Outcome);

        var midMudraReadyFallback = BuildResolverFrame(frozenManualTen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 20_650, combatElapsedMs: 20_650, level: 40, entities: [bossEntity],
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 5_550, 1)],
            canSubmitGcd: true,
            actionOverride: s => HostMisreportsUnlearnedChi(s) is var patched && patched.ActionKey.Value == "ninjutsu"
                ? patched with { ResolvedId = 2265u, IsUnlocked = true, IsUsable = true }
                : patched);
        frozenManualTen.Update?.Invoke(midMudraReadyFallback, lifecycleCtx);
        var fallbackDecision = gcdManualTen(midMudraReadyFallback, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, fallbackDecision.Outcome);
        Assert.Equal("ninjutsu", fallbackDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ThreePlusTargetsPreparesHutonForKunaisBaneAndAllowsTrashKunaiAtLv92Plus()
    {
        const uint hutonId = 2269u;
        var frozen = LoadFrozenRotationWithTimeline(AllowedBurstWindow(125_000, 140_000));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        EntitySnapshot MakeTrash(ulong id, float x, float z) => new(
            id, 9001, CombatEntityCategory.Hostile, new Vector3(x, 0f, z), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);

        EntitySnapshot[] pack = [MakeTrash(10, 2f, 0f), MakeTrash(11, 2f, 1f), MakeTrash(12, 2f, -1f)];
        ActionStateSnapshot PrepActions(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "ten" => ReadyAction(s) with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 15_000 },
            "chi" or "jin" or "trick-attack" => ReadyAction(s),
            "ninjutsu" => ReadyAction(s) with { ResolvedId = hutonId },
            _ => ReadyAction(s)
        };

        // 1. 92+ 级 3 目标健康小怪群在百雷铳 6s 预备窗内起手结印：Chi(2) -> Jin(14) -> Ten(30) -> Ninjutsu(Huton 2269)。
        var startFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 119_500, combatElapsedMs: 119_500, level: 100, isDungeon: true, entities: pack,
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: PrepActions);
        frozen.Update?.Invoke(startFrame, lifecycleCtx);
        var step1 = gcd(startFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step1.Outcome);
        Assert.Equal("chi", step1.Intent.ActionKey.Value);

        var step2Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 120_000, combatElapsedMs: 120_000, level: 100, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 5_500, 2)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: PrepActions);
        frozen.Update?.Invoke(step2Frame, lifecycleCtx);
        var step2 = gcd(step2Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step2.Outcome);
        Assert.Equal("jin", step2.Intent.ActionKey.Value);

        var step3Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 120_500, combatElapsedMs: 120_500, level: 100, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 5_000, 14)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: PrepActions);
        frozen.Update?.Invoke(step3Frame, lifecycleCtx);
        var step3 = gcd(step3Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step3.Outcome);
        Assert.Equal("ten", step3.Intent.ActionKey.Value);

        var releaseFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 121_000, combatElapsedMs: 121_000, level: 100, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, MudraStatusId, 1, 4_500, 30)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: PrepActions);
        frozen.Update?.Invoke(releaseFrame, lifecycleCtx);
        var release = gcd(releaseFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, release.Outcome);
        Assert.Equal("ninjutsu", release.Intent.ActionKey.Value);

        // 2. 92+ 级 3 目标健康小怪群持忍隐后在 oGCD 窗口正常打出百雷铳 (trick-attack)。
        var kunaiFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 126_000, combatElapsedMs: 126_000, level: 100, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 10_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "trick-attack" => ReadyAction(s),
                "mug" or "assassinate" or "bunshin" or "kassatsu" or "ten-chi-jin" or "tenri-jindo" or "meisui"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozen.Update?.Invoke(kunaiFrame, lifecycleCtx);
        var kunai = ogcd(kunaiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, kunai.Outcome);
        Assert.Equal("trick-attack", kunai.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level87DungeonTrashUsesHutonThenMeisuiWhenDotonActive()
    {
        const uint hutonId = 2269u;
        const uint dotonStatusId = 501u;
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        EntitySnapshot MakeTrash(ulong id, float x, float z) => new(
            id, 9001, CombatEntityCategory.Hostile, new Vector3(x, 0f, z), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);

        EntitySnapshot[] pack = [MakeTrash(10, 2f, 0f), MakeTrash(11, 2f, 1f), MakeTrash(12, 2f, -1f)];
        ActionStateSnapshot TrashActions(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "ten" => ReadyAction(s) with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 },
            "chi" or "jin" or "meisui" or "trick-attack" => ReadyAction(s),
            "ninjutsu" => ReadyAction(s) with { ResolvedId = hutonId },
            _ => OnCooldownAction(s, 60_000)
        };

        // 87 级 4 人本 3 目标健康小怪群：土遁已激活 + 命水就绪 + 忍气 <= 50 -> 起手风遁(Chi -> Jin -> Ten -> Ninjutsu)。
        var startFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, level: 87, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, dotonStatusId, 1, 12_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: TrashActions);
        frozen.Update?.Invoke(startFrame, lifecycleCtx);
        var step1 = gcd(startFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step1.Outcome);
        Assert.Equal("chi", step1.Intent.ActionKey.Value);

        var step2Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 10_500, combatElapsedMs: 10_500, level: 87, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, dotonStatusId, 1, 11_500, 1), new StatusSnapshot(1, MudraStatusId, 1, 5_500, 2)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: TrashActions);
        frozen.Update?.Invoke(step2Frame, lifecycleCtx);
        Assert.Equal("jin", gcd(step2Frame, resolverCtx).Intent.ActionKey.Value);

        var step3Frame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 11_000, combatElapsedMs: 11_000, level: 87, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, dotonStatusId, 1, 11_000, 1), new StatusSnapshot(1, MudraStatusId, 1, 5_000, 14)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: TrashActions);
        frozen.Update?.Invoke(step3Frame, lifecycleCtx);
        Assert.Equal("ten", gcd(step3Frame, resolverCtx).Intent.ActionKey.Value);

        var releaseFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 11_500, combatElapsedMs: 11_500, level: 87, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, dotonStatusId, 1, 10_500, 1), new StatusSnapshot(1, MudraStatusId, 1, 4_500, 30)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: TrashActions);
        frozen.Update?.Invoke(releaseFrame, lifecycleCtx);
        Assert.Equal("ninjutsu", gcd(releaseFrame, resolverCtx).Intent.ActionKey.Value);

        // 挂上忍隐后即使 TrickAttack 冷却为 0，也因 87 级小怪群不使用攻其不备而立即打出命水。
        var meisuiFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 12_500, combatElapsedMs: 12_500, level: 87, isDungeon: true, entities: pack,
            statuses: [new StatusSnapshot(1, dotonStatusId, 1, 9_500, 1), new StatusSnapshot(1, ShadowWalkerStatusId, 1, 19_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "meisui" or "trick-attack" => ReadyAction(s),
                "mug" or "assassinate" or "bunshin" or "kassatsu" or "ten-chi-jin" or "tenri-jindo"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozen.Update?.Invoke(meisuiFrame, lifecycleCtx);
        var meisui = ogcd(meisuiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, meisui.Outcome);
        Assert.Equal("meisui", meisui.Intent.ActionKey.Value);
    }

    [Fact]
    public void OneOrTwoTargetsStillPrepareSuitonInsteadOfHuton()
    {
        var frozen = LoadFrozenRotationWithTimeline(AllowedBurstWindow(125_000, 140_000));
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];

        EntitySnapshot MakeEnemy(ulong id, float x, float z) => new(
            id, 9001, CombatEntityCategory.Hostile, new Vector3(x, 0f, z), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null);

        ActionStateSnapshot PrepActions(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "ten" => ReadyAction(s) with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 15_000 },
            "chi" or "jin" or "trick-attack" => ReadyAction(s),
            _ => ReadyAction(s)
        };

        // 1 目标下百雷铳预备窗走水遁起手（天之印）。
        var oneTargetFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 119_500, combatElapsedMs: 119_500, level: 100, isDungeon: false,
            entities: [MakeEnemy(10, 2f, 0f)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: PrepActions);
        frozen.Update?.Invoke(oneTargetFrame, lifecycleCtx);
        Assert.Equal("ten", gcd(oneTargetFrame, resolverCtx).Intent.ActionKey.Value);

        // 2 目标下百雷铳预备窗同样走水遁起手（天之印），而非风遁（地之印）。
        var twoTargetFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 119_500, combatElapsedMs: 119_500, level: 100, isDungeon: false,
            entities: [MakeEnemy(10, 2f, 0f), MakeEnemy(11, 2f, 1f)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: PrepActions);
        frozen.Update?.Invoke(twoTargetFrame, lifecycleCtx);
        Assert.Equal("ten", gcd(twoTargetFrame, resolverCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void Issue484_OwnBurstContinuesDreamWithinADreamAndTenChiJinAfterNarrowTimelineWindowCloses()
    {
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 场景 A：P1 窄小爆发窗 65s-73s 刚关闭 200ms，目标仍有 12s 百雷铳，生杀已交，梦幻三段就绪必须继续打出。
        var frozenMinor = LoadFrozenRotationWithTimeline(AllowedBurstWindow(65_000, 73_000));
        var ogcdMinor = frozenMinor.ResolverHandlers["Ogcd:ninja-ogcd"];
        var dwadFrame = BuildResolverFrame(frozenMinor.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 73_200, combatElapsedMs: 73_200, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(7, KunaisBaneStatusId, 1, 12_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "assassinate" => ReadyAction(s),
                "mug" or "trick-attack" or "bunshin" or "kassatsu" or "ten-chi-jin" or "tenri-jindo"
                    or "true-north" or "meisui" or "bloodbath" or "feint" or "shade-shift" or "second-wind" or "arms-length"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozenMinor.Update?.Invoke(dwadFrame, lifecycleCtx);
        var dwadDecision = ogcdMinor(dwadFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dwadDecision.Outcome);
        Assert.Equal("assassinate", dwadDecision.Intent.ActionKey.Value);

        // 场景 B：P3 窄窗 0-8.125s 刚关闭 675ms，目标仍有百雷铳/介毒，天地人就绪且站定安全必须继续打出。
        var frozenMajor = LoadFrozenRotationWithTimeline(AllowedBurstWindow(0, 8_125));
        var ogcdMajor = frozenMajor.ResolverHandlers["Ogcd:ninja-ogcd"];
        var tcjFrame = BuildResolverFrame(frozenMajor.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 8_800, combatElapsedMs: 8_800, canSubmitGcd: false, canSubmitOgcd: true,
            statuses:
            [
                new StatusSnapshot(7, KunaisBaneStatusId, 1, 11_000, 1),
                new StatusSnapshot(7, DokumoriStatusId, 1, 14_000, 1)
            ],
            actionOverride: s => s.ActionKey.Value switch
            {
                "ten-chi-jin" => ReadyAction(s),
                "mug" or "trick-attack" or "assassinate" or "bunshin" or "kassatsu" or "tenri-jindo"
                    or "true-north" or "meisui" or "bloodbath" or "feint" or "shade-shift" or "second-wind" or "arms-length"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozenMajor.Update?.Invoke(tcjFrame, lifecycleCtx);
        var tcjDecision = ogcdMajor(tcjFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tcjDecision.Outcome);
        Assert.Equal("ten-chi-jin", tcjDecision.Intent.ActionKey.Value);

        // 反向硬禁守卫：BurstDisabled = true 时即使目标身上有百雷铳，也不得释放梦幻三段或天地人。
        var disabledDwad = dwadFrame with { BurstDisabled = true };
        frozenMinor.Update?.Invoke(disabledDwad, lifecycleCtx);
        AssertNotAction(ogcdMinor(disabledDwad, resolverCtx), "assassinate");

        var disabledTcj = tcjFrame with { BurstDisabled = true };
        frozenMajor.Update?.Invoke(disabledTcj, lifecycleCtx);
        AssertNotAction(ogcdMajor(disabledTcj, resolverCtx), "ten-chi-jin");
    }

    [Fact]
    public void Issue484_TimelineBurstHoldLimitReleasesStalled60sBurstWhenNextWindowExceeds20s()
    {
        var schedule = new TimelineSchedule(
            300_000,
            [],
            [],
            [],
            [
                new TimelineBurstWindow(53_125, 61_125, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(113_125, 128_125, TimelineBurstMode.Allowed)
            ],
            [],
            null);
        var frozen = LoadFrozenRotationWithTimeline(schedule);
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:ninja-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:ninja-ogcd"];

        ActionStateSnapshot PrepGcdActions(ActionStateSnapshot s) => s.ActionKey.Value switch
        {
            "ten" => ReadyAction(s) with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 15_000 },
            "trick-attack" => ReadyAction(s),
            _ => ReadyAction(s)
        };

        // 1. 刚过前窗（64.6s），距后窗 48.525s > 20s：解除时间轴暂缓，允许铺水遁、打百雷铳与生杀。
        var stalledSuitonFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 64_600, combatElapsedMs: 64_600, canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: PrepGcdActions);
        frozen.Update?.Invoke(stalledSuitonFrame, lifecycleCtx);
        var suitonDecision = gcd(stalledSuitonFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, suitonDecision.Outcome);
        Assert.Equal("ten", suitonDecision.Intent.ActionKey.Value);

        var stalledKunaiFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 64_600, combatElapsedMs: 64_600, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(1, ShadowWalkerStatusId, 1, 12_000, 1)],
            actionOverride: s => s.ActionKey.Value switch
            {
                "trick-attack" => ReadyAction(s),
                "mug" or "assassinate" or "bunshin" or "kassatsu" or "ten-chi-jin" or "tenri-jindo"
                    or "true-north" or "meisui" or "bloodbath" or "feint" or "shade-shift" or "second-wind" or "arms-length"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozen.Update?.Invoke(stalledKunaiFrame, lifecycleCtx);
        var kunaiDecision = ogcd(stalledKunaiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, kunaiDecision.Outcome);
        Assert.Equal("trick-attack", kunaiDecision.Intent.ActionKey.Value);

        var stalledKassatsuFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(20, 0), inCombat: true,
            nowMs: 64_600, combatElapsedMs: 64_600, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "kassatsu" => ReadyAction(s),
                "trick-attack" => OnCooldownAction(s, 45_000),
                "mug" or "assassinate" or "bunshin" or "ten-chi-jin" or "tenri-jindo"
                    or "true-north" or "meisui" or "bloodbath" or "feint" or "shade-shift" or "second-wind" or "arms-length"
                    => OnCooldownAction(s, 60_000),
                _ => s
            });
        frozen.Update?.Invoke(stalledKassatsuFrame, lifecycleCtx);
        var kassatsuDecision = ogcd(stalledKassatsuFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, kassatsuDecision.Outcome);
        Assert.Equal("kassatsu", kassatsuDecision.Intent.ActionKey.Value);

        // 2. 距后窗 13.125s <= 20s 且无自身爆发：仍遵守时间轴暂缓。
        var holdSuitonFrame = BuildResolverFrame(frozen.ActionCatalog, new NinjaGauge(0, 0), inCombat: true,
            nowMs: 100_000, combatElapsedMs: 100_000, canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: PrepGcdActions);
        frozen.Update?.Invoke(holdSuitonFrame, lifecycleCtx);
        AssertNotAction(gcd(holdSuitonFrame, resolverCtx), "ten");

        var holdKunaiFrame = stalledKunaiFrame with { Header = stalledKunaiFrame.Header with { SampledAtMs = 100_000 }, Encounter = stalledKunaiFrame.Encounter with { CombatElapsedMs = 100_000 } };
        frozen.Update?.Invoke(holdKunaiFrame, lifecycleCtx);
        AssertNotAction(ogcd(holdKunaiFrame, resolverCtx), "trick-attack");

        var holdKassatsuFrame = stalledKassatsuFrame with { Header = stalledKassatsuFrame.Header with { SampledAtMs = 100_000 }, Encounter = stalledKassatsuFrame.Encounter with { CombatElapsedMs = 100_000 } };
        frozen.Update?.Invoke(holdKassatsuFrame, lifecycleCtx);
        AssertNotAction(ogcd(holdKassatsuFrame, resolverCtx), "kassatsu");

        // 3. 反向硬禁守卫：BurstDisabled = true 时即使距下一窗 > 20s 也不得放行百雷铳与生杀。
        var hardDisabledKunai = stalledKunaiFrame with { BurstDisabled = true };
        frozen.Update?.Invoke(hardDisabledKunai, lifecycleCtx);
        AssertNotAction(ogcd(hardDisabledKunai, resolverCtx), "trick-attack");

        var hardDisabledKassatsu = stalledKassatsuFrame with { BurstDisabled = true };
        frozen.Update?.Invoke(hardDisabledKassatsu, lifecycleCtx);
        AssertNotAction(ogcd(hardDisabledKassatsu, resolverCtx), "kassatsu");
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, Control: false, Shift: false, Alt: false);
    }
}
