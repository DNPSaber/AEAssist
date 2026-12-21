using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

// MultiLogPhaseAnalyzer 的阶段图构建：子阶段分歧、乱序池、互斥分支、中位事件与同步点。
public static partial class MultiLogPhaseAnalyzer
{
    private static (
        IReadOnlyList<TimelineEncounterEvent> GlobalEvents,
        TimelinePhaseGraph PhaseGraph,
        IReadOnlyList<TimelineSegment> GlobalSegments) BuildScheduleStructure(
        List<NormalizedFight> fights,
        long lengthMs,
        EncounterAnalysisOptions options,
        EncounterEventFilterMode filterMode,
        List<EncounterEvidenceEntry> evidence,
        List<EncounterUnresolvedEntry> unresolved)
    {
        // 为每场日志里的每个事件分配 (ActionId, Occurrence) 键（全量事件用于骨干、阶段切分与校准）。
        var aligned = AlignEventsAcrossLogs(fights);

        // 提取强共现骨干事件（出现在 >= 75% 日志中，或仅 1 份日志时全部）。
        var minPresence = Math.Max(1, (int)Math.Ceiling(fights.Count * 0.75));
        var backbone = aligned.Where(a => a.Observations.Count >= minPresence).ToList();

        // 计算全局停手共识。
        var consensusDowntime = ComputeConsensusDowntime(fights, lengthMs);

        // 优先检查是否存在明确的阶段切分点 E*（绝对时间发散 sigma_t > 5000ms，重锚后 sigma_t' < 1500ms）。
        var split = DetectPhaseSplit(backbone, fights, options);
        if (split is { } s)
        {
            evidence.Add(s.Evidence);
            return BuildSplitPhaseGraph(fights, aligned, backbone, s, consensusDowntime, lengthMs, options, filterMode, evidence, unresolved);
        }

        // 检查单一时间轴内部是否存在“互斥随机分支”或“乱序子块池”。
        var branchOrPool = TryBuildDivergentSubPhases(
            "p1", "Phase 1", 0L, fights, aligned, consensusDowntime, lengthMs, options, filterMode, evidence, unresolved);
        if (branchOrPool is not null)
            return ([], branchOrPool, consensusDowntime);

        // 标准单阶段（或仅有部分未收敛段）：纳入仅在慢速桶出现的尾段机制以标记 skippable。
        var terminalAligned = SelectTerminalEvents(aligned, backbone, fights);
        var phaseEvents = MaterializePhaseEvents(
            "p1",
            baseOffsetMs: 0L,
            terminalAligned,
            fights,
            options,
            filterMode,
            unresolved);

        var syncPoints = BuildSyncPoints(backbone, 0L, options);
        var windows = ProjectWindowsIntoPhase(0L, lengthMs, consensusDowntime);
        var p1DurationMs = Math.Max(1L, (long)Math.Round(Median(fights.Select(static f => (double)f.DurationMs))));

        var p1 = new TimelinePhase(
            "p1",
            "Phase 1",
            entryTrigger: null,
            windows: windows,
            events: phaseEvents,
            transitions: [],
            syncPoints: syncPoints,
            reentrant: false)
        {
            ExpectedDurationMs = p1DurationMs,
        };

        var graph = new TimelinePhaseGraph("p1", [p1]);
        evidence.Add(new EncounterEvidenceEntry(
            "phase-segmentation",
            $"Single fixed-time phase p1 with {phaseEvents.Count} events and {syncPoints.Count} syncPoints (sigma_t < {options.StableTimeStdDevMs:0}ms).",
            Metrics: new Dictionary<string, double>
            {
                ["eventCount"] = phaseEvents.Count,
                ["syncPointCount"] = syncPoints.Count,
            }));

        return ([], graph, consensusDowntime);
    }

