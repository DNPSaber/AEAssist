using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 运动/旋转危险原语的时间区间自适应采样辅助（零堆分配，统一各求解器与实时护栏的动态扫描精度）。
/// </summary>
internal static class HazardSweep
{
    private const int MinDynamicSteps = 4;
    private const int MaxDynamicSteps = 24;
    private const float MaxAngularRadiusClamp = 60f;

    /// <summary>
    /// 在时间区间 <c>[winStart, winEnd]</c> 内对危险原语 <paramref name="hazard"/> 采样并返最小有符号距离；
    /// 非有限结果一律视为不安全（返回 <see cref="float.NegativeInfinity"/>）。
    /// </summary>
    public static float EvaluateMinSdf(
        in HazardPrimitive hazard,
        Vector2 point,
        float winStart,
        float winEnd,
        float safetyMarginYalms = 0.25f) =>
        EvaluateMinSdf(in hazard, point, winStart, winEnd, safetyMarginYalms, out _);

    /// <summary>
    /// 在时间区间 <c>[winStart, winEnd]</c> 内对危险原语 <paramref name="hazard"/> 采样并返回最小有符号距离，
    /// 同时通过 <paramref name="firstHitSec"/> 输出首个满足 <c>SDF - safetyMarginYalms &lt; 0</c> 的采样时刻（无命中时为 <see cref="float.PositiveInfinity"/>）。
    /// 非有限结果一律视为不安全（返回 <see cref="float.NegativeInfinity"/>）。
    /// </summary>
    public static float EvaluateMinSdf(
        in HazardPrimitive hazard,
        Vector2 point,
        float winStart,
        float winEnd,
        float safetyMarginYalms,
        out float firstHitSec)
    {
        firstHitSec = float.PositiveInfinity;
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(winStart) || !float.IsFinite(winEnd))
        {
            firstHitSec = float.IsFinite(winStart) ? winStart : 0f;
            return float.NegativeInfinity;
        }

        if (!hazard.IsMovingOrRotating)
        {
            var sdf = hazard.SignedDistance(point);
            if (float.IsNaN(sdf))
            {
                firstHitSec = winStart;
                return float.NegativeInfinity;
            }
            if (sdf - safetyMarginYalms < 0f)
                firstHitSec = winStart;
            return sdf;
        }

        if (winEnd < winStart)
            (winStart, winEnd) = (winEnd, winStart);

        var dt = winEnd - winStart;
        if (dt <= 1e-4f)
        {
            var sdf = hazard.AtTime(winStart).SignedDistance(point);
            if (float.IsNaN(sdf))
            {
                firstHitSec = winStart;
                return float.NegativeInfinity;
            }
            if (sdf - safetyMarginYalms < 0f)
                firstHitSec = winStart;
            return sdf;
        }

        var steps = ComputeStepCount(in hazard, point, dt, safetyMarginYalms);
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i <= steps; i++)
        {
            var t = winStart + (dt * (i / (float)steps));
            var sdf = hazard.AtTime(t).SignedDistance(point);
            if (float.IsNaN(sdf))
            {
                if (!float.IsFinite(firstHitSec))
                    firstHitSec = t;
                return float.NegativeInfinity;
            }
            if (sdf - safetyMarginYalms < 0f && t < firstHitSec)
                firstHitSec = t;
            if (sdf < minSdf)
                minSdf = sdf;
        }
        return minSdf;
    }

    /// <summary>
    /// 判断点在区间 <c>[winStart, winEnd]</c> 内是否满足 <c>SDF &gt;= minRequiredSdf</c>（遇到首次违例即早退）。
    /// </summary>
    public static bool IsPointSafeAcross(
        in HazardPrimitive hazard,
        Vector2 point,
        float winStart,
        float winEnd,
        float minRequiredSdf,
        float safetyMarginYalms = 0.25f)
    {
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(winStart) || !float.IsFinite(winEnd))
            return false;

        if (!hazard.IsMovingOrRotating)
        {
            var sdf = hazard.SignedDistance(point);
            return float.IsFinite(sdf) && sdf >= minRequiredSdf;
        }

        if (winEnd < winStart)
            (winStart, winEnd) = (winEnd, winStart);

        var dt = winEnd - winStart;
        if (dt <= 1e-4f)
        {
            var sdf = hazard.AtTime(winStart).SignedDistance(point);
            return float.IsFinite(sdf) && sdf >= minRequiredSdf;
        }

        var steps = ComputeStepCount(in hazard, point, dt, safetyMarginYalms);
        for (var i = 0; i <= steps; i++)
        {
            var t = winStart + (dt * (i / (float)steps));
            var sdf = hazard.AtTime(t).SignedDistance(point);
            if (float.IsNaN(sdf) || sdf < minRequiredSdf)
                return false;
        }
        return true;
    }

    private static int ComputeStepCount(in HazardPrimitive hazard, Vector2 point, float dt, float safetyMarginYalms)
    {
        var linearSweep = hazard.LinearVelocity.Length() * dt;
        var angRadius = hazard.Kind == HazardKind.Polygon
            ? hazard.Param1
            : MathF.Max(hazard.Param1, Vector2.Distance(point, hazard.Origin));
        angRadius = Math.Clamp(float.IsFinite(angRadius) ? angRadius : MaxAngularRadiusClamp, 0f, MaxAngularRadiusClamp);
        var angularSweep = MathF.Abs(hazard.AngularVelocityRadPerSec) * dt * angRadius;
        var totalSweep = linearSweep + angularSweep;
        if (!float.IsFinite(totalSweep) || totalSweep <= 0f)
            return MinDynamicSteps;

        var stepDist = MathF.Max(0.25f, safetyMarginYalms);
        var needed = (int)MathF.Ceiling(totalSweep / stepDist);
        return Math.Clamp(needed, MinDynamicSteps, MaxDynamicSteps);
    }
}
