using System.Globalization;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>从职业时间轴脚本中静态提取的单条 <c>ReserveTrueNorth</c> 调用。</summary>
public sealed record ExtractedTrueNorthReservation(
    string ScriptClassName,
    string MethodName,
    TimelineSourceSpan SourceSpan,
    long? RawMinCharges,
    long? UntilPhaseOffsetMs,
    long? PriorityPotency,
    bool? PhaseBound,
    string? PhaseId = null,
    long? WatchTriggerOffsetMs = null,
    string? EventId = null,
    bool IsConditional = true,
    PartyPositionMask AllowedPositions = PartyPositionMask.All,
    IReadOnlyList<string>? OnceGuardFlags = null)
{
    /// <summary>归一化后的有效预留层数（非合法常量时回退 1）。</summary>
    public byte EffectiveMinCharges => RawMinCharges is >= 1 and <= JobActionPositional.TrueNorthMaxCharges
        ? (byte)RawMinCharges.Value
        : (byte)1;
}

/// <summary>从职业时间轴脚本中静态提取的单条 <c>PlanTrueNorthWindow</c> 调用。</summary>
public sealed record ExtractedTrueNorthWindow(
    string ScriptClassName,
    string MethodName,
    TimelineSourceSpan SourceSpan,
    long? StartOffsetMs,
    long? DurationMs,
    PositionalLockMode? Mode,
    bool HasInvalidMode,
    string? RawModeExpression,
    long? RawRequiredCharges,
    long? PotencyWeight,
    bool? PhaseBound,
    string? PhaseId = null,
    long? WatchTriggerOffsetMs = null,
    string? EventId = null,
    bool IsConditional = true,
    PartyPositionMask AllowedPositions = PartyPositionMask.All,
    IReadOnlyList<string>? OnceGuardFlags = null)
{
    /// <summary>归一化后的有效需求层数（非合法常量时回退 1）。</summary>
    public byte EffectiveRequiredCharges => RawRequiredCharges is >= 1 and <= JobActionPositional.TrueNorthMaxCharges
        ? (byte)RawRequiredCharges.Value
        : (byte)1;
}

/// <summary>从职业时间轴脚本中静态提取的单条 <c>SetTrueNorthPolicy</c> 调用。</summary>
public sealed record ExtractedTrueNorthPolicy(
    string ScriptClassName,
    string MethodName,
    TimelineSourceSpan SourceSpan,
    TimelineTrueNorthPolicy? Mode,
    bool HasInvalidMode,
    string? RawModeExpression,
    long? TtlMs,
    bool? PhaseBound,
    string? PhaseId = null,
    long? WatchTriggerOffsetMs = null,
    string? EventId = null);

/// <summary>从职业脚本源码静态提取的真北/身位引导调用计划（源码级原始列表 + 按监听绑定展开列表）。</summary>
public sealed record TimelinePositionalScriptPlan(
    IReadOnlyList<ExtractedTrueNorthReservation> RawReservations,
    IReadOnlyList<ExtractedTrueNorthWindow> RawPlannedWindows,
    IReadOnlyList<ExtractedTrueNorthPolicy> RawPolicies,
    IReadOnlyList<ExtractedTrueNorthReservation> WatchBoundReservations,
    IReadOnlyList<ExtractedTrueNorthWindow> WatchBoundPlannedWindows,
    IReadOnlyList<ExtractedTrueNorthPolicy> WatchBoundPolicies)
{
    /// <summary>空提取计划。</summary>
    public static TimelinePositionalScriptPlan Empty { get; } = new([], [], [], [], [], []);

    /// <summary>是否存在任意脚本真北引导调用。</summary>
    public bool HasAny =>
        RawReservations.Count > 0
        || RawPlannedWindows.Count > 0
        || RawPolicies.Count > 0;
}

