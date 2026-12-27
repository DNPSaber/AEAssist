using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

/// <summary>
/// 三档非阻塞冲刺预约系统（独立可测、零堆分配）：
/// 统一裁决生存必选、多波预开与输出优化三档疾跑预约，并与时间轴保留窗去冲突。
/// </summary>
internal static class SprintReservationSystem
{
    /// <summary>机制避险冲刺预约来源标识。</summary>
    public const string MechanicsSprintSource = "mechanics.sprint";
    private const float MultiWavePreOpenDistanceYalms = 14.0f;
    private const float MultiWavePreOpenHorizonSec = 10.0f;
    private const float UptimeSprintMinDistanceYalms = 6.0f;
    private const float UptimeSprintReleaseDistanceYalms = 4.5f;
    private const float UnavoidableSurvivalSprintMinDistanceYalms = 2.0f;
    private const long UptimeSprintSustainMs = 250L;
    private const float UptimeSprintTargetJumpResetYalms = 2.0f;
    private const float MeleeUptimeMaxRemainingThreatSec = 8.0f;
    private const float MeleeUptimeMaxSlackSec = 4.0f;
    private const float CasterUptimeSprintMinDistanceYalms = 12.0f;
    private const float CasterUptimeMaxRemainingThreatSec = 8.0f;
    private const float CasterUptimeMaxSlackSec = 4.0f;
    private const float NormalMoveSpeedYalmsPerSec = 6.0f;
    private const float SprintMoveSpeedYalmsPerSec = 7.8f;

    /// <summary>推进单帧冲刺预约并同步调度器与日志边沿。</summary>
    public static void Update(
        ref SprintSessionState state,
        in CombatFrame frame,
        in SolverResult result,
        in GoalSpec goal,
        bool goalIsMandatory,
        bool sinkWantSprint,
        bool sinkSuppressActions,
        ReadOnlySpan<TrajectorySegment> trajectorySegments,
        float nowSec,
        long nowMs,
        bool inCombat,
        bool isTurretMode,
        bool isCombatPaused,
        bool autoSprintEnabled,
        bool sprintAllowed,
        bool takeoverActive,
        bool isDelayingMobility,
        bool isMobilityReEngageOnly,
        bool isCombatRangeApproach,
        bool isSoftChoreographyDrift,
        bool hasTimelineOrStrategySprintReserve,
        Vector2 playerXZ,
        ICombatRoutineService? combatRoutine,
        bool suppressUptimeSprint = false)
    {
        SprintScheduleRequest sprintReq = default;
        var wasActiveUptimeSprint = state.HasActiveSchedule && state.PrevPriority == SprintSchedulePriority.UptimeOptimization;
        var hasCandidate = sprintAllowed
            && TryBuildSprintScheduleRequest(
                in frame,
                in result,
                in goal,
                goalIsMandatory,
                sinkWantSprint,
                trajectorySegments,
                nowSec,
                nowMs,
                inCombat,
                isTurretMode,
                hasTimelineOrStrategySprintReserve,
                out sprintReq,
                wasActiveUptimeSprint)
            && !(sprintReq.Priority == SprintSchedulePriority.UptimeOptimization
                && (suppressUptimeSprint
                    || isDelayingMobility
                    || !takeoverActive
                    || isMobilityReEngageOnly
                    || isCombatRangeApproach
                    || isSoftChoreographyDrift));

        var uptimeNeedsSustain = hasCandidate
            && sprintReq.Priority == SprintSchedulePriority.UptimeOptimization
            && !wasActiveUptimeSprint;
        if (uptimeNeedsSustain)
        {
            if (state.UptimeCandidateSinceMs <= 0L
                || Vector2.Distance(result.TargetPoint, state.UptimeCandidateAnchorXZ) >= UptimeSprintTargetJumpResetYalms)
            {
                state.UptimeCandidateSinceMs = nowMs;
                state.UptimeCandidateAnchorXZ = result.TargetPoint;
            }
            if (nowMs - state.UptimeCandidateSinceMs < UptimeSprintSustainMs)
                hasCandidate = false;
        }
        else
        {
            state.UptimeCandidateSinceMs = 0L;
            state.UptimeCandidateAnchorXZ = Vector2.Zero;
        }

        if (hasCandidate)
        {
            combatRoutine?.RequestSprintScheduled(in sprintReq);
            if (isCombatPaused && (sprintReq.Priority == SprintSchedulePriority.MandatoryHard || sinkWantSprint))
                combatRoutine?.TryExecutePausedSprintDirect(in sprintReq, sinkSuppressActions, imminentSpecialBlocksAction: false);

            state.HasActiveSchedule = true;
            state.LastRequest = sprintReq;

            if (!state.PrevWantSprint || state.PrevPriority != sprintReq.Priority)
            {
                state.PrevWantSprint = true;
                state.PrevPriority = sprintReq.Priority;
                CombatLog.TrustSprintPlan(
                    "request",
                    Vector2.Distance(playerXZ, result.TargetPoint),
                    float.IsFinite(result.TimeUntilMandatoryMoveSec) ? result.TimeUntilMandatoryMoveSec : -1.0,
                    hasSprintReady: autoSprintEnabled,
                    reason: sprintReq.Priority switch
                    {
                        SprintSchedulePriority.MandatoryHard => "survival",
                        SprintSchedulePriority.ContingencySafety => "window_preopen",
                        _ => "uptime"
                    },
                    src: nameof(MechanicsCoordinator));
            }
            return;
        }

        if (state.HasActiveSchedule)
        {
            state.HasActiveSchedule = false;
            combatRoutine?.CancelScheduledSprint(MechanicsSprintSource);
        }
        state.LastRequest = null;

        if (state.PrevWantSprint)
        {
            state.PrevWantSprint = false;
            CombatLog.TrustSprintPlan(
                "clear",
                Vector2.Distance(playerXZ, result.TargetPoint),
                float.IsFinite(result.TimeUntilMandatoryMoveSec) ? result.TimeUntilMandatoryMoveSec : -1.0,
                hasSprintReady: autoSprintEnabled,
                reason: "cancelled",
                src: nameof(MechanicsCoordinator));
        }
    }

