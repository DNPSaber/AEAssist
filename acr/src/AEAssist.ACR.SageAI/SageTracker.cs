using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct SageTrackerSnapshot(
    long CombatStartSampledAtMs,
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

/// <summary>贤者跨帧战斗计时追踪器：维护帧时间戳去重、相对爆发锚点与回退战斗起算时刻，向求值阶段提供只读值快照。</summary>
internal sealed class SageTracker
{
    private const long NeverMs = long.MinValue;
    private long _lastObservedSampledAtMs = NeverMs;
    private long _combatStartSampledAtMs = NeverMs;
    private BurstAnchorTracker _burstAnchor;

    /// <summary>当前跨帧追踪状态的只读值快照。</summary>
    public SageTrackerSnapshot Snapshot => new(_combatStartSampledAtMs, _burstAnchor);

    /// <summary>重置跨帧战斗计时状态。</summary>
    public void Reset()
    {
        _lastObservedSampledAtMs = NeverMs;
        _combatStartSampledAtMs = NeverMs;
        _burstAnchor.Reset();
    }

    /// <summary>按采样时间戳去重观测进战状态、相对爆发锚点并更新战斗起算时刻；仅当采样时刻推进时返回 <c>true</c>。</summary>
    public bool Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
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
            var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(frame);
            var raidBuffActive = RaidBuffQuery.ActiveRemainingMs(frame, targetId, excludePlayerSource: true) > 0;
            var medicated = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) is > 0;
            _burstAnchor.Observe(frame, raidBuffActive || (!hasPartyBuffer && medicated));
        }
        else
        {
            _combatStartSampledAtMs = NeverMs;
            _burstAnchor.Observe(frame, false);
        }

        return true;
    }
}
