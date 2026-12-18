using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Safety;

/// <summary>
/// 集中定义的 UI 语义色、主题感知色板与间距/圆角设计令牌，避免在调用点硬编码 Vector4 与魔数。
/// </summary>
public static class UiColors
{
    /// <summary>超小间距（逻辑像素）。</summary>
    public const float SpaceXs = 4f;

    /// <summary>小间距（逻辑像素）。</summary>
    public const float SpaceSm = 6f;

    /// <summary>常规间距（逻辑像素）。</summary>
    public const float SpaceMd = 10f;

    /// <summary>大间距（逻辑像素）。</summary>
    public const float SpaceLg = 16f;

    /// <summary>小圆角半径（逻辑像素）。</summary>
    public const float RadiusSm = 6f;

    /// <summary>中圆角半径（逻辑像素）。</summary>
    public const float RadiusMd = 12f;

    /// <summary>胶囊全圆角哨兵值（绘制时按控件高度一半钳制）。</summary>
    public const float RadiusPill = 999f;

    /// <summary>成功/就绪状态（绿色）。</summary>
    public static readonly Vector4 Success = new(0x4A / 255f, 0xDE / 255f, 0x80 / 255f, 1f);

    /// <summary>警告/注意状态（橙色）。</summary>
    public static readonly Vector4 Warning = new(0xFB / 255f, 0xBF / 255f, 0x24 / 255f, 1f);

    /// <summary>错误/失败状态（红色）。</summary>
    public static readonly Vector4 Error = new(0xF8 / 255f, 0x71 / 255f, 0x71 / 255f, 1f);

    /// <summary>信息/提示状态（蓝色）。</summary>
    public static readonly Vector4 Info = new(0x7D / 255f, 0xD3 / 255f, 0xFC / 255f, 1f);

    /// <summary>高对比度主文本（白色）。</summary>
    public static readonly Vector4 TextPrimary = new(0xEC / 255f, 0xED / 255f, 0xEE / 255f, 1f);

    /// <summary>浅色背景上的深色文本。</summary>
    public static readonly Vector4 TextDark = new(0.11f, 0.12f, 0.15f, 1f);

    /// <summary>强调背景上的纯白前景文本。</summary>
    public static readonly Vector4 TextOnAccent = new(1f, 1f, 1f, 1f);

    /// <summary>高亮指标值文本（浅青蓝）。</summary>
    public static readonly Vector4 Highlight = new(0xB4 / 255f, 0xBE / 255f, 0xFF / 255f, 1f);

    /// <summary>近战身位目标攻击范围圈默认色（紫粉色）。</summary>
    public static readonly Vector4 PositionalAttackRange = new(0xE7 / 255f, 0x8A / 255f, 0xFA / 255f, 1f);

    /// <summary>胶囊开关关闭态背景（深板岩灰）。</summary>
    public static readonly Vector4 MutedPillBg = new(0x1B / 255f, 0x1C / 255f, 0x21 / 255f, 1f);

    /// <summary>胶囊开关关闭态悬停背景。</summary>
    public static readonly Vector4 MutedPillHovered = new(0x28 / 255f, 0x2A / 255f, 0x31 / 255f, 1f);

    /// <summary>胶囊开关关闭态按下背景。</summary>
    public static readonly Vector4 MutedPillActive = new(0x17 / 255f, 0x18 / 255f, 0x1C / 255f, 1f);

    /// <summary>胶囊开关关闭态细描边。</summary>
    public static readonly Vector4 MutedPillBorder = new(0x4A / 255f, 0x4E / 255f, 0x59 / 255f, 1f);

    /// <summary>胶囊开关关闭态弱化文本。</summary>
    public static readonly Vector4 MutedPillText = new(0xB6 / 255f, 0xBA / 255f, 0xC5 / 255f, 1f);

    /// <summary>运行状态主色（绿）。三种状态色与状态胶囊一致：绿 / 琥珀 / 灰。</summary>
    public static readonly Vector4 StateRunning = new(0x4A / 255f, 0xDE / 255f, 0x80 / 255f, 1f);

