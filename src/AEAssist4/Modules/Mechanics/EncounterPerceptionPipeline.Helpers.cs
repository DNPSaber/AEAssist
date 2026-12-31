using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;
using AEAssist4.TargetSelector;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

namespace AEAssist4.Mechanics;

/// <summary>EncounterPerceptionPipeline 无界全屏过滤、状态采集、队友运动学与辅助计算分部。</summary>
public sealed partial class EncounterPerceptionPipeline
{
    // 仅过滤半径 >= 30y 且玩家距边缘 > 12y（常规移动与疾跑难以逃出）的无界自动大圆，恢复 24y~29y 可躲避大圈感知。
    internal const float UnboundedAutoRaidwideMinRadiusYalms = 30f;
    internal const float UnboundedAutoRaidwideEdgeEscapeReachYalms = 12f;

    /// <summary>判定是否为覆盖整张有限场地的不可规避自动传感圆形全屏 AoE（绝不过滤脚本声明危险）。</summary>
    internal static bool IsUnavoidableFullArenaAutoCircle(
        in HazardPrimitive hazard,
        in HazardMetadata meta,
        in ArenaBounds arena) =>
        meta.Source == HazardSourceKind.AutoCast
        && hazard.Kind == HazardKind.Circle
        && !arena.IsUnbounded
        && arena.IsCompletelyCoveredByCircle(hazard.Origin, hazard.Param1);

    /// <summary>
    /// 判定是否为无界场地中实际不可躲避的自动传感大圆全屏 AoE（绝不过滤脚本声明危险）。
    /// 若玩家靠近圆边缘且在可躲避距离内，保留该危险避免误吞边缘可躲大圆。
    /// </summary>
    internal static bool IsUnsafeUnboundedAutoRaidwideCircle(
        in HazardPrimitive hazard,
        in HazardMetadata meta,
        in ArenaBounds arena) =>
        IsUnsafeUnboundedAutoRaidwideCircle(in hazard, in meta, in arena, hasPlayerPos: false, Vector2.Zero);

    /// <summary>判定无界场地自动传感大圆是否无法通过常规移动躲出边缘。</summary>
    internal static bool IsUnsafeUnboundedAutoRaidwideCircle(
        in HazardPrimitive hazard,
        in HazardMetadata meta,
        in ArenaBounds arena,
        bool hasPlayerPos,
        Vector2 playerXZ)
    {
        var none = ArenaBounds.CreateUnbounded();
        return IsUnsafeUnboundedAutoRaidwideCircle(
            in hazard, in meta, in arena, hasPlayerPos, playerXZ, floorGrid: null, hasLearnedDeathwall: false, in none);
    }

    /// <summary>
    /// 判定无界场地自动传感大圆是否不可规避：优先依据已学习的即死边界与已闭合动态物理台面覆盖率判断，
    /// 仅在两者均未就绪时回退 30y/12y 启发式阈值。
    /// </summary>
    internal static bool IsUnsafeUnboundedAutoRaidwideCircle(
        in HazardPrimitive hazard,
        in HazardMetadata meta,
        in ArenaBounds arena,
        bool hasPlayerPos,
        Vector2 playerXZ,
        DynamicFloorGrid? floorGrid,
        bool hasLearnedDeathwall,
        in ArenaBounds learnedDeathwall)
    {
        if (meta.Source != HazardSourceKind.AutoCast
            || hazard.Kind != HazardKind.Circle
            || !arena.IsUnbounded)
        {
            return false;
        }

        if (hasLearnedDeathwall && !learnedDeathwall.IsUnbounded)
            return learnedDeathwall.IsCompletelyCoveredByCircle(hazard.Origin, hazard.Param1);

        if (floorGrid is { HasData: true, HasCompletedInitialScan: true }
            && floorGrid.ReachableCellCount > 0
            && floorGrid.TryGetReachableAabb(out var fMin, out var fMax))
        {
            var gridOrigin = floorGrid.AnchorOriginMinXZ;
            var edgeMargin = DynamicFloorGrid.CellSizeYalms * 1.5f;
            var isClosed = fMin.X > gridOrigin.X + edgeMargin
                && fMax.X < gridOrigin.X + DynamicFloorGrid.GridExtentYalms - edgeMargin
                && fMin.Y > gridOrigin.Y + edgeMargin
                && fMax.Y < gridOrigin.Y + DynamicFloorGrid.GridExtentYalms - edgeMargin;
            if (isClosed)
            {
                var rSq = hazard.Param1 * hazard.Param1;
                if (Vector2.DistanceSquared(fMin, hazard.Origin) <= rSq
                    && Vector2.DistanceSquared(fMax, hazard.Origin) <= rSq
                    && Vector2.DistanceSquared(new Vector2(fMin.X, fMax.Y), hazard.Origin) <= rSq
                    && Vector2.DistanceSquared(new Vector2(fMax.X, fMin.Y), hazard.Origin) <= rSq)
                {
                    return true;
                }

                // AABB 角点可能是圆台外空气：逐可达格检查是否全部落在危险圆内，遇到首格安全即早退。
                for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
                {
                    for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                    {
                        var center = floorGrid.GetCellCenter(gx, gz);
                        if (floorGrid.GetReachability(center) != FloorReachability.Reachable)
                            continue;
                        if (Vector2.DistanceSquared(center, hazard.Origin) > rSq)
                            return false;
                    }
                }
                return true;
            }
        }

        if (hazard.Param1 < UnboundedAutoRaidwideMinRadiusYalms)
            return false;

        if (!hasPlayerPos)
            return true;

        var distToEdge = hazard.Param1 - Vector2.Distance(playerXZ, hazard.Origin);
        return distToEdge > UnboundedAutoRaidwideEdgeEscapeReachYalms;
    }

