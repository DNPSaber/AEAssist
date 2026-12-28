using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Viper;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using IMemApiAction = AEAssist4.Framework.MemApi.IMemApiAction;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

// Scheduling priorities and the physical weave budget for optional ally movement.
public sealed class FreeWeaveMobilityTests
{
    private const uint Slither = 34646;
    private const uint DeathRattle = 34634;
    private const ulong Ally = 88;
    private const ulong Enemy = 90;

    [Theory]
    [InlineData(980, 2_500, 600, true)]
    [InlineData(979, 2_500, 600, false)]
    [InlineData(980, 2_500, 850, false)]
    [InlineData(0, 0, 600, false)]
    public void AllyDashNeedsARealSlotForItsFullLockAndNetworkMargin(int remaining, int duration, int budget, bool fits)
    {
        var scheduler = Schedule();
        var host = new Host();
        Execute(scheduler, host, State(100, gcd: remaining, duration: duration, budget: budget), new WaitOnlyRotation());

        if (fits)
        {
            Assert.Equal(Slither, Assert.Single(scheduler.Attempts).ActualId);
            Assert.Equal(ResolvedActionTarget.ForObjectId(Ally), host.RequestTarget);
            Assert.Null(scheduler.PendingScheduledMobility);
        }
        else
        {
            Assert.Empty(scheduler.Attempts);
            Assert.Equal(0, host.Requests);
        }
    }

    [Theory]
    [InlineData(0u, 0f)]
    [InlineData(1u, 0f)]
    [InlineData(2u, 1f)]
    public void AllyDashRechecksChargesAndCooldownAtSubmission(uint charges, float cooldown)
    {
        var scheduler = Schedule(charges: charges, cooldown: cooldown);
        var host = new Host();
        Execute(scheduler, host, State(100), new WaitOnlyRotation());
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
    }

