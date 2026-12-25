using System.Globalization;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Studio;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

// MultiLogPhaseAnalyzer 的跨日志对齐与统计：阶段切分、血量阈值、共识停手、目标、分桶与统计工具。
public static partial class MultiLogPhaseAnalyzer
{
    private static PhaseSplitCandidate? DetectPhaseSplit(
        List<AlignedEvent> backbone,
        List<NormalizedFight> fights,
        EncounterAnalysisOptions options)
    {
        if (fights.Count < 2 || backbone.Count < 2)
            return null;

        for (var i = 1; i < backbone.Count; i++)
        {
            var candidate = backbone[i];
            var absTimes = candidate.Observations.Select(static o => (double)o.Event.OffsetMs).ToList();
            var stdAbs = StdDev(absTimes);

            if (stdAbs <= options.DivergentTimeStdDevMs)
                continue;

            // 检查以候选事件 E* 重锚之后，后续骨干事件的时间标准差是否降到 < 1500ms。
            var subsequent = backbone.Skip(i + 1).ToList();
            if (subsequent.Count > 0)
            {
                var reanchoredConverged = true;
                foreach (var sub in subsequent)
                {
                    var deltas = new List<double>();
                    foreach (var obs in sub.Observations)
                    {
                        var anchorObs = candidate.Observations.FirstOrDefault(a => a.FightIndex == obs.FightIndex);
                        if (anchorObs is not null)
                            deltas.Add(obs.Event.OffsetMs - anchorObs.Event.OffsetMs);
                    }

                    if (deltas.Count >= 2 && StdDev(deltas) >= options.StableTimeStdDevMs)
                    {
                        reanchoredConverged = false;
                        break;
                    }
                }

                if (!reanchoredConverged)
                    continue;
            }

            // 计算 E* 之前 Boss 血量统计及 Fast/Slow 分桶收敛度。
            var hpAll = candidate.Observations
                .Where(static o => o.Event.BossHpPercentBefore is not null)
                .Select(static o => o.Event.BossHpPercentBefore!.Value)
                .ToList();

            var hpFast = candidate.Observations
                .Where(o => fights[o.FightIndex].Bucket == KillTimeBucket.Fast && o.Event.BossHpPercentBefore is not null)
                .Select(static o => o.Event.BossHpPercentBefore!.Value)
                .ToList();

            var timesSlow = candidate.Observations
                .Where(o => fights[o.FightIndex].Bucket == KillTimeBucket.Slow)
                .Select(static o => (double)o.Event.OffsetMs)
                .ToList();

            var hpSlow = candidate.Observations
                .Where(o => fights[o.FightIndex].Bucket == KillTimeBucket.Slow && o.Event.BossHpPercentBefore is not null)
                .Select(static o => o.Event.BossHpPercentBefore!.Value)
                .ToList();

            var stdHpAll = hpAll.Count >= 2 ? StdDev(hpAll) : double.MaxValue;
            var stdHpFast = hpFast.Count >= 2 ? StdDev(hpFast) : double.MaxValue;
            var stdTimeSlow = timesSlow.Count >= 2 ? StdDev(timesSlow) : double.MaxValue;
            var stdHpSlow = hpSlow.Count >= 2 ? StdDev(hpSlow) : double.MaxValue;

            var killTimes = candidate.Observations.Select(o => (double)fights[o.FightIndex].DurationMs).ToList();
            var corr = PearsonCorrelation(absTimes, killTimes);

            var hasUntargetable = fights.Any(f =>
                f.DowntimeWindows.Any(w => Math.Abs(w.StartMs - (candidate.Observations.FirstOrDefault()?.Event.OffsetMs ?? 0)) <= 5_000));

            if (stdHpAll < options.StableHpStdDevPercent)
            {
                var threshold = ComputeHpThreshold(hpAll);
                return new PhaseSplitCandidate(
                    i,
                    candidate,
                    candidate.Key.ActionId,
                    (long)Math.Round(Median(absTimes)),
                    threshold,
                    IsDualGated: false,
                    SlowTimeFallbackMs: 0,
                    hasUntargetable,
                    new EncounterEvidenceEntry(
                        "phase-split",
                        $"Split at E*={candidate.Representative.Name ?? candidate.Key.ActionId.ToString(CultureInfo.InvariantCulture)}: sigma_t={stdAbs:0}ms, sigma_hp={stdHpAll:0.00}%, hpThreshold={threshold:0.#}%.",
                        Metrics: new Dictionary<string, double>
                        {
                            ["sigmaTimeMs"] = stdAbs,
                            ["sigmaHpPercent"] = stdHpAll,
                            ["corrKillTime"] = corr,
                            ["hpThresholdPercent"] = threshold,
                        }));
            }

            if (stdHpFast < options.StableHpStdDevPercent
                && stdTimeSlow < options.StableTimeStdDevMs
                && stdHpSlow >= options.StableHpStdDevPercent)
            {
                var threshold = ComputeHpThreshold(hpFast);
                var slowTimeMs = (long)Math.Round(Median(timesSlow));
                return new PhaseSplitCandidate(
                    i,
                    candidate,
                    candidate.Key.ActionId,
                    (long)Math.Round(Median(absTimes)),
                    threshold,
                    IsDualGated: true,
                    SlowTimeFallbackMs: slowTimeMs,
                    hasUntargetable,
                    new EncounterEvidenceEntry(
                        "phase-split-dual",
                        $"Dual-gated split at E*: fast bucket converges on HP (sigma_hp_fast={stdHpFast:0.00}%, threshold={threshold:0.#}%), slow bucket converges on time (sigma_t_slow={stdTimeSlow:0}ms, time={slowTimeMs}ms).",
                        Metrics: new Dictionary<string, double>
                        {
                            ["sigmaHpFastPercent"] = stdHpFast,
                            ["sigmaTimeSlowMs"] = stdTimeSlow,
                            ["sigmaHpSlowPercent"] = stdHpSlow,
                            ["hpThresholdPercent"] = threshold,
                            ["slowTimeMs"] = slowTimeMs,
                        }));
            }
        }

        return null;
    }

