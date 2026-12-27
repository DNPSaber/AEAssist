namespace AEAssist.ACR.BlackMageAI;

/// <summary>
/// 离线续演策略端口（仅用于离线首步价值实验，不接入线上 Resolver/触发范围）：
/// 由离线实验夹具提供真实初始状态与事件带上的首步枚举，以及所有路径共用的旧优先级续演步骤；
/// 实现不得在续演步骤中再次调用待评方案（引擎会检测递归并整次回退基准）。
/// </summary>
public interface IBlackMageContinuationPolicy
{
    /// <summary>返回原策略首步（基准），只在深度 0 作为强制首步执行。</summary>
    BlackMageContinuationFirstStep SelectBaselineFirstStep(BlackMageContinuationPlanContext context);

    /// <summary>
    /// 返回除基准外可行的候选首步（实现可按旧策略枚举；引擎会规范排序、去重，并按固定种子最多保留两个）。
    /// 候选是否满足资源/下限/过期约束由引擎统一复核，实现也可预先标注否决原因。
    /// </summary>
    BlackMageContinuationFirstStep[] GetAlternativeFirstSteps(BlackMageContinuationPlanContext context);

    /// <summary>
    /// 推进一步：<see cref="BlackMageContinuationStepContext.Depth"/> 为 0 时执行
    /// <see cref="BlackMageContinuationStepContext.ForcedFirstStep"/>；其余深度按同一旧优先级选择动作。
    /// 所有候选路径在首步之后收到完全相同的续演入口与场景输入。
    /// </summary>
    BlackMageContinuationStepResult Step(BlackMageContinuationStepContext context);
}
