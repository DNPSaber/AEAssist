namespace AEAssist4.Simulation;

/// <summary>
/// 模拟战斗世界的运算模式。
/// </summary>
public enum SimulationMode : byte
{
    /// <summary>完整模式：计算暴击/直击节拍、信念与期望伤害（用于既有基准与回归测试）。</summary>
    Full = 0,

    /// <summary>
    /// 零伤害机制模式：跳过暴击/直击随机累加器、信念属性倍率与伤害数值结算，
    /// 保留 100% 精确的复唱/充能/动画锁/读条与滑步/MP/量谱/连击/身位状态机，
    /// 并以 <c>基础威力 × 确定性团辅倍率</c> 记录零方差 <c>TotalWeightedPotency</c>。
    /// </summary>
    MechanicsOnly = 1,
}
