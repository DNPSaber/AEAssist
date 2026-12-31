using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 离散位移边（Evade-Edge / Re-engage-Edge / AnchorReturn）运动学安全校验与净收益择优规划器（纯计算、零堆分配）。
/// </summary>
internal static class MobilityEdgePlanner
{
    private const float DefaultAnimationLockSec = 0.60f;
    private const float AnimationLockCostRateYalms = 1.5f;
    private const float EvadeMinImprovementYalms = 1.5f;
    private const float EvadeMinWalkDistanceYalms = 6.0f;
    private const float EvadeTargetAllyMinWalkDistanceYalms = 8.0f;
    private const float EvadeMinDisplacementYalms = 5.0f;
    private const float EvadeMinSavedWalkYalms = 4.5f;
    private const float SurvivalMobilityMinWalkYalms = 1.5f;
    private const float EvadeFixedDashMinWalkYalms = 6.0f;
    private const float ReEngageMinSavedWalkYalms = 2.5f;
    private const float ReEngageFixedDashMinSavedWalkYalms = 4.5f;
    private const float ReEngageFixedDashInnerMarginYalms = 0.5f;
    private const float ReEngageMinNetBenefitYalms = 1.0f;
    private const float ReEngageGcdBonusYalms = 6.0f;
    private const float DelayedReEngageMaxWaitSec = 3.0f;
    private const int MaxOptionCandidates = 24;

