using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Mechanics;

/// <summary>
/// 2D tactical radar overlay renderer following AEAssist4 UI Islands guidelines.
/// Extracts real <c>cameraAzimuthRadians</c> from <see cref="IMemApiWorldProjection"/>
/// (fixing locked South-up CameraUp mode) and applies <see cref="ImGuiWindowFlags.NoCollapse"/>
/// on the titled window.
/// </summary>
[Service(typeof(IUiOverlayRenderer))]
public sealed class MechanicsRadarOverlayRenderer : IUiOverlayRenderer
{
    private const uint RadarWindowFadeId = 0x4D43_5244u; // "MCRD"
    private const float DefaultWindowSizeLogical = 280f;
    private const float MinWindowSizeLogical = 180f;
    private const float DefaultCorridorHalfExtentYalms = 18f;

    // P1 fix: titled window includes ImGuiWindowFlags.NoCollapse per UI Islands convention.
    private const ImGuiWindowFlags RadarWindowFlags =
        ImGuiWindowFlags.NoScrollbar
        | ImGuiWindowFlags.NoScrollWithMouse
        | ImGuiWindowFlags.NoFocusOnAppearing
        | ImGuiWindowFlags.NoCollapse;

    private readonly ICombatRoutineService _combat;
    private readonly Configuration _configuration;
    private readonly IMemApiWorldProjection? _worldProjection;
    private readonly IMechanicsRadarStateSource _stateSource;
    private readonly ILocalization? _localization;

    private string? _cachedTitleBase;
    private string _cachedWindowTitle = "Tactical Radar###ae4_mechanics_radar";

    /// <summary>Initializes the radar overlay renderer.</summary>
    public MechanicsRadarOverlayRenderer(
        ICombatRoutineService combat,
        Configuration configuration,
        IMemApiWorldProjection? worldProjection = null,
        IMechanicsRadarStateSource? stateSource = null,
        ILocalization? localization = null)
    {
        _combat = combat;
        _configuration = configuration;
        _worldProjection = worldProjection;
        _stateSource = stateSource ?? NullMechanicsRadarStateSource.Instance;
        _localization = localization;
    }

