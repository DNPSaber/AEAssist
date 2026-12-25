using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>第一轴：机制零失误指标汇总。</summary>
public sealed record MechanismReliabilityAxis
{
    /// <summary>可规避非预期受击次数。</summary>
    [JsonPropertyName("unplannedHits")]
    public int UnplannedHits { get; init; }

    /// <summary>致死级机制违例次数。</summary>
    [JsonPropertyName("fatalViolations")]
    public int FatalViolations { get; init; }

    /// <summary>强制站位/踩塔/分摊目标总判定次数。</summary>
    [JsonPropertyName("mandatoryGoalsTotal")]
    public int MandatoryGoalsTotal { get; init; }

    /// <summary>强制目标成功完成次数。</summary>
    [JsonPropertyName("mandatoryGoalsSucceeded")]
    public int MandatoryGoalsSucceeded { get; init; }

    /// <summary>强制目标成功率（0.0..1.0；无强制目标时为 1.0）。</summary>
    [JsonPropertyName("mandatoryGoalSuccessRate")]
    public double MandatoryGoalSuccessRate { get; init; } = 1.0;

    /// <summary>静止/热病/加速度炸弹违规次数。</summary>
    [JsonPropertyName("stayStillViolations")]
    public int StayStillViolations { get; init; }

    /// <summary>背对/石化凝视违规次数。</summary>
    [JsonPropertyName("lookAwayViolations")]
    public int LookAwayViolations { get; init; }

    /// <summary>静止与背对特殊机制违规总次数。</summary>
    [JsonPropertyName("totalSpecialMechanicViolations")]
    public int TotalSpecialMechanicViolations => StayStillViolations + LookAwayViolations;

    /// <summary>机制零失误硬门禁是否全部通过。</summary>
    [JsonPropertyName("passedZeroErrorGate")]
    public bool PassedZeroErrorGate =>
        UnplannedHits == 0
        && FatalViolations == 0
        && StayStillViolations == 0
        && LookAwayViolations == 0
        && MandatoryGoalsSucceeded == MandatoryGoalsTotal;
}

/// <summary>第二轴：输出保持指标汇总。</summary>
public sealed record OutputRetentionAxis
{
    /// <summary>Boss 或有效敌对目标处于可攻击态的累计毫秒数。</summary>
    [JsonPropertyName("bossTargetableMs")]
    public long BossTargetableMs { get; init; }

    /// <summary>可攻击窗口内有效 GCD 运转的累计毫秒数。</summary>
    [JsonPropertyName("activeGcdMs")]
    public long ActiveGcdMs { get; init; }

    /// <summary>GCD Uptime 占比（0.0..1.0）。</summary>
    [JsonPropertyName("gcdUptimeRatio")]
    public double GcdUptimeRatio { get; init; }

    /// <summary>完成的 GCD 技能总数。</summary>
    [JsonPropertyName("totalGcdCount")]
    public int TotalGcdCount { get; init; }

    /// <summary>读条中断总次数（含紧急避险强断与非自愿中断）。</summary>
    [JsonPropertyName("totalCastInterrupts")]
    public int TotalCastInterrupts { get; init; }

    /// <summary>读条非自愿打断次数。</summary>
    [JsonPropertyName("involuntaryCastInterrupts")]
    public int InvoluntaryCastInterrupts { get; init; }

    /// <summary>非紧急主动移动导致的读条打断次数。</summary>
    [JsonPropertyName("unforcedCastInterrupts")]
    public int UnforcedCastInterrupts { get; init; }

    /// <summary>近战职业超出近战攻击距离（Out-Of-Melee-Range）累计毫秒数。</summary>
    [JsonPropertyName("outOfMeleeRangeMs")]
    public long OutOfMeleeRangeMs { get; init; }

    /// <summary>近战超距时间占可攻击总时长的比例（0.0..1.0）。</summary>
    [JsonPropertyName("outOfMeleeRangeRatio")]
    public double OutOfMeleeRangeRatio { get; init; }

