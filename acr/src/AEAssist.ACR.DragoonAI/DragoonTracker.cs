using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist.ACR.DragoonAI;

/// <summary>龙骑士跨帧追踪器只读快照：提供进战时间轴参考与自身爆发节拍快照读取（零堆分配）。</summary>
internal readonly record struct DragoonTrackerSnapshot(
    long CombatStartSampledAtMs,
    SelfBurstCadenceSnapshot BurstCadence,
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

/// <summary>龙骑士跨帧战斗计时与自身爆发节拍追踪器：维护进战起算时刻及自身核心爆发节拍。</summary>
internal sealed class DragoonTracker
{
    private bool _hasObservedSession;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private long _lastSampledAtMs = long.MinValue;
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private SelfBurstCadenceTracker _burstCadence;
    private MeleeEngagementTracker _meleeEngagement;

    /// <summary>获取当前帧跨帧追踪器只读快照。</summary>
    public DragoonTrackerSnapshot Snapshot => new(_combatStartSampledAtMs, _burstCadence.Snapshot, _meleeEngagement.Snapshot);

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
            var hasLitany = RoutineGuard.TryActiveLevel(frame, JobId.Dragoon, MinLevel, MaxLevel, out var level)
                && level >= BattleLitanyLevel;
            var ownBurstActive = hasLitany
                ? DragoonPolicy.Remaining(frame, BattleLitanyStatus) > 0
                : DragoonPolicy.HasStatus(frame, LanceChargeStatus);
            _burstCadence.ObserveOwnBurst(frame, ownBurstActive);
        }
        else
        {
            _burstCadence.ObserveOwnBurst(frame, false);
        }
    }

    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame) => Snapshot.TimelineNowMs(frame);
}
