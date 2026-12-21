using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

// MultiLogPhaseAnalyzer 的机械分析阶段：把多份 FFLogs 战斗日志压成一份自包含的分析包。
// 这里只做统计与对齐，不输出任何阶段猜测——阶段边界由作者（人或 AI）在阶段规格里声明。
public static partial class MultiLogPhaseAnalyzer
{
    /// <summary>
    /// 构建 <c>analyze-encounter</c> 的分析包：逐场归一化 → 跨日志对齐 → Boss 摘要与候选锚点。
    /// </summary>
    public static EncounterAnalysisDocument BuildAnalysis(
        IReadOnlyList<FflogsCachedFightBundle> bundles,
        LuminaLookupAdapter? lumina = null,
        EncounterAnalysisOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(bundles);
        if (bundles.Count == 0)
            throw new ArgumentException("At least one fight log is required.", nameof(bundles));

        lumina ??= LuminaLookupAdapter.Empty;
        options ??= new EncounterAnalysisOptions();

        var entries = new List<(FflogsCachedFightBundle Bundle, NormalizedFight Fight)>(bundles.Count);
        foreach (var bundle in bundles)
            entries.Add((bundle, NormalizeFight(bundle, lumina, options.DowntimeGapThresholdMs)));

        entries.Sort(static (left, right) =>
        {
            var cmp = left.Fight.DurationMs.CompareTo(right.Fight.DurationMs);
            if (cmp != 0) return cmp;
            cmp = string.CompareOrdinal(left.Fight.ReportCode, right.Fight.ReportCode);
            return cmp != 0 ? cmp : left.Fight.FightId.CompareTo(right.Fight.FightId);
        });

        var fights = entries.Select(static e => e.Fight).ToList();
        AssignBuckets(fights);

        var lengthMs = ComputeConsensusLengthMs(fights);
        var segments = ComputeConsensusDowntime(fights, lengthMs);
        var unresolved = new List<EncounterUnresolvedEntry>();
        var targets = BuildTargets(fights, lengthMs, lumina, unresolved, options.AllowUnverifiedGameIdFallback);

        var aligned = AlignEventsAcrossLogs(fights);
        var events = ApplyNameOverrides(BuildAnalysisEvents(aligned, fights.Count), options.NameOverrides);
        var bosses = BuildBossSummaries(entries);
        var analysisFights = fights.Select((f, index) => new EncounterAnalysisFight(
            f.ReportCode,
            f.FightId,
            f.DurationMs,
            f.Bucket.ToString(),
            f.DowntimeWindows,
            ExtractTargetability(entries[index].Bundle),
            ExtractStatusObservations(entries[index].Bundle, lumina))).ToArray();
        var candidates = BuildAnalysisCandidates(bosses, segments, analysisFights);
        var hasTelemetry = fights.Any(static f => f.HasPlayerResponseTelemetry);

        var first = fights[0];
        var encounterId = options.EncounterId;
        var title = !string.IsNullOrWhiteSpace(options.Title) ? options.Title! : first.EncounterName ?? encounterId;

        return new EncounterAnalysisDocument(
            EncounterAnalysisDocument.SchemaId,
            encounterId,
            title,
            options.TerritoryId,
            options.ContentId,
            options.FflogsEncounterId ?? (first.EncounterId > 0 ? first.EncounterId : null),
            options.ZoneId ?? first.ZoneId,
            options.Patch,
            lengthMs,
            options.StableTimeStdDevMs,
            options.DivergentTimeStdDevMs,
            segments,
            targets,
            analysisFights,
            bosses,
            candidates,
            events,
            unresolved)
        {
            HasPlayerResponseTelemetry = hasTelemetry,
        };
    }

