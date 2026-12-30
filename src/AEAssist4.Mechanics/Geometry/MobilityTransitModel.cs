namespace AEAssist4.Mechanics;

/// <summary>
/// 统一离散位移穿越时长模型：规划（<see cref="MobilityEdgePlanner"/>）、执行前复核（<c>MobilityFsmSystem</c>）
/// 与最终线段安全校验（<c>WorldHintsAndEdgeLogSystem</c>）共用同一套速度与上下界常数。
/// </summary>
public static class MobilityTransitModel
{
    /// <summary>瞬移（Blink）默认穿越耗时（秒）。</summary>
    public const float BlinkDurationSec = 0.08f;

    /// <summary>直线滑步（SlideDash）默认位移速度（yalms/s）。</summary>
    public const float SlideDashSpeedYps = 28.0f;

    /// <summary>直线滑步最短穿越耗时（秒）。</summary>
    public const float MinSlideDashDurationSec = 0.08f;

    /// <summary>直线滑步最长穿越耗时（秒）。</summary>
    public const float MaxSlideDashDurationSec = 0.65f;

    /// <summary>计算直线滑步的穿越耗时（秒）。</summary>
    public static float ComputeSlideDashDurationSec(float distanceYalms)
    {
        if (!float.IsFinite(distanceYalms) || distanceYalms <= 0f)
            return MinSlideDashDurationSec;
        return Math.Clamp(distanceYalms / SlideDashSpeedYps, MinSlideDashDurationSec, MaxSlideDashDurationSec);
    }

    /// <summary>按运动学类别计算离散位移的穿越耗时（秒）。</summary>
    public static float ComputeTransitDurationSec(float distanceYalms, bool isBlink) =>
        isBlink ? BlinkDurationSec : ComputeSlideDashDurationSec(distanceYalms);

    /// <summary>计算直线滑步线段离散采样步数（与连续几何相交检查配套，用于动态危险与单调逃生校验）。</summary>
    public static int ComputeSegmentSampleSteps(float distanceYalms) =>
        Math.Clamp((int)MathF.Ceiling(distanceYalms / 0.35f), 2, 128);
}
