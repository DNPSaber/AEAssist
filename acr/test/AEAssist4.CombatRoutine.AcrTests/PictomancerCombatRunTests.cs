using AEAssist4.Jobs;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>经宿主加载绘灵 ACR，检验开场、轮转和等级同步。</summary>
[Collection("CoreLogger Dalamud sink")]
public sealed partial class PictomancerCombatRunTests
{
    private const ulong Dummy = 10;
    private const int FrameMs = 50;

    [Fact]
    public void CountdownPaintsThreeCanvasesAndOpensWithRainbowThenSpendsTheBurstKit()
    {
        var attempts = Run(100, enemyCount: 1, duration: 46_000, countdownMs: 15_000);
        var gcds = attempts.Where(x => x.ActionKind == ActionKind.Gcd).ToArray();
        Assert.Equal(new uint[] { 34664, 34668, 34669, 34688 }, gcds.Take(4).Select(x => x.ActualId));
        Assert.All(gcds.Take(3), x => Assert.Equal(1ul, x.TargetObjectId));
        Assert.Equal(Dummy, gcds[3].TargetObjectId);
        Assert.True(gcds[3].SubmittedAtMs < 15_000);
        var starry = Assert.Single(attempts, x => x.ActualId == 34675);
        var burst = gcds.Where(x => x.SubmittedAtMs >= starry.SubmittedAtMs
            && x.SubmittedAtMs < starry.SubmittedAtMs + 20_000).Select(x => x.ActualId).ToArray();
        Assert.Contains(34681u, burst);
        Assert.Contains(34663u, burst);
        Assert.Contains(34688u, burst);
        Assert.True(burst.Where(id => id is >= 34678 and <= 34680).SequenceEqual(new uint[] { 34678, 34679, 34680 }),
            string.Join(", ", attempts.Select(x => $"{x.ActualId}@{x.SubmittedAtMs - starry.SubmittedAtMs}")));
        Assert.Contains(attempts, action => action.ActualId == 34676 && action.SubmittedAtMs >= starry.SubmittedAtMs);
    }

    [Theory]
    [InlineData(1, 1, false, new uint[] { 34650, 34650, 34650 })]
    [InlineData(5, 1, false, new uint[] { 34650, 34651, 34650 })]
    [InlineData(14, 1, false, new uint[] { 34650, 34651, 34650 })]
    [InlineData(15, 1, false, new uint[] { 34650, 34651, 34652 })]
    [InlineData(30, 1, false, new uint[] { 34650, 34651, 34652 })]
    [InlineData(30, 3, false, new uint[] { 34656, 34651, 34652 })]
    [InlineData(100, 3, true, new uint[] { 34653, 34654, 34655 })]
    public void ColorFillerFollowsEffectiveLevelAndAoeSwitch(byte level, int enemyCount, bool disableAoe, uint[] expected)
    {
        var attempts = Run(level, enemyCount, duration: 17_000, disableAoe: disableAoe,
            prepare: world => world.SetEnemyList([Dummy]));
        var colors = attempts.Where(x => x.ActualId is >= 34650 and <= 34661).Select(x => x.ActualId);
        Assert.Equal(expected, colors.Take(expected.Length));
    }

    [Fact]
    public void SustainedCombatCreatesMadeenAndRepeatsStarry()
    {
        var attempts = Run(100, enemyCount: 1, duration: 160_000, countdownMs: 15_000);
        var stars = attempts.Where(x => x.ActualId == 34675).ToArray();
        Assert.Equal(2, stars.Length);
        Assert.InRange(stars[1].SubmittedAtMs - stars[0].SubmittedAtMs, 119_900, 124_500);
        Assert.Contains(attempts, x => x.ActualId == 34677 && x.SubmittedAtMs < stars[1].SubmittedAtMs + 20_000);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WaitsForPartyStarryToExpireWhileSpendingPersonalBurst(bool playerReceivedBuff)
    {
        const ulong partyPictomancer = 23;
        const int allyStarryExpiresAt = 18_000;
        var attempts = Run(100, enemyCount: 1, duration: 42_000, prepare: world =>
        {
            world.SetParty([new(2, partyPictomancer, JobId.Pictomancer, 100, 100, 100, 10_000, 10_000, false)]);
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(50, 1,
                    PictomancerCanvasFlags.Wing | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                    PictomancerCreatureFlags.MadeenPortrait)
            });
            var recipient = playerReceivedBuff ? world.Player.ObjectId : partyPictomancer;
            world.SetStatuses([new(recipient, 3685, partyPictomancer, allyStarryExpiresAt, 1)]);
        });

