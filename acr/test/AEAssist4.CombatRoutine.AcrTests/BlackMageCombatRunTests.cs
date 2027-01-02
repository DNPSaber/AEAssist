using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>经宿主加载黑魔法师 ACR 与职业定义，验证起手、循环、等级同步、AoE、减伤与命令控制面。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BlackMageCombatRunTests
{
    private const ulong Dummy = 10;
    private const int FrameMs = 50;
    private const string PackageFolder = "BlackMageAI";
    private const string PackageAssembly = "BlackMageAI.dll";
    private const string RotationKey = "AEAssist.ACR.BlackMageAI::ai.blm";

    [Fact]
    public void FactsHashMatchesComputeFactsHash()
    {
        var pack = JobCatalog.For(JobId.BlackMage)!;
        Assert.Equal("blackmage", pack.Id);
        Assert.Equal(AEAssist4.Jobs.BlackMage.BlackMageJobFacts.ComputeFactsHash(), pack.FactsHash);

        var model = pack.World.CreateGaugeModel();
        Assert.True(model.TryWriteCustomField(0, 2));
        var payload = model.GetPayload();
        Assert.True(pack.Client.TryReadTimelineField(in payload, "polyglot", out var polyglot));
        Assert.Equal(2, polyglot);
    }

    [Fact]
    public void WorldSimulationAppliesIntelligencePotionLeyLinesStatusesAndSpellSpeedUmbralSoul()
    {
        var pack = JobCatalog.For(JobId.BlackMage)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Intelligence.ActionId, potion.ActionId);
        Assert.Contains(pack.World.DamageModifiers, m => m == SimulatedPotions.MedicatedModifier);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 100, Role = JobRole.MagicDps });
        world.SetSpellSpeed(1162);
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

        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Dummy);

        // 1. Ley Lines declares 737 + 738 via AppliedStatuses (lands after StatusLandDelayMs).
        Assert.True(world.TryUseAction(BlackMageActions.LeyLines.CanonicalId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.True(world.TryGetStatus(BlackMageJobFacts.LeyLinesStatus, (uint)world.Player.ObjectId, out var llRemaining));
        Assert.True(world.TryGetStatus(BlackMageJobFacts.CircleOfPowerStatus, (uint)world.Player.ObjectId, out var copRemaining));
        Assert.InRange(llRemaining, 19_000, 20_000);
        // 魔纹加持为黑魔纹场域光环，真机上报 RemainingMs = 0（随 20s 黑魔纹到期而消失）。
        Assert.Equal(0L, copRemaining);

        // 2. Umbral Soul scales recast with SpellSpeed + Circle of Power haste.
        world.Advance(400);
        world.SetGauge(new(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new(0, 1, 0, 0, 0, 15_000, false, true, false, true)
        });
        Assert.True(world.TryUseAction(BlackMageActions.UmbralSoul.CanonicalId, MemApiActionKind.Action, self).Succeeded, world.LastFailureReason);
        var gcdDurationMs = world.GetGCDDurationMs();
        Assert.InRange(gcdDurationMs, 1_900f, 2_150f);

        // 3. Intelligence Potion applies Medicated (49) and multiplies damage by 1.10x.
        world.Advance(2_200);
        Assert.True(world.TryUseAction(BlackMageActions.Scathe.CanonicalId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        var baselineWeighted = world.TotalWeightedPotency;
        Assert.True(baselineWeighted > 0);

        world.Advance(2_200);
        Assert.True(world.TryUseAction(potion.ActionId, MemApiActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);
        Assert.True(world.TryUseAction(BlackMageActions.Scathe.CanonicalId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        var buffedDelta = world.TotalWeightedPotency - baselineWeighted;
        Assert.InRange(buffedDelta, baselineWeighted * 1.099, baselineWeighted * 1.101);
    }

    [Fact]
    public void ProactiveAttackOpensWithFireIIIOnAnUnengagedTarget()
    {
        var attempts = Run(100, enemyCount: 1, duration: 5_000, startsOutOfCombat: true, proactiveAttack: true);
        Assert.Equal(152u, attempts.First().ActualId);
    }

    [Fact]
    public void UnengagedTargetIsNotAttackedByDefault()
    {
        Assert.Empty(Run(100, enemyCount: 1, duration: 5_000, startsOutOfCombat: true));
    }

    [Fact]
    public void CountdownPrecastsFireIIIAndOpensWithThunderLeyLinesTriplecastAndFlareStar()
    {
        var attempts = Run(100, enemyCount: 1, duration: 66_000, countdownMs: 15_000);
        var gcds = attempts.Where(x => x.ActionKind == ActionKind.Gcd).ToArray();
        Assert.Equal(152u, gcds[0].ActualId);
        Assert.Equal(36986u, gcds[1].ActualId);
        Assert.Contains(attempts, x => x.ActualId == 3573);
        Assert.Contains(attempts, x => x.ActualId == 7421);
        Assert.Contains(attempts, x => x.ActualId == 158);
        Assert.Contains(gcds, x => x.ActualId == 3577);
        Assert.Contains(gcds, x => x.ActualId == 36989);
        Assert.Contains(gcds, x => x.ActualId == 25797);
        Assert.Contains(gcds, x => x.ActualId == 16505);
        Assert.Contains(gcds, x => x.ActualId == 154);
        Assert.Contains(gcds, x => x.ActualId == 3576);
    }

    [Fact]
    public void SustainedCombatRepeatsManafontLeyLinesAndPolyglotWithoutFailures()
    {
        var attempts = Run(100, enemyCount: 1, duration: 185_000, countdownMs: 15_000);
        Assert.True(attempts.Count(x => x.ActualId == 36989) >= 3);
        Assert.True(attempts.Count(x => x.ActualId == 158) >= 2);
        Assert.True(attempts.Count(x => x.ActualId == 3573) >= 2);
        Assert.Contains(attempts, x => x.ActualId == 16507);
        Assert.Contains(attempts, x => x.ActualId == 25796);
    }

    [Fact]
    public void SustainedCombatTransposesAndUsesInstantBlizzardIII()
    {
        var attempts = Run(100, enemyCount: 1, duration: 150_000, countdownMs: 15_000);
        var coveredBlizzardIII = attempts.First(a => a.ActualId == BlackMageActions.BlizzardIII.CanonicalId
            && attempts.Any(t => t.ActualId == BlackMageActions.Transpose.CanonicalId
                && t.SubmittedAtMs < a.SubmittedAtMs && a.SubmittedAtMs - t.SubmittedAtMs <= 4_000)
            && attempts.Any(s => (s.ActualId == BlackMageActions.Swiftcast.CanonicalId
                    || s.ActualId == BlackMageActions.Triplecast.CanonicalId)
                && s.SubmittedAtMs < a.SubmittedAtMs && a.SubmittedAtMs - s.SubmittedAtMs <= 8_000));
        Assert.Contains(attempts, a => a.ActualId == BlackMageActions.BlizzardIV.CanonicalId
            && a.SubmittedAtMs > coveredBlizzardIII.SubmittedAtMs
            && a.SubmittedAtMs - coveredBlizzardIII.SubmittedAtMs <= 5_000);
    }

    [Theory]
    [InlineData(1, new uint[] { 142 })]
    [InlineData(30, new uint[] { 141, 144 })]
    [InlineData(50, new uint[] { 152, 153, 154 })]
    [InlineData(70, new uint[] { 152, 153, 3577 })]
    [InlineData(100, new uint[] { 152, 36986, 3577, 36989 })]
    public void LevelSyncSelectsUnlockedSpellsAcrossBrackets(byte level, uint[] expectedIds)
    {
        var attempts = Run(level, enemyCount: 1, duration: 42_000);
        var actualIds = attempts.Select(x => x.ActualId).ToHashSet();
        foreach (var expected in expectedIds)
            Assert.Contains(expected, actualIds);
    }

    [Fact]
    public void AoeClusterUsesHighBlizzardFreezeHighFireFlareAndFlareStar()
    {
        var attempts = Run(100, enemyCount: 3, duration: 92_000);
        var ids = attempts.Select(x => x.ActualId).ToHashSet();
        Assert.Contains(149u, ids);
        Assert.Contains(25794u, ids);
        Assert.Contains(162u, ids);
        Assert.Contains(36989u, ids);
        Assert.Contains(159u, ids);
        Assert.Contains(36987u, ids);
        Assert.Contains(7422u, ids);
        Assert.DoesNotContain(25795u, ids);
    }

    [Fact]
    public void DisableAoeSuppressesAoeSpellsOnMultiTargetPack()
    {
        var attempts = Run(100, enemyCount: 3, duration: 28_000, disableAoe: true);
        var gcds = attempts.Where(x => x.ActionKind == ActionKind.Gcd).Select(x => x.ActualId).ToArray();
        Assert.DoesNotContain(25794u, gcds);
        Assert.DoesNotContain(25795u, gcds);
        Assert.DoesNotContain(162u, gcds);
        Assert.DoesNotContain(159u, gcds);
        Assert.DoesNotContain(7422u, gcds);
        Assert.DoesNotContain(36987u, gcds);
        Assert.Contains(3577u, gcds);
    }

    [Fact]
    public void AreaFillerFindsAClusterEvenWhenTheCurrentTargetIsAlone()
    {
        var attempts = Run(100, enemyCount: 7, duration: 2_000, dutyTargeting: true, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.BlackMage, 1, null)
            {
                BlackMage = new(3, 0, 3, 0, 0, 2_000, false, false, true, true)
            });
        });
        var foul = Assert.Single(attempts, a => a.ActualId == 7422);
        Assert.Equal(11ul, foul.TargetObjectId);
    }

    [Fact]
    public void MarkedEnemyMakesTheCloserCircleClusterIneligible()
    {
        var attempts = Run(100, enemyCount: 10, duration: 2_000, dutyTargeting: true, prepare: world =>
        {
            world.SetGauge(new(JobGaugeKind.BlackMage, 1, null)
            {
                BlackMage = new(3, 0, 3, 0, 0, 2_000, false, false, true, true)
            });
        }, inspect: world =>
        {
            Assert.Equal(Dummy, world.CurrentTargetObjectId);
            Assert.Equal(new ulong[] { 17, 18, 19 }, world.DamageLog.Where(damage => damage.SourceId == 7422)
                .Select(damage => damage.TargetObjectId).Order());
        });
        Assert.Equal(17ul, Assert.Single(attempts, a => a.ActualId == 7422).TargetObjectId);
    }

    [Fact]
    public void DotBlacklistSkipsThunderWithoutFailedActions()
    {
        var schedule = new TimelineSchedule(30_000, [], [new TimelineDotBlacklistEntry(1u)], [], []);
        var attempts = Run(100, enemyCount: 1, duration: 24_000, timeline: schedule);
        Assert.DoesNotContain(attempts, x => x.ActualId is 144 or 153 or 36986 or 7447 or 7420 or 36987);
        Assert.Contains(attempts, x => x.ActualId == 3577);
    }

    [Fact]
    public void StandardizedControlSurfaceManifestAndCommandsWork()
    {
        var pack = JobCatalog.For(JobId.BlackMage)!;
        var packageDir = PackageDirectory();
        var assemblyPath = Path.Combine(packageDir, PackageAssembly);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId);
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        Assert.Equal("ai.blm", manifest.AcrId);
        Assert.Contains("mit.party.addle", manifest.CommandNames);
        Assert.Contains("mit.self.manaward", manifest.CommandNames);
        Assert.Contains("util.anti_kb", manifest.CommandNames);
        Assert.Contains("polyglot", manifest.JobGaugeFields);
        Assert.Contains("astralSoul", manifest.JobGaugeFields);
        Assert.Contains("paradox", manifest.JobGaugeFields);

        var frame = BuildCommandFrame(frozen.ActionCatalog);
        var ctx = new NamedCommandContext(0, default);

        var addle = frozen.CommandHandlers["mit.party.addle"](frame, ctx);
        Assert.Equal(NamedCommandOutcome.Execute, addle.Outcome);
        Assert.Equal("addle", addle.Intent.ActionKey.Value);

        var manaward = frozen.CommandHandlers["mit.self.manaward"](frame, ctx);
        Assert.Equal(NamedCommandOutcome.Execute, manaward.Outcome);
        Assert.Equal("manaward", manaward.Intent.ActionKey.Value);

        var antiKb = frozen.CommandHandlers["util.anti_kb"](frame, ctx);
        Assert.Equal(NamedCommandOutcome.Execute, antiKb.Outcome);
        Assert.Equal("surecast", antiKb.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(0, 6_900, 0, true, false, null)]
    [InlineData(370, 6_900, 0, true, false, null)]
    [InlineData(493, 6_900, 0, true, false, null)]
    [InlineData(494, 6_900, 0, true, false, "blizzard-iii")]
    [InlineData(900, 6_900, 0, true, false, "blizzard-iii")]
    [InlineData(370, 6_900, 0, false, false, "blizzard-iii")]
    [InlineData(370, 6_900, 0, true, true, "blizzard-iii")]
    [InlineData(370, 6_000, 1, true, false, "high-thunder")]
    [InlineData(370, 6_900, 1, true, false, "xenoglossy")]
    public void FireExitWaitsOnlyForUsableManafontWithinTheGcdQueue(
        int cooldownMs, int dotMs, byte polyglot, bool autoManafont, bool dungeonTrash, string? expectedGcd)
    {
        var frozen = LoadFrozenRotation();
        var settings = new Dictionary<string, SettingValue> { ["auto-manafont"] = SettingValue.FromBool(autoManafont) };
        var lifecycle = new LifecycleContext(1, default, settings);
        var resolver = new ResolverContext(1, default, settings);
        var gauge = new BlackMageGauge(polyglot, 0, 3, 0, 0, 15_000, false, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 400, inCombat: true,
            nowMs: 117_893, ogcdQueueOpen: true, isDungeon: dungeonTrash,
            statuses: [new(1, 3870, 1, 18_000, 1), new(7, 3871, 1, dotMs, 1)],
            actionOverride: state => state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = cooldownMs }
                : state);
        frame = frame with { ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 493 } };
        frozen.Update?.Invoke(frame, lifecycle);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolver);
        if (expectedGcd is not null)
        {
            Assert.Equal(expectedGcd, gcd.Intent.ActionKey.Value);
            return;
        }

        Assert.Equal(ResolverOutcome.NoDecision, gcd.Outcome);
        var ready = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 400, inCombat: true,
            nowMs: 118_386, ogcdQueueOpen: true,
            statuses: [new(1, 3870, 1, 17_507, 1), new(7, 3871, 1, dotMs - 493, 1)]);
        frozen.Update?.Invoke(ready, lifecycle);
        var idle = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](ready, resolver);
        Assert.Equal("manafont", idle.Intent.ActionKey.Value);
    }

    [Fact]
    public void ManafontPendingGracePreventsBlizzardIIITransition()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(1, 0, 3, 0, 5, 16_000, false, false, true, true);

        var pendingFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            actionOverride: state => state.ActionKey.Value == "manafont"
                ? state with { IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 99_900 }
                : state);
        frozen.Update?.Invoke(pendingFrame, lifecycleCtx);
        var duringGrace = frozen.ResolverHandlers["Gcd:blackmage-gcd"](pendingFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, duringGrace.Outcome);

        var pastGraceFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            nowMs: 6_000,
            actionOverride: state => state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 50_000 }
                : state);
        frozen.Update?.Invoke(pastGraceFrame, lifecycleCtx);
        var afterGrace = frozen.ResolverHandlers["Gcd:blackmage-gcd"](pastGraceFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, afterGrace.Outcome);
        Assert.Equal("blizzard-iii", afterGrace.Intent.ActionKey.Value);
    }

    [Fact]
    public void BlizzardIVHardcastMpDelayDoesNotDoubleCastBlizzardIV()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var frameBefore = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(2, 3, 0, 0, 0, 12_000, true, true, false, true),
            mp: 200, inCombat: true, nowMs: 5_000);
        frozen.Update?.Invoke(frameBefore, lifecycleCtx);

        var frameAfterUhGain = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(2, 3, 0, 3, 0, 7_600, true, true, false, true),
            mp: 400, inCombat: true, nowMs: 5_500);
        frozen.Update?.Invoke(frameAfterUhGain, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frameAfterUhGain, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("paradox", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void BlizzardIVAndFreezeDelayedHeartsAndMpDoNotDoubleCastAfterSlidecastOrInstant()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. UI3 Blizzard IV slidecast finishes (400ms -> not casting), both UH and MP delayed -> no 2nd Blizzard IV; leaves via Fire III.
        var castingB4 = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 3, 0, 0, 0, 12_000, false, true, false, true),
            mp: 200, inCombat: true, nowMs: 5_000, canSubmitGcd: false);
        castingB4 = castingB4 with
        {
            Player = castingB4.Player with { IsCasting = true, CastActionId = 3576u, CastRemainingMs = 400 }
        };
        frozen.Update?.Invoke(castingB4, lifecycleCtx);

        var delayedAfterB4 = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 3, 0, 0, 0, 11_500, false, true, false, true),
            mp: 200, inCombat: true, nowMs: 5_450, canSubmitGcd: true);
        frozen.Update?.Invoke(delayedAfterB4, lifecycleCtx);
        var afterB4 = frozen.ResolverHandlers["Gcd:blackmage-gcd"](delayedAfterB4, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, afterB4.Outcome);
        Assert.Equal("fire-iii", afterB4.Intent.ActionKey.Value);

        // 2. UI3 AoE Freeze ActionEffect lands with delayed UH=0 and MP=200 -> no 2nd Freeze; Transpose AoE fires on oGCD.
        var aoePack = BuildHostilePack(3, inCombat: true);
        var freezeEffectFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 3, 0, 0, 0, 11_500, false, true, false, true),
            mp: 200, inCombat: true, nowMs: 8_000, canSubmitGcd: true, canSubmitOgcd: true, entities: aoePack);
        freezeEffectFrame = freezeEffectFrame with
        {
            Events = new CombatEventBatch(7_900, 8_000, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, 1, 159u, 8_000, 0, 1, 7) })
        };
        frozen.Update?.Invoke(freezeEffectFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:blackmage-gcd"](freezeEffectFrame, resolverCtx), "freeze");
        var transposeAoe = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](freezeEffectFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transposeAoe.Outcome);
        Assert.Equal("transpose", transposeAoe.Intent.ActionKey.Value);
    }

    [Fact]
    public void CancelledBlizzardIVDoesNotSetIceMpOrHeartsPending()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var castingB4 = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 3, 0, 0, 0, 12_000, false, true, false, true),
            mp: 200, inCombat: true, nowMs: 5_000, canSubmitGcd: false);
        castingB4 = castingB4 with
        {
            Player = castingB4.Player with { IsCasting = true, CastActionId = 3576u, CastRemainingMs = 400 }
        };
        frozen.Update?.Invoke(castingB4, lifecycleCtx);

        var cancelledFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 3, 0, 0, 0, 11_600, false, true, false, true),
            mp: 200, inCombat: true, nowMs: 5_300, canSubmitGcd: true);
        cancelledFrame = cancelledFrame with
        {
            Events = new CombatEventBatch(5_000, 5_300, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.CastCancelled, 1, 3576u, 5_250, 0, 2) })
        };
        frozen.Update?.Invoke(cancelledFrame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](cancelledFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("blizzard-iv", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void LowLevelIceMpSpellsAndElementTransitionsDoNotDoubleCastBeforeUpdate()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. Lv20 UI1 Blizzard finishes at 7500 MP -> EffectiveIceMp = 10000 -> no 2nd Blizzard, Transpose fires on oGCD.
        var castingBlizz = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 12_000, false, true, false, true),
            mp: 7_500, inCombat: true, nowMs: 5_000, canSubmitGcd: false, level: 20);
        castingBlizz = castingBlizz with
        {
            Player = castingBlizz.Player with { IsCasting = true, CastActionId = 142u, CastRemainingMs = 300 }
        };
        frozen.Update?.Invoke(castingBlizz, lifecycleCtx);

        var delayedBlizz = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 11_600, false, true, false, true),
            mp: 7_500, inCombat: true, nowMs: 5_350, canSubmitGcd: true, canSubmitOgcd: true, level: 20);
        frozen.Update?.Invoke(delayedBlizz, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:blackmage-gcd"](delayedBlizz, resolverCtx), "blizzard");
        var transposeLow = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](delayedBlizz, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transposeLow.Outcome);
        Assert.Equal("transpose", transposeLow.Intent.ActionKey.Value);

        // 2. Lv20 AoE UI1 Blizzard II finishes at 7500 MP -> no 2nd Blizzard II.
        var aoePack = BuildHostilePack(3, inCombat: true);
        var castingB2 = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 12_000, false, true, false, true),
            mp: 7_500, inCombat: true, nowMs: 8_000, canSubmitGcd: false, entities: aoePack, level: 20);
        castingB2 = castingB2 with
        {
            Player = castingB2.Player with { IsCasting = true, CastActionId = 25793u, CastRemainingMs = 300 }
        };
        frozen.Update?.Invoke(castingB2, lifecycleCtx);

        var delayedB2 = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 11_600, false, true, false, true),
            mp: 7_500, inCombat: true, nowMs: 8_350, canSubmitGcd: true, entities: aoePack, level: 20);
        frozen.Update?.Invoke(delayedB2, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:blackmage-gcd"](delayedB2, resolverCtx), "blizzard-ii");

        // 3. AF3 Blizzard III slidecast completes while gauge still shows AF3 -> does not start a 2nd Blizzard III.
        var castingB3 = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 3, 0, 0, 10_000, false, false, true, true),
            mp: 0, inCombat: true, nowMs: 12_000, canSubmitGcd: false);
        castingB3 = castingB3 with
        {
            Player = castingB3.Player with { IsCasting = true, CastActionId = 154u, CastRemainingMs = 300 }
        };
        frozen.Update?.Invoke(castingB3, lifecycleCtx);

        var delayedB3 = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 3, 0, 0, 9_600, false, false, true, true),
            mp: 0, inCombat: true, nowMs: 12_350, canSubmitGcd: true);
        frozen.Update?.Invoke(delayedB3, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:blackmage-gcd"](delayedB3, resolverCtx), "blizzard-iii");
    }

    [Fact]
    public void TriplecastSwiftcastMutualAndLeyLinesTwoChargeDebounceWork()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var afGauge = new BlackMageGauge(3, 0, 3, 0, 0, 15_000, false, false, true, true);

        // 1. Two-charge Ley Lines recently submitted -> does not double-cast Ley Lines before status lands.
        var llHistory = new ExecutionHistoryEntry(
            1, new(1, 1), null, new("ley-lines"), 3573u, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var llFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 8_000, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "ley-lines"
                ? s with { CurrentCharges = 2, MaximumCharges = 2 }
                : s) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { llHistory })
        };
        frozen.Update?.Invoke(llFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](llFrame, resolverCtx), "ley-lines");

        // 2. Triplecast recently submitted -> blocks both Triplecast (2nd charge) and Swiftcast while moving.
        var tripleHistory = new ExecutionHistoryEntry(
            2, new(1, 2), null, new("triplecast"), 7421u, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var moveFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 8_000, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true, moving: true,
            actionOverride: s => s.ActionKey.Value == "triplecast"
                ? s with { CurrentCharges = 2, MaximumCharges = 2 }
                : s) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { tripleHistory })
        };
        frozen.Update?.Invoke(moveFrame, lifecycleCtx);
        var moveOgcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](moveFrame, resolverCtx);
        AssertNotAction(moveOgcd, "triplecast");
        AssertNotAction(moveOgcd, "swiftcast");
    }

    [Theory]
    [InlineData(6400u, "xenoglossy")]
    [InlineData(800u, "despair")]
    public void MovementPreservesFireIvManaUntilTheFireTail(uint mp, string expected)
    {
        var frozen = LoadFrozenRotation();
        var gauge = new BlackMageGauge(1, 0, 3, 0, 2, 15_000, false, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp, inCombat: true, moving: true,
            actionOverride: state => state with
            {
                CastTimeMs = state.ActionKey.Value is "despair" or "xenoglossy" ? 0 : 2_000
            });
        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal(expected, decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void FireTailWithInstantReadyTransposesThenCastsBlizzardIIIBeforeBlizzardIV()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var tailFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            statuses: [new(1, 167, 1, 10_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: BlockManafont);
        frozen.Update?.Invoke(tailFrame, lifecycleCtx);

        var transpose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](tailFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transpose.Outcome);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);

        var iceFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 15_000, false, true, false, true),
            mp: 0, inCombat: true, nowMs: 5_100,
            statuses: [new(1, 167, 1, 10_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: BlockManafont);
        frozen.Update?.Invoke(iceFrame, lifecycleCtx);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](iceFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("blizzard-iii", gcd.Intent.ActionKey.Value);
        AssertNotAction(gcd, "blizzard-iv");
    }

    /// <summary>
    /// B11 D3（Transpose 切态宽限改为仅由受理证据建立）：resolver 返回 <c>Execute</c> 不再提前写切态宽限。
    /// 未受理/被拒绝时下一帧照常决策；只有观测到 Transpose 冷却启动（受理证据）才进入待确认宽限；
    /// 宽限到期仍未见量谱翻转则释放（超时回滚）。完整 v3 候选/受理 ABI 迁移仍未启用，见 B11 handoff。
    /// </summary>
    [Fact]
    public void B03_UnacceptedTransposeExecuteDoesNotLeavePendingStateOrSuppressNextGcd()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        var tailFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            statuses: [new(1, 167, 1, 10_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: BlockManafont);
        frozen.Update?.Invoke(tailFrame, lifecycleCtx);
        var transpose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](tailFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transpose.Outcome);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);

        // 模拟宿主未受理该 Execute：动作从未提交、冷却未启动、没有发生量谱/状态变化，下一帧仍是 AF3/0 MP。
        var unacceptedNextFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            nowMs: 5_100, statuses: [new(1, 167, 1, 9_900, 1)],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: BlockManafont);
        frozen.Update?.Invoke(unacceptedNextFrame, lifecycleCtx);
        var afterUnaccepted = frozen.ResolverHandlers["Gcd:blackmage-gcd"](unacceptedNextFrame, resolverCtx);

        // 目标行为：未受理不留下 TransposePending，AF3 的合法 GCD 照常选择 Blizzard III。
        Assert.Equal(ResolverOutcome.Execute, afterUnaccepted.Outcome);
        Assert.Equal("blizzard-iii", afterUnaccepted.Intent.ActionKey.Value);

        // 受理证据：冷却已启动（5000ms 冷却、已过 100ms）→ 待确认宽限压制 AF3 的合法 GCD。
        static ActionStateSnapshot AcceptedTranspose(ActionStateSnapshot state) => state.ActionKey.Value == "transpose"
            ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 4_900 }
            : BlockManafont(state);
        var acceptedNextFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            nowMs: 5_100, statuses: [new(1, 167, 1, 9_900, 1)],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: AcceptedTranspose);
        frozen.Update?.Invoke(acceptedNextFrame, lifecycleCtx);
        var duringGrace = frozen.ResolverHandlers["Gcd:blackmage-gcd"](acceptedNextFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, duringGrace.Outcome);

        // 超时回滚：冷却已过 1400ms（超过 1200ms 宽限）仍未观测到量谱翻转 → 释放宽限，恢复决策。
        var timeoutNextFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            nowMs: 6_500, statuses: [new(1, 167, 1, 8_500, 1)],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: state => state.ActionKey.Value == "transpose"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 3_600 }
                : BlockManafont(state));
        frozen.Update?.Invoke(timeoutNextFrame, lifecycleCtx);
        var afterTimeout = frozen.ResolverHandlers["Gcd:blackmage-gcd"](timeoutNextFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, afterTimeout.Outcome);
        Assert.Equal("blizzard-iii", afterTimeout.Intent.ActionKey.Value);
    }

    [Fact]
    public void StarSpiritEntryUsesTriplecastWhenSwiftcastIsUnavailable()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        static ActionStateSnapshot Override(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "manafont" => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 60_000 },
            "swiftcast" => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 20_000 },
            _ => state
        };

        var tailFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: Override);
        frozen.Update?.Invoke(tailFrame, lifecycleCtx);
        var triplecast = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](tailFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, triplecast.Outcome);
        Assert.Equal("triplecast", triplecast.Intent.ActionKey.Value);

        var pendingFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            nowMs: 5_050, statuses: [new(1, 1211, 1, 15_000, 3)],
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: Override);
        frozen.Update?.Invoke(pendingFrame, lifecycleCtx);
        var transpose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](pendingFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transpose.Outcome);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);

        var iceFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 15_000, false, true, false, true),
            mp: 0, inCombat: true, nowMs: 5_150,
            statuses: [new(1, 1211, 1, 15_000, 3)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: Override);
        frozen.Update?.Invoke(iceFrame, lifecycleCtx);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](iceFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("blizzard-iii", gcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void FireTailWithoutInstantSourcesHardcastsBlizzardIIIInAstralFire()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        static ActionStateSnapshot Override(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "manafont" => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 60_000 },
            "swiftcast" => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 20_000 },
            "triplecast" => state with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, MaximumCharges = 2, CooldownRemainingMs = 30_000 },
            _ => state
        };

        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: true, actionOverride: Override);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var ogcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frame, resolverCtx);
        AssertNotAction(ogcd, "transpose");
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("blizzard-iii", gcd.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(4400u, "fire-iv")]
    [InlineData(2800u, "paradox")]
    public void Level90ParadoxWaitsUntilFirePhaseTail(uint mp, string expected)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, true, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, level: 90);
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal(expected, decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level90TriplecastSetupPreparesInstantDespairForStarSpirit()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var tailFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 1_200, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, level: 90, actionOverride: BlockManafont);
        frozen.Update?.Invoke(tailFrame, lifecycleCtx);
        var setup = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](tailFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, setup.Outcome);
        Assert.Equal("triplecast", setup.Intent.ActionKey.Value);

        var activeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 1_200, inCombat: true,
            nowMs: 5_100, statuses: [new(1, 1211, 1, 15_000, 3)],
            canSubmitGcd: true, canSubmitOgcd: false, level: 90, actionOverride: BlockManafont);
        frozen.Update?.Invoke(activeFrame, lifecycleCtx);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](activeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("despair", gcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level100PrecastsSwiftcastBeforeInstantDespairForInstantBlizzardIII()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var tailFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 1_200, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockManafont);
        frozen.Update?.Invoke(tailFrame, lifecycleCtx);
        var precast = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](tailFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, precast.Outcome);
        Assert.Equal("swiftcast", precast.Intent.ActionKey.Value);

        var activeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 1_200, inCombat: true,
            nowMs: 5_100, statuses: [new(1, 167, 1, 10_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: BlockManafont);
        frozen.Update?.Invoke(activeFrame, lifecycleCtx);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](activeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("despair", gcd.Intent.ActionKey.Value);

        var afterDespair = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            nowMs: 5_200, statuses: [new(1, 167, 1, 10_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockManafont);
        frozen.Update?.Invoke(afterDespair, lifecycleCtx);
        var transpose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](afterDespair, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transpose.Outcome);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);

        var iceFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 15_000, false, true, false, true),
            mp: 0, inCombat: true, nowMs: 5_300, statuses: [new(1, 167, 1, 10_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, actionOverride: BlockManafont);
        frozen.Update?.Invoke(iceFrame, lifecycleCtx);
        var blizzardIII = frozen.ResolverHandlers["Gcd:blackmage-gcd"](iceFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, blizzardIII.Outcome);
        Assert.Equal("blizzard-iii", blizzardIII.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level100PrecastsTriplecastWhenSwiftcastIsUnavailable()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        static ActionStateSnapshot Override(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "manafont" => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 60_000 },
            "swiftcast" => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 20_000 },
            _ => state
        };
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 1_200, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: Override);
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var decision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("triplecast", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level70StarSpiritSetupPrefersTriplecastOverSwiftcast()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var tailFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, level: 70, actionOverride: BlockManafont);
        frozen.Update?.Invoke(tailFrame, lifecycleCtx);
        var transpose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](tailFrame, resolverCtx);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);

        var pendingFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            nowMs: 5_050, canSubmitGcd: false, canSubmitOgcd: true, level: 70,
            actionOverride: state => state.ActionKey.Value == "transpose"
                // 受理证据：上一帧 Transpose Execute 获受理后冷却启动；仅此证据建立切态宽限。
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 4_950 }
                : BlockManafont(state));
        frozen.Update?.Invoke(pendingFrame, lifecycleCtx);
        var instant = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](pendingFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, instant.Outcome);
        Assert.Equal("triplecast", instant.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level70InstantFireIIIExitTransposesAndCastsFireIII()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var uiFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 3, 0, 3, 0, 15_000, false, true, false, true),
            mp: 10_000, inCombat: true,
            statuses: [new(1, 1211, 1, 15_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true, level: 70, actionOverride: BlockManafont);
        frozen.Update?.Invoke(uiFrame, lifecycleCtx);
        var transpose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](uiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transpose.Outcome);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);

        var afFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 15_000, false, false, true, true),
            mp: 10_000, inCombat: true, nowMs: 5_100,
            statuses: [new(1, 1211, 1, 15_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, level: 70, actionOverride: BlockManafont);
        frozen.Update?.Invoke(afFrame, lifecycleCtx);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](afFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("fire-iii", gcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level50IcePhaseUsesSwiftcastBlizzardIIIInPlaceOfBlizzard()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var uiGauge = new BlackMageGauge(0, 3, 0, 0, 0, 15_000, false, true, false, true);
        var uiFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 0, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, level: 50, actionOverride: BlockManafont);
        frozen.Update?.Invoke(uiFrame, lifecycleCtx);
        var swiftcast = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](uiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, swiftcast.Outcome);
        Assert.Equal("swiftcast", swiftcast.Intent.ActionKey.Value);

        var instantFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 0, inCombat: true,
            nowMs: 5_100, statuses: [new(1, 167, 1, 10_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, level: 50, actionOverride: BlockManafont);
        frozen.Update?.Invoke(instantFrame, lifecycleCtx);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](instantFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("blizzard-iii", gcd.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(35)]
    [InlineData(50)]
    [InlineData(58)]
    [InlineData(60)]
    [InlineData(65)]
    public void BelowTriplecastLevelDoesNotUseStarSpiritTranspose(byte level)
    {
        var attempts = Run(level, enemyCount: 1, duration: 60_000);
        Assert.DoesNotContain(attempts, a => a.ActualId == BlackMageActions.Transpose.CanonicalId);
    }

    [Fact]
    public void Level66SustainedCombatWeavesStarSpiritTriplecastCombo()
    {
        var attempts = Run(66, enemyCount: 1, duration: 120_000);
        var comboInstant = attempts.First(a => a.ActualId == BlackMageActions.Triplecast.CanonicalId
            && attempts.Any(t => t.ActualId == BlackMageActions.Transpose.CanonicalId
                && t.SubmittedAtMs < a.SubmittedAtMs && a.SubmittedAtMs - t.SubmittedAtMs <= 3_000)
            && attempts.Any(b => b.ActualId == BlackMageActions.BlizzardIII.CanonicalId
                && b.SubmittedAtMs > a.SubmittedAtMs && b.SubmittedAtMs - a.SubmittedAtMs <= 4_000));
        var comboBlizzardIII = attempts.First(a => a.ActualId == BlackMageActions.BlizzardIII.CanonicalId
            && a.SubmittedAtMs > comboInstant.SubmittedAtMs);
        var comboBlizzardIV = attempts.First(a => a.ActualId == BlackMageActions.BlizzardIV.CanonicalId
            && a.SubmittedAtMs > comboBlizzardIII.SubmittedAtMs
            && a.SubmittedAtMs - comboBlizzardIII.SubmittedAtMs <= 5_000);
        var exitTranspose = attempts.First(a => a.ActualId == BlackMageActions.Transpose.CanonicalId
            && a.SubmittedAtMs > comboBlizzardIV.SubmittedAtMs
            && a.SubmittedAtMs - comboBlizzardIV.SubmittedAtMs <= 6_000);
        Assert.Contains(attempts, a => a.ActualId == BlackMageActions.FireIII.CanonicalId
            && a.SubmittedAtMs > exitTranspose.SubmittedAtMs
            && a.SubmittedAtMs - exitTranspose.SubmittedAtMs <= 4_000);
    }

    [Fact]
    public void Level90SustainedCombatUsesTriplecastDespairIntoStarSpiritBlizzardIII()
    {
        var attempts = Run(90, enemyCount: 1, duration: 120_000);
        var setup = attempts.First(a => a.ActualId == BlackMageActions.Triplecast.CanonicalId
            && attempts.Any(p => p.ActualId == BlackMageActions.Paradox.CanonicalId
                && p.SubmittedAtMs < a.SubmittedAtMs && a.SubmittedAtMs - p.SubmittedAtMs <= 5_000)
            && attempts.Any(d => d.ActualId == BlackMageActions.Despair.CanonicalId
                && d.SubmittedAtMs > a.SubmittedAtMs && d.SubmittedAtMs - a.SubmittedAtMs <= 4_000));
        var blizzardIII = attempts.First(a => a.ActualId == BlackMageActions.BlizzardIII.CanonicalId
            && a.SubmittedAtMs > setup.SubmittedAtMs);
        Assert.Contains(attempts, a => a.ActualId == BlackMageActions.Transpose.CanonicalId
            && a.SubmittedAtMs > setup.SubmittedAtMs && a.SubmittedAtMs < blizzardIII.SubmittedAtMs
            && blizzardIII.SubmittedAtMs - a.SubmittedAtMs <= 4_000);
        Assert.Contains(attempts, a => a.ActualId == BlackMageActions.BlizzardIV.CanonicalId
            && a.SubmittedAtMs > blizzardIII.SubmittedAtMs
            && a.SubmittedAtMs - blizzardIII.SubmittedAtMs <= 5_000);
    }

    [Fact]
    public void UmbralIceThreeTransposesBeforeFirestarterFireIII()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(3, 3, 0, 3, 0, 15_000, false, true, false, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 10_000, inCombat: true,
            statuses: [new(1, 165, 1, 20_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("transpose", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void PrecombatDoesNotDoubleCastFireIIIAfterPrecast()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 29_000, false, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_000, inCombat: false,
            statuses: [new(1, 3870, 1, 25_000, 1)],
            targetInCombat: true);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("high-thunder", decision.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PullPreservesFreshAstralFireUntilCombatOrTimeout(bool entersCombat)
    {
        var frozen = LoadFrozenRotation();
        var lifecycle = new LifecycleContext(1, default);
        var resolver = new ResolverContext(1, default);
        var fire = new BlackMageGauge(0, 0, 3, 0, 0, 29_000, false, false, true, true);
        var idle = BuildResolverFrame(frozen.ActionCatalog, default, mp: 10_000, inCombat: false,
            nowMs: 4_950, targetInCombat: false);
        frozen.Update?.Invoke(idle, lifecycle);

        ResolverResult PullAt(long nowMs)
        {
            var frame = BuildResolverFrame(frozen.ActionCatalog, fire, mp: 8_000, inCombat: false,
                nowMs: nowMs, ogcdQueueOpen: true, targetInCombat: false);
            frozen.Update?.Invoke(frame, lifecycle);
            return frozen.ResolverHandlers["Pull:blackmage-pull"](frame, resolver);
        }

        Assert.Equal(ResolverOutcome.NoDecision, PullAt(5_000).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, PullAt(6_370).Outcome);
        if (entersCombat)
        {
            var combat = BuildResolverFrame(frozen.ActionCatalog, fire, mp: 8_000, inCombat: true,
                nowMs: 6_400, statuses: [new(1, 3870, 1, 28_000, 1)]);
            frozen.Update?.Invoke(combat, lifecycle);
            Assert.Equal("high-thunder", frozen.ResolverHandlers["Gcd:blackmage-gcd"](combat, resolver).Intent.ActionKey.Value);
        }

        Assert.Equal("transpose", PullAt(entersCombat ? 6_500 : 7_100).Intent.ActionKey.Value);
    }

    [Fact]
    public void OutOfCombatPullTransposesAndUmbralSoulsToFullIceThenStops()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var afGauge = new BlackMageGauge(0, 0, 3, 0, 6, 15_000, false, false, true, true);
        var afFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 0, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true);
        Assert.True(afFrame.ExecutionWindow.CanSubmitIdleOgcd);
        Assert.False(afFrame.ExecutionWindow.CanSubmitOgcd);
        frozen.Update?.Invoke(afFrame, lifecycleCtx);

        var transpose = frozen.ResolverHandlers["Pull:blackmage-pull"](afFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transpose.Outcome);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);
        Assert.True(transpose.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        var partialIceGauge = new BlackMageGauge(0, 1, 0, 0, 0, 15_000, false, true, false, true);
        var partialIceFrame = BuildResolverFrame(frozen.ActionCatalog, partialIceGauge, mp: 5_000, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(partialIceFrame, lifecycleCtx);

        var umbralSoul = frozen.ResolverHandlers["Pull:blackmage-pull"](partialIceFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, umbralSoul.Outcome);
        Assert.Equal("umbral-soul", umbralSoul.Intent.ActionKey.Value);

        var fullIceGauge = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, false, true, false, true);
        var fullIceFrame = BuildResolverFrame(frozen.ActionCatalog, fullIceGauge, mp: 10_000, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(fullIceFrame, lifecycleCtx);

        var done = frozen.ResolverHandlers["Pull:blackmage-pull"](fullIceFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, done.Outcome);
    }

    [Fact]
    public void OutOfCombatPullDoesNothingWhenDutyCompleteOrDisabled()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        var completeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: true, dutyState: DutyState.Complete);
        frozen.Update?.Invoke(completeFrame, lifecycleCtx);
        var completeDecision = frozen.ResolverHandlers["Pull:blackmage-pull"](completeFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.NoDecision, completeDecision.Outcome);

        var activeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: true);
        frozen.Update?.Invoke(activeFrame, lifecycleCtx);
        var activeDecision = frozen.ResolverHandlers["Pull:blackmage-pull"](activeFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, activeDecision.Outcome);
    }

    [Fact]
    public void PrecombatEngagesFromUmbralIceAndUsesAoeThunderOnPack()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, true, true, false, true);

        var singleFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 10_000, inCombat: false,
            targetInCombat: true);
        frozen.Update?.Invoke(singleFrame, lifecycleCtx);
        var singleDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](singleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, singleDecision.Outcome);
        Assert.Equal("paradox", singleDecision.Intent.ActionKey.Value);

        var packFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 10_000, inCombat: false,
            statuses: [new(1, 3870, 1, 25_000, 1)],
            targetInCombat: true,
            entities: BuildHostilePack(3, inCombat: true));
        frozen.Update?.Invoke(packFrame, lifecycleCtx);
        var packDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](packFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, packDecision.Outcome);
        Assert.Equal("high-thunder-ii", packDecision.Intent.ActionKey.Value);
        Assert.Equal(36987u, frozen.ActionCatalog.Entries.Single(e => e.Key == packDecision.Intent.ActionKey).CanonicalId);
    }

    [Fact]
    public void SingleThunderNotDeferredByUntargetableCutsceneOrNonHostileNpc()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, true, true, false, true);
        var target = new EntitySnapshot(
            10, 1001, CombatEntityCategory.Hostile, new Vector3(10, 0, 0), 1.0f, 0f,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: 100_000, MaxHp: 100_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: 1, IsDummy: false)
        {
            IsBoss = false,
            ObjectKind = EntityObjectKind.BattleNpc
        };
        var cutsceneNullHostile = new EntitySnapshot(
            11, 1002, CombatEntityCategory.Hostile, new Vector3(12, 0, 0), 1.0f, 0f,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsTargetable: false, IsHostile: null, IsDead: false, InCombat: false,
            CurrentHp: 100_000, MaxHp: 100_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: null, IsDummy: false)
        {
            IsBoss = false,
            ObjectKind = EntityObjectKind.BattleNpc
        };
        var nonHostileCategory = new EntitySnapshot(
            12, 1003, CombatEntityCategory.Friendly, new Vector3(12, 0, 0), 1.0f, 0f,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsTargetable: false, IsHostile: true, IsDead: false, InCombat: false,
            CurrentHp: 100_000, MaxHp: 100_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: null, IsDummy: false)
        {
            IsBoss = false,
            ObjectKind = EntityObjectKind.BattleNpc
        };
        var incomingHostile = new EntitySnapshot(
            13, 1004, CombatEntityCategory.Hostile, new Vector3(12, 0, 0), 1.0f, 0f,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsTargetable: false, IsHostile: true, IsDead: false, InCombat: false,
            CurrentHp: 100_000, MaxHp: 100_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: null, IsDummy: false)
        {
            IsBoss = false,
            ObjectKind = EntityObjectKind.BattleNpc
        };

        // IsHostile == null 与非 Hostile 类别的不可选中演出 NPC 不得阻塞单体高闪雷。
        var neutralFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 10_000, inCombat: true,
            nowMs: 5_000,
            statuses: [new(1, 3870, 1, 25_000, 1)],
            targetInCombat: true,
            isDungeon: true, inBossBattle: false,
            entities: [target, cutsceneNullHostile, nonHostileCategory]);
        frozen.Update?.Invoke(neutralFrame, lifecycleCtx);
        var neutralDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](neutralFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, neutralDecision.Outcome);
        Assert.Equal("high-thunder", neutralDecision.Intent.ActionKey.Value);

        // 真正敌对（Category == Hostile && IsHostile == true）的即将进场小怪仍正常推迟单体高闪雷。
        var incomingFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 10_000, inCombat: true,
            nowMs: 5_000,
            statuses: [new(1, 3870, 1, 25_000, 1)],
            targetInCombat: true,
            isDungeon: true, inBossBattle: false,
            entities: [target, incomingHostile]);
        frozen.Update?.Invoke(incomingFrame, lifecycleCtx);
        var incomingDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](incomingFrame, resolverCtx);
        Assert.NotEqual("high-thunder", incomingDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void AoeUmbralIceTransposesDirectlyIntoFlareWithoutHighFireIIOrStationaryParadox()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var pack = BuildHostilePack(3, inCombat: true);
        var uiGauge = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, true, true, false, true);

        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 10_000, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack);
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcdDecision.Outcome);

        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 10_000, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, entities: pack);
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdDecision.Outcome);
        Assert.Equal("transpose", ogcdDecision.Intent.ActionKey.Value);
        Assert.True(ogcdDecision.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        var idleFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 10_000, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: pack);
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        var idleDecision = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](idleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, idleDecision.Outcome);
        Assert.Equal("transpose", idleDecision.Intent.ActionKey.Value);
        Assert.True(idleDecision.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        var afGauge = new BlackMageGauge(0, 0, 3, 3, 0, 15_000, false, false, true, true);
        var afFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack);
        frozen.Update?.Invoke(afFrame, lifecycleCtx);
        var afDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](afFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, afDecision.Outcome);
        Assert.Equal("flare", afDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void AoeFlareStarTransposesToUmbralIceAndCastsFreezeInsteadOfHighBlizzardII()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var pack = BuildHostilePack(3, inCombat: true);
        static ActionStateSnapshot ManafontOnCooldown(ActionStateSnapshot state) =>
            state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000, CooldownDurationMs = 100_000, CurrentCharges = 0 }
                : state;
        static ActionStateSnapshot TransposeAndManafontOnCooldown(ActionStateSnapshot state) =>
            state.ActionKey.Value == "transpose"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_600, CooldownDurationMs = 5_000, CurrentCharges = 0 }
                : ManafontOnCooldown(state);

        // 1. AF3 空蓝且无星极魂、魔泉冷却中、星灵移位就绪 -> 不读高冰冻，GCD 返回 NoDecision，oGCD 与 GCD 尾段 Always 立即返回 transpose。
        var afEmptyGauge = new BlackMageGauge(0, 0, 3, 0, 0, 20_000, false, false, true, true);
        var gcdAfFrame = BuildResolverFrame(frozen.ActionCatalog, afEmptyGauge, mp: 0, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack, actionOverride: ManafontOnCooldown);
        frozen.Update?.Invoke(gcdAfFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdAfFrame, resolverCtx).Outcome);

        var ogcdAfFrame = BuildResolverFrame(frozen.ActionCatalog, afEmptyGauge, mp: 0, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, entities: pack, actionOverride: ManafontOnCooldown);
        frozen.Update?.Invoke(ogcdAfFrame, lifecycleCtx);
        var ogcdTranspose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdAfFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdTranspose.Outcome);
        Assert.Equal("transpose", ogcdTranspose.Intent.ActionKey.Value);
        Assert.True(ogcdTranspose.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        var tailAfFrame = gcdAfFrame with
        {
            ExecutionWindow = gcdAfFrame.ExecutionWindow with
            {
                GcdRemainingMs = 350,
                GcdQueueOpenMs = 500,
                OgcdQueueOpen = true,
                CanSubmitOgcd = false,
                SubmittedReservations = 0
            }
        };
        frozen.Update?.Invoke(tailAfFrame, lifecycleCtx);
        var tailTranspose = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](tailAfFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tailTranspose.Outcome);
        Assert.Equal("transpose", tailTranspose.Intent.ActionKey.Value);
        Assert.True(tailTranspose.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
        Assert.True(tailTranspose.Intent.OgcdWeavePolicy == OgcdWeavePolicy.AllowGcdTail);

        // 2. 进入 UI1、MP=0、UH=0 -> 直接打玄冰（freeze），不读高冰冻。
        var ui1EmptyGauge = new BlackMageGauge(0, 1, 0, 0, 0, 20_000, false, true, false, true);
        var ui1Frame = BuildResolverFrame(frozen.ActionCatalog, ui1EmptyGauge, mp: 0, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack, actionOverride: TransposeAndManafontOnCooldown);
        frozen.Update?.Invoke(ui1Frame, lifecycleCtx);
        var freezeRes = frozen.ResolverHandlers["Gcd:blackmage-gcd"](ui1Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, freezeRes.Outcome);
        Assert.Equal("freeze", freezeRes.Intent.ActionKey.Value);

        // 3. 玄冰后 UI1、MP=2500、UH=3、星灵移位冷却中 -> 使用瞬发填充或玄冰，绝不打高冰冻/高烈炎。
        var ui1ReadyPolyGauge = new BlackMageGauge(1, 1, 0, 3, 0, 20_000, true, true, false, true);
        var ui1PolyFrame = BuildResolverFrame(frozen.ActionCatalog, ui1ReadyPolyGauge, mp: 2_500, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack, actionOverride: TransposeAndManafontOnCooldown);
        frozen.Update?.Invoke(ui1PolyFrame, lifecycleCtx);
        var polyFiller = frozen.ResolverHandlers["Gcd:blackmage-gcd"](ui1PolyFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, polyFiller.Outcome);
        Assert.Equal("foul", polyFiller.Intent.ActionKey.Value);

        var ui1ReadyNoFillerGauge = new BlackMageGauge(0, 1, 0, 3, 0, 20_000, false, true, false, true);
        var ui1NoFillerFrame = BuildResolverFrame(frozen.ActionCatalog, ui1ReadyNoFillerGauge, mp: 2_500, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack, actionOverride: TransposeAndManafontOnCooldown);
        frozen.Update?.Invoke(ui1NoFillerFrame, lifecycleCtx);
        var freezeFiller = frozen.ResolverHandlers["Gcd:blackmage-gcd"](ui1NoFillerFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, freezeFiller.Outcome);
        Assert.Equal("freeze", freezeFiller.Intent.ActionKey.Value);

        // 4. 星灵移位就绪时，GCD 返回 NoDecision，尾段 Always 立即返回 transpose。
        var ui1ReadyFrame = BuildResolverFrame(frozen.ActionCatalog, ui1ReadyNoFillerGauge, mp: 2_500, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack, actionOverride: ManafontOnCooldown);
        ui1ReadyFrame = ui1ReadyFrame with
        {
            ExecutionWindow = ui1ReadyFrame.ExecutionWindow with
            {
                GcdRemainingMs = 350,
                GcdQueueOpenMs = 500,
                OgcdQueueOpen = true,
                CanSubmitOgcd = false,
                SubmittedReservations = 0
            }
        };
        frozen.Update?.Invoke(ui1ReadyFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](ui1ReadyFrame, resolverCtx).Outcome);
        var exitTranspose = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](ui1ReadyFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, exitTranspose.Outcome);
        Assert.Equal("transpose", exitTranspose.Intent.ActionKey.Value);
        Assert.True(exitTranspose.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    [Fact]
    public void Cleave2AndEdgeTargetTransposeToFreezeInsteadOfCastingBlizzardIII()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        static ActionStateSnapshot ManafontOnCooldown(ActionStateSnapshot state) =>
            state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000, CooldownDurationMs = 100_000, CurrentCharges = 0 }
                : state;
        static ActionStateSnapshot TransposeAndManafontOnCooldown(ActionStateSnapshot state) =>
            state.ActionKey.Value == "transpose"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 2_600, CooldownDurationMs = 5_000, CurrentCharges = 0 }
                : ManafontOnCooldown(state);

        // 1. 2 目标顺劈火末空蓝（AF3, MP=0, AS=0）-> 星灵移位进 UI1 打玄冰，绝不读单体冰封。
        var pack2 = BuildHostilePack(2, inCombat: true);
        var afEmptyGauge = new BlackMageGauge(0, 0, 3, 0, 0, 20_000, false, false, true, true);
        var gcdAf2 = BuildResolverFrame(frozen.ActionCatalog, afEmptyGauge, mp: 0, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack2, actionOverride: ManafontOnCooldown);
        frozen.Update?.Invoke(gcdAf2, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdAf2, resolverCtx).Outcome);

        var ogcdAf2 = BuildResolverFrame(frozen.ActionCatalog, afEmptyGauge, mp: 0, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, entities: pack2, actionOverride: ManafontOnCooldown);
        frozen.Update?.Invoke(ogcdAf2, lifecycleCtx);
        var ogcdRes2 = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdAf2, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdRes2.Outcome);
        Assert.Equal("transpose", ogcdRes2.Intent.ActionKey.Value);

        // 2 目标 UI1 空蓝 -> 直接打玄冰（freeze），不掉进 SingleIce 读冰封/冰澈。
        var ui1EmptyGauge = new BlackMageGauge(0, 1, 0, 0, 0, 20_000, false, true, false, true);
        var ui1Frame2 = BuildResolverFrame(frozen.ActionCatalog, ui1EmptyGauge, mp: 0, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack2, actionOverride: TransposeAndManafontOnCooldown);
        frozen.Update?.Invoke(ui1Frame2, lifecycleCtx);
        var freeze2 = frozen.ResolverHandlers["Gcd:blackmage-gcd"](ui1Frame2, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, freeze2.Outcome);
        Assert.Equal("freeze", freeze2.Intent.ActionKey.Value);

        // 2 目标 UI1 满心（MP=2500, UH=3）-> 星灵移位就绪时 GCD 让位，尾段 Always 立即插星灵回火打双核爆 + 耀星。
        var ui1ReadyGauge = new BlackMageGauge(0, 1, 0, 3, 0, 20_000, false, true, false, true);
        var ui1ReadyTail2 = BuildResolverFrame(frozen.ActionCatalog, ui1ReadyGauge, mp: 2_500, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: pack2, actionOverride: ManafontOnCooldown);
        ui1ReadyTail2 = ui1ReadyTail2 with
        {
            ExecutionWindow = ui1ReadyTail2.ExecutionWindow with
            {
                GcdRemainingMs = 350,
                GcdQueueOpenMs = 500,
                OgcdQueueOpen = true,
                CanSubmitOgcd = false,
                SubmittedReservations = 0
            }
        };
        frozen.Update?.Invoke(ui1ReadyTail2, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](ui1ReadyTail2, resolverCtx).Outcome);
        var exit2 = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](ui1ReadyTail2, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, exit2.Outcome);
        Assert.Equal("transpose", exit2.Intent.ActionKey.Value);
        Assert.Equal(OgcdWeavePolicy.AllowGcdTail, exit2.Intent.OgcdWeavePolicy);

        // 2. 边缘目标（CircleHits == 1，但 10m 内另有两只扎堆的可达小怪）火末空蓝 -> 仍走星灵进冰，绝不落入 SingleFire 读冰封。
        EntitySnapshot edge = new(
            10, 1001, CombatEntityCategory.Hostile, new Vector3(10, 0, 0), 1.0f, 0f,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: 100_000, MaxHp: 100_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: 1, IsDummy: false)
        { IsBoss = false, ObjectKind = EntityObjectKind.BattleNpc };
        EntitySnapshot clusterA = edge with { ObjectId = 11, DataId = 1002, PositionYalms = new Vector3(18, 0, 0) };
        EntitySnapshot clusterB = edge with { ObjectId = 12, DataId = 1003, PositionYalms = new Vector3(20, 0, 0) };
        EntitySnapshot[] spreadPack = [edge, clusterA, clusterB];

        var edgeGcd = BuildResolverFrame(frozen.ActionCatalog, afEmptyGauge, mp: 0, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, entities: spreadPack, actionOverride: ManafontOnCooldown);
        frozen.Update?.Invoke(edgeGcd, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](edgeGcd, resolverCtx).Outcome);

        var edgeOgcd = BuildResolverFrame(frozen.ActionCatalog, afEmptyGauge, mp: 0, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, entities: spreadPack, actionOverride: ManafontOnCooldown);
        frozen.Update?.Invoke(edgeOgcd, lifecycleCtx);
        var edgeTranspose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](edgeOgcd, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, edgeTranspose.Outcome);
        Assert.Equal("transpose", edgeTranspose.Intent.ActionKey.Value);
    }

    [Fact]
    public void AoeFreezeTransposesInsideGcdTailWindowInsteadOfWaitingForZeroGcd()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var pack = BuildHostilePack(3, inCombat: true);
        var ui1ReadyGauge = new BlackMageGauge(0, 1, 0, 3, 0, 20_000, false, true, false, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, ui1ReadyGauge, mp: 2_500, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: pack);
        frame = frame with
        {
            ExecutionWindow = frame.ExecutionWindow with
            {
                GcdDurationMs = 2_380,
                GcdRemainingMs = 350,
                GcdQueueOpenMs = 500,
                AnimationLockRemainingMs = 0,
                WeavesThatFit = 0,
                AllowedWeaves = 0,
                RemainingWeaveCapacity = 0,
                SubmittedReservations = 0,
                CanSubmitGcd = true,
                OgcdQueueOpen = true,
                CanSubmitOgcd = false,
                SecondHalfOpen = true,
                ClosedForCycle = false
            }
        };

        frozen.Update?.Invoke(frame, lifecycleCtx);
        var tailRes = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tailRes.Outcome);
        Assert.Equal("transpose", tailRes.Intent.ActionKey.Value);
        Assert.True(tailRes.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        // 超过排队窗或存在回包栅栏时，Always 尾段入口不抢发。
        var outsideQueue = frame with { ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 700 } };
        frozen.Update?.Invoke(outsideQueue, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](outsideQueue, resolverCtx).Outcome);

        var ackPending = frame with { ExecutionWindow = frame.ExecutionWindow with { ServerAckPending = true } };
        frozen.Update?.Invoke(ackPending, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](ackPending, resolverCtx).Outcome);
    }

    [Fact]
    public void MultiTargetThunderPrefersClusterHighThunderIIOverSingleTargetHighThunder()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var thunderhead = new[] { new StatusSnapshot(1, 3870, 1, 25_000, 1) };
        var afGauge = new BlackMageGauge(0, 0, 3, 3, 0, 20_000, false, false, true, true);

        // 情形 A：当前目标在边缘（CircleHits == 1），另外 2 只怪互距 <= 5m -> 直接对中心怪上高震雷。
        EntitySnapshot[] edgeAndCluster =
        [
            new(10, 1, CombatEntityCategory.Hostile, new Vector3(-6f, 0, 8f), 0.5f, 0f, false, false, null, null, true, true, false, true, 1_500_000, 1_500_000, 0, 0, null),
            new(11, 1, CombatEntityCategory.Hostile, new Vector3(2f, 0, 8f), 0.5f, 0f, false, false, null, null, true, true, false, true, 1_500_000, 1_500_000, 0, 0, null),
            new(12, 1, CombatEntityCategory.Hostile, new Vector3(5f, 0, 8f), 0.5f, 0f, false, false, null, null, true, true, false, true, 1_500_000, 1_500_000, 0, 0, null),
        ];
        var edgeFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 5_000, statuses: thunderhead, isDungeon: true, entities: edgeAndCluster);
        frozen.Update?.Invoke(edgeFrame, lifecycleCtx);
        var clusterRes = frozen.ResolverHandlers["Gcd:blackmage-gcd"](edgeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, clusterRes.Outcome);
        Assert.Equal("high-thunder-ii", clusterRes.Intent.ActionKey.Value);
        Assert.Equal(ActionTargetKind.ObjectId, clusterRes.Intent.Target.Kind);
        Assert.True(clusterRes.Intent.Target.Value is 11UL or 12UL);

        // 情形 B：4 人本同波 3 只小怪中 1 只刚变可选中、另 2 只在 12m 内尚不可选中 -> 暂缓单体高闪雷；
        // 等另 2 只均变可选中后立即打出高震雷。
        EntitySnapshot[] staggeredSpawning =
        [
            new(20, 1, CombatEntityCategory.Hostile, new Vector3(0f, 0, 8f), 0.5f, 0f, false, false, null, null, true, true, false, true, 1_500_000, 1_500_000, 0, 0, null),
            new(21, 1, CombatEntityCategory.Hostile, new Vector3(3f, 0, 8f), 0.5f, 0f, false, false, null, null, false, true, false, false, 1_500_000, 1_500_000, 0, 0, null) { ObjectKind = EntityObjectKind.BattleNpc },
            new(22, 1, CombatEntityCategory.Hostile, new Vector3(4f, 0, 8f), 0.5f, 0f, false, false, null, null, false, true, false, false, 1_500_000, 1_500_000, 0, 0, null) { ObjectKind = EntityObjectKind.BattleNpc },
        ];
        var staggeredFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 5_000, statuses: thunderhead, isDungeon: true, entities: staggeredSpawning);
        frozen.Update?.Invoke(staggeredFrame, lifecycleCtx);
        var staggeredRes = frozen.ResolverHandlers["Gcd:blackmage-gcd"](staggeredFrame, resolverCtx);
        AssertNotAction(staggeredRes, "high-thunder");

        EntitySnapshot[] allTargetable =
        [
            staggeredSpawning[0],
            staggeredSpawning[1] with { IsTargetable = true, InCombat = true },
            staggeredSpawning[2] with { IsTargetable = true, InCombat = true },
        ];
        var readyPackFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 5_500, statuses: thunderhead, isDungeon: true, entities: allTargetable);
        frozen.Update?.Invoke(readyPackFrame, lifecycleCtx);
        var readyPackRes = frozen.ResolverHandlers["Gcd:blackmage-gcd"](readyPackFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, readyPackRes.Outcome);
        Assert.Equal("high-thunder-ii", readyPackRes.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashDyingPackHoldsManafontLeyLinesTriplecastSwiftcastAndThunder()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);
        static ActionStateSnapshot TwoChargeLeyLines(ActionStateSnapshot state) => state.ActionKey.Value == "ley-lines"
            ? state with { CurrentCharges = 2, MaximumCharges = 2 }
            : state;

        var afZeroMpGauge = new BlackMageGauge(3, 0, 3, 0, 0, 15_000, false, false, true, true);
        var settleFrame = BuildResolverFrame(frozen.ActionCatalog, afZeroMpGauge, mp: 0, inCombat: true,
            nowMs: 1_000, canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: false,
            entities: dyingPack, actionOverride: TwoChargeLeyLines);
        frozen.Update?.Invoke(settleFrame, lifecycleCtx);

        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, afZeroMpGauge, mp: 0, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: false,
            entities: dyingPack, actionOverride: TwoChargeLeyLines);
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdFrame, resolverCtx);
        if (ogcdDecision.Outcome == ResolverOutcome.Execute)
        {
            Assert.DoesNotContain(ogcdDecision.Intent.ActionKey.Value,
                new[] { "manafont", "ley-lines", "triplecast", "swiftcast" });
        }

        var afMpGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, afMpGauge, mp: 8_000, inCombat: true,
            nowMs: 5_000, statuses: [new(1, 3870, 1, 25_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, isDungeon: true, inBossBattle: false,
            entities: dyingPack);
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.DoesNotContain(gcdDecision.Intent.ActionKey.Value, new[] { "high-thunder", "high-thunder-ii" });
    }

    [Theory]
    [InlineData(40, 100, 16f, true, false)] // 圈外满血怪不能让残血怪群达标。
    [InlineData(50, 10, 16f, true, true)]   // 圈外残血怪也不能压低当前怪群的均血。
    [InlineData(40, 100, 5.5f, true, true)] // 碰撞箱与圆周相切，应计入。
    [InlineData(40, 100, 5.6f, true, false)]
    [InlineData(40, 100, 3f, false, false)] // 未进战的旁怪不计入。
    [InlineData(45, 45, 3f, true, true)]
    [InlineData(44, 44, 3f, true, false)]
    public void DungeonTrashLeyLinesUsesHealthOfCurrentSplashGroup(
        int localHp, int otherHp, float offset, bool engaged, bool shouldPlace)
    {
        var frozen = LoadFrozenRotation();
        var pack = BuildHostilePack(4, inCombat: true, hp: (uint)localHp, maxHp: 100);
        pack[3] = pack[3] with { PositionYalms = new Vector3(offset, 0, 5), CurrentHp = (uint)otherHp, InCombat = engaged };
        var gauge = new BlackMageGauge(3, 0, 3, 0, 0, 15_000, false, false, true, true);
        CombatFrame Frame(long now) => BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 10_000, inCombat: true,
            nowMs: now, canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, entities: pack,
            actionOverride: s => s.ActionKey.Value == "ley-lines"
                ? s with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 } : s);

        var lifecycle = new LifecycleContext(1, default);
        frozen.Update?.Invoke(Frame(2_000), lifecycle);
        var settled = Frame(3_500);
        frozen.Update?.Invoke(settled, lifecycle);
        var result = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](settled, new ResolverContext(1, default));
        Assert.Equal(shouldPlace, result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey.Value == "ley-lines");
    }

    [Fact]
    public void DungeonTrashLeyLinesRequiresSettledStationaryAndReservesChargeForBoss()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var healthyPack = BuildHostilePack(3, inCombat: true, hp: 100_000, maxHp: 100_000);
        var afGauge = new BlackMageGauge(3, 0, 3, 0, 0, 15_000, false, false, true, true);

        static ActionStateSnapshot LeyLinesCharges(ActionStateSnapshot state, byte charges, long nextChargeMs = 0) =>
            state.ActionKey.Value == "ley-lines"
                ? state with { CurrentCharges = charges, MaximumCharges = 2, NextChargeRemainingMs = nextChargeMs }
                : state;

        var movingFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 1_000, canSubmitGcd: false, canSubmitOgcd: true, moving: true, isDungeon: true,
            entities: healthyPack, actionOverride: s => LeyLinesCharges(s, 2));
        frozen.Update?.Invoke(movingFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](movingFrame, resolverCtx), "ley-lines");

        var stopStartFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 2_000, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true,
            entities: healthyPack, actionOverride: s => LeyLinesCharges(s, 2));
        frozen.Update?.Invoke(stopStartFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](stopStartFrame, resolverCtx), "ley-lines");

        var shortStationaryFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 3_000, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true,
            entities: healthyPack, actionOverride: s => LeyLinesCharges(s, 2));
        frozen.Update?.Invoke(shortStationaryFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](shortStationaryFrame, resolverCtx), "ley-lines");

        var settledFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 3_500, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true,
            entities: healthyPack, actionOverride: s => LeyLinesCharges(s, 2));
        frozen.Update?.Invoke(settledFrame, lifecycleCtx);
        var settledDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](settledFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, settledDecision.Outcome);
        Assert.Equal("ley-lines", settledDecision.Intent.ActionKey.Value);

        var oneChargeTrashFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 3_500, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true,
            entities: healthyPack, actionOverride: s => LeyLinesCharges(s, 1, 60_000));
        frozen.Update?.Invoke(oneChargeTrashFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](oneChargeTrashFrame, resolverCtx), "ley-lines");

        var bossTarget = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 1_000_000, 1_000_000, 0, 0, null, IsDummy: false)
            { IsBoss = true }
        };
        var bossFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 3_500, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true, inBossBattle: true,
            entities: bossTarget, actionOverride: s => LeyLinesCharges(s, 1, 60_000));
        frozen.Update?.Invoke(bossFrame, lifecycleCtx);
        var bossDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](bossFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, bossDecision.Outcome);
        Assert.Equal("ley-lines", bossDecision.Intent.ActionKey.Value);

        var bossZeroMpFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 0, inCombat: true,
            nowMs: 3_500, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true, inBossBattle: true,
            entities: bossTarget, actionOverride: s => s.ActionKey.Value == "manafont"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 }
                : LeyLinesCharges(s, 2));
        frozen.Update?.Invoke(bossZeroMpFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](bossZeroMpFrame, resolverCtx), "ley-lines");
    }

    [Fact]
    public void Level100NeverFallsBackToLevel1Blizzard()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true,
            actionOverride: state => state.ActionKey.Value is "manafont" or "blizzard-iii"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 50_000 }
                : state);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, decision.Outcome);
        AssertNotAction(decision, "blizzard");
    }

    [Fact]
    public void MovementAtZeroMpInAstralFireDoesNotSpendFirestarter()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 0, inCombat: true, moving: true,
            statuses: [new(1, 165, 1, 20_000, 1)],
            actionOverride: state => state.ActionKey.Value is "blizzard-iii" or "fire-iv" or "fire"
                ? state with { CastTimeMs = 2_000 }
                : state);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        AssertNotAction(decision, "fire-iii");
    }

    [Fact]
    public void MovementInIncompleteUmbralIceDoesNotExitEarlyWithFirestarter()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 2, 0, 1, 0, 15_000, false, true, false, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 5_000, inCombat: true, moving: true,
            statuses: [new(1, 165, 1, 20_000, 1)],
            actionOverride: state => state.ActionKey.Value is "blizzard-iv" or "blizzard-iii" or "fire-iv"
                ? state with { CastTimeMs = 2_000 }
                : state);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("umbral-soul", decision.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void MovementWithReadyInstantDoesNotPanicCastTriplecast(byte polyglotStacks, bool hasThunderhead)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(polyglotStacks, 0, 3, 0, 0, 15_000, false, false, true, true);
        StatusSnapshot[]? statuses = hasThunderhead ? [new(1, 3870, 1, 25_000, 1)] : null;
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_000, inCombat: true,
            statuses: statuses, canSubmitGcd: false, canSubmitOgcd: true, moving: true,
            actionOverride: state => state with
            {
                CastTimeMs = state.ActionKey.Value is "xenoglossy" or "foul" or "high-thunder" or "high-thunder-ii" ? 0 : 2_000
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frame, resolverCtx);
        AssertNotAction(decision, "triplecast");
        AssertNotAction(decision, "swiftcast");
    }

    [Fact]
    public void PolyglotThreeStacksWithLongTimerDoesNotDumpOutsideRaidBuff()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(3, 0, 3, 0, 0, 20_000, false, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_000, inCombat: true,
            combatElapsedMs: 60_000,
            actionOverride: state => state.ActionKey.Value == "amplifier"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                : state);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("fire-iv", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void PullWindowOpenWithoutCountdownPullUnblocksOpeningAttack()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var noCountdownPullCtx = new ResolverContext(1, default);
        var emptyGauge = new BlackMageGauge(0, 0, 0, 0, 0, 0, false, false, false, false);
        var dummy = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, false, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"];

        var idleFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, mp: 10_000, inCombat: false, targetInCombat: false, entities: dummy);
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
        Assert.Equal("fire-iii", decision.Intent.ActionKey.Value);

        var zeroCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 0 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 0 }
        };
        frozen.Update?.Invoke(zeroCountdownFrame, lifecycleCtx);
        var zeroDecision = gcd(zeroCountdownFrame, noCountdownPullCtx);
        Assert.Equal(ResolverOutcome.Execute, zeroDecision.Outcome);
        Assert.Equal("fire-iii", zeroDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void SoloDummyPolyglotBurstHandlesHighEndBurstWindowAndCasualOwnBurst()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(2, 0, 3, 0, 0, 20_000, false, false, true, true);
        var dummy = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };
        var soloParty = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        static ActionStateSnapshot AmpOnCooldown(ActionStateSnapshot state) =>
            state.ActionKey.Value == "amplifier"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                : state;

        // 1. 高难单人木桩（HighEnd 模式与 7.0 木桩讨伐战 1191）：由 BurstWindowSnapshot 在双数分钟窗口放行通晓，非爆发窗口保持留层。
        var highEndBase = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_000, inCombat: true,
            combatElapsedMs: 12_000, entities: dummy, actionOverride: AmpOnCooldown) with
        {
            Party = soloParty
        };
        var highEndInBurst = highEndBase with
        {
            Encounter = highEndBase.Encounter with { DutyMode = CombatDutyMode.HighEnd }
        };
        frozen.Update?.Invoke(highEndInBurst, lifecycleCtx);
        Assert.Equal("xenoglossy", frozen.ResolverHandlers["Gcd:blackmage-gcd"](highEndInBurst, resolverCtx).Intent.ActionKey.Value);

        var stoneSkySeaInBurst = highEndBase with
        {
            Header = highEndBase.Header with { TerritoryId = 1191 },
            Encounter = highEndBase.Encounter with { DutyMode = CombatDutyMode.Auto }
        };
        frozen.Update?.Invoke(stoneSkySeaInBurst, lifecycleCtx);
        Assert.Equal("xenoglossy", frozen.ResolverHandlers["Gcd:blackmage-gcd"](stoneSkySeaInBurst, resolverCtx).Intent.ActionKey.Value);

        var highEndOutBurst = highEndInBurst with
        {
            Encounter = highEndInBurst.Encounter with { CombatElapsedMs = 60_000 }
        };
        frozen.Update?.Invoke(highEndOutBurst, lifecycleCtx);
        Assert.Equal("fire-iv", frozen.ResolverHandlers["Gcd:blackmage-gcd"](highEndOutBurst, resolverCtx).Intent.ActionKey.Value);

        // 2. 日常单人木桩：无团辅队友且非高难时，开场与黑魔纹内倾泻通晓，窗外保留。
        frozen.Enter?.Invoke(lifecycleCtx);
        var casualOpening = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_000, inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, entities: dummy) with
        {
            Encounter = highEndBase.Encounter with { IsHighEndDuty = false, DutyMode = CombatDutyMode.Auto, CombatElapsedMs = 5_000 },
            Party = soloParty
        };
        frozen.Update?.Invoke(casualOpening, lifecycleCtx);
        Assert.Equal("xenoglossy", frozen.ResolverHandlers["Gcd:blackmage-gcd"](casualOpening, resolverCtx).Intent.ActionKey.Value);

        var casualLeyLines = casualOpening with
        {
            Header = casualOpening.Header with { SampledAtMs = 45_000 },
            Encounter = casualOpening.Encounter with { CombatElapsedMs = 45_000 },
            Statuses = new StatusSnapshot[] { new(1, 737, 1, 20_000, 1) }
        };
        frozen.Update?.Invoke(casualLeyLines, lifecycleCtx);
        Assert.Equal("xenoglossy", frozen.ResolverHandlers["Gcd:blackmage-gcd"](casualLeyLines, resolverCtx).Intent.ActionKey.Value);

        var casualOutsideBurst = casualOpening with
        {
            Header = casualOpening.Header with { SampledAtMs = 70_000 },
            Encounter = casualOpening.Encounter with { CombatElapsedMs = 70_000 },
            ActionStates = highEndBase.ActionStates
        };
        frozen.Update?.Invoke(casualOutsideBurst, lifecycleCtx);
        Assert.Equal("fire-iv", frozen.ResolverHandlers["Gcd:blackmage-gcd"](casualOutsideBurst, resolverCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashDyingPackZeroMpHoldsManafontAndSwitchesToIceImmediately()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);
        var afZeroMpGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, afZeroMpGauge, mp: 0, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: false,
            entities: dyingPack);
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdFrame, resolverCtx);
        AssertNotAction(ogcdDecision, "manafont");
        Assert.Equal(ResolverOutcome.Execute, ogcdDecision.Outcome);
        Assert.Equal("transpose", ogcdDecision.Intent.ActionKey.Value);

        var gcdPackFrame = BuildResolverFrame(frozen.ActionCatalog, afZeroMpGauge, mp: 0, inCombat: true,
            nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false, isDungeon: true, inBossBattle: false,
            entities: dyingPack);
        frozen.Update?.Invoke(gcdPackFrame, lifecycleCtx);
        var gcdPackDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdPackFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcdPackDecision.Outcome);

        var dyingSingle = BuildHostilePack(1, inCombat: true, hp: 20_000, maxHp: 100_000);
        var gcdSingleFrame = BuildResolverFrame(frozen.ActionCatalog, afZeroMpGauge, mp: 0, inCombat: true,
            nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false, isDungeon: true, inBossBattle: false,
            entities: dyingSingle);
        frozen.Update?.Invoke(gcdSingleFrame, lifecycleCtx);
        var gcdSingleDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdSingleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdSingleDecision.Outcome);
        Assert.Equal("blizzard-iii", gcdSingleDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void UnreachableTargetAtRangeEdgeFallsBackToUmbralSoulAndRejectsAddle()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var uiGauge = new BlackMageGauge(0, 2, 0, 1, 0, 15_000, false, true, false, true);
        var rawFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 5_000, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false);
        var unreachableFrame = new ReachabilitySpyFrame(rawFrame, (_, _) => false);

        frozen.Update?.Invoke(unreachableFrame, lifecycleCtx);
        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](unreachableFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("umbral-soul", decision.Intent.ActionKey.Value);

        var addleCmd = frozen.CommandHandlers["mit.party.addle"](unreachableFrame, new NamedCommandContext(0, default));
        Assert.Equal(NamedCommandOutcome.Rejected, addleCmd.Outcome);
    }

    [Fact]
    public void TransposeGracePreventsOldUmbralIceAoeAndFirestarterFallbacksBeforeAstralFireLands()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var pack = BuildHostilePack(3, inCombat: true);
        var uiGauge = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, true, true, false, true);

        var aoePendingFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 10_000, inCombat: true,
            nowMs: 5_100, canSubmitGcd: true, canSubmitOgcd: false, entities: pack,
            actionOverride: state => state.ActionKey.Value == "transpose"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 4_900 }
                : state);
        frozen.Update?.Invoke(aoePendingFrame, lifecycleCtx);
        var aoeDuringGrace = frozen.ResolverHandlers["Gcd:blackmage-gcd"](aoePendingFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, aoeDuringGrace.Outcome);

        var afLandedFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 15_000, false, false, true, true),
            mp: 10_000, inCombat: true, nowMs: 5_200, canSubmitGcd: true, canSubmitOgcd: false, entities: pack);
        frozen.Update?.Invoke(afLandedFrame, lifecycleCtx);
        var afterAoeTranspose = frozen.ResolverHandlers["Gcd:blackmage-gcd"](afLandedFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, afterAoeTranspose.Outcome);
        Assert.Equal("flare", afterAoeTranspose.Intent.ActionKey.Value);

        var singlePendingFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 10_000, inCombat: true,
            nowMs: 6_100, statuses: [new(1, 165, 1, 20_000, 1)], canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: state => state.ActionKey.Value == "transpose"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = 4_900 }
                : state);
        frozen.Update?.Invoke(singlePendingFrame, lifecycleCtx);
        var singleDuringGrace = frozen.ResolverHandlers["Gcd:blackmage-gcd"](singlePendingFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, singleDuringGrace.Outcome);
        AssertNotAction(singleDuringGrace, "paradox");
        AssertNotAction(singleDuringGrace, "fire-iii");
    }

    [Theory]
    [InlineData(58, 1)]
    [InlineData(58, 2)]
    [InlineData(100, 1)]
    [InlineData(100, 2)]
    public void IncompleteUmbralIceWithFullHeartsAndFullMpUpgradesWithBlizzardIII(byte level, byte uiStacks)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, uiStacks, 0, 3, 0, 15_000, false, true, false, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 10_000, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, level: level);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("blizzard-iii", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void Level50InvincibleBossAllowsTransposeAndUmbralSoulWithoutDroppingTarget()
    {
        var attempts = Run(50, enemyCount: 1, duration: 22_300, dutyTargeting: true, prepare: world =>
        {
            world.SetPlayer(world.Player with { CurrentMp = 5_200 });
            world.SetGauge(new(JobGaugeKind.BlackMage, 1, null)
            {
                BlackMage = new(0, 0, 3, 0, 0, 15_000, false, false, true, true)
            });
            var boss = world.Entities[1];
            world.SetEntities([world.Entities[0], boss with
            {
                Snapshot = boss.Snapshot with { IsBoss = true, IsInvincible = true }
            }]);
        }, inspect: world =>
        {
            Assert.Equal(Dummy, world.CurrentTargetObjectId);
            Assert.Equal(10_000u, world.Player.CurrentMp);
            Assert.Empty(world.DamageLog);
        });

        Assert.DoesNotContain(attempts, action => action.TargetObjectId == Dummy);
        Assert.Contains(attempts, action => action.ActualId == BlackMageActions.Transpose.CanonicalId);
        Assert.Contains(attempts, action => action.ActualId == BlackMageActions.UmbralSoul.CanonicalId);
    }

    [Fact]
    public void TargetLostTransposeDebouncesTransientTargetLossInCombatAndTriggersAfterThreshold()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var afGauge = new BlackMageGauge(0, 0, 3, 0, 4, 15_000, false, false, true, true);

        var lostAt5000 = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true, entities: []);
        frozen.Update?.Invoke(lostAt5000, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](lostAt5000, resolverCtx), "transpose");

        var lostAt6400 = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 6_400, canSubmitGcd: false, canSubmitOgcd: true, entities: []);
        frozen.Update?.Invoke(lostAt6400, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](lostAt6400, resolverCtx), "transpose");

        // 短暂恢复目标后应清零失目标计时，再次丢失须重新累计防抖窗口。
        var recoveredAt6450 = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 6_450, canSubmitGcd: false, canSubmitOgcd: true);
        frozen.Update?.Invoke(recoveredAt6450, lifecycleCtx);

        var relostAt7000 = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 7_000, canSubmitGcd: false, canSubmitOgcd: true, entities: []);
        frozen.Update?.Invoke(relostAt7000, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](relostAt7000, resolverCtx), "transpose");

        var sustainedLossAt8500 = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 8_500, canSubmitGcd: false, canSubmitOgcd: true, entities: []);
        frozen.Update?.Invoke(sustainedLossAt8500, lifecycleCtx);
        var transpose = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](sustainedLossAt8500, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transpose.Outcome);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData("xenoglossy")]
    [InlineData("high-thunder")]
    [InlineData("paradox")]
    [InlineData("despair")]
    [InlineData("firestarter")]
    public void RollingGcdForecastsInstantMovementSpellsAndSkipsSwiftcastTriplecast(string scenario)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var gauge = scenario switch
        {
            "xenoglossy" => new BlackMageGauge(1, 0, 3, 0, 0, 15_000, false, false, true, true),
            "paradox" => new BlackMageGauge(0, 0, 3, 0, 0, 15_000, true, false, true, true),
            "despair" => new BlackMageGauge(0, 0, 3, 0, 2, 15_000, false, false, true, true),
            "firestarter" => new BlackMageGauge(0, 0, 1, 0, 0, 15_000, false, false, true, true),
            _ => new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true)
        };
        uint mp = scenario == "despair" ? 800u : 8_000u;
        StatusSnapshot[]? statuses = scenario switch
        {
            "high-thunder" => [new(1, 3870, 1, 25_000, 1)],
            "firestarter" => [new(1, 165, 1, 20_000, 1)],
            _ => null
        };

        // 模拟 GCD 正在转动：所有 GCD 技能 IsUsable=false，冷却剩余 1_200ms <= GcdRemainingMs。
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: mp, inCombat: true,
            statuses: statuses, canSubmitGcd: false, canSubmitOgcd: true, moving: true,
            actionOverride: state => state.ActionKey.Value is "xenoglossy" or "foul" or "high-thunder" or "high-thunder-ii" or "paradox" or "despair"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 2_380, CooldownRemainingMs = 1_200, CastTimeMs = 0 }
                : state.ActionKey.Value is "fire-iii"
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 2_380, CooldownRemainingMs = 1_200, CastTimeMs = 3_500 }
                    : state.ActionKey.Value is "triplecast" or "swiftcast"
                        ? state
                        : state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 2_380, CooldownRemainingMs = 1_200, CastTimeMs = 2_000 });
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frame, resolverCtx);
        AssertNotAction(decision, "triplecast");
        AssertNotAction(decision, "swiftcast");
    }

    [Theory]
    [InlineData("paradox")]
    [InlineData("high-thunder")]
    [InlineData("xenoglossy")]
    [InlineData("despair")]
    public void StationaryOgcdSkipsSwiftcastAndTriplecastWhenNextForecastGcdIsInstant(string scenario)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        var gauge = scenario switch
        {
            "paradox" => new BlackMageGauge(0, 0, 3, 0, 0, 15_000, true, false, true, true),
            "xenoglossy" => new BlackMageGauge(3, 0, 3, 0, 0, 5_000, false, false, true, true),
            "despair" => new BlackMageGauge(0, 0, 3, 0, 2, 15_000, false, false, true, true),
            _ => new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true)
        };
        uint mp = scenario == "despair" ? 800u : 8_000u;
        StatusSnapshot[]? statuses = scenario switch
        {
            "high-thunder" => [new(1, 3870, 1, 25_000, 1), new(1, 737, 1, 15_000, 1)],
            _ => [new(1, 737, 1, 15_000, 1)]
        };

        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: mp, inCombat: true,
            nowMs: 5_000, combatElapsedMs: 2_000, statuses: statuses,
            canSubmitGcd: false, canSubmitOgcd: true, moving: false,
            actionOverride: state => state.ActionKey.Value is "xenoglossy" or "foul" or "high-thunder" or "high-thunder-ii" or "paradox" or "despair"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 2_380, CooldownRemainingMs = 1_200, CastTimeMs = 0 }
                : state.ActionKey.Value is "fire-iv" or "fire-iii" or "blizzard-iii" or "flare"
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 2_380, CooldownRemainingMs = 1_200, CastTimeMs = 2_000 }
                    : state);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frame, resolverCtx);
        AssertNotAction(decision, "triplecast");
        AssertNotAction(decision, "swiftcast");
    }

    [Theory]
    [InlineData(1, "xenoglossy", 36986u, "fire-iv")]
    [InlineData(3, "foul", 36987u, "flare")]
    public void PolyglotReplacementChangesCurrentAndForecastDecisionsUntilRestored(
        int enemyCount, string spender, uint replacementId, string fallback)
    {
        var rotation = LoadFrozenRotation();
        var entry = Assert.Single(rotation.ActionCatalog.Entries, action => action.Key.Value == spender);
        Assert.True(entry.RequiresExactActionId);
        Assert.False(entry.RequiresReplacementResolution);

        var lifecycle = new LifecycleContext(1, default);
        var resolver = new ResolverContext(1, default);
        var enemies = BuildHostilePack(enemyCount, inCombat: true);
        var gauge = new BlackMageGauge(3, 0, 3, 3, 0, 5_000, false, false, true, true);
        var gcd = rotation.ResolverHandlers["Gcd:blackmage-gcd"];
        var ogcd = rotation.ResolverHandlers["Ogcd:blackmage-ogcd"];
        var time = 5_000L;

        CheckDecisions(entry.CanonicalId, spender, needsSwiftcast: false);
        CheckDecisions(replacementId, fallback, needsSwiftcast: true);
        CheckDecisions(replacementId, fallback, needsSwiftcast: true);
        CheckDecisions(entry.CanonicalId, spender, needsSwiftcast: false);

        void CheckDecisions(uint resolvedId, string expectedGcd, bool needsSwiftcast)
        {
            var executeFrame = BuildFrame(resolvedId, forecast: false);
            rotation.Update?.Invoke(executeFrame, lifecycle);
            var execute = gcd(executeFrame, resolver);
            Assert.Equal(ResolverOutcome.Execute, execute.Outcome);
            Assert.Equal(expectedGcd, execute.Intent.ActionKey.Value);

            // GCD 冷却未结束时，即刻咏唱依赖前瞻判断移动中能否直接使用无损瞬发。
            var forecastFrame = BuildFrame(resolvedId, forecast: true);
            rotation.Update?.Invoke(forecastFrame, lifecycle);
            var weave = ogcd(forecastFrame, resolver);
            if (needsSwiftcast)
            {
                Assert.Equal(ResolverOutcome.Execute, weave.Outcome);
                Assert.Equal("swiftcast", weave.Intent.ActionKey.Value);
            }
            else
            {
                AssertNotAction(weave, "swiftcast");
            }
        }

        CombatFrame BuildFrame(uint resolvedId, bool forecast) =>
            BuildResolverFrame(rotation.ActionCatalog, gauge, mp: 8_000, inCombat: true,
                nowMs: time += FrameMs, entities: enemies, moving: forecast,
                canSubmitGcd: !forecast, canSubmitOgcd: forecast,
                actionOverride: state => state.ActionKey.Value switch
                {
                    var key when key == spender => state with
                    {
                        ResolvedId = resolvedId,
                        IsUsable = !forecast,
                        CooldownRemainingMs = forecast ? 1_200 : 0,
                        CastTimeMs = 0,
                    },
                    var key when key == fallback => state with
                    {
                        IsUsable = !forecast,
                        CooldownRemainingMs = forecast ? 1_200 : 0,
                        CastTimeMs = 2_000,
                    },
                    "swiftcast" => state,
                    _ => state with { IsUnlocked = false, IsUsable = false, IsResourceSufficient = false },
                });
    }

    [Fact]
    public void UnattributedMovingOpenerWeavesSwiftcastForFireIIIOrHighFireIIWithoutScatheSpam()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var noneGauge = new BlackMageGauge(0, 0, 0, 0, 0, 0, false, false, false, false);

        var precombatGcdFrame = BuildResolverFrame(frozen.ActionCatalog, noneGauge, mp: 10_000, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, moving: true, targetInCombat: true);
        frozen.Update?.Invoke(precombatGcdFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:blackmage-gcd"](precombatGcdFrame, resolverCtx), "scathe");

        var swiftIdle = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](precombatGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, swiftIdle.Outcome);
        Assert.Equal("swiftcast", swiftIdle.Intent.ActionKey.Value);

        var afterSwiftFrame = BuildResolverFrame(frozen.ActionCatalog, noneGauge, mp: 10_000, inCombat: false,
            statuses: [new(1, 167, 1, 9_000, 1)], canSubmitGcd: true, canSubmitOgcd: false, moving: true, targetInCombat: true);
        frozen.Update?.Invoke(afterSwiftFrame, lifecycleCtx);
        var fireIII = frozen.ResolverHandlers["Gcd:blackmage-gcd"](afterSwiftFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, fireIII.Outcome);
        Assert.Equal("fire-iii", fireIII.Intent.ActionKey.Value);

        var pack = BuildHostilePack(3, inCombat: true);
        var aoeAfterSwiftFrame = BuildResolverFrame(frozen.ActionCatalog, noneGauge, mp: 10_000, inCombat: false,
            statuses: [new(1, 167, 1, 9_000, 1)], canSubmitGcd: true, canSubmitOgcd: false, moving: true,
            targetInCombat: true, entities: pack);
        frozen.Update?.Invoke(aoeAfterSwiftFrame, lifecycleCtx);
        var highFireII = frozen.ResolverHandlers["Gcd:blackmage-gcd"](aoeAfterSwiftFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, highFireII.Outcome);
        Assert.Equal("high-fire-ii", highFireII.Intent.ActionKey.Value);
    }

    [Fact]
    public void PrecombatFullUmbralIceOnAoePackTransposesIntoFlare()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var pack = BuildHostilePack(3, inCombat: true);
        var uiGauge = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, true, true, false, true);

        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 10_000, inCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, targetInCombat: true, entities: pack);
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdFrame, resolverCtx).Outcome);

        var transpose = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](gcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transpose.Outcome);
        Assert.Equal("transpose", transpose.Intent.ActionKey.Value);

        var afFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 15_000, false, false, true, true),
            mp: 10_000, inCombat: false, canSubmitGcd: true, canSubmitOgcd: false, targetInCombat: true, entities: pack);
        frozen.Update?.Invoke(afFrame, lifecycleCtx);
        var flare = frozen.ResolverHandlers["Gcd:blackmage-gcd"](afFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, flare.Outcome);
        Assert.Equal("flare", flare.Intent.ActionKey.Value);
    }

    [Fact]
    public void RaisedLowMpUnattributedSkipsFireIIIAndStartsWithBlizzardIII()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var noneGauge = new BlackMageGauge(0, 0, 0, 0, 0, 0, false, false, false, false);

        var frame = BuildResolverFrame(frozen.ActionCatalog, noneGauge, mp: 2_000, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("blizzard-iii", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MovingInUmbralIceSkipsThunderRefreshWhenDotRemainingExceeds12Seconds()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var uiGauge = new BlackMageGauge(0, 2, 0, 1, 0, 15_000, false, true, false, true);

        var frame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 5_000, inCombat: true,
            statuses: [new(1, 3870, 1, 25_000, 1), new(7, 3871, 1, 20_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, moving: true,
            actionOverride: state => state.ActionKey.Value is "blizzard-iv" or "blizzard-iii"
                ? state with { CastTimeMs = 2_000 }
                : state);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("umbral-soul", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void UntimedDungeonBossAtFivePercentHpOrLessHoldsLeyLinesAndBurstTriplecast()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var afGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var boss5Pct = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 50_000, 1_000_000, 0, 0, null, IsDummy: false)
            { IsBoss = true }
        };

        var frame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 8_000, inCombat: true,
            nowMs: 5_000, combatElapsedMs: 2_000, canSubmitGcd: false, canSubmitOgcd: true,
            moving: false, isDungeon: true, inBossBattle: true, entities: boss5Pct,
            actionOverride: state => state.ActionKey.Value is "fire-iv"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 2_380, CooldownRemainingMs = 1_200, CastTimeMs = 2_000 }
                : state);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frame, resolverCtx);
        AssertNotAction(decision, "ley-lines");
        AssertNotAction(decision, "triplecast");
    }

    [Fact]
    public void WorldHintsMaxCastTimeWeavesInstantBuffAndSwitchesToInstantGcdWhenStationary()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var afGauge = new BlackMageGauge(0, 0, 3, 0, 1, 15_000, false, false, true, true);

        ActionStateSnapshot CastProfile(ActionStateSnapshot state, bool swiftReady)
        {
            if (state.ActionKey.Value == "swiftcast" && !swiftReady)
                return state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 25_000 };
            if (state.ActionKey.Value == "triplecast")
                return state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 40_000 };
            if (state.ActionKey.Value is "ley-lines" or "amplifier")
                return state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 };
            return state with
            {
                CastTimeMs = state.ActionKey.Value is "xenoglossy" or "foul" or "high-thunder" or "high-thunder-ii" or "paradox" or "despair" or "scathe"
                    ? 0
                    : 2_000
            };
        }

        // 1. 降级对照：WorldHints = default 与 IsAvailable = false 时维持原有标准循环，不织入爆发外三连且正常读条炽炎。
        var baselineOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 8_000, inCombat: true,
            nowMs: 60_000, combatElapsedMs: 60_000, canSubmitGcd: false, canSubmitOgcd: true, moving: false,
            actionOverride: s => CastProfile(s, swiftReady: false));
        frozen.Update?.Invoke(baselineOgcdFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](baselineOgcdFrame, resolverCtx), "triplecast");

        var unavailableHintsOgcdFrame = baselineOgcdFrame with
        {
            WorldHints = new WorldHints { IsAvailable = false, MaxCastTimeMs = 800 }
        };
        frozen.Update?.Invoke(unavailableHintsOgcdFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](unavailableHintsOgcdFrame, resolverCtx), "triplecast");

        var baselineGcdFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 8_000, inCombat: true,
            nowMs: 60_000, combatElapsedMs: 60_000, canSubmitGcd: true, canSubmitOgcd: false, moving: false,
            actionOverride: s => CastProfile(s, swiftReady: false));
        frozen.Update?.Invoke(baselineGcdFrame, lifecycleCtx);
        var baselineGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](baselineGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, baselineGcd.Outcome);
        Assert.Equal("fire-iv", baselineGcd.Intent.ActionKey.Value);

        // 2. 站定且 MaxCastTimeMs = 800、无现成瞬发 GCD 时：oGCD / IdleOgcd 主动提前织入三连咏唱（或即刻咏唱）。
        var restrictedHints = new WorldHints { IsAvailable = true, MaxCastTimeMs = 800 };
        var restrictedOgcdFrame = baselineOgcdFrame with { WorldHints = restrictedHints };
        frozen.Update?.Invoke(restrictedOgcdFrame, lifecycleCtx);
        var tripleOgcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](restrictedOgcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tripleOgcd.Outcome);
        Assert.Equal("triplecast", tripleOgcd.Intent.ActionKey.Value);

        var uiGauge = new BlackMageGauge(0, 3, 0, 0, 0, 15_000, false, true, false, true);
        var restrictedUiIdleFrame = BuildResolverFrame(frozen.ActionCatalog, uiGauge, mp: 5_000, inCombat: true,
            nowMs: 60_000, combatElapsedMs: 60_000, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, moving: false,
            actionOverride: s => CastProfile(s, swiftReady: true)) with { WorldHints = restrictedHints };
        frozen.Update?.Invoke(restrictedUiIdleFrame, lifecycleCtx);
        var swiftIdle = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](restrictedUiIdleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, swiftIdle.Outcome);
        Assert.Equal("swiftcast", swiftIdle.Intent.ActionKey.Value);

        // 3. 站定且 MaxCastTimeMs = 800、持有现成瞬发通晓时：oGCD 不空交瞬发增益，GCD 主动切换为异言而非长读条炽炎。
        var polyAfGauge = new BlackMageGauge(1, 0, 3, 0, 1, 15_000, false, false, true, true);
        var restrictedPolyOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, polyAfGauge, mp: 8_000, inCombat: true,
            nowMs: 60_000, combatElapsedMs: 60_000, canSubmitGcd: false, canSubmitOgcd: true, moving: false,
            actionOverride: s => CastProfile(s, swiftReady: true)) with { WorldHints = restrictedHints };
        frozen.Update?.Invoke(restrictedPolyOgcdFrame, lifecycleCtx);
        var polyOgcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](restrictedPolyOgcdFrame, resolverCtx);
        AssertNotAction(polyOgcd, "triplecast");
        AssertNotAction(polyOgcd, "swiftcast");

        var restrictedPolyGcdFrame = BuildResolverFrame(frozen.ActionCatalog, polyAfGauge, mp: 8_000, inCombat: true,
            nowMs: 60_000, combatElapsedMs: 60_000, canSubmitGcd: true, canSubmitOgcd: false, moving: false,
            actionOverride: s => CastProfile(s, swiftReady: false)) with { WorldHints = restrictedHints };
        frozen.Update?.Invoke(restrictedPolyGcdFrame, lifecycleCtx);
        var polyGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](restrictedPolyGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, polyGcd.Outcome);
        Assert.Equal("xenoglossy", polyGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void WorldHintsNextDowntimeWithoutTimelineHoldsLeyLinesAndDumpsPolyglot()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var afGaugeWithPoly = new BlackMageGauge(1, 0, 3, 0, 1, 20_000, false, false, true, true);

        static ActionStateSnapshot CastProfile(ActionStateSnapshot state) => state with
        {
            CastTimeMs = state.ActionKey.Value is "xenoglossy" or "foul" or "high-thunder" or "high-thunder-ii" or "paradox" or "despair" or "scathe"
                ? 0
                : 2_000
        };

        // 1. 降级对照：无自定义时间轴且 WorldHints 不可用时，开场交出黑魔纹且不提前倾泻 1 层通晓。
        var baselineOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, afGaugeWithPoly, mp: 8_000, inCombat: true,
            nowMs: 2_000, combatElapsedMs: 2_000, canSubmitGcd: false, canSubmitOgcd: true, moving: false,
            actionOverride: CastProfile);
        frozen.Update?.Invoke(baselineOgcdFrame, lifecycleCtx);
        var baselineOgcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](baselineOgcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, baselineOgcd.Outcome);
        Assert.Equal("ley-lines", baselineOgcd.Intent.ActionKey.Value);

        var baselineGcdFrame = BuildResolverFrame(frozen.ActionCatalog, afGaugeWithPoly, mp: 8_000, inCombat: true,
            nowMs: 2_000, combatElapsedMs: 2_000, canSubmitGcd: true, canSubmitOgcd: false, moving: false,
            actionOverride: CastProfile);
        frozen.Update?.Invoke(baselineGcdFrame, lifecycleCtx);
        var baselineGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](baselineGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, baselineGcd.Outcome);
        Assert.Equal("fire-iv", baselineGcd.Intent.ActionKey.Value);

        var unavailableOgcdFrame = baselineOgcdFrame with
        {
            WorldHints = new WorldHints { IsAvailable = false, NextDowntimeInMs = 4_000 }
        };
        frozen.Update?.Invoke(unavailableOgcdFrame, lifecycleCtx);
        Assert.Equal("ley-lines", frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](unavailableOgcdFrame, resolverCtx).Intent.ActionKey.Value);

        // 2. 无自定义时间轴且 WorldHints.NextDowntimeInMs == 4000：停交黑魔纹，优先倾泻通晓。
        var downtimeHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 4_000 };
        var downtimeOgcdFrame = baselineOgcdFrame with { WorldHints = downtimeHints };
        frozen.Update?.Invoke(downtimeOgcdFrame, lifecycleCtx);
        var downtimeOgcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](downtimeOgcdFrame, resolverCtx);
        AssertNotAction(downtimeOgcd, "ley-lines");
        AssertNotAction(downtimeOgcd, "triplecast");

        var downtimeGcdFrame = baselineGcdFrame with { WorldHints = downtimeHints };
        frozen.Update?.Invoke(downtimeGcdFrame, lifecycleCtx);
        var downtimeGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](downtimeGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, downtimeGcd.Outcome);
        Assert.Equal("xenoglossy", downtimeGcd.Intent.ActionKey.Value);

        // 3. 停手前剩余 1500ms 且无通晓时，不读条超时的炽炎，改为瞬发绝望收尾。
        var afGaugeNoPoly = new BlackMageGauge(0, 0, 3, 0, 1, 20_000, false, false, true, true);
        var shortDowntimeGcdFrame = BuildResolverFrame(frozen.ActionCatalog, afGaugeNoPoly, mp: 8_000, inCombat: true,
            nowMs: 2_000, combatElapsedMs: 2_000, canSubmitGcd: true, canSubmitOgcd: false, moving: false,
            actionOverride: CastProfile) with { WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 1_500 } };
        frozen.Update?.Invoke(shortDowntimeGcdFrame, lifecycleCtx);
        var finisherGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](shortDowntimeGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, finisherGcd.Outcome);
        Assert.Equal("despair", finisherGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void UnsafePositionWorldHintsDefersLeyLines()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var afGauge = new BlackMageGauge(1, 0, 3, 0, 1, 20_000, false, false, true, true);
        var baseOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 8_000, inCombat: true,
            nowMs: 2_000, combatElapsedMs: 2_000, canSubmitGcd: false, canSubmitOgcd: true, moving: false);

        var unsafeFrame = baseOgcdFrame with { WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = false } };
        frozen.Update?.Invoke(unsafeFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](unsafeFrame, resolverCtx), "ley-lines");

        var safeFrame = baseOgcdFrame with { WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true } };
        frozen.Update?.Invoke(safeFrame, lifecycleCtx);
        Assert.Equal("ley-lines", frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](safeFrame, resolverCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void MotionStateTrackerResetClearsStationaryAndTargetLostTimers()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var healthyPack = BuildHostilePack(3, inCombat: true, hp: 100_000, maxHp: 100_000);
        var afGauge = new BlackMageGauge(3, 0, 3, 0, 0, 15_000, false, false, true, true);
        static ActionStateSnapshot TwoChargeLeyLines(ActionStateSnapshot state) =>
            state.ActionKey.Value == "ley-lines"
                ? state with { CurrentCharges = 2, MaximumCharges = 2 }
                : state;

        // 停稳 1600ms 后允许落黑魔纹；触发 OnEnter 重置 MotionStateTracker 后须重新累计 1500ms。
        var startStationary = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 1_000, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true,
            entities: healthyPack, actionOverride: TwoChargeLeyLines);
        frozen.Update?.Invoke(startStationary, lifecycleCtx);
        var settled = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 2_600, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true,
            entities: healthyPack, actionOverride: TwoChargeLeyLines);
        frozen.Update?.Invoke(settled, lifecycleCtx);
        Assert.Equal("ley-lines", frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](settled, resolverCtx).Intent.ActionKey.Value);

        frozen.Enter?.Invoke(lifecycleCtx);
        var afterResetFirst = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 3_000, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true,
            entities: healthyPack, actionOverride: TwoChargeLeyLines);
        frozen.Update?.Invoke(afterResetFirst, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](afterResetFirst, resolverCtx), "ley-lines");

        var afterResetSettled = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 4_500, canSubmitGcd: false, canSubmitOgcd: true, moving: false, isDungeon: true,
            entities: healthyPack, actionOverride: TwoChargeLeyLines);
        frozen.Update?.Invoke(afterResetSettled, lifecycleCtx);
        Assert.Equal("ley-lines", frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](afterResetSettled, resolverCtx).Intent.ActionKey.Value);

        // 失目标累计 1400ms 时触发 OnEnter 重置，不应立即放行星灵移位，须在重置后重新满足 1500ms 防抖窗口。
        frozen.Enter?.Invoke(lifecycleCtx);
        var lost1 = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true, entities: new EntitySnapshot[0]);
        frozen.Update?.Invoke(lost1, lifecycleCtx);
        var lost2 = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 6_400, canSubmitGcd: false, canSubmitOgcd: true, entities: new EntitySnapshot[0]);
        frozen.Update?.Invoke(lost2, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](lost2, resolverCtx), "transpose");

        frozen.Enter?.Invoke(lifecycleCtx);
        var lostAfterReset = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 6_500, canSubmitGcd: false, canSubmitOgcd: true, entities: new EntitySnapshot[0]);
        frozen.Update?.Invoke(lostAfterReset, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](lostAfterReset, resolverCtx), "transpose");

        var lostSustained = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 4_000, inCombat: true,
            nowMs: 8_000, canSubmitGcd: false, canSubmitOgcd: true, entities: new EntitySnapshot[0]);
        frozen.Update?.Invoke(lostSustained, lifecycleCtx);
        Assert.Equal("transpose", frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](lostSustained, resolverCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void DualPresetsAndChangelogConfigureHighEndAndDungeonModes()
    {
        var frozen = LoadFrozenRotation();
        var ui = Assert.IsType<RotationUi>(frozen.Ui);
        Assert.Equal(3, ui.Hotkeys.Count);
        Assert.Equal("4.3.0", ui.Changelog[0].Version);
        Assert.Equal(8, ui.Controls.Count);
        // B15b 独立实验开关默认关闭：仅新增一个显式实验设置，不改变原预设与默认循环。
        var experimentSetting = Assert.Single(ui.Settings);
        Assert.Equal("experiment-double-ley-lines", experimentSetting.Key);
        Assert.Equal(SettingValue.FromBool(false), experimentSetting.DefaultValue);
        Assert.Empty(ui.Presets);

        // 验证宿主关闭道中留爆发（DungeonSaveBurstDisabled = true）时，残血小怪不再扣留魔泉与高震雷。
        var lifecycleCtx = new LifecycleContext(1, default);
        var defaultCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);
        var afZeroMpGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, afZeroMpGauge, mp: 0, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: false,
            entities: dyingPack) with { DungeonSaveBurstDisabled = true };
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdDecision.Outcome);
        Assert.Equal("manafont", ogcdDecision.Intent.ActionKey.Value);

        var afMpGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, afMpGauge, mp: 8_000, inCombat: true,
            nowMs: 5_000, statuses: new StatusSnapshot[] { new(1, 3870, 1, 25_000, 1) },
            canSubmitGcd: true, canSubmitOgcd: false, isDungeon: true, inBossBattle: false,
            entities: dyingPack) with { DungeonSaveBurstDisabled = true };
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("high-thunder-ii", gcdDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void AbnormalLowMpInPartialAstralFirePreservesFirestarterAndRecoversToBlizzardIII()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var lowMpAf1Gauge = new BlackMageGauge(0, 0, 1, 0, 0, 15_000, false, false, true, true);
        static ActionStateSnapshot ManafontOnCooldown(ActionStateSnapshot state) =>
            state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 50_000 }
                : state.ActionKey.Value is "blizzard-iii"
                    ? state with { CastTimeMs = 2_000 }
                    : state;

        var stationaryFrame = BuildResolverFrame(frozen.ActionCatalog, lowMpAf1Gauge, mp: 0, inCombat: true,
            statuses: new StatusSnapshot[] { new(1, 165, 1, 20_000, 1) },
            canSubmitGcd: true, canSubmitOgcd: false, moving: false, actionOverride: ManafontOnCooldown);
        frozen.Update?.Invoke(stationaryFrame, lifecycleCtx);
        var recoverDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](stationaryFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, recoverDecision.Outcome);
        Assert.Equal("blizzard-iii", recoverDecision.Intent.ActionKey.Value);

        var movingFrame = BuildResolverFrame(frozen.ActionCatalog, lowMpAf1Gauge, mp: 0, inCombat: true,
            statuses: new StatusSnapshot[] { new(1, 165, 1, 20_000, 1) },
            canSubmitGcd: true, canSubmitOgcd: false, moving: true, actionOverride: ManafontOnCooldown);
        frozen.Update?.Invoke(movingFrame, lifecycleCtx);
        var movingDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](movingFrame, resolverCtx);
        AssertNotAction(movingDecision, "fire-iii");
    }

    [Fact]
    public void PotionToggleUsesIntelligencePotionDuringBurstAndDefaultsOff()
    {
        var defaultAttempts = Run(100, enemyCount: 1, duration: 20_000, countdownMs: 4_000);
        Assert.DoesNotContain(defaultAttempts, a => a.ActionKind == ActionKind.Potion);

        var medicatedStatusLanded = false;
        var potionAttempts = Run(100, enemyCount: 1, duration: 25_000, countdownMs: 4_000,
            configure: _ => App.Resolve<Configuration>().CombatRoutine.AutoPotion = true,
            inspect: world => medicatedStatusLanded = world.UseLog.Any(u => u.ActionId == SimulatedPotions.Intelligence.ActionId));

        Assert.Contains(potionAttempts, a => a.ActionKind == ActionKind.Potion && a.ActualId == SimulatedPotions.Intelligence.ActionId);
        Assert.Contains(potionAttempts, a => a.ActualId == 3573);
        Assert.True(medicatedStatusLanded);
    }

    [Fact]
    public void LeyLinesSpendsSpareChargeOnFreshAstralFireWhenNextChargeRechargesBeforeNextBurst()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        static ActionStateSnapshot LeyLinesOneCharge(ActionStateSnapshot state, long nextChargeMs) =>
            state.ActionKey.Value == "ley-lines"
                ? state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = nextChargeMs }
                : state;

        static ActionStateSnapshot AmpOnCdAndLeyLinesOneCharge(ActionStateSnapshot state, long nextChargeMs) =>
            state.ActionKey.Value == "amplifier"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 80_000 }
                : LeyLinesOneCharge(state, nextChargeMs);

        // 先观测起手 5s 自身黑魔纹以建立自主节拍，再验证 45s（详述剩余 80s）富裕黑魔纹充能决策。
        var openerAnchorFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 3, 3, 0, 15_000, false, false, true, true),
            mp: 10_000, inCombat: true, nowMs: 5_000, combatElapsedMs: 5_000,
            statuses:
            [
                new(1, BlackMageJobFacts.LeyLinesStatus, 1, 30_000, 1),
                new(1, 141, 1004, 18_000, 1)
            ]) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(openerAnchorFrame, lifecycleCtx);

        // 1. Fresh AF3 (10,000 MP / 3 UH) at 45s with next charge finishing at 115s (< 125s burst): spends spare charge.
        var freshAfGauge = new BlackMageGauge(0, 0, 3, 3, 0, 15_000, false, false, true, true);
        var spareReadyFrame = BuildResolverFrame(frozen.ActionCatalog, freshAfGauge, mp: 10_000, inCombat: true,
            nowMs: 45_000, combatElapsedMs: 45_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => AmpOnCdAndLeyLinesOneCharge(s, 70_000)) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(spareReadyFrame, lifecycleCtx);
        var spareDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](spareReadyFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, spareDecision.Outcome);
        Assert.Equal("ley-lines", spareDecision.Intent.ActionKey.Value);

        // 2. Tail of AF3 (1,600 MP / 0 UH) outside burst: holds spare charge for a full Fire phase.
        var tailAfGauge = new BlackMageGauge(0, 0, 3, 0, 5, 15_000, false, false, true, true);
        var tailAfFrame = BuildResolverFrame(frozen.ActionCatalog, tailAfGauge, mp: 1_600, inCombat: true,
            nowMs: 45_000, combatElapsedMs: 45_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => AmpOnCdAndLeyLinesOneCharge(s, 70_000)) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(tailAfFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](tailAfFrame, resolverCtx), "ley-lines");

        // 3. Next charge won't finish before next burst (95s > 80s + 5s): holds charge for 2m burst.
        var lateChargeFrame = BuildResolverFrame(frozen.ActionCatalog, freshAfGauge, mp: 10_000, inCombat: true,
            nowMs: 45_000, combatElapsedMs: 45_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => AmpOnCdAndLeyLinesOneCharge(s, 95_000)) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(lateChargeFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](lateChargeFrame, resolverCtx), "ley-lines");
    }

    [Fact]
    public void OpenerWeavesAmplifierBeforePotionWhenPartyBufferIsPresent()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var afGauge = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);

        var dummyEntities = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };

        // 1. Pre-raid-buff weave after Ley Lines: weaves Amplifier, holds Potion until party buffs arrive.
        var preBuffFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 10_000, inCombat: true,
            nowMs: 1_500, combatElapsedMs: 1_500, statuses: [new(1, 737, 1, 19_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true, entities: dummyEntities) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(preBuffFrame, lifecycleCtx);
        var preBuffOgcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](preBuffFrame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, preBuffOgcd.Outcome);
        Assert.Equal("amplifier", preBuffOgcd.Intent.ActionKey.Value);

        // 2. Once party buff (Battle Voice 141) is active and Amplifier/Triplecast are spent, Potion weaves cleanly.
        var inBuffFrame = BuildResolverFrame(frozen.ActionCatalog, afGauge, mp: 8_000, inCombat: true,
            nowMs: 7_500, combatElapsedMs: 7_500,
            statuses: [new(1, 737, 1, 14_000, 1), new(1, 141, 1004, 18_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true, entities: dummyEntities,
            actionOverride: s => s.ActionKey.Value is "amplifier" or "triplecast"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 110_000, CurrentCharges = 0 }
                : s) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(inBuffFrame, lifecycleCtx);
        var inBuffOgcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](inBuffFrame with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, inBuffOgcd.Outcome);
        Assert.Equal("potion", inBuffOgcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void MovingAtEndOfFireTailUsesInstantParadoxBeforeSpendingPolyglot()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(1, 0, 3, 0, 0, 20_000, true, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 2_800, inCombat: true,
            nowMs: 40_000, combatElapsedMs: 40_000, moving: true,
            actionOverride: state => state with
            {
                CastTimeMs = state.ActionKey.Value is "paradox" or "xenoglossy" or "despair" ? 0 : 2_000
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("paradox", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MaxPolyglotStacksDumpBeforeImminentDowntimeToAvoidEnochianCap()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(3, 0, 3, 0, 1, 12_000, false, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_000, inCombat: true,
            nowMs: 50_000, combatElapsedMs: 50_000) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 10_000 }
        };
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("xenoglossy", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MiniStateFits64BytesAndHalfMpNoHeartsFireTailCompletesFlareStarViaFlare()
    {
        var packagePath = Path.Combine(PackageDirectory(), PackageAssembly);
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(packagePath);
        var miniStateType = assembly.GetType("AEAssist.ACR.BlackMageAI.BlackMageMiniState", throwOnError: true)!;
        Assert.True(miniStateType.IsValueType);
        Assert.True(System.Runtime.InteropServices.Marshal.SizeOf(miniStateType) <= 64);

        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 无灵极心半蓝火尾（1600 MP, 4 层星极魂, 无悖论, 站定）：通过核爆 (+3) -> 耀星补满 6 层星极魂。
        var halfMpTailGauge = new BlackMageGauge(0, 0, 3, 0, 4, 15_000, false, false, true, true);
        var stationaryFrame = BuildResolverFrame(frozen.ActionCatalog, halfMpTailGauge, mp: 1_600, inCombat: true,
            nowMs: 40_000, combatElapsedMs: 40_000, moving: false,
            actionOverride: state => state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 60_000 }
                : state with
                {
                    CastTimeMs = state.ActionKey.Value is "despair" or "paradox" or "xenoglossy" ? 0 : 2_000
                });
        frozen.Update?.Invoke(stationaryFrame, lifecycleCtx);
        var flareDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](stationaryFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, flareDecision.Outcome);
        Assert.Equal("flare", flareDecision.Intent.ActionKey.Value);

        // 当剩余窗口不足以在核爆后再落定耀星且仅余单发窗口时，退回瞬发绝望收尾不空交读条。
        var shortWindowFrame = stationaryFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 2_500 }
        };
        frozen.Update?.Invoke(shortWindowFrame, lifecycleCtx);
        var despairDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](shortWindowFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, despairDecision.Outcome);
        Assert.Equal("despair", despairDecision.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(2_500u, "flare")] // 余 850 MP
    [InlineData(2_382u, "flare")] // 余 809 MP，国服 100 级木人实测点
    [InlineData(2_353u, "flare")] // 余 800 MP，恰好满足绝望门槛
    [InlineData(2_352u, "fire-iv")] // 余 799 MP，低于绝望门槛
    public void EndgameRolloutLowMpFlareWithHeartsUses34PercentMpBoundary(uint mp, string expectedAction)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 3 层灵极心 + 3 层星极魂，终战余 3 GCD：核爆余蓝按起始魔力 34% 向下取整，
        // 2,353 MP 时余 800 MP 可接耀星与绝望，2,352 MP 时余 799 MP 只能改走炽炎。关闭魔泉、即刻与三连以隔离资源口径。
        var gauge = new BlackMageGauge(0, 0, 3, 3, 3, 15_000, false, false, true, true);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: mp, inCombat: true,
            nowMs: 40_000, combatElapsedMs: 40_000,
            actionOverride: state => state.ActionKey.Value is "manafont" or "swiftcast" or "triplecast"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 60_000 }
                : state with
                {
                    CastTimeMs = state.ActionKey.Value is "despair" or "paradox" or "xenoglossy" ? 0 : 2_000
                }) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 7_500 }
        };
        frozen.Update?.Invoke(frame, lifecycleCtx);
        var decision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);

        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal(expectedAction, decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void UnattributedFireIIIInCombatCompletesFlareStarViaFlareWithoutFailures()
    {
        var attempts = Run(100, enemyCount: 1, duration: 28_000);
        var gcds = attempts.Where(x => x.ActionKind == ActionKind.Gcd).ToArray();
        Assert.Equal(152u, gcds[0].ActualId);
        Assert.Contains(gcds, x => x.ActualId == BlackMageActions.Flare.CanonicalId);
        Assert.Contains(gcds, x => x.ActualId == BlackMageActions.FlareStar.CanonicalId);
    }

    [Fact]
    public void M1STimelineAndInCombatOpenerWeaveAmplifierAndTriplecastWithinOpeningWindow()
    {
        var m1sSchedule = new TimelineSchedule(
            120_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(1_400, 25_400, TimelineBurstMode.Allowed)]);
        var m1sAttempts = Run(100, enemyCount: 1, duration: 30_000, timeline: m1sSchedule,
            configure: _ => App.Resolve<Configuration>().CombatRoutine.AutoPotion = true);

        var ampAttempt = Assert.Single(m1sAttempts, a => a.ActualId == BlackMageActions.Amplifier.CanonicalId);
        var tripleAttempt = m1sAttempts.First(a => a.ActualId == BlackMageActions.Triplecast.CanonicalId);
        var leyLinesAttempt = m1sAttempts.First(a => a.ActualId == BlackMageActions.LeyLines.CanonicalId);
        Assert.InRange(ampAttempt.SubmittedAtMs, 0, 6_000);
        Assert.InRange(tripleAttempt.SubmittedAtMs, 0, 8_000);
        Assert.InRange(leyLinesAttempt.SubmittedAtMs, 0, 8_000);
        Assert.Contains(m1sAttempts, a => a.ActionKind == ActionKind.Potion);

        var freeAttempts = Run(100, enemyCount: 1, duration: 30_000,
            configure: _ => App.Resolve<Configuration>().CombatRoutine.AutoPotion = true);
        var freeAmp = Assert.Single(freeAttempts, a => a.ActualId == BlackMageActions.Amplifier.CanonicalId);
        var freeTriple = freeAttempts.First(a => a.ActualId == BlackMageActions.Triplecast.CanonicalId);
        Assert.InRange(freeAmp.SubmittedAtMs, 0, 6_000);
        Assert.InRange(freeTriple.SubmittedAtMs, 0, 8_000);
    }

    [Fact]
    public void HighSpellSpeedAndShortMidFightDowntimeCompleteWithoutCastFailures()
    {
        var downtimeSchedule = new TimelineSchedule(
            125_000,
            [new TimelineSegment(108_000, 116_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            []);
        var attempts = Run(100, enemyCount: 1, duration: 125_000, timeline: downtimeSchedule, spellSpeed: 2_000,
            prepare: world => world.SetSchedule(new FightSchedule([new FightSegment(108_000, 116_000, FightWindow.Untargetable)], 125_000)));
        Assert.True(attempts.Count(a => a.ActualId == BlackMageActions.FlareStar.CanonicalId) >= 3);
        Assert.DoesNotContain(attempts, a => a.SubmittedAtMs is >= 108_000 and < 116_000 && a.ActionKind == ActionKind.Gcd
            && a.ActualId != BlackMageActions.UmbralSoul.CanonicalId);
    }

    [Fact]
    public void AstralFireAt3200Mp3AstralSoulCastsFireIVBeforeFlareToFlareStarAt1600Mp4AstralSoul()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        static ActionStateSnapshot CastProfile(ActionStateSnapshot state) =>
            state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 60_000 }
                : state with
                {
                    CastTimeMs = state.ActionKey.Value is "despair" or "paradox" or "xenoglossy" ? 0 : 2_000
                };

        // 1. 3200 MP + 3 星极魂（0 灵极心）：先打炽炎（540）再在 1600 MP + 4 星极魂转核爆（432）-> 耀星（900），不早交核爆浪费 1600 MP。
        var mp3200Gauge = new BlackMageGauge(0, 0, 3, 0, 3, 15_000, false, false, true, true);
        var mp3200Frame = BuildResolverFrame(frozen.ActionCatalog, mp3200Gauge, mp: 3_200, inCombat: true,
            nowMs: 15_000, combatElapsedMs: 15_000, actionOverride: CastProfile);
        frozen.Update?.Invoke(mp3200Frame, lifecycleCtx);
        var firstGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](mp3200Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, firstGcd.Outcome);
        Assert.Equal("fire-iv", firstGcd.Intent.ActionKey.Value);

        // 2. 至 1600 MP + 4 星极魂时，再打一发炽炎无法凑满 6 层星极魂，转为核爆 -> 耀星。
        var mp1600Gauge = new BlackMageGauge(0, 0, 3, 0, 4, 13_000, false, false, true, true);
        var mp1600Frame = BuildResolverFrame(frozen.ActionCatalog, mp1600Gauge, mp: 1_600, inCombat: true,
            nowMs: 17_500, combatElapsedMs: 17_500, actionOverride: CastProfile);
        frozen.Update?.Invoke(mp1600Frame, lifecycleCtx);
        var secondGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](mp1600Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, secondGcd.Outcome);
        Assert.Equal("flare", secondGcd.Intent.ActionKey.Value);

        // 3. 核爆后 6 层星极魂 0 MP 直接打耀星收尾。
        var soul6Gauge = new BlackMageGauge(0, 0, 3, 0, 6, 11_000, false, false, true, true);
        var soul6Frame = BuildResolverFrame(frozen.ActionCatalog, soul6Gauge, mp: 0, inCombat: true,
            nowMs: 20_000, combatElapsedMs: 20_000, actionOverride: CastProfile);
        frozen.Update?.Invoke(soul6Frame, lifecycleCtx);
        var thirdGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](soul6Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, thirdGcd.Outcome);
        Assert.Equal("flare-star", thirdGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void InstantReadyInAstralFireDoesNotPreemptFireIVWithParadoxNearBuffExpiry()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var gauge = new BlackMageGauge(0, 0, 3, 2, 1, 15_000, true, false, true, true);
        static ActionStateSnapshot CastProfile(ActionStateSnapshot state) => state with
        {
            CastTimeMs = state.ActionKey.Value is "despair" or "paradox" or "xenoglossy" ? 0 : 2_000
        };

        // 1. 团辅仅剩 1500ms 但持有三连瞬发时：瞬发炽炎 (540 + 1 星极魂) 仍可吃满团辅，不被悖论提前抢占。
        var instantFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 9_200, inCombat: true,
            nowMs: 23_500, combatElapsedMs: 23_500,
            statuses: [new(1, 141, 1004, 1_500, 1), new(1, 1211, 1, 10_000, 3)],
            actionOverride: CastProfile) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(instantFrame, lifecycleCtx);
        var instantGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](instantFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, instantGcd.Outcome);
        Assert.Equal("fire-iv", instantGcd.Intent.ActionKey.Value);

        // 2. 无瞬发且团辅剩余时间（含 GCD 排队余量）不足以读完炽炎时，优先瞬发悖论吃进团辅。
        var queuedExpiryFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 9_200, inCombat: true,
            nowMs: 23_000, combatElapsedMs: 23_000,
            statuses: [new(1, 141, 1004, 2_100, 1)],
            actionOverride: CastProfile) with { Party = partyWithBuffer };
        queuedExpiryFrame = queuedExpiryFrame with
        {
            ExecutionWindow = queuedExpiryFrame.ExecutionWindow with { GcdRemainingMs = 400 }
        };
        frozen.Update?.Invoke(queuedExpiryFrame, lifecycleCtx);
        var paradoxGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](queuedExpiryFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, paradoxGcd.Outcome);
        Assert.Equal("paradox", paradoxGcd.Intent.ActionKey.Value);

        // 3. 无瞬发但团辅剩余足够读完炽炎时，继续打炽炎。
        var ampleBuffFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 9_200, inCombat: true,
            nowMs: 22_500, combatElapsedMs: 22_500,
            statuses: [new(1, 141, 1004, 2_500, 1)],
            actionOverride: CastProfile) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(ampleBuffFrame, lifecycleCtx);
        var fireIvGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](ampleBuffFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, fireIvGcd.Outcome);
        Assert.Equal("fire-iv", fireIvGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void PolyglotHoldsOneGcdForImminentPotionOnQueuedOpenerFrame()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var dummyEntities = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };
        var gauge = new BlackMageGauge(1, 0, 3, 0, 0, 20_000, false, false, true, true);

        // 1. GCD 排队窗口内团辅已激活但爆发药待织入：先打瞬发炽炎并织入黑魔纹 + 爆发药，不抢在药前交异言。
        var prePotionFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_000, inCombat: true,
            nowMs: 6_200, combatElapsedMs: 6_200,
            statuses: [new(1, 141, 1004, 18_000, 1), new(1, 1211, 1, 12_000, 3)],
            entities: dummyEntities) with { Party = partyWithBuffer };
        prePotionFrame = prePotionFrame with
        {
            ExecutionWindow = prePotionFrame.ExecutionWindow with { GcdRemainingMs = 400 }
        };
        frozen.Update?.Invoke(prePotionFrame, lifecycleCtx);
        var heldGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](prePotionFrame with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, heldGcd.Outcome);
        Assert.Equal("fire-iv", heldGcd.Intent.ActionKey.Value);

        // 2. 强化药落地后立即释放异言吃满团辅 + 药水增伤。
        var postPotionFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 6_400, inCombat: true,
            nowMs: 8_700, combatElapsedMs: 8_700,
            statuses: [new(1, 141, 1004, 15_500, 1), new(1, 49, 1, 29_000, 1), new(1, 1211, 1, 9_500, 2)],
            entities: dummyEntities) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(postPotionFrame, lifecycleCtx);
        var polyGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](postPotionFrame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, polyGcd.Outcome);
        Assert.Equal("xenoglossy", polyGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void ShiftedTwoMinuteBurstAfterDowntimeFiresPotionLeyLinesAndTriplecast()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var dummyEntities = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };
        var freshAfGauge = new BlackMageGauge(0, 0, 3, 3, 0, 15_000, false, false, true, true);

        // 1. 起手 5s 观测到团辅，65s 处于非爆发平缓期。
        var openerFrame = BuildResolverFrame(frozen.ActionCatalog, freshAfGauge, mp: 10_000, inCombat: true,
            nowMs: 5_000, combatElapsedMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, 141, 1004, 18_000, 1)], entities: dummyEntities) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(openerFrame, lifecycleCtx);

        var midFrame = BuildResolverFrame(frozen.ActionCatalog, freshAfGauge, mp: 10_000, inCombat: true,
            nowMs: 65_000, combatElapsedMs: 65_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: dummyEntities) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(midFrame, lifecycleCtx);

        // 2. 经过 35s 停手偏移至 155s（155_000 % 120_000 = 35_000 > 22_000）：黑魔纹、爆发药与三连咏唱均正常触发。
        var shiftedLeyLinesFrame = BuildResolverFrame(frozen.ActionCatalog, freshAfGauge, mp: 10_000, inCombat: true,
            nowMs: 155_000, combatElapsedMs: 155_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, 141, 1004, 18_000, 1)], entities: dummyEntities,
            actionOverride: s => s.ActionKey.Value == "amplifier"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 110_000 }
                : s) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(shiftedLeyLinesFrame, lifecycleCtx);
        var llDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](shiftedLeyLinesFrame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, llDecision.Outcome);
        Assert.Equal("ley-lines", llDecision.Intent.ActionKey.Value);

        var shiftedTripleFrame = BuildResolverFrame(frozen.ActionCatalog, freshAfGauge, mp: 10_000, inCombat: true,
            nowMs: 156_000, combatElapsedMs: 156_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, 737, 1, 29_000, 1), new(1, 141, 1004, 17_000, 1)],
            entities: dummyEntities,
            actionOverride: s => s.ActionKey.Value switch
            {
                "amplifier" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 109_000 },
                "ley-lines" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 119_000 },
                "fire-iv" => s with { CastTimeMs = 2_800 },
                _ => s
            }) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(shiftedTripleFrame, lifecycleCtx);
        var tripleDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](shiftedTripleFrame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, tripleDecision.Outcome);
        Assert.Equal("triplecast", tripleDecision.Intent.ActionKey.Value);

        var shiftedPotionFrame = BuildResolverFrame(frozen.ActionCatalog, freshAfGauge, mp: 10_000, inCombat: true,
            nowMs: 157_000, combatElapsedMs: 157_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, 737, 1, 28_000, 1), new(1, 1211, 1, 14_000, 3), new(1, 141, 1004, 16_000, 1)],
            entities: dummyEntities,
            actionOverride: s => s.ActionKey.Value switch
            {
                "potion" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "amplifier" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 108_000 },
                "triplecast" => s with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, MaximumCharges = 2, CooldownRemainingMs = 59_000 },
                "ley-lines" => s with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 118_000 },
                _ => s
            }) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(shiftedPotionFrame, lifecycleCtx);
        var potionDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](shiftedPotionFrame with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, potionDecision.Outcome);
        Assert.Equal("potion", potionDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void HighEndNullBossTargetEnablesBurstPotionAndPolyglotDump()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var nullBossEntities = new EntitySnapshot[]
        {
            new(7, 19287, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                null, null, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null)
        };
        var gauge = new BlackMageGauge(1, 0, 3, 2, 1, 15_000, false, false, true, true);

        frozen.Enter?.Invoke(lifecycleCtx);

        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_400, inCombat: true,
            nowMs: 10_000, combatElapsedMs: 10_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, 737, 1, 15_000, 1)], entities: nullBossEntities,
            actionOverride: s => s.ActionKey.Value switch
            {
                "potion" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                "amplifier" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 110_000 },
                "triplecast" => s with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, MaximumCharges = 2, CooldownRemainingMs = 50_000 },
                "swiftcast" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 35_000 },
                _ => s
            }) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdFrame with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdDecision.Outcome);
        Assert.Equal("potion", ogcdDecision.Intent.ActionKey.Value);

        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 8_400, inCombat: true,
            nowMs: 11_000, combatElapsedMs: 11_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: [new(1, 737, 1, 14_000, 1), new(1, 49, 1, 29_000, 1)],
            entities: nullBossEntities) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdFrame, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("xenoglossy", gcdDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ImminentDowntimeFlareStarTriggersSwiftcastRescue()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new BlackMageGauge(0, 0, 3, 0, 6, 15_000, false, false, true, true);
        var dummyEntities = new EntitySnapshot[]
        {
            new(7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true)
        };

        frozen.Enter?.Invoke(lifecycleCtx);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, mp: 2_800, inCombat: true,
            nowMs: 40_000, combatElapsedMs: 40_000, canSubmitGcd: false, canSubmitOgcd: true,
            entities: dummyEntities,
            actionOverride: s => s.ActionKey.Value switch
            {
                "flare-star" or "fire-iv" => s with { CastTimeMs = 2_000 },
                "amplifier" => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 110_000 },
                "triplecast" => s with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, MaximumCharges = 2, CooldownRemainingMs = 40_000 },
                "swiftcast" => s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 },
                _ => s
            }) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 1_200 }
        };

        frozen.Update?.Invoke(frame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdDecision.Outcome);
        Assert.Equal("swiftcast", ogcdDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void EndOfFireWeavesSwiftcastAndTransposeForInstantUi1BlizzardIIIAndGuardsWithoutInstant()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var afZeroMp = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true);
        static ActionStateSnapshot ManafontOnCd(ActionStateSnapshot state) =>
            state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 50_000 }
                : state;

        // 1. 火末 0 MP 且双插可用：第 1 插交即刻，第 2 插交星灵移位切 UI1。
        var slot1Frame = BuildResolverFrame(frozen.ActionCatalog, afZeroMp, mp: 0, inCombat: true,
            nowMs: 40_000, combatElapsedMs: 40_000, canSubmitGcd: false, canSubmitOgcd: true, actionOverride: ManafontOnCd);
        frozen.Update?.Invoke(slot1Frame, lifecycleCtx);
        var slot1 = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](slot1Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, slot1.Outcome);
        Assert.Equal("swiftcast", slot1.Intent.ActionKey.Value);
        Assert.Equal(OgcdWeavePolicy.Standard, slot1.Intent.OgcdWeavePolicy);

        var slot2Frame = BuildResolverFrame(frozen.ActionCatalog, afZeroMp, mp: 0, inCombat: true,
            nowMs: 40_600, combatElapsedMs: 40_600, statuses: [new(1, 167, 1, 9_400, 1)],
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: ManafontOnCd);
        frozen.Update?.Invoke(slot2Frame, lifecycleCtx);
        var slot2 = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](slot2Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, slot2.Outcome);
        Assert.Equal("transpose", slot2.Intent.ActionKey.Value);
        Assert.Equal(OgcdWeavePolicy.Standard, slot2.Intent.OgcdWeavePolicy);

        // 2. UI1 持即刻：先打冰三升 UI3，不先打冰四。
        var ui1Frame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 14_000, true, true, false, true),
            mp: 0, inCombat: true, nowMs: 41_200, combatElapsedMs: 41_200,
            statuses: [new(1, 167, 1, 8_800, 1)], canSubmitGcd: true, canSubmitOgcd: false, actionOverride: ManafontOnCd);
        frozen.Update?.Invoke(ui1Frame, lifecycleCtx);
        var ui1Gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](ui1Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ui1Gcd.Outcome);
        Assert.Equal("blizzard-iii", ui1Gcd.Intent.ActionKey.Value);

        // 3. 硬守卫：即刻与三连均冷却时绝不星灵移位切 UI1 裸读 3.5s 冰三。
        var noInstantFrame = BuildResolverFrame(frozen.ActionCatalog, afZeroMp, mp: 0, inCombat: true,
            nowMs: 45_000, combatElapsedMs: 45_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state => state.ActionKey.Value switch
            {
                "manafont" => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 50_000 },
                "swiftcast" => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 20_000 },
                "triplecast" => state with { IsUsable = false, IsOffCooldown = false, CurrentCharges = 0, MaximumCharges = 2, CooldownRemainingMs = 30_000 },
                _ => state
            });
        frozen.Update?.Invoke(noInstantFrame, lifecycleCtx);
        var noInstantOgcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](noInstantFrame, resolverCtx);
        AssertNotAction(noInstantOgcd, "transpose");
    }

    [Fact]
    public void Ui3WithoutFirestarterTransposesToAf1ParadoxThenFirestarterFireIII()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ui3Ready = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, false, true, false, true);

        // 1. UI3 + 3 UH + 10k MP 且无火苗/无冰悖论：GCD 等待星灵移位，oGCD 交星灵移位切 AF1。
        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, ui3Ready, mp: 10_000, inCombat: true,
            nowMs: 50_000, combatElapsedMs: 50_000, canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdFrame, resolverCtx).Outcome);

        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, ui3Ready, mp: 10_000, inCombat: true,
            nowMs: 50_000, combatElapsedMs: 50_000, canSubmitGcd: false, canSubmitOgcd: true);
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var transposeDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transposeDecision.Outcome);
        Assert.Equal("transpose", transposeDecision.Intent.ActionKey.Value);

        // 2. AF1 + 3 UH + 10k MP + 火悖论（无火苗）：先打 AF1 悖论（赠火苗），再打瞬发 AF1 火苗爆炎进 AF3。
        var af1ParadoxFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 15_000, true, false, true, true),
            mp: 10_000, inCombat: true, nowMs: 50_600, combatElapsedMs: 50_600, canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(af1ParadoxFrame, lifecycleCtx);
        var paradoxDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](af1ParadoxFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, paradoxDecision.Outcome);
        Assert.Equal("paradox", paradoxDecision.Intent.ActionKey.Value);

        var af1F3pFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 12_500, false, false, true, true),
            mp: 8_400, inCombat: true, nowMs: 53_100, combatElapsedMs: 53_100,
            statuses: [new(1, 165, 1, 30_000, 1)], canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(af1F3pFrame, lifecycleCtx);
        var f3pDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](af1F3pFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, f3pDecision.Outcome);
        Assert.Equal("fire-iii", f3pDecision.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(1211u, 1)] // 三连咏唱
    [InlineData(167u, 1)]  // 即刻咏唱
    public void Af1WithoutFirestarterAndWithInstantPrefersParadoxThenFirestarterFireIII(uint instantStatusId, byte stacks)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. AF1 + 3 UH + 10k MP + 火悖论（无火苗）且身上挂有三连/即刻：优先打固有瞬发悖论拿火苗，不浪费瞬发直打火三。
        var af1ParadoxFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 15_000, true, false, true, true),
            mp: 10_000, inCombat: true, nowMs: 50_600, combatElapsedMs: 50_600,
            statuses: [new(1, instantStatusId, 1, 8_000, stacks)], canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(af1ParadoxFrame, lifecycleCtx);
        var paradoxDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](af1ParadoxFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, paradoxDecision.Outcome);
        Assert.Equal("paradox", paradoxDecision.Intent.ActionKey.Value);

        // 2. 悖论产出火苗后仍留有三连/即刻：以火苗爆炎进 AF3。
        var af1F3pFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 12_500, false, false, true, true),
            mp: 8_400, inCombat: true, nowMs: 53_100, combatElapsedMs: 53_100,
            statuses: [new(1, 165, 1, 30_000, 1), new(1, instantStatusId, 1, 5_500, stacks)],
            canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(af1F3pFrame, lifecycleCtx);
        var f3pDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](af1F3pFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, f3pDecision.Outcome);
        Assert.Equal("fire-iii", f3pDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ExpiringTriplecastInsideGcdQueueWindowDoesNotHardcastFireIIIInAf1WithoutParadox()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var af1NoParadox = new BlackMageGauge(0, 0, 1, 3, 0, 15_000, false, false, true, true);

        // 1. GCD 排队窗内剩余 350ms，三连仅剩 200ms（<= 350 + 150）：落地时三连已到期，禁止按瞬发误打火三。
        var expiringBase = BuildResolverFrame(frozen.ActionCatalog, af1NoParadox,
            mp: 10_000, inCombat: true, nowMs: 60_000, combatElapsedMs: 60_000,
            statuses: [new(1, 1211, 1, 200, 1)], canSubmitGcd: true, canSubmitOgcd: false);
        var expiringFrame = expiringBase with { ExecutionWindow = expiringBase.ExecutionWindow with { GcdRemainingMs = 350 } };
        frozen.Update?.Invoke(expiringFrame, lifecycleCtx);
        var expiringDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](expiringFrame, resolverCtx);
        AssertNotAction(expiringDecision, "fire-iii");

        // 2. 对照正例：同状态下三连剩余 2000ms（> 350 + 150），可安全作为瞬发打火三。
        var validBase = BuildResolverFrame(frozen.ActionCatalog, af1NoParadox,
            mp: 10_000, inCombat: true, nowMs: 60_000, combatElapsedMs: 60_000,
            statuses: [new(1, 1211, 1, 2_000, 1)], canSubmitGcd: true, canSubmitOgcd: false);
        var validFrame = validBase with { ExecutionWindow = validBase.ExecutionWindow with { GcdRemainingMs = 350 } };
        frozen.Update?.Invoke(validFrame, lifecycleCtx);
        var validDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](validFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, validDecision.Outcome);
        Assert.Equal("fire-iii", validDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void BeforeManafontMiniIceSkipsBlizzardIIIAndIVWhenManafontIsImminent()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        static ActionStateSnapshot ManafontIn7500Ms(ActionStateSnapshot state) =>
            state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 7_500 }
                : state;

        // 1. 火末 0 MP、魔泉余 7.5s 且有填充瞬发：直接星灵移位进迷你冰，不交即刻。
        var afFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(1, 0, 3, 0, 0, 15_000, false, false, true, true),
            mp: 0, inCombat: true, nowMs: 112_000, combatElapsedMs: 112_000,
            statuses: [new(1, 165, 1, 20_000, 1)], canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: ManafontIn7500Ms);
        frozen.Update?.Invoke(afFrame, lifecycleCtx);
        var ogcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](afFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcd.Outcome);
        Assert.Equal("transpose", ogcd.Intent.ActionKey.Value);

        // 2. UI1 迷你冰内先打冰悖论，跳过冰三与冰四。
        var ui1MiniFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(1, 1, 0, 0, 0, 14_000, true, true, false, true),
            mp: 0, inCombat: true, nowMs: 114_500, combatElapsedMs: 114_500,
            statuses: [new(1, 165, 1, 18_000, 1)], canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: ManafontIn7500Ms);
        frozen.Update?.Invoke(ui1MiniFrame, lifecycleCtx);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](ui1MiniFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal("paradox", gcd.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(4_000, 0, "blizzard-iii")]
    [InlineData(2_000, 1, "xenoglossy")]
    [InlineData(1_200, 1, "xenoglossy")]
    public void BeforeManafontMiniIceDoesNotYieldGcdToUnavailableTranspose(int cooldownMs, int polyglot, string expected)
    {
        var frozen = LoadFrozenRotation();
        var frame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge((byte)polyglot, 1, 0, 0, 0, 14_000, false, true, false, true),
            mp: 0, inCombat: true, nowMs: 114_500, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: state => state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = cooldownMs }
                : state);
        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
        var resolverCtx = new ResolverContext(1, default);
        Assert.True(frame.ExecutionWindow.CanSubmitIdleOgcd);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](frame, resolverCtx).Outcome);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(expected, gcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void BeforeManafontMiniIceKeepsIdleTransposeWhenNoFillerRemains()
    {
        var frozen = LoadFrozenRotation();
        var frame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 1, 0, 0, 0, 14_000, false, true, false, true),
            mp: 0, inCombat: true, nowMs: 114_500, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: state => state.ActionKey.Value == "manafont"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 1_200 }
                : state);
        var queued = frame with { ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 200 } };
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        frozen.Update?.Invoke(queued, lifecycleCtx);
        Assert.False(queued.ExecutionWindow.CanSubmitIdleOgcd);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](queued, resolverCtx).Outcome);

        frozen.Update?.Invoke(frame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Gcd:blackmage-gcd"](frame, resolverCtx).Outcome);
        var idle = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, idle.Outcome);
        Assert.Equal("transpose", idle.Intent.ActionKey.Value);
        Assert.True(idle.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    [Fact]
    public void LeyLinesWeavesInUmbralIceThreeDuringRaidBuffAndExitsIceBeforePolyglotDump()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var partyWithBuffer = new PartyMemberSnapshot[]
        {
            new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false),
            new(2, 1004, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var ui3Burst = new BlackMageGauge(2, 3, 0, 3, 0, 20_000, true, true, false, true);

        // 1. 团辅激活期间处于 UI3：允许铺黑魔纹打破 2m 冰相锁死。
        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, ui3Burst, mp: 10_000, inCombat: true,
            nowMs: 126_000, combatElapsedMs: 126_000,
            statuses: [new(1, 141, 1004, 18_000, 1), new(1, 165, 1, 20_000, 1)],
            canSubmitGcd: false, canSubmitOgcd: true) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var llDecision = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](ogcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, llDecision.Outcome);
        Assert.Equal("ley-lines", llDecision.Intent.ActionKey.Value);

        // 2. UI3 已满资源且冰悖论待出：先打冰悖论出冰进火，不卡在 UI3 倾泻非溢层异言。
        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, ui3Burst, mp: 10_000, inCombat: true,
            nowMs: 126_600, combatElapsedMs: 126_600,
            statuses: [new(1, 141, 1004, 17_400, 1), new(1, 737, 1, 19_400, 1), new(1, 165, 1, 19_400, 1)],
            canSubmitGcd: true, canSubmitOgcd: false) with { Party = partyWithBuffer };
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](gcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("paradox", gcdDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void ExpiringMedicatedDumpsXenoglossyAndTwoTargetCleaveAvoidsClipAndThunderOverwrite()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. 强化药（Medicated 49）即将结束（1.2s）：倾泻异言吃进药水尾窗。
        var medFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(1, 0, 3, 1, 2, 20_000, false, false, true, true),
            mp: 6_000, inCombat: true, nowMs: 36_200, combatElapsedMs: 36_200,
            statuses: [new(1, 49, 1, 1_200, 1)], canSubmitGcd: true, canSubmitOgcd: false);
        frozen.Update?.Invoke(medFrame, lifecycleCtx);
        var medDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](medFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, medDecision.Outcome);
        Assert.Equal("xenoglossy", medDecision.Intent.ActionKey.Value);

        // 2. 双目标 UI3 硬读 B4 后无插槽（CanSubmitOgcd=false）：IdleOgcd 让位，GCD 打冰悖论开 0 卡顿星灵移位槽。
        var pair = BuildHostilePack(2, inCombat: true);
        var ui3Pair = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, true, true, false, true);
        var cleaveIdleFrame = BuildResolverFrame(frozen.ActionCatalog, ui3Pair, mp: 10_000, inCombat: true,
            nowMs: 60_000, combatElapsedMs: 60_000, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, entities: pair);
        frozen.Update?.Invoke(cleaveIdleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Always:blackmage-idle-ogcd"](cleaveIdleFrame, resolverCtx).Outcome);
        var cleaveGcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](cleaveIdleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, cleaveGcd.Outcome);
        Assert.Equal("paradox", cleaveGcd.Intent.ActionKey.Value);

        // 3. 双目标副目标仍持高残余单体高闪雷（24s）：对无雷主目标打单体高闪雷而非高震雷，避免 60/tick 被 40/tick 覆盖。
        var thunderPairFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 3, 3, 0, 15_000, false, false, true, true),
            mp: 10_000, inCombat: true, nowMs: 70_000, combatElapsedMs: 70_000,
            statuses: [new(1, 3870, 1, 20_000, 1), new(pair[1].ObjectId, 3871, 1, 24_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false, entities: pair);
        frozen.Update?.Invoke(thunderPairFrame, lifecycleCtx);
        var thunderDecision = frozen.ResolverHandlers["Gcd:blackmage-gcd"](thunderPairFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, thunderDecision.Outcome);
        Assert.Equal("high-thunder", thunderDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void EndgameRolloutFixesCoverAf3FirestarterZeroMpParadoxAndLowMpUiTranspose()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. 终战余 5s、AF3 0 MP、持火苗无悖论：先打 AF3 火苗爆炎 (522p)，再切冰打 UI1 悖论 (540p)。
        var af3F3pFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true),
            mp: 0, inCombat: true, nowMs: 115_000, combatElapsedMs: 115_000,
            statuses: [new(1, 165, 1, 20_000, 1)],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: s => s.ActionKey.Value == "manafont"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 }
                : s) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 5_000 }
        };
        frozen.Update?.Invoke(af3F3pFrame, lifecycleCtx);
        var f3pEnd = frozen.ResolverHandlers["Gcd:blackmage-gcd"](af3F3pFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, f3pEnd.Outcome);
        Assert.Equal("fire-iii", f3pEnd.Intent.ActionKey.Value);

        // 2. 终战余 2.5s、AF3 0 MP 且持有无法释放的 AF3 悖论：星灵移位切 UI1 打 0 耗蓝 UI1 悖论 (540p)。
        var af3ZeroMpParadoxFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 3, 0, 0, 15_000, true, false, true, true),
            mp: 0, inCombat: true, nowMs: 117_500, combatElapsedMs: 117_500,
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "manafont"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 }
                : s) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 2_500 }
        };
        frozen.Update?.Invoke(af3ZeroMpParadoxFrame, lifecycleCtx);
        var transposeZeroMp = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"](af3ZeroMpParadoxFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, transposeZeroMp.Outcome);
        Assert.Equal("transpose", transposeZeroMp.Intent.ActionKey.Value);
    }

    private sealed class TestPanelContext : IAcrPanelContext
    {
        public bool IsPoppedOut => false;
        public string Resolve(string textId) => textId;
        public string Resolve(string textId, params object?[] args) => string.Format(textId, args);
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
            (ulong)(7 + i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(i, 0, 5), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, hp, maxHp, 0, 0, null, IsDummy: false)).ToArray();

    private static ActionStateSnapshot BlockManafont(ActionStateSnapshot state) =>
        state.ActionKey.Value == "manafont"
            ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 60_000 }
            : state;

    private static FrozenRotation LoadFrozenRotation()
    {
        var assemblyPath = Path.Combine(PackageDirectory(), PackageAssembly);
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
        BlackMageGauge gauge,
        uint mp,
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
        byte level = 100)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        var resolvedEntities = entities ??
        [
            new EntitySnapshot(
                7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, targetInCombat, 10_000_000, 10_000_000, 0, 0, null)
        ];
        var targetId = resolvedEntities.Length > 0 ? resolvedEntities[0].ObjectId : (ulong?)null;
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, level, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: targetId)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(targetId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? (combatElapsedMs ?? nowMs) : null, null, 1, 1,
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
        harness.ConfigureActions(catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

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

    internal static string PackageDirectory() =>
        Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);

    internal static void InstallBlackMagePackageInto(string acrRootDirectory)
    {
        var sourceRoot = PackageDirectory();
        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    private static CombatFrame BuildCommandFrame(ActionCatalog catalog)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: 7)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null));
        harness.ConfigureActions(catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        return captured;
    }

    private static ActionAttempt[] Run(byte level, int enemyCount, int duration, int? countdownMs = null,
        bool disableAoe = false, bool dutyTargeting = false, Action<SimulatedCombatWorld>? prepare = null,
        Action<SimulatedCombatWorld>? inspect = null, TimelineSchedule? timeline = null,
        bool startsOutOfCombat = false, bool proactiveAttack = false, Action<IRotationUiSession>? configure = null,
        uint spellSpeed = 850, string? initialCommand = null,
        IReadOnlyDictionary<string, TimelineValue>? initialCommandArgs = null)
    {
        var pack = JobCatalog.For(JobId.BlackMage)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 100, Role = JobRole.MagicDps });
        world.SetSpellSpeed(spellSpeed);
        var inCombat = !startsOutOfCombat && countdownMs is null;
        world.SetEncounter(world.Encounter with
        {
            InCombat = inCombat,
            CombatElapsedMs = inCombat ? 0 : null,
            CountdownRemainingMs = countdownMs,
            IsLevelSynced = level < 100,
            SyncedLevel = level < 100 ? level : null
        });
        var jobWorld = pack.World;
        world.DeclareRange(jobWorld.ActionsForLevel(level));
        if (jobWorld.Potion is { } potion)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }
        world.DeclareDamageModifiers([.. jobWorld.DamageModifiers]);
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
            InstallBlackMagePackageInto(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var settings = App.Resolve<AEAssist4.Config.Configuration>().TargetSelector;
            settings.Enabled = dutyTargeting;
            settings.KeepCurrentTarget = true;
            settings.ExcludeIgnoreMarkedTargets = true;

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            if (configure is not null)
            {
                var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
                configure(ui);
                ui.PublishFrame();
            }
            combat.IsEnabled = true;
            if (proactiveAttack)
                combat.IsProactiveAttackEnabled = true;
            combat.IsAoeEnabled = !disableAoe;
            combat.IsBurstEnabled = !dutyTargeting;
            if (initialCommand is not null)
                Assert.True(combat.InvokeNamedCommand(initialCommand, invokerKey: null, initialCommandArgs), $"Command '{initialCommand}' failed.");

            var confirmed = new Dictionary<AttemptId, ActionAttempt>();
            for (var elapsed = 0; elapsed < duration; elapsed += FrameMs)
            {
                world.Advance(FrameMs);
                if (timeline is not null && world.Encounter.InCombat == true)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                if (countdownMs is { } countdown && elapsed < countdown && elapsed + FrameMs >= countdown)
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                foreach (var attempt in combat.Snapshot.Attempts)
                {
                    if (attempt.State == ActionAttemptState.Confirmed)
                        confirmed.TryAdd(attempt.Id, attempt);
                }
            }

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

    [Fact]
    public void BlackMageUiDeclaresSevenDefaultHiddenControlsAndMutations()
    {
        string[] expectedDefaultsOn =
        [
            "auto-ley-lines",
            "auto-retrace",
            "auto-manafont",
            "auto-triplecast",
            "auto-swiftcast",
            "auto-mobility",
        ];
        string[] expectedAll = [.. expectedDefaultsOn, "save-polyglot"];
        string[] expectedMutations =
        [
            "mut.auto_ley_lines.on", "mut.auto_ley_lines.off",
            "mut.auto_retrace.on", "mut.auto_retrace.off",
            "mut.auto_manafont.on", "mut.auto_manafont.off",
            "mut.auto_triplecast.on", "mut.auto_triplecast.off",
            "mut.auto_swiftcast.on", "mut.auto_swiftcast.off",
            "mut.auto_mobility.on", "mut.auto_mobility.off",
            "mut.save_polyglot.on", "mut.save_polyglot.off",
        ];

        Run(100, enemyCount: 1, duration: 100, configure: ui =>
        {
            foreach (var key in expectedDefaultsOn)
            {
                var read = ui.Snapshot.Controls.Read(key, SettingValueKind.Bool);
                Assert.Equal(SettingReadStatus.Found, read.Kind);
                Assert.True(read.Value.Bool, $"Expected '{key}' to default to true.");
            }

            var savePoly = ui.Snapshot.Controls.Read("save-polyglot", SettingValueKind.Bool);
            Assert.Equal(SettingReadStatus.Found, savePoly.Kind);
            Assert.False(savePoly.Value.Bool);

            var controlsPane = Assert.Single(ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            foreach (var key in expectedAll)
                Assert.Contains(key, controlsPane.DefaultHiddenKeys);

            var mutationKeys = ui.Definition.Mutations.Select(m => m.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var mut in expectedMutations)
                Assert.Contains(mut, mutationKeys);
        });
    }

    [Fact]
    public void AutoLeyLinesDisabledSuppressesAutomaticCastButExplicitCommandOverrides()
    {
        var disabledAttempts = Run(100, enemyCount: 1, duration: 20_000,
            configure: ui => ui.SetControl("auto-ley-lines", SettingValue.FromBool(false)));
        Assert.DoesNotContain(disabledAttempts, a => a.ActualId == BlackMageActions.LeyLines.CanonicalId);

        var commandAttempts = Run(100, enemyCount: 1, duration: 10_000,
            configure: ui => ui.SetControl("auto-ley-lines", SettingValue.FromBool(false)),
            initialCommand: "blm.use_leylines",
            initialCommandArgs: new Dictionary<string, TimelineValue>
            {
                ["window_ms"] = TimelineValue.FromInt64(10_000),
            });
        Assert.Contains(commandAttempts, a => a.ActualId == BlackMageActions.LeyLines.CanonicalId);
    }

    [Fact]
    public void AutoTriplecastAndSwiftcastDisabledHoldBothWhileMoving()
    {
        var attempts = Run(100, enemyCount: 1, duration: 8_000,
            prepare: world => world.SetPlayer(world.Player with { IsMoving = true }),
            configure: ui =>
            {
                ui.SetControl("auto-triplecast", SettingValue.FromBool(false));
                ui.SetControl("auto-swiftcast", SettingValue.FromBool(false));
            });

        Assert.DoesNotContain(attempts, a => a.ActualId == BlackMageActions.Triplecast.CanonicalId);
        Assert.DoesNotContain(attempts, a => a.ActualId == BlackMageActions.Swiftcast.CanonicalId);
    }

    [Fact]
    public void AutoManafontDisabledSkipsManafontAndTransitionsToBlizzardIII()
    {
        var attempts = Run(100, enemyCount: 1, duration: 10_000,
            prepare: world =>
            {
                world.SetPlayer(world.Player with { CurrentMp = 0 });
                world.SetGauge(new(JobGaugeKind.BlackMage, 1, null)
                {
                    BlackMage = new(0, 0, 3, 0, 0, 15_000, false, false, true, true)
                });
            },
            configure: ui =>
            {
                ui.SetControl("auto-manafont", SettingValue.FromBool(false));
                ui.SetControl("auto-ley-lines", SettingValue.FromBool(false));
            });

        Assert.DoesNotContain(attempts, a => a.ActualId == BlackMageActions.Manafont.CanonicalId);
        Assert.Contains(attempts, a => a.ActualId == BlackMageActions.BlizzardIII.CanonicalId);
    }

    [Fact]
    public void SavePolyglotHoldsOneStackWhileStationaryButSpendsWhenMoving()
    {
        void PrepareAf3WithOnePolyglot(SimulatedCombatWorld world)
        {
            world.SetPlayer(world.Player with { CurrentMp = 8_000 });
            world.SetGauge(new(JobGaugeKind.BlackMage, 1, null)
            {
                BlackMage = new(1, 0, 3, 0, 0, 25_000, false, false, true, true)
            });
        }

        void ConfigureHold(IRotationUiSession ui)
        {
            ui.SetControl("save-polyglot", SettingValue.FromBool(true));
            ui.SetControl("auto-ley-lines", SettingValue.FromBool(false));
            ui.SetControl("auto-manafont", SettingValue.FromBool(false));
        }

        var stationaryAttempts = Run(100, enemyCount: 1, duration: 2_000,
            prepare: PrepareAf3WithOnePolyglot,
            configure: ConfigureHold);
        Assert.DoesNotContain(stationaryAttempts, a => a.ActualId == BlackMageActions.Xenoglossy.CanonicalId);

        var movingAttempts = Run(100, enemyCount: 1, duration: 2_000,
            prepare: world =>
            {
                PrepareAf3WithOnePolyglot(world);
                world.SetPlayer(world.Player with { IsMoving = true });
            },
            configure: ConfigureHold);
        Assert.Contains(movingAttempts, a => a.ActualId == BlackMageActions.Xenoglossy.CanonicalId);
    }

    [Fact]
    public void PermanentStatusesWithZeroRemainingMsAreRecognizedWhileTimedZeroRemainingExpires()
    {
        // 复现 #383（及 #386 关联根因）：实战中常驻状态（云砧 3870 / 火苗 165 / 魔纹加持 738）的 RemainingMs 为 0，
        // 必须被正常识别；而定时状态（即刻 167 / 三连 1211 / 黑魔纹 737）在 RemainingMs == 0 时仍须按过期拦截（#362）。
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"];

        static ActionStateSnapshot WithLv90CastTimes(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "fire-iv" or "blizzard-iv" => state with { CastTimeMs = 2_000 },
            "despair" => state with { CastTimeMs = 3_000 },
            "fire-iii" or "blizzard-iii" => state with { CastTimeMs = 3_500 },
            "fire" or "blizzard" => state with { CastTimeMs = 2_500 },
            _ => state,
        };

        // 1. Lv90 U宫小怪：云砧 RemainingMs == 0 时应正常挂暴雷 (thunder-iii)。
        var af3Gauge = new BlackMageGauge(0, 0, 3, 3, 0, 20_000, false, false, true, true);
        var thunderFrame = BuildResolverFrame(frozen.ActionCatalog, af3Gauge, mp: 8_000, inCombat: true,
            level: 90,
            statuses: [new(1, BlackMageJobFacts.ThunderheadStatus, 1, 0, 1) { IsPermanent = true }],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: WithLv90CastTimes);
        frozen.Update?.Invoke(thunderFrame, lifecycleCtx);
        var thunderRes = gcd(thunderFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, thunderRes.Outcome);
        Assert.Equal("thunder-iii", thunderRes.Intent.ActionKey.Value);

        // 2. Lv90 移动中：火苗 RemainingMs == 0 时应使用火苗爆炎 (fire-iii)，绝不回退崩溃 (scathe)。
        var firestarterFrame = BuildResolverFrame(frozen.ActionCatalog, af3Gauge, mp: 8_000, inCombat: true,
            level: 90, moving: true,
            statuses: [new(1, BlackMageJobFacts.FirestarterStatus, 1, 0, 1) { IsPermanent = true }],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: WithLv90CastTimes);
        frozen.Update?.Invoke(firestarterFrame, lifecycleCtx);
        var firestarterRes = gcd(firestarterFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, firestarterRes.Outcome);
        Assert.Equal("fire-iii", firestarterRes.Intent.ActionKey.Value);

        // 3. 魔纹加持 (CircleOfPowerStatus) RemainingMs == 0 搭配有效黑魔纹应上报 ll_in_circle = true。
        var factSink = new FactCaptureSink();
        var factLifecycleCtx = new LifecycleContext(1, default, named: factSink);
        var circleFrame = BuildResolverFrame(frozen.ActionCatalog, af3Gauge, mp: 8_000, inCombat: true,
            level: 90,
            statuses:
            [
                new(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 1),
                new(1, BlackMageJobFacts.CircleOfPowerStatus, 1, 0, 1) { IsPermanent = true },
            ],
            actionOverride: WithLv90CastTimes);
        frozen.Update?.Invoke(circleFrame, factLifecycleCtx);
        Assert.True(factSink.TryGet("blm.ll_in_circle", out var inCircleFact) && inCircleFact.Bool);

        // 4. 定时瞬发增益 (Swiftcast/Triplecast) RemainingMs == 0 仍按过期处理，移动中不得误判为瞬发炽炎。
        var expiredSwiftFrame = BuildResolverFrame(frozen.ActionCatalog, af3Gauge, mp: 8_000, inCombat: true,
            level: 90, moving: true,
            statuses: [new(1, BlackMageJobFacts.SwiftcastStatus, 1, 0, 1)],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: state => WithLv90CastTimes(state) is var withCast && withCast.ActionKey.Value is "swiftcast" or "triplecast"
                ? withCast with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000, CurrentCharges = 0 }
                : withCast);
        frozen.Update?.Invoke(expiredSwiftFrame, lifecycleCtx);
        var expiredRes = gcd(expiredSwiftFrame, resolverCtx);
        AssertNotAction(expiredRes, "fire-iv");
    }

    [Fact]
    public void Lv90MovingInAstralFireOrUmbralIceYieldsScatheToSwiftcastOrTriplecast()
    {
        // 复现 #386：龙诗 90 级黑魔在移动且持有即刻/三连咏唱时，不应在 GCD 排队窗抢打崩溃 (scathe)，
        // 而应让位给空插即刻/三连以打出瞬发炽炎/绝望/爆炎；仅当全部瞬发手段耗尽时才回退崩溃。
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"];
        var idleOgcd = frozen.ResolverHandlers["Always:blackmage-idle-ogcd"];

        static ActionStateSnapshot WithLv90CastTimes(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "fire-iv" or "blizzard-iv" => state with { CastTimeMs = 2_000 },
            "despair" => state with { CastTimeMs = 3_000 },
            "fire-iii" or "blizzard-iii" => state with { CastTimeMs = 3_500 },
            "fire" or "blizzard" => state with { CastTimeMs = 2_500 },
            _ => state,
        };

        var af3Gauge = new BlackMageGauge(0, 0, 3, 2, 0, 20_000, false, false, true, true);

        // 1. AF3 有蓝、无瞬发 GCD，但即刻与三连就绪：GCD 排队窗内不打崩溃，空插窗开即刻咏唱。
        var afMovingQueueFrame = BuildResolverFrame(frozen.ActionCatalog, af3Gauge, mp: 6_000, inCombat: true,
            level: 90, moving: true, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: WithLv90CastTimes);
        afMovingQueueFrame = afMovingQueueFrame with
        {
            ExecutionWindow = afMovingQueueFrame.ExecutionWindow with { GcdRemainingMs = 350 }
        };
        frozen.Update?.Invoke(afMovingQueueFrame, lifecycleCtx);
        AssertNotAction(gcd(afMovingQueueFrame, resolverCtx), "scathe");

        var afMovingIdleFrame = BuildResolverFrame(frozen.ActionCatalog, af3Gauge, mp: 6_000, inCombat: true,
            level: 90, moving: true, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: WithLv90CastTimes);
        frozen.Update?.Invoke(afMovingIdleFrame, lifecycleCtx);
        AssertNotAction(gcd(afMovingIdleFrame, resolverCtx), "scathe");
        var swiftRes = idleOgcd(afMovingIdleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, swiftRes.Outcome);
        Assert.Equal("swiftcast", swiftRes.Intent.ActionKey.Value);

        // 2. AF3 绝望蓝量 (1200 MP，90 级绝望需 3.0s 读条)、即刻冷却但三连就绪：不打崩溃，开三连咏唱。
        var afLowMpFrame = BuildResolverFrame(frozen.ActionCatalog, af3Gauge, mp: 1_200, inCombat: true,
            level: 90, moving: true, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: state => WithLv90CastTimes(state) is var withCast && withCast.ActionKey.Value == "swiftcast"
                ? withCast with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 20_000 }
                : withCast);
        frozen.Update?.Invoke(afLowMpFrame, lifecycleCtx);
        AssertNotAction(gcd(afLowMpFrame, resolverCtx), "scathe");
        var tripleRes = idleOgcd(afLowMpFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tripleRes.Outcome);
        Assert.Equal("triplecast", tripleRes.Intent.ActionKey.Value);

        // 3. UI3 满心满蓝待出冰（星灵移位冷却中）移动且三连就绪：不打崩溃，开三连咏唱。
        var ui3Gauge = new BlackMageGauge(0, 3, 0, 3, 0, 20_000, false, true, false, true);
        var uiReadyMovingFrame = BuildResolverFrame(frozen.ActionCatalog, ui3Gauge, mp: 10_000, inCombat: true,
            level: 90, moving: true, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: state => WithLv90CastTimes(state) is var withCast && withCast.ActionKey.Value is "transpose" or "swiftcast"
                ? withCast with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 4_000 }
                : withCast);
        frozen.Update?.Invoke(uiReadyMovingFrame, lifecycleCtx);
        AssertNotAction(gcd(uiReadyMovingFrame, resolverCtx), "scathe");
        var uiTripleRes = idleOgcd(uiReadyMovingFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, uiTripleRes.Outcome);
        Assert.Equal("triplecast", uiTripleRes.Intent.ActionKey.Value);

        // 4. 所有瞬发手段均耗尽时（无悖论/通晓/火苗/云砧，即刻与三连均冷却），仍应回退崩溃止损。
        var noInstantsFrame = BuildResolverFrame(frozen.ActionCatalog, af3Gauge, mp: 6_000, inCombat: true,
            level: 90, moving: true, canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: state => WithLv90CastTimes(state) is var withCast && withCast.ActionKey.Value is "swiftcast" or "triplecast"
                ? withCast with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 20_000, CurrentCharges = 0 }
                : withCast);
        frozen.Update?.Invoke(noInstantsFrame, lifecycleCtx);
        var scatheFallback = gcd(noInstantsFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, scatheFallback.Outcome);
        Assert.Equal("scathe", scatheFallback.Intent.ActionKey.Value);

        // 5. 端到端 90 级模拟移动：持有即刻/三连咏唱时，移动窗口内应打出即刻/三连 + 炽炎，绝不打出崩溃。
        var movingAttempts = Run(90, enemyCount: 1, duration: 8_000,
            prepare: world =>
            {
                world.SetPlayer(world.Player with { CurrentMp = 8_000, IsMoving = true });
                world.SetGauge(new(JobGaugeKind.BlackMage, 1, null)
                {
                    BlackMage = new(0, 0, 3, 2, 0, 20_000, false, false, true, true)
                });
            },
            configure: ui => ui.SetControl("auto-ley-lines", SettingValue.FromBool(false)));
        Assert.DoesNotContain(movingAttempts, a => a.ActualId == BlackMageActions.Scathe.CanonicalId);
        Assert.Contains(movingAttempts, a =>
            a.ActualId == BlackMageActions.Swiftcast.CanonicalId
            || a.ActualId == BlackMageActions.Triplecast.CanonicalId);
        Assert.Contains(movingAttempts, a => a.ActualId == BlackMageActions.FireIV.CanonicalId);
    }

    [Fact]
    public void ConfirmedManualParadoxWaitsForFirestarterBeforeAnotherFireCast()
    {
        var frozen = LoadFrozenRotation();
        var lifecycle = new LifecycleContext(1, default);
        var resolver = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"];
        var id = BlackMageActions.Paradox.CanonicalId;
        var frame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 14_500, false, false, true, true),
            mp: 8_400, inCombat: true, level: 90, nowMs: 50_200, combatElapsedMs: 50_200,
            canSubmitGcd: true, canSubmitOgcd: false) with
        {
            ExecutionHistory = new(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("host.manual." + id), id,
                    1, 10, null, 50_100, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
                {
                    Origin = ExecutionOrigin.HostManual
                }
            })
        };
        frozen.Update?.Invoke(frame, lifecycle);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(frame, resolver).Outcome);
        var landed = frame with
        {
            Header = new(50_400, 1, 1),
            Statuses = new[] { new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 10_000, 1) }
        };
        frozen.Update?.Invoke(landed, lifecycle);
        Assert.Equal("fire-iii", gcd(landed, resolver).Intent.ActionKey.Value);
    }

    [Fact]
    public void Issue402_Af1WithZeroRemainingFirestarterPrefersFireIIIOverParadoxAndPendingFirestarterAvoidsAf1FireIV()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"];

        static ActionStateSnapshot WithCastTimes(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "fire-iv" or "blizzard-iv" => state with { CastTimeMs = 2_000 },
            "fire-iii" or "blizzard-iii" => state with { CastTimeMs = 3_500 },
            "ley-lines" or "amplifier" or "manafont" => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 40_000, CurrentCharges = 0 },
            _ => state,
        };

        // 1. AF1 + 火悖论就绪 + 永久火苗（RemainingMs == 0）：直接打火苗爆炎进 AF3，绝不先打悖论覆盖火苗。
        var af1BothFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 15_000, true, false, true, true),
            mp: 10_000, inCombat: true, level: 90, nowMs: 40_000, combatElapsedMs: 40_000,
            statuses: [new(1, BlackMageJobFacts.FirestarterStatus, 1, 0, 1) { IsPermanent = true }],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: WithCastTimes);
        frozen.Update?.Invoke(af1BothFrame, lifecycleCtx);
        var directF3p = gcd(af1BothFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, directF3p.Outcome);
        Assert.Equal("fire-iii", directF3p.Intent.ActionKey.Value);

        // 2. AF1 无火苗先打悖论 -> 服务端回包前（IsParadoxActive=false, Firestarter 未落地）：
        //    织入窗内不得因误判下发为 2s 火四而浪费三连/即刻；执行窗短窗内不得抢打 1 层火火四；火苗（RemainingMs == 0）落地后立即打火苗爆炎。
        var af1ParadoxFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 15_000, true, false, true, true),
            mp: 10_000, inCombat: true, level: 90, nowMs: 50_000, combatElapsedMs: 50_000,
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: WithCastTimes);
        frozen.Update?.Invoke(af1ParadoxFrame, lifecycleCtx);
        var paradoxRes = gcd(af1ParadoxFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, paradoxRes.Outcome);
        Assert.Equal("paradox", paradoxRes.Intent.ActionKey.Value);

        var weaveBeforeF3pFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 14_500, false, false, true, true),
            mp: 8_400, inCombat: true, level: 90, nowMs: 50_200, combatElapsedMs: 50_200,
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: WithCastTimes);
        frozen.Update?.Invoke(weaveBeforeF3pFrame, lifecycleCtx);
        var weaveOgcd = ogcd(weaveBeforeF3pFrame, resolverCtx);
        AssertNotAction(weaveOgcd, "triplecast");
        AssertNotAction(weaveOgcd, "swiftcast");

        var pendingGcdFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 14_200, false, false, true, true),
            mp: 8_400, inCombat: true, level: 90, nowMs: 50_600, combatElapsedMs: 50_600,
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: WithCastTimes);
        frozen.Update?.Invoke(pendingGcdFrame, lifecycleCtx);
        var pendingGcd = gcd(pendingGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, pendingGcd.Outcome);

        var f3pLandedFrame = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 13_800, false, false, true, true),
            mp: 8_400, inCombat: true, level: 90, nowMs: 51_000, combatElapsedMs: 51_000,
            statuses: [new(1, BlackMageJobFacts.FirestarterStatus, 1, 0, 1) { IsPermanent = true }],
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: WithCastTimes);
        frozen.Update?.Invoke(f3pLandedFrame, lifecycleCtx);
        var f3pRes = gcd(f3pLandedFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, f3pRes.Outcome);
        Assert.Equal("fire-iii", f3pRes.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(70)]
    [InlineData(90)]
    [InlineData(100)]
    public void Issue402_Af1WithoutFirestarterOrParadoxUpgradesWithFireIIIInsteadOfCastingAf1FireIV(byte level)
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:blackmage-gcd"];

        static ActionStateSnapshot WithCastTimes(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "fire-iv" or "blizzard-iv" => state with { CastTimeMs = 2_000 },
            "fire-iii" or "blizzard-iii" => state with { CastTimeMs = 3_500 },
            _ => state,
        };

        // AF1 + 3 UH + 10k MP 且无火苗、无悖论、无瞬发：先用火三升满 AF3，绝不在 1 层火下直接读火四。
        var af1HighMp = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 3, 0, 15_000, false, false, true, true),
            mp: 10_000, inCombat: true, level: level, nowMs: 60_000, combatElapsedMs: 60_000,
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: WithCastTimes);
        frozen.Update?.Invoke(af1HighMp, lifecycleCtx);
        var upgradeDecision = gcd(af1HighMp, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, upgradeDecision.Outcome);
        Assert.Equal("fire-iii", upgradeDecision.Intent.ActionKey.Value);

        // 对照：AF1 + 0 UH + 低蓝（2400 MP，不足承担 4000 MP 硬读火三后再打火四+绝望）时仍正常收尾火四。
        var af1LowMp = BuildResolverFrame(frozen.ActionCatalog,
            new BlackMageGauge(0, 0, 1, 0, 0, 15_000, false, false, true, true),
            mp: 2_400, inCombat: true, level: level, nowMs: 63_000, combatElapsedMs: 63_000,
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: WithCastTimes);
        frozen.Update?.Invoke(af1LowMp, lifecycleCtx);
        var lowMpDecision = gcd(af1LowMp, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, lowMpDecision.Outcome);
        Assert.Equal("fire-iv", lowMpDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void Issue402_TransposeInstantFireIIIDoesNotTransposeWhenInstantExpiresDuringAnimationLock()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:blackmage-ogcd"];
        var ui3Ready = new BlackMageGauge(0, 3, 0, 3, 0, 15_000, false, true, false, true);

        // Lv70 UI3 就绪、三连仅剩 500ms（<= 700ms 动画锁 + 150ms 余量）：不可星灵移位，避免动画锁内三连到期滞留 AF1。
        var expiringUiFrame = BuildResolverFrame(frozen.ActionCatalog, ui3Ready,
            mp: 10_000, inCombat: true, level: 70, nowMs: 50_000, combatElapsedMs: 50_000,
            statuses: [new(1, BlackMageJobFacts.TriplecastStatus, 1, 500, 1)],
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockManafont);
        frozen.Update?.Invoke(expiringUiFrame, lifecycleCtx);
        AssertNotAction(ogcd(expiringUiFrame, resolverCtx), "transpose");

        // 对照：三连剩余 1500ms（> 850ms）可安全星灵移位接瞬发 AF1 火三。
        var validUiFrame = BuildResolverFrame(frozen.ActionCatalog, ui3Ready,
            mp: 10_000, inCombat: true, level: 70, nowMs: 50_500, combatElapsedMs: 50_500,
            statuses: [new(1, BlackMageJobFacts.TriplecastStatus, 1, 1_500, 1)],
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: BlockManafont);
        frozen.Update?.Invoke(validUiFrame, lifecycleCtx);
        var validDecision = ogcd(validUiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, validDecision.Outcome);
        Assert.Equal("transpose", validDecision.Intent.ActionKey.Value);
    }

    private static Vector3 PackPosition(int index) => index switch
    {
        0 => new(-7, 0, 0),
        1 => new(8, 0, 0), 2 => new(10, 0, 3.5f), 3 => new(10, 0, -3.5f),
        4 => new(0, 0, 8), 5 => new(0.5f, 0, 15), 6 => new(-0.5f, 0, 22),
        7 => new(0, 0, -12), 8 => new(3.5f, 0, -14), _ => new(-3.5f, 0, -14)
    };

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }

    private sealed class FactCaptureSink : INamedValueSink
    {
        private readonly Dictionary<string, SettingValue> _values = new(StringComparer.Ordinal);
        public void SetFact(string name, SettingValue value) => _values[name] = value;
        public bool TryGet(string name, out SettingValue value) => _values.TryGetValue(name, out value);
    }

    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }
}
