using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客跨帧追踪器只读快照：提供进战时间轴参考、相对爆发时钟与脱离近战扇形时长读取（零堆分配）。</summary>
internal readonly record struct ReaperTrackerSnapshot(
    long CombatStartSampledAtMs,
    long OutOfConeSinceMs,
    BurstAnchorTracker BurstAnchor)
{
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

    /// <summary>读取当前帧的相对爆发时钟。</summary>
    public BurstRelativeClock ReadBurstClock(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long activeRaidRemainingMs,
        long? raidExpectedInMs,
        bool ownAnchorActive,
        long? ownCycleCooldownRemainingMs = null) =>
        BurstAnchor.Read(
            frame,
            timeline,
            timelineNowMs,
            activeRaidRemainingMs,
            raidExpectedInMs,
            ownAnchorActive,
            ownCycleCooldownRemainingMs);
}

/// <summary>钐镰客跨帧战斗计时与相对爆发锚点追踪器：维护进战起算时刻及最近一次爆发锚点。</summary>
internal sealed class ReaperTracker
{
    private bool _hasObservedSession;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private long _lastSampledAtMs = long.MinValue;
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private long _outOfConeSinceMs = long.MaxValue;
    private BurstAnchorTracker _burstAnchor;

    /// <summary>获取当前帧跨帧追踪器只读快照。</summary>
    public ReaperTrackerSnapshot Snapshot => new(_combatStartSampledAtMs, _outOfConeSinceMs, _burstAnchor);

    /// <summary>重置跨帧战斗计时与相对爆发锚点状态。</summary>
    public void Reset()
    {
        _hasObservedSession = false;
        _territoryId = 0;
        _runtimeSessionId = 0;
        _lastSampledAtMs = long.MinValue;
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _outOfConeSinceMs = long.MaxValue;
        _burstAnchor.Reset();
    }

    /// <summary>观测当前帧的进战状态、本地战斗起算时刻与相对爆发锚点信号。</summary>
    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null, EntitySnapshot? target = null)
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

            var timelineNowMs = TimelineNowMs(frame);
            var targetId = target?.ObjectId ?? frame.CurrentTarget.ObjectId;
            var arcaneCircleActive = ReaperPolicy.HasStatus(frame, ArcaneCircleStatus);
            var raidBuffActive = RaidBuffQuery.ActiveRemainingMs(frame, targetId, excludePlayerSource: true) > 0;
            var timelineInAllowedBurst = timeline?.CurrentAllowedBurstEndMs(timelineNowMs) is not null;
            _burstAnchor.Observe(frame, arcaneCircleActive || raidBuffActive || timelineInAllowedBurst);
        }
        else
        {
            _outOfConeSinceMs = long.MaxValue;
            _burstAnchor.Observe(frame, false);
        }
    }

    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame) => Snapshot.TimelineNowMs(frame);
}
