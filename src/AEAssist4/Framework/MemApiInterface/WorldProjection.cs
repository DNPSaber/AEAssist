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
}
