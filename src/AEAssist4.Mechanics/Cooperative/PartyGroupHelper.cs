using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>并发分摊/站位机制的分组语义模式。</summary>
public enum PartyGroupingMode : byte
{
    /// <summary>自动根据当前活跃点名数与点名者站位推断轻锐（2组）/职能（2组）/搭档（4组）。</summary>
    Auto = 0,
    /// <summary>轻锐双组（G1: MT/H1/D1/D3，G2: ST/H2/D2/D4）。</summary>
    LightParty = 1,
    /// <summary>四组搭档配对（4×2）。</summary>
    PartnerPairs = 2,
    /// <summary>职能双组（TH 支援组 vs DPS 输出组）。</summary>
    RoleSplit = 3,
    /// <summary>不启用固定分组绑定（自由分配）。</summary>
    Free = 4
}

/// <summary>四组双人搭档配对预设。</summary>
public enum PartnerPairPreset : byte
{
    /// <summary>主流支援+近战/远程配对：MT+D1、ST+D2、H1+D3、H2+D4。</summary>
    SupportMelee = 0,
    /// <summary>时钟位邻近配对：MT+D3、ST+D4、H1+D1、H2+D2。</summary>
    ClockAdjacent = 1
}

/// <summary>
/// 高难副本共享分组原语（零堆分配）：统一收拢轻锐 G1/G2、TH/DPS 职能分组、4×2 搭档配对与标准八方时钟方向。
/// </summary>
public static class PartyGroupHelper
{
    /// <summary>支援职能（MT/ST/H1/H2）站位掩码。</summary>
    public const PartyPositionMask SupportsMask =
        PartyPositionMask.MT | PartyPositionMask.ST | PartyPositionMask.H1 | PartyPositionMask.H2;

    /// <summary>输出职能（D1/D2/D3/D4）站位掩码。</summary>
    public const PartyPositionMask DpsMask =
        PartyPositionMask.D1 | PartyPositionMask.D2 | PartyPositionMask.D3 | PartyPositionMask.D4;

    private const float InvSqrt2 = 0.70710678f;

    /// <summary>将站位映射到所属轻锐小队掩码（G1 或 G2；未知返回 None）。</summary>
    public static PartyPositionMask ResolveLightPartyMask(PartyPosition pos)
    {
        if (pos == PartyPosition.None)
            return PartyPositionMask.None;
        var bit = pos.ToMask();
        if ((ChoreographyParsing.Group1Mask & bit) != PartyPositionMask.None)
            return ChoreographyParsing.Group1Mask;
        if ((ChoreographyParsing.Group2Mask & bit) != PartyPositionMask.None)
            return ChoreographyParsing.Group2Mask;
        return PartyPositionMask.None;
    }

    /// <summary>判断两个已知站位是否属于同一轻锐小队。</summary>
    public static bool AreSameLightParty(PartyPosition a, PartyPosition b)
    {
        var ma = ResolveLightPartyMask(a);
        return ma != PartyPositionMask.None && ma == ResolveLightPartyMask(b);
    }

    /// <summary>判断两个已知站位是否分属对侧轻锐小队。</summary>
    public static bool AreOppositeLightParties(PartyPosition a, PartyPosition b)
    {
        var ma = ResolveLightPartyMask(a);
        var mb = ResolveLightPartyMask(b);
        return ma != PartyPositionMask.None && mb != PartyPositionMask.None && ma != mb;
    }

    /// <summary>将站位映射到 TH 支援组或 DPS 输出组掩码（未知返回 None）。</summary>
    public static PartyPositionMask ResolveRoleSplitMask(PartyPosition pos)
    {
        if (pos == PartyPosition.None)
            return PartyPositionMask.None;
        var bit = pos.ToMask();
        if ((SupportsMask & bit) != PartyPositionMask.None)
            return SupportsMask;
        if ((DpsMask & bit) != PartyPositionMask.None)
            return DpsMask;
        return PartyPositionMask.None;
    }

    /// <summary>将站位映射到所属双人搭档掩码（未知返回 None）。</summary>
    public static PartyPositionMask ResolvePartnerPairMask(
        PartyPosition pos,
        PartnerPairPreset preset = PartnerPairPreset.SupportMelee)
    {
        if (preset == PartnerPairPreset.ClockAdjacent)
        {
            return pos switch
            {
                PartyPosition.MT or PartyPosition.D3 => PartyPositionMask.MT | PartyPositionMask.D3,
                PartyPosition.ST or PartyPosition.D4 => PartyPositionMask.ST | PartyPositionMask.D4,
                PartyPosition.H1 or PartyPosition.D1 => PartyPositionMask.H1 | PartyPositionMask.D1,
                PartyPosition.H2 or PartyPosition.D2 => PartyPositionMask.H2 | PartyPositionMask.D2,
                _ => PartyPositionMask.None
            };
        }

        return pos switch
        {
            PartyPosition.MT or PartyPosition.D1 => PartyPositionMask.MT | PartyPositionMask.D1,
            PartyPosition.ST or PartyPosition.D2 => PartyPositionMask.ST | PartyPositionMask.D2,
            PartyPosition.H1 or PartyPosition.D3 => PartyPositionMask.H1 | PartyPositionMask.D3,
            PartyPosition.H2 or PartyPosition.D4 => PartyPositionMask.H2 | PartyPositionMask.D4,
            _ => PartyPositionMask.None
        };
    }