    /// <summary>需要身位判定的近战施法总次数。</summary>
    [JsonPropertyName("positionalAttempts")]
    public int PositionalAttempts { get; init; }

    /// <summary>凭借实际站位自然命中的身位次数。</summary>
    [JsonPropertyName("positionalNaturalHits")]
    public int PositionalNaturalHits { get; init; }

    /// <summary>站位未达标但由真北（True North）成功覆盖救回的身位次数。</summary>
    [JsonPropertyName("positionalTrueNorthCoveredHits")]
    public int PositionalTrueNorthCoveredHits { get; init; }

    /// <summary>身位总命中次数（自然命中 + 真北覆盖）。</summary>
    [JsonPropertyName("positionalTotalHits")]
    public int PositionalTotalHits => PositionalNaturalHits + PositionalTrueNorthCoveredHits;

    /// <summary>身位命中率（含真北覆盖，0.0..1.0；无身位技能时为 1.0）。</summary>
    [JsonPropertyName("positionalHitRate")]
    public double PositionalHitRate { get; init; } = 1.0;

    /// <summary>纯站位自然身位命中率（不含真北覆盖，0.0..1.0；无身位技能时为 1.0）。</summary>
    [JsonPropertyName("positionalNaturalHitRate")]
    public double PositionalNaturalHitRate { get; init; } = 1.0;

    /// <summary>非自然站位施法中被真北覆盖救回的比例（0.0..1.0；无丢身位风险时为 1.0）。</summary>
    [JsonPropertyName("trueNorthCoverageRate")]
    public double TrueNorthCoverageRate { get; init; } = 1.0;
}

/// <summary>单个优先转火目标从进入可攻击态到切换/首次命中的追踪明细。</summary>
public sealed record PriorityTargetSwitchRecord
{
    /// <summary>优先目标 ObjectId。</summary>
    [JsonPropertyName("targetObjectId")]
    public ulong TargetObjectId { get; init; }

    /// <summary>目标标签（纯 ASCII）。</summary>
    [JsonPropertyName("label")]
    public string Label { get; init; } = string.Empty;

    /// <summary>目标进入可攻击态时刻（毫秒）。</summary>
    [JsonPropertyName("becameAttackableAtMs")]
    public long BecameAttackableAtMs { get; init; }

    /// <summary>玩家首次切换选中该目标的时刻（毫秒，未切换为 null）。</summary>
    [JsonPropertyName("firstSwitchAtMs")]
    public long? FirstSwitchAtMs { get; init; }

    /// <summary>玩家首次对该目标有效命中的时刻（毫秒，未命中为 null）。</summary>
    [JsonPropertyName("firstHitAtMs")]
    public long? FirstHitAtMs { get; init; }

    /// <summary>目标死亡/消失/脱离可攻击态时刻（毫秒，战斗结束仍存活则为战斗结束时刻）。</summary>
    [JsonPropertyName("endedAtMs")]
    public long? EndedAtMs { get; init; }

    /// <summary>目标切换延迟毫秒（未切换为 null）。</summary>
    [JsonPropertyName("switchLatencyMs")]
    public long? SwitchLatencyMs { get; init; }

    /// <summary>首次有效命中延迟毫秒（未命中为 null）。</summary>
    [JsonPropertyName("firstHitLatencyMs")]
    public long? FirstHitLatencyMs { get; init; }

    /// <summary>在目标消失前是否漏打（从未有效命中）。</summary>
    [JsonPropertyName("missed")]
    public bool Missed { get; init; }
}

/// <summary>第三轴：极速转火延迟指标汇总（P50/P95/Max ms）。</summary>
public sealed record TargetSwitchAxis
{
    /// <summary>观测到的优先目标可攻击窗口总数。</summary>
    [JsonPropertyName("priorityTargetWindows")]
    public int PriorityTargetWindows { get; init; }

    /// <summary>完成目标切换的优先目标窗口数。</summary>
    [JsonPropertyName("switchedWindows")]
    public int SwitchedWindows { get; init; }

    /// <summary>完成首次有效命中的优先目标窗口数。</summary>
    [JsonPropertyName("hitWindows")]
    public int HitWindows { get; init; }

