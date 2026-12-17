using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 爆发药统一防重交、防卡 GCD 织入窗口与终战/停手门控原语（零堆分配）。
/// 按国服 7.58 FFLogs Enc 102 实测校准为 800ms 动画锁窗。
/// </summary>
public static class BurstPotionGuard
{
    /// <summary>4 级宝药实测动画锁窗（毫秒）。</summary>
    public const long AnimationLockMs = 800;

    /// <summary>提交后等待「强化药」状态落地的防重交保护时长（毫秒）。</summary>
    public const long HoldMs = 2_000;

    /// <summary>默认允许喝药所需的最小剩余战斗/停手时间（毫秒）。</summary>
    public const long DefaultMinRemainingMs = 15_000;

    /// <summary>「强化药」状态 ID。</summary>
    public const uint MedicatedStatusId = 49u;

    /// <summary>判断当前 GCD 剩余织入时间是否足以容纳爆发药（避免延迟下一发 GCD）。</summary>
    public static bool HasWeaveRoom(in ExecutionWindow window)
    {
        if (window.GcdRemainingMs is not (> 0 and var gcdLeft))
            return true;

        var requiredMs = AnimationLockMs
            + Math.Max(0L, window.EstimatedLatencyMs ?? 0)
            + Math.Max(0L, window.SafetyMarginMs ?? 0);
        return gcdLeft >= requiredMs;
    }

    /// <summary>统一判定当前帧是否可安全且无冗余地使用爆发药。</summary>
    public static bool CanUse(
        ICombatFrame frame,
        ActionCatalogKey potionKey,
        long fightRemainingMs,
        long downtimeInMs,
        bool targetAllowed = true,
        long minRemainingMs = DefaultMinRemainingMs) =>
        !frame.BurstDisabled
        && targetAllowed
        && fightRemainingMs > minRemainingMs
        && downtimeInMs > minRemainingMs
        && HasWeaveRoom(frame.ExecutionWindow)
        && (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, MedicatedStatusId) ?? 0) <= 0
        && !FrameQuery.RecentlyUsedAction(frame, potionKey, HoldMs)
        && FrameQuery.ActionReady(frame, potionKey);

    /// <summary>带首领/训练假人目标判定的统一爆发药可用性检查（非空实体版）。</summary>
    public static bool CanUse(
        ICombatFrame frame,
        ActionCatalogKey potionKey,
        in EntitySnapshot target,
        long fightRemainingMs,
        long downtimeInMs,
        long minRemainingMs = DefaultMinRemainingMs) =>
        CanUse(
            frame,
            potionKey,
            fightRemainingMs,
            downtimeInMs,
            TargetQuery.IsBossOrHighEndTarget(frame, in target),
            minRemainingMs);

    /// <summary>带首领/训练假人目标判定的统一爆发药可用性检查（可空目标版）。</summary>
    public static bool CanUse(
        ICombatFrame frame,
        ActionCatalogKey potionKey,
        EntitySnapshot? target,
        long fightRemainingMs,
        long downtimeInMs,
        long minRemainingMs = DefaultMinRemainingMs) =>
        CanUse(
            frame,
            potionKey,
            fightRemainingMs,
            downtimeInMs,
            TargetQuery.IsBossOrHighEndTarget(frame, target),
            minRemainingMs);
}
