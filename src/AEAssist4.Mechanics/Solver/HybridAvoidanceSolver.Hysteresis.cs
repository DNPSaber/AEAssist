using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>混合避险求解器的安全/应急目标承诺迟滞、硬边距驻留判定与放宽触发评估。</summary>
public sealed partial class HybridAvoidanceSolver
{
    private static float ComputeSafeTargetHysteresisBonus(
        Vector2 candidate,
        Vector2 selfPos,
        Vector2 lastSafeTarget,
        bool useSafeHysteresis,
        in HysteresisTuning hyst)
    {
        if (!useSafeHysteresis)
            return 0f;

        var d = Vector2.Distance(candidate, lastSafeTarget);
        float bonus;
        if (d <= hyst.SafeTargetHysteresisMatchRadiusYalms)
            bonus = hyst.SafeTargetHysteresisBonusYalms;
        else if (d < hyst.SafeTargetHysteresisFadeRadiusYalms)
            bonus = hyst.SafeTargetHysteresisBonusYalms * (1f - ((d - hyst.SafeTargetHysteresisMatchRadiusYalms) / (hyst.SafeTargetHysteresisFadeRadiusYalms - hyst.SafeTargetHysteresisMatchRadiusYalms)));
        else
            bonus = 0f;

        var prevVec = lastSafeTarget - selfPos;
        var candVec = candidate - selfPos;
        var prevLenSq = prevVec.LengthSquared();
        var candLenSq = candVec.LengthSquared();
        if (prevLenSq > 0.04f && candLenSq > 0.04f)
        {
            var invNorm = 1f / MathF.Sqrt(prevLenSq * candLenSq);
            var cos = Vector2.Dot(prevVec, candVec) * invNorm;
            if (cos >= 0.35f)
                bonus += hyst.SafeTargetHysteresisDirBonusYalms * cos;
            else if (cos < -0.40f)
                bonus -= hyst.SafeTargetHysteresisReversalPenaltyYalms;
        }

        return bonus;
    }

    private bool _relaxSuppressOuterRim;
    private GoalKind _relaxGoalKind;
    private Vector2 _relaxGoalTarget;
    private bool _relaxHasSoftDriftOuterTarget;
    private Vector2 _relaxSoftDriftCenter;

    private void EvaluateRelaxationTriggers(
        in SolverResult res,
        in SolverPlayerState player,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        float nowSec,
        bool selfInStationAnchor,
        out bool abandonedHard,
        out bool abandonedStationAnchor,
        out bool abandonedAttackRange,
        out bool abandonedCast,
        out bool abandonedAnchor,
        out bool tightDeadline)
    {
        _relaxSuppressOuterRim = false;
        _relaxGoalKind = legacyGoal.Kind;
        _relaxGoalTarget = legacyGoal.TargetPosition;
        if (legacyGoal.Kind == GoalKind.StayOutside)
            _relaxSuppressOuterRim = true;
        if (useLayeredObjective && !hardConstraints.IsEmpty)
        {
            var primary = hardConstraints.PrimaryGoal;
            if (primary.Kind != GoalKind.None)
            {
                _relaxGoalKind = primary.Kind;
                _relaxGoalTarget = primary.TargetPosition;
                if (primary.Kind == GoalKind.StayOutside)
                    _relaxSuppressOuterRim = true;
            }
        }
        if (combatValue.IsActive && combatValue.ValueZones.TryGetSoftDriftZone(out var sdZone))
        {
            _relaxHasSoftDriftOuterTarget = true;
            _relaxSoftDriftCenter = sdZone.CenterXZ;
        }
        else
        {
            _relaxHasSoftDriftOuterTarget = false;
            _relaxSoftDriftCenter = Vector2.Zero;
        }
        abandonedHard = useLayeredObjective
            ? !hardConstraints.IsAllSatisfiedAt(res.TargetPoint, player.HasActiveStationAnchor, nowSec)
            : (legacyGoal.Kind is GoalKind.SoakDisk or GoalKind.SoakCorridor or GoalKind.StayOutside && !legacyGoal.IsSatisfiedAt(res.TargetPoint, player.HasActiveStationAnchor));
        abandonedStationAnchor = selfInStationAnchor && !res.StayedInStationAnchor;
        abandonedAttackRange = combatValue.IsActive
            && combatValue.HasCombatTarget
            && !combatValue.IsWithinAttackRange(res.TargetPoint);
        abandonedAnchor = combatValue.DidLeavePrimarySelfAnchor(player.Position, res.TargetPoint, nowSec);
        abandonedCast = (player.IsCasting || (combatValue.IsActive && combatValue.IsCasting))
            && (res.MustInterruptCast
                || (combatValue.IsActive && combatValue.IsCasting && combatValue.SlidecastReachYalms > 0.05f
                    && res.RequiredMoveDistanceYalms > combatValue.SlidecastReachYalms + 0.05f));
        tightDeadline = res.Tier != SolveTier.L0Stay && (res.MustInterruptCast || res.SlackToDeadlineSec < 0f);
    }

