using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Sage.SageActions;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct SageTrackerSnapshot(
    long CombatStartSampledAtMs,
    SelfBurstCadenceSnapshot BurstCadence)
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

/// <summary>贤者跨帧战斗计时追踪器：维护帧时间戳去重、自身爆发节拍与回退战斗起算时刻，向求值阶段提供只读值快照。</summary>
internal sealed class SageTracker
{
    private const long NeverMs = long.MinValue;
    private long _lastObservedSampledAtMs = NeverMs;
    private long _combatStartSampledAtMs = NeverMs;
    private SelfBurstCadenceTracker _burstCadence;

    /// <summary>当前跨帧追踪状态的只读值快照。</summary>
    public SageTrackerSnapshot Snapshot => new(_combatStartSampledAtMs, _burstCadence.Snapshot);

    /// <summary>重置跨帧战斗计时状态。</summary>
    public void Reset()
    {
        _lastObservedSampledAtMs = NeverMs;
        _combatStartSampledAtMs = NeverMs;
        _burstCadence.Reset();
    }

    /// <summary>按采样时间戳去重观测进战状态、自身爆发节拍并更新战斗起算时刻；仅当采样时刻推进时返回 <c>true</c>。</summary>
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

            var psycheActive = FrameQuery.RecentlyUsedAction(frame, Psyche.Key, 15_000);
            var medicated = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) is > 0;
            _burstCadence.ObserveOwnBurst(frame, psycheActive || medicated);
        }
        else
        {
            _combatStartSampledAtMs = NeverMs;
            _burstCadence.ObserveOwnBurst(frame, false);
        }

        return true;
    }
}
