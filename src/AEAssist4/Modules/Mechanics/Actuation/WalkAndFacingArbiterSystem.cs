using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>
/// 步行与锁向仲裁系统（纯静态无状态、零堆分配）：
/// 汇总急停、冻结防冻、位移预转向、凝视/强制移动/回返锁向优先级与 StopFlush 承诺，构造 <see cref="MicroMovementRequest"/>。
/// </summary>
internal static class WalkAndFacingArbiterSystem
{
    private const float EmergencyArrivalToleranceYalms = 0.08f;

    /// <summary>统一判定当前帧是否属于非危险贴近/身位微调/软漂移/返场位移意图（仲裁器与执行桥共享唯一真源）。</summary>
    internal static bool IsNonHazardApproachOrDrift(
        in CombatObjectiveFrameOutput objective,
        bool hasActiveHazardOrBranch,
        float? effectiveLockedFacingRad) =>
        objective.IntentKind is MicroIntentKind.CombatRangeApproach
            or MicroIntentKind.SoftChoreographyDrift
            or MicroIntentKind.CalmPositionalSteer
            or MicroIntentKind.MobilityReEngageOnly
        && !hasActiveHazardOrBranch
        && !objective.GoalIsMandatory
        && !effectiveLockedFacingRad.HasValue;

    /// <summary>计算单帧微移动与朝向锁定请求（无状态兼容重载）。</summary>
    public static MicroMovementRequest BuildMicroRequest(
        in PerceptionFrameSnapshot perception,
        in CombatObjectiveFrameOutput objective,
        in TacticalSolveFrameOutput solveOut,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        in LatencyBudgetModel latencyBudget,
        in GuardGateOutput gate,
        in MechanicsActuationOutput actuationOut,
        bool controlMove,
        bool takeoverActive,
        bool hasActiveHazardOrBranch,
        bool hasActiveBranchMask,
        bool mobilityRequestedPreFacing,
        bool holdPositionForPreFacing,
        float? effectiveLockedFacingRad,
        float safetyMarginYalms)
    {
        var orbitState = default(FreezingOrbitState);
        return BuildMicroRequest(
            in perception,
            in objective,
            in solveOut,
            in domain,
            activeHazards,
            forbiddenArcs,
            in latencyBudget,
            in gate,
            in actuationOut,
            controlMove,
            takeoverActive,
            hasActiveHazardOrBranch,
            hasActiveBranchMask,
            mobilityRequestedPreFacing,
            holdPositionForPreFacing,
            effectiveLockedFacingRad,
            safetyMarginYalms,
            ref orbitState);
    }

    /// <summary>计算单帧微移动与朝向锁定请求（支持持久化冻结防冻移动方向兼容重载）。</summary>
    public static MicroMovementRequest BuildMicroRequest(
        in PerceptionFrameSnapshot perception,
        in CombatObjectiveFrameOutput objective,
        in TacticalSolveFrameOutput solveOut,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        in LatencyBudgetModel latencyBudget,
        in GuardGateOutput gate,
        in MechanicsActuationOutput actuationOut,
        bool controlMove,
        bool takeoverActive,
        bool hasActiveHazardOrBranch,
        bool hasActiveBranchMask,
        bool mobilityRequestedPreFacing,
        bool holdPositionForPreFacing,
        float? effectiveLockedFacingRad,
        float safetyMarginYalms,
        ref Vector2 preferredDir)
    {
        var orbitState = new FreezingOrbitState { PreferredDir = preferredDir };
        var req = BuildMicroRequest(
            in perception,
            in objective,
            in solveOut,
            in domain,
            activeHazards,
            forbiddenArcs,
            in latencyBudget,
            in gate,
            in actuationOut,
            controlMove,
            takeoverActive,
            hasActiveHazardOrBranch,
            hasActiveBranchMask,
            mobilityRequestedPreFacing,
            holdPositionForPreFacing,
            effectiveLockedFacingRad,
            safetyMarginYalms,
            ref orbitState);
        preferredDir = orbitState.PreferredDir;
        return req;
    }

