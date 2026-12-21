using System.Diagnostics.CodeAnalysis;

namespace AEAssist.ACR.MachinistAI;

/// <summary>
/// 机工士栈上只读调参向量（16 个连续/开关策略参数）：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 在零堆分配前提下做坐标搜索与演化调参。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker parameter override seam; initialized once before combat enable on the framework thread.")]
internal readonly struct MachinistTuning
{
    public const int ParameterCount = 16;

    /// <summary>参数名称表（与 <see cref="DefaultValues"/> 及 <see cref="SetValues"/> 索引一一对应）。</summary>
    public static readonly string[] ParameterNames =
    [
        "WildfireHeatReserveMs",
        "DrillPoolWindowMs",
        "DrillNearCapMs",
        "ChargeShotPoolWindowMs",
        "TwoTargetChargeShotPoolWindowMs",
        "ChargeShotNearCapMs",
        "SupportLeadDeferMs",
        "ToolSupportDeferMaxMs",
        "QueenHoldForSupportMaxMs",
        "QueenMinBatteryInSupport",
        "QueenMinSupportLeftMs",
        "QueenEndDumpMs",
        "AbilityEndDumpMs",
        "BuffDriftWaitMaxMs",
        "OpenerDcCmPriorityMode",
        "ReassembleSupportDeferMs",
    ];

    public readonly double WildfireHeatReserveMs;
    public readonly double DrillPoolWindowMs;
    public readonly double DrillNearCapMs;
    public readonly double ChargeShotPoolWindowMs;
    public readonly double TwoTargetChargeShotPoolWindowMs;
    public readonly double ChargeShotNearCapMs;
    public readonly double SupportLeadDeferMs;
    public readonly double ToolSupportDeferMaxMs;
    public readonly double QueenHoldForSupportMaxMs;
    public readonly double QueenMinBatteryInSupport;
    public readonly double QueenMinSupportLeftMs;
    public readonly double QueenEndDumpMs;
    public readonly double AbilityEndDumpMs;
    public readonly double BuffDriftWaitMaxMs;
    public readonly double OpenerDcCmPriorityMode;
    public readonly double ReassembleSupportDeferMs;

    /// <summary>构造机工士 16 维策略调参快照。</summary>
    public MachinistTuning(
        double wildfireHeatReserveMs,
        double drillPoolWindowMs,
        double drillNearCapMs,
        double chargeShotPoolWindowMs,
        double twoTargetChargeShotPoolWindowMs,
        double chargeShotNearCapMs,
        double supportLeadDeferMs,
        double toolSupportDeferMaxMs,
        double queenHoldForSupportMaxMs,
        double queenMinBatteryInSupport,
        double queenMinSupportLeftMs,
        double queenEndDumpMs,
        double abilityEndDumpMs,
        double buffDriftWaitMaxMs,
        double openerDcCmPriorityMode,
        double reassembleSupportDeferMs)
    {
        WildfireHeatReserveMs = wildfireHeatReserveMs;
        DrillPoolWindowMs = drillPoolWindowMs;
        DrillNearCapMs = drillNearCapMs;
        ChargeShotPoolWindowMs = chargeShotPoolWindowMs;
        TwoTargetChargeShotPoolWindowMs = twoTargetChargeShotPoolWindowMs;
        ChargeShotNearCapMs = chargeShotNearCapMs;
        SupportLeadDeferMs = supportLeadDeferMs;
        ToolSupportDeferMaxMs = toolSupportDeferMaxMs;
        QueenHoldForSupportMaxMs = queenHoldForSupportMaxMs;
        QueenMinBatteryInSupport = queenMinBatteryInSupport;
        QueenMinSupportLeftMs = queenMinSupportLeftMs;
        QueenEndDumpMs = queenEndDumpMs;
        AbilityEndDumpMs = abilityEndDumpMs;
        BuffDriftWaitMaxMs = buffDriftWaitMaxMs;
        OpenerDcCmPriorityMode = openerDcCmPriorityMode;
        ReassembleSupportDeferMs = reassembleSupportDeferMs;
    }

    /// <summary>默认策略参数，供实战与 Route B 离线评估共用。</summary>
    public static readonly MachinistTuning Default = new(
        wildfireHeatReserveMs: 20_000.0,
        drillPoolWindowMs: 28_000.0,
        drillNearCapMs: 4_000.0,
        chargeShotPoolWindowMs: 30_000.0,
        twoTargetChargeShotPoolWindowMs: 50_000.0,
        chargeShotNearCapMs: 3_500.0,
        supportLeadDeferMs: 5_000.0,
        toolSupportDeferMaxMs: 2_500.0,
        queenHoldForSupportMaxMs: 16_000.0,
        queenMinBatteryInSupport: 80.0,
        queenMinSupportLeftMs: 6_000.0,
        queenEndDumpMs: 14_000.0,
        abilityEndDumpMs: 10_000.0,
        buffDriftWaitMaxMs: 9_000.0,
        openerDcCmPriorityMode: 1.0,
        reassembleSupportDeferMs: 4_000.0);

    /// <summary>默认参数数值向量（供 <c>AcrOptimizationRegistry</c> 反射读取）。</summary>
    public static readonly double[] DefaultValues =
    [
        Default.WildfireHeatReserveMs,
        Default.DrillPoolWindowMs,
        Default.DrillNearCapMs,
        Default.ChargeShotPoolWindowMs,
        Default.TwoTargetChargeShotPoolWindowMs,
        Default.ChargeShotNearCapMs,
        Default.SupportLeadDeferMs,
        Default.ToolSupportDeferMaxMs,
        Default.QueenHoldForSupportMaxMs,
        Default.QueenMinBatteryInSupport,
        Default.QueenMinSupportLeftMs,
        Default.QueenEndDumpMs,
        Default.AbilityEndDumpMs,
        Default.BuffDriftWaitMaxMs,
        Default.OpenerDcCmPriorityMode,
        Default.ReassembleSupportDeferMs,
    ];

    /// <summary>当前生效的参数配置（默认等于 <see cref="Default"/>）。</summary>
    internal static MachinistTuning Active = Default;

    /// <summary>使用 16 维数值数组更新当前生效参数（缺省元素回退至 <see cref="Default"/>）。</summary>
    public static void SetValues(double[] values)
    {
        if (values is null || values.Length == 0)
        {
            Active = Default;
            return;
        }

        Active = new MachinistTuning(
            values.Length > 0 ? values[0] : Default.WildfireHeatReserveMs,
            values.Length > 1 ? values[1] : Default.DrillPoolWindowMs,
            values.Length > 2 ? values[2] : Default.DrillNearCapMs,
            values.Length > 3 ? values[3] : Default.ChargeShotPoolWindowMs,
            values.Length > 4 ? values[4] : Default.TwoTargetChargeShotPoolWindowMs,
            values.Length > 5 ? values[5] : Default.ChargeShotNearCapMs,
            values.Length > 6 ? values[6] : Default.SupportLeadDeferMs,
            values.Length > 7 ? values[7] : Default.ToolSupportDeferMaxMs,
            values.Length > 8 ? values[8] : Default.QueenHoldForSupportMaxMs,
            values.Length > 9 ? values[9] : Default.QueenMinBatteryInSupport,
            values.Length > 10 ? values[10] : Default.QueenMinSupportLeftMs,
            values.Length > 11 ? values[11] : Default.QueenEndDumpMs,
            values.Length > 12 ? values[12] : Default.AbilityEndDumpMs,
            values.Length > 13 ? values[13] : Default.BuffDriftWaitMaxMs,
            values.Length > 14 ? values[14] : Default.OpenerDcCmPriorityMode,
            values.Length > 15 ? values[15] : Default.ReassembleSupportDeferMs);
    }

    /// <summary>重置当前生效参数为默认基线。</summary>
    public static void ResetToDefault() => Active = Default;
}
