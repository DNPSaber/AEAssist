using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// ACR 向宿主/机制避险规划器签发的零分配位移租约（24 字节自然对齐值类型；<c>default</c> 表示无租约并安全降级为保守默认）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct MobilityLease : IEquatable<MobilityLease>
{
    // Offset 0..7 (8 B)
    /// <summary>租约签发时刻（单调帧毫秒；0 表示未绑定签发时刻、由调用方按瞬时租约评估）。</summary>
    public long IssuedAtMs { get; init; }

    // Offset 8..11 (4 B)
    /// <summary>租约有效窗口毫秒（&gt; 0 时在 [IssuedAtMs, IssuedAtMs + ValidWindowMs] 内有效；&lt;= 0 表示仅当帧有效）。</summary>
    public int ValidWindowMs { get; init; }

    // Offset 12..15 (4 B)
    /// <summary>授权或撤销的目标技能 ActionId（0 表示通配当前职业满足用途与分级上限的所有位移技能）。</summary>
    public uint ActionId { get; init; }

    // Offset 16 (1 B)
    /// <summary>本租约有效期内允许规划器最多消耗的充能层数（0 表示不放行消耗）。</summary>
    public byte MaxChargesToConsume { get; init; }

    // Offset 17 (1 B)
    /// <summary>规划器消费后至少必须保留的充能层数（<see cref="AllowLastCharge"/> 为 true 时忽略）。</summary>
    public byte MinChargesToReserve { get; init; }

    // Offset 18 (1 B)
    /// <summary>允许规划器使用该位移技能的战术用途位掩码。</summary>
    public MobilityUsageFlags AllowedUsage { get; init; }

    // Offset 19 (1 B)
    /// <summary>租约放行的最高位移分级（例如 <see cref="MobilityTier.Tier2Damaging"/>）。</summary>
    public MobilityTier MaxAllowedTier { get; init; }

    // Offset 20 (1 B)
    /// <summary>租约状态与控制标志。</summary>
    public MobilityLeaseFlags Flags { get; init; }

    // Offset 21 (1 B)
    /// <summary>多源协商优先级（数值越高优先级越高）。</summary>
    public byte Priority { get; init; }

    // Offset 22..23 (2 B)
    /// <summary>保留对齐字段（恒为 0）。</summary>
    public ushort Reserved { get; init; }

    /// <summary>当前租约是否处于激活授权态（未撤销）。</summary>
    public bool IsActive => (Flags & MobilityLeaseFlags.IsActive) != 0 && (Flags & MobilityLeaseFlags.Revoked) == 0;

    /// <summary>当前租约是否为 ACR 显式撤销声明。</summary>
    public bool IsRevoked => (Flags & MobilityLeaseFlags.Revoked) != 0;

    /// <summary>是否允许在常规窗口提前消费带威力突进/后跳。</summary>
    public bool AllowEarlyDamagingConsumption => (Flags & MobilityLeaseFlags.AllowEarlyDamagingConsumption) != 0;

    /// <summary>是否允许消费最后一层充能。</summary>
    public bool AllowLastCharge => (Flags & MobilityLeaseFlags.AllowLastCharge) != 0;

    /// <summary>是否限定仅在 MandatoryHard 救命危局下生效。</summary>
    public bool AllowEmergencyOnly => (Flags & MobilityLeaseFlags.AllowEmergencyOnly) != 0;

    /// <summary>租约截止时刻（当 <see cref="ValidWindowMs"/> &gt; 0 时饱和相加防溢出，否则等于 <see cref="IssuedAtMs"/>）。</summary>
    public long ExpiresAtMs => ValidWindowMs > 0
        ? (IssuedAtMs <= long.MaxValue - ValidWindowMs ? IssuedAtMs + ValidWindowMs : long.MaxValue)
        : IssuedAtMs;

    /// <summary>判断该租约是否匹配指定技能 ActionId（ActionId == 0 表示通配）。</summary>
    public bool MatchesAction(uint actionId) => ActionId == 0u || ActionId == actionId;

    /// <summary>判断该租约是否允许指定战术用途。</summary>
    public bool MatchesUsage(MobilityUsageFlags usage) => usage != MobilityUsageFlags.None && (AllowedUsage & usage) != 0;

    /// <summary>判断在时刻 <paramref name="nowMs"/> 租约是否已过期或尚未生效。</summary>
    public bool IsExpiredAt(long nowMs)
    {
        if (nowMs <= 0)
            return true;

        if (ValidWindowMs <= 0)
            return IssuedAtMs > 0 && nowMs != IssuedAtMs;

        if (IssuedAtMs <= 0)
            return true;

        if (nowMs < IssuedAtMs)
            return true;

        return (nowMs - IssuedAtMs) > ValidWindowMs;
    }

    /// <summary>签发一条面向机制避险规划器的位移授权租约。</summary>
    public static MobilityLease Grant(
        uint actionId,
        MobilityUsageFlags allowedUsage,
        int validWindowMs,
        long issuedAtMs = 0,
        byte maxChargesToConsume = 1,
        byte minChargesToReserve = 0,
        MobilityTier maxAllowedTier = MobilityTier.Tier2Damaging,
        bool allowEarlyDamagingConsumption = false,
        bool allowLastCharge = false,
        bool allowEmergencyOnly = false,
        byte priority = 0)
    {
        var flags = MobilityLeaseFlags.IsActive;
        if (allowEarlyDamagingConsumption)
            flags |= MobilityLeaseFlags.AllowEarlyDamagingConsumption;
        if (allowLastCharge)
            flags |= MobilityLeaseFlags.AllowLastCharge;
        if (allowEmergencyOnly)
            flags |= MobilityLeaseFlags.AllowEmergencyOnly;

        return new MobilityLease
        {
            IssuedAtMs = issuedAtMs,
            ValidWindowMs = Math.Max(0, validWindowMs),
            ActionId = actionId,
            MaxChargesToConsume = maxChargesToConsume,
            MinChargesToReserve = minChargesToReserve,
            AllowedUsage = allowedUsage,
            MaxAllowedTier = maxAllowedTier,
            Flags = flags,
            Priority = priority,
            Reserved = 0,
        };
    }

    /// <summary>签发一条允许规划器提前消费带威力突进/后跳（Tier 2）的便捷租约。</summary>
    public static MobilityLease GrantDamagingEarly(
        uint actionId,
        MobilityUsageFlags allowedUsage,
        int validWindowMs,
        long issuedAtMs = 0,
        byte maxChargesToConsume = 1,
        byte minChargesToReserve = 0,
        bool allowLastCharge = false,
        byte priority = 0) =>
        Grant(
            actionId: actionId,
            allowedUsage: allowedUsage,
            validWindowMs: validWindowMs,
            issuedAtMs: issuedAtMs,
            maxChargesToConsume: maxChargesToConsume,
            minChargesToReserve: minChargesToReserve,
            maxAllowedTier: MobilityTier.Tier2Damaging,
            allowEarlyDamagingConsumption: true,
            allowLastCharge: allowLastCharge,
            allowEmergencyOnly: false,
            priority: priority);

    /// <summary>显式撤销规划器在窗口内对指定（或全部）位移技能的非紧急调度权。</summary>
    public static MobilityLease Revoke(
        uint actionId = 0,
        int validWindowMs = 0,
        long issuedAtMs = 0,
        byte priority = byte.MaxValue) =>
        new()
        {
            IssuedAtMs = issuedAtMs,
            ValidWindowMs = Math.Max(0, validWindowMs),
            ActionId = actionId,
            MaxChargesToConsume = 0,
            MinChargesToReserve = 0,
            AllowedUsage = MobilityUsageFlags.None,
            MaxAllowedTier = MobilityTier.Tier0PureUtility,
            Flags = MobilityLeaseFlags.Revoked,
            Priority = priority,
            Reserved = 0,
        };

    /// <inheritdoc />
    public bool Equals(MobilityLease other) =>
        IssuedAtMs == other.IssuedAtMs
        && ValidWindowMs == other.ValidWindowMs
        && ActionId == other.ActionId
        && MaxChargesToConsume == other.MaxChargesToConsume
        && MinChargesToReserve == other.MinChargesToReserve
        && AllowedUsage == other.AllowedUsage
        && MaxAllowedTier == other.MaxAllowedTier
        && Flags == other.Flags
        && Priority == other.Priority
        && Reserved == other.Reserved;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is MobilityLease other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(IssuedAtMs);
        hash.Add(ValidWindowMs);
        hash.Add(ActionId);
        hash.Add(MaxChargesToConsume);
        hash.Add(MinChargesToReserve);
        hash.Add(AllowedUsage);
        hash.Add(MaxAllowedTier);
        hash.Add(Flags);
        hash.Add(Priority);
        hash.Add(Reserved);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(MobilityLease left, MobilityLease right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(MobilityLease left, MobilityLease right) => !left.Equals(right);
}
