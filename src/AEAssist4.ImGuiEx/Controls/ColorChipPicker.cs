using System.Globalization;
using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 紧凑颜色选择器：展示圆角色块与短 Hex 文本，点击弹出带调色盘与预设色块的浮岛弹窗，替代冗长的三连 RGB 拖拽框。
/// </summary>
public static class ColorChipPicker
{
    private static readonly Vector3[] DefaultPresets =
    [
        new(0x8B / 255f, 0x9B / 255f, 0xFF / 255f),
        new(0x38 / 255f, 0xBD / 255f, 0xF8 / 255f),
        new(0x4A / 255f, 0xDE / 255f, 0x80 / 255f),
        new(0xFB / 255f, 0xBF / 255f, 0x24 / 255f),
        new(0xF8 / 255f, 0x71 / 255f, 0x71 / 255f),
        new(0xE8 / 255f, 0x79 / 255f, 0xF9 / 255f),
    ];

    /// <summary>纯函数：将 RGB 向量格式化为 <c>#RRGGBB</c>。</summary>
    public static string FormatHex(Vector3 color)
    {
        var r = Math.Clamp((int)MathF.Round(color.X * 255f), 0, 255);
        var g = Math.Clamp((int)MathF.Round(color.Y * 255f), 0, 255);
        var b = Math.Clamp((int)MathF.Round(color.Z * 255f), 0, 255);
        return string.Create(CultureInfo.InvariantCulture, $"#{r:X2}{g:X2}{b:X2}");
    }

    /// <summary>绘制紧凑颜色芯片并弹窗编辑 RGB 颜色；返回值变化与否。</summary>
    public static bool Draw(string id, ref Vector3 color, string? tooltip = null, bool showHex = true, IReadOnlyList<Vector3>? presets = null)
    {
        var rgba = new Vector4(color.X, color.Y, color.Z, 1f);
        var changed = DrawCore(id, ref rgba, allowAlpha: false, tooltip, showHex, presets);
        if (changed)
            color = new Vector3(rgba.X, rgba.Y, rgba.Z);
        return changed;
    }

    /// <summary>绘制紧凑颜色芯片并弹窗编辑 RGBA 颜色；返回值变化与否。</summary>
    public static bool Draw(string id, ref Vector4 color, bool allowAlpha = true, string? tooltip = null, bool showHex = true, IReadOnlyList<Vector3>? presets = null)
        => DrawCore(id, ref color, allowAlpha, tooltip, showHex, presets);

    /// <summary>计算颜色芯片按钮宽度（屏幕像素）。</summary>
    public static float MeasureWidth(bool showHex = true)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var swatch = 16f * scale;
        var padX = 8f * scale;
        if (!showHex)
            return swatch + padX * 2f;

