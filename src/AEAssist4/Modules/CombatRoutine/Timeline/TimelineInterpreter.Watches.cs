using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Scripting;


namespace AEAssist4.CombatRoutine;

// 时间轴监听项、副本机制感知器与爆发窗口的每帧求值及动作派发逻辑。
public sealed partial class TimelineInterpreter
{
    private void EvaluateEncounterSensors(
        string effectivePhaseId,
        in CombatFrame frame,
        bool includeOnPhaseEnter,
        bool includeNonEnter,
        EncounterSensorHost? encounterSensorHost)
    {
        var sensorIndices = ResolvePhaseEncounterSensorIndices(effectivePhaseId);
        for (var i = 0; i < sensorIndices.Length; i++)
        {
            var idx = sensorIndices[i];
            var sensor = _encounterSensors[idx];
            if (sensor.Kind == TimelineWatchKind.PhaseEnter)
            {
                if (!includeOnPhaseEnter || _sensorCompletedThisVisit[idx])
                    continue;

                _sensorCompletedThisVisit[idx] = true;
                ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                continue;
            }

            if (!includeNonEnter)
                continue;

            EvaluateNonEnterEncounterSensor(idx, sensor, effectivePhaseId, in frame, encounterSensorHost);
        }
    }

    private void EvaluateNonEnterEncounterSensor(
        int idx,
        TimelineCompiledEncounterSensor sensor,
        string effectivePhaseId,
        in CombatFrame frame,
        EncounterSensorHost? encounterSensorHost)
    {
        switch (sensor.Kind)
        {
            case TimelineWatchKind.PhaseFrame:
                ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                return;

            case TimelineWatchKind.StatusApplied:
            {
                var currMet = HasScopedStatus(in frame, sensor.StatusScope, sensor.StatusId, sensor.MinStacks, sensor.MinRemainingMs);
                var prevMet = _sensorPrevConditionMet[idx];
                _sensorPrevConditionMet[idx] = currMet;

                var edge = (!prevMet && currMet) || HasStatusAppliedEvent(in frame, sensor.StatusScope, sensor.StatusId, sensor.MinStacks);
                if (edge)
                    ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                return;
            }

            case TimelineWatchKind.BossCast:
            {
                var matches = CountBossCastMatches(in frame, sensor.CastActionId, sensor.CastStage);
                var triggered = false;
                if (sensor.Occurrence == 0)
                {
                    triggered = matches > 0;
                }
                else if (!_sensorCompletedThisVisit[idx] && matches > 0)
                {
                    _sensorMatchCountThisVisit[idx] += matches;
                    if (_sensorMatchCountThisVisit[idx] >= sensor.Occurrence)
                    {
                        _sensorCompletedThisVisit[idx] = true;
                        triggered = true;
                    }
                }

                if (triggered)
                    ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                return;
            }

            case TimelineWatchKind.CombatEvent:
            {
                var matches = CountCombatEventMatches(in frame, sensor.EventKind, sensor.CombatEventActionId, sensor.ActorDataId);
                var triggered = false;
                if (sensor.Occurrence == 0)
                {
                    triggered = matches > 0;
                }
                else if (!_sensorCompletedThisVisit[idx] && matches > 0)
                {
                    _sensorMatchCountThisVisit[idx] += matches;
                    if (_sensorMatchCountThisVisit[idx] >= sensor.Occurrence)
                    {
                        _sensorCompletedThisVisit[idx] = true;
                        triggered = true;
                    }
                }

                if (triggered)
                    ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                return;
            }
        }
    }