    [Theory]
    [InlineData(true, false, DeathRattle, Enemy)]
    [InlineData(false, false, Slither, Ally)]
    [InlineData(true, true, Slither, Ally)]
    public void OnlyOptionalFreeWeaveMovementYieldsToTheFollowup(bool freeWeave, bool survival, uint expectedAction, ulong target)
    {
        var scheduler = Schedule(freeWeave, survival, charges: survival ? 1u : 2u);
        var host = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        Execute(scheduler, host, State(100), new TestRotation(Intent(DeathRattle)));
        Assert.Equal(expectedAction, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(ResolvedActionTarget.ForObjectId(target), host.RequestTarget);
    }

    [Fact]
    public void SurvivalCanUseTheLastChargeWithoutARotationOrWeaveSlot()
    {
        var scheduler = Schedule(survival: true, charges: 1u);
        var host = new Host();
        Execute(scheduler, host, State(100, gcd: 300), null, serpent: ViperSerpentCombo.FirstLegacy);
        Assert.Equal(Slither, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(ResolvedActionTarget.ForObjectId(Ally), host.RequestTarget);
    }

    [Theory]
    [InlineData(ViperSerpentCombo.DeathRattle, 1_100, 2, false)]
    [InlineData(ViperSerpentCombo.LastLash, 1_580, 1, false)]
    [InlineData(ViperSerpentCombo.FirstLegacy, 1_579, 2, false)]
    [InlineData(ViperSerpentCombo.FirstLegacy, 1_580, 2, true)]
    public void UnreachableFollowupNeedsBothTimeAndAnotherSlotAfterLanding(
        ViperSerpentCombo serpent, int remaining, int slots, bool fits)
    {
        var scheduler = Schedule();
        var host = new Host();
        Execute(scheduler, host, State(100, gcd: remaining, maxWeaves: slots), new WaitOnlyRotation(), serpent: serpent);
        Assert.Equal(fits ? 1 : 0, host.Requests);
        if (fits)
            Assert.Equal(ResolvedActionTarget.ForObjectId(Ally), host.RequestTarget);
    }

    [Theory]
    [InlineData(100, 5, true)]
    [InlineData(100, 4, false)]
    [InlineData(100, 1, false)]
    [InlineData(99, 4, true)]
    public void OnlyLegacyGenerationsReserveTheLastSlotWhileAwaitingComboConfirmation(byte level, byte tribute, bool fits)
    {
        var host = new Host();
        Execute(Schedule(), host, State(100), new WaitOnlyRotation(), level: level, tribute: tribute,
            status: ViperJobFacts.ReawakenedStatus);
        Assert.Equal(fits ? 1 : 0, host.Requests);
    }

    [Fact]
    public void ReawakenRangedGcdAndConfirmedLegacyDoNotFalselyBlockSlither()
    {
        // During Reawaken (tribute = 3), casting Writhing Snap has no Legacy followup; Slither should fit.
        var rangedScheduler = Schedule();
        var rangedHost = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var writhingSnapRotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(ViperActions.WrithingSnap.CanonicalId, ActionLane.Gcd))]);
        Execute(rangedScheduler, rangedHost, State(100, gcd: 0, cycle: 1),
            writhingSnapRotation,
            tribute: 3, status: ViperJobFacts.ReawakenedStatus);
        Assert.Equal(ViperActions.WrithingSnap.CanonicalId, Assert.Single(rangedScheduler.Attempts).ActualId);
        var snapConfirm = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.WrithingSnap.CanonicalId, 150, 1, 1);
        Execute(rangedScheduler, rangedHost, State(150, gcd: 1_580, maxWeaves: 1, cycle: 2), new WaitOnlyRotation(),
            tribute: 3, status: ViperJobFacts.ReawakenedStatus, events: [snapConfirm]);
        Assert.Equal(2, rangedHost.Requests);
        Assert.Equal(Slither, rangedScheduler.Attempts[^1].ActualId);
        Assert.Equal(ResolvedActionTarget.ForObjectId(Ally), rangedHost.RequestTarget);

        // After FirstLegacy is already confirmed in this cycle, Slither should fit without double-reserving Legacy.
        var legacyScheduler = Schedule();
        var legacyHost = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        Execute(legacyScheduler, legacyHost, State(100, gcd: 2_300), new TestRotation(Intent(ViperActions.FirstLegacy.CanonicalId)),
            tribute: 4, serpent: ViperSerpentCombo.FirstLegacy, status: ViperJobFacts.ReawakenedStatus);
        Assert.Equal(ViperActions.FirstLegacy.CanonicalId, Assert.Single(legacyScheduler.Attempts).ActualId);
        var legacyConfirm = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.FirstLegacy.CanonicalId, 200, 1, 1);
        Execute(legacyScheduler, legacyHost, State(200, gcd: 1_580, maxWeaves: 2), new WaitOnlyRotation(),
            tribute: 4, serpent: ViperSerpentCombo.None, status: ViperJobFacts.ReawakenedStatus, events: [legacyConfirm]);
        Assert.Equal(2, legacyHost.Requests);
        Assert.Equal(Slither, legacyScheduler.Attempts[^1].ActualId);
        Assert.Equal(ResolvedActionTarget.ForObjectId(Ally), legacyHost.RequestTarget);
    }

    [Fact]
    public void ComboFinisherLagReservesSlotForDeathRattleUntilConfirmed()
    {
        var scheduler = Schedule();
        var host = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var finisherRotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(ViperActions.FlankstingStrike.CanonicalId, ActionLane.Gcd))]);
        // Finisher GCD lands; gauge.SerpentCombo has not yet updated to DeathRattle.
        Execute(scheduler, host, State(100, gcd: 0, cycle: 1), finisherRotation);
        Assert.Equal(ViperActions.FlankstingStrike.CanonicalId, Assert.Single(scheduler.Attempts).ActualId);
        var finisherConfirm = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.FlankstingStrike.CanonicalId, 150, 1, 1);
        Execute(scheduler, host, State(150, gcd: 1_100, maxWeaves: 1, cycle: 2), new WaitOnlyRotation(), events: [finisherConfirm]);
        Assert.Equal(1, host.Requests);
        Assert.NotNull(scheduler.PendingScheduledMobility);

        // Once DeathRattle is confirmed in this cycle, a remaining free weave slot allows Slither.
        Execute(scheduler, host, State(180, gcd: 1_900, maxWeaves: 2, cycle: 2), new TestRotation(Intent(DeathRattle)));
        Assert.Equal(DeathRattle, scheduler.Attempts[^1].ActualId);
        var rattleConfirm = new CombatEvent(CombatEventKind.ActionEffect, 7, DeathRattle, 220, 1, 2);
        Execute(scheduler, host, State(220, gcd: 1_100, maxWeaves: 2, cycle: 2), new WaitOnlyRotation(), events: [rattleConfirm]);
        Assert.Equal(3, host.Requests);
        Assert.Equal(Slither, scheduler.Attempts[^1].ActualId);
        Assert.Equal(ResolvedActionTarget.ForObjectId(Ally), host.RequestTarget);
    }

    [Fact]
    public void ManualGenerationAfterAutoReawakenOrPriorRangedGcdKeepsTributeProtection()
    {
        // Auto casts Reawaken, then player manually presses FirstGeneration (tribute drops to 4, Legacy not yet reported).
        var reawakenScheduler = Schedule(earliestMs: 2_400, deadlineMs: 3_000);
        var reawakenHost = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var reawakenRotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(ViperActions.Reawaken.CanonicalId, ActionLane.Gcd))]);
        Execute(reawakenScheduler, reawakenHost, State(100, gcd: 0, cycle: 1), reawakenRotation);
        Assert.Equal(ViperActions.Reawaken.CanonicalId, Assert.Single(reawakenScheduler.Attempts).ActualId);
        var reawakenConfirm = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.Reawaken.CanonicalId, 200, 1, 1);
        Execute(reawakenScheduler, reawakenHost, State(200, gcd: 2_000, duration: 2_200, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation(), tribute: 5, status: ViperJobFacts.ReawakenedStatus, events: [reawakenConfirm]);
        // Manual FirstGeneration starts a new 2.0s GCD with 1370ms remaining; Slither must NOT steal FirstLegacy's weave slot.
        Execute(reawakenScheduler, reawakenHost, State(2_450, gcd: 1_370, duration: 2_000, maxWeaves: 1, cycle: 3),
            new WaitOnlyRotation(), tribute: 4, status: ViperJobFacts.ReawakenedStatus);
        Assert.Equal(1, reawakenHost.Requests);
        Assert.NotNull(reawakenScheduler.PendingScheduledMobility);

        // Even if the previous automated GCD was Writhing Snap, a manual Generation in the next cycle must keep tribute protection.
        var snapScheduler = Schedule(earliestMs: 2_700, deadlineMs: 3_200);
        var snapHost = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var snapRotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(ViperActions.WrithingSnap.CanonicalId, ActionLane.Gcd))]);
        Execute(snapScheduler, snapHost, State(100, gcd: 0, cycle: 1), snapRotation,
            tribute: 3, status: ViperJobFacts.ReawakenedStatus);
        var snapConfirm = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.WrithingSnap.CanonicalId, 150, 1, 1);
        Execute(snapScheduler, snapHost, State(150, gcd: 2_450, duration: 2_500, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation(), tribute: 3, status: ViperJobFacts.ReawakenedStatus, events: [snapConfirm]);
        // Next cycle: player manually casts SecondGeneration (tribute drops to 2); stale Writhing Snap must NOT bypass tribute protection.
        Execute(snapScheduler, snapHost, State(2_750, gcd: 1_370, duration: 2_000, maxWeaves: 1, cycle: 3),
            new WaitOnlyRotation(), tribute: 2, status: ViperJobFacts.ReawakenedStatus);
        Assert.Equal(1, snapHost.Requests);
        Assert.NotNull(snapScheduler.PendingScheduledMobility);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(750)]
    [InlineData(751)]
    [InlineData(977)]
    public void LongQueuedFinisherKeepsDeathRattleProtectionUsingEffectiveTime(int submitToCycleStartMs)
    {
        var submitAt = 100L;
        var cycleStartAt = submitAt + submitToCycleStartMs;
        var effectAt = cycleStartAt + 80L;
        var evalAt = effectAt + 20L;
        var scheduler = Schedule(earliestMs: cycleStartAt, deadlineMs: cycleStartAt + 1_000L);
        var host = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var finisherRotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd)],
            [ResolverResult.Execute(Intent(ViperActions.FlanksbaneFang.CanonicalId, ActionLane.Gcd))]);

        Execute(scheduler, host, State(submitAt, gcd: 0, cycle: 1), finisherRotation);
        Assert.Equal(ViperActions.FlanksbaneFang.CanonicalId, Assert.Single(scheduler.Attempts).ActualId);

        // ActionEffect lands after a long queue delay (e.g. 977ms due to an intervening mobility lock); gauge still lags.
        var confirm = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.FlanksbaneFang.CanonicalId, effectAt, 1, 1);
        Execute(scheduler, host, State(effectAt, gcd: 1_920, duration: 2_000, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation(), events: [confirm]);
        Execute(scheduler, host, State(evalAt, gcd: 1_900, duration: 2_000, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation());
        Assert.Equal(1, host.Requests);
        Assert.NotNull(scheduler.PendingScheduledMobility);
    }

    [Fact]
    public void ManualViperActionEffectsDriveFollowupReservationAndRelease()
    {
        // 1. Manual Writhing Snap (34632) during Reawaken does not grant Legacy; Slither must not be falsely blocked.
        var manualSnapScheduler = Schedule(earliestMs: 200, deadlineMs: 1_000);
        var manualSnapHost = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var manualSnap = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.WrithingSnap.CanonicalId, 250, 1, 1);
        Execute(manualSnapScheduler, manualSnapHost, State(250, gcd: 1_950, duration: 2_000, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation(), tribute: 3, status: ViperJobFacts.ReawakenedStatus, events: [manualSnap]);
        Assert.Equal(1, manualSnapHost.Requests);
        Assert.Equal(Slither, Assert.Single(manualSnapScheduler.Attempts).ActualId);
        Assert.Equal(ResolvedActionTarget.ForObjectId(Ally), manualSnapHost.RequestTarget);

        // 2. Manual combo finisher (34610) reserves Death Rattle until manual Death Rattle (34634) confirms.
        var manualFinisherScheduler = Schedule(earliestMs: 200, deadlineMs: 1_000);
        var manualFinisherHost = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var manualFinisher = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.FlankstingStrike.CanonicalId, 250, 1, 1);
        Execute(manualFinisherScheduler, manualFinisherHost, State(250, gcd: 1_950, duration: 2_000, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation(), events: [manualFinisher]);
        Assert.Equal(0, manualFinisherHost.Requests);
        Assert.NotNull(manualFinisherScheduler.PendingScheduledMobility);

        var manualRattle = new CombatEvent(CombatEventKind.ActionEffect, 7, DeathRattle, 320, 1, 2);
        Execute(manualFinisherScheduler, manualFinisherHost, State(320, gcd: 1_880, duration: 2_000, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation(), events: [manualRattle]);
        Assert.Equal(1, manualFinisherHost.Requests);
        Assert.Equal(Slither, Assert.Single(manualFinisherScheduler.Attempts).ActualId);

        // 3. Manual FirstGeneration after a prior-cycle manual Writhing Snap must still keep Legacy protection.
        var seqScheduler = Schedule(earliestMs: 2_500, deadlineMs: 3_500);
        var seqHost = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var priorSnap = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.WrithingSnap.CanonicalId, 250, 1, 1);
        Execute(seqScheduler, seqHost, State(250, gcd: 2_450, duration: 2_500, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation(), tribute: 3, status: ViperJobFacts.ReawakenedStatus, events: [priorSnap]);
        var manualGen = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.FirstGeneration.CanonicalId, 2_800, 1, 2);
        Execute(seqScheduler, seqHost, State(2_800, gcd: 1_950, duration: 2_000, maxWeaves: 1, cycle: 3),
            new WaitOnlyRotation(), tribute: 2, status: ViperJobFacts.ReawakenedStatus, events: [manualGen]);
        Assert.Equal(0, seqHost.Requests);
        Assert.NotNull(seqScheduler.PendingScheduledMobility);

        // 4. A late-woven FirstLegacy from the previous cycle must not suppress SecondLegacy protection at the start of the next cycle.
        var lateWeaveScheduler = Schedule(earliestMs: 2_000, deadlineMs: 3_000);
        var lateWeaveHost = new Host { Target = ResolvedActionTarget.ForObjectId(Enemy) };
        var firstGenEffect = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.FirstGeneration.CanonicalId, 150, 1, 1);
        Execute(lateWeaveScheduler, lateWeaveHost, State(150, gcd: 1_950, duration: 2_000, maxWeaves: 1, cycle: 1),
            new WaitOnlyRotation(), tribute: 4, status: ViperJobFacts.ReawakenedStatus, events: [firstGenEffect]);
        var lateLegacyEffect = new CombatEvent(CombatEventKind.ActionEffect, 7, ViperActions.FirstLegacy.CanonicalId, 1_950, 1, 2);
        Execute(lateWeaveScheduler, lateWeaveHost, State(1_950, gcd: 150, duration: 2_000, maxWeaves: 1, cycle: 1),
            new WaitOnlyRotation(), tribute: 4, status: ViperJobFacts.ReawakenedStatus, events: [lateLegacyEffect]);
        Execute(lateWeaveScheduler, lateWeaveHost, State(2_120, gcd: 1_980, duration: 2_000, maxWeaves: 1, cycle: 2),
            new WaitOnlyRotation(), tribute: 3, status: ViperJobFacts.ReawakenedStatus);
        Assert.Equal(0, lateWeaveHost.Requests);
        Assert.NotNull(lateWeaveScheduler.PendingScheduledMobility);
    }

    [Theory]
    [InlineData(ViperJobFacts.HuntersVenomStatus, 75, false)]
    [InlineData(ViperJobFacts.SwiftskinsVenomStatus, 75, false)]
    [InlineData(ViperJobFacts.FellhuntersVenomStatus, 80, false)]
    [InlineData(ViperJobFacts.FellskinsVenomStatus, 80, false)]
    [InlineData(ViperJobFacts.PoisedForTwinfangStatus, 92, false)]
    [InlineData(ViperJobFacts.PoisedForTwinbloodStatus, 92, false)]
    [InlineData(ViperJobFacts.PoisedForTwinfangStatus, 91, true)]
    [InlineData(ViperJobFacts.HuntersInstinctStatus, 100, true)]
    public void TwinFollowupsReserveTheLastSlotButAnOrdinaryCoilDoesNot(uint status, byte level, bool fits)
    {
        var host = new Host();
        Execute(Schedule(), host, State(100), new WaitOnlyRotation(), level: level,
            dread: ViperDreadCombo.SwiftskinsCoil, status: status);
        Assert.Equal(fits ? 1 : 0, host.Requests);
    }

    [Theory]
    [InlineData(34636u, 34637u, true, false, 2, false)]
    [InlineData(34638u, 34639u, true, false, 2, false)]
    [InlineData(34638u, 34639u, true, false, 3, true)]
    [InlineData(34638u, 34639u, false, false, 2, true)]
    [InlineData(34638u, 34639u, true, true, 2, true)]
    [InlineData(34644u, 34645u, true, false, 2, false)]
    [InlineData(34645u, 0u, true, false, 2, true)]
    public void ReadyTwinsReserveSpaceBeforeTheStatusArrives(
        uint first, uint second, bool usable, bool aoeDisabled, int slots, bool fits)
    {
        var host = new Host();
        var twins = ViperActions.Catalog.Entries
            .Where(e => e.CanonicalId == first || second != 0 && e.CanonicalId == second)
            .Select(e => new ActionStateSnapshot(e.Key, Availability.Available, e.CanonicalId, e.CanonicalId, true, usable,
                0, 0, 1, 1, 0, 0, 600, null, 5f, e.TargetCompatibility))
            .ToArray();
        Execute(Schedule(), host, State(100, gcd: 2_180, maxWeaves: slots, allowTriple: true),
            new WaitOnlyRotation(), actions: twins, aoeDisabled: aoeDisabled);
        Assert.Equal(fits ? 1 : 0, host.Requests);
    }

    [Theory]
    [InlineData(ViperJobFacts.HuntersVenomStatus, 2_000, 2, false)]
    [InlineData(ViperJobFacts.SwiftskinsVenomStatus, 2_180, 2, false)]
    [InlineData(ViperJobFacts.FellhuntersVenomStatus, 2_179, 3, false)]
    [InlineData(ViperJobFacts.FellskinsVenomStatus, 2_180, 3, true)]
    [InlineData(ViperJobFacts.PoisedForTwinfangStatus, 2_000, 2, false)]
    [InlineData(ViperJobFacts.PoisedForTwinfangStatus, 2_180, 3, true)]
    [InlineData(ViperJobFacts.PoisedForTwinbloodStatus, 1_579, 2, false)]
    [InlineData(ViperJobFacts.PoisedForTwinbloodStatus, 1_580, 2, true)]
    public void AllyDashLeavesTimeAndSlotsForEveryRemainingTwin(uint status, int remaining, int slots, bool fits)
    {
        var host = new Host();
        Execute(Schedule(), host, State(100, gcd: remaining, maxWeaves: slots, allowTriple: true),
            new WaitOnlyRotation(), status: status);
        Assert.Equal(fits ? 1 : 0, host.Requests);
    }

    [Theory]
    [InlineData(34636u, ViperJobFacts.SwiftskinsVenomStatus, 1, true)]
    [InlineData(34637u, ViperJobFacts.HuntersVenomStatus, 1, true)]
    [InlineData(34638u, ViperJobFacts.FellskinsVenomStatus, 1, true)]
    [InlineData(34639u, ViperJobFacts.FellhuntersVenomStatus, 1, true)]
    [InlineData(34636u, ViperJobFacts.HuntersVenomStatus, 1, false)]
    [InlineData(34636u, ViperJobFacts.FellskinsVenomStatus, 1, false)]
    [InlineData(34636u, ViperJobFacts.SwiftskinsVenomStatus, 2, false)]
    [InlineData(7546u, ViperJobFacts.SwiftskinsVenomStatus, 1, false)]
    public void OnlyTheMatchingConfirmedTwinInThisCycleProvesOneWeaveRemains(
        uint firstAction, uint status, int cycle, bool fits)
    {
        var scheduler = Schedule();
        var host = new Host();
        Execute(scheduler, host, State(100, gcd: 2_300), new TestRotation(Intent(firstAction)));
        var effect = new CombatEvent(CombatEventKind.ActionEffect, 7, firstAction, 200, 1, 1);
        Execute(scheduler, host, State(200, gcd: 1_580, maxWeaves: 3, allowTriple: true, cycle: cycle),
            new WaitOnlyRotation(), status: status, events: [effect]);
        Assert.Equal(ActionAttemptState.Confirmed, scheduler.Attempts[0].State);
        Assert.Equal(fits ? 2 : 1, host.Requests);
        if (fits)
            Assert.Equal(ResolvedActionTarget.ForObjectId(Ally), host.RequestTarget);
    }

    [Fact]
    public void AStoppedOrMissingRotationAndAWaitingPlanDoNotOfferFreeWeaves()
    {
        var scheduler = Schedule();
        var host = new Host();
        Execute(scheduler, host, State(100), null);
        Execute(scheduler, host, State(110), new TriggerPlanRotation(ResolverResult.StopForFrame));
        RegisterPlan(scheduler, "opener", "wait");
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("opener", "test")));
        Execute(scheduler, host, State(120), new WaitOnlyRotation());
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExpiredOrWithdrawnDashDoesNotFireInALaterSlot(bool cancel)
    {
        var scheduler = Schedule();
        var host = new Host();
        var rotation = new WaitOnlyRotation();
        Execute(scheduler, host, State(100, animationLock: 50), rotation);
        if (cancel)
            Assert.True(scheduler.CancelScheduledMobilityAction());
        Execute(scheduler, host, State(cancel ? 200 : 501), rotation);
        Assert.Null(scheduler.PendingScheduledMobility);
        Assert.Empty(scheduler.Attempts);
    }

    private static CombatScheduler Schedule(bool freeWeave = true, bool survival = false, uint charges = 2, float cooldown = 0,
        long earliestMs = 100, long deadlineMs = 500)
    {
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) or nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.CurrentCharges) => charges,
            nameof(IMemApiAction.GetCooldownMs) => cooldown,
            nameof(IMemApiAction.IsActionOffCooldown) => cooldown <= 0,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var scheduler = new CombatScheduler(diagnosticsEnabled: false, actions);
        var request = new MobilityScheduleRequest(Slither, MobilityTier.Tier0PureUtility, MobilityUsageFlags.Evade,
            MobilityExecutionPolicy.Conservative, earliestMs, earliestMs, deadlineMs, Ally, IsSurvivalMandatory: survival, AnimationLockMs: 800)
        {
            RequiresFreeWeave = freeWeave
        };
        Assert.True(scheduler.RequestMobilityActionScheduled(in request).Succeeded);
        return scheduler;
    }

    private static void Execute(CombatScheduler scheduler, Host host, ExecutionHostState state, IRotationCallbackHost? rotation,
        byte level = 100, byte tribute = 0, ViperSerpentCombo serpent = ViperSerpentCombo.None,
        ViperDreadCombo dread = ViperDreadCombo.None, uint status = 0, IReadOnlyList<CombatEvent>? events = null,
        ActionStateSnapshot[]? actions = null, bool aoeDisabled = false)
    {
        WithFrame(frame => scheduler.ExecuteFrame(frame with
        {
            Player = frame.Player with { JobId = JobId.Viper, InCombat = true, Level = level },
            JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null) { Viper = new(1, 10, tribute, dread, serpent) },
            Statuses = status == 0 ? default : new[] { new StatusSnapshot(7, status, 7, 20_000, 1) },
            StatusIndex = default,
            ActionStates = actions ?? frame.ActionStates,
            AoeDisabled = aoeDisabled,
            Encounter = frame.Encounter with { InCombat = true },
            CurrentTarget = new(Enemy),
            Entities = new[] { CombatRoutineServiceFixture.Friendly(Ally, 0), CombatRoutineServiceFixture.Enemy(Enemy, 100) }
        }, state, host, rotation, true, false), events, state.NowMs);
    }
}
