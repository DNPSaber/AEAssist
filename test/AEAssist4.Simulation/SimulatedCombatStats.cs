namespace AEAssist4.Simulation;

/// <summary>
/// 满级（100）的副属性面板：暴击 / 直击 / 信念。只收面板值，公式在这里，是模拟器与真机读数之间的唯一换算。
///
/// 公式出处（社区实测，7.x 黄金；取整发生在公式内部，与游戏一致）：
///   暴击率   = (INT(200 × (暴击 − 420) / 2780) + 50) / 1000
///   暴击倍率 = (INT(200 × (暴击 − 420) / 2780) + 1400) / 1000
///   直击率   = INT(550 × (直击 − 420) / 2780) / 1000
///   直击倍率 = 1.25（固定：直击属性只加发动率，不加每跳倍率）
///   信念倍率 = (1000 + INT(140 × (信念 − 440) / 2780)) / 1000
/// 420 / 2780 / 440 是满级基准与系数（与 GCD 那条速度公式同一组常数）。只对满级成立——低等级没有
/// 同一组基准，别拿它做跨等级断言。
///
/// 面板值低于基准时按基准算（真机上不会出现负的副属性；`Math.Max` 只是让"没给属性"这件事有个确定答案）。
/// </summary>
public readonly record struct SimulatedCombatStats(uint CriticalHit, uint DirectHit, uint Determination)
{
    /// <summary>满级副属性基准值（裸装面板）。</summary>
    public const uint Level100BaseSubstat = 420;

    /// <summary>满级副属性系数（与速度公式同一个分母）。</summary>
    public const uint Level100SubstatDivisor = 2_780;

    /// <summary>满级信念基准值。</summary>
    public const uint Level100BaseDetermination = 440;

    /// <summary>裸装（基准）面板：暴击 5%、暴击倍率 1.4、直击 0%、信念 1.0。</summary>
    public static SimulatedCombatStats Level100Base => new(Level100BaseSubstat, Level100BaseSubstat, Level100BaseDetermination);

    /// <summary>暴击带来的"档数"：暴击率与暴击倍率共用这一个整数量。</summary>
    private static int CriticalSteps(uint criticalHit) =>
        (int)(200.0 * (Math.Max(criticalHit, Level100BaseSubstat) - Level100BaseSubstat) / Level100SubstatDivisor);

    /// <summary>暴击发动率（0..1）。基准 5%。</summary>
    public double CriticalHitRate => (CriticalSteps(CriticalHit) + 50) / 1000.0;

    /// <summary>暴击伤害倍率。基准 1.4，随暴击属性与发动率同步上涨。</summary>
    public double CriticalHitMultiplier => (CriticalSteps(CriticalHit) + 1400) / 1000.0;

    /// <summary>直击发动率（0..1）。基准 0%。</summary>
    public double DirectHitRate =>
        (int)(550.0 * (Math.Max(DirectHit, Level100BaseSubstat) - Level100BaseSubstat) / Level100SubstatDivisor) / 1000.0;

    /// <summary>直击伤害倍率：固定 1.25，不随直击属性变化（直击属性只加发动率）。</summary>
    public double DirectHitMultiplier => 1.25;

    /// <summary>必直动作由面板直击属性额外获得的信念倍率。</summary>
    internal double GuaranteedDirectHitDeterminationBonus =>
        (140L * (Math.Max(DirectHit, Level100BaseSubstat) - Level100BaseSubstat) / Level100SubstatDivisor) / 1000.0;

    /// <summary>信念伤害倍率（0..）：基准 1.0，每 2780 点 +14%。</summary>
    public double DeterminationMultiplier =>
        (1000 + (int)(140.0 *
            (Math.Max(Determination, Level100BaseDetermination) - Level100BaseDetermination) / Level100SubstatDivisor)) / 1000.0;

    /// <summary>折算成一份"基准命中率/倍率"；增益（战歌、战斗之声）在这份基准上叠加。</summary>
    public SimulatedHitRates ToHitRates() =>
        new(CriticalHitRate, CriticalHitMultiplier, DirectHitRate, DirectHitMultiplier);

    /// <summary>
    /// DoT/HoT 的速度强度：`(1000 + INT(130×(速度−420)/2780))/1000`。
    ///
    /// 它只乘 DoT/HoT（与自动攻击）；直伤不吃它——直伤的速度收益体现在"GCD 更短、打更多发"上，
    /// 两处不能重复计入。公式与 GCD 那条互为镜像（GCD 用 `130×(420−速度)`），常数是同一组 420/2780。
    /// 满级 1162 技能速度 → 1.034（即 DoT 每跳 +3.4%）；基准 420 → 1.0。
    /// </summary>
    public static double DotSpeedMultiplier(uint speed) =>
        (1000 + (int)(130.0 * (Math.Max(speed, Level100BaseSubstat) - Level100BaseSubstat) / Level100SubstatDivisor)) / 1000.0;
}
