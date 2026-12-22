using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Framework.Modules;

/// <summary>
/// 当帧战斗快照的同步消费接口，可注册多个实现（机制避险、副本流程等共用同一份世界状态，不各自重扫）。
/// 由 <c>CombatRoutineService</c> 在帧采样发布后、世界提示评估与调度器决策前同步调用，
/// 且显式解耦 <c>!IsPaused &amp;&amp; !IsStopped</c> 门控：暂停或停机时仍可刷新避险求解、雷达快照与副本流程感知，
/// 仅在循环运行时由 <see cref="IWorldHintsProvider"/> 将停手/打断约束喂给调度器执行动作。
/// </summary>
public interface ICombatFrameConsumer
{
    /// <summary>消费方处于活跃状态（例如启用了内置避险求解、战术雷达或副本流程）时返回 true，以抑制脱战空闲降频采样。</summary>
    bool RequiresFullFrameSampling => false;

    /// <summary>
    /// 仅在框架线程调用。基于刚发布的当帧快照同步更新消费方状态；
    /// 不得持留帧缓冲。
    /// </summary>
    /// <param name="frame">当帧战斗快照。</param>
    /// <param name="isCombatPaused">战斗循环当前是否处于暂停状态。</param>
    /// <param name="isCombatStopped">战斗循环当前是否处于停止状态。</param>
    void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped);

    /// <summary>当帧采样不可用（未登录、切图或发布失败）时回调，用于重置瞬态状态。</summary>
    void OnFrameUnavailable() { }
}
