using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Issue #330 黑魔法师魔纹步（7419）与以太步（155）手动离纹冷却、机制避险期抑制及主动移动保护行为回归测试。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class Issue330BlackMageMobilityTests
{
    private const string PackageFolder = "BlackMageAI";
    private const string PackageAssembly = "BlackMageAI.dll";
    private const ulong DummyId = 10;
    private const ulong AllyId = 200;

    [Fact]
    public void BetweenTheLines_SuppressedAfterManualExitFromLeyLines()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var policy = blm.CreatePolicy();
            var gauge = DefaultAfGauge();
            var safeTurretHints = SafeBtlHints();

            // 1. Player starts inside active Ley Lines (737 + 738).
            var insideFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses:
                [
                    new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 20_000, 0),
                    new StatusSnapshot(1, BlackMageJobFacts.CircleOfPowerStatus, 1, 20_000, 0),
                ],
                worldHints: safeTurretHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(policy, insideFrame);

            // 2. Player manually walks out of Ley Lines while host is NOT driving avoidance (F1 P4 08:13.191).
            var manualWalkOutFrame = BuildFrame(
                nowMs: 6_000,
                gauge: gauge,
                moving: true,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 19_000, 0)],
                worldHints: safeTurretHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(policy, manualWalkOutFrame);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(policy, manualWalkOutFrame).Intent.ActionKey);

            // 3. Player stops outside Ley Lines 930ms later (F1 P4 08:14.125): must stay suppressed during 4s cooldown.
            var stoppedOutsideFrame = BuildFrame(
                nowMs: 6_930,
                gauge: gauge,
                moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 18_070, 0)],
                worldHints: safeTurretHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(policy, stoppedOutsideFrame);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(policy, stoppedOutsideFrame).Intent.ActionKey);

            // 4. Player walks manually again outside Ley Lines (F1 P4 08:16.7 -> 08:17.628): refreshes suppression window.
            var secondWalkFrame = BuildFrame(
                nowMs: 8_500,
                gauge: gauge,
                moving: true,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 16_500, 0)],
                worldHints: safeTurretHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(policy, secondWalkFrame);

            var secondStopFrame = BuildFrame(
                nowMs: 9_430,
                gauge: gauge,
                moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_570, 0)],
                worldHints: safeTurretHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(policy, secondStopFrame);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(policy, secondStopFrame).Intent.ActionKey);

            // 5. After cooldown expires (> 8_500 + 4_000) and spot/anchor remain calm and safe, BTL is allowed again.
            var afterCooldownFrame = BuildFrame(
                nowMs: 12_600,
                gauge: gauge,
                moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 12_400, 0)],
                worldHints: safeTurretHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(policy, afterCooldownFrame);
            var allowedRes = blm.InvokeOgcd(policy, afterCooldownFrame);
            Assert.Equal(ResolverOutcome.Execute, allowedRes.Outcome);
            Assert.Equal(BlackMageActions.BetweenTheLines.Key, allowedRes.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void BetweenTheLines_SuppressedWhenRegimeNotTurretHoldOrMovingToSafety()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var gauge = DefaultAfGauge();
            var statuses = new[] { new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0) };
            var baseHints = SafeBtlHints();

            // 1. Sub-0.35y micro-adjustment in PlannedInstant/SlidecastRatchet (reproduces F1 #10111 dist=0.278) must NOT trigger BTL.
            foreach (var regime in new[] { CasterMovementRegime.PlannedInstant, CasterMovementRegime.SlidecastRatchet })
            {
                var microStepFrame = BuildFrame(
                    nowMs: 5_000,
                    gauge: gauge,
                    moving: false,
                    statuses: statuses,
                    worldHints: baseHints with
                    {
                        CasterMobility = baseHints.CasterMobility with
                        {
                            Regime = regime,
                            RequiredMoveDistanceYalms = 0.28f,
                        },
                    },
                    actionOverride: BlockHigherOgcds);
                var res = blm.InvokeOgcd(blm.CreatePolicy(), microStepFrame);
                Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, res.Intent.ActionKey);
            }

            // 2. Host HoldCasts (moving to safety / freezing) suppresses BTL even in TurretHold.
            var holdCastsFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses: statuses,
                worldHints: baseHints,
                holdCasts: true,
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(blm.CreatePolicy(), holdCastsFrame).Intent.ActionKey);

            // 3. Active chasing AoE / continuous sprint MovementPlan suppresses BTL.
            var chasingPlan = MovementPlanIntent.Create(
                nextUntargetableInMs: -1,
                nextUntargetableDurationMs: 0,
                horizonMs: 15_000,
                targetabilityFlags: TargetabilityFlags.HasValidTarget,
                intentFlags: MovementIntentFlags.IsAvailable,
                segments:
                [
                    new MovementSegment
                    {
                        StartEarliestMs = 500,
                        DeadlineMs = 1_500,
                        DistanceYalms = 12f,
                        MaxSingleStopMs = 0,
                        Probability = 1f,
                        Flags = MovementSegmentFlags.ContinuousRequired | MovementSegmentFlags.RequiresSprint,
                    },
                ]);
            var chasingFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses: statuses,
                worldHints: baseHints with { MovementPlan = chasingPlan },
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(blm.CreatePolicy(), chasingFrame).Intent.ActionKey);

            // 4. Imminent mandatory move / low target dwell / unsafe return path / special mode all suppress BTL.
            var lowDwellFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses: statuses,
                worldHints: baseHints with
                {
                    CasterMobility = baseHints.CasterMobility with { ExpectedSafeDwellAtTargetMs = 2_000 },
                },
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(blm.CreatePolicy(), lowDwellFrame).Intent.ActionKey);

            var imminentDeadlineFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses: statuses,
                worldHints: baseHints with
                {
                    CasterMobility = baseHints.CasterMobility with { UpcomingMoveDeadlineMs = 2_500 },
                },
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(blm.CreatePolicy(), imminentDeadlineFrame).Intent.ActionKey);

            var unsafeReturnPathFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses: statuses,
                worldHints: baseHints with
                {
                    CasterMobility = baseHints.CasterMobility with
                    {
                        Flags = CasterMobilityFlags.IsAvailable
                            | CasterMobilityFlags.HasActiveStationAnchor
                            | CasterMobilityFlags.IsStationAnchorCenterSafe,
                    },
                },
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(blm.CreatePolicy(), unsafeReturnPathFrame).Intent.ActionKey);

            var pyreticFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses: statuses,
                worldHints: baseHints with { ImminentSpecialMode = WorldSpecialMode.Pyretic },
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(blm.CreatePolicy(), pyreticFrame).Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void BetweenTheLines_AllowedAgainAfterNewLeyLinesOrReEntryOrExplicitLease()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var gauge = DefaultAfGauge();
            var safeHints = SafeBtlHints();

            // Helper: place policy into manual-exit suppression at t=6_000 (suppressed until t=10_000).
            object CreateSuppressedPolicy()
            {
                var p = blm.CreatePolicy();
                blm.InvokeObserve(p, BuildFrame(
                    nowMs: 5_000,
                    gauge: gauge,
                    moving: false,
                    statuses:
                    [
                        new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0),
                        new StatusSnapshot(1, BlackMageJobFacts.CircleOfPowerStatus, 1, 15_000, 0),
                    ],
                    worldHints: safeHints,
                    actionOverride: BlockHigherOgcds));
                blm.InvokeObserve(p, BuildFrame(
                    nowMs: 6_000,
                    gauge: gauge,
                    moving: true,
                    statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 14_000, 0)],
                    worldHints: safeHints,
                    actionOverride: BlockHigherOgcds));
                var suppressedFrame = BuildFrame(
                    nowMs: 6_500,
                    gauge: gauge,
                    moving: false,
                    statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 13_500, 0)],
                    worldHints: safeHints,
                    actionOverride: BlockHigherOgcds);
                blm.InvokeObserve(p, suppressedFrame);
                Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, blm.InvokeOgcd(p, suppressedFrame).Intent.ActionKey);
                return p;
            }

            // A. Re-entering Ley Lines clears manual-exit suppression; subsequent mechanic-driven displacement allows immediate BTL once safe.
            var reEntryPolicy = CreateSuppressedPolicy();
            blm.InvokeObserve(reEntryPolicy, BuildFrame(
                nowMs: 7_000,
                gauge: gauge,
                moving: false,
                statuses:
                [
                    new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 13_000, 0),
                    new StatusSnapshot(1, BlackMageJobFacts.CircleOfPowerStatus, 1, 13_000, 0),
                ],
                worldHints: safeHints,
                actionOverride: BlockHigherOgcds));
            blm.InvokeObserve(reEntryPolicy, BuildFrame(
                nowMs: 7_400,
                gauge: gauge,
                moving: true,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 12_600, 0)],
                worldHints: safeHints with
                {
                    CasterMobility = safeHints.CasterMobility with
                    {
                        Regime = CasterMovementRegime.PlannedInstant,
                        Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasActiveStationAnchor,
                    },
                },
                holdCasts: true,
                actionOverride: BlockHigherOgcds));
            var afterMechClearFrame = BuildFrame(
                nowMs: 7_900,
                gauge: gauge,
                moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 12_100, 0)],
                worldHints: safeHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(reEntryPolicy, afterMechClearFrame);
            var reEntryRes = blm.InvokeOgcd(reEntryPolicy, afterMechClearFrame);
            Assert.Equal(ResolverOutcome.Execute, reEntryRes.Outcome);
            Assert.Equal(BlackMageActions.BetweenTheLines.Key, reEntryRes.Intent.ActionKey);

            // B. Casting a brand-new Ley Lines (remaining duration jumps to 29.5s) clears suppression.
            var newLlPolicy = CreateSuppressedPolicy();
            var freshLlFrame = BuildFrame(
                nowMs: 7_000,
                gauge: gauge,
                moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 29_500, 0)],
                worldHints: safeHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(newLlPolicy, freshLlFrame);
            var freshLlRes = blm.InvokeOgcd(newLlPolicy, freshLlFrame);
            Assert.Equal(ResolverOutcome.Execute, freshLlRes.Outcome);
            Assert.Equal(BlackMageActions.BetweenTheLines.Key, freshLlRes.Intent.ActionKey);

            // C. Explicit host/timeline lease (RequestBtl) overrides manual-exit suppression.
            var leasePolicy = CreateSuppressedPolicy();
            blm.RequestBtl(leasePolicy, nowMs: 6_800, windowMs: 3_000);
            var leasedFrame = BuildFrame(
                nowMs: 7_000,
                gauge: gauge,
                moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 13_000, 0)],
                worldHints: safeHints,
                actionOverride: BlockHigherOgcds);
            blm.InvokeObserve(leasePolicy, leasedFrame);
            var leaseRes = blm.InvokeOgcd(leasePolicy, leasedFrame);
            Assert.Equal(ResolverOutcome.Execute, leaseRes.Outcome);
            Assert.Equal(BlackMageActions.BetweenTheLines.Key, leaseRes.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void AetherialManipulation_SuppressedDuringActiveManualMove()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var gauge = DefaultAfGauge() with { PolyglotStacks = 0 };
            var amHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.IsTeleportLandingSafe,
                    Regime = CasterMovementRegime.PlannedInstant,
                    RecommendedTeleportAllyObjectId = AllyId,
                    RequiredMoveDistanceYalms = 14.0f,
                    TeleportGainYalms = 9.5f,
                    TimeUntilMandatoryMoveMs = 0,
                    RequiredMoveDurationMs = 2_300,
                },
            };

            // 1. Actively moving manually (moving == true) in default Auto mode -> AM suppressed.
            var movingAmFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: true,
                statuses: [],
                worldHints: amHints,
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, blm.InvokeOgcd(blm.CreatePolicy(), movingAmFrame).Intent.ActionKey);

            var approach = MovementPlanIntent.Create(-1, 0, 5_000, TargetabilityFlags.None,
                MovementIntentFlags.IsAvailable | MovementIntentFlags.IsAutoStackApproach, []);
            var stackWalk = BuildFrame(5_000, gauge, moving: true, statuses: [],
                worldHints: amHints with { MovementPlan = approach }, actionOverride: BlockHigherOgcds);
            var autoAm = blm.InvokeOgcd(blm.CreatePolicy(), stackWalk);
            Assert.Equal(BlackMageActions.AetherialManipulation.Key, autoAm.Intent.ActionKey);
            Assert.Equal(AllyId, autoAm.Intent.Target.Value);

            var unsafeWalk = BuildFrame(5_000, gauge, moving: true, statuses: [],
                worldHints: amHints with
                {
                    MovementPlan = approach,
                    CasterMobility = amHints.CasterMobility with { Flags = CasterMobilityFlags.IsAvailable }
                }, actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, blm.InvokeOgcd(blm.CreatePolicy(), unsafeWalk).Intent.ActionKey);

            // 2. Actively moving manually even in EmergencyBreak (e.g. manual chasing-AoE kite) -> AM suppressed in Auto mode.
            var movingEmergencyFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: true,
                statuses: [],
                worldHints: amHints with
                {
                    CasterMobility = amHints.CasterMobility with { Regime = CasterMovementRegime.EmergencyBreak },
                },
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, blm.InvokeOgcd(blm.CreatePolicy(), movingEmergencyFrame).Intent.ActionKey);

            // 3. Stationary (moving == false) with safe landing & ally recommendation -> AM executes targeting AllyId.
            var stationaryAmFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses: [],
                worldHints: amHints,
                actionOverride: BlockHigherOgcds);
            var stationaryRes = blm.InvokeOgcd(blm.CreatePolicy(), stationaryAmFrame);
            Assert.Equal(ResolverOutcome.Execute, stationaryRes.Outcome);
            Assert.Equal(BlackMageActions.AetherialManipulation.Key, stationaryRes.Intent.ActionKey);
            Assert.Equal(ActionTargetKind.ObjectId, stationaryRes.Intent.Target.Kind);
            Assert.Equal(AllyId, stationaryRes.Intent.Target.Value);

            // 4. Special mode (NoMovement / Pyretic / Freezing) suppresses AM even when stationary.
            var noMoveFrame = BuildFrame(
                nowMs: 5_000,
                gauge: gauge,
                moving: false,
                statuses: [],
                worldHints: amHints with { ImminentSpecialMode = WorldSpecialMode.NoMovement },
                actionOverride: BlockHigherOgcds);
            Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, blm.InvokeOgcd(blm.CreatePolicy(), noMoveFrame).Intent.ActionKey);

            // 5. Explicit Aggressive AM lease allows AM even while moving.
            var aggressivePolicy = blm.CreatePolicy();
            blm.SetAmPolicy(aggressivePolicy, nowMs: 5_000, modeName: "Aggressive", minDistanceYalms: 4.0f, durationMs: 10_000);
            var aggressiveRes = blm.InvokeOgcd(aggressivePolicy, movingAmFrame);
            Assert.Equal(ResolverOutcome.Execute, aggressiveRes.Outcome);
            Assert.Equal(BlackMageActions.AetherialManipulation.Key, aggressiveRes.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    private static BlackMageGauge DefaultAfGauge() => new(
        PolyglotStacks: 1,
        UmbralIceStacks: 0,
        AstralFireStacks: 3,
        UmbralHearts: 2,
        AstralSoulStacks: 2,
        EnochianRemainingMs: 15_000,
        IsParadoxActive: false,
        InUmbralIce: false,
        InAstralFire: true,
        IsEnochianActive: true);

    private static WorldHints SafeBtlHints() => new()
    {
        IsAvailable = true,
        IsPositionSafe = true,
        CasterMobility = new CasterMobilityHints
        {
            Flags = CasterMobilityFlags.IsAvailable
                | CasterMobilityFlags.HasActiveStationAnchor
                | CasterMobilityFlags.IsStationAnchorCenterSafe
                | CasterMobilityFlags.IsStationReturnPathSafe,
            Regime = CasterMovementRegime.TurretHold,
            ExpectedSafeDwellAtCurrentMs = 10_000,
            ExpectedSafeDwellAtTargetMs = 10_000,
        },
    };

    private static ActionStateSnapshot BlockHigherOgcds(ActionStateSnapshot state) =>
        state.ActionKey == BlackMageActions.Amplifier.Key
        || state.ActionKey == BlackMageActions.Triplecast.Key
        || state.ActionKey == BlackMageActions.Swiftcast.Key
        || state.ActionKey == BlackMageActions.LeyLines.Key
        || state.ActionKey == BlackMageActions.Manafont.Key
        || state.ActionKey == BlackMageActions.Transpose.Key
            ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
            : state;

    private static CombatFrame BuildFrame(
        long nowMs,
        BlackMageGauge gauge,
        bool moving,
        StatusSnapshot[] statuses,
        WorldHints worldHints = default,
        bool canSubmitOgcd = true,
        bool holdCasts = false,
        long? gcdDurationMs = 2_500,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, 8_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: DummyId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(DummyId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            DummyId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null));
        harness.Statuses.Clear();
        harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        if (actionOverride is not null)
        {
            var arr = captured.ActionStates.ToArray();
            for (var i = 0; i < arr.Length; i++)
                arr[i] = actionOverride(arr[i]);
            captured = captured with { ActionStates = arr };
        }

        return captured with
        {
            HoldCasts = holdCasts,
            WorldHints = worldHints,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: gcdDurationMs,
                GcdRemainingMs: 0,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: canSubmitOgcd ? 2 : 0,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: canSubmitOgcd ? 2 : 0,
                CanSubmitGcd: true,
                OgcdQueueOpen: canSubmitOgcd,
                CanSubmitOgcd: canSubmitOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false),
        };
    }

    private static BlmReflectiveHandle LoadBlackMageReflective()
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageAssembly);
        Assert.True(File.Exists(path), $"Built package assembly not found: {path}");
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        return new BlmReflectiveHandle(asm);
    }

    private sealed class BlmReflectiveHandle
    {
        private readonly Type _policyType;
        private readonly Type _amModeType;
        private readonly MethodInfo _observeMethod;
        private readonly MethodInfo _ogcdMethod;
        private readonly MethodInfo _resetTuningMethod;
        private readonly MethodInfo _requestBtlMethod;
        private readonly MethodInfo _setAmPolicyMethod;
        private readonly PropertyInfo _trackerProp;

        public BlmReflectiveHandle(Assembly asm)
        {
            _policyType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMagePolicy", throwOnError: true)!;
            var trackerType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTracker", throwOnError: true)!;
            var tuningType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTuning", throwOnError: true)!;
            _amModeType = asm.GetType("AEAssist.ACR.BlackMageAI.BlmAmMode", throwOnError: true)!;
            _observeMethod = _policyType.GetMethod("Observe", [typeof(ICombatFrame)])!;
            _ogcdMethod = _policyType.GetMethod("Ogcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _resetTuningMethod = tuningType.GetMethod("ResetToDefault", BindingFlags.Public | BindingFlags.Static)!;
            _requestBtlMethod = trackerType.GetMethod("RequestBtl", [typeof(long), typeof(long)])!;
            _setAmPolicyMethod = trackerType.GetMethod("SetAmPolicy", [typeof(long), _amModeType, typeof(float), typeof(long)])!;
            _trackerProp = _policyType.GetProperty("Tracker", BindingFlags.NonPublic | BindingFlags.Instance)!;
        }

        public object CreatePolicy(ICombatTimeline? timeline = null) =>
            Activator.CreateInstance(_policyType, [timeline])!;

        public void InvokeObserve(object policy, ICombatFrame frame) =>
            _observeMethod.Invoke(policy, [frame]);

        public ResolverResult InvokeOgcd(object policy, ICombatFrame frame) =>
            (ResolverResult)_ogcdMethod.Invoke(policy, [frame, null])!;

        public void RequestBtl(object policy, long nowMs, long windowMs) =>
            _requestBtlMethod.Invoke(_trackerProp.GetValue(policy)!, [nowMs, windowMs]);

        public void SetAmPolicy(object policy, long nowMs, string modeName, float minDistanceYalms, long durationMs) =>
            _setAmPolicyMethod.Invoke(
                _trackerProp.GetValue(policy)!,
                [nowMs, Enum.Parse(_amModeType, modeName, ignoreCase: true), minDistanceYalms, durationMs]);

        public void ResetTuning() => _resetTuningMethod.Invoke(null, null);
    }
}
