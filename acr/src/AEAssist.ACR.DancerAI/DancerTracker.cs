using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct DancerTrackerSnapshot(long CombatStartSampledAtMs)
{
    /// <summary>计算当前时间轴推进毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
    }
}

/// <summary>舞者跨帧运行态追踪器：由 <see cref="Observe"/> 维护入战采样基准，向求值阶段提供不可变值快照。</summary>
internal sealed class DancerTracker
{
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
    }

    /// <summary>在每帧更新时观测战斗起止并记录入战采样基准时刻。</summary>
    public void Observe(ICombatFrame frame)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改任何内部状态）。</summary>
    public DancerTrackerSnapshot CaptureSnapshot() => new(_combatStartSampledAtMs);
}
