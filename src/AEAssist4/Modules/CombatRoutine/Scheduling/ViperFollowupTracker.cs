using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Viper;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine;

/// <summary>追踪启用必插追击护栏职业（蝰蛇剑士）的蛇尾/祖灵追击与双毒状态，评估位移技之前需要预留的必插能力技数量。</summary>
internal sealed class ViperFollowupTracker
{
    private long _lastObservedGcdEpoch = -1;
    private ulong _lastObservedGcdActorId;
    private uint _lastObservedGcdActionId;
    private long _lastObservedGcdEffectiveAtMs = long.MinValue;
    private long _lastObservedGcdCycle = -1;
    private long _lastObservedFollowupEpoch = -1;
    private ulong _lastObservedFollowupActorId;
    private long _lastObservedFollowupEffectiveAtMs = long.MinValue;
    private long _lastObservedFollowupCycle = -1;

    /// <summary>判断该职业是否通过 <see cref="JobCombatGuardrails.HasMandatoryFollowupOgcdGuard"/> 启用必插追击护栏。</summary>
    public static bool IsEnabledForJob(JobId? jobId) =>
        jobId is { } id && JobCatalog.For(id)?.Guardrails.HasMandatoryFollowupOgcdGuard == true;

    /// <summary>清空已观测到的战技与追击记录。</summary>
    public void Reset()
    {
        _lastObservedGcdEpoch = -1;
        _lastObservedGcdActorId = 0UL;
        _lastObservedGcdActionId = 0u;
        _lastObservedGcdEffectiveAtMs = long.MinValue;
        _lastObservedGcdCycle = -1;
        _lastObservedFollowupEpoch = -1;
        _lastObservedFollowupActorId = 0UL;
        _lastObservedFollowupEffectiveAtMs = long.MinValue;
        _lastObservedFollowupCycle = -1;
    }

