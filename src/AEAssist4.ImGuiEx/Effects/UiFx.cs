using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Effects;

/// <summary>
/// 零堆分配的即时模式动效：开关翻转时向外扩散的描边，加上从胶囊边缘飞出的几颗粒子。
/// 粒子不存状态：每一帧都由"控件当前矩形 + 种子 + 已过时间"算出位置，所以始终跟着窗口走，不会错位。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only single-frame toggle effect layer state.")]
public static class UiFx
{
    /// <summary>扩散描边的时长（秒）。</summary>
    public const float PulseSeconds = 0.42f;

    /// <summary>粒子的时长（秒）。</summary>
    public const float ParticleSeconds = 0.55f;

    /// <summary>一次翻转飞出的粒子数。</summary>
    public const int ParticleCount = 8;

    /// <summary>开关底色过渡的时长（秒）。</summary>
    public const float ColorBlendSeconds = 0.12f;

    private const float PulseGrowLogical = 9f;
    private const float ParticleTravelLogical = 13f;
    private const float ParticleRadiusLogical = 1.8f;

    /// <summary>全部胶囊开关共用的翻转追踪表。</summary>
    public static readonly ToggleFxTracker Toggles = new(256);

    private static bool _layerActive;
    private static ImDrawListPtr _layerDrawList;
    private static int _layerFrame = -1;
    private static int _layerFxChannel;
    private static int _layerContentChannel;

    /// <summary>当前是否开着动效层（由 <c>IslandPanel</c> 在面板范围内打开，且仅限同一帧有效）。</summary>
    public static bool LayerActive => _layerActive && _layerFrame == ImGui.GetFrameCount();

    /// <summary>
    /// 登记动效层：之后的翻转动效画进 <paramref name="fxChannel"/>，画完切回 <paramref name="contentChannel"/>。
    /// 绘制列表的拆分与合并由调用方负责。
    /// </summary>
    internal static void EnterLayer(ImDrawListPtr drawList, int fxChannel, int contentChannel)
    {
        _layerDrawList = drawList;
        _layerFrame = ImGui.GetFrameCount();
        _layerFxChannel = fxChannel;
        _layerContentChannel = contentChannel;
        _layerActive = true;
    }

    /// <summary>撤销动效层登记。</summary>
    internal static void ExitLayer()
    {
        _layerActive = false;
        _layerDrawList = default;
        _layerFrame = -1;
    }

    /// <summary>
    /// 画圆角矩形的虚线描边：按弧长均匀排布，线段数向下取整后把余量摊进间隔，首尾不会挤出半截。
    /// </summary>
    public static void AddDashedRoundedRect(ImDrawListPtr drawList, Vector2 min, Vector2 max, float rounding, uint color,
        float dashLength, float gapLength, float thickness, float phase = 0f)
    {
        var center = (min + max) * 0.5f;
        var half = (max - min) * 0.5f;
        if (half.X <= 0f || half.Y <= 0f || dashLength <= 0f)
            return;

        var contour = new RoundedRectShape.Contour(half.X, half.Y, rounding);
        var perimeter = contour.Perimeter;
        var count = (int)MathF.Floor(perimeter / (dashLength + MathF.Max(0f, gapLength)));
        if (count <= 0)
            return;

        var period = perimeter / count;
        var step = MathF.Max(1f, dashLength * 0.5f);
        for (var i = 0; i < count; i++)
        {
            var start = i * period + phase;
            for (var along = 0f; along < dashLength; along += step)
                drawList.PathLineTo(center + contour.PointAt(start + along));
            drawList.PathLineTo(center + contour.PointAt(start + dashLength));
            drawList.PathStroke(color, ImDrawFlags.None, thickness);
        }
    }

    /// <summary>一次翻转的动效总时长（秒）；超过它就不必再画。</summary>
    public static float BurstSeconds => MathF.Max(PulseSeconds, ParticleSeconds);

    /// <summary>缓出曲线（三次方）：开头快、结尾慢，输入输出都在 <c>[0, 1]</c>。</summary>
    public static float EaseOut(float t)
    {
        var inverse = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - inverse * inverse * inverse;
    }

