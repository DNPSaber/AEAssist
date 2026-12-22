using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Mechanics;

/// <summary>
/// 3D ground-projected mechanics scene guide overlay rendered onto ImGui's background draw list
/// (following <c>MeleePositionalOverlay</c>: zero mouse-intercepting windows, zero heap allocations per frame).
/// </summary>
[Service(typeof(IUiOverlayRenderer))]
public sealed class MechanicsSceneGuideOverlayRenderer : IUiOverlayRenderer
{
    private const int RingSegments = 32;
    private const int MaxDebugLabels = 16;

    private readonly ICombatRoutineService _combat;
    private readonly Configuration _configuration;
    private readonly IMemApiWorldProjection? _worldProjection;
    private readonly IMechanicsRadarStateSource _stateSource;

    /// <summary>Constructs the 3D scene guide overlay renderer.</summary>
    public MechanicsSceneGuideOverlayRenderer(
        ICombatRoutineService combat,
        Configuration configuration,
        IMemApiWorldProjection? worldProjection = null,
        IMechanicsRadarStateSource? stateSource = null)
    {
        _combat = combat;
        _configuration = configuration;
        _worldProjection = worldProjection;
        _stateSource = stateSource ?? NullMechanicsRadarStateSource.Instance;
    }

    /// <inheritdoc />
    public void Draw()
    {
        if (_configuration.ShouldDisableInPvp(_combat.IsPvpArea))
            return;

        if (!_stateSource.Is3DProjectionEnabled || !_stateSource.TryGetSnapshot(out var snapshot))
            return;

        if (_worldProjection is null || !_worldProjection.TryGetProjection(out var projection))
            return;

        var viewport = ImGui.GetMainViewport();
        var drawList = ImGui.GetBackgroundDrawList(viewport);
        if (drawList.IsNull)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        DrawSceneGuides(drawList, viewport.Pos, scale, in projection, snapshot, _configuration.Mechanics.Debug);
    }

