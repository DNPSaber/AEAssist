using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.ACR.Common;

/// <summary>按当前穿插容量和生效余量判断两段减伤能否在命中前完成。</summary>
public static class MitigationTiming
{
    /// <summary>未收录技能时的默认生效延迟（毫秒）。</summary>
    public const long DefaultApplicationMs = 650;

    /// <summary>查询技能的生效延迟（毫秒）；未收录于 <see cref="ActionApplicationDelayCatalog"/> 时回退为 <paramref name="fallbackMs"/>。</summary>
    public static long GetApplicationDelayMs(uint actionId, long fallbackMs = DefaultApplicationMs) =>
        ActionApplicationDelayCatalog.TryGetApplicationDelaySec(actionId, out var delaySec)
            ? (long)MathF.Round(delaySec * 1_000f)
            : fallbackMs;

    /// <summary>按默认 650ms 生效延迟判断两段减伤能否在命中前完成。</summary>
    public static bool CanFollowUp(in ExecutionWindow window, long remainingMs) =>
        CanFollowUpWithDelayMs(in window, remainingMs, DefaultApplicationMs);

    /// <summary>按指定动作在 <see cref="ActionApplicationDelayCatalog"/> 中的真实生效延迟（未收录回退 650ms）判断两段减伤能否在命中前完成。</summary>
    public static bool CanFollowUp(in ExecutionWindow window, long remainingMs, uint actionId) =>
        CanFollowUpWithDelayMs(in window, remainingMs, GetApplicationDelayMs(actionId));

    private static bool CanFollowUpWithDelayMs(in ExecutionWindow window, long remainingMs, long applicationMs)
    {
        const long minimumLeadMs = 1_600;
        var nextSlot = (window.WeaveLockBudgetMs ?? 600) + (window.EstimatedLatencyMs ?? 0) + (window.SafetyMarginMs ?? 0);
        var earliest = window.RemainingWeaveCapacity >= 2 ? nextSlot : Math.Max(nextSlot, window.GcdRemainingMs ?? 0);
        return remainingMs >= Math.Max(minimumLeadMs, earliest + applicationMs);
    }
}
