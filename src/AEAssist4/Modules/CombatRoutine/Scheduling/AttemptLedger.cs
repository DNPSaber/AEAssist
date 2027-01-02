using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using IActionEffectTargetSource = AEAssist4.Framework.MemApi.IActionEffectTargetSource;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine;

// attempt 状态变化回调：ledger 更新完 attempt 状态后调用（index 指向刚更新的 attempt）。
// 宿主编排层在此挂优先级请求绑定结算、警告日志、执行历史与事件投递。
internal delegate void AttemptTransitioned(int index, ActionAttemptState state, ContractErrorCode evidence);

// attempt 各事件源序号的提交水位边界（避免 SourceOrdinal=1 的大序号遮蔽 SourceOrdinal=2 的小序号）。
internal readonly record struct AttemptSequenceBoundaries(
    bool HasPerOrdinal,
    ulong Ordinal0,
    ulong Ordinal1,
    ulong Ordinal2,
    ulong Ordinal3,
    ulong OtherOrdinalMax,
    ulong FallbackBoundary)
{
    internal bool IsHostileTarget { get; init; }
    internal bool IsResolverAttempt { get; init; }

    public static AttemptSequenceBoundaries FromFallback(long boundary)
        => new(false, 0, 0, 0, 0, 0, boundary > 0 ? (ulong)boundary : 0UL);

    public ulong For(ushort sourceOrdinal)
    {
        if (!HasPerOrdinal)
            return FallbackBoundary;

        return sourceOrdinal switch
        {
            0 => Ordinal0,
            1 => Ordinal1,
            2 => Ordinal2,
            3 => Ordinal3,
            _ => OtherOrdinalMax
        };
    }
}

// attempt ledger：进行中/已结束 attempt 的有界列表、事件关联（确定性 FIFO 匹配 + 批内去重）、超时结算与执行历史。
// 只做记账；状态变化的副作用（请求历史/投递/警告）由 onTransitioned 回调的编排层负责。
internal sealed class AttemptLedger
{
    private readonly List<ActionAttempt> _attempts;
    private readonly List<AttemptSequenceBoundaries> _boundaries;
    // 按 SourceOrdinal 维护高水位 + 64 位滑窗位图，有界 O(1) 去重（兼容批内小幅乱序与重复回放，避免整场无界增长）。
    private readonly Dictionary<ushort, SourceSequenceWindow> _consumedEvents = [];
    private readonly BoundedHistory<ExecutionHistoryEntry> _history;
    private readonly Action<string>? _log;
    private readonly Action<uint>? _externalLog;
    private readonly int _historyCapacity;
    private long _attemptSequence;
    private long _submitted;
    private long _historySequence;
    // 截断窗口（ExecutionHistory.CutoffMs）：被挤出容量的最旧记录时刻；0 表示还没有裁剪过。
    // 只在 `Record` 且容量已满时推进。
    private long _historyCutoffMs;

    public AttemptLedger(int attemptCapacity, int historyCapacity, Action<string>? log = null)
    {
        Capacity = attemptCapacity;
        _attempts = new(attemptCapacity);
        _boundaries = new(attemptCapacity);
        _historyCapacity = historyCapacity;
        _history = new(historyCapacity);
        _log = log;
    }

    internal AttemptLedger(int attemptCapacity, int historyCapacity, Action<uint>? externalLog)
    {
        Capacity = attemptCapacity;
        _attempts = new(attemptCapacity);
        _boundaries = new(attemptCapacity);
        _historyCapacity = historyCapacity;
        _history = new(historyCapacity);
        _externalLog = externalLog;
    }

    public int Capacity { get; }
    public IReadOnlyList<ActionAttempt> Attempts => _attempts;
    internal bool IsResolverAttempt(int index) => _boundaries[index].IsResolverAttempt;

    internal (AttemptId Id, bool IsHostileTarget)? FindSubmittedCast(long epoch, uint actionId, ulong targetId)
    {
        for (var i = _attempts.Count - 1; i >= 0; i--)
        {
            var attempt = _attempts[i];
            if (attempt.State == ActionAttemptState.Submitted && attempt.Id.Epoch == epoch
                && attempt.ActualId == actionId && attempt.TargetObjectId == targetId)
                return (attempt.Id, _boundaries[i].IsHostileTarget);
        }
        return null;
    }

    internal ulong FindSubmittedCastTarget(long epoch, uint actionId)
    {
        for (var i = _attempts.Count - 1; i >= 0; i--)
        {
            var attempt = _attempts[i];
            if (attempt.State == ActionAttemptState.Submitted && attempt.Id.Epoch == epoch
                && attempt.ActualId == actionId && attempt.TargetObjectId is > 0 and var targetId)
                return targetId;
        }
        return 0UL;
    }

