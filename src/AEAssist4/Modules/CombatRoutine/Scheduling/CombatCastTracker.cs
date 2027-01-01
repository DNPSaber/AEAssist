using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;

namespace AEAssist4.CombatRoutine;

// 追踪单次活跃读条，包含取消判定与迟到效果结算。
internal sealed class CombatCastTracker(
    ICombatRoutineService host,
    CombatActionServices api,
    CombatFrameInputs inputs,
    MovementArbiter? movementArbiter,
    Configuration configuration,
    CombatScheduler execution,
    CombatActivityFeed activity)
{
    private const long MechanicCancelCastCooldownMs = 200;
    private const long CastVisualTailMs = 500;
    private const long TargetDeathEffectGraceMs = 15;
    private const long AutoRaiseEmergencyAbortMinRemainingMs = 1_200L;
    private long _lastMechanicCancelCastMs = long.MinValue;
    private long _forceCancelCastHoldUntilMs = long.MinValue;
    private long _castSettleHoldUntilMs = long.MinValue;
    private const long ForceCancelCastHoldMs = 250L;
    private uint _trackedCastActionId;
    private ulong _trackedCastTargetId;
    private bool _trackedCastTargetWasHostile;
    private long _trackedCastEndsAtMs;
    private long _trackedCastStartMs;
    private Vector2 _trackedCastStartPosXZ;
    private int _trackedCastAutoMoveFrames;
    private int _trackedCastUserMoveFrames;
    private bool _trackedCastSawMovement;
    private bool _trackedCastConfirmed;
    private long? _deadTargetEffectDeadlineMs;
    private JobId? _trackedCastJob;
    private CastCancelReason? _pendingHostCancelReason;
    private uint _pendingHostCancelActionId;
    private uint _suppressedCastNotifiedActionId;

    internal void ClearForceCancelHold() => _forceCancelCastHoldUntilMs = long.MinValue;

    internal bool IsForceCancelHoldActive(long nowMs)
        => _forceCancelCastHoldUntilMs != long.MinValue
            && nowMs >= _forceCancelCastHoldUntilMs - ForceCancelCastHoldMs
            && nowMs < _forceCancelCastHoldUntilMs;

    internal (bool IsAnyCasting, bool CastSettleHold) Observe(
        LoadedRotation? rotation,
        in CombatFrame frame,
        bool isDead,
        bool betweenAreas,
        bool forceCancelCast,
        CastCancelReason? suppressionCancelReason,
        bool executionEnabled,
        bool actionsSuppressed,
        FacingConstraintSnapshot? facingGate = null)
    {
        // 先调 ReadCurrentCast；仅返回 null 时回退 CurrentCastingActionId，保证坐骑/任务道具不被回退误认，且兼容只 stub 旧方法的测试替身。
        var rawCast = api.Actions.ReadCurrentCast()
            ?? (api.Actions.CurrentCastingActionId() is var legacyCastId and > 0
                ? new BattleCastRead(legacyCastId, 1, 0, false)
                : (BattleCastRead?)null);
        var combatCast = rawCast is { IsMountOrEventItem: false } activeCast ? activeCast : (BattleCastRead?)null;
        var isAnyCasting = rawCast is not null;

        if (frame.Player.JobId is { } currentJob)
        {
            if (_trackedCastJob is { } previousJob && currentJob != previousJob)
                ResetCastTracking();
            _trackedCastJob = currentJob;
        }

        var nowMs = frame.Header.SampledAtMs;
        if (isDead || betweenAreas || !host.IsEnabled || host.IsStopped)
        {
            api.Movement?.SetCastMovementLock(false);
            ResetCastTracking();
            return (isAnyCasting, false);
        }

        if (actionsSuppressed)
        {
            api.Movement?.SetCastMovementLock(false);
            if (suppressionCancelReason.HasValue)
                api.Actions.SuppressCombatActions(frame.Player.ObjectId);
            else
                api.Actions.SuppressPendingCombatActions(frame.Player.ObjectId);

            if (suppressionCancelReason is { } suppressReason && (_trackedCastActionId != 0 || combatCast is not null))
            {
                var suppressedActionId = combatCast?.ActionId ?? _trackedCastActionId;
                if (_suppressedCastNotifiedActionId != suppressedActionId)
                {
                    var suppressedTargetId = combatCast is { } activeSuppressed
                        ? ResolveCastTargetId(in frame, in activeSuppressed)
                        : _trackedCastTargetId;
                    _suppressedCastNotifiedActionId = suppressedActionId;
                    execution.NotifyCastCancelled(suppressReason, suppressedActionId, suppressedTargetId, nowMs,
                        in frame, rotation?.Rotation, deliver: false);
                }
            }
            else
            {
                _suppressedCastNotifiedActionId = 0;
            }
            ResetCastTracking(clearHold: false);
            return (isAnyCasting, false);
        }
        _suppressedCastNotifiedActionId = 0;

        if (!executionEnabled || host.IsPaused)
        {
            api.Movement?.SetCastMovementLock(false);
            ResetCastTracking(clearHold: false);
            return (isAnyCasting, false);
        }

        // A target change or a cast timer restart can mark a new cast without an idle frame.
        var castTargetId = combatCast is { } observedCast ? ResolveCastTargetId(in frame, in observedCast) : 0UL;
        var currentCastEndsAtMs = combatCast is not null && frame.Player.CastRemainingMs is { } currentCastRemMs
            ? nowMs + Math.Max(0L, currentCastRemMs)
            : long.MaxValue;
        var restartedSameActionCast = combatCast is { } activeForRestart
            && _trackedCastActionId == activeForRestart.ActionId
            && ((_trackedCastTargetId != 0 && castTargetId != 0 && _trackedCastTargetId != castTargetId)
                || (_trackedCastEndsAtMs != long.MaxValue && currentCastEndsAtMs != long.MaxValue
                    && currentCastEndsAtMs > _trackedCastEndsAtMs + 250L));
        if (restartedSameActionCast)
            ResetCastTracking(clearHold: false);

        // 上一帧的战斗读条已结束或切换为另一动作时，判断是否因移动被提前打断。
        if (_trackedCastActionId != 0 && (combatCast is null || combatCast.Value.ActionId != _trackedCastActionId))
        {
            if (_pendingHostCancelReason is null || _pendingHostCancelActionId != _trackedCastActionId)
            {
                var hasCastCancelledEvent = false;
                var hasActionEffectEvent = false;
                foreach (ref readonly var evt in frame.Events.Events.Span)
                {
                    if (evt.ActorObjectId != frame.Player.ObjectId)
                        continue;
                    if (evt.Kind == CombatEventKind.CastCancelled && evt.ActionId == _trackedCastActionId)
                        hasCastCancelledEvent = true;
                    else if (MatchesCastEffect(in frame, in evt, _trackedCastActionId, _trackedCastTargetId))
                        hasActionEffectEvent = true;
                }

                if (rawCast is null && !hasCastCancelledEvent && !hasActionEffectEvent && WaitingForDeadTargetEffect(nowMs))
                {
                    api.Movement?.SetCastMovementLock(false);
                    return (false, false);
                }

                var interrupted = hasCastCancelledEvent
                    || (!(hasActionEffectEvent || _trackedCastConfirmed)
                        && (_trackedCastEndsAtMs != long.MaxValue
                            ? nowMs < _trackedCastEndsAtMs
                            : frame.Player.IsMoving == true || _trackedCastSawMovement));

                if (interrupted)
                {
                    var moved = frame.Player.IsMoving == true || (hasCastCancelledEvent && _trackedCastSawMovement);
                    var reason = _deadTargetEffectDeadlineMs.HasValue
                        ? CastCancelReason.TargetDead
                        : moved ? CastCancelReason.Movement : CastCancelReason.ManualOrOther;
                    if (reason == CastCancelReason.Movement && configuration.CombatRoutine.EffectiveCastSettleHoldMs > 0)
                        _castSettleHoldUntilMs = nowMs + configuration.CombatRoutine.EffectiveCastSettleHoldMs;
                    var endPosXZ = frame.Player.PositionYalms is { } curPos ? new Vector2(curPos.X, curPos.Z) : _trackedCastStartPosXZ;
                    var driftYalms = Vector2.Distance(_trackedCastStartPosXZ, endPosXZ);
                    var remainingMs = _trackedCastEndsAtMs != long.MaxValue ? Math.Max(0L, _trackedCastEndsAtMs - nowMs) : 0L;
                    var cause = ClassifyCastInterruptionCause(
                        _trackedCastAutoMoveFrames,
                        _trackedCastUserMoveFrames,
                        driftYalms,
                        moved);
                    var elapsedMs = _trackedCastStartMs > 0L ? Math.Max(0L, nowMs - _trackedCastStartMs) : 0L;
                    CombatLog.Info(
                        CombatLogCategory.Sched,
                        "cast_interrupted",
                        nameof(CombatRoutineService),
                        msg: cause,
                        CombatLogField.UInt("actionId", _trackedCastActionId),
                        CombatLogField.Str("cause", cause),
                        CombatLogField.Int("autoMoveFrames", _trackedCastAutoMoveFrames),
                        CombatLogField.Int("userMoveFrames", _trackedCastUserMoveFrames),
                        CombatLogField.Float("driftYalms", Math.Round(driftYalms, 3)),
                        CombatLogField.Int("elapsedMs", elapsedMs),
                        CombatLogField.Int("remainingMs", remainingMs));
                    execution.NotifyCastCancelled(reason, _trackedCastActionId, _trackedCastTargetId, nowMs,
                        in frame, rotation?.Rotation, deliver: true);
                }
            }

            ResetCastTracking(clearHold: false);
        }

        if (combatCast is { } currentCast)
        {
            var sameTrackedCast = _trackedCastActionId == currentCast.ActionId;
            if (!sameTrackedCast || _trackedCastTargetId != castTargetId)
            {
                // A defeated enemy can lose its hostile flag before the effect arrives.
                _trackedCastTargetWasHostile = castTargetId != 0 && castTargetId != frame.Player.ObjectId
                    && (execution.FindSubmittedCast(currentCast.ActionId, castTargetId)?.IsHostileTarget
                        ?? (FrameQuery.TryFindEntity(in frame, castTargetId, out var target) && target.IsHostile == true));
            }

            if (!_trackedCastConfirmed && !restartedSameActionCast
                && (sameTrackedCast || frame.Player.CastRemainingMs is <= CastVisualTailMs))
            {
                foreach (ref readonly var evt in frame.Events.Events.Span)
                {
                    if (MatchesCastEffect(in frame, in evt, currentCast.ActionId, castTargetId))
                    {
                        _trackedCastConfirmed = true;
                        break;
                    }
                }
            }

            CastCancelReason? cancelReason = null;
            if (forceCancelCast)
            {
                cancelReason = CastCancelReason.MechanicForceCancelCast;
            }
            else if (FacingGateEvaluator.ShouldCancelActiveCastForFacingGate(
                in frame,
                facingGate,
                castTargetId,
                frame.Player.CastRemainingMs))
            {
                cancelReason = CastCancelReason.MechanicForceCancelCast;
            }
            else if (castTargetId != 0 && FrameworkRaiseDecision.RaiseActionIds.Contains(currentCast.ActionId))
            {
                if ((configuration.CombatRoutine.CancelCastOnDeadTarget || configuration.CombatRoutine.AutoRaise)
                    && ((TryGetCastTargetDeadState(in frame, castTargetId, out var targetDead) && !targetDead)
                        || HasRaiseStatus(in frame, castTargetId)))
                {
                    cancelReason = CastCancelReason.DuplicateRaise;
                }
                else if (configuration.CombatRoutine.AutoRaise
                    && FrameworkRaiseDecision.IsHealerPlayer(frame.Player)
                    && execution.IsActiveHostRaiseCast(currentCast.ActionId, castTargetId)
                    && frame.Player.CastRemainingMs is > AutoRaiseEmergencyAbortMinRemainingMs
                    && FrameworkRaiseDecision.HasHealerEmergency(in frame, api.Actions.GetActionRange(currentCast.ActionId)))
                {
                    cancelReason = CastCancelReason.HealingEmergency;
                }
            }
            else if (configuration.CombatRoutine.CancelCastOnDeadTarget && castTargetId != 0
                && TryGetCastTargetDeadState(in frame, castTargetId, out var targetDead) && targetDead)
            {
                cancelReason = CastCancelReason.TargetDead;
            }

            // The same 15 ms effect delay can span several high-FPS frames.
            if (cancelReason == CastCancelReason.TargetDead)
                _deadTargetEffectDeadlineMs ??= sameTrackedCast && frame.Player.CastRemainingMs is <= CastVisualTailMs
                    ? nowMs + TargetDeathEffectGraceMs : nowMs;
            else
                _deadTargetEffectDeadlineMs = null;

            if (cancelReason is { } reason)
            {
                var alreadyConfirmedVisualTail = reason is CastCancelReason.MechanicForceCancelCast or CastCancelReason.TargetDead or CastCancelReason.DuplicateRaise
                    && _trackedCastConfirmed
                    && frame.Player.CastRemainingMs is null or <= CastVisualTailMs;
                if (!alreadyConfirmedVisualTail && !WaitingForDeadTargetEffect(nowMs)
                    && (_lastMechanicCancelCastMs == long.MinValue
                        || nowMs < _lastMechanicCancelCastMs
                        || nowMs - _lastMechanicCancelCastMs >= MechanicCancelCastCooldownMs))
                {
                    if (api.Actions.TryCancelCast(frame.Player.ObjectId))
                    {
                        _lastMechanicCancelCastMs = nowMs;
                        if (reason == CastCancelReason.MechanicForceCancelCast)
                            _forceCancelCastHoldUntilMs = Math.Max(_forceCancelCastHoldUntilMs, nowMs + ForceCancelCastHoldMs);
                        _pendingHostCancelReason = reason;
                        _pendingHostCancelActionId = currentCast.ActionId;
                        var cancelledName = api.Data?.GetActionName(currentCast.ActionId);
                        activity.Record(
                            CombatActivitySource.Host,
                            CombatActivityTone.Warning,
                            CombatActivityKind.HostCastCancel,
                            string.IsNullOrWhiteSpace(cancelledName) ? null : cancelledName,
                            nowMs);
                        execution.NotifyCastCancelled(reason, currentCast.ActionId, castTargetId, nowMs,
                            in frame, rotation?.Rotation, deliver: true);
                    }
                }
            }

            _trackedCastActionId = currentCast.ActionId;
            _trackedCastTargetId = castTargetId;
            _trackedCastEndsAtMs = currentCastEndsAtMs;
            if (!sameTrackedCast)
            {
                _trackedCastStartMs = nowMs;
                _trackedCastStartPosXZ = frame.Player.PositionYalms is { } startPos
                    ? new Vector2(startPos.X, startPos.Z)
                    : Vector2.Zero;
                _trackedCastAutoMoveFrames = 0;
                _trackedCastUserMoveFrames = 0;
            }
            if (frame.Player.IsMoving == true)
            {
                if (movementArbiter?.IsAutoDriving == true)
                    _trackedCastAutoMoveFrames++;
                else
                    _trackedCastUserMoveFrames++;
            }
            _trackedCastSawMovement = sameTrackedCast
                ? _trackedCastSawMovement || frame.Player.IsMoving == true
                : frame.Player.IsMoving == true;
        }
        else
        {
            if (configuration.CombatRoutine.CancelCastOnDeadTarget || configuration.CombatRoutine.AutoRaise)
            {
                var queued = api.Actions.ReadActionQueue();
                if (queued is { ActionId: > 0 } queuedValue && FrameworkRaiseDecision.RaiseActionIds.Contains(queuedValue.ActionId))
                {
                    var queuedTargetId = ResolveEntityIdForQueuedTarget(in frame, queuedValue.ActionId, queuedValue.TargetObjectId);
                    if (queuedTargetId != 0
                        && ((TryGetCastTargetDeadState(in frame, queuedTargetId, out var queuedDead) && !queuedDead)
                            || HasRaiseStatus(in frame, queuedTargetId)))
                    {
                        api.Actions.SuppressPendingCombatActions(frame.Player.ObjectId);
                        execution.NotifyCastCancelled(CastCancelReason.DuplicateRaise, queuedValue.ActionId, queuedTargetId, nowMs,
                            in frame, rotation?.Rotation, deliver: true);
                    }
                }
            }

            _lastMechanicCancelCastMs = long.MinValue;
            _pendingHostCancelReason = null;
            _pendingHostCancelActionId = 0;
        }

        var shouldLockCastMovement = ShouldLockMovementForCast(
            lockSettingEnabled: configuration.CombatRoutine.LockMovementWhileCasting,
            executionEnabled: executionEnabled,
            isEnabled: host.IsEnabled,
            isPaused: host.IsPaused,
            isStopped: host.IsStopped,
            isDead: isDead,
            betweenAreas: betweenAreas,
            actionsSuppressed: actionsSuppressed,
            forceCancelCast: forceCancelCast,
            isPvp: frame.Encounter.IsPvp == true,
            inCombatOrCountdown: frame.Encounter.InCombat == true || frame.Encounter.CountdownRemainingMs is >= 0,
            hasCombatCast: combatCast is not null,
            castRemainingMs: frame.Player.CastRemainingMs);
        api.Movement?.SetCastMovementLock(shouldLockCastMovement);

        var castSettleHold = configuration.CombatRoutine.EffectiveCastSettleHoldMs > 0
            && nowMs < _castSettleHoldUntilMs;
        return (isAnyCasting, castSettleHold);
    }

    // 与 MovementService / CastSubmissionGate 保持一致的滑步窗口（ms）。
    internal const long CastMovementLockSlidecastWindowMs = 450L;

    /// <summary>
    /// 判断本帧是否应启用读条期间禁止移动锁：仅在 PvE 战斗/倒计时内、开关开启、存在常规战斗读条且尚未进入滑步窗口，
    /// 并且未处于暂停/停止/停手/紧急机制断条时返回 true。
    /// </summary>
    internal static bool ShouldLockMovementForCast(
        bool lockSettingEnabled,
        bool executionEnabled,
        bool isEnabled,
        bool isPaused,
        bool isStopped,
        bool isDead,
        bool betweenAreas,
        bool actionsSuppressed,
        bool forceCancelCast,
        bool isPvp,
        bool inCombatOrCountdown,
        bool hasCombatCast,
        long? castRemainingMs)
        => lockSettingEnabled
            && executionEnabled
            && isEnabled
            && !isPaused
            && !isStopped
            && !isDead
            && !betweenAreas
            && !actionsSuppressed
            && !forceCancelCast
            && !isPvp
            && inCombatOrCountdown
            && hasCombatCast
            && castRemainingMs is > CastMovementLockSlidecastWindowMs;

    private bool WaitingForDeadTargetEffect(long nowMs) =>
        !_trackedCastConfirmed && _pendingHostCancelReason is null
        && _deadTargetEffectDeadlineMs is { } deadline && deadline - nowMs is > 0 and <= TargetDeathEffectGraceMs;

    internal AttemptId? PendingCastEffectAtCombatEnd(long nowMs)
        => WaitingForDeadTargetEffect(nowMs)
            ? execution.FindSubmittedCast(_trackedCastActionId, _trackedCastTargetId)?.Id
            : null;

    private bool MatchesCastEffect(in CombatFrame frame, in CombatEvent evt, uint actionId, ulong targetId)
    {
        if (evt.Kind != CombatEventKind.ActionEffect || evt.ErrorCode != Contracts.ErrorCode.None
            || evt.ActorObjectId != frame.Player.ObjectId || !ActionConfirmationRules.MatchesActionEffectId(actionId, evt.ActionId))
            return false;
        if (targetId == 0 || targetId == frame.Player.ObjectId || evt.TargetObjectId is null or 0)
            return true;
        if (inputs.EventCapture is IActionEffectTargetSource source)
        {
            var hits = source.GetActionEffectTargets(in evt, out var animationTargetId);
            if (hits.Length >= 2 && hits[0] == evt.TargetObjectId)
            {
                if (_trackedCastTargetWasHostile && animationTargetId != 0 && hits.Contains(animationTargetId))
                    return animationTargetId == targetId;
                return hits.Contains(targetId);
            }
        }
        return evt.TargetObjectId == targetId;
    }

    internal void ResetCastTracking(bool clearHold = true)
    {
        _trackedCastActionId = 0;
        _trackedCastTargetId = 0;
        _trackedCastTargetWasHostile = false;
        _trackedCastEndsAtMs = 0;
        _trackedCastStartMs = 0;
        _trackedCastStartPosXZ = Vector2.Zero;
        _trackedCastAutoMoveFrames = 0;
        _trackedCastUserMoveFrames = 0;
        _trackedCastSawMovement = false;
        _trackedCastConfirmed = false;
        _deadTargetEffectDeadlineMs = null;
        _lastMechanicCancelCastMs = long.MinValue;
        _pendingHostCancelReason = null;
        _pendingHostCancelActionId = 0;
        if (clearHold)
        {
            _castSettleHoldUntilMs = long.MinValue;
            _forceCancelCastHoldUntilMs = long.MinValue;
        }
    }

    /// <summary>归因分类读条中断原因（ae4-move / manual-move / drift / cancelled）。</summary>
    internal static string ClassifyCastInterruptionCause(
        int autoMoveFrames,
        int userMoveFrames,
        float driftYalms,
        bool sawMovement)
    {
        if (autoMoveFrames > 0)
            return "ae4-move";
        if (userMoveFrames > 0)
            return "manual-move";
        if (sawMovement || driftYalms >= 0.35f)
            return "drift";
        return "cancelled";
    }

    private ulong ResolveCastTargetId(in CombatFrame frame, in BattleCastRead cast)
    {
        if (cast.TargetObjectId != 0)
            return cast.TargetObjectId;
        if (FrameQuery.TryFindEntity(in frame, frame.Player.ObjectId, out var self)
            && self.CastTargetObjectId is > 0 and var selfCastTarget)
            return selfCastTarget;
        if (execution.FindSubmittedCastTarget(cast.ActionId) is > 0 and var submittedTarget)
            return submittedTarget;
        return _trackedCastActionId == cast.ActionId ? _trackedCastTargetId : 0UL;
    }

    private ulong ResolveEntityIdForQueuedTarget(in CombatFrame frame, uint actionId, ulong rawTargetId)
    {
        if (rawTargetId != 0)
        {
            if (TryGetCastTargetDeadState(in frame, rawTargetId, out _))
                return rawTargetId;
            if (rawTargetId > uint.MaxValue && (uint)rawTargetId is > 0 and var lowEntityId
                && TryGetCastTargetDeadState(in frame, lowEntityId, out _))
                return lowEntityId;
        }
        return execution.FindSubmittedCastTarget(actionId);
    }

    private static bool TryGetCastTargetDeadState(in CombatFrame frame, ulong targetId, out bool isDead)
    {
        if (FrameQuery.TryFindEntity(in frame, targetId, out var entity) && entity.IsDead is { } entityDead)
        {
            isDead = entityDead;
            return true;
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == targetId && member.IsDead is { } partyDead)
            {
                isDead = partyDead;
                return true;
            }
        }

        isDead = false;
        return false;
    }

    private static bool HasRaiseStatus(in CombatFrame frame, ulong targetId) =>
        FrameworkRaiseDecision.HasPendingRaiseStatus(in frame, targetId);
}
