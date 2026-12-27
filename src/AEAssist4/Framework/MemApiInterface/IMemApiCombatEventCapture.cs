using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Framework.MemApi;

// 宿主内部的效果目标列表。借用结果只能在当前框架线程同步消费。
internal interface IActionEffectTargetSource
{
    // 动画目标须出现在本地多目标效果的有效命中列表中，缺失或不匹配时返回 0。
    ReadOnlySpan<ulong> GetActionEffectTargets(in CombatEvent effect, out ulong animationTargetId);
}

/// <summary>扩展原生战斗事件类型（在宿主层解耦采集，待合并阶段统一映射到 Contracts）。</summary>
public enum ExtendedCombatEventKind : byte
{
    /// <summary>空事件。</summary>
    None = 0,
    /// <summary>系统日志消息（SystemLogMessage）。</summary>
    SystemLogMessage = 1,
    /// <summary>目标特效事件（ActorControl TargetVFX，类别 184）。</summary>
    TargetVfx = 2,
    /// <summary>动作被服务端或本地视线校验拒绝（ActionRejected / LoS 562）。</summary>
    ActionRejected = 3,
    /// <summary>效果结算确认（EffectResult / EffectResultBasic）。</summary>
    EffectResult = 4,
    /// <summary>FATE 刷新时间信息（FateInfo）。</summary>
    FateInfo = 5,
    /// <summary>RSV 动态字符串解析记录（RSVData）。</summary>
    RsvData = 6,
    /// <summary>完整六参数导演更新事件（DirectorUpdate p1..p6）。</summary>
    DirectorUpdate = 7,
}

/// <summary>零分配只读扩展原生事件记录。</summary>
public readonly record struct ExtendedCombatEvent(
    ExtendedCombatEventKind Kind,
    ulong ActorObjectId,
    uint ActionId,
    long ObservedAtMs,
    ulong TargetObjectId = 0,
    uint Param1 = 0,
    uint Param2 = 0,
    uint Param3 = 0,
    uint Param4 = 0,
    uint Param5 = 0,
    uint Param6 = 0);

/// <summary>最近一次本地玩家动作因视线遮挡（562）被拒绝的只读记录。</summary>
public readonly record struct ActionLoSFailure(uint ActionId, ulong TargetObjectId, long ObservedAtMs);

/// <summary>有界只读 RSV 字符串缓存接口。</summary>
public interface IMemApiRsvCache
{
    /// <summary>当前缓存的键值数量。</summary>
    int Count { get; }

    /// <summary>按 RSV 键查询已解析的字符串值。</summary>
    bool TryGetValue(string key, out string value);
}

/// <summary>宿主原生战斗事件采集器（从游戏回调采集帧间事件并以只读窥视/提交游标防跳帧丢事件）。</summary>
public interface IMemApiCombatEventCapture
{
    /// <summary>底层 ActionEffect 共享钩子是否已成功安装并处于激活状态。</summary>
    bool IsActionEffectHookActive => false;

    /// <summary>最近一次本地玩家动作视线遮挡（562）拒绝记录；无记录时为 null。</summary>
    ActionLoSFailure? LastLoSFailure => null;

    /// <summary>只读 RSV 字符串缓存；未提供实现时为 null。</summary>
    IMemApiRsvCache? RsvCache => null;

    /// <summary>启动原生事件采集钩子；不可用时降级记录日志而不抛出异常。</summary>
    void Start();

    /// <summary>停止采集、释放钩子并清空未提交事件缓冲。</summary>
    void Stop();

    /// <summary>
    /// 窥视当前未提交的待发布事件到 <paramref name="destination"/>，返回实际写入条数；
    /// 若环形缓冲发生覆写溢出，<paramref name="overflowed"/> 置为 true。
    /// 调用方只有在帧实际发布后才应调用 <see cref="AdvancePublished"/> 提交游标。
    /// </summary>
    int CopyPendingEvents(Span<CombatEvent> destination, out bool overflowed);

    /// <summary>提交已随帧发布的事件数量并推进环形缓冲读游标。</summary>
    void AdvancePublished(int count);

    /// <summary>排空扩展原生事件环形缓冲到 <paramref name="destination"/>，返回实际写入条数。</summary>
    int DrainExtendedEvents(Span<ExtendedCombatEvent> destination) => 0;

    /// <summary>动态启停开发者只读原始 IPC 收包采集（默认关闭；绝不含出站发包钩子）。</summary>
    void SetReadOnlyPacketCaptureEnabled(bool enabled) { }
}
