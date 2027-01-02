using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>职业循环共用的状态查询：同键多条时遍历索引链避免被其他来源或旧条目遮蔽（零堆分配）。</summary>
public static class StatusQuery
{
    /// <summary>玩家自身指定状态的最大剩余毫秒数；无有效条目、无倒计时或剩余不为正时返回 0。</summary>
    public static long RemainingMs(ICombatFrame frame, uint statusId) =>
        RemainingMs(frame, frame.Player.ObjectId, statusId);

    /// <summary>指定目标身上指定状态的最大剩余毫秒数；无有效条目、无倒计时或剩余不为正时返回 0。</summary>
    public static long RemainingMs(ICombatFrame frame, ulong targetObjectId, uint statusId)
    {
        if (targetObjectId == 0 || statusId == 0)
            return 0;

        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            var max = 0L;
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (status.TargetObjectId == targetObjectId
                    && status.StatusId == statusId
                    && FrameQuery.IsStatusActive(in status)
                    && status.RemainingMs is { } remaining
                    && remaining > max)
                {
                    max = remaining;
                }
            }

            return max;
        }

        if (!frame.StatusIndex.IsEmpty)
            return 0;

        // 手工构造的帧没有索引时与 FrameQuery 的查询保持一致，退化为线扫。
        var fallback = 0L;
        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && FrameQuery.IsStatusActive(in status)
                && status.RemainingMs is { } remaining
                && remaining > fallback)
            {
                fallback = remaining;
            }
        }

        return fallback;
    }

    /// <summary>检查目标身上是否存在有效状态，包括剩余时间为 0 或未知的常驻状态。</summary>
    public static bool HasAnyStatus(ICombatFrame frame, ulong targetObjectId, uint statusId) =>
        FrameQuery.HasStatus(frame, targetObjectId, statusId);

    /// <summary>检查指定目标身上是否存在任意一条激活中的指定状态，且其剩余时间大于 <paramref name="afterMs"/>（无倒计时条目视为永久有效）。</summary>
    public static bool HasActiveStatus(ICombatFrame frame, ulong targetObjectId, uint statusId, long afterMs = 0)
    {
        if (targetObjectId == 0 || statusId == 0)
            return false;

        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (status.TargetObjectId == targetObjectId
                    && status.StatusId == statusId
                    && FrameQuery.IsStatusActive(in status)
                    && (status.IsPermanent || status.RemainingMs is null || status.RemainingMs.Value > afterMs))
                {
                    return true;
                }
            }

            return false;
        }

        if (!frame.StatusIndex.IsEmpty)
            return false;

        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && FrameQuery.IsStatusActive(in status)
                && (status.IsPermanent || status.RemainingMs is null || status.RemainingMs.Value > afterMs))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>检查指定目标身上是否存在任意一条激活中的指定状态，并输出最大有效剩余毫秒数（永久状态输出 <see cref="long.MaxValue"/>）。</summary>
    public static bool HasActiveStatus(ICombatFrame frame, ulong targetObjectId, uint statusId, out long maxRemainingMs)
    {
        maxRemainingMs = 0;
        if (targetObjectId == 0 || statusId == 0)
            return false;

        var found = false;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (status.TargetObjectId == targetObjectId
                    && status.StatusId == statusId
                    && FrameQuery.IsStatusActive(in status))
                {
                    found = true;
                    var rem = status.IsPermanent || status.RemainingMs is null ? long.MaxValue : status.RemainingMs.Value;
                    if (rem > maxRemainingMs)
                        maxRemainingMs = rem;
                }
            }

            return found;
        }

        if (!frame.StatusIndex.IsEmpty)
            return false;

        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && FrameQuery.IsStatusActive(in status))
            {
                found = true;
                var rem = status.IsPermanent || status.RemainingMs is null ? long.MaxValue : status.RemainingMs.Value;
                if (rem > maxRemainingMs)
                    maxRemainingMs = rem;
            }
        }

        return found;
    }

    /// <summary>获取指定目标身上指定状态的激活条目（同键多条时优先剩余时间最长者；永久状态输出 <see cref="long.MaxValue"/>），同时返回层数（缺失时按 1 计）与最大剩余毫秒数。</summary>
    public static bool TryGetActive(ICombatFrame frame, ulong targetObjectId, uint statusId, out int stacks, out long remainingMs, int defaultStacks = 1)
    {
        stacks = 0;
        remainingMs = 0;
        if (targetObjectId == 0 || statusId == 0)
            return false;

        var found = false;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (status.TargetObjectId == targetObjectId
                    && status.StatusId == statusId
                    && FrameQuery.IsStatusActive(in status))
                {
                    var rem = status.IsPermanent || status.RemainingMs is null ? long.MaxValue : status.RemainingMs.Value;
                    var s = status.Stacks ?? defaultStacks;
                    if (!found || rem > remainingMs || (rem == remainingMs && s > stacks))
                    {
                        found = true;
                        remainingMs = rem;
                        stacks = s;
                    }
                }
            }

            return found;
        }

        if (!frame.StatusIndex.IsEmpty)
            return false;

        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && FrameQuery.IsStatusActive(in status))
            {
                var rem = status.IsPermanent || status.RemainingMs is null ? long.MaxValue : status.RemainingMs.Value;
                var s = status.Stacks ?? defaultStacks;
                if (!found || rem > remainingMs || (rem == remainingMs && s > stacks))
                {
                    found = true;
                    remainingMs = rem;
                    stacks = s;
                }
            }
        }

        return found;
    }

    /// <summary>获取指定目标身上由本地玩家施加（或来源缺省/哨兵）的指定状态的最大层数。</summary>
    public static int OwnedStacks(ICombatFrame frame, ulong targetObjectId, uint statusId)
    {
        var player = frame.Player.ObjectId;
        if (targetObjectId == 0 || statusId == 0)
            return 0;

        var max = 0;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (status.TargetObjectId == targetObjectId
                    && status.StatusId == statusId
                    && IsOwnedByPlayer(in status, player)
                    && FrameQuery.IsStatusActive(in status)
                    && status.Stacks is { } stacks
                    && stacks > max)
                {
                    max = stacks;
                }
            }

            return max;
        }

        if (!frame.StatusIndex.IsEmpty)
            return 0;

        foreach (ref readonly var status in statuses)
        {
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && IsOwnedByPlayer(in status, player)
                && FrameQuery.IsStatusActive(in status)
                && status.Stacks is { } stacks
                && stacks > max)
            {
                max = stacks;
            }
        }

        return max;
    }

    private static bool IsOwnedByPlayer(in StatusSnapshot status, ulong playerObjectId) =>
        status.SourceObjectId is null or 0 or 0xE0000000u
        || (playerObjectId != 0 && status.SourceObjectId == playerObjectId);
}
