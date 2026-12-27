using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;

namespace AEAssist4.Mechanics;

/// <summary>
/// 离散位移状态机系统（独立可测、零堆分配）：
/// 托管延迟位移倒计时、回执去重、到点落点+滑步线段安全复核（透传真实 <c>SnapshotCushionSec</c>）、
/// 孤岛隔离 5 门 Blink 校验、预转向 400ms 超时与紧迫死线步行回退。
/// </summary>
internal static class MobilityFsmSystem
{
    /// <summary>预转向容差弧度。</summary>
    public const float PreFacingToleranceRad = 0.15f;
    /// <summary>延迟位移临近触发前的提前预转向引导窗口（秒）。</summary>
    public const float DelayedPreFacingLeadSec = 0.35f;
    /// <summary>预转向最大等待超时（毫秒）：超时后放弃预转向位移并回退步行避险，防止死锁罚站。</summary>
    public const long PreFacingTimeoutMs = 400L;
    /// <summary>紧迫生存死线（秒）：低于该值时放弃预转向等待直接步行逃离。</summary>
    public const float EmergencyPreFacingAbortSlackSec = 0.25f;
    /// <summary>延迟执行到达判定容差（秒）。</summary>
    public const float ExecuteAtArrivalEpsilonSec = 0.03f;
    /// <summary>延迟计划过期宽限（秒）。</summary>
    public const float DelayedPlanExpiryGraceSec = 0.50f;
    /// <summary>离散位移落点最小安全前瞻（秒）。</summary>
    public const float MobilityLandingSafetyHorizonSec = 0.65f;
    /// <summary>滑步位移最大穿越窗口上限（秒）。</summary>
    public const float MobilitySlideSegmentSafetyHorizonSec = 0.35f;
    /// <summary>本地防重复施放去重时长（毫秒）。</summary>
    public const long LocalMobilityDedupDurationMs = 900L;

