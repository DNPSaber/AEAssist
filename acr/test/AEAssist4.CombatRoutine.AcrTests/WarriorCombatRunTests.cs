using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主加载战士包并验证循环、资源和目标选择。</summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class WarriorCombatRunTests
{
    private const ulong Enemy = 10;

    [Theory]
    [InlineData(5, new uint[] { 31, 37, 31 }, null)]
    [InlineData(35, new uint[] { 31, 37, 42 }, 38u)]
    [InlineData(40, new uint[] { 41, 16462 }, 38u)]
    [InlineData(100, new uint[] { 31, 37, 45 }, 7389u)]
    public void LevelSyncChoosesAvailableComboAndBurstActions(byte level, uint[] expected, uint? expectedBurst)
    {
        var attempts = Run(World(level), 9500);
        var weaponSkills = attempts.Where(a => a.ActualId is 31 or 37 or 42 or 45 or 41 or 16462);
        Assert.Equal(expected, weaponSkills.Take(expected.Length).Select(a => a.ActualId));
        var burstActions = attempts.Where(a => a.ActualId is 38 or 7389).Select(a => a.ActualId);
        Assert.Equal(expectedBurst is { } burst ? new[] { burst } : Array.Empty<uint>(), burstActions);
    }

    [Theory]
    [InlineData(35, 49u)]
    [InlineData(50, 49u)]
    [InlineData(54, 3549u)]
    [InlineData(69, 3549u)]
    public void BerserkSpendsExistingGaugeAndRefillsForTheNextStack(byte level, uint spender)
    {
        var world = World(level);
        var player = world.Player.ObjectId;
        world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) });
        StatusSnapshot berserk = new(player, WarriorJobFacts.BerserkStatus, player, 12_000, 3);
        world.SetStatuses(level < 50 ? [berserk] : [berserk, new(player, WarriorJobFacts.TempestStatus, player, 30_000, 1)]);
        if (level >= 50)
            world.PutOnRecast(52, 60_000); // 两层共 120 秒，保留一层可用。

        var attempts = Run(world, 4_000);
        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd);
        Assert.Equal(new[] { spender, level >= 50 ? spender : 31u }, gcds.Select(a => a.ActualId));
        if (level >= 50)
            Assert.Single(attempts, a => a.ActualId == 52);
    }

    [Fact]
    public void BurstUsesThreeFreeSpendersAndBothFollowUps()
    {
        var world = World();
        var attempts = Run(world, 28_000);
        var burst = Assert.Single(attempts, a => a.ActualId == 7389);
        var afterBurst = attempts.Where(a => a.SubmittedAtMs > burst.SubmittedAtMs).ToArray();

        Assert.Equal(3, afterBurst.Count(a => a.ActualId == 3549 && a.SubmittedAtMs < burst.SubmittedAtMs + 15_000));
        Assert.Single(afterBurst, a => a.ActualId == 36924 && a.TargetObjectId == world.Player.ObjectId);
        var rend = Assert.Single(afterBurst, a => a.ActualId == 25753 && a.TargetObjectId == Enemy);
        var ruination = Assert.Single(afterBurst, a => a.ActualId == 36925 && a.TargetObjectId == Enemy);
        Assert.True(rend.SubmittedAtMs < ruination.SubmittedAtMs);
        var firstInfuriate = Assert.Single(attempts, a => a.ActualId == 52 && a.SubmittedAtMs < burst.SubmittedAtMs);
        var tempest = Assert.Single(attempts, a => a.ActualId == 45);
        var firstChaos = Assert.Single(afterBurst, a => a.ActualId == 16465);
        Assert.True(firstInfuriate.SubmittedAtMs < tempest.SubmittedAtMs && tempest.SubmittedAtMs < firstChaos.SubmittedAtMs);
    }

    [Theory]
    [InlineData(70, 42u)]
    [InlineData(80, 3549u)]
    public void BeastSpenderWaitsUntilTheNextComboWouldOverflow(byte beast, uint thirdGcd)
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(beast) });
        world.SetStatuses([new(world.Player.ObjectId, 2677, world.Player.ObjectId, 40_000, 1)]);
        world.PutOnRecast(52, 0);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);

        var gcds = Run(world, 6500).Where(a => a.ActionKind == ActionKind.Gcd);
        Assert.Equal(new[] { 31u, 37u, thirdGcd }, gcds.Select(a => a.ActualId));
    }

    [Fact]
    public void ReleasesGaugeBeforeInnerReleaseWhenInfuriateWouldCap()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(90) });
        world.SetStatuses([new(world.Player.ObjectId, 2677, world.Player.ObjectId, 40_000, 1)]);

        var relevant = Run(world, 8000).Where(a => a.ActualId is 3549 or 7389 or 52).ToArray();
        Assert.Equal(new[] { 3549u, 7389u, 52u }, relevant.Take(3).Select(a => a.ActualId));
    }

    [Theory]
    [InlineData(141u, 1ul, 3)]
    [InlineData(3849u, Enemy, 3)]
    [InlineData(3849u, Enemy + 1, 1)]
    [InlineData(0u, 1ul, 1)]
    public void OnslaughtSpendsAllChargesOnlyDuringAnApplicablePartyBuff(uint buff, ulong buffTarget, int expected)
    {
        var world = World();
        StatusSnapshot tempest = new(world.Player.ObjectId, 2677, world.Player.ObjectId, 40_000, 1);
        world.SetStatuses(buff == 0 ? [tempest] : [tempest, new(buffTarget, buff, 23, 15_000, 1)]);
        world.PutOnRecast(52, 0);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);

        var attempts = Run(world, 10_000);
        Assert.Equal(expected, attempts.Count(a => a.ActualId == 7386));
    }

    [Theory]
    [InlineData(87, 1)]
    [InlineData(88, 2)]
    [InlineData(100, 2)]
    public void ReserveDashKeepsOneOnslaughtDuringBurstAtEachChargeCap(byte level, int expected)
    {
        var world = World(level);
        var player = world.Player.ObjectId;
        world.SetStatuses([new(player, WarriorJobFacts.TempestStatus, player, 40_000, 1), new(player, 141, 23, 15_000, 1)]);
        world.PutOnRecast(52, 0);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);

        var attempts = Run(world, 10_000, ("reserve-dash", true));

        Assert.Equal(expected, attempts.Count(a => a.ActualId == WarriorActions.Onslaught.CanonicalId));
    }

    [Fact]
    public void ReserveDashPreventsCapGuardRuleFromSpendingSingleChargeAtLevel87()
    {
        var world = World(87);
        var player = world.Player.ObjectId;
        world.SetStatuses([new(player, WarriorJobFacts.TempestStatus, player, 40_000, 1), new(player, 141, 23, 15_000, 1)]);
        world.PutOnRecast(WarriorActions.Onslaught.CanonicalId, 30_000);

        var attempts = Run(world, 5_000, ("reserve-dash", true));

        Assert.DoesNotContain(attempts, a => a.ActualId == WarriorActions.Onslaught.CanonicalId);
    }

    [Fact]
    public void SoloHighEndDummyUsesInfuriateAndOnslaughtProactivelyDuringTwoMinuteWindow()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var dummy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true,
                IsDummy = true
            };
            var soloParty = new PartyMemberSnapshot[]
            {
                new(1, 1, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false)
            };
            var statuses = new StatusSnapshot[]
            {
                new(1, WarriorJobFacts.TempestStatus, 1, 40_000, 1),
                new(1, WarriorJobFacts.ReleaseStatus, 1, 12_000, 3)
            };

            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [dummy]) with
            {
                CurrentTarget = new(Enemy),
                Party = soloParty,
                Statuses = statuses,
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 10_000,
                    IsHighEndDuty = true,
                    IsDutyStarted = true,
                    DutyState = DutyState.InProgress
                },
                JobGauge = new(JobGaugeKind.Warrior, 1, null) { Warrior = new(0) }
            };

            // 战嚎与猛攻各仅有 1 层且远未到溢出临界时，高难模式或 7.0 木桩讨伐战（1191）单人木桩在双数分钟窗口仍主动交出。
            var highEndModeFrame = baseFrame with
            {
                Encounter = baseFrame.Encounter with { DutyMode = CombatDutyMode.HighEnd }
            };
            var stoneSkySeaFrame = baseFrame with
            {
                Header = baseFrame.Header with { TerritoryId = 1191 },
                Encounter = baseFrame.Encounter with { DutyMode = CombatDutyMode.Auto }
            };

            foreach (var soloHighEndFrame in new[] { highEndModeFrame, stoneSkySeaFrame })
            {
                var infuriateFrame = soloHighEndFrame with
                {
                    ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == 52
                        ? ((byte)1, (byte)2, 50_000L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
                };
                var infuriateResult = rotation.Resolve(infuriateFrame, ogcdKey, 1);
                Assert.Equal(ResolverOutcome.Execute, infuriateResult.Outcome);
                Assert.Equal("infuriate", infuriateResult.Intent.ActionKey.Value);

                var onslaughtFrame = soloHighEndFrame with
                {
                    ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == 7386
                        ? ((byte)1, (byte)3, 25_000L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
                };
                var onslaughtResult = rotation.Resolve(onslaughtFrame, ogcdKey, 1);
                Assert.Equal(ResolverOutcome.Execute, onslaughtResult.Outcome);
                Assert.Equal("onslaught", onslaughtResult.Intent.ActionKey.Value);
            }
            return true;
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EvenMinuteOnslaughtHoldEndsWhenTheBuffArrivesOrTheEstimatePasses(bool receivesBuff)
    {
        var world = World();
        const int arrival = 1600;
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([new(player, 2677, player, 40_000, 1)]);
        world.PutOnRecast(52, 0);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);
        var attempts = RunWithFrames(world, 8000, (scenario, elapsed) =>
        {
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 7_000 + elapsed });
            if (receivesBuff && elapsed == arrival)
                scenario.SetStatuses([new(player, 2677, player, 40_000, 1), new(player, 141, 23, 15_000, 1)]);
        });

        var charges = attempts.Where(a => a.ActualId == 7386).ToArray();
        Assert.Equal(receivesBuff ? 3 : 1, charges.Length);
        Assert.True(charges[0].SubmittedAtMs >= (receivesBuff ? arrival : 2000));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CarriesNascentChaosIntoAnExpectedBuffWhenThereIsGaugeRoom(bool hasPartyBuffer)
    {
        var world = World();
        const int arrival = 5600;
        var player = world.Player.ObjectId;
        var tempest = new StatusSnapshot(player, 2677, player, 40_000, 1);
        var chaos = new StatusSnapshot(player, 1897, player, 20_000, 1);
        world.SetStatuses([tempest, chaos]);
        world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) });
        world.PutOnRecast(52, 0);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);
        if (hasPartyBuffer)
            world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);

        var attempts = RunWithFrames(world, 9000, (scenario, elapsed) =>
        {
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 2_000 + elapsed });
            if (hasPartyBuffer && elapsed == arrival)
                scenario.SetStatuses([tempest, chaos with { RemainingMs = 20_000 - arrival }, new(player, 141, 23, 15_000, 1)]);
        });

        var spender = Assert.Single(attempts, a => a.ActualId == 16465);
        Assert.Equal(hasPartyBuffer ? 31u : 16465u, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
        Assert.Equal(hasPartyBuffer, spender.SubmittedAtMs >= arrival);
    }

    [Fact]
    public void ReactiveTwoMinuteInnerReleaseDumpsAllOnslaughtAndInfuriateAfterNineSeconds()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([new(player, WarriorJobFacts.TempestStatus, player, 40_000, 1)]);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 127_000 });

        var attempts = RunWithFrames(world, 15_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 127_000 + elapsed }));

        var onslaughts = attempts.Where(a => a.ActualId == 7386).ToArray();
        Assert.Equal(3, onslaughts.Length);
        Assert.All(onslaughts, a => Assert.True(a.SubmittedAtMs >= 2_000));
        Assert.Equal(2, attempts.Count(a => a.ActualId == 52));
        Assert.Equal(2, attempts.Count(a => a.ActualId == 16465));
    }

    [Fact]
    public void TimelineBurstWindowCarriesNascentChaosAndDumpsChargesInsideShiftedWindow()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([
            new(player, WarriorJobFacts.TempestStatus, player, 40_000, 1),
            new(player, WarriorJobFacts.NascentChaosStatus, player, 25_000, 1)
        ]);
        world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) });
        world.PutOnRecast(52, 0);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 135_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 200_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(140_000, 160_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 12_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 135_000 + elapsed }));

        var chaos = Assert.Single(attempts, a => a.ActualId == 16465);
        var chaosUse = Assert.Single(world.UseLog, entry => entry.ActionId == 16465);
        Assert.True(chaosUse.AtMs >= 5_000,
            $"Expected Inner Chaos to execute inside shifted burst window (>= 5000ms), executed at {chaosUse.AtMs}ms (submitted at {chaos.SubmittedAtMs}ms).");
        var onslaughts = attempts.Where(a => a.ActualId == 7386).ToArray();
        Assert.Equal(3, onslaughts.Length);
        Assert.All(onslaughts, a => Assert.True(a.SubmittedAtMs >= 5_000));
    }

    [Fact]
    public void TimelineFightEndSkipsLateStormsEyeAndDumpsPooledResources()
    {
        var world = World();
        var player = world.Player.ObjectId;
        Use(world, 31);
        Use(world, 37);
        world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(0) });
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([new(player, WarriorJobFacts.TempestStatus, player, 8_500, 1)]);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 200_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 206_500,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(240_000, 260_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 6_500, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 200_000 + elapsed }));

        Assert.Contains(attempts, a => a.ActualId == 42);
        Assert.DoesNotContain(attempts, a => a.ActualId == 45);
        Assert.Equal(3, attempts.Count(a => a.ActualId == 7386));
        Assert.Contains(attempts, a => a.ActualId == 52);
        Assert.Contains(attempts, a => a.ActualId == 16465);
    }

    [Fact]
    public void TimelineDowntimeDumpsExpiringProcsWhileHoldingBeastGauge()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([
            new(player, WarriorJobFacts.TempestStatus, player, 30_000, 1),
            new(player, WarriorJobFacts.RuinationReadyStatus, player, 10_000, 1)
        ]);
        world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) });
        world.PutOnRecast(52, 0);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 80_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 200_000,
            segments: [new(84_000, 96_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(120_000, 140_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 4_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 80_000 + elapsed }));

        Assert.Equal(36925u, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
        Assert.DoesNotContain(attempts, a => a.ActualId == 3549);
    }

    [Fact]
    public void OnslaughtCapGuardFiresBeforeReachingThreeChargesOutsideBurst()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([new(player, WarriorJobFacts.TempestStatus, player, 30_000, 1)]);
        world.PutOnRecast(52, 0);
        world.PutOnRecast(WarriorActions.InnerReleaseId, 0);
        world.PutOnRecast(7387, 0);
        world.PutOnRecast(7386, 86_000);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 50_000 });

        var attempts = RunWithFrames(world, 3_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 50_000 + elapsed }));

        Assert.Single(attempts, a => a.ActualId == 7386);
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
            Assert.Equal(46u, pull.ActualId);
            Assert.InRange(pull.SubmittedAtMs, 3500, 3999);
        }
        else
            Assert.DoesNotContain(attempts, a => a.SubmittedAtMs < 4000);
    }

    [Theory]
    [InlineData(100, 12f, 46u)]
    [InlineData(100, 4f, 41u)]
    [InlineData(12, 4f, 41u)]
    [InlineData(5, 2f, 31u)]
    public void AutoPullUsesAnAvailableWeaponSkillAtTheSelectedTrashMob(byte level, float distance, uint expected)
    {
        var world = AutoPullWorld(level, distance);

        Assert.Empty(Run(world, 1000));
        var attempt = Assert.Single(Run(world, 1000, ("auto-pull", true)));

        Assert.Equal(expected, attempt.ActualId);
        Assert.Equal(expected == 41 ? world.Player.ObjectId : Enemy, attempt.TargetObjectId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DungeonAutoPullDependsOnlyOnTheJobToggle(bool proactiveAttack, bool autoPull)
    {
        var attempts = RunWithFrames(AutoPullWorld(), 1000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsProactiveAttackEnabled = proactiveAttack;
        }, ("auto-pull", autoPull));
        if (autoPull)
            Assert.Equal(46u, Assert.Single(attempts).ActualId);
        else
            Assert.Empty(attempts);
    }

    [Fact]
    public void AutoPullLeavesTheBossOutOfTheOpeningAoe()
    {
        var world = AutoPullWorld(distance: 2f);
        var boss = Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(4, 0, 0), 100_000);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            IdlePullTarget(2f),
            boss with { Snapshot = boss.Snapshot with { IsBoss = true, InCombat = false } }
        ]);

        var attempt = Assert.Single(Run(world, 1000, ("auto-pull", true)));
        Assert.Equal(46u, attempt.ActualId);
        Assert.Equal(Enemy, attempt.TargetObjectId);
    }

    [Fact]
    public void AutoPullUsesTomahawkWhenAoeIsDisabled()
    {
        var attempts = RunWithFrames(AutoPullWorld(distance: 4f), 1000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        }, ("auto-pull", true));

        var attempt = Assert.Single(attempts);
        Assert.Equal(46u, attempt.ActualId);
        Assert.Equal(Enemy, attempt.TargetObjectId);
    }

    [Fact]
    public void AutoPullUsesTheHostSelectorAndHandsOffToTheCombatRotation()
    {
        var world = AutoPullWorld();
        world.SetCurrentTarget(null);

        var attempts = RunWithFrames(world, 4000, (scenario, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<Configuration>().TargetSelector.Enabled = true;
            if (elapsed != 800)
                return;

            var enemy = IdlePullTarget(2f);
            scenario.SetEntities([
                Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
                enemy with { Snapshot = enemy.Snapshot with { InCombat = true } }
            ]);
            scenario.SetEnemyList([Enemy]);
            scenario.SetEncounter(scenario.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        }, ("auto-pull", true));

        var gcds = attempts.Where(attempt => attempt.ActionKind == ActionKind.Gcd).ToArray();
        Assert.Equal(new[] { 46u, 31u }, gcds.Select(attempt => attempt.ActualId));
        Assert.All(gcds, attempt => Assert.Equal(Enemy, attempt.TargetObjectId));
    }

    [Theory]
    [InlineData("before-duty")]
    [InlineData("outside-duty")]
    [InlineData("outside-dungeon")]
    [InlineData("countdown")]
    [InlineData("boss")]
    [InlineData("dummy")]
    [InlineData("ignore-marker")]
    [InlineData("no-target")]
    [InlineData("line-of-sight")]
    [InlineData("out-of-range")]
    public void AutoPullWaitsForAnEligibleDutyTarget(string condition)
    {
        var world = AutoPullWorld(distance: condition switch { "out-of-range" => 26f, "no-target" => 12f, _ => 4f });
        switch (condition)
        {
            case "before-duty":
                world.SetEncounter(world.Encounter with { IsDutyStarted = false });
                break;
            case "outside-duty":
                world.SetEncounter(world.Encounter with { IsDungeon = null, ContentId = null });
                break;
            case "outside-dungeon":
                world.SetEncounter(world.Encounter with { IsDungeon = false });
                break;
            case "countdown":
                world.SetEncounter(world.Encounter with { CountdownRemainingMs = 5000 });
                break;
            case "no-target":
                world.SetCurrentTarget(null);
                break;
            case "line-of-sight":
                world.DeclareLineOfSightBlocked(Enemy, true);
                break;
            case "boss" or "dummy" or "ignore-marker":
                var enemy = IdlePullTarget(4f);
                world.SetEntities([
                    Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
                    enemy with { Snapshot = enemy.Snapshot with
                    {
                        IsBoss = condition == "boss", IsDummy = condition == "dummy", HasIgnoreMarker = condition == "ignore-marker"
                    } }
                ]);
                break;
        }

        Assert.Empty(Run(world, 1000, ("auto-pull", true)));
    }

    [Fact]
    public void AutoPullCoversUnselectedTrashAndRestoresOnlyLostEnmity()
    {
        const ulong healer = 20;
        const ulong second = Enemy + 1;
        const ulong distant = Enemy + 2;
        var world = AutoPullWorld();
        world.SetCurrentTarget(null);
        world.SetParty([new(2, healer, JobId.WhiteMage, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Trash(Enemy, 2f, victim: healer),
            Trash(second, 4f, victim: healer),
            Trash(distant, 22f, victim: healer)
        ]);
        world.SetEnemyListEntries([Enmity(Enemy, 10), Enmity(second, 40)]);

        var attempts = RunWithFrames(world, 6200, (scenario, elapsed) =>
        {
            if (elapsed == 600)
            {
                // 模拟世界结算 AoE 命中。逐只仇恨名次作为客户端输入送回下一帧。
                Assert.Equal(new[] { Enemy, second }, scenario.DamageLog.Where(hit => hit.SourceId == 41)
                    .Select(hit => hit.TargetObjectId).Order());
                scenario.SetEnemyListEntries([Enmity(Enemy, 100), Enmity(second, 100)]);
            }
            if (elapsed == 1800)
                scenario.SetEnemyListEntries([Enmity(Enemy, 100), Enmity(second, 100), Enmity(distant, 100)]);
            if (elapsed == 4100)
                scenario.SetEnemyListEntries([Enmity(Enemy, 100), Enmity(second, 45), Enmity(distant, 100)]);
        }, ("auto-pull", true));

        Assert.Equal(41u, attempts.First(attempt => attempt.ActionKind == ActionKind.Gcd).ActualId);
        var provoke = Assert.Single(attempts, attempt => attempt.ActualId == 7533);
        Assert.Equal(distant, provoke.TargetObjectId);
        Assert.InRange(provoke.SubmittedAtMs, 600, 1700);
        Assert.Contains(attempts, attempt => attempt.ActualId is 41 or 16462 && attempt.SubmittedAtMs >= 4100);
    }

    [Fact]
    public void AutoPullThrowsAtTheLooseMobInsteadOfTheSelectedTopEnmityMob()
    {
        const ulong healer = 20;
        const ulong loose = Enemy + 1;
        var world = AutoPullWorld();
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetParty([new(2, healer, JobId.WhiteMage, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Trash(Enemy, 2f, victim: healer),
            Trash(loose, 12f, victim: healer),
            Trash(loose + 1, 8f, victim: healer, boss: true)
        ]);
        world.SetEnemyListEntries([Enmity(Enemy, 100), Enmity(loose + 1, 0)]);
        var attempts = RunWithFrames(world, 4100, (scenario, elapsed) =>
        {
            if (elapsed == 500)
                scenario.SetEnemyListEntries([Enmity(Enemy, 100), Enmity(loose, 100), Enmity(loose + 1, 0)]);
        }, ("auto-pull", true));

        var gcds = attempts.Where(attempt => attempt.ActionKind == ActionKind.Gcd).ToArray();
        Assert.Equal(46u, gcds[0].ActualId);
        Assert.Equal(loose, gcds[0].TargetObjectId);
        Assert.Equal(31u, gcds[1].ActualId);
        Assert.Equal(Enemy, gcds[1].TargetObjectId);
        Assert.DoesNotContain(attempts, attempt => attempt.ActualId == 7533 || attempt.TargetObjectId == loose + 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AutoPullTagsAnUnselectedNearbyPackAndLeavesDefianceToTheHost(bool autoTankStance)
    {
        var world = AutoPullWorld(distance: 4f);
        world.SetCurrentTarget(null);
        world.SetStatuses([]);

        var attempts = RunWithFrames(world, 1000, (_, _) =>
            App.Resolve<Configuration>().CombatRoutine.AutoTankStance = autoTankStance,
            ("auto-pull", true));

        Assert.Equal(41u, attempts.First(attempt => attempt.ActionKind == ActionKind.Gcd).ActualId);
        if (autoTankStance)
        {
            Assert.Equal(48u, attempts[0].ActualId);
            Assert.Equal("host.action", Assert.Single(attempts, attempt => attempt.ActualId == 48).Source);
        }
        else
            Assert.DoesNotContain(attempts, attempt => attempt.ActualId == 48);
    }

    [Fact]
    public void AutoPullCanProvokeBeyondTomahawkRangeWithAnIdleGcd()
    {
        var world = AutoPullWorld();
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetCurrentTarget(null);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Trash(Enemy, 22f, victim: 20)
        ]);
        world.SetEnemyListEntries([Enmity(Enemy, 50)]);

        var attempt = Assert.Single(Run(world, 1000, ("auto-pull", true)));

        Assert.Equal(7533u, attempt.ActualId);
        Assert.Equal(Enemy, attempt.TargetObjectId);
    }

    private static EnemyListEntry Enmity(ulong id, int enmity) => new(id, enmity) { HasTopEnmity = enmity == 100 };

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
        world.SetStatuses([new(world.Player.ObjectId, 2677, world.Player.ObjectId, 40_000, 1)]);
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
            var release = Assert.Single(attempts, a => a.ActualId == 7389);
            Assert.Equal(itemId, potion.ActualId);
            Assert.True(potion.SubmittedAtMs > release.SubmittedAtMs);
        }
        else
            Assert.DoesNotContain(attempts, a => a.ActionKind == ActionKind.Potion);
    }

    [Fact]
    public void PotionEndToEndUsesStrengthPotionInTwoMinuteBurstLandsMedicatedAndEnforcesGuards()
    {
        var pack = JobCatalog.For(JobId.Warrior)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World();
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 120_000 });
        world.SetStatuses([new(world.Player.ObjectId, WarriorJobFacts.TempestStatus, world.Player.ObjectId, 40_000, 1)]);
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
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.ReleaseStatus, 1, 15_000, 3) },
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
                    new StatusSnapshot(1, WarriorJobFacts.ReleaseStatus, 1, 15_000, 3),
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
    public void OnslaughtAndNonExpiringRendRespectWorldHintsDashSafety()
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
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.RendReadyStatus, 1, 20_000, 1),
                    new StatusSnapshot(Enemy, 141, 2, 15_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Onslaught.CanonicalId
                        ? ((byte)3, (byte)3, 0L, true)
                        : entry.CanonicalId is 31 or 25753
                            ? ((byte)1, (byte)1, 0L, true)
                            : ((byte)1, (byte)1, 0L, false))
            };

            Assert.Equal(ResolverOutcome.NoDecision,
                rotation.Resolve(baseFrame with { WorldHints = new WorldHints { IsDashSafe = false } }, ogcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.NoDecision,
                rotation.Resolve(baseFrame with { WorldHints = new WorldHints { ImminentSpecialMode = WorldSpecialMode.NoMovement } }, ogcdKey, 2).Outcome);
            Assert.Equal("onslaught", rotation.Resolve(baseFrame, ogcdKey, 3).Intent.ActionKey.Value);

            var rendBlocked = rotation.Resolve(baseFrame with { WorldHints = new WorldHints { IsDashSafe = false } }, gcdKey, 4);
            Assert.Equal("heavy-swing", rendBlocked.Intent.ActionKey.Value);
            var rendAllowed = rotation.Resolve(baseFrame, gcdKey, 5);
            Assert.Equal("primal-rend", rendAllowed.Intent.ActionKey.Value);

            // 临期蛮荒崩裂（<= 1 GCD）与停手前倾泻同样必须严格遵守 IsDashSafe == false / NoMovement 硬门控。
            var expiringRendFrame = baseFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.RendReadyStatus, 1, 1_000, 1),
                    new StatusSnapshot(Enemy, 141, 2, 15_000, 1)
                }
            };
            var expiringBlockedDash = rotation.Resolve(
                expiringRendFrame with { WorldHints = new WorldHints { IsAvailable = true, IsDashSafe = false, NextDowntimeInMs = 2_000 } },
                gcdKey,
                6);
            Assert.Equal("heavy-swing", expiringBlockedDash.Intent.ActionKey.Value);

            var expiringBlockedNoMove = rotation.Resolve(
                expiringRendFrame with { WorldHints = new WorldHints { IsAvailable = true, ImminentSpecialMode = WorldSpecialMode.NoMovement, NextDowntimeInMs = 2_000 } },
                gcdKey,
                7);
            Assert.Equal("heavy-swing", expiringBlockedNoMove.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void UpheavalPrioritizedOverOnslaughtCapAndInnerReleaseHoldsForDowntime()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;

            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false
            };

            // 即将停手（<= 2 GCD）时暂缓原初的解放，且群山隆起（420p/30s）优先于满层猛攻（150p）。
            var ogcdFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, inBossBattle: true, enemies: [boss]) with
            {
                CurrentTarget = new(Enemy),
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1) },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Burst.CanonicalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(ogcdFrame, ogcdKey, 1).Outcome);

            var upheavalVsOnslaught = ogcdFrame with
            {
                WorldHints = default,
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, 141, 2, 15_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Upheaval.CanonicalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : entry.CanonicalId == WarriorActions.Onslaught.CanonicalId
                            ? ((byte)3, (byte)3, 0L, true)
                            : ((byte)1, (byte)1, 30_000L, false))
            };
            var ogcdChoice = rotation.Resolve(upheavalVsOnslaught, ogcdKey, 2);
            Assert.Equal(ResolverOutcome.Execute, ogcdChoice.Outcome);
            Assert.Equal("upheaval", ogcdChoice.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void FrameworkBurstCanResumeInnerReleaseWithoutRestartingTheRotation()
    {
        const int enableAtMs = 10_000;
        var attempts = RunWithFrames(World(), 20_000, (_, elapsed) =>
        {
            if (elapsed is 100 or enableAtMs)
                App.Resolve<ICombatRoutineService>().IsBurstEnabled = elapsed == enableAtMs;
        });

        var release = Assert.Single(attempts, a => a.ActualId == 7389);
        Assert.True(release.SubmittedAtMs >= enableAtMs);
        Assert.Contains(attempts, a => a.ActualId == 45 && a.SubmittedAtMs < enableAtMs);
    }

    [Fact]
    public void AreaBurstCountsNearbyHitsAndUsesSelfForPointBlankActions()
    {
        var world = World(enemies: 4);
        var self = world.Player.ObjectId;
        var attempts = Run(world, 24_000);
        Assert.Contains(attempts, a => a.ActualId == 41 && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == 16462 && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == 3550 && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == 16463 && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == 25752 && a.TargetObjectId == self);
        Assert.DoesNotContain(attempts, a => a.ActualId is 7387 or 3549 or 16465);
    }

    [Theory]
    [InlineData(true, true, 8f, WarriorJobFacts.ReleaseStatus, 3550u)]
    [InlineData(true, false, 8f, WarriorJobFacts.ReleaseStatus, 3550u)]
    [InlineData(true, false, 8f, WarriorJobFacts.NascentChaosStatus, 16463u)]
    [InlineData(true, false, 8f, 0u, 41u)]
    [InlineData(true, false, 10f, WarriorJobFacts.ReleaseStatus, 3549u)]
    [InlineData(false, true, 8f, WarriorJobFacts.ReleaseStatus, 3549u)]
    public void BossAndTwoAddsInRangeUseAreaWeaponskills(
        bool bossBattle, bool addsListed, float tailCenter, uint status, uint expected)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InBossBattle = bossBattle });
        var player = world.Player.ObjectId;
        var tail = Trash(Enemy + 2, tailCenter);
        world.SetEntities([
            Entity(player, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Trash(Enemy, 2.5f, boss: true),
            Trash(Enemy + 1, 3f),
            tail with { Snapshot = tail.Snapshot with { HitboxRadiusYalms = 3f } }
        ]);
        world.SetEnemyList(addsListed ? [Enemy, Enemy + 1, Enemy + 2] : [Enemy]);
        if (status == WarriorJobFacts.NascentChaosStatus)
            world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) });
        StatusSnapshot tempest = new(player, WarriorJobFacts.TempestStatus, player, 40_000, 1);
        world.SetStatuses(status == 0 ? [tempest] : [tempest, new(player, status, player, 1500, 1)]);
        world.PutOnRecast(52, 0);

        var gcd = Assert.Single(Run(world, 2000), a => a.ActionKind == ActionKind.Gcd);

        Assert.Equal(expected, gcd.ActualId);
        Assert.Equal(expected == 3549 ? Enemy : player, gcd.TargetObjectId);
        Assert.Equal(ActionAttemptState.Confirmed, gcd.State);
    }

    [Theory]
    [InlineData(WarriorJobFacts.NascentChaosStatus, (byte)50)]
    [InlineData(WarriorJobFacts.ReleaseStatus, (byte)0)]
    public void SingleTargetPastMeleeRangeDoesNotFallBackToAreaChaosSpenders(uint status, byte beast)
    {
        // 目标刚出近战距离（4 码）仍在自身圆 AoE 半径内时，单体目标不应被当成怪群改交地毁人亡/混沌旋风。
        var world = World(distance: 4f);
        var player = world.Player.ObjectId;
        if (beast > 0)
            world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(beast) });
        StatusSnapshot tempest = new(player, WarriorJobFacts.TempestStatus, player, 40_000, 1);
        world.SetStatuses([tempest, new(player, status, player, 1_500, 1)]);
        world.PutOnRecast(52, 0);

        var gcds = Run(world, 2000).Where(a => a.ActionKind == ActionKind.Gcd).ToArray();

        Assert.NotEmpty(gcds);
        Assert.DoesNotContain(gcds, a => a.ActualId is 41 or 16462 or 51 or 3550 or 16463);
        Assert.All(gcds, a => Assert.Equal(WarriorActions.Tomahawk.CanonicalId, a.ActualId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoTargetsInAreaRangeStillUseAreaSpendersPastMelee(bool nascentChaos)
    {
        var world = World(enemies: 2, distance: 4f);
        var player = world.Player.ObjectId;
        if (nascentChaos)
            world.SetGauge(new(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) });
        StatusSnapshot tempest = new(player, WarriorJobFacts.TempestStatus, player, 40_000, 1);
        List<StatusSnapshot> statuses = [tempest, new(player, WarriorJobFacts.ReleaseStatus, player, 1_500, 3)];
        if (nascentChaos)
            statuses.Add(new(player, WarriorJobFacts.NascentChaosStatus, player, 1_500, 1));
        world.SetStatuses([.. statuses]);
        world.PutOnRecast(52, 0);

        var gcd = Assert.Single(Run(world, 2000), a => a.ActionKind == ActionKind.Gcd);

        Assert.Contains(gcd.ActualId, new[] { 3550u, 16463u });
        Assert.Equal(player, gcd.TargetObjectId);
    }

    [Theory]
    [InlineData(3f, true, false, new uint[] { 41, 16462 })]
    [InlineData(8f, true, false, new uint[] { 31, 37 })]
    [InlineData(3f, false, false, new uint[] { 41, 16462 })]
    [InlineData(3f, true, true, new uint[] { 31, 37 })]
    public void TwoNearbyTrashTargetsUseTheAreaCombo(float secondDistance, bool secondListed, bool bossSelected,
        uint[] expected)
    {
        var world = World();
        var primary = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            primary with { Snapshot = primary.Snapshot with { IsDummy = false, IsBoss = bossSelected } },
            Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(secondDistance, 0, 0), 100_000)
        ]);
        world.SetEnemyList(secondListed ? [Enemy, Enemy + 1] : [Enemy]);

        var gcds = Run(world, 4000).Where(a => a.ActionKind == ActionKind.Gcd).ToArray();

        Assert.Equal(expected, gcds.Select(a => a.ActualId));
        var expectedTarget = expected[0] == 41 ? world.Player.ObjectId : Enemy;
        Assert.All(gcds, a => Assert.Equal(expectedTarget, a.TargetObjectId));
    }

    [Fact]
    public void DisablingFrameworkAoeKeepsWarriorOnSingleTargetInAPack()
    {
        var attempts = RunWithFrames(World(enemies: 4), 24_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.DoesNotContain(attempts, a => a.ActualId is 41 or 16462 or 51 or 3550 or 16463 or 25752);
        Assert.Contains(attempts, a => a.ActualId == 36924);
        Assert.Contains(attempts, a => a.ActualId == 25753 && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 45 && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 3549 && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == 7387 && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void DisablingFrameworkAoeStillExecutesPrimalWrathOnSingleTarget()
    {
        var attempts = RunWithFrames(World(enemies: 1), 24_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.DoesNotContain(attempts, a => a.ActualId is 41 or 16462 or 51 or 3550 or 16463 or 25752);
        Assert.Contains(attempts, a => a.ActualId == 36924);
    }

    [Fact]
    public void AoeDisabledStillUsesRendAndInnerReleaseAtFiveYalms()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(4f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true
            };

            var rend = WarriorActions.Rend;
            var rendFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AoeDisabled = true,
                CurrentTarget = new(Enemy),
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.RendReadyStatus, 1, 15_000, 1) },
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == rend.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false))
            };
            var rendResult = rotation.Resolve(rendFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, rendResult.Outcome);
            Assert.Equal(rend.Key, rendResult.Intent.ActionKey);

            var burst = WarriorActions.Burst;
            var burstFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AoeDisabled = true,
                CurrentTarget = new(Enemy),
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1) },
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == burst.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false))
            };
            var burstResult = rotation.Resolve(burstFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, burstResult.Outcome);
            Assert.Equal(burst.Key, burstResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void OutsideMeleeUsesTomahawkAndHoldsOnslaughtAndPrimalRend()
    {
        var world = World(distance: 12);
        var player = world.Player.ObjectId;
        world.SetStatuses([
            new(player, WarriorJobFacts.TempestStatus, player, 20_000, 1),
            new(player, WarriorJobFacts.RendReadyStatus, player, 2_000, 1)
        ]);

        var attempts = Run(world, 5000);
        Assert.Contains(attempts, a => a.ActualId == 46 && a.TargetObjectId == Enemy);
        Assert.DoesNotContain(attempts, a => a.ActualId is 31 or 7386 or 25753);
    }

    [Theory]
    [InlineData(13f, true, false, new uint[] { 46, 46 })]
    [InlineData(2.5f, true, true, new uint[] { 31, 31 })]
    [InlineData(2.5f, true, false, new uint[] { 46, 46 })]
    [InlineData(2.5f, false, false, new uint[0])]
    public void AnUnflaggedCurrentTargetRequiresNativeApprovalForEachAttack(
        float distance, bool acceptsTomahawk, bool acceptsHeavySwing, uint[] expected)
    {
        var world = World();
        var core = Entity(Enemy, CombatEntityCategory.Friendly, new Vector3(distance, 0, 0), 1_536_528);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            core with { Snapshot = core.Snapshot with { DataId = 19948, IsDummy = false } },
        ]);
        world.DeclareActionUsableOnTarget(Enemy, WarriorActions.Tomahawk.CanonicalId, acceptsTomahawk);
        world.DeclareActionUsableOnTarget(Enemy, WarriorActions.HeavySwing.CanonicalId, acceptsHeavySwing);
        world.DeclareActionUsableOnTarget(Enemy, WarriorActions.Maim.CanonicalId, false);

        var gcds = Run(world, 4000).Where(a => a.ActionKind == ActionKind.Gcd).ToArray();

        Assert.Equal(expected, gcds.Select(a => a.ActualId));
        Assert.All(gcds, a =>
        {
            Assert.Equal(Enemy, a.TargetObjectId);
            Assert.Equal(ActionAttemptState.Confirmed, a.State);
        });
    }

    [Theory]
    [InlineData(false, false, false, new uint[] { 46, 46 })]
    [InlineData(true, false, false, new uint[] { 31, 31 })]
    [InlineData(true, true, false, new uint[] { 31, 37 })]
    [InlineData(true, true, true, new uint[0])]
    public void OutsideNominalMeleeUsesTheReachabilityOfTheActualActions(
        bool heavySwingReachable, bool maimReachable, bool blocked, uint[] expected)
    {
        var world = World(distance: 4.5f);
        foreach (var action in JobCatalog.For(JobId.Warrior)!.World.ActionsForLevel(100))
            if (action.ActionId == 31 && heavySwingReachable || action.ActionId == 37 && maimReachable)
                world.Declare(action with { RangeYalms = 5 });
        world.DeclareLineOfSightBlocked(Enemy, blocked);

        var attempts = Run(world, 4500);

        Assert.Equal(expected, attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).Take(2));
    }

    [Fact]
    public void HostMitigationControlsWarriorSelfDefenseAndDefianceRemainsIndependent()
    {
        var world = World(hp: 10);
        var defaults = Run(world, 5000);
        Assert.DoesNotContain(defaults, a => a.ActualId is 43 or 48 or 3552 or 25751);

        var stanceOnly = RunWithFrames(World(hp: 10), 5000, (_, _) =>
            App.Resolve<Configuration>().CombatRoutine.AutoTankStance = true);
        Assert.Single(stanceOnly, a => a.ActualId == 48 && a.TargetObjectId == world.Player.ObjectId);
        Assert.DoesNotContain(stanceOnly, a => a.ActualId is 43 or 3552 or 25751);

        var enabled = RunWithFrames(World(hp: 10), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<Configuration>().CombatRoutine.AutoMitigation = true;
        }, ("auto-invuln", true));
        Assert.Single(enabled, a => a.ActualId == 43 && a.TargetObjectId == world.Player.ObjectId);
        Assert.Contains(enabled, a => a.ActualId == 3552);
        Assert.Contains(enabled, a => a.ActualId == 25751);
        Assert.DoesNotContain(enabled, a => a.ActualId == 48);

        // 自动减伤开启但无敌开关关闭：仍交泰然自若/血气，但不交死斗。
        var mitigationNoInvuln = RunWithFrames(World(hp: 10), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<Configuration>().CombatRoutine.AutoMitigation = true;
        }, ("auto-invuln", false));
        Assert.DoesNotContain(mitigationNoInvuln, a => a.ActualId == 43);
        Assert.Contains(mitigationNoInvuln, a => a.ActualId == 3552);
        Assert.Contains(mitigationNoInvuln, a => a.ActualId == 25751);

        // 无敌开关开启，但血量被机制压到恰好 1：不自动交死斗。
        var oneHpWithAutoInvuln = RunWithFrames(World(hp: 1), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<Configuration>().CombatRoutine.AutoMitigation = true;
        }, ("auto-invuln", true));
        Assert.DoesNotContain(oneHpWithAutoInvuln, a => a.ActualId == 43);
        Assert.Contains(oneHpWithAutoInvuln, a => a.ActualId == 3552);
    }

    [Theory]
    [InlineData(100, true, false, 100u, true)]
    [InlineData(76, true, false, 100u, true)]
    [InlineData(75, true, false, 100u, false)]
    [InlineData(100, false, false, 100u, false)]
    [InlineData(100, true, true, 100u, false)]
    [InlineData(100, true, false, 60u, false)]
    public void NascentFlashProtectsTheLowestEligibleAllyAndSharesTheSelfDefensiveRecast(
        byte level, bool mitigate, bool onRecast, uint selfHp, bool expected)
    {
        var world = World(level, hp: selfHp);
        var allies = new[] { PartyAlly(2, 20, 45, 5), PartyAlly(3, 21, 20, 6),
            PartyAlly(4, 22, 10, 7), PartyAlly(5, 23, 5, 40), PartyAlly(6, 24, 0, 3) };
        world.SetParty(allies);
        world.SetEntities([.. world.Entities, .. allies.Select(ally =>
        {
            var entity = Entity(ally.ObjectId, CombatEntityCategory.PartyMember, ally.PositionYalms!.Value, ally.CurrentHp!.Value);
            return entity with { Snapshot = entity.Snapshot with { IsDead = ally.IsDead } };
        })]);
        world.SetStatuses([new(22, WarriorJobFacts.NascentGlintStatus, 20, 8_000, 1)]);
        var selfDefensive = level >= 82 ? WarriorActions.BloodwhettingId : WarriorActions.Intuition.CanonicalId;
        if (onRecast)
            world.PutOnRecast(selfDefensive, 0);

        var attempts = RunWithFrames(world, 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<Configuration>().CombatRoutine.AutoMitigation = mitigate;
        });

        var flashes = attempts.Where(a => a.ActualId == WarriorActions.NascentFlash.CanonicalId);
        if (expected)
        {
            Assert.Equal(21ul, Assert.Single(flashes).TargetObjectId);
            Assert.True(world.TryGetStatus(WarriorJobFacts.NascentGlintStatus, 21, out _));
            Assert.True(world.GetCooldownMs(selfDefensive) > 0);
        }
        else
        {
            Assert.Empty(flashes);
        }
        if (selfHp == 60)
            Assert.Contains(attempts, attempt => attempt.ActualId == selfDefensive && attempt.TargetObjectId == world.Player.ObjectId);
        Assert.Equal(Enemy, world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(5, 0L, true)]
    [InlineData(29, 1_000L, true)]
    [InlineData(5, 4_000L, false)]
    [InlineData(32, 0L, false)]
    public void AllyTankBusterProtectsTheMarkedMemberEvenAtFullHp(float distance, long glintMs, bool expected)
    {
        var ally = PartyAlly(2, 20, 100, distance);
        InRotation(World(), (_, loaded) =>
        {
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Warrior, IsDead = false, ObjectId = 1, Level = 100,
                    PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Party = new[] { ally },
                Statuses = glintMs > 0 ? new[] { new StatusSnapshot(ally.ObjectId, WarriorJobFacts.NascentGlintStatus, 21, glintMs, 1) } : [],
                ActionStates = new[] { default(ActionStateSnapshot) with
                {
                    ActionKey = WarriorActions.NascentFlash.Key,
                    Availability = Availability.Available, IsUnlocked = true, IsUsable = false, IsOffCooldown = true,
                    ResolvedId = WarriorActions.NascentFlash.CanonicalId
                } }
            };
            var request = new MitigationRequest(Enemy, 1000, 2_500) { TargetObjectId = ally.ObjectId };
            var action = loaded.Rotation.ResolveTankBusterMitigation(frame, request, 1);
            if (expected)
                Assert.Equal(new MitigationAction(WarriorActions.NascentFlash.Key, ActionTarget.ForObjectId(ally.ObjectId)), action);
            else
                Assert.Null(action);
            return true;
        });
    }

    [Fact]
    public void PendingNascentFlashBlocksAllyProtectionForSameTarget()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var ally = PartyAlly(2, 20, 40, 5);
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var states = BuildActionStates(catalog, entry =>
                entry.CanonicalId == WarriorActions.NascentFlash.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 15_000L, false));
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                CurrentTarget = new(Enemy),
                Party = new[] { ally },
                ActionStates = states
            };
            var request = new MitigationRequest(Enemy, 1_000, 4_000) { TargetObjectId = ally.ObjectId };
            var first = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(baseFrame, request, 1));
            Assert.Equal(WarriorActions.NascentFlash.Key, first.ActionKey);
            var laneFirst = rotation.Resolve(baseFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, laneFirst.Outcome);
            Assert.Equal(WarriorActions.NascentFlash.Key, laneFirst.Intent.ActionKey);

            foreach (var state in new[] { ExecutionHistoryState.Submitted, ExecutionHistoryState.Confirmed })
            {
                var pending = default(ExecutionHistoryEntry) with
                {
                    Sequence = 1,
                    ActorObjectId = 1,
                    TargetObjectId = ally.ObjectId,
                    ActionKey = WarriorActions.NascentFlash.Key,
                    ActualId = WarriorActions.NascentFlash.CanonicalId,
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
                ActionKey = WarriorActions.NascentFlash.Key,
                ActualId = WarriorActions.NascentFlash.CanonicalId,
                OccurredAtMs = 1_000,
                State = ExecutionHistoryState.Rejected
            };
            var retryFrame = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { rejected })
            };
            var retry = rotation.Resolve(retryFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, retry.Outcome);
            Assert.Equal(WarriorActions.NascentFlash.Key, retry.Intent.ActionKey);
            return true;
        });
    }

    private static PartyMemberSnapshot PartyAlly(byte slot, ulong id, uint hp, float distance) =>
        new(slot, id, JobId.WhiteMage, 100, hp, 100, 10_000, 10_000, hp == 0)
        {
            Role = JobRole.Healer, PositionYalms = new Vector3(distance, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };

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
            Member(1, player, JobId.Warrior, JobRole.Tank, 0),
            Member(2, 20, JobId.Bard, JobRole.RangedDps, 2),
            Member(3, 21, JobId.Paladin, JobRole.Tank, 3, dead: true),
            Member(4, 22, JobId.DarkKnight, JobRole.Tank, 40),
            Member(5, coTank, JobId.Paladin, JobRole.Tank, 6, targetable: hasValidTank),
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

    [Theory]
    [InlineData(3, false, "reprisal")]
    [InlineData(12, false, "shake-it-off")]
    [InlineData(3, true, null)]
    public void PartyMitigationRespectsRangeAndExistingCoverage(float distance, bool covered, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7535 or 7388);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Warrior, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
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
    [InlineData(true, true, 0u, 0, "raw-intuition")]
    [InlineData(false, true, 0u, 0, "rampart")]
    [InlineData(false, false, 0u, 0, "vengeance")]
    [InlineData(true, true, 1191u, 3_000, null)]
    [InlineData(true, true, 1191u, 500, "raw-intuition")]
    public void TankBusterDefensePrefersShortCooldownAndRespectsExistingCoverage(
        bool bloodwhettingReady, bool rampartReady, uint statusId, long statusRemaining, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 3551 or 7531 or 44);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with { JobId = JobId.Warrior, IsDead = false, ObjectId = 1, Level = 100, HitboxRadiusYalms = 0.5f },
                Statuses = statusId == 0 ? Array.Empty<StatusSnapshot>() : new[] { new StatusSnapshot(1, statusId, 1, statusRemaining, 1) },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId switch { 3551 => 25751u, 44 => 36923u, _ => entry.CanonicalId },
                    IsUnlocked = true,
                    IsUsable = entry.CanonicalId switch { 3551 => bloodwhettingReady, 7531 => rampartReady, _ => true }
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
    public void EarlyBossTankBusterOpensLongMitigationWithPreparationThenStacksBloodwhetting()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 3551 or 7531 or 44);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false,
                InCombat = true,
                IsCasting = true,
                IsCastInterruptible = false,
                CastActionId = 1000,
                CastTargetObjectId = 1,
                CastRemainingMs = 4_000
            };

            ActionStateSnapshot[] States(bool rampartReady) => entries.Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = entry.CanonicalId switch { 3551 => 25751u, 44 => 36923u, _ => entry.CanonicalId },
                IsUnlocked = true,
                IsUsable = entry.CanonicalId != 7531 || rampartReady,
                IsOffCooldown = entry.CanonicalId != 7531 || rampartReady
            }).ToArray();

            var baseFrame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Encounter = default(EncounterSnapshot) with { IsHighEndDuty = true },
                Player = default(PlayerSnapshot) with { JobId = JobId.Warrior, IsDead = false, ObjectId = 1, Level = 100, HitboxRadiusYalms = 0.5f },
                Entities = new[] { boss },
                ActionStates = States(rampartReady: true)
            };

            var openRampart = Assert.IsType<MitigationAction>(
                rotation.ResolveTankBusterMitigation(baseFrame, new MitigationRequest(Enemy, 1000, 4_500), 1));
            Assert.Equal(WarriorActions.Rampart.Key, openRampart.ActionKey);
            Assert.Equal(ActionTarget.Self, openRampart.Target);
            Assert.True(openRampart.IsPreparation);

            var openVengeance = Assert.IsType<MitigationAction>(
                rotation.ResolveTankBusterMitigation(baseFrame with { ActionStates = States(rampartReady: false) }, new MitigationRequest(Enemy, 1000, 4_500), 1));
            Assert.Equal(WarriorActions.Vengeance.Key, openVengeance.ActionKey);
            Assert.Equal(ActionTarget.Self, openVengeance.Target);
            Assert.True(openVengeance.IsPreparation);

            var coveredFrame = baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.RampartStatus, 1, 15_000, 1) }
            };
            Assert.Null(rotation.ResolveTankBusterMitigation(coveredFrame, new MitigationRequest(Enemy, 1000, 3_500), 1));

            var stackShort = Assert.IsType<MitigationAction>(
                rotation.ResolveTankBusterMitigation(coveredFrame, new MitigationRequest(Enemy, 1000, 2_500), 1));
            Assert.Equal(WarriorActions.Intuition.Key, stackShort.ActionKey);
            Assert.Equal(ActionTarget.Self, stackShort.Target);
            return true;
        });
    }

    [Fact]
    public void CasualBossTankBusterPrefersSingleShortCooldownAndEscalatesWhenNeeded()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 3551 or 7531 or 44);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false,
                InCombat = true
            };

            ActionStateSnapshot[] States(bool intuitionReady, bool intuitionUnlocked = true, bool intuitionOffCooldown = true, long intuitionCdMs = 0) =>
                entries.Select(entry =>
                {
                    if (entry.CanonicalId != 3551)
                    {
                        return default(ActionStateSnapshot) with
                        {
                            ActionKey = entry.Key,
                            Availability = Availability.Available,
                            CanonicalId = entry.CanonicalId,
                            ResolvedId = entry.CanonicalId == 44 ? 36923u : entry.CanonicalId,
                            IsUnlocked = true,
                            IsUsable = true,
                            IsOffCooldown = true
                        };
                    }

                    return default(ActionStateSnapshot) with
                    {
                        ActionKey = entry.Key,
                        Availability = Availability.Available,
                        CanonicalId = entry.CanonicalId,
                        ResolvedId = intuitionUnlocked ? 25751u : null,
                        IsUnlocked = intuitionUnlocked,
                        IsUsable = intuitionReady,
                        IsOffCooldown = intuitionOffCooldown,
                        IsResourceSufficient = true,
                        CooldownRemainingMs = intuitionCdMs
                    };
                }).ToArray();

            CombatFrame CasualFrame(long sampledAtMs, uint hp, ActionStateSnapshot[] states, params StatusSnapshot[] statuses) =>
                default(CombatFrame) with
                {
                    Header = new(sampledAtMs, 1, 1),
                    Encounter = default(EncounterSnapshot) with { IsHighEndDuty = false },
                    Player = default(PlayerSnapshot) with
                    {
                        JobId = JobId.Warrior,
                        IsDead = false,
                        ObjectId = 1,
                        Level = 100,
                        CurrentHp = hp,
                        MaxHp = 100,
                        HitboxRadiusYalms = 0.5f
                    },
                    Entities = new[] { boss },
                    Statuses = statuses,
                    ActionStates = states
                };

            var busterRequest = new MitigationRequest(Enemy, 1000, 4_500)
            {
                MarkerKind = DamageMarkerKind.TankBuster,
                MarkerTargetObjectId = 1
            };

            // 1. 普通本 4_000ms 且血气就绪：等待短减窗口，不提前交铁壁/戮罪。
            Assert.Null(rotation.ResolveTankBusterMitigation(
                CasualFrame(500, 100, States(intuitionReady: true)),
                busterRequest,
                1));

            // 2. 普通本 4_000ms 且血气仅剩 1_000ms CD（将在进入 2_400ms 窗口前转好）：仍等待短减，不交铁壁。
            Assert.Null(rotation.ResolveTankBusterMitigation(
                CasualFrame(500, 100, States(intuitionReady: false, intuitionOffCooldown: false, intuitionCdMs: 1_000)),
                busterRequest,
                1));

            // 3. 普通本进入 <= 2_400ms 窗口：仅开原初的血气，不附带 IsPreparation；已有血气覆盖时不再补长减。
            var shortOnly = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(
                CasualFrame(2_500, 100, States(intuitionReady: true)),
                busterRequest,
                1));
            Assert.Equal(WarriorActions.Intuition.Key, shortOnly.ActionKey);
            Assert.Equal(ActionTarget.Self, shortOnly.Target);
            Assert.False(shortOnly.IsPreparation);

            var shortCovered = CasualFrame(
                2_500,
                100,
                States(intuitionReady: false, intuitionOffCooldown: false, intuitionCdMs: 24_000),
                new StatusSnapshot(1, WarriorJobFacts.BloodwhettingStatus, 1, 8_000, 1));
            Assert.Null(rotation.ResolveTankBusterMitigation(shortCovered, busterRequest, 1));

            // 4. 短减长 CD 或未解锁时：兜底提前开铁壁，且不预备后续短减。
            var fallbackFromLongCd = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(
                CasualFrame(500, 100, States(intuitionReady: false, intuitionOffCooldown: false, intuitionCdMs: 15_000)),
                busterRequest,
                1));
            Assert.Equal(WarriorActions.Rampart.Key, fallbackFromLongCd.ActionKey);
            Assert.False(fallbackFromLongCd.IsPreparation);

            var fallbackFromLocked = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(
                CasualFrame(500, 100, States(intuitionReady: false, intuitionUnlocked: false)),
                busterRequest,
                1));
            Assert.Equal(WarriorActions.Rampart.Key, fallbackFromLocked.ActionKey);
            Assert.False(fallbackFromLocked.IsPreparation);

            // 5. 升格条件（HP <= 75% / 多段死刑 / High 威胁）：普通本仍允许长减 + 短减叠交。
            foreach (var (hp, req) in new[]
                     {
                         (75u, busterRequest),
                         (100u, busterRequest with { IsMultiHit = true }),
                         (100u, busterRequest with { Severity = TimelineEventSeverity.High })
                     })
            {
                var escalatedLong = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(
                    CasualFrame(500, hp, States(intuitionReady: true)),
                    req,
                    1));
                Assert.Equal(WarriorActions.Rampart.Key, escalatedLong.ActionKey);
                Assert.True(escalatedLong.IsPreparation);

                var escalatedShort = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(
                    CasualFrame(2_500, hp, States(intuitionReady: true), new StatusSnapshot(1, WarriorJobFacts.RampartStatus, 1, 15_000, 1)),
                    req,
                    1));
                Assert.Equal(WarriorActions.Intuition.Key, escalatedShort.ActionKey);
            }

            return true;
        });
    }

    [Fact]
    public void WarriorReservesBloodwhettingOverNascentFlashWhenSelfTargetedByBossTankBuster()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var ally = PartyAlly(1, 20, 35, 5);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false,
                IsHostile = true,
                IsDead = false,
                InCombat = true,
                IsCasting = true,
                IsCastInterruptible = false,
                CastActionId = 45305,
                CastRemainingMs = 3_500,
                CastTargetObjectId = 1
            };
            var states = BuildActionStates(catalog, entry =>
                entry.CanonicalId is 25751 or 3551 or 16464
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [boss]) with
            {
                AutoMitigationEnabled = true,
                CurrentTarget = new(Enemy),
                Party = new[] { ally },
                ActionStates = states
            };

            // 自身正被 Boss 读条死刑点名（剩余 3.5s）且尚无短减/无敌覆盖：不得交原初的勇猛给队友。
            var allyReq = new MitigationRequest(Enemy, 45305, frame.Header.SampledAtMs + 3_500) { TargetObjectId = ally.ObjectId };
            Assert.Null(rotation.ResolveTankBusterMitigation(frame, allyReq, 1));
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, ogcdKey, 1).Outcome);

            // 进入短减窗口（剩余 2.0s）：自身死刑正常返回原初的血气（Intuition key）。
            var selfShortFrame = frame with
            {
                Entities = new[] { boss with { CastRemainingMs = 2_000 } }
            };
            var selfReq = new MitigationRequest(Enemy, 45305, selfShortFrame.Header.SampledAtMs + 2_000) { TargetObjectId = 1 };
            var selfMit = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(selfShortFrame, selfReq, 1));
            Assert.Equal(WarriorActions.Intuition.Key, selfMit.ActionKey);

            // 自身已有短减覆盖或无 Boss 死刑读条时，仍允许给队友交原初的勇猛。
            var coveredFrame = frame with
            {
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.BloodwhettingStatus, 1, 5_000, 1) }
            };
            var coveredAllyMit = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(coveredFrame, allyReq, 1));
            Assert.Equal(WarriorActions.NascentFlash.Key, coveredAllyMit.ActionKey);
            return true;
        });
    }

    [Fact]
    public void PersonalDefenseHoldsBloodwhettingForEarlyBossBusterAndTriggersEmergencyMitigationAtCriticalHp()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 43 or 3552 or 3551 or 40 or 7531 or 44);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false,
                InCombat = true,
                IsCasting = true,
                IsCastInterruptible = false,
                CastActionId = 1000,
                CastTargetObjectId = 1,
                CastRemainingMs = 4_000
            };

            ActionStateSnapshot[] States(bool holmgangReady, bool equilibriumReady, bool bloodwhettingReady) =>
                entries.Select(entry =>
                {
                    var ready = entry.CanonicalId switch
                    {
                        43 => holmgangReady,
                        3552 => equilibriumReady,
                        3551 => bloodwhettingReady,
                        _ => true
                    };
                    return default(ActionStateSnapshot) with
                    {
                        ActionKey = entry.Key,
                        Availability = Availability.Available,
                        CanonicalId = entry.CanonicalId,
                        ResolvedId = entry.CanonicalId switch { 3551 => 25751u, 44 => 36923u, _ => entry.CanonicalId },
                        IsUnlocked = true,
                        IsUsable = ready,
                        IsOffCooldown = ready
                    };
                }).ToArray();

            CombatFrame FrameWith(uint hp, bool holmgangReady, bool equilibriumReady, bool bloodwhettingReady, params StatusSnapshot[] statuses) =>
                default(CombatFrame) with
                {
                    Header = new(500, 1, 1),
                    AutoMitigationEnabled = true,
                    Encounter = new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                    Player = default(PlayerSnapshot) with
                    {
                        JobId = JobId.Warrior,
                        IsDead = false,
                        ObjectId = 1,
                        Level = 100,
                        PositionYalms = Vector3.Zero,
                        HitboxRadiusYalms = 0.5f,
                        CurrentHp = hp,
                        MaxHp = 100
                    },
                    Entities = new[] { boss },
                    Statuses = statuses,
                    ActionStates = States(holmgangReady, equilibriumReady, bloodwhettingReady)
                };

            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var held = rotation.Resolve(FrameWith(60, true, true, true), ogcdKey, 1);
            Assert.Equal(ResolverOutcome.NoDecision, held.Outcome);

            // 关闭自动无敌：低血量先用泰然自若/血气，不自动交死斗。
            Assert.True(loaded.Ui.SetSetting("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var withoutAutoInvuln = rotation.Resolve(FrameWith(10, true, true, true), ogcdKey, 1);
            Assert.NotEqual(WarriorActions.Holmgang.Key, withoutAutoInvuln.Intent.ActionKey);

            // 默认开启：普通低血量恢复死斗兜底。
            Assert.True(loaded.Ui.SetSetting("auto-invuln", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            var holmgang = rotation.Resolve(FrameWith(10, true, true, true), ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, holmgang.Outcome);
            Assert.Equal(WarriorActions.Holmgang.Key, holmgang.Intent.ActionKey);

            var holmgangActive = new StatusSnapshot(1, WarriorJobFacts.HolmgangStatus, 1, 8_000, 1);
            var equilibrium = rotation.Resolve(FrameWith(10, false, true, true, holmgangActive), ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, equilibrium.Outcome);
            Assert.Equal(WarriorActions.Equilibrium.Key, equilibrium.Intent.ActionKey);

            var bloodwhetting = rotation.Resolve(FrameWith(10, false, false, true, holmgangActive), ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, bloodwhetting.Outcome);
            Assert.Equal(WarriorActions.Intuition.Key, bloodwhetting.Intent.ActionKey);

            // 机制把血压到恰好 1：自动无敌被暂缓，但泰然自若等非无敌自保仍可使用。
            var oneHp = rotation.Resolve(FrameWith(1, true, true, true), ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, oneHp.Outcome);
            Assert.Equal(WarriorActions.Equilibrium.Key, oneHp.Intent.ActionKey);
            Assert.NotEqual(WarriorActions.Holmgang.Key, oneHp.Intent.ActionKey);
            Assert.False(rotation.Faulted);
            return true;
        });
    }

    [Fact]
    public void HighSeverityRaidwideStacksReprisalAndShakeAndSkipsShakeDuringBossTankBuster()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7535 or 7388);
            var bossIdle = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false,
                InCombat = true
            };
            var bossBuster = bossIdle with
            {
                IsCasting = true,
                IsCastInterruptible = false,
                CastActionId = 2000,
                CastTargetObjectId = 1,
                CastRemainingMs = 3_500
            };

            var request = new MitigationRequest(Enemy, 1000, 3_500) { Severity = TimelineEventSeverity.High };
            var baseFrame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Warrior,
                    IsDead = false,
                    ObjectId = 1,
                    Level = 100,
                    PositionYalms = Vector3.Zero,
                    HitboxRadiusYalms = 0.5f
                },
                Entities = new[] { bossIdle },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key,
                    Availability = Availability.Available,
                    CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true,
                    IsOffCooldown = true
                }).ToArray()
            };

            var openReprisal = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(baseFrame, request, 1));
            Assert.Equal(WarriorActions.Reprisal.Key, openReprisal.ActionKey);
            Assert.Equal(ActionTarget.Self, openReprisal.Target);
            Assert.True(openReprisal.IsPreparation);

            var reprisalActiveFrame = baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(Enemy, WarriorJobFacts.ReprisalStatus, 1, 8_000, 1) }
            };
            var stackShake = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(reprisalActiveFrame, request, 1));
            Assert.Equal(WarriorActions.Shake.Key, stackShake.ActionKey);
            Assert.Equal(ActionTarget.Self, stackShake.Target);

            var duringBusterFrame = reprisalActiveFrame with { Entities = new[] { bossBuster } };
            Assert.Null(rotation.ResolveMitigation(duringBusterFrame, request, 1));
            return true;
        });
    }

    [Fact]
    public void ComboAndInfuriateRespectBeastCostAndChargeReduction()
    {
        var world = World();
        Use(world, 45);
        Assert.Equal(0, Beast(world));
        Assert.False(world.TryGetStatus(2677, (uint)world.Player.ObjectId, out _));
        Use(world, 31);
        Use(world, 37);
        Use(world, 45);
        Assert.Equal(20, Beast(world));
        Assert.True(world.TryGetStatus(2677, (uint)world.Player.ObjectId, out _));
        Use(world, 52, self: true);
        Assert.Equal(70, Beast(world));
        var remainingCharge = world.GetNextChargeMs(52);
        Use(world, 16465);
        Assert.Equal(20, Beast(world));
        Assert.Equal(remainingCharge - 7500, world.GetNextChargeMs(52));
        Assert.True(world.LastDamageWasCritical && world.LastDamageWasDirectHit);
        Assert.Equal(0, Beast(World()));
    }

    [Fact]
    public void WorldModelsMitigationStatusesInnerStrengthBurgeoningFuryAndStrengthPotion()
    {
        var pack = JobCatalog.For(JobId.Warrior)!;
        var world = World();
        world.SetHitRates(new SimulatedHitRates(0, 1.5, 0, 1.25));
        var player = world.Player.ObjectId;
        var selfTarget = ResolvedActionTarget.ForObjectId(player);

        // 1. 血气附带 2679/2680、泰然自若施加 2681、摆脱施加持续回血 2108。
        Assert.True(world.TryUseAction(WarriorActions.BloodwhettingId, MemActionKind.Action, selfTarget).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(WarriorJobFacts.BloodwhettingStatus, (uint)player, out _));
        Assert.True(world.TryGetStatus(WarriorJobFacts.StemTheFlowStatus, (uint)player, out _));
        Assert.True(world.TryGetStatus(WarriorJobFacts.StemTheTideStatus, (uint)player, out _));

        Assert.True(world.TryUseAction(WarriorActions.Equilibrium.CanonicalId, MemActionKind.Action, selfTarget).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(WarriorJobFacts.EquilibriumStatus, (uint)player, out var eqMs));
        Assert.InRange(eqMs, 14_000, 15_000);

        Assert.True(world.TryUseAction(WarriorActions.Shake.CanonicalId, MemActionKind.Action, selfTarget).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(WarriorJobFacts.ShakeStatus, (uint)player, out _));
        Assert.True(world.TryGetStatus(WarriorJobFacts.ShakeOverTimeStatus, (uint)player, out var shakeHotMs));
        Assert.InRange(shakeHotMs, 14_000, 15_000);

        // 2. 原初的解放施加 2663；前两次裂石叠加狂暴之怒（3833）1->2 层，第三次转成 3901 并清掉 3833。
        Assert.True(world.TryUseAction(WarriorActions.InnerReleaseId, MemActionKind.Action, selfTarget).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(WarriorJobFacts.InnerStrengthStatus, (uint)player, out var innerStrengthMs));
        Assert.InRange(innerStrengthMs, 14_000, 15_000);

        Use(world, WarriorActions.FellCleaveId);
        Assert.Equal(1, StatusStacks(world, WarriorJobFacts.BurgeoningFuryStatus, player));
        Use(world, WarriorActions.FellCleaveId);
        Assert.Equal(2, StatusStacks(world, WarriorJobFacts.BurgeoningFuryStatus, player));
        Use(world, WarriorActions.FellCleaveId);
        Assert.False(world.TryGetStatus(WarriorJobFacts.BurgeoningFuryStatus, (uint)player, out _));
        Assert.True(world.TryGetStatus(WarriorJobFacts.WrathReadyStatus, (uint)player, out _));

        // 3. 刚力宝药（49234）施加 30s 强化药（49）并提供 1.10x 增伤。
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.StrengthPotionItemId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion, selfTarget).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)player, out var medicatedMs));
        Assert.InRange(medicatedMs, 28_000, 30_000);

        var ratedBefore = world.TotalRatedPotency;
        Use(world, 31);
        Assert.Equal(240f * 1.10f, world.TotalRatedPotency - ratedBefore, precision: 2);
    }

    [Fact]
    public void WarriorOverlayPanesExposeControlsAlongsideFrameworkTogglesAndHotkeys()
    {
        string[] expectedCommands =
        [
            "ShirkOtherTank",
            "mit.party.reprisal",
            "mit.party.shake_it_off",
            "mit.self.rampart",
            "mit.self.vengeance",
            "mit.self.bloodwhetting",
            "mit.self.thrill",
            "mit.self.holmgang",
            "mit.ally.nascent_flash",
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
            Assert.True(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.True(loaded.Ui.ContractSettings["hold-onslaught-moving"].Bool);

            Assert.True(loaded.Ui.SetSetting("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["auto-pull"].Bool);
            Assert.True(loaded.Ui.ContractSettings["auto-invuln"].Bool);

            return (controlsPane.ItemKeys.ToArray(), hotkeysPane.ItemKeys.ToArray());
        });

        Assert.Contains("auto-pull", result.Item1);
        Assert.DoesNotContain("countdown-pull", result.Item1);
        Assert.DoesNotContain("potion", result.Item1);
        Assert.DoesNotContain("auto-interrupt", result.Item1);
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
        Assert.Contains("mit.party.shake_it_off", result.Item2);
        Assert.Contains("mit.self.rampart", result.Item2);
        Assert.Contains("util.anti_kb", result.Item2);
        Assert.Contains("mit.self.holmgang", result.Item2);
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

            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, isDungeon: true, inBossBattle: inBossBattle, enemies: [lowEnemy]) with
            {
                CurrentTarget = new(Enemy),
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1) },
                DungeonSaveBurstDisabled = !dungeonSaveBurst
            };
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            var burstFrame = baseFrame with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Burst.CanonicalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            var burstResult = rotation.Resolve(burstFrame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, burstResult.Outcome);
                Assert.Equal("berserk", burstResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, burstResult.Outcome);
            }

            // 战嚎非临近溢出时，残血小怪保留而 Boss/关闭开关时在爆发期正常施放。
            var infuriateFrame = baseFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.BerserkStatus, 1, 10_000, 3)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Infuriate.CanonicalId
                        ? ((byte)1, (byte)2, 20_000L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            var infuriateResult = rotation.Resolve(infuriateFrame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, infuriateResult.Outcome);
                Assert.Equal("infuriate", infuriateResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, infuriateResult.Outcome);
            }

            // 猛攻非临近溢出时，即便存在团辅也在残血小怪保留而 Boss/关闭开关时正常施放。
            var onslaughtFrame = baseFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, 786, 1, 10_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Onslaught.CanonicalId
                        ? ((byte)1, (byte)3, 20_000L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            var onslaughtResult = rotation.Resolve(onslaughtFrame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, onslaughtResult.Outcome);
                Assert.Equal("onslaught", onslaughtResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, onslaughtResult.Outcome);
            }

            // 残血小怪下若战嚎或猛攻已满层（临近溢出），仍允许泄出一层防停转。
            if (!expectsBurst)
            {
                var cappedInfuriate = infuriateFrame with
                {
                    ActionStates = BuildActionStates(catalog, entry =>
                        entry.CanonicalId == WarriorActions.Infuriate.CanonicalId
                            ? ((byte)2, (byte)2, 0L, true)
                            : ((byte)1, (byte)1, 0L, false))
                };
                var cappedInfResult = rotation.Resolve(cappedInfuriate, ogcdKey, 1);
                Assert.Equal(ResolverOutcome.Execute, cappedInfResult.Outcome);
                Assert.Equal("infuriate", cappedInfResult.Intent.ActionKey.Value);

                var cappedOnslaught = onslaughtFrame with
                {
                    ActionStates = BuildActionStates(catalog, entry =>
                        entry.CanonicalId == WarriorActions.Onslaught.CanonicalId
                            ? ((byte)3, (byte)3, 0L, true)
                            : ((byte)1, (byte)1, 0L, false))
                };
                var cappedOnsResult = rotation.Resolve(cappedOnslaught, ogcdKey, 1);
                Assert.Equal(ResolverOutcome.Execute, cappedOnsResult.Outcome);
                Assert.Equal("onslaught", cappedOnsResult.Intent.ActionKey.Value);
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
                    entry.CanonicalId is 44 or 7531 or 7548 or 40 or 7535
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

            // 2. 停稳达到 1000ms 后按 Vengeance → Rampart → ArmsLength → Thrill → Reprisal 互斥轮转。
            var settled = baseFrame with
            {
                Header = new(2_000, 1, 1),
                Player = baseFrame.Player with { IsMoving = false }
            };
            rotation.OnUpdate(settled, 3);

            var first = rotation.Resolve(settled, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, first.Outcome);
            Assert.Equal("vengeance", first.Intent.ActionKey.Value);

            // 若已有 Vengeance/Damnation 生效则互斥锁阻断叠加。
            var covered = settled with
            {
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.DamnationStatus, 1, 10_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(covered, ogcdKey, 3).Outcome);

            var second = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7531 or 7548 or 40 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("rampart", second.Intent.ActionKey.Value);

            var third = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7548 or 40 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("arms-length", third.Intent.ActionKey.Value);

            var fourth = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 40 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("thrill-of-battle", fourth.Intent.ActionKey.Value);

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
    public void HoldOnslaughtWhileMovingSuppressesDashUnlessSettingDisabled()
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
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Onslaught.CanonicalId
                        ? ((byte)3, (byte)3, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, ogcdKey, 1).Outcome);

            Assert.True(loaded.Ui.SetSetting("hold-onslaught-moving", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var allowed = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
            Assert.Equal("onslaught", allowed.Intent.ActionKey.Value);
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
                return action.Value == "tomahawk" ? true : false;
            });

            var gcd = rotation.Resolve(spyFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
            Assert.Equal("tomahawk", gcd.Intent.ActionKey.Value);

            var ogcdSpy = new ReachabilityFrame(baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 20_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7387 or 7386 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, (action, _) => action.Value is "heavy-swing" or "upheaval" or "onslaught" ? false : null);

            var ogcd = rotation.Resolve(ogcdSpy, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.NoDecision, ogcd.Outcome);
            return true;
        });
    }

    [Fact]
    public void Issue485_TomahawkRespectsGcdQueueWindowSettingAndToggleWithoutAffectingCountdownOrAutoPull()
    {
        InRotation(World(distance: 12), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var pullKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Pull).Key;
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(12f, 0, 0), 100_000).Snapshot with { IsBoss = true, IsDummy = false };
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, inBossBattle: true, enemies: [boss]) with
            {
                CurrentTarget = new(Enemy)
            };

            // 1. 默认排队窗口 150ms：GcdRemainingMs=485 暂缓飞斧，降至 150ms 时放行。
            var holdDefault = baseFrame with { ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 485 } };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(holdDefault, gcdKey, 1).Outcome);

            var allowDefault = baseFrame with { ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 150 } };
            var resDefault = rotation.Resolve(allowDefault, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, resDefault.Outcome);
            Assert.Equal("tomahawk", resDefault.Intent.ActionKey.Value);

            // 2. 自定义排队窗口 250ms：260ms 暂缓，200ms 放行。
            Assert.True(loaded.Ui.SetSetting(AEAssist4.ACR.Common.MeleeEngagementSnapshot.RangedFillerGcdWindowMsSettingKey, SettingValue.FromInt64(250)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var holdCustom = baseFrame with { ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 260 } };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(holdCustom, gcdKey, 1).Outcome);
            var allowCustom = baseFrame with { ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 200 } };
            Assert.Equal("tomahawk", rotation.Resolve(allowCustom, gcdKey, 1).Intent.ActionKey.Value);

            // 3. 关闭 AutoRangedFiller：战斗回退被拦截，但倒计时开怪飞斧与迷宫自动拉怪均不受影响。
            Assert.True(loaded.Ui.SetControl(MobilitySettingKeys.AutoRangedFiller, SettingValue.FromBool(false)));
            Assert.True(loaded.Ui.SetControl("auto-pull", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var blockedCombat = baseFrame with { ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 0 } };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(blockedCombat, gcdKey, 1).Outcome);

            var countdownFrame = baseFrame with
            {
                Encounter = baseFrame.Encounter with { InCombat = false, CombatElapsedMs = null },
                ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 0, PrePullOpenMs = 400 }
            };
            var countdownRes = rotation.Resolve(countdownFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, countdownRes.Outcome);
            Assert.Equal("tomahawk", countdownRes.Intent.ActionKey.Value);

            var trash = Trash(Enemy, 12f, boss: false).Snapshot;
            var dungeonPullBase = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: false, isDungeon: true, enemies: [trash]) with
            {
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = false,
                    IsDungeon = true,
                    IsDutyStarted = true,
                    IsPvp = false,
                    DutyState = DutyState.InProgress
                },
                CurrentTarget = new(Enemy),
                ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 0 }
            };
            var dungeonPullFrame = new ReachabilityFrame(dungeonPullBase, (action, targetId) =>
                targetId == Enemy && action.Value == "tomahawk" ? true : null);
            var pullRes = rotation.Resolve(dungeonPullFrame, pullKey, 1);
            Assert.Equal(ResolverOutcome.Execute, pullRes.Outcome);
            Assert.Equal("tomahawk", pullRes.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void PendingBurstInfuriateHolmgangAndShakeItOffGuardsWorkAsExpected()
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
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 30_000, 1) }
            };

            // 1. 战嚎 2 层防抖：刚提交战嚎且混沌状态未落地时，禁止立即交出第二层。
            var recentInfuriate = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = WarriorActions.Infuriate.Key,
                ActualId = WarriorActions.Infuriate.CanonicalId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var twoChargeInfuriateFrame = baseFrame with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Infuriate.CanonicalId
                        ? ((byte)1, (byte)2, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false)),
                ExecutionHistory = new ExecutionHistory(new[] { recentInfuriate })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(twoChargeInfuriateFrame, ogcdKey, 1).Outcome);

            // 2. 原初的解放/狂暴 P-12 守卫：状态落地前阻止普通裂石与连击，落地后立即释放免费裂石。
            var recentRelease = default(ExecutionHistoryEntry) with
            {
                Sequence = 2,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = WarriorActions.Burst.Key,
                ActualId = WarriorActions.InnerReleaseId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var pendingReleaseGcd = baseFrame with
            {
                JobGauge = new(JobGaugeKind.Warrior, 1, null) { Warrior = new(60) },
                ExecutionHistory = new ExecutionHistory(new[] { recentRelease })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingReleaseGcd, gcdKey, 1).Outcome);

            var landedReleaseGcd = pendingReleaseGcd with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.ReleaseStatus, 1, 15_000, 3)
                }
            };
            var freeFellCleave = rotation.Resolve(landedReleaseGcd, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, freeFellCleave.Outcome);
            Assert.Equal(WarriorActions.SingleSpender.Key, freeFellCleave.Intent.ActionKey);

            // 3. 战嚎 P-12 守卫：原初的混沌状态落地前阻止普通裂石与连击，落地后立即释放狂魂。
            var pendingChaosGcd = baseFrame with
            {
                JobGauge = new(JobGaugeKind.Warrior, 1, null) { Warrior = new(60) },
                ExecutionHistory = new ExecutionHistory(new[] { recentInfuriate })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingChaosGcd, gcdKey, 1).Outcome);

            var landedChaosGcd = pendingChaosGcd with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.NascentChaosStatus, 1, 30_000, 1)
                }
            };
            var innerChaos = rotation.Resolve(landedChaosGcd, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, innerChaos.Outcome);
            Assert.Equal(WarriorActions.InnerChaos.Key, innerChaos.Intent.ActionKey);

            // 4. 死斗自保防抖：刚提交死斗且状态未落地前阻断重复自保。
            var recentHolmgang = default(ExecutionHistoryEntry) with
            {
                Sequence = 3,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = WarriorActions.Holmgang.Key,
                ActualId = WarriorActions.Holmgang.CanonicalId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var criticalHolmgang = BuildFrame(catalog, hp: 10, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 43 or 40 or 7531 or 44
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false)),
                ExecutionHistory = new ExecutionHistory(new[] { recentHolmgang })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(criticalHolmgang, ogcdKey, 1).Outcome);

            // 5. 摆脱不得剥离刚提交尚未落地的原初的血气/复仇/战栗。
            var shakeOnlyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == WarriorActions.Shake.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            var raidRequest = new MitigationRequest(Enemy, 1_000, 2_500);
            foreach (var mitAction in new[] { WarriorActions.Intuition, WarriorActions.Vengeance, WarriorActions.Thrill })
            {
                var recentSelfMit = default(ExecutionHistoryEntry) with
                {
                    Sequence = 4,
                    ActorObjectId = 1,
                    TargetObjectId = 1,
                    ActionKey = mitAction.Key,
                    ActualId = mitAction.CanonicalId,
                    OccurredAtMs = 500,
                    State = ExecutionHistoryState.Submitted
                };
                var shakeGuardFrame = baseFrame with
                {
                    ActionStates = shakeOnlyStates,
                    ExecutionHistory = new ExecutionHistory(new[] { recentSelfMit })
                };
                Assert.Null(rotation.ResolveMitigation(shakeGuardFrame, raidRequest, 1));
            }

            return true;
        });
    }

    [Fact]
    public void SpendsBeastBeforeComboWhenInnerReleaseIsImminentToPreventDrift()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = new(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) },
                Statuses = new[] { new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 30_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                {
                    if (entry.CanonicalId == WarriorActions.Burst.CanonicalId)
                        return ((byte)1, (byte)1, 600L, false);
                    if (entry.CanonicalId == WarriorActions.Infuriate.CanonicalId)
                        return ((byte)1, (byte)2, 15_000L, true);
                    return ((byte)1, (byte)1, 0L, true);
                })
            };

            // 连击下一段为暴风斩（+20 兽魂 -> 70 > 50）且原初的解放将在 1 GCD 内就绪：先打裂石保住解放零漂移。
            var maimComboFrame = baseFrame with
            {
                Player = baseFrame.Player with { Combo = new ComboSnapshot(WarriorActions.Maim.CanonicalId, 20_000) }
            };
            var spend = rotation.Resolve(maimComboFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, spend.Outcome);
            Assert.Equal(WarriorActions.SingleSpender.Key, spend.Intent.ActionKey);

            // 若连击下一段为重劈（+0 兽魂 -> 50 <= 50），不会触发解放前清层，继续推进连击。
            var freshComboResult = rotation.Resolve(baseFrame, gcdKey, 2);
            Assert.Equal(ResolverOutcome.Execute, freshComboResult.Outcome);
            Assert.Equal(WarriorActions.HeavySwing.Key, freshComboResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void DefersOverflowInnerChaosToFellCleaveWhenNascentChaosCanCarryToExpectedBuff()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var party = new PartyMemberSnapshot[]
            {
                new(1, 1, JobId.Warrior, 100, 100_000, 100_000, 10_000, 10_000, false),
                new(2, 23, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
            };

            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                Party = party,
                Player = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]).Player with
                {
                    Combo = new ComboSnapshot(WarriorActions.Maim.CanonicalId, 20_000)
                },
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 115_000,
                    IsDutyStarted = true
                },
                JobGauge = new(JobGaugeKind.Warrior, 1, null) { Warrior = new(100) },
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.NascentChaosStatus, 1, 25_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 38 or 52
                        ? ((byte)0, (byte)1, 14_000L, false)
                        : ((byte)1, (byte)1, 0L, true))
            };

            // 兽魂 100 面临暴风斩溢出但团辅即将在 14s 后开启，先打裂石泄 50 兽魂并将狂魂留进团辅。
            var result = rotation.Resolve(frame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(WarriorActions.SingleSpender.Key, result.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void PrioritizesPrimalRendAndRuinationOverInnerChaosAtEndOfRaidBuff()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var party = new PartyMemberSnapshot[]
            {
                new(1, 1, JobId.Warrior, 100, 100_000, 100_000, 10_000, 10_000, false),
                new(2, 23, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
            };

            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                Party = party,
                JobGauge = new(JobGaugeKind.Warrior, 1, null) { Warrior = new(80) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == WarriorActions.Infuriate.CanonicalId
                        ? ((byte)0, (byte)2, 45_000L, false)
                        : entry.CanonicalId == WarriorActions.Burst.CanonicalId
                            ? ((byte)0, (byte)1, 45_000L, false)
                            : ((byte)1, (byte)1, 0L, true))
            };

            var rendFrame = baseFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.NascentChaosStatus, 1, 25_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.RendReadyStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, 141, 23, 4_500, 1)
                }
            };
            var rendResult = rotation.Resolve(rendFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, rendResult.Outcome);
            Assert.Equal(WarriorActions.Rend.Key, rendResult.Intent.ActionKey);

            var ruinationFrame = baseFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, WarriorJobFacts.TempestStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.NascentChaosStatus, 1, 25_000, 1),
                    new StatusSnapshot(1, WarriorJobFacts.RuinationReadyStatus, 1, 15_000, 1),
                    new StatusSnapshot(1, 141, 23, 4_500, 1)
                }
            };
            var ruinationResult = rotation.Resolve(ruinationFrame, gcdKey, 2);
            Assert.Equal(ResolverOutcome.Execute, ruinationResult.Outcome);
            Assert.Equal(WarriorActions.Ruination.Key, ruinationResult.Intent.ActionKey);
            return true;
        });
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
            1, JobId.Warrior, 100, Vector3.Zero, 0f, hp, 100, mp, 10_000,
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
            JobGauge = new(JobGaugeKind.Warrior, 1, null) { Warrior = new(0) },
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
                49 => WarriorActions.FellCleaveId,
                51 => WarriorActions.DecimateId,
                38 => WarriorActions.InnerReleaseId,
                3551 => WarriorActions.BloodwhettingId,
                44 => WarriorActions.DamnationId,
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
                CastTimeMs = 0,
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

    private static byte Beast(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var gauge));
        return Assert.IsType<WarriorGauge>(gauge.Warrior).Beast;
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
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Warrior, Level = 100, Role = JobRole.Tank, CurrentHp = hp });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        var jobWorld = JobCatalog.For(JobId.Warrior)!.World;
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
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, IsDutyStarted = true, IsDungeon = true, IsHighEndDuty = false });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            IdlePullTarget(distance)
        ]);
        world.SetEnemyList([]);
        world.SetStatuses([new(world.Player.ObjectId, 91, world.Player.ObjectId, 30_000, 1)]);
        return world;
    }

    private static SimEntity IdlePullTarget(float distance) => Trash(Enemy, distance);

    private static SimEntity Trash(ulong id, float distance, ulong? victim = null, bool boss = false)
    {
        var enemy = Entity(id, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000);
        return enemy with { Snapshot = enemy.Snapshot with { IsBoss = boss, IsDummy = false,
            InCombat = victim.HasValue, CurrentTargetObjectId = victim } };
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

            var hasPending = false;
            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                beforeFrame?.Invoke(world, elapsed + 100);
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
                    hasPending = HasSubmittedAttempt(combat.Snapshot.Attempts);
                }
            }
            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline: timeline);

    private static bool HasSubmittedAttempt(IReadOnlyList<ActionAttempt> attempts)
    {
        for (var i = attempts.Count - 1; i >= 0; i--)
        {
            if (attempts[i].State == ActionAttemptState.Submitted)
                return true;
        }
        return false;
    }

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
            App.Resolve<Configuration>().TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            // 先触发首帧在空临时目录上消耗掉一次性 _autoLoaded，再直接加载构建产物单包。
            host.MockFramework.TriggerFrame();
            var manager = App.Resolve<RotationManager>();
            var root = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "WarriorAI");
            manager.ReloadAll([root]);
            Assert.True(manager.SelectRotationByKey("AEAssist.ACR.WarriorAI::ai.war"));
            host.MockFramework.TriggerFrame();
            return run(host, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation));
        }
        finally
        {
            core.Dispose();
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
