using System.Numerics;

namespace AEAssist4.CombatReplay.Adjudication;

/// <summary>
/// 回放仿真与真机实录决策对照摘要（量化走位计划偏差、槽位匹配率、非预期受击及轨迹平均距离差）。
/// </summary>
public sealed record LiveParitySummary(
    int LiveMovePlanCount,
    int MatchedMovePlanCount,
    float MedianTargetDeltaYalms,
    float P90TargetDeltaYalms,
    int LiveSlotAssignCount,
    int MatchedSlotAssignCount,
    int LiveUnplannedHitCount,
    int SimUnplannedHitCount,
    float MeanPlayerTrajectoryDeltaYalms);

/// <summary>
/// 真机实录决策与回放仿真逐帧对照器：
/// 记录仿真每帧位置、目标走位点、槽位分配、阶段名与受击计数，并叠加真机实录玩家轨迹，
/// 与日志中解析出的 <see cref="ReplayRecordedLiveDecision"/> 列表做时间对齐比对。
/// </summary>
public sealed class LiveParityComparator
{
    private const long MovePlanMatchWindowMs = 500L;
    private const float MovePlanMatchDistanceYalms = 3.0f;
    private const long SlotAssignMatchWindowMs = 1_000L;

    private readonly List<SimulatedFrameSample> _simFrames = [];
    private readonly List<LivePositionSample> _livePositions = [];
    private bool _simSorted = true;
    private bool _liveSorted = true;
    private int _latestSimUnplannedHits;

    /// <summary>清空全部已记录的仿真与实录采样。</summary>
    public void Reset()
    {
        _simFrames.Clear();
        _livePositions.Clear();
        _simSorted = true;
        _liveSorted = true;
        _latestSimUnplannedHits = 0;
    }

    /// <summary>记录一帧离线回放仿真状态。</summary>
    public void RecordSimulatedFrame(
        long elapsedMs,
        Vector2 simPlayerPosXZ,
        Vector2? simGoalTargetXZ,
        int? simAssignedSlot,
        string? simPhaseName,
        int simUnplannedHits)
    {
        if (_simFrames.Count > 0 && elapsedMs < _simFrames[^1].ElapsedMs)
            _simSorted = false;

        _simFrames.Add(new SimulatedFrameSample(
            elapsedMs,
            simPlayerPosXZ,
            simGoalTargetXZ,
            simAssignedSlot,
            simPhaseName,
            simUnplannedHits));

        if (simUnplannedHits > _latestSimUnplannedHits)
            _latestSimUnplannedHits = simUnplannedHits;
    }

    /// <summary>记录一条真机实录玩家位置采样，用于计算全轨迹平均偏差。</summary>
    public void RecordLivePlayerPosition(long elapsedMs, Vector2 livePlayerPosXZ)
    {
        if (!IsFinite(livePlayerPosXZ))
            return;

        if (_livePositions.Count > 0 && elapsedMs < _livePositions[^1].ElapsedMs)
            _liveSorted = false;

        _livePositions.Add(new LivePositionSample(elapsedMs, livePlayerPosXZ));
    }

    /// <summary>将真机实录决策序列与当前仿真采样序列对齐并生成量化对照摘要。</summary>
    public LiveParitySummary ComputeSummary(IReadOnlyList<ReplayRecordedLiveDecision> liveDecisions)
    {
        EnsureSorted();

        var liveMovePlanCount = 0;
        var matchedMovePlanCount = 0;
        var liveSlotAssignCount = 0;
        var matchedSlotAssignCount = 0;
        var liveUnplannedHitCount = 0;
        var moveTargetDeltas = new List<float>();

        if (liveDecisions is not null)
        {
            for (var i = 0; i < liveDecisions.Count; i++)
            {
                var decision = liveDecisions[i];
                if (decision is null || string.IsNullOrEmpty(decision.EventKind))
                    continue;

                if (decision.EventKind.Equals("trust.move.plan", StringComparison.OrdinalIgnoreCase))
                {
                    liveMovePlanCount++;
                    if (decision.TargetX.HasValue && decision.TargetZ.HasValue)
                    {
                        var liveTarget = new Vector2(decision.TargetX.Value, decision.TargetZ.Value);
                        if (IsFinite(liveTarget) && TryFindBestMoveTargetDelta(decision.ElapsedMs, liveTarget, out var bestDelta))
                        {
                            moveTargetDeltas.Add(bestDelta);
                            if (bestDelta <= MovePlanMatchDistanceYalms)
                                matchedMovePlanCount++;
                        }
                    }
                }
                else if (decision.EventKind.Equals("trust.slot.assign", StringComparison.OrdinalIgnoreCase)
                    || decision.EventKind.Equals("trust.slot.rebind", StringComparison.OrdinalIgnoreCase))
                {
                    liveSlotAssignCount++;
                    if (decision.SlotIndex.HasValue && HasMatchingAssignedSlot(decision.ElapsedMs, decision.SlotIndex.Value))
                        matchedSlotAssignCount++;
                }
                else if (decision.EventKind.Equals("trust.hit.unplanned", StringComparison.OrdinalIgnoreCase))
                {
                    liveUnplannedHitCount++;
                }
            }
        }

        moveTargetDeltas.Sort();
        var medianTargetDelta = ComputePercentile(moveTargetDeltas, 0.50f);
        var p90TargetDelta = ComputePercentile(moveTargetDeltas, 0.90f);
        var meanTrajectoryDelta = ComputeMeanTrajectoryDelta();

        return new LiveParitySummary(
            LiveMovePlanCount: liveMovePlanCount,
            MatchedMovePlanCount: matchedMovePlanCount,
            MedianTargetDeltaYalms: medianTargetDelta,
            P90TargetDeltaYalms: p90TargetDelta,
            LiveSlotAssignCount: liveSlotAssignCount,
            MatchedSlotAssignCount: matchedSlotAssignCount,
            LiveUnplannedHitCount: liveUnplannedHitCount,
            SimUnplannedHitCount: _latestSimUnplannedHits,
            MeanPlayerTrajectoryDeltaYalms: meanTrajectoryDelta);
    }

