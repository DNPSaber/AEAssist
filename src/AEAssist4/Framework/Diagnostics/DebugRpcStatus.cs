namespace AEAssist4.Framework.Diagnostics;

// 调试 RPC 服务对外的不可变状态快照。`/where` 与设置界面读的是同一份（唯一真相来源在 `DebugRpcState`）。
public sealed record DebugRpcStatus(
    // 配置里开着。
    bool Enabled,
    // 已经真的监听到端口。
    bool Bound,
    // 监听地址；没绑上时为 null。
    string? Url,
    // 没绑上的原因（端口被占、权限不足等）；绑上了时为 null。
    string? FailureReason)
{
    // 未启动时的默认空状态快照。
    public static readonly DebugRpcStatus Empty = new(Enabled: false, Bound: false, Url: null, FailureReason: null);
}