    internal bool HasSubmittedHostRaiseCast(long epoch, uint actionId, ulong targetId)
    {
        for (var i = _attempts.Count - 1; i >= 0; i--)
        {
            var attempt = _attempts[i];
            if (attempt.State == ActionAttemptState.Submitted && attempt.Id.Epoch == epoch
                && attempt.ActualId == actionId
                && AEAssist4.Actions.FrameworkActionDecision.IsRaise(attempt.ActionKey)
                && (targetId == 0 || attempt.TargetObjectId == targetId))
                return true;
        }
        return false;
    }

    public bool HasSubmittedAction(uint actualId)
    {
        foreach (var attempt in _attempts)
            if (attempt.ActualId == actualId && attempt.State == ActionAttemptState.Submitted)
                return true;
        return false;
    }

    /// <summary>
    /// 判断本 GCD 周期内是否存在尚未真正分发、且来自非手动热栏的已提交 GCD（例如 ACR 在 500ms 队列窗抢先预排的填充技能），
    /// 供手动 GCD 在同一排队窗内直接顶替覆盖。
    /// </summary>
    internal bool HasSupersedeableQueuedGcd(long epoch, long gcdCycle)
    {
        var foundAutoQueuedGcd = false;
        for (var index = 0; index < _attempts.Count; index++)
        {
            var attempt = _attempts[index];
            if (attempt.Id.Epoch != epoch
                || attempt.State != ActionAttemptState.Submitted
                || attempt.GcdCycle != gcdCycle
                || attempt.Lane != ActionLane.Gcd)
            {
                continue;
            }

            if (attempt.IsLocallyDispatched || string.Equals(attempt.Source, ManualActionQueue.Source, StringComparison.Ordinal))
                return false;

            foundAutoQueuedGcd = true;
        }

        return foundAutoQueuedGcd;
    }

    // 累计提交数（单调递增，不随容量淘汰回退）。`Attempts` 是容量 64 的滚动列表，满了就丢最旧，
    // 不能拿它当累计数：一场打够 64 个动作的仗之后它恒为 64。
    public long SubmittedCount => _submitted;

    // 尝试序号（epoch 内单调递增，与 AttemptId.Sequence 配套）。
    public long NextSequence() => ++_attemptSequence;

    // 执行历史快照（有界 + 截断时刻；截断表达"查不到 ≠ 没发生"）。
    public ExecutionHistory Snapshot() => new(_history.Snapshot(), _historyCutoffMs);

    public void Add(ActionAttempt attempt) => Add(attempt, AttemptSequenceBoundaries.FromFallback(attempt.SubmittedAfterEventSequence));

    public void Add(ActionAttempt attempt, AttemptSequenceBoundaries boundaries)
    {
        _submitted++;
        if (_attempts.Count == Capacity)
        {
            _attempts.RemoveAt(0);
            _boundaries.RemoveAt(0);
        }
        _attempts.Add(attempt);
        _boundaries.Add(boundaries);
    }

    // 存在等待服务器 ActionEffect 的在途动作（oGCD 自提交起，GCD 自客户端分发确认起，最多阻塞 maxBarrierMs）。
    public bool HasPendingServerAck(long epoch, long nowMs, long maxBarrierMs)
    {
        for (var index = 0; index < _attempts.Count; index++)
        {
            var attempt = _attempts[index];
            if (attempt.State != ActionAttemptState.Submitted
                || attempt.Id.Epoch != epoch
                || attempt.ConfirmPolicy != ConfirmPolicy.AwaitServer
                || attempt.ExpectedCastTimeMs > 0
                || attempt.ActionKind is not (ActionKind.Gcd or ActionKind.Ogcd))
                continue;

            if (attempt.Lane == ActionLane.Gcd && !attempt.IsLocallyDispatched)
                continue;

            var anchorMs = attempt.IsLocallyDispatched ? attempt.LocallyDispatchedAtMs : attempt.SubmittedAtMs;
            if (nowMs - anchorMs < maxBarrierMs)
                return true;
        }
        return false;
    }

