using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

/// <summary><c>enrich-encounter</c> 命令输入选项。</summary>
public sealed record EnrichEncounterOptions
{
    /// <summary>真机 <c>combat-log-v1</c> 日志文件或目录（支持目录直扫 <c>*.jsonl</c> 及 <c>combats/*.jsonl</c>）。</summary>
    public required string CombatLogPath { get; init; }

    /// <summary>可选待对照或回写的副本轴 <c>.encounter.json</c> 路径。</summary>
    public string? EncounterPath { get; init; }

    /// <summary>可选结构化 JSON 报告输出路径。</summary>
    public string? JsonReportPath { get; init; }

    /// <summary>是否在提供 <see cref="EncounterPath"/> 时将高共识天气兜底边与缺失 <c>bnpcNameId</c> 回写到副本轴。</summary>
    public bool Write { get; init; }
}

/// <summary>单阶段内观测到的天气切换聚合记录。</summary>
public sealed record ObservedWeatherTransition(
    string PhaseId,
    byte PrevWeatherId,
    byte NextWeatherId,
    int FightCount,
    long MedianPhaseTimeMs,
    long MedianCombatTimeMs);

/// <summary>与阶段切换关联的 <c>WeatherChanged</c> 兜底转移边建议。</summary>
public sealed record SuggestedWeatherEdge(
    string FromPhaseId,
    string ToPhaseId,
    byte WeatherId,
    int SupportCount,
    int TotalTransitions,
    long MedianDeltaFromTransitionMs,
    bool AlreadyPresentInEncounter);

/// <summary>从 <c>enc.target_seen</c> 汇总的真机敌对实体观测记录。</summary>
public sealed record ObservedCombatTarget(
    uint DataId,
    uint? BnpcNameId,
    string? Name,
    int FightCount,
    long MedianFirstSeenMs,
    IReadOnlyList<string> Phases,
    bool PresentInEncounter,
    uint? EncounterBnpcNameId);

/// <summary><c>enrich-encounter --combat-log</c> 结构化分析报告。</summary>
public sealed record EnrichEncounterReport
{
    public string CombatLogPath { get; init; } = string.Empty;
    public string? EncounterPath { get; init; }
    public int FilesParsed { get; init; }
    public int FightsParsed { get; init; }
    public IReadOnlyList<byte> InitialWeatherIds { get; init; } = [];
    public IReadOnlyList<ObservedWeatherTransition> WeatherTransitions { get; init; } = [];
    public IReadOnlyList<SuggestedWeatherEdge> SuggestedWeatherEdges { get; init; } = [];
    public IReadOnlyList<ObservedCombatTarget> ObservedTargets { get; init; } = [];
    public IReadOnlyList<uint> MissingTargetDataIds { get; init; } = [];
    public bool EncounterUpdated { get; init; }
    public int AddedWeatherEdgesCount { get; init; }
    public int PatchedBnpcNameIdsCount { get; init; }
    public string Summary { get; init; } = string.Empty;
}

