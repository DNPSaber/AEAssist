using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Scripting;

/// <summary>
/// 确定性职业时间轴计划提取器：
/// 对 <see cref="CompiledTimelineScript"/> 中的每个 <see cref="ITimelineJobScript"/> 干跑 <c>Configure</c>
/// （不触发任何运行时回调），将录制条目与 <see cref="TimelineScriptStaticMetadata"/> 源码范围及传递副作用配对，
/// 校验阶段/标志/整数/阶段绑定合法性，按配套副本轴解析 <c>OnMechanic</c> 并投影阶段本地爆发窗口。
/// </summary>
public static class TimelineScriptPlanExtractor
{
    /// <summary>从已编译脚本提取并校验职业时间轴计划。</summary>
    public static TimelineScriptPlanExtractionResult Extract(
        CompiledTimelineScript compiled,
        TimelineSchedule? encounterSchedule = null)
    {
        ArgumentNullException.ThrowIfNull(compiled);

        var diagnostics = new List<TimelinePlanDiagnostic>();
        var fallbackFile = compiled.Metadata.SourcePaths.Count > 0
            ? compiled.Metadata.SourcePaths[0]
            : "<script>";
        var fallbackSpan = new TimelineSourceSpan(fallbackFile, 1, 1);

        if (compiled.IsDisposed)
        {
            AddError(diagnostics, "TLPL001", "Compiled timeline script has been disposed.", fallbackSpan);
            return new TimelineScriptPlanExtractionResult(false, null, diagnostics);
        }

        if (compiled.Kind != TimelineScriptKind.Job || compiled.Scripts.Count == 0)
        {
            AddError(diagnostics, "TLPL001", "Compiled timeline script contains no ITimelineJobScript instances.", fallbackSpan);
            return new TimelineScriptPlanExtractionResult(false, null, diagnostics);
        }

        var classMetaByName = new Dictionary<string, TimelineScriptClassStaticMetadata>(StringComparer.Ordinal);
        foreach (var cm in compiled.StaticMetadata.Classes)
            classMetaByName[cm.ClassName] = cm;

        var handlerMetaByKey = new Dictionary<string, TimelineHandlerStaticMetadata>(StringComparer.Ordinal);
        foreach (var hm in compiled.StaticMetadata.Handlers)
            handlerMetaByKey[hm.HandlerKey] = hm;

        var knownEncounterPhases = encounterSchedule?.PhaseGraph is { } graph
            ? graph.Phases.Select(static p => p.Id).ToHashSet(StringComparer.Ordinal)
            : null;

        var allDeclaredPhases = new List<string>();
        var allDeclaredPhaseSet = new HashSet<string>(StringComparer.Ordinal);
        var allFlags = new List<TimelineDeclaredFlag>();
        var allInts = new List<TimelineDeclaredInt>();
        var allOptions = new List<TimelineDeclaredOption>();
        var allOptionKeys = new HashSet<string>(StringComparer.Ordinal);
        var allStateNames = new HashSet<string>(StringComparer.Ordinal);
        var allBurstWindows = new List<TimelineDeclaredBurstWindow>();
        var allWatches = new List<TimelineCompiledWatch>();

        for (var scriptIdx = 0; scriptIdx < compiled.Scripts.Count; scriptIdx++)
        {
            var script = compiled.Scripts[scriptIdx];
            var className = scriptIdx < compiled.Metadata.ScriptClassNames.Count
                ? compiled.Metadata.ScriptClassNames[scriptIdx]
                : script.GetType().FullName ?? $"Script{scriptIdx}";

            classMetaByName.TryGetValue(className, out var classMeta);
            var builder = new RecordingJobPlanBuilder();

            try
            {
                script.Configure(builder);
            }
            catch (Exception ex)
            {
                var errSpan = classMeta?.PhasesSpan ?? fallbackSpan;
                AddError(diagnostics, "TLPL001", $"Script '{className}'.Configure threw {ex.GetType().Name}: {ex.Message}", errSpan);
                continue;
            }

            // 1. 校验 Phases(...) 非空、无重复，并对照 encounterSchedule 验证。
            var scriptPhasesSpan = classMeta?.PhasesSpan ?? fallbackSpan;
            var scriptDeclaredPhases = new HashSet<string>(StringComparer.Ordinal);
            if (builder.PhasesList.Count == 0)
            {
                AddError(diagnostics, "TLPL002", $"Script '{className}' must declare at least one phase via plan.Phases(...).", scriptPhasesSpan);
            }
            else
            {
                for (var p = 0; p < builder.PhasesList.Count; p++)
                {
                    var phaseId = builder.PhasesList[p];
                    if (string.IsNullOrWhiteSpace(phaseId))
                    {
                        AddError(diagnostics, "TLPL003", $"Script '{className}' declared an empty phase ID in Phases(...).", scriptPhasesSpan);
                        continue;
                    }

                    if (!scriptDeclaredPhases.Add(phaseId))
                    {
                        AddError(diagnostics, "TLPL003", $"Script '{className}' declared duplicate phase ID '{phaseId}' in Phases(...).", scriptPhasesSpan);
                        continue;
                    }

                    if (encounterSchedule is not null)
                    {
                        if (knownEncounterPhases is null)
                        {
                            if (phaseId is not ("*" or "global"))
                            {
                                AddError(
                                    diagnostics,
                                    "TLPL004",
                                    $"Phase '{phaseId}' is invalid when encounter schedule has no phaseGraph (only '*' or 'global' is allowed).",
                                    scriptPhasesSpan);
                            }
                        }
                        else if (phaseId != "*" && !knownEncounterPhases.Contains(phaseId))
                        {
                            AddError(
                                diagnostics,
                                "TLPL004",
                                $"Phase '{phaseId}' does not exist in companion encounter phaseGraph.",
                                scriptPhasesSpan);
                        }
                    }

                    if (allDeclaredPhaseSet.Add(phaseId))
                        allDeclaredPhases.Add(phaseId);
                }
            }

            var scriptAllowsWildcard = scriptDeclaredPhases.Contains("*");

            // 2. 收集与校验 DeclareFlag / DeclareInt 唯一性。
            for (var f = 0; f < builder.FlagsList.Count; f++)
            {
                var (name, defaultVal) = builder.FlagsList[f];
                var span = classMeta is not null && f < classMeta.FlagDeclarationSpans.Count
                    ? classMeta.FlagDeclarationSpans[f]
                    : scriptPhasesSpan;

                if (string.IsNullOrWhiteSpace(name))
                {
                    AddError(diagnostics, "TLPL011", "Flag name must not be empty.", span);
                    continue;
                }

                if (!allStateNames.Add(name))
                {
                    AddError(diagnostics, "TLPL011", $"Duplicate flag or int state name '{name}'.", span);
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
                    AddError(diagnostics, "TLPL011", "Int state name must not be empty.", span);
                    continue;
                }

                if (!allStateNames.Add(name))
                {
                    AddError(diagnostics, "TLPL011", $"Duplicate flag or int state name '{name}'.", span);
                    continue;
                }

                allInts.Add(new TimelineDeclaredInt(name, defaultVal, span));
            }

            // 2b. 收集与校验 DeclareOption（唯一键、非空标签与允许值、默认值在允许值内、上限检查）。
            var optionSpans = classMeta?.OptionDeclarationSpans;
            for (var o = 0; o < builder.OptionsList.Count; o++)
            {
                var (optKey, optLabel, optDescription, optDefault, optAllowed) = builder.OptionsList[o];
                var span = optionSpans is not null && o < optionSpans.Count
                    ? optionSpans[o]
                    : scriptPhasesSpan;

                if (string.IsNullOrWhiteSpace(optKey))
                {
                    AddError(diagnostics, "TLPL015", "Option key must not be empty.", span);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(optLabel))
                {
                    AddError(diagnostics, "TLPL015", $"Option '{optKey}' label must not be empty.", span);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(optDefault))
                {
                    AddError(diagnostics, "TLPL015", $"Option '{optKey}' defaultValue must not be empty.", span);
                    continue;
                }

                if (!allOptionKeys.Add(optKey))
                {
                    AddError(diagnostics, "TLPL015", $"Duplicate timeline option key '{optKey}'.", span);
                    continue;
                }

                if (optAllowed is null || optAllowed.Length == 0)
                {
                    AddError(diagnostics, "TLPL015", $"Option '{optKey}' must declare at least one allowed value.", span);
                    continue;
                }

                if (optAllowed.Length > TimelineOptionDefinition.MaxAllowedValues)
                {
                    AddError(
                        diagnostics,
                        "TLPL015",
                        $"Option '{optKey}' declares {optAllowed.Length} allowed values, exceeding the maximum of {TimelineOptionDefinition.MaxAllowedValues}.",
                        span);
                    continue;
                }

                var allowedValid = true;
                var seenAllowed = new HashSet<string>(StringComparer.Ordinal);
                var cleanedAllowed = new List<string>(optAllowed.Length);
                for (var av = 0; av < optAllowed.Length; av++)
                {
                    var val = optAllowed[av];
                    if (string.IsNullOrWhiteSpace(val))
                    {
                        AddError(diagnostics, "TLPL015", $"Option '{optKey}' contains an empty allowed value.", span);
                        allowedValid = false;
                        break;
                    }

                    if (!seenAllowed.Add(val))
                    {
                        AddError(diagnostics, "TLPL015", $"Option '{optKey}' declares duplicate allowed value '{val}'.", span);
                        allowedValid = false;
                        break;
                    }

                    cleanedAllowed.Add(val);
                }

                if (!allowedValid)
                    continue;

                if (!seenAllowed.Contains(optDefault))
                {
                    AddError(
                        diagnostics,
                        "TLPL015",
                        $"Option '{optKey}' defaultValue '{optDefault}' must be one of its declared allowedValues.",
                        span);
                    continue;
                }

                if (allOptions.Count >= TimelineOptionDefinition.MaxOptionsPerPlan)
                {
                    AddError(
                        diagnostics,
                        "TLPL015",
                        $"Timeline plan declares more than {TimelineOptionDefinition.MaxOptionsPerPlan} options.",
                        span);
                    continue;
                }

                var def = new TimelineOptionDefinition(optKey, optLabel, optDefault, cleanedAllowed, optDescription);
                allOptions.Add(new TimelineDeclaredOption(def, span));
            }

            // 3. 校验并记录阶段本地爆发窗。
            for (var b = 0; b < builder.BurstWindowsList.Count; b++)
            {
                var (phaseId, startMs, endMs, mode) = builder.BurstWindowsList[b];
                var span = classMeta is not null && b < classMeta.BurstWindowSpans.Count
                    ? classMeta.BurstWindowSpans[b]
                    : scriptPhasesSpan;

                if (!IsPhaseInDeclaredScope(phaseId, scriptDeclaredPhases, scriptAllowsWildcard))
                {
                    AddError(
                        diagnostics,
                        "TLPL005",
                        $"Burst window phase '{phaseId}' is not declared in script '{className}' Phases(...).",
                        span);
                }

                if (startMs < 0 || endMs <= startMs)
                {
                    AddError(
                        diagnostics,
                        "TLPL006",
                        $"Burst window [{startMs}, {endMs}) in phase '{phaseId}' is invalid (requires 0 <= startMs < endMs).",
                        span);
                }

                allBurstWindows.Add(new TimelineDeclaredBurstWindow(phaseId, startMs, endMs, mode, span));
            }

            // 4. 校验、配对源码范围与解析所有 Watch 注册项。
            for (var w = 0; w < builder.WatchesList.Count; w++)
            {
                var recorded = builder.WatchesList[w];
                var watchSpan = classMeta is not null && w < classMeta.RegistrationSpans.Count
                    ? classMeta.RegistrationSpans[w]
                    : scriptPhasesSpan;

                TimelineSourceSpan? handlerSpan = null;
                ExtractedHandlerEffects? handlerEffects = null;
                if (recorded.ActionKind is TimelineWatchActionKind.Run or TimelineWatchActionKind.Poll)
                {
                    var cbMethod = recorded.ActionCallback?.Method ?? recorded.PollingCallback?.Method;
                    if (cbMethod is not null)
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
                                "TLPL012",
                                $"Callback handler '{handlerKey}' could not be matched to static analysis metadata.",
                                watchSpan);
                        }
                    }
                }

