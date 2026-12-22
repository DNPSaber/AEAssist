using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>2D 战术雷达朝向模式。</summary>
public enum RadarOrientationMode
{
    /// <summary>北朝上：世界 -Z 指向画布上方，+X 指向画布右方。</summary>
    NorthUp = 0,

    /// <summary>相机朝上：按相机方位角旋转，使相机正前方指向画布上方。</summary>
    CameraUp = 1,
}

/// <summary>
/// 纯逻辑世界坐标（FFXIV XZ 平面：<c>+X</c> 东、<c>+Z</c> 南、朝向 <c>rot</c> 对应 <c>(sin rot, cos rot)</c>）
/// 与 2D 雷达画布屏幕像素坐标的双向映射结构体。零原生 ImGui 依赖，可直接用于无头单元测试。
/// DPI 缩放严格仅乘一次：逻辑像素尺寸、内边距与每雅尔姆逻辑像素倍率均统一乘以 <see cref="DpiScale"/>。
/// </summary>
public readonly struct RadarCanvasTransform
{
    /// <summary>允许的最小手动缩放倍率。</summary>
    public const float MinZoom = 0.1f;

    /// <summary>允许的最大手动缩放倍率。</summary>
    public const float MaxZoom = 20f;

    /// <summary>最小视野半宽（yalms），防止除零。</summary>
    public const float MinHalfExtentYalms = 0.5f;

    /// <summary>默认画布内边距（逻辑像素）。</summary>
    public const float DefaultPaddingLogical = 8f;

    private const float MinPixelsPerYalm = 1e-4f;

    private readonly float _rotationRadians;
    private readonly float _cosRot;
    private readonly float _sinRot;

    /// <summary>画布左上角（屏幕物理像素）。</summary>
    public Vector2 CanvasMin { get; }

    /// <summary>画布右下角（屏幕物理像素）。</summary>
    public Vector2 CanvasMax { get; }

    /// <summary>画布中心（屏幕物理像素）。</summary>
    public Vector2 CanvasCenter { get; }

    /// <summary>画布逻辑尺寸（逻辑像素，未乘 DPI）。</summary>
    public Vector2 LogicalSize { get; }

    /// <summary>画布屏幕尺寸（物理像素，等于 <see cref="LogicalSize"/> 乘以 <see cref="DpiScale"/>）。</summary>
    public Vector2 ScreenSize { get; }

    /// <summary>画布中心对应的世界坐标 <c>(X, Z)</c>。</summary>
    public Vector2 WorldCenter { get; }

    /// <summary>朝向模式（北朝上或相机朝上）。</summary>
    public RadarOrientationMode Orientation { get; }

    /// <summary>相机方位角（弧度，FFXIV 约定：前向 = <c>(sin a, cos a)</c>；北朝上模式保留记录但不参与旋转）。</summary>
    public float CameraAzimuthRadians { get; }

    /// <summary>基础缩放比例（逻辑像素 / yalm，不含 <see cref="Zoom"/> 与 <see cref="DpiScale"/>）。</summary>
    public float BaseLogicalPixelsPerYalm { get; }

    /// <summary>手动缩放倍率（已钳制到 <c>[MinZoom, MaxZoom]</c>）。</summary>
    public float Zoom { get; }

    /// <summary>DPI 缩放系数（<c>ImGuiHelpers.GlobalScale</c>），严格仅乘一次。</summary>
    public float DpiScale { get; }

    /// <summary>当前有效逻辑比例（逻辑像素 / yalm，等于 <see cref="BaseLogicalPixelsPerYalm"/> * <see cref="Zoom"/>）。</summary>
    public float LogicalPixelsPerYalm { get; }

    /// <summary>当前有效屏幕比例（屏幕物理像素 / yalm，等于 <see cref="LogicalPixelsPerYalm"/> * <see cref="DpiScale"/>）。</summary>
    public float PixelsPerYalm { get; }

    /// <summary>当前视图是否为有效可绘制区域。</summary>
    public bool IsValid => ScreenSize.X > 0f && ScreenSize.Y > 0f && PixelsPerYalm > MinPixelsPerYalm;

    private RadarCanvasTransform(
        Vector2 canvasMin,
        Vector2 logicalSize,
        Vector2 worldCenter,
        float baseLogicalPixelsPerYalm,
        RadarOrientationMode orientation,
        float cameraAzimuthRadians,
        float zoom,
        float dpiScale)
    {
        var safeDpi = SanitizeDpiScale(dpiScale);
        var safeLogicalSize = new Vector2(
            SanitizeNonNegative(logicalSize.X),
            SanitizeNonNegative(logicalSize.Y));
        var safeMin = SanitizeVector2(canvasMin);
        var safeCenter = SanitizeVector2(worldCenter);
        var safeZoom = SanitizeZoom(zoom);
        var safeBase = float.IsFinite(baseLogicalPixelsPerYalm) && baseLogicalPixelsPerYalm > MinPixelsPerYalm
            ? baseLogicalPixelsPerYalm
            : MinPixelsPerYalm;
        var safeAzimuth = float.IsFinite(cameraAzimuthRadians) ? cameraAzimuthRadians : 0f;

        DpiScale = safeDpi;
        LogicalSize = safeLogicalSize;
        ScreenSize = safeLogicalSize * safeDpi;
        CanvasMin = safeMin;
        CanvasMax = safeMin + ScreenSize;
        CanvasCenter = safeMin + ScreenSize * 0.5f;
        WorldCenter = safeCenter;
        Orientation = orientation;
        CameraAzimuthRadians = safeAzimuth;
        BaseLogicalPixelsPerYalm = safeBase;
        Zoom = safeZoom;
        LogicalPixelsPerYalm = safeBase * safeZoom;
        PixelsPerYalm = MathF.Max(MinPixelsPerYalm, LogicalPixelsPerYalm * safeDpi);

        // NorthUp 时无旋转（phi = 0）；CameraUp 时旋转 phi = cameraAzimuth - π，使相机前向 (sin a, cos a) 映射到屏幕上方 (0, -1)。
        _rotationRadians = orientation == RadarOrientationMode.CameraUp
            ? NormalizeRadians(safeAzimuth - MathF.PI)
            : 0f;
        (_sinRot, _cosRot) = MathF.SinCos(_rotationRadians);
    }

    /// <summary>按逻辑尺寸与每雅尔姆基础逻辑像素创建坐标映射；<paramref name="dpiScale"/> 严格仅乘一次。</summary>
    public static RadarCanvasTransform Create(
        Vector2 canvasMinScreen,
        Vector2 logicalSize,
        Vector2 worldCenter,
        float baseLogicalPixelsPerYalm,
        RadarOrientationMode orientation = RadarOrientationMode.NorthUp,
        float cameraAzimuthRadians = 0f,
        float zoom = 1f,
        float dpiScale = 1f)
        => new(canvasMinScreen, logicalSize, worldCenter, baseLogicalPixelsPerYalm, orientation, cameraAzimuthRadians, zoom, dpiScale);

    /// <summary>
    /// 按给定世界中心与方形/圆形视野半径自动贴合画布（旋转相机时缩放恒定不呼吸），
    /// 适用于 Boss 圆形/方形场地或以玩家为中心的走廊视野。
    /// </summary>
    public static RadarCanvasTransform FitBounds(
        Vector2 canvasMinScreen,
        Vector2 logicalSize,
        Vector2 worldCenter,
        float halfExtentYalms,
        RadarOrientationMode orientation = RadarOrientationMode.NorthUp,
        float cameraAzimuthRadians = 0f,
        float zoom = 1f,
        float dpiScale = 1f,
        float paddingLogical = DefaultPaddingLogical)
    {
        var safeLogical = new Vector2(SanitizeNonNegative(logicalSize.X), SanitizeNonNegative(logicalSize.Y));
        var safeHalfExtent = SanitizeHalfExtent(halfExtentYalms);
        var safePadding = SanitizeNonNegative(paddingLogical);
        var usableLogicalRadius = MathF.Max(1f, MathF.Min(safeLogical.X, safeLogical.Y) * 0.5f - safePadding);
        var baseLogicalPpy = usableLogicalRadius / safeHalfExtent;
        return new(canvasMinScreen, safeLogical, worldCenter, baseLogicalPpy, orientation, cameraAzimuthRadians, zoom, dpiScale);
    }

    /// <summary>
    /// 按给定世界中心与矩形半尺寸 <c>(halfX, halfZ)</c> 自动贴合画布；
    /// 在 <see cref="RadarOrientationMode.CameraUp"/> 下会按旋转后的外接包围盒计算贴合比例，确保矩形四角均落入画布内。
    /// </summary>
    public static RadarCanvasTransform FitBounds(
        Vector2 canvasMinScreen,
        Vector2 logicalSize,
        Vector2 worldCenter,
        Vector2 halfExtentYalms,
        RadarOrientationMode orientation = RadarOrientationMode.NorthUp,
        float cameraAzimuthRadians = 0f,
        float zoom = 1f,
        float dpiScale = 1f,
        float paddingLogical = DefaultPaddingLogical)
    {
        var safeLogical = new Vector2(SanitizeNonNegative(logicalSize.X), SanitizeNonNegative(logicalSize.Y));
        var hx = SanitizeHalfExtent(halfExtentYalms.X);
        var hz = SanitizeHalfExtent(halfExtentYalms.Y);
        var safePadding = SanitizeNonNegative(paddingLogical);

        var usableHalfW = MathF.Max(1f, safeLogical.X * 0.5f - safePadding);
        var usableHalfH = MathF.Max(1f, safeLogical.Y * 0.5f - safePadding);

        float effHalfW;
        float effHalfH;
        if (orientation == RadarOrientationMode.CameraUp)
        {
            var safeAzimuth = float.IsFinite(cameraAzimuthRadians) ? cameraAzimuthRadians : 0f;
            var (sinRot, cosRot) = MathF.SinCos(NormalizeRadians(safeAzimuth - MathF.PI));
            var absCos = MathF.Abs(cosRot);
            var absSin = MathF.Abs(sinRot);
            effHalfW = hx * absCos + hz * absSin;
            effHalfH = hx * absSin + hz * absCos;
        }
        else
        {
            effHalfW = hx;
            effHalfH = hz;
        }

        var baseLogicalPpy = MathF.Min(usableHalfW / MathF.Max(MinHalfExtentYalms, effHalfW),
            usableHalfH / MathF.Max(MinHalfExtentYalms, effHalfH));
        return new(canvasMinScreen, safeLogical, worldCenter, baseLogicalPpy, orientation, cameraAzimuthRadians, zoom, dpiScale);
    }

    /// <summary>
    /// 当调用方已拿到屏幕物理像素矩形（如 <c>ImGui.GetContentRegionAvail()</c>）时自动贴合视野，
    /// 内部先反算逻辑尺寸以保证 <paramref name="dpiScale"/> 绝不重复相乘。
    /// </summary>
    public static RadarCanvasTransform FitScreenRect(
        Vector2 canvasMinScreen,
        Vector2 screenSize,
        Vector2 worldCenter,
        float halfExtentYalms,
        RadarOrientationMode orientation = RadarOrientationMode.NorthUp,
        float cameraAzimuthRadians = 0f,
        float zoom = 1f,
        float dpiScale = 1f,
        float paddingLogical = DefaultPaddingLogical)
    {
        var safeDpi = SanitizeDpiScale(dpiScale);
        var logicalSize = new Vector2(SanitizeNonNegative(screenSize.X), SanitizeNonNegative(screenSize.Y)) / safeDpi;
        return FitBounds(canvasMinScreen, logicalSize, worldCenter, halfExtentYalms, orientation, cameraAzimuthRadians, zoom, safeDpi, paddingLogical);
    }

    /// <summary>保持当前画布矩形、朝向、缩放与 DPI，重新贴合给定世界中心与视野半宽。</summary>
    public RadarCanvasTransform FitBounds(Vector2 worldCenter, float halfExtentYalms, float paddingLogical = DefaultPaddingLogical)
        => FitBounds(CanvasMin, LogicalSize, worldCenter, halfExtentYalms, Orientation, CameraAzimuthRadians, Zoom, DpiScale, paddingLogical);

    /// <summary>保持当前画布矩形、朝向、缩放与 DPI，重新贴合给定世界中心与矩形半尺寸。</summary>
    public RadarCanvasTransform FitBounds(Vector2 worldCenter, Vector2 halfExtentYalms, float paddingLogical = DefaultPaddingLogical)
        => FitBounds(CanvasMin, LogicalSize, worldCenter, halfExtentYalms, Orientation, CameraAzimuthRadians, Zoom, DpiScale, paddingLogical);

    /// <summary>返回调整手动缩放倍率后的新映射。</summary>
    public RadarCanvasTransform WithZoom(float zoom)
        => new(CanvasMin, LogicalSize, WorldCenter, BaseLogicalPixelsPerYalm, Orientation, CameraAzimuthRadians, zoom, DpiScale);

    /// <summary>返回切换朝向模式或相机方位角后的新映射。</summary>
    public RadarCanvasTransform WithOrientation(RadarOrientationMode orientation, float cameraAzimuthRadians = 0f)
        => new(CanvasMin, LogicalSize, WorldCenter, BaseLogicalPixelsPerYalm, orientation, cameraAzimuthRadians, Zoom, DpiScale);

    /// <summary>返回平移世界中心后的新映射。</summary>
    public RadarCanvasTransform WithWorldCenter(Vector2 worldCenter)
        => new(CanvasMin, LogicalSize, worldCenter, BaseLogicalPixelsPerYalm, Orientation, CameraAzimuthRadians, Zoom, DpiScale);

    /// <summary>将世界坐标 <c>(X, Z)</c> 映射到画布屏幕物理像素坐标。</summary>
    public Vector2 WorldToScreen(Vector2 worldXZ)
    {
        var dx = worldXZ.X - WorldCenter.X;
        var dz = worldXZ.Y - WorldCenter.Y;
        var u = dx * _cosRot - dz * _sinRot;
        var v = dx * _sinRot + dz * _cosRot;
        return new Vector2(
            CanvasCenter.X + u * PixelsPerYalm,
            CanvasCenter.Y + v * PixelsPerYalm);
    }

    /// <summary>将 FFXIV 世界坐标 <see cref="Vector3"/>（忽略 Y 轴，取 X/Z）映射到画布屏幕物理像素坐标。</summary>
    public Vector2 WorldToScreen(Vector3 worldPos)
        => WorldToScreen(new Vector2(worldPos.X, worldPos.Z));

    /// <summary>将画布屏幕物理像素坐标反算为世界坐标 <c>(X, Z)</c>。</summary>
    public Vector2 ScreenToWorld(Vector2 screenPos)
    {
        var invScale = 1f / PixelsPerYalm;
        var u = (screenPos.X - CanvasCenter.X) * invScale;
        var v = (screenPos.Y - CanvasCenter.Y) * invScale;
        var dx = u * _cosRot + v * _sinRot;
        var dz = -u * _sinRot + v * _cosRot;
        return new Vector2(WorldCenter.X + dx, WorldCenter.Y + dz);
    }

    /// <summary>将画布屏幕物理像素坐标反算为世界三维坐标 <c>(X, y, Z)</c>。</summary>
    public Vector3 ScreenToWorld3(Vector2 screenPos, float y = 0f)
    {
        var xz = ScreenToWorld(screenPos);
        return new Vector3(xz.X, y, xz.Y);
    }

    /// <summary>将世界朝向角（弧度，FFXIV 方向 <c>(sin rot, cos rot)</c>）转换为画布屏幕空间的单位方向向量。</summary>
    public Vector2 WorldDirectionToScreen(float facingRadians)
    {
        var rel = facingRadians - _rotationRadians;
        var (sin, cos) = MathF.SinCos(rel);
        return new Vector2(sin, cos);
    }

    /// <summary>将世界平面方向向量 <c>(dx, dz)</c> 旋转到画布屏幕空间方向向量（不做平移与缩放）。</summary>
    public Vector2 WorldDirectionToScreen(Vector2 worldDirXZ)
        => new(
            worldDirXZ.X * _cosRot - worldDirXZ.Y * _sinRot,
            worldDirXZ.X * _sinRot + worldDirXZ.Y * _cosRot);

    /// <summary>将画布屏幕空间方向向量反算为世界朝向角（弧度，落在 <c>[-π, π)</c>）；零向量或非有限输入返回 false。</summary>
    public bool TryScreenDirectionToWorldFacing(Vector2 screenDir, out float facingRadians)
    {
        facingRadians = 0f;
        if (!float.IsFinite(screenDir.X) || !float.IsFinite(screenDir.Y))
            return false;
        if (screenDir.X == 0f && screenDir.Y == 0f)
            return false;

        facingRadians = NormalizeRadians(MathF.Atan2(screenDir.X, screenDir.Y) + _rotationRadians);
        return true;
    }

    /// <summary>将 FFXIV 世界朝向角转换为 ImGui 屏幕极角（0 为 +X 右向，顺时针向 +Y 下向递增）。</summary>
    public float WorldFacingToScreenAngle(float facingRadians)
        => (MathF.PI * 0.5f) - (facingRadians - _rotationRadians);

    /// <summary>将世界长度（yalms）换算为屏幕物理像素长度（已含单次 DPI 缩放）。</summary>
    public float WorldLengthToPixels(float yalms)
        => yalms * PixelsPerYalm;

    /// <summary>将屏幕物理像素长度反算为世界长度（yalms）。</summary>
    public float PixelsToWorldLength(float pixels)
        => pixels / PixelsPerYalm;

    /// <summary>将逻辑像素（如线宽、标记半径）按 <see cref="DpiScale"/> 缩放一次为屏幕物理像素。</summary>
    public float ScaleLogical(float logicalPixels)
        => logicalPixels * DpiScale;

    /// <summary>判断屏幕像素点是否落在画布矩形内（允许按物理像素外扩或内缩 <paramref name="marginPixels"/>）。</summary>
    public bool IsScreenPointVisible(Vector2 screenPos, float marginPixels = 0f)
    {
        if (!float.IsFinite(screenPos.X) || !float.IsFinite(screenPos.Y) || !float.IsFinite(marginPixels))
            return false;

        return screenPos.X >= CanvasMin.X - marginPixels
            && screenPos.X <= CanvasMax.X + marginPixels
            && screenPos.Y >= CanvasMin.Y - marginPixels
            && screenPos.Y <= CanvasMax.Y + marginPixels;
    }

    /// <summary>判断世界点 <c>(X, Z)</c> 是否落在当前画布可见范围内。</summary>
    public bool IsWorldPointVisible(Vector2 worldXZ, float marginYalms = 0f)
    {
        if (!float.IsFinite(worldXZ.X) || !float.IsFinite(worldXZ.Y) || !float.IsFinite(marginYalms))
            return false;

        return IsScreenPointVisible(WorldToScreen(worldXZ), marginYalms * PixelsPerYalm);
    }

    /// <summary>判断以 <paramref name="worldCenter"/> 为圆心、<paramref name="radiusYalms"/> 为半径的圆是否与画布相交。</summary>
    public bool IsWorldCircleVisible(Vector2 worldCenter, float radiusYalms)
    {
        if (!float.IsFinite(worldCenter.X) || !float.IsFinite(worldCenter.Y) || !float.IsFinite(radiusYalms) || radiusYalms < 0f)
            return false;

        var screenCenter = WorldToScreen(worldCenter);
        var radiusPx = radiusYalms * PixelsPerYalm;
        var closestX = Math.Clamp(screenCenter.X, CanvasMin.X, CanvasMax.X);
        var closestY = Math.Clamp(screenCenter.Y, CanvasMin.Y, CanvasMax.Y);
        var dx = screenCenter.X - closestX;
        var dy = screenCenter.Y - closestY;
        return (dx * dx) + (dy * dy) <= radiusPx * radiusPx;
    }

    /// <summary>判断屏幕空间包围盒是否与画布相交。</summary>
    public bool IsScreenBoundsVisible(Vector2 boundsMin, Vector2 boundsMax)
    {
        if (!float.IsFinite(boundsMin.X) || !float.IsFinite(boundsMin.Y)
            || !float.IsFinite(boundsMax.X) || !float.IsFinite(boundsMax.Y))
            return false;

        return boundsMax.X >= CanvasMin.X && boundsMin.X <= CanvasMax.X
            && boundsMax.Y >= CanvasMin.Y && boundsMin.Y <= CanvasMax.Y;
    }

    internal static float NormalizeRadians(float radians)
    {
        var normalized = radians % MathF.Tau;
        if (normalized >= MathF.PI) normalized -= MathF.Tau;
        if (normalized < -MathF.PI) normalized += MathF.Tau;
        return normalized;
    }

    private static float SanitizeDpiScale(float dpiScale)
        => float.IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;

    private static float SanitizeZoom(float zoom)
        => float.IsFinite(zoom) ? Math.Clamp(zoom, MinZoom, MaxZoom) : 1f;

    private static float SanitizeHalfExtent(float halfExtent)
        => float.IsFinite(halfExtent) ? MathF.Max(MinHalfExtentYalms, halfExtent) : MinHalfExtentYalms;

    private static float SanitizeNonNegative(float value)
        => float.IsFinite(value) ? MathF.Max(0f, value) : 0f;

    private static Vector2 SanitizeVector2(Vector2 value)
        => new(float.IsFinite(value.X) ? value.X : 0f, float.IsFinite(value.Y) ? value.Y : 0f);
}

