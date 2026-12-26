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
        var preferredDir = Vector2.Zero;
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
            ref preferredDir);
    }

    /// <summary>计算单帧微移动与朝向锁定请求（支持持久化冻结防冻移动方向）。</summary>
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

        var isNonHazardApproachOrDrift = (objective.IsCombatRangeApproach || objective.IsSoftChoreographyDrift || objective.IsCalmPositionalSteer)
            && !hasActiveHazardOrBranch
            && !objective.GoalIsMandatory
            && !effectiveLockedFacingRad.HasValue;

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
                PreferFacingOverMove: preferFacingOverMove);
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
                ref preferredDir,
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
                PreferFacingOverMove: preferFacingOverMove);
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
                PreferFacingOverMove: preferFacingOverMove);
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
                PreferFacingOverMove: true);
        }

        if (takeoverActive)
        {
            var needsTightMeleeArrival = objective.EffectiveCombatValue.IsActive
                && objective.EffectiveCombatValue.IsMelee
                && objective.EffectiveCombatValue.HasCombatTarget
                && (!objective.EffectiveCombatValue.IsWithinAttackRange(playerXZ)
                    || objective.IsCalmPositionalSteer
                    || (objective.EffectiveCombatValue.ComputeEffectivePositionalWeight() > 0.5f
                        && !objective.EffectiveCombatValue.IsWithinPositionalSector(playerXZ)));
            var emergencyTol = (isHardDanger || needsTightMeleeArrival) && willMoveThisFrame
                ? EmergencyArrivalToleranceYalms
                : (float?)null;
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
                preferFacingOverMove: preferFacingOverMove);
            // 移动打断类引导/定身态（如天地人/默想）在面对真实危险区/强制目标时必须放行打破引导求生，
            // 仅对无危险平静身位/贴近/软漂移保持冻结。
            if (objective.IsMovementCancellingChannelActive && !isNonHazardApproachOrDrift && willMoveThisFrame)
                microRequest = microRequest with { AllowEmergencyBreak = true };
            return microRequest;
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
            return new MicroMovementRequest(
                IsActive: false,
                HasActiveHazard: true,
                TargetPoint3D: playerPos3D,
                LockedFacingRad: effectiveLockedFacingRad,
                AllowMoveWhileCasting: false,
                IsTurretMode: objective.IsTurretMode,
                AllowEmergencyBreak: false,
                NeedStopBeforeNextCast: reqNeedStop,
                StopFlushMarginMs: reqMarginMs,
                PlannedNextCastMs: reqPlannedCastMs,
                HoldPosition: true,
                PreferFacingOverMove: preferFacingOverMove);
        }

        return MicroMovementRequest.None;
    }
}