    /// <summary>暂停状态主色（琥珀）。</summary>
    public static readonly Vector4 StatePaused = new(0xFB / 255f, 0xBF / 255f, 0x24 / 255f, 1f);

    /// <summary>停止状态主色（中性灰：停止不是出错）。</summary>
    public static readonly Vector4 StateStopped = new(0x8C / 255f, 0x90 / 255f, 0x9C / 255f, 1f);

    /// <summary>进度条底槽背景。</summary>
    public static readonly Vector4 ProgressTrack = new(0x24 / 255f, 0x26 / 255f, 0x2C / 255f, 1f);

    /// <summary>进度条边框色。</summary>
    public static readonly Vector4 ProgressBorder = new(0x3A / 255f, 0x3D / 255f, 0x46 / 255f, 1f);

    /// <summary>Discord 品牌强调色。</summary>
    public static readonly Vector4 BrandDiscord = new(0x58 / 255f, 0x65 / 255f, 0xF2 / 255f, 1f);

    /// <summary>爱发电品牌强调色。</summary>
    public static readonly Vector4 BrandAfdian = new(0x94 / 255f, 0x6C / 255f, 0xE6 / 255f, 1f);

    private static readonly Vector4[] AvatarFallbackPalette =
    [
        new(0x4F / 255f, 0x46 / 255f, 0xE5 / 255f, 1f),
        new(0x0D / 255f, 0x94 / 255f, 0x88 / 255f, 1f),
        new(0xDB / 255f, 0x27 / 255f, 0x77 / 255f, 1f),
        new(0xD9 / 255f, 0x77 / 255f, 0x06 / 255f, 1f),
        new(0x7C / 255f, 0x3A / 255f, 0xED / 255f, 1f),
        new(0x25 / 255f, 0x63 / 255f, 0xEB / 255f, 1f),
    ];

    /// <summary>根据贡献者标识散列选取无头像时的柔和宝石色底色。</summary>
    public static Vector4 AvatarFallbackColor(uint hash) => AvatarFallbackPalette[hash % (uint)AvatarFallbackPalette.Length];

    private static readonly Vector4 DarkSurfaceCard = new(0x1F / 255f, 0x21 / 255f, 0x26 / 255f, 1f);
    private static readonly Vector4 LightSurfaceCard = new(0.95f, 0.96f, 0.98f, 1f);
    private static readonly Vector4 DarkSurfaceSubtle = new(0x24 / 255f, 0x26 / 255f, 0x2C / 255f, 1f);
    private static readonly Vector4 LightSurfaceSubtle = new(0.90f, 0.92f, 0.95f, 0.95f);
    private static readonly Vector4 DarkBorderSubtle = new(0x3A / 255f, 0x3D / 255f, 0x46 / 255f, 1f);
    private static readonly Vector4 LightBorderSubtle = new(0.35f, 0.40f, 0.48f, 1f);
    private static readonly Vector4 LightTextMuted = new(0.38f, 0.42f, 0.48f, 1f);
    private static readonly Vector4 DarkAccentFallback = new(0x8B / 255f, 0x9B / 255f, 0xFF / 255f, 1f);
    private static readonly Vector4 LightAccentFallback = new(0.16f, 0.46f, 0.86f, 1f);
    private static readonly Vector4 DarkKeyCapFace = new(0x17 / 255f, 0x18 / 255f, 0x1C / 255f, 1f);
    private static readonly Vector4 LightKeyCapFace = new(0.93f, 0.95f, 0.98f, 0.94f);
    private static readonly Vector4 DarkKeyCapEdge = new(0x3A / 255f, 0x3D / 255f, 0x46 / 255f, 1f);
    private static readonly Vector4 LightKeyCapEdge = new(0.55f, 0.60f, 0.68f, 0.85f);

    private static bool _imguiNativeUnavailable;

