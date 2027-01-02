namespace AEAssist4.Mechanics;

/// <summary>零堆分配活跃咏唱槽位值类型。</summary>
public struct ActiveCastSlot<TPayload> where TPayload : struct
{
    /// <summary>施法者实体 ID。</summary>
    public ulong CasterId;
    /// <summary>动作 ID。</summary>
    public uint ActionId;
    /// <summary>开始时刻（秒）。</summary>
    public float StartSec;
    /// <summary>结束时刻（秒）。</summary>
    public float EndSec;
    /// <summary>调用方自定义值类型载荷。</summary>
    public TPayload Payload;
}

/// <summary>
/// 预分配定容活跃咏唱缓冲（构造后零堆分配）：支持保序移除（FIFO 队列）与 O(1) 交换尾移除。
/// </summary>
public sealed class ActiveCastBuffer<TPayload> where TPayload : struct
{
    private readonly ActiveCastSlot<TPayload>[] _slots;
    private int _count;

    /// <summary>构造指定容量的活跃咏唱缓冲。</summary>
    public ActiveCastBuffer(int capacity)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");
        _slots = new ActiveCastSlot<TPayload>[capacity];
    }

    /// <summary>当前活跃槽位数量。</summary>
    public int Count => _count;

    /// <summary>预分配最大容量。</summary>
    public int Capacity => _slots.Length;

    /// <summary>按索引借用活跃槽位引用（零拷贝）。</summary>
    public ref ActiveCastSlot<TPayload> this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_count)
                throw new ArgumentOutOfRangeException(nameof(index));
            return ref _slots[index];
        }
    }

    /// <summary>尝试追加一个活跃咏唱槽位；已满时返回 false。</summary>
    public bool TryAdd(in ActiveCastSlot<TPayload> slot)
    {
        if (_count >= _slots.Length)
            return false;
        _slots[_count++] = slot;
        return true;
    }

    /// <summary>按施法者与动作 ID 查找首个匹配槽位索引。</summary>
    public bool TryFind(ulong casterId, uint actionId, out int index)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_slots[i].CasterId == casterId && _slots[i].ActionId == actionId)
            {
                index = i;
                return true;
            }
        }
        index = -1;
        return false;
    }

    /// <summary>按施法者查找首个匹配槽位索引。</summary>
    public bool TryFindByCaster(ulong casterId, out int index)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_slots[i].CasterId == casterId)
            {
                index = i;
                return true;
            }
        }
        index = -1;
        return false;
    }

    /// <summary>保序移除指定索引槽位（用于 FIFO 延迟队列）。</summary>
    public void RemoveAtPreserveOrder(int index)
    {
        if ((uint)index >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var remaining = _count - index - 1;
        if (remaining > 0)
            Array.Copy(_slots, index + 1, _slots, index, remaining);
        _slots[--_count] = default;
    }

    /// <summary>O(1) 交换尾部移除指定索引槽位（不保留顺序）。</summary>
    public void RemoveAtSwapBack(int index)
    {
        if ((uint)index >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var last = --_count;
        if (index != last)
            _slots[index] = _slots[last];
        _slots[last] = default;
    }

    /// <summary>移除指定施法者与动作 ID 的所有匹配槽位，返回移除数量。</summary>
    public int RemoveByCasterAndAction(ulong casterId, uint actionId, bool preserveOrder = true)
    {
        var removed = 0;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_slots[i].CasterId == casterId && _slots[i].ActionId == actionId)
            {
                if (preserveOrder)
                    RemoveAtPreserveOrder(i);
                else
                    RemoveAtSwapBack(i);
                removed++;
            }
        }
        return removed;
    }

    /// <summary>移除所有 <c>nowSec &gt; EndSec + graceSec</c> 的过期槽位，返回移除数量。</summary>
    public int PruneExpired(float nowSec, float graceSec = 0f, bool preserveOrder = true)
    {
        var removed = 0;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (nowSec > _slots[i].EndSec + graceSec)
            {
                if (preserveOrder)
                    RemoveAtPreserveOrder(i);
                else
                    RemoveAtSwapBack(i);
                removed++;
            }
        }
        return removed;
    }

    /// <summary>清空所有活跃槽位。</summary>
    public void Clear()
    {
        if (_count > 0)
        {
            Array.Clear(_slots, 0, _count);
            _count = 0;
        }
    }
}
