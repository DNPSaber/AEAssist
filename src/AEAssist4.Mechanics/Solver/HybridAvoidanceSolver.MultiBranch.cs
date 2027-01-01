using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>混合避险求解器的多波前瞻、余波候选竞价、随机多分支极小极大与统计摘要。</summary>
public sealed partial class HybridAvoidanceSolver
{
    private static int SelectTopKForLookahead(
        SolverWorkspace ws,
        ReadOnlySpan<Vector2> feasiblePts,
        ReadOnlySpan<float> baseCosts,
        int feasibleCount,
        float stage0RefEndSec,
        in SolverConfig cfg,
        Span<int> topIndices)
    {
        if (feasibleCount <= topIndices.Length)
        {
            for (var i = 0; i < feasibleCount; i++)
                topIndices[i] = i;
            return feasibleCount;
        }

        // 先按 Stage 0 基础代价选前 12 名，再补充最多 8 个直接安全避开 Stage +1 的候选点，避免跨象限最优交集被裁剪。
        var primaryQuota = Math.Min(12, topIndices.Length);
        var selectedCount = 0;
        for (var i = 0; i < feasibleCount; i++)
        {
            var cost = baseCosts[i];
            if (selectedCount < primaryQuota)
            {
                var pos = selectedCount++;
                while (pos > 0 && baseCosts[topIndices[pos - 1]] > cost)
                {
                    topIndices[pos] = topIndices[pos - 1];
                    pos--;
                }
                topIndices[pos] = i;
            }
            else if (cost < baseCosts[topIndices[primaryQuota - 1]])
            {
                var pos = primaryQuota - 1;
                while (pos > 0 && baseCosts[topIndices[pos - 1]] > cost)
                {
                    topIndices[pos] = topIndices[pos - 1];
                    pos--;
                }
                topIndices[pos] = i;
            }
        }

        for (var i = 0; i < feasibleCount && selectedCount < topIndices.Length; i++)
        {
            var already = false;
            for (var j = 0; j < selectedCount; j++)
            {
                if (topIndices[j] == i)
                {
                    already = true;
                    break;
                }
            }
            if (already)
                continue;

            if (IsPointSafeAgainstEarliestFutureWave(ws, feasiblePts[i], stage0RefEndSec, cfg.SafetyMarginYalms))
                topIndices[selectedCount++] = i;
        }

        return selectedCount;
    }

    private static bool IsPointSafeAgainstEarliestFutureWave(SolverWorkspace ws, Vector2 p, float afterSec, float margin)
    {
        var t1 = float.PositiveInfinity;
        for (var i = 0; i < ws.ActiveFutureHazardCount; i++)
        {
            ref readonly var fh = ref ws.FutureHazards[i];
            if (fh.EndSec <= afterSec)
                continue;
            var s = MathF.Max(afterSec, fh.StartSec);
            if (s < t1) t1 = s;
        }
        if (!float.IsFinite(t1))
            return true;

        var winEnd = t1 + 1.35f;
        for (var i = 0; i < ws.ActiveFutureHazardCount; i++)
        {
            ref readonly var fh = ref ws.FutureHazards[i];
            if (fh.EndSec <= t1 || fh.StartSec > winEnd)
                continue;
            var evalSec = MathF.Max(t1, fh.StartSec);
            if (fh.SignedDistanceAt(p, evalSec) - margin < 0f)
                return false;
        }
        return true;
    }

