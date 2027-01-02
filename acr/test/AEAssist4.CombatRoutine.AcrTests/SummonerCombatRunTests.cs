using System.Numerics;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Summoner;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过真实包加载与宿主调度验证召唤师 7.58 从起手、亚灵神轮转、蛮神调度到减伤命令的完整行为。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class SummonerCombatRunTests
{
    private const ulong Dummy = 10;
    private const ulong Ally = 2;
    private const int FrameMs = 50;
    private const string PackageFolder = "SummonerAI";
    private const string RotationKey = "AEAssist.ACR.SummonerAI::ai.smn";

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void OnlySummonsCarbuncleOutOfCombatByDefault(int enemyCount)
    {
        var attempts = Run(100, enemyCount, duration: 10_000, startsOutOfCombat: true);

        var summon = Assert.Single(attempts);
        Assert.Equal(25798u, summon.ActualId);
        Assert.Equal(1ul, summon.TargetObjectId);
    }

    [Fact]
    public void ProactiveAttackPullsWithRuinAfterSummoningCarbuncle()
    {
        var attempts = Run(100, enemyCount: 1, duration: 10_000, startsOutOfCombat: true,
            enableProactiveAttack: true);

        Assert.Equal(25798u, attempts[0].ActualId);
        Assert.Equal(1ul, attempts[0].TargetObjectId);
        Assert.Equal(3579u, attempts[1].ActualId);
        Assert.Equal(Dummy, attempts[1].TargetObjectId);
    }

    [Fact]
    public void AlreadyEngagedTargetAllowsRuinWithoutProactiveAttack()
    {
        var attempts = Run(100, enemyCount: 1, duration: 5_000, startsOutOfCombat: true, prepare: world =>
        {
            world.SetGauge(ReadyCarbuncleGauge());
            var entities = world.Entities.ToArray();
            entities[1] = entities[1] with { Snapshot = entities[1].Snapshot with { InCombat = true } };
            world.SetEntities(entities);
        });

        Assert.Equal(3579u, attempts[0].ActualId);
        Assert.Equal(Dummy, attempts[0].TargetObjectId);
        Assert.InRange(attempts[0].SubmittedAtMs, 0, 600);
    }

    [Fact]
    public void CountdownSummonsCarbunclePrecastsRuinAndOpensWithSolarBahamutBurst()
    {
        var attempts = Run(100, enemyCount: 1, duration: 48_000, countdownMs: 15_000);
        var gcds = attempts.Where(x => x.ActionKind == ActionKind.Gcd).ToArray();

        Assert.Equal(25798u, gcds[0].ActualId); // 宝石兽召唤
        Assert.Equal(3579u, gcds[1].ActualId); // 毁荡预读开怪
        Assert.Equal(Dummy, gcds[1].TargetObjectId);
        Assert.True(gcds[1].SubmittedAtMs < 15_000);
        Assert.Equal(36992u, gcds[2].ActualId); // 烈日龙神召唤

        var searing = Assert.Single(attempts, x => x.ActualId == 25801);
        Assert.Contains(attempts, x => x.ActualId == 36991 && x.SubmittedAtMs >= searing.SubmittedAtMs); // 灼热之闪
        Assert.Contains(attempts, x => x.ActualId == 36998); // 烈日龙神迸发
        Assert.Contains(attempts, x => x.ActualId == 36996); // 烈日核爆
        Assert.Contains(attempts, x => x.ActualId == 16508); // 能量吸收
        Assert.Contains(attempts, x => x.ActualId == 36990); // 坏死爆发
        Assert.Contains(attempts, x => x.ActualId == 25839); // 土神召唤II
        Assert.Contains(attempts, x => x.ActualId == 25836); // 山崩
    }

    [Fact]
    public void SustainedCombatExecutesSolarBahamutBahamutSolarBahamutPhoenixCycle()
    {
        var attempts = Run(100, enemyCount: 1, duration: 205_000, prepare: world =>
        {
            world.SetGauge(ReadyCarbuncleGauge());
            world.DeclareParty(SimulatedPartySpec.Default);
        }, inspect: world =>
        {
            Assert.True(world.PartyBuffDamage > 0, "Expected Searing Light (+5% party damage) to contribute party buff damage.");
        });

        var demis = attempts
            .Where(x => x.ActualId is 36992u or 7427u or 25831u)
            .Select(x => x.ActualId)
            .ToArray();
        Assert.Equal(new uint[] { 36992, 7427, 36992, 25831 }, demis);

        var searings = attempts.Where(x => x.ActualId == 25801).ToArray();
        Assert.Equal(2, searings.Length);
        Assert.InRange(searings[1].SubmittedAtMs - searings[0].SubmittedAtMs, 118_000, 125_000);
        Assert.Contains(attempts, x => x.ActualId == 7429); // 龙神迸发
        Assert.Contains(attempts, x => x.ActualId == 3582); // 死星核爆
        Assert.Contains(attempts, x => x.ActualId == 16516); // 不死鸟迸发
        Assert.Contains(attempts, x => x.ActualId == 16514); // 灵泉之炎
        Assert.Contains(attempts, x => x.ActualId == 25830); // 苏生之炎
    }

    [Theory]
    [InlineData(1, 163u, 0u)]
    [InlineData(30, 172u, 181u)]
    [InlineData(60, 25820u, 3582u)]
    [InlineData(70, 7427u, 7429u)]
    [InlineData(80, 25831u, 16516u)]
    [InlineData(100, 36992u, 36998u)]
    public void LevelSyncUsesNativeRanksAndCapabilities(byte level, uint expectedPrimary, uint expectedSecondary)
    {
        var attempts = Run(level, enemyCount: 1, duration: 18_000, prepare: world =>
        {
            if (level >= 6)
                world.SetGauge(ReadyCarbuncleGauge(isPhoenixReady: level == 80));
        });

        Assert.Contains(attempts, x => x.ActualId == expectedPrimary);
        if (expectedSecondary != 0)
            Assert.Contains(attempts, x => x.ActualId == expectedSecondary);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThreeTargetsRespectAoeDisableSwitch(bool disableAoe)
    {
        var attempts = Run(100, enemyCount: 3, duration: 15_000, disableAoe: disableAoe, prepare: world =>
        {
            world.SetGauge(ReadyCarbuncleGauge());
        });

        if (disableAoe)
        {
            Assert.DoesNotContain(attempts, x => x.ActualId is 36995u or 3578u or 16510u or 25833u);
            Assert.Contains(attempts, x => x.ActualId == 36994u); // 灵极脉冲
            Assert.Contains(attempts, x => x.ActualId == 36990u); // 坏死爆发
        }
        else
        {
            Assert.Contains(attempts, x => x.ActualId == 36995u); // 灵极核爆
            Assert.Contains(attempts, x => x.ActualId == 3578u); // 痛苦核爆
            Assert.Contains(attempts, x => x.ActualId == 16510u); // 能量抽取
        }
    }

    [Theory]
    [InlineData(60, 2, SummonerAttunement.Titan, 25818u)]
    [InlineData(60, 3, SummonerAttunement.Titan, 25815u)]
    [InlineData(72, 3, SummonerAttunement.Garuda, 25825u)]
    [InlineData(74, 3, SummonerAttunement.Garuda, 25829u)]
    [InlineData(74, 3, SummonerAttunement.None, 25826u)]
    [InlineData(93, 3, SummonerAttunement.None, 25826u)]
    [InlineData(94, 3, SummonerAttunement.None, 3579u)]
    public void SyncedFillerUsesTheStrongerRankForThePack(byte level, int enemies, SummonerAttunement type, uint expected)
    {
        // 短尾轴排除下一轮亚灵神，直接观察对应等级的填充选择。
        var attempts = Run(level, enemies, duration: 2_400, timeline: new TimelineSchedule(2_900, [], [], [], []),
            prepare: world =>
            {
                var payload = ReadyCarbuncleGauge();
                var gauge = payload.Summoner.GetValueOrDefault();
                world.SetGauge(payload with
                {
                    Summoner = type == SummonerAttunement.None ? gauge : gauge with
                    {
                        Attunement = 1, AttunementType = type, AttunementRemainingMs = 3_000,
                        IsTitanAttuned = type == SummonerAttunement.Titan,
                        IsGarudaAttuned = type == SummonerAttunement.Garuda
                    }
                });
            });

        Assert.Equal(expected, attempts.First(x => x.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void DualSummonerDoesNotDelaySearingLightWhenAllyHasActiveBuff()
    {
        const ulong allySummoner = 23;
        const int expiresAt = 16_000;
        var attempts = Run(100, enemyCount: 1, duration: 28_000, prepare: world =>
        {
            world.SetGauge(ReadyCarbuncleGauge());
            world.SetParty([new(2, allySummoner, JobId.Summoner, 100, 100, 100, 10_000, 10_000, false)]);
            world.SetStatuses([new(world.Player.ObjectId, 2703, allySummoner, expiresAt, 1)]);
        });

        var searing = Assert.Single(attempts, x => x.ActualId == 25801);
        Assert.True(searing.SubmittedAtMs < expiresAt,
            $"Searing Light should not wait for ally Searing Light; submitted at {searing.SubmittedAtMs}ms.");
    }

    [Fact]
    public void TimelineBurstWindowsHoldSearingLightUntilAllowedWindow()
    {
        var timeline = new TimelineSchedule(
            35_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(12_000, 30_000, TimelineBurstMode.Allowed)]);
        var attempts = Run(100, enemyCount: 1, duration: 20_000, timeline: timeline, prepare: world =>
        {
            world.SetGauge(ReadyCarbuncleGauge());
        });

        var searing = Assert.Single(attempts, x => x.ActualId == 25801);
        Assert.InRange(searing.SubmittedAtMs, 12_000, 17_000);
    }

    [Fact]
    public void MitigationAndStandardizedCommandsResolveExpectedActions()
    {
        Run(100, 1, 0, inspectRotation: (rotation, epoch) =>
        {
            Assert.Contains(rotation.NamedCommands, c => c.Name == "mit.party.addle" && c.Spec is not null);
            Assert.Contains(rotation.NamedCommands, c => c.Name == "mit.self.radiant_aegis" && c.Spec is not null);
            Assert.Contains(rotation.NamedCommands, c => c.Name == "util.anti_kb" && c.Spec is not null);

            var frame = MitigationFrame(rotation);
            var addleCmd = rotation.InvokeNamedCommand(frame, "mit.party.addle", epoch);
            Assert.Equal(NamedCommandOutcome.Execute, addleCmd.Outcome);
            Assert.Equal("addle", addleCmd.Intent.ActionKey.Value);
            var aegisCmd = rotation.InvokeNamedCommand(frame, "mit.self.radiant_aegis", epoch);
            Assert.Equal(NamedCommandOutcome.Execute, aegisCmd.Outcome);
            Assert.Equal("radiant-aegis", aegisCmd.Intent.ActionKey.Value);
            var kbCmd = rotation.InvokeNamedCommand(frame, "util.anti_kb", epoch);
            Assert.Equal(NamedCommandOutcome.Execute, kbCmd.Outcome);
            Assert.Equal("surecast", kbCmd.Intent.ActionKey.Value);

            var request = new MitigationRequest(Dummy, 42, 2_800);
            Assert.Equal(new MitigationAction(new("addle"), ActionTarget.ForObjectId(Dummy)),
                rotation.ResolveMitigation(frame, request, epoch));

            // 已有昏乱时避让，改用守护之光自保或跳过。
            var addledFrame = frame with { Statuses = new[] { new StatusSnapshot(Dummy, 1203, Ally, 6_000, 1) } };
            Assert.Null(rotation.ResolveMitigation(addledFrame, request, epoch));

            // 超出昏乱射程时回落到守护之光。
            var farFrame = MitigationFrame(rotation, casterDistance: 40);
            Assert.Equal(new MitigationAction(new("radiant-aegis"), ActionTarget.Self),
                rotation.ResolveMitigation(farFrame, request, epoch));
        });
    }

    [Fact]
    public void JobDefinitionExposesExpectedMetadataCustomFieldsAndFactsHash()
    {
        var pack = JobCatalog.For(JobId.Summoner)!;
        Assert.Equal("summoner", pack.Id);
        Assert.Equal(JobId.Summoner, pack.Job);
        Assert.Equal(JobGaugeKind.Summoner, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Summoner.SummonerJobFacts.ComputeFactsHash(), pack.FactsHash);

        var expectedFields = new[] { "attunement", "attunementType", "aetherflow", "summonRemainingMs", "readyMask" };
        Assert.Equal(expectedFields, pack.World.CustomGaugeFields.Select(f => f.Name));
        Assert.Equal(expectedFields, pack.Client.TimelineGaugeFields);

        var model = pack.World.CreateGaugeModel();
        Assert.True(model.TryWriteCustomField(0, 3));
        Assert.True(model.TryWriteCustomField(1, (int)SummonerAttunement.Titan));
        Assert.True(model.TryWriteCustomField(2, 2));
        Assert.True(model.TryWriteCustomField(3, 12_500));
        Assert.True(model.TryWriteCustomField(4, 0b11101));

        var payload = model.GetPayload();
        Assert.True(pack.Client.TryReadTimelineField(payload, "attunement", out var attune) && attune == 3);
        Assert.True(pack.Client.TryReadTimelineField(payload, "attunementType", out var type) && type == 2);
        Assert.True(pack.Client.TryReadTimelineField(payload, "aetherflow", out var flow) && flow == 2);
        Assert.True(pack.Client.TryReadTimelineField(payload, "summonRemainingMs", out var rem) && rem == 12_500);
        Assert.True(pack.Client.TryReadTimelineField(payload, "readyMask", out var mask) && mask == 0b11101);
        Assert.Equal(5, pack.Client.StatsDebugFields.Count);
    }

    [Fact]
    public void WorldSimulationAppliesIntelligencePotionFurtherRuin60sAndNoPhantomDemiStatuses()
    {
        var pack = JobCatalog.For(JobId.Summoner)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Intelligence.ActionId, potion.ActionId);
        Assert.Contains(pack.World.DamageModifiers, m => m == SimulatedPotions.MedicatedModifier);

        var actions = pack.World.ActionsForLevel(100);
        foreach (var demiId in new[]
        {
            SummonerActions.DreadwyrmTrance.CanonicalId,
            SummonerActions.SummonBahamut.CanonicalId,
            SummonerActions.SummonPhoenix.CanonicalId
        })
        {
            var spec = actions.Single(a => a.ActionId == demiId);
            if (spec.AppliedStatuses is { } statuses)
                Assert.DoesNotContain(statuses, s => s.StatusId is 3228 or 3229);
        }

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Summoner, Level = 100, Role = JobRole.MagicDps });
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
        world.SetGauge(ReadyCarbuncleGauge());

        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Dummy);

        // 1. Energy Drain grants Further Ruin (2701) for 60_000ms via AppliedStatuses.
        Assert.True(world.TryUseAction(SummonerActions.EnergyDrain.CanonicalId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.True(world.TryGetStatus(SummonerJobFacts.FurtherRuinStatus, (uint)world.Player.ObjectId, out var furtherRemaining));
        Assert.InRange(furtherRemaining, 59_000, 60_000);

        // 2. Intelligence Potion grants Medicated (49) and 1.10x damage modifier.
        world.Advance(400);
        Assert.True(world.TryUseAction(potion.ActionId, MemApiActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);

        var beforeWeighted = world.TotalWeightedPotency;
        Assert.True(world.TryUseAction(SummonerActions.RuinIV.CanonicalId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        var ruin4Weighted = world.TotalWeightedPotency - beforeWeighted;
        Assert.InRange(ruin4Weighted, 520 * 1.099, 520 * 1.101);

        // 3. Summon Solar Bahamut does not apply phantom status 3228 or 3229.
        world.Advance(2_600);
        Assert.True(world.TryUseAction(SummonerActions.SummonSolarBahamut.CanonicalId, MemApiActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.False(world.TryGetStatus(3228, (uint)world.Player.ObjectId, out _));
        Assert.False(world.TryGetStatus(3229, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void IdleMovementTriggersSwiftcastViaAlwaysLaneWhenNoInstantGcdReady()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new SummonerGauge(
            0, 0, 0, 0, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);

        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, moving: true,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true,
            actionOverride: state =>
            {
                if (state.ActionKey.Value is "ruin" or "outburst")
                    return state with { CastTimeMs = 1_500 };
                if (state.ActionKey.Value == "swiftcast")
                    return state;
                return state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 };
            });
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Always:summoner-idle-ogcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("swiftcast", decision.Intent.ActionKey.Value);
        Assert.True(decision.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        var noSmart = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            ["smart-swiftcast"] = SettingValue.FromBool(false)
        });
        AssertNotAction(frozen.ResolverHandlers["Always:summoner-idle-ogcd"](frame, noSmart), "swiftcast");
    }

    [Fact]
    public void MovementWithReadyPrimalSummonDoesNotPanicCastSwiftcast()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new SummonerGauge(
            0, 0, 0, 0, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: true, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);

        static ActionStateSnapshot OnlyTopazAndSwiftReady(ActionStateSnapshot state)
        {
            if (state.ActionKey.Value is "ruin" or "outburst")
                return state with { CastTimeMs = 1_500 };
            if (state.ActionKey.Value is "summon-topaz" or "swiftcast")
                return state;
            return state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 };
        }

        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, moving: true,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: OnlyTopazAndSwiftReady);
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](ogcdFrame, resolverCtx), "swiftcast");

        var idleFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, moving: true,
            canSubmitGcd: true, canSubmitOgcd: false, ogcdQueueOpen: true, actionOverride: OnlyTopazAndSwiftReady);
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Always:summoner-idle-ogcd"](idleFrame, resolverCtx), "swiftcast");

        var gcdDecision = frozen.ResolverHandlers["Gcd:summoner-gcd"](idleFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("summon-topaz", gcdDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OutOfCombatDoesNotSummonCarbuncleWhenDutyCompleteOrDisabled()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var gauge = new SummonerGauge(
            0, 0, 0, 0, false,
            SummonerPet.None, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);

        var completeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false, targetInCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, dutyState: DutyState.Complete);
        frozen.Update?.Invoke(completeFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision,
            frozen.ResolverHandlers["Pull:summoner-pull"](completeFrame, new ResolverContext(1, default)).Outcome);

        var activeFrame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: false, targetInCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, dutyState: DutyState.InProgress);
        frozen.Update?.Invoke(activeFrame, lifecycleCtx);
        var defaultPull = frozen.ResolverHandlers["Pull:summoner-pull"](activeFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, defaultPull.Outcome);
        Assert.Equal("summon-carbuncle", defaultPull.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonTrashDyingPackHoldsSearingLightDemiAndSlipstream()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var dyingPack = BuildHostilePack(3, inCombat: true, hp: 20_000, maxHp: 100_000);

        var demiGauge = new SummonerGauge(
            0, 0, 0, 0, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: true, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);
        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, demiGauge, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack);
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](ogcdFrame, resolverCtx);
        AssertNotAction(ogcdDecision, "searing-light");
        AssertNotAction(ogcdDecision, "energy-drain");
        AssertNotAction(ogcdDecision, "energy-siphon");

        var gcdDemiFrame = BuildResolverFrame(frozen.ActionCatalog, demiGauge, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false, isDungeon: true, inBossBattle: false, entities: dyingPack);
        frozen.Update?.Invoke(gcdDemiFrame, lifecycleCtx);
        var gcdDemiDecision = frozen.ResolverHandlers["Gcd:summoner-gcd"](gcdDemiFrame, resolverCtx);
        AssertNotAction(gcdDemiDecision, "summon-solar-bahamut");
        AssertNotAction(gcdDemiDecision, "summon-bahamut");
        AssertNotAction(gcdDemiDecision, "summon-phoenix");

        var garudaGauge = new SummonerGauge(
            2, 0, 0, 15_000, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.Garuda,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: true);
        StatusSnapshot[] garudaStatuses = [new(1, 2725, 1, 25_000, 1)];
        var garudaOgcdFrame = BuildResolverFrame(frozen.ActionCatalog, garudaGauge, inCombat: true,
            statuses: garudaStatuses, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            actionOverride: s => s.ActionKey.Value is "searing-light" or "energy-drain" or "energy-siphon"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(garudaOgcdFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](garudaOgcdFrame, resolverCtx), "swiftcast");

        var garudaGcdFrame = BuildResolverFrame(frozen.ActionCatalog, garudaGauge, inCombat: true,
            statuses: garudaStatuses, canSubmitGcd: true, canSubmitOgcd: false,
            isDungeon: true, inBossBattle: false, entities: dyingPack,
            actionOverride: s => s.ActionKey.Value is "crimson-cyclone" or "crimson-strike"
                or "summon-solar-bahamut" or "summon-bahamut" or "summon-phoenix"
                or "dreadwyrm-trance" or "aethercharge"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s);
        frozen.Update?.Invoke(garudaGcdFrame, lifecycleCtx);
        var garudaGcdDecision = frozen.ResolverHandlers["Gcd:summoner-gcd"](garudaGcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, garudaGcdDecision.Outcome);
        Assert.Equal("emerald-catastrophe", garudaGcdDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void UnreachableAllyIsSkippedForRekindle()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        PartyMemberSnapshot[] party =
        [
            new(1, 1, JobId.Summoner, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                PositionYalms = Vector3.Zero,
                IsTargetable = true
            },
            new(2, Ally, JobId.Warrior, 100, 40_000, 100_000, 10_000, 10_000, false)
            {
                PositionYalms = new Vector3(0, 0, 15),
                IsTargetable = true
            }
        ];

        static ActionStateSnapshot OnlyRekindleReady(ActionStateSnapshot state) =>
            state.ActionKey.Value == "rekindle"
                ? state with { Availability = Availability.Available, IsUnlocked = true, IsUsable = true, IsOffCooldown = true }
                : state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 };

        var midPhoenixGauge = new SummonerGauge(
            0, 0, 12_000, 0, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);
        var midFrame = BuildResolverFrame(frozen.ActionCatalog, midPhoenixGauge, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, party: party, actionOverride: OnlyRekindleReady);
        var spyMid = new ReachabilitySpyFrame(midFrame,
            (action, targetId) => action.Value == "rekindle" && targetId == Ally ? false : null);

        frozen.Update?.Invoke(spyMid, lifecycleCtx);
        var midDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](spyMid, resolverCtx);
        Assert.Equal(ResolverOutcome.NoDecision, midDecision.Outcome);

        var endingPhoenixGauge = midPhoenixGauge with { SummonRemainingMs = 4_000 };
        var endFrame = BuildResolverFrame(frozen.ActionCatalog, endingPhoenixGauge, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, party: party, actionOverride: OnlyRekindleReady);
        var spyEnd = new ReachabilitySpyFrame(endFrame,
            (action, targetId) => action.Value == "rekindle" && targetId == Ally ? false : null);

        frozen.Update?.Invoke(spyEnd, lifecycleCtx);
        var endDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](spyEnd, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, endDecision.Outcome);
        Assert.Equal("rekindle", endDecision.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.Self, endDecision.Intent.Target);
    }

    [Theory]
    [InlineData(false, 0, Ally + 1)]
    [InlineData(true, 5_001, Ally + 1)]
    [InlineData(true, 5_000, Ally)]
    [InlineData(null, 0, Ally)]
    public void RekindleSelectsLowestTargetableUnblockedAlly(bool? targetable, long blockedUntil, ulong expectedTarget)
    {
        var frozen = LoadFrozenRotation();
        var injured = new PartyMemberSnapshot(2, Ally, JobId.Warrior, 100, 40, 100, 0, 0, false)
        {
            PositionYalms = new Vector3(0, 0, 15), IsTargetable = targetable
        };
        var gauge = new SummonerGauge(
            0, 0, 12_000, 0, true, SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None, false, false, false, false, false, false, false, false);
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            party: [injured, injured with { Slot = 3, ObjectId = Ally + 1, CurrentHp = 60, IsTargetable = true }],
            actionOverride: state => state.ActionKey.Value == "rekindle"
                ? state with { Availability = Availability.Available, IsUnlocked = true, IsUsable = true, IsOffCooldown = true }
                : state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }) with
        {
            BlockedTargets = new[] { new BlockedTarget(Ally, blockedUntil) }
        };
        var spy = new ReachabilitySpyFrame(frame, (_, _) => true);
        frozen.Update?.Invoke(spy, new LifecycleContext(1, default));
        var decision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](spy, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("rekindle", decision.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(expectedTarget), decision.Intent.Target);
    }

    [Fact]
    public void MovingHoldsCrimsonCycloneWhenAmpleFavorAndAllowsWhenUrgentDisabledOrStationary()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var defaultCtx = new ResolverContext(1, default);
        var allowMovingCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            ["hold-crimson-cyclone-moving"] = SettingValue.FromBool(false)
        });
        var ifritGauge = new SummonerGauge(
            2, 0, 0, 20_000, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.Ifrit,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: true, IsTitanAttuned: false, IsGarudaAttuned: false);

        static ActionStateSnapshot OnlyIfritSkillsReady(ActionStateSnapshot state) =>
            state.ActionKey.Value is "crimson-cyclone" or "ruby-rite" or "ruin"
                ? state
                : state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 };

        var ampleStatuses = new[] { new StatusSnapshot(1, 2724, 1, 20_000, 1) };
        var movingAmpleFrame = BuildResolverFrame(frozen.ActionCatalog, ifritGauge, inCombat: true,
            statuses: ampleStatuses, moving: true, canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: OnlyIfritSkillsReady);
        frozen.Update?.Invoke(movingAmpleFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:summoner-gcd"](movingAmpleFrame, defaultCtx), "crimson-cyclone");

        var movingAllowed = frozen.ResolverHandlers["Gcd:summoner-gcd"](movingAmpleFrame, allowMovingCtx);
        Assert.Equal(ResolverOutcome.Execute, movingAllowed.Outcome);
        Assert.Equal("crimson-cyclone", movingAllowed.Intent.ActionKey.Value);

        var urgentStatuses = new[] { new StatusSnapshot(1, 2724, 1, 3_000, 1) };
        var movingUrgentFrame = BuildResolverFrame(frozen.ActionCatalog, ifritGauge with { AttunementRemainingMs = 3_000 },
            inCombat: true, statuses: urgentStatuses, moving: true, canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: OnlyIfritSkillsReady);
        frozen.Update?.Invoke(movingUrgentFrame, lifecycleCtx);
        var urgentDecision = frozen.ResolverHandlers["Gcd:summoner-gcd"](movingUrgentFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, urgentDecision.Outcome);
        Assert.Equal("crimson-cyclone", urgentDecision.Intent.ActionKey.Value);

        var stationaryFrame = BuildResolverFrame(frozen.ActionCatalog, ifritGauge, inCombat: true,
            statuses: ampleStatuses, moving: false, canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: OnlyIfritSkillsReady);
        frozen.Update?.Invoke(stationaryFrame, lifecycleCtx);
        var stationaryDecision = frozen.ResolverHandlers["Gcd:summoner-gcd"](stationaryFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, stationaryDecision.Outcome);
        Assert.Equal("crimson-cyclone", stationaryDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void LeftoverPrimalFavorsAndAttunementDoNotDelayDemiSummon()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new SummonerGauge(
            2, 0, 0, 2_000, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.Ifrit,
            IsBahamutReady: true, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: true, IsTitanAttuned: false, IsGarudaAttuned: false);
        var favorStatuses = new[]
        {
            new StatusSnapshot(1, 2725, 1, 20_000, 1),
            new StatusSnapshot(1, 4403, 1, 20_000, 1)
        };
        var nearTarget = new[]
        {
            new EntitySnapshot(
                Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 2.5f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null)
        };
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            statuses: favorStatuses, canSubmitGcd: true, canSubmitOgcd: false, entities: nearTarget);
        frozen.Update?.Invoke(frame, lifecycleCtx);

        var decision = frozen.ResolverHandlers["Gcd:summoner-gcd"](frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("summon-solar-bahamut", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void SwiftcastUsesForecastDuringGcdRollAndRespectsDemiPriority()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // P-13: GCD 转圈期间移动且下一发顺发 SummonTopaz 即将转好，不得抢交即刻咏唱。
        var titanReadyGauge = new SummonerGauge(
            0, 0, 0, 0, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: true, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);
        var rollingGcdFrame = BuildResolverFrame(frozen.ActionCatalog, titanReadyGauge, inCombat: true,
            moving: true, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state =>
            {
                if (state.ActionKey.Value == "swiftcast")
                    return state;
                if (state.ActionKey.Value is "summon-topaz" or "ruin")
                    return state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 1_200 };
                return state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 };
            });
        frozen.Update?.Invoke(rollingGcdFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](rollingGcdFrame, resolverCtx), "swiftcast");

        // P-06: 静止风神阶段优先用即刻覆盖螺旋气流读条；但亚灵神已就绪时不得浪费即刻。
        var garudaGauge = new SummonerGauge(
            4, 0, 0, 20_000, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.Garuda,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: true);
        var garudaStatuses = new[] { new StatusSnapshot(1, 2725, 1, 20_000, 1) };

        var garudaNoDemiFrame = BuildResolverFrame(frozen.ActionCatalog, garudaGauge, inCombat: true,
            statuses: garudaStatuses, moving: false, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state => state.ActionKey.Value switch
            {
                "slipstream" => state with { CastTimeMs = 3_000 },
                "swiftcast" or "emerald-rite" => state,
                _ => state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update?.Invoke(garudaNoDemiFrame, lifecycleCtx);
        var swiftDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](garudaNoDemiFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, swiftDecision.Outcome);
        Assert.Equal("swiftcast", swiftDecision.Intent.ActionKey.Value);

        var garudaWithDemiFrame = BuildResolverFrame(frozen.ActionCatalog, garudaGauge with { IsBahamutReady = true },
            inCombat: true, statuses: garudaStatuses, moving: false, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state => state.ActionKey.Value switch
            {
                "slipstream" => state with { CastTimeMs = 3_000 },
                "swiftcast" or "summon-solar-bahamut" => state,
                _ => state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update?.Invoke(garudaWithDemiFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](garudaWithDemiFrame, resolverCtx), "swiftcast");
    }

    [Fact]
    public void DisablingAutoSwiftcastMasterToggleReservesItForManualUse()
    {
        var attempts = Run(100, enemyCount: 1, duration: 190_000, configure: ui =>
        {
            Assert.True(ui.SetControl("auto-swiftcast", SettingValue.FromBool(false)));
            Assert.True(ui.SetSetting("garuda-swiftcast", SettingValue.FromBool(true)));
            Assert.True(ui.SetSetting("ifrit-swiftcast", SettingValue.FromBool(true)));
            Assert.True(ui.SetSetting("smart-swiftcast", SettingValue.FromBool(true)));
        });
        Assert.DoesNotContain(attempts, a => a.ActualId == 7561);
        Assert.Contains(attempts, a => a.ActualId == 25837 && a.ExpectedCastTimeMs > 0);
        Assert.Contains(attempts, a => a.ActualId == 25823 && a.ExpectedCastTimeMs > 0);
    }

    [Fact]
    public void DisablingAllSwiftcastControlsReservesItForManualUse()
    {
        var attempts = Run(100, enemyCount: 1, duration: 190_000, configure: ui =>
        {
            Assert.True(ui.SetSetting("garuda-swiftcast", SettingValue.FromBool(false)));
            Assert.True(ui.SetSetting("ifrit-swiftcast", SettingValue.FromBool(false)));
            Assert.True(ui.SetSetting("smart-swiftcast", SettingValue.FromBool(false)));
        });
        Assert.DoesNotContain(attempts, a => a.ActualId == 7561);
        Assert.Contains(attempts, a => a.ActualId == 25837 && a.ExpectedCastTimeMs > 0);
        Assert.Contains(attempts, a => a.ActualId == 25823 && a.ExpectedCastTimeMs > 0);
    }

    [Theory]
    [InlineData(100, 1, 25823u)] // 红宝石之仪
    [InlineData(100, 4, 25832u)] // 四目标范围魔法
    [InlineData(50, 1, 25811u)]  // 等级同步
    public void IfritSwiftcastWeavesBeforeTheNextRubySpell(byte level, int enemies, uint rubyId)
    {
        var attempts = Run(level, enemies, duration: 65_000, configure: ui =>
        {
            Assert.True(ui.SetSetting("garuda-swiftcast", SettingValue.FromBool(false)));
            Assert.True(ui.SetSetting("ifrit-swiftcast", SettingValue.FromBool(true)));
            Assert.True(ui.SetSetting("smart-swiftcast", SettingValue.FromBool(false)));
        });
        var swift = attempts.First(a => a.ActualId == 7561);
        var next = attempts.First(a => a.SubmittedAtMs > swift.SubmittedAtMs && a.ActionKind == ActionKind.Gcd);
        Assert.Equal(rubyId, next.ActualId);
        Assert.Equal(0, next.ExpectedCastTimeMs);
    }

    [Fact]
    public void IfritSwiftcastSkipsDyingDungeonTrashAndBoss()
    {
        var frozen = LoadFrozenRotation();
        var settings = new Dictionary<string, SettingValue>
        {
            ["auto-swiftcast"] = SettingValue.FromBool(true),
            ["garuda-swiftcast"] = SettingValue.FromBool(false),
            ["ifrit-swiftcast"] = SettingValue.FromBool(true),
            ["smart-swiftcast"] = SettingValue.FromBool(false)
        };
        var resolver = new ResolverContext(1, default, settings);
        var lifecycle = new LifecycleContext(1, default, settings);
        var fireGauge = ReadyCarbuncleGauge().Summoner!.Value with
        {
            IsBahamutReady = false, Attunement = 2, AttunementRemainingMs = 20_000,
            AttunementType = SummonerAttunement.Ifrit, IsIfritAttuned = true
        };
        static EntitySnapshot[] DungeonBoss(uint hp, uint maxHp) =>
        [
            new EntitySnapshot(Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, hp, maxHp, 0, 0, null, IsDummy: false)
            { IsBoss = true }
        ];
        ActionStateSnapshot OnlySwiftAndRuby(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "swiftcast" => state,
            "ruby-rite" => SpellOnGlobalCooldown(state) with { CastTimeMs = 2_800 },
            _ => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
        };

        // 濒死小怪波（非 Boss 且低血量）跳过火神即刻。
        var dyingTrash = BuildResolverFrame(frozen.ActionCatalog, fireGauge, true,
            canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: false,
            entities: BuildHostilePack(3, inCombat: true, hp: 5_000, maxHp: 100_000),
            actionOverride: OnlySwiftAndRuby);
        frozen.Update!(dyingTrash, lifecycle);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](dyingTrash, resolver), "swiftcast");

        // 极残血四人本首领（<= 5%）跳过火神即刻。
        var dyingBoss = BuildResolverFrame(frozen.ActionCatalog, fireGauge, true,
            canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: true,
            entities: DungeonBoss(4_000, 100_000), actionOverride: OnlySwiftAndRuby);
        frozen.Update!(dyingBoss, lifecycle);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](dyingBoss, resolver), "swiftcast");

        // 健康四人本首领仍正常触发火神即刻。
        var healthyBoss = BuildResolverFrame(frozen.ActionCatalog, fireGauge, true,
            canSubmitGcd: false, canSubmitOgcd: true, isDungeon: true, inBossBattle: true,
            entities: DungeonBoss(50_000, 100_000), actionOverride: OnlySwiftAndRuby);
        frozen.Update!(healthyBoss, lifecycle);
        var decision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](healthyBoss, resolver);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("swiftcast", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void MovingWithoutFurtherRuinTriggersSmartSwiftcastOnSharedGcd()
    {
        var frozen = LoadFrozenRotation();
        var gauge = ReadyCarbuncleGauge().Summoner!.Value with
        {
            IsBahamutReady = false,
            IsPhoenixReady = false,
            IsTitanReady = false,
            IsGarudaReady = false,
            IsIfritReady = false,
            Attunement = 2,
            AttunementRemainingMs = 20_000,
            AttunementType = SummonerAttunement.Ifrit,
            IsIfritAttuned = true
        };
        // 普通 GCD 共享 1200ms 复唱；亚灵神召唤处于 60s 独立冷却，无毁绝预备与蛮神就绪位时不得误判为有无损瞬发。
        var gcdKeys = frozen.ActionCatalog.Entries
            .Where(e => e.Kind == ActionKind.Gcd
                && e.Key.Value is not ("summon-solar-bahamut" or "summon-bahamut" or "summon-phoenix"
                    or "dreadwyrm-trance" or "aethercharge"))
            .Select(e => e.Key)
            .ToHashSet();
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, moving: true,
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state => state.ActionKey.Value switch
            {
                "swiftcast" => state,
                "ruby-rite" => SpellOnGlobalCooldown(state) with { CastTimeMs = 2_800 },
                "ruin" => SpellOnGlobalCooldown(state) with { CastTimeMs = 1_500 },
                _ when gcdKeys.Contains(state.ActionKey) => SpellOnGlobalCooldown(state),
                _ => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update!(frame, new LifecycleContext(1, default));
        var choice = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](frame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, choice.Outcome);
        Assert.Equal("swiftcast", choice.Intent.ActionKey.Value);

        ActionStateSnapshot SharedGcdOverride(ActionStateSnapshot state) => state.ActionKey.Value switch
        {
            "swiftcast" => state,
            "ruby-rite" => SpellOnGlobalCooldown(state) with { CastTimeMs = 2_800 },
            "ruin" => SpellOnGlobalCooldown(state) with { CastTimeMs = 1_500 },
            _ when gcdKeys.Contains(state.ActionKey) => SpellOnGlobalCooldown(state),
            _ => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
        };

        var fillerGauge = gauge with
        {
            Attunement = 0,
            AttunementRemainingMs = 0,
            AttunementType = SummonerAttunement.None,
            IsIfritAttuned = false
        };
        var fillerFrame = BuildResolverFrame(frozen.ActionCatalog, fillerGauge, inCombat: true, moving: true,
            canSubmitGcd: false, canSubmitOgcd: true, actionOverride: SharedGcdOverride);
        frozen.Update!(fillerFrame, new LifecycleContext(1, default));
        var fillerChoice = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](fillerFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, fillerChoice.Outcome);
        Assert.Equal("swiftcast", fillerChoice.Intent.ActionKey.Value);

        var withFurtherRuin = BuildResolverFrame(frozen.ActionCatalog, fillerGauge, inCombat: true, moving: true,
            canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new(1, SummonerJobFacts.FurtherRuinStatus, 1, 20_000, 1)],
            actionOverride: SharedGcdOverride);
        frozen.Update!(withFurtherRuin, new LifecycleContext(1, default));
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](withFurtherRuin, new ResolverContext(1, default)), "swiftcast");

        var withTitanReady = BuildResolverFrame(frozen.ActionCatalog, fillerGauge with { IsTitanReady = true },
            inCombat: true, moving: true, canSubmitGcd: false, canSubmitOgcd: true, actionOverride: SharedGcdOverride);
        frozen.Update!(withTitanReady, new LifecycleContext(1, default));
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](withTitanReady, new ResolverContext(1, default)), "swiftcast");
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void SwiftcastControlsSeparateRoutineCastsFromBuffTail(bool garuda, bool ifrit, bool smart)
    {
        var frozen = LoadFrozenRotation();
        var settings = new Dictionary<string, SettingValue>
        {
            ["garuda-swiftcast"] = SettingValue.FromBool(garuda),
            ["ifrit-swiftcast"] = SettingValue.FromBool(ifrit),
            ["smart-swiftcast"] = SettingValue.FromBool(smart)
        };
        var resolver = new ResolverContext(1, default, settings);
        var lifecycle = new LifecycleContext(1, default, settings);
        var gauge = ReadyCarbuncleGauge().Summoner!.Value with
        {
            IsBahamutReady = false, Attunement = 2, AttunementRemainingMs = 20_000
        };
        var wind = gauge with { AttunementType = SummonerAttunement.Garuda, IsGarudaAttuned = true };
        var fire = gauge with { AttunementType = SummonerAttunement.Ifrit, IsIfritAttuned = true };
        var favor = new StatusSnapshot(1, SummonerJobFacts.GarudasFavorStatus, 1, 0, 1) { IsPermanent = true };
        var buffTail = new StatusSnapshot(1, SummonerJobFacts.SearingLightStatus, 1, 2_500, 1);

        Assert.Equal(garuda, UsesSwiftcast(wind, "slipstream", [favor]));
        Assert.Equal(ifrit, UsesSwiftcast(fire, "ruby-rite", []));
        Assert.Equal(garuda || smart, UsesSwiftcast(wind, "slipstream", [favor, buffTail]));
        Assert.Equal(ifrit || smart, UsesSwiftcast(fire, "ruby-rite", [buffTail]));

        bool UsesSwiftcast(SummonerGauge current, string spell, StatusSnapshot[] statuses)
        {
            var frame = BuildResolverFrame(frozen.ActionCatalog, current, true, statuses: statuses,
                canSubmitGcd: false, canSubmitOgcd: true, actionOverride: state => state.ActionKey.Value switch
                {
                    "swiftcast" => state,
                    var key when key == spell => SpellOnGlobalCooldown(state) with { CastTimeMs = 2_800 },
                    _ => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
                });
            frozen.Update!(frame, lifecycle);
            var result = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](frame, resolver);
            return result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey.Value == "swiftcast";
        }
    }

    [Fact]
    public void GarudaWeavesSwiftcastForSlipstreamAcrossThreeSummonCycles()
    {
        // 连续跑过第二次灼热之光，既要防火神技能挤掉风神，也要防团辅尾提前空交即刻。
        var attempts = Run(100, enemyCount: 1, duration: 190_000);
        uint[] cycle = [25840, 7561, 25837]; // 风神召唤 II → 即刻咏唱 → 螺旋气流
        var casts = attempts.Where(a => cycle.Contains(a.ActualId)).Select(a => a.ActualId);
        Assert.Equal(Enumerable.Repeat(cycle, 3).SelectMany(ids => ids), casts);
        Assert.All(attempts.Where(a => a.ActualId == 25837), a => Assert.Equal(0, a.ExpectedCastTimeMs));
    }

    [Theory]
    [InlineData("crimson-strike")]
    [InlineData("crimson-cyclone")]
    public void GarudaForecastIgnoresIfritActionsWithoutTheirProcs(string ifritAction)
    {
        var frozen = LoadFrozenRotation();
        var gauge = new SummonerGauge(4, 0, 0, 20_000, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle, SummonerAttunement.Garuda,
            IsBahamutReady: false, IsPhoenixReady: false, IsIfritReady: false, IsTitanReady: false,
            IsGarudaReady: false, IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: true);
        var enemies = BuildHostilePack(1, inCombat: true);
        enemies[0] = enemies[0] with { PositionYalms = new Vector3(0, 0, 2.5f) };
        // 火神奥义和螺旋气流都随 GCD 转好，但只有风神的状态存在，常驻状态可以显示为 0 ms。
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true, entities: enemies,
            statuses: [new(1, SummonerJobFacts.GarudasFavorStatus, 1, 0, 1) { IsPermanent = true }], canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state => state.ActionKey.Value switch
            {
                "swiftcast" => state,
                "slipstream" => SpellOnGlobalCooldown(state) with { CastTimeMs = 3_000 },
                var key when key == ifritAction => SpellOnGlobalCooldown(state),
                _ => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update!(frame, new LifecycleContext(1, default));
        var choice = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](frame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, choice.Outcome);
        Assert.Equal("swiftcast", choice.Intent.ActionKey.Value);
    }

    [Fact]
    public void SearingLightTailDoesNotSpendSwiftcastForUnavailableSlipstream()
    {
        var frozen = LoadFrozenRotation();
        var gauge = ReadyCarbuncleGauge().Summoner!.Value with { IsBahamutReady = false };
        var frame = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            statuses: [new(1, SummonerJobFacts.SearingLightStatus, 1, 2_500, 1)], canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state => state.ActionKey.Value switch
            {
                "swiftcast" => state,
                "slipstream" => SpellOnGlobalCooldown(state) with { CastTimeMs = 3_000 },
                _ => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update!(frame, new LifecycleContext(1, default));
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](frame, new ResolverContext(1, default)), "swiftcast");
    }

    private static ActionStateSnapshot SpellOnGlobalCooldown(ActionStateSnapshot state) => state with
    {
        IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 1_200, IsResourceSufficient = true
    };

    [Fact]
    public void SwiftcastPendingBlocksDuplicateSwiftcast()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var garudaGauge = new SummonerGauge(
            4, 0, 0, 20_000, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.Garuda,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: true);
        var swiftcast = frozen.ActionCatalog.Entries.Single(e => e.Key.Value == "swiftcast");
        var pendingSwiftcast = new ExecutionHistoryEntry(
            1, new(1, 1), null, swiftcast.Key, swiftcast.CanonicalId, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var frame = BuildResolverFrame(frozen.ActionCatalog, garudaGauge, inCombat: true,
            statuses: [new StatusSnapshot(1, 2725, 1, 20_000, 1)], moving: false,
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: state => state.ActionKey.Value switch
            {
                "slipstream" => state with { CastTimeMs = 3_000 },
                "swiftcast" or "emerald-rite" => state,
                _ => state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { pendingSwiftcast })
        };
        frozen.Update?.Invoke(frame, lifecycleCtx);

        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](frame, resolverCtx), "swiftcast");
    }

    [Fact]
    public void DyingDungeonBossHoldsLongBurstsWhileHealthyDungeonBossSpendsNormally()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gauge = new SummonerGauge(
            0, 0, 0, 0, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: true, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);

        static EntitySnapshot[] BossEntity(uint hp, uint maxHp) => new[]
        {
            new EntitySnapshot(
                Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5), 0.5f, 0f,
                false, false, null, null, true, true, false, true, hp, maxHp, 0, 0, null,
                IsDummy: false) with { IsBoss = true }
        };

        var dyingBossOgcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true,
            isDungeon: true, inBossBattle: true, entities: BossEntity(4_000, 100_000));
        frozen.Update?.Invoke(dyingBossOgcd, lifecycleCtx);
        var dyingOgcdResult = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](dyingBossOgcd, resolverCtx);
        AssertNotAction(dyingOgcdResult, "searing-light");
        AssertNotAction(dyingOgcdResult, "energy-drain");

        var dyingBossGcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false,
            isDungeon: true, inBossBattle: true, entities: BossEntity(4_000, 100_000));
        frozen.Update?.Invoke(dyingBossGcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:summoner-gcd"](dyingBossGcd, resolverCtx), "summon-solar-bahamut");

        var healthyBossOgcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true,
            isDungeon: true, inBossBattle: true, entities: BossEntity(50_000, 100_000));
        frozen.Update?.Invoke(healthyBossOgcd, lifecycleCtx);
        var healthyOgcdResult = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](healthyBossOgcd, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, healthyOgcdResult.Outcome);
        Assert.Equal("searing-light", healthyOgcdResult.Intent.ActionKey.Value);

        var healthyBossGcd = BuildResolverFrame(frozen.ActionCatalog, gauge, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false,
            isDungeon: true, inBossBattle: true, entities: BossEntity(50_000, 100_000));
        frozen.Update?.Invoke(healthyBossGcd, lifecycleCtx);
        var healthyGcdResult = frozen.ResolverHandlers["Gcd:summoner-gcd"](healthyBossGcd, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, healthyGcdResult.Outcome);
        Assert.Equal("summon-solar-bahamut", healthyGcdResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void UnreachableCrimsonCycloneFallsBackToRangedFiller()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ifritGauge = new SummonerGauge(
            2, 0, 0, 20_000, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.Ifrit,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: true, IsTitanAttuned: false, IsGarudaAttuned: false);
        var frame = BuildResolverFrame(frozen.ActionCatalog, ifritGauge, inCombat: true,
            statuses: new[] { new StatusSnapshot(1, 2724, 1, 20_000, 1) },
            canSubmitGcd: true, canSubmitOgcd: false,
            actionOverride: state => state.ActionKey.Value is "crimson-cyclone" or "ruby-rite" or "ruin"
                ? state
                : state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 });
        var spy = new ReachabilitySpyFrame(frame,
            (action, targetId) => action.Value == "crimson-cyclone" && targetId == Dummy ? false : null);

        frozen.Update?.Invoke(spy, lifecycleCtx);
        var decision = frozen.ResolverHandlers["Gcd:summoner-gcd"](spy, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal("ruby-rite", decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DualPresetsAndPrivateMovementSettingPreserveOverlayStructure()
    {
        var frozen = LoadFrozenRotation();
        var ui = frozen.Ui!;

        Assert.Contains(ui.Settings, s => s.Key == "hold-crimson-cyclone-moving" && s.DefaultValue.Bool);
        Assert.DoesNotContain(ui.Controls, c => c.Key == "hold-crimson-cyclone-moving");

        var highEnd = Assert.Single(ui.Presets, p => p.Key == "preset.high_end");
        var dungeon = Assert.Single(ui.Presets, p => p.Key == "preset.dungeon");

        Assert.Contains(ui.Mutations, m => highEnd.MutationKeys.Contains(m.Key) && m.SettingKey == "hold-crimson-cyclone-moving" && m.Value.Bool);
        Assert.Contains(ui.Mutations, m => dungeon.MutationKeys.Contains(m.Key) && m.SettingKey == "hold-crimson-cyclone-moving" && m.Value.Bool);

        Assert.Equal(2, ui.Panes.Count);
        var controlsPane = Assert.Single(ui.Panes, p => p.Key == "controls");
        var hotkeysPane = Assert.Single(ui.Panes, p => p.Key == "hotkeys");
        Assert.Equal(["auto-swiftcast", "auto-crimson-cyclone"], controlsPane.ItemKeys);
        Assert.True(Assert.Single(ui.Controls, c => c.Key == "auto-swiftcast").DefaultValue.Bool);
        Assert.DoesNotContain(ui.Controls, c => c.Key is "garuda-swiftcast" or "ifrit-swiftcast" or "smart-swiftcast");

        var garudaSetting = Assert.Single(ui.Settings, s => s.Key == "garuda-swiftcast");
        var ifritSetting = Assert.Single(ui.Settings, s => s.Key == "ifrit-swiftcast");
        var smartSetting = Assert.Single(ui.Settings, s => s.Key == "smart-swiftcast");
        Assert.True(garudaSetting.DefaultValue.Bool);
        Assert.False(ifritSetting.DefaultValue.Bool);
        Assert.True(smartSetting.DefaultValue.Bool);
        Assert.All([garudaSetting, ifritSetting, smartSetting], s =>
            Assert.Contains(s.Dependencies, d => d.SettingKey == "auto-swiftcast" && d.Operator == UiDependencyOperator.Equals && d.Value.Bool));

        Assert.DoesNotContain("dungeon-save-burst", controlsPane.ItemKeys);
        Assert.Equal(3, hotkeysPane.ItemKeys.Count);
    }

    [Fact]
    public void PotionToggleUsesIntelligencePotionDuringBurstAndDefaultsOff()
    {
        var defaultAttempts = Run(100, enemyCount: 1, duration: 20_000, countdownMs: 5_000);
        Assert.DoesNotContain(defaultAttempts, a => a.ActionKind == ActionKind.Potion);

        var potionUsedInWorld = false;
        var potionAttempts = Run(100, enemyCount: 1, duration: 25_000, countdownMs: 5_000,
            configure: _ => App.Resolve<Configuration>().CombatRoutine.AutoPotion = true,
            inspect: world => potionUsedInWorld = world.UseLog.Any(u => u.ActionId == SimulatedPotions.Intelligence.ActionId));

        Assert.Contains(potionAttempts, a => a.ActionKind == ActionKind.Potion && a.ActualId == SimulatedPotions.Intelligence.ActionId);
        Assert.Contains(potionAttempts, a => a.ActualId == SummonerActions.SearingLight.CanonicalId);
        Assert.True(potionUsedInWorld);
    }

    [Fact]
    public void EndgameLastGcdOverwritesLowPotencyEmeraldWithPrimalSummon()
    {
        // 剩余 1.3s 仅容 1 个 GCD（< 绿宝石之仪 1.5s 复唱），800p 泰坦召唤应覆写 280p 绿宝石之仪。
        var timeline = new TimelineSchedule(1_300, [], [], [], []);
        var attempts = Run(100, enemyCount: 1, duration: 1_300, timeline: timeline, prepare: world =>
        {
            var payload = ReadyCarbuncleGauge();
            var gauge = payload.Summoner.GetValueOrDefault();
            world.SetGauge(payload with
            {
                Summoner = gauge with
                {
                    Attunement = 2,
                    AttunementType = SummonerAttunement.Garuda,
                    AttunementRemainingMs = 15_000,
                    IsBahamutReady = false,
                    IsTitanReady = true,
                    IsGarudaAttuned = true,
                }
            });
        });

        var firstGcd = attempts.First(x => x.ActionKind == ActionKind.Gcd);
        Assert.Equal(25839u, firstGcd.ActualId); // Summon Titan II (800p) overwrites Emerald Rite (280p) on final GCD.
    }

    [Fact]
    public void TwoTargetCleavePrefersIfritFirstWhenStationaryAndDashSafe()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var threePrimalGauge = new SummonerGauge(
            0, 0, 0, 0, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: true, IsTitanReady: true, IsGarudaReady: true,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);
        ActionStateSnapshot OnlyPrimalsReady(ActionStateSnapshot s) =>
            s.ActionKey.Value is "summon-ruby" or "summon-topaz" or "summon-emerald"
                ? s
                : s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 };

        static EntitySnapshot[] BuildMeleePack(int count) =>
            Enumerable.Range(0, count).Select(i => new EntitySnapshot(
                (ulong)(Dummy + (ulong)i), (uint)(1 + i), CombatEntityCategory.Hostile, new Vector3(i, 0, 2.5f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: false)).ToArray();

        // 2 目标顺劈且站定近战安全：优先火神（369.1 PPS 2T）高于泰坦。
        var twoTargetFrame = BuildResolverFrame(frozen.ActionCatalog, threePrimalGauge, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false,
            entities: BuildMeleePack(2),
            actionOverride: OnlyPrimalsReady);
        frozen.Update?.Invoke(twoTargetFrame, lifecycleCtx);
        var twoTargetDecision = frozen.ResolverHandlers["Gcd:summoner-gcd"](twoTargetFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, twoTargetDecision.Outcome);
        Assert.Equal("summon-ruby", twoTargetDecision.Intent.ActionKey.Value);

        // 单目标常规无轴无团辅：维持泰坦优先。
        var singleTargetFrame = BuildResolverFrame(frozen.ActionCatalog, threePrimalGauge, inCombat: true,
            canSubmitGcd: true, canSubmitOgcd: false,
            entities: BuildMeleePack(1),
            actionOverride: OnlyPrimalsReady);
        frozen.Update?.Invoke(singleTargetFrame, lifecycleCtx);
        var singleTargetDecision = frozen.ResolverHandlers["Gcd:summoner-gcd"](singleTargetFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, singleTargetDecision.Outcome);
        Assert.Equal("summon-topaz", singleTargetDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void StationarySwiftcastRescuesRubyRiteBeforeDowntime()
    {
        // 8.0s 进入停手：在 5.0s（GcdRem=1.2s，下个 GCD 残窗 1.8s < 2.8s 红宝石读条）时，站定 oGCD 交即刻咏唱，
        // 随后在 6.2s 瞬发抢出 620p 红宝石之仪而非退回 400p 毁荡。
        var timeline = new TimelineSchedule(
            60_000,
            [new TimelineSegment(8_000, 18_000, TimelineWindowFlags.Untargetable)],
            [], [], []);
        var frozen = LoadFrozenRotation(timeline);
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ifritGauge = new SummonerGauge(
            2, 0, 0, 15_000, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.Ifrit,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: true, IsTitanAttuned: false, IsGarudaAttuned: false);

        var ogcdFrame = BuildResolverFrame(frozen.ActionCatalog, ifritGauge, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "swiftcast" => s,
                "ruby-rite" => s with { CastTimeMs = 2_800 },
                "ruin" => s with { CastTimeMs = 1_500 },
                _ => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 },
            });
        frozen.Update?.Invoke(ogcdFrame, lifecycleCtx);
        var ogcdDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](ogcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdDecision.Outcome);
        Assert.Equal("swiftcast", ogcdDecision.Intent.ActionKey.Value);

        var noSmart = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            ["smart-swiftcast"] = SettingValue.FromBool(false)
        });
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](ogcdFrame, noSmart), "swiftcast");

        var gcdFrame = BuildResolverFrame(frozen.ActionCatalog, ifritGauge, inCombat: true,
            nowMs: 6_200, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: new[] { new StatusSnapshot(1, 167, 1, 10_000, 1) }, // Swiftcast active
            actionOverride: s => s.ActionKey.Value switch
            {
                "ruby-rite" => s with { CastTimeMs = 0 },
                "ruin" => s with { CastTimeMs = 0 },
                _ => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 },
            });
        frozen.Update?.Invoke(gcdFrame, lifecycleCtx);
        var gcdDecision = frozen.ResolverHandlers["Gcd:summoner-gcd"](gcdFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
        Assert.Equal("ruby-rite", gcdDecision.Intent.ActionKey.Value);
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

    private static FrozenRotation LoadFrozenRotation(TimelineSchedule? timeline = null)
    {
        var assemblyPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageFolder + ".dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        if (timeline is not null && package is ICombatRoutinePackageHost hostAware)
            hostAware.Start(new StubHostAbilities(new StaticCombatTimeline(timeline)));
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static CombatFrame BuildResolverFrame(
        ActionCatalog catalog,
        SummonerGauge gauge,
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
        EntitySnapshot[]? entities = null,
        PartyMemberSnapshot[]? party = null)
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
            1, JobId.Summoner, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: targetId);
        harness.Gauge = new(JobGaugeKind.Summoner, 1, null) { Summoner = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? nowMs : null, null, 1, 1,
            dutyState, 1, false, !isDungeon, false, 100)
        {
            IsDungeon = isDungeon,
            InBossBattle = inBossBattle
        };
        harness.Entities.Clear();
        harness.Entities.AddRange(resolvedEntities);
        harness.Party.Clear();
        if (party is not null)
            harness.Party.AddRange(party);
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
                SecondHalfOpen: secondHalfOpen,
                ClosedForCycle: false)
        };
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
    }

    internal static void InstallSummonerPackage(string acrRootDirectory)
    {
        var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        Assert.True(Directory.Exists(sourceRoot), $"Built package folder not found: {sourceRoot}");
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

    private static JobGaugePayload ReadyCarbuncleGauge(bool isPhoenixReady = false) =>
        new(JobGaugeKind.Summoner, 1, null)
        {
            Summoner = new SummonerGauge(
                0, 0, 0, 0, false,
                SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
                SummonerAttunement.None,
                IsBahamutReady: !isPhoenixReady,
                IsPhoenixReady: isPhoenixReady,
                IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
                IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false)
        };

    private static ActionAttempt[] Run(byte level, int enemyCount, int duration, int? countdownMs = null,
        bool disableAoe = false, Action<SimulatedCombatWorld>? prepare = null,
        Action<SimulatedCombatWorld>? inspect = null,
        Action<IRotationCallbackHost, long>? inspectRotation = null,
        TimelineSchedule? timeline = null, bool startsOutOfCombat = false, bool enableProactiveAttack = false,
        Action<IRotationUiSession>? configure = null)
    {
        var pack = JobCatalog.For(JobId.Summoner)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Summoner, Level = 100, Role = JobRole.MagicDps });
        world.SetSpellSpeed(850);
        var inCombat = countdownMs is null && !startsOutOfCombat;
        world.SetEncounter(world.Encounter with
        {
            InCombat = inCombat,
            CombatElapsedMs = inCombat ? 0 : null,
            CountdownRemainingMs = countdownMs,
            IsLevelSynced = level < 100,
            SyncedLevel = level < 100 ? level : null
        });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        if (pack.World.Potion is { } potion)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);

        if (enemyCount > 0)
        {
            world.SetCurrentTarget(Dummy);
            world.SetUserTargetObservation(TargetObservationOrigin.User, Dummy, CombatEntityCategory.Hostile);
        }

        var hostiles = Enumerable.Range(0, enemyCount).Select(index => new SimEntity(
            new((ulong)index + Dummy, (uint)index + 1, CombatEntityCategory.Hostile,
                new Vector3(0, 0, 2.5f + index * 0.5f), 0.5f, 0, false, false, null, null,
                true, true, false, inCombat, 10_000_000, 10_000_000, 0, 0, null, IsDummy: index == 0),
            $"Enemy {index}"));
        var self = new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
            0, false, false, null, null, true, false, false, inCombat, 100, 100, 10_000, 10_000, null), "Player");
        world.SetEntities([self, .. hostiles]);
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
            var manager = App.Resolve<RotationManager>();
            InstallSummonerPackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var settings = App.Resolve<Configuration>().TargetSelector;
            settings.Enabled = false;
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
            combat.IsAoeEnabled = !disableAoe;
            combat.IsBurstEnabled = true;
            if (enableProactiveAttack)
                combat.IsProactiveAttackEnabled = true;

            var confirmed = new Dictionary<AttemptId, ActionAttempt>();
            for (var elapsed = 0; elapsed < duration; elapsed += FrameMs)
            {
                world.Advance(FrameMs);
                if (timeline is not null && world.Encounter.InCombat == true)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                if (countdownMs is { } countdown && elapsed < countdown && elapsed + FrameMs >= countdown)
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                if (startsOutOfCombat && world.Encounter.InCombat == false && world.TotalDamageDealt > 0)
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });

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
            if (inspectRotation is not null)
                inspectRotation(Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation, combat.Snapshot.Epoch);
            return confirmed.Values.OrderBy(x => x.SubmittedAtMs).ToArray();
        }
        finally
        {
            core.Dispose();
        }
    }

    private static CombatFrame MitigationFrame(IRotationCallbackHost rotation, int casterDistance = 15) => default(CombatFrame) with
    {
        Header = new(500, 1, 1),
        Player = default(PlayerSnapshot) with
        {
            JobId = JobId.Summoner, ObjectId = 1, Level = 100, IsDead = false,
            PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
        },
        CurrentTarget = new(Dummy),
        Encounter = default(EncounterSnapshot) with { IsPvp = false, InCombat = true, DutyState = DutyState.InProgress },
        ExecutionWindow = default(ExecutionWindow) with { RemainingWeaveCapacity = 2, WeaveLockBudgetMs = 600 },
        JobGauge = new JobGaugePayload(JobGaugeKind.Summoner, 1, null)
        {
            Summoner = new SummonerGauge(0, 0, 0, 0, false, SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
                SummonerAttunement.None, true, false, false, false, false, false, false, false)
        },
        EnemyList = new(Availability.Available, new[] { new EnemyListEntry(Dummy, 0) }),
        Entities = new[]
        {
            default(EntitySnapshot) with
            {
                ObjectId = Dummy, Category = CombatEntityCategory.Hostile, IsTargetable = true, IsHostile = true,
                IsDead = false, InCombat = true, PositionYalms = new Vector3(casterDistance, 0, 0), HitboxRadiusYalms = 0.5f
            }
        },
        ActionStates = rotation.ActionCatalog.Entries.Where(entry => entry.CanonicalId is 7559 or 7560 or 25799)
            .Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key, CanonicalId = entry.CanonicalId, ResolvedId = entry.CanonicalId,
                Availability = Availability.Available, IsUnlocked = true, IsUsable = true, IsOffCooldown = true
            }).ToArray()
    };

    [Fact]
    public void CrossGroupAetherflowGuardAndSearingLightPendingHoldWork()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);

        // 1. AetherflowStacks == 1 with recent Painflare -> blocks Fester/Necrotize double-spend.
        var singleStackGauge = new SummonerGauge(
            0, 1, 0, 0, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);
        var painflareHistory = new ExecutionHistoryEntry(
            1, new(1, 1), null, new("painflare"), 3578u, 1, Dummy, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var aetherflowPendingFrame = BuildResolverFrame(frozen.ActionCatalog, singleStackGauge, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(1, 2703u, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value is "searing-light" or "painflare" or "energy-drain" or "energy-siphon"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { painflareHistory })
        };
        frozen.Update?.Invoke(aetherflowPendingFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](aetherflowPendingFrame, resolverCtx), "fester");

        // 2. Searing Light recently submitted without SearingLightStatus yet -> holds Fester and Ruin IV.
        var searingHistory = new ExecutionHistoryEntry(
            2, new(1, 2), null, new("searing-light"), 25801u, 1, 1, null, 4_700,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var searingPendingOgcd = BuildResolverFrame(frozen.ActionCatalog, singleStackGauge, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value == "searing-light"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 119_500 }
                : s) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { searingHistory })
        };
        frozen.Update?.Invoke(searingPendingOgcd, lifecycleCtx);
        var ogcdWhileSearingPending = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](searingPendingOgcd, resolverCtx);
        AssertNotAction(ogcdWhileSearingPending, "fester");
        AssertNotAction(ogcdWhileSearingPending, "painflare");

        var searingPendingGcd = BuildResolverFrame(frozen.ActionCatalog, singleStackGauge, inCombat: true,
            nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: [new StatusSnapshot(1, 2701u, 1, 30_000, 1)],
            actionOverride: s => s.ActionKey.Value is "summon-solar-bahamut" or "summon-bahamut" or "summon-phoenix"
                or "dreadwyrm-trance" or "aethercharge" or "summon-topaz" or "summon-emerald" or "summon-ruby"
                ? s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : s) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { searingHistory })
        };
        frozen.Update?.Invoke(searingPendingGcd, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Gcd:summoner-gcd"](searingPendingGcd, resolverCtx), "ruin-iv");
    }

    [Fact]
    public void HighEndOpenerSummonsDemiBeforeSearingLightAndAlignsWithSupportWindow()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        PartyMemberSnapshot[] party =
        [
            new(1, 1, JobId.Summoner, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.MagicDps },
            new(2, Ally, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps }
        ];

        // 1. Pre-Demi frame in high-end duty does not waste Searing Light before Summon Solar Bahamut.
        var preDemiGauge = ReadyCarbuncleGauge().Summoner!.Value;
        var preDemiFrame = BuildResolverFrame(frozen.ActionCatalog, preDemiGauge, inCombat: true,
            nowMs: 1_600, canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: true, party: party);
        frozen.Update?.Invoke(preDemiFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](preDemiFrame, resolverCtx), "searing-light");

        // 2. Active Demi before 4.5s holds Searing Light and Enkindle Solar Bahamut for the 5s party support window.
        var activeDemiGauge = preDemiGauge with { IsBahamutReady = false, SummonRemainingMs = 13_500 };
        var earlyBurstFrame = BuildResolverFrame(frozen.ActionCatalog, activeDemiGauge, inCombat: true,
            nowMs: 2_500, canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: false, party: party,
            actionOverride: s => s.ActionKey.Value is "searing-light" or "enkindle-solar-bahamut" or "sunflare"
                ? s
                : s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 });
        frozen.Update?.Invoke(earlyBurstFrame, lifecycleCtx);
        var earlyDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](earlyBurstFrame, resolverCtx);
        AssertNotAction(earlyDecision, "searing-light");
        AssertNotAction(earlyDecision, "enkindle-solar-bahamut");

        // 3. Inside the 5s window with Demi active, Searing Light fires immediately on first weave before Enkindle.
        var alignedBurstFrame = BuildResolverFrame(frozen.ActionCatalog, activeDemiGauge, inCombat: true,
            nowMs: 5_500, canSubmitGcd: false, canSubmitOgcd: true, secondHalfOpen: false, party: party,
            actionOverride: s => s.ActionKey.Value is "searing-light" or "enkindle-solar-bahamut" or "sunflare"
                ? s
                : s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 });
        frozen.Update?.Invoke(alignedBurstFrame, lifecycleCtx);
        var alignedDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](alignedBurstFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, alignedDecision.Outcome);
        Assert.Equal("searing-light", alignedDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void OneMinuteAetherflowPoolsUntilTwoMinuteSearingLightWithoutOvercappingEnergyDrain()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var twoStackGauge = new SummonerGauge(
            0, 0, 0, 2, true,
            SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
            SummonerAttunement.None,
            IsBahamutReady: false, IsPhoenixReady: false,
            IsIfritReady: false, IsTitanReady: false, IsGarudaReady: false,
            IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: false);

        // 1. 1m stacks pool toward 2m Searing Light when Energy Drain is not near cap.
        var poolFrame = BuildResolverFrame(frozen.ActionCatalog, twoStackGauge, inCombat: true,
            nowMs: 70_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "searing-light" => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 55_000 },
                "energy-drain" or "energy-siphon" => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 55_000 },
                "fester" => s,
                _ => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update?.Invoke(poolFrame, lifecycleCtx);
        AssertNotAction(frozen.ResolverHandlers["Ogcd:summoner-ogcd"](poolFrame, resolverCtx), "fester");

        // 2. Near Energy Drain cap (<= 2.5s) while Searing Light is still > 5s away dumps immediately to prevent overflow.
        var nearCapFrame = BuildResolverFrame(frozen.ActionCatalog, twoStackGauge, inCombat: true,
            nowMs: 110_000, canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey.Value switch
            {
                "searing-light" => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 15_000 },
                "energy-drain" or "energy-siphon" => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 2_000 },
                "fester" => s,
                _ => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update?.Invoke(nearCapFrame, lifecycleCtx);
        var nearCapDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](nearCapFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, nearCapDecision.Outcome);
        Assert.Equal("fester", nearCapDecision.Intent.ActionKey.Value);

        // 3. Dungeon trash pack spends Aetherflow immediately without 60s pooling.
        var trashEntities = BuildHostilePack(3, inCombat: true, hp: 90_000, maxHp: 100_000);
        var trashFrame = BuildResolverFrame(frozen.ActionCatalog, twoStackGauge, inCombat: true,
            nowMs: 70_000, canSubmitGcd: false, canSubmitOgcd: true,
            isDungeon: true, inBossBattle: false, entities: trashEntities,
            actionOverride: s => s.ActionKey.Value switch
            {
                "searing-light" => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 55_000 },
                "energy-drain" or "energy-siphon" => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 55_000 },
                "painflare" or "fester" => s,
                _ => s with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
            });
        frozen.Update?.Invoke(trashFrame, lifecycleCtx);
        var trashDecision = frozen.ResolverHandlers["Ogcd:summoner-ogcd"](trashFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, trashDecision.Outcome);
        Assert.Equal("painflare", trashDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void DemiSummonQueuesOnTimeIntoTimelineBurstWindowWithoutExtraRuinFiller()
    {
        var timeline = new TimelineSchedule(
            35_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(5_900, 25_000, TimelineBurstMode.Allowed)]);
        var attempts = Run(100, enemyCount: 1, duration: 20_000, timeline: timeline, prepare: world =>
        {
            world.SetGauge(ReadyCarbuncleGauge());
        });

        var solar = Assert.Single(attempts, x => x.ActualId == SummonerActions.SummonSolarBahamut.CanonicalId);
        Assert.InRange(solar.SubmittedAtMs, 4_000, 6_500);
    }

    [Fact]
    public void RadiantAegisCommandRejectsWhenCarbuncleAbsentOrPrimalActiveAndAcceptsWhenReadyOrCastQueued()
    {
        Run(100, 1, 0, inspectRotation: (rotation, epoch) =>
        {
            var baseFrame = MitigationFrame(rotation);

            // 1. 宝石兽在场且可用 -> 接受。
            Assert.Equal(NamedCommandOutcome.Execute,
                rotation.InvokeNamedCommand(baseFrame, "mit.self.radiant_aegis", epoch).Outcome);

            // 2. 未召唤宝石兽 -> 拒绝。
            var noCarbuncle = baseFrame with
            {
                JobGauge = baseFrame.JobGauge!.Value with
                {
                    Summoner = baseFrame.JobGauge.Value.Summoner!.Value with
                    {
                        ReturnSummon = SummonerPet.None,
                        HasPet = false
                    }
                }
            };
            Assert.Equal(NamedCommandOutcome.Rejected,
                rotation.InvokeNamedCommand(noCarbuncle, "mit.self.radiant_aegis", epoch).Outcome);

            // 3. 亚灵神在场（SummonRemainingMs > 0） -> 拒绝。
            var demiActive = baseFrame with
            {
                JobGauge = baseFrame.JobGauge!.Value with
                {
                    Summoner = baseFrame.JobGauge.Value.Summoner!.Value with { SummonRemainingMs = 10_000 }
                }
            };
            Assert.Equal(NamedCommandOutcome.Rejected,
                rotation.InvokeNamedCommand(demiActive, "mit.self.radiant_aegis", epoch).Outcome);

            static ActionStateSnapshot[] MarkAegisNotUsable(ReadOnlyMemory<ActionStateSnapshot> states) =>
                states.ToArray().Select(s => s.CanonicalId == 25799u
                    ? s with { IsUsable = false, IsOffCooldown = true }
                    : s).ToArray();

            // 4. 冷却就绪但非读条/非动画锁状态下仍报 IsUsable=false（如召出火神后宝石兽离场）-> 拒绝以便时间轴窗口内重试。
            var dismissedOutsideLock = baseFrame with
            {
                ActionStates = MarkAegisNotUsable(baseFrame.ActionStates)
            };
            Assert.Equal(NamedCommandOutcome.Rejected,
                rotation.InvokeNamedCommand(dismissedOutsideLock, "mit.self.radiant_aegis", epoch).Outcome);

            // 5. 刚打完火神召唤（25838）处于读条/动画锁且 IsUsable=false -> 仍拒绝，避免排队后立刻 ActionUnavailable。
            var summonRubyEntry = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, new("summon-ruby"), 25838u,
                Dummy, null, null, baseFrame.Header.SampledAtMs - 850,
                ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted);
            var duringPrimalCastLock = dismissedOutsideLock with
            {
                Player = dismissedOutsideLock.Player with { IsCasting = true, CastRemainingMs = 1_800 },
                ExecutionHistory = new ExecutionHistory(new[] { summonRubyEntry })
            };
            Assert.Equal(NamedCommandOutcome.Rejected,
                rotation.InvokeNamedCommand(duringPrimalCastLock, "mit.self.radiant_aegis", epoch).Outcome);

            // 6. 普通读条期间（无近期蛮神召唤）冷却就绪 -> 允许入队等待穿插。
            var duringNormalCast = dismissedOutsideLock with
            {
                Player = dismissedOutsideLock.Player with { IsCasting = true, CastRemainingMs = 1_200 }
            };
            Assert.Equal(NamedCommandOutcome.Execute,
                rotation.InvokeNamedCommand(duringNormalCast, "mit.self.radiant_aegis", epoch).Outcome);

            // 7. 蛮神结束、宝石兽已回场且游戏已报 IsUsable=true -> 立刻放行。
            var carbuncleReturned = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { summonRubyEntry })
            };
            Assert.Equal(NamedCommandOutcome.Execute,
                rotation.InvokeNamedCommand(carbuncleReturned, "mit.self.radiant_aegis", epoch).Outcome);
        });
    }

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

    private sealed class StubHostAbilities(ICombatTimeline timeline) : ICombatRoutineHostAbilities
    {
        public ICombatRoutineHostServices Services { get; } = new StubHostServices(timeline);
        public IChatCommandHost Commands => throw new NotSupportedException();
        public IInterPluginHost Ipc => throw new NotSupportedException();
        public IGameChatHost Chat => throw new NotSupportedException();
        public IGameLogHost Log => throw new NotSupportedException();
    }

    private sealed class StubHostServices(ICombatTimeline timeline) : ICombatRoutineHostServices
    {
        public T? Get<T>() where T : class => typeof(T) == typeof(ICombatTimeline) ? timeline as T : null;
        public object? Get(Type serviceType) => serviceType == typeof(ICombatTimeline) ? timeline : null;
    }
}
