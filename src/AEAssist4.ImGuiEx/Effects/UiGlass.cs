using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Effects;

/// <summary>毛玻璃底色类别。</summary>
public enum GlassSurfaceKind : byte
{
    /// <summary>自定义透明度（直接夹在 [MinOpacity, 1]）。</summary>
    Custom = 0,
    /// <summary>普通窗口底色。</summary>
    Window = 1,
    /// <summary>浮层小面板底色。</summary>
    Panel = 2,
    /// <summary>卡片底色。</summary>
    Card = 3,
}

/// <summary>
/// 毛玻璃与鼠标背景光。
/// <para>
/// 毛玻璃用的是 Dalamud 渲染器自带的"模糊背后画面"绘制回调（<c>ImGuiHelpers.PrependBlurBehind</c> / <c>AddBlurBehind</c>），
/// 不自己写着色器：窗口底色调成半透明，后面的游戏画面被模糊后透上来。只有真机才开（<see cref="Supported"/> 由宿主置位），
/// 模拟器与界面自动化里一律是原来的不透明底。Dalamud 版本太旧、没有这个接口时自动退回不透明底。
/// </para>
/// <para>
/// 鼠标背景光：鼠标停在窗口上时，光标位置一暖一冷两团很淡的光缓慢对转，裁在窗口的圆角矩形里。每团用 6 个同心的凸多边形叠出渐变，
/// 每帧几百个顶点；鼠标离开后淡出，不画。
/// </para>
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only blur rendering configuration and fallback latch.")]
public static class UiGlass
{
    /// <summary>模糊强度的默认值（Dalamud 的取值，越大越糊）。</summary>
    public const float DefaultBlur = 1.7f;

    /// <summary>模糊强度可调的上限。</summary>
    public const float MaxBlur = 4f;

    /// <summary>毛玻璃开启时普通窗口底色的不透明度默认值：留够对比度，字压在上面读得清。</summary>
    public const float WindowSurfaceAlpha = 0.86f;

    /// <summary>毛玻璃开启时状态胶囊这类小面板底色的不透明度默认值。</summary>
    public const float PanelSurfaceAlpha = 0.78f;

    /// <summary>毛玻璃开启时卡片底色的不透明度默认值（卡片叠在窗口底色之上）。</summary>
    public const float CardSurfaceAlpha = 0.74f;

    /// <summary>背景不透明度可调的下限。</summary>
    public const float MinOpacity = 0.3f;

    private const float Grain = 0.05f;
    private const int GlowSegments = 40;
    private const int GlowRings = 6;
    private const float GlowRadius = 150f;
    // 网格铺到几个半径之外：2.2 个半径处高斯值已不到 1%。
    private const float GlowExtent = 2.2f;
    private const float GlowPeak = 0.075f;
    private const float RimPeak = 0.6f;
    private const float GlowFadeSeconds = 0.25f;

    // 模糊后的画面再压一遍亮度（把明暗反差抹平成一片均匀的暗底），字压在上面才读得清；色相保留，仍看得出后面是什么。
    private static readonly Vector4 Luminosity = new(0.09f, 0.095f, 0.11f, 0.62f);

    // 鼠标光在这两个颜色之间缓慢呼吸：暖白（钨丝灯）与冷白（天光）。
    private static readonly Vector4 WarmLight = new(1f, 0.86f, 0.68f, 1f);
    private static readonly Vector4 CoolLight = new(0.62f, 0.78f, 1f, 1f);

    private static readonly Vector2[] Directions = BuildDirections();
    private static bool _blurBroken;
    private static Vector2 _lastValidMouse;
    private static bool _hasValidMouse;

    /// <summary>用户开关（宿主设置里的"毛玻璃与鼠标光"）。</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>运行环境是否支持（只有真机为真；模拟器的渲染器不认模糊回调）。</summary>
    public static bool Supported { get; set; }

    /// <summary>这一帧毛玻璃是否真的在生效。</summary>
    public static bool Active => Enabled && Supported && !_blurBroken;

    /// <summary>用户调的普通窗口底色不透明度。</summary>
    public static float Opacity { get; set; } = WindowSurfaceAlpha;

    /// <summary>用户调的浮层小面板（状态胶囊、快捷面板、设置面板）底色不透明度。</summary>
    public static float PanelOpacity { get; set; } = PanelSurfaceAlpha;

