using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 自身为分摊点名目标时的队友聚集目标计算辅助（零堆分配）：
/// 剧情辅助/亲信（<c>IsNpcBuddy</c>）场景下主动向 NPC 密集集群靠拢并按集群离散度收紧聚集半径；
/// 真人小队仅在玩家远离全部可参与分摊的存活队友（无队友处于 <c>radius * 0.8</c> 内）时才引导回队集合，
/// 避免已贴近队友时双方互相追跑抖动，同时自动避开其他并发分摊点名者的禁区范围。
/// </summary>
public static class StackGatherHelper
{
    private const int MaxEligibleAllies = 8;

    /// <summary>
    /// 为自身点名圆形/月环分摊解析队友集群聚集中心与聚集半径（零堆分配）。
    /// 返回 <c>false</c> 表示无需主动移动（如无可用存活队友、真人小队已有队友处于分摊半径内，或全部队友位于其他并发分摊圈内）。
    /// </summary>
    public static bool TryResolveSelfGatherTarget(
        in EncounterWorldView world,
        float stackRadiusYalms,
        PartyBitMask forbiddenPlayers,
        ReadOnlySpan<ulong> excludedEntityIds,
        out Vector2 gatherCenterXZ,
        out float gatherRadiusYalms,
        bool isDonutStack = false,
        float donutInnerRadiusYalms = 0f,
        ReadOnlySpan<Vector2> avoidOtherStackCenters = default,
        PartyPositionMask allowedPositions = PartyPositionMask.All)
    {
        gatherCenterXZ = default;
        gatherRadiusYalms = 0f;

        if (world.Player.IsDead || world.Party.IsEmpty)
            return false;

        var selfId = world.Player.EntityId;
        var selfPos = world.Player.PosXZ;
        var effectiveRadius = MathF.Max(1f, stackRadiusYalms);
        var innerLimit = isDonutStack && donutInnerRadiusYalms > 0.5f
            ? MathF.Max(1f, donutInnerRadiusYalms - 0.5f)
            : effectiveRadius;
        var avoidRadiusSq = effectiveRadius * effectiveRadius;

        Span<Vector2> allPositions = stackalloc Vector2[MaxEligibleAllies];
        Span<Vector2> npcPositions = stackalloc Vector2[MaxEligibleAllies];
        var allCount = 0;
        var npcCount = 0;

        for (var i = 0; i < world.Party.Length; i++)
        {
            ref readonly var member = ref world.Party[i];
            if (member.EntityId == 0UL || member.EntityId == selfId || member.IsDead)
                continue;
            if (member.PartySlot >= 0 && forbiddenPlayers.Has(member.PartySlot))
                continue;
            if (allowedPositions != PartyPositionMask.All && member.PartyPosition != PartyPosition.None
                && (allowedPositions & member.PartyPosition.ToMask()) == PartyPositionMask.None)
                continue;
            if (ContainsEntityId(excludedEntityIds, member.EntityId))
                continue;
            if (IsInsideAnyAvoidCircle(member.PosXZ, avoidOtherStackCenters, avoidRadiusSq))
                continue;

            if (member.IsNpcBuddy && npcCount < MaxEligibleAllies)
                npcPositions[npcCount++] = member.PosXZ;
            if (allCount < MaxEligibleAllies)
                allPositions[allCount++] = member.PosXZ;
        }

        var hasNpcBuddy = npcCount > 0;
        var candidates = hasNpcBuddy ? npcPositions[..npcCount] : allPositions[..allCount];
        if (!TryComputeClusterTarget(selfPos, candidates, innerLimit, hasNpcBuddy, out var center, out var medoid, out gatherRadiusYalms))
            return false;

        var arena = world.Arena.ToArenaBounds();
        gatherCenterXZ = !arena.IsUnbounded && !arena.ContainsPlayer(center) ? medoid : center;
        return true;
    }

    /// <summary>
    /// 为自身点名直线分摊解析施法起点指向队友集群的走廊目标与最小沿轴距离（零堆分配）。
    /// </summary>
    public static bool TryResolveSelfLineStackTarget(
        in EncounterWorldView world,
        Vector2 sourcePosXZ,
        float halfWidthYalms,
        float lengthYalms,
        out Vector2 gatherCenterXZ,
        out float minAlongYalms,
        PartyBitMask forbiddenPlayers = default,
        ReadOnlySpan<ulong> excludedEntityIds = default,
        PartyPositionMask allowedPositions = PartyPositionMask.All)
    {
        gatherCenterXZ = default;
        minAlongYalms = 1.5f;

        var gatherSpanRadius = MathF.Max(5.5f, MathF.Max(0.5f, halfWidthYalms) * 2f);
        if (!TryResolveSelfGatherTarget(
                in world,
                gatherSpanRadius,
                forbiddenPlayers,
                excludedEntityIds,
                out gatherCenterXZ,
                out _,
                allowedPositions: allowedPositions))
        {
            return false;
        }

        var distToCluster = Vector2.Distance(sourcePosXZ, gatherCenterXZ);
        var maxAlong = MathF.Max(1.5f, lengthYalms - 1.0f);
        var backOffset = MathF.Max(1.5f, MathF.Max(0.5f, halfWidthYalms) * 0.5f);
        minAlongYalms = MathF.Min(maxAlong, MathF.Max(1.5f, distToCluster - backOffset));
        return true;
    }

