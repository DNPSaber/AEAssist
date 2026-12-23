using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Generation.Encounter;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>独立的击杀回放判据；只从日志取边界，绝不由待测轴补造事件。<see cref="InitialDataIds"/> 声明检查点重开的日志在开战时已存在的战斗实体（DataId），回放开始前按日志演员表预置。</summary>
public sealed record ReplayOracle(int EncounterId, string[] Fights, Dictionary<long, uint> DataIds, ReplayBoundary[] Boundaries,
    string[]? Holdout = null, string[]? Confirmation = null, uint[]? InitialDataIds = null);

/// <summary>开场、指定读条/效果/天气，或该边界前某个演员最后一次不可选中；支持 <c>Pool</c> 乱序池组与 <c>Optional</c> 快杀可选跳过。</summary>
public sealed record ReplayBoundary(
    string Phase,
    uint Cast = 0,
    long? Retirement = null,
    uint? Recovery = null,
    string? Pool = null,
    uint Effect = 0,
    bool Optional = false,
    byte? Weather = null);

/// <summary>首次进入时刻和当时的阶段时钟（恢复路径可以非零）。</summary>
public sealed record ReplayVisit(string Phase, long AtMs, long ElapsedMs);

/// <summary>同场日志中完整的期望/实际轨迹。</summary>
public sealed record ReplayResult(string Fight, ReplayVisit[] Expected, ReplayVisit[] Actual, bool Passed);

/// <summary>按原始时间戳将 NPC 读条边沿、动作效果、状态变化、HP 与可选中变化投影到真实阶段追踪器。</summary>
public static class EncounterReplay
{
    private const int ToleranceMs = 500;

