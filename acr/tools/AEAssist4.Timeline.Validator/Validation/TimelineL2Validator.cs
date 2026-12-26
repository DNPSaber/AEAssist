using System.Globalization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Scripting;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// L2 校验器（阶段图与脚本计划提取/宿主发布）：
/// 检查 <see cref="TimelinePhaseGraph"/> 从初始阶段的可达性、不可逃逸环路（Tarjan SCC）、
/// 同阶段重复/冲突转移边、同触发器重叠同步点窗口、仅靠封包触发无回退告警，
/// 以及受控 C# 脚本编译/形状/计划提取诊断（<c>TLSC*</c>/<c>TLPL*</c>/<c>SEC*</c>/<c>CS*</c>）与
/// <see cref="TimelineInterpreter.Publish"/> 容量及阶段绑定通过性。
/// </summary>
public static class TimelineL2Validator
{
    /// <summary>执行 L2 阶段图与脚本计划提取校验。</summary>
    public static (List<ValidationFinding> Findings, TimelinePublication? Publication) Validate(
        ParsedValidationContext context,
        string? jobOrigin)
    {
        var findings = new List<ValidationFinding>();
        TimelinePublication? publication = null;
        var effectiveContext = context;
        CompiledTimelineScript? standaloneEncounterCompiled = null;
        string? standaloneEncounterCacheDir = null;

        try
        {
            if (!effectiveContext.EncounterScriptCompileAttempted && effectiveContext.ResolvedEncounterScriptSources.Count > 0)
            {
                standaloneEncounterCacheDir = Path.Combine(Path.GetTempPath(), "ae-l2-enc-cache-" + Guid.NewGuid().ToString("N"));
                effectiveContext = TimelineValidatorRunner.CompileAndExtractEncounterContext(effectiveContext, standaloneEncounterCacheDir);
                standaloneEncounterCompiled = effectiveContext.CompiledEncounterScript;
            }

            if (effectiveContext.EncounterScriptCompileAttempted)
            {
                EmitScriptDiagnostics(effectiveContext.EncounterScriptCompileDiagnostics, findings);
                EmitPlanDiagnostics(effectiveContext.EncounterPlanExtractionDiagnostics, findings);
            }

                if (effectiveContext.Schedule?.PhaseGraph is { } graph)
                {
                    ValidatePhaseGraphReachability(graph, findings);
                    ValidateInescapableCycles(graph, findings);
                    ValidateDuplicateTransitions(graph, findings);
                    ValidateOverlappingSyncPoints(graph, findings);
                    ValidatePacketOnlyTriggerFallbacks(graph, findings);
                    ValidateWeatherChangedTriggers(graph, findings);
                    if (effectiveContext.EncounterPlan is { } encPlan)
                        ValidateEncounterVariables(graph, encPlan, findings);
                }

                if (effectiveContext.JobRoot is null && effectiveContext.EncounterPlan is { } standaloneEncPlan)
                {
                    var encOrigin = "<encounter>";
                    var encSession = PackageSessionKey.Create("encounter");
                    var encPublication = new TimelinePublication(
                        encSession,
                        effectiveContext.Schedule,
                        EncounterScriptPaths: effectiveContext.EncounterScriptPaths.ToArray(),
                        EncounterPlan: standaloneEncPlan,
                        CompiledEncounterScript: effectiveContext.CompiledEncounterScript);
                    var interpreter = new TimelineInterpreter();
                    var rejection = interpreter.Publish(encPublication, encSession);
                    if (rejection != TimelineRejectionReason.None)
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L2,
                            ValidationSeverity.Error,
                            "L2-INTERPRETER-REJECT",
                            $"TimelineInterpreter.Publish rejected encounter plan with reason '{rejection}'.",
                            encOrigin));
                    }
                }

                if (effectiveContext.JobRoot is not null && !string.IsNullOrWhiteSpace(effectiveContext.AcrId))
            {
                var origin = jobOrigin ?? "<job>";
                var sessionKey = PackageSessionKey.Create(effectiveContext.AcrId);

                CompiledTimelineScript? standaloneCompiled = null;
                string? standaloneCacheDir = null;
                var jobContext = effectiveContext;

                try
                {
                    if (!jobContext.ScriptCompileAttempted && jobContext.ResolvedScriptSources.Count > 0)
                    {
                        standaloneCacheDir = Path.Combine(Path.GetTempPath(), "ae-l2-cache-" + Guid.NewGuid().ToString("N"));
                        jobContext = TimelineValidatorRunner.CompileAndExtractContext(jobContext, standaloneCacheDir, compiledOverride: null);
                        standaloneCompiled = jobContext.CompiledScript;
                    }

                    EmitScriptDiagnostics(jobContext.ScriptCompileDiagnostics, findings);
                    EmitPlanDiagnostics(jobContext.PlanExtractionDiagnostics, findings);

                    var positionalPlan = jobContext.PositionalScriptPlan
                        ?? (jobContext.ResolvedScriptSources.Count > 0
                            ? TimelinePositionalScriptAnalyzer.Analyze(jobContext.ResolvedScriptSources, jobContext.JobPlan)
                            : TimelinePositionalScriptPlan.Empty);
                    ValidateTrueNorthGuidance(positionalPlan, findings);

                    if (jobContext.JobPlan is { } jobPlan)
                    {
                        publication = new TimelinePublication(
                            sessionKey,
                            jobContext.Schedule,
                            jobContext.ScriptPaths.ToArray(),
                            jobPlan,
                            jobContext.CompiledScript,
                            jobContext.EncounterScriptPaths.ToArray(),
                            jobContext.EncounterPlan,
                            jobContext.CompiledEncounterScript);

                        var canPublishToInterpreter = jobContext.Schedule is not null
                            || jobPlan.Watches.All(static w => w.Kind != TimelineWatchKind.Mechanic);

                        if (canPublishToInterpreter)
                        {
                            var interpreter = new TimelineInterpreter();
                            var rejection = interpreter.Publish(publication, sessionKey);
                            if (rejection != TimelineRejectionReason.None)
                            {
                                findings.Add(new ValidationFinding(
                                    ValidationLevel.L2,
                                    ValidationSeverity.Error,
                                    "L2-INTERPRETER-REJECT",
                                    $"TimelineInterpreter.Publish rejected job plan with reason '{rejection}' (limits: watches<={TimelineLimits.WatchCapacity}, actions<={TimelineLimits.ActionCapacity}, state<={TimelineLimits.StateCapacity}).",
                                    origin));
                            }
                        }
                    }
                }
                finally
                {
                    standaloneCompiled?.Dispose();
                    if (standaloneCacheDir is not null && Directory.Exists(standaloneCacheDir))
                    {
                        try { Directory.Delete(standaloneCacheDir, recursive: true); }
                        catch { }
                    }
                }
            }
        }
        finally
        {
            standaloneEncounterCompiled?.Dispose();
            if (standaloneEncounterCacheDir is not null && Directory.Exists(standaloneEncounterCacheDir))
            {
                try { Directory.Delete(standaloneEncounterCacheDir, recursive: true); }
                catch { }
            }
        }

        return (findings, publication);
    }

    private static void EmitScriptDiagnostics(
        IReadOnlyList<TimelineScriptDiagnostic> diagnostics,
        List<ValidationFinding> findings)
    {
        foreach (var d in diagnostics)
        {
            var severity = d.Severity switch
            {
                TimelineScriptDiagnosticSeverity.Error => ValidationSeverity.Error,
                TimelineScriptDiagnosticSeverity.Warning => ValidationSeverity.Warning,
                _ => ValidationSeverity.Info,
            };
            var location = string.IsNullOrWhiteSpace(d.FilePath)
                ? null
                : $"{d.FilePath}:{Math.Max(1, d.Line)}";

            findings.Add(new ValidationFinding(
                ValidationLevel.L2,
                severity,
                d.Code,
                d.Message,
                location));
        }
    }

    private static void EmitPlanDiagnostics(
        IReadOnlyList<TimelinePlanDiagnostic> diagnostics,
        List<ValidationFinding> findings)
    {
        foreach (var d in diagnostics)
        {
            var severity = d.Severity switch
            {
                TimelinePlanDiagnosticSeverity.Error => ValidationSeverity.Error,
                TimelinePlanDiagnosticSeverity.Warning => ValidationSeverity.Warning,
                _ => ValidationSeverity.Info,
            };
            var location = string.IsNullOrWhiteSpace(d.FilePath)
                ? null
                : $"{d.FilePath}:{Math.Max(1, d.StartLine)}";

            findings.Add(new ValidationFinding(
                ValidationLevel.L2,
                severity,
                d.Code,
                d.Message,
                location));
        }
    }

    private static void ValidatePhaseGraphReachability(TimelinePhaseGraph graph, List<ValidationFinding> findings)
    {
        var byId = new Dictionary<string, TimelinePhase>(graph.Phases.Count, StringComparer.Ordinal);
        foreach (var phase in graph.Phases)
            byId[phase.Id] = phase;

        var visited = new HashSet<string>(StringComparer.Ordinal) { graph.InitialPhaseId };
        var queue = new Queue<string>();
        queue.Enqueue(graph.InitialPhaseId);

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            if (!byId.TryGetValue(currentId, out var phase))
                continue;

            foreach (var tr in phase.Transitions)
            {
                if (visited.Add(tr.TargetPhaseId))
                    queue.Enqueue(tr.TargetPhaseId);
            }
        }

        foreach (var phase in graph.Phases)
        {
            if (!visited.Contains(phase.Id))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-UNREACHABLE-PHASE",
                    $"Phase '{phase.Id}' is unreachable from initialPhaseId '{graph.InitialPhaseId}'.",
                    phase.Id,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["phaseId"] = phase.Id }));
            }
        }
    }

    private static void ValidateInescapableCycles(TimelinePhaseGraph graph, List<ValidationFinding> findings)
    {
        var n = graph.Phases.Count;
        var indexById = new Dictionary<string, int>(n, StringComparer.Ordinal);
        for (var i = 0; i < n; i++)
            indexById[graph.Phases[i].Id] = i;

        var adj = new List<int>[n];
        for (var i = 0; i < n; i++)
        {
            adj[i] = [];
            foreach (var tr in graph.Phases[i].Transitions)
            {
                if (indexById.TryGetValue(tr.TargetPhaseId, out var targetIdx))
                    adj[i].Add(targetIdx);
            }
        }

        var disc = new int[n];
        var low = new int[n];
        var onStack = new bool[n];
        var compId = new int[n];
        Array.Fill(disc, -1);
        Array.Fill(compId, -1);
        var stack = new Stack<int>();
        var sccs = new List<List<int>>();
        var timer = 0;

        void Dfs(int u)
        {
            disc[u] = low[u] = timer++;
            stack.Push(u);
            onStack[u] = true;

            foreach (var v in adj[u])
            {
                if (disc[v] == -1)
                {
                    Dfs(v);
                    low[u] = Math.Min(low[u], low[v]);
                }
                else if (onStack[v])
                {
                    low[u] = Math.Min(low[u], disc[v]);
                }
            }

            if (low[u] == disc[u])
            {
                var id = sccs.Count;
                var members = new List<int>();
                while (true)
                {
                    var w = stack.Pop();
                    onStack[w] = false;
                    compId[w] = id;
                    members.Add(w);
                    if (w == u)
                        break;
                }
                sccs.Add(members);
            }
        }

        for (var i = 0; i < n; i++)
        {
            if (disc[i] == -1)
                Dfs(i);
        }

        for (var c = 0; c < sccs.Count; c++)
        {
            var members = sccs[c];
            var hasSelfLoop = members.Count == 1 && adj[members[0]].Contains(members[0]);
            var hasCycle = members.Count > 1 || hasSelfLoop;
            if (!hasCycle)
                continue;

            var hasExit = false;
            foreach (var u in members)
            {
                foreach (var v in adj[u])
                {
                    if (compId[v] != c)
                    {
                        hasExit = true;
                        break;
                    }
                }
                if (hasExit)
                    break;
            }

            if (!hasExit)
            {
                var phaseNames = string.Join(" -> ", members.Select(idx => graph.Phases[idx].Id).OrderBy(static x => x, StringComparer.Ordinal));
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INESCAPABLE-CYCLE",
                    $"Inescapable cycle detected across phases [{phaseNames}] with no exit transition to a terminal or subsequent phase.",
                    phaseNames,
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["phases"] = phaseNames }));
            }
        }
    }

    private static void ValidateDuplicateTransitions(TimelinePhaseGraph graph, List<ValidationFinding> findings)
    {
        foreach (var phase in graph.Phases)
        {
            var seen = new Dictionary<string, TimelinePhaseTransition>(StringComparer.Ordinal);
            foreach (var tr in phase.Transitions)
            {
                var key = BuildTriggerIdentityKey(tr.Trigger);
                if (seen.TryGetValue(key, out var prev))
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L2,
                        ValidationSeverity.Error,
                        "L2-DUPLICATE-TRANSITION",
                        $"Phase '{phase.Id}' has duplicate or conflicting transitions with identical trigger '{key}' (targets: '{prev.TargetPhaseId}' and '{tr.TargetPhaseId}').",
                        phase.Id,
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["phaseId"] = phase.Id, ["trigger"] = key }));
                }
                else
                {
                    seen[key] = tr;
                }
            }
        }
    }

    private static void ValidateOverlappingSyncPoints(TimelinePhaseGraph graph, List<ValidationFinding> findings)
    {
        foreach (var phase in graph.Phases)
        {
            var byTrigger = new Dictionary<string, List<TimelinePhaseSyncPoint>>(StringComparer.Ordinal);
            foreach (var sync in phase.SyncPoints)
            {
                var key = BuildTriggerIdentityKey(sync.Trigger);
                if (!byTrigger.TryGetValue(key, out var list))
                {
                    list = [];
                    byTrigger[key] = list;
                }
                list.Add(sync);
            }

            foreach (var (triggerDesc, list) in byTrigger)
            {
                if (list.Count <= 1)
                    continue;

                list.Sort(static (a, b) => (a.ExpectedOffsetMs - a.WindowBeforeMs).CompareTo(b.ExpectedOffsetMs - b.WindowBeforeMs));
                for (var i = 1; i < list.Count; i++)
                {
                    var prev = list[i - 1];
                    var curr = list[i];
                    var prevStart = prev.ExpectedOffsetMs - prev.WindowBeforeMs;
                    var prevEnd = prev.ExpectedOffsetMs + prev.WindowAfterMs;
                    var currStart = curr.ExpectedOffsetMs - curr.WindowBeforeMs;
                    var currEnd = curr.ExpectedOffsetMs + curr.WindowAfterMs;

                    if (Math.Max(prevStart, currStart) <= Math.Min(prevEnd, currEnd))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L2,
                            ValidationSeverity.Error,
                            "L2-OVERLAPPING-SYNCPOINT",
                            $"Phase '{phase.Id}' has overlapping syncPoint windows [{prevStart}..{prevEnd}] and [{currStart}..{currEnd}] for trigger '{triggerDesc}'.",
                            phase.Id,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["phaseId"] = phase.Id, ["trigger"] = triggerDesc }));
                    }
                }
            }
        }
    }

    private static void ValidatePacketOnlyTriggerFallbacks(TimelinePhaseGraph graph, List<ValidationFinding> findings)
    {
        foreach (var phase in graph.Phases)
        {
            foreach (var tr in phase.Transitions)
            {
                if (!ContainsPacketOnlyTrigger(tr.Trigger))
                    continue;

                var hasInlineAnyFallback = HasCastOrEffectFallbackInAny(tr.Trigger);
                var hasSiblingFallback = phase.Transitions.Any(other =>
                    !ReferenceEquals(other, tr)
                    && string.Equals(other.TargetPhaseId, tr.TargetPhaseId, StringComparison.Ordinal)
                    && ContainsCastOrEffect(other.Trigger));

                if (!hasInlineAnyFallback && !hasSiblingFallback)
                {
                    var triggerText = tr.Trigger.Describe();
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L2,
                        ValidationSeverity.Warning,
                        "L2-PACKET-ONLY-TRIGGER-NO-FALLBACK",
                        $"Phase '{phase.Id}' transition to '{tr.TargetPhaseId}' uses packet-only trigger '{triggerText}' without an 'any(..., ability-cast|action-effect)' or cast fallback.",
                        phase.Id,
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["phaseId"] = phase.Id, ["trigger"] = triggerText }));
                }
            }
        }
    }

    private static bool ContainsPacketOnlyTrigger(TimelinePhaseTrigger trigger)
    {
        if (trigger.Kind is TimelinePhaseTriggerKind.Headmarker
            or TimelinePhaseTriggerKind.Tether
            or TimelinePhaseTriggerKind.MapEffect
            or TimelinePhaseTriggerKind.DirectorUpdate
            or TimelinePhaseTriggerKind.ActionTimeline)
        {
            return true;
        }

        foreach (var child in trigger.Children)
        {
            if (ContainsPacketOnlyTrigger(child))
                return true;
        }

        return false;
    }

    private static bool HasCastOrEffectFallbackInAny(TimelinePhaseTrigger trigger)
    {
        if (trigger.Kind == TimelinePhaseTriggerKind.Any)
        {
            foreach (var child in trigger.Children)
            {
                if (ContainsCastOrEffect(child))
                    return true;
            }
        }

        foreach (var child in trigger.Children)
        {
            if (HasCastOrEffectFallbackInAny(child))
                return true;
        }

        return false;
    }

    private static bool ContainsCastOrEffect(TimelinePhaseTrigger trigger)
    {
        if (trigger.Kind is TimelinePhaseTriggerKind.AbilityCast or TimelinePhaseTriggerKind.ActionEffect)
            return true;

        foreach (var child in trigger.Children)
        {
            if (ContainsCastOrEffect(child))
                return true;
        }

        return false;
    }

    private static void ValidateWeatherChangedTriggers(TimelinePhaseGraph graph, List<ValidationFinding> findings)
    {
        foreach (var phase in graph.Phases)
        {
            if (phase.EntryTrigger is not null)
                ValidateWeatherTrigger(phase.Id, phase.EntryTrigger, findings);

            foreach (var tr in phase.Transitions)
                ValidateWeatherTrigger(phase.Id, tr.Trigger, findings);

            foreach (var sp in phase.SyncPoints)
                ValidateWeatherTrigger(phase.Id, sp.Trigger, findings);
        }
    }

    private static void ValidateWeatherTrigger(string phaseId, TimelinePhaseTrigger trigger, List<ValidationFinding> findings)
    {
        if (trigger.Kind == TimelinePhaseTriggerKind.WeatherChanged && trigger.WeatherId is null or 0)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L2,
                ValidationSeverity.Error,
                "L2-INVALID-WEATHER-TRIGGER",
                $"Phase '{phaseId}' has a weather-changed trigger without a positive weatherId.",
                phaseId));
        }

        foreach (var child in trigger.Children)
            ValidateWeatherTrigger(phaseId, child, findings);
    }

    private static void ValidateEncounterVariables(
        TimelinePhaseGraph graph,
        TimelineCompiledEncounterPlan encounterPlan,
        List<ValidationFinding> findings)
    {
        var variablesByName = new Dictionary<string, TimelineDeclaredVariable>(encounterPlan.Variables.Count, StringComparer.Ordinal);
        foreach (var v in encounterPlan.Variables)
            variablesByName[v.Name] = v;

        foreach (var phase in graph.Phases)
        {
            if (phase.EntryTrigger is not null)
                ValidateTriggerVariables(phase.Id, phase.EntryTrigger, variablesByName, findings);

            foreach (var tr in phase.Transitions)
                ValidateTriggerVariables(phase.Id, tr.Trigger, variablesByName, findings);

            foreach (var sp in phase.SyncPoints)
                ValidateTriggerVariables(phase.Id, sp.Trigger, variablesByName, findings);
        }
    }

    private static void ValidateTriggerVariables(
        string phaseId,
        TimelinePhaseTrigger trigger,
        Dictionary<string, TimelineDeclaredVariable> variablesByName,
        List<ValidationFinding> findings)
    {
        if (trigger.Kind == TimelinePhaseTriggerKind.Variable)
        {
            var varName = trigger.VariableName;
            if (varName is not null && varName.StartsWith("done_", StringComparison.Ordinal))
                return;

            if (string.IsNullOrWhiteSpace(varName) || !variablesByName.TryGetValue(varName, out var declared))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-UNDECLARED-ENCOUNTER-VARIABLE",
                    $"Phase '{phaseId}' references undeclared encounter variable '{varName ?? "<empty>"}' in trigger '{trigger.Describe()}'.",
                    phaseId));
                return;
            }

            if (trigger.VariableValue is not null
                && !declared.AllowedValues.Contains(trigger.VariableValue, StringComparer.Ordinal))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-ENCOUNTER-VARIABLE-VALUE",
                    $"Phase '{phaseId}' references variable '{varName}' with value '{trigger.VariableValue}', which is outside declared AllowedValues [{string.Join(", ", declared.AllowedValues)}].",
                    phaseId));
            }
            return;
        }

        foreach (var child in trigger.Children)
            ValidateTriggerVariables(phaseId, child, variablesByName, findings);
    }

    private static void ValidateTrueNorthGuidance(
        TimelinePositionalScriptPlan positionalPlan,
        List<ValidationFinding> findings)
    {
        if (!positionalPlan.HasAny)
            return;

        foreach (var r in positionalPlan.RawReservations)
        {
            var location = TimelinePositionalScriptAnalyzer.FormatSpan(r.SourceSpan);
            if (r.RawMinCharges is { } minCharges
                && (minCharges < 1 || minCharges > JobActionPositional.TrueNorthMaxCharges))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-TRUE-NORTH-RESERVATION",
                    $"ReserveTrueNorth in '{r.ScriptClassName}.{r.MethodName}' has minCharges={minCharges} (must be in [1..{JobActionPositional.TrueNorthMaxCharges}]).",
                    location,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["minCharges"] = minCharges.ToString(CultureInfo.InvariantCulture),
                    }));
            }

            if (r.UntilPhaseOffsetMs is < 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-TRUE-NORTH-RESERVATION",
                    $"ReserveTrueNorth in '{r.ScriptClassName}.{r.MethodName}' has negative untilPhaseOffsetMs={r.UntilPhaseOffsetMs.Value} (must be >= 0).",
                    location,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["untilPhaseOffsetMs"] = r.UntilPhaseOffsetMs.Value.ToString(CultureInfo.InvariantCulture),
                    }));
            }
        }

        foreach (var w in positionalPlan.RawPlannedWindows)
        {
            var location = TimelinePositionalScriptAnalyzer.FormatSpan(w.SourceSpan);
            if (w.StartOffsetMs is < 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-TRUE-NORTH-WINDOW",
                    $"PlanTrueNorthWindow in '{w.ScriptClassName}.{w.MethodName}' has negative startOffsetMs={w.StartOffsetMs.Value} (must be >= 0).",
                    location,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["startOffsetMs"] = w.StartOffsetMs.Value.ToString(CultureInfo.InvariantCulture),
                    }));
            }

            if (w.DurationMs is <= 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-TRUE-NORTH-WINDOW",
                    $"PlanTrueNorthWindow in '{w.ScriptClassName}.{w.MethodName}' has non-positive durationMs={w.DurationMs.Value} (must be > 0).",
                    location,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["durationMs"] = w.DurationMs.Value.ToString(CultureInfo.InvariantCulture),
                    }));
            }

            if (w.RawRequiredCharges is { } reqCharges
                && (reqCharges < 1 || reqCharges > JobActionPositional.TrueNorthMaxCharges))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-TRUE-NORTH-WINDOW",
                    $"PlanTrueNorthWindow in '{w.ScriptClassName}.{w.MethodName}' has requiredCharges={reqCharges} (must be in [1..{JobActionPositional.TrueNorthMaxCharges}]).",
                    location,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["requiredCharges"] = reqCharges.ToString(CultureInfo.InvariantCulture),
                    }));
            }

            if (w.HasInvalidMode)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-TRUE-NORTH-WINDOW",
                    $"PlanTrueNorthWindow in '{w.ScriptClassName}.{w.MethodName}' specifies invalid PositionalLockMode '{w.RawModeExpression}'.",
                    location));
            }
        }

        foreach (var p in positionalPlan.RawPolicies)
        {
            var location = TimelinePositionalScriptAnalyzer.FormatSpan(p.SourceSpan);
            if (p.HasInvalidMode)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-TRUE-NORTH-POLICY",
                    $"SetTrueNorthPolicy in '{p.ScriptClassName}.{p.MethodName}' specifies invalid TimelineTrueNorthPolicy '{p.RawModeExpression}'.",
                    location));
            }

            if (p.TtlMs is <= 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L2,
                    ValidationSeverity.Error,
                    "L2-INVALID-TRUE-NORTH-POLICY",
                    $"SetTrueNorthPolicy in '{p.ScriptClassName}.{p.MethodName}' has non-positive ttlMs={p.TtlMs.Value} (must be > 0).",
                    location,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["ttlMs"] = p.TtlMs.Value.ToString(CultureInfo.InvariantCulture),
                    }));
            }
        }
    }

    private static string BuildTriggerIdentityKey(TimelinePhaseTrigger trigger)
    {
        var entityTag = (trigger.EntityDataId, trigger.BnpcNameId) switch
        {
            (null, null) => string.Empty,
            (var ed, var bn) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $" [ed={ed ?? 0},bn={bn ?? 0}]"),
        };

        return trigger.Kind switch
        {
            TimelinePhaseTriggerKind.Time => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"time {trigger.AtMs}ms"),
            TimelinePhaseTriggerKind.HpBelow => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"hp<{trigger.HpPercent:0.##}%{entityTag}"),
            TimelinePhaseTriggerKind.AbilityCast => trigger.CastStage == TimelineCastStage.Finish
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"cast-finish {trigger.ActionId}x{trigger.Occurrence}{entityTag}")
                : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"cast {trigger.ActionId}x{trigger.Occurrence}{entityTag}"),
            TimelinePhaseTriggerKind.ActionEffect => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"effect {trigger.ActionId}x{trigger.Occurrence}{entityTag}"),
            TimelinePhaseTriggerKind.ActorSpawn => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"spawn {trigger.NameId}/{trigger.EntityDataId ?? 0}{entityTag}"),
            TimelinePhaseTriggerKind.ActorDespawn => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"despawn {trigger.NameId}/{trigger.EntityDataId ?? 0}{(trigger.AllCleared ? ":all" : string.Empty)}{entityTag}"),
            TimelinePhaseTriggerKind.TargetableChanged => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"targetable={trigger.Targetable}{entityTag}"),
            TimelinePhaseTriggerKind.VoiceLine => (trigger.Text, trigger.YellId) switch
            {
                (not null, not null) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"line \"{trigger.Text}\" (yell {trigger.YellId.Value})"),
                (null, not null) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"yell {trigger.YellId.Value}"),
                _ => $"line \"{trigger.Text}\"",
            },
            TimelinePhaseTriggerKind.StatusChanged => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"status {trigger.StatusId} {(trigger.StatusGained ? "+" : "-")}{(trigger.MinStacks is { } stacks ? $">={stacks}" : string.Empty)}x{trigger.Occurrence}{entityTag}"),
            TimelinePhaseTriggerKind.Headmarker => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"headmarker {trigger.IconId}x{trigger.Occurrence}{entityTag}"),
            TimelinePhaseTriggerKind.Tether => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"tether {trigger.TetherId}={(trigger.Active ? "on" : "off")}x{trigger.Occurrence}{entityTag}"),
            TimelinePhaseTriggerKind.MapEffect => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"map-effect {trigger.MapIndex}:{trigger.MapState:X8}x{trigger.Occurrence}"),
            TimelinePhaseTriggerKind.DirectorUpdate => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"director {trigger.DirectorUpdateId:X8}{(trigger.DirectorParam1 is { } p1 ? $":{p1:X8}" : string.Empty)}x{trigger.Occurrence}"),
            TimelinePhaseTriggerKind.ActionTimeline => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"action-timeline {trigger.ActionTimelineId}x{trigger.Occurrence}{entityTag}"),
            TimelinePhaseTriggerKind.WeatherChanged => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"weather {trigger.WeatherId ?? 0}x{trigger.Occurrence}"),
            TimelinePhaseTriggerKind.Variable => $"var {trigger.VariableName}={trigger.VariableValue}",
            TimelinePhaseTriggerKind.Any => $"any({string.Join(",", trigger.Children.Select(BuildTriggerIdentityKey))})",
            TimelinePhaseTriggerKind.All => $"all({string.Join(",", trigger.Children.Select(BuildTriggerIdentityKey))})",
            _ => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"unknown({(byte)trigger.Kind}){entityTag}"),
        };
    }
}
