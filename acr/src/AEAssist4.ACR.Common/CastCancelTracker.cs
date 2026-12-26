using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 跨帧零分配读条中断追踪器（纯值类型）：观测 <see cref="CombatEventKind.CastCancelled"/> 与执行历史终态失败，
/// 配合 <see cref="HardcastGuard"/> 在移动机制期间防止短读条（如居合术、奥义斩浪、团契、勾刃、播魂种）连环复读断条。
/// </summary>
public struct CastCancelTracker
{
    private bool _hasObservedSession;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private long _lastSampledAtMs;
    private long _lastWindowEndMs;
    private int _lastEventCount;
    private ulong _lastEventSequence;
    private int _lastHistoryCount;
    private bool _lastIsCasting;
    private uint _lastCastActionId;

    private uint _castingActionId;
    private long _castingStartedAtMs;
    private bool _hasCastCancelled;
    private long _lastCastCancelledAtMs;

    /// <summary>最近一次观测到读条中断的帧采样时刻（毫秒）；无记录时返回 <see cref="long.MinValue"/>。</summary>
    public readonly long LastCastCancelledAtMs => _hasCastCancelled ? _lastCastCancelledAtMs : long.MinValue;

    /// <summary>重置跨帧读条与断条追踪状态。</summary>
    public void Reset()
    {
        _hasObservedSession = false;
        _territoryId = 0;
        _runtimeSessionId = 0;
        _lastSampledAtMs = long.MinValue;
        _lastWindowEndMs = 0;
        _lastEventCount = 0;
        _lastEventSequence = 0;
        _lastHistoryCount = 0;
        _lastIsCasting = false;
        _lastCastActionId = 0;
        _castingActionId = 0;
        _castingStartedAtMs = 0;
        _hasCastCancelled = false;
        _lastCastCancelledAtMs = long.MinValue;
    }

    /// <summary>手动记录一次读条/引导提前中断时刻（毫秒）。</summary>
    public void RecordCancelled(long sampledAtMs)
    {
        _hasCastCancelled = true;
        _lastCastCancelledAtMs = sampledAtMs;
        _castingActionId = 0;
        _castingStartedAtMs = 0;
    }

    /// <summary>判断最近 <paramref name="graceMs"/> 毫秒内是否刚发生读条中断。</summary>
    public readonly bool WasCancelledRecently(ICombatFrame frame, long graceMs = HardcastGuard.DefaultCastCancelGraceMs) =>
        HardcastGuard.WasCastCancelledRecently(frame, LastCastCancelledAtMs, graceMs);

    /// <summary>
    /// 按帧观测玩家咏唱与断条事件；<paramref name="trackedActionIds"/> 为空时跟踪本地玩家全部读条动作。
    /// </summary>
    public void Observe(ICombatFrame frame, ReadOnlySpan<uint> trackedActionIds = default)
    {
        var nowMs = frame.Header.SampledAtMs;
        if (_hasObservedSession
            && (frame.Header.TerritoryId != _territoryId
                || frame.Header.RuntimeSessionId != _runtimeSessionId
                || nowMs < _lastSampledAtMs))
        {
            Reset();
        }

        var isCastingNow = frame.Player.IsCasting == true;
        var castActionNow = frame.Player.CastActionId ?? 0u;
        var eventSpan = frame.Events.Events.Span;
        var eventCount = eventSpan.Length;
        var lastEventSequence = eventCount > 0 ? eventSpan[^1].SourceSequence : 0UL;
        var historyCount = frame.ExecutionHistory.Entries.Length;
        if (_hasObservedSession
            && _territoryId == frame.Header.TerritoryId
            && _runtimeSessionId == frame.Header.RuntimeSessionId
            && _lastSampledAtMs == nowMs
            && _lastWindowEndMs == frame.Events.WindowEndMs
            && _lastEventCount == eventCount
            && _lastEventSequence == lastEventSequence
            && _lastHistoryCount == historyCount
            && _lastIsCasting == isCastingNow
            && _lastCastActionId == castActionNow)
        {
            return;
        }

        _hasObservedSession = true;
        _territoryId = frame.Header.TerritoryId;
        _runtimeSessionId = frame.Header.RuntimeSessionId;
        _lastSampledAtMs = nowMs;
        _lastWindowEndMs = frame.Events.WindowEndMs;
        _lastEventCount = eventCount;
        _lastEventSequence = lastEventSequence;
        _lastHistoryCount = historyCount;
        _lastIsCasting = isCastingNow;
        _lastCastActionId = castActionNow;

        if (frame.Encounter.InCombat != true || frame.Player.IsDead == true)
        {
            _hasCastCancelled = false;
            _lastCastCancelledAtMs = long.MinValue;
            _castingActionId = 0;
            _castingStartedAtMs = 0;
            return;
        }

        var playerId = frame.Player.ObjectId;
        var sawCastCancelled = false;
        if (playerId != 0)
        {
            foreach (ref readonly var evt in frame.Events.Events.Span)
            {
                if (evt.ActorObjectId != playerId || evt.Kind != CombatEventKind.CastCancelled)
                    continue;

                if (trackedActionIds.IsEmpty
                    || MatchesTracked(trackedActionIds, evt.ActionId)
                    || (_castingActionId != 0 && evt.ActionId == _castingActionId))
                {
                    sawCastCancelled = true;
                    break;
                }
            }
        }

        var historyCancelled = _castingActionId != 0
            && IsHistoryTerminallyFailed(frame, _castingActionId, _castingStartedAtMs);
        if (sawCastCancelled || historyCancelled)
        {
            RecordCancelled(nowMs);
            return;
        }

        if (isCastingNow && castActionNow != 0 && (trackedActionIds.IsEmpty || MatchesTracked(trackedActionIds, castActionNow)))
        {
            if (_castingActionId != castActionNow)
            {
                _castingActionId = castActionNow;
                _castingStartedAtMs = nowMs;
            }

            return;
        }

        _castingActionId = 0;
        _castingStartedAtMs = 0;
    }

    private static bool MatchesTracked(ReadOnlySpan<uint> trackedActionIds, uint actionId)
    {
        for (var i = 0; i < trackedActionIds.Length; i++)
        {
            if (trackedActionIds[i] == actionId)
                return true;
        }

        return false;
    }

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
}