/// <summary>
/// <c>enrich-encounter --combat-log</c> 实现：
/// 解析 1–N 份真机 <c>combat-log-v1</c> <c>.jsonl</c> 日志中的 <c>combat.start</c>（<c>weatherId</c>）、
/// <c>enc.phase.transition</c>、<c>enc.weather</c> 与 <c>enc.target_seen</c>，
/// 汇总各阶段天气切换与目标 <c>DataId</c>/<c>BNpcNameId</c>，并与指定副本轴交叉校验或按需回写兜底转移边。
/// </summary>
public static class EnrichEncounterCommand
{
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions PatchedEncounterJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>执行 <c>enrich-encounter</c> 并返回退出码（0/1/2）与结构化报告。</summary>
    public static (int ExitCode, EnrichEncounterReport Report) Run(EnrichEncounterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.CombatLogPath))
            throw new ArgumentException("CombatLogPath is required.", nameof(options));

        var fullLogPath = Path.GetFullPath(options.CombatLogPath);
        var logFiles = DiscoverCombatLogFiles(fullLogPath);
        if (logFiles.Count == 0)
            throw new FileNotFoundException($"No combat-log .jsonl files found at: {fullLogPath}", fullLogPath);

        string? fullEncounterPath = null;
        string? encounterJson = null;
        TimelineSchedule? encounterSchedule = null;
        if (!string.IsNullOrWhiteSpace(options.EncounterPath))
        {
            fullEncounterPath = Path.GetFullPath(options.EncounterPath);
            if (!File.Exists(fullEncounterPath))
                throw new FileNotFoundException($"Encounter file not found: {fullEncounterPath}", fullEncounterPath);
            encounterJson = File.ReadAllText(fullEncounterPath, Encoding.UTF8);
            using var encDoc = JsonDocument.Parse(encounterJson);
            TimelineDocumentValidator.Validate(encDoc.RootElement, fullEncounterPath, requireAcrId: false);
            encounterSchedule = TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), fullEncounterPath);
        }

        if (options.Write && fullEncounterPath is null)
            throw new InvalidOperationException("--write requires --encounter <path.encounter.json>.");

        var parsedFights = new List<ParsedCombatLogFight>(logFiles.Count);
        foreach (var file in logFiles)
        {
            var fight = ParseCombatLogFile(file);
            if (fight is not null)
                parsedFights.Add(fight);
        }

        var initialWeathers = parsedFights
            .Where(static f => f.InitialWeatherId is > 0)
            .Select(static f => f.InitialWeatherId!.Value)
            .Distinct()
            .OrderBy(static w => w)
            .ToArray();

        var weatherTransitions = SummarizeWeatherTransitions(parsedFights);
        var suggestedEdges = BuildSuggestedWeatherEdges(parsedFights, encounterSchedule);
        var (observedTargets, missingTargets) = SummarizeObservedTargets(parsedFights, encounterSchedule);

        var updated = false;
        var addedEdges = 0;
        var patchedBnpcIds = 0;
        if (options.Write && fullEncounterPath is not null && encounterJson is not null)
        {
            (updated, addedEdges, patchedBnpcIds) = ApplyEnrichmentToEncounter(
                fullEncounterPath,
                encounterJson,
                suggestedEdges,
                observedTargets);
        }

        var summary = $"Parsed {logFiles.Count} file(s) ({parsedFights.Count} fight(s)): "
            + $"{weatherTransitions.Count} weather edge(s), {suggestedEdges.Count} suggested WeatherChanged fallback(s), "
            + $"{observedTargets.Count} target(s) observed ({missingTargets.Length} missing from encounter)"
            + (updated ? $"; wrote +{addedEdges} weather edge(s), +{patchedBnpcIds} bnpcNameId(s)." : ".");

        var report = new EnrichEncounterReport
        {
            CombatLogPath = fullLogPath,
            EncounterPath = fullEncounterPath,
            FilesParsed = logFiles.Count,
            FightsParsed = parsedFights.Count,
            InitialWeatherIds = initialWeathers,
            WeatherTransitions = weatherTransitions,
            SuggestedWeatherEdges = suggestedEdges,
            ObservedTargets = observedTargets,
            MissingTargetDataIds = missingTargets,
            EncounterUpdated = updated,
            AddedWeatherEdgesCount = addedEdges,
            PatchedBnpcNameIdsCount = patchedBnpcIds,
            Summary = summary,
        };

        if (!string.IsNullOrWhiteSpace(options.JsonReportPath))
        {
            var reportFull = Path.GetFullPath(options.JsonReportPath);
            var reportDir = Path.GetDirectoryName(reportFull);
            if (!string.IsNullOrEmpty(reportDir))
                Directory.CreateDirectory(reportDir);
            File.WriteAllText(reportFull, JsonSerializer.Serialize(report, ReportJsonOptions), new UTF8Encoding(false));
        }

        return (0, report);
    }

    private static List<string> DiscoverCombatLogFiles(string path)
    {
        if (File.Exists(path))
            return [path];

        if (!Directory.Exists(path))
            return [];

        var direct = Directory.GetFiles(path, "*.jsonl", SearchOption.TopDirectoryOnly);
        if (direct.Length > 0)
            return direct.OrderBy(static p => p, StringComparer.OrdinalIgnoreCase).ToList();

        var combatsDir = Path.Combine(path, "combats");
        if (Directory.Exists(combatsDir))
        {
            return Directory.GetFiles(combatsDir, "*.jsonl", SearchOption.TopDirectoryOnly)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return Directory.GetFiles(path, "*.jsonl", SearchOption.AllDirectories)
            .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static ParsedCombatLogFight? ParseCombatLogFile(string filePath)
    {
        var fight = new ParsedCombatLogFight(filePath);
        var hasAnyLine = false;
        foreach (var rawLine in File.ReadLines(filePath, Encoding.UTF8))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
                continue;

            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    continue;

                hasAnyLine = true;
                var ev = TryGetString(root, "ev");
                if (string.IsNullOrEmpty(ev))
                    continue;

                var t = TryGetLong(root, "t") ?? 0L;
                var phase = TryGetString(root, "phase") ?? "global";
                var pt = TryGetLong(root, "pt") ?? t;
                root.TryGetProperty("d", out var data);

                switch (ev)
                {
                    case "combat.start":
                        if (data.ValueKind == JsonValueKind.Object)
                        {
                            fight.TerritoryId ??= TryGetUInt(data, "territoryId");
                            fight.EncounterTimeline ??= TryGetString(data, "encounterTimeline");
                            var w = TryGetByte(data, "weatherId");
                            if (w is > 0)
                                fight.InitialWeatherId = w;
                        }
                        break;

                    case "enc.phase.transition":
                        if (data.ValueKind == JsonValueKind.Object)
                        {
                            var fromPhase = TryGetString(data, "fromPhase") ?? TryGetString(data, "from") ?? phase;
                            var toPhase = TryGetString(data, "toPhase") ?? TryGetString(data, "to") ?? phase;
                            if (!string.IsNullOrWhiteSpace(fromPhase) && !string.IsNullOrWhiteSpace(toPhase))
                                fight.Transitions.Add(new LogPhaseTransition(fromPhase!, toPhase!, t, pt));
                        }
                        break;

                    case "enc.weather":
                        if (data.ValueKind == JsonValueKind.Object)
                        {
                            var prev = TryGetByte(data, "prev") ?? 0;
                            var next = TryGetByte(data, "next") ?? 0;
                            if (next > 0)
                                fight.WeatherEvents.Add(new LogWeatherEvent(phase, prev, next, t, pt));
                        }
                        break;

                    case "enc.target_seen":
                        if (data.ValueKind == JsonValueKind.Object)
                        {
                            var dataId = TryGetUInt(data, "dataId") ?? 0;
                            if (dataId > 0)
                            {
                                var bnpcNameId = TryGetUInt(data, "bnpcNameId");
                                var name = TryGetString(data, "name");
                                fight.TargetsSeen.Add(new LogTargetSeen(dataId, bnpcNameId is > 0 ? bnpcNameId : null, name, phase, t));
                            }
                        }
                        break;
                }
            }
            catch (JsonException)
            {
                // 跳过单条损坏或截断的日志行，避免真机中途异常退出导致整份日志不可用。
            }
        }

        return hasAnyLine ? fight : null;
    }

    private static IReadOnlyList<ObservedWeatherTransition> SummarizeWeatherTransitions(List<ParsedCombatLogFight> fights)
    {
        var grouped = new Dictionary<(string Phase, byte Prev, byte Next), (HashSet<int> Fights, List<long> PhaseTimes, List<long> CombatTimes)>();
        for (var i = 0; i < fights.Count; i++)
        {
            foreach (var w in fights[i].WeatherEvents)
            {
                var key = (w.PhaseId, w.Prev, w.Next);
                if (!grouped.TryGetValue(key, out var acc))
                {
                    acc = ([], [], []);
                    grouped[key] = acc;
                }
                acc.Fights.Add(i);
                acc.PhaseTimes.Add(w.PhaseTimeMs);
                acc.CombatTimes.Add(w.CombatTimeMs);
            }
        }

        return grouped
            .Select(kv => new ObservedWeatherTransition(
                kv.Key.Phase,
                kv.Key.Prev,
                kv.Key.Next,
                kv.Value.Fights.Count,
                MedianLong(kv.Value.PhaseTimes),
                MedianLong(kv.Value.CombatTimes)))
            .OrderBy(static x => x.MedianCombatTimeMs)
            .ThenBy(static x => x.PhaseId, StringComparer.Ordinal)
            .ThenBy(static x => x.NextWeatherId)
            .ToArray();
    }

    private static IReadOnlyList<SuggestedWeatherEdge> BuildSuggestedWeatherEdges(
        List<ParsedCombatLogFight> fights,
        TimelineSchedule? schedule)
    {
        var transitionCounts = new Dictionary<(string From, string To), int>();
        var weatherEvidence = new Dictionary<(string From, string To, byte WeatherId), (HashSet<int> Fights, List<long> Deltas)>();

        for (var i = 0; i < fights.Count; i++)
        {
            var fight = fights[i];
            var seenTransitions = new HashSet<(string From, string To)>();
            foreach (var tr in fight.Transitions)
            {
                var trKey = (tr.FromPhase, tr.ToPhase);
                if (seenTransitions.Add(trKey))
                    transitionCounts[trKey] = transitionCounts.GetValueOrDefault(trKey) + 1;

                // 关联距离该阶段切换 [-25s, +15s] 范围内的天气变化（处于源阶段或刚入目标阶段）。
                foreach (var w in fight.WeatherEvents)
                {
                    if (!string.Equals(w.PhaseId, tr.FromPhase, StringComparison.Ordinal)
                        && !string.Equals(w.PhaseId, tr.ToPhase, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    var delta = w.CombatTimeMs - tr.CombatTimeMs;
                    if (delta < -25_000L || delta > 15_000L)
                        continue;

                    var key = (tr.FromPhase, tr.ToPhase, w.Next);
                    if (!weatherEvidence.TryGetValue(key, out var acc))
                    {
                        acc = ([], []);
                        weatherEvidence[key] = acc;
                    }
                    if (acc.Fights.Add(i))
                        acc.Deltas.Add(delta);
                }
            }
        }

        var existingWeatherEdges = new HashSet<(string From, string To, byte WeatherId)>();
        if (schedule?.PhaseGraph is { } graph)
        {
            foreach (var phase in graph.Phases)
            {
                foreach (var tr in phase.Transitions)
                {
                    foreach (var wid in CollectWeatherIds(tr.Trigger))
                        existingWeatherEdges.Add((phase.Id, tr.TargetPhaseId, wid));
                }
            }
        }

        var result = new List<SuggestedWeatherEdge>(weatherEvidence.Count);
        foreach (var (key, acc) in weatherEvidence)
        {
            var total = transitionCounts.GetValueOrDefault((key.From, key.To), acc.Fights.Count);
            result.Add(new SuggestedWeatherEdge(
                key.From,
                key.To,
                key.WeatherId,
                acc.Fights.Count,
                total,
                MedianLong(acc.Deltas),
                existingWeatherEdges.Contains(key)));
        }

        result.Sort(static (left, right) =>
        {
            var cmp = string.CompareOrdinal(left.FromPhaseId, right.FromPhaseId);
            if (cmp != 0) return cmp;
            cmp = string.CompareOrdinal(left.ToPhaseId, right.ToPhaseId);
            if (cmp != 0) return cmp;
            cmp = right.SupportCount.CompareTo(left.SupportCount);
            return cmp != 0 ? cmp : left.WeatherId.CompareTo(right.WeatherId);
        });
        return result;
    }

    private static (IReadOnlyList<ObservedCombatTarget> Targets, uint[] Missing) SummarizeObservedTargets(
        List<ParsedCombatLogFight> fights,
        TimelineSchedule? schedule)
    {
        var encounterTargets = new Dictionary<uint, TimelineTarget>();
        if (schedule is not null)
        {
            foreach (var t in schedule.Targets)
                encounterTargets[t.DataId] = t;
        }

        var agg = new Dictionary<uint, (HashSet<int> Fights, List<long> Times, HashSet<string> Phases, uint? BnpcNameId, string? Name)>();
        for (var i = 0; i < fights.Count; i++)
        {
            var seenInFight = new HashSet<uint>();
            foreach (var ts in fights[i].TargetsSeen)
            {
                if (!agg.TryGetValue(ts.DataId, out var acc))
                {
                    acc = ([], [], new HashSet<string>(StringComparer.Ordinal), ts.BnpcNameId, ts.Name);
                    agg[ts.DataId] = acc;
                }
                if (seenInFight.Add(ts.DataId))
                {
                    acc.Fights.Add(i);
                    acc.Times.Add(ts.CombatTimeMs);
                }
                if (!string.IsNullOrWhiteSpace(ts.PhaseId))
                    acc.Phases.Add(ts.PhaseId);
                if (acc.BnpcNameId is null && ts.BnpcNameId is > 0)
                    acc.BnpcNameId = ts.BnpcNameId;
                if (string.IsNullOrWhiteSpace(acc.Name) && !string.IsNullOrWhiteSpace(ts.Name))
                    acc.Name = ts.Name;
                agg[ts.DataId] = acc;
            }
        }

        var targets = new List<ObservedCombatTarget>(agg.Count);
        var missing = new List<uint>();
        foreach (var (dataId, acc) in agg.OrderBy(static kv => kv.Key))
        {
            var present = encounterTargets.TryGetValue(dataId, out var existing);
            if (schedule is not null && !present)
                missing.Add(dataId);
            targets.Add(new ObservedCombatTarget(
                dataId,
                acc.BnpcNameId,
                acc.Name,
                acc.Fights.Count,
                MedianLong(acc.Times),
                acc.Phases.OrderBy(static p => p, StringComparer.Ordinal).ToArray(),
                present,
                existing?.BnpcNameId));
        }

        return (targets, missing.ToArray());
    }

    private static (bool Updated, int AddedEdges, int PatchedBnpcIds) ApplyEnrichmentToEncounter(
        string encounterPath,
        string encounterJson,
        IReadOnlyList<SuggestedWeatherEdge> suggestedEdges,
        IReadOnlyList<ObservedCombatTarget> observedTargets)
    {
        var root = JsonNode.Parse(encounterJson)?.AsObject()
            ?? throw new FormatException($"Invalid encounter JSON root: {encounterPath}");
        if (root["schedule"] is not JsonObject scheduleObj)
            return (false, 0, 0);

        var addedEdges = 0;
        if (scheduleObj["phaseGraph"] is JsonObject graphObj && graphObj["phases"] is JsonArray phasesArr)
        {
            var phaseById = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
            foreach (var node in phasesArr)
            {
                if (node is JsonObject pObj && pObj["id"]?.GetValue<string>() is { } pid)
                    phaseById[pid] = pObj;
            }

            foreach (var edge in suggestedEdges)
            {
                if (edge.AlreadyPresentInEncounter || edge.MedianDeltaFromTransitionMs < 0)
                    continue;
                var minSupport = Math.Max(1, (int)Math.Ceiling(edge.TotalTransitions * 0.80));
                if (edge.SupportCount < minSupport)
                    continue;
                if (!phaseById.TryGetValue(edge.FromPhaseId, out var fromObj) || !phaseById.ContainsKey(edge.ToPhaseId))
                    continue;

                var transitionsArr = fromObj["transitions"] as JsonArray;
                if (transitionsArr is null)
                {
                    transitionsArr = [];
                    fromObj["transitions"] = transitionsArr;
                }

                var minPriority = 0;
                foreach (var trNode in transitionsArr)
                {
                    if (trNode is JsonObject trObj && trObj["priority"] is { } prioVal)
                        minPriority = Math.Min(minPriority, prioVal.GetValue<int>());
                }

                var newEdge = new JsonObject
                {
                    ["targetPhaseId"] = edge.ToPhaseId,
                    ["priority"] = minPriority - 15,
                };
                if (edge.MedianDeltaFromTransitionMs > 0)
                    newEdge["entryOffsetMs"] = edge.MedianDeltaFromTransitionMs;
                newEdge["trigger"] = new JsonObject
                {
                    ["kind"] = "weather-changed",
                    ["weatherId"] = edge.WeatherId,
                };

                transitionsArr.Add(newEdge);
                addedEdges++;
            }
        }

        var patchedBnpcIds = 0;
        var bnpcByDataId = observedTargets
            .Where(static t => t.BnpcNameId is > 0)
            .ToDictionary(static t => t.DataId, static t => t.BnpcNameId!.Value);

        if (bnpcByDataId.Count > 0 && scheduleObj["targets"] is JsonArray targetsArr)
        {
            foreach (var node in targetsArr)
            {
                if (node is not JsonObject tObj || tObj["dataId"] is null)
                    continue;
                var dataId = tObj["dataId"]!.GetValue<uint>();
                if (tObj["bnpcNameId"] is null && bnpcByDataId.TryGetValue(dataId, out var bnid))
                {
                    tObj["bnpcNameId"] = bnid;
                    patchedBnpcIds++;
                }
            }
        }

        if (addedEdges == 0 && patchedBnpcIds == 0)
            return (false, 0, 0);

        var patchedJson = root.ToJsonString(PatchedEncounterJsonOptions);
        TimelineDocumentValidator.Validate(patchedJson, encounterPath, requireAcrId: false);
        File.WriteAllText(encounterPath, patchedJson, new UTF8Encoding(false));
        return (true, addedEdges, patchedBnpcIds);
    }

    private static IEnumerable<byte> CollectWeatherIds(TimelinePhaseTrigger trigger)
    {
        if (trigger.Kind == TimelinePhaseTriggerKind.WeatherChanged && trigger.WeatherId is > 0 and var wid)
            yield return wid;
        foreach (var child in trigger.Children)
        {
            foreach (var nested in CollectWeatherIds(child))
                yield return nested;
        }
    }

    private static long MedianLong(List<long> values)
    {
        if (values.Count == 0)
            return 0L;
        var sorted = values.OrderBy(static v => v).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2L;
    }

    private static string? TryGetString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static long? TryGetLong(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var v) ? v : null;

    private static uint? TryGetUInt(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetUInt32(out var v) ? v : null;

    private static byte? TryGetByte(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetByte(out var v) ? v : null;

    private sealed class ParsedCombatLogFight(string filePath)
    {
        public string FilePath { get; } = filePath;
        public uint? TerritoryId { get; set; }
        public string? EncounterTimeline { get; set; }
        public byte? InitialWeatherId { get; set; }
        public List<LogPhaseTransition> Transitions { get; } = [];
        public List<LogWeatherEvent> WeatherEvents { get; } = [];
        public List<LogTargetSeen> TargetsSeen { get; } = [];
    }

    private sealed record LogPhaseTransition(string FromPhase, string ToPhase, long CombatTimeMs, long PhaseTimeMs);
    private sealed record LogWeatherEvent(string PhaseId, byte Prev, byte Next, long CombatTimeMs, long PhaseTimeMs);
    private sealed record LogTargetSeen(uint DataId, uint? BnpcNameId, string? Name, string PhaseId, long CombatTimeMs);
}