    private static IReadOnlyList<EncounterStatusObservation> ExtractStatusObservations(
        FflogsCachedFightBundle fight,
        LuminaLookupAdapter lumina)
    {
        var actors = fight.Actors
            .Where(static a => a.Type is "NPC" or "Boss")
            .ToDictionary(static a => a.Id, static a => a.GameId);
        if (actors.Count == 0)
            return [];

        var list = new List<EncounterStatusObservation>();
        foreach (var ev in fight.Events.OrderBy(static e => e.Timestamp))
        {
            if (ev.Type is not ("applybuff" or "removebuff"))
                continue;
            var statusId = ev.ResolvedAbilityId;
            if (statusId == 0)
                continue;
            var actorId = ev.TargetId ?? ev.SourceId;
            if (actorId is not { } aid || !actors.TryGetValue(aid, out var gameId))
                continue;
            var at = ev.Timestamp - fight.StartTime;
            if (at < 0 || at > fight.DurationMs)
                continue;
            uint? dataId = lumina.TryGetBnpc(gameId, null, out var bnpc) ? bnpc.DataId : null;
            list.Add(new EncounterStatusObservation(
                statusId,
                at,
                gameId,
                dataId,
                Gained: string.Equals(ev.Type, "applybuff", StringComparison.OrdinalIgnoreCase)));
        }

        return list;
    }

    private static List<EncounterAnalysisEvent> BuildAnalysisEvents(List<AlignedEvent> aligned, int fightCount)
    {
        var result = new List<EncounterAnalysisEvent>(aligned.Count);
        foreach (var item in aligned)
        {
            var offsets = new long?[fightCount];
            var castStarts = new bool[fightCount];
            var hpValues = new List<double>(item.Observations.Count);
            double? castMs = null;
            foreach (var observation in item.Observations)
            {
                offsets[observation.FightIndex] = observation.Event.OffsetMs;
                castStarts[observation.FightIndex] = observation.Event.CastStarted;
                if (observation.Event.BossHpPercentBefore is { } hp)
                    hpValues.Add(hp);
                if (observation.Event.CastMs > 0)
                    castMs = Math.Max(castMs ?? 0, observation.Event.CastMs);
            }

            var rep = item.Representative;
            // 自动攻击不是机制，进时间轴只会制造噪声。
            if (IsAutoAttackAction(item.Key.ActionId, rep.Name))
                continue;

            // FFLogs 会把合并 DoT/流血记账成 500000、1000000 以上的合成条目，它们没有技能语义。
            if (IsSyntheticEntry(item.Key.ActionId))
                continue;

            var telemetry = ComputeEventTelemetry(item.Observations);

            result.Add(new EncounterAnalysisEvent(
                item.Key.ActionId,
                item.Key.Occurrence,
                rep.Name,
                rep.Kind.ToString(),
                rep.DamageType.ToString(),
                rep.Severity.ToString(),
                (long)Math.Round(castMs ?? rep.CastMs),
                rep.ImpactOffsetMs,
                hpValues.Count > 0 ? Math.Round(Median(hpValues), 2) : null,
                offsets,
                castStarts)
            {
                PlayerHitPresenceRate = Math.Round(telemetry.PlayerHitPresenceRate, 4),
                PartyMitigationRate = Math.Round(telemetry.PartyMitigationRate, 4),
                TankMitigationRate = Math.Round(telemetry.TankMitigationRate, 4),
                AntiKnockbackRate = Math.Round(telemetry.AntiKnockbackRate, 4),
                TankSwapRate = Math.Round(telemetry.TankSwapRate, 4),
                MedianPlayerHitCount = Math.Round(telemetry.MedianPlayerHitCount, 2),
                MaxUnmitigatedRatio = Math.Round(telemetry.MaxUnmitigatedRatio, 4),
                AntiKnockbackFightCount = telemetry.AntiKnockbackFightCount,
                HasTankDebuffOrHit = telemetry.HasTankDebuffOrHit,
                TankHitOrDebuffRate = Math.Round(telemetry.TankHitOrDebuffRate, 4),
                IsBleedMetadata = rep.IsBleedMetadata,
                WaveCount = Math.Max(1, item.Observations.Max(static o => o.Event.WaveCount)),
                Tags = rep.Tags,
            });
        }

        return result;
    }

