using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

/// <summary>
/// 世界提示发布与日志边沿系统（零职业硬编码、零堆分配）：
/// 1) 通用驻留锚点安全与 5 门 Blink 返回路径评估（分离穿越窗与落点驻留窗，含孤岛隔离校验）；
/// 2) 通用队友瞬移推荐打分；
/// 3) 窗口 SDF 评估（跳过 <see cref="HazardKind.KnockbackPreImage"/>，修 P1 #6）；
/// 4) 战斗结构化日志边沿记录。
/// </summary>
internal static partial class WorldHintsAndEdgeLogSystem
{
    private const float DefaultStationCenterSafeHorizonSec = 10.0f;
    private const float DwellForecastHorizonSec = 10.0f;
    private const float MaxAllyTeleportRangeYalms = 25.0f;
    private const float MinTeleportTriggerDistYalms = 4.0f;
    private const float MinTeleportGainYalms = 3.0f;
    private const float TeleportLandingLeadSec = PartyStackLanding.ArrivalSec;
    private const float TeleportLandingDwellSec = 1.0f;
    private const float MinTeleportLandingHorizonSec = 4.0f;
    private const float TeleportCastOverheadPenaltyYalms = 1.5f;
    private const float TeleportMovingAwaySpeedThresholdYps = 2.0f;
    private const float TeleportMovingAwayPenaltyYalms = 3.0f;
    private const float TeleportPreferredTieBreakBonus = 1.0f;
    private const float SprintMoveSpeedYalmsPerSec = 7.8f;
    private const float MovePlanEdgeDistanceYalms = 0.5f;
    private const float DashSafetyProbeHorizonSec = 1.5f;
    /// <summary>玩家手动移动结束后的瞬移/魔纹步推荐抑制窗（秒）：防止玩家刚手操离纹或走到分摊安全位就被拉回。</summary>
    internal const float PostManualTeleportSuppressSec = 2.5f;

    /// <summary>记录移动计划与上下文边沿日志（无日志会话时自动复位边沿缓存）。</summary>
    public static void LogMoveAndContextEdges(
        ref TrustLogEdgeState logState,
        EncounterHost encounterHost,
        BossArenaGate arenaGate,
        in PerceptionFrameSnapshot perception,
        in ArenaBounds arena,
        in SolverResult result,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardMetadata> mergedMeta,
        string modeTag,
        MechanicsTakeoverReason takeoverReason,
        string? movementOwner,
        bool stillnessEnforced)
    {
        var playerXZ = perception.PlayerXZ;
        if (CombatLog.IsActive)
        {
            var encounterInfo = encounterHost.GetDebugInfo();
            MaybeLogTrustContext(ref logState, in encounterInfo, encounterHost.ActiveModuleName, perception.CurrentStageId, perception.ControlMovement, in arena, arenaGate);

            if (result.NeedsMove != logState.PrevNeedsMove
                || (result.NeedsMove && Vector2.Distance(result.TargetPoint, logState.PrevTargetXZ) > MovePlanEdgeDistanceYalms))
            {
                logState.PrevNeedsMove = result.NeedsMove;
                logState.PrevTargetXZ = result.TargetPoint;
                var topHazardActionId = FindTopHazardActionId(activeHazards, mergedMeta, playerXZ, perception.NowSec);
                CombatLog.TrustMovePlan(
                    result.Tier.ToString(),
                    result.TargetPoint.X,
                    result.TargetPoint.Y,
                    Vector2.Distance(playerXZ, result.TargetPoint),
                    urgency: float.IsFinite(result.TimeUntilMandatoryMoveSec) ? Math.Max(0.0, 10.0 - result.TimeUntilMandatoryMoveSec) : 0.0,
                    reason: modeTag,
                    src: nameof(MechanicsCoordinator),
                    playerX: playerXZ.X,
                    playerZ: playerXZ.Y,
                    activeHazardCount: activeHazards.Length,
                    topHazardActionId: topHazardActionId,
                    takeoverReason: takeoverReason.ToString(),
                    movementOwner: movementOwner,
                    stillnessEnforced: stillnessEnforced);
            }
        }
        else
        {
            logState.ResetContextEdge();
            if (result.NeedsMove != logState.PrevNeedsMove
                || (result.NeedsMove && Vector2.Distance(result.TargetPoint, logState.PrevTargetXZ) > MovePlanEdgeDistanceYalms))
            {
                logState.PrevNeedsMove = result.NeedsMove;
                logState.PrevTargetXZ = result.TargetPoint;
            }
        }
    }

    /// <summary>按边沿去重记录近战身位与全局真北协同规划决策（<c>trust.positional.plan</c>）。</summary>
    public static void LogPositionalPlanEdge(
        ref TrustLogEdgeState logState,
        in MeleePositionalFeedback feedback,
        bool isCalmPositionalSteer)
    {
        if (!CombatLog.IsActive || !feedback.IsAvailable)
        {
            logState.HasLoggedPositional = false;
            return;
        }

        var unchanged = logState.HasLoggedPositional
            && logState.PrevPosSide == feedback.EffectiveDesiredSide
            && logState.PrevPosRecSide == feedback.RecommendedSide
            && logState.PrevPosHorizonSide == feedback.HorizonRecommendedSide
            && logState.PrevPosDirective == feedback.TrueNorthDirective
            && logState.PrevPosLockReason == feedback.LockReason
            && logState.PrevPosCanReorder == feedback.CanReorderSafely
            && logState.PrevPosTnCommitted == feedback.TrueNorthActiveOrCommitted
            && logState.PrevPosCalmSteer == isCalmPositionalSteer;

        if (unchanged)
            return;

        logState.HasLoggedPositional = true;
        logState.PrevPosSide = feedback.EffectiveDesiredSide;
        logState.PrevPosRecSide = feedback.RecommendedSide;
        logState.PrevPosHorizonSide = feedback.HorizonRecommendedSide;
        logState.PrevPosDirective = feedback.TrueNorthDirective;
        logState.PrevPosLockReason = feedback.LockReason;
        logState.PrevPosCanReorder = feedback.CanReorderSafely;
        logState.PrevPosTnCommitted = feedback.TrueNorthActiveOrCommitted;
        logState.PrevPosCalmSteer = isCalmPositionalSteer;

        CombatLog.TrustPositionalPlan(
            feedback.EffectiveDesiredSide,
            feedback.RecommendedSide,
            feedback.HorizonRecommendedSide,
            feedback.TrueNorthDirective.ToString(),
            feedback.LockReason.ToString(),
            feedback.TimeToReachRequiredMs,
            feedback.CanReorderSafely,
            feedback.TrueNorthActiveOrCommitted,
            isCalmPositionalSteer,
            (byte)feedback.SafeSectorsNowMask,
            (byte)feedback.SafeSectorsAtHorizonMask,
            feedback.StepSafeMask,
            src: nameof(MechanicsCoordinator));
    }