    /// <summary>用户调的卡片底色不透明度。</summary>
    public static float CardOpacity { get; set; } = CardSurfaceAlpha;

    /// <summary>用户调的模糊强度（0 = 不模糊）。</summary>
    public static float Blur { get; set; } = DefaultBlur;

    /// <summary>可选的模糊接口失败回调（宿主可用于记录日志）。</summary>
    public static Action<Exception>? OnBlurFailure { get; set; }

    /// <summary>重置模糊接口不可用锁存标记（上下文或渲染器重建时调用）。</summary>
    public static void ResetBlurState() => _blurBroken = false;

    /// <summary>按显式类别枚举计算底色不透明度（避免浮点字面量碰撞）。</summary>
    public static float SurfaceAlpha(float opaqueAlpha, GlassSurfaceKind kind)
    {
        if (!Active)
            return opaqueAlpha;

        var chosen = kind switch
        {
            GlassSurfaceKind.Window => Opacity,
            GlassSurfaceKind.Panel => PanelOpacity,
            GlassSurfaceKind.Card => CardOpacity,
            _ => opaqueAlpha,
        };
        return MathF.Min(opaqueAlpha, Math.Clamp(chosen, MinOpacity, 1f));
    }

    /// <summary>
    /// 底色的不透明度：毛玻璃生效时取用户给这一类底色调的值，否则保持 <paramref name="opaqueAlpha"/>。
    /// <paramref name="glassAlpha"/> 传 <see cref="WindowSurfaceAlpha"/> / <see cref="PanelSurfaceAlpha"/> / <see cref="CardSurfaceAlpha"/>
    /// 之一来指明是哪一类；传别的值时原样当作毛玻璃下的不透明度。
    /// </summary>
    public static float SurfaceAlpha(float opaqueAlpha, float glassAlpha)
        => Active ? MathF.Min(opaqueAlpha, UserAlpha(glassAlpha, Opacity, PanelOpacity, CardOpacity)) : opaqueAlpha;

    /// <summary>纯函数：按 <paramref name="glassAlpha"/> 指明的类别取用户调的不透明度（夹在可调范围内）。</summary>
    public static float UserAlpha(float glassAlpha, float window, float panel, float card)
    {
        var chosen = glassAlpha == WindowSurfaceAlpha ? window
            : glassAlpha == PanelSurfaceAlpha ? panel
            : glassAlpha == CardSurfaceAlpha ? card
            : glassAlpha;
        return Math.Clamp(chosen, MinOpacity, 1f);
    }

    /// <summary>
    /// 纯函数：模糊之上那层压暗的强度。Dalamud 的模糊固定先把画面缩到八分之一再放大，强度再小也已经明显是糊的；
    /// 所以把这层压暗跟着强度一起减，调低时整体才真的变"轻"。
    /// </summary>
    public static float VeilAlpha(float blur)
        => 0.18f + (Luminosity.W - 0.18f) * Math.Clamp(blur / DefaultBlur, 0f, 1f);
    /// <summary>
    /// 把一块圆角矩形后面的画面模糊掉。<paramref name="prepend"/> 为真时插到绘制列表最前面（普通窗口用：模糊要排在窗口底色之前）；
    /// 为假时按当前位置追加（自己画垫底的面板用：先模糊、再画半透明垫底）。窗口正在淡入淡出时模糊强度跟着透明度走。
    /// </summary>
    public static void BlurBehind(ImDrawListPtr drawList, Vector2 min, Vector2 max, float rounding, bool prepend)
    {
        if (!Active)
            return;
        var alpha = ImGui.GetStyle().Alpha;
        if (alpha < 0.15f || max.X - min.X < 2f || max.Y - min.Y < 2f)
            return;
        // 模糊回调读的是主视口的渲染目标；被拖出游戏窗口的窗口不模糊。
        if (ImGui.GetWindowViewport().ID != ImGui.GetMainViewport().ID)
            return;

        try
        {
            var strength = Math.Clamp(Blur, 0f, MaxBlur) * alpha;
            if (strength > 0.02f)
                BlurCore(drawList, min, max, strength, rounding, prepend, Luminosity with { W = VeilAlpha(Blur) });
        }
        catch (Exception ex) when (ex is MissingMethodException or MissingMemberException or TypeLoadException)
        {
            // 这一版 Dalamud 没有模糊接口：此后一律退回不透明底，不再尝试。
            _blurBroken = true;
            OnBlurFailure?.Invoke(ex);
        }
    }