    /// <summary>计算单帧微移动与朝向锁定请求（支持持久化冻结防冻局部绕圈状态）。</summary>
    public static MicroMovementRequest BuildMicroRequest(
        in PerceptionFrameSnapshot perception,
        in CombatObjectiveFrameOutput objective,
        in TacticalSolveFrameOutput solveOut,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        in LatencyBudgetModel latencyBudget,
        in GuardGateOutput gate,
        in MechanicsActuationOutput actuationOut,
        bool controlMove,
        bool takeoverActive,
        bool hasActiveHazardOrBranch,
        bool hasActiveBranchMask,
        bool mobilityRequestedPreFacing,
        bool holdPositionForPreFacing,
        float? effectiveLockedFacingRad,
        float safetyMarginYalms,
        ref FreezingOrbitState orbitState)
    {
        if (!controlMove)
            return MicroMovementRequest.None;

        var nowSec = perception.NowSec;
        var playerPos3D = perception.PlayerPos3D;
        var playerXZ = perception.PlayerXZ;
        var result = solveOut.Result;
        var goal = objective.SolverGoal;

        var emergencyVeto = result.Regime == CasterMovementRegime.EmergencyBreak
            || result.MustInterruptCast
            || result.SlackToDeadlineSec < 0f;
        var reqNeedStop = !emergencyVeto
            && objective.HasCommitment
            && objective.Commitment.NeedStopBeforeNextCast
            && objective.Commitment.PlannedNextCastMs > 0;
        var reqMarginMs = reqNeedStop ? objective.Commitment.StopFlushMarginMs : 60;
        var reqPlannedCastMs = reqNeedStop ? objective.Commitment.PlannedNextCastMs : 0;

        var isHardDanger = solveOut.PlayerInDangerHint
            || (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(playerXZ))
            || result.Tier == SolveTier.Unavoidable;
        var willMoveThisFrame = !gate.StillnessEnforced && (objective.IsTurretMode ? result.MovePermittedNow : result.NeedsMove);

        var preferFacingOverMove = mobilityRequestedPreFacing;
        if (!preferFacingOverMove && effectiveLockedFacingRad is { } lockedFace && float.IsFinite(lockedFace))
        {
            if (objective.TemporalAnchorLocked || objective.ForcedMarchLocked)
            {
                preferFacingOverMove = true;
            }
            else if (objective.GazeFacingLocked)
            {
                if (!willMoveThisFrame || !isHardDanger)
                {
                    preferFacingOverMove = true;
                }
                else
                {
                    var moveDelta = result.NextWaypoint - playerXZ;
                    if (moveDelta.LengthSquared() <= 1e-4f
                        || WorldHintsAndEdgeLogSystem.IsDirectionInsideActiveForbiddenArc(
                            MathF.Atan2(moveDelta.X, moveDelta.Y),
                            forbiddenArcs,
                            nowSec,
                            in latencyBudget))
                    {
                        preferFacingOverMove = true;
                    }
                }
            }
        }

        var isNonHazardApproachOrDrift = IsNonHazardApproachOrDrift(in objective, hasActiveHazardOrBranch, effectiveLockedFacingRad);

        if (gate.StillnessEnforced)
        {
            return new MicroMovementRequest(
                IsActive: false,
                HasActiveHazard: true,
                TargetPoint3D: playerPos3D,
                LockedFacingRad: effectiveLockedFacingRad,
                AllowMoveWhileCasting: false,
                IsTurretMode: objective.IsTurretMode,
                AllowEmergencyBreak: false,
                HoldPosition: true,
                PreferFacingOverMove: preferFacingOverMove,
                IntentKind: MicroIntentKind.HazardAvoidance);
        }

        var mustYieldFreezingMove = result.NeedsMove && !isNonHazardApproachOrDrift;
        if (gate.EffectiveSpecialMode == WorldSpecialMode.Freezing
            && !mustYieldFreezingMove
            && StopAndGuardGateSystem.TryPickContinuousMoveTarget(
                in domain,
                activeHazards,
                playerXZ,
                nowSec,
                safetyMarginYalms,
                ref orbitState,
                out var freezeMoveTarget,
                hasCombatTarget: objective.EffectiveCombatValue.IsActive && objective.EffectiveCombatValue.HasCombatTarget,
                combatTargetXZ: objective.EffectiveCombatValue.TargetPositionXZ,
                combatMaxRangeYalms: objective.EffectiveCombatValue.EffectiveMaxAttackRangeYalms))
        {
            return new MicroMovementRequest(
                IsActive: true,
                HasActiveHazard: true,
                TargetPoint3D: new Vector3(freezeMoveTarget.X, playerPos3D.Y, freezeMoveTarget.Y),
                LockedFacingRad: effectiveLockedFacingRad,
                AllowMoveWhileCasting: true,
                IsTurretMode: objective.IsTurretMode,
                AllowEmergencyBreak: true,
                HoldPosition: false,
                PreferFacingOverMove: preferFacingOverMove,
                IntentKind: MicroIntentKind.HazardAvoidance);
        }

        if (takeoverActive && actuationOut.RequestStopMove)
        {
            return new MicroMovementRequest(
                IsActive: false,
                HasActiveHazard: true,
                TargetPoint3D: playerPos3D,
                LockedFacingRad: effectiveLockedFacingRad,
                AllowMoveWhileCasting: false,
                IsTurretMode: objective.IsTurretMode,
                AllowEmergencyBreak: false,
                HoldPosition: true,
                PreferFacingOverMove: preferFacingOverMove,
                IntentKind: MicroIntentKind.HazardAvoidance);
        }

        // 到点预转向期冻结步行以确保朝向收敛；提前预转向引导期不强锁 HoldPosition（修 P1 #8）。
        if (mobilityRequestedPreFacing && holdPositionForPreFacing && effectiveLockedFacingRad.HasValue)
        {
            return new MicroMovementRequest(
                IsActive: false,
                HasActiveHazard: true,
                TargetPoint3D: playerPos3D,
                LockedFacingRad: effectiveLockedFacingRad,
                AllowMoveWhileCasting: false,
                IsTurretMode: objective.IsTurretMode,
                AllowEmergencyBreak: result.PlannedMobility.IsSurvivalMandatory,
                HoldPosition: true,
                PreferFacingOverMove: true,
                IntentKind: MicroIntentKind.ForcedFacingOrLock);
        }

        if (takeoverActive)
        {
            // 平静帧身位步行采用角度扇区到达停步（4.5° 保持区），禁止为了追逐单个理想点而 0.08y 反复抖动。
            if (objective.IsCalmPositionalSteer
                && !hasActiveHazardOrBranch
                && !objective.GoalIsMandatory
                && !effectiveLockedFacingRad.HasValue
                && objective.EffectiveCombatValue.IsActive
                && objective.EffectiveCombatValue.IsMelee
                && objective.EffectiveCombatValue.IsWithinAttackRange(playerXZ))
            {
                var primarySatisfied = objective.EffectiveCombatValue.DesiredPositional != PositionalSide.Any
                    && objective.EffectiveCombatValue.IsWithinSatisfiedPositionalSector(playerXZ);
                var secondarySatisfied = objective.EffectiveCombatValue.DesiredPositional == PositionalSide.Any
                    && objective.EffectiveCombatValue.SecondaryPositional != PositionalSide.Any
                    && objective.EffectiveCombatValue.IsWithinLegalSecondaryPositionalSector(playerXZ);
                if (primarySatisfied || secondarySatisfied)
                    return MicroMovementRequest.None;
            }

            var needsTightMeleeArrival = objective.EffectiveCombatValue.IsActive
                && objective.EffectiveCombatValue.IsMelee
                && objective.EffectiveCombatValue.HasCombatTarget
                && (!objective.EffectiveCombatValue.IsWithinAttackRange(playerXZ) || objective.MeleeApproachTuckActive);
            var tightGoalDeadband = objective.EffectiveArrivalToleranceYalms;
            var emergencyTol = willMoveThisFrame
                ? ((isHardDanger || needsTightMeleeArrival)
                    ? EmergencyArrivalToleranceYalms
                    : (tightGoalDeadband > 0f ? tightGoalDeadband : (float?)null))
                : (float?)null;
            var effectiveIntentKind = isNonHazardApproachOrDrift
                ? objective.IntentKind
                : (effectiveLockedFacingRad.HasValue && !hasActiveHazardOrBranch && !objective.GoalIsMandatory
                    ? MicroIntentKind.ForcedFacingOrLock
                    : MicroIntentKind.HazardAvoidance);
            var microRequest = MicroMovementRequest.FromSolverResult(
                in result,
                playerPos3D.Y,
                hasActiveHazard: !isNonHazardApproachOrDrift,
                lockedFacingRad: effectiveLockedFacingRad,
                isTurretMode: objective.IsTurretMode,
                needStopBeforeNextCast: reqNeedStop,
                stopFlushMarginMs: reqMarginMs,
                plannedNextCastMs: reqPlannedCastMs,
                holdPosition: !willMoveThisFrame && (hasActiveHazardOrBranch || objective.GoalIsMandatory || effectiveLockedFacingRad.HasValue),
                arrivalToleranceYalms: emergencyTol,
                preferFacingOverMove: preferFacingOverMove,
                intentKind: effectiveIntentKind);
            // 非危险步行（平静身位/超距贴近/软漂移）严禁打断读条或强行穿插紧急断条；
            // 注意 MovementArbiter.DriveMicroMovement 将 AllowMoveWhileCasting 作为一般放行门，仅在读条中收紧为 false。
            if (isNonHazardApproachOrDrift)
                microRequest = microRequest with
                {
                    AllowMoveWhileCasting = !objective.IsCasting && microRequest.AllowMoveWhileCasting,
                    AllowEmergencyBreak = false
                };
            // 移动打断类引导/定身态（如天地人/默想）在面对真实危险区/强制目标时必须放行打破引导求生，
            // 仅对无危险平静身位/贴近/软漂移保持冻结。
            if (objective.IsMovementCancellingChannelActive && !isNonHazardApproachOrDrift && willMoveThisFrame)
                microRequest = microRequest with { AllowEmergencyBreak = true };
            if (microRequest.IsActive && !microRequest.AllowEmergencyBreak
                && objective.IsTurretMode && objective.IsCasting
                && gate.EffectiveSpecialMode != WorldSpecialMode.Freezing
                && (domain.Arena.IsUnbounded || domain.Arena.ContainsPlayer(playerXZ))
                && CanFinishCastBeforeWalk(objective.PlayerState, in result, activeHazards, nowSec,
                    safetyMarginYalms + solveOut.EffectiveExtraClearanceYalms, in latencyBudget))
            {
                // Keep ownership so the arbiter stops a walk left over from the previous frame.
                microRequest = microRequest with { IsActive = false, AllowMoveWhileCasting = false, HoldPosition = true };
            }
            return microRequest;
        }

        if (isNonHazardApproachOrDrift
            && objective.IsMobilityReEngageOnly
            && result.PlanNeedsMove
            && perception.IsFrameExecutable
            && !hasActiveHazardOrBranch
            && !hasActiveBranchMask
            && activeHazards.IsEmpty
            && forbiddenArcs.IsEmpty
            && !effectiveLockedFacingRad.HasValue
            && !mobilityRequestedPreFacing
            && !reqNeedStop
            && !HasMovementConstraint(in objective, in solveOut, in gate, in actuationOut)
            && IsIdleCorridorFloorConflict(in domain, playerXZ, nowSec))
        {
            return new MicroMovementRequest(
                IsActive: false,
                HasActiveHazard: false,
                TargetPoint3D: playerPos3D,
                AllowMoveWhileCasting: false,
                IsTurretMode: objective.IsTurretMode,
                FloorConstraint: perception.InCombat
                    ? MicroFloorConstraint.CombatNavexOnly
                    : MicroFloorConstraint.RequireVerifiedPath,
                IntentKind: MicroIntentKind.IdleFloorHold);
        }

        if (!isNonHazardApproachOrDrift
            && (result.PlanNeedsMove
                || (objective.GoalIsMandatory && !goal.IsSatisfiedAt(playerXZ, objective.PlayerState.HasActiveStationAnchor))
                || hasActiveBranchMask
                || CombatObjectiveBuilder.IsPointInsideAnyHazard(
                    activeHazards,
                    playerXZ,
                    nowSec,
                    safetyMarginYalms + solveOut.EffectiveExtraClearanceYalms + 1.5f)))
        {
            var isIdleFloorOnlyContext = result.PlanNeedsMove && perception.IsFrameExecutable
                && !hasActiveHazardOrBranch && !hasActiveBranchMask && activeHazards.IsEmpty
                && forbiddenArcs.IsEmpty && !effectiveLockedFacingRad.HasValue && !mobilityRequestedPreFacing
                && !reqNeedStop && !HasMovementConstraint(in objective, in solveOut, in gate, in actuationOut);
            // 仅脚下采样不通过时，约束后续路径来源，不能虚报危险或持续占用移动；战斗态仅放行给 CombatPositioning 核验路点。
            if (isIdleFloorOnlyContext
                && (IsIdleCorridorFloorConflict(in domain, playerXZ, nowSec)
                    || (!perception.InCombat && CanYieldSlopeCorrection(in domain, in result, playerXZ))))
            {
                return new MicroMovementRequest(
                    IsActive: false,
                    HasActiveHazard: false,
                    TargetPoint3D: playerPos3D,
                    AllowMoveWhileCasting: false,
                    IsTurretMode: objective.IsTurretMode,
                    FloorConstraint: perception.InCombat
                        ? MicroFloorConstraint.CombatNavexOnly
                        : MicroFloorConstraint.RequireVerifiedPath,
                    IntentKind: MicroIntentKind.IdleFloorHold);
            }

            var isExemptableIdleFloorHold = isIdleFloorOnlyContext
                && !perception.InCombat
                && domain.Arena.IsUnbounded
                && domain.LearnedDeathwall.IsUnbounded;
            return new MicroMovementRequest(
                IsActive: false,
                HasActiveHazard: !isExemptableIdleFloorHold,
                TargetPoint3D: playerPos3D,
                LockedFacingRad: effectiveLockedFacingRad,
                AllowMoveWhileCasting: false,
                IsTurretMode: objective.IsTurretMode,
                AllowEmergencyBreak: false,
                NeedStopBeforeNextCast: reqNeedStop,
                StopFlushMarginMs: reqMarginMs,
                PlannedNextCastMs: reqPlannedCastMs,
                HoldPosition: true,
                PreferFacingOverMove: preferFacingOverMove,
                FloorConstraint: isExemptableIdleFloorHold
                    ? MicroFloorConstraint.IdleFloorOnlyHold
                    : MicroFloorConstraint.None,
                IntentKind: isIdleFloorOnlyContext
                    ? MicroIntentKind.IdleFloorHold
                    : MicroIntentKind.HazardAvoidance);
        }

        return MicroMovementRequest.None;
    }

