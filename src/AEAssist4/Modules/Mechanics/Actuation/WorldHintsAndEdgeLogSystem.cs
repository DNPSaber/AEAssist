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
internal static class WorldHintsAndEdgeLogSystem
{
    private const float DefaultStationCenterSafeHorizonSec = 10.0f;
    private const float DwellForecastHorizonSec = 10.0f;
    private const float DefaultBlinkTransitDurationSec = 0.08f;
    private const float DefaultDashSpeedYps = 28.0f;
    private const float MaxAllyTeleportRangeYalms = 25.0f;
    private const float MinTeleportTriggerDistYalms = 4.0f;
    private const float MinTeleportGainYalms = 3.0f;
    private const float TeleportLandingLeadSec = 0.8f;
    private const float TeleportLandingDwellSec = 1.0f;
    private const float MinTeleportLandingHorizonSec = 4.0f;
    private const float TeleportCastOverheadPenaltyYalms = 1.5f;
    private const float TeleportMovingAwaySpeedThresholdYps = 2.0f;
    private const float TeleportMovingAwayPenaltyYalms = 3.0f;
    private const float TeleportPreferredTieBreakBonus = 1.0f;
    private const float SprintMoveSpeedYalmsPerSec = 7.8f;
    private const float MovePlanEdgeDistanceYalms = 0.5f;
    private const float DashSafetyProbeHorizonSec = 1.5f;
    private const float MinSurvivalEscapeImprovementYalms = 1.5f;
    private const float MaxTransitRegressionYalms = 0.1f;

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
        IReadOnlySet<uint>? skipDashSafetyActionIds = null)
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
        var recAllyId = 0UL;
        var teleportGain = 0f;
        var teleportSafe = false;
        if (objective.IsTurretMode
            && !gate.MovementProhibited
            && (activeHazards.Length > 0 || objective.GoalIsMandatory)
            && result.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak
            && (result.RequiredMoveDistanceYalms >= MinTeleportTriggerDistYalms || wouldMissSprintDeadline || isWalkUnavoidable))
        {
            var partyRoster = perception.PartyRoster;
            var preferredAmHint = objective.PreferredAmHint;
            teleportSafe = TrySelectRecommendedTeleportAlly(
                in frame,
                in partyRoster,
                perceptionPipeline.AllyKinematics,
                in domain,
                playerXZ,
                result.TargetPoint,
                activeHazards,
                rawActiveHazards,
                futureHazards,
                nowSec,
                safetyMarginYalms,
                cushionSec,
                solverCfg.L0HorizonSafeSec,
                objective.MoveSpeedYalmsPerSec,
                wouldMissSprintDeadline,
                float.IsFinite(remainingToThreatSec) ? remainingToThreatSec : result.TimeUntilMandatoryMoveSec,
                objective.HasPreferredAm,
                in preferredAmHint,
                out recAllyId,
                out teleportGain,
                isWalkUnavoidable);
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
            && EvaluateMinHazardSdfOverWindow(activeHazards, stationCenter, nowSec, nowSec + stationHorizonSec, safetyMarginYalms, cushionSec) >= 0f
            && EvaluateMinHazardSdfOverWindow(futureHazards, stationCenter, nowSec, nowSec + stationHorizonSec, safetyMarginYalms, cushionSec) >= 0f;

        var isStationReturnPathSafe = hasStationAnchor
            && isStationCenterSafe
            && !gate.MovementProhibited
            && !solverLeavingStation
            && !gate.ManualOverrideActive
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
                isBlink: true);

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
            var movingToPositionalNow = !gate.StillnessEnforced
                && !gate.ManualOverrideActive
                && takeoverActive
                && result.NeedsMove;
            var updatedFlags = movingToPositionalNow
                ? (meleePositional.Flags | MeleePositionalFeedbackFlags.IsActivelyMovingToPositional)
                : (meleePositional.Flags & ~MeleePositionalFeedbackFlags.IsActivelyMovingToPositional);
            var updatedDirective = !movingToPositionalNow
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
        // 避免内置机制激活时 WorldHints.IsDashSafe 恒为 null 导致全职业突进误提交后被 sched.bmr.dash_blocked 拦截。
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
                        allowStrictSurvivalProgress: true);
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
                            allowStrictSurvivalProgress: true);
                    isDashSafe = safeResolved && safeRaw;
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
                        allowStrictSurvivalProgress: true);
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
                            allowStrictSurvivalProgress: true);
                    isBackdashSafe = safeResolved && safeRaw;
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
                    allowStrictSurvivalProgress: true);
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
                        allowStrictSurvivalProgress: true);
                isFixedDashSafe = safeResolved && safeRaw;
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
            ImminentSpecialMode = gate.EffectiveSpecialMode,
            ForbiddenDirectionsActive = objective.FacingPreLockActive || sink.ForbiddenDirectionsActive,
            HasActiveModule = perception.HasEncounterEngine || objective.MergedHazardCount > 0 || objective.EffectiveStillness.IsActive,
            IsTurretMode = objective.IsTurretMode,
            EffectiveMoveSpeedYalmsPerSec = objective.MoveSpeedYalmsPerSec,
            RecommendedTeleportAllyObjectId = recAllyId,
            TeleportGainYalms = teleportGain,
            IsTeleportLandingSafe = teleportSafe,
            HasActiveStationAnchor = hasStationAnchor,
            ActiveStationCenterXZ = stationCenter,
            ActiveStationRadiusYalms = stationRadius,
            IsStationAnchorCenterSafe = isStationCenterSafe,
            IsStationReturnPathSafe = isStationReturnPathSafe,
            StationDisplacedDurationMs = stationDisplacedDurationMs,
            ExpectedSafeDwellAtCurrentMs = expectedDwellCurrentMs,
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

    internal static bool IsLandingWalkable(in WalkableDomain domain, Vector2 point, float timeSec, bool isBlink) =>
        isBlink ? domain.ContainsWalkable(point, timeSec) : domain.ContainsConfirmedSlideLanding(point, timeSec);

    /// <summary>
    /// 评估位移/瞬移线段安全性（修复 P1 #5）：
    /// 严格分离「穿越路径时间窗（短）」与「落点驻留时间窗（<paramref name="landingToSec"/>）」，
    /// 防止 9.9s 后的未来机制误杀当前突进/瞬移，并按步长校验中间点可行走性。
    /// </summary>
    internal static bool IsSegmentSafeForTeleport(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float landingToSec,
        float margin,
        float snapshotCushionSec = 0f,
        bool isBlink = false,
        bool allowStrictSurvivalProgress = false)
    {
        if (!IsLandingWalkable(in domain, endXZ, fromSec, isBlink) || !IsLandingWalkable(in domain, endXZ, landingToSec, isBlink))
            return false;

        // 1. 落点在完整驻留窗 [fromSec, landingToSec] 内校验未来塌陷与危险覆盖。
        var timeSteps = Math.Clamp((int)MathF.Ceiling((landingToSec - fromSec) / 1.0f), 1, 12);
        for (var ti = 1; ti <= timeSteps; ti++)
        {
            var tCheck = fromSec + ((landingToSec - fromSec) * (ti / (float)timeSteps));
            if (!IsLandingWalkable(in domain, endXZ, tCheck, isBlink))
                return false;
        }

        var landingHazardsSafe = EvaluateMinHazardSdfOverWindow(hazards, endXZ, fromSec, landingToSec, margin, snapshotCushionSec) >= 0f
            && (futureHazards.IsEmpty
                || EvaluateMinHazardSdfOverWindow(futureHazards, endXZ, fromSec, landingToSec, margin, snapshotCushionSec) >= 0f);
        if (!landingHazardsSafe && !allowStrictSurvivalProgress)
            return false;

        // 2. Blink 瞬移豁免中间段碰撞（仅校落点与逃生单调改善）；直线突进按实际短穿越时间窗校验中间点。
        if (isBlink)
        {
            return landingHazardsSafe
                || EvaluateStrictSurvivalEscapeLanding(hazards, futureHazards, startXZ, endXZ, fromSec, landingToSec, margin, snapshotCushionSec);
        }

        var dist = Vector2.Distance(startXZ, endXZ);
        if (!float.IsFinite(dist))
            return false;
        var transitDuration = Math.Clamp(dist / DefaultDashSpeedYps, DefaultBlinkTransitDurationSec, 0.65f);
        var transitEndSec = MathF.Min(landingToSec, fromSec + transitDuration);

        if (domain.FloorGrid is { HasData: true } floorGrid && !floorGrid.IsSegmentClearOfWalls(startXZ, endXZ))
            return false;

        if (!landingHazardsSafe
            && !EvaluateStrictSurvivalEscapeLanding(hazards, futureHazards, startXZ, endXZ, fromSec, landingToSec, margin, snapshotCushionSec))
        {
            return false;
        }

        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.5f), 2, 64);
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var p = Vector2.Lerp(startXZ, endXZ, t);
            var evalSec = fromSec + ((transitEndSec - fromSec) * t);
            if (!domain.ContainsWalkable(p, evalSec))
                return false;

            if (landingHazardsSafe)
            {
                if (EvaluateMinHazardSdfOverWindow(hazards, p, fromSec, transitEndSec, margin, snapshotCushionSec) < 0f)
                    return false;
                if (!futureHazards.IsEmpty
                    && EvaluateMinHazardSdfOverWindow(futureHazards, p, fromSec, transitEndSec, margin, snapshotCushionSec) < 0f)
                {
                    return false;
                }
            }
            else
            {
                if (!AreTransitPointHazardsNonRegressing(hazards, startXZ, p, fromSec, transitEndSec, margin, snapshotCushionSec))
                    return false;
                if (!futureHazards.IsEmpty
                    && !AreTransitPointHazardsNonRegressing(futureHazards, startXZ, p, fromSec, transitEndSec, margin, snapshotCushionSec))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool EvaluateStrictSurvivalEscapeLanding(
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float toSec,
        float margin,
        float snapshotCushionSec)
    {
        var improvedAny = false;
        if (!CheckStrictSurvivalEscapeSpan(hazards, startXZ, endXZ, fromSec, toSec, margin, snapshotCushionSec, ref improvedAny))
            return false;
        if (!futureHazards.IsEmpty
            && !CheckStrictSurvivalEscapeSpan(futureHazards, startXZ, endXZ, fromSec, toSec, margin, snapshotCushionSec, ref improvedAny))
        {
            return false;
        }
        return improvedAny;
    }

    private static bool CheckStrictSurvivalEscapeSpan(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float toSec,
        float margin,
        float snapshotCushionSec,
        ref bool improvedAny)
    {
        var cushion = MathF.Max(0f, snapshotCushionSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= fromSec || (h.StartSec - cushion) > toSec)
                continue;

            var endSdf = EvaluateSingleHazardMinSdf(in h, endXZ, fromSec, toSec, margin);
            if (float.IsNaN(endSdf) || float.IsNegativeInfinity(endSdf))
                return false;
            if (endSdf >= 0f)
                continue;

            var startSdf = EvaluateSingleHazardMinSdf(in h, startXZ, fromSec, toSec, margin);
            if (float.IsNaN(startSdf) || startSdf >= 0f)
                return false;
            if (endSdf < startSdf + MinSurvivalEscapeImprovementYalms)
                return false;

            improvedAny = true;
        }

        return true;
    }

    private static bool AreTransitPointHazardsNonRegressing(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin,
        float snapshotCushionSec)
    {
        var cushion = MathF.Max(0f, snapshotCushionSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= fromSec || (h.StartSec - cushion) > toSec)
                continue;

            var pointSdf = EvaluateSingleHazardMinSdf(in h, pointXZ, fromSec, toSec, margin);
            if (float.IsNaN(pointSdf) || float.IsNegativeInfinity(pointSdf))
                return false;
            if (pointSdf >= 0f)
                continue;

            var startSdf = EvaluateSingleHazardMinSdf(in h, startXZ, fromSec, toSec, margin);
            if (float.IsNaN(startSdf) || startSdf >= 0f || pointSdf < startSdf - MaxTransitRegressionYalms)
                return false;
        }

        return true;
    }

    private static float EvaluateSingleHazardMinSdf(
        in HazardPrimitive h,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin)
    {
        var tStart = MathF.Max(fromSec, h.StartSec);
        var tEnd = MathF.Min(toSec, h.EndSec);
        return h.IsMovingOrRotating && tEnd > tStart + 1e-4f
            ? EvaluateDynamicHazardMinSdf(in h, pointXZ, tStart, tEnd, margin, out _)
            : h.SignedDistanceAt(pointXZ, tStart) - margin;
    }

    /// <summary>评估指定点在时间窗内的最小危险 SDF（显式跳过 <see cref="HazardKind.KnockbackPreImage"/>，修 P1 #6）。</summary>
    internal static float EvaluateMinHazardSdfOverWindow(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin,
        float snapshotCushionSec = 0f)
    {
        var minSdf = float.PositiveInfinity;
        var cushion = MathF.Max(0f, snapshotCushionSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= fromSec || (h.StartSec - cushion) > toSec)
                continue;

            var tStart = MathF.Max(fromSec, h.StartSec);
            var tEnd = MathF.Min(toSec, h.EndSec);
            var sdf = h.IsMovingOrRotating && tEnd > tStart + 1e-4f
                ? EvaluateDynamicHazardMinSdf(in h, pointXZ, tStart, tEnd, margin, out _)
                : h.SignedDistanceAt(pointXZ, tStart) - margin;
            if (float.IsNaN(sdf))
                return float.NegativeInfinity;
            if (sdf < minSdf)
                minSdf = sdf;
        }

        return minSdf;
    }

    /// <summary>检查给定朝向是否落入任意活跃凝视禁止弧。</summary>
    internal static bool IsDirectionInsideActiveForbiddenArc(
        float directionRad,
        ReadOnlySpan<ForbiddenFacingArc> arcs,
        float nowSec,
        in LatencyBudgetModel budget)
    {
        for (var i = 0; i < arcs.Length; i++)
        {
            ref readonly var arc = ref arcs[i];
            if (arc.HalfAngleRad <= 1e-5f)
                continue;
            var preLockSec = budget.ComputeFacingPreLockSec(arc.IsReturnStun);
            if (nowSec < arc.ActivateAtSec - preLockSec || nowSec > arc.ExpireAtSec)
                continue;
            var delta = MathF.Abs(MechanicsMath.WrapAngleRad(directionRad - arc.CenterAngleRad));
            if (delta <= arc.HalfAngleRad)
                return true;
        }

        return false;
    }

    private static bool IsTargetReachableOrSatisfiesMandatory(
        in WalkableDomain domain,
        in CombatObjectiveFrameOutput objective,
        Vector2 pointXZ,
        float nowSec)
    {
        if (domain.FloorGrid is not { HasData: true, HasConnectivity: true } floorGrid)
            return true;
        if (!floorGrid.TryWorldToCell(pointXZ, out var gx, out var gz))
            return true;

        var reach = floorGrid.ReachabilityMap[(gz * DynamicFloorGrid.GridSide) + gx];
        if (reach != FloorReachability.DisconnectedIsland)
            return true;

        return objective.GoalIsMandatory
            && objective.HardConstraints.IsAllSatisfiedAt(pointXZ, inActiveStationAnchor: true, nowSec);
    }

    private static bool AreMandatorySpatialConstraintsSatisfied(
        in CombatObjectiveFrameOutput objective,
        Vector2 pointXZ,
        float nowSec)
    {
        if (objective.GoalIsMandatory && !objective.EffectiveGoal.IsSatisfiedAt(pointXZ, inActiveStationAnchor: true))
            return false;

        var hc = objective.HardConstraints;
        for (var i = 0; i < hc.Count; i++)
        {
            var entry = hc[i];
            if (entry.Priority < HardConstraintPriority.High)
                continue;
            if (entry.HasForbiddenFacingArc && entry.EnforcePositionOutsideFacingArc)
            {
                var rel = pointXZ - entry.FacingSourcePosition;
                if (rel.LengthSquared() > 1e-4f)
                {
                    var ang = MechanicsMath.FacingFromDirection(rel);
                    if (MathF.Abs(MechanicsMath.AngleDelta(entry.ForbiddenFacingArc.CenterAngleRad, ang)) <= entry.ForbiddenFacingArc.HalfAngleRad)
                        return false;
                }
            }
            if (entry.Goal.Kind != GoalKind.None
                && !entry.Goal.IsSatisfiedAt(pointXZ, inActiveStationAnchor: true))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreActiveBranchesSatisfied(
        EncounterMechanicSink sink,
        in CombatObjectiveFrameOutput objective,
        Vector2 pointXZ)
    {
        var mask = sink.ActiveBranchMask != 0 ? sink.ActiveBranchMask : objective.ChoreographyBranchMask;
        if (mask == 0)
            return true;

        var useChoreo = sink.ActiveBranchMask == 0 && objective.HasChoreographyBranchRegions;
        var regions = sink.BranchRegions;
        for (var b = 0; b < 8; b++)
        {
            if ((mask & (1 << b)) == 0)
                continue;
            if (useChoreo)
            {
                if (objective.ChoreographyBranchRegions[b].DistanceToSafeRegion(pointXZ) > 0.05f)
                    return false;
            }
            else if (b < regions.Length && regions[b].DistanceToSafeRegion(pointXZ) > 0.05f)
            {
                return false;
            }
        }

        return true;
    }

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

    private static float EvaluateDynamicHazardMinSdf(
        in HazardPrimitive h,
        Vector2 pointXZ,
        float tStart,
        float tEnd,
        float margin,
        out float firstHitSec)
    {
        firstHitSec = tEnd;
        var span = tEnd - tStart;
        var steps = Math.Clamp((int)MathF.Ceiling(span / 0.15f), 2, 32);
        var minSdf = float.PositiveInfinity;
        for (var s = 0; s <= steps; s++)
        {
            var t = tStart + (span * (s / (float)steps));
            var sdf = h.SignedDistanceAt(pointXZ, t) - margin;
            if (float.IsNaN(sdf))
            {
                firstHitSec = t;
                return float.NegativeInfinity;
            }
            if (sdf < 0f && t < firstHitSec)
                firstHitSec = t;
            if (sdf < minSdf)
                minSdf = sdf;
        }

        return minSdf;
    }

    private static bool TrySelectRecommendedTeleportAlly(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        AllyKinematicsTracker allyKinematics,
        in WalkableDomain domain,
        Vector2 playerXZ,
        Vector2 targetXZ,
        ReadOnlySpan<HazardPrimitive> resolvedHazards,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        float nowSec,
        float safetyMargin,
        float snapshotCushionSec,
        float solverHorizonSec,
        float moveSpeed,
        bool wouldMissSprintDeadline,
        float timeUntilMandatoryMoveSec,
        bool hasPreferredMask,
        in PreferredAmAlliesHint preferredHint,
        out ulong bestAllyId,
        out float bestGainYalms,
        bool isWalkUnavoidable = false)
    {
        bestAllyId = 0UL;
        bestGainYalms = 0f;
        var bestScore = float.NegativeInfinity;
        var bestLandingXZ = Vector2.Zero;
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

            var landingXZ = allyXZ + (allyVel * TeleportLandingLeadSec);
            if (!domain.ContainsWalkable(landingXZ, landingSec)
                || !domain.ContainsWalkable(landingXZ, dwellEndSec))
                continue;
            if (EvaluateMinHazardSdfOverWindow(resolvedHazards, landingXZ, landingSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f)
                continue;
            if (!futureHazards.IsEmpty
                && EvaluateMinHazardSdfOverWindow(futureHazards, landingXZ, landingSec, dwellEndSec, safetyMargin, snapshotCushionSec) < 0f)
                continue;
            if (IsInsideOwnerSpreadHazard(rawHazards, m.ObjectId, landingXZ, landingSec, dwellEndSec, safetyMargin))
                continue;

            var toAllyFromTarget = landingXZ - targetXZ;
            var remDist = toAllyFromTarget.Length();
            var movingAwaySpeed = remDist > 1e-4f
                ? Vector2.Dot(allyVel, toAllyFromTarget / remDist)
                : 0f;

            var movingAwayPenalty = movingAwaySpeed > TeleportMovingAwaySpeedThresholdYps ? TeleportMovingAwayPenaltyYalms : 0f;
            var gain = targetUnsafe
                ? MathF.Max(MinTeleportGainYalms, Vector2.Distance(playerXZ, landingXZ))
                    - TeleportCastOverheadPenaltyYalms
                    - movingAwayPenalty
                : walkDist
                    - remDist
                    - TeleportCastOverheadPenaltyYalms
                    - movingAwayPenalty;

            var resolvedPos = partyRoster.GetPosition(m.ObjectId);
            if (resolvedPos == PartyPosition.None)
                resolvedPos = m.ResolvedPartyPosition;
            var isPreferred = hasPreferredMask
                && preferredHint.PreferredMask != PartyPositionMask.None
                && preferredHint.PreferredMask.Matches(resolvedPos);

            var score = gain + (isPreferred ? TeleportPreferredTieBreakBonus : 0f);
            if (score > bestScore)
            {
                bestScore = score;
                bestAllyId = m.ObjectId;
                bestGainYalms = gain;
                bestLandingXZ = landingXZ;
            }
        }

        if (bestAllyId == 0UL)
            return false;

        var rescuesTimeout = wouldMissSprintDeadline
            && bestGainYalms > 0f
            && (TeleportLandingLeadSec + (Vector2.Distance(bestLandingXZ, targetXZ) / MathF.Max(0.1f, moveSpeed))) <= timeUntilMandatoryMoveSec;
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
        var count = Math.Min(hazards.Length, metas.Length);
        uint bestActionId = 0u;
        var bestSdf = float.PositiveInfinity;
        for (var i = 0; i < count; i++)
        {
            var aid = metas[i].ActionId;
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
}
