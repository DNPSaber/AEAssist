using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>投影前的一条预报证据输入（相对采样时点的毫秒偏移；由现场/时间轴/注解各来源收集）。</summary>
internal readonly record struct ForecastInputWindow
{
    /// <summary>证据来源。</summary>
    public ForecastSourceKind Source { get; init; }

    /// <summary>窗口种类。</summary>
    public ForecastWindowKind Kind { get; init; }

    /// <summary>轴事件/稳定窗口 ID。</summary>
    public int EventId { get; init; }

    /// <summary>同事件多段/多次 occurrence 序号。</summary>
    public int Occurrence { get; init; }

    /// <summary>受影响对象稳定标识；0 表示全员。</summary>
    public ulong AffectedSubject { get; init; }

    /// <summary>窗口起点相对采样时点毫秒。</summary>
    public long StartOffsetMs { get; init; }

    /// <summary>窗口终点相对采样时点毫秒（左闭右开）。</summary>
    public long EndOffsetMs { get; init; }

    /// <summary>最晚起步/截止相对毫秒；默认等于起点。</summary>
    public long DeadlineOffsetMs { get; init; }

    /// <summary>移动距离 yalms。</summary>
    public float DistanceYalms { get; init; }

    /// <summary>发生概率（0..1）；确定需求为 1。</summary>
    public float Probability { get; init; }

    /// <summary>是否连续移动。</summary>
    public bool Continuous { get; init; }

    /// <summary>是否硬禁止（优先于未知与许可）。</summary>
    public bool IsHard { get; init; }

    /// <summary>终点是否未知（持续时间未知不得外推长期）。</summary>
    public bool EndUnknown { get; init; }

    /// <summary>脱离目标最小距离 yalms。</summary>
    public float MinRangeYalms { get; init; }

    /// <summary>脱离目标最大距离 yalms。</summary>
    public float MaxRangeYalms { get; init; }

    /// <summary>现场分支分组；0 表示非分支。</summary>
    public int BranchGroup { get; init; }
}

/// <summary>预报覆盖区间（相对采样时点毫秒；只声明计划需求已标注，不代表几何安全）。</summary>
internal readonly record struct ForecastCoverageInterval(ForecastPartition Partition, long StartOffsetMs, long EndOffsetMs);

/// <summary>
/// 一帧预报投影的全部输入：已按采样时点归一化的窗口/覆盖、代次与标量缓存键。
/// 现场/时间轴/注解本身不被修改；投影容量溢出只截断投影，绝不截断原护栏输入。
/// </summary>
internal sealed class EncounterForecastInput
{
    /// <summary>采样时点（绝对宿主毫秒）。</summary>
    public long SampledAtMs { get; init; }

    /// <summary>run 代次。</summary>
    public long RunGeneration { get; init; }

    /// <summary>阶段访问代次（同名阶段重入换代）。</summary>
    public long PhaseVisit { get; init; }

    /// <summary>阶段 ID。</summary>
    public string? PhaseId { get; init; }

    /// <summary>当前所选副本轴 dutyKey。</summary>
    public string? DutyKey { get; init; }

    /// <summary>当前攻略 ID；null 表示未指定。</summary>
    public string? StrategyId { get; init; }

    /// <summary>当前队伍槽位。</summary>
    public PartyPosition PartySlot { get; init; }

    /// <summary>内容修订号（注解/轴内容变化时递增，与帧/代次无关）。</summary>
    public long ContentRevision { get; init; }

    /// <summary>是否有任何可用来源；false 时投影保持 B04 未启用语义。</summary>
    public bool ProjectionEnabled { get; init; }

    /// <summary>现场提示的当前禁读条标志。</summary>
    public bool CastsHeld { get; init; }

    /// <summary>现场提示的当前动作锁标志。</summary>
    public bool ActionLocked { get; init; }

    /// <summary>当前允许的最长读条提示（WorldHints.MaxCastTimeMs）；null 表示无提示。</summary>
    public long? MaxCastTimeHintMs { get; init; }

    /// <summary>输入窗口（不会被投影改写）。</summary>
    public IReadOnlyList<ForecastInputWindow> Windows { get; init; } = [];

    /// <summary>覆盖区间（不会被投影改写）。</summary>
    public IReadOnlyList<ForecastCoverageInterval> Coverage { get; init; } = [];
}

/// <summary>一次投影结果：只读视图、动作约束与最早唤醒时刻。</summary>
internal readonly record struct EncounterForecastProjection(
    EncounterForecastView View,
    ActionConstraintView Constraints,
    long NextWakeAtMs,
    long ContentRevision,
    int DroppedWindows,
    int DedupedWindows,
    bool CapacityOverflow);

