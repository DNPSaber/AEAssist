using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Mechanics;

/// <summary>AutoHazardSensor 几何过滤、危险原语构造与实体位置解析分部。</summary>
public sealed partial class AutoHazardSensor
{
    internal static float? ReadCastFacing(in EntitySnapshot caster) =>
        caster.CastRotation is { } rotation && float.IsFinite(rotation) ? rotation : null;

    private static bool ShouldEmitAutoGeometry(in ActionGeometryInfo geom, bool isOnlineAoe, float hitboxRadius = 0f)
    {
        if (geom.CastType is not (2 or 3 or 4 or 5 or 7 or 8 or 10 or 11 or 12 or 13 or 14))
            return false;

        // CastType 8（矩形至目标）在游戏 Action 表中 EffectRange 恒为 0，仅依赖 XAxisModifier 定义宽度。
        if (geom.CastType == 8)
            return (geom.XAxisModifier > 0 && geom.XAxisModifier * 0.5f <= MaxAutoLineHalfWidthYalms)
                || (geom.EffectRange > 0.5f && geom.EffectRange <= 44f);

        if (geom.EffectRange <= 0.5f)
            return false;

        if (geom.CastType is 2 or 5 or 7)
        {
            var effectiveRadius = geom.CastType == 5 ? geom.EffectRange + hitboxRadius : geom.EffectRange;
            if (effectiveRadius >= MaxAutoCircleRadiusYalms)
                return false;

            if (!isOnlineAoe && IsNonAvoidableCircleOmen(geom.OmenId, effectiveRadius))
                return false;

            if (!isOnlineAoe
                && geom.CastType is 2 or 5
                && geom.OmenId == 0
                && !geom.HasOmenPath
                && !geom.TargetArea
                && effectiveRadius >= UnmarkedRaidwideMinRadiusYalms)
            {
                return false;
            }
        }

        // CastType 3/13 的 360° 扇形实际发射满圆，适用 50y 满圆上限。
        if (geom.CastType is 3 or 13
            && geom.DonutInnerRatio is not (> 0f and < 1f)
            && geom.ConeHalfAngleRad >= MathF.PI - 1e-3f)
        {
            var effectiveRadius = geom.CastType == 3 ? geom.EffectRange + hitboxRadius : geom.EffectRange;
            if (effectiveRadius >= MaxAutoCircleRadiusYalms)
                return false;
        }

        // 扇形/月环（CastType 3/10/13）在 7.x 副本中常见 60y~100y 射程（安全区在侧翼或内环），施加 100y 合理性上限。
        if (geom.CastType is 3 or 10 or 13 && geom.EffectRange > AutoDirectionalOrDonutMaxRangeYalms)
            return false;

        // 超长直线与十字能否侧移躲开取决于半宽，且须具备预警 Omen 或在线白名单依据。
        if (geom.CastType is 4 or 11 or 12 && geom.EffectRange > 44f)
        {
            return (geom.OmenId != 0 || geom.HasOmenPath || isOnlineAoe)
                && geom.XAxisModifier > 0
                && geom.XAxisModifier * 0.5f <= MaxAutoLineHalfWidthYalms;
        }

        return true;
    }

    /// <summary>
    /// 无界场景（野外/挖宝/深宫小怪层）裁掉远离玩家的超远施法危险原语，避免百米外 FATE/邻房怪物挤占传感槽位。
    /// </summary>
    private static bool IsFarUnboundedHazard(in HazardPrimitive hazard, Vector2 playerXZ)
    {
        Vector2 center;
        float boundingRadius;
        switch (hazard.Kind)
        {
            case HazardKind.Circle:
            case HazardKind.Donut:
            case HazardKind.Cone:
            case HazardKind.DonutSector:
            case HazardKind.Polygon:
                center = hazard.Origin;
                boundingRadius = hazard.Param1;
                break;
            case HazardKind.Rect:
                center = hazard.Origin;
                boundingRadius = MathF.Max(hazard.Param1, hazard.Param3) + hazard.Param2;
                break;
            case HazardKind.Cross:
                center = hazard.Origin;
                boundingRadius = hazard.Param1 + hazard.Param2;
                break;
            case HazardKind.Capsule:
                center = (hazard.Origin + hazard.SecondaryPoint) * 0.5f;
                boundingRadius = (Vector2.Distance(hazard.Origin, hazard.SecondaryPoint) * 0.5f) + hazard.Param1;
                break;
            default:
                return false;
        }

        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(boundingRadius))
            return false;