    /// <summary>判定本地玩家当帧是否持有或刚被施加非友方场边 DoT 状态（零堆分配，用于防止实心外圈电环/火墙被误降级为无界场地）。</summary>
    internal static bool HasLocalPlayerBoundaryDot(in CombatFrame frame)
    {
        var selfId = frame.Player.ObjectId;
        if (selfId == 0UL)
            return false;

        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.TargetObjectId == selfId
                && FrameQuery.IsStatusActive(in st)
                && RuntimeDeathwallLearner.IsBoundaryDotStatus(st.StatusId)
                && !IsFriendlyStatusSource(in frame, st.SourceObjectId))
            {
                return true;
            }
        }

        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.StatusApplied
                && RuntimeDeathwallLearner.IsBoundaryDotStatus(ev.ActionId)
                && (ev.TargetObjectId == selfId || ev.TargetsLocalPlayer)
                && !IsFriendlyStatusSource(in frame, ev.ActorObjectId == 0UL ? null : ev.ActorObjectId))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFriendlyStatusSource(in CombatFrame frame, ulong? source)
    {
        if (source is null or 0UL or 0xE000_0000UL)
            return false;
        if (source == frame.Player.ObjectId)
            return true;
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == source)
                return true;
        }
        return false;
    }

    private static bool ArePriorityTargetListsEqual(
        ReadOnlySpan<PriorityTargetSpec> a,
        ReadOnlySpan<PriorityTargetSpec> b)
    {
        if (a.Length != b.Length)
            return false;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i].EntityId != b[i].EntityId
                || a[i].DataId != b[i].DataId
                || a[i].Kind != b[i].Kind
                || a[i].Priority != b[i].Priority)
            {
                return false;
            }
        }
        return true;
    }

    private static ulong ComputeArenaFingerprint(in ArenaBounds arena) =>
        MixArenaFingerprint(14695981039346656037UL, in arena, depth: 0);

    private static ulong MixArenaFingerprint(ulong hash, in ArenaBounds arena, int depth)
    {
        const ulong prime = 1099511628211UL;
        hash = (hash ^ (ulong)arena.Kind) * prime;
        hash = (hash ^ unchecked((ulong)(long)MathF.Round(arena.Center.X * 100f))) * prime;
        hash = (hash ^ unchecked((ulong)(long)MathF.Round(arena.Center.Y * 100f))) * prime;
        hash = (hash ^ unchecked((ulong)(long)MathF.Round(arena.Param1 * 100f))) * prime;
        hash = (hash ^ unchecked((ulong)(long)MathF.Round(arena.Param2 * 100f))) * prime;
        hash = (hash ^ unchecked((ulong)(long)MathF.Round(arena.RotationRadians * 100f))) * prime;
        if (arena.Kind == ArenaBoundsKind.Composite && depth < 2)
        {
            var holes = arena.Holes;
            hash = (hash ^ (ulong)(uint)holes.Length) * prime;
            for (var i = 0; i < holes.Length; i++)
            {
                var hole = holes[i];
                hash = MixArenaFingerprint(hash, in hole, depth + 1);
            }
        }
        return hash;
    }

    /// <summary>解析本地玩家在 8 人小队中的确定性槽位下标（0..7）。</summary>
    internal static int ResolveLocalPlayerPartySlot(in CombatFrame frame)
    {
        var selfId = frame.Player.ObjectId;
        if (selfId == 0UL)
            return 0;

        var party = frame.Party.Span;
        var count = 0;
        for (var i = 0; i < party.Length && count < 8; i++)
        {
            var id = party[i].ObjectId;
            if (id == 0UL)
                continue;
            if (id == selfId)
                return count;
            count++;
        }

        return count < 8 ? count : 0;
    }

    /// <summary>读取玩家当前的防击退免疫与冲刺状态（零堆分配）。</summary>
    internal static void ReadPlayerMobilityStatuses(
        in CombatFrame frame,
        out bool hasAntiKb,
        out float antiKbRemainingSec,
        out bool hasSprint)
    {
        hasAntiKb = false;
        antiKbRemainingSec = 0f;
        hasSprint = false;
        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.TargetObjectId != playerId)
                continue;
            if (KnockbackPreImage.IsAntiKnockbackImmunityStatus(st.StatusId))
            {
                hasAntiKb = true;
                var rem = st.RemainingMs is null
                    ? float.PositiveInfinity
                    : (st.RemainingMs.Value > 0 ? st.RemainingMs.Value / 1000f : 0f);
                if (rem > antiKbRemainingSec)
                    antiKbRemainingSec = rem;
            }
            else if (st.StatusId == StatusSprint)
            {
                hasSprint = true;
            }
        }
    }

    /// <summary>
    /// 依据 <see cref="AEAssist4.Jobs.JobStationCatalog.Anchors"/> 通用感知自身驻留锚点与友方增益阵，
    /// 构造零堆分配多槽 <see cref="SpatialValueZoneSet"/>（零职业枚举与零 ID 字面量）。
    /// </summary>
    internal static SpatialValueZoneSet CollectStationValueZones(
        in CombatFrame frame,
        ReadOnlySpan<EntitySnapshot> entities,
        Vector3 playerPos3D)
    {
        var zones = SpatialValueZoneSet.Empty;
        var playerId = frame.Player.ObjectId;
        var playerXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var anchors = AEAssist4.Jobs.JobStationCatalog.Anchors;
        var statuses = frame.Statuses.Span;

        for (var a = 0; a < anchors.Length; a++)
        {
            ref readonly var spec = ref anchors[a];
            if (spec.RequiredStatusId != 0u && !PlayerHasStatus(statuses, playerId, spec.RequiredStatusId))
                continue;

            var found = false;
            var bestDistSq = spec.OwnerFilter == AEAssist4.Jobs.StationAnchorOwnerFilter.SelfOnly
                ? float.PositiveInfinity
                : 12f * 12f;
            var bestCenter = Vector2.Zero;

            for (var i = 0; i < entities.Length; i++)
            {
                ref readonly var e = ref entities[i];
                if (e.DataId != spec.EntityDataId || e.PositionYalms is not { } pos)
                    continue;
                if (spec.OwnerFilter == AEAssist4.Jobs.StationAnchorOwnerFilter.SelfOnly && e.OwnerObjectId != playerId)
                    continue;

                var xz = new Vector2(pos.X, pos.Z);
                var dSq = Vector2.DistanceSquared(playerXZ, xz);
                if (spec.OwnerFilter == AEAssist4.Jobs.StationAnchorOwnerFilter.SelfOnly)
                {
                    bestCenter = xz;
                    found = true;
                    break;
                }
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestCenter = xz;
                    found = true;
                }
            }

            if (!found)
                continue;

            var flags = ZoneFlags.None;
            if (spec.IsSelfAnchor)
                flags |= ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.IntersectActiveHazards | ZoneFlags.RelaxNonExactGoal;
            if (spec.BoundarySampleCount > 0)
                flags |= ZoneFlags.SampleBoundaryRing;
            if (spec.SuppressExtraClearance)
                flags |= ZoneFlags.SuppressExtraClearance;
            if (spec.TrackDisplacementTimer)
                flags |= ZoneFlags.TrackDisplacementTimer;
            if (spec.OwnerFilter == AEAssist4.Jobs.StationAnchorOwnerFilter.SelfOnly)
                flags |= ZoneFlags.RequireOwnerMatch;

            var layer = spec.IsSelfAnchor ? ZonePriorityLayer.SelfAnchor : ZonePriorityLayer.PartyBuff;
            var zone = SpatialValueZone.CreateCircle(
                spec.ZoneTagId,
                bestCenter,
                spec.EffectiveRadiusYalms,
                spec.LeaveCliffPenalty,
                layer,
                flags,
                slopeWeight: 2.0f,
                edgeSoftWeightScale: spec.EdgeSoftWeightScale,
                safeHorizonSec: spec.SafeHorizonSec,
                boundarySampleCount: spec.BoundarySampleCount);
            zones.TryAdd(in zone);
        }

        return zones;
    }

    private static bool PlayerHasStatus(ReadOnlySpan<StatusSnapshot> statuses, ulong playerId, uint statusId)
    {
        for (var i = 0; i < statuses.Length; i++)
        {
            if (statuses[i].TargetObjectId == playerId && statuses[i].StatusId == statusId)
                return true;
        }
        return false;
    }

    private void UpdateAllyKinematics(in CombatFrame frame, ReadOnlySpan<EntitySnapshot> entities, float nowSec)
    {
        var bossOrigin = Vector2.Zero;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.Category == CombatEntityCategory.Hostile && e.IsBoss == true && e.PositionYalms is { } bp)
            {
                bossOrigin = new Vector2(bp.X, bp.Z);
                break;
            }
        }

        var count = 0;
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length && count < _allySnapshots.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == frame.Player.ObjectId || m.PositionYalms is not { } mp)
                continue;

            _allySnapshots[count++] = new AllySnapshot
            {
                EntityId = m.ObjectId,
                Position = new Vector2(mp.X, mp.Z),
                FacingRadians = m.FacingRadians ?? 0f,
                Role = m.Role ?? PartyPositionResolver.InferRole(m.JobId, m.Role),
                IsNpcBuddy = m.IsNpcBuddy,
                IsCasting = m.IsCasting == true,
                StatusFlags = m.IsDead == true ? AllyStatusFlags.Dead : AllyStatusFlags.None
            };
        }

        _allyKinematics.Update(_allySnapshots.AsSpan(0, count), bossOrigin, nowSec);
    }

    private static PartyPosition ResolveLocalPartyPosition(PartyPosition rosterPosition, JobRole effectiveRole)
    {
        if (rosterPosition != PartyPosition.None)
            return rosterPosition;

        return effectiveRole switch
        {
            JobRole.Tank => PartyPosition.MT,
            JobRole.Healer => PartyPosition.H1,
            JobRole.MeleeDps => PartyPosition.D1,
            JobRole.RangedDps => PartyPosition.D3,
            JobRole.MagicDps => PartyPosition.D4,
            _ => PartyPosition.None
        };
    }

    private int FillAllyPoses(in CombatFrame frame, in PartyRosterSnapshot partyRoster, Span<TacticalAllyPose> dest)
    {
        var count = 0;
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length && count < dest.Length; i++)
        {
            ref readonly var p = ref party[i];
            if (p.ObjectId == frame.Player.ObjectId || p.PositionYalms is not { } pp)
                continue;
            var partyPos = partyRoster.GetPosition(p.ObjectId);
            if (partyPos == PartyPosition.None)
                partyPos = p.ResolvedPartyPosition;
            var vel = Vector2.Zero;
            if (_allyKinematics.TryGetKinematics(p.ObjectId, out var kin) && kin.HasValidVelocity && !kin.IsIncapacitated)
                vel = kin.Velocity;
            dest[count++] = new TacticalAllyPose
            {
                EntityId = p.ObjectId,
                PositionXZ = new Vector2(pp.X, pp.Z),
                VelocityXZ = vel,
                FacingRad = p.FacingRadians ?? 0f,
                PartyPosition = partyPos,
                Role = p.Role ?? PartyPositionResolver.InferRole(p.JobId, p.Role),
                IsAlive = p.IsDead != true
            };
        }

        return count;
    }

    private static bool HasAnyHostile(in CombatFrame frame)
    {
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].Category == CombatEntityCategory.Hostile && entities[i].IsDead != true)
                return true;
        }

        return false;
    }

    private static bool HasWipeDirectorUpdate(ReadOnlySpan<CombatEvent> events)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.DirectorUpdate
                && ev.ActionId is DirectorUpdateWipeFadeOut or DirectorUpdateWipeRecommenceAlt or DirectorUpdateWipeRecommence)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAllPartyDead(in CombatFrame frame)
    {
        if (frame.Player.IsDead != true)
            return false;

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var m = ref party[i];
            if (m.ObjectId == 0UL || m.ObjectId == frame.Player.ObjectId)
                continue;
            if (m.IsDead != true)
                return false;
        }

        return true;
    }

    private static int CollectFallbackEntityPositions(
        ReadOnlySpan<EntitySnapshot> entities,
        ulong localPlayerId,
        Span<Vector2> destination)
    {
        var count = 0;
        for (var i = 0; i < entities.Length && count < destination.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.ObjectId == 0UL
                || e.ObjectId == localPlayerId
                || e.IsDead == true
                || e.PositionYalms is not { } pos)
            {
                continue;
            }

            if (e.Category is CombatEntityCategory.Hostile or CombatEntityCategory.PartyMember)
                destination[count++] = new Vector2(pos.X, pos.Z);
        }

        return count;
    }

    /// <summary>扩展原生战斗事件类别（供 Wave 4 接入 MemApiCombatFrameSnapshotSource 捕获链路）。</summary>
    internal enum ExtendedNativeEventKind : byte
    {
        SystemLogMessage = 0,
        TargetVfx = 1,
        ActionRejected = 2,
        EffectResult = 3,
        PlayActionTimelineSync = 4,
        DirectorUpdate = 5,
    }

    /// <summary>实时场地标点摄入钩子（零堆分配，兼容 IMemApiFieldMarkers.TryReadAll 输出）。</summary>
    internal static int IngestLiveFieldWaymarks(
        ReadOnlySpan<Vector3> worldWaymarks,
        uint activeMask,
        Span<Vector2> destXZ)
    {
        var count = 0;
        var limit = Math.Min(worldWaymarks.Length, 32);
        for (var i = 0; i < limit && count < destXZ.Length; i++)
        {
            if ((activeMask & (1u << i)) == 0u)
                continue;
            var p = worldWaymarks[i];
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Z))
                continue;
            destXZ[count++] = new Vector2(p.X, p.Z);
        }
        return count;
    }

    /// <summary>实时目标头顶标记摄入钩子（将目标标记提交给雷达提示缓冲，零堆分配）。</summary>
    internal static void IngestTargetSign(
        EncounterMechanicSink sink,
        ulong targetObjectId,
        uint signId,
        Vector2 targetXZ,
        float expiresAtSec = 0f)
    {
        if (targetObjectId == 0UL || signId == 0u)
            return;
        sink.SubmitRadarMarker(new RadarMarkerSpec
        {
            Id = signId,
            PosXZ = targetXZ,
            RadiusYalms = 0.75f,
            ExpiresAtSec = expiresAtSec
        });
    }

    /// <summary>转发扩展原生战斗事件（目前处理团灭 DirectorUpdate 重置标记，其余类别预留给 Wave 4 事件总线）。</summary>
    internal static bool ForwardExtendedNativeEvent(
        ExtendedNativeEventKind kind,
        uint param1,
        uint param2,
        uint param3,
        uint param4,
        out bool signalsWipe)
    {
        signalsWipe = false;
        if (kind == ExtendedNativeEventKind.DirectorUpdate
            && (param2 == DirectorUpdateWipeFadeOut
                || param2 == DirectorUpdateWipeRecommenceAlt
                || param2 == DirectorUpdateWipeRecommence
                || param1 == DirectorUpdateWipeFadeOut
                || param1 == 0x40000001u
                || param2 == 0x40000001u))
        {
            signalsWipe = true;
            return true;
        }
        _ = param3;
        _ = param4;
        return kind is ExtendedNativeEventKind.SystemLogMessage
            or ExtendedNativeEventKind.TargetVfx
            or ExtendedNativeEventKind.ActionRejected
            or ExtendedNativeEventKind.EffectResult
            or ExtendedNativeEventKind.PlayActionTimelineSync;
    }
}
