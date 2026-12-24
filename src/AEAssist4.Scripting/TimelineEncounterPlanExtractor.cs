using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Scripting;

/// <summary>
/// 确定性副本感知脚本计划提取器：
/// 对 <see cref="CompiledTimelineScript"/> 中的每个 <see cref="ITimelineEncounterScript"/> 干跑 <c>Configure</c>
/// （不触发任何运行时回调），将录制条目与 <see cref="TimelineScriptStaticMetadata"/> 源码范围及传递副作用配对，
/// 校验阶段、变量/标志/整数声明（含 <c>done_</c> 保留前缀、允许值域与总状态容量上限）及直接/传递变量写入合法性。
/// </summary>
public static class TimelineEncounterPlanExtractor
{
    private const string ReservedDonePrefix = "done_";

    /// <summary>从已编译副本感知脚本提取并校验副本感知计划。</summary>
    public static TimelineEncounterPlanExtractionResult Extract(
        CompiledTimelineScript compiled,
        TimelineSchedule? schedule = null)
    {
        ArgumentNullException.ThrowIfNull(compiled);

        var diagnostics = new List<TimelinePlanDiagnostic>();
        var fallbackFile = compiled.Metadata.SourcePaths.Count > 0
            ? compiled.Metadata.SourcePaths[0]
            : "<script>";
        var fallbackSpan = new TimelineSourceSpan(fallbackFile, 1, 1);

        if (compiled.IsDisposed)
        {
            AddError(diagnostics, "TLEN001", "Compiled timeline script has been disposed.", fallbackSpan);
            return new TimelineEncounterPlanExtractionResult(false, null, diagnostics);
        }

        if (compiled.Kind != TimelineScriptKind.Encounter || compiled.EncounterScripts.Count == 0)
        {
            AddError(diagnostics, "TLEN001", "Compiled timeline script contains no ITimelineEncounterScript instances.", fallbackSpan);
            return new TimelineEncounterPlanExtractionResult(false, null, diagnostics);
        }

        var classMetaByName = new Dictionary<string, TimelineScriptClassStaticMetadata>(StringComparer.Ordinal);
        foreach (var cm in compiled.StaticMetadata.Classes)
            classMetaByName[cm.ClassName] = cm;

        var handlerMetaByKey = new Dictionary<string, TimelineHandlerStaticMetadata>(StringComparer.Ordinal);
        foreach (var hm in compiled.StaticMetadata.Handlers)
            handlerMetaByKey[hm.HandlerKey] = hm;

        var knownEncounterPhases = schedule?.PhaseGraph is { } graph
            ? graph.Phases.Select(static p => p.Id).ToHashSet(StringComparer.Ordinal)
            : null;

        var allDeclaredPhases = new List<string>();
        var allDeclaredPhaseSet = new HashSet<string>(StringComparer.Ordinal);
        var allVariables = new List<TimelineDeclaredVariable>();
        var allFlags = new List<TimelineDeclaredFlag>();
        var allInts = new List<TimelineDeclaredInt>();
        var allStateNames = new HashSet<string>(StringComparer.Ordinal);
        var allSensors = new List<TimelineCompiledEncounterSensor>();

        for (var scriptIdx = 0; scriptIdx < compiled.EncounterScripts.Count; scriptIdx++)
        {
            var script = compiled.EncounterScripts[scriptIdx];
            var className = scriptIdx < compiled.Metadata.ScriptClassNames.Count
                ? compiled.Metadata.ScriptClassNames[scriptIdx]
                : script.GetType().FullName ?? $"EncounterScript{scriptIdx}";

            classMetaByName.TryGetValue(className, out var classMeta);
            var builder = new RecordingEncounterPlanBuilder();

            try
            {
                script.Configure(builder);
            }
            catch (Exception ex)
            {
                var errSpan = classMeta?.PhasesSpan ?? fallbackSpan;
                AddError(diagnostics, "TLEN001", $"Encounter script '{className}'.Configure threw {ex.GetType().Name}: {ex.Message}", errSpan);
                continue;
            }

            // 1. 校验 Phases(...) 非空、无重复，并对照 schedule.PhaseGraph 验证。
            var scriptPhasesSpan = classMeta?.PhasesSpan ?? fallbackSpan;
            var scriptDeclaredPhases = new HashSet<string>(StringComparer.Ordinal);
            if (builder.PhasesList.Count == 0)
            {
                AddError(diagnostics, "TLEN002", $"Encounter script '{className}' must declare at least one phase via plan.Phases(...).", scriptPhasesSpan);
            }
            else
            {
                for (var p = 0; p < builder.PhasesList.Count; p++)
                {
                    var phaseId = builder.PhasesList[p];
                    if (string.IsNullOrWhiteSpace(phaseId))
                    {
                        AddError(diagnostics, "TLEN003", $"Encounter script '{className}' declared an empty phase ID in Phases(...).", scriptPhasesSpan);
                        continue;
                    }

                    if (!scriptDeclaredPhases.Add(phaseId))
                    {
                        AddError(diagnostics, "TLEN003", $"Encounter script '{className}' declared duplicate phase ID '{phaseId}' in Phases(...).", scriptPhasesSpan);
                        continue;
                    }

                    if (schedule is not null)
                    {
                        if (knownEncounterPhases is null)
                        {
                            if (phaseId is not ("*" or "global"))
                            {
                                AddError(
                                    diagnostics,
                                    "TLEN004",
                                    $"Phase '{phaseId}' is invalid when encounter schedule has no phaseGraph (only '*' or 'global' is allowed).",
                                    scriptPhasesSpan);
                            }
                        }
                        else if (phaseId != "*" && !knownEncounterPhases.Contains(phaseId))
                        {
                            AddError(
                                diagnostics,
                                "TLEN004",
                                $"Phase '{phaseId}' does not exist in companion encounter phaseGraph.",
                                scriptPhasesSpan);
                        }
                    }

                    if (allDeclaredPhaseSet.Add(phaseId))
                        allDeclaredPhases.Add(phaseId);
                }
            }

            var scriptAllowsWildcard = scriptDeclaredPhases.Contains("*");

            // 2. 收集与校验 DeclareVariable / DeclareFlag / DeclareInt（含 done_ 保留前缀、唯一性与值域去重合并）。
            var variableSpans = classMeta?.VariableDeclarationSpans;
            for (var v = 0; v < builder.VariablesList.Count; v++)
            {
                var (name, defaultValue, rawAllowedValues) = builder.VariablesList[v];
                var span = variableSpans is not null && v < variableSpans.Count
                    ? variableSpans[v]
                    : scriptPhasesSpan;

                if (string.IsNullOrWhiteSpace(name))
                {
                    AddError(diagnostics, "TLEN006", "Variable name must not be empty.", span);
                    continue;
                }

                if (name.StartsWith(ReservedDonePrefix, StringComparison.Ordinal))
                {
                    AddError(
                        diagnostics,
                        "TLEN006",
                        $"Variable name '{name}' uses reserved prefix '{ReservedDonePrefix}' belonging to EncounterPhaseTracker.",
                        span);
                    continue;
                }

                if (!allStateNames.Add(name))
                {
                    AddError(diagnostics, "TLEN006", $"Duplicate variable, flag, or int state name '{name}'.", span);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(defaultValue))
                {
                    AddError(diagnostics, "TLEN006", $"Variable '{name}' defaultValue must not be empty.", span);
                    continue;
                }

                var allowedList = new List<string> { defaultValue };
                var allowedSet = new HashSet<string>(StringComparer.Ordinal) { defaultValue };
                var invalidAllowedValue = false;
                for (var a = 0; a < rawAllowedValues.Length; a++)
                {
                    var candidate = rawAllowedValues[a];
                    if (string.IsNullOrWhiteSpace(candidate))
                    {
                        AddError(diagnostics, "TLEN006", $"Variable '{name}' contains an empty entry in allowedValues.", span);
                        invalidAllowedValue = true;
                        break;
                    }

                    if (allowedSet.Add(candidate))
                        allowedList.Add(candidate);
                }

                if (invalidAllowedValue)
                    continue;

                allVariables.Add(new TimelineDeclaredVariable(name, defaultValue, allowedList.ToArray(), span));
            }

            for (var f = 0; f < builder.FlagsList.Count; f++)
            {
                var (name, defaultVal) = builder.FlagsList[f];
                var span = classMeta is not null && f < classMeta.FlagDeclarationSpans.Count
                    ? classMeta.FlagDeclarationSpans[f]
                    : scriptPhasesSpan;

                if (string.IsNullOrWhiteSpace(name))
                {
                    AddError(diagnostics, "TLEN006", "Flag name must not be empty.", span);
                    continue;
                }

                if (!allStateNames.Add(name))
                {
                    AddError(diagnostics, "TLEN006", $"Duplicate variable, flag, or int state name '{name}'.", span);
                    continue;
                }

                allFlags.Add(new TimelineDeclaredFlag(name, defaultVal, span));
            }

            for (var n = 0; n < builder.IntsList.Count; n++)
            {
                var (name, defaultVal) = builder.IntsList[n];
                var span = classMeta is not null && n < classMeta.IntDeclarationSpans.Count
                    ? classMeta.IntDeclarationSpans[n]
                    : scriptPhasesSpan;

                if (string.IsNullOrWhiteSpace(name))
                {
                    AddError(diagnostics, "TLEN006", "Int state name must not be empty.", span);
                    continue;
                }

                if (!allStateNames.Add(name))
                {
                    AddError(diagnostics, "TLEN006", $"Duplicate variable, flag, or int state name '{name}'.", span);
                    continue;
                }

                allInts.Add(new TimelineDeclaredInt(name, defaultVal, span));
            }

            // 3. 校验、配对源码范围与副作用元数据。
            for (var s = 0; s < builder.SensorsList.Count; s++)
            {
                var recorded = builder.SensorsList[s];
                var sensorSpan = classMeta is not null && s < classMeta.RegistrationSpans.Count
                    ? classMeta.RegistrationSpans[s]
                    : scriptPhasesSpan;

                TimelineSourceSpan? handlerSpan = null;
                ExtractedHandlerEffects? handlerEffects = null;
                if (recorded.ActionKind == TimelineEncounterSensorActionKind.Observe && recorded.ObserveCallback?.Method is { } cbMethod)
                {
                    var handlerKey = BuildRuntimeHandlerKey(cbMethod);
                    if (handlerMetaByKey.TryGetValue(handlerKey, out var hMeta))
                    {
                        handlerSpan = hMeta.Span;
                        handlerEffects = hMeta.Effects;
                    }
                    else if (ReferenceEquals(cbMethod.DeclaringType?.Assembly, script.GetType().Assembly))
                    {
                        AddError(
                            diagnostics,
                            "TLEN007",
                            $"Sensor callback handler '{handlerKey}' could not be matched to static analysis metadata.",
                            sensorSpan);
                    }
                }

                if (!IsPhaseInDeclaredScope(recorded.PhaseId, scriptDeclaredPhases, scriptAllowsWildcard))
                {
                    AddError(
                        diagnostics,
                        "TLEN005",
                        $"Encounter sensor phase '{recorded.PhaseId}' is not declared in script '{className}' Phases(...).",
                        sensorSpan);
                }

                ValidateSensorParameters(recorded, sensorSpan, diagnostics);

                allSensors.Add(new TimelineCompiledEncounterSensor(
                    allSensors.Count,
                    className,
                    recorded.Kind,
                    recorded.PhaseId,
                    sensorSpan,
                    recorded.Note,
                    recorded.StatusId,
                    recorded.StatusScope,
                    recorded.MinStacks,
                    recorded.MinRemainingMs,
                    recorded.CastActionId,
                    recorded.CastStage,
                    recorded.Occurrence,
                    recorded.EventKind,
                    recorded.CombatEventActionId,
                    recorded.ActorDataId,
                    recorded.ActionKind,
                    recorded.VariableName,
                    recorded.VariableValue,
                    recorded.ObserveCallback,
                    handlerSpan,
                    handlerEffects)
                {
                    NoteI18n = recorded.NoteI18n,
                });
            }
        }

        // 4. 校验状态总容量上限（Variables + Flags + Ints <= 256）。
        var totalStateCount = allVariables.Count + allFlags.Count + allInts.Count;
        if (totalStateCount > TimelineCompiledEncounterPlan.MaxStateCapacity)
        {
            var capSpan = allVariables.Count > 0
                ? allVariables[^1].SourceSpan
                : allFlags.Count > 0
                    ? allFlags[^1].SourceSpan
                    : allInts.Count > 0
                        ? allInts[^1].SourceSpan
                        : fallbackSpan;
            AddError(
                diagnostics,
                "TLEN006",
                $"Total declared encounter state entries ({totalStateCount}) exceeds maximum capacity ({TimelineCompiledEncounterPlan.MaxStateCapacity}).",
                capSpan);
        }

        // 5. 校验所有直接 .SetVariable(...) 与回调传递副作用中的变量/标志/整数引用及允许值域。
        var declaredVariablesByName = new Dictionary<string, HashSet<string>>(allVariables.Count, StringComparer.Ordinal);
        foreach (var variable in allVariables)
            declaredVariablesByName[variable.Name] = variable.AllowedValues.ToHashSet(StringComparer.Ordinal);

        var declaredFlagNames = allFlags.Select(static f => f.Name).ToHashSet(StringComparer.Ordinal);
        var declaredIntNames = allInts.Select(static i => i.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var sensor in allSensors)
        {
            if (sensor.ActionKind == TimelineEncounterSensorActionKind.SetVariable)
            {
                ValidateVariableWrite(
                    sensor.VariableName,
                    sensor.VariableValue,
                    declaredVariablesByName,
                    sensor.SourceSpan,
                    diagnostics);
            }

            if (sensor.HandlerEffects is not { } fx)
                continue;

            var diagSpan = sensor.HandlerMethodSpan ?? sensor.SourceSpan;

            if (fx.VariablesRead is { } varsRead)
            {
                foreach (var vName in varsRead)
                {
                    if (!declaredVariablesByName.ContainsKey(vName))
                    {
                        AddError(
                            diagnostics,
                            "TLEN007",
                            $"Sensor handler reads undeclared variable '{vName}'. Call plan.DeclareVariable(\"{vName}\", ...) in Configure.",
                            diagSpan);
                    }
                }
            }

            if (fx.VariablesWritten is { } varsWritten)
            {
                foreach (var write in varsWritten)
                {
                    ValidateVariableWrite(
                        write.Name,
                        write.Value,
                        declaredVariablesByName,
                        diagSpan,
                        diagnostics);
                }
            }

            foreach (var f in fx.FlagsRead)
            {
                if (!declaredFlagNames.Contains(f))
                {
                    AddError(
                        diagnostics,
                        "TLEN007",
                        $"Sensor handler reads undeclared flag '{f}'. Call plan.DeclareFlag(\"{f}\") in Configure.",
                        diagSpan);
                }
            }

            foreach (var f in fx.FlagsWritten)
            {
                if (!declaredFlagNames.Contains(f))
                {
                    AddError(
                        diagnostics,
                        "TLEN007",
                        $"Sensor handler writes undeclared flag '{f}'. Call plan.DeclareFlag(\"{f}\") in Configure.",
                        diagSpan);
                }
            }

            foreach (var i in fx.IntsRead)
            {
                if (!declaredIntNames.Contains(i))
                {
                    AddError(
                        diagnostics,
                        "TLEN007",
                        $"Sensor handler reads undeclared int '{i}'. Call plan.DeclareInt(\"{i}\") in Configure.",
                        diagSpan);
                }
            }

            foreach (var i in fx.IntsWritten)
            {
                if (!declaredIntNames.Contains(i))
                {
                    AddError(
                        diagnostics,
                        "TLEN007",
                        $"Sensor handler writes undeclared int '{i}'. Call plan.DeclareInt(\"{i}\") in Configure.",
                        diagSpan);
                }
            }
        }

        var hasErrors = diagnostics.Any(static d => d.Severity == TimelinePlanDiagnosticSeverity.Error);
        if (hasErrors)
            return new TimelineEncounterPlanExtractionResult(false, null, diagnostics);

        var plan = new TimelineCompiledEncounterPlan(
            allDeclaredPhases,
            allVariables,
            allFlags,
            allInts,
            allSensors,
            compiled.StaticMetadata);

        return new TimelineEncounterPlanExtractionResult(true, plan, diagnostics);
    }

