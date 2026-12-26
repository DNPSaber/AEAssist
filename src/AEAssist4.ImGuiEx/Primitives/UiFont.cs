using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 按屏幕字号选择烘焙字体，测量文字并对齐像素绘制。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only registered font handles and per-frame resolved pointers.")]
public static class UiFont
{
    /// <summary>页面主标题的逻辑字号。</summary>
    public const float TitleLogicalSize = 18f;

    /// <summary>卡片区段标题的逻辑字号。</summary>
    public const float SectionLogicalSize = 15.5f;

    /// <summary>小字的逻辑字号：说明文字、热键格上的两行标签。</summary>
    public const float SmallLogicalSize = 13f;

    /// <summary>极小字的逻辑字号：键位角标（只含英文与数字）。</summary>
    public const float TinyLogicalSize = 11f;

    private static IFontHandle? _smallHandle;
    private static IFontHandle? _tinyHandle;
    private static IFontHandle? _titleHandle;
    private static int _resolvedFrame = -1;
    private static float _cachedBodyFontSize;
    private static ImFontPtr _small;
    private static ImFontPtr _tiny;
    private static ImFontPtr _title;
    private static float _smallScreenSize;
    private static float _tinyScreenSize;
    private static float _titleScreenSize;

    /// <summary>页面主标题字号（屏幕像素）。</summary>
    public static float TitleSize => MathF.Max(ImGui.GetFontSize(), TitleLogicalSize * ImGuiHelpers.GlobalScale);

    /// <summary>卡片区段标题字号（屏幕像素）。</summary>
    public static float SectionSize => MathF.Max(ImGui.GetFontSize(), SectionLogicalSize * ImGuiHelpers.GlobalScale);

    /// <summary>小字取说明字号和 13 逻辑像素中的较大值，以正文字号为上限。</summary>
    public static float SmallSize => MathF.Min(ImGui.GetFontSize(), MathF.Max(CaptionSize, SmallLogicalSize * ImGuiHelpers.GlobalScale));

    /// <summary>极小字取热键提示字号和 11 逻辑像素中的较大值，以正文字号为上限。</summary>
    public static float TinySize => MathF.Min(ImGui.GetFontSize(), MathF.Max(ShortcutSize, TinyLogicalSize * ImGuiHelpers.GlobalScale));

    /// <summary>说明文字的目标字号（屏幕像素）。</summary>
    public static float CaptionSize => MathF.Round(ImGui.GetFontSize() * 0.85f);

    /// <summary>紧凑热键提示的目标字号（屏幕像素）。</summary>
    public static float ShortcutSize => MathF.Round(ImGui.GetFontSize() * 0.80f);

    /// <summary>
    /// 注册按小字号单独烘焙的字体（宿主启动时调用，卸载时传 null 清掉）。
    /// small 须覆盖正文的全部字形；tiny 只需要英文与数字。
    /// </summary>
    public static void UseHandles(IFontHandle? small, IFontHandle? tiny)
        => UseHandles(small, tiny, null);

    /// <summary>
    /// 注册按小字号与标题字号单独烘焙的字体（宿主启动时调用，卸载时传 null 清掉）。
    /// </summary>
    public static void UseHandles(IFontHandle? small, IFontHandle? tiny, IFontHandle? title)
    {
        _smallHandle = small;
        _tinyHandle = tiny;
        _titleHandle = title;
        _resolvedFrame = -1;
        _cachedBodyFontSize = 0f;
        _smallScreenSize = 0f;
        _tinyScreenSize = 0f;
        _titleScreenSize = 0f;
    }

    /// <summary>把坐标取整到像素：自绘文字落在半个像素上会发虚。</summary>
    public static Vector2 Snap(Vector2 position) => new(MathF.Floor(position.X), MathF.Floor(position.Y));

    /// <summary>
    /// 相差半个像素以内时用原生字号，介于两档之间时缩小较大的字体。
    /// 缺失的字体字号传 0。返回 0 表示正文，1 表示小字，2 表示极小字。
    /// </summary>
    public static int PickFont(float wanted, float bodySize, float smallSize, float tinySize, out float drawSize)
    {
        const float Tolerance = 0.5f;
        if (wanted >= bodySize - Tolerance)
        {
            drawSize = bodySize;
            return 0;
        }

        if (smallSize > 0f && wanted > smallSize + Tolerance)
        {
            drawSize = wanted;
            return 0;
        }

        if (smallSize > 0f && wanted >= smallSize - Tolerance)
        {
            drawSize = smallSize;
            return 1;
        }

        if (tinySize > 0f && wanted <= tinySize + Tolerance)
        {
            drawSize = wanted >= tinySize - Tolerance ? tinySize : wanted;
            return 2;
        }

        drawSize = wanted;
        return smallSize > 0f ? 1 : 0;
    }