    // 消费事件批：先校验 epoch、分来源提交边界、actor 与动作身份，再按目标证据推进 Submitted attempt；
    // 一个事件最多完成一个 attempt，重复 batch event 不产生第二次状态变化；未匹配事件记录 External。
    public void Correlate(
        CombatEventBatch batch,
        long epoch,
        AttemptTransitioned onTransitioned,
        bool serverActionEffectAvailable = true,
        Action<ActionAttempt, long>? onLocallyDispatched = null,
        IActionEffectTargetSource? actionEffectTargetSource = null)
    {
        foreach (var item in batch.Events.Span)
        {
            if (item.Kind is not (CombatEventKind.RequestAccepted or CombatEventKind.ActionEffect or CombatEventKind.ActionRejected or CombatEventKind.CastCancelled))
                continue;

            if (!TryConsumeEvent(item.SourceOrdinal, item.SourceSequence))
                continue;

            scoped ReadOnlySpan<ulong> hitTargets = default;
            ulong animationTargetId = 0;
            if (item.Kind == CombatEventKind.ActionEffect && item.ErrorCode == ContractErrorCode.None && actionEffectTargetSource is not null)
                hitTargets = actionEffectTargetSource.GetActionEffectTargets(in item, out animationTargetId);
            if (hitTargets.Length < 2 || hitTargets[0] != item.TargetObjectId)
                hitTargets = default;
            if (animationTargetId != 0 && !hitTargets.Contains(animationTargetId))
                animationTargetId = 0;

            var index = FindMatchingAttempt(item, batch.Events.Span, epoch, hitTargets, animationTargetId);
            if (index < 0)
            {
#if DEBUG
                if (item.Kind == CombatEventKind.ActionEffect && CombatLog.IsActive && CoreLogger.IsDebugEnabled
                    && (!hitTargets.IsEmpty || item.ActionId is 24397 or 24392 or 24384 or 36972 or 24395 or 24396 or 24399 or 24400 or 36969))
                {
                    CoreLogger.Debug($"AOEPROBE unmatched action={item.ActionId} actor={item.ActorObjectId} seq={item.SourceSequence} at={item.ObservedAtMs} first={item.TargetObjectId} animationTargetId={animationTargetId}");
                }
#endif
                // 自动攻击（7/8）由游戏原生周期触发，不记为未关联外部动作噪声。
                if (item.Kind == CombatEventKind.ActionEffect && item.ActionId is 7 or 8)
                    continue;
                if (_externalLog is not null)
                    _externalLog(item.ActionId);
                else if (_log is not null)
                    _log($"External:{item.ActionId}");
                continue;
            }

            if (item.Kind == CombatEventKind.CastCancelled)
            {
                Transition(
                    index,
                    ActionAttemptState.Cancelled,
                    ContractErrorCode.None,
                    batch.WindowEndMs,
                    ExecutionHistoryEntry.UnknownEffectiveAtMs,
                    onTransitioned);
                continue;
            }

            // 带错误码或 ActionRejected 是拒绝证据；RequestAccepted 按策略直认或推进到已分发；ActionEffect 确认完成。
            if (ActionConfirmationRules.IsRejection(in item))
            {
                var rejectionCode = item.ErrorCode != ContractErrorCode.None ? item.ErrorCode : ContractErrorCode.RequestNotAccepted;
                Transition(
                    index,
                    ActionAttemptState.Rejected,
                    rejectionCode,
                    batch.WindowEndMs,
                    ExecutionHistoryEntry.UnknownEffectiveAtMs,
                    onTransitioned);
                continue;
            }

            if (item.Kind == CombatEventKind.RequestAccepted)
            {
                var attempt = _attempts[index];
                if (attempt.ConfirmPolicy is ConfirmPolicy.LocalDispatch or ConfirmPolicy.FireAndForget || !serverActionEffectAvailable)
                {
                    Transition(
                        index,
                        ActionAttemptState.Confirmed,
                        ContractErrorCode.None,
                        batch.WindowEndMs,
                        batch.WindowEndMs,
                        onTransitioned,
                        ExecutionEvidenceKind.RequestAccepted);
                }
                else
                {
                    var dispatched = attempt with
                    {
                        IsLocallyDispatched = true,
                        LocallyDispatchedAtMs = batch.WindowEndMs
                    };
                    _attempts[index] = dispatched;
                    onLocallyDispatched?.Invoke(dispatched, batch.WindowEndMs);
                }
                continue;
            }

            Transition(
                index,
                ActionAttemptState.Confirmed,
                ContractErrorCode.None,
                batch.WindowEndMs,
                batch.WindowEndMs,
                onTransitioned,
                ExecutionEvidenceKind.ActionEffect);
        }
    }

