using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;

namespace AEAssist4.Simulator.Mocks;

/// <summary>IMemApiNpcRepair 的离线模拟实现：依次模拟打开修理窗口、弹出费用确认、确认付费与关闭窗口。</summary>
public sealed class MockMemApiNpcRepair(SimulatedCombatWorld world) : IMemApiNpcRepair
{
    private const float InteractDistanceYalms = 5f;

    private bool _costDialogOpen;

    /// <summary>费用确认框当前是否打开。</summary>
    public bool IsCostDialogOpen => _costDialogOpen;

    /// <summary>提供修理服务的事件 NPC 编号。</summary>
    public HashSet<uint> RepairNpcDataIds { get; } = [];

    /// <summary>确认费用后的结果；不设置则耐久不变，相当于金币不足。</summary>
    public Action? OnPaid { get; set; }

    /// <summary>修理窗口当前是否打开。</summary>
    public bool IsWindowOpen { get; private set; }

    /// <summary>最近一次打开修理窗口的 NPC 对象编号。</summary>
    public ulong LastNpcObjectId { get; private set; }

    public bool IsRepairNpc(uint eventNpcDataId) => RepairNpcDataIds.Contains(eventNpcDataId);

    public bool TryAdvance(ulong npcObjectId)
    {
        if (_costDialogOpen)
        {
            _costDialogOpen = false;
            OnPaid?.Invoke();
            return true;
        }

        if (IsWindowOpen)
        {
            _costDialogOpen = true;
            return false;
        }

        if (!world.IsSourceLost
            && world.TryGetEntity(npcObjectId, out var npc)
            && npc.Snapshot.IsTargetable != false
            && RepairNpcDataIds.Contains(npc.Snapshot.DataId)
            && Vector3.Distance(world.Player.PositionYalms, npc.Snapshot.PositionYalms ?? Vector3.Zero) <= InteractDistanceYalms)
        {
            IsWindowOpen = true;
            LastNpcObjectId = npcObjectId;
        }

        return false;
    }

    public bool TryClose()
    {
        // 与游戏一致：确认框和修理窗口要分两步关闭。
        if (_costDialogOpen)
        {
            _costDialogOpen = false;
            return false;
        }

        if (!IsWindowOpen)
            return true;

        IsWindowOpen = false;
        return false;
    }
}
