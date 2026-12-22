using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace AEAssist4.Framework.MemApi;

/// <summary>按窗口编号查找原生确认框，供修理、返回与场景交互共用。</summary>
internal static unsafe class NativeConfirmDialog
{
    public const string AddonName = "SelectYesno";
    public const int YesCallback = 0;
    public const int NoCallback = 1;

    /// <summary>按编号查找：同时打开多个确认框时，按名称只能取到第一个。</summary>
    public static bool TryGet(uint addonId, out AtkUnitBase* dialog)
    {
        dialog = null;
        var manager = RaptureAtkUnitManager.Instance();
        if (manager == null || addonId is 0 or > ushort.MaxValue)
            return false;

        var candidate = manager->GetAddonById((ushort)addonId);
        if (!IsReady(candidate) || candidate->NameString != AddonName)
            return false;

        dialog = candidate;
        return true;
    }

    public static bool IsReady(AtkUnitBase* addon) => addon != null && addon->IsVisible && addon->IsReady;
}