    /// <inheritdoc />
    public void Draw()
    {
        if (_configuration.ShouldDisableInPvp(_combat.IsPvpArea))
            return;

        if (!_stateSource.IsRadarVisible || !_stateSource.TryGetSnapshot(out var snapshot))
            return;

        // P0/P1 fix: read live camera azimuth from active ViewProjection matrix (never hardcode South-up).
        var azimuth = snapshot.CameraAzimuthRadians;
        if (_worldProjection is not null && _worldProjection.TryGetProjection(out var projection))
        {
            var viewProjection = projection.ViewProjection;
            azimuth = ExtractCameraAzimuthRadians(in viewProjection);
        }

        var scale = ImGuiHelpers.GlobalScale;
        using var theme = IslandTheme.Push(windowPaddingLogical: 8f, fadeId: RadarWindowFadeId);
        ImGui.SetNextWindowSize(
            new Vector2(DefaultWindowSizeLogical * scale, (DefaultWindowSizeLogical + 28f) * scale),
            ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(
            new Vector2(MinWindowSizeLogical * scale, (MinWindowSizeLogical + 28f) * scale),
            new Vector2(720f * scale, 760f * scale));

        using var window = UiWindow.Begin(ResolveWindowTitle(), RadarWindowFlags);
        if (!window.Visible)
            return;

        var avail = ImGui.GetContentRegionAvail();
        if (avail.X < 32f || avail.Y < 32f)
            return;

        var canvasMin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(avail);

        var transform = ComputeTransform(
            snapshot,
            canvasMin,
            avail,
            _stateSource.OrientationMode,
            azimuth,
            _stateSource.ZoomScale,
            scale);
        if (!transform.IsValid)
            return;

        var drawList = ImGui.GetWindowDrawList();
        DrawLayers(drawList, in transform, snapshot, _configuration.Mechanics.Debug);
    }

    /// <summary>
    /// Extracts the horizontal camera forward azimuth from a row-vector ViewProjection matrix.
    /// Column 4 (M14, M34) aligns with the camera forward vector (+Z clip depth), matching
    /// FFXIV's (sin a, cos a) convention.
    /// </summary>
    internal static float ExtractCameraAzimuthRadians(in Matrix4x4 viewProjection)
    {
        var fx = viewProjection.M14;
        var fz = viewProjection.M34;
        if (!float.IsFinite(fx) || !float.IsFinite(fz) || ((fx * fx) + (fz * fz)) < 1e-6f)
            return MathF.PI;

        return MathF.Atan2(fx, fz);
    }

    private static RadarCanvasTransform ComputeTransform(
        RadarRenderSnapshot snapshot,
        Vector2 canvasMinScreen,
        Vector2 canvasScreenSize,
        RadarOrientationMode orientation,
        float cameraAzimuthRadians,
        float zoomScale,
        float dpiScale)
    {
        var safeDpi = float.IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;
        var logicalSize = new Vector2(
            MathF.Max(0f, canvasScreenSize.X) / safeDpi,
            MathF.Max(0f, canvasScreenSize.Y) / safeDpi);

        if (!snapshot.Arena.IsUnbounded && snapshot.Arena.TryComputeAabb(out var min, out var max))
        {
            var center = (min + max) * 0.5f;
            var halfExtent = ((max - min) * 0.5f) + new Vector2(1.5f, 1.5f);
            return RadarCanvasTransform.FitBounds(
                canvasMinScreen,
                logicalSize,
                center,
                halfExtent,
                orientation,
                cameraAzimuthRadians,
                zoomScale,
                safeDpi);
        }

        return RadarCanvasTransform.FitBounds(
            canvasMinScreen,
            logicalSize,
            snapshot.SelfPosition,
            DefaultCorridorHalfExtentYalms,
            orientation,
            cameraAzimuthRadians,
            zoomScale,
            safeDpi);
    }

    private static void DrawLayers(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot,
        MechanicsDebugOverlaySettings? debug)
    {
        if (drawList.IsNull || !transform.IsValid)
            return;

        using var clip = new ClipRectScope(drawList, transform.CanvasMin, transform.CanvasMax);
        using var channels = DrawListChannelsScope.Split(drawList, 5, 0);

        // Layer 0: arena boundary & optional SIPP corridor cells.
        channels.SetCurrentChannel(0);
        var bgCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.06f, 0.08f, 0.11f, 0.90f));
        drawList.AddRectFilled(transform.CanvasMin, transform.CanvasMax, bgCol, 6f * transform.DpiScale);
        if (!snapshot.Arena.IsUnbounded)
        {
            var borderCol = ImGui.ColorConvertFloat4ToU32(UiColors.IslandBorder);
            if (snapshot.Arena.Kind == ArenaBoundsKind.Circle)
            {
                var c = transform.WorldToScreen(snapshot.Arena.Center);
                drawList.AddCircle(c, snapshot.Arena.Param1 * transform.PixelsPerYalm, borderCol, 48, 1.5f);
            }
            else if (snapshot.Arena.TryComputeAabb(out var min, out var max))
            {
                var p0 = transform.WorldToScreen(min);
                var p1 = transform.WorldToScreen(new Vector2(max.X, min.Y));
                var p2 = transform.WorldToScreen(max);
                var p3 = transform.WorldToScreen(new Vector2(min.X, max.Y));
                drawList.AddQuad(p0, p1, p2, p3, borderCol, 1.5f);
            }
        }

        if (debug?.ShowCorridorCells == true && snapshot.SippCorridorCount > 0)
        {
            var cellCol = ImGui.ColorConvertFloat4ToU32(UiColors.Info with { W = 0.35f });
            for (var i = 0; i < snapshot.SippCorridorCount; i++)
            {
                var cp = transform.WorldToScreen(snapshot.SippCorridorCenters[i]);
                drawList.AddCircleFilled(cp, 2.5f * transform.DpiScale, cellCol, 6);
            }
        }

        // Layer 1: timed hazards with accurate geometric shapes.
        channels.SetCurrentChannel(1);
        for (var i = 0; i < snapshot.HazardCount; i++)
        {
            ref readonly var item = ref snapshot.Hazards[i];
            var alpha = item.RemainingSec < 1.5f ? 0.50f : item.RemainingSec < 4.0f ? 0.30f : 0.15f;
            var fillCol = ImGui.ColorConvertFloat4ToU32(UiColors.Error with { W = alpha });
            var strokeCol = ImGui.ColorConvertFloat4ToU32(UiColors.Error with { W = MathF.Min(0.95f, alpha + 0.35f) });
            var prim = item.Primitive;
            DrawHazardShape(drawList, in transform, in prim, fillCol, strokeCol);
        }

