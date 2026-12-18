namespace AEAssist4.Simulation;

/// <summary>
/// 一次伤害事件的基准暴击/直击率与倍率（由 <see cref="SimulatedCombatStats"/> 折算，或在测试里直接给）。
///
/// 直伤在出手时叠加当时生效的发动率增益并保存快照。
/// DoT 在施加或刷新时记录发动率，后续每跳沿用该快照。
/// </summary>
public readonly record struct SimulatedHitRates(
    // 暴击发动率（0..1）。
    double CriticalHitRate,
    // 暴击倍率（>1）。
    double CriticalHitMultiplier,
    // 直击发动率（0..1）。
    double DirectHitRate,
    // 直击倍率（固定 1.25）。
    double DirectHitMultiplier)
{
    /// <summary>无暴击/无直击（测试里要"干净的 1.0"时用它）。</summary>
    public static SimulatedHitRates None => new(0, 1, 0, 1);
}
