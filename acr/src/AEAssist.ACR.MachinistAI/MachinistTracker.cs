using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士跨帧战斗状态追踪器：按执行会话隔离野火配对、倒计时取消/整备保留、死亡重置与过热尾发。</summary>
internal sealed class MachinistTracker
{
    private const long WildfirePendingGraceMs = 1_500;
    private const long OverheatSpendDebounceMs = 1_500;
    private static readonly ActionCatalogKey[] OverheatSpendKeys =
    [
        MachinistActions.HeatShot.Key,
        MachinistActions.Crossbow.Key,
    ];
    private static readonly ActionCatalogKey[] ReassembleKeys = [MachinistActions.Reassemble.Key];
    private static readonly ActionCatalogKey[] WildfireKeys = [MachinistActions.Wildfire.Key];

    private long _seenSequence;
    private long? _lastEpoch;
    private long _lastDeadAtMs = long.MinValue;
    private long? _previousSampleMs;
    private long _sampleGapMs;
    private ulong? _wildfireTarget;
    private long _wildfireSequence;
    private long _wildfireUntilMs;
    private bool _wildfireConfirmed;
    private bool _wildfirePairPending;
    private bool _hasLastWildfireAttemptId;
    private AttemptId _lastWildfireAttemptId;
    private long? _expectedPullAtMs;
    private bool _countdownCancelled;
    private long _countdownReassembleHoldUntilMs;
    private long _combatStartSampledAtMs = long.MinValue;
    private byte _lastOverheatStacks;
    private long _confirmedOverheatSequence;
    private AttemptId? _confirmedOverheatAttempt;
    private long? _lastNormalGcdMs;
    private SelfBurstCadenceTracker _burstCadence;
    private MachinistTargetTrend _targetTrend;
    private long _lastGcdCycle;
    private long _lastAnimLockMs;
    private bool _trackingActionLock;
    private bool _ignoreNextLock;
    private long _recentOgcdSubmitMs = long.MinValue;
    private long _actionLockStartMs;
    private long _actionLockPeakEndMs;
    private long _lockSample0;
    private long _lockSample1;
    private long _lockSample2;
    private long _lockSample3;
    private int _lockSampleCount;
    private int _lockSampleIndex;
    private bool _hasReassembleTrackAttempt;
    private AttemptId _reassembleTrackAttemptId;
    private long _reassembleTrackCycle;
    private bool _reassembleTrackSettled;

    /// <summary>当前帧自身核心爆发节拍只读快照（零堆分配）。</summary>
    public SelfBurstCadenceSnapshot BurstCadence => _burstCadence.Snapshot;

    /// <summary>最近采样到的非过热常规战技 GCD 时长（毫秒）。</summary>
    public long? LastNormalGcdMs => _lastNormalGcdMs;

    /// <summary>最近两帧采样间隔（毫秒）。</summary>
    public long SampleGapMs => _sampleGapMs;

    /// <summary>最近常规技能实测动画锁上限（毫秒，含原版客户端 RTT 膨胀；满 3 样本时取次大值过滤单次偶发毛刺，未观测时为 0）。</summary>
    public long ObservedWeaveLockMs
    {
        get
        {
            if (_lockSampleCount == 0)
                return 0;
            if (_lockSampleCount == 1)
                return _lockSample0;
            if (_lockSampleCount == 2)
                return Math.Max(_lockSample0, _lockSample1);

            long max1 = 0, max2 = 0;
            for (var i = 0; i < _lockSampleCount; i++)
            {
                var v = i switch
                {
                    0 => _lockSample0,
                    1 => _lockSample1,
                    2 => _lockSample2,
                    _ => _lockSample3,
                };
                if (v >= max1)
                {
                    max2 = max1;
                    max1 = v;
                }
                else if (v > max2)
                {
                    max2 = v;
                }
            }
            return max2;
        }
    }

    public bool MayLoseTarget(ulong targetId, long nowMs, long requiredMs, long extraHp = 0) =>
        _targetTrend.MayExpireBefore(targetId, nowMs, requiredMs, extraHp);

    public long? BossRemainingMs(ICombatFrame frame, ulong targetId) =>
        _targetTrend.BossRemainingMs(frame, targetId);