    /// <summary>
    /// 基于宿主 <see cref="PartyMemberSnapshot"/> 切片为无脚本通用分摊头标解析自身聚集目标（零堆分配）。
    /// </summary>
    public static bool TryResolveSelfGatherTarget(
        ulong selfId,
        Vector2 selfPosXZ,
        ReadOnlySpan<PartyMemberSnapshot> party,
        float stackRadiusYalms,
        ReadOnlySpan<ulong> excludedEntityIds,
        ReadOnlySpan<Vector2> avoidOtherStackCenters,
        out Vector2 gatherCenterXZ,
        out float gatherRadiusYalms)
    {
        gatherCenterXZ = default;
        gatherRadiusYalms = 0f;

        if (party.IsEmpty)
            return false;

        var effectiveRadius = MathF.Max(1f, stackRadiusYalms);
        var avoidRadiusSq = effectiveRadius * effectiveRadius;

        Span<Vector2> allPositions = stackalloc Vector2[MaxEligibleAllies];
        Span<Vector2> npcPositions = stackalloc Vector2[MaxEligibleAllies];
        var allCount = 0;
        var npcCount = 0;

        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == 0UL || member.ObjectId == selfId || member.IsDead == true)
                continue;
            if (member.PositionYalms is not { } pos3D || !float.IsFinite(pos3D.X) || !float.IsFinite(pos3D.Z))
                continue;
            if (ContainsEntityId(excludedEntityIds, member.ObjectId))
                continue;

            var posXZ = new Vector2(pos3D.X, pos3D.Z);
            if (IsInsideAnyAvoidCircle(posXZ, avoidOtherStackCenters, avoidRadiusSq))
                continue;

            if (member.IsNpcBuddy && npcCount < MaxEligibleAllies)
                npcPositions[npcCount++] = posXZ;
            if (allCount < MaxEligibleAllies)
                allPositions[allCount++] = posXZ;
        }

        var hasNpcBuddy = npcCount > 0;
        var candidates = hasNpcBuddy ? npcPositions[..npcCount] : allPositions[..allCount];
        if (!TryComputeClusterTarget(selfPosXZ, candidates, effectiveRadius, hasNpcBuddy, out gatherCenterXZ, out _, out gatherRadiusYalms))
            return false;

        return true;
    }

    private static bool TryComputeClusterTarget(
        Vector2 selfPosXZ,
        ReadOnlySpan<Vector2> candidates,
        float innerLimit,
        bool hasNpcBuddy,
        out Vector2 centroidXZ,
        out Vector2 medoidXZ,
        out float gatherRadiusYalms)
    {
        centroidXZ = default;
        medoidXZ = default;
        gatherRadiusYalms = 0f;

        var count = candidates.Length;
        if (count == 0)
            return false;

        if (!hasNpcBuddy)
        {
            var nearbyRadius = MathF.Max(1f, innerLimit * 0.8f);
            var nearbyRadiusSq = nearbyRadius * nearbyRadius;
            for (var i = 0; i < count; i++)
            {
                if (Vector2.DistanceSquared(selfPosXZ, candidates[i]) <= nearbyRadiusSq)
                    return false;
            }
        }

        var neighborRadiusSq = innerLimit * innerLimit;
        var bestIdx = 0;
        var bestClusterSize = -1;
        var bestDistToSelfSq = float.PositiveInfinity;

        for (var i = 0; i < count; i++)
        {
            var clusterSize = 0;
            for (var j = 0; j < count; j++)
            {
                if (Vector2.DistanceSquared(candidates[i], candidates[j]) <= neighborRadiusSq)
                    clusterSize++;
            }

            var distSq = Vector2.DistanceSquared(selfPosXZ, candidates[i]);
            if (clusterSize > bestClusterSize
                || (clusterSize == bestClusterSize && distSq < bestDistToSelfSq))
            {
                bestIdx = i;
                bestClusterSize = clusterSize;
                bestDistToSelfSq = distSq;
            }
        }

        medoidXZ = candidates[bestIdx];
        var sum = Vector2.Zero;
        var memberCount = 0;
        for (var j = 0; j < count; j++)
        {
            if (Vector2.DistanceSquared(medoidXZ, candidates[j]) <= neighborRadiusSq)
            {
                sum += candidates[j];
                memberCount++;
            }
        }

        centroidXZ = memberCount > 0 ? sum / memberCount : medoidXZ;
        var maxSpread = 0f;
        for (var j = 0; j < count; j++)
        {
            if (Vector2.DistanceSquared(medoidXZ, candidates[j]) <= neighborRadiusSq)
            {
                var d = Vector2.Distance(centroidXZ, candidates[j]);
                if (d > maxSpread)
                    maxSpread = d;
            }
        }

        if (hasNpcBuddy)
        {
            var maxNpcGather = MathF.Max(1f, innerLimit * 0.65f);
            gatherRadiusYalms = Math.Clamp(innerLimit - 0.75f - maxSpread, 1f, maxNpcGather);
        }
        else
        {
            var maxHumanGather = MathF.Max(1f, innerLimit * 0.8f);
            gatherRadiusYalms = Math.Clamp(innerLimit - 0.5f - (maxSpread * 0.5f), 1f, maxHumanGather);
        }

        return true;
    }

    private static bool ContainsEntityId(ReadOnlySpan<ulong> ids, ulong entityId)
    {
        for (var i = 0; i < ids.Length; i++)
        {
            if (ids[i] == entityId)
                return true;
        }
        return false;
    }

    private static bool IsInsideAnyAvoidCircle(Vector2 posXZ, ReadOnlySpan<Vector2> centers, float radiusSq)
    {
        for (var i = 0; i < centers.Length; i++)
        {
            if (Vector2.DistanceSquared(posXZ, centers[i]) <= radiusSq)
                return true;
        }
        return false;
    }
}
