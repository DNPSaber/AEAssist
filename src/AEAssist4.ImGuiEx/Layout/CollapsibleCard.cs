using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>
/// RSR 风格的可折叠分类卡片：标题栏包含染色圆角图标徽章、分类标题、可选右侧摘要与旋转箭头；
/// 点击整行标题栏展开或收起内容区。背景与描边在内容前发射并在内容结束后原位修正底边顶点 Y，
/// 无需拆分绘制通道，可在 <c>IslandPanel</c> 内与任意嵌套层级下安全绘制且无一帧高度滞后。
/// </summary>
public static class CollapsibleCard
{
    private const uint ExpandSalt = 0x9E3779B9u;
    private const float EnterSlideLogical = 8f;
    private const float HeaderMinHeightLogical = 44f;
    private const float HeaderVerticalPadLogical = 20f;
    private const float HeaderPadXLogical = 14f;
    private const float IconBadgeSideLogical = 26f;
    private const float IconBadgeRadiusLogical = 7f;
    private const float TitleGapLogical = 10f;
    private const float ChevronHalfLogical = 4f;
    private const float BodyPadXLogical = 14f;
    private const float BodyPadTopLogical = 10f;
    private const float BodyPadBottomLogical = 12f;
    private const float CardGapLogical = 8f;

