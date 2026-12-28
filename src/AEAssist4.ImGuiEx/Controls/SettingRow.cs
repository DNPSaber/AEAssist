using System.Numerics;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 双栏设置行：左侧标题与徽章，右侧控件，说明在下方整行折行。
/// </summary>
public static class SettingRow
{
    /// <summary>默认滑块逻辑宽度。</summary>
    public const float DefaultSliderWidth = 180f;

    /// <summary>默认下拉框逻辑宽度。</summary>
    public const float DefaultComboWidth = 210f;

    private const float RowPadY = 5f;
    private const float ResetButtonSide = 24f;
    private const float ModifiedBarWidth = 2.5f;

    /// <summary>绘制开关行（右侧 <see cref="IslandSwitch"/>）。返回是否发生变化。</summary>
    public static bool Toggle(
        string id,
        string label,
        bool value,
        out bool nextValue,
        string? description = null,
        Vector4? accentColor = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        string? badge = null,
        Vector4? badgeColor = null,
        bool enabled = true)
    {
        var accent = accentColor ?? UiColors.Accent();
        var toggled = false;
        var current = value;

        DrawLayout(id, label, description, modified, onReset, resetTooltip, badge, badgeColor,
            rightWidthLogical: IslandSwitch.Width,
            drawRight: () =>
            {
                var swY = ImGui.GetCursorPosY() + MathF.Max(0f, (ImGui.GetFrameHeight() - IslandSwitch.Height * ImGuiHelpers.GlobalScale) * 0.5f);
                ImGui.SetCursorPosY(swY);
                if (IslandSwitch.Draw($"##sr-sw-{id}", label, current, accent, enabled))
                    toggled = true;
            });

        nextValue = toggled ? !value : value;
        return toggled;
    }

    /// <summary>绘制浮点滑块行（右侧统一宽度 <c>SliderFloat</c>）。</summary>
    public static bool SliderFloat(
        string id,
        string label,
        ref float value,
        float min,
        float max,
        string format = "%.2f",
        float widthLogical = DefaultSliderWidth,
        string? description = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        bool enabled = true)
        => SliderFloat(id, label, ref value, min, max, out _, format, widthLogical, description, modified, onReset, resetTooltip, enabled);

    /// <summary>返回本帧值是否变化，并单独报告滑块是否在编辑后失去激活状态。</summary>
    public static bool SliderFloat(
        string id,
        string label,
        ref float value,
        float min,
        float max,
        out bool deactivatedAfterEdit,
        string format = "%.2f",
        float widthLogical = DefaultSliderWidth,
        string? description = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        bool enabled = true)
    {
        var changed = false;
        var edited = false;
        var current = value;
        DrawLayout(id, label, description, modified, onReset, resetTooltip, badge: null, badgeColor: null,
            rightWidthLogical: widthLogical,
            drawRight: () =>
            {
                using (UiLayout.Disabled(!enabled))
                {
                    changed = UiInput.SliderFloat($"##sr-sf-{id}", ref current, min, max, format);
                    edited = ImGui.IsItemDeactivatedAfterEdit();
                }
            },
            fitItemWidth: true);
        deactivatedAfterEdit = edited;
        if (changed)
            value = current;
        return changed;
    }

    /// <summary>绘制整数滑块行（右侧统一宽度 <c>SliderInt</c>）。</summary>
    public static bool SliderInt(
        string id,
        string label,
        ref int value,
        int min,
        int max,
        string format = "%d",
        float widthLogical = DefaultSliderWidth,
        string? description = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        bool enabled = true)
        => SliderInt(id, label, ref value, min, max, out _, format, widthLogical, description, modified, onReset, resetTooltip, enabled);

