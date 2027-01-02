using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// <see cref="SolverTuningProfile"/> 与 <see cref="SolverConfig.EffectiveTuning"/> 的默认值保真、
/// 安全回退、自定义覆盖传播与零堆分配测试。
/// </summary>
public sealed class SolverTuningProfileTests
{
    [Fact]
    public void DefaultProfile_MatchesExactLegacyConstants()
    {
        var def = SolverTuningProfile.Default;

        Assert.Equal(5.0f, def.L0.OuterRimAvoidanceDistanceYalms);
        Assert.Equal(1.5f, def.L0.OuterRimAvoidanceWeight);
        Assert.Equal(3.0f, def.L0.GeneralOuterRimAvoidanceDistanceYalms);
        Assert.Equal(0.6f, def.L0.GeneralOuterRimAvoidanceWeight);
        Assert.Equal(5.5f, def.L0.OuterRimGoalSuppressMarginYalms);
        Assert.Equal(2.85f, def.L0.DefaultStationRadiusYalms);
        Assert.Equal(0.02f, def.L0.DefaultStationStayToleranceYalms);
        Assert.Equal(50.0f, def.L0.DefaultStationCliffPenalty);
        Assert.Equal(15.0f, def.L0.SlidecastBudgetPenalty);
        Assert.Equal(6.0f, def.L0.BeyondRatchetPenalty);
        Assert.Equal(0.05f, def.L0.UnsafeMoveThresholdYalms);
        Assert.Equal(0.65f, def.L0.MinimaxWorstCaseAlpha);
        Assert.Equal(0.05f, def.L0.MinimaxMovePenaltyWeight);
        Assert.Equal(0.01f, def.L0.MinimaxTieBreakRawDistWeight);
        Assert.Equal(0.20f, def.L0.StochasticCvarTailMass);
        Assert.Equal(0.95f, def.L0.StochasticDistanceP95Quantile);
        Assert.Equal(128, def.L0.MaxL0Candidates);
        Assert.Equal(24, def.L0.MaxAftermathCandidates);
        Assert.Equal(20, def.L0.TopKLookaheadBudget);
        Assert.Equal(32, def.L0.MaxBranchCandidates);
        Assert.Equal(0.85f, def.L0.AftermathOverrideL0MarginYalms);
        Assert.Equal(2.2f, def.L0.AftermathMaxWaitSec);
        Assert.Equal(0.08f, def.L0.AftermathClearanceBufferSec);
        Assert.Equal(0.15f, def.L0.WaitTimeCostWeight);
        Assert.Equal(0.75f, def.L0.StageTransitionOverheadYalms);
        Assert.Equal(0.55f, def.L0.Stage2Discount);
        Assert.Equal(8.5f, def.L0.LookaheadWindowSec);
        Assert.Equal(1.35f, def.L0.WaveClusterSpanSec);
        Assert.Equal(0.85f, def.L0.DefaultStage1CostToGoWeight);
        Assert.Equal(12.0f, def.L0.DefaultMaxLongCastHorizonSec);
        Assert.Equal(5.5f, def.L0.MinBaseHorizonForLongCastExpansionSec);
        Assert.Equal(6.0f, def.L0.DetourRelaxTriggerDistYalms);
        Assert.Equal(3.5f, def.L0.DetourRelaxMinSavingsYalms);
        Assert.Equal(0.65f, def.L0.DetourRelaxMaxDistRatio);
        Assert.Equal(0.10f, def.L0.DetourRelaxHardMinSlackYalms);
        Assert.Equal(5.0f, def.L0.DetourRelaxHardMassiveSavingsYalms);
        Assert.Equal(0.55f, def.L0.DetourRelaxHardMassiveDistRatio);
        Assert.Equal(3.0f, def.L0.DetourRelaxMinRimClearanceYalms);
        Assert.Equal(0.5f, def.L0.DetourRelaxRimRegressionToleranceYalms);
        Assert.Equal(2.0f, def.L0.ImminentEvictionWindowSec);
        Assert.Equal(-0.01f, def.L0.ClearThreshold);
        Assert.Equal(8, def.L0.KnockbackRingCount);
        Assert.Equal(4, def.L0.CircleExitRayCount);
        Assert.Equal(0.02f, def.L0.CircleExitBoundarySlackYalms);

        Assert.Equal(64, def.Sipp.TimeBitCount);
        Assert.Equal(18.0f, def.Sipp.SearchPaddingYalms);
        Assert.Equal(30.0f, def.Sipp.OutsideArenaInclusionMaxDistYalms);
        Assert.Equal(1.5f, def.Sipp.GridMinPaddingScale);
        Assert.Equal(0.25f, def.Sipp.ResolutionBumpStepYalms);
        Assert.Equal(1.0f, def.Sipp.MinResolutionYalms);
        Assert.Equal(0.1f, def.Sipp.MinTimeStepSec);

        Assert.Equal(0.25f, def.Refiner.RefineStepYalms);
        Assert.Equal(6, def.Refiner.RefineMaxIterations);
        Assert.Equal(0.1f, def.Refiner.RefineStepDecayPerIter);
        Assert.Equal(0.30f, def.Refiner.ConcaveCornerExtraMarginYalms);
        Assert.Equal(0.08f, def.Refiner.TightCombatPushMarginYalms);
        Assert.Equal(0.05f, def.Refiner.DefaultPushMarginExtraYalms);
        Assert.Equal(0.05f, def.Refiner.TightCombatMinAcceptSdf);

        Assert.Equal(1.25f, def.Hysteresis.EmergencyHysteresisMarginYalms);
        Assert.Equal(6.0f, def.Hysteresis.EmergencyLargeJumpDistanceYalms);
        Assert.Equal(2.50f, def.Hysteresis.EmergencyLargeJumpMarginYalms);
        Assert.Equal(0.45f, def.Hysteresis.EmergencyMinCommitSec);
        Assert.Equal(1.25f, def.Hysteresis.EmergencyHysteresisWindowSec);
        Assert.Equal(0.50f, def.Hysteresis.EmergencyKeepCommittedMaxLossSdf);
        Assert.Equal(0.90f, def.Hysteresis.SafeTargetHysteresisBonusYalms);
        Assert.Equal(0.75f, def.Hysteresis.SafeTargetHysteresisMatchRadiusYalms);
        Assert.Equal(3.0f, def.Hysteresis.SafeTargetHysteresisFadeRadiusYalms);
        Assert.Equal(0.45f, def.Hysteresis.SafeTargetHysteresisDirBonusYalms);
        Assert.Equal(1.25f, def.Hysteresis.SafeTargetHysteresisReversalPenaltyYalms);
        Assert.Equal(1.5f, def.Hysteresis.SafeTargetHysteresisWindowSec);
        Assert.Equal(0.45f, def.Hysteresis.SafeTargetMinCommitSec);
        Assert.Equal(3.5f, def.Hysteresis.SafeTargetLargeJumpDistanceYalms);
        Assert.Equal(2.0f, def.Hysteresis.SafeTargetLargeJumpMarginYalms);
        Assert.Equal(1.6f, def.Hysteresis.SafeTargetCrossTierMarginYalms);
        Assert.Equal(2.8f, def.Hysteresis.SafeTargetWaitOverrideNonWaitMarginYalms);
        Assert.Equal(1.6f, def.Hysteresis.SafeTargetImminentWaitBlockSec);
        Assert.Equal(4.0f, def.Hysteresis.SafeTargetCommitOverrideCostYalms);
        Assert.Equal(1.0f, def.Hysteresis.SafeTargetSwitchResetRadiusYalms);
        Assert.Equal(0.50f, def.Hysteresis.SafeTargetFutureCostImproveYalms);
        Assert.Equal(0.05f, def.Hysteresis.SafeTargetFutureOverrideMarginYalms);

        Assert.Equal(0.060f, def.Turret.DefaultStopFlushMarginSec);
        Assert.Equal(0.035f, def.Turret.MinStopFlushMarginSec);
        Assert.Equal(0.100f, def.Turret.MaxStopFlushMarginSec);
        Assert.Equal(0.25f, def.Turret.PreferStaySoftSlackBonusSec);

        Assert.Equal(0.60f, def.Mobility.DefaultAnimationLockSec);
        Assert.Equal(1.5f, def.Mobility.AnimationLockCostRateYalms);
        Assert.Equal(1.5f, def.Mobility.EvadeMinImprovementYalms);
        Assert.Equal(6.0f, def.Mobility.EvadeMinWalkDistanceYalms);
        Assert.Equal(8.0f, def.Mobility.EvadeTargetAllyMinWalkDistanceYalms);
        Assert.Equal(5.0f, def.Mobility.EvadeMinDisplacementYalms);
        Assert.Equal(4.5f, def.Mobility.EvadeMinSavedWalkYalms);
        Assert.Equal(1.5f, def.Mobility.SurvivalMobilityMinWalkYalms);
        Assert.Equal(6.0f, def.Mobility.EvadeFixedDashMinWalkYalms);
        Assert.Equal(2.5f, def.Mobility.ReEngageMinSavedWalkYalms);
        Assert.Equal(4.5f, def.Mobility.ReEngageFixedDashMinSavedWalkYalms);
        Assert.Equal(0.5f, def.Mobility.ReEngageFixedDashInnerMarginYalms);
        Assert.Equal(1.0f, def.Mobility.ReEngageMinNetBenefitYalms);
        Assert.Equal(6.0f, def.Mobility.ReEngageGcdBonusYalms);
        Assert.Equal(3.0f, def.Mobility.DelayedReEngageMaxWaitSec);
        Assert.Equal(24, def.Mobility.MaxOptionCandidates);
        Assert.Equal(-0.01f, def.Mobility.ClearThreshold);
    }