    private static bool CanFinishCastBeforeWalk(
        in SolverPlayerState player, in SolverResult result, ReadOnlySpan<HazardPrimitive> hazards,
        float nowSec, float margin, in LatencyBudgetModel latencyBudget)
    {
        var remaining = player.RemainingCastSec;
        if (!player.SlidecastWindowActive || !(remaining > 0f) || !(player.CurrentCastTotalSec >= remaining)
            || !(player.MoveSpeedYalmsPerSec > 0f) || result.SlidecastStepsPlanned > 1
            || !(result.SlackToDeadlineSec > remaining) || !(result.TimeUntilMandatoryMoveSec > remaining))
            return false;

        // Spend only the gap after the cast. Longer routes still need the slidecast window.
        var stopMargin = MathF.Max(player.StopFlushMarginSec, MovementArbiter.DefaultStopFlushMarginMs * 0.001f);
        var gap = player.EffectiveGcdSec - player.CurrentCastTotalSec - stopMargin;
        var distance = MathF.Max(result.PathLengthYalms, Vector2.Distance(player.Position, result.TargetPoint));
        var travel = MathF.Max(result.EstimatedTravelSec, distance / player.MoveSpeedYalmsPerSec);
        if (!(travel <= gap))
            return false;

        // Solver slack already includes travel. Check fresh hazards independently through arrival.
        var exitMargin = latencyBudget.ComputeExitMarginSec(willStopAtGoal: true);
        if (result.EarliestThreatSec <= nowSec + remaining + travel + exitMargin)
            return false;
        return !CombatObjectiveBuilder.IsPointInsideAnyHazard(hazards, player.Position, nowSec, margin,
            horizonSec: remaining + travel, snapshotCushionSec: exitMargin);
    }