                // 验证 phaseId 归属与参数基础合法性。
                var requiresPhaseScope = recorded.Kind is not (TimelineWatchKind.Countdown or TimelineWatchKind.PullInit)
                    && (recorded.Kind is not (TimelineWatchKind.Mechanic or TimelineWatchKind.StatusRemoved) || recorded.PhaseId.Length > 0);
                if (requiresPhaseScope)
                {
                    if (!IsPhaseInDeclaredScope(recorded.PhaseId, scriptDeclaredPhases, scriptAllowsWildcard))
                    {
                        AddError(
                            diagnostics,
                            "TLPL005",
                            $"Watch phase '{recorded.PhaseId}' is not declared in script '{className}' Phases(...).",
                            watchSpan);
                    }
                }

                ValidateWatchParameters(recorded, watchSpan, encounterSchedule, diagnostics);

                // 解析 OnMechanic。
                string? resolvedEventId = null;
                string? resolvedPhaseId = null;
                long? eventOffsetMs = null;
                long? eventImpactMs = null;
                long? triggerOffsetMs = null;
                bool? resolvedSkippable = null;

                if (recorded.Kind == TimelineWatchKind.Mechanic && encounterSchedule is not null)
                {
                    ResolveMechanicWatch(
                        recorded,
                        encounterSchedule,
                        scriptDeclaredPhases,
                        scriptAllowsWildcard,
                        className,
                        watchSpan,
                        diagnostics,
                        out resolvedEventId,
                        out resolvedPhaseId,
                        out eventOffsetMs,
                        out eventImpactMs,
                        out triggerOffsetMs,
                        out resolvedSkippable);
                }

