using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Scripting;


namespace AEAssist4.CombatRoutine;

// 动态 HoldBurst 租约、在途命令确认槽位、状态与 Boss 读条匹配逻辑。
public sealed partial class TimelineInterpreter
{
    private static long SaturatingAdd(long a, long b)
    {
        if (b > 0 && a > long.MaxValue - b)
            return long.MaxValue;
        if (b < 0 && a < long.MinValue - b)
            return long.MinValue;
        return a + b;
    }

    private void ArmDynamicHold(long nowMs, long maxDurationMs, bool phaseBound, int transitionCount)
    {
        if (maxDurationMs <= 0)
            return;
        _dynamicHoldActive = true;
        _dynamicHoldDeadlineMs = SaturatingAdd(nowMs, maxDurationMs);
        _dynamicHoldPhaseBound = phaseBound;
        _dynamicHoldEntryTransitionCount = transitionCount;
    }

    private void UpdateDynamicHoldLease(long nowMs, int transitionCount)
    {
        if (!_dynamicHoldActive)
            return;

        if (_dynamicHoldPhaseBound && transitionCount != _dynamicHoldEntryTransitionCount)
        {
            _dynamicHoldActive = false;
            PhaseBoundScopeExits++;
            return;
        }

        if (nowMs >= _dynamicHoldDeadlineMs)
        {
            _dynamicHoldActive = false;
            ScopeTimeouts++;
        }
    }

    private void ArmPendingConfirmation(
        int watchIndex,
        string? commandName,
        ActionCatalogKey actionKey,
        long startedAtMs,
        long deadlineMs,
        long watermark,
        bool phaseBound,
        int entryTransitionCount)
    {
        for (var i = 0; i < _pendingConfirms.Length; i++)
        {
            if (!_pendingConfirms[i].Active)
            {
                _pendingConfirms[i] = new PendingConfirmSlot
                {
                    Active = true,
                    CommandName = commandName,
                    ActionKey = actionKey,
                    StartedAtMs = startedAtMs,
                    DeadlineMs = deadlineMs,
                    Watermark = watermark,
                    PhaseBound = phaseBound,
                    EntryTransitionCount = entryTransitionCount,
                    UndecidableReported = false,
                    WatchIndex = watchIndex,
                };
                if (CombatLog.IsActive)
                {
                    EmitConfirm(
                        "created",
                        commandName,
                        actionKey,
                        CountActiveConfirms(),
                        deadlineMs - startedAtMs);
                }
                return;
            }
        }

        if (CombatLog.IsActive)
        {
            EmitConfirm(
                "cap_reached",
                commandName,
                actionKey,
                _pendingConfirms.Length,
                deadlineMs - startedAtMs,
                CombatLogLevel.Warning,
                "capacity_64_reached");
        }
    }

    /// <summary>派发被拒时按监听下标撤掉本次刚挂上的确认槽位：同帧同名命令互不误删，被拒的命令也不会留下等不到结果的确认。</summary>
    private void CancelArmedConfirmation(int watchIndex)
    {
        for (var i = 0; i < _pendingConfirms.Length; i++)
        {
            ref var slot = ref _pendingConfirms[i];
            if (!slot.Active || slot.WatchIndex != watchIndex)
                continue;

            slot.Active = false;
            if (slot.UndecidableReported)
            {
                slot.UndecidableReported = false;
                UndecidableConfirmations--;
            }
            if (CombatLog.IsActive)
            {
                EmitConfirm(
                    "cancelled",
                    slot.CommandName,
                    slot.ActionKey,
                    CountActiveConfirms(),
                    slot.DeadlineMs - slot.StartedAtMs,
                    CombatLogLevel.Info,
                    "dispatch_rejected");
            }
            return;
        }
    }

