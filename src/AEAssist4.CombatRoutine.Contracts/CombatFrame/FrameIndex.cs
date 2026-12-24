using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 动作状态索引（catalog key → <see cref="CombatFrame.ActionStates"/> 槽位）；
/// 装载 catalog 时构建并跨帧复用，查询时核对传入数组；<see cref="Buckets"/> 为空时回退线性扫描。
/// </summary>
public readonly record struct ActionStateIndex(
    // 开放寻址桶表：值 = 槽位 + 1，0 表示空桶。长度恒为 2 的幂。
    ReadOnlyMemory<int> Buckets,
    // 桶表长度减一，用来把哈希折回桶的范围。
    int Mask)
{
    /// <summary>这一帧没有索引，调用方回退线扫。</summary>
    public bool IsEmpty => Buckets.IsEmpty;

    /// <summary>该容量下的桶表长度：取 2 倍容量的下一个 2 的幂，保证装载因子不超过 0.5。</summary>
    internal static int TableSize(int capacity) => FrameIndexMath.ComputeTableSize(capacity);

    /// <summary>宿主建表：清空桶表后按槽位顺序写入。key 由 catalog 保证唯一，所以不需要处理同键链。</summary>
    internal static ActionStateIndex Build(Memory<int> buckets, ReadOnlySpan<string> keys)
    {
        var table = buckets.Span;
        table.Clear();
        var mask = table.Length - 1;
        for (var slot = 0; slot < keys.Length; slot++)
        {
            var probeStart = Hash(keys[slot]) & mask;
            for (var probe = 0; probe <= mask; probe++)
            {
                var at = (probeStart + probe) & mask;
                if (table[at] != 0)
                    continue;
                table[at] = slot + 1;
                break;
            }
        }
        return new(buckets, mask);
    }

    /// <summary>查询槽位；未命中返回 -1。探测以"撞到空桶"为终止，外加显式上界兜底。</summary>
    public int IndexOf(ReadOnlySpan<ActionStateSnapshot> states, ActionCatalogKey key)
    {
        if (Buckets.IsEmpty)
            return -1;

        var table = Buckets.Span;
        var mask = Mask;
        if (!FrameIndexMath.IsValidMask(table.Length, mask))
            return -1;
        var probeStart = Hash(key.Value) & mask;
        for (var probe = 0; probe <= mask; probe++)
        {
            var at = (probeStart + probe) & mask;
            var entry = table[at];
            if (entry == 0)
                return -1;
            var slot = entry - 1;
            if ((uint)slot < (uint)states.Length && states[slot].ActionKey == key)
                return slot;
        }
        return -1;
    }

    // key 的哈希。string 的哈希在同一个进程内稳定，而表建好和查询都在同一个进程里，够用。
    private static int Hash(string? value) => value is null ? 0 : value.GetHashCode();
}

/// <summary>
/// 状态索引（<c>(目标 ObjectId, StatusId)</c> → <see cref="CombatFrame.Statuses"/> 槽位），每帧重建；
/// 同键多条记录以链表串联，<see cref="First"/> 返回槽位最小项，<see cref="Buckets"/> 为空时回退线扫。
/// </summary>
public readonly record struct StatusIndex(
    // 开放寻址桶表：值 = 同键链的首个槽位 + 1，0 表示空桶。长度恒为 2 的幂。
    ReadOnlyMemory<int> Buckets,
    // 同键链，与 Statuses 同槽位对齐：下一条的槽位，-1 表示链尾。
    ReadOnlyMemory<int> NextOfSameKey,
    // 桶表长度减一。
    int Mask)
{
    /// <summary>这一帧没有索引，调用方回退线扫。</summary>
    public bool IsEmpty => Buckets.IsEmpty;

    /// <summary>该容量下的桶表长度：取 2 倍容量的下一个 2 的幂，保证装载因子不超过 0.5。</summary>
    internal static int TableSize(int capacity) => FrameIndexMath.ComputeTableSize(capacity);

    /// <summary>宿主每帧 O(N) 建表：倒序插头使链序与槽位递增顺序一致，保证 <see cref="First"/> 命中首条。</summary>
    internal static StatusIndex Build(Memory<int> buckets, Memory<int> nextOfSameKey, ReadOnlySpan<StatusSnapshot> statuses)
    {
        var table = buckets.Span;
        table.Clear();
        var mask = table.Length - 1;
        var next = nextOfSameKey.Span;
        for (var slot = statuses.Length - 1; slot >= 0; slot--)
        {
            next[slot] = -1;
            var status = statuses[slot];
            var probeStart = Hash(status.TargetObjectId, status.StatusId) & mask;
            for (var probe = 0; probe <= mask; probe++)
            {
                var at = (probeStart + probe) & mask;
                var entry = table[at];
                if (entry == 0)
                {
                    table[at] = slot + 1;
                    break;
                }
                if (SameKey(statuses[entry - 1], status))
                {
                    next[slot] = entry - 1;
                    table[at] = slot + 1;
                    break;
                }
            }
        }
        return new(buckets, nextOfSameKey, mask);
    }

    /// <summary>首个匹配槽位（槽位最小的那条）；未命中返回 -1。</summary>
    public int First(ReadOnlySpan<StatusSnapshot> statuses, ulong targetObjectId, uint statusId)
    {
        if (Buckets.IsEmpty)
            return -1;

        var table = Buckets.Span;
        var mask = Mask;
        if (!FrameIndexMath.IsValidMask(table.Length, mask))
            return -1;
        var probeStart = Hash(targetObjectId, statusId) & mask;
        for (var probe = 0; probe <= mask; probe++)
        {
            var at = (probeStart + probe) & mask;
            var entry = table[at];
            if (entry == 0)
                return -1;
            var slot = entry - 1;
            if ((uint)slot >= (uint)statuses.Length)
                return -1;
            // 链首就是链上槽位最小的那条；它若不是要找的键，说明这个桶被别的键占着，继续往下探测。
            var head = statuses[slot];
            if (head.TargetObjectId == targetObjectId && head.StatusId == statusId)
                return slot;
        }
        return -1;
    }

    /// <summary>同键链的下一条槽位；-1 表示链尾或槽位无效。</summary>
    public int Next(int slot) =>
        (uint)slot < (uint)NextOfSameKey.Length ? NextOfSameKey.Span[slot] : -1;

    private static bool SameKey(in StatusSnapshot a, in StatusSnapshot b) =>
        a.TargetObjectId == b.TargetObjectId && a.StatusId == b.StatusId;

    // 两个分量混成一个 int。乘的是 64 位奇常量，取高 32 位，低位桶用得到。
    private static int Hash(ulong targetObjectId, uint statusId)
    {
        var mixed = (targetObjectId ^ ((ulong)statusId << 32)) * 0x9E3779B97F4A7C15UL;
        return (int)(mixed >> 32);
    }
}