    private static bool CanYieldSlopeCorrection(in WalkableDomain domain, in SolverResult result, Vector2 playerXZ)
    {
        if (!domain.Arena.IsUnbounded || !domain.LearnedDeathwall.IsUnbounded
            || domain.CorridorPatch is not { } corridor || domain.FloorGrid is not { HasData: true } floor)
            return false;

        // 冷启动可能先走精修或应急分支，不能要求已有 L0 安全目标。
        if (!result.NeedsMove || result.Tier is not (SolveTier.L0Analytic or SolveTier.L2AnalyticRefined or SolveTier.Unavoidable))
            return false;

        if (floor.ContainsConfirmedReachableWalkable(playerXZ, true))
            return true;

        // 走廊一步可能跨过完整的动态地格。用走廊判断邻接，用地格逐步核验沿途地面和墙。
        var next = result.NextWaypoint;
        if (!corridor.TryWorldToCell(playerXZ, out var px, out var pz)
            || !corridor.TryWorldToCell(next, out var nx, out var nz)
            || corridor.GetCellState(playerXZ) != WalkableCellState.Blocked
            || Math.Abs(px - nx) > 1 || Math.Abs(pz - nz) > 1)
            return false;

        return corridor.GetCellState(next) == WalkableCellState.Walkable
            && floor.ContainsConfirmedReachableWalkable(next, true)
            && floor.CanExitToConfirmedFloor(playerXZ, next);
    }