    /// <summary>返回本帧值是否变化，并单独报告滑块是否在编辑后失去激活状态。</summary>
    public static bool SliderInt(
        string id,
        string label,
        ref int value,
        int min,
        int max,
        out bool deactivatedAfterEdit,
        string format = "%d",
        float widthLogical = DefaultSliderWidth,
        string? description = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        bool enabled = true)
    {
        var changed = false;
        var edited = false;
        var current = value;
        DrawLayout(id, label, description, modified, onReset, resetTooltip, badge: null, badgeColor: null,
            rightWidthLogical: widthLogical,
            drawRight: () =>
            {
                using (UiLayout.Disabled(!enabled))
                {
                    changed = UiInput.SliderInt($"##sr-si-{id}", ref current, min, max);
                    edited = ImGui.IsItemDeactivatedAfterEdit();
                }
            },
            fitItemWidth: true);
        deactivatedAfterEdit = edited;
        if (changed)
            value = current;
        return changed;
    }

    /// <summary>绘制下拉框行（右侧统一宽度 <c>UiSelect.Combo</c>）。</summary>
    public static void Combo(
        string id,
        string label,
        string preview,
        Action drawOptions,
        float widthLogical = DefaultComboWidth,
        string? description = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        bool enabled = true)
    {
        DrawLayout(id, label, description, modified, onReset, resetTooltip, badge: null, badgeColor: null,
            rightWidthLogical: widthLogical,
            drawRight: () =>
            {
                using (UiLayout.Disabled(!enabled))
                    UiSelect.Combo($"##sr-cb-{id}", preview, drawOptions);
            },
            fitItemWidth: true);
    }

    /// <summary>绘制 RGB 颜色选择行（右侧紧凑 <see cref="ColorChipPicker"/>）。</summary>
    public static bool Color(
        string id,
        string label,
        ref Vector3 color,
        string? description = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        bool enabled = true)
    {
        var changed = false;
        var current = color;
        var chipW = ColorChipPicker.MeasureWidth() / MathF.Max(0.5f, ImGuiHelpers.GlobalScale);
        DrawLayout(id, label, description, modified, onReset, resetTooltip, badge: null, badgeColor: null,
            rightWidthLogical: chipW,
            drawRight: () =>
            {
                using (UiLayout.Disabled(!enabled))
                {
                    if (ColorChipPicker.Draw($"##sr-cl-{id}", ref current))
                        changed = true;
                }
            });
        if (changed)
            color = current;
        return changed;
    }

    /// <summary>纯函数：计算设置行右侧控件槽位的实际屏幕宽度（按可用宽度的 58% 上限与逻辑目标宽度的较小值）。</summary>
    public static float ComputeRightColumnWidth(float availableWidth, float rightWidthLogical, float scale)
    {
        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var availW = MathF.Max(120f * safeScale, float.IsFinite(availableWidth) ? availableWidth : 0f);
        var desired = MathF.Max(24f, float.IsFinite(rightWidthLogical) ? rightWidthLogical : 24f) * safeScale;
        return MathF.Min(availW * 0.58f, desired);
    }

    /// <summary>绘制自定义右侧控件行。</summary>
    public static void Custom(
        string id,
        string label,
        float rightWidthLogical,
        Action drawRight,
        string? description = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        string? badge = null,
        Vector4? badgeColor = null)
        => DrawLayout(id, label, description, modified, onReset, resetTooltip, badge, badgeColor, rightWidthLogical, drawRight);

    /// <summary>绘制自定义右侧控件行，并向回调传入按当前可用宽度钳制后的右侧槽位屏幕宽度。</summary>
    public static void Custom(
        string id,
        string label,
        float rightWidthLogical,
        Action<float> drawRight,
        string? description = null,
        bool modified = false,
        Action? onReset = null,
        string? resetTooltip = null,
        string? badge = null,
        Vector4? badgeColor = null)
        => DrawLayout(id, label, description, modified, onReset, resetTooltip, badge, badgeColor, rightWidthLogical, drawRight: null, drawRightWithWidth: drawRight);

