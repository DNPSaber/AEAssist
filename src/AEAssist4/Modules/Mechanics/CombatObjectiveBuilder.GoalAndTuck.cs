using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的硬约束构建、近战身位协同与内收迟滞分部（零堆分配）。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    private readonly record struct MeleePositionalStageResult(
        MeleePositionalFeedback Feedback,
        PositionalExecutionState ExecutionState,
        bool CoordAllowCalmWalk,
        bool MechanicsWillWalkWhenDue,
        PositionalSide CalmPositionalTargetSide,
        float CalmPositionalTargetFacing);

    private void BuildHardConstraintsAndGoal(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        EncounterMechanicSink sink,
        in PerceptionFrameSnapshot perception,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        MechanicsSettings settings,
        bool suppressKnockbackDependent,
        bool hasSlotGoal,
        in GoalSpec slotGoal,
        bool slotGoalMandatory,
        float slotGoalDeadlineSec,
        int forbiddenArcCount,
        in LatencyBudgetModel latencyBudget,
        ref CombatValueField effectiveCombatValue,
        out HardConstraintBuffer hardConstraints,
        out GoalSpec goal,
        out bool goalIsMandatory,
        out float goalDeadlineSec,
        out bool hasSoftSinkAnchor)
    {
        var nowSec = perception.NowSec;
        var playerXZ = perception.PlayerXZ;

        hardConstraints = HardConstraintBuffer.Empty;
        var hasEffectiveSinkGoal = sink.HasGoal && !(suppressKnockbackDependent && sink.GoalIsKnockbackDependent);
        goal = hasEffectiveSinkGoal ? sink.Goal : GoalSpec.None(settings.Coop.SoftMarginYalms);
        goalIsMandatory = hasEffectiveSinkGoal && sink.GoalIsMandatory;
        goalDeadlineSec = hasEffectiveSinkGoal ? sink.GoalDeadlineSec : float.PositiveInfinity;
        hasSoftSinkAnchor = false;

        if (hasEffectiveSinkGoal)
        {
            // 非强制的软锚点提示（如青之连波潮 stayNear PointAnchor / FollowNpc）绝不写入 HardConstraintBuffer，
            // 避免与活跃硬威胁冲突时破坏 CanStayAtHardMargin / EarliestDeadlineSec 进而误触生存必选 HardMobility。
            var isSoftAdvisorySinkGoal = !sink.GoalIsMandatory
                && !goal.HasIslandOrStateRequirement
                && goal.Kind is GoalKind.PointAnchor or GoalKind.NpcOracleGoal;
            if (isSoftAdvisorySinkGoal)
            {
                goalDeadlineSec = float.PositiveInfinity;
                if (effectiveCombatValue.IsActive)
                {
                    var softRadius = goal.DeadbandYalms > 0.05f
                        ? goal.DeadbandYalms
                        : (goal.MaxRangeYalms > 0.05f ? goal.MaxRangeYalms : 0.35f);
                    var softWeight = Math.Clamp(goal.UptimeWeight > 0f ? goal.UptimeWeight : 1.0f, 0.25f, 2.0f);
                    effectiveCombatValue = effectiveCombatValue.WithSoftDriftZone(
                        JobZoneTags.ChoreographySoftDrift + 1u,
                        goal.TargetPosition,
                        softRadius,
                        slopeWeight: softWeight);
                    goal = GoalSpec.None(settings.Coop.SoftMarginYalms);
                    hasSoftSinkAnchor = true;
                }
                else
                {
                    goal = goal with { DeadlineSec = 0f };
                }
            }
            else
            {
                // 动态移动分摊：仅在玩家当前不在分摊圆内且被点名队友明显移动时，沿其速度方向适度提前量（严限在当前分摊圆内以防骤停过冲）。
                if (goal.Kind == GoalKind.SoakDisk
                    && goal.EntryRadiusYalms > 0f
                    && goal.TargetEntityId != 0UL
                    && !goal.IsSatisfiedAt(playerXZ, perception.ValueZones.IsInsideAnyGoalRelaxingZone(playerXZ, nowSec))
                    && perceptionPipeline.AllyKinematics.TryGetKinematics(goal.TargetEntityId, out var stackAllyKin)
                    && stackAllyKin.HasValidVelocity
                    && stackAllyKin.Speed >= 1.0f)
                {
                    var remainingSec = float.IsFinite(goalDeadlineSec) ? MathF.Max(0f, goalDeadlineSec - nowSec) : 3.0f;
                    var leadSec = Math.Clamp(MathF.Min(0.55f, remainingSec * 0.35f), 0f, 0.55f);
                    var rawLead = stackAllyKin.Velocity * leadSec;
                    var maxLead = MathF.Max(0f, goal.MaxRangeYalms * 0.60f);
                    var rawLeadLen = rawLead.Length();
                    var clampedLead = rawLeadLen > maxLead && rawLeadLen > 1e-4f
                        ? (rawLead / rawLeadLen) * maxLead
                        : rawLead;
                    var predictedCenter = domain.ClampWalkable(goal.TargetPosition + clampedLead, nowSec);
                    if (Vector2.Distance(predictedCenter, goal.TargetPosition) <= goal.MaxRangeYalms * 0.70f
                        && !IsPointInsideAnyHazard(activeHazards, predictedCenter, nowSec, settings.Coop.SafetyMarginYalms))
                    {
                        goal = goal with { TargetPosition = predictedCenter };
                    }
                }

                var sinkPriority = sink.GoalIsMandatory ? HardConstraintPriority.Critical : HardConstraintPriority.Normal;
                hardConstraints.TryAddGoal(in goal, sinkPriority, id: 1u);
            }
        }

        if (hasSlotGoal)
        {
            var slotPriority = slotGoalMandatory ? HardConstraintPriority.Critical : HardConstraintPriority.Normal;
            var bothMandatory = hasEffectiveSinkGoal && sink.GoalIsMandatory && slotGoalMandatory;
            if (bothMandatory && AreSpatialGoalsDisjoint(in goal, in slotGoal))
            {
                // 两个强制空间目标互不相交（如并发双 TowerComponent 分别提交 SubmitGoal 与 SubmitSlotAssignment）时，
                // 避免同时以 Critical 注入导致交集无解：先结算者保持 Critical，后结算（或并列时的槽位）降为 Normal。
                if (float.IsFinite(slotGoalDeadlineSec)
                    && (!float.IsFinite(goalDeadlineSec) || slotGoalDeadlineSec + 0.15f < goalDeadlineSec))
                {
                    hardConstraints.Clear();
                    hardConstraints.TryAddGoal(in slotGoal, HardConstraintPriority.Critical, id: 2u);
                    hardConstraints.TryAddGoal(in goal, HardConstraintPriority.Normal, id: 1u);
                    goal = slotGoal;
                    goalIsMandatory = slotGoalMandatory;
                    goalDeadlineSec = slotGoalDeadlineSec;
                }
                else
                {
                    hardConstraints.TryAddGoal(in slotGoal, HardConstraintPriority.Normal, id: 2u);
                }
            }
            else
            {
                hardConstraints.TryAddGoal(in slotGoal, slotPriority, id: 2u);

                if (!sink.HasGoal || !sink.GoalIsMandatory)
                {
                    goal = slotGoal;
                    goalIsMandatory = slotGoalMandatory;
                    goalDeadlineSec = slotGoalDeadlineSec;
                }
            }
        }

        if (goal.DeadlineSec > 0f && float.IsFinite(goal.DeadlineSec))
            goalDeadlineSec = float.IsFinite(goalDeadlineSec) ? MathF.Min(goalDeadlineSec, goal.DeadlineSec) : goal.DeadlineSec;

        // 将精确 DirectionalParries 扇区注入 HardConstraintBuffer（高优先级，低于必踩塔/分摊 Critical）以驱动空间绕背。
        // 注意：DirectionalParry 中心角是敌人自身朝向（敌方正面招架扇区），不是玩家禁向；注入 _facingGate 会导致面向角反相 180°。
        // 动作级定向格挡拦截由 IsPlayerInDirectionalParryArc / SuppressTargetFacingActions 按玩家相对格挡源的位置与当前目标判定。
        var parryCount = sink.DirectionalParries.Length;
        for (var i = 0; i < parryCount; i++)
        {
            ref readonly var parry = ref sink.DirectionalParries[i];
            if (!TryExtractParryArcForHint(in frame, in parry, out var srcXZ, out var centerRad, out var halfRad))
                continue;
            var parryArc = new ForbiddenFacingArc
            {
                CenterAngleRad = centerRad,
                HalfAngleRad = halfRad,
                ActivateAtSec = nowSec,
                ExpireAtSec = float.IsFinite(parry.TriggerAtSec) && parry.TriggerAtSec > nowSec ? parry.TriggerAtSec : nowSec + 2.0f
            };
            hardConstraints.TryAddDirectionalParryExclusion(srcXZ, in parryArc, HardConstraintPriority.High, id: DirectionalParryConstraintIdBase + (uint)i);
        }

        // 将活跃凝视禁止弧一并注入 HardConstraintBuffer（不覆盖更高优先级空间硬目标）。
        for (var i = 0; i < forbiddenArcCount && hardConstraints.Count < HardConstraintBuffer.MaxConstraints; i++)
            hardConstraints.TryAddForbiddenFacing(in _forbiddenArcs[i], HardConstraintPriority.Normal, id: GazeConstraintIdBase + (uint)i);
        _facingGate.Seal(latencyBudget);
    }

    private MeleePositionalStageResult EvaluateMeleePositionalStage(
        in CombatFrame frame,
        EncounterPerceptionPipeline perceptionPipeline,
        EncounterMechanicSink sink,
        in PerceptionFrameSnapshot perception,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        in HardConstraintBuffer hardConstraints,
        in TraversalStateSnapshot traversalState,
        MechanicsSettings settings,
        float moveSpeed,
        bool hasValidTarget,
        bool hasDefaultCombatGoal,
        bool targetInAttackRing,
        bool directionalParryActive,
        bool hasExactParryArc,
        Vector2 parrySourceXZ,
        float parryCenterAngleRad,
        float parryHalfAngleRad,
        bool hasActiveMechanicOrConstraint,
        bool hasActiveUnexemptLocalKb,
        bool goalIsMandatory,
        bool movementSuppressedNow,
        bool facingPreLockActive,
        bool isCastingOutsideSlidecast,
        bool effectiveIsCasting,
        bool isMovementCancellingChannelActive,
        bool isUserManualOverride,
        bool canMechanicsSteerPositional,
        ref CombatValueField effectiveCombatValue,
        ref GoalSpec defaultCombatGoal)
    {
        var inCombat = perception.InCombat;
        var nowSec = perception.NowSec;
        var nowMs = perception.NowMs;
        var playerXZ = perception.PlayerXZ;

        var playerRole = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role);
        if (!(inCombat
            && frame.Encounter.IsPvp != true
            && frame.Player.IsDead != true
            && playerRole == JobRole.MeleeDps
            && hasValidTarget
            && hasDefaultCombatGoal
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && frame.CurrentTarget.ObjectId is > 0UL and var posTargetId
            && FrameQuery.TryFindEntity(in frame, posTargetId, out var posTarget)
            && !posTarget.IsInvincible))
        {
            return new MeleePositionalStageResult(
                MeleePositionalFeedback.None,
                PositionalExecutionState.Idle,
                CoordAllowCalmWalk: false,
                MechanicsWillWalkWhenDue: false,
                CalmPositionalTargetSide: PositionalSide.Any,
                CalmPositionalTargetFacing: 0f);
        }

        var isTargetOmni = JobActionPositional.IsTargetOmnidirectional(in frame, in posTarget);
        var rawTargetFacing = posTarget.FacingRadians is { } tf && float.IsFinite(tf) ? tf : 0f;
        var bossMotionTransient = UpdateBossMotionTransient(
            posTargetId,
            effectiveCombatValue.TargetPositionXZ,
            rawTargetFacing,
            posTarget.IsCasting == true,
            nowMs);
        var stabilizedFacing = StabilizeTargetFacing(posTargetId, rawTargetFacing, posTarget.IsCasting == true, nowMs);
        var positionalPlan = ResolveMeleePositionalPlan(in frame, posTargetId, _positionalPlanChannel, _positionalChannel,
            out var hasTrueNorthBuff, out var hasImpactTime);

        var mergedFutureCount = TacticalPlannerRuntime.CollectFutureHazards(
            sink.FutureHazards,
            activeHazards,
            nowSec,
            _mergedFutureHazardsScratch);
        var mergedFutureHazards = _mergedFutureHazardsScratch.AsSpan(0, mergedFutureCount);

        var execWindow = frame.ExecutionWindow;
        var facingForecast = directionalParryActive || isTargetOmni || bossMotionTransient
            ? default
            : PredictPositionalFacing(in posTarget, in execWindow, nowMs);
        var feasibility = MeleePositionalFeasibilityEvaluator.Evaluate(
            in domain,
            activeHazards,
            mergedFutureHazards,
            in hardConstraints,
            effectiveCombatValue.TargetPositionXZ,
            stabilizedFacing,
            effectiveCombatValue.TargetHitboxRadiusYalms,
            effectiveCombatValue.MeleeReachYalms,
            playerXZ,
            moveSpeed,
            nowSec,
            settings.Coop.SafetyMarginYalms,
            settings.Coop.SnapshotCushionSec,
            isTargetOmni,
            in positionalPlan,
            _preferredCornerSign,
            in traversalState,
            facingForecast);
        var nextCornerSign = feasibility.BestCornerSign;
        if (nextCornerSign != 0)
        {
            if (_preferredCornerSign == 0)
            {
                _preferredCornerSign = nextCornerSign;
                _preferredCornerSignSinceMs = nowMs;
            }
            else if (nextCornerSign != _preferredCornerSign)
            {
                var heldCornerFeasible = _preferredCornerSign < 0
                    ? feasibility.LeftCornerFeasible
                    : feasibility.RightCornerFeasible;
                var nextCornerFeasible = nextCornerSign < 0
                    ? feasibility.LeftCornerFeasible
                    : feasibility.RightCornerFeasible;
                var dwellExpired = _preferredCornerSignSinceMs == long.MinValue
                    || nowMs < _preferredCornerSignSinceMs
                    || nowMs - _preferredCornerSignSinceMs >= CornerSwitchDwellMs;
                if ((!heldCornerFeasible && nextCornerFeasible) || dwellExpired)
                {
                    _preferredCornerSign = nextCornerSign;
                    _preferredCornerSignSinceMs = nowMs;
                }
            }
        }

        ReadTrueNorthRuntime(in frame, _actions, out var tnCharges, out var tnNextRechargeMs);
        var recentlyUsedTrueNorth = IsRecentActiveTrueNorth(in frame);
        var gcdRemMs = (int)Math.Max(0L, execWindow.GcdRemainingMs ?? 0L);
        var weaveWindowMs = (int)Math.Clamp(JobActionPositional.ComputeTrueNorthWeaveWindowMs(in execWindow), 0L, int.MaxValue);
        var estimatedRttMs = (int)Math.Clamp(MathF.Round(settings.NetworkLatencyCapMs), 0f, 300f);
        var timelineGuidance = _positionalGuidance?.GetSnapshot(nowMs) ?? TimelinePositionalGuidanceSnapshot.Empty;
        var timelineSchedule = _timelineSnapshot?.Current;
        var timelinePhase = _timelineSnapshot?.PhaseState ?? default;
        var combatElapsedMs = frame.Encounter.CombatElapsedMs ?? 0L;
        var phaseElapsedMs = string.IsNullOrEmpty(timelinePhase.PhaseId) ? combatElapsedMs : timelinePhase.PhaseElapsedMs;
        var nextDowntimeInMs = frame.WorldHints.NextDowntimeInMs;
        var nextDowntimeEndInMs = frame.WorldHints.NextDowntimeEndInMs;
        if (!nextDowntimeInMs.HasValue
            && _timelineSnapshot?.DowntimeForecast is { IsValid: true } dtForecast
            && dtForecast.DowntimeAtMs >= combatElapsedMs)
        {
            nextDowntimeInMs = dtForecast.DowntimeAtMs - combatElapsedMs;
        }

        var impactFacing = feasibility.HorizonNextPosStepIndex is >= 0 and <= 2
            ? facingForecast.At(feasibility.HorizonPositionalEtaMs, stabilizedFacing)
            : stabilizedFacing;
        var impactTarget = impactFacing == rawTargetFacing ? posTarget : posTarget with { FacingRadians = impactFacing };
        var playerCurrentSide = JobActionPositional.EvaluatePlayerSector(frame.Player, in impactTarget);
        var evalPrimarySide = positionalPlan.Primary.HasPositional
            ? CombatValueField.PositionalSideFromByte(positionalPlan.Primary.RequiredSide)
            : PositionalSide.Any;
        var sectorProbeField = CombatValueField.CreateMelee(
            effectiveCombatValue.TargetPositionXZ,
            effectiveCombatValue.TargetHitboxRadiusYalms,
            impactFacing,
            evalPrimarySide,
            meleeReachYalms: effectiveCombatValue.MeleeReachYalms,
            targetIsOmnidirectional: isTargetOmni || feasibility.IsTrulyOmnidirectional);
        var isNonBossDungeonTrash = (posTarget.IsBoss == false && posTarget.IsDummy != true)
            || (frame.Encounter.IsDungeon == true
                && frame.Encounter.InBossBattle != true
                && posTarget.IsBoss != true
                && posTarget.IsDummy != true)
            || (domain.Arena.IsUnbounded
                && !perceptionPipeline.IsBossEngaged
                && posTarget.IsBoss != true
                && posTarget.IsDummy != true);

        var autoTrueNorthActive = hasImpactTime && _configuration.CombatRoutine.IsAutoTrueNorthActive(frame.Encounter);
        var coordInput = new PositionalCoordinatorInput
        {
            NowMs = nowMs,
            TargetObjectId = posTargetId,
            IsTrulyOmnidirectional = isTargetOmni || feasibility.IsTrulyOmnidirectional,
            TrueNorthBuffActive = hasTrueNorthBuff,
            RecentlyUsedTrueNorth = recentlyUsedTrueNorth,
            CanUseTrueNorth = autoTrueNorthActive && tnCharges > 0,
            IsUserManualOverride = isUserManualOverride,
            HasActiveHazardOrHardConstraint = hasActiveMechanicOrConstraint,
            HasFutureHazards = mergedFutureCount > 0,
            HasUnexemptKnockbackOrMandatoryGoal = hasActiveUnexemptLocalKb || goalIsMandatory,
            IsCastingOutsideSlidecast = isCastingOutsideSlidecast,
            IsCasting = effectiveIsCasting,
            IsMovementCancellingChannelActive = isMovementCancellingChannelActive,
            MovementOrFacingLocked = movementSuppressedNow || facingPreLockActive || sink.ForbiddenDirectionsActive,
            CanMechanicsSteerPositional = canMechanicsSteerPositional && hasImpactTime,
            TargetInAttackRing = targetInAttackRing,
            IsNonBossDungeonTrash = isNonBossDungeonTrash,
            BossMotionTransient = bossMotionTransient,
            DirectionalParryActive = directionalParryActive,
            PlayerXZ = playerXZ,
            IsWithinLegalPrimarySector = evalPrimarySide != PositionalSide.Any && sectorProbeField.IsWithinLegalPositionalSector(playerXZ),
            IsWithinSatisfiedPrimarySector = evalPrimarySide != PositionalSide.Any && sectorProbeField.IsWithinSatisfiedPositionalSector(playerXZ),
            PlayerCurrentSide = playerCurrentSide,
            WeaveWindowMs = weaveWindowMs,
            EstimatedRttMs = estimatedRttMs,
            Plan = positionalPlan,
            Feasibility = feasibility
        };
        var coordOut = _positionalCoordinator.Evaluate(in coordInput);

        var plannerInput = new GlobalTrueNorthPlannerInput
        {
            TargetObjectId = posTargetId,
            TargetIsOmnidirectional = isTargetOmni,
            IsWallOrGeometricallyOmni = feasibility.IsTrulyOmnidirectional,
            IsRearWallBlocked = feasibility.IsRearWallBlocked,
            DeferToUserManualInput = coordOut.DeferToUserManualInput,
            MechanicsWillWalkWhenDue = coordOut.MechanicsWillWalkWhenDue,
            AutoTrueNorthEnabled = autoTrueNorthActive,
            TrueNorthCharges = tnCharges,
            NextChargeRemainingMs = tnNextRechargeMs,
            TrueNorthBuffActive = hasTrueNorthBuff,
            RecentlyUsedTrueNorth = recentlyUsedTrueNorth,
            NowMs = nowMs,
            PhaseElapsedMs = phaseElapsedMs,
            CombatElapsedMs = combatElapsedMs,
            GcdRemainingMs = gcdRemMs,
            WeaveWindowMs = weaveWindowMs,
            EstimatedLatencyMs = estimatedRttMs,
            RemainingWeaveCapacity = execWindow.RemainingWeaveCapacity,
            NextDowntimeInMs = nextDowntimeInMs,
            NextDowntimeEndInMs = nextDowntimeEndInMs,
            PlayerCurrentSide = playerCurrentSide,
            IsPlayerCastingOutsideSlidecast = isCastingOutsideSlidecast || isMovementCancellingChannelActive,
            IsActivelyMovingToPositional = coordOut.IsActivelyWalkingToPositional,
            IsPrePositioningNextSlot = coordOut.IsPrePositioningNextSlot,
            SafeSectorsNowMask = feasibility.SafeSectorsNowMask,
            SafeSectorsAtNextPosMask = feasibility.SafeSectorsAtNextPosMask,
            TimeToReachRequiredMs = feasibility.TimeToReachRequiredMs,
            TimeToReachAlternateMs = feasibility.TimeToReachAlternateMs,
            MechanicsNextLockInMs = feasibility.NextLockInMs,
            MechanicsNextLockDurationMs = feasibility.NextLockDurationMs,
            MechanicsLockReason = feasibility.LockReason,
            MechanicsRecommendedSide = feasibility.RecommendedSide,
            HasHorizonFeedback = true,
            SafeSectorsAtHorizonMask = feasibility.SafeSectorsAtHorizonMask,
            MechanicsHorizonRecommendedSide = feasibility.HorizonRecommendedSide,
            StepSafeMask = feasibility.StepSafeMask,
            HorizonPositionalEtaMs = feasibility.HorizonPositionalEtaMs,
            TimeToReachHorizonRequiredMs = feasibility.TimeToReachHorizonRequiredMs,
            TimeToReachHorizonAlternateMs = feasibility.TimeToReachHorizonAlternateMs,
            Plan = positionalPlan,
            TimelineGuidance = timelineGuidance,
            TimelineSchedule = timelineSchedule,
            CurrentPhaseId = timelinePhase.PhaseId
        };
        var meleePositionalFeedback = GlobalTrueNorthPlanner.Evaluate(in plannerInput);
        _positionalCoordinator.RecordPlannerFeedback(in meleePositionalFeedback, nowMs);
        var positionalState = _positionalCoordinator.State;

        var fieldDesiredSide = directionalParryActive
            ? PositionalSide.Rear
            : (meleePositionalFeedback.IsWallOrGeometricallyOmni || positionalState == PositionalExecutionState.AcceptMiss
                ? PositionalSide.Any
                : CombatValueField.PositionalSideFromByte(meleePositionalFeedback.EffectiveDesiredSide));
        var fieldTrueNorthSuppressed = !directionalParryActive && meleePositionalFeedback.TrueNorthActiveOrCommitted;
        var fieldSecondarySide = !hasActiveMechanicOrConstraint
            && fieldDesiredSide == PositionalSide.Any
            && !fieldTrueNorthSuppressed
            && !meleePositionalFeedback.IsWallOrGeometricallyOmni
            ? coordOut.EffectiveSecondarySide
            : PositionalSide.Any;
        var fieldSecondaryWeight = fieldSecondarySide != PositionalSide.Any ? coordOut.EffectiveSecondaryWeight : 0f;
        // 活跃机制、分支、硬约束、出界或交互物期间将身位统一降格为纯同安全平手微调（权重 0.8 + 总代价硬帽 1.2y），绝不与保命避险争夺目标点。
        var dynamicPositionalWeight = directionalParryActive
            ? 6.0f
            : (hasActiveMechanicOrConstraint
                ? 0.8f
                : (mergedFutureCount == 0 ? 6.0f : 4.2f));
        var maxPositionalCostCap = hasActiveMechanicOrConstraint ? 1.2f : float.PositiveInfinity;
        var calmPositionalTargetSide = fieldDesiredSide != PositionalSide.Any ? fieldDesiredSide : fieldSecondarySide;

        var updatedField = CombatValueField.CreateMelee(
            effectiveCombatValue.TargetPositionXZ,
            effectiveCombatValue.TargetHitboxRadiusYalms,
            impactFacing,
            fieldDesiredSide,
            trueNorthAvailableWeight: hasTrueNorthBuff ? 1.0f : 0f,
            meleeReachYalms: effectiveCombatValue.MeleeReachYalms,
            targetIsOmnidirectional: isTargetOmni || meleePositionalFeedback.IsWallOrGeometricallyOmni,
            softMarginYalms: effectiveCombatValue.SoftMarginYalms,
            valueZones: effectiveCombatValue.ValueZones,
            trueNorthSuppressed: fieldTrueNorthSuppressed,
            secondaryPositional: fieldSecondarySide,
            secondaryPositionalWeight: fieldSecondaryWeight,
            preferredCornerSign: _preferredCornerSign) with
        {
            BasePositionalWeight = dynamicPositionalWeight,
            MaxPositionalCostCap = maxPositionalCostCap
        };
        if (effectiveCombatValue.IsCasting)
        {
            updatedField = updatedField with
            {
                IsCasting = true,
                RemainingCastSec = effectiveCombatValue.RemainingCastSec,
                SlidecastReachYalms = effectiveCombatValue.SlidecastReachYalms,
                CastInterruptPenalty = effectiveCombatValue.CastInterruptPenalty
            };
        }
        if (hasExactParryArc)
            updatedField = updatedField.WithDirectionalParry(parrySourceXZ, parryCenterAngleRad, parryHalfAngleRad);
        effectiveCombatValue = updatedField;

        // 活跃机制/分支/硬约束期间 defaultCombatGoal 保持 MeleeTargetRing，避免 SyncRealtimeGuard 因身位未满足而拒绝安全死区停步；
        // 定向格挡（硬机制绕背）或无活跃机制时保留 PositionalSector 供 EffectiveGoal/诊断读取，而 SolverGoal 仅在 needsCalmPositionalSteer 或定向格挡时下发 PositionalSector。
        if ((directionalParryActive || !hasActiveMechanicOrConstraint) && fieldDesiredSide != PositionalSide.Any)
        {
            defaultCombatGoal = GoalSpec.CreatePositionalSector(
                effectiveCombatValue.TargetPositionXZ,
                impactFacing,
                defaultCombatGoal.MinRangeYalms,
                defaultCombatGoal.MaxRangeYalms,
                fieldDesiredSide,
                uptimeWeight: 3.0f,
                positionalWeight: directionalParryActive ? 2.5f : 1.5f) with
            {
                SoftMarginYalms = settings.Coop.SoftMarginYalms,
                EdgeSoftWeight = 0.5f
            };
        }
        else if (defaultCombatGoal.Kind == GoalKind.PositionalSector)
        {
            defaultCombatGoal = GoalSpec.CreateMeleeTargetRing(
                effectiveCombatValue.TargetPositionXZ,
                defaultCombatGoal.MinRangeYalms,
                defaultCombatGoal.MaxRangeYalms,
                uptimeWeight: 3.0f) with
            {
                SoftMarginYalms = settings.Coop.SoftMarginYalms,
                EdgeSoftWeight = 0.5f
            };
        }

        return new MeleePositionalStageResult(
            Feedback: meleePositionalFeedback,
            ExecutionState: positionalState,
            CoordAllowCalmWalk: coordOut.AllowCalmWalk,
            MechanicsWillWalkWhenDue: coordOut.MechanicsWillWalkWhenDue,
            CalmPositionalTargetSide: calmPositionalTargetSide,
            CalmPositionalTargetFacing: impactFacing);
    }

    private bool UpdateMeleeApproachTuck(
        bool hasValidTarget,
        bool hasDefaultCombatGoal,
        in GoalSpec defaultCombatGoal,
        in CombatValueField effectiveCombatValue,
        in CombatFrame frame,
        bool isUserManualOverride,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        Vector2 playerXZ,
        float nowSec,
        float arrivalDeadbandYalms,
        float safetyMarginYalms,
        out GoalSpec tuckedMeleeGoal,
        out CombatValueField tuckedMeleeCombatValue)
    {
        var currentCombatTargetId = hasValidTarget ? (frame.CurrentTarget.ObjectId ?? 0UL) : 0UL;
        var meleeTargetValid = hasValidTarget
            && hasDefaultCombatGoal
            && effectiveCombatValue.IsActive
            && effectiveCombatValue.IsMelee
            && effectiveCombatValue.HasCombatTarget
            && currentCombatTargetId != 0UL;

        tuckedMeleeGoal = defaultCombatGoal;
        tuckedMeleeCombatValue = effectiveCombatValue;
        if (meleeTargetValid)
        {
            ComputeTuckedApproachGoal(
                in defaultCombatGoal,
                in effectiveCombatValue,
                arrivalDeadbandYalms,
                out tuckedMeleeGoal,
                out tuckedMeleeCombatValue);
        }

        return _meleeApproachTuck.Evaluate(
            meleeTargetValid,
            isUserManualOverride,
            currentCombatTargetId,
            in effectiveCombatValue,
            in tuckedMeleeCombatValue,
            in domain,
            activeHazards,
            playerXZ,
            nowSec,
            safetyMarginYalms);
    }

    private static MicroIntentKind ResolveMicroIntentKind(
        bool hasActiveMechanicOrConstraint,
        bool hasActiveUnexemptLocalKb,
        bool goalIsMandatory,
        bool facingPreLockActive,
        bool needsCombatRangeApproach,
        bool needsCalmPositionalSteer,
        bool isSoftChoreographyDrift,
        bool isMobilityReEngageOnly)
    {
        if (hasActiveMechanicOrConstraint || hasActiveUnexemptLocalKb || goalIsMandatory)
            return MicroIntentKind.HazardAvoidance;
        if (facingPreLockActive)
            return MicroIntentKind.ForcedFacingOrLock;
        if (needsCombatRangeApproach)
            return MicroIntentKind.CombatRangeApproach;
        if (needsCalmPositionalSteer)
            return MicroIntentKind.CalmPositionalSteer;
        if (isSoftChoreographyDrift)
            return MicroIntentKind.SoftChoreographyDrift;
        if (isMobilityReEngageOnly)
            return MicroIntentKind.MobilityReEngageOnly;
        return MicroIntentKind.None;
    }

    /// <summary>单次扫描主目标与硬约束，算出比仲裁默认死区更紧的精确占点到达容差（无更紧要求返回 0）。</summary>
    internal static float ComputeEffectiveArrivalToleranceYalms(
        bool goalIsMandatory,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints)
    {
        const float EmergencyArrivalToleranceYalms = 0.08f;
        var tightGoalDeadband = float.PositiveInfinity;
        if (goalIsMandatory
            && goal.Kind == GoalKind.PointAnchor
            && goal.RequiresExactOccupancy
            && goal.DeadbandYalms > 0f
            && goal.DeadbandYalms < MovementArbiter.MinArrivalDeadbandYalms)
        {
            tightGoalDeadband = goal.DeadbandYalms;
        }

        for (var i = 0; i < hardConstraints.Count; i++)
        {
            var hc = hardConstraints[i].Goal;
            if (hc.Kind == GoalKind.PointAnchor
                && hc.RequiresExactOccupancy
                && hc.DeadbandYalms > 0f
                && hc.DeadbandYalms < MovementArbiter.MinArrivalDeadbandYalms
                && hc.DeadbandYalms < tightGoalDeadband)
            {
                tightGoalDeadband = hc.DeadbandYalms;
            }
        }

        return float.IsFinite(tightGoalDeadband)
            ? Math.Clamp(tightGoalDeadband, EmergencyArrivalToleranceYalms, MovementArbiter.MinArrivalDeadbandYalms)
            : 0f;
    }
}
