namespace AEAssist4.Jobs;

/// <summary>模拟时间与复唱口径的职业中立默认常量，各职业定义按需覆写。</summary>
public static class SimulatedActionTiming
{
    /// <summary>GCD 复唱组 0 基下标（对应 <c>MemApiAction.GcdCooldownGroup</c> 的 1 基组号 58 减 1），共组动作共享复唱计时。</summary>
    public const ushort GcdRecastGroup = 57;

    /// <summary>GCD 基准复唱时长（毫秒）；实际技能速度缩放由 <see cref="GcdMsForSkillSpeed"/> 覆盖。</summary>
    public const float GcdRecastMs = 2_500f;

    /// <summary>oGCD 默认复唱时长（毫秒，保守占位值）。</summary>
    public const float OgcdRecastMs = 60_000f;
    /// <summary>道具/药水默认复唱时长（毫秒，保守占位值）。</summary>
    public const float ItemRecastMs = 30_000f;

    /// <summary>动作默认动画锁（毫秒）：0.6s 建模档位（调度器 <c>WeaveLockBudgetMs</c> 为独立宿主常量）。</summary>
    public const float DefaultAnimationLockMs = 600f;

    /// <summary>DoT 默认跳动间隔（毫秒）。</summary>
    public const long DefaultDotTickMs = 3_000;

    /// <summary>满级（100 级）速度公式基准参数（BaseSub=420、Div=2780；1162 技速下实测 GCD 2415ms）。</summary>
    public const uint Level100BaseSkillSpeed = 420;
    private const int Level100SpeedDivisor = 2_780;

    /// <summary>服务器与客户端 GCD 下限（毫秒）。</summary>
    public const int MinGcdRecastMs = 1_500;

    // 7.0+ 官方 ParamGrow 表（下标 = 等级 0..100）：(BaseSpeed, LevelModifier)。
    private static readonly (int BaseSpeed, int LevelModifier)[] ParamGrowByLevel =
    [
        (53, 53), (56, 56), (57, 57), (60, 60), (62, 62),
        (65, 65), (68, 68), (70, 70), (73, 73), (76, 76),
        (78, 78), (82, 82), (85, 85), (89, 89), (93, 93),
        (96, 96), (100, 100), (104, 104), (109, 109), (113, 113),
        (116, 116), (122, 122), (127, 127), (133, 133), (138, 138),
        (144, 144), (150, 150), (155, 155), (162, 162), (168, 168),
        (173, 173), (181, 181), (188, 188), (194, 194), (202, 202),
        (209, 209), (215, 215), (223, 223), (229, 229), (236, 236),
        (244, 244), (253, 253), (263, 263), (272, 272), (283, 283),
        (292, 292), (302, 302), (311, 311), (322, 322), (331, 331),
        (341, 341), (342, 366), (344, 392), (345, 418), (346, 444),
        (347, 470), (349, 496), (350, 522), (351, 548), (352, 574),
        (354, 600), (355, 630), (356, 660), (357, 690), (358, 720),
        (359, 750), (360, 780), (361, 810), (362, 840), (363, 870),
        (364, 900), (365, 940), (366, 980), (367, 1020), (368, 1060),
        (370, 1100), (372, 1140), (374, 1180), (376, 1220), (378, 1260),
        (380, 1300), (382, 1360), (384, 1420), (386, 1480), (388, 1540),
        (390, 1600), (392, 1660), (394, 1720), (396, 1780), (398, 1840),
        (400, 1900), (402, 1988), (404, 2076), (406, 2164), (408, 2252),
        (410, 2340), (412, 2428), (414, 2516), (416, 2604), (418, 2692),
        (420, 2780),
    ];

    /// <summary>查询指定等级（1–100）的 <c>ParamGrow</c> 速度基准与等级系数；越界时钳位至 [1, 100]。</summary>
    public static (int BaseSpeed, int LevelModifier) GetParamGrow(int level) =>
        ParamGrowByLevel[Math.Clamp(level, 1, 100)];

    /// <summary>按 BossModReborn <c>ActionSpeed.SpeedStatToModifier</c> 将技速/咏速面板值转换为整数修正系数。</summary>
    public static int SpeedStatToModifier(int speedStat, int level)
    {
        var (baseSpeed, levelModifier) = GetParamGrow(level);
        return 1_000 - 130 * (speedStat - baseSpeed) / levelModifier;
    }

    /// <summary>按整数毫秒口径缩放复唱时间，含 1500ms 下限（对应 <c>ActionSpeed.AdjustRecastMS</c>）。</summary>
    public static int AdjustRecastMs(int baselineMs, int speedMod, int hasteMod = 100) =>
        Math.Max(baselineMs * speedMod / 1_000 * hasteMod / 100, MinGcdRecastMs);

    /// <summary>按服务器 10ms 截断规则向下舍入复唱时间（返回秒，对应 <c>ActionSpeed.Round</c>）。</summary>
    public static float RoundRecastTo10MsSec(int ms) => (ms / 10) * 0.01f;

    /// <summary>按服务器 10ms 截断规则向下舍入复唱时间（返回毫秒）。</summary>
    public static int RoundRecastTo10Ms(int ms) => (ms / 10) * 10;

    /// <summary>计算指定等级与加速系数下的原始整数 GCD 复唱（毫秒，含 1500ms 下限）。</summary>
    public static int GcdRawMs(int speedStat, int hasteStat, int level, int baselineMs = 2_500) =>
        AdjustRecastMs(baselineMs, SpeedStatToModifier(speedStat, level), hasteStat);

    /// <summary>计算指定等级与加速系数下经服务器 10ms 截断的 GCD 复唱（秒）。</summary>
    public static float GcdRoundedSec(int speedStat, int hasteStat, int level, int baselineMs = 2_500) =>
        RoundRecastTo10MsSec(GcdRawMs(speedStat, hasteStat, level, baselineMs));

    /// <summary>按满级技能速度算 GCD 基准时长（毫秒）。<paramref name="skillSpeed"/> 是面板总值，不是加成。</summary>
    public static float GcdMsForSkillSpeed(uint skillSpeed) => SpeedScaledMs(GcdRecastMs, skillSpeed);

    /// <summary>按满级咏唱速度缩放一个读条时长（毫秒）。</summary>
    public static float CastMsForSpellSpeed(float baseCastMs, uint spellSpeed) => SpeedScaledMs(baseCastMs, spellSpeed);

    /// <summary>满级速度公式的公共部分：`base * (1000 + ceil(130*(420-speed)/2780)) / 1000`，向下取整到毫秒。</summary>
    public static float SpeedScaledMs(float baseMs, uint speed)
    {
        var delta = (int)Math.Ceiling(130.0 * (Level100BaseSkillSpeed - (double)speed) / Level100SpeedDivisor);
        return MathF.Floor(baseMs * (1000 + delta) / 1000f);
    }
}
