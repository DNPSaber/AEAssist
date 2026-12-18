using System.Diagnostics.CodeAnalysis;

namespace AEAssist.ACR.RedMageAI;

/// <summary>
/// 赤魔法师栈上只读调参向量（16 个连续/开关策略参数）：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 在零堆分配前提下做坐标搜索与演化调参。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker parameter override seam; initialized once before combat enable on the framework thread.")]
internal readonly struct RedMageTuning
{
    public const int ParameterCount = 16;

    /// <summary>参数名称表（与 <see cref="DefaultValues"/> 及 <see cref="SetValues"/> 索引一一对应）。</summary>
    public static readonly string[] ParameterNames =
    [
        "MeleeHoldWindowMs",
        "RepeatMeleeHoldMaxCdMs",
        "RepeatRebuildMarginMana",
        "DowntimeDumpMs",
        "ManaficationHighManaMax",
        "UrgentProcMs",
        "WeaveShiftDriftMs",
        "WeaveShiftAccelCapMs",
        "WeaveShiftSwiftMinEmboldenCdMs",
        "OpenerShortCdMode",
        "AccelCapGuardMs",
        "AccelEmboldenHoldMs",
        "SwiftUpgradeJoltMinEmboldenCdMs",
        "ChargeOvercapBufferMs",
        "FightEndDumpMs",
        "MoveInstantMode",
    ];

    public readonly double MeleeHoldWindowMs;
    public readonly double RepeatMeleeHoldMaxCdMs;
    public readonly double RepeatRebuildMarginMana;
    public readonly double DowntimeDumpMs;
    public readonly double ManaficationHighManaMax;
    public readonly double UrgentProcMs;
    public readonly double WeaveShiftDriftMs;
    public readonly double WeaveShiftAccelCapMs;
    public readonly double WeaveShiftSwiftMinEmboldenCdMs;
    public readonly double OpenerShortCdMode;
    public readonly double AccelCapGuardMs;
    public readonly double AccelEmboldenHoldMs;
    public readonly double SwiftUpgradeJoltMinEmboldenCdMs;
    public readonly double ChargeOvercapBufferMs;
    public readonly double FightEndDumpMs;
    public readonly double MoveInstantMode;

    /// <summary>构造赤魔法师 16 维策略调参快照。</summary>
    public RedMageTuning(
        double meleeHoldWindowMs,
        double repeatMeleeHoldMaxCdMs,
        double repeatRebuildMarginMana,
        double downtimeDumpMs,
        double manaficationHighManaMax,
        double urgentProcMs,
        double weaveShiftDriftMs,
        double weaveShiftAccelCapMs,
        double weaveShiftSwiftMinEmboldenCdMs,
        double openerShortCdMode,
        double accelCapGuardMs,
        double accelEmboldenHoldMs,
        double swiftUpgradeJoltMinEmboldenCdMs,
        double chargeOvercapBufferMs,
        double fightEndDumpMs,
        double moveInstantMode)
    {
        MeleeHoldWindowMs = meleeHoldWindowMs;
        RepeatMeleeHoldMaxCdMs = repeatMeleeHoldMaxCdMs;
        RepeatRebuildMarginMana = repeatRebuildMarginMana;
        DowntimeDumpMs = downtimeDumpMs;
        ManaficationHighManaMax = manaficationHighManaMax;
        UrgentProcMs = urgentProcMs;
        WeaveShiftDriftMs = weaveShiftDriftMs;
        WeaveShiftAccelCapMs = weaveShiftAccelCapMs;
        WeaveShiftSwiftMinEmboldenCdMs = weaveShiftSwiftMinEmboldenCdMs;
        OpenerShortCdMode = openerShortCdMode;
        AccelCapGuardMs = accelCapGuardMs;
        AccelEmboldenHoldMs = accelEmboldenHoldMs;
        SwiftUpgradeJoltMinEmboldenCdMs = swiftUpgradeJoltMinEmboldenCdMs;
        ChargeOvercapBufferMs = chargeOvercapBufferMs;
        FightEndDumpMs = fightEndDumpMs;
        MoveInstantMode = moveInstantMode;
    }

    /// <summary>默认基线参数向量。</summary>
    public static readonly RedMageTuning Default = new(
        meleeHoldWindowMs: 15_000.0,
        repeatMeleeHoldMaxCdMs: 40_000.0,
        repeatRebuildMarginMana: 8.0,
        downtimeDumpMs: 5_000.0,
        manaficationHighManaMax: 82.0,
        urgentProcMs: 4_500.0,
        weaveShiftDriftMs: 1_700.0,
        weaveShiftAccelCapMs: 0.0,
        weaveShiftSwiftMinEmboldenCdMs: 0.0,
        openerShortCdMode: 1.0,
        accelCapGuardMs: 5_000.0,
        accelEmboldenHoldMs: 8_000.0,
        swiftUpgradeJoltMinEmboldenCdMs: 42_000.0,
        chargeOvercapBufferMs: 5_000.0,
        fightEndDumpMs: 12_000.0,
        moveInstantMode: 1.0);

    /// <summary>默认参数数值向量（供 <c>AcrOptimizationRegistry</c> 反射读取）。</summary>
    public static readonly double[] DefaultValues =
    [
        Default.MeleeHoldWindowMs,
        Default.RepeatMeleeHoldMaxCdMs,
        Default.RepeatRebuildMarginMana,
        Default.DowntimeDumpMs,
        Default.ManaficationHighManaMax,
        Default.UrgentProcMs,
        Default.WeaveShiftDriftMs,
        Default.WeaveShiftAccelCapMs,
        Default.WeaveShiftSwiftMinEmboldenCdMs,
        Default.OpenerShortCdMode,
        Default.AccelCapGuardMs,
        Default.AccelEmboldenHoldMs,
        Default.SwiftUpgradeJoltMinEmboldenCdMs,
        Default.ChargeOvercapBufferMs,
        Default.FightEndDumpMs,
        Default.MoveInstantMode,
    ];

    /// <summary>当前生效的参数配置（默认等于 <see cref="Default"/>）。</summary>
    internal static RedMageTuning Active = Default;

    /// <summary>使用 16 维数值数组更新当前生效参数（缺省元素回退至 <see cref="Default"/>）。</summary>
    public static void SetValues(double[] values)
    {
        if (values is null || values.Length == 0)
        {
            Active = Default;
            return;
        }

        Active = new RedMageTuning(
            values.Length > 0 ? values[0] : Default.MeleeHoldWindowMs,
            values.Length > 1 ? values[1] : Default.RepeatMeleeHoldMaxCdMs,
            values.Length > 2 ? values[2] : Default.RepeatRebuildMarginMana,
            values.Length > 3 ? values[3] : Default.DowntimeDumpMs,
            values.Length > 4 ? values[4] : Default.ManaficationHighManaMax,
            values.Length > 5 ? values[5] : Default.UrgentProcMs,
            values.Length > 6 ? values[6] : Default.WeaveShiftDriftMs,
            values.Length > 7 ? values[7] : Default.WeaveShiftAccelCapMs,
            values.Length > 8 ? values[8] : Default.WeaveShiftSwiftMinEmboldenCdMs,
            values.Length > 9 ? values[9] : Default.OpenerShortCdMode,
            values.Length > 10 ? values[10] : Default.AccelCapGuardMs,
            values.Length > 11 ? values[11] : Default.AccelEmboldenHoldMs,
            values.Length > 12 ? values[12] : Default.SwiftUpgradeJoltMinEmboldenCdMs,
            values.Length > 13 ? values[13] : Default.ChargeOvercapBufferMs,
            values.Length > 14 ? values[14] : Default.FightEndDumpMs,
            values.Length > 15 ? values[15] : Default.MoveInstantMode);
    }

    /// <summary>重置当前生效参数为默认基线。</summary>
    public static void ResetToDefault() => Active = Default;
}