/// <summary>
/// 2D 战术雷达的零堆分配几何采样器、路径裁剪与 <see cref="ImDrawListPtr"/> 绘制原语。
/// 纯逻辑采样与裁剪函数仅操作 <see cref="RadarCanvasTransform"/> 与 <see cref="Span{T}"/>，不触碰原生 ImGui；
/// 绘制函数自动乘单次 DPI 并提供凸多边形/环面/十字无重绘叠色的绘制支持。
/// </summary>
public static class UiRadarCanvas
{
    /// <summary>自动细分圆弧时的最小段数。</summary>
    public const int MinCircleSegments = 12;

    /// <summary>自动细分圆弧时的最大段数。</summary>
    public const int MaxCircleSegments = 64;

    private const float FullCircleEpsilon = 1e-4f;
    private const float ContinuityEpsilonSq = 1e-4f;

    /// <summary>基于当前 ImGui 光标位置与 <see cref="ImGuiHelpers.GlobalScale"/> 创建贴合视野的雷达坐标映射。</summary>
    public static RadarCanvasTransform CreateTransformAtCursor(
        Vector2 logicalSize,
        Vector2 worldCenter,
        float halfExtentYalms,
        RadarOrientationMode orientation = RadarOrientationMode.NorthUp,
        float cameraAzimuthRadians = 0f,
        float zoom = 1f,
        float paddingLogical = RadarCanvasTransform.DefaultPaddingLogical)
        => RadarCanvasTransform.FitBounds(
            ImGui.GetCursorScreenPos(),
            logicalSize,
            worldCenter,
            halfExtentYalms,
            orientation,
            cameraAzimuthRadians,
            zoom,
            ImGuiHelpers.GlobalScale,
            paddingLogical);

