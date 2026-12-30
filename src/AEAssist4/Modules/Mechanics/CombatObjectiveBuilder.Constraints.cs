using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="CombatObjectiveBuilder"/> 的凝视弧段、组合槽位分配、非平面遍历快照与危险点查询分部。
/// </summary>
public sealed partial class CombatObjectiveBuilder
{
    /// <summary>计算单条凝视规约的禁止朝向弧中心角（支持 <c>ForwardOffsetRad</c> 定向偏移，同时兼容自动凝视径向回退）。</summary>
    internal static float ComputeGazeForbiddenCenterRad(in KinematicsSpec gaze, Vector2 playerXZ)
    {
        var toOrigin = gaze.OriginXZ - playerXZ;
        float baseAngle;
        if (toOrigin.LengthSquared() > 1e-6f)
        {
            var angleToOrigin = MathF.Atan2(toOrigin.X, toOrigin.Y);
            // 自动凝视（IsRadial = true）把 DirectionRad 留作零距离回退角；组件/脚本凝视（IsRadial = false）以 DirectionRad 传递 ForwardOffsetRad。
            var forwardOffset = !gaze.IsRadial && float.IsFinite(gaze.DirectionRad) ? gaze.DirectionRad : 0f;
            baseAngle = angleToOrigin - forwardOffset;
        }
        else
        {
            baseAngle = float.IsFinite(gaze.DirectionRad) ? gaze.DirectionRad : 0f;
        }

        var invertLookAt = gaze.ExtraParam != 0;
        return invertLookAt
            ? MechanicsMath.WrapAngleRad(baseAngle + MathF.PI)
            : MechanicsMath.WrapAngleRad(baseAngle);
    }

    /// <summary>构造凝视禁止朝向弧段集合（零堆分配；3+ 眼宽弧覆满整圆时渐进收紧 0.40π → 0.30π → 0.26π）。</summary>
    internal static int BuildGazeForbiddenArcs(
        ReadOnlySpan<KinematicsSpec> gazes,
        Vector2 playerXZ,
        Span<ForbiddenFacingArc> dest)
    {
        var count = 0;
        var hasNormalGaze = false;
        for (var i = 0; i < gazes.Length && count < dest.Length; i++)
        {
            ref readonly var gaze = ref gazes[i];
            var invertLookAt = gaze.ExtraParam != 0;
            if (!invertLookAt)
                hasNormalGaze = true;
            var centerAngle = ComputeGazeForbiddenCenterRad(in gaze, playerXZ);
            var halfAngle = invertLookAt
                ? InvertGazeForbiddenHalfAngleRad
                : DefaultGazeForbiddenHalfAngleRad;
            dest[count++] = new ForbiddenFacingArc
            {
                CenterAngleRad = centerAngle,
                HalfAngleRad = halfAngle,
                ActivateAtSec = gaze.EndSec,
                ExpireAtSec = gaze.EndSec + 0.25f,
                IsReturnStun = false
            };
        }

        if (count >= 2 && hasNormalGaze && HasFullCircleGazeCoverage(dest[..count]))
        {
            RetightenNormalGazeArcs(gazes, dest, count, TightGazeForbiddenHalfAngleRad);
            if (HasFullCircleGazeCoverage(dest[..count]))
                RetightenNormalGazeArcs(gazes, dest, count, MinimalGazeForbiddenHalfAngleRad);
        }

        return count;
    }

    private const float ProgressiveGazeMaxTightenSourceRad = MathF.PI * 0.45f;

    /// <summary>
    /// 对合并后的 <c>sink.Gazes</c> + <c>sink.ForbiddenFacingArcs</c> 执行与 <see cref="SyncRealtimeGuard"/> 一致的
    /// 3+ 眼渐进收紧（0.40π → 0.30π → 0.26π），避免 <see cref="EffectiveFacingConstraints"/> 与实时护栏产生满圆判定分歧。
    /// </summary>
    internal static void TightenCombinedGazeArcs(Span<ForbiddenFacingArc> combinedArcs)
    {
        if (combinedArcs.Length < 2 || !HasFullCircleGazeCoverage(combinedArcs))
            return;

        var hasTightenable = false;
        for (var i = 0; i < combinedArcs.Length; i++)
        {
            if (combinedArcs[i].HalfAngleRad <= ProgressiveGazeMaxTightenSourceRad
                && combinedArcs[i].HalfAngleRad > TightGazeForbiddenHalfAngleRad)
            {
                hasTightenable = true;
                break;
            }
        }
        if (!hasTightenable)
            return;

        ClampTightenableArcs(combinedArcs, TightGazeForbiddenHalfAngleRad);
        if (HasFullCircleGazeCoverage(combinedArcs))
            ClampTightenableArcs(combinedArcs, MinimalGazeForbiddenHalfAngleRad);
    }

    private static void ClampTightenableArcs(Span<ForbiddenFacingArc> arcs, float maxHalfAngleRad)
    {
        for (var i = 0; i < arcs.Length; i++)
        {
            if (arcs[i].HalfAngleRad <= ProgressiveGazeMaxTightenSourceRad && arcs[i].HalfAngleRad > maxHalfAngleRad)
                arcs[i] = arcs[i] with { HalfAngleRad = maxHalfAngleRad };
        }
    }

    private static void RetightenNormalGazeArcs(
        ReadOnlySpan<KinematicsSpec> gazes,
        Span<ForbiddenFacingArc> dest,
        int count,
        float halfAngleRad)
    {
        for (var i = 0; i < count && i < gazes.Length; i++)
        {
            if (gazes[i].ExtraParam == 0)
                dest[i] = dest[i] with { HalfAngleRad = halfAngleRad };
        }
    }

