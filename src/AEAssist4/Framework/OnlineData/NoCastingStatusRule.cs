namespace AEAssist4.Framework.OnlineData;

/// <summary>停手状态生效时机分类。</summary>
public enum NoCastingStopMode : byte
{
    /// <summary>状态存在期间全程停手（如热病、运动监测）。</summary>
    FullDuration = 0,

    /// <summary>仅在状态即将结束判定前停手（如加速度炸弹、极度警戒）。</summary>
    OnExpire = 1
}

/// <summary>单条停手状态规则（包含停手时机与可选的结束前提前量）。</summary>
public readonly record struct NoCastingStatusRule(uint StatusId, NoCastingStopMode Mode, int? LeadMs = null)
{
    /// <summary>结束判定类状态的默认提前停手窗口（毫秒）。</summary>
    public const int DefaultOnExpireLeadMs = 1_500;

    /// <summary>结束前提前停手窗口的最大允许值（毫秒）。</summary>
    public const int MaxLeadMs = 10_000;

    /// <summary>当前规则实际生效的结束前停手提前量（毫秒）；全程停手恒为 0。</summary>
    public int EffectiveLeadMs => Mode == NoCastingStopMode.OnExpire
        ? Math.Clamp(LeadMs ?? DefaultOnExpireLeadMs, 0, MaxLeadMs)
        : 0;
}