        var starry = Assert.Single(attempts, action => action.ActualId == 34675);
        Assert.InRange(starry.SubmittedAtMs, allyStarryExpiresAt, allyStarryExpiresAt + 4_000);
        var duringAllyStarry = attempts.Where(action => action.SubmittedAtMs < allyStarryExpiresAt)
            .Select(action => action.ActualId).ToArray();
        Assert.Contains(34683u, duringAllyStarry);
        Assert.Contains(34663u, duringAllyStarry);
        Assert.Contains(34677u, duringAllyStarry);
        Assert.Contains(34671u, duringAllyStarry);
        Assert.Contains(34674u, duringAllyStarry);
        Assert.Contains(34678u, duringAllyStarry);
        Assert.DoesNotContain(34681u, duringAllyStarry);
        Assert.True(attempts.Any(action => action.ActualId == 34681 && action.SubmittedAtMs > starry.SubmittedAtMs),
            string.Join(", ", attempts.Select(action => $"{action.ActualId}@{action.SubmittedAtMs}")));
    }

    [Fact]
    public void SameJobWithoutPartyStarryDoesNotDelayItsUse()
    {
        var attempts = Run(100, enemyCount: 1, duration: 8_000, prepare: world =>
        {
            const ulong partyPictomancer = 23;
            const ulong partyBard = 25;
            world.SetParty([
                new(2, partyPictomancer, JobId.Pictomancer, 100, 100, 100, 10_000, 10_000, false),
                new(3, partyBard, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)
            ]);
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(0, 0, PictomancerCanvasFlags.Wing | PictomancerCanvasFlags.Landscape,
                    PictomancerCreatureFlags.None)
            });
            world.SetStatuses([new(24, 3685, 24, 18_000, 1), new(world.Player.ObjectId, 141, partyBard, 18_000, 1)]);
        });

        Assert.Single(attempts, action => action.ActualId == 34675);
    }

    [Fact]
    public void AreaFillerFindsAClusterEvenWhenTheCurrentTargetIsAlone()
    {
        var attempts = Run(25, enemyCount: 7, duration: 2_000, dutyTargeting: true);
        var spell = Assert.Single(attempts, a => a.ActionKind == ActionKind.Gcd);
        Assert.Equal(34656u, spell.ActualId);
        Assert.Equal(11ul, spell.TargetObjectId);
    }

    [Theory]
    [InlineData(3681u, 34681u, 11ul, 34677u, 14ul, PictomancerCanvasFlags.None, PictomancerCreatureFlags.MadeenPortrait)]
    [InlineData(3679u, 34688u, 14ul, 34670u, 11ul, PictomancerCanvasFlags.Pom, PictomancerCreatureFlags.None)]
    public void ConsecutiveSpellAndAbilityCanAimAtDifferentPacks(uint readyStatus, uint spellId, ulong spellTarget,
        uint abilityId, ulong abilityTarget, PictomancerCanvasFlags canvas, PictomancerCreatureFlags portrait)
    {
        var attempts = Run(100, enemyCount: 7, duration: 1_800, dutyTargeting: true, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null) { Pictomancer = new(0, 0, canvas, portrait) });
            world.SetStatuses([new(world.Player.ObjectId, readyStatus, world.Player.ObjectId, 10_000, 1)]);
        }, inspect: world =>
        {
            Assert.Equal(Dummy, world.CurrentTargetObjectId);
            var expectedSpellHits = spellTarget == 11ul ? new ulong[] { 11, 12, 13 } : [14, 15, 16];
            var expectedAbilityHits = abilityTarget == 11ul ? new ulong[] { 11, 12, 13 } : [14, 15, 16];
            Assert.Equal(expectedSpellHits, world.DamageLog.Where(damage => damage.SourceId == spellId)
                .Select(damage => damage.TargetObjectId).Order());
            Assert.Equal(expectedAbilityHits, world.DamageLog.Where(damage => damage.SourceId == abilityId)
                .Select(damage => damage.TargetObjectId).Order());
        });
        Assert.Equal(spellTarget, Assert.Single(attempts, a => a.ActualId == spellId).TargetObjectId);
        Assert.Equal(abilityTarget, Assert.Single(attempts, a => a.ActualId == abilityId).TargetObjectId);
    }

    [Fact]
    public void MarkedEnemyMakesTheCloserCircleClusterIneligible()
    {
        var attempts = Run(100, enemyCount: 10, duration: 1_100, dutyTargeting: true, prepare: world =>
        {
            world.SetStatuses([new(world.Player.ObjectId, 3681u, world.Player.ObjectId, 10_000, 1)]);
        }, inspect: world =>
        {
            Assert.Equal(Dummy, world.CurrentTargetObjectId);
            Assert.Equal(new ulong[] { 17, 18, 19 }, world.DamageLog.Where(damage => damage.SourceId == 34681)
                .Select(damage => damage.TargetObjectId).Order());
        });
        Assert.Equal(17ul, Assert.Single(attempts, a => a.ActualId == 34681).TargetObjectId);
    }

    [Fact]
    public void WorldSimulationCoversPotionSmudgeSwiftcastLucidRainbowAndDeclaredStatuses()
    {
        var pack = JobCatalog.For(JobId.Pictomancer)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Intelligence.ActionId, potion.ActionId);
        Assert.Contains(pack.World.DamageModifiers, m => m == SimulatedPotions.MedicatedModifier);
        Assert.Contains(PictomancerActions.Catalog.Entries, e => e.CanonicalId == PictomancerActions.Smudge.CanonicalId);
        Assert.DoesNotContain(pack.World.ActionsForLevel(19), a => a.ActionId == PictomancerActions.Smudge.CanonicalId);
        Assert.Contains(pack.World.ActionsForLevel(20), a => a.ActionId == PictomancerActions.Smudge.CanonicalId);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Pictomancer, Level = 100, Role = JobRole.MagicDps });
        world.SetSpellSpeed(850);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);

        var selfEntity = new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
            0, false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null), "Player");
        var enemyEntity = new SimEntity(new(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f,
            0, false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true), "Dummy");
        world.SetEntities([selfEntity, enemyEntity]);
        world.SetCurrentTarget(Dummy);
        world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
        {
            Pictomancer = new(50, 0, PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape, PictomancerCreatureFlags.None)
        });

        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Dummy);

        // 1. Smudge (34684) applies status 3684 for 5_000ms.
        Assert.True(world.TryUseAction(PictomancerActions.Smudge.CanonicalId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.True(world.TryGetStatus(PictomancerJobFacts.SmudgeStatus, (uint)world.Player.ObjectId, out var smudgeRemaining));
        Assert.InRange(smudgeRemaining, 4_500, 5_000);

        // 2. Swiftcast (7561) -> Swift (167); Rainbow Drip consumes RainbowReady before Swift, or consumes Swift when alone.
        world.Advance(400);
        Assert.True(world.TryUseAction(PictomancerActions.Swiftcast.CanonicalId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.True(world.TryGetStatus(PictomancerJobFacts.Swift, (uint)world.Player.ObjectId, out _));
        Assert.Equal(0L, world.GetCastTimeMs(PictomancerActions.Rainbow.CanonicalId));

        world.Advance(400);
        world.SetStatuses([
            new(world.Player.ObjectId, PictomancerJobFacts.RainbowReady, world.Player.ObjectId, 20_000, 1),
            new(world.Player.ObjectId, PictomancerJobFacts.Swift, world.Player.ObjectId, 9_000, 1)
        ]);
        Assert.True(world.TryUseAction(PictomancerActions.Rainbow.CanonicalId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.False(world.TryGetStatus(PictomancerJobFacts.RainbowReady, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(PictomancerJobFacts.Swift, (uint)world.Player.ObjectId, out _));

        world.Advance(2_600);
        Assert.Equal(0L, world.GetCastTimeMs(PictomancerActions.Rainbow.CanonicalId));
        Assert.True(world.TryUseAction(PictomancerActions.Rainbow.CanonicalId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.False(world.TryGetStatus(PictomancerJobFacts.Swift, (uint)world.Player.ObjectId, out _));

        // 3. HammerMuse, Palette, StarryMuse, Lucid, and Potion declare statuses in ActionTable.
        world.Advance(6_200);
        Assert.True(world.TryUseAction(PictomancerActions.HammerMuse.CanonicalId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryUseAction(PictomancerActions.StarryMuse.CanonicalId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryUseAction(PictomancerActions.Palette.CanonicalId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.True(world.TryGetStatus(PictomancerJobFacts.Hammer, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(PictomancerJobFacts.Starry, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(PictomancerJobFacts.Hyperphantasia, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(PictomancerJobFacts.Inspiration, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(PictomancerJobFacts.PrismReady, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(PictomancerJobFacts.Subtractive, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(PictomancerJobFacts.Monochrome, (uint)world.Player.ObjectId, out _));

        // 4. Lucid Dreaming ticks MP via MpPerTick = 550 (3850 total over 21s) after spending MP.
        world.Advance(400);
        Assert.True(world.TryUseAction(PictomancerActions.Comet.CanonicalId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        var mpBeforeLucid = world.Player.CurrentMp;
        Assert.True(mpBeforeLucid < 10_000);
        world.Advance(700);
        Assert.True(world.TryUseAction(PictomancerActions.Lucid.CanonicalId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(3_500);
        Assert.True(world.TryGetStatus(PictomancerJobFacts.LucidStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.Player.CurrentMp > mpBeforeLucid);

        // 5. Intelligence Potion applies Medicated (49).
        Assert.True(world.TryUseAction(potion.ActionId, MemApiActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);
    }

    [Fact]
    public void SingleTargetFullPaintSkipsHolyOvercapAndStarryAcceleratedHoly()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var fullPaintGauge = new PictomancerGauge(
            0,
            5,
            PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
            PictomancerCreatureFlags.None);
        ActionStateSnapshot DelayStarry(ActionStateSnapshot s) => s.ActionKey.Value == "starry-muse"
            ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 60_000 }
            : s;

        // 1. Outside Starry on 1 target: Paint == 5 before Water in Blue still casts Water in Blue (+25 Palette) rather than Holy.
        var normalFrame = BuildResolverFrame(frozen.ActionCatalog, fullPaintGauge, inCombat: true, nowMs: 20_000,
            statuses: [new(1, PictomancerJobFacts.HueTwo, 1, 20_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: DelayStarry);
        frozen.Update?.Invoke(normalFrame, lifecycleCtx);
        var normalGcd = frozen.ResolverHandlers["Gcd:pictomancer-gcd"](normalFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, normalGcd.Outcome);
        Assert.Equal("water-in-blue", normalGcd.Intent.ActionKey.Value);

        // 2. Inside Starry with Hyperphantasia on 1 target: skips Holy so Hyperphantasia & Paint are not wasted on 570p.
        var starryFrame = BuildResolverFrame(frozen.ActionCatalog, fullPaintGauge, inCombat: true, nowMs: 20_000,
            statuses:
            [
                new(1, PictomancerJobFacts.Starry, 1, 18_000, 1),
                new(1, PictomancerJobFacts.Inspiration, 1, 18_000, 1),
                new(1, PictomancerJobFacts.Hyperphantasia, 1, 18_000, 5)
            ],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: DelayStarry);
        frozen.Update?.Invoke(starryFrame, lifecycleCtx);
        var starryGcd = frozen.ResolverHandlers["Gcd:pictomancer-gcd"](starryFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, starryGcd.Outcome);
        Assert.Equal("fire-in-red", starryGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void StarryBurstPrioritizesSubtractivePaletteBeforePotion()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            [PictomancerActions.Potion.Key.Value] = SettingValue.FromBool(true)
        });
        var dummyEntity = new EntitySnapshot[]
        {
            new(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };
        var frame = BuildResolverFrame(frozen.ActionCatalog,
            new PictomancerGauge(0, 1, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None),
            inCombat: true, nowMs: 10_000,
            statuses:
            [
                new(1, PictomancerJobFacts.Starry, 1, 18_000, 1),
                new(1, PictomancerJobFacts.FreePalette, 1, 28_000, 1)
            ],
            canSubmitGcd: false, canSubmitOgcd: true, entities: dummyEntity,
            actionOverride: s => s.ActionKey.Value == "starry-muse"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 115_000 }
                : s);
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var ogcd = frozen.ResolverHandlers["Ogcd:pictomancer-ogcd"](frame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcd.Outcome);
        Assert.Equal("subtractive-palette", ogcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void SingleTargetCometHeldWithinBurstReserveWithPartyBufferButReleasedOnTwoTargetCleave()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var cometGauge = new PictomancerGauge(
            25,
            2,
            PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
            PictomancerCreatureFlags.None);
        var monoStatus = new StatusSnapshot[] { new(1, PictomancerJobFacts.Monochrome, 1, int.MaxValue, 1) };
        ActionStateSnapshot StarryIn25s(ActionStateSnapshot s) => s.ActionKey.Value == "starry-muse"
            ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 25_000 }
            : s;

        // 1. Solo dummy (no party buffer): 25s > PaletteReserveMs (22s), spends Comet normally.
        var soloFrame = BuildResolverFrame(frozen.ActionCatalog, cometGauge, inCombat: true, nowMs: 15_000,
            statuses: monoStatus, canSubmitGcd: true, canSubmitOgcd: false, actionOverride: StarryIn25s);
        frozen.Update?.Invoke(soloFrame, lifecycleCtx);
        var soloGcd = frozen.ResolverHandlers["Gcd:pictomancer-gcd"](soloFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, soloGcd.Outcome);
        Assert.Equal("comet-in-black", soloGcd.Intent.ActionKey.Value);

        // 2. Party with raid buffer on 1 target: 25s <= CometReserveMs (28s), holds Comet for upcoming 2m burst.
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.Pictomancer, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MagicDps },
            new(2, 25, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps }
        };
        var partyFrame = soloFrame with { Party = partyWithBuffer };
        frozen.Update?.Invoke(partyFrame, lifecycleCtx);
        var partyGcd = frozen.ResolverHandlers["Gcd:pictomancer-gcd"](partyFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, partyGcd.Outcome);
        Assert.Equal("fire-in-red", partyGcd.Intent.ActionKey.Value);

        // 3. Party with raid buffer on 2 targets: Cleave2 releases Comet immediately (> 12s).
        var twoTargetFrame = BuildResolverFrame(frozen.ActionCatalog, cometGauge, inCombat: true, nowMs: 15_000,
            statuses: monoStatus, canSubmitGcd: true, canSubmitOgcd: false,
            entities: BuildHostilePack(2, inCombat: true), actionOverride: StarryIn25s) with
        {
            Party = partyWithBuffer
        };
        frozen.Update?.Invoke(twoTargetFrame, lifecycleCtx);
        var cleaveGcd = frozen.ResolverHandlers["Gcd:pictomancer-gcd"](twoTargetFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, cleaveGcd.Outcome);
        Assert.Equal("comet-in-black", cleaveGcd.Intent.ActionKey.Value);
    }

    private static void AssertNotAction(ResolverResult decision, string unexpectedKey)
    {
        if (decision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(unexpectedKey, decision.Intent.ActionKey.Value);
    }

    private static EntitySnapshot[] BuildHostilePack(int count, bool inCombat, uint hp = 10_000_000, uint maxHp = 10_000_000) =>
        Enumerable.Range(0, count).Select(i => new EntitySnapshot(
            (ulong)(Dummy + (ulong)i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(i, 0, 5), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, hp, maxHp, 0, 0, null, IsDummy: false)).ToArray();

    private static FrozenRotation LoadFrozenRotation()
    {
        var assemblyPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "PictomancerAI", "PictomancerAI.dll");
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
        PictomancerGauge gauge,
        bool inCombat,
        long nowMs = 5_000,
        StatusSnapshot[]? statuses = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        bool targetInCombat = true,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        bool moving = false,
        bool? ogcdQueueOpen = null,
        bool secondHalfOpen = false,
        DutyState dutyState = DutyState.InProgress,
        bool isDungeon = false,
        bool inBossBattle = false,
        EntitySnapshot[]? entities = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        var resolvedEntities = entities ??
        [
            new EntitySnapshot(
                Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, targetInCombat, 10_000_000, 10_000_000, 0, 0, null)
        ];
        var targetId = resolvedEntities.Length > 0 ? resolvedEntities[0].ObjectId : (ulong?)null;
        harness.CurrentTarget = targetId is { } id ? new CurrentTargetSnapshot(id) : default;
        harness.Player = new PlayerSnapshot(
            1, JobId.Pictomancer, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: targetId);
        harness.Gauge = new(JobGaugeKind.Pictomancer, 1, null) { Pictomancer = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? nowMs : null, null, 1, 1,
            dutyState, 1, false, !isDungeon, false, 100)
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
                GcdDurationMs: 2_450,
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
                SecondHalfOpen: secondHalfOpen,
                ClosedForCycle: false)
        };
    }

    private static ActionAttempt[] Run(byte level, int enemyCount, int duration, int? countdownMs = null,
        bool disableAoe = false, bool dutyTargeting = false, Action<SimulatedCombatWorld>? prepare = null,
        Action<SimulatedCombatWorld>? inspect = null,
        Action<IRotationCallbackHost, long>? inspectRotation = null, bool startsOutOfCombat = false,
        TimelineSchedule? timeline = null, bool enableProactiveAttack = false, Action<IRotationUiSession>? configure = null,
        bool? burstEnabled = null)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Pictomancer, Level = 100, Role = JobRole.MagicDps });
        // 木桩样本的基础复唱约 2.45 秒，帧间隔约 10 毫秒。
        world.SetSpellSpeed(850);
        var inCombat = countdownMs is null && !startsOutOfCombat;
        world.SetEncounter(world.Encounter with
        {
            InCombat = inCombat, CombatElapsedMs = inCombat ? 0 : null, CountdownRemainingMs = countdownMs,
            IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null
        });
        var jobWorld = JobCatalog.For(JobId.Pictomancer)!.World;
        world.DeclareRange(jobWorld.ActionsForLevel(level));
        if (jobWorld.Potion is { } potion)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }
        world.DeclareDamageModifiers(jobWorld.DamageModifiers.ToArray());
        if (enemyCount > 0)
        {
            world.SetCurrentTarget(Dummy);
            world.SetUserTargetObservation(TargetObservationOrigin.User, Dummy, CombatEntityCategory.Hostile);
        }
        var hostiles = Enumerable.Range(0, enemyCount).Select(index => new SimEntity(
            new((ulong)index + Dummy, (uint)index + 1, CombatEntityCategory.Hostile,
                dutyTargeting ? PackPosition(index) : new Vector3(5, 0, index), 0.5f,
                0, false, false, null, null, true, true, false, inCombat, 10_000_000, 10_000_000,
                0, 0, null, IsDummy: !dutyTargeting && index == 0)
            { HasIgnoreMarker = dutyTargeting && enemyCount == 10 && index == 3 }, $"Enemy {index}"));
        var self = new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
            0, false, false, null, null, true, false, false, inCombat, 100, 100, 10_000, 10_000, null), "Player");
        world.SetEntities([self, .. hostiles]);
        if (dutyTargeting)
        {
            world.SetHeader(70, 1);
            world.SetEncounter(world.Encounter with { DutyState = DutyState.InProgress });
            world.SetEnemyList(Enumerable.Range(0, enemyCount).Select(index => Dummy + (ulong)index).ToArray());
        }
        prepare?.Invoke(world);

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
                {
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                }
                overrides.AddSingleton<ICombatTimeline>(new StaticCombatTimeline(timeline));
            }
        });
        try
        {
            var settings = App.Resolve<AEAssist4.Config.Configuration>().TargetSelector;
            settings.Enabled = dutyTargeting;
            settings.KeepCurrentTarget = true;
            settings.ExcludeIgnoreMarkedTargets = true;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            // 先触发首帧在空临时目录上消耗掉一次性 _autoLoaded，再直接加载构建产物单包。
            host.MockFramework.TriggerFrame();
            var manager = App.Resolve<RotationManager>();
            var root = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "PictomancerAI");
            manager.ReloadAll([root]);
            Assert.True(manager.SelectRotationByKey("AEAssist.ACR.PictomancerAI::ai.pct"));
            host.MockFramework.TriggerFrame();
            if (configure is not null)
            {
                var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
                configure(ui);
                ui.PublishFrame();
            }
            combat.IsEnabled = true;
            combat.IsAoeEnabled = !disableAoe;
            combat.IsBurstEnabled = burstEnabled ?? !dutyTargeting;
            if (enableProactiveAttack)
                combat.IsProactiveAttackEnabled = true;
            var confirmed = new Dictionary<AttemptId, ActionAttempt>();
            var hasPending = false;
            for (var elapsed = 0; elapsed < duration; elapsed += FrameMs)
            {
                world.Advance(FrameMs);
                if (timeline is not null && world.Encounter.InCombat == true)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                if (countdownMs is { } countdown && elapsed < countdown && elapsed + FrameMs >= countdown)
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                if (startsOutOfCombat && world.Encounter.InCombat == false && world.TotalDamageDealt > 0)
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                var hadPending = hasPending;
                var beforeRequests = world.ActionRequests;
                var beforeTarget = world.CurrentTargetObjectId;
                host.MockFramework.TriggerFrame();
                if (hadPending
                    || world.ActionRequests != beforeRequests
                    || world.LastFailureActionId != 0
                    || world.CurrentTargetObjectId != beforeTarget)
                {
                    host.MockFramework.TriggerFrame();
                    var attempts = combat.Snapshot.Attempts;
                    hasPending = HasSubmittedAttempt(attempts);
                    foreach (var attempt in attempts)
                    {
                        if (attempt.State == ActionAttemptState.Confirmed)
                            confirmed.TryAdd(attempt.Id, attempt);
                    }
                }
            }
            var finalAttempts = combat.Snapshot.Attempts;
            foreach (var attempt in finalAttempts)
            {
                if (attempt.State == ActionAttemptState.Confirmed)
                    confirmed.TryAdd(attempt.Id, attempt);
            }
            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(finalAttempts,
                action => action.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            inspect?.Invoke(world);
            if (inspectRotation is not null)
                inspectRotation(Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation, combat.Snapshot.Epoch);
            return confirmed.Values.OrderBy(x => x.SubmittedAtMs).ToArray();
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

    private static Vector3 PackPosition(int index) => index switch
    {
        0 => new(-7, 0, 0),
        1 => new(8, 0, 0), 2 => new(10, 0, 3.5f), 3 => new(10, 0, -3.5f),
        4 => new(0, 0, 8), 5 => new(0.5f, 0, 15), 6 => new(-0.5f, 0, 22),
        7 => new(0, 0, -12), 8 => new(3.5f, 0, -14), _ => new(-3.5f, 0, -14)
    };

    /// <summary>复用宿主调度，隔离桌面输入。</summary>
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
}
