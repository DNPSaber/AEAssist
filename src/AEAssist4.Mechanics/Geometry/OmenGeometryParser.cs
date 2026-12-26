using System.Globalization;
using System.Text.RegularExpressions;

namespace AEAssist4.Mechanics;

/// <summary>从 Lumina <c>Omen.Path</c> 解析出的辅助几何参数（纯值类型、零堆分配）。</summary>
public readonly record struct OmenGeometryInfo(
    float ConeHalfAngleRad,
    float DonutInnerRatio,
    bool IsBidirectionalRect,
    bool HasOmenPath);

/// <summary>
/// 从 FFXIV Lumina <c>Omen.Path</c> 资源路径中提取扇形角度、月环内外径比、
/// 扇形月环、三角形顶角及双向矩形等几何元数据（编译期生成正则，零额外运行时反射）。
/// </summary>
public static partial class OmenGeometryParser
{
    private const float DegToRad = MathF.PI / 180f;

    // 扇形月环形式 1：gl_fan_o60h30m6p、gl_fan_o60h16m6p、gl_fan_o60h23m14p、gl_fan_o60h30m21p
    [GeneratedRegex(@"o(\d{2,3})h(\d+)m(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FanDonutOhmRegex();

    // 扇形月环形式 2：m0943_fan90_14_9_t1、m0943_fan57_19_14_t1
    [GeneratedRegex(@"(?:fan|fin)_?(\d{2,3})r?_(\d{1,3})_([1-9]\d{0,2})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FanDonutUnderscoreRegex();

    // 扇形月环形式 3：gl_fan270_1005af、gl_fan180_4010c、gl_fan90r_1005_x1、m0055_fan240r_2620_e1
    [GeneratedRegex(@"(?:fan|fin)_?(\d{2,3})r?_(\d{2})(\d{2})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FanDonutCompactRegex();

    // 扇形全角：gl_fan060_1bf、gl_fan80_o0g、m0611_fan_60x、c0501_fin240_01m1、z6r3_b4_fan_d60_20_k2、m0070_fan360_0a1、gl_fan010_o0x1
    [GeneratedRegex(@"(?:fan|fin)_?(?:d)?(\d{2,3})(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FanAngleRegex();

    // 三角形顶角：x6d3_b2_triangle30_p1、triangle60、triangle90
    [GeneratedRegex(@"triangle_?(\d{2,3})(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TriangleAngleRegex();

    // 月环形式 1：m0295_fire_sircle_h30m10_01i
    [GeneratedRegex(@"(?:sircle|sicle|circle|donut|don|dnt)_?h(\d+)m(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DonutHmRegex();

    // 月环形式 2：firedonuts_30m6m0p
    [GeneratedRegex(@"donuts?_?(\d+)m(\d+)m", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DonutMmRegex();

    // 月环形式 3：m0830_donut50_7_dark_01k1、m0830_donut9_2_dark_01k1（拒绝前导零变体后缀 _01）
    [GeneratedRegex(@"(?:sircle|sicle|circle|donut|don|dnt)_?(\d{1,3})_([1-9]\d?)(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DonutUnderscoreRegex();

    // 月环形式 4：gl_sircle_1005bf、er_sicle_1811t、gl_circle4006_o0g、m0611_don_1907x、model_don1409_o0x、gl_dnt_6005ar2、gl_donut3016_o0r1
    [GeneratedRegex(@"(?:sircle|sicle|circle|donut|don|dnt)_?(\d{2})(\d{2})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DonutCompactRegex();

    // 月环简写形式（如 m0820_d3010_01k1）：禁止可选下划线并限定外径 >= 10 且内径 >= 3，避免把编号/日期片段误判为月环。
    [GeneratedRegex(@"_d(\d{2})(\d{2})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DonutShortDRegex();

    /// <summary>解析指定 <c>Omen.Path</c> 字符串并提取辅助几何参数；空串返回默认值。</summary>
    public static OmenGeometryInfo Parse(string? omenPath)
    {
        if (string.IsNullOrWhiteSpace(omenPath))
            return default;

        var isBidirectionalRect = omenPath.Contains("general_x02", StringComparison.OrdinalIgnoreCase);
        var coneHalfAngleRad = 0f;
        var donutInnerRatio = 0f;

        // 优先匹配同时携带角度与内外径比的扇形月环命名模式。
        if (!TryParseFanDonut(FanDonutOhmRegex(), omenPath, out coneHalfAngleRad, out donutInnerRatio)
            && !TryParseFanDonut(FanDonutUnderscoreRegex(), omenPath, out coneHalfAngleRad, out donutInnerRatio))
        {
            TryParseFanDonut(FanDonutCompactRegex(), omenPath, out coneHalfAngleRad, out donutInnerRatio);
        }

        // 若未从扇形月环解析出角度，则依次尝试扇形与三角形顶角。
        if (coneHalfAngleRad <= 0f)
        {
            if (TryParseAngle(FanAngleRegex(), omenPath, minDeg: 10, maxDeg: 360, out var fanHalfRad))
                coneHalfAngleRad = fanHalfRad;
            else if (TryParseAngle(TriangleAngleRegex(), omenPath, minDeg: 10, maxDeg: 180, out var triHalfRad))
                coneHalfAngleRad = triHalfRad;
        }

        // 仅在未命中扇形/三角形角度且未解析出内外径比时，尝试纯月环命名模式（防止纯扇形后缀误判为月环）。
        if (donutInnerRatio <= 0f && coneHalfAngleRad <= 0f)
        {
            if (!TryParseDonutRatio(DonutHmRegex(), omenPath, out donutInnerRatio)
                && !TryParseDonutRatio(DonutMmRegex(), omenPath, out donutInnerRatio)
                && !TryParseDonutRatio(DonutUnderscoreRegex(), omenPath, out donutInnerRatio)
                && !TryParseDonutRatio(DonutCompactRegex(), omenPath, out donutInnerRatio))
            {
                TryParseDonutRatio(DonutShortDRegex(), omenPath, out donutInnerRatio, minOuter: 10, minInner: 3);
            }
        }

        return new OmenGeometryInfo(
            ConeHalfAngleRad: coneHalfAngleRad,
            DonutInnerRatio: donutInnerRatio,
            IsBidirectionalRect: isBidirectionalRect,
            HasOmenPath: true);
    }

    private static bool TryParseFanDonut(Regex regex, string path, out float halfAngleRad, out float innerRatio, int minOuter = 2)
    {
        halfAngleRad = 0f;
        innerRatio = 0f;

        for (var m = regex.Match(path); m.Success; m = m.NextMatch())
        {
            if (!int.TryParse(m.Groups[1].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var deg)
                || deg is < 10 or > 360)
            {
                continue;
            }

            if (!int.TryParse(m.Groups[2].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var outer)
                || !int.TryParse(m.Groups[3].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var inner)
                || outer < minOuter
                || inner <= 0
                || outer <= inner)
            {
                continue;
            }

            halfAngleRad = deg * 0.5f * DegToRad;
            innerRatio = inner / (float)outer;
            return true;
        }

        return false;
    }

    private static bool TryParseAngle(Regex regex, string path, int minDeg, int maxDeg, out float halfAngleRad)
    {
        halfAngleRad = 0f;

        for (var m = regex.Match(path); m.Success; m = m.NextMatch())
        {
            if (!int.TryParse(m.Groups[1].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var deg)
                || deg < minDeg
                || deg > maxDeg)
            {
                continue;
            }

            halfAngleRad = deg * 0.5f * DegToRad;
            return true;
        }

        return false;
    }

    private static bool TryParseDonutRatio(Regex regex, string path, out float innerRatio, int minOuter = 2, int minInner = 1)
    {
        innerRatio = 0f;

        for (var m = regex.Match(path); m.Success; m = m.NextMatch())
        {
            if (!int.TryParse(m.Groups[1].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var outer)
                || !int.TryParse(m.Groups[2].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var inner)
                || outer < minOuter
                || inner < minInner
                || outer <= inner)
            {
                continue;
            }

            innerRatio = inner / (float)outer;
            return true;
        }

        return false;
    }
}
