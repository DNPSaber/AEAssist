using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Mechanics;

/// <summary>MechanicsRadarOverlayRenderer 雷达图元、边界甲板、危险形状与标签格式化分部。</summary>
public sealed partial class MechanicsRadarOverlayRenderer
{
    private static bool TryComputeIslandsAabb(RadarRenderSnapshot snapshot, out Vector2 min, out Vector2 max)
    {
        min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        var found = false;
        var ic = Math.Clamp(snapshot.IslandCount, 0, RadarRenderSnapshot.MaxIslands);
        for (var i = 0; i < ic; i++)
        {
            if (snapshot.Islands[i].Bounds.TryComputeAabb(out var bMin, out var bMax))
            {
                min = Vector2.Min(min, bMin);
                max = Vector2.Max(max, bMax);
                found = true;
            }
        }
        return found;
    }

    // 箭头采用屏幕尺寸并围绕玩家精确位置居中，缩放地图时保持可读，仅随雷达朝向旋转。
    internal static (Vector2 Tip, Vector2 Right, Vector2 Left)? ComputeSelfFacingArrow(
        in RadarCanvasTransform transform, Vector2 center, float facingRad)
    {
        if (!float.IsFinite(facingRad))
            return null;

        var forward = transform.WorldDirectionToScreen(facingRad);
        var scale = transform.DpiScale;
        var tip = center + forward * (6.0f * scale);
        var tail = center - forward * (3.8f * scale);
        var wing = new Vector2(-forward.Y, forward.X) * (3.8f * scale);
        return (tip, tail + wing, tail - wing);
    }

    internal static bool TryProjectFieldWaymark(
        in RadarCanvasTransform transform, in FieldWaymarkSnapshot waymarks, int slot, out Vector2 center)
    {
        center = default;
        if (!transform.IsValid || !waymarks.TryGet(slot, out var position) || !float.IsFinite(position.Y))
            return false;

        // 使用与角色相同的 XZ 投影。画布外的标点不吸附到边缘，以免误报位置。
        center = transform.WorldToScreen(position);
        return transform.IsScreenPointVisible(center);
    }

    private static void DrawFieldWaymarks(
        ImDrawListPtr drawList, in RadarCanvasTransform transform, in FieldWaymarkSnapshot waymarks)
    {
        if (waymarks.ActiveMask == 0)
            return;

        // 按游戏槽位顺序，圆形字母和方形数字共用红、黄、蓝、紫四色（ImGui ABGR）。
        const string labels = "ABCD1234";
        const uint background = 0xDA160F0Cu;
        var radius = MathF.Max(8f * transform.DpiScale, ImGui.GetFontSize() * 0.62f);
        var halfSize = new Vector2(radius);
        var stroke = 1.6f * transform.DpiScale;
        for (var slot = 0; slot < FieldWaymarkSnapshot.MaxSlots; slot++)
        {
            if (!TryProjectFieldWaymark(in transform, in waymarks, slot, out var center))
                continue;

            var color = (slot % 4) switch
            {
                0 => 0xFF7973FFu,
                1 => 0xFF59DEFFu,
                2 => 0xFFFFBE63u,
                _ => 0xFFFF92D5u
            };
            if (slot < (int)FieldWaymarkSlot.One)
            {
                drawList.AddCircleFilled(center, radius, background, 24);
                drawList.AddCircle(center, radius, color, 24, stroke);
            }
            else
            {
                var rounding = 2f * transform.DpiScale;
                drawList.AddRectFilled(center - halfSize, center + halfSize, background, rounding);
                drawList.AddRect(center - halfSize, center + halfSize, color, rounding, ImDrawFlags.None, stroke);
            }

            var label = labels.AsSpan(slot, 1);
            drawList.AddText(center - ImGui.CalcTextSize(label) * 0.5f, color, label);
        }
    }

    private static void DrawRadarSelfMarker(
        ImDrawListPtr drawList, in RadarCanvasTransform transform, in RadarEntityItem self, uint contrastBgCol)
    {
        var p = transform.WorldToScreen(self.PositionXZ);
        var scale = transform.DpiScale;
        var selfRingCol = ImGui.ColorConvertFloat4ToU32(UiColors.Highlight);
        var arrow = ComputeSelfFacingArrow(in transform, p, self.FacingRad)
            ?? ComputeSelfFacingArrow(in transform, p, MathF.PI);
        if (arrow is { } tri)
        {
            drawList.AddTriangle(tri.Tip, tri.Right, tri.Left, contrastBgCol, 1.8f * scale);
            drawList.AddTriangleFilled(tri.Tip, tri.Right, tri.Left, selfRingCol);
        }
    }

    /// <summary>东南西北四个方位标记在雷达画布内缩边框上的屏幕中心坐标。</summary>
    internal readonly record struct RadarCardinalPositions(Vector2 North, Vector2 East, Vector2 South, Vector2 West);

    /// <summary>纯函数：将世界东南西北四个方向投射到雷达画布内缩矩形四条边框上（北朝上时精确位于上/右/下/左边框正中）。</summary>
    internal static RadarCardinalPositions ComputeCardinalLabelPositions(in RadarCanvasTransform transform, float edgeInsetPx)
    {
        var safeInset = float.IsFinite(edgeInsetPx) && edgeInsetPx > 0f ? edgeInsetPx : 0f;
        var center = transform.CanvasCenter;
        var rx = MathF.Max(1f, (transform.ScreenSize.X * 0.5f) - safeInset);
        var ry = MathF.Max(1f, (transform.ScreenSize.Y * 0.5f) - safeInset);

        return new RadarCardinalPositions(
            North: ProjectDirectionToRectEdge(center, rx, ry, transform.WorldDirectionToScreen(new Vector2(0f, -1f))),
            East: ProjectDirectionToRectEdge(center, rx, ry, transform.WorldDirectionToScreen(new Vector2(1f, 0f))),
            South: ProjectDirectionToRectEdge(center, rx, ry, transform.WorldDirectionToScreen(new Vector2(0f, 1f))),
            West: ProjectDirectionToRectEdge(center, rx, ry, transform.WorldDirectionToScreen(new Vector2(-1f, 0f))));
    }

    private static Vector2 ProjectDirectionToRectEdge(Vector2 center, float halfW, float halfH, Vector2 dir)
    {
        var absX = MathF.Abs(dir.X);
        var absY = MathF.Abs(dir.Y);
        if (absX < 1e-6f && absY < 1e-6f)
            return new Vector2(center.X, center.Y - halfH);

        var tx = absX > 1e-6f ? halfW / absX : float.PositiveInfinity;
        var ty = absY > 1e-6f ? halfH / absY : float.PositiveInfinity;
        var t = MathF.Min(tx, ty);
        return center + (dir * t);
    }

