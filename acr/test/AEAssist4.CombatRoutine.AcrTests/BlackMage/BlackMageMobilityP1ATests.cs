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
/// 黑魔法师 V2.0 P1-A 机动阶梯、polyFloor 重写、freeMoveSec 预算与零分配回归测试。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BlackMageMobilityP1ATests
{
    private const string PackageFolder = "BlackMageAI";
    private const string PackageAssembly = "BlackMageAI.dll";
    private const ulong DummyId = 10;
    private const uint BattleVoiceStatusId = 141;

    [Fact]
    public void MovementFallbackRules_SpendsLosslessParadoxThenExpiringThunderFirestarterBeforeXenoglossy()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();

            // 1. AF3 + Paradox + non-urgent Thunder (8s <= 12s) + Firestarter + Polyglot(1): lossless Paradox comes before early-clip HighThunder.
            var afAllGauge = new BlackMageGauge(
                PolyglotStacks: 1,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 2,
                AstralSoulStacks: 2,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: true,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);
            var afParadoxFirstFrame = BuildFrame(
                afAllGauge,
                mp: 8_000,
                moving: true,
                statuses:
                [
                    new StatusSnapshot(1, BlackMageJobFacts.ThunderheadStatus, 1, 20_000, 0),
                    new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 20_000, 0),
                    new StatusSnapshot(DummyId, BlackMageJobFacts.HighThunderStatus, 1, 8_000, 0),
                ],
                actionOverride: MarkInstantsZeroCast);
            var afParadoxFirstRes = blm.InvokeGcd(blm.CreatePolicy(), afParadoxFirstFrame);
            Assert.Equal(ResolverOutcome.Execute, afParadoxFirstRes.Outcome);
            Assert.Equal(BlackMageActions.Paradox.Key, afParadoxFirstRes.Intent.ActionKey);

            // 1b. AF3 + expiring Thunder (8s <= 12s) + Firestarter + Polyglot(1) (no Paradox): HighThunder comes before Firestarter/Xenoglossy.
            var f3pGauge = afAllGauge with { IsParadoxActive = false };
            var afThunderFrame = BuildFrame(
                f3pGauge,
                mp: 8_000,
                moving: true,
                statuses:
                [
                    new StatusSnapshot(1, BlackMageJobFacts.ThunderheadStatus, 1, 20_000, 0),
                    new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 20_000, 0),
                    new StatusSnapshot(DummyId, BlackMageJobFacts.HighThunderStatus, 1, 8_000, 0),
                ],
                actionOverride: MarkInstantsZeroCast);
            var afThunderRes = blm.InvokeGcd(blm.CreatePolicy(), afThunderFrame);
            Assert.Equal(ResolverOutcome.Execute, afThunderRes.Outcome);
            Assert.Equal(BlackMageActions.HighThunder.Key, afThunderRes.Intent.ActionKey);

            // 2. AF3 + Paradox + Firestarter + Polyglot(1) (no urgent Thunder): Paradox before Firestarter/Xenoglossy.
            var paradoxFrame = BuildFrame(
                afAllGauge,
                mp: 8_000,
                moving: true,
                statuses:
                [
                    new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 20_000, 0),
                ],
                actionOverride: MarkInstantsZeroCast);
            var paradoxRes = blm.InvokeGcd(blm.CreatePolicy(), paradoxFrame);
            Assert.Equal(ResolverOutcome.Execute, paradoxRes.Outcome);
            Assert.Equal(BlackMageActions.Paradox.Key, paradoxRes.Intent.ActionKey);

            // 3. AF3 + Firestarter + Polyglot(1) (no Paradox/Thunder): FireIII before Xenoglossy.
            var f3pFrame = BuildFrame(
                f3pGauge,
                mp: 8_000,
                moving: true,
                statuses:
                [
                    new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 20_000, 0),
                ],
                actionOverride: MarkInstantsZeroCast);
            var f3pRes = blm.InvokeGcd(blm.CreatePolicy(), f3pFrame);
            Assert.Equal(ResolverOutcome.Execute, f3pRes.Outcome);
            Assert.Equal(BlackMageActions.FireIII.Key, f3pRes.Intent.ActionKey);

            // 4. UI3 + expiring Thunder (8s <= 12s) + Polyglot(1) (no Paradox/F3P): HighThunder before Xenoglossy.
            var uiGauge = new BlackMageGauge(
                PolyglotStacks: 1,
                UmbralIceStacks: 3,
                AstralFireStacks: 0,
                UmbralHearts: 2,
                AstralSoulStacks: 0,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: true,
                InAstralFire: false,
                IsEnochianActive: true);
            var uiThunderFrame = BuildFrame(
                uiGauge,
                mp: 5_000,
                moving: true,
                statuses:
                [
                    new StatusSnapshot(1, BlackMageJobFacts.ThunderheadStatus, 1, 20_000, 0),
                    new StatusSnapshot(DummyId, BlackMageJobFacts.HighThunderStatus, 1, 8_000, 0),
                ],
                actionOverride: MarkInstantsZeroCast);
            var uiThunderRes = blm.InvokeGcd(blm.CreatePolicy(), uiThunderFrame);
            Assert.Equal(ResolverOutcome.Execute, uiThunderRes.Outcome);
            Assert.Equal(BlackMageActions.HighThunder.Key, uiThunderRes.Intent.ActionKey);

            // 5. Lv100 fire tail (mp=800, UH=0) spends instant Despair before Xenoglossy.
            var tailGauge = f3pGauge with { UmbralHearts = 0 };
            var tailFrame = BuildFrame(
                tailGauge,
                mp: 800,
                moving: true,
                statuses: [],
                actionOverride: MarkInstantsZeroCast);
            var tailRes = blm.InvokeGcd(blm.CreatePolicy(), tailFrame);
            Assert.Equal(ResolverOutcome.Execute, tailRes.Outcome);
            Assert.Equal(BlackMageActions.Despair.Key, tailRes.Intent.ActionKey);

            // 6. Lv100 with Fire IV MP preserved (mp=1600, UH=0) skips Despair and spends Xenoglossy.
            var preserveFrame = BuildFrame(
                tailGauge,
                mp: 1_600,
                moving: true,
                statuses: [],
                actionOverride: MarkInstantsZeroCast);
            var preserveRes = blm.InvokeGcd(blm.CreatePolicy(), preserveFrame);
            Assert.Equal(ResolverOutcome.Execute, preserveRes.Outcome);
            Assert.Equal(BlackMageActions.Xenoglossy.Key, preserveRes.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void MovementInstantOgcd_PrefersSwiftcastOnSingleGcdAndTriplecastOnMultiGcd()
    {
        var blm = LoadBlackMageReflective();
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

        ActionStateSnapshot BlockHigherOgcds(ActionStateSnapshot state)
        {
            var blocked = state.ActionKey == BlackMageActions.Amplifier.Key
                || state.ActionKey == BlackMageActions.LeyLines.Key
                || state.ActionKey == BlackMageActions.Manafont.Key
                || state.ActionKey == BlackMageActions.Transpose.Key;
            if (blocked)
                return state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 };
            return MarkInstantsZeroCast(state);
        }

        // 1. 1-GCD AF movement prefers 40s Swiftcast over 60s 3-stack Triplecast.
        var singleMoveFrame = BuildFrame(
            gauge,
            mp: 8_000,
            moving: true,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.PlannedInstant,
                    RequiredMoveDurationMs = 1_500,
                    RequiredMoveDistanceYalms = 9.0f,
                },
            },
            gcdDurationMs: 2_500,
            actionOverride: BlockHigherOgcds);
        var singleMoveRes = blm.InvokeOgcd(blm.CreatePolicy(), singleMoveFrame);
        Assert.Equal(ResolverOutcome.Execute, singleMoveRes.Outcome);
        Assert.Equal(BlackMageActions.Swiftcast.Key, singleMoveRes.Intent.ActionKey);

        // 2. Stationary nextGcdBlockedByMaxCastTime (1-GCD block) prefers Swiftcast.
        var blockedCastFrame = BuildFrame(
            gauge,
            mp: 8_000,
            moving: false,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                MaxCastTimeMs = 1_000,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.PlannedInstant,
                    RequiredMoveDurationMs = 1_200,
                    RequiredMoveDistanceYalms = 7.2f,
                },
            },
            gcdDurationMs: 2_500,
            actionOverride: BlockHigherOgcds);
        var blockedCastRes = blm.InvokeOgcd(blm.CreatePolicy(), blockedCastFrame);
        Assert.Equal(ResolverOutcome.Execute, blockedCastRes.Outcome);
        Assert.Equal(BlackMageActions.Swiftcast.Key, blockedCastRes.Intent.ActionKey);

        // 3. >= 2 GCD continuous movement chooses Triplecast first even when Swiftcast is ready.
        var multiMoveFrame = BuildFrame(
            gauge,
            mp: 8_000,
            moving: true,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable,
                    Regime = CasterMovementRegime.PlannedInstant,
                    RequiredMoveDurationMs = 4_000,
                    RequiredMoveDistanceYalms = 24.0f,
                },
            },
            gcdDurationMs: 2_500,
            actionOverride: BlockHigherOgcds);
        var multiMoveRes = blm.InvokeOgcd(blm.CreatePolicy(), multiMoveFrame);
        Assert.Equal(ResolverOutcome.Execute, multiMoveRes.Outcome);
        Assert.Equal(BlackMageActions.Triplecast.Key, multiMoveRes.Intent.ActionKey);

        // 4. 1-GCD movement falls back to Triplecast when Swiftcast is on CD.
        var swiftCdFrame = BuildFrame(
            gauge,
            mp: 8_000,
            moving: true,
            statuses: [],
            worldHints: singleMoveFrame.WorldHints,
            gcdDurationMs: 2_500,
            actionOverride: state =>
                state.ActionKey == BlackMageActions.Swiftcast.Key
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 40_000, CooldownRemainingMs = 20_000 }
                    : BlockHigherOgcds(state));
        var swiftCdRes = blm.InvokeOgcd(blm.CreatePolicy(), swiftCdFrame);
        Assert.Equal(ResolverOutcome.Execute, swiftCdRes.Outcome);
        Assert.Equal(BlackMageActions.Triplecast.Key, swiftCdRes.Intent.ActionKey);
    }

    [Fact]
    public void PolyFloor_IsZeroDuringHighBuffAndSubtractsNonPolyInstantsIncludingDespair()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();

            var stochHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasStochasticPrior,
                    Regime = CasterMovementRegime.TurretHold,
                    StochasticMoveProb = 0.9f,
                    StochasticMoveDemandCvarGcds = 3.0f,
                    ExpectedInstantDemandMeanGcds = 2.0f,
                    StochasticWindowHorizonMs = 20_000,
                },
            };

            ActionStateSnapshot ZeroTripleCharges(ActionStateSnapshot state) =>
                state.ActionKey == BlackMageActions.Triplecast.Key
                    ? state with { CurrentCharges = 0, MaximumCharges = 2, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
                    : MarkInstantsZeroCast(state);

            // 1. Outside burst: demandCvar(3) - nonPolyInstants(swift=1) = 2.
            var baseGauge = new BlackMageGauge(
                PolyglotStacks: 2,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 2,
                AstralSoulStacks: 2,
                EnochianRemainingMs: 15_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);
            var outPolicy = blm.CreatePolicy();
            var outFrame = BuildFrame(baseGauge, mp: 8_000, moving: false, statuses: [], worldHints: stochHints, actionOverride: ZeroTripleCharges);
            blm.InvokeObserve(outPolicy, outFrame);
            var outLease = blm.GetProperty(blm.CaptureSnapshot(blm.GetTracker(outPolicy), outFrame), "TurretLease")!;
            Assert.Equal(2, blm.GetIntProp(outLease, "CachedPolyFloor"));

            // 2. Outside burst with Paradox + Firestarter + Swift (nonPolyInstants = 3): demand(3) - 3 = 0.
            var procGauge = baseGauge with { IsParadoxActive = true };
            var procPolicy = blm.CreatePolicy();
            var procFrame = BuildFrame(
                procGauge,
                mp: 8_000,
                moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.FirestarterStatus, 1, 20_000, 0)],
                worldHints: stochHints,
                actionOverride: ZeroTripleCharges);
            blm.InvokeObserve(procPolicy, procFrame);
            var procLease = blm.GetProperty(blm.CaptureSnapshot(blm.GetTracker(procPolicy), procFrame), "TurretLease")!;
            Assert.Equal(0, blm.GetIntProp(procLease, "CachedPolyFloor"));

            // 3. Outside burst with Lv100 instant Despair at fire tail (mp=800, UH=0, swift=1 => nonPolyInstants = 2): 3 - 2 = 1.
            var despairTailGauge = baseGauge with { UmbralHearts = 0 };
            var despairPolicy = blm.CreatePolicy();
            var despairFrame = BuildFrame(despairTailGauge, mp: 800, moving: false, statuses: [], worldHints: stochHints, actionOverride: ZeroTripleCharges);
            blm.InvokeObserve(despairPolicy, despairFrame);
            var despairLease = blm.GetProperty(blm.CaptureSnapshot(blm.GetTracker(despairPolicy), despairFrame), "TurretLease")!;
            Assert.Equal(1, blm.GetIntProp(despairLease, "CachedPolyFloor"));

            // 4. Inside active raidbuff (Battle Voice 141): polyFloor = 0 and Xenoglossy dump is NOT blocked.
            var buffPolicy = blm.CreatePolicy();
            var buffFrame = BuildFrame(
                baseGauge,
                mp: 8_000,
                moving: false,
                statuses: [new StatusSnapshot(1, BattleVoiceStatusId, 20, 12_000, 0)],
                worldHints: stochHints,
                actionOverride: ZeroTripleCharges);
            blm.InvokeObserve(buffPolicy, buffFrame);
            var buffLease = blm.GetProperty(blm.CaptureSnapshot(blm.GetTracker(buffPolicy), buffFrame), "TurretLease")!;
            Assert.Equal(0, blm.GetIntProp(buffLease, "CachedPolyFloor"));
            var buffGcd = blm.InvokeGcd(buffPolicy, buffFrame);
            Assert.Equal(ResolverOutcome.Execute, buffGcd.Outcome);
            Assert.Equal(BlackMageActions.Xenoglossy.Key, buffGcd.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void NonUrgentRetraceAndBtl_WaitForWeaveSlot_WhileUrgentExpiringLlAllowsIdle()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(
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

        ActionStateSnapshot BlockHigherOgcds(ActionStateSnapshot state) =>
            state.ActionKey == BlackMageActions.Amplifier.Key
            || state.ActionKey == BlackMageActions.Triplecast.Key
            || state.ActionKey == BlackMageActions.Swiftcast.Key
            || state.ActionKey == BlackMageActions.LeyLines.Key
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                : state;

        var btlHints = new WorldHints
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
            },
        };

        // 1. Non-urgent BtL (15s remaining) waits when CanSubmitOgcd == false.
        var btlWaitFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: btlHints, canSubmitOgcd: false, actionOverride: BlockHigherOgcds);
        var btlWaitRes = blm.InvokeOgcd(blm.CreatePolicy(), btlWaitFrame);
        Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, btlWaitRes.Intent.ActionKey);

        // 2. Non-urgent BtL (15s remaining) weaves without AllowIdleOgcd when CanSubmitOgcd == true.
        var btlWeaveFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: btlHints, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        var btlWeaveRes = blm.InvokeOgcd(blm.CreatePolicy(), btlWeaveFrame);
        Assert.Equal(ResolverOutcome.Execute, btlWeaveRes.Outcome);
        Assert.Equal(BlackMageActions.BetweenTheLines.Key, btlWeaveRes.Intent.ActionKey);
        Assert.Equal(OgcdWeavePolicy.Standard, btlWeaveRes.Intent.OgcdWeavePolicy);

        // 3. Urgent expiring BtL (5s <= 6s) allows idle weave when CanSubmitOgcd == false.
        var btlUrgentFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 5_000, 0)],
            worldHints: btlHints, canSubmitOgcd: false, actionOverride: BlockHigherOgcds);
        var btlUrgentRes = blm.InvokeOgcd(blm.CreatePolicy(), btlUrgentFrame);
        Assert.Equal(ResolverOutcome.Execute, btlUrgentRes.Outcome);
        Assert.Equal(BlackMageActions.BetweenTheLines.Key, btlUrgentRes.Intent.ActionKey);
        Assert.True(btlUrgentRes.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        var retraceHints = new WorldHints
        {
            IsAvailable = true,
            IsPositionSafe = true,
            CasterMobility = new CasterMobilityHints
            {
                Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasActiveStationAnchor,
                Regime = CasterMovementRegime.TurretHold,
                StationDisplacedDurationMs = 2_500,
            },
        };

        // 4. Non-urgent Retrace (15s remaining) waits when CanSubmitOgcd == false.
        var retraceWaitFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: retraceHints, canSubmitOgcd: false, actionOverride: BlockHigherOgcds);
        var retraceWaitRes = blm.InvokeOgcd(blm.CreatePolicy(), retraceWaitFrame);
        Assert.NotEqual(BlackMageActions.Retrace.Key, retraceWaitRes.Intent.ActionKey);

        // 5. Non-urgent Retrace (15s remaining) weaves without AllowIdleOgcd when CanSubmitOgcd == true.
        var retraceWeaveFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: retraceHints, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        var retraceWeaveRes = blm.InvokeOgcd(blm.CreatePolicy(), retraceWeaveFrame);
        Assert.Equal(ResolverOutcome.Execute, retraceWeaveRes.Outcome);
        Assert.Equal(BlackMageActions.Retrace.Key, retraceWeaveRes.Intent.ActionKey);
        Assert.Equal(OgcdWeavePolicy.Standard, retraceWeaveRes.Intent.OgcdWeavePolicy);

        // 6. Urgent expiring Retrace (6s..8.5s window, not just exact 6_000ms) allows idle weave when CanSubmitOgcd == false.
        var retraceUrgentFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 7_500, 0)],
            worldHints: retraceHints, canSubmitOgcd: false, actionOverride: BlockHigherOgcds);
        var retraceUrgentRes = blm.InvokeOgcd(blm.CreatePolicy(), retraceUrgentFrame);
        Assert.Equal(ResolverOutcome.Execute, retraceUrgentRes.Outcome);
        Assert.Equal(BlackMageActions.Retrace.Key, retraceUrgentRes.Intent.ActionKey);
        Assert.True(retraceUrgentRes.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        // 7. Sustained displacement (>= 4.5s without weave window) with ample LL remaining also allows idle Retrace.
        var sustainedHints = retraceHints with
        {
            CasterMobility = retraceHints.CasterMobility with { StationDisplacedDurationMs = 5_000 },
        };
        var sustainedRetraceFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 13_000, 0)],
            worldHints: sustainedHints, canSubmitOgcd: false, actionOverride: BlockHigherOgcds);
        var sustainedRetraceRes = blm.InvokeOgcd(blm.CreatePolicy(), sustainedRetraceFrame);
        Assert.Equal(ResolverOutcome.Execute, sustainedRetraceRes.Outcome);
        Assert.Equal(BlackMageActions.Retrace.Key, sustainedRetraceRes.Intent.ActionKey);
        Assert.True(sustainedRetraceRes.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    [Fact]
    public void BetweenTheLinesAndRetrace_RespectMovingRegimeAndDwellForecast()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(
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

        ActionStateSnapshot BlockHigherOgcds(ActionStateSnapshot state) =>
            state.ActionKey == BlackMageActions.Amplifier.Key
            || state.ActionKey == BlackMageActions.Triplecast.Key
            || state.ActionKey == BlackMageActions.Swiftcast.Key
            || state.ActionKey == BlackMageActions.LeyLines.Key
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                : state;

        var safeBtlHints = new WorldHints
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

        // 1. 手动移动中（moving == true）绝不自动魔纹步。
        var movingFrame = BuildFrame(
            gauge, mp: 8_000, moving: true,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: safeBtlHints, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        var movingRes = blm.InvokeOgcd(blm.CreatePolicy(), movingFrame);
        Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, movingRes.Intent.ActionKey);

        // 2. 非 TurretHold（SlidecastRatchet / PlannedInstant）绝不自动魔纹步。
        var ratchetFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: safeBtlHints with { CasterMobility = safeBtlHints.CasterMobility with { Regime = CasterMovementRegime.SlidecastRatchet } },
            canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        var ratchetRes = blm.InvokeOgcd(blm.CreatePolicy(), ratchetFrame);
        Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, ratchetRes.Intent.ActionKey);

        // 3. 旧魔纹停留时长不足 4s（ExpectedSafeDwellAtTargetMs = 2500），当前站位稳定（10000）：拒绝 BTL 并改用 Retrace 搬纹。
        var shortOldLlHints = new WorldHints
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
                StationDisplacedDurationMs = 2_500,
                ExpectedSafeDwellAtCurrentMs = 10_000,
                ExpectedSafeDwellAtTargetMs = 2_500,
            },
        };
        var shortOldLlFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: shortOldLlHints, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        var shortOldLlRes = blm.InvokeOgcd(blm.CreatePolicy(), shortOldLlFrame);
        Assert.Equal(ResolverOutcome.Execute, shortOldLlRes.Outcome);
        Assert.Equal(BlackMageActions.Retrace.Key, shortOldLlRes.Intent.ActionKey);

        // 4. 当前站位未来安全停留不足 6s（ExpectedSafeDwellAtCurrentMs = 3000）：暂缓搬纹，绝不浪费 Retrace。
        var unsafeCurrentHints = new WorldHints
        {
            IsAvailable = true,
            IsPositionSafe = true,
            CasterMobility = new CasterMobilityHints
            {
                Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasActiveStationAnchor,
                Regime = CasterMovementRegime.TurretHold,
                StationDisplacedDurationMs = 3_000,
                ExpectedSafeDwellAtCurrentMs = 3_000,
                ExpectedSafeDwellAtTargetMs = -1,
            },
        };
        var unsafeCurrentFrame = BuildFrame(
            gauge, mp: 8_000, moving: false,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: unsafeCurrentHints, canSubmitOgcd: true, actionOverride: BlockHigherOgcds);
        var unsafeCurrentRes = blm.InvokeOgcd(blm.CreatePolicy(), unsafeCurrentFrame);
        Assert.NotEqual(BlackMageActions.Retrace.Key, unsafeCurrentRes.Intent.ActionKey);
    }

    [Fact]
    public void ReserveGuards_BlockGreedyTransposeIceEntryAndPrecastInstantBeforeDespair()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var policy = blm.CreatePolicy();

            var reserveHints = new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasStochasticPrior,
                    Regime = CasterMovementRegime.TurretHold,
                    StochasticMoveProb = 0.9f,
                    StochasticMoveDemandCvarGcds = 3.0f,
                    ExpectedInstantDemandMeanGcds = 2.0f,
                },
            };

            ActionStateSnapshot ZeroTripleAndManafont(ActionStateSnapshot state) =>
                state.ActionKey == BlackMageActions.Triplecast.Key
                || state.ActionKey == BlackMageActions.Manafont.Key
                || state.ActionKey == BlackMageActions.Amplifier.Key
                || state.ActionKey == BlackMageActions.LeyLines.Key
                    ? state with { CurrentCharges = 0, IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                    : MarkInstantsZeroCast(state);

            // TransposeIceEntry at fire tail (mp=0, AF3, AS=0): must NOT burn reserved Swiftcast.
            var iceEntryGauge = new BlackMageGauge(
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
                iceEntryGauge, mp: 0, moving: false, statuses: [],
                worldHints: reserveHints, canSubmitOgcd: true, actionOverride: ZeroTripleAndManafont);
            blm.InvokeObserve(policy, iceEntryFrame);
            var iceEntryRes = blm.InvokeOgcd(policy, iceEntryFrame);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, iceEntryRes.Intent.ActionKey);

            // PrecastInstantBeforeDespair (mp=800, AF3, UH=0, no Paradox): must NOT burn reserved Swiftcast.
            var precastFrame = BuildFrame(
                iceEntryGauge, mp: 800, moving: false, statuses: [],
                worldHints: reserveHints, canSubmitOgcd: true, actionOverride: ZeroTripleAndManafont);
            blm.InvokeObserve(policy, precastFrame);
            var precastRes = blm.InvokeOgcd(policy, precastFrame);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, precastRes.Intent.ActionKey);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void FreeMoveBudget_MatchesSpecForInstantHalfCastStandardAndLongCasts()
    {
        var blm = LoadBlackMageReflective();
        Assert.Equal(2.50f, blm.FreeMoveSec(0, 2_500), precision: 3);
        Assert.Equal(15.00f, blm.FreeMoveYalms(0, 2_500), precision: 2);

        Assert.Equal(1.20f, blm.FreeMoveSec(1_750, 2_500), precision: 3);
        Assert.Equal(7.20f, blm.FreeMoveYalms(1_750, 2_500), precision: 2);

        Assert.Equal(0.95f, blm.FreeMoveSec(2_000, 2_500), precision: 3);
        Assert.Equal(5.70f, blm.FreeMoveYalms(2_000, 2_500), precision: 2);

        Assert.Equal(0.45f, blm.FreeMoveSec(3_000, 2_500), precision: 3);
        Assert.Equal(2.70f, blm.FreeMoveYalms(3_000, 2_500), precision: 2);
        Assert.Equal(0.45f, blm.FreeMoveSec(3_500, 2_500), precision: 3);
        Assert.Equal(2.70f, blm.FreeMoveYalms(3_500, 2_500), precision: 2);
    }

    [Fact]
    public void HotPath_GcdAndOgcd_AllocateZeroBytes()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var policy = blm.CreatePolicy();
            var gauge = new BlackMageGauge(
                PolyglotStacks: 1,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 2,
                AstralSoulStacks: 2,
                EnochianRemainingMs: 12_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);
            ICombatFrame boxedFrame = BuildFrame(
                gauge,
                mp: 8_000,
                moving: false,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
                worldHints: new WorldHints
                {
                    IsAvailable = true,
                    IsPositionSafe = true,
                    CasterMobility = new CasterMobilityHints
                    {
                        Flags = CasterMobilityFlags.IsAvailable
                            | CasterMobilityFlags.HasActiveStationAnchor
                            | CasterMobilityFlags.CanStayInStationAnchor
                            | CasterMobilityFlags.HasStochasticPrior,
                        Regime = CasterMovementRegime.TurretHold,
                        StochasticMoveProb = 0.5f,
                        StochasticMoveDemandCvarGcds = 2.0f,
                        ExpectedInstantDemandMeanGcds = 1.0f,
                        StochasticStationDwellProb = 0.8f,
                    },
                });
            var gcdFn = blm.BindGcd(policy);
            var ogcdFn = blm.BindOgcd(policy);
            for (var i = 0; i < 64; i++)
            {
                blm.InvokeObserve(policy, boxedFrame);
                gcdFn(boxedFrame, null);
                ogcdFn(boxedFrame, null);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1_000; i++)
            {
                gcdFn(boxedFrame, null);
                ogcdFn(boxedFrame, null);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0L, allocated);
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
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: DummyId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(DummyId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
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
        private readonly Type _trackerType;
        private readonly Type _tuningType;
        private readonly MethodInfo _observeMethod;
        private readonly MethodInfo _gcdMethod;
        private readonly MethodInfo _ogcdMethod;
        private readonly MethodInfo _freeMoveSecMethod;
        private readonly MethodInfo _freeMoveYalmsMethod;
        private readonly MethodInfo _captureSnapshotMethod;
        private readonly MethodInfo _resetTuningMethod;
        private readonly PropertyInfo _trackerProp;

        public BlmReflectiveHandle(Assembly asm)
        {
            _policyType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMagePolicy", throwOnError: true)!;
            _trackerType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTracker", throwOnError: true)!;
            _tuningType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTuning", throwOnError: true)!;
            _observeMethod = _policyType.GetMethod("Observe", [typeof(ICombatFrame)])!;
            _gcdMethod = _policyType.GetMethod("Gcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _ogcdMethod = _policyType.GetMethod("Ogcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _freeMoveSecMethod = _policyType.GetMethod("FreeMoveSec", BindingFlags.NonPublic | BindingFlags.Static)!;
            _freeMoveYalmsMethod = _policyType.GetMethod("FreeMoveYalms", BindingFlags.NonPublic | BindingFlags.Static)!;
            _captureSnapshotMethod = _trackerType.GetMethod("CaptureSnapshot", BindingFlags.Public | BindingFlags.Instance)!;
            _resetTuningMethod = _tuningType.GetMethod("ResetToDefault", BindingFlags.Public | BindingFlags.Static)!;
            _trackerProp = _policyType.GetProperty("Tracker", BindingFlags.NonPublic | BindingFlags.Instance)!;
        }

        public object CreatePolicy(ICombatTimeline? timeline = null) =>
            Activator.CreateInstance(_policyType, [timeline])!;

        public object GetTracker(object policy) => _trackerProp.GetValue(policy)!;

        public object CaptureSnapshot(object tracker, ICombatFrame frame) =>
            _captureSnapshotMethod.Invoke(tracker, [frame])!;

        public void InvokeObserve(object policy, ICombatFrame frame) =>
            _observeMethod.Invoke(policy, [frame]);

        public Func<ICombatFrame, ICallbackContext?, ResolverResult> BindGcd(object policy) =>
            (Func<ICombatFrame, ICallbackContext?, ResolverResult>)_gcdMethod.CreateDelegate(
                typeof(Func<ICombatFrame, ICallbackContext?, ResolverResult>), policy);

        public Func<ICombatFrame, ICallbackContext?, ResolverResult> BindOgcd(object policy) =>
            (Func<ICombatFrame, ICallbackContext?, ResolverResult>)_ogcdMethod.CreateDelegate(
                typeof(Func<ICombatFrame, ICallbackContext?, ResolverResult>), policy);

        public ResolverResult InvokeGcd(object policy, ICombatFrame frame) => BindGcd(policy)(frame, null);

        public ResolverResult InvokeOgcd(object policy, ICombatFrame frame) => BindOgcd(policy)(frame, null);

        public float FreeMoveSec(long castTimeMs, int gcdMs) =>
            (float)_freeMoveSecMethod.Invoke(null, [castTimeMs, gcdMs])!;

        public float FreeMoveYalms(long castTimeMs, int gcdMs) =>
            (float)_freeMoveYalmsMethod.Invoke(null, [castTimeMs, gcdMs])!;

        public void ResetTuning() => _resetTuningMethod.Invoke(null, null);

        public object? GetProperty(object target, string name) =>
            target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target);

        public int GetIntProp(object target, string name) => (int)GetProperty(target, name)!;
    }
}