    /// <summary>纯函数：校验折叠卡片的稳定标识；为空或仅空白时抛出异常。</summary>
    public static string ValidateId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidOperationException("CollapsibleCard needs a non-empty id.");
        return id;
    }

    /// <summary>纯函数：计算标题栏高度（屏幕像素），不低于最小点击高度且随字体缩放。</summary>
    public static float ComputeHeaderHeight(float textHeight, float scale)
        => MathF.Max(HeaderMinHeightLogical * scale, textHeight + HeaderVerticalPadLogical * scale);

    /// <summary>纯函数：按展开进度 <paramref name="expandProgress"/>（0..1）计算右侧箭头旋转角（0 = 朝右，PI/2 = 朝下）。</summary>
    public static float ComputeChevronAngle(float expandProgress)
        => Math.Clamp(expandProgress, 0f, 1f) * (MathF.PI * 0.5f);

    /// <summary>
    /// 绘制一张可折叠分类卡片，返回本帧是否被点击切换展开态。
    /// 当提供 <paramref name="iconTexture"/> 时在圆角徽章内绘制该纹理（可选 UV 切片 <paramref name="iconUv0"/>/<paramref name="iconUv1"/>，默认整图），否则回退到矢量 <paramref name="icon"/>。
    /// </summary>
    public static bool Draw(
        string id,
        string label,
        IslandGlyph icon,
        Vector4 iconColor,
        ref bool expanded,
        Action contentsAction,
        string? summary = null,
        ImTextureID? iconTexture = null,
        Vector2? iconUv0 = null,
        Vector2? iconUv1 = null)
    {
        ValidateId(id);

        var scale = ImGuiHelpers.GlobalScale;
        var visible = UiText.VisibleSpan(label);
        var textSize = ImGui.CalcTextSize(visible);
        var headerH = ComputeHeaderHeight(textSize.Y, scale);
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var itemId = ImGui.GetID(id);

        var enter = UiAnim.EaseOutCubic(UiAnim.Enter(itemId));
        var slide = MathF.Floor((1f - enter) * EnterSlideLogical * scale);
        var pushedEnterFade = enter < 1f;
        if (pushedEnterFade)
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * MathF.Max(0.02f, enter));
        try
        {

        var start = ImGui.GetCursorScreenPos() + new Vector2(0f, slide);
        ImGui.SetCursorScreenPos(start);

        var drawList = ImGui.GetWindowDrawList();
        var headerMax = start + new Vector2(width, headerH);
        var cardEnd = headerMax;

        // 先按上一帧悬停进度在标题/内容之前发射卡片底与边框（避免在 IslandPanel 或嵌套场景下遮挡内容或破坏通道拆分）。
        var prevHover = UiAnim.Peek(itemId);
        var bgVtxStart = drawList.IsNull ? 0 : drawList.VtxBuffer.Size;
        DrawCardFrameBody(drawList, start, headerMax, scale, expanded, prevHover);
        var bgVtxEnd = drawList.IsNull ? 0 : drawList.VtxBuffer.Size;

        if (expanded && prevHover > 0f)
            DrawCardHeaderHover(drawList, start, headerMax, scale, prevHover);

        var pressed = ImGui.InvisibleButton(id, new Vector2(width, headerH));
        var hovered = ImGui.IsItemHovered();
        var itemVisible = ImGui.IsItemVisible();
        if (hovered)
            UiMouse.Hand();
        if (pressed)
        {
            expanded = !expanded;
            UiAnim.Kick(itemId);
        }

        var hover = UiAnim.Toggle(itemId, hovered, UiAnim.HoverSeconds);
        var expandT = UiAnim.Toggle(itemId ^ ExpandSalt, expanded, UiAnim.StateSeconds);
        var bounce = UiAnim.Bounce(itemId);

        var padX = HeaderPadXLogical * scale;
        var centerY = start.Y + headerH * 0.5f;
        var badgeSide = MathF.Floor(IconBadgeSideLogical * scale);
        var badgeMin = new Vector2(start.X + padX, MathF.Floor(centerY - badgeSide * 0.5f));
        var badgeMax = badgeMin + new Vector2(badgeSide, badgeSide);
        var badgeRounding = IconBadgeRadiusLogical * scale;
        var tint = iconColor with { W = 1f };
        var badgeFill = UiColors.Mix(UiColors.IslandTile, tint, 0.22f + 0.10f * hover);
        var badgeBorder = UiColors.Mix(UiColors.IslandLine, tint, 0.45f + 0.25f * hover);
        drawList.AddRectFilled(badgeMin, badgeMax, ImGui.GetColorU32(badgeFill), badgeRounding);
        if (iconTexture is { } tex)
        {
            drawList.AddImageRounded(
                tex,
                badgeMin,
                badgeMax,
                iconUv0 ?? Vector2.Zero,
                iconUv1 ?? Vector2.One,
                ImGui.GetColorU32(Vector4.One),
                badgeRounding);
            drawList.AddRect(badgeMin, badgeMax, ImGui.GetColorU32(badgeBorder), badgeRounding, ImDrawFlags.None, MathF.Max(1f, scale));
        }
        else
        {
            drawList.AddRect(badgeMin, badgeMax, ImGui.GetColorU32(badgeBorder), badgeRounding, ImDrawFlags.None, MathF.Max(1f, scale));
            IslandButton.DrawGlyph(
                drawList,
                icon,
                (badgeMin + badgeMax) * 0.5f,
                scale * (0.90f + 0.08f * bounce),
                ImGui.GetColorU32(tint));
        }

        var chevronCenter = new Vector2(headerMax.X - padX - ChevronHalfLogical * scale, centerY);
        var chevronClearance = padX + ChevronHalfLogical * 2f * scale + 10f * scale;
        var titleX = badgeMax.X + TitleGapLogical * scale;
        var titleRightLimit = headerMax.X - chevronClearance;

        var summaryWidth = 0f;
        var smallSize = UiFont.SmallSize;
        var summarySize = Vector2.Zero;
        if (!string.IsNullOrEmpty(summary))
        {
            summarySize = UiFont.Measure(summary, smallSize);
            var minTitleBudget = MathF.Min(textSize.X, 80f * scale);
            if (titleX + minTitleBudget + 12f * scale + summarySize.X <= titleRightLimit)
                summaryWidth = summarySize.X + 12f * scale;
        }

        var titleClipMaxX = MathF.Max(titleX + 1f, titleRightLimit - summaryWidth);
        var titlePos = new Vector2(MathF.Floor(titleX), MathF.Floor(centerY - textSize.Y * 0.5f));
        var titleColor = UiColors.Mix(UiColors.IslandText, UiColors.Accent(), expanded ? 0.14f : 0.10f * hover);
        using (new ClipRectScope(drawList, new Vector2(titleX, start.Y), new Vector2(titleClipMaxX, headerMax.Y)))
        {
            UiFont.Text(drawList, titlePos, ImGui.GetColorU32(titleColor), visible);
        }

        if (summaryWidth > 0f && !string.IsNullOrEmpty(summary))
        {
            var summaryPos = new Vector2(
                MathF.Floor(titleRightLimit - summarySize.X),
                MathF.Floor(centerY - summarySize.Y * 0.5f));
            UiFont.Draw(drawList, summaryPos, ImGui.GetColorU32(UiColors.TextMuted()), summary, smallSize);
        }

        DrawRotatedChevron(
            drawList,
            chevronCenter,
            ChevronHalfLogical * scale,
            ComputeChevronAngle(expandT),
            ImGui.GetColorU32(UiColors.Mix(UiColors.IslandGrip, UiColors.IslandText, MathF.Max(hover, expanded ? 0.6f : 0f))),
            MathF.Max(1.5f, 1.6f * scale));

        var probeRawLabel = UiAutomationProbe.Enabled ? UiAutomationProbe.CombineRawId(label, id) : string.Empty;
        if (UiAutomationProbe.Enabled)
        {
            UiAutomationProbe.RecordCustom(
                UiWidgetRole.TreeNode,
                probeRawLabel,
                start,
                headerMax,
                imguiId: itemId,
                hovered: hovered,
                visible: itemVisible,
                isChecked: expanded,
                valueText: label);
        }

        if (expanded)
        {
            var bodyPadX = BodyPadXLogical * scale;
            var bodyPadTop = BodyPadTopLogical * scale;
            var bodyPadBottom = BodyPadBottomLogical * scale;
            drawList.AddLine(
                new Vector2(start.X + bodyPadX, headerMax.Y),
                new Vector2(headerMax.X - bodyPadX, headerMax.Y),
                ImGui.GetColorU32(UiColors.IslandBorder));

            var bodyTop = headerMax.Y + bodyPadTop;
            ImGui.SetCursorScreenPos(new Vector2(start.X + bodyPadX, bodyTop));
            var pushedExpandFade = expandT < 1f;
            if (pushedExpandFade)
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * MathF.Max(0.05f, expandT));
            try
            {
                using (ImRaii.TextWrapPos(start.X + width - bodyPadX))
                using (ImRaii.Group())
                {
                    contentsAction();
                }
            }
            finally
            {
                if (pushedExpandFade)
                    ImGui.PopStyleVar();
            }

            var bodyBottom = MathF.Max(bodyTop + ImGui.GetTextLineHeight(), ImGui.GetItemRectMax().Y);
            cardEnd = new Vector2(headerMax.X, bodyBottom + bodyPadBottom);
        }

        // 同帧将预发射背景与边框的下边缘顶点拉伸至真实 cardEnd.Y，无遮挡且支持任意嵌套。
        var deltaY = cardEnd.Y - headerMax.Y;
        if (deltaY != 0f)
            StretchBottomVertices(drawList, bgVtxStart, bgVtxEnd, start.Y + headerH * 0.5f, deltaY);

        ImGui.SetCursorScreenPos(new Vector2(start.X, cardEnd.Y - slide));
        ImGui.Dummy(new Vector2(width, MathF.Max(0f, CardGapLogical * scale - ImGui.GetStyle().ItemSpacing.Y)));

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordCustom(UiWidgetRole.Card, probeRawLabel, start, cardEnd, valueText: label);

        return pressed;
        }
        finally
        {
            if (pushedEnterFade)
                ImGui.PopStyleVar();
        }
    }

    private static void DrawCardFrameBody(
        ImDrawListPtr drawList,
        Vector2 start,
        Vector2 headerMax,
        float scale,
        bool expanded,
        float hover)
    {
        var rounding = MathF.Min(UiColors.RadiusMd * scale, MathF.Max(0f, (headerMax.Y - start.Y) * 0.5f - 1f));
        var baseBg = UiColors.SurfaceCard();
        var cardBg = expanded
            ? baseBg
            : UiColors.Mix(baseBg, UiColors.IslandTileHovered, 0.35f * hover);
        cardBg = cardBg with { W = UiGlass.SurfaceAlpha(cardBg.W, UiGlass.CardSurfaceAlpha) };
        drawList.AddRectFilled(start, headerMax, ImGui.GetColorU32(cardBg), rounding);

        var borderMix = MathF.Max(hover * 0.55f, expanded ? 0.30f : 0f);
        var border = UiColors.Mix(UiColors.IslandBorder, UiColors.Accent(), borderMix);
        drawList.AddRect(start, headerMax, ImGui.GetColorU32(border), rounding, ImDrawFlags.None, MathF.Max(1f, scale));
    }

    private static void DrawCardHeaderHover(
        ImDrawListPtr drawList,
        Vector2 start,
        Vector2 headerMax,
        float scale,
        float hover)
    {
        var rounding = MathF.Min(UiColors.RadiusMd * scale, MathF.Max(0f, (headerMax.Y - start.Y) * 0.5f - 1f));
        var headerHover = UiColors.IslandTileHovered with
        {
            W = UiGlass.SurfaceAlpha(0.28f * hover, UiGlass.CardSurfaceAlpha),
        };
        drawList.AddRectFilled(start, headerMax, ImGui.GetColorU32(headerHover), rounding, ImDrawFlags.RoundCornersTop);
    }

    private static unsafe void StretchBottomVertices(
        ImDrawListPtr drawList,
        int vtxStart,
        int vtxEnd,
        float splitY,
        float deltaY)
    {
        if (drawList.IsNull || vtxStart < 0 || vtxEnd <= vtxStart)
            return;
        var count = drawList.VtxBuffer.Size;
        var data = drawList.VtxBuffer.Data;
        if (data == null || vtxEnd > count)
            return;

        for (var i = vtxStart; i < vtxEnd; i++)
        {
            if (data[i].Pos.Y > splitY)
                data[i].Pos.Y += deltaY;
        }
    }

    private static void DrawRotatedChevron(
        ImDrawListPtr drawList,
        Vector2 center,
        float halfSize,
        float angleRad,
        uint color,
        float thickness)
    {
        var cos = MathF.Cos(angleRad);
        var sin = MathF.Sin(angleRad);
        var p0 = center + Rotate(new Vector2(-halfSize * 0.45f, -halfSize), cos, sin);
        var tip = center + Rotate(new Vector2(halfSize * 0.55f, 0f), cos, sin);
        var p1 = center + Rotate(new Vector2(-halfSize * 0.45f, halfSize), cos, sin);
        drawList.AddLine(p0, tip, color, thickness);
        drawList.AddLine(p1, tip, color, thickness);
    }

    private static Vector2 Rotate(Vector2 offset, float cos, float sin)
        => new(offset.X * cos - offset.Y * sin, offset.X * sin + offset.Y * cos);
}
