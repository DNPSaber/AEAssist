using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>混合避险求解器的 L0 候选采集、几何求交、击退避让与应急逃生兜底。</summary>
public sealed partial class HybridAvoidanceSolver
{
    private static int CollectL0Candidates(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        float nowSec,
        in SolverConfig cfg,
        Span<Vector2> dest,
        bool includeSelfStayCandidate = false,
        bool hasPrevSafeTarget = false,
        Vector2 prevSafeTarget = default)
    {
        var selfPos = player.Position;
        var count = 0;

        if (includeSelfStayCandidate && count < dest.Length)
            dest[count++] = selfPos;

        // 玩家已被击退或缩圈至有界场地/学习即死边界外时，注入带安全内缩的最近返场点、场地边缘与中心点作为 L0 返场候选。
        var outsideArena = !domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(selfPos);
        var outsideLearned = !domain.LearnedDeathwall.IsUnbounded && !domain.LearnedDeathwall.ContainsPlayer(selfPos);
        if (outsideArena || outsideLearned)
        {
            var insetReturn = domain.ClampWalkable(selfPos, nowSec, extraMargin: 0.25f);
            if (count < dest.Length)
                dest[count++] = insetReturn;

            var edgeReturn = domain.ClampWalkable(selfPos, nowSec);
            if (count < dest.Length && Vector2.DistanceSquared(edgeReturn, insetReturn) > 0.01f)
                dest[count++] = edgeReturn;

            var boundsCenter = !domain.Arena.IsUnbounded ? domain.Arena.Center : domain.LearnedDeathwall.Center;
            var centerReturn = domain.ClampWalkable(boundsCenter, nowSec);
            if (count < dest.Length
                && Vector2.DistanceSquared(centerReturn, insetReturn) > 0.01f
                && Vector2.DistanceSquared(centerReturn, edgeReturn) > 0.01f)
            {
                dest[count++] = centerReturn;
            }
        }

        if (useLayeredObjective)
            count += hardConstraints.EmitIntersectionCandidates(selfPos, player.HasActiveStationAnchor, nowSec, dest[count..]);
        else
            count += goal.EmitGoalCandidates(selfPos, dest[count..]);

        var stationSafeMargin = cfg.SafetyMarginYalms + MathF.Max(0.15f, cfg.ArrivalDeadbandYalms * 0.75f);
        var escapeMargin = ComputeEscapeMargin(in cfg);
        var tightCombatMargin = cfg.SafetyMarginYalms + 0.08f;

        if (hasPrevSafeTarget && count < dest.Length)
            dest[count++] = prevSafeTarget;

        if (combatValue.IsActive && count < dest.Length)
        {
            count += combatValue.EmitValueCandidates(selfPos, dest[count..], cfg.ArrivalDeadbandYalms);

            // 近战攻击环与活跃危险边界解析求交：精确捕捉贴着 hitbox + 3y 边缘零 DPS 损失的安全角点。
            if (combatValue.HasCombatTarget && combatValue.IsMelee)
            {
                var meleeRingR = MathF.Max(0.5f, combatValue.EffectiveMaxAttackRangeYalms - 0.06f);
                for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
                {
                    var hz = ws.Hazards[i].AtTime(nowSec);
                    count += EmitHazardCircleIntersections(in hz, combatValue.TargetPositionXZ, meleeRingR, tightCombatMargin, dest[count..]);
                }
            }
        }

        // 通用数据驱动空间价值区边界采样（零职业特化：按 ZoneFlags 驱动圆环与危险交点采样）。
        for (var zi = 0; zi < player.ValueZones.Count && count < dest.Length; zi++)
        {
            var zone = player.ValueZones[zi];
            if (!zone.IsActiveAt(nowSec) || zone.Shape != ZoneShapeKind.Circle)
                continue;
            var wantRing = (zone.Flags & ZoneFlags.SampleBoundaryRing) != 0 && zone.BoundarySampleCount > 0;
            var wantIntersect = (zone.Flags & ZoneFlags.IntersectActiveHazards) != 0;
            if (!wantRing && !wantIntersect)
                continue;

            var zCenter = zone.CenterXZ;
            var zRadius = zone.Param1;
            var toSelf = selfPos - zCenter;
            var toSelfLen = toSelf.Length();
            if (count < dest.Length)
                dest[count++] = toSelfLen > zRadius
                    ? zCenter + (toSelf * (zRadius / toSelfLen))
                    : selfPos;
            if (count < dest.Length)
                dest[count++] = zCenter;

            if (wantIntersect)
            {
                for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
                {
                    var hz = ws.Hazards[i].AtTime(nowSec);
                    count += EmitHazardCircleIntersections(in hz, zCenter, zRadius, stationSafeMargin, dest[count..]);
                }
            }

            if (wantRing)
            {
                var ringSamples = zone.BoundarySampleCount;
                var ringR = MathF.Max(0.1f, zRadius - 0.05f);
                for (var k = 0; k < ringSamples && count < dest.Length; k++)
                {
                    var angle = k * (2f * MathF.PI / ringSamples);
                    var (s, c) = MathF.SinCos(angle);
                    dest[count++] = zCenter + new Vector2(s * ringR, c * ringR);
                }
            }
        }

        var preHazardCount = count;
        var hasPrimaryAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var primaryAnchor);
        Span<Vector2> tightProjBuf = stackalloc Vector2[8];
        for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
        {
            var hz = ws.Hazards[i].AtTime(nowSec);
            if (hz.SignedDistance(selfPos) < cfg.SafetyMarginYalms + 0.5f)
            {
                count += hz.EmitEscapeProjections(selfPos, escapeMargin, dest[count..]);
                if (combatValue.IsActive && count < dest.Length)
                {
                    if (cfg.TurretModeEnabled)
                    {
                        count += hz.EmitEscapeProjections(selfPos, tightCombatMargin, dest[count..]);
                    }
                    else
                    {
                        // 非炮台模式仅当紧贴安全边沿的投影能真实保留近战攻击环、驻留锚点或滑步可达性时才发射，
                        // 避免在纯大圈撤离场景中把逃生目标压回 ArrivalDeadband 以内。
                        var tightCount = hz.EmitEscapeProjections(selfPos, tightCombatMargin, tightProjBuf);
                        for (var k = 0; k < tightCount && count < dest.Length; k++)
                        {
                            var tp = tightProjBuf[k];
                            var preservesCombatValue = (combatValue.IsMelee && combatValue.HasCombatTarget && combatValue.IsWithinAttackRange(tp))
                                || (hasPrimaryAnchor && primaryAnchor.Contains(tp, cfg.EffectiveTuning.L0.DefaultStationStayToleranceYalms))
                                || (combatValue.IsCasting && combatValue.SlidecastReachYalms > 0.05f && Vector2.Distance(selfPos, tp) <= combatValue.SlidecastReachYalms + 0.05f);
                            if (preservesCombatValue)
                                dest[count++] = tp;
                        }
                    }
                }
            }
            if (hz.IsMovingOrRotating
                && hz.Kind == HazardKind.Circle
                && !hz.IsInvertedSafeZone
                && hz.LinearVelocity.LengthSquared() > 1e-4f
                && count < dest.Length)
            {
                count += EmitMovingCircleCorridorSidesteps(ws, i, in hz, selfPos, nowSec, cfg.L0HorizonSafeSec, cfg.SafetyMarginYalms, escapeMargin, dest[count..]);
            }
            if (count < dest.Length)
                count += hz.EmitAnalyticalFeaturePoints(selfPos, escapeMargin, dest[count..]);

            // 若存在活跃击退逆像，额外发射绕开落点并发毒池/AoE 的径向/定向逆像起跳候选点。
            if (hz.Kind == HazardKind.KnockbackPreImage && count < dest.Length)
                count += EmitKnockbackLandingAvoidanceCandidates(ws, in domain, in hz, selfPos, escapeMargin, dest[count..], cfg.EffectiveTuning.L0.KnockbackRingCount);
        }