    /// <summary>当前是否存在活跃的 ImGui 上下文（无头测试下或缺少原生 cimgui 时安全返回 false）。</summary>
    public static bool HasActiveContext()
    {
        if (_imguiNativeUnavailable)
            return false;

        try
        {
            return !ImGui.GetCurrentContext().IsNull;
        }
        catch (TypeInitializationException)
        {
            _imguiNativeUnavailable = true;
            return false;
        }
        catch (DllNotFoundException)
        {
            _imguiNativeUnavailable = true;
            return false;
        }
    }

    /// <summary>计算线性 RGBA 颜色的相对感知亮度（<c>[0, 1]</c>）。</summary>
    public static float ComputeLuminance(Vector4 color)
        => 0.2126f * Math.Clamp(color.X, 0f, 1f)
           + 0.7152f * Math.Clamp(color.Y, 0f, 1f)
           + 0.0722f * Math.Clamp(color.Z, 0f, 1f);

    /// <summary>纯函数判定背景色是否属于浅色主题（亮度大于 0.5）。</summary>
    public static bool IsLightColor(Vector4 backgroundColor) => ComputeLuminance(backgroundColor) > 0.5f;

    /// <summary>全部窗口都推入浮岛深色主题（<c>IslandTheme</c>），不再跟随宿主的浅色 / 深色样式，所以恒为 false。</summary>
    public static bool IsLightTheme() => false;

    /// <summary>获取与指定主题匹配的主文本颜色。</summary>
    public static Vector4 TextDefault(bool isLight) => isLight ? TextDark : TextPrimary;

    /// <summary>获取当前主题下的主文本颜色。</summary>
    public static Vector4 TextDefault() => TextDefault(IsLightTheme());

    /// <summary>获取与指定主题匹配的次要弱化文本颜色。</summary>
    public static Vector4 TextMuted(bool isLight) => isLight ? LightTextMuted : IslandGrip;

    /// <summary>获取当前主题下的次要弱化文本颜色。</summary>
    public static Vector4 TextMuted() => TextMuted(IsLightTheme());

    /// <summary>获取与指定主题匹配的卡片容器底色。</summary>
    public static Vector4 SurfaceCard(bool isLight) => isLight ? LightSurfaceCard : DarkSurfaceCard;

    /// <summary>获取当前主题下的卡片容器底色。</summary>
    public static Vector4 SurfaceCard() => SurfaceCard(IsLightTheme());

    /// <summary>获取与指定主题匹配的次级容器底色。</summary>
    public static Vector4 SurfaceSubtle(bool isLight) => isLight ? LightSurfaceSubtle : DarkSurfaceSubtle;

    /// <summary>获取当前主题下的次级容器底色。</summary>
    public static Vector4 SurfaceSubtle() => SurfaceSubtle(IsLightTheme());

    /// <summary>获取与指定主题匹配的弱边框色。</summary>
    public static Vector4 BorderSubtle(bool isLight) => isLight ? LightBorderSubtle : DarkBorderSubtle;

    /// <summary>获取当前主题下的弱边框色。</summary>
    public static Vector4 BorderSubtle() => BorderSubtle(IsLightTheme());

    /// <summary>获取与指定主题匹配的默认主题强调色。</summary>
    public static Vector4 AccentDefault(bool isLight) => isLight ? LightAccentFallback : DarkAccentFallback;

    private static Vector4 _islandAccent = DarkAccentFallback;

    /// <summary>当前强调色（全局唯一一个）：默认雾蓝，战斗浮层每帧把当前 ACR 布局里选的强调色写进来，其余窗口跟着用。</summary>
    public static Vector4 Accent() => _islandAccent;

    /// <summary>设置全局强调色；透明度一律按不透明处理，非有限值忽略。</summary>
    public static void SetAccent(Vector4 accent)
    {
        if (float.IsFinite(accent.X) && float.IsFinite(accent.Y) && float.IsFinite(accent.Z))
            _islandAccent = accent with { W = 1f };
    }

