using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 待生效动作与状态落地宽限期查询：统一处理“动作已提交/冷却刚起转，但服务端状态或量谱尚未回包”的过渡判定（零堆分配）。
/// </summary>
public static class PendingEffectQuery
{
    /// <summary>
    /// 判断触发动作在宽限期内是否仍处于“已激活待落地”状态：窗口内存在活跃的触发提交记录，
    /// 且在该记录之后尚未打出任何用于消费或结束该过渡状态的后续实际动作 ID。
    /// </summary>
    public static bool IsTransitionPending(
        ICombatFrame frame,
        ActionCatalogKey triggerKey,
        long graceMs,
        ReadOnlySpan<uint> followUpActualIds = default)
    {
        if (graceMs < 0)
            return false;

        if (followUpActualIds.IsEmpty)
            return FrameQuery.HasRecentActiveAction(in frame, triggerKey, graceMs);

        var keys = MemoryMarshal.CreateReadOnlySpan(ref triggerKey, 1);
        return FrameQuery.TryFindLatestActiveAction(in frame, keys, graceMs, out var entry)
            && !FrameQuery.HasActiveActionSince(in frame, entry.Sequence, followUpActualIds);
    }

    /// <summary>
    /// 判断一组触发动作中最新的一笔活跃提交在宽限期内是否仍处于“待落地”状态，
    /// 且在其序号之后尚未打出任何后续消费动作 ID。
    /// </summary>
    public static bool IsTransitionPending(
        ICombatFrame frame,
        ReadOnlySpan<ActionCatalogKey> triggerKeys,
        long graceMs,
        ReadOnlySpan<uint> followUpActualIds = default)
    {
        if (graceMs < 0 || triggerKeys.IsEmpty)
            return false;

        if (!FrameQuery.TryFindLatestActiveAction(in frame, triggerKeys, graceMs, out var entry))
            return false;

        return followUpActualIds.IsEmpty
            || !FrameQuery.HasActiveActionSince(in frame, entry.Sequence, followUpActualIds);
    }

    /// <summary>
    /// 仅限显式选择用于单充能且无共享复唱组歧义的动作：通过冷却刚起转判断状态是否仍在落地途中（用于手动施法或历史截断兜底）。
    /// 多充能技能与存在歧义的共享复唱组技能禁止使用本方法。
    /// </summary>
    public static bool IsSingleChargeCooldownRecentlyStarted(
        ICombatFrame frame,
        ActionCatalogKey key,
        long graceMs,
        ReadOnlySpan<uint> expectedResolvedIds = default)
    {
        if (graceMs < 0)
            return false;

        if (FrameQuery.Action(frame, key) is not
            {
                CooldownDurationMs: > 0 and var durationMs,
                CooldownRemainingMs: > 0 and var remainingMs,
                MaximumCharges: null or <= 1
            } state)
        {
            return false;
        }

        if (!expectedResolvedIds.IsEmpty
            && (state.ResolvedId is not { } resolved || !expectedResolvedIds.Contains(resolved)))
        {
            return false;
        }

        var elapsedMs = durationMs - remainingMs;
        return elapsedMs >= 0 && elapsedMs <= graceMs;
    }

    /// <summary>
    /// 检查指定动作（可选匹配目标 ObjectId）是否处于近期提交/确认防抖窗内，
    /// 适用于 2–3 层充能自身增益、召唤兽延迟技能及按目标区分的队友减伤/单奶。
    /// </summary>
    public static bool IsActionOnDebounce(
        ICombatFrame frame,
        ActionCatalogKey key,
        long debounceMs,
        ulong? targetObjectId = null) =>
        debounceMs >= 0 && FrameQuery.HasRecentActiveAction(in frame, key, debounceMs, targetObjectId);
}
