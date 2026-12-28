using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 依附于真实危险几何的瞬移屏障。默认空窗允许跨越，时间独立于步行预警，避免把通电时刻误认为屏障消失时刻。
/// </summary>
public readonly record struct BlinkBarrier(float StartSec, float EndSec)
{
    /// <summary>规划、执行复核与世界提示共用的瞬移在途时间。</summary>
    public const float TransitDurationSec = 0.08f;

    private const float ContactTolerance = 0.001f;
    private const float ExitTolerance = 0.0001f;
    private const int MaxSteps = 512;

    public bool IsDefined => EndSec > StartSec;

    /// <summary>屏障起止时间已含脚本预留量，仅与瞬移在途时间取交集。落点与快照缓冲仍由调用方判断。</summary>
    public static bool IsPathClear(
        ReadOnlySpan<HazardPrimitive> hazards, ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 from, Vector2 to, float startSec, float endSec, float margin)
    {
        var delta = to - from;
        var length = delta.Length();
        if (!float.IsFinite(length))
            return false;
        if (length <= 1e-5f)
            return true;

        var direction = delta / length;
        var clearance = MathF.Max(ContactTolerance, margin);
        return Clear(hazards) && Clear(futureHazards);

        bool Clear(ReadOnlySpan<HazardPrimitive> span)
        {
            foreach (ref readonly var h in span)
            {
                var barrier = h.BlinkBarrier;
                if (!barrier.IsDefined || h.DangerWeight <= 0f || barrier.EndSec <= startSec || barrier.StartSec > endSec)
                    continue;

                var first = MathF.Max(startSec, barrier.StartSec);
                var last = MathF.Min(endSec, barrier.EndSec);
                var distance = 0f;
                var previous = float.NegativeInfinity;
                var initial = 0f;
                for (var step = 0; distance < length; step++)
                {
                    if (step >= MaxSteps)
                        return false;
                    var point = from + direction * distance;
                    var sdf = HazardSweep.EvaluateMinSdf(in h, point, first, last, clearance);
                    if (!float.IsFinite(sdf))
                        return false;
                    if (sdf < clearance)
                    {
                        if (previous >= clearance || sdf < previous - ExitTolerance)
                            return false;
                        if (step == 0)
                        {
                            // 静态凸屏障的沿线有符号距离为凸函数。初始方向不朝内时，整段只会远离或相切。
                            // 直接检查法向，避免在安全余量内一步跨过薄墙中线。
                            if (!h.IsMovingOrRotating && !h.IsInvertedSafeZone && h.Kind is HazardKind.Circle or HazardKind.Rect)
                            {
                                if (!IsOutward(in h, from, direction))
                                    return false;
                                break;
                            }
                            initial = sdf;
                        }
                        // 其它形状按已经脱离的深度自适应前进，不能一步越过起点所在的等距面。
                        distance += MathF.Max(ExitTolerance, sdf - initial);
                    }
                    else
                    {
                        // 即使安全余量为零，也不允许一步走过到实体边界的距离。
                        distance += MathF.Max(sdf - clearance, sdf * 0.5f);
                    }
                    previous = sdf;
                }
            }
            return true;
        }
    }

    private static bool IsOutward(in HazardPrimitive h, Vector2 from, Vector2 direction)
    {
        var offset = from - h.Origin;
        if (h.Kind == HazardKind.Circle)
            return Vector2.Dot(offset, direction) >= 0f;

        var axis = MechanicsMath.DirectionFromFacing(h.FacingRadians);
        var side = new Vector2(axis.Y, -axis.X);
        var z = Vector2.Dot(offset, axis);
        var x = Vector2.Dot(offset, side);
        var dz = Vector2.Dot(direction, axis);
        var dx = Vector2.Dot(direction, side);
        var front = z - h.Param1;
        var back = -z - h.Param3;
        var lateral = MathF.Abs(x) - h.Param2;
        if (front > 0f || back > 0f || lateral > 0f)
        {
            // 矩形外使用最近点到起点的向量，包含圆角安全余量。
            var nz = z - Math.Clamp(z, -h.Param3, h.Param1);
            var nx = x - Math.Clamp(x, -h.Param2, h.Param2);
            return nz * dz + nx * dx >= 0f;
        }

        // 矩形内按最近边判断，等距时沿任意一条最近边脱离均可。
        var nearest = MathF.Max(lateral, MathF.Max(front, back));
        return (front == nearest && dz >= 0f)
            || (back == nearest && dz <= 0f)
            || (lateral == nearest && x * dx >= 0f);
    }
}