    private void EnsureSorted()
    {
        if (!_simSorted)
        {
            _simFrames.Sort(static (a, b) => a.ElapsedMs.CompareTo(b.ElapsedMs));
            _simSorted = true;
        }

        if (!_liveSorted)
        {
            _livePositions.Sort(static (a, b) => a.ElapsedMs.CompareTo(b.ElapsedMs));
            _liveSorted = true;
        }
    }

    private bool TryFindBestMoveTargetDelta(long elapsedMs, Vector2 liveTargetXZ, out float bestDelta)
    {
        bestDelta = float.PositiveInfinity;
        if (_simFrames.Count == 0)
            return false;

        var startIdx = LowerBoundSim(_simFrames, elapsedMs - MovePlanMatchWindowMs);
        var maxMs = elapsedMs + MovePlanMatchWindowMs;
        var found = false;

        for (var i = startIdx; i < _simFrames.Count; i++)
        {
            var sample = _simFrames[i];
            if (sample.ElapsedMs > maxMs)
                break;

            if (sample.GoalTargetXZ is not { } simGoal || !IsFinite(simGoal))
                continue;

            var delta = Vector2.Distance(simGoal, liveTargetXZ);
            if (delta < bestDelta)
            {
                bestDelta = delta;
                found = true;
            }
        }

        return found;
    }

    private bool HasMatchingAssignedSlot(long elapsedMs, int liveSlotIndex)
    {
        if (_simFrames.Count == 0)
            return false;

        var startIdx = LowerBoundSim(_simFrames, elapsedMs - SlotAssignMatchWindowMs);
        var maxMs = elapsedMs + SlotAssignMatchWindowMs;

        for (var i = startIdx; i < _simFrames.Count; i++)
        {
            var sample = _simFrames[i];
            if (sample.ElapsedMs > maxMs)
                break;

            if (sample.AssignedSlot.HasValue && sample.AssignedSlot.Value == liveSlotIndex)
                return true;
        }

        return false;
    }

    private float ComputeMeanTrajectoryDelta()
    {
        if (_livePositions.Count == 0 || _simFrames.Count == 0)
            return 0f;

        var minSimMs = _simFrames[0].ElapsedMs;
        var maxSimMs = _simFrames[^1].ElapsedMs;
        double sumDelta = 0.0;
        var sampleCount = 0;
        var simCursor = 0;

        for (var i = 0; i < _livePositions.Count; i++)
        {
            var live = _livePositions[i];
            if (live.ElapsedMs < minSimMs || live.ElapsedMs > maxSimMs)
                continue;

            while (simCursor + 1 < _simFrames.Count && _simFrames[simCursor + 1].ElapsedMs < live.ElapsedMs)
                simCursor++;

            var simPos = InterpolateSimPosition(simCursor, live.ElapsedMs);
            if (!IsFinite(simPos))
                continue;

            sumDelta += Vector2.Distance(simPos, live.PosXZ);
            sampleCount++;
        }

        return sampleCount > 0 ? (float)(sumDelta / sampleCount) : 0f;
    }

    private Vector2 InterpolateSimPosition(int cursor, long targetMs)
    {
        var a = _simFrames[cursor];
        if (cursor + 1 >= _simFrames.Count || targetMs <= a.ElapsedMs)
            return a.PlayerPosXZ;

        var b = _simFrames[cursor + 1];
        if (targetMs >= b.ElapsedMs || b.ElapsedMs <= a.ElapsedMs)
            return b.PlayerPosXZ;

        var t = (float)(targetMs - a.ElapsedMs) / (b.ElapsedMs - a.ElapsedMs);
        return Vector2.Lerp(a.PlayerPosXZ, b.PlayerPosXZ, t);
    }

    private static int LowerBoundSim(List<SimulatedFrameSample> list, long targetMs)
    {
        var lo = 0;
        var hi = list.Count;
        while (lo < hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            if (list[mid].ElapsedMs < targetMs)
                lo = mid + 1;
            else
                hi = mid;
        }

        return lo;
    }

    private static float ComputePercentile(List<float> sortedValues, float percentile)
    {
        if (sortedValues.Count == 0)
            return 0f;
        if (sortedValues.Count == 1)
            return sortedValues[0];

        var idx = Math.Clamp(percentile, 0f, 1f) * (sortedValues.Count - 1);
        var lo = (int)MathF.Floor(idx);
        var hi = (int)MathF.Ceiling(idx);
        if (lo == hi)
            return sortedValues[lo];

        var frac = idx - lo;
        return sortedValues[lo] + ((sortedValues[hi] - sortedValues[lo]) * frac);
    }

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    private readonly record struct SimulatedFrameSample(
        long ElapsedMs,
        Vector2 PlayerPosXZ,
        Vector2? GoalTargetXZ,
        int? AssignedSlot,
        string? PhaseName,
        int UnplannedHits);

    private readonly record struct LivePositionSample(long ElapsedMs, Vector2 PosXZ);
}
