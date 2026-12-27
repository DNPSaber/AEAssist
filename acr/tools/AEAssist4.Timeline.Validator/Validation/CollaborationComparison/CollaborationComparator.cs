namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// 逐事件比较器：按 run + phaseVisit + eventId + occurrence + actor 对齐 A/B 观察，
/// 逐场校验身份、输入完整性、新增可避免受击、重复请求、误停与声明机会覆盖。
/// 任一场景失败即整份失败，其他场景的 rPPS/覆盖收益只展示、不抵消失败。
/// </summary>
public static class CollaborationComparator
{
    /// <summary>比较一组 A/B 配对；空配对得到失败报告（未验证不得放行）。</summary>
    public static CollaborationComparisonReport Compare(
        IReadOnlyList<(CollaborationRunObservation Baseline, CollaborationRunObservation Candidate)> pairs,
        CollaborationComparisonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        var scenarios = new List<CollaborationScenarioComparison>(pairs.Count);
        foreach (var pair in pairs)
            scenarios.Add(CompareScenario(pair.Baseline, pair.Candidate, options));
        var failures = new List<CollaborationFailure>();
        foreach (var scenario in scenarios)
            failures.AddRange(scenario.Failures);
        return new CollaborationComparisonReport(scenarios, failures);
    }

    /// <summary>比较一对基线与候选观察，返回逐场结论、失败明细、指标差异与逐事件差异。</summary>
    public static CollaborationScenarioComparison CompareScenario(
        CollaborationRunObservation baseline,
        CollaborationRunObservation candidate,
        CollaborationComparisonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);

        var scenarioKey = $"{baseline.Identity.CaseId}/{baseline.Identity.FightKey}/{baseline.Identity.FrameCadence}";
        var failures = new List<CollaborationFailure>();
        void Fail(CollaborationFailureCode code, string detail) => failures.Add(new CollaborationFailure(scenarioKey, code, detail));

        // ── 身份：除 Variant 外必须完全一致；职业/职业版本变化单独归因 ───────────────
        var identityMismatches = new List<string>();
        if (!string.Equals(baseline.Identity.Run, candidate.Identity.Run, StringComparison.Ordinal))
            identityMismatches.Add("run");
        if (!string.Equals(baseline.Identity.CaseId, candidate.Identity.CaseId, StringComparison.Ordinal))
            identityMismatches.Add("caseId");
        if (!string.Equals(baseline.Identity.FightKey, candidate.Identity.FightKey, StringComparison.Ordinal))
            identityMismatches.Add("fightKey");
        if (!string.Equals(baseline.Identity.FrameCadence, candidate.Identity.FrameCadence, StringComparison.Ordinal))
            identityMismatches.Add("frameCadence");
        if (!string.Equals(baseline.Identity.HostVersion, candidate.Identity.HostVersion, StringComparison.Ordinal))
            identityMismatches.Add("hostVersion");
        if (!string.Equals(baseline.Identity.ContentVersion, candidate.Identity.ContentVersion, StringComparison.Ordinal))
            identityMismatches.Add("contentVersion");
        if (baseline.Identity.Level != candidate.Identity.Level)
            identityMismatches.Add("level");
        if (baseline.Identity.GearSkillSpeed != candidate.Identity.GearSkillSpeed)
            identityMismatches.Add("gearSkillSpeed");
        if (baseline.Identity.Seed != candidate.Identity.Seed)
            identityMismatches.Add("seed");
        if (identityMismatches.Count > 0)
            Fail(CollaborationFailureCode.IdentityMismatch, string.Join(",", identityMismatches));

        var jobVersionChanged = baseline.Identity.Job != candidate.Identity.Job
            || !string.Equals(baseline.Identity.JobVersion, candidate.Identity.JobVersion, StringComparison.Ordinal);
        if (jobVersionChanged)
            Fail(
                CollaborationFailureCode.JobVersionMismatch,
                $"baseline={baseline.Identity.Job}@{baseline.Identity.JobVersion} candidate={candidate.Identity.Job}@{candidate.Identity.JobVersion}");

        // ── 逐事件对齐 ────────────────────────────────────────────────────────
        var baselineByKey = IndexEvents(baseline.Events);
        var candidateByKey = IndexEvents(candidate.Events);
        var differences = new List<CollaborationEventDifference>();
        foreach (var key in candidateByKey.Keys)
        {
            if (!baselineByKey.ContainsKey(key))
                differences.Add(new CollaborationEventDifference(CollaborationEventDifferenceKind.Added, key, null, candidateByKey[key], "event only in candidate"));
        }

        foreach (var key in baselineByKey.Keys)
        {
            if (!candidateByKey.ContainsKey(key))
                differences.Add(new CollaborationEventDifference(CollaborationEventDifferenceKind.Removed, key, baselineByKey[key], null, "event only in baseline"));
        }

        differences.Sort(static (left, right) =>
        {
            var cmp = left.Kind.CompareTo(right.Kind);
            return cmp != 0 ? cmp : left.Key.CompareTo(right.Key);
        });