    private static float GetEffectiveMoveDistance(in SolverResult res)
        => res.PlanNeedsMove ? res.RequiredMoveDistanceYalms : 0f;

    private static bool IsExcessiveDetour(in SolverResult res, in SolverConfig cfg)
        => res.Tier != SolveTier.Unavoidable
            && res.PlanNeedsMove
            && res.RequiredMoveDistanceYalms >= cfg.EffectiveTuning.L0.DetourRelaxTriggerDistYalms;

    private static bool QualifiesForDetourSavings(
        float currentDistYalms,
        float candidateDistYalms,
        float minSavingsYalms,
        float maxDistRatio,
        float triggerDistYalms)
        => currentDistYalms >= triggerDistYalms
            && candidateDistYalms <= currentDistYalms - minSavingsYalms
            && candidateDistYalms <= currentDistYalms * maxDistRatio;

    private static bool RegressesRelaxationTriggers(
        bool curAbandonedHard, bool curAbandonedStation, bool curAbandonedRange,
        bool curAbandonedCast, bool curAbandonedAnchor, bool curTightDeadline,
        bool candAbandonedHard, bool candAbandonedStation, bool candAbandonedRange,
        bool candAbandonedCast, bool candAbandonedAnchor, bool candTightDeadline)
        => (!curAbandonedHard && candAbandonedHard)
            || (!curAbandonedStation && candAbandonedStation)
            || (!curAbandonedRange && candAbandonedRange)
            || (!curAbandonedCast && candAbandonedCast)
            || (!curAbandonedAnchor && candAbandonedAnchor)
            || (!curTightDeadline && candTightDeadline);

    private bool RegressesIntoOuterRimSliver(in WalkableDomain domain, Vector2 currentTarget, Vector2 candidateTarget, in SolverConfig cfg)
    {
        var l0 = cfg.EffectiveTuning.L0;
        if (domain.Arena.IsUnbounded || IsRelaxationOuterRimAllowed(in domain, l0.OuterRimGoalSuppressMarginYalms))
            return false;
        var candEdgeDist = domain.Arena.SignedDistanceInside(candidateTarget, applyPlayerInset: true);
        if (candEdgeDist >= l0.DetourRelaxMinRimClearanceYalms)
            return false;
        var currentEdgeDist = domain.Arena.SignedDistanceInside(currentTarget, applyPlayerInset: true);
        return candEdgeDist < currentEdgeDist - l0.DetourRelaxRimRegressionToleranceYalms;
    }

    /// <summary>供测试及调用方显式校验外圈窄带退化判定（活跃追踪波或外圈目标生效时允许贴边绕行）。</summary>
    internal static bool RegressesIntoOuterRimSliver(
        in WalkableDomain domain,
        Vector2 currentTarget,
        Vector2 candidateTarget,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        bool hasTrailingWaveHazard = false,
        in SolverConfig cfg = default)
    {
        var l0 = cfg.EffectiveTuning.L0;
        if (domain.Arena.IsUnbounded
            || hasTrailingWaveHazard
            || MultiWaveLookahead.ShouldSuppressOuterRimAvoidance(in domain, in legacyGoal, in hardConstraints, in combatValue, useLayeredObjective, l0.OuterRimGoalSuppressMarginYalms))
        {
            return false;
        }
        var candEdgeDist = domain.Arena.SignedDistanceInside(candidateTarget, applyPlayerInset: true);
        if (candEdgeDist >= l0.DetourRelaxMinRimClearanceYalms)
            return false;
        var currentEdgeDist = domain.Arena.SignedDistanceInside(currentTarget, applyPlayerInset: true);
        return candEdgeDist < currentEdgeDist - l0.DetourRelaxRimRegressionToleranceYalms;
    }

