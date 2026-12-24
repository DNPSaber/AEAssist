using AEAssist4.Framework.Di;

namespace AEAssist4.Framework.Diagnostics;

// 服务器与路由器之间**唯一**的共享状态。
//
// 方向是**服务器写、路由器读**。反过来的话路由器要注入服务器、服务器要注入路由器，构造成环；
// 而这个方向还顺带让两个类都能在单元测试里裸造——路由器只需要一个令牌与一份状态，不需要 socket。
[Service]
public sealed class DebugRpcState
{
    private volatile string _token = string.Empty;
    private volatile DebugRpcStatus _status = DebugRpcStatus.Empty;

    // 访问令牌。服务器启动时生成一次；空串表示"还没生成"，此时一切请求都会被拒。
    public string Token
    {
        get => _token;
        set => _token = value ?? string.Empty;
    }

    // 当前状态。服务器改它，设置界面与 `/where` 读它（引用类型 volatile 保证跨线程原子可见）。
    public DebugRpcStatus Status
    {
        get => _status;
        set => _status = value ?? DebugRpcStatus.Empty;
    }
}