    /// <summary>
    /// 纯函数：第 <paramref name="index"/> 颗粒子在归一化时间 <paramref name="t"/> 的状态。
    /// <paramref name="offset"/> 相对控件中心；粒子从胶囊轮廓上出发，沿外法线飞出 <paramref name="travel"/> 以内的距离。
    /// </summary>
    public static void ParticleAt(uint seed, int index, float t, float halfWidth, float halfHeight, float travel,
        out Vector2 offset, out float alpha, out float radiusScale)
    {
        var clamped = Math.Clamp(t, 0f, 1f);
        var slot = (index + Random01(seed, (uint)index * 2u) * 0.7f) / ParticleCount;
        StadiumShape.PointAt(slot, halfWidth, halfHeight, out var origin, out var normal);

        var reach = travel * (0.55f + 0.45f * Random01(seed, (uint)index * 2u + 1u));
        offset = origin + normal * (reach * EaseOut(clamped));
        alpha = (1f - clamped) * (1f - clamped);
        radiusScale = 1f - 0.55f * clamped;
    }

    /// <summary>
    /// 画一次翻转动效。<paramref name="min"/>/<paramref name="max"/> 是控件本帧的屏幕矩形，
    /// <paramref name="age"/> 是翻转后经过的秒数；<paramref name="withParticles"/> 为 false 时只画扩散描边。
    /// </summary>
    public static void DrawToggleBurst(ImDrawListPtr drawList, Vector2 min, Vector2 max, Vector4 color, float age, uint seed, bool withParticles)
    {
        if (!(age >= 0f) || age >= BurstSeconds)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var center = (min + max) * 0.5f;
        var half = (max - min) * 0.5f;

        // 开了动效层且属于同一个 DrawList 与同一帧才切通道，避免跨子窗/弹层串画或持有悬空指针。
        var layered = _layerActive
            && SameDrawList(drawList, _layerDrawList)
            && _layerFrame == ImGui.GetFrameCount();
        if (layered)
        {
            drawList = _layerDrawList;
            drawList.ChannelsSetCurrent(_layerFxChannel);
        }

        // 动效要越过紧贴内容的小窗口边界，所以临时放开裁剪；画在窗口自己的绘制列表里，层级仍跟着窗口。
        try
        {
            using var _ = AEAssist4.ImGuiEx.Primitives.ClipRectScope.FullScreen(drawList);

            if (age < PulseSeconds)
            {
                var t = age / PulseSeconds;
                var grow = PulseGrowLogical * scale * EaseOut(t);
                var fade = (1f - t) * (1f - t);
                var ring = new Vector2(grow, grow);
                drawList.AddRect(
                    min - ring,
                    max + ring,
                    ImGui.GetColorU32(color with { W = 0.85f * fade }),
                    half.Y + grow,
                    ImDrawFlags.None,
                    MathF.Max(1f, 2f * scale * (1f - t)));
            }

            if (withParticles && age < ParticleSeconds)
            {
                var t = age / ParticleSeconds;
                var travel = ParticleTravelLogical * scale;
                var radius = ParticleRadiusLogical * scale;
                for (var i = 0; i < ParticleCount; i++)
                {
                    ParticleAt(seed, i, t, half.X, half.Y, travel, out var offset, out var alpha, out var radiusScale);
                    drawList.AddCircleFilled(center + offset, radius * radiusScale, ImGui.GetColorU32(color with { W = alpha }), 8);
                }
            }
        }
        finally
        {
            if (layered)
                drawList.ChannelsSetCurrent(_layerContentChannel);
        }
    }

    /// <summary>纯函数：先快后慢并冲过终点一点再弹回的缓动（0 → 0，1 → 1，途中最高约 1.1）。用于开关滑块的回弹。</summary>
    public static float EaseOutBack(float t)
    {
        const float Overshoot = 1.70158f;
        t = Math.Clamp(t, 0f, 1f) - 1f;
        return 1f + (Overshoot + 1f) * t * t * t + Overshoot * t * t;
    }

    /// <summary>状态点外圈的呼吸周期（秒）。</summary>
    public const float RingPeriodSeconds = 1.8f;

    private const float RingGrowLogical = 10f;
    private const float RingStartAlpha = 0.6f;
    private const float OrbitThicknessLogical = 2f;

    /// <summary>环绕光的拖尾分成多少段画（每段一条线，越靠尾越淡）。</summary>
    public const int OrbitSegments = 24;

    /// <summary>纯函数：呼吸外圈在某一时刻的扩散进度（0..1，先快后慢）与不透明度（从 0.6 淡到 0）。</summary>
    public static void RingAt(double timeSeconds, out float progress, out float alpha)
    {
        var t = (float)(timeSeconds % RingPeriodSeconds) / RingPeriodSeconds;
        if (t < 0f)
            t += 1f;
        progress = EaseOut(t);
        alpha = RingStartAlpha * (1f - progress);
    }

