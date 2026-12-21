using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

/// <summary>
/// 多日志副本阶段分析器：
/// <list type="number">
/// <item>单场归一化：识别停手窗口（优先 <c>targetabilityupdate</c>，缺省时合并全队玩家输出间隙去除单人死亡假停手）与伤害事件分类；</item>
/// <item>跨日志方差分析：按 <c>(actionId, occurrence)</c> 对齐并计算 <c>sigma_t</c>、<c>sigma_hp</c> 与 <c>r(t, T_kill)</c>；</item>
/// <item>自动切分血量阈值阶段、双门控阶段 <c>any(hp-below, time)</c>、互斥随机分支（<c>FirstWins</c>）、乱序池（<c>reentrant</c> + 布尔变量收敛）与慢速尾段 <c>skippable</c>；</item>
/// <item>输出完整 schema v4 <c>.encounter.json</c> 及 <c>evidence[]</c> / <c>unresolved[]</c>。</item>
/// </list>
/// </summary>
public static partial class MultiLogPhaseAnalyzer
{
    private static readonly HashSet<string> TankSubTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Paladin", "Warrior", "DarkKnight", "Gunbreaker", "PLD", "WAR", "DRK", "GNB",
    };

    /// <summary>分析多场战斗日志并生成 schema v4 副本轴结果。</summary>
    public static EncounterGenerationResult Analyze(
        IReadOnlyList<FflogsCachedFightBundle> fights,
        LuminaLookupAdapter? lumina = null,
        EncounterAnalysisOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(fights);
        if (fights.Count == 0)
            throw new ArgumentException("At least one fight log is required.", nameof(fights));

        lumina ??= LuminaLookupAdapter.Empty;
        options ??= new EncounterAnalysisOptions();

        var evidence = new List<EncounterEvidenceEntry>();
        var unresolved = new List<EncounterUnresolvedEntry>();

        // 1. 单场归一化。
        var normalized = new List<NormalizedFight>(fights.Count);
        var anyInferredDowntime = false;
        foreach (var fight in fights)
        {
            var norm = NormalizeFight(fight, lumina, options.DowntimeGapThresholdMs);
            if (norm.DowntimeInferredFromPartyGap)
                anyInferredDowntime = true;
            normalized.Add(norm);
        }

        // 确定性排序（按战斗时长升序）。
        normalized.Sort(static (left, right) =>
        {
            var cmp = left.DurationMs.CompareTo(right.DurationMs);
            if (cmp != 0) return cmp;
            cmp = string.CompareOrdinal(left.ReportCode, right.ReportCode);
            return cmp != 0 ? cmp : left.FightId.CompareTo(right.FightId);
        });

        // 2. 分桶统计（Fast / Median / Slow）。
        AssignBuckets(normalized);
        AddBucketEvidence(normalized, evidence);

        if (anyInferredDowntime)
        {
            unresolved.Add(new EncounterUnresolvedEntry(
                "inferred-downtime",
                "downtime-source",
                "Some logs lack targetabilityupdate events; downtime was inferred from >=4000ms merged all-party attack/damage gaps.",
                "Modelled merged party gaps as untargetable segments."));
        }

        // 3. 跨日志事件对齐、共识长度与多目标生命周期提取。
        var hasTelemetry = normalized.Any(static f => f.HasPlayerResponseTelemetry);
        var filterMode = PlayerResponseEventFilter.ResolveMode(options.EventFilterMode, hasTelemetry);
        var lengthMs = ComputeConsensusLengthMs(normalized);
        var targets = BuildTargets(normalized, lengthMs, lumina, unresolved, options.AllowUnverifiedGameIdFallback);
        var (globalEvents, phaseGraph, globalSegments) = BuildScheduleStructure(
            normalized, lengthMs, options, filterMode, evidence, unresolved);

        // 检查是否存在 Unknown 伤害属性事件。
        CollectUnknownDamageUnresolved(globalEvents, phaseGraph, unresolved);

        var schedule = new TimelineSchedule(
            lengthMs,
            globalSegments,
            [],
            targets,
            [],
            globalEvents,
            phaseGraph);

        var first = normalized[0];
        var encounterId = options.EncounterId;
        var title = !string.IsNullOrWhiteSpace(options.Title)
            ? options.Title!
            : first.EncounterName ?? encounterId;

        return new EncounterGenerationResult(
            encounterId,
            title,
            options.TerritoryId,
            options.ContentId,
            options.FflogsEncounterId ?? (first.EncounterId > 0 ? first.EncounterId : null),
            options.ZoneId ?? first.ZoneId,
            options.Patch,
            schedule,
            evidence,
            unresolved);
    }

    private sealed class NormalizedFight
    {
        public string ReportCode { get; init; } = string.Empty;
        public int FightId { get; init; }
        public int EncounterId { get; init; }
        public string? EncounterName { get; init; }
        public int? ZoneId { get; init; }
        public long DurationMs { get; init; }
        public KillTimeBucket Bucket { get; set; }
        public string? BucketString { get; init; }
        public FflogsEncounterActor? PrimaryBoss { get; init; }
        public List<TimelineInterval> DowntimeWindows { get; init; } = [];
        public bool DowntimeInferredFromPartyGap { get; init; }
        public bool HasPlayerResponseTelemetry { get; init; }
        public List<NormalizedEvent> Events { get; init; } = [];
        public List<(long OffsetMs, double HpPercent)> HpSamples { get; init; } = [];
        public IReadOnlyDictionary<long, FightTargetObservation> TargetObservations { get; init; } =
            new Dictionary<long, FightTargetObservation>();
    }

    private sealed record FightTargetObservation(
        long GameId,
        string? Name,
        bool IsBossSubType,
        bool HasTargetabilityTrue,
        bool HasTargetabilityAny,
        bool HasHpSamples,
        bool HasDamageTaken,
        bool HasDeath,
        int MaxConcurrentInstances,
        int EventCount,
        int CastCount,
        IReadOnlyList<TimelineInterval> TargetableIntervals);

    private sealed record NormalizedEvent(
        uint ActionId,
        string? Name,
        long OffsetMs,
        long CastMs,
        long ImpactOffsetMs,
        TimelineEncounterEventKind Kind,
        TimelineDamageType DamageType,
        TimelineEventSeverity Severity,
        double? BossHpPercentBefore,
        bool CastStarted = false,
        int WaveCount = 1,
        long SpanMs = 0,
        int DistinctTargetCount = 0,
        bool HasTankDebuffOrHit = false,
        double MaxUnmitigatedRatio = 0.0,
        bool IsBleedMetadata = false,
        IReadOnlyList<string>? Tags = null,
        bool HasPartyMitigation = false,
        bool HasTankMitigation = false,
        bool HasAntiKnockback = false,
        bool HasPrimaryTankSwap = false,
        bool HasTankStanceCorroboration = false,
        PlayerResponseTelemetry? PrecomputedTelemetry = null);

    private sealed record EventObservation(int FightIndex, FflogsEncounterEvent? Raw, NormalizedEvent Event)
    {
        public EventObservation(int fightIndex, NormalizedEvent ev) : this(fightIndex, null, ev) { }
    }

    private sealed record AlignedEvent(
        (uint ActionId, int Occurrence) Key,
        NormalizedEvent Representative,
        List<EventObservation> Observations);

    private sealed record PhaseSplitCandidate(
        int BackboneIndex,
        AlignedEvent AnchorEvent,
        uint AnchorActionId,
        long MedianAnchorMs,
        float HpThresholdPercent,
        bool IsDualGated,
        long SlowTimeFallbackMs,
        bool HasUntargetableTransition,
        EncounterEvidenceEntry Evidence);
}
