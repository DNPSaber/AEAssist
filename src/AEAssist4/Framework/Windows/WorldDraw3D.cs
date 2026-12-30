using System.Globalization;
using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Framework.Windows;

/// <summary>
/// 零堆分配的 3D 场景绘制工具：统一经 <see cref="WorldProjection.TryProjectSegment"/> 执行近平面与视口保护带裁剪，
/// 并内置双遍深色描边衬底、世界空间等距虚线、贴地与竖向人字纹、3D 抛物线弹跳弧、交互印记、紧迫度色阶与无分配悬浮动作徽章，
/// 供机制避险与副本流程浮层共用。
/// </summary>
internal static class WorldDraw3D
{
    /// <summary>贴地几何的垂直抬升量（yalms），避免线段陷入地板或角色脚底。</summary>
    public const float GroundLiftY = 0.08f;

    /// <summary>深色描边衬底的默认最大不透明度。</summary>
    public const float DefaultOutlineAlpha = 0.72f;

    /// <summary>深色描边衬底相对前景线宽的默认增量（像素）。</summary>
    public const float DefaultOutlineExtraPx = 2.5f;

    /// <summary>地面圆环最大分段数。</summary>
    public const int MaxRingSegments = 64;

    /// <summary>单条虚线段最大子段数上限。</summary>
    public const int MaxDashedSubdivisions = 48;

    /// <summary>单条击退/拉拽指示链最多绘制的人字纹数量。</summary>
    public const int MaxChevronCount = 24;

    /// <summary>3D 抛物线弹跳弧最大分段数上限。</summary>
    public const int MaxParabolicSubdivisions = 32;

    /// <summary>竖向堆叠人字纹最大层数上限。</summary>
    public const int MaxVerticalChevronCount = 8;

    private const float MinSegmentLengthYalms = 0.05f;
    private const float MinChevronChainLengthYalms = 0.15f;
    private const float DiagonalHalfUnit = 0.70710678f;
    private const float VerticalChevronBaseOffsetY = 0.25f;
    private const float ActionBadgeMaxCountdownSec = 9.9f;

    // 紧迫度档位数字编码（与 AEAssist4.Mechanics.GuideUrgencyTier 严格一致，避免 Framework 反向依赖具体模块枚举）。
    internal const byte UrgencyNone = 0;
    internal const byte UrgencyPreviewHold = 1;
    internal const byte UrgencyComfortable = 2;
    internal const byte UrgencyTightening = 3;
    internal const byte UrgencyCritical = 4;
    internal const byte UrgencySprintRequired = 5;
    internal const byte UrgencyUnavoidable = 6;

    // 柔和珊瑚玫红与冲刺高峰提亮色：相对游戏原生橙红 AoE 拉开色相，同时避免纯红刺眼。
    private static readonly Vector4 SoftCoralRose = new(0xFB / 255f, 0x71 / 255f, 0x85 / 255f, 1f);
    private static readonly Vector4 SprintPeakRose = new(0xFD / 255f, 0xA4 / 255f, 0xAF / 255f, 1f);
    private static readonly Vector4 UnavoidableRose = Vector4.Lerp(UiColors.Error, UiColors.PositionalAttackRange, 0.35f) with { W = 1f };
    private static readonly Vector4 PreviewHoldTint = Vector4.Lerp(UiColors.Success, UiColors.Info, 0.35f) with { W = 0.52f };

    /// <summary>将浮点 RGBA 颜色打包为 ImGui 原生 ABGR (<c>0xAABBGGRR</c>) 整数，纯托管零原生调用，可无头单测。</summary>
    public static uint PackColor(Vector4 color)
    {
        var r = PackChannel(color.X);
        var g = PackChannel(color.Y);
        var b = PackChannel(color.Z);
        var a = PackChannel(color.W);
        return r | (g << 8) | (b << 16) | (a << 24);
    }

    /// <summary>按前景色的透明度成比例生成深石墨描边色，确保半透明或呼吸态线条不会留下厚重黑底。</summary>
    public static uint ComputeOutlineColor(uint foregroundColor, float outlineAlpha = DefaultOutlineAlpha)
    {
        var fgAlpha = ((foregroundColor >> 24) & 0xFFu) / 255f;
        var safeMax = float.IsFinite(outlineAlpha) ? Math.Clamp(outlineAlpha, 0f, 1f) : DefaultOutlineAlpha;
        var a = fgAlpha * safeMax;
        if (a <= 0f)
            return 0u;

        return PackColor(UiColors.IslandSurface with { W = a });
    }

    /// <summary>在两个 ABGR 颜色之间执行逐通道线性插值。</summary>
    public static uint LerpColor(uint fromAbgr, uint toAbgr, float t)
    {
        var k = float.IsFinite(t) ? Math.Clamp(t, 0f, 1f) : 0f;
        var r = LerpByte(fromAbgr & 0xFFu, toAbgr & 0xFFu, k);
        var g = LerpByte((fromAbgr >> 8) & 0xFFu, (toAbgr >> 8) & 0xFFu, k);
        var b = LerpByte((fromAbgr >> 16) & 0xFFu, (toAbgr >> 16) & 0xFFu, k);
        var a = LerpByte((fromAbgr >> 24) & 0xFFu, (toAbgr >> 24) & 0xFFu, k);
        return r | (g << 8) | (b << 16) | (a << 24);
    }

