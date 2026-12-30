namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>分场指标纯计算：覆盖、误停、重复请求、位置折线、延迟与帧间隔分位数（只读观察值，不驱动世界）。</summary>
public static class CollaborationMetrics
{
    /// <summary>默认重复请求判定窗口（毫秒）：同一动作在首个请求确认前再次发起即重复请求。</summary>
    public const double DefaultDuplicateRequestWindowMs = 250;

    /// <summary>最近秩分位数（P50/P95/P99/Max），输入为空时全部为 0。</summary>
    public static CollaborationQuantiles Quantiles(IReadOnlyList<long> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Count == 0)
            return new CollaborationQuantiles(0, 0, 0, 0, 0, 0);

        var sorted = new long[samples.Count];
        for (var index = 0; index < samples.Count; index++)
            sorted[index] = samples[index];
        Array.Sort(sorted);

        double Rank(double percentile)
        {
            var index = (int)Math.Ceiling(percentile / 100.0 * sorted.Length) - 1;
            return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
        }

        return new CollaborationQuantiles(sorted.Length, sorted[0], Rank(50), Rank(95), Rank(99), sorted[^1]);
    }

    /// <summary>按声明机会计算匹配数：某机会至少有 MinCount 个 ResultMatched 观察才算匹配。</summary>
    public static int CountMatchedOpportunities(CollaborationRunObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        var matched = 0;
        foreach (var opportunity in observation.DeclaredOpportunities)
        {
            var minimum = Math.Max(1, opportunity.MinCount);
            var count = 0;
            foreach (var result in observation.OpportunityResults)
                if (string.Equals(result.OpportunityId, opportunity.OpportunityId, StringComparison.Ordinal)
                    && result.State == CollaborationCoverageState.ResultMatched)
                    count++;
            if (count >= minimum)
                matched++;
        }

        return matched;
    }

    /// <summary>统计重复请求：同一 actor + 动作在窗口内再次发起请求的后续请求条数（无论是否被接受）。</summary>
    public static int CountDuplicateRequests(IReadOnlyList<CollaborationEvent> events, double windowMs = DefaultDuplicateRequestWindowMs)
    {
        ArgumentNullException.ThrowIfNull(events);
        var requests = new List<CollaborationEvent>();
        foreach (var item in events)
            if (item.Kind == CollaborationEventKind.Request)
                requests.Add(item);
        requests.Sort(static (left, right) =>
        {
            var cmp = left.AtMs.CompareTo(right.AtMs);
            return cmp != 0 ? cmp : left.Key.CompareTo(right.Key);
        });

        var duplicates = 0;
        var lastByActorAction = new Dictionary<(string Actor, uint ActionId), long>();
        foreach (var request in requests)
        {
            var key = (request.Key.Actor, request.ActionId);
            if (lastByActorAction.TryGetValue(key, out var lastAt) && request.AtMs - lastAt >= 0 && request.AtMs - lastAt < windowMs)
                duplicates++;
            lastByActorAction[key] = request.AtMs;
        }

        return duplicates;
    }

    /// <summary>累计自动步行折线长度（相邻帧位置二维欧氏距离之和）。</summary>
    public static double DistanceWalked(IReadOnlyList<CollaborationFrameSample> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var distance = 0.0;
        for (var index = 1; index < frames.Count; index++)
            distance += PlanarDistance(frames[index - 1].PlayerX, frames[index - 1].PlayerZ, frames[index].PlayerX, frames[index].PlayerZ);
        return distance;
    }

    /// <summary>按同时间戳帧比较位置轨迹：返回候选相对基线的最大偏差（yalms）与步行距离差。</summary>
    public static (double MaxDeviationYalms, double DistanceDeltaYalms) ComparePosition(
        IReadOnlyList<CollaborationFrameSample> baseline,
        IReadOnlyList<CollaborationFrameSample> candidate)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);
        var baselineByTime = new Dictionary<long, CollaborationFrameSample>();
        foreach (var frame in baseline)
            baselineByTime[frame.AtMs] = frame;

        var maxDeviation = 0.0;
        var matched = 0;
        foreach (var frame in candidate)
        {
            if (!baselineByTime.TryGetValue(frame.AtMs, out var baselineFrame))
                continue;
            matched++;
            maxDeviation = Math.Max(maxDeviation, PlanarDistance(baselineFrame.PlayerX, baselineFrame.PlayerZ, frame.PlayerX, frame.PlayerZ));
        }

        if (matched == 0)
        {
            var common = Math.Min(baseline.Count, candidate.Count);
            for (var index = 0; index < common; index++)
                maxDeviation = Math.Max(maxDeviation, PlanarDistance(baseline[index].PlayerX, baseline[index].PlayerZ, candidate[index].PlayerX, candidate[index].PlayerZ));
        }

        return (maxDeviation, DistanceWalked(candidate) - DistanceWalked(baseline));
    }

    /// <summary>计算单场全部可比较指标；声明机会为零时覆盖率为 0（未验证，不得按通过放行）。</summary>
    public static CollaborationFightMetrics ComputeMetrics(
        CollaborationRunObservation observation,
        double duplicateRequestWindowMs = DefaultDuplicateRequestWindowMs)
    {
        ArgumentNullException.ThrowIfNull(observation);
        var declared = observation.DeclaredOpportunities.Count;
        var matched = CountMatchedOpportunities(observation);
        var coverageRate = declared > 0 ? (double)matched / declared : 0.0;

        var requests = 0;
        var accepted = 0;
        var avoidableHits = 0;
        foreach (var item in observation.Events)
        {
            if (item.Kind == CollaborationEventKind.Request)
            {
                requests++;
                if (item.Accepted)
                    accepted++;
            }
            else if (item.Kind == CollaborationEventKind.AvoidableHit)
            {
                avoidableHits++;
            }
        }

        var falseStopFrames = 0;
        var falseStopMs = 0.0;
        var frameGaps = new List<long>(Math.Max(0, observation.Frames.Count - 1));
        for (var index = 0; index < observation.Frames.Count; index++)
        {
            var frame = observation.Frames[index];
            var nextGap = index + 1 < observation.Frames.Count ? observation.Frames[index + 1].AtMs - frame.AtMs : 0;
            if (index + 1 < observation.Frames.Count)
                frameGaps.Add(nextGap);
            if (!frame.FalseStop)
                continue;
            falseStopFrames++;
            falseStopMs += Math.Max(0, nextGap);
        }

        return new CollaborationFightMetrics(
            coverageRate,
            declared,
            matched,
            avoidableHits,
            requests,
            accepted,
            CountDuplicateRequests(observation.Events, duplicateRequestWindowMs),
            falseStopFrames,
            falseStopMs,
            observation.Rpps,
            observation.TotalDamage,
            DistanceWalked(observation.Frames),
            Quantiles(observation.LatencySamplesMs),
            Quantiles(frameGaps),
            observation.Inputs.Count,
            observation.RequiredInputs.Count,
            observation.LatencySamplesMs.Count);
    }

    private static double PlanarDistance(float ax, float az, float bx, float bz)
    {
        var dx = (double)ax - bx;
        var dz = (double)az - bz;
        return Math.Sqrt((dx * dx) + (dz * dz));
    }
}
