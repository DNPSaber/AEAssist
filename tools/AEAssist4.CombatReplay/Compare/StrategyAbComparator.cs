using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay;

/// <summary>多攻略或跨视角 A/B 对比量化差异报告。</summary>
public sealed class StrategyAbComparisonReport
{
    /// <summary>被测战斗唯一标识。</summary>
    [JsonPropertyName("fightKey")]
    public string FightKey { get; init; } = string.Empty;

    /// <summary>被测机制模块键名。</summary>
    [JsonPropertyName("moduleKey")]
    public string ModuleKey { get; init; } = string.Empty;

    /// <summary>方案 A 标签。</summary>
    [JsonPropertyName("labelA")]
    public string LabelA { get; init; } = "A";

    /// <summary>方案 B 标签。</summary>
    [JsonPropertyName("labelB")]
    public string LabelB { get; init; } = "B";

    /// <summary>可规避受击差（B - A，负值表示 B 更优）。</summary>
    [JsonPropertyName("avoidableHitsDelta")]
    public int AvoidableHitsDelta { get; init; }

    /// <summary>不可规避受击差（B - A）。</summary>
    [JsonPropertyName("unavoidableHitsDelta")]
    public int UnavoidableHitsDelta { get; init; }

    /// <summary>近战离开输出圈时长差（B - A 秒，负值表示 B 近战保持率更优）。</summary>
    [JsonPropertyName("meleeOutOfRangeSecDelta")]
    public double MeleeOutOfRangeSecDelta { get; init; }

    /// <summary>近战输出圈保持率差（B - A，正值表示 B 更优）。</summary>
    [JsonPropertyName("meleeUptimeRatioDelta")]
    public double MeleeUptimeRatioDelta { get; init; }

    /// <summary>法系/治疗模拟打断次数差（B - A，负值表示 B 更优）。</summary>
    [JsonPropertyName("casterInterruptedDelta")]
    public int CasterInterruptedDelta { get; init; }

    /// <summary>累计移动距离差（B - A yalms，负值表示 B 移动更少）。</summary>
    [JsonPropertyName("totalMoveDistanceDeltaYalms")]
    public double TotalMoveDistanceDeltaYalms { get; init; }

    /// <summary>最小时间安全余量差（B - A 毫秒，正值表示 B 更充裕）。</summary>
    [JsonPropertyName("minSafetyMarginMsDelta")]
    public double MinSafetyMarginMsDelta { get; init; }

    /// <summary>最小空间安全余量差（B - A yalms，正值表示 B 更充裕）。</summary>
    [JsonPropertyName("minSafetyMarginYalmsDelta")]
    public float MinSafetyMarginYalmsDelta { get; init; }

    /// <summary>脚本单帧平均耗时差（B - A 微秒）。</summary>
    [JsonPropertyName("avgScriptFrameUsDelta")]
    public double AvgScriptFrameUsDelta { get; init; }

    /// <summary>胜出方（<c>A</c> / <c>B</c> / <c>Tie</c>）。</summary>
    [JsonPropertyName("winner")]
    public string Winner { get; init; } = "Tie";

    /// <summary>胜出判据码（纯 ASCII）。</summary>
    [JsonPropertyName("winnerReasonCode")]
    public string WinnerReasonCode { get; init; } = "equal";

    /// <summary>方案 A 完整回放报告。</summary>
    [JsonPropertyName("reportA")]
    public CombatReplayReport ReportA { get; init; } = new();

    /// <summary>方案 B 完整回放报告。</summary>
    [JsonPropertyName("reportB")]
    public CombatReplayReport ReportB { get; init; } = new();
}

/// <summary>
/// 多攻略 / 多视角 A/B 对比器：
/// 对同一场 FFLogs 战报分别以两套配置（不同攻略预设、不同小队站位视角或不同扰动条件）运行闭环仿真，
/// 产出确定性的量化差异与胜出判定。
/// </summary>
public sealed class StrategyAbComparator
{
    private readonly FflogsCombatReplayRunner _runner;

    /// <summary>构造多攻略 A/B 对比器。</summary>
    public StrategyAbComparator(FflogsCombatReplayRunner? runner = null)
    {
        _runner = runner ?? new FflogsCombatReplayRunner();
    }

    /// <summary>执行两套配置的闭环回放并产出结构化 A/B 差异报告。</summary>
    public StrategyAbComparisonReport Compare(
        ReplayFightTimeline timeline,
        CombatReplayOptions optionsA,
        CombatReplayOptions optionsB,
        string? labelA = null,
        string? labelB = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(optionsA);
        ArgumentNullException.ThrowIfNull(optionsB);

        var reportA = _runner.Run(timeline, optionsA);
        var reportB = _runner.Run(timeline, optionsB);
        return BuildReport(reportA, reportB, labelA, labelB);
    }