    /// <summary>
    /// 纯函数：按缩放后的目标字号在四套字体中选出最清晰的一套。
    /// 返回 0 = 正文字体，1 = 小字，2 = 极小字，3 = 标题字。
    /// 放大优先选标题字；介于小字与正文之间优先降采样正文（避免小字升采样发虚）。
    /// </summary>
    public static int PickScaledFont(float wanted, float bodySize, float smallSize, float tinySize, float titleSize, out float drawSize)
    {
        const float Tolerance = 0.5f;
        if (wanted > bodySize + Tolerance)
        {
            if (titleSize > bodySize + Tolerance)
            {
                drawSize = MathF.Abs(wanted - titleSize) <= Tolerance ? titleSize : wanted;
                return 3;
            }

            drawSize = wanted;
            return 0;
        }

        return PickFont(wanted, bodySize, smallSize, tinySize, out drawSize);
    }

    /// <summary>按缩放字号测量切片文字尺寸（零字符串分配，与 <see cref="DrawScaled"/> 用同一套选字规则）。</summary>
    public static Vector2 MeasureScaled(ReadOnlySpan<char> text, float fontSize)
    {
        if (text.IsEmpty)
            return new Vector2(0f, fontSize);

        var font = ResolveScaled(text, fontSize, out var drawSize, out var isBody);
        if (isBody)
            return ImGui.CalcTextSize(text) * (drawSize / MathF.Max(1f, ImGui.GetFontSize()));

        using var pushed = ImRaii.PushFont(font);
        var native = ImGui.CalcTextSize(text);
        var nativeSize = MathF.Max(1f, ImGui.GetFontSize());
        return native * (drawSize / nativeSize);
    }

    /// <summary>按缩放字号在绘制列表上绘制切片文字（零字符串分配）；坐标取整到像素。</summary>
    public static void DrawScaled(ImDrawListPtr drawList, Vector2 position, uint color, ReadOnlySpan<char> text, float fontSize)
    {
        if (text.IsEmpty)
            return;

        var font = ResolveScaled(text, fontSize, out var drawSize, out _);
        drawList.AddText(font, drawSize, Snap(position), color, text);
    }

    /// <summary>按指定字号测量文字尺寸（与 <see cref="Draw"/> 用同一套选字规则）。</summary>
    public static Vector2 Measure(string text, float fontSize)
        => MeasureScaled(text, fontSize);

    /// <summary>按指定字号在绘制列表上画文字；坐标取整到像素。</summary>
    public static void Draw(ImDrawListPtr drawList, Vector2 position, uint color, string text, float fontSize)
        => DrawScaled(drawList, position, color, text, fontSize);

    /// <summary>按指定字号、在 <paramref name="wrapWidth"/> 宽度内自动换行后测量文字尺寸（与 <see cref="DrawWrapped"/> 同一套选字规则）。</summary>
    public static Vector2 MeasureWrapped(string text, float fontSize, float wrapWidth)
    {
        if (string.IsNullOrEmpty(text))
            return new Vector2(0f, fontSize);

        var font = ResolveScaled(text, fontSize, out var drawSize, out _);
        return ImGui.CalcTextSizeA(font, drawSize, float.MaxValue, MathF.Max(1f, wrapWidth), text, out _);
    }