    /// <summary>
    /// 在完成纯步行求解后，评估离散位移边（救命躲避边、优价躲避边、立即/余波返场突进边），输出最优 <see cref="PlannedMobilityAction"/>。
    /// </summary>
    public static bool TryPlan(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in MobilityOptionBuffer mobilityOptions,
        in SolverResult walkResult,
        float walkUnifiedCost,
        float earliestThreatSec,
        float stage0RefEndSec,
        float nowSec,
        float speed,
        float effectiveGcdSec,
        in SolverConfig cfg,
        bool isPlayerThreatenedAtHardMargin,
        out PlannedMobilityAction plannedAction,
        out float plannedLandingMinSdf,
        out float plannedStage1CostToGo,
        out float plannedCombatValueCost,
        out bool replacesCurrentMove)
    {
        plannedAction = PlannedMobilityAction.None;
        plannedLandingMinSdf = walkResult.TargetMinHazardSdf;
        plannedStage1CostToGo = walkResult.Stage1CostToGoYalms;
        plannedCombatValueCost = walkResult.CombatValueCost;
        replacesCurrentMove = false;

        if (mobilityOptions.IsEmpty)
            return false;

        // 1. 判定纯步行是否处于无法按时逃生的真实生存必选危局：
        //    仅当玩家在硬安全裕度下确实身处威胁/越界/违反强制硬约束，且所需步程 >= SurvivalMobilityMinWalkYalms (1.5y)
        //    （或步行目标仍深陷致命危险 > 1.5y 确属无路可走）时才允许升级为生存必选，
        //    防止 0.42y 等短距离贴边微步误触 HardMobility 触发 8y 队友以太步。
        var walkDistForSurvival = walkResult.PlanNeedsMove ? walkResult.RequiredMoveDistanceYalms : 0f;
        var deeplyTrappedWithNoShortExit = !walkResult.PlanNeedsMove
            && walkResult.Tier == SolveTier.Unavoidable
            && walkResult.TargetMinHazardSdf < -SurvivalMobilityMinWalkYalms;
        var isSurvivalMandatory = isPlayerThreatenedAtHardMargin
            && (walkDistForSurvival >= SurvivalMobilityMinWalkYalms || deeplyTrappedWithNoShortExit)
            && (walkResult.Tier == SolveTier.Unavoidable
                || walkResult.UrgencyTier == GuideUrgencyTier.Unavoidable
                || (walkResult.PlanNeedsMove
                    && float.IsFinite(earliestThreatSec)
                    && walkResult.SlackToDeadlineSec < -0.05f
                    && !walkResult.WantSprint));

        // 2. 优先尝试 Evade-Edge / AnchorReturn（救命或综合代价显著优于纯步行）。
        if (TryPlanEvadeOrAnchorEdge(
            ws, in domain, in player, in legacyGoal, in hardConstraints, in combatValue, useLayeredObjective,
            in mobilityOptions, in walkResult, walkUnifiedCost, isSurvivalMandatory, isPlayerThreatenedAtHardMargin,
            earliestThreatSec, stage0RefEndSec, nowSec, speed, effectiveGcdSec, in cfg,
            out plannedAction, out plannedLandingMinSdf, out plannedStage1CostToGo, out plannedCombatValueCost))
        {
            replacesCurrentMove = true;
            return true;
        }

        // 若纯步行已是死局且无可用救命位移，直接返回（不尝试非救命返场）。
        if (isSurvivalMandatory)
            return false;

        // 3. 尝试 Re-engage-Edge（近战处于攻击环外：立即转火/返场突进，或等当前钢铁/脚下 AoE 结算后立刻返场突进）。
        if (combatValue.IsActive && combatValue.IsMelee && combatValue.HasCombatTarget)
        {
            if (TryPlanReEngageEdge(
                ws, in domain, in player, in hardConstraints, in combatValue, useLayeredObjective,
                in mobilityOptions, in walkResult, nowSec, speed, effectiveGcdSec, in cfg,
                out plannedAction, out plannedLandingMinSdf, out plannedStage1CostToGo, out plannedCombatValueCost,
                out replacesCurrentMove))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryPlanEvadeOrAnchorEdge(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in MobilityOptionBuffer options,
        in SolverResult walkResult,
        float walkUnifiedCost,
        bool isSurvivalMandatory,
        bool isPlayerThreatenedAtHardMargin,
        float earliestThreatSec,
        float stage0RefEndSec,
        float nowSec,
        float speed,
        float effectiveGcdSec,
        in SolverConfig cfg,
        out PlannedMobilityAction bestAction,
        out float bestMinSdf,
        out float bestCtg,
        out float bestCvCost)
    {
        bestAction = PlannedMobilityAction.None;
        bestMinSdf = float.NegativeInfinity;
        bestCtg = 0f;
        bestCvCost = 0f;

        var startPos = player.Position;
        var walkDist = walkResult.PlanNeedsMove ? walkResult.RequiredMoveDistanceYalms : 0f;
        var walkViolatesHard = useLayeredObjective
            ? !hardConstraints.IsAllSatisfiedAt(walkResult.TargetPoint, player.HasActiveStationAnchor, nowSec)
            : (legacyGoal.Kind != GoalKind.None && !legacyGoal.IsSatisfiedAt(walkResult.TargetPoint, player.HasActiveStationAnchor));
        var walkDamagesAnchorOrCast = combatValue.IsActive
            && ((combatValue.DidLeavePrimarySelfAnchor(startPos, walkResult.TargetPoint, nowSec))
                || walkResult.MustInterruptCast);
        var walkDamagesOutput = walkDamagesAnchorOrCast
            || (combatValue.IsActive && combatValue.HasCombatTarget && !combatValue.IsWithinAttackRange(walkResult.TargetPoint));

        // 若无任何威胁死线、非生存危局且未破坏硬约束或读条/锚点（例如仅因近战转火远距小怪需追击），
        // 应交由后续 Re-engage-Edge 专职规划，避免把纯返场突进误判为 Evade-Edge。
        var hasHazardOrConstraintTrigger = isSurvivalMandatory
            || float.IsFinite(earliestThreatSec)
            || walkViolatesHard
            || walkDamagesAnchorOrCast
            || (useLayeredObjective && !hardConstraints.IsEmpty)
            || (!useLayeredObjective && legacyGoal.Kind != GoalKind.None);
        if (!hasHazardOrConstraintTrigger)
            return false;

        // 非生存危局下，若纯步行本身很短且未损伤输出/硬约束，或滑步棘轮可零损处理，直接走步行，避免白白消耗位移冷却。
        if (!isSurvivalMandatory && walkDist < EvadeMinWalkDistanceYalms && !walkDamagesOutput && !walkViolatesHard)
            return false;
        if (!isSurvivalMandatory
            && walkResult.Regime == CasterMovementRegime.SlidecastRatchet
            && !walkResult.MustInterruptCast
            && !walkViolatesHard)
        {
            return false;
        }

        var bestScore = isSurvivalMandatory ? float.PositiveInfinity : walkUnifiedCost - EvadeMinImprovementYalms;
        var found = false;
        var startOutsideHazards = !isSurvivalMandatory
            && !walkViolatesHard
            && !walkDamagesOutput
            && !walkResult.WantSprint
            && walkResult.SlackToDeadlineSec >= 1.5f
            && domain.ContainsWalkable(startPos, nowSec)
            && EvaluateHorizonMinSdfLocal(ws, startPos, nowSec, MathF.Max(0.1f, cfg.L0HorizonSafeSec), in cfg) >= 0f;
        Span<Vector2> cands = stackalloc Vector2[MaxOptionCandidates];

        for (var i = 0; i < options.Count; i++)
        {
            var opt = options[i];
            if (!opt.IsValid)
                continue;
            if (opt.IsSurvivalOnly && !isSurvivalMandatory)
                continue;

            var stackDash = opt.StackTargetId != 0UL && !isSurvivalMandatory;
            if (stackDash && (opt.TargetMode != MobilityEdgeTargetMode.TargetAlly
                || !legacyGoal.IsPartyStack || legacyGoal.Kind != GoalKind.SoakDisk
                || legacyGoal.TargetEntityId != opt.StackTargetId
                || !float.IsFinite(legacyGoal.DeadlineSec) || legacyGoal.DeadlineSec <= nowSec
                || legacyGoal.IsSatisfiedAt(startPos) || walkDist < EvadeTargetAllyMinWalkDistanceYalms
                || (player.IsCasting && !player.SlidecastWindowActive)))
            {
                continue;
            }

            var meleeEscape = opt.PreferMeleeUptime && !isSurvivalMandatory && !stackDash;
            if (meleeEscape && (!isPlayerThreatenedAtHardMargin || !walkResult.PlanNeedsMove))
                continue;

            var allowedForEvade = (opt.UsageFlags & (MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.Backstep | MobilityEdgeUsageFlags.AnchorReturn | MobilityEdgeUsageFlags.AllySnap)) != 0
                || (isSurvivalMandatory && opt.UsageFlags != MobilityEdgeUsageFlags.None);
            if (!allowedForEvade)
                continue;

            // 读条中非救命时，若技能不能断条或强行断条无收益，跳过。
            if (!isSurvivalMandatory && player.IsCasting && !player.SlidecastWindowActive && !opt.CanBreakCast)
                continue;

            var candCount = EmitEvadeCandidatesForOption(
                ws, in domain, startPos, in opt, in walkResult, in hardConstraints, in combatValue, useLayeredObjective, nowSec, in cfg, cands);

            var animLock = opt.AnimationLockSec > 0f ? opt.AnimationLockSec : DefaultAnimationLockSec;
            var actDelay = MathF.Max(0f, opt.ActivationDelaySec);
            var usagePenalty = MathF.Max(0f, opt.UsageCostPenaltyYalms);
            var animPenalty = animLock * AnimationLockCostRateYalms;

            var isFixedDirectionDash = opt.TargetMode is MobilityEdgeTargetMode.SelfForward or MobilityEdgeTargetMode.SelfBackward
                || opt.IsEnemyBackstep;
            if (!isSurvivalMandatory && isFixedDirectionDash && !walkViolatesHard && !walkDamagesOutput
                && (walkDist < EvadeFixedDashMinWalkYalms || startOutsideHazards))
            {
                continue;
            }
            if (!isSurvivalMandatory
                && opt.TargetMode == MobilityEdgeTargetMode.TargetAlly
                && !walkViolatesHard
                && !walkResult.MustInterruptCast
                && !(meleeEscape && walkDamagesOutput)
                && walkDist < EvadeTargetAllyMinWalkDistanceYalms)
            {
                continue;
            }

            for (var ci = 0; ci < candCount; ci++)
            {
                var landing = cands[ci];
                if (meleeEscape && !MobilityEdgeOption.CanMaintainMelee(in combatValue, landing))
                    continue;
                if (stackDash && (!legacyGoal.IsSatisfiedAt(landing)
                    || combatValue.IsInsideDirectionalParry(landing)
                    || (combatValue.IsWithinAttackRange(walkResult.TargetPoint) && !combatValue.IsWithinAttackRange(landing))))
                {
                    continue;
                }
                var dispDist = Vector2.Distance(startPos, landing);
                if (dispDist <= 0.25f)
                    continue;
                if (!isSurvivalMandatory
                    && opt.TargetMode != MobilityEdgeTargetMode.AnchorReturn
                    && !walkViolatesHard
                    && !walkDamagesOutput
                    && dispDist < EvadeMinDisplacementYalms)
                {
                    continue;
                }
                if (opt.TargetMode == MobilityEdgeTargetMode.AnchorReturn
                    && !isSurvivalMandatory
                    && !float.IsFinite(earliestThreatSec))
                {
                    continue;
                }
                if (!isSurvivalMandatory && isFixedDirectionDash && !walkViolatesHard && !walkDamagesOutput
                    && dispDist > (walkDist * 1.8f) + 2.0f)
                {
                    continue;
                }

                if (!ValidateDisplacementKinematics(
                    ws, in domain, startPos, landing, in opt, nowSec, earliestThreatSec, in cfg,
                    checkBeforeEarliestThreat: isSurvivalMandatory || float.IsFinite(earliestThreatSec),
                    isSurvivalMandatory: isSurvivalMandatory,
                    out var landSec, out var dashDurSec, out var landingMinSdf))
                {
                    continue;
                }

                if ((isSurvivalMandatory || stackDash)
                    && !MeetsDashDeadlines(in player, landing, nowSec, actDelay, dashDurSec, opt.KinematicsKind,
                        in legacyGoal, in hardConstraints, useLayeredObjective))
                {
                    continue;
                }

                // 严禁位移边缘（含 TargetAlly 以太步 / AnchorReturn 魔纹步）把玩家带出必踩塔/分摊/硬约束区域；
                // 即使步行本身尚未满足硬约束，TargetAlly/AnchorReturn 若落点仍违反硬约束，
                // 也仅允许在「严格缩小违背代价且不落入危险区」时放行（否则一律拒接，防止飞向错误分摊组或偏离点位）。
                var landingViolatesHard = useLayeredObjective
                    ? !hardConstraints.IsAllSatisfiedAt(landing, inActiveStationAnchor: false, landSec)
                    : (legacyGoal.Kind != GoalKind.None && !legacyGoal.IsSatisfiedAt(landing, inActiveStationAnchor: false));
                if (landingViolatesHard)
                {
                    if (stackDash || meleeEscape || !walkViolatesHard)
                        continue;

                    if (opt.TargetMode is MobilityEdgeTargetMode.TargetAlly or MobilityEdgeTargetMode.AnchorReturn)
                    {
                        var startHardPen = ComputeHardConstraintViolationPenalty(in legacyGoal, in hardConstraints, useLayeredObjective, startPos, nowSec);
                        var walkHardPen = ComputeHardConstraintViolationPenalty(in legacyGoal, in hardConstraints, useLayeredObjective, walkResult.TargetPoint, nowSec);
                        var landHardPen = ComputeHardConstraintViolationPenalty(in legacyGoal, in hardConstraints, useLayeredObjective, landing, landSec);
                        if (!(landHardPen < MathF.Min(startHardPen, walkHardPen) - 0.5f))
                            continue;
                    }
                }

                var ctg = ws.ActiveFutureHazardCount > 0
                    ? MultiWaveLookahead.ComputeTwoStepCostToGo(ws, in domain, landing, landSec, stage0RefEndSec, in combatValue, in cfg)
                    : 0f;

                var castBreakExtra = player.IsCasting && !player.SlidecastWindowActive && opt.CanBreakCast && !isSurvivalMandatory
                    ? (combatValue.IsActive && combatValue.CastInterruptPenalty > 0f ? combatValue.CastInterruptPenalty : CombatValueField.DefaultCastInterruptPenalty)
                    : 0f;

                var evalMoveCostOverride = MathF.Min(0.5f, dashDurSec * speed * 0.25f);
                var baseUnified = EvaluateMobilityEndpointCost(
                    landing, startPos, evalMoveCostOverride, landingMinSdf, ctg,
                    in legacyGoal, in hardConstraints, in combatValue, useLayeredObjective,
                    in player, nowSec, castBreakExtra, out var cvCost);

                var totalScore = baseUnified + usagePenalty + animPenalty + (actDelay * 2.0f);
                if (totalScore >= bestScore)
                    continue;

                ComputePreFacing(in opt, startPos, landing, out var reqFacing, out var preFacingRad);
                var edgeKind = opt.TargetMode == MobilityEdgeTargetMode.AnchorReturn
                    ? PlannedMobilityEdgeKind.AnchorReturn
                    : PlannedMobilityEdgeKind.Evade;
                var savedWalk = isSurvivalMandatory
                    ? MathF.Max(walkDist, dispDist)
                    : MathF.Max(0f, walkDist - evalMoveCostOverride);
                if (!isSurvivalMandatory
                    && opt.TargetMode != MobilityEdgeTargetMode.AnchorReturn
                    && !walkViolatesHard
                    && !walkDamagesOutput
                    && savedWalk < EvadeMinSavedWalkYalms)
                {
                    continue;
                }
                var savedGcds = meleeEscape || stackDash
                    ? EstimateMeleeDowntimeSaved(in combatValue, startPos, walkResult.TargetPoint, walkDist, speed,
                        actDelay + MathF.Max(dashDurSec, animLock), effectiveGcdSec)
                    : EstimateEvadeSavedGcds(in walkResult, in combatValue, landing, savedWalk, dashDurSec, speed, effectiveGcdSec, isSurvivalMandatory);
                if (stackDash && !MobilityEdgeOption.CanMaintainMelee(in combatValue, landing))
                    savedGcds = 0f;
                if (meleeEscape && walkDist < EvadeTargetAllyMinWalkDistanceYalms && savedGcds <= 0f)
                    continue;

                bestScore = totalScore;
                bestMinSdf = landingMinSdf;
                bestCtg = ctg;
                bestCvCost = cvCost;
                bestAction = new PlannedMobilityAction
                {
                    HasAction = true,
                    ActionId = opt.ActionId,
                    EdgeKind = edgeKind,
                    LandingPosXZ = landing,
                    RequiredPreFacingRad = preFacingRad,
                    RequiresPreFacing = reqFacing,
                    TargetEntityId = opt.TargetEntityId,
                    StackTargetId = stackDash ? opt.StackTargetId : 0UL,
                    ExecuteAtSec = nowSec,
                    NetSavedWalkYalms = savedWalk,
                    NetSavedGcds = savedGcds,
                    IsSurvivalMandatory = isSurvivalMandatory
                };
                found = true;
            }
        }

        return found;
    }

    private static bool TryPlanReEngageEdge(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in MobilityOptionBuffer options,
        in SolverResult walkResult,
        float nowSec,
        float speed,
        float effectiveGcdSec,
        in SolverConfig cfg,
        out PlannedMobilityAction bestAction,
        out float bestMinSdf,
        out float bestCtg,
        out float bestCvCost,
        out bool replacesCurrentMove)
    {
        bestAction = PlannedMobilityAction.None;
        bestMinSdf = walkResult.TargetMinHazardSdf;
        bestCtg = walkResult.Stage1CostToGoYalms;
        bestCvCost = walkResult.CombatValueCost;
        replacesCurrentMove = false;

        var bossPos = combatValue.TargetPositionXZ;
        var meleeMaxR = combatValue.EffectiveMaxAttackRangeYalms;

        // 区分两种返场场景：
        // A. 当前已安全（或正在向目标走近），但自身处于近战环外（如转火远距小怪 / AOE 刚判定结束）-> 立即返场 (ExecuteAtSec = nowSec)。
        // B. 当前脚下/近战环被即将结算的钢铁 AOE 覆盖，玩家停在或退向圈外安全缘 -> 规划在余波结束时刻立刻突进返场 (ExecuteAtSec = aoe.EndSec + 0.08s)。
        var selfDistToBoss = Vector2.Distance(player.Position, bossPos);
        var selfOutOfRange = selfDistToBoss > meleeMaxR + 0.5f;
        var useWalkTarget = walkResult.PlanNeedsMove && !combatValue.IsWithinAttackRange(walkResult.TargetPoint);
        var anchorPos = useWalkTarget ? walkResult.TargetPoint : player.Position;
        var anchorReadySec = useWalkTarget ? nowSec + MathF.Max(0f, walkResult.EstimatedTravelSec) : nowSec;
        var anchorDepartOffsetSec = float.PositiveInfinity;
        var hasAnchor = true;
        if (walkResult.HasSippWait)
        {
            // 路径终点在危险消退后才可到达，返场位移从此前的等待点起步。
            anchorPos = walkResult.WaitPoint;
            hasAnchor = TryGetWaitWindow(ws, player.Position, anchorPos, speed, nowSec, out anchorReadySec, out anchorDepartOffsetSec);
        }
        var anchorDistToBoss = Vector2.Distance(anchorPos, bossPos);
        var anchorOutOfRange = hasAnchor && anchorDistToBoss > meleeMaxR + 0.5f;

        if (!selfOutOfRange && !anchorOutOfRange)
            return false;

        // 构造候选执行时刻：优先 nowSec（当当前在环外且近战环可立刻安全进入），其次各即将结算的覆盖近战环威胁的 EndSec + 0.08s。
        Span<float> execTimes = stackalloc float[6];
        Span<Vector2> execStarts = stackalloc Vector2[6];
        var execCount = 0;

        if (selfOutOfRange)
        {
            execTimes[execCount] = nowSec;
            execStarts[execCount] = player.Position;
            execCount++;
        }

        if (anchorOutOfRange)
        {
            for (var hi = 0; hi < ws.ActiveHazardCount && execCount < execTimes.Length; hi++)
            {
                ref readonly var h = ref ws.Hazards[hi];
                if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                    continue;
                if (h.EndSec <= nowSec + 0.05f || h.EndSec > nowSec + DelayedReEngageMaxWaitSec)
                    continue;
                // 仅关注覆盖 Boss 附近近战区域的即将结算威胁。
                if (h.SignedDistanceAt(bossPos, MathF.Max(nowSec, h.StartSec)) > meleeMaxR)
                    continue;

                var tExec = MathF.Max(anchorReadySec, h.EndSec + MultiWaveLookahead.AftermathClearanceBufferSec);
                // 路径记录的是相对时间且经 SIPP 时间步长量化；仅在等待点不可走或实际等待期间不安全时才拒绝延迟返场。
                if (walkResult.HasSippWait && !domain.ContainsWalkable(anchorPos, tExec))
                    continue;
                if (walkResult.HasSippWait && tExec - nowSec > anchorDepartOffsetSec + 1e-3f)
                {
                    var waitSafe = EvaluateHorizonMinSdfLocal(ws, anchorPos, anchorReadySec, tExec - anchorReadySec, in cfg);
                    if (float.IsNaN(waitSafe) || waitSafe < 0f)
                        continue;
                }
                var dup = false;
                for (var k = 0; k < execCount; k++)
                {
                    if (MathF.Abs(execTimes[k] - tExec) <= 0.05f && Vector2.DistanceSquared(execStarts[k], anchorPos) <= 0.04f)
                    {
                        dup = true;
                        break;
                    }
                }
                if (!dup)
                {
                    execTimes[execCount] = tExec;
                    execStarts[execCount] = anchorPos;
                    execCount++;
                }
            }
        }

        var bestNetBenefit = ReEngageMinNetBenefitYalms;
        var found = false;
        Span<Vector2> cands = stackalloc Vector2[MaxOptionCandidates];

        for (var ei = 0; ei < execCount; ei++)
        {
            var execSec = execTimes[ei];
            var launchPos = execStarts[ei];
            var isDelayed = execSec > nowSec + 0.05f;

            // 若延迟执行，确认起跳锚点在等待期间安全。
            if (isDelayed && execSec > anchorReadySec + 0.02f)
            {
                var waitSdf = EvaluateHorizonMinSdfLocal(ws, launchPos, anchorReadySec, execSec - anchorReadySec, in cfg);
                if (float.IsNaN(waitSdf) || waitSdf < 0f)
                    continue;
            }

            var walkDistToMelee = MathF.Max(0f, Vector2.Distance(launchPos, bossPos) - meleeMaxR);
            if (walkDistToMelee < ReEngageMinSavedWalkYalms)
                continue;

            for (var oi = 0; oi < options.Count; oi++)
            {
                var opt = options[oi];
                if (!opt.IsValid || opt.IsSurvivalOnly || opt.IsEnemyBackstep)
                    continue;
                if ((opt.UsageFlags & (MobilityEdgeUsageFlags.ReEngage | MobilityEdgeUsageFlags.AnchorReturn)) == 0)
                    continue;
                if (opt.TargetMode is not (MobilityEdgeTargetMode.TargetEnemy
                    or MobilityEdgeTargetMode.SelfForward
                    or MobilityEdgeTargetMode.GroundTarget
                    or MobilityEdgeTargetMode.AnchorReturn))
                {
                    continue;
                }
                if (!isDelayed && player.IsCasting && !player.SlidecastWindowActive && !opt.CanBreakCast)
                    continue;

                var isFixedForwardDash = opt.TargetMode == MobilityEdgeTargetMode.SelfForward;
                if (isFixedForwardDash && walkDistToMelee < ReEngageFixedDashMinSavedWalkYalms)
                    continue;

                var candCount = EmitReEngageCandidatesForOption(launchPos, in opt, in combatValue, cands);
                var animLock = opt.AnimationLockSec > 0f ? opt.AnimationLockSec : DefaultAnimationLockSec;
                var usagePenalty = MathF.Max(0f, opt.UsageCostPenaltyYalms);
                var animPenalty = animLock * AnimationLockCostRateYalms;

                for (var ci = 0; ci < candCount; ci++)
                {
                    var landing = cands[ci];
                    if (useLayeredObjective && !hardConstraints.IsAllSatisfiedAt(landing, player.HasActiveStationAnchor, execSec))
                        continue;

                    var landingDistToBoss = Vector2.Distance(landing, bossPos);
                    var remAfter = MathF.Max(0f, landingDistToBoss - meleeMaxR);
                    var netSavedWalk = walkDistToMelee - remAfter;
                    if (isFixedForwardDash)
                    {
                        var solidInnerLimit = MathF.Max(0.5f, meleeMaxR - ReEngageFixedDashInnerMarginYalms);
                        if (remAfter > 0.1f || landingDistToBoss > solidInnerLimit || netSavedWalk < ReEngageFixedDashMinSavedWalkYalms)
                            continue;
                    }
                    else if (netSavedWalk < ReEngageMinSavedWalkYalms)
                    {
                        continue;
                    }

                    if (!ValidateDisplacementKinematics(
                        ws, in domain, launchPos, landing, in opt, execSec, earliestThreatSec: float.PositiveInfinity, in cfg,
                        checkBeforeEarliestThreat: false,
                        isSurvivalMandatory: false,
                        out var landSec, out var dashDurSec, out var landingMinSdf))
                    {
                        continue;
                    }

                    // 避开 Boss 定向格挡扇区。
                    if (combatValue.HasDirectionalParry && combatValue.IsInsideDirectionalParry(landing))
                        continue;

                    var walkOutSec = walkDistToMelee / speed;
                    var dashOutSec = dashDurSec + (remAfter / speed);
                    var netSavedGcds = MathF.Max(0f, (walkOutSec - dashOutSec) / effectiveGcdSec);

                    var ctg = ws.ActiveFutureHazardCount > 0
                        ? MultiWaveLookahead.ComputeTwoStepCostToGo(ws, in domain, landing, landSec, landSec + 0.5f, in combatValue, in cfg)
                        : 0f;
                    var netBenefit = netSavedWalk + (netSavedGcds * ReEngageGcdBonusYalms) - usagePenalty - animPenalty - (ctg * 0.4f);
                    if (netBenefit <= bestNetBenefit)
                        continue;

                    ComputePreFacing(in opt, launchPos, landing, out var reqFacing, out var preFacingRad);
                    bestNetBenefit = netBenefit;
                    bestMinSdf = landingMinSdf;
                    bestCtg = ctg;
                    bestCvCost = combatValue.EvaluateCost(landing, launchPos, landingMinSdf, ctg, pathLengthOverrideYalms: remAfter);
                    bestAction = new PlannedMobilityAction
                    {
                        HasAction = true,
                        ActionId = opt.ActionId,
                        EdgeKind = PlannedMobilityEdgeKind.ReEngage,
                        LandingPosXZ = landing,
                        RequiredPreFacingRad = preFacingRad,
                        RequiresPreFacing = reqFacing,
                        TargetEntityId = opt.TargetEntityId,
                        ExecuteAtSec = execSec,
                        NetSavedWalkYalms = netSavedWalk,
                        NetSavedGcds = netSavedGcds,
                        IsSurvivalMandatory = false
                    };
                    replacesCurrentMove = !isDelayed;
                    found = true;
                }
            }
        }

        return found;
    }

    private static bool TryGetWaitWindow(
        SolverWorkspace ws, Vector2 start, Vector2 waitPoint, float speed, float nowSec,
        out float readySec, out float departOffsetSec)
    {
        readySec = nowSec;
        departOffsetSec = 0f;
        for (var i = 0; i < ws.WaypointCount; i++)
        {
            var point = ws.Waypoints[i];
            var arrival = ws.WaypointArriveTimes[i];
            var departure = ws.WaypointDepartTimes[i];
            // 与生成轨迹时采用的最短步行时间保持一致。
            readySec = MathF.Max(readySec + Vector2.Distance(start, point) / speed, nowSec + arrival);
            if (departure - arrival > 0.05f || ws.WaypointModes[i] == TrajectoryMoveMode.Wait)
            {
                departOffsetSec = departure;
                return point == waitPoint && float.IsFinite(departOffsetSec) && readySec <= nowSec + departOffsetSec + 1e-3f;
            }
            start = point;
        }
        return false;
    }

    private static bool MeetsDashDeadlines(
        in SolverPlayerState player, Vector2 landing, float nowSec, float actDelay, float dashDurationSec,
        MobilityEdgeKinematics kinematics,
        in GoalSpec legacyGoal, in HardConstraintBuffer hardConstraints, bool useLayeredObjective)
    {
        // Each timed goal can resolve at a different point along the dash.
        var count = useLayeredObjective ? hardConstraints.Count : 1;
        for (var i = 0; i < count; i++)
        {
            var goal = useLayeredObjective ? hardConstraints[i].Goal : legacyGoal;
            if (goal.Kind == GoalKind.None || !float.IsFinite(goal.DeadlineSec)
                || goal.DeadlineSec <= 0f || goal.DeadlineSec <= nowSec)
                continue;

            var elapsed = goal.DeadlineSec - nowSec - actDelay;
            if (elapsed > dashDurationSec)
                continue;
            var fraction = kinematics == MobilityEdgeKinematics.Blink
                ? (elapsed >= dashDurationSec ? 1f : 0f)
                : Math.Clamp(elapsed / dashDurationSec, 0f, 1f);
            if (!goal.IsSatisfiedAt(Vector2.Lerp(player.Position, landing, fraction), player.HasActiveStationAnchor))
                return false;
        }
        return true;
    }

    private static bool ValidateDisplacementKinematics(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 startPos,
        Vector2 landing,
        in MobilityEdgeOption opt,
        float execSec,
        float earliestThreatSec,
        in SolverConfig cfg,
        bool checkBeforeEarliestThreat,
        bool isSurvivalMandatory,
        out float landSec,
        out float dashDurationSec,
        out float landingMinSdf)
    {
        landSec = execSec;
        dashDurationSec = MobilityTransitModel.BlinkDurationSec;
        landingMinSdf = float.NegativeInfinity;

        if (!float.IsFinite(landing.X) || !float.IsFinite(landing.Y))
            return false;

        var dist = Vector2.Distance(startPos, landing);
        // 对目标施放的动作已按实体距离检查过射程。
        if (opt.TargetMode is not (MobilityEdgeTargetMode.TargetEnemy or MobilityEdgeTargetMode.TargetAlly)
            && !opt.IsWithinRange(dist))
            return false;

        var actDelay = MathF.Max(0f, opt.ActivationDelaySec);
        var dashStartSec = execSec + actDelay;
        dashDurationSec = MobilityTransitModel.ComputeTransitDurationSec(dist, opt.KinematicsKind == MobilityEdgeKinematics.Blink);
        landSec = dashStartSec + dashDurationSec;

        if (checkBeforeEarliestThreat
            && float.IsFinite(earliestThreatSec)
            && earliestThreatSec > execSec + 0.05f)
        {
            if (isSurvivalMandatory)
            {
                // 生存必选救命位移允许在快照缓冲窗内起跳：Blink 须在真实生效时刻前落地，SlideDash 须在生效前起步并由下方连续线段复核在 h.StartSec 前脱出。
                var survivalArrivalSec = opt.KinematicsKind == MobilityEdgeKinematics.Blink ? landSec : dashStartSec;
                if (survivalArrivalSec > earliestThreatSec)
                    return false;
            }
            else if (landSec > earliestThreatSec - cfg.SnapshotCushionSec + 0.02f)
            {
                return false;
            }
        }

        // 1. 落点必须位于可行走台面内（禁止跳入空洞或死亡墙外）；
        //    纯瞬移允许越过断崖落到孤岛实体地面（无界模式下 GroundTarget Blink 须为已证实物理地面，防盲跳虚空）；
        //    地面滑步必须同时满足已证实物理地面与步行连通（绝不盲冲入 Unknown 虚空）。
        var requireConfirmedBlinkFloor = opt.KinematicsKind == MobilityEdgeKinematics.Blink
            && opt.TargetMode == MobilityEdgeTargetMode.GroundTarget
            && domain.Arena.IsUnbounded
            && domain.LearnedDeathwall.IsUnbounded
            && domain.FloorGrid is { HasData: true };
        var landingOk = opt.KinematicsKind == MobilityEdgeKinematics.Blink
            ? (requireConfirmedBlinkFloor
                ? domain.ContainsConfirmedLandingFloor(landing, landSec)
                : domain.ContainsLandingFloor(landing, landSec))
            : domain.ContainsConfirmedSlideLanding(landing, landSec);
        if (!landingOk)
            return false;

        // 2. 落点在驻留/威胁视界内必须严格安全（对齐 MobilityFsmSystem）：
        //    非生存必选或 AnchorReturn 使用 L0HorizonSafeSec；仅生存必选非 AnchorReturn 保持约 1.5s 短视界。
        var minSafeHorizon = !isSurvivalMandatory || opt.TargetMode == MobilityEdgeTargetMode.AnchorReturn
            ? MathF.Max(cfg.L0MinDwellSec, cfg.L0HorizonSafeSec)
            : MathF.Max(0.8f, cfg.L0MinDwellSec);
        var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > landSec
            ? MathF.Max(minSafeHorizon, (earliestThreatSec - landSec) + 0.1f)
            : minSafeHorizon;
        var horizonEndOk = opt.KinematicsKind == MobilityEdgeKinematics.Blink
            ? (requireConfirmedBlinkFloor
                ? domain.ContainsConfirmedLandingFloor(landing, landSec + evalHorizon)
                : domain.ContainsLandingFloor(landing, landSec + evalHorizon))
            : domain.ContainsConfirmedSlideLanding(landing, landSec + evalHorizon);
        if (!horizonEndOk)
            return false;
        landingMinSdf = EvaluateHorizonMinSdfLocal(ws, landing, landSec, evalHorizon, in cfg);
        if (float.IsNaN(landingMinSdf) || landingMinSdf < 0f)
            return false;

        // 3. 运动学路径安全区分：
        //    - Blink：允许跨越普通地火与空洞，仅额外检查穿越时生效的屏障；
        //    - SlideDash：必须校验起止整条线段不穿越致命威胁（含 ws.Hazards 与 ws.FutureHazards）、空洞或死亡墙，
        //      并允许途中跨入延迟快照缓冲窗的单调逃生冲刺。
        if (opt.KinematicsKind == MobilityEdgeKinematics.Blink)
            return BlinkBarrier.IsPathClear(ws.ActiveHazards, ws.ActiveFutureHazards, startPos, landing,
                dashStartSec, landSec, cfg.SafetyMarginYalms);

        if (opt.KinematicsKind == MobilityEdgeKinematics.SlideDash)
        {
            if (!AnalyticRefiner.IsSegmentClear(ws, in domain, startPos, landing, dashStartSec, landSec, in cfg,
                    allowDelayedSnapshotEscape: true, slideDurationSec: dashDurationSec))
            {
                return false;
            }
            if (ws.ActiveFutureHazardCount > 0
                && !IsSegmentClearOfFutureHazards(ws, startPos, landing, dashStartSec, landSec, in cfg))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool IsSegmentClearOfFutureHazards(
        SolverWorkspace ws,
        Vector2 a,
        Vector2 b,
        float startTimeSec,
        float endTimeSec,
        in SolverConfig cfg)
    {
        const float ClearThreshold = -0.01f;
        var count = Math.Min(ws.ActiveFutureHazardCount, SolverWorkspace.MaxFutureHazards);
        if (count <= 0)
            return true;

        var dist = Vector2.Distance(a, b);
        if (!float.IsFinite(dist))
            return false;
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);

        var startOccupiedMask = 0U;
        var startRawOutsideMask = 0U;
        Span<float> startOccSdf = stackalloc float[SolverWorkspace.MaxFutureHazards];
        Span<float> prevOccSdf = stackalloc float[SolverWorkspace.MaxFutureHazards];
        var duration = endTimeSec - startTimeSec;
        for (var i = 0; i < count; i++)
        {
            ref readonly var h = ref ws.FutureHazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= startTimeSec || h.StartSec - cfg.SnapshotCushionSec > endTimeSec)
                continue;

            var activeAtStart = h.StartSec - cfg.SnapshotCushionSec <= startTimeSec;
            var rawSdf0 = activeAtStart ? h.SignedDistanceAt(a, startTimeSec) : float.PositiveInfinity;
            var sdf0 = rawSdf0 - cfg.SafetyMarginYalms;
            if (activeAtStart && sdf0 < ClearThreshold)
            {
                var bit = 1U << i;
                startOccupiedMask |= bit;
                if (rawSdf0 >= 0f)
                    startRawOutsideMask |= bit;
                startOccSdf[i] = sdf0;
                prevOccSdf[i] = sdf0;
            }

            if (!h.IsMovingOrRotating)
            {
                var subA = a;
                var subB = b;
                if (duration > 1e-4f)
                {
                    var activeStart = MathF.Max(startTimeSec, h.StartSec - cfg.SnapshotCushionSec);
                    var activeEnd = MathF.Min(endTimeSec, h.EndSec);
                    if (activeEnd < activeStart)
                        continue;
                    subA = Vector2.Lerp(a, b, Math.Clamp((activeStart - startTimeSec) / duration, 0f, 1f));
                    subB = Vector2.Lerp(a, b, Math.Clamp((activeEnd - startTimeSec) / duration, 0f, 1f));
                }

                var bit = 1U << i;
                if ((startOccupiedMask & bit) == 0U)
                {
                    if (HazardSegmentGeometry.ComputeMinSignedDistance(in h, subA, subB) - cfg.SafetyMarginYalms < ClearThreshold)
                        return false;
                }
                else if ((startRawOutsideMask & bit) != 0U)
                {
                    if (HazardSegmentGeometry.ComputeMinSignedDistance(in h, subA, subB) < 0f)
                        return false;
                }
            }
        }

        var activeOccupiedMask = startOccupiedMask;
        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = Vector2.Lerp(a, b, t);
            var evalSec = startTimeSec + ((endTimeSec - startTimeSec) * t);

            for (var i = 0; i < count; i++)
            {
                ref readonly var h = ref ws.FutureHazards[i];
                if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                    continue;
                if (h.EndSec <= evalSec || h.StartSec - cfg.SnapshotCushionSec > evalSec)
                    continue;

                var sdf = h.SignedDistanceAt(p, evalSec) - cfg.SafetyMarginYalms;
                var bit = 1U << i;
                if ((activeOccupiedMask & bit) == 0U)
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

        if (activeOccupiedMask != 0U)
        {
            for (var i = 0; i < count; i++)
            {
                var bit = 1U << i;
                if ((activeOccupiedMask & bit) != 0U && prevOccSdf[i] <= startOccSdf[i] + 0.05f)
                    return false;
            }
        }

        return true;
    }

    private static int EmitEvadeCandidatesForOption(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 startPos,
        in MobilityEdgeOption opt,
        in SolverResult walkResult,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        float nowSec,
        in SolverConfig cfg,
        Span<Vector2> dest)
    {
        var count = 0;
        switch (opt.TargetMode)
        {
            case MobilityEdgeTargetMode.AnchorReturn:
                AddUnique(dest, ref count, opt.FixedTargetPosXZ);
                break;

            case MobilityEdgeTargetMode.TargetAlly:
            case MobilityEdgeTargetMode.TargetEnemy:
                if (opt.TryGetTargetLanding(startPos, out var landing))
                    AddUnique(dest, ref count, landing);
                break;

            case MobilityEdgeTargetMode.SelfForward:
            case MobilityEdgeTargetMode.SelfBackward:
            {
                var fixedDist = opt.FixedDistanceYalms > 0f ? opt.FixedDistanceYalms : opt.MaxRangeYalms;
                if (fixedDist <= 0.25f)
                    break;

                // 优先朝步行目标方向、战斗目标方向、硬约束方向与各威胁逃生方向发射固定距离落点。
                AddPointAtFixedDistance(dest, ref count, startPos, walkResult.TargetPoint - startPos, fixedDist);
                if (combatValue.IsActive && combatValue.HasCombatTarget)
                {
                    AddPointAtFixedDistance(dest, ref count, startPos, combatValue.TargetPositionXZ - startPos, fixedDist);
                    AddPointAtFixedDistance(dest, ref count, startPos, startPos - combatValue.TargetPositionXZ, fixedDist);
                }
                if (useLayeredObjective && !hardConstraints.IsEmpty)
                    AddPointAtFixedDistance(dest, ref count, startPos, hardConstraints.PrimaryGoal.TargetPosition - startPos, fixedDist);

                var escapeMargin = cfg.SafetyMarginYalms + 0.35f;
                Span<Vector2> proj = stackalloc Vector2[8];
                for (var h = 0; h < ws.ActiveHazardCount && count < dest.Length - 12; h++)
                {
                    var hz = ws.Hazards[h].AtTime(nowSec);
                    if (hz.SignedDistance(startPos) < escapeMargin)
                    {
                        var n = hz.EmitEscapeProjections(startPos, escapeMargin, proj);
                        for (var k = 0; k < n && count < dest.Length - 12; k++)
                            AddPointAtFixedDistance(dest, ref count, startPos, proj[k] - startPos, fixedDist);
                    }
                }

                // 12 个均匀方位角兜底采样，确保不错过任意象限安全区。
                for (var k = 0; k < 12 && count < dest.Length; k++)
                {
                    var ang = k * (MechanicsMath.TwoPi / 12f);
                    AddUnique(dest, ref count, startPos + (MechanicsMath.DirectionFromFacing(ang) * fixedDist));
                }
                break;
            }

            case MobilityEdgeTargetMode.GroundTarget:
            {
                var maxR = opt.MaxRangeYalms > 0f ? opt.MaxRangeYalms : 20.0f;
                AddClampedGroundTarget(dest, ref count, startPos, walkResult.TargetPoint, maxR, in domain, nowSec);
                if (useLayeredObjective)
                {
                    Span<Vector2> hcPts = stackalloc Vector2[8];
                    var hcN = hardConstraints.EmitIntersectionCandidates(startPos, false, nowSec, hcPts);
                    for (var k = 0; k < hcN && count < dest.Length; k++)
                        AddClampedGroundTarget(dest, ref count, startPos, hcPts[k], maxR, in domain, nowSec);
                }
                if (combatValue.IsActive)
                {
                    Span<Vector2> cvPts = stackalloc Vector2[12];
                    var cvN = combatValue.EmitValueCandidates(startPos, cvPts);
                    for (var k = 0; k < cvN && count < dest.Length; k++)
                        AddClampedGroundTarget(dest, ref count, startPos, cvPts[k], maxR, in domain, nowSec);
                }

                var escapeMargin = cfg.SafetyMarginYalms + 0.35f;
                Span<Vector2> proj = stackalloc Vector2[8];
                for (var h = 0; h < ws.ActiveHazardCount && count < dest.Length; h++)
                {
                    var hz = ws.Hazards[h].AtTime(nowSec);
                    var n = hz.EmitEscapeProjections(startPos, escapeMargin, proj);
                    for (var k = 0; k < n && count < dest.Length; k++)
                        AddClampedGroundTarget(dest, ref count, startPos, proj[k], maxR, in domain, nowSec);
                }
                break;
            }
        }
        return count;
    }

    private static int EmitReEngageCandidatesForOption(
        Vector2 launchPos,
        in MobilityEdgeOption opt,
        in CombatValueField combatValue,
        Span<Vector2> dest)
    {
        var count = 0;
        var bossPos = combatValue.TargetPositionXZ;
        var meleeR = MathF.Max(0.5f, combatValue.EffectiveMaxAttackRangeYalms - 0.15f);

        switch (opt.TargetMode)
        {
            case MobilityEdgeTargetMode.TargetEnemy:
                if (opt.TryGetTargetLanding(launchPos, out var landing))
                    AddUnique(dest, ref count, landing);
                break;

            case MobilityEdgeTargetMode.AnchorReturn:
                AddUnique(dest, ref count, opt.FixedTargetPosXZ);
                break;

            case MobilityEdgeTargetMode.SelfForward:
            {
                var fixedDist = opt.FixedDistanceYalms > 0f ? opt.FixedDistanceYalms : opt.MaxRangeYalms;
                if (fixedDist <= 0.25f)
                    break;
                var toBoss = bossPos - launchPos;
                var baseAng = MechanicsMath.FacingFromDirection(toBoss);
                // 沿直指 Boss 及左右微偏角（±15°, ±30°, ±45°）采样固定距离落点，规避 Boss 身前小毒池。
                Span<float> offsets = [0f, 0.26f, -0.26f, 0.52f, -0.52f, 0.78f, -0.78f];
                for (var i = 0; i < offsets.Length && count < dest.Length; i++)
                    AddUnique(dest, ref count, launchPos + (MechanicsMath.DirectionFromFacing(baseAng + offsets[i]) * fixedDist));
                break;
            }

            case MobilityEdgeTargetMode.GroundTarget:
            {
                var maxR = opt.MaxRangeYalms > 0f ? opt.MaxRangeYalms : 20.0f;
                var toSelf = launchPos - bossPos;
                var len = toSelf.Length();
                var unitToSelf = len > 1e-5f ? toSelf / len : new Vector2(0f, 1f);
                var nearestMeleePt = bossPos + (unitToSelf * meleeR);
                if (Vector2.Distance(launchPos, nearestMeleePt) <= maxR)
                    AddUnique(dest, ref count, nearestMeleePt);
                else
                    AddUnique(dest, ref count, launchPos + (Vector2.Normalize(nearestMeleePt - launchPos) * (maxR - 0.1f)));

                Span<Vector2> cvPts = stackalloc Vector2[12];
                var cvN = combatValue.EmitValueCandidates(launchPos, cvPts);
                for (var k = 0; k < cvN && count < dest.Length; k++)
                {
                    if (Vector2.Distance(launchPos, cvPts[k]) <= maxR + 0.05f)
                        AddUnique(dest, ref count, cvPts[k]);
                }
                break;
            }
        }
        return count;
    }

    private static void ComputePreFacing(
        in MobilityEdgeOption opt,
        Vector2 startPos,
        Vector2 landingPos,
        out bool requiresPreFacing,
        out float requiredPreFacingRad)
    {
        if (opt.TargetMode == MobilityEdgeTargetMode.SelfForward)
        {
            requiresPreFacing = true;
            requiredPreFacingRad = MechanicsMath.NormalizeSignedAngle(MechanicsMath.FacingFromDirection(landingPos - startPos));
            return;
        }

        if (opt.TargetMode == MobilityEdgeTargetMode.SelfBackward)
        {
            requiresPreFacing = true;
            requiredPreFacingRad = MechanicsMath.NormalizeSignedAngle(MechanicsMath.FacingFromDirection(landingPos - startPos) + MathF.PI);
            return;
        }

        requiresPreFacing = false;
        requiredPreFacingRad = 0f;
    }

    private static float EvaluateMobilityEndpointCost(
        Vector2 landing,
        Vector2 startPos,
        float moveLenOverride,
        float minHazardSdf,
        float stage1CostToGo,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in SolverPlayerState player,
        float nowSec,
        float extraPenalty,
        out float combatValueCostOut)
    {
        if (!useLayeredObjective && !combatValue.IsActive)
        {
            var ctgCost = stage1CostToGo > 0f ? MultiWaveLookahead.DefaultStage1CostToGoWeight * stage1CostToGo : 0f;
            var goalCost = legacyGoal.EvaluateCost(landing, landing, minHazardSdf, moveLenOverride + ctgCost + extraPenalty);
            combatValueCostOut = goalCost;
            return goalCost;
        }

        var hardPenalty = hardConstraints.EvaluatePenalty(landing, player.HasActiveStationAnchor, nowSec);
        float cvCost;
        if (combatValue.IsActive)
        {
            cvCost = combatValue.EvaluateCost(landing, startPos, minHazardSdf, stage1CostToGo, extraPenalty, moveLenOverride);
        }
        else
        {
            var ctgCost = stage1CostToGo > 0f ? MultiWaveLookahead.DefaultStage1CostToGoWeight * stage1CostToGo : 0f;
            cvCost = moveLenOverride + ctgCost + extraPenalty;
        }

        combatValueCostOut = cvCost;
        return hardPenalty + cvCost;
    }

    private static float EstimateMeleeDowntimeSaved(in CombatValueField combat, Vector2 start, Vector2 walkEnd,
        float walkDistance, float speed, float dashLockSec, float gcdSec)
    {
        // Only count travel that must be outside melee reach, even on a detour.
        var farthest = MathF.Max(Vector2.Distance(start, combat.TargetPositionXZ), Vector2.Distance(walkEnd, combat.TargetPositionXZ));
        var outOfReach = MathF.Min(walkDistance, farthest - combat.EffectiveMaxAttackRangeYalms);
        return MathF.Max(0f, outOfReach / speed - dashLockSec) / gcdSec;
    }

    private static float EstimateEvadeSavedGcds(
        in SolverResult walkResult,
        in CombatValueField combatValue,
        Vector2 mobilityLanding,
        float savedWalkYalms,
        float dashDurationSec,
        float speed,
        float effectiveGcdSec,
        bool isSurvivalMandatory)
    {
        var saved = 0f;
        if (walkResult.MustInterruptCast)
            saved += 0.75f;

        if (combatValue.IsActive && combatValue.HasCombatTarget)
        {
            var walkOut = !combatValue.IsWithinAttackRange(walkResult.TargetPoint);
            var mobIn = combatValue.IsWithinAttackRange(mobilityLanding);
            if (walkOut && mobIn)
                saved += MathF.Max(0.5f, (savedWalkYalms / speed) / effectiveGcdSec);
            else if (savedWalkYalms > 0.5f)
                saved += MathF.Max(0f, ((savedWalkYalms / speed) - dashDurationSec) / effectiveGcdSec);
        }
        else if (isSurvivalMandatory || savedWalkYalms > 0.5f)
        {
            saved += MathF.Max(0f, ((savedWalkYalms / speed) - dashDurationSec) / effectiveGcdSec);
        }

        return saved;
    }

    private static float EvaluateHorizonMinSdfLocal(
        SolverWorkspace ws,
        Vector2 p,
        float fromSec,
        float horizonSec,
        in SolverConfig cfg)
    {
        var minSdf = float.PositiveInfinity;
        var toSec = fromSec + MathF.Max(0.1f, horizonSec);

        // 1. 校验活跃危险原语 ws.Hazards
        minSdf = MathF.Min(minSdf, EvaluateHazardSpanMinSdf(ws, ws.Hazards.AsSpan(0, ws.ActiveHazardCount), p, fromSec, toSec, in cfg));

        // 2. 同步校验与 [fromSec, toSec] 时间窗重叠的未来前瞻危险 ws.FutureHazards（防止延迟返场或瞬移落入紧随的 Stage +1 威胁）
        if (ws.ActiveFutureHazardCount > 0)
            minSdf = MathF.Min(minSdf, EvaluateHazardSpanMinSdf(ws, ws.FutureHazards.AsSpan(0, ws.ActiveFutureHazardCount), p, fromSec, toSec, in cfg));

        return minSdf;
    }

    private static float EvaluateHazardSpanMinSdf(
        SolverWorkspace ws,
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 p,
        float fromSec,
        float toSec,
        in SolverConfig cfg)
    {
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.DangerWeight <= 0f || h.EndSec <= fromSec || h.StartSec - cfg.SnapshotCushionSec > toSec)
                continue;

            var winStart = MathF.Max(fromSec, h.StartSec);
            var winEnd = MathF.Min(toSec, h.EndSec);
            if (h.IsMovingOrRotating && winEnd > winStart + 1e-4f)
            {
                var sdf = HazardSweep.EvaluateMinSdf(in h, p, winStart, winEnd, cfg.SafetyMarginYalms) - cfg.SafetyMarginYalms;
                minSdf = float.IsNaN(sdf) ? float.NegativeInfinity : MathF.Min(minSdf, sdf);
            }
            else
            {
                var evalSec = MathF.Max(fromSec, MathF.Min(h.StartSec, toSec));
                var sdf = h.SignedDistanceAt(p, evalSec) - cfg.SafetyMarginYalms;
                minSdf = float.IsNaN(sdf) ? float.NegativeInfinity : MathF.Min(minSdf, sdf);

                if (h.Kind == HazardKind.KnockbackPreImage && h.StartSec >= fromSec - 0.1f && h.StartSec - cfg.SnapshotCushionSec <= toSec)
                {
                    var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in h, p);
                    minSdf = MathF.Min(minSdf, CoarseSippPlanner.EvaluateLandingHazardsMinSdf(ws, p, landing, h.StartSec, cfg));
                }
            }
        }
        return minSdf;
    }