/// <summary>
/// 实体索引（<c>ObjectId</c> → <see cref="CombatFrame.Entities"/> 槽位），每帧原址零分配重建；<see cref="Buckets"/> 为空时回退线扫。
/// </summary>
public readonly record struct EntityIndex(
    // 开放寻址桶表：值 = 槽位 + 1，0 表示空桶。长度恒为 2 的幂。
    ReadOnlyMemory<int> Buckets,
    // 桶表长度减一。
    int Mask)
{
    /// <summary>这一帧没有索引，调用方回退线扫。</summary>
    public bool IsEmpty => Buckets.IsEmpty;

    /// <summary>该容量下的桶表长度：取 2 倍容量的下一个 2 的幂，保证装载因子不超过 0.5。</summary>
    internal static int TableSize(int capacity) => FrameIndexMath.ComputeTableSize(capacity);

    /// <summary>宿主每帧原址建表：按槽位顺序写入，ObjectId 为 0 的无效条目跳过；同键保留首个槽位，与线扫语义一致。</summary>
    internal static EntityIndex Build(Memory<int> buckets, ReadOnlySpan<EntitySnapshot> entities)
    {
        var table = buckets.Span;
        table.Clear();
        var mask = table.Length - 1;
        for (var slot = 0; slot < entities.Length; slot++)
        {
            var objectId = entities[slot].ObjectId;
            if (objectId == 0)
                continue;
            var probeStart = Hash(objectId) & mask;
            for (var probe = 0; probe <= mask; probe++)
            {
                var at = (probeStart + probe) & mask;
                var entry = table[at];
                if (entry == 0)
                {
                    table[at] = slot + 1;
                    break;
                }
                if (entities[entry - 1].ObjectId == objectId)
                    break;
            }
        }
        return new(buckets, mask);
    }

    /// <summary>查询实体槽位；未命中返回 -1。</summary>
    public int IndexOf(ReadOnlySpan<EntitySnapshot> entities, ulong objectId)
    {
        if (Buckets.IsEmpty || objectId == 0)
            return -1;

        var table = Buckets.Span;
        var mask = Mask;
        if (!FrameIndexMath.IsValidMask(table.Length, mask))
            return -1;
        var probeStart = Hash(objectId) & mask;
        for (var probe = 0; probe <= mask; probe++)
        {
            var at = (probeStart + probe) & mask;
            var entry = table[at];
            if (entry == 0)
                return -1;
            var slot = entry - 1;
            if ((uint)slot < (uint)entities.Length && entities[slot].ObjectId == objectId)
                return slot;
        }
        return -1;
    }

    private static int Hash(ulong objectId) => (int)((objectId * 0x9E3779B97F4A7C15UL) >> 32);
}

internal static class FrameIndexMath
{
    private const int MaxCapacity = 1 << 29;

    internal static int ComputeTableSize(int capacity)
    {
        if (capacity > MaxCapacity)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Index capacity exceeds maximum supported size.");
        var needed = capacity <= 0 ? 8u : Math.Max(8u, (uint)capacity * 2u);
        return (int)BitOperations.RoundUpToPowerOf2(needed);
    }

    internal static bool IsValidMask(int tableLength, int mask)
        => mask >= 0 && mask < tableLength && (mask & (mask + 1)) == 0;
}
