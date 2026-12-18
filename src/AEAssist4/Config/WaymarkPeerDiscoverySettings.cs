namespace AEAssist4.Config;

// 标点侧信道队友发现设置：默认关闭，仅在启用后允许查询与自动应答。
public sealed class WaymarkPeerDiscoverySettings
{
    // 是否启用同队 AE 用户查询与自动应答（默认关闭；关闭后不应答他人查询，也不允许自己发起查询）。
    public bool Enabled { get; set; }

    // 是否在进入副本且起始限制圈解除时自动发起一次队友查询（每次副本仅触发一次）。
    public bool AutoQueryOnDutyStart { get; set; } = true;
}
