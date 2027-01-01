using System.Runtime.InteropServices;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace AEAssist4.Framework.MemApi;

// 倒计时 MemApi 适配器。
[Service(typeof(IMemApiCountdown))]
internal sealed class MemApiCountdown : IMemApiCountdown
{
    public unsafe bool IsActive()
    {
        var ptr = (CountdownData*)GetAgentPtr();
        return ptr != null && ptr->Active != 0;
    }

    public unsafe float TimeRemaining()
    {
        var ptr = (CountdownData*)GetAgentPtr();
        if (ptr == null) return 0f;
        return ptr->Active != 0 ? ptr->Timer : 0f;
    }

    public unsafe float Timer()
    {
        var ptr = (CountdownData*)GetAgentPtr();
        return ptr != null ? ptr->Timer : 0f;
    }

    private static unsafe nint GetAgentPtr()
    {
        var framework = ReadableFrameworkInstance();
        if (framework == null) return 0;
        var uiModule = framework->GetUIModule();
        if (uiModule == null) return 0;
        var agentModule = uiModule->GetAgentModule();
        if (agentModule == null) return 0;
        return (nint)agentModule->GetAgentByInternalId(AgentId.CountDownSettingDialog);
    }

    private static unsafe FFXIVClientStructs.FFXIV.Client.System.Framework.Framework* ReadableFrameworkInstance()
    {
        try
        {
            return FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Instance();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return null;
        }
    }

    // 倒计时对话框的 FFXIVClientStructs 内存布局（只取 Timer/Active/Initiator 字段）。
    [StructLayout(LayoutKind.Explicit)]
    internal struct CountdownData
    {
        [FieldOffset(0x00)] public nint VTable;
        [FieldOffset(0x28)] public float Timer;
        [FieldOffset(0x38)] public byte Active;
        [FieldOffset(0x3C)] public uint Initiator;
    }
}