    /// <summary>基于已有屏幕物理像素区域（如 <c>ImGui.GetContentRegionAvail()</c>）与 <see cref="ImGuiHelpers.GlobalScale"/> 创建雷达坐标映射。</summary>
    public static RadarCanvasTransform CreateTransformInScreenRect(
        Vector2 canvasMinScreen,
        Vector2 screenSize,
        Vector2 worldCenter,
        float halfExtentYalms,
        RadarOrientationMode orientation = RadarOrientationMode.NorthUp,
        float cameraAzimuthRadians = 0f,
        float zoom = 1f,
        float paddingLogical = RadarCanvasTransform.DefaultPaddingLogical)
        => RadarCanvasTransform.FitScreenRect(
            canvasMinScreen,
            screenSize,
            worldCenter,
            halfExtentYalms,
            orientation,
            cameraAzimuthRadians,
            zoom,
            ImGuiHelpers.GlobalScale,
            paddingLogical);

    /// <summary>纯逻辑：按屏幕半径与弧长计算自适应圆弧段数。</summary>
    public static int ComputeArcSegments(float radiusPixels, float sweepRadians, int minSegments = 4, int maxSegments = MaxCircleSegments)
    {
        var clampedMin = Math.Max(1, minSegments);
        var clampedMax = Math.Max(clampedMin, maxSegments);
        if (!float.IsFinite(radiusPixels) || radiusPixels <= 0f || !float.IsFinite(sweepRadians) || sweepRadians <= 0f)
            return clampedMin;

        var arcLength = radiusPixels * sweepRadians;
        // 目标弦长约 6 物理像素，兼顾边缘平滑与顶点数预算。
        var desired = (int)MathF.Ceiling(arcLength / 6f);
        return Math.Clamp(desired, clampedMin, clampedMax);
    }