    private void ExecuteEncounterSensorAction(
        TimelineCompiledEncounterSensor sensor,
        string effectivePhaseId,
        in CombatFrame frame,
        EncounterSensorHost? encounterSensorHost)
    {
        if (CombatLog.IsActive)
        {
            var level = sensor.Kind == TimelineWatchKind.PhaseFrame ? CombatLogLevel.Debug : CombatLogLevel.Info;
            CombatLog.Write(
                level,
                CombatLogCategory.Enc,
                "enc.sensor.watch",
                nameof(TimelineInterpreter),
                null,
                CombatLog.Field("watchKind", sensor.Kind.ToString()),
                CombatLog.Field("watchId", FormatSensorId(sensor)),
                CombatLog.Field("phaseId", effectivePhaseId),
                CombatLog.Field("detail", FormatSensorDetail(sensor)));
        }

        switch (sensor.ActionKind)
        {
            case TimelineEncounterSensorActionKind.SetVariable:
                if (sensor.VariableName is { } varName && sensor.VariableValue is { } varValue)
                {
                    if (encounterSensorHost is not null)
                    {
                        if (encounterSensorHost.ApplyDeclarativeVariable(varName, varValue))
                            _variableValues[varName] = TimelineValue.FromUtf8String(varValue);
                    }
                    else
                    {
                        var oldVal = _variableValues.TryGetValue(varName, out var prevTv) ? prevTv.Utf8String : null;
                        _variableValues[varName] = TimelineValue.FromUtf8String(varValue);
                        if (!string.Equals(oldVal, varValue, StringComparison.Ordinal) && CombatLog.IsActive)
                        {
                            CombatLog.Info(
                                CombatLogCategory.Enc,
                                "enc.sensor.var",
                                nameof(TimelineInterpreter),
                                null,
                                CombatLog.Field("key", varName),
                                oldVal is null ? CombatLog.FieldNull("oldVal") : CombatLog.Field("oldVal", oldVal),
                                CombatLog.Field("newVal", varValue),
                                CombatLog.Field("kind", "variable"),
                                CombatLog.Field("source", "declarative"));
                        }
                    }
                }
                return;

            case TimelineEncounterSensorActionKind.Observe:
                if (encounterSensorHost is not null && sensor.ObserveCallback is { } cb)
                    encounterSensorHost.InvokeObserve(cb, in frame);
                return;
        }
    }

    private void EvaluateStaticBurst(
        string effectivePhaseId,
        long phaseElapsedMs,
        long combatElapsedMs,
        out bool staticHold,
        out TimelineBurstPolicy policy,
        out long windowRemainingMs,
        out long nextWindowInMs,
        out long? windowElapsedMs)
    {
        TimelineBurstWindow[] spans;
        long evalTime;
        if (_hasPhaseBurstWindows)
        {
            spans = !string.IsNullOrEmpty(effectivePhaseId) && _phaseBurstSpans.TryGetValue(effectivePhaseId, out var bucket)
                ? bucket
                : _wildcardBurstSpans;
            evalTime = phaseElapsedMs;
        }
        else
        {
            spans = _scheduleBurstSpans;
            evalTime = combatElapsedMs;
        }

        staticHold = false;
        policy = _hasAnyAllowedBurstWindows ? TimelineBurstPolicy.Forbidden : TimelineBurstPolicy.Unspecified;
        windowRemainingMs = 0L;
        windowElapsedMs = null;
        nextWindowInMs = long.MaxValue;

        var foundFuture = false;
        for (var i = 0; i < spans.Length; i++)
        {
            var span = spans[i];
            if (evalTime >= span.StartMs && evalTime < span.EndMs)
            {
                if (span.Mode == TimelineBurstMode.Forbidden)
                {
                    staticHold = true;
                    policy = TimelineBurstPolicy.Forbidden;
                }
                else
                {
                    policy = TimelineBurstPolicy.Allowed;
                    windowRemainingMs = Math.Max(1L, span.EndMs - evalTime);
                    windowElapsedMs = Math.Max(0L, evalTime - span.StartMs);
                }
            }
            else if (!foundFuture && span.Mode == TimelineBurstMode.Allowed && span.StartMs > evalTime)
            {
                nextWindowInMs = span.StartMs - evalTime;
                foundFuture = true;
            }
        }

        if (!foundFuture
            && _hasPhaseBurstWindows
            && !string.IsNullOrEmpty(effectivePhaseId)
            && _phaseNextAllowedLookahead.TryGetValue(effectivePhaseId, out var lookahead))
        {
            nextWindowInMs = Math.Max(0L, lookahead.ExpectedDurationMs - evalTime) + lookahead.NextPhaseAllowedOffsetMs;
        }
    }

