using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>
/// 四轴自动化评测门禁阈值配置：
/// 覆盖机制零失误、输出保持、极速转火、移动精简与位移收益四大终极目标的显式数值门禁。
/// </summary>
public sealed record FourAxisGateThresholds
{
    /// <summary>默认严格门禁配置（机制零失误硬约束 + 通用输出/转火/移动基线）。</summary>
    public static FourAxisGateThresholds Default => new();

    /// <summary>近战职业默认门禁配置（含近战超距与身位命中率门禁）。</summary>
    public static FourAxisGateThresholds MeleeDefault => new()
    {
        MinGcdUptimeRatio = 0.90,
        MaxInvoluntaryCastInterrupts = 0,
        MaxOutOfMeleeRangeRatio = 0.08,
        MinPositionalHitRate = 0.85,
        MaxOscillationRatio = 0.15,
    };

    /// <summary>坦克职业默认门禁配置（含近战超距门禁，不强求身位）。</summary>
    public static FourAxisGateThresholds TankDefault => new()
    {
        MinGcdUptimeRatio = 0.90,
        MaxInvoluntaryCastInterrupts = 0,
        MaxOutOfMeleeRangeRatio = 0.08,
        MinPositionalHitRate = 0.0,
        MaxOscillationRatio = 0.15,
    };

    /// <summary>法系读条职业默认门禁配置（严控非自愿断条，自动跳过近战超距）。</summary>
    public static FourAxisGateThresholds CasterDefault => new()
    {
        MinGcdUptimeRatio = 0.90,
        MaxInvoluntaryCastInterrupts = 0,
        MaxOutOfMeleeRangeRatio = null,
        MinPositionalHitRate = 0.0,
        MaxOscillationRatio = 0.15,
    };

    /// <summary>远敏职业默认门禁配置（自动跳过近战超距，侧重转火与走位精简）。</summary>
    public static FourAxisGateThresholds RangedDefault => new()
    {
        MinGcdUptimeRatio = 0.92,
        MaxInvoluntaryCastInterrupts = 0,
        MaxOutOfMeleeRangeRatio = null,
        MinPositionalHitRate = 0.0,
        MaxOscillationRatio = 0.15,
    };

    // ─────────────────────────── 第一轴：机制零失误 ───────────────────────────

    /// <summary>允许的可规避非预期受击上限（默认 0）。</summary>
    [JsonPropertyName("maxUnplannedHits")]
    public int MaxUnplannedHits { get; init; }

    /// <summary>允许的致死级机制违例上限（默认 0）。</summary>
    [JsonPropertyName("maxFatalViolations")]
    public int MaxFatalViolations { get; init; }

    /// <summary>强制目标（踩塔/分摊/必站位）最低成功率（0.0..1.0，默认 1.0）。</summary>
    [JsonPropertyName("minMandatoryGoalSuccessRate")]
    public double MinMandatoryGoalSuccessRate { get; init; } = 1.0;

    /// <summary>允许的静止/热病/加速度炸弹违规上限（默认 0）。</summary>
    [JsonPropertyName("maxStayStillViolations")]
    public int MaxStayStillViolations { get; init; }

    /// <summary>允许的背对/石化凝视违规上限（默认 0）。</summary>
    [JsonPropertyName("maxLookAwayViolations")]
    public int MaxLookAwayViolations { get; init; }

    // ─────────────────────────── 第二轴：输出保持 ───────────────────────────

    /// <summary>可攻击窗口内最低 GCD Uptime 占比（0.0..1.0，默认 0.90）。</summary>
    [JsonPropertyName("minGcdUptimeRatio")]
    public double MinGcdUptimeRatio { get; init; } = 0.90;

    /// <summary>允许的非自愿读条打断次数上限（默认 0）。</summary>
    [JsonPropertyName("maxInvoluntaryCastInterrupts")]
    public int MaxInvoluntaryCastInterrupts { get; init; }

    /// <summary>可选：允许的非紧急主动移动读条打断上限（null 表示不单独校验）。</summary>
    [JsonPropertyName("maxUnforcedCastInterrupts")]
    public int? MaxUnforcedCastInterrupts { get; init; }

    /// <summary>近战/坦克职业允许的近战超距占比上限（仅对近战/坦克生效，非近战职业自动跳过；null 表示不校验）。</summary>
    [JsonPropertyName("maxOutOfMeleeRangeRatio")]
    public double? MaxOutOfMeleeRangeRatio { get; init; } = 0.08;

    /// <summary>最低近战身位命中率（含真北覆盖，0.0..1.0；无身位判定记录时报告值为 1.0，默认 0.85）。</summary>
    [JsonPropertyName("minPositionalHitRate")]
    public double MinPositionalHitRate { get; init; } = 0.85;

    // ─────────────────────────── 第三轴：极速转火 ───────────────────────────

    /// <summary>优先目标切换延迟 P95 上限（毫秒；无优先目标窗口时跳过，默认 100ms）。</summary>
    [JsonPropertyName("maxTargetSwitchP95Ms")]
    public double MaxTargetSwitchP95Ms { get; init; } = 100.0;

    /// <summary>优先目标切换延迟最大值上限（毫秒；无优先目标窗口时跳过，默认 200ms）。</summary>
    [JsonPropertyName("maxTargetSwitchMaxMs")]
    public long MaxTargetSwitchMaxMs { get; init; } = 200L;

    /// <summary>可选：优先目标首次有效命中延迟 P95 上限（毫秒；null 表示不单独校验）。</summary>
    [JsonPropertyName("maxFirstHitLatencyP95Ms")]
    public double? MaxFirstHitLatencyP95Ms { get; init; }

    /// <summary>可选：优先目标首次有效命中延迟最大值上限（毫秒；null 表示不单独校验）。</summary>
    [JsonPropertyName("maxFirstHitLatencyMaxMs")]
    public long? MaxFirstHitLatencyMaxMs { get; init; }

    /// <summary>允许在消失前漏打的优先目标窗口数上限（默认 0）。</summary>
    [JsonPropertyName("maxMissedPriorityWindows")]
    public int MaxMissedPriorityWindows { get; init; }

    // ─────────────────────────── 第四轴：移动精简与位移收益 ───────────────────────────

    /// <summary>可选：累计总移动距离上限（yalms；null 表示不限绝对距离）。</summary>
    [JsonPropertyName("maxTotalMovedYalms")]
    public double? MaxTotalMovedYalms { get; init; }

    /// <summary>允许的折返抖动率上限（0.0..1.0，默认 0.15）。</summary>
    [JsonPropertyName("maxOscillationRatio")]
    public double MaxOscillationRatio { get; init; } = 0.15;

    /// <summary>允许落地进入活跃危险区的浪费位移次数上限（默认 0）。</summary>
    [JsonPropertyName("maxWastedMobilityActions")]
    public int MaxWastedMobilityActions { get; init; }

    /// <summary>可选：冲刺与位移技能净节省等效徒步距离下限（yalms；null 表示不设下限）。</summary>
    [JsonPropertyName("minEstimatedWalkDistanceSavedYalms")]
    public double? MinEstimatedWalkDistanceSavedYalms { get; init; }

    /// <summary>可选：冲刺与位移技能估算挽回 GCD 数下限（null 表示不设下限）。</summary>
    [JsonPropertyName("minEstimatedGcdsSaved")]
    public double? MinEstimatedGcdsSaved { get; init; }
}