    private bool IsRelaxationOuterRimAllowed(in WalkableDomain domain, float outerRimGoalSuppressMarginYalms)
    {
        if (_relaxSuppressOuterRim)
            return true;
        if (_relaxGoalKind is GoalKind.PointAnchor or GoalKind.SoakDisk or GoalKind.SoakCorridor
            && domain.Arena.SignedDistanceInside(_relaxGoalTarget, applyPlayerInset: true) < outerRimGoalSuppressMarginYalms)
        {
            return true;
        }
        if (_relaxHasSoftDriftOuterTarget
            && domain.Arena.SignedDistanceInside(_relaxSoftDriftCenter, applyPlayerInset: true) < outerRimGoalSuppressMarginYalms)
        {
            return true;
        }
        return false;
    }

    private static bool IsContinuingSoakPullIn(
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        bool useLayeredObjective,
        Vector2 selfPos,
        Vector2 lastSafeTarget,
        bool inActiveStationAnchor,
        float nowSec,
        float arrivalDeadbandYalms)
    {
        if (Vector2.Distance(selfPos, lastSafeTarget) <= arrivalDeadbandYalms)
            return false;

        if (useLayeredObjective)
        {
            if (!hardConstraints.IsAllSatisfiedAt(lastSafeTarget, inActiveStationAnchor, nowSec))
                return false;
            for (var i = 0; i < hardConstraints.Count; i++)
            {
                var g = hardConstraints[i].Goal;
                if (g.EntryRadiusYalms <= 0f)
                    continue;
                var selfPen = g.ComputeInnerPullPenalty(selfPos);
                if (selfPen > 0.05f && g.ComputeInnerPullPenalty(lastSafeTarget) < selfPen - 0.10f)
                    return true;
            }
            return false;
        }

        if (goal.EntryRadiusYalms <= 0f || !goal.IsSatisfiedAt(lastSafeTarget, inActiveStationAnchor))
            return false;
        var penSelf = goal.ComputeInnerPullPenalty(selfPos);
        return penSelf > 0.05f && goal.ComputeInnerPullPenalty(lastSafeTarget) < penSelf - 0.10f;
    }

    private static bool HasActiveInnerPullPenalty(
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        bool useLayeredObjective,
        Vector2 pos)
    {
        if (useLayeredObjective)
        {
            for (var i = 0; i < hardConstraints.Count; i++)
            {
                var g = hardConstraints[i].Goal;
                if (g.EntryRadiusYalms > 0f && g.ComputeInnerPullPenalty(pos) > 0.05f)
                    return true;
            }
            return false;
        }

        return goal.EntryRadiusYalms > 0f && goal.ComputeInnerPullPenalty(pos) > 0.05f;
    }

    private static bool IsCombatValueSatisfiedAtSelf(
        in CombatValueField combatValue,
        Vector2 selfPos,
        bool includeSoftDrift = true,
        bool allowPositionalBreak = true)
    {
        if (!combatValue.IsActive)
            return true;
        if (combatValue.HasCombatTarget && !combatValue.IsWithinAttackRange(selfPos))
            return false;
        if (combatValue.HasDirectionalParry && combatValue.IsInsideDirectionalParry(selfPos))
            return false;
        var zonePenalty = includeSoftDrift
            ? combatValue.ValueZones.ComputeTotalLeavePenalty(selfPos, combatValue.TrueNorthAvailableWeight, 0f)
            : combatValue.ValueZones.ComputeAnchorPenalty(selfPos, 0f);
        if (zonePenalty > 0.01f)
            return false;
        if (allowPositionalBreak)
        {
            if (combatValue.ComputeEffectivePositionalWeight() > 0.5f && !combatValue.IsWithinSatisfiedPositionalSector(selfPos))
                return false;
            if (combatValue.ComputeEffectiveSecondaryPositionalWeight() > 0.5f && !combatValue.IsWithinLegalSecondaryPositionalSector(selfPos))
                return false;
        }
        return true;
    }

    private static bool IsWithinStayBounds(in WalkableDomain domain, Vector2 pos)
    {
        if (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(pos))
            return false;
        if (!domain.LearnedDeathwall.IsUnbounded && !domain.LearnedDeathwall.ContainsPlayer(pos))
            return false;
        if (domain.FloorGrid is { HasData: true } fg && fg.GetCellState(pos) == DynamicFloorCellState.Blocked)
            return false;
        return true;
    }