    // 道具/药水的确认通道：物品不进动作事件批，"喝下去了"的唯一证据是道具自己的复唱起转。
    // 提交前刚确认过它不在复唱，所以看到复唱在转就是这一口的确认，不必等服务器。
    public void ConfirmItems(CombatFrame frame, AttemptTransitioned onTransitioned)
    {
        for (var index = 0; index < _attempts.Count; index++)
        {
            var attempt = _attempts[index];
            if (attempt.State != ActionAttemptState.Submitted || attempt.ActionKind is not (ActionKind.Item or ActionKind.Potion))
                continue;
            if (FrameQuery.Action(frame, attempt.ActionKey) is { CooldownRemainingMs: > 0 })
                Transition(index, ActionAttemptState.Confirmed, ContractErrorCode.None, frame.Header.SampledAtMs, ExecutionHistoryEntry.UnknownEffectiveAtMs, onTransitioned);
        }
    }

    // 超时结算：deadline 已过仍 Submitted 的 attempt 恰好一次进入 TimedOut。
    public void Expire(long nowMs, AttemptTransitioned onTransitioned)
    {
        for (var index = 0; index < _attempts.Count; index++)
            if (_attempts[index].State == ActionAttemptState.Submitted && _attempts[index].DeadlineMs <= nowMs)
                Transition(index, ActionAttemptState.TimedOut, ContractErrorCode.None, nowMs, ExecutionHistoryEntry.UnknownEffectiveAtMs, onTransitioned);
    }

    // Combat exit may spare a single cast awaiting its effect.
    public void CancelSubmitted(AttemptTransitioned onTransitioned, long? occurredAtMs = null, AttemptId? except = null)
    {
        for (var index = 0; index < _attempts.Count; index++)
            if (_attempts[index].State == ActionAttemptState.Submitted && _attempts[index].Id != except)
                Transition(index, ActionAttemptState.Cancelled, ContractErrorCode.None, occurredAtMs ?? _attempts[index].SubmittedAtMs, ExecutionHistoryEntry.UnknownEffectiveAtMs, onTransitioned);
    }

    // 取消指定进行中的 attempt（例如本地预排队在放出前因超距或行动封锁被客户端丢弃）。
    public bool CancelAttempt(AttemptId id, long occurredAtMs, AttemptTransitioned onTransitioned)
    {
        for (var index = 0; index < _attempts.Count; index++)
        {
            if (_attempts[index].Id != id || _attempts[index].State != ActionAttemptState.Submitted)
                continue;
            Transition(index, ActionAttemptState.Cancelled, ContractErrorCode.None, occurredAtMs, ExecutionHistoryEntry.UnknownEffectiveAtMs, onTransitioned);
            return true;
        }
        return false;
    }

    // 新的 GCD 成功提交接管时，提前将之前仍处于 Submitted 的在途 GCD attempt 静默结算为 Cancelled。
    public void CancelSubmittedGcds(AttemptTransitioned onTransitioned, long? occurredAtMs = null)
    {
        for (var index = 0; index < _attempts.Count; index++)
            if (_attempts[index].State == ActionAttemptState.Submitted && _attempts[index].Lane == ActionLane.Gcd)
                Transition(index, ActionAttemptState.Cancelled, ContractErrorCode.None, occurredAtMs ?? _attempts[index].SubmittedAtMs, ExecutionHistoryEntry.UnknownEffectiveAtMs, onTransitioned);
    }

    // 宿主主动断条或检测到移动断条时，将对应的在途读条 attempt 提前静默结算为 Cancelled。
    public void CancelSubmittedForCast(uint actionId, ulong targetObjectId, AttemptTransitioned onTransitioned, long? occurredAtMs = null)
    {
        if (actionId == 0)
            return;
        for (var index = 0; index < _attempts.Count; index++)
        {
            var attempt = _attempts[index];
            if (attempt.State != ActionAttemptState.Submitted || attempt.ActualId != actionId)
                continue;
            if (targetObjectId != 0 && attempt.TargetObjectId is { } attemptTarget && attemptTarget != targetObjectId)
                continue;
            Transition(index, ActionAttemptState.Cancelled, ContractErrorCode.None, occurredAtMs ?? attempt.SubmittedAtMs, ExecutionHistoryEntry.UnknownEffectiveAtMs, onTransitioned);
        }
    }

    // fire-and-forget：提交成功当帧直接确认（不等待服务器回包；作者显式声明确认策略）。
    public void ConfirmNow(AttemptId id, AttemptTransitioned onTransitioned, long? occurredAtMs = null)
    {
        for (var index = 0; index < _attempts.Count; index++)
            if (_attempts[index].Id == id && _attempts[index].State == ActionAttemptState.Submitted)
            {
                Transition(index, ActionAttemptState.Confirmed, ContractErrorCode.None, occurredAtMs ?? _attempts[index].SubmittedAtMs, ExecutionHistoryEntry.UnknownEffectiveAtMs, onTransitioned);
                return;
            }
    }

