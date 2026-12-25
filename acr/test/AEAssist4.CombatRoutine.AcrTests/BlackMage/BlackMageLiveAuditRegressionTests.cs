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
/// 黑魔法师 T1200 实战日志回归测试：覆盖火中防误切冰、魔纹搬迁织入与防空放、
/// 冰末火苗星灵移位、移动绝望后三连耀星进冰、无团辅单人通晓预留、三连防溢出与连断读条应急瞬发。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BlackMageLiveAuditRegressionTests
{
    private const string PackageFolder = "BlackMageAI";
    private const string PackageAssembly = "BlackMageAI.dll";
    private const ulong BossId = 10;

    [Fact]
    public void NarrowWorldMaxCastTimeMidFire_NeverAbortsAstralFireIntoBlizzardIIIOrTranspose()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var policy = blm.CreatePolicy();

            // AF3, 6000 MP, 3 Astral Soul, no Paradox, MaxCastTimeMs=1800ms sits between AF3 B3 (1680ms) and Fire IV (1922ms).
            var midFireGauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 0,
                AstralSoulStacks: 3,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);

            ActionStateSnapshot LiveCastTimes(ActionStateSnapshot state) =>
                state.ActionKey == BlackMageActions.BlizzardIII.Key
                    ? state with { CastTimeMs = 1_680 }
                    : state.ActionKey == BlackMageActions.FireIV.Key || state.ActionKey == BlackMageActions.FlareStar.Key
                        ? state with { CastTimeMs = 1_922 }
                        : MarkInstantsZeroCast(state);

            var hints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                MaxCastTimeMs = 1_800,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.TurretHold,
                },
            };

            var frame = BuildFrame(
                midFireGauge, mp: 6_000, moving: false, statuses: [],
                worldHints: hints, canSubmitOgcd: true, actionOverride: LiveCastTimes);
            blm.InvokeObserve(policy, frame);

            var ogcd = blm.InvokeOgcd(policy, frame);
            Assert.NotEqual(BlackMageActions.Transpose.Key, ogcd.Intent.ActionKey);

            var gcd = blm.InvokeGcd(policy, frame);
            Assert.NotEqual(BlackMageActions.BlizzardIII.Key, gcd.Intent.ActionKey);

            // Also guard 6 Astral Soul (0 MP, Flare Star ready) against AF3 B3 half-cast fallthrough.
            var fullSoulGauge = midFireGauge with { AstralSoulStacks = 6 };
            var fullSoulFrame = BuildFrame(
                fullSoulGauge, mp: 0, moving: false, statuses: [],
                worldHints: hints, canSubmitOgcd: true,
                actionOverride: s => s.ActionKey == BlackMageActions.Manafont.Key
                    ? s with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 50_000 }
                    : LiveCastTimes(s));
            blm.InvokeObserve(policy, fullSoulFrame);
            Assert.NotEqual(BlackMageActions.Transpose.Key, blm.InvokeOgcd(policy, fullSoulFrame).Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.BlizzardIII.Key, blm.InvokeGcd(policy, fullSoulFrame).Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void DisplacedLeyLines_OpensEarlyParadoxWeaveSlotAndDefersPlacementBeforeImmediateMove()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();

            // 1. Displaced out of Ley Lines (737 without 738) in AF3 with Paradox available: SingleFire casts Paradox to open Retrace weave slot.
            var gauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 2,
                AstralSoulStacks: 2,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: true,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);
            var displacedHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasActiveStationAnchor,
                    Regime = CasterMovementRegime.TurretHold,
                    StationDisplacedDurationMs = 2_500,
                    ExpectedSafeDwellAtCurrentMs = 10_000,
                },
            };
            var displacedFrame = BuildFrame(
                gauge, mp: 8_000, moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 14_000, 0)],
                worldHints: displacedHints, canSubmitOgcd: false,
                actionOverride: state => state.ActionKey == BlackMageActions.Amplifier.Key
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                    : MarkInstantsZeroCast(state));
            var gcd = blm.InvokeGcd(blm.CreatePolicy(), displacedFrame);
            Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
            Assert.Equal(BlackMageActions.Paradox.Key, gcd.Intent.ActionKey);

            // 2. Immediate forced move (< 5s): LeyLinesRule defers placement even when Retrace is ready (not capping).
            var immediateMoveHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.TurretHold,
                    UpcomingMoveDeadlineMs = 3_800,
                },
            };
            var llFrame = BuildFrame(
                gauge with { IsParadoxActive = false }, mp: 8_000, moving: false, statuses: [],
                worldHints: immediateMoveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey == BlackMageActions.LeyLines.Key
                    ? state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 60_000 }
                    : state.ActionKey == BlackMageActions.Amplifier.Key || state.ActionKey == BlackMageActions.Triplecast.Key || state.ActionKey == BlackMageActions.Swiftcast.Key
                        ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                        : MarkInstantsZeroCast(state));
            var llOgcd = blm.InvokeOgcd(blm.CreatePolicy(), llFrame);
            Assert.NotEqual(BlackMageActions.LeyLines.Key, llOgcd.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void UmbralIceReadyWithFirestarterAfterHardcastB4_UsesFillerOrHoldsForTransposeInsteadOfUi3FireIII()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var uiReadyGauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 3,
                AstralFireStacks: 0,
                UmbralHearts: 3,
                AstralSoulStacks: 0,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: true,
                InAstralFire: false,
                IsEnochianActive: true);
            var f3pStatus = new[] { new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 20_000, 0) };

            // 1. No instant filler and CanSubmitOgcd == false: SingleIce holds GCD and IdleOgcd fires Transpose.
            var holdFrame = BuildFrame(
                uiReadyGauge, mp: 10_000, moving: false, statuses: f3pStatus,
                canSubmitOgcd: false, actionOverride: MarkInstantsZeroCast);
            var holdGcd = blm.InvokeGcd(blm.CreatePolicy(), holdFrame);
            Assert.Equal(ResolverOutcome.NoDecision, holdGcd.Outcome);
            var holdIdleOgcd = blm.InvokeIdleOgcd(blm.CreatePolicy(), holdFrame);
            Assert.Equal(ResolverOutcome.Execute, holdIdleOgcd.Outcome);
            Assert.Equal(BlackMageActions.Transpose.Key, holdIdleOgcd.Intent.ActionKey);
            Assert.True(holdIdleOgcd.Intent.AllowIdleOgcd);

            // 2. With 1 Polyglot available and CanSubmitOgcd == false: IdleOgcd MUST yield (NoDecision) so SingleIce spends Xenoglossy zero-clip before Transpose.
            var fillerFrame = BuildFrame(
                uiReadyGauge with { PolyglotStacks = 1 }, mp: 10_000, moving: false, statuses: f3pStatus,
                canSubmitOgcd: false, actionOverride: MarkInstantsZeroCast);
            var fillerIdleOgcd = blm.InvokeIdleOgcd(blm.CreatePolicy(), fillerFrame);
            Assert.Equal(ResolverOutcome.NoDecision, fillerIdleOgcd.Outcome);
            var fillerGcd = blm.InvokeGcd(blm.CreatePolicy(), fillerFrame);
            Assert.Equal(ResolverOutcome.Execute, fillerGcd.Outcome);
            Assert.Equal(BlackMageActions.Xenoglossy.Key, fillerGcd.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void PostDespairFullAstralSoulExit_WeavesTriplecastBeforeFlareStarForZeroClipUi1BlizzardIII()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();

            // After movement-swapped Despair -> AF3, 0 MP, 6 Astral Soul, Manafont on CD, CanSubmitOgcd == true.
            var gauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 0,
                AstralSoulStacks: 6,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);
            var frame = BuildFrame(
                gauge, mp: 0, moving: false, statuses: [], canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Manafont.Key
                        || k == BlackMageActions.LeyLines.Key
                        || k == BlackMageActions.Amplifier.Key
                        || k == BlackMageActions.Swiftcast.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 50_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 35_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            var ogcd = blm.InvokeOgcd(blm.CreatePolicy(), frame);
            Assert.Equal(ResolverOutcome.Execute, ogcd.Outcome);
            Assert.Equal(BlackMageActions.Triplecast.Key, ogcd.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void SoloNoDamageBuffLeyLines_KeepsOnePolyglotReserve_AndDumpsAtLowUntimedBossHp()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var soloParty = new PartyMemberSnapshot[]
            {
                new(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false),
            };
            var gauge1 = new BlackMageGauge(
                PolyglotStacks: 1,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 2,
                AstralSoulStacks: 2,
                EnochianRemainingMs: 20_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);

            // 1. Solo non-HighEnd boss under Ley Lines (pure haste, no raid buff/potion) holds the last 1 Polyglot stack.
            var midHpFrame = BuildFrame(
                gauge1, mp: 8_000, moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 18_000, 0)],
                bossHpPercent: 50, party: soloParty, isHighEndDuty: false, actionOverride: MarkInstantsZeroCast);
            var midHpGcd = blm.InvokeGcd(blm.CreatePolicy(), midHpFrame);
            Assert.Equal(ResolverOutcome.Execute, midHpGcd.Outcome);
            Assert.Equal(BlackMageActions.FireIV.Key, midHpGcd.Intent.ActionKey);

            // 2. Same boss at <= 3% HP dumps the final Polyglot stack before boss dies.
            var lowHpFrame = BuildFrame(
                gauge1, mp: 8_000, moving: false,
                statuses: [],
                bossHpPercent: 2, party: soloParty, isHighEndDuty: false, actionOverride: MarkInstantsZeroCast);
            var lowHpGcd = blm.InvokeGcd(blm.CreatePolicy(), lowHpFrame);
            Assert.Equal(ResolverOutcome.Execute, lowHpGcd.Outcome);
            Assert.Equal(BlackMageActions.Xenoglossy.Key, lowHpGcd.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void TriplecastOvercap_NotBlockedBySlidecastRatchet_AndRepeatedCastCancelsTriggerInstantPivot()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var gauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 2,
                AstralSoulStacks: 2,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);

            // 1. Triplecast at 2/2 charges (willCap == true) fires even when SlidecastRatchet covers a non-urgent micro-move.
            var ratchetHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.SlidecastRatchet,
                    RequiredMoveDistanceYalms = 1.5f,
                },
            };
            var capFrame = BuildFrame(
                gauge, mp: 8_000, moving: false, statuses: [],
                worldHints: ratchetHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.LeyLines.Key || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 },
                    _ => MarkInstantsZeroCast(state),
                });
            var capOgcd = blm.InvokeOgcd(blm.CreatePolicy(), capFrame);
            Assert.Equal(ResolverOutcome.Execute, capOgcd.Outcome);
            Assert.Equal(BlackMageActions.Triplecast.Key, capOgcd.Intent.ActionKey);

            // 2. Two consecutive hardcast Fire IV cancellations trigger repeat-cancel reflex -> pivots to instant / Swiftcast instead of looping Fire IV.
            var policy = blm.CreatePolicy();
            var cancel1 = new ExecutionHistoryEntry(
                Sequence: 10,
                AttemptId: new AttemptId(1, 10),
                RequestId: null,
                ActionKey: BlackMageActions.FireIV.Key,
                ActualId: BlackMageActions.FireIV.CanonicalId,
                ActorObjectId: 1,
                TargetObjectId: BossId,
                TargetLocationYalms: null,
                OccurredAtMs: 4_700,
                State: ExecutionHistoryState.Cancelled,
                Evidence: ExecutionEvidenceKind.HostCancellation);
            var cancel2 = new ExecutionHistoryEntry(
                Sequence: 11,
                AttemptId: new AttemptId(1, 11),
                RequestId: null,
                ActionKey: BlackMageActions.FireIV.Key,
                ActualId: BlackMageActions.FireIV.CanonicalId,
                ActorObjectId: 1,
                TargetObjectId: BossId,
                TargetLocationYalms: null,
                OccurredAtMs: 5_000,
                State: ExecutionHistoryState.Cancelled,
                Evidence: ExecutionEvidenceKind.HostCancellation);
            var cancelFrame = BuildFrame(
                gauge with { PolyglotStacks = 1 }, mp: 8_000, moving: false, statuses: [],
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast) with
            {
                ExecutionHistory = new ExecutionHistory(new[] { cancel1, cancel2 }),
            };
            blm.InvokeObserve(policy, cancelFrame);

            var pivotGcd = blm.InvokeGcd(policy, cancelFrame);
            Assert.Equal(ResolverOutcome.Execute, pivotGcd.Outcome);
            Assert.Equal(BlackMageActions.Xenoglossy.Key, pivotGcd.Intent.ActionKey);

            // Without Polyglot/Paradox, repeat-cancel reflex triggers Swiftcast/Triplecast with AllowIdleOgcd.
            var noInstantCancelFrame = BuildFrame(
                gauge, mp: 8_000, moving: false, statuses: [],
                canSubmitOgcd: false,
                actionOverride: state => state.ActionKey == BlackMageActions.LeyLines.Key || state.ActionKey == BlackMageActions.Amplifier.Key
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                    : MarkInstantsZeroCast(state)) with
            {
                ExecutionHistory = new ExecutionHistory(new[] { cancel1, cancel2 }),
            };
            var pivotOgcd = blm.InvokeOgcd(policy, noInstantCancelFrame);
            Assert.Equal(ResolverOutcome.Execute, pivotOgcd.Outcome);
            Assert.True(pivotOgcd.Intent.ActionKey == BlackMageActions.Swiftcast.Key
                || pivotOgcd.Intent.ActionKey == BlackMageActions.Triplecast.Key);
            Assert.True(pivotOgcd.Intent.AllowIdleOgcd);

            // 3. Single cancel emitted in BOTH Events (CastCancelled) and ExecutionHistory (Cancelled) must NOT double-count into reflex.
            var singlePolicy = blm.CreatePolicy();
            var completeLoss = new EventLoss(EventLossKind.Complete, null);
            var singleCancelEvent = new CombatEvent(
                Kind: CombatEventKind.CastCancelled,
                ActorObjectId: 1,
                ActionId: BlackMageActions.FireIV.CanonicalId,
                ObservedAtMs: 5_000,
                SourceOrdinal: 0,
                SourceSequence: 42,
                TargetObjectId: BossId,
                ErrorCode: ErrorCode.None);
            var singleCancelFrame = BuildFrame(
                gauge with { PolyglotStacks = 1 }, mp: 8_000, moving: false, statuses: [],
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast) with
            {
                Events = new CombatEventBatch(4_900, 5_000, completeLoss, new[] { singleCancelEvent }),
                ExecutionHistory = new ExecutionHistory(new[] { cancel2 }),
            };
            blm.InvokeObserve(singlePolicy, singleCancelFrame);
            var singleGcd = blm.InvokeGcd(singlePolicy, singleCancelFrame);
            Assert.Equal(ResolverOutcome.Execute, singleGcd.Outcome);
            Assert.Equal(BlackMageActions.FireIV.Key, singleGcd.Intent.ActionKey);

            // 4. Non-GCD ActionEffect (e.g. auto-attack 7 / Sprint 3) does NOT clear an active repeat-cancel reflex, while a completed BLM GCD spell DOES clear it.
            var sprintEffect = new CombatEvent(
                Kind: CombatEventKind.ActionEffect,
                ActorObjectId: 1,
                ActionId: 3,
                ObservedAtMs: 5_100,
                SourceOrdinal: 0,
                SourceSequence: 43,
                TargetObjectId: 1,
                ErrorCode: ErrorCode.None);
            var afterSprintFrame = BuildFrame(
                gauge with { PolyglotStacks = 1 }, mp: 8_000, moving: false, statuses: [],
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast) with
            {
                Header = cancelFrame.Header with { SampledAtMs = 5_100 },
                Events = new CombatEventBatch(5_000, 5_100, completeLoss, new[] { sprintEffect }),
            };
            blm.InvokeObserve(policy, afterSprintFrame);
            Assert.Equal(BlackMageActions.Xenoglossy.Key, blm.InvokeGcd(policy, afterSprintFrame).Intent.ActionKey);

            var xenoEffect = sprintEffect with { ActionId = BlackMageActions.Xenoglossy.CanonicalId, TargetObjectId = BossId, ObservedAtMs = 5_200, SourceSequence = 44 };
            var afterXenoFrame = afterSprintFrame with
            {
                Header = cancelFrame.Header with { SampledAtMs = 5_200 },
                Events = new CombatEventBatch(5_100, 5_200, completeLoss, new[] { xenoEffect }),
            };
            blm.InvokeObserve(policy, afterXenoFrame);
            Assert.Equal(BlackMageActions.FireIV.Key, blm.InvokeGcd(policy, afterXenoFrame).Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    private static ActionStateSnapshot MarkInstantsZeroCast(ActionStateSnapshot state) =>
        state with
        {
            CastTimeMs = state.ActionKey == BlackMageActions.Xenoglossy.Key
                || state.ActionKey == BlackMageActions.Foul.Key
                || state.ActionKey == BlackMageActions.Paradox.Key
                || state.ActionKey == BlackMageActions.Despair.Key
                || state.ActionKey == BlackMageActions.HighThunder.Key
                || state.ActionKey == BlackMageActions.HighThunderII.Key
                || state.ActionKey == BlackMageActions.UmbralSoul.Key
                || state.ActionKey == BlackMageActions.Scathe.Key
                    ? 0
                    : 2_000,
        };

    private static CombatFrame BuildFrame(
        BlackMageGauge gauge,
        uint mp,
        bool moving,
        StatusSnapshot[] statuses,
        WorldHints worldHints = default,
        bool canSubmitOgcd = true,
        long? gcdDurationMs = 2_500,
        int bossHpPercent = 100,
        PartyMemberSnapshot[]? party = null,
        bool isHighEndDuty = true,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: BossId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(BossId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, isHighEndDuty, false, 100);
        harness.Entities.Clear();
        var maxHp = 10_000_000u;
        var curHp = (uint)Math.Clamp((long)maxHp * bossHpPercent / 100L, 1L, maxHp);
        harness.Entities.Add(new EntitySnapshot(
            BossId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 0.5f, 0f,
            false, false, null, null, true, true, false, true, curHp, maxHp, 0, 0, null));
        harness.Statuses.Clear();
        harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        if (actionOverride is not null)
        {
            var arr = captured.ActionStates.ToArray();
            for (var i = 0; i < arr.Length; i++)
                arr[i] = actionOverride(arr[i]);
            captured = captured with { ActionStates = arr };
        }

        if (party is not null)
            captured = captured with { Party = party };

        return captured with
        {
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
        private readonly Type _tuningType;
        private readonly MethodInfo _observeMethod;
        private readonly MethodInfo _gcdMethod;
        private readonly MethodInfo _ogcdMethod;
        private readonly MethodInfo _idleOgcdMethod;
        private readonly MethodInfo _resetTuningMethod;

        public BlmReflectiveHandle(Assembly asm)
        {
            _policyType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMagePolicy", throwOnError: true)!;
            _tuningType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTuning", throwOnError: true)!;
            _observeMethod = _policyType.GetMethod("Observe", [typeof(ICombatFrame)])!;
            _gcdMethod = _policyType.GetMethod("Gcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _ogcdMethod = _policyType.GetMethod("Ogcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _idleOgcdMethod = _policyType.GetMethod("IdleOgcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _resetTuningMethod = _tuningType.GetMethod("ResetToDefault", BindingFlags.Public | BindingFlags.Static)!;
        }

        public object CreatePolicy(ICombatTimeline? timeline = null) =>
            Activator.CreateInstance(_policyType, [timeline])!;

        public void InvokeObserve(object policy, ICombatFrame frame) => _observeMethod.Invoke(policy, [frame]);

        public ResolverResult InvokeGcd(object policy, ICombatFrame frame) =>
            (ResolverResult)_gcdMethod.Invoke(policy, [frame, null])!;

        public ResolverResult InvokeOgcd(object policy, ICombatFrame frame) =>
            (ResolverResult)_ogcdMethod.Invoke(policy, [frame, null])!;

        public ResolverResult InvokeIdleOgcd(object policy, ICombatFrame frame) =>
            (ResolverResult)_idleOgcdMethod.Invoke(policy, [frame, null])!;

        public void ResetTuning() => _resetTuningMethod.Invoke(null, null);
    }
}
