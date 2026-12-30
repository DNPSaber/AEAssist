using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>赤魔法师跨帧追踪器只读快照：携带进战时间、倒计时开怪标记与连续咏唱待生效窗口。</summary>
internal readonly record struct RedMageTrackerSnapshot(
    bool InCombat,
    bool CountdownPull,
    bool FirstBlade,
    long DualcastPendingUntilMs,
    long CombatStartSampledAtMs,
    SelfBurstCadenceSnapshot BurstCadence)
{
    /// <summary>判断当前帧是否仍处于硬读条结束后的连续咏唱等待窗口内。</summary>
    public bool IsDualcastPending(long sampledAtMs) => sampledAtMs < DualcastPendingUntilMs;

    /// <summary>判断是否已进入持续战斗阶段（首轮自身鼓励开启后已持续足够时间或已进入第二轮爆发）。</summary>
    public bool IsSustained(ICombatFrame frame) =>
        BurstCadence.OwnBurstCount >= 2
        || (BurstCadence.HasOwnBurst && BurstCadence.SinceLastOwnBurstMs(frame) is >= 28_000);

    /// <summary>判断是否已进入可对齐双决断的后续爆发循环窗口（满级且已渡过首轮自身鼓励周期）。</summary>
    public bool IsRepeatBurst(ICombatFrame frame, byte level) =>
        level >= ResolutionLevel
        && (BurstCadence.OwnBurstCount >= 2
            || (BurstCadence.HasOwnBurst && BurstCadence.SinceLastOwnBurstMs(frame) is >= 55_000));

    /// <summary>计算当前时间轴参考时刻（毫秒）；无时间轴事实时回退本地进战经过时长。</summary>
    public long TimelineNowMs(ICombatFrame frame, bool hasTimelineFacts)
    {
        if (frame.Encounter.InCombat != true)
            return 0;

        var localElapsed = CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return !hasTimelineFacts && elapsed == 0 ? localElapsed : Math.Max(0, elapsed);

        return localElapsed;
    }
}

/// <summary>赤魔法师跨帧状态追踪器：记录进战时间戳、倒计时起手状态、近战首剑标记与连续咏唱待生效窗口。</summary>
internal sealed class RedMageTracker
{
    private const long DualcastPendingGraceMs = 1_000;
    private const long FailureLookupWindowMs = 5_000;

    private readonly record struct DeadAllyRecord(ulong ObjectId, long FirstDeadAtMs);

    private readonly DeadAllyRecord[] _deadAllies = new DeadAllyRecord[16];
    private int _deadAllyCount;
    private bool _inCombat;
    private bool _countdownPull;
    private bool _firstBlade;
    private bool _wasHardcasting;
    private uint? _lastCastActionId;
    private long _lastCastRemainingMs = long.MaxValue;
    private bool _castStartedWithoutInstant;
    private long _dualcastPendingActionId;
    private long _dualcastPendingUntilMs = long.MinValue;
    private long _combatStartSampledAtMs = long.MinValue;
    private SelfBurstCadenceTracker _burstCadence;

    /// <summary>获取当前帧只读追踪快照。</summary>
    public RedMageTrackerSnapshot Snapshot => new(
        _inCombat,
        _countdownPull,
        _firstBlade,
        _dualcastPendingUntilMs,
        _combatStartSampledAtMs,
        _burstCadence.Snapshot);

