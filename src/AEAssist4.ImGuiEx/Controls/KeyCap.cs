using System.Numerics;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 按说明文字字号绘制键位牌并预留布局空间。
/// </summary>
public static class KeyCap
{
    /// <summary>牌面默认文字色（保留给覆盖在图标上的热键角标调用点）。</summary>
    public static readonly Vector4 Ink = UiColors.TextPrimary;

    /// <summary>画一枚键位牌并推进光标。</summary>
    public static void Draw(string text, Vector4? ink = null)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var min = ImGui.GetCursorScreenPos();
        var metrics = Measure(text);
        PaintCore(min, text, metrics, ink);
        ImGui.Dummy(metrics.Size);
    }

    private static Metrics Measure(string text)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var padX = 5f * scale;
        var padY = 2f * scale;
        var fontSize = UiFont.CaptionSize;
        var measured = UiFont.Measure(text, fontSize);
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
        UiFont.Draw(
            drawList,
            new Vector2(min.X + (metrics.Size.X - metrics.TextWidth) * 0.5f, min.Y + metrics.PadY),
            ImGui.GetColorU32(ink ?? UiColors.KeyCapInk()),
            text,
            metrics.FontSize);
    }

    // 单次测量的布局度量缓存。
    private readonly record struct Metrics(Vector2 Size, float PadY, float FontSize, float TextWidth);
}