    private static float ComputeHpThreshold(List<double> observedHp)
    {
        if (observedHp.Count == 0)
            return 70f;
        var mean = observedHp.Average();
        var max = observedHp.Max();
        var rounded = Math.Round(mean);
        if (Math.Abs(mean - rounded) <= 0.6 && max < rounded)
            return (float)Math.Clamp(rounded, 1.0, 99.9);
        return (float)Math.Clamp(Math.Round(max + 0.5, 1), 1.0, 99.9);
    }

    private static List<NormalizedFight> ShiftFightsFromAnchor(
        List<NormalizedFight> fights,
        Dictionary<int, long> anchorByFight)
    {
        var shifted = new List<NormalizedFight>(fights.Count);
        for (var i = 0; i < fights.Count; i++)
        {
            var f = fights[i];
            var anchor = anchorByFight[i];
            var shiftedEvents = f.Events
                .Where(e => e.OffsetMs >= anchor)
                .Select(e => e with { OffsetMs = e.OffsetMs - anchor })
                .ToList();
            var shiftedDowntime = f.DowntimeWindows
                .Where(w => w.EndMs > anchor)
                .Select(w => new TimelineInterval(Math.Max(0L, w.StartMs - anchor), w.EndMs - anchor))
                .ToList();

            shifted.Add(new NormalizedFight
            {
                ReportCode = f.ReportCode,
                FightId = f.FightId,
                EncounterId = f.EncounterId,
                EncounterName = f.EncounterName,
                ZoneId = f.ZoneId,
                DurationMs = Math.Max(1_000L, f.DurationMs - anchor),
                Bucket = f.Bucket,
                PrimaryBoss = f.PrimaryBoss,
                DowntimeWindows = shiftedDowntime,
                DowntimeInferredFromPartyGap = f.DowntimeInferredFromPartyGap,
                Events = shiftedEvents,
                HpSamples = f.HpSamples,
            });
        }
        return shifted;
    }

    private static List<AlignedEvent> AlignEventsAcrossLogs(List<NormalizedFight> fights)
    {
        var map = new Dictionary<(uint ActionId, int Occurrence), AlignedEvent>();
        for (var fIdx = 0; fIdx < fights.Count; fIdx++)
        {
            var occ = new Dictionary<uint, int>();
            var events = fights[fIdx].Events;
            for (var eIdx = 0; eIdx < events.Count; eIdx++)
            {
                var ev = events[eIdx];
                var count = occ.GetValueOrDefault(ev.ActionId) + 1;
                occ[ev.ActionId] = count;

                var key = (ev.ActionId, count);
                if (!map.TryGetValue(key, out var aligned))
                {
                    aligned = new AlignedEvent(key, ev, []);
                    map[key] = aligned;
                }
                aligned.Observations.Add(new EventObservation(fIdx, ev));
            }
        }

        var list = map.Values.ToList();
        list.Sort(static (left, right) =>
        {
            var lm = left.Observations.Average(static o => (double)o.Event.OffsetMs);
            var rm = right.Observations.Average(static o => (double)o.Event.OffsetMs);
            var cmp = lm.CompareTo(rm);
            if (cmp != 0) return cmp;
            cmp = left.Key.ActionId.CompareTo(right.Key.ActionId);
            return cmp != 0 ? cmp : left.Key.Occurrence.CompareTo(right.Key.Occurrence);
        });
        return list;
    }

