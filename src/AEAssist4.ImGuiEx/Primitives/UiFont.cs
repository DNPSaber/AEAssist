using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 小字号文字与文字对齐。小字不靠把正文字体缩小来画（缩小是双线性采样，字会发虚），
/// 而是用宿主注册进来的、按小字号单独烘焙的字体原尺寸绘制；没注册时（离线模拟器）才退回缩小绘制。
/// 所有自绘文字的坐标都取整到像素，落在半个像素上同样会发虚。
/// 用于键位角标、热键格上的两行标签、设置行的说明这类次要文字。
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
    private static bool _hasSmall;
    private static bool _hasTiny;
    private static bool _hasTitle;

    /// <summary>页面主标题字号（屏幕像素）。</summary>
    public static float TitleSize => MathF.Max(ImGui.GetFontSize(), TitleLogicalSize * ImGuiHelpers.GlobalScale);

    /// <summary>卡片区段标题字号（屏幕像素）。</summary>
    public static float SectionSize => MathF.Max(ImGui.GetFontSize(), SectionLogicalSize * ImGuiHelpers.GlobalScale);

    /// <summary>小字的字号（屏幕像素）：13 号乘界面缩放，但不超过正文字号。</summary>
    public static float SmallSize => MathF.Min(ImGui.GetFontSize(), SmallLogicalSize * ImGuiHelpers.GlobalScale);

    /// <summary>极小字的字号（屏幕像素）：11 号乘界面缩放，但不超过正文字号。</summary>
    public static float TinySize => MathF.Min(ImGui.GetFontSize(), TinyLogicalSize * ImGuiHelpers.GlobalScale);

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
        _hasSmall = false;
        _hasTiny = false;
        _hasTitle = false;
    }

    /// <summary>把坐标取整到像素：自绘文字落在半个像素上会发虚。</summary>
    public static Vector2 Snap(Vector2 position) => new(MathF.Floor(position.X), MathF.Floor(position.Y));

    /// <summary>
    /// 纯函数：给定想要的字号与手头几套字体的原生字号，选出"不超过想要字号的最大一套"，并给出实际绘制字号。
    /// 选中的那套能原尺寸画就原尺寸画（清晰）；连最小的一套都比想要的大时，才把它缩到想要的字号。
    /// 没有的字体传 0。返回 0 = 正文字体，1 = 小字，2 = 极小字。
    /// </summary>
    public static int PickFont(float wanted, float bodySize, float smallSize, float tinySize, out float drawSize)
    {
        const float Tolerance = 0.5f;
        if (wanted >= bodySize - Tolerance)
        {
            drawSize = bodySize;
            return 0;
        }

        if (smallSize > 0f && wanted >= smallSize - Tolerance)
        {
            drawSize = smallSize;
            return 1;
        }

        if (tinySize > 0f)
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
    {
        if (string.IsNullOrEmpty(text))
            return new Vector2(0f, fontSize);

        var font = Resolve(text, fontSize, out var drawSize, out var isBody);
        if (isBody)
            return ImGui.CalcTextSize(text) * (drawSize / MathF.Max(1f, ImGui.GetFontSize()));

        using var pushed = ImRaii.PushFont(font);
        var native = ImGui.CalcTextSize(text);
        var nativeSize = MathF.Max(1f, ImGui.GetFontSize());
        return native * (drawSize / nativeSize);
    }

    /// <summary>按指定字号在绘制列表上画文字；坐标取整到像素。</summary>
    public static void Draw(ImDrawListPtr drawList, Vector2 position, uint color, string text, float fontSize)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var font = Resolve(text, fontSize, out var drawSize, out _);
        drawList.AddText(font, drawSize, Snap(position), color, text);
    }

    /// <summary>按指定字号、在 <paramref name="wrapWidth"/> 宽度内自动换行后测量文字尺寸（与 <see cref="DrawWrapped"/> 同一套选字规则）。</summary>
    public static Vector2 MeasureWrapped(string text, float fontSize, float wrapWidth)
    {
        if (string.IsNullOrEmpty(text))
            return new Vector2(0f, fontSize);

        var font = Resolve(text, fontSize, out var drawSize, out var isBody);
        using var pushed = ImRaii.PushFont(font, !isBody);
        var nativeSize = MathF.Max(1f, ImGui.GetFontSize());
        var ratio = drawSize / nativeSize;
        var native = ImGui.CalcTextSize(text, false, MathF.Max(1f, wrapWidth) / ratio);
        return native * ratio;
    }

    /// <summary>按指定字号画一段自动换行的文字；坐标取整到像素。行数由调用方用裁剪矩形限制。</summary>
    public static void DrawWrapped(ImDrawListPtr drawList, Vector2 position, uint color, string text, float fontSize, float wrapWidth)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var font = Resolve(text, fontSize, out var drawSize, out _);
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

    private static ImFontPtr Resolve(string text, float fontSize, out float drawSize, out bool isBody)
    {
        Refresh();
        var bodySize = ImGui.GetFontSize();
        var smallSize = _hasSmall ? _small.FontSize : 0f;
        // 极小字那套只烘焙了英文与数字，含别的字符时不能用。
        var tinySize = _hasTiny && IsAscii(text) ? _tiny.FontSize : 0f;
        var pick = PickFont(fontSize, bodySize, smallSize, tinySize, out drawSize);
        isBody = pick == 0;
        return pick switch
        {
            1 => _small,
            2 => _tiny,
            _ => ImGui.GetFont(),
        };
    }

    private static ImFontPtr ResolveScaled(ReadOnlySpan<char> text, float fontSize, out float drawSize, out bool isBody)
    {
        Refresh();
        var bodySize = ImGui.GetFontSize();
        var smallSize = _hasSmall ? _small.FontSize : 0f;
        var tinySize = _hasTiny && IsAscii(text) ? _tiny.FontSize : 0f;
        var titleSize = _hasTitle ? _title.FontSize : 0f;
        var pick = PickScaledFont(fontSize, bodySize, smallSize, tinySize, titleSize, out drawSize);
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
        var font = _hasTitle ? _title : ImGui.GetFont();
        var size = _hasTitle ? _title.FontSize : TitleSize;
        drawList.AddText(font, size, Snap(position), color, text);
    }

    /// <summary>测量页面主标题尺寸（与 <see cref="DrawTitle"/> 一致）。</summary>
    public static Vector2 MeasureTitle(string text)
    {
        if (string.IsNullOrEmpty(text))
            return new Vector2(0f, TitleSize);

        Refresh();
        if (_hasTitle)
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
        var font = _hasTitle ? _title : ImGui.GetFont();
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
        _hasSmall = TryGet(_smallHandle, out _small);
        _hasTiny = TryGet(_tinyHandle, out _tiny);
        _hasTitle = TryGetLarger(_titleHandle, out _title);
    }

    private static bool TryGetLarger(IFontHandle? handle, out ImFontPtr font)
    {
        font = default;
        if (handle is null || !handle.Available)
            return false;

        var body = ImGui.GetFont();
        using (handle.Push())
            font = ImGui.GetFont();
        return !font.IsNull && font.FontSize > body.FontSize + 0.5f;
    }

    // 字体图集是异步烘焙的：没烘焙好时 Available 为 false，这一帧退回缩小绘制，烘焙好的那一帧起自动换上。
    private static bool TryGet(IFontHandle? handle, out ImFontPtr font)
    {
        font = default;
        if (handle is null || !handle.Available)
            return false;

        var body = ImGui.GetFont();
        using (handle.Push())
            font = ImGui.GetFont();
        // 压栈失败时 Dalamud 会压入默认字体：拿到的和正文是同一套就当作没有。
        return !font.IsNull && font.FontSize > 0f && font.FontSize < body.FontSize - 0.5f;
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
