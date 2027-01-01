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
public sealed partial class MechanicsRadarOverlayRenderer : IUiOverlayRenderer, IDisposable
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
    private readonly IMemApiDuty? _duty;
    private readonly IMemApiAura? _aura;
    private readonly IMechanicsRadarStateSource _stateSource;
    private readonly ILocalization? _localization;
    private readonly HudEditModeService? _hudEditMode;
    private readonly IDalamudPluginInterface? _pluginInterface;
    private readonly MechanicsPluginConflictGuard? _conflictGuard;

    private string? _cachedTitleBase;
    private string _cachedWindowTitle = "Tactical Radar###ae4_mechanics_radar";
    private TraversalGuideTagCache _tags = TraversalGuideTagCache.CreateDefault();
    private bool _resetGeometryPending;

    /// <summary>Initializes the radar overlay renderer.</summary>
    public MechanicsRadarOverlayRenderer(
        ICombatRoutineService combat,
        Configuration configuration,
        IMemApiWorldProjection? worldProjection = null,
        IMechanicsRadarStateSource? stateSource = null,
        ILocalization? localization = null,
        HudEditModeService? hudEditMode = null,
        IDalamudPluginInterface? pluginInterface = null,
        IMemApiDuty? duty = null,
        IMemApiAura? aura = null,
        MechanicsPluginConflictGuard? conflictGuard = null)
    {
        _combat = combat;
        _configuration = configuration;
        _worldProjection = worldProjection;
        _duty = duty;
        _aura = aura;
        _stateSource = stateSource ?? NullMechanicsRadarStateSource.Instance;
        _localization = localization;
        _hudEditMode = hudEditMode;
        _pluginInterface = pluginInterface;
        _conflictGuard = conflictGuard;
        if (_hudEditMode is not null)
            _hudEditMode.ResetAllRequested += OnHudEditResetAll;
    }

    /// <summary>注销 HUD 布局编辑器的重置事件订阅。</summary>
    public void Dispose()
    {
        if (_hudEditMode is not null)
            _hudEditMode.ResetAllRequested -= OnHudEditResetAll;
    }

    internal bool IsResetGeometryPending => _resetGeometryPending;

    private void OnHudEditResetAll() => _resetGeometryPending = true;

    internal static Vector2 ComputeDefaultWindowSize(float scale)
    {
        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        return new Vector2(DefaultWindowSizeLogical * safeScale, (DefaultWindowSizeLogical + 28f) * safeScale);
    }

    internal static Vector2 ComputeDefaultWindowPos(Vector2 viewportWorkPos, Vector2 viewportWorkSize, float scale)
    {
        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var defaultSize = ComputeDefaultWindowSize(safeScale);
        var margin = 24f * safeScale;
        var x = viewportWorkPos.X + MathF.Max(margin, viewportWorkSize.X - defaultSize.X - margin);
        var y = viewportWorkPos.Y + 120f * safeScale;
        return new Vector2(x, y);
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
        OverlayVisibilityMode visibility,
        bool inCombat,
        bool inDuty,
        bool hudEditing,
        bool hideForQuestEvent = false)
        => isRadarVisible && visibility.Allows(inCombat, inDuty, hudEditing, hideForQuestEvent);

    /// <summary>纯函数：判断当前帧是否允许点击 2D 战术雷达标题栏上的交互按钮（仅非 HUD 编辑模式下的鼠标穿透会拦截）。</summary>
    internal static bool CanClickRadarHeaderButtons(bool clickThrough, bool hudEditing) =>
        hudEditing || !clickThrough;

    /// <summary>纯函数：判断当前帧是否允许拖动或缩放 2D 战术雷达窗口（锁定或鼠标穿透时禁用，HUD 布局编辑模式下临时恢复）。</summary>
    internal static bool CanMoveOrResizeRadar(bool clickThrough, bool lockPosition, bool hudEditing) =>
        hudEditing || (!clickThrough && !lockPosition);

    /// <summary>纯函数：判断当前帧透明背景模式下是否应在画布区域启用拖拽移动。</summary>
    internal static bool ShouldEnableTransparentCanvasDrag(
        bool clickThrough,
        bool lockPosition,
        bool transparentBackground,
        bool hudEditing) =>
        transparentBackground && !hudEditing && CanMoveOrResizeRadar(clickThrough, lockPosition, hudEditing);

    /// <summary>纯函数：计算 2D 战术雷达窗口的 ImGui 标志（HUD 布局编辑模式下临时解除穿透、锁定与透明无框）。</summary>
    internal static ImGuiWindowFlags ComputeRadarWindowFlags(
        bool clickThrough,
        bool lockPosition,
        bool transparentBackground,
        bool hudEditing)
    {
        var flags = RadarWindowFlags;
        var canClickButtons = CanClickRadarHeaderButtons(clickThrough, hudEditing);
        var canMoveOrResize = CanMoveOrResizeRadar(clickThrough, lockPosition, hudEditing);
        var effectiveTransparent = transparentBackground && !hudEditing;
        if (!canClickButtons)
            flags |= ImGuiWindowFlags.NoInputs;
        if (!canMoveOrResize)
            flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        if (effectiveTransparent)
            flags |= ImGuiWindowFlags.NoBackground;
        return flags;
    }

    /// <inheritdoc />
    public void Draw()
    {
        if (!_configuration.Mechanics.Radar.Enabled)
            return;

        if (_conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true)
            return;

        if (_configuration.ShouldDisableInPvp(_combat.IsPvpArea))
            return;

        var isRadarVisible = _stateSource.IsRadarVisible;
        if (!isRadarVisible || !_stateSource.TryGetSnapshot(out var snapshot))
            return;

        var radarSettings = _configuration.Mechanics.Radar;
        var hudEditing = _hudEditMode?.IsActive == true;
        if (!ShouldRenderRadar(isRadarVisible, radarSettings.Visibility,
                snapshot.InCombat, _duty?.IsInDutyCondition() == true, hudEditing,
                _configuration.OverlayVisibility.HideDuringQuestEvent && _aura?.IsInQuestEventOrCutscene() == true))
            return;

        // 仅在朝向跟随相机模式读取实时相机方位角，北朝上模式跳过投影矩阵读取。
        var azimuth = snapshot.CameraAzimuthRadians;
        if (radarSettings.Orientation == RadarOrientationMode.CameraUp
            && _worldProjection is not null && _worldProjection.TryGetProjection(out var projection))
        {
            var viewProjection = projection.ViewProjection;
            azimuth = ExtractCameraAzimuthRadians(in viewProjection);
        }

        var canClickButtons = CanClickRadarHeaderButtons(radarSettings.ClickThrough, hudEditing);
        var canMoveOrResize = CanMoveOrResizeRadar(radarSettings.ClickThrough, radarSettings.LockPosition, hudEditing);
        var effectiveTransparent = radarSettings.TransparentBackground && !hudEditing;
        var windowFlags = ComputeRadarWindowFlags(
            radarSettings.ClickThrough,
            radarSettings.LockPosition,
            radarSettings.TransparentBackground,
            hudEditing);

        var scale = ImGuiHelpers.GlobalScale;
        using var theme = IslandTheme.Push(
            windowPaddingLogical: 8f,
            fadeId: RadarWindowFadeId,
            borderless: effectiveTransparent);
        var defaultSize = ComputeDefaultWindowSize(scale);
        if (_resetGeometryPending)
        {
            var viewport = ImGui.GetMainViewport();
            ImGui.SetNextWindowPos(ComputeDefaultWindowPos(viewport.WorkPos, viewport.WorkSize, scale), ImGuiCond.Always);
            ImGui.SetNextWindowSize(defaultSize, ImGuiCond.Always);
            _resetGeometryPending = false;
        }
        else
        {
            ImGui.SetNextWindowSize(defaultSize, ImGuiCond.FirstUseEver);
        }
        ImGui.SetNextWindowSizeConstraints(
            new Vector2(MinWindowSizeLogical * scale, (MinWindowSizeLogical + 28f) * scale),
            new Vector2(720f * scale, 760f * scale));

        using var window = UiWindow.Begin(ResolveWindowTitle(), windowFlags);
        if (!window.Visible)
            return;

        DrawHeaderBar(scale, effectiveTransparent, canClickButtons, canMoveOrResize);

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

        // 透明无标题栏模式且允许移动/缩放时，保留整个画布区域的拖拽移动能力（边缘仍可调整大小）。
        if (ShouldEnableTransparentCanvasDrag(
                radarSettings.ClickThrough,
                radarSettings.LockPosition,
                radarSettings.TransparentBackground,
                hudEditing))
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

        // 标点属于场地底图，危险范围、路径、角色和朝向始终绘制在其上方。
        if (radarSettings?.ShowFieldWaymarks != false)
            DrawFieldWaymarks(drawList, in transform, snapshot.FieldWaymarks);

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
        var selfIndex = -1;
        for (var i = 0; i < snapshot.EntityCount; i++)
        {
            ref readonly var ent = ref snapshot.Entities[i];
            if (ent.IsSelf)
            {
                // 集合时队友可能与自己重叠，最后再画自己的位置和面向。
                selfIndex = i;
                continue;
            }

            var p = transform.WorldToScreen(ent.PositionXZ);
            if (ent.IsBoss)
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

        if (selfIndex >= 0)
            DrawRadarSelfMarker(drawList, in transform, in snapshot.Entities[selfIndex], contrastBgCol);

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

    private void DrawHeaderBar(float scale, bool transparentBackground, bool canClickButtons, bool canMoveOrResize)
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

        if (clicked && canClickButtons && _conflictGuard?.IsBlocked != true)
        {
            ToggleAutoMove(settings);
            settings.Normalize();
            (_stateSource as MechanicsCoordinator)?.InvalidateEpoch();
            if (_pluginInterface is not null)
                _configuration.Save(_pluginInterface);
        }

        // 未锁定且未开启穿透时，允许按住标题栏空白区域（不含按钮）拖动整个雷达窗口。
        var dragWidth = buttonX - headerMin.X - 4f * scale;
        if (canMoveOrResize && dragWidth > 8f * scale)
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
