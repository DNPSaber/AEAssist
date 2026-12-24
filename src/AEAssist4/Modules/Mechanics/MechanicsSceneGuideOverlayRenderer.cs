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
/// 3D 场景安全点引导浮层：在 ImGui 背景绘制层上仅绘制玩家到安全点的引导折线、目标双圆环与可选 SIPP 路径点
/// （不拦截鼠标、零每帧堆分配；场地边界、危险形状、击退矢量等调试层统一保留在 2D 战术雷达）。
/// </summary>
[Service(typeof(IUiOverlayRenderer))]
public sealed class MechanicsSceneGuideOverlayRenderer : IUiOverlayRenderer
{
    private const int RingSegments = 32;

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

    /// <summary>仅在 3D 场景中绘制玩家到安全点的引导折线、安全点双圆环及可选 SIPP 路径/等待点。</summary>
    internal static void DrawSceneGuides(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        MechanicsDebugOverlaySettings? debug)
    {
        var y = snapshot.SelfY;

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
}
