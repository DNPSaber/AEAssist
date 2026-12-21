using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

// MultiLogPhaseAnalyzer 的单场归一化：停手窗口识别与伤害事件抽取、分类。
public static partial class MultiLogPhaseAnalyzer
{
    private static NormalizedFight NormalizeFight(
        FflogsCachedFightBundle fight,
        LuminaLookupAdapter lumina,
        long gapThresholdMs)
    {
        var playerIds = new HashSet<long>();
        var tankIds = new HashSet<long>();
        var enemyActors = new Dictionary<long, FflogsEncounterActor>();

        foreach (var actor in fight.Actors)
        {
            if (string.Equals(actor.Type, "Player", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actor.Type, "Pet", StringComparison.OrdinalIgnoreCase)
                || IsKnownPlayerSubType(actor.SubType))
            {
                // 玩家召唤物（仙子、宝石兽、巴哈姆特等）的技能属于玩家侧，不能当作 Boss 机制。
                playerIds.Add(actor.Id);
                if (!string.IsNullOrWhiteSpace(actor.SubType) && TankSubTypes.Contains(actor.SubType))
                    tankIds.Add(actor.Id);
            }
            else if (string.Equals(actor.Type, "NPC", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(actor.Type, "Boss", StringComparison.OrdinalIgnoreCase))
            {
                enemyActors[actor.Id] = actor;
            }
        }

        // 若未在 Actors 声明中标注 NPC，则从敌对施法事件补充识别 Boss。
        var enemyEventCounts = new Dictionary<long, int>();
        foreach (var ev in fight.Events)
        {
            if (ev.SourceId is { } sid && !playerIds.Contains(sid))
            {
                if (ev.Type is "begincast" or "cast" or "targetabilityupdate")
                    enemyEventCounts[sid] = enemyEventCounts.GetValueOrDefault(sid) + 1;
            }
        }

        // 主 Boss 判定：优先 FFLogs 标注 subType=Boss 的演员。同一场战斗里可能同时存在同名分身、
        // 召唤物或被复用的 NPC 条目，只按事件数量投票会选中错的演员，导致整场血量曲线失真。
        long primaryBossId = 0;
        var maxCount = -1;
        foreach (var kv in enemyEventCounts)
        {
            if (!enemyActors.TryGetValue(kv.Key, out var candidate)
                || !string.Equals(candidate.SubType, "Boss", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (kv.Value > maxCount)
            {
                maxCount = kv.Value;
                primaryBossId = kv.Key;
            }
        }

        if (primaryBossId == 0)
        {
            foreach (var kv in enemyEventCounts)
            {
                if (kv.Value > maxCount)
                {
                    maxCount = kv.Value;
                    primaryBossId = kv.Key;
                }
            }
        }

        enemyActors.TryGetValue(primaryBossId, out var primaryBossActor);

        var start = fight.StartTime;
        var durationMs = Math.Max(1_000L, fight.DurationMs);

        // 提取 Boss 血量时间序列。
        var hpSamples = new List<(long OffsetMs, double HpPercent)>();
        foreach (var ev in fight.Events)
        {
            var rel = Math.Clamp(ev.Timestamp - start, 0L, durationMs);
            if (ev.SourceId == primaryBossId && ev.ResolvedSourceHp is { } shp && ev.ResolvedSourceMaxHp is > 0 and var smax)
                hpSamples.Add((rel, Math.Clamp(shp * 100.0 / smax, 0.0, 100.0)));
            else if (ev.TargetId == primaryBossId && ev.ResolvedTargetHp is { } thp && ev.ResolvedTargetMaxHp is > 0 and var tmax)
                hpSamples.Add((rel, Math.Clamp(thp * 100.0 / tmax, 0.0, 100.0)));
        }

        // 停手窗口提取：优先 targetabilityupdate；缺省时合并全队玩家的攻击/伤害时间戳。
        var downtime = ExtractDowntimeWindows(fight, start, durationMs, playerIds, primaryBossId, gapThresholdMs, out var inferred);
        var targetObservations = ExtractFightTargetObservations(fight, start, durationMs, enemyActors);

        // 事件配对、多段聚合与玩家防御响应匹配。
        var playerDefensiveCasts = ExtractPlayerDefensiveCasts(fight, start, durationMs, playerIds);
        var events = ExtractNormalizedEvents(
            fight, start, durationMs, playerIds, tankIds, primaryBossId, hpSamples, lumina, playerDefensiveCasts);
        var hasTelemetry = fight.CacheSchemaVersion >= FflogsCachedFightBundle.CurrentCacheSchemaVersion
            || playerDefensiveCasts.Count > 0;

        return new NormalizedFight
        {
            ReportCode = fight.ReportCode,
            FightId = fight.FightId,
            EncounterId = fight.EncounterId,
            EncounterName = fight.EncounterName,
            ZoneId = fight.ZoneId,
            DurationMs = durationMs,
            BucketString = fight.Bucket,
            PrimaryBoss = primaryBossActor,
            DowntimeWindows = downtime,
            DowntimeInferredFromPartyGap = inferred,
            HasPlayerResponseTelemetry = hasTelemetry,
            Events = events,
            HpSamples = hpSamples,
            TargetObservations = targetObservations,
        };
    }

    private static IReadOnlyDictionary<long, FightTargetObservation> ExtractFightTargetObservations(
        FflogsCachedFightBundle fight,
        long startTime,
        long durationMs,
        Dictionary<long, FflogsEncounterActor> enemyActors)
    {
        if (enemyActors.Count == 0)
            return new Dictionary<long, FightTargetObservation>();

        var byGameId = new Dictionary<long, MutableTargetObservation>();
        foreach (var actor in enemyActors.Values)
        {
            if (actor.GameId <= 0 || actor.GameId >= 1_000_000)
                continue;
            if (!byGameId.TryGetValue(actor.GameId, out var acc))
            {
                acc = new MutableTargetObservation(actor.GameId, actor.Name);
                byGameId[actor.GameId] = acc;
            }
            if (string.Equals(actor.SubType, "Boss", StringComparison.OrdinalIgnoreCase))
                acc.IsBossSubType = true;
            if (string.IsNullOrWhiteSpace(acc.Name) && !string.IsNullOrWhiteSpace(actor.Name))
                acc.Name = actor.Name;
        }

        if (byGameId.Count == 0)
            return new Dictionary<long, FightTargetObservation>();

        foreach (var ev in fight.Events.OrderBy(static e => e.Timestamp))
        {
            var rel = ev.Timestamp - startTime;
            if (rel < 0 || rel > durationMs)
                continue;

            if (ev.SourceId is { } sid && enemyActors.TryGetValue(sid, out var srcActor)
                && byGameId.TryGetValue(srcActor.GameId, out var srcAcc))
            {
                srcAcc.EventCount++;
                if (ev.Type is "cast" or "begincast" && ev.ResolvedAbilityId > 0
                    && !IsAutoAttackAction(ev.ResolvedAbilityId, ev.ResolvedAbilityName))
                {
                    srcAcc.CastCount++;
                    srcAcc.RecordActive(rel);
                }
                if (ev.ResolvedSourceHp is { } shp && ev.ResolvedSourceMaxHp is > 0 and var smax)
                {
                    srcAcc.HasHpSamples = true;
                    var pct = Math.Clamp(shp * 100.0 / smax, 0.0, 100.0);
                    if (pct < 99.5)
                        srcAcc.HasDamageTaken = true;
                    srcAcc.RecordActive(rel);
                }
            }

            if (ev.TargetId is { } tid && enemyActors.TryGetValue(tid, out var tgtActor)
                && byGameId.TryGetValue(tgtActor.GameId, out var tgtAcc))
            {
                var instKey = (tid, ev.TargetInstance ?? 1L);
                if (ev.ResolvedTargetHp is { } thp && ev.ResolvedTargetMaxHp is > 0 and var tmax)
                {
                    tgtAcc.HasHpSamples = true;
                    var pct = Math.Clamp(thp * 100.0 / tmax, 0.0, 100.0);
                    if (pct < 99.5)
                        tgtAcc.HasDamageTaken = true;
                    tgtAcc.RecordActive(rel);
                }

                if (string.Equals(ev.Type, "targetabilityupdate", StringComparison.OrdinalIgnoreCase) && ev.Targetable is { } tv)
                {
                    tgtAcc.HasTargetabilityAny = true;
                    var isOn = tv != 0;
                    if (isOn)
                        tgtAcc.HasTargetabilityTrue = true;
                    if (!tgtAcc.EdgesByInstance.TryGetValue(instKey, out var edges))
                    {
                        edges = [];
                        tgtAcc.EdgesByInstance[instKey] = edges;
                    }
                    edges.Add((rel, isOn));
                }
                else if (string.Equals(ev.Type, "death", StringComparison.OrdinalIgnoreCase))
                {
                    tgtAcc.HasDeath = true;
                    tgtAcc.DeathByInstance[instKey] = rel;
                    tgtAcc.RecordActive(rel);
                }
            }
        }

        var result = new Dictionary<long, FightTargetObservation>(byGameId.Count);
        foreach (var (gameId, acc) in byGameId)
        {
            var (intervals, maxConcurrent) = BuildFightTargetIntervals(acc, durationMs);
            result[gameId] = new FightTargetObservation(
                gameId,
                acc.Name,
                acc.IsBossSubType,
                acc.HasTargetabilityTrue,
                acc.HasTargetabilityAny,
                acc.HasHpSamples,
                acc.HasDamageTaken,
                acc.HasDeath,
                maxConcurrent,
                acc.EventCount,
                acc.CastCount,
                intervals);
        }

        return result;
    }

    private static (IReadOnlyList<TimelineInterval> Intervals, int MaxConcurrent) BuildFightTargetIntervals(
        MutableTargetObservation acc,
        long durationMs)
    {
        var perInstance = new List<TimelineInterval>();
        if (acc.EdgesByInstance.Count > 0)
        {
            foreach (var (instKey, edges) in acc.EdgesByInstance)
            {
                if (edges.Count == 0)
                    continue;

                var hasDeath = acc.DeathByInstance.TryGetValue(instKey, out var deathMs);
                long? openStart = null;
                if (!edges[0].Targetable)
                {
                    // 首次边沿为 false，说明此前已可选中；若开场即存在则从 0 起算。
                    openStart = acc.FirstActiveMs < long.MaxValue && acc.FirstActiveMs > 5_000 && edges[0].OffsetMs > 5_000
                        ? Math.Min(acc.FirstActiveMs, edges[0].OffsetMs)
                        : 0L;
                }

                foreach (var (offsetMs, targetable) in edges)
                {
                    if (targetable)
                    {
                        openStart ??= offsetMs;
                    }
                    else if (openStart is { } s)
                    {
                        var end = Math.Clamp(offsetMs, s, durationMs);
                        if (end > s)
                            perInstance.Add(new TimelineInterval(s, end));
                        openStart = null;
                    }
                }

                if (openStart is { } tailStart)
                {
                    long tailEnd;
                    if (hasDeath && deathMs > tailStart)
                        tailEnd = Math.Min(deathMs, durationMs);
                    else if (acc.LastActiveMs > tailStart && acc.LastActiveMs < durationMs - 10_000L)
                        tailEnd = Math.Min(acc.LastActiveMs + 2_000L, durationMs);
                    else
                        tailEnd = durationMs;

                    if (tailEnd > tailStart)
                        perInstance.Add(new TimelineInterval(tailStart, tailEnd));
                }
            }
        }
        else if (acc.FirstActiveMs < long.MaxValue && acc.LastActiveMs >= acc.FirstActiveMs)
        {
            var start = acc.IsBossSubType && acc.FirstActiveMs <= 5_000 ? 0L : acc.FirstActiveMs;
            var end = acc.LastActiveMs > start ? Math.Min(acc.LastActiveMs, durationMs) : Math.Min(start + 1_000L, durationMs);
            if (end > start)
                perInstance.Add(new TimelineInterval(start, end));
        }

        if (perInstance.Count == 0)
            return ([], Math.Max(1, Math.Max(acc.EdgesByInstance.Count, acc.DeathByInstance.Count)));

        var maxConcurrent = ComputePeakConcurrency(perInstance);
        if (acc.DeathByInstance.Count > maxConcurrent && acc.EdgesByInstance.Count == 0)
            maxConcurrent = acc.DeathByInstance.Count;
        var merged = MergeIntervals(perInstance);
        return (merged, Math.Max(1, maxConcurrent));
    }

    private static int ComputePeakConcurrency(List<TimelineInterval> intervals)
    {
        if (intervals.Count <= 1)
            return intervals.Count;
        var sweep = new List<(long TimeMs, int Delta)>(intervals.Count * 2);
        foreach (var interval in intervals)
        {
            sweep.Add((interval.StartMs, 1));
            sweep.Add((interval.EndMs, -1));
        }
        sweep.Sort(static (left, right) =>
            left.TimeMs != right.TimeMs ? left.TimeMs.CompareTo(right.TimeMs) : left.Delta.CompareTo(right.Delta));

        var current = 0;
        var peak = 0;
        foreach (var (_, delta) in sweep)
        {
            current += delta;
            if (current > peak)
                peak = current;
        }
        return peak;
    }

    private sealed class MutableTargetObservation(long gameId, string? name)
    {
        public long GameId { get; } = gameId;
        public string? Name { get; set; } = name;
        public bool IsBossSubType { get; set; }
        public bool HasTargetabilityTrue { get; set; }
        public bool HasTargetabilityAny { get; set; }
        public bool HasHpSamples { get; set; }
        public bool HasDamageTaken { get; set; }
        public bool HasDeath { get; set; }
        public int EventCount { get; set; }
        public int CastCount { get; set; }
        public long FirstActiveMs { get; set; } = long.MaxValue;
        public long LastActiveMs { get; set; } = long.MinValue;
        public Dictionary<(long ActorId, long Instance), List<(long OffsetMs, bool Targetable)>> EdgesByInstance { get; } = [];
        public Dictionary<(long ActorId, long Instance), long> DeathByInstance { get; } = [];

        public void RecordActive(long relMs)
        {
            if (relMs < FirstActiveMs)
                FirstActiveMs = relMs;
            if (relMs > LastActiveMs)
                LastActiveMs = relMs;
        }
    }

    private static List<(long OffsetMs, DefensiveActionInfo Info)> ExtractPlayerDefensiveCasts(
        FflogsCachedFightBundle fight,
        long startTime,
        long durationMs,
        HashSet<long> playerIds)
    {
        var casts = new List<(long OffsetMs, DefensiveActionInfo Info)>();
        var seen = new HashSet<(long Timestamp, long SourceId, uint ActionId)>();
        foreach (var ev in fight.Events)
        {
            if (!string.Equals(ev.Type, "cast", StringComparison.OrdinalIgnoreCase))
                continue;
            if (ev.SourceId is not { } sid || !playerIds.Contains(sid))
                continue;
            var actionId = ev.ResolvedAbilityId;
            if (!DefensiveActionCatalog.TryGet(actionId, out var info))
                continue;
            // FFLogs v2 缓存中存在同一 (timestamp, sourceID, abilityID) 的重复行，按源+时间戳去重（不同玩家同毫秒仍分别保留）。
            if (!seen.Add((ev.Timestamp, sid, actionId)))
                continue;
            var rel = Math.Clamp(ev.Timestamp - startTime, 0L, durationMs);
            casts.Add((rel, info));
        }

        return casts;
    }

    private static List<TimelineInterval> ExtractDowntimeWindows(
        FflogsCachedFightBundle fight,
        long startTime,
        long durationMs,
        HashSet<long> playerIds,
        long primaryBossId,
        long gapThresholdMs,
        out bool inferredFromPartyGap)
    {
        var targetabilityEvents = new List<(long OffsetMs, bool Targetable)>();
        foreach (var ev in fight.Events)
        {
            if (!string.Equals(ev.Type, "targetabilityupdate", StringComparison.OrdinalIgnoreCase))
                continue;
            if (primaryBossId != 0 && ev.SourceId is { } sid && sid != primaryBossId && ev.TargetId != primaryBossId)
                continue;
            if (ev.Targetable is null)
                continue;

            var rel = Math.Clamp(ev.Timestamp - startTime, 0L, durationMs);
            targetabilityEvents.Add((rel, ev.Targetable.Value != 0));
        }

        if (targetabilityEvents.Count > 0)
        {
            inferredFromPartyGap = false;
            var intervals = new List<TimelineInterval>();
            long? downStart = null;
            foreach (var (offset, targetable) in targetabilityEvents)
            {
                if (!targetable && downStart is null)
                    downStart = offset;
                else if (targetable && downStart is { } s)
                {
                    if (offset > s)
                        intervals.Add(new TimelineInterval(s, offset));
                    downStart = null;
                }
            }

            if (downStart is { } tailStart && durationMs > tailStart)
                intervals.Add(new TimelineInterval(tailStart, durationMs));

            return MergeIntervals(intervals);
        }

        // 无 targetabilityupdate：合并所有队伍玩家攻击/造成伤害的时间戳，过滤单人死亡造成的假停手。
        inferredFromPartyGap = true;
        var partyAttackTimes = new List<long>();
        foreach (var ev in fight.Events)
        {
            if (ev.SourceId is not { } sid || !playerIds.Contains(sid))
                continue;
            if (ev.Type is "cast" or "begincast" or "damage" or "calculateddamage")
            {
                var rel = Math.Clamp(ev.Timestamp - startTime, 0L, durationMs);
                partyAttackTimes.Add(rel);
            }
        }

        if (partyAttackTimes.Count < 2)
            return [];

        partyAttackTimes.Sort();
        var merged = new List<TimelineInterval>();
        for (var i = 1; i < partyAttackTimes.Count; i++)
        {
            var prev = partyAttackTimes[i - 1];
            var next = partyAttackTimes[i];
            if (next - prev >= gapThresholdMs)
                merged.Add(new TimelineInterval(prev, next));
        }

        return MergeIntervals(merged);
    }

    private static List<NormalizedEvent> ExtractNormalizedEvents(
        FflogsCachedFightBundle fight,
        long startTime,
        long durationMs,
        HashSet<long> playerIds,
        HashSet<long> tankIds,
        long primaryBossId,
        List<(long OffsetMs, double HpPercent)> hpSamples,
        LuminaLookupAdapter lumina,
        List<(long OffsetMs, DefensiveActionInfo Info)> playerDefensiveCasts)
    {
        var enemyCasts = new List<FflogsEncounterEvent>();
        var damageToPlayers = new List<FflogsEncounterEvent>();
        var debuffsToPlayers = new List<FflogsEncounterEvent>();

        foreach (var ev in fight.Events)
        {
            var srcIsPlayer = ev.SourceId is { } sid && playerIds.Contains(sid);
            var tgtIsPlayer = ev.TargetId is { } tid && playerIds.Contains(tid);

            if (!srcIsPlayer)
            {
                if (ev.Type is "begincast" or "cast" or "applybuff")
                    enemyCasts.Add(ev);
                if (ev.Type is "damage" or "calculateddamage" && (tgtIsPlayer || playerIds.Count == 0))
                    damageToPlayers.Add(ev);
                if (ev.Type is "applydebuff" && tgtIsPlayer)
                    debuffsToPlayers.Add(ev);
            }
        }

        var consumedDamage = new HashSet<int>();
        var working = new List<WorkingNormalizedEvent>();

        // 1. 以 begincast 为锚配对 cast 与后续 damage。
        var beginCasts = enemyCasts.Where(static e => string.Equals(e.Type, "begincast", StringComparison.OrdinalIgnoreCase)).ToList();
        var casts = enemyCasts.Where(static e => string.Equals(e.Type, "cast", StringComparison.OrdinalIgnoreCase)).ToList();
        var consumedCasts = new HashSet<int>();

        for (var bIdx = 0; bIdx < beginCasts.Count; bIdx++)
        {
            var bc = beginCasts[bIdx];
            var actionId = bc.ResolvedAbilityId;
            if (actionId == 0)
                continue;

            var bcRel = Math.Clamp(bc.Timestamp - startTime, 0L, durationMs);

            // 查找同名/同 ID 的下一个 begincast 上界，防止跨波次错配。
            var nextSameBeginTs = long.MaxValue;
            for (var n = bIdx + 1; n < beginCasts.Count; n++)
            {
                if (beginCasts[n].ResolvedAbilityId == actionId)
                {
                    nextSameBeginTs = beginCasts[n].Timestamp;
                    break;
                }
            }

            // 匹配结束读条 cast。
            FflogsEncounterEvent? matchedCast = null;
            for (var cIdx = 0; cIdx < casts.Count; cIdx++)
            {
                if (consumedCasts.Contains(cIdx))
                    continue;
                var c = casts[cIdx];
                if (c.ResolvedAbilityId != actionId)
                    continue;
                if (c.Timestamp >= bc.Timestamp && c.Timestamp <= Math.Min(bc.Timestamp + 15_000, nextSameBeginTs))
                {
                    matchedCast = c;
                    consumedCasts.Add(cIdx);
                    break;
                }
            }

            var castEndTs = matchedCast?.Timestamp ?? bc.Timestamp;
            var damageWindowEnd = Math.Min(castEndTs + 8_000, nextSameBeginTs);

            var hits = new List<FflogsEncounterEvent>();
            for (var dIdx = 0; dIdx < damageToPlayers.Count; dIdx++)
            {
                if (consumedDamage.Contains(dIdx))
                    continue;
                var d = damageToPlayers[dIdx];
                if (d.ResolvedAbilityId != actionId)
                    continue;
                if (d.Timestamp >= bc.Timestamp && d.Timestamp <= damageWindowEnd)
                {
                    hits.Add(d);
                    consumedDamage.Add(dIdx);
                }
            }

            var luminaInfo = lumina.TryGetAction(actionId, out var lInfo) ? lInfo : null;
            if (IsAutoAttack(actionId, luminaInfo?.Name, bc.ResolvedAbilityName))
                continue;
            var castMs = matchedCast is not null
                ? Math.Max(0L, matchedCast.Timestamp - bc.Timestamp)
                : luminaInfo?.CastMs ?? 0L;
            var impactTs = hits.Count > 0 ? hits[0].Timestamp : castEndTs;
            var impactOffsetMs = Math.Max(0L, impactTs - bc.Timestamp);

            var classified = ClassifyWorkingEvent(
                actionId,
                luminaInfo?.Name ?? bc.ResolvedAbilityName,
                bcRel,
                castMs,
                impactOffsetMs,
                hits,
                debuffsToPlayers,
                bc.Timestamp,
                damageWindowEnd,
                startTime,
                durationMs,
                tankIds,
                luminaInfo,
                GetBossHpBefore(hpSamples, bcRel),
                bc.ResolvedAbilityType,
                castStarted: true);

            working.Add(classified);
        }

        // 2. 处理无 begincast 的瞬发 cast（仅限技能 ID > 0 且未配对的）。
        for (var cIdx = 0; cIdx < casts.Count; cIdx++)
        {
            if (consumedCasts.Contains(cIdx))
                continue;
            var c = casts[cIdx];
            var actionId = c.ResolvedAbilityId;
            if (actionId == 0)
                continue;

            var cRel = Math.Clamp(c.Timestamp - startTime, 0L, durationMs);
            var nextSameCastTs = long.MaxValue;
            for (var n = cIdx + 1; n < casts.Count; n++)
            {
                if (!consumedCasts.Contains(n)
                    && casts[n].ResolvedAbilityId == actionId
                    && casts[n].Timestamp > c.Timestamp + 50)
                {
                    nextSameCastTs = casts[n].Timestamp;
                    break;
                }
            }
            var castDamageWindowEnd = Math.Min(c.Timestamp + 6_000, nextSameCastTs);

            var hits = new List<FflogsEncounterEvent>();
            for (var dIdx = 0; dIdx < damageToPlayers.Count; dIdx++)
            {
                if (consumedDamage.Contains(dIdx))
                    continue;
                var d = damageToPlayers[dIdx];
                if (d.ResolvedAbilityId != actionId)
                    continue;
                if (d.Timestamp >= c.Timestamp - 100 && d.Timestamp < castDamageWindowEnd)
                {
                    hits.Add(d);
                    consumedDamage.Add(dIdx);
                }
            }

            // 忽略普通平砍（同时检查 Lumina 译名与 FFLogs 原始名，且不限制 hits.Count，避免多段/聚合平砍漏网）。
            var luminaInfo = lumina.TryGetAction(actionId, out var lInfo2) ? lInfo2 : null;
            if (IsAutoAttack(actionId, luminaInfo?.Name, c.ResolvedAbilityName))
                continue;
            var name = luminaInfo?.Name ?? c.ResolvedAbilityName;
            working.Add(ClassifyWorkingEvent(
                actionId,
                name,
                cRel,
                luminaInfo?.CastMs ?? 0L,
                hits.Count > 0 ? Math.Max(0L, hits[0].Timestamp - c.Timestamp) : 0L,
                hits,
                debuffsToPlayers,
                c.Timestamp,
                c.Timestamp + 6_000,
                startTime,
                durationMs,
                tankIds,
                luminaInfo,
                GetBossHpBefore(hpSamples, cRel),
                c.ResolvedAbilityType,
                castStarted: false));
        }

        // 3. 处理纯伤害事件（无 begincast 也无 cast，例如流血跳伤或无读条多段爆发，间隔 <= 2500ms 聚合成单条）。
        for (var dIdx = 0; dIdx < damageToPlayers.Count; dIdx++)
        {
            if (consumedDamage.Contains(dIdx))
                continue;
            var first = damageToPlayers[dIdx];
            var actionId = first.ResolvedAbilityId;
            var luminaInfo = lumina.TryGetAction(actionId, out var lInfo3) ? lInfo3 : null;
            var name = luminaInfo?.Name ?? first.ResolvedAbilityName;

            var cluster = new List<FflogsEncounterEvent> { first };
            consumedDamage.Add(dIdx);

            for (var j = dIdx + 1; j < damageToPlayers.Count; j++)
            {
                if (consumedDamage.Contains(j))
                    continue;
                var next = damageToPlayers[j];
                if (next.ResolvedAbilityId != actionId)
                    continue;
                if (next.Timestamp - cluster[^1].Timestamp <= 2_500)
                {
                    cluster.Add(next);
                    consumedDamage.Add(j);
                }
            }

            if (IsAutoAttack(actionId, luminaInfo?.Name, first.ResolvedAbilityName))
                continue;

            var rel = Math.Clamp(first.Timestamp - startTime, 0L, durationMs);
            working.Add(ClassifyWorkingEvent(
                actionId,
                name,
                rel,
                luminaInfo?.CastMs ?? 0L,
                0L,
                cluster,
                debuffsToPlayers,
                first.Timestamp,
                cluster[^1].Timestamp + 1_000,
                startTime,
                durationMs,
                tankIds,
                luminaInfo,
                GetBossHpBefore(hpSamples, rel),
                first.ResolvedAbilityType,
                castStarted: false));
        }

        working.Sort(static (left, right) =>
        {
            var cmp = left.Event.OffsetMs.CompareTo(right.Event.OffsetMs);
            return cmp != 0 ? cmp : left.Event.ActionId.CompareTo(right.Event.ActionId);
        });

        var deduped = DeduplicateMirroredCasts(working);
        var collapsed = CollapseMultiHitBursts(deduped);
        return AttachPlayerResponses(collapsed, playerDefensiveCasts);
    }

    // 同一战斗里可能存在与 Boss 同名、由 Boss 本体驱动的镜像 NPC；它们会把同一次机制重复上报。
    // 时间轴事件不含施法者信息，同一技能在 ±50ms 内只保留一条，避免 occurrence 计数被重复项撑爆。
    private static List<WorkingNormalizedEvent> DeduplicateMirroredCasts(List<WorkingNormalizedEvent> events)
    {
        var result = new List<WorkingNormalizedEvent>(events.Count);
        foreach (var item in events)
        {
            var duplicate = false;
            for (var i = result.Count - 1; i >= 0; i--)
            {
                var previous = result[i];
                if (previous.Event.OffsetMs < item.Event.OffsetMs - 50)
                    break;

                if (previous.Event.ActionId == item.Event.ActionId)
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
                result.Add(item);
        }

        return result;
    }

    // 折叠无读条/多跳同技能连续伤害（如 Tumult 8 段、Incinerate 3 段，段间 <= 2500ms），
    // 保留首段 OffsetMs 并附加 "hits:<n>" 标签，>=3 目标归类 MultiHit，1..2 坦克目标归类 TankBuster。
    private static List<WorkingNormalizedEvent> CollapseMultiHitBursts(List<WorkingNormalizedEvent> events)
    {
        var result = new List<WorkingNormalizedEvent>(events.Count);
        foreach (var item in events)
        {
            if (!item.Event.CastStarted && item.TargetIds.Count > 0)
            {
                WorkingNormalizedEvent? match = null;
                for (var i = result.Count - 1; i >= 0; i--)
                {
                    var candidate = result[i];
                    if (item.Event.OffsetMs - candidate.LastHitOffsetMs > 2_500)
                    {
                        if (candidate.Event.OffsetMs < item.Event.OffsetMs - 10_000)
                            break;
                        continue;
                    }

                    if (!candidate.Event.CastStarted
                        && candidate.Event.ActionId == item.Event.ActionId
                        && candidate.TargetIds.Count > 0)
                    {
                        match = candidate;
                        break;
                    }
                }

                if (match is not null)
                {
                    match.WaveCount += item.WaveCount;
                    match.LastHitOffsetMs = Math.Max(match.LastHitOffsetMs, item.LastHitOffsetMs);
                    foreach (var tid in item.TargetIds)
                        match.TargetIds.Add(tid);
                    foreach (var ttid in item.TankTargetIds)
                        match.TankTargetIds.Add(ttid);

                    var mergedSpan = Math.Max(0L, match.LastHitOffsetMs - match.Event.OffsetMs);
                    var mergedRatio = Math.Max(match.Event.MaxUnmitigatedRatio, item.Event.MaxUnmitigatedRatio);
                    var mergedTankHit = match.Event.HasTankDebuffOrHit || item.Event.HasTankDebuffOrHit;
                    var mergedSeverity = item.Event.Severity > match.Event.Severity ? item.Event.Severity : match.Event.Severity;
                    var mergedKind = match.Event.Kind;
                    if (!match.Event.IsBleedMetadata && mergedKind != TimelineEncounterEventKind.Knockback)
                    {
                        if (match.TargetIds.Count >= 3
                            || (match.TargetIds.Count >= 2 && match.TankTargetIds.Count < match.TargetIds.Count))
                            mergedKind = TimelineEncounterEventKind.MultiHit;
                        else if (match.TargetIds.Count is >= 1 and <= 2
                            && (match.TankTargetIds.Count > 0 || mergedTankHit || mergedRatio > 0.40))
                            mergedKind = TimelineEncounterEventKind.TankBuster;
                    }

                    match.Event = match.Event with
                    {
                        Kind = mergedKind,
                        Severity = mergedSeverity,
                        WaveCount = match.WaveCount,
                        SpanMs = mergedSpan,
                        DistinctTargetCount = match.TargetIds.Count,
                        HasTankDebuffOrHit = mergedTankHit,
                        MaxUnmitigatedRatio = mergedRatio,
                    };
                    continue;
                }
            }

            result.Add(item);
        }

        foreach (var item in result)
        {
            if (item.WaveCount >= 2)
            {
                var tags = item.Event.Tags is { Count: > 0 } existing
                    ? new List<string>(existing)
                    : new List<string>(1);
                var hitTag = $"hits:{item.WaveCount}";
                if (!tags.Contains(hitTag, StringComparer.Ordinal))
                    tags.Add(hitTag);
                item.Event = item.Event with { Tags = tags };
            }
        }

        return result;
    }

    private static List<NormalizedEvent> AttachPlayerResponses(
        List<WorkingNormalizedEvent> working,
        List<(long OffsetMs, DefensiveActionInfo Info)> playerDefensiveCasts)
    {
        if (playerDefensiveCasts.Count == 0)
            return working.Select(static w => w.Event).ToList();

        // 每个防击退施法（7548/7559）最多只能归因到窗口内的 1 个 Boss 事件，防止 6s buff 尾段污染后续技能。
        var antiKbAssigned = new bool[working.Count];
        var impacts = new long[working.Count];
        var spanEnds = new long[working.Count];
        for (var i = 0; i < working.Count; i++)
        {
            var ev = working[i].Event;
            var imp = ev.OffsetMs + (ev.ImpactOffsetMs > 0 ? ev.ImpactOffsetMs : ev.CastMs);
            impacts[i] = imp;
            spanEnds[i] = Math.Max(imp, ev.OffsetMs + ev.SpanMs);
        }

        foreach (var (castOffsetMs, info) in playerDefensiveCasts)
        {
            if (info.Category != DefensiveActionCategory.AntiKnockback)
                continue;

            var bestIdx = -1;
            var bestImpact = long.MaxValue;
            var bestCastCovers = false;

            // Tier 1：[-300ms, +6200ms] 内已识别为 Knockback 的事件（优先正在读条覆盖施法的事件，其次最早命中）。
            for (var i = 0; i < working.Count; i++)
            {
                var ev = working[i].Event;
                if (IsAutoAttackAction(ev.ActionId, ev.Name) || ev.Kind != TimelineEncounterEventKind.Knockback)
                    continue;
                if (spanEnds[i] < castOffsetMs - DefensiveActionCatalog.AntiKnockbackWindowBeforeMs
                    || impacts[i] > castOffsetMs + DefensiveActionCatalog.AntiKnockbackWindowAfterMs)
                {
                    continue;
                }

                var castCovers = ev.CastMs > 0
                    && castOffsetMs >= ev.OffsetMs
                    && castOffsetMs <= ev.OffsetMs + ev.CastMs;
                if (bestIdx < 0
                    || (castCovers && !bestCastCovers)
                    || (castCovers == bestCastCovers && impacts[i] < bestImpact))
                {
                    bestCastCovers = castCovers;
                    bestImpact = impacts[i];
                    bestIdx = i;
                }
            }

            // Tier 2：[-300ms, +6200ms] 内正在读条覆盖该防击退施法的事件（CastMs > 0），避免瞬发无关伤害（如 9950/25577）抢占归因。
            if (bestIdx < 0)
            {
                for (var i = 0; i < working.Count; i++)
                {
                    var ev = working[i].Event;
                    if (IsAutoAttackAction(ev.ActionId, ev.Name) || ev.CastMs <= 0)
                        continue;
                    var castCovers = castOffsetMs >= ev.OffsetMs
                        && castOffsetMs <= ev.OffsetMs + ev.CastMs;
                    if (!castCovers)
                        continue;

                    if (impacts[i] >= castOffsetMs - DefensiveActionCatalog.AntiKnockbackWindowBeforeMs
                        && impacts[i] <= castOffsetMs + DefensiveActionCatalog.AntiKnockbackWindowAfterMs
                        && impacts[i] < bestImpact)
                    {
                        bestImpact = impacts[i];
                        bestIdx = i;
                    }
                }
            }

            // Tier 3：兜底匹配瞬发击退（CastMs == 0 且命中玩家），按 impacts[i]（而非多段 spanEnds[i]）判窗以防前驱多跳伤害串扰。
            if (bestIdx < 0)
            {
                for (var i = 0; i < working.Count; i++)
                {
                    var ev = working[i].Event;
                    if (IsAutoAttackAction(ev.ActionId, ev.Name) || ev.CastMs > 0 || ev.DistinctTargetCount <= 0)
                        continue;

                    if (impacts[i] >= castOffsetMs - DefensiveActionCatalog.AntiKnockbackWindowBeforeMs
                        && impacts[i] <= castOffsetMs + 4_500L
                        && impacts[i] < bestImpact)
                    {
                        bestImpact = impacts[i];
                        bestIdx = i;
                    }
                }
            }

            if (bestIdx >= 0)
                antiKbAssigned[bestIdx] = true;
        }

        var result = new List<NormalizedEvent>(working.Count);
        for (var i = 0; i < working.Count; i++)
        {
            var ev = working[i].Event;
            var impactMs = impacts[i];
            var spanEndMs = spanEnds[i];
            var hasPartyMit = false;
            var hasTankMit = false;
            var hasPrimarySwap = false;
            var hasStance = false;

            foreach (var (castOffsetMs, info) in playerDefensiveCasts)
            {
                switch (info.Category)
                {
                    case DefensiveActionCategory.TankSwap:
                        if (PlayerResponseEventFilter.MatchesTankSwapWindow(castOffsetMs, impactMs, spanEndMs))
                            hasPrimarySwap = true;
                        break;

                    case DefensiveActionCategory.TankStance:
                        if (castOffsetMs > DefensiveActionCatalog.TankStanceMinOffsetMs
                            && PlayerResponseEventFilter.MatchesTankSwapWindow(castOffsetMs, impactMs, spanEndMs))
                        {
                            hasStance = true;
                        }
                        break;

                    case DefensiveActionCategory.PartyMitigation:
                        if (PlayerResponseEventFilter.MatchesMitigationWindow(castOffsetMs, info.DurationMs, impactMs, spanEndMs))
                            hasPartyMit = true;
                        break;

                    case DefensiveActionCategory.TankPersonalMitigation:
                        if (PlayerResponseEventFilter.MatchesMitigationWindow(castOffsetMs, info.DurationMs, impactMs, spanEndMs))
                            hasTankMit = true;
                        break;
                }
            }

            result.Add(ev with
            {
                HasPartyMitigation = hasPartyMit,
                HasTankMitigation = hasTankMit,
                HasAntiKnockback = antiKbAssigned[i],
                HasPrimaryTankSwap = hasPrimarySwap,
                HasTankStanceCorroboration = hasStance,
            });
        }

        return result;
    }

    private sealed class WorkingNormalizedEvent
    {
        public NormalizedEvent Event { get; set; } = null!;
        public HashSet<long> TargetIds { get; } = [];
        public HashSet<long> TankTargetIds { get; } = [];
        public int WaveCount { get; set; } = 1;
        public long LastHitOffsetMs { get; set; }
    }

    private static WorkingNormalizedEvent ClassifyWorkingEvent(
        uint actionId,
        string? name,
        long offsetMs,
        long castMs,
        long impactOffsetMs,
        List<FflogsEncounterEvent> hits,
        List<FflogsEncounterEvent> debuffs,
        long windowStartTs,
        long windowEndTs,
        long fightStartTime,
        long fightDurationMs,
        HashSet<long> tankIds,
        LuminaActionInfo? luminaInfo,
        double? bossHpBefore,
        string? rawAbilityType,
        bool castStarted)
    {
        var distinctTargets = new HashSet<long>();
        var distinctTankTargets = new HashSet<long>();
        var packetIds = new HashSet<long>();
        var hitTimestamps = new List<long>();
        var maxRatio = 0.0;
        var anyKnockback = luminaInfo?.IsKnockback == true;
        var anyBleedTick = luminaInfo?.IsBleed == true;
        string? abilityTypeHint = rawAbilityType;

        var hasActualDamage = false;
        foreach (var h in hits)
        {
            if (string.Equals(h.Type, "damage", StringComparison.OrdinalIgnoreCase))
            {
                hasActualDamage = true;
                break;
            }
        }

        foreach (var h in hits)
        {
            if (h.TargetId is { } tid)
            {
                distinctTargets.Add(tid);
                if (tankIds.Contains(tid))
                    distinctTankTargets.Add(tid);
            }

            if (!hasActualDamage || string.Equals(h.Type, "damage", StringComparison.OrdinalIgnoreCase))
            {
                if (h.PacketId is { } pid && pid > 0)
                    packetIds.Add(pid);

                hitTimestamps.Add(h.Timestamp);
            }

            if (h.Knockback == true)
                anyKnockback = true;
            if (h.Tick == true)
                anyBleedTick = true;

            abilityTypeHint ??= h.ResolvedAbilityType;

            var rawDmg = (double)(h.UnmitigatedAmount ?? h.Amount ?? 0L);
            if (h.ResolvedTargetMaxHp is > 0 and var maxHp && rawDmg > 0)
            {
                var ratio = rawDmg / maxHp;
                if (ratio > maxRatio)
                    maxRatio = ratio;
            }
        }

        // 检查关联 debuff 是否为流血或坦克易伤/死刑 debuff。
        var hasBleedDebuff = false;
        var hasTankDebuff = false;
        foreach (var debuff in debuffs)
        {
            if (debuff.Timestamp < windowStartTs || debuff.Timestamp > windowEndTs)
                continue;
            if (debuff.TargetId is { } dtid && tankIds.Contains(dtid)
                && debuff.ResolvedAbilityId == actionId)
            {
                hasTankDebuff = true;
            }
            if (debuff.ResolvedAbilityId == actionId
                || (debuff.ResolvedAbilityName is { } dn && dn.Contains("bleed", StringComparison.OrdinalIgnoreCase)))
            {
                hasBleedDebuff = true;
            }
        }

        if (!anyKnockback && name is not null &&
            (name.Contains("knockback", StringComparison.OrdinalIgnoreCase)
             || name.Contains("push", StringComparison.OrdinalIgnoreCase)
             || name.Contains("slide", StringComparison.OrdinalIgnoreCase)))
        {
            anyKnockback = true;
        }

        if (!anyBleedTick && name is not null && name.Contains("bleed", StringComparison.OrdinalIgnoreCase))
            anyBleedTick = true;

        // 统计离散伤害波次数（不同 packetId 或时间差 >= 250ms 的波次）。
        hitTimestamps.Sort();
        var waves = hitTimestamps.Count == 0 ? 0 : 1;
        for (var i = 1; i < hitTimestamps.Count; i++)
        {
            if (hitTimestamps[i] - hitTimestamps[i - 1] >= 250)
                waves++;
        }
        var effectiveWaves = Math.Max(waves, packetIds.Count);
        var spanMs = hitTimestamps.Count > 1 ? Math.Max(0L, hitTimestamps[^1] - hitTimestamps[0]) : 0L;
        var lastHitRel = hitTimestamps.Count > 0
            ? Math.Clamp(hitTimestamps[^1] - fightStartTime, 0L, fightDurationMs)
            : offsetMs + impactOffsetMs;

        TimelineEncounterEventKind kind;
        if (anyKnockback)
            kind = TimelineEncounterEventKind.Knockback;
        else if (anyBleedTick || (hasBleedDebuff && anyBleedTick))
            kind = TimelineEncounterEventKind.Bleed;
        else if (effectiveWaves >= 3
            && (distinctTargets.Count >= 3 || (distinctTargets.Count >= 2 && distinctTankTargets.Count < distinctTargets.Count)))
            kind = TimelineEncounterEventKind.MultiHit;
        else if (distinctTargets.Count >= 4)
            kind = TimelineEncounterEventKind.Raidwide;
        else if (distinctTargets.Count is 1 or 2 && (distinctTankTargets.Count == distinctTargets.Count || maxRatio > 0.40))
            kind = TimelineEncounterEventKind.TankBuster;
        else if (distinctTargets.Count >= 1 && maxRatio >= 0.15)
            kind = TimelineEncounterEventKind.Raidwide;
        else
            kind = TimelineEncounterEventKind.Mechanic;

        var damageType = luminaInfo is { DamageType: not TimelineDamageType.Unknown }
            ? luminaInfo.DamageType
            : ParseAbilityDamageType(abilityTypeHint);

        TimelineEventSeverity severity;
        if (maxRatio >= 0.95)
            severity = TimelineEventSeverity.Lethal;
        else if (maxRatio >= 0.55)
            severity = TimelineEventSeverity.High;
        else if (maxRatio >= 0.25)
            severity = TimelineEventSeverity.Medium;
        else if (kind == TimelineEncounterEventKind.Knockback)
            severity = TimelineEventSeverity.Medium;
        else
            severity = TimelineEventSeverity.Low;

        var working = new WorkingNormalizedEvent
        {
            WaveCount = Math.Max(1, effectiveWaves),
            LastHitOffsetMs = lastHitRel,
            Event = new NormalizedEvent(
                actionId,
                name,
                offsetMs,
                castMs,
                impactOffsetMs,
                kind,
                damageType,
                severity,
                bossHpBefore,
                CastStarted: castStarted,
                WaveCount: Math.Max(1, effectiveWaves),
                SpanMs: spanMs,
                DistinctTargetCount: distinctTargets.Count,
                HasTankDebuffOrHit: distinctTankTargets.Count > 0 || hasTankDebuff,
                MaxUnmitigatedRatio: maxRatio,
                IsBleedMetadata: anyBleedTick || hasBleedDebuff),
        };
        foreach (var tid in distinctTargets)
            working.TargetIds.Add(tid);
        foreach (var ttid in distinctTankTargets)
            working.TankTargetIds.Add(ttid);
        return working;
    }
}
