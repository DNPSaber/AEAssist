namespace AEAssist4.Framework.MemApi;

/// <summary>识别修理 NPC，并在其修理窗口中修理已装备物品的 MemApi 接口。</summary>
public interface IMemApiNpcRepair
{
    /// <summary>该事件 NPC（<c>ENpcBase</c> 行号）是否提供修理服务。</summary>
    bool IsRepairNpc(uint eventNpcDataId);

    /// <summary>
    /// 推进一步：交互并选择修理、点击全部修理、确认费用。每次至多做一步，须节流后重复调用；
    /// 仅在费用确认已提交时返回 true，耐久是否恢复须另行读取。
    /// </summary>
    bool TryAdvance(ulong npcObjectId);

    /// <summary>关闭修理相关窗口；窗口都已关闭且角色不再被事件占用时返回 true。</summary>
    bool TryClose();
}
