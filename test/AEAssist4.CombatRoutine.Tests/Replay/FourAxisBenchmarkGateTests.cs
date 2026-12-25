using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Replay;

/// <summary>
/// 四轴基准门禁验收器（<see cref="FourAxisBenchmarkGate"/> / <see cref="FourAxisGateThresholds"/> /
/// <see cref="FourAxisGateReportFormatter"/>）业务行为与逐项归因回归测试。
/// </summary>
public sealed class FourAxisBenchmarkGateTests
{
    [Fact]
    public void Evaluate_PassesCleanMeleeReportAcrossAllFourAxes()
    {
        var report = BuildSampleReport(
            perspectiveJob: "Samurai",
            unplannedHits: 0,
            fatalViolations: 0,
            mandatoryGoalsTotal: 3,
            mandatoryGoalsSucceeded: 3,
            stayStillViolations: 0,
            lookAwayViolations: 0,
            gcdUptimeRatio: 0.96,
            involuntaryInterrupts: 0,
            outOfMeleeRangeRatio: 0.03,
            positionalAttempts: 10,
            positionalNaturalHits: 8,
            positionalTnHits: 2,
            priorityWindows: 2,
            switchP95Ms: 16.0,
            switchMaxMs: 32L,
            missedWindows: 0,
            totalMoveYalms: 18.0,
            oscillationRatio: 0.04,
            wastedMobility: 0,
            savedWalkYalms: 12.0,
            savedGcds: 0.80);

        var thresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.90,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.05,
            MinPositionalHitRate = 0.90,
            MaxTargetSwitchP95Ms = 50.0,
            MaxTargetSwitchMaxMs = 100L,
            MaxTotalMovedYalms = 25.0,
            MaxOscillationRatio = 0.10,
            MaxWastedMobilityActions = 0,
            MinEstimatedWalkDistanceSavedYalms = 10.0,
            MinEstimatedGcdsSaved = 0.50,
        };

        var result = FourAxisBenchmarkGate.Evaluate(report, thresholds);

        Assert.True(result.Passed);
        Assert.True(result.EvaluatedAsMeleeOrTank);
        Assert.True(result.MechanismPassed);
        Assert.True(result.OutputPassed);
        Assert.True(result.TargetSwitchPassed);
        Assert.True(result.MovementPassed);
        Assert.Empty(result.Failures);
        Assert.Equal(4, result.AxisVerdicts.Count);