    private static bool IsIdleCorridorFloorConflict(in WalkableDomain domain, Vector2 playerXZ, float nowSec) =>
        domain.Arena.IsUnbounded && domain.LearnedDeathwall.IsUnbounded
        && (domain.CorridorPatch is null || domain.CorridorPatch.ContainsWalkable(playerXZ, nowSec))
        && domain.FloorGrid is { HasData: true } floor && !floor.ContainsReachableWalkable(playerXZ, true);

    // 脱战后仍存在的驻留价值区（如黑魔纹）本身不要求站定。强制目标、位移和施法约束仍优先。
    private static bool HasMovementConstraint(
        in CombatObjectiveFrameOutput objective, in TacticalSolveFrameOutput solve,
        in GuardGateOutput gate, in MechanicsActuationOutput actuation)
    {
        if (solve.PlayerInDangerHint || solve.FutureHazardCount != 0 || objective.MergedHazardCount != 0
            || objective.GoalIsMandatory || objective.SolverGoal.Kind != GoalKind.None
            || objective.SolverGoal.HasIslandOrStateRequirement || !objective.HardConstraints.IsEmpty
            || objective.HasActiveUnexemptLocalKnockback || objective.EffectiveNextKnockbackInSec.HasValue
            || objective.AntiKnockbackPlan != AntiKnockbackPlanMode.None)
            return true;

        if (objective.EffectiveStillness.IsActive || gate.EffectiveSpecialMode != WorldSpecialMode.None
            || gate.MovementProhibited || objective.FacingPreLockActive || objective.MisdirectionActive
            || solve.Result.PlannedMobility.HasAction || objective.HasActiveMobilityLease
            || objective.IsCasting || objective.IsMovementCancellingChannelActive)
            return true;

        return actuation.State != MechanicsActuationState.Idle || actuation.RequestStopMove
            || actuation.RequestHoldCasts || actuation.HasPendingDutyAction || actuation.DidInteractThisFrame;
    }

