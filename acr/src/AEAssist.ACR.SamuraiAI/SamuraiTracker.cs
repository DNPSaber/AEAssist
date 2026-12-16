using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>武士跨帧读条追踪器：在 1.3s 居合术/奥义斩浪咏唱完成后至服务端状态回包前提供 1200ms 防重入护栏（零堆分配）。</summary>
internal sealed class SamuraiTracker
{
    internal const long PostCastGraceMs = 1_200;

    private bool _hasObservedFrame;
    private ulong _lastRuntimeSessionId;
    private long _lastSampledAtMs;
    private long _lastWindowEndMs;
    private bool _lastIsCasting;
    private uint _lastCastActionId;

    private uint _castingActionId;
    private long _castingStartedAtMs;
    private ulong _castingTargetId;
    private SamuraiSen _castingBaselineSen;
    private long _castingBaselineDotMs;
    private bool _castingBaselineOgiReady;

    private uint _postCastActionId;
    private long _postCastCompletedAtMs;
    private ulong _postCastTargetId;
    private SamuraiSen _postCastBaselineSen;
    private long _postCastBaselineDotMs;
    private bool _postCastBaselineOgiReady;

    /// <summary>重置跨帧读条追踪与防重入状态。</summary>
    public void Reset()
    {
        _hasObservedFrame = false;
        _lastRuntimeSessionId = 0;
        _lastSampledAtMs = 0;
        _lastWindowEndMs = 0;
        _lastIsCasting = false;
        _lastCastActionId = 0;
        ClearCasting();
        ClearPostCast();
    }

