using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct ScholarTrackerSnapshot(
    long CombatStartSampledAtMs,
    bool IsSoilSettled,
    BurstAnchorTracker BurstAnchor)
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

/// <summary>学者跨帧运行态追踪器：维护帧时间戳去重、战斗起算时刻、相对爆发锚点与野战治疗阵停稳检测，提供只读值快照。</summary>
internal sealed class ScholarTracker
{
    private const long NeverMs = long.MinValue;
    private const long SoilSettledMinMs = 1_000;

    private readonly MotionStateTracker _motion = new();
    private bool _motionObserved;
    private long _lastObservedSampledAtMs = NeverMs;
    private long _combatStartSampledAtMs = NeverMs;
    private BurstAnchorTracker _burstAnchor;

    /// <summary>构造指定帧的只读追踪器快照。</summary>
    public ScholarTrackerSnapshot Snapshot(ICombatFrame frame)
    {
        var isSoilSettled = _motionObserved
            ? _motion.IsSettled(frame, SoilSettledMinMs)
            : frame.Player.IsMoving != true;
        return new ScholarTrackerSnapshot(_combatStartSampledAtMs, isSoilSettled, _burstAnchor);
    }

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _motion.Reset();
        _motionObserved = false;
        _lastObservedSampledAtMs = NeverMs;
        _combatStartSampledAtMs = NeverMs;
        _burstAnchor.Reset();
    }

    /// <summary>在帧更新周期观测进战状态、时间轴基准、相对爆发锚点与停稳状态；仅当采样时刻推进时返回 <c>true</c>。</summary>
    public bool ObserveUpdate(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        var advanced = ObserveFrame(frame, timeline);
        _motion.Observe(frame, TargetQuery.TryAttackTarget(frame, out _, out _));
        _motionObserved = true;
        return advanced;
    }

    /// <summary>按采样时间戳去重观测进战状态、战斗起算时刻与相对爆发锚点；仅当采样时刻推进时返回 <c>true</c>。</summary>
    public bool ObserveFrame(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        var sampledAtMs = frame.Header.SampledAtMs;
        if (_lastObservedSampledAtMs == sampledAtMs)
            return false;

        _lastObservedSampledAtMs = sampledAtMs;
        if (frame.Encounter.InCombat == true)
        {
            if (_combatStartSampledAtMs == NeverMs)
                _combatStartSampledAtMs = sampledAtMs;

            var targetId = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, AttackRange)
                ? attackTarget.ObjectId
                : frame.CurrentTarget.ObjectId;
            var ownChainActive = targetId is { } id && id != 0
                && FrameQuery.OwnedStatusRemaining(frame, id, ChainStratagemStatus) is > 0;
            var raidBuffActive = RaidBuffQuery.ActiveRemainingMs(frame, targetId, excludePlayerSource: true) > 0;
            _burstAnchor.Observe(frame, ownChainActive || raidBuffActive);
        }
        else
        {
            _combatStartSampledAtMs = NeverMs;
            _burstAnchor.Observe(frame, false);
        }

        return true;
    }
}