    /// <summary>根据背景色亮度自动选择高对比度前景色（深底白字、浅底深字）。</summary>
    public static Vector4 TextOnColor(Vector4 backgroundColor)
        => ComputeLuminance(backgroundColor) > 0.62f ? TextDark : TextOnAccent;

    /// <summary>获取与指定主题匹配的键位角标底色。</summary>
    public static Vector4 KeyCapFace(bool isLight) => isLight ? LightKeyCapFace : DarkKeyCapFace;

    /// <summary>获取当前主题下的键位角标底色。</summary>
    public static Vector4 KeyCapFace() => KeyCapFace(IsLightTheme());

    /// <summary>获取与指定主题匹配的键位角标边框色。</summary>
    public static Vector4 KeyCapEdge(bool isLight) => isLight ? LightKeyCapEdge : DarkKeyCapEdge;

    /// <summary>获取当前主题下的键位角标边框色。</summary>
    public static Vector4 KeyCapEdge() => KeyCapEdge(IsLightTheme());

    /// <summary>获取与指定主题匹配的键位角标文本色。</summary>
    public static Vector4 KeyCapInk(bool isLight) => TextDefault(isLight);

    /// <summary>获取当前主题下的键位角标文本色。</summary>
    public static Vector4 KeyCapInk() => KeyCapInk(IsLightTheme());

    /// <summary>浮岛风格：浮层与面板的石墨灰底色（不透明度由调用方另给）。</summary>
    public static readonly Vector4 IslandSurface = new(0x12 / 255f, 0x13 / 255f, 0x16 / 255f, 1f);

    /// <summary>浮岛风格：面板上的正文文字。</summary>
    public static readonly Vector4 IslandText = new(0xEC / 255f, 0xED / 255f, 0xEE / 255f, 1f);

    /// <summary>浮岛风格：抓手圆点与次要文字。</summary>
    public static readonly Vector4 IslandGrip = new(0xB4 / 255f, 0xB8 / 255f, 0xC4 / 255f, 1f);

    /// <summary>浮岛风格：面板上的小块底色（文字热键格、图标按钮、次级按钮）。</summary>
    public static readonly Vector4 IslandTile = new(0x2D / 255f, 0x30 / 255f, 0x38 / 255f, 1f);

    /// <summary>浮岛风格：设置行与输入框的底色（比面板略亮一档）。</summary>
    public static readonly Vector4 IslandRow = new(0x26 / 255f, 0x29 / 255f, 0x30 / 255f, 1f);

    /// <summary>浮岛风格：小块悬停时的底色。</summary>
    public static readonly Vector4 IslandTileHovered = new(0x3B / 255f, 0x3F / 255f, 0x49 / 255f, 1f);

    /// <summary>浮岛风格：不透明面板的描边与分隔线。</summary>
    public static readonly Vector4 IslandBorder = new(0x3A / 255f, 0x3D / 255f, 0x46 / 255f, 1f);

    /// <summary>浮岛风格：小块上的细描边（键位角标、次级按钮）。</summary>
    public static readonly Vector4 IslandLine = new(0x4A / 255f, 0x4E / 255f, 0x59 / 255f, 1f);

    /// <summary>浮岛风格：运行中的状态色（亮绿）。</summary>
    public static readonly Vector4 IslandRunning = new(0x4A / 255f, 0xDE / 255f, 0x80 / 255f, 1f);

    /// <summary>浮岛风格：暂停与提醒的状态色（琥珀）。</summary>
    public static readonly Vector4 IslandPaused = new(0xFB / 255f, 0xBF / 255f, 0x24 / 255f, 1f);

    /// <summary>浮岛风格：停止的状态色（灰）。</summary>
    public static readonly Vector4 IslandStopped = new(0x8C / 255f, 0x90 / 255f, 0x9C / 255f, 1f);

    /// <summary>浮岛风格：胶囊开关关闭态底色。</summary>
    public static readonly Vector4 IslandChipOff = new(0x1B / 255f, 0x1C / 255f, 0x21 / 255f, 1f);