        // Layer 2: target waypoint path, knockback vectors, and optional slot anchors.
        channels.SetCurrentChannel(2);
        var kbCol = ImGui.ColorConvertFloat4ToU32(UiColors.Warning);
        for (var i = 0; i < snapshot.KnockbackCount; i++)
        {
            ref readonly var kb = ref snapshot.Knockbacks[i];
            var dir = kb.IsRadial
                ? NormalizeOrDefault(snapshot.SelfPosition - kb.OriginXZ, new Vector2(0f, 1f))
                : HazardPrimitive.DirectionFromFacing(kb.DirectionRad);
            var endXZ = snapshot.SelfPosition + (dir * MathF.Abs(kb.DistanceYalms));
            var from = transform.WorldToScreen(snapshot.SelfPosition);
            var to = transform.WorldToScreen(endXZ);
            drawList.AddLine(from, to, kbCol, 2.0f * transform.DpiScale);
            drawList.AddCircle(to, 4.0f * transform.DpiScale, kbCol, 12, 1.4f);
        }

        if (snapshot.NeedsMove || (debug?.ShowSippPath == true && snapshot.WaypointCount > 0))
        {
            var guideVec = snapshot.IsUnavoidable ? UiColors.Error : UiColors.Success;
            var lineCol = ImGui.ColorConvertFloat4ToU32(guideVec);
            var prev = transform.WorldToScreen(snapshot.SelfPosition);
            if (snapshot.WaypointCount > 0)
            {
                for (var i = 0; i < snapshot.WaypointCount; i++)
                {
                    var wp = transform.WorldToScreen(snapshot.Waypoints[i]);
                    drawList.AddLine(prev, wp, lineCol, 2.0f);
                    if (debug?.ShowSippPath == true)
                        drawList.AddCircleFilled(wp, 2.6f * transform.DpiScale, lineCol, 8);
                    prev = wp;
                }
            }
            else
            {
                var to = transform.WorldToScreen(snapshot.TargetPointXZ);
                drawList.AddLine(prev, to, lineCol, 2.0f);
                prev = to;
            }

            drawList.AddCircleFilled(prev, 4.2f * transform.DpiScale, lineCol, 12);
        }

        if (snapshot.HasSippWait && debug?.ShowSippPath == true)
        {
            var waitCol = ImGui.ColorConvertFloat4ToU32(UiColors.Warning);
            var wp = transform.WorldToScreen(snapshot.WaitPointXZ);
            drawList.AddCircle(wp, 5.0f * transform.DpiScale, waitCol, 4, 1.6f);
        }

        if (debug?.ShowSlotAnchors == true && snapshot.SlotAnchorCount > 0)
        {
            for (var i = 0; i < snapshot.SlotAnchorCount; i++)
            {
                ref readonly var sa = ref snapshot.SlotAnchors[i];
                var col = ImGui.ColorConvertFloat4ToU32(sa.IsLocked ? UiColors.Warning : UiColors.Info);
                var ap = transform.WorldToScreen(sa.AnchorXZ);
                drawList.AddCircle(ap, 5.5f * transform.DpiScale, col, 12, 1.5f);
                if (sa.IsSelf)
                    drawList.AddLine(transform.WorldToScreen(snapshot.SelfPosition), ap, col, 1.2f);
            }
        }

        // Layer 3: entities & self.
        channels.SetCurrentChannel(3);
        for (var i = 0; i < snapshot.EntityCount; i++)
        {
            ref readonly var ent = ref snapshot.Entities[i];
            var p = transform.WorldToScreen(ent.PositionXZ);
            if (ent.IsSelf)
            {
                var selfCol = ImGui.ColorConvertFloat4ToU32(UiColors.Highlight);
                drawList.AddCircleFilled(p, 4.5f * transform.DpiScale, selfCol, 12);
            }
            else if (ent.IsBoss)
            {
                var bossCol = ImGui.ColorConvertFloat4ToU32(UiColors.Warning);
                drawList.AddCircle(p, MathF.Max(4f, ent.HitboxRadius * transform.PixelsPerYalm), bossCol, 24, 1.8f);
            }
            else if (ent.IsParty)
            {
                var allyCol = ImGui.ColorConvertFloat4ToU32(UiColors.Info);
                drawList.AddCircleFilled(p, 3.2f * transform.DpiScale, allyCol, 10);
            }
        }