    private void EvaluateCountdownWatch(
        int idx,
        long countdownRemainingMs,
        in CombatFrame frame,
        long nowMs,
        int transitionCount,
        TimelineScriptHost? scriptHost)
    {
        if (_watchCompletedThisVisit[idx])
            return;

        var watch = _watches[idx];
        var startRemainingMs = watch.CountdownRemainingMs;
        var endRemainingMs = startRemainingMs - watch.WindowMs;
        if (countdownRemainingMs > startRemainingMs)
            return;

        if (countdownRemainingMs < endRemainingMs)
        {
            _watchCompletedThisVisit[idx] = true;
            _watchPollingActive[idx] = false;
            EmitWatchExpire(idx, watch, "countdown", "window_elapsed");
            return;
        }

        if (!watch.AllowedPositions.Matches(frame.Player.PartyPosition))
        {
            if (_watchPollingActive[idx])
            {
                _watchPollingActive[idx] = false;
                EmitWatchExpire(idx, watch, "countdown", "position_mismatch");
            }
            return;
        }

        var isRetryableCommand = watch.ActionKind == TimelineWatchActionKind.Command && watch.RetryUntilWindowEnd;
        if (watch.ActionKind == TimelineWatchActionKind.Poll)
        {
            if (!_watchPollingActive[idx])
            {
                _watchPollingActive[idx] = true;
                EmitWatchFire(idx, watch, "countdown");
            }
        }
        else if (!isRetryableCommand || !_watchRetryFireLogged[idx])
        {
            if (isRetryableCommand)
                _watchRetryFireLogged[idx] = true;
            EmitWatchFire(idx, watch, "countdown");
        }

        if (ExecuteWatchAction(idx, "countdown", in frame, nowMs, transitionCount, scriptHost))
        {
            _watchCompletedThisVisit[idx] = true;
            if (watch.ActionKind == TimelineWatchActionKind.Poll)
            {
                _watchPollingActive[idx] = false;
                EmitWatchExpire(idx, watch, "countdown", "poll_completed");
            }
        }
    }

    private void EvaluatePullInitWatch(
        int idx,
        in CombatFrame frame,
        long nowMs,
        int transitionCount,
        TimelineScriptHost? scriptHost)
    {
        if (_watchCompletedThisVisit[idx])
            return;

        var watch = _watches[idx];
        if (!watch.AllowedPositions.Matches(frame.Player.PartyPosition))
        {
            if (_watchPollingActive[idx])
            {
                _watchPollingActive[idx] = false;
                EmitWatchExpire(idx, watch, "pull_init", "position_mismatch");
            }
            _watchCompletedThisVisit[idx] = true;
            return;
        }

        if (watch.ActionKind != TimelineWatchActionKind.Poll)
            EmitWatchFire(idx, watch, "pull_init");
        else if (!_watchPollingActive[idx])
        {
            _watchPollingActive[idx] = true;
            EmitWatchFire(idx, watch, "pull_init");
        }

        if (ExecuteWatchAction(idx, "pull_init", in frame, nowMs, transitionCount, scriptHost))
        {
            _watchCompletedThisVisit[idx] = true;
            if (watch.ActionKind == TimelineWatchActionKind.Poll)
            {
                _watchPollingActive[idx] = false;
                EmitWatchExpire(idx, watch, "pull_init", "poll_completed");
            }
        }
    }