    private static void EvaluateAftermathCandidates(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        float nowSec,
        float speed,
        float earliestThreatSec,
        float stage0RefEndSec,
        in SolverConfig cfg,
        bool anyInStationAnchor,
        bool anyWithinSlidecast,
        float singleStepCap,
        float maxRatchetCap,
        bool useSafeHysteresis,
        Vector2 lastSafeTarget,
        bool lastSafeHadWait,
        bool enforceJointHorizon,
        ref int evaluated,
        ref bool bestValid,
        ref float bestCost,
        ref Vector2 bestPt,
        ref float bestSdf,
        ref float bestPathLen,
        ref float bestCtg,
        ref float bestCombatCost,
        ref bool bestFromAftermath,
        ref Vector2 bestWaitPt,
        ref float bestWaitDur)
    {
        var waitPt = player.Position;
        var escapeMargin = combatValue.IsActive
            ? cfg.SafetyMarginYalms + 0.12f
            : ComputeEscapeMargin(in cfg);
        Span<Vector2> afterCands = stackalloc Vector2[MaxAftermathCandidates];

        for (var ei = 0; ei < ws.ActiveHazardCount; ei++)
        {
            ref readonly var expHz = ref ws.Hazards[ei];
            if (expHz.Kind == HazardKind.KnockbackPreImage || expHz.DangerWeight <= 0f)
                continue;
            if (expHz.EndSec <= nowSec + 0.05f || expHz.EndSec > nowSec + MultiWaveLookahead.AftermathMaxWaitSec)
                continue;

            var departSec = expHz.EndSec + MultiWaveLookahead.AftermathClearanceBufferSec;
            var waitDur = departSec - nowSec;
            if (waitDur <= 0.05f)
                continue;

            // 确认等待期间（[nowSec, departSec]）在当前站位严格安全（含快照缓冲）。
            var waitSdf = EvaluateHorizonMinSdf(ws, waitPt, nowSec, waitDur, cfg, out _);
            if (float.IsNaN(waitSdf) || waitSdf < 0f)
                continue;

            var candCount = 0;

            // 1. 将命中 waitPt 的后续威胁在 departSec 时刻向刚腾出的余波区投影逃生点。
            for (var ti = 0; ti < ws.ActiveHazardCount && candCount < afterCands.Length; ti++)
            {
                if (ti == ei)
                    continue;
                ref readonly var threatHz = ref ws.Hazards[ti];
                if (threatHz.Kind == HazardKind.KnockbackPreImage || threatHz.EndSec <= departSec)
                    continue;
                var evalThreatSec = MathF.Max(departSec, threatHz.StartSec);
                var atT = threatHz.AtTime(evalThreatSec);
                if (atT.SignedDistance(waitPt) < cfg.SafetyMarginYalms + 0.5f)
                    candCount += atT.EmitEscapeProjections(waitPt, escapeMargin, afterCands[candCount..]);
            }

            // 2. 补充刚结算威胁的原点（常见于地火/钢铁余波）以及硬约束交集/战斗输出价值点。
            if (candCount < afterCands.Length)
                afterCands[candCount++] = expHz.AtTime(expHz.EndSec).Origin;
            if (useLayeredObjective && candCount < afterCands.Length)
                candCount += hardConstraints.EmitIntersectionCandidates(waitPt, player.HasActiveStationAnchor, departSec, afterCands[candCount..]);
            if (combatValue.IsActive && candCount < afterCands.Length)
                candCount += combatValue.EmitValueCandidates(waitPt, afterCands[candCount..], cfg.ArrivalDeadbandYalms);

            for (var ci = 0; ci < candCount; ci++)
            {
                evaluated++;
                var c = domain.ClampWalkable(afterCands[ci], departSec);
                var moveDist = Vector2.Distance(waitPt, c);
                if (moveDist <= 0.05f)
                    continue;

                var arriveSec = departSec + (moveDist / speed);
                if (!domain.ContainsWalkable(c, arriveSec))
                    continue;

                // 若当前站位存在最早死线，须保证等待 + 跨步在快照缓冲前脱险并落位。
                if (float.IsFinite(earliestThreatSec)
                    && earliestThreatSec > nowSec
                    && arriveSec > earliestThreatSec - cfg.SnapshotCushionSec + 0.01f)
                {
                    continue;
                }

                // 校验 departSec..arriveSec 时空线段畅通（旧威胁已结束，后续威胁尚未快照）。
                if (!AnalyticRefiner.IsSegmentClear(ws, in domain, waitPt, c, departSec, arriveSec, cfg))
                    continue;

                var afterFloorSec = enforceJointHorizon
                    ? MathF.Max(cfg.L0MinDwellSec, (nowSec + cfg.L0HorizonSafeSec) - arriveSec)
                    : cfg.L0MinDwellSec;
                var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arriveSec
                    ? MathF.Max(afterFloorSec, (earliestThreatSec - arriveSec) + 0.1f)
                    : afterFloorSec;
                var minSdf = EvaluateHorizonMinSdf(ws, c, arriveSec, evalHorizon, cfg, out _);
                if (float.IsNaN(minSdf) || minSdf < 0f)
                    continue;

                var ctg = ws.ActiveFutureHazardCount > 0
                    ? MultiWaveLookahead.ComputeTwoStepCostToGo(ws, in domain, c, arriveSec, stage0RefEndSec, in combatValue, in cfg)
                    : 0f;
                var hystBonus = ComputeSafeTargetHysteresisBonus(c, waitPt, lastSafeTarget, useSafeHysteresis);
                if (useSafeHysteresis && lastSafeHadWait && Vector2.Distance(c, lastSafeTarget) <= SafeTargetHysteresisFadeRadiusYalms)
                    hystBonus += SafeTargetHysteresisBonusYalms;
                var cost = MultiWaveLookahead.EvaluateUnifiedCost(
                    c, waitPt, moveDist, waitDur, minSdf, ctg,
                    in legacyGoal, in hardConstraints, in combatValue, useLayeredObjective,
                    in domain, in player, in cfg, departSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                    hysteresisBonus: hystBonus, out var cvCost);

                // 已承诺立即逃生目标且当前存在紧迫快照死线（<=1.6s）时，若本帧已有即时可行非等待安全解，
                // 禁止由余波等待候选反向打断正在执行的逃生位移（消除多波重叠期 L0Analytic ↔ L2(Wait) 250ms 急停乒乓）。
                if (bestValid
                    && !bestFromAftermath
                    && useSafeHysteresis
                    && !lastSafeHadWait
                    && float.IsFinite(earliestThreatSec)
                    && (earliestThreatSec - nowSec) <= SafeTargetImminentWaitBlockSec)
                {
                    continue;
                }

                // 当已存在即时可行的非等待安全解时，要求余波等待方案带来实质代价优势；
                // 反之若此前已承诺余波等待方案（lastSafeHadWait），则赋予对称稳定优待，避免双核在 Wait 与即时 L0 间每 250ms 翻转。
                var overrideMargin = bestValid && !bestFromAftermath
                    ? (useSafeHysteresis
                        ? (lastSafeHadWait ? -AftermathOverrideL0MarginYalms : SafeTargetWaitOverrideNonWaitMarginYalms)
                        : 0.35f)
                    : 0f;
                if (cost < bestCost - overrideMargin)
                {
                    bestValid = true;
                    bestCost = cost;
                    bestPt = c;
                    bestSdf = minSdf;
                    bestPathLen = moveDist;
                    bestCtg = ctg;
                    bestCombatCost = cvCost;
                    bestFromAftermath = true;
                    bestWaitPt = waitPt;
                    bestWaitDur = waitDur;
                }
            }
        }
    }