        // Layer 4: optional compact hazard labels (zero-allocation TryFormat buffer).
        channels.SetCurrentChannel(4);
        if (debug?.ShowHazardLabels == true)
        {
            var labelCol = ImGui.ColorConvertFloat4ToU32(UiColors.IslandText);
            var maxLabels = Math.Min(snapshot.HazardCount, 16);
            Span<char> buf = stackalloc char[40];
            for (var i = 0; i < maxLabels; i++)
            {
                ref readonly var item = ref snapshot.Hazards[i];
                var len = FormatHazardTag(in item, buf);
                if (len <= 0)
                    continue;
                var p = transform.WorldToScreen(item.Primitive.Origin);
                drawList.AddText(p, labelCol, buf[..len]);
            }
        }
    }

    private static void DrawHazardShape(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        in HazardPrimitive prim,
        uint fillCol,
        uint strokeCol)
    {
        var pxPerYalm = transform.PixelsPerYalm;
        switch (prim.Kind)
        {
            case HazardKind.Circle:
            {
                var center = transform.WorldToScreen(prim.Origin);
                var radiusPx = MathF.Max(2f, prim.Param1 * pxPerYalm);
                drawList.AddCircleFilled(center, radiusPx, fillCol, 28);
                drawList.AddCircle(center, radiusPx, strokeCol, 28, 1.2f);
                break;
            }
            case HazardKind.Donut:
            {
                var center = transform.WorldToScreen(prim.Origin);
                var outer = MathF.Max(2f, prim.Param1 * pxPerYalm);
                var inner = MathF.Max(0f, prim.Param2 * pxPerYalm);
                var thick = MathF.Max(2f, outer - inner);
                drawList.AddCircle(center, (outer + inner) * 0.5f, strokeCol, 32, thick);
                break;
            }
            case HazardKind.Cone:
            case HazardKind.DonutSector:
            {
                const int segs = 16;
                var innerR = prim.Kind == HazardKind.DonutSector ? MathF.Max(0f, prim.Param2) : 0f;
                var halfAngle = prim.Kind == HazardKind.DonutSector ? prim.Param3 : prim.Param2;
                var outerR = MathF.Max(0.5f, prim.Param1);
                Span<Vector2> outerPts = stackalloc Vector2[segs + 1];
                for (var s = 0; s <= segs; s++)
                {
                    var ang = prim.FacingRadians + halfAngle * ((2f * s / segs) - 1f);
                    outerPts[s] = transform.WorldToScreen(prim.Origin + (HazardPrimitive.DirectionFromFacing(ang) * outerR));
                }

                if (innerR <= 0.1f)
                {
                    var center = transform.WorldToScreen(prim.Origin);
                    drawList.AddLine(center, outerPts[0], strokeCol, 1.2f);
                    drawList.AddLine(center, outerPts[segs], strokeCol, 1.2f);
                    drawList.AddPolyline(ref outerPts[0], segs + 1, strokeCol, ImDrawFlags.None, 1.2f);
                    for (var s = 0; s < segs; s++)
                        drawList.AddTriangleFilled(center, outerPts[s], outerPts[s + 1], fillCol);
                }
                else
                {
                    Span<Vector2> innerPts = stackalloc Vector2[segs + 1];
                    for (var s = 0; s <= segs; s++)
                    {
                        var ang = prim.FacingRadians + halfAngle * ((2f * s / segs) - 1f);
                        innerPts[s] = transform.WorldToScreen(prim.Origin + (HazardPrimitive.DirectionFromFacing(ang) * innerR));
                        if (s > 0)
                            drawList.AddQuadFilled(innerPts[s - 1], outerPts[s - 1], outerPts[s], innerPts[s], fillCol);
                    }
                    drawList.AddPolyline(ref outerPts[0], segs + 1, strokeCol, ImDrawFlags.None, 1.2f);
                    drawList.AddPolyline(ref innerPts[0], segs + 1, strokeCol, ImDrawFlags.None, 1.2f);
                    drawList.AddLine(innerPts[0], outerPts[0], strokeCol, 1.2f);
                    drawList.AddLine(innerPts[segs], outerPts[segs], strokeCol, 1.2f);
                }
                break;
            }
            case HazardKind.Rect:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(prim.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var hw = prim.Param2;
                var front = prim.Origin + (fwd * prim.Param1);
                var back = prim.Origin - (fwd * prim.Param3);
                var p0 = transform.WorldToScreen(front - (right * hw));
                var p1 = transform.WorldToScreen(front + (right * hw));
                var p2 = transform.WorldToScreen(back + (right * hw));
                var p3 = transform.WorldToScreen(back - (right * hw));
                drawList.AddQuadFilled(p0, p1, p2, p3, fillCol);
                drawList.AddQuad(p0, p1, p2, p3, strokeCol, 1.2f);
                break;
            }
            case HazardKind.Cross:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(prim.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var len = prim.Param1;
                var hw = prim.Param2;
                DrawRectQuad(drawList, in transform, prim.Origin, fwd, right, len, len, hw, fillCol, strokeCol);
                DrawRectQuad(drawList, in transform, prim.Origin, right, fwd, len, len, hw, fillCol, strokeCol);
                break;
            }
            case HazardKind.Capsule:
            {
                var delta = prim.SecondaryPoint - prim.Origin;
                var len = delta.Length();
                if (len < 1e-3f)
                {
                    var c = transform.WorldToScreen(prim.Origin);
                    drawList.AddCircleFilled(c, MathF.Max(2f, prim.Param1 * pxPerYalm), fillCol, 16);
                    break;
                }
                var dir = delta / len;
                var right = new Vector2(dir.Y, -dir.X);
                DrawRectQuad(drawList, in transform, prim.Origin, dir, right, len, 0f, prim.Param1, fillCol, strokeCol);
                break;
            }
            case HazardKind.Polygon when prim.VertexCount >= 3:
            {
                Span<Vector2> pts = stackalloc Vector2[8];
                var n = Math.Min((int)prim.VertexCount, 8);
                for (var v = 0; v < n; v++)
                    pts[v] = transform.WorldToScreen(prim.PolygonVertices[v]);
                drawList.AddConvexPolyFilled(ref pts[0], n, fillCol);
                drawList.AddPolyline(ref pts[0], n, strokeCol, ImDrawFlags.Closed, 1.2f);
                break;
            }
            default:
            {
                var center = transform.WorldToScreen(prim.Origin);
                var radiusPx = MathF.Max(2f, prim.Param1 * pxPerYalm);
                drawList.AddCircle(center, radiusPx, strokeCol, 20, 1.2f);
                break;
            }
        }
    }

    private static void DrawRectQuad(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 origin,
        Vector2 fwd,
        Vector2 right,
        float frontLen,
        float backLen,
        float halfWidth,
        uint fillCol,
        uint strokeCol)
    {
        var front = origin + (fwd * frontLen);
        var back = origin - (fwd * backLen);
        var p0 = transform.WorldToScreen(front - (right * halfWidth));
        var p1 = transform.WorldToScreen(front + (right * halfWidth));
        var p2 = transform.WorldToScreen(back + (right * halfWidth));
        var p3 = transform.WorldToScreen(back - (right * halfWidth));
        drawList.AddQuadFilled(p0, p1, p2, p3, fillCol);
        drawList.AddQuad(p0, p1, p2, p3, strokeCol, 1.2f);
    }

    private static Vector2 NormalizeOrDefault(Vector2 v, Vector2 fallback)
    {
        var lenSq = v.LengthSquared();
        return lenSq > 1e-6f ? v / MathF.Sqrt(lenSq) : fallback;
    }

    internal static int FormatHazardTag(in RadarHazardItem item, Span<char> dest)
    {
        var pos = 0;
        if (item.ActionId != 0u)
        {
            dest[pos++] = 'A';
            if (!item.ActionId.TryFormat(dest[pos..], out var w))
                return pos;
            pos += w;
        }
        else if (item.RuleId != 0u)
        {
            dest[pos++] = 'R';
            if (!item.RuleId.TryFormat(dest[pos..], out var w))
                return pos;
            pos += w;
        }
        else
        {
            return 0;
        }

        if (pos + 2 >= dest.Length)
            return pos;
        dest[pos++] = ' ';
        var ms = (int)MathF.Max(0f, item.RemainingSec * 1000f);
        if (!ms.TryFormat(dest[pos..], out var mw))
            return pos;
        pos += mw;
        if (pos + 2 < dest.Length)
        {
            dest[pos++] = 'm';
            dest[pos++] = 's';
        }

        return pos;
    }

    private string ResolveWindowTitle()
    {
        var baseTitle = _localization?.Translate("mechanics.radar_title") ?? "Tactical Radar"; // 战术雷达
        if (!string.Equals(_cachedTitleBase, baseTitle, StringComparison.Ordinal))
        {
            _cachedTitleBase = baseTitle;
            _cachedWindowTitle = $"{baseTitle}###ae4_mechanics_radar";
        }

        return _cachedWindowTitle;
    }
}
