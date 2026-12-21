using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

// MultiLogPhaseAnalyzer 的机械合成阶段：读取作者编写的阶段规格 + 分析包，产出 schema v4 副本轴。
// 脚本只负责按阶段搬运对齐事件、推导同步点与停手窗；阶段边界与跳转条件完全来自规格。
public static partial class MultiLogPhaseAnalyzer
{
    /// <summary>atMs 阶段锚点吸附的默认容差：找不到这么近的事件就报错，避免把阶段切在错的地方。</summary>
    private const long DefaultAnchorToleranceMs = 5_000L;

    /// <summary>
    /// 按作者阶段规格合成副本轴：规格决定阶段边界与转移条件，事件/同步点/停手窗由对齐数据机械推导。
    /// </summary>
    public static EncounterGenerationResult ComposeFromSpec(
        EncounterAnalysisDocument analysis,
        EncounterPhaseSpecDocument spec,
        EncounterAnalysisOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(spec);

        if (spec.Phases.Count == 0)
            throw new InvalidOperationException("Phase spec must declare at least one phase.");
        if (!string.IsNullOrWhiteSpace(spec.EncounterId)
            && !string.Equals(spec.EncounterId, analysis.EncounterId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Phase spec encounterId '{spec.EncounterId}' does not match analysis '{analysis.EncounterId}'.");
        }

        options ??= new EncounterAnalysisOptions
        {
            EncounterId = analysis.EncounterId,
            Title = analysis.Title,
            TerritoryId = analysis.TerritoryId,
            ContentId = analysis.ContentId,
            FflogsEncounterId = analysis.FflogsEncounterId,
            ZoneId = analysis.ZoneId,
            Patch = analysis.Patch,
            StableTimeStdDevMs = analysis.StableTimeStdDevMs,
            DivergentTimeStdDevMs = analysis.DivergentTimeStdDevMs,
        };

        if (analysis.Fights.Count == 0)
            throw new InvalidOperationException("Analysis contains no fights.");

        var evidence = new List<EncounterEvidenceEntry>();
        var unresolved = new List<EncounterUnresolvedEntry>(analysis.Unresolved);

        var phaseIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var phase in spec.Phases)
        {
            if (string.IsNullOrWhiteSpace(phase.Id))
                throw new InvalidOperationException("Phase spec contains a phase without id.");
            if (!phaseIds.Add(phase.Id))
                throw new InvalidOperationException($"Duplicate phase id '{phase.Id}' in phase spec.");
        }

        var fights = BuildSyntheticFights(analysis);
        var lengthMs = analysis.LengthMs;
        var phaseCount = spec.Phases.Count;
        var filterMode = PlayerResponseEventFilter.ResolveMode(options.EventFilterMode, analysis.HasPlayerResponseTelemetry);
        var poolGroups = ValidateAndGroupPools(spec.Phases);
        var anchors = new long[phaseCount][];
        var anchorPresent = new bool[phaseCount][];
        var ends = new long[phaseCount][];

        // 1. 逐阶段（或乱序池组）解析每场战斗的锚点。
        long[]? prevNonPoolAnchor = null;
        for (var p = 0; p < phaseCount; p++)
        {
            if (poolGroups.TryGetValue(p, out var group) && group.Start == p)
            {
                var groupMax = new long[fights.Count];
                if (prevNonPoolAnchor is not null)
                    Array.Copy(prevNonPoolAnchor, groupMax, fights.Count);
                for (var q = group.Start; q <= group.End; q++)
                {
                    (anchors[q], anchorPresent[q]) = ResolvePhaseAnchors(analysis, spec.Phases[q], fights, prevNonPoolAnchor, unresolved);
                    for (var i = 0; i < fights.Count; i++)
                    {
                        if (anchorPresent[q][i])
                            groupMax[i] = Math.Max(groupMax[i], anchors[q][i]);
                    }
                }
                prevNonPoolAnchor = groupMax;
                p = group.End;
                continue;
            }

            if (p == 0 && spec.Phases[p].Start is null)
            {
                anchors[p] = new long[fights.Count];
                anchorPresent[p] = new bool[fights.Count];
                Array.Fill(anchorPresent[p], true);
                prevNonPoolAnchor = anchors[p];
                continue;
            }

            (anchors[p], anchorPresent[p]) = ResolvePhaseAnchors(analysis, spec.Phases[p], fights, prevNonPoolAnchor, unresolved);
            var nextPrev = new long[fights.Count];
            for (var i = 0; i < fights.Count; i++)
                nextPrev[i] = anchorPresent[p][i] ? anchors[p][i] : (prevNonPoolAnchor?[i] ?? 0L);
            prevNonPoolAnchor = nextPrev;
        }

        // 2. 计算阶段终点：乱序池按每场日志各自实际执行顺序排列 [anchor_k, nextAnchor_k)，缺席的可选阶段设为空区间 [DurationMs, DurationMs)。
        for (var p = 0; p < phaseCount; p++)
            ends[p] = new long[fights.Count];

        for (var i = 0; i < fights.Count; i++)
        {
            long FindNextPresentBound(int fromExclusive)
            {
                for (var r = fromExclusive + 1; r < phaseCount; r++)
                {
                    if (poolGroups.TryGetValue(r, out var ng))
                    {
                        long? minAnchor = null;
                        for (var q = ng.Start; q <= ng.End; q++)
                        {
                            if (anchorPresent[q][i])
                                minAnchor = minAnchor is null ? anchors[q][i] : Math.Min(minAnchor.Value, anchors[q][i]);
                        }
                        if (minAnchor is { } m)
                            return m;
                        r = ng.End;
                        continue;
                    }

                    if (anchorPresent[r][i])
                        return anchors[r][i];
                }
                return fights[i].DurationMs;
            }

            for (var p = 0; p < phaseCount; p++)
            {
                if (poolGroups.TryGetValue(p, out var group) && group.Start == p)
                {
                    var poolExit = FindNextPresentBound(group.End);
                    var ordered = Enumerable.Range(group.Start, group.End - group.Start + 1)
                        .Where(q => anchorPresent[q][i])
                        .OrderBy(q => anchors[q][i])
                        .ThenBy(static q => q)
                        .ToArray();

                    for (var q = group.Start; q <= group.End; q++)
                    {
                        if (!anchorPresent[q][i])
                            ends[q][i] = anchors[q][i];
                    }

                    for (var k = 0; k < ordered.Length; k++)
                    {
                        var curr = ordered[k];
                        ends[curr][i] = k + 1 < ordered.Length
                            ? Math.Max(anchors[curr][i], anchors[ordered[k + 1]][i])
                            : Math.Max(anchors[curr][i], poolExit);
                    }
                    p = group.End;
                    continue;
                }

                if (!anchorPresent[p][i])
                {
                    ends[p][i] = anchors[p][i];
                    continue;
                }

                var nextBound = FindNextPresentBound(p);
                ends[p][i] = Math.Max(anchors[p][i], nextBound);
            }
        }

        // 3. 先逐场按 [anchor, end) 切段，再从零计数；慢杀多出的同名技能不得挤掉后续阶段的观测。
        var localEvents = SplitObservations(analysis, anchors, ends, anchorPresent);

        // 4. 逐阶段生成事件、同步点、停手窗与转移边。
        var phases = new List<TimelinePhase>(phaseCount);
        var metrics = new Dictionary<string, double>();
        var totalEvents = 0;
        var totalSyncPoints = 0;

        var phaseIndexById = new Dictionary<string, int>(phaseCount, StringComparer.Ordinal);
        for (var p = 0; p < phaseCount; p++)
            phaseIndexById[spec.Phases[p].Id] = p;

        for (var p = 0; p < phaseCount; p++)
        {
            var specPhase = spec.Phases[p];
            var presentIndices = Enumerable.Range(0, fights.Count)
                .Where(i => anchorPresent[p][i])
                .ToList();

            var transitions = AppendTargetableFallbackTransitions(
                ResolveTransitions(specPhase, phaseIds, analysis),
                p,
                spec,
                phaseIndexById,
                analysis,
                anchors,
                anchorPresent);
            if (presentIndices.Count == 0)
            {
                phases.Add(new TimelinePhase(
                    specPhase.Id,
                    specPhase.Name,
                    entryTrigger: null,
                    windows: [],
                    events: [],
                    transitions: transitions,
                    syncPoints: [],
                    reentrant: specPhase.Reentrant ?? false));

                metrics[$"{specPhase.Id}.events"] = 0;
                metrics[$"{specPhase.Id}.syncPoints"] = 0;
                metrics[$"{specPhase.Id}.minDurationMs"] = 0;
                metrics[$"{specPhase.Id}.maxDurationMs"] = 0;
                metrics[$"{specPhase.Id}.anchorMedianMs"] = 0;
                evidence.Add(new EncounterEvidenceEntry(
                    "phase-boundary",
                    BuildPhaseClaim(specPhase, 0, p == 0),
                    [analysis.EncounterId],
                    new Dictionary<string, double>
                    {
                        ["anchorMedianMs"] = 0,
                        ["eventCount"] = 0,
                        ["syncPointCount"] = 0,
                    }));
                continue;
            }

            var phaseFights = BuildPhaseFights(fights, anchors[p], ends[p], localEvents[p], presentIndices);
            var phaseEvents = AlignEventsAcrossLogs(phaseFights);
            HashSet<uint>? excludeActions = null;
            if (spec.ExcludeActions is { Length: > 0 } || specPhase.ExcludeActions is { Length: > 0 })
            {
                excludeActions = new HashSet<uint>();
                if (spec.ExcludeActions is { Length: > 0 })
                {
                    foreach (var id in spec.ExcludeActions)
                        excludeActions.Add(id);
                }
                if (specPhase.ExcludeActions is { Length: > 0 })
                {
                    foreach (var id in specPhase.ExcludeActions)
                        excludeActions.Add(id);
                }
                phaseEvents = phaseEvents.Where(a => !excludeActions.Contains(a.Key.ActionId)).ToList();
            }

            var minPresence = Math.Max(1, (int)Math.Ceiling(presentIndices.Count * 0.75));
            var backbone = phaseEvents.Where(a => a.Observations.Count >= minPresence).ToList();
            var selected = phaseEvents.Where(a => a.Observations.Count >= minPresence || IsTruncatedTail(a, phaseFights)).ToList();
            var keepActions = specPhase.KeepActions is { Length: > 0 }
                ? new HashSet<uint>(specPhase.KeepActions)
                : null;
            var materialized = MaterializePhaseEvents(
                specPhase.Id,
                0L,
                selected,
                phaseFights,
                options,
                filterMode,
                unresolved,
                phaseLocal: true,
                keepActions: keepActions,
                excludeActions: excludeActions);

            var expectedDurationMs = Math.Max(
                1L,
                (long)Math.Round(Median(presentIndices.Select(i => (double)Math.Max(1L, ends[p][i] - anchors[p][i])))));

            var syncPoints = BuildSyncPoints(backbone, 0L, options);
            var presentSet = presentIndices.ToHashSet();
            var presentIndexMap = new Dictionary<int, int>(presentIndices.Count);
            for (var idx = 0; idx < presentIndices.Count; idx++)
                presentIndexMap[presentIndices[idx]] = idx;

            var windows = ComposeWindows(
                analysis.Fights
                    .SelectMany((fight, index) => presentSet.Contains(index)
                        ? PhaseDowntime(fight, specPhase, anchors[p][index], ends[p][index])
                            .Select(w => (FightIndex: presentIndexMap[index], Window: w, OrigIndex: index))
                        : [])
                    .Select(entry => (entry.FightIndex, Window: ClipWindow(entry.Window, anchors[p][entry.OrigIndex], ends[p][entry.OrigIndex])))
                    .Where(entry => entry.Window is not null)
                    .Select(entry => (entry.FightIndex, Window: entry.Window!.Value)),
                Math.Max(1_000L, expectedDurationMs),
                presentIndices.Count);

            phases.Add(new TimelinePhase(
                specPhase.Id,
                specPhase.Name,
                entryTrigger: null,
                windows: windows,
                events: materialized,
                transitions: transitions,
                syncPoints: syncPoints,
                reentrant: specPhase.Reentrant ?? false)
            {
                ExpectedDurationMs = expectedDurationMs,
            });

            totalEvents += materialized.Count;
            totalSyncPoints += syncPoints.Count;
            metrics[$"{specPhase.Id}.events"] = materialized.Count;
            metrics[$"{specPhase.Id}.syncPoints"] = syncPoints.Count;
            metrics[$"{specPhase.Id}.minDurationMs"] = phaseFights.Min(f => f.DurationMs);
            metrics[$"{specPhase.Id}.maxDurationMs"] = phaseFights.Max(f => f.DurationMs);
            var boundary = Median(presentIndices.Select(i => (double)anchors[p][i]));
            metrics[$"{specPhase.Id}.anchorMedianMs"] = Math.Round(boundary);

            evidence.Add(new EncounterEvidenceEntry(
                "phase-boundary",
                BuildPhaseClaim(specPhase, boundary, p == 0),
                [analysis.EncounterId],
                new Dictionary<string, double>
                {
                    ["anchorMedianMs"] = Math.Round(boundary),
                    ["eventCount"] = materialized.Count,
                    ["syncPointCount"] = syncPoints.Count,
                }));
        }

        metrics["phaseCount"] = phaseCount;
        metrics["eventCount"] = totalEvents;
        metrics["syncPointCount"] = totalSyncPoints;

        evidence.Insert(0, new EncounterEvidenceEntry(
            "phase-spec",
            $"Phase segmentation authored by {spec.Author ?? "unknown"}: "
            + string.Join(" -> ", spec.Phases.Select(static phase => phase.Id))
            + $" ({phaseCount} phases, {totalEvents} events).",
            [analysis.Schema, analysis.EncounterId],
            metrics));

        var graph = new TimelinePhaseGraph(spec.Phases[0].Id, phases);
        var composedTargets = ComposeTargetsWithSpec(analysis, spec, lengthMs, unresolved);
        var schedule = new TimelineSchedule(
            lengthMs,
            spec.Phases.Any(static p => p.WindowGameId.HasValue || p.WindowGameIds is not null) ? [] : analysis.Segments,
            [],
            composedTargets,
            [],
            [],
            graph);

        return new EncounterGenerationResult(
            options.EncounterId,
            !string.IsNullOrWhiteSpace(options.Title) ? options.Title! : analysis.Title,
            options.TerritoryId,
            options.ContentId,
            options.FflogsEncounterId,
            options.ZoneId,
            options.Patch,
            schedule,
            evidence,
            unresolved);
    }

