using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 统一危险原语瞬时与时间窗有符号距离求值器（零堆分配），
/// 严格维持 <see cref="HazardPrimitive.IsContinuousAvoidance"/> 契约：
/// 常驻规避原语可计入 minSdf，但绝不计入离散快照威胁死线 <c>earliestDiscreteThreatSec</c>。
/// </summary>
public static class HazardTemporalEvaluator
{
    /// <summary>
    /// 计算点 <paramref name="point"/> 在单一时刻 <paramref name="evalTimeSec"/> 下对活跃危险集合的最小净余量（已扣安全边距）。
    /// 非有限结果一律视为不安全（返回 <see cref="float.NegativeInfinity"/>）。
    /// </summary>
    public static float EvaluateInstantMinSdf(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 point,
        float evalTimeSec,
        float safetyMarginYalms,
        float snapshotCushionSec = 0f)
    {
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.EndSec <= evalTimeSec || h.StartSec - snapshotCushionSec > evalTimeSec)
                continue;
            var sdf = h.SignedDistanceAt(point, evalTimeSec) - safetyMarginYalms;
            if (float.IsNaN(sdf))
                return float.NegativeInfinity;
            if (sdf < minSdf)
                minSdf = sdf;
        }
        return minSdf;
    }

    /// <summary>
    /// 计算点 <paramref name="point"/> 在时间窗 <c>[fromSec, toSec]</c> 内对危险集合的最小净余量（已扣安全边距），
    /// 同时通过 <paramref name="earliestDiscreteThreatSec"/> 输出首个离散快照威胁时刻。
    /// 常驻规避原语（<see cref="HazardPrimitive.IsContinuousAvoidance"/>）仅在 <paramref name="includeContinuousInMinSdf"/> 为真时计入 minSdf，
    /// 不计入 <paramref name="earliestDiscreteThreatSec"/>。
    /// </summary>
    public static float EvaluateWindowMinSdf(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 point,
        float fromSec,
        float toSec,
        float snapshotCushionSec,
        float safetyMarginYalms,
        out float earliestDiscreteThreatSec,
        bool includeContinuousInMinSdf = true,
        bool skipNonPositiveWeight = false,
        bool skipKnockbackPreImage = false,
        bool includeEndBoundary = false)
    {
        var minSdf = float.PositiveInfinity;
        earliestDiscreteThreatSec = float.PositiveInfinity;

        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (skipNonPositiveWeight && h.DangerWeight <= 0f)
                continue;
            if (skipKnockbackPreImage && h.Kind == HazardKind.KnockbackPreImage)
                continue;
            if (!includeContinuousInMinSdf && h.IsContinuousAvoidance)
                continue;

            var sdf = EvaluateSingleInWindow(in h, point, fromSec, toSec, snapshotCushionSec, safetyMarginYalms, out var hitSec, out var inWindow, includeEndBoundary);
            if (!inWindow)
                continue;

            if (sdf < 0f && !h.IsContinuousAvoidance && hitSec < earliestDiscreteThreatSec)
                earliestDiscreteThreatSec = hitSec;
            if (sdf < minSdf)
                minSdf = sdf;
        }

        return minSdf;
    }

    /// <summary>
    /// 计算点在时间窗 <c>[fromSec, toSec]</c> 内对危险集合的最小净余量，并同步校验击退解析逆像落点是否踩入并发危险。
    /// </summary>
    public static float EvaluateWindowMinSdfWithKnockback(
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardPrimitive> landingHazards,
        Vector2 point,
        float fromSec,
        float toSec,
        float snapshotCushionSec,
        float safetyMarginYalms,
        out float earliestDiscreteThreatSec,
        bool includeContinuousInMinSdf = true,
        bool skipNonPositiveWeight = false)
    {
        var minSdf = float.PositiveInfinity;
        earliestDiscreteThreatSec = float.PositiveInfinity;

        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (skipNonPositiveWeight && h.DangerWeight <= 0f)
                continue;
            if (!includeContinuousInMinSdf && h.IsContinuousAvoidance)
                continue;

            var sdf = EvaluateSingleInWindow(in h, point, fromSec, toSec, snapshotCushionSec, safetyMarginYalms, out var hitSec, out var inWindow);
            if (!inWindow)
                continue;

            if (sdf < 0f && !h.IsContinuousAvoidance && hitSec < earliestDiscreteThreatSec)
                earliestDiscreteThreatSec = hitSec;
            if (sdf < minSdf)
                minSdf = sdf;

            // 击退解析逆像除校验场地边界外，同步校验击退落点是否踩入并发非击退 AoE/毒池（含动态扫描）。
            if (!h.IsMovingOrRotating
                && h.Kind == HazardKind.KnockbackPreImage
                && h.StartSec >= fromSec - 0.1f
                && h.StartSec - snapshotCushionSec <= toSec)
            {
                var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in h, point);
                var landingSdf = EvaluateKnockbackLandingMinSdf(landingHazards, point, landing, h.StartSec, safetyMarginYalms);
                var threatSec = MathF.Max(fromSec, h.StartSec);
                if (landingSdf < 0f && !h.IsContinuousAvoidance && threatSec < earliestDiscreteThreatSec)
                    earliestDiscreteThreatSec = threatSec;
                if (landingSdf < minSdf)
                    minSdf = landingSdf;
            }
        }

        return minSdf;
    }

    /// <summary>
    /// 计算点在时间窗 <c>[fromSec, toSec]</c> 内对危险集合的最小净余量，并输出造成最小值的危险原语下标（无活跃危险时为 -1）。
    /// </summary>
    public static float EvaluateWindowMinSdfWithWorst(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 point,
        float fromSec,
        float toSec,
        float snapshotCushionSec,
        float safetyMarginYalms,
        out int worstIndex,
        bool includeContinuousInMinSdf = true,
        bool skipNonPositiveWeight = false,
        bool skipKnockbackPreImage = false)
    {
        var minSdf = float.PositiveInfinity;
        worstIndex = -1;

        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (skipNonPositiveWeight && h.DangerWeight <= 0f)
                continue;
            if (skipKnockbackPreImage && h.Kind == HazardKind.KnockbackPreImage)
                continue;
            if (!includeContinuousInMinSdf && h.IsContinuousAvoidance)
                continue;

            var sdf = EvaluateSingleInWindow(in h, point, fromSec, toSec, snapshotCushionSec, safetyMarginYalms, out _, out var inWindow);
            if (!inWindow)
                continue;
            if (sdf < minSdf)
            {
                minSdf = sdf;
                worstIndex = i;
            }
        }

        return minSdf;
    }

    /// <summary>
    /// 对单个危险原语在时间窗 <c>[fromSec, toSec]</c> 内采样求值（返回已扣 <paramref name="safetyMarginYalms"/> 的最小净余量）。
    /// 静态原语按窗口内首次生效时刻求值；动态旋转/移动原语委派 <see cref="HazardSweep.EvaluateMinSdf(in HazardPrimitive, Vector2, float, float, float, out float)"/>。
    /// </summary>
    public static float EvaluateSingleInWindow(
        in HazardPrimitive hazard,
        Vector2 point,
        float fromSec,
        float toSec,
        float snapshotCushionSec,
        float safetyMarginYalms,
        out float firstHitSec,
        out bool inWindow,
        bool includeEndBoundary = false)
    {
        firstHitSec = float.PositiveInfinity;
        var endOut = includeEndBoundary ? hazard.EndSec < fromSec : hazard.EndSec <= fromSec;
        if (endOut || hazard.StartSec - snapshotCushionSec > toSec)
        {
            inWindow = false;
            return float.PositiveInfinity;
        }

        inWindow = true;
        var winStart = MathF.Max(fromSec, hazard.StartSec);
        var winEnd = MathF.Min(toSec, hazard.EndSec);
        if (hazard.IsMovingOrRotating && winEnd > winStart + 1e-4f)
        {
            var sdf = HazardSweep.EvaluateMinSdf(in hazard, point, winStart, winEnd, safetyMarginYalms, out var sweepHitSec) - safetyMarginYalms;
            if (float.IsNaN(sdf))
                sdf = float.NegativeInfinity;
            firstHitSec = float.IsFinite(sweepHitSec) ? sweepHitSec : winStart;
            return sdf;
        }

        var evalSec = MathF.Max(fromSec, MathF.Min(hazard.StartSec, toSec));
        var instantSdf = hazard.SignedDistanceAt(point, evalSec) - safetyMarginYalms;
        if (float.IsNaN(instantSdf))
            instantSdf = float.NegativeInfinity;
        if (instantSdf < 0f)
            firstHitSec = MathF.Max(fromSec, hazard.StartSec);
        return instantSdf;
    }

    /// <summary>
    /// 校验击退落点 <paramref name="landing"/> 在 <paramref name="impactSec"/> 邻域窗内与并发危险的最小净余量，
    /// 并同步校验击退滑行线段 <c>[startPos, landing]</c> 的阻挡原语。
    /// </summary>
    public static float EvaluateKnockbackLandingMinSdf(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startPos,
        Vector2 landing,
        float impactSec,
        float safetyMarginYalms)
    {
        var minSdf = float.PositiveInfinity;
        var winStart = MathF.Max(0f, impactSec - 0.10f);
        var winEnd = impactSec + 0.60f;
        var hasSlideSegment = Vector2.DistanceSquared(startPos, landing) > 1e-6f;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.EndSec <= winStart || h.StartSec > winEnd)
                continue;
            var hWinStart = MathF.Max(winStart, h.StartSec);
            var hWinEnd = MathF.Min(winEnd, h.EndSec);
            var sdf = HazardSweep.EvaluateMinSdf(in h, landing, hWinStart, hWinEnd, safetyMarginYalms) - safetyMarginYalms;
            if (float.IsNaN(sdf))
                sdf = float.NegativeInfinity;
            if (sdf < minSdf)
                minSdf = sdf;

            if (hasSlideSegment && KnockbackPreImage.BlocksTransitDuringKnockback(in h, impactSec))
            {
                var transitSdf = KnockbackPreImage.EvaluateTransitMinSdf(in h, startPos, landing, impactSec) - safetyMarginYalms;
                transitSdf = float.IsNaN(transitSdf) ? float.NegativeInfinity : transitSdf;
                if (transitSdf < minSdf)
                    minSdf = transitSdf;
            }
        }
        return minSdf;
    }
}