    /// <summary>构造单帧 <see cref="MechanicsSolverHintsContext"/>（零职业硬编码）。</summary>
    public static MechanicsSolverHintsContext BuildHintsContext(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        in PerceptionFrameSnapshot perception,
        in CombatObjectiveFrameOutput objective,
        in TacticalSolveFrameOutput solveOut,
        EncounterMechanicSink sink,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> rawActiveHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in GuardGateOutput gate,
        in SolverConfig solverCfg,
        float safetyMarginYalms,
        bool takeoverActive,
        bool isNonHazardApproachOrDrift,
        int stationDisplacedDurationMs,
        long knockbackLeadMs,
        long raidwideLeadMs,
        long tankBusterLeadMs,
        IReadOnlySet<uint>? skipDashSafetyActionIds = null,
        bool inPostManualTeleportWindow = false,
        bool allowPartyStackTeleport = true,
        bool autoWalking = false)
    {
        var nowSec = perception.NowSec;
        var nowMs = perception.NowMs;
        var playerXZ = perception.PlayerXZ;
        var domain = solveOut.Domain;
        var result = solveOut.Result;
        var cushionSec = solverCfg.SnapshotCushionSec;

        var remainingToThreatSec = float.IsFinite(result.EarliestThreatSec)
            ? MathF.Max(0f, result.EarliestThreatSec - nowSec)
            : float.PositiveInfinity;
        var wouldMissSprintDeadline = float.IsFinite(remainingToThreatSec)
            && float.IsFinite(result.SlackToDeadlineSec)
            && result.SlackToDeadlineSec < 0f
            && (result.RequiredMoveDistanceYalms / SprintMoveSpeedYalmsPerSec) > remainingToThreatSec;

        var isWalkUnavoidable = result.Tier == SolveTier.Unavoidable;
        // A conflicting assignment must not route a submitted stack through generic ally scoring.
        var allyTeleportId = objective.IsTurretMode && (sink.HasPartyStackSubmission || objective.EffectiveGoal.IsPartyStack)
            ? AllyTeleportId(frame.Player.JobId) : 0u;
        var partyStack = allyTeleportId != 0u;
        // The deadline also includes the stack itself. Only an actual threat warrants a partial escape.
        if (partyStack && (wouldMissSprintDeadline || isWalkUnavoidable)
            && (result.ArenaReturnThreatSec.HasValue
                || EvaluateMinHazardSdfOverWindow(activeHazards, playerXZ, nowSec,
                    nowSec + MathF.Min(remainingToThreatSec, MinTeleportLandingHorizonSec), safetyMarginYalms, cushionSec) < 0f))
            partyStack = false;
        var recAllyId = 0UL;
        var teleportGain = 0f;
        var teleportSafe = false;
        if (objective.IsTurretMode
            && !gate.MovementProhibited
            && !gate.ManualOverrideActive
            && !inPostManualTeleportWindow
            && !gate.SprintBlockedBySpecialMode
            && !sink.SuppressActions
            && !sink.ForbiddenDirectionsActive
            && !objective.FacingPreLockActive
            && (!partyStack || (allowPartyStackTeleport && takeoverActive && !gate.StillnessEnforced && frame.Encounter.IsPvp != true
                && CanRecommendStackTeleport(in objective, in result, allyTeleportId, nowMs)))
            && (activeHazards.Length > 0 || objective.GoalIsMandatory)
            && result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak
            && (result.RequiredMoveDistanceYalms >= MinTeleportTriggerDistYalms || wouldMissSprintDeadline || isWalkUnavoidable))
        {
            var partyRoster = perception.PartyRoster;
            teleportSafe = TrySelectRecommendedTeleportAlly(
                in frame,
                in partyRoster,
                perceptionPipeline.AllyKinematics,
                in domain,
                in objective,
                sink,
                playerXZ,
                result.TargetPoint,
                activeHazards,
                rawActiveHazards,
                futureHazards,
                nowSec,
                safetyMarginYalms,
                cushionSec,
                solverCfg.L0HorizonSafeSec,
                partyStack,
                wouldMissSprintDeadline && !partyStack,
                float.IsFinite(remainingToThreatSec) ? remainingToThreatSec : result.TimeUntilMandatoryMoveSec,
                out recAllyId,
                out teleportGain,
                isWalkUnavoidable && !partyStack);
        }

        var hasStationAnchor = perception.HasActiveStationAnchor;
        var stationCenter = perception.ActiveStationCenterXZ;
        var stationRadius = perception.ActiveStationRadiusYalms > 0f ? perception.ActiveStationRadiusYalms : 2.85f;
        var stationHorizonSec = MathF.Max(
            perception.ActiveStationSafeHorizonSec > 0f ? perception.ActiveStationSafeHorizonSec : DefaultStationCenterSafeHorizonSec,
            solverCfg.L0HorizonSafeSec);
        var solverLeavingStation = hasStationAnchor
            && IsSolverLeavingStationAnchor(in result, stationCenter, stationRadius);

        var isStationCenterSafe = hasStationAnchor
            && domain.ContainsWalkable(stationCenter, nowSec)
            && domain.ContainsWalkable(stationCenter, nowSec + stationHorizonSec)
            && IsTargetReachableOrSatisfiesMandatory(in domain, in objective, stationCenter, nowSec)
            && AreMandatorySpatialConstraintsSatisfied(in objective, stationCenter, nowSec)
            && AreActiveBranchesSatisfied(sink, in objective, stationCenter)
            && IsKnockbackLaunchSafe(activeHazards, stationCenter, stationCenter, nowSec, nowSec + stationHorizonSec, safetyMarginYalms)
            && IsKnockbackLaunchSafe(futureHazards, stationCenter, stationCenter, nowSec, nowSec + stationHorizonSec, safetyMarginYalms)
            && EvaluateMinHazardSdfOverWindow(activeHazards, stationCenter, nowSec, nowSec + stationHorizonSec, safetyMarginYalms, cushionSec) >= 0f
            && EvaluateMinHazardSdfOverWindow(futureHazards, stationCenter, nowSec, nowSec + stationHorizonSec, safetyMarginYalms, cushionSec) >= 0f;

        var hasActiveChasingHazard = HasActiveChasingOrMovingHazard(sink, activeHazards, futureHazards, nowSec);
        var isStationReturnPathSafe = hasStationAnchor
            && isStationCenterSafe
            && !gate.MovementProhibited
            && !solverLeavingStation
            && !gate.ManualOverrideActive
            && !inPostManualTeleportWindow
            && !hasActiveChasingHazard
            && !sink.SuppressActions
            && !objective.FacingPreLockActive
            && IsSegmentSafeForTeleport(
                in domain,
                activeHazards,
                futureHazards,
                playerXZ,
                stationCenter,
                nowSec,
                nowSec + stationHorizonSec,
                safetyMarginYalms,
                cushionSec,
                isBlink: IsStationReturnBlink(frame.Player.JobId));

        var expectedDwellCurrentMs = EvaluateExpectedSafeDwellMs(
            in domain,
            activeHazards,
            futureHazards,
            in objective,
            sink,
            playerXZ,
            nowSec,
            safetyMarginYalms,
            cushionSec,
            inActiveStationAnchor: hasStationAnchor && Vector2.Distance(playerXZ, stationCenter) <= stationRadius + 0.15f);
        var hasNoMechanicThreat = activeHazards.IsEmpty && rawActiveHazards.IsEmpty && futureHazards.IsEmpty
            && !objective.GoalIsMandatory && objective.HardConstraints.IsEmpty
            && sink.ActiveBranchMask == 0 && objective.ChoreographyBranchMask == 0
            && !objective.EffectiveStillness.IsActive && !objective.HasActiveUnexemptLocalKnockback;
        // 脱战无界场地且无任何机制威胁/强制走位时，未采明或陈旧地面格不应将读条上限锁死为 0ms，
        // 避免 24 人团本他队开怪后脱战施法职业原地发愣。
        if (!perception.InCombat
            && expectedDwellCurrentMs < 0
            && domain.Arena.IsUnbounded && domain.LearnedDeathwall.IsUnbounded
            && hasNoMechanicThreat
            && !result.NeedsMove && !result.PlanNeedsMove)
        {
            expectedDwellCurrentMs = 0;
        }
        // A missing floor sample can invalidate dwell even when no encounter mechanic requires movement.
        var uncertainFloorOnly = expectedDwellCurrentMs < 0
            && domain.Arena.IsUnbounded && domain.LearnedDeathwall.IsUnbounded
            && domain.FloorGrid is { HasData: true } floor
            && floor.TryWorldToCell(playerXZ, out var cellX, out var cellZ)
            && floor.GetCellState(cellX, cellZ) == DynamicFloorCellState.Unknown
            && (domain.CorridorPatch is null || domain.CorridorPatch.ContainsWalkable(playerXZ, nowSec))
            && hasNoMechanicThreat;
        var dwellTargetXZ = hasStationAnchor ? stationCenter : result.TargetPoint;
        var expectedDwellTargetMs = EvaluateExpectedSafeDwellMs(
            in domain,
            activeHazards,
            futureHazards,
            in objective,
            sink,
            dwellTargetXZ,
            nowSec,
            safetyMarginYalms,
            cushionSec,
            inActiveStationAnchor: hasStationAnchor);

        var meleePositional = objective.MeleePositionalFeedback;
        if (meleePositional.IsAvailable)
        {
            var movingToPositionalNow = objective.PositionalExecutionState == PositionalExecutionState.CommittedWalk
                && !gate.StillnessEnforced
                && !gate.ManualOverrideActive
                && takeoverActive
                && result.NeedsMove;
            var willWalkWhenDueNow = objective.MechanicsWillWalkWhenDue
                && !gate.StillnessEnforced
                && !gate.ManualOverrideActive;
            var updatedFlags = movingToPositionalNow
                ? (meleePositional.Flags | MeleePositionalFeedbackFlags.IsActivelyMovingToPositional)
                : (meleePositional.Flags & ~MeleePositionalFeedbackFlags.IsActivelyMovingToPositional);
            var updatedDirective = !(movingToPositionalNow || willWalkWhenDueNow)
                && meleePositional.TrueNorthDirective == TrueNorthDirectiveMode.HoldMechanicsWillArrive
                ? TrueNorthDirectiveMode.None
                : meleePositional.TrueNorthDirective;
            meleePositional = meleePositional with
            {
                Flags = updatedFlags,
                TrueNorthDirective = updatedDirective
            };
        }

        // 与执行门 ValidateActionLive / ProbeIsDashSafe 同源同视界（1.5s）计算单帧突进/定距位移/后跳安全性，
        // 避免内置机制激活时 WorldHints.IsDashSafe 恒为 null 导致全职业突进误提交后被 sched.mechanic.dash_blocked 拦截。
        bool? isDashSafe = null;
        bool? isFixedDashSafe = null;
        bool? isBackdashSafe = null;
        if (gate.StillnessEnforced
            || gate.EffectiveSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing)
        {
            isDashSafe = false;
            isFixedDashSafe = false;
            isBackdashSafe = false;
        }
        else if (frame.Encounter.IsPvp != true)
        {
            var jobId = frame.Player.JobId;
            var gazeBlocksDash = objective.FacingPreLockActive || sink.ForbiddenDirectionsActive;
            EntitySnapshot currentTarget = default;
            var hasCurrentTarget = frame.CurrentTarget.ObjectId is > 0UL and var curTargetId
                && FrameQuery.TryFindEntity(in frame, curTargetId, out currentTarget)
                && currentTarget.PositionYalms is not null;
            var targetPos3D = hasCurrentTarget ? currentTarget.PositionYalms!.Value : default;
            var dashLandingToSec = nowSec + DashSafetyProbeHorizonSec;

            if (gazeBlocksDash)
            {
                isDashSafe = false;
                isBackdashSafe = false;
            }
            else
            {
                if (hasCurrentTarget
                    && !MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.TargetDash, skipDashSafetyActionIds))
                {
                    var dashDest3D = MovementActionCatalog.ComputeWallSafeTargetDashDestination(
                        perception.PlayerPos3D,
                        targetPos3D,
                        currentTarget.HitboxRadiusYalms ?? 0f,
                        in domain,
                        nowSec);
                    var dashDestXZ = new Vector2(dashDest3D.X, dashDest3D.Z);
                    var safeResolved = IsSegmentSafeForTeleport(
                        in domain,
                        activeHazards,
                        futureHazards,
                        playerXZ,
                        dashDestXZ,
                        nowSec,
                        dashLandingToSec,
                        safetyMarginYalms,
                        cushionSec,
                        isBlink: false,
                        allowStrictSurvivalProgress: false);
                    var safeRaw = !safeResolved
                        || rawActiveHazards.IsEmpty
                        || IsSegmentSafeForTeleport(
                            in domain,
                            rawActiveHazards,
                            ReadOnlySpan<HazardPrimitive>.Empty,
                            playerXZ,
                            dashDestXZ,
                            nowSec,
                            dashLandingToSec,
                            safetyMarginYalms,
                            cushionSec,
                            isBlink: false,
                            allowStrictSurvivalProgress: false);
                    var safeConstraints = safeResolved && safeRaw
                        && IsDisplacementDestinationAllowedBySpatialConstraints(
                            in objective,
                            sink,
                            playerXZ,
                            dashDestXZ,
                            nowSec,
                            allowProgressTowardUnsatisfied: true);
                    isDashSafe = safeConstraints;
                }

                if (hasCurrentTarget
                    && jobId is null or JobId.RedMage or JobId.Samurai or JobId.Bard
                    && !MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.BackdashFromTarget, skipDashSafetyActionIds))
                {
                    var backRange = MovementActionCatalog.DefaultBackdashRange(jobId);
                    var backDest3D = MovementActionCatalog.ComputeBackdashFromTargetDestination(
                        perception.PlayerPos3D,
                        targetPos3D,
                        backRange,
                        perception.SelfFacingRad);
                    var backDestXZ = new Vector2(backDest3D.X, backDest3D.Z);
                    var safeResolved = IsSegmentSafeForTeleport(
                        in domain,
                        activeHazards,
                        futureHazards,
                        playerXZ,
                        backDestXZ,
                        nowSec,
                        dashLandingToSec,
                        safetyMarginYalms,
                        cushionSec,
                        isBlink: false,
                        allowStrictSurvivalProgress: false);
                    var safeRaw = !safeResolved
                        || rawActiveHazards.IsEmpty
                        || IsSegmentSafeForTeleport(
                            in domain,
                            rawActiveHazards,
                            ReadOnlySpan<HazardPrimitive>.Empty,
                            playerXZ,
                            backDestXZ,
                            nowSec,
                            dashLandingToSec,
                            safetyMarginYalms,
                            cushionSec,
                            isBlink: false,
                            allowStrictSurvivalProgress: false);
                    isBackdashSafe = safeResolved && safeRaw
                        && IsDisplacementDestinationAllowedBySpatialConstraints(
                            in objective,
                            sink,
                            playerXZ,
                            backDestXZ,
                            nowSec,
                            allowProgressTowardUnsatisfied: true);
                }
            }