/// <summary>
/// 预报融合核心：合并短期现场来源与可选 forecast v1 注解为同一投影，按事件键去重（现场/显式优先）、
/// 保留多段 occurrence、硬禁止优先于未知与许可、容量溢出标 Truncated 且不截断原输入。
/// </summary>
internal static class EncounterForecastProjector
{
    private const long MovementBudgetMs = ForecastLimits.MovementBudgetMs;

    /// <summary>把输入融合为不可变投影；不修改输入窗口/覆盖集合。</summary>
    public static EncounterForecastProjection Project(in EncounterForecastInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var raw = input.Windows;
        var coverageInput = input.Coverage;
        var seen = new Dictionary<ForecastEventKey, int>(raw.Count);
        var candidates = new List<ForecastInputWindow>(raw.Count);
        var branchCounts = new Dictionary<int, int>();
        var truncated = new bool[4];
        var droppedCount = 0;
        var dedupedCount = 0;

        for (var index = 0; index < raw.Count; index++)
        {
            var window = raw[index];
            if (!IsUsable(in window, input.SampledAtMs))
                continue;

            if (window.BranchGroup > 0)
            {
                branchCounts.TryGetValue(window.BranchGroup, out var branchCount);
                if (branchCount >= ForecastLimits.MaxSiteBranchesPerGroup)
                {
                    MarkTruncated(truncated, PartitionOf(window.Kind));
                    droppedCount++;
                    continue;
                }

                branchCounts[window.BranchGroup] = branchCount + 1;
            }

            var key = KeyOf(in window, input);
            if (seen.TryGetValue(key, out var existingIndex))
            {
                // 同事件键只计一次：现场/显式修正优先于旧轴；同级优先硬禁止与更晚修正时刻。
                dedupedCount++;
                var existing = candidates[existingIndex];
                if (!ShouldReplace(in window, in existing))
                    continue;
                candidates[existingIndex] = window;
                continue;
            }

            seen[key] = candidates.Count;
            candidates.Add(window);
        }

        // 按硬限制、最近截止、稳定事件键排序；溢出时保留近端硬限制，其余分区标记 Truncated。
        candidates.Sort(static (left, right) => CompareWindows(in left, in right));
        if (candidates.Count > ForecastLimits.MaxWindows)
        {
            for (var index = ForecastLimits.MaxWindows; index < candidates.Count; index++)
            {
                MarkTruncated(truncated, PartitionOf(candidates[index].Kind));
                droppedCount++;
            }

            candidates.RemoveRange(ForecastLimits.MaxWindows, candidates.Count - ForecastLimits.MaxWindows);
        }

        var horizons = new[] { ForecastLimits.PlanHorizonMs, ForecastLimits.PlanHorizonMs, ForecastLimits.ShortHorizonMs, ForecastLimits.ShortHorizonMs };
        Span<ForecastCoverage> coverages = stackalloc ForecastCoverage[4];
        Span<long> evidenceOffsets = stackalloc long[4];
        for (var partitionIndex = 0; partitionIndex < 4; partitionIndex++)
        {
            var partition = (ForecastPartition)partitionIndex;
            var horizon = horizons[partitionIndex];
            var known = false;
            long evidenceOffset = 0;
            for (var c = 0; c < coverageInput.Count; c++)
            {
                var interval = coverageInput[c];
                if (interval.Partition != partition)
                    continue;
                var end = Math.Min(interval.EndOffsetMs, horizon);
                if (end > evidenceOffset)
                    evidenceOffset = end;
                // 覆盖自当前偏移起有效即声明为 Known，但证据期限只到声明终点；查询超出证据终点仍按未知。
                if (interval.StartOffsetMs <= 0 && end > 0)
                    known = true;
            }

            for (var w = 0; w < candidates.Count; w++)
            {
                if (PartitionOf(candidates[w].Kind) != partition)
                    continue;
                var end = Math.Min(candidates[w].EndOffsetMs, horizon);
                if (end > evidenceOffset)
                    evidenceOffset = end;
            }

            if (evidenceOffset < 0)
                evidenceOffset = 0;
            coverages[partitionIndex] = truncated[partitionIndex]
                ? ForecastCoverage.Truncated
                : known ? ForecastCoverage.Known : ForecastCoverage.Unknown;
            evidenceOffsets[partitionIndex] = evidenceOffset;
        }

        // 窗口写入内联缓冲区（最多 64）。
        ForecastWindowBuffer64 buffer = default;
        var count = Math.Min(candidates.Count, ForecastLimits.MaxWindows);
        for (var index = 0; index < count; index++)
        {
            var window = candidates[index];
            buffer[index] = new ForecastWindow
            {
                Kind = window.Kind,
                Source = window.Source,
                Occurrence = window.Occurrence,
                EventId = window.EventId,
                AffectedSubject = window.AffectedSubject,
                StartOffsetMs = window.StartOffsetMs,
                EndOffsetMs = window.EndOffsetMs,
                DeadlineOffsetMs = window.DeadlineOffsetMs,
                DistanceYalms = window.DistanceYalms,
                Probability = window.Probability,
                Continuous = window.Continuous,
                IsHard = window.IsHard,
                EndUnknown = window.EndUnknown,
                MinRangeYalms = window.MinRangeYalms,
                MaxRangeYalms = window.MaxRangeYalms,
                BranchGroup = window.BranchGroup
            };
        }

        var sampledAtMs = input.SampledAtMs;
        var castsHeld = input.CastsHeld;
        var actionLocked = input.ActionLocked;
        long? maxCastTimeMs = input.MaxCastTimeHintMs;
        long? maxStationaryMs = null;
        for (var index = 0; index < count; index++)
        {
            var window = buffer[index];
            var activeNow = window.StartOffsetMs <= 0 && window.EndOffsetMs > 0;
            if (window.Kind is ForecastWindowKind.CastHold or ForecastWindowKind.ActionLock or ForecastWindowKind.Downtime or ForecastWindowKind.HpExit && window.IsHard && activeNow)
                castsHeld = true;
            if (window.Kind == ForecastWindowKind.ActionLock && window.IsHard && activeNow)
                actionLocked = true;

            if (BlocksCast(in window))
            {
                if (activeNow)
                {
                    maxCastTimeMs = 0;
                    maxStationaryMs = 0;
                }
                else if (window.StartOffsetMs > 0)
                {
                    maxCastTimeMs = Math.Min(maxCastTimeMs ?? long.MaxValue, window.StartOffsetMs);
                    maxStationaryMs = Math.Min(maxStationaryMs ?? long.MaxValue, window.StartOffsetMs);
                }
            }
        }

        // 最早唤醒：预算边界（31→30s 即使无事件也在 1s 后重算）、窗口起止与证据失效。
        var nextWakeAtMs = ComputeNextWake(in input, candidates, horizons, evidenceOffsets);

        var view = new EncounterForecastView
        {
            IsAvailable = input.ProjectionEnabled,
            ContentRevision = input.ContentRevision,
            MovementCoverage = input.ProjectionEnabled ? coverages[0] : ForecastCoverage.Unknown,
            StationCoverage = input.ProjectionEnabled ? coverages[1] : ForecastCoverage.Unknown,
            HazardCoverage = input.ProjectionEnabled ? coverages[2] : ForecastCoverage.Unknown,
            TargetableCoverage = input.ProjectionEnabled ? coverages[3] : ForecastCoverage.Unknown,
            SampledAtMs = sampledAtMs,
            RunGeneration = input.RunGeneration,
            PhaseVisit = input.PhaseVisit,
            PhaseId = input.PhaseId,
            DutyKey = input.DutyKey,
            MovementEvidenceEndMs = input.ProjectionEnabled && evidenceOffsets[0] > 0 ? sampledAtMs + evidenceOffsets[0] : 0,
            StationEvidenceEndMs = input.ProjectionEnabled && evidenceOffsets[1] > 0 ? sampledAtMs + evidenceOffsets[1] : 0,
            HazardEvidenceEndMs = input.ProjectionEnabled && evidenceOffsets[2] > 0 ? sampledAtMs + evidenceOffsets[2] : 0,
            TargetableEvidenceEndMs = input.ProjectionEnabled && evidenceOffsets[3] > 0 ? sampledAtMs + evidenceOffsets[3] : 0,
            CastsHeld = castsHeld,
            ActionLocked = actionLocked,
            NextWakeAtMs = nextWakeAtMs,
            Windows = new ForecastWindowList(in buffer, (byte)count)
        };

        var constraints = new ActionConstraintView
        {
            IsAvailable = input.ProjectionEnabled,
            MaxCastTimeMs = input.ProjectionEnabled ? maxCastTimeMs : null,
            MaxStationaryMs = input.ProjectionEnabled ? maxStationaryMs : null,
            HoldCasts = input.ProjectionEnabled && castsHeld,
            ActionLocked = input.ProjectionEnabled && actionLocked
        };

        return new EncounterForecastProjection(
            view,
            constraints,
            nextWakeAtMs,
            input.ContentRevision,
            droppedCount,
            dedupedCount,
            droppedCount > 0);
    }

