using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Mechanics;

/// <summary>Screen-sized labels and world-aligned tactical cues for the radar.</summary>
public sealed partial class MechanicsRadarOverlayRenderer
{
    internal static string? PartyLabel(in RadarEntityItem entity) => entity.PartyPosition switch
    {
        PartyPosition.MT => "MT",
        PartyPosition.ST => "ST",
        PartyPosition.H1 => "H1",
        PartyPosition.H2 => "H2",
        PartyPosition.D1 => "D1",
        PartyPosition.D2 => "D2",
        PartyPosition.D3 => "D3",
        PartyPosition.D4 => "D4",
        _ => entity.Role switch
        {
            JobRole.Tank => "T",
            JobRole.Healer => "H",
            JobRole.MeleeDps or JobRole.RangedDps or JobRole.MagicDps => "D",
            _ => null
        }
    };

    internal static Vector2 PlaceRoleLabel(Vector2 point, float scale, ReadOnlySpan<Vector2> previous)
    {
        // Spread labels around stacked actors before allowing overlap.
        ReadOnlySpan<Vector2> shifts =
        [
            new(0, -15), new(0, 15), new(-22, 0), new(22, 0),
            new(22, -17), new(-22, -17), new(22, 17), new(-22, 17)
        ];
        foreach (var shift in shifts)
        {
            var center = point + shift * scale;
            var overlaps = false;
            foreach (var other in previous)
            {
                var delta = Vector2.Abs(center - other);
                if (delta.X < 21f * scale && delta.Y < 16f * scale)
                {
                    overlaps = true;
                    break;
                }
            }
            if (!overlaps)
                return center;
        }
        return point + shifts[0] * scale;
    }

    private static void DrawRadarLabel(ImDrawListPtr drawList, Vector2 center, string text, uint color, float scale)
    {
        var size = 12f * scale;
        var half = ImGui.CalcTextSize(text) * (0.5f * size / ImGui.GetFontSize());
        var pad = half + new Vector2(2f, 1f) * scale;
        drawList.AddRectFilled(center - pad, center + pad, ImGui.ColorConvertFloat4ToU32(UiColors.MutedPillBg), 3f * scale);
        drawList.AddText(ImGui.GetFont(), size, center - half, color, text);
    }

    private static void DrawStackAndTetherGuides(ImDrawListPtr drawList, in RadarCanvasTransform transform, RadarRenderSnapshot snapshot)
    {
        var scale = transform.DpiScale;
        var tetherColor = ImGui.ColorConvertFloat4ToU32(UiColors.PositionalAttackRange);
        for (var i = 0; i < snapshot.TetherCount; i++)
        {
            var source = transform.WorldToScreen(snapshot.Tethers[i].Source);
            var target = transform.WorldToScreen(snapshot.Tethers[i].Target);
            DrawScreenDashedLine(drawList, source, target, tetherColor, 1.8f * scale, 9f * scale);
            DrawGuideArrowhead(drawList, source, target, tetherColor, scale);
        }

        if (snapshot.StackPoint is not { } stack)
            return;
        var color = ImGui.ColorConvertFloat4ToU32(UiColors.Success);
        var from = transform.WorldToScreen(snapshot.SelfPosition);
        var to = transform.WorldToScreen(stack);
        var radius = MathF.Max(5f * scale, snapshot.StackRadius * transform.PixelsPerYalm);
        drawList.AddCircle(to, radius, color, 32, 1.8f * scale);
        drawList.AddLine(from, to, color, 1.8f * scale);
        DrawGuideArrowhead(drawList, from, to, color, scale);
    }

    private static void DrawGuideArrowhead(ImDrawListPtr drawList, Vector2 source, Vector2 target, uint color, float scale)
    {
        var offset = target - source;
        var length = offset.Length();
        if (!float.IsFinite(length) || length < 11f * scale)
            return;
        var direction = offset / length;
        var tip = target - direction * (4.5f * scale);
        var tail = tip - direction * (6f * scale);
        var wing = new Vector2(-direction.Y, direction.X) * (3.8f * scale);
        drawList.AddTriangleFilled(tip, tail - wing, tail + wing, color);
    }

    private static void DrawBossPositionals(ImDrawListPtr drawList, in RadarCanvasTransform transform, in RadarEntityItem entity)
    {
        if (!float.IsFinite(entity.FacingRad))
            return;
        var center = transform.WorldToScreen(entity.PositionXZ);
        var scale = transform.DpiScale;
        var radius = MathF.Max(8f * scale, entity.HitboxRadius * transform.PixelsPerYalm + 3f * scale);
        var facing = transform.WorldDirectionToScreen(entity.FacingRad);
        var basePoint = center + facing * radius;
        var wing = new Vector2(-facing.Y, facing.X) * (4.8f * scale);
        drawList.AddTriangleFilled(basePoint + facing * (7f * scale), basePoint - wing, basePoint + wing,
            ImGui.ColorConvertFloat4ToU32(UiColors.Warning));
        if (entity.IsOmnidirectional)
            return;

        // Three 90-degree sectors, leaving the forward quadrant open.
        for (var sector = 1; sector <= 3; sector++)
        {
            var color = ImGui.ColorConvertFloat4ToU32(sector == 2 ? UiColors.Success : UiColors.Info);
            var mid = entity.FacingRad + sector * MathF.PI / 2;
            const float halfWidth = MathF.PI / 4 - 0.055f;
            var start = center + radius * transform.WorldDirectionToScreen(mid - halfWidth);
            for (var i = 1; i <= 12; i++)
            {
                var end = center + radius * transform.WorldDirectionToScreen(mid - halfWidth + i * halfWidth / 6f);
                drawList.AddLine(start, end, color, 2.8f * scale);
                start = end;
            }
        }
    }
}
