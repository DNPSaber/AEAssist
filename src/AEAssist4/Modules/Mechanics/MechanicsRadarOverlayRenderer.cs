using System.Numerics;
using AEAssist4.CombatRoutine;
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
using Dalamud.Plugin;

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
    private const string NorthLabel = "N";
    private const uint RadarWindowFadeId = 0x4D43_5244u; // "MCRD"
    private const float DefaultWindowSizeLogical = 280f;
    private const float MinWindowSizeLogical = 180f;
    private const float DefaultCorridorHalfExtentYalms = 18f;
    private const float HeaderButtonSideLogical = 22f;
    private const float HeaderBottomGapLogical = 6f;

    // 统一采用自绘浮岛标题栏（含暂停/运行自动移动切换按钮），并保留 NoCollapse 等浮层约束。
    private const ImGuiWindowFlags RadarWindowFlags =
        ImGuiWindowFlags.NoTitleBar
        | ImGuiWindowFlags.NoScrollbar
        | ImGuiWindowFlags.NoScrollWithMouse
        | ImGuiWindowFlags.NoFocusOnAppearing
        | ImGuiWindowFlags.NoCollapse;

    private readonly ICombatRoutineService _combat;
    private readonly Configuration _configuration;
    private readonly IMemApiWorldProjection? _worldProjection;
    private readonly IMechanicsRadarStateSource _stateSource;
    private readonly ILocalization? _localization;
    private readonly HudEditModeService? _hudEditMode;
    private readonly IDalamudPluginInterface? _pluginInterface;

    private string? _cachedTitleBase;
    private string _cachedWindowTitle = "Tactical Radar###ae4_mechanics_radar";
    private TraversalGuideTagCache _tags = TraversalGuideTagCache.CreateDefault();

    /// <summary>Initializes the radar overlay renderer.</summary>
    public MechanicsRadarOverlayRenderer(
        ICombatRoutineService combat,
        Configuration configuration,
        IMemApiWorldProjection? worldProjection = null,
        IMechanicsRadarStateSource? stateSource = null,
        ILocalization? localization = null,
        HudEditModeService? hudEditMode = null,
        IDalamudPluginInterface? pluginInterface = null)
    {
        _combat = combat;
        _configuration = configuration;
        _worldProjection = worldProjection;
        _stateSource = stateSource ?? NullMechanicsRadarStateSource.Instance;
        _localization = localization;
        _hudEditMode = hudEditMode;
        _pluginInterface = pluginInterface;
    }

    /// <summary>纯函数：判断当前机制避险自动移动是否处于运行状态。</summary>
    internal static bool IsAutoMoveActive(MechanicsSettings settings) =>
        settings.Enabled && settings.ControlMovement;

    /// <summary>纯函数：切换机制避险自动移动开关，并返回切换后的运行状态。</summary>
    internal static bool ToggleAutoMove(MechanicsSettings settings)
    {
        if (IsAutoMoveActive(settings))
        {
            settings.ControlMovement = false;
            return false;
        }

        settings.Enabled = true;
        settings.ControlMovement = true;
        return true;
    }

    /// <summary>纯函数：判断当前帧是否应显示 2D 战术雷达窗口。</summary>
    internal static bool ShouldRenderRadar(
        bool isRadarVisible,
        bool inCombat,
        bool autoHideOutOfCombat,
        bool hudEditing)
    {
        if (!isRadarVisible)
            return false;
        if (autoHideOutOfCombat && !inCombat && !hudEditing)
            return false;
        return true;
    }

    /// <summary>纯函数：计算 2D 战术雷达窗口的 ImGui 标志（HUD 布局编辑模式下临时解除穿透与透明无框）。</summary>
    internal static ImGuiWindowFlags ComputeRadarWindowFlags(
        bool clickThrough,
        bool transparentBackground,
        bool hudEditing)
    {
        var flags = RadarWindowFlags;
        var effectiveClickThrough = clickThrough && !hudEditing;
        var effectiveTransparent = transparentBackground && !hudEditing;
        if (effectiveClickThrough)
            flags |= ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        if (effectiveTransparent)
            flags |= ImGuiWindowFlags.NoBackground;
        return flags;
    }

    /// <inheritdoc />
    public void Draw()
    {
        if (_configuration.ShouldDisableInPvp(_combat.IsPvpArea))
            return;

        if (!_stateSource.IsRadarVisible || !_stateSource.TryGetSnapshot(out var snapshot))
            return;

        var radarSettings = _configuration.Mechanics.Radar;
        var hudEditing = _hudEditMode?.IsActive == true;
        if (!ShouldRenderRadar(isRadarVisible: true, snapshot.InCombat, radarSettings.AutoHideOutOfCombat, hudEditing))
            return;

        // P0/P1 fix: read live camera azimuth from active ViewProjection matrix (never hardcode South-up).
        var azimuth = snapshot.CameraAzimuthRadians;
        if (_worldProjection is not null && _worldProjection.TryGetProjection(out var projection))
        {
            var viewProjection = projection.ViewProjection;
            azimuth = ExtractCameraAzimuthRadians(in viewProjection);
        }

        var effectiveClickThrough = radarSettings.ClickThrough && !hudEditing;
        var effectiveTransparent = radarSettings.TransparentBackground && !hudEditing;
        var windowFlags = ComputeRadarWindowFlags(radarSettings.ClickThrough, radarSettings.TransparentBackground, hudEditing);

        var scale = ImGuiHelpers.GlobalScale;
        using var theme = IslandTheme.Push(
            windowPaddingLogical: 8f,
            fadeId: RadarWindowFadeId,
            borderless: effectiveTransparent);
        ImGui.SetNextWindowSize(
            new Vector2(DefaultWindowSizeLogical * scale, (DefaultWindowSizeLogical + 28f) * scale),
            ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(
            new Vector2(MinWindowSizeLogical * scale, (MinWindowSizeLogical + 28f) * scale),
            new Vector2(720f * scale, 760f * scale));

        using var window = UiWindow.Begin(ResolveWindowTitle(), windowFlags);
        if (!window.Visible)
            return;

        DrawHeaderBar(scale, effectiveTransparent, effectiveClickThrough);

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

        _tags.RefreshIfNeeded(_localization);
        var drawList = ImGui.GetWindowDrawList();
        DrawLayers(drawList, in transform, snapshot, _configuration.Mechanics.Debug, radarSettings, in _tags, effectiveTransparent);

        // 透明无标题栏模式且未开启穿透时，保留整个画布区域的拖拽移动能力（边缘仍可调整大小）。
        if (effectiveTransparent && !effectiveClickThrough)
            IslandPanel.DragSurfaceAt("##ae4_radar_drag", canvasMin, avail, out _);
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

        if (snapshot.IslandCount > 0 && TryComputeIslandsAabb(snapshot, out var islMin, out var islMax))
        {
            var center = (islMin + islMax) * 0.5f;
            var halfExtent = ((islMax - islMin) * 0.5f) + new Vector2(1.5f, 1.5f);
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

        if (!snapshot.LearnedDeathwall.IsUnbounded && snapshot.LearnedDeathwall.TryComputeAabb(out var lMin, out var lMax))
        {
            var center = (lMin + lMax) * 0.5f;
            var halfExtent = ((lMax - lMin) * 0.5f) + new Vector2(1.5f, 1.5f);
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

    internal static void DrawLayers(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot,
        MechanicsDebugOverlaySettings? debug,
        RadarUiSettings? radarSettings = null)
    {
        var defaultTags = TraversalGuideTagCache.CreateDefault();
        DrawLayers(drawList, in transform, snapshot, debug, radarSettings, in defaultTags);
    }

    internal static void DrawLayers(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot,
        MechanicsDebugOverlaySettings? debug,
        RadarUiSettings? radarSettings,
        in TraversalGuideTagCache tags)
        => DrawLayers(drawList, in transform, snapshot, debug, radarSettings, in tags, radarSettings?.TransparentBackground == true);

    internal static void DrawLayers(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot,
        MechanicsDebugOverlaySettings? debug,
        RadarUiSettings? radarSettings,
        in TraversalGuideTagCache tags,
        bool transparentBackground)
    {
        if (drawList.IsNull || !transform.IsValid)
            return;

        var showBossHitboxRings = radarSettings?.ShowBossHitboxRings ?? true;
        var showTraversalGuides = radarSettings?.ShowTraversalGuides ?? true;
        var showRangeRings = radarSettings?.ShowRangeRings ?? false;

        using var clip = new ClipRectScope(drawList, transform.CanvasMin, transform.CanvasMax);
        using var channels = DrawListChannelsScope.Split(drawList, 5, 0);

        // Layer 0: arena boundary / multi-island decks, optional tactical grid rings & SIPP corridor cells.
        channels.SetCurrentChannel(0);
        var scale = transform.DpiScale;
        var hasIslands = snapshot.IslandCount > 0;
        var canvasRounding = 6f * scale;
        if (!transparentBackground)
        {
            var baseBg = hasIslands
                ? new Vector4(0.03f, 0.04f, 0.07f, 0.94f)
                : new Vector4(0.06f, 0.08f, 0.11f, 0.90f);
            var bgCol = ImGui.ColorConvertFloat4ToU32(baseBg with { W = UiGlass.SurfaceAlpha(baseBg.W, UiGlass.CardSurfaceAlpha) });
            drawList.AddRectFilled(transform.CanvasMin, transform.CanvasMax, bgCol, canvasRounding);
        }

        var borderCol = ImGui.ColorConvertFloat4ToU32(UiColors.IslandBorder);
        var arenaOutlineCol = ImGui.ColorConvertFloat4ToU32(UiColors.Mix(UiColors.IslandBorder, UiColors.Info, 0.25f) with { W = 0.85f });
        if (hasIslands)
        {
            var deckFillCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.11f, 0.14f, 0.21f, transparentBackground ? 0.32f : 0.92f));
            var collapsedFillCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.16f, 0.09f, 0.12f, transparentBackground ? 0.35f : 0.55f));
            var collapsedBorderCol = ImGui.ColorConvertFloat4ToU32(UiColors.Error with { W = 0.45f });
            var ic = Math.Clamp(snapshot.IslandCount, 0, RadarRenderSnapshot.MaxIslands);
            for (var i = 0; i < ic; i++)
            {
                ref readonly var island = ref snapshot.Islands[i];
                var fill = island.IsWalkableNow ? deckFillCol : collapsedFillCol;
                var stroke = island.IsWalkableNow ? arenaOutlineCol : collapsedBorderCol;
                DrawRadarBoundsDeck(drawList, in transform, island.Bounds, fill, stroke);
            }
        }
        else if (!snapshot.Arena.IsUnbounded)
        {
            var arenaFillCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.11f, 0.14f, 0.20f, transparentBackground ? 0.14f : 0.36f));
            DrawRadarBoundsDeck(drawList, in transform, snapshot.Arena, arenaFillCol, arenaOutlineCol);
        }

        if (!snapshot.LearnedDeathwall.IsUnbounded)
        {
            var learnedFillCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.95f, 0.42f, 0.18f, 0.08f));
            var learnedOutlineCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.98f, 0.48f, 0.20f, 0.90f));
            DrawRadarBoundsDeck(drawList, in transform, snapshot.LearnedDeathwall, learnedFillCol, learnedOutlineCol);
        }

        if (radarSettings?.ShowCorridorWalls != false && snapshot.DynamicBlockedCellCount > 0)
        {
            var halfCell = (snapshot.DynamicFloorCellSizeYalms > 0.05f ? snapshot.DynamicFloorCellSizeYalms : DynamicFloorGrid.CellSizeYalms) * 0.5f;
            var blockedFillCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.45f, 0.14f, 0.16f, 0.42f));
            var blockedCount = Math.Clamp(snapshot.DynamicBlockedCellCount, 0, RadarRenderSnapshot.MaxDynamicBlockedCells);
            for (var i = 0; i < blockedCount; i++)
            {
                var c = snapshot.DynamicBlockedCells[i];
                var p0 = transform.WorldToScreen(new Vector2(c.X - halfCell, c.Y - halfCell));
                var p1 = transform.WorldToScreen(new Vector2(c.X + halfCell, c.Y - halfCell));
                var p2 = transform.WorldToScreen(new Vector2(c.X + halfCell, c.Y + halfCell));
                var p3 = transform.WorldToScreen(new Vector2(c.X - halfCell, c.Y + halfCell));
                drawList.AddQuadFilled(p0, p1, p2, p3, blockedFillCol);
            }
        }

        // 可选战术十字准线与 5y / 10y 同心距离参考环（默认隐藏；随 CameraUp 模式同步旋转）。
        if (showRangeRings)
        {
            var gridCol = ImGui.ColorConvertFloat4ToU32(UiColors.IslandText with { W = transparentBackground ? 0.14f : 0.08f });
            var worldCenter = transform.WorldCenter;
            var centerScreen = transform.WorldToScreen(worldCenter);
            var axisExtent = 10f;
            drawList.AddLine(
                transform.WorldToScreen(worldCenter + new Vector2(-axisExtent, 0f)),
                transform.WorldToScreen(worldCenter + new Vector2(axisExtent, 0f)),
                gridCol,
                1f);
            drawList.AddLine(
                transform.WorldToScreen(worldCenter + new Vector2(0f, -axisExtent)),
                transform.WorldToScreen(worldCenter + new Vector2(0f, axisExtent)),
                gridCol,
                1f);
            drawList.AddCircle(centerScreen, 5f * transform.PixelsPerYalm, gridCol, 32, 1f);
            drawList.AddCircle(centerScreen, 10f * transform.PixelsPerYalm, gridCol, 48, 1f);
        }

        if (!transparentBackground)
            drawList.AddRect(transform.CanvasMin, transform.CanvasMax, borderCol, canvasRounding, ImDrawFlags.None, 1f);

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

        // Layer 2: Stage-0 path (prefer TrajectorySegments, fallback Waypoints), traversal guides, future preview, knockbacks, and slot anchors.
        channels.SetCurrentChannel(2);
        DrawRadarKnockbacks(drawList, in transform, snapshot);
        DrawRadarFutureSegments(drawList, in transform, snapshot, showTraversalGuides);

        var showActiveTransition = showTraversalGuides && snapshot.HasActiveTransitionAction;
        var hasInPlaceDutyBadge = false;
        TrajectorySegment inPlaceDutySeg = default;

        if (snapshot.PlanNeedsMove || snapshot.NeedsMove || showActiveTransition || (debug?.ShowSippPath == true && snapshot.WaypointCount > 0))
        {
            var tierCode = (byte)snapshot.UrgencyTier;
            if (tierCode == WorldDraw3D.UrgencyNone)
            {
                tierCode = snapshot.IsUnavoidable
                    ? WorldDraw3D.UrgencyUnavoidable
                    : (snapshot.PlanNeedsMove && !snapshot.NeedsMove
                        ? WorldDraw3D.UrgencyPreviewHold
                        : WorldDraw3D.UrgencyComfortable);
            }
            WorldDraw3D.ComputeUrgencyVisual(tierCode, snapshot.Urgency01, snapshot.NowSec, out var lineCol, out _, out var widthMult);
            if ((lineCol >> 24) == 0u)
                lineCol = ImGui.ColorConvertFloat4ToU32(snapshot.IsUnavoidable ? UiColors.Error : UiColors.Success);

            var lineThick = 2.0f * widthMult;
            var segCount = Math.Clamp(snapshot.TrajectorySegmentCount, 0, RadarRenderSnapshot.MaxTrajectorySegments);
            var stage0Count = 0;
            for (var i = 0; i < segCount; i++)
            {
                if ((snapshot.TrajectorySegments[i].Flags & TrajectorySegmentFlags.IsFutureLookahead) != 0)
                    break;
                if (snapshot.TrajectorySegments[i].MoveMode is not (TrajectoryMoveMode.Knockback or TrajectoryMoveMode.Stop))
                    stage0Count++;
            }

            var prevWorld = snapshot.SelfPosition;
            var prev = transform.WorldToScreen(prevWorld);
            var drewWalkOrJump = false;

            if (stage0Count > 0)
            {
                for (var i = 0; i < segCount; i++)
                {
                    ref readonly var seg = ref snapshot.TrajectorySegments[i];
                    if ((seg.Flags & TrajectorySegmentFlags.IsFutureLookahead) != 0)
                        break;
                    if (seg.MoveMode is TrajectoryMoveMode.Knockback or TrajectoryMoveMode.Stop)
                        continue;

                    if (seg.MoveMode == TrajectoryMoveMode.Wait)
                    {
                        var waitCol = ImGui.ColorConvertFloat4ToU32(UiColors.Warning);
                        var wp = transform.WorldToScreen(seg.EndXZ);
                        drawList.AddCircle(wp, 4.6f * transform.DpiScale, waitCol, 4, 1.5f * transform.DpiScale);
                        continue;
                    }

                    if (seg.IsTransitionAction)
                    {
                        if (seg.MoveMode == TrajectoryMoveMode.DutyAction
                            && Vector2.DistanceSquared(seg.StartXZ, seg.EndXZ) <= 0.04f
                            && Vector2.DistanceSquared(snapshot.SelfPosition, seg.StartXZ) <= 0.36f)
                        {
                            if (showTraversalGuides)
                            {
                                hasInPlaceDutyBadge = true;
                                inPlaceDutySeg = seg;
                            }
                            continue;
                        }

                        if (showTraversalGuides)
                        {
                            DrawRadarTransitionSegment(drawList, in transform, prevWorld, in seg, lineCol, lineThick);
                            drewWalkOrJump = true;
                        }
                        prevWorld = seg.EndXZ;
                        prev = transform.WorldToScreen(prevWorld);
                        continue;
                    }

                    var endScreen = transform.WorldToScreen(seg.EndXZ);
                    drawList.AddLine(prev, endScreen, lineCol, lineThick);
                    if (debug?.ShowSippPath == true)
                        drawList.AddCircleFilled(endScreen, 2.6f * transform.DpiScale, lineCol, 8);
                    prevWorld = seg.EndXZ;
                    prev = endScreen;
                    drewWalkOrJump = true;
                }
            }
            else if (showActiveTransition && snapshot.ActiveTransitionSegment.IsTransitionAction)
            {
                var seg = snapshot.ActiveTransitionSegment;
                if (seg.MoveMode == TrajectoryMoveMode.DutyAction
                    && Vector2.DistanceSquared(seg.StartXZ, seg.EndXZ) <= 0.04f
                    && Vector2.DistanceSquared(snapshot.SelfPosition, seg.StartXZ) <= 0.36f)
                {
                    hasInPlaceDutyBadge = true;
                    inPlaceDutySeg = seg;
                }
                else
                {
                    DrawRadarTransitionSegment(drawList, in transform, prevWorld, in seg, lineCol, lineThick);
                    prev = transform.WorldToScreen(seg.EndXZ);
                    drewWalkOrJump = true;
                }
            }
            else if (snapshot.WaypointCount > 0)
            {
                for (var i = 0; i < snapshot.WaypointCount; i++)
                {
                    var wp = transform.WorldToScreen(snapshot.Waypoints[i]);
                    drawList.AddLine(prev, wp, lineCol, lineThick);
                    if (debug?.ShowSippPath == true)
                        drawList.AddCircleFilled(wp, 2.6f * transform.DpiScale, lineCol, 8);
                    prev = wp;
                    drewWalkOrJump = true;
                }
            }
            else if (snapshot.PlanNeedsMove || snapshot.NeedsMove)
            {
                var to = transform.WorldToScreen(snapshot.TargetPointXZ);
                drawList.AddLine(prev, to, lineCol, lineThick);
                prev = to;
                drewWalkOrJump = true;
            }

            if (drewWalkOrJump)
            {
                var haloCol = (lineCol & 0x00FFFFFFu) | 0x48000000u;
                drawList.AddCircleFilled(prev, 7.2f * transform.DpiScale, haloCol, 16);
                drawList.AddCircleFilled(prev, 4.2f * transform.DpiScale, lineCol, 12);
            }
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

        if (snapshot.ChoreographyStage is ChoreographyStage.SoftDrift or ChoreographyStage.HardCommit)
        {
            var isCommit = snapshot.ChoreographyStage == ChoreographyStage.HardCommit;
            var choreoCol = ImGui.ColorConvertFloat4ToU32(isCommit ? UiColors.Warning : UiColors.Info);
            var ap = transform.WorldToScreen(snapshot.ChoreographyAnchorXZ);
            var radiusPx = MathF.Max(5.5f * transform.DpiScale, snapshot.ChoreographyToleranceYalms * transform.PixelsPerYalm);
            drawList.AddCircle(ap, radiusPx, choreoCol, 16, isCommit ? 1.9f : 1.3f);
            drawList.AddLine(transform.WorldToScreen(snapshot.SelfPosition), ap, (choreoCol & 0x00FFFFFFu) | 0x90000000u, 1.1f);
            drawList.AddText(ap + new Vector2(6f * transform.DpiScale, -6f * transform.DpiScale), choreoCol, isCommit ? "COMMIT" : "PRE");
        }

        // Layer 3: entities & self.
        channels.SetCurrentChannel(3);
        var contrastBgCol = ImGui.ColorConvertFloat4ToU32(new Vector4(0.03f, 0.04f, 0.07f, 0.88f));
        for (var i = 0; i < snapshot.EntityCount; i++)
        {
            ref readonly var ent = ref snapshot.Entities[i];
            var p = transform.WorldToScreen(ent.PositionXZ);
            if (ent.IsSelf)
            {
                var selfRingCol = ImGui.ColorConvertFloat4ToU32(UiColors.Highlight);
                var selfCoreCol = ImGui.ColorConvertFloat4ToU32(UiColors.TextOnAccent);
                drawList.AddCircleFilled(p, 6.2f * scale, contrastBgCol, 16);
                drawList.AddCircleFilled(p, 4.6f * scale, selfRingCol, 16);
                drawList.AddCircleFilled(p, 2.2f * scale, selfCoreCol, 10);
            }
            else if (ent.IsBoss)
            {
                if (showBossHitboxRings)
                {
                    var bossCol = ImGui.ColorConvertFloat4ToU32(UiColors.Warning);
                    drawList.AddCircle(p, MathF.Max(4f, ent.HitboxRadius * transform.PixelsPerYalm), bossCol, 24, 1.8f);
                    drawList.AddCircleFilled(p, 2.5f * scale, ImGui.ColorConvertFloat4ToU32(UiColors.Warning with { W = 0.65f }), 8);
                }
            }
            else if (ent.IsParty)
            {
                var allyCol = ImGui.ColorConvertFloat4ToU32(UiColors.Info);
                drawList.AddCircleFilled(p, 4.2f * scale, contrastBgCol, 10);
                drawList.AddCircleFilled(p, 3.2f * scale, allyCol, 10);
            }
        }

        // Layer 4: compass rose badge, in-place DutyAction top-center pill badge & optional compact hazard labels (zero-allocation).
        channels.SetCurrentChannel(4);
        DrawRadarCompassBadge(drawList, in transform, transparentBackground);
        if (hasInPlaceDutyBadge)
            DrawRadarInPlaceDutyBadge(drawList, in transform, snapshot, in inPlaceDutySeg, in tags);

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

    private static void DrawRadarCompassBadge(ImDrawListPtr drawList, in RadarCanvasTransform transform, bool transparentBackground = false)
    {
        var scale = transform.DpiScale;
        var tiny = UiFont.TinySize;
        var labelSize = UiFont.Measure(NorthLabel, tiny);
        var radius = MathF.Max(14f * scale, labelSize.Length() * 0.5f + 5f * scale);
        var margin = 8f * scale;
        var center = new Vector2(transform.CanvasMax.X - margin - radius, transform.CanvasMin.Y + margin + radius);
        if (center.X - radius < transform.CanvasMin.X + 4f * scale)
            return;

        var origin = transform.WorldToScreen(transform.WorldCenter);
        var northPt = transform.WorldToScreen(transform.WorldCenter + new Vector2(0f, -1f));
        var northVec = northPt - origin;
        var len = northVec.Length();
        var dir = len > 1e-4f ? northVec / len : new Vector2(0f, -1f);
        var right = new Vector2(-dir.Y, dir.X);

        var bgCol = ImGui.ColorConvertFloat4ToU32(UiColors.IslandSurface with { W = transparentBackground ? 0.55f : 0.78f });
        var borderCol = ImGui.ColorConvertFloat4ToU32(UiColors.IslandBorder with { W = 0.90f });
        var ptrCol = ImGui.ColorConvertFloat4ToU32(UiColors.Accent());
        var textCol = ImGui.GetColorU32(UiColors.IslandText);

        drawList.AddCircleFilled(center, radius, bgCol, 24);
        drawList.AddCircle(center, radius, borderCol, 24, 1f);

        var tip = center + dir * (radius - 2.5f * scale);
        var baseL = center + dir * (radius - 6.5f * scale) - right * (3.0f * scale);
        var baseR = center + dir * (radius - 6.5f * scale) + right * (3.0f * scale);
        drawList.AddTriangleFilled(tip, baseL, baseR, ptrCol);

        var labelPos = center - dir * (2.0f * scale) - labelSize * 0.5f;
        UiFont.Draw(drawList, labelPos, textCol, NorthLabel, tiny);
    }

    private static void DrawRadarBoundsDeck(ImDrawListPtr drawList, in RadarCanvasTransform transform, ArenaBounds bounds, uint fillCol, uint borderCol)
    {
        if (bounds.Kind == ArenaBoundsKind.Circle)
        {
            var c = transform.WorldToScreen(bounds.Center);
            var r = MathF.Max(3f, bounds.Param1 * transform.PixelsPerYalm);
            drawList.AddCircleFilled(c, r, fillCol, 36);
            drawList.AddCircle(c, r, borderCol, 36, 1.4f);
        }
        else if (bounds.TryComputeAabb(out var min, out var max))
        {
            var p0 = transform.WorldToScreen(min);
            var p1 = transform.WorldToScreen(new Vector2(max.X, min.Y));
            var p2 = transform.WorldToScreen(max);
            var p3 = transform.WorldToScreen(new Vector2(min.X, max.Y));
            drawList.AddQuadFilled(p0, p1, p2, p3, fillCol);
            drawList.AddQuad(p0, p1, p2, p3, borderCol, 1.4f);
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
        var min = new Vector2(centerX - (pillW * 0.5f), transform.CanvasMin.Y + (8f * scale));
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
        uint fillCol,
        uint strokeCol)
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
                drawList.AddCircle(center, radiusPx, strokeCol, 28, 1.2f);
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
                    drawList.AddCircle(center, outer, strokeCol, segs, 1.2f);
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

                drawList.AddCircle(center, outer, strokeCol, segs, 1.2f);
                drawList.AddCircle(center, inner, strokeCol, segs, 1.2f);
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
                if (!float.IsFinite(prim.SecondaryPoint.X) || !float.IsFinite(prim.SecondaryPoint.Y) || !float.IsFinite(prim.Param1))
                    break;
                var delta = prim.SecondaryPoint - prim.Origin;
                var len = delta.Length();
                if (len < 1e-3f)
                {
                    var c = transform.WorldToScreen(prim.Origin);
                    var r = MathF.Max(2f, prim.Param1 * pxPerYalm);
                    drawList.AddCircleFilled(c, r, fillCol, 16);
                    drawList.AddCircle(c, r, strokeCol, 16, 1.2f);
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
                drawList.AddPolyline(ref contour[0], idx, strokeCol, ImDrawFlags.Closed, 1.2f);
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
                {
                    drawList.AddConvexPolyFilled(ref pts[0], n, fillCol);
                    drawList.AddPolyline(ref pts[0], n, strokeCol, ImDrawFlags.Closed, 1.2f);
                }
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
                    DrawRectQuad(drawList, in transform, prim.Origin, fwd, right, maxRange, 0f, hw, fillCol, strokeCol);
                }
                else
                {
                    var center = transform.WorldToScreen(prim.Origin);
                    var radiusPx = MathF.Max(2f, maxRange * pxPerYalm);
                    drawList.AddCircleFilled(center, radiusPx, fillCol, 32);
                    drawList.AddCircle(center, radiusPx, strokeCol, 32, 1.2f);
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

    private static void DrawRadarKnockbacks(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        RadarRenderSnapshot snapshot)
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

    private void DrawHeaderBar(float scale, bool transparentBackground, bool clickThrough)
    {
        var headerMin = ImGui.GetCursorScreenPos();
        var headerWidth = MathF.Max(0f, ImGui.GetContentRegionAvail().X);
        var btnSidePx = HeaderButtonSideLogical * scale;
        var lineH = ImGui.GetTextLineHeight();
        var headerHeight = MathF.Max(lineH + 4f * scale, btnSidePx);
        var centerY = headerMin.Y + headerHeight * 0.5f;

        var drawList = ImGui.GetWindowDrawList();
        var settings = _configuration.Mechanics;
        var isAutoMoveRunning = IsAutoMoveActive(settings);

        // 状态圆点（绿 = 自动移动运行中，琥珀 = 自动移动已暂停）。
        var dotRadius = 3.2f * scale;
        var dotCenter = new Vector2(headerMin.X + dotRadius + 2f * scale, centerY);
        var dotCol = ImGui.GetColorU32(isAutoMoveRunning ? UiColors.IslandRunning : UiColors.IslandPaused);
        drawList.AddCircleFilled(dotCenter, dotRadius, dotCol, 12);

        var buttonX = headerMin.X + MathF.Max(0f, headerWidth - btnSidePx);
        var buttonY = headerMin.Y + (headerHeight - btnSidePx) * 0.5f;

        // 标题文字（裁剪至按钮左侧，透明背景下补 1px 暗影保证可读性）。
        var titleText = ResolveTitleBase();
        var textX = dotCenter.X + dotRadius + 6f * scale;
        var textY = MathF.Floor(centerY - lineH * 0.5f);
        var textMaxX = buttonX - 6f * scale;
        if (textMaxX > textX)
        {
            using var titleClip = new ClipRectScope(drawList, new Vector2(textX, headerMin.Y), new Vector2(textMaxX, headerMin.Y + headerHeight));
            var textPos = new Vector2(textX, textY);
            if (transparentBackground)
                drawList.AddText(textPos + new Vector2(1f, 1f), 0xB0000000u, titleText);
            drawList.AddText(textPos, ImGui.GetColorU32(UiColors.IslandText), titleText);
        }

        // 右上角暂停/运行自动移动切换按钮。
        var toggleLabel = isAutoMoveRunning
            ? (_localization?.Translate("mechanics.radar_pause_move") ?? "Pause Auto-Move") // 暂停自动移动
            : (_localization?.Translate("mechanics.radar_resume_move") ?? "Enable Auto-Move"); // 开启自动移动
        var toggleHint = isAutoMoveRunning
            ? (_localization?.Translate("mechanics.radar_pause_move_hint") ?? "Auto-movement is active; click to pause and switch to visual-assist mode.") // 自动移动运行中；点击暂停并切换为纯视觉辅助。
            : (_localization?.Translate("mechanics.radar_resume_move_hint") ?? "Auto-movement is paused; click to enable automatic avoidance movement."); // 自动移动已暂停；点击开启自动避险移动。

        ImGui.SetCursorScreenPos(new Vector2(buttonX, buttonY));
        var clicked = IslandButton.Icon(
            "##ae4_radar_move_toggle",
            isAutoMoveRunning ? IslandGlyph.Pause : IslandGlyph.Play,
            filled: true,
            toggleLabel,
            enabled: true,
            sideLogical: HeaderButtonSideLogical,
            hoverColor: isAutoMoveRunning ? UiColors.IslandPaused : UiColors.IslandRunning);
        UiTooltip.ForLast(toggleHint);

        if (clicked && !clickThrough)
        {
            ToggleAutoMove(settings);
            settings.Normalize();
            (_stateSource as MechanicsCoordinator)?.InvalidateEpoch();
            if (_pluginInterface is not null)
                _configuration.Save(_pluginInterface);
        }

        // 未开启穿透时，允许按住标题栏空白区域（不含按钮）拖动整个雷达窗口。
        var dragWidth = buttonX - headerMin.X - 4f * scale;
        if (!clickThrough && dragWidth > 8f * scale)
            IslandPanel.DragSurfaceAt("##ae4_radar_header_drag", headerMin, new Vector2(dragWidth, headerHeight), out _);

        ImGui.SetCursorScreenPos(new Vector2(headerMin.X, headerMin.Y + headerHeight + HeaderBottomGapLogical * scale));
    }

    private string ResolveTitleBase() =>
        _localization?.Translate("mechanics.radar_title") ?? "Tactical Radar"; // 战术雷达

    private string ResolveWindowTitle()
    {
        var baseTitle = ResolveTitleBase();
        if (!string.Equals(_cachedTitleBase, baseTitle, StringComparison.Ordinal))
        {
            _cachedTitleBase = baseTitle;
            _cachedWindowTitle = $"{baseTitle}###ae4_mechanics_radar";
        }

        return _cachedWindowTitle;
    }
}