    /// <summary>
    /// 纯逻辑：将世界圆形采样为屏幕顺时针（CW）凸多边形顶点序列。
    /// 返回写入 <paramref name="destination"/> 的顶点数；参数无效或缓冲不足（&lt;3）返回 0。
    /// </summary>
    public static int SampleCircle(
        in RadarCanvasTransform transform,
        Vector2 worldCenter,
        float radiusYalms,
        Span<Vector2> destination,
        int segments = 0)
    {
        if (!IsFinite(worldCenter) || !float.IsFinite(radiusYalms) || radiusYalms <= 0f || destination.Length < 3)
            return 0;

        var center = transform.WorldToScreen(worldCenter);
        var radiusPx = transform.WorldLengthToPixels(radiusYalms);
        if (!float.IsFinite(radiusPx) || radiusPx <= 0f)
            return 0;

        var count = segments > 0
            ? Math.Clamp(segments, 3, destination.Length)
            : Math.Min(destination.Length, ComputeArcSegments(radiusPx, MathF.Tau, MinCircleSegments, MaxCircleSegments));

        var step = MathF.Tau / count;
        for (var i = 0; i < count; i++)
        {
            var (sin, cos) = MathF.SinCos(i * step);
            destination[i] = new Vector2(center.X + cos * radiusPx, center.Y + sin * radiusPx);
        }

        return count;
    }

    /// <summary>
    /// 纯逻辑：将世界扇形采样为屏幕顺时针（CW）闭合多边形顶点序列（顶点 0 为圆心，后接外弧顶点；整圆时退化为圆周顶点）。
    /// 返回写入的顶点数；参数无效或缓冲不足返回 0。
    /// </summary>
    public static int SampleCone(
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float radiusYalms,
        float halfAngleRadians,
        Span<Vector2> destination,
        int arcSegments = 0)
    {
        if (!IsFinite(worldOrigin) || !float.IsFinite(facingRadians) || !float.IsFinite(radiusYalms) || radiusYalms <= 0f
            || !float.IsFinite(halfAngleRadians) || halfAngleRadians <= 0f || halfAngleRadians > MathF.PI + FullCircleEpsilon)
            return 0;

        if (halfAngleRadians >= MathF.PI - FullCircleEpsilon)
            return SampleCircle(transform, worldOrigin, radiusYalms, destination, arcSegments);

        if (destination.Length < 3)
            return 0;

        var origin = transform.WorldToScreen(worldOrigin);
        var radiusPx = transform.WorldLengthToPixels(radiusYalms);
        var maxArcSegments = destination.Length - 2;
        var sweep = halfAngleRadians * 2f;
        var segs = arcSegments > 0
            ? Math.Clamp(arcSegments, 1, maxArcSegments)
            : Math.Min(maxArcSegments, ComputeArcSegments(radiusPx, sweep, 3, MaxCircleSegments));

        var centerAngle = transform.WorldFacingToScreenAngle(facingRadians);
        var startAngle = centerAngle - halfAngleRadians;
        var step = sweep / segs;

        destination[0] = origin;
        for (var i = 0; i <= segs; i++)
        {
            var (sin, cos) = MathF.SinCos(startAngle + i * step);
            destination[i + 1] = new Vector2(origin.X + cos * radiusPx, origin.Y + sin * radiusPx);
        }

        return segs + 2;
    }

    /// <summary>
    /// 纯逻辑：将世界月环（Donut）采样为角度一一对应的外圆与内圆顺时针顶点序列，
    /// 供调用方逐段构造顺时针凸四边形 <c>(outer[i], outer[next], inner[next], inner[i])</c> 或闭合描边。
    /// </summary>
    public static int SampleDonutRings(
        in RadarCanvasTransform transform,
        Vector2 worldCenter,
        float innerRadiusYalms,
        float outerRadiusYalms,
        Span<Vector2> outerDestination,
        Span<Vector2> innerDestination,
        int segments = 0)
    {
        if (!IsFinite(worldCenter) || !float.IsFinite(innerRadiusYalms) || !float.IsFinite(outerRadiusYalms)
            || innerRadiusYalms < 0f || outerRadiusYalms <= innerRadiusYalms)
            return 0;

        var capacity = Math.Min(outerDestination.Length, innerDestination.Length);
        if (capacity < 3)
            return 0;

        var center = transform.WorldToScreen(worldCenter);
        var innerPx = transform.WorldLengthToPixels(innerRadiusYalms);
        var outerPx = transform.WorldLengthToPixels(outerRadiusYalms);
        var count = segments > 0
            ? Math.Clamp(segments, 3, capacity)
            : Math.Min(capacity, ComputeArcSegments(outerPx, MathF.Tau, MinCircleSegments, MaxCircleSegments));

        var step = MathF.Tau / count;
        for (var i = 0; i < count; i++)
        {
            var (sin, cos) = MathF.SinCos(i * step);
            outerDestination[i] = new Vector2(center.X + cos * outerPx, center.Y + sin * outerPx);
            innerDestination[i] = new Vector2(center.X + cos * innerPx, center.Y + sin * innerPx);
        }

        return count;
    }

    /// <summary>
    /// 纯逻辑：将世界扇环（DonutSector）采样为角度一一对应的外弧与内弧顶点序列（长度均为返回值），
    /// 供凸四边形条带填充使用。
    /// </summary>
    public static int SampleDonutSectorArcs(
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float innerRadiusYalms,
        float outerRadiusYalms,
        float halfAngleRadians,
        Span<Vector2> outerArc,
        Span<Vector2> innerArc,
        int arcSegments = 0)
    {
        if (!IsFinite(worldOrigin) || !float.IsFinite(facingRadians)
            || !float.IsFinite(innerRadiusYalms) || !float.IsFinite(outerRadiusYalms)
            || innerRadiusYalms < 0f || outerRadiusYalms <= innerRadiusYalms
            || !float.IsFinite(halfAngleRadians) || halfAngleRadians <= 0f || halfAngleRadians > MathF.PI + FullCircleEpsilon)
            return 0;

        var capacity = Math.Min(outerArc.Length, innerArc.Length);
        if (capacity < 2)
            return 0;

        var clampedHalf = Math.Min(halfAngleRadians, MathF.PI);
        var origin = transform.WorldToScreen(worldOrigin);
        var innerPx = transform.WorldLengthToPixels(innerRadiusYalms);
        var outerPx = transform.WorldLengthToPixels(outerRadiusYalms);
        var sweep = clampedHalf * 2f;
        var maxSegs = capacity - 1;
        var segs = arcSegments > 0
            ? Math.Clamp(arcSegments, 1, maxSegs)
            : Math.Min(maxSegs, ComputeArcSegments(outerPx, sweep, 3, MaxCircleSegments));

        var centerAngle = transform.WorldFacingToScreenAngle(facingRadians);
        var startAngle = centerAngle - clampedHalf;
        var step = sweep / segs;

        for (var i = 0; i <= segs; i++)
        {
            var (sin, cos) = MathF.SinCos(startAngle + i * step);
            outerArc[i] = new Vector2(origin.X + cos * outerPx, origin.Y + sin * outerPx);
            innerArc[i] = new Vector2(origin.X + cos * innerPx, origin.Y + sin * innerPx);
        }

        return segs + 1;
    }

