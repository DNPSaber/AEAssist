using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Simulation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证绘灵策略在时间轴窗口、临期预备抢救、双目标顺劈与低等级同步下的决策契约。</summary>
public sealed partial class PictomancerCombatRunTests
{
    [Fact]
    public void TimelineFightEndSkipsLateMotifsAndDumpsInstantHits()
    {
        var timeline = new TimelineSchedule(4_500, [], [], [], []);
        var attempts = Run(100, enemyCount: 1, duration: 4_500, timeline: timeline, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(0, 2, PictomancerCanvasFlags.Pom, PictomancerCreatureFlags.MadeenPortrait)
            });
            world.SetStatuses([new(world.Player.ObjectId, Monochrome, world.Player.ObjectId, int.MaxValue, 1)]);
        });

        var ids = attempts.Select(x => x.ActualId).ToArray();
        Assert.Contains(34663u, ids);
        Assert.Contains(34677u, ids);
        Assert.Contains(34670u, ids);
        Assert.DoesNotContain(34669u, ids);
        Assert.DoesNotContain(34668u, ids);
        Assert.DoesNotContain(34665u, ids);
    }

    [Fact]
    public void TimelineBurstWindowsHoldStarryMuseUntilAllowedWindow()
    {
        var timeline = new TimelineSchedule(
            40_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(12_000, 35_000, TimelineBurstMode.Allowed)]);
        var attempts = Run(100, enemyCount: 1, duration: 20_000, timeline: timeline, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(0, 0,
                    PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                    PictomancerCreatureFlags.None)
            });
        });

        var starry = Assert.Single(attempts, x => x.ActualId == 34675);
        Assert.InRange(starry.SubmittedAtMs, 12_000, 16_000);
    }

    [Fact]
    public void TimelineDowntimeHoldsStarryMuseUntilAfterBossReturns()
    {
        var timeline = new TimelineSchedule(
            40_000,
            [new TimelineSegment(8_000, 18_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            []);
        var attempts = Run(100, enemyCount: 1, duration: 25_000, timeline: timeline, prepare: world =>
        {
            world.SetSchedule(new FightSchedule(timeline));
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(0, 0,
                    PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                    PictomancerCreatureFlags.None)
            });
        });

        var starry = Assert.Single(attempts, x => x.ActualId == 34675);
        Assert.InRange(starry.SubmittedAtMs, 18_000, 23_000);
    }

    [Theory]
    [InlineData(PrismReady, 34681u)]
    [InlineData(RainbowReady, 34688u)]
    public void UrgentProcRescuePrioritizesExpiringProcBeforeSubtractiveFiller(uint readyStatus, uint expectedGcdId)
    {
        var attempts = Run(100, enemyCount: 1, duration: 2_500, prepare: world =>
        {
            world.SetStatuses([
                new(world.Player.ObjectId, Subtractive, world.Player.ObjectId, int.MaxValue, 3),
                new(world.Player.ObjectId, readyStatus, world.Player.ObjectId, 3_000, 1)
            ]);
        });

        var firstGcd = attempts.First(x => x.ActionKind == ActionKind.Gcd);
        Assert.Equal(expectedGcdId, firstGcd.ActualId);
    }

    [Theory]
    [InlineData(1_200, 34680u)]
    [InlineData(15_000, 34650u)]
    public void StarryKeepsAcceleratedSpellsFirstUnlessTheFinalHammerWouldExpire(int hammerMs, uint expected)
    {
        var attempts = Run(100, enemyCount: 1, duration: 2_400, prepare: world =>
        {
            var self = world.Player.ObjectId;
            world.SetStatuses([
                new(self, Starry, self, 18_000, 1),
                new(self, Inspiration, self, 18_000, 1),
                new(self, Hyperphantasia, self, 18_000, 5),
                new(self, Hammer, self, hammerMs, 1)
            ]);
        });

        Assert.Equal(expected, attempts.First(x => x.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Theory]
    [InlineData(false, 34662u)]
    [InlineData(true, 34650u)]
    public void TwoTargetCleaveUsesHolyWhenPaintIsAbundantAndRespectsAoeSwitch(bool disableAoe, uint expectedFirstGcd)
    {
        var attempts = Run(100, enemyCount: 2, duration: 2_500, disableAoe: disableAoe, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(0, 2,
                    PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                    PictomancerCreatureFlags.None)
            });
        });

        var firstGcd = attempts.First(x => x.ActionKind == ActionKind.Gcd);
        Assert.Equal(expectedFirstGcd, firstGcd.ActualId);
        if (disableAoe)
            Assert.DoesNotContain(attempts, x => x.ActualId is >= 34656 and <= 34661);
    }

    [Fact]
    public void DungeonTrashStarryMuseRequiresStationaryFor1500msAndIsHeldWhileMoving()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var healthyPack = BuildHostilePack(3, inCombat: true, hp: 100_000, maxHp: 100_000);
        var gauge = new PictomancerGauge(0, 0,
            PictomancerCanvasFlags.Wing | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
            PictomancerCreatureFlags.None);

        var movingFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 1_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, moving: true,
            isDungeon: true, inBossBattle: false, entities: healthyPack);
        frozen.Update?.Invoke(movingFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](movingFrame, resolverCtx), "starry-muse");

        var stopStartFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 2_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, moving: false,
            isDungeon: true, inBossBattle: false, entities: healthyPack);
        frozen.Update?.Invoke(stopStartFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](stopStartFrame, resolverCtx), "starry-muse");

        var shortStationaryFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 3_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, moving: false,
            isDungeon: true, inBossBattle: false, entities: healthyPack);
        frozen.Update?.Invoke(shortStationaryFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](shortStationaryFrame, resolverCtx), "starry-muse");

        var settledFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 3_500,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, moving: false,
            isDungeon: true, inBossBattle: false, entities: healthyPack);
        frozen.Update?.Invoke(settledFrame, lifecycleCtx);
        var settledDecision = frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](settledFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, settledDecision.Outcome);
        Assert.Equal("starry-muse", settledDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void IdleMovementTriggersHammerMuseAndSwiftcastViaAlwaysLane()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var weaponGauge = new PictomancerGauge(0, 0, PictomancerCanvasFlags.Weapon, PictomancerCreatureFlags.None);
        var hammerFrame = BuildResolverFrame(frozen.ActionCatalog, weaponGauge, inCombat: true, moving: true,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: s => s.ActionKey.Value == "starry-muse"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 60_000 }
                : s);
        frozen.Update?.Invoke(hammerFrame, lifecycleCtx);
        var hammerDecision = frozen.ResolverHandlers["Always:pictomancer-idle-ogcd"](hammerFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, hammerDecision.Outcome);
        Assert.Equal("striking-muse", hammerDecision.Intent.ActionKey.Value);
        Assert.True(hammerDecision.Intent.AllowIdleOgcd);

        var emptyGauge = new PictomancerGauge(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None);
        var swiftFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true, moving: true,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: s => s.ActionKey.Value == "starry-muse"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 60_000 }
                : s);
        frozen.Update?.Invoke(swiftFrame, lifecycleCtx);
        var swiftDecision = frozen.ResolverHandlers["Always:pictomancer-idle-ogcd"](swiftFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, swiftDecision.Outcome);
        Assert.Equal("swiftcast", swiftDecision.Intent.ActionKey.Value);
        Assert.True(swiftDecision.Intent.AllowIdleOgcd);
    }

    [Fact]
    public void DungeonTrashDyingPackHoldsStarryMusesAndInCombatMotifsWhileBossBurstsNormally()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);
        var burstGauge = new PictomancerGauge(0, 0,
            PictomancerCanvasFlags.Wing | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
            PictomancerCreatureFlags.MadeenPortrait);

        var settleFrame = BuildResolverFrame(frozen.ActionCatalog, burstGauge, inCombat: true, nowMs: 1_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack);
        frozen.Update?.Invoke(settleFrame, lifecycleCtx);

        var dyingOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, burstGauge, inCombat: true, nowMs: 3_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack);
        frozen.Update?.Invoke(dyingOgcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](dyingOgcdFrame, resolverCtx);
        AssertNotAction(ogcdDecision, "starry-muse");
        AssertNotAction(ogcdDecision, "retribution-of-the-madeen");
        AssertNotAction(ogcdDecision, "winged-muse");
        AssertNotAction(ogcdDecision, "striking-muse");

        var emptyGauge = new PictomancerGauge(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None);
        var dyingGcdFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true, nowMs: 3_000,
            canSubmitGcd: true, canSubmitOgcd: false,
            isDungeon: true, inBossBattle: false, entities: dyingPack);
        frozen.Update?.Invoke(dyingGcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:pictomancer-gcd"](dyingGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("fire-ii-in-red", gcdDecision.Intent.ActionKey.Value);

        var bossTarget = new EntitySnapshot[]
        {
            new(Dummy, 1, CombatEntityCategory.Hostile, new System.Numerics.Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 200_000, 1_000_000, 0, 0, null, IsDummy: false)
            { IsBoss = true }
        };
        var bossFrame = BuildResolverFrame(frozen.ActionCatalog, burstGauge, inCombat: true, nowMs: 3_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true,
            isDungeon: true, inBossBattle: true, entities: bossTarget);
        frozen.Update?.Invoke(bossFrame, lifecycleCtx);
        var bossDecision = frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](bossFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, bossDecision.Outcome);
        Assert.Equal("starry-muse", bossDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashMotionSettledGuardAppliesEvenWithSaveBurstDisabledWhileBossIsExempt()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var disabledBurstCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            ["dungeon-save-burst"] = SettingValue.FromBool(false)
        });
        var healthyPack = BuildHostilePack(3, inCombat: true, hp: 100_000, maxHp: 100_000);
        var gauge = new PictomancerGauge(0, 0,
            PictomancerCanvasFlags.Wing | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
            PictomancerCreatureFlags.None);

        var movingFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 1_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, moving: true,
            isDungeon: true, inBossBattle: false, entities: healthyPack);
        frozen.Update?.Invoke(movingFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](movingFrame, disabledBurstCtx), "starry-muse");

        var stopStartFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 2_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, moving: false,
            isDungeon: true, inBossBattle: false, entities: healthyPack);
        frozen.Update?.Invoke(stopStartFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](stopStartFrame, disabledBurstCtx), "starry-muse");

        var settledFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 3_500,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, moving: false,
            isDungeon: true, inBossBattle: false, entities: healthyPack);
        frozen.Update?.Invoke(settledFrame, lifecycleCtx);
        var settledDecision = frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](settledFrame, disabledBurstCtx);
        Assert.Equal(ResolverOutcome.Execute, settledDecision.Outcome);
        Assert.Equal("starry-muse", settledDecision.Intent.ActionKey.Value);

        // Boss 战不受小怪停稳计时限制，刚停步当帧即可释放星空。
        frozen.Update?.Invoke(movingFrame, lifecycleCtx);
        var bossTarget = new[]
        {
            new EntitySnapshot(Dummy, 1, CombatEntityCategory.Hostile, new System.Numerics.Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 1_000_000, 1_000_000, 0, 0, null, IsDummy: false)
            { IsBoss = true }
        };
        var bossFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 2_000,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, moving: false,
            isDungeon: true, inBossBattle: true, entities: bossTarget);
        frozen.Update?.Invoke(bossFrame, lifecycleCtx);
        var bossDecision = frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](bossFrame, disabledBurstCtx);
        Assert.Equal(ResolverOutcome.Execute, bossDecision.Outcome);
        Assert.Equal("starry-muse", bossDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DualPresetsSwitchSettingsAndAffectDungeonTrashBurstBehavior()
    {
        Run(100, enemyCount: 1, duration: 0, inspectRotation: (rotation, epoch) =>
        {
            var loaded = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");

            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);
            var burstGauge = new PictomancerGauge(0, 0,
                PictomancerCanvasFlags.Wing | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                PictomancerCreatureFlags.MadeenPortrait);

            var settleFrame = BuildResolverFrame(rotation.ActionCatalog, burstGauge, inCombat: true, nowMs: 1_000,
                canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true,
                isDungeon: true, inBossBattle: false, entities: dyingPack);
            rotation.OnUpdate(settleFrame, epoch);

            var dyingOgcdFrame = BuildResolverFrame(rotation.ActionCatalog, burstGauge, inCombat: true, nowMs: 3_000,
                canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true,
                isDungeon: true, inBossBattle: false, entities: dyingPack);
            rotation.OnUpdate(dyingOgcdFrame, epoch);

            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["countdown-pull"].Bool);
            Assert.True(loaded.Ui.ContractSettings["auto-paint"].Bool);
            Assert.False(loaded.Ui.ContractSettings["dungeon-save-burst"].Bool);
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var highEndDecision = rotation.Resolve(dyingOgcdFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, highEndDecision.Outcome);
            Assert.Equal("starry-muse", highEndDecision.Intent.ActionKey.Value);

            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["countdown-pull"].Bool);
            Assert.True(loaded.Ui.ContractSettings["auto-paint"].Bool);
            Assert.True(loaded.Ui.ContractSettings["dungeon-save-burst"].Bool);
            Assert.False(loaded.Ui.ContractSettings["potion"].Bool);
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var dungeonDecision = rotation.Resolve(dyingOgcdFrame, ogcdKey, epoch);
            AssertNotAction(dungeonDecision, "starry-muse");
        });
    }

    [Fact]
    public void PotionToggleUsesIntelligencePotionDuringStarryBurstAndDefaultsOff()
    {
        var defaultAttempts = Run(100, enemyCount: 1, duration: 25_000, countdownMs: 12_000);
        Assert.DoesNotContain(defaultAttempts, a => a.ActionKind == ActionKind.Potion);

        var potionUsedInWorld = false;
        var potionAttempts = Run(100, enemyCount: 1, duration: 32_000, countdownMs: 12_000,
            configure: ui => Assert.True(ui.SetControl("potion", SettingValue.FromBool(true))),
            inspect: world => potionUsedInWorld = world.UseLog.Any(u => u.ActionId == SimulatedPotions.Intelligence.ActionId));

        Assert.Contains(potionAttempts, a => a.ActionKind == ActionKind.Potion && a.ActualId == SimulatedPotions.Intelligence.ActionId);
        Assert.Contains(potionAttempts, a => a.ActualId == 34675);
        Assert.True(potionUsedInWorld);
    }

    [Fact]
    public void StarryPaletteHammerAndCreatureMusePendingGuardsHoldUntilStatusesLand()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var burstGauge = new PictomancerGauge(75, 0,
            PictomancerCanvasFlags.Wing | PictomancerCanvasFlags.Weapon,
            PictomancerCreatureFlags.MadeenPortrait);

        // 1. Starry Muse recently submitted without Starry status yet -> holds Palette, Portrait, CreatureMuse, and non-burst GCDs.
        var starryHistory = new ExecutionHistoryEntry(
            1, new(1, 1), null, new("starry-muse"), 34675u, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var starryPendingOgcd = BuildResolverFrame(frozen.ActionCatalog, burstGauge, inCombat: true, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "starry-muse"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 119_500 }
                : s) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { starryHistory })
        };
        frozen.Update?.Invoke(starryPendingOgcd, lifecycleCtx);
        var ogcdUnderStarryPending = frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](starryPendingOgcd, resolverCtx);
        AssertNotAction(ogcdUnderStarryPending, "subtractive-palette");
        AssertNotAction(ogcdUnderStarryPending, "retribution-of-the-madeen");
        AssertNotAction(ogcdUnderStarryPending, "winged-muse");

        var starryPendingGcd = BuildResolverFrame(frozen.ActionCatalog, burstGauge, inCombat: true, nowMs: 5_000,
            canSubmitGcd: true, canSubmitOgcd: false) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { starryHistory })
        };
        frozen.Update?.Invoke(starryPendingGcd, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:pictomancer-gcd"](starryPendingGcd, resolverCtx).Outcome);

        // 2. Subtractive Palette recently submitted -> holds un-inverted base RGB filler and duplicate Palette.
        var paletteHistory = new ExecutionHistoryEntry(
            2, new(1, 2), null, new("subtractive-palette"), 34683u, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var emptyGauge = new PictomancerGauge(75, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None);
        var palettePendingGcd = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true, nowMs: 5_000,
            canSubmitGcd: true, canSubmitOgcd: false) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { paletteHistory })
        };
        frozen.Update?.Invoke(palettePendingGcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:pictomancer-gcd"](palettePendingGcd, resolverCtx), "fire-in-red");

        // 3. Hammer Muse recently submitted while moving -> blocks Swiftcast.
        var hammerHistory = new ExecutionHistoryEntry(
            3, new(1, 3), null, new("striking-muse"), 34674u, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var hammerPendingOgcd = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: true, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true, moving: true,
            actionOverride: s => s.ActionKey.Value == "starry-muse"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 60_000 }
                : s) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { hammerHistory })
        };
        frozen.Update?.Invoke(hammerPendingOgcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](hammerPendingOgcd, resolverCtx), "swiftcast");

        // 4. Multi-charge Creature Muse recently submitted -> blocks duplicate Creature Muse before CanvasFlags updates.
        var museHistory = new ExecutionHistoryEntry(
            4, new(1, 4), null, new("winged-muse"), 34671u, 1, Dummy, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var wingGauge = new PictomancerGauge(0, 0, PictomancerCanvasFlags.Wing, PictomancerCreatureFlags.None);
        var musePendingOgcd = BuildResolverFrame(frozen.ActionCatalog, wingGauge, inCombat: true, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "winged-muse" => s with { CurrentCharges = 2, MaximumCharges = 2 },
                "starry-muse" => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 60_000 },
                _ => s
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { museHistory })
        };
        frozen.Update?.Invoke(musePendingOgcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](musePendingOgcd, resolverCtx), "winged-muse");
    }

    [Fact]
    public void FinalGcdBeforeFightEndUsesSwiftcastIntoInstantRainbowDrip()
    {
        var timeline = new TimelineSchedule(4_600, [], [], [], []);
        var attempts = Run(100, enemyCount: 1, duration: 4_600, timeline: timeline, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(0, 1, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None)
            });
        });

        Assert.Contains(attempts, a => a.ActualId == PictomancerActions.Swiftcast.CanonicalId);
        Assert.Contains(attempts, a => a.ActualId == PictomancerActions.Rainbow.CanonicalId);
    }

    [Fact]
    public void PreDowntimeSkipsMotifsWhenLongDowntimeFitsAllMissingCanvases()
    {
        var timeline = new TimelineSchedule(
            35_000,
            [new TimelineSegment(6_000, 22_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            []);
        var attempts = Run(100, enemyCount: 1, duration: 6_000, timeline: timeline, prepare: world =>
        {
            world.SetSchedule(new FightSchedule(timeline));
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(0, 0, PictomancerCanvasFlags.Landscape, PictomancerCreatureFlags.None)
            });
        });

        var preDowntimeGcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd && a.SubmittedAtMs < 6_000).ToArray();
        Assert.NotEmpty(preDowntimeGcds);
        Assert.DoesNotContain(preDowntimeGcds, a => a.ActualId is 34664u or 34665u or 34666u or 34667u or 34668u);
    }

    [Fact]
    public void FightEndAllowsPortraitCompletingWingMotifWhenTimeRemains()
    {
        var timeline = new TimelineSchedule(8_500, [], [], [], []);
        var attempts = Run(100, enemyCount: 1, duration: 8_500, timeline: timeline, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.Pom)
            });
        });

        Assert.Contains(attempts, a => a.ActualId == PictomancerActions.WingMotif.CanonicalId);
        Assert.Contains(attempts, a => a.ActualId == PictomancerActions.Moogle.CanonicalId);
    }
}