    private static bool HasFullCircleGazeCoverage(ReadOnlySpan<ForbiddenFacingArc> arcs)
    {
        if (arcs.Length < 2)
            return false;

        Span<float> starts = stackalloc float[64];
        Span<float> ends = stackalloc float[64];
        for (var anchor = 0; anchor < arcs.Length; anchor++)
        {
            var probeSec = arcs[anchor].ActivateAtSec;
            var rawCount = 0;
            for (var i = 0; i < arcs.Length; i++)
            {
                ref readonly var arc = ref arcs[i];
                if (arc.HalfAngleRad <= 1e-5f)
                    continue;
                // 同波次并发凝视（窗口与锚点重合）才合并判满圆。
                if (float.IsFinite(probeSec) && float.IsFinite(arc.ActivateAtSec) && float.IsFinite(arc.ExpireAtSec)
                    && (probeSec < arc.ActivateAtSec - 0.30f || probeSec > arc.ExpireAtSec))
                {
                    continue;
                }
                var half = Math.Clamp(arc.HalfAngleRad, 0f, MathF.PI);
                if (half >= MathF.PI - 1e-4f)
                    return true;
                var c = MechanicsMath.WrapAngleRad(arc.CenterAngleRad);
                var s = c - half;
                var e = c + half;
                if (s < -MathF.PI)
                {
                    if (rawCount < starts.Length) { starts[rawCount] = s + MechanicsMath.TwoPi; ends[rawCount] = MathF.PI; rawCount++; }
                    if (rawCount < starts.Length) { starts[rawCount] = -MathF.PI; ends[rawCount] = e; rawCount++; }
                }
                else if (e > MathF.PI)
                {
                    if (rawCount < starts.Length) { starts[rawCount] = s; ends[rawCount] = MathF.PI; rawCount++; }
                    if (rawCount < starts.Length) { starts[rawCount] = -MathF.PI; ends[rawCount] = e - MechanicsMath.TwoPi; rawCount++; }
                }
                else if (rawCount < starts.Length)
                {
                    starts[rawCount] = s;
                    ends[rawCount] = e;
                    rawCount++;
                }
            }

            if (rawCount == 0)
                continue;

            for (var i = 1; i < rawCount; i++)
            {
                var ks = starts[i];
                var ke = ends[i];
                var j = i - 1;
                while (j >= 0 && starts[j] > ks)
                {
                    starts[j + 1] = starts[j];
                    ends[j + 1] = ends[j];
                    j--;
                }
                starts[j + 1] = ks;
                ends[j + 1] = ke;
            }

            var mergedStart = starts[0];
            var mergedEnd = ends[0];
            var covered = 0f;
            for (var i = 1; i < rawCount; i++)
            {
                if (starts[i] <= mergedEnd + 1e-4f)
                {
                    if (ends[i] > mergedEnd)
                        mergedEnd = ends[i];
                }
                else
                {
                    covered += mergedEnd - mergedStart;
                    mergedStart = starts[i];
                    mergedEnd = ends[i];
                }
            }
            covered += mergedEnd - mergedStart;
            if (covered >= MechanicsMath.TwoPi - 1e-3f)
                return true;
        }

        return false;
    }

    /// <summary>
    /// 构造本帧有效方向约束快照：多眼/反向凝视/非眼同向、薄冰/强制移动/显式锁向/定向格挡/全局禁向各自保留原因与时窗，
    /// 同一观测的同心/宽窄表示按实际生效窗去重（同观测只计一次）；关联不明时保持独立。
    /// </summary>
    private void BeginFacingGate(
        in CombatFrame frame,
        EncounterMechanicSink sink,
        Vector2 playerXZ,
        float selfFacingRad,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMarginYalms,
        int localPlayerSlot,
        in LatencyBudgetModel budget,
        ReadOnlySpan<ForbiddenFacingArc> gazeArcs,
        ReadOnlySpan<ForbiddenFacingArc> sinkArcs,
        bool thinIceLocked,
        float thinIceFacingRad,
        bool forcedMarchLocked,
        float forcedMarchFacingRad,
        bool temporalAnchorLocked,
        float temporalAnchorFacingRad)
    {
        _ = forcedMarchLocked;
        _ = forcedMarchFacingRad;
        _ = temporalAnchorFacingRad;
        _facingGate.Begin(nowSec, available: true);
        var runId = frame.Header.RuntimeSessionId;
        var preLockSec = budget.ComputeFacingPreLockSec(isReturnStun: false);
        var returnPreLockSec = budget.ComputeFacingPreLockSec(isReturnStun: true);

        // 1. 凝视规约构出的弧：每条规约一个观测身份（同来源同动作同判定同正反向才视为同一次观测）。
        var gazes = sink.Gazes;
        var gazeCount = Math.Min(gazeArcs.Length, gazes.Length);
        for (var i = 0; i < gazeCount; i++)
        {
            ref readonly var spec = ref gazes[i];
            ref readonly var arc = ref gazeArcs[i];
            var reverse = spec.ExtraParam != 0;
            _facingGate.TryAddArc(new FacingArcObservation
            {
                CenterAngleRad = arc.CenterAngleRad,
                HalfAngleRad = arc.HalfAngleRad,
                ActivateAtSec = arc.ActivateAtSec,
                ExpireAtSec = arc.ExpireAtSec,
                IsReturnStun = false,
                Reason = reverse ? FacingConstraintReason.ReverseGaze : FacingConstraintReason.Gaze,
                ObservationKey = MakeObservationKey(runId, spec.SourceEntityId, spec.ActionId, spec.EndSec, reverse ? 1UL : 0UL)
            });
        }

        // 2. 显式提交的禁向弧：能唯一回连到自动凝视规约的视为同一观测（不重复计禁令）；其余独立保留。
        for (var i = 0; i < sinkArcs.Length; i++)
        {
            ref readonly var arc = ref sinkArcs[i];
            var matchedKey = MatchGazeObservationKey(runId, gazes, playerXZ, in arc, out var matchedReason);
            _facingGate.TryAddArc(new FacingArcObservation
            {
                CenterAngleRad = arc.CenterAngleRad,
                HalfAngleRad = arc.HalfAngleRad,
                ActivateAtSec = arc.ActivateAtSec,
                ExpireAtSec = arc.ExpireAtSec,
                IsReturnStun = arc.IsReturnStun,
                Reason = matchedKey != 0UL ? matchedReason : FacingConstraintReason.ExplicitLock,
                ObservationKey = matchedKey
            });
        }

        // 3. 必保持朝向约束：薄冰/强制移动/时间回返锚点各自保留原因与时窗；同一观测的重复表示去重。
        var forcedMarches = sink.ForcedMarches;
        for (var i = 0; i < forcedMarches.Length; i++)
        {
            ref readonly var fm = ref forcedMarches[i];
            if (!float.IsFinite(fm.DirectionRad))
                continue;
            if (!fm.TargetPartyMask.IsEmpty && !fm.TargetPartyMask.Has(localPlayerSlot))
                continue;
            var untimed = fm.EndSec <= 0f || !float.IsFinite(fm.EndSec);
            var start = untimed ? nowSec : fm.EndSec - preLockSec;
            var end = untimed ? nowSec + 0.50f : fm.EndSec + 0.25f;
            var requiredFacing = ResolveForcedMarchFacingRad(
                in fm,
                playerXZ,
                selfFacingRad,
                in domain,
                activeHazards,
                nowSec,
                safetyMarginYalms);
            _facingGate.TryAddLock(new FacingLockObservation
            {
                RequiredFacingRad = requiredFacing,
                ToleranceRad = FacingPreLockToleranceRad,
                StartSec = start,
                EndSec = end,
                Reason = FacingConstraintReason.ForcedMove,
                ObservationKey = MakeObservationKey(runId, fm.SourceEntityId, fm.ActionId, untimed ? 0f : fm.EndSec, 0UL)
            });
        }

        var thinIces = sink.ThinIces;
        for (var i = 0; i < thinIces.Length; i++)
        {
            ref readonly var ti = ref thinIces[i];
            if (!thinIceLocked)
                break;
            if (!ti.TargetPartyMask.IsEmpty && !ti.TargetPartyMask.Has(localPlayerSlot))
                continue;
            var untimed = ti.EndSec <= 0f || !float.IsFinite(ti.EndSec);
            if (!untimed && (nowSec < ti.EndSec - preLockSec || nowSec > ti.EndSec + 0.25f))
                continue;
            var start = untimed ? nowSec : ti.EndSec - preLockSec;
            var end = untimed ? nowSec + 0.50f : ti.EndSec + 0.25f;
            _facingGate.TryAddLock(new FacingLockObservation
            {
                RequiredFacingRad = thinIceFacingRad,
                ToleranceRad = FacingPreLockToleranceRad,
                StartSec = start,
                EndSec = end,
                Reason = FacingConstraintReason.ThinIce,
                ObservationKey = MakeObservationKey(runId, ti.SourceEntityId, ti.ActionId, untimed ? 0f : ti.EndSec, 0UL)
            });
        }

        var anchors = sink.TemporalAnchors;
        for (var i = 0; i < anchors.Length; i++)
        {
            ref readonly var anchor = ref anchors[i];
            if (!temporalAnchorLocked || !anchor.HasFacingLock || !float.IsFinite(anchor.LockFacingRad))
                continue;
            var deadline = anchor.FreezeBeforeSec > 0f && float.IsFinite(anchor.FreezeBeforeSec)
                ? anchor.FreezeBeforeSec
                : anchor.ReturnAtSec;
            var untimed = deadline <= 0f || !float.IsFinite(deadline);
            if (!untimed && (nowSec < deadline - returnPreLockSec || nowSec > deadline + 0.25f))
                continue;
            var start = untimed ? nowSec : deadline - returnPreLockSec;
            var end = untimed ? nowSec + 0.50f : deadline + 0.25f;
            _facingGate.TryAddLock(new FacingLockObservation
            {
                RequiredFacingRad = anchor.LockFacingRad,
                ToleranceRad = FacingPreLockToleranceRad,
                StartSec = start,
                EndSec = end,
                Reason = FacingConstraintReason.ExplicitLock,
                ObservationKey = MakeObservationKey(runId, anchor.RuleId, 0u, untimed ? 0f : deadline, 2UL)
            });
        }

        if (sink.LockedFacingRad is { } lockedFacing
            && float.IsFinite(lockedFacing)
            && !forcedMarchLocked
            && !thinIceLocked
            && !temporalAnchorLocked)
        {
            _facingGate.TryAddLock(new FacingLockObservation
            {
                RequiredFacingRad = lockedFacing,
                ToleranceRad = FacingPreLockToleranceRad,
                StartSec = nowSec,
                EndSec = nowSec + 0.35f,
                Reason = FacingConstraintReason.ExplicitLock,
                ObservationKey = 0UL
            });
        }
    }