    private static IReadOnlyList<TimelineSegment> ComputeConsensusDowntime(
        List<NormalizedFight> fights,
        long lengthMs)
    {
        if (fights.Count == 0)
            return [];

        var first = fights[0].DowntimeWindows;
        if (first.Count == 0)
            return [];

        var consensus = new List<TimelineInterval>();
        var minSupport = Math.Max(1, (int)Math.Ceiling(fights.Count * 0.70));

        foreach (var candidate in first)
        {
            var matched = new List<TimelineInterval> { candidate };
            for (var f = 1; f < fights.Count; f++)
            {
                foreach (var other in fights[f].DowntimeWindows)
                {
                    if (Math.Min(candidate.EndMs, other.EndMs) > Math.Max(candidate.StartMs, other.StartMs)
                        || Math.Abs(candidate.StartMs - other.StartMs) <= 4_000)
                    {
                        matched.Add(other);
                        break;
                    }
                }
            }

            if (matched.Count < minSupport)
                continue;

            var startMs = Math.Clamp((long)Math.Round(Median(matched.Select(static m => (double)m.StartMs))), 0L, lengthMs - 1);
            var endMs = Math.Clamp((long)Math.Round(Median(matched.Select(static m => (double)m.EndMs))), startMs + 1, lengthMs);
            consensus.Add(new TimelineInterval(startMs, endMs));
        }

        return MergeIntervals(consensus)
            .Where(i => i.EndMs <= lengthMs && i.EndMs > i.StartMs)
            .Select(static i => new TimelineSegment(i.StartMs, i.EndMs, TimelineWindowFlags.Untargetable))
            .ToArray();
    }

    private static IReadOnlyList<TimelinePhaseScript> ProjectWindowsIntoPhase(
        long phaseStartMs,
        long phaseEndMs,
        IReadOnlyList<TimelineSegment> segments)
    {
        var result = new List<TimelinePhaseScript>();
        foreach (var seg in segments)
        {
            var start = Math.Max(seg.StartMs, phaseStartMs);
            var end = Math.Min(seg.EndMs, phaseEndMs);
            if (end > start)
                result.Add(new TimelinePhaseScript(start - phaseStartMs, end - start, seg.Window));
        }
        return result;
    }

