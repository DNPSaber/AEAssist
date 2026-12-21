using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>横幅提示的语义级别。</summary>
public enum UiBannerKind : byte
{
    /// <summary>信息提示。</summary>
    Info = 0,

    /// <summary>警告提示。</summary>
    Warning = 1,

    /// <summary>错误提示。</summary>
    Error = 2,
}

/// <summary>
/// 圆角提示横幅控件（带左侧强调竖条、半透明语义底色与自动换行文本）。
/// </summary>
public static class UiBanner
{
    /// <summary>获取指定提示级别对应的语义强调色。</summary>
    public static Vector4 AccentFor(UiBannerKind kind) => kind switch
    {
        UiBannerKind.Warning => UiColors.Warning,
        UiBannerKind.Error => UiColors.Error,
        _ => UiColors.Info,
    };

    /// <summary>绘制信息提示横幅。</summary>
    public static void Info(string text) => Draw(UiBannerKind.Info, text);

    /// <summary>绘制警告提示横幅。</summary>
    public static void Warning(string text) => Draw(UiBannerKind.Warning, text);

    /// <summary>绘制错误提示横幅。</summary>
    public static void Error(string text) => Draw(UiBannerKind.Error, text);

    /// <summary>绘制指定语义级别的圆角自动换行横幅。</summary>
    public static void Draw(UiBannerKind kind, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var padX = UiColors.SpaceMd * scale;
        var padY = UiColors.SpaceSm * scale;
        var barW = 3f * scale;
        var rounding = UiColors.RadiusSm * scale;
        var availW = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var textWrapW = MathF.Max(20f * scale, availW - barW - padX * 2f);
        var textSize = ImGui.CalcTextSize(text, false, textWrapW);
        var boxH = MathF.Max(ImGui.GetTextLineHeight(), textSize.Y) + padY * 2f;

        var min = ImGui.GetCursorScreenPos();
        var max = new Vector2(min.X + availW, min.Y + boxH);
        var accent = AccentFor(kind);
        var bg = accent with { W = 0.14f };
        var border = accent with { W = 0.40f };

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(bg), rounding);
        drawList.AddRect(min, max, ImGui.GetColorU32(border), rounding);
        drawList.AddRectFilled(min, new Vector2(min.X + barW, max.Y), ImGui.GetColorU32(accent), rounding, ImDrawFlags.RoundCornersLeft);

        // 先用 Dummy 占满矩形布局空间，再使用 DrawList 绘制换行文本，避免无 ItemSize 断言。
        ImGui.Dummy(new Vector2(availW, boxH));
        var visible = ImGui.IsItemVisible();
        var textPos = UiFont.Snap(new Vector2(min.X + barW + padX, min.Y + padY));
        drawList.AddText(ImGui.GetFont(), ImGui.GetFontSize(), textPos, ImGui.GetColorU32(UiColors.TextDefault()), text, textWrapW);

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordCustom(UiWidgetRole.Text, text, min, max, visible: visible, valueText: text, stripId: false);
    }
}
