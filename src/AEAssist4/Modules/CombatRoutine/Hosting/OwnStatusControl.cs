using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine;

// IOwnStatusControl 的生产实现：薄转发到 MemApi 适配层，
// 让 ACR 经宿主能力白名单取得取消自身状态的入口而不接触原生层。
[Service(typeof(IOwnStatusControl))]
public sealed class OwnStatusControl(IMemApiStatus status) : IOwnStatusControl
{
    public bool CancelOwnStatus(uint statusId) =>
        statusId != 0 && status.CancelOwnStatus(statusId);
}
