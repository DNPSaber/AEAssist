using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Scripting;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// L4 校验器（受控 C# 脚本入口、编译与性能门禁）：
/// 1. 校验 <c>.job.json</c> 的 <c>scripts[]</c> 相对路径边界与存在性（含内存覆盖脚本）；
/// 2. 复用共享缓存或即时编译脚本并执行 <see cref="TimelineScriptEntryAnalyzer"/>（<c>TLSC007-008</c>）与形状分析（<c>TLSC001-004</c>）；
/// 3. 在隔离可回收 <see cref="TimelineScriptLoadContext"/> 中实例化 <see cref="TimelineScriptHost"/>，
///    跨越已声明阶段喂入 200 帧合成战斗帧并演练全部注册的 <c>Run</c>/<c>Poll</c> 回调，
///    断言零异常、单帧平均耗时 &lt; 0.2ms，并在 <c>Dispose()</c> 后通过 <see cref="WeakReference"/> 验证 ALC 可被完整回收。
/// </summary>
public static class TimelineL4Validator
{
    /// <summary>L4 允许的单帧平均耗时上限（毫秒）。</summary>
    public const double MaxAverageFrameMs = 0.2;

    private const int WarmupFrames = 5;
    private const int MeasuredFrames = 200;

    /// <summary>执行 L4 受控 C# 脚本入口、性能与卸载校验。</summary>
    public static (List<ValidationFinding> Findings, Dictionary<string, double> Metrics) Validate(
        ParsedValidationContext context,
        TimelinePublication? publication,
        AcrCapabilityManifest? manifest,
        string? jobOrigin,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null,
        CompiledTimelineScript? compiledOverride = null)
    {
        var findings = new List<ValidationFinding>();
        var metrics = new Dictionary<string, double>(StringComparer.Ordinal);
        var origin = jobOrigin ?? "<l4>";

        var hasEncounterScripts = context.EncounterScriptPaths.Count > 0 || context.ResolvedEncounterScriptSources.Count > 0;
        if (hasEncounterScripts)
        {
            ValidateEncounterScripts(context, "<encounter>", findings, metrics);
        }

        if (context.JobRoot is null || string.IsNullOrWhiteSpace(context.AcrId))
            return (findings, metrics);

        var scriptPaths = publication?.ScriptPaths is { Length: > 0 } pubPaths
            ? pubPaths
            : context.ScriptPaths;

        if (scriptPaths.Count == 0 && compiledOverride is null)
            return (findings, metrics);

        var sources = context.ResolvedScriptSources;
        if (sources.Count == 0 && compiledOverride is null)
            sources = ResolveFallbackSources(scriptPaths, context.ScriptOverrides, jobOrigin, origin, findings);

        if (findings.Any(static f => f.Severity == ValidationSeverity.Error) || (sources.Count == 0 && compiledOverride is null))
            return (findings, metrics);

        string? ownTempCacheDir = null;
        var cacheDir = context.SharedScriptCacheDir;
        if (string.IsNullOrWhiteSpace(cacheDir))
        {
            ownTempCacheDir = Path.Combine(Path.GetTempPath(), "ae-l4-cache-" + Guid.NewGuid().ToString("N"));
            cacheDir = ownTempCacheDir;
        }

        try
        {
            var compileSuccess = true;
            IReadOnlyList<TimelineScriptDiagnostic> compileDiags = [];

            if (compiledOverride is not null)
            {
                compileDiags = compiledOverride.Warnings;
            }
            else if (context.ScriptCompileAttempted && context.SharedScriptCacheDir is not null)
            {
                compileDiags = context.ScriptCompileDiagnostics;
                compileSuccess = context.ScriptCompileSucceeded;
            }
            else
            {
                var preCompile = TimelineScriptCompiler.CompileOrLoadFromCache(sources, cacheDir, bypassCache: true);
                compileDiags = preCompile.Diagnostics;
                compileSuccess = preCompile.Success && preCompile.Compiled is not null;
                preCompile.Compiled?.Dispose();
            }

            EmitL4CompileDiagnostics(compileDiags, findings);
            if (!compileSuccess)
                return (findings, metrics);

            var ownsCompiled = compiledOverride is null;
            var alcWeakRef = RunSyntheticPlaybackAndDispose(
                sources,
                cacheDir,
                compiledOverride,
                context.Schedule,
                manifest,
                commandSpecs,
                origin,
                findings,
                metrics);

            if (ownsCompiled && alcWeakRef is not null)
            {
                for (var attempt = 0; attempt < 12 && alcWeakRef.IsAlive; attempt++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                metrics["l4AlcUnloaded"] = alcWeakRef.IsAlive ? 0.0 : 1.0;
                if (alcWeakRef.IsAlive)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L4,
                        ValidationSeverity.Error,
                        "L4-ALC-UNLOAD-FAILED",
                        "TimelineScriptLoadContext remained alive after Dispose and GC.",
                        origin));
                }
            }
            else if (!ownsCompiled)
            {
                metrics["l4AlcUnloaded"] = 1.0;
            }
        }
        finally
        {
            if (ownTempCacheDir is not null && Directory.Exists(ownTempCacheDir))
            {
                try { Directory.Delete(ownTempCacheDir, recursive: true); }
                catch { /* 忽略临时缓存清理锁 */ }
            }
        }

        return (findings, metrics);
    }

    private static void EmitL4CompileDiagnostics(
        IReadOnlyList<TimelineScriptDiagnostic> diagnostics,
        List<ValidationFinding> findings)
    {
        foreach (var d in diagnostics)
        {
            var location = string.IsNullOrWhiteSpace(d.FilePath)
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"{d.FilePath}:{Math.Max(1, d.Line)}");

            if (d.Severity == TimelineScriptDiagnosticSeverity.Warning)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Warning,
                    "L4-SCRIPT-WARNING",
                    d.ToString(),
                    location));
            }
            else if (d.Severity == TimelineScriptDiagnosticSeverity.Error)
            {
                var code = d.Code is "TLSC007" or "TLSC008"
                    ? "L4-SCRIPT-ENTRY"
                    : "L4-SCRIPT-COMPILE";
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    code,
                    d.ToString(),
                    location));
            }
        }
    }

    private static IReadOnlyList<TimelineScriptSource> ResolveFallbackSources(
        IReadOnlyList<string> scriptPaths,
        IReadOnlyList<(string RelativePath, string Content)>? scriptOverrides,
        string? jobOrigin,
        string origin,
        List<ValidationFinding> findings)
    {
        var overrideMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (scriptOverrides is not null)
        {
            foreach (var (rel, content) in scriptOverrides)
            {
                if (TimelineDocumentValidator.TryValidateRelativeScriptPath(rel, out var clean, out _))
                    overrideMap[clean] = content ?? string.Empty;
            }
        }

        string? fullJobDir = null;
        string? jobDirWithSep = null;
        if (!string.IsNullOrWhiteSpace(jobOrigin) && File.Exists(jobOrigin))
        {
            fullJobDir = Path.GetDirectoryName(Path.GetFullPath(jobOrigin));
            if (!string.IsNullOrEmpty(fullJobDir))
            {
                jobDirWithSep = fullJobDir.EndsWith(Path.DirectorySeparatorChar)
                    ? fullJobDir
                    : fullJobDir + Path.DirectorySeparatorChar;
            }
        }

        var sources = new List<TimelineScriptSource>(scriptPaths.Count);
        foreach (var rawPath in scriptPaths)
        {
            if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(rawPath, out var normalized, out var reason))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-INVALID-SCRIPT-PATH",
                    $"Invalid script path '{rawPath}': {reason}.",
                    origin));
                continue;
            }

            if (overrideMap.TryGetValue(normalized, out var overrideContent))
            {
                var displayFull = fullJobDir is not null
                    ? Path.GetFullPath(Path.Combine(fullJobDir, normalized))
                    : normalized;
                sources.Add(new TimelineScriptSource(normalized, displayFull, overrideContent));
                continue;
            }

            if (fullJobDir is null || jobDirWithSep is null)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-JOB-PATH-REQUIRED",
                    "Cannot resolve relative 'scripts[]' paths without an on-disk .job.json path or ScriptOverrides.",
                    origin));
                continue;
            }

            var fullPath = Path.GetFullPath(Path.Combine(fullJobDir, normalized));
            if (!fullPath.StartsWith(jobDirWithSep, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-INVALID-SCRIPT-PATH",
                    $"Script path '{rawPath}' escapes timeline directory.",
                    origin));
                continue;
            }

            if (!File.Exists(fullPath))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-SCRIPT-NOT-FOUND",
                    $"Referenced script file '{normalized}' does not exist.",
                    fullPath));
                continue;
            }

            sources.Add(new TimelineScriptSource(normalized, fullPath, File.ReadAllText(fullPath)));
        }

        return sources;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference? RunSyntheticPlaybackAndDispose(
        IReadOnlyList<TimelineScriptSource> sources,
        string cacheDir,
        CompiledTimelineScript? compiledOverride,
        TimelineSchedule? schedule,
        AcrCapabilityManifest? manifest,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs,
        string origin,
        List<ValidationFinding> findings,
        Dictionary<string, double> metrics)
    {
        CompiledTimelineScript? compiled = compiledOverride;
        var ownsCompiled = compiledOverride is null;

        if (compiled is null)
        {
            var loadResult = TimelineScriptCompiler.CompileOrLoadFromCache(sources, cacheDir, bypassCache: false);
            if (!loadResult.Success || loadResult.Compiled is null)
            {
                EmitL4CompileDiagnostics(loadResult.Diagnostics, findings);
                return null;
            }
            compiled = loadResult.Compiled;
        }

        WeakReference? alcWeakRef = ownsCompiled ? compiled.CreateLoadContextWeakReference() : null;
        try
        {
            if (compiled.Metadata.ScriptClassNames.Count == 0 || compiled.Scripts.Count == 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-SCRIPT-MISSING-CLASS",
                    "Compiled script assembly contains no public ITimelineJobScript class.",
                    origin));
                return alcWeakRef;
            }

            var extraction = TimelineScriptPlanExtractor.Extract(compiled, schedule);
            if (!extraction.Success || extraction.Plan is null)
            {
                // Plan diagnostics are reported by L2; still surface a summary if L4 ran standalone.
                foreach (var pd in extraction.Diagnostics)
                {
                    if (pd.Severity == TimelinePlanDiagnosticSeverity.Error)
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L4,
                            ValidationSeverity.Error,
                            pd.Code,
                            pd.Message,
                            $"{pd.FilePath}:{Math.Max(1, pd.StartLine)}"));
                    }
                }
                return alcWeakRef;
            }

            var jobPlan = extraction.Plan;
            var mutationKeys = manifest is not null
                ? new HashSet<string>(manifest.MutationKeys, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            mutationKeys.Add(FrameworkBurst.Enable);
            mutationKeys.Add(FrameworkBurst.Disable);
            mutationKeys.Add(FrameworkInterrupt.Enable);
            mutationKeys.Add(FrameworkInterrupt.Disable);
            mutationKeys.Add(FrameworkAoe.Enable);
            mutationKeys.Add(FrameworkAoe.Disable);
            var commandNames = manifest is not null
                ? new HashSet<string>(manifest.CommandNames, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            foreach (var hostCmd in FrameworkHostCommands.All)
                commandNames.Add(hostCmd);
            var hotkeyKeys = manifest is not null
                ? new HashSet<string>(manifest.HotkeyKeys, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);

            IReadOnlyDictionary<string, CommandSpec>? effectiveCommandSpecs = commandSpecs;
            if (commandSpecs is not null)
            {
                Dictionary<string, CommandSpec>? merged = null;
                foreach (var hostCmd in FrameworkHostCommands.All)
                {
                    if (!commandSpecs.ContainsKey(hostCmd) && FrameworkHostCommands.TryGetSpec(hostCmd) is { } hostSpec)
                    {
                        merged ??= new Dictionary<string, CommandSpec>(commandSpecs, StringComparer.Ordinal);
                        merged[hostCmd] = hostSpec;
                    }
                }
                if (merged is not null)
                    effectiveCommandSpecs = merged;
            }

            var hostWarnings = new List<string>();
            using var host = new TimelineScriptHost(
                jobPlan,
                schedule,
                mutationKeys,
                commandNames,
                hotkeyKeys,
                logInfo: static _ => { },
                logWarning: msg => hostWarnings.Add(msg),
                commandSpecs: effectiveCommandSpecs);

            metrics["l4ScriptCount"] = compiled.Scripts.Count;

            var party = new PartyMemberSnapshot[]
            {
                new(1, 1, JobId.Bard, 100, 95_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps, IsTargetable = true },
                new(2, 2, JobId.Warrior, 100, 72_000, 100_000, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true },
                new(3, 3, JobId.WhiteMage, 100, 88_000, 100_000, 10_000, 10_000, false) { Role = JobRole.Healer, IsTargetable = true },
            };
            var entities = new EntitySnapshot[]
            {
                new(10, 9001, CombatEntityCategory.Hostile, new Vector3(0, 0, 2.5f), 1f, 0f, false, false, null, null, true, true, false, true, 8_500_000, 10_000_000, null, null, 1, true) { IsBoss = true },
            };
            var statuses = new StatusSnapshot[]
            {
                new(1001, 2, 10, 8_000, 0),
            };

            var phases = CollectSyntheticPhases(jobPlan, schedule);
            var actionCallbacks = new List<TimelineActionCallback>();
            var pollingCallbacks = new List<TimelinePollingCallback>();
            var prePullActionCallbacks = new List<TimelineActionCallback>();
            var prePullPollingCallbacks = new List<TimelinePollingCallback>();
            long sampleCountdownMs = 1_000L;
            foreach (var w in jobPlan.Watches)
            {
                if (w.Kind is TimelineWatchKind.Countdown or TimelineWatchKind.PullInit)
                {
                    if (w.Kind == TimelineWatchKind.Countdown && w.CountdownRemainingMs > 0)
                        sampleCountdownMs = w.CountdownRemainingMs;
                    if (w.ActionCallback is not null)
                        prePullActionCallbacks.Add(w.ActionCallback);
                    if (w.PollingCallback is not null)
                        prePullPollingCallbacks.Add(w.PollingCallback);
                    continue;
                }

                if (w.ActionCallback is not null)
                    actionCallbacks.Add(w.ActionCallback);
                if (w.PollingCallback is not null)
                    pollingCallbacks.Add(w.PollingCallback);
            }

            // 预热 JIT，防止冷启动编译影响单帧平均耗时门禁。
            ExecuteSyntheticBurst(host, WarmupFrames, phases, party, entities, statuses, actionCallbacks, pollingCallbacks, prePullActionCallbacks, prePullPollingCallbacks, sampleCountdownMs);
            host.ClearBufferedOutputs();
            host.ResetRun();
            hostWarnings.Clear();

            var startTicks = Stopwatch.GetTimestamp();
            ExecuteSyntheticBurst(host, MeasuredFrames, phases, party, entities, statuses, actionCallbacks, pollingCallbacks, prePullActionCallbacks, prePullPollingCallbacks, sampleCountdownMs);
            var elapsedTicks = Stopwatch.GetTimestamp() - startTicks;
            var avgFrameMs = (elapsedTicks * 1000.0 / Stopwatch.Frequency) / MeasuredFrames;
            metrics["l4AvgFrameMs"] = avgFrameMs;

            if (host.IsTripped)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-RUNTIME-EXCEPTION",
                    $"Script circuit breaker tripped during synthetic playback: {host.TripReason}.",
                    origin));
            }

            foreach (var warn in hostWarnings)
            {
                if (warn.Contains(" threw ", StringComparison.Ordinal))
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L4,
                        ValidationSeverity.Error,
                        "L4-RUNTIME-EXCEPTION",
                        warn,
                        origin));
                }
                else if (manifest is not null && warn.Contains("Dropped undeclared ", StringComparison.Ordinal))
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L4,
                        ValidationSeverity.Error,
                        "L4-UNDECLARED-CAPABILITY",
                        warn,
                        origin));
                }
            }

            if (avgFrameMs >= MaxAverageFrameMs)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-FRAME-TIME-EXCEEDED",
                    $"Average script frame time {avgFrameMs:F4}ms exceeds L4 gate (< {MaxAverageFrameMs:F2}ms).",
                    origin,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["avgMs"] = avgFrameMs.ToString("F4", CultureInfo.InvariantCulture),
                        ["budgetMs"] = MaxAverageFrameMs.ToString("F2", CultureInfo.InvariantCulture),
                    }));
            }

            return alcWeakRef;
        }
        finally
        {
            if (ownsCompiled)
                compiled.Dispose();
        }
    }

    private static string[] CollectSyntheticPhases(TimelineCompiledJobPlan jobPlan, TimelineSchedule? schedule)
    {
        var phases = jobPlan.DeclaredPhases
            .Where(static p => !string.IsNullOrWhiteSpace(p) && p != "*")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (phases.Length > 0)
            return phases;

        if (schedule?.PhaseGraph is { Phases.Count: > 0 } graph)
            return graph.Phases.Select(static p => p.Id).ToArray();

        return ["p1"];
    }

    private static void ExecuteSyntheticBurst(
        TimelineScriptHost host,
        int frameCount,
        string[] phases,
        PartyMemberSnapshot[] party,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses,
        List<TimelineActionCallback> actionCallbacks,
        List<TimelinePollingCallback> pollingCallbacks,
        List<TimelineActionCallback> prePullActionCallbacks,
        List<TimelinePollingCallback> prePullPollingCallbacks,
        long sampleCountdownMs)
    {
        var baseFrame = default(CombatFrame) with
        {
            Player = new PlayerSnapshot(1, JobId.Bard, 100, Vector3.Zero, 0f, 95_000, 100_000, 10_000, 10_000, CurrentTargetObjectId: 10),
            CurrentTarget = new CurrentTargetSnapshot(10),
            Party = party,
            Entities = entities,
            Statuses = statuses,
        };

        if (prePullActionCallbacks.Count > 0 || prePullPollingCallbacks.Count > 0)
        {
            var prePullFrame = baseFrame with
            {
                Header = new CombatFrameHeader(9_000, 1, 1),
                Encounter = new EncounterSnapshot(false, null, sampleCountdownMs, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
            };
            host.BeginFrame(in prePullFrame, default, null);
            for (var a = 0; a < prePullActionCallbacks.Count; a++)
                host.InvokeActionCallback(prePullActionCallbacks[a], in prePullFrame);
            for (var p = 0; p < prePullPollingCallbacks.Count; p++)
                _ = host.InvokePollingCallback(prePullPollingCallbacks[p], in prePullFrame);
            host.EndFrame();
            host.ClearBufferedOutputs();
        }

        for (var i = 0; i < frameCount; i++)
        {
            var elapsedMs = i * 100L;
            var phaseIdx = (i * phases.Length) / Math.Max(1, frameCount);
            var phaseId = phases[Math.Clamp(phaseIdx, 0, phases.Length - 1)];
            var phaseState = new TimelinePhaseState(phaseId, elapsedMs, phaseIdx);
            var frame = baseFrame with
            {
                Header = new CombatFrameHeader(10_000 + elapsedMs, 1, 1),
                Encounter = new EncounterSnapshot(true, elapsedMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
            };

            host.BeginFrame(in frame, phaseState, null);

            if (i == 0)
            {
                for (var a = 0; a < actionCallbacks.Count; a++)
                    host.InvokeActionCallback(actionCallbacks[a], in frame);
            }

            for (var p = 0; p < pollingCallbacks.Count; p++)
                _ = host.InvokePollingCallback(pollingCallbacks[p], in frame);

            host.EndFrame();
            host.ClearBufferedOutputs();
        }
    }

    private static void ValidateEncounterScripts(
        ParsedValidationContext context,
        string origin,
        List<ValidationFinding> findings,
        Dictionary<string, double> metrics)
    {
        var sources = context.ResolvedEncounterScriptSources;
        if (sources.Count == 0)
            return;

        string? ownTempCacheDir = null;
        var cacheDir = context.SharedEncounterScriptCacheDir;
        if (string.IsNullOrWhiteSpace(cacheDir))
        {
            ownTempCacheDir = Path.Combine(Path.GetTempPath(), "ae-l4-enc-cache-" + Guid.NewGuid().ToString("N"));
            cacheDir = ownTempCacheDir;
        }

        try
        {
            bool compileSuccess;
            IReadOnlyList<TimelineScriptDiagnostic> compileDiags;

            if (context.EncounterScriptCompileAttempted && context.SharedEncounterScriptCacheDir is not null)
            {
                compileDiags = context.EncounterScriptCompileDiagnostics;
                compileSuccess = context.EncounterScriptCompileSucceeded;
            }
            else
            {
                var preCompile = TimelineScriptCompiler.CompileOrLoadFromCache(
                    sources,
                    cacheDir,
                    TimelineScriptKind.Encounter,
                    bypassCache: true);
                compileDiags = preCompile.Diagnostics;
                compileSuccess = preCompile.Success && preCompile.Compiled is not null;
                preCompile.Compiled?.Dispose();
            }

            EmitL4CompileDiagnostics(compileDiags, findings);
            if (!compileSuccess)
                return;

            var alcWeakRef = RunEncounterSyntheticPlaybackAndDispose(
                sources,
                cacheDir,
                context.Schedule,
                origin,
                findings,
                metrics);

            if (alcWeakRef is not null)
            {
                for (var attempt = 0; attempt < 12 && alcWeakRef.IsAlive; attempt++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                var unloaded = alcWeakRef.IsAlive ? 0.0 : 1.0;
                metrics["l4EncounterAlcUnloaded"] = unloaded;
                metrics["l4AlcUnloaded"] = unloaded;
                if (alcWeakRef.IsAlive)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L4,
                        ValidationSeverity.Error,
                        "L4-ALC-UNLOAD-FAILED",
                        "Encounter TimelineScriptLoadContext remained alive after Dispose and GC.",
                        origin));
                }
            }
        }
        finally
        {
            if (ownTempCacheDir is not null && Directory.Exists(ownTempCacheDir))
            {
                try { Directory.Delete(ownTempCacheDir, recursive: true); }
                catch { }
            }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference? RunEncounterSyntheticPlaybackAndDispose(
        IReadOnlyList<TimelineScriptSource> sources,
        string cacheDir,
        TimelineSchedule? schedule,
        string origin,
        List<ValidationFinding> findings,
        Dictionary<string, double> metrics)
    {
        var loadResult = TimelineScriptCompiler.CompileOrLoadFromCache(
            sources,
            cacheDir,
            TimelineScriptKind.Encounter,
            bypassCache: false);
        if (!loadResult.Success || loadResult.Compiled is null)
        {
            EmitL4CompileDiagnostics(loadResult.Diagnostics, findings);
            return null;
        }

        var compiled = loadResult.Compiled;
        WeakReference alcWeakRef = compiled.CreateLoadContextWeakReference();
        try
        {
            if (compiled.Metadata.ScriptClassNames.Count == 0 || compiled.EncounterScripts.Count == 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-SCRIPT-MISSING-CLASS",
                    "Compiled encounter script assembly contains no public ITimelineEncounterScript class.",
                    origin));
                return alcWeakRef;
            }

            var extraction = TimelineEncounterPlanExtractor.Extract(compiled, schedule);
            if (!extraction.Success || extraction.Plan is null)
            {
                foreach (var pd in extraction.Diagnostics)
                {
                    if (pd.Severity == TimelinePlanDiagnosticSeverity.Error)
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L4,
                            ValidationSeverity.Error,
                            pd.Code,
                            pd.Message,
                            $"{pd.FilePath}:{Math.Max(1, pd.StartLine)}"));
                    }
                }
                return alcWeakRef;
            }

            var encounterPlan = extraction.Plan;
            var hostWarnings = new List<string>();
            using var host = new EncounterSensorHost(
                encounterPlan,
                schedule,
                logInfo: static _ => { },
                logWarning: msg => hostWarnings.Add(msg));

            metrics["l4EncounterScriptCount"] = compiled.EncounterScripts.Count;

            var party = new PartyMemberSnapshot[]
            {
                new(1, 1, JobId.Bard, 100, 95_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps, IsTargetable = true },
                new(2, 2, JobId.Warrior, 100, 72_000, 100_000, 10_000, 10_000, false) { Role = JobRole.Tank, IsTargetable = true },
                new(3, 3, JobId.WhiteMage, 100, 88_000, 100_000, 10_000, 10_000, false) { Role = JobRole.Healer, IsTargetable = true },
            };
            var entities = new EntitySnapshot[]
            {
                new(10, 9001, CombatEntityCategory.Hostile, new Vector3(0, 0, 2.5f), 1f, 0f, false, false, null, null, true, true, false, true, 8_500_000, 10_000_000, null, null, 1, true) { IsBoss = true },
            };
            var statuses = new StatusSnapshot[]
            {
                new(1001, 2, 10, 8_000, 0),
            };

            var phases = CollectSyntheticEncounterPhases(encounterPlan, schedule);
            var observeCallbacks = new List<TimelineEncounterSensorCallback>();
            foreach (var s in encounterPlan.Sensors)
            {
                if (s.ObserveCallback is not null)
                    observeCallbacks.Add(s.ObserveCallback);
            }

            ExecuteEncounterSyntheticBurst(host, WarmupFrames, phases, party, entities, statuses, observeCallbacks);
            host.ResetState();
            hostWarnings.Clear();

            var startTicks = Stopwatch.GetTimestamp();
            ExecuteEncounterSyntheticBurst(host, MeasuredFrames, phases, party, entities, statuses, observeCallbacks);
            var elapsedTicks = Stopwatch.GetTimestamp() - startTicks;
            var avgFrameMs = (elapsedTicks * 1000.0 / Stopwatch.Frequency) / MeasuredFrames;
            metrics["l4EncounterAvgFrameMs"] = avgFrameMs;
            if (!metrics.ContainsKey("l4AvgFrameMs"))
                metrics["l4AvgFrameMs"] = avgFrameMs;

            if (host.IsTripped)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-RUNTIME-EXCEPTION",
                    $"Encounter sensor circuit breaker tripped during synthetic playback: {host.TripReason}.",
                    origin));
            }

            foreach (var warn in hostWarnings)
            {
                if (warn.Contains(" threw ", StringComparison.Ordinal))
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L4,
                        ValidationSeverity.Error,
                        "L4-RUNTIME-EXCEPTION",
                        warn,
                        origin));
                }
            }

            if (avgFrameMs >= MaxAverageFrameMs)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L4,
                    ValidationSeverity.Error,
                    "L4-FRAME-TIME-EXCEEDED",
                    $"Average encounter sensor frame time {avgFrameMs:F4}ms exceeds L4 gate (< {MaxAverageFrameMs:F2}ms).",
                    origin));
            }

            return alcWeakRef;
        }
        finally
        {
            compiled.Dispose();
        }
    }

    private static string[] CollectSyntheticEncounterPhases(TimelineCompiledEncounterPlan encounterPlan, TimelineSchedule? schedule)
    {
        var phases = encounterPlan.DeclaredPhases
            .Where(static p => !string.IsNullOrWhiteSpace(p) && p != "*")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (phases.Length > 0)
            return phases;

        if (schedule?.PhaseGraph is { Phases.Count: > 0 } graph)
            return graph.Phases.Select(static p => p.Id).ToArray();

        return ["p1"];
    }

    private static void ExecuteEncounterSyntheticBurst(
        EncounterSensorHost host,
        int frameCount,
        string[] phases,
        PartyMemberSnapshot[] party,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses,
        List<TimelineEncounterSensorCallback> observeCallbacks)
    {
        var baseFrame = default(CombatFrame) with
        {
            Player = new PlayerSnapshot(1, JobId.Bard, 100, Vector3.Zero, 0f, 95_000, 100_000, 10_000, 10_000, CurrentTargetObjectId: 10),
            CurrentTarget = new CurrentTargetSnapshot(10),
            Party = party,
            Entities = entities,
            Statuses = statuses,
        };

        for (var i = 0; i < frameCount; i++)
        {
            var elapsedMs = i * 100L;
            var phaseIdx = (i * phases.Length) / Math.Max(1, frameCount);
            var phaseId = phases[Math.Clamp(phaseIdx, 0, phases.Length - 1)];
            var phaseState = new TimelinePhaseState(phaseId, elapsedMs, phaseIdx);
            var frame = baseFrame with
            {
                Header = new CombatFrameHeader(10_000 + elapsedMs, 1, 1),
                Encounter = new EncounterSnapshot(true, elapsedMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
            };

            host.BeginFrame(in frame, phaseState, null);
            for (var o = 0; o < observeCallbacks.Count; o++)
                host.InvokeObserve(observeCallbacks[o], in frame);
            host.EndFrame();
        }
    }
}