    private static (
        IReadOnlyList<TimelineEncounterEvent> GlobalEvents,
        TimelinePhaseGraph PhaseGraph,
        IReadOnlyList<TimelineSegment> GlobalSegments) BuildSplitPhaseGraph(
        List<NormalizedFight> fights,
        List<AlignedEvent> allAligned,
        List<AlignedEvent> backbone,
        PhaseSplitCandidate split,
        IReadOnlyList<TimelineSegment> consensusDowntime,
        long lengthMs,
        EncounterAnalysisOptions options,
        EncounterEventFilterMode filterMode,
        List<EncounterEvidenceEntry> evidence,
        List<EncounterUnresolvedEntry> unresolved)
    {
        var splitIndex = split.BackboneIndex;
        var p1Backbone = backbone.Take(splitIndex).ToList();
        var p2Backbone = backbone.Skip(splitIndex).ToList();

        var p1EndMedian = p1Backbone.Count > 0 ? (long)Math.Round(Median(p1Backbone[^1].Observations.Select(static o => (double)o.Event.OffsetMs))) + 2_000L : split.MedianAnchorMs;
        var p2AnchorMedian = split.MedianAnchorMs;

        var p1Events = MaterializePhaseEvents("p1", 0L, p1Backbone, fights, options, filterMode, unresolved);
        var p1Sync = BuildSyncPoints(p1Backbone, 0L, options);
        var p1Windows = ProjectWindowsIntoPhase(0L, Math.Max(p1EndMedian, p2AnchorMedian), consensusDowntime);

        // P1 -> P2 转移条件（HP-below + fallback，或 Dual-gated any(hp-below, time)）。
        var p1Transitions = new List<TimelinePhaseTransition>();
        if (split.IsDualGated)
        {
            p1Transitions.Add(new TimelinePhaseTransition(
                "p2",
                TimelinePhaseTrigger.Any([
                    TimelinePhaseTrigger.HpBelow(split.HpThresholdPercent),
                    TimelinePhaseTrigger.Time(split.SlowTimeFallbackMs),
                ]),
                Priority: 10));
        }
        else
        {
            p1Transitions.Add(new TimelinePhaseTransition(
                "p2",
                TimelinePhaseTrigger.HpBelow(split.HpThresholdPercent),
                Priority: 10));
        }

        if (split.AnchorActionId > 0)
        {
            p1Transitions.Add(new TimelinePhaseTransition(
                "p2",
                TimelinePhaseTrigger.AbilityCast(split.AnchorActionId),
                Priority: 5));
        }

        if (split.HasUntargetableTransition)
        {
            p1Transitions.Add(new TimelinePhaseTransition(
                "p2",
                TimelinePhaseTrigger.TargetableChanged(false),
                Priority: 4));
        }

        var p1 = new TimelinePhase("p1", "Phase 1", null, p1Windows, p1Events, p1Transitions, p1Sync)
        {
            ExpectedDurationMs = Math.Max(1L, p2AnchorMedian),
        };

        // 检查 P2 内部是否还有分支或乱序池。
        var p2AnchorByFight = new Dictionary<int, long>();
        for (var i = 0; i < fights.Count; i++)
        {
            var obs = split.AnchorEvent.Observations.FirstOrDefault(o => o.FightIndex == i);
            p2AnchorByFight[i] = obs is not null ? obs.Event.OffsetMs : p2AnchorMedian;
        }

        var p2FightsShifted = ShiftFightsFromAnchor(fights, p2AnchorByFight);
        var p2AlignedShifted = AlignEventsAcrossLogs(p2FightsShifted);
        var p2Duration = Math.Max(10_000L, lengthMs - p2AnchorMedian);
        var p2Downtime = ProjectWindowsIntoPhase(p2AnchorMedian, lengthMs, consensusDowntime);

        var p2SubGraph = TryBuildDivergentSubPhases(
            "p2", "Phase 2", 0L, p2FightsShifted, p2AlignedShifted,
            p2Downtime.Select(static w => new TimelineSegment(w.OffsetMs, w.OffsetMs + w.DurationMs, w.Window)).ToList(),
            p2Duration, options, filterMode, evidence, unresolved);

        var phases = new List<TimelinePhase> { p1 };
        if (p2SubGraph is not null)
        {
            phases.AddRange(p2SubGraph.Phases);
        }
        else
        {
            // 按重锚后的相对偏移构建 P2 事件与校准点（纳入慢速尾段）。
            var minPresence = Math.Max(1, (int)Math.Ceiling(p2FightsShifted.Count * 0.75));
            var p2ShiftedBackbone = p2AlignedShifted.Where(a => a.Observations.Count >= minPresence).ToList();
            var p2Terminal = SelectTerminalEvents(p2AlignedShifted, p2ShiftedBackbone, p2FightsShifted);
            var p2Events = MaterializePhaseEvents("p2", 0L, p2Terminal, p2FightsShifted, options, filterMode, unresolved);
            var p2Sync = BuildSyncPoints(p2ShiftedBackbone, 0L, options);

            phases.Add(new TimelinePhase("p2", "Phase 2", null, p2Downtime, p2Events, [], p2Sync)
            {
                ExpectedDurationMs = Math.Max(1L, (long)Math.Round(Median(p2FightsShifted.Select(static f => (double)f.DurationMs)))),
            });
        }

        return ([], new TimelinePhaseGraph("p1", phases), consensusDowntime);
    }

