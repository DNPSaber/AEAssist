using System.Globalization;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Scripting;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>L1 校验解析出的上下文，供后续 L2/L3/L4/L5 复用（含共享脚本编译与计划提取结果）。</summary>
public sealed record ParsedValidationContext(
    TimelineSchedule? Schedule,
    JsonElement? EncounterRoot,
    JsonElement? JobRoot,
    string? EncounterId,
    string? AcrId)
{
    /// <summary>职业清单中声明的相对脚本路径集合。</summary>
    public IReadOnlyList<string> ScriptPaths { get; init; } = [];

    /// <summary>可选内存脚本覆盖项（供 Studio 未保存草稿校验与部署前暂存使用）。</summary>
    public IReadOnlyList<(string RelativePath, string Content)>? ScriptOverrides { get; init; }

    /// <summary>已完成路径与存在性校验的脚本源码集合。</summary>
    public IReadOnlyList<TimelineScriptSource> ResolvedScriptSources { get; init; } = [];

    /// <summary>共享编译后的脚本实例（可由 Runner 统一释放）。</summary>
    public CompiledTimelineScript? CompiledScript { get; init; }

    /// <summary>确定性提取出的阶段感知职业时间轴计划。</summary>
    public TimelineCompiledJobPlan? JobPlan { get; init; }

    /// <summary>从职业时间轴脚本中静态提取的真北/身位引导调用计划。</summary>
    public TimelinePositionalScriptPlan? PositionalScriptPlan { get; init; }

    /// <summary>脚本编译、安全与形状分析诊断列表。</summary>
    public IReadOnlyList<TimelineScriptDiagnostic> ScriptCompileDiagnostics { get; init; } = [];

    /// <summary>计划提取与机制绑定诊断列表。</summary>
    public IReadOnlyList<TimelinePlanDiagnostic> PlanExtractionDiagnostics { get; init; } = [];

    /// <summary>是否已尝试编译脚本文本。</summary>
    public bool ScriptCompileAttempted { get; init; }

    /// <summary>脚本编译是否成功。</summary>
    public bool ScriptCompileSucceeded { get; init; }

    /// <summary>供 L4 复用的共享脚本磁盘缓存目录（避免重复 Roslyn 编译）。</summary>
    public string? SharedScriptCacheDir { get; init; }

    /// <summary>副本轴清单中声明的相对感知脚本路径集合。</summary>
    public IReadOnlyList<string> EncounterScriptPaths { get; init; } = [];

    /// <summary>已完成路径与存在性校验的副本感知脚本源码集合。</summary>
    public IReadOnlyList<TimelineScriptSource> ResolvedEncounterScriptSources { get; init; } = [];

    /// <summary>共享编译后的副本感知脚本实例（可由 Runner 统一释放）。</summary>
    public CompiledTimelineScript? CompiledEncounterScript { get; init; }

    /// <summary>确定性提取出的阶段感知副本感知计划。</summary>
    public TimelineCompiledEncounterPlan? EncounterPlan { get; init; }

    /// <summary>副本感知脚本编译与安全分析诊断列表。</summary>
    public IReadOnlyList<TimelineScriptDiagnostic> EncounterScriptCompileDiagnostics { get; init; } = [];

    /// <summary>副本感知计划提取诊断列表。</summary>
    public IReadOnlyList<TimelinePlanDiagnostic> EncounterPlanExtractionDiagnostics { get; init; } = [];

    /// <summary>是否已尝试编译副本感知脚本。</summary>
    public bool EncounterScriptCompileAttempted { get; init; }

    /// <summary>副本感知脚本编译是否成功。</summary>
    public bool EncounterScriptCompileSucceeded { get; init; }

    /// <summary>供 L4 复用的副本感知脚本共享缓存目录。</summary>
    public string? SharedEncounterScriptCacheDir { get; init; }
}

