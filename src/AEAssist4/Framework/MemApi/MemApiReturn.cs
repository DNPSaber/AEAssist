using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Di;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace AEAssist4.Framework.MemApi;

/// <summary>返回适配器：走通用动作“返回”，并只确认返回界面自己打开的弹窗。</summary>
[Service(typeof(IMemApiReturn))]
internal sealed unsafe class MemApiReturn(IObjectTable objectTable) : IMemApiReturn
{
    // GeneralAction 表“返回”的行号。
    private const uint ReturnGeneralActionId = 8;

    public bool TryAdvance()
    {
        if (objectTable.LocalPlayer is not { Address: not 0 })
            return false;

        try
        {
            var module = AgentModule.Instance();
            var agent = module == null ? null : module->GetAgentByInternalId(AgentId.Return);
            if (agent == null)
                return false;
            if (NativeConfirmDialog.TryGet(agent->AddonId, out var dialog))
            {
                var yesNo = (AddonSelectYesno*)dialog;
                if (yesNo->YesButton != null && !yesNo->YesButton->IsEnabled)
                    return false;
                return dialog->FireCallbackInt(NativeConfirmDialog.YesCallback);
            }

            var map = (AgentMap*)module->GetAgentByInternalId(AgentId.Map);
            if (map != null && map->IsPlayerMoving)
                return false;

            var actions = ActionManager.Instance();
            if (actions != null && actions->GetActionStatus(ActionType.GeneralAction, ReturnGeneralActionId) == 0)
                actions->UseAction(ActionType.GeneralAction, ReturnGeneralActionId);
            return false;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }
}