        var json = FourAxisGateReportFormatter.ToJson(result);
        var roundTrip = FourAxisGateReportFormatter.GateResultFromJson(json);
        Assert.True(roundTrip.Passed);
        Assert.Equal("Samurai", roundTrip.PerspectiveJob);
        Assert.Contains("verdict=PASS", FourAxisGateReportFormatter.FormatGateSummary(result), StringComparison.Ordinal);
    }

    [Fact]
    public void Evaluate_AttributesFailuresPerAxisExplicitly()
    {
        var report = BuildSampleReport(
            perspectiveJob: "Monk",
            unplannedHits: 1,
            fatalViolations: 1,
            mandatoryGoalsTotal: 4,
            mandatoryGoalsSucceeded: 3,
            stayStillViolations: 1,
            lookAwayViolations: 2,
            gcdUptimeRatio: 0.72,
            involuntaryInterrupts: 2,
            outOfMeleeRangeRatio: 0.18,
            positionalAttempts: 10,
            positionalNaturalHits: 5,
            positionalTnHits: 1,
            priorityWindows: 2,
            switchP95Ms: 160.0,
            switchMaxMs: 240L,
            missedWindows: 1,
            totalMoveYalms: 42.0,
            oscillationRatio: 0.30,
            wastedMobility: 1,
            savedWalkYalms: 3.0,
            savedGcds: 0.10);

        var thresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.90,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.05,
            MinPositionalHitRate = 0.85,
            MaxTargetSwitchP95Ms = 100.0,
            MaxTargetSwitchMaxMs = 200L,
            MaxMissedPriorityWindows = 0,
            MaxTotalMovedYalms = 30.0,
            MaxOscillationRatio = 0.15,
            MaxWastedMobilityActions = 0,
            MinEstimatedWalkDistanceSavedYalms = 10.0,
            MinEstimatedGcdsSaved = 0.50,
        };

        var result = FourAxisBenchmarkGate.Evaluate(report, thresholds);

        Assert.False(result.Passed);
        Assert.False(result.MechanismPassed);
        Assert.False(result.OutputPassed);
        Assert.False(result.TargetSwitchPassed);
        Assert.False(result.MovementPassed);

        var failedKeys = result.Failures.Select(static f => f.MetricKey).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("mechanism.unplannedHits", failedKeys);
        Assert.Contains("mechanism.fatalViolations", failedKeys);
        Assert.Contains("mechanism.mandatoryGoalSuccessRate", failedKeys);
        Assert.Contains("mechanism.stayStillViolations", failedKeys);
        Assert.Contains("mechanism.lookAwayViolations", failedKeys);
        Assert.Contains("output.gcdUptimeRatio", failedKeys);
        Assert.Contains("output.involuntaryCastInterrupts", failedKeys);
        Assert.Contains("output.outOfMeleeRangeRatio", failedKeys);
        Assert.Contains("output.positionalHitRate", failedKeys);
        Assert.Contains("targetSwitch.missedWindows", failedKeys);
        Assert.Contains("targetSwitch.switchLatencyP95Ms", failedKeys);
        Assert.Contains("targetSwitch.switchLatencyMaxMs", failedKeys);
        Assert.Contains("movement.totalMoveDistanceYalms", failedKeys);
        Assert.Contains("movement.oscillationRatio", failedKeys);
        Assert.Contains("movement.wastedMobilityActionCount", failedKeys);
        Assert.Contains("movement.estimatedWalkDistanceSavedYalms", failedKeys);
        Assert.Contains("movement.estimatedGcdsSaved", failedKeys);

        var text = FourAxisGateReportFormatter.FormatGateSummary(result);
        Assert.Contains("verdict=FAIL", text, StringComparison.Ordinal);
        Assert.Contains("unplanned_hits_exceeded", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BlackMage", false)]
    [InlineData("Machinist", false)]
    [InlineData("WhiteMage", false)]
    [InlineData("Bard", false)]
    [InlineData("Samurai", true)]
    [InlineData("SAM", true)]
    [InlineData("Warrior", true)]
    [InlineData("PLD", true)]
    public void Evaluate_EnforcesOutOfMeleeRangeOnlyForMeleeAndTankRoles(string jobName, bool expectMeleeGate)
    {
        var report = BuildSampleReport(
            perspectiveJob: jobName,
            unplannedHits: 0,
            fatalViolations: 0,
            mandatoryGoalsTotal: 0,
            mandatoryGoalsSucceeded: 0,
            stayStillViolations: 0,
            lookAwayViolations: 0,
            gcdUptimeRatio: 0.98,
            involuntaryInterrupts: 0,
            outOfMeleeRangeRatio: 0.50,
            positionalAttempts: 0,
            positionalNaturalHits: 0,
            positionalTnHits: 0,
            priorityWindows: 0,
            switchP95Ms: 0.0,
            switchMaxMs: 0L,
            missedWindows: 0,
            totalMoveYalms: 10.0,
            oscillationRatio: 0.0,
            wastedMobility: 0,
            savedWalkYalms: 0.0,
            savedGcds: 0.0);

        var result = FourAxisBenchmarkGate.Evaluate(report, new FourAxisGateThresholds
        {
            MaxOutOfMeleeRangeRatio = 0.05,
        });

        Assert.Equal(expectMeleeGate, result.EvaluatedAsMeleeOrTank);
        Assert.Equal(!expectMeleeGate, result.Passed);
        var oorCheck = Assert.Single(result.Checks, static c => c.MetricKey == "output.outOfMeleeRangeRatio");
        Assert.Equal(!expectMeleeGate, oorCheck.Skipped);
        if (!expectMeleeGate)
            Assert.Equal("skipped_non_melee_role", oorCheck.ReasonCode);
    }

    [Fact]
    public void Compare_QuantifiesImprovementsAndEnforcesHardMechanismZeroRegressionGate()
    {
        var baseline = BuildSampleReport(
            perspectiveJob: "Samurai",
            unplannedHits: 0,
            fatalViolations: 0,
            mandatoryGoalsTotal: 2,
            mandatoryGoalsSucceeded: 2,
            stayStillViolations: 0,
            lookAwayViolations: 0,
            gcdUptimeRatio: 0.82,
            involuntaryInterrupts: 3,
            outOfMeleeRangeRatio: 0.20,
            positionalAttempts: 4,
            positionalNaturalHits: 3,
            positionalTnHits: 0,
            priorityWindows: 2,
            switchP95Ms: 160.0,
            switchMaxMs: 200L,
            missedWindows: 0,
            totalMoveYalms: 30.0,
            oscillationRatio: 0.12,
            wastedMobility: 0,
            savedWalkYalms: 0.0,
            savedGcds: 0.0);

        var improvedCandidate = BuildSampleReport(
            perspectiveJob: "Samurai",
            unplannedHits: 0,
            fatalViolations: 0,
            mandatoryGoalsTotal: 2,
            mandatoryGoalsSucceeded: 2,
            stayStillViolations: 0,
            lookAwayViolations: 0,
            gcdUptimeRatio: 0.94,
            involuntaryInterrupts: 0,
            outOfMeleeRangeRatio: 0.05,
            positionalAttempts: 4,
            positionalNaturalHits: 4,
            positionalTnHits: 0,
            priorityWindows: 2,
            switchP95Ms: 16.0,
            switchMaxMs: 16L,
            missedWindows: 0,
            totalMoveYalms: 18.0,
            oscillationRatio: 0.04,
            wastedMobility: 0,
            savedWalkYalms: 15.0,
            savedGcds: 1.0);

        var policy = new FourAxisComparisonGatePolicy
        {
            RequireMechanismZeroRegression = true,
            RequireCandidateMechanismZeroError = true,
            MinMoveDistanceReductionPct = 35.0,
            MinOutOfMeleeReductionPct = 70.0,
            MinCastInterruptReductionCount = 2,
            MinTargetSwitchP95ReductionMs = 120.0,
            MinWalkDistanceSavedGainYalms = 10.0,
        };

        var goodCmp = FourAxisBenchmarkGate.Compare(baseline, improvedCandidate, policy, "CMP_GOOD", "base", "cand");
        Assert.True(goodCmp.Passed);
        Assert.True(goodCmp.MechanismZeroRegressionPassed);
        Assert.Equal(40.0, goodCmp.Delta.MoveDistanceReductionPct, 2);
        Assert.Equal(75.0, goodCmp.Delta.OutOfMeleeReductionPct, 2);
        Assert.Equal(144.0, goodCmp.Delta.TargetSwitchP95ReductionMs, 2);
        Assert.Equal(3, goodCmp.Delta.CastInterruptReductionCount);
        Assert.Empty(goodCmp.Failures);

        var cmpJson = FourAxisGateReportFormatter.ToJson(goodCmp);
        var roundTrip = FourAxisGateReportFormatter.ComparisonFromJson(cmpJson);
        Assert.True(roundTrip.Passed);
        Assert.Equal(40.0, roundTrip.Delta.MoveDistanceReductionPct, 2);
        Assert.Contains("mechZeroReg=OK", FourAxisGateReportFormatter.FormatComparisonSummary(goodCmp), StringComparison.Ordinal);

        // 即使候选版移动距离与输出大幅提升，只要第一轴出现 1 次非预期受击，对比门禁必须立刻拦截！
        var regressedCandidate = improvedCandidate with
        {
            Mechanism = improvedCandidate.Mechanism with { UnplannedHits = 1 },
        };
        var badCmp = FourAxisBenchmarkGate.Compare(baseline, regressedCandidate, policy, "CMP_BAD", "base", "cand");
        Assert.False(badCmp.Passed);
        Assert.False(badCmp.MechanismZeroRegressionPassed);
        Assert.Contains(badCmp.Failures, static f => f.ReasonCode == "mechanism_unplanned_hits_regressed");
    }

    private static FourAxisEvaluationReport BuildSampleReport(
        string perspectiveJob,
        int unplannedHits,
        int fatalViolations,
        int mandatoryGoalsTotal,
        int mandatoryGoalsSucceeded,
        int stayStillViolations,
        int lookAwayViolations,
        double gcdUptimeRatio,
        int involuntaryInterrupts,
        double outOfMeleeRangeRatio,
        int positionalAttempts,
        int positionalNaturalHits,
        int positionalTnHits,
        int priorityWindows,
        double switchP95Ms,
        long switchMaxMs,
        int missedWindows,
        double totalMoveYalms,
        double oscillationRatio,
        int wastedMobility,
        double savedWalkYalms,
        double savedGcds)
    {
        var goalRate = mandatoryGoalsTotal > 0 ? (double)mandatoryGoalsSucceeded / mandatoryGoalsTotal : 1.0;
        var posTotal = positionalNaturalHits + positionalTnHits;
        var posHitRate = positionalAttempts > 0 ? (double)posTotal / positionalAttempts : 1.0;

        return new FourAxisEvaluationReport
        {
            FightKey = $"UNIT_{perspectiveJob}",
            EncounterKey = "unit-gate",
            PerspectiveJob = perspectiveJob,
            StrategyPresetId = "unit",
            DurationMs = 10_000L,
            TotalFrames = 200L,
            Mechanism = new MechanismReliabilityAxis
            {
                UnplannedHits = unplannedHits,
                FatalViolations = fatalViolations,
                MandatoryGoalsTotal = mandatoryGoalsTotal,
                MandatoryGoalsSucceeded = mandatoryGoalsSucceeded,
                MandatoryGoalSuccessRate = goalRate,
                StayStillViolations = stayStillViolations,
                LookAwayViolations = lookAwayViolations,
            },
            Output = new OutputRetentionAxis
            {
                BossTargetableMs = 10_000L,
                ActiveGcdMs = (long)Math.Round(10_000L * gcdUptimeRatio),
                GcdUptimeRatio = gcdUptimeRatio,
                TotalGcdCount = 4,
                TotalCastInterrupts = involuntaryInterrupts,
                InvoluntaryCastInterrupts = involuntaryInterrupts,
                UnforcedCastInterrupts = involuntaryInterrupts,
                OutOfMeleeRangeMs = (long)Math.Round(10_000L * outOfMeleeRangeRatio),
                OutOfMeleeRangeRatio = outOfMeleeRangeRatio,
                PositionalAttempts = positionalAttempts,
                PositionalNaturalHits = positionalNaturalHits,
                PositionalTrueNorthCoveredHits = positionalTnHits,
                PositionalHitRate = posHitRate,
            },
            TargetSwitch = new TargetSwitchAxis
            {
                PriorityTargetWindows = priorityWindows,
                SwitchedWindows = Math.Max(0, priorityWindows - missedWindows),
                HitWindows = Math.Max(0, priorityWindows - missedWindows),
                MissedWindows = missedWindows,
                SwitchLatencyP50Ms = switchP95Ms * 0.5,
                SwitchLatencyP95Ms = switchP95Ms,
                SwitchLatencyMaxMs = switchMaxMs,
                FirstHitLatencyP95Ms = switchP95Ms + 16.0,
                FirstHitLatencyMaxMs = switchMaxMs + 16L,
            },
            Movement = new MovementEfficiencyAxis
            {
                TotalMoveDistanceYalms = totalMoveYalms,
                WalkMoveDistanceYalms = totalMoveYalms,
                OscillationRatio = oscillationRatio,
                WastedMobilityActionCount = wastedMobility,
                EstimatedWalkDistanceSavedYalms = savedWalkYalms,
                EstimatedGcdsSaved = savedGcds,
            },
        };
    }
}