    private void EvaluateWindowedWatch(
        int idx,
        TimelineCompiledWatch watch,
        long startMs,
        string effectivePhaseId,
        bool positionMatches,
        in CombatFrame frame,
        long nowMs,
        long phaseElapsedMs,
        int transitionCount,
        TimelineScriptHost? scriptHost)
    {
        if (_watchCompletedThisVisit[idx])
            return;

        var endMs = SaturatingAdd(startMs, watch.WindowMs);
        if (phaseElapsedMs < startMs)
            return;

        if (phaseElapsedMs >= endMs)
        {
            _watchCompletedThisVisit[idx] = true;
            _watchPollingActive[idx] = false;
            EmitWatchExpire(idx, watch, effectivePhaseId, "window_elapsed");
            return;
        }

        if (!positionMatches)
        {
            if (_watchPollingActive[idx])
            {
                _watchPollingActive[idx] = false;
                EmitWatchExpire(idx, watch, effectivePhaseId, "position_mismatch");
            }
            return;
        }

        var isRetryableCommand = watch.ActionKind == TimelineWatchActionKind.Command && watch.RetryUntilWindowEnd;
        if (watch.ActionKind == TimelineWatchActionKind.Poll)
        {
            if (!_watchPollingActive[idx])
            {
                _watchPollingActive[idx] = true;
                EmitWatchFire(idx, watch, effectivePhaseId);
            }
        }
        else if (!_watchRetryFireLogged[idx])
        {
            _watchRetryFireLogged[idx] = true;
            EmitWatchFire(idx, watch, effectivePhaseId);
        }

        if (ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
        {
            _watchCompletedThisVisit[idx] = true;
            if (watch.ActionKind == TimelineWatchActionKind.Poll)
            {
                _watchPollingActive[idx] = false;
                EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
            }
        }
    }

    private void EvaluateWatch(
        int idx,
        string effectivePhaseId,
        in CombatFrame frame,
        long nowMs,
        long phaseElapsedMs,
        int transitionCount,
        TimelineScriptHost? scriptHost)
    {
        var watch = _watches[idx];
        var positionMatches = watch.AllowedPositions.Matches(frame.Player.PartyPosition);

        switch (watch.Kind)
        {
            case TimelineWatchKind.Mechanic:
                EvaluateWindowedWatch(
                    idx,
                    watch,
                    watch.TriggerOffsetMs!.Value,
                    effectivePhaseId,
                    positionMatches,
                    in frame,
                    nowMs,
                    phaseElapsedMs,
                    transitionCount,
                    scriptHost);
                return;

            case TimelineWatchKind.PhaseTime:
                EvaluateWindowedWatch(
                    idx,
                    watch,
                    watch.OffsetMs,
                    effectivePhaseId,
                    positionMatches,
                    in frame,
                    nowMs,
                    phaseElapsedMs,
                    transitionCount,
                    scriptHost);
                return;

            case TimelineWatchKind.PhaseEnter:
            {
                if (_watchCompletedThisVisit[idx])
                    return;

                if (!positionMatches)
                {
                    if (_watchPollingActive[idx])
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "position_mismatch");
                    }
                    _watchCompletedThisVisit[idx] = true;
                    return;
                }

                if (watch.ActionKind != TimelineWatchActionKind.Poll)
                    EmitWatchFire(idx, watch, effectivePhaseId);
                else if (!_watchPollingActive[idx])
                {
                    _watchPollingActive[idx] = true;
                    EmitWatchFire(idx, watch, effectivePhaseId);
                }

                if (ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                {
                    _watchCompletedThisVisit[idx] = true;
                    if (watch.ActionKind == TimelineWatchActionKind.Poll)
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                return;
            }

            case TimelineWatchKind.PhaseFrame:
            {
                if (!positionMatches)
                {
                    if (_watchPollingActive[idx])
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "position_mismatch");
                    }
                    return;
                }

                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (_watchCompletedThisVisit[idx])
                        return;
                    if (!_watchPollingActive[idx])
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchCompletedThisVisit[idx] = true;
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                else
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                return;
            }

            case TimelineWatchKind.StatusApplied:
            {
                var currMet = HasScopedStatus(in frame, watch.StatusScope, watch.StatusId, watch.MinStacks, watch.MinRemainingMs);
                var prevMet = _watchPrevConditionMet[idx];
                _watchPrevConditionMet[idx] = currMet;

                if (!positionMatches)
                {
                    if (_watchPollingActive[idx])
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "position_mismatch");
                    }
                    return;
                }