    [Fact]
    public void DefaultAndPartialSolverConfig_FallbackToDefaultTuningSafely()
    {
        SolverConfig uninit = default;
        Assert.Equal(SolverTuningProfile.Default.L0.MaxL0Candidates, uninit.Tuning.L0.MaxL0Candidates);
        Assert.Equal(SolverTuningProfile.Default.Hysteresis.SafeTargetMinCommitSec, uninit.Tuning.Hysteresis.SafeTargetMinCommitSec);
        Assert.Equal(SolverTuningProfile.Default.Mobility.EvadeMinWalkDistanceYalms, uninit.Tuning.Mobility.EvadeMinWalkDistanceYalms);
        Assert.Equal(SolverTuningProfile.Default.Turret.DefaultStopFlushMarginSec, uninit.Tuning.Turret.DefaultStopFlushMarginSec);

        var partial = new SolverConfig { SafetyMarginYalms = 0.30f };
        Assert.Equal(SolverTuningProfile.Default.Sipp.SearchPaddingYalms, partial.Tuning.Sipp.SearchPaddingYalms);
        Assert.Equal(SolverTuningProfile.Default.Refiner.RefineMaxIterations, partial.Tuning.Refiner.RefineMaxIterations);
        Assert.Equal(SolverTuningProfile.Default.L0.AftermathMaxWaitSec, partial.Tuning.L0.AftermathMaxWaitSec);
    }