    /// <summary>扫描当前帧动作生效事件，更新本地玩家的战技与追击确认时间戳。</summary>
    public void ObserveActionEffects(in CombatFrame frame, in ExecutionHostState hostState, long epoch)
    {
        if (!IsEnabledForJob(frame.Player.JobId) || frame.Player.ObjectId == 0UL)
            return;

        var playerId = frame.Player.ObjectId;
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var evt = ref events[i];
            if (evt.Kind != CombatEventKind.ActionEffect
                || evt.ErrorCode != ContractErrorCode.None
                || evt.ActorObjectId != playerId)
            {
                continue;
            }

            var effectiveAtMs = evt.ObservedAtMs > 0L ? evt.ObservedAtMs : frame.Header.SampledAtMs;
            if (IsViperGcdAction(evt.ActionId))
            {
                if (_lastObservedGcdEpoch != epoch
                    || _lastObservedGcdActorId != playerId
                    || effectiveAtMs >= _lastObservedGcdEffectiveAtMs)
                {
                    _lastObservedGcdEpoch = epoch;
                    _lastObservedGcdActorId = playerId;
                    _lastObservedGcdActionId = evt.ActionId;
                    _lastObservedGcdEffectiveAtMs = effectiveAtMs;
                    _lastObservedGcdCycle = hostState.GcdCycle;
                }
            }
            else if (IsViperSerpentFollowupAction(evt.ActionId))
            {
                if (_lastObservedFollowupEpoch != epoch
                    || _lastObservedFollowupActorId != playerId
                    || effectiveAtMs >= _lastObservedFollowupEffectiveAtMs)
                {
                    _lastObservedFollowupEpoch = epoch;
                    _lastObservedFollowupActorId = playerId;
                    _lastObservedFollowupEffectiveAtMs = effectiveAtMs;
                    _lastObservedFollowupCycle = hostState.GcdCycle;
                }
            }
        }
    }

    /// <summary>计算当前 GCD 周期内仍需预留给蛇尾/祖灵追击与双毒连击的能力技插槽数量。</summary>
    public int CountPendingFollowupsForMobility(
        uint mobilityActionId,
        in CombatFrame frame,
        in ExecutionHostState state,
        in ExecutionWindow lastWindow,
        AttemptLedger attempts,
        long epoch,
        long actionQueueWindowMs)
    {
        if (!IsEnabledForJob(frame.Player.JobId) || mobilityActionId != ViperActions.Slither.CanonicalId)
            return 0;

        return CountPendingFollowups(in frame, in state, in lastWindow, attempts, epoch, actionQueueWindowMs);
    }

    private int CountPendingFollowups(
        in CombatFrame frame,
        in ExecutionHostState state,
        in ExecutionWindow lastWindow,
        AttemptLedger attempts,
        long epoch,
        long actionQueueWindowMs)
    {
        var level = JobMobilityProfile.EffectivePlayerLevel(in frame, ViperJobFacts.MaxLevel);
        var pending = 0;
        var lastGcdId = 0u;
        var lastGcdMatchesCurrentCycle = false;
        var serpentFollowupConfirmed = false;
        var gcdElapsedMs = MathF.Max(0f, state.GcdDurationMs - state.GcdRemainingMs);
        var currentGcdStartedAtMs = state.NowMs - (long)gcdElapsedMs;
        var minSubmitMsForCurrentGcd = currentGcdStartedAtMs - actionQueueWindowMs - 250L;
        var playerId = frame.Player.ObjectId;

        var hasObservedGcd = _lastObservedGcdEpoch == epoch && _lastObservedGcdActorId == playerId;
        if (hasObservedGcd
            && MatchesCurrentGcdCycleByEffectiveTime(
                _lastObservedGcdEffectiveAtMs,
                _lastObservedGcdCycle,
                lastWindow.GcdCycle,
                currentGcdStartedAtMs,
                state.NowMs))
        {
            lastGcdId = _lastObservedGcdActionId;
            lastGcdMatchesCurrentCycle = true;
        }

        var hasObservedFollowup = _lastObservedFollowupEpoch == epoch && _lastObservedFollowupActorId == playerId;
        if (hasObservedFollowup
            && _lastObservedFollowupCycle == lastWindow.GcdCycle
            && (state.NowMs - _lastObservedFollowupEffectiveAtMs) is >= 0L and <= 4_000L
            && _lastObservedFollowupEffectiveAtMs >= currentGcdStartedAtMs - 100L
            && (!hasObservedGcd || _lastObservedFollowupEffectiveAtMs >= _lastObservedGcdEffectiveAtMs))
        {
            serpentFollowupConfirmed = true;
        }

        var checkedLatestGcdAttempt = lastGcdMatchesCurrentCycle;
        var attemptList = attempts.Attempts;
        for (var i = attemptList.Count - 1; i >= 0; i--)
        {
            var attempt = attemptList[i];
            if (attempt.Id.Epoch != epoch || attempt.ActorId != playerId)
                continue;
            if (!serpentFollowupConfirmed
                && attempt.State == ActionAttemptState.Confirmed
                && attempt.GcdCycle == lastWindow.GcdCycle
                && IsViperSerpentFollowupAction(attempt.ActualId))
            {
                serpentFollowupConfirmed = true;
                if (checkedLatestGcdAttempt)
                    break;
                continue;
            }
            if (!checkedLatestGcdAttempt
                && attempt.ActionKind == ActionKind.Gcd
                && attempt.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted)
            {
                checkedLatestGcdAttempt = true;
                var matchesCycle = false;
                if (attempt.State == ActionAttemptState.Confirmed
                    && attempts.TryGetConfirmedEffectiveAtMs(attempt.Id, out var confirmedAtMs))
                {
                    var ageMs = state.NowMs - confirmedAtMs;
                    matchesCycle = attempt.GcdCycle >= lastWindow.GcdCycle - 1
                        && ageMs is >= 0L and <= 4_000L
                        && confirmedAtMs >= currentGcdStartedAtMs - 350L;
                }
                else if (attempt.IsLocallyDispatched)
                {
                    var ageMs = state.NowMs - attempt.LocallyDispatchedAtMs;
                    matchesCycle = attempt.GcdCycle >= lastWindow.GcdCycle - 1
                        && ageMs is >= 0L and <= 4_000L
                        && attempt.LocallyDispatchedAtMs >= currentGcdStartedAtMs - 350L;
                }
                else
                {
                    var elapsedSinceSubmitMs = state.NowMs - attempt.SubmittedAtMs;
                    matchesCycle = attempt.GcdCycle >= lastWindow.GcdCycle - 1
                        && elapsedSinceSubmitMs is >= 0L and <= 4_000L
                        && attempt.SubmittedAtMs >= minSubmitMsForCurrentGcd;
                }

                if (matchesCycle)
                {
                    lastGcdId = attempt.ActualId;
                    lastGcdMatchesCurrentCycle = true;
                }
                if (serpentFollowupConfirmed)
                    break;
            }
        }

        if (frame.JobGauge?.Viper is { } gauge)
        {
            // Only skip tribute inference when we have a reliable current-cycle record of a non-Legacy ranged GCD.
            // Stale automated GCDs (e.g. Reawaken before a manual Generation press) must keep tribute protection active.
            var provenNonLegacyCurrentGcd = lastGcdMatchesCurrentCycle && IsViperReawakenNonLegacyGcd(lastGcdId);
            var inferLegacyFromTribute = !serpentFollowupConfirmed
                && !provenNonLegacyCurrentGcd
                && level >= ViperJobFacts.LegacyLevel
                && gauge.AnguineTribute is > 0 and < ViperJobFacts.AnguineTributeCap
                && FrameQuery.HasPlayerStatus(in frame, ViperJobFacts.ReawakenedStatus);
            var inferFinisherFollowup = !serpentFollowupConfirmed
                && lastGcdMatchesCurrentCycle
                && ((level >= ViperJobFacts.DeathRattleLevel && IsViperSingleFinisherGcd(lastGcdId))
                    || (level >= ViperJobFacts.LastLashLevel && !frame.AoeDisabled && IsViperAoeFinisherGcd(lastGcdId)));
            var serpentReady = (level >= ViperJobFacts.DeathRattleLevel && IsViperFollowupReady(in frame, ViperActions.DeathRattle))
                || (level >= ViperJobFacts.LastLashLevel && !frame.AoeDisabled && IsViperFollowupReady(in frame, ViperActions.LastLash))
                || (level >= ViperJobFacts.LegacyLevel && (IsViperFollowupReady(in frame, ViperActions.FirstLegacy)
                    || IsViperFollowupReady(in frame, ViperActions.SecondLegacy)
                    || IsViperFollowupReady(in frame, ViperActions.ThirdLegacy)
                    || IsViperFollowupReady(in frame, ViperActions.FourthLegacy)));
            // Tribute drops before Legacy is reported. Full tribute is the Reawaken opener.
            if (gauge.SerpentCombo != ViperSerpentCombo.None || inferLegacyFromTribute || inferFinisherFollowup || serpentReady)
                pending++;
        }

        if (level >= ViperJobFacts.UncoiledTwinLevel)
        {
            if (FrameQuery.HasPlayerStatus(in frame, ViperJobFacts.PoisedForTwinfangStatus))
                pending += 2;
            else if (FrameQuery.HasPlayerStatus(in frame, ViperJobFacts.PoisedForTwinbloodStatus))
                pending++;
            else if (IsViperFollowupReady(in frame, ViperActions.UncoiledTwinfang))
                pending += 2;
            else if (IsViperFollowupReady(in frame, ViperActions.UncoiledTwinblood))
                pending++;
        }
        if (level >= ViperJobFacts.TwinfangLevel)
            pending += PendingVenomWeaves(in frame, ViperJobFacts.HuntersVenomStatus, ViperJobFacts.SwiftskinsVenomStatus,
                ViperActions.TwinfangBite, ViperActions.TwinbloodBite, in lastWindow, attempts, epoch);
        if (level >= ViperJobFacts.TwinfangThreshLevel && !frame.AoeDisabled)
            pending += PendingVenomWeaves(in frame, ViperJobFacts.FellhuntersVenomStatus, ViperJobFacts.FellskinsVenomStatus,
                ViperActions.TwinfangThresh, ViperActions.TwinbloodThresh, in lastWindow, attempts, epoch);
        return pending;
    }

    private static bool MatchesCurrentGcdCycleByEffectiveTime(
        long effectiveAtMs,
        long observedCycle,
        long currentCycle,
        long currentGcdStartedAtMs,
        long nowMs)
    {
        var ageMs = nowMs - effectiveAtMs;
        if (ageMs < 0L || ageMs > 4_000L)
            return false;

        if (observedCycle == currentCycle)
            return effectiveAtMs >= currentGcdStartedAtMs - 350L;

        if (observedCycle == currentCycle - 1)
            return effectiveAtMs >= currentGcdStartedAtMs - 250L
                && effectiveAtMs <= currentGcdStartedAtMs + 250L;

        return false;
    }

    private static bool IsViperGcdAction(uint actionId) =>
        actionId >= ViperActions.SteelFangs.CanonicalId
        && actionId <= ViperActions.UncoiledFury.CanonicalId;

    private static bool IsViperSerpentFollowupAction(uint actionId) =>
        actionId == ViperActions.DeathRattle.CanonicalId
        || actionId == ViperActions.LastLash.CanonicalId
        || actionId == ViperActions.FirstLegacy.CanonicalId
        || actionId == ViperActions.SecondLegacy.CanonicalId
        || actionId == ViperActions.ThirdLegacy.CanonicalId
        || actionId == ViperActions.FourthLegacy.CanonicalId;

    private static bool IsViperReawakenNonLegacyGcd(uint actionId) =>
        actionId == ViperActions.WrithingSnap.CanonicalId
        || actionId == ViperActions.UncoiledFury.CanonicalId
        || actionId == ViperActions.Ouroboros.CanonicalId
        || actionId == ViperActions.Reawaken.CanonicalId;

    private static bool IsViperSingleFinisherGcd(uint actionId) =>
        actionId == ViperActions.FlankstingStrike.CanonicalId
        || actionId == ViperActions.FlanksbaneFang.CanonicalId
        || actionId == ViperActions.HindstingStrike.CanonicalId
        || actionId == ViperActions.HindsbaneFang.CanonicalId;

    private static bool IsViperAoeFinisherGcd(uint actionId) =>
        actionId == ViperActions.JaggedMaw.CanonicalId
        || actionId == ViperActions.BloodiedMaw.CanonicalId;

    private static bool IsViperFollowupReady(in CombatFrame frame, in ActionCatalogEntry action) =>
        FrameQuery.Action(in frame, action.Key) is
            { Availability: Availability.Available, IsUnlocked: true, IsUsable: true, ResolvedId: { } id }
        && ViperActions.Accepts(in action, id);

    private static int PendingVenomWeaves(
        in CombatFrame frame,
        uint fangStatus,
        uint bloodStatus,
        in ActionCatalogEntry fangAction,
        in ActionCatalogEntry bloodAction,
        in ExecutionWindow lastWindow,
        AttemptLedger attempts,
        long epoch)
    {
        var fang = FrameQuery.HasPlayerStatus(in frame, fangStatus);
        var blood = FrameQuery.HasPlayerStatus(in frame, bloodStatus);
        if (!fang && !blood)
        {
            // Twin actions can light up before the venom status arrives.
            fang = IsViperFollowupReady(in frame, in fangAction);
            blood = IsViperFollowupReady(in frame, in bloodAction);
            if (!fang && !blood)
                return 0;
        }

        // Both opening and finishing weaves can show a single venom, in either order.
        if (fang != blood && lastWindow.ConfirmedWeaveCount > 0)
        {
            var firstId = fang ? bloodAction.CanonicalId : fangAction.CanonicalId;
            var attemptList = attempts.Attempts;
            for (var i = attemptList.Count - 1; i >= 0; i--)
            {
                var attempt = attemptList[i];
                if (attempt.Id.Epoch == epoch && attempt.GcdCycle == lastWindow.GcdCycle
                    && attempt.ActorId == frame.Player.ObjectId && attempt.ActualId == firstId
                    && attempt.State == ActionAttemptState.Confirmed)
                    return 1;
            }
        }
        return 2;
    }
}