        return IsDistanceBeyondCutoff(center, playerXZ, MathF.Max(0f, boundingRadius) + UnboundedFarCasterCullMarginYalms);
    }

    private static bool IsDistanceBeyondCutoff(Vector2 a, Vector2 b, float cutoff)
    {
        if (!float.IsFinite(cutoff) || cutoff <= 0f)
            return false;
        return Vector2.DistanceSquared(a, b) > cutoff * cutoff;
    }

    private bool TryBuildGeometryHazard(
        in EntitySnapshot caster,
        in ActionGeometryInfo geom,
        uint actionId,
        float castRemainingSec,
        float nowSec,
        ulong playerId,
        in PlayerSnapshot player,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party,
        out HazardPrimitive hazard)
    {
        hazard = default;
        var hasCasterPos = caster.PositionYalms is not null;
        var casterPosXZ = caster.PositionYalms is { } cp ? new Vector2(cp.X, cp.Z) : Vector2.Zero;
        var hitboxRadius = caster.HitboxRadiusYalms is { } hr && float.IsFinite(hr) && hr > 0f ? hr : 0f;

        var explicitCastTargetId = caster.CastTargetObjectId is { } ct && ct != 0UL ? ct : 0UL;
        var resolvedTargetId = explicitCastTargetId != 0UL
            ? explicitCastTargetId
            : (caster.CurrentTargetObjectId ?? 0UL);
        var hasCastLoc = caster.CastLocation is { } castLoc
            && float.IsFinite(castLoc.X)
            && float.IsFinite(castLoc.Z)
            && (geom.TargetArea || castLoc.LengthSquared() > 1e-4f);
        var castLocXZ = hasCastLoc ? new Vector2(caster.CastLocation!.Value.X, caster.CastLocation.Value.Z) : Vector2.Zero;

        var startSec = nowSec + MathF.Max(0f, castRemainingSec - CastSettlementWindowSec);
        var endSec = nowSec + MathF.Max(0.15f, castRemainingSec);
        var id = ComputeStableId(0x4341_0000u, actionId, caster.ObjectId);
        var range = (float)geom.EffectRange;
        var halfWidth = MathF.Max(1.0f, geom.XAxisModifier * 0.5f);
        var castFacing = ReadCastFacing(in caster);
        var facing = castFacing ?? caster.FacingRadians ?? 0f;

        // CastType 8：从施法者指向目标实体或落点的定向矩形（不加半圆帽、不误用 CastLocation 作起点）。
        if (geom.CastType == 8)
        {
            if (!hasCasterPos)
                return false;

            var chargeTargetId = !geom.TargetArea
                ? (explicitCastTargetId != 0UL && explicitCastTargetId != caster.ObjectId
                    ? explicitCastTargetId
                    : (resolvedTargetId != 0UL && resolvedTargetId != caster.ObjectId ? resolvedTargetId : 0UL))
                : 0UL;

            // 非定点冲锋若锁定玩家自身，矩形终点会每帧随玩家实时坐标移动，无法靠走位躲开；
            // 与 CastType 2 自身分散圆、自身头标及自身连线保持一致，直接跳过以免触发无休止避险追逐。
            if (playerId != 0UL && chargeTargetId == playerId)
                return false;

            var chargeCertainty = chargeTargetId != 0UL && IsAllyTarget(chargeTargetId, playerId, entities, party)
                ? HazardCertainty.AllyOwnedDynamic
                : HazardCertainty.DeterministicStatic;
            // 指向活跃直线分摊宿主（525/527/568/719，含单人任务友方 NPC 队友）的 CastType 8 直线读条属于直线分摊而非规避冲锋，直接抑制避让矩形。
            if (chargeTargetId != 0UL && IsActiveLineStackCarrier(chargeTargetId, nowSec))
                return false;
            var chargeOwnerId = chargeCertainty == HazardCertainty.AllyOwnedDynamic ? chargeTargetId : caster.ObjectId;

            Vector2 chargeEnd = default;
            var hasChargeEnd = false;
            if (chargeTargetId != 0UL
                && TryResolveEntityPos(chargeTargetId, playerId, entities, party, in player, out var resolvedEnd))
            {
                chargeEnd = resolvedEnd;
                hasChargeEnd = true;
            }
            else if (hasCastLoc)
            {
                chargeEnd = castLocXZ;
                hasChargeEnd = true;
            }

            if (hasChargeEnd)
            {
                var delta = chargeEnd - casterPosXZ;
                var dist = delta.Length();
                if (dist > 0.01f)
                {
                    hazard = HazardPrimitive.CreateRect(
                        casterPosXZ,
                        MathF.Atan2(delta.X, delta.Y),
                        dist,
                        halfWidth,
                        backLengthYalms: 0f,
                        startSec,
                        endSec,
                        chargeCertainty,
                        ownerEntityId: chargeOwnerId,
                        id: id);
                    return true;
                }
            }

            if (range > 0.5f)
            {
                hazard = HazardPrimitive.CreateRect(
                    casterPosXZ, facing, range, halfWidth, backLengthYalms: 0f,
                    startSec, endSec, chargeCertainty, ownerEntityId: chargeOwnerId, id: id);
                return true;
            }

            return false;
        }

        Vector2 origin;
        var certainty = HazardCertainty.DeterministicStatic;
        var ownerEntityId = caster.ObjectId;

        switch (geom.CastType)
        {
            case 2:
            {
                // 仅当 Range > 0 且非 TargetArea 时才是以非自身目标为圆心的圆形 AoE；Range == 0 是施法者自身中心 PBAoE。
                var isTargetCenteredCircle = !geom.TargetArea
                    && geom.Range > 0
                    && resolvedTargetId != 0UL
                    && resolvedTargetId != caster.ObjectId;

                if (geom.TargetArea)
                {
                    if (hasCastLoc)
                        origin = castLocXZ;
                    else if (hasCasterPos)
                        origin = casterPosXZ;
                    else
                        return false;
                }
                else if (isTargetCenteredCircle
                    && TryResolveEntityPos(resolvedTargetId, playerId, entities, party, in player, out var targetOrigin))
                {
                    if (playerId != 0UL && resolvedTargetId == playerId)
                        return false;

                    // 活跃圆形分摊宿主（含单人任务友方 NPC 队友）上的 CastType 2 目标跟随圆属于分摊而非规避圈，直接抑制。
                    if (IsActiveCircleStackCarrier(resolvedTargetId, nowSec))
                        return false;

                    origin = targetOrigin;
                    if (IsAllyTarget(resolvedTargetId, playerId, entities, party))
                    {
                        certainty = HazardCertainty.AllyOwnedDynamic;
                        ownerEntityId = resolvedTargetId;
                    }
                }
                else if (hasCasterPos)
                {
                    origin = casterPosXZ;
                }
                else if (hasCastLoc)
                {
                    origin = castLocXZ;
                }
                else
                {
                    return false;
                }

                hazard = HazardPrimitive.CreateCircle(origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            case 5:
            {
                if (geom.TargetArea && hasCastLoc)
                    origin = castLocXZ;
                else if (hasCasterPos)
                    origin = casterPosXZ;
                else
                    return false;

                range += hitboxRadius;
                hazard = HazardPrimitive.CreateCircle(origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            case 7:
            {
                if (hasCastLoc)
                    origin = castLocXZ;
                else if (resolvedTargetId != 0UL
                    && resolvedTargetId != caster.ObjectId
                    && TryResolveEntityPos(resolvedTargetId, playerId, entities, party, in player, out var targetOrigin))
                {
                    // 非定点 CastType 7 退回到实时目标时，锁定玩家自身无法靠走位躲避（与 CastType 2/8 保持一致）。
                    if (playerId != 0UL && resolvedTargetId == playerId)
                        return false;

                    // 活跃圆形分摊宿主（含单人任务友方 NPC 队友）上的 CastType 7 目标跟随圆属于分摊而非规避圈，直接抑制。
                    if (IsActiveCircleStackCarrier(resolvedTargetId, nowSec))
                        return false;

                    origin = targetOrigin;
                    if (IsAllyTarget(resolvedTargetId, playerId, entities, party))
                    {
                        certainty = HazardCertainty.AllyOwnedDynamic;
                        ownerEntityId = resolvedTargetId;
                    }
                }
                else if (hasCasterPos)
                    origin = casterPosXZ;
                else
                    return false;

                hazard = HazardPrimitive.CreateCircle(origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            default:
            {
                // CastType 10/11/12/13/14（不含碰撞体的月环/十字/直线/扇形/三角）在自目标/无实体目标施法时，
                // 服务端 StartCast 包提供的 CastLocation 为真实生效原点（如隐形辅助实体驻留场中但偏移发线或月环弧）；
                // CastType 3/4 或明确指向其他实体的非定点定向读条仍锚定施法者本体，避免误用陈旧或目标坐标。
                var isSelfOrUntargetedCast = explicitCastTargetId == 0UL || explicitCastTargetId == caster.ObjectId;
                var useCastLocationOrigin = hasCastLoc
                    && (geom.TargetArea
                        || (isSelfOrUntargetedCast && geom.CastType is 10 or 11 or 12 or 13 or 14));
                if (useCastLocationOrigin)
                    origin = castLocXZ;
                else if (hasCasterPos)
                    origin = casterPosXZ;
                else if (hasCastLoc)
                    origin = castLocXZ;
                else
                    return false;

                // 若服务端未填 CastRotation 且有明确非自身目标，按施法者指向目标方向推导朝向。
                // 锁定玩家自身时禁止每帧追踪玩家实时坐标重算朝向（避免与 CastType 8 类似的无休止躲避循环），保留施法者当前朝向。
                if (!castFacing.HasValue
                    && explicitCastTargetId != 0UL
                    && explicitCastTargetId != caster.ObjectId
                    && (playerId == 0UL || explicitCastTargetId != playerId)
                    && TryResolveEntityPos(explicitCastTargetId, playerId, entities, party, in player, out var aimTargetPos))
                {
                    var aimDelta = aimTargetPos - origin;
                    if (aimDelta.LengthSquared() > 1e-4f)
                        facing = MathF.Atan2(aimDelta.X, aimDelta.Y);
                }

                // 对齐 NyaDraw ProcessShapeSpecifics：CastType 3（扇形）与 4（前向矩形）叠加施法者碰撞体半径。
                if (geom.CastType is 3 or 4)
                    range += hitboxRadius;

                break;
            }
        }

        switch (geom.CastType)
        {
            case 3 or 13:
            {
                var halfAngle = geom.ConeHalfAngleRad > 0f ? geom.ConeHalfAngleRad : DefaultConeHalfAngleRad;
                if (geom.DonutInnerRatio is > 0f and < 1f)
                {
                    hazard = HazardPrimitive.CreateDonutSector(
                        origin, facing, range * geom.DonutInnerRatio, range, halfAngle,
                        startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                else if (halfAngle >= MathF.PI - 1e-3f)
                {
                    if (range >= MaxAutoCircleRadiusYalms)
                        return false;
                    hazard = HazardPrimitive.CreateCircle(
                        origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                else
                {
                    hazard = HazardPrimitive.CreateCone(
                        origin, facing, range, halfAngle, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                return true;
            }
            case 10:
            {
                float innerRadius;
                if (geom.DonutInnerRatio is > 0f and < 1f)
                    innerRadius = range * geom.DonutInnerRatio;
                else if (geom.XAxisModifier > 0 && geom.XAxisModifier < range)
                    innerRadius = geom.XAxisModifier;
                else
                    innerRadius = MathF.Min(range * 0.45f, DefaultDonutInnerRadiusYalms);

                if (geom.ConeHalfAngleRad is > 0f and < MathF.PI - 1e-3f)
                {
                    hazard = HazardPrimitive.CreateDonutSector(
                        origin, facing, innerRadius, range, geom.ConeHalfAngleRad,
                        startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                else
                {
                    hazard = HazardPrimitive.CreateDonut(
                        origin, innerRadius, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                return true;
            }
            case 4 or 12:
            {
                // 明确指向活跃直线分摊宿主（如 525/527/568/719 头标持有者）的定向直线咏唱属于分摊而非规避矩形，直接抑制。
                if (explicitCastTargetId != 0UL
                    && explicitCastTargetId != caster.ObjectId
                    && IsActiveLineStackCarrier(explicitCastTargetId, nowSec))
                {
                    return false;
                }

                var backLength = geom.IsBidirectionalRect ? range : 0f;
                hazard = HazardPrimitive.CreateRect(
                    origin, facing, range, halfWidth, backLength,
                    startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            case 11:
            {
                hazard = HazardPrimitive.CreateCross(
                    origin, facing, range, halfWidth, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            case 14:
            {
                var halfAngle = geom.ConeHalfAngleRad > 0f ? geom.ConeHalfAngleRad : DefaultTriangleHalfAngleRad;
                Span<Vector2> tri = stackalloc Vector2[3];
                tri[0] = origin;
                tri[1] = origin + (range * MechanicsMath.DirectionFromFacing(facing + halfAngle));
                tri[2] = origin + (range * MechanicsMath.DirectionFromFacing(facing - halfAngle));
                hazard = HazardPrimitive.CreatePolygon(
                    tri, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            default:
                return false;
        }
    }

    private static bool TryMaterializeEventHazard(
        in TrackedEventHazard ev,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party,
        in PlayerSnapshot player,
        out HazardPrimitive hazard)
    {
        hazard = default;
        if (ev.EventKind == CombatEventKind.Tether)
        {
            if (playerId != 0UL && (ev.TargetEntityId == playerId || ev.SourceEntityId == playerId))
                return false;
            if (IsEntityDead(ev.SourceEntityId, playerId, in player, entities, party)
                || IsEntityDead(ev.TargetEntityId, playerId, in player, entities, party))
            {
                return false;
            }
            if (!TryResolveEntityPos(ev.SourceEntityId, playerId, entities, party, in player, out var a)
                || !TryResolveEntityPos(ev.TargetEntityId, playerId, entities, party, in player, out var b))
            {
                return false;
            }

            var targetIsParty = IsPartyObject(ev.TargetEntityId, party);
            var sourceIsParty = IsPartyObject(ev.SourceEntityId, party);
            // 仅将敌对/机关与小队成员间的连线物化为避让胶囊；NPC-NPC 及小队成员间预告连线不构成物理 4y 伤害墙。
            if (sourceIsParty == targetIsParty)
                return false;
            var tetherOwner = targetIsParty ? ev.TargetEntityId : ev.SourceEntityId;
            hazard = HazardPrimitive.CreateCapsule(a, b, ev.RadiusOrHalfWidth, ev.StartSec, ev.EndSec, HazardCertainty.AllyOwnedDynamic, ownerEntityId: tetherOwner, id: ev.Id);
            return true;
        }

        // 自身头顶标点（如分散点名）随自身移动，不可当作阻挡自身的静态障碍；目标死亡则立即跳过。
        if (ev.EventKind == CombatEventKind.Headmarker
            && ((playerId != 0UL && ev.TargetEntityId == playerId)
                || IsEntityDead(ev.TargetEntityId, playerId, in player, entities, party)))
        {
            return false;
        }

        Vector2 origin;
        if (ev.HasFixedOrigin)
            origin = ev.FixedOriginXZ;
        else if (!TryResolveEntityPos(ev.TargetEntityId, playerId, entities, party, in player, out origin))
            return false;

        var cert = playerId != 0UL && ev.TargetEntityId == playerId
            ? HazardCertainty.SelfOwnedDynamic
            : ev.TargetEntityId != 0UL && IsPartyObject(ev.TargetEntityId, party)
                ? HazardCertainty.AllyOwnedDynamic
                : HazardCertainty.DeterministicStatic;
        if (cert == HazardCertainty.SelfOwnedDynamic)
            return false;

        var ownerId = ev.TargetEntityId != 0UL ? ev.TargetEntityId : ev.SourceEntityId;
        hazard = HazardPrimitive.CreateCircle(origin, ev.RadiusOrHalfWidth, ev.StartSec, ev.EndSec, cert, ownerEntityId: ownerId, id: ev.Id);
        return true;
    }

    private static bool IsAllyTarget(
        ulong targetId,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party)
    {
        if (targetId == 0UL || (playerId != 0UL && targetId == playerId))
            return false;
        if (IsPartyObject(targetId, party))
            return true;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId
                && (entity.Category == CombatEntityCategory.PartyMember
                    || entity.ObjectKind == EntityObjectKind.Player
                    || entity.IsPlayerCharacter == true))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryResolveEntityPos(
        ulong objectId,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party,
        in PlayerSnapshot player,
        out Vector2 posXZ)
    {
        if (objectId == playerId && player.PositionYalms is { } pp)
        {
            posXZ = new Vector2(pp.X, pp.Z);
            return true;
        }

        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].ObjectId == objectId && entities[i].PositionYalms is { } ep)
            {
                posXZ = new Vector2(ep.X, ep.Z);
                return true;
            }
        }

        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId && party[i].PositionYalms is { } mp)
            {
                posXZ = new Vector2(mp.X, mp.Z);
                return true;
            }
        }

        posXZ = Vector2.Zero;
        return false;
    }

    private bool TryAdvanceSourceSeq(ushort ordinal, ulong sequence)
    {
        var freeIndex = -1;
        for (var i = 0; i < _sourceSeqs.Length; i++)
        {
            if (_sourceSeqs[i].Used)
            {
                if (_sourceSeqs[i].Ordinal == ordinal)
                {
                    if (sequence != 0 && sequence <= _sourceSeqs[i].LastSeq)
                        return false;
                    if (sequence > _sourceSeqs[i].LastSeq)
                        _sourceSeqs[i].LastSeq = sequence;
                    return true;
                }
            }
            else if (freeIndex < 0)
            {
                freeIndex = i;
            }
        }

        if (freeIndex >= 0)
        {
            _sourceSeqs[freeIndex] = new SourceSeqEntry
            {
                Ordinal = ordinal,
                LastSeq = sequence,
                Used = true
            };
        }

        return true;
    }

    private static uint ComputeStableId(uint tag, uint actionId, ulong entityId)
    {
        unchecked
        {
            var h = tag ^ (actionId * 16777619u);
            h ^= (uint)(entityId ^ (entityId >> 32)) * 2166136261u;
            return h == 0 ? tag : h;
        }
    }

    private readonly record struct TrackedEventHazard(
        CombatEventKind EventKind,
        uint Id,
        uint ActionId,
        ulong SourceEntityId,
        ulong TargetEntityId,
        Vector2 FixedOriginXZ,
        bool HasFixedOrigin,
        float RadiusOrHalfWidth,
        float StartSec,
        float EndSec);
}