    /// <summary>
    /// 纯逻辑：将世界扇环采样为闭合边界轮廓点集（外弧顺时针 + 内弧逆时针回归），供描边使用。
    /// 缓冲至少需容纳 4 个点。
    /// </summary>
    public static int SampleDonutSector(
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float innerRadiusYalms,
        float outerRadiusYalms,
        float halfAngleRadians,
        Span<Vector2> destination,
        int arcSegments = 0)
    {
        if (destination.Length < 4)
            return 0;

        var maxArcPoints = destination.Length / 2;
        var requestedSegs = arcSegments > 0 ? Math.Min(arcSegments, maxArcPoints - 1) : 0;
        var outerSlice = destination[..maxArcPoints];
        var innerScratch = destination.Slice(maxArcPoints, maxArcPoints);

        var arcPoints = SampleDonutSectorArcs(
            transform,
            worldOrigin,
            facingRadians,
            innerRadiusYalms,
            outerRadiusYalms,
            halfAngleRadians,
            outerSlice,
            innerScratch,
            requestedSegs);
        if (arcPoints < 2)
            return 0;

        // 将内弧逆序紧接在外弧之后形成无自交闭合轮廓。
        for (var i = 0; i < arcPoints; i++)
            destination[arcPoints + i] = innerScratch[arcPoints - 1 - i];

        return arcPoints * 2;
    }

    /// <summary>
    /// 纯逻辑：将世界旋转矩形采样为 4 个屏幕顺时针（CW）角点，语义与 <c>AoeRect</c> 一致
    ///（沿 <paramref name="facingRadians"/> 延伸 <paramref name="lengthYalms"/>，反方向延伸 <paramref name="backLengthYalms"/>，左右各 <paramref name="halfWidthYalms"/>）。
    /// </summary>
    public static int SampleRect(
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float lengthYalms,
        float halfWidthYalms,
        float backLengthYalms,
        Span<Vector2> destination)
    {
        if (!IsFinite(worldOrigin) || !float.IsFinite(facingRadians)
            || !float.IsFinite(lengthYalms) || !float.IsFinite(halfWidthYalms) || !float.IsFinite(backLengthYalms)
            || lengthYalms < 0f || backLengthYalms < 0f || halfWidthYalms <= 0f
            || (lengthYalms + backLengthYalms) <= 0f
            || destination.Length < 4)
            return 0;

        var (sinF, cosF) = MathF.SinCos(facingRadians);
        // 世界坐标：fwd = (sin f, cos f)；游戏左法向 side = (cos f, -sin f)，因此右法向 right = (-cos f, sin f)。
        var fwd = new Vector2(sinF, cosF);
        var right = new Vector2(-cosF, sinF);

        var frontLeft = worldOrigin + fwd * lengthYalms - right * halfWidthYalms;
        var frontRight = worldOrigin + fwd * lengthYalms + right * halfWidthYalms;
        var backRight = worldOrigin - fwd * backLengthYalms + right * halfWidthYalms;
        var backLeft = worldOrigin - fwd * backLengthYalms - right * halfWidthYalms;

        destination[0] = transform.WorldToScreen(frontLeft);
        destination[1] = transform.WorldToScreen(frontRight);
        destination[2] = transform.WorldToScreen(backRight);
        destination[3] = transform.WorldToScreen(backLeft);
        return 4;
    }

    /// <summary>
    /// 纯逻辑：将世界十字（<c>AoeCross</c>）采样为屏幕顺时针闭合轮廓点集：
    /// 当臂长与半宽不等时返回 12 个无自交轮廓顶点；相等时退化为 4 个正方形顶点。
    /// </summary>
    public static int SampleCross(
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float lengthYalms,
        float halfWidthYalms,
        Span<Vector2> destination)
    {
        if (!IsFinite(worldOrigin) || !float.IsFinite(facingRadians)
            || !float.IsFinite(lengthYalms) || !float.IsFinite(halfWidthYalms)
            || lengthYalms <= 0f || halfWidthYalms <= 0f)
            return 0;

        var armLen = MathF.Max(lengthYalms, halfWidthYalms);
        var armHalfW = MathF.Min(lengthYalms, halfWidthYalms);
        if (MathF.Abs(armLen - armHalfW) <= 1e-5f)
            return SampleRect(transform, worldOrigin, facingRadians, armLen, armHalfW, armLen, destination);

        if (destination.Length < 12)
            return 0;

        var (sinF, cosF) = MathF.SinCos(facingRadians);
        var fwd = new Vector2(sinF, cosF);
        var right = new Vector2(-cosF, sinF);

        destination[0] = transform.WorldToScreen(worldOrigin + fwd * armLen - right * armHalfW);
        destination[1] = transform.WorldToScreen(worldOrigin + fwd * armLen + right * armHalfW);
        destination[2] = transform.WorldToScreen(worldOrigin + fwd * armHalfW + right * armHalfW);
        destination[3] = transform.WorldToScreen(worldOrigin + fwd * armHalfW + right * armLen);
        destination[4] = transform.WorldToScreen(worldOrigin - fwd * armHalfW + right * armLen);
        destination[5] = transform.WorldToScreen(worldOrigin - fwd * armHalfW + right * armHalfW);
        destination[6] = transform.WorldToScreen(worldOrigin - fwd * armLen + right * armHalfW);
        destination[7] = transform.WorldToScreen(worldOrigin - fwd * armLen - right * armHalfW);
        destination[8] = transform.WorldToScreen(worldOrigin - fwd * armHalfW - right * armHalfW);
        destination[9] = transform.WorldToScreen(worldOrigin - fwd * armHalfW - right * armLen);
        destination[10] = transform.WorldToScreen(worldOrigin + fwd * armHalfW - right * armLen);
        destination[11] = transform.WorldToScreen(worldOrigin + fwd * armHalfW - right * armHalfW);
        return 12;
    }

    /// <summary>
    /// 纯逻辑：将世界多边形顶点序列（<c>(X, Z)</c>）映射到画布屏幕点集；
    /// 任一顶点非有限或缓冲不足返回 0。可选将多边形归一化为顺时针绕序（适配 <c>AddConvexPolyFilled</c>）。
    /// </summary>
    public static int SamplePolygon(
        in RadarCanvasTransform transform,
        ReadOnlySpan<Vector2> worldVertices,
        Span<Vector2> destination,
        bool ensureClockwise = false)
    {
        if (worldVertices.Length < 3 || destination.Length < worldVertices.Length)
            return 0;

        for (var i = 0; i < worldVertices.Length; i++)
        {
            if (!IsFinite(worldVertices[i]))
                return 0;
            destination[i] = transform.WorldToScreen(worldVertices[i]);
        }

        if (ensureClockwise)
            EnsureClockwiseWinding(destination[..worldVertices.Length]);

        return worldVertices.Length;
    }

    /// <summary>纯逻辑：将世界三维多边形顶点序列（取 X/Z）映射到画布屏幕点集。</summary>
    public static int SamplePolygon(
        in RadarCanvasTransform transform,
        ReadOnlySpan<Vector3> worldVertices,
        Span<Vector2> destination,
        bool ensureClockwise = false)
    {
        if (worldVertices.Length < 3 || destination.Length < worldVertices.Length)
            return 0;

        for (var i = 0; i < worldVertices.Length; i++)
        {
            var v = worldVertices[i];
            if (!float.IsFinite(v.X) || !float.IsFinite(v.Z))
                return 0;
            destination[i] = transform.WorldToScreen(new Vector2(v.X, v.Z));
        }

        if (ensureClockwise)
            EnsureClockwiseWinding(destination[..worldVertices.Length]);

        return worldVertices.Length;
    }

    /// <summary>
    /// 纯逻辑：计算屏幕空间多边形有符号面积的两倍（+X 向右、+Y 向下时，正值表示顺时针 CW，负值表示逆时针 CCW）。
    /// </summary>
    public static float ComputeSignedArea2(ReadOnlySpan<Vector2> polygon)
    {
        if (polygon.Length < 3)
            return 0f;

        var sum = 0f;
        for (var i = 0; i < polygon.Length; i++)
        {
            var current = polygon[i];
            var next = polygon[(i + 1) % polygon.Length];
            sum += (current.X * next.Y) - (next.X * current.Y);
        }

        return sum;
    }

