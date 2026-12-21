using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Framework.MemApi;

// 宿主内部的效果目标列表。借用结果只能在当前框架线程同步消费。
internal interface IActionEffectTargetSource
{
    // 动画目标须出现在本地多目标效果的有效命中列表中，缺失或不匹配时返回 0。
    ReadOnlySpan<ulong> GetActionEffectTargets(in CombatEvent effect, out ulong animationTargetId);
}

/// <summary>宿主原生战斗事件采集器（从游戏回调采集帧间事件并以只读窥视/提交游标防跳帧丢事件）。</summary>
public interface IMemApiCombatEventCapture
{
    /// <summary>底层 ActionEffect 共享钩子是否已成功安装并处于激活状态。</summary>
    bool IsActionEffectHookActive => false;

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
}
