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

/// <summary>机制避险求解器与宿主防击退技能之间的协同规划模式。</summary>
public enum AntiKnockbackPlanMode : byte
{
    /// <summary>未启用防击退协同（沿用默认独立判定）。</summary>
    None = 0,
    /// <summary>Plan A：防击退技能可用并已排程使用，在安全确认窗（&gt;1.2s）前抑制击退逆像拉离。</summary>
    PlanAUseAntiKnockback = 1,
    /// <summary>Plan B 回退：安全确认窗超时仍未观测到免疫 Buff 或防击退不可用，立即启用击退逆像保命。</summary>
    PlanBFallbackPrePosition = 2,
    /// <summary>Plan B 主动走位/不可免疫：机制不可防击退或主动顺推走位，抑制自动防击退以保留冷却。</summary>
    PlanBIntentionalPosition = 3
}

/// <summary>机制规划器产出的防击退施放时间窗（相对击退结算的剩余毫秒；默认值表示未激活，回退至宿主默认窗）。</summary>
public readonly record struct AntiKnockbackWindow(long MinLeadMs, long MaxLeadMs, long TargetLeadMs)
{
    /// <summary>当前窗口是否有效激活（要求 <see cref="MaxLeadMs"/> &gt; <see cref="MinLeadMs"/> 且为正数）。</summary>
    public bool IsActive => MaxLeadMs > MinLeadMs && MaxLeadMs > 0;

    /// <summary>判断距击退结算的剩余毫秒数是否落入当前防击退窗口 <c>(MinLeadMs, MaxLeadMs]</c>。</summary>
    public bool Contains(long remainingMs) => IsActive && remainingMs > MinLeadMs && remainingMs <= MaxLeadMs;
}