    private static void AddPointAtFixedDistance(Span<Vector2> dest, ref int count, Vector2 origin, Vector2 dir, float fixedDist)
    {
        var lenSq = dir.LengthSquared();
        if (lenSq <= 1e-6f)
            return;
        var unit = dir / MathF.Sqrt(lenSq);
        AddUnique(dest, ref count, origin + (unit * fixedDist));
    }

    private static void AddClampedGroundTarget(
        Span<Vector2> dest,
        ref int count,
        Vector2 startPos,
        Vector2 candidate,
        float maxRange,
        in WalkableDomain domain,
        float nowSec)
    {
        if (!float.IsFinite(candidate.X) || !float.IsFinite(candidate.Y))
            return;
        var delta = candidate - startPos;
        var len = delta.Length();
        if (len <= 0.25f)
            return;
        var pt = len <= maxRange ? candidate : startPos + ((delta / len) * MathF.Max(0.25f, maxRange - 0.1f));
        AddUnique(dest, ref count, domain.ClampWalkable(pt, nowSec));
    }

    private static void AddUnique(Span<Vector2> dest, ref int count, Vector2 pt)
    {
        if (count >= dest.Length || !float.IsFinite(pt.X) || !float.IsFinite(pt.Y))
            return;
        for (var i = 0; i < count; i++)
        {
            if (Vector2.DistanceSquared(dest[i], pt) <= 0.04f)
                return;
        }
        dest[count++] = pt;
    }

    private static float ComputeHardConstraintViolationPenalty(
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        bool useLayeredObjective,
        Vector2 pos,
        float evalSec)
    {
        if (useLayeredObjective)
            return hardConstraints.EvaluatePenalty(pos, inActiveStationAnchor: false, evalSec);
        if (legacyGoal.Kind == GoalKind.None || legacyGoal.IsSatisfiedAt(pos, inActiveStationAnchor: false))
            return 0f;
        return legacyGoal.ComputeRangePenalty(pos) + legacyGoal.ComputePositionalPenalty(pos);
    }
}