    /// <summary>
    /// 按 7 档紧迫度编码计算主色、平滑正弦呼吸脉冲因子 <c>[0..1]</c> 与线宽倍率：
    /// 充裕翡翠绿 → 紧张琥珀 → 临近死线柔和珊瑚玫红，高紧迫档位使用不灭式正弦呼吸（透明度不低于 0.55）。
    /// </summary>
    public static void ComputeUrgencyVisual(
        byte urgencyTierCode,
        float urgency01,
        float nowSec,
        out uint primaryColor,
        out float pulseFactor,
        out float widthMultiplier)
    {
        var u = float.IsFinite(urgency01) ? Math.Clamp(urgency01, 0f, 1f) : 0f;
        var t = float.IsFinite(nowSec) ? nowSec : 0f;

        switch (urgencyTierCode)
        {
            case UrgencyNone:
                primaryColor = 0u;
                pulseFactor = 0f;
                widthMultiplier = 1f;
                return;

            case UrgencyPreviewHold:
                primaryColor = PackColor(PreviewHoldTint);
                pulseFactor = 0f;
                widthMultiplier = 0.85f;
                return;

            case UrgencyComfortable:
            {
                // 充裕期以翡翠绿为主，临近紧张区间前仅轻微暖化（最多 35% 混入琥珀）。
                var warmBlend = u * 0.35f;
                var rgb = Vector4.Lerp(UiColors.Success, UiColors.Warning, warmBlend);
                primaryColor = PackColor(rgb with { W = 0.92f });
                pulseFactor = 0f;
                widthMultiplier = 1.0f;
                return;
            }

            case UrgencyTightening:
            {
                // 紧张期由暖琥珀平滑过渡至柔和珊瑚红（UiColors.Error），避免纯红刺眼与 AoE 混色。
                var rgb = Vector4.Lerp(UiColors.Warning, UiColors.Error, u);
                primaryColor = PackColor(rgb with { W = 0.95f });
                pulseFactor = 0f;
                widthMultiplier = 1.06f;
                return;
            }

            case UrgencyCritical:
            {
                var wave = 0.5f + (0.5f * MathF.Sin(t * MathF.Tau * 2.6f));
                var baseRgb = Vector4.Lerp(UiColors.Error, SoftCoralRose, MathF.Max(u, 0.5f));
                var alpha = 0.58f + (0.42f * wave);
                primaryColor = PackColor(baseRgb with { W = alpha });
                pulseFactor = wave;
                widthMultiplier = 1.05f + (0.20f * wave);
                return;
            }

            case UrgencySprintRequired:
            {
                var wave = 0.5f + (0.5f * MathF.Sin(t * MathF.Tau * 3.2f));
                var baseRgb = Vector4.Lerp(SoftCoralRose, SprintPeakRose, wave * 0.35f);
                var alpha = 0.55f + (0.45f * wave);
                primaryColor = PackColor(baseRgb with { W = alpha });
                pulseFactor = wave;
                widthMultiplier = 1.12f + (0.24f * wave);
                return;
            }

            default:
            {
                // UrgencyUnavoidable (6) 及越界防御回退。
                var wave = 0.5f + (0.5f * MathF.Sin(t * MathF.Tau * 2.0f));
                var alpha = 0.62f + (0.33f * wave);
                primaryColor = PackColor(UnavoidableRose with { W = alpha });
                pulseFactor = wave;
                widthMultiplier = 1.08f + (0.14f * wave);
                return;
            }
        }
    }

    /// <summary>计算世界空间虚线的分段数量与实线占比，保证近大远小的真实透视比例。</summary>
    public static int ComputeDashedSubdivisions(
        Vector3 startWorld,
        Vector3 endWorld,
        float dashYalms,
        float gapYalms,
        out float dashRatio)
    {
        dashRatio = 0.58f;
        if (!IsFinite(startWorld) || !IsFinite(endWorld))
            return 0;

        var totalLen = Vector3.Distance(startWorld, endWorld);
        if (!float.IsFinite(totalLen) || totalLen < MinSegmentLengthYalms)
            return 0;

        var safeDash = float.IsFinite(dashYalms) && dashYalms > 0.05f ? dashYalms : 0.7f;
        var safeGap = float.IsFinite(gapYalms) && gapYalms >= 0.05f ? gapYalms : 0.5f;
        var step = safeDash + safeGap;
        dashRatio = Math.Clamp(safeDash / step, 0.2f, 0.85f);

        var rawCount = (int)MathF.Ceiling(totalLen / step);
        return Math.Clamp(rawCount, 1, MaxDashedSubdivisions);
    }

    /// <summary>计算地面人字纹链的单位方向、右向量、总长度、步长与数量（推离与拉拽均按 <paramref name="startXZ"/>→<paramref name="endXZ"/> 统一处理）。</summary>
    public static int ComputeChevronLayout(
        Vector2 startXZ,
        Vector2 endXZ,
        float spacingYalms,
        int maxChevrons,
        out Vector2 unitDirXZ,
        out Vector2 rightXZ,
        out float totalLength,
        out float stepYalms)
    {
        unitDirXZ = Vector2.Zero;
        rightXZ = Vector2.Zero;
        totalLength = 0f;
        stepYalms = 0f;

        if (!IsFinite(startXZ) || !IsFinite(endXZ))
            return 0;

        var delta = endXZ - startXZ;
        totalLength = delta.Length();
        if (!float.IsFinite(totalLength) || totalLength < MinChevronChainLengthYalms)
            return 0;

        var cap = Math.Clamp(maxChevrons, 0, MaxChevronCount);
        if (cap == 0)
            return 0;

        unitDirXZ = delta / totalLength;
        rightXZ = new Vector2(unitDirXZ.Y, -unitDirXZ.X);

        var safeSpacing = float.IsFinite(spacingYalms) && spacingYalms > 0.1f ? spacingYalms : 1.1f;
        var count = Math.Clamp((int)MathF.Floor(totalLength / safeSpacing), 1, cap);
        stepYalms = totalLength / count;
        return count;
    }

    /// <summary>计算第 <paramref name="index"/> 枚 3D 贴地人字纹的左翼、尖端、右翼世界坐标以及沿位移方向行进的高亮波强度 <c>[0..1]</c>。</summary>
    public static void ComputeChevronGeometry(
        Vector2 startXZ,
        Vector2 unitDirXZ,
        Vector2 rightXZ,
        float groundY,
        int index,
        int count,
        float stepYalms,
        float halfWidthYalms,
        float chevronLengthYalms,
        float nowSec,
        float waveHz,
        out Vector3 leftWorld,
        out Vector3 tipWorld,
        out Vector3 rightWorld,
        out float waveIntensity)
    {
        var safeHalfW = float.IsFinite(halfWidthYalms) && halfWidthYalms > 0.05f ? halfWidthYalms : 0.55f;
        var safeLen = float.IsFinite(chevronLengthYalms) && chevronLengthYalms > 0.05f ? chevronLengthYalms : 0.45f;
        var effectiveLen = MathF.Min(safeLen, stepYalms * 0.85f);
        var effectiveHalfW = MathF.Min(safeHalfW, stepYalms * 0.95f);

        var centerDist = (index + 0.5f) * stepYalms;
        var halfLen = effectiveLen * 0.5f;
        var tipXZ = startXZ + (unitDirXZ * (centerDist + halfLen));
        var baseXZ = startXZ + (unitDirXZ * (centerDist - halfLen));
        var leftXZ = baseXZ - (rightXZ * effectiveHalfW);
        var rightXZPt = baseXZ + (rightXZ * effectiveHalfW);

        var y = (float.IsFinite(groundY) ? groundY : 0f) + GroundLiftY;
        leftWorld = new Vector3(leftXZ.X, y, leftXZ.Y);
        tipWorld = new Vector3(tipXZ.X, y, tipXZ.Y);
        rightWorld = new Vector3(rightXZPt.X, y, rightXZPt.Y);

        // 相位随时间向前推进：index * spatialStep = nowSec * waveHz 时取得波峰，使高亮从起点扫向落点。
        var safeTime = float.IsFinite(nowSec) ? nowSec : 0f;
        var safeHz = float.IsFinite(waveHz) && waveHz > 0f ? waveHz : 2.5f;
        var spatialStep = count > 1 ? MathF.Min(0.22f, 1.0f / count) : 0f;
        var phase = (safeTime * safeHz) - (index * spatialStep);
        var cosine = 0.5f + (0.5f * MathF.Cos(phase * MathF.Tau));
        waveIntensity = Math.Clamp(cosine * cosine, 0f, 1f);
    }