    private static TimelinePhaseGraph? TryBuildDivergentSubPhases(
        string basePhaseId,
        string basePhaseName,
        long baseStartMs,
        List<NormalizedFight> fights,
        List<AlignedEvent> aligned,
        IReadOnlyList<TimelineSegment> downtime,
        long totalDurationMs,
        EncounterAnalysisOptions options,
        EncounterEventFilterMode filterMode,
        List<EncounterEvidenceEntry> evidence,
        List<EncounterUnresolvedEntry> unresolved)
    {
        if (fights.Count < 2)
            return null;

        // 提取每场日志里用于分支/乱序检测的机制 Cast 序列（去掉极短间隔的纯重复辅助事件，保留核心 ActionId 序列）。
        var logSequences = fights.Select(f => f.Events.Where(static e => e.ActionId > 0).ToList()).ToList();

        // 计算公共前缀长度。
        var prefixCount = 0;
        var minLen = logSequences.Min(static s => s.Count);
        while (prefixCount < minLen)
        {
            var expectedId = logSequences[0][prefixCount].ActionId;
            if (logSequences.All(s => s[prefixCount].ActionId == expectedId))
                prefixCount++;
            else
                break;
        }

        // 计算公共后缀长度（收敛块 C）。
        var suffixCount = 0;
        while (suffixCount < minLen - prefixCount)
        {
            var expectedId = logSequences[0][logSequences[0].Count - 1 - suffixCount].ActionId;
            if (logSequences.All(s => s[s.Count - 1 - suffixCount].ActionId == expectedId))
                suffixCount++;
            else
                break;
        }

        var hasDivergence = logSequences.Any(s => s.Count > prefixCount + suffixCount);
        if (!hasDivergence)
            return null;

        var middleSlices = logSequences
            .Select(s => s.Skip(prefixCount).Take(s.Count - prefixCount - suffixCount).ToList())
            .ToList();

        if (middleSlices.Any(static m => m.Count == 0))
            return null;

        // 1. 先检查“乱序子块池”：(A, B) vs (B, A) 收敛到 C。
        if (TryDetectUnorderedPool(
                basePhaseId, basePhaseName, fights, logSequences, middleSlices, prefixCount, suffixCount,
                downtime, totalDurationMs, filterMode, evidence, out var poolGraph))
        {
            return poolGraph;
        }

        // 2. 再检查“互斥随机分支”：2–4 个离散簇，各自拥有互斥的首个 actionId。
        if (TryDetectExclusiveBranches(
                basePhaseId, basePhaseName, fights, logSequences, middleSlices, prefixCount, suffixCount,
                downtime, totalDurationMs, filterMode, evidence, out var branchGraph))
        {
            return branchGraph;
        }

        return null;
    }