    /// <summary>将显式提交的禁向弧按中心角、失效时刻与回返标志唯一回连到自动凝视规约；不唯一时返回 0（保持独立）。</summary>
    private static ulong MatchGazeObservationKey(
        ulong runId,
        ReadOnlySpan<KinematicsSpec> gazes,
        Vector2 playerXZ,
        in ForbiddenFacingArc arc,
        out FacingConstraintReason reason)
    {
        reason = FacingConstraintReason.ExplicitLock;
        ulong foundKey = 0UL;
        var matches = 0;
        for (var i = 0; i < gazes.Length; i++)
        {
            ref readonly var gaze = ref gazes[i];
            var reverse = gaze.ExtraParam != 0;
            var center = ComputeGazeForbiddenCenterRad(in gaze, playerXZ);
            if (MathF.Abs(MechanicsMath.WrapAngleRad(center - arc.CenterAngleRad)) > 1e-3f)
                continue;
            if (MathF.Abs((gaze.EndSec + 0.25f) - arc.ExpireAtSec) > 1e-3f)
                continue;
            matches++;
            foundKey = MakeObservationKey(runId, gaze.SourceEntityId, gaze.ActionId, gaze.EndSec, reverse ? 1UL : 0UL);
            reason = reverse ? FacingConstraintReason.ReverseGaze : FacingConstraintReason.Gaze;
        }
        return matches == 1 && foundKey != 0UL ? foundKey : 0UL;
    }

    private static ulong MakeObservationKey(ulong runId, ulong sourceEntityId, uint actionId, float judgmentAtSec, ulong extra)
    {
        if (sourceEntityId == 0UL && actionId == 0u)
            return 0UL;
        var h = 1469598103934665603UL;
        h = (h ^ runId) * 1099511628211UL;
        h = (h ^ sourceEntityId) * 1099511628211UL;
        h = (h ^ actionId) * 1099511628211UL;
        h = (h ^ unchecked((ulong)BitConverter.SingleToInt32Bits(judgmentAtSec))) * 1099511628211UL;
        h = (h ^ extra) * 1099511628211UL;
        return h == 0UL ? 1UL : h;
    }

    /// <summary>判断两个圆盘/点锚点型空间目标是否互不相交（单名玩家无法同时满足两者）。</summary>
    internal static bool AreSpatialGoalsDisjoint(in GoalSpec a, in GoalSpec b)
    {
        if (a.Kind is not (GoalKind.SoakDisk or GoalKind.PointAnchor)
            || b.Kind is not (GoalKind.SoakDisk or GoalKind.PointAnchor))
        {
            return false;
        }

        var ra = MathF.Max(a.DeadbandYalms, a.MaxRangeYalms);
        var rb = MathF.Max(b.DeadbandYalms, b.MaxRangeYalms);
        if (!float.IsFinite(ra) || !float.IsFinite(rb))
            return false;

        var dist = Vector2.Distance(a.TargetPosition, b.TargetPosition);
        return float.IsFinite(dist) && dist > (ra + rb + 0.05f);
    }

