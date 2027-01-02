using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>混合避险求解器的单轮有效配置核心求解流程（L0/Aftermath/L1-L2/Wave0 降级）。</summary>
public sealed partial class HybridAvoidanceSolver
{
    private SolverResult SolveWithEffectiveConfig(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig config,
        IComputeClock? computeClock,
        long startUs,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        bool hasResolvedBranch,
        float goalDeadlineSec,
        in LatencyBudgetModel latencyBudget,
        bool allowWave0Relaxation = true)
    {
        workspace.BeginFrame();
        var traversalState = player.TraversalState;
        var activeCount = LoadActiveHazards(workspace, hazards, nowSec, in traversalState);
        var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : config.DefaultPlayerSpeedYalmsPerSec;
        var effectiveGcdSec = player.EffectiveGcdSec > 0.1f ? player.EffectiveGcdSec : 2.5f;
        var hyst = config.EffectiveTuning.Hysteresis;
        var l0 = config.EffectiveTuning.L0;
        var useSafeHysteresis = _hasLastSafeTarget
            && nowSec >= _lastSafeTargetSec - 0.1f
            && (nowSec - _lastSafeTargetSec) <= hyst.SafeTargetHysteresisWindowSec
            && Vector2.Distance(player.Position, _lastSafeTarget) <= 30f;

        var evaluated = 0;
        var goalSatisfiedAtSelf = useLayeredObjective
            ? hardConstraints.IsAllSatisfiedAt(player.Position, player.HasActiveStationAnchor, nowSec)
            : goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor);
        // 活跃威胁存在时软漂移区与身位偏差仅作寻路平局偏置，绝不破坏已安全站位的 L0Stay 判定。
        var combatValueSatisfiedAtSelf = IsCombatValueSatisfiedAtSelf(
            in combatValue,
            player.Position,
            includeSoftDrift: activeCount == 0,
            allowPositionalBreak: activeCount == 0);