    /// <summary>零堆分配格式化倒计时文本（如 <c>"1.4s"</c>），返回写入字符数；无效或负值返回 0。</summary>
    public static int FormatCountdownSeconds(float remainingSec, Span<char> destination)
    {
        if (destination.Length < 4 || !float.IsFinite(remainingSec) || remainingSec < 0f)
            return 0;

        var clamped = MathF.Min(remainingSec, 99.9f);
        if (!clamped.TryFormat(destination, out var written, "F1", CultureInfo.InvariantCulture))
            return 0;

        if (written >= destination.Length)
            return 0;

        destination[written] = 's';
        return written + 1;
    }

    /// <summary>
    /// 计算 3D 弹跳抛物线弧的默认中点抬升高度（yalms）：按起终点水平距离的 0.28 倍并钳制于 <c>[2.5, 7.5]</c>。
    /// </summary>
    public static float ComputeDefaultArcApexLiftY(Vector3 startWorld, Vector3 endWorld)
    {
        if (!IsFinite(startWorld) || !IsFinite(endWorld))
            return 2.5f;

        var horizontalDist = Vector2.Distance(
            new Vector2(startWorld.X, startWorld.Z),
            new Vector2(endWorld.X, endWorld.Z));
        if (!float.IsFinite(horizontalDist))
            return 2.5f;

        return Math.Clamp(horizontalDist * 0.28f, 2.5f, 7.5f);
    }

    /// <summary>
    /// 求值 3D 抛物线弹跳弧在参数 <paramref name="u"/>（<c>[0..1]</c>）处的世界坐标：
    /// <c>Lerp(start, end, u) + (0, 4u(1-u) * apexLiftY, 0)</c>。
    /// </summary>
    public static Vector3 ComputeParabolicArcPoint(Vector3 startWorld, Vector3 endWorld, float apexLiftY, float u)
    {
        var t = float.IsFinite(u) ? Math.Clamp(u, 0f, 1f) : 0f;
        var lift = float.IsFinite(apexLiftY) ? apexLiftY : 0f;
        var linear = Vector3.Lerp(startWorld, endWorld, t);
        var arcOffsetY = 4f * t * (1f - t) * lift;
        return new Vector3(linear.X, linear.Y + arcOffsetY, linear.Z);
    }

    /// <summary>
    /// 从视图投影矩阵提取归一化水平相机右向向量（XZ 平面），供竖向公告板人字纹从任意视角都保持清晰可读；
    /// 矩阵退化时回退至 <see cref="Vector2.UnitX"/>。
    /// </summary>
    public static Vector2 ExtractCameraRightXZ(in Matrix4x4 viewProj)
    {
        var right = new Vector2(viewProj.M11, viewProj.M31);
        if (!IsFinite(right))
            return Vector2.UnitX;

        var lenSq = right.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq < 1e-6f)
            return Vector2.UnitX;

