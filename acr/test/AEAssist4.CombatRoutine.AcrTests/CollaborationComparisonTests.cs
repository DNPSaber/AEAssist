using AEAssist4.CombatRoutine.AcrTests.Collaboration.Comparison;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests;

/// <summary>B02 逐事件比较器与负对照：帧节奏覆盖、A/A 确定性、覆盖/误停/位置/分位数/分场差异与收益不得抵消失败。</summary>
public sealed class CollaborationComparisonTests
{
    [Fact]
    public void AaReplayIsDeterministicAndComparatorReportsNoDifference()
    {
        var scenario = CollaborationComparisonFixture.CreateCase(cadence: CollaborationFrameCadences.Fixed33Ms);
        var first = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.FullRun("A"));
        var second = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.FullRun("A"));

        Assert.Equal(first.Events, second.Events);
        Assert.Equal(first.Frames, second.Frames);
        Assert.Equal(first.Rpps, second.Rpps);
        Assert.Equal(first.TotalDamage, second.TotalDamage);
        Assert.Equal(first.RequiredInputs, second.Inputs);

        var report = CollaborationComparator.Compare([(first, second)]);
        var comparison = Assert.Single(report.Scenarios);
        Assert.True(report.Passed, FailureText(comparison));
        Assert.Empty(report.Failures);
        Assert.Empty(comparison.EventDifferences);
        Assert.Equal(1.0, comparison.BaselineMetrics.CoverageRate);
        Assert.Equal(1.0, comparison.CandidateMetrics.CoverageRate);
        Assert.Equal(4, comparison.CandidateMetrics.OpportunitiesMatched);
        Assert.Equal(0.0, comparison.Delta.RppsDelta);
        Assert.Equal(0.0, comparison.Delta.FalseStopMsDelta);
        Assert.Equal(0.0, comparison.Delta.MaxPositionDeviationYalms);
        Assert.Equal(0, comparison.Delta.AddedEvents);
        Assert.Equal(0, comparison.Delta.RemovedEvents);
        Assert.Equal(0, comparison.Delta.ChangedEvents);
        Assert.Equal(0, comparison.Delta.MissingInputs);
        Assert.False(comparison.Delta.JobVersionChanged);
    }

    [Fact]
    public void FixedCadencesAndSameMillisecondDoubleUpdatePreserveCoverageWithoutDuplicates()
    {
        var fixed16 = RunIdentical(CollaborationFrameCadences.Fixed16Ms);
        Assert.Equal(1.0, fixed16.Comparison.CandidateMetrics.CoverageRate);
        Assert.Equal(0, fixed16.Comparison.CandidateMetrics.AvoidableHits);
        Assert.Equal(0, fixed16.Comparison.CandidateMetrics.DuplicateRequests);
        Assert.Equal(0, fixed16.Comparison.CandidateMetrics.FalseStopFrames);
        Assert.Equal(16, fixed16.Comparison.CandidateMetrics.FrameGapMs.P50Ms);
        Assert.Equal(16, fixed16.Comparison.CandidateMetrics.FrameGapMs.MaxMs);
        Assert.True(fixed16.Comparison.CandidateMetrics.Requests >= 4);
        Assert.True(fixed16.Comparison.CandidateMetrics.LatencySamples >= 4);

        var fixed33 = RunIdentical(CollaborationFrameCadences.Fixed33Ms);
        Assert.Equal(1.0, fixed33.Comparison.CandidateMetrics.CoverageRate);
        Assert.Equal(0, fixed33.Comparison.CandidateMetrics.AvoidableHits);
        Assert.Equal(0, fixed33.Comparison.CandidateMetrics.DuplicateRequests);
        Assert.Equal(33, fixed33.Comparison.CandidateMetrics.FrameGapMs.P50Ms);
        Assert.Equal(fixed33.Comparison.CandidateMetrics.Requests, fixed33.Comparison.BaselineMetrics.Requests);

        var doubleUpdate = RunIdentical(CollaborationFrameCadences.SameMillisecondDoubleUpdate);
        Assert.Equal(1.0, doubleUpdate.Comparison.CandidateMetrics.CoverageRate);
        Assert.Equal(0, doubleUpdate.Comparison.CandidateMetrics.AvoidableHits);
        Assert.Equal(0, doubleUpdate.Comparison.CandidateMetrics.DuplicateRequests);
        Assert.Equal(fixed33.Comparison.CandidateMetrics.Requests, doubleUpdate.Comparison.CandidateMetrics.Requests);
        Assert.True(doubleUpdate.Candidate.Frames.Count > fixed33.Candidate.Frames.Count);
        var gaps = FrameGaps(doubleUpdate.Candidate);
        Assert.Contains(0L, gaps);
        Assert.Contains(33L, gaps);
    }

    [Fact]
    public void JitterBackgroundBlockingAndHighLatencyAreVisibleInMetricQuantiles()
    {
        var jitter = RunIdentical(CollaborationFrameCadences.Jitter);
        var jitterMetrics = jitter.Comparison.CandidateMetrics;
        Assert.Equal(1.0, jitterMetrics.CoverageRate);
        Assert.Equal(0, jitterMetrics.AvoidableHits);
        Assert.Equal(0, jitterMetrics.DuplicateRequests);
        Assert.True(FrameGaps(jitter.Candidate).Distinct().Count() > 3, "jitter should produce multiple distinct frame gaps");
        Assert.True(jitterMetrics.FrameGapMs.P95Ms > jitterMetrics.FrameGapMs.P50Ms, "jitter P95 frame gap should exceed P50");
        Assert.True(jitterMetrics.FrameGapMs.MaxMs >= 29);

        var blocking = RunIdentical(CollaborationFrameCadences.BackgroundBlocking);
        var blockingMetrics = blocking.Comparison.CandidateMetrics;
        Assert.Equal(1.0, blockingMetrics.CoverageRate);
        Assert.Equal(0, blockingMetrics.AvoidableHits);
        Assert.Equal(0, blockingMetrics.DuplicateRequests);
        Assert.True(blockingMetrics.FrameGapMs.MaxMs >= 700, $"expected a blocking gap >= 700ms, got {blockingMetrics.FrameGapMs.MaxMs}");
        Assert.True(blocking.Candidate.Frames.Count < CollaborationReplayHarness.BuildFrameTimes(CollaborationFrameCadences.Fixed16Ms, 9000).Count);

        var normal33 = RunIdentical(CollaborationFrameCadences.Fixed33Ms);
        var highLatency = RunIdentical(CollaborationFrameCadences.HighLatencyInput, effectLandDelayMs: 650);
        var highMetrics = highLatency.Comparison.CandidateMetrics;
        Assert.Equal(1.0, highMetrics.CoverageRate);
        Assert.Equal(0, highMetrics.AvoidableHits);
        Assert.Equal(0, highMetrics.DuplicateRequests);
        Assert.True(highMetrics.LatencySamples >= 4);
        Assert.True(highMetrics.LatencyMs.P50Ms >= 1000, $"expected high-latency P50 >= 1000ms, got {highMetrics.LatencyMs.P50Ms}");
        var latencyDelta = highMetrics.LatencyMs.P50Ms - normal33.Comparison.CandidateMetrics.LatencyMs.P50Ms;
        Assert.InRange(latencyDelta, 640.0, 660.0);
    }

    [Fact]
    public void ConservativeBaselineWithFullCandidateReportsPositiveBenefitAndPasses()
    {
        var scenario = CollaborationComparisonFixture.CreateCase(caseId: "blm-benefit", cadence: CollaborationFrameCadences.Fixed16Ms);
        var baseline = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.ConservativeRun("A", 1500));
        var candidate = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.FullRun("B"));

        var comparison = CollaborationComparator.CompareScenario(baseline, candidate);

        Assert.True(comparison.Passed, FailureText(comparison));
        Assert.Equal(1.0, comparison.BaselineMetrics.CoverageRate);
        Assert.Equal(1.0, comparison.CandidateMetrics.CoverageRate);
        Assert.True(comparison.BaselineMetrics.FalseStopMs > 1400, $"expected conservative baseline false stop > 1400ms, got {comparison.BaselineMetrics.FalseStopMs}");
        Assert.True(comparison.CandidateMetrics.FalseStopMs < 0.5);
        Assert.True(comparison.Delta.FalseStopMsDelta < -1400);
        Assert.True(comparison.Delta.RppsDelta > 0, "full candidate should out-damage conservative baseline");
        Assert.True(comparison.Delta.AddedEvents > 0);
        Assert.Equal(0, comparison.Delta.AddedAvoidableHits);
        Assert.Equal(0, comparison.Delta.DuplicateRequestsDelta);
        Assert.Equal(0.0, comparison.Delta.MaxPositionDeviationYalms);
    }

    [Fact]
    public void AddedAvoidableHitFailsEvenWhenAnotherFightImprovesOutput()
    {
        var failureCase = CollaborationComparisonFixture.CreateCase(caseId: "blm-extra-hit", cadence: CollaborationFrameCadences.Fixed33Ms);
        var baseline = CollaborationReplayHarness.Run(failureCase, CollaborationComparisonFixture.FullRun("A"));
        var candidate = CollaborationReplayHarness.Run(
            failureCase,
            new CollaborationReplayRun { Variant = "B", Policy = CollaborationReplayPolicy.SkipDodge("dodge-1") });

        var (report, benefit, failure) = CompareBenefitWith(baseline, candidate);

        Assert.True(HasFailure(failure, CollaborationFailureCode.AddedAvoidableHits), FailureText(failure));
        Assert.Equal(0, failure.BaselineMetrics.AvoidableHits);
        Assert.Equal(1, failure.CandidateMetrics.AvoidableHits);
        Assert.Equal(1, failure.Delta.AddedAvoidableHits);
        Assert.Equal(1.0, failure.BaselineMetrics.CoverageRate);
        Assert.Equal(0.75, failure.CandidateMetrics.CoverageRate);
        Assert.Equal(-0.25, failure.Delta.CoverageRateDelta);
        Assert.True(failure.Delta.MaxPositionDeviationYalms > 5, $"expected position deviation > 5 yalms, got {failure.Delta.MaxPositionDeviationYalms}");
        Assert.Contains(candidate.OpportunityResults, static r =>
            r.OpportunityId == "dodge-1" && r.State == CollaborationCoverageState.ResultMismatched);
        Assert.True(benefit.Passed);
    }

    [Fact]
    public void DuplicateRequestFailsEvenWhenAnotherFightImprovesOutput()
    {
        var failureCase = CollaborationComparisonFixture.CreateCase(caseId: "blm-duplicate-request", cadence: CollaborationFrameCadences.Fixed33Ms);
        var baseline = CollaborationReplayHarness.Run(failureCase, CollaborationComparisonFixture.FullRun("A"));
        var candidate = CollaborationReplayHarness.Run(
            failureCase,
            new CollaborationReplayRun { Variant = "B", Policy = CollaborationReplayPolicy.DuplicateRequest });

        var (report, benefit, failure) = CompareBenefitWith(baseline, candidate);

        Assert.True(HasFailure(failure, CollaborationFailureCode.AddedDuplicateRequests), FailureText(failure));
        Assert.Equal(0, failure.BaselineMetrics.DuplicateRequests);
        Assert.Equal(1, failure.CandidateMetrics.DuplicateRequests);
        Assert.Equal(1, failure.Delta.DuplicateRequestsDelta);
        Assert.True(failure.CandidateMetrics.Requests > failure.BaselineMetrics.Requests);
        Assert.Equal(0, failure.CandidateMetrics.AvoidableHits);
        Assert.Equal(1.0, failure.CandidateMetrics.CoverageRate);
        Assert.True(benefit.Passed);
    }

    [Fact]
    public void MissingInputFailsEvenWhenAnotherFightImprovesOutput()
    {
        var failureCase = CollaborationComparisonFixture.CreateCase(caseId: "blm-missing-input", cadence: CollaborationFrameCadences.Fixed33Ms);
        var baseline = CollaborationReplayHarness.Run(failureCase, CollaborationComparisonFixture.FullRun("A"));
        var candidate = CollaborationReplayHarness.Run(
            failureCase,
            new CollaborationReplayRun { Variant = "B", DropInputKey = CollaborationComparisonFixture.FindStatusInputKey() });

        var (report, benefit, failure) = CompareBenefitWith(baseline, candidate);

        Assert.True(HasFailure(failure, CollaborationFailureCode.MissingInputs), FailureText(failure));
        Assert.Equal(1, failure.Delta.MissingInputs);
        Assert.Equal(0, failure.Delta.ExtraInputs);
        Assert.Contains(failure.EventDifferences, static d =>
            d.Kind == CollaborationEventDifferenceKind.Removed && d.Key.EventId.StartsWith("input:", StringComparison.Ordinal));
        Assert.Equal(1.0, failure.CandidateMetrics.CoverageRate);
        Assert.Equal(0.0, failure.Delta.RppsDelta);
        Assert.Equal(0, failure.Delta.AddedAvoidableHits);
        Assert.True(benefit.Passed);
    }

    [Fact]
    public void MissingRetargetInputDropsActualCoverageAndIsClassifiedConditionNotMet()
    {
        var scenario = CollaborationComparisonFixture.CreateCase(caseId: "blm-missing-retarget", cadence: CollaborationFrameCadences.Fixed33Ms);
        var baseline = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.FullRun("A"));
        var candidate = CollaborationReplayHarness.Run(
            scenario,
            new CollaborationReplayRun { Variant = "B", DropInputKey = CollaborationComparisonFixture.FindRetargetInputKey() });

        var comparison = CollaborationComparator.CompareScenario(baseline, candidate);

        Assert.False(comparison.Passed);
        Assert.True(HasFailure(comparison, CollaborationFailureCode.MissingInputs), FailureText(comparison));
        Assert.True(HasFailure(comparison, CollaborationFailureCode.CoverageNotMet), FailureText(comparison));
        Assert.Equal(1, comparison.Delta.MissingInputs);
        Assert.Equal(1.0, comparison.BaselineMetrics.CoverageRate);
        Assert.Equal(0.75, comparison.CandidateMetrics.CoverageRate);
        Assert.Equal(-0.25, comparison.Delta.CoverageRateDelta);
        var result = candidate.OpportunityResults.Single(static result => result.OpportunityId == "gcd-after-retarget");
        Assert.Equal(CollaborationCoverageState.ConditionNotMet, result.State);
        Assert.True(candidate.Rpps < baseline.Rpps, "missing retarget input should lose the post-retarget GCDs");
    }

    [Fact]
    public void ReplacedJobVersionIsRejectedEvenWhenMetricsMatchAndAnotherFightImproves()
    {
        var failureCase = CollaborationComparisonFixture.CreateCase(caseId: "blm-job-version", cadence: CollaborationFrameCadences.Fixed33Ms);
        var baseline = CollaborationReplayHarness.Run(failureCase, CollaborationComparisonFixture.FullRun("A"));
        var candidate = CollaborationReplayHarness.Run(
            failureCase,
            new CollaborationReplayRun { Variant = "B", JobVersionOverride = CollaborationComparisonFixture.CandidateJobVersion });

        var (report, benefit, failure) = CompareBenefitWith(baseline, candidate);

        Assert.True(HasFailure(failure, CollaborationFailureCode.JobVersionMismatch), FailureText(failure));
        Assert.True(failure.Delta.JobVersionChanged);
        Assert.Equal(0, failure.Delta.AddedEvents);
        Assert.Equal(0, failure.Delta.RemovedEvents);
        Assert.Equal(0, failure.Delta.ChangedEvents);
        Assert.Equal(0, failure.Delta.AddedAvoidableHits);
        Assert.Equal(0.0, failure.Delta.RppsDelta);
        Assert.Equal(0.0, failure.Delta.MaxPositionDeviationYalms);
        Assert.Equal(1.0, failure.CandidateMetrics.CoverageRate);
        Assert.True(benefit.Passed);
    }

    [Fact]
    public void DeliberateStopIsMeasuredAsFalseStopOnlyWhenActionable()
    {
        var scenario = CollaborationComparisonFixture.CreateCase(caseId: "blm-false-stop", cadence: CollaborationFrameCadences.Fixed16Ms);
        var baseline = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.FullRun("A"));
        var candidate = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.ConservativeRun("B", 1500));

        var comparison = CollaborationComparator.CompareScenario(baseline, candidate);

        Assert.False(comparison.Passed);
        Assert.True(HasFailure(comparison, CollaborationFailureCode.FalseStopRegression), FailureText(comparison));
        Assert.Equal(0, comparison.BaselineMetrics.FalseStopFrames);
        Assert.True(comparison.CandidateMetrics.FalseStopMs > 1400, $"expected false stop > 1400ms, got {comparison.CandidateMetrics.FalseStopMs}");
        Assert.True(comparison.CandidateMetrics.FalseStopMs < 1600);
        Assert.True(comparison.Delta.FalseStopMsDelta > 1400);
        Assert.Equal(1.0, comparison.CandidateMetrics.CoverageRate);

        // 不可选中窗口内没有合法目标：帧存在但不是误停。
        var untargetableFrames = candidate.Frames.Where(static frame => frame.AtMs >= 3010 && frame.AtMs <= 4190).ToArray();
        Assert.NotEmpty(untargetableFrames);
        Assert.Contains(untargetableFrames, static frame =>
            !frame.LegalTarget && frame.Blocker == CollaborationBlocker.NoLegalTarget && !frame.FalseStop);
        // 停手窗口内每帧记误停；GCD 转好后不再误停。
        Assert.Contains(candidate.Frames, static frame => frame.AtMs < 1500 && frame.FalseStop);
        Assert.DoesNotContain(candidate.Frames, static frame => frame.AtMs >= 1504 && frame.FalseStop);
    }

    private static (CollaborationRunObservation Baseline, CollaborationRunObservation Candidate, CollaborationScenarioComparison Comparison) RunIdentical(
        string cadence,
        long effectLandDelayMs = 0)
    {
        var scenario = CollaborationComparisonFixture.CreateCase(cadence: cadence, effectLandDelayMs: effectLandDelayMs);
        var baseline = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.FullRun("A"));
        var candidate = CollaborationReplayHarness.Run(scenario, CollaborationComparisonFixture.FullRun("B"));
        var comparison = CollaborationComparator.CompareScenario(baseline, candidate);
        Assert.True(comparison.Passed, FailureText(comparison));
        Assert.Empty(comparison.EventDifferences);
        return (baseline, candidate, comparison);
    }

    private static (CollaborationComparisonReport Report, CollaborationScenarioComparison Benefit, CollaborationScenarioComparison Failure) CompareBenefitWith(
        CollaborationRunObservation failureBaseline,
        CollaborationRunObservation failureCandidate)
    {
        var benefitCase = CollaborationComparisonFixture.CreateCase(caseId: "blm-benefit", cadence: CollaborationFrameCadences.Fixed16Ms);
        var benefitBaseline = CollaborationReplayHarness.Run(benefitCase, CollaborationComparisonFixture.ConservativeRun("A", 1500));
        var benefitCandidate = CollaborationReplayHarness.Run(benefitCase, CollaborationComparisonFixture.FullRun("B"));

        var report = CollaborationComparator.Compare([(benefitBaseline, benefitCandidate), (failureBaseline, failureCandidate)]);

        Assert.False(report.Passed, "a failed scenario must not be offset by another scenario's benefit");
        Assert.True(report.Scenarios.Count == 2);
        Assert.Equal(1, report.FailedScenarioCount);
        var benefit = report.Scenarios[0];
        var failure = report.Scenarios[1];
        Assert.True(benefit.Passed, FailureText(benefit));
        Assert.True(benefit.Delta.RppsDelta > 0, "benefit scenario should report a positive rPPS delta");
        Assert.True(report.TotalRppsDelta > 0, "aggregate benefit should be recorded");
        Assert.True(report.HasAggregateBenefit);
        Assert.False(failure.Passed);
        Assert.NotEmpty(report.Failures);
        Assert.All(report.Failures, failureItem => Assert.Equal(failure.ScenarioKey, failureItem.ScenarioKey));
        return (report, benefit, failure);
    }

    private static List<long> FrameGaps(CollaborationRunObservation observation)
    {
        var gaps = new List<long>(Math.Max(0, observation.Frames.Count - 1));
        for (var index = 1; index < observation.Frames.Count; index++)
            gaps.Add(observation.Frames[index].AtMs - observation.Frames[index - 1].AtMs);
        return gaps;
    }

    private static bool HasFailure(CollaborationScenarioComparison comparison, CollaborationFailureCode code) =>
        comparison.Failures.Any(failure => failure.Code == code);

    private static string FailureText(CollaborationScenarioComparison comparison) =>
        comparison.Failures.Count == 0
            ? "no failures"
            : string.Join("; ", comparison.Failures.Select(static failure => $"{failure.Code}:{failure.Detail}"));
}