        // 若存在多硬约束且部分逃生投影点偏离约束交集，做一次交集投影以捕捉“避险 + 多约束交集”重叠区。
        if (useLayeredObjective && hardConstraints.Count >= 2)
        {
            var limit = Math.Min(count, preHazardCount + 10);
            for (var i = preHazardCount; i < limit && count < dest.Length; i++)
            {
                var proj = hardConstraints.ProjectOntoAll(dest[i], player.HasActiveStationAnchor, nowSec);
                if (Vector2.DistanceSquared(proj, dest[i]) > 0.04f)
                    dest[count++] = proj;
            }
        }

        // 若存在 Stage +1/+2 未来前瞻危险，补充 Stage 0 ∩ Stage +1 联合交集候选点。
        if (ws.ActiveFutureHazardCount > 0 && count < dest.Length)
        {
            count = MultiWaveLookahead.EmitStage0FutureIntersectionCandidates(
                ws, in domain, selfPos, in combatValue, nowSec, escapeMargin, dest, count, in cfg);
        }

        return count;
    }

    private static int EmitKnockbackLandingAvoidanceCandidates(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in HazardPrimitive kbHazard,
        Vector2 selfPos,
        float escapeMargin,
        Span<Vector2> dest,
        int knockbackRingCount)
    {
        if (dest.IsEmpty)
            return 0;

        var count = 0;
        var extras = kbHazard.KnockbackExtras;
        if (extras.ScopeShape is { } scope)
        {
            var scopePrim = scope.ToPrimitive();
            if (scopePrim.SignedDistance(selfPos) <= 0f)
                count += scopePrim.EmitEscapeProjections(selfPos, escapeMargin, dest[count..]);
        }

        if (extras.SafeWallCount > 0 && count < dest.Length)
        {
            var walls = extras.SafeWalls;
            var wallCount = Math.Min(extras.SafeWallCount, (byte)8);
            for (var i = 0; i < wallCount && count < dest.Length; i++)
            {
                var seg = walls[i];
                var mid = (seg.A + seg.B) * 0.5f;
                var pushDir = kbHazard.KnockbackMode == KnockbackPreImageMode.SplitLeftRight
                    ? KnockbackPreImage.ResolveSplitLeftRightDirection(kbHazard.Origin, kbHazard.FacingRadians, mid)
                    : (kbHazard.KnockbackMode is KnockbackPreImageMode.DirectionalInCircle or KnockbackPreImageMode.DirectionalInRect
                        ? kbHazard.Origin
                        : Vector2.Normalize(mid - kbHazard.Origin));
                if (!float.IsFinite(pushDir.X) || !float.IsFinite(pushDir.Y) || pushDir.LengthSquared() < 1e-6f)
                    continue;
                dest[count++] = domain.ClampWalkable(mid - (pushDir * MathF.Max(escapeMargin + 1.0f, 1.5f)), kbHazard.StartSec);
            }
        }

        if (kbHazard.KnockbackMode == KnockbackPreImageMode.SplitLeftRight)
        {
            var dirPlus = MechanicsMath.DirectionFromFacing(kbHazard.FacingRadians + (MathF.PI * 0.5f));
            var selfPushDir = KnockbackPreImage.ResolveSplitLeftRightDirection(kbHazard.Origin, kbHazard.FacingRadians, selfPos);
            var safeHalfSpan = kbHazard.Param2 > kbHazard.Param1 + 1.0f
                ? MathF.Max(1.0f, kbHazard.Param2 - kbHazard.Param1 - escapeMargin)
                : 1.0f;
            Span<Vector2> proj = stackalloc Vector2[8];
            for (var sign = -1; sign <= 1 && count < dest.Length; sign += 2)
            {
                var pushDir = sign > 0 ? dirPlus : -dirPlus;
                var pushVec = pushDir * kbHazard.Param1;
                // 采样分界线两侧起跳点及中心弦外侧安全带，兼顾中心直线（如 Rush）与圆形边界击退逆像。
                var sideSeed = kbHazard.Origin + (pushDir * 1.0f);
                dest[count++] = domain.ClampWalkable(sideSeed, kbHazard.StartSec);
                if (count < dest.Length && safeHalfSpan > 1.5f)
                {
                    var bandSeed = kbHazard.SecondaryPoint + (pushDir * safeHalfSpan);
                    dest[count++] = domain.ClampWalkable(bandSeed, kbHazard.StartSec);
                }

                var launch = Vector2.Dot(pushDir, selfPushDir) > 0f ? selfPos : sideSeed;
                var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in kbHazard, launch);
                var slideVec = landing - launch;
                var slideLen = slideVec.Length();
                var slideDir = slideLen > 1e-5f ? slideVec / slideLen : pushDir;
                var effectivePush = slideLen > 1e-5f ? slideVec : pushVec;

                // 针对同时存在的非击退危险（如中心 Rush 矩形或穿行毒池），生成避开落点与滑行路径的起跳候选。
                for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
                {
                    ref readonly var other = ref ws.Hazards[i];
                    if (other.Kind == HazardKind.KnockbackPreImage || other.EndSec <= kbHazard.StartSec - 0.1f || other.StartSec > kbHazard.StartSec + 0.6f)
                        continue;
                    var atImpact = other.AtTime(kbHazard.StartSec);
                    var centerSeed = kbHazard.SecondaryPoint + (pushDir * 0.5f);
                    if (atImpact.SignedDistance(centerSeed) < escapeMargin)
                    {
                        var cn = atImpact.EmitEscapeProjections(centerSeed, escapeMargin, proj);
                        for (var k = 0; k < cn && count < dest.Length; k++)
                            dest[count++] = domain.ClampWalkable(proj[k], kbHazard.StartSec);
                    }
                    if (atImpact.SignedDistance(landing) < escapeMargin)
                    {
                        var n = atImpact.EmitEscapeProjections(landing, escapeMargin, proj);
                        for (var k = 0; k < n && count < dest.Length; k++)
                            dest[count++] = domain.ClampWalkable(proj[k] - effectivePush, kbHazard.StartSec);
                    }
                    else if (slideLen > 1e-5f
                        && KnockbackPreImage.BlocksTransitDuringKnockback(in other, kbHazard.StartSec)
                        && KnockbackPreImage.EvaluateTransitMinSdf(in other, launch, landing, kbHazard.StartSec) < escapeMargin)
                    {
                        EmitKnockbackTransitBypassCandidates(
                            in atImpact, launch, slideDir, slideLen, escapeMargin, in domain, kbHazard.StartSec, proj, dest, ref count);
                    }
                }
            }
            return count;
        }

        var isDirectional = kbHazard.KnockbackMode is KnockbackPreImageMode.DirectionalInCircle or KnockbackPreImageMode.DirectionalInRect;
        if (isDirectional)
        {
            var pushVec = kbHazard.Origin * kbHazard.Param1;
            var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in kbHazard, selfPos);
            var slideVec = landing - selfPos;
            var slideLen = slideVec.Length();
            var slideDir = slideLen > 1e-5f ? slideVec / slideLen : kbHazard.Origin;
            Span<Vector2> proj = stackalloc Vector2[8];
            for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
            {
                ref readonly var other = ref ws.Hazards[i];
                if (other.Kind == HazardKind.KnockbackPreImage || other.EndSec <= kbHazard.StartSec - 0.1f || other.StartSec > kbHazard.StartSec + 0.6f)
                    continue;
                var atImpact = other.AtTime(kbHazard.StartSec);
                if (atImpact.SignedDistance(landing) < escapeMargin)
                {
                    var n = atImpact.EmitEscapeProjections(landing, escapeMargin, proj);
                    for (var k = 0; k < n && count < dest.Length; k++)
                        dest[count++] = domain.ClampWalkable(proj[k] - pushVec, kbHazard.StartSec);
                }
                else if (slideLen > 1e-5f
                    && KnockbackPreImage.BlocksTransitDuringKnockback(in other, kbHazard.StartSec)
                    && KnockbackPreImage.EvaluateTransitMinSdf(in other, selfPos, landing, kbHazard.StartSec) < escapeMargin)
                {
                    EmitKnockbackTransitBypassCandidates(
                        in atImpact, selfPos, slideDir, slideLen, escapeMargin, in domain, kbHazard.StartSec, proj, dest, ref count);
                }
            }
            return count;
        }

        // 径向击退：围绕击退源点按 8 个方位角采样安全起跳环（含贴近源点的内环），避开落点侧并发毒池。
        var origin = kbHazard.Origin;
        var toSelf = selfPos - origin;
        var baseDist = Math.Clamp(toSelf.Length(), 1.0f, MathF.Max(1.5f, kbHazard.Param2 - MathF.Abs(kbHazard.Param1) - escapeMargin));
        var innerDist = MathF.Min(baseDist, 2.5f);
        var baseAngle = toSelf.LengthSquared() > 1e-5f ? MathF.Atan2(toSelf.X, toSelf.Y) : 0f;
        var ringCount = Math.Max(2, knockbackRingCount);
        for (var k = 1; k < ringCount && count < dest.Length; k++)
        {
            var ang = baseAngle + (k * (2f * MathF.PI / ringCount));
            var dir = HazardPrimitive.DirectionFromFacing(ang);
            dest[count++] = domain.ClampWalkable(origin + (dir * baseDist), kbHazard.StartSec);
            if (innerDist + 0.75f < baseDist && count < dest.Length)
                dest[count++] = domain.ClampWalkable(origin + (dir * innerDist), kbHazard.StartSec);
        }
        return count;
    }

    private static int EmitHazardCircleIntersections(
        in HazardPrimitive hz,
        Vector2 llCenter,
        float llRadius,
        float margin,
        Span<Vector2> dest)
    {
        var count = 0;
        switch (hz.Kind)
        {
            case HazardKind.Circle:
                count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.GetEscapeRadius(margin), dest);
                break;
            case HazardKind.Donut:
                if (hz.IsInvertedSafeZone)
                {
                    if (hz.Param1 > margin + 0.05f)
                        count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.Param1 - margin, dest);
                    if (count < dest.Length)
                        count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.Param2 + margin, dest[count..]);
                }
                else
                {
                    count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.Param1 + margin, dest);
                    if (hz.Param2 > margin + 0.05f && count < dest.Length)
                        count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.Param2 - margin, dest[count..]);
                }
                break;
            case HazardKind.Rect:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(hz.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var sign = hz.IsInvertedSafeZone ? -1f : 1f;
                var hw = MathF.Max(0f, hz.Param2 + (sign * margin));
                var fl = hz.Param1 + (sign * margin);
                var bl = hz.Param3 + (sign * margin);
                count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (right * hw), fwd, dest);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin - (right * hw), fwd, dest[count..]);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (fwd * fl), right, dest[count..]);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin - (fwd * bl), right, dest[count..]);
                break;
            }
            case HazardKind.Cross:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(hz.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var hw = MathF.Max(0f, hz.IsInvertedSafeZone ? hz.Param2 - margin : hz.Param2 + margin);
                count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (right * hw), fwd, dest);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin - (right * hw), fwd, dest[count..]);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (fwd * hw), right, dest[count..]);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin - (fwd * hw), right, dest[count..]);
                break;
            }
            case HazardKind.Cone:
            {
                var halfAngle = hz.Param2;
                var dir1 = HazardPrimitive.DirectionFromFacing(hz.FacingRadians + halfAngle);
                var dir2 = HazardPrimitive.DirectionFromFacing(hz.FacingRadians - halfAngle);
                var n1 = new Vector2(dir1.Y, -dir1.X);
                var n2 = new Vector2(-dir2.Y, dir2.X);
                var sign = hz.IsInvertedSafeZone ? -1f : 1f;
                count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (n1 * (sign * margin)), dir1, dest);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (n2 * (sign * margin)), dir2, dest[count..]);
                if (count < dest.Length)
                    count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.GetEscapeRadius(margin), dest[count..]);
                break;
            }
        }
        return count;
    }

    private static int EmitCircleCircleIntersections(Vector2 c0, float r0, Vector2 c1, float r1, Span<Vector2> dest)
    {
        if (dest.IsEmpty || r0 <= 0f || r1 <= 0f)
            return 0;

        var dVec = c1 - c0;
        var d = dVec.Length();
        if (d < 1e-5f || d > r0 + r1 || d < MathF.Abs(r0 - r1))
            return 0;

        var a = ((r0 * r0) - (r1 * r1) + (d * d)) / (2f * d);
        var hSq = (r0 * r0) - (a * a);
        var unit = dVec / d;
        var mid = c0 + (unit * a);
        if (hSq <= 1e-6f)
        {
            dest[0] = mid;
            return 1;
        }

        var h = MathF.Sqrt(hSq);
        var perp = new Vector2(-unit.Y, unit.X) * h;
        var count = 0;
        dest[count++] = mid + perp;
        if (count < dest.Length)
            dest[count++] = mid - perp;
        return count;
    }

    private static int EmitLineCircleIntersections(Vector2 circleCenter, float radius, Vector2 linePt, Vector2 lineDir, Span<Vector2> dest)
    {
        if (dest.IsEmpty || radius <= 0f)
            return 0;

        var lenSq = lineDir.LengthSquared();
        if (lenSq < 1e-6f)
            return 0;

        var dir = lineDir / MathF.Sqrt(lenSq);
        var m = linePt - circleCenter;
        var b = Vector2.Dot(m, dir);
        var c = m.LengthSquared() - (radius * radius);
        var disc = (b * b) - c;
        if (disc < 0f)
            return 0;

        if (disc <= 1e-6f)
        {
            dest[0] = linePt - (dir * b);
            return 1;
        }

        var sqrtDisc = MathF.Sqrt(disc);
        var count = 0;
        dest[count++] = linePt + (dir * (-b + sqrtDisc));
        if (count < dest.Length)
            dest[count++] = linePt + (dir * (-b - sqrtDisc));
        return count;
    }

    private Vector2 ComputeEmergencyEscapePoint(
        SolverWorkspace ws, in WalkableDomain domain, Vector2 selfPos, float nowSec, float earliestThreatSec,
        float speed, ulong occupiedCircles, in SolverConfig cfg)
    {
        var useActiveHorizon = !float.IsFinite(earliestThreatSec);
        var evalSec = useActiveHorizon ? nowSec : MathF.Max(nowSec, earliestThreatSec);
        var best = selfPos;
        var bestSdf = EvaluateEmergencyFallbackSdf(ws, selfPos, nowSec, evalSec, useActiveHorizon, in cfg);
        if (float.IsNaN(bestSdf))
            bestSdf = float.NegativeInfinity;
        var minMoveDist = MathF.Max(0.35f, cfg.ArrivalDeadbandYalms);

        // 紧急回退承诺迟滞 + 大跳防抖（根治 T1208 56 Hz / 24-yalm 对称平局来回翻转）：
        // 1. 保持上一帧有效应急目标；
        // 2. 最小承诺窗（0.45s）内除找到真正安全点（sdf >= 0）外拒绝切换；
        // 3. 切换距离 > 6y 的远端候选需至少 +2.50y 显著 SDF 优势，近端需 +1.25y。
        var hyst = cfg.EffectiveTuning.Hysteresis;
        var hasCommitted = _hasLastEmergencyTarget
            && MathF.Abs(nowSec - _lastEmergencySec) <= hyst.EmergencyHysteresisWindowSec;
        var committedClamped = selfPos;
        var committedSdf = float.NegativeInfinity;
        var inMinCommitWindow = false;
        var switchThresholdSdf = bestSdf;
        if (hasCommitted)
        {
            committedClamped = domain.ClampWalkable(_lastEmergencyTarget, evalSec);
            var committedValid = domain.ContainsWalkable(committedClamped, evalSec)
                && AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, committedClamped, nowSec, evalSec);
            var prevSdf = committedValid
                ? EvaluateEmergencyFallbackSdf(ws, committedClamped, nowSec, evalSec, useActiveHorizon, in cfg)
                : float.NaN;
            if (committedValid
                && !float.IsNaN(prevSdf)
                && (bestSdf < 0f || prevSdf >= 0f)
                && prevSdf >= bestSdf - hyst.EmergencyKeepCommittedMaxLossSdf)
            {
                best = committedClamped;
                bestSdf = prevSdf;
                committedSdf = prevSdf;
                inMinCommitWindow = (nowSec - _lastEmergencySwitchSec) >= 0f
                    && (nowSec - _lastEmergencySwitchSec) < hyst.EmergencyMinCommitSec;
                switchThresholdSdf = prevSdf + hyst.EmergencyHysteresisMarginYalms;
            }
            else
            {
                hasCommitted = false;
            }
        }

        var escapeMargin = ComputeEscapeMargin(in cfg) + 0.05f;
        var bestDistSq = Vector2.DistanceSquared(selfPos, best);
        var blockedCircles = 0UL;
        var hasHoleDetour = false;
        var holeDetour = selfPos;
        var holeDetourGoalDist = float.PositiveInfinity;
        Span<Vector2> proj = stackalloc Vector2[8];
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            // 严格按 evalSec 过滤活跃波次：禁止远期 Wave +1 危险将玩家投影进当前正在判定的 Wave 0 危险（如双分散致命叠伤）。
            if (h.EndSec <= evalSec || h.StartSec - cfg.SnapshotCushionSec > evalSec)
                continue;
            var hazard = h.AtTime(evalSec);
            var count = hazard.EmitEscapeProjections(selfPos, escapeMargin, proj);
            if (bestSdf < 0f && count > 0 && (occupiedCircles & (1UL << i)) != 0
                && hazard.SignedDistance(domain.ClampWalkable(proj[0], evalSec)) < cfg.SafetyMarginYalms)
            {
                blockedCircles |= 1UL << i;
            }
            for (var k = 0; k < count; k++)
            {
                if (!TryResolveEmergencyWalkableCandidate(ws, in domain, selfPos, proj[k], nowSec, evalSec, in cfg, out var c, out var usedHoleDetour))
                    continue;
                if (usedHoleDetour)
                {
                    var goalDist = Vector2.Distance(c, proj[k]);
                    if (!hasHoleDetour || goalDist < holeDetourGoalDist)
                    {
                        hasHoleDetour = true;
                        holeDetour = c;
                        holeDetourGoalDist = goalDist;
                    }
                }
                var sdf = AnalyticRefiner.EvaluateMinSdf(ws, c, evalSec, cfg);
                if (float.IsNaN(sdf))
                    continue;

                // 绝不因迟滞锁死在不安全（committedSdf < 0）的旧应急目标上而拒绝真正安全（sdf >= 0）的候选点。
                var bypassesUnsafeCommitment = sdf >= 0f && committedSdf < 0f;
                if (!bypassesUnsafeCommitment && hasCommitted)
                {
                    if (inMinCommitWindow)
                        continue;

                    var jumpDist = Vector2.Distance(c, committedClamped);
                    var requiredMargin = jumpDist > hyst.EmergencyLargeJumpDistanceYalms
                        ? hyst.EmergencyLargeJumpMarginYalms
                        : hyst.EmergencyHysteresisMarginYalms;
                    if (sdf < committedSdf + requiredMargin)
                        continue;
                }

                var dSq = Vector2.DistanceSquared(selfPos, c);
                if (ShouldAcceptEmergencyCandidate(sdf, bestSdf, dSq, bestDistSq, switchThresholdSdf))
                {
                    bestSdf = sdf;
                    switchThresholdSdf = sdf;
                    best = c;
                    bestDistSq = dSq;
                }
            }
        }
        // 仅当常规投影均未能找到安全点（bestSdf < 0）时，补充贴墙宽扇形外弧与圆/圆、圆/月环交点兜底（仍受同口径迟滞约束）。
        if (bestSdf < 0f)
        {
            Span<Vector2> trapped = stackalloc Vector2[64];
            var trappedCount = EmitTrappedFallbackCandidates(ws, evalSec, escapeMargin, cfg.SnapshotCushionSec, trapped);
            for (var k = 0; k < trappedCount; k++)
            {
                if (!TryResolveEmergencyWalkableCandidate(ws, in domain, selfPos, trapped[k], nowSec, evalSec, in cfg, out var c))
                    continue;
                var sdf = AnalyticRefiner.EvaluateMinSdf(ws, c, evalSec, cfg);
                if (float.IsNaN(sdf))
                    continue;

                var bypassesUnsafeCommitment = sdf >= 0f && committedSdf < 0f;
                if (!bypassesUnsafeCommitment && hasCommitted)
                {
                    if (inMinCommitWindow)
                        continue;
                    var jumpDist = Vector2.Distance(c, committedClamped);
                    var requiredMargin = jumpDist > hyst.EmergencyLargeJumpDistanceYalms
                        ? hyst.EmergencyLargeJumpMarginYalms
                        : hyst.EmergencyHysteresisMarginYalms;
                    if (sdf < committedSdf + requiredMargin)
                        continue;
                }

                var dSq = Vector2.DistanceSquared(selfPos, c);
                if (ShouldAcceptEmergencyCandidate(sdf, bestSdf, dSq, bestDistSq, switchThresholdSdf))
                {
                    bestSdf = sdf;
                    switchThresholdSdf = sdf;
                    best = c;
                    bestDistSq = dSq;
                }
            }
        }
        // 保留已有安全投影和交点。全场都在圈内时，沿用原来的脱困方向与迟滞。
        if (bestSdf < 0f && blockedCircles != 0)
            best = FindBlockedCircleExit(ws, in domain, selfPos, nowSec, evalSec, speed, blockedCircles, escapeMargin, in cfg, best);
        // 若常规候选均无法单步提升 SDF 而仍滞留洞边，优先沿圆洞切线推进绕行，避免死顶在不可通行洞沿原地停步。
        if (bestSdf < 0f && hasHoleDetour && Vector2.DistanceSquared(selfPos, best) <= minMoveDist * minMoveDist)
            best = holeDetour;
        _ = minMoveDist;
        if (!domain.ContainsWalkable(best, evalSec)
            || !AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, best, nowSec, evalSec))
        {
            var selfSdf = EvaluateEmergencyFallbackSdf(ws, selfPos, nowSec, evalSec, useActiveHorizon, in cfg);
            if (float.IsNaN(selfSdf))
                selfSdf = float.NegativeInfinity;
            var outsideHardBounds = (!domain.Arena.IsUnbounded && !domain.Arena.ContainsRawPoint(selfPos))
                || (!domain.LearnedDeathwall.IsUnbounded && !domain.LearnedDeathwall.ContainsRawPoint(selfPos));
            // 位于真实即死边界外时优先寻找安全返场点，无安全点才允许落入有危险的场内；
            // 已安全站在场内（或无界场地）时严禁因 0.45y 边缘内缩/局部阻断格而把玩家推进活跃危险区。
            var minFallbackSdf = outsideHardBounds
                ? float.NegativeInfinity
                : (selfSdf >= 0f ? 0f : selfSdf - 0.05f);

            if (AnalyticRefiner.TryClampSegmentToWalkable(in domain, selfPos, best, nowSec, evalSec, out var safePrefix)
                && domain.ContainsWalkable(safePrefix, evalSec)
                && IsEmergencyFallbackHazardAcceptable(ws, selfPos, safePrefix, nowSec, evalSec, useActiveHorizon, in cfg, selfSdf, minFallbackSdf))
            {
                best = safePrefix;
            }
            else if (TryFindNearbyWalkable(ws, in domain, selfPos, best, nowSec, evalSec, useActiveHorizon, in cfg, minFallbackSdf, out var safeBest))
            {
                best = safeBest;
            }
            else
            {
                var clampedBest = domain.ClampWalkable(best, evalSec);
                if (domain.ContainsWalkable(clampedBest, evalSec)
                    && AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, clampedBest, nowSec, evalSec)
                    && IsEmergencyFallbackHazardAcceptable(ws, selfPos, clampedBest, nowSec, evalSec, useActiveHorizon, in cfg, selfSdf, minFallbackSdf))
                {
                    best = clampedBest;
                }
                else
                {
                    best = selfPos;
                }
            }
        }
        return best;
    }

    private static bool ShouldAcceptEmergencyCandidate(
        float candSdf,
        float bestSdf,
        float candDistSq,
        float bestDistSq,
        float switchThresholdSdf)
    {
        if (candSdf >= 0f && bestSdf < 0f)
            return true;
        if (candSdf >= 0f && bestSdf >= 0f)
        {
            // 双方均已满足硬安全边距（EvaluateMinSdf 已扣除 SafetyMarginYalms）：
            // 优先最近安全点，避免在 Unavoidable 逃生时为了更大 SDF 一路追向场边。
            if (candDistSq < bestDistSq - 0.01f)
                return true;
            return MathF.Abs(candDistSq - bestDistSq) <= 0.01f && candSdf > bestSdf;
        }
        if (bestSdf >= 0f)
            return false;

        var isTieBreakCloser = MathF.Abs(candSdf - bestSdf) <= 0.05f && candDistSq < bestDistSq - 0.01f;
        return isTieBreakCloser || (candSdf > switchThresholdSdf && candSdf > bestSdf);
    }

    private static void EmitKnockbackTransitBypassCandidates(
        in HazardPrimitive atImpact,
        Vector2 launch,
        Vector2 slideDir,
        float slideLen,
        float escapeMargin,
        in WalkableDomain domain,
        float impactSec,
        Span<Vector2> proj,
        Span<Vector2> dest,
        ref int count)
    {
        var perp = new Vector2(-slideDir.Y, slideDir.X);
        var t = Math.Clamp(Vector2.Dot(atImpact.Origin - launch, slideDir), 0f, slideLen);
        var closestOnSlide = launch + (slideDir * t);
        var n = atImpact.EmitEscapeProjections(closestOnSlide, escapeMargin, proj);
        for (var k = 0; k < n && count < dest.Length; k++)
        {
            var offset = proj[k] - closestOnSlide;
            var lateral = Vector2.Dot(offset, perp);
            if (MathF.Abs(lateral) > 0.1f)
                dest[count++] = domain.ClampWalkable(launch + (perp * lateral), impactSec);
            if (count < dest.Length)
                dest[count++] = domain.ClampWalkable(launch + offset, impactSec);
        }

        var halfSpan = MathF.Max(atImpact.Param1, atImpact.Param2) + escapeMargin + 0.25f;
        var signedSide = Vector2.Dot(launch - atImpact.Origin, perp);
        var centerShift = launch - (perp * signedSide);
        if (count < dest.Length)
            dest[count++] = domain.ClampWalkable(centerShift + (perp * halfSpan), impactSec);
        if (count < dest.Length)
            dest[count++] = domain.ClampWalkable(centerShift - (perp * halfSpan), impactSec);
    }

    // SolverWorkspace.MaxHazards 为 64。每次求解扫描一次，收集本帧玩家踩中的全部非移动/非旋转几何快照危险（含 Rect/Cone/Donut/Cross/Polygon 等），
    // 并同时分离出其中的圆形危险掩码供 ComputeEmergencyEscapePoint 绕墙脱困复用。
    private static ulong FindOccupiedSnapshotStaticHazards(
        SolverWorkspace ws,
        Vector2 player,
        float nowSec,
        in SolverConfig cfg,
        out ulong occupiedCircles)
    {
        var mask = 0UL;
        occupiedCircles = 0UL;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.Kind is HazardKind.KnockbackPreImage or HazardKind.LineOfSight)
                continue;
            if (!h.IsMovingOrRotating
                && h.StartSec - cfg.SnapshotCushionSec <= nowSec && nowSec < h.EndSec
                && h.SignedDistance(player) < 0f)
            {
                var bit = 1UL << i;
                mask |= bit;
                if (h.Kind == HazardKind.Circle)
                    occupiedCircles |= bit;
            }
        }
        return mask;
    }

    private static bool IsInsideExpiredSnapshotHazard(SolverWorkspace ws, ulong mask, Vector2 point, float arriveSec)
    {
        while (mask != 0)
        {
            var i = BitOperations.TrailingZeroCount(mask);
            mask &= mask - 1;
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= arriveSec && h.SignedDistance(point) < 0f)
                return true;
        }
        return false;
    }

    private static Vector2 FindBlockedCircleExit(
        SolverWorkspace ws, in WalkableDomain domain, Vector2 selfPos, float nowSec, float evalSec,
        float speed, ulong blockedCircles, float escapeMargin, in SolverConfig cfg, Vector2 fallback)
    {
        var l0 = cfg.EffectiveTuning.L0;
        var rayCount = Math.Clamp(l0.CircleExitRayCount, 1, CircleExitRayCountCapacity);
        Span<Vector2> exits = stackalloc Vector2[CircleExitRayCountCapacity + 8];
        var remainingCandidates = 32;
        var best = fallback;
        var bestDistSq = float.PositiveInfinity;
        var bestAvoidsFuture = false;
        while (blockedCircles != 0 && remainingCandidates > 0)
        {
            var i = BitOperations.TrailingZeroCount(blockedCircles);
            blockedCircles &= blockedCircles - 1;
            var count = EmitAlternateCircleExits(in ws.Hazards[i], domain.Arena, selfPos, escapeMargin,
                exits[..Math.Min(remainingCandidates, exits.Length)], rayCount, l0.CircleExitBoundarySlackYalms);
            remainingCandidates -= count;
            for (var k = 0; k < count; k++)
            {
                if (!TryResolveEmergencyWalkableCandidate(ws, in domain, selfPos, exits[k], nowSec, evalSec, in cfg, out var c))
                    continue;
                var sdf = AnalyticRefiner.EvaluateMinSdf(ws, c, evalSec, cfg);
                if (float.IsNaN(sdf) || sdf < 0f)
                    continue;

                // 当前波的净空只能证明终点在圈外，途中仍须按跑速检查其他危险。
                var distSq = Vector2.DistanceSquared(selfPos, c);
                if (bestAvoidsFuture && distSq >= bestDistSq)
                    continue;
                var arriveSec = nowSec + MathF.Sqrt(distSq) / speed;
                var exitPolicy = k >= rayCount
                    ? SegmentTraversalPolicy.BoundaryCircleExit(i)
                    : SegmentTraversalPolicy.Strict;
                if (!AnalyticRefiner.IsSegmentClear(ws, in domain, selfPos, c, nowSec, arriveSec, in cfg, in exitPolicy))
                    continue;

                // 预告波只影响出口优先级。两侧都受威胁时，仍优先退出当前危险。
                var avoidsFuture = MobilityEdgePlanner.IsSegmentClearOfFutureHazards(ws, selfPos, c, nowSec, arriveSec, in cfg);
                if ((bestAvoidsFuture && !avoidsFuture) || (bestAvoidsFuture == avoidsFuture && distSq >= bestDistSq))
                    continue;
                best = c;
                bestDistSq = distSq;
                bestAvoidsFuture = avoidsFuture;
            }
        }
        return best;
    }

    // 径向出口被场地边界挡住时，求左右切向和向外 45° 射线与安全圆的交点。
    private static int EmitAlternateCircleExits(
        in HazardPrimitive circle, in ArenaBounds arena, Vector2 player, float margin, Span<Vector2> dest,
        int rayCount, float boundarySlackYalms)
    {
        var offset = player - circle.Origin;
        var length = offset.Length();
        var radial = length > 1e-6f ? offset / length : Vector2.UnitX;
        var tangent = new Vector2(-radial.Y, radial.X);
        var radius = circle.GetEscapeRadius(margin);
        var remaining = MathF.Max(0f, radius * radius - offset.LengthSquared());
        var count = Math.Min(rayCount, dest.Length);
        for (var i = 0; i < count; i++)
        {
            var side = (i & 1) == 0 ? tangent : -tangent;
            var direction = i < 2 ? side : (radial + side) * 0.70710678f;
            if (circle.IsInvertedSafeZone)
            {
                dest[i] = circle.Origin + direction * radius;
                continue;
            }
            var dot = Vector2.Dot(offset, direction);
            var distance = MathF.Sqrt(dot * dot + remaining) - dot;
            dest[i] = player + direction * distance;
        }
        // 组合场地只用外轮廓求交，落点和路径仍按完整可走域校验。向内留少量余量，
        // 避免交点换回世界坐标时因浮点舍入越界，限位后仍停在同一个不可走点。
        var outer = arena.Kind == ArenaBoundsKind.Composite && !arena.Holes.IsDefaultOrEmpty
            ? arena.Holes[0]
            : arena;
        if (outer.Kind == ArenaBoundsKind.Circle && count < dest.Length)
        {
            count += EmitCircleCircleIntersections(outer.Center, outer.Param1 - outer.PlayerEdgeInsetYalms - boundarySlackYalms,
                circle.Origin, radius, dest[count..]);
        }
        else if (outer.Kind == ArenaBoundsKind.Rect && count < dest.Length)
        {
            var inset = outer.PlayerEdgeInsetYalms + boundarySlackYalms;
            var effW = outer.Param1 - inset;
            var effL = outer.Param2 - inset;
            if (effW > 0f && effL > 0f)
            {
                var fwd = HazardPrimitive.DirectionFromFacing(outer.RotationRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                count += EmitBoundedEdgeCircleIntersections(circle.Origin, radius, outer.Center + (right * effW), fwd, effL, dest[count..]);
                if (count < dest.Length)
                    count += EmitBoundedEdgeCircleIntersections(circle.Origin, radius, outer.Center - (right * effW), fwd, effL, dest[count..]);
                if (count < dest.Length)
                    count += EmitBoundedEdgeCircleIntersections(circle.Origin, radius, outer.Center + (fwd * effL), right, effW, dest[count..]);
                if (count < dest.Length)
                    count += EmitBoundedEdgeCircleIntersections(circle.Origin, radius, outer.Center - (fwd * effL), right, effW, dest[count..]);
            }
        }
        return count;
    }

    private static int EmitBoundedEdgeCircleIntersections(
        Vector2 circleCenter,
        float radius,
        Vector2 edgeMid,
        Vector2 edgeDir,
        float halfSpan,
        Span<Vector2> dest)
    {
        if (dest.IsEmpty)
            return 0;
        Span<Vector2> hits = stackalloc Vector2[2];
        var hitCount = EmitLineCircleIntersections(circleCenter, radius, edgeMid, edgeDir, hits);
        var written = 0;
        for (var i = 0; i < hitCount && written < dest.Length; i++)
        {
            var proj = Vector2.Dot(hits[i] - edgeMid, edgeDir);
            if (MathF.Abs(proj) <= halfSpan + 1e-4f)
                dest[written++] = hits[i];
        }
        return written;
    }

    private static bool TryResolveEmergencyWalkableCandidate(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 selfPos,
        Vector2 rawCandidate,
        float nowSec,
        float evalSec,
        in SolverConfig cfg,
        out Vector2 resolved) =>
        TryResolveEmergencyWalkableCandidate(ws, in domain, selfPos, rawCandidate, nowSec, evalSec, in cfg, out resolved, out _);

    private static bool TryResolveEmergencyWalkableCandidate(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 selfPos,
        Vector2 rawCandidate,
        float nowSec,
        float evalSec,
        in SolverConfig cfg,
        out Vector2 resolved,
        out bool usedHoleDetour)
    {
        usedHoleDetour = false;
        var c = domain.ClampWalkable(rawCandidate, evalSec);
        if (domain.ContainsWalkable(c, evalSec)
            && AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, c, nowSec, evalSec))
        {
            resolved = c;
            return true;
        }

        if (domain.Arena.Kind == ArenaBoundsKind.Composite
            && TryFindCompositeHoleDetour(in domain, selfPos, c, nowSec, evalSec, out var detour))
        {
            resolved = detour;
            usedHoleDetour = true;
            return true;
        }

        if (AnalyticRefiner.TryClampSegmentToWalkable(in domain, selfPos, rawCandidate, nowSec, evalSec, out var prefix)
            && Vector2.DistanceSquared(selfPos, prefix) > 0.04f
            && domain.ContainsWalkable(prefix, evalSec))
        {
            resolved = prefix;
            return true;
        }

        if (TryFindNearbyWalkable(ws, in domain, selfPos, c, nowSec, evalSec, useActiveHorizon: false, in cfg, float.NegativeInfinity, out var nearby))
        {
            resolved = nearby;
            return true;
        }

        resolved = selfPos;
        return false;
    }

    private static bool TryFindCompositeHoleDetour(
        in WalkableDomain domain,
        Vector2 selfPos,
        Vector2 targetPos,
        float nowSec,
        float evalSec,
        out Vector2 detour)
    {
        detour = selfPos;
        var holes = domain.Arena.Holes;
        if (holes.IsDefaultOrEmpty || holes.Length <= 1)
            return false;

        var seg = targetPos - selfPos;
        var segLenSq = seg.LengthSquared();
        if (segLenSq < 0.25f)
            return false;

        var segLen = MathF.Sqrt(segLenSq);
        var toTarget = seg / segLen;
        var perp = new Vector2(-toTarget.Y, toTarget.X);
        var inset = domain.Arena.PlayerEdgeInsetYalms;

        var bestHoleIdx = -1;
        var bestT = float.PositiveInfinity;
        var bestHoleRadius = 0f;
        for (var i = 1; i < holes.Length; i++)
        {
            var hole = holes[i];
            if (hole.Kind == ArenaBoundsKind.Unbounded)
                continue;

            var holeRadius = hole.Kind switch
            {
                ArenaBoundsKind.Circle => hole.Param1,
                ArenaBoundsKind.Rect => MathF.Sqrt((hole.Param1 * hole.Param1) + (hole.Param2 * hole.Param2)),
                _ => MathF.Max(0f, hole.Param1)
            };
            if (holeRadius <= 0.1f)
                continue;

            var t = Math.Clamp(Vector2.Dot(hole.Center - selfPos, toTarget), 0f, segLen);
            var closest = selfPos + (toTarget * t);
            var blockRadius = holeRadius + inset;
            if (Vector2.DistanceSquared(closest, hole.Center) >= blockRadius * blockRadius)
                continue;

            if (t < bestT)
            {
                bestT = t;
                bestHoleIdx = i;
                bestHoleRadius = holeRadius;
            }
        }

        if (bestHoleIdx < 0)
            return false;

        var blockingHole = holes[bestHoleIdx];
        var sideOffset = bestHoleRadius + inset + 0.85f;
        var found = false;
        var bestScore = float.PositiveInfinity;
        for (var sign = -1; sign <= 1; sign += 2)
        {
            var rawCand = blockingHole.Center + (perp * (sign * sideOffset));
            var cand = domain.ClampWalkable(rawCand, evalSec);
            if (Vector2.DistanceSquared(selfPos, cand) <= 0.25f)
                continue;
            if (!domain.ContainsWalkable(cand, evalSec)
                || !AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, cand, nowSec, evalSec))
            {
                continue;
            }

            var distToTarget = Vector2.Distance(cand, targetPos);
            if (distToTarget < bestScore)
            {
                bestScore = distToTarget;
                detour = cand;
                found = true;
            }
        }

        if (found)
            return true;

        // 起点贴近圆洞外缘时，直连洞心两侧切点的弦会切入洞内；改沿起点外切线方向小步推进以严格外切绕洞。
        var fromHole = selfPos - blockingHole.Center;
        var fromHoleLen = fromHole.Length();
        if (fromHoleLen > 1e-3f)
        {
            var radial = fromHole / fromHoleLen;
            var tangent = new Vector2(-radial.Y, radial.X);
            var safeOutward = MathF.Max(0f, (bestHoleRadius + inset + 0.35f) - fromHoleLen);
            Span<float> stepLens = [2.5f, 4.0f, 5.5f];
            for (var si = 0; si < stepLens.Length; si++)
            {
                var step = stepLens[si];
                for (var sign = -1; sign <= 1; sign += 2)
                {
                    var rawCand = selfPos + (tangent * (sign * step)) + (radial * safeOutward);
                    var cand = domain.ClampWalkable(rawCand, evalSec);
                    if (Vector2.DistanceSquared(selfPos, cand) <= 0.25f)
                        continue;
                    if (!domain.ContainsWalkable(cand, evalSec)
                        || !AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, cand, nowSec, evalSec))
                    {
                        continue;
                    }

                    var distToTarget = Vector2.Distance(cand, targetPos);
                    if (distToTarget < bestScore)
                    {
                        bestScore = distToTarget;
                        detour = cand;
                        found = true;
                    }
                }
                if (found)
                    break;
            }
        }

        return found;
    }

    private static int EmitTrappedFallbackCandidates(
        SolverWorkspace ws,
        float evalSec,
        float escapeMargin,
        float snapshotCushionSec,
        Span<Vector2> dest)
    {
        if (dest.IsEmpty)
            return 0;

        var count = 0;
        for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
        {
            ref readonly var raw = ref ws.Hazards[i];
            if (raw.EndSec <= evalSec || raw.StartSec - snapshotCushionSec > evalSec)
                continue;
            var hz = raw.AtTime(evalSec);
            if (hz.Kind == HazardKind.Cone
                && !hz.IsInvertedSafeZone
                && hz.Param2 >= MathF.PI * 0.45f
                && hz.Param2 < MathF.PI - 0.05f
                && hz.Param1 > 0.5f
                && hz.Param1 <= 45f)
            {
                var outerSafeR = hz.Param1 + escapeMargin + 0.25f;
                dest[count++] = hz.Origin + (HazardPrimitive.DirectionFromFacing(hz.FacingRadians) * outerSafeR);
                if (count < dest.Length)
                    dest[count++] = hz.Origin + (HazardPrimitive.DirectionFromFacing(hz.FacingRadians + (hz.Param2 * 0.65f)) * outerSafeR);
                if (count < dest.Length)
                    dest[count++] = hz.Origin + (HazardPrimitive.DirectionFromFacing(hz.FacingRadians - (hz.Param2 * 0.65f)) * outerSafeR);
            }
        }

        if (ws.ActiveHazardCount >= 2 && count < dest.Length)
        {
            var pairLimit = Math.Min(ws.ActiveHazardCount, 8);
            for (var i = 0; i < pairLimit && count < dest.Length; i++)
            {
                ref readonly var rawI = ref ws.Hazards[i];
                if (rawI.EndSec <= evalSec || rawI.StartSec - snapshotCushionSec > evalSec)
                    continue;
                var hi = rawI.AtTime(evalSec);
                if (hi.Kind != HazardKind.Circle || hi.Param1 <= 0.1f)
                    continue;

                for (var j = 0; j < pairLimit && count < dest.Length; j++)
                {
                    if (j == i)
                        continue;
                    ref readonly var rawJ = ref ws.Hazards[j];
                    if (rawJ.EndSec <= evalSec || rawJ.StartSec - snapshotCushionSec > evalSec)
                        continue;
                    var hj = rawJ.AtTime(evalSec);
                    if (hj.Kind == HazardKind.Donut && !hj.IsInvertedSafeZone && hj.Param2 > escapeMargin + 0.2f)
                    {
                        count += EmitCircleCircleIntersections(hi.Origin, hi.GetEscapeRadius(escapeMargin), hj.Origin, hj.Param2 - escapeMargin, dest[count..]);
                    }
                    else if (j > i && hj.Kind == HazardKind.Circle && !hi.IsInvertedSafeZone && !hj.IsInvertedSafeZone && hj.Param1 > 0.1f)
                    {
                        // 多圆重叠包围中心（如四方向小怪收敛）时，发射外侧圆交点以便沿对角缺口脱困。
                        count += EmitCircleCircleIntersections(hi.Origin, hi.GetEscapeRadius(escapeMargin), hj.Origin, hj.GetEscapeRadius(escapeMargin), dest[count..]);
                    }
                }
            }
        }
        return count;
    }

    /// <summary>
    /// 为正面逼近玩家的线性移动圆发射垂直于速度方向的侧步候选点，并对其做交叉移动廊道二次外推，
    /// 使 L0 直接落入安全象限而非沿速度方向被迎面直推。
    /// </summary>
    private static int EmitMovingCircleCorridorSidesteps(
        SolverWorkspace ws,
        int hazardIndex,
        in HazardPrimitive hzAtNow,
        Vector2 selfPos,
        float nowSec,
        float horizonSec,
        float safetyMargin,
        float escapeMargin,
        Span<Vector2> dest)
    {
        if (dest.IsEmpty)
            return 0;

        var winStart = MathF.Max(nowSec, hzAtNow.StartSec);
        var winEnd = MathF.Min(hzAtNow.EndSec, nowSec + MathF.Max(0.5f, horizonSec));
        var sweepDt = winEnd - winStart;
        if (sweepDt <= 1e-3f)
            return 0;

        var startHz = winStart > nowSec + 1e-4f ? hzAtNow.AtTime(winStart) : hzAtNow;
        var ab = startHz.LinearVelocity * sweepDt;
        var abLenSq = ab.LengthSquared();
        if (abLenSq <= 1e-6f)
            return 0;

        var t = Math.Clamp(Vector2.Dot(selfPos - startHz.Origin, ab) / abLenSq, 0f, 1f);
        var closest = startHz.Origin + (ab * t);
        if (Vector2.Distance(selfPos, closest) - startHz.Param1 >= safetyMargin + 0.5f)
            return 0;

        var velLen = startHz.LinearVelocity.Length();
        var perp = new Vector2(-startHz.LinearVelocity.Y / velLen, startHz.LinearVelocity.X / velLen);
        var escapeR = startHz.GetEscapeRadius(escapeMargin);
        var count = 0;
        Span<Vector2> primaries = stackalloc Vector2[2];
        primaries[0] = closest + (perp * escapeR);
        primaries[1] = closest - (perp * escapeR);

        for (var pIdx = 0; pIdx < 2 && count < dest.Length; pIdx++)
            dest[count++] = primaries[pIdx];

        // 若存在正交/交叉移动圆廊道覆盖侧步落点（如四正方向同时向中心收敛），再沿交叉廊道法向推出一步以直达对角安全角点。
        var otherLimit = Math.Min(ws.ActiveHazardCount, 8);
        for (var pIdx = 0; pIdx < 2 && count < dest.Length; pIdx++)
        {
            var seed = primaries[pIdx];
            for (var j = 0; j < otherLimit && count < dest.Length; j++)
            {
                if (j == hazardIndex)
                    continue;
                ref readonly var otherRaw = ref ws.Hazards[j];
                if (!otherRaw.IsMovingOrRotating
                    || otherRaw.Kind != HazardKind.Circle
                    || otherRaw.IsInvertedSafeZone
                    || otherRaw.LinearVelocity.LengthSquared() <= 1e-4f
                    || otherRaw.EndSec <= nowSec)
                {
                    continue;
                }

                var otherWinStart = MathF.Max(nowSec, otherRaw.StartSec);
                var otherWinEnd = MathF.Min(otherRaw.EndSec, nowSec + MathF.Max(0.5f, horizonSec));
                var otherSweepDt = otherWinEnd - otherWinStart;
                if (otherSweepDt <= 1e-3f)
                    continue;

                var other = otherRaw.AtTime(otherWinStart);
                var otherVelLen = other.LinearVelocity.Length();
                // 跳过同向/对向近平行移动圆（如南北对向错位），避免提前截断真正的正交交叉廊道外推。
                if (MathF.Abs(Vector2.Dot(startHz.LinearVelocity, other.LinearVelocity)) > 0.9f * velLen * otherVelLen)
                    continue;

                var otherAb = other.LinearVelocity * otherSweepDt;
                var otherAbLenSq = otherAb.LengthSquared();
                if (otherAbLenSq <= 1e-6f)
                    continue;

                var ot = Math.Clamp(Vector2.Dot(seed - other.Origin, otherAb) / otherAbLenSq, 0f, 1f);
                var otherClosest = other.Origin + (otherAb * ot);
                if (Vector2.Distance(seed, otherClosest) - other.Param1 >= safetyMargin + 0.1f)
                    continue;

                var otherPerp = new Vector2(-other.LinearVelocity.Y / otherVelLen, other.LinearVelocity.X / otherVelLen);
                var otherEscapeR = other.GetEscapeRadius(escapeMargin);
                // 按玩家相对交叉廊道的偏置优先推出同侧，同时补齐反侧以防同侧贴墙。
                var sideSign = Vector2.Dot(seed - otherClosest, otherPerp) >= 0f ? 1f : -1f;
                dest[count++] = otherClosest + (otherPerp * (sideSign * otherEscapeR));
                if (count < dest.Length)
                    dest[count++] = otherClosest - (otherPerp * (sideSign * otherEscapeR));
                break;
            }
        }

        return count;
    }

    private static float EvaluateEmergencyFallbackSdf(
        SolverWorkspace ws,
        Vector2 point,
        float nowSec,
        float evalSec,
        bool useActiveHorizon,
        in SolverConfig cfg)
    {
        if (!useActiveHorizon)
            return AnalyticRefiner.EvaluateMinSdf(ws, point, evalSec, cfg);

        // 玩家脚下无即时威胁（earliestThreatSec = +∞）时，不能仅在 nowSec 单点采样（会漏掉 StartSec > nowSec + SnapshotCushionSec 的活跃读条），
        // 必须覆盖完整活跃视界以防把圈外安全玩家推进 0.5s~1.5s 内的活跃红圈。
        var horizonSdf = EvaluateHorizonMinSdf(ws, point, nowSec, MathF.Max(cfg.L0HorizonSafeSec, cfg.L0MinDwellSec), cfg, out _);
        var instantSdf = AnalyticRefiner.EvaluateMinSdf(ws, point, evalSec, cfg);
        if (float.IsNaN(horizonSdf))
            return instantSdf;
        if (float.IsNaN(instantSdf))
            return horizonSdf;
        return MathF.Min(horizonSdf, instantSdf);
    }

    private static bool IsEmergencyFallbackHazardAcceptable(
        SolverWorkspace ws,
        Vector2 selfPos,
        Vector2 candidate,
        float nowSec,
        float evalSec,
        bool useActiveHorizon,
        in SolverConfig cfg,
        float selfSdf,
        float minAcceptableSdf)
    {
        var candSdf = EvaluateEmergencyFallbackSdf(ws, candidate, nowSec, evalSec, useActiveHorizon, in cfg);
        if (float.IsNaN(candSdf) || candSdf < minAcceptableSdf)
            return false;

        // 起点本身安全时，兜底回拉路径中点亦不得穿切活跃危险区。
        if (selfSdf >= 0f && minAcceptableSdf >= 0f && Vector2.DistanceSquared(selfPos, candidate) > 0.25f)
        {
            var mid = (selfPos + candidate) * 0.5f;
            var midSdf = EvaluateEmergencyFallbackSdf(ws, mid, nowSec, evalSec, useActiveHorizon, in cfg);
            if (float.IsNaN(midSdf) || midSdf < 0f)
                return false;
        }

        return true;
    }

    private static bool TryFindNearbyWalkable(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 selfPos,
        Vector2 origin,
        float startSec,
        float evalSec,
        bool useActiveHorizon,
        in SolverConfig cfg,
        float minAcceptableSdf,
        out Vector2 walkable)
    {
        Span<float> radii = [0.75f, 1.5f, 3.0f, 5.0f, 7.5f];
        var foundUnsafe = false;
        var bestUnsafe = origin;
        var bestUnsafeSdf = float.NegativeInfinity;
        var bestUnsafeDistSq = float.PositiveInfinity;

        for (var rIdx = 0; rIdx < radii.Length; rIdx++)
        {
            var r = radii[rIdx];
            var foundSafeOnRing = false;
            var bestSafe = origin;
            var bestSafeSdf = float.NegativeInfinity;
            var bestSafeDistSq = float.PositiveInfinity;

            for (var d = 0; d < 8; d++)
            {
                var angle = d * (MathF.PI * 0.25f);
                var cand = origin + new Vector2(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
                if (!domain.ContainsWalkable(cand, evalSec)
                    || !AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, cand, startSec, evalSec))
                {
                    continue;
                }

                var candSdf = EvaluateEmergencyFallbackSdf(ws, cand, startSec, evalSec, useActiveHorizon, in cfg);
                if (float.IsNaN(candSdf) || candSdf < minAcceptableSdf)
                    continue;

                var dSq = Vector2.DistanceSquared(selfPos, cand);
                if (candSdf >= 0f)
                {
                    if (minAcceptableSdf >= 0f && dSq > 0.25f)
                    {
                        var midSdf = EvaluateEmergencyFallbackSdf(ws, (selfPos + cand) * 0.5f, startSec, evalSec, useActiveHorizon, in cfg);
                        if (float.IsNaN(midSdf) || midSdf < 0f)
                            continue;
                    }

                    if (!foundSafeOnRing
                        || dSq < bestSafeDistSq - 0.01f
                        || (MathF.Abs(dSq - bestSafeDistSq) <= 0.01f && candSdf > bestSafeSdf))
                    {
                        foundSafeOnRing = true;
                        bestSafe = cand;
                        bestSafeSdf = candSdf;
                        bestSafeDistSq = dSq;
                    }
                }
                else if (!foundSafeOnRing)
                {
                    if (!foundUnsafe
                        || candSdf > bestUnsafeSdf + 0.05f
                        || (MathF.Abs(candSdf - bestUnsafeSdf) <= 0.05f && dSq < bestUnsafeDistSq - 0.01f))
                    {
                        foundUnsafe = true;
                        bestUnsafe = cand;
                        bestUnsafeSdf = candSdf;
                        bestUnsafeDistSq = dSq;
                    }
                }
            }

            if (foundSafeOnRing)
            {
                walkable = bestSafe;
                return true;
            }
        }

        if (foundUnsafe)
        {
            walkable = bestUnsafe;
            return true;
        }

        walkable = origin;
        return false;
    }
}
