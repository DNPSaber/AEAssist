using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 读条安全门控与断条移动压力防抖原语（零堆分配）：
/// 统一封装 <see cref="WorldHints.MaxCastTimeMs"/> 读条时长比较及断条后移动压力防抖，避免短读条在移动机制期间连环复读被打断。
/// </summary>
public static class HardcastGuard
{
    /// <summary>默认移动压力前瞻窗口（毫秒）。</summary>
    public const long DefaultMovePressureWindowMs = 1_800;

    /// <summary>默认断条防抖宽限期（毫秒）。</summary>
    public const long DefaultCastCancelGraceMs = 450;

    /// <summary>默认无条件断条防重入冷却（毫秒，覆盖静止/热病/凝视等非移动压力强制断条）。</summary>
    public const long DefaultUnconditionalCancelGraceMs = 250;

    /// <summary>
    /// 判断当前帧是否禁止发起指定读条时长（毫秒）的普通读条：
    /// 除 <see cref="FrameQuery.CannotHardcast"/> 外，进一步校验 <see cref="WorldHints.MaxCastTimeMs"/> 是否足以完成该读条。
    /// </summary>
    public static bool CannotHardcast(ICombatFrame frame, long castTimeMs) =>
        FrameQuery.CannotHardcast(frame)
        || (castTimeMs > 0
            && frame.WorldHints.IsAvailable
            && frame.WorldHints.MaxCastTimeMs is >= 0 and var maxCastMs
            && maxCastMs < castTimeMs);

    /// <summary>
    /// 判断当前帧在世界提示中是否存在迫近移动压力（脚下不安全、当前点安全驻留不足，或移动计划首段即将启动）。
    /// </summary>
    public static bool HasActiveMovePressure(ICombatFrame frame, long windowMs = DefaultMovePressureWindowMs) =>
        frame.WorldHints.IsAvailable
        && (frame.WorldHints.IsPositionSafe == false
            || (frame.WorldHints.CasterMobility.ExpectedSafeDwellAtCurrentMs is > 0 and var dwellMs && dwellMs < windowMs)
            || (frame.WorldHints.MovementPlan is { IsAvailable: true, SegmentCount: > 0 } plan
                && plan.GetSegment(0) is { StartEarliestMs: var earliestMs, DeadlineMs: > 0, DistanceYalms: > 0.5f }
                && earliestMs <= windowMs));

    /// <summary>判断最近 <paramref name="graceMs"/> 毫秒内是否刚发生读条中断。</summary>
    public static bool WasCastCancelledRecently(
        ICombatFrame frame,
        long lastCastCancelledAtMs,
        long graceMs = DefaultCastCancelGraceMs) =>
        graceMs >= 0
        && lastCastCancelledAtMs != long.MinValue
        && frame.Header.SampledAtMs >= lastCastCancelledAtMs
        && frame.Header.SampledAtMs - lastCastCancelledAtMs <= graceMs;

    /// <summary>
    /// 综合判定当前帧是否禁止发起指定读条时长的普通读条（含近期断条无条件短冷却、特殊禁止模式防重入及活跃移动压力防抖）。
    /// </summary>
    public static bool CannotHardcast(
        ICombatFrame frame,
        long castTimeMs,
        long lastCastCancelledAtMs,
        long cancelGraceMs = DefaultCastCancelGraceMs,
        long movePressureWindowMs = DefaultMovePressureWindowMs)
    {
        if (CannotHardcast(frame, castTimeMs))
            return true;

        if (!WasCastCancelledRecently(frame, lastCastCancelledAtMs, cancelGraceMs)
            || !frame.WorldHints.IsAvailable)
        {
            return false;
        }

        if (HasActiveMovePressure(frame, movePressureWindowMs)
            || frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.None)
        {
            return true;
        }

        var unconditionalGraceMs = Math.Min(cancelGraceMs, DefaultUnconditionalCancelGraceMs);
        return WasCastCancelledRecently(frame, lastCastCancelledAtMs, unconditionalGraceMs);
    }
}