    [Fact]
    public void CustomTuningOverride_PreservedAcrossWithAndPropagatesToTurretEvaluatorAndSolver()
    {
        var customTurret = TurretTuning.Default with { PreferStaySoftSlackBonusSec = 1.25f };
        var customL0 = L0Tuning.Default with { MaxL0Candidates = 16 };
        var customTuning = SolverTuningProfile.Default with { L0 = customL0, Turret = customTurret };
        var cfg = SolverConfig.CasterTurret with { Tuning = customTuning };
        var copied = cfg with { SafetyMarginYalms = 0.40f };

        Assert.Equal(1.25f, copied.Tuning.Turret.PreferStaySoftSlackBonusSec);
        Assert.Equal(16, copied.Tuning.L0.MaxL0Candidates);

        var inputDefault = new TurretRegimeInput
        {
            TurretModeEnabled = true,
            HoldPolicyMode = TimelineTurretHoldMode.PreferStay,
            PlanNeedsMove = true,
            Tier = SolveTier.L0Analytic,
            EffectiveDeadlineSec = 5f,
            NowSec = 0f,
            BudgetSec = 0.45f,
            SlackSec = 0.20f,
            CastWaitSec = 0.50f,
        };
        Assert.False(TurretRegimeEvaluator.ShouldConsiderSlidecastRatchet(in inputDefault, out var defaultSlack));
        Assert.Equal(-0.05f, defaultSlack, precision: 4);

        var inputCustom = inputDefault with { PreferStaySoftSlackBonusSec = copied.Tuning.Turret.PreferStaySoftSlackBonusSec };
        Assert.True(TurretRegimeEvaluator.ShouldConsiderSlidecastRatchet(in inputCustom, out var customSlack));
        Assert.Equal(0.95f, customSlack, precision: 4);

        var ws = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var hazard = HazardPrimitive.CreateCircle(Vector2.Zero, 6f, startSec: 3.0f, endSec: 4.0f, id: 1u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];
        var player = SolverPlayerState.Standing(new Vector2(1f, 0f));

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in copied);
        Assert.True(res.PlanNeedsMove);
        Assert.True(res.EvaluatedCandidates <= 16, $"Expected <= 16 evaluated candidates under MaxL0Candidates=16, got {res.EvaluatedCandidates}");
    }

    [Fact]
    public void CustomTuningOverride_DoesNotBreakZeroAllocationOnSolve()
    {
        var ws = new SolverWorkspace();
        var solver = new HybridAvoidanceSolver();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var hazard = HazardPrimitive.CreateCircle(Vector2.Zero, 6f, startSec: 2.5f, endSec: 4.0f, id: 2u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];
        var player = SolverPlayerState.Standing(new Vector2(1f, 0f));
        var cfg = SolverConfig.Default with { Tuning = SolverTuningProfile.Default };

        // 预热 JIT 与内部缓冲。
        for (var i = 0; i < 4; i++)
        {
            solver.ResetHysteresis();
            _ = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 16; i++)
        {
            solver.ResetHysteresis();
            var t = cfg.Tuning;
            _ = t.L0.OuterRimAvoidanceDistanceYalms + t.Sipp.SearchPaddingYalms + t.Refiner.RefineStepYalms
                + t.Hysteresis.SafeTargetHysteresisWindowSec + t.Turret.DefaultStopFlushMarginSec
                + t.Mobility.EvadeMinWalkDistanceYalms;
            _ = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }
}
