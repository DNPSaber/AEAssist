using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>蝰蛇剑士跨帧追踪器只读快照：提供进战时间轴参考与自身爆发节拍快照读取（零堆分配）。</summary>
internal readonly record struct ViperTrackerSnapshot(
    long CombatStartSampledAtMs,
    SelfBurstCadenceSnapshot BurstCadence,
    long LastOwnBurstIntervalMs,
    MeleeEngagementSnapshot MeleeEngagement)
{
    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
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

/// <summary>蝰蛇剑士跨帧战斗计时与自身爆发节拍追踪器：维护进战起算时刻及自身核心爆发节拍。</summary>
internal sealed class ViperTracker
{
    private bool _hasObservedSession;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private long _lastSampledAtMs = long.MinValue;
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private SelfBurstCadenceTracker _burstCadence;
    private MeleeEngagementTracker _meleeEngagement;
    private long _lastBurstStartSampledAtMs = long.MinValue;
    private long _lastOwnBurstIntervalMs;
    private bool _lastOwnBurstActive;

    /// <summary>获取当前帧跨帧追踪器只读快照。</summary>
    public ViperTrackerSnapshot Snapshot => new(_combatStartSampledAtMs, _burstCadence.Snapshot, _lastOwnBurstIntervalMs, _meleeEngagement.Snapshot);

    /// <summary>重置跨帧战斗计时与自身爆发节拍状态。</summary>
    public void Reset()
    {
        _hasObservedSession = false;
        _territoryId = 0;
        _runtimeSessionId = 0;
        _lastSampledAtMs = long.MinValue;
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _burstCadence.Reset();
        _meleeEngagement.Reset();
        _lastBurstStartSampledAtMs = long.MinValue;
        _lastOwnBurstIntervalMs = 0;
        _lastOwnBurstActive = false;
    }

    /// <summary>观测当前帧的进战状态、本地战斗起算时刻与自身核心爆发节拍信号。</summary>
    public void Observe(ICombatFrame frame, EntitySnapshot? target = null)
    {
        if (_hasObservedSession
            && (frame.Header.TerritoryId != _territoryId
                || frame.Header.RuntimeSessionId != _runtimeSessionId
                || frame.Header.SampledAtMs < _lastSampledAtMs))
        {
            Reset();
        }

        _hasObservedSession = true;
        _territoryId = frame.Header.TerritoryId;
        _runtimeSessionId = frame.Header.RuntimeSessionId;
        _lastSampledAtMs = frame.Header.SampledAtMs;

        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;
        _meleeEngagement.Observe(frame, target, MeleeRange);

        if (inCombat)
        {
            var own120BurstActive = ViperPolicy.HasStatus(frame, ReadyToReawakenStatus)
                || FrameQuery.RecentlyUsedAction(frame, SerpentsIre.Key, 20_000);
            if (own120BurstActive && !_lastOwnBurstActive)
            {
                var nowMs = frame.Header.SampledAtMs;
                _lastOwnBurstIntervalMs = _lastBurstStartSampledAtMs != long.MinValue
                    ? Math.Max(0, nowMs - _lastBurstStartSampledAtMs)
                    : 0;
                _lastBurstStartSampledAtMs = nowMs;
            }
            _lastOwnBurstActive = own120BurstActive;
            _burstCadence.ObserveOwnBurst(frame, own120BurstActive);
        }
        else
        {
            _lastOwnBurstActive = false;
            _burstCadence.ObserveOwnBurst(frame, false);
        }
    }

    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame) => Snapshot.TimelineNowMs(frame);
}
