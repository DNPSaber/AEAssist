using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士跨帧战斗状态追踪器：按执行会话隔离野火确认、倒计时整备保留与战斗起算时刻。</summary>
internal sealed class MachinistTracker
{
    private const long WildfirePendingGraceMs = 1_500;
    private const long OverheatSpendDebounceMs = 1_500;
    private static readonly ActionCatalogKey[] OverheatSpendKeys =
    [
        MachinistActions.HeatShot.Key,
        MachinistActions.Crossbow.Key,
    ];

    private long _seenSequence;
    private long? _lastEpoch;
    private ulong? _wildfireTarget;
    private long _wildfireSequence;
    private long _wildfireUntilMs;
    private long _countdownReassembleHoldUntilMs;
    private long _combatStartSampledAtMs = long.MinValue;
    private byte _lastOverheatStacks;
    private long _confirmedOverheatSequence;
    private BurstAnchorTracker _burstAnchor;

    /// <summary>重置全部跨帧追踪状态。</summary>
    public void Reset()
    {
        _seenSequence = 0;
        _lastEpoch = null;
        ResetExecutionMemory();
    }

    /// <summary>观测当前帧并更新战斗起算时刻、野火状态、相对爆发锚点与过热层数消耗序列；执行会话变更时返回 <c>true</c>。</summary>
    public bool Observe(ICombatFrame frame, long epoch, AcrTimelineView? timeline = null)
    {
        var epochChanged = _lastEpoch != epoch;
        if (epochChanged)
        {
            _seenSequence = 0;
            ResetExecutionMemory();
            _lastEpoch = epoch;
        }

        if (frame.Encounter.InCombat == true)
        {
            if (_combatStartSampledAtMs == long.MinValue)
                _combatStartSampledAtMs = frame.Header.SampledAtMs;
        }
        else
        {
            _combatStartSampledAtMs = long.MinValue;
        }

        var overheatStacks = FrameQuery.Status(frame, frame.Player.ObjectId, MachinistJobFacts.OverheatedStatus)?.Stacks ?? 0;
        if (overheatStacks < _lastOverheatStacks
            || (overheatStacks >= MachinistJobFacts.OverheatStacks && _lastOverheatStacks == 0))
        {
            if (FrameQuery.TryFindLatestActiveAction(in frame, OverheatSpendKeys, OverheatSpendDebounceMs, out var latestHeat))
                _confirmedOverheatSequence = Math.Max(_confirmedOverheatSequence, latestHeat.Sequence);
        }
        _lastOverheatStacks = overheatStacks;

        var seen = _seenSequence;
        foreach (ref readonly var entry in frame.ExecutionHistory.Entries.Span)
        {
            if (entry.Sequence <= seen)
                continue;
            _seenSequence = Math.Max(_seenSequence, entry.Sequence);
            if (entry.ActualId != MachinistJobFacts.Wildfire
                || entry.AttemptId.Epoch != epoch
                || entry.ActorObjectId != frame.Player.ObjectId)
            {
                continue;
            }

            if (entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed)
            {
                var atMs = entry.EffectiveAtMs == ExecutionHistoryEntry.UnknownEffectiveAtMs
                    ? entry.OccurredAtMs
                    : entry.EffectiveAtMs;
                var durationMs = entry.State == ExecutionHistoryState.Confirmed
                    ? MachinistJobFacts.WildfireDurationMs
                    : WildfirePendingGraceMs;
                if (entry.Sequence >= _wildfireSequence)
                {
                    _wildfireSequence = entry.Sequence;
                    _wildfireTarget = entry.TargetObjectId;
                    _wildfireUntilMs = atMs + durationMs;
                }
            }
            else if (entry.State is ExecutionHistoryState.Rejected or ExecutionHistoryState.TimedOut or ExecutionHistoryState.Cancelled
                && entry.Sequence >= _wildfireSequence)
            {
                _wildfireSequence = entry.Sequence;
                _wildfireTarget = null;
                _wildfireUntilMs = 0;
            }
        }

        if (frame.Encounter.InCombat == true)
        {
            ulong? targetId = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, MachinistJobFacts.WeaponRangeYalms)
                ? attackTarget.ObjectId
                : frame.CurrentTarget.ObjectId;
            var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(frame);
            var raidBuffActive = RaidBuffQuery.ActiveRemainingMs(frame, targetId, excludePlayerSource: true) > 0;
            var wildfireActive = (targetId is { } wfTid && IsWildfireActiveOn(wfTid, frame.Header.SampledAtMs))
                || (targetId is { } statusTid && FrameQuery.OwnedStatusRemaining(frame, statusTid, MachinistJobFacts.WildfireStatus) > 0);
            var medicated = (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, BurstPotionGuard.MedicatedStatusId) ?? 0) > 0;
            _burstAnchor.Observe(frame, raidBuffActive || (!hasPartyBuffer && (wildfireActive || medicated)));
        }
        else
        {
            _burstAnchor.Observe(frame, false);
        }

        return epochChanged;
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
        _burstAnchor.Read(
            frame,
            timeline,
            timelineNowMs,
            activeRaidRemainingMs,
            raidExpectedInMs,
            ownAnchorActive,
            ownCycleCooldownRemainingMs);

    /// <summary>判断仅剩 1 层过热时是否已有第 5 发烈焰弹/自动弩在途，防止过热结束前多排队一发。</summary>
    public bool IsLastOverheatStackSpent(ICombatFrame frame) =>
        FrameQuery.Status(frame, frame.Player.ObjectId, MachinistJobFacts.OverheatedStatus) is { Stacks: <= 1 }
        && FrameQuery.TryFindLatestActiveAction(in frame, OverheatSpendKeys, OverheatSpendDebounceMs, out var latest)
        && latest.Sequence > _confirmedOverheatSequence;

    /// <summary>记录倒计时归零首发后暂缓再次施放整备的截止时刻。</summary>
    public void BeginCountdownPull(ICombatFrame frame, long normalGcdMs) =>
        _countdownReassembleHoldUntilMs = frame.Header.SampledAtMs + 2 * normalGcdMs;

    /// <summary>判断当前帧是否允许在倒计时起手保护窗后使用整备。</summary>
    public bool IsReassembleAfterCountdownAllowed(long sampledAtMs) =>
        sampledAtMs >= _countdownReassembleHoldUntilMs;

    /// <summary>判断已确认的野火是否仍在指定目标上生效。</summary>
    public bool IsWildfireActiveOn(ulong targetObjectId, long sampledAtMs) =>
        _wildfireTarget == targetObjectId && _wildfireUntilMs > sampledAtMs;

    /// <summary>计算用于时间轴查询的当前战斗经过毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return _combatStartSampledAtMs == long.MinValue
            ? 0
            : Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs);
    }

    private void ResetExecutionMemory()
    {
        _wildfireTarget = null;
        _wildfireSequence = 0;
        _wildfireUntilMs = 0;
        _countdownReassembleHoldUntilMs = 0;
        _combatStartSampledAtMs = long.MinValue;
        _lastOverheatStacks = 0;
        _confirmedOverheatSequence = 0;
        _burstAnchor.Reset();
    }
}
