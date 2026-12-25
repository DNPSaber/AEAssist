using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 选敌前当帧战斗快照的同步消费接口，供机制感知等前置阶段在 <c>ApplyTargetSelection</c> 之前同帧写入优先目标与禁打目标。
/// </summary>
public interface IPreTargetFrameConsumer
{
    /// <summary>消费方处于活跃状态时返回 true，以抑制脱战空闲降频采样。</summary>
    bool RequiresFullFrameSampling => false;

    /// <summary>
    /// 仅在框架线程调用，严格早于自动选敌与 <see cref="Framework.Modules.ICombatFrameConsumer"/> 执行。
    /// 不得持留帧缓冲。
    /// </summary>
    /// <param name="frame">当帧战斗快照（选敌前）。</param>
    /// <param name="isCombatPaused">战斗循环当前是否处于暂停状态。</param>
    /// <param name="isCombatStopped">战斗循环当前是否处于停止状态。</param>
    void OnPreTargetFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped);

    /// <summary>当帧采样不可用（未登录、切图或发布失败）时回调，用于重置瞬态状态。</summary>
    void OnFrameUnavailable() { }
}