/// <summary>校验报告中输出的副本轴身位锁窗摘要项。</summary>
public sealed record PositionalEncounterLockProjection(
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("phaseId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PhaseId,
    [property: JsonPropertyName("eventId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EventId,
    [property: JsonPropertyName("offsetMs")] long OffsetMs,
    [property: JsonPropertyName("durationMs")] long DurationMs,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("requiredCharges")] byte RequiredCharges,
    [property: JsonPropertyName("potencyWeight")] ushort PotencyWeight,
    [property: JsonPropertyName("reason"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason = null);

/// <summary>校验报告中输出的脚本 <c>PlanTrueNorthWindow</c> 摘要项。</summary>
public sealed record TrueNorthWindowProjection(
    [property: JsonPropertyName("phaseId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PhaseId,
    [property: JsonPropertyName("startOffsetMs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? StartOffsetMs,
    [property: JsonPropertyName("durationMs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? DurationMs,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("requiredCharges"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? RequiredCharges,
    [property: JsonPropertyName("potencyWeight"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PotencyWeight,
    [property: JsonPropertyName("phaseBound"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? PhaseBound,
    [property: JsonPropertyName("location")] string Location);

/// <summary>校验报告中输出的脚本 <c>ReserveTrueNorth</c> 摘要项。</summary>
public sealed record TrueNorthReservationProjection(
    [property: JsonPropertyName("phaseId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PhaseId,
    [property: JsonPropertyName("minCharges"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? MinCharges,
    [property: JsonPropertyName("untilPhaseOffsetMs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? UntilPhaseOffsetMs,
    [property: JsonPropertyName("priorityPotency"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? PriorityPotency,
    [property: JsonPropertyName("phaseBound"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? PhaseBound,
    [property: JsonPropertyName("location")] string Location);

/// <summary>校验报告中输出的脚本 <c>SetTrueNorthPolicy</c> 摘要项。</summary>
public sealed record TrueNorthPolicyProjection(
    [property: JsonPropertyName("phaseId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PhaseId,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("ttlMs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? TtlMs,
    [property: JsonPropertyName("phaseBound"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? PhaseBound,
    [property: JsonPropertyName("location")] string Location);

/// <summary>校验报告与计划投影中的近战身位/真北引导汇总段。</summary>
public sealed record TimelinePositionalPlanSummary(
    [property: JsonPropertyName("encounterLocks")] IReadOnlyList<PositionalEncounterLockProjection> EncounterLocks,
    [property: JsonPropertyName("plannedWindows")] IReadOnlyList<TrueNorthWindowProjection> PlannedWindows,
    [property: JsonPropertyName("reservations")] IReadOnlyList<TrueNorthReservationProjection> Reservations,
    [property: JsonPropertyName("policies")] IReadOnlyList<TrueNorthPolicyProjection> Policies);

/// <summary>
/// 基于 Roslyn 语法树静态提取职业时间轴脚本对 <see cref="ITimelineJobContext.ReserveTrueNorth"/>、
/// <see cref="ITimelineJobContext.PlanTrueNorthWindow"/> 与 <see cref="ITimelineJobContext.SetTrueNorthPolicy"/> 的调用，
/// 并沿类内私有辅助方法调用图绑定到已提取的 <see cref="TimelineCompiledWatch"/> 阶段与时刻上下文。
/// </summary>
public static class TimelinePositionalScriptAnalyzer
{
    /// <summary>静态扫描脚本源码，提取真北/身位引导调用并关联监听上下文。</summary>
    public static TimelinePositionalScriptPlan Analyze(
        IReadOnlyList<TimelineScriptSource>? sources,
        TimelineCompiledJobPlan? jobPlan = null)
    {
        if (sources is null || sources.Count == 0)
            return TimelinePositionalScriptPlan.Empty;

        var rawReservations = new List<ExtractedTrueNorthReservation>();
        var rawWindows = new List<ExtractedTrueNorthWindow>();
        var rawPolicies = new List<ExtractedTrueNorthPolicy>();

        var callsByClassMethod = new Dictionary<(string ClassName, string MethodName), MethodGuidanceBucket>(ClassMethodComparer.Instance);
        var callGraphByClass = new Dictionary<string, Dictionary<string, HashSet<string>>>(StringComparer.Ordinal);
        var simpleNameToFullClassNames = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        for (var s = 0; s < sources.Count; s++)
        {
            var source = sources[s];
            if (string.IsNullOrWhiteSpace(source.SourceText))
                continue;

            var tree = CSharpSyntaxTree.ParseText(source.SourceText, path: source.RelativePath);
            var root = tree.GetRoot();

            foreach (var typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                var fullClassName = BuildFullTypeName(typeDecl);
                var simpleClassName = typeDecl.Identifier.ValueText;

                if (!simpleNameToFullClassNames.TryGetValue(simpleClassName, out var fullList))
                {
                    fullList = [];
                    simpleNameToFullClassNames[simpleClassName] = fullList;
                }
                if (!fullList.Contains(fullClassName, StringComparer.Ordinal))
                    fullList.Add(fullClassName);

                var intConsts = CollectTypeLongConstants(typeDecl);
                var boolConsts = CollectTypeBoolConstants(typeDecl);

                if (!callGraphByClass.TryGetValue(fullClassName, out var classGraph))
                {
                    classGraph = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                    callGraphByClass[fullClassName] = classGraph;
                }

                foreach (var method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
                {
                    var methodName = method.Identifier.ValueText;
                    if (!classGraph.TryGetValue(methodName, out var callees))
                    {
                        callees = new HashSet<string>(StringComparer.Ordinal);
                        classGraph[methodName] = callees;
                    }

                    var localInts = CollectLocalLongConstants(method, intConsts);
                    var localBools = CollectLocalBoolConstants(method, boolConsts);

                    foreach (var inv in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
                    {
                        var invokedName = ExtractInvokedMethodName(inv.Expression, out var isMemberAccess);
                        if (string.IsNullOrEmpty(invokedName))
                            continue;

                        if (!isMemberAccess || IsThisAccess(inv.Expression))
                            callees.Add(invokedName);

                        if (string.Equals(invokedName, nameof(ITimelineJobContext.ReserveTrueNorth), StringComparison.Ordinal))
                        {
                            var parsed = ParseReserveTrueNorth(
                                inv,
                                fullClassName,
                                methodName,
                                source.RelativePath,
                                localInts,
                                localBools);
                            rawReservations.Add(parsed);
                            GetOrCreateBucket(callsByClassMethod, fullClassName, methodName).Reservations.Add(parsed);
                        }
                        else if (string.Equals(invokedName, nameof(ITimelineJobContext.PlanTrueNorthWindow), StringComparison.Ordinal))
                        {
                            var parsed = ParsePlanTrueNorthWindow(
                                inv,
                                fullClassName,
                                methodName,
                                source.RelativePath,
                                localInts,
                                localBools);
                            rawWindows.Add(parsed);
                            GetOrCreateBucket(callsByClassMethod, fullClassName, methodName).Windows.Add(parsed);
                        }
                        else if (string.Equals(invokedName, nameof(ITimelineJobContext.SetTrueNorthPolicy), StringComparison.Ordinal))
                        {
                            var parsed = ParseSetTrueNorthPolicy(
                                inv,
                                fullClassName,
                                methodName,
                                source.RelativePath,
                                localInts,
                                localBools);
                            rawPolicies.Add(parsed);
                            GetOrCreateBucket(callsByClassMethod, fullClassName, methodName).Policies.Add(parsed);
                        }
                    }
                }
            }
        }

        if (rawReservations.Count == 0 && rawWindows.Count == 0 && rawPolicies.Count == 0)
            return TimelinePositionalScriptPlan.Empty;

        var boundReservations = new List<ExtractedTrueNorthReservation>();
        var boundWindows = new List<ExtractedTrueNorthWindow>();
        var boundPolicies = new List<ExtractedTrueNorthPolicy>();

        if (jobPlan is not null && jobPlan.Watches.Count > 0)
        {
            var boundReservationSpans = new HashSet<TimelineSourceSpan>();
            var boundWindowSpans = new HashSet<TimelineSourceSpan>();
            var boundPolicySpans = new HashSet<TimelineSourceSpan>();

            foreach (var watch in jobPlan.Watches)
            {
                if (watch.ActionKind is not (TimelineWatchActionKind.Run or TimelineWatchActionKind.Poll))
                    continue;

                var cbMethod = watch.ActionCallback?.Method ?? watch.PollingCallback?.Method;
                if (cbMethod is null)
                    continue;

                var targetClass = ResolveClassName(
                    cbMethod.DeclaringType?.FullName ?? watch.ScriptClassName,
                    cbMethod.DeclaringType?.Name,
                    callGraphByClass,
                    simpleNameToFullClassNames);
                if (targetClass is null)
                    continue;

                var reachableMethods = CollectReachableMethods(targetClass, cbMethod.Name, callGraphByClass);
                var watchPhaseId = string.IsNullOrWhiteSpace(watch.ResolvedPhaseId ?? watch.PhaseId)
                    || (watch.ResolvedPhaseId ?? watch.PhaseId) == "*"
                    ? null
                    : (watch.ResolvedPhaseId ?? watch.PhaseId);

                long? watchTriggerMs = watch.Kind switch
                {
                    TimelineWatchKind.Mechanic => watch.TriggerOffsetMs,
                    TimelineWatchKind.PhaseTime => watch.OffsetMs,
                    TimelineWatchKind.PhaseEnter => 0L,
                    TimelineWatchKind.Countdown => 0L,
                    TimelineWatchKind.PullInit => 0L,
                    _ => null,
                };
                var eventId = watch.ResolvedEventId ?? watch.RequestedEventId;
                var onceGuards = watch.HandlerEffects?.OnceGuardFlags;

                foreach (var mName in reachableMethods)
                {
                    if (!callsByClassMethod.TryGetValue((targetClass, mName), out var bucket))
                        continue;

                    foreach (var r in bucket.Reservations)
                    {
                        boundReservationSpans.Add(r.SourceSpan);
                        boundReservations.Add(r with
                        {
                            PhaseId = watchPhaseId,
                            WatchTriggerOffsetMs = watchTriggerMs,
                            EventId = eventId,
                            IsConditional = true,
                            AllowedPositions = watch.AllowedPositions,
                            OnceGuardFlags = onceGuards,
                        });
                    }

                    foreach (var w in bucket.Windows)
                    {
                        boundWindowSpans.Add(w.SourceSpan);
                        boundWindows.Add(w with
                        {
                            PhaseId = watchPhaseId,
                            WatchTriggerOffsetMs = watchTriggerMs,
                            EventId = eventId,
                            IsConditional = true,
                            AllowedPositions = watch.AllowedPositions,
                            OnceGuardFlags = onceGuards,
                        });
                    }

                    foreach (var p in bucket.Policies)
                    {
                        boundPolicySpans.Add(p.SourceSpan);
                        boundPolicies.Add(p with
                        {
                            PhaseId = watchPhaseId,
                            WatchTriggerOffsetMs = watchTriggerMs,
                            EventId = eventId,
                        });
                    }
                }
            }

            // 未挂接到具体 Watch 的静态调用仍保留在展开列表中（避免漏报）。
            foreach (var r in rawReservations)
            {
                if (!boundReservationSpans.Contains(r.SourceSpan))
                    boundReservations.Add(r);
            }
            foreach (var w in rawWindows)
            {
                if (!boundWindowSpans.Contains(w.SourceSpan))
                    boundWindows.Add(w);
            }
            foreach (var p in rawPolicies)
            {
                if (!boundPolicySpans.Contains(p.SourceSpan))
                    boundPolicies.Add(p);
            }
        }
        else
        {
            boundReservations.AddRange(rawReservations);
            boundWindows.AddRange(rawWindows);
            boundPolicies.AddRange(rawPolicies);
        }

        return new TimelinePositionalScriptPlan(
            rawReservations,
            rawWindows,
            rawPolicies,
            boundReservations,
            boundWindows,
            boundPolicies);
    }

    /// <summary>统计副本轴中的全部身位锁定条目数（顶层 + 阶段 + 事件级）。</summary>
    public static int CountEncounterPositionalLocks(TimelineSchedule? schedule)
    {
        if (schedule is null)
            return 0;

        var count = schedule.PositionalLocks.Count;
        for (var i = 0; i < schedule.Events.Count; i++)
        {
            if (schedule.Events[i].PositionalLock is not null)
                count++;
        }

        if (schedule.PhaseGraph is { } graph)
        {
            for (var p = 0; p < graph.Phases.Count; p++)
            {
                var phase = graph.Phases[p];
                count += phase.PositionalLocks.Count;
                for (var e = 0; e < phase.Events.Count; e++)
                {
                    if (phase.Events[e].PositionalLock is not null)
                        count++;
                }
            }
        }

        return count;
    }

    /// <summary>构造可序列化的身位/真北计划报告摘要；当副本轴与脚本均无身位锁或真北调用时返回 <c>null</c> 以保持报告向后兼容。</summary>
    public static TimelinePositionalPlanSummary? BuildSummary(
        TimelineSchedule? schedule,
        TimelinePositionalScriptPlan? scriptPlan)
    {
        var encounterLocks = new List<PositionalEncounterLockProjection>();
        if (schedule is not null)
        {
            for (var i = 0; i < schedule.PositionalLocks.Count; i++)
            {
                var l = schedule.PositionalLocks[i];
                encounterLocks.Add(new PositionalEncounterLockProjection(
                    "schedule",
                    l.PhaseId,
                    null,
                    l.OffsetMs,
                    l.DurationMs,
                    l.Mode.ToString(),
                    l.RequiredCharges,
                    l.PotencyWeight,
                    l.Reason));
            }

            for (var i = 0; i < schedule.Events.Count; i++)
            {
                var ev = schedule.Events[i];
                if (ev.PositionalLock is not { } evLock)
                    continue;
                encounterLocks.Add(new PositionalEncounterLockProjection(
                    "event",
                    ev.PhaseId,
                    ev.Id,
                    ev.OffsetMs,
                    evLock.DurationMs,
                    evLock.Mode.ToString(),
                    evLock.RequiredCharges,
                    evLock.PotencyWeight,
                    ev.Name));
            }

            if (schedule.PhaseGraph is { } graph)
            {
                for (var p = 0; p < graph.Phases.Count; p++)
                {
                    var phase = graph.Phases[p];
                    for (var i = 0; i < phase.PositionalLocks.Count; i++)
                    {
                        var l = phase.PositionalLocks[i];
                        encounterLocks.Add(new PositionalEncounterLockProjection(
                            "phase",
                            l.PhaseId ?? phase.Id,
                            null,
                            l.OffsetMs,
                            l.DurationMs,
                            l.Mode.ToString(),
                            l.RequiredCharges,
                            l.PotencyWeight,
                            l.Reason));
                    }

                    for (var e = 0; e < phase.Events.Count; e++)
                    {
                        var ev = phase.Events[e];
                        if (ev.PositionalLock is not { } evLock)
                            continue;
                        encounterLocks.Add(new PositionalEncounterLockProjection(
                            "event",
                            ev.PhaseId ?? phase.Id,
                            ev.Id,
                            ev.OffsetMs,
                            evLock.DurationMs,
                            evLock.Mode.ToString(),
                            evLock.RequiredCharges,
                            evLock.PotencyWeight,
                            ev.Name));
                    }
                }
            }
        }

        var plannedWindows = new List<TrueNorthWindowProjection>();
        var reservations = new List<TrueNorthReservationProjection>();
        var policies = new List<TrueNorthPolicyProjection>();

        if (scriptPlan is not null)
        {
            foreach (var w in scriptPlan.WatchBoundPlannedWindows)
            {
                plannedWindows.Add(new TrueNorthWindowProjection(
                    w.PhaseId,
                    w.StartOffsetMs,
                    w.DurationMs,
                    w.Mode?.ToString() ?? w.RawModeExpression ?? "Unknown",
                    w.RawRequiredCharges,
                    w.PotencyWeight,
                    w.PhaseBound,
                    FormatSpan(w.SourceSpan)));
            }

            foreach (var r in scriptPlan.WatchBoundReservations)
            {
                reservations.Add(new TrueNorthReservationProjection(
                    r.PhaseId,
                    r.RawMinCharges,
                    r.UntilPhaseOffsetMs,
                    r.PriorityPotency,
                    r.PhaseBound,
                    FormatSpan(r.SourceSpan)));
            }

            foreach (var p in scriptPlan.WatchBoundPolicies)
            {
                policies.Add(new TrueNorthPolicyProjection(
                    p.PhaseId,
                    p.Mode?.ToString() ?? p.RawModeExpression ?? "Unknown",
                    p.TtlMs,
                    p.PhaseBound,
                    FormatSpan(p.SourceSpan)));
            }
        }

        if (encounterLocks.Count == 0
            && plannedWindows.Count == 0
            && reservations.Count == 0
            && policies.Count == 0)
        {
            return null;
        }

        return new TimelinePositionalPlanSummary(
            encounterLocks,
            plannedWindows,
            reservations,
            policies);
    }

    /// <summary>格式化源码位置。</summary>
    internal static string FormatSpan(TimelineSourceSpan span)
        => string.Create(CultureInfo.InvariantCulture, $"{span.RelativePath}:{Math.Max(1, span.StartLine)}");

    private static ExtractedTrueNorthReservation ParseReserveTrueNorth(
        InvocationExpressionSyntax inv,
        string className,
        string methodName,
        string relativePath,
        Dictionary<string, long> intConsts,
        Dictionary<string, bool> boolConsts)
    {
        var args = BindArguments(inv, ["minCharges", "untilPhaseOffsetMs", "priorityPotency", "phaseBound"]);
        long? minCharges = args[0] is null ? 1L : TryEvaluateLong(args[0]!, intConsts);
        long? untilPhaseOffsetMs = args[1] is null ? 0L : TryEvaluateLong(args[1]!, intConsts);
        long? priorityPotency = args[2] is null ? 100L : TryEvaluateLong(args[2]!, intConsts);
        bool? phaseBound = args[3] is null ? true : TryEvaluateBool(args[3]!, boolConsts);

        return new ExtractedTrueNorthReservation(
            className,
            methodName,
            GetSpan(inv, relativePath),
            minCharges,
            untilPhaseOffsetMs,
            priorityPotency,
            phaseBound);
    }

    private static ExtractedTrueNorthWindow ParsePlanTrueNorthWindow(
        InvocationExpressionSyntax inv,
        string className,
        string methodName,
        string relativePath,
        Dictionary<string, long> intConsts,
        Dictionary<string, bool> boolConsts)
    {
        var args = BindArguments(inv, ["startOffsetMs", "durationMs", "mode", "requiredCharges", "potencyWeight", "phaseBound"]);
        long? startOffsetMs = args[0] is null ? null : TryEvaluateLong(args[0]!, intConsts);
        long? durationMs = args[1] is null ? null : TryEvaluateLong(args[1]!, intConsts);

        PositionalLockMode? mode;
        var hasInvalidMode = false;
        string? rawMode = null;
        if (args[2] is null)
        {
            mode = PositionalLockMode.AnyLocked;
        }
        else
        {
            rawMode = args[2]!.ToString().Trim();
            mode = TryEvaluateEnum<PositionalLockMode>(args[2]!, intConsts, out hasInvalidMode);
        }

        long? requiredCharges = args[3] is null ? 1L : TryEvaluateLong(args[3]!, intConsts);
        long? potencyWeight = args[4] is null ? 100L : TryEvaluateLong(args[4]!, intConsts);
        bool? phaseBound = args[5] is null ? true : TryEvaluateBool(args[5]!, boolConsts);

        return new ExtractedTrueNorthWindow(
            className,
            methodName,
            GetSpan(inv, relativePath),
            startOffsetMs,
            durationMs,
            mode,
            hasInvalidMode,
            rawMode,
            requiredCharges,
            potencyWeight,
            phaseBound);
    }

    private static ExtractedTrueNorthPolicy ParseSetTrueNorthPolicy(
        InvocationExpressionSyntax inv,
        string className,
        string methodName,
        string relativePath,
        Dictionary<string, long> intConsts,
        Dictionary<string, bool> boolConsts)
    {
        var args = BindArguments(inv, ["mode", "ttlMs", "phaseBound"]);

        TimelineTrueNorthPolicy? mode = null;
        var hasInvalidMode = false;
        string? rawMode = null;
        if (args[0] is not null)
        {
            rawMode = args[0]!.ToString().Trim();
            mode = TryEvaluateEnum<TimelineTrueNorthPolicy>(args[0]!, intConsts, out hasInvalidMode);
        }

        long? ttlMs = args[1] is null ? 15_000L : TryEvaluateLong(args[1]!, intConsts);
        bool? phaseBound = args[2] is null ? true : TryEvaluateBool(args[2]!, boolConsts);

        return new ExtractedTrueNorthPolicy(
            className,
            methodName,
            GetSpan(inv, relativePath),
            mode,
            hasInvalidMode,
            rawMode,
            ttlMs,
            phaseBound);
    }

    private static ExpressionSyntax?[] BindArguments(InvocationExpressionSyntax inv, ReadOnlySpan<string> parameterNames)
    {
        var result = new ExpressionSyntax?[parameterNames.Length];
        var args = inv.ArgumentList.Arguments;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg.NameColon is not null)
            {
                var name = arg.NameColon.Name.Identifier.ValueText;
                for (var p = 0; p < parameterNames.Length; p++)
                {
                    if (string.Equals(parameterNames[p], name, StringComparison.Ordinal))
                    {
                        result[p] = arg.Expression;
                        break;
                    }
                }
            }
            else if (i < parameterNames.Length)
            {
                result[i] = arg.Expression;
            }
        }
        return result;
    }

    private static long? TryEvaluateLong(ExpressionSyntax expr, Dictionary<string, long> intConsts)
    {
        while (expr is ParenthesizedExpressionSyntax paren)
            expr = paren.Expression;

        if (expr is CastExpressionSyntax cast)
            return TryEvaluateLong(cast.Expression, intConsts);

        if (expr is PrefixUnaryExpressionSyntax unary)
        {
            var inner = TryEvaluateLong(unary.Operand, intConsts);
            if (inner is null)
                return null;
            return unary.Kind() switch
            {
                SyntaxKind.UnaryMinusExpression => -inner.Value,
                SyntaxKind.UnaryPlusExpression => inner.Value,
                _ => null,
            };
        }

        if (expr is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression))
        {
            return lit.Token.Value switch
            {
                sbyte v => v,
                byte v => v,
                short v => v,
                ushort v => v,
                int v => v,
                uint v => v,
                long v => v,
                ulong v when v <= long.MaxValue => (long)v,
                _ => null,
            };
        }

        if (expr is IdentifierNameSyntax ident && intConsts.TryGetValue(ident.Identifier.ValueText, out var constVal))
            return constVal;

        if (expr is BinaryExpressionSyntax bin)
        {
            var left = TryEvaluateLong(bin.Left, intConsts);
            var right = TryEvaluateLong(bin.Right, intConsts);
            if (left is null || right is null)
                return null;

            return bin.Kind() switch
            {
                SyntaxKind.AddExpression => left.Value + right.Value,
                SyntaxKind.SubtractExpression => left.Value - right.Value,
                SyntaxKind.MultiplyExpression => left.Value * right.Value,
                SyntaxKind.DivideExpression when right.Value != 0 => left.Value / right.Value,
                _ => null,
            };
        }

        return null;
    }

    private static bool? TryEvaluateBool(ExpressionSyntax expr, Dictionary<string, bool> boolConsts)
    {
        while (expr is ParenthesizedExpressionSyntax paren)
            expr = paren.Expression;

        if (expr is LiteralExpressionSyntax lit)
        {
            if (lit.IsKind(SyntaxKind.TrueLiteralExpression))
                return true;
            if (lit.IsKind(SyntaxKind.FalseLiteralExpression))
                return false;
        }

        if (expr is PrefixUnaryExpressionSyntax unary && unary.IsKind(SyntaxKind.LogicalNotExpression))
        {
            var inner = TryEvaluateBool(unary.Operand, boolConsts);
            return inner is { } b ? !b : null;
        }

        if (expr is IdentifierNameSyntax ident && boolConsts.TryGetValue(ident.Identifier.ValueText, out var constVal))
            return constVal;

        return null;
    }

    private static TEnum? TryEvaluateEnum<TEnum>(
        ExpressionSyntax expr,
        Dictionary<string, long> intConsts,
        out bool invalidConstant)
        where TEnum : struct, Enum
    {
        invalidConstant = false;
        while (expr is ParenthesizedExpressionSyntax paren)
            expr = paren.Expression;

        if (expr is DefaultExpressionSyntax or LiteralExpressionSyntax { RawKind: (int)SyntaxKind.DefaultLiteralExpression })
            return default(TEnum);

        if (expr is CastExpressionSyntax cast)
        {
            var numeric = TryEvaluateLong(cast.Expression, intConsts);
            if (numeric is not null)
            {
                if (numeric.Value is < byte.MinValue or > byte.MaxValue)
                {
                    invalidConstant = true;
                    return null;
                }
                var enumVal = (TEnum)Enum.ToObject(typeof(TEnum), (byte)numeric.Value);
                if (!Enum.IsDefined(enumVal))
                {
                    invalidConstant = true;
                    return null;
                }
                return enumVal;
            }
        }

        if (expr is MemberAccessExpressionSyntax member)
        {
            var memberName = member.Name.Identifier.ValueText;
            var leftText = member.Expression.ToString();
            if (leftText.EndsWith(typeof(TEnum).Name, StringComparison.Ordinal))
            {
                if (Enum.TryParse<TEnum>(memberName, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed))
                    return parsed;
                invalidConstant = true;
                return null;
            }
        }

        if (expr is IdentifierNameSyntax ident)
        {
            if (Enum.TryParse<TEnum>(ident.Identifier.ValueText, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed))
                return parsed;
        }

        return null;
    }

    private static Dictionary<string, long> CollectTypeLongConstants(TypeDeclarationSyntax typeDecl)
    {
        var map = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            if (!field.Modifiers.Any(SyntaxKind.ConstKeyword))
                continue;
            foreach (var v in field.Declaration.Variables)
            {
                if (v.Initializer?.Value is { } val && TryEvaluateLong(val, map) is { } num)
                    map[v.Identifier.ValueText] = num;
            }
        }
        return map;
    }

    private static Dictionary<string, bool> CollectTypeBoolConstants(TypeDeclarationSyntax typeDecl)
    {
        var map = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var field in typeDecl.Members.OfType<FieldDeclarationSyntax>())
        {
            if (!field.Modifiers.Any(SyntaxKind.ConstKeyword))
                continue;
            foreach (var v in field.Declaration.Variables)
            {
                if (v.Initializer?.Value is { } val && TryEvaluateBool(val, map) is { } b)
                    map[v.Identifier.ValueText] = b;
            }
        }
        return map;
    }

    private static Dictionary<string, long> CollectLocalLongConstants(MethodDeclarationSyntax method, Dictionary<string, long> parentConsts)
    {
        var map = new Dictionary<string, long>(parentConsts, StringComparer.Ordinal);
        foreach (var decl in method.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
        {
            if (!decl.IsConst)
                continue;
            foreach (var v in decl.Declaration.Variables)
            {
                if (v.Initializer?.Value is { } val && TryEvaluateLong(val, map) is { } num)
                    map[v.Identifier.ValueText] = num;
            }
        }
        return map;
    }

    private static Dictionary<string, bool> CollectLocalBoolConstants(MethodDeclarationSyntax method, Dictionary<string, bool> parentConsts)
    {
        var map = new Dictionary<string, bool>(parentConsts, StringComparer.Ordinal);
        foreach (var decl in method.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
        {
            if (!decl.IsConst)
                continue;
            foreach (var v in decl.Declaration.Variables)
            {
                if (v.Initializer?.Value is { } val && TryEvaluateBool(val, map) is { } b)
                    map[v.Identifier.ValueText] = b;
            }
        }
        return map;
    }

    private static string ExtractInvokedMethodName(ExpressionSyntax expr, out bool isMemberAccess)
    {
        isMemberAccess = false;
        switch (expr)
        {
            case MemberAccessExpressionSyntax ma:
                isMemberAccess = true;
                return ma.Name.Identifier.ValueText;
            case MemberBindingExpressionSyntax mb:
                isMemberAccess = true;
                return mb.Name.Identifier.ValueText;
            case IdentifierNameSyntax id:
                return id.Identifier.ValueText;
            case GenericNameSyntax gn:
                return gn.Identifier.ValueText;
            default:
                return string.Empty;
        }
    }

    private static bool IsThisAccess(ExpressionSyntax expr)
        => expr is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax };

    private static TimelineSourceSpan GetSpan(SyntaxNode node, string relativePath)
    {
        var lineSpan = node.GetLocation().GetLineSpan();
        return new TimelineSourceSpan(
            relativePath,
            lineSpan.StartLinePosition.Line + 1,
            lineSpan.EndLinePosition.Line + 1);
    }

    private static string BuildFullTypeName(TypeDeclarationSyntax typeDecl)
    {
        var parts = new Stack<string>();
        SyntaxNode? cursor = typeDecl;
        while (cursor is not null)
        {
            switch (cursor)
            {
                case TypeDeclarationSyntax td:
                    parts.Push(td.Identifier.ValueText);
                    break;
                case BaseNamespaceDeclarationSyntax ns:
                    parts.Push(ns.Name.ToString());
                    break;
            }
            cursor = cursor.Parent;
        }
        return string.Join(".", parts);
    }

    private static string? ResolveClassName(
        string? fullName,
        string? simpleName,
        Dictionary<string, Dictionary<string, HashSet<string>>> callGraphByClass,
        Dictionary<string, List<string>> simpleNameToFullClassNames)
    {
        if (!string.IsNullOrWhiteSpace(fullName))
        {
            var normalized = fullName.Replace('+', '.');
            if (callGraphByClass.ContainsKey(normalized))
                return normalized;
        }

        var candidateSimple = simpleName;
        if (string.IsNullOrWhiteSpace(candidateSimple) && !string.IsNullOrWhiteSpace(fullName))
        {
            var lastDot = fullName.LastIndexOfAny(['.', '+']);
            candidateSimple = lastDot >= 0 ? fullName[(lastDot + 1)..] : fullName;
        }

        if (!string.IsNullOrWhiteSpace(candidateSimple)
            && simpleNameToFullClassNames.TryGetValue(candidateSimple, out var matches)
            && matches.Count > 0)
        {
            return matches[0];
        }

        return null;
    }

    private static HashSet<string> CollectReachableMethods(
        string className,
        string rootMethod,
        Dictionary<string, Dictionary<string, HashSet<string>>> callGraphByClass)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal) { rootMethod };
        if (!callGraphByClass.TryGetValue(className, out var graph))
            return visited;

        var queue = new Queue<string>();
        queue.Enqueue(rootMethod);
        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            if (!graph.TryGetValue(cur, out var callees))
                continue;

            foreach (var next in callees)
            {
                if (visited.Add(next))
                    queue.Enqueue(next);
            }
        }
        return visited;
    }

    private static MethodGuidanceBucket GetOrCreateBucket(
        Dictionary<(string ClassName, string MethodName), MethodGuidanceBucket> map,
        string className,
        string methodName)
    {
        var key = (className, methodName);
        if (!map.TryGetValue(key, out var bucket))
        {
            bucket = new MethodGuidanceBucket();
            map[key] = bucket;
        }
        return bucket;
    }

    private sealed class MethodGuidanceBucket
    {
        public List<ExtractedTrueNorthReservation> Reservations { get; } = [];
        public List<ExtractedTrueNorthWindow> Windows { get; } = [];
        public List<ExtractedTrueNorthPolicy> Policies { get; } = [];
    }

    private sealed class ClassMethodComparer : IEqualityComparer<(string ClassName, string MethodName)>
    {
        public static ClassMethodComparer Instance { get; } = new();

        public bool Equals((string ClassName, string MethodName) x, (string ClassName, string MethodName) y)
            => string.Equals(x.ClassName, y.ClassName, StringComparison.Ordinal)
               && string.Equals(x.MethodName, y.MethodName, StringComparison.Ordinal);

        public int GetHashCode((string ClassName, string MethodName) obj)
            => HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(obj.ClassName),
                StringComparer.Ordinal.GetHashCode(obj.MethodName));
    }
}