    /// <summary>按指定字号画一段自动换行的文字；坐标取整到像素。行数由调用方用裁剪矩形限制。</summary>
    public static void DrawWrapped(ImDrawListPtr drawList, Vector2 position, uint color, string text, float fontSize, float wrapWidth)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var font = ResolveScaled(text, fontSize, out var drawSize, out _);
        drawList.AddText(font, drawSize, Snap(position), color, text, MathF.Max(1f, wrapWidth));
    }

    /// <summary>纯函数：折行后的文字高度相当于几行（至少 1 行，至多 <paramref name="maxLines"/> 行）。</summary>
    public static int LineCount(float wrappedHeight, float lineHeight, int maxLines)
        => Math.Clamp((int)MathF.Round(wrappedHeight / MathF.Max(1f, lineHeight)), 1, Math.Max(1, maxLines));

    /// <summary>用正文字体在绘制列表上画文字；坐标取整到像素。自绘控件画标签时统一走这里。</summary>
    public static void Text(ImDrawListPtr drawList, Vector2 position, uint color, string text)
        => drawList.AddText(Snap(position), color, text);

    /// <summary>用正文字体在绘制列表上画切片文字（零字符串分配）；坐标取整到像素。</summary>
    public static void Text(ImDrawListPtr drawList, Vector2 position, uint color, ReadOnlySpan<char> text)
        => drawList.AddText(Snap(position), color, text);

    private static ImFontPtr ResolveScaled(ReadOnlySpan<char> text, float fontSize, out float drawSize, out bool isBody)
    {
        Refresh();
        var bodySize = ImGui.GetFontSize();
        var tinySize = _tinyScreenSize > 0f && IsAscii(text) ? _tinyScreenSize : 0f;
        var pick = PickScaledFont(fontSize, bodySize, _smallScreenSize, tinySize, _titleScreenSize, out drawSize);
        isBody = pick == 0;
        return pick switch
        {
            1 => _small,
            2 => _tiny,
            3 => _title,
            _ => ImGui.GetFont(),
        };
    }

    /// <summary>用页面主标题字号在绘制列表上绘制文字（优先使用独立烘焙的标题字体）。</summary>
    public static void DrawTitle(ImDrawListPtr drawList, Vector2 position, uint color, string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        Refresh();
        var font = _titleScreenSize > 0f ? _title : ImGui.GetFont();
        var size = _titleScreenSize > 0f ? _titleScreenSize : TitleSize;
        drawList.AddText(font, size, Snap(position), color, text);
    }

    /// <summary>测量页面主标题尺寸（与 <see cref="DrawTitle"/> 一致）。</summary>
    public static Vector2 MeasureTitle(string text)
    {
        if (string.IsNullOrEmpty(text))
            return new Vector2(0f, TitleSize);

        Refresh();
        if (_titleScreenSize > 0f)
        {
            using var pushed = ImRaii.PushFont(_title);
            return ImGui.CalcTextSize(text);
        }

        var nativeSize = MathF.Max(1f, ImGui.GetFontSize());
        return ImGui.CalcTextSize(text) * (TitleSize / nativeSize);
    }

    /// <summary>用区段标题字号在绘制列表上绘制文字。</summary>
    public static void DrawSection(ImDrawListPtr drawList, Vector2 position, uint color, string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        Refresh();
        var font = _titleScreenSize > 0f ? _title : ImGui.GetFont();
        var size = SectionSize;
        drawList.AddText(font, size, Snap(position), color, text);
    }

    private static void Refresh()
    {
        var frame = ImGui.GetFrameCount();
        var bodySize = ImGui.GetFontSize();
        if ((uint)(frame - _resolvedFrame) == 0u && MathF.Abs(bodySize - _cachedBodyFontSize) <= 0.1f)
            return;
        _resolvedFrame = frame;
        _cachedBodyFontSize = bodySize;
        _smallScreenSize = GetScreenSize(_smallHandle, bodySize, out _small);
        _tinyScreenSize = GetScreenSize(_tinyHandle, bodySize, out _tiny);
        _titleScreenSize = GetScreenSize(_titleHandle, bodySize, out _title, larger: true);
    }

    private static float GetScreenSize(IFontHandle? handle, float bodySize, out ImFontPtr font, bool larger = false)
    {
        font = default;
        if (handle is null || !handle.Available)
            return 0f;

        // 字体入栈后读取含全局和当前窗口缩放的屏幕字号。
        using var pushed = handle.Push();
        font = ImGui.GetFont();
        if (font.IsNull)
            return 0f;

        var size = ImGui.GetFontSize();
        var valid = larger ? size > bodySize + 0.5f : size > 0f && size < bodySize - 0.5f;
        return valid ? size : 0f;
    }

    private static bool IsAscii(ReadOnlySpan<char> text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] > 0x7E)
                return false;
        }

        return true;
    }
    /// <summary>纯函数：文字宽度超过上限时等比缩小字号，但不低于下限。</summary>
    public static float FitSize(float fontSize, float naturalWidth, float maxWidth, float minFontSize)
    {
        if (!float.IsFinite(fontSize) || !float.IsFinite(naturalWidth) || !float.IsFinite(maxWidth) || !float.IsFinite(minFontSize))
            return float.IsFinite(fontSize) ? fontSize : 0f;
        var floor = MathF.Min(fontSize, minFontSize);
        if (naturalWidth <= maxWidth || naturalWidth <= 0f)
            return fontSize;
        return MathF.Max(floor, fontSize * MathF.Max(0f, maxWidth) / naturalWidth);
    }

    /// <summary>
    /// 纯函数：把一个短标签拆成上下两行。有空格就在最靠近中间的空格处断开，否则从中间断开（前半不少于后半）；
    /// 两个字以内不拆，<paramref name="second"/> 为空串。
    /// </summary>
    public static void SplitTwoLines(string label, out string first, out string second)
    {
        if (string.IsNullOrEmpty(label) || label.Length <= 2)
        {
            first = label ?? string.Empty;
            second = string.Empty;
            return;
        }

        var middle = (label.Length + 1) / 2;
        var best = -1;
        for (var i = 1; i < label.Length - 1; i++)
        {
            if (label[i] == ' ' && (best < 0 || Math.Abs(i - middle) < Math.Abs(best - middle)))
                best = i;
        }

        if (best > 0)
        {
            first = label[..best];
            second = label[(best + 1)..];
            return;
        }

        first = label[..middle];
        second = label[middle..];
    }
}
