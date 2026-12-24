using System.Numerics;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>在游戏主视口绘制指向投影位置的高对比标记。</summary>
public static class UiWorldMarker
{
    /// <summary>使用视口内坐标绘制亮黄色倒三角与深色边框。</summary>
    public static void DrawDownTriangle(Vector2 position)
    {
        var viewport = ImGui.GetMainViewport();
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y)
            || position.X < 0 || position.Y < 0 || position.X > viewport.Size.X || position.Y > viewport.Size.Y)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var tip = viewport.Pos + position;
        var left = tip + new Vector2(-14, -22) * scale;
        var right = tip + new Vector2(14, -22) * scale;
        var draw = ImGui.GetForegroundDrawList(viewport);
        draw.AddTriangleFilled(left, right, tip, UiColors.WorldMarkerFill);
        draw.AddTriangle(left, right, tip, UiColors.WorldMarkerEdge, 3f * scale);
    }
}
