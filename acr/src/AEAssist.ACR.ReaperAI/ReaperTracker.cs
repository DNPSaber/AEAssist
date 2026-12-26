using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客跨帧追踪器只读快照：提供进战时间轴参考、自身爆发节拍、脱离近战扇形时长与读条中断时刻读取（零堆分配）。</summary>
internal readonly record struct ReaperTrackerSnapshot(
    long CombatStartSampledAtMs,
    long OutOfConeSinceMs,
    SelfBurstCadenceSnapshot BurstCadence,
    MeleeEngagementSnapshot MeleeEngagement,
    long LastCastCancelledAtMs)
{
    /// <summary>判断最近 <paramref name="graceMs"/> 毫秒内是否刚发生团契/勾刃/播魂种断条。</summary>
    public bool WasCastCancelledRecently(ICombatFrame frame, long graceMs = HardcastGuard.DefaultCastCancelGraceMs) =>
        HardcastGuard.WasCastCancelledRecently(frame, LastCastCancelledAtMs, graceMs);
    /// <summary>返回当前已连续脱离 8y 扇形范围的毫秒数。</summary>
    public long OutOfConeDurationMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && OutOfConeSinceMs != long.MaxValue
            ? Math.Max(0, frame.Header.SampledAtMs - OutOfConeSinceMs)
            : 0;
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

/// <summary>钐镰客跨帧战斗计时与自身爆发节拍追踪器：维护进战起算时刻及自身核心爆发节拍。</summary>
internal sealed class ReaperTracker
{
    private static ReadOnlySpan<uint> TrackedHardcastActionIds => [CommunioId, HarpeId, SoulsowId];

    private bool _hasObservedSession;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private long _lastSampledAtMs = long.MinValue;
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private long _outOfConeSinceMs = long.MaxValue;
    private SelfBurstCadenceTracker _burstCadence;
    private MeleeEngagementTracker _meleeEngagement;
    private CastCancelTracker _castCancel;

    /// <summary>获取当前帧跨帧追踪器只读快照。</summary>
    public ReaperTrackerSnapshot Snapshot => new(
        _combatStartSampledAtMs,
        _outOfConeSinceMs,
        _burstCadence.Snapshot,
        _meleeEngagement.Snapshot,
        _castCancel.LastCastCancelledAtMs);

    /// <summary>重置跨帧战斗计时、读条中断追踪与自身爆发节拍状态。</summary>
    public void Reset()
    {
        _hasObservedSession = false;
        _territoryId = 0;
        _runtimeSessionId = 0;
        _lastSampledAtMs = long.MinValue;
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _outOfConeSinceMs = long.MaxValue;
        _burstCadence.Reset();
        _meleeEngagement.Reset();
        _castCancel.Reset();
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
        _castCancel.Observe(frame, TrackedHardcastActionIds);

        if (inCombat)
        {
            var outOfCone = target is { } enemy
                && FrameQuery.HitboxDistanceYalms(frame.Player, enemy) is > ConeRange;
            if (outOfCone)
            {
                if (_outOfConeSinceMs == long.MaxValue)
                    _outOfConeSinceMs = frame.Header.SampledAtMs;
            }
            else
            {
                _outOfConeSinceMs = long.MaxValue;
            }

            var arcaneCircleActive = ReaperPolicy.HasStatus(frame, ArcaneCircleStatus);
            _burstCadence.ObserveOwnBurst(frame, arcaneCircleActive);
        }
        else
        {
            _outOfConeSinceMs = long.MaxValue;
            _burstCadence.ObserveOwnBurst(frame, false);
        }
    }

    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame) => Snapshot.TimelineNowMs(frame);
}