    /// <summary>评估多阶段组合槽位并输出主目标与后续阶段前瞻锚点（零堆分配）。</summary>
    internal bool EvaluateSlotsForSpecs(
        ReadOnlySpan<SlotAssignmentSpec> specs,
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        AllyKinematicsTracker allyKinematics,
        Vector2 playerXZ,
        float nowSec,
        bool selfIsCasting,
        bool selfHasActiveStationAnchor,
        Vector2 selfStationCenterXZ,
        float selfStationRadiusYalms,
        out GoalSpec slotGoal,
        out bool slotGoalMandatory,
        out float slotGoalDeadlineSec,
        Span<Vector2> nextStageAnchors,
        Span<float> nextStageDeadlines,
        out int nextStageSlotCount,
        EncounterMechanicSink? sink = null)
    {
        slotGoal = GoalSpec.None();
        slotGoalMandatory = false;
        slotGoalDeadlineSec = float.PositiveInfinity;
        nextStageSlotCount = 0;
        if (specs.IsEmpty)
        {
            _slotDebugCount = 0;
            return false;
        }

        var memberCount = FillSlotMembers(
            in frame,
            in partyRoster,
            allyKinematics,
            playerXZ,
            selfIsCasting,
            selfHasActiveStationAnchor,
            selfStationCenterXZ,
            selfStationRadiusYalms,
            _slotMembers);
        var strategyRuntime = _encounterHost.ActiveStrategyRuntime;
        var specCount = Math.Min(specs.Length, _slotDebugEntries.Length);
        Span<int> sortedOrder = stackalloc int[specCount];
        for (var i = 0; i < specCount; i++)
            sortedOrder[i] = i;

        for (var i = 1; i < specCount; i++)
        {
            var keyIdx = sortedOrder[i];
            ref readonly var keyRule = ref specs[keyIdx];
            var keyResolve = keyRule.ResolveAtSec > 0f && float.IsFinite(keyRule.ResolveAtSec)
                ? keyRule.ResolveAtSec
                : float.PositiveInfinity;
            var j = i - 1;
            while (j >= 0)
            {
                ref readonly var prevRule = ref specs[sortedOrder[j]];
                var prevResolve = prevRule.ResolveAtSec > 0f && float.IsFinite(prevRule.ResolveAtSec)
                    ? prevRule.ResolveAtSec
                    : float.PositiveInfinity;
                if (prevResolve < keyResolve || (prevResolve == keyResolve && prevRule.StageIndex <= keyRule.StageIndex))
                    break;
                sortedOrder[j + 1] = sortedOrder[j];
                j--;
            }
            sortedOrder[j + 1] = keyIdx;
        }

        var hasSlotGoal = false;
        var written = 0;
        Span<int> seenStages = stackalloc int[CombinatorialSlotSolver.MaxStages];
        Span<uint> seenRuleIds = stackalloc uint[CombinatorialSlotSolver.MaxStages];
        var seenCount = 0;
        var nextCap = Math.Min(nextStageAnchors.Length, nextStageDeadlines.Length);
        for (var ord = 0; ord < specCount && written < _slotDebugEntries.Length; ord++)
        {
            ref readonly var rule = ref specs[sortedOrder[ord]];
            var effectiveRule = rule;
            var stageIdx = Math.Clamp((int)rule.StageIndex, 0, CombinatorialSlotSolver.MaxStages - 1);
            var samePairSeen = false;
            for (var k = 0; k < seenCount; k++)
            {
                if (seenStages[k] == stageIdx && seenRuleIds[k] == rule.RuleId)
                {
                    samePairSeen = true;
                    break;
                }
            }
            if (samePairSeen)
            {
                for (var s = 0; s < CombinatorialSlotSolver.MaxStages; s++)
                {
                    var candidateUsed = false;
                    for (var k = 0; k < seenCount; k++)
                    {
                        if (seenStages[k] == s && seenRuleIds[k] == rule.RuleId)
                        {
                            candidateUsed = true;
                            break;
                        }
                    }
                    if (!candidateUsed)
                    {
                        stageIdx = s;
                        effectiveRule = rule with { StageIndex = (byte)s };
                        break;
                    }
                }
            }
            if (seenCount < seenStages.Length)
            {
                seenStages[seenCount] = stageIdx;
                seenRuleIds[seenCount] = rule.RuleId;
                seenCount++;
            }
            var sr = _slotSolver.Solve(in effectiveRule, strategyRuntime, _slotMembers.AsSpan(0, memberCount), nowSec);
            _slotSolver.TryGetStageDebugState(sr.StageIndex, rule.RuleId, nowSec, out _, out _, out _, out _, out _, out var tabuMask);
            _slotDebugEntries[written++] = new SlotDebugEntry(
                sr.StageIndex,
                rule.RuleId,
                sr.SelfSlotIndex,
                sr.StandardSelfSlotIndex,
                sr.GatePhase,
                sr.RebindReason,
                sr.IsSelfLocked,
                sr.TotalSelfRebinds,
                tabuMask,
                sr.SelfAnchorXZ);

            if ((uint)sr.SelfSlotIndex < rule.SlotCount)
            {
                var resolveAt = rule.ResolveAtSec > 0f && float.IsFinite(rule.ResolveAtSec)
                    ? rule.ResolveAtSec
                    : float.PositiveInfinity;

                if (rule.IsSingleSoakerTowerSet || rule.Mode == SlotAssignmentMode.RoleBalancedPairStack)
                    sink?.RecordExpectedSoakUntil(resolveAt);

                if (!hasSlotGoal)
                {
                    var assignedSlot = rule.Slots[sr.SelfSlotIndex];
                    var isVital = assignedSlot.IsVitalSlot;
                    var deadband = isVital
                        ? GoalSpec.ComputeSafeSoakRadius(assignedSlot.CoreRadiusYalms)
                        : MathF.Max(0.35f, assignedSlot.CoreRadiusYalms);
                    var weight = sr.IsSelfLocked ? 6.0f : (isVital ? 4.0f : 2.5f);
                    slotGoal = GoalSpec.CreatePointAnchor(sr.SelfAnchorXZ, deadband, anchorWeight: weight, requiresExactOccupancy: isVital) with
                    {
                        DeadlineSec = float.IsFinite(resolveAt) ? resolveAt : 0f
                    };
                    slotGoalMandatory = isVital;
                    slotGoalDeadlineSec = resolveAt;
                    hasSlotGoal = true;
                }
                else if (float.IsFinite(resolveAt) && resolveAt > nowSec && nextStageSlotCount < nextCap)
                {
                    var insertIdx = nextStageSlotCount;
                    while (insertIdx > 0 && nextStageDeadlines[insertIdx - 1] > resolveAt)
                    {
                        nextStageAnchors[insertIdx] = nextStageAnchors[insertIdx - 1];
                        nextStageDeadlines[insertIdx] = nextStageDeadlines[insertIdx - 1];
                        insertIdx--;
                    }
                    nextStageAnchors[insertIdx] = sr.SelfAnchorXZ;
                    nextStageDeadlines[insertIdx] = resolveAt;
                    nextStageSlotCount++;
                }
            }

            if (sr.RebindReason == SlotRebindReason.InitialAssignment)
            {
                CombatLog.TrustSlotAssign(
                    rule.RuleId.ToString(),
                    sr.SelfSlotIndex,
                    partyRoster.SelfPosition != PartyPosition.None
                        ? partyRoster.SelfPosition.ToString()
                        : frame.Player.PartyPosition.ToString(),
                    rule.AllowedPartyMask.Bits,
                    sr.RebindReason.ToString(),
                    src: nameof(MechanicsCoordinator));
            }
            else if (sr.DidRebindSelf)
            {
                CombatLog.TrustSlotRebind(
                    rule.RuleId.ToString(),
                    sr.StandardSelfSlotIndex,
                    sr.SelfSlotIndex,
                    sr.RebindReason.ToString(),
                    partyRoster.SelfPosition != PartyPosition.None
                        ? partyRoster.SelfPosition.ToString()
                        : frame.Player.PartyPosition.ToString(),
                    src: nameof(MechanicsCoordinator));
            }
        }

        _slotDebugCount = written;
        return hasSlotGoal;
    }

