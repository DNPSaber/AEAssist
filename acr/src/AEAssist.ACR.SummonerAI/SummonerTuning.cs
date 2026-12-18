using System.Diagnostics.CodeAnalysis;

namespace AEAssist.ACR.SummonerAI;

/// <summary>
/// 召唤师栈上只读调参向量（14 个连续/开关策略参数）：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 在零堆分配前提下做坐标搜索与演化调参。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker parameter override seam; initialized once before combat enable on the framework thread.")]
internal readonly struct SummonerTuning
{
    public const int ParameterCount = 14;

    /// <summary>参数名称表（与 <see cref="DefaultValues"/> 及 <see cref="SetValues"/> 索引一一对应）。</summary>
    public static readonly string[] ParameterNames =
    [
        "FightEndDumpMs",
        "DowntimeDumpMs",
        "UrgentProcMs",
        "UrgentAttunementMs",
        "DemiDowntimeHoldMs",
        "DemiWaitForSearingMaxMs",
        "PartyBurstHoldMaxMs",
        "BuffDriftWaitMaxMs",
        "AetherflowPoolMaxCdMs",
        "AetherflowEdCapGuardMs",
        "Ruin4EdDumpMs",
        "Ruin4InBuffPriorityMode",
        "SlipstreamMinWindowMs",
        "EndgameSearchMaxGcds",
    ];

    public readonly double FightEndDumpMs;
    public readonly double DowntimeDumpMs;
    public readonly double UrgentProcMs;
    public readonly double UrgentAttunementMs;
    public readonly double DemiDowntimeHoldMs;
    public readonly double DemiWaitForSearingMaxMs;
    public readonly double PartyBurstHoldMaxMs;
    public readonly double BuffDriftWaitMaxMs;
    public readonly double AetherflowPoolMaxCdMs;
    public readonly double AetherflowEdCapGuardMs;
    public readonly double Ruin4EdDumpMs;
    public readonly double Ruin4InBuffPriorityMode;
    public readonly double SlipstreamMinWindowMs;
    public readonly double EndgameSearchMaxGcds;

    /// <summary>构造召唤师 14 维策略调参快照。</summary>
    public SummonerTuning(
        double fightEndDumpMs,
        double downtimeDumpMs,
        double urgentProcMs,
        double urgentAttunementMs,
        double demiDowntimeHoldMs,
        double demiWaitForSearingMaxMs,
        double partyBurstHoldMaxMs,
        double buffDriftWaitMaxMs,
        double aetherflowPoolMaxCdMs,
        double aetherflowEdCapGuardMs,
        double ruin4EdDumpMs,
        double ruin4InBuffPriorityMode,
        double slipstreamMinWindowMs,
        double endgameSearchMaxGcds)
    {
        FightEndDumpMs = fightEndDumpMs;
        DowntimeDumpMs = downtimeDumpMs;
        UrgentProcMs = urgentProcMs;
        UrgentAttunementMs = urgentAttunementMs;
        DemiDowntimeHoldMs = demiDowntimeHoldMs;
        DemiWaitForSearingMaxMs = demiWaitForSearingMaxMs;
        PartyBurstHoldMaxMs = partyBurstHoldMaxMs;
        BuffDriftWaitMaxMs = buffDriftWaitMaxMs;
        AetherflowPoolMaxCdMs = aetherflowPoolMaxCdMs;
        AetherflowEdCapGuardMs = aetherflowEdCapGuardMs;
        Ruin4EdDumpMs = ruin4EdDumpMs;
        Ruin4InBuffPriorityMode = ruin4InBuffPriorityMode;
        SlipstreamMinWindowMs = slipstreamMinWindowMs;
        EndgameSearchMaxGcds = endgameSearchMaxGcds;
    }

    /// <summary>默认基线参数向量。</summary>
    public static readonly SummonerTuning Default = new(
        fightEndDumpMs: 12_000.0,
        downtimeDumpMs: 5_000.0,
        urgentProcMs: 4_500.0,
        urgentAttunementMs: 3_500.0,
        demiDowntimeHoldMs: 8_500.0,
        demiWaitForSearingMaxMs: 5_500.0,
        partyBurstHoldMaxMs: 5_500.0,
        buffDriftWaitMaxMs: 6_000.0,
        aetherflowPoolMaxCdMs: 65_000.0,
        aetherflowEdCapGuardMs: 2_500.0,
        ruin4EdDumpMs: 6_000.0,
        ruin4InBuffPriorityMode: 1.0,
        slipstreamMinWindowMs: 6_000.0,
        endgameSearchMaxGcds: 6.0);

    /// <summary>默认参数数值向量（供 <c>AcrOptimizationRegistry</c> 反射读取）。</summary>
    public static readonly double[] DefaultValues =
    [
        Default.FightEndDumpMs,
        Default.DowntimeDumpMs,
        Default.UrgentProcMs,
        Default.UrgentAttunementMs,
        Default.DemiDowntimeHoldMs,
        Default.DemiWaitForSearingMaxMs,
        Default.PartyBurstHoldMaxMs,
        Default.BuffDriftWaitMaxMs,
        Default.AetherflowPoolMaxCdMs,
        Default.AetherflowEdCapGuardMs,
        Default.Ruin4EdDumpMs,
        Default.Ruin4InBuffPriorityMode,
        Default.SlipstreamMinWindowMs,
        Default.EndgameSearchMaxGcds,
    ];

    /// <summary>当前生效的参数配置（默认等于 <see cref="Default"/>）。</summary>
    internal static SummonerTuning Active = Default;

    /// <summary>使用 14 维数值数组更新当前生效参数（缺省元素回退至 <see cref="Default"/>）。</summary>
    public static void SetValues(double[] values)
    {
        if (values is null || values.Length == 0)
        {
            Active = Default;
            return;
        }

        Active = new SummonerTuning(
            values.Length > 0 ? values[0] : Default.FightEndDumpMs,
            values.Length > 1 ? values[1] : Default.DowntimeDumpMs,
            values.Length > 2 ? values[2] : Default.UrgentProcMs,
            values.Length > 3 ? values[3] : Default.UrgentAttunementMs,
            values.Length > 4 ? values[4] : Default.DemiDowntimeHoldMs,
            values.Length > 5 ? values[5] : Default.DemiWaitForSearingMaxMs,
            values.Length > 6 ? values[6] : Default.PartyBurstHoldMaxMs,
            values.Length > 7 ? values[7] : Default.BuffDriftWaitMaxMs,
            values.Length > 8 ? values[8] : Default.AetherflowPoolMaxCdMs,
            values.Length > 9 ? values[9] : Default.AetherflowEdCapGuardMs,
            values.Length > 10 ? values[10] : Default.Ruin4EdDumpMs,
            values.Length > 11 ? values[11] : Default.Ruin4InBuffPriorityMode,
            values.Length > 12 ? values[12] : Default.SlipstreamMinWindowMs,
            values.Length > 13 ? values[13] : Default.EndgameSearchMaxGcds);
    }

    /// <summary>重置当前生效参数为默认基线。</summary>
    public static void ResetToDefault() => Active = Default;
}
