using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的读条/运动学前瞻与战斗贴近/软漂移目标解析分部（零堆分配）。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    private readonly record struct CastKinematicsSnapshot(
        float MoveSpeed,
        bool IsTurretMode,
        bool IsCasting,
        long? CastRemainingMs,
        bool HasPendingQueuedHardcast,
        bool EffectiveIsCasting,
        float EffectiveRemainingCastSec,
        bool HasRecentMobilityAction,
        bool IsMovementCancellingChannelActive,
        float EffectiveGcdSec);

    private readonly record struct ApproachAndDriftResult(
        bool NeedsCombatRangeApproach,
        GoalSpec ApproachGoal,
        CombatValueField ApproachCombatValue,
        bool IsSoftChoreographyDrift,
        bool NeedsCalmPositionalSteer,
        GoalSpec EffectiveGoal,
        bool LeavingDungeonArena);

    private CastKinematicsSnapshot ResolveCastKinematics(in CombatFrame frame, in PerceptionFrameSnapshot perception)
    {
        var nowMs = perception.NowMs;
        var moveSpeed = perception.HasSprintStatus ? SprintMoveSpeedYalmsPerSec : NormalMoveSpeedYalmsPerSec;
        var isTurretMode = frame.Player.Role is JobRole.MagicDps or JobRole.Healer;
        var isCasting = frame.Player.IsCasting == true;
        var castRemainingMs = frame.Player.CastRemainingMs;
        var remainingCastSec = castRemainingMs is { } rem && rem > 0 ? rem / 1000f : 0f;
        var hasSchedulerHintsForFrame = _schedulerHintsSampledAtMs == nowMs;
        var hasPendingQueuedHardcast = !isCasting && hasSchedulerHintsForFrame && _hasPendingQueuedHardcast && _pendingQueuedCastRemainingMs > 0L;
        var effectiveIsCasting = isCasting || hasPendingQueuedHardcast;
        var effectiveRemainingCastSec = isCasting
            ? remainingCastSec
            : (hasPendingQueuedHardcast ? _pendingQueuedCastRemainingMs / 1000f : 0f);
        var hasRecentMobilityAction = hasSchedulerHintsForFrame && _hasRecentMobilityAction;
        var hasRecentChannelAction = hasSchedulerHintsForFrame && _hasRecentChannelAction;
        var isMovementCancellingChannelActive = SprintJobGuardrails.HasActiveMovementCancellingChannel(in frame)
            || hasRecentChannelAction;
        var effectiveGcdSec = frame.ExecutionWindow.GcdDurationMs is { } gcdMs && gcdMs > 100
            ? gcdMs / 1000f
            : 2.5f;

        return new CastKinematicsSnapshot(
            MoveSpeed: moveSpeed,
            IsTurretMode: isTurretMode,
            IsCasting: isCasting,
            CastRemainingMs: castRemainingMs,
            HasPendingQueuedHardcast: hasPendingQueuedHardcast,
            EffectiveIsCasting: effectiveIsCasting,
            EffectiveRemainingCastSec: effectiveRemainingCastSec,
            HasRecentMobilityAction: hasRecentMobilityAction,
            IsMovementCancellingChannelActive: isMovementCancellingChannelActive,
            EffectiveGcdSec: effectiveGcdSec);
    }

    private ApproachAndDriftResult ResolveApproachAndDriftGoals(
        in CombatFrame frame,
        EncounterMechanicSink sink,
        in PerceptionFrameSnapshot perception,
        in WalkableDomain domain,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        in HardConstraintBuffer hardConstraints,
        in PhaseChoreographyEvaluation choreography,
        byte choreographyBranchMask,
        in MeleePositionalStageResult posStage,
        in CombatValueField effectiveCombatValue,
        in GoalSpec defaultCombatGoal,
        in GoalSpec tuckedMeleeGoal,
        bool meleeApproachTuckActive,
        bool hasValidTarget,
        bool hasDefaultCombatGoal,
        bool hasSlotGoal,
        bool hasSoftSinkAnchor,
        bool targetInAttackRing,
        bool hasActiveAvoidanceContext,
        bool hasActiveMechanicOrConstraint,
        bool hasActiveUnexemptLocalKb,
        bool goalIsMandatory,
        bool playerWithinArena,
        bool inPlanarBossArena,
        bool canDrivePlanarCombatApproach,
        bool canMechanicsSteerPositional,
        bool needsReEngageMobility,
        bool isCombatStopped,
        bool isCombatPaused,
        bool movementSuppressedNow,
        bool facingPreLockActive,
        bool isCastingOutsideSlidecast,
        bool isMovementCancellingChannelActive,
        bool isUserManualOverride,
        bool inPostManualSettle,
        bool isInsideActiveStationAnchor,
        TimelineTurretHoldMode holdPolicyMode,
        MechanicsSettings settings,
        ref GoalSpec goal)
    {
        var nowSec = perception.NowSec;
        var nowMs = perception.NowMs;
        var playerXZ = perception.PlayerXZ;

        // 战斗超距自动贴近完全归属机制避险模块（不依赖 DutyFlow）：
        // 增加手动移动 0.8s 让权冷却，消除玩家手控移动与自动贴近之间的拉锯，同时进入攻击环后即刻解除接管。
        var canApproach = !hasActiveAvoidanceContext
            && !hasActiveUnexemptLocalKb
            && !isUserManualOverride
            && !inPostManualSettle
            && settings.Enabled
            && settings.ControlMovement
            && settings.AutoApproachTargetInCombat
            && !isCombatStopped
            && !isCombatPaused
            && canDrivePlanarCombatApproach
            && hasValidTarget
            && hasDefaultCombatGoal
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.HasCombatTarget
            && !movementSuppressedNow
            && !facingPreLockActive
            && !sink.ForbiddenDirectionsActive
            && !isCastingOutsideSlidecast
            && !isMovementCancellingChannelActive
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay;

        var approachGoal = defaultCombatGoal;
        var approachCombatValue = effectiveCombatValue;
        // A recent line-of-sight rejection can leave a ranged player idle at the edge of the attack ring.
        var recoverSight = canApproach && !frame.BlockedTargets.IsEmpty
            && !inPlanarBossArena && frame.Encounter is { IsDungeon: true, InBossBattle: not true }
            && !effectiveCombatValue.IsMelee
            && FrameQuery.TryCurrentEntity(in frame, out var blockedTarget)
            && blockedTarget is { InCombat: true, IsBoss: not true, IsInvincible: false }
            && TargetSelection.Admit(in frame, blockedTarget.ObjectId) == TargetAdmission.Blocked;
        if (recoverSight)
        {
            approachCombatValue = effectiveCombatValue with
            {
                RangedMaxRangeYalms = MathF.Min(effectiveCombatValue.RangedMaxRangeYalms, CombatPositioningController.DefaultRangedStopRangeYalms)
            };
            approachGoal = defaultCombatGoal with { MaxRangeYalms = approachCombatValue.EffectiveMaxAttackRangeYalms };
        }
        var needsCombatRangeApproach = canApproach
            && (!approachCombatValue.IsWithinAttackRange(playerXZ) || meleeApproachTuckActive);
        if (needsCombatRangeApproach && !recoverSight)
            ComputeTuckedApproachGoal(in defaultCombatGoal, in effectiveCombatValue, settings.Coop.ArrivalDeadbandYalms, out approachGoal, out approachCombatValue);

        var needsSoftDriftCheck = ShouldTriggerSoftDriftCheck(in choreography, in effectiveCombatValue, hasSoftSinkAnchor, playerXZ);
        var isSoftChoreographyDrift = !hasActiveAvoidanceContext
            && settings.Enabled
            && settings.ControlMovement
            && !isCombatStopped
            && !isCombatPaused
            && !movementSuppressedNow
            && !facingPreLockActive
            && !sink.ForbiddenDirectionsActive
            && !isCastingOutsideSlidecast
            && !isMovementCancellingChannelActive
            && holdPolicyMode != TimelineTurretHoldMode.PreferStay
            && needsSoftDriftCheck;

        // 走廊活跃 AoE 时兼容融合近距战斗走位通道目标。
        if (!sink.HasGoal
            && !hasSlotGoal
            && goal.Kind == GoalKind.None
            && activeHazards.Length > 0
            && _combatGoalChannel is not null
            && _combatGoalChannel.TryGetActive(nowMs, out var closeCombatGoal))
        {
            goal = closeCombatGoal.Kind == GoalKind.MeleeTargetRing
                && hasDefaultCombatGoal
                && defaultCombatGoal.Kind == GoalKind.PositionalSector
                ? defaultCombatGoal
                : closeCombatGoal;
        }

        // 平静帧近战身位解锁严格受 PositionalExecutionCoordinator 状态机（CommittedWalk）控制，
        // 主身位与状态机的 4.5° 滞回停步线对齐（在 3°..4.5° 收尾带内继续驱动求解器完成微步），
        // 允许在仅存在未来预告危险（无活跃危险与硬约束）时以 2.0y 紧上限微步入安全扇区。
        var wantsCalmPrimaryPositional = effectiveCombatValue.ComputeEffectivePositionalWeight() > 0.5f
            && !effectiveCombatValue.IsWithinSatisfiedPositionalSector(playerXZ);
        var wantsCalmSecondaryPositional = !wantsCalmPrimaryPositional
            && effectiveCombatValue.ComputeEffectiveSecondaryPositionalWeight() > 0.5f
            && !effectiveCombatValue.IsWithinLegalSecondaryPositionalSector(playerXZ);
        var needsCalmPositionalSteer = !hasActiveMechanicOrConstraint
            && !hasActiveUnexemptLocalKb
            && !needsCombatRangeApproach
            && !isSoftChoreographyDrift
            && posStage.CoordAllowCalmWalk
            && posStage.ExecutionState == PositionalExecutionState.CommittedWalk
            && canMechanicsSteerPositional
            && hasValidTarget
            && hasDefaultCombatGoal
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && targetInAttackRing
            && !posStage.Feedback.IsWallOrGeometricallyOmni
            && !posStage.Feedback.TrueNorthActiveOrCommitted
            && (wantsCalmPrimaryPositional || wantsCalmSecondaryPositional);

        GoalSpec effectiveGoal;
        if (!sink.HasGoal && !hasSlotGoal && goal.Kind == GoalKind.None && hasDefaultCombatGoal)
        {
            effectiveGoal = defaultCombatGoal;
            if (hasActiveMechanicOrConstraint)
                goal = meleeApproachTuckActive ? tuckedMeleeGoal : defaultCombatGoal;
            else if (needsCombatRangeApproach)
                // 当存在已授权近战返场位移（needsReEngageMobility）时，保持 legacy goal 为 None，
                // 避免 MobilityEdgePlanner.TryPlanEvadeOrAnchorEdge 把纯近战追击误判为 Evade-Edge（破坏 ReEngage 租约校验）；
                // 此时仍由 approachCombatValue（内收攻击环）驱动无缝步行回退与突进规划。
                goal = needsReEngageMobility ? GoalSpec.None(settings.Coop.SoftMarginYalms) : approachGoal;
            else if (isSoftChoreographyDrift)
                goal = defaultCombatGoal;
            else if (needsCalmPositionalSteer)
                goal = defaultCombatGoal.Kind == GoalKind.PositionalSector
                    ? defaultCombatGoal
                    : (posStage.CalmPositionalTargetSide != PositionalSide.Any
                        ? GoalSpec.CreatePositionalSector(
                            effectiveCombatValue.TargetPositionXZ,
                            posStage.CalmPositionalTargetFacing,
                            defaultCombatGoal.MinRangeYalms,
                            defaultCombatGoal.MaxRangeYalms,
                            posStage.CalmPositionalTargetSide,
                            uptimeWeight: 3.0f,
                            positionalWeight: 1.5f) with
                        {
                            SoftMarginYalms = settings.Coop.SoftMarginYalms,
                            EdgeSoftWeight = 0.5f
                        }
                        : defaultCombatGoal);
            else if (hasActiveAvoidanceContext)
            {
                var avoidanceBaseGoal = meleeApproachTuckActive ? tuckedMeleeGoal : defaultCombatGoal;
                goal = avoidanceBaseGoal.Kind == GoalKind.PositionalSector
                    ? GoalSpec.CreateMeleeTargetRing(
                        avoidanceBaseGoal.TargetPosition,
                        avoidanceBaseGoal.MinRangeYalms,
                        avoidanceBaseGoal.MaxRangeYalms,
                        avoidanceBaseGoal.UptimeWeight) with
                    {
                        SoftMarginYalms = avoidanceBaseGoal.SoftMarginYalms,
                        EdgeSoftWeight = avoidanceBaseGoal.EdgeSoftWeight
                    }
                    : avoidanceBaseGoal;
            }
        }
        else if (!sink.HasGoal && !hasSlotGoal && goal.Kind == GoalKind.None && isSoftChoreographyDrift)
        {
            goal = GoalSpec.CreatePointAnchor(
                choreography.ResolvedAnchorXZ,
                choreography.ToleranceYalms,
                anchorWeight: choreography.EffectiveSoftWeight);
            effectiveGoal = goal;
        }
        else
        {
            effectiveGoal = goal;
        }

        var centerDriftFutureCount = TacticalPlannerRuntime.CollectFutureHazards(
            sink.FutureHazards,
            activeHazards,
            nowSec,
            _mergedFutureHazardsScratch);
        var centerDriftFutureHazards = _mergedFutureHazardsScratch.AsSpan(0, centerDriftFutureCount);
        var activeBranchMaskForCenterDrift = (byte)(sink.ActiveBranchMask | choreographyBranchMask);
        var leavingDungeonArena = !hasValidTarget
            && goal.Kind == GoalKind.None
            && !sink.HasGoal && !hasSlotGoal && !goalIsMandatory
            && !hasActiveUnexemptLocalKb && !movementSuppressedNow
            && !facingPreLockActive && !sink.ForbiddenDirectionsActive
            && IsPartyLeavingDungeonArena(in frame, in arena, playerXZ, requireBossGone: !playerWithinArena);
        if (!hasValidTarget
            && playerWithinArena
            && !leavingDungeonArena
            && goal.Kind == GoalKind.None
            && settings.Enabled
            && settings.ControlMovement
            && !isCombatStopped
            && !isCombatPaused
            && IsUpcomingWindowSafeForCenterDrift(
                in domain,
                playerXZ,
                activeHazards,
                centerDriftFutureHazards,
                _nextStageSlotDeadlines.AsSpan(0, _nextStageSlotCount),
                nowSec,
                settings.Coop.SafetyMarginYalms,
                settings.Coop.SnapshotCushionSec,
                hasSinkGoal: sink.HasGoal,
                hasSlotGoal: hasSlotGoal,
                goalIsMandatory: goalIsMandatory,
                in hardConstraints,
                activeBranchMask: activeBranchMaskForCenterDrift,
                movementSuppressed: movementSuppressedNow,
                stillnessActive: sink.StillnessWindow.IsActive && (sink.StillnessTargetPartyMask.IsEmpty || sink.StillnessTargetPartyMask.Has(perception.LocalPlayerSlot)),
                facingPreLockActive: facingPreLockActive,
                forbiddenDirectionsActive: sink.ForbiddenDirectionsActive,
                hasActiveUnexemptLocalKb: hasActiveUnexemptLocalKb,
                isUserManualOverride: isUserManualOverride,
                inPostManualSettle: inPostManualSettle,
                isInsideActiveStationAnchor: isInsideActiveStationAnchor,
                isCastingOutsideSlidecast: isCastingOutsideSlidecast,
                isMovementCancellingChannelActive: isMovementCancellingChannelActive,
                holdPolicyMode: holdPolicyMode,
                stochasticWindowHorizonMs: frame.WorldHints.CasterMobility.StochasticWindowHorizonMs,
                out var centerDriftDeadbandYalms))
        {
            goal = GoalSpec.CreatePointAnchor(domain.Arena.Center, deadbandYalms: centerDriftDeadbandYalms, anchorWeight: 1.0f);
            effectiveGoal = goal;
            isSoftChoreographyDrift = true;
        }

        return new ApproachAndDriftResult(
            NeedsCombatRangeApproach: needsCombatRangeApproach,
            ApproachGoal: approachGoal,
            ApproachCombatValue: approachCombatValue,
            IsSoftChoreographyDrift: isSoftChoreographyDrift,
            NeedsCalmPositionalSteer: needsCalmPositionalSteer,
            EffectiveGoal: effectiveGoal,
            LeavingDungeonArena: leavingDungeonArena);
    }

    private const CasterMoveCommitmentFlags CommitmentDecisionMask =
        CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        | CasterMoveCommitmentFlags.RequestSlidecastAdvance;

    private bool _hasObservedCommitmentEpoch;
    private int _lastObservedCommitmentEpoch;
    private CasterMoveCommitmentFlags _lastObservedCommitmentFlags;
    private bool _lastObservedCommitmentHasPlannedCast;
    private int _lastObservedCommitmentCastMs;
    private long _lastObservedCommitmentSampledAtMs = long.MinValue;
    private bool _lastObservedCommitmentInCombat;

    private void ResetObservedCommitmentState()
    {
        _hasObservedCommitmentEpoch = false;
        _lastObservedCommitmentEpoch = 0;
        _lastObservedCommitmentFlags = CasterMoveCommitmentFlags.None;
        _lastObservedCommitmentHasPlannedCast = false;
        _lastObservedCommitmentCastMs = 0;
        _lastObservedCommitmentSampledAtMs = long.MinValue;
        _lastObservedCommitmentInCombat = false;
    }

    private SolverPlayerState ResolveCasterCommitmentAndPlayerState(
        in CombatFrame frame,
        in PerceptionFrameSnapshot perception,
        in CastKinematicsSnapshot kin,
        in CombatValueField effectiveCombatValue,
        in SpatialValueZoneSet baseValueZones,
        in TraversalStateSnapshot traversalState,
        bool slidecastWindowActive,
        out bool hasCommitment,
        out CasterMoveCommitment commitment,
        out bool hasOutlookPreview,
        out OutlookCastPreview outlookPreview)
    {
        var nowMs = perception.NowMs;
        var inCombat = frame.Encounter.InCombat == true;
        commitment = default;
        hasCommitment = _moveCommitment is not null
            && kin.IsTurretMode
            && _moveCommitment.TryGetLatest(nowMs, out commitment)
            && commitment.IsValid;

        if (!hasCommitment)
        {
            ResetObservedCommitmentState();
        }
        else
        {
            if (_hasObservedCommitmentEpoch
                && (nowMs < _lastObservedCommitmentSampledAtMs
                    || (_lastObservedCommitmentInCombat && !inCombat)))
            {
                ResetObservedCommitmentState();
            }

            var incomingDecisionFlags = commitment.Flags & CommitmentDecisionMask;
            var incomingHasPlannedCast = commitment.PlannedNextCastMs > 0;
            if (_hasObservedCommitmentEpoch
                && commitment.PlanEpoch != 0
                && commitment.PlanEpoch == _lastObservedCommitmentEpoch)
            {
                // 同代次更新保持边缘稳定，不因单帧标志抖动在 TurretHold 与 PlannedInstant 间来回切换。
                if (incomingDecisionFlags != _lastObservedCommitmentFlags
                    || incomingHasPlannedCast != _lastObservedCommitmentHasPlannedCast)
                {
                    commitment = commitment with
                    {
                        PlannedNextCastMs = incomingHasPlannedCast == _lastObservedCommitmentHasPlannedCast
                            ? commitment.PlannedNextCastMs
                            : _lastObservedCommitmentCastMs,
                        Flags = (commitment.Flags & ~CommitmentDecisionMask)
                            | _lastObservedCommitmentFlags
                            | CasterMoveCommitmentFlags.HysteresisHeld,
                    };
                }
                else
                {
                    _lastObservedCommitmentCastMs = commitment.PlannedNextCastMs;
                }
                _lastObservedCommitmentSampledAtMs = nowMs;
                _lastObservedCommitmentInCombat = inCombat;
            }
            else if (!_hasObservedCommitmentEpoch || commitment.PlanEpoch != _lastObservedCommitmentEpoch)
            {
                _hasObservedCommitmentEpoch = true;
                _lastObservedCommitmentEpoch = commitment.PlanEpoch;
                _lastObservedCommitmentFlags = incomingDecisionFlags;
                _lastObservedCommitmentHasPlannedCast = incomingHasPlannedCast;
                _lastObservedCommitmentCastMs = commitment.PlannedNextCastMs;
                _lastObservedCommitmentSampledAtMs = nowMs;
                _lastObservedCommitmentInCombat = inCombat;
            }
        }

        // v3 纯前瞻只读“下一发读条”预告：仅在无已受理承诺、当前未读条、无排队硬读条时作为求解器前瞻提示；
        // 不写 CasterMoveCommitment、不给滑步信用、不把 IsCasting 置真（不证明已停稳）。
        outlookPreview = default;
        hasOutlookPreview = false;
        if (!hasCommitment
            && !kin.IsCasting
            && !kin.HasPendingQueuedHardcast
            && ResolveOutlookPreviewChannel() is { } previewChannel
            && previewChannel.TryGetLatest(nowMs, out outlookPreview)
            && outlookPreview.IsValid
            && outlookPreview.CastTimeMs > 0
            && outlookPreview.TargetObjectId == (frame.CurrentTarget.ObjectId ?? 0UL))
        {
            hasOutlookPreview = true;
        }
        LastHasOutlookCastPreview = hasOutlookPreview;
        LastOutlookCastPreview = hasOutlookPreview ? outlookPreview : default;

        var castTotalSec = 0f;
        if (kin.IsCasting && FrameQuery.TryFindEntity(frame, frame.Player.ObjectId, out var selfEnt) && selfEnt.CastTotalMs is { } totMs && totMs > 0)
            castTotalSec = totMs / 1000f;
        else if (kin.HasPendingQueuedHardcast && _pendingQueuedCastTotalMs > 0L)
            castTotalSec = _pendingQueuedCastTotalMs / 1000f;

        return new SolverPlayerState
        {
            Position = perception.PlayerXZ,
            MoveSpeedYalmsPerSec = kin.MoveSpeed,
            IsCasting = kin.EffectiveIsCasting,
            RemainingCastSec = kin.EffectiveRemainingCastSec,
            SlidecastWindowActive = slidecastWindowActive,
            HasObservedAntiKnockbackImmunity = perception.HasAntiKnockbackImmunity,
            AntiKnockbackImmunityRemainingSec = perception.AntiKnockbackRemainingSec,
            EffectiveGcdSec = kin.EffectiveGcdSec,
            ValueZones = effectiveCombatValue.IsActive ? effectiveCombatValue.ValueZones : baseValueZones,
            CurrentCastTotalSec = castTotalSec,
            NextCastDurationSec = hasCommitment
                ? Math.Max(0, commitment.PlannedNextCastMs) / 1000f
                : hasOutlookPreview ? outlookPreview.CastTimeMs / 1000f : null,
            NextCastSlidecastEligible = hasCommitment && commitment.RequestSlidecastAdvance,
            StopFlushMarginSec = hasCommitment && commitment.StopFlushMarginMs > 0
                ? commitment.StopFlushMarginMs / 1000f
                : hasOutlookPreview && outlookPreview.StopFlushMarginMs > 0
                    ? outlookPreview.StopFlushMarginMs / 1000f
                    : 0f,
            TraversalState = traversalState
        };
    }
}
