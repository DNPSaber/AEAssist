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
            Assert.True(holdIdleOgcd.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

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
            Assert.True(pivotOgcd.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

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

    [Fact]
    public void LiveMechanicsConservativeReserve_HoldsSwiftcastAndLastTriplecastCharge_AllowsCapSpendOnFireIVOnly()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var liveHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.TurretHold,
                },
            };

            // 1. Live non-dummy duty without stochastic prior/plan still activates Conservative reserve.
            var afFireTailGauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 0,
                AstralSoulStacks: 0,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);
            var iceEntryFrame = BuildFrame(
                afFireTailGauge, mp: 0, moving: false, statuses: [],
                worldHints: liveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Manafont.Key
                        || k == BlackMageActions.LeyLines.Key
                        || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 },
                    _ => MarkInstantsZeroCast(state),
                });
            var policy = blm.CreatePolicy();
            blm.InvokeObserve(policy, iceEntryFrame);
            var lease = blm.GetTurretLease(policy, iceEntryFrame);
            Assert.True(blm.GetBoolProp(lease, "ReserveBlocksGreedySwift"));
            Assert.True(blm.GetBoolProp(lease, "ReserveBlocksGreedyTriple"));

            // Stationary AF3 0-MP tail (next GCD = half-cast AF3 Blizzard III): MUST NOT burn Swiftcast or even 2/2 Triplecast.
            var tailOgcd = blm.InvokeOgcd(policy, iceEntryFrame);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, tailOgcd.Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.Triplecast.Key, tailOgcd.Intent.ActionKey);

            // 2. Stationary UI1 (next GCD = Blizzard III) with 1/2 Triplecast: MUST NOT burn Swiftcast or last Triplecast charge.
            var ui1Gauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 1,
                AstralFireStacks: 0,
                UmbralHearts: 0,
                AstralSoulStacks: 0,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: true,
                InAstralFire: false,
                IsEnochianActive: true);
            var ui1Frame = BuildFrame(
                ui1Gauge, mp: 0, moving: false, statuses: [],
                worldHints: liveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.LeyLines.Key || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 45_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            blm.InvokeObserve(policy, ui1Frame);
            var ui1Ogcd = blm.InvokeOgcd(policy, ui1Frame);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, ui1Ogcd.Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.Triplecast.Key, ui1Ogcd.Intent.ActionKey);

            // 3. Stationary AF3 Fire IV with 2/2 Triplecast (willCap): DOES fire Triplecast to prevent overcap.
            var afFireIvGauge = afFireTailGauge with { UmbralHearts = 2, AstralSoulStacks = 2 };
            var capFireIvFrame = BuildFrame(
                afFireIvGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: liveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.LeyLines.Key || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 },
                    _ => MarkInstantsZeroCast(state),
                });
            blm.InvokeObserve(policy, capFireIvFrame);
            var capFireIvOgcd = blm.InvokeOgcd(policy, capFireIvFrame);
            Assert.Equal(ResolverOutcome.Execute, capFireIvOgcd.Outcome);
            Assert.Equal(BlackMageActions.Triplecast.Key, capFireIvOgcd.Intent.ActionKey);

            // 4. Same AF3 Fire IV with only 1/2 Triplecast (not capping): holds last charge for mechanics.
            var oneChargeFrame = BuildFrame(
                afFireIvGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: liveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.LeyLines.Key || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 45_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            blm.InvokeObserve(policy, oneChargeFrame);
            var oneChargeOgcd = blm.InvokeOgcd(policy, oneChargeFrame);
            Assert.NotEqual(BlackMageActions.Triplecast.Key, oneChargeOgcd.Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, oneChargeOgcd.Intent.ActionKey);

            // 5. While actually moving (no instant GCD available): Swiftcast fires immediately.
            var movingFrame = BuildFrame(
                afFireIvGauge, mp: 8_000, moving: true, statuses: [],
                worldHints: liveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.LeyLines.Key || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            blm.InvokeObserve(policy, movingFrame);
            var movingOgcd = blm.InvokeOgcd(policy, movingFrame);
            Assert.Equal(ResolverOutcome.Execute, movingOgcd.Outcome);
            Assert.Equal(BlackMageActions.Swiftcast.Key, movingOgcd.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void PrecastInstantBeforeDespair_BlocksBeforeManafontMiniIceBeforeLeyLinesXenoDumpAndInLiveMechanics()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var preDespairGauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 0,
                AstralSoulStacks: 0,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);

            // A. Manafont coming up in 7s -> ShouldEnterBeforeManafontMiniIce skips Blizzard III, so MUST NOT precast Swiftcast.
            var miniIceFrame = BuildFrame(
                preDespairGauge with { PolyglotStacks = 1 }, mp: 800, moving: false, statuses: [],
                worldHints: default, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Manafont.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 7_000 },
                    var k when k == BlackMageActions.LeyLines.Key || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            var miniIceOgcd = blm.InvokeOgcd(blm.CreatePolicy(), miniIceFrame);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, miniIceOgcd.Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.Triplecast.Key, miniIceOgcd.Intent.ActionKey);

            // B. Ley Lines ready with Polyglot >= 2 (solo): Ley Lines will trigger multi-Xeno burst delaying B3 past Swiftcast's 10s duration.
            var llBurstFrame = BuildFrame(
                preDespairGauge with { PolyglotStacks = 2 }, mp: 800, moving: false, statuses: [],
                worldHints: default, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Manafont.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 100_000, CooldownRemainingMs = 60_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            var llBurstOgcd = blm.InvokeOgcd(blm.CreatePolicy(), llBurstFrame);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, llBurstOgcd.Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.Triplecast.Key, llBurstOgcd.Intent.ActionKey);

            // C. Live mechanics duty (CasterMobility.IsAvailable): never precast before Despair (prevents Sprint/AM stranding Swiftcast on half-cast AF3 B3).
            var liveHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.TurretHold,
                },
            };
            var livePreDespairFrame = BuildFrame(
                preDespairGauge, mp: 800, moving: false, statuses: [],
                worldHints: liveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Manafont.Key
                        || k == BlackMageActions.LeyLines.Key
                        || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            var livePreDespairOgcd = blm.InvokeOgcd(blm.CreatePolicy(), livePreDespairFrame);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, livePreDespairOgcd.Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.Triplecast.Key, livePreDespairOgcd.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void SwiftcastIceEntryToggle_AllowsLiveSwiftcastTransposeBlizzardIII_WhileRespectingExplicitReserve()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var liveHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.TurretHold,
                },
            };
            var afFireTailGauge = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 0,
                AstralSoulStacks: 0,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);
            var tailFrame = BuildFrame(
                afFireTailGauge, mp: 0, moving: false, statuses: [],
                worldHints: liveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Manafont.Key
                        || k == BlackMageActions.LeyLines.Key
                        || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            var enabledSettings = new Dictionary<string, SettingValue> { ["swiftcast-ice-entry"] = SettingValue.FromBool(true) };
            var enabledCtx = new ResolverContext(1, default, enabledSettings);
            var policy = blm.CreatePolicy();
            blm.InvokeObserve(policy, tailFrame);

            // Default (off): holds Swiftcast in live combat.
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, blm.InvokeOgcd(policy, tailFrame).Intent.ActionKey);

            // Toggle enabled: fires Swiftcast in AF3 0-MP weave window, then Transpose after Swiftcast lands.
            var swiftRes = blm.InvokeOgcdWithContext(policy, tailFrame, enabledCtx);
            Assert.Equal(ResolverOutcome.Execute, swiftRes.Outcome);
            Assert.Equal(BlackMageActions.Swiftcast.Key, swiftRes.Intent.ActionKey);

            var swiftActiveFrame = BuildFrame(
                afFireTailGauge, mp: 0, moving: false,
                statuses: [new StatusSnapshot(1, 167, 1, 10_000, 1)],
                worldHints: liveHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Manafont.Key
                        || k == BlackMageActions.LeyLines.Key
                        || k == BlackMageActions.Amplifier.Key
                        || k == BlackMageActions.Swiftcast.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 60_000, CooldownRemainingMs = 40_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            blm.InvokeObserve(policy, swiftActiveFrame);
            var transposeRes = blm.InvokeOgcdWithContext(policy, swiftActiveFrame, enabledCtx);
            Assert.Equal(ResolverOutcome.Execute, transposeRes.Outcome);
            Assert.Equal(BlackMageActions.Transpose.Key, transposeRes.Intent.ActionKey);

            // Explicit script reserve (ReserveMinInstants > 0): still respected even when toggle is on.
            blm.SetReserveInstants(policy, tailFrame.Header.SampledAtMs, 1, 20_000L, "Swift");
            blm.InvokeObserve(policy, tailFrame);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, blm.InvokeOgcdWithContext(policy, tailFrame, enabledCtx).Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void IdleOgcd_DoesNotDeadlockOnTransposeInstantFireIII_OrGetShadowedByWeaveOnlyRules()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();

            // A. T1295 01:07.6 deadlock: UI3 + 3 UH + 10k MP + !Firestarter + !Paradox + 1 Triplecast stack active + CanSubmitOgcd == false.
            var ui3ReadyGauge = new BlackMageGauge(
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
            var tripleStatus = new[] { new StatusSnapshot(1, BlackMageJobFacts.TriplecastStatus, 1, 10_000, 1) };
            var uiDeadlockFrame = BuildFrame(
                ui3ReadyGauge, mp: 10_000, moving: false, statuses: tripleStatus,
                canSubmitOgcd: false, actionOverride: MarkInstantsZeroCast);
            Assert.Equal(ResolverOutcome.NoDecision, blm.InvokeGcd(blm.CreatePolicy(), uiDeadlockFrame).Outcome);
            var idleTranspose = blm.InvokeIdleOgcd(blm.CreatePolicy(), uiDeadlockFrame);
            Assert.Equal(ResolverOutcome.Execute, idleTranspose.Outcome);
            Assert.Equal(BlackMageActions.Transpose.Key, idleTranspose.Intent.ActionKey);
            Assert.True(idleTranspose.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

            // B. Weave-only Amplifier/LeyLines ready above Swiftcast must NOT shadow moving Swiftcast during IdleOgcd.
            var afMovingGauge = new BlackMageGauge(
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
            var shadowedMoveFrame = BuildFrame(
                afMovingGauge, mp: 8_000, moving: true, statuses: [],
                canSubmitOgcd: false, actionOverride: MarkInstantsZeroCast);
            var idleSwift = blm.InvokeIdleOgcd(blm.CreatePolicy(), shadowedMoveFrame);
            Assert.Equal(ResolverOutcome.Execute, idleSwift.Outcome);
            Assert.Equal(BlackMageActions.Swiftcast.Key, idleSwift.Intent.ActionKey);
            Assert.True(idleSwift.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void LeyLinesAndRetrace_DeferOn8sForcedMove_AndAllowRetraceInSubDeadbandStationary()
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

            // A. T1295 LL #2 (00:29.760): UpcomingMoveDeadlineMs = 5_300ms (< 8_500ms), non-capping 1/2 LL with Retrace ready -> defers LL.
            var llMoveFrame = BuildFrame(
                gauge, mp: 8_000, moving: false, statuses: [],
                worldHints: new WorldHints
                {
                    IsAvailable = true,
                    IsPositionSafe = true,
                    CasterMobility = new CasterMobilityHints
                    {
                        Flags = CasterMobilityFlags.IsAvailable,
                        Regime = CasterMovementRegime.TurretHold,
                        UpcomingMoveDeadlineMs = 5_300,
                    },
                },
                canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.LeyLines.Key =>
                        state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 60_000 },
                    var k when k == BlackMageActions.Amplifier.Key
                        || k == BlackMageActions.Triplecast.Key
                        || k == BlackMageActions.Swiftcast.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            Assert.NotEqual(BlackMageActions.LeyLines.Key, blm.InvokeOgcd(blm.CreatePolicy(), llMoveFrame).Intent.ActionKey);

            // B. T1295 LL #3 (02:14.2): Displaced from LL, stopped inside 0.35y deadband (dist=0.25y, HoldCasts=false) with SlidecastRatchet -> Retrace fires!
            var subDeadbandHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasActiveStationAnchor,
                    Regime = CasterMovementRegime.SlidecastRatchet,
                    RequiredMoveDistanceYalms = 0.25f,
                    StationDisplacedDurationMs = 3_000,
                    ExpectedSafeDwellAtCurrentMs = 10_000,
                    ExpectedSafeDwellAtTargetMs = -1,
                },
            };
            var subDeadbandFrame = BuildFrame(
                gauge, mp: 8_000, moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 9_500, 0)],
                worldHints: subDeadbandHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey == BlackMageActions.Amplifier.Key
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                    : MarkInstantsZeroCast(state));
            var retraceRes = blm.InvokeOgcd(blm.CreatePolicy(), subDeadbandFrame);
            Assert.Equal(ResolverOutcome.Execute, retraceRes.Outcome);
            Assert.Equal(BlackMageActions.Retrace.Key, retraceRes.Intent.ActionKey);

            // Active SlidecastRatchet (dist=1.5y > 0.35y) still blocks Retrace.
            var stillMovingFrame = subDeadbandFrame with
            {
                WorldHints = subDeadbandHints with
                {
                    CasterMobility = subDeadbandHints.CasterMobility with { RequiredMoveDistanceYalms = 1.5f },
                },
            };
            Assert.NotEqual(BlackMageActions.Retrace.Key, blm.InvokeOgcd(blm.CreatePolicy(), stillMovingFrame).Intent.ActionKey);

            // C. Live Conservative opener (AS=0, AF3) with 1/2 Triplecast (not capping): LeyLines MUST NOT defer for held Triplecast.
            var liveTurretHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.TurretHold,
                },
            };
            var openerAfGauge = gauge with { AstralSoulStacks = 0, UmbralHearts = 3 };
            var openerOneChargeTripleFrame = BuildFrame(
                openerAfGauge, mp: 10_000, moving: false, statuses: [],
                worldHints: liveTurretHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 115_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 45_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            var openerLlPolicy = blm.CreatePolicy();
            blm.InvokeObserve(openerLlPolicy, openerOneChargeTripleFrame);
            var openerLlRes = blm.InvokeOgcd(openerLlPolicy, openerOneChargeTripleFrame);
            Assert.Equal(ResolverOutcome.Execute, openerLlRes.Outcome);
            Assert.Equal(BlackMageActions.LeyLines.Key, openerLlRes.Intent.ActionKey);

            // Same opener with 2/2 capping Triplecast: LeyLines defers so Triplecast fires first.
            var openerTwoChargeTripleFrame = BuildFrame(
                openerAfGauge, mp: 10_000, moving: false, statuses: [],
                worldHints: liveTurretHints, canSubmitOgcd: true,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 115_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 2, MaximumCharges = 2, NextChargeRemainingMs = 0 },
                    _ => MarkInstantsZeroCast(state),
                });
            var openerCapPolicy = blm.CreatePolicy();
            blm.InvokeObserve(openerCapPolicy, openerTwoChargeTripleFrame);
            var openerCapRes = blm.InvokeOgcd(openerCapPolicy, openerTwoChargeTripleFrame);
            Assert.Equal(ResolverOutcome.Execute, openerCapRes.Outcome);
            Assert.Equal(BlackMageActions.Triplecast.Key, openerCapRes.Intent.ActionKey);

            // D. Lv90 synced live Conservative duty: StarSpiritTriplecastSetup must NOT burn 1/2 Triplecast stationary before Despair.
            var lv90PreDespairGauge = gauge with { AstralSoulStacks = 0, UmbralHearts = 0 };
            var lv90LiveFrame = BuildFrame(
                lv90PreDespairGauge, mp: 1_200, moving: false, statuses: [],
                worldHints: liveTurretHints, canSubmitOgcd: true, level: 90,
                actionOverride: state => state.ActionKey switch
                {
                    var k when k == BlackMageActions.Manafont.Key
                        || k == BlackMageActions.LeyLines.Key
                        || k == BlackMageActions.Amplifier.Key =>
                        state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 },
                    var k when k == BlackMageActions.Triplecast.Key =>
                        state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 45_000 },
                    _ => MarkInstantsZeroCast(state),
                });
            var lv90Policy = blm.CreatePolicy();
            blm.InvokeObserve(lv90Policy, lv90LiveFrame);
            Assert.NotEqual(BlackMageActions.Triplecast.Key, blm.InvokeOgcd(lv90Policy, lv90LiveFrame).Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void IceExitWithoutFirestarter_ConfirmedResourcesTransposeCleanly_AndAmPlannedInstantRequiresDistanceAndSlack()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();

            // A. SingleIce during IceHeartsPending/IceMpPending: never prematurely Transposes;
            //    with GcdRemainingMs > 0 prefers lossless filler (expiring Thunderhead / surplus non-last Xeno) or waits (0ms loss) instead of pre-queuing UI3 Fire III;
            //    with GcdRemainingMs == 0 falls back to Fire III (zero deadlock).
            var confirmedUi3Gauge = new BlackMageGauge(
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
            var confirmedFrame = BuildFrame(
                confirmedUi3Gauge, mp: 10_000, moving: false, statuses: [],
                canSubmitOgcd: false, actionOverride: MarkInstantsZeroCast);
            Assert.Equal(ResolverOutcome.NoDecision, blm.InvokeGcd(blm.CreatePolicy(), confirmedFrame).Outcome);
            var transposeIdle = blm.InvokeIdleOgcd(blm.CreatePolicy(), confirmedFrame);
            Assert.Equal(ResolverOutcome.Execute, transposeIdle.Outcome);
            Assert.Equal(BlackMageActions.Transpose.Key, transposeIdle.Intent.ActionKey);
            Assert.True(transposeIdle.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

            var completeLoss = new EventLoss(EventLossKind.Complete, null);
            var b4Effect = new CombatEvent(
                Kind: CombatEventKind.ActionEffect,
                ActorObjectId: 1,
                ActionId: BlackMageActions.BlizzardIV.CanonicalId,
                ObservedAtMs: 5_000,
                SourceOrdinal: 0,
                SourceSequence: 100,
                TargetObjectId: BossId,
                ErrorCode: ErrorCode.None);

            // A1. Pending B4 + GcdRemainingMs = 350ms + no filler -> holds NoDecision (does NOT pre-queue 0.7x UI3 Fire III) and does NOT unconfirmed Transpose.
            var pendingWaitPolicy = blm.CreatePolicy();
            var unconfirmedWaitFrame = BuildFrame(
                confirmedUi3Gauge with { UmbralHearts = 0 }, mp: 200, moving: false, statuses: [],
                canSubmitOgcd: false, gcdRemainingMs: 350, actionOverride: MarkInstantsZeroCast) with
            {
                Events = new CombatEventBatch(4_900, 5_000, completeLoss, new[] { b4Effect }),
            };
            blm.InvokeObserve(pendingWaitPolicy, unconfirmedWaitFrame);
            Assert.Equal(ResolverOutcome.NoDecision, blm.InvokeGcd(pendingWaitPolicy, unconfirmedWaitFrame).Outcome);
            Assert.Equal(ResolverOutcome.NoDecision, blm.InvokeIdleOgcd(pendingWaitPolicy, unconfirmedWaitFrame).Outcome);

            // A2. Pending B4 + GcdRemainingMs = 350ms + Polyglot=2 (surplus non-last) -> fires Xenoglossy; Polyglot=1 (last) -> holds NoDecision.
            var pendingXenoPolicy = blm.CreatePolicy();
            var unconfirmedSurplusXenoFrame = BuildFrame(
                confirmedUi3Gauge with { UmbralHearts = 0, PolyglotStacks = 2 }, mp: 200, moving: false, statuses: [],
                canSubmitOgcd: false, gcdRemainingMs: 350, actionOverride: MarkInstantsZeroCast) with
            {
                Events = new CombatEventBatch(4_900, 5_000, completeLoss, new[] { b4Effect }),
            };
            blm.InvokeObserve(pendingXenoPolicy, unconfirmedSurplusXenoFrame);
            var surplusXenoRes = blm.InvokeGcd(pendingXenoPolicy, unconfirmedSurplusXenoFrame);
            Assert.Equal(ResolverOutcome.Execute, surplusXenoRes.Outcome);
            Assert.Equal(BlackMageActions.Xenoglossy.Key, surplusXenoRes.Intent.ActionKey);

            var pendingLastPolyPolicy = blm.CreatePolicy();
            var unconfirmedLastPolyFrame = BuildFrame(
                confirmedUi3Gauge with { UmbralHearts = 0, PolyglotStacks = 1 }, mp: 200, moving: false, statuses: [],
                canSubmitOgcd: false, gcdRemainingMs: 350, actionOverride: MarkInstantsZeroCast) with
            {
                Events = new CombatEventBatch(4_900, 5_000, completeLoss, new[] { b4Effect }),
            };
            blm.InvokeObserve(pendingLastPolyPolicy, unconfirmedLastPolyFrame);
            Assert.Equal(ResolverOutcome.NoDecision, blm.InvokeGcd(pendingLastPolyPolicy, unconfirmedLastPolyFrame).Outcome);

            // A3. Pending B4 + GcdRemainingMs = 350ms + expiring Thunderhead -> fires High Thunder.
            var pendingThPolicy = blm.CreatePolicy();
            var unconfirmedThFrame = BuildFrame(
                confirmedUi3Gauge with { UmbralHearts = 0 }, mp: 200, moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.ThunderheadStatus, 1, 20_000, 0)],
                canSubmitOgcd: false, gcdRemainingMs: 350, actionOverride: MarkInstantsZeroCast) with
            {
                Events = new CombatEventBatch(4_900, 5_000, completeLoss, new[] { b4Effect }),
            };
            blm.InvokeObserve(pendingThPolicy, unconfirmedThFrame);
            var pendingThRes = blm.InvokeGcd(pendingThPolicy, unconfirmedThFrame);
            Assert.Equal(ResolverOutcome.Execute, pendingThRes.Outcome);
            Assert.Equal(BlackMageActions.HighThunder.Key, pendingThRes.Intent.ActionKey);

            // A4. Pending B4 + GcdRemainingMs == 0 + no filler -> falls back to Fire III (zero deadlock).
            var pendingFallbackPolicy = blm.CreatePolicy();
            var unconfirmedFallbackFrame = BuildFrame(
                confirmedUi3Gauge with { UmbralHearts = 0 }, mp: 200, moving: false, statuses: [],
                canSubmitOgcd: false, gcdRemainingMs: 0, actionOverride: MarkInstantsZeroCast) with
            {
                Events = new CombatEventBatch(4_900, 5_000, completeLoss, new[] { b4Effect }),
            };
            blm.InvokeObserve(pendingFallbackPolicy, unconfirmedFallbackFrame);
            var fallbackRes = blm.InvokeGcd(pendingFallbackPolicy, unconfirmedFallbackFrame);
            Assert.Equal(ResolverOutcome.Execute, fallbackRes.Outcome);
            Assert.Equal(BlackMageActions.FireIII.Key, fallbackRes.Intent.ActionKey);

            // B. AetherialManipulationRule PlannedInstant with REAL live TimeUntilMandatoryMoveMs == 0 / -1 signals.
            const ulong allyId = 200;
            var afGauge = new BlackMageGauge(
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

            WorldHints AmHints(
                CasterMovementRegime regime,
                float reqDist,
                float gain,
                int mandatoryMs,
                int reqDurMs,
                MovementPlanIntent plan = default) => new()
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.IsTeleportLandingSafe,
                    Regime = regime,
                    RecommendedTeleportAllyObjectId = allyId,
                    RequiredMoveDistanceYalms = reqDist,
                    TeleportGainYalms = gain,
                    TimeUntilMandatoryMoveMs = mandatoryMs,
                    RequiredMoveDurationMs = reqDurMs,
                },
                MovementPlan = plan,
            };

            MovementPlanIntent PlanWithSeg0(int deadlineMs, float distYalms, MovementSegmentFlags flags = MovementSegmentFlags.None) =>
                MovementPlanIntent.Create(
                    nextUntargetableInMs: -1,
                    nextUntargetableDurationMs: 0,
                    horizonMs: 15_000,
                    targetabilityFlags: TargetabilityFlags.HasValidTarget,
                    intentFlags: MovementIntentFlags.IsAvailable,
                    segments:
                    [
                        new MovementSegment
                        {
                            StartEarliestMs = 0,
                            DeadlineMs = deadlineMs,
                            DistanceYalms = distYalms,
                            MaxSingleStopMs = 0,
                            Probability = 1f,
                            Flags = flags,
                        },
                    ]);

            // B1. Short walk (< 9y, real live mandatoryMs = 0) in PlannedInstant -> blocked.
            var shortWalkFrame = BuildFrame(afGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: AmHints(CasterMovementRegime.PlannedInstant, 6.5f, 8.5f, 0, 1_100),
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast);
            Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, blm.InvokeOgcd(blm.CreatePolicy(), shortWalkFrame).Intent.ActionKey);

            // B2. Gain < 8y (real live mandatoryMs = 0) in PlannedInstant -> blocked.
            var lowGainFrame = BuildFrame(afGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: AmHints(CasterMovementRegime.PlannedInstant, 11.0f, 7.0f, 0, 1_900),
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast);
            Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, blm.InvokeOgcd(blm.CreatePolicy(), lowGainFrame).Intent.ActionKey);

            // B3. 1-GCD walk (reqDur=1850 <= gcd=2500, mandatoryMs=0) with ready instant (Polyglot=1) -> blocked.
            var oneGcdWalkFrame = BuildFrame(afGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: AmHints(CasterMovementRegime.PlannedInstant, 11.0f, 9.0f, 0, 1_850),
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast);
            Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, blm.InvokeOgcd(blm.CreatePolicy(), oneGcdWalkFrame).Intent.ActionKey);

            // B4. Multi-GCD walk (reqDur=2700 > gcd=2500, mandatoryMs=-1) with ample MovementPlan slack (deadline=5000, slack=2300>=1200) + instant -> blocked.
            var amplePlanSlackFrame = BuildFrame(afGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: AmHints(CasterMovementRegime.PlannedInstant, 16.0f, 9.5f, -1, 2_700, PlanWithSeg0(5_000, 16.0f)),
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast);
            Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, blm.InvokeOgcd(blm.CreatePolicy(), amplePlanSlackFrame).Intent.ActionKey);

            // B5. Multi-GCD walk (reqDur=2700, mandatoryMs=0) with tight MovementPlan deadline (3200, slack=500<1200) -> executes AM.
            var tightPlanFrame = BuildFrame(afGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: AmHints(CasterMovementRegime.PlannedInstant, 16.0f, 9.5f, 0, 2_700, PlanWithSeg0(3_200, 16.0f)),
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast);
            var tightRes = blm.InvokeOgcd(blm.CreatePolicy(), tightPlanFrame);
            Assert.Equal(ResolverOutcome.Execute, tightRes.Outcome);
            Assert.Equal(BlackMageActions.AetherialManipulation.Key, tightRes.Intent.ActionKey);

            // B6. 1-GCD walk (11y, reqDur=1850, mandatoryMs=0) with NO ready instant (Polyglot=0) -> executes AM.
            var noInstantWalkFrame = BuildFrame(afGauge with { PolyglotStacks = 0 }, mp: 8_000, moving: false, statuses: [],
                worldHints: AmHints(CasterMovementRegime.PlannedInstant, 11.0f, 9.0f, 0, 1_850),
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast);
            var noInstantRes = blm.InvokeOgcd(blm.CreatePolicy(), noInstantWalkFrame);
            Assert.Equal(ResolverOutcome.Execute, noInstantRes.Outcome);
            Assert.Equal(BlackMageActions.AetherialManipulation.Key, noInstantRes.Intent.ActionKey);

            // B7. Explicit timeline AM min-distance override bypasses default <9y and instant guards.
            var overridePolicy = blm.CreatePolicy();
            blm.SetAmPolicy(overridePolicy, nowMs: 5_000, modeName: "Auto", minDistanceYalms: 5.0f, durationMs: 10_000);
            var overrideFrame = BuildFrame(afGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: AmHints(CasterMovementRegime.PlannedInstant, 6.5f, 5.5f, 0, 1_100),
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast);
            var overrideRes = blm.InvokeOgcd(overridePolicy, overrideFrame);
            Assert.Equal(ResolverOutcome.Execute, overrideRes.Outcome);
            Assert.Equal(BlackMageActions.AetherialManipulation.Key, overrideRes.Intent.ActionKey);

            // B8. EmergencyBreak fires immediately at gain >= 6.0y even for 7y distance (mandatoryMs = 0).
            var emergencyFrame = BuildFrame(afGauge, mp: 8_000, moving: false, statuses: [],
                worldHints: AmHints(CasterMovementRegime.EmergencyBreak, 7.0f, 6.5f, 0, 1_200),
                canSubmitOgcd: true, actionOverride: MarkInstantsZeroCast);
            var emergencyRes = blm.InvokeOgcd(blm.CreatePolicy(), emergencyFrame);
            Assert.Equal(ResolverOutcome.Execute, emergencyRes.Outcome);
            Assert.Equal(BlackMageActions.AetherialManipulation.Key, emergencyRes.Intent.ActionKey);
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
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        long? gcdRemainingMs = 0,
        byte level = 100)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, level, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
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

        if (party is not null)
            captured = captured with { Party = party };

        return captured with
        {
            WorldHints = worldHints,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: gcdDurationMs,
                GcdRemainingMs: gcdRemainingMs,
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
        private readonly PropertyInfo _trackerProp;
        private readonly MethodInfo _captureSnapshotMethod;
        private readonly MethodInfo _setAmPolicyMethod;
        private readonly Type _amModeType;
        private readonly MethodInfo _observeMethod;
        private readonly MethodInfo _gcdMethod;
        private readonly MethodInfo _ogcdMethod;
        private readonly MethodInfo _idleOgcdMethod;
        private readonly MethodInfo _resetTuningMethod;

        public BlmReflectiveHandle(Assembly asm)
        {
            _policyType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMagePolicy", throwOnError: true)!;
            _tuningType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTuning", throwOnError: true)!;
            _trackerProp = _policyType.GetProperty("Tracker", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            var trackerType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTracker", throwOnError: true)!;
            _amModeType = asm.GetType("AEAssist.ACR.BlackMageAI.BlmAmMode", throwOnError: true)!;
            _captureSnapshotMethod = trackerType.GetMethod("CaptureSnapshot", [typeof(ICombatFrame)])!;
            _setAmPolicyMethod = trackerType.GetMethod("SetAmPolicy", [typeof(long), _amModeType, typeof(float), typeof(long)])!;
            _observeMethod = _policyType.GetMethod("Observe", [typeof(ICombatFrame)])!;
            _gcdMethod = _policyType.GetMethod("Gcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _ogcdMethod = _policyType.GetMethod("Ogcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _idleOgcdMethod = _policyType.GetMethod("IdleOgcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _resetTuningMethod = _tuningType.GetMethod("ResetToDefault", BindingFlags.Public | BindingFlags.Static)!;
        }

        public object CreatePolicy(ICombatTimeline? timeline = null) =>
            Activator.CreateInstance(_policyType, [timeline])!;

        public object GetTurretLease(object policy, ICombatFrame frame)
        {
            var tracker = _trackerProp.GetValue(policy)!;
            var snap = _captureSnapshotMethod.Invoke(tracker, [frame])!;
            return snap.GetType().GetProperty("TurretLease")!.GetValue(snap)!;
        }

        public void SetAmPolicy(object policy, long nowMs, string modeName, float minDistanceYalms, long durationMs)
        {
            var tracker = _trackerProp.GetValue(policy)!;
            var mode = Enum.Parse(_amModeType, modeName);
            _setAmPolicyMethod.Invoke(tracker, [nowMs, mode, minDistanceYalms, durationMs]);
        }

        public bool GetBoolProp(object obj, string propName) =>
            (bool)obj.GetType().GetProperty(propName)!.GetValue(obj)!;

        public void InvokeObserve(object policy, ICombatFrame frame) => _observeMethod.Invoke(policy, [frame]);

        public ResolverResult InvokeGcd(object policy, ICombatFrame frame) =>
            (ResolverResult)_gcdMethod.Invoke(policy, [frame, null])!;

        public ResolverResult InvokeOgcd(object policy, ICombatFrame frame) =>
            (ResolverResult)_ogcdMethod.Invoke(policy, [frame, null])!;

        public ResolverResult InvokeOgcdWithContext(object policy, ICombatFrame frame, ICallbackContext context) =>
            (ResolverResult)_ogcdMethod.Invoke(policy, [frame, context])!;

        public void SetReserveInstants(object policy, long nowMs, int count, long durationMs, string preferName)
        {
            var tracker = _trackerProp.GetValue(policy)!;
            var preferType = tracker.GetType().Assembly.GetType("AEAssist.ACR.BlackMageAI.BlmReservePrefer", throwOnError: true)!;
            var prefer = Enum.Parse(preferType, preferName);
            var method = tracker.GetType().GetMethod("SetReserveInstants", [typeof(long), typeof(int), typeof(long), preferType, typeof(bool)])!;
            method.Invoke(tracker, [nowMs, count, durationMs, prefer, false]);
        }

        public ResolverResult InvokeIdleOgcd(object policy, ICombatFrame frame) =>
            (ResolverResult)_idleOgcdMethod.Invoke(policy, [frame, null])!;

        public void ResetTuning() => _resetTuningMethod.Invoke(null, null);
    }
}