    /// <summary>取消活跃机制冲刺预约。</summary>
    public static void Cancel(ref SprintSessionState state, ICombatRoutineService? combatRoutine)
    {
        state.HasActiveSchedule = false;
        state.LastRequest = null;
        combatRoutine?.CancelScheduledSprint(MechanicsSprintSource);
    }

    /// <summary>按三档诉求构建非阻塞冲刺预约请求（零堆分配）。</summary>
    internal static bool TryBuildSprintScheduleRequest(
        in CombatFrame frame,
        in SolverResult result,
        in GoalSpec goal,
        bool goalIsMandatory,
        bool sinkWantSprint,
        ReadOnlySpan<TrajectorySegment> trajectorySegments,
        float nowSec,
        long nowMs,
        bool inCombat,
        bool isTurretMode,
        bool hasTimelineOrStrategySprintReserve,
        out SprintScheduleRequest request,
        bool wasActiveUptimeSprint = false)
    {
        request = default;

        var deadlineSec = result.EarliestThreatSec;
        var slackSec = result.SlackToDeadlineSec;
        if (result.ArenaReturnThreatSec is { } threatSec && !HasBoundaryDamage(in frame))
        {
            slackSec += threatSec - deadlineSec;
            deadlineSec = threatSec;
        }
        var remainingToThreatSec = float.IsFinite(deadlineSec)
            ? MathF.Max(0f, deadlineSec - nowSec)
            : float.PositiveInfinity;
        var hasTightDeadline = float.IsFinite(slackSec)
            ? slackSec <= 0.15f
            : float.IsFinite(remainingToThreatSec) && (result.RequiredMoveDistanceYalms / NormalMoveSpeedYalmsPerSec) > remainingToThreatSec;
        var walkMissesMandatoryDeadline = result.PlanNeedsMove
            && result.RequiredMoveDistanceYalms > 0.1f
            && hasTightDeadline
            && float.IsFinite(remainingToThreatSec)
            && (result.RequiredMoveDistanceYalms / NormalMoveSpeedYalmsPerSec) > remainingToThreatSec + 0.10f
            && (result.RequiredMoveDistanceYalms / SprintMoveSpeedYalmsPerSec) <= remainingToThreatSec + 0.60f;
        var effectiveResultWantSprint = result.WantSprint
            && !(result.UrgencyTier == GuideUrgencyTier.Unavoidable
                && result.RequiredMoveDistanceYalms < UnavoidableSurvivalSprintMinDistanceYalms);
        var isSurvivalSprint = (effectiveResultWantSprint
            && (result.UrgencyTier is GuideUrgencyTier.SprintRequired or GuideUrgencyTier.Unavoidable
                || result.MustInterruptCast
                || result.Regime == CasterMovementRegime.EmergencyBreak
                || (float.IsFinite(slackSec) && slackSec <= 0.35f)
                || (goalIsMandatory && result.UrgencyTier >= GuideUrgencyTier.Critical)))
            || walkMissesMandatoryDeadline;

        if (isSurvivalSprint)
        {
            long ponrOffsetMs;
            if (result.MustInterruptCast
                || result.Regime == CasterMovementRegime.EmergencyBreak
                || (float.IsFinite(slackSec) && slackSec <= 0f))
            {
                ponrOffsetMs = 0L;
            }
            else if (float.IsFinite(slackSec))
            {
                ponrOffsetMs = (long)Math.Clamp(slackSec * 1000f, 0f, 3_000f);
            }
            else if (float.IsFinite(result.TimeUntilMandatoryMoveSec) && result.TimeUntilMandatoryMoveSec >= 0f)
            {
                ponrOffsetMs = (long)Math.Clamp(result.TimeUntilMandatoryMoveSec * 1000f, 0f, 2_000f);
            }
            else
            {
                ponrOffsetMs = 500L;
            }

            var deadlineOffsetMs = float.IsFinite(deadlineSec) && deadlineSec > nowSec
                ? (long)Math.Clamp((deadlineSec - nowSec) * 1000f, 1_500f, 6_000f)
                : Math.Max(ponrOffsetMs + 1_000L, 2_500L);

            var ponrMs = nowMs + ponrOffsetMs;
            var deadlineMs = Math.Max(ponrMs + 500L, nowMs + deadlineOffsetMs);
            request = new SprintScheduleRequest(
                EarliestMs: nowMs,
                PonrMs: ponrMs,
                DeadlineMs: deadlineMs,
                Priority: SprintSchedulePriority.MandatoryHard,
                Source: MechanicsSprintSource);
            return true;
        }

        var multiWaveRequiresSprint = false;
        var multiWaveCount = 0;
        var multiWaveTotalDist = 0f;
        var earliestWaveDelaySec = float.PositiveInfinity;
        var latestWaveEndSec = nowSec;
        var lastCountedStage = -1;
        var horizonEndSec = nowSec + MultiWavePreOpenHorizonSec;

        for (var i = 0; i < trajectorySegments.Length; i++)
        {
            ref readonly var seg = ref trajectorySegments[i];
            if (seg.MoveMode is TrajectoryMoveMode.Wait or TrajectoryMoveMode.Stop)
                continue;

            var segDist = Vector2.Distance(seg.StartXZ, seg.EndXZ);
            if (segDist < 0.25f)
                continue;

            var segEndSec = float.IsFinite(seg.ArriveAtSec) ? seg.ArriveAtSec : nowSec;
            var segStartSec = MathF.Max(nowSec, segEndSec - (segDist / NormalMoveSpeedYalmsPerSec));
            if (segStartSec > horizonEndSec)
                continue;

            if (seg.RequiresSprint)
                multiWaveRequiresSprint = true;
            if (seg.StageIndex != lastCountedStage)
            {
                lastCountedStage = seg.StageIndex;
                multiWaveCount++;
            }
            multiWaveTotalDist += segDist;
            var delaySec = MathF.Max(0f, segStartSec - nowSec);
            if (delaySec < earliestWaveDelaySec)
                earliestWaveDelaySec = delaySec;
            if (segEndSec > latestWaveEndSec)
                latestWaveEndSec = segEndSec;
        }

        var isMultiWavePreOpen = multiWaveRequiresSprint
            || (multiWaveCount >= 2 && multiWaveTotalDist >= MultiWavePreOpenDistanceYalms);
        if (sinkWantSprint || effectiveResultWantSprint || isMultiWavePreOpen)
        {
            var preOpenLeadOffsetMs = (!sinkWantSprint && !effectiveResultWantSprint && float.IsFinite(earliestWaveDelaySec) && earliestWaveDelaySec > 4.0f)
                ? (long)Math.Clamp((earliestWaveDelaySec - 2.0f) * 1000f, 0f, 6_000f)
                : 0L;
            var earliestMs = nowMs + preOpenLeadOffsetMs;
            var waveSpanMs = latestWaveEndSec > nowSec
                ? (long)Math.Clamp((latestWaveEndSec - nowSec) * 1000f, 3_000f, 10_000f)
                : 4_000L;
            var deadlineMs = Math.Max(earliestMs + 3_000L, nowMs + waveSpanMs);
            var ponrMs = Math.Min(deadlineMs, earliestMs + 2_000L);
            request = new SprintScheduleRequest(
                EarliestMs: earliestMs,
                PonrMs: ponrMs,
                DeadlineMs: deadlineMs,
                Priority: SprintSchedulePriority.ContingencySafety,
                Source: MechanicsSprintSource);
            return true;
        }

        var uptimeMinDistance = wasActiveUptimeSprint ? UptimeSprintReleaseDistanceYalms : UptimeSprintMinDistanceYalms;
        if (!inCombat || hasTimelineOrStrategySprintReserve || !result.PlanNeedsMove || result.RequiredMoveDistanceYalms < uptimeMinDistance)
            return false;

        var role = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role);
        var hasAttackableTarget = FrameQuery.HasAttackableTarget(in frame, includeInvincible: true);
        // 近战 UptimeOptimization 必须绑定有限且迫近的真实威胁死线（<=8s 且松弛 <=4s，排除 ttiSec=-1/+Inf 假阳性与远期预告），
        // 避免无威胁或目标点反复横跳期间误交疾跑。
        var hasFiniteImminentMeleeThreat = float.IsFinite(remainingToThreatSec)
            && remainingToThreatSec <= MeleeUptimeMaxRemainingThreatSec
            && (!float.IsFinite(slackSec) || slackSec <= MeleeUptimeMaxSlackSec)
            && float.IsFinite(result.TimeUntilMandatoryMoveSec);
        var meleeUptimeBenefit = (role is JobRole.MeleeDps or JobRole.Tank
                || goal.Kind is GoalKind.MeleeTargetRing or GoalKind.PositionalSector)
            && hasAttackableTarget
            && hasFiniteImminentMeleeThreat;
        // 法系 UptimeOptimization 仅在目标可攻击、PlannedInstant（排除已可零损滑步的 SlidecastRatchet）、
        // 真正长距（>=12y，疾跑能实质省出整发瞬发 GCD）且存在迫近有限威胁死线时触发，避免宽裕/软目标/停机乱交疾跑。
        var casterUptimeBenefit = isTurretMode
            && hasAttackableTarget
            && result.Regime == CasterMovementRegime.PlannedInstant
            && result.RequiredMoveDistanceYalms >= CasterUptimeSprintMinDistanceYalms
            && float.IsFinite(remainingToThreatSec)
            && remainingToThreatSec <= CasterUptimeMaxRemainingThreatSec
            && (!float.IsFinite(slackSec) || slackSec <= CasterUptimeMaxSlackSec);

        if (!meleeUptimeBenefit && !casterUptimeBenefit)
            return false;

        request = new SprintScheduleRequest(
            EarliestMs: nowMs,
            PonrMs: nowMs + 2_500L,
            DeadlineMs: nowMs + 3_500L,
            Priority: SprintSchedulePriority.UptimeOptimization,
            Source: MechanicsSprintSource);
        return true;
    }

    private static bool HasBoundaryDamage(in CombatFrame frame)
    {
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId == frame.Player.ObjectId && FrameQuery.IsStatusActive(in status)
                && RuntimeDeathwallLearner.IsBoundaryDotStatus(status.StatusId)
                && !IsFriendlySource(in frame, status.SourceObjectId))
                return true;
        }
        return false;
    }

    private static bool IsFriendlySource(in CombatFrame frame, ulong? source)
    {
        if (source is null or 0)
            return false;
        if (source == frame.Player.ObjectId)
            return true;
        foreach (ref readonly var member in frame.Party.Span)
            if (member.ObjectId == source)
                return true;
        return false;
    }
}
