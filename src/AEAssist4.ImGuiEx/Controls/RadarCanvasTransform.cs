using System.Numerics;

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
/// DPI 缩放严格仅乘一次：逻辑像素尺寸、内边距与每 yalm 逻辑像素倍率均统一乘以 <see cref="DpiScale"/>。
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

    /// <summary>按逻辑尺寸与每 yalm 基础逻辑像素创建坐标映射；<paramref name="dpiScale"/> 严格仅乘一次。</summary>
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