    private static string BuildPhaseClaim(EncounterPhaseSpecPhase phase, double anchorMedianMs, bool isInitial)
    {
        var name = string.IsNullOrWhiteSpace(phase.Name) ? string.Empty : " " + phase.Name;
        var start = isInitial && phase.Start is null
            ? "0.0s (initial phase)"
            : (anchorMedianMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "s (median anchor)";
        var claim = phase.Id + name + " starts at " + start;
        if (!string.IsNullOrWhiteSpace(phase.Rationale))
            claim += ": " + phase.Rationale;
        return claim;
    }

    private static List<NormalizedFight> BuildSyntheticFights(EncounterAnalysisDocument analysis)
    {
        var fights = new List<NormalizedFight>(analysis.Fights.Count);
        for (var i = 0; i < analysis.Fights.Count; i++)
        {
            var fight = analysis.Fights[i];
            var bucket = Enum.TryParse<KillTimeBucket>(fight.Bucket, ignoreCase: true, out var parsed)
                ? parsed
                : KillTimeBucket.Median;
            fights.Add(new NormalizedFight
            {
                ReportCode = fight.ReportCode,
                FightId = fight.FightId,
                DurationMs = fight.DurationMs,
                Bucket = bucket,
                BucketString = fight.Bucket,
            });
        }

        return fights;
    }

    private static Dictionary<int, (int Start, int End, string PoolName)> ValidateAndGroupPools(
        IReadOnlyList<EncounterPhaseSpecPhase> phases)
    {
        var result = new Dictionary<int, (int Start, int End, string PoolName)>();
        var seenPools = new HashSet<string>(StringComparer.Ordinal);
        var i = 0;
        while (i < phases.Count)
        {
            var pool = string.IsNullOrWhiteSpace(phases[i].Pool) ? null : phases[i].Pool!.Trim();
            if (pool is null)
            {
                i++;
                continue;
            }

            if (!seenPools.Add(pool))
                throw new InvalidOperationException($"Pool '{pool}' phases must be declared contiguously in phase spec.");

            var start = i;
            var end = i;
            while (end + 1 < phases.Count
                && string.Equals(phases[end + 1].Pool?.Trim(), pool, StringComparison.Ordinal))
            {
                end++;
            }

            for (var p = start; p <= end; p++)
            {
                if (phases[p].Start is null)
                    throw new InvalidOperationException($"Pool '{pool}' member phase '{phases[p].Id}' requires a 'start' anchor.");
                result[p] = (start, end, pool);
            }

            i = end + 1;
        }

        return result;
    }

    private static (long[] Anchors, bool[] Present) ResolvePhaseAnchors(
        EncounterAnalysisDocument analysis,
        EncounterPhaseSpecPhase phase,
        List<NormalizedFight> fights,
        long[]? previousAnchors,
        List<EncounterUnresolvedEntry> unresolved)
    {
        var anchorSpec = phase.Start
            ?? throw new InvalidOperationException($"Phase '{phase.Id}' requires a 'start' anchor.");
        var isOptional = phase.Optional || anchorSpec.Optional;
        var eventKind = string.IsNullOrWhiteSpace(anchorSpec.EventKind)
            ? "cast"
            : anchorSpec.EventKind.Trim().ToLowerInvariant();

        if (eventKind == "status")
            return ResolveStatusPhaseAnchors(analysis, phase, anchorSpec, isOptional, fights, previousAnchors, unresolved);

        if (eventKind is not ("cast" or "effect"))
        {
            throw new InvalidOperationException(
                $"Phase '{phase.Id}' anchor has unsupported eventKind '{anchorSpec.EventKind}' (expected cast|effect|status).");
        }

        var anchorEvent = TryResolveAnchorEvent(analysis, phase.Id, anchorSpec, isOptional);
        if (anchorEvent is null)
        {
            var skippedAnchors = new long[fights.Count];
            for (var i = 0; i < fights.Count; i++)
                skippedAnchors[i] = fights[i].DurationMs;
            return (skippedAnchors, new bool[fights.Count]);
        }

        var extraEffectOffset = eventKind == "effect"
            ? (anchorEvent.ImpactOffsetMs > 0 ? anchorEvent.ImpactOffsetMs : anchorEvent.CastMs)
            : 0L;

        var observed = anchorEvent.OffsetsMs
            .Where(static offset => offset is not null)
            .Select(offset => (double)(offset!.Value + extraEffectOffset))
            .ToList();
        if (observed.Count == 0)
        {
            if (isOptional)
            {
                var skippedAnchors = new long[fights.Count];
                for (var i = 0; i < fights.Count; i++)
                    skippedAnchors[i] = fights[i].DurationMs;
                return (skippedAnchors, new bool[fights.Count]);
            }
            throw new InvalidOperationException($"Phase '{phase.Id}' anchor action {anchorEvent.ActionId} has no observations.");
        }
        var median = Median(observed);

        var result = new long[fights.Count];
        var present = new bool[fights.Count];
        for (var i = 0; i < fights.Count; i++)
        {
            var rawOffset = anchorEvent.OffsetsMs[i];
            long? offset = rawOffset is { } ro ? ro + extraEffectOffset : null;
            if (offset is null)
            {
                if (isOptional)
                {
                    result[i] = fights[i].DurationMs;
                    present[i] = false;
                    continue;
                }

                unresolved.Add(new EncounterUnresolvedEntry(
                    $"missing-anchor-{phase.Id}-{i}",
                    "missing-anchor",
                    $"Phase '{phase.Id}' anchor action {anchorEvent.ActionId} (occurrence {anchorEvent.Occurrence}) is absent in fight #{i}; using the cross-log median.",
                    $"Anchor {median:0}ms."));
            }

            present[i] = true;
            var value = offset ?? (long)Math.Round(median);
            if (anchorSpec.RetirementGameId is { } gameId)
                value = ResolveRetirement(analysis.Fights[i], gameId, offset, previousAnchors?[i] ?? 0);
            if (previousAnchors is not null && value <= previousAnchors[i])
            {
                unresolved.Add(new EncounterUnresolvedEntry(
                    $"anchor-order-{phase.Id}-{i}",
                    "anchor-order",
                    $"Phase '{phase.Id}' anchor in fight #{i} ({value}ms) does not advance past the previous phase ({previousAnchors[i]}ms).",
                    $"Clamped to {previousAnchors[i] + 1_000}ms."));
                value = previousAnchors[i] + 1_000;
            }

            result[i] = Math.Clamp(value, 0L, Math.Max(0L, fights[i].DurationMs - 1_000));
        }

        return (result, present);
    }

    private static (long[] Anchors, bool[] Present) ResolveStatusPhaseAnchors(
        EncounterAnalysisDocument analysis,
        EncounterPhaseSpecPhase phase,
        EncounterPhaseAnchor anchorSpec,
        bool isOptional,
        List<NormalizedFight> fights,
        long[]? previousAnchors,
        List<EncounterUnresolvedEntry> unresolved)
    {
        var statusId = anchorSpec.StatusId
            ?? throw new InvalidOperationException($"Phase '{phase.Id}' status anchor requires 'statusId'.");
        var occ = Math.Max(1, anchorSpec.Occurrence ?? 1);
        var perFight = new long?[fights.Count];
        var observed = new List<double>();

        for (var i = 0; i < fights.Count; i++)
        {
            var statuses = analysis.Fights[i].Statuses;
            if (statuses is null)
                continue;

            var match = statuses
                .Where(s => s.Gained
                    && s.StatusId == statusId
                    && (anchorSpec.EntityDataId is null || s.EntityDataId == anchorSpec.EntityDataId))
                .OrderBy(static s => s.OffsetMs)
                .Skip(occ - 1)
                .FirstOrDefault();
            if (match is not null)
            {
                perFight[i] = match.OffsetMs;
                observed.Add(match.OffsetMs);
            }
        }

        if (observed.Count == 0)
        {
            if (isOptional)
            {
                var skippedAnchors = new long[fights.Count];
                for (var i = 0; i < fights.Count; i++)
                    skippedAnchors[i] = fights[i].DurationMs;
                return (skippedAnchors, new bool[fights.Count]);
            }
            throw new InvalidOperationException($"Phase '{phase.Id}' anchor statusId {statusId} (occurrence {occ}) was not observed in the analysis fights.");
        }

        var median = Median(observed);
        var result = new long[fights.Count];
        var present = new bool[fights.Count];
        for (var i = 0; i < fights.Count; i++)
        {
            var offset = perFight[i];
            if (offset is null)
            {
                if (isOptional)
                {
                    result[i] = fights[i].DurationMs;
                    present[i] = false;
                    continue;
                }

                unresolved.Add(new EncounterUnresolvedEntry(
                    $"missing-anchor-{phase.Id}-{i}",
                    "missing-anchor",
                    $"Phase '{phase.Id}' anchor status {statusId} (occurrence {occ}) is absent in fight #{i}; using the cross-log median.",
                    $"Anchor {median:0}ms."));
            }

            present[i] = true;
            var value = offset ?? (long)Math.Round(median);
            if (anchorSpec.RetirementGameId is { } gameId)
                value = ResolveRetirement(analysis.Fights[i], gameId, offset, previousAnchors?[i] ?? 0);
            if (previousAnchors is not null && value <= previousAnchors[i])
            {
                unresolved.Add(new EncounterUnresolvedEntry(
                    $"anchor-order-{phase.Id}-{i}",
                    "anchor-order",
                    $"Phase '{phase.Id}' anchor in fight #{i} ({value}ms) does not advance past the previous phase ({previousAnchors[i]}ms).",
                    $"Clamped to {previousAnchors[i] + 1_000}ms."));
                value = previousAnchors[i] + 1_000;
            }

            result[i] = Math.Clamp(value, 0L, Math.Max(0L, fights[i].DurationMs - 1_000));
        }

        return (result, present);
    }

    private static EncounterAnalysisEvent? TryResolveAnchorEvent(
        EncounterAnalysisDocument analysis,
        string phaseId,
        EncounterPhaseAnchor anchor,
        bool isOptional)
    {
        if (anchor.ActionId is { } actionId)
        {
            var matches = analysis.Events
                .Where(e => e.ActionId == actionId && (anchor.Occurrence is null || e.Occurrence == anchor.Occurrence))
                .OrderBy(static e => e.Occurrence)
                .ToList();
            if (matches.Count > 0)
                return matches[0];
            if (isOptional)
                return null;
            throw new InvalidOperationException(
                $"Phase '{phaseId}' anchor actionId {actionId}"
                + (anchor.Occurrence is { } occurrence ? $" occurrence {occurrence}" : string.Empty)
                + " was not observed in the analysis events.");
        }

        if (anchor.AtMs is { } atMs)
        {
            // 取最接近 atMs 的事件：阶段锚点必须与转移触发时刻重合（运行时进入新阶段会重置阶段时钟），
            // 因此作者通常直接把“上一阶段结束的时刻”写成 atMs，脚本吸附到那里附近的那条事件上。
            var tolerance = anchor.ToleranceMs ?? DefaultAnchorToleranceMs;
            EncounterAnalysisEvent? best = null;
            var bestDistance = double.MaxValue;
            foreach (var candidate in analysis.Events)
            {
                var observed = candidate.OffsetsMs
                    .Where(static offset => offset is not null)
                    .Select(static offset => (double)offset!.Value)
                    .ToList();
                if (observed.Count == 0)
                    continue;

                var distance = Math.Abs(Median(observed) - atMs);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }

            if (best is null)
                throw new InvalidOperationException($"Phase '{phaseId}' anchor atMs {atMs} could not be snapped: the analysis has no observed events.");

            if (bestDistance > tolerance)
            {
                throw new InvalidOperationException(
                    $"Phase '{phaseId}' anchor atMs {atMs} found no event within ±{tolerance}ms "
                    + $"(nearest is {bestDistance:0}ms away: action {best.ActionId} '{best.Name}', occurrence {best.Occurrence}). "
                    + "Fix the anchor time or raise toleranceMs.");
            }

            return best;
        }

        throw new InvalidOperationException($"Phase '{phaseId}' anchor must set 'actionId' or 'atMs'.");
    }

    private static int PhaseIndexForOffset(long[][] anchors, long[][] ends, bool[][] anchorPresent, int fightIndex, long offsetMs)
    {
        var bestIdx = -1;
        var bestAnchor = long.MinValue;
        for (var p = 0; p < anchors.Length; p++)
        {
            if (!anchorPresent[p][fightIndex])
                continue;
            var start = anchors[p][fightIndex];
            var end = ends[p][fightIndex];
            if (offsetMs >= start && offsetMs < end && start >= bestAnchor)
            {
                bestAnchor = start;
                bestIdx = p;
            }
        }

        if (bestIdx >= 0)
            return bestIdx;

        // 兜底：战斗末尾超过最后阶段终点（如微超时事件）归入最近已开始的阶段。
        for (var p = 0; p < anchors.Length; p++)
        {
            if (!anchorPresent[p][fightIndex])
                continue;
            var start = anchors[p][fightIndex];
            if (offsetMs >= start && start >= bestAnchor)
            {
                bestAnchor = start;
                bestIdx = p;
            }
        }

        return bestIdx >= 0 ? bestIdx : 0;
    }

    private static List<NormalizedEvent>[][] SplitObservations(
        EncounterAnalysisDocument analysis,
        long[][] anchors,
        long[][] ends,
        bool[][] anchorPresent)
    {
        var result = anchors.Select(row => row.Select(_ => new List<NormalizedEvent>()).ToArray()).ToArray();
        foreach (var analysisEvent in analysis.Events)
        {
            for (var i = 0; i < analysis.Fights.Count && i < analysisEvent.OffsetsMs.Count; i++)
            {
                if (analysisEvent.OffsetsMs[i] is not { } offset)
                    continue;
                var phase = PhaseIndexForOffset(anchors, ends, anchorPresent, i, offset);
                result[phase][i].Add(ToNormalizedEvent(analysisEvent, offset - anchors[phase][i]) with
                {
                    CastStarted = analysisEvent.CastStarts?[i] == true,
                });
            }
        }
        return result;
    }

    private static NormalizedEvent ToNormalizedEvent(EncounterAnalysisEvent source, long relativeOffsetMs) =>
        new(
            source.ActionId,
            source.Name,
            Math.Max(0L, relativeOffsetMs),
            source.CastMs,
            source.ImpactOffsetMs,
            ParseEnum<TimelineEncounterEventKind>(source.Kind, source.Name, source.ActionId),
            ParseEnum<TimelineDamageType>(source.DamageType, source.Name, source.ActionId),
            ParseEnum<TimelineEventSeverity>(source.Severity, source.Name, source.ActionId),
            source.HpBeforePercent,
            WaveCount: Math.Max(1, source.WaveCount),
            HasTankDebuffOrHit: source.HasTankDebuffOrHit,
            MaxUnmitigatedRatio: source.MaxUnmitigatedRatio,
            IsBleedMetadata: source.IsBleedMetadata,
            Tags: source.Tags,
            PrecomputedTelemetry: new PlayerResponseTelemetry(
                source.PlayerHitPresenceRate,
                source.PartyMitigationRate,
                source.TankMitigationRate,
                source.AntiKnockbackRate,
                source.TankSwapRate,
                source.MedianPlayerHitCount,
                source.MaxUnmitigatedRatio,
                source.AntiKnockbackFightCount,
                source.HasTankDebuffOrHit,
                source.TankHitOrDebuffRate));

    private static TEnum ParseEnum<TEnum>(string text, string? name, uint actionId)
        where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(text, ignoreCase: true, out var value)
            ? value
            : throw new InvalidOperationException(
                $"Analysis event {name ?? actionId.ToString(CultureInfo.InvariantCulture)} ({actionId}) has unsupported {typeof(TEnum).Name} '{text}'.");

    private static List<NormalizedFight> BuildPhaseFights(
        List<NormalizedFight> fights,
        long[] anchors,
        long[] ends,
        List<NormalizedEvent>[] events,
        List<int> presentIndices)
    {
        var result = new List<NormalizedFight>(presentIndices.Count);
        foreach (var i in presentIndices)
        {
            var source = fights[i];
            result.Add(new NormalizedFight
            {
                ReportCode = source.ReportCode,
                FightId = source.FightId,
                EncounterId = source.EncounterId,
                EncounterName = source.EncounterName,
                ZoneId = source.ZoneId,
                DurationMs = Math.Max(1_000L, ends[i] - anchors[i]),
                Events = events[i].OrderBy(static e => e.OffsetMs).ToList(),
            });
        }

        AssignBuckets(result.OrderBy(static f => f.DurationMs).ToList());
        return result;
    }

    private static TimelineInterval? ClipWindow(TimelineInterval window, long startMs, long endMs)
    {
        var start = Math.Max(window.StartMs, startMs);
        var end = Math.Min(window.EndMs, endMs);
        return end > start ? new TimelineInterval(start - startMs, end - startMs) : null;
    }

    private static IReadOnlyList<TimelinePhaseScript> ComposeWindows(
        IEnumerable<(int FightIndex, TimelineInterval Window)> windows,
        long phaseDurationMs,
        int fightCount)
    {
        var clusters = new List<(List<TimelineInterval> Windows, HashSet<int> Fights)>();
        foreach (var (fightIndex, window) in windows.OrderBy(static w => w.Window.StartMs))
        {
            var cluster = clusters.FirstOrDefault(c => c.Windows.Any(existing =>
                Math.Min(existing.EndMs, window.EndMs) > Math.Max(existing.StartMs, window.StartMs)));
            if (cluster.Windows is null)
                clusters.Add(([window], [fightIndex]));
            else
            {
                cluster.Windows.Add(window);
                cluster.Fights.Add(fightIndex);
            }
        }

        var minSupport = Math.Max(1, (int)Math.Ceiling(fightCount * 0.70));
        var result = new List<TimelinePhaseScript>();
        foreach (var (group, fightsCovered) in clusters)
        {
            if (fightsCovered.Count < minSupport)
                continue;

            var startMs = (long)Math.Round(Median(group.Select(static w => (double)w.StartMs)));
            var endMs = (long)Math.Round(Median(group.Select(static w => (double)w.EndMs)));
            startMs = Math.Clamp(startMs, 0L, Math.Max(0L, phaseDurationMs - 1));
            endMs = Math.Clamp(endMs, startMs + 1, phaseDurationMs);
            if (endMs <= startMs)
                continue;

            result.Add(new TimelinePhaseScript(startMs, endMs - startMs, TimelineWindowFlags.Untargetable));
        }

        result.Sort(static (left, right) => left.OffsetMs.CompareTo(right.OffsetMs));
        return result;
    }

    private static IReadOnlyList<TimelinePhaseTransition> AppendTargetableFallbackTransitions(
        IReadOnlyList<TimelinePhaseTransition> authored,
        int sourcePhaseIndex,
        EncounterPhaseSpecDocument spec,
        Dictionary<string, int> phaseIndexById,
        EncounterAnalysisDocument analysis,
        long[][] anchors,
        bool[][] anchorPresent)
    {
        if (authored.Count == 0 || analysis.Fights.Count == 0)
            return authored;

        var sourceSpec = spec.Phases[sourcePhaseIndex];
        var sourceGameIds = CollectPhaseWindowGameIds(sourceSpec);
        List<TimelinePhaseTransition>? augmented = null;

        foreach (var targetPhaseId in authored.Select(static t => t.TargetPhaseId).Distinct(StringComparer.Ordinal))
        {
            if (!phaseIndexById.TryGetValue(targetPhaseId, out var targetPhaseIndex))
                continue;

            var existingToTarget = authored
                .Where(t => string.Equals(t.TargetPhaseId, targetPhaseId, StringComparison.Ordinal))
                .ToList();
            if (existingToTarget.Any(static t => ContainsTargetableTrigger(t.Trigger)))
                continue;

            var targetSpec = spec.Phases[targetPhaseIndex];
            var targetGameIds = CollectPhaseWindowGameIds(targetSpec);
            var candidateGameIds = targetGameIds
                .Where(id => id > 0 && id < 1_000_000 && !sourceGameIds.Contains(id))
                .OrderBy(static id => id)
                .ToList();
            if (candidateGameIds.Count == 0)
                continue;

            var commonFights = Enumerable.Range(0, analysis.Fights.Count)
                .Where(i => anchorPresent[sourcePhaseIndex][i] && anchorPresent[targetPhaseIndex][i]
                    && analysis.Fights[i].Targetability is { Count: > 0 })
                .ToList();
            if (commonFights.Count == 0)
                continue;

            var minSupport = Math.Max(1, (int)Math.Ceiling(commonFights.Count * 0.90));
            foreach (var gameId in candidateGameIds)
            {
                var deltas = new List<double>();
                var hasPrematureEdge = false;
                foreach (var fightIdx in commonFights)
                {
                    var srcAnchor = anchors[sourcePhaseIndex][fightIdx];
                    var dstAnchor = anchors[targetPhaseIndex][fightIdx];
                    var edges = analysis.Fights[fightIdx].Targetability!;

                    // 若该目标在源阶段更早时刻就已出现过上升沿，说明它不是新阶段独占信号，跳过以避免误切。
                    if (edges.Any(e => e.GameId == gameId && e.Targetable
                        && e.OffsetMs > srcAnchor + 1_000L && e.OffsetMs < dstAnchor - 1_500L))
                    {
                        hasPrematureEdge = true;
                        break;
                    }

                    var rising = edges
                        .Where(e => e.GameId == gameId && e.Targetable
                            && e.OffsetMs >= dstAnchor - 1_500L && e.OffsetMs <= dstAnchor + 30_000L)
                        .OrderBy(static e => e.OffsetMs)
                        .FirstOrDefault();
                    if (rising is not null)
                        deltas.Add(rising.OffsetMs - dstAnchor);
                }

                if (hasPrematureEdge || deltas.Count < minSupport)
                    continue;

                var sigma = deltas.Count >= 2 ? StdDev(deltas) : 0.0;
                var medianDelta = (long)Math.Round(Median(deltas));
                if (sigma >= 500.0 || medianDelta < 0 || medianDelta > int.MaxValue)
                    continue;

                var minPriority = existingToTarget.Min(static t => t.Priority);
                augmented ??= [.. authored];
                augmented.Add(new TimelinePhaseTransition(
                    targetPhaseId,
                    TimelinePhaseTrigger.TargetableChanged(true, (uint)gameId),
                    minPriority - 10)
                {
                    EntryOffsetMs = medianDelta,
                });
                break;
            }
        }

        return augmented ?? authored;
    }

    private static bool ContainsTargetableTrigger(TimelinePhaseTrigger trigger)
    {
        if (trigger.Kind == TimelinePhaseTriggerKind.TargetableChanged)
            return true;
        foreach (var child in trigger.Children)
        {
            if (ContainsTargetableTrigger(child))
                return true;
        }
        return false;
    }

    private static HashSet<long> CollectPhaseWindowGameIds(EncounterPhaseSpecPhase phase)
    {
        var ids = new HashSet<long>();
        if (phase.WindowGameId is > 0 and var single)
            ids.Add(single);
        if (phase.WindowGameIds is { Count: > 0 })
        {
            foreach (var id in phase.WindowGameIds)
            {
                if (id > 0)
                    ids.Add(id);
            }
        }
        return ids;
    }

    private static TimelineTarget[] ComposeTargetsWithSpec(
        EncounterAnalysisDocument analysis,
        EncounterPhaseSpecDocument spec,
        long lengthMs,
        List<EncounterUnresolvedEntry> unresolved)
    {
        var specGameIds = new HashSet<long>();
        foreach (var phase in spec.Phases)
        {
            foreach (var id in CollectPhaseWindowGameIds(phase))
                specGameIds.Add(id);
            if (phase.Start?.EntityDataId is > 0 and var startEntity)
                specGameIds.Add(startEntity);
            if (phase.Transitions is not null)
            {
                foreach (var tr in phase.Transitions)
                    CollectTriggerEntityDataIds(tr.Trigger, specGameIds);
            }
        }

        var existingByDataId = new Dictionary<uint, TimelineTarget>();
        foreach (var t in analysis.Targets)
            existingByDataId[t.DataId] = t;

        var dict = Studio.StudioGameDictionaryLoader.Load();
        var bossByGameId = analysis.Bosses
            .GroupBy(static b => (long)b.GameId)
            .ToDictionary(static g => g.Key, static g => g.First());
        var candidates = new List<TargetCandidate>();
        foreach (var t in analysis.Targets)
        {
            var isPriority = specGameIds.Contains(t.DataId);
            var clamped = ClampIntervalsToLength(t.Targetable, t.SpawnMs, t.DespawnMs, lengthMs);
            var dur = clamped.Count > 0 ? clamped.Sum(static iv => iv.EndMs - iv.StartMs) : (t.DespawnMs ?? lengthMs) - t.SpawnMs;
            bossByGameId.TryGetValue(t.DataId, out var bossInfo);
            candidates.Add(new TargetCandidate(
                t.DataId,
                t.DataId,
                t.BnpcNameId ?? Studio.StudioGameDictionaryLoader.TryGetTargetBnpcNameId(dict, t.DataId),
                t.Name ?? Studio.StudioGameDictionaryLoader.TryGetTargetName(dict, t.DataId),
                t.NameI18n ?? Studio.StudioGameDictionaryLoader.TryGetTargetI18n(dict, t.DataId),
                isPriority ? TimelineTargetRole.Focus : t.Role,
                Math.Clamp(t.SpawnMs, 0L, Math.Max(0L, lengthMs - 1)),
                t.DespawnMs is { } dm ? Math.Clamp(dm, Math.Min(t.SpawnMs + 1, lengthMs), lengthMs) : null,
                clamped,
                isPriority,
                t.Role == TimelineTargetRole.Focus,
                bossInfo?.EventCount ?? 0,
                bossInfo?.CastCount ?? 0,
                dur));
        }

        // 若 spec 显式引用的目标尚未在 analysis.Targets 中，从 analysis.Fights.Targetability / Bosses 补齐。
        foreach (var gameId in specGameIds.OrderBy(static id => id))
        {
            if (gameId <= 0 || gameId >= 1_000_000 || existingByDataId.ContainsKey((uint)gameId))
                continue;
            var perFight = new List<(int FightIndex, IReadOnlyList<TimelineInterval> Intervals)>();
            for (var i = 0; i < analysis.Fights.Count; i++)
            {
                var fight = analysis.Fights[i];
                var edges = fight.Targetability?.Where(e => e.GameId == gameId).OrderBy(static e => e.OffsetMs).ToList();
                if (edges is not { Count: > 0 })
                    continue;
                var fightIntervals = BuildTargetableIntervalsFromEdges(edges, fight.DurationMs);
                if (fightIntervals.Count > 0)
                    perFight.Add((i, fightIntervals));
            }
            if (perFight.Count == 0)
                continue;
            var dataId = (uint)gameId;
            var i18n = Studio.StudioGameDictionaryLoader.TryGetTargetI18n(dict, dataId);
            var bnpcNameId = Studio.StudioGameDictionaryLoader.TryGetTargetBnpcNameId(dict, dataId);
            var bossSummary = analysis.Bosses.FirstOrDefault(b => b.GameId == gameId);
            var name = Studio.StudioGameDictionaryLoader.TryGetTargetName(dict, dataId) ?? bossSummary?.Name;
            var consensus = ComputeConsensusTargetIntervals(perFight, lengthMs);
            if (consensus.Count == 0)
                continue;
            var spawnMs = Math.Clamp(consensus[0].StartMs, 0L, Math.Max(0L, lengthMs - 1));
            var lastEnd = Math.Clamp(consensus[^1].EndMs, spawnMs + 1, lengthMs);
            long? despawnMs = lastEnd >= lengthMs - 2_000L ? null : lastEnd;
            var clamped = ClampIntervalsToLength(consensus, spawnMs, despawnMs, lengthMs);
            candidates.Add(new TargetCandidate(
                gameId,
                dataId,
                bnpcNameId,
                name,
                i18n,
                TimelineTargetRole.Focus,
                spawnMs,
                despawnMs,
                clamped,
                IsPriorityInSpec: true,
                IsBossSubType: true,
                bossSummary?.EventCount ?? 0,
                bossSummary?.CastCount ?? 0,
                clamped.Sum(static iv => iv.EndMs - iv.StartMs)));
        }

        if (candidates.Count == 0)
            return [];

        ResolveFocusConcurrencyConflicts(candidates, lengthMs, unresolved);
        candidates.Sort(static (left, right) =>
        {
            var cmp = left.SpawnMs.CompareTo(right.SpawnMs);
            if (cmp != 0) return cmp;
            cmp = left.Role.CompareTo(right.Role);
            if (cmp != 0) return cmp;
            return left.DataId.CompareTo(right.DataId);
        });

        var result = new TimelineTarget[candidates.Count];
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            var id = candidates.Count == 1 ? "boss" : BuildTargetSlug(c.Name, c.DataId, usedIds);
            usedIds.Add(id);
            result[i] = new TimelineTarget(
                id,
                c.DataId,
                c.Role,
                c.SpawnMs,
                c.DespawnMs,
                c.TargetableIntervals,
                c.BnpcNameId,
                c.Name)
            {
                NameI18n = c.NameI18n,
            };
        }

        return result;
    }