    /// <summary>纯逻辑：若屏幕多边形为逆时针绕序，则原地反转为顺时针（满足 ImGui 凸多边形填充约定）。</summary>
    public static void EnsureClockwiseWinding(Span<Vector2> polygon)
    {
        if (polygon.Length >= 3 && ComputeSignedArea2(polygon) < 0f)
            polygon.Reverse();
    }

    /// <summary>纯逻辑：将世界折线顶点序列转换为屏幕像素点集；非有限输入跳过或终止并安全截断至目标缓冲容量。</summary>
    public static int TransformWorldPolyline(
        in RadarCanvasTransform transform,
        ReadOnlySpan<Vector2> worldPoints,
        Span<Vector2> destination)
    {
        var count = Math.Min(worldPoints.Length, destination.Length);
        var written = 0;
        for (var i = 0; i < count; i++)
        {
            if (!IsFinite(worldPoints[i]))
                continue;
            destination[written++] = transform.WorldToScreen(worldPoints[i]);
        }

        return written;
    }

    /// <summary>
    /// 纯逻辑：使用 Liang-Barsky 算法将线段精确裁剪到轴对齐矩形 <c>[rectMin, rectMax]</c> 内。
    /// 完全在矩形外或含非有限坐标时返回 <see langword="false"/>。
    /// </summary>
    public static bool TryClipSegment(
        Vector2 a,
        Vector2 b,
        Vector2 rectMin,
        Vector2 rectMax,
        out Vector2 clippedA,
        out Vector2 clippedB)
    {
        clippedA = default;
        clippedB = default;
        if (!IsFinite(a) || !IsFinite(b) || !IsFinite(rectMin) || !IsFinite(rectMax)
            || rectMax.X < rectMin.X || rectMax.Y < rectMin.Y)
            return false;

        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var t0 = 0f;
        var t1 = 1f;

        if (!ClipEdge(-dx, a.X - rectMin.X, ref t0, ref t1)
            || !ClipEdge(dx, rectMax.X - a.X, ref t0, ref t1)
            || !ClipEdge(-dy, a.Y - rectMin.Y, ref t0, ref t1)
            || !ClipEdge(dy, rectMax.Y - a.Y, ref t0, ref t1))
            return false;

        clippedA = new Vector2(a.X + t0 * dx, a.Y + t0 * dy);
        clippedB = new Vector2(a.X + t1 * dx, a.Y + t1 * dy);
        return true;
    }

    /// <summary>纯逻辑：将屏幕线段裁剪到雷达画布矩形内（支持按物理像素设置外扩/内缩边距）。</summary>
    public static bool TryClipSegmentToCanvas(
        in RadarCanvasTransform transform,
        Vector2 screenA,
        Vector2 screenB,
        out Vector2 clippedA,
        out Vector2 clippedB,
        float marginPixels = 0f)
    {
        if (!float.IsFinite(marginPixels))
        {
            clippedA = default;
            clippedB = default;
            return false;
        }

        var margin = new Vector2(marginPixels, marginPixels);
        return TryClipSegment(screenA, screenB, transform.CanvasMin - margin, transform.CanvasMax + margin, out clippedA, out clippedB);
    }

    /// <summary>
    /// 纯逻辑：将屏幕折线按矩形裁剪为若干连续可见子段（零堆分配）。
    /// 写入 <paramref name="destinationVertices"/>，各子段在其中的切片范围记录到 <paramref name="destinationRuns"/>。
    /// </summary>
    public static int ClipScreenPolyline(
        ReadOnlySpan<Vector2> screenPoints,
        Vector2 rectMin,
        Vector2 rectMax,
        Span<Vector2> destinationVertices,
        Span<Range> destinationRuns,
        out int runCount)
    {
        runCount = 0;
        if (screenPoints.Length < 2 || destinationVertices.Length < 2 || destinationRuns.Length < 1)
            return 0;

        var vertexCount = 0;
        var currentRunStart = -1;

        for (var i = 0; i < screenPoints.Length - 1; i++)
        {
            if (!TryClipSegment(screenPoints[i], screenPoints[i + 1], rectMin, rectMax, out var ca, out var cb))
            {
                CloseRun(ref currentRunStart, vertexCount, destinationRuns, ref runCount);
                continue;
            }

            if (currentRunStart >= 0 && Vector2.DistanceSquared(destinationVertices[vertexCount - 1], ca) <= ContinuityEpsilonSq)
            {
                if (vertexCount >= destinationVertices.Length)
                    break;
                destinationVertices[vertexCount++] = cb;
            }
            else
            {
                CloseRun(ref currentRunStart, vertexCount, destinationRuns, ref runCount);
                if (runCount >= destinationRuns.Length || vertexCount + 2 > destinationVertices.Length)
                    break;

                currentRunStart = vertexCount;
                destinationVertices[vertexCount++] = ca;
                destinationVertices[vertexCount++] = cb;
            }
        }

        CloseRun(ref currentRunStart, vertexCount, destinationRuns, ref runCount);
        return vertexCount;
    }

    /// <summary>纯逻辑：将世界折线直接映射到画布并裁剪为可见子段（零堆分配）。</summary>
    public static int ClipWorldPolylineToCanvas(
        in RadarCanvasTransform transform,
        ReadOnlySpan<Vector2> worldPoints,
        Span<Vector2> destinationVertices,
        Span<Range> destinationRuns,
        out int runCount,
        float marginPixels = 0f)
    {
        runCount = 0;
        if (worldPoints.Length < 2 || destinationVertices.Length < 2 || destinationRuns.Length < 1 || !float.IsFinite(marginPixels))
            return 0;

        var margin = new Vector2(marginPixels, marginPixels);
        var rectMin = transform.CanvasMin - margin;
        var rectMax = transform.CanvasMax + margin;

        var vertexCount = 0;
        var currentRunStart = -1;

        for (var i = 0; i < worldPoints.Length - 1; i++)
        {
            var wa = worldPoints[i];
            var wb = worldPoints[i + 1];
            if (!IsFinite(wa) || !IsFinite(wb)
                || !TryClipSegment(transform.WorldToScreen(wa), transform.WorldToScreen(wb), rectMin, rectMax, out var ca, out var cb))
            {
                CloseRun(ref currentRunStart, vertexCount, destinationRuns, ref runCount);
                continue;
            }

            if (currentRunStart >= 0 && Vector2.DistanceSquared(destinationVertices[vertexCount - 1], ca) <= ContinuityEpsilonSq)
            {
                if (vertexCount >= destinationVertices.Length)
                    break;
                destinationVertices[vertexCount++] = cb;
            }
            else
            {
                CloseRun(ref currentRunStart, vertexCount, destinationRuns, ref runCount);
                if (runCount >= destinationRuns.Length || vertexCount + 2 > destinationVertices.Length)
                    break;

                currentRunStart = vertexCount;
                destinationVertices[vertexCount++] = ca;
                destinationVertices[vertexCount++] = cb;
            }
        }

        CloseRun(ref currentRunStart, vertexCount, destinationRuns, ref runCount);
        return vertexCount;
    }

    // -------------------------------------------------------------------------
    // ImDrawListPtr 零分配绘制辅助（仅在存在有效 DrawList 与 Transform 时调用）
    // -------------------------------------------------------------------------

    /// <summary>绘制世界圆形填充（自动做画布可见性剔除）。</summary>
    public static void DrawCircleFilled(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldCenter,
        float radiusYalms,
        uint fillColor,
        int segments = 0)
    {
        if (drawList.IsNull || !transform.IsValid || !transform.IsWorldCircleVisible(worldCenter, radiusYalms))
            return;

        Span<Vector2> buffer = stackalloc Vector2[MaxCircleSegments];
        var count = SampleCircle(transform, worldCenter, radiusYalms, buffer, segments);
        if (count >= 3)
            drawList.AddConvexPolyFilled(ref buffer[0], count, fillColor);
    }

    /// <summary>绘制世界圆形描边（<paramref name="logicalThickness"/> 自动乘单次 DPI）。</summary>
    public static void DrawCircleOutline(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldCenter,
        float radiusYalms,
        uint strokeColor,
        float logicalThickness = 1.5f,
        int segments = 0)
    {
        if (drawList.IsNull || !transform.IsValid || !transform.IsWorldCircleVisible(worldCenter, radiusYalms))
            return;

        Span<Vector2> buffer = stackalloc Vector2[MaxCircleSegments];
        var count = SampleCircle(transform, worldCenter, radiusYalms, buffer, segments);
        if (count >= 3)
            drawList.AddPolyline(ref buffer[0], count, strokeColor, ImDrawFlags.Closed, MathF.Max(1f, transform.ScaleLogical(logicalThickness)));
    }

