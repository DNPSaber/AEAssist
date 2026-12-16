using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct SageTrackerSnapshot(long CombatStartSampledAtMs)
{
    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;

        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);

        return CombatStartSampledAtMs == long.MinValue
            ? 0
            : Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs);
    }
}

/// <summary>贤者跨帧战斗计时追踪器：维护帧时间戳去重与回退战斗起算时刻，向求值阶段提供只读值快照。</summary>
internal sealed class SageTracker
{
    private const long NeverMs = long.MinValue;
    private long _lastObservedSampledAtMs = NeverMs;
    private long _combatStartSampledAtMs = NeverMs;

    /// <summary>当前跨帧追踪状态的只读值快照。</summary>
    public SageTrackerSnapshot Snapshot => new(_combatStartSampledAtMs);

    /// <summary>重置跨帧战斗计时状态。</summary>
    public void Reset()
    {
        _lastObservedSampledAtMs = NeverMs;
        _combatStartSampledAtMs = NeverMs;
    }

    /// <summary>按采样时间戳去重观测进战状态并更新战斗起算时刻；仅当采样时刻推进时返回 <c>true</c>。</summary>
    public bool Observe(ICombatFrame frame)
    {
        var sampledAtMs = frame.Header.SampledAtMs;
        if (_lastObservedSampledAtMs == sampledAtMs)
            return false;

        _lastObservedSampledAtMs = sampledAtMs;
        if (frame.Encounter.InCombat == true)
        {
            if (_combatStartSampledAtMs == NeverMs)
                _combatStartSampledAtMs = sampledAtMs;
        }
        else
        {
            _combatStartSampledAtMs = NeverMs;
        }

        return true;
    }
}
