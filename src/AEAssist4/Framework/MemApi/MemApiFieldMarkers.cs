using System.Numerics;
using AEAssist4.Framework.Di;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace AEAssist4.Framework.MemApi;

// 场地标点 MemApi 适配器：直接通过 FFXIVClientStructs MarkingController 读写公开标点。
[Service(typeof(IMemApiFieldMarkers))]
internal sealed unsafe class MemApiFieldMarkers : IMemApiFieldMarkers
{
    public bool TryReadAll(Span<FieldMarkerState> destination)
    {
        if (destination.Length < IMemApiFieldMarkers.SlotCount)
            return false;

        if (!TryGetController(out var controller))
            return false;

        var markers = controller->FieldMarkers;
        if (markers.Length < IMemApiFieldMarkers.SlotCount)
            return false;

        for (var i = 0; i < IMemApiFieldMarkers.SlotCount; i++)
        {
            var marker = markers[i];
            destination[i] = new FieldMarkerState(marker.Active, marker.X, marker.Y, marker.Z);
        }

        return true;
    }

    public bool Place(int slotIndex, int xMm, int yMm, int zMm)
    {
        if ((uint)slotIndex >= IMemApiFieldMarkers.SlotCount)
            return false;

        if (!TryGetController(out var controller))
            return false;

        var pos = new Vector3(MmToSafeFloat(xMm), MmToSafeFloat(yMm), MmToSafeFloat(zMm));
        // MarkingController 原生方法返回错误码：0 表示成功，非 0 表示失败原因。
        return controller->PlaceFieldMarker((uint)slotIndex, &pos) == 0;
    }

    public bool Clear(int slotIndex)
    {
        if ((uint)slotIndex >= IMemApiFieldMarkers.SlotCount)
            return false;

        if (!TryGetController(out var controller))
            return false;

        return controller->ClearFieldMarker((uint)slotIndex) == 0;
    }

    public bool PlacePreset(ReadOnlySpan<FieldMarkerState> markers)
    {
        if (markers.Length < IMemApiFieldMarkers.SlotCount)
            return false;

        if (!TryGetController(out var controller))
            return false;

        MarkerPresetPlacement placement = default;
        var active = placement.Active;
        var xs = placement.X;
        var ys = placement.Y;
        var zs = placement.Z;
        if (active.Length < IMemApiFieldMarkers.SlotCount
            || xs.Length < IMemApiFieldMarkers.SlotCount
            || ys.Length < IMemApiFieldMarkers.SlotCount
            || zs.Length < IMemApiFieldMarkers.SlotCount)
        {
            return false;
        }

        for (var i = 0; i < IMemApiFieldMarkers.SlotCount; i++)
        {
            var state = markers[i];
            active[i] = state.Active;
            if (state.Active)
            {
                xs[i] = state.XMm;
                ys[i] = state.YMm;
                zs[i] = state.ZMm;
            }
            else
            {
                xs[i] = 0;
                ys[i] = 0;
                zs[i] = 0;
            }
        }

        return controller->PlacePreset(&placement) == 0;
    }

    // 偏置 0.2mm 确保客户端不论截断还是四舍五入都能还原为同一毫米整数。
    internal static float MmToSafeFloat(int mm) =>
        mm == 0 ? 0f : (float)((mm + (mm > 0 ? 0.2 : -0.2)) / 1000.0);

    private static bool TryGetController(out MarkingController* controller)
    {
        try
        {
            controller = MarkingController.Instance();
            return controller != null;
        }
        catch (InvalidOperationException)
        {
            // 脱离游戏进程（无头测试 / 模拟器）时 Instance() 抛 InvalidOperationException。
            controller = null;
            return false;
        }
    }
}