    private static bool IsUsable(in ForecastInputWindow window, long sampledAtMs)
    {
        if (float.IsNaN(window.Probability) || float.IsInfinity(window.Probability) || window.Probability < 0f || window.Probability > 1f)
            return false;
        if (float.IsNaN(window.DistanceYalms) || float.IsInfinity(window.DistanceYalms) || window.DistanceYalms < 0f)
            return false;
        if (window.EndOffsetMs <= window.StartOffsetMs)
            return false;
        // 计划需求最多看 60s：超出计划的非硬窗口不占容量、不生成肯定许可或乐观规划；硬限制仍保留早期告警。
        if (!window.IsHard && window.StartOffsetMs > ForecastLimits.PlanHorizonMs)
            return false;
        if (window.Kind is ForecastWindowKind.Move or ForecastWindowKind.Disengage or ForecastWindowKind.Station)
        {
            if (window.StartOffsetMs < -sampledAtMs)
                return false;
        }

        return true;
    }

    private static ForecastEventKey KeyOf(in ForecastInputWindow window, in EncounterForecastInput input) => new()
    {
        DutyKey = input.DutyKey,
        Run = input.RunGeneration,
        PhaseVisit = input.PhaseVisit,
        EventId = window.EventId,
        Occurrence = window.Occurrence,
        Kind = window.Kind,
        AffectedSubject = window.AffectedSubject
    };