    internal static int FillSlotMembers(
        in CombatFrame frame,
        in PartyRosterSnapshot partyRoster,
        AllyKinematicsTracker allyKinematics,
        Vector2 playerXZ,
        bool selfIsCasting,
        bool selfHasActiveStationAnchor,
        Vector2 selfStationCenterXZ,
        float selfStationRadiusYalms,
        Span<SlotMemberState> dest)
    {
        var count = 0;
        var selfSlotIndex = EncounterPerceptionPipeline.ResolveLocalPlayerPartySlot(in frame);
        if (count < dest.Length)
        {
            var selfPos = partyRoster.SelfPosition != PartyPosition.None
                ? partyRoster.SelfPosition
                : frame.Player.PartyPosition;
            dest[count++] = new SlotMemberState
            {
                EntityId = frame.Player.ObjectId,
                PartySlotIndex = selfSlotIndex,
                PartyPosition = selfPos,
                Role = frame.Player.Role ?? PartyPositionResolver.InferRole(frame.Player.JobId, frame.Player.Role),
                PositionXZ = playerXZ,
                IsAlive = frame.Player.IsDead != true,
                MoveSpeedYalmsPerSec = NormalMoveSpeedYalmsPerSec,
                IsSelf = true,
                IsCasting = selfIsCasting,
                HasActiveStationAnchor = selfHasActiveStationAnchor,
                ActiveStationCenterXZ = selfStationCenterXZ,
                ActiveStationRadiusYalms = selfStationRadiusYalms
            };
        }

        var party = frame.Party.Span;
        var partySlot = 0;
        for (var i = 0; i < party.Length && count < dest.Length; i++)
        {
            ref readonly var p = ref party[i];
            if (p.ObjectId == 0UL)
                continue;

            var memberSlot = partySlot++;
            if (p.ObjectId == frame.Player.ObjectId)
                continue;
            var pos = p.PositionYalms is { } pp ? new Vector2(pp.X, pp.Z) : Vector2.Zero;
            var partyPos = partyRoster.GetPosition(p.ObjectId);
            if (partyPos == PartyPosition.None)
                partyPos = p.ResolvedPartyPosition;
            var vel = Vector2.Zero;
            if (allyKinematics.TryGetKinematics(p.ObjectId, out var kin) && kin.HasValidVelocity && !kin.IsIncapacitated)
                vel = kin.Velocity;
            dest[count++] = new SlotMemberState
            {
                EntityId = p.ObjectId,
                PartySlotIndex = memberSlot < 8 ? memberSlot : count - 1,
                PartyPosition = partyPos,
                Role = p.Role ?? PartyPositionResolver.InferRole(p.JobId, p.Role),
                PositionXZ = pos,
                PositionUnavailable = p.PositionYalms is null,
                VelocityXZ = vel,
                IsAlive = p.IsDead != true,
                MoveSpeedYalmsPerSec = NormalMoveSpeedYalmsPerSec,
                IsSelf = false,
                IsCasting = p.IsCasting == true
            };
        }

        return count;
    }

    /// <summary>向后兼容动态安全余量收敛估算辅助方法（零堆分配）。</summary>
    internal static float ComputeDynamicExtraSafetyClearance(
        in GoalSpec goal,
        Vector2 playerXZ,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float hardMarginYalms,
        float configuredExtraYalms,
        bool isTurretMode,
        bool isCasting,
        bool hasActiveStationAnchor,
        bool targetInAttackRing)
    {
        var configured = float.IsFinite(configuredExtraYalms) ? MathF.Max(0f, configuredExtraYalms) : 0f;
        if (configured <= 1e-3f || activeHazards.IsEmpty)
            return configured;

        var hardMargin = float.IsFinite(hardMarginYalms) ? MathF.Max(0.10f, hardMarginYalms) : 0.25f;
        var playerMinSdf = EvaluateMinHazardSdfAtTime(activeHazards, playerXZ, nowSec);

        if (goal.Kind is GoalKind.MeleeTargetRing or GoalKind.PositionalSector)
        {
            var ringR = MathF.Max(goal.MinRangeYalms, goal.MaxRangeYalms - 0.15f);
            var bestRingSdf = float.NegativeInfinity;
            var bestPositionalSdf = float.NegativeInfinity;
            var hasPositionalTarget = goal.Kind == GoalKind.PositionalSector && goal.DesiredPositional != PositionalSide.Any;

            for (var i = 0; i < 8; i++)
            {
                var angle = i * (MathF.PI * 0.25f);
                var pt = goal.TargetPosition + (new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * ringR);
                var sdf = EvaluateMinHazardSdfAtTime(activeHazards, pt, nowSec);
                if (sdf > bestRingSdf)
                    bestRingSdf = sdf;
                if (hasPositionalTarget && goal.ComputePositionalPenalty(pt) <= 0.05f && sdf > bestPositionalSdf)
                    bestPositionalSdf = sdf;
            }

            if (bestRingSdf < hardMargin)
                return 0f;

            var effectiveSdf = hasPositionalTarget && bestPositionalSdf >= hardMargin
                ? MathF.Min(bestRingSdf, bestPositionalSdf)
                : bestRingSdf;
            var ringPreservingExtra = Math.Clamp(effectiveSdf - hardMargin - 0.10f, 0f, configured);

            if (targetInAttackRing && playerMinSdf < hardMargin + configured)
            {
                var distToTarget = Vector2.Distance(playerXZ, goal.TargetPosition);
                var radialHeadroom = MathF.Max(0f, goal.MaxRangeYalms - distToTarget - 0.15f);
                return MathF.Min(ringPreservingExtra, radialHeadroom);
            }

            return ringPreservingExtra;
        }

        if (goal.Kind == GoalKind.RangedCircle && targetInAttackRing)
        {
            if (isTurretMode)
            {
                if (isCasting || hasActiveStationAnchor || playerMinSdf < hardMargin + configured)
                    return 0f;

                var distToTarget = Vector2.Distance(playerXZ, goal.TargetPosition);
                var radialHeadroom = MathF.Max(0f, goal.MaxRangeYalms - distToTarget - 0.25f);
                return Math.Clamp(radialHeadroom, 0f, configured);
            }

            var rangedDist = Vector2.Distance(playerXZ, goal.TargetPosition);
            if (rangedDist + configured > goal.MaxRangeYalms)
                return Math.Clamp(goal.MaxRangeYalms - rangedDist - 0.15f, 0f, configured);
        }

        return configured;
    }