    private static IReadOnlyList<TimelineTarget> BuildTargets(
        List<NormalizedFight> fights,
        long lengthMs,
        LuminaLookupAdapter lumina,
        List<EncounterUnresolvedEntry> unresolved,
        bool allowUnverifiedGameIdFallback = false,
        IReadOnlySet<long>? priorityGameIds = null)
    {
        if (fights.Count == 0)
            return [];

        var dict = StudioGameDictionaryLoader.Load();
        var minSupport = Math.Max(1, (int)Math.Ceiling(fights.Count * 0.70));
        var gameIds = new HashSet<long>();
        foreach (var fight in fights)
        {
            foreach (var gameId in fight.TargetObservations.Keys)
                gameIds.Add(gameId);
        }

        if (gameIds.Count == 0)
        {
            var boss = fights.Select(static f => f.PrimaryBoss).FirstOrDefault(static b => b is not null);
            if (boss is null)
            {
                unresolved.Add(new EncounterUnresolvedEntry(
                    "missing-boss-actor",
                    "missing-data-id",
                    "No primary Boss actor was identified in the sample logs.",
                    "Omitted schedule.targets; runtime uses default primary target."));
                return [];
            }
            gameIds.Add(boss.GameId);
        }

        var candidates = new List<TargetCandidate>();
        foreach (var gameId in gameIds.OrderBy(static id => id))
        {
            if (gameId <= 0 || gameId >= 1_000_000)
                continue;

            var isPriority = priorityGameIds?.Contains(gameId) == true;
            var matchedFights = new List<(int FightIndex, FightTargetObservation Obs)>();
            var isBossSubType = false;
            var totalEvents = 0;
            var totalCasts = 0;
            var maxConcurrent = 1;
            string? bestName = null;

            for (var i = 0; i < fights.Count; i++)
            {
                if (!fights[i].TargetObservations.TryGetValue(gameId, out var obs))
                    continue;

                var hasValidEvidence = obs.HasTargetabilityTrue
                    || obs.HasDamageTaken
                    || obs.HasDeath
                    || (obs.IsBossSubType && (obs.HasTargetabilityAny || obs.HasHpSamples || obs.EventCount > 0))
                    || isPriority;

                // 过滤仅出现 targetable=false 且从未吃伤/死亡的场地装饰 NPC（如外场龙/机制替身）。
                if (!isPriority && !obs.IsBossSubType && !obs.HasTargetabilityTrue && !obs.HasDamageTaken && !obs.HasDeath)
                    continue;
                if (!hasValidEvidence)
                    continue;

                matchedFights.Add((i, obs));
                isBossSubType |= obs.IsBossSubType;
                totalEvents += obs.EventCount;
                totalCasts += obs.CastCount;
                if (obs.MaxConcurrentInstances > maxConcurrent)
                    maxConcurrent = obs.MaxConcurrentInstances;
                if (string.IsNullOrWhiteSpace(bestName) && !string.IsNullOrWhiteSpace(obs.Name))
                    bestName = obs.Name;
            }

            if (matchedFights.Count < minSupport && !isPriority)
                continue;
            if (matchedFights.Count == 0)
                continue;

            // 解析 DataId / BnpcNameId / Name：优先 Lumina，其次内置 game-dict.json；均缺且未开回退则诚实记录 unresolved。
            uint dataId;
            uint? bnpcNameId;
            string? resolvedName;
            IReadOnlyDictionary<string, string>? nameI18n;

            if (lumina.TryGetBnpc(gameId, bestName, out var bnpcInfo) && bnpcInfo.DataId > 0)
            {
                dataId = bnpcInfo.DataId;
                bnpcNameId = bnpcInfo.BnpcNameId ?? StudioGameDictionaryLoader.TryGetTargetBnpcNameId(dict, dataId);
                resolvedName = !string.IsNullOrWhiteSpace(bnpcInfo.Name) ? bnpcInfo.Name : bestName;
                nameI18n = StudioGameDictionaryLoader.TryGetTargetI18n(dict, dataId);
            }
            else if (gameId <= uint.MaxValue && StudioGameDictionaryLoader.TryGetTargetI18n(dict, (uint)gameId) is { } dictI18n)
            {
                dataId = (uint)gameId;
                bnpcNameId = StudioGameDictionaryLoader.TryGetTargetBnpcNameId(dict, dataId);
                resolvedName = StudioGameDictionaryLoader.TryGetTargetName(dict, dataId) ?? bestName;
                nameI18n = dictI18n;
            }
            else if (allowUnverifiedGameIdFallback && gameId <= uint.MaxValue)
            {
                dataId = (uint)gameId;
                bnpcNameId = null;
                resolvedName = bestName;
                nameI18n = null;
                unresolved.Add(new EncounterUnresolvedEntry(
                    $"unverified-data-id-{gameId}",
                    "unverified-data-id",
                    $"Target '{bestName ?? "Unknown"}' (gameID={gameId}) has no Lumina or game-dict entry; used actor.gameID as DataId.",
                    $"Emitted dataId={dataId}; verify BNpcBase.DataId and bnpcNameId."));
            }
            else
            {
                unresolved.Add(new EncounterUnresolvedEntry(
                    $"missing-data-id-{gameId}",
                    "missing-data-id",
                    $"Boss '{bestName ?? "Unknown"}' (gameID={gameId}) has no Lumina DataId mapping.",
                    "Omitted from schedule.targets rather than guessing DataId=0."));
                continue;
            }

            var consensusIntervals = ComputeConsensusTargetIntervals(
                matchedFights.Select(static x => (x.FightIndex, x.Obs.TargetableIntervals)).ToList(),
                lengthMs);

            long spawnMs;
            long? despawnMs;
            IReadOnlyList<TimelineInterval> targetableIntervals;
            if (consensusIntervals.Count > 0)
            {
                spawnMs = Math.Clamp(consensusIntervals[0].StartMs, 0L, Math.Max(0L, lengthMs - 1));
                var lastEnd = Math.Clamp(consensusIntervals[^1].EndMs, spawnMs + 1, lengthMs);
                var reachesFightEnd = lastEnd >= lengthMs - 2_000L;
                despawnMs = reachesFightEnd ? null : lastEnd;
                targetableIntervals = consensusIntervals
                    .Select(iv => new TimelineInterval(
                        Math.Clamp(iv.StartMs, spawnMs, Math.Max(spawnMs, (despawnMs ?? lengthMs) - 1)),
                        Math.Clamp(iv.EndMs, Math.Min(spawnMs + 1, despawnMs ?? lengthMs), despawnMs ?? lengthMs)))
                    .Where(static iv => iv.EndMs > iv.StartMs)
                    .ToArray();
            }
            else
            {
                spawnMs = 0L;
                despawnMs = null;
                targetableIntervals = [];
            }

            var totalDurationMs = targetableIntervals.Count > 0
                ? targetableIntervals.Sum(static iv => iv.EndMs - iv.StartMs)
                : (despawnMs ?? lengthMs) - spawnMs;

            var initialRole = isBossSubType || isPriority || (maxConcurrent <= 1 && totalDurationMs >= 10_000)
                ? TimelineTargetRole.Focus
                : TimelineTargetRole.Aoe;

            candidates.Add(new TargetCandidate(
                gameId,
                dataId,
                bnpcNameId,
                resolvedName,
                nameI18n,
                initialRole,
                spawnMs,
                despawnMs,
                targetableIntervals,
                isPriority,
                isBossSubType,
                totalEvents,
                totalCasts,
                totalDurationMs));
        }

        if (candidates.Count == 0)
            return [];

        ResolveFocusConcurrencyConflicts(candidates, lengthMs, unresolved);

        // 按 spawnMs 升序、Focus 优先、DataId 升序稳定排序，并生成唯一 ASCII ID。
        candidates.Sort(static (left, right) =>
        {
            var cmp = left.SpawnMs.CompareTo(right.SpawnMs);
            if (cmp != 0) return cmp;
            cmp = left.Role.CompareTo(right.Role);
            if (cmp != 0) return cmp;
            return left.DataId.CompareTo(right.DataId);
        });

        var result = new List<TimelineTarget>(candidates.Count);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            var id = candidates.Count == 1
                ? "boss"
                : BuildTargetSlug(c.Name, c.DataId, usedIds);
            usedIds.Add(id);

            result.Add(new TimelineTarget(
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
            });
        }

