using System.Numerics;

namespace AEAssist4.ImGuiEx.Effects;

/// <summary>
/// 开关翻转追踪表：按控件 ID 记住上一帧看到的开关值与最近一次翻转的时刻，供翻转动效读取。
/// 固定容量、零堆分配；只在连续两帧都画出来的控件上认定"翻转"，隐藏期间的变化不补放动效。
/// 容量为 2 的幂时使用开放寻址哈希探测，否则使用线性扫描保证小容量测试下的精确 LRU 淘汰。
/// </summary>
public sealed class ToggleFxTracker
{
    /// <summary>表示"从未翻转过"的时刻哨兵值。</summary>
    public const double NeverChanged = double.NegativeInfinity;

    private const int OpenAddressThreshold = 16;
    private const int ProbeLimit = 16;

    private readonly Entry[] _entries;
    private readonly int _mask;
    private readonly bool _useHash;

    /// <summary>创建追踪表；<paramref name="capacity"/> 为同时追踪的控件上限，满了之后淘汰最久没画的那一项。</summary>
    public ToggleFxTracker(int capacity = 256)
    {
        var size = Math.Max(1, capacity);
        _entries = new Entry[size];
        _useHash = size >= OpenAddressThreshold && BitOperations.IsPow2(size);
        _mask = size - 1;
    }

    /// <summary>
    /// 记录本帧看到的开关值，返回最近一次翻转的时刻（秒）；从未翻转返回 <see cref="NeverChanged"/>。
    /// </summary>
    /// <param name="id">控件 ID（同一窗口内稳定）。</param>
    /// <param name="isOn">本帧的开关值。</param>
    /// <param name="nowSeconds">本帧时刻（秒）。</param>
    /// <param name="frame">本帧帧号（单调递增）。</param>
    public double Observe(uint id, bool isOn, double nowSeconds, int frame)
        => _useHash ? ObserveHashed(id, isOn, nowSeconds, frame) : ObserveLinear(id, isOn, nowSeconds, frame);

    private double ObserveHashed(uint id, bool isOn, double nowSeconds, int frame)
    {
        var start = (int)(Mix(id) & (uint)_mask);
        var free = -1;
        var oldest = start;
        var oldestAge = (uint)(frame - _entries[start].LastSeenFrame);

        for (var probe = 0; probe < ProbeLimit; probe++)
        {
            var idx = (start + probe) & _mask;
            ref var entry = ref _entries[idx];
            if (!entry.Used)
            {
                if (free < 0)
                    free = idx;
                continue;
            }

            if (entry.Id == id)
                return UpdateMatch(ref entry, isOn, nowSeconds, frame);

            var age = (uint)(frame - entry.LastSeenFrame);
            if (age > oldestAge)
            {
                oldest = idx;
                oldestAge = age;
            }
        }

        ref var slot = ref _entries[free >= 0 ? free : oldest];
        slot.Used = true;
        slot.Id = id;
        slot.IsOn = isOn;
        slot.ChangedAt = NeverChanged;
        slot.LastSeenFrame = frame;
        return NeverChanged;
    }

    private double ObserveLinear(uint id, bool isOn, double nowSeconds, int frame)
    {
        var free = -1;
        var oldest = 0;
        var oldestAge = 0u;
        var hasOldest = false;

        for (var i = 0; i < _entries.Length; i++)
        {
            ref var entry = ref _entries[i];
            if (!entry.Used)
            {
                if (free < 0)
                    free = i;
                continue;
            }

            if (entry.Id == id)
                return UpdateMatch(ref entry, isOn, nowSeconds, frame);

            var age = (uint)(frame - entry.LastSeenFrame);
            if (!hasOldest || age > oldestAge)
            {
                oldest = i;
                oldestAge = age;
                hasOldest = true;
            }
        }

        ref var slot = ref _entries[free >= 0 ? free : oldest];
        slot.Used = true;
        slot.Id = id;
        slot.IsOn = isOn;
        slot.ChangedAt = NeverChanged;
        slot.LastSeenFrame = frame;
        return NeverChanged;
    }

    private static double UpdateMatch(ref Entry entry, bool isOn, double nowSeconds, int frame)
    {
        if (entry.IsOn != isOn)
        {
            // 上一帧没画（或上下文重置导致帧号回绕）就不算翻转：重新露面时不该补放一次动效。
            entry.ChangedAt = (uint)(frame - entry.LastSeenFrame) <= 1u ? nowSeconds : NeverChanged;
            entry.IsOn = isOn;
        }

        entry.LastSeenFrame = frame;
        return entry.ChangedAt;
    }

    private static uint Mix(uint value)
    {
        value ^= value >> 16;
        value *= 0x7FEB352Du;
        value ^= value >> 15;
        value *= 0x846CA68Bu;
        value ^= value >> 16;
        return value;
    }

    private struct Entry
    {
        public bool Used;
        public uint Id;
        public bool IsOn;
        public double ChangedAt;
        public int LastSeenFrame;
    }
}