    /// <summary>基于两份已完成的回放报告直接构建结构化 A/B 差异报告。</summary>
    public static StrategyAbComparisonReport BuildReport(
        CombatReplayReport reportA,
        CombatReplayReport reportB,
        string? labelA = null,
        string? labelB = null)
    {
        ArgumentNullException.ThrowIfNull(reportA);
        ArgumentNullException.ThrowIfNull(reportB);

        var mA = reportA.Metrics;
        var mB = reportB.Metrics;
        var (winner, reason) = DetermineWinner(mA, mB);

        return new StrategyAbComparisonReport
        {
            FightKey = reportA.FightKey,
            ModuleKey = reportA.ModuleKey,
            LabelA = string.IsNullOrWhiteSpace(labelA) ? $"{reportA.StrategyPresetId}:{reportA.PerspectivePosition}" : labelA!,
            LabelB = string.IsNullOrWhiteSpace(labelB) ? $"{reportB.StrategyPresetId}:{reportB.PerspectivePosition}" : labelB!,
            AvoidableHitsDelta = mB.AvoidableHits - mA.AvoidableHits,
            UnavoidableHitsDelta = mB.UnavoidableHits - mA.UnavoidableHits,
            MeleeOutOfRangeSecDelta = Math.Round(mB.MeleeOutOfRangeSec - mA.MeleeOutOfRangeSec, 4),
            MeleeUptimeRatioDelta = Math.Round(mB.MeleeUptimeRatio - mA.MeleeUptimeRatio, 4),
            CasterInterruptedDelta = mB.CasterInterruptedCount - mA.CasterInterruptedCount,
            TotalMoveDistanceDeltaYalms = Math.Round(mB.TotalMoveDistanceYalms - mA.TotalMoveDistanceYalms, 4),
            MinSafetyMarginMsDelta = Math.Round(mB.MinSafetyMarginMs - mA.MinSafetyMarginMs, 2),
            MinSafetyMarginYalmsDelta = MathF.Round(mB.MinSafetyMarginYalms - mA.MinSafetyMarginYalms, 4),
            AvgScriptFrameUsDelta = Math.Round(mB.AvgScriptFrameUs - mA.AvgScriptFrameUs, 2),
            Winner = winner,
            WinnerReasonCode = reason,
            ReportA = reportA,
            ReportB = reportB,
        };
    }

    private static (string Winner, string Reason) DetermineWinner(CombatReplayMetrics a, CombatReplayMetrics b)
    {
        if (a.AvoidableHits != b.AvoidableHits)
            return a.AvoidableHits < b.AvoidableHits ? ("A", "fewer_avoidable_hits") : ("B", "fewer_avoidable_hits");

        if (a.SprintReservationViolations != b.SprintReservationViolations)
            return a.SprintReservationViolations < b.SprintReservationViolations ? ("A", "fewer_sprint_violations") : ("B", "fewer_sprint_violations");

        if (a.CasterInterruptedCount != b.CasterInterruptedCount)
            return a.CasterInterruptedCount < b.CasterInterruptedCount ? ("A", "fewer_caster_interrupts") : ("B", "fewer_caster_interrupts");

        var oorA = double.IsFinite(a.MeleeOutOfRangeSec);
        var oorB = double.IsFinite(b.MeleeOutOfRangeSec);
        if (oorA != oorB)
            return oorA ? ("A", "valid_melee_uptime") : ("B", "valid_melee_uptime");
        if (oorA && Math.Abs(a.MeleeOutOfRangeSec - b.MeleeOutOfRangeSec) > 0.05)
            return a.MeleeOutOfRangeSec < b.MeleeOutOfRangeSec ? ("A", "higher_melee_uptime") : ("B", "higher_melee_uptime");

        var movA = double.IsFinite(a.TotalMoveDistanceYalms);
        var movB = double.IsFinite(b.TotalMoveDistanceYalms);
        if (movA != movB)
            return movA ? ("A", "valid_movement") : ("B", "valid_movement");
        if (movA && Math.Abs(a.TotalMoveDistanceYalms - b.TotalMoveDistanceYalms) > 0.25)
            return a.TotalMoveDistanceYalms < b.TotalMoveDistanceYalms ? ("A", "less_movement") : ("B", "less_movement");

        var marA = float.IsFinite(a.MinSafetyMarginYalms);
        var marB = float.IsFinite(b.MinSafetyMarginYalms);
        if (marA != marB)
            return marA ? ("A", "valid_safety_margin") : ("B", "valid_safety_margin");
        if (marA && MathF.Abs(a.MinSafetyMarginYalms - b.MinSafetyMarginYalms) > 0.05f)
            return a.MinSafetyMarginYalms > b.MinSafetyMarginYalms ? ("A", "larger_safety_margin") : ("B", "larger_safety_margin");

        if (!oorA || !movA || !marA)
            return ("Tie", "invalid_metric");

        return ("Tie", "equal");
    }
}