    private static void CollectTriggerEntityDataIds(EncounterTriggerSpec trigger, HashSet<long> target)
    {
        if (trigger.EntityDataId is > 0 and var id)
            target.Add(id);
        if (trigger.Children is not null)
        {
            foreach (var child in trigger.Children)
                CollectTriggerEntityDataIds(child, target);
        }
    }

    private static IReadOnlyList<TimelineInterval> BuildTargetableIntervalsFromEdges(
        List<EncounterTargetability> edges,
        long durationMs)
    {
        var raw = new List<TimelineInterval>();
        foreach (var group in edges.GroupBy(static e => (e.ActorId, e.Instance)))
        {
            var ordered = group.OrderBy(static e => e.OffsetMs).ToList();
            if (ordered.Count == 0)
                continue;
            long? open = ordered[0].Targetable ? null : 0L;
            foreach (var edge in ordered)
            {
                if (edge.Targetable)
                    open ??= edge.OffsetMs;
                else if (open is { } s)
                {
                    var end = Math.Clamp(edge.OffsetMs, s, durationMs);
                    if (end > s)
                        raw.Add(new TimelineInterval(s, end));
                    open = null;
                }
            }
            if (open is { } tail && durationMs > tail)
                raw.Add(new TimelineInterval(tail, durationMs));
        }

        return MergeIntervals(raw);
    }