    /// <summary>在消失前从未命中的优先目标窗口数。</summary>
    [JsonPropertyName("missedWindows")]
    public int MissedWindows { get; init; }

    /// <summary>目标切换延迟 P50（毫秒）。</summary>
    [JsonPropertyName("switchLatencyP50Ms")]
    public double SwitchLatencyP50Ms { get; init; }

    /// <summary>目标切换延迟 P95（毫秒）。</summary>
    [JsonPropertyName("switchLatencyP95Ms")]
    public double SwitchLatencyP95Ms { get; init; }

    /// <summary>目标切换延迟最大值（毫秒）。</summary>
    [JsonPropertyName("switchLatencyMaxMs")]
    public long SwitchLatencyMaxMs { get; init; }

    /// <summary>目标切换延迟均值（毫秒）。</summary>
    [JsonPropertyName("switchLatencyMeanMs")]
    public double SwitchLatencyMeanMs { get; init; }

    /// <summary>首次有效命中延迟 P50（毫秒）。</summary>
    [JsonPropertyName("firstHitLatencyP50Ms")]
    public double FirstHitLatencyP50Ms { get; init; }

    /// <summary>首次有效命中延迟 P95（毫秒）。</summary>
    [JsonPropertyName("firstHitLatencyP95Ms")]
    public double FirstHitLatencyP95Ms { get; init; }

    /// <summary>首次有效命中延迟最大值（毫秒）。</summary>
    [JsonPropertyName("firstHitLatencyMaxMs")]
    public long FirstHitLatencyMaxMs { get; init; }

    /// <summary>首次有效命中延迟均值（毫秒）。</summary>
    [JsonPropertyName("firstHitLatencyMeanMs")]
    public double FirstHitLatencyMeanMs { get; init; }

    /// <summary>综合有效响应延迟 P50（优先取首次命中，否则取切换，毫秒）。</summary>
    [JsonPropertyName("effectiveResponseP50Ms")]
    public double EffectiveResponseP50Ms { get; init; }

    /// <summary>综合有效响应延迟 P95（毫秒）。</summary>
    [JsonPropertyName("effectiveResponseP95Ms")]
    public double EffectiveResponseP95Ms { get; init; }

    /// <summary>综合有效响应延迟最大值（毫秒）。</summary>
    [JsonPropertyName("effectiveResponseMaxMs")]
    public long EffectiveResponseMaxMs { get; init; }
}

/// <summary>第四轴：移动精简与位移收益指标汇总。</summary>
public sealed record MovementEfficiencyAxis
{
    /// <summary>累计总移动距离（yalms，徒步 + 位移技能）。</summary>
    [JsonPropertyName("totalMoveDistanceYalms")]
    public double TotalMoveDistanceYalms { get; init; }

    /// <summary>纯徒步跑动累计距离（yalms）。</summary>
    [JsonPropertyName("walkMoveDistanceYalms")]
    public double WalkMoveDistanceYalms { get; init; }

    /// <summary>位移技能（冲刺/后跳/瞬移）累计位移距离（yalms）。</summary>
    [JsonPropertyName("displacementDistanceYalms")]
    public double DisplacementDistanceYalms { get; init; }

    /// <summary>折返抖动累计距离（yalms）。</summary>
    [JsonPropertyName("oscillationDistanceYalms")]
    public double OscillationDistanceYalms { get; init; }

    /// <summary>时间窗内急转折返次数（方向反转 &gt; 120°）。</summary>
    [JsonPropertyName("reversalCount")]
    public int ReversalCount { get; init; }

    /// <summary>折返抖动率（Oscillation Ratio，0.0..1.0，越低越平滑）。</summary>
    [JsonPropertyName("oscillationRatio")]
    public double OscillationRatio { get; init; }

    /// <summary>冲刺触发次数。</summary>
    [JsonPropertyName("sprintTriggerCount")]
    public int SprintTriggerCount { get; init; }