    private static bool TryDetectUnorderedPool(
        string basePhaseId,
        string basePhaseName,
        List<NormalizedFight> fights,
        List<List<NormalizedEvent>> logSequences,
        List<List<NormalizedEvent>> middleSlices,
        int prefixCount,
        int suffixCount,
        IReadOnlyList<TimelineSegment> downtime,
        long totalDurationMs,
        EncounterEventFilterMode filterMode,
        List<EncounterEvidenceEntry> evidence,
        out TimelinePhaseGraph graph)
    {
        graph = null!;

        // 所有日志在分歧区间内必须拥有几乎相同的 ActionId 集合（Jaccard >= 0.85），且存在 >= 2 种不同起始 ActionId。
        var firstActions = middleSlices.Select(static m => m[0].ActionId).Distinct().ToList();
        if (firstActions.Count < 2 || firstActions.Count > 4)
            return false;

        var baseSet = middleSlices[0].Select(static e => e.ActionId).ToHashSet();
        foreach (var slice in middleSlices)
        {
            var set = slice.Select(static e => e.ActionId).ToHashSet();
            var union = baseSet.Union(set).Count();
            var inter = baseSet.Intersect(set).Count();
            if (union == 0 || (double)inter / union < 0.85)
                return false;
        }

        // 将日志按起始 ActionId 分簇。
        var clusters = middleSlices
            .Select((slice, idx) => (Idx: idx, Slice: slice))
            .GroupBy(static x => x.Slice[0].ActionId)
            .OrderBy(static g => g.Key)
            .ToList();

        if (clusters.Count != 2)
            return false;

        // 从两个互换序簇中提取子块 A 与子块 B 的 ActionId 集合：
        // 簇 0 的起始前缀到簇 1 首技能首次出现之前，就是子块 A；其余为子块 B。
        var seq0 = clusters[0].First().Slice;
        var leadB = clusters[1].Key;
        var splitPos = seq0.FindIndex(e => e.ActionId == leadB);
        if (splitPos <= 0 || splitPos >= seq0.Count)
            return false;

        var blockAActionIds = seq0.Take(splitPos).Select(static e => e.ActionId).ToHashSet();
        var blockBActionIds = seq0.Skip(splitPos).Select(static e => e.ActionId).ToHashSet();
        if (blockAActionIds.Overlaps(blockBActionIds))
            return false;

        var leadA = seq0[0].ActionId;
        var phases = new List<TimelinePhase>();

        var prefixEvents = BuildMedianEventsForSlice(basePhaseId, logSequences, 0, prefixCount, baseOffsetMs: 0L, fights, filterMode: filterMode);
        var hubPhaseId = $"{basePhaseId}_pool";
        var blockAId = $"{basePhaseId}_pool_a";
        var blockBId = $"{basePhaseId}_pool_b";
        var convPhaseId = $"{basePhaseId}_converge";
        var varDoneA = $"done_{blockAId}";
        var varDoneB = $"done_{blockBId}";

        var prefixEndMs = prefixEvents.Count > 0 ? prefixEvents[^1].OffsetMs + Math.Max(1_000L, prefixEvents[^1].CastMs) : 0L;

        // 若有公共前缀阶段，先建初始阶段再切入可重入调度枢纽；否则调度枢纽本身作为起点。
        if (prefixEvents.Count > 0)
        {
            var preTransitions = new List<TimelinePhaseTransition>
            {
                new(blockAId, TimelinePhaseTrigger.AbilityCast(leadA), Priority: 10),
                new(blockBId, TimelinePhaseTrigger.AbilityCast(leadB), Priority: 10),
            };
            phases.Add(new TimelinePhase(
                basePhaseId,
                basePhaseName,
                null,
                ProjectWindowsIntoPhase(0L, prefixEndMs, downtime),
                prefixEvents,
                preTransitions,
                []));
        }

        var doneAllTrigger = TimelinePhaseTrigger.All([
            TimelinePhaseTrigger.Variable(varDoneA, "true"),
            TimelinePhaseTrigger.Variable(varDoneB, "true"),
        ]);

        TimelinePhaseTrigger convTrigger = suffixCount > 0
            ? TimelinePhaseTrigger.Any([doneAllTrigger, TimelinePhaseTrigger.AbilityCast(logSequences[0][^suffixCount].ActionId)])
            : doneAllTrigger;

        phases.Add(new TimelinePhase(
            hubPhaseId,
            $"{basePhaseName} Pool Hub",
            null,
            [],
            [],
            [
                new TimelinePhaseTransition(convPhaseId, convTrigger, Priority: 20),
                new TimelinePhaseTransition(blockAId, TimelinePhaseTrigger.AbilityCast(leadA), Priority: 10),
                new TimelinePhaseTransition(blockBId, TimelinePhaseTrigger.AbilityCast(leadB), Priority: 10),
            ],
            [],
            reentrant: true));

        // 构造 Block A / Block B 的事件列表（按各自首事件归零）。
        var blockAInstances = middleSlices.Select(m => m.Where(e => blockAActionIds.Contains(e.ActionId)).ToList()).ToList();
        var blockBInstances = middleSlices.Select(m => m.Where(e => blockBActionIds.Contains(e.ActionId)).ToList()).ToList();

        var blockAEvents = BuildMedianBlockEvents(blockAId, blockAInstances, filterMode);
        var blockBEvents = BuildMedianBlockEvents(blockBId, blockBInstances, filterMode);
        var blockADur = blockAEvents.Count > 0 ? blockAEvents[^1].OffsetMs + Math.Max(1_000L, blockAEvents[^1].CastMs) + 500L : 5_000L;
        var blockBDur = blockBEvents.Count > 0 ? blockBEvents[^1].OffsetMs + Math.Max(1_000L, blockBEvents[^1].CastMs) + 500L : 5_000L;

        phases.Add(new TimelinePhase(
            blockAId,
            $"{basePhaseName} Block A",
            null,
            [],
            blockAEvents,
            [
                new TimelinePhaseTransition(convPhaseId, convTrigger, Priority: 20),
                new TimelinePhaseTransition(blockBId, TimelinePhaseTrigger.AbilityCast(leadB), Priority: 10),
                new TimelinePhaseTransition(hubPhaseId, TimelinePhaseTrigger.Time(blockADur), Priority: 5),
            ],
            [])
        {
            ExpectedDurationMs = Math.Max(1_000L, blockADur),
        });

        phases.Add(new TimelinePhase(
            blockBId,
            $"{basePhaseName} Block B",
            null,
            [],
            blockBEvents,
            [
                new TimelinePhaseTransition(convPhaseId, convTrigger, Priority: 20),
                new TimelinePhaseTransition(blockAId, TimelinePhaseTrigger.AbilityCast(leadA), Priority: 10),
                new TimelinePhaseTransition(hubPhaseId, TimelinePhaseTrigger.Time(blockBDur), Priority: 5),
            ],
            [])
        {
            ExpectedDurationMs = Math.Max(1_000L, blockBDur),
        });

        // 收敛阶段 C（即便无后缀事件也保留收敛节点以闭环）。
        var suffixEvents = suffixCount > 0
            ? BuildMedianEventsForSlice(convPhaseId, logSequences.Select(s => s.Skip(s.Count - suffixCount).ToList()).ToList(), 0, suffixCount, 0L, fights, resetToFirstEvent: true, filterMode: filterMode)
            : [];
        phases.Add(new TimelinePhase(
            convPhaseId,
            $"{basePhaseName} Convergence",
            null,
            [],
            suffixEvents,
            [],
            []));

        var initialId = prefixEvents.Count > 0 ? basePhaseId : hubPhaseId;
        graph = new TimelinePhaseGraph(initialId, phases);

        evidence.Add(new EncounterEvidenceEntry(
            "unordered-pool",
            $"Detected reentrant unordered sub-block pool ({blockAId} <-> {blockBId}) converging to {convPhaseId} using variables [{varDoneA}, {varDoneB}].",
            Sources: fights.Select(static f => $"{f.ReportCode}:{f.FightId}").ToArray()));
        return true;
    }