    private static bool IsPlayerThreatenedAtHardMargin(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        bool useLayeredObjective,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig hardCfg)
    {
        if (!IsWithinStayBounds(in domain, player.Position))
            return true;

        if (useLayeredObjective)
        {
            for (var i = 0; i < hardConstraints.Count; i++)
            {
                var entry = hardConstraints[i];
                if (entry.Priority < HardConstraintPriority.High)
                    continue;
                if (entry.Goal.Kind != GoalKind.None && !entry.Goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor))
                    return true;
            }
        }
        else if (goal.Kind is GoalKind.SoakDisk or GoalKind.SoakCorridor or GoalKind.StayOutside
            && !goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor))
        {
            return true;
        }

        // 独立复查硬安全裕度：不修改 workspace 已有航点与活跃威胁状态。
        var effHorizonSec = ComputeEffectiveHorizonSec(workspace, player.Position, nowSec, in hardCfg, allowLongCastExpansion: true);
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, effHorizonSec, in hardCfg, out _);
        return float.IsNaN(stayMinSdf) || stayMinSdf < 0f;
    }

    private static bool CanStayAtHardMargin(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig hardCfg)
    {
        if (!IsWithinStayBounds(in domain, player.Position))
            return false;
        var hardOk = useLayeredObjective
            ? hardConstraints.IsAllSatisfiedAt(player.Position, player.HasActiveStationAnchor, nowSec)
            : goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor);
        if (!hardOk)
            return false;

        workspace.BeginFrame();
        var traversalState = player.TraversalState;
        var activeCount = LoadActiveHazards(workspace, hazards, nowSec, in traversalState);
        if (!IsCombatValueSatisfiedAtSelf(in combatValue, player.Position, includeSoftDrift: false, allowPositionalBreak: activeCount == 0))
            return false;
        var effHorizonSec = ComputeEffectiveHorizonSec(workspace, player.Position, nowSec, in hardCfg, allowLongCastExpansion: true);
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, effHorizonSec, in hardCfg, out _);
        return stayMinSdf >= 0f;
    }

    /// <summary>
    /// 安全优先的跨层（L0↔L2）与大跳（如月环近/远对侧）目标保持门控：
    /// 仅当上一帧已承诺目标仍完全安全、可达、满足硬约束与截止死线、且未损失攻击距离/核心锚点时，
    /// 才在最小承诺窗与切换阈值内抑制同等安全且同等前瞻代价的目标间的高频来回翻转（零堆分配）。
    /// </summary>
    private bool TryHoldPreviousSafeTarget(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in SolverConfig config,
        in LatencyBudgetModel latencyBudget,
        float nowSec,
        float speed,
        float earliestThreatSec,
        float stage0RefEndSec,
        bool enforceJointHorizon,
        bool anyInStationAnchor,
        bool anyWithinSlidecast,
        float singleStepCap,
        float maxRatchetCap,
        Vector2 candTarget,
        SolveTier candTier,
        float candCost,
        float candCtg,
        bool candHasWait,
        out Vector2 heldPt,
        out float heldDist,
        out float heldSdf,
        out float heldCtg,
        out float heldCvCost)
    {
        heldPt = candTarget;
        heldDist = 0f;
        heldSdf = float.NegativeInfinity;
        heldCtg = 0f;
        heldCvCost = 0f;

        if (!_hasLastSafeTarget || (candHasWait && _lastSafeHadWait))
            return false;

        var jumpDist = Vector2.Distance(candTarget, _lastSafeTarget);
        var isCrossTier = (candHasWait && !_lastSafeHadWait)
            || (_lastSafeTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined
                && candTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined
                && _lastSafeTier != candTier);
        var hyst = config.EffectiveTuning.Hysteresis;
        var l0 = config.EffectiveTuning.L0;
        var isLargeJump = jumpDist > hyst.SafeTargetLargeJumpDistanceYalms;

        // 仅在跨层切换、等待方案抢占非等待承诺或大跳时介入；同层小幅收敛（<= 1.0y 或 <= 3.5y）保持自由平滑。
        if (!isLargeJump && !candHasWait && (!isCrossTier || jumpDist <= hyst.SafeTargetSwitchResetRadiusYalms))
            return false;

        var prevClamped = domain.ClampWalkable(_lastSafeTarget, nowSec);
        if (!domain.ContainsWalkable(prevClamped, nowSec))
            return false;

        heldDist = Vector2.Distance(player.Position, prevClamped);
        if (heldDist <= MathF.Max(l0.UnsafeMoveThresholdYalms, config.ArrivalDeadbandYalms))
            return false;

        var arrivePrevSec = nowSec + (heldDist / speed);
        var staySafetyFloorSec = enforceJointHorizon
            ? MathF.Max(config.L0MinDwellSec, (nowSec + config.L0HorizonSafeSec) - arrivePrevSec)
            : config.L0MinDwellSec;
        var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arrivePrevSec
            ? MathF.Max(staySafetyFloorSec, (earliestThreatSec - arrivePrevSec) + 0.1f)
            : staySafetyFloorSec;

        heldSdf = EvaluateHorizonMinSdf(workspace, prevClamped, arrivePrevSec, evalHorizon, config, out _);
        if (float.IsNaN(heldSdf) || heldSdf < 0f)
            return false;

        var prevHardOk = useLayeredObjective
            ? hardConstraints.IsAllSatisfiedAt(prevClamped, player.HasActiveStationAnchor, nowSec)
            : goal.IsSatisfiedAt(prevClamped, player.HasActiveStationAnchor);
        if (!prevHardOk)
            return false;

        var hasUrgentHard = !enforceJointHorizon
            && (useLayeredObjective
                ? !hardConstraints.IsAllSatisfiedAt(player.Position, player.HasActiveStationAnchor, nowSec)
                : (goal.Kind != GoalKind.None && !goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor)));
        var holdPolicy = SegmentTraversalPolicy.DelayedEscape(allowPreActiveCrossing: hasUrgentHard);
        if (!AnalyticRefiner.IsSegmentClear(workspace, in domain, player.Position, prevClamped, nowSec, arrivePrevSec, in config, in holdPolicy))
            return false;

        // 截止死线安全检查：若旧目标已来不及跑达而新候选来得及，立即零延迟切换。
        var budgetSec = MathF.Max(config.SnapshotCushionSec, latencyBudget.ComputeExitMarginSec(willStopAtGoal: true));
        var prevTravelSec = MathF.Max(0f, heldDist - config.ArrivalDeadbandYalms) / speed;
        var prevSlack = float.IsFinite(earliestThreatSec)
            ? earliestThreatSec - nowSec - prevTravelSec - budgetSec
            : float.PositiveInfinity;
        if (prevSlack < 0f)
            return false;

        var inMinCommitWindow = (nowSec - _lastSafeSwitchSec) >= 0f
            && (nowSec - _lastSafeSwitchSec) < hyst.SafeTargetMinCommitSec;
        var waitOverridesNonWait = candHasWait && !_lastSafeHadWait;
        var imminentDeadline = float.IsFinite(earliestThreatSec)
            && (earliestThreatSec - nowSec) <= hyst.SafeTargetImminentWaitBlockSec;

        // 绝不因稳定门控阻断对攻击距离或主锚点（如黑魔纹）的即时恢复；
        // 带等待（Aftermath/SIPP wait）候选在最小承诺窗内或临近快照死线（<=1.6s）时禁止借攻击距离恢复抢占已承诺的立即逃生，
        // 防止在多波激光/红圈期反复从 L0Analytic 切回原地 Wait（takeover=None）触发 250ms 周期急停乒乓。
        if (!(waitOverridesNonWait && (inMinCommitWindow || imminentDeadline)) && combatValue.IsActive)
        {
            if (combatValue.HasCombatTarget
                && !combatValue.IsWithinAttackRange(prevClamped)
                && combatValue.IsWithinAttackRange(candTarget))
            {
                return false;
            }
            if (combatValue.DidLeavePrimarySelfAnchor(player.Position, prevClamped, nowSec)
                && !combatValue.DidLeavePrimarySelfAnchor(player.Position, candTarget, nowSec))
            {
                return false;
            }
        }

        heldCtg = workspace.ActiveFutureHazardCount > 0
            ? MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, prevClamped, arrivePrevSec, stage0RefEndSec, in combatValue, in config)
            : 0f;
        var prevHystBonus = ComputeSafeTargetHysteresisBonus(prevClamped, player.Position, _lastSafeTarget, useSafeHysteresis: true, in hyst);
        var prevCost = MultiWaveLookahead.EvaluateUnifiedCost(
            prevClamped, player.Position, heldDist, waitDurationSec: 0f, heldSdf, heldCtg,
            in goal, in hardConstraints, in combatValue, useLayeredObjective,
            in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
            hysteresisBonus: prevHystBonus, out heldCvCost);

        // 若旧目标仍落入 Stage +1 未来波次而新候选能显著降低前瞻逃生代价，
        // 放开跨层/承诺窗高阈值（仍要求统一总代价严格更优，避免牺牲读条或攻击距离）。
        var improvesFutureWave = workspace.ActiveFutureHazardCount > 0
            && heldCtg > 0f
            && candCtg + hyst.SafeTargetFutureCostImproveYalms < heldCtg;
        var requiredMargin = improvesFutureWave
            ? hyst.SafeTargetFutureOverrideMarginYalms
            : (inMinCommitWindow
                ? hyst.SafeTargetCommitOverrideCostYalms
                : MathF.Max(
                    waitOverridesNonWait ? hyst.SafeTargetWaitOverrideNonWaitMarginYalms : 0f,
                    MathF.Max(
                        isLargeJump ? hyst.SafeTargetLargeJumpMarginYalms : 0f,
                        isCrossTier ? hyst.SafeTargetCrossTierMarginYalms : 0f)));

        if (candCost < prevCost - requiredMargin)
            return false;

        heldPt = prevClamped;
        return true;
    }

    /// <summary>
    /// 已错失快照窗口（L0/L2 降级为 <see cref="SolveTier.Unavoidable"/>）时的应急方向承诺保护：
    /// 防止因到达时刻晚于威胁结束时刻导致 <c>arriveSec &gt; EndSec</c> 的远端候选绕过 <see cref="ComputeEmergencyEscapePoint"/>
    /// 迟滞并在对称场地间大跳翻转；若候选在 <c>evalSec</c> 下已真正安全（SDF &gt;= 0）则立即零延迟放行。
    /// </summary>
    private bool TryHoldPreviousEmergencyTarget(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 selfPos,
        Vector2 candPt,
        float nowSec,
        float earliestThreatSec,
        in SolverConfig cfg,
        out Vector2 heldPt,
        out float heldDist,
        out float heldSdf)
    {
        heldPt = candPt;
        heldDist = 0f;
        heldSdf = float.NegativeInfinity;

        var hyst = cfg.EffectiveTuning.Hysteresis;
        if (!_hasLastEmergencyTarget || MathF.Abs(nowSec - _lastEmergencySec) > hyst.EmergencyHysteresisWindowSec)
            return false;

        var useActiveHorizon = !float.IsFinite(earliestThreatSec);
        var evalSec = useActiveHorizon ? nowSec : MathF.Max(nowSec, earliestThreatSec);
        var committedClamped = domain.ClampWalkable(_lastEmergencyTarget, evalSec);
        if (!domain.ContainsWalkable(committedClamped, evalSec)
            || !AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, committedClamped, nowSec, evalSec))
        {
            return false;
        }

        var prevSdf = EvaluateEmergencyFallbackSdf(ws, committedClamped, nowSec, evalSec, useActiveHorizon, in cfg);
        var selfSdf = EvaluateEmergencyFallbackSdf(ws, selfPos, nowSec, evalSec, useActiveHorizon, in cfg);
        var finiteSelfSdf = float.IsNaN(selfSdf) ? float.NegativeInfinity : selfSdf;
        if (float.IsNaN(prevSdf)
            || (finiteSelfSdf >= 0f && prevSdf < 0f)
            || prevSdf < finiteSelfSdf - hyst.EmergencyKeepCommittedMaxLossSdf)
            return false;

        var candEvalSdf = EvaluateEmergencyFallbackSdf(ws, candPt, nowSec, evalSec, useActiveHorizon, in cfg);
        if (float.IsNaN(candEvalSdf))
            return false;

        // 若新候选在当前判定时刻本身已真正安全（SDF >= 0），绝不阻塞升级。
        if (candEvalSdf >= 0f && prevSdf < 0f)
            return false;

        var jumpDist = Vector2.Distance(candPt, committedClamped);
        if (jumpDist <= 1.0f)
            return false;

        var inMinCommitWindow = (nowSec - _lastEmergencySwitchSec) >= 0f
            && (nowSec - _lastEmergencySwitchSec) < hyst.EmergencyMinCommitSec;
        var requiredMargin = jumpDist > hyst.EmergencyLargeJumpDistanceYalms
            ? hyst.EmergencyLargeJumpMarginYalms
            : hyst.EmergencyHysteresisMarginYalms;
        if (!inMinCommitWindow && candEvalSdf >= prevSdf + requiredMargin)
            return false;

        heldDist = Vector2.Distance(selfPos, committedClamped);
        if (heldDist <= cfg.EffectiveTuning.L0.UnsafeMoveThresholdYalms)
            return false;

        heldPt = committedClamped;
        heldSdf = prevSdf;
        return true;
    }
}