    private static void ValidateVariableWrite(
        string? variableName,
        string? variableValue,
        Dictionary<string, HashSet<string>> declaredVariablesByName,
        TimelineSourceSpan span,
        List<TimelinePlanDiagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(variableName) || !declaredVariablesByName.TryGetValue(variableName, out var allowedValues))
        {
            AddError(
                diagnostics,
                "TLEN007",
                $"Encounter sensor writes undeclared variable '{variableName}'. Call plan.DeclareVariable(\"{variableName}\", ...) in Configure.",
                span);
            return;
        }

        if (string.IsNullOrWhiteSpace(variableValue) || !allowedValues.Contains(variableValue))
        {
            AddError(
                diagnostics,
                "TLEN008",
                $"Variable '{variableName}' write value '{variableValue}' is not in declared AllowedValues.",
                span);
        }
    }

    private static void ValidateSensorParameters(
        RecordedSensor sensor,
        TimelineSourceSpan span,
        List<TimelinePlanDiagnostic> diagnostics)
    {
        if (!sensor.HasTerminalAction)
        {
            AddError(diagnostics, "TLEN005", "Encounter sensor chain did not terminate with SetVariable or Observe.", span);
        }
        else if (sensor.ActionKind == TimelineEncounterSensorActionKind.Observe && sensor.ObserveCallback is null)
        {
            AddError(diagnostics, "TLEN005", "Observe handler callback must not be null.", span);
        }

        switch (sensor.Kind)
        {
            case TimelineWatchKind.StatusApplied:
                if (sensor.StatusId == 0)
                    AddError(diagnostics, "TLEN005", "OnStatusApplied statusId must be non-zero.", span);
                if (!Enum.IsDefined(sensor.StatusScope))
                    AddError(diagnostics, "TLEN005", $"OnStatusApplied statusScope ({sensor.StatusScope}) is invalid.", span);
                if (sensor.MinStacks < 1)
                    AddError(diagnostics, "TLEN005", $"OnStatusApplied minStacks ({sensor.MinStacks}) must be >= 1.", span);
                if (sensor.MinRemainingMs < 0)
                    AddError(diagnostics, "TLEN005", $"OnStatusApplied minRemainingMs ({sensor.MinRemainingMs}) must be >= 0.", span);
                break;

            case TimelineWatchKind.BossCast:
                if (sensor.CastActionId == 0)
                    AddError(diagnostics, "TLEN005", "OnBossCast actionId must be non-zero.", span);
                if (!Enum.IsDefined(sensor.CastStage))
                    AddError(diagnostics, "TLEN005", $"OnBossCast stage ({sensor.CastStage}) is invalid.", span);
                if (sensor.Occurrence < 0)
                    AddError(diagnostics, "TLEN005", $"OnBossCast occurrence ({sensor.Occurrence}) must be >= 0.", span);
                break;

            case TimelineWatchKind.CombatEvent:
                if (!Enum.IsDefined(sensor.EventKind))
                    AddError(diagnostics, "TLEN005", $"OnCombatEvent kind ({sensor.EventKind}) is invalid.", span);
                if (sensor.Occurrence < 0)
                    AddError(diagnostics, "TLEN005", $"OnCombatEvent occurrence ({sensor.Occurrence}) must be >= 0.", span);
                break;
        }
    }

    private static bool IsPhaseInDeclaredScope(
        string phaseId,
        HashSet<string> declaredPhases,
        bool allowsWildcard)
        => !string.IsNullOrWhiteSpace(phaseId)
            && (allowsWildcard || declaredPhases.Contains(phaseId));

    private static string BuildRuntimeHandlerKey(System.Reflection.MethodInfo method)
        => ScriptSharedHelpers.BuildRuntimeHandlerKey(method);

    private static void AddError(List<TimelinePlanDiagnostic> list, string code, string message, TimelineSourceSpan span)
        => list.Add(new TimelinePlanDiagnostic(TimelinePlanDiagnosticSeverity.Error, code, message, span.RelativePath, span.StartLine, span.EndLine));

    private sealed class RecordingEncounterPlanBuilder : ITimelineEncounterPlan
    {
        public List<string> PhasesList { get; } = [];
        public List<(string Name, string DefaultValue, string[] AllowedValues)> VariablesList { get; } = [];
        public List<(string Name, bool DefaultValue)> FlagsList { get; } = [];
        public List<(string Name, long DefaultValue)> IntsList { get; } = [];
        public List<RecordedSensor> SensorsList { get; } = [];

        public ITimelineEncounterPlan Phases(params string[] phaseIds)
        {
            if (phaseIds is not null)
                PhasesList.AddRange(phaseIds);
            return this;
        }

        public ITimelineEncounterPlan DeclareVariable(string name, string defaultValue, params string[] allowedValues)
        {
            VariablesList.Add((name, defaultValue, allowedValues ?? []));
            return this;
        }

        public ITimelineEncounterPlan DeclareFlag(string name, bool defaultValue = false)
        {
            FlagsList.Add((name, defaultValue));
            return this;
        }

        public ITimelineEncounterPlan DeclareInt(string name, long defaultValue = 0)
        {
            IntsList.Add((name, defaultValue));
            return this;
        }

        public ITimelineEncounterSensorBuilder OnPhaseEnter(string phaseId)
            => AddSensor(new RecordedSensor
            {
                Kind = TimelineWatchKind.PhaseEnter,
                PhaseId = phaseId,
            });

        public ITimelineEncounterSensorBuilder OnBossCast(
            string phaseId,
            uint actionId,
            TimelineCastStage stage = TimelineCastStage.Start,
            int occurrence = 0)
            => AddSensor(new RecordedSensor
            {
                Kind = TimelineWatchKind.BossCast,
                PhaseId = phaseId,
                CastActionId = actionId,
                CastStage = stage,
                Occurrence = occurrence,
            });

        public ITimelineEncounterSensorBuilder OnStatusApplied(
            string phaseId,
            uint statusId,
            TimelineStatusScope scope = TimelineStatusScope.Boss,
            int minStacks = 1,
            long minRemainingMs = 0)
            => AddSensor(new RecordedSensor
            {
                Kind = TimelineWatchKind.StatusApplied,
                PhaseId = phaseId,
                StatusId = statusId,
                StatusScope = scope,
                MinStacks = minStacks,
                MinRemainingMs = minRemainingMs,
            });

        public ITimelineEncounterSensorBuilder OnCombatEvent(
            string phaseId,
            CombatEventKind kind,
            uint actionId = 0,
            uint? actorDataId = null,
            int occurrence = 0)
            => AddSensor(new RecordedSensor
            {
                Kind = TimelineWatchKind.CombatEvent,
                PhaseId = phaseId,
                EventKind = kind,
                CombatEventActionId = actionId,
                ActorDataId = actorDataId,
                Occurrence = occurrence,
            });

        public ITimelineEncounterSensorBuilder OnPhaseFrame(string phaseId)
            => AddSensor(new RecordedSensor
            {
                Kind = TimelineWatchKind.PhaseFrame,
                PhaseId = phaseId,
            });

        private ITimelineEncounterSensorBuilder AddSensor(RecordedSensor sensor)
        {
            SensorsList.Add(sensor);
            return new RecordingEncounterSensorBuilder(sensor);
        }
    }

    private sealed class RecordingEncounterSensorBuilder(RecordedSensor sensor) : ITimelineEncounterSensorBuilder
    {
        public ITimelineEncounterSensorBuilder Note(string text)
        {
            sensor.Note = text;
            sensor.NoteI18n = null;
            return this;
        }

        public ITimelineEncounterSensorBuilder Note(string zhCn, string en)
        {
            sensor.Note = !string.IsNullOrWhiteSpace(zhCn) ? zhCn : en;
            sensor.NoteI18n = TimelineLocale.CreateBilingualMap(zhCn, en);
            return this;
        }

        public void SetVariable(string variableName, string value)
        {
            sensor.HasTerminalAction = true;
            sensor.ActionKind = TimelineEncounterSensorActionKind.SetVariable;
            sensor.VariableName = variableName;
            sensor.VariableValue = value;
        }

        public void Observe(TimelineEncounterSensorCallback callback)
        {
            sensor.HasTerminalAction = true;
            sensor.ActionKind = TimelineEncounterSensorActionKind.Observe;
            sensor.ObserveCallback = callback;
        }
    }

    private sealed class RecordedSensor
    {
        public TimelineWatchKind Kind { get; set; }
        public string PhaseId { get; set; } = string.Empty;
        public string? Note { get; set; }
        public IReadOnlyDictionary<string, string>? NoteI18n { get; set; }
        public uint StatusId { get; set; }
        public TimelineStatusScope StatusScope { get; set; } = TimelineStatusScope.Boss;
        public int MinStacks { get; set; } = 1;
        public long MinRemainingMs { get; set; }
        public uint CastActionId { get; set; }
        public TimelineCastStage CastStage { get; set; }
        public int Occurrence { get; set; }
        public CombatEventKind EventKind { get; set; }
        public uint CombatEventActionId { get; set; }
        public uint? ActorDataId { get; set; }
        public bool HasTerminalAction { get; set; }
        public TimelineEncounterSensorActionKind ActionKind { get; set; }
        public string? VariableName { get; set; }
        public string? VariableValue { get; set; }
        public TimelineEncounterSensorCallback? ObserveCallback { get; set; }
    }
}
