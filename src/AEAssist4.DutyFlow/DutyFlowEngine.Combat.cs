using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private DutyFlowStepResult HoldForCombat(in DutyFlowContext ctx)
    {
        AbortActiveSetPosPullNpcIfNeeded();
        ApplyCombatState(active: true, suspendAutoTarget: false);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        SetState(DutyFlowState.CombatHold);
        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
    }

    private static bool HasAnyPartyMemberInCombat(in DutyFlowContext ctx)
    {
        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (!member.IsDead && member.InCombat)
                return true;
        }

        return false;
    }

    private static bool HasAlivePartyTank(in DutyFlowContext ctx)
    {
        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.GameObjectId != ctx.PlayerGameObjectId && !member.IsDead && member.Role == DutyFlowRoleCategory.Tank)
                return true;
        }

        return false;
    }

    private DutyFlowCombatAnchor ComputeCombatAnchor(bool hasCtx, in DutyFlowContext ctx)
    {
        if (_document is null || (uint)_nodeIndex >= (uint)_document.Nodes.Count)
            return DutyFlowCombatAnchor.None;

        var node = _document.Nodes[_nodeIndex];
        var isBossArena = node.Kind == DutyFlowNodeKind.BossArena;
        var isCombatHold = _state == DutyFlowState.CombatHold;
        if (!isCombatHold && !isBossArena)
            return DutyFlowCombatAnchor.None;

        var isInsideBoss = isBossArena && (_node.ArrivedAtNode || (hasCtx && IsPlayerSafelyInsideBossArena(node, ctx.PlayerPosition)));
        if (isBossArena && !isCombatHold && !isInsideBoss && (!hasCtx || !ctx.InCombat))
            return DutyFlowCombatAnchor.None;

        var isOutsideTrashCombat = isBossArena
            && !isInsideBoss
            && !_node.Boss.Engaged
            && hasCtx
            && !ctx.EncounterInBossBattle
            && IsOutsideTrashCombatForAnchor(in ctx, node);
        var isBossCombat = isBossArena && !isOutsideTrashCombat;
        var anchorPos = isBossCombat
            ? (node.ArenaBounds is { Shape: not DutyArenaShape.Unbounded }
                ? node.ArenaBounds.Center.ToVector3()
                : node.Position.ToVector3())
            : (isBossArena && hasCtx
                ? ctx.PlayerPosition
                : (_node.Pull.WaypointIndex < node.Waypoints.Count
                    ? node.Waypoints[_node.Pull.WaypointIndex].ToVector3()
                    : node.Position.ToVector3()));
        var leashRadius = isBossCombat
            ? ResolveArenaLeashRadius(node)
            : MathF.Max(node.ClearRadiusYalms, 25f);
        // 非首领走廊持战期，若坦克将怪群一波流拉出旧锚点拴绳范围（如爬坡拉至下一波），按实时交战怪群或交战坦克位置重定锚点，避免战斗走位被旧路点 25y 拴绳锁死在射程外。
        if (isCombatHold && !isBossCombat && hasCtx)
            RecenterNonBossCombatAnchor(in ctx, ref anchorPos, ref leashRadius);
        var pullPolicy = node.PullPolicy ?? _roleProfile?.PullPolicy ?? DutyPullPolicy.NpcTankLead;

        return new DutyFlowCombatAnchor(
            IsActive: true,
            IsNonBossCombatHold: isCombatHold && !isBossCombat,
            IsBossArena: isBossCombat,
            IsInsideBossArena: isBossCombat && isInsideBoss,
            AnchorPosition: anchorPos,
            LeashRadiusYalms: leashRadius,
            PullPolicy: pullPolicy);
    }

    private static void RecenterNonBossCombatAnchor(in DutyFlowContext ctx, ref Vector3 anchorPos, ref float leashRadius)
    {
        var baseLeashSq = leashRadius * leashRadius;
        var sum = Vector3.Zero;
        var engagedCount = 0;
        var anyBeyondBaseLeash = false;

        var nearby = ctx.NearbyActors.Span;
        for (var i = 0; i < nearby.Length; i++)
        {
            ref readonly var actor = ref nearby[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsHostile || actor.IsDead)
                continue;
            if (!actor.InCombat && (actor.CurrentTargetObjectId == 0UL || !IsPartyMemberObjectId(in ctx, actor.CurrentTargetObjectId)))
                continue;
            var dy = MathF.Min(MathF.Abs(anchorPos.Y - actor.Position.Y), MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y));
            if (dy > CrossFloorDeltaYalms)
                continue;

            sum += actor.Position;
            engagedCount++;
            if (HorizontalDistanceSquared(anchorPos, actor.Position) > baseLeashSq)
                anyBeyondBaseLeash = true;
        }

        if (engagedCount > 0 && anyBeyondBaseLeash)
        {
            var centroid = sum / engagedCount;
            var maxSpreadSq = 0f;
            for (var i = 0; i < nearby.Length; i++)
            {
                ref readonly var actor = ref nearby[i];
                if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsHostile || actor.IsDead)
                    continue;
                if (!actor.InCombat && (actor.CurrentTargetObjectId == 0UL || !IsPartyMemberObjectId(in ctx, actor.CurrentTargetObjectId)))
                    continue;
                var dy = MathF.Min(MathF.Abs(anchorPos.Y - actor.Position.Y), MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y));
                if (dy > CrossFloorDeltaYalms)
                    continue;

                var dSq = HorizontalDistanceSquared(centroid, actor.Position);
                if (dSq > maxSpreadSq)
                    maxSpreadSq = dSq;
            }

            anchorPos = centroid;
            leashRadius = MathF.Max(leashRadius, MathF.Sqrt(maxSpreadSq) + 15f);
            return;
        }

        if (engagedCount == 0)
        {
            var party = ctx.PartyActors.Span;
            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var member = ref party[i];
                if (member.GameObjectId == ctx.PlayerGameObjectId || member.IsDead || !member.InCombat || member.Role != DutyFlowRoleCategory.Tank)
                    continue;
                var dy = MathF.Min(MathF.Abs(anchorPos.Y - member.Position.Y), MathF.Abs(ctx.PlayerPosition.Y - member.Position.Y));
                if (dy <= CrossFloorDeltaYalms && HorizontalDistanceSquared(anchorPos, member.Position) > baseLeashSq)
                {
                    anchorPos = member.Position;
                    return;
                }
            }
        }
    }

    private static float ResolveArenaLeashRadius(DutyFlowNode node)
    {
        var bounds = node.ArenaBounds;
        if (bounds is null)
            return DefaultArenaRadiusYalms;

        return bounds.Shape switch
        {
            DutyArenaShape.Circle => MathF.Max(bounds.Radius, 5f),
            DutyArenaShape.Rect => MathF.Max(MathF.Max(bounds.HalfWidth, bounds.HalfDepth), 5f),
            DutyArenaShape.ConvexPolygon when bounds.Vertices.Count >= 3 => ComputePolygonMaxRadius(bounds),
            _ => DefaultArenaRadiusYalms
        };
    }

    private static float ComputePolygonMaxRadius(DutyFlowArenaBounds bounds)
    {
        var center = bounds.Center.ToVector3();
        var maxSq = 0f;
        for (var i = 0; i < bounds.Vertices.Count; i++)
        {
            var dSq = HorizontalDistanceSquared(center, bounds.Vertices[i].ToVector3());
            if (dSq > maxSq)
                maxSq = dSq;
        }

        return maxSq > 25f ? MathF.Sqrt(maxSq) : DefaultArenaRadiusYalms;
    }

    private static bool IsPartyOrEnemyInCombat(
        in DutyFlowContext ctx,
        Vector3 center,
        float radiusYalms,
        float playerEngageHoldRangeYalms,
        out bool hasEngagedHostileInPlayerRange)
    {
        var rSq = MathF.Max(1f, radiusYalms);
        rSq *= rSq;
        var engageSq = MathF.Max(1f, playerEngageHoldRangeYalms);
        engageSq *= engageSq;
        var hasLiveHostileNearby = false;
        var hasLiveHostileInEngageRange = false;
        var foundCombat = false;
        hasEngagedHostileInPlayerRange = false;

        var nearby = ctx.NearbyActors.Span;
        for (var i = 0; i < nearby.Length; i++)
        {
            ref readonly var actor = ref nearby[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsHostile || actor.IsDead)
                continue;
            // 连通斜坡拉怪（如 12.3y 坡道）允许放宽至 CrossFloorDeltaYalms，同时兼容按锚点或玩家任一端测高，避免怪物爬坡后瞬间脱检。
            var dyToCenter = MathF.Abs(center.Y - actor.Position.Y);
            var dyToPlayer = MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y);
            if (MathF.Min(dyToCenter, dyToPlayer) > CrossFloorDeltaYalms)
                continue;

            var nearCenter = HorizontalDistanceSquared(center, actor.Position) <= rSq;
            var playerDistSq = HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position);
            var nearPlayer = playerDistSq <= rSq;
            if (!nearCenter && !nearPlayer)
                continue;

            hasLiveHostileNearby = true;
            var inPlayerEngageReach = dyToPlayer <= CrossFloorDeltaYalms && playerDistSq <= engageSq;
            if (inPlayerEngageReach)
                hasLiveHostileInEngageRange = true;

            var engaged = actor.InCombat
                || (actor.CurrentTargetObjectId != 0UL && IsPartyMemberObjectId(in ctx, actor.CurrentTargetObjectId));
            if (engaged)
            {
                foundCombat = true;
                if (inPlayerEngageReach)
                {
                    hasEngagedHostileInPlayerRange = true;
                    return true;
                }
            }
        }

        if (foundCombat)
            return true;

        if (!hasLiveHostileNearby)
            return false;

        if (HasAnyPartyMemberInCombat(in ctx))
        {
            hasEngagedHostileInPlayerRange = hasLiveHostileInEngageRange;
            return true;
        }

        return false;
    }

    private static bool IsPartyMemberObjectId(in DutyFlowContext ctx, ulong objectId)
    {
        if (objectId == 0UL)
            return false;
        if (objectId == ctx.PlayerGameObjectId)
            return true;

        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].GameObjectId == objectId)
                return true;
        }

        return false;
    }

    private static bool HasHostileWithin(in DutyFlowContext ctx, Vector3 center, float radiusYalms)
    {
        var span = ctx.NearbyActors.Span;
        var rSq = MathF.Max(1f, radiusYalms);
        rSq *= rSq;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (!actor.IsHostile || actor.IsDead)
                continue;
            if (HorizontalDistanceSquared(center, actor.Position) <= rSq
                && MathF.Abs(center.Y - actor.Position.Y) <= MaxArrivalHeightDeltaYalms)
                return true;
        }

        return false;
    }

    private static bool HasNonBossEnemyInCombat(in DutyFlowContext ctx)
    {
        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            if (actor.Kind == DutyFlowActorKind.Enemy && !actor.IsBoss && !actor.IsDead && actor.InCombat)
                return true;
        }

        return false;
    }

    /// <summary>当前战斗状态是否仅由其他楼层（垂直高度差超过 <see cref="CrossFloorDeltaYalms"/>）的敌对单位维持，且非首领战。</summary>
    private bool IsCrossFloorOnlyCombat(in DutyFlowContext ctx)
    {
        if (!ctx.InCombat || ctx.EncounterInBossBattle)
            return false;

        var refY = _node.SetPosPull.IsControllingMovement
            ? _node.SetPosPull.GroundTarget.Y
            : ctx.PlayerPosition.Y;
        var hasCrossFloorHostile = false;
        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            if (actor.Kind != DutyFlowActorKind.Enemy || actor.IsDead)
                continue;
            if (!actor.IsHostile && !actor.IsBoss && !actor.InCombat)
                continue;

            if (MathF.Abs(actor.Position.Y - refY) <= CrossFloorDeltaYalms)
                return false;

            if (actor.IsHostile)
                hasCrossFloorHostile = true;
        }

        return hasCrossFloorHostile;
    }

    private static bool TryFindActor(in DutyFlowContext ctx, ulong gameObjectId, out DutyFlowActor found)
    {
        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            if (actor.GameObjectId != gameObjectId)
                continue;
            found = actor;
            return true;
        }

        found = default;
        return false;
    }

    private static bool TryGetHealer(in DutyFlowContext ctx, out DutyFlowActor healer, bool excludeSelf = false)
    {
        var span = ctx.PartyActors.Span;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var m = ref span[i];
            if (excludeSelf && m.GameObjectId == ctx.PlayerGameObjectId)
                continue;
            if (m.Role == DutyFlowRoleCategory.Healer && !m.IsDead)
            {
                healer = m;
                return true;
            }
        }

        healer = default;
        return false;
    }

    private static bool ArePartyMembersWithin(in DutyFlowContext ctx, float maxDistYalms, bool checkHeight = false)
    {
        var span = ctx.PartyActors.Span;
        var rSq = MathF.Max(1f, maxDistYalms);
        rSq *= rSq;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var m = ref span[i];
            if (m.IsDead || m.GameObjectId == ctx.PlayerGameObjectId)
                continue;

            if (HorizontalDistanceSquared(ctx.PlayerPosition, m.Position) > rSq)
                return false;

            if (checkHeight && MathF.Abs(ctx.PlayerPosition.Y - m.Position.Y) > MaxArrivalHeightDeltaYalms)
                return false;
        }

        return true;
    }
}