    /// <summary>画状态点；<paramref name="pulse"/> 为 true 时外面多一圈向外扩散并淡出的光环（每帧 1 个圆环）。</summary>
    public static void DrawStatusDot(ImDrawListPtr drawList, Vector2 center, float radius, Vector4 color, double timeSeconds, bool pulse)
    {
        if (pulse)
        {
            RingAt(timeSeconds, out var progress, out var alpha);
            var spread = RingGrowLogical * ImGuiHelpers.GlobalScale * progress;
            if (spread > 0.5f && alpha > 0.01f)
                drawList.AddCircle(center, radius + spread * 0.5f, ImGui.GetColorU32(color with { W = alpha }), 24, spread);
        }

        drawList.AddCircleFilled(center, radius, ImGui.GetColorU32(color with { W = 1f }), 16);
    }

    /// <summary>
    /// 纯函数：环绕光的"头"在某一时刻沿轮廓走了多远（从上边直线段左端起、顺时针）。匀速，一个周期正好走完一圈。
    /// </summary>
    public static float OrbitHead(double timeSeconds, float periodSeconds, float perimeter)
    {
        if (periodSeconds <= 0f || perimeter <= 0f)
            return 0f;
        var t = (float)(timeSeconds % periodSeconds) / periodSeconds;
        if (t < 0f)
            t += 1f;
        return t * perimeter;
    }

    /// <summary>纯函数：拖尾第 <paramref name="index"/> 段（0 = 紧挨着头）的不透明度系数，从 1 平滑淡到 0。</summary>
    public static float OrbitAlpha(int index, int count)
    {
        if (count <= 0)
            return 0f;
        var k = 1f - Math.Clamp(index, 0, count) / (float)count;
        return k * k;
    }

    /// <summary>
    /// 沿圆角面板的整圈描边画匀速环绕的光：<paramref name="comets"/> 颗"彗星"等距排开，各带一段渐隐的拖尾
    /// （每颗 <see cref="OrbitSegments"/> 条线）。面板矩形每帧传入，所以面板拖到哪光跟到哪；光贴在描边上，不会画进内容里。
    /// </summary>
    /// <param name="periodSeconds">走完一圈的时间。</param>
    /// <param name="tailFraction">每颗彗星的拖尾占周长的比例。</param>
    public static void DrawOrbit(ImDrawListPtr drawList, Vector2 panelMin, Vector2 panelMax, float radius, Vector4 color,
        double timeSeconds, float periodSeconds, float tailFraction, int comets = 1, float intensity = 1f)
    {
        var thickness = OrbitThicknessLogical * ImGuiHelpers.GlobalScale;
        // 线的中心往里收半个线宽，光就压在描边上而不是悬在外面。
        var half = (panelMax - panelMin) * 0.5f - new Vector2(thickness * 0.5f);
        if (half.X <= 0f || half.Y <= 0f || comets <= 0)
            return;

        var center = (panelMin + panelMax) * 0.5f;
        var contour = new RoundedRectShape.Contour(half.X, half.Y, MathF.Max(0f, radius - thickness * 0.5f));
        var perimeter = contour.Perimeter;
        var head = OrbitHead(timeSeconds, periodSeconds, perimeter);
        var step = perimeter * Math.Clamp(tailFraction, 0f, 1f) / OrbitSegments;
        var rgb = ImGui.GetColorU32(color with { W = 1f }) & 0x00FFFFFFu;
        for (var comet = 0; comet < comets; comet++)
        {
            var start = head + perimeter * comet / comets;
            var from = center + contour.PointAt(start);
            for (var i = 0; i < OrbitSegments; i++)
            {
                var to = center + contour.PointAt(start - step * (i + 1));
                var alpha = (uint)(Math.Clamp(OrbitAlpha(i, OrbitSegments) * intensity, 0f, 1f) * 255f);
                if (alpha > 0u)
                    drawList.AddLine(from, to, rgb | (alpha << 24), thickness);
                from = to;
            }
        }
    }
    private static unsafe bool SameDrawList(ImDrawListPtr first, ImDrawListPtr second)
        => !first.IsNull && !second.IsNull && first.Handle == second.Handle;

    private static float Random01(uint seed, uint salt)
    {
        var x = seed + salt * 0x9E3779B9u;
        x ^= x >> 16;
        x *= 0x7FEB352Du;
        x ^= x >> 15;
        x *= 0x846CA68Bu;
        x ^= x >> 16;
        return (x & 0xFFFFFFu) / 16777216f;
    }
}