        // L0 Stay：原地通过 Horizon-Safe 闸门且同时满足所有硬约束与输出价值要求。
        // 走廊（无界场地）下不以 1.5y 粗格中心的 CorridorPatch 探针否定玩家当前物理站位，避免贴墙/拐角时误触发避险抢占。
        var effectiveStayHorizonSec = ComputeEffectiveHorizonSec(workspace, player.Position, nowSec, in config, allowLongCastExpansion: allowWave0Relaxation);
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, effectiveStayHorizonSec, config, out var earliestThreatSec);
        var stage0RefEndSec = float.IsFinite(earliestThreatSec)
            ? earliestThreatSec + 0.15f
            : nowSec + MathF.Min(config.L0MinDwellSec, 2.0f);
        MultiWaveLookahead.LoadFutureHazards(workspace, futureHazards, nowSec, stage0RefEndSec + 0.25f, in traversalState, in config);
        var stayWithinArena = IsWithinStayBounds(in domain, player.Position);
        var continuingSoakPullIn = stayMinSdf >= 0f
            && stayWithinArena
            && goalSatisfiedAtSelf
            && useSafeHysteresis
            && (!player.IsCasting || player.SlidecastWindowActive)
            && IsContinuingSoakPullIn(
                in goal, in hardConstraints, useLayeredObjective,
                player.Position, _lastSafeTarget, player.HasActiveStationAnchor, nowSec, config.ArrivalDeadbandYalms);

        if (stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf && combatValueSatisfiedAtSelf && !continuingSoakPullIn)
        {
            evaluated++;
            // Tier D 极小极大预站位：当 >=2 个未排除随机分支且无即时致死危险时，优化最差/CVaR 加权滑步超额损失。
            if (BitOperations.PopCount((uint)activeBranchMask) >= 2 && !branchRegions.IsEmpty)
            {
                if (TrySelectMinimaxPrePosition(
                    workspace, in domain, in player, in goal, nowSec, in config,
                    branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                    out var prePos, out var preSdf, out var branchDeadlineSec, out var branchEvals))
                {
                    evaluated += branchEvals;
                    var preDist = Vector2.Distance(player.Position, prePos);
                    var preStoch = ComputeStochasticSummary(prePos, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                    if (preDist > config.ArrivalDeadbandYalms)
                    {
                        var preArrRel = preDist / speed;
                        workspace.SetSingleWaypoint(prePos, preArrRel, preArrRel, TrajectoryMoveMode.Run);
                        var effDeadline = float.IsFinite(earliestThreatSec)
                            ? earliestThreatSec
                            : (float.IsFinite(branchDeadlineSec) ? branchDeadlineSec : float.PositiveInfinity);
                        return BuildResult(
                            workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                            planNeedsMove: true, target: prePos, nextWp: prePos, wpCount: 1,
                            hasWait: false, waitPt: prePos, waitDur: 0f,
                            deadlineSec: effDeadline, goalDeadlineSec: float.PositiveInfinity,
                            goalSatisfiedAtSelf: true, tier: SolveTier.L0Analytic, minSdf: preSdf, evaluated: evaluated,
                            expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in preStoch,
                            in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
                    }

                    return BuildResult(
                        workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                        planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                        hasWait: false, waitPt: player.Position, waitDur: 0f,
                        deadlineSec: earliestThreatSec, goalDeadlineSec: float.PositiveInfinity,
                        goalSatisfiedAtSelf: true, tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                        expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in preStoch,
                        in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
                }
            }

            var stayCtg = workspace.ActiveFutureHazardCount > 0
                ? MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, player.Position, nowSec, stage0RefEndSec, in combatValue, in config)
                : 0f;
            var stayCvCost = combatValue.IsActive
                ? combatValue.EvaluateCost(player.Position, player.Position, stayMinSdf, stayCtg)
                : 0f;
            var stayStoch = ComputeStochasticSummary(player.Position, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
            return BuildResult(
                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                hasWait: false, waitPt: player.Position, waitDur: 0f,
                deadlineSec: earliestThreatSec, goalDeadlineSec: float.PositiveInfinity,
                goalSatisfiedAtSelf: true, tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in stayStoch,
                in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: stayCtg, combatValueCost: stayCvCost);
        }

        // L0 Analytic：收集硬约束交集点、战斗价值环交点、魔纹边界交点、Stage 0 ∩ Stage +1 联合交集与解析逃生投影点。
        // 仅当原地已满足全部硬约束且仅因软输出价值（如近战身位/真北权衡）进入 L0 时才注入原地驻留候选，
        // 防止硬目标被毒池隔开时 L0 误把未满足目标的原地当成“可行直解”截断 L1 SIPP 绕障！
        var maxL0Cands = Math.Clamp(l0.MaxL0Candidates, 1, MaxL0CandidatesCapacity);
        Span<Vector2> candidates = stackalloc Vector2[MaxL0CandidatesCapacity];
        candidates = candidates[..maxL0Cands];
        var candCount = CollectL0Candidates(
            workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
            nowSec, config, candidates,
            includeSelfStayCandidate: stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf && (combatValue.IsActive || continuingSoakPullIn),
            useSafeHysteresis, _lastSafeTarget);
        Span<Vector2> feasiblePts = stackalloc Vector2[MaxL0CandidatesCapacity];
        Span<float> feasibleSdfs = stackalloc float[MaxL0CandidatesCapacity];
        Span<float> feasibleDists = stackalloc float[MaxL0CandidatesCapacity];
        Span<float> feasibleBaseCosts = stackalloc float[MaxL0CandidatesCapacity];
        feasiblePts = feasiblePts[..maxL0Cands];
        feasibleSdfs = feasibleSdfs[..maxL0Cands];
        feasibleDists = feasibleDists[..maxL0Cands];
        feasibleBaseCosts = feasibleBaseCosts[..maxL0Cands];
        var feasibleCount = 0;
        var hasPrimaryAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var primaryAnchor);
        var anyInStationAnchor = false;
        var anyWithinSlidecast = false;
        var slideWin = ResolveSlideWindow(in config);
        ComputeRatchetStepCaps(in player, in config, speed, slideWin, effectiveGcdSec, out var singleStepCap, out var subsequentStepCap);
        var maxRatchetSteps = Math.Max(1, (int)config.MaxRatchetSteps);
        var maxRatchetCap = singleStepCap + ((maxRatchetSteps - 1) * subsequentStepCap);

        var hasUrgentUnsatisfiedHardGoal = !goalSatisfiedAtSelf
            && (useLayeredObjective
                ? float.IsFinite(hardConstraints.EarliestDeadlineSec) && hardConstraints.EarliestDeadlineSec < nowSec + config.L0HorizonSafeSec
                : goal.Kind is GoalKind.SoakDisk or GoalKind.SoakCorridor or GoalKind.StayOutside && float.IsFinite(goalDeadlineSec) && goalDeadlineSec < nowSec + config.L0HorizonSafeSec);
        // 首轮（allowWave0Relaxation=true）在无紧迫未满足硬目标时始终强制联合视界（nowSec + L0HorizonSafeSec），
        // 防止身处短读条 Wave 0 时遮蔽重叠的长读条 Wave 1 致死 AoE（如 15814+15822、15819+15815）；
        // 若确实无联合安全区，则自然跌落 TryBuildWave0RelaxedPass（allowWave0Relaxation=false）并借 FutureHazards Cost-to-Go 脱困。
        var enforceJointHorizon = (stayMinSdf >= 0f || allowWave0Relaxation) && !hasUrgentUnsatisfiedHardGoal;
        // 到达时的安全检查会跳过已结束的危险。记住本帧已经踩中的静态几何危险（Circle/Rect/Cone/Donut/Cross/Polygon 等），
        // 避免把尚未脱离的内部点因 arriveSec >= h.EndSec 误判为安全撤离终点而往危险深处走。
        // 有限时硬目标尚未满足时，保留原来的时序判定，避免错过结算后能赶到的分摊点。
        var occupiedCircles = 0UL;
        var occupiedStaticHazards = stayMinSdf < 0f && !hasUrgentUnsatisfiedHardGoal
            ? FindOccupiedSnapshotStaticHazards(workspace, player.Position, nowSec, in config, out occupiedCircles)
            : 0UL;

        for (var i = 0; i < candCount; i++)
        {
            evaluated++;
            var c = domain.ClampWalkable(candidates[i], nowSec);
            var dist = Vector2.Distance(player.Position, c);
            var arriveSec = nowSec + (dist / speed);
            if (IsInsideExpiredSnapshotHazard(workspace, occupiedStaticHazards, c, arriveSec))
                continue;

            // L0 候选至少须跨过迫使离场的 earliestThreatSec，且首轮/原地已安全时不得迁入 L0HorizonSafeSec 内会变危险的位置。
            var staySafetyFloorSec = enforceJointHorizon
                ? MathF.Max(config.L0MinDwellSec, (nowSec + config.L0HorizonSafeSec) - arriveSec)
                : config.L0MinDwellSec;
            var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arriveSec
                ? MathF.Max(staySafetyFloorSec, (earliestThreatSec - arriveSec) + 0.1f)
                : staySafetyFloorSec;
            var minSdf = EvaluateHorizonMinSdf(workspace, c, arriveSec, evalHorizon, config, out _);
            if (float.IsNaN(minSdf) || minSdf < 0f) continue;

            // 无论是否存在动态旋转/移动危险，始终执行线段清障校验，防止 L0 直线穿过毒池或场地空洞。
            var l0Policy = SegmentTraversalPolicy.DelayedEscape(allowPreActiveCrossing: hasUrgentUnsatisfiedHardGoal);
            if (!AnalyticRefiner.IsSegmentClear(workspace, in domain, player.Position, c, nowSec, arriveSec, in config, in l0Policy))
                continue;

            feasiblePts[feasibleCount] = c;
            feasibleSdfs[feasibleCount] = minSdf;
            feasibleDists[feasibleCount] = dist;
            feasibleCount++;

            if (hasPrimaryAnchor && primaryAnchor.Contains(c, l0.DefaultStationStayToleranceYalms))
                anyInStationAnchor = true;
            if (dist <= singleStepCap
                && !(continuingSoakPullIn && HasActiveInnerPullPenalty(in goal, in hardConstraints, useLayeredObjective, c)))
                anyWithinSlidecast = true;
        }

        // 第一轮：计算所有 L0 可行点的 Stage 0 基础代价。
        for (var i = 0; i < feasibleCount; i++)
        {
            var hystBonus = ComputeSafeTargetHysteresisBonus(feasiblePts[i], player.Position, _lastSafeTarget, useSafeHysteresis, in hyst);
            feasibleBaseCosts[i] = MultiWaveLookahead.EvaluateUnifiedCost(
                feasiblePts[i], player.Position, feasibleDists[i], waitDurationSec: 0f,
                feasibleSdfs[i], stage1CostToGo: 0f, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                hysteresisBonus: hystBonus, out _);
        }

        var bestValid = false;
        var bestPt = player.Position;
        var bestCost = float.PositiveInfinity;
        var bestSdf = float.NegativeInfinity;
        var bestPathLen = 0f;
        var bestCtg = 0f;
        var bestCombatCost = 0f;
        var bestFromAftermath = false;
        var bestWaitPt = player.Position;
        var bestWaitDur = 0f;

        if (workspace.ActiveFutureHazardCount > 0 && feasibleCount > 0)
        {
            // 对 Stage 0 Top-K 安全候选点做 2-step Cost-to-Go 前瞻评分（同时保留直接落入下一波安全区的候选以防被裁剪）。
            var topKBudget = Math.Clamp(l0.TopKLookaheadBudget, 1, TopKLookaheadBudgetCapacity);
            Span<int> topIndices = stackalloc int[TopKLookaheadBudgetCapacity];
            topIndices = topIndices[..topKBudget];
            var topCount = SelectTopKForLookahead(workspace, feasiblePts, feasibleBaseCosts, feasibleCount, stage0RefEndSec, in config, topIndices);
            for (var ti = 0; ti < topCount; ti++)
            {
                var idx = topIndices[ti];
                var c = feasiblePts[idx];
                var minSdf = feasibleSdfs[idx];
                var dist = feasibleDists[idx];
                var arriveSec = nowSec + (dist / speed);
                var ctg = MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, c, arriveSec, stage0RefEndSec, in combatValue, in config);
                var hystBonus = ComputeSafeTargetHysteresisBonus(c, player.Position, _lastSafeTarget, useSafeHysteresis, in hyst);
                var cost = MultiWaveLookahead.EvaluateUnifiedCost(
                    c, player.Position, dist, waitDurationSec: 0f, minSdf, ctg,
                    in goal, in hardConstraints, in combatValue, useLayeredObjective,
                    in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                    hysteresisBonus: hystBonus, out var cvCost);
                if (cost < bestCost)
                {
                    bestValid = true;
                    bestCost = cost;
                    bestPt = c;
                    bestSdf = minSdf;
                    bestPathLen = dist;
                    bestCtg = ctg;
                    bestCombatCost = cvCost;
                }
            }
        }
        else
        {
            for (var i = 0; i < feasibleCount; i++)
            {
                var hystBonus = ComputeSafeTargetHysteresisBonus(feasiblePts[i], player.Position, _lastSafeTarget, useSafeHysteresis, in hyst);
                var cost = MultiWaveLookahead.EvaluateUnifiedCost(
                    feasiblePts[i], player.Position, feasibleDists[i], waitDurationSec: 0f, feasibleSdfs[i], stage1CostToGo: 0f,
                    in goal, in hardConstraints, in combatValue, useLayeredObjective,
                    in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                    hysteresisBonus: hystBonus, out var cvCost);
                if (cost < bestCost)
                {
                    bestValid = true;
                    bestCost = cost;
                    bestPt = feasiblePts[i];
                    bestSdf = feasibleSdfs[i];
                    bestPathLen = feasibleDists[i];
                    bestCtg = 0f;
                    bestCombatCost = cvCost;
                }
            }
        }

        // 火中取栗（Aftermath）时空候选：对短时间内结算（<= 2.2s）且腾出高价值近战/极短移动区域的威胁，生成“等待至结算后立刻跨入”候选同口径竞价。
        var isStaggeredOrMultiWave = MultiWaveLookahead.AnalyzeStaggeredWaves(workspace, nowSec, out var hasExpiringAftermath, in config);
        if (hasExpiringAftermath && stayWithinArena)
        {
            EvaluateAftermathCandidates(
                workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                nowSec, speed, earliestThreatSec, stage0RefEndSec, in config,
                anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap, useSafeHysteresis, _lastSafeTarget,
                _lastSafeHadWait, enforceJointHorizon,
                ref evaluated, ref bestValid, ref bestCost, ref bestPt, ref bestSdf, ref bestPathLen,
                ref bestCtg, ref bestCombatCost, ref bestFromAftermath, ref bestWaitPt, ref bestWaitDur);
        }

        // 取消 L0 找到任意解即盲目短路：存在多波/错峰威胁、硬约束未满或核心输出价值受损时放行 L1 SIPP；
        // 活跃危险期绝不因近战身位偏置强制触发 SIPP，防止 L0 与 L2 在左右侧翼间高频乒乓。
        var bestViolatesHard = bestValid
            && (useLayeredObjective
                ? !hardConstraints.IsAllSatisfiedAt(bestPt, player.HasActiveStationAnchor, nowSec)
                : (goal.Kind != GoalKind.None && !goal.IsSatisfiedAt(bestPt, player.HasActiveStationAnchor)));
        var bestDamagesCombatValue = bestValid && combatValue.IsActive
            && (!combatValue.IsWithinAttackRange(bestPt)
                || combatValue.IsInsideDirectionalParry(bestPt)
                || combatValue.DidLeavePrimarySelfAnchor(player.Position, bestPt, nowSec)
                || (combatValue.IsCasting && combatValue.SlidecastReachYalms > 0.05f && bestPathLen > combatValue.SlidecastReachYalms + 0.05f)
                || (activeCount == 0
                    && combatValue.ComputeEffectivePositionalWeight() > 0.5f
                    && !combatValue.IsWithinSatisfiedPositionalSector(bestPt))
                || bestPathLen > 4.5f);
        var bestHasHighFutureCost = bestValid && workspace.ActiveFutureHazardCount > 0 && bestCtg > 1.5f;
        var shouldRunSipp = !bestValid
            || bestViolatesHard
            || bestDamagesCombatValue
            || bestHasHighFutureCost
            || (isStaggeredOrMultiWave && !bestFromAftermath && bestPathLen > 2.5f);

        var retries = 0;
        var expandedTotal = 0;

        if (shouldRunSipp)
        {
            // L1 Coarse SIPP + L2 Analytic Refine（最多 MaxNarrowGapRetries 次窄缝封边重搜），以同口径统一代价与 L0/Aftermath 竞价。
            CoarseSippPlanner.BuildGrid(workspace, in domain, player.Position, nowSec, config);
            var maxRetries = Math.Clamp(config.MaxNarrowGapRetries, 0, 4);

            for (var attempt = 0; attempt <= maxRetries; attempt++)
            {
                if (!CoarseSippPlanner.Search(
                    workspace, in domain, player.Position, in goal, in hardConstraints, in combatValue,
                    useLayeredObjective, player.HasActiveStationAnchor, speed, nowSec, config,
                    out var goalNode, out var expanded, earliestThreatSec,
                    hasPrevTarget: useSafeHysteresis, prevTarget: _lastSafeTarget,
                    enforceJointHorizon: enforceJointHorizon))
                {
                    expandedTotal += expanded;
                    break;
                }
                expandedTotal += expanded;
                CoarseSippPlanner.ExtractCorridor(workspace, goalNode);

                var wpCount = AnalyticRefiner.RefineCorridor(
                    workspace, in domain, player.Position, in goal, in hardConstraints, in combatValue,
                    useLayeredObjective, player.HasActiveStationAnchor, speed, nowSec, config,
                    out var failedNarrow, out var failFrom, out var failTo, earliestThreatSec,
                    minHorizonEndSec: enforceJointHorizon ? nowSec + config.L0HorizonSafeSec : float.NegativeInfinity,
                    allowPreActiveCrossing: hasUrgentUnsatisfiedHardGoal);

                if (!failedNarrow && wpCount > 0)
                {
                    var nextWp = workspace.Waypoints[0];
                    var finalPt = workspace.Waypoints[wpCount - 1];
                    var pathLen = 0f;
                    var totalWaitRel = 0f;
                    var prevWp = player.Position;
                    for (var wi = 0; wi < wpCount; wi++)
                    {
                        pathLen += Vector2.Distance(prevWp, workspace.Waypoints[wi]);
                        totalWaitRel += MathF.Max(0f, workspace.WaypointDepartTimes[wi] - workspace.WaypointArriveTimes[wi]);
                        prevWp = workspace.Waypoints[wi];
                    }
                    var lastWpArriveRel = workspace.WaypointArriveTimes[wpCount - 1];
                    var hasObstacleDomain = domain.HasObstacleDomain;
                    var arriveSec = nowSec + (hasObstacleDomain && totalWaitRel <= 1e-4f
                        ? (pathLen / speed)
                        : MathF.Max(
                            MathF.Max(workspace.CorridorArrivalTimes[workspace.CorridorLength - 1], lastWpArriveRel),
                            totalWaitRel + (pathLen / speed)));
                    var l2FloorSec = enforceJointHorizon
                        ? MathF.Max(MathF.Max(0.1f, config.TerminalDwellSec), (nowSec + config.L0HorizonSafeSec) - arriveSec)
                        : MathF.Max(0.1f, config.TerminalDwellSec);
                    var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arriveSec
                        ? MathF.Max(l2FloorSec, (earliestThreatSec - arriveSec) + 0.1f)
                        : l2FloorSec;
                    var finalSdf = EvaluateHorizonMinSdf(workspace, finalPt, arriveSec, evalHorizon, config, out _);
                    var l2ArrivedAfterEarliestThreat = float.IsFinite(earliestThreatSec)
                        && earliestThreatSec > nowSec + 0.05f
                        && arriveSec > earliestThreatSec + 0.05f;
                    if (finalSdf >= 0f && !l2ArrivedAfterEarliestThreat
                        && !IsInsideExpiredSnapshotHazard(workspace, occupiedStaticHazards, finalPt, arriveSec))
                    {
                        var hasWait = false;
                        var waitDur = 0f;
                        var waitPt = player.Position;
                        for (var wi = 0; wi < wpCount; wi++)
                        {
                            var wd = workspace.WaypointDepartTimes[wi] - workspace.WaypointArriveTimes[wi];
                            if (wd > 0.05f || workspace.WaypointModes[wi] == TrajectoryMoveMode.Wait)
                            {
                                hasWait = true;
                                waitDur = MathF.Max(0f, wd);
                                waitPt = workspace.Waypoints[wi];
                                break;
                            }
                        }

                        var alreadyMissedSnapshot = stayMinSdf < 0f
                            && float.IsFinite(earliestThreatSec)
                            && earliestThreatSec <= nowSec + config.SnapshotCushionSec + 1e-4f;
                        // 已错失快照窗口且计划要求原地等待时，拒绝该原地罚站计划，交由 ComputeEmergencyEscapePoint 立即向外逃生。
                        if (alreadyMissedSnapshot && hasWait && Vector2.Distance(player.Position, waitPt) <= l0.UnsafeMoveThresholdYalms)
                            break;

                        var l2Ctg = workspace.ActiveFutureHazardCount > 0
                            ? MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, finalPt, arriveSec, stage0RefEndSec, in combatValue, in config)
                            : 0f;
                        var l2HystBonus = ComputeSafeTargetHysteresisBonus(finalPt, player.Position, _lastSafeTarget, useSafeHysteresis, in hyst);
                        var l2Cost = MultiWaveLookahead.EvaluateUnifiedCost(
                            finalPt, player.Position, pathLen, waitDur, finalSdf, l2Ctg,
                            in goal, in hardConstraints, in combatValue, useLayeredObjective,
                            in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                            hysteresisBonus: l2HystBonus, out var l2CombatCost);

                        // 跨层迟滞防抖：抑制 L0Analytic 与 L2AnalyticRefined 在代价与前瞻风险接近的边界帧间高频来回切换；
                        // 若胜出方向能显著降低 Stage +1 未来波次逃生代价，则不叠加跨层大阈值。
                        var l2SwitchMargin = 0.05f;
                        if (bestValid && useSafeHysteresis)
                        {
                            var hasFutureWaves = workspace.ActiveFutureHazardCount > 0;
                            if (_lastSafeTier == SolveTier.L0Analytic)
                            {
                                var l2ImprovesFuture = hasFutureWaves
                                    && bestCtg > 0f
                                    && l2Ctg + hyst.SafeTargetFutureCostImproveYalms < bestCtg;
                                if (!l2ImprovesFuture)
                                {
                                    var jumpDist = Vector2.Distance(finalPt, bestPt);
                                    l2SwitchMargin = jumpDist > hyst.SafeTargetLargeJumpDistanceYalms
                                        ? hyst.SafeTargetLargeJumpMarginYalms
                                        : (jumpDist > 0.50f ? hyst.SafeTargetCrossTierMarginYalms : 0.25f);
                                }
                            }
                            else if (_lastSafeTier == SolveTier.L2AnalyticRefined
                                && Vector2.Distance(finalPt, _lastSafeTarget) <= hyst.SafeTargetSwitchResetRadiusYalms
                                && Vector2.Distance(bestPt, _lastSafeTarget) > hyst.SafeTargetSwitchResetRadiusYalms)
                            {
                                var l0ImprovesFuture = hasFutureWaves
                                    && l2Ctg > 0f
                                    && bestCtg + hyst.SafeTargetFutureCostImproveYalms < l2Ctg;
                                if (!l0ImprovesFuture)
                                    l2SwitchMargin = -hyst.SafeTargetCrossTierMarginYalms;
                            }
                        }

                        if (!bestValid || l2Cost < bestCost - l2SwitchMargin)
                        {
                            var outOfAttackRange = combatValue.IsActive
                                && combatValue.HasCombatTarget
                                && !combatValue.IsWithinAttackRange(player.Position);
                            var needPositionalMicroStep = activeCount == 0
                                && combatValue.ComputeEffectivePositionalWeight() > 0.5f
                                && !combatValue.IsWithinSatisfiedPositionalSector(player.Position);
                            var moveThreshold = ComputeMoveThreshold(
                                stayMinSdf, outOfAttackRange, needPositionalMicroStep,
                                goalSatisfiedAtSelf, useLayeredObjective, in goal, in hardConstraints,
                                config.ArrivalDeadbandYalms);
                            var planNeedsMove = pathLen > moveThreshold || Vector2.Distance(player.Position, finalPt) > moveThreshold;
                            var l2Tier = alreadyMissedSnapshot && planNeedsMove
                                ? SolveTier.Unavoidable
                                : (!planNeedsMove && stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf ? SolveTier.L0Stay : SolveTier.L2AnalyticRefined);
                            if (alreadyMissedSnapshot
                                && planNeedsMove
                                && l2Tier == SolveTier.Unavoidable
                                && TryHoldPreviousEmergencyTarget(
                                    workspace, in domain, player.Position, finalPt, nowSec, earliestThreatSec, in config,
                                    out var heldEmergPt, out var heldEmergDist, out var heldEmergSdf))
                            {
                                var heldArrRel = heldEmergDist / speed;
                                workspace.SetSingleWaypoint(heldEmergPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                                var heldStoch = ComputeStochasticSummary(heldEmergPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                                return BuildResult(
                                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                                    planNeedsMove: true, target: heldEmergPt, nextWp: heldEmergPt, wpCount: 1,
                                    hasWait: false, waitPt: heldEmergPt, waitDur: 0f,
                                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: SolveTier.Unavoidable, minSdf: heldEmergSdf, evaluated: evaluated,
                                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
                            }
                            if (useSafeHysteresis
                                && !alreadyMissedSnapshot
                                && planNeedsMove
                                && l2Tier == SolveTier.L2AnalyticRefined
                                && TryHoldPreviousSafeTarget(
                                    workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                                    in config, in latencyBudget, nowSec, speed, earliestThreatSec, stage0RefEndSec,
                                    enforceJointHorizon, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                                    candTarget: finalPt, candTier: l2Tier, candCost: l2Cost, candCtg: l2Ctg, candHasWait: hasWait,
                                    out var heldPt, out var heldDist, out var heldSdf, out var heldCtg, out var heldCvCost))
                            {
                                var heldArrRel = heldDist / speed;
                                workspace.SetSingleWaypoint(heldPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                                var heldStoch = ComputeStochasticSummary(heldPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                                var heldTier = _lastSafeTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined ? _lastSafeTier : SolveTier.L0Analytic;
                                return BuildResult(
                                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                                    planNeedsMove: true, target: heldPt, nextWp: heldPt, wpCount: 1,
                                    hasWait: false, waitPt: heldPt, waitDur: 0f,
                                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: heldTier, minSdf: heldSdf, evaluated: evaluated,
                                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: heldCtg, combatValueCost: heldCvCost);
                            }
                            var l2Stoch = ComputeStochasticSummary(finalPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                            return BuildResult(
                                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                                planNeedsMove: planNeedsMove, target: finalPt, nextWp: planNeedsMove ? nextWp : player.Position, wpCount: wpCount,
                                hasWait: hasWait, waitPt: waitPt, waitDur: waitDur,
                                deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                                goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: l2Tier, minSdf: finalSdf, evaluated: evaluated,
                                expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in l2Stoch,
                                in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: l2Ctg, combatValueCost: l2CombatCost);
                        }
                    }

                    break;
                }

                if (failedNarrow && attempt < maxRetries)
                {
                    workspace.AddBlockedEdge(failFrom, failTo);
                    retries++;
                }
            }
        }

        if (bestValid)
        {
            var dist = Vector2.Distance(player.Position, bestPt);
            var outOfAttackRange = combatValue.IsActive
                && combatValue.HasCombatTarget
                && !combatValue.IsWithinAttackRange(player.Position);
            var needPositionalMicroStep = activeCount == 0
                && combatValue.ComputeEffectivePositionalWeight() > 0.5f
                && !combatValue.IsWithinSatisfiedPositionalSector(player.Position);
            var moveThreshold = ComputeMoveThreshold(
                stayMinSdf, outOfAttackRange, needPositionalMicroStep,
                goalSatisfiedAtSelf, useLayeredObjective, in goal, in hardConstraints,
                config.ArrivalDeadbandYalms);
            var planNeedsMove = dist > moveThreshold;
            var alreadyMissedSnapshot = stayMinSdf < 0f
                && float.IsFinite(earliestThreatSec)
                && earliestThreatSec <= nowSec + config.SnapshotCushionSec + 1e-4f;
            var stoch = ComputeStochasticSummary(bestPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);

            if (bestFromAftermath && planNeedsMove)
            {
                var afterTier = alreadyMissedSnapshot ? SolveTier.Unavoidable : SolveTier.L2AnalyticRefined;
                // 若此前已承诺非等待安全逃生目标（如 L0Analytic 向外躲圈），经由 TryHoldPreviousSafeTarget 防止
                // 威胁剩余时长跨过 AftermathMaxWaitSec 时发生 L0Analytic ↔ L2AnalyticRefined(Aftermath) 高频乒乓。
                if (useSafeHysteresis
                    && !_lastSafeHadWait
                    && !alreadyMissedSnapshot
                    && afterTier == SolveTier.L2AnalyticRefined
                    && TryHoldPreviousSafeTarget(
                        workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                        in config, in latencyBudget, nowSec, speed, earliestThreatSec, stage0RefEndSec,
                        enforceJointHorizon, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                        candTarget: bestPt, candTier: afterTier, candCost: bestCost, candCtg: bestCtg, candHasWait: true,
                        out var heldAfterPt, out var heldAfterDist, out var heldAfterSdf, out var heldAfterCtg, out var heldAfterCvCost))
                {
                    var heldArrRel = heldAfterDist / speed;
                    workspace.SetSingleWaypoint(heldAfterPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                    var heldStoch = ComputeStochasticSummary(heldAfterPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                    var heldTier = _lastSafeTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined ? _lastSafeTier : SolveTier.L0Analytic;
                    return BuildResult(
                        workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                        planNeedsMove: true, target: heldAfterPt, nextWp: heldAfterPt, wpCount: 1,
                        hasWait: false, waitPt: heldAfterPt, waitDur: 0f,
                        deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                        goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: heldTier, minSdf: heldAfterSdf, evaluated: evaluated,
                        expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                        in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: heldAfterCtg, combatValueCost: heldAfterCvCost);
                }

                var moveSec = dist / speed;
                workspace.Waypoints[0] = bestWaitPt;
                workspace.WaypointArriveTimes[0] = 0f;
                workspace.WaypointDepartTimes[0] = bestWaitDur;
                workspace.WaypointModes[0] = TrajectoryMoveMode.Wait;
                workspace.Waypoints[1] = bestPt;
                workspace.WaypointArriveTimes[1] = bestWaitDur + moveSec;
                workspace.WaypointDepartTimes[1] = bestWaitDur + moveSec;
                workspace.WaypointModes[1] = TrajectoryMoveMode.Run;
                workspace.WaypointCount = 2;

                return BuildResult(
                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                    planNeedsMove: true, target: bestPt, nextWp: bestWaitPt, wpCount: 2,
                    hasWait: true, waitPt: bestWaitPt, waitDur: bestWaitDur,
                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: afterTier, minSdf: bestSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in stoch,
                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: true, stage1CostToGo: bestCtg, combatValueCost: bestCombatCost);
            }

            var l0Tier = alreadyMissedSnapshot && planNeedsMove
                ? SolveTier.Unavoidable
                : (!planNeedsMove && stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf ? SolveTier.L0Stay : SolveTier.L0Analytic);
            if (alreadyMissedSnapshot
                && planNeedsMove
                && l0Tier == SolveTier.Unavoidable
                && TryHoldPreviousEmergencyTarget(
                    workspace, in domain, player.Position, bestPt, nowSec, earliestThreatSec, in config,
                    out var heldEmergPt, out var heldEmergDist, out var heldEmergSdf))
            {
                var heldArrRel = heldEmergDist / speed;
                workspace.SetSingleWaypoint(heldEmergPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                var heldStoch = ComputeStochasticSummary(heldEmergPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                return BuildResult(
                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                    planNeedsMove: true, target: heldEmergPt, nextWp: heldEmergPt, wpCount: 1,
                    hasWait: false, waitPt: heldEmergPt, waitDur: 0f,
                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: SolveTier.Unavoidable, minSdf: heldEmergSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
            }
            if (useSafeHysteresis
                && !alreadyMissedSnapshot
                && planNeedsMove
                && l0Tier == SolveTier.L0Analytic
                && TryHoldPreviousSafeTarget(
                    workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                    in config, in latencyBudget, nowSec, speed, earliestThreatSec, stage0RefEndSec,
                    enforceJointHorizon, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                    candTarget: bestPt, candTier: l0Tier, candCost: bestCost, candCtg: bestCtg, candHasWait: false,
                    out var heldPt, out var heldDist, out var heldSdf, out var heldCtg, out var heldCvCost))
            {
                var heldArrRel = heldDist / speed;
                workspace.SetSingleWaypoint(heldPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                var heldStoch = ComputeStochasticSummary(heldPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                var heldTier = _lastSafeTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined ? _lastSafeTier : SolveTier.L0Analytic;
                return BuildResult(
                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                    planNeedsMove: true, target: heldPt, nextWp: heldPt, wpCount: 1,
                    hasWait: false, waitPt: heldPt, waitDur: 0f,
                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: heldTier, minSdf: heldSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: heldCtg, combatValueCost: heldCvCost);
            }
            if (planNeedsMove)
            {
                var arrRel = dist / speed;
                workspace.SetSingleWaypoint(bestPt, arrRel, arrRel, TrajectoryMoveMode.Run);
            }
            else
            {
                workspace.WaypointCount = 0;
            }
            return BuildResult(
                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                planNeedsMove: planNeedsMove, target: bestPt, nextWp: planNeedsMove ? bestPt : player.Position, wpCount: planNeedsMove ? 1 : 0,
                hasWait: false, waitPt: bestPt, waitDur: 0f,
                deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: l0Tier, minSdf: bestSdf, evaluated: evaluated,
                expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in stoch,
                in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: bestCtg, combatValueCost: bestCombatCost);
        }

        // 玩家已在完整联合视界、场地与硬约束上全部满足（仅因软输出价值如近战攻击环进入 L0/L1 寻优）时，
        // 若未找到更优可行点，必须立刻原地 L0Stay，严禁进入 Wave 0 降级把联合安全玩家推进 Wave +1，也严禁跌落 Unavoidable。
        if (stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf)
        {
            workspace.WaypointCount = 0;
            var safeStayCtg = workspace.ActiveFutureHazardCount > 0
                ? MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, player.Position, nowSec, stage0RefEndSec, in combatValue, in config)
                : 0f;
            var safeStayCvCost = combatValue.IsActive
                ? combatValue.EvaluateCost(player.Position, player.Position, stayMinSdf, safeStayCtg)
                : 0f;
            var safeStayStoch = ComputeStochasticSummary(player.Position, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
            return BuildResult(
                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                hasWait: false, waitPt: player.Position, waitDur: 0f,
                deadlineSec: earliestThreatSec, goalDeadlineSec: float.PositiveInfinity,
                goalSatisfiedAtSelf: true, tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in safeStayStoch,
                in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: safeStayCtg, combatValueCost: safeStayCvCost);
        }

        // 多波阶段降级（Wave 0 优先求生）：当 Wave 0 与后续 Wave +1 联合视界无同时安全解时，
        // 将晚于 Wave 0 截止窗的远期威胁降级为 FutureHazards 做 Cost-to-Go 偏置，优先求解 Wave 0 安全落点，
        // 避免因 T+6s 的半场/月环而放弃 T+0.7s 的分散/点名求生并跌落盲目 Unavoidable。
        if (allowWave0Relaxation && activeCount > 1 && TryBuildWave0RelaxedPass(
            workspace, hazards, futureHazards, nowSec, earliestThreatSec, config.SnapshotCushionSec,
            out var wave0Count, out var wave0FutureCount, out var wave0CutoffSec))
        {
            var wave0HorizonSec = MathF.Max(0.5f, wave0CutoffSec - nowSec);
            var wave0Cfg = config with
            {
                L0HorizonSafeSec = wave0HorizonSec,
                MaxLongCastHorizonSec = wave0HorizonSec,
                L0MinDwellSec = MathF.Min(config.L0MinDwellSec, 0.5f),
                TerminalDwellSec = MathF.Min(config.TerminalDwellSec, 0.5f),
                ExtraSafetyClearanceYalms = 0f
            };
            var wave0Res = SolveWithEffectiveConfig(
                workspace, in domain, _wave0Hazards.AsSpan(0, wave0Count),
                in goal, in hardConstraints, in combatValue, useLayeredObjective,
                _wave0FutureHazards.AsSpan(0, wave0FutureCount),
                in player, nowSec, in wave0Cfg,
                computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                goalDeadlineSec, in latencyBudget, allowWave0Relaxation: false);
            if (wave0Res.Tier != SolveTier.Unavoidable || wave0Res.TargetMinHazardSdf >= 0f)
                return wave0Res;

            // Wave 0 降级仍无安全解：恢复原活跃威胁供应急逃生点计算使用。
            workspace.BeginFrame();
            LoadActiveHazards(workspace, hazards, nowSec, in traversalState);
            MultiWaveLookahead.LoadFutureHazards(workspace, futureHazards, nowSec, stage0RefEndSec + 0.25f, in traversalState, in config);
        }

        // 兜底非单调有限读条脱困：仅当常规单调 L0/L1/L2 与 Wave 0 降级均无可行解，
        // 且仍在快照缓冲窗外时，针对贴墙宽扇形外弧与圆形/月环交点尝试直线脱困。
        if (stayMinSdf < 0f
            && workspace.ActiveHazardCount <= 2
            && float.IsFinite(earliestThreatSec)
            && earliestThreatSec > nowSec + config.SnapshotCushionSec + 1e-4f)
        {
            Span<Vector2> trapped = stackalloc Vector2[32];
            var trappedEscapeMargin = ComputeEscapeMargin(in config);
            var trappedCount = EmitTrappedFallbackCandidates(workspace, earliestThreatSec, trappedEscapeMargin, config.SnapshotCushionSec, trapped);
            var fbFound = false;
            var fbPt = player.Position;
            var fbDist = float.PositiveInfinity;
            var fbMinSdf = float.NegativeInfinity;
            for (var i = 0; i < trappedCount; i++)
            {
                var c = domain.ClampWalkable(trapped[i], nowSec);
                var dist = Vector2.Distance(player.Position, c);
                if (dist >= fbDist)
                    continue;
                var arriveSec = nowSec + (dist / speed);
                var staySafetyFloorSec = enforceJointHorizon
                    ? MathF.Max(config.L0MinDwellSec, (nowSec + config.L0HorizonSafeSec) - arriveSec)
                    : config.L0MinDwellSec;
                var evalHorizon = MathF.Max(staySafetyFloorSec, (earliestThreatSec - arriveSec) + 0.1f);
                var minSdf = EvaluateHorizonMinSdf(workspace, c, arriveSec, evalHorizon, config, out _);
                if (float.IsNaN(minSdf) || minSdf < 0f)
                    continue;
                var fbPolicy = SegmentTraversalPolicy.DelayedEscape(allowNonMonotonicFiniteExit: true);
                if (!AnalyticRefiner.IsSegmentClear(
                    workspace, in domain, player.Position, c, nowSec, arriveSec, in config, in fbPolicy))
                {
                    continue;
                }
                fbFound = true;
                fbPt = c;
                fbDist = dist;
                fbMinSdf = minSdf;
            }
            if (fbFound)
            {
                var fbArrRel = fbDist / speed;
                workspace.SetSingleWaypoint(fbPt, fbArrRel, fbArrRel, TrajectoryMoveMode.Run);
                var fbStoch = ComputeStochasticSummary(fbPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                return BuildResult(
                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                    planNeedsMove: true, target: fbPt, nextWp: fbPt, wpCount: 1,
                    hasWait: false, waitPt: fbPt, waitDur: 0f,
                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                    goalSatisfiedAtSelf: goalSatisfiedAtSelf,
                    tier: SolveTier.L0Analytic,
                    minSdf: fbMinSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in fbStoch,
                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
            }
        }

        // 无可行解：返回 Unavoidable 并指向距离当前位置最近的最大 SDF 逃生方向。
        workspace.WaypointCount = 0;
        var fallbackTarget = ComputeEmergencyEscapePoint(workspace, in domain, player.Position, nowSec, earliestThreatSec, speed, occupiedCircles, config);
        var emergencyMoveThreshold = stayMinSdf < 0f ? l0.UnsafeMoveThresholdYalms : config.ArrivalDeadbandYalms;
        var moveEmergency = Vector2.Distance(player.Position, fallbackTarget) > emergencyMoveThreshold;
        if (moveEmergency)
        {
            var emergArrRel = Vector2.Distance(player.Position, fallbackTarget) / speed;
            workspace.SetSingleWaypoint(fallbackTarget, emergArrRel, emergArrRel, TrajectoryMoveMode.Run);
        }
        var emergencyEvalSec = float.IsFinite(earliestThreatSec) ? MathF.Max(nowSec, earliestThreatSec) : nowSec;
        var emergStoch = ComputeStochasticSummary(fallbackTarget, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
        return BuildResult(
            workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
            planNeedsMove: moveEmergency, target: fallbackTarget, nextWp: moveEmergency ? fallbackTarget : player.Position, wpCount: moveEmergency ? 1 : 0,
            hasWait: false, waitPt: fallbackTarget, waitDur: 0f,
            deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
            goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: SolveTier.Unavoidable, minSdf: AnalyticRefiner.EvaluateMinSdf(workspace, fallbackTarget, emergencyEvalSec, config),
            evaluated: evaluated, expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in emergStoch,
            in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
    }

    private static float ComputeMoveThreshold(
        float stayMinSdf,
        bool outOfAttackRange,
        bool needPositionalMicroStep,
        bool goalSatisfiedAtSelf,
        bool useLayeredObjective,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        float arrivalDeadbandYalms)
    {
        if (stayMinSdf < 0f)
            return SolverTuningProfile.Default.L0.UnsafeMoveThresholdYalms;

        var moveThreshold = outOfAttackRange
            ? 0.08f
            : (needPositionalMicroStep ? MathF.Min(arrivalDeadbandYalms, 0.12f) : arrivalDeadbandYalms);

        if (!goalSatisfiedAtSelf)
        {
            if (useLayeredObjective)
            {
                if (TryGetTightPointAnchorDeadband(in hardConstraints, arrivalDeadbandYalms, out var tightDeadband))
                    moveThreshold = MathF.Min(moveThreshold, MathF.Max(0.08f, tightDeadband));
            }
            else if (goal.Kind == GoalKind.PointAnchor
                     && goal.RequiresExactOccupancy
                     && goal.DeadbandYalms > 0f
                     && goal.DeadbandYalms < arrivalDeadbandYalms)
            {
                moveThreshold = MathF.Min(moveThreshold, MathF.Max(0.08f, goal.DeadbandYalms));
            }
        }

        return moveThreshold;
    }

    private static bool TryGetTightPointAnchorDeadband(
        in HardConstraintBuffer hardConstraints,
        float defaultDeadbandYalms,
        out float tightDeadbandYalms)
    {
        tightDeadbandYalms = float.PositiveInfinity;
        var found = false;
        for (var i = 0; i < hardConstraints.Count; i++)
        {
            var g = hardConstraints[i].Goal;
            if (g.Kind == GoalKind.PointAnchor
                && g.RequiresExactOccupancy
                && g.DeadbandYalms > 0f
                && g.DeadbandYalms < defaultDeadbandYalms
                && g.DeadbandYalms < tightDeadbandYalms)
            {
                tightDeadbandYalms = g.DeadbandYalms;
                found = true;
            }
        }

        return found;
    }
}
