using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay.Optimize;

/// <summary>炮台分析挖掘输入战斗项（必须显式携带切分标签以防泄露 Holdout）。</summary>
public sealed record TurretAnalysisInputFight(
    EncounterTape Tape,
    string SplitLabel,
    string FightKey = "");

/// <summary>从副本时间轴解析出的阶段对齐元数据。</summary>
public sealed record EncounterPhaseDefinition(
    string PhaseId,
    long ExpectedDurationMs);

/// <summary>单个 1000ms 阶段相对时间桶的走位与读条需求统计。</summary>
public sealed record TurretTimeBucket
{
    /// <summary>相对阶段起点偏移（毫秒）。</summary>
    [JsonPropertyName("offsetMs")]
    public long OffsetMs { get; init; }

    /// <summary>桶宽（毫秒，默认 1000）。</summary>
    [JsonPropertyName("windowMs")]
    public long WindowMs { get; init; } = 1000L;

    /// <summary>参与统计的训练场次数。</summary>
    [JsonPropertyName("sampleCount")]
    public int SampleCount { get; init; }

    /// <summary>该时间窗内发生显著移动（&gt;= 0.5y）的概率（0.0..1.0）。</summary>
    [JsonPropertyName("pMove")]
    public double MoveProbability { get; init; }

    /// <summary>位移距离中位数（yalms）。</summary>
    [JsonPropertyName("d50Yalms")]
    public double DisplacementP50Yalms { get; init; }

    /// <summary>位移距离 P95（yalms）。</summary>
    [JsonPropertyName("d95Yalms")]
    public double DisplacementP95Yalms { get; init; }

    /// <summary>未来 20 秒持续留在 3.0y 魔纹圈内的概率（0.0..1.0）。</summary>
    [JsonPropertyName("pLl20s")]
    public double LeyLines20sProbability { get; init; }

    /// <summary>该桶内平均读条/施法事件数。</summary>
    [JsonPropertyName("avgCastEvents")]
    public double AvgCastEvents { get; init; }

    /// <summary>是否倾向读条站桩。</summary>
    [JsonPropertyName("castDemand")]
    public bool CastDemand { get; init; }

    /// <summary>是否需要瞬发机动资源。</summary>
    [JsonPropertyName("instantDemand")]
    public bool InstantDemand { get; init; }

    /// <summary>需求分级（stationary / micro / instant / heavy）。</summary>
    [JsonPropertyName("demandTier")]
    public string DemandTier { get; init; } = "stationary";

    /// <summary>训练集中该窗常见锚点 X 坐标（中位数）。</summary>
    [JsonPropertyName("anchorX")]
    public double AnchorX { get; init; }

    /// <summary>训练集中该窗常见锚点 Z 坐标（中位数）。</summary>
    [JsonPropertyName("anchorZ")]
    public double AnchorZ { get; init; }

    /// <summary>训练样本距锚点的 P95 离散半径（yalms）。</summary>
    [JsonPropertyName("anchorSpreadYalms")]
    public double AnchorSpreadYalms { get; init; }
}

/// <summary>阶段内连续高机动或魔纹窗口摘要。</summary>
public sealed record TurretPhaseWindow(
    [property: JsonPropertyName("startOffsetMs")] long StartOffsetMs,
    [property: JsonPropertyName("endOffsetMs")] long EndOffsetMs,
    [property: JsonPropertyName("peakScore")] double PeakScore);

/// <summary>单个阶段的炮台分析聚合报告。</summary>
public sealed record PhaseTurretSummary
{
    /// <summary>阶段 ID（来自副本时间轴 phaseGraph）。</summary>
    [JsonPropertyName("phaseId")]
    public string PhaseId { get; init; } = string.Empty;

    /// <summary>阶段期望时长（毫秒）。</summary>
    [JsonPropertyName("expectedDurationMs")]
    public long ExpectedDurationMs { get; init; }

    /// <summary>覆盖该阶段的训练场次数。</summary>
    [JsonPropertyName("fightCount")]
    public int FightCount { get; init; }

    /// <summary>时间桶数量。</summary>
    [JsonPropertyName("bucketCount")]
    public int BucketCount { get; init; }

    /// <summary>全阶段平均移动概率。</summary>
    [JsonPropertyName("avgMoveProbability")]
    public double AvgMoveProbability { get; init; }