/// <summary>
/// L1 校验器（结构与指纹）：委托宿主 <see cref="TimelineDocumentValidator"/>、
/// <see cref="TimelineScheduleReader"/> 与 <see cref="TimelineScheduleHash"/>，校验 schema v4、
/// 顶层字段白名单、职业轴与副本轴之间的 <c>encounterHash</c> 指纹匹配，以及 <c>scripts[]</c> 路径与存在性。
/// </summary>
public static class TimelineL1Validator
{
    /// <summary>执行 L1 结构、指纹与脚本清单校验。</summary>
    public static (List<ValidationFinding> Findings, ParsedValidationContext Context) Validate(
        string? encounterJson,
        string? encounterOrigin,
        string? jobJson,
        string? jobOrigin,
        IReadOnlyList<(string RelativePath, string Content)>? scriptOverrides = null)
    {
        var findings = new List<ValidationFinding>();
        JsonElement? encRoot = null;
        JsonElement? jobRoot = null;
        TimelineSchedule? schedule = null;
        string? encounterId = null;
        string? acrId = null;
        var scriptPaths = new List<string>();
        var resolvedSources = new List<TimelineScriptSource>();
        var encScriptPaths = new List<string>();
        var resolvedEncSources = new List<TimelineScriptSource>();

        if (encounterJson is not null)
        {
            var origin = encounterOrigin ?? "<encounter>";
            try
            {
                using var doc = JsonDocument.Parse(encounterJson);
                encRoot = doc.RootElement.Clone();
                TimelineDocumentValidator.Validate(encRoot.Value, origin, requireAcrId: false);
                if (encRoot.Value.TryGetProperty("schedule", out var scheduleEl))
                    schedule = TimelineScheduleReader.Read(scheduleEl, origin);

                if (encRoot.Value.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String)
                    encounterId = idEl.GetString();

                if (encRoot.Value.TryGetProperty("scripts", out var encScriptsEl) && encScriptsEl.ValueKind == JsonValueKind.Array)
                {
                    ResolveScriptSources(
                        encScriptsEl,
                        encounterOrigin,
                        origin,
                        scriptOverrides,
                        encScriptPaths,
                        resolvedEncSources,
                        findings,
                        ".encounter.json");
                }
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                if (ex is FormatException
                    && encRoot is { ValueKind: JsonValueKind.Object } errRoot
                    && errRoot.TryGetProperty("scripts", out var errScriptsEl)
                    && errScriptsEl.ValueKind == JsonValueKind.Array)
                {
                    ResolveScriptSources(
                        errScriptsEl,
                        encounterOrigin,
                        origin,
                        scriptOverrides,
                        encScriptPaths,
                        resolvedEncSources,
                        findings,
                        ".encounter.json");
                }

                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    ValidationSeverity.Error,
                    "L1-ENCOUNTER-SCHEMA",
                    ex.Message,
                    origin));
            }
        }

        if (jobJson is not null)
        {
            var origin = jobOrigin ?? "<job>";
            try
            {
                using var doc = JsonDocument.Parse(jobJson);
                jobRoot = doc.RootElement.Clone();

                var root = jobRoot.Value;
                var docKind = root.TryGetProperty("kind", out var kindEl) && kindEl.ValueKind == JsonValueKind.String
                    ? kindEl.GetString()
                    : null;
                var isEncounterOnly = encounterJson is null && (docKind == "encounter"
                    || (docKind is null && !root.TryGetProperty("acrId", out _) && !root.TryGetProperty("scripts", out _) && root.TryGetProperty("schedule", out _)));

                TimelineDocumentValidator.Validate(
                    root,
                    origin,
                    requireAcrId: !isEncounterOnly,
                    encounterHasPhaseGraph: schedule is null ? null : schedule.PhaseGraph is not null);

                if (root.TryGetProperty("acrId", out var acrEl) && acrEl.ValueKind == JsonValueKind.String)
                    acrId = acrEl.GetString();

                if (schedule is null && root.TryGetProperty("schedule", out var inlineScheduleEl))
                {
                    var allowBurst = inlineScheduleEl.TryGetProperty("burstWindows", out _);
                    schedule = TimelineScheduleReader.Read(inlineScheduleEl, origin, allowBurstWindows: allowBurst);
                }

                if (encounterId is null && root.TryGetProperty("encounterId", out var jobEncEl) && jobEncEl.ValueKind == JsonValueKind.String)
                    encounterId = jobEncEl.GetString();

                if (encRoot is not null && schedule is not null)
                {
                    if (root.TryGetProperty("encounterId", out var refEncEl) && refEncEl.ValueKind == JsonValueKind.String
                        && encounterId is not null
                        && !string.Equals(refEncEl.GetString(), encounterId, StringComparison.Ordinal))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L1,
                            ValidationSeverity.Error,
                            "L1-ENCOUNTER-ID-MISMATCH",
                            $"Job encounterId '{refEncEl.GetString()}' does not match encounter id '{encounterId}'.",
                            origin,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["jobEncounterId"] = refEncEl.GetString() ?? string.Empty,
                                ["encounterId"] = encounterId,
                            }));
                    }

                    var actualHash = TimelineScheduleHash.Of(schedule);
                    var declaredHash = root.TryGetProperty("encounterHash", out var hashEl) && hashEl.ValueKind == JsonValueKind.String
                        ? hashEl.GetString()
                        : null;
                    if (!string.Equals(declaredHash, actualHash, StringComparison.Ordinal))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L1,
                            ValidationSeverity.Error,
                            "L1-ENCOUNTER-HASH-MISMATCH",
                            $"Encounter hash mismatch: expected '{actualHash}', actual '{declaredHash ?? "<missing>"}'.",
                            origin,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["expected"] = actualHash,
                                ["actual"] = declaredHash ?? "<missing>",
                            }));
                    }
                }

                if (isEncounterOnly && root.TryGetProperty("scripts", out var encInlineScriptsEl) && encInlineScriptsEl.ValueKind == JsonValueKind.Array)
                {
                    ResolveScriptSources(
                        encInlineScriptsEl,
                        jobOrigin,
                        origin,
                        scriptOverrides,
                        encScriptPaths,
                        resolvedEncSources,
                        findings,
                        ".encounter.json");
                }
                else if (!isEncounterOnly && root.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
                {
                    ResolveScriptSources(scriptsEl, jobOrigin, origin, scriptOverrides, scriptPaths, resolvedSources, findings, ".job.json");
                }
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    ValidationSeverity.Error,
                    "L1-JOB-SCHEMA",
                    ex.Message,
                    origin));
            }
        }

        if (schedule is not null)
        {
            var scheduleOrigin = encRoot is not null
                ? encounterOrigin ?? "<encounter>"
                : jobOrigin ?? "<encounter>";
            ValidatePositionalLocks(schedule, scheduleOrigin, findings);
            if (encRoot is not null)
                ValidateTargetFocusOverlap(schedule, scheduleOrigin, findings);
            ValidateForecastCompanion(schedule, encounterOrigin, encounterId, findings);
        }

        var context = new ParsedValidationContext(schedule, encRoot, jobRoot, encounterId, acrId)
        {
            ScriptPaths = scriptPaths,
            ScriptOverrides = scriptOverrides,
            ResolvedScriptSources = resolvedSources,
            EncounterScriptPaths = encScriptPaths,
            ResolvedEncounterScriptSources = resolvedEncSources,
        };

        return (findings, context);
    }

    /// <summary>
    /// 自动发现可选同目录同名 <c>&lt;slug&gt;.forecast.json</c> 并按 L1 口径校验：
    /// 格式/未知字段/范围/未知阶段或槽位/哈希失配/重复 ID 为 Error；合法 v4 无 forecast 不产生任何 finding。
    /// 不改变 <see cref="TimelineScheduleHash"/>，也不把注解当作轴候选。
    /// </summary>
    private static void ValidateForecastCompanion(
        TimelineSchedule schedule,
        string? encounterOrigin,
        string? encounterId,
        List<ValidationFinding> findings)
    {
        if (string.IsNullOrWhiteSpace(encounterOrigin) || !File.Exists(encounterOrigin))
            return;

        var directory = Path.GetDirectoryName(encounterOrigin);
        var fileName = Path.GetFileName(encounterOrigin);
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(fileName))
            return;
        string forecastPath;
        string slug;
        if (string.Equals(fileName, "encounter.json", StringComparison.OrdinalIgnoreCase))
        {
            slug = Studio.StudioPackLayout.InferEncounterIdFromPath(encounterOrigin);
            forecastPath = Path.Combine(directory, "forecast.json");
        }
        else
        {
            var slash = fileName.IndexOf(".encounter.json", StringComparison.OrdinalIgnoreCase);
            slug = slash > 0 ? fileName[..slash] : Path.GetFileNameWithoutExtension(fileName);
            if (slug.Length == 0)
                return;
            forecastPath = Path.Combine(directory, slug + ".forecast.json");
        }
        if (!File.Exists(forecastPath))
            return;

        string json;
        try
        {
            var info = new FileInfo(forecastPath);
            if (info.Length > 2 * 1024 * 1024)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    ValidationSeverity.Error,
                    "L1-FORECAST-READ",
                    $"forecast file exceeds size limit: '{forecastPath}'.",
                    forecastPath));
                return;
            }

            json = File.ReadAllText(forecastPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-FORECAST-READ",
                $"forecast file read failed: '{forecastPath}': {ex.Message}",
                forecastPath));
            return;
        }

        if (!EncounterForecastDocument.TryParse(json, out var annotation, out var parseIssues, forecastPath) || annotation is null)
        {
            foreach (var issue in parseIssues)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    issue.IsError ? ValidationSeverity.Error : ValidationSeverity.Warning,
                    "L1-" + issue.Code,
                    issue.Message,
                    forecastPath));
            }

            if (parseIssues.Count == 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    ValidationSeverity.Error,
                    "L1-FORECAST-SCHEMA",
                    "forecast annotation rejected without diagnostic detail.",
                    forecastPath));
            }

            return;
        }

        var expectedEncounterId = encounterId ?? slug;
        var expectedDutyKey = expectedEncounterId;
        var bindingIssues = EncounterForecastDocument.Bind(
            annotation,
            expectedDutyKey,
            expectedEncounterId,
            TimelineScheduleHash.Of(schedule),
            schedule,
            strategyId: null,
            out _);
        foreach (var issue in bindingIssues)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                issue.IsError ? ValidationSeverity.Error : ValidationSeverity.Warning,
                "L1-" + issue.Code,
                issue.Message,
                forecastPath,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["encounterId"] = expectedEncounterId,
                    ["encounterHash"] = TimelineScheduleHash.Of(schedule),
                }));
        }
    }

    /// <summary>
    /// 校验副本轴中的可选身位锁定窗口（顶层/阶段 <c>positionalLocks[]</c> 与事件级 <c>positionalLock</c>）：
    /// 核对 <c>offsetMs &gt;= 0</c>、<c>durationMs &gt; 0</c>、<c>requiredCharges in [1..2]</c>、合法 <c>mode</c> 与阶段引用存在性。
    /// </summary>
    internal static void ValidatePositionalLocks(
        TimelineSchedule schedule,
        string origin,
        List<ValidationFinding> findings)
    {
        HashSet<string>? phaseIds = null;
        if (schedule.PhaseGraph is { } graph)
        {
            phaseIds = new HashSet<string>(graph.Phases.Count, StringComparer.Ordinal);
            for (var i = 0; i < graph.Phases.Count; i++)
                phaseIds.Add(graph.Phases[i].Id);
        }

        for (var i = 0; i < schedule.PositionalLocks.Count; i++)
        {
            var posLock = schedule.PositionalLocks[i];
            ValidateLockEntry(
                posLock,
                label: string.Create(CultureInfo.InvariantCulture, $"schedule.positionalLocks[{i}]"),
                phaseIds,
                schedule.PhaseGraph is null ? schedule.LengthMs : null,
                origin,
                findings);
        }

        for (var i = 0; i < schedule.Events.Count; i++)
        {
            var ev = schedule.Events[i];
            if (ev.PositionalLock is { } evLock)
            {
                ValidateEventLockEntry(
                    ev.Id,
                    ev.OffsetMs,
                    evLock,
                    origin,
                    findings);
            }
        }

        if (schedule.PhaseGraph is { } pg)
        {
            for (var p = 0; p < pg.Phases.Count; p++)
            {
                var phase = pg.Phases[p];
                for (var i = 0; i < phase.PositionalLocks.Count; i++)
                {
                    var posLock = phase.PositionalLocks[i];
                    ValidateLockEntry(
                        posLock,
                        label: string.Create(CultureInfo.InvariantCulture, $"phase '{phase.Id}' positionalLocks[{i}]"),
                        phaseIds,
                        flatScheduleLengthMs: null,
                        origin,
                        findings);
                }

                for (var e = 0; e < phase.Events.Count; e++)
                {
                    var ev = phase.Events[e];
                    if (ev.PositionalLock is { } evLock)
                    {
                        ValidateEventLockEntry(
                            ev.Id,
                            ev.OffsetMs,
                            evLock,
                            origin,
                            findings);
                    }
                }
            }
        }
    }

    private static void ValidateLockEntry(
        TimelinePositionalLock posLock,
        string label,
        HashSet<string>? validPhaseIds,
        long? flatScheduleLengthMs,
        string origin,
        List<ValidationFinding> findings)
    {
        if (posLock.OffsetMs < 0)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-INVALID-POSITIONAL-LOCK",
                $"{label} has negative offsetMs {posLock.OffsetMs} (must be >= 0).",
                origin));
        }

        if (posLock.DurationMs <= 0)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-INVALID-POSITIONAL-LOCK",
                $"{label} at {posLock.OffsetMs}ms has non-positive durationMs {posLock.DurationMs} (must be > 0).",
                origin));
        }

        if (posLock.RequiredCharges < 1 || posLock.RequiredCharges > JobActionPositional.TrueNorthMaxCharges)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-INVALID-POSITIONAL-LOCK",
                $"{label} at {posLock.OffsetMs}ms has requiredCharges={posLock.RequiredCharges} (must be in [1..{JobActionPositional.TrueNorthMaxCharges}]).",
                origin,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["offsetMs"] = posLock.OffsetMs.ToString(CultureInfo.InvariantCulture),
                    ["requiredCharges"] = posLock.RequiredCharges.ToString(CultureInfo.InvariantCulture),
                }));
        }

        if (!Enum.IsDefined(posLock.Mode))
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-INVALID-POSITIONAL-LOCK",
                $"{label} at {posLock.OffsetMs}ms has invalid positional lock mode '{posLock.Mode}'.",
                origin));
        }

        if (posLock.PhaseId is not null && (validPhaseIds is null || !validPhaseIds.Contains(posLock.PhaseId)))
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-INVALID-POSITIONAL-LOCK",
                $"{label} at {posLock.OffsetMs}ms references unknown phaseId '{posLock.PhaseId}'.",
                origin,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["phaseId"] = posLock.PhaseId,
                }));
        }

        if (flatScheduleLengthMs is > 0 && posLock.OffsetMs >= flatScheduleLengthMs.Value)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Warning,
                "L1-POSITIONAL-LOCK-OUT-OF-RANGE",
                $"{label} starts at {posLock.OffsetMs}ms which is at or beyond schedule lengthMs={flatScheduleLengthMs.Value}.",
                origin));
        }
    }

    private static void ValidateEventLockEntry(
        string eventId,
        long offsetMs,
        TimelineEventPositionalLock evLock,
        string origin,
        List<ValidationFinding> findings)
    {
        if (evLock.DurationMs <= 0)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-INVALID-POSITIONAL-LOCK",
                $"Event '{eventId}' positionalLock has non-positive durationMs {evLock.DurationMs} (must be > 0).",
                origin,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["eventId"] = eventId }));
        }

        if (evLock.RequiredCharges < 1 || evLock.RequiredCharges > JobActionPositional.TrueNorthMaxCharges)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-INVALID-POSITIONAL-LOCK",
                $"Event '{eventId}' positionalLock at {offsetMs}ms has requiredCharges={evLock.RequiredCharges} (must be in [1..{JobActionPositional.TrueNorthMaxCharges}]).",
                origin,
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["eventId"] = eventId,
                    ["requiredCharges"] = evLock.RequiredCharges.ToString(CultureInfo.InvariantCulture),
                }));
        }

        if (!Enum.IsDefined(evLock.Mode))
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L1,
                ValidationSeverity.Error,
                "L1-INVALID-POSITIONAL-LOCK",
                $"Event '{eventId}' positionalLock has invalid mode '{evLock.Mode}'.",
                origin,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["eventId"] = eventId }));
        }
    }

    // 检测多小怪阶段中存在部分覆盖的 focus 目标与另一长周期 focus 目标共同重叠 aoe 目标，避免波次切换后长周期 focus 独占选敌权重。
    private static void ValidateTargetFocusOverlap(
        TimelineSchedule schedule,
        string origin,
        List<ValidationFinding> findings)
    {
        if (schedule.Targets.Count < 3)
            return;

        var focusTargets = new List<(TimelineTarget Target, IReadOnlyList<TimelineInterval> Intervals)>();
        var aoeTargets = new List<(TimelineTarget Target, IReadOnlyList<TimelineInterval> Intervals)>();

        foreach (var target in schedule.Targets)
        {
            var intervals = GetEffectiveTargetIntervals(target, schedule.LengthMs);
            if (intervals.Count == 0)
                continue;

            if (target.Role == TimelineTargetRole.Focus)
                focusTargets.Add((target, intervals));
            else if (target.Role == TimelineTargetRole.Aoe)
                aoeTargets.Add((target, intervals));
        }

        if (focusTargets.Count < 2 || aoeTargets.Count == 0)
            return;

        var reported = new HashSet<(string AoeId, string LongFocusId, string PartialFocusId)>();

        foreach (var (aoeTarget, aoeIntervals) in aoeTargets)
        {
            foreach (var aIv in aoeIntervals)
            {
                var overlappingFocus = new List<(TimelineTarget Target, TimelineInterval Interval)>();
                foreach (var (focusTarget, focusIntervals) in focusTargets)
                {
                    foreach (var fIv in focusIntervals)
                    {
                        if (fIv.StartMs < aIv.EndMs && fIv.EndMs > aIv.StartMs)
                            overlappingFocus.Add((focusTarget, fIv));
                    }
                }

                if (overlappingFocus.Count < 2)
                    continue;

                for (var p = 0; p < overlappingFocus.Count; p++)
                {
                    var partial = overlappingFocus[p];
                    var coversFull = partial.Interval.StartMs <= aIv.StartMs && partial.Interval.EndMs >= aIv.EndMs;
                    if (coversFull)
                        continue;

                    for (var l = 0; l < overlappingFocus.Count; l++)
                    {
                        if (l == p)
                            continue;
                        var longer = overlappingFocus[l];
                        if (string.Equals(longer.Target.Id, partial.Target.Id, StringComparison.Ordinal))
                            continue;

                        var extendsBefore = longer.Interval.StartMs < partial.Interval.StartMs && longer.Interval.StartMs < aIv.EndMs;
                        var extendsAfter = longer.Interval.EndMs > partial.Interval.EndMs && longer.Interval.EndMs > aIv.StartMs;
                        if (!extendsBefore && !extendsAfter)
                            continue;

                        if (!reported.Add((aoeTarget.Id, longer.Target.Id, partial.Target.Id)))
                            continue;

                        findings.Add(new ValidationFinding(
                            ValidationLevel.L1,
                            ValidationSeverity.Warning,
                            "L1-FOCUS-PARTIAL-ADD-OVERLAP",
                            $"Focus target '{longer.Target.Id}' overlaps aoe target '{aoeTarget.Id}' ({aIv.StartMs}..{aIv.EndMs}ms) while peer focus target '{partial.Target.Id}' ({partial.Interval.StartMs}..{partial.Interval.EndMs}ms) does not cover the full add window.",
                            origin,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["aoeTargetId"] = aoeTarget.Id,
                                ["focusTargetId"] = longer.Target.Id,
                                ["partialFocusTargetId"] = partial.Target.Id,
                            }));
                    }
                }
            }
        }
    }

    private static IReadOnlyList<TimelineInterval> GetEffectiveTargetIntervals(TimelineTarget target, long lengthMs)
    {
        if (target.Targetable.Count > 0)
            return target.Targetable.Where(static iv => iv.EndMs > iv.StartMs).ToArray();

        var end = Math.Min(target.DespawnMs ?? lengthMs, lengthMs);
        return end > target.SpawnMs ? [new TimelineInterval(target.SpawnMs, end)] : [];
    }

    private static void ResolveScriptSources(
        JsonElement scriptsEl,
        string? documentOrigin,
        string origin,
        IReadOnlyList<(string RelativePath, string Content)>? scriptOverrides,
        List<string> scriptPaths,
        List<TimelineScriptSource> resolvedSources,
        List<ValidationFinding> findings,
        string documentKindLabel)
    {
        var overrideMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (scriptOverrides is not null)
        {
            foreach (var (rel, content) in scriptOverrides)
            {
                if (TimelineDocumentValidator.TryValidateRelativeScriptPath(rel, out var cleanRel, out _))
                    overrideMap[cleanRel] = content ?? string.Empty;
            }
        }

        string? fullDocDir = null;
        string? docDirWithSep = null;
        if (!string.IsNullOrWhiteSpace(documentOrigin) && File.Exists(documentOrigin))
        {
            fullDocDir = Path.GetDirectoryName(Path.GetFullPath(documentOrigin));
            if (!string.IsNullOrEmpty(fullDocDir))
            {
                docDirWithSep = fullDocDir.EndsWith(Path.DirectorySeparatorChar)
                    ? fullDocDir
                    : fullDocDir + Path.DirectorySeparatorChar;
            }
        }

        foreach (var entry in scriptsEl.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || entry.GetString() is not { } rawPath)
                continue;

            if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(rawPath, out var normalized, out var reason))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    ValidationSeverity.Error,
                    "L1-INVALID-SCRIPT-PATH",
                    $"Invalid script path '{rawPath}': {reason}.",
                    origin,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["path"] = rawPath,
                        ["reason"] = reason,
                    }));
                continue;
            }

            scriptPaths.Add(normalized);

            if (overrideMap.TryGetValue(normalized, out var overrideContent))
            {
                var displayFullPath = fullDocDir is not null
                    ? Path.GetFullPath(Path.Combine(fullDocDir, normalized))
                    : normalized;
                resolvedSources.Add(new TimelineScriptSource(normalized, displayFullPath, overrideContent));
                continue;
            }

            if (fullDocDir is null || docDirWithSep is null)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    ValidationSeverity.Error,
                    "L1-SCRIPT-NOT-FOUND",
                    $"Referenced script '{normalized}' could not be resolved without an on-disk {documentKindLabel} or ScriptOverrides.",
                    origin,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = normalized }));
                continue;
            }

            var fullPath = Path.GetFullPath(Path.Combine(fullDocDir, normalized));
            if (!fullPath.StartsWith(docDirWithSep, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    ValidationSeverity.Error,
                    "L1-INVALID-SCRIPT-PATH",
                    $"Script path '{rawPath}' escapes timeline directory.",
                    origin,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["path"] = rawPath,
                        ["reason"] = "escapes timeline directory",
                    }));
                continue;
            }

            if (!File.Exists(fullPath))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L1,
                    ValidationSeverity.Error,
                    "L1-SCRIPT-NOT-FOUND",
                    $"Referenced script file '{normalized}' does not exist.",
                    fullPath,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = normalized }));
                continue;
            }

            resolvedSources.Add(new TimelineScriptSource(normalized, fullPath, File.ReadAllText(fullPath)));
        }
    }
}