        return right / MathF.Sqrt(lenSq);
    }

    /// <summary>
    /// 计算第 <paramref name="index"/> 层竖向堆叠 3D 人字纹的左翼、尖端、右翼世界坐标与沿升/降方向行进的高亮波强度 <c>[0..1]</c>：
    /// <paramref name="rising"/> 为 <c>true</c> 时尖端朝上（<c>^</c>，弹跳台/进入浮空），为 <c>false</c> 时尖端朝下（<c>v</c>，下沉/取消浮空）。
    /// </summary>
    public static void ComputeVerticalChevronGeometry(
        Vector2 centerXZ,
        float groundY,
        Vector2 cameraRightXZ,
        int index,
        int count,
        bool rising,
        float nowSec,
        float halfWidthYalms,
        float heightStepYalms,
        float chevronHeightYalms,
        float waveHz,
        out Vector3 leftWorld,
        out Vector3 tipWorld,
        out Vector3 rightWorld,
        out float waveIntensity)
    {
        var safeCenter = IsFinite(centerXZ) ? centerXZ : Vector2.Zero;
        var safeGroundY = float.IsFinite(groundY) ? groundY : 0f;
        var rightDir = Vector2.UnitX;
        if (IsFinite(cameraRightXZ))
        {
            var lenSq = cameraRightXZ.LengthSquared();
            if (float.IsFinite(lenSq) && lenSq >= 1e-6f)
                rightDir = cameraRightXZ / MathF.Sqrt(lenSq);
        }

        var safeCount = Math.Clamp(count, 1, MaxVerticalChevronCount);
        var safeIndex = Math.Clamp(index, 0, safeCount - 1);
        var safeHalfW = float.IsFinite(halfWidthYalms) && halfWidthYalms > 0.02f ? halfWidthYalms : 0.32f;
        var safeStepY = float.IsFinite(heightStepYalms) && heightStepYalms > 0.05f ? heightStepYalms : 0.36f;
        var safeHeightY = float.IsFinite(chevronHeightYalms) && chevronHeightYalms > 0.02f ? chevronHeightYalms : 0.22f;
        var halfH = MathF.Min(safeHeightY, safeStepY * 0.85f) * 0.5f;

        var centerY = safeGroundY + GroundLiftY + VerticalChevronBaseOffsetY + (safeIndex * safeStepY);
        var tipY = rising ? centerY + halfH : centerY - halfH;
        var wingY = rising ? centerY - halfH : centerY + halfH;

        var leftXZ = safeCenter - (rightDir * safeHalfW);
        var rightXZ = safeCenter + (rightDir * safeHalfW);
        leftWorld = new Vector3(leftXZ.X, wingY, leftXZ.Y);
        tipWorld = new Vector3(safeCenter.X, tipY, safeCenter.Y);
        rightWorld = new Vector3(rightXZ.X, wingY, rightXZ.Y);

        // 上升波从底层扫向顶层（0 -> count-1），下降波从顶层扫向底层（count-1 -> 0）。
        var safeTime = float.IsFinite(nowSec) ? nowSec : 0f;
        var safeHz = float.IsFinite(waveHz) && waveHz > 0f ? waveHz : 2.2f;
        var spatialStep = safeCount > 1 ? MathF.Min(0.28f, 1.0f / safeCount) : 0f;
        var travelIndex = rising ? safeIndex : (safeCount - 1 - safeIndex);
        var phase = (safeTime * safeHz) - (travelIndex * spatialStep);
        var cosine = 0.5f + (0.5f * MathF.Cos(phase * MathF.Tau));
        waveIntensity = Math.Clamp(cosine * cosine, 0f, 1f);
    }

    /// <summary>
    /// 零堆分配格式化悬浮动作徽章文本：当 <paramref name="remainingSec"/> 非有限、<c>&lt;= 0</c> 或 <c>&gt; 9.9</c> 时仅写出 <c>"&lt;tag&gt;"</c>，
    /// 否则写出 <c>"&lt;tag&gt; 1.4s"</c>；目标缓冲区不足时安全截断且绝不越界或输出残缺秒数。
    /// </summary>
    public static int FormatActionBadgeText(ReadOnlySpan<char> tag, float remainingSec, Span<char> destination)
    {
        if (destination.IsEmpty)
            return 0;

        var hasCountdown = float.IsFinite(remainingSec)
            && remainingSec > 0f
            && remainingSec <= ActionBadgeMaxCountdownSec;

        if (hasCountdown)
        {
            Span<char> secBuf = stackalloc char[8];
            var secLen = FormatCountdownSeconds(remainingSec, secBuf);
            if (secLen > 0)
            {
                if (tag.IsEmpty)
                {
                    if (destination.Length < secLen)
                        return 0;

                    secBuf[..secLen].CopyTo(destination);
                    return secLen;
                }

                var totalLen = tag.Length + 1 + secLen;
                if (totalLen <= destination.Length)
                {
                    tag.CopyTo(destination);
                    destination[tag.Length] = ' ';
                    secBuf[..secLen].CopyTo(destination[(tag.Length + 1)..]);
                    return totalLen;
                }

                // 缓冲区紧张但仍可保留至少 1 个标签字符与完整倒计时时，截断标签并保留倒计时完整性。
                if (destination.Length >= secLen + 2)
                {
                    var maxTagLen = destination.Length - 1 - secLen;
                    tag[..maxTagLen].CopyTo(destination);
                    destination[maxTagLen] = ' ';
                    secBuf[..secLen].CopyTo(destination[(maxTagLen + 1)..]);
                    return destination.Length;
                }
            }
        }

        if (tag.IsEmpty)
            return 0;

        var copyLen = Math.Min(tag.Length, destination.Length);
        tag[..copyLen].CopyTo(destination);
        return copyLen;
    }

    /// <summary>绘制带深色描边衬底的 3D 世界线段（矩阵与视口尺寸重载，自动经齐次裁剪空间近平面裁剪）。</summary>
    public static void DrawOutlinedWorldSegment(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector3 startWorld,
        Vector3 endWorld,
        uint color,
        float thickness,
        float outlineExtra = DefaultOutlineExtraPx,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawOutlinedWorldSegment(drawList, in projection, viewportOrigin, startWorld, endWorld, color, thickness, outlineExtra);
    }

    /// <summary>绘制带深色描边衬底的 3D 世界线段（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawOutlinedWorldSegment(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector3 startWorld,
        Vector3 endWorld,
        uint color,
        float thickness,
        float outlineExtra = DefaultOutlineExtraPx)
    {
        if (drawList.IsNull || thickness <= 0f || (color >> 24) == 0u)
            return;

        if (!projection.TryProjectSegment(startWorld, endWorld, out var sa, out var sb))
            return;

        var pa = sa + viewportOrigin;
        var pb = sb + viewportOrigin;
        if (outlineExtra > 0f)
        {
            var outlineCol = ComputeOutlineColor(color);
            if (outlineCol != 0u)
                drawList.AddLine(pa, pb, outlineCol, thickness + outlineExtra);
        }

        drawList.AddLine(pa, pb, color, thickness);
    }

    /// <summary>绘制带深色描边衬底的 3D 世界箭头（若终点被近平面裁剪则自动省略箭头以免伪影）。</summary>
    public static void DrawOutlinedWorldArrow(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector3 startWorld,
        Vector3 endWorld,
        uint color,
        float thickness,
        float scale = 1f,
        float outlineExtra = DefaultOutlineExtraPx,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawOutlinedWorldArrow(drawList, in projection, viewportOrigin, startWorld, endWorld, color, thickness, scale, outlineExtra);
    }

    /// <summary>绘制带深色描边衬底的 3D 世界箭头（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawOutlinedWorldArrow(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector3 startWorld,
        Vector3 endWorld,
        uint color,
        float thickness,
        float scale = 1f,
        float outlineExtra = DefaultOutlineExtraPx)
    {
        if (drawList.IsNull || thickness <= 0f || (color >> 24) == 0u)
            return;

        if (!projection.TryProjectSegment(startWorld, endWorld, out var sa, out var sb, out _, out var clippedEnd))
            return;

        var pa = sa + viewportOrigin;
        var pb = sb + viewportOrigin;
        var outlineCol = outlineExtra > 0f ? ComputeOutlineColor(color) : 0u;

        if (outlineCol != 0u)
            drawList.AddLine(pa, pb, outlineCol, thickness + outlineExtra);
        drawList.AddLine(pa, pb, color, thickness);

        if (clippedEnd)
            return;

        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var dir = pb - pa;
        var len = dir.Length();
        if (len < 6f * safeScale)
            return;

        var unit = dir / len;
        var perp = new Vector2(-unit.Y, unit.X);
        var headLen = 9.5f * safeScale;
        var headWidth = 5.2f * safeScale;
        var backCenter = pb - (unit * headLen);
        var leftPt = backCenter + (perp * headWidth);
        var rightPt = backCenter - (perp * headWidth);

        if (outlineCol != 0u)
            drawList.AddTriangle(pb, leftPt, rightPt, outlineCol, MathF.Max(1.5f, outlineExtra * 0.85f));
        drawList.AddTriangleFilled(pb, leftPt, rightPt, color);
    }

    /// <summary>绘制世界空间等距虚线（矩阵与视口尺寸重载，每段经近平面裁剪并带深色描边）。</summary>
    public static void DrawWorldDashedSegment(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector3 startWorld,
        Vector3 endWorld,
        uint color,
        float thickness,
        float dashYalms = 0.7f,
        float gapYalms = 0.5f,
        float outlineExtra = 2.0f,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldDashedSegment(drawList, in projection, viewportOrigin, startWorld, endWorld, color, thickness, dashYalms, gapYalms, outlineExtra);
    }

    /// <summary>绘制世界空间等距虚线（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldDashedSegment(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector3 startWorld,
        Vector3 endWorld,
        uint color,
        float thickness,
        float dashYalms = 0.7f,
        float gapYalms = 0.5f,
        float outlineExtra = 2.0f)
    {
        if (drawList.IsNull || thickness <= 0f || (color >> 24) == 0u)
            return;

        var count = ComputeDashedSubdivisions(startWorld, endWorld, dashYalms, gapYalms, out var dashRatio);
        if (count <= 0)
            return;

        var invCount = 1f / count;
        for (var i = 0; i < count; i++)
        {
            var t0 = i * invCount;
            var t1 = MathF.Min(1f, t0 + (invCount * dashRatio));
            var a = Vector3.Lerp(startWorld, endWorld, t0);
            var b = Vector3.Lerp(startWorld, endWorld, t1);
            DrawOutlinedWorldSegment(drawList, in projection, viewportOrigin, a, b, color, thickness, outlineExtra);
        }
    }

    /// <summary>绘制贴地圆环（矩阵与视口尺寸重载，自动抬升 <see cref="GroundLiftY"/>，先统一画深描边再画前景避免接缝压黑）。</summary>
    public static void DrawWorldRing(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector2 centerXZ,
        float groundY,
        float radiusYalms,
        uint color,
        float thickness,
        int segments = 28,
        float outlineExtra = 2.2f,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldRing(drawList, in projection, viewportOrigin, centerXZ, groundY, radiusYalms, color, thickness, segments, outlineExtra);
    }

    /// <summary>绘制贴地圆环（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldRing(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector2 centerXZ,
        float groundY,
        float radiusYalms,
        uint color,
        float thickness,
        int segments = 28,
        float outlineExtra = 2.2f)
    {
        if (drawList.IsNull || thickness <= 0f || (color >> 24) == 0u
            || !IsFinite(centerXZ) || !float.IsFinite(groundY) || !float.IsFinite(radiusYalms) || radiusYalms <= 0.01f)
        {
            return;
        }

        var segs = Math.Clamp(segments, 4, MaxRingSegments);
        Span<Vector2> screenStarts = stackalloc Vector2[segs];
        Span<Vector2> screenEnds = stackalloc Vector2[segs];
        var projectedCount = 0;

        var y = groundY + GroundLiftY;
        var step = MathF.Tau / segs;
        var prev = new Vector3(centerXZ.X + radiusYalms, y, centerXZ.Y);
        for (var i = 1; i <= segs; i++)
        {
            var angle = step * i;
            var next = new Vector3(
                centerXZ.X + (MathF.Cos(angle) * radiusYalms),
                y,
                centerXZ.Y + (MathF.Sin(angle) * radiusYalms));
            if (projection.TryProjectSegment(prev, next, out var sa, out var sb))
            {
                screenStarts[projectedCount] = sa + viewportOrigin;
                screenEnds[projectedCount] = sb + viewportOrigin;
                projectedCount++;
            }

            prev = next;
        }

        if (projectedCount == 0)
            return;

        if (outlineExtra > 0f)
        {
            var outlineCol = ComputeOutlineColor(color);
            if (outlineCol != 0u)
            {
                var outlineThick = thickness + outlineExtra;
                for (var i = 0; i < projectedCount; i++)
                    drawList.AddLine(screenStarts[i], screenEnds[i], outlineCol, outlineThick);
            }
        }

        for (var i = 0; i < projectedCount; i++)
            drawList.AddLine(screenStarts[i], screenEnds[i], color, thickness);
    }

    /// <summary>绘制贴地菱形（用于 SIPP 原地等待点，形状与圆环区分以提升色盲可读性）。</summary>
    public static void DrawWorldWaitDiamond(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector2 centerXZ,
        float groundY,
        float radiusYalms,
        uint color,
        float thickness,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldWaitDiamond(drawList, in projection, viewportOrigin, centerXZ, groundY, radiusYalms, color, thickness);
    }

    /// <summary>绘制贴地菱形（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldWaitDiamond(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector2 centerXZ,
        float groundY,
        float radiusYalms,
        uint color,
        float thickness)
    {
        if (drawList.IsNull || thickness <= 0f || (color >> 24) == 0u
            || !IsFinite(centerXZ) || !float.IsFinite(groundY) || !float.IsFinite(radiusYalms) || radiusYalms <= 0.01f)
        {
            return;
        }

        var y = groundY + GroundLiftY;
        var p0 = new Vector3(centerXZ.X, y, centerXZ.Y - radiusYalms);
        var p1 = new Vector3(centerXZ.X + radiusYalms, y, centerXZ.Y);
        var p2 = new Vector3(centerXZ.X, y, centerXZ.Y + radiusYalms);
        var p3 = new Vector3(centerXZ.X - radiusYalms, y, centerXZ.Y);

        Span<Vector2> starts = stackalloc Vector2[4];
        Span<Vector2> ends = stackalloc Vector2[4];
        var count = 0;
        CollectProjected(in projection, viewportOrigin, p0, p1, starts, ends, ref count);
        CollectProjected(in projection, viewportOrigin, p1, p2, starts, ends, ref count);
        CollectProjected(in projection, viewportOrigin, p2, p3, starts, ends, ref count);
        CollectProjected(in projection, viewportOrigin, p3, p0, starts, ends, ref count);

        EmitOutlinedSegments(drawList, starts[..count], ends[..count], color, thickness, 2.2f);
    }

    /// <summary>绘制贴地危险 X 标记（用于场外落点或落入 AoE 的不安全击退终点）。</summary>
    public static void DrawWorldDangerX(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector2 centerXZ,
        float groundY,
        float radiusYalms,
        uint color,
        float thickness,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldDangerX(drawList, in projection, viewportOrigin, centerXZ, groundY, radiusYalms, color, thickness);
    }

    /// <summary>绘制贴地危险 X 标记（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldDangerX(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector2 centerXZ,
        float groundY,
        float radiusYalms,
        uint color,
        float thickness)
    {
        if (drawList.IsNull || thickness <= 0f || (color >> 24) == 0u
            || !IsFinite(centerXZ) || !float.IsFinite(groundY) || !float.IsFinite(radiusYalms) || radiusYalms <= 0.01f)
        {
            return;
        }

        var y = groundY + GroundLiftY;
        var d = radiusYalms * DiagonalHalfUnit;
        var a1 = new Vector3(centerXZ.X - d, y, centerXZ.Y - d);
        var b1 = new Vector3(centerXZ.X + d, y, centerXZ.Y + d);
        var a2 = new Vector3(centerXZ.X - d, y, centerXZ.Y + d);
        var b2 = new Vector3(centerXZ.X + d, y, centerXZ.Y - d);

        Span<Vector2> starts = stackalloc Vector2[2];
        Span<Vector2> ends = stackalloc Vector2[2];
        var count = 0;
        CollectProjected(in projection, viewportOrigin, a1, b1, starts, ends, ref count);
        CollectProjected(in projection, viewportOrigin, a2, b2, starts, ends, ref count);

        EmitOutlinedSegments(drawList, starts[..count], ends[..count], color, thickness, 2.4f);
    }

    /// <summary>绘制带深色外框的绕行拐点圆点（凸显绕开毒圈的折线顶点）。</summary>
    public static void DrawWorldCornerDot(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector2 posXZ,
        float groundY,
        float screenRadiusPx,
        uint color,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldCornerDot(drawList, in projection, viewportOrigin, posXZ, groundY, screenRadiusPx, color);
    }

    /// <summary>绘制带深色外框的绕行拐点圆点（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldCornerDot(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector2 posXZ,
        float groundY,
        float screenRadiusPx,
        uint color)
    {
        if (drawList.IsNull || screenRadiusPx <= 0f || (color >> 24) == 0u
            || !IsFinite(posXZ) || !float.IsFinite(groundY))
        {
            return;
        }

        var world = new Vector3(posXZ.X, groundY + GroundLiftY, posXZ.Y);
        if (!projection.TryProject(world, out var screen))
            return;

        var center = screen + viewportOrigin;
        var outlineCol = ComputeOutlineColor(color, 0.80f);
        if (outlineCol != 0u)
            drawList.AddCircleFilled(center, screenRadiusPx + 1.5f, outlineCol, 12);

        drawList.AddCircleFilled(center, screenRadiusPx, color, 12);
    }

    /// <summary>
    /// 绘制 FFXIV 风格的 3D 贴地连续人字纹（<c>&gt; &gt; &gt; &gt; &gt;</c>），从 <paramref name="startXZ"/> 指向 <paramref name="endXZ"/>，
    /// 支持击退与拉拽双向位移，自带深色描边与沿位移方向行进的高亮波。
    /// </summary>
    public static void DrawWorldChevrons(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector2 startXZ,
        Vector2 endXZ,
        float groundY,
        uint baseColor,
        uint highlightColor,
        float nowSec,
        float spacingYalms = 1.1f,
        float halfWidthYalms = 0.55f,
        float chevronLengthYalms = 0.45f,
        float thickness = 2.6f,
        int maxChevrons = MaxChevronCount,
        float waveHz = 2.5f,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldChevrons(
            drawList,
            in projection,
            viewportOrigin,
            startXZ,
            endXZ,
            groundY,
            baseColor,
            highlightColor,
            nowSec,
            spacingYalms,
            halfWidthYalms,
            chevronLengthYalms,
            thickness,
            maxChevrons,
            waveHz);
    }

    /// <summary>绘制 3D 贴地连续人字纹（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldChevrons(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector2 startXZ,
        Vector2 endXZ,
        float groundY,
        uint baseColor,
        uint highlightColor,
        float nowSec,
        float spacingYalms = 1.1f,
        float halfWidthYalms = 0.55f,
        float chevronLengthYalms = 0.45f,
        float thickness = 2.6f,
        int maxChevrons = MaxChevronCount,
        float waveHz = 2.5f)
    {
        if (drawList.IsNull || thickness <= 0f || ((baseColor >> 24) == 0u && (highlightColor >> 24) == 0u))
            return;

        var count = ComputeChevronLayout(startXZ, endXZ, spacingYalms, maxChevrons, out var unitDir, out var right, out _, out var stepYalms);
        if (count <= 0)
            return;

        for (var i = 0; i < count; i++)
        {
            ComputeChevronGeometry(
                startXZ,
                unitDir,
                right,
                groundY,
                i,
                count,
                stepYalms,
                halfWidthYalms,
                chevronLengthYalms,
                nowSec,
                waveHz,
                out var leftWorld,
                out var tipWorld,
                out var rightWorld,
                out var wave);

            var col = LerpColor(baseColor, highlightColor, wave);
            if ((col >> 24) == 0u)
                continue;

            var wingThick = thickness * (1f + (0.18f * wave));
            var outlineCol = ComputeOutlineColor(col, 0.78f);
            var outlineThick = wingThick + 2.4f;

            var okLeft = projection.TryProjectSegment(leftWorld, tipWorld, out var l0, out var l1);
            var okRight = projection.TryProjectSegment(rightWorld, tipWorld, out var r0, out var r1);

            if (outlineCol != 0u)
            {
                if (okLeft) drawList.AddLine(l0 + viewportOrigin, l1 + viewportOrigin, outlineCol, outlineThick);
                if (okRight) drawList.AddLine(r0 + viewportOrigin, r1 + viewportOrigin, outlineCol, outlineThick);
            }

            if (okLeft) drawList.AddLine(l0 + viewportOrigin, l1 + viewportOrigin, col, wingThick);
            if (okRight) drawList.AddLine(r0 + viewportOrigin, r1 + viewportOrigin, col, wingThick);
        }
    }

    /// <summary>在 3D 投影点旁零堆分配绘制带深色阴影的简短倒计时文本（如 <c>"1.4s"</c>）。</summary>
    public static void DrawWorldCountdownLabel(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector2 posXZ,
        float groundY,
        float remainingSec,
        uint color,
        Vector2 pixelOffset = default,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldCountdownLabel(drawList, in projection, viewportOrigin, posXZ, groundY, remainingSec, color, pixelOffset);
    }

    /// <summary>在 3D 投影点旁零堆分配绘制带深色阴影的简短倒计时文本（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldCountdownLabel(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector2 posXZ,
        float groundY,
        float remainingSec,
        uint color,
        Vector2 pixelOffset = default)
    {
        if (drawList.IsNull || (color >> 24) == 0u || !IsFinite(posXZ) || !float.IsFinite(groundY))
            return;

        Span<char> buffer = stackalloc char[16];
        var len = FormatCountdownSeconds(remainingSec, buffer);
        if (len <= 0)
            return;

        var world = new Vector3(posXZ.X, groundY + GroundLiftY, posXZ.Y);
        if (!projection.TryProject(world, out var screen))
            return;

        ReadOnlySpan<char> text = buffer[..len];
        var textSize = ImGui.CalcTextSize(text);
        var pos = new Vector2(
            screen.X + viewportOrigin.X + pixelOffset.X - (textSize.X * 0.5f),
            screen.Y + viewportOrigin.Y + pixelOffset.Y - (textSize.Y * 0.5f));

        var shadowCol = ComputeOutlineColor(color, 0.88f);
        if (shadowCol != 0u)
        {
            drawList.AddText(pos + new Vector2(-1f, 0f), shadowCol, text);
            drawList.AddText(pos + new Vector2(1f, 0f), shadowCol, text);
            drawList.AddText(pos + new Vector2(0f, -1f), shadowCol, text);
            drawList.AddText(pos + new Vector2(0f, 1f), shadowCol, text);
        }

        drawList.AddText(pos, color, text);
    }

    /// <summary>
    /// 绘制带深色描边衬底与飞行方向行进高亮波的 3D 虚线抛物线弹跳弧（矩阵与视口尺寸重载，自动抬升 <see cref="GroundLiftY"/> 并经近平面裁剪）。
    /// 当 <paramref name="apexLiftY"/> 非正或非有限时自动按起终点水平距离推导弧顶高度。
    /// </summary>
    public static void DrawWorldParabolicArc(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector3 startWorld,
        Vector3 endWorld,
        float apexLiftY,
        uint baseColor,
        uint highlightColor,
        float nowSec,
        float thickness = 2.6f,
        int subdivisions = 20,
        float waveHz = 2.0f,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldParabolicArc(
            drawList,
            in projection,
            viewportOrigin,
            startWorld,
            endWorld,
            apexLiftY,
            baseColor,
            highlightColor,
            nowSec,
            thickness,
            subdivisions,
            waveHz);
    }

    /// <summary>绘制带深色描边衬底与飞行方向行进高亮波的 3D 虚线抛物线弹跳弧（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldParabolicArc(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector3 startWorld,
        Vector3 endWorld,
        float apexLiftY,
        uint baseColor,
        uint highlightColor,
        float nowSec,
        float thickness = 2.6f,
        int subdivisions = 20,
        float waveHz = 2.0f)
    {
        if (drawList.IsNull || thickness <= 0f || ((baseColor >> 24) == 0u && (highlightColor >> 24) == 0u)
            || !IsFinite(startWorld) || !IsFinite(endWorld))
        {
            return;
        }

        var totalDist = Vector3.Distance(startWorld, endWorld);
        if (!float.IsFinite(totalDist) || totalDist < MinSegmentLengthYalms)
            return;

        var liftedStart = new Vector3(startWorld.X, startWorld.Y + GroundLiftY, startWorld.Z);
        var liftedEnd = new Vector3(endWorld.X, endWorld.Y + GroundLiftY, endWorld.Z);
        var effectiveApex = float.IsFinite(apexLiftY) && apexLiftY > 0f
            ? apexLiftY
            : ComputeDefaultArcApexLiftY(startWorld, endWorld);

        var segs = Math.Clamp(subdivisions, 4, MaxParabolicSubdivisions);
        Span<Vector2> screenStarts = stackalloc Vector2[segs];
        Span<Vector2> screenEnds = stackalloc Vector2[segs];
        Span<uint> segColors = stackalloc uint[segs];
        Span<float> segWidths = stackalloc float[segs];
        var projectedCount = 0;

        var safeTime = float.IsFinite(nowSec) ? nowSec : 0f;
        var safeHz = float.IsFinite(waveHz) && waveHz > 0f ? waveHz : 2.0f;
        var invSegs = 1f / segs;
        const float dashFillRatio = 0.72f;

        for (var i = 0; i < segs; i++)
        {
            var u0 = i * invSegs;
            var u1 = MathF.Min(1f, u0 + (invSegs * dashFillRatio));
            var pA = ComputeParabolicArcPoint(liftedStart, liftedEnd, effectiveApex, u0);
            var pB = ComputeParabolicArcPoint(liftedStart, liftedEnd, effectiveApex, u1);
            if (!projection.TryProjectSegment(pA, pB, out var sa, out var sb))
                continue;

            var uMid = (i + 0.5f) * invSegs;
            var phase = (safeTime * safeHz) - (uMid * 1.5f);
            var cos = 0.5f + (0.5f * MathF.Cos(phase * MathF.Tau));
            var wave = Math.Clamp(cos * cos, 0f, 1f);
            var col = LerpColor(baseColor, highlightColor, wave);
            if ((col >> 24) == 0u)
                continue;

            screenStarts[projectedCount] = sa + viewportOrigin;
            screenEnds[projectedCount] = sb + viewportOrigin;
            segColors[projectedCount] = col;
            segWidths[projectedCount] = thickness * (1f + (0.20f * wave));
            projectedCount++;
        }

        if (projectedCount == 0)
            return;

        // 双遍绘制：先全量深色描边衬底，再前景高光线，避免相邻虚线段描边端帽互相遮压。
        for (var i = 0; i < projectedCount; i++)
        {
            var outlineCol = ComputeOutlineColor(segColors[i], 0.78f);
            if (outlineCol != 0u)
                drawList.AddLine(screenStarts[i], screenEnds[i], outlineCol, segWidths[i] + 2.2f);
        }

        for (var i = 0; i < projectedCount; i++)
            drawList.AddLine(screenStarts[i], screenEnds[i], segColors[i], segWidths[i]);
    }

    /// <summary>
    /// 在机关/状态区域中心上方绘制竖向堆叠的 3D 人字纹（矩阵与视口尺寸重载，自动按相机水平右向公告板对齐并沿升/降方向行进高亮波）。
    /// </summary>
    public static void DrawWorldVerticalChevrons(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector2 centerXZ,
        float groundY,
        uint baseColor,
        uint highlightColor,
        bool rising,
        float nowSec,
        int count = 3,
        float halfWidthYalms = 0.32f,
        float thickness = 2.2f,
        float waveHz = 2.2f,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldVerticalChevrons(
            drawList,
            in projection,
            viewportOrigin,
            centerXZ,
            groundY,
            baseColor,
            highlightColor,
            rising,
            nowSec,
            count,
            halfWidthYalms,
            thickness,
            waveHz);
    }

    /// <summary>在机关/状态区域中心上方绘制竖向堆叠的 3D 人字纹（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldVerticalChevrons(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector2 centerXZ,
        float groundY,
        uint baseColor,
        uint highlightColor,
        bool rising,
        float nowSec,
        int count = 3,
        float halfWidthYalms = 0.32f,
        float thickness = 2.2f,
        float waveHz = 2.2f)
    {
        if (drawList.IsNull || thickness <= 0f || ((baseColor >> 24) == 0u && (highlightColor >> 24) == 0u)
            || !IsFinite(centerXZ) || !float.IsFinite(groundY))
        {
            return;
        }

        var safeCount = Math.Clamp(count, 1, MaxVerticalChevronCount);
        var vp = projection.ViewProjection;
        var cameraRightXZ = ExtractCameraRightXZ(in vp);
        var safeHalfW = float.IsFinite(halfWidthYalms) && halfWidthYalms > 0.02f ? halfWidthYalms : 0.32f;
        var heightStepYalms = MathF.Max(0.28f, safeHalfW * 1.12f);
        var chevronHeightYalms = MathF.Max(0.18f, safeHalfW * 0.72f);

        var maxSegs = safeCount * 2;
        Span<Vector2> screenStarts = stackalloc Vector2[maxSegs];
        Span<Vector2> screenEnds = stackalloc Vector2[maxSegs];
        Span<uint> segColors = stackalloc uint[maxSegs];
        Span<float> segWidths = stackalloc float[maxSegs];
        var projectedCount = 0;

        for (var i = 0; i < safeCount; i++)
        {
            ComputeVerticalChevronGeometry(
                centerXZ,
                groundY,
                cameraRightXZ,
                i,
                safeCount,
                rising,
                nowSec,
                safeHalfW,
                heightStepYalms,
                chevronHeightYalms,
                waveHz,
                out var leftWorld,
                out var tipWorld,
                out var rightWorld,
                out var wave);

            var col = LerpColor(baseColor, highlightColor, wave);
            if ((col >> 24) == 0u)
                continue;

            var wingThick = thickness * (1f + (0.18f * wave));
            if (projection.TryProjectSegment(leftWorld, tipWorld, out var l0, out var l1))
            {
                screenStarts[projectedCount] = l0 + viewportOrigin;
                screenEnds[projectedCount] = l1 + viewportOrigin;
                segColors[projectedCount] = col;
                segWidths[projectedCount] = wingThick;
                projectedCount++;
            }

            if (projection.TryProjectSegment(rightWorld, tipWorld, out var r0, out var r1))
            {
                screenStarts[projectedCount] = r0 + viewportOrigin;
                screenEnds[projectedCount] = r1 + viewportOrigin;
                segColors[projectedCount] = col;
                segWidths[projectedCount] = wingThick;
                projectedCount++;
            }
        }

        if (projectedCount == 0)
            return;

        for (var i = 0; i < projectedCount; i++)
        {
            var outlineCol = ComputeOutlineColor(segColors[i], 0.78f);
            if (outlineCol != 0u)
                drawList.AddLine(screenStarts[i], screenEnds[i], outlineCol, segWidths[i] + 2.2f);
        }

        for (var i = 0; i < projectedCount; i++)
            drawList.AddLine(screenStarts[i], screenEnds[i], segColors[i], segWidths[i]);
    }

    /// <summary>绘制贴地交互印记（外圆环 + 内嵌菱形，双遍深色描边，矩阵与视口尺寸重载），与踩入圆环及原地等待菱形明确区分。</summary>
    public static void DrawWorldInteractGlyph(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector2 centerXZ,
        float groundY,
        float radiusYalms,
        uint color,
        float thickness,
        int ringSegments = 24,
        Vector2 viewportOrigin = default)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldInteractGlyph(drawList, in projection, viewportOrigin, centerXZ, groundY, radiusYalms, color, thickness, ringSegments);
    }

    /// <summary>绘制贴地交互印记（外圆环 + 内嵌菱形，<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldInteractGlyph(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector2 centerXZ,
        float groundY,
        float radiusYalms,
        uint color,
        float thickness,
        int ringSegments = 24)
    {
        if (drawList.IsNull || thickness <= 0f || (color >> 24) == 0u
            || !IsFinite(centerXZ) || !float.IsFinite(groundY) || !float.IsFinite(radiusYalms) || radiusYalms <= 0.01f)
        {
            return;
        }

        DrawWorldRing(drawList, in projection, viewportOrigin, centerXZ, groundY, radiusYalms, color, thickness, ringSegments, outlineExtra: 2.2f);
        DrawWorldWaitDiamond(
            drawList,
            in projection,
            viewportOrigin,
            centerXZ,
            groundY,
            radiusYalms * 0.56f,
            color,
            MathF.Max(1.4f, thickness * 0.90f));
    }

    /// <summary>在 3D 世界锚点处零堆分配绘制深色玻璃胶囊悬浮动作徽章（矩阵与视口尺寸重载，含强调色脉动边框与可选倒计时）。</summary>
    public static void DrawWorldActionBadge(
        ImDrawListPtr drawList,
        in Matrix4x4 viewProj,
        Vector2 screenSize,
        Vector3 anchorWorld,
        ReadOnlySpan<char> tag,
        float remainingSec,
        uint accentColor,
        float pulseFactor = 1f,
        Vector2 pixelOffset = default,
        Vector2 viewportOrigin = default,
        float scale = 1f)
    {
        var projection = new WorldProjection(viewProj, screenSize);
        DrawWorldActionBadge(drawList, in projection, viewportOrigin, anchorWorld, tag, remainingSec, accentColor, pulseFactor, pixelOffset, scale);
    }

    /// <summary>在 3D 世界锚点处零堆分配绘制深色玻璃胶囊悬浮动作徽章（<see cref="WorldProjection"/> 重载）。</summary>
    public static void DrawWorldActionBadge(
        ImDrawListPtr drawList,
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector3 anchorWorld,
        ReadOnlySpan<char> tag,
        float remainingSec,
        uint accentColor,
        float pulseFactor = 1f,
        Vector2 pixelOffset = default,
        float scale = 1f)
    {
        if (drawList.IsNull || (accentColor >> 24) == 0u || !IsFinite(anchorWorld))
            return;

        Span<char> buffer = stackalloc char[40];
        var len = FormatActionBadgeText(tag, remainingSec, buffer);
        if (len <= 0)
            return;

        if (!projection.TryProject(anchorWorld, out var screen))
            return;

        ReadOnlySpan<char> text = buffer[..len];
        var textSize = ImGui.CalcTextSize(text);

        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var padX = 8f * safeScale;
        var padY = 4f * safeScale;
        var pillSize = new Vector2(textSize.X + (padX * 2f), textSize.Y + (padY * 2f));
        var center = screen + viewportOrigin + pixelOffset;
        var min = new Vector2(center.X - (pillSize.X * 0.5f), center.Y - (pillSize.Y * 0.5f));
        var max = min + pillSize;
        var rounding = pillSize.Y * 0.5f;

        var safePulse = float.IsFinite(pulseFactor) ? Math.Clamp(pulseFactor, 0f, 1f) : 1f;
        var accentAlpha = ((accentColor >> 24) & 0xFFu) / 255f;

        var bgCol = PackColor(UiColors.IslandSurface with { W = 0.84f * accentAlpha });
        drawList.AddRectFilled(min, max, bgCol, rounding);

        var borderCol = ScaleAlpha(accentColor, 0.72f + (0.28f * safePulse));
        var borderThick = 1.35f + (0.95f * safePulse);
        drawList.AddRect(min, max, borderCol, rounding, ImDrawFlags.None, borderThick);

        var textPos = new Vector2(min.X + padX, min.Y + padY);
        var textCol = PackColor(UiColors.TextPrimary with { W = accentAlpha });
        var shadowCol = ComputeOutlineColor(textCol, 0.88f);
        if (shadowCol != 0u)
        {
            drawList.AddText(textPos + new Vector2(0f, 1f), shadowCol, text);
            drawList.AddText(textPos + new Vector2(1f, 0f), shadowCol, text);
        }

        drawList.AddText(textPos, textCol, text);
    }

    private static void CollectProjected(
        in WorldProjection projection,
        Vector2 viewportOrigin,
        Vector3 worldA,
        Vector3 worldB,
        Span<Vector2> starts,
        Span<Vector2> ends,
        ref int count)
    {
        if (projection.TryProjectSegment(worldA, worldB, out var sa, out var sb))
        {
            starts[count] = sa + viewportOrigin;
            ends[count] = sb + viewportOrigin;
            count++;
        }
    }

    private static void EmitOutlinedSegments(
        ImDrawListPtr drawList,
        ReadOnlySpan<Vector2> starts,
        ReadOnlySpan<Vector2> ends,
        uint color,
        float thickness,
        float outlineExtra)
    {
        if (starts.IsEmpty)
            return;

        if (outlineExtra > 0f)
        {
            var outlineCol = ComputeOutlineColor(color);
            if (outlineCol != 0u)
            {
                var outlineThick = thickness + outlineExtra;
                for (var i = 0; i < starts.Length; i++)
                    drawList.AddLine(starts[i], ends[i], outlineCol, outlineThick);
            }
        }

        for (var i = 0; i < starts.Length; i++)
            drawList.AddLine(starts[i], ends[i], color, thickness);
    }

    private static uint PackChannel(float value)
    {
        if (!float.IsFinite(value))
            return 0u;

        return (uint)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
    }

    private static uint LerpByte(uint a, uint b, float t)
        => (uint)MathF.Round(a + (((float)b - a) * t));

    private static uint ScaleAlpha(uint abgr, float factor)
    {
        var safeFactor = float.IsFinite(factor) ? Math.Clamp(factor, 0f, 1f) : 1f;
        var a = (uint)MathF.Round(((abgr >> 24) & 0xFFu) * safeFactor);
        return (abgr & 0x00FF_FFFFu) | (a << 24);
    }

    private static bool IsFinite(Vector2 v)
        => float.IsFinite(v.X) && float.IsFinite(v.Y);

    private static bool IsFinite(Vector3 v)
        => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
