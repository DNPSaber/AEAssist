using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>forecast v1 伴随文件的结构校验问题；<see cref="IsError"/> 为 false 时仅为不适用提示。</summary>
public sealed record ForecastAnnotationIssue(string Code, string Message, bool IsError = true);

/// <summary>forecast v1 覆盖声明：只声明该阶段/槽位/时间段的计划需求已标注，不代表几何安全。</summary>
public readonly record struct ForecastAnnotationCoverage(
    ForecastWindowKind Kind,
    string PhaseId,
    PartyPositionMask Slots,
    long StartMs,
    long EndMs)
{
    /// <summary>映射到公开预报分区。</summary>
    public ForecastPartition Partition => Kind == ForecastWindowKind.Station ? ForecastPartition.Station : ForecastPartition.Movement;
}

/// <summary>A phase-relative move, disengage, station or damage window with an exclusive end.</summary>
public readonly record struct ForecastAnnotationWindow(
    ForecastWindowKind Kind,
    string Id,
    string PhaseId,
    PartyPositionMask Slots,
    long StartMs,
    long EndMs,
    long DeadlineMs,
    float DistanceYalms,
    bool Continuous,
    float MinRangeYalms,
    float MaxRangeYalms,
    string? TargetKey,
    string? AnchorKey);

/// <summary>
/// 可选 <c>&lt;slug&gt;.forecast.json</c> v1 只读注解。不进入 <see cref="TimelineScheduleHash"/>，
/// 不作为时间轴候选；缺失按旧轴运行，错误/失配/歧义整份隔离。
/// </summary>
public sealed class EncounterForecastAnnotation
{
    internal EncounterForecastAnnotation(
        string dutyKey,
        string encounterId,
        string encounterHash,
        string? strategyId,
        long contentRevision,
        IReadOnlyList<ForecastAnnotationCoverage> coverage,
        IReadOnlyList<ForecastAnnotationWindow> windows,
        ForecastCastProfile? liveCasts)
    {
        DutyKey = dutyKey;
        EncounterId = encounterId;
        EncounterHash = encounterHash;
        StrategyId = strategyId;
        ContentRevision = contentRevision;
        Coverage = coverage;
        Windows = windows;
        LiveCasts = liveCasts;
    }

    /// <summary>注解绑定的稳定副本键。</summary>
    public string DutyKey { get; }

    /// <summary>注解绑定的副本轴 ID。</summary>
    public string EncounterId { get; }

    /// <summary>注解绑定的副本轴哈希（<see cref="TimelineScheduleHash.Of"/>；不改变该哈希）。</summary>
    public string EncounterHash { get; }

    /// <summary>可选攻略 ID；为 null 表示适用于任意攻略。</summary>
    public string? StrategyId { get; }

    /// <summary>独立内容修订号（由文件内容稳定散列得出，与帧/代次无关）。</summary>
    public long ContentRevision { get; }

    /// <summary>覆盖声明列表。</summary>
    public IReadOnlyList<ForecastAnnotationCoverage> Coverage { get; }

    /// <summary>预测窗口列表。</summary>
    public IReadOnlyList<ForecastAnnotationWindow> Windows { get; }

    /// <summary>Optional script-bound live cast rules, independent of phase tracking.</summary>
    public ForecastCastProfile? LiveCasts { get; }

    /// <summary>当前攻略是否适用；未声明 <see cref="StrategyId"/> 时恒适用。</summary>
    public bool AppliesToStrategy(string? strategyId)
        => StrategyId is null || string.Equals(StrategyId, strategyId, StringComparison.Ordinal);
}

/// <summary>
/// forecast v1 文档解析与绑定校验（宿主加载器与离线 Validator 共用同一口径）。
/// 顶层仅 schemaVersion=1、dutyKey、encounterId、encounterHash、coverage[]、windows[]、可选 strategyId；
/// 未知版本/字段整份拒绝。
/// </summary>
public static class EncounterForecastDocument
{
    /// <summary>当前唯一支持的 schemaVersion。</summary>
    public const int SchemaVersion = 1;

    private static readonly HashSet<string> TopLevelFields = new(StringComparer.Ordinal)
    {
        "schemaVersion", "dutyKey", "encounterId", "encounterHash", "coverage", "windows", "strategyId", "liveCasts"
    };

    private static readonly HashSet<string> CommonWindowFields = new(StringComparer.Ordinal)
    {
        "id", "phaseId", "kind", "slots", "startMs", "endMs"
    };

