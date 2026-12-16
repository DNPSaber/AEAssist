using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师跨帧战斗计时追踪器：维护进战状态与回退战斗起算时刻。</summary>
internal sealed class SummonerTracker
{
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;

    /// <summary>重置跨帧战斗计时状态。</summary>
    public void Reset()
    {
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
    }

    /// <summary>观测当前帧的进战状态并更新本地战斗起算时刻。</summary>
    public void Observe(ICombatFrame frame)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;
    }

    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return _combatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs)
            : 0;
    }
}