    /// <summary>Draws 3D arena bounds, hazards, knockback arrows, safe-spot rings, guiding polyline, and optional debug layers.</summary>
    internal static void DrawSceneGuides(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        MechanicsDebugOverlaySettings? debug)
    {
        var y = snapshot.SelfY;

        // 1. Arena boundary outline on the ground plane.
        if (!snapshot.Arena.IsUnbounded)
        {
            var arenaCol = ImGui.GetColorU32(UiColors.IslandBorder with { W = 0.72f });
            if (snapshot.Arena.Kind == ArenaBoundsKind.Circle)
                DrawWorldCircle(drawList, origin, in projection, snapshot.Arena.Center, y, snapshot.Arena.Param1, arenaCol, 1.8f * scale);
            else if (snapshot.Arena.TryComputeAabb(out var min, out var max))
                DrawWorldQuad(
                    drawList,
                    origin,
                    in projection,
                    min,
                    new Vector2(max.X, min.Y),
                    max,
                    new Vector2(min.X, max.Y),
                    y,
                    fillCol: 0u,
                    arenaCol,
                    1.8f * scale);
        }

        // 2. Active hazard outlines and optional compact tags.
        Span<char> tagBuf = stackalloc char[40];
        var labelCol = ImGui.GetColorU32(UiColors.IslandText);
        for (var i = 0; i < snapshot.HazardCount; i++)
        {
            ref readonly var item = ref snapshot.Hazards[i];
            var urgent = item.RemainingSec < 1.5f;
            var alpha = urgent ? 0.85f : item.RemainingSec < 4.0f ? 0.60f : 0.38f;
            var strokeCol = ImGui.GetColorU32(UiColors.Error with { W = alpha });
            var fillCol = ImGui.GetColorU32(UiColors.Error with { W = alpha * 0.22f });
            var prim = item.Primitive;
            DrawWorldHazard(drawList, origin, scale, in projection, in prim, y, fillCol, strokeCol);

            if (debug?.ShowHazardLabels == true && i < MaxDebugLabels)
            {
                var len = MechanicsRadarOverlayRenderer.FormatHazardTag(in item, tagBuf);
                if (len > 0 && projection.TryProject(new Vector3(item.Primitive.Origin.X, y, item.Primitive.Origin.Y), out var labelPos))
                    drawList.AddText(labelPos + origin, labelCol, tagBuf[..len]);
            }
        }

        // 3. Knockback prediction vectors from player position.
        var kbCol = ImGui.GetColorU32(UiColors.Warning with { W = 0.90f });
        for (var i = 0; i < snapshot.KnockbackCount; i++)
        {
            ref readonly var kb = ref snapshot.Knockbacks[i];
            var dir = kb.IsRadial
                ? NormalizeOrDefault(snapshot.SelfPosition - kb.OriginXZ, new Vector2(0f, 1f))
                : HazardPrimitive.DirectionFromFacing(kb.DirectionRad);
            var endXZ = snapshot.SelfPosition + (dir * MathF.Abs(kb.DistanceYalms));
            DrawWorldArrow(drawList, origin, scale, in projection, snapshot.SelfPosition, endXZ, y, kbCol, 2.4f * scale);
            DrawWorldCircle(drawList, origin, in projection, endXZ, y, 0.7f, kbCol, 1.6f * scale);
        }

        // 4. Optional coarse SIPP corridor centers.
        if (debug?.ShowCorridorCells == true && snapshot.SippCorridorCount > 0)
        {
            var cellCol = ImGui.GetColorU32(UiColors.Info with { W = 0.55f });
            for (var i = 0; i < snapshot.SippCorridorCount; i++)
            {
                var c = snapshot.SippCorridorCenters[i];
                if (projection.TryProject(new Vector3(c.X, y, c.Y), out var sc))
                    drawList.AddCircleFilled(sc + origin, 3.0f * scale, cellCol, 6);
            }
        }

        // 5. Optional slot anchors.
        if (debug?.ShowSlotAnchors == true && snapshot.SlotAnchorCount > 0)
        {
            for (var i = 0; i < snapshot.SlotAnchorCount; i++)
            {
                ref readonly var sa = ref snapshot.SlotAnchors[i];
                var col = ImGui.GetColorU32((sa.IsLocked ? UiColors.Warning : UiColors.Info) with { W = 0.85f });
                DrawWorldCircle(drawList, origin, in projection, sa.AnchorXZ, y, 0.8f, col, 1.6f * scale);
                if (sa.IsSelf)
                    DrawWorldSegment(drawList, origin, in projection, snapshot.SelfPosition, sa.AnchorXZ, y, col, 1.4f * scale);
            }
        }

        // 6. Player-to-safe-spot guiding polyline, arrow, and double-ring target beacon.
        if (snapshot.NeedsMove || (debug?.ShowSippPath == true && snapshot.WaypointCount > 0))
        {
            var baseCol = snapshot.IsUnavoidable ? UiColors.Error : UiColors.Success;
            var guideCol = ImGui.GetColorU32(baseCol with { W = 0.92f });
            var shadowCol = ImGui.GetColorU32(UiColors.ProgressTrack with { W = 0.55f });
            var prev = snapshot.SelfPosition;
            if (snapshot.WaypointCount > 0)
            {
                for (var i = 0; i < snapshot.WaypointCount; i++)
                {
                    var wp = snapshot.Waypoints[i];
                    var isLast = i == snapshot.WaypointCount - 1;
                    if (isLast)
                        DrawWorldArrow(drawList, origin, scale, in projection, prev, wp, y, guideCol, 2.8f * scale);
                    else
                        DrawWorldSegment(drawList, origin, in projection, prev, wp, y, guideCol, 2.4f * scale);
                    if (debug?.ShowSippPath == true && projection.TryProject(new Vector3(wp.X, y, wp.Y), out var wps))
                        drawList.AddCircleFilled(wps + origin, 3.5f * scale, shadowCol, 8);
                    prev = wp;
                }
            }
            else
            {
                DrawWorldArrow(drawList, origin, scale, in projection, prev, snapshot.TargetPointXZ, y, guideCol, 2.8f * scale);
                prev = snapshot.TargetPointXZ;
            }

            DrawWorldCircle(drawList, origin, in projection, prev, y, 0.55f, guideCol, 2.2f * scale);
            DrawWorldCircle(drawList, origin, in projection, prev, y, 1.05f, ImGui.GetColorU32(baseCol with { W = 0.55f }), 1.5f * scale);
        }

        if (snapshot.HasSippWait && debug?.ShowSippPath == true)
        {
            var waitCol = ImGui.GetColorU32(UiColors.Warning with { W = 0.90f });
            DrawWorldCircle(drawList, origin, in projection, snapshot.WaitPointXZ, y, 0.75f, waitCol, 1.8f * scale);
        }
    }

