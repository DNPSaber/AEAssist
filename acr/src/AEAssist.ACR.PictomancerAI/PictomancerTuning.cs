using System.Diagnostics.CodeAnalysis;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>
/// 绘灵法师栈上只读调参向量（22 个连续/开关策略参数）：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 在零堆分配前提下做坐标搜索与演化调参。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker parameter override seam; initialized once before combat enable on the framework thread.")]
internal readonly struct PictomancerTuning
{
    public const int ParameterCount = 22;

    /// <summary>参数名称表（与 <see cref="DefaultValues"/> 及 <see cref="SetValues"/> 索引一一对应）。</summary>
    public static readonly string[] ParameterNames =
    [
        "CreatureCapGuardMs",
        "CreatureOgcdCapGuardMs",
        "CreatureReserveMs",
        "PortraitReserveMs",
        "MadeenReserveMs",
        "WeaponReserveMs",
        "PaletteReserveMs",
        "CometReserveMs",
        "StarryLeadMs",
        "HammerHoldBeforeStarryMs",
        "HammerCapGuardMs",
        "HammerFillMinStarryCdMs",
        "UrgentProcMs",
        "FightEndPaintCutoffMs",
        "DowntimeDumpMs",
        "PotionPreStartMs",
        "PreStarryPaletteLeadMs",
        "HighBuffHoldStarryMinCdMs",
        "CometEarlyInStarryMode",
        "PrismBeforeSubtractiveInStarry",
        "LongMoveInstantThreshold",
        "SwiftMoveMaxPaintWithSubtractive",
    ];

    public readonly double CreatureCapGuardMs;
    public readonly double CreatureOgcdCapGuardMs;
    public readonly double CreatureReserveMs;
    public readonly double PortraitReserveMs;
    public readonly double MadeenReserveMs;
    public readonly double WeaponReserveMs;
    public readonly double PaletteReserveMs;
    public readonly double CometReserveMs;
    public readonly double StarryLeadMs;
    public readonly double HammerHoldBeforeStarryMs;
    public readonly double HammerCapGuardMs;
    public readonly double HammerFillMinStarryCdMs;
    public readonly double UrgentProcMs;
    public readonly double FightEndPaintCutoffMs;
    public readonly double DowntimeDumpMs;
    public readonly double PotionPreStartMs;
    public readonly double PreStarryPaletteLeadMs;
    public readonly double HighBuffHoldStarryMinCdMs;
    public readonly double CometEarlyInStarryMode;
    public readonly double PrismBeforeSubtractiveInStarry;
    public readonly double LongMoveInstantThreshold;
    public readonly double SwiftMoveMaxPaintWithSubtractive;

    /// <summary>构造绘灵法师 22 维策略调参快照。</summary>
    public PictomancerTuning(
        double creatureCapGuardMs,
        double creatureOgcdCapGuardMs,
        double creatureReserveMs,
        double portraitReserveMs,
        double madeenReserveMs,
        double weaponReserveMs,
        double paletteReserveMs,
        double cometReserveMs,
        double starryLeadMs,
        double hammerHoldBeforeStarryMs,
        double hammerCapGuardMs,
        double hammerFillMinStarryCdMs,
        double urgentProcMs,
        double fightEndPaintCutoffMs,
        double downtimeDumpMs,
        double potionPreStartMs,
        double preStarryPaletteLeadMs,
        double highBuffHoldStarryMinCdMs,
        double cometEarlyInStarryMode,
        double prismBeforeSubtractiveInStarry,
        double longMoveInstantThreshold,
        double swiftMoveMaxPaintWithSubtractive)
    {
        CreatureCapGuardMs = creatureCapGuardMs;
        CreatureOgcdCapGuardMs = creatureOgcdCapGuardMs;
        CreatureReserveMs = creatureReserveMs;
        PortraitReserveMs = portraitReserveMs;
        MadeenReserveMs = madeenReserveMs;
        WeaponReserveMs = weaponReserveMs;
        PaletteReserveMs = paletteReserveMs;
        CometReserveMs = cometReserveMs;
        StarryLeadMs = starryLeadMs;
        HammerHoldBeforeStarryMs = hammerHoldBeforeStarryMs;
        HammerCapGuardMs = hammerCapGuardMs;
        HammerFillMinStarryCdMs = hammerFillMinStarryCdMs;
        UrgentProcMs = urgentProcMs;
        FightEndPaintCutoffMs = fightEndPaintCutoffMs;
        DowntimeDumpMs = downtimeDumpMs;
        PotionPreStartMs = potionPreStartMs;
        PreStarryPaletteLeadMs = preStarryPaletteLeadMs;
        HighBuffHoldStarryMinCdMs = highBuffHoldStarryMinCdMs;
        CometEarlyInStarryMode = cometEarlyInStarryMode;
        PrismBeforeSubtractiveInStarry = prismBeforeSubtractiveInStarry;
        LongMoveInstantThreshold = longMoveInstantThreshold;
        SwiftMoveMaxPaintWithSubtractive = swiftMoveMaxPaintWithSubtractive;
    }

    /// <summary>默认基线参数向量（Route B 参数寻优 + 微前瞻调优收敛值）。</summary>
    public static readonly PictomancerTuning Default = new(
        creatureCapGuardMs: 11_000.0,
        creatureOgcdCapGuardMs: 4_500.0,
        creatureReserveMs: 28_000.0,
        portraitReserveMs: 48_000.0,
        madeenReserveMs: 72_000.0,
        weaponReserveMs: 13_000.0,
        paletteReserveMs: 22_000.0,
        cometReserveMs: 28_000.0,
        starryLeadMs: 12_000.0,
        hammerHoldBeforeStarryMs: 3_500.0,
        hammerCapGuardMs: 90_000.0,
        hammerFillMinStarryCdMs: 30_000.0,
        urgentProcMs: 4_500.0,
        fightEndPaintCutoffMs: 12_000.0,
        downtimeDumpMs: 4_500.0,
        potionPreStartMs: 2_500.0,
        preStarryPaletteLeadMs: 3_500.0,
        highBuffHoldStarryMinCdMs: 8_000.0,
        cometEarlyInStarryMode: 1.0,
        prismBeforeSubtractiveInStarry: 0.0,
        longMoveInstantThreshold: 1.0,
        swiftMoveMaxPaintWithSubtractive: 0.0);

    /// <summary>默认参数数值向量（供 <c>AcrOptimizationRegistry</c> 反射读取）。</summary>
    public static readonly double[] DefaultValues =
    [
        Default.CreatureCapGuardMs,
        Default.CreatureOgcdCapGuardMs,
        Default.CreatureReserveMs,
        Default.PortraitReserveMs,
        Default.MadeenReserveMs,
        Default.WeaponReserveMs,
        Default.PaletteReserveMs,
        Default.CometReserveMs,
        Default.StarryLeadMs,
        Default.HammerHoldBeforeStarryMs,
        Default.HammerCapGuardMs,
        Default.HammerFillMinStarryCdMs,
        Default.UrgentProcMs,
        Default.FightEndPaintCutoffMs,
        Default.DowntimeDumpMs,
        Default.PotionPreStartMs,
        Default.PreStarryPaletteLeadMs,
        Default.HighBuffHoldStarryMinCdMs,
        Default.CometEarlyInStarryMode,
        Default.PrismBeforeSubtractiveInStarry,
        Default.LongMoveInstantThreshold,
        Default.SwiftMoveMaxPaintWithSubtractive,
    ];

    /// <summary>当前生效的参数配置（默认等于 <see cref="Default"/>）。</summary>
    internal static PictomancerTuning Active = Default;

    /// <summary>使用 22 维数值数组更新当前生效参数（缺省元素回退至 <see cref="Default"/>）。</summary>
    public static void SetValues(double[] values)
    {
        if (values is null || values.Length == 0)
        {
            Active = Default;
            return;
        }

        Active = new PictomancerTuning(
            values.Length > 0 ? values[0] : Default.CreatureCapGuardMs,
            values.Length > 1 ? values[1] : Default.CreatureOgcdCapGuardMs,
            values.Length > 2 ? values[2] : Default.CreatureReserveMs,
            values.Length > 3 ? values[3] : Default.PortraitReserveMs,
            values.Length > 4 ? values[4] : Default.MadeenReserveMs,
            values.Length > 5 ? values[5] : Default.WeaponReserveMs,
            values.Length > 6 ? values[6] : Default.PaletteReserveMs,
            values.Length > 7 ? values[7] : Default.CometReserveMs,
            values.Length > 8 ? values[8] : Default.StarryLeadMs,
            values.Length > 9 ? values[9] : Default.HammerHoldBeforeStarryMs,
            values.Length > 10 ? values[10] : Default.HammerCapGuardMs,
            values.Length > 11 ? values[11] : Default.HammerFillMinStarryCdMs,
            values.Length > 12 ? values[12] : Default.UrgentProcMs,
            values.Length > 13 ? values[13] : Default.FightEndPaintCutoffMs,
            values.Length > 14 ? values[14] : Default.DowntimeDumpMs,
            values.Length > 15 ? values[15] : Default.PotionPreStartMs,
            values.Length > 16 ? values[16] : Default.PreStarryPaletteLeadMs,
            values.Length > 17 ? values[17] : Default.HighBuffHoldStarryMinCdMs,
            values.Length > 18 ? values[18] : Default.CometEarlyInStarryMode,
            values.Length > 19 ? values[19] : Default.PrismBeforeSubtractiveInStarry,
            values.Length > 20 ? values[20] : Default.LongMoveInstantThreshold,
            values.Length > 21 ? values[21] : Default.SwiftMoveMaxPaintWithSubtractive);
    }

    /// <summary>重置当前生效参数为默认基线。</summary>
    public static void ResetToDefault() => Active = Default;
}