    private static IReadOnlyList<TimelineInterval> ClampIntervalsToLength(
        IReadOnlyList<TimelineInterval> intervals,
        long spawnMs,
        long? despawnMs,
        long lengthMs)
    {
        if (intervals.Count == 0)
            return [];
        var maxEnd = Math.Min(despawnMs ?? lengthMs, lengthMs);
        var clamped = new List<TimelineInterval>(intervals.Count);
        foreach (var iv in intervals)
        {
            var s = Math.Max(iv.StartMs, spawnMs);
            var e = Math.Min(iv.EndMs, maxEnd);
            if (e > s)
                clamped.Add(new TimelineInterval(s, e));
        }
        return MergeIntervals(clamped);
    }

    private static IReadOnlyList<TimelinePhaseTransition> ResolveTransitions(
        EncounterPhaseSpecPhase phase,
        HashSet<string> phaseIds,
        EncounterAnalysisDocument analysis)
    {
        if (phase.Transitions is not { Count: > 0 })
            return [];

        var result = new List<TimelinePhaseTransition>(phase.Transitions.Count);
        foreach (var transition in phase.Transitions)
        {
            if (string.IsNullOrWhiteSpace(transition.To))
                throw new InvalidOperationException($"Phase '{phase.Id}' has a transition without target phase.");
            if (!phaseIds.Contains(transition.To))
                throw new InvalidOperationException($"Phase '{phase.Id}' transition target '{transition.To}' is not declared.");
            if (transition.Trigger is null)
                throw new InvalidOperationException($"Phase '{phase.Id}' transition to '{transition.To}' is missing a trigger.");

            var trigger = ResolveTrigger(transition.Trigger, phase.Id);
            if (transition.EntryOffsetMs is < 0 or > int.MaxValue)
                throw new InvalidOperationException($"Phase '{phase.Id}' has invalid entryOffsetMs.");
            if (analysis.Events.Any(e => e.CastStarts is not null))
                ValidateCastEvidence(trigger, phase.Id, analysis);

            result.Add(new TimelinePhaseTransition(
                transition.To,
                trigger,
                transition.Priority)
            {
                EntryOffsetMs = transition.EntryOffsetMs,
            });
        }

        return result;
    }