    private static void DrawWorldHazard(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        in HazardPrimitive prim,
        float y,
        uint fillCol,
        uint strokeCol)
    {
        var thickness = 1.6f * scale;
        switch (prim.Kind)
        {
            case HazardKind.Circle:
                DrawWorldCircle(drawList, origin, in projection, prim.Origin, y, prim.Param1, strokeCol, thickness);
                break;
            case HazardKind.Donut:
                DrawWorldCircle(drawList, origin, in projection, prim.Origin, y, prim.Param1, strokeCol, thickness);
                DrawWorldCircle(drawList, origin, in projection, prim.Origin, y, prim.Param2, strokeCol, thickness);
                break;
            case HazardKind.Rect:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(prim.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var f = prim.Origin + (fwd * prim.Param1);
                var b = prim.Origin - (fwd * prim.Param3);
                DrawWorldQuad(drawList, origin, in projection, f - (right * prim.Param2), f + (right * prim.Param2), b + (right * prim.Param2), b - (right * prim.Param2), y, fillCol, strokeCol, thickness);
                break;
            }
            case HazardKind.Cross:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(prim.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var len = prim.Param1;
                var hw = prim.Param2;
                DrawWorldQuad(drawList, origin, in projection, prim.Origin + (fwd * len) - (right * hw), prim.Origin + (fwd * len) + (right * hw), prim.Origin - (fwd * len) + (right * hw), prim.Origin - (fwd * len) - (right * hw), y, fillCol, strokeCol, thickness);
                DrawWorldQuad(drawList, origin, in projection, prim.Origin + (right * len) - (fwd * hw), prim.Origin + (right * len) + (fwd * hw), prim.Origin - (right * len) + (fwd * hw), prim.Origin - (right * len) - (fwd * hw), y, fillCol, strokeCol, thickness);
                break;
            }
            case HazardKind.Cone:
            case HazardKind.DonutSector:
            {
                const int segs = 16;
                var innerR = prim.Kind == HazardKind.DonutSector ? MathF.Max(0f, prim.Param2) : 0f;
                var half = prim.Kind == HazardKind.DonutSector ? prim.Param3 : prim.Param2;
                var outerR = prim.Param1;
                var pStart = prim.Origin + (HazardPrimitive.DirectionFromFacing(prim.FacingRadians - half) * outerR);
                var pEnd = prim.Origin + (HazardPrimitive.DirectionFromFacing(prim.FacingRadians + half) * outerR);
                var iStart = prim.Origin + (HazardPrimitive.DirectionFromFacing(prim.FacingRadians - half) * innerR);
                var iEnd = prim.Origin + (HazardPrimitive.DirectionFromFacing(prim.FacingRadians + half) * innerR);
                DrawWorldSegment(drawList, origin, in projection, iStart, pStart, y, strokeCol, thickness);
                DrawWorldSegment(drawList, origin, in projection, iEnd, pEnd, y, strokeCol, thickness);
                DrawWorldArc(drawList, origin, in projection, prim.Origin, y, outerR, prim.FacingRadians - half, prim.FacingRadians + half, segs, strokeCol, thickness);
                if (innerR > 0.1f)
                    DrawWorldArc(drawList, origin, in projection, prim.Origin, y, innerR, prim.FacingRadians - half, prim.FacingRadians + half, segs, strokeCol, thickness);
                break;
            }
            case HazardKind.Capsule:
            {
                var delta = prim.SecondaryPoint - prim.Origin;
                var len = delta.Length();
                if (len < 1e-3f)
                    DrawWorldCircle(drawList, origin, in projection, prim.Origin, y, prim.Param1, strokeCol, thickness);
                else
                {
                    var dir = delta / len;
                    var right = new Vector2(dir.Y, -dir.X);
                    DrawWorldQuad(drawList, origin, in projection, prim.Origin - (right * prim.Param1), prim.Origin + (right * prim.Param1), prim.SecondaryPoint + (right * prim.Param1), prim.SecondaryPoint - (right * prim.Param1), y, fillCol, strokeCol, thickness);
                }
                break;
            }
            case HazardKind.Polygon when prim.VertexCount >= 3:
            {
                var n = Math.Min((int)prim.VertexCount, 8);
                for (var v = 0; v < n; v++)
                    DrawWorldSegment(drawList, origin, in projection, prim.PolygonVertices[v], prim.PolygonVertices[(v + 1) % n], y, strokeCol, thickness);
                break;
            }
            default:
                DrawWorldCircle(drawList, origin, in projection, prim.Origin, y, prim.Param1, strokeCol, thickness);
                break;
        }
    }