    private void UpdatePendingConfirmations(in CombatFrame frame, long nowMs, int transitionCount)
    {
        var history = frame.ExecutionHistory.Entries.Span;
        var cutoffMs = frame.ExecutionHistory.CutoffMs;
        var playerId = frame.Player.ObjectId;

        for (var i = 0; i < _pendingConfirms.Length; i++)
        {
            ref var slot = ref _pendingConfirms[i];
            if (!slot.Active)
                continue;

            // 阶段边界判定优先于超时判定。
            if (slot.PhaseBound && transitionCount != slot.EntryTransitionCount)
            {
                slot.Active = false;
                PhaseBoundScopeExits++;
                if (CombatLog.IsActive)
                {
                    EmitConfirm(
                        "expired",
                        slot.CommandName,
                        slot.ActionKey,
                        CountActiveConfirms(),
                        nowMs - slot.StartedAtMs,
                        CombatLogLevel.Info,
                        "phase_bound");
                }
                continue;
            }

            switch (QueryConfirmation(history, cutoffMs, slot.ActionKey, playerId, slot.Watermark, slot.StartedAtMs))
            {
                case ConfirmationQuery.Confirmed:
                    if (slot.UndecidableReported)
                    {
                        slot.UndecidableReported = false;
                        UndecidableConfirmations--;
                    }
                    Confirmations++;
                    slot.Active = false;
                    if (CombatLog.IsActive)
                    {
                        EmitConfirm(
                            "confirmed",
                            slot.CommandName,
                            slot.ActionKey,
                            CountActiveConfirms(),
                            nowMs - slot.StartedAtMs);
                    }
                    continue;

                case ConfirmationQuery.Undecidable:
                    if (!slot.UndecidableReported)
                    {
                        slot.UndecidableReported = true;
                        UndecidableConfirmations++;
                    }
                    break;
            }

            if (nowMs >= slot.DeadlineMs)
            {
                ScopeTimeouts++;
                if (!slot.UndecidableReported)
                    UnconfirmedCommands++;
                slot.Active = false;
                if (CombatLog.IsActive)
                {
                    EmitConfirm(
                        "expired",
                        slot.CommandName,
                        slot.ActionKey,
                        CountActiveConfirms(),
                        nowMs - slot.StartedAtMs,
                        CombatLogLevel.Warning,
                        slot.UndecidableReported ? "undecidable_timeout" : "timeout");
                }
            }
        }
    }

    private static bool HasScopedStatus(
        in CombatFrame frame,
        TimelineStatusScope statusScope,
        uint statusId,
        int minStacks,
        long minRemainingMs)
    {
        switch (statusScope)
        {
            case TimelineStatusScope.Player:
                return HasStatusOnTarget(in frame, frame.Player.ObjectId, statusId, minStacks, minRemainingMs);

            case TimelineStatusScope.CurrentTarget:
                return frame.CurrentTarget.ObjectId is { } targetId
                    && targetId != 0
                    && HasStatusOnTarget(in frame, targetId, statusId, minStacks, minRemainingMs);

            case TimelineStatusScope.Boss:
            {
                var entities = frame.Entities.Span;
                for (var i = 0; i < entities.Length; i++)
                {
                    ref readonly var entity = ref entities[i];
                    if (entity.IsBoss == true
                        && HasStatusOnTarget(in frame, entity.ObjectId, statusId, minStacks, minRemainingMs))
                    {
                        return true;
                    }
                }
                return false;
            }

            case TimelineStatusScope.AnyParty:
            {
                var playerId = frame.Player.ObjectId;
                if (HasStatusOnTarget(in frame, playerId, statusId, minStacks, minRemainingMs))
                    return true;

                var party = frame.Party.Span;
                for (var i = 0; i < party.Length; i++)
                {
                    var memberId = party[i].ObjectId;
                    if (memberId != 0
                        && memberId != playerId
                        && HasStatusOnTarget(in frame, memberId, statusId, minStacks, minRemainingMs))
                    {
                        return true;
                    }
                }
                return false;
            }

            default:
                return false;
        }
    }