    /// <summary>
    /// 普通窗口（有自己底色的窗口）的背景：模糊窗口后面的画面，再画鼠标背景光。紧跟在窗口开始之后调用。
    /// </summary>
    public static void WindowBackdrop()
    {
        if (!Enabled || !Supported)
            return;
        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var rounding = ImGui.GetStyle().WindowRounding;
        BlurBehind(drawList, min, max, rounding, prepend: true);
        using (Primitives.ClipRectScope.FullScreen(drawList))
        {
            HoverGlow(drawList, min, max, rounding);
        }
    }

    /// <summary>
    /// 鼠标停在当前窗口上时的光：光标处一团高斯衰减的柔光，加上窗口边缘靠近光标的那一段被照亮（边缘比内部亮得多，
    /// 像光打在玻璃棱上）。颜色在暖白与冷白之间缓慢呼吸；离开后淡出。做法照液态玻璃着色器里的鼠标光，
    /// 只是改用带逐顶点颜色的网格来画，没有分层的色带。
    /// </summary>
    public static void HoverGlow(ImDrawListPtr drawList, Vector2 min, Vector2 max, float rounding)
    {
        if (!Enabled || !Supported)
            return;
        var hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        var amount = UiAnim.Toggle(ImGui.GetID("##glass-glow"), hovered, GlowFadeSeconds);
        var size = max - min;
        if (amount <= 0.01f || size.X < 4f || size.Y < 4f)
            return;

        Vector2 mouse;
        if (ImGui.IsMousePosValid())
        {
            var rawMouse = ImGui.GetIO().MousePos;
            mouse = rawMouse;
            _lastValidMouse = rawMouse;
            _hasValidMouse = true;
        }
        else if (_hasValidMouse)
        {
            mouse = _lastValidMouse;
        }
        else
        {
            return;
        }

        var time = (float)ImGui.GetTime();
        var pulse = 0.78f + 0.22f * MathF.Sin(time * 2.15f);
        var phase = mouse.X * 0.007f - mouse.Y * 0.005f + time * 0.55f;
        var color = UiColors.Mix(WarmLight, CoolLight, 0.5f + 0.5f * MathF.Sin(phase));
        var reach = GlowRadius * ImGuiHelpers.GlobalScale;
        var radius = MathF.Max(0f, MathF.Min(rounding, MathF.Min(size.X, size.Y) * 0.5f));
        var strength = amount * pulse * ImGui.GetStyle().Alpha;

        SoftLight(drawList, min, max, radius, mouse, color, GlowPeak * strength, reach);
        RimLight(drawList, min, max, radius, mouse, color, RimPeak * strength, reach * 0.8f);
    }

    /// <summary>纯函数：离光心 <paramref name="distance"/> 处的亮度（高斯衰减，光心为 1，一个半径处约 0.37）。</summary>
    public static float Falloff(float distance, float radius)
        => radius <= 0f ? 0f : MathF.Exp(-(distance * distance) / (radius * radius));

