using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// L1 粗栅格时空安全位图构建与 SIPP（Safe Interval Path Planning）搜索器（自 HybridAvoidanceSolver 拆离）。
/// </summary>
internal static class CoarseSippPlanner
{
    private const int TimeBitCount = 64;

    private static readonly (int Dx, int Dz, float DistScale)[] NeighborOffsets =
    [
        (1, 0, 1f), (-1, 0, 1f), (0, 1, 1f), (0, -1, 1f),
        (1, 1, 1.41421356f), (1, -1, 1.41421356f), (-1, 1, 1.41421356f), (-1, -1, 1.41421356f)
    ];

    public static void BuildGrid(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 selfPos,
        float nowSec,
        in SolverConfig cfg)
    {
        var res = MathF.Max(1.0f, cfg.CoarseResolutionYalms);
        domain.GetSearchAabb(selfPos, 18f, out var rawMin, out var rawMax);
        if (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(selfPos)
            && domain.Arena.SignedDistanceInside(selfPos, applyPlayerInset: false) >= -30f)
        {
            rawMin = Vector2.Min(rawMin, selfPos);
            rawMax = Vector2.Max(rawMax, selfPos);
        }
        var pad = res * 1.5f;
        var paddedMin = rawMin - new Vector2(pad, pad);
        var max = rawMax + new Vector2(pad, pad);
        var min = domain.Arena.IsUnbounded
            ? new Vector2(MathF.Floor(paddedMin.X / res) * res, MathF.Floor(paddedMin.Y / res) * res)
            : paddedMin;

        var cols = Math.Max(4, (int)MathF.Ceiling((max.X - min.X) / res));
        var rows = Math.Max(4, (int)MathF.Ceiling((max.Y - min.Y) / res));
        while (cols * rows > SolverWorkspace.MaxCells)
        {
            res += 0.25f;
            if (domain.Arena.IsUnbounded)
                min = new Vector2(MathF.Floor(paddedMin.X / res) * res, MathF.Floor(paddedMin.Y / res) * res);
            cols = Math.Max(4, (int)MathF.Ceiling((max.X - min.X) / res));
            rows = Math.Max(4, (int)MathF.Ceiling((max.Y - min.Y) / res));
        }

        ws.GridOrigin = min;
        ws.GridResolution = res;
        ws.GridCols = cols;
        ws.GridRows = rows;

        var cellRadius = res * 0.70710678f;
        var dt = MathF.Max(0.1f, cfg.TimeStepSec);
        var gen = ws.CellGeneration;

        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                var idx = (r * cols) + c;
                var center = GetCellCenter(ws, idx);
                ref var cell = ref ws.Cells[idx];
                cell.Generation = gen;
                cell.IsWalkable = domain.CellIntersectsWalkable(center, cellRadius, nowSec)
                    && (domain.Arena.Kind != ArenaBoundsKind.Composite || CellMayBeWalkable(domain.Arena, center, res * 0.5f));
                cell.HazardMask = 0UL;
                cell.SafeTimeMask = ulong.MaxValue;
                cell.IsAmbiguous = false;
                cell.IntervalCount = 0;
                cell.IntervalsBuilt = false;
            }
        }

        var hasObstacleDomain = domain.Arena.Kind == ArenaBoundsKind.Composite || domain.FloorGrid is { HasData: true };
        var hazardCount = Math.Min(ws.ActiveHazardCount, 64);
        for (var hIdx = 0; hIdx < hazardCount; hIdx++)
        {
            ref readonly var h = ref ws.Hazards[hIdx];
            var isStartOccupiedStaticDelayed = hasObstacleDomain
                && !h.IsMovingOrRotating
                && h.Kind != HazardKind.KnockbackPreImage
                && !h.IsInvertedSafeZone
                && h.StartSec > nowSec + 1e-4f
                && (h.SignedDistanceAt(selfPos, h.StartSec) - cfg.SafetyMarginYalms) < 0f;
            var blockFromSec = isStartOccupiedStaticDelayed
                ? h.StartSec
                : (h.StartSec - cfg.SnapshotCushionSec);
            var startBit = Math.Clamp((int)MathF.Floor(MathF.Max(0f, blockFromSec - nowSec) / dt), 0, TimeBitCount - 1);
            var endBit = Math.Clamp((int)MathF.Ceiling(MathF.Max(0f, h.EndSec - nowSec) / dt), 0, TimeBitCount - 1);
            var blockedMask = endBit >= startBit ? BuildRangeMask(startBit, endBit) : 0UL;
            var inverted = h.IsInvertedSafeZone;
            var expand = cfg.SafetyMarginYalms + cellRadius;
            if (inverted && h.IsMovingOrRotating)
            {
                // 覆盖生效前和失效后的相邻采样时段。
                var overhang = MathF.Max(h.StartSec - (nowSec + startBit * dt), (nowSec + endBit * dt) - h.EndSec);
                expand += h.LinearVelocity.Length() * MathF.Max(0f, overhang);
            }
            h.ComputeAabb(out var hMin, out var hMax, expand);
            var c0 = Math.Clamp((int)MathF.Floor((hMin.X - min.X) / res), 0, cols - 1);
            var c1 = Math.Clamp((int)MathF.Floor((hMax.X - min.X) / res), 0, cols - 1);
            var r0 = Math.Clamp((int)MathF.Floor((hMin.Y - min.Y) / res), 0, rows - 1);
            var r1 = Math.Clamp((int)MathF.Floor((hMax.Y - min.Y) / res), 0, rows - 1);
            var hBit = 1UL << hIdx;

            var lastRow = inverted ? rows - 1 : r1;
            var lastCol = inverted ? cols - 1 : c1;
            for (var r = inverted ? 0 : r0; r <= lastRow; r++)
            {
                for (var c = inverted ? 0 : c0; c <= lastCol; c++)
                {
                    var idx = (r * cols) + c;
                    ref var cell = ref ws.Cells[idx];
                    if (!cell.IsWalkable)
                        continue;

                    cell.HazardMask |= hBit;
                    if (endBit < startBit)
                        continue;

                    // 移动期间，安全区外侧始终不可通行。
                    if (inverted && (c < c0 || c > c1 || r < r0 || r > r1))
                    {
                        cell.SafeTimeMask &= ~blockedMask;
                        continue;
                    }

                    var center = GetCellCenter(ws, idx);
                    var evalPos = domain.ContainsWalkable(center, nowSec)
                        ? center
                        : domain.ClampWalkable(center, nowSec);

                    if (h.IsMovingOrRotating && endBit > startBit)
                    {
                        // 动态旋转/移动危险：按扫掠弧长/位移自适应子采样（零堆分配）。
                        var winStart = nowSec + (startBit * dt);
                        var winEnd = nowSec + (endBit * dt);
                        var span = winEnd - winStart;
                        var linearSweep = h.LinearVelocity.Length() * span;
                        var angRadius = Math.Clamp(h.Kind == HazardKind.Polygon ? h.Param1 : MathF.Max(h.Param1, Vector2.Distance(evalPos, h.Origin)), 0f, 60f);
                        var totalSweep = linearSweep + (MathF.Abs(h.AngularVelocityRadPerSec) * span * angRadius);
                        var stepDist = MathF.Max(0.25f, cfg.SafetyMarginYalms);
                        var subSamples = Math.Clamp((int)MathF.Ceiling(totalSweep / stepDist) + 1, 4, 24);
                        var halfWidthSec = MathF.Max(dt * 0.5f, span / (2f * (subSamples - 1)));
                        for (var s = 0; s < subSamples; s++)
                        {
                            var sampleSec = winStart + (span * (s / (float)(subSamples - 1)));
                            var sampleSdf = h.SignedDistanceAt(evalPos, sampleSec) - cfg.SafetyMarginYalms;
                            if (float.IsNaN(sampleSdf) || sampleSdf < 0f)
                            {
                                var subStart = Math.Clamp((int)MathF.Floor(MathF.Max(0f, sampleSec - halfWidthSec - nowSec) / dt), startBit, endBit);
                                var subEnd = Math.Clamp((int)MathF.Ceiling(MathF.Max(0f, sampleSec + halfWidthSec - nowSec) / dt), startBit, endBit);
                                cell.SafeTimeMask &= ~BuildRangeMask(subStart, subEnd);
                            }
                            else if (sampleSdf <= cellRadius)
                            {
                                cell.IsAmbiguous = true;
                            }
                        }
                    }
                    else
                    {
                        var midSec = nowSec + (((startBit + endBit) * 0.5f) * dt);
                        var sdf = h.SignedDistanceAt(evalPos, midSec) - cfg.SafetyMarginYalms;
                        if (h.Kind == HazardKind.KnockbackPreImage && sdf >= 0f)
                        {
                            var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in h, evalPos);
                            var landingSdf = EvaluateLandingHazardsMinSdf(ws, evalPos, landing, h.StartSec, cfg);
                            if (landingSdf < sdf)
                                sdf = landingSdf;
                        }
                        if (sdf < 0f)
                        {
                            cell.SafeTimeMask &= ~blockedMask;
                        }
                        else if (sdf <= cellRadius)
                        {
                            cell.IsAmbiguous = true;
                        }
                    }
                }
            }
        }
    }

    private static bool CellMayBeWalkable(in ArenaBounds arena, Vector2 center, float halfSize)
    {
        var parts = arena.Holes.AsSpan();
        if (parts.Length < 2 || parts[0].Kind != ArenaBoundsKind.Rect || parts[0].RotationRadians != 0f)
            return true;

        // 先将方格裁剪到内缩后的轴对齐外框内，再检验圆角矩形空洞是否连最远角点都完全覆盖。
        ref readonly var outer = ref parts[0];
        var extent = Vector2.Max(Vector2.Zero, new Vector2(outer.Param1, outer.Param2) - new Vector2(outer.PlayerEdgeInsetYalms));
        var min = Vector2.Max(center - new Vector2(halfSize), outer.Center - extent);
        var max = Vector2.Min(center + new Vector2(halfSize), outer.Center + extent);
        if (min.X > max.X || min.Y > max.Y)
            return false;

        var mid = (min + max) * 0.5f;
        for (var i = 1; i < parts.Length; i++)
        {
            ref readonly var hole = ref parts[i];
            if (hole.Kind != ArenaBoundsKind.Rect || hole.RotationRadians != 0f)
                continue;

            // 仅当单个空洞覆盖裁剪区域最远角点时排除整格；切线贴边保持可通行。
            var farthest = new Vector2(mid.X < hole.Center.X ? min.X : max.X, mid.Y < hole.Center.Y ? min.Y : max.Y);
            var offset = Vector2.Abs(farthest - hole.Center);
            if (offset.X - hole.Param1 >= arena.PlayerEdgeInsetYalms || offset.Y - hole.Param2 >= arena.PlayerEdgeInsetYalms)
                continue;
            if (hole.SignedDistanceInside(farthest, applyPlayerInset: false) > -arena.PlayerEdgeInsetYalms)
                return false;
        }
        return true;
    }

    public static bool Search(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 startPos,
        in GoalSpec goal,
        float speed,
        float nowSec,
        in SolverConfig cfg,
        out int goalNodeIndex,
        out int expandedNodes,
        float earliestThreatSec = float.PositiveInfinity,
        bool hasPrevTarget = false,
        Vector2 prevTarget = default,
        bool enforceJointHorizon = false)
    {
        var emptyHard = HardConstraintBuffer.Empty;
        var inactiveValue = CombatValueField.None;
        return Search(
            ws, in domain, startPos, in goal, in emptyHard, in inactiveValue,
            useLayeredObjective: false, inActiveStationAnchor: goal.IsInActiveStationAnchor,
            speed, nowSec, in cfg, out goalNodeIndex, out expandedNodes,
            earliestThreatSec, hasPrevTarget, prevTarget, enforceJointHorizon);
    }

    public static bool Search(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 startPos,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        bool inActiveStationAnchor,
        float speed,
        float nowSec,
        in SolverConfig cfg,
        out int goalNodeIndex,
        out int expandedNodes,
        float earliestThreatSec = float.PositiveInfinity,
        bool hasPrevTarget = false,
        Vector2 prevTarget = default,
        bool enforceJointHorizon = false)
    {
        ws.BeginSippSearch();
        goalNodeIndex = -1;
        expandedNodes = 0;

        if (!TryPosToCell(ws, startPos, out var startCell))
            return false;

        var heuristicGoal = useLayeredObjective && !hardConstraints.IsEmpty ? hardConstraints.PrimaryGoal : goal;
        Span<Vector2> losHeuristicTargets = stackalloc Vector2[8];
        var losTargetCount = 0;
        if (heuristicGoal.Kind == GoalKind.None && ws.ActiveHazardCount > 0)
        {
            Span<Vector2> tempBuf = stackalloc Vector2[8];
            var losMargin = cfg.SafetyMarginYalms + 0.35f;
            for (var hi = 0; hi < ws.ActiveHazardCount && losTargetCount < losHeuristicTargets.Length; hi++)
            {
                ref readonly var h = ref ws.Hazards[hi];
                if (h.Kind != HazardKind.LineOfSight)
                    continue;
                var evalSec = MathF.Max(h.StartSec, nowSec);
                if (h.EndSec <= nowSec || h.SignedDistanceAt(startPos, evalSec) >= cfg.SafetyMarginYalms)
                    continue;
                var candCount = h.EmitEscapeProjections(startPos, losMargin, tempBuf);
                for (var ci = 0; ci < candCount && losTargetCount < losHeuristicTargets.Length; ci++)
                {
                    var cand = tempBuf[ci];
                    if (domain.ContainsWalkable(cand, nowSec) && h.SignedDistanceAt(cand, evalSec) >= cfg.SafetyMarginYalms)
                        losHeuristicTargets[losTargetCount++] = cand;
                }
            }
        }
        ReadOnlySpan<Vector2> activeLosTargets = losHeuristicTargets[..losTargetCount];
        EnsureIntervals(ws, startCell, cfg);
        var startInterval = FindContainingInterval(ws, startCell, 0f);
        var startIdx = AllocateNode(ws, startCell, startInterval, 0f, 0f, 0f, ComputeHeuristic(ws, startCell, in heuristicGoal, in combatValue, activeLosTargets), -1);
        if (startIdx < 0)
            return false;

        ws.HeapPush(startIdx, ws.SippNodes[startIdx].FCost);
        var bestGoalNode = -1;
        var bestGoalScore = float.PositiveInfinity;
        var bestGoalGCost = float.PositiveInfinity;
        var bestGoalFullySatisfied = false;
        var stepDistBase = ws.GridResolution;
        var maxNodes = Math.Clamp(cfg.MaxSippExpandedNodes, 64, SolverWorkspace.MaxSippNodes);
        var hasObstacleDomain = domain.Arena.Kind == ArenaBoundsKind.Composite || domain.FloorGrid is { HasData: true };
        var stage0RefEndSec = float.IsFinite(earliestThreatSec) ? earliestThreatSec + 0.1f : nowSec + cfg.TerminalDwellSec;

        while (ws.OpenHeapCount > 0 && expandedNodes < maxNodes)
        {
            var entry = ws.HeapPop();
            var curIdx = entry.NodeIndex;
            if (ws.SippNodes[curIdx].Closed)
                continue;
            ws.SippNodes[curIdx].Closed = true;
            expandedNodes++;

            var cur = ws.SippNodes[curIdx];
            // 命中完全满足硬约束与攻击环的目标后，继续展开完当前距离壳层以便贴边软代价与前瞻选择更优邻格；
            // 未命中完全满足目标前不得提前截断，确保大毒池远端锚点与绕障入近战环均能搜到（仍受 maxNodes 封顶）。
            if (bestGoalFullySatisfied && cur.GCost > bestGoalGCost + ws.GridResolution)
                break;

            var curCenter = GetCellCenter(ws, cur.CellIndex);
            var curEnd = cur.IntervalId == 255
                ? cur.ArrivalTimeSec + cfg.TimeStepSec
                : GetInterval(ws, cur.CellIndex, cur.IntervalId).EndSec;

            // 终止判定：当前格已满足目标且在整个威胁与驻留视界内安全（避免把即将命中的起点格或邻格误判安全）。
            var arrivalAbsSec = nowSec + cur.ArrivalTimeSec;
            var horizonFloorSec = enforceJointHorizon
                ? MathF.Max(MathF.Max(0.1f, cfg.TerminalDwellSec), (nowSec + cfg.L0HorizonSafeSec) - arrivalAbsSec)
                : MathF.Max(0.1f, cfg.TerminalDwellSec);
            var evalHorizonSec = float.IsFinite(earliestThreatSec) && earliestThreatSec > arrivalAbsSec
                ? MathF.Max(horizonFloorSec, (earliestThreatSec - arrivalAbsSec) + 0.1f)
                : horizonFloorSec;
            var requiredDwellSec = MathF.Min(cfg.TerminalDwellSec, 0.5f);
            if (enforceJointHorizon && nowSec + cfg.L0HorizonSafeSec > arrivalAbsSec)
                requiredDwellSec = MathF.Max(requiredDwellSec, (nowSec + cfg.L0HorizonSafeSec) - arrivalAbsSec);
            if (float.IsFinite(earliestThreatSec) && earliestThreatSec > arrivalAbsSec)
                requiredDwellSec = MathF.Max(requiredDwellSec, (earliestThreatSec - arrivalAbsSec) + 0.1f);
            var dwellOk = cur.IntervalId != 255 && (curEnd - cur.ArrivalTimeSec) >= requiredDwellSec;

            // Stage 0 避险不变量：若存在迫使离场的未来最早威胁（earliestThreatSec > nowSec），
            // 合法的 Stage 0 安全落点必须在 earliestThreatSec 之前抵达，硬拒绝晚到目标。
            // 对无等待粗栅格节点放宽少量拉直余量，避免阶梯折线长度误杀连续可达落点（最终仍由 L2 连续路径校验把关）。
            var hasNoWait = cur.ArrivalTimeSec <= (cur.GCost / speed) + 0.05f;
            var coarseArrivalSlackSec = hasObstacleDomain && hasNoWait
                ? MathF.Max(0.05f, MathF.Min(0.45f, (1.5f * ws.GridResolution) / speed))
                : 0.05f;
            var arrivedAfterEarliestThreat = float.IsFinite(earliestThreatSec)
                && earliestThreatSec > nowSec + 0.05f
                && arrivalAbsSec > earliestThreatSec + coarseArrivalSlackSec;

            if (!arrivedAfterEarliestThreat && dwellOk && ws.Cells[cur.CellIndex].IsWalkable
                && TryEvaluateTerminal(ws, in domain, curCenter, arrivalAbsSec, evalHorizonSec, in cfg, out var terminal, out var minSdf))
            {
                var hysteresisRadius = MathF.Max(0.75f, ws.GridResolution * 0.8f);
                var hysteresisBonus = hasPrevTarget && Vector2.Distance(terminal, prevTarget) <= hysteresisRadius ? 0.35f : 0f;
                var goalSatisfied = useLayeredObjective
                    ? hardConstraints.IsAllSatisfiedAt(terminal, inActiveStationAnchor, arrivalAbsSec)
                    : (goal.Kind == GoalKind.None || goal.IsSatisfiedAt(terminal, inActiveStationAnchor));
                var fullySatisfied = goalSatisfied
                    && (!combatValue.IsActive || combatValue.IsWithinAttackRange(terminal));

                var hardPen = useLayeredObjective || combatValue.IsActive
                    ? hardConstraints.EvaluatePenalty(terminal, inActiveStationAnchor, arrivalAbsSec)
                    : 0f;
                var baseScore = useLayeredObjective || combatValue.IsActive
                    ? hardPen + (combatValue.IsActive
                        ? combatValue.EvaluateCost(terminal, startPos, minSdf, stage1CostToGo: 0f, pathLengthOverrideYalms: cur.GCost)
                        : cur.GCost) - hysteresisBonus
                    : cur.GCost + goal.EvaluateCost(terminal, startPos, minSdf, extraPenalty: 0f) + (goalSatisfied ? 0f : 2f) - hysteresisBonus;

                var score = baseScore;
                // 已验证 CombatValueField.EvaluateCost 与 GoalSpec.EvaluateCost 对 ctg >= 0 单调非减；
                // 若乐观下界（ctg = 0）已无法超越当前最优解，直接跳过昂贵的双步前瞻计算。
                if (ws.ActiveFutureHazardCount > 0 && !(bestGoalNode >= 0 && baseScore >= bestGoalScore))
                {
                    var ctg = MultiWaveLookahead.ComputeTwoStepCostToGo(ws, in domain, terminal, arrivalAbsSec, stage0RefEndSec, in combatValue, in cfg);
                    if (ctg > 0f && float.IsFinite(ctg))
                    {
                        if (useLayeredObjective || combatValue.IsActive)
                        {
                            var cvCost = combatValue.IsActive
                                ? combatValue.EvaluateCost(terminal, startPos, minSdf, ctg, pathLengthOverrideYalms: cur.GCost)
                                : cur.GCost + (MultiWaveLookahead.DefaultStage1CostToGoWeight * ctg);
                            score = hardPen + cvCost - hysteresisBonus;
                        }
                        else
                        {
                            var ctgPenalty = MultiWaveLookahead.DefaultStage1CostToGoWeight * ctg;
                            score = cur.GCost + goal.EvaluateCost(terminal, startPos, minSdf, ctgPenalty) + (goalSatisfied ? 0f : 2f) - hysteresisBonus;
                        }
                    }
                }

                if (score < bestGoalScore)
                {
                    bestGoalScore = score;
                    bestGoalNode = curIdx;
                    bestGoalFullySatisfied = fullySatisfied;
                }
                if (cur.GCost > 0f && fullySatisfied && cur.GCost < bestGoalGCost)
                    bestGoalGCost = cur.GCost;
            }

            var cx = cur.CellIndex % ws.GridCols;
            var cz = cur.CellIndex / ws.GridCols;
            var curWalkable = ws.Cells[cur.CellIndex].IsWalkable;
            var curOutsideSigned = !curWalkable && !domain.Arena.IsUnbounded
                ? domain.Arena.SignedDistanceInside(curCenter, applyPlayerInset: false)
                : float.NegativeInfinity;
            var curEscapeSdf = 0f;
            var curEscapeMask = 0UL;
            if (cur.IntervalId == 255 || !curWalkable)
            {
                var curEvalPos = curWalkable && !domain.ContainsWalkable(curCenter, arrivalAbsSec)
                    ? domain.ClampWalkable(curCenter, arrivalAbsSec)
                    : curCenter;
                EvaluateInstantHazardState(ws, curEvalPos, arrivalAbsSec, cfg, out curEscapeSdf, out curEscapeMask);
            }

            for (var k = 0; k < NeighborOffsets.Length; k++)
            {
                var (dx, dz, scale) = NeighborOffsets[k];
                var nx = cx + dx;
                var nz = cz + dz;
                if ((uint)nx >= (uint)ws.GridCols || (uint)nz >= (uint)ws.GridRows)
                    continue;

                var nextCell = (nz * ws.GridCols) + nx;
                if (ws.IsEdgeBlocked(cur.CellIndex, nextCell))
                    continue;

                var nextCenter = GetCellCenter(ws, nextCell);
                if (!ws.Cells[nextCell].IsWalkable)
                {
                    if (!curWalkable && !domain.Arena.IsUnbounded)
                    {
                        var nextOutsideSigned = domain.Arena.SignedDistanceInside(nextCenter, applyPlayerInset: false);
                        if (nextOutsideSigned > curOutsideSigned + 0.10f)
                        {
                            var floorOk = domain.FloorGrid is not { HasData: true } fg
                                || (fg.GetCellState(nextCenter) != DynamicFloorCellState.Blocked
                                    && fg.IsSegmentClearOfTerrain(
                                        curCenter,
                                        nextCenter,
                                        domain.Arena.IsUnbounded && domain.LearnedDeathwall.IsUnbounded,
                                        allowExitStartBlocked: true));
                            if (floorOk)
                            {
                                var retMoveSec = (stepDistBase * scale) / speed;
                                var retArrive = cur.ArrivalTimeSec + retMoveSec;
                                EvaluateInstantHazardState(ws, nextCenter, nowSec + retArrive, cfg, out _, out var nextMask);
                                if ((nextMask & ~curEscapeMask) == 0UL)
                                {
                                    var retGCost = cur.GCost + (stepDistBase * scale) + 0.5f;
                                    var retKeySlot = nextCell * SolverWorkspace.MaxIntervalsPerCell;
                                    if (ws.CellIntervalNodeGen[retKeySlot] != ws.SearchGeneration
                                        || ws.SippNodes[ws.CellIntervalNodeIndex[retKeySlot]].GCost > retGCost)
                                    {
                                        var hRet = ComputeHeuristic(ws, nextCell, in heuristicGoal, in combatValue, activeLosTargets);
                                        var retNodeIdx = AllocateNode(ws, nextCell, 255, retArrive, cur.ArrivalTimeSec, retGCost, retGCost + hRet, curIdx);
                                        if (retNodeIdx >= 0)
                                        {
                                            ws.CellIntervalNodeGen[retKeySlot] = ws.SearchGeneration;
                                            ws.CellIntervalNodeIndex[retKeySlot] = retNodeIdx;
                                            ws.HeapPush(retNodeIdx, retGCost + hRet);
                                        }
                                    }
                                }
                            }
                        }
                    }
                    continue;
                }

                if (curWalkable && dx != 0 && dz != 0)
                {
                    var blockedX = !ws.Cells[(cz * ws.GridCols) + nx].IsWalkable;
                    var blockedZ = !ws.Cells[(nz * ws.GridCols) + cx].IsWalkable;
                    if (blockedX && blockedZ)
                        continue;
                    // 避免在斜穿实体箱角的对角边上消耗走廊重试预算。
                    if ((blockedX || blockedZ) && domain.Arena.Kind == ArenaBoundsKind.Composite
                        && AnalyticRefiner.CrossesRectangularHole(domain.Arena,
                            domain.Arena.ClampInside(curCenter), domain.Arena.ClampInside(nextCenter)))
                        continue;
                }

                if (domain.FloorGrid is { HasData: true } activeFg
                    && !activeFg.IsSegmentClearOfTerrain(
                        curCenter,
                        nextCenter,
                        domain.Arena.IsUnbounded && domain.LearnedDeathwall.IsUnbounded,
                        allowExitStartBlocked: !curWalkable))
                {
                    continue;
                }

                if (domain.IsBlockedBySoftObstacle(curCenter, nextCenter, nowSec + cur.ArrivalTimeSec))
                    continue;

                var stepDist = hasObstacleDomain && curIdx == startIdx
                    ? MathF.Max(
                        0.05f,
                        MathF.Min(
                            stepDistBase * scale,
                            Vector2.Distance(
                                startPos,
                                domain.ContainsWalkable(nextCenter, nowSec) ? nextCenter : domain.ClampWalkable(nextCenter, nowSec))))
                    : (stepDistBase * scale);
                var moveSec = stepDist / speed;
                EnsureIntervals(ws, nextCell, cfg);
                var intervalCount = ws.Cells[nextCell].IntervalCount;

                // 起点深陷大范围持续毒池时，邻格可能均无安全区间：允许沿已踩中危险的 SDF 递增方向向外脱困，严禁踏入新危险。
                if (cur.IntervalId == 255 && intervalCount == 0)
                {
                    var escArrive = cur.ArrivalTimeSec + moveSec;
                    var escAbsSec = nowSec + escArrive;
                    var nextEvalPos = domain.ContainsWalkable(nextCenter, escAbsSec)
                        ? nextCenter
                        : domain.ClampWalkable(nextCenter, escAbsSec);
                    EvaluateInstantHazardState(ws, nextEvalPos, escAbsSec, cfg, out var nextEscapeSdf, out var nextEscapeMask);
                    if ((nextEscapeMask & ~curEscapeMask) == 0UL && nextEscapeSdf > curEscapeSdf + 0.10f)
                    {
                        var escGCost = cur.GCost + stepDist + 0.5f;
                        var escKeySlot = nextCell * SolverWorkspace.MaxIntervalsPerCell;
                        if (ws.CellIntervalNodeGen[escKeySlot] != ws.SearchGeneration
                            || ws.SippNodes[ws.CellIntervalNodeIndex[escKeySlot]].GCost > escGCost)
                        {
                            var hEsc = ComputeHeuristic(ws, nextCell, in heuristicGoal, in combatValue, activeLosTargets);
                            var escNodeIdx = AllocateNode(ws, nextCell, 255, escArrive, cur.ArrivalTimeSec, escGCost, escGCost + hEsc, curIdx);
                            if (escNodeIdx >= 0)
                            {
                                ws.CellIntervalNodeGen[escKeySlot] = ws.SearchGeneration;
                                ws.CellIntervalNodeIndex[escKeySlot] = escNodeIdx;
                                ws.HeapPush(escNodeIdx, escGCost + hEsc);
                            }
                        }
                    }
                    continue;
                }

                // 当前处于危险格（IntervalId == 255）时禁止原地等待危险结算后再出发，必须立即向安全邻格移动。
                var maxDepart = cur.IntervalId == 255
                    ? cur.ArrivalTimeSec + 0.05f
                    : curEnd;
                for (byte iv = 0; iv < intervalCount; iv++)
                {
                    var safeIv = GetInterval(ws, nextCell, iv);
                    // 当前处于安全格（IntervalId != 255）时：
                    // - 若当前格安全区间足够等待至 safeIv.StartSec（safeIv.StartSec <= maxDepart），须等到 safeIv.StartSec 再出发，
                    //   避免提前跨入仍在结算的危险边界（Armadillo 15592 / Demon Tome 3989）；
                    // - 若当前格在 safeIv.StartSec 前就会失效（紧凑交替机制，如 m8s/m5s/m4s 38378），
                    //   保留 safeIv.StartSec - moveSec 以衔接逃生，不被整条剪枝；
                    // - 自身已身处危险格（IntervalId == 255）脱困时同样保留 safeIv.StartSec - moveSec。
                    var earliestDepart = cur.IntervalId == 255
                        ? MathF.Max(cur.ArrivalTimeSec, safeIv.StartSec - moveSec)
                        : (safeIv.StartSec <= maxDepart
                            ? MathF.Max(cur.ArrivalTimeSec, safeIv.StartSec)
                            : MathF.Max(cur.ArrivalTimeSec, safeIv.StartSec - moveSec));
                    if (earliestDepart > maxDepart)
                        continue;

                    var arrive = earliestDepart + moveSec;
                    if (arrive > safeIv.EndSec)
                        continue;

                    var ambigPenalty = ws.Cells[nextCell].IsAmbiguous ? 0.35f : 0f;
                    var waitDelta = earliestDepart - cur.ArrivalTimeSec;
                    var waitPenaltyRate = combatValue.IsActive && combatValue.HasCombatTarget && !combatValue.IsWithinAttackRange(curCenter)
                        ? 5.0f
                        : 0.25f;
                    var gCost = cur.GCost + stepDist + (waitDelta * waitPenaltyRate) + ambigPenalty;
                    var keySlot = (nextCell * SolverWorkspace.MaxIntervalsPerCell) + iv;
                    if (ws.CellIntervalNodeGen[keySlot] == ws.SearchGeneration)
                    {
                        ref readonly var existing = ref ws.SippNodes[ws.CellIntervalNodeIndex[keySlot]];
                        var strictlyCheaper = gCost < existing.GCost - 1e-4f;
                        var meaningfullyEarlier = arrive < existing.ArrivalTimeSec - 0.05f && gCost <= existing.GCost + 0.5f;
                        if (!strictlyCheaper && !meaningfullyEarlier)
                            continue;
                    }

                    var h = ComputeHeuristic(ws, nextCell, in heuristicGoal, in combatValue, activeLosTargets);
                    var nextNodeIdx = AllocateNode(ws, nextCell, iv, arrive, earliestDepart, gCost, gCost + h, curIdx);
                    if (nextNodeIdx >= 0)
                    {
                        ws.CellIntervalNodeGen[keySlot] = ws.SearchGeneration;
                        ws.CellIntervalNodeIndex[keySlot] = nextNodeIdx;
                        ws.HeapPush(nextNodeIdx, gCost + h);
                    }
                }
            }
        }

        goalNodeIndex = bestGoalNode;
        return bestGoalNode >= 0;
    }

    public static int ExtractCorridor(SolverWorkspace ws, int goalNodeIndex)
    {
        var count = 0;
        var idx = goalNodeIndex;
        while (idx >= 0 && count < SolverWorkspace.MaxCorridorLength)
        {
            var node = ws.SippNodes[idx];
            ws.CorridorCells[count] = node.CellIndex;
            ws.CorridorArrivalTimes[count] = node.ArrivalTimeSec;
            ws.CorridorDepartTimes[count] = node.DepartFromParentSec;
            count++;
            idx = node.ParentNodeIndex;
        }

        for (int l = 0, r = count - 1; l < r; l++, r--)
        {
            (ws.CorridorCells[l], ws.CorridorCells[r]) = (ws.CorridorCells[r], ws.CorridorCells[l]);
            (ws.CorridorArrivalTimes[l], ws.CorridorArrivalTimes[r]) = (ws.CorridorArrivalTimes[r], ws.CorridorArrivalTimes[l]);
            (ws.CorridorDepartTimes[l], ws.CorridorDepartTimes[r]) = (ws.CorridorDepartTimes[r], ws.CorridorDepartTimes[l]);
        }

        ws.CorridorLength = count;
        return count;
    }

    public static Vector2 GetCellCenter(SolverWorkspace ws, int cellIndex)
    {
        var c = cellIndex % ws.GridCols;
        var r = cellIndex / ws.GridCols;
        return new Vector2(ws.GridOrigin.X + ((c + 0.5f) * ws.GridResolution), ws.GridOrigin.Y + ((r + 0.5f) * ws.GridResolution));
    }

    private static bool TryPosToCell(SolverWorkspace ws, Vector2 pos, out int cellIndex)
    {
        var c = Math.Clamp((int)MathF.Floor((pos.X - ws.GridOrigin.X) / ws.GridResolution), 0, ws.GridCols - 1);
        var r = Math.Clamp((int)MathF.Floor((pos.Y - ws.GridOrigin.Y) / ws.GridResolution), 0, ws.GridRows - 1);
        cellIndex = (r * ws.GridCols) + c;
        return (uint)cellIndex < (uint)(ws.GridCols * ws.GridRows);
    }

    private static void EnsureIntervals(SolverWorkspace ws, int cellIndex, in SolverConfig cfg)
    {
        ref var cell = ref ws.Cells[cellIndex];
        if (cell.IntervalsBuilt)
            return;

        cell.IntervalsBuilt = true;
        var mask = cell.SafeTimeMask;
        var dt = MathF.Max(0.1f, cfg.TimeStepSec);
        var baseIdx = cellIndex * SolverWorkspace.MaxIntervalsPerCell;
        byte count = 0;

        var bit = 0;
        while (bit < TimeBitCount && count < SolverWorkspace.MaxIntervalsPerCell)
        {
            while (bit < TimeBitCount && ((mask >> bit) & 1UL) == 0UL) bit++;
            if (bit >= TimeBitCount) break;
            var start = bit;
            while (bit < TimeBitCount && ((mask >> bit) & 1UL) != 0UL) bit++;
            var endSec = bit >= TimeBitCount ? 100f : bit * dt;
            ws.CellIntervals[baseIdx + count] = new SafeInterval(start * dt, endSec);
            count++;
        }

        cell.IntervalCount = count;
    }

    private static byte FindContainingInterval(SolverWorkspace ws, int cellIndex, float relTimeSec)
    {
        var count = ws.Cells[cellIndex].IntervalCount;
        var baseIdx = cellIndex * SolverWorkspace.MaxIntervalsPerCell;
        for (byte i = 0; i < count; i++)
        {
            var iv = ws.CellIntervals[baseIdx + i];
            if (relTimeSec >= iv.StartSec - 1e-4f && relTimeSec <= iv.EndSec)
                return i;
        }
        return 255;
    }

    private static SafeInterval GetInterval(SolverWorkspace ws, int cellIndex, byte iv) =>
        ws.CellIntervals[(cellIndex * SolverWorkspace.MaxIntervalsPerCell) + iv];

    private static int AllocateNode(SolverWorkspace ws, int cell, byte iv, float arrive, float depart, float g, float f, int parent)
    {
        if (ws.SippNodeCount >= SolverWorkspace.MaxSippNodes)
            return -1;
        var idx = ws.SippNodeCount++;
        ws.SippNodes[idx] = new SippNode
        {
            SearchGeneration = ws.SearchGeneration, CellIndex = cell, IntervalId = iv,
            ArrivalTimeSec = arrive, DepartFromParentSec = depart,
            GCost = g, FCost = f, ParentNodeIndex = parent, Closed = false
        };
        return idx;
    }

    private static float ComputeHeuristic(SolverWorkspace ws, int cellIndex, in GoalSpec goal, in CombatValueField combatValue, ReadOnlySpan<Vector2> losTargets)
    {
        if (goal.Kind is GoalKind.PointAnchor or GoalKind.SoakDisk)
            return Vector2.Distance(GetCellCenter(ws, cellIndex), goal.TargetPosition);
        if (goal.Kind == GoalKind.StayOutside)
            return MathF.Max(0f, goal.MinRangeYalms - Vector2.Distance(GetCellCenter(ws, cellIndex), goal.TargetPosition));
        if (goal.Kind == GoalKind.None && !losTargets.IsEmpty)
        {
            var center = GetCellCenter(ws, cellIndex);
            var minDist = float.PositiveInfinity;
            for (var i = 0; i < losTargets.Length; i++)
            {
                var d = Vector2.Distance(center, losTargets[i]);
                if (d < minDist)
                    minDist = d;
            }
            return minDist;
        }
        if (combatValue.IsActive && combatValue.HasCombatTarget)
            return MathF.Max(0f, Vector2.Distance(GetCellCenter(ws, cellIndex), combatValue.TargetPositionXZ) - combatValue.EffectiveMaxAttackRangeYalms);
        return 0f;
    }

    private static bool TryEvaluateTerminal(
        SolverWorkspace ws, in WalkableDomain domain, Vector2 center, float fromSec, float horizonSec,
        in SolverConfig cfg, out Vector2 pos, out float minSdf)
    {
        // 部分被遮挡的格子仍允许通行，但终端安全与约束校验须使用与走廊精化一致的投影落点。
        pos = domain.ClampWalkable(center, fromSec);
        minSdf = float.PositiveInfinity;
        if (!domain.ContainsWalkable(pos, fromSec))
            return false;

        var toSec = fromSec + MathF.Max(0.1f, horizonSec);
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= fromSec || h.StartSec - cfg.SnapshotCushionSec > toSec)
                continue;

            var winStart = MathF.Max(fromSec, h.StartSec);
            var winEnd = MathF.Min(toSec, h.EndSec);
            if (h.IsMovingOrRotating && winEnd > winStart + 1e-4f)
            {
                minSdf = MathF.Min(minSdf, HazardSweep.EvaluateMinSdf(in h, pos, winStart, winEnd, cfg.SafetyMarginYalms) - cfg.SafetyMarginYalms);
                continue;
            }

            var evalSec = MathF.Max(fromSec, MathF.Min(h.StartSec, toSec));
            var instantSdf = h.SignedDistanceAt(pos, evalSec) - cfg.SafetyMarginYalms;
            minSdf = float.IsNaN(instantSdf) ? float.NegativeInfinity : MathF.Min(minSdf, instantSdf);

            if (h.Kind == HazardKind.KnockbackPreImage && h.StartSec >= fromSec - 0.1f && h.StartSec <= toSec)
            {
                var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in h, pos);
                var landingSdf = EvaluateLandingHazardsMinSdf(ws, pos, landing, h.StartSec, cfg);
                minSdf = MathF.Min(minSdf, landingSdf);
            }
        }
        return minSdf >= 0f;
    }

    internal static float EvaluateLandingHazardsMinSdf(SolverWorkspace ws, Vector2 startPos, Vector2 landing, float impactSec, in SolverConfig cfg)
    {
        var minSdf = float.PositiveInfinity;
        var winStart = MathF.Max(0f, impactSec - 0.10f);
        var winEnd = impactSec + 0.60f;
        var hasSlideSegment = Vector2.DistanceSquared(startPos, landing) > 1e-6f;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.EndSec <= winStart || h.StartSec > winEnd)
                continue;
            var hWinStart = MathF.Max(winStart, h.StartSec);
            var hWinEnd = MathF.Min(winEnd, h.EndSec);
            var sdf = HazardSweep.EvaluateMinSdf(in h, landing, hWinStart, hWinEnd, cfg.SafetyMarginYalms) - cfg.SafetyMarginYalms;
            minSdf = MathF.Min(minSdf, sdf);

            if (hasSlideSegment && KnockbackPreImage.BlocksTransitDuringKnockback(in h, impactSec))
            {
                var transitSdf = KnockbackPreImage.EvaluateTransitMinSdf(in h, startPos, landing, impactSec) - cfg.SafetyMarginYalms;
                minSdf = float.IsNaN(transitSdf) ? float.NegativeInfinity : MathF.Min(minSdf, transitSdf);
            }
        }
        return minSdf;
    }

    private static void EvaluateInstantHazardState(
        SolverWorkspace ws,
        Vector2 pos,
        float evalSec,
        in SolverConfig cfg,
        out float minSdf,
        out ulong hitMask)
    {
        minSdf = float.PositiveInfinity;
        hitMask = 0UL;
        var count = Math.Min(ws.ActiveHazardCount, 64);
        for (var i = 0; i < count; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= evalSec || h.StartSec - cfg.SnapshotCushionSec > evalSec)
                continue;
            var sdf = h.SignedDistanceAt(pos, evalSec) - cfg.SafetyMarginYalms;
            if (sdf < 0f)
                hitMask |= 1UL << i;
            if (sdf < minSdf)
                minSdf = sdf;
        }
    }

    private static ulong BuildRangeMask(int startBit, int endBit)
    {
        if (endBit - startBit >= 63)
            return ulong.MaxValue;
        var width = endBit - startBit + 1;
        return ((1UL << width) - 1UL) << startBit;
    }
}
