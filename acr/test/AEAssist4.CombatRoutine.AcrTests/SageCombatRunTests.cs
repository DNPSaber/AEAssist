using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Sage;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过真实包加载与宿主调度验证贤者从选招、治疗、驱散、减伤到提交的全链路行为。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class SageCombatRunTests
{
    private const ulong Enemy = 10;
    private const ulong FirstAlly = 20;
    private static readonly StatusIndex TwoMatchingStatuses = new(new[] { 1 }, new[] { 1, -1 }, 0);

    [Theory]
    [InlineData(1, 24283u, 0u)]
    [InlineData(46, 24283u, 24293u)]
    [InlineData(72, 24306u, 24308u)]
    [InlineData(100, 24312u, 24314u)]
    public void LevelSyncUsesNativeRanksAndKeepsDotOnEnemy(byte level, uint filler, uint dot)
    {
        var run = Run(World(level), 15_000, autoKardia: false);
        Assert.Contains(run, a => a.ActualId == filler && a.TargetObjectId == Enemy);
        if (dot != 0)
            Assert.Single(run, a => a.ActualId == dot && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void DyskrasiaAndEukrasianDyskrasiaWeighNearbyEnemiesWithSelfCenter()
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 3), Hostile(Enemy + 1, 4), Hostile(Enemy + 2, -3), Hostile(Enemy + 3, 23)]);
        world.SetEnemyList([Enemy, Enemy + 1, Enemy + 2, Enemy + 3]);

        var run = Run(world, 12_000, autoKardia: false);

        Assert.Contains(run, a => a.ActualId == 37032u && a.TargetObjectId == world.Player.ObjectId);
        Assert.Contains(run, a => a.ActualId == 24315u && a.TargetObjectId == world.Player.ObjectId);
        Assert.True(world.TotalPotency >= 1500);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void DyskrasiaUsesSameDamageThresholdWithoutCurrentTarget(int enemyCount, bool expected)
    {
        var world = World();
        var enemies = Enumerable.Range(0, enemyCount).Select(index => Hostile(Enemy + (ulong)index, 3 + index)).ToArray();
        world.SetCurrentTarget(null);
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList([]);

        var run = Run(world, 1_800, autoKardia: false);

        Assert.Equal(expected, run.Any(attempt => attempt.ActualId == 24315u));
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Fact]
    public void HealthySingleTargetUsesDosisAndSavesPneumaForHealing()
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 10, dummy: true)]);
        world.SetStatuses([new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, world.Player.ObjectId, 25_000, 1)]);

        var run = Run(world, 8_000, autoKardia: false);

        Assert.DoesNotContain(run, a => a.ActualId == 24318u);
        Assert.Contains(run, a => a.ActualId == 24312u);
    }

    [Theory]
    [InlineData(82, true, true)]
    [InlineData(81, true, false)]
    [InlineData(100, false, false)]
    public void ActiveEukrasiaCanFinishAreaDotAfterTargetLoss(byte level, bool aoe, bool expected)
    {
        var world = World(level);
        world.SetCurrentTarget(null);
        world.SetEntities([Self(), Hostile(Enemy, 2), Hostile(Enemy + 1, 3), Hostile(Enemy + 2, 4)]);
        world.SetEnemyList([]);
        world.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(1, 0, true, 15_000) });

        var run = Run(world, 1_500, autoKardia: false, aoeEnabled: aoe);

        Assert.Equal(expected, run.Any(a => a.ActualId == 37032u && a.TargetObjectId == world.Player.ObjectId));
        Assert.Null(world.CurrentTargetObjectId);
    }

    [Fact]
    public void AutoKardiaWeavesOntoTankWithoutRepeatingAndRespectsToggle()
    {
        var tank = Ally(FirstAlly, 2, 100, 5);
        var world = World(100, tank);
        var run = Run(world, 4_000, autoKardia: true);

        Assert.Single(run, a => a.ActualId == 24285u && a.TargetObjectId == tank.ObjectId);
        Assert.True(world.TryGetStatus(SageJobFacts.KardiaStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(SageJobFacts.KardionStatus, (uint)tank.ObjectId, out _));

        var disabledWorld = World(100, Ally(FirstAlly, 2, 100, 5));
        var disabledRun = Run(disabledWorld, 4_000, autoKardia: false);
        Assert.DoesNotContain(disabledRun, a => a.ActualId == 24285u);
    }

    [Theory]
    [InlineData(false, -1L, true)]
    [InlineData(true, -1L, true)]
    [InlineData(false, 0L, false)]
    [InlineData(true, null, false)]
    public void AutoKardiaReappliesOnlyWhenOwnKardionHasExpired(bool indexed, long? remainingMs, bool reapply)
    {
        var tank = Ally(FirstAlly, 2, 75, 5);
        InRotation(World(100, tank), mitigate: false, heal: true, autoKardia: true, (_, combat, rotation) =>
        {
            var frame = BuildResolveFrame(
                rotation.ActionCatalog, 10_000, false, [tank], [Hostile(Enemy, 3, dummy: true).Snapshot],
                [
                    new StatusSnapshot(tank.ObjectId, SageJobFacts.KardionStatus, FirstAlly + 1, 0, 1) { IsPermanent = true },
                    new StatusSnapshot(tank.ObjectId, SageJobFacts.KardionStatus, 1, remainingMs, 1) { IsPermanent = remainingMs == 0 }
                ],
                new SageGauge(1, 0, false, 15_000), canSubmitGcd: false, canSubmitOgcd: true,
                onCooldownActionKeys: ["psyche", "rhizomata"]) with
            {
                StatusIndex = indexed ? TwoMatchingStatuses : default
            };
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var decision = rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
            Assert.Equal(reapply ? SageActions.Kardia.Key : SageActions.Soteria.Key, decision.Intent.ActionKey);
            Assert.Equal(reapply ? ActionTarget.ForObjectId(tank.ObjectId) : ActionTarget.Self, decision.Intent.Target);
            return true;
        });
    }

    [Fact]
    public void EmergencyAddersgallHealTargetsInReachAllyAndPreservesHostileTarget()
    {
        var near = Ally(FirstAlly, 2, 25, 10);
        var far = Ally(FirstAlly + 1, 3, 1, 40);
        var world = World(100, near, far);
        world.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(1, 0, false, 10_000) });

        var run = Run(world, 2_200, autoKardia: false);

        Assert.Contains(run, a => a.ActualId is 24303u or 24296u && a.TargetObjectId == near.ObjectId);
        Assert.DoesNotContain(run, a => a.TargetObjectId == far.ObjectId);
        Assert.Equal(Enemy, world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GroupHealUsesIxocholeAndDispelTargetsActualDebuff(bool aoeEnabled)
    {
        var first = Ally(FirstAlly, 2, 63, 4);
        var world = World(100, first, Ally(FirstAlly + 1, 3, 62, 5), Ally(FirstAlly + 2, 4, 62, 6));
        world.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(1, 0, false, 20_000) });
        world.SetStatuses([new StatusSnapshot(first.ObjectId, 999, Enemy, 15_000, 1) { CanDispel = true }]);

        var run = Run(world, 6_000, aoeEnabled: aoeEnabled, autoKardia: false);

        Assert.Contains(run, a => a.ActualId == 7568u && a.TargetObjectId == first.ObjectId);
        Assert.Contains(run, a => a.ActualId == 24299u && a.TargetObjectId == world.Player.ObjectId);
        Assert.False(world.TryGetStatus(999, (uint)first.ObjectId, out _));
    }

    [Fact]
    public void DisablingFrameworkAoeHoldsSageAreaDamageEvenWithFullResources()
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 3), Hostile(Enemy + 1, 4), Hostile(Enemy + 2, 5)]);
        world.SetEnemyList([Enemy, Enemy + 1, Enemy + 2]);
        world.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(3, 3, false, 0) });

        var attempts = Run(world, 12_000, aoeEnabled: false, autoKardia: false);

        Assert.DoesNotContain(attempts, a => a.ActualId is 24297u or 24315u or 37032u);
        Assert.Contains(attempts, a => a.ActualId == 24318u && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 37033u && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 24314u && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId is 24289u or 24307u or 24313u && a.TargetObjectId == Enemy);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AllyMitigationUsesHostSettingIndependentlyOfHealing(bool mitigate, bool heal)
    {
        var tank = Ally(FirstAlly, 2, 50, 5);
        var world = World(100, tank);
        world.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(1, 0, false, 15_000) });

        var run = Run(world, 3_500, mitigate: mitigate, heal: heal, autoKardia: false);

        var protection = run.Where(a => a.ActualId is 24305u or 24317u).ToArray();
        var recovery = run.Where(a => a.ActualId is 24296u or 24284u or 24291u).ToArray();
        Assert.Equal(mitigate, protection.Length != 0);
        Assert.Equal(heal, recovery.Length != 0);
        Assert.All(protection.Concat(recovery), a => Assert.Equal(tank.ObjectId, a.TargetObjectId));
    }

    [Theory]
    [InlineData(DamageMarkerKind.MultiHitStack, "panhaima")]
    [InlineData(DamageMarkerKind.Stack, "kerachole")]
    public void MitigationCallbackPrioritizesPanhaimaForMultiHitStackAndKeracholeForRaidwide(
        DamageMarkerKind kind, string expected)
    {
        var ally = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, ally), mitigate: true, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var entries = rotation.ActionCatalog.Entries;
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Sage, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                JobGauge = new(JobGaugeKind.Sage, 1, null) { Sage = new(2, 0, false, 10_000) },
                Party = new[] { ally },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId, IsUnlocked = true, IsUsable = true
                }).ToArray()
            };
            var request = new MitigationRequest(0, 0, 2_500) { MarkerKind = kind, MarkerTargetObjectId = ally.ObjectId };
            var action = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, combat.Snapshot.Epoch));
            Assert.Equal(expected, action.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, action.Target);
            return true;
        });
    }

    [Theory]
    [InlineData("mit.party.kerachole", "kerachole", true)]
    [InlineData("mit.party.holos", "holos", true)]
    [InlineData("mit.party.panhaima", "panhaima", true)]
    [InlineData("mit.party.philosophia", "philosophia", true)]
    [InlineData("mit.ally.taurochole", "taurochole", false)]
    [InlineData("mit.ally.haima", "haima", false)]
    [InlineData("mit.ally.krasis", "krasis", false)]
    [InlineData("util.anti_kb", "surecast", true)]
    public void NamedCommandsExecuteExpectedActionsAndTargetTankForAllyCommands(
        string commandName, string expectedActionKey, bool selfTargeted)
    {
        var tank = Ally(FirstAlly, 2, 85, 5);
        InRotation(World(100, tank), mitigate: true, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var entries = rotation.ActionCatalog.Entries;
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Sage, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                JobGauge = new(JobGaugeKind.Sage, 1, null) { Sage = new(2, 0, false, 10_000) },
                Party = new[] { tank },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId, IsUnlocked = true, IsUsable = true, IsOffCooldown = true, IsResourceSufficient = true
                }).ToArray()
            };

            var result = rotation.InvokeNamedCommand(frame, commandName, combat.Snapshot.Epoch);
            Assert.Equal(NamedCommandOutcome.Execute, result.Outcome);
            Assert.Equal(expectedActionKey, result.Intent.ActionKey.Value);
            Assert.Equal(selfTargeted ? ActionTarget.Self : ActionTarget.ForObjectId(tank.ObjectId), result.Intent.Target);
            return true;
        });
    }

    [Fact]
    public void RaiseUsesSwiftcastAndEgeiroForDeadPartyMember()
    {
        var deadTank = Ally(FirstAlly, 2, 0, 5) with { Role = JobRole.Tank };
        var world = World(100, deadTank);

        var run = Run(world, 10_000, autoKardia: false);

        var recovery = run.Where(a => a.ActualId is 7561u or 24287u).Select(a => a.ActualId).ToArray();
        Assert.Equal([7561u, 24287u], recovery);
        Assert.True(world.TryGetStatus(SageJobFacts.RaisePendingStatus, (uint)deadTank.ObjectId, out _));
    }

    [Fact]
    public void AddersgallRegensOnlyInCombatAndRhizomataRestoresStack()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false });
        world.Advance(21_000);
        Assert.Equal(new SageGauge(0, 0, false, 20_000), Gauge(world));

        world.SetEncounter(world.Encounter with { InCombat = true });
        world.Advance(40_000);
        Assert.Equal(new SageGauge(2, 0, false, 20_000), Gauge(world));

        Assert.True(world.TryUseAction(24309, Framework.MemApi.NativeActionKind.Action,
            Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        Assert.Equal(new SageGauge(3, 0, false, 0), Gauge(world));

        world.Advance(700);
        Assert.True(world.TryUseAction(24298, Framework.MemApi.NativeActionKind.Action,
            Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        Assert.Equal(new SageGauge(2, 0, false, 20_000), Gauge(world));
    }

    [Fact]
    public void SimulatedGaugeIsIsolatedAndVisibleToTimelineAndProbe()
    {
        var first = World();
        var second = World();
        first.Advance(21_000);
        Assert.Equal(0, Gauge(second).Addersgall);
        Assert.True(first.TryReadGauge(out var payload));

        var client = JobCatalog.For(JobId.Sage)!.Client;
        Assert.True(client.TryReadTimelineField(payload, "addersgall", out var gall));
        Assert.Equal(1, gall);
        Assert.True(client.TryReadTimelineField(payload, "addersgallTimerMs", out var remaining));
        Assert.Equal(19_000, remaining);
        Assert.True(client.TryReadTimelineField(payload, "addersting", out var sting));
        Assert.Equal(0, sting);
        Assert.True(client.TryReadTimelineField(payload, "eukrasia", out var eukrasia));
        Assert.Equal(0, eukrasia);
        Assert.False(client.TryReadTimelineField(default, "addersgallTimerMs", out _));

        var sink = new ProbeSink();
        client.CreateProbeTracker().Observe(new() { Trigger = Jobs.JobProbeTrigger.Frame, HasGauge = true, Gauge = payload }, sink);
        Assert.Contains("gauge=Sage | addersgall=1 | addersting=0 | eukrasia=0 | addersgallTimerMs=19000", Assert.Single(sink.Rows));
    }

    [Fact]
    public void PoolsPhlegmaAndPsycheForUpcomingRaidBuffWhenPartyBufferIsPresent()
    {
        var bard = new PartyMemberSnapshot(2, FirstAlly, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(4, 0, 0),
            Role = JobRole.RangedDps
        };
        var world = World(100, bard);
        world.SetStatuses([new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, world.Player.ObjectId, 25_000, 1)]);

        var run = InRotation(world, false, true, false, (host, combat, _) =>
        {
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 9_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        });

        var phlegmas = run.Where(a => a.ActualId == 24313u).ToArray();
        var psyche = Assert.Single(run, a => a.ActualId == 37033u);
        Assert.Equal(2, phlegmas.Length);
        Assert.All(phlegmas, p => Assert.True(p.SubmittedAtMs >= 4_500, $"Expected Phlegma III to pool for 5s opener burst, fired at {p.SubmittedAtMs}ms."));
        Assert.True(psyche.SubmittedAtMs >= 4_500, $"Expected Psyche to pool for 5s opener burst, fired at {psyche.SubmittedAtMs}ms.");
    }

    [Fact]
    public void TimelineFightEndSkipsDotAndDumpsPhlegmaAndToxikon()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(1, 2, false, 15_000) });
        var timeline = new TimelineSchedule(
            8_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(12_000, 30_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 6_000, autoKardia: false, timeline: new StaticCombatTimeline(timeline));

        Assert.DoesNotContain(run, a => a.ActualId is 24290u or 24314u);
        Assert.Contains(run, a => a.ActualId == 24313u);
    }

    [Fact]
    public void TimelineBurstWindowsGatePsycheAndDotBlacklistSkipsDot()
    {
        var world = World();
        var timeline = new TimelineSchedule(
            30_000,
            [],
            [new TimelineDotBlacklistEntry((uint)Enemy, "blacklisted")],
            [],
            [new TimelineBurstWindow(10_000, 25_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 15_000, autoKardia: false, timeline: new StaticCombatTimeline(timeline));

        Assert.DoesNotContain(run, a => a.ActualId is 24290u or 24314u);
        var psyche = Assert.Single(run, a => a.ActualId == 37033u);
        Assert.True(psyche.SubmittedAtMs >= 10_000, $"Expected Psyche to wait until allowed burst window at 10s, fired at {psyche.SubmittedAtMs}ms.");
    }

    [Fact]
    public void MovingUsesToxikonOrEarlyDotRefreshInsteadOfDosis()
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 10, dummy: true)]);
        world.SetPlayer(world.Player with { IsMoving = true });
        world.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(1, 1, false, 15_000) });
        world.SetStatuses([new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, world.Player.ObjectId, 20_000, 1)]);

        var run = Run(world, 2_500, autoKardia: false);

        Assert.DoesNotContain(run, a => a.ActualId == 24312u);
        Assert.Contains(run, a => a.ActualId == 24316u && a.TargetObjectId == Enemy);

        var dotWorld = World();
        dotWorld.SetEntities([Self(), Hostile(Enemy, 10, dummy: true)]);
        dotWorld.SetPlayer(dotWorld.Player with { IsMoving = true });
        dotWorld.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(1, 0, false, 15_000) });
        dotWorld.SetStatuses([new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, dotWorld.Player.ObjectId, 6_000, 1)]);

        var dotRun = Run(dotWorld, 2_000, autoKardia: false);

        Assert.DoesNotContain(dotRun, a => a.ActualId == 24312u);
        Assert.Contains(dotRun, a => a.ActualId == 24314u && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void SimulationModelReflectsSpellSpeedLevel94PotencyIcarusAndMindPotion()
    {
        var pack = JobCatalog.For(JobId.Sage)!;
        Assert.Contains(SageActions.Catalog.Entries, e => e.CanonicalId == SageActions.Icarus.CanonicalId);

        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.MindPotionItemId, potion.ActionId);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);

        var lv92 = pack.World.ActionsForLevel(92);
        Assert.Equal(600f, lv92.Single(s => s.ActionId == 24313u).Potency);
        Assert.Equal(600f, lv92.Single(s => s.ActionId == SageActions.Psyche.CanonicalId).Potency);

        var lv94 = pack.World.ActionsForLevel(94);
        Assert.Equal(690f, lv94.Single(s => s.ActionId == 24313u).Potency);
        Assert.Equal(690f, lv94.Single(s => s.ActionId == SageActions.Psyche.CanonicalId).Potency);

        Assert.True(lv94.Single(s => s.ActionId == SageActions.Diagnosis.CanonicalId).UsesSpellSpeed);
        Assert.True(lv94.Single(s => s.ActionId == SageActions.Prognosis.CanonicalId).UsesSpellSpeed);
        Assert.True(lv94.Single(s => s.ActionId == SageActions.Egeiro.CanonicalId).UsesSpellSpeed);
        Assert.True(lv94.Single(s => s.ActionId == SageActions.Esuna.CanonicalId).UsesSpellSpeed);
        Assert.False(lv94.Single(s => s.ActionId == SageActions.Eukrasia.CanonicalId).UsesSpellSpeed);
        Assert.False(lv94.Single(s => s.ActionId == 24314u).UsesSpellSpeed);
        Assert.False(lv94.Single(s => s.ActionId == 24313u).UsesSpellSpeed);
        Assert.False(lv94.Single(s => s.ActionId == SageActions.Pneuma.CanonicalId).UsesSpellSpeed);

        var world = World();
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var enemyTarget = Framework.MemApi.ResolvedActionTarget.ForObjectId(Enemy);
        var self = Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        Assert.True(world.TryUseAction(SageActions.Icarus.CanonicalId, Framework.MemApi.NativeActionKind.Action, enemyTarget).Succeeded, world.LastFailureReason);
        Assert.Equal(45_000, (long)world.GetRecastTime(SageActions.Icarus.CanonicalId).TotalMilliseconds);

        world.Advance(700);
        Assert.True(world.TryUseAction(potion.ActionId, Framework.MemApi.NativeActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medicatedMs));
        Assert.InRange(medicatedMs, 29_000, 30_000);
    }

    private static SageGauge Gauge(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var payload));
        return Assert.IsType<SageGauge>(payload.Sage);
    }

    private static SimulatedCombatWorld World(byte level = 100, params PartyMemberSnapshot[] allies)
    {

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Sage, Level = 100, Role = JobRole.Healer });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(JobCatalog.For(JobId.Sage)!.World.ActionsForLevel(level));
        world.SetGauge(JobCatalog.For(JobId.Sage)!.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetParty(allies);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), .. allies.Select(PartyEntity)]);
        return world;
    }

    [Fact]
    public void InvincibleBossAllowsPneumaForPartyHealingOnly()
    {
        var world = World(100, Ally(FirstAlly, 2, 60, 4), Ally(FirstAlly + 1, 3, 60, 5), Ally(FirstAlly + 2, 4, 62, 6));
        world.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(0, 0, false, 15_000) });
        var entities = world.Entities.ToArray();
        entities[1] = entities[1] with { Snapshot = entities[1].Snapshot with { IsInvincible = true } };
        world.SetEntities(entities);
        var attempts = Run(world, 6_000, mitigate: false, heal: true, autoKardia: false);
        var heal = Assert.Single(attempts, action => action.TargetObjectId == Enemy);
        Assert.Equal(SageActions.Pneuma.CanonicalId, heal.ActualId);
        Assert.Equal(Enemy, world.CurrentTargetObjectId);
    }

    [Fact]
    public void TimelinePreMitigatesTankBusterAndHeavyGroupHurtUsesZoeAndPneuma()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        var timeline = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("tb-1", 1_000, 9001, "Buster", 2_500, 3_500,
                    TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High)
            ]);
        var tbWorld = World(100, tank);
        tbWorld.SetEncounter(tbWorld.Encounter with { CombatElapsedMs = 0 });
        tbWorld.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(2, 0, false, 15_000) });
        var tbRun = Run(tbWorld, 2_500, mitigate: true, heal: true, autoKardia: false, timeline: new StaticCombatTimeline(timeline));
        Assert.Contains(tbRun, a => a.ActualId == 24303u && a.TargetObjectId == tank.ObjectId);

        var hurtWorld = World(100, Ally(FirstAlly, 2, 60, 4), Ally(FirstAlly + 1, 3, 60, 5), Ally(FirstAlly + 2, 4, 62, 6));
        hurtWorld.SetGauge(new(JobGaugeKind.Sage, 1, null) { Sage = new(0, 0, false, 15_000) });
        var hurtRun = Run(hurtWorld, 3_500, mitigate: false, heal: true, autoKardia: false);
        Assert.Contains(hurtRun, a => a.ActualId == 24318u);

        InRotation(World(100, Ally(FirstAlly, 2, 60, 4), Ally(FirstAlly + 1, 3, 60, 5), Ally(FirstAlly + 2, 4, 62, 6)),
            mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
            {
                var allies = new[]
                {
                    Ally(FirstAlly, 2, 60, 4),
                    Ally(FirstAlly + 1, 3, 60, 5),
                    Ally(FirstAlly + 2, 4, 62, 6)
                };
                var states = rotation.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
                {
                    ActionKey = e.Key,
                    Availability = Availability.Available,
                    CanonicalId = e.CanonicalId,
                    ResolvedId = e.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true,
                    IsOffCooldown = true,
                    NativeAcceptedTargetObjectId = e.TargetCompatibility == ActionTargetCompatibility.Hostile ? Enemy : null
                }).ToArray();

                var frame = default(CombatFrame) with
                {
                    Header = new(500, 1, 1),
                    Player = new PlayerSnapshot(1, JobId.Sage, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                    CurrentTarget = new(Enemy),
                    Party = allies,
                    Entities = new[]
                    {
                        Self().Snapshot,
                        Hostile(Enemy, 3, dummy: true).Snapshot,
                        PartyEntity(allies[0]).Snapshot,
                        PartyEntity(allies[1]).Snapshot,
                        PartyEntity(allies[2]).Snapshot
                    },
                    JobGauge = new(JobGaugeKind.Sage, 1, null) { Sage = new(0, 0, false, 15_000) },
                    Statuses = new[] { new StatusSnapshot(1, SageJobFacts.PhysisIIStatus, 1, 12_000, 1) },
                    ActionStates = states,
                    ExecutionWindow = new ExecutionWindow(0, 2500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
                };

                var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
                var decision = rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch);
                Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
                Assert.Equal("zoe", decision.Intent.ActionKey.Value);
                return true;
            });
    }

    [Fact]
    public void ScholarGalvanizeBlocksEukrasianSingleAndGroupShields()
    {
        var tank = Ally(FirstAlly, 2, 45, 4);
        var ally2 = Ally(FirstAlly + 1, 3, 55, 5);
        var ally3 = Ally(FirstAlly + 2, 4, 55, 6);

        InRotation(World(100, tank, ally2, ally3), mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:sage-gcd").Key;
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            rotation.SettingsValues = ui.ContractSettings;

            // 单体目标已有学者鼓舞盾且玩家移动时，不施放均衡/均衡诊断顶盾；站定时改用裸诊断术。
            var singleMovingShielded = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: true,
                allies: new[] { tank },
                enemies: Array.Empty<EntitySnapshot>(),
                statuses: new[] { new StatusSnapshot(tank.ObjectId, HealerStatusQuery.ScholarGalvanizeStatus, 99, 10_000, 1) },
                gauge: new SageGauge(0, 0, false, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false,
                currentTargetId: null);
            var singleMovingDecision = rotation.Resolve(singleMovingShielded, gcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual("eukrasia", singleMovingDecision.Intent.ActionKey.Value);
            Assert.NotEqual("eukrasian-diagnosis", singleMovingDecision.Intent.ActionKey.Value);

            var singleStandingShielded = singleMovingShielded with
            {
                Player = singleMovingShielded.Player with { IsMoving = false }
            };
            var singleStandingDecision = rotation.Resolve(singleStandingShielded, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, singleStandingDecision.Outcome);
            Assert.Equal("diagnosis", singleStandingDecision.Intent.ActionKey.Value);

            var singleEukrasiaActive = singleMovingShielded with
            {
                JobGauge = new(JobGaugeKind.Sage, 1, null) { Sage = new(0, 0, true, 15_000) }
            };
            var singleEukrasiaDecision = rotation.Resolve(singleEukrasiaActive, gcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual("eukrasian-diagnosis", singleEukrasiaDecision.Intent.ActionKey.Value);

            // 无护盾且移动时允许触发均衡准备给低血坦克套盾。
            var singleUnshielded = singleMovingShielded with { Statuses = Array.Empty<StatusSnapshot>() };
            var unshieldedDecision = rotation.Resolve(singleUnshielded, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, unshieldedDecision.Outcome);
            Assert.Equal("eukrasia", unshieldedDecision.Intent.ActionKey.Value);

            // 群体受伤但自身已有学者鼓舞盾时，跳过均衡预后并回退裸预后纯抬血。
            var groupShielded = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: new[] { tank, ally2, ally3 },
                enemies: Array.Empty<EntitySnapshot>(),
                statuses: new[]
                {
                    new StatusSnapshot(1, HealerStatusQuery.ScholarGalvanizeStatus, 99, 10_000, 1),
                    new StatusSnapshot(1, SageJobFacts.PhysisIIStatus, 1, 10_000, 1)
                },
                gauge: new SageGauge(0, 0, false, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false,
                currentTargetId: null);
            var groupDecision = rotation.Resolve(groupShielded, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, groupDecision.Outcome);
            Assert.Equal("prognosis", groupDecision.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void WalkingDeadTriggersUrgentHealAndLivingDeadHoldsCoreSingleHeals()
    {
        var walkingTank = Ally(FirstAlly, 2, 55, 4);
        var livingTank = Ally(FirstAlly, 2, 15, 4);

        InRotation(World(100, walkingTank), mitigate: true, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:sage-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            rotation.SettingsValues = ui.ContractSettings;

            // 死而不僵（55% HP，高于常规急诊线）仍优先急救：oGCD 交白牛清汁，GCD 交诊断术。
            var walkingOgcdFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: new[] { walkingTank },
                enemies: Array.Empty<EntitySnapshot>(),
                statuses: new[] { new StatusSnapshot(walkingTank.ObjectId, HealerStatusQuery.DarkKnightWalkingDeadStatus, walkingTank.ObjectId, 4_500, 1) },
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                currentTargetId: null);
            var wdOgcd = rotation.Resolve(walkingOgcdFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, wdOgcd.Outcome);
            Assert.Equal("taurochole", wdOgcd.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(walkingTank.ObjectId), wdOgcd.Intent.Target);

            var wdGcd = rotation.Resolve(walkingOgcdFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false)
            }, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, wdGcd.Outcome);
            Assert.Equal("diagnosis", wdGcd.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(walkingTank.ObjectId), wdGcd.Intent.Target);

            // 行尸走肉待触发期间（15% HP）暂缓白牛/灵橡/输血/智慧之爱及单奶诊断术。
            var livingOgcdFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: new[] { livingTank },
                enemies: Array.Empty<EntitySnapshot>(),
                statuses: new[] { new StatusSnapshot(livingTank.ObjectId, HealerStatusQuery.DarkKnightLivingDeadStatus, livingTank.ObjectId, 6_000, 1) },
                gauge: new SageGauge(2, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                currentTargetId: null,
                onCooldownActionKeys: new[] { "rhizomata" });
            var ldOgcd = rotation.Resolve(livingOgcdFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.NoDecision, ldOgcd.Outcome);

            var ldGcd = rotation.Resolve(livingOgcdFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false)
            }, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.NoDecision, ldGcd.Outcome);
            return true;
        });
    }

    [Fact]
    public void AddersgallOvercapAndLowMpUsesDruocholeUnlessDyingTrash()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        InRotation(World(100, tank), mitigate: true, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            rotation.SettingsValues = ui.ContractSettings;

            // 2 豆即将溢出且 MP=80%：优先交灵橡清汁给最低血坦克回蓝，而非浪费坚角清汁。
            var nearCapFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 8_000,
                isMoving: false,
                allies: new[] { tank },
                enemies: new[] { Hostile(Enemy, 10, dummy: true).Snapshot },
                statuses: Array.Empty<StatusSnapshot>(),
                gauge: new SageGauge(2, 0, false, 3_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                onCooldownActionKeys: new[] { "psyche" });
            var nearCapDecision = rotation.Resolve(nearCapFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, nearCapDecision.Outcome);
            Assert.Equal("druochole", nearCapDecision.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(tank.ObjectId), nearCapDecision.Intent.Target);

            // 4 人本小怪残血收尾（20% HP）：即使 3 豆且 MP=80% 也保留白豆进下一波/Boss。
            var dyingTrash = Hostile(Enemy, 10).Snapshot with { CurrentHp = 20_000, MaxHp = 100_000, InCombat = true };
            var dyingTrashFrame = nearCapFrame with
            {
                Entities = new[] { Self().Snapshot, dyingTrash, PartyEntity(tank).Snapshot },
                JobGauge = new(JobGaugeKind.Sage, 1, null) { Sage = new(3, 0, false, 0) },
                Encounter = nearCapFrame.Encounter with { IsDungeon = true, InBossBattle = false }
            };
            var dyingDecision = rotation.Resolve(dyingTrashFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.NoDecision, dyingDecision.Outcome);
            return true;
        });
    }

    [Fact]
    public void AddersgallOvercapIgnoresCurrentUntargetableWindowWhenLiveTargetExistsButRespectsActionLocked()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        var untargetable = new StaticCombatTimeline(new TimelineSchedule(
            120_000,
            [new TimelineSegment(0, 15_000, TimelineWindowFlags.Untargetable)],
            [], [], []));
        InRotation(World(100, tank), mitigate: true, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            rotation.SettingsValues = ui.ContractSettings;
            var frame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 8_000,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new SageGauge(2, 0, false, 3_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                onCooldownActionKeys: ["psyche"]);
            rotation.OnUpdate(frame, combat.Snapshot.Epoch);
            var decision = rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
            Assert.Equal("druochole", decision.Intent.ActionKey.Value);
            return true;
        }, timeline: untargetable);

        var actionLocked = new StaticCombatTimeline(new TimelineSchedule(
            120_000,
            [new TimelineSegment(0, 15_000, TimelineWindowFlags.ActionLocked)],
            [], [], []));
        InRotation(World(100, tank), mitigate: true, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            rotation.SettingsValues = ui.ContractSettings;
            var frame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 8_000,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new SageGauge(2, 0, false, 3_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                onCooldownActionKeys: ["psyche"]);
            rotation.OnUpdate(frame, combat.Snapshot.Epoch);
            var decision = rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.NoDecision, decision.Outcome);
            return true;
        }, timeline: actionLocked);
    }

    [Fact]
    public void DungeonDyingTrashHoldsPsychePneumaAndDotsWhileBossProceeds()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        InRotation(World(100, tank), mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:sage-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            rotation.SettingsValues = ui.ContractSettings;

            var dyingTrash = Hostile(Enemy, 10).Snapshot with { CurrentHp = 20_000, MaxHp = 100_000, InCombat = true };
            var trashOgcdFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: new[] { tank },
                enemies: new[] { dyingTrash },
                statuses: Array.Empty<StatusSnapshot>(),
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                isDungeon: true,
                inBossBattle: false,
                onCooldownActionKeys: new[] { "rhizomata" });
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(trashOgcdFrame, ogcdKey, combat.Snapshot.Epoch).Outcome);

            var trashGcdFrame = trashOgcdFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false)
            };
            var trashGcd = rotation.Resolve(trashGcdFrame, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, trashGcd.Outcome);
            Assert.NotEqual("pneuma", trashGcd.Intent.ActionKey.Value);
            Assert.NotEqual("eukrasia", trashGcd.Intent.ActionKey.Value);

            // 同血量 Boss 战正常交出心神风息。
            var bossEntity = dyingTrash with { IsBoss = true };
            var bossFrame = trashOgcdFrame with
            {
                Entities = new[] { Self().Snapshot, bossEntity, PartyEntity(tank).Snapshot },
                Encounter = trashOgcdFrame.Encounter with { InBossBattle = true }
            };
            var bossOgcd = rotation.Resolve(bossFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, bossOgcd.Outcome);
            Assert.Equal("psyche", bossOgcd.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void DualPresetsAndEmptySettingsFallbackWorkSafely()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        InRotation(World(100, tank), mitigate: false, heal: true, autoKardia: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.Contains(ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(ui.Definition.Presets, p => p.Key == "preset.dungeon");

            Assert.True(ui.ApplyPreset("preset.high_end"));
            ui.PublishFrame();
            Assert.False(ui.ContractSettings["heal"].Bool);
            Assert.False(ui.ContractSettings.ContainsKey("esuna"));
            Assert.True(ui.ContractSettings["auto_kardia"].Bool);

            Assert.True(ui.ApplyPreset("preset.dungeon"));
            ui.PublishFrame();
            Assert.True(ui.ContractSettings["heal"].Bool);
            Assert.False(ui.ContractSettings.ContainsKey("esuna"));
            Assert.True(ui.ContractSettings["auto_kardia"].Bool);

            // P-10：空设置字典（未声明设置键）下求值不抛 SettingAccessException。
            rotation.SettingsValues = null;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:sage-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var frame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: new[] { tank },
                enemies: new[] { Hostile(Enemy, 10, dummy: true).Snapshot },
                statuses: Array.Empty<StatusSnapshot>(),
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: true);
            Assert.Equal(ResolverOutcome.Execute, rotation.Resolve(frame, gcdKey, combat.Snapshot.Epoch).Outcome);
            Assert.Equal(ResolverOutcome.Execute, rotation.Resolve(frame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            }, ogcdKey, combat.Snapshot.Epoch).Outcome);
            return true;
        });
    }

    [Fact]
    public void OptInPotionFiresInTwoMinuteBurstWindowAndRespectsWeaveRoom()
    {
        var pack = JobCatalog.For(JobId.Sage)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);

        var defaultWorld = World();
        defaultWorld.SetEncounter(defaultWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        defaultWorld.Declare(potion);
        defaultWorld.SetPotionItemId(potion.ActionId);
        defaultWorld.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        var defaultRun = Run(defaultWorld, 8_000);
        Assert.DoesNotContain(defaultRun, a => a.ActualId == potion.ActionId);

        var enabledWorld = World();
        enabledWorld.SetEncounter(enabledWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        enabledWorld.Declare(potion);
        enabledWorld.SetPotionItemId(potion.ActionId);
        enabledWorld.DeclareDamageModifiers([.. pack.World.DamageModifiers]);

        var enabledRun = InRotation(enabledWorld, mitigate: false, heal: true, autoKardia: false, (host, combat, _) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();

            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 8_000; elapsed += 100)
            {
                enabledWorld.Advance(100);
                enabledWorld.SetEncounter(enabledWorld.Encounter with { CombatElapsedMs = enabledWorld.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, enabledWorld.LastFailureActionId);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        });

        Assert.Contains(enabledRun, a => a.ActualId == potion.ActionId);
        Assert.True(enabledWorld.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)enabledWorld.Player.ObjectId, out _));

        InRotation(World(), mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;

            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var baseFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: Array.Empty<PartyMemberSnapshot>(),
                enemies: [Hostile(Enemy, 3, dummy: true).Snapshot],
                statuses: Array.Empty<StatusSnapshot>(),
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                onCooldownActionKeys: ["psyche", "rhizomata"]);

            var tightWindow = baseFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2_500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var tightResult = rotation.Resolve(tightWindow, ogcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual("potion", tightResult.Intent.ActionKey.Value);

            var openWindow = baseFrame with
            {
                AutoPotionEnabled = true,
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_200, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var openResult = rotation.Resolve(openWindow, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, openResult.Outcome);
            Assert.Equal("potion", openResult.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void LowMpEukrasiaFallsBackToToxikonAndEukrasiaSubmissionGuardsRequeue()
    {
        var tank = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, tank), mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:sage-gcd").Key;
            var epoch = combat.Snapshot.Epoch;

            // 均衡激活但 MP < 400：打 0 蓝箭毒避免 GcdPhases 死锁返回 NoDecision。
            var lowMpEukrasiaFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 200,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(1, SageJobFacts.EukrasiaStatus, 1, 30_000, 1)],
                gauge: new SageGauge(0, 2, true, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false);
            var fallback = rotation.Resolve(lowMpEukrasiaFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, fallback.Outcome);
            Assert.Equal(SageActions.Toxikon.Key, fallback.Intent.ActionKey);

            // 未激活均衡且 MP < 400：不进入均衡。
            var lowMpNoEukrasiaFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 200,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new SageGauge(0, 0, false, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false);
            var noEnter = rotation.Resolve(lowMpNoEukrasiaFrame, gcdKey, epoch);
            Assert.NotEqual(SageActions.Eukrasia.Key, noEnter.Intent.ActionKey);

            // 均衡刚提交（1200ms 内未落地）：不重复入队均衡；打出均衡变招后立即解除。
            var pendingEukrasia = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, SageActions.Eukrasia.Key, SageActions.Eukrasia.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var eukrasiaPendingFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new SageGauge(0, 0, false, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingEukrasia })
            };
            var requeueGuard = rotation.Resolve(eukrasiaPendingFrame, gcdKey, epoch);
            Assert.NotEqual(SageActions.Eukrasia.Key, requeueGuard.Intent.ActionKey);

            var consumedEukrasia = new ExecutionHistoryEntry(
                2, new AttemptId(1, 2), null, SageActions.EukrasianDosis.Key, 24314u,
                1, Enemy, null, 450, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect);
            var afterFollowUp = eukrasiaPendingFrame with
            {
                ExecutionHistory = new(new[] { pendingEukrasia, consumedEukrasia })
            };
            var allowAgain = rotation.Resolve(afterFollowUp, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, allowAgain.Outcome);
            Assert.Equal(SageActions.Eukrasia.Key, allowAgain.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void AddersgallInFlightDeductionAndKeracholeTaurocholeOverlapGuardsWork()
    {
        var hurtTank = Ally(FirstAlly, 2, 45, 5);
        InRotation(World(100, hurtTank), mitigate: true, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 坚角清汁在途（2 豆）：阻断白牛清汁减伤叠层，改走灵橡清汁。
            var pendingKerachole = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, SageActions.Kerachole.Key, SageActions.Kerachole.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var keracholePendingFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [hurtTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new SageGauge(2, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingKerachole })
            };
            var afterKerachole = rotation.Resolve(keracholePendingFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, afterKerachole.Outcome);
            Assert.Equal(SageActions.Druochole.Key, afterKerachole.Intent.ActionKey);

            // 2. 1 豆在途（绿帽已提交未确认）：不再超支蛇胆，改用非蛇胆能力技或不交蛇胆。
            var pendingIxochole = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, SageActions.Ixochole.Key, SageActions.Ixochole.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var oneGallInFlight = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [hurtTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                onCooldownActionKeys: ["haima", "krasis", "rhizomata"]) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingIxochole })
            };
            var blockedOverspend = rotation.Resolve(oneGallInFlight, ogcdKey, epoch);
            Assert.NotEqual(SageActions.Taurochole.Key, blockedOverspend.Intent.ActionKey);
            Assert.NotEqual(SageActions.Druochole.Key, blockedOverspend.Intent.ActionKey);

            // 3. 2 豆时灵橡清汁合法双插不被阻塞。
            var pendingDruochole = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, SageActions.Druochole.Key, SageActions.Druochole.CanonicalId,
                1, hurtTank.ObjectId, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var twoGallDoubleWeave = oneGallInFlight with
            {
                JobGauge = new(JobGaugeKind.Sage, 1, null) { Sage = new SageGauge(2, 0, false, 15_000) },
                ExecutionHistory = new(new[] { pendingDruochole })
            };
            var doubleWeave = rotation.Resolve(twoGallDoubleWeave, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, doubleWeave.Outcome);
            Assert.True(doubleWeave.Intent.ActionKey == SageActions.Taurochole.Key
                || doubleWeave.Intent.ActionKey == SageActions.Druochole.Key);

            // 4. 已 Confirmed 的蛇胆消费不再重复扣减。
            var confirmedIxochole = pendingIxochole with
            {
                Sequence = 2,
                OccurredAtMs = 400,
                State = ExecutionHistoryState.Confirmed,
                Evidence = ExecutionEvidenceKind.ActionEffect
            };
            var confirmedFrame = oneGallInFlight with
            {
                ExecutionHistory = new(new[] { pendingIxochole, confirmedIxochole })
            };
            var afterConfirmed = rotation.Resolve(confirmedFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, afterConfirmed.Outcome);
            Assert.Equal(SageActions.Taurochole.Key, afterConfirmed.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void DotRefreshWaitsUntil2800msWindowAndRespectsLv94DowntimeThreshold()
    {
        var tank = Ally(FirstAlly, 2, 100, 5);
        var timeline = new TimelineSchedule(
            60_000,
            [new TimelineSegment(20_000, 28_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            []);

        InRotation(World(100, tank), mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:sage-gcd").Key;
            var epoch = combat.Snapshot.Epoch;

            // 剩余 3500ms（> 2800ms）时继续填充注药 III，不提前进均衡浪费 DoT 跳数。
            var holdDotFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: false).Snapshot with { IsBoss = true }],
                statuses: [new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, 1, 3_500, 1)],
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false,
                onCooldownActionKeys: ["phlegma"]);
            var holdDecision = rotation.Resolve(holdDotFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, holdDecision.Outcome);
            Assert.Equal(SageActions.Dosis.Key, holdDecision.Intent.ActionKey);

            // 剩余 2500ms（<= 2800ms）时开启均衡续 DoT；但若 12s 后停手（< Lv94 最小 13.5s 收益线）则跳过补 DoT。
            var refreshDotFrame = holdDotFrame with
            {
                Statuses = new[] { new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, 1, 2_500, 1) }
            };
            var refreshDecision = rotation.Resolve(refreshDotFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, refreshDecision.Outcome);
            Assert.Equal(SageActions.Eukrasia.Key, refreshDecision.Intent.ActionKey);

            var preDowntimeFrame = refreshDotFrame with
            {
                Encounter = refreshDotFrame.Encounter with { CombatElapsedMs = 8_000 }
            };
            var skipDecision = rotation.Resolve(preDowntimeFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, skipDecision.Outcome);
            Assert.Equal(SageActions.Dosis.Key, skipDecision.Intent.ActionKey);
            return true;
        }, timeline: new StaticCombatTimeline(timeline));
    }

    [Fact]
    public void BurstPotionYieldsOnlyToLowMpRhizomataRescueAndOtherwisePrecedesNonUrgentAddersgall()
    {
        var tank = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, tank), mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 蓝量充足且队友满血时，爆发药优先于非紧急根素抢占织入窗。
            var healthyPotionFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 3, dummy: true).Snapshot],
                statuses: [],
                gauge: new SageGauge(0, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                onCooldownActionKeys: ["psyche"]) with
            {
                AutoPotionEnabled = true,
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_200, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var potionDecision = rotation.Resolve(healthyPotionFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, potionDecision.Outcome);
            Assert.Equal(SageActions.Potion.Key, potionDecision.Intent.ActionKey);

            // 低蓝急救（MP < 900）时根素立即优先于爆发药，保障治疗资源。
            var lowMpFrame = healthyPotionFrame with
            {
                Player = healthyPotionFrame.Player with { CurrentMp = 400 }
            };
            var rescueDecision = rotation.Resolve(lowMpFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, rescueDecision.Outcome);
            Assert.Equal(SageActions.Rhizomata.Key, rescueDecision.Intent.ActionKey);

            // 坦克 75% 血带关心时，非紧急拯救（Soteria）不得抢占爆发药与心神风息，但在输出 oGCD 冷却后正常织入。
            var chippedTank = Ally(FirstAlly, 2, 75, 5);
            var soteriaBurstFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [chippedTank],
                enemies: [Hostile(Enemy, 3, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(chippedTank.ObjectId, SageJobFacts.KardionStatus, 1, 0, 1) { IsPermanent = true }],
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                onCooldownActionKeys: ["rhizomata"]) with
            {
                AutoPotionEnabled = true,
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_200, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var potionBeatsSoteria = rotation.Resolve(soteriaBurstFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, potionBeatsSoteria.Outcome);
            Assert.Equal(SageActions.Potion.Key, potionBeatsSoteria.Intent.ActionKey);

            var psycheBeatsSoteria = rotation.Resolve(soteriaBurstFrame with { AutoPotionEnabled = false }, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, psycheBeatsSoteria.Outcome);
            Assert.Equal(SageActions.Psyche.Key, psycheBeatsSoteria.Intent.ActionKey);

            var soteriaWhenFreeFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [chippedTank],
                enemies: [Hostile(Enemy, 3, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(chippedTank.ObjectId, SageJobFacts.KardionStatus, 1, 0, 1) { IsPermanent = true }],
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                onCooldownActionKeys: ["psyche", "rhizomata"]) with
            {
                AutoPotionEnabled = false,
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_200, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var soteriaDecision = rotation.Resolve(soteriaWhenFreeFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, soteriaDecision.Outcome);
            Assert.Equal(SageActions.Soteria.Key, soteriaDecision.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void PreDowntimeHoldsSinglePhlegmaChargeForUpcomingBurstUnlessNearCap()
    {
        var tank = Ally(FirstAlly, 2, 100, 5);
        var timeline = new TimelineSchedule(
            60_000,
            [new TimelineSegment(8_000, 18_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            [new TimelineBurstWindow(25_000, 45_000, TimelineBurstMode.Allowed)]);

        InRotation(World(100, tank), mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:sage-gcd").Key;
            var epoch = combat.Snapshot.Epoch;

            var baseFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 3, dummy: false).Snapshot with { IsBoss = true }],
                statuses: [new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, 1, 25_000, 1)],
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false);

            var singleChargeStates = baseFrame.ActionStates.ToArray();
            for (var i = 0; i < singleChargeStates.Length; i++)
            {
                if (singleChargeStates[i].ActionKey == SageActions.Phlegma.Key)
                {
                    singleChargeStates[i] = singleChargeStates[i] with
                    {
                        CurrentCharges = 1,
                        MaximumCharges = 2,
                        NextChargeRemainingMs = 25_000
                    };
                    break;
                }
            }

            // 距离短停手 3s、下轮爆发 20s，单层发炎且充能剩余 25s 不会在停手期溢出：保留到爆发窗再打。
            var holdFrame = baseFrame with { ActionStates = singleChargeStates };
            var holdResult = rotation.Resolve(holdFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, holdResult.Outcome);
            Assert.Equal(SageActions.Dosis.Key, holdResult.Intent.ActionKey);

            // 满 2 层发炎在停手前立即倾泻防溢出。
            var fullResult = rotation.Resolve(baseFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, fullResult.Outcome);
            Assert.Equal(SageActions.Phlegma.Key, fullResult.Intent.ActionKey);
            return true;
        }, timeline: new StaticCombatTimeline(timeline));
    }

    [Fact]
    public void OddMinuteTimelineAllowsPsycheMedicatedDoesNotDumpPhlegmaEarlyAndThreeTargetBossMultiDots()
    {
        var bard = new PartyMemberSnapshot(2, FirstAlly, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(4, 0, 0),
            Role = JobRole.RangedDps
        };
        var timeline = new TimelineSchedule(
            240_000,
            [],
            [],
            [],
            [
                new TimelineBurstWindow(0, 25_000, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(120_000, 145_000, TimelineBurstMode.Allowed)
            ]);

        InRotation(World(100, bard), mitigate: false, heal: true, autoKardia: false, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:sage-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 奇数分钟（65s，距下轮 120s 爆发 55s）即使不在时间轴 2m 允许窗内，60s 冷却的心神风息仍正常释放。
            var oddMinutePsycheFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [bard],
                enemies: [Hostile(Enemy, 10, dummy: false).Snapshot with { IsBoss = true }],
                statuses: [new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, 1, 20_000, 1)],
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: false,
                canSubmitOgcd: true) with
            {
                Encounter = new EncounterSnapshot(true, 65_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var oddPsycheResult = rotation.Resolve(oddMinutePsycheFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, oddPsycheResult.Outcome);
            Assert.Equal(SageActions.Psyche.Key, oddPsycheResult.Intent.ActionKey);

            // 2. 起手 2.5s 喝药获得 Medicated 但 5s 团辅尚未落齐时，不误判为已入爆发提前倾泻发炎。
            var preBurstMedicatedFrame = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [bard],
                enemies: [Hostile(Enemy, 3, dummy: false).Snapshot with { IsBoss = true }],
                statuses:
                [
                    new StatusSnapshot(Enemy, SageJobFacts.EukrasianDosisIIIStatus, 1, 27_000, 1),
                    new StatusSnapshot(1, SimulatedPotions.MedicatedStatusId, 1, 29_000, 1)
                ],
                gauge: new SageGauge(1, 0, false, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Encounter = new EncounterSnapshot(true, 2_500, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var holdPhlegmaResult = rotation.Resolve(preBurstMedicatedFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, holdPhlegmaResult.Outcome);
            Assert.Equal(SageActions.Dosis.Key, holdPhlegmaResult.Intent.ActionKey);

            // 3. 3 目标首领/假人处于均衡态时，优先结算单体均衡注药 III（3×900p > 均衡失衡+2×失衡 II），不提前切 4 目标线均衡失衡。
            var boss1 = Hostile(Enemy, 3, dummy: true).Snapshot;
            var boss2 = Hostile(Enemy + 1, 4, dummy: true).Snapshot;
            var boss3 = Hostile(Enemy + 2, 5, dummy: true).Snapshot;
            var threeBossEukrasia = BuildResolveFrame(
                rotation.ActionCatalog,
                playerMp: 10_000,
                isMoving: false,
                allies: [bard],
                enemies: [boss1, boss2, boss3],
                statuses: [new StatusSnapshot(1, SageJobFacts.EukrasiaStatus, 1, 30_000, 1)],
                gauge: new SageGauge(1, 0, true, 15_000),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Encounter = new EncounterSnapshot(true, 30_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var eukrasiaFinish = rotation.Resolve(threeBossEukrasia, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, eukrasiaFinish.Outcome);
            Assert.Equal(SageActions.EukrasianDosis.Key, eukrasiaFinish.Intent.ActionKey);
            return true;
        }, timeline: new StaticCombatTimeline(timeline));
    }

    private static ActionAttempt[] Run(
        SimulatedCombatWorld world,
        int duration,
        bool mitigate = false,
        bool heal = true,
        bool autoKardia = true,
        bool burstEnabled = true,
        bool aoeEnabled = true,
        ICombatTimeline? timeline = null) =>
        InRotation(world, mitigate, heal, autoKardia, (host, combat, _) =>
        {
            combat.IsBurstEnabled = burstEnabled;
            combat.IsAoeEnabled = aoeEnabled;
            combat.IsEnabled = true;
            var trackElapsed = world.Encounter.CombatElapsedMs == 0;
            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                if (trackElapsed)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts, attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline);

    private static T InRotation<T>(
        SimulatedCombatWorld world,
        bool mitigate,
        bool heal,
        bool autoKardia,
        Func<MockDalamudHost, ICombatRoutineService, IRotationCallbackHost, T> run,
        ICombatTimeline? timeline = null)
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
                {
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                }

                overrides.AddSingleton(timeline);
            }
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallSagePackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey("AEAssist.ACR.SageAI::ai.sge"));
            var configuration = App.Resolve<Configuration>();
            configuration.TargetSelector.Enabled = false;
            configuration.CombatRoutine.AutoMitigation = mitigate;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            if (!heal)
                Assert.True(ui.SetControl("heal", SettingValue.FromBool(false)));
            if (!autoKardia)
                Assert.True(ui.SetSetting("auto_kardia", SettingValue.FromBool(false)));
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static void InstallSagePackage(string acrRootDirectory)
    {
        var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "SageAI");
        if (!File.Exists(Path.Combine(sourceRoot, "SageAI.dll")))
            throw new FileNotFoundException("The built package 'SageAI' was not found.", Path.Combine(sourceRoot, "SageAI.dll"));

        var destination = Path.Combine(acrRootDirectory, "SageAI");
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
    }

    private static CombatFrame BuildResolveFrame(
        ActionCatalog catalog,
        uint playerMp,
        bool isMoving,
        PartyMemberSnapshot[] allies,
        EntitySnapshot[] enemies,
        StatusSnapshot[] statuses,
        SageGauge gauge,
        bool canSubmitGcd,
        bool canSubmitOgcd,
        bool isDungeon = false,
        bool inBossBattle = false,
        ulong? currentTargetId = Enemy,
        string[]? onCooldownActionKeys = null)
    {
        var states = new ActionStateSnapshot[catalog.Entries.Count];
        for (var i = 0; i < catalog.Entries.Count; i++)
        {
            var entry = catalog.Entries[i];
            var onCooldown = onCooldownActionKeys is not null && Array.IndexOf(onCooldownActionKeys, entry.Key.Value) >= 0;
            var spec = SageActionTable.Resolve(entry, 100);
            states[i] = default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = spec?.ActionId ?? entry.CanonicalId,
                CastTimeMs = spec?.CastMs ?? 0,
                IsUnlocked = true,
                IsUsable = !onCooldown,
                IsOffCooldown = !onCooldown,
                CooldownRemainingMs = onCooldown ? 15_000 : 0,
                IsResourceSufficient = true,
                CurrentCharges = entry.Key.Value == "phlegma" ? (byte)2 : (byte)1,
                MaximumCharges = entry.Key.Value == "phlegma" ? (byte)2 : (byte)1,
                NativeAcceptedTargetObjectId = entry.TargetCompatibility == ActionTargetCompatibility.Hostile ? currentTargetId : null
            };
        }

        var entities = new EntitySnapshot[1 + enemies.Length + allies.Length];
        entities[0] = Self().Snapshot;
        for (var i = 0; i < enemies.Length; i++)
            entities[1 + i] = enemies[i];
        for (var i = 0; i < allies.Length; i++)
            entities[1 + enemies.Length + i] = PartyEntity(allies[i]).Snapshot;

        return default(CombatFrame) with
        {
            Header = new(500, 1, 1),
            Player = new PlayerSnapshot(
                1,
                JobId.Sage,
                100,
                Vector3.Zero,
                0f,
                100,
                100,
                playerMp,
                10_000,
                isMoving,
                false,
                null,
                null,
                false,
                true,
                currentTargetId)
            {
                Role = JobRole.Healer,
                HitboxRadiusYalms = 0.5f
            },
            CurrentTarget = new(currentTargetId),
            Party = allies,
            Entities = entities,
            Statuses = statuses,
            JobGauge = new(JobGaugeKind.Sage, 1, null) { Sage = gauge },
            ActionStates = states,
            Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, !isDungeon, false, null)
            {
                IsDungeon = isDungeon,
                InBossBattle = inBossBattle
            },
            ExecutionWindow = new ExecutionWindow(0, 2500, canSubmitGcd ? 0 : 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, canSubmitGcd, canSubmitOgcd, canSubmitOgcd, false, false),
            AutoMitigationEnabled = true
        };
    }

    private static PartyMemberSnapshot Ally(ulong id, byte slot, uint hp, float x) =>
        new(slot, id, JobId.Paladin, 100, hp, 100, 10_000, 10_000, hp == 0)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(x, 0, 0), Role = JobRole.Tank };

    private static SimEntity Self() => Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100);

    private static SimEntity Hostile(ulong id, float x, bool dummy = false) =>
        Entity(id, CombatEntityCategory.Hostile, new Vector3(x, 0, 0), 100_000, dummy);

    private static SimEntity PartyEntity(PartyMemberSnapshot member) =>
        Entity(member.ObjectId, CombatEntityCategory.PartyMember, member.PositionYalms!.Value, member.CurrentHp!.Value);

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp, bool dummy = false) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, hp == 0, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: dummy), $"Actor {id}");

    /// <summary>记录测试中产生的量谱探针行。</summary>
    private sealed class ProbeSink : Jobs.IJobProbeSink
    {
        public List<string> Rows { get; } = [];
        public void Append(string channel, string line) => Rows.Add(line);
    }

    /// <summary>离线帧不从键盘读取热键。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }

    /// <summary>向测试注入静态时间轴。</summary>
    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }
}