    private static bool TryDetectExclusiveBranches(
        string basePhaseId,
        string basePhaseName,
        List<NormalizedFight> fights,
        List<List<NormalizedEvent>> logSequences,
        List<List<NormalizedEvent>> middleSlices,
        int prefixCount,
        int suffixCount,
        IReadOnlyList<TimelineSegment> downtime,
        long totalDurationMs,
        EncounterEventFilterMode filterMode,
        List<EncounterEvidenceEntry> evidence,
        out TimelinePhaseGraph graph)
    {
        graph = null!;

        var clusters = middleSlices
            .Select((slice, idx) => (Idx: idx, Slice: slice))
            .GroupBy(static x => x.Slice[0].ActionId)
            .OrderBy(static g => g.Key)
            .ToList();

        if (clusters.Count < 2 || clusters.Count > 4)
            return false;

        // 验证互斥性：每个簇的首技能不出现在其他簇的事件集合中。
        var clusterActionSets = clusters
            .Select(g => g.SelectMany(x => x.Slice.Select(e => e.ActionId)).ToHashSet())
            .ToList();

        for (var i = 0; i < clusters.Count; i++)
        {
            var leadAction = clusters[i].Key;
            for (var j = 0; j < clusters.Count; j++)
            {
                if (i != j && clusterActionSets[j].Contains(leadAction))
                    return false;
            }
        }

        var phases = new List<TimelinePhase>();
        var prefixEvents = BuildMedianEventsForSlice(basePhaseId, logSequences, 0, prefixCount, 0L, fights, filterMode: filterMode);
        var prefixEndMs = prefixEvents.Count > 0 ? prefixEvents[^1].OffsetMs + Math.Max(1_000L, prefixEvents[^1].CastMs) : 0L;

        var branchTransitions = new List<TimelinePhaseTransition>();
        var branchPhases = new List<TimelinePhase>();
        var convPhaseId = $"{basePhaseId}_post";
        var hasConvergence = suffixCount > 0;

        for (var c = 0; c < clusters.Count; c++)
        {
            var cluster = clusters[c];
            var leadId = cluster.Key;
            var branchId = $"{basePhaseId}_branch_{c + 1}";
            var leadName = cluster.First().Slice[0].Name ?? $"Branch {c + 1}";

            branchTransitions.Add(new TimelinePhaseTransition(
                branchId,
                TimelinePhaseTrigger.AbilityCast(leadId),
                Priority: 10));

            var branchInstances = cluster.Select(static x => x.Slice).ToList();
            var branchEvents = BuildMedianBlockEvents(branchId, branchInstances, filterMode);
            var branchDur = branchEvents.Count > 0 ? branchEvents[^1].OffsetMs + Math.Max(1_000L, branchEvents[^1].CastMs) + 500L : 5_000L;

            var postTransitions = new List<TimelinePhaseTransition>();
            if (hasConvergence)
            {
                var convLeadAction = logSequences[0][^suffixCount].ActionId;
                postTransitions.Add(new TimelinePhaseTransition(convPhaseId, TimelinePhaseTrigger.AbilityCast(convLeadAction), Priority: 10));
                postTransitions.Add(new TimelinePhaseTransition(convPhaseId, TimelinePhaseTrigger.Time(branchDur), Priority: 5));
            }

            branchPhases.Add(new TimelinePhase(
                branchId,
                $"{basePhaseName} ({leadName})",
                null,
                [],
                branchEvents,
                postTransitions,
                []));
        }

        phases.Add(new TimelinePhase(
            basePhaseId,
            basePhaseName,
            null,
            ProjectWindowsIntoPhase(0L, prefixEndMs, downtime),
            prefixEvents,
            branchTransitions,
            []));

        phases.AddRange(branchPhases);

        if (hasConvergence)
        {
            var suffixInstances = logSequences.Select(s => s.Skip(s.Count - suffixCount).ToList()).ToList();
            var suffixEvents = BuildMedianBlockEvents(convPhaseId, suffixInstances, filterMode);
            phases.Add(new TimelinePhase(convPhaseId, $"{basePhaseName} Post", null, [], suffixEvents, [], []));
        }

        graph = new TimelinePhaseGraph(basePhaseId, phases);
        evidence.Add(new EncounterEvidenceEntry(
            "exclusive-branches",
            $"Detected {clusters.Count} mutually exclusive random branches under {basePhaseId} (FirstWins on leading ability-cast).",
            Sources: fights.Select(static f => $"{f.ReportCode}:{f.FightId}").ToArray()));
        return true;
    }