    private static bool HasStatusAppliedEvent(
        in CombatFrame frame,
        TimelineStatusScope statusScope,
        uint statusId,
        int minStacks)
    {
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind != CombatEventKind.StatusApplied || ev.ActionId != statusId)
                continue;
            if (minStacks > 1 && ev.AuxiliaryValue < minStacks)
                continue;

            var targetId = ev.TargetObjectId ?? ev.ActorObjectId;
            if (targetId == 0)
                continue;

            if (MatchesStatusScopeTarget(in frame, targetId, statusScope))
                return true;
        }
        return false;
    }

    private static bool HasStatusRemovedEvent(
        in CombatFrame frame,
        TimelineStatusScope statusScope,
        uint statusId)
    {
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind != CombatEventKind.StatusRemoved || ev.ActionId != statusId)
                continue;

            var targetId = ev.TargetObjectId ?? ev.ActorObjectId;
            if (targetId == 0)
                continue;

            if (MatchesStatusScopeTarget(in frame, targetId, statusScope))
                return true;
        }
        return false;
    }

    private static bool MatchesStatusScopeTarget(in CombatFrame frame, ulong targetId, TimelineStatusScope scope)
    {
        switch (scope)
        {
            case TimelineStatusScope.Player:
                return targetId == frame.Player.ObjectId;

            case TimelineStatusScope.CurrentTarget:
                return frame.CurrentTarget.ObjectId is { } currentId && targetId == currentId;

            case TimelineStatusScope.Boss:
                return FrameQuery.TryFindEntity(frame, targetId, out var boss) && boss.IsBoss == true;

            case TimelineStatusScope.AnyParty:
            {
                if (targetId == frame.Player.ObjectId)
                    return true;
                var party = frame.Party.Span;
                for (var i = 0; i < party.Length; i++)
                {
                    if (party[i].ObjectId == targetId)
                        return true;
                }
                return false;
            }

            default:
                return false;
        }
    }

    private static bool HasStatusOnTarget(
        in CombatFrame frame,
        ulong targetObjectId,
        uint statusId,
        int minStacks,
        long minRemainingMs)
    {
        if (targetObjectId == 0 || statusId == 0)
            return false;

        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (MatchesStatusThresholds(in status, minStacks, minRemainingMs))
                    return true;
            }
            return false;
        }

        if (!frame.StatusIndex.IsEmpty)
            return false;

        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && MatchesStatusThresholds(in status, minStacks, minRemainingMs))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesStatusThresholds(in StatusSnapshot status, int minStacks, long minRemainingMs)
    {
        if (minStacks > 1)
        {
            var stacks = status.Stacks is > 0 ? status.Stacks.Value : 1u;
            if (stacks < (uint)minStacks)
                return false;
        }

        if (minRemainingMs > 0 && (status.RemainingMs is not { } rem || rem < minRemainingMs))
            return false;

        return true;
    }

    private int CountBossCastMatches(in CombatFrame frame, uint castActionId, TimelineCastStage castStage)
    {
        var events = frame.Events.Events.Span;
        if (castStage == TimelineCastStage.Finish)
        {
            var finished = 0;
            for (var i = 0; i < events.Length; i++)
            {
                ref readonly var ev = ref events[i];
                if (ev.Kind == CombatEventKind.CastFinished
                    && ev.ActionId == castActionId
                    && IsBossActor(in frame, ev.ActorObjectId))
                {
                    finished++;
                }
            }
            return finished;
        }

        var observed = 0;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.CastStarted
                && ev.ActionId == castActionId
                && IsBossActor(in frame, ev.ActorObjectId))
            {
                observed++;
            }
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.IsBoss != true || entity.IsCasting != true || entity.CastActionId != castActionId)
                continue;
            if (_prevBossCasts.Contains((entity.ObjectId, castActionId)))
                continue;

            if (!events.IsEmpty)
            {
                EnsureFrameCastStarted(events);
                if (_frameCastStarted.Contains((entity.ObjectId, castActionId)))
                    continue;
            }

            observed++;
        }

        return observed;
    }

    private void EnsureFrameCastStarted(ReadOnlySpan<CombatEvent> events)
    {
        if (_frameCastStartedBuilt)
            return;
        _frameCastStartedBuilt = true;
        _frameCastStarted.Clear();
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.CastStarted)
                _frameCastStarted.Add((ev.ActorObjectId, ev.ActionId));
        }
    }

    private static bool IsBossActor(in CombatFrame frame, ulong actorObjectId)
        => FrameQuery.TryFindEntity(frame, actorObjectId, out var entity) && entity.IsBoss == true;

    private static int CountCombatEventMatches(
        in CombatFrame frame,
        CombatEventKind eventKind,
        uint combatEventActionId,
        uint? actorDataId)
    {
        var events = frame.Events.Events.Span;
        var count = 0;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind != eventKind)
                continue;
            if (combatEventActionId != 0 && ev.ActionId != combatEventActionId)
                continue;
            if (actorDataId is { } dataId)
            {
                if (!FrameQuery.TryFindEntity(frame, ev.ActorObjectId, out var actor) || actor.DataId != dataId)
                    continue;
            }
            count++;
        }
        return count;
    }

    private void RefreshBossCastCache(in CombatFrame frame)
    {
        _currBossCasts.Clear();
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.IsBoss == true && entity.IsCasting == true && entity.CastActionId is { } actionId)
                _currBossCasts.Add((entity.ObjectId, actionId));
        }

        // 同步本帧 CastStarted 事件，避免下一帧实体 IsCasting 刚置位时重复计数。
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.CastStarted && IsBossActor(in frame, ev.ActorObjectId))
                _currBossCasts.Add((ev.ActorObjectId, ev.ActionId));
            else if (ev.Kind is CombatEventKind.CastFinished or CombatEventKind.CastCancelled)
                _currBossCasts.Remove((ev.ActorObjectId, ev.ActionId));
        }

        (_prevBossCasts, _currBossCasts) = (_currBossCasts, _prevBossCasts);
    }

    // 一次等待窗口的查询结论：能证明发生、确定还没发生、或证据被截断而无法判定。
    private enum ConfirmationQuery : byte { NotConfirmed, Confirmed, Undecidable }

    private static ConfirmationQuery QueryConfirmation(ReadOnlySpan<ExecutionHistoryEntry> entries, long cutoffMs,
        ActionCatalogKey key, ulong actor, long watermark, long enteredAtMs) =>
        HasConfirmed(entries, key, actor, watermark, enteredAtMs)
            ? ConfirmationQuery.Confirmed
            : IsWindowTruncated(cutoffMs, enteredAtMs) ? ConfirmationQuery.Undecidable : ConfirmationQuery.NotConfirmed;

    private static bool IsWindowTruncated(long cutoffMs, long enteredAtMs) => cutoffMs > 0 && cutoffMs >= enteredAtMs;

    private static bool HasConfirmed(ReadOnlySpan<ExecutionHistoryEntry> entries, ActionCatalogKey key,
        ulong actor, long watermark, long enteredAtMs)
    {
        for (var i = entries.Length - 1; i >= 0 && entries[i].Sequence > watermark; i--)
        {
            ref readonly var terminal = ref entries[i];
            if (terminal.State != ExecutionHistoryState.Confirmed || terminal.ActionKey != key || terminal.ActorObjectId != actor)
                continue;
            for (var j = i - 1; j >= 0 && entries[j].Sequence > watermark; j--)
            {
                ref readonly var start = ref entries[j];
                if (start.State == ExecutionHistoryState.Submitted && start.AttemptId == terminal.AttemptId
                    && start.ActorObjectId == actor && start.ActionKey == key && start.OccurredAtMs >= enteredAtMs)
                    return true;
            }
        }
        return false;
    }
}
