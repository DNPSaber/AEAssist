using System.Diagnostics.CodeAnalysis;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>
/// 黑魔法师第 2 层栈上只读调参向量（21 个连续/无量纲策略参数）：
/// 前 18 维兼容历史 Route B 基线，末尾扩展终战微搜索深度与可控非标星灵移位/短火爆发对齐阈值；
/// 暴露 <see cref="ParameterNames"/> 与 <see cref="DefaultValues"/> 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 反射读取。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker parameter override seam; initialized once before combat enable on the framework thread.")]
internal readonly struct BlackMageTuning
{
    public const int ParameterCount = 21;

    /// <summary>调参参数名表（与 <see cref="DefaultValues"/> 及 <see cref="SetValues"/> 索引严格一一对应）。</summary>
    public static readonly string[] ParameterNames =
    [
        "CycleBaselinePotencyPerGcd",
        "FirestarterTransitionBonus",
        "WindowSafetyMarginMs",
        "InstantFinisherWindowSlackMs",
        "HoldPolyForImminentBurstGcds",
        "PolyOvercapWindowGcds",
        "AmpSoonWindowGcds",
        "PolyDowntimeDumpMaxMs",
        "ThunderRefreshGcdMult",
        "ThunderMinSurviveSingleMs",
        "DeferThunderForFlareStarGcds",
        "MoveThunderMaxRemainingMs",
        "LeyLinesCapGuardMs",
        "LeyLinesMinUsefulFireGcds",
        "LeyLinesSpareChargeSlackMs",
        "LeyLinesEndFightDumpMs",
        "TripleCapGuardGcds",
        "PotionExpectedInMaxMs",
        "EndgameSearchMaxGcds",
        "NonStandardTransposeMinGainPotency",
        "ShortFireBurstAlignmentSlackGcds",
    ];

    /// <summary>默认调参向量（21 维，供优化工具链与回退使用）。</summary>
    public static readonly double[] DefaultValues =
    [
        536.0,
        260.0,
        150.0,
        250.0,
        0.0,
        2.8,
        2.6,
        15_000.0,
        1.15,
        17_400.0,
        2.45,
        12_000.0,
        12_600.0,
        4.0,
        6_800.0,
        19_000.0,
        3.0,
        2_500.0,
        6.0,
        40.0,
        2.5,
    ];

    public readonly double CycleBaselinePotencyPerGcd;
    public readonly double FirestarterTransitionBonus;
    public readonly double WindowSafetyMarginMs;
    public readonly double InstantFinisherWindowSlackMs;
    public readonly double HoldPolyForImminentBurstGcds;
    public readonly double PolyOvercapWindowGcds;
    public readonly double AmpSoonWindowGcds;
    public readonly double PolyDowntimeDumpMaxMs;
    public readonly double ThunderRefreshGcdMult;
    public readonly double ThunderMinSurviveSingleMs;
    public readonly double DeferThunderForFlareStarGcds;
    public readonly double MoveThunderMaxRemainingMs;
    public readonly double LeyLinesCapGuardMs;
    public readonly double LeyLinesMinUsefulFireGcds;
    public readonly double LeyLinesSpareChargeSlackMs;
    public readonly double LeyLinesEndFightDumpMs;
    public readonly double TripleCapGuardGcds;
    public readonly double PotionExpectedInMaxMs;
    public readonly double EndgameSearchMaxGcds;
    public readonly double NonStandardTransposeMinGainPotency;
    public readonly double ShortFireBurstAlignmentSlackGcds;

    /// <summary>构造黑魔法师 21 维策略调参快照。</summary>
    public BlackMageTuning(
        double cycleBaselinePotencyPerGcd,
        double firestarterTransitionBonus,
        double windowSafetyMarginMs,
        double instantFinisherWindowSlackMs,
        double holdPolyForImminentBurstGcds,
        double polyOvercapWindowGcds,
        double ampSoonWindowGcds,
        double polyDowntimeDumpMaxMs,
        double thunderRefreshGcdMult,
        double thunderMinSurviveSingleMs,
        double deferThunderForFlareStarGcds,
        double moveThunderMaxRemainingMs,
        double leyLinesCapGuardMs,
        double leyLinesMinUsefulFireGcds,
        double leyLinesSpareChargeSlackMs,
        double leyLinesEndFightDumpMs,
        double tripleCapGuardGcds,
        double potionExpectedInMaxMs,
        double endgameSearchMaxGcds = 6.0,
        double nonStandardTransposeMinGainPotency = 40.0,
        double shortFireBurstAlignmentSlackGcds = 2.5)
    {
        CycleBaselinePotencyPerGcd = cycleBaselinePotencyPerGcd;
        FirestarterTransitionBonus = firestarterTransitionBonus;
        WindowSafetyMarginMs = windowSafetyMarginMs;
        InstantFinisherWindowSlackMs = instantFinisherWindowSlackMs;
        HoldPolyForImminentBurstGcds = holdPolyForImminentBurstGcds;
        PolyOvercapWindowGcds = polyOvercapWindowGcds;
        AmpSoonWindowGcds = ampSoonWindowGcds;
        PolyDowntimeDumpMaxMs = polyDowntimeDumpMaxMs;
        ThunderRefreshGcdMult = thunderRefreshGcdMult;
        ThunderMinSurviveSingleMs = thunderMinSurviveSingleMs;
        DeferThunderForFlareStarGcds = deferThunderForFlareStarGcds;
        MoveThunderMaxRemainingMs = moveThunderMaxRemainingMs;
        LeyLinesCapGuardMs = leyLinesCapGuardMs;
        LeyLinesMinUsefulFireGcds = leyLinesMinUsefulFireGcds;
        LeyLinesSpareChargeSlackMs = leyLinesSpareChargeSlackMs;
        LeyLinesEndFightDumpMs = leyLinesEndFightDumpMs;
        TripleCapGuardGcds = tripleCapGuardGcds;
        PotionExpectedInMaxMs = potionExpectedInMaxMs;
        EndgameSearchMaxGcds = endgameSearchMaxGcds;
        NonStandardTransposeMinGainPotency = nonStandardTransposeMinGainPotency;
        ShortFireBurstAlignmentSlackGcds = shortFireBurstAlignmentSlackGcds;
    }

    /// <summary>默认基线参数向量（Route B 参数寻优 + Layer 2++ 终战微搜索/非标对齐基线）。</summary>
    public static readonly BlackMageTuning Default = new(
        cycleBaselinePotencyPerGcd: 536.0,
        firestarterTransitionBonus: 260.0,
        windowSafetyMarginMs: 150.0,
        instantFinisherWindowSlackMs: 250.0,
        holdPolyForImminentBurstGcds: 0.0,
        polyOvercapWindowGcds: 2.8,
        ampSoonWindowGcds: 2.6,
        polyDowntimeDumpMaxMs: 15_000.0,
        thunderRefreshGcdMult: 1.15,
        thunderMinSurviveSingleMs: 17_400.0,
        deferThunderForFlareStarGcds: 2.45,
        moveThunderMaxRemainingMs: 12_000.0,
        leyLinesCapGuardMs: 12_600.0,
        leyLinesMinUsefulFireGcds: 4.0,
        leyLinesSpareChargeSlackMs: 6_800.0,
        leyLinesEndFightDumpMs: 19_000.0,
        tripleCapGuardGcds: 3.0,
        potionExpectedInMaxMs: 2_500.0,
        endgameSearchMaxGcds: 6.0,
        nonStandardTransposeMinGainPotency: 40.0,
        shortFireBurstAlignmentSlackGcds: 2.5);

    /// <summary>当前生效的参数配置（默认等于 <see cref="Default"/>）。</summary>
    internal static BlackMageTuning Active = Default;

    /// <summary>使用调参数值数组更新当前生效参数（缺省元素回退至 <see cref="Default"/>）。</summary>
    public static void SetValues(double[] values)
    {
        if (values is null || values.Length == 0)
        {
            Active = Default;
            return;
        }

        Active = new BlackMageTuning(
            values.Length > 0 ? values[0] : Default.CycleBaselinePotencyPerGcd,
            values.Length > 1 ? values[1] : Default.FirestarterTransitionBonus,
            values.Length > 2 ? values[2] : Default.WindowSafetyMarginMs,
            values.Length > 3 ? values[3] : Default.InstantFinisherWindowSlackMs,
            values.Length > 4 ? values[4] : Default.HoldPolyForImminentBurstGcds,
            values.Length > 5 ? values[5] : Default.PolyOvercapWindowGcds,
            values.Length > 6 ? values[6] : Default.AmpSoonWindowGcds,
            values.Length > 7 ? values[7] : Default.PolyDowntimeDumpMaxMs,
            values.Length > 8 ? values[8] : Default.ThunderRefreshGcdMult,
            values.Length > 9 ? values[9] : Default.ThunderMinSurviveSingleMs,
            values.Length > 10 ? values[10] : Default.DeferThunderForFlareStarGcds,
            values.Length > 11 ? values[11] : Default.MoveThunderMaxRemainingMs,
            values.Length > 12 ? values[12] : Default.LeyLinesCapGuardMs,
            values.Length > 13 ? values[13] : Default.LeyLinesMinUsefulFireGcds,
            values.Length > 14 ? values[14] : Default.LeyLinesSpareChargeSlackMs,
            values.Length > 15 ? values[15] : Default.LeyLinesEndFightDumpMs,
            values.Length > 16 ? values[16] : Default.TripleCapGuardGcds,
            values.Length > 17 ? values[17] : Default.PotionExpectedInMaxMs,
            values.Length > 18 ? values[18] : Default.EndgameSearchMaxGcds,
            values.Length > 19 ? values[19] : Default.NonStandardTransposeMinGainPotency,
            values.Length > 20 ? values[20] : Default.ShortFireBurstAlignmentSlackGcds);
    }

    /// <summary>重置当前生效参数为默认基线。</summary>
    public static void ResetToDefault() => Active = Default;
}