                var edge = (!prevMet && currMet) || HasStatusAppliedEvent(in frame, watch.StatusScope, watch.StatusId, watch.MinStacks);
                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (edge)
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (_watchPollingActive[idx] && ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                    else if (prevMet && !currMet && !_watchPollingActive[idx])
                    {
                        EmitWatchExpire(idx, watch, effectivePhaseId, "status_lost");
                    }
                }
                else if (edge)
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                else if (prevMet && !currMet)
                {
                    EmitWatchExpire(idx, watch, effectivePhaseId, "status_lost");
                }
                return;
            }

            case TimelineWatchKind.StatusRemoved:
            {
                var currPresent = HasScopedStatus(in frame, watch.StatusScope, watch.StatusId, minStacks: 1, minRemainingMs: 0);
                var prevPresent = _watchPrevConditionMet[idx];
                _watchPrevConditionMet[idx] = currPresent;

                if (!positionMatches)
                {
                    if (_watchPollingActive[idx])
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "position_mismatch");
                    }
                    return;
                }

                var edge = (prevPresent && !currPresent) || HasStatusRemovedEvent(in frame, watch.StatusScope, watch.StatusId);
                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (edge)
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (_watchPollingActive[idx] && ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                else if (edge)
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                return;
            }

            case TimelineWatchKind.BossCast:
            {
                var matches = CountBossCastMatches(in frame, watch.CastActionId, watch.CastStage);
                var triggered = false;
                if (watch.Occurrence == 0)
                {
                    triggered = matches > 0;
                }
                else if (!_watchCompletedThisVisit[idx] && matches > 0)
                {
                    _watchMatchCountThisVisit[idx] += matches;
                    if (_watchMatchCountThisVisit[idx] >= watch.Occurrence)
                    {
                        _watchCompletedThisVisit[idx] = true;
                        triggered = true;
                    }
                }

                if (!positionMatches)
                {
                    if (_watchPollingActive[idx])
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "position_mismatch");
                    }
                    return;
                }

                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (triggered)
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (_watchPollingActive[idx] && ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                else if (triggered)
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                return;
            }

            case TimelineWatchKind.CombatEvent:
            {
                var matches = CountCombatEventMatches(in frame, watch.EventKind, watch.CombatEventActionId, watch.ActorDataId);
                var triggered = false;
                if (watch.Occurrence == 0)
                {
                    triggered = matches > 0;
                }
                else if (!_watchCompletedThisVisit[idx] && matches > 0)
                {
                    _watchMatchCountThisVisit[idx] += matches;
                    if (_watchMatchCountThisVisit[idx] >= watch.Occurrence)
                    {
                        _watchCompletedThisVisit[idx] = true;
                        triggered = true;
                    }
                }

                if (!positionMatches)
                {
                    if (_watchPollingActive[idx])
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "position_mismatch");
                    }
                    return;
                }

                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (triggered)
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (_watchPollingActive[idx] && ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                else if (triggered)
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                return;
            }
        }
    }

    private bool ExecuteWatchAction(
        int idx,
        string effectivePhaseId,
        in CombatFrame frame,
        long nowMs,
        int transitionCount,
        TimelineScriptHost? scriptHost)
    {
        var watch = _watches[idx];
        switch (watch.ActionKind)
        {
            case TimelineWatchActionKind.Command:
            case TimelineWatchActionKind.Mutation:
            case TimelineWatchActionKind.Hotkey:
            {
                var isRetryableCommand = watch.ActionKind == TimelineWatchActionKind.Command && watch.RetryUntilWindowEnd;
                if (_prebuiltActions[idx] is not { } action)
                    return !isRetryableCommand;

                var dispatched = false;
                if (_dispatchedCount < _dispatched.Length)
                {
                    _dispatchedNodeIds[_dispatchedCount] = _prebuiltNodeIds[idx];
                    _dispatchedWatchIndices[_dispatchedCount] = idx;
                    _dispatched[_dispatchedCount++] = action;
                    dispatched = true;
                }
                else if (CombatLog.IsActive)
                {
                    CombatLog.Warning(
                        CombatLogCategory.Job,
                        "job.action.drop",
                        nameof(TimelineInterpreter),
                        null,
                        CombatLog.Field("target", watch.CommandName ?? watch.MutationKey ?? watch.HotkeyKey ?? string.Empty),
                        CombatLog.Field("reason", "action_capacity_exceeded"),
                        CombatLog.Field("phaseId", effectivePhaseId));
                }

                if (!dispatched)
                    return false;

                if (watch.ActionKind == TimelineWatchActionKind.Command && watch.ConfirmActionKey is { } confirmKey)
                {
                    var history = frame.ExecutionHistory.Entries.Span;
                    var watermark = history.IsEmpty ? 0L : history[^1].Sequence;
                    _watchRetryArmedNowMs[idx] = nowMs;
                    var deferConfirmUntilAccepted = isRetryableCommand
                        || watch.Kind is TimelineWatchKind.Mechanic or TimelineWatchKind.PhaseTime;
                    if (deferConfirmUntilAccepted)
                    {
                        _watchRetryArmedWatermark[idx] = watermark;
                        _watchRetryArmedTransitionCount[idx] = transitionCount;
                    }
                    else
                    {
                        ArmPendingConfirmation(
                            idx,
                            watch.CommandName,
                            new ActionCatalogKey(confirmKey),
                            nowMs,
                            SaturatingAdd(nowMs, watch.ConfirmTimeoutMs),
                            watermark,
                            watch.ConfirmPhaseBound,
                            transitionCount);
                    }
                }
                return !isRetryableCommand;
            }

            case TimelineWatchActionKind.HoldBurst:
                ArmDynamicHold(nowMs, watch.HoldBurstMaxDurationMs, watch.HoldBurstPhaseBound, transitionCount);
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Job,
                        "job.action.dispatch",
                        nameof(TimelineInterpreter),
                        null,
                        CombatLog.Field("kind", "mutation"),
                        CombatLog.Field("target", "HoldBurst"),
                        CombatLog.Field("value", watch.HoldBurstMaxDurationMs.ToString(CultureInfo.InvariantCulture)),
                        CombatLog.Field("nodeId", _prebuiltNodeIds[idx]),
                        CombatLog.Field("phaseId", effectivePhaseId));
                }
                return true;

            case TimelineWatchActionKind.ReleaseBurst:
                _dynamicHoldActive = false;
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Job,
                        "job.action.dispatch",
                        nameof(TimelineInterpreter),
                        null,
                        CombatLog.Field("kind", "mutation"),
                        CombatLog.Field("target", "ReleaseBurst"),
                        CombatLog.Field("value", "false"),
                        CombatLog.Field("nodeId", _prebuiltNodeIds[idx]),
                        CombatLog.Field("phaseId", effectivePhaseId));
                }
                return true;

            case TimelineWatchActionKind.Run:
                if (scriptHost is not null && watch.ActionCallback is { } cb)
                {
                    scriptHost.InvokeActionCallback(cb, in frame);
                    if (CombatLog.IsActive)
                    {
                        CombatLog.Info(
                            CombatLogCategory.Job,
                            "job.action.dispatch",
                            nameof(TimelineInterpreter),
                            null,
                            CombatLog.Field("kind", "script"),
                            CombatLog.Field("target", cb.Method.Name),
                            CombatLog.Field("value", "Run"),
                            CombatLog.Field("nodeId", _prebuiltNodeIds[idx]),
                            CombatLog.Field("phaseId", effectivePhaseId));
                    }
                }
                return true;

            case TimelineWatchActionKind.Poll:
                if (scriptHost is not null && watch.PollingCallback is { } pollCb)
                {
                    var done = scriptHost.InvokePollingCallback(pollCb, in frame);
                    if (CombatLog.IsActive)
                    {
                        CombatLog.Write(
                            done ? CombatLogLevel.Info : CombatLogLevel.Debug,
                            CombatLogCategory.Job,
                            "job.action.dispatch",
                            nameof(TimelineInterpreter),
                            null,
                            CombatLog.Field("kind", "script"),
                            CombatLog.Field("target", pollCb.Method.Name),
                            CombatLog.Field("value", done ? "Poll:done" : "Poll:active"),
                            CombatLog.Field("nodeId", _prebuiltNodeIds[idx]),
                            CombatLog.Field("phaseId", effectivePhaseId));
                    }
                    return done;
                }
                return false;

            default:
                return true;
        }
    }
}