    /// <summary>
    /// 返回标准 FF14 八方时钟位单位方向向量（北 N=(0,-1)，东 E=(+1,0)，顺时针：MT/D4/H2/D2/ST/D1/H1/D3）。
    /// </summary>
    public static Vector2 GetStandardClockDirectionXZ(PartyPosition pos) => pos switch
    {
        PartyPosition.MT => new Vector2(0f, -1f),
        PartyPosition.D4 => new Vector2(InvSqrt2, -InvSqrt2),
        PartyPosition.H2 => new Vector2(1f, 0f),
        PartyPosition.D2 => new Vector2(InvSqrt2, InvSqrt2),
        PartyPosition.ST => new Vector2(0f, 1f),
        PartyPosition.D1 => new Vector2(-InvSqrt2, InvSqrt2),
        PartyPosition.H1 => new Vector2(-1f, 0f),
        PartyPosition.D3 => new Vector2(-InvSqrt2, -InvSqrt2),
        _ => new Vector2(0f, -1f)
    };

    /// <summary>
    /// 根据分组模式与全部活跃点名者站位，解析第 <paramref name="carrierIndex"/> 个点名者所属的分组掩码。
    /// 返回 <c>true</c> 表示成功解析出互斥的分组绑定；否则 <paramref name="groupMask"/> 置为 <see cref="PartyPositionMask.All"/>。
    /// </summary>
    public static bool TryResolveCarrierGroupMask(
        PartyGroupingMode mode,
        ReadOnlySpan<PartyPosition> carrierPositions,
        int carrierIndex,
        out PartyPositionMask groupMask,
        PartnerPairPreset partnerPreset = PartnerPairPreset.SupportMelee)
    {
        groupMask = PartyPositionMask.All;
        if ((uint)carrierIndex >= (uint)carrierPositions.Length || mode == PartyGroupingMode.Free)
            return false;

        var count = carrierPositions.Length;
        if (count == 2 && mode is PartyGroupingMode.Auto or PartyGroupingMode.LightParty)
        {
            var lp0 = ResolveLightPartyMask(carrierPositions[0]);
            var lp1 = ResolveLightPartyMask(carrierPositions[1]);
            if (lp0 != PartyPositionMask.None && lp1 != PartyPositionMask.None && lp0 != lp1)
            {
                groupMask = carrierIndex == 0 ? lp0 : lp1;
                return true;
            }
            if (mode == PartyGroupingMode.LightParty)
                return false;
        }

        if (count == 2 && mode is PartyGroupingMode.Auto or PartyGroupingMode.RoleSplit)
        {
            var r0 = ResolveRoleSplitMask(carrierPositions[0]);
            var r1 = ResolveRoleSplitMask(carrierPositions[1]);
            if (r0 != PartyPositionMask.None && r1 != PartyPositionMask.None && r0 != r1)
            {
                groupMask = carrierIndex == 0 ? r0 : r1;
                return true;
            }
            if (mode == PartyGroupingMode.RoleSplit)
                return false;
        }

        if (mode == PartyGroupingMode.PartnerPairs || (mode == PartyGroupingMode.Auto && count == 4))
        {
            if (count < 2 || count > 4)
                return false;
            var usedPairs = PartyPositionMask.None;
            for (var i = 0; i < count; i++)
            {
                var pair = ResolvePartnerPairMask(carrierPositions[i], partnerPreset);
                if (pair == PartyPositionMask.None || (usedPairs & pair) != PartyPositionMask.None)
                    return false;
                usedPairs |= pair;
            }

            groupMask = ResolvePartnerPairMask(carrierPositions[carrierIndex], partnerPreset);
            return groupMask != PartyPositionMask.None;
        }

        return false;
    }

    /// <summary>
    /// 当多点名分摊因随机落入同一轻锐等原因无法按主分组模式唯一绑定时，按职能分裂→搭档配对→最近点名者顺序
    /// 为非点名本机确定唯一分摊目标索引（零堆分配），供其余点名者继续发射防叠炸排斥危险。
    /// </summary>
    internal static int ResolveFallbackCarrierIndex(
        PartyGroupingMode mode,
        ReadOnlySpan<PartyPosition> carrierPositions,
        ReadOnlySpan<Vector2> carrierPositionsXZ,
        PartyPosition selfPosition,
        Vector2 selfPosXZ,
        PartnerPairPreset partnerPreset = PartnerPairPreset.SupportMelee)
    {
        var count = Math.Min(carrierPositions.Length, carrierPositionsXZ.Length);
        if (count <= 0)
            return -1;

        var selfPosBit = selfPosition != PartyPosition.None
            ? selfPosition.ToMask()
            : PartyPositionMask.None;
        if (mode != PartyGroupingMode.Free && selfPosBit != PartyPositionMask.None)
        {
            if (mode != PartyGroupingMode.RoleSplit)
            {
                for (var v = 0; v < count; v++)
                {
                    if (TryResolveCarrierGroupMask(PartyGroupingMode.RoleSplit, carrierPositions[..count], v, out var roleMask, partnerPreset)
                        && (roleMask & selfPosBit) != PartyPositionMask.None)
                        return v;
                }
            }

            if (mode != PartyGroupingMode.PartnerPairs)
            {
                for (var v = 0; v < count; v++)
                {
                    if (TryResolveCarrierGroupMask(PartyGroupingMode.PartnerPairs, carrierPositions[..count], v, out var pairMask, partnerPreset)
                        && (pairMask & selfPosBit) != PartyPositionMask.None)
                        return v;
                }
            }
        }

        var nearestIdx = 0;
        var nearestDistSq = float.PositiveInfinity;
        for (var v = 0; v < count; v++)
        {
            var dSq = Vector2.DistanceSquared(selfPosXZ, carrierPositionsXZ[v]);
            if (dSq < nearestDistSq)
            {
                nearestDistSq = dSq;
                nearestIdx = v;
            }
        }
        return nearestIdx;
    }
}