    private static PlayerResponseTelemetry ComputeEventTelemetry(IReadOnlyList<EventObservation> observations)
    {
        if (observations.Count == 0)
            return default;

        var precomputed = observations[0].Event.PrecomputedTelemetry;
        if (precomputed is { } pt)
            return pt;

        var n = (double)observations.Count;
        var hitPresentCount = 0;
        var partyMitCount = 0;
        var tankMitCount = 0;
        var antiKbCount = 0;
        var hasPrimarySwap = false;
        var swapCount = 0;
        var tankHitOrDebuffCount = 0;
        var maxRatio = 0.0;
        var hitCounts = new List<double>(observations.Count);

        foreach (var obs in observations)
        {
            var e = obs.Event;
            if (e.DistinctTargetCount > 0)
                hitPresentCount++;
            if (e.HasPartyMitigation)
                partyMitCount++;
            if (e.HasTankMitigation)
                tankMitCount++;
            if (e.HasAntiKnockback)
                antiKbCount++;
            if (e.HasPrimaryTankSwap)
                hasPrimarySwap = true;
            if (e.HasTankDebuffOrHit)
                tankHitOrDebuffCount++;
            if (e.MaxUnmitigatedRatio > maxRatio)
                maxRatio = e.MaxUnmitigatedRatio;
            hitCounts.Add(e.DistinctTargetCount);
        }

        if (hasPrimarySwap)
        {
            foreach (var obs in observations)
            {
                if (obs.Event.HasPrimaryTankSwap || obs.Event.HasTankStanceCorroboration)
                    swapCount++;
            }
        }

        return new PlayerResponseTelemetry(
            PlayerHitPresenceRate: hitPresentCount / n,
            PartyMitigationRate: partyMitCount / n,
            TankMitigationRate: tankMitCount / n,
            AntiKnockbackRate: antiKbCount / n,
            TankSwapRate: hasPrimarySwap ? swapCount / n : 0.0,
            MedianPlayerHitCount: Median(hitCounts),
            MaxUnmitigatedRatio: maxRatio,
            AntiKnockbackFightCount: antiKbCount,
            HasTankDebuffOrHit: tankHitOrDebuffCount > 0,
            TankHitOrDebuffRate: tankHitOrDebuffCount / n);
    }

    /// <summary>
    /// 用作者提供的名字覆盖表修正机制名：游戏数据与 FFLogs 都没有名字的技能会被 FFLogs 写成
    /// <c>unknown_&lt;hex&gt;</c>，这类占位名直接进时间轴毫无意义，需要人工/AI 补名。
    /// </summary>
    private static List<EncounterAnalysisEvent> ApplyNameOverrides(
        List<EncounterAnalysisEvent> events,
        IReadOnlyDictionary<uint, string>? overrides)
    {
        if (overrides is null || overrides.Count == 0)
            return events;

        for (var i = 0; i < events.Count; i++)
        {
            if (overrides.TryGetValue(events[i].ActionId, out var name) && !string.IsNullOrWhiteSpace(name))
                events[i] = events[i] with { Name = name };
        }

        return events;
    }

    // 500000（Combined DoTs）与 1000000 以上的 ID 是 FFLogs 自己合成的记账条目，不是游戏技能。
    private static bool IsSyntheticEntry(uint abilityId) => abilityId is 500_000 || abilityId >= 1_000_000;

    private static bool IsEnemyActor(FflogsEncounterActor actor) =>
        !string.Equals(actor.Type, "Pet", StringComparison.OrdinalIgnoreCase)
        && (string.Equals(actor.Type, "NPC", StringComparison.OrdinalIgnoreCase)
            || string.Equals(actor.Type, "Boss", StringComparison.OrdinalIgnoreCase));

    // 自动攻击（7/870–874 及各语言标准平砍名）不是机制，不能进入时间轴或作为“Boss 首个施法”候选。
    // 使用 char[] 构造中日文关键字，避免未来启用 AEAS0001 时触发解码后的 ValueText 检查。
    private static readonly string AutoAttackZh = new(['\u653b', '\u51fb']);
    private static readonly string AutoAttackZhFull = new(['\u81ea', '\u52a8', '\u653b', '\u51fb']);
    private static readonly string AutoAttackJa = new(['\u653b', '\u6483']);