    /// <summary>按帧观测咏唱起止、断条事件与状态回包，维护 1.3s 居合术/斩浪读条后防重入窗口。</summary>
    public void Observe(ICombatFrame frame)
    {
        var isCastingNow = frame.Player.IsCasting == true;
        var castActionNow = frame.Player.CastActionId ?? 0;
        if (_hasObservedFrame
            && _lastRuntimeSessionId == frame.Header.RuntimeSessionId
            && _lastSampledAtMs == frame.Header.SampledAtMs
            && _lastWindowEndMs == frame.Events.WindowEndMs
            && _lastIsCasting == isCastingNow
            && _lastCastActionId == castActionNow)
        {
            return;
        }

        _hasObservedFrame = true;
        _lastRuntimeSessionId = frame.Header.RuntimeSessionId;
        _lastSampledAtMs = frame.Header.SampledAtMs;
        _lastWindowEndMs = frame.Events.WindowEndMs;
        _lastIsCasting = isCastingNow;
        _lastCastActionId = castActionNow;

        if (frame.Encounter.InCombat != true || frame.Player.IsDead == true)
        {
            ClearCasting();
            ClearPostCast();
            return;
        }

        var playerId = frame.Player.ObjectId;
        var sawCastCancelled = false;
        uint finishedEventActionId = 0;
        long finishedEventAtMs = 0;

        foreach (ref readonly var evt in frame.Events.Events.Span)
        {
            if (evt.ActorObjectId != playerId)
                continue;

            if (evt.Kind == CombatEventKind.CastCancelled
                && (IsCastIaijutsuOrOgi(evt.ActionId)
                    || evt.ActionId == _castingActionId
                    || evt.ActionId == _postCastActionId))
            {
                sawCastCancelled = true;
            }
            else if (evt.Kind == CombatEventKind.CastFinished && IsCastIaijutsuOrOgi(evt.ActionId))
            {
                finishedEventActionId = evt.ActionId;
                finishedEventAtMs = evt.ObservedAtMs;
            }
        }

        var gauge = frame.JobGauge?.Samurai ?? default;
        if (sawCastCancelled
            || (_castingActionId != 0 && IsHistoryTerminallyFailed(frame, _castingActionId, _castingStartedAtMs))
            || (_postCastActionId != 0 && IsHistoryTerminallyFailed(frame, _postCastActionId, _postCastCompletedAtMs - 2_000)))
        {
            ClearCasting();
            ClearPostCast();
            return;
        }

        if (frame.Player.IsCasting == true
            && frame.Player.CastActionId is { } castId
            && IsCastIaijutsuOrOgi(castId))
        {
            if (_castingActionId != castId)
            {
                var targetId = frame.Player.CurrentTargetObjectId ?? frame.CurrentTarget.ObjectId ?? 0UL;
                _castingActionId = castId;
                _castingStartedAtMs = frame.Header.SampledAtMs;
                _castingTargetId = targetId;
                _castingBaselineSen = gauge.Sen;
                _castingBaselineDotMs = targetId != 0
                    ? (FrameQuery.OwnedStatusRemaining(frame, targetId, HiganbanaStatus) ?? 0)
                    : 0;
                _castingBaselineOgiReady = SamuraiPolicy.HasStatus(frame, OgiNamikiriReadyStatus);
            }

            ClearPostCast();
            return;
        }

        if (_castingActionId != 0)
        {
            if (!IsCastOutcomeApplied(
                frame,
                _castingActionId,
                in gauge,
                _castingBaselineSen,
                _castingTargetId,
                _castingBaselineDotMs,
                _castingBaselineOgiReady))
            {
                _postCastActionId = _castingActionId;
                _postCastCompletedAtMs = frame.Header.SampledAtMs;
                _postCastTargetId = _castingTargetId;
                _postCastBaselineSen = _castingBaselineSen;
                _postCastBaselineDotMs = _castingBaselineDotMs;
                _postCastBaselineOgiReady = _castingBaselineOgiReady;
            }

            ClearCasting();
        }
        else if (finishedEventActionId != 0)
        {
            var targetId = frame.CurrentTarget.ObjectId ?? 0UL;
            var dotMs = targetId != 0 ? (FrameQuery.OwnedStatusRemaining(frame, targetId, HiganbanaStatus) ?? 0) : 0;
            var ogiReady = SamuraiPolicy.HasStatus(frame, OgiNamikiriReadyStatus);
            if (!IsCastOutcomeApplied(frame, finishedEventActionId, in gauge, gauge.Sen, targetId, dotMs, ogiReady))
            {
                _postCastActionId = finishedEventActionId;
                _postCastCompletedAtMs = finishedEventAtMs > 0 ? finishedEventAtMs : frame.Header.SampledAtMs;
                _postCastTargetId = targetId;
                _postCastBaselineSen = gauge.Sen;
                _postCastBaselineDotMs = dotMs;
                _postCastBaselineOgiReady = ogiReady;
            }
        }

        if (_postCastActionId != 0
            && (frame.Header.SampledAtMs - _postCastCompletedAtMs > PostCastGraceMs
                || IsCastOutcomeApplied(
                    frame,
                    _postCastActionId,
                    in gauge,
                    _postCastBaselineSen,
                    _postCastTargetId,
                    _postCastBaselineDotMs,
                    _postCastBaselineOgiReady)))
        {
            ClearPostCast();
        }
    }

    /// <summary>判断当前是否正处于 1.3s 居合术/奥义斩浪读条完毕后、等待燕回返/闪/彼岸花 DoT 落地的防重入窗口内。</summary>
    public bool IsPostCastPending(ICombatFrame frame, in SamuraiGauge gauge)
    {
        if (frame.Player.IsCasting == true)
            return false;

        if (_postCastActionId != 0)
        {
            if (frame.Header.SampledAtMs - _postCastCompletedAtMs <= PostCastGraceMs
                && !IsCastOutcomeApplied(
                    frame,
                    _postCastActionId,
                    in gauge,
                    _postCastBaselineSen,
                    _postCastTargetId,
                    _postCastBaselineDotMs,
                    _postCastBaselineOgiReady))
            {
                return true;
            }
        }

        return HasUnsettledCastHistoryFallback(frame, in gauge);
    }

