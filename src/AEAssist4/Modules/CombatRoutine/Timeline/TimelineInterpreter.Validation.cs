using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Scripting;


namespace AEAssist4.CombatRoutine;

// 时间轴发布校验、阶段分桶/爆发跨度预编译及结构化遥测输出辅助方法。
public sealed partial class TimelineInterpreter
{
    private static bool ValidateEncounterStateDeclarations(
        IReadOnlyList<TimelineDeclaredVariable> variables,
        IReadOnlyList<TimelineDeclaredFlag> flags,
        IReadOnlyList<TimelineDeclaredInt> ints)
    {
        var seen = new HashSet<string>(variables.Count + flags.Count + ints.Count, StringComparer.Ordinal);
        for (var i = 0; i < variables.Count; i++)
        {
            var v = variables[i];
            if (string.IsNullOrWhiteSpace(v.Name)
                || !seen.Add(v.Name)
                || string.IsNullOrWhiteSpace(v.DefaultValue))
            {
                return false;
            }

            var hasDefaultInAllowed = false;
            for (var a = 0; a < v.AllowedValues.Count; a++)
            {
                if (string.IsNullOrWhiteSpace(v.AllowedValues[a]))
                    return false;
                if (string.Equals(v.AllowedValues[a], v.DefaultValue, StringComparison.Ordinal))
                    hasDefaultInAllowed = true;
            }
            if (!hasDefaultInAllowed)
                return false;
        }
        for (var i = 0; i < flags.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(flags[i].Name) || !seen.Add(flags[i].Name))
                return false;
        }
        for (var i = 0; i < ints.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(ints[i].Name) || !seen.Add(ints[i].Name))
                return false;
        }
        return true;
    }

    private static bool ValidateEncounterSensor(TimelineCompiledEncounterSensor sensor)
    {
        if (string.IsNullOrWhiteSpace(sensor.PhaseId)
            || !Enum.IsDefined(sensor.Kind)
            || !Enum.IsDefined(sensor.ActionKind))
        {
            return false;
        }

        switch (sensor.Kind)
        {
            case TimelineWatchKind.PhaseEnter:
            case TimelineWatchKind.PhaseFrame:
                break;

            case TimelineWatchKind.StatusApplied:
                if (sensor.StatusId == 0
                    || !Enum.IsDefined(sensor.StatusScope)
                    || sensor.MinStacks < 1
                    || sensor.MinRemainingMs < 0)
                {
                    return false;
                }
                break;

            case TimelineWatchKind.BossCast:
                if (sensor.CastActionId == 0
                    || !Enum.IsDefined(sensor.CastStage)
                    || sensor.Occurrence < 0)
                {
                    return false;
                }
                break;

            case TimelineWatchKind.CombatEvent:
                if (sensor.Occurrence < 0)
                    return false;
                break;

            default:
                return false;
        }

        switch (sensor.ActionKind)
        {
            case TimelineEncounterSensorActionKind.SetVariable:
                if (string.IsNullOrWhiteSpace(sensor.VariableName) || string.IsNullOrWhiteSpace(sensor.VariableValue))
                    return false;
                break;

            case TimelineEncounterSensorActionKind.Observe:
                if (sensor.ObserveCallback is null)
                    return false;
                break;

            default:
                return false;
        }

        return true;
    }

    private static bool ValidateStateDeclarations(
        IReadOnlyList<TimelineDeclaredFlag> flags,
        IReadOnlyList<TimelineDeclaredInt> ints)
    {
        var seen = new HashSet<string>(flags.Count + ints.Count, StringComparer.Ordinal);
        for (var i = 0; i < flags.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(flags[i].Name) || !seen.Add(flags[i].Name))
                return false;
        }
        for (var i = 0; i < ints.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(ints[i].Name) || !seen.Add(ints[i].Name))
                return false;
        }
        return true;
    }

    private static bool ValidateBurstWindows(IReadOnlyList<TimelineDeclaredBurstWindow> windows)
    {
        for (var i = 0; i < windows.Count; i++)
        {
            var bw = windows[i];
            if (string.IsNullOrWhiteSpace(bw.PhaseId)
                || bw.StartMs < 0
                || bw.EndMs <= bw.StartMs
                || !Enum.IsDefined(bw.Mode))
            {
                return false;
            }
        }
        return true;
    }

    private static bool ValidateWatch(TimelineCompiledWatch watch, bool hasPhaseGraph)
    {
        var allowEmptyPhase = watch.Kind is TimelineWatchKind.Countdown
            or TimelineWatchKind.PullInit
            or TimelineWatchKind.StatusRemoved;
        if ((!allowEmptyPhase && string.IsNullOrWhiteSpace(watch.PhaseId))
            || !Enum.IsDefined(watch.Kind)
            || !Enum.IsDefined(watch.ActionKind))
        {
            return false;
        }

        switch (watch.Kind)
        {
            case TimelineWatchKind.Mechanic:
                if (watch.LeadMs < 0
                    || watch.WindowMs <= 0
                    || watch.TriggerOffsetMs is not >= 0
                    || string.IsNullOrWhiteSpace(watch.ResolvedPhaseId))
                {
                    return false;
                }
                break;

            case TimelineWatchKind.PhaseTime:
                if (watch.OffsetMs < 0 || watch.WindowMs <= 0)
                    return false;
                break;

            case TimelineWatchKind.Countdown:
                if (watch.OffsetMs < 0 || watch.WindowMs <= 0)
                    return false;
                break;

            case TimelineWatchKind.PullInit:
                break;

            case TimelineWatchKind.StatusApplied:
                if (watch.StatusId == 0
                    || !Enum.IsDefined(watch.StatusScope)
                    || watch.MinStacks < 1
                    || watch.MinRemainingMs < 0)
                {
                    return false;
                }
                break;

            case TimelineWatchKind.StatusRemoved:
                if (watch.StatusId == 0 || !Enum.IsDefined(watch.StatusScope))
                    return false;
                break;

            case TimelineWatchKind.BossCast:
                if (watch.CastActionId == 0
                    || !Enum.IsDefined(watch.CastStage)
                    || watch.Occurrence < 0)
                {
                    return false;
                }
                break;

            case TimelineWatchKind.CombatEvent:
                if (watch.Occurrence < 0)
                    return false;
                break;
        }

        switch (watch.ActionKind)
        {
            case TimelineWatchActionKind.Command:
                if (string.IsNullOrWhiteSpace(watch.CommandName))
                    return false;
                if (watch.ConfirmActionKey is not null)
                {
                    if (string.IsNullOrWhiteSpace(watch.ConfirmActionKey) || watch.ConfirmTimeoutMs <= 0)
                        return false;
                    if (watch.ConfirmPhaseBound && !hasPhaseGraph)
                        return false;
                }
                break;

            case TimelineWatchActionKind.Mutation:
                if (string.IsNullOrWhiteSpace(watch.MutationKey))
                    return false;
                break;

            case TimelineWatchActionKind.Hotkey:
                if (string.IsNullOrWhiteSpace(watch.HotkeyKey))
                    return false;
                break;

            case TimelineWatchActionKind.HoldBurst:
                if (watch.HoldBurstMaxDurationMs <= 0)
                    return false;
                if (watch.HoldBurstPhaseBound && !hasPhaseGraph)
                    return false;
                break;

            case TimelineWatchActionKind.Run:
                if (watch.ActionCallback is null)
                    return false;
                break;

            case TimelineWatchActionKind.Poll:
                if (watch.PollingCallback is null)
                    return false;
                break;
        }

        return true;
    }

    private static TimelineTriggerAction? BuildPrebuiltAction(TimelineCompiledWatch watch)
    {
        switch (watch.ActionKind)
        {
            case TimelineWatchActionKind.Command:
            {
                Dictionary<string, TimelineValue>? argMap = null;
                if (watch.CommandArgs.Count > 0)
                {
                    argMap = new Dictionary<string, TimelineValue>(watch.CommandArgs.Count, StringComparer.Ordinal);
                    for (var i = 0; i < watch.CommandArgs.Count; i++)
                        argMap[watch.CommandArgs[i].Name] = watch.CommandArgs[i].Value;
                }
                return new NamedCommandInvocationAction(watch.CommandName!, argMap);
            }

            case TimelineWatchActionKind.Mutation:
                return new SettingMutationAction(watch.MutationKey!);

            case TimelineWatchActionKind.Hotkey:
                return new HotkeyInvocationAction(watch.HotkeyKey!);

            default:
                return null;
        }
    }

    private static Dictionary<string, int[]> BuildJobWatchBuckets(
        TimelineCompiledWatch[] watches,
        TimelinePhaseGraph? phaseGraph,
        out int[] wildcardIndices,
        out int[] countdownIndices,
        out int[] pullInitIndices)
    {
        var allPhaseIds = new HashSet<string>(StringComparer.Ordinal);
        if (phaseGraph is not null)
        {
            for (var i = 0; i < phaseGraph.Phases.Count; i++)
                allPhaseIds.Add(phaseGraph.Phases[i].Id);
        }
        else
        {
            allPhaseIds.Add("global");
        }

        var wildcardList = new List<int>();
        var countdownList = new List<int>();
        var pullInitList = new List<int>();
        for (var i = 0; i < watches.Length; i++)
        {
            var watch = watches[i];
            if (watch.Kind == TimelineWatchKind.Countdown)
            {
                countdownList.Add(i);
                continue;
            }
            if (watch.Kind == TimelineWatchKind.PullInit)
            {
                pullInitList.Add(i);
                continue;
            }

            if (string.IsNullOrEmpty(watch.PhaseId) || watch.PhaseId == "*")
                wildcardList.Add(i);
            else
                allPhaseIds.Add(watch.PhaseId);
        }

        wildcardIndices = wildcardList.ToArray();
        countdownIndices = countdownList.ToArray();
        pullInitIndices = pullInitList.ToArray();

        var buckets = new Dictionary<string, int[]>(allPhaseIds.Count, StringComparer.Ordinal);
        foreach (var phaseId in allPhaseIds)
        {
            var list = new List<int>();
            for (var i = 0; i < watches.Length; i++)
            {
                var watch = watches[i];
                if (watch.Kind is TimelineWatchKind.Countdown or TimelineWatchKind.PullInit)
                    continue;
                if (string.IsNullOrEmpty(watch.PhaseId) || watch.PhaseId == "*"
                    || string.Equals(watch.PhaseId, phaseId, StringComparison.Ordinal))
                {
                    list.Add(i);
                }
            }
            buckets[phaseId] = list.ToArray();
        }

        return buckets;
    }

    private static Dictionary<string, int[]> BuildPhaseIndexBuckets<T>(
        T[] items,
        Func<T, string> phaseSelector,
        TimelinePhaseGraph? phaseGraph,
        out int[] wildcardIndices)
    {
        var allPhaseIds = new HashSet<string>(StringComparer.Ordinal);
        if (phaseGraph is not null)
        {
            for (var i = 0; i < phaseGraph.Phases.Count; i++)
                allPhaseIds.Add(phaseGraph.Phases[i].Id);
        }
        else
        {
            allPhaseIds.Add("global");
        }

        var wildcardList = new List<int>();
        for (var i = 0; i < items.Length; i++)
        {
            var phaseId = phaseSelector(items[i]);
            if (phaseId == "*")
                wildcardList.Add(i);
            else
                allPhaseIds.Add(phaseId);
        }

        wildcardIndices = wildcardList.ToArray();

        var buckets = new Dictionary<string, int[]>(allPhaseIds.Count, StringComparer.Ordinal);
        foreach (var phaseId in allPhaseIds)
        {
            var list = new List<int>();
            for (var i = 0; i < items.Length; i++)
            {
                var itemPhaseId = phaseSelector(items[i]);
                if (itemPhaseId == "*" || string.Equals(itemPhaseId, phaseId, StringComparison.Ordinal))
                    list.Add(i);
            }
            buckets[phaseId] = list.ToArray();
        }

        return buckets;
    }

    private static Dictionary<string, TimelineBurstWindow[]> BuildPhaseBurstSpans(
        IReadOnlyList<TimelineDeclaredBurstWindow> burstWindows,
        out TimelineBurstWindow[] wildcardBurstSpans)
    {
        // 没有专属声明的阶段在实时求值和前瞻时都回退到同一份通配窗口。
        var specificPhaseIds = new HashSet<string>(StringComparer.Ordinal);
        var wildcardOrdered = new List<TimelineBurstWindow>();
        for (var i = 0; i < burstWindows.Count; i++)
        {
            var bw = burstWindows[i];
            if (bw.PhaseId == "*")
                wildcardOrdered.Add(new TimelineBurstWindow(bw.StartMs, bw.EndMs, bw.Mode));
            else
                specificPhaseIds.Add(bw.PhaseId);
        }

        wildcardBurstSpans = PaintOrderedBurstSpans(wildcardOrdered);

        var buckets = new Dictionary<string, TimelineBurstWindow[]>(specificPhaseIds.Count, StringComparer.Ordinal);
        var phaseOrdered = new List<TimelineBurstWindow>();
        foreach (var phaseId in specificPhaseIds)
        {
            phaseOrdered.Clear();
            for (var i = 0; i < burstWindows.Count; i++)
            {
                var bw = burstWindows[i];
                if (bw.PhaseId == "*" || string.Equals(bw.PhaseId, phaseId, StringComparison.Ordinal))
                    phaseOrdered.Add(new TimelineBurstWindow(bw.StartMs, bw.EndMs, bw.Mode));
            }
            buckets[phaseId] = PaintOrderedBurstSpans(phaseOrdered);
        }

        return buckets;
    }

    private static TimelineBurstWindow[] PaintScheduleBurstSpans(IReadOnlyList<TimelineBurstWindow>? burstWindows)
    {
        if (burstWindows is null || burstWindows.Count == 0)
            return [];

        var ordered = new List<TimelineBurstWindow>(burstWindows.Count);
        for (var i = 0; i < burstWindows.Count; i++)
        {
            var bw = burstWindows[i];
            if (bw.Mode == TimelineBurstMode.Allowed && bw.StartMs >= 0 && bw.EndMs > bw.StartMs)
                ordered.Add(bw);
        }

        for (var i = 0; i < burstWindows.Count; i++)
        {
            var bw = burstWindows[i];
            if (bw.Mode == TimelineBurstMode.Forbidden && bw.StartMs >= 0 && bw.EndMs > bw.StartMs)
                ordered.Add(bw);
        }

        return PaintOrderedBurstSpans(ordered);
    }

    private static TimelineBurstWindow[] PaintOrderedBurstSpans(List<TimelineBurstWindow> ordered)
    {
        if (ordered.Count == 0)
            return [];

        var cuts = new List<long>(ordered.Count * 2);
        for (var i = 0; i < ordered.Count; i++)
        {
            var bw = ordered[i];
            if (bw.StartMs < 0 || bw.EndMs <= bw.StartMs)
                continue;
            cuts.Add(bw.StartMs);
            cuts.Add(bw.EndMs);
        }

        if (cuts.Count < 2)
            return [];

        cuts.Sort();
        var uniqueCount = 1;
        for (var i = 1; i < cuts.Count; i++)
        {
            if (cuts[i] != cuts[uniqueCount - 1])
                cuts[uniqueCount++] = cuts[i];
        }

        if (uniqueCount < 2)
            return [];

        var merged = new List<TimelineBurstWindow>(uniqueCount);
        for (var i = 0; i < uniqueCount - 1; i++)
        {
            var s = cuts[i];
            var e = cuts[i + 1];
            TimelineBurstMode? mode = null;
            for (var j = ordered.Count - 1; j >= 0; j--)
            {
                var bw = ordered[j];
                if (bw.StartMs <= s && bw.EndMs >= e)
                {
                    mode = bw.Mode;
                    break;
                }
            }

            if (mode is not { } resolvedMode)
                continue;

            if (merged.Count > 0 && merged[^1].Mode == resolvedMode && merged[^1].EndMs == s)
                merged[^1] = new TimelineBurstWindow(merged[^1].StartMs, e, resolvedMode);
            else
                merged.Add(new TimelineBurstWindow(s, e, resolvedMode));
        }

        return merged.ToArray();
    }

    private static bool HasAllowedSpan(TimelineBurstWindow[] spans)
    {
        for (var i = 0; i < spans.Length; i++)
        {
            if (spans[i].Mode == TimelineBurstMode.Allowed)
                return true;
        }
        return false;
    }

    private static bool HasAnyAllowedPhaseSpan(Dictionary<string, TimelineBurstWindow[]> phaseSpans)
    {
        foreach (var kv in phaseSpans)
        {
            if (HasAllowedSpan(kv.Value))
                return true;
        }
        return false;
    }

    private static Dictionary<string, (long ExpectedDurationMs, long NextPhaseAllowedOffsetMs)> BuildPhaseNextAllowedLookahead(
        TimelinePhaseGraph? graph,
        Dictionary<string, TimelineBurstWindow[]> phaseSpans,
        TimelineBurstWindow[] wildcardSpans)
    {
        var result = new Dictionary<string, (long, long)>(StringComparer.Ordinal);
        if (graph is null || graph.Phases.Count == 0)
            return result;

        var phasesById = new Dictionary<string, TimelinePhase>(graph.Phases.Count, StringComparer.Ordinal);
        for (var i = 0; i < graph.Phases.Count; i++)
            phasesById[graph.Phases[i].Id] = graph.Phases[i];

        var dist = new Dictionary<string, long>(graph.Phases.Count, StringComparer.Ordinal);
        var queue = new PriorityQueue<string, long>(graph.Phases.Count);

        for (var i = 0; i < graph.Phases.Count; i++)
        {
            var startPhase = graph.Phases[i];
            if (startPhase.Transitions.Count == 0)
                continue;

            var startDur = EstimatePhaseDurationForLookahead(startPhase);
            dist.Clear();
            queue.Clear();

            for (var t = 0; t < startPhase.Transitions.Count; t++)
            {
                var targetId = startPhase.Transitions[t].TargetPhaseId;
                if (!string.Equals(targetId, startPhase.Id, StringComparison.Ordinal)
                    && (!dist.TryGetValue(targetId, out var existing) || 0L < existing))
                {
                    dist[targetId] = 0L;
                    queue.Enqueue(targetId, 0L);
                }
            }

            var bestAllowedOffset = long.MaxValue;
            while (queue.TryDequeue(out var currentId, out var currentOffset))
            {
                if (currentOffset >= bestAllowedOffset)
                    break;
                if (dist.TryGetValue(currentId, out var recorded) && currentOffset > recorded)
                    continue;

                var spans = phaseSpans.TryGetValue(currentId, out var phaseBucket)
                    ? phaseBucket
                    : wildcardSpans;
                for (var s = 0; s < spans.Length; s++)
                {
                    if (spans[s].Mode == TimelineBurstMode.Allowed)
                    {
                        var candidate = SaturatingAdd(currentOffset, Math.Max(0L, spans[s].StartMs));
                        if (candidate < bestAllowedOffset)
                            bestAllowedOffset = candidate;
                        break;
                    }
                }

                if (!phasesById.TryGetValue(currentId, out var currentPhase) || currentPhase.Transitions.Count == 0)
                    continue;

                var currentDur = Math.Max(0L, EstimatePhaseDurationForLookahead(currentPhase));
                for (var t = 0; t < currentPhase.Transitions.Count; t++)
                {
                    var nextId = currentPhase.Transitions[t].TargetPhaseId;
                    var nextOffset = SaturatingAdd(currentOffset, currentDur);
                    if (nextOffset < long.MaxValue
                        && nextOffset < bestAllowedOffset
                        && (!dist.TryGetValue(nextId, out var existingNext) || nextOffset < existingNext))
                    {
                        dist[nextId] = nextOffset;
                        queue.Enqueue(nextId, nextOffset);
                    }
                }
            }

            if (bestAllowedOffset < long.MaxValue)
                result[startPhase.Id] = (startDur, bestAllowedOffset);
        }

        return result;
    }

    private static long EstimatePhaseDurationForLookahead(TimelinePhase phase)
    {
        if (phase.ExpectedDurationMs is { } expectedMs)
            return expectedMs;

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

    private void EmitPhaseExitWatchExpirations(string exitedPhaseId)
    {
        if (!CombatLog.IsActive)
            return;

        var indices = ResolvePhaseWatchIndices(exitedPhaseId);
        for (var i = 0; i < indices.Length; i++)
        {
            var idx = indices[i];
            var watch = _watches[idx];
            if (watch.PhaseId == "*")
                continue;

            var shouldExpire = _watchPollingActive[idx]
                || ((watch.Kind is TimelineWatchKind.Mechanic or TimelineWatchKind.PhaseTime) && !_watchCompletedThisVisit[idx])
                || (_watchMatchCountThisVisit[idx] > 0 && !_watchCompletedThisVisit[idx]);
            if (shouldExpire)
                EmitWatchExpire(idx, watch, exitedPhaseId, "phase_exit");
        }
    }

    private void EmitWatchFire(int idx, TimelineCompiledWatch watch, string effectivePhaseId)
    {
        if (!CombatLog.IsActive)
            return;

        var level = watch.Kind == TimelineWatchKind.PhaseFrame && watch.ActionKind != TimelineWatchActionKind.Poll
            ? CombatLogLevel.Debug
            : CombatLogLevel.Info;
        CombatLog.Write(
            level,
            CombatLogCategory.Job,
            "job.watch.fire",
            nameof(TimelineInterpreter),
            null,
            CombatLog.Field("kind", watch.Kind.ToString()),
            CombatLog.Field("watchId", _prebuiltNodeIds[idx] ?? BuildWatchId(watch)),
            CombatLog.Field("phaseId", effectivePhaseId),
            CombatLog.Field("actionKind", watch.ActionKind.ToString()),
            CombatLog.Field("detail", FormatWatchDetail(watch)));
    }

    private void EmitWatchExpire(int idx, TimelineCompiledWatch watch, string effectivePhaseId, string reason)
    {
        if (!CombatLog.IsActive)
            return;

        CombatLog.Info(
            CombatLogCategory.Job,
            "job.watch.expire",
            nameof(TimelineInterpreter),
            null,
            CombatLog.Field("kind", watch.Kind.ToString()),
            CombatLog.Field("watchId", _prebuiltNodeIds[idx] ?? BuildWatchId(watch)),
            CombatLog.Field("phaseId", effectivePhaseId),
            CombatLog.Field("actionKind", watch.ActionKind.ToString()),
            CombatLog.Field("reason", reason));
    }

    private int CountActiveConfirms()
    {
        var count = 0;
        for (var i = 0; i < _pendingConfirms.Length; i++)
        {
            if (_pendingConfirms[i].Active)
                count++;
        }
        return count;
    }

    private static void EmitConfirm(
        string status,
        string? command,
        ActionCatalogKey actionKey,
        int activeLeases,
        long leaseMs,
        CombatLogLevel level = CombatLogLevel.Info,
        string? reason = null)
    {
        var cmdField = CombatLog.Field("command", command ?? actionKey.Value);
        var statusField = CombatLog.Field("status", status);
        var leasesField = CombatLog.Field("activeLeases", (long)activeLeases);
        var leaseMsField = CombatLog.Field("leaseMs", leaseMs);
        var keyField = CombatLog.Field("actionKey", actionKey.Value);
        if (reason is not null)
        {
            CombatLog.Write(
                level,
                CombatLogCategory.Job,
                "job.confirm",
                nameof(TimelineInterpreter),
                null,
                cmdField,
                statusField,
                leasesField,
                leaseMsField,
                keyField,
                CombatLog.Field("reason", reason));
        }
        else
        {
            CombatLog.Write(
                level,
                CombatLogCategory.Job,
                "job.confirm",
                nameof(TimelineInterpreter),
                null,
                cmdField,
                statusField,
                leasesField,
                leaseMsField,
                keyField);
        }
    }

    private static string BuildWatchId(TimelineCompiledWatch watch)
    {
        if (!string.IsNullOrEmpty(watch.ResolvedEventId))
            return watch.ResolvedEventId;
        return string.IsNullOrEmpty(watch.Note)
            ? string.Create(CultureInfo.InvariantCulture, $"{watch.ScriptClassName}#{watch.Index}")
            : string.Create(CultureInfo.InvariantCulture, $"{watch.ScriptClassName}#{watch.Index}:{watch.Note}");
    }

    private static string FormatWatchDetail(TimelineCompiledWatch watch) => watch.Kind switch
    {
        TimelineWatchKind.Mechanic => string.Create(
            CultureInfo.InvariantCulture,
            $"{watch.ResolvedEventId ?? watch.RequestedEventId ?? "mech"}@{watch.TriggerOffsetMs ?? 0}+{watch.WindowMs}ms"),
        TimelineWatchKind.PhaseTime => string.Create(CultureInfo.InvariantCulture, $"@{watch.OffsetMs}+{watch.WindowMs}ms"),
        TimelineWatchKind.StatusApplied => string.Create(CultureInfo.InvariantCulture, $"status={watch.StatusId} scope={watch.StatusScope}"),
        TimelineWatchKind.BossCast => string.Create(CultureInfo.InvariantCulture, $"cast={watch.CastActionId}({watch.CastStage})x{watch.Occurrence}"),
        TimelineWatchKind.CombatEvent => string.Create(CultureInfo.InvariantCulture, $"ev={watch.EventKind}:{watch.CombatEventActionId}x{watch.Occurrence}"),
        TimelineWatchKind.PhaseEnter => "enter",
        TimelineWatchKind.PhaseFrame => "frame",
        TimelineWatchKind.Countdown => string.Create(CultureInfo.InvariantCulture, $"countdown={watch.OffsetMs}+{watch.WindowMs}ms"),
        TimelineWatchKind.PullInit => "pull-init",
        TimelineWatchKind.StatusRemoved => string.Create(CultureInfo.InvariantCulture, $"status-removed={watch.StatusId} scope={watch.StatusScope}"),
        _ => watch.Kind.ToString(),
    };

    private static string FormatSensorId(TimelineCompiledEncounterSensor sensor)
        => string.IsNullOrEmpty(sensor.Note)
            ? string.Create(CultureInfo.InvariantCulture, $"{sensor.ScriptClassName}#{sensor.Index}")
            : string.Create(CultureInfo.InvariantCulture, $"{sensor.ScriptClassName}#{sensor.Index}:{sensor.Note}");

    private static string FormatSensorDetail(TimelineCompiledEncounterSensor sensor) => sensor.Kind switch
    {
        TimelineWatchKind.StatusApplied => string.Create(CultureInfo.InvariantCulture, $"status={sensor.StatusId} scope={sensor.StatusScope}"),
        TimelineWatchKind.BossCast => string.Create(CultureInfo.InvariantCulture, $"cast={sensor.CastActionId}({sensor.CastStage})x{sensor.Occurrence}"),
        TimelineWatchKind.CombatEvent => string.Create(CultureInfo.InvariantCulture, $"ev={sensor.EventKind}:{sensor.CombatEventActionId}x{sensor.Occurrence}"),
        TimelineWatchKind.PhaseEnter => $"enter->{sensor.ActionKind}",
        TimelineWatchKind.PhaseFrame => $"frame->{sensor.ActionKind}",
        _ => sensor.ActionKind.ToString(),
    };

    // ── 可选静态阶段策略（earlyPolicies）的装载期静态校验 ──
    // 非法声明只停用该策略并记录原因，不拒绝整份时间轴，旧监听与旧调度保持原样。

    private const int MaxEarlyPolicyCount = 64;
    private const int MaxEarlyPolicyConditions = 16;
    private const int MaxEarlyPolicyEffects = 8;

    private static void ValidateEarlyPolicies(
        TimelineSchedule? schedule,
        out TimelineEarlyPolicyDeclaration[] enabled,
        out TimelineEarlyPolicyDiagnostic[] diagnostics)
    {
        var declarations = schedule?.EarlyPolicies;
        if (declarations is null || declarations.Count == 0)
        {
            enabled = [];
            diagnostics = [];
            return;
        }

        var graph = schedule?.PhaseGraph;
        HashSet<string>? knownPhases = null;
        if (graph is not null)
        {
            knownPhases = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < graph.Phases.Count; i++)
                knownPhases.Add(graph.Phases[i].Id);
        }

        var enabledList = new List<TimelineEarlyPolicyDeclaration>(declarations.Count);
        var diagnosticList = new List<TimelineEarlyPolicyDiagnostic>(declarations.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < declarations.Count; i++)
        {
            var declaration = declarations[i];
            var label = string.IsNullOrWhiteSpace(declaration.Id)
                ? string.Create(CultureInfo.InvariantCulture, $"#{i}")
                : declaration.Id;

            if (i >= MaxEarlyPolicyCount)
            {
                diagnosticList.Add(new TimelineEarlyPolicyDiagnostic(
                    label,
                    TimelineEarlyPolicyRejectionReason.TooManyPolicies,
                    string.Create(CultureInfo.InvariantCulture, $"Too many early policies (max {MaxEarlyPolicyCount}); this declaration is disabled.")));
                continue;
            }

            var failure = ValidateEarlyPolicy(declaration, graph, knownPhases, seenIds);
            if (failure is { } diagnostic)
            {
                diagnosticList.Add(diagnostic);
                continue;
            }

            seenIds.Add(declaration.Id);
            enabledList.Add(declaration);
            diagnosticList.Add(new TimelineEarlyPolicyDiagnostic(declaration.Id, TimelineEarlyPolicyRejectionReason.None, "Enabled."));
        }

        enabled = enabledList.ToArray();
        diagnostics = diagnosticList.ToArray();
    }

    private static TimelineEarlyPolicyDiagnostic? ValidateEarlyPolicy(
        TimelineEarlyPolicyDeclaration declaration,
        TimelinePhaseGraph? graph,
        HashSet<string>? knownPhases,
        HashSet<string> seenIds)
    {
        var id = declaration.Id;
        if (!string.IsNullOrEmpty(declaration.ParseError))
            return Reject(id, TimelineEarlyPolicyRejectionReason.ParseError, declaration.ParseError!, null);
        if (string.IsNullOrWhiteSpace(id))
            return Reject(id, TimelineEarlyPolicyRejectionReason.MissingId, "Early policy requires a non-empty id.", null);
        if (seenIds.Contains(id))
            return Reject(id, TimelineEarlyPolicyRejectionReason.DuplicateId, $"Duplicate early policy id '{id}'.", null);
        if (string.IsNullOrWhiteSpace(declaration.PhaseId))
            return Reject(id, TimelineEarlyPolicyRejectionReason.MissingPhase, $"Early policy '{id}' requires a phaseId.", null);
        if (graph is null || knownPhases is null || !knownPhases.Contains(declaration.PhaseId))
            return Reject(id, TimelineEarlyPolicyRejectionReason.PhaseNotDeclared, $"Early policy '{id}' references phase '{declaration.PhaseId}' which is not declared by the phase graph.", declaration.PhaseId);

        if (declaration.Conditions.Count > MaxEarlyPolicyConditions)
        {
            return Reject(id, TimelineEarlyPolicyRejectionReason.TooManyConditions,
                $"Early policy '{id}' declares {declaration.Conditions.Count} conditions (max {MaxEarlyPolicyConditions}).", null);
        }

        if (declaration.Effects.Count > MaxEarlyPolicyEffects)
        {
            return Reject(id, TimelineEarlyPolicyRejectionReason.TooManyEffects,
                $"Early policy '{id}' declares {declaration.Effects.Count} effects (max {MaxEarlyPolicyEffects}).", null);
        }

        var hasPerceivedObjectCondition = false;
        for (var i = 0; i < declaration.Conditions.Count; i++)
        {
            var condition = declaration.Conditions[i];
            if (!string.IsNullOrEmpty(condition.ParseError))
                return Reject(id, TimelineEarlyPolicyRejectionReason.InvalidCondition, $"Early policy '{id}' condition #{i}: {condition.ParseError}", condition.Reference);
            if (condition.PhaseId is { Length: > 0 } conditionPhase
                && !string.Equals(conditionPhase, declaration.PhaseId, StringComparison.Ordinal))
            {
                return Reject(id, TimelineEarlyPolicyRejectionReason.InvalidCondition,
                    $"Early policy '{id}' condition #{i} references phase '{conditionPhase}' which differs from the declared phase '{declaration.PhaseId}'.", conditionPhase);
            }

            if (!ValidateEarlyPolicyCondition(condition, out var reason, out var message))
                return Reject(id, reason, $"Early policy '{id}' condition #{i}: {message}", condition.Reference);

            if (condition.Kind == TimelineEarlyPolicyInputKind.PerceivedObject)
                hasPerceivedObjectCondition = true;
        }

        if (declaration.Effects.Count == 0)
            return Reject(id, TimelineEarlyPolicyRejectionReason.EmptyPolicy, $"Early policy '{id}' declares no effects.", null);

        var seenEffectKinds = new HashSet<TimelineEarlyPolicyEffectKind>();
        for (var i = 0; i < declaration.Effects.Count; i++)
        {
            var effect = declaration.Effects[i];
            if (!string.IsNullOrEmpty(effect.ParseError))
                return Reject(id, TimelineEarlyPolicyRejectionReason.InvalidEffect, $"Early policy '{id}' effect #{i}: {effect.ParseError}", effect.Reference);
            if (!ValidateEarlyPolicyEffect(effect, hasPerceivedObjectCondition, out var reason, out var message))
                return Reject(id, reason, $"Early policy '{id}' effect #{i}: {message}", effect.Reference);
            if (!seenEffectKinds.Add(effect.Kind))
            {
                return Reject(id, TimelineEarlyPolicyRejectionReason.InvalidEffect,
                    $"Early policy '{id}' declares more than one '{effect.Kind}' effect; keep one declaration per output kind.", effect.Reference);
            }
        }

        return null;
    }

    private static bool ValidateEarlyPolicyCondition(
        TimelineEarlyPolicyCondition condition,
        out TimelineEarlyPolicyRejectionReason reason,
        out string message)
    {
        reason = TimelineEarlyPolicyRejectionReason.None;
        message = string.Empty;
        switch (condition.Kind)
        {
            case TimelineEarlyPolicyInputKind.Phase:
                return true;

            case TimelineEarlyPolicyInputKind.PhaseTimeWindow:
                if (condition.OffsetMs < 0 || condition.WindowMs <= 0)
                {
                    reason = TimelineEarlyPolicyRejectionReason.InvalidCondition;
                    message = $"phaseTimeWindow requires offsetMs >= 0 and windowMs > 0 (offsetMs={condition.OffsetMs}, windowMs={condition.WindowMs}).";
                    return false;
                }
                return true;

            case TimelineEarlyPolicyInputKind.PartySlot:
                if (condition.Slots == PartyPositionMask.None)
                {
                    reason = TimelineEarlyPolicyRejectionReason.InvalidCondition;
                    message = "partySlot condition requires at least one party position.";
                    return false;
                }
                return true;

            case TimelineEarlyPolicyInputKind.PerceivedObject:
                return true;

            case TimelineEarlyPolicyInputKind.SelectedTarget:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenInput;
                message = "references the selected target, which is only known after target selection and cannot be used by an early policy.";
                return false;

            case TimelineEarlyPolicyInputKind.JobFact:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenInput;
                message = "references job facts, which are not allowed as early-policy input.";
                return false;

            case TimelineEarlyPolicyInputKind.Command:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenInput;
                message = "references a command; early policies cannot invoke named commands.";
                return false;

            case TimelineEarlyPolicyInputKind.Hotkey:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenInput;
                message = "references a hotkey; early policies cannot trigger hotkeys.";
                return false;

            case TimelineEarlyPolicyInputKind.SettingWrite:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenInput;
                message = "references setting writes; early policies are read-only and cannot mutate settings.";
                return false;

            case TimelineEarlyPolicyInputKind.RuntimeCallback:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenInput;
                message = "references an arbitrary runtime callback; early policies are static declarations only.";
                return false;

            default:
                reason = TimelineEarlyPolicyRejectionReason.UnsupportedInput;
                message = $"unsupported early-policy input kind '{condition.Reference ?? condition.Kind.ToString()}'.";
                return false;
        }
    }

    private static bool ValidateEarlyPolicyEffect(
        TimelineEarlyPolicyEffect effect,
        bool hasPerceivedObjectCondition,
        out TimelineEarlyPolicyRejectionReason reason,
        out string message)
    {
        reason = TimelineEarlyPolicyRejectionReason.None;
        message = string.Empty;
        switch (effect.Kind)
        {
            case TimelineEarlyPolicyEffectKind.TargetPreference:
                if (effect.Preference == TimelineEarlyPolicyTargetPreference.None)
                {
                    reason = TimelineEarlyPolicyRejectionReason.InvalidEffect;
                    message = "targetPreference effect requires a non-default preference.";
                    return false;
                }
                return true;

            case TimelineEarlyPolicyEffectKind.SuppressAutoTarget:
                if (!effect.SuppressAutoTarget)
                {
                    reason = TimelineEarlyPolicyRejectionReason.InvalidEffect;
                    message = "suppressAutoTarget effect can only suppress automatic target selection; revoke by removing the condition.";
                    return false;
                }
                return true;

            case TimelineEarlyPolicyEffectKind.PrePosition:
                if (!float.IsFinite(effect.AnchorX) || !float.IsFinite(effect.AnchorZ)
                    || !float.IsFinite(effect.ToleranceYalms) || effect.ToleranceYalms <= 0f
                    || !float.IsFinite(effect.MaxDetourYalms) || effect.MaxDetourYalms < 0f)
                {
                    reason = TimelineEarlyPolicyRejectionReason.InvalidEffect;
                    message = "prePosition effect requires finite anchors, toleranceYalms > 0 and maxDetourYalms >= 0.";
                    return false;
                }
                if (effect.TtlMs <= 0)
                {
                    reason = TimelineEarlyPolicyRejectionReason.InvalidEffect;
                    message = "prePosition effect requires ttlMs > 0 so it stays revocable.";
                    return false;
                }
                if (!effect.PhaseBound)
                {
                    reason = TimelineEarlyPolicyRejectionReason.InvalidEffect;
                    message = "prePosition effect must be phaseBound so a phase change revokes it.";
                    return false;
                }
                if (effect.AnchorAtPerceivedObject && !hasPerceivedObjectCondition)
                {
                    reason = TimelineEarlyPolicyRejectionReason.InvalidEffect;
                    message = "prePosition anchorAtPerceivedObject requires a perceivedObject condition.";
                    return false;
                }
                return true;

            case TimelineEarlyPolicyEffectKind.Command:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenOutput;
                message = "invokes a command; early policies cannot dispatch commands.";
                return false;

            case TimelineEarlyPolicyEffectKind.Hotkey:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenOutput;
                message = "triggers a hotkey; early policies cannot dispatch hotkeys.";
                return false;

            case TimelineEarlyPolicyEffectKind.SettingWrite:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenOutput;
                message = "writes settings; early policies cannot mutate settings.";
                return false;

            case TimelineEarlyPolicyEffectKind.RuntimeCallback:
                reason = TimelineEarlyPolicyRejectionReason.ForbiddenOutput;
                message = "runs an arbitrary runtime callback; early policies execute no script callbacks.";
                return false;

            default:
                reason = TimelineEarlyPolicyRejectionReason.UnsupportedOutput;
                message = $"unsupported early-policy output kind '{effect.Reference ?? effect.Kind.ToString()}'.";
                return false;
        }
    }

    private static TimelineEarlyPolicyDiagnostic Reject(
        string policyId,
        TimelineEarlyPolicyRejectionReason reason,
        string message,
        string? reference)
        => new(policyId, reason, message, reference);
}