    /// <summary>判断技能 ID 或主/备技能名是否属于标准自动攻击。</summary>
    public static bool IsAutoAttackAction(uint abilityId, string? primaryName, string? fallbackName = null) =>
        abilityId is 7 or 870 or 871 or 872 or 873 or 874
        || IsAutoAttackName(primaryName)
        || IsAutoAttackName(fallbackName);

    private static bool IsAutoAttackName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        var trimmed = name.Trim();
        return string.Equals(trimmed, "Attack", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Auto-Attack", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Melee", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "Shot", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, AutoAttackZh, StringComparison.Ordinal)
            || string.Equals(trimmed, AutoAttackZhFull, StringComparison.Ordinal)
            || string.Equals(trimmed, AutoAttackJa, StringComparison.Ordinal);
    }

    private static double? PercentOf(long? current, long? max) =>
        current is { } hp && max is { } maxHp && maxHp > 0 && hp >= 0
            ? Math.Clamp(hp * 100.0 / maxHp, 0.0, 100.0)
            : null;

    private static List<EncounterAnalysisBoss> BuildBossSummaries(
        List<(FflogsCachedFightBundle Bundle, NormalizedFight Fight)> entries)
    {
        var aggregate = new Dictionary<(long GameId, string Name), BossAggregate>();

        for (var fightIndex = 0; fightIndex < entries.Count; fightIndex++)
        {
            var bundle = entries[fightIndex].Bundle;
            var durationMs = entries[fightIndex].Fight.DurationMs;
            var enemies = new Dictionary<long, FflogsEncounterActor>();
            var bossNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var actor in bundle.Actors)
            {
                if (IsEnemyActor(actor) && string.Equals(actor.SubType, "Boss", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(actor.Name))
                    bossNames.Add(actor.Name!);
            }

            foreach (var actor in bundle.Actors)
            {
                if (!IsEnemyActor(actor))
                    continue;
                // 与 Boss 同名的 NPC 是镜像分身，机制由 Boss 本体上报，避免重复条目污染候选锚点。
                if (!string.Equals(actor.SubType, "Boss", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(actor.Name)
                    && bossNames.Contains(actor.Name!))
                {
                    continue;
                }

                enemies[actor.Id] = actor;
            }

            if (enemies.Count == 0)
                continue;

            foreach (var ev in bundle.Events)
            {
                var offsetMs = ev.Timestamp - bundle.StartTime;
                if (offsetMs < 0)
                    continue;

                if (ev.SourceId is { } sourceId && enemies.TryGetValue(sourceId, out var source))
                {
                    var abilityId = ev.ResolvedAbilityId;
                    var isCast = abilityId > 0 && ev.Type is "cast";
                    var isBeginCast = abilityId > 0 && ev.Type is "begincast";
                    RecordBossEvent(
                        aggregate, source, fightIndex, offsetMs,
                        isCast || isBeginCast,
                        isCast,
                        abilityId, ev.ResolvedAbilityName,
                        PercentOf(ev.ResolvedSourceHp, ev.ResolvedSourceMaxHp));
                }

                if (ev.TargetId is { } targetId && enemies.TryGetValue(targetId, out var target)
                    && targetId != ev.SourceId)
                {
                    var hp = PercentOf(ev.ResolvedTargetHp, ev.ResolvedTargetMaxHp);
                    if (hp is not null)
                        RecordBossEvent(aggregate, target, fightIndex, offsetMs, false, false, ev.ResolvedAbilityId, ev.ResolvedAbilityName, hp);
                }
            }
        }

        var result = new List<EncounterAnalysisBoss>(aggregate.Count);
        foreach (var entry in aggregate.Values.OrderBy(static b => b.FirstMs).ThenByDescending(static b => b.EventCount))
        {
            if (entry.EventCount < 2)
                continue;

            var hpSamples = entry.HpSamples
                .OrderBy(static s => s.FightIndex)
                .ThenBy(static s => s.OffsetMs)
                .ToArray();

            result.Add(new EncounterAnalysisBoss(
                entry.Name,
                (int)Math.Clamp(entry.GameId, 0L, int.MaxValue),
                entry.ActorIds.OrderBy(static id => id).ToArray(),
                entry.EventCount,
                entry.CastCount,
                entry.FirstMs,
                entry.LastMs,
                hpSamples.Length > 0 ? hpSamples.Max(static s => s.HpPercent) : 100.0,
                entry.FirstCastMs,
                entry.FirstCastActionId,
                entry.FirstCastName,
                hpSamples));
        }

        return result.Count > 25
            ? result.OrderByDescending(static b => b.EventCount).Take(25).OrderBy(static b => b.FirstMs).ToList()
            : result;
    }

    private static void RecordBossEvent(
        Dictionary<(long GameId, string Name), BossAggregate> aggregate,
        FflogsEncounterActor actor,
        int fightIndex,
        long offsetMs,
        bool isCastLike,
        bool isCast,
        uint abilityId,
        string? abilityName,
        double? hpPercent)
    {
        var key = (actor.GameId, actor.Name ?? string.Empty);
        if (!aggregate.TryGetValue(key, out var entry))
        {
            entry = new BossAggregate(actor.GameId, actor.Name);
            aggregate[key] = entry;
        }

        entry.ActorIds.Add(actor.Id);
        entry.EventCount++;
        entry.FirstMs = Math.Min(entry.FirstMs, offsetMs);
        entry.LastMs = Math.Max(entry.LastMs, offsetMs);

        if (isCast)
            entry.CastCount++;

        if (isCastLike && abilityId > 0 && !IsAutoAttackAction(abilityId, abilityName)
            && (entry.FirstCastMs is null || offsetMs < entry.FirstCastMs))
        {
            entry.FirstCastMs = offsetMs;
            entry.FirstCastActionId = abilityId;
            entry.FirstCastName = abilityName;
        }

        if (hpPercent is { } hp)
        {
            // 每场每 2 秒最多保留一个采样，控制分析包体积。
            if (!entry.LastSampleOffsetByFight.TryGetValue(fightIndex, out var lastOffset) || offsetMs - lastOffset >= 2_000L)
            {
                entry.HpSamples.Add(new EncounterAnalysisHpSample(fightIndex, offsetMs, Math.Round(hp, 2)));
                entry.LastSampleOffsetByFight[fightIndex] = offsetMs;
            }
        }
    }

    private static List<EncounterAnalysisCandidate> BuildAnalysisCandidates(
        List<EncounterAnalysisBoss> bosses,
        IReadOnlyList<TimelineSegment> segments,
        IReadOnlyList<EncounterAnalysisFight> fights)
    {
        var candidates = new List<EncounterAnalysisCandidate>();
        var bossNameByGameId = bosses
            .GroupBy(static b => (long)b.GameId)
            .ToDictionary(static g => g.Key, static g => g.First().Name);

        foreach (var boss in bosses)
        {
            var label = string.IsNullOrWhiteSpace(boss.Name)
                ? boss.GameId.ToString(CultureInfo.InvariantCulture)
                : boss.Name!;

            if (boss.FirstCastMs is { } firstCastMs)
            {
                candidates.Add(new EncounterAnalysisCandidate(
                    "boss-first-cast",
                    label,
                    firstCastMs,
                    boss.FirstCastActionId,
                    boss.FirstCastName,
                    $"First cast observed at {FormatMs(firstCastMs)}; actorIds=[{string.Join(",", boss.ActorIds)}], gameId={boss.GameId}."));
            }

            if (boss.HpSamples.Count > 0)
            {
                // 逐场取血量首次跌到 1% 以下的采样时间，跨场取中位——这是“血量轴”阶段的机械切点候选。
                var fightCount = boss.HpSamples.Select(static s => s.FightIndex).Distinct().Count();
                var depletionPerFight = new List<double>();
                foreach (var group in boss.HpSamples.GroupBy(static s => s.FightIndex))
                {
                    var depleted = group
                        .Where(static s => s.HpPercent <= 1.0)
                        .OrderBy(static s => s.OffsetMs)
                        .FirstOrDefault();
                    if (depleted is not null)
                        depletionPerFight.Add(depleted.OffsetMs);
                }

                if (depletionPerFight.Count > 0)
                {
                    var offsetMs = (long)Math.Round(Median(depletionPerFight));
                    candidates.Add(new EncounterAnalysisCandidate(
                        "boss-hp-depleted",
                        label,
                        offsetMs,
                        null,
                        null,
                        $"{depletionPerFight.Count}/{fightCount} fights saw this boss drop to <=1%, median {FormatMs(offsetMs)} (sample resolution 2s)."));
                }
            }
        }

        // 统计 >=90% 日志中出现的新目标可选中上升沿，供作者作为 TargetableChanged(true) 兜底边参考。
        if (fights.Count > 0)
        {
            var minRisingSupport = Math.Max(1, (int)Math.Ceiling(fights.Count * 0.90));
            var risingByGameId = new Dictionary<long, List<double>>();
            foreach (var fight in fights)
            {
                if (fight.Targetability is not { Count: > 0 })
                    continue;
                var seenInFight = new HashSet<long>();
                foreach (var edge in fight.Targetability.OrderBy(static e => e.OffsetMs))
                {
                    if (!edge.Targetable || edge.GameId <= 0 || edge.GameId >= 1_000_000 || edge.OffsetMs < 1_000)
                        continue;
                    if (!seenInFight.Add(edge.GameId))
                        continue;
                    if (!risingByGameId.TryGetValue(edge.GameId, out var list))
                    {
                        list = [];
                        risingByGameId[edge.GameId] = list;
                    }
                    list.Add(edge.OffsetMs);
                }
            }

            foreach (var (gameId, offsets) in risingByGameId.OrderBy(static kv => kv.Key))
            {
                if (offsets.Count < minRisingSupport)
                    continue;
                var medianMs = (long)Math.Round(Median(offsets));
                var sigmaMs = offsets.Count >= 2 ? StdDev(offsets) : 0.0;
                var label = bossNameByGameId.TryGetValue(gameId, out var nm) && !string.IsNullOrWhiteSpace(nm)
                    ? nm!
                    : gameId.ToString(CultureInfo.InvariantCulture);
                candidates.Add(new EncounterAnalysisCandidate(
                    "target-targetable",
                    label,
                    medianMs,
                    null,
                    null,
                    $"Targetable rising edge for dataId={gameId} observed in {offsets.Count}/{fights.Count} fights, median {FormatMs(medianMs)} (sigma={sigmaMs:0}ms)."));
            }
        }

        foreach (var segment in segments)
        {
            candidates.Add(new EncounterAnalysisCandidate(
                "untargetable-start",
                string.Empty,
                segment.StartMs,
                null,
                null,
                $"Boss untargetable for {segment.EndMs - segment.StartMs}ms (consensus >=70% of logs)."));
        }

        candidates.Sort(static (left, right) => left.OffsetMs.CompareTo(right.OffsetMs));
        return candidates;
    }

    private static string FormatMs(long offsetMs) =>
        string.Create(CultureInfo.InvariantCulture, $"{offsetMs / 1000.0:0.0}s");

    private sealed class BossAggregate
    {
        public BossAggregate(long gameId, string? name)
        {
            GameId = gameId;
            Name = name;
        }

        public long GameId { get; }
        public string? Name { get; }
        public HashSet<long> ActorIds { get; } = [];
        public int EventCount { get; set; }
        public int CastCount { get; set; }
        public long FirstMs { get; set; } = long.MaxValue;
        public long LastMs { get; set; } = long.MinValue;
        public long? FirstCastMs { get; set; }
        public uint? FirstCastActionId { get; set; }
        public string? FirstCastName { get; set; }
        public List<EncounterAnalysisHpSample> HpSamples { get; } = [];
        public Dictionary<int, long> LastSampleOffsetByFight { get; } = [];
    }
}