    /// <summary>倒计时提前取消且尚未进战时暂停主动开怪。</summary>
    public bool IsCountdownCancelled => _countdownCancelled;

    /// <summary>重置全部跨帧追踪状态。</summary>
    public void Reset()
    {
        _seenSequence = 0;
        _lastEpoch = null;
        ResetExecutionMemory();
    }

    /// <summary>观测倒计时、野火配对、相对爆发锚点与过热层数消耗；执行会话变更时返回 <c>true</c>。</summary>
    public bool Observe(ICombatFrame frame, long epoch, AcrTimelineView? timeline = null)
    {
        var epochChanged = _lastEpoch != epoch;
        if (epochChanged)
        {
            _seenSequence = 0;
            ResetExecutionMemory();
            _lastEpoch = epoch;
        }

        ObserveCountdown(frame);
        var now = frame.Header.SampledAtMs;
        if (_previousSampleMs is { } previous && now > previous)
            _sampleGapMs = now - previous;
        _previousSampleMs = now;

        if (frame.Player.IsDead == true)
        {
            _lastDeadAtMs = now;
            ClearVolatileCombatMemory();
        }

        if (frame.Encounter.InCombat == true)
        {
            if (_combatStartSampledAtMs == long.MinValue)
                _combatStartSampledAtMs = now;
            if (frame.ExecutionWindow.GcdDurationMs is > MachinistJobFacts.BlazingGcdMs and <= MachinistJobFacts.BaseGcdMs and var gcdMs)
                _lastNormalGcdMs = gcdMs;
        }
        else
        {
            _combatStartSampledAtMs = long.MinValue;
            _lastNormalGcdMs = null;
        }

        var overheatStacks = (byte)StatusQuery.OwnedStacks(frame, frame.Player.ObjectId, MachinistJobFacts.OverheatedStatus);
        if (overheatStacks < _lastOverheatStacks
            || (overheatStacks >= MachinistJobFacts.OverheatStacks && _lastOverheatStacks == 0))
        {
            if (FrameQuery.TryFindLatestActiveAction(in frame, OverheatSpendKeys, OverheatSpendDebounceMs, out var latestHeat)
                && latestHeat.Sequence > _confirmedOverheatSequence)
            {
                _confirmedOverheatSequence = latestHeat.Sequence;
                _confirmedOverheatAttempt = latestHeat.AttemptId;
            }
        }
        _lastOverheatStacks = overheatStacks;

        var seen = _seenSequence;
        var overheated = frame.JobGauge?.Machinist is { IsOverheated: true };
        foreach (ref readonly var entry in frame.ExecutionHistory.Entries.Span)
        {
            if (entry.Sequence <= seen)
                continue;
            _seenSequence = Math.Max(_seenSequence, entry.Sequence);
            if (entry.AttemptId.Epoch != epoch || entry.ActorObjectId != frame.Player.ObjectId)
                continue;

            var atMs = EffectiveTimeMs(in entry);
            if (atMs <= _lastDeadAtMs || frame.Player.IsDead == true)
                continue;

            if (entry.State == ExecutionHistoryState.Submitted)
            {
                // 只允许最近一次提交的常规能力技作为起点，宿主通用动作不能沿用上一条请求。
                _ignoreNextLock = entry.ActionKey == MachinistActions.Potion.Key
                    || entry.ActionKey == MachinistPolicy.FlamethrowerKey
                    || entry.ActualId == MachinistJobFacts.Flamethrower;
                var known = MachinistActions.Catalog.TryGetEntry(entry.ActionKey, out var submittedEntry);
                if (_ignoreNextLock || !known)
                    _trackingActionLock = false;
                _recentOgcdSubmitMs = !_ignoreNextLock && known && submittedEntry.Kind == ActionKind.Ogcd
                    ? entry.OccurredAtMs
                    : long.MinValue;
            }

            if (entry.ActualId == MachinistJobFacts.Wildfire)
            {
                if (entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed)
                {
                    var durationMs = entry.State == ExecutionHistoryState.Confirmed
                        ? MachinistJobFacts.WildfireDurationMs
                        : WildfirePendingGraceMs;
                    if (entry.Sequence >= _wildfireSequence)
                    {
                        _wildfireSequence = entry.Sequence;
                        _wildfireTarget = entry.TargetObjectId;
                        _wildfireUntilMs = atMs + durationMs;
                        if (entry.State == ExecutionHistoryState.Confirmed)
                            _wildfireConfirmed = true;
                        if (!_hasLastWildfireAttemptId || entry.AttemptId != _lastWildfireAttemptId)
                        {
                            _hasLastWildfireAttemptId = true;
                            _lastWildfireAttemptId = entry.AttemptId;
                            if (entry.State == ExecutionHistoryState.Submitted)
                                _wildfireConfirmed = false;
                            _wildfirePairPending = !overheated;
                        }
                    }
                }
                else if (entry.State is ExecutionHistoryState.Rejected or ExecutionHistoryState.TimedOut or ExecutionHistoryState.Cancelled
                    && entry.Sequence >= _wildfireSequence)
                {
                    _wildfireSequence = entry.Sequence;
                    _wildfireTarget = null;
                    _wildfireUntilMs = 0;
                    _wildfireConfirmed = false;
                    _wildfirePairPending = false;
                }
            }
            else if (entry.ActualId == MachinistJobFacts.Hypercharge && entry.State == ExecutionHistoryState.Confirmed)
            {
                _wildfirePairPending = false;
            }
            else if (entry.ActualId == MachinistJobFacts.Reassemble
                && entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed
                && (!_hasReassembleTrackAttempt || entry.AttemptId != _reassembleTrackAttemptId))
            {
                _hasReassembleTrackAttempt = true;
                _reassembleTrackAttemptId = entry.AttemptId;
                _reassembleTrackCycle = frame.ExecutionWindow.GcdCycle;
                _reassembleTrackSettled = false;
            }
        }

        ObserveActionLock(frame, now);

        if (_hasReassembleTrackAttempt && !_reassembleTrackSettled
            && (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, MachinistJobFacts.Reassembled) > 0
                || (_reassembleTrackCycle > 0 && frame.ExecutionWindow.GcdCycle > 0
                    && frame.ExecutionWindow.GcdCycle != _reassembleTrackCycle)))
        {
            _reassembleTrackSettled = true;
        }