    /// <summary>推进单帧离散位移状态机。</summary>
    public static void Process(
        ref MobilitySessionState state,
        in CombatFrame frame,
        in PerceptionFrameSnapshot perception,
        in CombatObjectiveFrameOutput objective,
        in SolverResult result,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        ReadOnlySpan<ForbiddenFacingArc> forbiddenArcs,
        in LatencyBudgetModel latencyBudget,
        in GuardGateOutput gate,
        MechanicsSettings settings,
        bool controlMove,
        bool isCombatStopped,
        bool sinkSuppressActions,
        MechanicsActuationCoordinator? actuationCoordinator,
        CombatScheduler? combatScheduler,
        ref float? effectiveLockedFacingRad,
        out bool mobilityRequestedPreFacing,
        out bool holdPositionForPreFacing)
    {
        mobilityRequestedPreFacing = false;
        holdPositionForPreFacing = false;
        state.IsAwaitingPreFacing = false;
        state.IsDelayingExecution = false;

        var nowSec = perception.NowSec;
        var nowMs = perception.NowMs;

        // 同步调度器回执的在途防重复施放锁。
        if (actuationCoordinator is not null
            && actuationCoordinator.LastConfirmedMobilityAtMs > state.LastObservedConfirmedAtMs)
        {
            state.LastObservedConfirmedAtMs = actuationCoordinator.LastConfirmedMobilityAtMs;
            state.LastObservedConfirmedActionId = actuationCoordinator.LastConfirmedMobilityActionId;
            state.LocalDedupUntilMs = checked(state.LastObservedConfirmedAtMs + LocalMobilityDedupDurationMs);
            state.PendingDelayedMobility = PlannedMobilityAction.None;
            state.HasActiveMobilitySchedule = false;
            state.PreFacingWaitStartedMs = 0L;
            state.LastRequest = null;
        }

        var blocked = !controlMove
            || isCombatStopped
            || gate.StillnessEnforced
            || sinkSuppressActions
            || gate.EffectiveSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic
            || settings.MobilityPolicy == MobilityExecutionPolicy.Disabled
            || gate.ManualOverrideActive;
        if (blocked)
        {
            CancelAll(ref state, actuationCoordinator, combatScheduler);
            return;
        }

        var planned = result.PlannedMobility;
        var currentTargetId = frame.CurrentTarget.ObjectId ?? 0UL;
        if (planned.HasAction)
        {
            if (planned.ExecuteAtSec > nowSec + ExecuteAtArrivalEpsilonSec)
            {
                state.PendingDelayedMobility = planned;
                state.PendingDelayedTargetId = currentTargetId;
                state.PendingDelayedExpiresAtSec = planned.ExecuteAtSec + DelayedPlanExpiryGraceSec;
            }
            else if (state.PendingDelayedMobility.HasAction
                && (state.PendingDelayedMobility.ActionId != planned.ActionId
                    || state.PendingDelayedMobility.EdgeKind != planned.EdgeKind))
            {
                state.PendingDelayedMobility = PlannedMobilityAction.None;
            }
        }
        else if (state.PendingDelayedMobility.HasAction)
        {
            var expired = nowSec > state.PendingDelayedExpiresAtSec;
            var targetSwitchedAway = state.PendingDelayedMobility.EdgeKind == PlannedMobilityEdgeKind.ReEngage
                && state.PendingDelayedTargetId != 0UL
                && currentTargetId != state.PendingDelayedTargetId;
            // 若求解器已处于安全原地停留（无需位移且非紧急），及时清除残留延迟 AnchorReturn/Evade 计划。
            var solverSettledAnchorOrEvade = state.PendingDelayedMobility.EdgeKind is PlannedMobilityEdgeKind.AnchorReturn or PlannedMobilityEdgeKind.Evade
                && !result.PlanNeedsMove
                && result.Tier == SolveTier.L0Stay;
            if (expired || targetSwitchedAway || solverSettledAnchorOrEvade)
            {
                state.PendingDelayedMobility = PlannedMobilityAction.None;
                state.PreFacingWaitStartedMs = 0L;
            }
            else
            {
                planned = state.PendingDelayedMobility;
            }
        }

        if (!planned.HasAction || planned.ActionId == 0u)
        {
            CancelAll(ref state, actuationCoordinator, combatScheduler);
            return;
        }

        // 已在攻击环内时取消返场突进。
        if (planned.EdgeKind == PlannedMobilityEdgeKind.ReEngage
            && objective.EffectiveCombatValue.IsActive
            && objective.EffectiveCombatValue.IsWithinAttackRange(perception.PlayerXZ))
        {
            CancelAll(ref state, actuationCoordinator, combatScheduler);
            return;
        }

        // 已在活跃自身驻留锚点内时取消无意义的 AnchorReturn 延迟计划。
        if (planned.EdgeKind == PlannedMobilityEdgeKind.AnchorReturn
            && perception.HasActiveStationAnchor
            && Vector2.Distance(perception.PlayerXZ, perception.ActiveStationCenterXZ) <= MathF.Max(0.25f, perception.ActiveStationRadiusYalms))
        {
            CancelAll(ref state, actuationCoordinator, combatScheduler);
            return;
        }

        // 同技能在途防重复施放锁。
        if (state.LastObservedConfirmedActionId == planned.ActionId && nowMs < state.LocalDedupUntilMs)
        {
            state.LastRequest = null;
            actuationCoordinator?.ClearMobilityBridgeFlags();
            return;
        }

        var hasSpec = JobMobilityProfile.TryGetAbility(planned.ActionId, out var abilitySpec);
        var tier = hasSpec ? abilitySpec.Tier : MobilityTier.Tier0PureUtility;
        var usage = MapEdgeKindToUsage(planned.EdgeKind, hasSpec ? abilitySpec.Usage : MobilityUsageFlags.Evade);
        var hasMatchingLease = objective.HasActiveMobilityLease
            && objective.ActiveMobilityLease.MatchesAction(planned.ActionId)
            && tier <= objective.ActiveMobilityLease.MaxAllowedTier
            && objective.ActiveMobilityLease.MatchesUsage(usage);

        // 保守默认策略终审：Tier 2 带威力突进无租约且非救命危局严禁下发。
        if (settings.MobilityPolicy == MobilityExecutionPolicy.Conservative
            && tier == MobilityTier.Tier2Damaging
            && !hasMatchingLease
            && !planned.IsSurvivalMandatory)
        {
            CancelAll(ref state, actuationCoordinator, combatScheduler);
            return;
        }

        var mobSolverCfg = settings.Coop.ToSolverConfig();

        // 1. 延迟执行门控：未到点不抢交，提前预转向期不强制锁死 HoldPosition。
        if (planned.ExecuteAtSec > nowSec + ExecuteAtArrivalEpsilonSec)
        {
            state.IsDelayingExecution = true;
            if (state.HasActiveMobilitySchedule)
                CancelPendingScheduleOnly(ref state, actuationCoordinator, combatScheduler);

            if (planned.RequiresPreFacing
                && float.IsFinite(planned.RequiredPreFacingRad)
                && (planned.ExecuteAtSec - nowSec) <= DelayedPreFacingLeadSec
                && effectiveLockedFacingRad is null
                && !WorldHintsAndEdgeLogSystem.IsDirectionInsideActiveForbiddenArc(planned.RequiredPreFacingRad, forbiddenArcs, nowSec, in latencyBudget))
            {
                effectiveLockedFacingRad = planned.RequiredPreFacingRad;
                mobilityRequestedPreFacing = true;
                holdPositionForPreFacing = false;
                state.IsAwaitingPreFacing = true;
            }
            return;
        }

        // 2. 到点安全复核（Blink 过 5 门含孤岛隔离；滑步全程校线段并透传真实 SnapshotCushionSec）。
        var landing = planned.LandingPosXZ;
        if (hasSpec
            && abilitySpec.TargetMode is MobilityTargetMode.TargetEnemy or MobilityTargetMode.TargetEnemyOrAlly or MobilityTargetMode.TargetAlly
            && !TryResolveTargetLanding(in planned, objective.MobilityOptions, perception.PlayerXZ, currentTargetId, out landing))
        {
            CancelAll(ref state, actuationCoordinator, combatScheduler);
            return;
        }
        else if (hasSpec && abilitySpec.TargetMode is MobilityTargetMode.SelfForward or MobilityTargetMode.SelfBackward)
        {
            var travelDist = abilitySpec.TravelDistanceYalms > 0f ? abilitySpec.TravelDistanceYalms : 0f;
            var effectiveFacingRad = planned.RequiresPreFacing && float.IsFinite(planned.RequiredPreFacingRad)
                ? planned.RequiredPreFacingRad
                : perception.SelfFacingRad;
            if (travelDist <= 0.01f || !float.IsFinite(effectiveFacingRad))
            {
                CancelAll(ref state, actuationCoordinator, combatScheduler);
                return;
            }
            var dashAngle = abilitySpec.TargetMode == MobilityTargetMode.SelfForward
                ? effectiveFacingRad
                : effectiveFacingRad + MathF.PI;
            landing = perception.PlayerXZ + (MechanicsMath.DirectionFromFacing(dashAngle) * travelDist);
            if (!float.IsFinite(landing.X) || !float.IsFinite(landing.Y))
            {
                CancelAll(ref state, actuationCoordinator, combatScheduler);
                return;
            }
        }

        var isBlink = hasSpec && abilitySpec.IsBlink;
        var isAnchorReturn = hasSpec && abilitySpec.TargetMode == MobilityTargetMode.AnchorReturn;
        if (!IsMobilityExecutionSafeNow(
                in domain,
                in objective,
                activeHazards,
                futureHazards,
                perception.PlayerXZ,
                landing,
                isBlink,
                isAnchorReturn,
                planned.IsSurvivalMandatory,
                nowSec,
                settings.Coop.SafetyMarginYalms,
                mobSolverCfg.L0HorizonSafeSec,
                mobSolverCfg.SnapshotCushionSec))
        {
            CancelAll(ref state, actuationCoordinator, combatScheduler);
            return;
        }

        // 3. 预转向容差门控（带 400ms 超时与紧迫生存死线步行回退，避免原地罚站卡死）。
        if (planned.RequiresPreFacing && float.IsFinite(planned.RequiredPreFacingRad))
        {
            if (WorldHintsAndEdgeLogSystem.IsDirectionInsideActiveForbiddenArc(planned.RequiredPreFacingRad, forbiddenArcs, nowSec, in latencyBudget))
            {
                CancelAll(ref state, actuationCoordinator, combatScheduler);
                return;
            }

            if (effectiveLockedFacingRad is { } higherLock
                && MathF.Abs(MechanicsMath.WrapAngleRad(higherLock - planned.RequiredPreFacingRad)) > PreFacingToleranceRad)
            {
                CancelAll(ref state, actuationCoordinator, combatScheduler);
                return;
            }

            var angleErr = MathF.Abs(MechanicsMath.WrapAngleRad(perception.SelfFacingRad - planned.RequiredPreFacingRad));
            if (angleErr > PreFacingToleranceRad)
            {
                if (state.PreFacingWaitStartedMs <= 0L)
                    state.PreFacingWaitStartedMs = nowMs;

                var waitElapsedMs = Math.Max(0L, nowMs - state.PreFacingWaitStartedMs);
                // 按单调等待超时（400ms）或紧迫生存余量（0 <= SlackToDeadlineSec < 0.25s）中止预转向并回退步行；
                // 当计划为必选求生位移且步行余量已 < 0（步行已无可能逃脱，如舞者必死圈内前冲）时，保留预转向窗口直至对齐或超时，绝不在首帧放弃唯一救命位移。
                var walkCanStillEscape = !planned.IsSurvivalMandatory
                    || (float.IsFinite(result.SlackToDeadlineSec) && result.SlackToDeadlineSec >= 0f);
                var tightSurvivalSlack = walkCanStillEscape
                    && float.IsFinite(result.SlackToDeadlineSec)
                    && result.SlackToDeadlineSec < EmergencyPreFacingAbortSlackSec;
                if (waitElapsedMs >= PreFacingTimeoutMs || tightSurvivalSlack)
                {
                    // 预转向超时或生存死线逼近：放弃本次预转向位移，回退步行逃生。
                    CancelAll(ref state, actuationCoordinator, combatScheduler);
                    return;
                }

                if (state.HasActiveMobilitySchedule)
                    CancelPendingScheduleOnly(ref state, actuationCoordinator, combatScheduler);
                effectiveLockedFacingRad = planned.RequiredPreFacingRad;
                mobilityRequestedPreFacing = true;
                holdPositionForPreFacing = true;
                state.IsAwaitingPreFacing = true;
                return;
            }

            state.PreFacingWaitStartedMs = 0L;
            effectiveLockedFacingRad ??= planned.RequiredPreFacingRad;
        }
        else
        {
            state.PreFacingWaitStartedMs = 0L;
        }

        // 4. 构造零分配 MobilityScheduleRequest 并下发。
        var isGroundTarget = hasSpec && abilitySpec.TargetMode == MobilityTargetMode.GroundTarget;
        var targetEntityId = isGroundTarget
            ? 0UL
            : (planned.TargetEntityId != 0UL
                ? planned.TargetEntityId
                : (hasSpec && abilitySpec.TargetMode == MobilityTargetMode.TargetEnemy
                    ? currentTargetId
                    : frame.Player.ObjectId));
        if (!isGroundTarget && targetEntityId == 0UL)
        {
            CancelAll(ref state, actuationCoordinator, combatScheduler);
            return;
        }

        var ponrMs = planned.IsSurvivalMandatory ? nowMs : checked(nowMs + 800L);
        var deadlineMs = planned.IsSurvivalMandatory ? checked(nowMs + 1_500L) : checked(nowMs + 2_000L);
        var minReserve = hasMatchingLease
            ? objective.ActiveMobilityLease.MinChargesToReserve
            : (hasSpec ? abilitySpec.DefaultMinReserveCharges : (byte)0);
        var allowLast = planned.IsSurvivalMandatory || (hasMatchingLease && objective.ActiveMobilityLease.AllowLastCharge);
        var maxConsume = hasMatchingLease ? objective.ActiveMobilityLease.MaxChargesToConsume : (byte)1;
        var animLockMs = hasSpec && abilitySpec.AnimationLockMs > 0 ? abilitySpec.AnimationLockMs : 600;

        var req = new MobilityScheduleRequest(
            ActionId: planned.ActionId,
            Tier: tier,
            Usage: usage,
            Policy: settings.MobilityPolicy,
            EarliestMs: nowMs,
            PonrMs: ponrMs,
            DeadlineMs: deadlineMs,
            TargetObjectId: targetEntityId,
            IsTargetArea: isGroundTarget,
            TargetLocation: isGroundTarget ? new Vector3(planned.LandingPosXZ.X, perception.PlayerPos3D.Y, planned.LandingPosXZ.Y) : default,
            IsSurvivalMandatory: planned.IsSurvivalMandatory,
            HasActiveLease: hasMatchingLease,
            MaxChargesToConsume: maxConsume,
            MinChargesToReserve: minReserve,
            AllowLastCharge: allowLast,
            AnimationLockMs: animLockMs,
            Source: MobilityScheduleRequest.DefaultMechanicsSource);

        state.PendingDelayedMobility = PlannedMobilityAction.None;
        state.HasActiveMobilitySchedule = true;
        state.LastRequest = req;
        actuationCoordinator?.PublishPendingMobility(
            in req,
            perception.PlayerXZ,
            landing,
            isBlink,
            req.DeadlineMs,
            unchecked((long)frame.Header.RuntimeSessionId));
        combatScheduler?.RequestMobilityActionScheduled(in req);
    }

