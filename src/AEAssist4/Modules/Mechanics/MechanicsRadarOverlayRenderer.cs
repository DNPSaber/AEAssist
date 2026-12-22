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
        DrawLayers(drawList, in transform, snapshot);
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

    private static void DrawLayers(ImDrawListPtr drawList, in RadarCanvasTransform transform, RadarRenderSnapshot snapshot)
    {
        if (drawList.IsNull || !transform.IsValid)
            return;

        using var clip = new ClipRectScope(drawList, transform.CanvasMin, transform.CanvasMax);
        using var channels = DrawListChannelsScope.Split(drawList, 4, 0);

        // Layer 0: arena boundary.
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

        // Layer 1: timed hazards.
        channels.SetCurrentChannel(1);
        for (var i = 0; i < snapshot.HazardCount; i++)
        {
            ref readonly var item = ref snapshot.Hazards[i];
            var alpha = item.RemainingSec < 1.5f ? 0.50f : item.RemainingSec < 4.0f ? 0.30f : 0.15f;
            var colorVec = UiColors.Error with { W = alpha };
            var fillCol = ImGui.ColorConvertFloat4ToU32(colorVec);
            var strokeCol = ImGui.ColorConvertFloat4ToU32(UiColors.Error with { W = MathF.Min(0.9f, alpha + 0.3f) });
            var center = transform.WorldToScreen(item.Primitive.Origin);
            var radiusPx = MathF.Max(2f, item.Primitive.Param1 * transform.PixelsPerYalm);
            if (item.Primitive.Kind == HazardKind.Circle)
            {
                drawList.AddCircleFilled(center, radiusPx, fillCol, 28);
                drawList.AddCircle(center, radiusPx, strokeCol, 28, 1.2f);
            }
            else if (item.Primitive.Kind == HazardKind.Donut)
            {
                drawList.AddCircle(center, radiusPx, strokeCol, 28, MathF.Max(2f, (item.Primitive.Param1 - item.Primitive.Param2) * transform.PixelsPerYalm * 0.5f));
            }
            else
            {
                drawList.AddCircle(center, radiusPx, strokeCol, 20, 1.2f);
            }
        }

        // Layer 2: target waypoint arrow.
        channels.SetCurrentChannel(2);
        if (snapshot.NeedsMove)
        {
            var from = transform.WorldToScreen(snapshot.SelfPosition);
            var to = transform.WorldToScreen(snapshot.TargetPointXZ);
            var lineCol = ImGui.ColorConvertFloat4ToU32(UiColors.Success);
            drawList.AddLine(from, to, lineCol, 2.0f);
            drawList.AddCircleFilled(to, 4.0f * transform.DpiScale, lineCol, 12);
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