    private static float EvaluateHorizonMinSdf(SolverWorkspace ws, Vector2 p, float fromSec, float horizonSec, in SolverConfig cfg, out float earliestThreatSec)
    {
        var minSdf = float.PositiveInfinity;
        var toSec = fromSec + MathF.Max(0.1f, horizonSec);
        earliestThreatSec = float.PositiveInfinity;

        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= fromSec || h.StartSec - cfg.SnapshotCushionSec > toSec)
                continue;

            var winStart = MathF.Max(fromSec, h.StartSec);
            var winEnd = MathF.Min(toSec, h.EndSec);
            if (h.IsMovingOrRotating && winEnd > winStart + 1e-4f)
            {
                var sdf = HazardSweep.EvaluateMinSdf(in h, p, winStart, winEnd, cfg.SafetyMarginYalms, out var firstHitSec) - cfg.SafetyMarginYalms;
                if (float.IsNaN(sdf))
                    sdf = float.NegativeInfinity;
                // IsContinuousAvoidance 持续规避危险提供 minSdf 但不贡献离散快照 earliestThreatSec，避免 alreadyMissedSnapshot 误判。
                if (sdf < 0f && !h.IsContinuousAvoidance && firstHitSec < earliestThreatSec)
                    earliestThreatSec = firstHitSec;
                if (sdf < minSdf)
                    minSdf = sdf;
            }
            else
            {
                var evalSec = MathF.Max(fromSec, MathF.Min(h.StartSec, toSec));
                var sdf = h.SignedDistanceAt(p, evalSec) - cfg.SafetyMarginYalms;
                if (float.IsNaN(sdf))
                    sdf = float.NegativeInfinity;
                var threatSec = MathF.Max(fromSec, h.StartSec);
                if (sdf < 0f && !h.IsContinuousAvoidance && threatSec < earliestThreatSec)
                    earliestThreatSec = threatSec;
                if (sdf < minSdf)
                    minSdf = sdf;

                // 击退解析逆像除校验场地边界外，同步校验击退落点是否踩入并发非击退 AoE/毒池（含动态扫描）。
                if (h.Kind == HazardKind.KnockbackPreImage && h.StartSec >= fromSec - 0.1f && h.StartSec - cfg.SnapshotCushionSec <= toSec)
                {
                    var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in h, p);
                    var landingSdf = CoarseSippPlanner.EvaluateLandingHazardsMinSdf(ws, p, landing, h.StartSec, cfg);
                    if (landingSdf < 0f && !h.IsContinuousAvoidance && threatSec < earliestThreatSec)
                        earliestThreatSec = threatSec;
                    if (landingSdf < minSdf)
                        minSdf = landingSdf;
                }
            }
        }
        return minSdf;
    }

    private static bool TrySelectMinimaxPrePosition(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec goal,
        float nowSec,
        in SolverConfig cfg,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        bool hasResolvedBranch,
        out Vector2 bestPos,
        out float bestSdf,
        out float earliestBranchDeadlineSec,
        out int evaluatedCount)
    {
        bestPos = player.Position;
        bestSdf = float.NegativeInfinity;
        earliestBranchDeadlineSec = float.PositiveInfinity;
        evaluatedCount = 0;

        Span<int> activeIdx = stackalloc int[8];
        Span<Vector2> projPts = stackalloc Vector2[8];
        var activeCount = 0;
        var centroid = Vector2.Zero;
        var minResolveInSec = float.PositiveInfinity;
        var countLimit = Math.Min(branchRegions.Length, 8);

        for (var b = 0; b < countLimit; b++)
        {
            if ((activeBranchMask & (1 << b)) == 0)
                continue;
            if (hasResolvedBranch && b != resolvedBranchId)
                continue;
            ref readonly var r = ref branchRegions[b];
            if (!r.IsValid)
                continue;

            var proj = r.ProjectToSafeRegion(player.Position);
            activeIdx[activeCount] = b;
            projPts[activeCount] = proj;
            centroid += proj;
            activeCount++;
            if (r.ResolveInSec > 0f && r.ResolveInSec < minResolveInSec)
                minResolveInSec = r.ResolveInSec;
        }

        if (activeCount < 2)
            return false;

        if (float.IsFinite(minResolveInSec))
            earliestBranchDeadlineSec = nowSec + minResolveInSec;

        centroid /= activeCount;
        Span<Vector2> candidates = stackalloc Vector2[MaxBranchCandidates];
        var candCount = 0;
        candidates[candCount++] = player.Position;
        if (candCount < candidates.Length)
            candidates[candCount++] = centroid;

        if (player.ValueZones.TryGetPrimarySelfAnchor(out var primaryAnchorMm) && candCount < candidates.Length)
        {
            var delta = centroid - primaryAnchorMm.CenterXZ;
            var dLen = delta.Length();
            candidates[candCount++] = dLen > primaryAnchorMm.Param1
                ? primaryAnchorMm.CenterXZ + (delta * (primaryAnchorMm.Param1 / dLen))
                : centroid;
        }

        for (var i = 0; i < activeCount && candCount < candidates.Length; i++)
        {
            candidates[candCount++] = projPts[i];
            if (candCount < candidates.Length)
                candidates[candCount++] = branchRegions[activeIdx[i]].SafeCenterXZ;
        }

        for (var i = 0; i < activeCount && candCount < candidates.Length; i++)
        {
            for (var j = i + 1; j < activeCount && candCount < candidates.Length; j++)
                candidates[candCount++] = (projPts[i] + projPts[j]) * 0.5f;
        }

        var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : cfg.DefaultPlayerSpeedYalmsPerSec;
        var slideWin = ResolveSlideWindow(in cfg);
        var singleSlideAllowance = speed * slideWin;
        var hasMmAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var mmAnchor);
        var selfInStation = hasMmAnchor && mmAnchor.Contains(player.Position, DefaultStationStayToleranceYalms);
        var bestScore = float.PositiveInfinity;
        var found = false;

        for (var ci = 0; ci < candCount; ci++)
        {
            evaluatedCount++;
            var c = domain.ClampWalkable(candidates[ci], nowSec);
            if (!domain.ContainsWalkable(c, nowSec) || !goal.IsSatisfiedAt(c, player.HasActiveStationAnchor))
                continue;

            var sdf = EvaluateHorizonMinSdf(ws, c, nowSec, cfg.L0HorizonSafeSec, cfg, out _);
            if (float.IsNaN(sdf) || sdf < 0f)
                continue;

            var arriveSec = nowSec + (Vector2.Distance(player.Position, c) / speed);
            if (!AnalyticRefiner.IsSegmentClear(ws, in domain, player.Position, c, nowSec, arriveSec, cfg))
                continue;

            var maxExcess = 0f;
            var weightedExcess = 0f;
            var maxRawDist = 0f;
            var weightedRawDist = 0f;
            var probSum = 0f;

            for (var bi = 0; bi < activeCount; bi++)
            {
                ref readonly var r = ref branchRegions[activeIdx[bi]];
                var dist = r.DistanceToSafeRegion(c);
                var scSteps = r.SlidecastAllowanceSteps > 0 ? r.SlidecastAllowanceSteps : (byte)1;
                var dSc = singleSlideAllowance * scSteps;
                var excess = MathF.Max(0f, dist - dSc);
                var prob = r.Probability > 0f ? r.Probability : 1f;

                if (excess > maxExcess) maxExcess = excess;
                if (dist > maxRawDist) maxRawDist = dist;
                weightedExcess += prob * excess;
                weightedRawDist += prob * dist;
                probSum += prob;
            }

            if (probSum <= 0f)
                continue;

            weightedExcess /= probSum;
            weightedRawDist /= probSum;

            var score = (MinimaxWorstCaseAlpha * maxExcess)
                + ((1f - MinimaxWorstCaseAlpha) * weightedExcess)
                + (MinimaxMovePenaltyWeight * Vector2.Distance(c, player.Position))
                + (MinimaxTieBreakRawDistWeight * ((MinimaxWorstCaseAlpha * maxRawDist) + ((1f - MinimaxWorstCaseAlpha) * weightedRawDist)));

            if (cfg.TurretModeEnabled && selfInStation && !mmAnchor.Contains(c, DefaultStationStayToleranceYalms))
            {
                score += mmAnchor.LeaveCliffPenalty > 0f ? mmAnchor.LeaveCliffPenalty : DefaultStationCliffPenalty;
            }

            if (score < bestScore)
            {
                bestScore = score;
                bestPos = c;
                bestSdf = sdf;
                found = true;
            }
        }

        return found;
    }

    private static StochasticSummary ComputeStochasticSummary(
        Vector2 evalPos,
        in SolverPlayerState player,
        float speed,
        float effectiveGcdSec,
        in SolverConfig cfg,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        bool hasResolvedBranch)
    {
        if (activeBranchMask == 0 || branchRegions.IsEmpty)
            return default;

        Span<float> dists = stackalloc float[8];
        Span<float> probs = stackalloc float[8];
        Span<float> gcds = stackalloc float[8];
        var count = 0;
        var probSum = 0f;
        var moveProbMass = 0f;
        var dwellProbMass = 0f;
        var meanGcdSum = 0f;
        // 共同可证视界：只取参与本次随机需求计算（活跃、有效、未被已解析分支过滤）的每个分支有效区间 [0, ResolveInSec] 的交集；
        // 任一参与者未声明有效窗口即整体未知（0），不得用其它分支的窗口或 long.MaxValue 冒充无限覆盖。
        var horizonKnown = true;
        var minResolveInSec = float.PositiveInfinity;
        var distPerGcd = MathF.Max(1f, speed * effectiveGcdSec);
        var limit = Math.Min(branchRegions.Length, 8);

        for (var b = 0; b < limit; b++)
        {
            if ((activeBranchMask & (1 << b)) == 0)
                continue;
            if (hasResolvedBranch && b != resolvedBranchId)
                continue;
            ref readonly var r = ref branchRegions[b];
            if (!r.IsValid)
                continue;

            var d = r.DistanceToSafeRegion(evalPos);
            var p = r.Probability > 0f ? r.Probability : 1f;
            var scSteps = r.SlidecastAllowanceSteps > 0 ? r.SlidecastAllowanceSteps : (byte)1;
            var scAllowance = speed * ResolveSlideWindow(in cfg) * scSteps;
            var reqGcds = r.EstimatedInstantGcds > 0f
                ? r.EstimatedInstantGcds
                : (d <= scAllowance ? 0f : (d - scAllowance) / distPerGcd);

            dists[count] = d;
            probs[count] = p;
            gcds[count] = reqGcds;
            count++;

            if (float.IsFinite(r.ResolveInSec) && r.ResolveInSec > 0f)
                minResolveInSec = MathF.Min(minResolveInSec, r.ResolveInSec);
            else
                horizonKnown = false;

            probSum += p;
            if (d > cfg.ArrivalDeadbandYalms)
                moveProbMass += p;

            if (player.ValueZones.TryGetPrimarySelfAnchor(out var stochAnchor))
            {
                var proj = r.ProjectToSafeRegion(stochAnchor.CenterXZ);
                if (stochAnchor.Contains(proj, DefaultStationStayToleranceYalms))
                    dwellProbMass += p;
            }
            else if (d <= DefaultStationRadiusYalms)
            {
                dwellProbMass += p;
            }

            meanGcdSum += p * reqGcds;
        }

        if (count == 0 || probSum <= 0f)
            return default;

        var horizonMs = horizonKnown && float.IsFinite(minResolveInSec)
            ? (int)Math.Min(int.MaxValue, Math.Floor(minResolveInSec * 1000.0))
            : 0;

        // 归一化概率并就地插入排序（n <= 8，零堆分配）。
        for (var i = 0; i < count; i++)
            probs[i] /= probSum;

        // P95 强制位移距离（按 dist 升序累积）。
        Span<float> sortDists = stackalloc float[8];
        Span<float> sortDistProbs = stackalloc float[8];
        for (var i = 0; i < count; i++)
        {
            sortDists[i] = dists[i];
            sortDistProbs[i] = probs[i];
        }
        for (var i = 1; i < count; i++)
        {
            var kd = sortDists[i];
            var kp = sortDistProbs[i];
            var j = i - 1;
            while (j >= 0 && sortDists[j] > kd)
            {
                sortDists[j + 1] = sortDists[j];
                sortDistProbs[j + 1] = sortDistProbs[j];
                j--;
            }
            sortDists[j + 1] = kd;
            sortDistProbs[j + 1] = kp;
        }
        var cum = 0f;
        var p95Dist = sortDists[count - 1];
        for (var i = 0; i < count; i++)
        {
            cum += sortDistProbs[i];
            if (cum >= StochasticDistanceP95Quantile)
            {
                p95Dist = sortDists[i];
                break;
            }
        }

        // CVaR-20% 瞬发 GCD 当量需求（按 gcd 降序积分前 20% 尾部质量）。
        for (var i = 1; i < count; i++)
        {
            var kg = gcds[i];
            var kp = probs[i];
            var j = i - 1;
            while (j >= 0 && gcds[j] < kg)
            {
                gcds[j + 1] = gcds[j];
                probs[j + 1] = probs[j];
                j--;
            }
            gcds[j + 1] = kg;
            probs[j + 1] = kp;
        }
        var tailRem = StochasticCvarTailMass;
        var tailWeighted = 0f;
        for (var i = 0; i < count && tailRem > 1e-6f; i++)
        {
            var take = MathF.Min(tailRem, probs[i]);
            tailWeighted += take * gcds[i];
            tailRem -= take;
        }
        var cvarGcds = tailWeighted / StochasticCvarTailMass;

        return new StochasticSummary
        {
            HasPrior = true,
            MoveProb = Math.Clamp(moveProbMass / probSum, 0f, 1f),
            MoveDistanceP95Yalms = p95Dist,
            MoveDemandCvarGcds = cvarGcds,
            StationDwellProb = Math.Clamp(dwellProbMass / probSum, 0f, 1f),
            ExpectedInstantDemandMeanGcds = meanGcdSum / probSum,
            HorizonMs = horizonMs
        };
    }

    private static bool IsPointSafeAt(SolverWorkspace ws, in WalkableDomain domain, Vector2 p, float timeSec, in SolverConfig cfg)
    {
        if (!domain.ContainsWalkable(p, timeSec))
            return false;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= timeSec || h.StartSec - cfg.SnapshotCushionSec > timeSec)
                continue;
            if (h.SignedDistanceAt(p, timeSec) - cfg.SafetyMarginYalms < 0f)
                return false;
        }
        return true;
    }

    private static float ComputeEscapeMargin(in SolverConfig cfg) =>
        cfg.SafetyMarginYalms + MathF.Max(0f, cfg.ArrivalDeadbandYalms) + 0.10f;
}