    private static List<TimelineEncounterEvent> BuildMedianEventsForSlice(
        string phaseId,
        List<List<NormalizedEvent>> sequences,
        int startIndex,
        int count,
        long baseOffsetMs,
        List<NormalizedFight> fights,
        bool resetToFirstEvent = false,
        EncounterEventFilterMode filterMode = EncounterEventFilterMode.StructuralAll)
    {
        if (count <= 0)
            return [];

        var result = new List<TimelineEncounterEvent>(count);
        var occByAction = new Dictionary<uint, int>();
        var prevOffset = 0L;
        for (var i = 0; i < count; i++)
        {
            var offsets = new List<double>(sequences.Count);
            var obs = new List<EventObservation>(sequences.Count);
            for (var sIdx = 0; sIdx < sequences.Count; sIdx++)
            {
                var seq = sequences[sIdx];
                var baseT = resetToFirstEvent ? seq[startIndex].OffsetMs : baseOffsetMs;
                offsets.Add(Math.Max(0L, seq[startIndex + i].OffsetMs - baseT));
                obs.Add(new EventObservation(sIdx, seq[startIndex + i]));
            }

            var template = sequences[0][startIndex + i];
            var kind = template.Kind;
            var severity = template.Severity;
            var tags = template.Tags;

            if (filterMode == EncounterEventFilterMode.PlayerResponseAnchored)
            {
                var telemetry = ComputeEventTelemetry(obs);
                var filtered = PlayerResponseEventFilter.Evaluate(
                    template.ActionId, kind, severity, tags, in telemetry, template.IsBleedMetadata, template.WaveCount);
                if (!filtered.Keep)
                    continue;
                kind = filtered.Kind;
                severity = filtered.Severity;
                tags = filtered.Tags;
            }

            var offsetMs = Math.Max(prevOffset, (long)Math.Round(Median(offsets)));
            prevOffset = offsetMs;
            var occ = occByAction.GetValueOrDefault(template.ActionId) + 1;
            occByAction[template.ActionId] = occ;

            result.Add(new TimelineEncounterEvent(
                $"{phaseId}_{template.ActionId}_{occ}",
                offsetMs,
                template.ActionId,
                template.Name,
                template.CastMs,
                template.ImpactOffsetMs,
                kind,
                template.DamageType,
                severity,
                phaseId,
                skippable: false,
                tags: tags));
        }

        return result;
    }

