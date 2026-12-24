using System.Numerics;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 键位角标控件：将热键缩写绘制为圆角小牌并参与布局占位；超宽时缩小字号而不截断键位文本。
/// </summary>
public static class KeyCap
{
    /// <summary>牌面默认文字色（保留给覆盖在图标上的热键角标调用点）。</summary>
    public static readonly Vector4 Ink = UiColors.TextPrimary;

    /// <summary>字号相对行高的比例（比正文小一号，压在图标上才不抢图标）。</summary>
    private const float FontScale = 0.85f;

    /// <summary>字号最多缩到正文的多少（再小就认不出了，宁可溢出）。</summary>
    private const float MinimumFontScale = 0.55f;

    /// <summary>画一枚键位牌并推进光标。</summary>
    public static void Draw(string text, Vector4? ink = null)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var min = ImGui.GetCursorScreenPos();
        var metrics = Measure(text, maxWidth: 0f);
        PaintCore(min, text, metrics, ink);
        ImGui.Dummy(metrics.Size);
    }

    // 仅在需要按 maxWidth 缩放字号时调用一次 CalcTextSize；默认无上限路径只调一次 UiFont.Measure。
    private static Metrics Measure(string text, float maxWidth)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var padX = 5f * scale;
        var padY = 2f * scale;
        var fontScale = maxWidth > 0f ? FittingFontScale(ImGui.CalcTextSize(text).X, maxWidth, padX) : FontScale;
        // 字号交给 UiFont 选：有单独烘焙的小字号字体就按原尺寸画（清晰），而不是把正文字体缩小。
        var fontSize = ImGui.GetTextLineHeight() * fontScale;
        var measured = AEAssist4.ImGuiEx.Primitives.UiFont.Measure(text, fontSize);
        var size = new Vector2(MathF.Ceiling(measured.X + padX * 2f), MathF.Ceiling(measured.Y + padY * 2f));
        return new Metrics(size, padY, fontSize, measured.X);
    }

    private static void PaintCore(Vector2 min, string text, in Metrics metrics, Vector4? ink)
    {
        var drawList = ImGui.GetWindowDrawList();
        var rounding = metrics.Size.Y * 0.28f;

        drawList.AddRectFilled(min, min + metrics.Size, ImGui.GetColorU32(UiColors.KeyCapFace()), rounding);
        drawList.AddRect(min, min + metrics.Size, ImGui.GetColorU32(UiColors.KeyCapEdge()), rounding);
        // 字在牌子里居中：`AddText` 收的是字形左上角，所以两边的余量都要减掉。
        AEAssist4.ImGuiEx.Primitives.UiFont.Draw(
            drawList,
            new Vector2(min.X + (metrics.Size.X - metrics.TextWidth) * 0.5f, min.Y + metrics.PadY),
            ImGui.GetColorU32(ink ?? UiColors.KeyCapInk()),
            text,
            metrics.FontSize);
    }

    // 按可用宽度收紧字号（不截断键位，避免误导绑定键）。
    private static float FittingFontScale(float rawTextWidth, float maxWidth, float padX)
    {
        if (maxWidth <= 0f)
            return FontScale;

        var natural = rawTextWidth * FontScale + padX * 2f;
        if (natural <= maxWidth)
            return FontScale;

        var fitted = (maxWidth - padX * 2f) / MathF.Max(1f, rawTextWidth);
        return Math.Clamp(fitted, MinimumFontScale, FontScale);
    }

    // 单次测量的布局度量缓存。
    private readonly record struct Metrics(Vector2 Size, float PadY, float FontSize, float TextWidth);
}
