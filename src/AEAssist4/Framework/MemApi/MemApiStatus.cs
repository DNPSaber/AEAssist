using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace AEAssist4.Framework.MemApi;

// 本地玩家自身状态 MemApi 适配器：取消状态走游戏原生 statusoff 入口，
// 与右键点击状态图标 / /statusoff 宏同一路径，原生侧自带可取消性检查。
[Service(typeof(IMemApiStatus))]
public sealed class MemApiStatus(IObjectTable objectTable) : IMemApiStatus
{
    public bool CancelOwnStatus(uint statusId)
    {
        if (statusId == 0 || objectTable.LocalPlayer is not { Address: not 0 })
            return false;

        try
        {
            return StatusManager.ExecuteStatusOff(statusId);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 脱离游戏进程（无头测试/模拟环境）时原生地址解析抛错，按不可用处理。
            return false;
        }
    }
}