            if (!MovementActionCatalog.AreAllJobActionsSkipped(jobId, MovementActionKind.FixedDash, skipDashSafetyActionIds)
                && MovementActionCatalog.TryGetDefaultFixedDash(jobId, out var fixedRange, out var fixedBackwards))
            {
                var fixedDest3D = MovementActionCatalog.ComputeFixedDashDestination(
                    perception.PlayerPos3D,
                    perception.SelfFacingRad,
                    fixedRange,
                    fixedBackwards);
                var fixedDestXZ = new Vector2(fixedDest3D.X, fixedDest3D.Z);
                var safeResolved = IsSegmentSafeForTeleport(
                    in domain,
                    activeHazards,
                    futureHazards,
                    playerXZ,
                    fixedDestXZ,
                    nowSec,
                    dashLandingToSec,
                    safetyMarginYalms,
                    cushionSec,
                    isBlink: false,
                    allowStrictSurvivalProgress: false);
                var safeRaw = !safeResolved
                    || rawActiveHazards.IsEmpty
                    || IsSegmentSafeForTeleport(
                        in domain,
                        rawActiveHazards,
                        ReadOnlySpan<HazardPrimitive>.Empty,
                        playerXZ,
                        fixedDestXZ,
                        nowSec,
                        dashLandingToSec,
                        safetyMarginYalms,
                        cushionSec,
                        isBlink: false,
                        allowStrictSurvivalProgress: false);
                isFixedDashSafe = safeResolved && safeRaw
                    && IsDisplacementDestinationAllowedBySpatialConstraints(
                        in objective,
                        sink,
                        playerXZ,
                        fixedDestXZ,
                        nowSec,
                        allowProgressTowardUnsatisfied: true);
            }
        }

        return new MechanicsSolverHintsContext
        {
            SampledAtMs = nowMs,
            SolvedNowSec = nowSec,
            IsMovingToSafety = !isNonHazardApproachOrDrift && !gate.StillnessEnforced && takeoverActive && (objective.IsTurretMode
                ? (result.MovePermittedNow && result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak)
                : result.NeedsMove),
            IsMoveToAddOnly = isNonHazardApproachOrDrift,
            IsDashSafe = isDashSafe,
            IsFixedDashSafe = isFixedDashSafe,
            IsBackdashSafe = isBackdashSafe,
            NextKnockbackInSec = objective.EffectiveNextKnockbackInSec,
            KnockbackLeadMs = knockbackLeadMs,
            NextRaidwideInSec = sink.NextRaidwideInSec,
            RaidwideLeadMs = raidwideLeadMs,
            NextTankBusterInSec = sink.NextTankBusterInSec,
            TankBusterLeadMs = tankBusterLeadMs,
            NextPersonalDamageInSec = sink.NextPersonalDamageInSec,
            ShouldCleanseMask = sink.ShouldCleanseMask,
            TankBusterPlayersMask = sink.TankBusterPlayersMask,
            NextDirectionalParryInSec = sink.NextDirectionalParryInSec,
            NextTankSwapInSec = sink.NextTankSwapInSec,
            NextInterruptInSec = sink.NextInterruptInSec,
            NextDispelInSec = sink.NextDispelInSec,
            NextHealCheckInSec = sink.NextHealCheckInSec,
            NextMitigationInSec = sink.NextMitigationInSec,
            HealCheckPlayersMask = sink.HealCheckPlayersMask,
            IsPlayerInDirectionalParryArc = objective.IsPlayerInDirectionalParryArc,
            AntiKnockbackPlan = objective.AntiKnockbackPlan,
            SuppressActions = sink.SuppressActions
                || (gate.StillnessEnforced && gate.EffectiveSpecialMode == WorldSpecialMode.Pyretic),
            SuppressTargetFacingActions = objective.FacingPreLockActive,
            FacingGate = objective.FacingGate,
            ImminentSpecialMode = gate.EffectiveSpecialMode,
            ForbiddenDirectionsActive = objective.FacingPreLockActive || sink.ForbiddenDirectionsActive,
            HasActiveModule = perception.HasEncounterEngine || objective.MergedHazardCount > 0 || objective.EffectiveStillness.IsActive,
            IsTurretMode = objective.IsTurretMode,
            EffectiveMoveSpeedYalmsPerSec = objective.MoveSpeedYalmsPerSec,
            RecommendedTeleportAllyObjectId = recAllyId,
            IsAutoStackApproach = partyStack && teleportSafe && autoWalking,
            TeleportGainYalms = teleportGain,
            IsTeleportLandingSafe = teleportSafe,
            HasActiveStationAnchor = hasStationAnchor,
            ActiveStationCenterXZ = stationCenter,
            ActiveStationRadiusYalms = stationRadius,
            IsStationAnchorCenterSafe = isStationCenterSafe,
            IsStationReturnPathSafe = isStationReturnPathSafe,
            StationDisplacedDurationMs = stationDisplacedDurationMs,
            ExpectedSafeDwellAtCurrentMs = expectedDwellCurrentMs,
            IsCurrentDwellLimitedByUnknownFloor = uncertainFloorOnly,
            ExpectedSafeDwellAtTargetMs = expectedDwellTargetMs,
            NextUntargetableInMs = frame.WorldHints.NextDowntimeInMs is { } dtIn && dtIn >= 0L
                ? (int)Math.Min(int.MaxValue, dtIn)
                : -1,
            NextUntargetableDurationMs = frame.WorldHints.NextDowntimeInMs is { } dtStart
                && frame.WorldHints.NextDowntimeEndInMs is { } dtEnd
                && dtEnd > dtStart
                ? (int)Math.Min(int.MaxValue, dtEnd - dtStart)
                : 0,
            TargetabilityFlags = objective.TargetabilityFlags,
            MeleePositional = meleePositional
        };
    }

    /// <summary>判断求解结果是否要求离开活跃驻留锚点。</summary>
    internal static bool IsSolverLeavingStationAnchor(
        in SolverResult result,
        Vector2 stationCenterXZ,
        float effectiveRadiusYalms) =>
        (result.PlanNeedsMove || result.NeedsMove || result.Regime != CasterMovementRegime.TurretHold)
        && Vector2.Distance(result.TargetPoint, stationCenterXZ) > effectiveRadiusYalms;

    private static int EvaluateExpectedSafeDwellMs(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in CombatObjectiveFrameOutput objective,
        EncounterMechanicSink sink,
        Vector2 pointXZ,
        float nowSec,
        float margin,
        float cushion,
        bool inActiveStationAnchor)
    {
        if (objective.GoalIsMandatory && !objective.EffectiveGoal.IsSatisfiedAt(pointXZ, inActiveStationAnchor))
            return -1;
        if (!AreActiveBranchesSatisfied(sink, in objective, pointXZ))
            return -1;

        var maxSec = nowSec + DwellForecastHorizonSec;
        var earliestFailSec = maxSec;

        for (var step = 0; step <= 20; step++)
        {
            var t = nowSec + (step * 0.5f);
            if (t > maxSec)
                break;
            if (!domain.ContainsWalkable(pointXZ, t))
            {
                earliestFailSec = t;
                break;
            }
        }

        earliestFailSec = MathF.Min(earliestFailSec, FindEarliestHazardHitSec(activeHazards, pointXZ, nowSec, earliestFailSec, margin, cushion));
        if (earliestFailSec <= nowSec + 1e-3f)
            return -1;

        if (!futureHazards.IsEmpty)
        {
            earliestFailSec = MathF.Min(earliestFailSec, FindEarliestHazardHitSec(futureHazards, pointXZ, nowSec, earliestFailSec, margin, cushion));
            if (earliestFailSec <= nowSec + 1e-3f)
                return -1;
        }

        var dwellMs = (int)MathF.Floor((earliestFailSec - nowSec) * 1000f);
        return Math.Clamp(dwellMs, 1, (int)(DwellForecastHorizonSec * 1000f));
    }

    private static float FindEarliestHazardHitSec(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float nowSec,
        float maxSec,
        float margin,
        float cushion)
    {
        var earliest = maxSec;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= nowSec || (h.StartSec - cushion) >= earliest)
                continue;

            var tStart = MathF.Max(nowSec, h.StartSec);
            var tEnd = MathF.Min(earliest + cushion, h.EndSec);
            if (h.IsMovingOrRotating && tEnd > tStart + 1e-4f)
            {
                var sdf = EvaluateDynamicHazardMinSdf(in h, pointXZ, tStart, tEnd, margin, out var firstHitSec);
                if (float.IsNaN(sdf))
                    return nowSec;
                if (sdf < 0f)
                    earliest = MathF.Min(earliest, MathF.Max(nowSec, firstHitSec - cushion));
            }
            else if (h.SignedDistanceAt(pointXZ, tStart) - margin < 0f)
            {
                earliest = MathF.Min(earliest, MathF.Max(nowSec, h.StartSec - cushion));
            }
        }

        return earliest;
    }

    private static uint AllyTeleportId(JobId? jobId)
    {
        if (jobId is not { } job)
            return 0u;
        foreach (ref readonly var ability in JobMobilityProfile.ForJob(job))
            if (ability.TargetMode == MobilityTargetMode.TargetAlly)
                return ability.ActionId;
        return 0u;
    }

    private static bool CanRecommendStackTeleport(
        in CombatObjectiveFrameOutput objective, in SolverResult result, uint actionId, long nowMs)
    {
        // Explicit grants go through the host planner. A revocation also blocks the routine recommendation.
        var lease = objective.ActiveMobilityLease;
        if ((lease.IsActive || lease.IsRevoked) && lease.MatchesAction(actionId) && !lease.IsExpiredAt(nowMs))
            return false;
        return result.PlanNeedsMove && result.MovePermittedNow && !result.PlannedMobility.HasAction
            && !objective.HasRecentMobilityAction && !objective.EffectiveStillness.IsActive
            && !objective.IsMovementCancellingChannelActive && !objective.HasActiveUnexemptLocalKnockback
            && !objective.MisdirectionActive && !objective.EffectiveLockedFacingRad.HasValue
            && objective.ForbiddenArcCount == 0 && objective.ChoreographyBranchMask == 0;
    }

    private static bool TrySelectRecommendedTeleportAlly(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        AllyKinematicsTracker allyKinematics,
        in WalkableDomain domain,
        in CombatObjectiveFrameOutput objective,
        EncounterMechanicSink sink,
        Vector2 playerXZ,
        Vector2 targetXZ,
        ReadOnlySpan<HazardPrimitive> resolvedHazards,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        float nowSec,
        float safetyMargin,
        float snapshotCushionSec,
        float solverHorizonSec,
        bool partyStack,
        bool wouldMissSprintDeadline,
        float timeUntilMandatoryMoveSec,
        out ulong bestAllyId,
        out float bestGainYalms,
        bool isWalkUnavoidable = false)
    {
        bestAllyId = 0UL;
        bestGainYalms = 0f;
        var bestScore = float.NegativeInfinity;
        var bestRemainingDist = 0f;
        var bestLandingCost = float.PositiveInfinity;
        var bestLandingClearance = float.NegativeInfinity;
        var combatValue = objective.EffectiveCombatValue;
        var moveSpeed = objective.MoveSpeedYalmsPerSec > 0.1f ? objective.MoveSpeedYalmsPerSec : NormalEscapeWalkSpeedYps;
        var walkDist = Vector2.Distance(playerXZ, targetXZ);
        var landingSec = nowSec + TeleportLandingLeadSec;
        // 落点安全视界必须覆盖完整活跃/临近威胁窗（至少 >= 4.0s 至 L0HorizonSafeSec），
        // 避免仅查 1.8s 短窗将身处 3.5s 机制圈内的队友误判为安全以太步落点。
        var effectiveHorizon = MathF.Max(MinTeleportLandingHorizonSec, MathF.Min(solverHorizonSec > 0f ? solverHorizonSec : 6.0f, 6.0f));
        var threatCoverSec = float.IsFinite(timeUntilMandatoryMoveSec) && timeUntilMandatoryMoveSec > 0f
            ? MathF.Min(MathF.Max(timeUntilMandatoryMoveSec + 0.5f, effectiveHorizon), MathF.Max(solverHorizonSec, effectiveHorizon))
            : effectiveHorizon;
        var dwellEndSec = MathF.Max(landingSec + TeleportLandingDwellSec, nowSec + threatCoverSec);
        var targetUnsafe = isWalkUnavoidable
            && EvaluateMinHazardSdfOverWindow(resolvedHazards, targetXZ, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f;
        var playerId = frame.Player.ObjectId;
        var party = frame.Party.Span;
        // A free escape ends at a safe ally. An assigned position still requires the remaining walk.
        var freeEscape = !isWalkUnavoidable
            && !objective.GoalIsMandatory && objective.HardConstraints.IsEmpty
            && sink.ActiveBranchMask == 0 && objective.ChoreographyBranchMask == 0
            && !objective.HasActiveUnexemptLocalKnockback
            && EvaluateMinHazardSdfOverWindow(resolvedHazards, playerXZ, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f;
        var selfHasSpreadOrBuster = sink.HasLocalSpreadMarker
            || HasEscapeMarker(sink, rawHazards, playerId, playerXZ, nowSec, dwellEndSec, safetyMargin);
        if (selfHasSpreadOrBuster)
            return false;

        var requireAttackRange = !wouldMissSprintDeadline && combatValue.IsWithinAttackRange(targetXZ);
        var walkPreservesPrimaryAnchor = !wouldMissSprintDeadline
            && combatValue.IsActive
            && !combatValue.DidLeavePrimarySelfAnchor(playerXZ, targetXZ, landingSec);

        bool AllowsLanding(Vector2 actual, bool preferred) =>
            (wouldMissSprintDeadline || Vector2.DistanceSquared(playerXZ, actual) >= 1.5f * 1.5f)
            && (!requireAttackRange || combatValue.IsWithinAttackRange(actual))
            && !combatValue.IsInsideDirectionalParry(actual)
            && (!walkPreservesPrimaryAnchor || preferred || !combatValue.DidLeavePrimarySelfAnchor(playerXZ, actual, landingSec));

        var objectiveEffGoal = objective.EffectiveGoal;
        var objectiveHardConstraints = objective.HardConstraints;
        var preferredMask = objective.HasPreferredAm ? objective.PreferredAmHint.PreferredMask : PartyPositionMask.None;
        if (partyStack)
        {
            // Entering the stack completes the move even when the solver picked another point inside.
            var stackGain = walkDist - TeleportCastOverheadPenaltyYalms;
            if (!(stackGain >= MinTeleportGainYalms) || !PartyStackLanding.TrySelect(
                    in frame, in domain, in objectiveEffGoal, objective.GoalIsMandatory, in objectiveHardConstraints,
                    sink, allyKinematics, resolvedHazards, rawHazards, futureHazards, playerXZ,
                    MaxAllyTeleportRangeYalms, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec, out var stack))
                return false;

            var preferred = false;
            if (preferredMask != PartyPositionMask.None)
            {
                var pos = partyRoster.GetPosition(stack.AllyId);
                if (pos == PartyPosition.None)
                    foreach (ref readonly var member in party)
                        if (member.ObjectId == stack.AllyId)
                            pos = member.ResolvedPartyPosition;
                preferred = preferredMask.Matches(pos);
            }
            if (!AllowsLanding(stack.CurrentLanding, preferred) || !AllowsLanding(stack.PredictedLanding, preferred))
                return false;
            bestAllyId = stack.AllyId;
            bestGainYalms = stackGain;
            return true;
        }

        var selfPosition = partyRoster.SelfPosition != PartyPosition.None
            ? partyRoster.SelfPosition
            : frame.Player.PartyPosition;
        var groupedStackActive = IsGroupedStackMechanicActive(sink, in objectiveEffGoal, nowSec);

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL
                || m.ObjectId == playerId
                || m.IsDead == true
                || m.IsTargetable == false
                || m.PositionYalms is not { } mp)
                continue;

            var allyXZ = new Vector2(mp.X, mp.Z);
            if (Vector2.Distance(playerXZ, allyXZ) > MaxAllyTeleportRangeYalms)
                continue;

            var allyVel = Vector2.Zero;
            if (allyKinematics.TryGetKinematics(m.ObjectId, out var kin) && kin.HasValidVelocity && !kin.IsIncapacitated)
                allyVel = kin.Velocity;

            var resolvedPos = partyRoster.GetPosition(m.ObjectId);
            if (resolvedPos == PartyPosition.None)
                resolvedPos = m.ResolvedPartyPosition;
            var isPreferred = preferredMask != PartyPositionMask.None && preferredMask.Matches(resolvedPos);

            var landingXZ = allyXZ + (allyVel * TeleportLandingLeadSec);
            float gain;
            float remDist;
            var landingCost = 0f;
            var landingClearance = float.PositiveInfinity;
            if (freeEscape)
            {
                if (HasEscapeMarker(sink, rawHazards, m.ObjectId, allyXZ, nowSec, dwellEndSec, safetyMargin))
                    continue;
                var hitbox = m.HitboxRadiusYalms ?? 0.5f;
                // Both possible endpoints must be safe. Rank ties by the worse of the two.
                var sampleCount = landingXZ == allyXZ ? 1 : 2;
                var safe = true;
                for (var sample = 0; sample < sampleCount; sample++)
                {
                    var center = sample == 0 ? allyXZ : landingXZ;
                    if (!TryGetSafeEscapeLanding(in domain, resolvedHazards, rawHazards, futureHazards, playerXZ, center,
                            hitbox, MaxAllyTeleportRangeYalms, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec, out var actual,
                            allowOccupiedStart: true)
                        || !AllowsLanding(actual, isPreferred))
                    {
                        safe = false;
                        break;
                    }

                    var clearance = EvaluateMinHazardSdfOverWindow(resolvedHazards, actual, landingSec, dwellEndSec, safetyMargin, snapshotCushionSec);
                    if (!rawHazards.IsEmpty && rawHazards != resolvedHazards)
                        clearance = MathF.Min(clearance, EvaluateMinHazardSdfOverWindow(rawHazards, actual, landingSec, dwellEndSec, safetyMargin, snapshotCushionSec));
                    if (!futureHazards.IsEmpty)
                        clearance = MathF.Min(clearance, EvaluateMinHazardSdfOverWindow(futureHazards, actual, landingSec, dwellEndSec, safetyMargin, snapshotCushionSec));
                    landingClearance = MathF.Min(landingClearance, clearance);
                    landingCost = MathF.Max(landingCost, combatValue.EvaluateCost(actual, playerXZ, clearance,
                        pathLengthOverrideYalms: 0f, nowSec: landingSec));
                }
                if (!safe)
                    continue;
                gain = walkDist - TeleportCastOverheadPenaltyYalms;
                remDist = 0f;
            }
            else
            {
                if (HasEscapeMarker(sink, rawHazards, m.ObjectId, allyXZ, nowSec, dwellEndSec, safetyMargin))
                    continue;
                if (!domain.ContainsWalkable(landingXZ, landingSec)
                    || !domain.ContainsWalkable(landingXZ, dwellEndSec))
                    continue;
                if (!IsKnockbackLaunchSafe(resolvedHazards, playerXZ, landingXZ, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec: snapshotCushionSec)
                    || !IsKnockbackLaunchSafe(futureHazards, playerXZ, landingXZ, nowSec, dwellEndSec, safetyMargin, snapshotCushionSec: snapshotCushionSec))
                    continue;
                if (EvaluateMinHazardSdfOverWindow(resolvedHazards, landingXZ, landingSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f)
                    continue;
                if (!futureHazards.IsEmpty
                    && EvaluateMinHazardSdfOverWindow(futureHazards, landingXZ, landingSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f)
                    continue;
                if (IsInsideOwnerSpreadHazard(rawHazards, m.ObjectId, landingXZ, landingSec, dwellEndSec, safetyMargin))
                    continue;

                // S2：受约束模式下严禁飞向破坏强制目标/硬约束/活跃分支、落入其他小组槽位或异组分摊的队友。
                if (!IsDisplacementDestinationAllowedBySpatialConstraints(
                        in objective,
                        sink,
                        playerXZ,
                        landingXZ,
                        landingSec,
                        allowProgressTowardUnsatisfied: true))
                {
                    continue;
                }
                if (IsLandingInsideOtherSlotAnchor(sink, in objectiveEffGoal, in objectiveHardConstraints, landingXZ))
                    continue;
                if (groupedStackActive
                    && AreOppositeLightParties(selfPosition, resolvedPos)
                    && !AreMandatorySpatialConstraintsSatisfied(in objective, landingXZ, landingSec))
                {
                    continue;
                }

                var toAllyFromTarget = landingXZ - targetXZ;
                remDist = toAllyFromTarget.Length();
                var movingAwaySpeed = remDist > 1e-4f
                    ? Vector2.Dot(allyVel, toAllyFromTarget / remDist)
                    : 0f;
                var movingAwayPenalty = movingAwaySpeed > TeleportMovingAwaySpeedThresholdYps ? TeleportMovingAwayPenaltyYalms : 0f;
                var savedWalk = targetUnsafe
                    ? MathF.Max(MinTeleportGainYalms, Vector2.Distance(playerXZ, landingXZ))
                    : walkDist - remDist;
                gain = savedWalk - TeleportCastOverheadPenaltyYalms - movingAwayPenalty;
            }

            var score = gain + (isPreferred ? TeleportPreferredTieBreakBonus : 0f);
            var betterFreeEscapeTie = freeEscape
                && score == bestScore
                && (landingCost < bestLandingCost - 1e-3f
                    || (MathF.Abs(landingCost - bestLandingCost) <= 1e-3f
                        && MathF.Min(landingClearance, 10f) > MathF.Min(bestLandingClearance, 10f) + 1e-3f));
            if (score > bestScore || betterFreeEscapeTie)
            {
                bestScore = score;
                bestLandingCost = landingCost;
                bestLandingClearance = landingClearance;
                bestAllyId = m.ObjectId;
                bestGainYalms = gain;
                bestRemainingDist = remDist;
            }
        }

        if (bestAllyId == 0UL)
            return false;

        var rescuesTimeout = wouldMissSprintDeadline
            && bestGainYalms > 0f
            && (TeleportLandingLeadSec + (bestRemainingDist / moveSpeed)) <= timeUntilMandatoryMoveSec;
        var rescuesUnavoidable = targetUnsafe && bestAllyId != 0UL;
        if (bestGainYalms >= MinTeleportGainYalms || rescuesTimeout || rescuesUnavoidable)
        {
            if (rescuesUnavoidable)
                bestGainYalms = MathF.Max(bestGainYalms, MathF.Max(MinTeleportGainYalms, 8.0f));
            return true;
        }

        bestAllyId = 0UL;
        bestGainYalms = 0f;
        return false;
    }

    internal static bool TryGetSafeEscapeLanding(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 playerXZ,
        Vector2 allyXZ,
        float hitbox,
        float maxRange,
        float nowSec,
        float dwellEndSec,
        float margin,
        float cushion,
        out Vector2 landing,
        bool allowOccupiedStart = false)
    {
        landing = default;
        if (!(Vector2.DistanceSquared(playerXZ, allyXZ) <= maxRange * maxRange)
            || !domain.ContainsWalkable(allyXZ, nowSec) || !domain.ContainsWalkable(allyXZ, dwellEndSec)
            || EvaluateMinHazardSdfOverWindow(hazards, allyXZ, nowSec, dwellEndSec, margin, cushion) < 0f
            || (!futureHazards.IsEmpty && EvaluateMinHazardSdfOverWindow(futureHazards, allyXZ, nowSec, dwellEndSec, margin, cushion) < 0f)
            || (!rawHazards.IsEmpty && rawHazards != hazards && EvaluateMinHazardSdfOverWindow(rawHazards, allyXZ, nowSec, dwellEndSec, margin, cushion) < 0f))
            return false;
        var end = MovementActionCatalog.ComputeTargetDashDestination(
            new Vector3(playerXZ.X, 0f, playerXZ.Y), new Vector3(allyXZ.X, 0f, allyXZ.Y), hitbox);
        landing = new Vector2(end.X, end.Z);
        return IsSegmentSafeForTeleport(in domain, hazards, futureHazards, playerXZ, landing, nowSec, dwellEndSec, margin, cushion,
                allowOccupiedCircleExit: allowOccupiedStart)
            && (rawHazards.IsEmpty || rawHazards == hazards
                || IsSegmentSafeForTeleport(in domain, rawHazards, [], playerXZ, landing, nowSec, dwellEndSec, margin, cushion,
                    allowOccupiedCircleExit: allowOccupiedStart));
    }

    internal static bool HasEscapeMarker(
        EncounterMechanicSink? sink,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ulong entityId,
        Vector2 point,
        float nowSec,
        float dwellEndSec,
        float margin) =>
        (sink != null && (sink.HasLiveTankBusterTarget(entityId, nowSec) || sink.HasLiveSpreadOwner(entityId, nowSec)))
        || IsInsideOwnerSpreadHazard(rawHazards, entityId, point, nowSec, dwellEndSec, margin);

    private static bool IsInsideOwnerSpreadHazard(
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ulong ownerEntityId,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin)
    {
        if (ownerEntityId == 0UL)
            return false;
        for (var i = 0; i < rawHazards.Length; i++)
        {
            ref readonly var h = ref rawHazards[i];
            if (h.OwnerEntityId != ownerEntityId || h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f || h.EndSec <= fromSec || h.StartSec > toSec)
                continue;
            var t = MathF.Max(fromSec, h.StartSec);
            if (h.SignedDistanceAt(pointXZ, t) < margin)
                return true;
        }

        return false;
    }

    private static void MaybeLogTrustContext(
        ref TrustLogEdgeState logState,
        in EncounterDebugInfo encounterInfo,
        string? activeModuleName,
        string stageId,
        bool controlMove,
        in ArenaBounds arena,
        BossArenaGate arenaGate)
    {
        var session = CombatLog.Current;
        var activeFile = session?.ActiveFilePath;
        var dutyKey = encounterInfo.DutyKey ?? string.Empty;
        var scriptState = encounterInfo.ScriptState;
        var modName = activeModuleName ?? string.Empty;
        var curStage = stageId ?? string.Empty;
        var bossEngaged = arenaGate.IsBossEngaged;
        var gateAllows = arenaGate.LastAllows;
        var holeCount = arena.Kind == ArenaBoundsKind.Composite && arena.Holes.Length > 1
            ? arena.Holes.Length - 1
            : 0;

        var unchanged = logState.HasLoggedContext
            && ReferenceEquals(session, logState.LastSession)
            && string.Equals(activeFile, logState.LastFile, StringComparison.Ordinal)
            && string.Equals(dutyKey, logState.LastDutyKey, StringComparison.Ordinal)
            && scriptState == logState.LastScriptState
            && string.Equals(modName, logState.LastActiveModule, StringComparison.Ordinal)
            && string.Equals(curStage, logState.LastStageId, StringComparison.Ordinal)
            && controlMove == logState.LastControlMove
            && bossEngaged == logState.LastBossEngaged
            && gateAllows == logState.LastArenaGateAllows
            && arena.Kind == logState.LastArenaKind
            && MathF.Abs(arena.Center.X - logState.LastArenaCenter.X) <= 0.05f
            && MathF.Abs(arena.Center.Y - logState.LastArenaCenter.Y) <= 0.05f
            && MathF.Abs(arena.Param1 - logState.LastArenaP1) <= 0.05f
            && MathF.Abs(arena.Param2 - logState.LastArenaP2) <= 0.05f
            && MathF.Abs(arena.RotationRadians - logState.LastArenaRot) <= 0.01f
            && holeCount == logState.LastArenaHoleCount;

        if (unchanged)
            return;

        logState.HasLoggedContext = true;
        logState.LastSession = session;
        logState.LastFile = activeFile;
        logState.LastDutyKey = dutyKey;
        logState.LastScriptState = scriptState;
        logState.LastActiveModule = modName;
        logState.LastStageId = curStage;
        logState.LastControlMove = controlMove;
        logState.LastBossEngaged = bossEngaged;
        logState.LastArenaGateAllows = gateAllows;
        logState.LastArenaKind = arena.Kind;
        logState.LastArenaCenter = arena.Center;
        logState.LastArenaP1 = arena.Param1;
        logState.LastArenaP2 = arena.Param2;
        logState.LastArenaRot = arena.RotationRadians;
        logState.LastArenaHoleCount = holeCount;

        var arenaFields = MechanicsUnplannedHitTracker.BuildArenaFields(in arena);
        CombatLog.TrustContext(
            dutyKey.Length == 0 ? null : dutyKey,
            scriptState.ToString(),
            modName.Length == 0 ? null : modName,
            curStage.Length == 0 ? null : curStage,
            controlMove,
            bossEngaged,
            gateAllows,
            arenaFields,
            src: nameof(MechanicsCoordinator));
    }

    private static uint? FindTopHazardActionId(
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardMetadata> metas,
        Vector2 playerXZ,
        float nowSec)
    {
        uint bestActionId = 0u;
        var bestSdf = float.PositiveInfinity;
        for (var i = 0; i < hazards.Length; i++)
        {
            var aid = FindHazardActionId(metas, hazards[i].Id, i);
            if (aid == 0u)
                continue;

            var sdf = hazards[i].SignedDistanceAt(playerXZ, nowSec);
            if (!float.IsFinite(sdf))
                continue;

            if (bestActionId == 0u || sdf < bestSdf)
            {
                bestActionId = aid;
                bestSdf = sdf;
            }
        }

        return bestActionId > 0u ? bestActionId : null;
    }

    private static uint FindHazardActionId(
        ReadOnlySpan<HazardMetadata> metas,
        uint hazardId,
        int hintIndex)
    {
        // ResolvedHazards 与 MergedHazardMeta 可能因协同过滤丢弃过期危险而错位，非零 HazardId 须按 RuleId 对齐。
        if (hazardId != 0u)
        {
            if ((uint)hintIndex < (uint)metas.Length && metas[hintIndex].RuleId == hazardId)
                return metas[hintIndex].ActionId;

            for (var i = 0; i < metas.Length; i++)
            {
                if (metas[i].RuleId == hazardId)
                    return metas[i].ActionId;
            }

            return 0u;
        }

        return (uint)hintIndex < (uint)metas.Length ? metas[hintIndex].ActionId : 0u;
    }
}
