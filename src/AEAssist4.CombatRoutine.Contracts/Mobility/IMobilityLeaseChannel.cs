namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 面向单次回调上下文的零分配位移租约发布面（由宿主挂载至 <see cref="ICallbackContext"/>，作者不实现）。
/// </summary>
public interface IMobilityLeaseSink
{
    /// <summary>发布或刷新当前 ACR 的位移授权/撤销租约。</summary>
    void PublishMobilityLease(in MobilityLease lease);

    /// <summary>清除当前 ACR 发布的位移租约（回退至保守默认策略）。</summary>
    void ClearMobilityLease();
}

/// <summary>
/// 宿主侧 ACR 与职业时间轴位移租约仲裁通道（单线程、零堆分配、独立叶节点服务）。
/// </summary>
public interface IMobilityLeaseChannel
{
    /// <summary>写入或刷新 ACR 侧位移租约；若租约 <see cref="MobilityLease.IssuedAtMs"/> 为 0 则以 <paramref name="nowMs"/> 填充。</summary>
    void PublishAcrLease(in MobilityLease lease, long nowMs);

    /// <summary>清除 ACR 侧位移租约。</summary>
    void ClearAcrLease();

    /// <summary>写入或刷新职业时间轴侧位移租约，并声明是否绑定当前阶段边界。</summary>
    void PublishTimelineLease(in MobilityLease lease, long nowMs, bool phaseBound);

    /// <summary>清除所有绑定当前阶段边界的时间轴位移租约。</summary>
    void ClearTimelinePhaseBound();

    /// <summary>清除全部时间轴位移租约。</summary>
    void ClearTimelineAll();

    /// <summary>清除 ACR 与时间轴双方全部位移租约。</summary>
    void ClearAll();

    /// <summary>
    /// 解析在时刻 <paramref name="nowMs"/> 生效的最终位移租约（自动剔除过期租约）：
    /// 双方均有效时，<see cref="MobilityLease.IsRevoked"/> 优先于授权；同类按更高 <see cref="MobilityLease.Priority"/> 获胜；
    /// 优先级相同时时间轴租约优先。均无有效租约时返回 <c>default</c>。
    /// </summary>
    MobilityLease ResolveEffectiveLease(long nowMs);
}