    private static void DrawRadarCardinalLabels(ImDrawListPtr drawList, in RadarCanvasTransform transform, bool transparentBackground = false)
    {
        var scale = transform.DpiScale;
        var minCanvasSide = MathF.Min(transform.ScreenSize.X, transform.ScreenSize.Y);
        var northCap = MathF.Max(UiFont.SmallSize, minCanvasSide * 0.14f);
        var northSize = MathF.Min(northCap, MathF.Max(UiFont.TitleSize, 19f * scale));
        var otherSize = MathF.Min(MathF.Max(UiFont.TinySize, northSize - (2f * scale)), MathF.Max(UiFont.SectionSize, 15.5f * scale));
        var edgeInsetPx = MathF.Max(9f * scale, (northSize * 0.45f) + (2f * scale));
        if (transform.ScreenSize.X < edgeInsetPx * 4f || transform.ScreenSize.Y < edgeInsetPx * 4f)
            return;

        var pos = ComputeCardinalLabelPositions(in transform, edgeInsetPx);
        var otherCol = transparentBackground
            ? 0xEBFFFFFFu
            : ImGui.ColorConvertFloat4ToU32(UiColors.IslandText with { W = 0.86f });

        DrawCardinalGlyph(drawList, pos.East, EastLabel, otherSize, otherCol, bold: false, scale);
        DrawCardinalGlyph(drawList, pos.South, SouthLabel, otherSize, otherCol, bold: false, scale);
        DrawCardinalGlyph(drawList, pos.West, WestLabel, otherSize, otherCol, bold: false, scale);
        DrawCardinalGlyph(drawList, pos.North, NorthLabel, northSize, CardinalNorthCol, bold: true, scale);
    }

    private static void DrawCardinalGlyph(
        ImDrawListPtr drawList,
        Vector2 center,
        string text,
        float fontSize,
        uint color,
        bool bold,
        float scale)
    {
        const uint outlineCol = 0xD8000000u;
        var size = UiFont.MeasureScaled(text, fontSize);
        var pos = center - (size * 0.5f);
        var outlineStep = 1f;

        // 四向细暗影确保在透明背景、白框或红色危险区边缘都清晰可读。
        UiFont.DrawScaled(drawList, pos + new Vector2(-outlineStep, 0f), outlineCol, text, fontSize);
        UiFont.DrawScaled(drawList, pos + new Vector2(outlineStep, 0f), outlineCol, text, fontSize);
        UiFont.DrawScaled(drawList, pos + new Vector2(0f, -outlineStep), outlineCol, text, fontSize);
        UiFont.DrawScaled(drawList, pos + new Vector2(0f, outlineStep), outlineCol, text, fontSize);

        if (bold)
        {
            var boldStep = MathF.Max(1f, MathF.Round(1.25f * scale));
            UiFont.DrawScaled(drawList, pos + new Vector2(boldStep, 0f), color, text, fontSize);
        }

        UiFont.DrawScaled(drawList, pos, color, text, fontSize);
    }

    /// <summary>场地甲板视觉配色与线宽描述（纯托管数值，可无头测试）。</summary>
    internal readonly record struct ArenaDeckVisualStyle(
        uint ArenaFillCol,
        uint ArenaBorderCol,
        float BorderThickness,
        uint CollapsedFillCol,
        uint CollapsedBorderCol,
        uint ArenaBorderGlowCol = 0u,
        float BorderGlowThickness = 0f);

    /// <summary>计算 2D 战术雷达场地背景与轮廓配色；透明背景模式使用高对比黑底白框样式，危险态高亮场地边框为鲜红色。</summary>
    internal static ArenaDeckVisualStyle ComputeArenaDeckStyle(
        bool transparentBackground,
        bool hasIslands,
        float dpiScale,
        bool dangerHighlight = false)
    {
        var safeScale = float.IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;
        if (transparentBackground)
        {
            var baseThickness = MathF.Max(1.6f, 2.0f * safeScale);
            return new ArenaDeckVisualStyle(
                ArenaFillCol: TransparentArenaBackgroundCol,
                ArenaBorderCol: dangerHighlight ? ArenaDangerBorderCol : TransparentArenaBorderCol,
                BorderThickness: dangerHighlight ? MathF.Max(baseThickness, 2.6f * safeScale) : baseThickness,
                CollapsedFillCol: TransparentCollapsedIslandFillCol,
                CollapsedBorderCol: WorldDraw3D.PackColor(UiColors.Error with { W = 0.85f }),
                ArenaBorderGlowCol: dangerHighlight ? ArenaDangerBorderGlowCol : 0u,
                BorderGlowThickness: dangerHighlight ? 6.0f * safeScale : 0f);
        }

        var arenaOutline = WorldDraw3D.PackColor(UiColors.Mix(UiColors.IslandBorder, UiColors.Info, 0.25f) with { W = 0.85f });
        var arenaFill = WorldDraw3D.PackColor(new Vector4(0.11f, 0.14f, hasIslands ? 0.21f : 0.20f, hasIslands ? 0.92f : 0.36f));
        var collapsedFill = WorldDraw3D.PackColor(new Vector4(0.16f, 0.09f, 0.12f, 0.55f));
        var collapsedBorder = WorldDraw3D.PackColor(UiColors.Error with { W = 0.45f });
        var opaqueBaseThickness = MathF.Max(1.4f, 1.5f * safeScale);
        return new ArenaDeckVisualStyle(
            ArenaFillCol: arenaFill,
            ArenaBorderCol: dangerHighlight ? ArenaDangerBorderCol : arenaOutline,
            BorderThickness: dangerHighlight ? MathF.Max(opaqueBaseThickness, 2.6f * safeScale) : opaqueBaseThickness,
            CollapsedFillCol: collapsedFill,
            CollapsedBorderCol: collapsedBorder,
            ArenaBorderGlowCol: dangerHighlight ? ArenaDangerBorderGlowCol : 0u,
            BorderGlowThickness: dangerHighlight ? 6.0f * safeScale : 0f);
    }

    private struct RadarDrawListGeometryConsumer : IClippedGeometryConsumer
    {
        private readonly ImDrawListPtr _drawList;
        private readonly RadarCanvasTransform _transform;
        private readonly uint _fillCol;
        private readonly uint _strokeCol;
        private readonly float _strokeThickness;
        private readonly bool _drawFill;
        private readonly bool _drawStroke;

        public RadarDrawListGeometryConsumer(
            ImDrawListPtr drawList,
            in RadarCanvasTransform transform,
            uint fillCol,
            uint strokeCol,
            float strokeThickness,
            bool drawFill = true,
            bool drawStroke = true)
        {
            _drawList = drawList;
            _transform = transform;
            _fillCol = fillCol;
            _strokeCol = strokeCol;
            _strokeThickness = strokeThickness;
            _drawFill = drawFill;
            _drawStroke = drawStroke;
        }

        public readonly void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon)
        {
            if (!_drawFill || worldPolygon.Length < 3)
                return;

            var n = Math.Min(worldPolygon.Length, ArenaClipWorkspace.MaxPolygonVertices);
            Span<Vector2> pts = stackalloc Vector2[n];
            for (var i = 0; i < n; i++)
                pts[i] = _transform.WorldToScreen(worldPolygon[i]);

            _drawList.AddConvexPolyFilled(ref pts[0], n, _fillCol);
        }