        var changed = new List<CollaborationEventDifference>();
        foreach (var pair in baselineByKey)
        {
            if (!candidateByKey.TryGetValue(pair.Key, out var candidateEvent))
                continue;
            var detail = DescribeDifference(pair.Value, candidateEvent);
            if (detail is not null)
                changed.Add(new CollaborationEventDifference(CollaborationEventDifferenceKind.Changed, pair.Key, pair.Value, candidateEvent, detail));
        }

        changed.Sort(static (left, right) => left.Key.CompareTo(right.Key));
        differences.AddRange(changed);

        // ── 输入完整性：冻结输入序列，缺一条输入即失败，多一条同样失败 ───────────────
        var baselineInputs = ToSet(baseline.Inputs);
        var candidateInputs = ToSet(candidate.Inputs);
        var missingInputs = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var input in baseline.Inputs)
            if (!candidateInputs.Contains(input))
                missingInputs.Add(input);
        foreach (var required in baseline.RequiredInputs.Concat(candidate.RequiredInputs))
            if (!candidateInputs.Contains(required))
                missingInputs.Add(required);
        if (missingInputs.Count > 0)
            Fail(CollaborationFailureCode.MissingInputs, string.Join(",", missingInputs));

        var extraInputs = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var input in candidate.Inputs)
            if (!baselineInputs.Contains(input))
                extraInputs.Add(input);
        if (extraInputs.Count > 0)
            Fail(CollaborationFailureCode.ExtraInputs, string.Join(",", extraInputs));

        // ── 分场指标 ──────────────────────────────────────────────────────────
        var window = options?.DuplicateRequestWindowMs ?? CollaborationMetrics.DefaultDuplicateRequestWindowMs;
        var baselineMetrics = CollaborationMetrics.ComputeMetrics(baseline, window);
        var candidateMetrics = CollaborationMetrics.ComputeMetrics(candidate, window);

        // 重复请求：不得新增（允许候选消除基线已有的重复请求）。
        if (candidateMetrics.DuplicateRequests > baselineMetrics.DuplicateRequests)
            Fail(
                CollaborationFailureCode.AddedDuplicateRequests,
                $"{baselineMetrics.DuplicateRequests}->{candidateMetrics.DuplicateRequests}");

        // 可避免受击集合：按事件键做集合差，任一新增即失败，与总伤害/覆盖无关。
        var baselineHits = new HashSet<CollaborationEventKey>();
        foreach (var item in baseline.Events)
            if (item.Kind == CollaborationEventKind.AvoidableHit)
                baselineHits.Add(item.Key);
        var addedHits = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var item in candidate.Events)
            if (item.Kind == CollaborationEventKind.AvoidableHit && !baselineHits.Contains(item.Key))
                addedHits.Add(item.Key.ToString());
        if (addedHits.Count > 0)
            Fail(CollaborationFailureCode.AddedAvoidableHits, string.Join(",", addedHits));

        // 误停：只统计可行动、GCD 未活跃且未被手操/动画锁/无合法动作排除的帧。
        if (candidateMetrics.FalseStopMs > baselineMetrics.FalseStopMs + 0.5)
            Fail(
                CollaborationFailureCode.FalseStopRegression,
                $"{baselineMetrics.FalseStopMs:F1}ms->{candidateMetrics.FalseStopMs:F1}ms");

        // ── 声明机会与实际覆盖：基线未验证、候选未覆盖/结果不符均失败 ───────────────
        if (baseline.DeclaredOpportunities.Count == 0)
            Fail(CollaborationFailureCode.NoDeclaredOpportunities, "baseline declares no opportunity");

        var baselineMissingRequired = new List<string>();
        foreach (var required in baseline.RequiredInputs)
            if (!baselineInputs.Contains(required))
                baselineMissingRequired.Add(required);
        if (baselineMissingRequired.Count > 0)
            Fail(CollaborationFailureCode.BaselineUnverified, $"missing baseline inputs: {string.Join(",", baselineMissingRequired)}");

        var baselineUnmet = UnmetOpportunities(baseline);
        if (baselineUnmet.Count > 0)
            Fail(CollaborationFailureCode.BaselineUnverified, DescribeUnmet(baselineUnmet));

        var candidateUnmet = UnmetOpportunities(candidate);
        if (candidateUnmet.Count > 0)
        {
            var mismatched = false;
            foreach (var result in candidateUnmet)
                if (result.State is CollaborationCoverageState.ResultMismatched or CollaborationCoverageState.Triggered)
                    mismatched = true;
            Fail(
                mismatched ? CollaborationFailureCode.CoverageMismatch : CollaborationFailureCode.CoverageNotMet,
                DescribeUnmet(candidateUnmet));
        }

        // ── 位置与分位数差异 ──────────────────────────────────────────────────
        var (maxDeviation, distanceDelta) = CollaborationMetrics.ComparePosition(baseline.Frames, candidate.Frames);
        var delta = new CollaborationFightDelta(
            candidateMetrics.CoverageRate - baselineMetrics.CoverageRate,
            candidateMetrics.AvoidableHits - baselineMetrics.AvoidableHits,
            addedHits.Count,
            candidateMetrics.DuplicateRequests - baselineMetrics.DuplicateRequests,
            candidateMetrics.FalseStopFrames - baselineMetrics.FalseStopFrames,
            candidateMetrics.FalseStopMs - baselineMetrics.FalseStopMs,
            candidateMetrics.Rpps - baselineMetrics.Rpps,
            distanceDelta,
            maxDeviation,
            candidateMetrics.LatencyMs.P50Ms - baselineMetrics.LatencyMs.P50Ms,
            candidateMetrics.LatencyMs.P95Ms - baselineMetrics.LatencyMs.P95Ms,
            candidateMetrics.LatencyMs.P99Ms - baselineMetrics.LatencyMs.P99Ms,
            candidateMetrics.FrameGapMs.P50Ms - baselineMetrics.FrameGapMs.P50Ms,
            candidateMetrics.FrameGapMs.P95Ms - baselineMetrics.FrameGapMs.P95Ms,
            missingInputs.Count,
            extraInputs.Count,
            CountAdded(differences),
            CountRemoved(differences),
            changed.Count,
            jobVersionChanged);

        return new CollaborationScenarioComparison(
            scenarioKey,
            baseline.Identity,
            candidate.Identity,
            failures.Count == 0,
            failures,
            baselineMetrics,
            candidateMetrics,
            delta,
            differences);
    }

    private static Dictionary<CollaborationEventKey, CollaborationEvent> IndexEvents(IReadOnlyList<CollaborationEvent> events)
    {
        var map = new Dictionary<CollaborationEventKey, CollaborationEvent>(events.Count);
        foreach (var item in events)
            map[item.Key] = item;
        return map;
    }

    private static HashSet<string> ToSet(IReadOnlyList<string> values)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
            set.Add(value);
        return set;
    }

    private static int CountAdded(IReadOnlyList<CollaborationEventDifference> differences)
    {
        var count = 0;
        foreach (var difference in differences)
            if (difference.Kind == CollaborationEventDifferenceKind.Added)
                count++;
        return count;
    }

    private static int CountRemoved(IReadOnlyList<CollaborationEventDifference> differences)
    {
        var count = 0;
        foreach (var difference in differences)
            if (difference.Kind == CollaborationEventDifferenceKind.Removed)
                count++;
        return count;
    }

    private static string? DescribeDifference(CollaborationEvent baseline, CollaborationEvent candidate)
    {
        var parts = new List<string>();
        if (baseline.AtMs != candidate.AtMs)
            parts.Add($"atMs {baseline.AtMs}->{candidate.AtMs}");
        if (baseline.Kind != candidate.Kind)
            parts.Add($"kind {baseline.Kind}->{candidate.Kind}");
        if (baseline.ActionId != candidate.ActionId)
            parts.Add($"actionId {baseline.ActionId}->{candidate.ActionId}");
        if (baseline.TargetObjectId != candidate.TargetObjectId)
            parts.Add($"target {baseline.TargetObjectId}->{candidate.TargetObjectId}");
        if (baseline.Accepted != candidate.Accepted)
            parts.Add($"accepted {baseline.Accepted}->{candidate.Accepted}");
        if (baseline.Amount != candidate.Amount)
            parts.Add($"amount {baseline.Amount}->{candidate.Amount}");
        if (!string.Equals(baseline.Label, candidate.Label, StringComparison.Ordinal))
            parts.Add($"label {baseline.Label}->{candidate.Label}");
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    private static List<CollaborationOpportunityResult> UnmetOpportunities(CollaborationRunObservation observation)
    {
        var unmet = new List<CollaborationOpportunityResult>();
        foreach (var opportunity in observation.DeclaredOpportunities)
        {
            var minimum = Math.Max(1, opportunity.MinCount);
            var matched = 0;
            var results = new List<CollaborationOpportunityResult>();
            foreach (var result in observation.OpportunityResults)
            {
                if (!string.Equals(result.OpportunityId, opportunity.OpportunityId, StringComparison.Ordinal))
                    continue;
                results.Add(result);
                if (result.State == CollaborationCoverageState.ResultMatched)
                    matched++;
            }

            if (matched >= minimum)
                continue;
            if (results.Count == 0)
            {
                unmet.Add(new CollaborationOpportunityResult(opportunity.OpportunityId, CollaborationCoverageState.NotProvided, "no opportunity result recorded"));
                continue;
            }

            var worst = results[0];
            foreach (var result in results)
                if (Severity(result.State) > Severity(worst.State))
                    worst = result;
            unmet.Add(worst);
        }

        return unmet;
    }

    private static int Severity(CollaborationCoverageState state) => state switch
    {
        CollaborationCoverageState.ResultMismatched => 4,
        CollaborationCoverageState.Triggered => 3,
        CollaborationCoverageState.NotProvided => 2,
        CollaborationCoverageState.ConditionNotMet => 1,
        _ => 0
    };

    private static string DescribeUnmet(IReadOnlyList<CollaborationOpportunityResult> unmet)
    {
        var parts = new List<string>(unmet.Count);
        foreach (var result in unmet)
            parts.Add($"{result.OpportunityId}={result.State}");
        return string.Join("; ", parts);
    }
}
