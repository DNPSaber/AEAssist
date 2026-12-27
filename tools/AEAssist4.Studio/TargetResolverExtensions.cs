using System.Numerics;

namespace AEAssist4.Studio;

/// <summary>目标筛选标志位（移植自 BMR <c>StrategyPartyFiltering</c>）。</summary>
[Flags]
public enum TargetPartyFilter
{
    /// <summary>无额外过滤。</summary>
    None = 0,
    /// <summary>包含自身。</summary>
    IncludeSelf = 1 << 0,
    /// <summary>排除防护职业。</summary>
    ExcludeTanks = 1 << 1,
    /// <summary>排除治疗职业。</summary>
    ExcludeHealers = 1 << 2,
    /// <summary>排除近战输出。</summary>
    ExcludeMelee = 1 << 3,
    /// <summary>排除远程输出。</summary>
    ExcludeRanged = 1 << 4,
    /// <summary>排除当前无预计受击伤害的小队成员。</summary>
    ExcludeNoPredictedDamage = 1 << 5,
}

/// <summary>目标解析使用的小队成员轻量快照。</summary>
public readonly record struct PartyMemberSnapshot(
    int Slot,
    ulong ActorId,
    uint CurrentHp,
    uint MaxHp,
    bool IsDead,
    MitigationRole Role,
    Vector2 PositionXZ);

/// <summary>
/// 移植自 BMR <c>TargetResolver</c> 的目标筛选与标点极坐标偏移解析辅助工具。
/// </summary>
public static class TargetResolverExtensions
{
    /// <summary>按 <see cref="TargetPartyFilter"/>（含 <c>ExcludeNoPredictedDamage</c>）筛选小队成员。</summary>
    public static List<PartyMemberSnapshot> FilterPartyMembers(
        this IReadOnlyList<PartyMemberSnapshot> party,
        int playerSlot,
        TargetPartyFilter filter,
        ulong predictedDamageSlotMask = 0ul)
    {
        ArgumentNullException.ThrowIfNull(party);

        var result = new List<PartyMemberSnapshot>(party.Count);
        var excludeNoPredicted = (filter & TargetPartyFilter.ExcludeNoPredictedDamage) != 0;
        if (excludeNoPredicted && predictedDamageSlotMask == 0ul)
            return result;

        var includeSelf = (filter & TargetPartyFilter.IncludeSelf) != 0;
        for (var i = 0; i < party.Count; i++)
        {
            var member = party[i];
            if (member.Slot is < 0 or >= 64)
                continue;
            if (!includeSelf && member.Slot == playerSlot)
                continue;
            if (excludeNoPredicted && (predictedDamageSlotMask & (1ul << member.Slot)) == 0ul)
                continue;
            if (IsRoleExcluded(member.Role, filter))
                continue;

            result.Add(member);
        }

        return result;
    }

    /// <summary>在符合筛选条件（含 <c>ExcludeNoPredictedDamage</c>）的存活队员中返回当前血量最低者。</summary>
    public static PartyMemberSnapshot? ResolveLowestHpPartyMember(
        this IReadOnlyList<PartyMemberSnapshot> party,
        int playerSlot,
        TargetPartyFilter filter,
        ulong predictedDamageSlotMask = 0ul)
    {
        ArgumentNullException.ThrowIfNull(party);

        var excludeNoPredicted = (filter & TargetPartyFilter.ExcludeNoPredictedDamage) != 0;
        if (excludeNoPredicted && predictedDamageSlotMask == 0ul)
            return null;

        var includeSelf = (filter & TargetPartyFilter.IncludeSelf) != 0;
        PartyMemberSnapshot? best = null;
        var bestHp = uint.MaxValue;

        for (var i = 0; i < party.Count; i++)
        {
            var member = party[i];
            if (member.IsDead || member.Slot is < 0 or >= 64)
                continue;
            if (!includeSelf && member.Slot == playerSlot)
                continue;
            if (excludeNoPredicted && (predictedDamageSlotMask & (1ul << member.Slot)) == 0ul)
                continue;
            if (IsRoleExcluded(member.Role, filter))
                continue;

            if (best is null || member.CurrentHp < bestHp)
            {
                best = member;
                bestHp = member.CurrentHp;
            }
        }

        return best;
    }

    /// <summary>计算锚点沿 FFXIV 极坐标方向（角度制，<c>0° = +Z</c> 顺时针）偏移后的目标 XZ 坐标。</summary>
    public static Vector2 ResolvePolarOffset(Vector2 anchorXZ, float distanceYalms, float angleDeg)
    {
        if (!float.IsFinite(anchorXZ.X) || !float.IsFinite(anchorXZ.Y) || !float.IsFinite(distanceYalms) || !float.IsFinite(angleDeg))
            return anchorXZ;

        var rad = angleDeg * (MathF.PI / 180f);
        var dir = new Vector2(MathF.Sin(rad), MathF.Cos(rad));
        return anchorXZ + (dir * distanceYalms);
    }

    /// <summary>根据标点字典与极坐标偏移解析目标 XZ 坐标。</summary>
    public static bool TryResolveWaymarkOffset(
        this IReadOnlyDictionary<string, Vector2> waymarks,
        string waymarkKey,
        float distanceYalms,
        float angleDeg,
        out Vector2 resolvedXZ)
    {
        ArgumentNullException.ThrowIfNull(waymarks);

        if (string.IsNullOrWhiteSpace(waymarkKey) || !waymarks.TryGetValue(waymarkKey, out var anchor))
        {
            resolvedXZ = Vector2.Zero;
            return false;
        }

        resolvedXZ = ResolvePolarOffset(anchor, distanceYalms, angleDeg);
        return float.IsFinite(resolvedXZ.X) && float.IsFinite(resolvedXZ.Y);
    }

    private static bool IsRoleExcluded(MitigationRole role, TargetPartyFilter filter) => role switch
    {
        MitigationRole.Tank => (filter & TargetPartyFilter.ExcludeTanks) != 0,
        MitigationRole.Healer => (filter & TargetPartyFilter.ExcludeHealers) != 0,
        MitigationRole.Melee => (filter & TargetPartyFilter.ExcludeMelee) != 0,
        MitigationRole.Ranged => (filter & TargetPartyFilter.ExcludeRanged) != 0,
        _ => false,
    };
}
