namespace AEAssist4.Simulation;

/// <summary>
/// 一条状态的运行时附加信息（不放进 `StatusSnapshot`：那是 ACR 契约面，ABI 里没有伤害）。
/// 与 `_statuses` 同下标、同生命周期；刷新状态时整条替换。
/// </summary>
/// <remarks>
/// DoT 的快照是两份，不是一份：增伤倍率（`SnapshotMultiplier`）与暴击/直击的发动率与倍率
/// （后四个字段）都在施加那一刻拍下来。真机上战斗之声的 +20% 直击、战歌的率增益同样被锁住——
/// buff 掉了，已经挂着的 DoT 每跳照样按挂上去时那套率结算。只快照倍率、每跳按当下的率重判时，
/// "在战斗之声里挂 DoT"在模拟器里几乎没有收益。
/// </remarks>
internal readonly record struct StatusRuntime(
    // 施加那一刻的增伤/易伤倍率（锁面板）。
    float SnapshotMultiplier,
    // 每跳威力。
    float Potency,
    // 跳伤害间隔毫秒。
    long TickIntervalMs,
    // 本跳已经攒了多少毫秒。
    long TickElapsedMs,
    // 施加那一刻的暴击率（含战歌/直击率增益）。
    double CriticalHitRate = 0,
    // 施加那一刻的暴击倍率。
    double CriticalHitMultiplier = 1,
    // 施加那一刻的直击率（含战斗之声的 +20%）。
    double DirectHitRate = 0,
    // 施加那一刻的直击倍率。
    double DirectHitMultiplier = 1,
    // 到期时刻（世界绝对毫秒）；-1 = 不按时间到期（剩余时长读不到）。
    long ExpiresAtMs = -1,
    // 状态实例号：每次施加/刷新都换新号，旧实例上的事件自然失效。0 = 没有实例（不会被事件引用）。
    uint InstanceId = 0)
{
    public uint MpPerTick { get; init; }

    /// <summary>为 true 时状态在真机侧无倒计时（常驻状态或场域光环），帧快照持续上报 <c>RemainingMs = 0</c>。</summary>
    public bool ReportsZeroRemainingMs { get; init; }

    /// <summary>有威力且间隔大于 0 才是 DoT；纯 buff/debuff 不跳伤害。</summary>
    public bool IsDot => Potency > 0f && TickIntervalMs > 0;

    public static StatusRuntime None => default;
}