    /// <summary>绘制世界扇形填充（半角大于 90° 时自动拆分为两个互不重叠的凸子扇形，杜绝半透明接缝叠色）。</summary>
    public static void DrawConeFilled(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float radiusYalms,
        float halfAngleRadians,
        uint fillColor,
        int arcSegments = 0)
    {
        if (drawList.IsNull || !transform.IsValid || !transform.IsWorldCircleVisible(worldOrigin, radiusYalms))
            return;
        if (!float.IsFinite(halfAngleRadians) || halfAngleRadians <= 0f)
            return;

        if (halfAngleRadians >= MathF.PI - FullCircleEpsilon)
        {
            DrawCircleFilled(drawList, transform, worldOrigin, radiusYalms, fillColor, arcSegments);
            return;
        }

        if (halfAngleRadians <= (MathF.PI * 0.5f) + FullCircleEpsilon)
        {
            Span<Vector2> buffer = stackalloc Vector2[MaxCircleSegments + 2];
            var count = SampleCone(transform, worldOrigin, facingRadians, radiusYalms, halfAngleRadians, buffer, arcSegments);
            if (count >= 3)
                drawList.AddConvexPolyFilled(ref buffer[0], count, fillColor);
            return;
        }

        // 优角扇形（>180°）对半拆分为两个凸子扇形，共享中心射线且无重叠像素。
        var subHalf = halfAngleRadians * 0.5f;
        var subSegments = arcSegments > 0 ? Math.Max(2, (arcSegments + 1) / 2) : 0;
        DrawConeFilled(drawList, transform, worldOrigin, facingRadians - subHalf, radiusYalms, subHalf, fillColor, subSegments);
        DrawConeFilled(drawList, transform, worldOrigin, facingRadians + subHalf, radiusYalms, subHalf, fillColor, subSegments);
    }

    /// <summary>绘制世界扇形描边（<paramref name="logicalThickness"/> 自动乘单次 DPI）。</summary>
    public static void DrawConeOutline(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float radiusYalms,
        float halfAngleRadians,
        uint strokeColor,
        float logicalThickness = 1.5f,
        int arcSegments = 0)
    {
        if (drawList.IsNull || !transform.IsValid || !transform.IsWorldCircleVisible(worldOrigin, radiusYalms))
            return;

        Span<Vector2> buffer = stackalloc Vector2[MaxCircleSegments + 2];
        var count = SampleCone(transform, worldOrigin, facingRadians, radiusYalms, halfAngleRadians, buffer, arcSegments);
        if (count >= 3)
            drawList.AddPolyline(ref buffer[0], count, strokeColor, ImDrawFlags.Closed, MathF.Max(1f, transform.ScaleLogical(logicalThickness)));
    }

    /// <summary>绘制世界月环填充（以零分配凸四边形环带绘制，避免自交与重叠）。</summary>
    public static void DrawDonutFilled(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldCenter,
        float innerRadiusYalms,
        float outerRadiusYalms,
        uint fillColor,
        int segments = 0)
    {
        if (drawList.IsNull || !transform.IsValid || !transform.IsWorldCircleVisible(worldCenter, outerRadiusYalms))
            return;

        Span<Vector2> outer = stackalloc Vector2[MaxCircleSegments];
        Span<Vector2> inner = stackalloc Vector2[MaxCircleSegments];
        var count = SampleDonutRings(transform, worldCenter, innerRadiusYalms, outerRadiusYalms, outer, inner, segments);
        if (count < 3)
            return;

        for (var i = 0; i < count; i++)
        {
            var next = (i + 1) % count;
            drawList.AddQuadFilled(outer[i], outer[next], inner[next], inner[i], fillColor);
        }
    }

    /// <summary>绘制世界月环内外双边界描边。</summary>
    public static void DrawDonutOutline(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldCenter,
        float innerRadiusYalms,
        float outerRadiusYalms,
        uint strokeColor,
        float logicalThickness = 1.5f,
        int segments = 0)
    {
        if (drawList.IsNull || !transform.IsValid || !transform.IsWorldCircleVisible(worldCenter, outerRadiusYalms))
            return;

        Span<Vector2> outer = stackalloc Vector2[MaxCircleSegments];
        Span<Vector2> inner = stackalloc Vector2[MaxCircleSegments];
        var count = SampleDonutRings(transform, worldCenter, innerRadiusYalms, outerRadiusYalms, outer, inner, segments);
        if (count < 3)
            return;

        var thickness = MathF.Max(1f, transform.ScaleLogical(logicalThickness));
        drawList.AddPolyline(ref outer[0], count, strokeColor, ImDrawFlags.Closed, thickness);
        if (innerRadiusYalms > 0f)
            drawList.AddPolyline(ref inner[0], count, strokeColor, ImDrawFlags.Closed, thickness);
    }

    /// <summary>绘制世界扇环填充（零分配凸四边形扇带，任意半角均无重叠）。</summary>
    public static void DrawDonutSectorFilled(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float innerRadiusYalms,
        float outerRadiusYalms,
        float halfAngleRadians,
        uint fillColor,
        int arcSegments = 0)
    {
        if (drawList.IsNull || !transform.IsValid || !transform.IsWorldCircleVisible(worldOrigin, outerRadiusYalms))
            return;

        Span<Vector2> outer = stackalloc Vector2[MaxCircleSegments + 1];
        Span<Vector2> inner = stackalloc Vector2[MaxCircleSegments + 1];
        var points = SampleDonutSectorArcs(transform, worldOrigin, facingRadians, innerRadiusYalms, outerRadiusYalms, halfAngleRadians, outer, inner, arcSegments);
        if (points < 2)
            return;

        for (var i = 0; i < points - 1; i++)
            drawList.AddQuadFilled(outer[i], outer[i + 1], inner[i + 1], inner[i], fillColor);
    }

    /// <summary>绘制世界扇环闭合描边。</summary>
    public static void DrawDonutSectorOutline(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float innerRadiusYalms,
        float outerRadiusYalms,
        float halfAngleRadians,
        uint strokeColor,
        float logicalThickness = 1.5f,
        int arcSegments = 0)
    {
        if (drawList.IsNull || !transform.IsValid || !transform.IsWorldCircleVisible(worldOrigin, outerRadiusYalms))
            return;

        Span<Vector2> buffer = stackalloc Vector2[(MaxCircleSegments + 1) * 2];
        var count = SampleDonutSector(transform, worldOrigin, facingRadians, innerRadiusYalms, outerRadiusYalms, halfAngleRadians, buffer, arcSegments);
        if (count >= 4)
            drawList.AddPolyline(ref buffer[0], count, strokeColor, ImDrawFlags.Closed, MathF.Max(1f, transform.ScaleLogical(logicalThickness)));
    }

    /// <summary>绘制世界旋转矩形填充。</summary>
    public static void DrawRectFilled(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float lengthYalms,
        float halfWidthYalms,
        float backLengthYalms,
        uint fillColor)
    {
        if (drawList.IsNull || !transform.IsValid)
            return;

        Span<Vector2> corners = stackalloc Vector2[4];
        if (SampleRect(transform, worldOrigin, facingRadians, lengthYalms, halfWidthYalms, backLengthYalms, corners) == 4)
            drawList.AddConvexPolyFilled(ref corners[0], 4, fillColor);
    }

    /// <summary>绘制世界旋转矩形描边。</summary>
    public static void DrawRectOutline(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float lengthYalms,
        float halfWidthYalms,
        float backLengthYalms,
        uint strokeColor,
        float logicalThickness = 1.5f)
    {
        if (drawList.IsNull || !transform.IsValid)
            return;

        Span<Vector2> corners = stackalloc Vector2[4];
        if (SampleRect(transform, worldOrigin, facingRadians, lengthYalms, halfWidthYalms, backLengthYalms, corners) == 4)
            drawList.AddPolyline(ref corners[0], 4, strokeColor, ImDrawFlags.Closed, MathF.Max(1f, transform.ScaleLogical(logicalThickness)));
    }