    private TraversalStateSnapshot BuildTraversalStateSnapshot(
        in CombatFrame frame,
        Vector3 playerPos3D,
        float nowSec,
        ReadOnlySpan<TraversalStateBinding> stateBindings,
        ReadOnlySpan<PlatformIslandSpec> platformIslands)
    {
        var snapshot = TraversalStateSnapshot.Default;
        snapshot.ElevationY = playerPos3D.Y;

        var playerId = frame.Player.ObjectId;
        if (playerId != 0UL && !stateBindings.IsEmpty)
        {
            var statuses = frame.Statuses.Span;
            var activeMask = TraversalStateMask.None;
            for (var i = 0; i < statuses.Length; i++)
            {
                ref readonly var st = ref statuses[i];
                if (st.TargetObjectId != playerId)
                    continue;

                for (var b = 0; b < stateBindings.Length; b++)
                {
                    if (stateBindings[b].StatusId != st.StatusId)
                        continue;

                    var mask = stateBindings[b].State;
                    activeMask |= mask;
                    var absExpiry = st.RemainingMs is { } remMs && remMs > 0L
                        ? nowSec + (remMs / 1000f)
                        : 0f;
                    var bits = (byte)mask;
                    for (var bit = 0; bit < 8; bit++)
                    {
                        if ((bits & (1 << bit)) != 0)
                        {
                            var existing = snapshot.GetStateExpirySec(bit);
                            if (existing <= 0f || absExpiry <= 0f || absExpiry > existing)
                                snapshot.SetStateExpirySec(bit, absExpiry);
                        }
                    }
                }
            }

            snapshot.ActiveMask = activeMask;
        }

        if (!platformIslands.IsEmpty)
        {
            var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
            var matchedIsland = TraversalStateSnapshot.AnyIsland;
            var bestElevationDiff = float.PositiveInfinity;
            for (var i = 0; i < platformIslands.Length; i++)
            {
                ref readonly var island = ref platformIslands[i];
                var dy = MathF.Abs(playerPos3D.Y - island.ElevationY);
                if (dy > island.EffectiveElevationToleranceY)
                    continue;

                var bounds = island.Bounds.ToArenaBounds();
                if (!bounds.IsUnbounded && !bounds.ContainsPlayer(playerXZ))
                    continue;

                if (dy < bestElevationDiff)
                {
                    bestElevationDiff = dy;
                    matchedIsland = island.IslandId;
                }
            }

            snapshot.CurrentIslandId = matchedIsland;
        }

        var locoFlags = _auras?.ReadLocomotionFlags() ?? PlayerLocomotionFlags.None;
        var flagAirborne = locoFlags.HasSpecialJumping() || (locoFlags & PlayerLocomotionFlags.IsBetweenAreas) != 0;
        var arbiterLocked = _movementArbiter?.IsInTransitLockout == true;
        snapshot.IsAirborneOrLocked = flagAirborne || arbiterLocked;
        snapshot.AirborneLockRemainingSec = arbiterLocked
            ? _movementArbiter!.TransitLockoutRemainingSec
            : (flagAirborne ? 0.40f : 0f);

        if (_actions is not null)
        {
            Span<DutyActionSlotSnapshot> dutySlots = stackalloc DutyActionSlotSnapshot[2];
            var count = _actions.ReadDutyActions(dutySlots);
            if (count > 0)
                snapshot.DutyAction0 = ToDutyActionSlotState(in dutySlots[0]);
            if (count > 1)
                snapshot.DutyAction1 = ToDutyActionSlotState(in dutySlots[1]);
        }

        return snapshot;
    }

    private static DutyActionSlotState ToDutyActionSlotState(in DutyActionSlotSnapshot raw) => new()
    {
        ActionId = raw.ActionId,
        AdjustedActionId = raw.AdjustedActionId,
        IsActive = raw.IsActive,
        CurrentCharges = raw.CurrentCharges,
        MaxCharges = raw.MaxCharges,
        CooldownRemainingSec = raw.CooldownRemainingMs > 0f && float.IsFinite(raw.CooldownRemainingMs)
            ? raw.CooldownRemainingMs / 1000f
            : 0f,
        CastTimeSec = raw.CastTimeMs > 0f && float.IsFinite(raw.CastTimeMs)
            ? raw.CastTimeMs / 1000f
            : 0f,
        IsGcd = raw.IsGcd,
        IsTargetArea = raw.IsTargetArea,
        RangeYalms = raw.RangeYalms
    };

    internal static bool TryResolvePreLockForcedMarchFacing(
        ReadOnlySpan<KinematicsSpec> forcedMarches,
        int localPlayerSlot,
        Vector2 playerXZ,
        float currentFacingRad,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMarginYalms,
        in LatencyBudgetModel budget,
        out float lockedFacingRad)
    {
        lockedFacingRad = 0f;
        var preLockSec = budget.ComputeFacingPreLockSec(isReturnStun: false);
        var earliestEnd = float.PositiveInfinity;
        var chosenIndex = -1;
        for (var i = 0; i < forcedMarches.Length; i++)
        {
            ref readonly var fm = ref forcedMarches[i];
            if (!float.IsFinite(fm.DirectionRad))
                continue;
            if (!fm.TargetPartyMask.IsEmpty && !fm.TargetPartyMask.Has(localPlayerSlot))
                continue;

            var untimed = fm.EndSec <= 0f || !float.IsFinite(fm.EndSec);
            if (!untimed && (nowSec < fm.EndSec - preLockSec || nowSec > fm.EndSec + 0.25f))
                continue;

            var sortKey = untimed ? nowSec : fm.EndSec;
            if (chosenIndex < 0 || sortKey < earliestEnd)
            {
                chosenIndex = i;
                earliestEnd = sortKey;
            }
        }

        if (chosenIndex < 0)
            return false;

        ref readonly var chosen = ref forcedMarches[chosenIndex];
        lockedFacingRad = ResolveForcedMarchFacingRad(
            in chosen,
            playerXZ,
            currentFacingRad,
            in domain,
            activeHazards,
            nowSec,
            safetyMarginYalms);
        return true;
    }

    private static float ResolveForcedMarchFacingRad(
        in KinematicsSpec fm,
        Vector2 playerXZ,
        float currentFacingRad,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        float nowSec,
        float safetyMarginYalms)
    {
        if (fm.SolveOptimalFacing && (!activeHazards.IsEmpty || domain.HasWalkableConstraint))
        {
            var evalSec = fm.EndSec > nowSec && float.IsFinite(fm.EndSec) ? fm.EndSec : nowSec;
            var dist = fm.DistanceYalms > 0f && float.IsFinite(fm.DistanceYalms) ? fm.DistanceYalms : 12f;
            var offset = float.IsFinite(fm.MarchDirectionOffsetRad) ? fm.MarchDirectionOffsetRad : 0f;
            return ForcedMarch.SolveOptimalFacingRad(
                playerXZ,
                currentFacingRad,
                in domain,
                offset,
                dist,
                activeHazards,
                evalSec,
                safetyMarginYalms,
                stopAtWall: fm.StopAtWall || fm.StopAfterWall);
        }

        return fm.DirectionRad;
    }

