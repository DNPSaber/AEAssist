using AEAssist4.Framework.MemApi;

namespace AEAssist4.Simulator.Mocks;

/// <summary>
/// <see cref="IMemApiFieldMarkers"/> 的离线模拟实现：
/// 维护 8 个场地标点槽位（A–D、1–4），默认全部未激活，供离线三引擎仿真与标点导入测试使用。
/// 无标点时所有读取均安全返回全未激活状态，不影响运行。
/// </summary>
public sealed class MockMemApiFieldMarkers : IMemApiFieldMarkers
{
    private readonly object _gate = new();
    private readonly FieldMarkerState[] _slots = new FieldMarkerState[IMemApiFieldMarkers.SlotCount];

    /// <summary>读取当前 8 个场地标点的完整状态。</summary>
    public bool TryReadAll(Span<FieldMarkerState> destination)
    {
        if (destination.Length < IMemApiFieldMarkers.SlotCount)
            return false;

        lock (_gate)
        {
            _slots.CopyTo(destination);
        }

        return true;
    }

    /// <summary>放置指定槽位的模拟场地标点（毫米整数坐标）。</summary>
    public bool Place(int slotIndex, int xMm, int yMm, int zMm)
    {
        if ((uint)slotIndex >= IMemApiFieldMarkers.SlotCount)
            return false;

        lock (_gate)
        {
            _slots[slotIndex] = new FieldMarkerState(true, xMm, yMm, zMm);
        }

        return true;
    }

    /// <summary>清除指定槽位的模拟场地标点。</summary>
    public bool Clear(int slotIndex)
    {
        if ((uint)slotIndex >= IMemApiFieldMarkers.SlotCount)
            return false;

        lock (_gate)
        {
            _slots[slotIndex] = default;
        }

        return true;
    }

    /// <summary>一次性批量放置 8 个场地标点预设（含未激活槽位的清除）。</summary>
    public bool PlacePreset(ReadOnlySpan<FieldMarkerState> markers)
    {
        if (markers.Length < IMemApiFieldMarkers.SlotCount)
            return false;

        lock (_gate)
        {
            for (var i = 0; i < IMemApiFieldMarkers.SlotCount; i++)
                _slots[i] = markers[i];
        }

        return true;
    }

    /// <summary>加载标点快照至模拟槽位；传入空或不足 8 项时清空全部槽位。</summary>
    public void Load(ReadOnlySpan<FieldMarkerState> markers)
    {
        lock (_gate)
        {
            Array.Clear(_slots);
            var count = Math.Min(markers.Length, IMemApiFieldMarkers.SlotCount);
            for (var i = 0; i < count; i++)
                _slots[i] = markers[i];
        }
    }

    /// <summary>清空全部 8 个场地标点槽位。</summary>
    public void ClearAll()
    {
        lock (_gate)
        {
            Array.Clear(_slots);
        }
    }

    /// <summary>当前是否存在至少一个激活的场地标点。</summary>
    public bool HasAnyActive
    {
        get
        {
            lock (_gate)
            {
                for (var i = 0; i < IMemApiFieldMarkers.SlotCount; i++)
                {
                    if (_slots[i].Active)
                        return true;
                }

                return false;
            }
        }
    }
}
