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
    private const string EastLabel = "E";
    private const string SouthLabel = "S";
    private const string WestLabel = "W";
    private const uint RadarWindowFadeId = 0x4D43_5244u; // "MCRD"
    private const float DefaultWindowSizeLogical = 280f;
    private const float DefaultCorridorHalfExtentYalms = 18f;
    internal const float BoundedArenaPaddingLogical = 16f;
    private const float HeaderButtonSideLogical = 22f;
    private const float HeaderBottomGapLogical = 6f;

    // 透明背景模式下的高对比黑底白框配色（ImGui ABGR）。
    internal const uint TransparentArenaBackgroundCol = 0xC00F0F0Fu;
    internal const uint TransparentArenaBorderCol = 0xFFFFFFFFu;
    internal const uint TransparentCollapsedIslandFillCol = 0xB0140A18u;

    // 正北方位标尺的鲜红色（ImGui ABGR：RGBA 255, 56, 56, 255）。
    internal const uint CardinalNorthCol = 0xFF3838FFu;

    // 危险态场地范围边框鲜红色及柔和红光晕（ImGui ABGR）。
    internal const uint ArenaDangerBorderCol = 0xFF2E2EFFu;
    internal const uint ArenaDangerBorderGlowCol = 0x4D2E2EFFu;

    // 危险区填充采用琥珀金色系（ImGui ABGR：RGB 128, 128, 0），按紧迫度区分不透明度并与红/白场地边框拉开反差。
    internal const uint HazardFillUrgentCol = 0x9E008080u;
    internal const uint HazardFillNormalCol = 0x80008080u;
    internal const uint HazardFillFutureCol = 0x40008080u;

    // 统一采用自绘浮岛标题栏（含暂停/运行自动移动切换按钮），固定为正方形且禁止拉伸变形。
    private const ImGuiWindowFlags RadarWindowFlags =
        ImGuiWindowFlags.NoTitleBar
        | ImGuiWindowFlags.NoResize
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

    private readonly ArenaClipWorkspace _clipWorkspace = new();
    private readonly RadarArenaClipCache _arenaClipCache = new();
    private string? _cachedTitleBase;
    private string _cachedWindowTitle = "Tactical Radar###ae4_mechanics_radar";
    private TraversalGuideTagCache _tags = TraversalGuideTagCache.CreateDefault();
    private bool _resetGeometryPending;
    private bool _hasToggleButtonRect;
    private Vector2 _lastToggleBtnMin;
    private Vector2 _lastToggleBtnMax;
    private bool _buttonInteractionArmed;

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

    internal static Vector2 ComputeWindowSize(float zoomScale, float dpiScale)
    {
        var safeScale = float.IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;
        var safeZoom = RadarUiSettings.NormalizeZoomScale(zoomScale);
        var side = MathF.Round(DefaultWindowSizeLogical * safeZoom * safeScale);
        return new Vector2(side, side);
    }

    internal static Vector2 ComputeDefaultWindowSize(float scale) =>
        ComputeWindowSize(RadarUiSettings.DefaultZoomScale, scale);

    internal static Vector2 ComputeDefaultWindowPos(
        Vector2 viewportWorkPos,
        Vector2 viewportWorkSize,
        float scale,
        float zoomScale = RadarUiSettings.DefaultZoomScale)
    {
        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var defaultSize = ComputeWindowSize(zoomScale, safeScale);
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

    /// <summary>纯函数：判断屏幕点是否落在矩形闭区间内。</summary>
    internal static bool IsPointInRect(Vector2 point, Vector2 min, Vector2 max) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y)
        && point.X >= min.X && point.X <= max.X
        && point.Y >= min.Y && point.Y <= max.Y;

    /// <summary>
    /// 纯函数：更新锁定模式下右上角按钮的交互就绪态。
    /// 仅当空手移入按钮区域时才放行交互，避免游戏内按住鼠标旋转视角扫过按钮时抢占焦点；
    /// 一旦就绪且按住左键点击期间保持放行，松开并移开后立即恢复穿透。
    /// </summary>
    internal static bool UpdateButtonPassThroughArm(
        bool currentlyArmed,
        bool hoveringButton,
        bool anyMouseDown,
        bool leftMouseDown)
    {
        if (currentlyArmed)
            return hoveringButton || leftMouseDown;

        return hoveringButton && !anyMouseDown;
    }

    private void ResetButtonPassThroughState()
    {
        _hasToggleButtonRect = false;
        _buttonInteractionArmed = false;
    }

    /// <summary>纯函数：判断当前帧是否允许拖动 2D 战术雷达窗口位置（锁定时禁用，HUD 布局编辑模式下临时恢复）。</summary>
    internal static bool CanMoveRadar(bool lockPosition, bool hudEditing) =>
        hudEditing || !lockPosition;

    /// <summary>纯函数：判断当前帧透明背景模式下是否应在画布区域启用拖拽移动。</summary>
    internal static bool ShouldEnableTransparentCanvasDrag(
        bool lockPosition,
        bool transparentBackground,
        bool hudEditing) =>
        transparentBackground && !hudEditing && CanMoveRadar(lockPosition, hudEditing);

    /// <summary>纯函数：计算 2D 战术雷达窗口的 ImGui 标志（始终禁止拉伸；锁定时穿透画布以便拖视角，按钮悬停放行时临时解除 NoInputs）。</summary>
    internal static ImGuiWindowFlags ComputeRadarWindowFlags(
        bool lockPosition,
        bool transparentBackground,
        bool hudEditing,
        bool allowButtonPassThrough = false)
    {
        var flags = RadarWindowFlags;
        var canMove = CanMoveRadar(lockPosition, hudEditing);
        var effectiveTransparent = transparentBackground && !hudEditing;
        if (!canMove)
        {
            flags |= ImGuiWindowFlags.NoMove;
            if (!allowButtonPassThrough)
                flags |= ImGuiWindowFlags.NoInputs;
        }
        if (effectiveTransparent)
            flags |= ImGuiWindowFlags.NoBackground;
        return flags;
    }

    /// <inheritdoc />
    public void Draw()
    {
        if (!_configuration.Mechanics.Radar.Enabled)
        {
            ResetButtonPassThroughState();
            return;
        }

        if (_conflictGuard?.EnforceAutoDisableIfBlocked(_configuration) == true)
        {
            ResetButtonPassThroughState();
            return;
        }

        if (_configuration.ShouldDisableInPvp(_combat.IsPvpArea))
        {
            ResetButtonPassThroughState();
            return;
        }

        var isRadarVisible = _stateSource.IsRadarVisible;
        if (!isRadarVisible || !_stateSource.TryGetSnapshot(out var snapshot))
        {
            ResetButtonPassThroughState();
            return;
        }

        var radarSettings = _configuration.Mechanics.Radar;
        var hudEditing = _hudEditMode?.IsActive == true;
        if (!ShouldRenderRadar(isRadarVisible, radarSettings.Visibility,
                snapshot.InCombat, _duty?.IsInDutyCondition() == true, hudEditing,
                _configuration.OverlayVisibility.HideDuringQuestEvent && _aura?.IsInQuestEventOrCutscene() == true))
        {
            ResetButtonPassThroughState();
            return;
        }

        // 仅在朝向跟随相机模式读取实时相机方位角，北朝上模式跳过投影矩阵读取。
        var azimuth = snapshot.CameraAzimuthRadians;
        if (radarSettings.Orientation == RadarOrientationMode.CameraUp
            && _worldProjection is not null && _worldProjection.TryGetProjection(out var projection))
        {
            var viewProjection = projection.ViewProjection;
            azimuth = ExtractCameraAzimuthRadians(in viewProjection);
        }

        var canMove = CanMoveRadar(radarSettings.LockPosition, hudEditing);
        var effectiveTransparent = radarSettings.TransparentBackground && !hudEditing;
        if (!canMove)
        {
            var hoveringBtn = _hasToggleButtonRect
                && IsPointInRect(ImGui.GetMousePos(), _lastToggleBtnMin, _lastToggleBtnMax);
            var leftDown = ImGui.IsMouseDown(ImGuiMouseButton.Left);
            var anyDown = leftDown
                || ImGui.IsMouseDown(ImGuiMouseButton.Right)
                || ImGui.IsMouseDown(ImGuiMouseButton.Middle);
            _buttonInteractionArmed = UpdateButtonPassThroughArm(_buttonInteractionArmed, hoveringBtn, anyDown, leftDown);
        }
        else
        {
            _buttonInteractionArmed = false;
        }

        var windowFlags = ComputeRadarWindowFlags(
            radarSettings.LockPosition,
            radarSettings.TransparentBackground,
            hudEditing,
            allowButtonPassThrough: _buttonInteractionArmed);

        var scale = ImGuiHelpers.GlobalScale;
        using var theme = IslandTheme.Push(
            windowPaddingLogical: 8f,
            fadeId: RadarWindowFadeId,
            borderless: effectiveTransparent);
        var windowSize = ComputeWindowSize(_stateSource.ZoomScale, scale);
        if (_resetGeometryPending)
        {
            var viewport = ImGui.GetMainViewport();
            ImGui.SetNextWindowPos(ComputeDefaultWindowPos(viewport.WorkPos, viewport.WorkSize, scale, _stateSource.ZoomScale), ImGuiCond.Always);
            _resetGeometryPending = false;
        }
        ImGui.SetNextWindowSize(windowSize, ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(windowSize, windowSize);

        using var window = UiWindow.Begin(ResolveWindowTitle(), windowFlags);
        if (!window.Visible)
        {
            ResetButtonPassThroughState();
            return;
        }

        DrawHeaderBar(scale, effectiveTransparent, canMove);

        var avail = ImGui.GetContentRegionAvail();
        if (avail.X < 32f || avail.Y < 32f)
            return;

        var canvasMin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(avail);

        // 窗口与画布已按 ZoomScale 等比缩放，此处固定传 1f 以保证场地始终完整占满正方形画布。
        var transform = ComputeTransform(
            snapshot,
            canvasMin,
            avail,
            _stateSource.OrientationMode,
            azimuth,
            zoomScale: 1f,
            scale);
        if (!transform.IsValid)
            return;

        _tags.RefreshIfNeeded(_localization);
        var drawList = ImGui.GetWindowDrawList();
        var dangerActive = radarSettings.ShowDangerHighlight && RadarDangerAlertEvaluator.Evaluate(snapshot).IsActive;
        var hasBoundedArenaBorder = RadarDangerAlertEvaluator.HasBoundedArenaBorder(snapshot);
        DrawLayers(
            drawList,
            in transform,
            snapshot,
            _configuration.Mechanics.Debug,
            radarSettings,
            in _tags,
            effectiveTransparent,
            _clipWorkspace,
            _arenaClipCache,
            dangerHighlight: dangerActive && hasBoundedArenaBorder);

        if (dangerActive && !hasBoundedArenaBorder)
            DrawDangerHighlight(drawList, transform, effectiveTransparent, scale);

        // 透明无标题栏模式且允许移动时，保留整个画布区域的拖拽移动能力。
        if (ShouldEnableTransparentCanvasDrag(
                radarSettings.LockPosition,
                radarSettings.TransparentBackground,
                hudEditing))
            IslandPanel.DragSurfaceAt("##ae4_radar_drag", canvasMin, avail, out _);
    }

    // 危险态仅画恒定红色外框（不闪烁），普通模式描窗口外框、透明背景模式描雷达画布外沿，均避开画布裁剪区域。
    private static void DrawDangerHighlight(ImDrawListPtr drawList, in RadarCanvasTransform transform, bool transparentBackground, float scale)
    {
        var (strokeThickness, glowThickness, inset) = RadarDangerAlertEvaluator.ComputeWindowBorderMetrics(scale);
        var glowCol = ImGui.GetColorU32(RadarDangerAlertEvaluator.ResolveGlowColor());
        var strokeCol = ImGui.GetColorU32(RadarDangerAlertEvaluator.ResolveStrokeColor());

        Vector2 min;
        Vector2 max;
        float rounding;
        if (transparentBackground)
        {
            min = transform.CanvasMin + new Vector2(inset, inset);
            max = transform.CanvasMax - new Vector2(inset, inset);
            rounding = 6f * scale;
        }
        else
        {
            var windowMin = ImGui.GetWindowPos();
            min = windowMin + new Vector2(inset, inset);
            max = windowMin + ImGui.GetWindowSize() - new Vector2(inset, inset);
            rounding = IslandTheme.WindowRounding * scale;
        }

        if (max.X <= min.X || max.Y <= min.Y)
            return;

        // 放开窗口 InnerClipRect（左右默认内缩半个 WindowPadding），避免贴外缘的竖向描边与圆角被裁切。
        using (ClipRectScope.FullScreen(drawList))
        {
            drawList.AddRect(min, max, glowCol, rounding, ImDrawFlags.None, glowThickness);
            drawList.AddRect(min, max, strokeCol, rounding, ImDrawFlags.None, strokeThickness);
        }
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

    internal static RadarCanvasTransform ComputeTransform(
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
            if (orientation == RadarOrientationMode.CameraUp)
            {
                var maxRadius = 0f;
                var ic = Math.Clamp(snapshot.IslandCount, 0, RadarRenderSnapshot.MaxIslands);
                for (var i = 0; i < ic; i++)
                    maxRadius = MathF.Max(maxRadius, snapshot.Islands[i].Bounds.ComputeMaxRadiusFrom(center));
                if (maxRadius <= 0f)
                {
                    var half = (islMax - islMin) * 0.5f;
                    maxRadius = MathF.Sqrt((half.X * half.X) + (half.Y * half.Y));
                }

                return RadarCanvasTransform.FitBounds(
                    canvasMinScreen,
                    logicalSize,
                    center,
                    maxRadius,
                    orientation,
                    cameraAzimuthRadians,
                    zoomScale,
                    safeDpi,
                    BoundedArenaPaddingLogical);
            }

            var halfExtent = (islMax - islMin) * 0.5f;
            return RadarCanvasTransform.FitBounds(
                canvasMinScreen,
                logicalSize,
                center,
                halfExtent,
                orientation,
                cameraAzimuthRadians,
                zoomScale,
                safeDpi,
                BoundedArenaPaddingLogical);
        }

        if (!snapshot.Arena.IsUnbounded)
        {
            var arena = snapshot.Arena;
            if (TryComputeArenaFit(in arena, canvasMinScreen, logicalSize, orientation, cameraAzimuthRadians, zoomScale, safeDpi, out var arenaTransform))
                return arenaTransform;
        }

        if (!snapshot.LearnedDeathwall.IsUnbounded)
        {
            var learned = snapshot.LearnedDeathwall;
            if (TryComputeArenaFit(in learned, canvasMinScreen, logicalSize, orientation, cameraAzimuthRadians, zoomScale, safeDpi, out var learnedTransform))
                return learnedTransform;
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

    private static bool TryComputeArenaFit(
        in ArenaBounds bounds,
        Vector2 canvasMinScreen,
        Vector2 logicalSize,
        RadarOrientationMode orientation,
        float cameraAzimuthRadians,
        float zoomScale,
        float dpiScale,
        out RadarCanvasTransform transform)
    {
        if (bounds.Kind == ArenaBoundsKind.Circle)
        {
            transform = RadarCanvasTransform.FitBounds(
                canvasMinScreen,
                logicalSize,
                bounds.Center,
                bounds.Param1,
                orientation,
                cameraAzimuthRadians,
                zoomScale,
                dpiScale,
                BoundedArenaPaddingLogical);
            return true;
        }

        if (!bounds.TryComputeAabb(out var min, out var max))
        {
            transform = default;
            return false;
        }

        var center = (min + max) * 0.5f;
        if (orientation == RadarOrientationMode.CameraUp)
        {
            var maxRadius = bounds.ComputeMaxRadiusFrom(center);
            if (maxRadius <= 0f)
            {
                var half = (max - min) * 0.5f;
                maxRadius = MathF.Sqrt((half.X * half.X) + (half.Y * half.Y));
            }

            transform = RadarCanvasTransform.FitBounds(
                canvasMinScreen,
                logicalSize,
                center,
                maxRadius,
                orientation,
                cameraAzimuthRadians,
                zoomScale,
                dpiScale,
                BoundedArenaPaddingLogical);
            return true;
        }

        var halfExtent = (max - min) * 0.5f;
        transform = RadarCanvasTransform.FitBounds(
            canvasMinScreen,
            logicalSize,
            center,
            halfExtent,
            orientation,
            cameraAzimuthRadians,
            zoomScale,
            dpiScale,
            BoundedArenaPaddingLogical);
        return true;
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
        bool transparentBackground,
        ArenaClipWorkspace? clipWorkspace = null,
        RadarArenaClipCache? arenaClipCache = null,
        bool dangerHighlight = false)
    {
        if (drawList.IsNull || !transform.IsValid)
            return;

        var showBossHitboxRings = radarSettings?.ShowBossHitboxRings ?? true;
        var showTraversalGuides = radarSettings?.ShowTraversalGuides ?? true;

        using var clip = new ClipRectScope(drawList, transform.CanvasMin, transform.CanvasMax);
        using var channels = DrawListChannelsScope.Split(drawList, 5, 0);

        // Layer 0: arena boundary / multi-island fills & SIPP corridor cells.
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
        var deckStyle = ComputeArenaDeckStyle(transparentBackground, hasIslands, scale, dangerHighlight);
        var learnedFillCol = WorldDraw3D.PackColor(new Vector4(0.95f, 0.42f, 0.18f, transparentBackground ? 0.16f : 0.08f));
        var learnedOutlineCol = WorldDraw3D.PackColor(new Vector4(0.98f, 0.48f, 0.20f, 0.92f));
        var islandCount = hasIslands ? Math.Clamp(snapshot.IslandCount, 0, RadarRenderSnapshot.MaxIslands) : 0;

        var savedFillFlags = drawList.Flags;
        if (hasIslands)
        {
            for (var i = 0; i < islandCount; i++)
            {
                ref readonly var island = ref snapshot.Islands[i];
                var fill = island.IsWalkableNow ? deckStyle.ArenaFillCol : deckStyle.CollapsedFillCol;
                DrawRadarBoundsFill(drawList, in transform, island.Bounds, fill, clipWorkspace);
            }
        }
        else if (!snapshot.Arena.IsUnbounded)
        {
            DrawRadarBoundsFill(drawList, in transform, snapshot.Arena, deckStyle.ArenaFillCol, clipWorkspace, arenaClipCache, snapshot.ArenaFingerprint);
        }

        if (!snapshot.LearnedDeathwall.IsUnbounded)
            DrawRadarBoundsFill(drawList, in transform, snapshot.LearnedDeathwall, learnedFillCol, clipWorkspace);

        drawList.Flags = savedFillFlags;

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

        // Layer 1: timed hazards clipped to bounded arena / active islands, then arena strokes on top.
        channels.SetCurrentChannel(1);
        var hasArena = !snapshot.Arena.IsUnbounded;
        var arenaLocal = snapshot.Arena;
        var learnedLocal = snapshot.LearnedDeathwall;
        var hasBoundedClip = hasIslands || hasArena || !learnedLocal.IsUnbounded;
        var anyWalkableIsland = false;
        if (hasIslands)
        {
            for (var i = 0; i < islandCount; i++)
            {
                if (snapshot.Islands[i].IsWalkableNow)
                {
                    anyWalkableIsland = true;
                    break;
                }
            }
        }

        if (clipWorkspace is not null && snapshot.HazardCount > 0)
        {
            var savedHazardFlags = drawList.Flags;
            drawList.Flags &= ~ImDrawListFlags.AntiAliasedFill;
            try
            {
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
                        clipWorkspace.ResetCovered();
                        for (var bucket = 0; bucket < 3; bucket++)
                        {
                            for (var i = 0; i < snapshot.HazardCount; i++)
                            {
                                ref readonly var item = ref snapshot.Hazards[i];
                                if (ComputeHazardUrgencyBucket(item.RemainingSec) != bucket)
                                    continue;

                                var fillCol = ComputeHazardFillColor(item.RemainingSec);
                                var prim = item.Primitive;
                                var groupId = prim.Kind == HazardKind.Cross ? -1 : i;
                                DrawHazardFillMerged(drawList, in transform, in islandBounds, in prim, groupId, clipWorkspace, fillCol);
                            }
                        }

                        DrawCoveredOuterEdgeAntialias(drawList, in transform, clipWorkspace);

                        for (var i = 0; i < snapshot.HazardCount; i++)
                        {
                            ref readonly var item = ref snapshot.Hazards[i];
                            if (item.Primitive.Kind != HazardKind.LineOfSight)
                                continue;
                            var prim = item.Primitive;
                            DrawLineOfSightBlockersClipped(drawList, in transform, in islandBounds, in prim, clipWorkspace);
                        }
                    }
                }
                else
                {
                    var clipArena = hasArena
                        ? arenaLocal
                        : !learnedLocal.IsUnbounded
                            ? learnedLocal
                            : ArenaBounds.CreateRect(
                                transform.WorldCenter,
                                (transform.ScreenSize.Length() * 0.5f / transform.PixelsPerYalm) + 2f,
                                (transform.ScreenSize.Length() * 0.5f / transform.PixelsPerYalm) + 2f);

                    clipWorkspace.ResetCovered();
                    for (var bucket = 0; bucket < 3; bucket++)
                    {
                        for (var i = 0; i < snapshot.HazardCount; i++)
                        {
                            ref readonly var item = ref snapshot.Hazards[i];
                            if (ComputeHazardUrgencyBucket(item.RemainingSec) != bucket)
                                continue;

                            var fillCol = ComputeHazardFillColor(item.RemainingSec);
                            var prim = item.Primitive;
                            var groupId = prim.Kind == HazardKind.Cross ? -1 : i;
                            DrawHazardFillMerged(drawList, in transform, in clipArena, in prim, groupId, clipWorkspace, fillCol);
                        }
                    }

                    DrawCoveredOuterEdgeAntialias(drawList, in transform, clipWorkspace);

                    for (var i = 0; i < snapshot.HazardCount; i++)
                    {
                        ref readonly var item = ref snapshot.Hazards[i];
                        if (item.Primitive.Kind != HazardKind.LineOfSight)
                            continue;
                        var prim = item.Primitive;
                        DrawLineOfSightBlockersClipped(drawList, in transform, in clipArena, in prim, clipWorkspace);
                    }
                }
            }
            finally
            {
                drawList.Flags = savedHazardFlags;
            }
        }
        else if (snapshot.HazardCount > 0)
        {
            var savedHazardFlags = drawList.Flags;
            drawList.Flags &= ~ImDrawListFlags.AntiAliasedFill;
            try
            {
                for (var bucket = 0; bucket < 3; bucket++)
                {
                    for (var i = 0; i < snapshot.HazardCount; i++)
                    {
                        ref readonly var item = ref snapshot.Hazards[i];
                        if (ComputeHazardUrgencyBucket(item.RemainingSec) != bucket)
                            continue;

                        var fillCol = ComputeHazardFillColor(item.RemainingSec);
                        var prim = item.Primitive;
                        DrawHazardShape(drawList, in transform, in prim, fillCol);
                    }
                }
            }
            finally
            {
                drawList.Flags = savedHazardFlags;
            }
        }

        // 场地边框后绘制于危险图形之上，保证贴边 AoE 下纯白/高对比轮廓依然清晰可读；危险态改为场地范围边框鲜红高亮。
        var hasBorderGlow = deckStyle.BorderGlowThickness > 0f && (deckStyle.ArenaBorderGlowCol >> 24) != 0u;
        var collapsedThickness = MathF.Max(transparentBackground ? 1.6f : 1.4f, (transparentBackground ? 2.0f : 1.5f) * scale);
        if (hasIslands)
        {
            if (hasBorderGlow)
            {
                for (var i = 0; i < islandCount; i++)
                {
                    ref readonly var island = ref snapshot.Islands[i];
                    if (island.IsWalkableNow)
                        DrawRadarBoundsStroke(drawList, in transform, island.Bounds, deckStyle.ArenaBorderGlowCol, deckStyle.BorderGlowThickness);
                }
            }

            for (var i = 0; i < islandCount; i++)
            {
                ref readonly var island = ref snapshot.Islands[i];
                var stroke = island.IsWalkableNow ? deckStyle.ArenaBorderCol : deckStyle.CollapsedBorderCol;
                var thickness = island.IsWalkableNow ? deckStyle.BorderThickness : collapsedThickness;
                DrawRadarBoundsStroke(drawList, in transform, island.Bounds, stroke, thickness);
            }
        }
        else if (!snapshot.Arena.IsUnbounded)
        {
            if (hasBorderGlow)
                DrawRadarBoundsStroke(drawList, in transform, snapshot.Arena, deckStyle.ArenaBorderGlowCol, deckStyle.BorderGlowThickness);
            DrawRadarBoundsStroke(drawList, in transform, snapshot.Arena, deckStyle.ArenaBorderCol, deckStyle.BorderThickness);
        }

        if (!snapshot.LearnedDeathwall.IsUnbounded)
        {
            if (!hasIslands && snapshot.Arena.IsUnbounded && dangerHighlight)
            {
                if (hasBorderGlow)
                    DrawRadarBoundsStroke(drawList, in transform, snapshot.LearnedDeathwall, deckStyle.ArenaBorderGlowCol, deckStyle.BorderGlowThickness);
                DrawRadarBoundsStroke(drawList, in transform, snapshot.LearnedDeathwall, deckStyle.ArenaBorderCol, deckStyle.BorderThickness);
            }
            else
            {
                DrawRadarBoundsStroke(drawList, in transform, snapshot.LearnedDeathwall, learnedOutlineCol, MathF.Max(1.4f, 1.5f * scale));
            }
        }

        // Layer 2: Stage-0 path (prefer TrajectorySegments, fallback Waypoints), traversal guides, future preview, knockbacks, and slot anchors.
        channels.SetCurrentChannel(2);
        var showArrows = radarSettings?.ShowMechanicArrows ?? true;
        if (showArrows)
            DrawStackAndTetherGuides(drawList, in transform, snapshot);
        DrawRadarKnockbacks(drawList, in transform, snapshot, showArrows);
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
        Span<Vector2> labels = stackalloc Vector2[8];
        var labelCount = 0;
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
                if (radarSettings?.ShowBossPositionals == true)
                    DrawBossPositionals(drawList, in transform, in ent);
                if (showBossHitboxRings)
                {
                    var bossCol = ImGui.ColorConvertFloat4ToU32(UiColors.Warning);
                    var bossCenterCol = ImGui.ColorConvertFloat4ToU32(UiColors.Warning with { W = 0.65f });
                    if (hasBoundedClip && clipWorkspace is not null)
                    {
                        DrawBossHitboxClipped(
                            drawList,
                            in transform,
                            snapshot,
                            in ent,
                            hasIslands,
                            islandCount,
                            anyWalkableIsland,
                            hasArena,
                            in arenaLocal,
                            in learnedLocal,
                            clipWorkspace,
                            bossCol,
                            bossCenterCol,
                            scale);
                    }
                    else
                    {
                        drawList.AddCircle(p, MathF.Max(4f, ent.HitboxRadius * transform.PixelsPerYalm), bossCol, 24, 1.8f);
                        drawList.AddCircleFilled(p, 2.5f * scale, bossCenterCol, 8);
                    }
                }
            }
            else if (ent.IsParty)
            {
                var allyCol = ImGui.ColorConvertFloat4ToU32(UiColors.Info);
                drawList.AddCircleFilled(p, 4.2f * scale, contrastBgCol, 10);
                drawList.AddCircleFilled(p, 3.2f * scale, allyCol, 10);
                if (radarSettings?.ShowPartyRoles != false && labelCount < labels.Length
                    && PartyLabel(in ent) is { } label)
                {
                    var center = PlaceRoleLabel(p, scale, labels[..labelCount]);
                    labels[labelCount++] = center;
                    DrawRadarLabel(drawList, center, label, allyCol, scale);
                }
            }
        }

        if (selfIndex >= 0)
            DrawRadarSelfMarker(drawList, in transform, in snapshot.Entities[selfIndex], contrastBgCol);

        // Layer 4: border cardinal labels (N/E/S/W), in-place DutyAction top-center pill badge & optional compact hazard labels (zero-allocation).
        channels.SetCurrentChannel(4);
        DrawRadarCardinalLabels(drawList, in transform, transparentBackground);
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

    private void DrawHeaderBar(float scale, bool transparentBackground, bool canMove)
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
        _lastToggleBtnMin = new Vector2(buttonX, buttonY);
        _lastToggleBtnMax = _lastToggleBtnMin + new Vector2(btnSidePx, btnSidePx);
        _hasToggleButtonRect = true;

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

        if (clicked && _conflictGuard?.IsBlocked != true)
        {
            ToggleAutoMove(settings);
            settings.Normalize();
            (_stateSource as MechanicsCoordinator)?.InvalidateEpoch();
            if (_pluginInterface is not null)
                _configuration.Save(_pluginInterface);
        }

        // 未锁定且未开启穿透时，允许按住标题栏空白区域（不含按钮）拖动整个雷达窗口。
        var dragWidth = buttonX - headerMin.X - 4f * scale;
        if (canMove && dragWidth > 8f * scale)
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
