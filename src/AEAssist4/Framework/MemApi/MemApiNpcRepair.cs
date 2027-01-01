using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.MemApi;

/// <summary>NPC 修理适配器：按事件表识别修理 NPC，并驱动原生选项菜单、修理窗口与费用确认窗口。</summary>
[Service(typeof(IMemApiNpcRepair))]
internal sealed unsafe class MemApiNpcRepair(
    IDataManager data,
    ICondition condition,
    IMemApiWorldInteraction worldInteraction) : IMemApiNpcRepair
{
    // 所有修理 NPC 共用的 CustomTalk 事件（0x000B0013）。
    private const uint RepairEventId = 720_915;
    private const int RepairAllCallback = 0;
    private const int CancelCallback = -1;

    private readonly Dictionary<uint, bool> _repairNpcs = [];

    public bool IsRepairNpc(uint eventNpcDataId)
    {
        if (eventNpcDataId == 0)
            return false;
        if (_repairNpcs.TryGetValue(eventNpcDataId, out var known))
            return known;

        var offersRepair = false;
        if (data.GetExcelSheet<ENpcBase>() is { } sheet && sheet.TryGetRow(eventNpcDataId, out var row))
        {
            foreach (var handler in row.ENpcData)
            {
                if (handler.RowId != RepairEventId)
                    continue;
                offersRepair = true;
                break;
            }
        }

        _repairNpcs[eventNpcDataId] = offersRepair;
        return offersRepair;
    }

    public bool TryAdvance(ulong npcObjectId)
    {
        try
        {
            var agent = GetRepairAgent();
            if (agent == null)
                return false;

            if (TryGetCostDialog(agent, out var dialog))
            {
                // 自修窗口的确认框消耗的是暗物质而不是金币，不能当成向 NPC 付费。
                if (!agent->UseSelfRepair)
                    return dialog->FireCallbackInt(NativeConfirmDialog.YesCallback);
                dialog->FireCallbackInt(NativeConfirmDialog.NoCallback);
                return false;
            }

            if (TryGetReadyAddon("Repair", out var repair))
            {
                // 玩家自己打开的自修窗口会消耗暗物质，关掉后再与 NPC 交互。
                if (agent->UseSelfRepair)
                    agent->Hide();
                else
                    repair->FireCallbackInt(RepairAllCallback);
                return false;
            }

            if (TrySelectRepairOption() || IsOccupied())
                return false;

            // 选项菜单在交互当帧就绪，立即选择可避免菜单停留；未就绪时由下一步补选。
            if (worldInteraction.TryInteract(npcObjectId))
                TrySelectRepairOption();
            return false;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public bool TryClose()
    {
        try
        {
            var agent = GetRepairAgent();
            if (agent == null)
                return false;

            if (TryGetCostDialog(agent, out var dialog))
            {
                dialog->FireCallbackInt(NativeConfirmDialog.NoCallback);
                return false;
            }

            if (TryGetReadyAddon("Repair", out _))
            {
                agent->Hide();
                return false;
            }

            if (TryGetReadyAddon("SelectIconString", out var menu))
            {
                menu->FireCallbackInt(CancelCallback);
                return false;
            }

            if (TryGetReadyAddon("SelectString", out var textMenu))
            {
                textMenu->FireCallbackInt(CancelCallback);
                return false;
            }

            return !IsOccupied();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    /// <summary>NPC 有多项服务时，按事件编号而非菜单位置选中修理。</summary>
    private static bool TrySelectRepairOption()
    {
        if (EventHandlerSelector.StaticAddressPointers.pInstance == null
            || EventFramework.MemberFunctionPointers.InteractWithHandlerFromSelector == null)
        {
            return false;
        }

        var selector = EventHandlerSelector.Instance();
        var framework = EventFramework.Instance();
        if (selector == null || framework == null || selector->Target == null)
            return false;

        var options = selector->Options;
        var count = Math.Min(selector->OptionsCount, options.Length);
        for (var i = 0; i < count; i++)
        {
            var handler = options[i].Handler;
            if (handler == null || handler->Info.EventId.Id != RepairEventId)
                continue;

            framework->InteractWithHandlerFromSelector(i);
            return true;
        }

        return false;
    }

    /// <summary>只认修理窗口自己打开的确认框，避免误点组队邀请等其他确认框。</summary>
    private static bool TryGetCostDialog(AgentRepair* agent, out AtkUnitBase* dialog)
    {
        return NativeConfirmDialog.TryGet((uint)agent->DialogAddonId, out dialog);
    }

    private static AgentRepair* GetRepairAgent()
    {
        var module = AgentModule.Instance();
        return module == null ? null : (AgentRepair*)module->GetAgentByInternalId(AgentId.Repair);
    }

    private static bool TryGetReadyAddon(string name, out AtkUnitBase* addon)
    {
        addon = null;
        var manager = RaptureAtkUnitManager.Instance();
        if (manager == null)
            return false;

        var candidate = manager->GetAddonByName(name);
        if (candidate == null || !candidate->IsVisible || !candidate->IsReady)
            return false;

        addon = candidate;
        return true;
    }

    private bool IsOccupied() =>
        condition[ConditionFlag.OccupiedInQuestEvent]
        || condition[ConditionFlag.OccupiedInEvent]
        || condition[ConditionFlag.Occupied33]
        || condition[ConditionFlag.Occupied39];
}