    private static bool TryResolvePreLockTemporalAnchorFacing(
        ReadOnlySpan<TemporalAnchorSpec> anchors,
        float nowSec,
        in LatencyBudgetModel budget,
        out float lockedFacingRad)
    {
        lockedFacingRad = 0f;
        var preLockSec = budget.ComputeFacingPreLockSec(isReturnStun: true);
        var earliestDeadline = float.PositiveInfinity;
        var found = false;
        for (var i = 0; i < anchors.Length; i++)
        {
            ref readonly var anchor = ref anchors[i];
            if (!anchor.HasFacingLock || !float.IsFinite(anchor.LockFacingRad))
                continue;

            var deadline = anchor.FreezeBeforeSec > 0f && float.IsFinite(anchor.FreezeBeforeSec)
                ? anchor.FreezeBeforeSec
                : anchor.ReturnAtSec;
            var untimed = deadline <= 0f || !float.IsFinite(deadline);
            if (!untimed && (nowSec < deadline - preLockSec || nowSec > deadline + 0.25f))
                continue;

            var sortKey = untimed ? nowSec : deadline;
            if (!found || sortKey < earliestDeadline)
            {
                found = true;
                earliestDeadline = sortKey;
                lockedFacingRad = anchor.LockFacingRad;
            }
        }

        return found;
    }

