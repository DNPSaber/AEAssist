using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace AEAssist4.Framework.MemApi;

/// <summary>
/// 场景交互确认框适配器。确认框本身不带来源，因此同时要求：交互前尚未打开、角色正被事件占用、
/// 且不属于返回、复活或修理界面，避免误点组队邀请等无关确认框。
/// </summary>
[Service(typeof(IMemApiEventDialog))]
internal sealed unsafe class MemApiEventDialog(ICondition condition) : IMemApiEventDialog
{
    // 同时存在的确认框不会超过几个；窗口管理器的序号从 1 开始。
    private const int MaxDialogs = 8;

    private readonly HashSet<ushort> _ignored = [];

    public void IgnoreOpenDialogs()
    {
        _ignored.Clear();
        for (var index = 1; index <= MaxDialogs; index++)
        {
            var dialog = GetDialog(index);
            if (dialog == null)
                continue;
            // 仅忽略交互前已就绪的确认框，避免重试时误将刚弹出但尚未 IsReady 的目标确认框拉黑。
            if (NativeConfirmDialog.IsReady(dialog))
                _ignored.Add(dialog->Id);
        }
    }

    public bool IsOpen() => TryFind(out _);

    public bool TryAnswer(bool accept)
    {
        if (!TryFind(out var dialog))
            return false;

        var yesNo = (AddonSelectYesno*)dialog;
        var button = accept ? yesNo->YesButton : yesNo->NoButton;
        if (button != null && !button->IsEnabled)
            return false;

        return dialog->FireCallbackInt(accept ? NativeConfirmDialog.YesCallback : NativeConfirmDialog.NoCallback);
    }

    private bool TryFind(out AtkUnitBase* found)
    {
        found = null;
        if (!IsOccupiedByEvent())
            return false;

        for (var index = 1; index <= MaxDialogs; index++)
        {
            var dialog = GetDialog(index);
            if (dialog == null)
                continue;
            if (!NativeConfirmDialog.IsReady(dialog) || _ignored.Contains(dialog->Id) || IsOwnedByOtherFeature(dialog->Id))
                continue;

            found = dialog;
            return true;
        }

        return false;
    }

    private static AtkUnitBase* GetDialog(int index)
    {
        try
        {
            var manager = RaptureAtkUnitManager.Instance();
            return manager == null ? null : manager->GetAddonByName(NativeConfirmDialog.AddonName, index);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return null;
        }
    }

    private static bool IsOwnedByOtherFeature(ushort addonId)
    {
        AgentModule* module;
        try
        {
            module = AgentModule.Instance();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
        if (module == null)
            return false;

        var returnAgent = module->GetAgentByInternalId(AgentId.Return);
        var reviveAgent = module->GetAgentByInternalId(AgentId.Revive);
        var repairAgent = (AgentRepair*)module->GetAgentByInternalId(AgentId.Repair);
        var contextAgent = (AgentContext*)module->GetAgentByInternalId(AgentId.Context);
        var friendlistAgent = (AgentFriendlist*)module->GetAgentByInternalId(AgentId.Friendlist);
        var blacklistAgent = (AgentBlacklist*)module->GetAgentByInternalId(AgentId.Blacklist);
        return (returnAgent != null && returnAgent->AddonId == addonId)
            || (reviveAgent != null && reviveAgent->AddonId == addonId)
            || (repairAgent != null && repairAgent->DialogAddonId == addonId)
            || (contextAgent != null && contextAgent->YesNoAddon == addonId)
            || (friendlistAgent != null && friendlistAgent->SelectYesNoAddonId == addonId)
            || (blacklistAgent != null && blacklistAgent->SelectYesnoAddonId == addonId);
    }

    private bool IsOccupiedByEvent() =>
        condition[ConditionFlag.OccupiedInEvent]
        || condition[ConditionFlag.OccupiedInQuestEvent]
        || condition[ConditionFlag.Occupied]
        || condition[ConditionFlag.Occupied30]
        || condition[ConditionFlag.Occupied33]
        || condition[ConditionFlag.Occupied38]
        || condition[ConditionFlag.Occupied39];
}