    private static bool ShouldReplace(in ForecastInputWindow candidate, in ForecastInputWindow existing)
    {
        var candidatePriority = SourcePriority(candidate.Source);
        var existingPriority = SourcePriority(existing.Source);
        if (candidatePriority != existingPriority)
            return candidatePriority > existingPriority;
        if (candidate.IsHard != existing.IsHard)
            return candidate.IsHard;
        // 同级现场修正：起点更贴近实测（更晚）者代表已确认的修正时刻；否则保留先到者。
        return candidate.StartOffsetMs > existing.StartOffsetMs;
    }

    private static int SourcePriority(ForecastSourceKind source) => source switch
    {
        ForecastSourceKind.LiveCast => 8,
        ForecastSourceKind.Mechanics => 7,
        ForecastSourceKind.WorldHints => 6,
        ForecastSourceKind.SiteBranch => 5,
        ForecastSourceKind.Timeline => 4,
        ForecastSourceKind.HpExit => 3,
        ForecastSourceKind.Downtime => 3,
        ForecastSourceKind.CasterMobility => 2,
        ForecastSourceKind.ForecastAnnotation => 1,
        _ => 0
    };

    private static int CompareWindows(in ForecastInputWindow left, in ForecastInputWindow right)
    {
        if (left.IsHard != right.IsHard)
            return left.IsHard ? -1 : 1;
        var byDeadline = left.DeadlineOffsetMs.CompareTo(right.DeadlineOffsetMs);
        if (byDeadline != 0)
            return byDeadline;
        var byStart = left.StartOffsetMs.CompareTo(right.StartOffsetMs);
        if (byStart != 0)
            return byStart;
        var byEvent = left.EventId.CompareTo(right.EventId);
        if (byEvent != 0)
            return byEvent;
        var byOccurrence = left.Occurrence.CompareTo(right.Occurrence);
        if (byOccurrence != 0)
            return byOccurrence;
        var byKind = ((byte)left.Kind).CompareTo((byte)right.Kind);
        if (byKind != 0)
            return byKind;
        var bySource = ((byte)left.Source).CompareTo((byte)right.Source);
        if (bySource != 0)
            return bySource;
        return left.AffectedSubject.CompareTo(right.AffectedSubject);
    }

    private static ForecastPartition PartitionOf(ForecastWindowKind kind) => kind switch
    {
        ForecastWindowKind.Move or ForecastWindowKind.Disengage => ForecastPartition.Movement,
        ForecastWindowKind.Station => ForecastPartition.Station,
        ForecastWindowKind.TargetUntargetable => ForecastPartition.Targetable,
        _ => ForecastPartition.Hazard
    };

    private static void MarkTruncated(bool[] truncated, ForecastPartition partition)
    {
        var index = (int)partition;
        if ((uint)index < (uint)truncated.Length)
            truncated[index] = true;
    }