    private static void ValidateCastEvidence(TimelinePhaseTrigger trigger, string phaseId, EncounterAnalysisDocument analysis)
    {
        if (trigger.Kind == TimelinePhaseTriggerKind.AbilityCast && !analysis.Events.Any(e =>
            e.ActionId == trigger.ActionId && e.CastStarts?.Contains(true) == true))
            throw new InvalidOperationException($"Phase '{phaseId}': action {trigger.ActionId} has no observed begincast.");
        foreach (var child in trigger.Children)
            ValidateCastEvidence(child, phaseId, analysis);
    }

    private static TimelinePhaseTrigger ResolveTrigger(EncounterTriggerSpec spec, string phaseId)
    {
        switch (spec.Kind)
        {
            case "time":
                return TimelinePhaseTrigger.Time(spec.AtMs
                    ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'time' trigger without atMs."));
            case "hp-below":
                return TimelinePhaseTrigger.HpBelow(
                    (float)(spec.HpPercent
                        ?? throw new InvalidOperationException($"Phase '{phaseId}' has an 'hp-below' trigger without hpPercent.")),
                    spec.EntityDataId,
                    spec.BnpcNameId);
            case "ability-cast":
            {
                var castStage = spec.Stage?.Trim().ToLowerInvariant() switch
                {
                    null or "" or "start" => TimelineCastStage.Start,
                    "finish" => TimelineCastStage.Finish,
                    _ => throw new InvalidOperationException($"Phase '{phaseId}' ability-cast has invalid stage '{spec.Stage}'."),
                };
                return TimelinePhaseTrigger.AbilityCast(
                    spec.ActionId ?? throw new InvalidOperationException($"Phase '{phaseId}' has an 'ability-cast' trigger without actionId."),
                    spec.EntityDataId,
                    spec.BnpcNameId,
                    spec.Occurrence ?? 1,
                    castStage);
            }
            case "action-effect":
                return TimelinePhaseTrigger.ActionEffect(
                    spec.ActionId ?? throw new InvalidOperationException($"Phase '{phaseId}' has an 'action-effect' trigger without actionId."),
                    spec.EntityDataId,
                    spec.BnpcNameId,
                    spec.Occurrence ?? 1);
            case "actor-spawn":
                return TimelinePhaseTrigger.ActorSpawn(spec.NameId ?? 0u, spec.EntityDataId);
            case "actor-despawn":
                return TimelinePhaseTrigger.ActorDespawn(spec.NameId ?? 0u, spec.EntityDataId, spec.AllCleared ?? false);
            case "targetable-changed":
                return TimelinePhaseTrigger.TargetableChanged(
                    spec.Targetable ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'targetable-changed' trigger without targetable."),
                    spec.EntityDataId,
                    spec.BnpcNameId);
            case "voice-line":
                return TimelinePhaseTrigger.VoiceLine(spec.Text, spec.YellId);
            case "status-changed":
                return TimelinePhaseTrigger.StatusChanged(
                    spec.StatusId ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'status-changed' trigger without statusId."),
                    spec.Gained ?? true,
                    spec.MinStacks,
                    spec.EntityDataId,
                    spec.BnpcNameId,
                    spec.Occurrence ?? 1);
            case "headmarker":
                return TimelinePhaseTrigger.Headmarker(
                    spec.IconId ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'headmarker' trigger without iconId."),
                    spec.EntityDataId,
                    spec.BnpcNameId,
                    spec.Occurrence ?? 1);
            case "tether":
                return TimelinePhaseTrigger.Tether(
                    spec.TetherId ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'tether' trigger without tetherId."),
                    spec.Active ?? true,
                    spec.EntityDataId,
                    spec.BnpcNameId,
                    spec.Occurrence ?? 1);
            case "map-effect":
                return TimelinePhaseTrigger.MapEffect(
                    spec.Index ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'map-effect' trigger without index."),
                    spec.State ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'map-effect' trigger without state."),
                    spec.Occurrence ?? 1);
            case "director-update":
                return TimelinePhaseTrigger.DirectorUpdate(
                    spec.UpdateId ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'director-update' trigger without updateId."),
                    spec.Param1,
                    spec.Occurrence ?? 1);
            case "action-timeline":
                return TimelinePhaseTrigger.ActionTimeline(
                    spec.TimelineId ?? throw new InvalidOperationException($"Phase '{phaseId}' has an 'action-timeline' trigger without timelineId."),
                    spec.EntityDataId,
                    spec.BnpcNameId,
                    spec.Occurrence ?? 1);
            case "weather-changed" or "WeatherChanged" or "weatherChanged":
                return TimelinePhaseTrigger.WeatherChanged(
                    spec.WeatherId ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'weather-changed' trigger without weatherId."),
                    spec.Occurrence ?? 1);
            case "variable":
                return TimelinePhaseTrigger.Variable(
                    spec.VariableName ?? throw new InvalidOperationException($"Phase '{phaseId}' has a 'variable' trigger without variableName."),
                    spec.VariableValue);
            case "any":
                return TimelinePhaseTrigger.Any(ResolveChildTriggers(spec, phaseId));
            case "all":
                return TimelinePhaseTrigger.All(ResolveChildTriggers(spec, phaseId));
            default:
                throw new InvalidOperationException($"Phase '{phaseId}' uses unsupported trigger kind '{spec.Kind}'.");
        }
    }

    private static IReadOnlyList<TimelinePhaseTrigger> ResolveChildTriggers(EncounterTriggerSpec spec, string phaseId)
    {
        if (spec.Children is not { Count: > 0 })
            throw new InvalidOperationException($"Phase '{phaseId}' has a '{spec.Kind}' trigger without children.");
        return spec.Children.Select(child => ResolveTrigger(child, phaseId)).ToArray();
    }
}