    /// <summary>浮岛风格：胶囊开关关闭态悬停底色。</summary>
    public static readonly Vector4 IslandChipOffHovered = new(0x28 / 255f, 0x2A / 255f, 0x31 / 255f, 1f);

    /// <summary>浮岛风格：胶囊开关关闭态描边。</summary>
    public static readonly Vector4 IslandChipOffBorder = new(0x4A / 255f, 0x4E / 255f, 0x59 / 255f, 1f);

    /// <summary>浮岛风格：胶囊开关关闭态文字。</summary>
    public static readonly Vector4 IslandChipOffText = new(0xB6 / 255f, 0xBA / 255f, 0xC5 / 255f, 1f);

    /// <summary>浮岛风格：胶囊开关关闭态的空心圆标记。</summary>
    public static readonly Vector4 IslandChipOffMark = new(0x8C / 255f, 0x90 / 255f, 0x9C / 255f, 1f);

    /// <summary>按 WCAG 2.x 公式计算 sRGB 颜色的相对亮度（先做伽马线性化，忽略透明度）。</summary>
    public static float RelativeLuminance(Vector4 color)
        => 0.2126f * Linearize(color.X) + 0.7152f * Linearize(color.Y) + 0.0722f * Linearize(color.Z);

    /// <summary>按 WCAG 2.x 公式计算两种颜色的对比度（<c>1</c> 到 <c>21</c>，与先后顺序无关）。</summary>
    public static float ContrastRatio(Vector4 first, Vector4 second)
    {
        var a = RelativeLuminance(first);
        var b = RelativeLuminance(second);
        return (MathF.Max(a, b) + 0.05f) / (MathF.Min(a, b) + 0.05f);
    }

    /// <summary>在深色字与纯白字之间选对比度更高的一个，保证实色底上的文字读得清。</summary>
    public static Vector4 ReadableTextOn(Vector4 backgroundColor)
        => ContrastRatio(TextDark, backgroundColor) >= ContrastRatio(TextOnAccent, backgroundColor) ? TextDark : TextOnAccent;

    /// <summary>
    /// 给实色底配一个读得清的文字色：先在深色字与白字里选对比度高的，
    /// 若仍不到 <paramref name="minContrast"/>（中等亮度的颜色两头都不够），就把底色朝远离文字的方向微调到达标为止。
    /// 返回调整后的底色。
    /// </summary>
    public static Vector4 ReadableFill(Vector4 fill, out Vector4 text, float minContrast = 4.5f)
    {
        text = ReadableTextOn(fill);
        var factor = text == TextOnAccent ? 0.95f : 1.06f;
        for (var step = 0; step < 12 && ContrastRatio(text, fill) < minContrast; step++)
            fill = ScaleRgb(fill, factor, fill.W);
        return fill;
    }

    /// <summary>两种颜色按比例线性混合（<paramref name="amount"/> 钳制到 <c>[0, 1]</c>，0 取前者、1 取后者）。</summary>
    public static Vector4 Mix(Vector4 from, Vector4 to, float amount)
        => Vector4.Lerp(from, to, Math.Clamp(amount, 0f, 1f));

    private static float Linearize(float channel)
    {
        var value = Math.Clamp(channel, 0f, 1f);
        return value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
    }

    /// <summary>
    /// 将颜色按比例缩放亮度，保留原始透明度（或指定透明度），并钳制到 <c>[0, 1]</c>。
    /// </summary>
    public static Vector4 ScaleRgb(Vector4 color, float factor, float? alpha = null)
        => new(
            Math.Clamp(color.X * factor, 0f, 1f),
            Math.Clamp(color.Y * factor, 0f, 1f),
            Math.Clamp(color.Z * factor, 0f, 1f),
            alpha ?? color.W);

    /// <summary>
    /// 条件推送颜色。condition=false 时不推送，Dispose 也不弹出。
    /// </summary>
    public static ImRaii.ColorDisposable Push(ImGuiCol col, Vector4 color, bool condition = true)
        => ImRaii.PushColor(col, color, condition);
}