    private static List<TimelineEncounterEvent> BuildMedianBlockEvents(
        string phaseId,
        List<List<NormalizedEvent>> blockInstances,
        EncounterEventFilterMode filterMode = EncounterEventFilterMode.StructuralAll)
    {
        if (blockInstances.Count == 0 || blockInstances[0].Count == 0)
            return [];

        var count = blockInstances.Min(static b => b.Count);
        var result = new List<TimelineEncounterEvent>(count);
        var occByAction = new Dictionary<uint, int>();
        var prevOffset = 0L;

        for (var i = 0; i < count; i++)
        {
            var offsets = blockInstances.Select(b => (double)Math.Max(0L, b[i].OffsetMs - b[0].OffsetMs)).ToList();
            var template = blockInstances[0][i];
            var kind = template.Kind;
            var severity = template.Severity;
            var tags = template.Tags;

            if (filterMode == EncounterEventFilterMode.PlayerResponseAnchored)
            {
                var obs = blockInstances.Select((b, idx) => new EventObservation(idx, b[i])).ToList();
                var telemetry = ComputeEventTelemetry(obs);
                var filtered = PlayerResponseEventFilter.Evaluate(
                    template.ActionId, kind, severity, tags, in telemetry, template.IsBleedMetadata, template.WaveCount);
                if (!filtered.Keep)
                    continue;
                kind = filtered.Kind;
                severity = filtered.Severity;
                tags = filtered.Tags;
            }

            var offsetMs = Math.Max(prevOffset, (long)Math.Round(Median(offsets)));
            prevOffset = offsetMs;
            var occ = occByAction.GetValueOrDefault(template.ActionId) + 1;
            occByAction[template.ActionId] = occ;

            result.Add(new TimelineEncounterEvent(
                $"{phaseId}_{template.ActionId}_{occ}",
                offsetMs,
                template.ActionId,
                template.Name,
                template.CastMs,
                template.ImpactOffsetMs,
                kind,
                template.DamageType,
                severity,
                phaseId,
                skippable: false,
                tags: tags));
        }

        return result;
    }

    private static List<AlignedEvent> SelectTerminalEvents(
        List<AlignedEvent> allAligned,
        List<AlignedEvent> backbone,
        List<NormalizedFight> fights)
    {
        var fastExists = fights.Any(static f => f.Bucket == KillTimeBucket.Fast);
        var slowExists = fights.Any(static f => f.Bucket == KillTimeBucket.Slow);
        if (!fastExists || !slowExists)
            return backbone;

        var fastMaxDuration = fights.Where(static f => f.Bucket == KillTimeBucket.Fast).Max(static f => f.DurationMs);
        var included = new HashSet<(uint ActionId, int Occurrence)>(backbone.Select(static b => b.Key));
        var merged = new List<AlignedEvent>(backbone);

        foreach (var candidate in allAligned)
        {
            if (included.Contains(candidate.Key))
                continue;

            var seenInFast = candidate.Observations.Any(o => fights[o.FightIndex].Bucket == KillTimeBucket.Fast);
            var seenInSlow = candidate.Observations.Any(o => fights[o.FightIndex].Bucket == KillTimeBucket.Slow);
            if (!seenInFast && seenInSlow && candidate.Observations.Average(static o => o.Event.OffsetMs) >= fastMaxDuration - 2_000L)
            {
                merged.Add(candidate);
                included.Add(candidate.Key);
            }
        }

        return merged;
    }

    // 当前阶段已经结束的样本不可能再观察到后续读条；和中途漏记的事件分开处理。
    private static bool IsTruncatedTail(AlignedEvent aligned, List<NormalizedFight> fights)
    {
        if (aligned.Observations.Count == fights.Count)
            return false;
        var atMs = Median(aligned.Observations.Select(static o => (double)o.Event.OffsetMs));
        return fights.Where((fight, i) => fight.DurationMs <= atMs + 500 && !aligned.Observations.Any(o => o.FightIndex == i)).Any();
    }

