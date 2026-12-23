using System.Diagnostics.CodeAnalysis;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>
/// 黑魔法师第 2 层栈上只读调参向量（28 个连续/无量纲策略参数）：
/// 前 18 维兼容历史 Route B 基线，18–20 维为终战微搜索与非标星灵阈值，21–27 维为稳健档 CVaR 预留与魔纹/以太步机动参数；
/// 暴露 <see cref="ParameterNames"/> 与 <see cref="DefaultValues"/> 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 反射读取。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker parameter override seam; initialized once before combat enable on the framework thread.")]
internal readonly struct BlackMageTuning
{
    public const int ParameterCount = 28;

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
        "StochasticCvarAlpha",
        "StochasticMaxReserveInstants",
        "LeyLinesMinDwellProb",
        "RetraceMinRemainingMs",
        "RetraceDisplacedConfirmMs",
        "AetherialManipMinGainYalms",
        "BetweenTheLinesMinRemainingMs",
    ];

    /// <summary>默认调参向量（28 维，供优化工具链与回退使用；末尾 7 维采用稳健档默认值）。</summary>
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
        0.70,
        4.0,
        0.65,
        6_000.0,
        2_000.0,
        6.0,
        3_000.0,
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
    public readonly double StochasticCvarAlpha;
    public readonly double StochasticMaxReserveInstants;
    public readonly double LeyLinesMinDwellProb;
    public readonly double RetraceMinRemainingMs;
    public readonly double RetraceDisplacedConfirmMs;
    public readonly double AetherialManipMinGainYalms;
    public readonly double BetweenTheLinesMinRemainingMs;

    /// <summary>构造黑魔法师 28 维策略调参快照。</summary>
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
        double shortFireBurstAlignmentSlackGcds = 2.5,
        double stochasticCvarAlpha = 0.70,
        double stochasticMaxReserveInstants = 4.0,
        double leyLinesMinDwellProb = 0.65,
        double retraceMinRemainingMs = 6_000.0,
        double retraceDisplacedConfirmMs = 2_000.0,
        double aetherialManipMinGainYalms = 6.0,
        double betweenTheLinesMinRemainingMs = 3_000.0)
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
        StochasticCvarAlpha = stochasticCvarAlpha;
        StochasticMaxReserveInstants = stochasticMaxReserveInstants;
        LeyLinesMinDwellProb = leyLinesMinDwellProb;
        RetraceMinRemainingMs = retraceMinRemainingMs;
        RetraceDisplacedConfirmMs = retraceDisplacedConfirmMs;
        AetherialManipMinGainYalms = aetherialManipMinGainYalms;
        BetweenTheLinesMinRemainingMs = betweenTheLinesMinRemainingMs;
    }

    /// <summary>默认基线参数向量（Route B 参数寻优 + Layer 2++ 终战微搜索 + 稳健档炮台机动基线）。</summary>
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
        shortFireBurstAlignmentSlackGcds: 2.5,
        stochasticCvarAlpha: 0.70,
        stochasticMaxReserveInstants: 4.0,
        leyLinesMinDwellProb: 0.65,
        retraceMinRemainingMs: 6_000.0,
        retraceDisplacedConfirmMs: 2_000.0,
        aetherialManipMinGainYalms: 6.0,
        betweenTheLinesMinRemainingMs: 3_000.0);

    /// <summary>当前生效的参数配置（默认等于 <see cref="Default"/>）。</summary>
    internal static BlackMageTuning Active = Default;

    /// <summary>使用调参数值数组更新当前生效参数（兼容 18/21 维历史向量，缺省尾部元素回退至 <see cref="DefaultValues"/>）。</summary>
    public static void SetValues(double[] values)
    {
        if (values is null || values.Length == 0)
        {
            Active = Default;
            return;
        }

        Active = new BlackMageTuning(
            values.Length > 0 ? values[0] : DefaultValues[0],
            values.Length > 1 ? values[1] : DefaultValues[1],
            values.Length > 2 ? values[2] : DefaultValues[2],
            values.Length > 3 ? values[3] : DefaultValues[3],
            values.Length > 4 ? values[4] : DefaultValues[4],
            values.Length > 5 ? values[5] : DefaultValues[5],
            values.Length > 6 ? values[6] : DefaultValues[6],
            values.Length > 7 ? values[7] : DefaultValues[7],
            values.Length > 8 ? values[8] : DefaultValues[8],
            values.Length > 9 ? values[9] : DefaultValues[9],
            values.Length > 10 ? values[10] : DefaultValues[10],
            values.Length > 11 ? values[11] : DefaultValues[11],
            values.Length > 12 ? values[12] : DefaultValues[12],
            values.Length > 13 ? values[13] : DefaultValues[13],
            values.Length > 14 ? values[14] : DefaultValues[14],
            values.Length > 15 ? values[15] : DefaultValues[15],
            values.Length > 16 ? values[16] : DefaultValues[16],
            values.Length > 17 ? values[17] : DefaultValues[17],
            values.Length > 18 ? values[18] : DefaultValues[18],
            values.Length > 19 ? values[19] : DefaultValues[19],
            values.Length > 20 ? values[20] : DefaultValues[20],
            values.Length > 21 ? values[21] : DefaultValues[21],
            values.Length > 22 ? values[22] : DefaultValues[22],
            values.Length > 23 ? values[23] : DefaultValues[23],
            values.Length > 24 ? values[24] : DefaultValues[24],
            values.Length > 25 ? values[25] : DefaultValues[25],
            values.Length > 26 ? values[26] : DefaultValues[26],
            values.Length > 27 ? values[27] : DefaultValues[27]);
    }

    /// <summary>重置当前生效参数为默认基线。</summary>
    public static void ResetToDefault() => Active = Default;
}
