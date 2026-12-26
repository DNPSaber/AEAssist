using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.Timeline.Validator.Generation.Job;

/// <summary>源码位置信息（camelCase JSON 输出）。</summary>
public sealed record JobPlanSourceSpan(
    [property: JsonPropertyName("filePath")] string FilePath,
    [property: JsonPropertyName("startLine")] int StartLine,
    [property: JsonPropertyName("endLine")] int EndLine);

/// <summary>脚本文件及其声明的所属阶段。</summary>
public sealed record JobPlanScriptProjection(
    [property: JsonPropertyName("relativePath")] string RelativePath,
    [property: JsonPropertyName("scriptClassName")] string ScriptClassName,
    [property: JsonPropertyName("declaredPhases")] IReadOnlyList<string> DeclaredPhases);

/// <summary>声明的布尔标志投影。</summary>
public sealed record JobPlanFlagProjection(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("defaultValue")] bool DefaultValue,
    [property: JsonPropertyName("sourceSpan")] JobPlanSourceSpan SourceSpan);

/// <summary>声明的整数状态投影。</summary>
public sealed record JobPlanIntProjection(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("defaultValue")] long DefaultValue,
    [property: JsonPropertyName("sourceSpan")] JobPlanSourceSpan SourceSpan);

/// <summary>声明的用户可配策略选项投影。</summary>
public sealed record JobPlanOptionProjection(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("defaultValue")] string DefaultValue,
    [property: JsonPropertyName("allowedValues")] IReadOnlyList<string> AllowedValues,
    [property: JsonPropertyName("sourceSpan")] JobPlanSourceSpan SourceSpan,
    [property: JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null);

/// <summary>阶段爆发窗口投影（含阶段本地坐标与全局推算参考坐标）。</summary>
public sealed record JobPlanBurstWindowProjection(
    [property: JsonPropertyName("phaseId")] string PhaseId,
    [property: JsonPropertyName("startMs")] long StartMs,
    [property: JsonPropertyName("endMs")] long EndMs,
    [property: JsonPropertyName("nominalStartMs")] long NominalStartMs,
    [property: JsonPropertyName("nominalEndMs")] long NominalEndMs,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("sourceSpan")] JobPlanSourceSpan SourceSpan);

/// <summary>命令参数投影。</summary>
public sealed record JobPlanCommandArgProjection(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("value")] string? Value);

/// <summary>处理函数中静态提取的命令调用投影。</summary>
public sealed record JobPlanExtractedCommandProjection(
    [property: JsonPropertyName("commandName")] string CommandName,
    [property: JsonPropertyName("args")] IReadOnlyList<JobPlanCommandArgProjection> Args);