    private static bool IsPartyLeavingDungeonArena(
        in CombatFrame frame, in ArenaBounds arena, Vector2 playerXZ, bool requireBossGone)
    {
        if (frame.Encounter is not { IsDungeon: true, InBossBattle: true }
            || frame.Encounter.IsHighEndDuty == true || frame.Encounter.InDeepDungeon == true || frame.Party.Length > 4
            || arena.Kind is not (ArenaBoundsKind.Circle or ArenaBoundsKind.Rect or ArenaBoundsKind.ConvexPolygon)
            || arena.SignedDistanceInside(playerXZ) >= CenterDriftEdgeTriggerDistanceYalms)
            return false;

        // Two allies at the same edge, at least one beyond the raw boundary. Keep counting allies farther down the exit.
        var atExit = 0;
        var crossed = false;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0 || member.ObjectId == frame.Player.ObjectId
                || member.IsDead != false || member.PositionYalms is not { } pos)
                continue;
            var ally = new Vector2(pos.X, pos.Z);
            if (Vector2.DistanceSquared(ally, playerXZ) >= Vector2.DistanceSquared(ally, arena.Center))
                continue;
            var distance = arena.SignedDistanceInside(ally, applyPlayerInset: false);
            if (distance <= CenterDriftEdgeTriggerDistanceYalms)
            {
                atExit++;
                crossed |= distance < 0f;
            }
        }
        if (atExit < 2 || !crossed)
            return false;

        // Untargetable bosses may appear friendly. Keep boundary recovery until they despawn.
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsDead == true || entity.Category == CombatEntityCategory.PartyMember)
                continue;
            var enemy = entity.IsBoss == true || entity.IsHostile == true || entity.Category == CombatEntityCategory.Hostile;
            if (!enemy && entity.ObjectKind != EntityObjectKind.BattleNpc)
                continue;
            if (entity.InCombat == false && entity.PositionYalms is { } pos && !arena.ContainsRawPoint(new Vector2(pos.X, pos.Z)))
                continue;
            if (entity is { IsCasting: true, Category: CombatEntityCategory.Friendly, IsHostile: false, IsBoss: false }
                && entity.OwnerObjectId is > 0UL and var ownerId && IsPartyOwner(ownerId, in frame))
                continue;
            if (entity.IsCasting == true || (entity.ObjectKind == EntityObjectKind.BattleNpc && entity.IsBoss is null))
                return false;
            if (enemy && (requireBossGone || entity.IsTargetable != false))
                return false;
        }
        return true;
    }

    private static bool IsPartyOwner(ulong ownerId, in CombatFrame frame)
    {
        if (ownerId == frame.Player.ObjectId)
            return true;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == ownerId)
                return true;
        }
        return false;
    }

    private static bool HasAnyAttackableHostile(ReadOnlySpan<EntitySnapshot> entities)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.IsHostile == true && e.IsTargetable == true && e.IsDead == false)
                return true;
        }

        return false;
    }

    internal static bool IsPointInsideAnyHazard(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float nowSec,
        float margin,
        float horizonSec = 0f,
        float snapshotCushionSec = 0f)
    {
        var toSec = nowSec + MathF.Max(0f, horizonSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                continue;

            if (horizonSec > 0f)
            {
                if (h.StartSec - snapshotCushionSec > toSec)
                    continue;
                var winStart = MathF.Max(nowSec, h.StartSec);
                var winEnd = MathF.Min(toSec, h.EndSec);
                if (h.IsMovingOrRotating && winEnd > winStart + 1e-4f)
                {
                    var dt = winEnd - winStart;
                    var steps = Math.Clamp((int)MathF.Ceiling(dt * 4f), 4, 16);
                    for (var s = 0; s <= steps; s++)
                    {
                        var t = winStart + (dt * (s / (float)steps));
                        var sdf = h.SignedDistanceAt(pointXZ, t);
                        if (float.IsNaN(sdf) || sdf < margin)
                            return true;
                    }
                    continue;
                }

                var evalSec = MathF.Max(nowSec, MathF.Min(h.StartSec, toSec));
                if (h.SignedDistanceAt(pointXZ, evalSec) < margin)
                    return true;
            }
            else if (h.SignedDistanceAt(pointXZ, nowSec) < margin)
            {
                return true;
            }
        }

        return false;
    }

    internal static float EvaluateMinHazardSdfAtTime(ReadOnlySpan<HazardPrimitive> hazards, Vector2 pointXZ, float nowSec)
    {
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                continue;
            var sdf = h.SignedDistanceAt(pointXZ, nowSec);
            if (sdf < minSdf)
                minSdf = sdf;
        }

        return minSdf;
    }

    /// <summary>
    /// 评估冰面滑行（ThinIce）预像与落点安全性（零堆分配）。
    /// 当 <paramref name="stopAtWall"/> 为 true 时沿滑行射线夹紧至可行走场地边缘（供 Wave 4 接入 KinematicsSpec.StopAtWall）。
    /// </summary>
    internal static void EvaluateThinIceSlide(
        Vector2 playerXZ,
        float facingRad,
        float slideDistanceYalms,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        float evalSec,
        float safetyMarginYalms,
        out Vector2 landingXZ,
        out bool landingSafe,
        bool stopAtWall = false)
    {
        var dist = float.IsFinite(slideDistanceYalms) && slideDistanceYalms > 0f ? slideDistanceYalms : 0f;
        var hasBoundary = domain.HasWalkableConstraint;
        if (dist <= 1e-4f || !float.IsFinite(facingRad))
        {
            landingXZ = playerXZ;
            landingSafe = (!hasBoundary || domain.ContainsWalkable(playerXZ, evalSec))
                && !IsPointInsideAnyHazard(hazards, playerXZ, evalSec, safetyMarginYalms);
            return;
        }

        var dir = MechanicsMath.DirectionFromFacing(facingRad);
        var rawLanding = playerXZ + (dir * dist);
        if (stopAtWall && hasBoundary && domain.ContainsWalkable(playerXZ, evalSec) && !domain.ContainsWalkable(rawLanding, evalSec))
        {
            var lo = 0f;
            var hi = 1f;
            for (var iter = 0; iter < 8; iter++)
            {
                var mid = 0.5f * (lo + hi);
                var probe = Vector2.Lerp(playerXZ, rawLanding, mid);
                if (domain.ContainsWalkable(probe, evalSec))
                    lo = mid;
                else
                    hi = mid;
            }
            landingXZ = Vector2.Lerp(playerXZ, rawLanding, lo);
        }
        else
        {
            landingXZ = rawLanding;
        }

        var inBounds = !hasBoundary || domain.ContainsWalkable(landingXZ, evalSec);
        if (!inBounds || IsPointInsideAnyHazard(hazards, landingXZ, evalSec, safetyMarginYalms))
        {
            landingSafe = false;
            return;
        }

        // 中段采样：防止滑行路径穿越场地空洞、动态地面缺口、学习即死边界或持续毒池。
        if (hasBoundary)
        {
            for (var s = 1; s <= 3; s++)
            {
                var probe = Vector2.Lerp(playerXZ, landingXZ, s * 0.25f);
                if (!domain.ContainsWalkable(probe, evalSec))
                {
                    landingSafe = false;
                    return;
                }
            }
        }
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (KnockbackPreImage.BlocksTransitDuringKnockback(in h, evalSec)
                && KnockbackPreImage.EvaluateTransitMinSdf(in h, playerXZ, landingXZ, evalSec) < safetyMarginYalms)
            {
                landingSafe = false;
                return;
            }
        }
        landingSafe = true;
    }

    /// <summary>
    /// 评估冰面滑行（ThinIce）面向约束：若当前朝向滑行会撞入危险或出界，则采样 16 个方向寻找最近安全朝向锁向（零堆分配）。
    /// </summary>
    internal static bool TryResolveThinIceFacingConstraint(
        ReadOnlySpan<KinematicsSpec> thinIces,
        int localPlayerSlot,
        Vector2 playerXZ,
        float currentFacingRad,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        float nowSec,
        float safetyMarginYalms,
        in LatencyBudgetModel budget,
        out float lockedFacingRad,
        out Vector2 projectedLandingXZ,
        out bool currentFacingSafe,
        bool stopAtWall = false)
    {
        lockedFacingRad = currentFacingRad;
        projectedLandingXZ = playerXZ;
        currentFacingSafe = true;

        var preLockSec = budget.ComputeFacingPreLockSec(isReturnStun: false);
        var earliestEnd = float.PositiveInfinity;
        var foundIndex = -1;
        for (var i = 0; i < thinIces.Length; i++)
        {
            ref readonly var ti = ref thinIces[i];
            if (!ti.TargetPartyMask.IsEmpty && !ti.TargetPartyMask.Has(localPlayerSlot))
                continue;

            var untimed = ti.EndSec <= 0f || !float.IsFinite(ti.EndSec);
            if (!untimed && (nowSec < ti.EndSec - preLockSec || nowSec > ti.EndSec + 0.25f))
                continue;

            var sortKey = untimed ? nowSec : ti.EndSec;
            if (foundIndex < 0 || sortKey < earliestEnd)
            {
                earliestEnd = sortKey;
                foundIndex = i;
            }
        }

        if (foundIndex < 0)
            return false;

        ref readonly var active = ref thinIces[foundIndex];
        var evalSec = active.EndSec > nowSec && float.IsFinite(active.EndSec) ? active.EndSec : nowSec;
        var slideDist = active.DistanceYalms > 0f && float.IsFinite(active.DistanceYalms) ? active.DistanceYalms : 10f;
        var preferredFacing = float.IsFinite(active.DirectionRad) && active.DirectionRad != 0f
            ? active.DirectionRad
            : currentFacingRad;

        var effectiveStopAtWall = stopAtWall || active.StopAtWall;

        EvaluateThinIceSlide(playerXZ, preferredFacing, slideDist, in domain, hazards, evalSec, safetyMarginYalms, out projectedLandingXZ, out currentFacingSafe, effectiveStopAtWall);
        if (currentFacingSafe)
        {
            lockedFacingRad = preferredFacing;
            return true;
        }

        const int SampleCount = 16;
        var bestAngleDiff = float.PositiveInfinity;
        var foundSafe = false;
        var bestFacing = preferredFacing;
        var bestLanding = projectedLandingXZ;
        for (var s = 0; s < SampleCount; s++)
        {
            var candFacing = MechanicsMath.WrapAngleRad((s * (MathF.Tau / SampleCount)) - MathF.PI);
            EvaluateThinIceSlide(playerXZ, candFacing, slideDist, in domain, hazards, evalSec, safetyMarginYalms, out var candLanding, out var candSafe, effectiveStopAtWall);
            if (!candSafe)
                continue;

            var diff = MathF.Abs(MechanicsMath.WrapAngleRad(candFacing - preferredFacing));
            if (diff < bestAngleDiff)
            {
                bestAngleDiff = diff;
                bestFacing = candFacing;
                bestLanding = candLanding;
                foundSafe = true;
            }
        }

        if (!foundSafe)
            return false;

        lockedFacingRad = bestFacing;
        projectedLandingXZ = bestLanding;
        return true;
    }

    /// <summary>
    /// 评估错乱指路/旋转指针（Misdirection/Spinning）移动门控：仅当当前指针方向与期望移动方向夹角足够小时放行移动。
    /// Spinning 状态收紧放行锥半角以避免高速旋转时跑偏。
    /// </summary>
    internal static bool EvaluateMisdirectionMovementGate(
        float pointerAngleRad,
        Vector2 desiredMoveDirXZ,
        bool isSpinning,
        float baseConeHalfAngleRad = 0.35f)
    {
        if (!float.IsFinite(pointerAngleRad) || desiredMoveDirXZ.LengthSquared() <= 1e-6f)
            return false;

        var desiredAngle = MathF.Atan2(desiredMoveDirXZ.X, desiredMoveDirXZ.Y);
        var halfCone = isSpinning
            ? MathF.Min(baseConeHalfAngleRad, 0.22f)
            : MathF.Max(0.05f, baseConeHalfAngleRad);
        return MathF.Abs(MechanicsMath.WrapAngleRad(pointerAngleRad - desiredAngle)) <= halfCone;
    }
}
