using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 多波连续 AOE 2-step Cost-to-Go 前瞻、Stage 0 ∩ Stage +1 候选生成与 L0/Aftermath/SIPP 同口径统一代价评估器（零堆分配）。
/// </summary>
internal static class MultiWaveLookahead
{
    /// <summary>火中取栗（Aftermath）允许的最大等待结算窗口（秒）。</summary>
    public const float AftermathMaxWaitSec = 2.2f;
    /// <summary>等待旧威胁结算后的最小安全净空缓冲（秒）。</summary>
    public const float AftermathClearanceBufferSec = 0.08f;
    /// <summary>等待时间在统一代价中的微小平局权重（确保无收益时不白等，有收益时果断等待）。</summary>
    public const float WaitTimeCostWeight = 0.15f;
    /// <summary>Stage +1 二次起跑切换的基础惩罚（消除无意义的来回折返）。</summary>
    private const float StageTransitionOverheadYalms = 0.75f;
    /// <summary>Stage +2 在 2-step Cost-to-Go 中的折扣因子。</summary>
    private const float Stage2Discount = 0.55f;
    /// <summary>Stage +1/+2 前瞻最大时间窗（秒）。</summary>
    private const float LookaheadWindowSec = 8.5f;
    /// <summary>同波次聚类宽容时间窗（秒）。</summary>
    private const float WaveClusterSpanSec = 1.35f;
    /// <summary>默认 Stage +1 Cost-to-Go 权重（未启用 CombatValueField 时使用）。</summary>
    public const float DefaultStage1CostToGoWeight = 0.85f;
    /// <summary>非炮台职业温和场边回避起始距离（yalms）。</summary>
    private const float GeneralOuterRimAvoidanceDistanceYalms = 3.0f;
    /// <summary>非炮台职业温和场边回避权重（每贴边 1y 等效代价，最高 1.8y）。</summary>
    private const float GeneralOuterRimAvoidanceWeight = 0.6f;