    // 柔光：一张同心环网格，每个顶点的透明度按离光心的距离取高斯值，环与环之间由显卡线性插值，没有色带。
    // 顶点沿射线被圆角矩形的边界截住，所以不会画到圆角之外。
    private static void SoftLight(ImDrawListPtr drawList, Vector2 min, Vector2 max, float radius, Vector2 center, Vector4 color, float peak, float reach)
    {
        if (peak <= 0.002f)
            return;
        // 光心收进圆角矩形里面一点（离边 0.3 个圆角半径就一定在圆角之内），光标压在边上、角上也不会画到外面。
        var inset = radius * 0.3f + 1f;
        var origin = new Vector2(
            Math.Clamp(center.X, min.X + inset, max.X - inset),
            Math.Clamp(center.Y, min.Y + inset, max.Y - inset));

        Span<float> exits = stackalloc float[GlowSegments];
        for (var index = 0; index < GlowSegments; index++)
            exits[index] = RayExit(origin, Directions[index], min, max, radius);

        var rgb = ImGui.GetColorU32(color with { W = 1f }) & 0x00FFFFFFu;
        var uv = ImGui.GetFontTexUvWhitePixel();
        const int vertexCount = 1 + GlowRings * GlowSegments;
        const int indexCount = GlowSegments * 3 + (GlowRings - 1) * GlowSegments * 6;
        drawList.PrimReserve(indexCount, vertexCount);
        var first = drawList.VtxCurrentIdx;

        drawList.PrimWriteVtx(origin, uv, rgb | ((uint)(Math.Clamp(peak, 0f, 1f) * 255f) << 24));
        for (var ring = 1; ring <= GlowRings; ring++)
        {
            var ringRadius = reach * GlowExtent * ring / GlowRings;
            for (var index = 0; index < GlowSegments; index++)
            {
                var distance = MathF.Min(ringRadius, exits[index]);
                // 最外一圈透明度归零，光的边界不留一条线。
                var alpha = ring == GlowRings ? 0f : peak * Falloff(distance, reach);
                drawList.PrimWriteVtx(origin + Directions[index] * distance, uv, rgb | ((uint)(Math.Clamp(alpha, 0f, 1f) * 255f) << 24));
            }
        }

        for (var index = 0; index < GlowSegments; index++)
        {
            var next = (index + 1) % GlowSegments;
            drawList.PrimWriteIdx((ushort)first);
            drawList.PrimWriteIdx((ushort)(first + 1 + index));
            drawList.PrimWriteIdx((ushort)(first + 1 + next));
        }

        for (var ring = 1; ring < GlowRings; ring++)
        {
            var inner = first + 1 + (uint)((ring - 1) * GlowSegments);
            var outer = inner + GlowSegments;
            for (var index = 0; index < GlowSegments; index++)
            {
                var next = (index + 1) % GlowSegments;
                drawList.PrimWriteIdx((ushort)(inner + index));
                drawList.PrimWriteIdx((ushort)(outer + index));
                drawList.PrimWriteIdx((ushort)(outer + next));
                drawList.PrimWriteIdx((ushort)(inner + index));
                drawList.PrimWriteIdx((ushort)(outer + next));
                drawList.PrimWriteIdx((ushort)(inner + next));
            }
        }
    }

    // 边缘光：沿圆角矩形的轮廓走一圈，离光标近的那一段按高斯衰减描亮。只处理光够得着的那几段。
    private static void RimLight(ImDrawListPtr drawList, Vector2 min, Vector2 max, float radius, Vector2 center, Vector4 color, float peak, float reach)
    {
        if (peak <= 0.004f)
            return;
        var scale = ImGuiHelpers.GlobalScale;
        var a = min + new Vector2(0.5f, 0.5f);
        var b = max - new Vector2(0.5f, 0.5f);
        var thickness = MathF.Max(1f, 1.25f * scale);
        var step = MathF.Max(4f, 9f * scale);
        var range = reach * GlowExtent;
        var invReachSq = reach > 0f ? 1f / (reach * reach) : 0f;
        var rgb = ImGui.GetColorU32(color with { W = 1f }) & 0x00FFFFFFu;

        RimEdge(drawList, new Vector2(a.X + radius, a.Y), new Vector2(b.X - radius, a.Y), center, rgb, peak, invReachSq, range, step, thickness);
        RimEdge(drawList, new Vector2(b.X, a.Y + radius), new Vector2(b.X, b.Y - radius), center, rgb, peak, invReachSq, range, step, thickness);
        RimEdge(drawList, new Vector2(b.X - radius, b.Y), new Vector2(a.X + radius, b.Y), center, rgb, peak, invReachSq, range, step, thickness);
        RimEdge(drawList, new Vector2(a.X, b.Y - radius), new Vector2(a.X, a.Y + radius), center, rgb, peak, invReachSq, range, step, thickness);
        if (radius > 1f)
        {
            RimCorner(drawList, new Vector2(b.X - radius, a.Y + radius), radius, -MathF.PI * 0.5f, center, rgb, peak, invReachSq, range, thickness);
            RimCorner(drawList, new Vector2(b.X - radius, b.Y - radius), radius, 0f, center, rgb, peak, invReachSq, range, thickness);
            RimCorner(drawList, new Vector2(a.X + radius, b.Y - radius), radius, MathF.PI * 0.5f, center, rgb, peak, invReachSq, range, thickness);
            RimCorner(drawList, new Vector2(a.X + radius, a.Y + radius), radius, MathF.PI, center, rgb, peak, invReachSq, range, thickness);
        }
    }