        if (overheated || now >= _wildfireUntilMs)
            _wildfirePairPending = false;

        // 切回原目标时，真实状态可能晚于预计到期。宽限只用于识别同一轮，不能延长野火或重开配对。
        if (frame.Player.IsDead != true
            && frame.CurrentTarget.ObjectId is { } currentTarget
            && TryGetActiveWildfireStatus(frame, currentTarget, out var wfStatus, out var wfRem))
        {
            if (_wildfireTarget == currentTarget && now < _wildfireUntilMs + WildfirePendingGraceMs)
            {
                _wildfireUntilMs = Math.Max(_wildfireUntilMs, now + wfRem);
            }
            else
            {
                _wildfireTarget = currentTarget;
                _wildfireUntilMs = now + wfRem;
                _wildfireConfirmed = true;
                _wildfirePairPending = !overheated
                    && (wfStatus.Stacks ?? 0) < MachinistJobFacts.OverheatStacks
                    && wfRem > Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0);
            }
        }

        if (frame.Encounter.InCombat == true)
        {
            var hasTarget = TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, MachinistJobFacts.WeaponRangeYalms);
            ulong? targetId = hasTarget ? attackTarget.ObjectId : frame.CurrentTarget.ObjectId;
            if (frame.Player.IsDead != true)
                _targetTrend.Observe(frame, in attackTarget);
            var wildfireActive = (targetId is { } wfTid && IsWildfireActiveOn(frame, wfTid))
                || (targetId is { } statusTid && FrameQuery.OwnedStatusRemaining(frame, statusTid, MachinistJobFacts.WildfireStatus) > 0);
            var barrelActive = MachinistPolicy.TryReadLevel(frame, out var level)
                && level >= MachinistJobFacts.BarrelStabilizerLevel
                && FrameQuery.RecentlyUsedAction(frame, MachinistActions.Barrel.Key, 25_000);
            _burstCadence.ObserveOwnBurst(frame, barrelActive || wildfireActive);
        }
        else
        {
            _targetTrend = default;
            _burstCadence.ObserveOwnBurst(frame, false);
        }

        return epochChanged;
    }

    /// <summary>判断仅剩 1 层过热时是否已有第 5 发烈焰弹/自动弩在途，防止过热结束前多排队一发。</summary>
    public bool IsLastOverheatStackSpent(ICombatFrame frame) =>
        StatusQuery.OwnedStacks(frame, frame.Player.ObjectId, MachinistJobFacts.OverheatedStatus) == 1
        && FrameQuery.TryFindLatestActiveAction(in frame, OverheatSpendKeys, OverheatSpendDebounceMs, out var latest)
        // 降到一层可能早于第四发的确认，同一次提交的确认序号虽更新，仍然只消耗一层。
        && latest.Sequence > _confirmedOverheatSequence && latest.AttemptId != _confirmedOverheatAttempt;

    /// <summary>记录倒计时归零首发后暂缓再次施放整备的截止时刻。</summary>
    public void BeginCountdownPull(ICombatFrame frame, long normalGcdMs) =>
        _countdownReassembleHoldUntilMs = frame.Header.SampledAtMs + 2 * normalGcdMs;

    /// <summary>判断当前帧是否允许在倒计时起手保护窗后使用整备。</summary>
    public bool IsReassembleAfterCountdownAllowed(long sampledAtMs) =>
        sampledAtMs >= _countdownReassembleHoldUntilMs;

    /// <summary>检查追踪窗口和目标实时状态，兼顾手动野火与尚未观测的预览帧。</summary>
    public bool IsWildfireActiveOn(ICombatFrame frame, ulong targetObjectId) =>
        (_wildfireTarget == targetObjectId && _wildfireUntilMs > frame.Header.SampledAtMs)
        || TryGetActiveWildfireStatus(frame, targetObjectId, out _, out _);

    /// <summary>爆发药需要避开自身在任意目标上的野火，包括切目标前手动施放但未追踪的野火。</summary>
    public bool HasAnyOwnedWildfire(ICombatFrame frame, long graceMs)
    {
        var now = frame.Header.SampledAtMs;
        if (_wildfireUntilMs > now || TryGetPendingWildfire(frame, graceMs, out _))
            return true;

        var playerId = frame.Player.ObjectId;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.StatusId == MachinistJobFacts.WildfireStatus && status.SourceObjectId == playerId
                && IsCurrentWildfireStatus(now, status.RemainingMs ?? 0))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>判断本轮野火是否仍持有一次优先配对超荷机会。</summary>
    public bool IsWildfirePairPendingOn(ulong targetObjectId, long sampledAtMs) =>
        _wildfirePairPending && _wildfireTarget == targetObjectId && _wildfireUntilMs > sampledAtMs;

    /// <summary>返回当前追踪的目标野火剩余毫秒数。</summary>
    public long WildfireRemainingOn(ulong targetObjectId, long sampledAtMs) =>
        _wildfireTarget == targetObjectId && _wildfireUntilMs > sampledAtMs
            ? (_wildfireConfirmed ? _wildfireUntilMs - sampledAtMs : MachinistJobFacts.WildfireDurationMs)
            : 0;

    /// <summary>判断目标上的野火是否已消费或结束本次优先配对机会。</summary>
    public bool HasSettledWildfireOn(ulong targetObjectId, long sampledAtMs) =>
        _wildfireTarget == targetObjectId && !_wildfirePairPending && _wildfireUntilMs > sampledAtMs;

    /// <summary>判断当前待生效的整备是否已实际落地、已跨过所属战技循环或发生于最近死亡前。</summary>
    public bool IsReassembleTransitionSettled(ICombatFrame frame, long graceMs)
    {
        if (!FrameQuery.TryFindLatestActiveAction(in frame, ReassembleKeys, graceMs, out var latest))
            return false;

        if (EffectiveTimeMs(in latest) <= _lastDeadAtMs)
            return true;

        return _hasReassembleTrackAttempt
            && _reassembleTrackSettled
            && latest.AttemptId == _reassembleTrackAttemptId;
    }

    /// <summary>判断帧历史中待确认的野火是否属于当前玩家与目标且晚于最近一次死亡，避免切目标或复活误触。</summary>
    public bool IsPendingWildfireAfterDeath(ICombatFrame frame, ulong targetObjectId, long graceMs) =>
        TryGetPendingWildfire(frame, graceMs, out var latest) && latest.TargetObjectId == targetObjectId;

    private bool TryGetPendingWildfire(ICombatFrame frame, long graceMs, out ExecutionHistoryEntry latest) =>
        FrameQuery.TryFindLatestActiveAction(in frame, WildfireKeys, graceMs, out latest)
        && latest.ActorObjectId == frame.Player.ObjectId
        && EffectiveTimeMs(in latest) > _lastDeadAtMs;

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

    private void ObserveCountdown(ICombatFrame frame)
    {
        var now = frame.Header.SampledAtMs;
        var remaining = frame.Encounter.CountdownRemainingMs;
        if (remaining is > 0)
        {
            _expectedPullAtMs = now + remaining.Value;
            _countdownCancelled = false;
            _countdownReassembleHoldUntilMs = 0;
            return;
        }

        if (_expectedPullAtMs is { } expected)
        {
            // 宿主可在倒计时消失时补开普通循环。按预计归零时刻区分手动取消与跳过零帧。
            const long pullToleranceMs = 250;
            _expectedPullAtMs = null;
            _countdownCancelled = remaining is null && expected - now > pullToleranceMs;
            if (!_countdownCancelled)
            {
                var normalGcdMs = Math.Max(MachinistJobFacts.BaseGcdMs, frame.ExecutionWindow.GcdDurationMs ?? 0);
                _countdownReassembleHoldUntilMs = now + 2 * normalGcdMs;
            }
        }

        // 取消只拦截脱战误开怪，玩家或当前目标进战后立即恢复。
        if (_countdownCancelled && (frame.Encounter.InCombat == true || FrameQuery.IsCurrentTargetInCombat(frame)))
            _countdownCancelled = false;
    }

    private static long EffectiveTimeMs(in ExecutionHistoryEntry entry) =>
        entry.EffectiveAtMs == ExecutionHistoryEntry.UnknownEffectiveAtMs ? entry.OccurredAtMs : entry.EffectiveAtMs;

    // 目标可能在玩家复活后仍残留死前野火。观测和只读查询均按剩余时长反推生效时间。
    private bool IsCurrentWildfireStatus(long sampledAtMs, long remainingMs) =>
        remainingMs > 0 && sampledAtMs + remainingMs - MachinistJobFacts.WildfireDurationMs > _lastDeadAtMs;

    private bool TryGetActiveWildfireStatus(ICombatFrame frame, ulong targetObjectId, out StatusSnapshot status, out long remainingMs)
    {
        var found = TryGetOwnedStatus(frame, targetObjectId, MachinistJobFacts.WildfireStatus, out status);
        remainingMs = status.RemainingMs ?? 0;
        return found && IsCurrentWildfireStatus(frame.Header.SampledAtMs, remainingMs);
    }

    private static bool TryGetOwnedStatus(ICombatFrame frame, ulong targetObjectId, uint statusId, out StatusSnapshot status)
    {
        var player = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;
                ref readonly var candidate = ref statuses[current];
                if (candidate.SourceObjectId == player)
                {
                    status = candidate;
                    return true;
                }
            }
            status = default;
            return false;
        }

        if (!frame.StatusIndex.IsEmpty)
        {
            status = default;
            return false;
        }

        foreach (ref readonly var candidate in statuses)
        {
            if (candidate.TargetObjectId == targetObjectId && candidate.StatusId == statusId && candidate.SourceObjectId == player)
            {
                status = candidate;
                return true;
            }
        }
        status = default;
        return false;
    }

    private void ObserveActionLock(ICombatFrame frame, long now)
    {
        var window = frame.ExecutionWindow;
        var animLockMs = window.AnimationLockRemainingMs ?? 0;
        var gcdCycle = window.GcdCycle;

        if (frame.Player.IsDead == true || frame.Player.IsCasting == true)
        {
            _trackingActionLock = false;
            _lastAnimLockMs = animLockMs;
            _lastGcdCycle = gcdCycle;
            return;
        }

        if (animLockMs > 0)
        {
            var newGcdCycle = gcdCycle > 0 && gcdCycle != _lastGcdCycle;
            if (_lastAnimLockMs <= 0 || newGcdCycle)
            {
                // 尾插微卡 GCD 导致两段动画锁无缝衔接（无 animLockMs <= 0 间隔帧）时，
                // 丢弃可能被拼接的上一段锁并按新 GCD 周期重新起算，防止临界合并值污染 4 样本窗口。
                if (newGcdCycle && _lastAnimLockMs > 0)
                    _trackingActionLock = false;

                if (_ignoreNextLock)
                {
                    _trackingActionLock = false;
                    _ignoreNextLock = false;
                }
                else
                {
                    long? startMs = null;
                    if (newGcdCycle
                        && window.GcdDurationMs is > 0 and var gcdDur
                        && window.GcdRemainingMs is >= 0 and var gcdRem
                        && gcdDur >= gcdRem)
                    {
                        startMs = now - (gcdDur - gcdRem);
                    }
                    else if (_lastAnimLockMs <= 0
                        && _recentOgcdSubmitMs != long.MinValue
                        && now - _recentOgcdSubmitMs is >= 0 and <= 250)
                    {
                        startMs = _recentOgcdSubmitMs;
                    }

                    if (startMs is { } observedStart)
                    {
                        _trackingActionLock = true;
                        _actionLockStartMs = observedStart;
                        _actionLockPeakEndMs = now + animLockMs;
                    }
                }
            }
            else if (_trackingActionLock)
            {
                var endMs = now + animLockMs;
                if (endMs > _actionLockPeakEndMs)
                    _actionLockPeakEndMs = endMs;
            }
        }
        else if (_trackingActionLock)
        {
            var measured = _actionLockPeakEndMs - _actionLockStartMs;
            if (measured is >= 400 and <= MachinistPolicy.MaxObservedWeaveLockMs)
                RecordLockSample(measured);
            _trackingActionLock = false;
        }

        _lastAnimLockMs = animLockMs;
        _lastGcdCycle = gcdCycle;
    }

    private void RecordLockSample(long lockMs)
    {
        switch (_lockSampleIndex)
        {
            case 0: _lockSample0 = lockMs; break;
            case 1: _lockSample1 = lockMs; break;
            case 2: _lockSample2 = lockMs; break;
            default: _lockSample3 = lockMs; break;
        }
        _lockSampleIndex = (_lockSampleIndex + 1) & 3;
        if (_lockSampleCount < 4)
            _lockSampleCount++;
    }

    private void ResetExecutionMemory()
    {
        _previousSampleMs = null;
        _sampleGapMs = 0;
        _lastDeadAtMs = long.MinValue;
        _combatStartSampledAtMs = long.MinValue;
        _lastOverheatStacks = 0;
        _confirmedOverheatSequence = 0;
        _confirmedOverheatAttempt = null;
        _lastNormalGcdMs = null;
        _lastGcdCycle = 0;
        _lastAnimLockMs = 0;
        _lockSample0 = 0;
        _lockSample1 = 0;
        _lockSample2 = 0;
        _lockSample3 = 0;
        _lockSampleCount = 0;
        _lockSampleIndex = 0;
        _burstCadence.Reset();
        ClearVolatileCombatMemory();
    }

    private void ClearVolatileCombatMemory()
    {
        _targetTrend = default;
        _wildfireTarget = null;
        _wildfireSequence = 0;
        _wildfireUntilMs = 0;
        _wildfireConfirmed = false;
        _wildfirePairPending = false;
        _hasLastWildfireAttemptId = false;
        _lastWildfireAttemptId = default;
        _expectedPullAtMs = null;
        _countdownCancelled = false;
        _countdownReassembleHoldUntilMs = 0;
        _trackingActionLock = false;
        _ignoreNextLock = false;
        _recentOgcdSubmitMs = long.MinValue;
        _actionLockStartMs = 0;
        _actionLockPeakEndMs = 0;
        _hasReassembleTrackAttempt = false;
        _reassembleTrackAttemptId = default;
        _reassembleTrackCycle = 0;
        _reassembleTrackSettled = false;
    }
}