    private void ClearCasting()
    {
        _castingActionId = 0;
        _castingStartedAtMs = 0;
        _castingTargetId = 0;
        _castingBaselineSen = SamuraiSen.None;
        _castingBaselineDotMs = 0;
        _castingBaselineOgiReady = false;
    }

    private void ClearPostCast()
    {
        _postCastActionId = 0;
        _postCastCompletedAtMs = 0;
        _postCastTargetId = 0;
        _postCastBaselineSen = SamuraiSen.None;
        _postCastBaselineDotMs = 0;
        _postCastBaselineOgiReady = false;
    }

    private static bool HasUnsettledCastHistoryFallback(ICombatFrame frame, in SamuraiGauge gauge)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        if (entries.IsEmpty)
            return false;

        var sinceMs = frame.Header.SampledAtMs - PostCastGraceMs;
        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs || !IsCastIaijutsuOrOgi(entry.ActualId))
                continue;

            if (entry.State is ExecutionHistoryState.Rejected or ExecutionHistoryState.TimedOut or ExecutionHistoryState.Cancelled)
                return false;

            if (entry.Evidence == ExecutionEvidenceKind.Cast
                && entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed)
            {
                if (entry.ActualId == OgiNamikiri.CanonicalId)
                    return gauge.Kaeshi != SamuraiKaeshi.Namikiri && SamuraiPolicy.HasStatus(frame, OgiNamikiriReadyStatus);

                if (entry.ActualId == Higanbana.CanonicalId)
                    return gauge.Sen != SamuraiSen.None;

                return gauge.Sen != SamuraiSen.None
                    && gauge.Kaeshi == SamuraiKaeshi.None
                    && !HasAnyTsubameStatus(frame);
            }
        }

        return false;
    }

    private static bool IsCastOutcomeApplied(
        ICombatFrame frame,
        uint actionId,
        in SamuraiGauge gauge,
        SamuraiSen baselineSen,
        ulong targetId,
        long baselineDotMs,
        bool baselineOgiReady)
    {
        if (actionId == OgiNamikiri.CanonicalId)
        {
            return gauge.Kaeshi == SamuraiKaeshi.Namikiri
                || (baselineOgiReady && !SamuraiPolicy.HasStatus(frame, OgiNamikiriReadyStatus));
        }

        if (actionId == Higanbana.CanonicalId)
        {
            return gauge.Sen != baselineSen
                || gauge.Sen == SamuraiSen.None
                || (targetId != 0 && (FrameQuery.OwnedStatusRemaining(frame, targetId, HiganbanaStatus) ?? 0) > baselineDotMs);
        }

        return gauge.Sen != baselineSen
            || gauge.Sen == SamuraiSen.None
            || gauge.Kaeshi is SamuraiKaeshi.Setsugekka or SamuraiKaeshi.Goken
            || HasAnyTsubameStatus(frame);
    }

    private static bool HasAnyTsubameStatus(ICombatFrame frame) =>
        SamuraiPolicy.HasStatus(frame, TsubameGaeshiReadyStatus)
        || SamuraiPolicy.HasStatus(frame, TendoKaeshiSetsugekkaReadyStatus)
        || SamuraiPolicy.HasStatus(frame, TendoKaeshiGokenReadyStatus);

    private static bool IsHistoryTerminallyFailed(ICombatFrame frame, uint actionId, long sinceMs)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs - 50 || entry.ActualId != actionId)
                continue;
            if (entry.State is ExecutionHistoryState.Rejected or ExecutionHistoryState.TimedOut or ExecutionHistoryState.Cancelled)
                return true;
            if (entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed)
                return false;
        }

        return false;
    }

    private static bool IsCastIaijutsuOrOgi(uint actionId) =>
        actionId == Higanbana.CanonicalId
        || actionId == TenkaGoken.CanonicalId
        || actionId == MidareSetsugekka.CanonicalId
        || actionId == TendoGoken.CanonicalId
        || actionId == TendoSetsugekka.CanonicalId
        || actionId == OgiNamikiri.CanonicalId;
}
