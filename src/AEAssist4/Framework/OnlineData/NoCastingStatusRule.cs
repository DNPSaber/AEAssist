namespace AEAssist4.Framework.OnlineData;

/// <summary>停手状态生效时机分类。</summary>
public enum NoCastingStopMode : byte
{
    /// <summary>状态存在期间全程停手（如热病、运动监测）。</summary>
    FullDuration = 0,

    /// <summary>仅在状态即将结束判定前停手（如加速度炸弹、极度警戒）。</summary>
    OnExpire = 1
}

/// <summary>OnExpire 规则的可选危险区形状；声明后只在会波及队友时才停手。</summary>
public enum NoCastingHazardKind : byte
{
    /// <summary>没有危险区判定，保持无条件停手。</summary>
    None = 0,

    /// <summary>从玩家位置沿朝向（以及当前目标方向）释放的扇形。</summary>
    FacingCone = 1,

    /// <summary>以玩家位置为圆心的圆形。</summary>
    SelfCircle = 2
}

/// <summary>单条停手状态规则（包含停手时机与可选的结束前提前量）。</summary>
public readonly record struct NoCastingStatusRule(uint StatusId, NoCastingStopMode Mode, int? LeadMs = null)
{
    /// <summary>结束判定类状态的默认提前停手窗口（毫秒）。</summary>
    public const int DefaultOnExpireLeadMs = 1_500;

    /// <summary>结束前提前停手窗口的最大允许值（毫秒）。</summary>
    public const int MaxLeadMs = 10_000;

    /// <summary>危险区半径/长度上限（yalms）。</summary>
    public const float MaxHazardRange = 100f;

    /// <summary>危险区形状；None 表示不启用判定。</summary>
    public NoCastingHazardKind HazardKind { get; init; }

    /// <summary>FacingCone 的长度或 SelfCircle 的半径（yalms）。</summary>
    public float HazardRange { get; init; }

    /// <summary>FacingCone 的半角（角度，0–180）。</summary>
    public float HazardHalfAngleDegrees { get; init; }

    /// <summary>是否启用了“只在不安全时停手”的危险区判定。</summary>
    public bool HasHazard => HazardKind != NoCastingHazardKind.None;

    /// <summary>状态存在期间禁止 ACR 的突进/位移技能（WorldHints.NoMovement）。</summary>
    public bool HoldMovement { get; init; }

    /// <summary>当前规则实际生效的结束前停手提前量（毫秒）；全程停手恒为 0。</summary>
    public int EffectiveLeadMs => Mode == NoCastingStopMode.OnExpire
        ? Math.Clamp(LeadMs ?? DefaultOnExpireLeadMs, 0, MaxLeadMs)
        : 0;
}
