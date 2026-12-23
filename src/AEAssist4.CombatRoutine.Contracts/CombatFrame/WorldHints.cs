namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>即将触发或正在生效的外部世界特殊机制模式。</summary>
public enum WorldSpecialMode : byte
{
    /// <summary>无特殊机制限制。</summary>
    None = 0,
    /// <summary>热病/反伤类禁止行动或平 A 的机制。</summary>
    Pyretic = 1,
    /// <summary>加速度炸弹/禁止移动类机制。</summary>
    NoMovement = 2,
    /// <summary>冻结/须保持移动类机制。</summary>
    Freezing = 3
}

/// <summary>
/// 外部世界机制摘要（零堆分配只读值类型；默认值 <c>default(WorldHints)</c> 表示来源不可用并安全降级）。
/// </summary>
public readonly record struct WorldHints
{
    /// <summary>当前帧外部世界机制来源是否可用。</summary>
    public bool IsAvailable { get; init; }

    /// <summary>当前安全读条上限毫秒；无限制或来源不可用时为 null。</summary>
    public long? MaxCastTimeMs { get; init; }

    /// <summary>距离下次停手/上天机制的剩余毫秒；未知或不可用时为 null。</summary>
    public long? NextDowntimeInMs { get; init; }

    /// <summary>距离下次停手/上天结束的剩余毫秒；未知或不可用时为 null。</summary>
    public long? NextDowntimeEndInMs { get; init; }

    /// <summary>距离下次易伤窗口开启的剩余毫秒；未知或不可用时为 null。</summary>
    public long? NextVulnerableInMs { get; init; }

    /// <summary>距离下次易伤窗口结束的剩余毫秒；未知或不可用时为 null。</summary>
    public long? NextVulnerableEndInMs { get; init; }

    /// <summary>即将到来或当前生效的特殊机制模式。</summary>
    public WorldSpecialMode ImminentSpecialMode { get; init; }

    /// <summary>当前是否存在面向/方向禁区限制。</summary>
    public bool ForbiddenDirectionsActive { get; init; }

    /// <summary>当前是否提示小队存在需要驱散的负面状态。</summary>
    public bool ShouldCleansePlayers { get; init; }

    /// <summary>当前站位是否安全；未提供判定时为 null。</summary>
    public bool? IsPositionSafe { get; init; }

    /// <summary>常规突进位移是否安全；未提供判定时为 null。</summary>
    public bool? IsDashSafe { get; init; }

    /// <summary>固定距离突进位移是否安全；未提供判定时为 null。</summary>
    public bool? IsFixedDashSafe { get; init; }

    /// <summary>后跳位移是否安全；未提供判定时为 null。</summary>
    public bool? IsBackdashSafe { get; init; }

    /// <summary>读条职业机动与空间提示（默认值 <c>default</c> 的 <see cref="CasterMobilityHints.IsAvailable"/> 为 false，安全降级）。</summary>
    public CasterMobilityHints CasterMobility { get; init; }

    /// <summary>多段移动计划与可选中前瞻意图（默认值 <c>default</c> 的 <see cref="MovementPlanIntent.IsAvailable"/> 为 false，安全降级）。</summary>
    public MovementPlanIntent MovementPlan { get; init; }
}