    private static void RimEdge(ImDrawListPtr drawList, Vector2 from, Vector2 to, Vector2 center, uint rgb, float peak, float invReachSq, float range, float step, float thickness)
    {
        var edge = to - from;
        var length = edge.Length();
        if (length < 1f)
            return;
        var direction = edge / length;
        // 光标在这条边上的投影；只走投影两侧够得着的那一段。
        var along = Vector2.Dot(center - from, direction);
        var start = Math.Clamp(along - range, 0f, length);
        var end = Math.Clamp(along + range, 0f, length);
        for (var t = start; t < end; t += step)
        {
            var next = MathF.Min(end, t + step);
            var p0 = from + direction * t;
            var p1 = from + direction * next;
            var alpha = peak * MathF.Exp(-Vector2.DistanceSquared((p0 + p1) * 0.5f, center) * invReachSq);
            if (alpha > 0.004f)
                drawList.AddLine(p0, p1, rgb | ((uint)(MathF.Min(1f, alpha) * 255f) << 24), thickness);
        }
    }

    private static void RimCorner(ImDrawListPtr drawList, Vector2 pivot, float radius, float startAngle, Vector2 center, uint rgb, float peak, float invReachSq, float range, float thickness)
    {
        var maxDist = range + radius;
        if (Vector2.DistanceSquared(pivot, center) > maxDist * maxDist)
            return;
        const int steps = 6;
        var previous = pivot + new Vector2(MathF.Cos(startAngle), MathF.Sin(startAngle)) * radius;
        for (var index = 1; index <= steps; index++)
        {
            var angle = startAngle + MathF.PI * 0.5f * index / steps;
            var point = pivot + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            var alpha = peak * MathF.Exp(-Vector2.DistanceSquared((previous + point) * 0.5f, center) * invReachSq);
            if (alpha > 0.004f)
                drawList.AddLine(previous, point, rgb | ((uint)(MathF.Min(1f, alpha) * 255f) << 24), thickness);
            previous = point;
        }
    }

    /// <summary>
    /// 纯函数：从圆角矩形内的一点沿单位方向 <paramref name="direction"/> 射出，走多远碰到圆角矩形的边。
    /// 先和外接矩形求交；落点在某个圆角的范围里时，再和那个圆角的圆求交。
    /// </summary>
    public static float RayExit(Vector2 origin, Vector2 direction, Vector2 min, Vector2 max, float radius)
    {
        const float Epsilon = 1e-6f;
        var tx = direction.X > Epsilon ? (max.X - origin.X) / direction.X
            : direction.X < -Epsilon ? (min.X - origin.X) / direction.X
            : float.MaxValue;
        var ty = direction.Y > Epsilon ? (max.Y - origin.Y) / direction.Y
            : direction.Y < -Epsilon ? (min.Y - origin.Y) / direction.Y
            : float.MaxValue;
        var t = MathF.Max(0f, MathF.Min(tx, ty));
        if (radius <= 0f || t >= float.MaxValue)
            return t;

        var hit = origin + direction * t;
        float cornerX;
        if (hit.X < min.X + radius)
            cornerX = min.X + radius;
        else if (hit.X > max.X - radius)
            cornerX = max.X - radius;
        else
            return t;

        float cornerY;
        if (hit.Y < min.Y + radius)
            cornerY = min.Y + radius;
        else if (hit.Y > max.Y - radius)
            cornerY = max.Y - radius;
        else
            return t;

        // 射线与圆角所在的圆：取较远的那个交点（朝着角的那段弧）。
        var toOrigin = origin - new Vector2(cornerX, cornerY);
        var b = Vector2.Dot(toOrigin, direction);
        var c = toOrigin.LengthSquared() - radius * radius;
        var discriminant = b * b - c;
        if (discriminant < 0f)
            return t;
        var arc = -b + MathF.Sqrt(discriminant);
        return arc > 0f && arc < t ? arc : t;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BlurCore(ImDrawListPtr drawList, Vector2 min, Vector2 max, float strength, float rounding, bool prepend, Vector4 veil)
    {
        if (prepend)
            ImGuiHelpers.PrependBlurBehind(drawList, min, max, strength, rounding, default, veil, Grain);
        else
            ImGuiHelpers.AddBlurBehind(drawList, min, max, strength, rounding, default, veil, Grain);
    }

    private static Vector2[] BuildDirections()
    {
        var directions = new Vector2[GlowSegments];
        for (var index = 0; index < GlowSegments; index++)
        {
            var angle = MathF.Tau * index / GlowSegments;
            directions[index] = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }

        return directions;
    }
}