        return result;
    }

    private static List<TimelineInterval> ComputeConsensusTargetIntervals(
        List<(int FightIndex, IReadOnlyList<TimelineInterval> Intervals)> perFight,
        long lengthMs)
    {
        if (perFight.Count == 0 || lengthMs <= 0)
            return [];

        var nonEmptyFights = perFight.Where(static x => x.Intervals.Count > 0).ToList();
        if (nonEmptyFights.Count == 0)
            return [];

        // 若绝大多数场次均仅观测到 1 段活跃区间（如单阶段 Boss 或中场小怪），通常取跨场中位起止，避免快慢杀漂移超过 4s 拆散聚类；
        // 但若不同场次的区间几乎不重叠（如随机顺序分波次刷新的小怪），中位数会截断另一波次，改取联合包络。
        var singleIntervalFights = nonEmptyFights.Where(static x => x.Intervals.Count == 1).ToList();
        var minSingleSupport = Math.Max(1, (int)Math.Ceiling(perFight.Count * 0.70));
        if (singleIntervalFights.Count >= minSingleSupport && singleIntervalFights.Count == nonEmptyFights.Count)
        {
            var minStart = singleIntervalFights.Min(static x => x.Intervals[0].StartMs);
            var maxStart = singleIntervalFights.Max(static x => x.Intervals[0].StartMs);
            var minEnd = singleIntervalFights.Min(static x => x.Intervals[0].EndMs);
            var maxEnd = singleIntervalFights.Max(static x => x.Intervals[0].EndMs);

            long rawStart;
            long rawEnd;
            if (singleIntervalFights.Count >= 2 && maxStart >= minEnd - 2_000L)
            {
                rawStart = minStart;
                rawEnd = maxEnd;
            }
            else
            {
                rawStart = (long)Math.Round(Median(singleIntervalFights.Select(static x => (double)x.Intervals[0].StartMs)));
                rawEnd = (long)Math.Round(Median(singleIntervalFights.Select(static x => (double)x.Intervals[0].EndMs)));
            }

            var startMs = Math.Clamp(rawStart, 0L, Math.Max(0L, lengthMs - 1));
            var endMs = Math.Clamp(rawEnd, startMs + 1, lengthMs);
            return endMs > startMs ? [new TimelineInterval(startMs, endMs)] : [];
        }

        var allWithFight = new List<(int FightIndex, TimelineInterval Interval)>();
        foreach (var (fightIdx, intervals) in nonEmptyFights)
        {
            foreach (var iv in intervals)
            {
                if (iv.EndMs > iv.StartMs)
                    allWithFight.Add((fightIdx, iv));
            }
        }

        if (allWithFight.Count == 0)
            return [];

        allWithFight.Sort(static (a, b) => a.Interval.StartMs.CompareTo(b.Interval.StartMs));
        var clusters = new List<(List<TimelineInterval> Intervals, HashSet<int> Fights)>();

        foreach (var (fightIdx, interval) in allWithFight)
        {
            var matchedIndex = -1;
            for (var c = 0; c < clusters.Count; c++)
            {
                if (clusters[c].Fights.Contains(fightIdx))
                    continue;
                if (clusters[c].Intervals.Any(existing =>
                    Math.Min(existing.EndMs, interval.EndMs) > Math.Max(existing.StartMs, interval.StartMs)
                    || Math.Abs(existing.StartMs - interval.StartMs) <= 8_000))
                {
                    matchedIndex = c;
                    break;
                }
            }

            if (matchedIndex < 0)
                clusters.Add(([interval], [fightIdx]));
            else
            {
                clusters[matchedIndex].Intervals.Add(interval);
                clusters[matchedIndex].Fights.Add(fightIdx);
            }
        }

        var minClusterSupport = Math.Max(1, (int)Math.Ceiling(perFight.Count * 0.70));
        var consensus = new List<TimelineInterval>();
        foreach (var (group, fightsCovered) in clusters)
        {
            if (fightsCovered.Count < minClusterSupport)
                continue;
            var startMs = Math.Clamp((long)Math.Round(Median(group.Select(static iv => (double)iv.StartMs))), 0L, Math.Max(0L, lengthMs - 1));
            var endMs = Math.Clamp((long)Math.Round(Median(group.Select(static iv => (double)iv.EndMs))), startMs + 1, lengthMs);
            if (endMs > startMs)
                consensus.Add(new TimelineInterval(startMs, endMs));
        }

        if (consensus.Count == 0)
        {
            // 多段区间因快慢杀漂移或分波随机刷新未聚出 70% 簇时，退化为跨波次联合包络，避免截断波次或回落为 [0, lengthMs]。
            var startMs = Math.Clamp(allWithFight.Min(static x => x.Interval.StartMs), 0L, Math.Max(0L, lengthMs - 1));
            var endMs = Math.Clamp(allWithFight.Max(static x => x.Interval.EndMs), startMs + 1, lengthMs);
            if (endMs > startMs)
                consensus.Add(new TimelineInterval(startMs, endMs));
        }

        return MergeIntervals(consensus)
            .Where(iv => iv.EndMs <= lengthMs && iv.EndMs > iv.StartMs)
            .ToList();
    }

    private static void ResolveFocusConcurrencyConflicts(
        List<TargetCandidate> candidates,
        long lengthMs,
        List<EncounterUnresolvedEntry> unresolved)
    {
        // 与 TimelineScheduleReader.ValidateFocusConcurrency 完全一致的扫描线，确保任意时刻并发 focus <= 2。
        for (var guard = 0; guard < candidates.Count; guard++)
        {
            var events = new List<(long TimeMs, int Delta, int Index)>();
            for (var i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (c.Role != TimelineTargetRole.Focus)
                    continue;

                var intervals = c.TargetableIntervals.Count > 0
                    ? c.TargetableIntervals
                    : [new TimelineInterval(c.SpawnMs, c.DespawnMs ?? lengthMs)];
                foreach (var iv in intervals)
                {
                    if (iv.EndMs <= iv.StartMs)
                        continue;
                    events.Add((iv.StartMs, 1, i));
                    events.Add((iv.EndMs, -1, i));
                }
            }

            events.Sort(static (left, right) =>
                left.TimeMs != right.TimeMs ? left.TimeMs.CompareTo(right.TimeMs) : left.Delta.CompareTo(right.Delta));

            var active = new HashSet<int>();
            long overflowTime = -1;
            for (var e = 0; e < events.Count;)
            {
                var timeMs = events[e].TimeMs;
                // 同时间戳先处理全部结束再处理全部开始，避免在同时刷新的小怪波次中途截断 active 集合漏掉兄弟小怪。
                while (e < events.Count && events[e].TimeMs == timeMs)
                {
                    var (_, delta, index) = events[e++];
                    if (delta > 0)
                        active.Add(index);
                    else
                        active.Remove(index);
                }

                if (active.Count > 2)
                {
                    overflowTime = timeMs;
                    break;
                }
            }

            if (overflowTime < 0)
                return;

            // 多小怪并发波次对称降级，避免随机留存一只兄弟小怪或非主 Boss 大体型怪作为 focus 压过其余小怪：
            // 1. 存在 >=2 只非 spec 优先、非 Boss 并发小怪且没有 spec 优先或主 Boss（开场 <=5s 出现或持续到战斗结束）时，将当前非优先目标整波降为 aoe；
            // 2. 存在主 Boss/spec 优先目标且并发 >=2 只非优先非 Boss 小怪时，将这批兄弟小怪整波降为 aoe；
            // 3. 其余场景（如三门神双 Boss + 1 小怪）保持单目标降权规则，保留前 2 个 focus。
            var nonPriorityAdds = active
                .Where(i => !candidates[i].IsPriorityInSpec && !candidates[i].IsBossSubType)
                .ToList();
            var hasPrimaryOrPriorityBoss = active.Any(i =>
                candidates[i].IsPriorityInSpec
                || (candidates[i].IsBossSubType && (candidates[i].SpawnMs <= 5_000L || candidates[i].DespawnMs is null)));

            if (nonPriorityAdds.Count >= 2)
            {
                var targetsToDemote = hasPrimaryOrPriorityBoss
                    ? nonPriorityAdds
                    : active.Where(i => !candidates[i].IsPriorityInSpec).ToList();
                if (targetsToDemote.Count > 0)
                {
                    foreach (var idx in targetsToDemote.OrderBy(i => candidates[i].DataId))
                    {
                        var demotedWave = candidates[idx];
                        candidates[idx] = demotedWave with { Role = TimelineTargetRole.Aoe };
                        unresolved.Add(new EncounterUnresolvedEntry(
                            $"focus-concurrency-demoted-{demotedWave.DataId}",
                            "target-role-demoted",
                            $"Target '{demotedWave.Name ?? demotedWave.DataId.ToString(CultureInfo.InvariantCulture)}' (dataId={demotedWave.DataId}) overlapped >2 concurrent focus targets in multi-add wave at {overflowTime}ms.",
                            "Demoted multi-add wave targets symmetrically from focus to aoe to satisfy ValidateFocusConcurrency <= 2 without shadowing sibling adds."));
                    }
                    continue;
                }
            }

            // 按 (是否在 spec windowGameIds, 是否 Boss, 事件数, 总可选中时长) 降序保留前 2 个，最低者降级为 aoe。
            var toDemote = active
                .OrderBy(i => candidates[i].IsPriorityInSpec ? 1 : 0)
                .ThenBy(i => candidates[i].IsBossSubType ? 1 : 0)
                .ThenBy(i => candidates[i].TotalEvents)
                .ThenBy(i => candidates[i].TotalDurationMs)
                .ThenByDescending(i => candidates[i].DataId)
                .First();

            var demoted = candidates[toDemote];
            candidates[toDemote] = demoted with { Role = TimelineTargetRole.Aoe };
            unresolved.Add(new EncounterUnresolvedEntry(
                $"focus-concurrency-demoted-{demoted.DataId}",
                "target-role-demoted",
                $"Target '{demoted.Name ?? demoted.DataId.ToString(CultureInfo.InvariantCulture)}' (dataId={demoted.DataId}) overlapped >2 concurrent focus targets at {overflowTime}ms.",
                "Demoted role from focus to aoe to satisfy ValidateFocusConcurrency <= 2."));
        }
    }

    private static string BuildTargetSlug(string? name, uint dataId, HashSet<string> usedIds)
    {
        var sb = new StringBuilder();
        var prevUnderscore = false;
        if (!string.IsNullOrWhiteSpace(name))
        {
            foreach (var ch in name.Trim())
            {
                if (char.IsAsciiLetterOrDigit(ch))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                    prevUnderscore = false;
                }
                else if (sb.Length > 0 && !prevUnderscore)
                {
                    sb.Append('_');
                    prevUnderscore = true;
                }
            }
        }

        var stem = sb.ToString().Trim('_');
        if (string.IsNullOrEmpty(stem))
            stem = $"target_{dataId}";

        if (!usedIds.Contains(stem))
            return stem;

        var withId = $"{stem}_{dataId}";
        if (!usedIds.Contains(withId))
            return withId;

        var suffix = 2;
        while (usedIds.Contains($"{withId}_{suffix}"))
            suffix++;
        return $"{withId}_{suffix}";
    }

    private sealed record TargetCandidate(
        long GameId,
        uint DataId,
        uint? BnpcNameId,
        string? Name,
        IReadOnlyDictionary<string, string>? NameI18n,
        TimelineTargetRole Role,
        long SpawnMs,
        long? DespawnMs,
        IReadOnlyList<TimelineInterval> TargetableIntervals,
        bool IsPriorityInSpec,
        bool IsBossSubType,
        int TotalEvents,
        int TotalCasts,
        long TotalDurationMs);

    private static void CollectUnknownDamageUnresolved(
        IReadOnlyList<TimelineEncounterEvent> globalEvents,
        TimelinePhaseGraph graph,
        List<EncounterUnresolvedEntry> unresolved)
    {
        var all = new List<TimelineEncounterEvent>(globalEvents);
        foreach (var phase in graph.Phases)
            all.AddRange(phase.Events);

        var unknownIds = new HashSet<uint>();
        foreach (var ev in all)
        {
            if (ev.Kind is TimelineEncounterEventKind.Raidwide or TimelineEncounterEventKind.TankBuster
                or TimelineEncounterEventKind.MultiHit or TimelineEncounterEventKind.Bleed
                && ev.DamageType == TimelineDamageType.Unknown
                && unknownIds.Add(ev.ActionId))
            {
                unresolved.Add(new EncounterUnresolvedEntry(
                    $"unknown-damage-type-{ev.ActionId}",
                    "unknown-damage-type",
                    $"Action {ev.Name ?? ev.ActionId.ToString(CultureInfo.InvariantCulture)} ({ev.ActionId}) has Unknown damageType without Lumina lookup.",
                    "Marked damageType=Unknown."));
            }
        }
    }

    private static void AssignBuckets(List<NormalizedFight> fights)
    {
        if (fights.Count == 0)
            return;

        // 若调用方已在缓存中标注 Bucket，尊重之。
        if (fights.All(static f => Enum.TryParse<KillTimeBucket>(f.BucketString, ignoreCase: true, out _)))
        {
            foreach (var f in fights)
                f.Bucket = Enum.Parse<KillTimeBucket>(f.BucketString!, ignoreCase: true);
            return;
        }

        if (fights.Count == 1)
        {
            fights[0].Bucket = KillTimeBucket.Median;
            return;
        }

        if (fights.Count == 2)
        {
            fights[0].Bucket = KillTimeBucket.Fast;
            fights[1].Bucket = KillTimeBucket.Slow;
            return;
        }

        for (var i = 0; i < fights.Count; i++)
        {
            var ratio = i / (double)(fights.Count - 1);
            fights[i].Bucket = ratio <= 0.34
                ? KillTimeBucket.Fast
                : ratio >= 0.66
                    ? KillTimeBucket.Slow
                    : KillTimeBucket.Median;
        }
    }

    private static void AddBucketEvidence(List<NormalizedFight> fights, List<EncounterEvidenceEntry> evidence)
    {
        var fast = fights.Where(static f => f.Bucket == KillTimeBucket.Fast).ToList();
        var median = fights.Where(static f => f.Bucket == KillTimeBucket.Median).ToList();
        var slow = fights.Where(static f => f.Bucket == KillTimeBucket.Slow).ToList();

        var metrics = new Dictionary<string, double>
        {
            ["totalFights"] = fights.Count,
            ["fastCount"] = fast.Count,
            ["medianCount"] = median.Count,
            ["slowCount"] = slow.Count,
            ["minDurationMs"] = fights.Min(static f => f.DurationMs),
            ["medianDurationMs"] = Median(fights.Select(static f => (double)f.DurationMs)),
            ["maxDurationMs"] = fights.Max(static f => f.DurationMs),
        };

        evidence.Add(new EncounterEvidenceEntry(
            "fflogs-kill-buckets",
            $"Analyzed {fights.Count} fight logs across kill-time buckets (fast={fast.Count}, median={median.Count}, slow={slow.Count}).",
            fights.Select(static f => $"{f.ReportCode}:{f.FightId}").ToArray(),
            metrics));
    }

    private static long ComputeConsensusLengthMs(List<NormalizedFight> fights)
    {
        var maxKill = fights.Max(static f => f.DurationMs);
        // 向上取整到 1000ms，确保所有事件与段在 lengthMs 范围内。
        return Math.Max(1_000L, ((maxKill + 999L) / 1_000L) * 1_000L);
    }

    private static double? GetBossHpBefore(List<(long OffsetMs, double HpPercent)> samples, long offsetMs)
    {
        double? best = null;
        var bestDist = long.MaxValue;
        for (var i = 0; i < samples.Count; i++)
        {
            var (t, hp) = samples[i];
            if (t <= offsetMs)
            {
                var dist = offsetMs - t;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = hp;
                }
            }
        }

        if (best is not null)
            return best;

        for (var i = 0; i < samples.Count; i++)
        {
            var (t, hp) = samples[i];
            var dist = Math.Abs(t - offsetMs);
            if (dist <= 500 && dist < bestDist)
            {
                bestDist = dist;
                best = hp;
            }
        }

        return best;
    }

    private static bool IsKnownPlayerSubType(string? subType) => subType is not null &&
        (TankSubTypes.Contains(subType)
         || subType.Equals("Bard", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Machinist", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Dancer", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("WhiteMage", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Scholar", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Astrologian", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Sage", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Dragoon", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Monk", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Ninja", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Samurai", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Reaper", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Viper", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("BlackMage", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Summoner", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("RedMage", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Pictomancer", StringComparison.OrdinalIgnoreCase)
         || subType.Equals("Player", StringComparison.OrdinalIgnoreCase));

    private static bool IsAutoAttack(uint actionId, string? primaryName, string? fallbackName = null) =>
        IsAutoAttackAction(actionId, primaryName, fallbackName);

    private static TimelineDamageType ParseAbilityDamageType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return TimelineDamageType.Unknown;
        if (raw.Equals("Physical", StringComparison.OrdinalIgnoreCase) || raw == "1" || raw == "128")
            return TimelineDamageType.Physical;
        if (raw.Equals("Magical", StringComparison.OrdinalIgnoreCase) || raw == "64" || raw == "1024")
            return TimelineDamageType.Magical;
        if (raw.Equals("Darkness", StringComparison.OrdinalIgnoreCase) || raw == "32")
            return TimelineDamageType.Darkness;
        return TimelineDamageType.Unknown;
    }

    private static List<TimelineInterval> MergeIntervals(List<TimelineInterval> intervals)
    {
        if (intervals.Count <= 1)
            return intervals;
        intervals.Sort(static (a, b) => a.StartMs.CompareTo(b.StartMs));
        var merged = new List<TimelineInterval>(intervals.Count) { intervals[0] };
        for (var i = 1; i < intervals.Count; i++)
        {
            var prev = merged[^1];
            var cur = intervals[i];
            if (cur.StartMs <= prev.EndMs)
                merged[^1] = new TimelineInterval(prev.StartMs, Math.Max(prev.EndMs, cur.EndMs));
            else
                merged.Add(cur);
        }
        return merged;
    }

    private static double Median(IEnumerable<double> values)
    {
        var arr = values.OrderBy(static v => v).ToArray();
        if (arr.Length == 0) return 0;
        var mid = arr.Length / 2;
        return arr.Length % 2 == 1 ? arr[mid] : (arr[mid - 1] + arr[mid]) * 0.5;
    }

    private static double StdDev(IReadOnlyList<double> values)
    {
        if (values.Count < 2)
            return 0.0;
        var mean = values.Average();
        var sumSq = 0.0;
        for (var i = 0; i < values.Count; i++)
        {
            var d = values[i] - mean;
            sumSq += d * d;
        }
        return Math.Sqrt(sumSq / values.Count);
    }

    private static double PearsonCorrelation(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        if (x.Count < 2 || x.Count != y.Count)
            return 0.0;
        var mx = x.Average();
        var my = y.Average();
        double num = 0, dx2 = 0, dy2 = 0;
        for (var i = 0; i < x.Count; i++)
        {
            var dx = x[i] - mx;
            var dy = y[i] - my;
            num += dx * dy;
            dx2 += dx * dx;
            dy2 += dy * dy;
        }
        var den = Math.Sqrt(dx2 * dy2);
        return den > 1e-9 ? num / den : 0.0;
    }
}