    // 按 epoch + GCD 周期统计已确认 weave 与预留槽位；GCD 预留同时支持超时与排队窗口错过（200ms 宽限）释放。
    public (int ConfirmedWeaves, bool GcdReserved, int OgcdReserved) Summarize(long epoch, long gcdCycle, long nowMs, bool gcdReady)
    {
        ObserveGcdReady(nowMs, gcdReady);
        var confirmedWeaves = 0;
        var gcdReserved = false;
        var ogcdReserved = 0;
        for (var index = 0; index < _attempts.Count; index++)
        {
            var attempt = _attempts[index];
            if (attempt.Id.Epoch == epoch && attempt.Lane != ActionLane.Gcd && attempt.State == ActionAttemptState.Confirmed && attempt.GcdCycle == gcdCycle)
                confirmedWeaves++;
            if (attempt.Id.Epoch != epoch || attempt.State != ActionAttemptState.Submitted)
                continue;
            if (attempt.GcdCycle != gcdCycle)
                continue;
            if (attempt.ActualId != 0 && attempt.Lane == ActionLane.Gcd)
                gcdReserved |= !GcdQueueProvablyMissed(attempt, nowMs);
            else if (attempt.Lane != ActionLane.Gcd)
                ogcdReserved++;
        }
        return (confirmedWeaves, gcdReserved, ogcdReserved);
    }

    // GCD 预留的第二个释放判据的宽限（复唱归零之后的余量）。
    // 200ms 是"执行会让复唱立刻重新起转"那个观测间隔的十几倍，同时远小于 `ActionAttemptWindowMs`，
    // 所以它把三秒空洞压掉，又不会在真正执行的那一帧提前放手。
    private const long GcdQueueMissGraceMs = 200;

    // 复唱"转好"这一段的起点（帧时间轴毫秒）；不在转好段里时为 null。
    private long? _gcdReadySinceMs;

    // 初值用 long.MinValue 区分"未观测"与第 0ms 帧。
    private long _gcdReadyObservedAtMs = long.MinValue;

    // 复唱转好区间的起点随观测推进；不转好时清空，好让下一次转好重新起算。
    private void ObserveGcdReady(long nowMs, bool gcdReady)
    {
        if (_gcdReadyObservedAtMs == nowMs)
            return;

        _gcdReadyObservedAtMs = nowMs;
        if (!gcdReady)
        {
            _gcdReadySinceMs = null;
            return;
        }

        _gcdReadySinceMs ??= nowMs;
    }

    // 取转好起点与提交时刻中较晚者计算宽限，避免提交时已转好导致下一帧误释放；已被客户端接收分发的 GCD 不再误释放。
    private bool GcdQueueProvablyMissed(in ActionAttempt attempt, long nowMs)
        => !attempt.IsLocallyDispatched
            && _gcdReadySinceMs is { } readySince
            && nowMs - Math.Max(readySince, attempt.SubmittedAtMs) >= GcdQueueMissGraceMs;

    // publication 换 generation：只清事件消费集（执行历史与已结束的 attempt 保留，供跨 publication 诊断）。
    public void Reset() => _consumedEvents.Clear();

    private bool TryConsumeEvent(ushort sourceOrdinal, ulong sequence)
    {
        _consumedEvents.TryGetValue(sourceOrdinal, out var window);
        if (!window.TryMark(sequence))
            return false;
        _consumedEvents[sourceOrdinal] = window;
        return true;
    }

    // 单个事件来源的有界序号去重窗口：记录最高序号 Max 与最近 64 个序号的位图（bit 0 = Max，Mask == 0 表示尚未初始化）。
    private struct SourceSequenceWindow
    {
        private ulong _max;
        private ulong _mask;

        public bool TryMark(ulong sequence)
        {
            if (_mask == 0)
            {
                _max = sequence;
                _mask = 1UL;
                return true;
            }

            if (sequence > _max)
            {
                var shift = sequence - _max;
                _mask = shift >= 64 ? 1UL : (_mask << (int)shift) | 1UL;
                _max = sequence;
                return true;
            }

            var delta = _max - sequence;
            if (delta >= 64)
                return false;

            var bit = 1UL << (int)delta;
            if ((_mask & bit) != 0)
                return false;

            _mask |= bit;
            return true;
        }
    }