    /// <summary>冲刺生效期间累计徒步移动距离（yalms）。</summary>
    [JsonPropertyName("sprintMovingDistanceYalms")]
    public double SprintMovingDistanceYalms { get; init; }

    /// <summary>职业位移技能总触发次数。</summary>
    [JsonPropertyName("mobilityActionTriggerCount")]
    public int MobilityActionTriggerCount { get; init; }

    /// <summary>Tier 0 纯位移触发次数。</summary>
    [JsonPropertyName("tier0MobilityCount")]
    public int Tier0MobilityCount { get; init; }

    /// <summary>Tier 1 条件位移触发次数。</summary>
    [JsonPropertyName("tier1MobilityCount")]
    public int Tier1MobilityCount { get; init; }

    /// <summary>Tier 2 带威力位移触发次数。</summary>
    [JsonPropertyName("tier2MobilityCount")]
    public int Tier2MobilityCount { get; init; }

    /// <summary>落地进入活跃危险区的浪费位移次数。</summary>
    [JsonPropertyName("wastedMobilityActionCount")]
    public int WastedMobilityActionCount { get; init; }

    /// <summary>冲刺与有效位移技能估算节省的等效徒步距离（yalms）。</summary>
    [JsonPropertyName("estimatedWalkDistanceSavedYalms")]
    public double EstimatedWalkDistanceSavedYalms { get; init; }

    /// <summary>冲刺与有效位移技能估算节省的跑动耗时（秒）。</summary>
    [JsonPropertyName("estimatedTimeSavedSec")]
    public double EstimatedTimeSavedSec { get; init; }

    /// <summary>估算挽回的 GCD 数（按标准 GCD 周期折算）。</summary>
    [JsonPropertyName("estimatedGcdsSaved")]
    public double EstimatedGcdsSaved { get; init; }
}

/// <summary>四轴自动化评测统一结构化报告（支持 JSON 与纯文本摘要输出）。</summary>
public sealed record FourAxisEvaluationReport
{
    /// <summary>报告格式版本号。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    /// <summary>战斗唯一标识。</summary>
    [JsonPropertyName("fightKey")]
    public string FightKey { get; init; } = string.Empty;

    /// <summary>副本键名。</summary>
    [JsonPropertyName("encounterKey")]
    public string EncounterKey { get; init; } = string.Empty;

    /// <summary>受测职业名称（纯 ASCII）。</summary>
    [JsonPropertyName("perspectiveJob")]
    public string PerspectiveJob { get; init; } = string.Empty;

    /// <summary>生效攻略预设 ID。</summary>
    [JsonPropertyName("strategyPresetId")]
    public string StrategyPresetId { get; init; } = string.Empty;

    /// <summary>回放总时长（毫秒）。</summary>
    [JsonPropertyName("durationMs")]
    public long DurationMs { get; init; }

    /// <summary>回放总采样帧数。</summary>
    [JsonPropertyName("totalFrames")]
    public long TotalFrames { get; init; }

    /// <summary>第一轴：机制零失误指标。</summary>
    [JsonPropertyName("mechanism")]
    public MechanismReliabilityAxis Mechanism { get; init; } = new();

    /// <summary>第二轴：输出保持指标。</summary>
    [JsonPropertyName("output")]
    public OutputRetentionAxis Output { get; init; } = new();

    /// <summary>第三轴：极速转火指标。</summary>
    [JsonPropertyName("targetSwitch")]
    public TargetSwitchAxis TargetSwitch { get; init; } = new();

    /// <summary>第四轴：移动精简与位移收益指标。</summary>
    [JsonPropertyName("movement")]
    public MovementEfficiencyAxis Movement { get; init; } = new();

    /// <summary>优先目标转火明细记录。</summary>
    [JsonPropertyName("priorityTargetDetails")]
    public IReadOnlyList<PriorityTargetSwitchRecord> PriorityTargetDetails { get; init; } = [];

    /// <summary>全部硬门禁是否通过。</summary>
    [JsonPropertyName("passedAllHardGates")]
    public bool PassedAllHardGates => Mechanism.PassedZeroErrorGate;
}