    private const float ObliqueGazeMinWindowRad = 5f * (MathF.PI / 180f);
    private const int MaxObliqueForbiddenSegments = 32;

    private struct AngleSegment
    {
        public float Min;
        public float Max;
    }

    /// <summary>
    /// 凝视斜向安全朝向求解（移植自 BossModReborn <c>SmartRotationTweak.GetSafeRotation</c>，零堆分配）：
    /// 将活跃凝视禁向弧段与目标正面攻击锥（默认 ±90°）求交集，允许玩家在保证避开凝视的同时斜向维持输出。
    /// 若正面锥内无 ≥5° 安全窗口，则回退至全圆周最宽安全弧段中点。
    /// </summary>
    internal static bool TrySolveObliqueGazeFacing(
        float currentFacingRad,
        float? preferredFacingRad,
        float preferredHalfWidthRad,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        float nowSec,
        float minTimeToAvoidSec,
        out float safeFacingRad)
    {
        safeFacingRad = currentFacingRad;
        if (forbiddenArcs.IsEmpty)
        {
            if (preferredFacingRad is { } pref && float.IsFinite(pref))
            {
                var diff = MechanicsMath.WrapAngleRad(currentFacingRad - pref);
                if (MathF.Abs(diff) >= preferredHalfWidthRad)
                {
                    safeFacingRad = MechanicsMath.WrapAngleRad(pref);
                    return true;
                }
            }
            return false;
        }

        var midpoint = preferredFacingRad is { } p && float.IsFinite(p) ? p : 0f;
        var currentOffset = MechanicsMath.WrapAngleRad(currentFacingRad - midpoint);
        var deadline = nowSec + MathF.Max(0f, minTimeToAvoidSec);

        Span<AngleSegment> segments = stackalloc AngleSegment[MaxObliqueForbiddenSegments];
        var segCount = 0;
        for (var i = 0; i < forbiddenArcs.Length; i++)
        {
            ref readonly var d = ref forbiddenArcs[i];
            if (d.ActivateAtSec > deadline || d.ExpireAtSec <= nowSec)
                continue;

            var center = MechanicsMath.WrapAngleRad(d.CenterAngleRad - midpoint);
            var min = center - d.HalfAngleRad;
            var max = center + d.HalfAngleRad;
            if (min < -MathF.PI)
            {
                InsertMergedSegment(segments, ref segCount, min + MathF.Tau, MathF.PI);
                min = -MathF.PI;
            }
            if (max > MathF.PI)
            {
                InsertMergedSegment(segments, ref segCount, -MathF.PI, max - MathF.Tau);
                max = MathF.PI;
            }
            InsertMergedSegment(segments, ref segCount, min, max);
        }

        if (segCount == 0)
        {
            if (preferredFacingRad.HasValue && MathF.Abs(currentOffset) >= preferredHalfWidthRad)
            {
                safeFacingRad = MechanicsMath.WrapAngleRad(midpoint);
                return true;
            }
            return false;
        }

        if (preferredFacingRad.HasValue && MathF.Abs(currentOffset) >= preferredHalfWidthRad)
        {
            if (!ContainsAngle(segments[..segCount], 0f))
            {
                safeFacingRad = MechanicsMath.WrapAngleRad(midpoint);
                return true;
            }
        }
        else if (!ContainsAngle(segments[..segCount], currentOffset))
        {
            return false;
        }

        if (preferredFacingRad.HasValue && preferredHalfWidthRad > 0f)
        {
            var coneMin = -MathF.Min(preferredHalfWidthRad, MathF.PI);
            var coneMax = MathF.Min(preferredHalfWidthRad, MathF.PI);
            var first = -1;
            var intersectCount = 0;
            for (var i = 0; i < segCount; i++)
            {
                if (segments[i].Max <= coneMin || segments[i].Min >= coneMax)
                    continue;
                if (first < 0)
                    first = i;
                intersectCount++;
            }

            if (intersectCount == 0)
            {
                safeFacingRad = MechanicsMath.WrapAngleRad(midpoint);
                return true;
            }

            var bestWidth = MathF.Max(segments[first].Min, coneMin) - coneMin;
            var bestMid = 0.5f * (coneMin + MathF.Max(segments[first].Min, coneMin));
            for (var i = 1; i < intersectCount; i++)
            {
                var lo = segments[first + i - 1].Max;
                var hi = segments[first + i].Min;
                var w = hi - lo;
                if (w > bestWidth)
                {
                    bestWidth = w;
                    bestMid = 0.5f * (lo + hi);
                }
            }
            var tailLo = MathF.Min(segments[first + intersectCount - 1].Max, coneMax);
            var tailW = coneMax - tailLo;
            if (tailW > bestWidth)
            {
                bestWidth = tailW;
                bestMid = 0.5f * (tailLo + coneMax);
            }

            if (bestWidth >= ObliqueGazeMinWindowRad)
            {
                safeFacingRad = MechanicsMath.WrapAngleRad(midpoint + bestMid);
                return true;
            }
        }

        var fullBestWidth = (segments[0].Min + MathF.Tau) - segments[segCount - 1].Max;
        var fullBestMid = 0.5f * (segments[segCount - 1].Max + segments[0].Min + MathF.Tau);
        for (var i = 1; i < segCount; i++)
        {
            var lo = segments[i - 1].Max;
            var hi = segments[i].Min;
            var w = hi - lo;
            if (w > fullBestWidth)
            {
                fullBestWidth = w;
                fullBestMid = 0.5f * (lo + hi);
            }
        }

        safeFacingRad = MechanicsMath.WrapAngleRad(midpoint + fullBestMid);
        return true;
    }

