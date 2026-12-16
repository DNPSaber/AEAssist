using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士跨帧战斗状态追踪器：按执行会话隔离野火确认、倒计时整备保留与战斗起算时刻。</summary>
internal sealed class MachinistTracker
{
    private long _seenSequence;
    private long? _lastEpoch;
    private ulong? _wildfireTarget;
    private long _wildfireUntilMs;
    private long _countdownReassembleHoldUntilMs;
    private long _combatStartSampledAtMs = long.MinValue;

    /// <summary>重置全部跨帧追踪状态。</summary>
    public void Reset()
    {
        _seenSequence = 0;
        _lastEpoch = null;
        ResetExecutionMemory();
    }

    /// <summary>观测当前帧并更新战斗起算时刻与野火确认记录；执行会话变更时返回 <c>true</c>。</summary>
    public bool Observe(ICombatFrame frame, long epoch)
    {
        var epochChanged = _lastEpoch != epoch;
        if (epochChanged)
        {
            _seenSequence = 0;
            ResetExecutionMemory();
            _lastEpoch = epoch;
        }

        if (frame.Encounter.InCombat == true)
        {
            if (_combatStartSampledAtMs == long.MinValue)
                _combatStartSampledAtMs = frame.Header.SampledAtMs;
        }
        else
        {
            _combatStartSampledAtMs = long.MinValue;
        }

        var seen = _seenSequence;
        foreach (ref readonly var entry in frame.ExecutionHistory.Entries.Span)
        {
            if (entry.Sequence <= seen)
                continue;
            _seenSequence = Math.Max(_seenSequence, entry.Sequence);
            if (entry.ActualId != MachinistJobFacts.Wildfire
                || entry.AttemptId.Epoch != epoch
                || entry.State != ExecutionHistoryState.Confirmed
                || entry.ActorObjectId != frame.Player.ObjectId)
            {
                continue;
            }

            var atMs = entry.EffectiveAtMs == ExecutionHistoryEntry.UnknownEffectiveAtMs
                ? entry.OccurredAtMs
                : entry.EffectiveAtMs;
            _wildfireTarget = entry.TargetObjectId;
            _wildfireUntilMs = atMs + MachinistJobFacts.WildfireDurationMs;
        }

        return epochChanged;
    }

    /// <summary>记录倒计时归零首发后暂缓再次施放整备的截止时刻。</summary>
    public void BeginCountdownPull(ICombatFrame frame, long normalGcdMs) =>
        _countdownReassembleHoldUntilMs = frame.Header.SampledAtMs + 2 * normalGcdMs;

    /// <summary>判断当前帧是否允许在倒计时起手保护窗后使用整备。</summary>
    public bool IsReassembleAfterCountdownAllowed(long sampledAtMs) =>
        sampledAtMs >= _countdownReassembleHoldUntilMs;

    /// <summary>判断已确认的野火是否仍在指定目标上生效。</summary>
    public bool IsWildfireActiveOn(ulong targetObjectId, long sampledAtMs) =>
        _wildfireTarget == targetObjectId && _wildfireUntilMs > sampledAtMs;

    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return _combatStartSampledAtMs == long.MinValue
            ? 0
            : Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs);
    }

    private void ResetExecutionMemory()
    {
        _wildfireTarget = null;
        _wildfireUntilMs = 0;
        _countdownReassembleHoldUntilMs = 0;
        _combatStartSampledAtMs = long.MinValue;
    }
}
