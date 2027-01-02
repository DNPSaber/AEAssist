using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主加载骑士包并验证循环、忠义、安魂爆发、减伤与目标选择。</summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class PaladinCombatRunTests
{
    private const ulong Enemy = 10;

    [Theory]
    [InlineData(5, new uint[] { 9, 15, 9 }, new uint[] { 20 })]
    [InlineData(26, new uint[] { 9, 15, 21 }, new uint[] { 20 })]
    [InlineData(60, new uint[] { 9, 15, 3539 }, new uint[] { 20 })]
    [InlineData(100, new uint[] { 9, 15, 3539 }, new uint[] { 20, 36921 })]
    public void LevelSyncChoosesAvailableComboAndBurstActions(byte level, uint[] expectedCombo, uint[] expectedBursts)
    {
        var comboAttempts = RunWithFrames(World(level), 10_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsBurstEnabled = false;
        });
        var comboSkills = comboAttempts.Where(a => a.ActualId is 9 or 15 or 21 or 3539);
        Assert.Equal(expectedCombo, comboSkills.Take(expectedCombo.Length).Select(a => a.ActualId));

        var burstAttempts = Run(World(level), 10_000);
        var burstActions = burstAttempts.Where(a => a.ActualId is 20 or 7383 or 36921).Select(a => a.ActualId).Distinct();
        Assert.Equal(expectedBursts, burstActions);
    }

    [Fact]
    public void BurstUsesFightOrFlightBeforeImperatorConfiteorBladesHonorAndGoringBlade()
    {
        var world = World();
        var attempts = Run(world, 25_000);
        var fof = Assert.Single(attempts, a => a.ActualId == 20);
        var imperator = Assert.Single(attempts, a => a.ActualId == 36921);
        Assert.True(fof.SubmittedAtMs <= imperator.SubmittedAtMs);

        var confiteor = Assert.Single(attempts, a => a.ActualId == 16459);
        var faith = Assert.Single(attempts, a => a.ActualId == 25748);
        var truth = Assert.Single(attempts, a => a.ActualId == 25749);
        var valor = Assert.Single(attempts, a => a.ActualId == 25750);
        var honor = Assert.Single(attempts, a => a.ActualId == 36922);
        var goring = Assert.Single(attempts, a => a.ActualId == 3538);

        Assert.True(imperator.SubmittedAtMs < confiteor.SubmittedAtMs);
        Assert.True(confiteor.SubmittedAtMs < faith.SubmittedAtMs);
        Assert.True(faith.SubmittedAtMs < truth.SubmittedAtMs);
        Assert.True(truth.SubmittedAtMs < valor.SubmittedAtMs);
        Assert.True(valor.SubmittedAtMs < honor.SubmittedAtMs);
        Assert.True(fof.SubmittedAtMs < goring.SubmittedAtMs);
    }

    [Fact]
    public void RoyalAuthorityGrantsDivineMightAndAtonementChainAndPreventsOverwrite()
    {
        var world = World();
        world.PutOnRecast(20, 0);
        world.PutOnRecast(PaladinActions.ImperatorId, 0);

        var attempts = Run(world, 20_000);
        var royal = Assert.Single(attempts, a => a.ActualId == 3539 && a.SubmittedAtMs < 8_000);
        var afterRoyal = attempts.Where(a => a.SubmittedAtMs > royal.SubmittedAtMs && a.ActionKind == ActionKind.Gcd).ToArray();

        Assert.Contains(afterRoyal, a => a.ActualId == 7384);
        var atonement = Assert.Single(afterRoyal, a => a.ActualId == 16460);
        var supplication = Assert.Single(afterRoyal, a => a.ActualId == 36918);
        var sepulchre = Assert.Single(afterRoyal, a => a.ActualId == 36919);
        Assert.True(atonement.SubmittedAtMs < supplication.SubmittedAtMs);
        Assert.True(supplication.SubmittedAtMs < sepulchre.SubmittedAtMs);
    }

    [Theory]
    [InlineData(94, 4_500, 20_000, 36918u, 36919u)]
    [InlineData(93, 4_500, 20_000, 7384u, 36918u)]
    [InlineData(100, 2_000, 20_000, 7384u, 36918u)]
    [InlineData(100, 4_500, 4_000, 7384u, 36918u)]
    public void BurstFitsSepulchreBeforeHolySpiritOnlyWhenStrongerAndSafe(
        byte level, int burstMs, int divineMightMs, uint first, uint second)
    {
        var world = World(level);
        var player = world.Player.ObjectId;
        world.SetStatuses([
            new(player, PaladinJobFacts.FightOrFlightStatus, player, burstMs, 1),
            new(player, PaladinJobFacts.DivineMightStatus, player, divineMightMs, 1),
            new(player, PaladinJobFacts.SupplicationReadyStatus, player, 20_000, 1)
        ]);
        var attempts = RunWithFrames(world, 4_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsBurstEnabled = false;
        });
        Assert.Equal(new[] { first, second }, attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId));
    }

    [Fact]
    public void DivineMightTakesPriorityOverRequiescatStacksInSimulation()
    {
        var world = World(level: 78);
        var player = world.Player.ObjectId;
        world.SetStatuses([
            new(player, PaladinJobFacts.DivineMightStatus, player, 25_000, 1),
            new(player, PaladinJobFacts.RequiescatStatus, player, 25_000, 4)
        ]);

        Use(world, 7384);
        Assert.False(world.TryGetStatus(PaladinJobFacts.DivineMightStatus, (uint)player, out _));
        Assert.True(world.TryGetStatus(PaladinJobFacts.RequiescatStatus, (uint)player, out _));
        Assert.Equal(4, StatusStacks(world, PaladinJobFacts.RequiescatStatus, player));

        Use(world, 7384);
        Assert.Equal(3, StatusStacks(world, PaladinJobFacts.RequiescatStatus, player));
    }

    [Fact]
    public void OathAccumulatesFromAutoAttacksAndSheltronConsumesFiftyOath()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.Advance(PaladinJobFacts.AutoAttackIntervalMs * 10);
        Assert.Equal(50, Oath(world));

        Assert.True(world.TryUseAction(PaladinActions.HolySheltronId, MemActionKind.Action,
            ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.Equal(0, Oath(world));
        Assert.True(world.TryGetStatus(PaladinJobFacts.HolySheltronStatus, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void WorldModelsInterventionStatusProminenceComboMpAndStrengthPotion()
    {
        var pack = JobCatalog.For(JobId.Paladin)!;
        var world = World();
        world.SetHitRates(new SimulatedHitRates(0, 1.5, 0, 1.25));
        world.SetGauge(new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) });
        const ulong allyId = 20;
        world.SetParty([new(2, allyId, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(allyId, CombatEntityCategory.PartyMember, new Vector3(5, 0, 0), 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000)
        ]);

        // 1. 干预状态 ID 应为 1174，并在延迟落地后挂在队友身上。
        Assert.Equal(1174u, PaladinJobFacts.InterventionStatus);
        Assert.True(world.TryUseAction(PaladinActions.Intervention.CanonicalId, MemActionKind.Action,
            ResolvedActionTarget.ForObjectId(allyId)).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(PaladinJobFacts.InterventionStatus, (uint)allyId, out var interventionMs));
        Assert.InRange(interventionMs, 7_000, 8_000);

        // 2. 只有全蚀斩接日珥斩连击命中才恢复 1000 MP，裸打日珥斩不回蓝。
        world.SetPassiveMpRegen(false);
        world.SetPlayer(world.Player with { CurrentMp = 5_000 });
        Use(world, PaladinActions.Prominence.CanonicalId, self: true);
        Assert.Equal(5_000u, world.Player.CurrentMp);
        Use(world, PaladinActions.TotalEclipse.CanonicalId, self: true);
        Use(world, PaladinActions.Prominence.CanonicalId, self: true);
        Assert.Equal(6_000u, world.Player.CurrentMp);

        // 3. 刚力宝药（49234）施加 30s 强化药（49）并提供 1.10x 增伤。
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.StrengthPotionItemId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion,
            ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medicatedMs));
        Assert.InRange(medicatedMs, 28_000, 30_000);

        var ratedBefore = world.TotalRatedPotency;
        Use(world, PaladinActions.FastBlade.CanonicalId);
        Assert.Equal(220f * 1.10f, world.TotalRatedPotency - ratedBefore, precision: 2);
    }

    [Theory]
    [InlineData(141u, 1ul, 2)]
    [InlineData(0u, 1ul, 0)]
    public void InterveneSpendsChargesOnlyDuringBurstOrNearCap(uint buff, ulong buffTarget, int expected)
    {
        var world = World();
        if (buff != 0)
            world.SetStatuses([new(buffTarget, buff, 23, 15_000, 1)]);
        else
            world.PutOnRecast(16461, 20_000);
        world.PutOnRecast(20, 0);
        world.PutOnRecast(PaladinActions.ImperatorId, 0);
        world.PutOnRecast(PaladinActions.ExpiacionId, 0);
        world.PutOnRecast(23, 0);

        var attempts = Run(world, 6_000);
        Assert.Equal(expected, attempts.Count(a => a.ActualId == 16461));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void TimelineFightEndDumpsGoringBladeAndIntervene(bool reserveDash, int expectedIntervenes)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([new(player, PaladinJobFacts.GoringBladeReadyStatus, player, 20_000, 1)]);
        world.PutOnRecast(20, 0);
        world.PutOnRecast(PaladinActions.ImperatorId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 200_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 205_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(240_000, 260_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 5_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 200_000 + elapsed }),
            ("reserve-dash", reserveDash));

        Assert.Contains(attempts, a => a.ActualId == 3538);
        Assert.Equal(expectedIntervenes, attempts.Count(a => a.ActualId == 16461));
    }

    [Fact]
    public void TimelineDowntimeDumpsExpiringProcsBeforeUntargetableWindow()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([new(player, PaladinJobFacts.GoringBladeReadyStatus, player, 10_000, 1)]);
        world.PutOnRecast(20, 0);
        world.PutOnRecast(PaladinActions.ImperatorId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 80_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 200_000,
            segments: [new(84_000, 96_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(120_000, 140_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 4_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 80_000 + elapsed }));

        Assert.Equal(3538u, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CountdownPullDefaultsOnAndHonorsCancellation(bool cancelled)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { CountdownRemainingMs = 4000, InCombat = false, CombatElapsedMs = null });
        var idleEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            idleEnemy with { Snapshot = idleEnemy.Snapshot with { InCombat = false } }
        ]);
        var attempts = RunWithFrames(world, 4800, (scenario, elapsed) =>
        {
            if (cancelled && elapsed == 2000)
                scenario.SetEncounter(scenario.Encounter with { CountdownRemainingMs = null });
        });

        if (!cancelled)
        {
            var pull = Assert.Single(attempts, a => a.SubmittedAtMs < 4000);
            Assert.Equal(7384u, pull.ActualId);
            Assert.InRange(pull.SubmittedAtMs, 2500, 3999);
        }
        else
            Assert.DoesNotContain(attempts, a => a.SubmittedAtMs < 4000);
    }

    [Theory]
    [InlineData(100, 12f, 24u)]
    [InlineData(100, 4f, 7381u)]
    [InlineData(12, 4f, 7381u)]
    [InlineData(5, 2f, 9u)]
    public void AutoPullUsesAnAvailableWeaponSkillAtTheSelectedTrashMob(byte level, float distance, uint expected)
    {
        var world = AutoPullWorld(level, distance);

        Assert.Empty(Run(world, 1000));
        var attempt = Assert.Single(Run(world, 1000, ("auto-pull", true)));

        Assert.Equal(expected, attempt.ActualId);
        Assert.Equal(expected == 7381 ? world.Player.ObjectId : Enemy, attempt.TargetObjectId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AutoPullTagsNearbyPackAndLeavesIronWillToTheHost(bool autoTankStance)
    {
        var world = AutoPullWorld(distance: 4f);
        world.SetCurrentTarget(null);
        world.SetStatuses([]);

        var attempts = RunWithFrames(world, 1000, (_, _) =>
            App.Resolve<Configuration>().CombatRoutine.AutoTankStance = autoTankStance,
            ("auto-pull", true));

        Assert.Equal(7381u, attempts.First(attempt => attempt.ActionKind == ActionKind.Gcd).ActualId);
        if (autoTankStance)
        {
            Assert.Equal(28u, attempts[0].ActualId);
            Assert.Equal("host.action", Assert.Single(attempts, attempt => attempt.ActualId == 28).Source);
        }
        else
            Assert.DoesNotContain(attempts, attempt => attempt.ActualId == 28);
    }

    [Theory]
    [InlineData(true, true, 360_000, true)]
    [InlineData(true, true, 300_000, false)]
    [InlineData(false, true, 0, false)]
    [InlineData(true, false, 0, false)]
    public void PotionRequiresAnOptInConfiguredItemAndEvenMinuteBurst(bool enabled, bool configured, long elapsed, bool expected)
    {
        const uint itemId = 42_021;
        var world = World();
        world.SetEncounter(world.Encounter with { CombatElapsedMs = elapsed });
        if (configured)
        {
            world.SetPotionItemId(itemId);
            world.Declare(SimulatedActionSpec.Item(itemId, recastMs: 270_000, animationLockMs: 1100));
        }

        TimelineSchedule? offWindowTimeline = enabled && configured && !expected
            ? new TimelineSchedule(
                lengthMs: 180_000,
                segments: [],
                dotBlacklist: [],
                targets: [],
                burstWindows: [new TimelineBurstWindow(120_000, 145_000, TimelineBurstMode.Allowed)])
            : null;
        var attempts = RunWithTimeline(world, offWindowTimeline, 6500, null, ("potion", enabled));
        if (expected)
        {
            var potion = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
            var fof = Assert.Single(attempts, a => a.ActualId == 20);
            Assert.Equal(itemId, potion.ActualId);
            Assert.True(potion.SubmittedAtMs > fof.SubmittedAtMs);
        }
        else
            Assert.DoesNotContain(attempts, a => a.ActionKind == ActionKind.Potion);
    }

    [Fact]
    public void PotionEndToEndUsesStrengthPotionInTwoMinuteBurstLandsMedicatedAndEnforcesGuards()
    {
        var pack = JobCatalog.For(JobId.Paladin)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World();
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 120_000 });
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var attempts = Run(world, 8_000, ("potion", true));
        var used = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
        Assert.Equal(potion.ActionId, used.ActualId);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medicatedMs));
        Assert.True(medicatedMs > 0);

        InRotation(World(), (_, loaded) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            loaded.Ui.PublishFrame();
            var rotation = loaded.Rotation;
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;

            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 122_000,
                    IsDutyStarted = true
                },
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 15_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.Kind == ActionKind.Potion
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            var weaveReady = baseFrame with
            {
                AutoPotionEnabled = true,
                ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 1_600 }
            };
            var allowed = rotation.Resolve(weaveReady, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
            Assert.Equal(ActionKind.Potion, allowed.Intent.Kind);

            var shortWindow = baseFrame with
            {
                ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 700 }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(shortWindow, ogcdKey, 2).Outcome);

            var medicatedFrame = weaveReady with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 15_000, 1),
                    new StatusSnapshot(1, SimulatedPotions.MedicatedStatusId, 1, 28_000, 1)
                }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(medicatedFrame, ogcdKey, 3).Outcome);

            var potionEntry = catalog.Entries.Single(e => e.Kind == ActionKind.Potion);
            var recentPotionFrame = weaveReady with
            {
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, potionEntry.Key, 49234, 1, 1, null, 500, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(recentPotionFrame, ogcdKey, 4).Outcome);

            var imminentDowntime = weaveReady with
            {
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 10_000 }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(imminentDowntime, ogcdKey, 5).Outcome);
            return true;
        });
    }

    [Fact]
    public void InterveneRespectsWorldHintsDashSafetyAndNoMovement()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 15_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == PaladinActions.Intervene.CanonicalId
                        ? ((byte)2, (byte)2, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            Assert.Equal(ResolverOutcome.NoDecision,
                rotation.Resolve(frame with { WorldHints = new WorldHints { IsDashSafe = false } }, ogcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.NoDecision,
                rotation.Resolve(frame with { WorldHints = new WorldHints { ImminentSpecialMode = WorldSpecialMode.NoMovement } }, ogcdKey, 2).Outcome);

            var safe = rotation.Resolve(frame, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, safe.Outcome);
            Assert.Equal("intervene", safe.Intent.ActionKey.Value);

            var tightWeave = rotation.Resolve(
                frame with { ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 500 } },
                ogcdKey,
                4);
            Assert.Equal(ResolverOutcome.NoDecision, tightWeave.Outcome);
            return true;
        });
    }

    [Fact]
    public void FightEndHardcastsHolySpiritOverFastBladeAndSkipsStProcsOnThreeToFourTargets()
    {
        var endTimeline = new TimelineSchedule(lengthMs: 20_000, segments: [], dotBlacklist: [], targets: [], burstWindows: []);
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var enemy1 = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;

            // 1. 终战剩余 5s（2 GCD）无连击且站定时，400p 读条圣灵优于 220p 先锋剑；移动中回退先锋剑。
            var endFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy1]) with
            {
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 15_000, IsDutyStarted = true },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 9 or 7384
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 60_000L, false))
            };
            var stationary = rotation.Resolve(endFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, stationary.Outcome);
            Assert.Equal("holy-spirit", stationary.Intent.ActionKey.Value);

            var moving = rotation.Resolve(
                endFrame with { Player = endFrame.Player with { IsMoving = true } },
                gcdKey,
                2);
            Assert.Equal(ResolverOutcome.Execute, moving.Outcome);
            Assert.Equal("fast-blade", moving.Intent.ActionKey.Value);

            // 2. 3 目标跳过单体葬送剑（540p < 590p 群体循环），4 目标同时跳过单体沥血剑（700p < 786.7p）。
            var enemies3 = new[]
            {
                enemy1,
                Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 1f), 100_000).Snapshot,
                Entity(Enemy + 2, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, -1f), 100_000).Snapshot,
            };
            var aoe3Frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: enemies3) with
            {
                CurrentTarget = new(Enemy),
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.SepulchreReadyStatus, 1, 20_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7381 or 36919
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            var aoe3Res = rotation.Resolve(aoe3Frame, gcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, aoe3Res.Outcome);
            Assert.Equal("total-eclipse", aoe3Res.Intent.ActionKey.Value);

            var enemies4 = enemies3.Append(Entity(Enemy + 3, CombatEntityCategory.Hostile, new Vector3(2.0f, 0, 2f), 100_000).Snapshot).ToArray();
            var aoe4Frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: enemies4) with
            {
                CurrentTarget = new(Enemy),
                Statuses = new[]
                {
                    new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 15_000, 1),
                    new StatusSnapshot(1, PaladinJobFacts.GoringBladeReadyStatus, 1, 20_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7381 or 3538
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            var aoe4Res = rotation.Resolve(aoe4Frame, gcdKey, 4);
            Assert.Equal(ResolverOutcome.Execute, aoe4Res.Outcome);
            Assert.Equal("total-eclipse", aoe4Res.Intent.ActionKey.Value);
            return true;
        }, timeline: endTimeline);
    }

    [Fact]
    public void DisablingFrameworkAoeKeepsPaladinOnSingleTargetInAPack()
    {
        var attempts = RunWithFrames(World(enemies: 4), 24_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.DoesNotContain(attempts, a => a.ActualId is 7381 or 16457 or 16458);
        Assert.Contains(attempts, a => a.ActualId == 16459 && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 3539 && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 3538 && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 16460 && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void AoeDisabledStillUsesCircleOfScornAtFiveYalms()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(4f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true
            };
            var circleOfScorn = PaladinActions.CircleOfScorn;
            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AoeDisabled = true,
                CurrentTarget = new(Enemy),
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == circleOfScorn.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false))
            };

            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(circleOfScorn.Key, result.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void CircleOfScornRequiresTargetInsideFiveYalmCircleEvenWhenMeleeIsNativelyReachable()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var circleOfScorn = PaladinActions.CircleOfScorn;
            var states = BuildActionStates(catalog, entry => entry.CanonicalId == circleOfScorn.CanonicalId
                ? ((byte)1, (byte)1, 0L, true)
                : ((byte)1, (byte)1, 30_000L, false));

            // 模拟开启长臂猿：目标距玩家 6.0y（扣 0.5y 碰撞箱后为 5.5y > 5y），原生近战可达但超出厄运流转 5y 范围，不应空放。
            var outOfCircleEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(6f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true
            };
            var outOfCircleFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [outOfCircleEnemy]) with
            {
                CurrentTarget = new(Enemy),
                ActionStates = states
            };
            var longArmFrame = new ReachabilityFrame(outOfCircleFrame, (action, targetId) =>
                targetId == Enemy && action.Value == "fast-blade" ? true : null);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(longArmFrame, ogcdKey, 1).Outcome);

            var longArmNoAoeFrame = new ReachabilityFrame(outOfCircleFrame with { AoeDisabled = true }, (action, targetId) =>
                targetId == Enemy && action.Value == "fast-blade" ? true : null);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(longArmNoAoeFrame, ogcdKey, 2).Outcome);

            // 目标进入 5y 圆形边界（5.5y - 0.5y 碰撞箱 == 5.0y）后正常施放厄运流转。
            var edgeEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(5.5f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true
            };
            var edgeFrame = new ReachabilityFrame(
                BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [edgeEnemy]) with
                {
                    CurrentTarget = new(Enemy),
                    ActionStates = states
                },
                (action, targetId) => targetId == Enemy && action.Value == "fast-blade" ? true : null);
            var edgeResult = rotation.Resolve(edgeFrame, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, edgeResult.Outcome);
            Assert.Equal(circleOfScorn.Key, edgeResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void OutsideMeleeUsesShieldLobAndHoldsIntervene()
    {
        var world = World(distance: 12);
        var attempts = Run(world, 5000);
        Assert.Contains(attempts, a => a.ActualId is 24 or 7384 && a.TargetObjectId == Enemy);
        Assert.DoesNotContain(attempts, a => a.ActualId is 9 or 16461);
    }

    [Fact]
    public void HostMitigationControlsPaladinSelfDefenseAndIronWillRemainsIndependent()
    {
        var world = World(hp: 10);
        world.SetGauge(new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) });
        var defaults = Run(world, 5000);
        Assert.DoesNotContain(defaults, a => a.ActualId is 30 or 28 or 25746 or 36920);

        var stanceWorld = World(hp: 10);
        var stanceOnly = RunWithFrames(stanceWorld, 5000, (_, _) =>
            App.Resolve<Configuration>().CombatRoutine.AutoTankStance = true);
        Assert.Single(stanceOnly, a => a.ActualId == 28 && a.TargetObjectId == stanceWorld.Player.ObjectId);
        Assert.DoesNotContain(stanceOnly, a => a.ActualId is 30 or 25746);

        var enabledWorld = World(hp: 10);
        enabledWorld.SetGauge(new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) });
        var enabled = RunWithFrames(enabledWorld, 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<Configuration>().CombatRoutine.AutoMitigation = true;
        });
        Assert.Single(enabled, a => a.ActualId == 30 && a.TargetObjectId == enabledWorld.Player.ObjectId);
        Assert.DoesNotContain(enabled, a => a.ActualId == 28);

        // 自动减伤开启但无敌开关关闭：仍交圣盾阵等常规减伤，但不交神圣领域。
        var mitigationNoInvulnWorld = World(hp: 10);
        mitigationNoInvulnWorld.SetGauge(new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) });
        var mitigationNoInvuln = RunWithFrames(mitigationNoInvulnWorld, 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<Configuration>().CombatRoutine.AutoMitigation = true;
        }, ("auto-invuln", false));
        Assert.DoesNotContain(mitigationNoInvuln, a => a.ActualId == 30);
        Assert.Contains(mitigationNoInvuln, a => a.ActualId == 25746);

        var midHpWorld = World(hp: 55);
        midHpWorld.SetGauge(new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) });
        var midHp = RunWithFrames(midHpWorld, 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<Configuration>().CombatRoutine.AutoMitigation = true;
        });
        Assert.Contains(midHp, a => a.ActualId == 25746);
    }

    [Theory]
    [InlineData(3, false, "reprisal")]
    [InlineData(12, false, "divine-veil")]
    [InlineData(3, true, null)]
    public void PartyMitigationRespectsRangeAndExistingCoverage(float distance, bool covered, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7535 or 3540);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Paladin, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000).Snapshot },
                Statuses = covered ? new[] { new StatusSnapshot(Enemy, 1193, 11, 5000, 1) } : Array.Empty<StatusSnapshot>(),
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId, IsUnlocked = true, IsUsable = true
                }).ToArray()
            };
            var action = rotation.ResolveMitigation(frame, new MitigationRequest(Enemy, 1000, 2500), 1);
            Assert.Equal(expected, action?.ActionKey.Value);
            if (action is { } selected)
                Assert.Equal(ActionTarget.Self, selected.Target);
            return true;
        });
    }

    [Theory]
    [InlineData(true, true, 0u, 0, "sheltron")]
    [InlineData(false, true, 0u, 0, "rampart")]
    [InlineData(false, false, 0u, 0, "sentinel")]
    [InlineData(true, true, 1191u, 3_000, null)]
    [InlineData(true, true, 1191u, 500, "sheltron")]
    public void TankBusterDefensePrefersSheltronAndRespectsExistingCoverage(
        bool sheltronReady, bool rampartReady, uint statusId, long statusRemaining, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 3542 or 7531 or 17);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with { JobId = JobId.Paladin, IsDead = false, ObjectId = 1, Level = 100, HitboxRadiusYalms = 0.5f },
                Statuses = statusId == 0 ? Array.Empty<StatusSnapshot>() : new[] { new StatusSnapshot(1, statusId, 1, statusRemaining, 1) },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId switch { 3542 => 25746u, 17 => 36920u, _ => entry.CanonicalId },
                    IsUnlocked = true,
                    IsUsable = entry.CanonicalId switch { 3542 => sheltronReady, 7531 => rampartReady, _ => true }
                }).ToArray()
            };

            var action = rotation.ResolveTankBusterMitigation(frame, new MitigationRequest(Enemy, 1000, 2_500), 1);
            Assert.Equal(expected, action?.ActionKey.Value);
            if (action is { } selected)
                Assert.Equal(ActionTarget.Self, selected.Target);
            return true;
        });
    }

    [Fact]
    public void EarlyBossTankBusterOpensLongCooldownWithPreparationThenStacksSheltron()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 3542 or 7531 or 17 or 22 or 30);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false,
                InCombat = true
            };

            ActionStateSnapshot[] States(bool rampartReady) => entries.Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = entry.CanonicalId switch { 3542 => 25746u, 17 => 36920u, _ => entry.CanonicalId },
                IsUnlocked = true,
                IsUsable = entry.CanonicalId != 7531 || rampartReady
            }).ToArray();

            var baseFrame = default(CombatFrame) with
            {
                Encounter = default(EncounterSnapshot) with { IsHighEndDuty = true },
                Player = default(PlayerSnapshot) with { JobId = JobId.Paladin, IsDead = false, ObjectId = 1, Level = 100, HitboxRadiusYalms = 0.5f },
                Entities = new[] { boss },
                ActionStates = States(rampartReady: true)
            };

            var request = new MitigationRequest(Enemy, 1000, 4_500);

            var earlyRampart = rotation.ResolveTankBusterMitigation(baseFrame with { Header = new(500, 1, 1) }, request, 1);
            Assert.Equal("rampart", earlyRampart?.ActionKey.Value);
            Assert.True(earlyRampart?.IsPreparation);

            var earlySentinel = rotation.ResolveTankBusterMitigation(
                baseFrame with { Header = new(500, 1, 1), ActionStates = States(rampartReady: false) }, request, 1);
            Assert.Equal("sentinel", earlySentinel?.ActionKey.Value);
            Assert.True(earlySentinel?.IsPreparation);

            var waitWhileOutsideShortWindow = rotation.ResolveTankBusterMitigation(
                baseFrame with
                {
                    Header = new(1_500, 1, 1),
                    Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.RampartStatus, 1, 19_000, 1) }
                },
                request,
                1);
            Assert.Null(waitWhileOutsideShortWindow);

            var lateSheltron = rotation.ResolveTankBusterMitigation(
                baseFrame with
                {
                    Header = new(2_500, 1, 1),
                    Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.RampartStatus, 1, 18_000, 1) }
                },
                request,
                1);
            Assert.Equal("sheltron", lateSheltron?.ActionKey.Value);
            Assert.False(lateSheltron?.IsPreparation);
            return true;
        });
    }

    [Theory]
    [InlineData(60, 50, 60)]
    [InlineData(100, 95, 100)]
    public void ReserveOathHoldsSheltronUntilFullAndFallsBackToRampart(byte level, byte oath, uint hp)
    {
        InRotation(World(level), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var ogcd = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var frame = BuildFrame(rotation.ActionCatalog, hp, 10_000, inCombat: true, enemies: [enemy]);
            var ready = frame.ActionStates.ToArray().Where(a => a.CanonicalId is 3542 or 7531)
                .Select(a => level < 82 ? a with { ResolvedId = a.CanonicalId } : a).ToArray();
            frame = frame with
            {
                AutoMitigationEnabled = true,
                Player = frame.Player with { Level = level },
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(oath) },
                ActionStates = ready
            };
            var buster = new MitigationRequest(Enemy, 1_000, 2_500);
            Assert.Equal("sheltron", rotation.Resolve(frame, ogcd, 1).Intent.ActionKey.Value);

            Assert.True(loaded.Ui.SetSetting("reserve-oath", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, ogcd, 2).Outcome);
            Assert.Equal("rampart", rotation.ResolveTankBusterMitigation(frame, buster, 2)?.ActionKey.Value);
            Assert.Equal(NamedCommandOutcome.Execute, rotation.InvokeNamedCommand(frame, "mit.self.sheltron", 2).Outcome);

            // 普通死刑尚未进入短减窗口。即使盾阵已就绪或即将转好，也不能为保留中的短减空等。
            var healthy = frame with { Player = frame.Player with { CurrentHp = 100 } };
            var early = new MitigationRequest(Enemy, 1_000, 5_000);
            var cooling = healthy with
            {
                ActionStates = ready.Select(a => a.CanonicalId == 3542
                    ? a with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 500 } : a).ToArray()
            };
            Assert.Equal("rampart", rotation.ResolveTankBusterMitigation(healthy, early, 2)?.ActionKey.Value);
            Assert.Equal("rampart", rotation.ResolveTankBusterMitigation(cooling, early, 2)?.ActionKey.Value);

            var full = frame with { JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) } };
            Assert.Equal("sheltron", rotation.Resolve(full, ogcd, 3).Intent.ActionKey.Value);
            Assert.Equal("sheltron", rotation.ResolveTankBusterMitigation(full, buster, 3)?.ActionKey.Value);

            Assert.True(loaded.Ui.SetSetting("reserve-oath", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            Assert.Equal("sheltron", rotation.Resolve(frame, ogcd, 4).Intent.ActionKey.Value);
            Assert.Null(rotation.ResolveTankBusterMitigation(healthy, early, 4));
            Assert.Null(rotation.ResolveTankBusterMitigation(cooling, early, 4));
            return true;
        });
    }

    [Fact]
    public void ReservedOathSupportsAlliesAndCountsTheirPendingCostsBeforeSheltron()
    {
        InRotation(World(), (_, loaded) =>
        {
            Assert.True(loaded.Ui.SetSetting("reserve-oath", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            var rotation = loaded.Rotation;
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var ogcd = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var ally = new PartyMemberSnapshot(2, 20, JobId.WhiteMage, 100, 40, 100, 10_000, 10_000, false)
            {
                PositionYalms = new Vector3(5, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
            };
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var frame = BuildFrame(rotation.ActionCatalog, 60, 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(50) },
                Party = new[] { ally }
            };
            var buster = new MitigationRequest(Enemy, 1_000, 2_500);
            Assert.Equal("intervention", rotation.Resolve(frame, ogcd, 1).Intent.ActionKey.Value);
            Assert.Equal("intervention", rotation.ResolveTankBusterMitigation(frame,
                buster with { TargetObjectId = ally.ObjectId }, 1)?.ActionKey.Value);
            Assert.Equal(NamedCommandOutcome.Execute, rotation.InvokeNamedCommand(frame, "mit.ally.cover", 1).Outcome);

            foreach (var action in new[] { PaladinActions.Intervention, PaladinActions.Cover })
            {
                var pending = default(ExecutionHistoryEntry) with
                {
                    Sequence = 1, ActorObjectId = 1, TargetObjectId = ally.ObjectId,
                    ActionKey = action.Key, ActualId = action.CanonicalId,
                    OccurredAtMs = 900, State = ExecutionHistoryState.Submitted
                };
                var stale = frame with
                {
                    JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) },
                    Party = Array.Empty<PartyMemberSnapshot>(),
                    ExecutionHistory = new ExecutionHistory(new[] { pending })
                };
                Assert.NotEqual("sheltron", rotation.Resolve(stale, ogcd, 2).Intent.ActionKey.Value);
                Assert.Equal("rampart", rotation.ResolveTankBusterMitigation(stale, buster, 2)?.ActionKey.Value);
            }
            return true;
        });
    }

    [Theory]
    [InlineData(100, 100, 4_000, false)]
    [InlineData(50, 60, 4_000, false)]
    [InlineData(100, 100, 2_000, true)]
    [InlineData(50, 35, 4_000, true)]
    public void PersonalDefenseHoldsSheltronForEarlyIncomingBossTankBuster(
        byte oath, uint hp, long castRemainingMs, bool expectSheltron)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var sheltron = Assert.Single(rotation.ActionCatalog.Entries, a => a.CanonicalId == 3542);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false,
                InCombat = true,
                IsCasting = true,
                IsCastInterruptible = false,
                CastActionId = 1000,
                CastRemainingMs = castRemainingMs,
                CastTargetObjectId = 1
            };
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                AutoMitigationEnabled = true,
                Encounter = default(EncounterSnapshot) with { InCombat = true },
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Paladin,
                    IsDead = false,
                    ObjectId = 1,
                    Level = 100,
                    CurrentHp = hp,
                    MaxHp = 100,
                    PositionYalms = Vector3.Zero,
                    HitboxRadiusYalms = 0.5f
                },
                JobGauge = new JobGaugePayload(JobGaugeKind.Paladin, 1, null) { Paladin = new(oath) },
                Entities = new[] { boss },
                ActionStates = new[]
                {
                    default(ActionStateSnapshot) with
                    {
                        ActionKey = sheltron.Key,
                        Availability = Availability.Available,
                        CanonicalId = sheltron.CanonicalId,
                        ResolvedId = 25746u,
                        IsUnlocked = true,
                        IsUsable = true
                    }
                }
            };

            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (expectSheltron)
            {
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal("sheltron", result.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            }
            return true;
        });
    }

    [Fact]
    public void HighSeverityRaidwideStacksReprisalWithPreparationAndDivineVeil()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7535 or 3540);
            var baseFrame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Paladin, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3f, 0, 0), 100_000).Snapshot },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId, IsUnlocked = true, IsUsable = true
                }).ToArray()
            };
            var request = new MitigationRequest(Enemy, 1000, 2_500) { Severity = TimelineEventSeverity.High };

            var first = rotation.ResolveMitigation(baseFrame, request, 1);
            Assert.Equal("reprisal", first?.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, first?.Target);
            Assert.True(first?.IsPreparation);

            var second = rotation.ResolveMitigation(
                baseFrame with { Statuses = new[] { new StatusSnapshot(Enemy, PaladinJobFacts.ReprisalStatus, 1, 5_000, 1) } },
                request,
                1);
            Assert.Equal("divine-veil", second?.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, second?.Target);
            Assert.False(second?.IsPreparation);

            var covered = rotation.ResolveMitigation(
                baseFrame with
                {
                    Statuses = new[]
                    {
                        new StatusSnapshot(Enemy, PaladinJobFacts.ReprisalStatus, 1, 5_000, 1),
                        new StatusSnapshot(1, PaladinJobFacts.DivineVeilStatus, 1, 5_000, 1)
                    }
                },
                request,
                1);
            Assert.Null(covered);
            return true;
        });
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ShirkHotkeyTargetsOnlyAnAvailableCoTankInCombat(bool hasValidTank, bool inCombat)
    {
        const uint shirk = 7537;
        const ulong coTank = 30;
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = inCombat });
        var player = world.Player.ObjectId;
        PartyMemberSnapshot[] party =
        [
            Member(7, 31, JobId.Gunbreaker, JobRole.Tank, 4, targetable: hasValidTank),
            Member(1, player, JobId.Paladin, JobRole.Tank, 0),
            Member(2, 20, JobId.Bard, JobRole.RangedDps, 2),
            Member(3, 21, JobId.Warrior, JobRole.Tank, 3, dead: true),
            Member(4, 22, JobId.DarkKnight, JobRole.Tank, 40),
            Member(5, coTank, JobId.Warrior, JobRole.Tank, 6, targetable: hasValidTank),
        ];
        world.SetParty(party);
        world.SetEntities([
            Entity(player, CombatEntityCategory.PartyMember, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000),
            .. party.Where(m => m.ObjectId != player).Select(m =>
            {
                var entity = Entity(m.ObjectId, CombatEntityCategory.PartyMember, m.PositionYalms!.Value, m.CurrentHp!.Value);
                return entity with { Snapshot = entity.Snapshot with { IsDead = m.IsDead, IsTargetable = m.IsTargetable } };
            }),
        ]);
        var input = new HeadlessHotkeyInput();

        InRotation(world, (host, _) =>
        {
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = true;
            Advance(1500);
            Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == shirk);

            input.ShirkPressed = true;
            Advance(4000);

            if (hasValidTank && inCombat)
            {
                var attempt = Assert.Single(combat.Snapshot.Attempts, a => a.ActualId == shirk);
                Assert.Equal(coTank, attempt.TargetObjectId);
                Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
            }
            else
            {
                Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == shirk);
            }
            Assert.Equal(Enemy, world.CurrentTargetObjectId);
            return true;

            void Advance(int duration)
            {
                for (var elapsed = 0; elapsed < duration; elapsed += 100)
                {
                    world.Advance(100);
                    host.MockFramework.TriggerFrame();
                    host.MockFramework.TriggerFrame();
                }
            }
        }, input);

        static PartyMemberSnapshot Member(byte slot, ulong id, JobId job, JobRole role, float distance,
            bool dead = false, bool targetable = true) =>
            new(slot, id, job, 100, dead ? 0u : 100u, 100, 10_000, 10_000, dead)
            {
                Role = role, PositionYalms = new Vector3(distance, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = targetable,
            };
    }

    [Fact]
    public void PaladinOverlayPanesAndStandardCommandsAreDeclaredWithSpecs()
    {
        string[] expectedCommands =
        [
            "ShirkOtherTank",
            "mit.party.reprisal",
            "mit.party.divine_veil",
            "mit.party.passage_of_arms",
            "mit.self.rampart",
            "mit.self.sentinel",
            "mit.self.sheltron",
            "mit.self.bulwark",
            "mit.self.hallowed_ground",
            "mit.ally.intervention",
            "mit.ally.cover",
            "util.anti_kb",
            "util.interrupt"
        ];

        var result = InRotation(World(), (_, loaded) =>
        {
            var controlsPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
            foreach (var cmd in expectedCommands)
            {
                var registered = Assert.Single(loaded.Rotation.NamedCommands, c => c.Name == cmd);
                Assert.NotNull(registered.Spec);
                Assert.False(string.IsNullOrWhiteSpace(registered.Spec!.Summary));
            }
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");
            Assert.True(loaded.Ui.SetSetting("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-pull"].Bool);
            Assert.False(loaded.Ui.ContractSettings["auto-clemency"].Bool);
            Assert.True(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.True(loaded.Ui.ContractSettings["hold-intervene-moving"].Bool);

            Assert.True(loaded.Ui.SetSetting("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["auto-pull"].Bool);
            Assert.True(loaded.Ui.ContractSettings["auto-invuln"].Bool);

            Assert.Contains("oath", JobCatalog.For(JobId.Paladin)!.Client.TimelineGaugeFields);
            return (controlsPane.ItemKeys.ToArray(), hotkeysPane.ItemKeys.ToArray());
        });

        Assert.Contains("auto-pull", result.Item1);
        Assert.DoesNotContain("countdown-pull", result.Item1);
        Assert.DoesNotContain("potion", result.Item1);
        Assert.DoesNotContain("dungeon-save-burst", result.Item1);
        Assert.DoesNotContain("auto-invuln", result.Item1);
        Assert.Contains("host.combat.auto-mitigation", result.Item1);
        Assert.Contains("host.combat.burst", result.Item1);
        Assert.Contains("host.combat.aoe", result.Item1);
        Assert.Contains("host.combat.auto-interrupt", result.Item1);
        Assert.Contains("host.combat.auto-potion", result.Item1);
        Assert.Equal(6, result.Item2.Length);
        Assert.Contains("shirk-other-tank", result.Item2);
        Assert.Contains("mit.party.reprisal", result.Item2);
        Assert.Contains("mit.party.divine_veil", result.Item2);
        Assert.Contains("mit.self.rampart", result.Item2);
        Assert.Contains("util.anti_kb", result.Item2);
        Assert.Contains("mit.self.hallowed_ground", result.Item2);
    }

    [Fact]
    public void ChannelingPassageOfArmsStopsAllCombatAndEnmityLanes()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            Assert.True(loaded.Ui.SetControl("auto-pull", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            var pullKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Pull).Key;
            var alwaysKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Always).Key;
            var enmityGcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Gcd).Key;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;

            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, isDungeon: true,
                enemies: [Trash(Enemy, 2.5f, victim: 1).Snapshot]) with
            {
                CurrentTarget = new(Enemy),
                ExecutionWindow = default(ExecutionWindow) with
                {
                    GcdDurationMs = 2_500,
                    CanSubmitGcd = true,
                    OgcdQueueOpen = true,
                    CanSubmitOgcd = true
                }
            };

            var normalGcd = rotation.Resolve(baseFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, normalGcd.Outcome);

            var channeling = baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.PassageOfArmsStatus, 1, 10_000, 1) }
            };
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(channeling, pullKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(channeling, enmityGcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(channeling, gcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(channeling, ogcdKey, 1).Outcome);

            var idleChanneling = channeling with
            {
                ExecutionWindow = default(ExecutionWindow) with
                {
                    GcdDurationMs = 2_500,
                    GcdRemainingMs = 0,
                    OgcdQueueOpen = true,
                    CanSubmitOgcd = false
                }
            };
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(idleChanneling, alwaysKey, 1).Outcome);
            return true;
        });
    }

    [Fact]
    public void PendingPassageOfArmsStopsEnmityAndCombatLanesAndZeroRemainingStatusWorks()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            Assert.True(loaded.Ui.SetControl("auto-pull", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            var pullKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Pull).Key;
            var alwaysKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Always).Key;
            var enmityGcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Gcd).Key;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;

            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, isDungeon: true,
                enemies: [Trash(Enemy, 2.5f, victim: 1).Snapshot]) with
            {
                Header = new(1_000, 1, 1),
                CurrentTarget = new(Enemy),
                ExecutionWindow = default(ExecutionWindow) with
                {
                    GcdDurationMs = 2_500,
                    CanSubmitGcd = true,
                    OgcdQueueOpen = true,
                    CanSubmitOgcd = true
                }
            };

            // 武装戍卫刚提交尚未落地时，仇恨 Pull/Gcd/IdleOgcd 与常规战斗链路一并挂起。
            var pendingPassage = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = PaladinActions.PassageOfArms.Key,
                ActualId = PaladinActions.PassageOfArms.CanonicalId,
                OccurredAtMs = 800,
                State = ExecutionHistoryState.Submitted
            };
            var startingFrame = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { pendingPassage })
            };
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(startingFrame, pullKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(startingFrame, enmityGcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(startingFrame, gcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(startingFrame, ogcdKey, 1).Outcome);

            var idleStartingFrame = startingFrame with
            {
                ExecutionWindow = default(ExecutionWindow) with
                {
                    GcdDurationMs = 2_500,
                    GcdRemainingMs = 0,
                    OgcdQueueOpen = true,
                    CanSubmitOgcd = false
                }
            };
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(idleStartingFrame, alwaysKey, 1).Outcome);

            // IsPermanent = true 的 0ms 状态仍应被 HasStatus 识别（例如神圣魔法效果提高触发圣灵）。
            var zeroRemainingDivineMight = baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.DivineMightStatus, 1, 0, 1) { IsPermanent = true } }
            };
            var dmResult = rotation.Resolve(zeroRemainingDivineMight, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, dmResult.Outcome);
            Assert.Equal(PaladinActions.HolySpirit.Key, dmResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void UtilInterruptCommandWeavesInterjectAndHostControlsAutoInterrupt()
    {
        InRotation(World(), (combat, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var castingEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true,
                IsCasting = true,
                IsCastInterruptible = true,
                CastActionId = 1000,
                CastRemainingMs = 2_000
            };

            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [castingEnemy]) with
            {
                CurrentTarget = new(Enemy)
            };

            Assert.NotEqual("interject", rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey.Value);

            var cmdOk = rotation.InvokeNamedCommand(frame, "util.interrupt", 1);
            Assert.Equal(NamedCommandOutcome.Execute, cmdOk.Outcome);
            Assert.Equal("interject", cmdOk.Intent.ActionKey.Value);

            var nonInterruptible = frame with
            {
                Entities = new[] { frame.Entities.Span[0], castingEnemy with { IsCastInterruptible = false } }
            };
            Assert.Equal(NamedCommandOutcome.Rejected, rotation.InvokeNamedCommand(nonInterruptible, "util.interrupt", 1).Outcome);
            return true;
        });
    }

    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, true, true)]
    public void DungeonDyingPackHoldsBurstCooldownsWhileBossShootsNormally(
        bool inBossBattle, bool targetIsBoss, bool dungeonSaveBurst, bool expectsBurst)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var lowEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 15).Snapshot with
            {
                InCombat = true,
                IsBoss = targetIsBoss,
                IsDummy = false
            };

            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, isDungeon: true, inBossBattle: inBossBattle, enemies: [lowEnemy]) with
            {
                CurrentTarget = new(Enemy),
                DungeonSaveBurstDisabled = !dungeonSaveBurst
            };
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal("fight-or-flight", result.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            }

            // 战逃已开启、调停仅 1 层（非临近溢出）时，残血小怪仍应保留绝对统治与调停。
            var midBurstFrame = frame with
            {
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 12_000, 1) },
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == PaladinActions.Intervene.CanonicalId
                    ? ((byte)1, (byte)2, 20_000L, true)
                    : entry.CanonicalId == PaladinActions.Requiescat.CanonicalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            var midBurstResult = rotation.Resolve(midBurstFrame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, midBurstResult.Outcome);
                Assert.Equal("requiescat", midBurstResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, midBurstResult.Outcome);
            }

            // 若连绝命/绝对统治也在冷却，仅剩 1 层调停时同样在残血小怪保留、Boss 战正常施放。
            var interveneOnlyFrame = midBurstFrame with
            {
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == PaladinActions.Intervene.CanonicalId
                    ? ((byte)1, (byte)2, 20_000L, true)
                    : ((byte)1, (byte)1, 0L, false))
            };
            var interveneResult = rotation.Resolve(interveneOnlyFrame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, interveneResult.Outcome);
                Assert.Equal("intervene", interveneResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, interveneResult.Outcome);
            }

            // 残血小怪下若调停已满层（临近溢出），仍允许泄出一层防停转。
            if (!expectsBurst)
            {
                var cappedInterveneFrame = midBurstFrame with
                {
                    ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == PaladinActions.Intervene.CanonicalId
                        ? ((byte)2, (byte)2, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
                };
                var cappedResult = rotation.Resolve(cappedInterveneFrame, ogcdKey, 1);
                Assert.Equal(ResolverOutcome.Execute, cappedResult.Outcome);
                Assert.Equal("intervene", cappedResult.Intent.ActionKey.Value);
            }

            return true;
        });
    }

    [Fact]
    public void TrashMitigationWaitsForSettledMotionAndRotatesExclusively()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            EntitySnapshot[] pack =
            [
                Trash(10, 2f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 },
                Trash(11, 2.5f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 },
                Trash(12, 3f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 },
                Trash(13, 3.5f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 },
            ];

            var baseFrame = BuildFrame(catalog, hp: 90, mp: 10_000, inCombat: true, isDungeon: true, enemies: pack) with
            {
                AutoMitigationEnabled = true,
                CurrentTarget = new(10),
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 17 or 7531 or 7548 or 22 or 7535
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            Assert.True(rotation.OnEnter().Succeeded);

            // 1. 移动途中与刚停下不足 1000ms 时暂缓小怪减伤。
            var movingFrame = baseFrame with
            {
                Header = new(500, 1, 1),
                Player = baseFrame.Player with { IsMoving = true }
            };
            rotation.OnUpdate(movingFrame, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(movingFrame, ogcdKey, 1).Outcome);

            var justStopped = baseFrame with
            {
                Header = new(1_000, 1, 1),
                Player = baseFrame.Player with { IsMoving = false }
            };
            rotation.OnUpdate(justStopped, 2);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(justStopped, ogcdKey, 2).Outcome);

            // 2. 停稳达到 1000ms 后按 Sentinel → Rampart → ArmsLength → Bulwark → Reprisal 互斥轮转。
            var settled = baseFrame with
            {
                Header = new(2_000, 1, 1),
                Player = baseFrame.Player with { IsMoving = false }
            };
            rotation.OnUpdate(settled, 3);

            var first = rotation.Resolve(settled, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, first.Outcome);
            Assert.Equal("sentinel", first.Intent.ActionKey.Value);

            // 若已有 Sentinel/Guardian 生效则互斥锁阻断叠加。
            var covered = settled with
            {
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.GuardianStatus, 1, 10_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(covered, ogcdKey, 3).Outcome);

            var second = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7531 or 7548 or 22 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("rampart", second.Intent.ActionKey.Value);

            var third = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7548 or 22 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("arms-length", third.Intent.ActionKey.Value);

            var fourth = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 22 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("bulwark", fourth.Intent.ActionKey.Value);

            var fifth = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("reprisal", fifth.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void ReserveDashNeedsTwoKnownChargesAndCanBeReleasedDuringBurst()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcd = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true,
                enemies: [Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot]) with
            {
                CurrentTarget = new(Enemy),
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 10_000, 1) },
            };

            ResolverResult Resolve(byte? charges)
            {
                var states = BuildActionStates(catalog, entry =>
                    ((byte)1, (byte)2, 0L, entry.CanonicalId == PaladinActions.Intervene.CanonicalId));
                var index = Array.FindIndex(states, state => state.CanonicalId == PaladinActions.Intervene.CanonicalId);
                states[index] = states[index] with { CurrentCharges = charges };
                return rotation.Resolve(frame with { ActionStates = states }, ogcd, 1);
            }

            Assert.True(loaded.Ui.SetControl("reserve-dash", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            Assert.Equal(ResolverOutcome.NoDecision, Resolve(null).Outcome);
            Assert.Equal(ResolverOutcome.NoDecision, Resolve(1).Outcome);
            Assert.Equal("intervene", Resolve(2).Intent.ActionKey.Value);

            Assert.True(loaded.Ui.SetControl("reserve-dash", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            Assert.Equal("intervene", Resolve(1).Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void HoldInterveneWhileMovingSuppressesDashUnlessSettingDisabled()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true,
                enemies: [Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot]);
            var frame = baseFrame with
            {
                CurrentTarget = new(Enemy),
                Player = baseFrame.Player with { IsMoving = true },
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 10_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == PaladinActions.Intervene.CanonicalId
                        ? ((byte)2, (byte)2, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, ogcdKey, 1).Outcome);

            Assert.True(loaded.Ui.SetSetting("hold-intervene-moving", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var allowed = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
            Assert.Equal("intervene", allowed.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void AutoClemencyHealsSelfWhenCriticalOrHealersDeadAndDefaultsOff()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var baseFrame = BuildFrame(catalog, hp: 25, mp: 2_000, inCombat: true, enemies: [enemy]);
            var criticalFrame = baseFrame with
            {
                CurrentTarget = new(Enemy),
                Player = baseFrame.Player with { IsMoving = false },
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.RequiescatStatus, 1, 2_000, 4) }
            };

            // 默认关闭：不交深仁厚泽，照常处理安魂紧急窗口。
            var defaultResult = rotation.Resolve(criticalFrame, gcdKey, 1);
            Assert.NotEqual("clemency", defaultResult.Intent.ActionKey.Value);

            // 开启且 HP <= 30%：优先于 requiescat-urgent 对自身施放深仁厚泽。
            Assert.True(loaded.Ui.SetSetting("auto-clemency", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            var selfRescue = rotation.Resolve(criticalFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, selfRescue.Outcome);
            Assert.Equal("clemency", selfRescue.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, selfRescue.Intent.Target);

            // 移动中不读深仁厚泽。
            var movingCritical = criticalFrame with
            {
                Player = criticalFrame.Player with { IsMoving = true }
            };
            Assert.NotEqual("clemency", rotation.Resolve(movingCritical, gcdKey, 1).Intent.ActionKey.Value);

            // HP = 45% 时：治疗存活不触发，治疗全部阵亡时触发自救。
            var midHpLivingHealer = criticalFrame with
            {
                Player = criticalFrame.Player with { CurrentHp = 45, MaxHp = 100 },
                Party = new[]
                {
                    new PartyMemberSnapshot(1, 1, JobId.Paladin, 100, 45, 100, 2_000, 10_000, false) { Role = JobRole.Tank },
                    new PartyMemberSnapshot(2, 20, JobId.WhiteMage, 100, 80, 100, 10_000, 10_000, false) { Role = JobRole.Healer }
                }
            };
            Assert.NotEqual("clemency", rotation.Resolve(midHpLivingHealer, gcdKey, 1).Intent.ActionKey.Value);

            var midHpDeadHealer = midHpLivingHealer with
            {
                Party = new[]
                {
                    new PartyMemberSnapshot(1, 1, JobId.Paladin, 100, 45, 100, 2_000, 10_000, false) { Role = JobRole.Tank },
                    new PartyMemberSnapshot(2, 20, JobId.WhiteMage, 100, 0, 100, 0, 10_000, true) { Role = JobRole.Healer }
                }
            };
            var deadHealerRescue = rotation.Resolve(midHpDeadHealer, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, deadHealerRescue.Outcome);
            Assert.Equal("clemency", deadHealerRescue.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, deadHealerRescue.Intent.Target);
            return true;
        });
    }

    [Fact]
    public void NativeUnreachableMeleeFallsBackToRangedInsteadOfDeadlocking()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy)
            };

            var spyFrame = new ReachabilityFrame(baseFrame, (action, targetId) =>
            {
                if (targetId != Enemy)
                    return null;
                return action.Value is "shield-lob" or "holy-spirit" ? true : false;
            });

            var gcd = rotation.Resolve(spyFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
            Assert.True(gcd.Intent.ActionKey.Value is "holy-spirit" or "shield-lob",
                $"Expected ranged fallback when melee is natively unreachable, actual {gcd.Intent.ActionKey.Value}.");

            // 同理在 oGCD 窗口中若近战不可达，应跳过近战限定能力技（如偿赎/调停）。
            var ogcdSpy = new ReachabilityFrame(baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 10_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 29 or 16461 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, (action, _) => action.Value is "fast-blade" or "spirits-within" or "intervene" ? false : null);

            var ogcd = rotation.Resolve(ogcdSpy, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.NoDecision, ogcd.Outcome);
            return true;
        });
    }

    [Fact]
    public void PendingInterventionBlocksAllyProtectionForSameTarget()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var ally = new PartyMemberSnapshot(2, 20, JobId.WhiteMage, 100, 40, 100, 10_000, 10_000, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(5, 0, 0),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true
            };
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var states = BuildActionStates(catalog, entry =>
                entry.CanonicalId == PaladinActions.Intervention.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 15_000L, false));
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                CurrentTarget = new(Enemy),
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) },
                Party = new[] { ally },
                ActionStates = states
            };
            var request = new MitigationRequest(Enemy, 1_000, 4_000) { TargetObjectId = ally.ObjectId };
            var first = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(baseFrame, request, 1));
            Assert.Equal(PaladinActions.Intervention.Key, first.ActionKey);
            var laneFirst = rotation.Resolve(baseFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, laneFirst.Outcome);
            Assert.Equal(PaladinActions.Intervention.Key, laneFirst.Intent.ActionKey);

            foreach (var state in new[] { ExecutionHistoryState.Submitted, ExecutionHistoryState.Confirmed })
            {
                var pending = default(ExecutionHistoryEntry) with
                {
                    Sequence = 1,
                    ActorObjectId = 1,
                    TargetObjectId = ally.ObjectId,
                    ActionKey = PaladinActions.Intervention.Key,
                    ActualId = PaladinActions.Intervention.CanonicalId,
                    OccurredAtMs = 1_000,
                    State = state
                };
                var pendingFrame = baseFrame with
                {
                    ExecutionHistory = new ExecutionHistory(new[] { pending })
                };
                Assert.Null(rotation.ResolveTankBusterMitigation(pendingFrame, request, 1));
                Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingFrame, ogcdKey, 1).Outcome);
            }

            var rejected = default(ExecutionHistoryEntry) with
            {
                Sequence = 2,
                ActorObjectId = 1,
                TargetObjectId = ally.ObjectId,
                ActionKey = PaladinActions.Intervention.Key,
                ActualId = PaladinActions.Intervention.CanonicalId,
                OccurredAtMs = 1_000,
                State = ExecutionHistoryState.Rejected
            };
            var retryFrame = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { rejected })
            };
            var retry = rotation.Resolve(retryFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, retry.Outcome);
            Assert.Equal(PaladinActions.Intervention.Key, retry.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void PendingBurstChannelAndSheltronInterventionGuardsWorkAsExpected()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 16459 or 25748 or 25749 or 25750
                        ? ((byte)1, (byte)1, 30_000L, false)
                        : ((byte)1, (byte)1, 0L, true))
            };

            // 1. 战逃反应与安魂/君临待落地期间阻断 GcdFillerSpenders / GcdCombo / GcdRangedFallback。
            var recentFof = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = PaladinActions.FightOrFlight.Key,
                ActualId = PaladinActions.FightOrFlight.CanonicalId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var pendingFof = baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.AtonementReadyStatus, 1, 20_000, 1) },
                ExecutionHistory = new ExecutionHistory(new[] { recentFof })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingFof, gcdKey, 1).Outcome);

            var landedFof = pendingFof with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, PaladinJobFacts.AtonementReadyStatus, 1, 20_000, 1)
                }
            };
            var afterFof = rotation.Resolve(landedFof, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, afterFof.Outcome);
            Assert.Equal(PaladinActions.Atonement.Key, afterFof.Intent.ActionKey);

            var recentReq = default(ExecutionHistoryEntry) with
            {
                Sequence = 2,
                ActorObjectId = 1,
                TargetObjectId = Enemy,
                ActionKey = PaladinActions.Requiescat.Key,
                ActualId = PaladinActions.ImperatorId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var pendingReq = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { recentReq })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingReq, gcdKey, 1).Outcome);

            var landedReq = pendingReq with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 25748 or 25749 or 25750
                        ? ((byte)1, (byte)1, 30_000L, false)
                        : ((byte)1, (byte)1, 0L, true)),
                Statuses = new[]
                {
                    new StatusSnapshot(1, PaladinJobFacts.RequiescatStatus, 1, 30_000, 4),
                    new StatusSnapshot(1, PaladinJobFacts.ConfiteorReadyStatus, 1, 30_000, 1)
                }
            };
            var confiteor = rotation.Resolve(landedReq, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, confiteor.Outcome);
            Assert.Equal(PaladinActions.Confiteor.Key, confiteor.Intent.ActionKey);

            // 2. 武装戍卫刚提交尚未落地时，HoldIfChannelingOrStarting 与减伤入口立即挂起。
            var recentPassage = default(ExecutionHistoryEntry) with
            {
                Sequence = 3,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = PaladinActions.PassageOfArms.Key,
                ActualId = PaladinActions.PassageOfArms.CanonicalId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var startingPassage = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { recentPassage })
            };
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(startingPassage, gcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(startingPassage, ogcdKey, 1).Outcome);
            Assert.Null(rotation.ResolveMitigation(startingPassage, new MitigationRequest(Enemy, 1_000, 2_500), 1));
            Assert.Null(rotation.ResolveTankBusterMitigation(startingPassage, new MitigationRequest(Enemy, 1_000, 2_500), 1));

            // 3. 神圣领域提交防抖阻断同窗重复自保。
            var recentHallowed = default(ExecutionHistoryEntry) with
            {
                Sequence = 4,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = PaladinActions.HallowedGround.Key,
                ActualId = PaladinActions.HallowedGround.CanonicalId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var criticalHallowed = BuildFrame(catalog, hp: 10, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == PaladinActions.HallowedGround.CanonicalId
                    || entry.CanonicalId == PaladinActions.Sheltron.CanonicalId
                    || entry.CanonicalId == PaladinActions.Bulwark.CanonicalId
                    || entry.CanonicalId == PaladinActions.Rampart.CanonicalId
                    || entry.CanonicalId == PaladinActions.Sentinel.CanonicalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false)),
                ExecutionHistory = new ExecutionHistory(new[] { recentHallowed })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(criticalHallowed, ogcdKey, 1).Outcome);

            // 4. 忠义 < 100 且刚提交圣盾阵时，阻止干预；忠义为 100 时放行干预。
            var ally = new PartyMemberSnapshot(2, 20, JobId.WhiteMage, 100, 40, 100, 10_000, 10_000, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(5, 0, 0),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true
            };
            var recentSheltron = default(ExecutionHistoryEntry) with
            {
                Sequence = 5,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = PaladinActions.Sheltron.Key,
                ActualId = PaladinActions.HolySheltronId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var interventionStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == PaladinActions.Intervention.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            var blockedIntervention = baseFrame with
            {
                AutoMitigationEnabled = true,
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(50) },
                Party = new[] { ally },
                ActionStates = interventionStates,
                ExecutionHistory = new ExecutionHistory(new[] { recentSheltron })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(blockedIntervention, ogcdKey, 1).Outcome);
            Assert.Null(rotation.ResolveTankBusterMitigation(
                blockedIntervention,
                new MitigationRequest(Enemy, 1_000, 2_500) { TargetObjectId = ally.ObjectId },
                1));

            var allowedIntervention = blockedIntervention with
            {
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) }
            };
            var intervention = rotation.Resolve(allowedIntervention, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, intervention.Outcome);
            Assert.Equal(PaladinActions.Intervention.Key, intervention.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(ally.ObjectId), intervention.Intent.Target);
            return true;
        });
    }

    [Fact]
    public void OpenerHoldsFightOrFlightUntilRoyalAuthorityAndWeavesPotionBeforeImperator()
    {
        InRotation(World(), (_, loaded) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            loaded.Ui.PublishFrame();
            var rotation = loaded.Rotation;
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;

            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false
            };

            // 起手 700ms 仅有先锋剑连击时暂缓战逃，待王权剑付与预备后再开。
            var earlyComboFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [boss]) with
            {
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 700,
                    IsDutyStarted = true
                },
                Player = new PlayerSnapshot(
                    1, JobId.Paladin, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                    IsMoving: false, IsDead: false, InCombat: true)
                {
                    Role = JobRole.Tank,
                    HitboxRadiusYalms = 0.5f,
                    Combo = new ComboSnapshot(PaladinActions.FastBlade.CanonicalId, 28_000)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 20 or 7383
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(earlyComboFrame, ogcdKey, 1).Outcome);

            // 王权剑付与神圣魔法效果提高后，立即释放战逃反应。
            var procReadyFrame = earlyComboFrame with
            {
                Encounter = earlyComboFrame.Encounter with { CombatElapsedMs = 5_700 },
                Statuses = new[] { new StatusSnapshot(1, PaladinJobFacts.DivineMightStatus, 1, 30_000, 1) }
            };
            var fofResult = rotation.Resolve(procReadyFrame, ogcdKey, 2);
            Assert.Equal(ResolverOutcome.Execute, fofResult.Outcome);
            Assert.Equal(PaladinActions.FightOrFlight.Key, fofResult.Intent.ActionKey);

            // 战逃生效后，爆发药与绝对统治同窗就绪且织入窗充足时优先喝药再开绝对统治。
            var burstWeaveFrame = procReadyFrame with
            {
                ExecutionWindow = procReadyFrame.ExecutionWindow with { GcdRemainingMs = 1_600 },
                Statuses = new[]
                {
                    new StatusSnapshot(1, PaladinJobFacts.FightOrFlightStatus, 1, 19_000, 1),
                    new StatusSnapshot(1, PaladinJobFacts.DivineMightStatus, 1, 29_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.Kind == ActionKind.Potion || entry.CanonicalId == 7383
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            var potionResult = rotation.Resolve(burstWeaveFrame with { AutoPotionEnabled = true }, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, potionResult.Outcome);
            Assert.Equal(ActionKind.Potion, potionResult.Intent.Kind);

            // 3+ 目标群怪不延迟起手战逃。
            var packFrame = earlyComboFrame with
            {
                Entities = new[]
                {
                    earlyComboFrame.Entities.Span[0],
                    boss,
                    Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 1f), 100_000).Snapshot,
                    Entity(Enemy + 2, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, -1f), 100_000).Snapshot
                }
            };
            var aoeFof = rotation.Resolve(packFrame, ogcdKey, 4);
            Assert.Equal(ResolverOutcome.Execute, aoeFof.Outcome);
            Assert.Equal(PaladinActions.FightOrFlight.Key, aoeFof.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void TwoTargetLv100UsesSingleTargetInMeleeAndAreaComboOutsideMelee()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var nonBladeStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId is 16459 or 25748 or 25749 or 25750
                    ? ((byte)1, (byte)1, 30_000L, false)
                    : ((byte)1, (byte)1, 0L, true));

            var meleeA = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with { IsBoss = true, IsDummy = false };
            var meleeB = Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(-2.5f, 0, 0), 100_000).Snapshot with { IsBoss = true, IsDummy = false };
            var meleeFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [meleeA, meleeB]) with
            {
                CurrentTarget = new(Enemy),
                ActionStates = nonBladeStates
            };
            var meleeGcd = rotation.Resolve(meleeFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, meleeGcd.Outcome);
            Assert.Equal(PaladinActions.FastBlade.Key, meleeGcd.Intent.ActionKey);

            var midA = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(4.5f, 0, 0), 100_000).Snapshot with { IsBoss = true, IsDummy = false };
            var midB = Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(-4.5f, 0, 0), 100_000).Snapshot with { IsBoss = true, IsDummy = false };
            var outOfMeleeFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [midA, midB]) with
            {
                CurrentTarget = new(Enemy),
                ActionStates = nonBladeStates
            };
            var aoeGcd = rotation.Resolve(outOfMeleeFrame, gcdKey, 2);
            Assert.Equal(ResolverOutcome.Execute, aoeGcd.Outcome);
            Assert.Equal(PaladinActions.TotalEclipse.Key, aoeGcd.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void AutoInvulnSkipsForcedHpToOneAndStillSupportsToggle()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var hallowedOnlyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == PaladinActions.HallowedGround.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            var hallowedAndSheltronStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == PaladinActions.HallowedGround.CanonicalId
                || entry.CanonicalId == PaladinActions.Sheltron.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            var oneHpFrame = BuildFrame(catalog, hp: 1, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) },
                ActionStates = hallowedAndSheltronStates
            };
            var busterFrame = oneHpFrame with
            {
                Player = oneHpFrame.Player with { CurrentHp = 30, MaxHp = 100 },
                ActionStates = hallowedOnlyStates
            };
            var request = new MitigationRequest(Enemy, 1_000, 2_000)
            {
                MarkerKind = DamageMarkerKind.TankBuster,
                TargetObjectId = 1
            };

            // 默认开启：普通 10% 低血量仍会自动交神圣领域。
            var lowHpFrame = oneHpFrame with
            {
                Player = oneHpFrame.Player with { CurrentHp = 10, MaxHp = 100 },
                ActionStates = hallowedOnlyStates
            };
            var lowHp = rotation.Resolve(lowHpFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, lowHp.Outcome);
            Assert.Equal("hallowed-ground", lowHp.Intent.ActionKey.Value);

            // 机制把血量压到恰好 1：自动无敌被暂缓，但圣盾阵等非无敌自保仍可使用。
            var oneHp = rotation.Resolve(oneHpFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, oneHp.Outcome);
            Assert.Equal("sheltron", oneHp.Intent.ActionKey.Value);

            // 已知强制 1 血技能（佐迪亚克「悲痛」27687）结算后，血量仍在 12% 内也暂缓自动无敌。
            var kokytosEvents = new CombatEventBatch(900, 1_000, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, Enemy, 27687u, 1_000, 0, 1, 1) });
            Assert.Equal(ResolverOutcome.NoDecision,
                rotation.Resolve(lowHpFrame with { Events = kokytosEvents }, ogcdKey, 1).Outcome);
            var eventWithSheltron = rotation.Resolve(
                lowHpFrame with { Events = kokytosEvents, ActionStates = hallowedAndSheltronStates },
                ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, eventWithSheltron.Outcome);
            Assert.Equal("sheltron", eventWithSheltron.Intent.ActionKey.Value);

            // 死刑无其他减伤时仍可用神圣领域兜底。
            Assert.Equal("hallowed-ground",
                rotation.ResolveTankBusterMitigation(busterFrame, request, 1)?.ActionKey.Value);

            // 手动关闭开关后，普通低血量与死刑兜底都不再自动交无敌。
            Assert.True(loaded.Ui.SetSetting("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(lowHpFrame, ogcdKey, 2).Outcome);
            Assert.Null(rotation.ResolveTankBusterMitigation(busterFrame, request, 2));
            return true;
        });
    }

    [Fact]
    public void TimelineActiveSuppressesAutoInvulnButKeepsManualTimelineControl()
    {
        static (ResolverResult LowHp, string? Buster, NamedCommandOutcome Command) Resolve(LoadedRotation loaded)
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var hallowedStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == PaladinActions.HallowedGround.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            var lowHpFrame = BuildFrame(catalog, hp: 10, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                JobGauge = new(JobGaugeKind.Paladin, 1, null) { Paladin = new(100) },
                ActionStates = hallowedStates
            };
            var request = new MitigationRequest(Enemy, 1_000, 2_000)
            {
                MarkerKind = DamageMarkerKind.TankBuster,
                TargetObjectId = 1
            };
            return (rotation.Resolve(lowHpFrame, ogcdKey, 1),
                rotation.ResolveTankBusterMitigation(lowHpFrame, request, 1)?.ActionKey.Value,
                rotation.InvokeNamedCommand(lowHpFrame, "mit.self.hallowed_ground", 1).Outcome);
        }

        var withoutTimeline = InRotation(World(), (_, loaded) => Resolve(loaded));
        Assert.Equal("hallowed-ground", withoutTimeline.LowHp.Intent.ActionKey.Value);
        Assert.Equal("hallowed-ground", withoutTimeline.Buster);
        Assert.Equal(NamedCommandOutcome.Execute, withoutTimeline.Command);

        var withTimeline = InRotation(
            World(),
            (_, loaded) => Resolve(loaded),
            timeline: new TimelineSchedule(300_000, [], [], [], []));
        Assert.NotEqual("hallowed-ground", withTimeline.LowHp.Intent.ActionKey.Value);
        Assert.NotEqual("hallowed-ground", withTimeline.Buster);
        Assert.Equal(NamedCommandOutcome.Execute, withTimeline.Command);
    }

    private static CombatFrame BuildFrame(
        ActionCatalog catalog,
        uint hp,
        uint mp,
        bool inCombat,
        bool isDungeon = false,
        bool inBossBattle = false,
        EntitySnapshot[]? enemies = null)
    {
        var player = new PlayerSnapshot(
            1, JobId.Paladin, 100, Vector3.Zero, 0f, hp, 100, mp, 10_000,
            IsMoving: false, IsDead: false, InCombat: inCombat)
        {
            Role = JobRole.Tank,
            HitboxRadiusYalms = 0.5f
        };
        var playerEntity = Entity(1, CombatEntityCategory.Friendly, Vector3.Zero, hp).Snapshot;
        var allEntities = enemies is { Length: > 0 }
            ? new[] { playerEntity }.Concat(enemies).ToArray()
            : [playerEntity];

        return default(CombatFrame) with
        {
            Header = new(1_000, 1, 1),
            Encounter = default(EncounterSnapshot) with
            {
                InCombat = inCombat,
                CombatElapsedMs = inCombat ? 15_000 : null,
                IsDungeon = isDungeon,
                InBossBattle = inBossBattle,
                IsDutyStarted = true
            },
            Player = player,
            Entities = allEntities,
            ActionStates = BuildActionStates(catalog, _ => ((byte)1, (byte)1, 0L, true)),
            ExecutionWindow = default(ExecutionWindow) with
            {
                GcdDurationMs = 2_500,
                CanSubmitGcd = true,
                OgcdQueueOpen = true,
                CanSubmitOgcd = true
            }
        };
    }

    private static ActionStateSnapshot[] BuildActionStates(
        ActionCatalog catalog,
        Func<ActionCatalogEntry, (byte Charges, byte MaxCharges, long CooldownRemainingMs, bool Usable)> stateSelector)
    {
        var states = new ActionStateSnapshot[catalog.Entries.Count];
        for (var i = 0; i < catalog.Entries.Count; i++)
        {
            var entry = catalog.Entries[i];
            var (charges, maxCharges, cdRemaining, usable) = stateSelector(entry);
            var resolved = entry.CanonicalId switch
            {
                21 => PaladinActions.RoyalAuthorityId,
                29 => PaladinActions.ExpiacionId,
                7383 => PaladinActions.ImperatorId,
                3542 => PaladinActions.HolySheltronId,
                17 => PaladinActions.GuardianId,
                _ => entry.CanonicalId
            };
            states[i] = default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = resolved,
                IsUnlocked = true,
                IsUsable = usable,
                IsOffCooldown = cdRemaining == 0,
                IsResourceSufficient = true,
                CooldownDurationMs = 30_000,
                CooldownRemainingMs = cdRemaining,
                CurrentCharges = charges,
                MaximumCharges = maxCharges,
                NextChargeRemainingMs = cdRemaining,
                CastTimeMs = entry.CanonicalId is 7384 or 16458 or 3541 ? 1_500 : 0,
                AnimationLockMs = 600,
                RangeYalms = 3,
                TargetCompatibility = entry.TargetCompatibility
            };
        }

        return states;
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
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
        public bool IsProactiveAttack => ((ICombatFrame)inner).IsProactiveAttack;
    }

    private static byte StatusStacks(SimulatedCombatWorld world, uint statusId, ulong targetObjectId)
    {
        var buffer = new StatusSnapshot[64];
        Assert.True(world.TryCopyStatuses(buffer, out var count));
        for (var i = 0; i < count; i++)
        {
            if (buffer[i].StatusId == statusId && buffer[i].TargetObjectId == targetObjectId)
                return buffer[i].Stacks ?? 0;
        }
        return 0;
    }

    private static byte Oath(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var gauge));
        return Assert.IsType<PaladinGauge>(gauge.Paladin).Oath;
    }

    private static void Use(SimulatedCombatWorld world, uint actionId, bool self = false)
    {
        var target = ResolvedActionTarget.ForObjectId(self ? world.Player.ObjectId : Enemy);
        Assert.True(world.TryUseAction(actionId, MemActionKind.Action, target).Succeeded, world.LastFailureReason);
        world.Advance(2500);
    }

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f, uint hp = 100)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Paladin, Level = 100, Role = JobRole.Tank, CurrentHp = hp });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        var jobWorld = JobCatalog.For(JobId.Paladin)!.World;
        world.DeclareRange(jobWorld.ActionsForLevel(level));
        world.DeclareDamageModifiers(jobWorld.DamageModifiers.ToArray());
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

    private static SimulatedCombatWorld AutoPullWorld(byte level = 100, float distance = 12f)
    {
        var world = World(level);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, IsDutyStarted = true, IsDungeon = true });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            IdlePullTarget(distance)
        ]);
        world.SetEnemyList([]);
        world.SetStatuses([new(world.Player.ObjectId, PaladinJobFacts.IronWillStatus, world.Player.ObjectId, 30_000, 1)]);
        return world;
    }

    private static SimEntity IdlePullTarget(float distance) => Trash(Enemy, distance);

    private static SimEntity Trash(ulong id, float distance, ulong? victim = null, bool boss = false)
    {
        var enemy = Entity(id, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000);
        return enemy with
        {
            Snapshot = enemy.Snapshot with
            {
                IsBoss = boss,
                IsDummy = false,
                InCombat = victim.HasValue,
                CurrentTargetObjectId = victim
            }
        };
    }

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
                else if (key == "auto-invuln")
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
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline: timeline);

    private static T InRotation<T>(SimulatedCombatWorld world, Func<MockDalamudHost, LoadedRotation, T> run,
        ICombatHotkeyInput? hotkeyInput = null, TimelineSchedule? timeline = null)
    {
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(hotkeyInput ?? new HeadlessHotkeyInput());
            if (timeline is not null)
            {
                for (var i = overrides.Count - 1; i >= 0; i--)
                {
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                }

                overrides.AddSingleton<ICombatTimeline>(new StaticTimeline(timeline));
            }
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallPaladinPackage(manager.AcrRootDirectory, "PaladinAI");
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey("AEAssist.ACR.PaladinAI::ai.pld"));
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

    private static void InstallPaladinPackage(string acrRootDirectory, string folder)
    {
        var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "PaladinAI");
        var entryPath = Path.Combine(sourceRoot, "PaladinAI.dll");
        if (!File.Exists(entryPath))
            throw new FileNotFoundException("Built PaladinAI package not found.", entryPath);

        var destination = Path.Combine(acrRootDirectory, folder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    /// <summary>测试用静态时间轴替身。</summary>
    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    /// <summary>离线环境仅接收测试给出的按键。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        private static readonly HashSet<int> ShirkKeys = [VirtualKeys.VK_T];

        public bool ShirkPressed { get; set; }

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, ShirkPressed ? ShirkKeys : NoKeys,
                Control: ShirkPressed, Shift: false, Alt: ShirkPressed);
    }
}