    private static void DrawWorldCircle(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        Vector2 centerXZ,
        float y,
        float radius,
        uint color,
        float thickness)
    {
        if (radius <= 0f)
            return;
        DrawWorldArc(drawList, origin, in projection, centerXZ, y, radius, 0f, MathF.Tau, RingSegments, color, thickness);
    }

    private static void DrawWorldArc(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        Vector2 centerXZ,
        float y,
        float radius,
        float startAngle,
        float endAngle,
        int segments,
        uint color,
        float thickness)
    {
        Span<Vector2> pts = stackalloc Vector2[RingSegments + 1];
        var segs = Math.Clamp(segments, 4, RingSegments);
        var count = 0;
        for (var i = 0; i <= segs; i++)
        {
            var angle = startAngle + ((endAngle - startAngle) * i / segs);
            var dir = HazardPrimitive.DirectionFromFacing(angle);
            var world = new Vector3(centerXZ.X + (dir.X * radius), y, centerXZ.Y + (dir.Y * radius));
            if (projection.TryProject(world, out var pt, out _))
            {
                pts[count++] = pt + origin;
                continue;
            }

            if (count >= 2)
                drawList.AddPolyline(ref pts[0], count, color, ImDrawFlags.None, thickness);
            count = 0;
        }

        if (count >= 2)
            drawList.AddPolyline(ref pts[0], count, color, ImDrawFlags.None, thickness);
    }

    private static void DrawWorldQuad(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        Vector2 p0,
        Vector2 p1,
        Vector2 p2,
        Vector2 p3,
        float y,
        uint fillCol,
        uint strokeCol,
        float thickness)
    {
        var ok0 = projection.TryProject(new Vector3(p0.X, y, p0.Y), out var s0, out _);
        var ok1 = projection.TryProject(new Vector3(p1.X, y, p1.Y), out var s1, out _);
        var ok2 = projection.TryProject(new Vector3(p2.X, y, p2.Y), out var s2, out _);
        var ok3 = projection.TryProject(new Vector3(p3.X, y, p3.Y), out var s3, out _);
        s0 += origin;
        s1 += origin;
        s2 += origin;
        s3 += origin;
        if (fillCol != 0u && ok0 && ok1 && ok2 && ok3)
            drawList.AddQuadFilled(s0, s1, s2, s3, fillCol);
        if (ok0 && ok1) drawList.AddLine(s0, s1, strokeCol, thickness);
        if (ok1 && ok2) drawList.AddLine(s1, s2, strokeCol, thickness);
        if (ok2 && ok3) drawList.AddLine(s2, s3, strokeCol, thickness);
        if (ok3 && ok0) drawList.AddLine(s3, s0, strokeCol, thickness);
    }

    private static void DrawWorldSegment(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        Vector2 a,
        Vector2 b,
        float y,
        uint color,
        float thickness)
    {
        if (projection.TryProject(new Vector3(a.X, y, a.Y), out var sa, out _)
            && projection.TryProject(new Vector3(b.X, y, b.Y), out var sb, out _))
        {
            drawList.AddLine(sa + origin, sb + origin, color, thickness);
        }
    }

    private static void DrawWorldArrow(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        Vector2 from,
        Vector2 to,
        float y,
        uint color,
        float thickness)
    {
        if (!projection.TryProject(new Vector3(from.X, y, from.Y), out var sa, out _)
            || !projection.TryProject(new Vector3(to.X, y, to.Y), out var sb, out _))
        {
            return;
        }

        var pa = sa + origin;
        var pb = sb + origin;
        drawList.AddLine(pa, pb, color, thickness);
        var dir = pb - pa;
        var len = dir.Length();
        if (len < 4f * scale)
            return;
        var unit = dir / len;
        var perp = new Vector2(-unit.Y, unit.X);
        var headLen = 9f * scale;
        var headWidth = 5f * scale;
        drawList.AddTriangleFilled(
            pb,
            pb - (unit * headLen) + (perp * headWidth),
            pb - (unit * headLen) - (perp * headWidth),
            color);
    }

    private static Vector2 NormalizeOrDefault(Vector2 v, Vector2 fallback)
    {
        var lenSq = v.LengthSquared();
        return lenSq > 1e-6f ? v / MathF.Sqrt(lenSq) : fallback;
    }
}