/// <summary>
/// 多段移动计划（最多 4 段）对应的位移方向弧度（遵循游戏约定 <c>(sin f, 0, cos f)</c>，零堆分配值类型，无 NaN 保持值相等语义）。
/// </summary>
public readonly record struct MovementSegmentDirections
{
    /// <summary>第 0 段移动方向弧度。</summary>
    public float DirectionRad0 { get; init; }

    /// <summary>第 1 段移动方向弧度。</summary>
    public float DirectionRad1 { get; init; }

    /// <summary>第 2 段移动方向弧度。</summary>
    public float DirectionRad2 { get; init; }

    /// <summary>第 3 段移动方向弧度。</summary>
    public float DirectionRad3 { get; init; }

    /// <summary>各段方向有效位掩码（bit i 置 1 表示第 i 段方向有效）。</summary>
    public byte ValidMask { get; init; }

    /// <summary>按段索引读取位移方向弧度（遵循 <c>(sin f, 0, cos f)</c>）；未设置或越界返回 false。</summary>
    public bool TryGetDirectionRadians(int index, out float radians)
    {
        if ((uint)index >= MovementPlanIntent.MaxSegments || (ValidMask & (1 << index)) == 0)
        {
            radians = 0f;
            return false;
        }

        radians = index switch
        {
            0 => DirectionRad0,
            1 => DirectionRad1,
            2 => DirectionRad2,
            _ => DirectionRad3
        };
        return true;
    }

    /// <summary>按段索引读取水平单位方向向量 <c>(dirX, dirZ)</c>；未设置或越界返回 false。</summary>
    public bool TryGetDirectionXZ(int index, out float dirX, out float dirZ)
    {
        if (!TryGetDirectionRadians(index, out var rad))
        {
            dirX = 0f;
            dirZ = 0f;
            return false;
        }

        dirX = MathF.Sin(rad);
        dirZ = MathF.Cos(rad);
        return true;
    }

    /// <summary>由最多 4 段方向弧度与有效位掩码构造 <see cref="MovementSegmentDirections"/>（零堆分配）。</summary>
    public static MovementSegmentDirections Create(ReadOnlySpan<float> directionsRadians, byte validMask)
    {
        var count = Math.Min(directionsRadians.Length, MovementPlanIntent.MaxSegments);
        var d0 = count > 0 && (validMask & 1) != 0 && float.IsFinite(directionsRadians[0]) ? directionsRadians[0] : 0f;
        var d1 = count > 1 && (validMask & 2) != 0 && float.IsFinite(directionsRadians[1]) ? directionsRadians[1] : 0f;
        var d2 = count > 2 && (validMask & 4) != 0 && float.IsFinite(directionsRadians[2]) ? directionsRadians[2] : 0f;
        var d3 = count > 3 && (validMask & 8) != 0 && float.IsFinite(directionsRadians[3]) ? directionsRadians[3] : 0f;
        byte cleanMask = 0;
        if (count > 0 && (validMask & 1) != 0 && float.IsFinite(directionsRadians[0])) cleanMask |= 1;
        if (count > 1 && (validMask & 2) != 0 && float.IsFinite(directionsRadians[1])) cleanMask |= 2;
        if (count > 2 && (validMask & 4) != 0 && float.IsFinite(directionsRadians[2])) cleanMask |= 4;
        if (count > 3 && (validMask & 8) != 0 && float.IsFinite(directionsRadians[3])) cleanMask |= 8;
        return new MovementSegmentDirections
        {
            DirectionRad0 = d0,
            DirectionRad1 = d1,
            DirectionRad2 = d2,
            DirectionRad3 = d3,
            ValidMask = cleanMask
        };
    }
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

    /// <summary>
    /// 当前同源纯驻留上限毫秒（已扣可行行程、必要等待与一次退出余量）；无硬截止且安全时长未知时为 null。
    /// 仅作为读条/定身的静止预算，不含滑步信用；滑步信用只对确认可滑步的实际动作单独计算。
    /// </summary>
    public long? MaxStationaryMs { get; init; }

    /// <summary>距离下次停手/上天机制的剩余毫秒；未知或不可用时为 null。</summary>
    public long? NextDowntimeInMs { get; init; }

    /// <summary>距离下次停手/上天结束的剩余毫秒；未知或不可用时为 null。</summary>
    public long? NextDowntimeEndInMs { get; init; }

    /// <summary>距离下次易伤窗口开启的剩余毫秒；未知或不可用时为 null。</summary>
    public long? NextVulnerableInMs { get; init; }

    /// <summary>距离下次易伤窗口结束的剩余毫秒；未知或不可用时为 null。</summary>
    public long? NextVulnerableEndInMs { get; init; }

    /// <summary>距离定向格挡/反击护盾机制结束或判定的剩余毫秒；无定向格挡提示时为 null。</summary>
    public long? NextDirectionalParryInMs { get; init; }

    /// <summary>距离下次坦克换仇提示的剩余毫秒；无换仇提示时为 null。</summary>
    public long? NextTankSwapInMs { get; init; }

    /// <summary>距离下次打断提示的剩余毫秒；无打断提示时为 null。</summary>
    public long? NextInterruptInMs { get; init; }

    /// <summary>距离下次驱散敌方增益提示的剩余毫秒；无驱散提示时为 null。</summary>
    public long? NextDispelInMs { get; init; }

    /// <summary>距离下次抬血检定/满血解死宣提示的剩余毫秒；无抬血提示时为 null。</summary>
    public long? NextHealCheckInMs { get; init; }

    /// <summary>距离下次通用减伤窗口提示的剩余毫秒；无减伤提示时为 null。</summary>
    public long? NextMitigationInMs { get; init; }

    /// <summary>距离下次全屏 AoE/团伤判定的剩余毫秒（独立于自动减伤开关，无提示或来源不可用时为 null）。</summary>
    public long? NextRaidwideInMs { get; init; }

    /// <summary>距离下次死刑/坦克死刑判定的剩余毫秒（无提示或来源不可用时为 null）。</summary>
    public long? NextTankBusterInMs { get; init; }

    /// <summary>距离下次必然命中本地玩家的个人/分摊/点名伤害判定的剩余毫秒（无提示或来源不可用时为 null）。</summary>
    public long? NextPersonalDamageInMs { get; init; }

    /// <summary>需要重点抬血/满血解死宣的小队成员槽位位掩码（bit i 对应槽位 i，0 表示无特定点名）。</summary>
    public ulong HealCheckPlayersMask { get; init; }

    /// <summary>需要驱散负面状态的小队成员槽位位掩码（bit i 对应槽位 i，0 表示无特定点名）。</summary>
    public ulong CleansePartyMask { get; init; }

    /// <summary>即将承受死刑/坦克死刑的小队成员槽位位掩码（bit i 对应槽位 i，0 表示无特定点名）。</summary>
    public ulong TankBusterPlayersMask { get; init; }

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

    /// <summary>多段移动计划各段对应的水平移动方向（与 <see cref="MovementPlan"/> 槽位一一对应，零堆分配）。</summary>
    public MovementSegmentDirections MovementDirections { get; init; }

    /// <summary>机制避险求解器与宿主防击退技能之间的协同规划模式。</summary>
    public AntiKnockbackPlanMode AntiKnockbackPlan { get; init; }

    /// <summary>机制规划器产出的防击退施放时间窗（默认值表示未激活，回退至宿主默认窗口）。</summary>
    public AntiKnockbackWindow AntiKnockbackWindow { get; init; }

    /// <summary>近战身位可行性与全局真北协同反馈（默认值 <c>default</c> 的 <see cref="MeleePositionalFeedback.IsAvailable"/> 为 false，安全降级）。</summary>
    public MeleePositionalFeedback MeleePositional { get; init; }

    /// <summary>当前帧是否存在活跃或即将触发的定向格挡/反击护盾提示。</summary>
    public bool DirectionalParryActive => NextDirectionalParryInMs is >= 0;

    /// <summary>当前帧是否存在待响应的抬血检定提示或点名掩码。</summary>
    public bool HasPendingHealCheck => NextHealCheckInMs is >= 0 || HealCheckPlayersMask != 0UL;

    /// <summary>距离下次必然命中本地玩家的伤害（全屏团伤与必吃个人/分摊/点名伤害的较早值）剩余毫秒；未知时为 null。</summary>
    public long? NextGuaranteedSelfDamageInMs => (NextRaidwideInMs, NextPersonalDamageInMs) switch
    {
        ({ } r, { } p) => Math.Min(r, p),
        ({ } r, null) => r,
        (null, { } p) => p,
        _ => null
    };
}