    private static void DrawLayout(
        string id,
        string label,
        string? description,
        bool modified,
        Action? onReset,
        string? resetTooltip,
        string? badge,
        Vector4? badgeColor,
        float rightWidthLogical,
        Action? drawRight,
        bool fitItemWidth = false,
        Action<float>? drawRightWithWidth = null)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var startScreen = ImGui.GetCursorScreenPos();
        var startX = ImGui.GetCursorPosX();
        var availW = MathF.Max(120f * scale, ImGui.GetContentRegionAvail().X);
        var hasReset = onReset is not null;
        var rightW = ComputeRightColumnWidth(availW, rightWidthLogical, scale);
        var leftInset = modified ? 9f * scale : 0f;

        using var scopeId = ImRaii.PushId(id);

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + RowPadY * scale);
        var rowTopY = ImGui.GetCursorPosY();
        var rowTopScreenY = ImGui.GetCursorScreenPos().Y;

        ImGui.SetCursorPosX(startX + leftInset);
        using (ImRaii.Group())
        {
            ImGui.AlignTextToFramePadding();
            UiText.Label(label);
            if (!string.IsNullOrEmpty(badge))
            {
                ImGui.SameLine(0f, 6f * scale);
                StatusBadge.Draw(badge, badgeColor ?? UiColors.Info);
            }
        }

        var leftBottomY = ImGui.GetItemRectMax().Y;

        // 右侧重置按钮（可选）与主控件，右对齐于当前可用宽度。
        var rightStartX = startX + availW - rightW;
        if (hasReset)
        {
            var resetX = rightStartX - (ResetButtonSide + 6f) * scale;
            ImGui.SetCursorPos(new Vector2(resetX, rowTopY));
            if (IslandButton.Icon($"##sr-rst-{id}", IslandGlyph.Reset, filled: false, resetTooltip ?? string.Empty))
                onReset?.Invoke();
            if (!string.IsNullOrEmpty(resetTooltip))
                UiTooltip.ForLast(resetTooltip);
        }

        ImGui.SetCursorPos(new Vector2(rightStartX, rowTopY));
        using (ImRaii.Group())
        {
            if (fitItemWidth)
                ImGui.SetNextItemWidth(rightW);
            if (drawRightWithWidth is not null)
                drawRightWithWidth(rightW);
            else
                drawRight?.Invoke();
        }

        var rightBottomY = ImGui.GetItemRectMax().Y;
        var rowBottomScreenY = MathF.Max(leftBottomY, rightBottomY);

        if (!string.IsNullOrWhiteSpace(description))
        {
            var descPos = new Vector2(startScreen.X + leftInset, rowBottomScreenY);
            var descColor = ImGui.GetColorU32(modified ? UiColors.Mix(UiColors.Accent(), UiColors.TextPrimary, 0.35f) : UiColors.IslandGrip);
            var width = availW - leftInset;
            var fontSize = UiFont.CaptionSize;
            var height = UiFont.MeasureWrapped(description, fontSize, width).Y;
            UiFont.DrawWrapped(ImGui.GetWindowDrawList(), descPos, descColor, description, fontSize, width);
            ImGui.SetCursorScreenPos(descPos);
            ImGui.Dummy(new Vector2(width, height));
            rowBottomScreenY = ImGui.GetItemRectMax().Y;
        }

        if (modified)
        {
            var drawList = ImGui.GetWindowDrawList();
            drawList.AddRectFilled(
                new Vector2(startScreen.X, rowTopScreenY + 2f * scale),
                new Vector2(startScreen.X + ModifiedBarWidth * scale, rowBottomScreenY - 2f * scale),
                ImGui.GetColorU32(UiColors.Accent()),
                ModifiedBarWidth * 0.5f * scale);
        }

        ImGui.SetCursorScreenPos(new Vector2(startScreen.X, rowBottomScreenY + RowPadY * scale));
    }
}