    private static bool ContainsAngle(ReadOnlySpan<AngleSegment> segments, float angle)
    {
        for (var i = 0; i < segments.Length; i++)
        {
            if (angle >= segments[i].Min && angle <= segments[i].Max)
                return true;
        }
        return false;
    }

    private static void InsertMergedSegment(Span<AngleSegment> segments, ref int count, float min, float max)
    {
        if (max <= min)
            return;

        var insertAt = 0;
        while (insertAt < count && segments[insertAt].Max < min)
            insertAt++;

        var mergeEnd = insertAt;
        while (mergeEnd < count && segments[mergeEnd].Min <= max)
        {
            if (segments[mergeEnd].Min < min)
                min = segments[mergeEnd].Min;
            if (segments[mergeEnd].Max > max)
                max = segments[mergeEnd].Max;
            mergeEnd++;
        }

        var removed = mergeEnd - insertAt;
        if (removed > 0)
        {
            segments[insertAt] = new AngleSegment { Min = min, Max = max };
            if (removed > 1)
            {
                var tail = count - mergeEnd;
                for (var i = 0; i < tail; i++)
                    segments[insertAt + 1 + i] = segments[mergeEnd + i];
                count -= removed - 1;
            }
            return;
        }

        if (count >= segments.Length)
            return;

        for (var i = count; i > insertAt; i--)
            segments[i] = segments[i - 1];
        segments[insertAt] = new AngleSegment { Min = min, Max = max };
        count++;
    }
}