    /// <summary>
    /// 装载 Stage +1/+2 未来前瞻危险至 <see cref="SolverWorkspace.FutureHazards"/>（零堆分配），
    /// 同时兼容显式传入的 <paramref name="explicitFutureHazards"/> 与主危险数组中晚于 Stage 0 窗口的后续波次。
    /// </summary>
    public static int LoadFutureHazards(
        SolverWorkspace ws,
        ReadOnlySpan<HazardPrimitive> explicitFutureHazards,
        float nowSec,
        float stage0WindowEndSec,
        in TraversalStateSnapshot traversalState)
    {
        var count = 0;
        var maxLookaheadSec = nowSec + LookaheadWindowSec;

        for (var i = 0; i < explicitFutureHazards.Length && count < SolverWorkspace.MaxFutureHazards; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in explicitFutureHazards[i], nowSec, in traversalState, out var filtered))
                continue;
            if (filtered.Kind == HazardKind.KnockbackPreImage || filtered.StartSec > maxLookaheadSec)
                continue;
            ws.FutureHazards[count++] = filtered;
        }

        // 同时纳入主危险缓冲中显著晚于 Stage 0 窗口的后续波次（避免重复装入）。
        for (var i = 0; i < ws.ActiveHazardCount && count < SolverWorkspace.MaxFutureHazards; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.StartSec <= stage0WindowEndSec || h.StartSec > maxLookaheadSec)
                continue;

            var dup = false;
            for (var j = 0; j < count; j++)
            {
                ref readonly var e = ref ws.FutureHazards[j];
                var sameId = e.Id != 0 && e.Id == h.Id;
                var sameOriginAndTime = Vector2.DistanceSquared(e.Origin, h.Origin) <= 0.04f
                    && MathF.Abs(e.StartSec - h.StartSec) <= 0.1f;
                if ((sameId || sameOriginAndTime) && e.HasSameForecastOrientation(in h))
                {
                    dup = true;
                    break;
                }
            }
            if (!dup)
                ws.FutureHazards[count++] = h;
        }

        ws.ActiveFutureHazardCount = count;
        return count;
    }

    /// <summary>检测活跃危险中是否存在错峰多波或即将结算（&lt;= 2.2s）的火中取栗窗口。</summary>
    public static bool AnalyzeStaggeredWaves(
        SolverWorkspace ws,
        float nowSec,
        out bool hasExpiringAftermathCandidate)
    {
        hasExpiringAftermathCandidate = false;
        if (ws.ActiveHazardCount < 2)
            return ws.ActiveFutureHazardCount > 0;

        var minStart = float.PositiveInfinity;
        var maxStart = float.NegativeInfinity;
        var minEnd = float.PositiveInfinity;
        var maxEnd = float.NegativeInfinity;
        var expiringCount = 0;
        var laterCount = 0;

        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.StartSec < minStart) minStart = h.StartSec;
            if (h.StartSec > maxStart) maxStart = h.StartSec;
            if (h.EndSec < minEnd) minEnd = h.EndSec;
            if (h.EndSec > maxEnd) maxEnd = h.EndSec;

            if (h.EndSec > nowSec + 0.05f && h.EndSec <= nowSec + AftermathMaxWaitSec)
                expiringCount++;
            if (h.EndSec > nowSec + AftermathMaxWaitSec * 0.5f || h.StartSec > nowSec + 0.5f)
                laterCount++;
        }

        if (expiringCount > 0 && laterCount > 0 && (maxEnd - minEnd) >= 0.35f)
            hasExpiringAftermathCandidate = true;

        return hasExpiringAftermathCandidate
            || ws.ActiveFutureHazardCount > 0
            || (maxStart - minStart) >= 0.50f
            || (maxEnd - minEnd) >= 0.50f;
    }

    /// <summary>
    /// 对 Stage 0 安全候选点执行 2-step Cost-to-Go 前瞻评分（Stage +1 + 折扣 Stage +2，零堆分配）：
    /// 使 Stage 0 选点直接偏向下一波安全区交集，消除半场交替/钢铁月环/地火来回折返。
    /// </summary>
    public static float ComputeTwoStepCostToGo(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 stage0Pos,
        float stage0ArriveSec,
        float stage0RefEndSec,
        in CombatValueField combatValue,
        in SolverConfig cfg)
    {
        var futureCount = ws.ActiveFutureHazardCount;
        if (futureCount <= 0)
            return 0f;

        // 1. 定位 Stage +1 最早起始时刻 t1。
        var minWaveStart = MathF.Max(stage0ArriveSec, stage0RefEndSec - 0.10f);
        var t1 = float.PositiveInfinity;
        for (var i = 0; i < futureCount; i++)
        {
            ref readonly var fh = ref ws.FutureHazards[i];
            if (fh.EndSec <= minWaveStart)
                continue;
            var s = MathF.Max(minWaveStart, fh.StartSec);
            if (s < t1)
                t1 = s;
        }

        if (!float.IsFinite(t1))
            return 0f;

        var wave1WinEnd = t1 + WaveClusterSpanSec;
        var step1Cost = EvaluateSingleFutureWaveEscape(
            ws, in domain, stage0Pos, t1, wave1WinEnd, in combatValue, in cfg, out var step1Pos);

        // 2. 定位 Stage +2（若存在显著晚于 Stage +1 的后续波次）。
        var t2 = float.PositiveInfinity;
        for (var i = 0; i < futureCount; i++)
        {
            ref readonly var fh = ref ws.FutureHazards[i];
            if (fh.StartSec <= wave1WinEnd || fh.EndSec <= wave1WinEnd)
                continue;
            if (fh.StartSec < t2)
                t2 = fh.StartSec;
        }

        if (!float.IsFinite(t2))
            return step1Cost;

        var step2Cost = EvaluateSingleFutureWaveEscape(
            ws, in domain, step1Pos, t2, t2 + WaveClusterSpanSec, in combatValue, in cfg, out _);

        return step1Cost + (Stage2Discount * step2Cost);
    }

    /// <summary>向 Stage 0 候选缓冲补充 Stage 0 ∩ Stage +1 联合交集候选点（零堆分配）。</summary>
    public static int EmitStage0FutureIntersectionCandidates(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 selfPos,
        in CombatValueField combatValue,
        float nowSec,
        float escapeMargin,
        Span<Vector2> dest,
        int existingCount)
    {
        var futureCount = ws.ActiveFutureHazardCount;
        if (futureCount <= 0 || existingCount >= dest.Length)
            return existingCount;

        // 找 Stage +1 波次。
        var t1 = float.PositiveInfinity;
        for (var i = 0; i < futureCount; i++)
        {
            var s = ws.FutureHazards[i].StartSec;
            if (ws.FutureHazards[i].EndSec > nowSec && s < t1)
                t1 = s;
        }
        if (!float.IsFinite(t1))
            return existingCount;

        var wave1End = t1 + WaveClusterSpanSec;
        var count = existingCount;
        Span<Vector2> proj = stackalloc Vector2[8];
        Span<Vector2> stage0Proj = stackalloc Vector2[8];

        // A. 对已生成的 Stage 0 候选（前 12 个）若落入 Stage +1 危险区，将其投影出 Stage +1 再反投影出 Stage 0 危险。
        var seedLimit = Math.Min(existingCount, 12);
        for (var ci = 0; ci < seedLimit && count < dest.Length; ci++)
        {
            var seed = dest[ci];
            for (var fi = 0; fi < futureCount && count < dest.Length; fi++)
            {
                ref readonly var fh = ref ws.FutureHazards[fi];
                if (fh.EndSec <= t1 || fh.StartSec > wave1End)
                    continue;
                var fAtT = fh.AtTime(MathF.Max(t1, fh.StartSec));
                if (fAtT.SignedDistance(seed) >= escapeMargin)
                    continue;

                var pn = fAtT.EmitEscapeProjections(seed, escapeMargin, proj);
                for (var k = 0; k < pn && count < dest.Length; k++)
                {
                    var p = domain.ClampWalkable(proj[k], nowSec);
                    p = ProjectOutOfActiveStage0Hazards(ws, in domain, p, nowSec, escapeMargin, stage0Proj);
                    AddUniqueFinite(dest, ref count, p);
                }
            }
        }

        // B. 从玩家当前位置与战斗目标中心直接投影出 Stage +1 危险，再规避 Stage 0 危险，捕捉四象限/内外环交集。
        for (var fi = 0; fi < futureCount && count < dest.Length; fi++)
        {
            ref readonly var fh = ref ws.FutureHazards[fi];
            if (fh.EndSec <= t1 || fh.StartSec > wave1End)
                continue;
            var fAtT = fh.AtTime(MathF.Max(t1, fh.StartSec));
            var pn = fAtT.EmitEscapeProjections(selfPos, escapeMargin, proj);
            for (var k = 0; k < pn && count < dest.Length; k++)
            {
                var p = domain.ClampWalkable(proj[k], nowSec);
                p = ProjectOutOfActiveStage0Hazards(ws, in domain, p, nowSec, escapeMargin, stage0Proj);
                AddUniqueFinite(dest, ref count, p);
            }

            if (combatValue.IsActive && combatValue.HasCombatTarget && count < dest.Length)
            {
                var bn = fAtT.EmitEscapeProjections(combatValue.TargetPositionXZ, escapeMargin, proj);
                for (var k = 0; k < bn && count < dest.Length; k++)
                {
                    var p = domain.ClampWalkable(proj[k], nowSec);
                    p = ProjectOutOfActiveStage0Hazards(ws, in domain, p, nowSec, escapeMargin, stage0Proj);
                    AddUniqueFinite(dest, ref count, p);
                }
            }
        }

        return count;
    }

    /// <summary>同口径统一目标代价评估函数：供 L0 直线逃生、火中取栗（Aftermath）与 L1 SIPP/L2 精修共同竞价择优。</summary>
    public static float EvaluateUnifiedCost(
        Vector2 candidate,
        Vector2 selfPos,
        float pathLengthYalms,
        float waitDurationSec,
        float minHazardSdf,
        float stage1CostToGo,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in SolverConfig cfg,
        float nowSec,
        bool anyInStationAnchor,
        bool anyWithinSlidecast,
        float singleStepCap,
        float maxRatchetCap,
        float hysteresisBonus,
        out float combatValueCostOut,
        bool suppressOuterRimAvoidance = false)
    {
        var chordDist = Vector2.Distance(candidate, selfPos);
        var effPathLen = pathLengthYalms >= 0f ? pathLengthYalms : chordDist;
        var hasPrimaryAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var primaryAnchor);
        var inAnchor = hasPrimaryAnchor && primaryAnchor.Contains(candidate);
        var allowOuterRim = suppressOuterRimAvoidance
            || ShouldSuppressOuterRimAvoidance(in domain, in legacyGoal, in hardConstraints, in combatValue, useLayeredObjective);

        var turretExtra = 0f;
        if (cfg.TurretModeEnabled)
        {
            if (hasPrimaryAnchor && anyInStationAnchor && !inAnchor)
                turretExtra += primaryAnchor.LeaveCliffPenalty > 0f ? primaryAnchor.LeaveCliffPenalty : 50.0f;
            if (!inAnchor && !allowOuterRim && !domain.Arena.IsUnbounded)
            {
                var distToEdge = domain.Arena.SignedDistanceInside(candidate, applyPlayerInset: true);
                if (distToEdge < 5.0f)
                    turretExtra += 1.5f * (5.0f - distToEdge);
            }
            if (anyWithinSlidecast && effPathLen > singleStepCap)
                turretExtra += 15.0f;
            if (effPathLen > maxRatchetCap)
                turretExtra += 6.0f;
        }
        else if (!inAnchor && !allowOuterRim && !domain.Arena.IsUnbounded)
        {
            var distToEdge = domain.Arena.SignedDistanceInside(candidate, applyPlayerInset: true);
            if (distToEdge < GeneralOuterRimAvoidanceDistanceYalms)
                turretExtra += GeneralOuterRimAvoidanceWeight * (GeneralOuterRimAvoidanceDistanceYalms - distToEdge);
        }

        var waitCost = MathF.Max(0f, waitDurationSec) * WaitTimeCostWeight;

        if (!useLayeredObjective && !combatValue.IsActive)
        {
            var softScale = inAnchor ? player.ValueZones.ComputeMinEdgeSoftWeightScale(candidate, nowSec) : 1.0f;
            var evalGoal = cfg.TurretModeEnabled && hasPrimaryAnchor
                ? (inAnchor && softScale < 1.0f
                    ? legacyGoal with { IsInActiveStationAnchor = true, EdgeSoftWeight = legacyGoal.EdgeSoftWeight * softScale }
                    : legacyGoal with { IsInActiveStationAnchor = true })
                : legacyGoal;
            var pathDetourExtra = MathF.Max(0f, effPathLen - chordDist) * MathF.Max(0.5f, evalGoal.DistanceWeight);
            var ctgCost = stage1CostToGo > 0f && float.IsFinite(stage1CostToGo)
                ? DefaultStage1CostToGoWeight * stage1CostToGo
                : 0f;
            var total = evalGoal.EvaluateCost(candidate, selfPos, minHazardSdf, turretExtra + pathDetourExtra + ctgCost + waitCost) - hysteresisBonus;
            combatValueCostOut = total;
            return total;
        }

        var hardPenalty = hardConstraints.EvaluatePenalty(candidate, hasPrimaryAnchor, nowSec);
        float combatCost;
        if (combatValue.IsActive)
        {
            combatCost = combatValue.EvaluateCost(
                candidate,
                selfPos,
                minHazardSdf,
                stage1CostToGo,
                extraPenalty: turretExtra,
                pathLengthOverrideYalms: effPathLen,
                nowSec: nowSec);
        }
        else
        {
            // 多硬约束启用但未配置战斗价值场时：最小路径长度 + Stage +1 Cost-to-Go + 有界软边距。
            var ctgCost = stage1CostToGo > 0f && float.IsFinite(stage1CostToGo)
                ? DefaultStage1CostToGoWeight * stage1CostToGo
                : 0f;
            var softCost = 0f;
            var softMargin = cfg.SoftMarginYalms > 0f ? cfg.SoftMarginYalms : 0.75f;
            if (minHazardSdf < softMargin)
            {
                var deficit = softMargin - MathF.Max(0f, minHazardSdf);
                softCost = MathF.Min(CombatValueField.DefaultMaxSoftMarginPenalty, 1.5f * deficit * deficit);
            }
            combatCost = effPathLen + ctgCost + softCost + turretExtra;
        }

        combatValueCostOut = combatCost;
        return hardPenalty + combatCost + waitCost - hysteresisBonus;
    }

    private static float EvaluateSingleFutureWaveEscape(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 startPos,
        float waveStartSec,
        float waveEndSec,
        in CombatValueField combatValue,
        in SolverConfig cfg,
        out Vector2 bestEscapePos)
    {
        bestEscapePos = startPos;
        var margin = cfg.SafetyMarginYalms;
        var worstSdf = EvaluateFutureWaveMinSdf(ws, startPos, waveStartSec, waveEndSec, margin, out var worstIdx);
        if (worstSdf >= 0f)
            return 0f;

        var escapeMargin = margin + MathF.Max(0f, cfg.ArrivalDeadbandYalms) + 0.10f;
        Span<Vector2> candidates = stackalloc Vector2[16];
        var candCount = 0;
        Span<Vector2> proj = stackalloc Vector2[8];

        // 1. 从最严重命中的 Stage +1 危险发射逃生投影点。
        if (worstIdx >= 0)
        {
            ref readonly var wh = ref ws.FutureHazards[worstIdx];
            var evalSec = MathF.Max(waveStartSec, wh.StartSec);
            var n = wh.AtTime(evalSec).EmitEscapeProjections(startPos, escapeMargin, proj);
            for (var k = 0; k < n && candCount < candidates.Length; k++)
                AddUniqueFinite(candidates, ref candCount, domain.ClampWalkable(proj[k], evalSec));
        }

        // 2. 若逃离一个未来危险后踩入同波次另一危险，做 1 步交替投影。
        var baseCount = candCount;
        for (var ci = 0; ci < baseCount && candCount < candidates.Length; ci++)
        {
            var sdf = EvaluateFutureWaveMinSdf(ws, candidates[ci], waveStartSec, waveEndSec, margin, out var hitIdx);
            if (sdf < 0f && hitIdx >= 0)
            {
                ref readonly var hh = ref ws.FutureHazards[hitIdx];
                var evalSec = MathF.Max(waveStartSec, hh.StartSec);
                var n = hh.AtTime(evalSec).EmitEscapeProjections(candidates[ci], escapeMargin, proj);
                for (var k = 0; k < n && candCount < candidates.Length; k++)
                    AddUniqueFinite(candidates, ref candCount, domain.ClampWalkable(proj[k], evalSec));
            }
        }

        // 3. 若处于近战画像，补充近战环 4 个方向点供评估未来波次保近战逃生。
        if (combatValue.IsActive && combatValue.HasCombatTarget && combatValue.IsMelee && candCount < candidates.Length)
        {
            var ringR = MathF.Max(0.5f, combatValue.EffectiveMaxAttackRangeYalms - 0.15f);
            for (var k = 0; k < 4 && candCount < candidates.Length; k++)
            {
                var ang = combatValue.TargetFacingRad + (k * (MathF.PI * 0.5f));
                AddUniqueFinite(candidates, ref candCount, domain.ClampWalkable(combatValue.TargetPositionXZ + (MechanicsMath.DirectionFromFacing(ang) * ringR), waveStartSec));
            }
        }

        var bestScore = float.PositiveInfinity;
        var found = false;
        for (var i = 0; i < candCount; i++)
        {
            var c = candidates[i];
            if (!domain.ContainsWalkable(c, waveStartSec))
                continue;
            var sdf = EvaluateFutureWaveMinSdf(ws, c, waveStartSec, waveEndSec, margin, out _);
            if (float.IsNaN(sdf) || sdf < 0f)
                continue;

            var d = Vector2.Distance(startPos, c);
            var uptimeBias = 0f;
            if (combatValue.IsActive && combatValue.HasCombatTarget && !combatValue.IsWithinAttackRange(c))
            {
                var excess = MathF.Max(0f, Vector2.Distance(c, combatValue.TargetPositionXZ) - combatValue.EffectiveMaxAttackRangeYalms);
                uptimeBias = 2.0f + (excess * 0.5f);
            }
            var score = d + uptimeBias;
            if (score < bestScore)
            {
                bestScore = score;
                bestEscapePos = c;
                found = true;
            }
        }

        // 4. 若单一/交替投影无法同时逃离多重叠未来威胁（如 4x 十字），在有界场地内补充同心环采样以给出朝向安全象限的真实距离梯度。
        if (!found && !domain.Arena.IsUnbounded)
        {
            var arena = domain.Arena;
            var rawRadius = arena.Kind == ArenaBoundsKind.Circle
                ? arena.Param1
                : MathF.Max(arena.Param1, arena.Param2);
            var effectiveR = Math.Clamp(rawRadius - arena.PlayerEdgeInsetYalms - 0.25f, 2.0f, 40.0f);
            Span<float> ringScales = [0.45f, 0.80f];

            // 先评估场地中心
            var centerCand = domain.ClampWalkable(arena.Center, waveStartSec);
            if (domain.ContainsWalkable(centerCand, waveStartSec))
            {
                var sdf = EvaluateFutureWaveMinSdf(ws, centerCand, waveStartSec, waveEndSec, margin, out _);
                if (!float.IsNaN(sdf) && sdf >= 0f)
                {
                    var d = Vector2.Distance(startPos, centerCand);
                    var uptimeBias = 0f;
                    if (combatValue.IsActive && combatValue.HasCombatTarget && !combatValue.IsWithinAttackRange(centerCand))
                    {
                        var excess = MathF.Max(0f, Vector2.Distance(centerCand, combatValue.TargetPositionXZ) - combatValue.EffectiveMaxAttackRangeYalms);
                        uptimeBias = 2.0f + (excess * 0.5f);
                    }
                    var score = d + uptimeBias;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestEscapePos = centerCand;
                        found = true;
                    }
                }
            }

            for (var ri = 0; ri < ringScales.Length; ri++)
            {
                var r = effectiveR * ringScales[ri];
                for (var k = 0; k < 8; k++)
                {
                    var ang = k * (MathF.PI * 0.25f);
                    var c = domain.ClampWalkable(arena.Center + (MechanicsMath.DirectionFromFacing(ang) * r), waveStartSec);
                    if (!domain.ContainsWalkable(c, waveStartSec))
                        continue;
                    var sdf = EvaluateFutureWaveMinSdf(ws, c, waveStartSec, waveEndSec, margin, out _);
                    if (float.IsNaN(sdf) || sdf < 0f)
                        continue;

                    var d = Vector2.Distance(startPos, c);
                    var uptimeBias = 0f;
                    if (combatValue.IsActive && combatValue.HasCombatTarget && !combatValue.IsWithinAttackRange(c))
                    {
                        var excess = MathF.Max(0f, Vector2.Distance(c, combatValue.TargetPositionXZ) - combatValue.EffectiveMaxAttackRangeYalms);
                        uptimeBias = 2.0f + (excess * 0.5f);
                    }
                    var score = d + uptimeBias;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestEscapePos = c;
                        found = true;
                    }
                }
            }
        }

        if (!found)
            return 16.0f + MathF.Min(10.0f, MathF.Max(0f, -worstSdf));

        var moveDist = Vector2.Distance(startPos, bestEscapePos);
        return moveDist + (moveDist > 0.35f ? StageTransitionOverheadYalms : 0f);
    }

    private static float EvaluateFutureWaveMinSdf(
        SolverWorkspace ws,
        Vector2 p,
        float waveStartSec,
        float waveEndSec,
        float margin,
        out int worstIndex)
    {
        var minSdf = float.PositiveInfinity;
        worstIndex = -1;
        for (var i = 0; i < ws.ActiveFutureHazardCount; i++)
        {
            ref readonly var h = ref ws.FutureHazards[i];
            if (h.EndSec <= waveStartSec || h.StartSec > waveEndSec)
                continue;

            var evalSec = MathF.Max(waveStartSec, h.StartSec);
            var sdf = h.IsMovingOrRotating && MathF.Min(waveEndSec, h.EndSec) > evalSec + 1e-4f
                ? HazardSweep.EvaluateMinSdf(in h, p, evalSec, MathF.Min(waveEndSec, h.EndSec), margin) - margin
                : h.SignedDistanceAt(p, evalSec) - margin;
            if (float.IsNaN(sdf))
                sdf = float.NegativeInfinity;
            if (sdf < minSdf)
            {
                minSdf = sdf;
                worstIndex = i;
            }
        }
        return minSdf;
    }

    private static Vector2 ProjectOutOfActiveStage0Hazards(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 p,
        float nowSec,
        float escapeMargin,
        Span<Vector2> scratch)
    {
        for (var iter = 0; iter < 2; iter++)
        {
            var worstSdf = float.PositiveInfinity;
            var worstIdx = -1;
            for (var i = 0; i < ws.ActiveHazardCount; i++)
            {
                ref readonly var h = ref ws.Hazards[i];
                if (h.Kind == HazardKind.KnockbackPreImage || h.EndSec <= nowSec || h.StartSec > nowSec + 3.0f)
                    continue;
                var evalSec = MathF.Max(nowSec, h.StartSec);
                var sdf = h.SignedDistanceAt(p, evalSec);
                if (sdf < escapeMargin && sdf < worstSdf)
                {
                    worstSdf = sdf;
                    worstIdx = i;
                }
            }

            if (worstIdx < 0)
                break;

            var atT = ws.Hazards[worstIdx].AtTime(MathF.Max(nowSec, ws.Hazards[worstIdx].StartSec));
            var n = atT.EmitEscapeProjections(p, escapeMargin, scratch);
            if (n <= 0)
                break;

            var bestPt = p;
            var bestD = float.PositiveInfinity;
            for (var k = 0; k < n; k++)
            {
                var c = domain.ClampWalkable(scratch[k], nowSec);
                var d = Vector2.DistanceSquared(p, c);
                if (d < bestD)
                {
                    bestD = d;
                    bestPt = c;
                }
            }
            p = bestPt;
        }
        return p;
    }

    private static void AddUniqueFinite(Span<Vector2> dest, ref int count, Vector2 pt)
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

    /// <summary>外圈目标抑制边缘惩罚的场地边界距阈值（yalms）。</summary>
    internal const float OuterRimGoalSuppressMarginYalms = 5.5f;

    /// <summary>
    /// 判断是否应抑制外圈贴边惩罚（当外圈目标、远离目标或外圈软风筝漂移区生效时，允许玩家贴边绕行风筝）。
    /// </summary>
    internal static bool ShouldSuppressOuterRimAvoidance(
        in WalkableDomain domain,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective)
    {
        if (domain.Arena.IsUnbounded)
            return false;

        if (IsOuterRimGoal(in domain, in legacyGoal))
            return true;

        if (useLayeredObjective && !hardConstraints.IsEmpty)
        {
            for (var i = 0; i < hardConstraints.Count; i++)
            {
                var g = hardConstraints[i].Goal;
                if (IsOuterRimGoal(in domain, in g))
                    return true;
            }
        }

        if (combatValue.IsActive
            && combatValue.ValueZones.TryGetSoftDriftZone(out var sd)
            && domain.Arena.SignedDistanceInside(sd.CenterXZ, applyPlayerInset: true) < OuterRimGoalSuppressMarginYalms)
        {
            return true;
        }

        return false;
    }

    private static bool IsOuterRimGoal(in WalkableDomain domain, in GoalSpec goal)
    {
        if (goal.Kind == GoalKind.StayOutside)
            return true;
        if (goal.Kind is GoalKind.PointAnchor or GoalKind.SoakDisk or GoalKind.SoakCorridor)
            return domain.Arena.SignedDistanceInside(goal.TargetPosition, applyPlayerInset: true) < OuterRimGoalSuppressMarginYalms;
        return false;
    }
}