/// <summary>机制监听项（<c>OnMechanic</c>）投影。</summary>
public sealed record JobPlanMechanicWatchProjection(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("phaseId")] string PhaseId,
    [property: JsonPropertyName("eventId")] string? EventId,
    [property: JsonPropertyName("eventName")] string? EventName,
    [property: JsonPropertyName("actionId")] uint ActionId,
    [property: JsonPropertyName("kind")] string? Kind,
    [property: JsonPropertyName("damageType")] string? DamageType,
    [property: JsonPropertyName("severity")] string? Severity,
    [property: JsonPropertyName("skippable")] bool Skippable,
    [property: JsonPropertyName("anchor")] string Anchor,
    [property: JsonPropertyName("leadMs")] long LeadMs,
    [property: JsonPropertyName("eventOffsetMs")] long? EventOffsetMs,
    [property: JsonPropertyName("eventImpactMs")] long? EventImpactMs,
    [property: JsonPropertyName("triggerOffsetMs")] long? TriggerOffsetMs,
    [property: JsonPropertyName("windowMs")] long WindowMs,
    [property: JsonPropertyName("nominalPlotMs")] long? NominalPlotMs,
    [property: JsonPropertyName("note")] string? Note,
    [property: JsonPropertyName("actionKind")] string ActionKind,
    [property: JsonPropertyName("isConditional")] bool IsConditional,
    [property: JsonPropertyName("directCommand")] string? DirectCommand,
    [property: JsonPropertyName("directCommandArgs")] IReadOnlyList<JobPlanCommandArgProjection> DirectCommandArgs,
    [property: JsonPropertyName("confirmActionKey")] string? ConfirmActionKey,
    [property: JsonPropertyName("confirmTimeoutMs")] long? ConfirmTimeoutMs,
    [property: JsonPropertyName("confirmPhaseBound")] bool? ConfirmPhaseBound,
    [property: JsonPropertyName("mutationKey")] string? MutationKey,
    [property: JsonPropertyName("hotkeyKey")] string? HotkeyKey,
    [property: JsonPropertyName("holdBurstMaxDurationMs")] long? HoldBurstMaxDurationMs,
    [property: JsonPropertyName("holdBurstPhaseBound")] bool? HoldBurstPhaseBound,
    [property: JsonPropertyName("handlerMethodName")] string? HandlerMethodName,
    [property: JsonPropertyName("extractedCommands")] IReadOnlyList<JobPlanExtractedCommandProjection> ExtractedCommands,
    [property: JsonPropertyName("extractedMutations")] IReadOnlyList<string> ExtractedMutations,
    [property: JsonPropertyName("extractedHotkeys")] IReadOnlyList<string> ExtractedHotkeys,
    [property: JsonPropertyName("cooldownMs")] long? CooldownMs,
    [property: JsonPropertyName("displayName")] string DisplayName,
    [property: JsonPropertyName("sourceSpan")] JobPlanSourceSpan SourceSpan,
    [property: JsonPropertyName("handlerMethodSpan")] JobPlanSourceSpan? HandlerMethodSpan,
    [property: JsonPropertyName("eventNameI18n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? EventNameI18n = null,
    [property: JsonPropertyName("noteI18n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? NoteI18n = null,
    [property: JsonPropertyName("allowedPositions"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? AllowedPositions = null,
    [property: JsonPropertyName("retryUntilWindowEnd"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RetryUntilWindowEnd = false);

/// <summary>反应式监听的结构化触发参数（供前端多语言渲染触发摘要）。</summary>
public sealed record JobPlanReactiveTriggerParams
{
    [JsonPropertyName("phaseId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PhaseId { get; init; }

    [JsonPropertyName("offsetMs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? OffsetMs { get; init; }

    [JsonPropertyName("windowMs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? WindowMs { get; init; }

    [JsonPropertyName("statusId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? StatusId { get; init; }

    [JsonPropertyName("statusScope")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StatusScope { get; init; }

    [JsonPropertyName("minStacks")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MinStacks { get; init; }

    [JsonPropertyName("castActionId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? CastActionId { get; init; }

    [JsonPropertyName("castStage")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CastStage { get; init; }

    [JsonPropertyName("eventKind")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EventKind { get; init; }

    [JsonPropertyName("combatEventActionId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? CombatEventActionId { get; init; }

    [JsonPropertyName("actorDataId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? ActorDataId { get; init; }

    [JsonPropertyName("occurrence")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Occurrence { get; init; }
}

/// <summary>反应式监听项（<c>OnPhaseEnter</c>/<c>AtPhaseTime</c>/<c>OnCountdown</c>/<c>OnPullInit</c>/<c>OnStatusApplied</c>/<c>OnStatusRemoved</c>/<c>OnBossCast</c>/<c>OnCombatEvent</c>/<c>OnPhaseFrame</c>）投影。</summary>
public sealed record JobPlanReactiveWatchProjection(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("phaseId")] string PhaseId,
    [property: JsonPropertyName("offsetMs")] long OffsetMs,
    [property: JsonPropertyName("windowMs")] long WindowMs,
    [property: JsonPropertyName("triggerSummary")] string TriggerSummary,
    [property: JsonPropertyName("note")] string? Note,
    [property: JsonPropertyName("actionKind")] string ActionKind,
    [property: JsonPropertyName("isConditional")] bool IsConditional,
    [property: JsonPropertyName("directCommand")] string? DirectCommand,
    [property: JsonPropertyName("handlerMethodName")] string? HandlerMethodName,
    [property: JsonPropertyName("extractedCommands")] IReadOnlyList<JobPlanExtractedCommandProjection> ExtractedCommands,
    [property: JsonPropertyName("extractedMutations")] IReadOnlyList<string> ExtractedMutations,
    [property: JsonPropertyName("extractedHotkeys")] IReadOnlyList<string> ExtractedHotkeys,
    [property: JsonPropertyName("cooldownMs")] long? CooldownMs,
    [property: JsonPropertyName("sourceSpan")] JobPlanSourceSpan SourceSpan,
    [property: JsonPropertyName("handlerMethodSpan")] JobPlanSourceSpan? HandlerMethodSpan,
    [property: JsonPropertyName("noteI18n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? NoteI18n = null,
    [property: JsonPropertyName("triggerParams"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JobPlanReactiveTriggerParams? TriggerParams = null,
    [property: JsonPropertyName("allowedPositions"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? AllowedPositions = null,
    [property: JsonPropertyName("retryUntilWindowEnd"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RetryUntilWindowEnd = false);

/// <summary>未被任何机制监听覆盖的高危/致死/击退副本事件。</summary>
public sealed record JobPlanUncoveredEventProjection(
    [property: JsonPropertyName("eventId")] string EventId,
    [property: JsonPropertyName("phaseId")] string PhaseId,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("offsetMs")] long OffsetMs,
    [property: JsonPropertyName("impactAtMs")] long ImpactAtMs,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("damageType")] string DamageType,
    [property: JsonPropertyName("nameI18n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? NameI18n = null,
    [property: JsonPropertyName("actionId")] uint ActionId = 0);

/// <summary>
/// 从已编译职业脚本计划（<see cref="TimelineCompiledJobPlan"/>）投影出的可序列化只读计划模型，
/// 供 <c>parse-job</c> CLI、Timeline Studio 前端面板与 <see cref="TimelineInspector"/> 消费。
/// </summary>
public sealed record JobPlanProjection
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("encounterId")]
    public string EncounterId { get; init; } = string.Empty;

    [JsonPropertyName("encounterHash")]
    public string EncounterHash { get; init; } = string.Empty;

    [JsonPropertyName("acrId")]
    public string AcrId { get; init; } = string.Empty;

    [JsonPropertyName("scripts")]
    public IReadOnlyList<JobPlanScriptProjection> Scripts { get; init; } = [];

    [JsonPropertyName("flags")]
    public IReadOnlyList<JobPlanFlagProjection> Flags { get; init; } = [];

    [JsonPropertyName("ints")]
    public IReadOnlyList<JobPlanIntProjection> Ints { get; init; } = [];

    [JsonPropertyName("options")]
    public IReadOnlyList<JobPlanOptionProjection> Options { get; init; } = [];

    [JsonPropertyName("burstWindows")]
    public IReadOnlyList<JobPlanBurstWindowProjection> BurstWindows { get; init; } = [];

    [JsonPropertyName("mechanicWatches")]
    public IReadOnlyList<JobPlanMechanicWatchProjection> MechanicWatches { get; init; } = [];

    [JsonPropertyName("reactiveWatches")]
    public IReadOnlyList<JobPlanReactiveWatchProjection> ReactiveWatches { get; init; } = [];

    [JsonPropertyName("uncoveredEvents")]
    public IReadOnlyList<JobPlanUncoveredEventProjection> UncoveredEvents { get; init; } = [];

    [JsonPropertyName("positionalGuidance")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TimelinePositionalPlanSummary? PositionalGuidance { get; init; }
}

/// <summary><c>parse-job</c> 诊断条目投影。</summary>
public sealed record ParseJobDiagnosticProjection(
    [property: JsonPropertyName("level")] string Level,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("location")] string? Location,
    [property: JsonPropertyName("args"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? Args = null);

/// <summary><c>parse-job</c> CLI 响应载荷。</summary>
public sealed record ParseJobOutputDocument(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("projection")] JobPlanProjection? Projection,
    [property: JsonPropertyName("diagnostics")] IReadOnlyList<ParseJobDiagnosticProjection> Diagnostics);

/// <summary>将 <see cref="TimelineCompiledJobPlan"/> 投影为 <see cref="JobPlanProjection"/>。</summary>
public static class JobPlanProjector
{
    /// <summary>构建完整的 <see cref="JobPlanProjection"/>。</summary>
    public static JobPlanProjection Project(
        TimelineSchedule? schedule,
        TimelineCompiledJobPlan plan,
        AcrCapabilityManifest? manifest,
        JobProfileDocument? profile,
        CompiledTimelineScript? compiled = null,
        string? encounterId = null,
        string? encounterHash = null,
        string? acrId = null,
        TimelinePositionalScriptPlan? positionalPlan = null)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var resolvedHash = !string.IsNullOrWhiteSpace(encounterHash)
            ? encounterHash!
            : schedule is not null
                ? TimelineScheduleHash.Of(schedule)
                : string.Empty;

        var resolvedAcrId = !string.IsNullOrWhiteSpace(acrId)
            ? acrId!
            : manifest?.AcrId ?? profile?.AcrId ?? string.Empty;

        var phaseStarts = schedule?.PhaseGraph is { } graph
            ? JobTimelineGenerator.ComputeNominalPhaseStarts(graph, schedule.LengthMs)
            : null;

        var eventById = BuildEncounterEventLookup(schedule);
        var scripts = ProjectScripts(plan, compiled);

        var flags = plan.Flags
            .Select(static f => new JobPlanFlagProjection(
                f.Name,
                f.DefaultValue,
                ToSpan(f.SourceSpan)))
            .ToArray();

        var ints = plan.Ints
            .Select(static i => new JobPlanIntProjection(
                i.Name,
                i.DefaultValue,
                ToSpan(i.SourceSpan)))
            .ToArray();

        var options = plan.Options
            .Select(static o => new JobPlanOptionProjection(
                o.Key,
                o.Label,
                o.DefaultValue,
                o.AllowedValues,
                ToSpan(o.SourceSpan),
                o.Description))
            .ToArray();

        var burstWindows = new List<JobPlanBurstWindowProjection>(plan.PhaseBurstWindows.Count);
        foreach (var bw in plan.PhaseBurstWindows)
        {
            var baseStart = ResolvePhaseStart(phaseStarts, bw.PhaseId);
            burstWindows.Add(new JobPlanBurstWindowProjection(
                bw.PhaseId,
                bw.StartMs,
                bw.EndMs,
                baseStart + bw.StartMs,
                baseStart + bw.EndMs,
                bw.Mode == TimelineBurstMode.Forbidden ? "forbidden" : "allowed",
                ToSpan(bw.SourceSpan)));
        }

        var mechanicWatches = new List<JobPlanMechanicWatchProjection>();
        var reactiveWatches = new List<JobPlanReactiveWatchProjection>();
        var coveredEventIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var watch in plan.Watches)
        {
            var isConditional = watch.ActionKind is TimelineWatchActionKind.Run or TimelineWatchActionKind.Poll;
            var handlerName = watch.ActionCallback?.Method.Name ?? watch.PollingCallback?.Method.Name;
            var extractedCmds = ProjectExtractedCommands(watch.HandlerEffects);
            var extractedMuts = watch.HandlerEffects?.Mutations ?? [];
            var extractedHotkeys = watch.HandlerEffects?.Hotkeys ?? [];
            var cooldownMs = ResolveWatchCooldownMs(watch, extractedCmds, profile);

            if (watch.Kind == TimelineWatchKind.Mechanic)
            {
                TimelineEncounterEvent? matchedEvent = null;
                string? matchedEventPhase = null;
                if (watch.ResolvedEventId is { } resId && eventById.TryGetValue(resId, out var pair))
                {
                    matchedEvent = pair.Event;
                    matchedEventPhase = pair.PhaseId;
                    coveredEventIds.Add(resId);
                }

                var phaseId = watch.ResolvedPhaseId ?? matchedEventPhase ?? watch.PhaseId;
                var baseStart = ResolvePhaseStart(phaseStarts, phaseId);
                long? nominalPlotMs = watch.TriggerOffsetMs is { } trig
                    ? baseStart + trig
                    : watch.EventOffsetMs is { } evOff
                        ? baseStart + evOff
                        : null;

                var directArgs = watch.CommandArgs
                    .Select(static a => new JobPlanCommandArgProjection(
                        a.Name,
                        a.Value.Kind.ToString(),
                        FormatTimelineValue(a.Value)))
                    .ToArray();

                var actionId = matchedEvent?.ActionId ?? watch.RequestedActionId ?? 0u;
                var displayName = BuildDisplayName(watch, handlerName, extractedCmds);

                mechanicWatches.Add(new JobPlanMechanicWatchProjection(
                    watch.Index,
                    phaseId,
                    watch.ResolvedEventId ?? watch.RequestedEventId,
                    matchedEvent?.Name,
                    actionId,
                    matchedEvent?.Kind.ToString(),
                    matchedEvent?.DamageType.ToString(),
                    matchedEvent?.Severity.ToString(),
                    watch.ResolvedEventSkippable ?? matchedEvent?.Skippable ?? false,
                    watch.Anchor == TimelineAnchor.Impact ? "impact" : "start",
                    watch.LeadMs,
                    watch.EventOffsetMs ?? matchedEvent?.OffsetMs,
                    watch.EventImpactMs ?? matchedEvent?.ImpactAtMs,
                    watch.TriggerOffsetMs,
                    watch.WindowMs,
                    nominalPlotMs,
                    watch.Note,
                    watch.ActionKind.ToString(),
                    isConditional,
                    watch.CommandName,
                    directArgs,
                    watch.ConfirmActionKey,
                    watch.ConfirmActionKey is not null ? watch.ConfirmTimeoutMs : null,
                    watch.ConfirmActionKey is not null ? watch.ConfirmPhaseBound : null,
                    watch.MutationKey,
                    watch.HotkeyKey,
                    watch.ActionKind == TimelineWatchActionKind.HoldBurst ? watch.HoldBurstMaxDurationMs : null,
                    watch.ActionKind == TimelineWatchActionKind.HoldBurst ? watch.HoldBurstPhaseBound : null,
                    handlerName,
                    extractedCmds,
                    extractedMuts,
                    extractedHotkeys,
                    cooldownMs,
                    displayName,
                    ToSpan(watch.SourceSpan),
                    watch.HandlerMethodSpan is { } hs ? ToSpan(hs) : null,
                    matchedEvent?.NameI18n,
                    watch.NoteI18n,
                    watch.AllowedPositions == PartyPositionMask.All ? null : watch.AllowedPositions.ToShortCodes(),
                    watch.RetryUntilWindowEnd));
            }
            else
            {
                reactiveWatches.Add(new JobPlanReactiveWatchProjection(
                    watch.Index,
                    watch.Kind.ToString(),
                    watch.PhaseId,
                    watch.OffsetMs,
                    watch.WindowMs,
                    BuildReactiveTriggerSummary(watch),
                    watch.Note,
                    watch.ActionKind.ToString(),
                    isConditional,
                    watch.CommandName,
                    handlerName,
                    extractedCmds,
                    extractedMuts,
                    extractedHotkeys,
                    cooldownMs,
                    ToSpan(watch.SourceSpan),
                    watch.HandlerMethodSpan is { } hs ? ToSpan(hs) : null,
                    watch.NoteI18n,
                    BuildReactiveTriggerParams(watch),
                    watch.AllowedPositions == PartyPositionMask.All ? null : watch.AllowedPositions.ToShortCodes(),
                    watch.RetryUntilWindowEnd));
            }
        }

        var uncoveredEvents = CollectUncoveredEvents(schedule, coveredEventIds);
        var positionalGuidance = TimelinePositionalScriptAnalyzer.BuildSummary(schedule, positionalPlan);

        return new JobPlanProjection
        {
            SchemaVersion = 1,
            EncounterId = encounterId ?? string.Empty,
            EncounterHash = resolvedHash,
            AcrId = resolvedAcrId,
            Scripts = scripts,
            Flags = flags,
            Ints = ints,
            Options = options,
            BurstWindows = burstWindows,
            MechanicWatches = mechanicWatches,
            ReactiveWatches = reactiveWatches,
            UncoveredEvents = uncoveredEvents,
            PositionalGuidance = positionalGuidance,
        };
    }

    private static IReadOnlyList<JobPlanScriptProjection> ProjectScripts(
        TimelineCompiledJobPlan plan,
        CompiledTimelineScript? compiled)
    {
        var phasesByClass = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (compiled is not null)
        {
            for (var i = 0; i < compiled.Scripts.Count; i++)
            {
                var script = compiled.Scripts[i];
                var className = i < compiled.Metadata.ScriptClassNames.Count
                    ? compiled.Metadata.ScriptClassNames[i]
                    : script.GetType().FullName ?? $"Script{i}";
                var recorder = new PhaseOnlyRecorder();
                try
                {
                    script.Configure(recorder);
                }
                catch
                {
                }
                phasesByClass[className] = recorder.PhasesList.Distinct(StringComparer.Ordinal).ToArray();
            }
        }

        var result = new List<JobPlanScriptProjection>(plan.StaticMetadata.Classes.Count);
        foreach (var cm in plan.StaticMetadata.Classes)
        {
            var relPath = cm.PhasesSpan?.RelativePath
                ?? (cm.RegistrationSpans.Count > 0 ? cm.RegistrationSpans[0].RelativePath : null)
                ?? (cm.BurstWindowSpans.Count > 0 ? cm.BurstWindowSpans[0].RelativePath : null)
                ?? string.Empty;

            IReadOnlyList<string> declaredPhases;
            if (phasesByClass.TryGetValue(cm.ClassName, out var exact))
            {
                declaredPhases = exact;
            }
            else if (plan.StaticMetadata.Classes.Count == 1)
            {
                declaredPhases = plan.DeclaredPhases;
            }
            else
            {
                var inferred = new List<string>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var bw in plan.PhaseBurstWindows)
                {
                    if (string.Equals(bw.SourceSpan.RelativePath, relPath, StringComparison.OrdinalIgnoreCase)
                        && seen.Add(bw.PhaseId))
                    {
                        inferred.Add(bw.PhaseId);
                    }
                }
                foreach (var w in plan.Watches)
                {
                    if (string.Equals(w.ScriptClassName, cm.ClassName, StringComparison.Ordinal)
                        && seen.Add(w.PhaseId))
                    {
                        inferred.Add(w.PhaseId);
                    }
                }
                declaredPhases = inferred;
            }

            result.Add(new JobPlanScriptProjection(relPath, cm.ClassName, declaredPhases));
        }

        return result;
    }

    private static List<JobPlanUncoveredEventProjection> CollectUncoveredEvents(
        TimelineSchedule? schedule,
        HashSet<string> coveredEventIds)
    {
        var uncovered = new List<JobPlanUncoveredEventProjection>();
        if (schedule is null)
            return uncovered;

        void CheckEvent(TimelineEncounterEvent ev, string phaseId)
        {
            var isCritical = ev.Severity >= TimelineEventSeverity.High
                || ev.Kind == TimelineEncounterEventKind.Knockback;
            if (!isCritical || coveredEventIds.Contains(ev.Id))
                return;

            uncovered.Add(new JobPlanUncoveredEventProjection(
                ev.Id,
                phaseId,
                ev.Name,
                ev.OffsetMs,
                ev.ImpactAtMs,
                ev.Kind.ToString(),
                ev.Severity.ToString(),
                ev.DamageType.ToString(),
                ev.NameI18n,
                ev.ActionId));
        }

        foreach (var ev in schedule.Events)
            CheckEvent(ev, ev.PhaseId ?? "global");

        if (schedule.PhaseGraph is { } graph)
        {
            foreach (var phase in graph.Phases)
            {
                foreach (var ev in phase.Events)
                    CheckEvent(ev, ev.PhaseId ?? phase.Id);
            }
        }

        return uncovered;
    }

    private static long? ResolveWatchCooldownMs(
        TimelineCompiledWatch watch,
        IReadOnlyList<JobPlanExtractedCommandProjection> extractedCmds,
        JobProfileDocument? profile)
    {
        if (!string.IsNullOrWhiteSpace(watch.CommandName))
        {
            var cd = TimelineL3Validator.ResolveCooldownMs(watch.CommandName, profile);
            if (cd is > 0)
                return cd;
        }

        foreach (var cmd in extractedCmds)
        {
            var cd = TimelineL3Validator.ResolveCooldownMs(cmd.CommandName, profile);
            if (cd is > 0)
                return cd;
        }

        return null;
    }

    private static IReadOnlyList<JobPlanExtractedCommandProjection> ProjectExtractedCommands(ExtractedHandlerEffects? effects)
    {
        if (effects is null || effects.Commands.Count == 0)
            return [];

        var list = new List<JobPlanExtractedCommandProjection>(effects.Commands.Count);
        foreach (var cmd in effects.Commands)
        {
            var args = cmd.Args
                .Select(static a => new JobPlanCommandArgProjection(
                    a.Name,
                    a.Kind?.ToString() ?? "Unknown",
                    a.ConstantValueDisplay))
                .ToArray();
            list.Add(new JobPlanExtractedCommandProjection(cmd.CommandName, args));
        }

        return list;
    }

    private static string BuildDisplayName(
        TimelineCompiledWatch watch,
        string? handlerName,
        IReadOnlyList<JobPlanExtractedCommandProjection> extractedCmds)
    {
        if (!string.IsNullOrWhiteSpace(watch.ConfirmActionKey))
            return watch.ConfirmActionKey!;
        if (!string.IsNullOrWhiteSpace(watch.CommandName))
            return watch.CommandName!;
        if (!string.IsNullOrWhiteSpace(watch.MutationKey))
            return watch.MutationKey!;
        if (!string.IsNullOrWhiteSpace(watch.HotkeyKey))
            return watch.HotkeyKey!;
        if (watch.ActionKind == TimelineWatchActionKind.HoldBurst)
            return "HoldBurst";
        if (watch.ActionKind == TimelineWatchActionKind.ReleaseBurst)
            return "ReleaseBurst";
        if (!string.IsNullOrWhiteSpace(handlerName))
            return extractedCmds.Count > 0 ? $"{handlerName} -> {extractedCmds[0].CommandName}" : handlerName!;
        return !string.IsNullOrWhiteSpace(watch.Note) ? watch.Note! : watch.ActionKind.ToString();
    }

    private static JobPlanReactiveTriggerParams BuildReactiveTriggerParams(TimelineCompiledWatch watch) =>
        watch.Kind switch
        {
            TimelineWatchKind.PhaseEnter => new() { PhaseId = watch.PhaseId },
            TimelineWatchKind.PhaseTime => new() { PhaseId = watch.PhaseId, OffsetMs = watch.OffsetMs, WindowMs = watch.WindowMs },
            TimelineWatchKind.StatusApplied => new()
            {
                PhaseId = watch.PhaseId,
                StatusId = watch.StatusId,
                StatusScope = watch.StatusScope.ToString(),
                MinStacks = watch.MinStacks,
            },
            TimelineWatchKind.BossCast => new()
            {
                PhaseId = watch.PhaseId,
                CastActionId = watch.CastActionId,
                CastStage = watch.CastStage.ToString(),
                Occurrence = watch.Occurrence,
            },
            TimelineWatchKind.CombatEvent => new()
            {
                PhaseId = watch.PhaseId,
                EventKind = watch.EventKind.ToString(),
                CombatEventActionId = watch.CombatEventActionId,
                ActorDataId = watch.ActorDataId,
                Occurrence = watch.Occurrence,
            },
            TimelineWatchKind.PhaseFrame => new() { PhaseId = watch.PhaseId },
            TimelineWatchKind.Countdown => new() { PhaseId = watch.PhaseId, OffsetMs = watch.OffsetMs, WindowMs = watch.WindowMs },
            TimelineWatchKind.PullInit => new() { PhaseId = watch.PhaseId },
            TimelineWatchKind.StatusRemoved => new()
            {
                PhaseId = watch.PhaseId,
                StatusId = watch.StatusId,
                StatusScope = watch.StatusScope.ToString(),
            },
            _ => new() { PhaseId = watch.PhaseId },
        };

    private static string BuildReactiveTriggerSummary(TimelineCompiledWatch watch) =>
        watch.Kind switch
        {
            TimelineWatchKind.PhaseEnter => $"PhaseEnter({watch.PhaseId})",
            TimelineWatchKind.PhaseTime => string.Create(CultureInfo.InvariantCulture, $"AtPhaseTime({watch.PhaseId}, +{watch.OffsetMs}ms, {watch.WindowMs}ms)"),
            TimelineWatchKind.StatusApplied => string.Create(CultureInfo.InvariantCulture, $"OnStatusApplied({watch.PhaseId}, {watch.StatusId}, {watch.StatusScope}, >={watch.MinStacks}x)"),
            TimelineWatchKind.BossCast => string.Create(CultureInfo.InvariantCulture, $"OnBossCast({watch.PhaseId}, {watch.CastActionId}, {watch.CastStage}, #{watch.Occurrence})"),
            TimelineWatchKind.CombatEvent => string.Create(CultureInfo.InvariantCulture, $"OnCombatEvent({watch.PhaseId}, {watch.EventKind}, {watch.CombatEventActionId}, #{watch.Occurrence})"),
            TimelineWatchKind.PhaseFrame => $"OnPhaseFrame({watch.PhaseId})",
            TimelineWatchKind.Countdown => string.Create(CultureInfo.InvariantCulture, $"OnCountdown({watch.OffsetMs}ms, {watch.WindowMs}ms)"),
            TimelineWatchKind.PullInit => "OnPullInit()",
            TimelineWatchKind.StatusRemoved => string.Create(CultureInfo.InvariantCulture, $"OnStatusRemoved({(string.IsNullOrEmpty(watch.PhaseId) ? "*" : watch.PhaseId)}, {watch.StatusId}, {watch.StatusScope})"),
            _ => watch.Kind.ToString(),
        };

    private static long ResolvePhaseStart(Dictionary<string, long>? phaseStarts, string phaseId)
    {
        if (phaseStarts is null || string.IsNullOrWhiteSpace(phaseId) || phaseId == "*")
            return 0L;
        return phaseStarts.GetValueOrDefault(phaseId, 0L);
    }

    private static Dictionary<string, (TimelineEncounterEvent Event, string PhaseId)> BuildEncounterEventLookup(TimelineSchedule? schedule)
    {
        var map = new Dictionary<string, (TimelineEncounterEvent, string)>(StringComparer.Ordinal);
        if (schedule is null)
            return map;

        foreach (var ev in schedule.Events)
            map[ev.Id] = (ev, ev.PhaseId ?? "global");

        if (schedule.PhaseGraph is { } graph)
        {
            foreach (var phase in graph.Phases)
            {
                foreach (var ev in phase.Events)
                    map[ev.Id] = (ev, ev.PhaseId ?? phase.Id);
            }
        }

        return map;
    }

    private static JobPlanSourceSpan ToSpan(TimelineSourceSpan span)
        => new(span.RelativePath, span.StartLine, span.EndLine);

    private static string FormatTimelineValue(TimelineValue value) =>
        value.Kind switch
        {
            TimelineValueKind.Bool => value.Bool ? "true" : "false",
            TimelineValueKind.Int64 => value.Int64.ToString(CultureInfo.InvariantCulture),
            TimelineValueKind.FiniteDouble => value.FiniteDouble.ToString("G", CultureInfo.InvariantCulture),
            TimelineValueKind.DurationMs => string.Create(CultureInfo.InvariantCulture, $"{value.Int64}ms"),
            TimelineValueKind.Utf8String => value.Utf8String ?? string.Empty,
            _ => string.Empty,
        };

    private sealed class PhaseOnlyRecorder : ITimelineJobPlan
    {
        public List<string> PhasesList { get; } = [];
        private static readonly DummyBuilder Dummy = new();

        public ITimelineJobPlan Phases(params string[] phaseIds)
        {
            if (phaseIds is not null)
                PhasesList.AddRange(phaseIds);
            return this;
        }

        public ITimelineJobPlan DeclareFlag(string name, bool defaultValue = false) => this;
        public ITimelineJobPlan DeclareInt(string name, long defaultValue = 0) => this;
        public ITimelineJobPlan DeclareOption(string key, string label, string defaultValue, params string[] allowedValues) => this;
        public ITimelineJobPlan DeclareOption(string key, string label, string description, string defaultValue, string[] allowedValues) => this;
        public ITimelineJobPlan AllowBurstWindow(string phaseId, long startMs, long endMs) => this;
        public ITimelineJobPlan HoldBurstWindow(string phaseId, long startMs, long endMs) => this;
        public ITimelineWatchBuilder OnMechanic(string eventId, TimelineAnchor anchor = TimelineAnchor.Start, long leadMs = 0, long windowMs = 2000) => Dummy;
        public ITimelineWatchBuilder OnMechanic(string phaseId, string eventId, TimelineAnchor anchor = TimelineAnchor.Start, long leadMs = 0, long windowMs = 2000) => Dummy;
        public ITimelineWatchBuilder OnMechanic(string phaseId, uint actionId, int occurrence = 1, TimelineAnchor anchor = TimelineAnchor.Start, long leadMs = 0, long windowMs = 2000) => Dummy;
        public ITimelineWatchBuilder OnPhaseEnter(string phaseId) => Dummy;
        public ITimelineWatchBuilder AtPhaseTime(string phaseId, long offsetMs, long windowMs = 2000) => Dummy;
        public ITimelineWatchBuilder OnCountdown(long remainingMs, long windowMs = 500) => Dummy;
        public ITimelineWatchBuilder OnPullInit() => Dummy;
        public ITimelineWatchBuilder OnStatusApplied(string phaseId, uint statusId, TimelineStatusScope scope = TimelineStatusScope.Player, int minStacks = 1, long minRemainingMs = 0) => Dummy;
        public ITimelineWatchBuilder OnStatusRemoved(uint statusId, TimelineStatusScope scope = TimelineStatusScope.Player) => Dummy;
        public ITimelineWatchBuilder OnStatusRemoved(string phaseId, uint statusId, TimelineStatusScope scope = TimelineStatusScope.Player) => Dummy;
        public ITimelineWatchBuilder OnBossCast(string phaseId, uint actionId, TimelineCastStage stage = TimelineCastStage.Start, int occurrence = 0) => Dummy;
        public ITimelineWatchBuilder OnCombatEvent(string phaseId, CombatEventKind kind, uint actionId = 0, uint? actorDataId = null, int occurrence = 0) => Dummy;
        public ITimelineWatchBuilder OnPhaseFrame(string phaseId) => Dummy;

        private sealed class DummyBuilder : ITimelineWatchBuilder, ITimelineCommandConfirmBuilder
        {
            public ITimelineWatchBuilder Note(string text) => this;
            public ITimelineCommandConfirmBuilder UseCommand(string commandName) => this;
            public ITimelineCommandConfirmBuilder UseCommand(string commandName, string argName, TimelineValue argValue) => this;
            public ITimelineCommandConfirmBuilder UseCommand(string commandName, params (string Name, TimelineValue Value)[] args) => this;
            public void ApplyMutation(string mutationKey) { }
            public void UseHotkey(string hotkeyKey) { }
            public void HoldBurst(long maxDurationMs = 60_000, bool phaseBound = false) { }
            public void ReleaseBurst() { }
            public void Run(TimelineActionCallback handler) { }
            public void Poll(TimelinePollingCallback handler) { }
            public ITimelineCommandConfirmBuilder RetryUntilWindowEnd() => this;
            public void Confirm(string actionKey, long timeoutMs = 4000, bool phaseBound = true) { }
        }
    }
}

/// <summary><see cref="JobPlanProjection"/> 与 <see cref="ParseJobOutputDocument"/> JSON 序列化器。</summary>
public static class JobPlanProjectionSerializer
{
    /// <summary>共享 camelCase JSON 选项。</summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>序列化投影结果。</summary>
    public static string Serialize(JobPlanProjection projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        return JsonSerializer.Serialize(projection, JsonOptions);
    }

    /// <summary>序列化 <c>parse-job</c> 响应文档。</summary>
    public static string SerializeOutput(ParseJobOutputDocument output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return JsonSerializer.Serialize(output, JsonOptions);
    }
}