    private static List<TimelineEncounterEvent> MaterializePhaseEvents(
        string phaseId,
        long baseOffsetMs,
        List<AlignedEvent> alignedEvents,
        List<NormalizedFight> fights,
        EncounterAnalysisOptions options,
        EncounterEventFilterMode filterMode,
        List<EncounterUnresolvedEntry> unresolved,
        bool phaseLocal = false,
        IReadOnlySet<uint>? keepActions = null,
        IReadOnlySet<uint>? excludeActions = null)
    {
        var fastExists = fights.Any(static f => f.Bucket == KillTimeBucket.Fast);
        var slowExists = fights.Any(static f => f.Bucket == KillTimeBucket.Slow);
        var fastMaxDuration = fastExists
            ? fights.Where(static f => f.Bucket == KillTimeBucket.Fast).Max(static f => f.DurationMs)
            : long.MaxValue;

        var items = new List<(AlignedEvent Aligned, long OffsetMs, bool Skippable, TimelineEncounterEventKind Kind, TimelineEventSeverity Severity, IReadOnlyList<string>? Tags)>(alignedEvents.Count);
        foreach (var aligned in alignedEvents)
        {
            var rep = aligned.Representative;
            if (excludeActions is not null && excludeActions.Contains(rep.ActionId))
                continue;
            var kind = rep.Kind;
            var severity = rep.Severity;
            var tags = rep.Tags;

            if (filterMode == EncounterEventFilterMode.PlayerResponseAnchored)
            {
                var telemetry = ComputeEventTelemetry(aligned.Observations);
                var waveCount = Math.Max(1, aligned.Observations.Max(static o => o.Event.WaveCount));
                var filtered = PlayerResponseEventFilter.Evaluate(
                    rep.ActionId,
                    kind,
                    severity,
                    tags,
                    in telemetry,
                    rep.IsBleedMetadata,
                    waveCount,
                    keepActions);
                if (!filtered.Keep)
                    continue;
                kind = filtered.Kind;
                severity = filtered.Severity;
                tags = filtered.Tags;
            }

            var relOffsets = aligned.Observations.Select(o => (double)Math.Max(0L, o.Event.OffsetMs - baseOffsetMs)).ToList();
            var medianOffset = (long)Math.Round(Median(relOffsets));
            var stdT = StdDev(relOffsets);

            if (stdT >= options.DivergentTimeStdDevMs)
            {
                unresolved.Add(new EncounterUnresolvedEntry(
                    $"unconverged-{phaseId}-{aligned.Key.ActionId}-{aligned.Key.Occurrence}",
                    "unconverged-timing",
                    $"Event {rep.Name ?? aligned.Key.ActionId.ToString(CultureInfo.InvariantCulture)} in {phaseId} has high timing variance sigma_t={stdT:0}ms.",
                    $"Using median offset {medianOffset}ms."));
            }

            var seenInFast = aligned.Observations.Any(o => fights[o.FightIndex].Bucket == KillTimeBucket.Fast);
            var seenInSlow = aligned.Observations.Any(o => fights[o.FightIndex].Bucket == KillTimeBucket.Slow);
            // 阶段尾巴的机制在快杀日志里根本不会出现（阶段提前结束），所以每一段都要标记可跳过，
            // 不只是最后一段：人工白轴里对应的就是“正常不用管”的慢杀尾巴。
            var skippable = phaseLocal ? IsTruncatedTail(aligned, fights) : fastExists && slowExists && !seenInFast && seenInSlow
                && aligned.Observations.Average(static o => o.Event.OffsetMs) >= fastMaxDuration - 2_000L;

            items.Add((aligned, medianOffset, skippable, kind, severity, tags));
        }

        items.Sort(static (left, right) => left.OffsetMs.CompareTo(right.OffsetMs));

        var result = new List<TimelineEncounterEvent>(items.Count);
        var occByAction = new Dictionary<uint, int>();
        var prevOffset = 0L;
        for (var i = 0; i < items.Count; i++)
        {
            var (aligned, offsetMs, skippable, kind, severity, tags) = items[i];
            offsetMs = Math.Max(prevOffset, offsetMs);
            prevOffset = offsetMs;
            var rep = aligned.Representative;

            var occ = occByAction.GetValueOrDefault(rep.ActionId) + 1;
            occByAction[rep.ActionId] = occ;
            var id = $"{phaseId}_{rep.ActionId}_{occ}";

            result.Add(new TimelineEncounterEvent(
                id,
                offsetMs,
                rep.ActionId,
                rep.Name,
                rep.CastMs,
                rep.ImpactOffsetMs,
                kind,
                rep.DamageType,
                severity,
                phaseId,
                skippable,
                tags));
        }

        return result;
    }

    private static List<TimelinePhaseSyncPoint> BuildSyncPoints(
        List<AlignedEvent> backbone,
        long baseOffsetMs,
        EncounterAnalysisOptions options)
    {
        var syncPoints = new List<TimelinePhaseSyncPoint>();
        var lastSyncOffset = -10_000L;

        foreach (var aligned in backbone)
        {
            if (aligned.Key.ActionId == 0 || !aligned.Observations.All(static o => o.Event.CastStarted))
                continue;
            var relOffsets = aligned.Observations.Select(o => (double)Math.Max(0L, o.Event.OffsetMs - baseOffsetMs)).ToList();
            if (StdDev(relOffsets) >= options.StableTimeStdDevMs)
                continue;

            var expectedOffset = (long)Math.Round(Median(relOffsets));
            if (expectedOffset - lastSyncOffset < 10_000L)
                continue;

            syncPoints.Add(new TimelinePhaseSyncPoint(
                expectedOffset,
                WindowBeforeMs: 3_000,
                WindowAfterMs: 3_000,
                TimelinePhaseTrigger.AbilityCast(aligned.Key.ActionId)));
            lastSyncOffset = expectedOffset;
        }

        return syncPoints;
    }
}
