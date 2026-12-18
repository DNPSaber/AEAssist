using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>白魔法师跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct WhiteMageTrackerSnapshot(
    long CombatStartSampledAtMs,
    SelfBurstCadenceSnapshot BurstCadence)
{
    private const long NeverMs = long.MinValue;

    /// <summary>计算当前时间轴推进毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;

        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);

        return CombatStartSampledAtMs == NeverMs
            ? 0
            : Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs);
    }
}

/// <summary>白魔法师跨帧运行态追踪器：由 <see cref="Observe"/> 维护入战采样基准、相对爆发锚点并去重同帧观测，向求值阶段提供不可变值快照。</summary>
internal sealed class WhiteMageTracker
{
    private const long NeverMs = long.MinValue;

    private long _lastObservedSampledAtMs = NeverMs;
    private long _combatStartSampledAtMs = NeverMs;
    private SelfBurstCadenceTracker _burstCadence;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _lastObservedSampledAtMs = NeverMs;
        _combatStartSampledAtMs = NeverMs;
        _burstCadence.Reset();
    }

    /// <summary>在每帧更新时观测战斗起止与自身爆发节拍；同帧采样重复调用时返回 <c>false</c>。</summary>
    public bool Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        _ = timeline;
        var sampledAtMs = frame.Header.SampledAtMs;
        if (_lastObservedSampledAtMs == sampledAtMs)
            return false;

        _lastObservedSampledAtMs = sampledAtMs;
        if (frame.Encounter.InCombat == true)
        {
            if (_combatStartSampledAtMs == NeverMs)
                _combatStartSampledAtMs = sampledAtMs;

            var presenceActive = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, PresenceStatus) is > 0;
            _burstCadence.ObserveOwnBurst(frame, presenceActive);
        }
        else
        {
            _combatStartSampledAtMs = NeverMs;
            _burstCadence.ObserveOwnBurst(frame, false);
        }

        return true;
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改任何内部状态）。</summary>
    public WhiteMageTrackerSnapshot CaptureSnapshot() => new(_combatStartSampledAtMs, _burstCadence.Snapshot);
}
