using System.Numerics;

namespace AEAssist4.Framework.MemApi;

// 活动相机及视口的单帧投影快照。
public readonly record struct WorldProjection(Matrix4x4 ViewProjection, Vector2 ViewportSize)
{
    /// <summary>将可见世界坐标投影到视口，画面外或坐标无效时返回 false。</summary>
    public bool TryProject(Vector3 world, out Vector2 screen)
    {
        if (TryProject(world, out screen, out var inViewport) && inViewport)
            return true;

        screen = default;
        return false;
    }

    /// <summary>保留深度有效的屏外顶点，让绘制层裁剪跨越视口边缘的图形。</summary>
    public bool TryProject(Vector3 world, out Vector2 screen, out bool inViewport)
    {
        screen = default;
        inViewport = false;
        if (!float.IsFinite(world.X) || !float.IsFinite(world.Y) || !float.IsFinite(world.Z)
            || !float.IsFinite(ViewportSize.X) || !float.IsFinite(ViewportSize.Y)
            || ViewportSize.X <= 0f || ViewportSize.Y <= 0f)
            return false;

        var clip = Vector4.Transform(new Vector4(world, 1f), ViewProjection);
        // 保留透视除法的符号，以免把相机后方的点投到视口内。
        if (!float.IsFinite(clip.W) || clip.W <= 0f)
            return false;

        var x = clip.X / clip.W;
        var y = clip.Y / clip.W;
        var z = clip.Z / clip.W;
        if (!(z >= 0f && z <= 1f))
            return false;

        var pixel = new Vector2((x + 1f) * 0.5f * ViewportSize.X, (1f - y) * 0.5f * ViewportSize.Y);
        if (!float.IsFinite(pixel.X) || !float.IsFinite(pixel.Y))
            return false;

        screen = pixel;
        inViewport = x >= -1f && x <= 1f && y >= -1f && y <= 1f;
        return true;
    }

    /// <summary>
    /// 在齐次裁剪空间对三维线段执行近平面、远平面与视口保护带裁剪后投影到像素坐标，
    /// 避免单端点位于相机后方时整段消失或透视翻转。
    /// </summary>
    public bool TryProjectSegment(Vector3 worldA, Vector3 worldB, out Vector2 screenA, out Vector2 screenB)
        => TryProjectSegment(worldA, worldB, out screenA, out screenB, out _, out _);

    /// <summary>
    /// 在齐次裁剪空间对三维线段执行裁剪并投影到像素坐标，同时回报两端点是否被裁剪。
    /// </summary>
    public bool TryProjectSegment(
        Vector3 worldA,
        Vector3 worldB,
        out Vector2 screenA,
        out Vector2 screenB,
        out bool clippedStart,
        out bool clippedEnd)
    {
        screenA = default;
        screenB = default;
        clippedStart = false;
        clippedEnd = false;

        if (!IsFinite(worldA) || !IsFinite(worldB)
            || !float.IsFinite(ViewportSize.X) || !float.IsFinite(ViewportSize.Y)
            || ViewportSize.X <= 0f || ViewportSize.Y <= 0f)
        {
            return false;
        }

        var clipA = Vector4.Transform(new Vector4(worldA, 1f), ViewProjection);
        var clipB = Vector4.Transform(new Vector4(worldB, 1f), ViewProjection);
        if (!IsFinite(clipA) || !IsFinite(clipB))
            return false;

        const float nearW = 1e-4f;
        const float guard = 4f;
        var t0 = 0f;
        var t1 = 1f;

        // 依次对 w >= nearW、0 <= z <= w（兼容标准深度与反向深度）以及 4 倍视口保护带执行 Liang-Barsky 裁剪。
        if (!ClipHalfSpace(clipA.W - nearW, clipB.W - nearW, ref t0, ref t1)
            || !ClipHalfSpace(clipA.Z, clipB.Z, ref t0, ref t1)
            || !ClipHalfSpace(clipA.W - clipA.Z, clipB.W - clipB.Z, ref t0, ref t1)
            || !ClipHalfSpace((guard * clipA.W) + clipA.X, (guard * clipB.W) + clipB.X, ref t0, ref t1)
            || !ClipHalfSpace((guard * clipA.W) - clipA.X, (guard * clipB.W) - clipB.X, ref t0, ref t1)
            || !ClipHalfSpace((guard * clipA.W) + clipA.Y, (guard * clipB.W) + clipB.Y, ref t0, ref t1)
            || !ClipHalfSpace((guard * clipA.W) - clipA.Y, (guard * clipB.W) - clipB.Y, ref t0, ref t1))
        {
            return false;
        }

        var c0 = Vector4.Lerp(clipA, clipB, t0);
        var c1 = Vector4.Lerp(clipA, clipB, t1);
        if (!TryClipToPixel(c0, out var p0) || !TryClipToPixel(c1, out var p1))
            return false;

        screenA = p0;
        screenB = p1;
        clippedStart = t0 > 0f;
        clippedEnd = t1 < 1f;
        return true;
    }

    private bool TryClipToPixel(Vector4 clip, out Vector2 pixel)
    {
        pixel = default;
        if (!float.IsFinite(clip.W) || clip.W <= 0f)
            return false;

        var x = clip.X / clip.W;
        var y = clip.Y / clip.W;
        var result = new Vector2((x + 1f) * 0.5f * ViewportSize.X, (1f - y) * 0.5f * ViewportSize.Y);
        if (!float.IsFinite(result.X) || !float.IsFinite(result.Y))
            return false;

        pixel = result;
        return true;
    }

    private static bool ClipHalfSpace(float distA, float distB, ref float t0, ref float t1)
    {
        if (distA < 0f && distB < 0f)
            return false;

        if (distA < 0f)
        {
            var t = distA / (distA - distB);
            if (t > t0)
                t0 = t;
        }
        else if (distB < 0f)
        {
            var t = distA / (distA - distB);
            if (t < t1)
                t1 = t;
        }

        return t0 <= t1;
    }

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool IsFinite(Vector4 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && float.IsFinite(v.W);
}