                var effectivePhaseId = resolvedPhaseId ?? recorded.PhaseId;

                allWatches.Add(new TimelineCompiledWatch(
                    allWatches.Count,
                    className,
                    recorded.Kind,
                    effectivePhaseId,
                    watchSpan,
                    recorded.Note,
                    recorded.RequestedEventId,
                    recorded.RequestedActionId,
                    recorded.RequestedOccurrence,
                    recorded.Anchor,
                    recorded.LeadMs,
                    recorded.WindowMs,
                    resolvedEventId,
                    resolvedPhaseId,
                    eventOffsetMs,
                    eventImpactMs,
                    triggerOffsetMs,
                    resolvedSkippable,
                    recorded.OffsetMs,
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
                    recorded.CommandName,
                    recorded.CommandArgs,
                    recorded.ConfirmActionKey,
                    recorded.ConfirmTimeoutMs,
                    recorded.ConfirmPhaseBound,
                    recorded.MutationKey,
                    recorded.HotkeyKey,
                    recorded.HoldBurstMaxDurationMs,
                    recorded.HoldBurstPhaseBound,
                    recorded.ActionCallback,
                    recorded.PollingCallback,
                    handlerSpan,
                    handlerEffects)
                {
                    NoteI18n = recorded.NoteI18n,
                    AllowedPositions = recorded.AllowedPositions,
                    RetryUntilWindowEnd = recorded.RetryUntilWindowEnd,
                });
            }
        }

        // 5. 对照 DeclareFlag / DeclareInt 校验全部处理函数中的 Flag / Int 读写引用。
        var declaredFlagNames = allFlags.Select(static f => f.Name).ToHashSet(StringComparer.Ordinal);
        var declaredIntNames = allInts.Select(static i => i.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var watch in allWatches)
        {
            if (watch.HandlerEffects is not { } fx)
                continue;

            var diagSpan = watch.HandlerMethodSpan ?? watch.SourceSpan;
            foreach (var f in fx.FlagsRead)
            {
                if (!declaredFlagNames.Contains(f))
                    AddError(diagnostics, "TLPL012", $"Handler reads undeclared flag '{f}'. Call plan.DeclareFlag(\"{f}\") in Configure.", diagSpan);
            }
            foreach (var f in fx.FlagsWritten)
            {
                if (!declaredFlagNames.Contains(f))
                    AddError(diagnostics, "TLPL012", $"Handler writes undeclared flag '{f}'. Call plan.DeclareFlag(\"{f}\") in Configure.", diagSpan);
            }
            foreach (var i in fx.IntsRead)
            {
                if (!declaredIntNames.Contains(i))
                    AddError(diagnostics, "TLPL012", $"Handler reads undeclared int '{i}'. Call plan.DeclareInt(\"{i}\") in Configure.", diagSpan);
            }
            foreach (var i in fx.IntsWritten)
            {
                if (!declaredIntNames.Contains(i))
                    AddError(diagnostics, "TLPL012", $"Handler writes undeclared int '{i}'. Call plan.DeclareInt(\"{i}\") in Configure.", diagSpan);
            }
            if (fx.OptionsRead is { Count: > 0 } optionsRead)
            {
                foreach (var opt in optionsRead)
                {
                    if (!allOptionKeys.Contains(opt))
                        AddError(diagnostics, "TLPL016", $"Handler reads undeclared option '{opt}'. Call plan.DeclareOption(\"{opt}\", ...) in Configure.", diagSpan);
                }
            }
        }

        var projectedBursts = ProjectBurstWindows(allBurstWindows, encounterSchedule, fallbackSpan, diagnostics);
        var hasErrors = diagnostics.Any(static d => d.Severity == TimelinePlanDiagnosticSeverity.Error);
        if (hasErrors)
            return new TimelineScriptPlanExtractionResult(false, null, diagnostics);

        var plan = new TimelineCompiledJobPlan(
            allDeclaredPhases,
            allFlags,
            allInts,
            allBurstWindows,
            projectedBursts,
            allWatches,
            compiled.StaticMetadata,
            allOptions);

        return new TimelineScriptPlanExtractionResult(true, plan, diagnostics);
    }

    private static void ValidateWatchParameters(
        RecordedWatch watch,
        TimelineSourceSpan span,
        TimelineSchedule? encounterSchedule,
        List<TimelinePlanDiagnostic> diagnostics)
    {
        if (!watch.HasTerminalAction)
            AddError(diagnostics, "TLPL005", "Watch chain did not terminate with a valid terminal action.", span);

        if (watch.Kind == TimelineWatchKind.PhaseTime)
        {
            if (watch.OffsetMs < 0 || watch.WindowMs <= 0)
                AddError(diagnostics, "TLPL005", $"AtPhaseTime offsetMs ({watch.OffsetMs}) must be >= 0 and windowMs ({watch.WindowMs}) must be > 0.", span);
        }
        else if (watch.Kind == TimelineWatchKind.Mechanic)
        {
            if (watch.LeadMs < 0 || watch.WindowMs <= 0)
                AddError(diagnostics, "TLPL010", $"OnMechanic leadMs ({watch.LeadMs}) must be >= 0 and windowMs ({watch.WindowMs}) must be > 0.", span);

            if (watch.RequestedActionId is { } actionId && actionId == 0)
                AddError(diagnostics, "TLPL010", "OnMechanic actionId must be non-zero.", span);

            if (watch.RequestedOccurrence is { } occ && occ < 1)
                AddError(diagnostics, "TLPL010", $"OnMechanic occurrence ({occ}) must be >= 1.", span);
        }
        else if (watch.Kind == TimelineWatchKind.StatusApplied)
        {
            if (watch.StatusId == 0)
                AddError(diagnostics, "TLPL013", "OnStatusApplied statusId must be non-zero.", span);
            if (!Enum.IsDefined(watch.StatusScope))
                AddError(diagnostics, "TLPL013", $"OnStatusApplied statusScope ({watch.StatusScope}) is invalid.", span);
            if (watch.MinStacks < 1)
                AddError(diagnostics, "TLPL013", $"OnStatusApplied minStacks ({watch.MinStacks}) must be >= 1.", span);
            if (watch.MinRemainingMs < 0)
                AddError(diagnostics, "TLPL013", $"OnStatusApplied minRemainingMs ({watch.MinRemainingMs}) must be >= 0.", span);
        }
        else if (watch.Kind == TimelineWatchKind.BossCast)
        {
            if (watch.CastActionId == 0)
                AddError(diagnostics, "TLPL013", "OnBossCast actionId must be non-zero.", span);
            if (!Enum.IsDefined(watch.CastStage))
                AddError(diagnostics, "TLPL013", $"OnBossCast stage ({watch.CastStage}) is invalid.", span);
            if (watch.Occurrence < 0)
                AddError(diagnostics, "TLPL013", $"OnBossCast occurrence ({watch.Occurrence}) must be >= 0.", span);
        }
        else if (watch.Kind == TimelineWatchKind.CombatEvent)
        {
            if (!Enum.IsDefined(watch.EventKind))
                AddError(diagnostics, "TLPL013", $"OnCombatEvent kind ({watch.EventKind}) is invalid.", span);
            if (watch.Occurrence < 0)
                AddError(diagnostics, "TLPL013", $"OnCombatEvent occurrence ({watch.Occurrence}) must be >= 0.", span);
        }
        else if (watch.Kind == TimelineWatchKind.Countdown)
        {
            if (watch.OffsetMs < 0 || watch.WindowMs <= 0)
                AddError(diagnostics, "TLPL013", $"OnCountdown remainingMs ({watch.OffsetMs}) must be >= 0 and windowMs ({watch.WindowMs}) must be > 0.", span);
        }
        else if (watch.Kind == TimelineWatchKind.StatusRemoved)
        {
            if (watch.StatusId == 0)
                AddError(diagnostics, "TLPL013", "OnStatusRemoved statusId must be non-zero.", span);
            if (!Enum.IsDefined(watch.StatusScope))
                AddError(diagnostics, "TLPL013", $"OnStatusRemoved statusScope ({watch.StatusScope}) is invalid.", span);
        }

        if (watch.HasInvalidPositionFilter)
            AddError(diagnostics, "TLPL013", "ForPositions(...) requires at least one valid non-None PartyPosition (MT..D4).", span);

        if (!watch.HasTerminalAction)
            return;

        if (watch.ActionKind == TimelineWatchActionKind.Command)
        {
            if (string.IsNullOrWhiteSpace(watch.CommandName))
                AddError(diagnostics, "TLPL013", "UseCommand requires a non-empty commandName.", span);

            if (watch.CommandArgs.Count > 0)
            {
                var seenArgNames = new HashSet<string>(StringComparer.Ordinal);
                for (var i = 0; i < watch.CommandArgs.Count; i++)
                {
                    var argName = watch.CommandArgs[i].Name;
                    if (string.IsNullOrWhiteSpace(argName))
                        AddError(diagnostics, "TLPL013", "UseCommand argument name must not be empty.", span);
                    else if (!seenArgNames.Add(argName))
                        AddError(diagnostics, "TLPL013", $"UseCommand contains duplicate argument name '{argName}'.", span);
                }
            }

            if (watch.ConfirmActionKey is not null)
            {
                if (string.IsNullOrWhiteSpace(watch.ConfirmActionKey))
                    AddError(diagnostics, "TLPL013", "Confirm actionKey must not be empty.", span);

                if (watch.ConfirmTimeoutMs <= 0)
                    AddError(diagnostics, "TLPL013", $"Confirm timeoutMs ({watch.ConfirmTimeoutMs}) must be > 0.", span);

                if (watch.ConfirmPhaseBound && encounterSchedule is not null && encounterSchedule.PhaseGraph is null)
                {
                    AddError(
                        diagnostics,
                        "TLPL014",
                        "Confirm(..., phaseBound: true) requires a companion encounter schedule with a phaseGraph; pass phaseBound: false for single-phase encounters.",
                        span);
                }
            }
        }
        else if (watch.ActionKind == TimelineWatchActionKind.Mutation)
        {
            if (string.IsNullOrWhiteSpace(watch.MutationKey))
                AddError(diagnostics, "TLPL013", "ApplyMutation requires a non-empty mutationKey.", span);
        }
        else if (watch.ActionKind == TimelineWatchActionKind.Hotkey)
        {
            if (string.IsNullOrWhiteSpace(watch.HotkeyKey))
                AddError(diagnostics, "TLPL013", "UseHotkey requires a non-empty hotkeyKey.", span);
        }
        else if (watch.ActionKind == TimelineWatchActionKind.Run)
        {
            if (watch.ActionCallback is null)
                AddError(diagnostics, "TLPL013", "Run handler callback must not be null.", span);
        }
        else if (watch.ActionKind == TimelineWatchActionKind.Poll)
        {
            if (watch.PollingCallback is null)
                AddError(diagnostics, "TLPL013", "Poll handler callback must not be null.", span);
        }
        else if (watch.ActionKind == TimelineWatchActionKind.HoldBurst)
        {
            if (watch.HoldBurstMaxDurationMs <= 0)
                AddError(diagnostics, "TLPL013", $"HoldBurst maxDurationMs ({watch.HoldBurstMaxDurationMs}) must be > 0.", span);

            if (watch.HoldBurstPhaseBound && encounterSchedule is not null && encounterSchedule.PhaseGraph is null)
            {
                AddError(
                    diagnostics,
                    "TLPL014",
                    "HoldBurst(..., phaseBound: true) requires a companion encounter schedule with a phaseGraph; pass phaseBound: false for single-phase encounters.",
                    span);
            }
        }
    }

    private static void ResolveMechanicWatch(
        RecordedWatch watch,
        TimelineSchedule schedule,
        HashSet<string> scriptDeclaredPhases,
        bool scriptAllowsWildcard,
        string className,
        TimelineSourceSpan span,
        List<TimelinePlanDiagnostic> diagnostics,
        out string? resolvedEventId,
        out string? resolvedPhaseId,
        out long? eventOffsetMs,
        out long? eventImpactMs,
        out long? triggerOffsetMs,
        out bool? resolvedSkippable)
    {
        resolvedEventId = null;
        resolvedPhaseId = null;
        eventOffsetMs = null;
        eventImpactMs = null;
        triggerOffsetMs = null;
        resolvedSkippable = null;

        TimelineEncounterEvent? matchedEvent = null;
        string? matchedPhase = null;

        if (watch.RequestedEventId is { } reqEventId)
        {
            var matches = new List<(TimelineEncounterEvent Event, string PhaseId)>();
            foreach (var ev in schedule.Events)
            {
                if (string.Equals(ev.Id, reqEventId, StringComparison.Ordinal))
                    matches.Add((ev, ev.PhaseId ?? "global"));
            }

            if (schedule.PhaseGraph is { } graph)
            {
                foreach (var phase in graph.Phases)
                {
                    foreach (var ev in phase.Events)
                    {
                        if (string.Equals(ev.Id, reqEventId, StringComparison.Ordinal))
                            matches.Add((ev, ev.PhaseId ?? phase.Id));
                    }
                }
            }

            if (matches.Count == 0)
            {
                AddError(diagnostics, "TLPL007", $"OnMechanic eventId '{reqEventId}' was not found in companion encounter schedule.", span);
                return;
            }

            if (matches.Count > 1)
            {
                AddError(diagnostics, "TLPL008", $"OnMechanic eventId '{reqEventId}' matches multiple events in encounter schedule and is ambiguous.", span);
                return;
            }

            (matchedEvent, matchedPhase) = matches[0];

            if (watch.PhaseId.Length > 0
                && watch.PhaseId != "*"
                && !string.Equals(matchedPhase, watch.PhaseId, StringComparison.Ordinal))
            {
                AddError(
                    diagnostics,
                    "TLPL009",
                    $"OnMechanic('{watch.PhaseId}', '{reqEventId}') resolved event belongs to phase '{matchedPhase}', not '{watch.PhaseId}'.",
                    span);
                return;
            }

            if (watch.PhaseId.Length == 0 && !IsPhaseInDeclaredScope(matchedPhase, scriptDeclaredPhases, scriptAllowsWildcard))
            {
                AddError(
                    diagnostics,
                    "TLPL005",
                    $"OnMechanic('{reqEventId}') resolved to phase '{matchedPhase}', which is not declared in script '{className}' Phases(...).",
                    span);
            }
        }
        else if (watch.RequestedActionId is { } reqActionId && watch.RequestedOccurrence is { } reqOcc)
        {
            if (reqActionId == 0 || reqOcc < 1)
                return;

            var phaseId = watch.PhaseId;
            var candidates = CollectActionCandidates(schedule, phaseId, reqActionId);
            if (candidates.Count == 0)
            {
                AddError(
                    diagnostics,
                    "TLPL007",
                    $"OnMechanic('{phaseId}', {reqActionId}, #{reqOcc}) found no matching events in companion encounter schedule.",
                    span);
                return;
            }

            candidates.Sort(CompareEncounterEvents);
            if (reqOcc > candidates.Count)
            {
                AddError(
                    diagnostics,
                    "TLPL007",
                    $"OnMechanic('{phaseId}', {reqActionId}, #{reqOcc}) occurrence exceeds candidate count ({candidates.Count}).",
                    span);
                return;
            }

            var target = candidates[reqOcc - 1];
            if ((reqOcc >= 2 && SameTime(candidates[reqOcc - 2], target))
                || (reqOcc < candidates.Count && SameTime(target, candidates[reqOcc])))
            {
                AddError(
                    diagnostics,
                    "TLPL008",
                    $"OnMechanic('{phaseId}', {reqActionId}, #{reqOcc}) falls in a same-time candidate tie at {target.OffsetMs}ms; bind by explicit eventId instead.",
                    span);
                return;
            }

            matchedEvent = target;
            matchedPhase = target.PhaseId ?? (phaseId == "*" ? "global" : phaseId);
        }

        if (matchedEvent is null)
            return;

        resolvedEventId = matchedEvent.Id;
        resolvedPhaseId = matchedPhase;
        eventOffsetMs = matchedEvent.OffsetMs;
        eventImpactMs = matchedEvent.ImpactAtMs;
        resolvedSkippable = matchedEvent.Skippable;

        var anchorMs = watch.Anchor == TimelineAnchor.Impact ? matchedEvent.ImpactAtMs : matchedEvent.OffsetMs;
        if (watch.LeadMs > anchorMs)
        {
            AddWarning(
                diagnostics,
                "TLPLW01",
                $"OnMechanic leadMs ({watch.LeadMs}ms) exceeds anchor time ({anchorMs}ms) for event '{matchedEvent.Id}'; triggerOffsetMs clamped to 0ms.",
                span);
        }

        triggerOffsetMs = Math.Max(0L, anchorMs - watch.LeadMs);
    }

    private static List<TimelineEncounterEvent> CollectActionCandidates(
        TimelineSchedule schedule,
        string phaseId,
        uint actionId)
    {
        var results = new List<TimelineEncounterEvent>();
        if (schedule.PhaseGraph is { } graph)
        {
            if (phaseId == "*")
            {
                foreach (var ev in schedule.Events)
                {
                    if (ev.MatchesActionId(actionId))
                        results.Add(ev);
                }

                foreach (var phase in graph.Phases)
                {
                    foreach (var ev in phase.Events)
                    {
                        if (ev.MatchesActionId(actionId))
                            results.Add(ev);
                    }
                }
            }
            else
            {
                foreach (var ev in schedule.Events)
                {
                    if (string.Equals(ev.PhaseId, phaseId, StringComparison.Ordinal) && ev.MatchesActionId(actionId))
                        results.Add(ev);
                }

                foreach (var phase in graph.Phases)
                {
                    if (!string.Equals(phase.Id, phaseId, StringComparison.Ordinal))
                        continue;

                    foreach (var ev in phase.Events)
                    {
                        if (ev.MatchesActionId(actionId))
                            results.Add(ev);
                    }
                }
            }
        }
        else if (phaseId is "global" or "*")
        {
            foreach (var ev in schedule.Events)
            {
                if (ev.MatchesActionId(actionId))
                    results.Add(ev);
            }
        }

        return results;
    }

    private static int CompareEncounterEvents(TimelineEncounterEvent left, TimelineEncounterEvent right)
    {
        var cmp = left.OffsetMs.CompareTo(right.OffsetMs);
        if (cmp != 0)
            return cmp;
        cmp = left.ImpactAtMs.CompareTo(right.ImpactAtMs);
        if (cmp != 0)
            return cmp;
        return StringComparer.Ordinal.Compare(left.Id, right.Id);
    }

    private static bool SameTime(TimelineEncounterEvent left, TimelineEncounterEvent right)
        => left.OffsetMs == right.OffsetMs && left.ImpactAtMs == right.ImpactAtMs;

    private static TimelineBurstWindow[] ProjectBurstWindows(
        List<TimelineDeclaredBurstWindow> declared,
        TimelineSchedule? schedule,
        TimelineSourceSpan fallbackSpan,
        List<TimelinePlanDiagnostic> diagnostics)
    {
        if (declared.Count == 0)
            return [];

        Dictionary<string, long>? phaseStarts = null;
        var projected = new TimelineBurstWindow[declared.Count];
        var count = 0;
        for (var i = 0; i < declared.Count; i++)
        {
            var bw = declared[i];
            if (bw.StartMs < 0 || bw.EndMs <= bw.StartMs)
                continue;

            var baseStartMs = 0L;
            if (bw.PhaseId != "*" && schedule?.PhaseGraph is { } graph)
            {
                phaseStarts ??= ComputeNominalPhaseStarts(graph, schedule.LengthMs);
                if (!phaseStarts.TryGetValue(bw.PhaseId, out baseStartMs))
                {
                    AddWarning(
                        diagnostics,
                        "TLPLW001",
                        $"Burst window for phase '{bw.PhaseId}' [{bw.StartMs}, {bw.EndMs}] could not be projected because the phase is unreachable from initialPhaseId '{graph.InitialPhaseId}'.",
                        fallbackSpan);
                    continue;
                }
            }

            projected[count++] = new TimelineBurstWindow(SaturatingAdd(baseStartMs, bw.StartMs), SaturatingAdd(baseStartMs, bw.EndMs), bw.Mode);
        }

        Array.Resize(ref projected, count);
        Array.Sort(projected, static (a, b) =>
        {
            var cmp = a.StartMs.CompareTo(b.StartMs);
            if (cmp != 0)
                return cmp;
            cmp = a.EndMs.CompareTo(b.EndMs);
            return cmp != 0 ? cmp : a.Mode.CompareTo(b.Mode);
        });

        return projected;
    }

    private static Dictionary<string, long> ComputeNominalPhaseStarts(TimelinePhaseGraph graph, long scheduleLengthMs)
    {
        var starts = new Dictionary<string, long>(graph.Phases.Count, StringComparer.Ordinal);
        var byId = new Dictionary<string, TimelinePhase>(graph.Phases.Count, StringComparer.Ordinal);
        for (var i = 0; i < graph.Phases.Count; i++)
            byId[graph.Phases[i].Id] = graph.Phases[i];
        if (!byId.ContainsKey(graph.InitialPhaseId))
            return starts;

        // 1) 典型路径：按 priority 走向下一条未访问边（与生成器的 ProjectTypicalPath 同口径），
        //    经过的过渡阶段（如 p4-end / p5-end）同样计入耗时；BFS 会把直达后续阶段的兜底边
        //    与主路径放在同一层，跳过必经的过渡阶段，导致所有后续阶段的投影起点提前。
        var pathVisited = new HashSet<string>(StringComparer.Ordinal);
        string? cursorId = graph.InitialPhaseId;
        var currentStart = 0L;
        while (cursorId is not null && byId.TryGetValue(cursorId, out var phase) && pathVisited.Add(cursorId))
        {
            starts[phase.Id] = scheduleLengthMs > 0 ? Math.Min(scheduleLengthMs, currentStart) : currentStart;
            currentStart = SaturatingAdd(currentStart, EstimatePhaseDuration(phase));
            string? next = null;
            var bestPriority = int.MinValue;
            for (var t = 0; t < phase.Transitions.Count; t++)
            {
                var tr = phase.Transitions[t];
                if (pathVisited.Contains(tr.TargetPhaseId) || !byId.ContainsKey(tr.TargetPhaseId))
                    continue;
                if (next is null || tr.Priority > bestPriority)
                {
                    next = tr.TargetPhaseId;
                    bestPriority = tr.Priority;
                }
            }
            cursorId = next;
        }

        // 2) 其余分支/池阶段：从已确定起点的阶段按最短耗时向上松弛，保证每个可达阶段都有投影起点。
        var changed = true;
        while (changed)
        {
            changed = false;
            for (var i = 0; i < graph.Phases.Count; i++)
            {
                var phase = graph.Phases[i];
                if (starts.ContainsKey(phase.Id))
                    continue;
                long? best = null;
                for (var s = 0; s < graph.Phases.Count; s++)
                {
                    var source = graph.Phases[s];
                    if (!starts.TryGetValue(source.Id, out var sourceStart))
                        continue;
                    for (var t = 0; t < source.Transitions.Count; t++)
                    {
                        if (!string.Equals(source.Transitions[t].TargetPhaseId, phase.Id, StringComparison.Ordinal))
                            continue;
                        var candidate = SaturatingAdd(sourceStart, EstimatePhaseDuration(source));
                        if (best is null || candidate < best.Value)
                            best = candidate;
                    }
                }
                if (best is { } value)
                {
                    starts[phase.Id] = scheduleLengthMs > 0 ? Math.Min(scheduleLengthMs, value) : value;
                    changed = true;
                }
            }
        }

        return starts;
    }

    private static long EstimatePhaseDuration(TimelinePhase phase)
    {
        if (phase.ExpectedDurationMs is { } expectedMs)
            return Math.Max(0L, expectedMs);

        var maxEvent = 0L;
        for (var i = 0; i < phase.Events.Count; i++)
        {
            var ev = phase.Events[i];
            var end = ev.OffsetMs + Math.Max(1_000L, ev.CastMs);
            if (end > maxEvent)
                maxEvent = end;
        }

        var maxWin = 0L;
        for (var i = 0; i < phase.Windows.Count; i++)
        {
            var win = phase.Windows[i];
            var end = win.OffsetMs + win.DurationMs;
            if (end > maxWin)
                maxWin = end;
        }

        var maxTime = 0L;
        for (var i = 0; i < phase.Transitions.Count; i++)
        {
            var tr = phase.Transitions[i];
            if (tr.Trigger.Kind == TimelinePhaseTriggerKind.Time && tr.Trigger.AtMs > maxTime)
                maxTime = tr.Trigger.AtMs;
        }

        return Math.Max(1_000L, Math.Max(maxEvent, Math.Max(maxWin, maxTime)));
    }

    private static bool IsPhaseInDeclaredScope(
        string phaseId,
        HashSet<string> declaredPhases,
        bool allowsWildcard)
        => !string.IsNullOrWhiteSpace(phaseId)
            && (allowsWildcard || declaredPhases.Contains(phaseId));

    private static long SaturatingAdd(long a, long b)
    {
        if (b > 0 && a > long.MaxValue - b)
            return long.MaxValue;
        if (b < 0 && a < long.MinValue - b)
            return long.MinValue;
        return a + b;
    }

    private static string BuildRuntimeHandlerKey(System.Reflection.MethodInfo method)
        => ScriptSharedHelpers.BuildRuntimeHandlerKey(method);

    private static void AddError(List<TimelinePlanDiagnostic> list, string code, string message, TimelineSourceSpan span)
        => list.Add(new TimelinePlanDiagnostic(TimelinePlanDiagnosticSeverity.Error, code, message, span.RelativePath, span.StartLine, span.EndLine));

    private static void AddWarning(List<TimelinePlanDiagnostic> list, string code, string message, TimelineSourceSpan span)
        => list.Add(new TimelinePlanDiagnostic(TimelinePlanDiagnosticSeverity.Warning, code, message, span.RelativePath, span.StartLine, span.EndLine));

    private sealed class RecordingJobPlanBuilder : ITimelineJobPlan
    {
        public List<string> PhasesList { get; } = [];
        public List<(string Name, bool DefaultValue)> FlagsList { get; } = [];
        public List<(string Name, long DefaultValue)> IntsList { get; } = [];
        public List<(string Key, string Label, string? Description, string DefaultValue, string[] AllowedValues)> OptionsList { get; } = [];
        public List<(string PhaseId, long StartMs, long EndMs, TimelineBurstMode Mode)> BurstWindowsList { get; } = [];
        public List<RecordedWatch> WatchesList { get; } = [];

        public ITimelineJobPlan Phases(params string[] phaseIds)
        {
            if (phaseIds is not null)
                PhasesList.AddRange(phaseIds);
            return this;
        }

        public ITimelineJobPlan DeclareFlag(string name, bool defaultValue = false)
        {
            FlagsList.Add((name, defaultValue));
            return this;
        }

        public ITimelineJobPlan DeclareInt(string name, long defaultValue = 0)
        {
            IntsList.Add((name, defaultValue));
            return this;
        }

        public ITimelineJobPlan DeclareOption(string key, string label, string defaultValue, params string[] allowedValues)
        {
            OptionsList.Add((key, label, null, defaultValue, allowedValues));
            return this;
        }

        public ITimelineJobPlan DeclareOption(string key, string label, string description, string defaultValue, string[] allowedValues)
        {
            OptionsList.Add((key, label, description, defaultValue, allowedValues));
            return this;
        }

        public ITimelineJobPlan AllowBurstWindow(string phaseId, long startMs, long endMs)
        {
            BurstWindowsList.Add((phaseId, startMs, endMs, TimelineBurstMode.Allowed));
            return this;
        }

        public ITimelineJobPlan HoldBurstWindow(string phaseId, long startMs, long endMs)
        {
            BurstWindowsList.Add((phaseId, startMs, endMs, TimelineBurstMode.Forbidden));
            return this;
        }

        public ITimelineWatchBuilder OnMechanic(
            string eventId,
            TimelineAnchor anchor = TimelineAnchor.Start,
            long leadMs = 0,
            long windowMs = 2000)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.Mechanic,
                PhaseId = string.Empty,
                RequestedEventId = eventId,
                Anchor = anchor,
                LeadMs = leadMs,
                WindowMs = windowMs,
            });

        public ITimelineWatchBuilder OnMechanic(
            string phaseId,
            string eventId,
            TimelineAnchor anchor = TimelineAnchor.Start,
            long leadMs = 0,
            long windowMs = 2000)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.Mechanic,
                PhaseId = phaseId,
                RequestedEventId = eventId,
                Anchor = anchor,
                LeadMs = leadMs,
                WindowMs = windowMs,
            });

        public ITimelineWatchBuilder OnMechanic(
            string phaseId,
            uint actionId,
            int occurrence = 1,
            TimelineAnchor anchor = TimelineAnchor.Start,
            long leadMs = 0,
            long windowMs = 2000)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.Mechanic,
                PhaseId = phaseId,
                RequestedActionId = actionId,
                RequestedOccurrence = occurrence,
                Anchor = anchor,
                LeadMs = leadMs,
                WindowMs = windowMs,
            });

        public ITimelineWatchBuilder OnPhaseEnter(string phaseId)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.PhaseEnter,
                PhaseId = phaseId,
            });

        public ITimelineWatchBuilder AtPhaseTime(string phaseId, long offsetMs, long windowMs = 2000)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.PhaseTime,
                PhaseId = phaseId,
                OffsetMs = offsetMs,
                WindowMs = windowMs,
            });

        public ITimelineWatchBuilder OnCountdown(long remainingMs, long windowMs = 500)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.Countdown,
                PhaseId = string.Empty,
                OffsetMs = remainingMs,
                WindowMs = windowMs,
            });

        public ITimelineWatchBuilder OnPullInit()
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.PullInit,
                PhaseId = string.Empty,
            });

        public ITimelineWatchBuilder OnStatusApplied(
            string phaseId,
            uint statusId,
            TimelineStatusScope scope = TimelineStatusScope.Player,
            int minStacks = 1,
            long minRemainingMs = 0)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.StatusApplied,
                PhaseId = phaseId,
                StatusId = statusId,
                StatusScope = scope,
                MinStacks = minStacks,
                MinRemainingMs = minRemainingMs,
            });

        public ITimelineWatchBuilder OnStatusRemoved(
            uint statusId,
            TimelineStatusScope scope = TimelineStatusScope.Player)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.StatusRemoved,
                PhaseId = string.Empty,
                StatusId = statusId,
                StatusScope = scope,
            });

        public ITimelineWatchBuilder OnStatusRemoved(
            string phaseId,
            uint statusId,
            TimelineStatusScope scope = TimelineStatusScope.Player)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.StatusRemoved,
                PhaseId = phaseId,
                StatusId = statusId,
                StatusScope = scope,
            });

        public ITimelineWatchBuilder OnBossCast(
            string phaseId,
            uint actionId,
            TimelineCastStage stage = TimelineCastStage.Start,
            int occurrence = 0)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.BossCast,
                PhaseId = phaseId,
                CastActionId = actionId,
                CastStage = stage,
                Occurrence = occurrence,
            });

        public ITimelineWatchBuilder OnCombatEvent(
            string phaseId,
            CombatEventKind kind,
            uint actionId = 0,
            uint? actorDataId = null,
            int occurrence = 0)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.CombatEvent,
                PhaseId = phaseId,
                EventKind = kind,
                CombatEventActionId = actionId,
                ActorDataId = actorDataId,
                Occurrence = occurrence,
            });

        public ITimelineWatchBuilder OnPhaseFrame(string phaseId)
            => AddWatch(new RecordedWatch
            {
                Kind = TimelineWatchKind.PhaseFrame,
                PhaseId = phaseId,
            });

        private ITimelineWatchBuilder AddWatch(RecordedWatch watch)
        {
            WatchesList.Add(watch);
            return new RecordingWatchBuilder(watch);
        }
    }

    private sealed class RecordingWatchBuilder(RecordedWatch watch) : ITimelineWatchBuilder, ITimelineCommandConfirmBuilder
    {
        public ITimelineWatchBuilder Note(string text)
        {
            watch.Note = text;
            watch.NoteI18n = null;
            return this;
        }

        public ITimelineWatchBuilder Note(string zhCn, string en)
        {
            watch.Note = !string.IsNullOrWhiteSpace(zhCn) ? zhCn : en;
            watch.NoteI18n = TimelineLocale.CreateBilingualMap(zhCn, en);
            return this;
        }

        public ITimelineWatchBuilder ForPositions(params PartyPosition[] positions)
        {
            var mask = positions is { Length: > 0 }
                ? PartyPositionExtensions.Combine(positions)
                : PartyPositionMask.None;
            if (mask == PartyPositionMask.None)
                watch.HasInvalidPositionFilter = true;
            else
                watch.AllowedPositions = mask;
            return this;
        }

        public ITimelineWatchBuilder ForPositions(PartyPositionMask positions)
        {
            if (positions == PartyPositionMask.None)
                watch.HasInvalidPositionFilter = true;
            else
                watch.AllowedPositions = positions;
            return this;
        }

        public ITimelineCommandConfirmBuilder UseCommand(string commandName)
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.Command;
            watch.CommandName = commandName;
            watch.CommandArgs = [];
            return this;
        }

        public ITimelineCommandConfirmBuilder UseCommand(string commandName, string argName, TimelineValue argValue)
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.Command;
            watch.CommandName = commandName;
            watch.CommandArgs = [new TimelineCommandArg(argName, argValue)];
            return this;
        }

        public ITimelineCommandConfirmBuilder UseCommand(string commandName, params (string Name, TimelineValue Value)[] args)
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.Command;
            watch.CommandName = commandName;
            var copied = new TimelineCommandArg[args?.Length ?? 0];
            for (var i = 0; i < copied.Length; i++)
                copied[i] = new TimelineCommandArg(args![i].Name, args[i].Value);
            watch.CommandArgs = copied;
            return this;
        }

        public ITimelineCommandConfirmBuilder RetryUntilWindowEnd()
        {
            watch.RetryUntilWindowEnd = true;
            return this;
        }

        public void Confirm(string actionKey, long timeoutMs = 4000, bool phaseBound = true)
        {
            watch.ConfirmActionKey = actionKey;
            watch.ConfirmTimeoutMs = timeoutMs;
            watch.ConfirmPhaseBound = phaseBound;
        }

        public void ApplyMutation(string mutationKey)
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.Mutation;
            watch.MutationKey = mutationKey;
        }

        public void UseHotkey(string hotkeyKey)
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.Hotkey;
            watch.HotkeyKey = hotkeyKey;
        }

        public void HoldBurst(long maxDurationMs = 60_000, bool phaseBound = false)
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.HoldBurst;
            watch.HoldBurstMaxDurationMs = maxDurationMs;
            watch.HoldBurstPhaseBound = phaseBound;
        }

        public void ReleaseBurst()
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.ReleaseBurst;
        }

        public void Run(TimelineActionCallback handler)
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.Run;
            watch.ActionCallback = handler;
        }

        public void Poll(TimelinePollingCallback handler)
        {
            watch.HasTerminalAction = true;
            watch.ActionKind = TimelineWatchActionKind.Poll;
            watch.PollingCallback = handler;
        }
    }

    private sealed class RecordedWatch
    {
        public bool HasTerminalAction { get; set; }
        public TimelineWatchKind Kind { get; set; }
        public string PhaseId { get; set; } = string.Empty;
        public string? Note { get; set; }
        public IReadOnlyDictionary<string, string>? NoteI18n { get; set; }
        public string? RequestedEventId { get; set; }
        public uint? RequestedActionId { get; set; }
        public int? RequestedOccurrence { get; set; }
        public TimelineAnchor Anchor { get; set; }
        public long LeadMs { get; set; }
        public long WindowMs { get; set; }
        public long OffsetMs { get; set; }
        public uint StatusId { get; set; }
        public TimelineStatusScope StatusScope { get; set; }
        public int MinStacks { get; set; } = 1;
        public long MinRemainingMs { get; set; }
        public uint CastActionId { get; set; }
        public TimelineCastStage CastStage { get; set; }
        public int Occurrence { get; set; }
        public CombatEventKind EventKind { get; set; }
        public uint CombatEventActionId { get; set; }
        public uint? ActorDataId { get; set; }
        public TimelineWatchActionKind ActionKind { get; set; }
        public string? CommandName { get; set; }
        public IReadOnlyList<TimelineCommandArg> CommandArgs { get; set; } = [];
        public string? ConfirmActionKey { get; set; }
        public long ConfirmTimeoutMs { get; set; }
        public bool ConfirmPhaseBound { get; set; }
        public string? MutationKey { get; set; }
        public string? HotkeyKey { get; set; }
        public long HoldBurstMaxDurationMs { get; set; }
        public bool HoldBurstPhaseBound { get; set; }
        public TimelineActionCallback? ActionCallback { get; set; }
        public TimelinePollingCallback? PollingCallback { get; set; }
        public PartyPositionMask AllowedPositions { get; set; } = PartyPositionMask.All;
        public bool HasInvalidPositionFilter { get; set; }
        public bool RetryUntilWindowEnd { get; set; }
    }
}