    private static bool TryResolveTargetLanding(
        in PlannedMobilityAction planned,
        in MobilityOptionBuffer options,
        Vector2 player,
        ulong currentTargetId,
        out Vector2 landing)
    {
        landing = default;
        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            if (option.ActionId != planned.ActionId || option.TargetEntityId != planned.TargetEntityId)
                continue;

            if (option.TargetMode == MobilityEdgeTargetMode.TargetEnemy && planned.TargetEntityId != currentTargetId)
                return false;
            if ((option.IsSurvivalOnly && !planned.IsSurvivalMandatory) || !option.TryGetTargetLanding(player, out landing))
                return false;

            // 目标移动后，后跳仍须落在计划的逃生方向一侧。
            return (option.UsageFlags & MobilityEdgeUsageFlags.Backstep) == 0
                || Vector2.Dot(planned.LandingPosXZ - player, landing - player) > 0f;
        }
        return false;
    }

    /// <summary>取消仅在途调度（保留延迟计划与预转向状态）。</summary>
    public static void CancelPendingScheduleOnly(
        ref MobilitySessionState state,
        MechanicsActuationCoordinator? actuationCoordinator,
        CombatScheduler? combatScheduler)
    {
        state.HasActiveMobilitySchedule = false;
        state.LastRequest = null;
        actuationCoordinator?.RequestCancelPendingMobility();
        combatScheduler?.CancelScheduledMobilityAction(MobilityScheduleRequest.DefaultMechanicsSource);
    }

    /// <summary>取消全部延迟计划与在途调度。</summary>
    public static void CancelAll(
        ref MobilitySessionState state,
        MechanicsActuationCoordinator? actuationCoordinator,
        CombatScheduler? combatScheduler)
    {
        state.ResetTransient();
        actuationCoordinator?.RequestCancelPendingMobility();
        combatScheduler?.CancelScheduledMobilityAction(MobilityScheduleRequest.DefaultMechanicsSource);
    }

    /// <summary>评估瞬移/滑步落点与穿越路径是否安全（含 Blink 5 门与孤岛隔离门控）。</summary>
    internal static bool IsMobilityExecutionSafeNow(
        in WalkableDomain domain,
        in CombatObjectiveFrameOutput objective,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 playerXZ,
        Vector2 landingXZ,
        bool isBlink,
        bool isAnchorReturn,
        bool isSurvivalMandatory,
        float nowSec,
        float safetyMargin,
        float solverHorizonSec = 0f,
        float snapshotCushionSec = 0f)
    {
        // 门 1：当前时刻与驻留视野内落点可行走（与 MobilityEdgePlanner 视界对齐，防止救命位移与锚点回归互相抖动）。
        var landHorizonSec = isSurvivalMandatory && !isAnchorReturn
            ? 1.5f
            : (solverHorizonSec > 0f ? MathF.Max(1.5f, solverHorizonSec) : MobilityLandingSafetyHorizonSec);
        var landHorizon = nowSec + landHorizonSec;
        if (!WorldHintsAndEdgeLogSystem.IsLandingWalkable(in domain, landingXZ, nowSec, isBlink)
            || !WorldHintsAndEdgeLogSystem.IsLandingWalkable(in domain, landingXZ, landHorizon, isBlink))
            return false;

        // 门 2：孤岛隔离校验（Blink 仅豁免中线碰撞，若落点在断开的孤岛且不满足必达硬约束，严禁跳死/困死）。
        if (isBlink && domain.FloorGrid is { HasData: true, HasConnectivity: true } floorGrid
            && floorGrid.TryWorldToCell(landingXZ, out var gx, out var gz))
        {
            var reach = floorGrid.ReachabilityMap[(gz * DynamicFloorGrid.GridSide) + gx];
            if (reach == FloorReachability.DisconnectedIsland)
            {
                var satisfiesHard = objective.GoalIsMandatory
                    && objective.HardConstraints.IsAllSatisfiedAt(landingXZ, inActiveStationAnchor: true, nowSec);
                if (!satisfiesHard)
                    return false;
            }
        }

        // 门 3：落点不得破坏活跃硬约束。
        if (!isSurvivalMandatory && !objective.HardConstraints.IsEmpty
            && !objective.HardConstraints.IsAllSatisfiedAt(landingXZ, inActiveStationAnchor: true, nowSec))
        {
            return false;
        }

        // 门 4：落点在驻留窗内避开当前及未来威胁（内部跳过 KnockbackPreImage）。
        if (WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(activeHazards, landingXZ, nowSec, landHorizon, safetyMargin, snapshotCushionSec) < 0f)
            return false;
        if (!futureHazards.IsEmpty
            && WorldHintsAndEdgeLogSystem.EvaluateMinHazardSdfOverWindow(futureHazards, landingXZ, nowSec, landHorizon, safetyMargin, snapshotCushionSec) < 0f)
        {
            return false;
        }

        // 门 5：非 Blink 滑步位移全程校线段（透传真实 snapshotCushionSec，修复硬编码 0.10f 缺陷）。
        if (!isBlink)
        {
            var dist = Vector2.Distance(playerXZ, landingXZ);
            var dashDurationSec = Math.Clamp(dist / 30.0f, 0.12f, MobilitySlideSegmentSafetyHorizonSec);
            var endSec = nowSec + dashDurationSec;
            if (!IsSlideDashSegmentSafe(in domain, activeHazards, playerXZ, landingXZ, nowSec, endSec, safetyMargin, snapshotCushionSec, checkWalkable: true))
                return false;
            if (!futureHazards.IsEmpty
                && !IsSlideDashSegmentSafe(in domain, futureHazards, playerXZ, landingXZ, nowSec, endSec, safetyMargin, snapshotCushionSec, checkWalkable: false))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 滑步位移线段复核：全程禁止穿越空洞/死亡墙及起点未占用的威胁，透传调用方 <paramref name="snapshotCushionSec"/>。
    /// </summary>
    internal static bool IsSlideDashSegmentSafe(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float startTimeSec,
        float endTimeSec,
        float safetyMargin,
        float snapshotCushionSec,
        bool checkWalkable)
    {
        const float ClearThreshold = -0.01f;
        var cushion = MathF.Max(0f, snapshotCushionSec);
        var dist = Vector2.Distance(startXZ, endXZ);
        if (!float.IsFinite(dist))
            return false;

        if (checkWalkable && domain.FloorGrid is { HasData: true } floorGrid && !floorGrid.IsSegmentClearOfWalls(startXZ, endXZ))
            return false;

        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);
        var count = Math.Min(hazards.Length, 64);
        var startOccupiedMask = 0UL;
        Span<float> startOccSdf = stackalloc float[64];
        Span<float> prevOccSdf = stackalloc float[64];

        for (var i = 0; i < count; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            // 登记与整个位移窗 [startTimeSec, endTimeSec + cushion] 重叠且起点已身处其中的预告威胁，
            // 防止滑步途中越过 StartSec - cushion 门限被误判为新踏入的致命威胁而拒绝逃生。
            if (h.EndSec <= startTimeSec || h.StartSec - cushion > endTimeSec)
                continue;

            var sdf0 = h.SignedDistanceAt(startXZ, startTimeSec) - safetyMargin;
            if (sdf0 < ClearThreshold)
            {
                startOccupiedMask |= 1UL << i;
                startOccSdf[i] = sdf0;
                prevOccSdf[i] = sdf0;
            }
        }

        var activeOccupiedMask = startOccupiedMask;
        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = Vector2.Lerp(startXZ, endXZ, t);
            var evalSec = startTimeSec + ((endTimeSec - startTimeSec) * t);

            if (checkWalkable && !domain.ContainsWalkable(p, evalSec))
                return false;

            for (var i = 0; i < count; i++)
            {
                ref readonly var h = ref hazards[i];
                if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                    continue;
                if (h.EndSec <= evalSec || h.StartSec - cushion > evalSec)
                    continue;

                var sdf = h.SignedDistanceAt(p, evalSec) - safetyMargin;
                var bit = 1UL << i;
                if ((activeOccupiedMask & bit) == 0UL)
                {
                    if (float.IsNaN(sdf) || sdf < ClearThreshold)
                        return false;
                }
                else
                {
                    if (s > 0 && (float.IsNaN(sdf) || sdf < prevOccSdf[i] - 0.02f))
                        return false;
                    prevOccSdf[i] = sdf;
                    if (sdf >= ClearThreshold)
                        activeOccupiedMask &= ~bit;
                }
            }
        }

        if (activeOccupiedMask != 0UL)
        {
            for (var i = 0; i < count; i++)
            {
                var bit = 1UL << i;
                if ((activeOccupiedMask & bit) != 0UL && prevOccSdf[i] <= startOccSdf[i] + 0.05f)
                    return false;
            }
        }

        return true;
    }

    private static MobilityUsageFlags MapEdgeKindToUsage(PlannedMobilityEdgeKind edgeKind, MobilityUsageFlags fallback) => edgeKind switch
    {
        PlannedMobilityEdgeKind.ReEngage => MobilityUsageFlags.ReEngage,
        PlannedMobilityEdgeKind.AnchorReturn => MobilityUsageFlags.ReturnToAnchor,
        PlannedMobilityEdgeKind.Evade => MobilityUsageFlags.Evade,
        _ => fallback
    };
}
