using System.Diagnostics.CodeAnalysis;

namespace AEAssist.ACR.DancerAI;

/// <summary>
/// 舞者栈上只读调参向量（16 个连续/阈值策略参数）：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 在零堆分配前提下做坐标搜索与演化调参。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker parameter override seam; initialized once before combat enable on the framework thread.")]
internal readonly struct DancerTuning
{
    public const int ParameterCount = 16;

    /// <summary>参数名称表（与 <see cref="DefaultValues"/> 及 <see cref="SetValues"/> 索引一一对应）。</summary>
    public static readonly string[] ParameterNames =
    [
        "UrgentProcMs",
        "ComboUrgentMs",
        "StandardHoldBeforeTechBufferMs",
        "TechMinRemainingMs",
        "DowntimeDanceHoldMs",
        "DowntimeDumpMs",
        "FightEndDumpMs",
        "EspritSpendOutsideBurst",
        "FlourishHoldBeforeTechMs",
        "FinishingMoveHoldTechMs",
        "LastDanceTechHoldMs",
        "FanDanceFourHoldTechMs",
        "PotionPreTechMs",
        "AllyBuffWaitTechMaxMs",
        "StandardFinishSafetyMs",
        "PreTechEspritHoldMs",
    ];

    public readonly double UrgentProcMs;
    public readonly double ComboUrgentMs;
    public readonly double StandardHoldBeforeTechBufferMs;
    public readonly double TechMinRemainingMs;
    public readonly double DowntimeDanceHoldMs;
    public readonly double DowntimeDumpMs;
    public readonly double FightEndDumpMs;
    public readonly double EspritSpendOutsideBurst;
    public readonly double FlourishHoldBeforeTechMs;
    public readonly double FinishingMoveHoldTechMs;
    public readonly double LastDanceTechHoldMs;
    public readonly double FanDanceFourHoldTechMs;
    public readonly double PotionPreTechMs;
    public readonly double AllyBuffWaitTechMaxMs;
    public readonly double StandardFinishSafetyMs;
    public readonly double PreTechEspritHoldMs;

    /// <summary>构造舞者 16 维策略调参快照。</summary>
    public DancerTuning(
        double urgentProcMs,
        double comboUrgentMs,
        double standardHoldBeforeTechBufferMs,
        double techMinRemainingMs,
        double downtimeDanceHoldMs,
        double downtimeDumpMs,
        double fightEndDumpMs,
        double espritSpendOutsideBurst,
        double flourishHoldBeforeTechMs,
        double finishingMoveHoldTechMs,
        double lastDanceTechHoldMs,
        double fanDanceFourHoldTechMs,
        double potionPreTechMs,
        double allyBuffWaitTechMaxMs,
        double standardFinishSafetyMs,
        double preTechEspritHoldMs)
    {
        UrgentProcMs = urgentProcMs;
        ComboUrgentMs = comboUrgentMs;
        StandardHoldBeforeTechBufferMs = standardHoldBeforeTechBufferMs;
        TechMinRemainingMs = techMinRemainingMs;
        DowntimeDanceHoldMs = downtimeDanceHoldMs;
        DowntimeDumpMs = downtimeDumpMs;
        FightEndDumpMs = fightEndDumpMs;
        EspritSpendOutsideBurst = espritSpendOutsideBurst;
        FlourishHoldBeforeTechMs = flourishHoldBeforeTechMs;
        FinishingMoveHoldTechMs = finishingMoveHoldTechMs;
        LastDanceTechHoldMs = lastDanceTechHoldMs;
        FanDanceFourHoldTechMs = fanDanceFourHoldTechMs;
        PotionPreTechMs = potionPreTechMs;
        AllyBuffWaitTechMaxMs = allyBuffWaitTechMaxMs;
        StandardFinishSafetyMs = standardFinishSafetyMs;
        PreTechEspritHoldMs = preTechEspritHoldMs;
    }

    /// <summary>默认基线参数向量。</summary>
    // 小舞和结束动作默认只留实际占用时间。双色收尾需 3.5 秒，另留 3 秒停手余量。
    public static readonly DancerTuning Default = new(
        urgentProcMs: 4_500.0,
        comboUrgentMs: 4_500.0,
        standardHoldBeforeTechBufferMs: 0.0,
        techMinRemainingMs: 12_000.0,
        downtimeDanceHoldMs: 14_000.0,
        downtimeDumpMs: 5_000.0,
        fightEndDumpMs: 12_000.0,
        espritSpendOutsideBurst: 80.0,
        flourishHoldBeforeTechMs: 4_500.0,
        finishingMoveHoldTechMs: 0.0,
        lastDanceTechHoldMs: 12_000.0,
        fanDanceFourHoldTechMs: 10_000.0,
        potionPreTechMs: 4_500.0,
        allyBuffWaitTechMaxMs: 4_500.0,
        standardFinishSafetyMs: 3_000.0,
        preTechEspritHoldMs: 30_000.0);

    /// <summary>默认参数数值向量（供 <c>AcrOptimizationRegistry</c> 反射读取）。</summary>
    public static readonly double[] DefaultValues =
    [
        Default.UrgentProcMs,
        Default.ComboUrgentMs,
        Default.StandardHoldBeforeTechBufferMs,
        Default.TechMinRemainingMs,
        Default.DowntimeDanceHoldMs,
        Default.DowntimeDumpMs,
        Default.FightEndDumpMs,
        Default.EspritSpendOutsideBurst,
        Default.FlourishHoldBeforeTechMs,
        Default.FinishingMoveHoldTechMs,
        Default.LastDanceTechHoldMs,
        Default.FanDanceFourHoldTechMs,
        Default.PotionPreTechMs,
        Default.AllyBuffWaitTechMaxMs,
        Default.StandardFinishSafetyMs,
        Default.PreTechEspritHoldMs,
    ];

    /// <summary>当前生效的参数配置（默认等于 <see cref="Default"/>）。</summary>
    internal static DancerTuning Active = Default;

    /// <summary>使用 16 维数值数组更新当前生效参数（缺省元素回退至 <see cref="Default"/>）。</summary>
    public static void SetValues(double[] values)
    {
        if (values is null || values.Length == 0)
        {
            Active = Default;
            return;
        }

        Active = new DancerTuning(
            values.Length > 0 ? values[0] : Default.UrgentProcMs,
            values.Length > 1 ? values[1] : Default.ComboUrgentMs,
            values.Length > 2 ? values[2] : Default.StandardHoldBeforeTechBufferMs,
            values.Length > 3 ? values[3] : Default.TechMinRemainingMs,
            values.Length > 4 ? values[4] : Default.DowntimeDanceHoldMs,
            values.Length > 5 ? values[5] : Default.DowntimeDumpMs,
            values.Length > 6 ? values[6] : Default.FightEndDumpMs,
            values.Length > 7 ? values[7] : Default.EspritSpendOutsideBurst,
            values.Length > 8 ? values[8] : Default.FlourishHoldBeforeTechMs,
            values.Length > 9 ? values[9] : Default.FinishingMoveHoldTechMs,
            values.Length > 10 ? values[10] : Default.LastDanceTechHoldMs,
            values.Length > 11 ? values[11] : Default.FanDanceFourHoldTechMs,
            values.Length > 12 ? values[12] : Default.PotionPreTechMs,
            values.Length > 13 ? values[13] : Default.AllyBuffWaitTechMaxMs,
            values.Length > 14 ? values[14] : Default.StandardFinishSafetyMs,
            values.Length > 15 ? values[15] : Default.PreTechEspritHoldMs);
    }

    /// <summary>重置当前生效参数为默认基线。</summary>
    public static void ResetToDefault() => Active = Default;
}