    /// <summary>查询指定倒地队友首次被观测为死亡的采样时刻（毫秒）。</summary>
    public bool TryGetDeadSinceMs(ulong objectId, out long firstDeadAtMs)
    {
        for (var i = 0; i < _deadAllyCount; i++)
        {
            if (_deadAllies[i].ObjectId == objectId)
            {
                firstDeadAtMs = _deadAllies[i].FirstDeadAtMs;
                return true;
            }
        }

        firstDeadAtMs = 0;
        return false;
    }

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _deadAllyCount = 0;
        _inCombat = false;
        _countdownPull = false;
        _firstBlade = false;
        _wasHardcasting = false;
        _lastCastActionId = null;
        _lastCastRemainingMs = long.MaxValue;
        _castStartedWithoutInstant = false;
        _dualcastPendingActionId = 0;
        _dualcastPendingUntilMs = long.MinValue;
        _combatStartSampledAtMs = long.MinValue;
        _burstCadence.Reset();
    }

    /// <summary>在每帧更新时观测连续咏唱结算、近战首剑起手、进战时间、自身爆发节拍与倒计时开怪开关。</summary>
    public void Observe(ICombatFrame frame, ICallbackContext? context = null, AcrTimelineView? timeline = null)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (!inCombat)
        {
            if (_inCombat)
                _countdownPull = false;
            if (frame.Encounter.CountdownRemainingMs > 0)
            {
                _countdownPull = SettingQuery.ReadBoolOrDefault(context, RedMageSettings.CustomOpener, true);
            }

            _firstBlade = false;
        }
        else if (frame.Player.Combo is { RemainingMs: > 0, LastActionId: var last }
            && (NormalizeBlade(last) == EnchantedRiposte.CanonicalId || last == Riposte.CanonicalId))
        {
            _firstBlade = true;
        }

        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        if (inCombat)
        {
            var emboldenActive = (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, EmboldenSelfStatus) ?? 0) > 0;
            _burstCadence.ObserveOwnBurst(frame, emboldenActive);
        }
        else
        {
            _burstCadence.ObserveOwnBurst(frame, false);
        }

        var nowMs = frame.Header.SampledAtMs;
        ObserveDeadAllies(frame, nowMs);
        var dualcastActive = (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, DualcastStatus) ?? 0) > 0;
        var swiftActive = (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, SwiftcastStatus) ?? 0) > 0;
        var accelActive = (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, AccelerationStatus) ?? 0) > 0;

        if (dualcastActive || frame.Player.IsDead == true)
        {
            _wasHardcasting = false;
            _lastCastActionId = null;
            _lastCastRemainingMs = long.MaxValue;
            _castStartedWithoutInstant = false;
            _dualcastPendingActionId = 0;
            _dualcastPendingUntilMs = long.MinValue;
            return;
        }

        if (_dualcastPendingActionId != 0
            && (nowMs >= _dualcastPendingUntilMs
                || HasCastCancelledEvent(frame, (uint)_dualcastPendingActionId)
                || IsLatestActionIdFailed(frame, (uint)_dualcastPendingActionId)))
        {
            _dualcastPendingActionId = 0;
            _dualcastPendingUntilMs = long.MinValue;
        }

        if (frame.Player.IsCasting == true && frame.Player.CastActionId is { } castId and > 0)
        {
            if (_lastCastActionId != castId)
            {
                _castStartedWithoutInstant = !swiftActive && !accelActive;
            }
            _wasHardcasting = _castStartedWithoutInstant;
            _lastCastActionId = castId;
            _lastCastRemainingMs = frame.Player.CastRemainingMs ?? long.MaxValue;
            return;
        }

        if (_wasHardcasting && _lastCastActionId is { } completedCastId)
        {
            var castCompleted = (_lastCastRemainingMs <= 500 || frame.Player.IsMoving != true || HasCastFinishedOrEffectEvent(frame, completedCastId))
                && !HasCastCancelledEvent(frame, completedCastId)
                && !IsLatestActionIdFailed(frame, completedCastId);
            if (castCompleted && _castStartedWithoutInstant)
            {
                _dualcastPendingActionId = completedCastId;
                _dualcastPendingUntilMs = nowMs + DualcastPendingGraceMs;
            }
        }
        else if (HasCompletedHardcastEvent(frame, !swiftActive && !accelActive, out var eventCastId))
        {
            _dualcastPendingActionId = eventCastId;
            _dualcastPendingUntilMs = nowMs + DualcastPendingGraceMs;
        }

        _wasHardcasting = false;
        _lastCastActionId = null;
        _lastCastRemainingMs = long.MaxValue;
        _castStartedWithoutInstant = false;
    }

    private void ObserveDeadAllies(ICombatFrame frame, long nowMs)
    {
        var party = frame.Party.Span;
        var playerId = frame.Player.ObjectId;

        // 移除已存活或离队的历史记录，并修正时钟回退。
        var write = 0;
        for (var i = 0; i < _deadAllyCount; i++)
        {
            var record = _deadAllies[i];
            var stillDead = false;
            for (var j = 0; j < party.Length; j++)
            {
                ref readonly var member = ref party[j];
                if (member.ObjectId == record.ObjectId && member.ObjectId != playerId && member.IsDead == true)
                {
                    stillDead = true;
                    break;
                }
            }

            if (stillDead)
            {
                var firstDeadAt = nowMs < record.FirstDeadAtMs ? nowMs : record.FirstDeadAtMs;
                _deadAllies[write++] = new DeadAllyRecord(record.ObjectId, firstDeadAt);
            }
        }
        _deadAllyCount = write;

        // 记录新观测到的倒地队友首次死亡时刻。
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == 0 || member.ObjectId == playerId || member.IsDead != true)
                continue;

            var tracked = false;
            for (var j = 0; j < _deadAllyCount; j++)
            {
                if (_deadAllies[j].ObjectId == member.ObjectId)
                {
                    tracked = true;
                    break;
                }
            }

            if (!tracked && _deadAllyCount < _deadAllies.Length)
                _deadAllies[_deadAllyCount++] = new DeadAllyRecord(member.ObjectId, nowMs);
        }
    }

    private static bool HasCastCancelledEvent(ICombatFrame frame, uint actionId)
    {
        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.Kind == CombatEventKind.CastCancelled
                && e.ActorObjectId == playerId
                && (e.ActionId == actionId || e.ActionId == 0))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasCastFinishedOrEffectEvent(ICombatFrame frame, uint actionId)
    {
        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if ((e.Kind == CombatEventKind.ActionEffect || e.Kind == CombatEventKind.CastFinished)
                && e.ErrorCode == ErrorCode.None
                && e.ActorObjectId == playerId
                && e.ActionId == actionId)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasCompletedHardcastEvent(ICombatFrame frame, bool noInstantBuff, out uint actionId)
    {
        actionId = 0;
        if (!noInstantBuff)
            return false;

        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if ((e.Kind != CombatEventKind.ActionEffect && e.Kind != CombatEventKind.CastFinished)
                || e.ErrorCode != ErrorCode.None
                || e.ActorObjectId != playerId
                || !IsHardcastDualcastGrantingSpell(e.ActionId))
            {
                continue;
            }

            if (!HasCastCancelledEvent(frame, e.ActionId) && !IsLatestActionIdFailed(frame, e.ActionId))
            {
                actionId = e.ActionId;
                return true;
            }
        }
        return false;
    }

    private static bool IsHardcastDualcastGrantingSpell(uint actionId) =>
        actionId == Jolt.CanonicalId
        || actionId == JoltII.CanonicalId
        || actionId == JoltIII.CanonicalId
        || actionId == Verfire.CanonicalId
        || actionId == Verstone.CanonicalId
        || actionId == VerthunderII.CanonicalId
        || actionId == VeraeroII.CanonicalId
        || actionId == Vercure.CanonicalId
        || actionId == Verraise.CanonicalId;

    private static bool IsLatestActionIdFailed(ICombatFrame frame, uint actionId)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - FailureLookupWindowMs;
        var found = false;
        ExecutionHistoryEntry latest = default;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs || entry.ActualId != actionId)
                continue;
            if (!found || entry.Sequence > latest.Sequence)
            {
                latest = entry;
                found = true;
            }
        }

        return found && latest.State is ExecutionHistoryState.Cancelled
            or ExecutionHistoryState.Rejected
            or ExecutionHistoryState.TimedOut;
    }
}
