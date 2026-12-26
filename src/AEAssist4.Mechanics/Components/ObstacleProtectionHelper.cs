using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 障碍物保护禁区计算辅助（零堆分配）：为受保护岩石/冰柱/石柱生成分散/死刑/直线分摊禁区，
/// 并自动跳过已被活跃地面 AoE 技能覆盖（注定毁灭）的障碍物。
/// </summary>
public static class ObstacleProtectionHelper
{
    /// <summary>判断某障碍物中心是否已被任意指定地面 AoE 技能的活跃咏唱覆盖。</summary>
    public static bool IsCoveredByActiveGroundAoe(
        in EncounterWorldView world,
        Vector2 obstaclePosXZ,
        float obstacleRadius,
        ReadOnlySpan<uint> coveringActionIds,
        float coveringRadiusYalms)
    {
        if (coveringActionIds.IsEmpty || coveringRadiusYalms <= 0f)
            return false;

        var threshold = coveringRadiusYalms + obstacleRadius;
        var thresholdSq = threshold * threshold;
        for (var i = 0; i < world.Actors.Length; i++)
        {
            ref readonly var a = ref world.Actors[i];
            if (!a.IsCasting || a.CastActionId == 0u)
                continue;

            var matched = false;
            for (var k = 0; k < coveringActionIds.Length; k++)
            {
                if (coveringActionIds[k] == a.CastActionId)
                {
                    matched = true;
                    break;
                }
            }
            if (!matched)
                continue;

            var castPos = a.HasCastLocation ? a.CastLocationXZ : a.PosXZ;
            if (Vector2.DistanceSquared(castPos, obstaclePosXZ) <= thresholdSq)
                return true;
        }
        return false;
    }

    /// <summary>为受保护的存活障碍物发射圆形 Minkowski 排斥禁区（radius = obs.HitboxRadius + dangerRadius）。</summary>
    public static void EmitCircleProtectionZones(
        in EncounterWorldView world,
        IMechanicSink sink,
        ReadOnlySpan<uint> protectedDataIds,
        float dangerRadiusYalms,
        float startSec,
        float endSec,
        uint baseHazardId,
        ReadOnlySpan<uint> skipCoveredByActionIds = default,
        float skipCoveringRadiusYalms = 5f,
        byte? excludeAnimState1 = null,
        byte? excludeAnimState2 = null,
        byte? excludeEventState = null,
        float dangerWeight = 6f,
        uint actionId = 0u)
    {
        if (protectedDataIds.IsEmpty)
            return;

        for (var i = 0; i < world.Actors.Length; i++)
        {
            ref readonly var actor = ref world.Actors[i];
            if (actor.IsDead || !MatchesProtectedActor(in actor, protectedDataIds, excludeAnimState1, excludeAnimState2, excludeEventState))
                continue;

            if (!skipCoveredByActionIds.IsEmpty
                && IsCoveredByActiveGroundAoe(in world, actor.PosXZ, actor.HitboxRadius, skipCoveredByActionIds, skipCoveringRadiusYalms))
            {
                continue;
            }

            var rad = actor.HitboxRadius + dangerRadiusYalms;
            var id = baseHazardId ^ unchecked((uint)actor.EntityId) ^ unchecked((uint)(actor.EntityId >> 32));
            sink.SubmitHazard(HazardSpec.Circle(
                actor.PosXZ, rad, startSec, endSec,
                HazardCertainty.DeterministicStatic, actor.EntityId, id, dangerWeight, actionId: actionId));
        }
    }

    /// <summary>
    /// 为直线分摊（LineStack）玩家发射受保护障碍物后方的锥形排斥阴影（防止射穿岩石）。
    /// 分摊类调用方应保持 <paramref name="actionId"/> 为 0，避免将保护锥写入可躲避伤害追踪表而破坏承伤豁免。
    /// </summary>
    public static void EmitLineStackProtectionCones(
        in EncounterWorldView world,
        IMechanicSink sink,
        Vector2 sourcePosXZ,
        ReadOnlySpan<uint> protectedDataIds,
        float halfWidthYalms,
        float maxRangeYalms,
        float startSec,
        float endSec,
        uint baseHazardId,
        ReadOnlySpan<uint> skipCoveredByActionIds = default,
        float skipCoveringRadiusYalms = 5f,
        byte? excludeAnimState1 = null,
        byte? excludeAnimState2 = null,
        byte? excludeEventState = null,
        float dangerWeight = 6f,
        uint actionId = 0u)
    {
        if (protectedDataIds.IsEmpty)
            return;

        for (var i = 0; i < world.Actors.Length; i++)
        {
            ref readonly var actor = ref world.Actors[i];
            if (actor.IsDead || !MatchesProtectedActor(in actor, protectedDataIds, excludeAnimState1, excludeAnimState2, excludeEventState))
                continue;

            if (!skipCoveredByActionIds.IsEmpty
                && IsCoveredByActiveGroundAoe(in world, actor.PosXZ, actor.HitboxRadius, skipCoveredByActionIds, skipCoveringRadiusYalms))
            {
                continue;
            }

            var toObs = actor.PosXZ - sourcePosXZ;
            var dist = toObs.Length();
            if (dist <= 0.1f)
                continue;

            var angle = MechanicsMath.FacingFromDirection(toObs);
            var halfAngle = MathF.Asin(Math.Clamp((halfWidthYalms + actor.HitboxRadius) / dist, 0f, 1f));
            var id = baseHazardId ^ unchecked((uint)actor.EntityId) ^ unchecked((uint)(actor.EntityId >> 32));
            sink.SubmitHazard(HazardSpec.Cone(
                sourcePosXZ, angle, MathF.Max(maxRangeYalms, 20f), halfAngle, startSec, endSec,
                HazardCertainty.DeterministicStatic, actor.EntityId, id, dangerWeight, actionId: actionId));
        }
    }

    /// <summary>判断实体是否属于存活且符合状态过滤条件的受保护障碍物。</summary>
    public static bool MatchesProtectedActor(
        in EncounterActor actor,
        ReadOnlySpan<uint> dataIds,
        byte? excludeAnimState1 = null,
        byte? excludeAnimState2 = null,
        byte? excludeEventState = null)
    {
        if (actor.DataId == 0u || actor.IsDead)
            return false;
        if (excludeAnimState1 is { } a1 && actor.AnimState1 == a1)
            return false;
        if (excludeAnimState2 is { } a2 && actor.AnimState2 == a2)
            return false;
        if (excludeEventState is { } es && actor.EventState == es)
            return false;

        for (var i = 0; i < dataIds.Length; i++)
        {
            if (dataIds[i] == actor.DataId)
                return true;
        }
        return false;
    }
}
