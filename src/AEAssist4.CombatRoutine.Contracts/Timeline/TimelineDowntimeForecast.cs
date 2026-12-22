namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 宿主时间轴层按当前帧发布的下一停手窗预测快照；默认值表示无有效预测。
/// 由宿主计算并只读发布，ACR 仅可读取合并，不得反向驱动阶段切换。
/// </summary>
public readonly record struct TimelineDowntimeForecast
{
    /// <summary>是否存在有效预测。</summary>
    public bool IsValid { get; init; }

    /// <summary>预计进入停手窗的绝对时刻（与 <see cref="EncounterSnapshot.CombatElapsedMs"/> 同一时钟）。</summary>
    public long DowntimeAtMs { get; init; }

    /// <summary>目标停手窗的标志位（不可选中 / 无敌 / 锁行动）。</summary>
    public TimelineWindowFlags WindowFlags { get; init; }

    /// <summary>预测来源。</summary>
    public TimelineDowntimeForecastSource Source { get; init; }

    /// <summary>目标阶段 ID（仅供诊断）。</summary>
    public string? TargetPhaseId { get; init; }
}

/// <summary>停手预测来源。</summary>
public enum TimelineDowntimeForecastSource : byte
{
    /// <summary>无预测。</summary>
    None = 0,

    /// <summary>Boss 血量跌破阶段退场阈值。</summary>
    HpThreshold = 1,
}