    // 提交起点入执行历史（Submitted；优先级请求路径上此时尚无绑定记录）。
    public void RecordSubmitted(ActionAttempt attempt, long occurredAtMs) =>
        Record(new(++_historySequence, attempt.Id, null, attempt.ActionKey, attempt.ActualId, attempt.ActorId, attempt.TargetObjectId, attempt.TargetLocationYalms, occurredAtMs, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
        {
            Origin = attempt.Origin
        });

    // 补充记录绑定请求 ID 的终态历史，并沿用既有终态记录的 EffectiveAtMs；无请求绑定且已有同态终态记录时不重复写入。
    public void RecordTerminal(ActionAttempt attempt, RequestId? requestId, long occurredAtMs, ActionAttemptState state)
    {
        var historyState = HistoryStateOf(state);
        if (requestId is null && HasTerminalEntry(attempt.Id, historyState))
            return;
        var effectiveAtMs = EffectiveAtMsOf(attempt.Id, historyState);
        Record(new(
            ++_historySequence,
            attempt.Id,
            requestId,
            attempt.ActionKey,
            attempt.ActualId,
            attempt.ActorId,
            attempt.TargetObjectId,
            attempt.TargetLocationYalms,
            occurredAtMs,
            historyState,
            EvidenceOf(state))
        {
            EffectiveAtMs = effectiveAtMs,
            Origin = attempt.Origin
        });
    }

    // 在单条终态历史记录上原地补齐优先级请求 ID 与结算时刻，保持一次转移只产生一条终态记录。
    public void BindTerminalRequest(AttemptId attemptId, ActionAttemptState state, RequestId requestId, long occurredAtMs)
    {
        var historyState = HistoryStateOf(state);
        var items = _history.Items;
        for (var index = items.Count - 1; index >= 0; index--)
        {
            var entry = items[index];
            if (entry.AttemptId != attemptId || entry.State != historyState || entry.RequestId is not null)
                continue;
            _history.ReplaceAt(index, entry with { RequestId = requestId, OccurredAtMs = occurredAtMs });
            return;
        }
    }

    private bool HasTerminalEntry(AttemptId id, ExecutionHistoryState state)
    {
        var items = _history.Items;
        for (var index = items.Count - 1; index >= 0; index--)
            if (items[index].AttemptId == id && items[index].State == state)
                return true;
        return false;
    }

    // 同一 attempt 已有终态记录里记下的生效时刻；没有可继承的（或它本来就是未知）时返回未知哨兵。
    internal bool TryGetConfirmedEffectiveAtMs(AttemptId id, out long effectiveAtMs)
    {
        var items = _history.Items;
        for (var index = items.Count - 1; index >= 0; index--)
        {
            var entry = items[index];
            if (entry.AttemptId != id || entry.State != ExecutionHistoryState.Confirmed)
                continue;
            effectiveAtMs = entry.EffectiveAtMs != ExecutionHistoryEntry.UnknownEffectiveAtMs
                ? entry.EffectiveAtMs
                : entry.OccurredAtMs;
            return true;
        }
        effectiveAtMs = ExecutionHistoryEntry.UnknownEffectiveAtMs;
        return false;
    }

    private long EffectiveAtMsOf(AttemptId id, ExecutionHistoryState state)
    {
        var items = _history.Items;
        for (var index = items.Count - 1; index >= 0; index--)
        {
            var entry = items[index];
            if (entry.AttemptId != id || entry.State != state)
                continue;
            return entry.EffectiveAtMs;
        }
        return ExecutionHistoryEntry.UnknownEffectiveAtMs;
    }

    /// <summary>写入状态转移历史记录，并携带生效时刻 EffectiveAtMs 与确认证据。</summary>
    private void RecordTransition(in ActionAttempt attempt, ActionAttemptState state, long occurredAtMs, long effectiveAtMs, ExecutionEvidenceKind evidenceKind)
    {
        Record(new(
            ++_historySequence,
            attempt.Id,
            null,
            attempt.ActionKey,
            attempt.ActualId,
            attempt.ActorId,
            attempt.TargetObjectId,
            attempt.TargetLocationYalms,
            occurredAtMs,
            HistoryStateOf(state),
            evidenceKind)
        {
            EffectiveAtMs = effectiveAtMs,
            Origin = attempt.Origin
        });
    }
    private void Record(ExecutionHistoryEntry entry)
    {
        // 容量满丢最旧并推进截断窗口（供作者判断"查不到 ≠ 没发生"）。
        // `CutoffMs` 取 Math.Max：它是水位，不是当前队头；0 只表示还没裁剪过。
        // 时间戳合法域内没有"缺失"：整条链的时刻来自单调非负的 `frame.Header.SampledAtMs`。
        if (_history.Count == _historyCapacity)
            _historyCutoffMs = Math.Max(_historyCutoffMs, _history.Oldest.OccurredAtMs);
        _history.Add(entry);
    }

    // attempt 只从 Submitted 转换一次，已结束的不会重复结算。
    private void Transition(
        int index,
        ActionAttemptState state,
        ContractErrorCode evidence,
        long occurredAtMs,
        long effectiveAtMs,
        AttemptTransitioned onTransitioned,
        ExecutionEvidenceKind? evidenceKind = null)
    {
        var attempt = _attempts[index];
        if (attempt.State != ActionAttemptState.Submitted)
            return;
        _attempts[index] = attempt with { State = state };
        // 生效时刻随这条状态转移记录一起进历史，否则规划侧只能猜。
        RecordTransition(attempt, state, occurredAtMs, effectiveAtMs, evidenceKind ?? EvidenceOf(state));
        onTransitioned(index, state, evidence);
    }

    // 动画目标凭证优先；没有动画目标凭证时精确目标优先（均为 FIFO），再退到命中列表候选。
    // 动画目标与精确目标/缺目标通配并存、不同目标的命中列表候选并存时按歧义放弃。
    private int FindMatchingAttempt(CombatEvent item, ReadOnlySpan<CombatEvent> batch, long epoch, ReadOnlySpan<ulong> hitTargets, ulong animationTargetId)
    {
        var exact = -1;
        var animationMatch = -1;
        var areaMatch = -1;
        var areaMatchDifferingTarget = false;
        var wildcard = -1;
        var wildcardCount = 0;
        var isDispatchEvent = item.Kind == CombatEventKind.RequestAccepted && item.ErrorCode == ContractErrorCode.None;
        var isActionEffect = item.Kind == CombatEventKind.ActionEffect;
        for (var index = 0; index < _attempts.Count; index++)
        {
            var attempt = _attempts[index];
            if (attempt.State != ActionAttemptState.Submitted
                || attempt.Id.Epoch != epoch
                || item.SourceSequence <= _boundaries[index].For(item.SourceOrdinal)
                || attempt.ActorId != item.ActorObjectId)
                continue;
            if (isDispatchEvent && attempt.IsLocallyDispatched)
                continue;
            var actionMatches = isActionEffect
                ? ActionConfirmationRules.MatchesActionEffectId(attempt.ActualId, item.ActionId)
                : attempt.ActualId == item.ActionId;
            if (!actionMatches)
                continue;
            if (attempt.TargetObjectId is { } attemptTarget && item.TargetObjectId is { } eventTarget)
            {
                var boundaries = _boundaries[index];
                var isHostileTarget = attemptTarget != attempt.ActorId && boundaries.IsHostileTarget;
                // 有效动画目标约束敌方提交，首位与后续波及目标均不可代认。
                if (animationTargetId != 0 && isHostileTarget)
                {
                    if (attemptTarget == animationTargetId)
                    {
                        if (animationMatch < 0)
                            animationMatch = index;
                    }
#if DEBUG
                    else if (CombatLog.IsActive && CoreLogger.IsDebugEnabled)
                    {
                        CoreLogger.Debug($"AOEPROBE reject reason=animation_target_mismatch action={item.ActionId} actor={item.ActorObjectId} seq={item.SourceSequence} at={item.ObservedAtMs} attempt={attempt.Id.Sequence} submitted={attemptTarget} first={eventTarget} animationTargetId={animationTargetId} dispatched={attempt.IsLocallyDispatched}");
                    }
#endif
                    continue;
                }

                if (attemptTarget != eventTarget)
                {
                    // 自身为圆心的范围技能（attempt.TargetObjectId == ActorId）在服务器回包时可能以首个命中敌对目标为 TargetObjectId。
                    if (isActionEffect && attemptTarget == attempt.ActorId)
                    {
                        wildcardCount++;
                        if (wildcard < 0)
                            wildcard = index;
                    }
                    else if (hitTargets.Contains(attemptTarget))
                    {
                        // 本地玩家的多目标回包确实包含提交目标：同目标的等价提交按 FIFO，不同目标并存按歧义放弃。
                        if (areaMatch < 0)
                            areaMatch = index;
                        else if (_attempts[areaMatch].TargetObjectId != attempt.TargetObjectId)
                            areaMatchDifferingTarget = true;
                    }
#if DEBUG
                    else if (isActionEffect && CombatLog.IsActive && CoreLogger.IsDebugEnabled
                        && (!hitTargets.IsEmpty || item.ActionId is 24397 or 24392 or 24384 or 36972 or 24395 or 24396 or 24399 or 24400 or 36969))
                    {
                        CoreLogger.Debug($"AOEPROBE reject reason=target_mismatch action={item.ActionId} actor={item.ActorObjectId} seq={item.SourceSequence} at={item.ObservedAtMs} attempt={attempt.Id.Sequence} submitted={attemptTarget} first={eventTarget} animationTargetId={animationTargetId} dispatched={attempt.IsLocallyDispatched}");
                    }
#endif
                    continue;
                }
                if (exact < 0)
                    exact = index;
                continue;
            }
            wildcardCount++;
            if (wildcard < 0)
                wildcard = index;
        }

        // 精确目标与动画目标同时命中不同提交、或缺目标通配与这两类候选并存时按歧义放弃；
        // 没有动画目标凭证时精确目标优先于命中列表候选（多个同目标精确按 FIFO）。
        int candidate;
        if (animationMatch >= 0 && (exact >= 0 || wildcardCount > 0))
            candidate = -1;
        else if (exact >= 0)
            candidate = exact;
        else if (animationMatch >= 0)
            candidate = animationMatch;
        else if (areaMatch >= 0)
            candidate = wildcardCount == 0 && !areaMatchDifferingTarget ? areaMatch : -1;
        else
            candidate = wildcardCount == 1 ? wildcard : -1;
        if (candidate < 0 || !IsUnambiguous(_attempts[candidate], _boundaries[candidate], item, batch))
            return -1;
#if DEBUG
        if ((candidate == animationMatch || candidate == areaMatch) && CombatLog.IsActive && CoreLogger.IsDebugEnabled)
        {
            var attempt = _attempts[candidate];
            CoreLogger.Debug($"AOEPROBE matched action={item.ActionId} actor={item.ActorObjectId} seq={item.SourceSequence} at={item.ObservedAtMs} attempt={attempt.Id.Sequence} submitted={attempt.TargetObjectId} first={item.TargetObjectId} animationTargetId={animationTargetId}");
        }
#endif
        return candidate;
    }

    // 同一 batch 对同一 attempt 同时给出成功和失败/断条证据时，不猜它到底成没成。
    private static bool IsUnambiguous(in ActionAttempt attempt, in AttemptSequenceBoundaries boundaries, CombatEvent item, ReadOnlySpan<CombatEvent> batch)
    {
        var itemIsCancel = item.Kind == CombatEventKind.CastCancelled;
        var itemIsRejected = item.Kind == CombatEventKind.ActionRejected || item.ErrorCode != ContractErrorCode.None;
        for (var eventIndex = 0; eventIndex < batch.Length; eventIndex++)
        {
            var other = batch[eventIndex];
            if (other.Kind is not (CombatEventKind.RequestAccepted or CombatEventKind.ActionEffect or CombatEventKind.ActionRejected or CombatEventKind.CastCancelled))
                continue;
            if (other.SourceSequence <= boundaries.For(other.SourceOrdinal) || other.ActorObjectId != attempt.ActorId)
                continue;
            var otherMatches = other.Kind == CombatEventKind.ActionEffect
                ? ActionConfirmationRules.MatchesActionEffectId(attempt.ActualId, other.ActionId)
                : other.ActionId == attempt.ActualId;
            if (!otherMatches)
                continue;
            var otherIsRejected = other.Kind == CombatEventKind.ActionRejected || other.ErrorCode != ContractErrorCode.None;
            if (otherIsRejected != itemIsRejected
                || (other.Kind == CombatEventKind.CastCancelled) != itemIsCancel)
                return false;
        }
        return true;
    }

    private static ExecutionHistoryState HistoryStateOf(ActionAttemptState state) => state switch
    {
        ActionAttemptState.Confirmed => ExecutionHistoryState.Confirmed,
        ActionAttemptState.Rejected => ExecutionHistoryState.Rejected,
        ActionAttemptState.TimedOut => ExecutionHistoryState.TimedOut,
        ActionAttemptState.Cancelled => ExecutionHistoryState.Cancelled,
        _ => ExecutionHistoryState.Submitted
    };

    // 状态机的证据来源：确认来自战果观察，拒绝/提交发生在"宿主已接受请求"之后，超时/取消由宿主判定。
    private static ExecutionEvidenceKind EvidenceOf(ActionAttemptState state) => state switch
    {
        ActionAttemptState.Confirmed => ExecutionEvidenceKind.ActionEffect,
        ActionAttemptState.TimedOut => ExecutionEvidenceKind.HostTimeout,
        ActionAttemptState.Cancelled => ExecutionEvidenceKind.HostCancellation,
        _ => ExecutionEvidenceKind.RequestAccepted
    };
}
