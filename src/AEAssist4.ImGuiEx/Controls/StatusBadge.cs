using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 带颜色的胶囊状状态标签，颜色取自 <see cref="UiColors"/> 的语义色。
/// </summary>
public static class StatusBadge
{
    /// <summary>纯函数计算胶囊徽章尺寸。</summary>
    public static Vector2 ComputeChipSize(Vector2 textSize, float horizontalPadding, float verticalPadding)
        => new(MathF.Max(1f, textSize.X + MathF.Max(0f, horizontalPadding) * 2f),
            MathF.Max(1f, textSize.Y + MathF.Max(0f, verticalPadding) * 2f));

    /// <summary>绘制带半透明底色与细描边的胶囊状态徽章。</summary>
    public static void Draw(string text, Vector4 color)
        => Draw(text, color, id: null);

    /// <summary>绘制带半透明底色与细描边的胶囊状态徽章；动态文案可传入稳定 <paramref name="id"/> 避免淡入动画反复重启。</summary>
    public static void Draw(string text, Vector4 color, string? id)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var padX = UiColors.SpaceSm * scale;
        var padY = 2f * scale;
        var textSize = ImGui.CalcTextSize(text);
        var size = ComputeChipSize(textSize, padX, padY);
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;
        var rounding = size.Y * 0.5f;
        // 刚出现时淡入（徽标多半是"刚保存""刚出错"这类提示，突然蹦出来很生硬）。
        var shown = AEAssist4.ImGuiEx.Effects.UiAnim.Enter(ImGui.GetID(string.IsNullOrEmpty(id) ? text : id) ^ 0xBAD6E000u);
        using var fade = Dalamud.Interface.Utility.Raii.ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * MathF.Max(0.02f, shown));

        var fill = color with { W = 0.18f };
        var border = color with { W = 0.50f };
        var textColor = color with { W = 1f };

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(fill), rounding);
        drawList.AddRect(min, max, ImGui.GetColorU32(border), rounding);
        AEAssist4.ImGuiEx.Primitives.UiFont.Text(drawList, new Vector2(min.X + padX, min.Y + padY), ImGui.GetColorU32(textColor), text);

        ImGui.Dummy(size);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordCustom(UiWidgetRole.Badge, string.IsNullOrEmpty(id) ? text : AEAssist4.ImGuiEx.Automation.UiAutomationProbe.CombineRawId(text, id), min, max, visible: ImGui.IsItemVisible(), valueText: text, stripId: false);
    }

    /// <summary>成功状态徽章。</summary>
    public static void Success(string text) => Draw(text, UiColors.Success);

    /// <summary>警告状态徽章。</summary>
    public static void Warning(string text) => Draw(text, UiColors.Warning);

    /// <summary>错误状态徽章。</summary>
    public static void Error(string text) => Draw(text, UiColors.Error);

    /// <summary>信息状态徽章。</summary>
    public static void Info(string text) => Draw(text, UiColors.Info);
}
