using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

internal sealed partial class BlackMageTracker
{
    private const long AcceptedCandidateGraceMs = 1_500L;
    private const long AcceptedCandidateStaleMs = 6_000L;

    /// <summary>
    /// 在决策提交后记录瞬发冰相/切相法术的待生效窗口。
    /// 星灵移位与一次性魔纹/回跳/搬圈请求不在 resolver 内提前写状态或清除，改由后续观测（冷却启动、执行历史、
    /// 量谱翻转）建立/释放，未受理或拒绝时不留下错误待确认状态。
    /// </summary>
    public void TrackPostDecision(ICombatFrame frame, in ResolverResult result, string? matchedRuleId = null)
    {
        var nowMs = frame.Header.SampledAtMs;
        if (result.Outcome != ResolverOutcome.Execute)
            return;

        var key = result.Intent.ActionKey;
        if (key == LeyLines.Key || key == Retrace.Key || key == BetweenTheLines.Key)
            return;

        var gauge = frame.JobGauge?.BlackMage;

        // 星灵移位进冰：resolver 只登记待观测意图，下一帧观测到受理后的冷却启动才建立临星灵进冰宽限。
        if (key == Transpose.Key
            && matchedRuleId == BlackMageOgcdRules.TransposeStarSpiritRuleId
            && gauge is { InAstralFire: true })
        {
            _starSpiritEntryArmedUntilMs = nowMs + BlackMageTrackerSnapshot.TransposeEffectGraceMs;
            return;
        }

        // 其余星灵移位：仅由受理后观测到的冷却/量谱证据建立宽限，见 IsTransposeEffectPending。
        if (key == Transpose.Key)
            return;

        if (gauge is not { } g)
            return;

        var instantReady = HasOwnedStatus(frame, SwiftcastStatus) || HasOwnedStatus(frame, TriplecastStatus);
        var firestarter = HasOwnedStatus(frame, FirestarterStatus);
        var mp = frame.Player.CurrentMp ?? 0;

        if (key == UmbralSoul.Key)
        {
            if (g.InUmbralIce && mp < MaxMp)
                SetPendingIceMpGain(nowMs, UmbralSoul.CanonicalId, UmbralSoul.Key, g.UmbralIceStacks, mp);
            return;
        }

        if (key == Paradox.Key)
        {
            if (g.InAstralFire && g.AstralFireStacks < ElementStackCap && !firestarter)
                _firestarterPendingUntilMs = nowMs + BlackMageTrackerSnapshot.FirestarterPendingGraceMs;
            return;
        }

        var isSpellInstant = instantReady
            || (key == FireIII.Key && firestarter);
        if (!isSpellInstant)
            return;

        if ((key == BlizzardIV.Key || key == Freeze.Key) && g.InUmbralIce)
        {
            var entry = key == BlizzardIV.Key ? BlizzardIV : Freeze;
            SetIceHeartAndMpPending(nowMs, entry.CanonicalId, entry.Key, g.UmbralHearts, mp);
        }
        else if ((key == Blizzard.Key || key == BlizzardII.Key || key == HighBlizzardII.Key) && g.InUmbralIce && mp < MaxMp)
        {
            var entry = key == Blizzard.Key ? Blizzard : key == BlizzardII.Key ? BlizzardII : HighBlizzardII;
            SetPendingIceMpGain(nowMs, entry.CanonicalId, entry.Key, g.UmbralIceStacks, mp);
        }
        else if ((key == BlizzardIII.Key || key == HighBlizzardII.Key) && g.InAstralFire)
        {
            var entry = key == BlizzardIII.Key ? BlizzardIII : HighBlizzardII;
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, entry.CanonicalId, entry.Key);
        }
        else if ((key == FireIII.Key || key == HighFireII.Key) && g.InUmbralIce)
        {
            var entry = key == FireIII.Key ? FireIII : HighFireII;
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, entry.CanonicalId, entry.Key);
        }
    }

    /// <summary>v3 受理通知记录：仅保存获选候选已被游戏受理的事实（含替换后的实际动作/目标与是否瞬发），不在此写效果窗口或承诺。</summary>
    public void RecordWindowCandidateAccepted(in AcceptedCandidate accepted, ActionCatalogKey actualKey, bool wasInstant)
    {
        _acceptedCandidateAttemptId = accepted.AttemptId;
        _acceptedCandidateSubmittedAtMs = accepted.SubmittedAtMs;
        _acceptedCandidateLocalId = accepted.LocalId;
        _acceptedCandidateActualId = accepted.ActualId;
        _acceptedCandidateActionKey = actualKey;
        _acceptedCandidateWasInstant = wasInstant;
        _acceptedCandidateEffectApplied = false;
    }

    private void ClearAcceptedCandidate()
    {
        _acceptedCandidateAttemptId = default;
        _acceptedCandidateSubmittedAtMs = long.MinValue;
        _acceptedCandidateLocalId = 0;
        _acceptedCandidateActualId = 0;
        _acceptedCandidateActionKey = default;
        _acceptedCandidateWasInstant = false;
        _acceptedCandidateEffectApplied = false;
    }

    /// <summary>
    /// 受理与效果分离：受理通知只记录事实；本帧按执行历史确认受理（Submitted/Confirmed）后才建立一次待生效窗口，
    /// Rejected/TimedOut/Cancelled 或长期无确认则清理该受理记录及对应待生效状态。
    /// </summary>
    private void ReconcileAcceptedCandidate(ICombatFrame frame, long nowMs, bool inUi, bool inAf, byte uiStacks, uint mp, byte uh)
    {
        if (_acceptedCandidateSubmittedAtMs == long.MinValue)
            return;

        var failed = false;
        var confirmed = false;
        var submitted = false;
        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.ActorObjectId != frame.Player.ObjectId)
                continue;
            var sameAttempt = (_acceptedCandidateAttemptId.Epoch != 0 || _acceptedCandidateAttemptId.Sequence != 0)
                && entry.AttemptId == _acceptedCandidateAttemptId;
            var sameAction = !sameAttempt
                && _acceptedCandidateActualId != 0
                && entry.ActualId == _acceptedCandidateActualId
                && entry.ActionKey == _acceptedCandidateActionKey
                && entry.OccurredAtMs >= _acceptedCandidateSubmittedAtMs
                && entry.OccurredAtMs <= nowMs + 1;
            if (!sameAttempt && !sameAction)
                continue;
            switch (entry.State)
            {
                case ExecutionHistoryState.Submitted:
                    submitted = true;
                    break;
                case ExecutionHistoryState.Confirmed:
                    submitted = true;
                    confirmed = true;
                    break;
                case ExecutionHistoryState.Rejected:
                case ExecutionHistoryState.TimedOut:
                case ExecutionHistoryState.Cancelled:
                    failed = true;
                    break;
            }
        }

        if (failed)
        {
            ClearAcceptedCandidatePendingEffect();
            ClearAcceptedCandidate();
            return;
        }

        if (confirmed)
        {
            // 执行历史已确认动作发生：受理记录退出；待生效窗口仍由量谱/状态实测与既有超时清理，避免量谱滞后时重复施放。
            ClearAcceptedCandidate();
            return;
        }

        if (_acceptedCandidateEffectApplied && IsAcceptedCandidateEffectObserved(inUi, inAf, mp, uh))
        {
            // 量谱/状态实测已观测到对应切态/回蓝/灵极心变化（效果确认）：清理待生效窗口与受理记录。
            ClearAcceptedCandidatePendingEffect();
            ClearAcceptedCandidate();
            return;
        }

        if (!submitted)
        {
            if (nowMs - _acceptedCandidateSubmittedAtMs > AcceptedCandidateGraceMs)
            {
                ClearAcceptedCandidatePendingEffect();
                ClearAcceptedCandidate();
            }
            return;
        }

        if (!_acceptedCandidateEffectApplied)
        {
            _acceptedCandidateEffectApplied = true;
            ApplyAcceptedCandidatePendingEffect(frame, nowMs, inUi, inAf, uiStacks, mp, uh);
        }
        else if (nowMs - _acceptedCandidateSubmittedAtMs > AcceptedCandidateStaleMs)
        {
            // 长期只有 Submitted 无确认：按超时回滚待生效状态，避免陈旧受理记录继续压制正常决策。
            ClearAcceptedCandidatePendingEffect();
            ClearAcceptedCandidate();
        }
    }

    /// <summary>受理后建立的待生效窗口是否已由量谱/状态实测确认（证据仅取对应状态变化，不凭请求凭据）。</summary>
    private bool IsAcceptedCandidateEffectObserved(bool inUi, bool inAf, uint mp, byte uh)
    {
        var actionId = _acceptedCandidateActualId;
        if (actionId == 0)
            return false;
        if (_elementTransitionActionId == actionId)
        {
            return _elementTransition switch
            {
                BlackMageElementTransition.ToUmbralIce => inUi,
                BlackMageElementTransition.ToAstralFire => inAf,
                _ => false,
            };
        }
        if (_pendingIceMpActionId == actionId)
            return !inUi || mp > _pendingIceMpBaseline || mp >= MaxMp;
        if (_icePendingActionId == actionId)
            return !inUi || (uh >= UmbralHeartCap && mp >= 9_000);
        return false;
    }

    /// <summary>为已受理的瞬发候选建立待生效窗口（与 resolver 路径 TrackPostDecision 的瞬发分支同口径）；硬读条不在此建立。</summary>
    private void ApplyAcceptedCandidatePendingEffect(ICombatFrame frame, long nowMs, bool inUi, bool inAf, byte uiStacks, uint mp, byte uh)
    {
        var actionId = _acceptedCandidateActualId;
        var key = _acceptedCandidateActionKey;
        if (actionId == 0 || key == default)
            return;
        if (actionId == UmbralSoul.CanonicalId)
        {
            if (inUi && mp < MaxMp)
                SetPendingIceMpGain(nowMs, actionId, key, uiStacks, mp);
            return;
        }
        if (actionId == Paradox.CanonicalId)
        {
            if (inAf && !HasOwnedStatus(frame, FirestarterStatus)
                && frame.JobGauge?.BlackMage is { AstralFireStacks: < ElementStackCap })
            {
                _firestarterPendingUntilMs = nowMs + BlackMageTrackerSnapshot.FirestarterPendingGraceMs;
            }
            return;
        }
        if (!_acceptedCandidateWasInstant)
            return;
        if ((actionId == BlizzardIV.CanonicalId || actionId == Freeze.CanonicalId) && inUi)
            SetIceHeartAndMpPending(nowMs, actionId, key, uh, mp);
        else if ((actionId == Blizzard.CanonicalId || actionId == BlizzardII.CanonicalId || actionId == HighBlizzardII.CanonicalId) && inUi && mp < MaxMp)
            SetPendingIceMpGain(nowMs, actionId, key, uiStacks, mp);
        else if ((actionId == BlizzardIII.CanonicalId || actionId == HighBlizzardII.CanonicalId) && inAf)
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, actionId, key);
        else if ((actionId == FireIII.CanonicalId || actionId == HighFireII.CanonicalId) && inUi)
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, actionId, key);
    }

    /// <summary>拒绝/超时/回滚时仅清理与该受理实际动作绑定的待生效窗口，不误伤其它动作的既有观测状态。</summary>
    private void ClearAcceptedCandidatePendingEffect()
    {
        var actionId = _acceptedCandidateActualId;
        if (actionId == 0)
            return;
        if (_elementTransitionActionId == actionId)
            ClearElementTransition();
        if (_icePendingActionId == actionId)
            ClearIceHeartAndMpPending();
        if (_pendingIceMpActionId == actionId)
            ClearPendingIceMpGain();
        if (actionId == Paradox.CanonicalId)
            _firestarterPendingUntilMs = long.MinValue;
    }

    /// <summary>
    /// 一次性魔纹/回跳/搬圈请求仅在窗口过期或观测到已受理的活跃执行记录后才释放；未被受理（拒绝/超时/取消）时保留请求。
    /// </summary>
    private void ObserveRequestCompletions(ICombatFrame frame, long nowMs)
    {
        const long observedUseWindowMs = 500;
        if (_requestLeyLinesUntilMs != long.MinValue
            && (nowMs > _requestLeyLinesUntilMs
                || FrameQuery.RecentlyUsedAction(frame, LeyLines.Key, observedUseWindowMs)))
        {
            _requestLeyLinesUntilMs = long.MinValue;
            _requestLeyLinesForceOverHold = false;
        }
        if (_requestRetraceUntilMs != long.MinValue
            && (nowMs > _requestRetraceUntilMs
                || FrameQuery.RecentlyUsedAction(frame, Retrace.Key, observedUseWindowMs)))
        {
            _requestRetraceUntilMs = long.MinValue;
        }
        if (_requestBtlUntilMs != long.MinValue
            && (nowMs > _requestBtlUntilMs
                || FrameQuery.RecentlyUsedAction(frame, BetweenTheLines.Key, observedUseWindowMs)))
        {
            _requestBtlUntilMs = long.MinValue;
        }
    }

    /// <summary>消费上帧星灵移位进冰的待观测意图；只有本帧观测到 Transpose 冷却启动（受理证据）才建立进冰宽限。</summary>
    private void ObserveArmedStarSpiritEntry(ICombatFrame frame, long nowMs)
    {
        if (_starSpiritEntryArmedUntilMs == long.MinValue)
            return;

        var armed = nowMs <= _starSpiritEntryArmedUntilMs;
        _starSpiritEntryArmedUntilMs = long.MinValue;
        if (!armed || !HasRecentTransposeCooldown(frame))
            return;

        _starSpiritEntryUntilMs = nowMs + BlackMageTrackerSnapshot.StarSpiritEntryGraceMs;
        SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, Transpose.CanonicalId, Transpose.Key);
    }

    private static bool HasRecentTransposeCooldown(ICombatFrame frame) =>
        FrameQuery.Action(frame, Transpose.Key) is { ResolvedId: { } resolvedId, CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } transpose
        && resolvedId == Transpose.CanonicalId
        && transpose.CooldownDurationMs - transpose.CooldownRemainingMs <= BlackMageTrackerSnapshot.TransposeEffectGraceMs;

    private void ObserveCompletedEvents(
        ICombatFrame frame,
        long nowMs,
        bool inUi,
        bool inAf,
        byte uiStacks,
        uint mp,
        byte uh)
    {
        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if ((e.Kind != CombatEventKind.ActionEffect && e.Kind != CombatEventKind.CastFinished)
                || e.ErrorCode != ErrorCode.None
                || e.ActorObjectId != playerId)
            {
                continue;
            }

            if (HasCastCancelledEvent(frame, e.ActionId))
                continue;

            var key = KeyForActionId(e.ActionId);
            if (key == default || IsLatestActionFailed(frame, key, e.ActionId))
                continue;

            ApplyCompletedCast(
                frame,
                e.ActionId,
                key,
                inUi,
                inAf,
                startedInUi: inUi,
                startedInAf: inAf,
                uiStacks,
                _pendingIceMpActionId == e.ActionId && nowMs <= _pendingIceMpGainUntilMs ? _pendingIceMpBaseline : mp,
                mp,
                uh);
        }
    }

    private void ObserveInstantExecutionHistory(
        ICombatFrame frame,
        long nowMs,
        bool inUi,
        bool inAf,
        byte uiStacks,
        uint mp,
        byte uh,
        bool currentInstantReady,
        bool currentFirestarter)
    {
        if (frame.Player.IsCasting == true || _lastCastActionId is not null)
            return;

        var sinceMs = nowMs - IcePendingGraceMs;
        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.Sequence <= _handledInstantSequence
                || entry.OccurredAtMs < sinceMs
                || entry.ActorObjectId != frame.Player.ObjectId
                || entry.State is not (ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed))
            {
                continue;
            }

            if (IsLatestActionFailed(frame, entry.ActionKey, entry.ActualId)
                || HasCastCancelledEvent(frame, entry.ActualId))
            {
                _handledInstantSequence = Math.Max(_handledInstantSequence, entry.Sequence);
                continue;
            }

            var key = OpenerAndManualRecoveryPolicy.IsManual(in entry) && entry.ActualId != 0
                ? KeyForActionId(entry.ActualId)
                : entry.ActionKey;
            var isUmbralSoul = key == UmbralSoul.Key;
            var isParadox = key == Paradox.Key;
            var isInstant = isUmbralSoul
                || isParadox
                || currentInstantReady
                || _lastInstantReady
                || (key == FireIII.Key && (currentFirestarter || _lastFirestarter));
            if (!isInstant)
                continue;

            var actionId = entry.ActualId != 0 ? entry.ActualId : CanonicalIdForKey(key);
            if (actionId == 0)
                continue;

            _handledInstantSequence = Math.Max(_handledInstantSequence, entry.Sequence);
            ApplyCompletedCast(
                frame,
                actionId,
                key,
                inUi,
                inAf,
                startedInUi: inUi,
                startedInAf: inAf,
                uiStacks,
                mp,
                mp,
                uh);
        }
    }

    private void ApplyCompletedCast(
        ICombatFrame frame,
        uint actionId,
        ActionCatalogKey key,
        bool inUi,
        bool inAf,
        bool startedInUi,
        bool startedInAf,
        byte uiStacks,
        uint baselineMp,
        uint currentMp,
        byte currentUh)
    {
        var nowMs = frame.Header.SampledAtMs;
        if ((actionId == BlizzardIV.CanonicalId || actionId == Freeze.CanonicalId) && inUi)
        {
            SetIceHeartAndMpPending(nowMs, actionId, key, currentUh, currentMp);
        }
        else if ((actionId == Blizzard.CanonicalId
                || actionId == BlizzardII.CanonicalId
                || actionId == HighBlizzardII.CanonicalId
                || actionId == UmbralSoul.CanonicalId)
            && inUi
            && (startedInUi || actionId == UmbralSoul.CanonicalId)
            && currentMp < MaxMp)
        {
            SetPendingIceMpGain(nowMs, actionId, key, uiStacks, baselineMp);
        }

        // Below Aspect Mastery III, Blizzard II ends in neutral. The pending state clears as soon as fire drops.
        if (inAf && startedInAf
            && (actionId == BlizzardIII.CanonicalId || actionId == HighBlizzardII.CanonicalId
                || (actionId == BlizzardII.CanonicalId && RoutineGuard.EffectiveLevel(frame) is >= FireIILevel and < BlizzardIIILevel)))
        {
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, actionId, key);
        }
        else if ((actionId == FireIII.CanonicalId || actionId == HighFireII.CanonicalId) && inUi && startedInUi)
        {
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, actionId, key);
        }
        else if (actionId == Paradox.CanonicalId
            && inAf
            && startedInAf
            && frame.JobGauge?.BlackMage is { AstralFireStacks: < ElementStackCap }
            && !HasOwnedStatus(frame, FirestarterStatus))
        {
            _firestarterPendingUntilMs = nowMs + BlackMageTrackerSnapshot.FirestarterPendingGraceMs;
        }
    }

    private void SetIceHeartAndMpPending(long nowMs, uint actionId, ActionCatalogKey key, byte currentUh, uint currentMp)
    {
        _iceMpRestorePendingUntilMs = currentMp < 9_000 ? nowMs + IcePendingGraceMs : long.MinValue;
        _iceHeartsPendingUntilMs = currentUh < UmbralHeartCap ? nowMs + IcePendingGraceMs : long.MinValue;
        _icePendingActionId = actionId;
        _icePendingActionKey = key;
    }

    private void SetPendingIceMpGain(long nowMs, uint actionId, ActionCatalogKey key, byte uiStacks, uint baselineMp)
    {
        var gain = (uint)MpForUmbralIce(uiStacks);
        if (gain == 0 || baselineMp >= MaxMp)
            return;

        _pendingIceMpGainUntilMs = nowMs + IcePendingGraceMs;
        _pendingIceMpGainAmount = gain;
        _pendingIceMpBaseline = baselineMp;
        _pendingIceMpActionId = actionId;
        _pendingIceMpActionKey = key;
    }

    private void SetElementTransition(long nowMs, BlackMageElementTransition target, uint actionId, ActionCatalogKey key)
    {
        _elementTransition = target;
        _elementTransitionUntilMs = nowMs + ElementTransitionGraceMs;
        _elementTransitionActionId = actionId;
        _elementTransitionActionKey = key;
    }

    private void ClearIceHeartAndMpPending()
    {
        _iceMpRestorePendingUntilMs = long.MinValue;
        _iceHeartsPendingUntilMs = long.MinValue;
        _icePendingActionId = 0;
        _icePendingActionKey = default;
    }

    private void ClearPendingIceMpGain()
    {
        _pendingIceMpGainUntilMs = long.MinValue;
        _pendingIceMpGainAmount = 0;
        _pendingIceMpBaseline = 0;
        _pendingIceMpActionId = 0;
        _pendingIceMpActionKey = default;
    }

    private void ClearElementTransition()
    {
        _elementTransition = BlackMageElementTransition.None;
        _elementTransitionUntilMs = long.MinValue;
        _elementTransitionActionId = 0;
        _elementTransitionActionKey = default;
    }

    private static bool HasOwnedStatus(ICombatFrame frame, uint statusId)
    {
        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == playerId
                && status.SourceObjectId == playerId
                && status.StatusId == statusId
                && FrameQuery.IsStatusActive(in status))
            {
                return true;
            }
        }

        return false;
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

    private static bool IsLatestActionFailed(ICombatFrame frame, ActionCatalogKey key, uint actionId)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - FailureLookupWindowMs;
        var found = false;
        ExecutionHistoryEntry latest = default;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs)
                continue;
            var matched = key != default && entry.ActionKey == key
                || (actionId != 0 && entry.ActualId == actionId && (key == default || OpenerAndManualRecoveryPolicy.IsManual(in entry)));
            if (!matched)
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

    internal static ActionCatalogKey KeyForActionId(uint actionId)
    {
        if (actionId == BlizzardIV.CanonicalId) return BlizzardIV.Key;
        if (actionId == Freeze.CanonicalId) return Freeze.Key;
        if (actionId == Blizzard.CanonicalId) return Blizzard.Key;
        if (actionId == BlizzardII.CanonicalId) return BlizzardII.Key;
        if (actionId == HighBlizzardII.CanonicalId) return HighBlizzardII.Key;
        if (actionId == UmbralSoul.CanonicalId) return UmbralSoul.Key;
        if (actionId == BlizzardIII.CanonicalId) return BlizzardIII.Key;
        if (actionId == FireIII.CanonicalId) return FireIII.Key;
        if (actionId == HighFireII.CanonicalId) return HighFireII.Key;
        if (actionId == Paradox.CanonicalId) return Paradox.Key;
        return default;
    }

    private void ObserveRepeatedHardcastCancels(ICombatFrame frame, long nowMs, bool inCombat)
    {
        if (!inCombat || frame.Player.IsDead == true)
        {
            ResetHardcastCancelReflex();
            return;
        }

        if (_lastEventCancelMs != long.MinValue && nowMs - _lastEventCancelMs > 2_500L)
        {
            _consecutiveEventCancels = 0;
            _lastEventCancelMs = long.MinValue;
        }
        if (_lastHistoryCancelMs != long.MinValue && nowMs - _lastHistoryCancelMs > 2_500L)
        {
            _consecutiveHistoryCancels = 0;
            _lastHistoryCancelMs = long.MinValue;
        }

        var playerId = frame.Player.ObjectId;

        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.ActorObjectId != playerId)
                continue;

            if (e.Kind == CombatEventKind.CastCancelled
                && (e.ActionId == 0 || IsHardcastCancelTrackedActionId(e.ActionId)))
            {
                if (e.SourceSequence != 0 && e.SourceSequence <= _lastCancelEventSequence)
                    continue;
                if (e.SourceSequence == 0 && _lastEventCancelMs == nowMs)
                    continue;
                if (e.SourceSequence != 0)
                    _lastCancelEventSequence = e.SourceSequence;
                RecordEventHardcastCancel(nowMs);
            }
            else if ((e.Kind == CombatEventKind.ActionEffect || e.Kind == CombatEventKind.CastFinished)
                && e.ErrorCode == ErrorCode.None
                && IsBlmGcdSpellActionId(e.ActionId))
            {
                ResetHardcastCancelReflex();
            }
        }

        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = nowMs - 2_500L;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.Sequence <= _handledCancelHistorySequence
                || entry.OccurredAtMs < sinceMs
                || entry.ActorObjectId != playerId)
            {
                continue;
            }

            if (entry.State == ExecutionHistoryState.Cancelled && IsHardcastCancelTrackedKey(entry.ActionKey))
            {
                _handledCancelHistorySequence = entry.Sequence;
                RecordHistoryHardcastCancel(nowMs);
            }
            else if (entry.State == ExecutionHistoryState.Confirmed)
            {
                _handledCancelHistorySequence = entry.Sequence;
                if (IsBlmGcdSpellKey(entry.ActionKey))
                    ResetHardcastCancelReflex();
            }
        }
    }

    private void RecordEventHardcastCancel(long nowMs)
    {
        if (_lastEventCancelMs != long.MinValue && nowMs - _lastEventCancelMs <= 2_000L)
            _consecutiveEventCancels++;
        else
            _consecutiveEventCancels = 1;
        _lastEventCancelMs = nowMs;
        if (_consecutiveEventCancels >= 2)
            _hardcastCancelReflexUntilMs = nowMs + 1_500L;
    }

    private void RecordHistoryHardcastCancel(long nowMs)
    {
        if (_lastHistoryCancelMs != long.MinValue && nowMs - _lastHistoryCancelMs <= 2_000L)
            _consecutiveHistoryCancels++;
        else
            _consecutiveHistoryCancels = 1;
        _lastHistoryCancelMs = nowMs;
        if (_consecutiveHistoryCancels >= 2)
            _hardcastCancelReflexUntilMs = nowMs + 1_500L;
    }

    private void ResetHardcastCancelReflex()
    {
        _consecutiveEventCancels = 0;
        _lastEventCancelMs = long.MinValue;
        _consecutiveHistoryCancels = 0;
        _lastHistoryCancelMs = long.MinValue;
        _hardcastCancelReflexUntilMs = long.MinValue;
    }

    private static bool IsHardcastCancelTrackedKey(ActionCatalogKey key) =>
        key == FireIV.Key
        || key == FlareStar.Key
        || key == Flare.Key
        || key == BlizzardIII.Key
        || key == BlizzardIV.Key
        || key == FireIII.Key
        || key == Fire.Key
        || key == Blizzard.Key
        || key == FireII.Key
        || key == HighFireII.Key
        || key == BlizzardII.Key
        || key == HighBlizzardII.Key
        || key == Freeze.Key;

    private static bool IsBlmGcdSpellKey(ActionCatalogKey key) =>
        IsHardcastCancelTrackedKey(key)
        || key == Xenoglossy.Key
        || key == Foul.Key
        || key == Paradox.Key
        || key == Despair.Key
        || key == HighThunder.Key
        || key == HighThunderII.Key
        || key == ThunderIII.Key
        || key == ThunderIV.Key
        || key == Thunder.Key
        || key == ThunderII.Key
        || key == UmbralSoul.Key
        || key == Scathe.Key;

    private static bool IsHardcastCancelTrackedActionId(uint actionId) =>
        actionId == FireIV.CanonicalId
        || actionId == FlareStar.CanonicalId
        || actionId == Flare.CanonicalId
        || actionId == BlizzardIII.CanonicalId
        || actionId == BlizzardIV.CanonicalId
        || actionId == FireIII.CanonicalId
        || actionId == Fire.CanonicalId
        || actionId == Blizzard.CanonicalId
        || actionId == FireII.CanonicalId
        || actionId == HighFireII.CanonicalId
        || actionId == BlizzardII.CanonicalId
        || actionId == HighBlizzardII.CanonicalId
        || actionId == Freeze.CanonicalId;

    private static bool IsBlmGcdSpellActionId(uint actionId) =>
        IsHardcastCancelTrackedActionId(actionId)
        || actionId == Xenoglossy.CanonicalId
        || actionId == Foul.CanonicalId
        || actionId == Paradox.CanonicalId
        || actionId == Despair.CanonicalId
        || actionId == HighThunder.CanonicalId
        || actionId == HighThunderII.CanonicalId
        || actionId == ThunderIII.CanonicalId
        || actionId == ThunderIV.CanonicalId
        || actionId == Thunder.CanonicalId
        || actionId == ThunderII.CanonicalId
        || actionId == UmbralSoul.CanonicalId
        || actionId == Scathe.CanonicalId;

    private static uint CanonicalIdForKey(ActionCatalogKey key)
    {
        if (key == BlizzardIV.Key) return BlizzardIV.CanonicalId;
        if (key == Freeze.Key) return Freeze.CanonicalId;
        if (key == Blizzard.Key) return Blizzard.CanonicalId;
        if (key == BlizzardII.Key) return BlizzardII.CanonicalId;
        if (key == HighBlizzardII.Key) return HighBlizzardII.CanonicalId;
        if (key == UmbralSoul.Key) return UmbralSoul.CanonicalId;
        if (key == BlizzardIII.Key) return BlizzardIII.CanonicalId;
        if (key == FireIII.Key) return FireIII.CanonicalId;
        if (key == HighFireII.Key) return HighFireII.CanonicalId;
        if (key == Paradox.Key) return Paradox.CanonicalId;
        return 0;
    }
}
