using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private bool IsBossAlreadyDefeated(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var effectiveBossDataId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : _node.ObservedBossDataId;
        var alreadyDefeated = _completedNodeIds.Contains(node.Id)
            || (effectiveBossDataId != 0u && _defeatedBossDataIds.Contains(effectiveBossDataId));
        if (!alreadyDefeated)
            return false;

        InspectBossArenaActors(in ctx, node, effectiveBossDataId, out var bossAlive, out _, out _, out _, out _);
        return !bossAlive;
    }

    private DutyFlowStepResult ExecuteBossArena(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var engagePos = node.Position.ToVector3();
        var effectiveBossDataId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : _node.ObservedBossDataId;
        InspectBossArenaActors(
            in ctx,
            node,
            effectiveBossDataId,
            out var bossAlive,
            out var bossInCombat,
            out var aliveBossDataId,
            out var hasBossCorpse,
            out var corpseBossDataId);

        // 团灭回跑或热重载时，本局已确认击杀且当前无存活首领的房间直接跳过，避免空等 120s 超时。
        var alreadyDefeated = _completedNodeIds.Contains(node.Id)
            || (effectiveBossDataId != 0u && _defeatedBossDataIds.Contains(effectiveBossDataId));
        if (alreadyDefeated && !bossAlive)
        {
            ApplyCombatState(active: false, suspendAutoTarget: false);
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec, reached: false);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 解除限制时首领可能一击倒下，来不及观察到交战；看到它的尸体同样说明已经打过。
        // 此处仅标记已开打并捕获 DataId，须走满 BossGoneConfirmSec（3s）后再记入 _defeatedBossDataIds，
        // 避免同 DataId 分身/小怪死亡或短暂转阶段在下一帧绕过 3s 确认窗直接跳过。
        if (!bossAlive && hasBossCorpse)
        {
            _node.BossEngaged = true;
            var defeatedId = effectiveBossDataId != 0u ? effectiveBossDataId : corpseBossDataId;
            if (defeatedId != 0u)
                _node.ObservedBossDataId = defeatedId;
        }

        // 队友可能先开打：无论是否配置 PrimaryBossDataId，仍在场外（或仅踩在紫线边缘）时必须继续走入安全场地内，避免被封锁线关在门外。
        var inArena = _node.ArrivedAtNode || IsPlayerSafelyInsideBossArena(node, ctx.PlayerPosition);
        var crossFloorOnlyCombat = IsCrossFloorOnlyCombat(in ctx);
        var allowCrossFloorBossDefeatConfirm = crossFloorOnlyCombat && _node.BossEngaged && !bossAlive && inArena;
        if (ctx.InCombat && !allowCrossFloorBossDefeatConfirm)
        {
            if (effectiveBossDataId != 0u)
            {
                if ((bossAlive && (bossInCombat || ctx.EncounterInBossBattle))
                    || (inArena && (!bossAlive || ctx.EncounterInBossBattle)))
                {
                    _node.BossEngaged = true;
                }
            }
            else if (bossAlive && (bossInCombat || ctx.EncounterInBossBattle))
            {
                _node.BossEngaged = true;
                if (aliveBossDataId != 0u)
                    _node.ObservedBossDataId = aliveBossDataId;
            }
            else if (inArena && (ctx.EncounterInBossBattle || (!bossAlive && !HasNonBossEnemyInCombat(in ctx))))
            {
                _node.BossEngaged = true;
            }

            if (TryRunSetPosPullNpcCombatLanding(in ctx, out var bossCombatLandingResult))
                return bossCombatLandingResult;

            AbortActiveSetPosPullNpcIfNeeded();
            _node.ArrivedAtNode = inArena;
            _node.BossGoneSinceSec = float.NegativeInfinity;
            _node.EngageWaitStartSec = float.NegativeInfinity;

            var bossBattleStarted = _node.BossEngaged || bossInCombat || ctx.EncounterInBossBattle;
            if (inArena || IsOutsideTrashCombat(in ctx, bossBattleStarted, bossAlive, bossInCombat))
                return HoldForCombat(in ctx);

            ApplyCombatState(active: true, suspendAutoTarget: false);
            SetState(DutyFlowState.CombatHold);
            return IssueMoveWithWatchdog(in ctx, engagePos, Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f), requestSprint: false);
        }

        if (allowCrossFloorBossDefeatConfirm)
            _node.ArrivedAtNode = true;

        if (!_node.ArrivedAtNode)
        {
            var profile = _roleProfile ?? DutyFlowRoleProfile.CreateDefault(ctx.PlayerRole);
            var effectivePolicy = node.PullPolicy ?? profile.PullPolicy;
            var resolvedRole = profile.Role != DutyFlowRoleCategory.None ? profile.Role : ctx.PlayerRole;
            var isNonTankRole = resolvedRole != DutyFlowRoleCategory.Tank;
            var hasNpcTank = TryGetNpcTank(in ctx, out var npcTank);
            var npcTankLeads = !_node.BossEngaged && hasNpcTank && (effectivePolicy == DutyPullPolicy.NpcTankLead || isNonTankRole);
            var npcTankEngaged = hasNpcTank && (npcTank.InCombat || bossInCombat || ctx.EncounterInBossBattle);
            var isUnboundedArena = node.ArenaBounds is null || node.ArenaBounds.Shape == DutyArenaShape.Unbounded;

            // NPC 坦克已率先接战（即使本地玩家 InCombat 尚未翻真）：立即解除自动选敌挂起并进入战斗保持；有界场地仍在场外时先跨过紫线。
            if (npcTankLeads && npcTankEngaged)
            {
                if (TryRunSetPosPullNpcCombatLanding(in ctx, out var npcTankCombatLandingResult))
                    return npcTankCombatLandingResult;

                AbortActiveSetPosPullNpcIfNeeded();
                _node.NpcTankWaitStartSec = float.NegativeInfinity;
                var bossBattleStarted = _node.BossEngaged || bossInCombat || ctx.EncounterInBossBattle;
                var arrivedForBoss = inArena || (isUnboundedArena && _node.ArrivedAtStaging);
                if (arrivedForBoss || IsOutsideTrashCombat(in ctx, bossBattleStarted, bossAlive, bossInCombat))
                {
                    if (arrivedForBoss)
                    {
                        _node.ArrivedAtNode = true;
                        _lastReachedAnchorPos = ctx.PlayerPosition;
                    }

                    return HoldForCombat(in ctx);
                }

                ApplyCombatState(active: true, suspendAutoTarget: false);
                SetState(DutyFlowState.CombatHold);
                return IssueMoveWithWatchdog(
                    in ctx,
                    engagePos,
                    Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f),
                    requestSprint: false,
                    bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, engagePos));
            }

            // 由 NPC 坦克领跑且尚未接战：先以挂起自动选敌/关战斗态停在场地入口内安全候战点，避免远程/治疗/近战直冲 Boss 中心脸开怪。
            if (npcTankLeads && !_node.NpcTankWaitTimedOut)
            {
                EnsureNodeEntryRecorded(in ctx);
                var stagingPos = ComputeBossStagingPosition(in ctx, node, profile);
                var stagingTolerance = isUnboundedArena
                    ? Math.Clamp(node.ToleranceYalms, 1.0f, 2.5f)
                    : Math.Clamp(node.ToleranceYalms, 0.5f, 1.5f);
                var alreadyCloserInside = inArena
                    && HorizontalDistanceSquared(ctx.PlayerPosition, engagePos) <= HorizontalDistanceSquared(stagingPos, engagePos);
                var atStaging = _node.ArrivedAtStaging
                    || IsWithin(ctx.PlayerPosition, stagingPos, stagingTolerance)
                    || alreadyCloserInside;

                if (!atStaging)
                {
                    if (TryRunSetPosPullNpc(in ctx, node, waypointIndex: 0, stagingPos, isCombatTarget: true, out var stagingPullNpcResult))
                        return stagingPullNpcResult;

                    ApplyCombatState(active: false, suspendAutoTarget: true);
                    SetState(DutyFlowState.RunningNode);
                    var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, stagingPos);
                    var stopDist = Math.Clamp(stagingTolerance * StopDistanceFactor, 0.35f, 1.5f);
                    return IssueMoveWithWatchdog(
                        in ctx,
                        stagingPos,
                        stopDist,
                        requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                        bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, stagingPos));
                }

                _node.ArrivedAtStaging = true;
                _lastReachedAnchorPos = ctx.PlayerPosition;
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

                if (node.WaitForParty && !ArePartyMembersWithin(in ctx, node.PartyGatherDistanceYalms))
                {
                    if (float.IsNegativeInfinity(_node.WaitStartSec))
                        _node.WaitStartSec = ctx.NowSec;

                    ApplyCombatState(active: false, suspendAutoTarget: true);
                    SetState(DutyFlowState.WaitingTransition);
                    if (PauseWaitTimerIfLoadingOrCutscene(in ctx))
                        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

                    if ((ctx.NowSec - _node.WaitStartSec) < node.WaitTimeoutSec)
                        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                }

                if (float.IsNegativeInfinity(_node.NpcTankWaitStartSec))
                    _node.NpcTankWaitStartSec = ctx.NowSec;

                ApplyCombatState(active: false, suspendAutoTarget: true);
                SetState(DutyFlowState.WaitingTransition);
                if (PauseWaitTimerIfLoadingOrCutscene(in ctx))
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

                if ((ctx.NowSec - _node.NpcTankWaitStartSec) < NpcTankEngageWaitTimeoutSec)
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

                _node.NpcTankWaitTimedOut = true;
                _node.NpcTankWaitStartSec = float.NegativeInfinity;
            }

            if (!IsWithin(ctx.PlayerPosition, engagePos, node.ToleranceYalms))
            {
                if (TryRunSetPosPullNpc(in ctx, node, waypointIndex: 0, engagePos, isCombatTarget: true, out var engagePullNpcResult))
                    return engagePullNpcResult;

                ApplyCombatState(active: true, suspendAutoTarget: false);
                SetState(DutyFlowState.RunningNode);
                var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, engagePos);
                return IssueMoveWithWatchdog(in ctx, engagePos, Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f), requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms, bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, engagePos));
            }

            _node.ArrivedAtNode = true;
            _lastReachedAnchorPos = engagePos;
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 击杀判定：曾经开打、人在场内且脱战，首领持续不在存活列表里。脱战而首领仍存活说明它已重置，回到等待开怪。
        if (_node.BossEngaged && !bossAlive)
        {
            if (float.IsNegativeInfinity(_node.BossGoneSinceSec))
                _node.BossGoneSinceSec = ctx.NowSec;

            if ((ctx.NowSec - _node.BossGoneSinceSec) >= BossGoneConfirmSec)
            {
                var defeatedId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : _node.ObservedBossDataId;
                if (defeatedId != 0u)
                    _defeatedBossDataIds.Add(defeatedId);
                _completedNodeIds.Add(node.Id);
                if (_discoverChests && _openBossChests)
                    BeginRoomLoot(node, ctx.NowSec);
                ApplyCombatState(active: false, suspendAutoTarget: false);
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
        }

        _node.BossGoneSinceSec = float.NegativeInfinity;

        // 限时等待队友集合并挂起自动选敌；超时仍继续开怪，队友会在战斗中跟上。
        if (node.WaitForParty && !ArePartyMembersWithin(in ctx, node.PartyGatherDistanceYalms))
        {
            if (float.IsNegativeInfinity(_node.WaitStartSec))
                _node.WaitStartSec = ctx.NowSec;

            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.WaitingTransition);
            if (PauseWaitTimerIfLoadingOrCutscene(in ctx))
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

            if ((ctx.NowSec - _node.WaitStartSec) < node.WaitTimeoutSec)
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (float.IsNegativeInfinity(_node.EngageWaitStartSec))
            _node.EngageWaitStartSec = ctx.NowSec;
        if ((ctx.NowSec - _node.EngageWaitStartSec) >= BossEngageTimeoutSec)
        {
            return Fail(
                DutyFlowFailureReason.WaitTimeout,
                bossAlive
                    ? $"Boss {effectiveBossDataId} was not engaged at node '{node.Id}'."
                    : $"Boss {effectiveBossDataId} was not found at node '{node.Id}'.",
                abortDuty: false);
        }

        return HoldForCombat(in ctx);
    }

    private static void InspectBossArenaActors(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        uint effectiveBossDataId,
        out bool bossAlive,
        out bool bossInCombat,
        out uint aliveBossDataId,
        out bool hasBossCorpse,
        out uint corpseBossDataId)
    {
        bossAlive = false;
        bossInCombat = false;
        aliveBossDataId = 0u;
        hasBossCorpse = false;
        corpseBossDataId = 0u;

        var span = ctx.NearbyActors.Span;
        if (effectiveBossDataId != 0u)
        {
            for (var i = 0; i < span.Length; i++)
            {
                ref readonly var actor = ref span[i];
                // 首领转阶段会暂时不可选中，因此只看种类与 DataId，不看能否选中。
                if (actor.Kind != DutyFlowActorKind.Enemy || actor.DataId != effectiveBossDataId)
                    continue;

                if (actor.IsDead)
                {
                    hasBossCorpse = true;
                    corpseBossDataId = effectiveBossDataId;
                }
                else
                {
                    bossAlive = true;
                    bossInCombat |= actor.InCombat;
                    aliveBossDataId = effectiveBossDataId;
                }
            }

            return;
        }

        // PrimaryBossDataId == 0 时优先匹配场地内标记为 IsBoss 的首领单位，避免拖进来的小怪误判。
        var matchedExplicitBoss = false;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsBoss || !IsInsideBossArena(node, actor.Position))
                continue;

            matchedExplicitBoss = true;
            if (actor.IsDead)
            {
                hasBossCorpse = true;
                if (corpseBossDataId == 0u && actor.DataId != 0u)
                    corpseBossDataId = actor.DataId;
            }
            else
            {
                bossAlive = true;
                bossInCombat |= actor.InCombat;
                if (aliveBossDataId == 0u && actor.DataId != 0u)
                    aliveBossDataId = actor.DataId;
            }
        }

        if (matchedExplicitBoss)
            return;

        // 兜底：若帧来源未填充 IsBoss 标志，则仅对场地内存活敌人做兜底（尸体不兜底，防小怪尸体误判击杀）。
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || actor.IsDead || !IsInsideBossArena(node, actor.Position))
                continue;

            bossAlive = true;
            bossInCombat |= actor.InCombat;
            if (aliveBossDataId == 0u && actor.DataId != 0u)
                aliveBossDataId = actor.DataId;
        }
    }

    /// <summary>判定玩家是否已安全跨过首领房紫线进入内缩安全区，避免在场地边缘提前停步被关在门外。</summary>
    private static bool IsPlayerSafelyInsideBossArena(DutyFlowNode node, Vector3 position)
    {
        var bounds = node.ArenaBounds;
        if (bounds is null || bounds.Shape == DutyArenaShape.Unbounded)
        {
            var safeRadius = MathF.Max(node.ToleranceYalms, UnboundedBossSafeEntryRadiusYalms);
            return IsWithin(position, node.Position.ToVector3(), safeRadius);
        }

        return bounds.Shape switch
        {
            DutyArenaShape.Circle => IsWithin(
                position,
                bounds.Center.ToVector3(),
                MathF.Min(bounds.Radius, MathF.Max(2.0f, bounds.Radius - BossArenaEntryInsetYalms))),
            DutyArenaShape.Rect => IsInsideRectBounds(bounds, position, BossArenaEntryInsetYalms),
            DutyArenaShape.ConvexPolygon when bounds.Vertices.Count >= 3 =>
                IsInsideConvexPolygonBounds(bounds, position, BossArenaEntryInsetYalms),
            _ => IsWithin(position, node.Position.ToVector3(), MathF.Max(node.ToleranceYalms, UnboundedBossSafeEntryRadiusYalms))
        };
    }

    /// <summary>判定场外进战是否确为道中小怪战斗（首领未开打且观测到交战小怪或存活但未进战的首领），避免队友先开首领或踩在紫线边缘时误停在门外。</summary>
    private static bool IsOutsideTrashCombat(in DutyFlowContext ctx, bool bossBattleStarted, bool bossAlive, bool bossInCombat) =>
        !bossBattleStarted && (HasNonBossEnemyInCombat(in ctx) || (bossAlive && !bossInCombat));

    private bool IsOutsideTrashCombatForAnchor(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var effectiveBossDataId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : _node.ObservedBossDataId;
        InspectBossArenaActors(in ctx, node, effectiveBossDataId, out var bossAlive, out var bossInCombat, out _, out _, out _);
        var bossBattleStarted = _node.BossEngaged || bossInCombat || ctx.EncounterInBossBattle;
        return IsOutsideTrashCombat(in ctx, bossBattleStarted, bossAlive, bossInCombat);
    }

    /// <summary>精确判定实体是否位于首领场地内（圆形、旋转矩形与凸多边形均按真实完整几何评估，不内缩）。</summary>
    private static bool IsInsideBossArena(DutyFlowNode node, Vector3 position)
    {
        var bounds = node.ArenaBounds;
        if (bounds is null)
            return IsWithin(position, node.Position.ToVector3(), DefaultArenaRadiusYalms);

        return bounds.Shape switch
        {
            DutyArenaShape.Circle => IsWithin(position, bounds.Center.ToVector3(), bounds.Radius),
            DutyArenaShape.Rect => IsInsideRectBounds(bounds, position, insetYalms: 0f),
            DutyArenaShape.ConvexPolygon when bounds.Vertices.Count >= 3 => IsInsideConvexPolygonBounds(bounds, position, insetYalms: 0f),
            _ => IsWithin(position, node.Position.ToVector3(), DefaultArenaRadiusYalms)
        };
    }

    private static bool IsInsideRectBounds(DutyFlowArenaBounds bounds, Vector3 position, float insetYalms) =>
        DutyFlowGeometry.IsInsideRectBounds(
            bounds,
            position.X,
            position.Y,
            position.Z,
            insetYalms,
            edgeEpsilonYalms: 0f,
            maxHeightDeltaYalms: MaxArrivalHeightDeltaYalms);

    private static bool IsInsideConvexPolygonBounds(DutyFlowArenaBounds bounds, Vector3 position, float insetYalms) =>
        DutyFlowGeometry.IsInsidePolygonBounds(
            bounds,
            position.X,
            position.Y,
            position.Z,
            insetYalms,
            edgeEpsilonYalms: 0f,
            maxHeightDeltaYalms: MaxArrivalHeightDeltaYalms);

    private Vector3 ComputeBossStagingPosition(in DutyFlowContext ctx, DutyFlowNode node, DutyFlowRoleProfile profile)
    {
        var engagePos = node.Position.ToVector3();
        var origin = _node.HasNodeEntryPos && _node.NodeEntryTerritoryId == ctx.TerritoryId
            ? _node.NodeEntryPos
            : ctx.PlayerPosition;
        var dx = origin.X - engagePos.X;
        var dz = origin.Z - engagePos.Z;
        var horizLen = MathF.Sqrt((dx * dx) + (dz * dz));
        if (horizLen < 0.001f)
            return engagePos;

        var dirX = dx / horizLen;
        var dirZ = dz / horizLen;
        var roleDist = profile.EngageDistanceYalms > 0f ? profile.EngageDistanceYalms : MaxUnboundedBossStagingDistanceYalms;

        var bounds = node.ArenaBounds;
        float stagingDist;
        if (bounds is not null && bounds.Shape != DutyArenaShape.Unbounded)
        {
            var boundaryDist = DutyFlowGeometry.ComputeDistanceToArenaBoundaryXZ(bounds, engagePos, dirX, dirZ);
            if (boundaryDist <= 0f)
                return engagePos;

            var maxInsideDist = MathF.Max(0f, boundaryDist - BossArenaStagingInsetYalms);
            stagingDist = MathF.Min(roleDist, maxInsideDist);
        }
        else
        {
            stagingDist = MathF.Max(node.ToleranceYalms, MathF.Min(roleDist, MaxUnboundedBossStagingDistanceYalms));
        }

        return new Vector3(
            engagePos.X + (dirX * stagingDist),
            engagePos.Y,
            engagePos.Z + (dirZ * stagingDist));
    }

    private static bool TryGetNpcTank(in DutyFlowContext ctx, out DutyFlowActor npcTank)
    {
        var span = ctx.PartyActors.Span;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var m = ref span[i];
            if (m.GameObjectId == ctx.PlayerGameObjectId || m.IsDead)
                continue;
            if (m.IsNpcBuddy && m.Role == DutyFlowRoleCategory.Tank)
            {
                npcTank = m;
                return true;
            }
        }

        npcTank = default;
        return false;
    }
}