    /// <summary>低机动站桩桶占比（pMove &lt; 0.25）。</summary>
    [JsonPropertyName("stationaryBucketRatio")]
    public double StationaryBucketRatio { get; init; }

    /// <summary>阶段常见安全/站桩锚点 X。</summary>
    [JsonPropertyName("commonAnchorX")]
    public double CommonAnchorX { get; init; }

    /// <summary>阶段常见安全/站桩锚点 Z。</summary>
    [JsonPropertyName("commonAnchorZ")]
    public double CommonAnchorZ { get; init; }

    /// <summary>连续高机动窗口（pMove &gt;= 0.50）。</summary>
    [JsonPropertyName("highMoveWindows")]
    public IReadOnlyList<TurretPhaseWindow> HighMoveWindows { get; init; } = [];

    /// <summary>推荐黑魔纹窗口（pLl20s &gt;= 0.70）。</summary>
    [JsonPropertyName("leyLinesWindows")]
    public IReadOnlyList<TurretPhaseWindow> LeyLinesWindows { get; init; } = [];

    /// <summary>1000ms 阶段相对统计桶列表。</summary>
    [JsonPropertyName("buckets")]
    public IReadOnlyList<TurretTimeBucket> Buckets { get; init; } = [];
}

/// <summary>构建期离线挖掘报告（<c>turret-analysis.json</c>，严禁游戏运行时加载）。</summary>
public sealed record TurretAnalysisReport
{
    /// <summary>报告格式版本号。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    /// <summary>仅限构建期辅助作者编写时间轴脚本，运行时绝不加载。</summary>
    [JsonPropertyName("buildTimeOnly")]
    public bool BuildTimeOnly { get; init; } = true;

    /// <summary>副本短键。</summary>
    [JsonPropertyName("encounter")]
    public string Encounter { get; init; } = string.Empty;

    /// <summary>数据切分来源（恒为 train）。</summary>
    [JsonPropertyName("split")]
    public string Split { get; init; } = "train";

    /// <summary>统计桶宽（毫秒）。</summary>
    [JsonPropertyName("bucketMs")]
    public long BucketMs { get; init; } = 1000L;

    /// <summary>参与挖掘的训练场次总数。</summary>
    [JsonPropertyName("trainFightCount")]
    public int TrainFightCount { get; init; }

    /// <summary>参与挖掘的战斗标识列表。</summary>
    [JsonPropertyName("fightKeys")]
    public IReadOnlyList<string> FightKeys { get; init; } = [];

    /// <summary>生成时间（ISO-8601 UTC）。</summary>
    [JsonPropertyName("generatedAtUtc")]
    public string GeneratedAtUtc { get; init; } = DateTimeOffset.UtcNow.ToString("O");

    /// <summary>按副本时间轴阶段聚合的炮台统计。</summary>
    [JsonPropertyName("phases")]
    public IReadOnlyList<PhaseTurretSummary> Phases { get; init; } = [];
}

/// <summary>
/// 构建期黑魔/法系炮台分析挖掘器：
/// 仅允许在 <c>train</c> 切分上按 <c>.encounter.json</c> 阶段图归零对齐，
/// 以 1000ms 时间桶统计移动概率、位移 P50/P95、20s 魔纹存活率、瞬发/读条需求与常见安全锚点。
/// </summary>
public static class TurretAnalysisMiner
{
    /// <summary>默认阶段相对时间桶宽度（毫秒）。</summary>
    public const long DefaultBucketMs = 1000L;

    /// <summary>判定发生有效移动的位移阈值（yalms）。</summary>
    public const double MoveThresholdYalms = 0.5;

    /// <summary>黑魔纹有效加速半径（yalms）。</summary>
    public const float LeyLinesRadiusYalms = 3.0f;

    /// <summary>黑魔纹持续时长（毫秒）。</summary>
    public const long LeyLinesWindowMs = 20_000L;

    /// <summary>从 <c>.encounter.json</c> 解析阶段图列表。</summary>
    public static IReadOnlyList<EncounterPhaseDefinition> ParseEncounterPhases(string encounterTimelineJsonOrPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterTimelineJsonOrPath);
        var json = File.Exists(encounterTimelineJsonOrPath)
            ? File.ReadAllText(encounterTimelineJsonOrPath)
            : encounterTimelineJsonOrPath;