    private static readonly JsonSerializerOptions CacheJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static int Run(string encounterPath, string oraclePath, string cache, string? output, uint drop, string sampleSet)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(encounterPath));
        var schedule = TimelineScheduleReader.Read(document.RootElement.GetProperty("schedule"), encounterPath);
        var graph = schedule.PhaseGraph ?? throw new FormatException("Missing phase graph.");
        var oracle = EncounterAuthoringJson.Deserialize<ReplayOracle>(File.ReadAllText(oraclePath));
        var samples = sampleSet switch
        {
            "training" => oracle.Fights,
            "holdout" => oracle.Holdout,
            "confirmation" => oracle.Confirmation,
            _ => throw new FormatException("Expected --set training, holdout or confirmation."),
        };
        if (samples is not { Length: > 0 } || oracle.Fights is null
            || oracle.Fights.Concat(oracle.Holdout ?? []).Concat(oracle.Confirmation ?? []).GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1))
            throw new FormatException("Expected distinct replay samples.");
        var results = new List<ReplayResult>();
        foreach (var key in samples)
        {
            if (string.IsNullOrEmpty(key) || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                throw new FormatException("Invalid fight key.");
            using var stream = File.OpenRead(Path.Combine(cache, key + ".json"));
            var fight = JsonSerializer.Deserialize<FflogsCachedFightBundle>(stream, CacheJsonOptions) ?? throw new FormatException(key);
            if (key != $"{fight.ReportCode}_{fight.FightId}")
                throw new FormatException($"Mismatched cache: {key}");
            var result = Replay(graph, oracle, fight, drop);
            results.Add(result);
            Console.WriteLine($"{(result.Passed ? "PASS" : "FAIL")} {key}: {string.Join(" ", result.Actual.Select(v => $"{v.Phase}@{v.AtMs}"))}");
        }
        if (output is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, EncounterAuthoringJson.Serialize(results));
        }
        Console.WriteLine($"Passed {results.Count(r => r.Passed)}/{results.Count} fights ({sampleSet}), tolerance={ToleranceMs}ms");
        return results.All(r => r.Passed) ? 0 : 1;
    }

    public static ReplayVisit[] ResolveExpected(ReplayOracle oracle, FflogsCachedFightBundle fight, uint drop = 0) =>
        Prepare(oracle, fight, drop).Expected;

    /// <summary>按阶段顺序与 ≤<paramref name="toleranceMs"/> 的入段时间/时钟误差比较两条轨迹。</summary>
    public static bool Matches(IReadOnlyList<ReplayVisit> expected, IReadOnlyList<ReplayVisit> actual, int toleranceMs = ToleranceMs)
    {
        if (expected.Count != actual.Count)
            return false;
        for (var index = 0; index < expected.Count; index++)
        {
            var left = expected[index];
            var right = actual[index];
            if (!string.Equals(left.Phase, right.Phase, StringComparison.Ordinal)
                || Math.Abs(left.AtMs - right.AtMs) > toleranceMs
                || Math.Abs(left.ElapsedMs - right.ElapsedMs) > toleranceMs)
                return false;
        }

        return true;
    }

    public static ReplayResult Replay(TimelinePhaseGraph graph, ReplayOracle oracle, FflogsCachedFightBundle fight, uint drop = 0)
    {
        var prepared = Prepare(oracle, fight, drop);
        var actors = prepared.Actors;
        var events = prepared.Events;
        var casts = prepared.Casts;
        var suppressed = prepared.Suppressed;
        var expected = prepared.Expected;

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);
        var actual = new List<ReplayVisit>();
        var lastTransitions = -1;
        var entities = new Dictionary<(long Id, long Instance), EntitySnapshot>();
        var activeStatuses = new Dictionary<(ulong TargetObjectId, uint StatusId), StatusSnapshot>();
        var frameEvents = new List<CombatEvent>();
        ulong seqCounter = 0;
        byte currentWeatherId = 1;

        // 检查点重开的日志里，检查点阶段的 Boss 在开战前已经存在；按日志实体表预置这些实体，
        // 让首个 Tick 能由初始阶段经 spawn 边同刻进入检查点阶段，与游戏内拉怪首帧一致。
        if (oracle.InitialDataIds is { Length: > 0 } initialDataIds)
        {
            foreach (var dataId in initialDataIds)
            {
                foreach (var (actorId, game) in actors)
                {
                    if (oracle.DataIds.GetValueOrDefault(game) != dataId)
                        continue;
                    EnsureEntity(actorId, null, out _);
                    break;
                }
            }
        }

        Tick(0);
        long lastMs = 0;
        foreach (var group in events.GroupBy(e => e.Timestamp))
        {
            // 即便日志静默，宿主时钟仍在走。不要等到下一次施法才评估固定转场。
            var at = group.Key - fight.StartTime;
            while (at - lastMs > 100)
                Tick(lastMs += 100);
            var changed = false;
            foreach (var e in group)
            {
                if (e.WeatherId is > 0 and var nextWeather && nextWeather != currentWeatherId)
                {
                    currentWeatherId = nextWeather;
                    changed = true;
                }

                var cast = e.Type == "begincast" && !ReferenceEquals(e, suppressed) ? e.ResolvedAbilityId : 0;
                changed |= Update(e.SourceId, e.SourceInstance, e.ResolvedSourceHp, e.ResolvedSourceMaxHp, null, cast);
                changed |= Update(e.TargetId, e.TargetInstance, e.ResolvedTargetHp, e.ResolvedTargetMaxHp,
                    e.Type == "targetabilityupdate" && e.Targetable.HasValue ? e.Targetable == 1 : null, 0);

                if (e.Type == "cast" && e.ResolvedAbilityId > 0 && e.SourceId is { } castSrc
                    && EnsureEntity(castSrc, e.SourceInstance, out var castSrcObjId))
                {
                    ulong? castTgtObjId = e.TargetId is { } cTid && EnsureEntity(cTid, e.TargetInstance, out var resolvedTgt)
                        ? resolvedTgt
                        : null;
                    frameEvents.Add(new CombatEvent(
                        CombatEventKind.ActionEffect,
                        castSrcObjId,
                        e.ResolvedAbilityId,
                        at + 1000,
                        (ushort)frameEvents.Count,
                        ++seqCounter,
                        castTgtObjId));
                    changed = true;
                }
                else if (e.Type is "applybuff" or "removebuff" && e.ResolvedAbilityId > 0)
                {
                    var targetActorId = e.TargetId ?? e.SourceId;
                    if (targetActorId is { } tgtId && EnsureEntity(tgtId, e.TargetInstance ?? e.SourceInstance, out var tgtObjId))
                    {
                        ulong? srcObjId = e.SourceId is { } sid && EnsureEntity(sid, e.SourceInstance, out var resolvedSrc)
                            ? resolvedSrc
                            : null;
                        var gained = string.Equals(e.Type, "applybuff", StringComparison.OrdinalIgnoreCase);
                        frameEvents.Add(new CombatEvent(
                            gained ? CombatEventKind.StatusApplied : CombatEventKind.StatusRemoved,
                            srcObjId ?? tgtObjId,
                            e.ResolvedAbilityId,
                            at + 1000,
                            (ushort)frameEvents.Count,
                            ++seqCounter,
                            tgtObjId,
                            AuxiliaryValue: gained ? 1u : 0u));

                        if (gained)
                            activeStatuses[(tgtObjId, e.ResolvedAbilityId)] = new StatusSnapshot(tgtObjId, e.ResolvedAbilityId, srcObjId, null, 1);
                        else
                            activeStatuses.Remove((tgtObjId, e.ResolvedAbilityId));
                        changed = true;
                    }
                }
                else if (e.Type == "death")
                {
                    var deadId = e.TargetId ?? e.SourceId;
                    if (deadId is { } actorId
                        && EnsureEntity(actorId, e.TargetInstance ?? e.SourceInstance, out _))
                    {
                        var deadKey = (actorId, e.TargetInstance ?? e.SourceInstance ?? 1);
                        entities[deadKey] = entities[deadKey] with
                        {
                            IsDead = true,
                            IsTargetable = false,
                            IsCasting = false,
                            CastActionId = null,
                        };
                        changed = true;
                    }
                }
            }
            if (changed)
                Tick(lastMs = at);
        }
        while (fight.DurationMs - lastMs > 100)
            Tick(lastMs += 100);
        Tick(fight.DurationMs);
        var passed = Matches(expected, actual);
        return new($"{fight.ReportCode}:{fight.FightId}", [.. expected], [.. actual], passed);

        bool EnsureEntity(long actorId, long? instance, out ulong objectId)
        {
            if (!actors.TryGetValue(actorId, out var game))
            {
                objectId = 0;
                return false;
            }
            var key = (actorId, instance ?? 1);
            if (!entities.TryGetValue(key, out var existing))
            {
                existing = default(EntitySnapshot) with
                {
                    ObjectId = (ulong)entities.Count + 1, DataId = oracle.DataIds.GetValueOrDefault(game),
                    Category = CombatEntityCategory.Hostile, IsHostile = true, IsCasting = false,
                    IsBoss = oracle.DataIds.ContainsKey(game), IsDead = false, InCombat = true,
                };
                entities[key] = existing;
            }
            objectId = existing.ObjectId;
            return true;
        }

        bool Update(long? id, long? instance, long? hp, long? max, bool? targetable, uint cast)
        {
            if (id is not { } actor || !EnsureEntity(actor, instance, out _))
                return false;
            var key = (actor, instance ?? 1);
            var s = entities[key];
            if (hp is >= 0 && max is > 0 && hp <= max)
                s = s with { CurrentHp = checked((uint)hp), MaxHp = checked((uint)max) };
            if (targetable.HasValue)
                s = s with { IsTargetable = targetable };
            else if (s.IsTargetable is null && hp > 0)
                s = s with { IsTargetable = true };
            if (cast != 0)
                s = s with { IsCasting = true, CastActionId = cast };
            entities[key] = s;
            return true;
        }

        void Tick(long ms)
        {
            var frame = default(CombatFrame) with
            {
                Header = new CombatFrameHeader(ms + 1000, 1, 1),
                Encounter = new EncounterSnapshot(true, ms, null, 1, 1, DutyState.InProgress, currentWeatherId, false, true, false, 100),
                Entities = entities.Values.ToArray(),
                Statuses = activeStatuses.Values.ToArray(),
                Events = new CombatEventBatch(
                    ms + 1000,
                    ms + 1000,
                    new EventLoss(EventLossKind.Complete, null),
                    frameEvents.ToArray()),
            };
            var state = tracker.Tick(in frame);
            if (state.PhaseId is { } phase
                && (actual.Count == 0 || actual[^1].Phase != phase || state.TransitionCount != lastTransitions))
            {
                actual.Add(new(phase, ms, state.PhaseElapsedMs));
                lastTransitions = state.TransitionCount;
            }
            frameEvents.Clear();
            // 日志只能证明读条开始，不能把结算伪造成开始，也不能无限持有上次读条。
            foreach (var (key, s) in entities)
                if (s.IsCasting == true)
                    entities[key] = s with { IsCasting = false, CastActionId = null };
        }
    }

    private static PreparedReplay Prepare(ReplayOracle oracle, FflogsCachedFightBundle fight, uint drop)
    {
        if (fight.EncounterId != oracle.EncounterId || !fight.Kill || fight.DurationMs <= 0
            || oracle.Boundaries is not { Length: > 1 } || (oracle.Boundaries[0].Cast != 0 || oracle.Boundaries[0].Effect != 0 || oracle.Boundaries[0].Weather is > 0)
            || oracle.DataIds is null)
            throw new FormatException("Invalid replay oracle or kill.");
        var actors = fight.Actors.Where(a => a.Type is "NPC" or "Boss" && a.Id > 0).ToDictionary(a => a.Id, a => a.GameId);
        if (oracle.InitialDataIds is { Length: > 0 } initialDataIds)
        {
            var available = actors.Values.Select(game => oracle.DataIds.GetValueOrDefault(game)).ToHashSet();
            foreach (var dataId in initialDataIds)
                if (dataId == 0 || !available.Contains(dataId))
                    throw new FormatException($"Replay oracle initial data id {dataId} is not present among fight actors.");
        }
        var events = fight.Events.Where(e => e.Timestamp >= fight.StartTime && e.Timestamp <= fight.EndTime)
            .OrderBy(e => e.Timestamp).ToArray();
        var casts = events.Where(e => e.Type == "begincast" && actors.ContainsKey(e.SourceId ?? 0)).ToArray();
        var effects = events.Where(e => e.Type == "cast" && actors.ContainsKey(e.SourceId ?? 0)).ToArray();
        var weathers = events.Where(e => e.WeatherId is > 0 || string.Equals(e.Type, "weatherchange", StringComparison.OrdinalIgnoreCase) || string.Equals(e.Type, "weather", StringComparison.OrdinalIgnoreCase)).ToArray();
        var suppressed = drop == 0 ? null : casts.First(e => e.ResolvedAbilityId == drop);
        var expected = new List<ReplayVisit>();
        long previous = -1;

        for (var bIdx = 0; bIdx < oracle.Boundaries.Length; bIdx++)
        {
            var b = oracle.Boundaries[bIdx];
            if (!string.IsNullOrWhiteSpace(b.Pool))
            {
                var poolName = b.Pool!.Trim();
                var poolEnd = bIdx;
                while (poolEnd + 1 < oracle.Boundaries.Length
                    && string.Equals(oracle.Boundaries[poolEnd + 1].Pool?.Trim(), poolName, StringComparison.Ordinal))
                {
                    poolEnd++;
                }

                var poolVisits = new List<(int Index, string Phase, long AtMs, long ElapsedMs)>();
                for (var p = bIdx; p <= poolEnd; p++)
                {
                    var pb = oracle.Boundaries[p];
                    if (!TryResolveBoundary(pb, previous, out var atMs, out var elapsedMs))
                        continue;
                    if (atMs <= previous)
                        throw new FormatException($"Out of order oracle pool boundary: {pb.Phase}");
                    poolVisits.Add((p, pb.Phase, atMs, elapsedMs));
                }

                poolVisits.Sort(static (left, right) =>
                {
                    var cmp = left.AtMs.CompareTo(right.AtMs);
                    return cmp != 0 ? cmp : left.Index.CompareTo(right.Index);
                });

                foreach (var pv in poolVisits)
                {
                    expected.Add(new(pv.Phase, pv.AtMs, pv.ElapsedMs));
                    previous = pv.AtMs;
                }

                bIdx = poolEnd;
                continue;
            }

            if (!TryResolveBoundary(b, previous, out var resolvedAtMs, out var resolvedElapsedMs))
                continue;
            if (resolvedAtMs <= previous)
                throw new FormatException($"Out of order oracle boundary: {b.Phase}");
            previous = resolvedAtMs;
            expected.Add(new(b.Phase, resolvedAtMs, resolvedElapsedMs));
        }

        return new PreparedReplay(actors, events, casts, effects, weathers, suppressed, [.. expected]);

        bool TryResolveBoundary(ReplayBoundary boundary, long afterRelMs, out long atMs, out long elapsedMs)
        {
            atMs = 0;
            elapsedMs = 0;
            FflogsEncounterEvent? anchor = null;
            if (boundary.Weather is > 0 and var weatherId)
            {
                anchor = weathers.FirstOrDefault(e => e.WeatherId == weatherId && e.Timestamp - fight.StartTime > afterRelMs);
                if (anchor is null)
                {
                    if (boundary.Optional)
                        return false;
                    throw new FormatException($"Missing boundary '{boundary.Phase}' weather {weatherId} after {afterRelMs}ms.");
                }
            }
            else if (boundary.Effect != 0)
            {
                anchor = effects.FirstOrDefault(e => e.ResolvedAbilityId == boundary.Effect && e.Timestamp - fight.StartTime > afterRelMs);
                if (anchor is null)
                {
                    if (boundary.Optional)
                        return false;
                    throw new FormatException($"Missing boundary '{boundary.Phase}' effect {boundary.Effect} after {afterRelMs}ms.");
                }
            }
            else if (boundary.Cast != 0)
            {
                anchor = casts.FirstOrDefault(e => e.ResolvedAbilityId == boundary.Cast && e.Timestamp - fight.StartTime > afterRelMs);
                if (anchor is null)
                {
                    if (boundary.Optional)
                        return false;
                    throw new FormatException($"Missing boundary '{boundary.Phase}' cast {boundary.Cast} after {afterRelMs}ms.");
                }
            }

            var t = anchor?.Timestamp ?? fight.StartTime;
            long elapsed = 0;
            if (boundary.Retirement is { } id)
            {
                var retire = events.LastOrDefault(e => e.Timestamp < t && e.Type == "targetabilityupdate" && e.Targetable == 0
                    && actors.GetValueOrDefault(e.TargetId ?? 0) == id);
                if (retire is null)
                {
                    if (boundary.Optional)
                        return false;
                    throw new FormatException($"Missing retirement of {id} for boundary '{boundary.Phase}'.");
                }
                t = retire.Timestamp;
            }
            else if (anchor is not null && ReferenceEquals(anchor, suppressed) && boundary.Recovery is { } backup)
            {
                var rec = casts.FirstOrDefault(e => e.Timestamp > anchor.Timestamp && e.ResolvedAbilityId == backup);
                if (rec is null)
                {
                    if (boundary.Optional)
                        return false;
                    throw new FormatException($"Missing recovery cast {backup} for boundary '{boundary.Phase}'.");
                }
                t = rec.Timestamp;
                elapsed = t - anchor.Timestamp;
            }

            atMs = t - fight.StartTime;
            elapsedMs = elapsed;
            return true;
        }
    }

    private sealed record PreparedReplay(
        Dictionary<long, long> Actors,
        FflogsEncounterEvent[] Events,
        FflogsEncounterEvent[] Casts,
        FflogsEncounterEvent[] Effects,
        FflogsEncounterEvent[] Weathers,
        FflogsEncounterEvent? Suppressed,
        ReplayVisit[] Expected);
}