        var hexW = ImGui.CalcTextSize("#8B9BFF").X;
        return swatch + 6f * scale + hexW + padX * 2f;
    }

    private static bool DrawCore(string id, ref Vector4 color, bool allowAlpha, string? tooltip, bool showHex, IReadOnlyList<Vector3>? presets)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var height = ImGui.GetFrameHeight();
        var width = MeasureWidth(showHex);
        var chipSize = new Vector2(width, height);

        var clicked = ImGui.InvisibleButton(id, chipSize);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = ImGui.IsItemHovered();
        var itemId = ImGui.GetID(id);
        var hover = UiAnim.Toggle(itemId, hovered);
        if (hovered)
            UiMouse.Hand();

        var drawList = ImGui.GetWindowDrawList();
        var bg = UiColors.Mix(UiColors.IslandTile, UiColors.IslandTileHovered, hover);
        var border = UiColors.Mix(UiColors.IslandBorder, UiColors.Accent(), hover * 0.65f);
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(bg), 8f * scale);
        drawList.AddRect(min, max, ImGui.GetColorU32(border), 8f * scale, ImDrawFlags.None, MathF.Max(1f, scale));

        var swatchSide = 16f * scale;
        var swatchMin = new Vector2(min.X + 8f * scale, min.Y + (height - swatchSide) * 0.5f);
        var swatchMax = swatchMin + new Vector2(swatchSide, swatchSide);
        drawList.AddRectFilled(swatchMin, swatchMax, ImGui.GetColorU32(color with { W = 1f }), 5f * scale);
        drawList.AddRect(swatchMin, swatchMax, ImGui.GetColorU32(UiColors.IslandBorder), 5f * scale, ImDrawFlags.None, MathF.Max(1f, scale));

        Span<char> hexBuf = stackalloc char[7];
        if (showHex)
        {
            FormatHexTo(new Vector3(color.X, color.Y, color.Z), hexBuf);
            var textPos = new Vector2(swatchMax.X + 6f * scale, min.Y + (height - ImGui.GetTextLineHeight()) * 0.5f);
            UiFont.Text(drawList, textPos, ImGui.GetColorU32(UiColors.IslandText), hexBuf);
        }

        if (!string.IsNullOrEmpty(tooltip))
            UiTooltip.ForLast(tooltip);

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, id, valueText: FormatHex(new Vector3(color.X, color.Y, color.Z)));

        using var scopeId = ImRaii.PushId(id);
        if (clicked)
            ImGui.OpenPopup("##color-popup");

        var changed = false;
        if (ImGui.IsPopupOpen("##color-popup"))
        {
            using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(12f * scale, 12f * scale));
            using var rounding = ImRaii.PushStyle(ImGuiStyleVar.PopupRounding, 10f * scale);
            using var popup = ImRaii.Popup("##color-popup");
            if (popup)
            {
                var list = presets ?? DefaultPresets;
                for (var i = 0; i < list.Count; i++)
                {
                    if (i > 0)
                        ImGui.SameLine(0f, 6f * scale);
                    var p = list[i];
                    var pBtnSize = new Vector2(22f * scale, 22f * scale);
                    using var pid = ImRaii.PushId(i);
                    var pClicked = ImGui.InvisibleButton("##preset", pBtnSize);
                    var pMin = ImGui.GetItemRectMin();
                    var pMax = ImGui.GetItemRectMax();
                    var pHov = ImGui.IsItemHovered();
                    if (pHov)
                        UiMouse.Hand();
                    drawList = ImGui.GetWindowDrawList();
                    drawList.AddRectFilled(pMin, pMax, ImGui.GetColorU32(new Vector4(p.X, p.Y, p.Z, 1f)), 6f * scale);
                    if (pHov)
                        drawList.AddRect(pMin, pMax, ImGui.GetColorU32(UiColors.TextPrimary), 6f * scale, ImDrawFlags.None, MathF.Max(1.5f, 1.5f * scale));
                    if (pClicked)
                    {
                        color = new Vector4(p.X, p.Y, p.Z, color.W);
                        changed = true;
                    }
                }

                UiLayout.Placeholder(new Vector2(1f, 6f * scale));
                ImGui.SetNextItemWidth(220f * scale);
                if (allowAlpha)
                {
                    if (ImGui.ColorPicker4("##picker", ref color, ImGuiColorEditFlags.AlphaBar | ImGuiColorEditFlags.DisplayHex | ImGuiColorEditFlags.NoSidePreview))
                        changed = true;
                }
                else
                {
                    var rgb = new Vector3(color.X, color.Y, color.Z);
                    if (ImGui.ColorPicker3("##picker", ref rgb, ImGuiColorEditFlags.DisplayHex | ImGuiColorEditFlags.NoSidePreview))
                    {
                        color = new Vector4(rgb.X, rgb.Y, rgb.Z, color.W);
                        changed = true;
                    }
                }
            }
        }

        return changed;
    }

    private static void FormatHexTo(Vector3 color, Span<char> destination)
    {
        const string HexDigits = "0123456789ABCDEF";
        var r = Math.Clamp((int)MathF.Round(color.X * 255f), 0, 255);
        var g = Math.Clamp((int)MathF.Round(color.Y * 255f), 0, 255);
        var b = Math.Clamp((int)MathF.Round(color.Z * 255f), 0, 255);
        destination[0] = '#';
        destination[1] = HexDigits[r >> 4];
        destination[2] = HexDigits[r & 0xF];
        destination[3] = HexDigits[g >> 4];
        destination[4] = HexDigits[g & 0xF];
        destination[5] = HexDigits[b >> 4];
        destination[6] = HexDigits[b & 0xF];
    }
}