        public readonly void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd)
        {
            if (!_drawStroke)
                return;

            _drawList.AddLine(
                _transform.WorldToScreen(worldStart),
                _transform.WorldToScreen(worldEnd),
                _strokeCol,
                _strokeThickness);
        }
    }

    /// <summary>
    /// 按 <c>ArenaFingerprint</c> 缓存的雷达场地底图凸多边形几何（预分配零堆分配缓冲，避免静态复杂场地每帧重复裁切）。
    /// </summary>
    internal sealed class RadarArenaClipCache
    {
        private const int MaxPolygons = 512;
        private const int MaxVertices = 8192;

        private readonly int[] _polyOffsets = new int[MaxPolygons];
        private readonly int[] _polyCounts = new int[MaxPolygons];
        private readonly Vector2[] _vertices = new Vector2[MaxVertices];
        private int _polyCount;
        private int _vertexCount;
        private ulong _cachedFingerprint;
        private bool _hasCache;
        private bool _overflowed;

        public long HitCount { get; private set; }
        public long MissCount { get; private set; }
        public ulong CachedFingerprint => _cachedFingerprint;
        public int CachedPolygonCount => _polyCount;

        public void Reset()
        {
            _polyCount = 0;
            _vertexCount = 0;
            _cachedFingerprint = 0UL;
            _hasCache = false;
            _overflowed = false;
            HitCount = 0;
            MissCount = 0;
        }

        public bool TryPrepare(in ArenaBounds bounds, ulong fingerprint, ArenaClipWorkspace clipWorkspace)
        {
            var key = fingerprint != 0UL ? fingerprint : ArenaTopologyResolver.ComputeArenaFingerprint(in bounds);
            if (_hasCache && _cachedFingerprint == key)
            {
                if (_overflowed)
                    return false;
                HitCount++;
                return true;
            }

            MissCount++;
            _cachedFingerprint = key;
            _hasCache = true;
            _polyCount = 0;
            _vertexCount = 0;
            _overflowed = false;

            var collector = new CachePolygonConsumer(this);
            ArenaShapeClipper.EmitArenaDeckFill(in bounds, clipWorkspace, ref collector);
            return !_overflowed;
        }

        public void ReplayFill(ImDrawListPtr drawList, in RadarCanvasTransform transform, uint fillCol)
        {
            Span<Vector2> pts = stackalloc Vector2[ArenaClipWorkspace.MaxPolygonVertices];
            for (var p = 0; p < _polyCount; p++)
            {
                var offset = _polyOffsets[p];
                var count = _polyCounts[p];
                if (count < 3)
                    continue;
                var n = Math.Min(count, ArenaClipWorkspace.MaxPolygonVertices);
                for (var i = 0; i < n; i++)
                    pts[i] = transform.WorldToScreen(_vertices[offset + i]);
                drawList.AddConvexPolyFilled(ref pts[0], n, fillCol);
            }
        }

        public ReadOnlySpan<Vector2> GetPolygon(int index) =>
            _vertices.AsSpan(_polyOffsets[index], _polyCounts[index]);

        private void AddPolygon(ReadOnlySpan<Vector2> worldPolygon)
        {
            if (_overflowed || worldPolygon.Length < 3)
                return;
            if (_polyCount >= MaxPolygons || _vertexCount + worldPolygon.Length > MaxVertices)
            {
                _overflowed = true;
                return;
            }

            _polyOffsets[_polyCount] = _vertexCount;
            _polyCounts[_polyCount] = worldPolygon.Length;
            worldPolygon.CopyTo(_vertices.AsSpan(_vertexCount, worldPolygon.Length));
            _vertexCount += worldPolygon.Length;
            _polyCount++;
        }

        private struct CachePolygonConsumer(RadarArenaClipCache owner) : IClippedGeometryConsumer
        {
            public readonly void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon) =>
                owner.AddPolygon(worldPolygon);

            public readonly void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd) { }
        }
    }

    private static void DrawRadarBoundsFill(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        in ArenaBounds bounds,
        uint fillCol,
        ArenaClipWorkspace? clipWorkspace,
        RadarArenaClipCache? arenaClipCache = null,
        ulong arenaFingerprint = 0UL)
    {
        switch (bounds.Kind)
        {
            case ArenaBoundsKind.Circle:
            {
                var c = transform.WorldToScreen(bounds.Center);
                var r = MathF.Max(3f, bounds.Param1 * transform.PixelsPerYalm);
                drawList.AddCircleFilled(c, r, fillCol, ArenaShapeClipper.ArenaCircleSegments);
                break;
            }
            case ArenaBoundsKind.Rect:
            {
                bounds.GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                drawList.AddQuadFilled(
                    transform.WorldToScreen(v0),
                    transform.WorldToScreen(v1),
                    transform.WorldToScreen(v2),
                    transform.WorldToScreen(v3),
                    fillCol);
                break;
            }
            case ArenaBoundsKind.ConvexPolygon:
            {
                var verts = bounds.Vertices;
                if (!verts.IsDefaultOrEmpty && verts.Length >= 3)
                {
                    var n = Math.Min(verts.Length, ArenaClipWorkspace.MaxPolygonVertices);
                    Span<Vector2> pts = stackalloc Vector2[n];
                    for (var i = 0; i < n; i++)
                        pts[i] = transform.WorldToScreen(verts[i]);
                    drawList.AddConvexPolyFilled(ref pts[0], n, fillCol);
                }
                break;
            }
            case ArenaBoundsKind.Composite:
            case ArenaBoundsKind.ComplexPolygon:
            {
                if (clipWorkspace is not null)
                {
                    drawList.Flags &= ~ImDrawListFlags.AntiAliasedFill;
                    if (arenaClipCache is not null && arenaClipCache.TryPrepare(in bounds, arenaFingerprint, clipWorkspace))
                    {
                        arenaClipCache.ReplayFill(drawList, in transform, fillCol);
                    }
                    else
                    {
                        var fillConsumer = new RadarDrawListGeometryConsumer(drawList, in transform, fillCol, 0u, 0f, drawFill: true, drawStroke: false);
                        ArenaShapeClipper.EmitArenaDeckFill(in bounds, clipWorkspace, ref fillConsumer);
                    }
                }
                else if (bounds.TryComputeAabb(out var min, out var max))
                {
                    var p0 = transform.WorldToScreen(min);
                    var p1 = transform.WorldToScreen(new Vector2(max.X, min.Y));
                    var p2 = transform.WorldToScreen(max);
                    var p3 = transform.WorldToScreen(new Vector2(min.X, max.Y));
                    drawList.AddQuadFilled(p0, p1, p2, p3, fillCol);
                }
                break;
            }
        }
    }

    private static void DrawRadarBoundsStroke(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        in ArenaBounds bounds,
        uint borderCol,
        float thickness)
    {
        switch (bounds.Kind)
        {
            case ArenaBoundsKind.Circle:
            {
                var c = transform.WorldToScreen(bounds.Center);
                var r = MathF.Max(3f, bounds.Param1 * transform.PixelsPerYalm);
                drawList.AddCircle(c, r, borderCol, ArenaShapeClipper.ArenaCircleSegments, thickness);
                break;
            }
            case ArenaBoundsKind.Rect:
            {
                bounds.GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                drawList.AddQuad(
                    transform.WorldToScreen(v0),
                    transform.WorldToScreen(v1),
                    transform.WorldToScreen(v2),
                    transform.WorldToScreen(v3),
                    borderCol,
                    thickness);
                break;
            }
            case ArenaBoundsKind.ConvexPolygon:
            {
                var verts = bounds.Vertices;
                if (!verts.IsDefaultOrEmpty && verts.Length >= 3)
                    DrawClosedWorldRing(drawList, in transform, verts.AsSpan(), borderCol, thickness);
                break;
            }
            case ArenaBoundsKind.Composite:
            {
                var parts = bounds.Holes;
                for (var i = 0; i < parts.Length; i++)
                    DrawRadarBoundsStroke(drawList, in transform, parts[i], borderCol, thickness);
                break;
            }
            case ArenaBoundsKind.ComplexPolygon when bounds.ComplexPolygon is { } complex:
            {
                var partCount = complex.PartCount;
                for (var i = 0; i < partCount; i++)
                {
                    var ring = complex.GetPartVertices(i, out _);
                    if (ring.Length >= 3)
                        DrawClosedWorldRing(drawList, in transform, ring, borderCol, thickness);
                }
                break;
            }
        }
    }

    private static void DrawClosedWorldRing(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        ReadOnlySpan<Vector2> ring,
        uint color,
        float thickness)
    {
        var n = ring.Length;
        if (n < 3)
            return;

        if (n <= 64)
        {
            Span<Vector2> pts = stackalloc Vector2[n];
            for (var i = 0; i < n; i++)
                pts[i] = transform.WorldToScreen(ring[i]);
            drawList.AddPolyline(ref pts[0], n, color, ImDrawFlags.Closed, thickness);
            return;
        }

        for (var i = 0; i < n; i++)
        {
            drawList.AddLine(
                transform.WorldToScreen(ring[i]),
                transform.WorldToScreen(ring[(i + 1) % n]),
                color,
                thickness);
        }
    }

    private static void DrawBossHitboxClipped(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot,
        in RadarEntityItem ent,
        bool hasIslands,
        int islandCount,
        bool anyWalkableIsland,
        bool hasArena,
        in ArenaBounds arenaLocal,
        in ArenaBounds learnedLocal,
        ArenaClipWorkspace clipWorkspace,
        uint bossCol,
        uint bossCenterCol,
        float scale)
    {
        var radiusYalms = MathF.Max(ent.HitboxRadius, transform.PixelsToWorldLength(4f));
        var strokeConsumer = new RadarDrawListGeometryConsumer(drawList, in transform, 0u, bossCol, 1.8f, drawFill: false, drawStroke: true);
        var centerInside = false;

        if (hasIslands)
        {
            for (var k = 0; k < islandCount; k++)
            {
                ref readonly var island = ref snapshot.Islands[k];
                if (anyWalkableIsland && !island.IsWalkableNow)
                    continue;
                if (island.Bounds.IsUnbounded)
                    continue;

                var islandBounds = island.Bounds;
                ArenaShapeClipper.ClipCircleStroke(in islandBounds, ent.PositionXZ, radiusYalms, clipWorkspace, ref strokeConsumer);
                if (!centerInside && islandBounds.ContainsRawPoint(ent.PositionXZ))
                    centerInside = true;
            }
        }
        else if (hasArena)
        {
            ArenaShapeClipper.ClipCircleStroke(in arenaLocal, ent.PositionXZ, radiusYalms, clipWorkspace, ref strokeConsumer);
            centerInside = arenaLocal.ContainsRawPoint(ent.PositionXZ);
        }
        else
        {
            ArenaShapeClipper.ClipCircleStroke(in learnedLocal, ent.PositionXZ, radiusYalms, clipWorkspace, ref strokeConsumer);
            centerInside = learnedLocal.ContainsRawPoint(ent.PositionXZ);
        }

        if (centerInside)
            drawList.AddCircleFilled(transform.WorldToScreen(ent.PositionXZ), 2.5f * scale, bossCenterCol, 8);
    }

    /// <summary>按剩余结算时间划分危险区紧迫度分桶（0=最紧急、1=中等、2=远期）。</summary>
    internal static int ComputeHazardUrgencyBucket(float remainingSec)
        => remainingSec < 1.5f ? 0 : remainingSec < 4.0f ? 1 : 2;

    /// <summary>纯平无描边危险区按紧迫度分桶计算的填充不透明度。</summary>
    internal static float ComputeHazardFillAlpha(float remainingSec)
        => ComputeHazardUrgencyBucket(remainingSec) switch
        {
            0 => 0x9E / 255f,
            1 => 0x80 / 255f,
            _ => 0x40 / 255f,
        };

    /// <summary>纯平无描边危险区按紧迫度分桶计算的填充颜色（ImGui ABGR）。</summary>
    internal static uint ComputeHazardFillColor(float remainingSec)
        => ComputeHazardUrgencyBucket(remainingSec) switch
        {
            0 => HazardFillUrgentCol,
            1 => HazardFillNormalCol,
            _ => HazardFillFutureCol,
        };

    private struct RadarUnionFillConsumer : IClippedGeometryConsumer
    {
        private readonly ImDrawListPtr _drawList;
        private readonly RadarCanvasTransform _transform;
        private readonly uint _fillCol;
        private readonly int _groupId;
        private readonly ArenaClipWorkspace _workspace;

        public RadarUnionFillConsumer(
            ImDrawListPtr drawList,
            in RadarCanvasTransform transform,
            uint fillCol,
            int groupId,
            ArenaClipWorkspace workspace)
        {
            _drawList = drawList;
            _transform = transform;
            _fillCol = fillCol;
            _groupId = groupId;
            _workspace = workspace;
        }

        public readonly void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon)
        {
            var leafConsumer = new RadarDrawListGeometryConsumer(_drawList, in _transform, _fillCol, 0u, 0f, drawFill: true, drawStroke: false);
            ArenaShapeClipper.EmitUnionConvexFill(worldPolygon, _groupId, _workspace, ref leafConsumer, _fillCol);
        }

        public readonly void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd) { }
    }

    private struct RadarOuterEdgeFringeConsumer : IOuterEdgeConsumer
    {
        private readonly ImDrawListPtr _drawList;
        private readonly RadarCanvasTransform _transform;
        private readonly Vector2 _whiteUv;
        private readonly float _featherPx;

        public RadarOuterEdgeFringeConsumer(
            ImDrawListPtr drawList,
            in RadarCanvasTransform transform,
            Vector2 whiteUv,
            float featherPx)
        {
            _drawList = drawList;
            _transform = transform;
            _whiteUv = whiteUv;
            _featherPx = featherPx;
        }

        public readonly void AcceptOuterEdge(Vector2 worldStart, Vector2 worldEnd, uint color)
        {
            if ((color >> 24) == 0u)
                return;

            var s0 = _transform.WorldToScreen(worldStart);
            var s1 = _transform.WorldToScreen(worldEnd);
            var d = s1 - s0;
            var lenSq = d.LengthSquared();
            if (lenSq < 1e-4f)
                return;

            var invLen = 1f / MathF.Sqrt(lenSq);
            // 世界 XZ CCW 与屏幕变换组合后，右侧法线 (d.Y, -d.X) 恒指向多边形外侧。
            var sn = new Vector2(d.Y * invLen, -d.X * invLen);
            var o0 = s0 + (sn * _featherPx);
            var o1 = s1 + (sn * _featherPx);
            var transparent = color & 0x00FFFFFFu;

            _drawList.PrimReserve(6, 4);
            var vtx = _drawList.VtxCurrentIdx;
            _drawList.PrimWriteVtx(s0, _whiteUv, color);
            _drawList.PrimWriteVtx(s1, _whiteUv, color);
            _drawList.PrimWriteVtx(o1, _whiteUv, transparent);
            _drawList.PrimWriteVtx(o0, _whiteUv, transparent);
            _drawList.PrimWriteIdx((ushort)vtx);
            _drawList.PrimWriteIdx((ushort)(vtx + 1));
            _drawList.PrimWriteIdx((ushort)(vtx + 2));
            _drawList.PrimWriteIdx((ushort)vtx);
            _drawList.PrimWriteIdx((ushort)(vtx + 2));
            _drawList.PrimWriteIdx((ushort)(vtx + 3));
        }
    }

    private static void DrawCoveredOuterEdgeAntialias(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        ArenaClipWorkspace clipWorkspace)
    {
        var consumer = new RadarOuterEdgeFringeConsumer(drawList, in transform, ImGui.GetFontTexUvWhitePixel(), featherPx: 1.0f);
        ArenaShapeClipper.EmitCoveredOuterEdgeSegments(clipWorkspace, ref consumer);
    }

    private static void DrawHazardFillMerged(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        in ArenaBounds arena,
        in HazardPrimitive prim,
        int groupId,
        ArenaClipWorkspace clipWorkspace,
        uint fillCol)
    {
        var unionConsumer = new RadarUnionFillConsumer(drawList, in transform, fillCol, groupId, clipWorkspace);
        ArenaShapeClipper.ClipHazard(in arena, in prim, clipWorkspace, ref unionConsumer, emitStroke: false);
    }

    private static void DrawLineOfSightBlockersClipped(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        in ArenaBounds arena,
        in HazardPrimitive prim,
        ArenaClipWorkspace clipWorkspace)
    {
        if (prim.Kind != HazardKind.LineOfSight)
            return;

        const uint shadowFill = 0x554CE0A0u;
        const uint shadowStroke = 0xCC4CE0A0u;
        const uint blockerFill = 0xAA8A9BA8u;
        const uint blockerStroke = 0xFFE6EEF2u;
        var shadowConsumer = new RadarDrawListGeometryConsumer(drawList, in transform, shadowFill, shadowStroke, 1.0f);
        var blockerConsumer = new RadarDrawListGeometryConsumer(drawList, in transform, blockerFill, blockerStroke, 1.2f);
        var blockerCount = Math.Min((int)prim.LoSBlockerCount, LineOfSightShelterSpec.MaxBlockers);
        var blockers = prim.LoSBlockers;
        Span<Vector2> circleVerts = stackalloc Vector2[16];
        for (var b = 0; b < blockerCount; b++)
        {
            var blocker = blockers[b];
            if (!float.IsFinite(blocker.CenterXZ.X) || !float.IsFinite(blocker.CenterXZ.Y) || blocker.RadiusYalms <= 0.05f)
                continue;

            ArenaShapeClipper.ClipLineOfSightShadow(in arena, in prim, in blocker, clipWorkspace, ref shadowConsumer);

            for (var s = 0; s < 16; s++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * s / 16f);
                circleVerts[s] = blocker.CenterXZ + new Vector2(cos * blocker.RadiusYalms, sin * blocker.RadiusYalms);
            }
            ArenaShapeClipper.ClipConvexPolygon(in arena, circleVerts, clipWorkspace, ref blockerConsumer);
            for (var s = 0; s < 16; s++)
                ArenaShapeClipper.ClipStrokeSegment(in arena, circleVerts[s], circleVerts[(s + 1) % 16], clipWorkspace, ref blockerConsumer);
        }
    }

    private static void DrawRadarTransitionSegment(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 prevWorld,
        in TrajectorySegment seg,
        uint walkCol,
        float walkThick)
    {
        var scale = transform.DpiScale;
        var pStart = transform.WorldToScreen(seg.StartXZ);
        var pEnd = transform.WorldToScreen(seg.EndXZ);

        if (Vector2.DistanceSquared(prevWorld, seg.StartXZ) > 0.09f)
            drawList.AddLine(transform.WorldToScreen(prevWorld), pStart, walkCol, walkThick);

        switch (seg.MoveMode)
        {
            case TrajectoryMoveMode.JumpPad:
            {
                var goldCol = WorldDraw3D.PackColor(new Vector4(0xFC / 255f, 0xD3 / 255f, 0x4D / 255f, 0.95f));
                drawList.AddCircle(pStart, 5.5f * scale, goldCol, 16, 1.8f * scale);
                DrawRadarChevronGlyph(drawList, pStart, 3.2f * scale, rising: true, goldCol, 1.6f * scale);
                DrawScreenQuadraticArcDotted(drawList, pStart, pEnd, goldCol, 2.0f * scale, scale);
                drawList.AddCircle(pEnd, 4.2f * scale, goldCol, 14, 1.5f * scale);
                break;
            }
            case TrajectoryMoveMode.Portal:
            {
                var violetCol = WorldDraw3D.PackColor(new Vector4(0xC0 / 255f, 0x84 / 255f, 0xFC / 255f, 0.95f));
                drawList.AddCircle(pStart, 5.5f * scale, violetCol, 16, 1.8f * scale);
                drawList.AddCircle(pStart, 3.0f * scale, violetCol, 12, 1.2f * scale);
                DrawScreenDashedLine(drawList, pStart, pEnd, violetCol, 1.8f * scale, 8.0f * scale);
                drawList.AddCircle(pEnd, 4.8f * scale, violetCol, 16, 1.6f * scale);
                break;
            }
            case TrajectoryMoveMode.Interact:
            {
                var mintCol = WorldDraw3D.PackColor(new Vector4(0x2D / 255f, 0xD4 / 255f, 0xBF / 255f, 0.95f));
                drawList.AddCircle(pStart, 5.6f * scale, mintCol, 16, 1.7f * scale);
                drawList.AddCircle(pStart, 3.2f * scale, mintCol, 4, 1.5f * scale);
                break;
            }
            case TrajectoryMoveMode.StateZone:
            {
                var isDrop = (seg.Flags & TrajectorySegmentFlags.IsStateDropAction) != 0
                    || seg.ActionMeta.Tag is TraversalActionTag.ExitLevitate or TraversalActionTag.EnterSubmerge;
                var stateCol = WorldDraw3D.PackColor(isDrop
                    ? new Vector4(0xF5 / 255f, 0x9E / 255f, 0x0B / 255f, 0.95f)
                    : new Vector4(0x38 / 255f, 0xBD / 255f, 0xF8 / 255f, 0.95f));
                drawList.AddCircle(pStart, 5.5f * scale, stateCol, 16, 1.7f * scale);
                DrawRadarChevronGlyph(drawList, pStart, 3.2f * scale, rising: !isDrop, stateCol, 1.6f * scale);
                break;
            }
            case TrajectoryMoveMode.DutyAction:
            {
                var isDrop = (seg.Flags & TrajectorySegmentFlags.IsStateDropAction) != 0
                    || seg.ActionMeta.Tag is TraversalActionTag.ExitLevitate or TraversalActionTag.EnterSubmerge;
                var col = WorldDraw3D.PackColor(isDrop
                    ? new Vector4(0xF5 / 255f, 0x9E / 255f, 0x0B / 255f, 0.95f)
                    : new Vector4(0x38 / 255f, 0xBD / 255f, 0xF8 / 255f, 0.95f));
                drawList.AddCircle(pStart, 5.2f * scale, col, 16, 1.7f * scale);
                drawList.AddCircleFilled(pStart, 2.5f * scale, col, 10);
                break;
            }
        }
    }

    private static void DrawRadarChevronGlyph(ImDrawListPtr drawList, Vector2 center, float sizePx, bool rising, uint color, float thickness)
    {
        var dy = rising ? -sizePx * 0.55f : sizePx * 0.55f;
        var tip = new Vector2(center.X, center.Y + dy);
        var left = new Vector2(center.X - sizePx, center.Y - dy);
        var right = new Vector2(center.X + sizePx, center.Y - dy);
        drawList.AddLine(left, tip, color, thickness);
        drawList.AddLine(tip, right, color, thickness);
    }

    private static void DrawScreenQuadraticArcDotted(ImDrawListPtr drawList, Vector2 start, Vector2 end, uint color, float thickness, float dpiScale)
    {
        var delta = end - start;
        var len = delta.Length();
        if (!float.IsFinite(len) || len < 2f)
            return;

        var perp = new Vector2(-delta.Y / len, delta.X / len);
        var bow = Math.Clamp(len * 0.22f, 10f * dpiScale, 28f * dpiScale);
        var control = ((start + end) * 0.5f) + (perp * bow);

        const int segs = 14;
        const float inv = 1f / segs;
        for (var i = 0; i < segs; i++)
        {
            var t0 = i * inv;
            var t1 = MathF.Min(1f, t0 + (inv * 0.62f));
            var p0 = EvalQuadBezier(start, control, end, t0);
            var p1 = EvalQuadBezier(start, control, end, t1);
            drawList.AddLine(p0, p1, color, thickness);
        }
    }

    private static Vector2 EvalQuadBezier(Vector2 p0, Vector2 p1, Vector2 p2, float t)
    {
        var mt = 1f - t;
        return (mt * mt * p0) + (2f * mt * t * p1) + (t * t * p2);
    }

    private static void DrawRadarInPlaceDutyBadge(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot,
        in TrajectorySegment seg,
        in TraversalGuideTagCache tags)
    {
        Span<char> tagScratch = stackalloc char[32];
        var tag = tags.ResolveTag(in seg, tagScratch);
        var remSec = seg.DeadlineSec > 0f && float.IsFinite(seg.DeadlineSec)
            ? MathF.Max(0f, seg.DeadlineSec - snapshot.NowSec)
            : (float.IsFinite(snapshot.EarliestThreatSec) ? MathF.Max(0f, snapshot.EarliestThreatSec - snapshot.NowSec) : float.NaN);
        var showRem = float.IsFinite(remSec) && remSec <= 3.0f ? remSec : float.NaN;

        Span<char> buf = stackalloc char[40];
        var len = WorldDraw3D.FormatActionBadgeText(tag, showRem, buf);
        if (len <= 0)
            return;

        var text = buf[..len];
        var textSize = ImGui.CalcTextSize(text);
        var scale = transform.DpiScale;
        var padX = 8f * scale;
        var padY = 4f * scale;
        var pillW = textSize.X + (padX * 2f);
        var pillH = textSize.Y + (padY * 2f);
        var centerX = (transform.CanvasMin.X + transform.CanvasMax.X) * 0.5f;
        var min = new Vector2(centerX - (pillW * 0.5f), transform.CanvasMin.Y + (26f * scale));
        var max = new Vector2(min.X + pillW, min.Y + pillH);

        var isDrop = (seg.Flags & TrajectorySegmentFlags.IsStateDropAction) != 0
            || seg.ActionMeta.Tag is TraversalActionTag.ExitLevitate or TraversalActionTag.EnterSubmerge;
        var accentCol = WorldDraw3D.PackColor(isDrop
            ? new Vector4(0xF5 / 255f, 0x9E / 255f, 0x0B / 255f, 0.96f)
            : new Vector4(0x38 / 255f, 0xBD / 255f, 0xF8 / 255f, 0.96f));
        var bgCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.05f, 0.07f, 0.11f, 0.90f));
        var textCol = ImGui.ColorConvertFloat4ToU32(UiColors.IslandText);

        var rounding = pillH * 0.5f;
        drawList.AddRectFilled(min, max, bgCol, rounding);
        drawList.AddRect(min, max, accentCol, rounding, ImDrawFlags.None, 1.5f * scale);
        drawList.AddText(new Vector2(min.X + padX, min.Y + padY), textCol, text);
    }

    private static void DrawHazardShape(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        in HazardPrimitive prim,
        uint fillCol)
    {
        if (!float.IsFinite(prim.Origin.X) || !float.IsFinite(prim.Origin.Y))
            return;

        var pxPerYalm = transform.PixelsPerYalm;
        switch (prim.Kind)
        {
            case HazardKind.Circle:
            {
                var center = transform.WorldToScreen(prim.Origin);
                var radiusPx = MathF.Max(2f, prim.Param1 * pxPerYalm);
                drawList.AddCircleFilled(center, radiusPx, fillCol, 28);
                break;
            }
            case HazardKind.Donut:
            {
                const int segs = 32;
                var center = transform.WorldToScreen(prim.Origin);
                var outer = MathF.Max(2f, prim.Param1 * pxPerYalm);
                var inner = Math.Clamp(prim.Param2 * pxPerYalm, 0f, outer);
                if (inner <= 0.5f)
                {
                    drawList.AddCircleFilled(center, outer, fillCol, segs);
                    break;
                }

                Span<Vector2> outerPts = stackalloc Vector2[segs + 1];
                Span<Vector2> innerPts = stackalloc Vector2[segs + 1];
                for (var s = 0; s <= segs; s++)
                {
                    var ang = (MathF.Tau * s) / segs;
                    var dir = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
                    outerPts[s] = center + (dir * outer);
                    innerPts[s] = center + (dir * inner);
                    if (s > 0)
                        drawList.AddQuadFilled(innerPts[s - 1], outerPts[s - 1], outerPts[s], innerPts[s], fillCol);
                }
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
                }
                break;
            }
            case HazardKind.Rect:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(prim.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                DrawRectQuad(drawList, in transform, prim.Origin, fwd, right, prim.Param1, prim.Param3, prim.Param2, fillCol, 0u, drawStroke: false);
                break;
            }
            case HazardKind.Cross:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(prim.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var len = prim.Param1;
                var hw = prim.Param2;
                DrawRectQuad(drawList, in transform, prim.Origin, fwd, right, len, len, hw, fillCol, 0u, drawStroke: false);
                DrawRectQuad(drawList, in transform, prim.Origin, right, fwd, len, len, hw, fillCol, 0u, drawStroke: false);
                break;
            }
            case HazardKind.Capsule:
            {
                if (!float.IsFinite(prim.SecondaryPoint.X) || !float.IsFinite(prim.SecondaryPoint.Y) || !float.IsFinite(prim.Param1))
                    break;
                var delta = prim.SecondaryPoint - prim.Origin;
                var len = delta.Length();
                if (len < 1e-3f)
                {
                    var c = transform.WorldToScreen(prim.Origin);
                    var r = MathF.Max(2f, prim.Param1 * pxPerYalm);
                    drawList.AddCircleFilled(c, r, fillCol, 16);
                    break;
                }
                const int capSegs = 8;
                var radius = MathF.Max(0.1f, prim.Param1);
                var dir = delta / len;
                var right = new Vector2(dir.Y, -dir.X);
                Span<Vector2> contour = stackalloc Vector2[(capSegs + 1) * 2];
                var idx = 0;
                for (var s = 0; s <= capSegs; s++)
                {
                    var ang = -MathF.PI * 0.5f + (MathF.PI * s / capSegs);
                    var offset = (dir * (MathF.Cos(ang) * radius)) + (right * (MathF.Sin(ang) * radius));
                    contour[idx++] = transform.WorldToScreen(prim.SecondaryPoint + offset);
                }
                for (var s = 0; s <= capSegs; s++)
                {
                    var ang = MathF.PI * 0.5f + (MathF.PI * s / capSegs);
                    var offset = (dir * (MathF.Cos(ang) * radius)) + (right * (MathF.Sin(ang) * radius));
                    contour[idx++] = transform.WorldToScreen(prim.Origin + offset);
                }
                drawList.AddConvexPolyFilled(ref contour[0], idx, fillCol);
                break;
            }
            case HazardKind.Polygon when prim.VertexCount >= 3:
            {
                Span<Vector2> pts = stackalloc Vector2[8];
                var n = Math.Min((int)prim.VertexCount, 8);
                var valid = true;
                for (var v = 0; v < n; v++)
                {
                    var pv = prim.PolygonVertices[v];
                    if (!float.IsFinite(pv.X) || !float.IsFinite(pv.Y))
                    {
                        valid = false;
                        break;
                    }
                    pts[v] = transform.WorldToScreen(pv);
                }
                if (valid)
                    drawList.AddConvexPolyFilled(ref pts[0], n, fillCol);
                break;
            }
            case HazardKind.LineOfSight:
            {
                var maxRange = MathF.Max(0.5f, prim.Param1);
                if (prim.LoSMode == LineOfSightMode.Rect)
                {
                    var fwd = HazardPrimitive.DirectionFromFacing(prim.FacingRadians);
                    var right = new Vector2(fwd.Y, -fwd.X);
                    var hw = prim.Param2 > 0f ? prim.Param2 : maxRange;
                    DrawRectQuad(drawList, in transform, prim.Origin, fwd, right, maxRange, 0f, hw, fillCol, 0u, drawStroke: false);
                }
                else
                {
                    var center = transform.WorldToScreen(prim.Origin);
                    var radiusPx = MathF.Max(2f, maxRange * pxPerYalm);
                    drawList.AddCircleFilled(center, radiusPx, fillCol, 32);
                }

                // 绘制存活遮挡体及其后方安全阴影区（青绿色半透明覆盖，便于 2D 雷达直观辨识掩体）。
                const uint ShadowFill = 0x554CE0A0u;
                const uint ShadowStroke = 0xCC4CE0A0u;
                const uint BlockerFill = 0xAA8A9BA8u;
                const uint BlockerStroke = 0xFFE6EEF2u;
                var blockerCount = Math.Min((int)prim.LoSBlockerCount, LineOfSightShelterSpec.MaxBlockers);
                var blockers = prim.LoSBlockers;
                var rectDir = prim.LoSMode == LineOfSightMode.Rect ? HazardPrimitive.DirectionFromFacing(prim.FacingRadians) : Vector2.Zero;
                var rectRight = new Vector2(rectDir.Y, -rectDir.X);
                const int segs = 6;
                Span<Vector2> innerPts = stackalloc Vector2[segs + 1];
                Span<Vector2> outerPts = stackalloc Vector2[segs + 1];
                for (var b = 0; b < blockerCount; b++)
                {
                    var blocker = blockers[b];
                    if (!float.IsFinite(blocker.CenterXZ.X) || !float.IsFinite(blocker.CenterXZ.Y) || blocker.RadiusYalms <= 0.05f)
                        continue;

                    if (prim.LoSMode == LineOfSightMode.Rect)
                    {
                        var startOffset = prim.LoSSafeInsideHitbox ? -blocker.RadiusYalms : 0.1f;
                        var shadowOrigin = blocker.CenterXZ + (rectDir * startOffset);
                        var shadowLen = MathF.Max(0.5f, maxRange + blocker.RadiusYalms);
                        DrawRectQuad(drawList, in transform, shadowOrigin, rectDir, rectRight, shadowLen, 0f, blocker.RadiusYalms, ShadowFill, ShadowStroke);
                    }
                    else
                    {
                        var toB = blocker.CenterXZ - prim.Origin;
                        var distB = toB.Length();
                        if (distB > blocker.RadiusYalms + 1e-3f)
                        {
                            var angleToB = MathF.Atan2(toB.X, toB.Y);
                            var halfAngle = MathF.Asin(Math.Clamp(blocker.RadiusYalms / distB, 0f, 1f));
                            var innerR = prim.LoSSafeInsideHitbox ? MathF.Max(0f, distB - blocker.RadiusYalms) : (distB + 0.1f);
                            var outerR = MathF.Max(innerR + 0.5f, maxRange);
                            for (var s = 0; s <= segs; s++)
                            {
                                var ang = angleToB + halfAngle * ((2f * s / segs) - 1f);
                                var dir = HazardPrimitive.DirectionFromFacing(ang);
                                innerPts[s] = transform.WorldToScreen(prim.Origin + (dir * innerR));
                                outerPts[s] = transform.WorldToScreen(prim.Origin + (dir * outerR));
                                if (s > 0)
                                    drawList.AddQuadFilled(innerPts[s - 1], outerPts[s - 1], outerPts[s], innerPts[s], ShadowFill);
                            }
                            drawList.AddPolyline(ref innerPts[0], segs + 1, ShadowStroke, ImDrawFlags.None, 1.0f);
                            drawList.AddPolyline(ref outerPts[0], segs + 1, ShadowStroke, ImDrawFlags.None, 1.0f);
                            drawList.AddLine(innerPts[0], outerPts[0], ShadowStroke, 1.0f);
                            drawList.AddLine(innerPts[segs], outerPts[segs], ShadowStroke, 1.0f);
                        }
                    }

                    var bc = transform.WorldToScreen(blocker.CenterXZ);
                    var br = MathF.Max(2f, blocker.RadiusYalms * pxPerYalm);
                    drawList.AddCircleFilled(bc, br, BlockerFill, 16);
                    drawList.AddCircle(bc, br, BlockerStroke, 16, 1.2f);
                }
                break;
            }
            default:
            {
                var center = transform.WorldToScreen(prim.Origin);
                var radiusPx = MathF.Max(2f, prim.Param1 * pxPerYalm);
                drawList.AddCircleFilled(center, radiusPx, fillCol, 20);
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
        uint strokeCol,
        bool drawStroke = true)
    {
        var front = origin + (fwd * frontLen);
        var back = origin - (fwd * backLen);
        var p0 = transform.WorldToScreen(front - (right * halfWidth));
        var p1 = transform.WorldToScreen(front + (right * halfWidth));
        var p2 = transform.WorldToScreen(back + (right * halfWidth));
        var p3 = transform.WorldToScreen(back - (right * halfWidth));
        drawList.AddQuadFilled(p0, p1, p2, p3, fillCol);
        if (drawStroke)
            drawList.AddQuad(p0, p1, p2, p3, strokeCol, 1.2f);
    }

    private static void DrawRadarKnockbacks(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot,
        bool showArrows)
    {
        var count = Math.Clamp(snapshot.KnockbackCount, 0, RadarRenderSnapshot.MaxKnockbacks);
        if (count <= 0)
            return;

        var safeCol = WorldDraw3D.PackColor(UiColors.Warning with { W = 0.92f });
        var unblockableCol = WorldDraw3D.PackColor(new Vector4(0xEA / 255f, 0x58 / 255f, 0x0C / 255f, 0.95f));
        var dangerCol = WorldDraw3D.PackColor(new Vector4(0xFB / 255f, 0x71 / 255f, 0x85 / 255f, 0.95f));
        var refCol = WorldDraw3D.PackColor(UiColors.Warning with { W = 0.42f });
        var from = transform.WorldToScreen(snapshot.SelfPosition);

        for (var i = 0; i < count; i++)
        {
            ref readonly var kb = ref snapshot.Knockbacks[i];
            if (kb.ImmunityState == KnockbackImmunityState.ImmuneCovered)
                continue;
            if (!float.IsFinite(kb.RemainingSec) || kb.RemainingSec > 8.0f)
                continue;

            if (kb.LandingSafety == KnockbackLandingSafety.AmbiguousOrigin)
            {
                if (!float.IsFinite(kb.OriginXZ.X) || !float.IsFinite(kb.OriginXZ.Y))
                    continue;
                var orig = transform.WorldToScreen(kb.OriginXZ);
                drawList.AddCircle(orig, 5.5f * transform.DpiScale, dangerCol, 12, 1.6f * transform.DpiScale);
                continue;
            }

            var isUnsafe = kb.LandingSafety is KnockbackLandingSafety.OutOfBounds or KnockbackLandingSafety.LandsInHazard;
            var endXZ = isUnsafe && Vector2.DistanceSquared(snapshot.SelfPosition, kb.ClampedLandingXZ) >= 0.04f
                ? kb.ClampedLandingXZ
                : kb.PredictedLandingXZ;
            if (!float.IsFinite(endXZ.X) || !float.IsFinite(endXZ.Y))
                continue;
            var to = transform.WorldToScreen(endXZ);
            var col = isUnsafe
                ? dangerCol
                : (kb.ImmunityState == KnockbackImmunityState.Unblockable ? unblockableCol : safeCol);

            drawList.AddLine(from, to, col, 2.0f * transform.DpiScale);
            if (showArrows)
                DrawGuideArrowhead(drawList, from, to, col, transform.DpiScale);
            drawList.AddCircle(to, 4.0f * transform.DpiScale, col, 12, 1.5f * transform.DpiScale);
            if (kb.ImmunityState == KnockbackImmunityState.Unblockable)
                drawList.AddCircle(to, 6.8f * transform.DpiScale, col, 12, 1.2f * transform.DpiScale);

            if (isUnsafe)
            {
                var xRad = 3.8f * transform.DpiScale;
                drawList.AddLine(to - new Vector2(xRad, xRad), to + new Vector2(xRad, xRad), dangerCol, 1.8f * transform.DpiScale);
                drawList.AddLine(to + new Vector2(-xRad, xRad), to + new Vector2(xRad, -xRad), dangerCol, 1.8f * transform.DpiScale);
                if (kb.HasTargetLanding)
                {
                    var refPt = transform.WorldToScreen(kb.TargetLandingXZ);
                    drawList.AddCircle(refPt, 3.6f * transform.DpiScale, refCol, 12, 1.2f * transform.DpiScale);
                }
            }
        }
    }

    private static void DrawRadarFutureSegments(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot,
        bool showTraversalGuides)
    {
        var segCount = Math.Clamp(snapshot.TrajectorySegmentCount, 0, RadarRenderSnapshot.MaxTrajectorySegments);
        if (segCount <= 0)
            return;

        var dashCol = WorldDraw3D.PackColor(new Vector4(0x7D / 255f, 0xD3 / 255f, 0xFC / 255f, 0.65f));
        var futureGoldCol = WorldDraw3D.PackColor(new Vector4(0xFC / 255f, 0xD3 / 255f, 0x4D / 255f, 0.62f));
        var dashStepPx = 9.0f * transform.DpiScale;
        var thick = 1.6f * transform.DpiScale;

        for (var i = 0; i < segCount; i++)
        {
            ref readonly var seg = ref snapshot.TrajectorySegments[i];
            if ((seg.Flags & TrajectorySegmentFlags.IsFutureLookahead) == 0)
                continue;
            if (seg.MoveMode is TrajectoryMoveMode.Knockback or TrajectoryMoveMode.Stop)
                continue;

            var p0 = transform.WorldToScreen(seg.StartXZ);
            var p1 = transform.WorldToScreen(seg.EndXZ);
            if (seg.MoveMode == TrajectoryMoveMode.Wait)
            {
                drawList.AddCircle(p1, 3.5f * transform.DpiScale, dashCol, 4, 1.4f * transform.DpiScale);
                continue;
            }

            if (showTraversalGuides && seg.MoveMode == TrajectoryMoveMode.JumpPad)
            {
                DrawScreenQuadraticArcDotted(drawList, p0, p1, futureGoldCol, thick, transform.DpiScale);
                continue;
            }

            DrawScreenDashedLine(drawList, p0, p1, dashCol, thick, dashStepPx);
            if ((seg.Flags & TrajectorySegmentFlags.IsTerminalOfStage) != 0)
                drawList.AddCircle(p1, 3.4f * transform.DpiScale, dashCol, 12, 1.3f * transform.DpiScale);
        }
    }

    private static void DrawScreenDashedLine(
        ImDrawListPtr drawList,
        Vector2 start,
        Vector2 end,
        uint color,
        float thickness,
        float stepPx)
    {
        var len = Vector2.Distance(start, end);
        if (!float.IsFinite(len) || len < 1f)
            return;

        var count = Math.Clamp((int)MathF.Ceiling(len / MathF.Max(2f, stepPx)), 1, 32);
        var inv = 1f / count;
        for (var i = 0; i < count; i++)
        {
            var t0 = i * inv;
            var t1 = MathF.Min(1f, t0 + (inv * 0.58f));
            drawList.AddLine(Vector2.Lerp(start, end, t0), Vector2.Lerp(start, end, t1), color, thickness);
        }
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
}