    private static bool BlocksCast(in ForecastWindow window) => window.Kind switch
    {
        ForecastWindowKind.Move or ForecastWindowKind.Disengage => true,
        ForecastWindowKind.Hazard or ForecastWindowKind.ActionLock or ForecastWindowKind.CastHold
            or ForecastWindowKind.Downtime or ForecastWindowKind.HpExit => window.IsHard,
        _ => false
    };

    private static long ComputeNextWake(
        in EncounterForecastInput input,
        List<ForecastInputWindow> windows,
        int[] horizons,
        Span<long> evidenceOffsets)
    {
        var sampledAtMs = input.SampledAtMs;
        var wake = long.MaxValue;

        void Consider(long offset)
        {
            if (offset <= 0)
                return;
            var absolute = sampledAtMs + offset;
            if (absolute < wake)
                wake = absolute;
        }

        for (var index = 0; index < windows.Count; index++)
        {
            var window = windows[index];
            if (window.Kind is ForecastWindowKind.Move or ForecastWindowKind.Disengage or ForecastWindowKind.Station)
            {
                if (window.StartOffsetMs > MovementBudgetMs)
                    Consider(window.StartOffsetMs - MovementBudgetMs);
                else
                    Consider(window.StartOffsetMs);
            }
            else
            {
                Consider(window.StartOffsetMs);
            }

            Consider(window.EndOffsetMs);
        }

        for (var partitionIndex = 0; partitionIndex < 4; partitionIndex++)
        {
            if (evidenceOffsets[partitionIndex] > 0)
                Consider(Math.Min(evidenceOffsets[partitionIndex], horizons[partitionIndex]));
        }

        // 没有更早的预算/窗口/证据边界时，最迟一个短期视界后重算，避免无限期沿用旧采样。
        if (wake == long.MaxValue)
            wake = sampledAtMs + ForecastLimits.ShortHorizonMs;
        return wake;
    }
}

/// <summary>预报投影缓存的标量键：内容修订 + run/phaseVisit + 目标 + 槽位 + 资源状态 + nextWakeAtMs。</summary>
internal readonly record struct EncounterForecastCacheKey(
    long ContentRevision,
    long RunGeneration,
    long PhaseVisit,
    ulong TargetId,
    PartyPosition PartySlot,
    long ResourceSignature,
    long NextWakeAtMs);

/// <summary>
/// 预报投影标量缓存：仅当标量键一致且未到唤醒时刻才复用；31→30s 预算边界即使无事件也在唤醒点重算。
/// 会话重置/换轴/团灭/时钟回退时由宿主显式 <see cref="Invalidate"/>，不保留跨代预报。
/// </summary>
internal sealed class EncounterForecastCache
{
    private EncounterForecastCacheKey _key;
    private EncounterForecastProjection _projection;
    private bool _valid;

    /// <summary>实际重建投影的次数（供测试与诊断）。</summary>
    public int BuildCount { get; private set; }

    /// <summary>缓存命中次数。</summary>
    public int HitCount { get; private set; }

    /// <summary>最近一次投影。</summary>
    public EncounterForecastProjection Current => _projection;

    /// <summary>清空缓存（换包/团灭/换轴/时钟回退）。</summary>
    public void Invalidate()
    {
        _valid = false;
        _projection = default;
        _key = default;
    }

    /// <summary>尝试复用当前投影；键一致且 <paramref name="nowMs"/> 尚未到达 nextWakeAtMs 才算命中。</summary>
    public bool TryGet(
        long contentRevision,
        long runGeneration,
        long phaseVisit,
        ulong targetId,
        PartyPosition partySlot,
        long resourceSignature,
        long nowMs,
        out EncounterForecastProjection projection)
    {
        if (_valid
            && _key.ContentRevision == contentRevision
            && _key.RunGeneration == runGeneration
            && _key.PhaseVisit == phaseVisit
            && _key.TargetId == targetId
            && _key.PartySlot == partySlot
            && _key.ResourceSignature == resourceSignature
            && nowMs < _key.NextWakeAtMs)
        {
            HitCount++;
            projection = _projection;
            return true;
        }

        projection = default;
        return false;
    }

    /// <summary>写入新投影并记录其最早唤醒时刻。</summary>
    public void Store(
        long contentRevision,
        long runGeneration,
        long phaseVisit,
        ulong targetId,
        PartyPosition partySlot,
        long resourceSignature,
        in EncounterForecastProjection projection)
    {
        _key = new EncounterForecastCacheKey(
            contentRevision,
            runGeneration,
            phaseVisit,
            targetId,
            partySlot,
            resourceSignature,
            projection.NextWakeAtMs);
        _projection = projection;
        _valid = true;
        BuildCount++;
    }
}