        using var doc = JsonDocument.Parse(json);
        var result = new List<EncounterPhaseDefinition>();

        if (doc.RootElement.TryGetProperty("schedule", out var schedule)
            && schedule.TryGetProperty("phaseGraph", out var pg)
            && pg.TryGetProperty("phases", out var phasesEl)
            && phasesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in phasesEl.EnumerateArray())
            {
                var id = p.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString()
                    : null;
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                var dur = p.TryGetProperty("expectedDurationMs", out var durEl) && durEl.TryGetInt64(out var d) && d > 0
                    ? d
                    : 60_000L;
                result.Add(new EncounterPhaseDefinition(id, dur));
            }
        }

        if (result.Count == 0)
            result.Add(new EncounterPhaseDefinition("p1", 60_000L));

        return result;
    }

    /// <summary>对严格限定在训练集上的战斗剧本执行炮台分析挖掘。</summary>
    public static TurretAnalysisReport Mine(
        string encounterSlug,
        string requestedSplit,
        IReadOnlyList<TurretAnalysisInputFight> fights,
        IReadOnlyList<EncounterPhaseDefinition> phaseDefinitions,
        long bucketMs = DefaultBucketMs,
        JobId? preferredJobId = JobId.BlackMage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterSlug);
        ArgumentNullException.ThrowIfNull(fights);
        ArgumentNullException.ThrowIfNull(phaseDefinitions);

        // 严格训练集防泄露守卫：禁止任何非 train 切分或混入 holdout 战斗。
        if (!string.Equals(requestedSplit?.Trim(), "train", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"TurretAnalysisMiner only allows split='train', got '{requestedSplit}'.");

        if (fights.Count == 0)
            throw new ArgumentException("At least one training fight is required.", nameof(fights));

        if (phaseDefinitions.Count == 0)
            throw new ArgumentException("At least one encounter phase definition is required.", nameof(phaseDefinitions));

        if (bucketMs <= 0)
            throw new ArgumentOutOfRangeException(nameof(bucketMs), "bucketMs must be positive.");

        for (var i = 0; i < fights.Count; i++)
        {
            var fight = fights[i];
            if (fight is null || fight.Tape is null)
                throw new ArgumentException($"Fight at index {i} is null.", nameof(fights));
            if (!string.Equals(fight.SplitLabel?.Trim(), "train", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Holdout/non-train leakage blocked in TurretAnalysisMiner: fight '{fight.FightKey}' has split='{fight.SplitLabel}'.");
            }
        }

        // 预抽取每场战斗的目标玩家轨道与阶段起止区间。
        var fightContexts = new List<FightMiningContext>(fights.Count);
        var fightKeys = new List<string>(fights.Count);
        foreach (var f in fights)
        {
            var key = string.IsNullOrWhiteSpace(f.FightKey) ? f.Tape.Timeline.FightKey : f.FightKey;
            fightKeys.Add(key);

            var track = SelectFocusPlayerTrack(f.Tape, preferredJobId);
            if (track is null)
                continue;

            var castTimes = f.Tape.Timeline.Events
                .Where(e => e.SourceActorId == track.ActorId
                    && e.Kind is ReplayTimelineEventKind.CastStarted or ReplayTimelineEventKind.ActionEffect)
                .Select(static e => e.AtMs)
                .OrderBy(static t => t)
                .ToArray();

            var phaseSpans = AlignPhases(f.Tape, phaseDefinitions);
            fightContexts.Add(new FightMiningContext(track, castTimes, phaseSpans));
        }

        var phaseSummaries = new List<PhaseTurretSummary>(phaseDefinitions.Count);
        foreach (var phaseDef in phaseDefinitions)
        {
            var activeContexts = fightContexts
                .Select(c => (Context: c, Span: c.PhaseSpans.GetValueOrDefault(phaseDef.PhaseId)))
                .Where(static x => x.Span.EndMs > x.Span.StartMs)
                .ToList();

            if (activeContexts.Count == 0)
            {
                phaseSummaries.Add(new PhaseTurretSummary
                {
                    PhaseId = phaseDef.PhaseId,
                    ExpectedDurationMs = phaseDef.ExpectedDurationMs,
                    FightCount = 0,
                    BucketCount = 0,
                });
                continue;
            }

            var maxPhaseDur = activeContexts.Max(static x => x.Span.EndMs - x.Span.StartMs);
            var effectiveDur = Math.Min(Math.Max(phaseDef.ExpectedDurationMs, maxPhaseDur), 600_000L);
            var bucketCount = (int)Math.Ceiling((double)effectiveDur / bucketMs);

            var buckets = new List<TurretTimeBucket>(bucketCount);
            var allAnchorXs = new List<double>(bucketCount);
            var allAnchorZs = new List<double>(bucketCount);

            for (var b = 0; b < bucketCount; b++)
            {
                var relStart = b * bucketMs;
                var relEnd = relStart + bucketMs;

                var disps = new List<double>(activeContexts.Count);
                var xs = new List<double>(activeContexts.Count);
                var zs = new List<double>(activeContexts.Count);
                var moveCount = 0;
                var llOkCount = 0;
                var llEligibleCount = 0;
                var totalCasts = 0;

                foreach (var (ctx, span) in activeContexts)
                {
                    var absStart = span.StartMs + relStart;
                    var absEnd = Math.Min(span.EndMs, span.StartMs + relEnd);
                    if (absStart >= span.EndMs)
                        continue;

                    SparseTrajectoryReconstructor.SamplePoseClamped(ctx.Track, absStart, out var p0, out _, out _, out _, out _);
                    SparseTrajectoryReconstructor.SamplePoseClamped(ctx.Track, absEnd, out var p1, out _, out _, out _, out _);
                    var stepDist = Vector2.Distance(p0, p1);
                    // 若窗内存在中间航点，累加步长避免来回折返被低估。
                    var pathDist = ComputePathDistanceInWindow(ctx.Track, absStart, absEnd, p0, p1);
                    var effectiveDist = Math.Max(stepDist, pathDist);

                    disps.Add(effectiveDist);
                    xs.Add(p0.X);
                    zs.Add(p0.Y);
                    if (effectiveDist >= MoveThresholdYalms)
                        moveCount++;

                    // 未来 20s 魔纹存活性检查（每 1000ms 采样确认距起手坐标 <= 3.0y）。
                    var llEnd = absStart + LeyLinesWindowMs;
                    if (llEnd <= span.EndMs)
                    {
                        llEligibleCount++;
                        if (StaysWithinRadius(ctx.Track, absStart, llEnd, p0, LeyLinesRadiusYalms, bucketMs))
                            llOkCount++;
                    }

                    totalCasts += CountInRange(ctx.CastTimesMs, absStart, absEnd);
                }

                if (disps.Count == 0)
                    continue;

                disps.Sort();
                xs.Sort();
                zs.Sort();

                var n = disps.Count;
                var pMove = (double)moveCount / n;
                var d50 = Percentile(disps, 0.50);
                var d95 = Percentile(disps, 0.95);
                var pLl20s = llEligibleCount > 0 ? (double)llOkCount / llEligibleCount : 0.0;
                var anchorX = Percentile(xs, 0.50);
                var anchorZ = Percentile(zs, 0.50);

                var spreadList = new List<double>(n);
                for (var i = 0; i < n; i++)
                {
                    var dx = xs[i] - anchorX;
                    var dz = zs[i] - anchorZ;
                    spreadList.Add(Math.Sqrt(dx * dx + dz * dz));
                }

                spreadList.Sort();
                var anchorSpread = Percentile(spreadList, 0.95);
                var avgCasts = (double)totalCasts / n;

                var instantDemand = pMove >= 0.50 || d95 >= 3.0;
                var castDemand = !instantDemand && pMove < 0.25 && d95 < 3.0;
                var demandTier = pMove >= 0.70 || d95 >= 8.0
                    ? "heavy"
                    : instantDemand
                        ? "instant"
                        : pMove >= 0.25
                            ? "micro"
                            : "stationary";

                allAnchorXs.Add(anchorX);
                allAnchorZs.Add(anchorZ);

                buckets.Add(new TurretTimeBucket
                {
                    OffsetMs = relStart,
                    WindowMs = bucketMs,
                    SampleCount = n,
                    MoveProbability = Math.Round(pMove, 4),
                    DisplacementP50Yalms = Math.Round(d50, 3),
                    DisplacementP95Yalms = Math.Round(d95, 3),
                    LeyLines20sProbability = Math.Round(pLl20s, 4),
                    AvgCastEvents = Math.Round(avgCasts, 3),
                    CastDemand = castDemand,
                    InstantDemand = instantDemand,
                    DemandTier = demandTier,
                    AnchorX = Math.Round(anchorX, 3),
                    AnchorZ = Math.Round(anchorZ, 3),
                    AnchorSpreadYalms = Math.Round(anchorSpread, 3),
                });
            }

            allAnchorXs.Sort();
            allAnchorZs.Sort();

            phaseSummaries.Add(new PhaseTurretSummary
            {
                PhaseId = phaseDef.PhaseId,
                ExpectedDurationMs = phaseDef.ExpectedDurationMs,
                FightCount = activeContexts.Count,
                BucketCount = buckets.Count,
                AvgMoveProbability = buckets.Count > 0 ? Math.Round(buckets.Average(static b => b.MoveProbability), 4) : 0.0,
                StationaryBucketRatio = buckets.Count > 0 ? Math.Round((double)buckets.Count(static b => b.MoveProbability < 0.25) / buckets.Count, 4) : 0.0,
                CommonAnchorX = allAnchorXs.Count > 0 ? Math.Round(Percentile(allAnchorXs, 0.50), 3) : 0.0,
                CommonAnchorZ = allAnchorZs.Count > 0 ? Math.Round(Percentile(allAnchorZs, 0.50), 3) : 0.0,
                HighMoveWindows = ExtractWindows(buckets, static b => b.MoveProbability >= 0.50, static b => b.MoveProbability, bucketMs),
                LeyLinesWindows = ExtractWindows(buckets, static b => b.LeyLines20sProbability >= 0.70, static b => b.LeyLines20sProbability, bucketMs),
                Buckets = buckets,
            });
        }

        return new TurretAnalysisReport
        {
            Encounter = encounterSlug,
            Split = "train",
            BucketMs = bucketMs,
            TrainFightCount = fights.Count,
            FightKeys = fightKeys,
            Phases = phaseSummaries,
        };
    }

    private static ReplayActorTrack? SelectFocusPlayerTrack(EncounterTape tape, JobId? preferredJobId)
    {
        try
        {
            var decision = SubstitutionTargetSelector.Select(tape, requestedJobId: preferredJobId);
            return tape.Timeline.Actors.FirstOrDefault(a => a.ActorId == decision.Target.ActorId);
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"[TurretAnalysisMiner] Warning: substitution selection failed ({ex.Message}); falling back to first player.");
            return tape.Timeline.Actors.FirstOrDefault(static a => a.Kind == ReplayEntityKind.Player);
        }
    }

    private static Dictionary<string, (long StartMs, long EndMs)> AlignPhases(
        EncounterTape tape,
        IReadOnlyList<EncounterPhaseDefinition> phaseDefinitions)
    {
        var map = new Dictionary<string, (long StartMs, long EndMs)>(StringComparer.OrdinalIgnoreCase);
        var total = Math.Max(0L, tape.Timeline.DurationMs);
        if (total <= 0 || phaseDefinitions.Count == 0)
            return map;

        // 优先使用与阶段图数量一致的真实转阶段时间戳进行归零对齐。
        if (tape.PhaseTransitions.Count == phaseDefinitions.Count)
        {
            var ordered = tape.PhaseTransitions
                .OrderBy(static p => p.AtMs)
                .ToList();

            var ascending = true;
            for (var i = 1; i < phaseDefinitions.Count; i++)
            {
                if (ordered[i].AtMs <= ordered[i - 1].AtMs || ordered[i].AtMs >= total)
                {
                    ascending = false;
                    break;
                }
            }

            if (ascending)
            {
                for (var i = 0; i < phaseDefinitions.Count; i++)
                {
                    var start = i == 0 ? Math.Max(0L, ordered[0].AtMs) : ordered[i].AtMs;
                    var end = i == phaseDefinitions.Count - 1 ? total : ordered[i + 1].AtMs;
                    if (end > start)
                        map[phaseDefinitions[i].PhaseId] = (start, end);
                }

                if (map.Count > 0)
                    return map;
            }
        }

        // 兜底：按副本时间轴阶段期望时长累计切分。
        long cursor = 0L;
        for (var i = 0; i < phaseDefinitions.Count; i++)
        {
            var def = phaseDefinitions[i];
            if (cursor >= total)
                break;

            var end = i == phaseDefinitions.Count - 1
                ? total
                : Math.Min(total, cursor + def.ExpectedDurationMs);
            if (end > cursor)
                map[def.PhaseId] = (cursor, end);
            cursor = end;
        }

        return map;
    }

    private static double ComputePathDistanceInWindow(
        ReplayActorTrack track,
        long startMs,
        long endMs,
        Vector2 startPos,
        Vector2 endPos)
    {
        var wps = track.Waypoints;
        double total = 0.0;
        var prev = startPos;

        for (var i = 0; i < wps.Count; i++)
        {
            var wp = wps[i];
            if (wp.AtMs <= startMs)
                continue;
            if (wp.AtMs >= endMs)
                break;
            if (!float.IsFinite(wp.X) || !float.IsFinite(wp.Z))
                continue;
            var cur = new Vector2(wp.X, wp.Z);
            if (float.IsFinite(prev.X) && float.IsFinite(prev.Y))
                total += Vector2.Distance(prev, cur);
            prev = cur;
        }

        if (float.IsFinite(prev.X) && float.IsFinite(prev.Y) && float.IsFinite(endPos.X) && float.IsFinite(endPos.Y))
            total += Vector2.Distance(prev, endPos);
        return total;
    }

    private static bool StaysWithinRadius(
        ReplayActorTrack track,
        long startMs,
        long endMs,
        Vector2 origin,
        float radiusYalms,
        long stepMs)
    {
        var stride = Math.Max(250L, stepMs);
        for (var t = startMs + stride; t <= endMs; t += stride)
        {
            SparseTrajectoryReconstructor.SamplePoseClamped(track, t, out var p, out _, out _, out _, out _);
            if (Vector2.Distance(origin, p) > radiusYalms)
                return false;
        }

        return true;
    }

    private static int CountInRange(long[] sortedTimestamps, long startMs, long endMs)
    {
        var lo = Array.BinarySearch(sortedTimestamps, startMs);
        if (lo < 0) lo = ~lo;
        var count = 0;
        for (var i = lo; i < sortedTimestamps.Length && sortedTimestamps[i] < endMs; i++)
            count++;
        return count;
    }

    private static IReadOnlyList<TurretPhaseWindow> ExtractWindows(
        IReadOnlyList<TurretTimeBucket> buckets,
        Func<TurretTimeBucket, bool> predicate,
        Func<TurretTimeBucket, double> scoreSelector,
        long bucketMs)
    {
        var windows = new List<TurretPhaseWindow>();
        var inWin = false;
        long winStart = 0;
        long winEnd = 0;
        double peak = 0;

        for (var i = 0; i < buckets.Count; i++)
        {
            var b = buckets[i];
            if (predicate(b))
            {
                var s = scoreSelector(b);
                if (!inWin)
                {
                    inWin = true;
                    winStart = b.OffsetMs;
                    winEnd = b.OffsetMs + bucketMs;
                    peak = s;
                }
                else
                {
                    winEnd = b.OffsetMs + bucketMs;
                    if (s > peak)
                        peak = s;
                }
            }
            else if (inWin)
            {
                windows.Add(new TurretPhaseWindow(winStart, winEnd, Math.Round(peak, 4)));
                inWin = false;
            }
        }

        if (inWin)
            windows.Add(new TurretPhaseWindow(winStart, winEnd, Math.Round(peak, 4)));

        return windows;
    }

    private static double Percentile(List<double> sorted, double q)
    {
        if (sorted.Count == 0)
            return 0.0;
        if (sorted.Count == 1)
            return sorted[0];

        var idx = Math.Clamp(q, 0.0, 1.0) * (sorted.Count - 1);
        var lo = (int)Math.Floor(idx);
        var hi = Math.Min(sorted.Count - 1, lo + 1);
        var frac = idx - lo;
        return sorted[lo] + (sorted[hi] - sorted[lo]) * frac;
    }

    private sealed record FightMiningContext(
        ReplayActorTrack Track,
        long[] CastTimesMs,
        Dictionary<string, (long StartMs, long EndMs)> PhaseSpans);
}