    /// <summary>绘制世界十字填充（拆分为 3 个互不重叠的凸矩形，避免中心区域半透明双重叠色）。</summary>
    public static void DrawCrossFilled(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float lengthYalms,
        float halfWidthYalms,
        uint fillColor)
    {
        if (drawList.IsNull || !transform.IsValid)
            return;
        if (!IsFinite(worldOrigin) || !float.IsFinite(facingRadians)
            || !float.IsFinite(lengthYalms) || !float.IsFinite(halfWidthYalms)
            || lengthYalms <= 0f || halfWidthYalms <= 0f)
            return;

        var armLen = MathF.Max(lengthYalms, halfWidthYalms);
        var armHalfW = MathF.Min(lengthYalms, halfWidthYalms);
        if (!transform.IsWorldCircleVisible(worldOrigin, MathF.Sqrt((armLen * armLen) + (armHalfW * armHalfW))))
            return;

        DrawRectFilled(drawList, transform, worldOrigin, facingRadians, armLen, armHalfW, armLen, fillColor);
        if (armLen <= armHalfW + 1e-5f)
            return;

        var (sinF, cosF) = MathF.SinCos(facingRadians);
        var fwd = new Vector2(sinF, cosF);
        var right = new Vector2(-cosF, sinF);

        // 左侧翼与右侧翼分别紧贴主臂边缘，完全不重叠。
        Span<Vector2> wing = stackalloc Vector2[4];
        wing[0] = transform.WorldToScreen(worldOrigin + fwd * armHalfW - right * armLen);
        wing[1] = transform.WorldToScreen(worldOrigin + fwd * armHalfW - right * armHalfW);
        wing[2] = transform.WorldToScreen(worldOrigin - fwd * armHalfW - right * armHalfW);
        wing[3] = transform.WorldToScreen(worldOrigin - fwd * armHalfW - right * armLen);
        drawList.AddConvexPolyFilled(ref wing[0], 4, fillColor);

        wing[0] = transform.WorldToScreen(worldOrigin + fwd * armHalfW + right * armHalfW);
        wing[1] = transform.WorldToScreen(worldOrigin + fwd * armHalfW + right * armLen);
        wing[2] = transform.WorldToScreen(worldOrigin - fwd * armHalfW + right * armLen);
        wing[3] = transform.WorldToScreen(worldOrigin - fwd * armHalfW + right * armHalfW);
        drawList.AddConvexPolyFilled(ref wing[0], 4, fillColor);
    }

    /// <summary>绘制世界十字闭合描边（12 顶点无自交外轮廓）。</summary>
    public static void DrawCrossOutline(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldOrigin,
        float facingRadians,
        float lengthYalms,
        float halfWidthYalms,
        uint strokeColor,
        float logicalThickness = 1.5f)
    {
        if (drawList.IsNull || !transform.IsValid)
            return;

        Span<Vector2> outline = stackalloc Vector2[12];
        var count = SampleCross(transform, worldOrigin, facingRadians, lengthYalms, halfWidthYalms, outline);
        if (count >= 4)
            drawList.AddPolyline(ref outline[0], count, strokeColor, ImDrawFlags.Closed, MathF.Max(1f, transform.ScaleLogical(logicalThickness)));
    }

    /// <summary>绘制世界凸多边形填充（超过 64 顶点时按前 64 点截断或请先分片，零堆分配）。</summary>
    public static void DrawConvexPolygonFilled(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        ReadOnlySpan<Vector2> worldVertices,
        uint fillColor)
    {
        if (drawList.IsNull || !transform.IsValid || worldVertices.Length < 3 || worldVertices.Length > MaxCircleSegments)
            return;

        Span<Vector2> screen = stackalloc Vector2[MaxCircleSegments];
        var count = SamplePolygon(transform, worldVertices, screen, ensureClockwise: true);
        if (count >= 3)
            drawList.AddConvexPolyFilled(ref screen[0], count, fillColor);
    }

    /// <summary>绘制世界多边形闭合描边（最多支持 128 顶点，零堆分配）。</summary>
    public static void DrawPolygonOutline(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        ReadOnlySpan<Vector2> worldVertices,
        uint strokeColor,
        float logicalThickness = 1.5f)
    {
        if (drawList.IsNull || !transform.IsValid || worldVertices.Length < 3 || worldVertices.Length > 128)
            return;

        Span<Vector2> screen = stackalloc Vector2[128];
        var count = SamplePolygon(transform, worldVertices, screen, ensureClockwise: false);
        if (count >= 3)
            drawList.AddPolyline(ref screen[0], count, strokeColor, ImDrawFlags.Closed, MathF.Max(1f, transform.ScaleLogical(logicalThickness)));
    }

    /// <summary>将世界导航/避险路径折线裁剪至画布后绘制（零堆分配）。</summary>
    public static void DrawWorldPath(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        ReadOnlySpan<Vector2> worldPoints,
        uint strokeColor,
        float logicalThickness = 2f)
    {
        if (drawList.IsNull || !transform.IsValid || worldPoints.Length < 2)
            return;

        Span<Vector2> vertices = stackalloc Vector2[256];
        Span<Range> runs = stackalloc Range[32];
        ClipWorldPolylineToCanvas(transform, worldPoints, vertices, runs, out var runCount);
        if (runCount <= 0)
            return;

        var thickness = MathF.Max(1f, transform.ScaleLogical(logicalThickness));
        for (var i = 0; i < runCount; i++)
        {
            var slice = vertices[runs[i]];
            if (slice.Length >= 2)
                drawList.AddPolyline(ref slice[0], slice.Length, strokeColor, ImDrawFlags.None, thickness);
        }
    }

    /// <summary>绘制带朝向指示尖角的实体圆点（半径与线宽均为逻辑像素，乘单次 DPI）。</summary>
    public static void DrawEntityWithFacing(
        ImDrawListPtr drawList,
        in RadarCanvasTransform transform,
        Vector2 worldPos,
        float facingRadians,
        float logicalRadius,
        uint fillColor,
        uint outlineColor,
        float logicalOutlineThickness = 1.5f)
    {
        if (drawList.IsNull || !transform.IsValid || !IsFinite(worldPos) || !float.IsFinite(facingRadians))
            return;

        var center = transform.WorldToScreen(worldPos);
        var radiusPx = MathF.Max(1f, transform.ScaleLogical(logicalRadius));
        if (!transform.IsScreenPointVisible(center, radiusPx * 2f))
            return;

        var dir = transform.WorldDirectionToScreen(facingRadians);
        var perp = new Vector2(-dir.Y, dir.X);
        var tip = center + dir * (radiusPx * 1.75f);
        var left = center + dir * (radiusPx * 0.45f) + perp * (radiusPx * 0.85f);
        var right = center + dir * (radiusPx * 0.45f) - perp * (radiusPx * 0.85f);

        drawList.AddTriangleFilled(tip, right, left, fillColor);
        drawList.AddCircleFilled(center, radiusPx, fillColor, 16);
        if (outlineColor != 0u && logicalOutlineThickness > 0f)
            drawList.AddCircle(center, radiusPx, outlineColor, 16, MathF.Max(1f, transform.ScaleLogical(logicalOutlineThickness)));
    }

    private static bool ClipEdge(float p, float q, ref float t0, ref float t1)
    {
        if (MathF.Abs(p) < 1e-12f)
            return q >= 0f;

        var r = q / p;
        if (p < 0f)
        {
            if (r > t1) return false;
            if (r > t0) t0 = r;
        }
        else
        {
            if (r < t0) return false;
            if (r < t1) t1 = r;
        }

        return true;
    }

    private static void CloseRun(ref int currentRunStart, int vertexCount, Span<Range> runs, ref int runCount)
    {
        if (currentRunStart < 0)
            return;

        if (vertexCount - currentRunStart >= 2 && runCount < runs.Length)
            runs[runCount++] = currentRunStart..vertexCount;
        currentRunStart = -1;
    }

    private static bool IsFinite(Vector2 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y);
}