    /// <summary>纯结构解析：不依赖副本轴；任何结构/未知字段/范围错误整份拒绝并返回问题列表。</summary>
    public static bool TryParse(
        string json,
        out EncounterForecastAnnotation? annotation,
        out IReadOnlyList<ForecastAnnotationIssue> issues,
        string? source = null)
    {
        annotation = null;
        var problems = new List<ForecastAnnotationIssue>();
        var origin = string.IsNullOrEmpty(source) ? "forecast" : source;
        if (string.IsNullOrWhiteSpace(json))
        {
            problems.Add(new("FORECAST-EMPTY", $"{origin}: document is empty."));
            issues = problems;
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            problems.Add(new("FORECAST-JSON", $"{origin}: invalid JSON: {ex.Message}"));
            issues = problems;
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                problems.Add(new("FORECAST-SCHEMA", $"{origin}: top-level JSON must be an object."));
                issues = problems;
                return false;
            }

            foreach (var property in root.EnumerateObject())
            {
                if (!TopLevelFields.Contains(property.Name))
                    problems.Add(new("FORECAST-UNKNOWN-FIELD", $"{origin}: unknown top-level field '{property.Name}'."));
            }

            if (!root.TryGetProperty("schemaVersion", out var versionElement) || versionElement.ValueKind != JsonValueKind.Number || !versionElement.TryGetInt32(out var version))
            {
                problems.Add(new("FORECAST-SCHEMA", $"{origin}: missing or invalid schemaVersion."));
                issues = problems;
                return false;
            }
            if (version != SchemaVersion)
            {
                problems.Add(new("FORECAST-UNKNOWN-VERSION", $"{origin}: unsupported schemaVersion {version}; only {SchemaVersion} is accepted."));
                issues = problems;
                return false;
            }

            var dutyKey = ReadNonEmptyString(root, "dutyKey", origin, problems, required: true);
            var encounterId = ReadNonEmptyString(root, "encounterId", origin, problems, required: true);
            var encounterHash = ReadNonEmptyString(root, "encounterHash", origin, problems, required: true);
            var strategyId = ReadNonEmptyString(root, "strategyId", origin, problems, required: false);

            var liveCasts = ForecastCastProfile.Parse(root, origin, problems);
        var coverage = new List<ForecastAnnotationCoverage>();
            if (!root.TryGetProperty("coverage", out var coverageElement) || coverageElement.ValueKind != JsonValueKind.Array)
            {
                problems.Add(new("FORECAST-SCHEMA", $"{origin}: 'coverage' must be an array."));
            }
            else
            {
                var index = 0;
                foreach (var item in coverageElement.EnumerateArray())
                {
                    ParseCoverage(item, index++, origin, problems, coverage);
                }
            }

            var windows = new List<ForecastAnnotationWindow>();
            var duplicateIds = new HashSet<string>(StringComparer.Ordinal);
            if (!root.TryGetProperty("windows", out var windowsElement) || windowsElement.ValueKind != JsonValueKind.Array)
            {
                problems.Add(new("FORECAST-SCHEMA", $"{origin}: 'windows' must be an array."));
            }
            else
            {
                var index = 0;
                foreach (var item in windowsElement.EnumerateArray())
                {
                    ParseWindow(item, index++, origin, problems, duplicateIds, windows);
                }
            }

            if (problems.Count > 0 || dutyKey is null || encounterId is null || encounterHash is null)
            {
                issues = problems;
                return false;
            }

            var revision = ContentRevisionOf(json);
            annotation = new EncounterForecastAnnotation(
                dutyKey,
                encounterId,
                encounterHash,
                strategyId,
                revision,
                Array.AsReadOnly(coverage.ToArray()),
                Array.AsReadOnly(windows.ToArray()), liveCasts);
            issues = problems;
            return true;
        }
    }

    /// <summary>
    /// 绑定校验：dutyKey 映射、encounterId、encounterHash、阶段声明与攻略适用性。
    /// 哈希/身份/阶段失配返回 error；strategyId 不匹配返回非错误但不适用（<paramref name="applicable"/> 为 false）。
    /// </summary>
    public static IReadOnlyList<ForecastAnnotationIssue> Bind(
        EncounterForecastAnnotation annotation,
        string expectedDutyKey,
        string expectedEncounterId,
        string expectedEncounterHash,
        TimelineSchedule? schedule,
        string? strategyId,
        out bool applicable)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        var problems = new List<ForecastAnnotationIssue>();
        applicable = true;

        if (!string.Equals(annotation.DutyKey, expectedDutyKey, StringComparison.Ordinal))
            problems.Add(new("FORECAST-DUTY-MISMATCH", $"dutyKey '{annotation.DutyKey}' does not map to selected duty '{expectedDutyKey}'."));
        if (!string.Equals(annotation.EncounterId, expectedEncounterId, StringComparison.Ordinal))
            problems.Add(new("FORECAST-ENCOUNTER-MISMATCH", $"encounterId '{annotation.EncounterId}' does not match selected encounter '{expectedEncounterId}'."));
        if (!string.Equals(annotation.EncounterHash, expectedEncounterHash, StringComparison.Ordinal))
            problems.Add(new("FORECAST-HASH-MISMATCH", $"encounterHash '{annotation.EncounterHash}' does not match selected encounter hash '{expectedEncounterHash}'."));

        if (schedule is not null)
        {
            var phases = schedule.PhaseGraph?.Phases;
            if (phases is null || phases.Count == 0)
            {
                if (annotation.Coverage.Count > 0 || annotation.Windows.Count > 0)
                    problems.Add(new("FORECAST-UNKNOWN-PHASE", "encounter schedule declares no phase graph; forecast phase references cannot be bound."));
            }
            else
            {
                var declared = new HashSet<string>(StringComparer.Ordinal);
                for (var index = 0; index < phases.Count; index++)
                    declared.Add(phases[index].Id);
                for (var index = 0; index < annotation.Coverage.Count; index++)
                {
                    var phaseId = annotation.Coverage[index].PhaseId;
                    if (!declared.Contains(phaseId))
                        problems.Add(new("FORECAST-UNKNOWN-PHASE", $"coverage[{index}] references undeclared phase '{phaseId}'."));
                }

                for (var index = 0; index < annotation.Windows.Count; index++)
                {
                    var phaseId = annotation.Windows[index].PhaseId;
                    if (!declared.Contains(phaseId))
                        problems.Add(new("FORECAST-UNKNOWN-PHASE", $"windows[{index}] references undeclared phase '{phaseId}'."));
                }
            }
        }

        if (!annotation.AppliesToStrategy(strategyId))
        {
            applicable = false;
            problems.Add(new("FORECAST-STRATEGY-MISMATCH", $"strategyId '{annotation.StrategyId}' does not match selected strategy '{strategyId ?? "<none>"}'; annotation not applicable.", IsError: false));
        }

        return problems;
    }

    private static void ParseCoverage(
        JsonElement item,
        int index,
        string origin,
        List<ForecastAnnotationIssue> problems,
        List<ForecastAnnotationCoverage> output)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            problems.Add(new("FORECAST-SCHEMA", $"{origin}: coverage[{index}] must be an object."));
            return;
        }

        foreach (var property in item.EnumerateObject())
        {
            if (!CommonWindowFields.Contains(property.Name))
                problems.Add(new("FORECAST-UNKNOWN-FIELD", $"{origin}: coverage[{index}] has unknown field '{property.Name}'."));
        }

        if (!TryKind(item, "kind", $"{origin}: coverage[{index}]", problems, out var kind))
            return;
        var phaseId = ReadNonEmptyString(item, "phaseId", $"{origin}: coverage[{index}]", problems, required: true);
        var slots = ReadSlots(item, $"{origin}: coverage[{index}]", problems);
        var startMs = ReadNonNegativeLong(item, "startMs", $"{origin}: coverage[{index}]", problems);
        var endMs = ReadNonNegativeLong(item, "endMs", $"{origin}: coverage[{index}]", problems);
        if (startMs is null || endMs is null || phaseId is null || slots is null)
            return;
        if (startMs.Value >= endMs.Value)
        {
            problems.Add(new("FORECAST-RANGE", $"{origin}: coverage[{index}] requires startMs < endMs."));
            return;
        }

        output.Add(new ForecastAnnotationCoverage(kind, phaseId, slots.Value, startMs.Value, endMs.Value));
    }

    private static void ParseWindow(
        JsonElement item,
        int index,
        string origin,
        List<ForecastAnnotationIssue> problems,
        HashSet<string> duplicateIds,
        List<ForecastAnnotationWindow> output)
    {
        var prefix = $"{origin}: windows[{index}]";
        if (item.ValueKind != JsonValueKind.Object)
        {
            problems.Add(new("FORECAST-SCHEMA", $"{prefix} must be an object."));
            return;
        }

        if (!TryKind(item, "kind", prefix, problems, out var kind, allowDamage: true))
            return;

        var allowed = new HashSet<string>(CommonWindowFields, StringComparer.Ordinal);
        switch (kind)
        {
            case ForecastWindowKind.Move:
                allowed.Add("deadlineMs");
                allowed.Add("distanceYalms");
                allowed.Add("continuous");
                break;
            case ForecastWindowKind.Disengage:
                allowed.Add("minRangeYalms");
                allowed.Add("maxRangeYalms");
                allowed.Add("targetKey");
                break;
            case ForecastWindowKind.Station:
                allowed.Add("anchorKey");
                break;
        }

        foreach (var property in item.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
                problems.Add(new("FORECAST-UNKNOWN-FIELD", $"{prefix} has unknown field '{property.Name}' for kind '{KindName(kind)}'."));
        }

        var id = ReadNonEmptyString(item, "id", prefix, problems, required: true);
        var phaseId = ReadNonEmptyString(item, "phaseId", prefix, problems, required: true);
        var slots = ReadSlots(item, prefix, problems);
        var startMs = ReadNonNegativeLong(item, "startMs", prefix, problems);
        var endMs = ReadNonNegativeLong(item, "endMs", prefix, problems);
        if (id is null || phaseId is null || slots is null || startMs is null || endMs is null)
            return;
        if (startMs.Value >= endMs.Value)
        {
            problems.Add(new("FORECAST-RANGE", $"{prefix} requires startMs < endMs."));
            return;
        }

        if (!duplicateIds.Add(phaseId + "\u0000" + id))
            problems.Add(new("FORECAST-DUPLICATE-ID", $"{prefix} duplicates window id '{id}' within phase '{phaseId}'."));

        long deadlineMs = startMs.Value;
        float distanceYalms = 0f, minRangeYalms = 0f, maxRangeYalms = 0f;
        var continuous = false;
        string? targetKey = null;
        string? anchorKey = null;
        switch (kind)
        {
            case ForecastWindowKind.Move:
            {
                var deadline = ReadNonNegativeLong(item, "deadlineMs", prefix, problems);
                var distance = ReadNonNegativeFloat(item, "distanceYalms", prefix, problems);
                if (deadline is null || distance is null)
                    return;
                if (deadline.Value < startMs.Value || deadline.Value >= endMs.Value)
                {
                    problems.Add(new("FORECAST-RANGE", $"{prefix} requires startMs <= deadlineMs < endMs."));
                    return;
                }
                if (!TryReadBool(item, "continuous", prefix, problems, out continuous))
                    return;
                deadlineMs = deadline.Value;
                distanceYalms = distance.Value;
                break;
            }
            case ForecastWindowKind.Disengage:
            {
                var minRange = ReadNonNegativeFloat(item, "minRangeYalms", prefix, problems);
                var maxRange = ReadNonNegativeFloat(item, "maxRangeYalms", prefix, problems);
                targetKey = ReadNonEmptyString(item, "targetKey", prefix, problems, required: true);
                if (minRange is null || maxRange is null || targetKey is null)
                    return;
                if (minRange.Value > maxRange.Value)
                {
                    problems.Add(new("FORECAST-RANGE", $"{prefix} requires minRangeYalms <= maxRangeYalms."));
                    return;
                }
                minRangeYalms = minRange.Value;
                maxRangeYalms = maxRange.Value;
                break;
            }
            case ForecastWindowKind.Station:
            {
                anchorKey = ReadNonEmptyString(item, "anchorKey", prefix, problems, required: true);
                if (anchorKey is null)
                    return;
                break;
            }
        }

        output.Add(new ForecastAnnotationWindow(
            kind,
            id,
            phaseId,
            slots.Value,
            startMs.Value,
            endMs.Value,
            deadlineMs,
            distanceYalms,
            continuous,
            minRangeYalms,
            maxRangeYalms,
            targetKey,
            anchorKey));
    }

    private static bool TryKind(JsonElement item, string name, string prefix, List<ForecastAnnotationIssue> problems, out ForecastWindowKind kind, bool allowDamage = false)
    {
        kind = default;
        if (!item.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            problems.Add(new("FORECAST-SCHEMA", $"{prefix} requires string field '{name}'."));
            return false;
        }

        switch (element.GetString())
        {
            case "damage" when allowDamage:
                kind = ForecastWindowKind.Damage;
                return true;
            case "move":
                kind = ForecastWindowKind.Move;
                return true;
            case "disengage":
                kind = ForecastWindowKind.Disengage;
                return true;
            case "station":
                kind = ForecastWindowKind.Station;
                return true;
            default:
                problems.Add(new("FORECAST-RANGE", $"{prefix} has unsupported kind '{element.GetString()}'."));
                return false;
        }
    }

    private static string KindName(ForecastWindowKind kind) => kind switch
    {
        ForecastWindowKind.Damage => "damage",
        ForecastWindowKind.Move => "move",
        ForecastWindowKind.Disengage => "disengage",
        ForecastWindowKind.Station => "station",
        _ => "unknown"
    };

    private static string? ReadNonEmptyString(JsonElement parent, string name, string prefix, List<ForecastAnnotationIssue> problems, bool required)
    {
        if (!parent.TryGetProperty(name, out var element))
        {
            if (required)
                problems.Add(new("FORECAST-SCHEMA", $"{prefix}: missing required string field '{name}'."));
            return null;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            problems.Add(new("FORECAST-SCHEMA", $"{prefix}: field '{name}' must be a string."));
            return null;
        }

        var value = element.GetString();
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required)
                problems.Add(new("FORECAST-SCHEMA", $"{prefix}: field '{name}' must be non-empty."));
            return null;
        }

        return value;
    }

    private static PartyPositionMask? ReadSlots(JsonElement parent, string prefix, List<ForecastAnnotationIssue> problems)
    {
        if (!parent.TryGetProperty("slots", out var element) || element.ValueKind != JsonValueKind.Array)
        {
            problems.Add(new("FORECAST-SCHEMA", $"{prefix}: 'slots' must be an array."));
            return null;
        }

        var mask = PartyPositionMask.None;
        var count = 0;
        foreach (var slotElement in element.EnumerateArray())
        {
            count++;
            if (slotElement.ValueKind != JsonValueKind.String)
            {
                problems.Add(new("FORECAST-INVALID-SLOT", $"{prefix}: slots entries must be strings."));
                return null;
            }

            var text = slotElement.GetString();
            if (string.Equals(text, "*", StringComparison.Ordinal))
            {
                mask = PartyPositionMask.All;
                continue;
            }

            if (!PartyPositionExtensions.TryParse(text.AsSpan(), out var position) || position == PartyPosition.None)
            {
                problems.Add(new("FORECAST-INVALID-SLOT", $"{prefix}: unknown slot '{text}'."));
                return null;
            }

            mask |= position.ToMask();
        }

        if (count == 0 || mask == PartyPositionMask.None)
        {
            problems.Add(new("FORECAST-INVALID-SLOT", $"{prefix}: 'slots' must be non-empty."));
            return null;
        }

        return mask;
    }

    private static long? ReadNonNegativeLong(JsonElement parent, string name, string prefix, List<ForecastAnnotationIssue> problems)
    {
        if (!parent.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out var value))
        {
            problems.Add(new("FORECAST-RANGE", $"{prefix}: field '{name}' must be an integer millisecond value."));
            return null;
        }

        if (value < 0)
        {
            problems.Add(new("FORECAST-RANGE", $"{prefix}: field '{name}' must be non-negative."));
            return null;
        }

        return value;
    }

    private static float? ReadNonNegativeFloat(JsonElement parent, string name, string prefix, List<ForecastAnnotationIssue> problems)
    {
        if (!parent.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out var value))
        {
            problems.Add(new("FORECAST-RANGE", $"{prefix}: field '{name}' must be a finite number."));
            return null;
        }

        if (!double.IsFinite(value) || value < 0 || value > float.MaxValue)
        {
            problems.Add(new("FORECAST-RANGE", $"{prefix}: field '{name}' must be finite and non-negative."));
            return null;
        }

        return (float)value;
    }

    private static bool TryReadBool(JsonElement parent, string name, string prefix, List<ForecastAnnotationIssue> problems, out bool value)
    {
        value = false;
        if (!parent.TryGetProperty(name, out var element) || element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            problems.Add(new("FORECAST-SCHEMA", $"{prefix}: field '{name}' must be a boolean."));
            return false;
        }

        value = element.GetBoolean();
        return true;
    }

    private static long ContentRevisionOf(string json)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        var value = BitConverter.ToInt64(bytes, 0);
        return value == long.MinValue ? 0 : Math.Abs(value);
    }
}
