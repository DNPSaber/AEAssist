using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private DutyFlowStepResult ExecutePullAnchor(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (ctx.WasMacroTeleportedLastFrame)
            _node.SawMacroTeleportOnNode = true;

        // 玩家已在连续 PullAnchor 之后跨入下游 BossArena（如一波流/手动跑位绕过前置拉怪锚点）：立即衔接至 BossArena，避免整场 Boss 战滞留旧 PullAnchor。
        if (TryAdvanceIntoEnteredBossArena(in ctx))
        {
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 若已提前踩过紧邻的跨楼层步行转场并落到目标楼层（即使瞬间与目标楼层怪交战），优先衔接至转场节点避免滞留旧拉怪锚点。
        if (TryAdvanceLandedCrossFloorTransition(in ctx, node))
        {
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var profile = _roleProfile ?? DutyFlowRoleProfile.CreateDefault(ctx.PlayerRole);
        var effectivePolicy = node.PullPolicy ?? profile.PullPolicy;

        for (var wpStep = 0; wpStep < MaxSameTickAdvances; wpStep++)
        {
            // 战斗位移后跳过已经越过的旧路点，避免脱战后往回倒跑。
            var prevWpIndex = _node.Pull.WaypointIndex;
            SkipPassedWaypoints(ctx.PlayerPosition, node);
            if (_node.Pull.WaypointIndex != prevWpIndex)
                _node.Pull.HadCombatOnCurrentNode = false;

            var isFinalAnchor = _node.Pull.WaypointIndex >= node.Waypoints.Count;
            var target = isFinalAnchor
                ? node.Position.ToVector3()
                : node.Waypoints[_node.Pull.WaypointIndex].ToVector3();

            var ignoreCombat = node.IgnoreCombat;
            var senseRadius = MathF.Max(node.ClearRadiusYalms, PartyCombatSenseRadiusYalms);
            var engageHoldRange = MathF.Max(profile.EngageDistanceYalms + 4f, 18f);
            var hasEngagedHostileInPlayerRange = false;
            var partyOrEnemyCombat = !ignoreCombat && IsPartyOrEnemyInCombat(in ctx, target, senseRadius, engageHoldRange, out hasEngagedHostileInPlayerRange);
            var anyPartyInCombat = !ignoreCombat && HasAnyPartyMemberInCombat(in ctx);
            var nearPullTarget = IsWithin(ctx.PlayerPosition, target, MathF.Max(node.ClearRadiusYalms, node.ToleranceYalms));
            // 仅队友在远端开怪、本地玩家未进战且尚未靠近接敌射程或锚点时，继续沿路径前移靠近，不提前打断寻路停在原地。
            var shouldHoldForPartyCombat = partyOrEnemyCombat && (hasEngagedHostileInPlayerRange || nearPullTarget);
            var crossFloorOnlyCombat = !ignoreCombat && IsCrossFloorOnlyCombat(in ctx);
            var effectiveLocalInCombat = ctx.InCombat && !crossFloorOnlyCombat;
            var inCombatNow = !ignoreCombat && (effectiveLocalInCombat || shouldHoldForPartyCombat);

            // WallToWall 策略在尚未抵达终锚点且队伍安全（治疗存活且未超出牵引/低蓝阈值、自身未濒危）时继续往前拉怪，不中途停步。
            var allowWallToWallPush = effectivePolicy == DutyPullPolicy.WallToWall
                && (!isFinalAnchor || !IsWithin(ctx.PlayerPosition, target, node.ToleranceYalms))
                && !ShouldHoldWallToWallForSafety(in ctx, profile, target);

            if (inCombatNow && !allowWallToWallPush)
            {
                if (TryRunSetPosPullNpcCombatLanding(in ctx, out var combatLandingResult))
                    return combatLandingResult;

                AbortActiveSetPosPullNpcIfNeeded();
                if (IsWithinHeight(ctx.PlayerPosition, target, MathF.Max(node.ClearRadiusYalms, node.ToleranceYalms), CrossFloorDeltaYalms))
                    _node.Pull.HadCombatOnCurrentNode = true;
                ClearSetPosPullNpcPostLandingTimer();
                ClearSetPosPullNpcWaypointSettleTimer();
                _node.Pull.EngageWaitTimer.Reset();
                _node.Pull.WasPullCombatActive = true;
                _node.Pull.CombatClearTimer.Reset();
                return HoldForCombat(in ctx);
            }

            // 脱战短防抖：吸收亲信队友慢半拍脱战或节点多波次宽限引起的 CombatHold <-> RunningNode 翻转。
            var combatExitDebounce = MathF.Max(CombatHoldExitDebounceSec, node.PostCombatWaveGraceSec);
            if (!ignoreCombat && !inCombatNow && _node.Pull.WasPullCombatActive && _state == DutyFlowState.CombatHold)
            {
                _node.Pull.CombatClearTimer.StartIfNotRunning(ctx.NowSec);
                if (!_node.Pull.CombatClearTimer.HasElapsed(ctx.NowSec, combatExitDebounce))
                    return HoldForCombat(in ctx);

                _node.Pull.WasPullCombatActive = false;
                _node.Pull.CombatClearTimer.Reset();
            }
            else if (!inCombatNow)
            {
                _node.Pull.WasPullCombatActive = false;
                _node.Pull.CombatClearTimer.Reset();
            }

            // 脱战或行进中若玩家已经越过当前 PullAnchor 到达下游拉怪节点（严禁跨越门/机关/转场等必经门控），直接前向衔接，避免往回倒跑旧锚点。
            if (!inCombatNow && TryAdvancePassedPullNodes(in ctx, node, target))
            {
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            // SetPos 传送模式下，落向战斗点位或长距离路点前先高空悬停拉取滞后的亲信 NPC，减少道中单人落怪堆暴毙。
            if (TryRunSetPosPullNpc(in ctx, node, _node.Pull.WaypointIndex, target, isFinalAnchor, out var pullNpcResult))
                return pullNpcResult;

            // 若需等待治疗回蓝或远离滞后治疗超过牵引距离，限时暂缓推进并挂起自动选敌；带进入/退出迟滞防 25y 边沿抖动。
            // 队友处于战斗中时绝不因治疗距离停步或抑制输出；治疗在玩家前方时也不得停步等待。
            var healerWaitCoolingDown = !float.IsNegativeInfinity(_healerWaitCooldownUntilSec)
                && ctx.NowSec < _healerWaitCooldownUntilSec;
            if (!ignoreCombat && !partyOrEnemyCombat && !anyPartyInCombat && !healerWaitCoolingDown && NeedsHealerWait(in ctx, profile, target))
            {
                _node.Pull.HealerWaitTimer.StartIfNotRunning(ctx.NowSec);

                if (!_node.Pull.HealerWaitTimer.HasElapsed(ctx.NowSec, HealerWaitTimeoutSec))
                {
                    ApplyCombatState(active: false, suspendAutoTarget: true);
                    _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                    SetState(DutyFlowState.RunningNode);
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                }

                _node.Pull.IsWaitingForHealer = false;
                _node.Pull.HealerWaitTimer.Reset();
                _healerWaitCooldownUntilSec = ctx.NowSec + HealerWaitTimeoutCooldownSec;
            }
            else
            {
                _node.Pull.HealerWaitTimer.Reset();
                if (ignoreCombat || healerWaitCoolingDown || partyOrEnemyCombat || anyPartyInCombat)
                    _node.Pull.IsWaitingForHealer = false;
            }

            if (IsWithin(ctx.PlayerPosition, target, node.ToleranceYalms))
            {
                ClearSetPosPullNpcLandingState();
                _lastReachedAnchorPos = target;
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                if (!isFinalAnchor)
                {
                    if (!inCombatNow && ShouldWaitAfterSetPosWaypointArrival(in ctx, node, target))
                    {
                        var suspendWpCombat = ignoreCombat || crossFloorOnlyCombat;
                        ApplyCombatState(active: !suspendWpCombat, suspendAutoTarget: suspendWpCombat);
                        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                        SetState(DutyFlowState.RunningNode);
                        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                    }

                    ClearSetPosPullNpcWaypointSettleTimer();
                    _node.Pull.WaypointIndex++;
                    _node.Pull.HadCombatOnCurrentNode = false;
                    ResetAutoSlopeSegmentState();
                    continue;
                }

                // WallToWall 到达终锚点时若处于战斗中，停下清怪（IgnoreCombat 节点直接推进）。
                if (inCombatNow)
                {
                    _node.Pull.HadCombatOnCurrentNode = true;
                    ClearSetPosPullNpcPostLandingTimer();
                    _node.Pull.EngageWaitTimer.Reset();
                    _node.Pull.WasPullCombatActive = true;
                    _node.Pull.CombatClearTimer.Reset();
                    return HoldForCombat(in ctx);
                }

                // 到点后清怪半径内仍有存活敌人则等待开怪；限时未进入战斗说明这些敌人不会参战，继续推进。
                if (!ignoreCombat && HasHostileWithin(in ctx, target, node.ClearRadiusYalms))
                {
                    ClearSetPosPullNpcPostLandingTimer();
                    _node.Pull.EngageWaitTimer.StartIfNotRunning(ctx.NowSec);
                    if (!_node.Pull.EngageWaitTimer.HasElapsed(ctx.NowSec, PullEngageTimeoutSec))
                        return HoldForCombat(in ctx);
                }

                var suspendCombat = ignoreCombat || crossFloorOnlyCombat;
                if (ShouldWaitAfterSetPosPullAnchorLanding(in ctx, node, target))
                {
                    ApplyCombatState(active: !suspendCombat, suspendAutoTarget: suspendCombat);
                    _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                    SetState(DutyFlowState.RunningNode);
                    return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                }

                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            var suspendMoveCombat = ignoreCombat || crossFloorOnlyCombat;
            ApplyCombatState(active: !suspendMoveCombat, suspendAutoTarget: suspendMoveCombat);
            SetState(DutyFlowState.RunningNode);
            var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, target);
            var stopDist = Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f);
            var segOrigin = ResolveWaypointSegmentOrigin(node, _node.Pull.WaypointIndex);
            return IssueMoveWithWatchdog(
                in ctx,
                target,
                stopDist,
                requestSprint: profile.UseSprintBetweenPulls && distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, target, segOrigin));
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private bool ShouldHoldWallToWallForSafety(in DutyFlowContext ctx, DutyFlowRoleProfile profile, Vector3 target)
    {
        var party = ctx.PartyActors.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.GameObjectId == ctx.PlayerGameObjectId)
            {
                if (member.HpRatio < 0.35f)
                    return true;
                continue;
            }

            if (member.Role == DutyFlowRoleCategory.Healer && member.IsDead)
                return true;
        }

        return NeedsHealerWait(in ctx, profile, target);
    }

    private bool NeedsHealerWait(in DutyFlowContext ctx, DutyFlowRoleProfile profile, Vector3 target)
    {
        if (_document?.RequiresDirectTeleport == true || ShouldBypassHealerWaitForSetPosPullNpc(in ctx, target))
        {
            _node.Pull.IsWaitingForHealer = false;
            return false;
        }

        if (HasAnyPartyMemberInCombat(in ctx))
        {
            _node.Pull.IsWaitingForHealer = false;
            return false;
        }

        if (!TryGetHealer(in ctx, out var healer, excludeSelf: true))
        {
            _node.Pull.IsWaitingForHealer = false;
            return false;
        }

        // 真人常规排本队列中，非坦克输出位不应因真人治疗领先或回蓝而原地停等/抑制战斗（由真人坦克与治疗主导推进节奏）。
        var resolvedRole = profile.Role != DutyFlowRoleCategory.None ? profile.Role : ctx.PlayerRole;
        if (!healer.IsNpcBuddy && resolvedRole != DutyFlowRoleCategory.Tank && HasAlivePartyTank(in ctx))
        {
            _node.Pull.IsWaitingForHealer = false;
            return false;
        }

        var maxDist = MathF.Max(1f, profile.MaxHealerDistanceYalms);
        var enterMp = Math.Clamp(profile.WaitForHealerMpRatio, 0f, 1f);
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, healer.Position);
        // 治疗位于玩家行进方向前方或已进入下游节点时，向前推进反而缩小间距；原地等待只会拉大距离造成 30s 假死。
        var healerAhead = IsActorAheadOfPlayer(in ctx, healer.Position, target);
        var needDistEnter = !healerAhead && distSq > maxDist * maxDist;

        if (!_node.Pull.IsWaitingForHealer)
        {
            if (healer.MpRatio < enterMp || needDistEnter)
            {
                _node.Pull.IsWaitingForHealer = true;
                return true;
            }

            return false;
        }

        // 退出等待采用迟滞收缩（默认 25y -> 18y、MP +5%），防止在 25y 边沿反复急停起步。
        var resumeDist = MathF.Min(maxDist * 0.72f, MathF.Max(1f, maxDist - 7f));
        var resumeMp = MathF.Min(0.95f, enterMp + 0.05f);
        var needDistHold = !healerAhead && distSq > resumeDist * resumeDist;
        if (healer.MpRatio < resumeMp || needDistHold)
            return true;

        _node.Pull.IsWaitingForHealer = false;
        return false;
    }

    private bool TryAdvanceIntoEnteredBossArena(in DutyFlowContext ctx)
    {
        if (_document is null || _document.RequiresDirectTeleport || _node.SetPosPull.BlocksForwardNodeSkip || ctx.WasMacroTeleportedLastFrame || _nodeIndex + 1 >= _document.Nodes.Count
            || ResolveNextIndex(_document.Nodes[_nodeIndex], _nodeIndex) != _nodeIndex + 1)
            return false;

        for (var j = _nodeIndex + 1; j < _document.Nodes.Count; j++)
        {
            var candidate = _document.Nodes[j];
            if (candidate.Kind == DutyFlowNodeKind.PullAnchor)
            {
                if (ResolveNextIndex(candidate, j) != j + 1)
                    return false;
                continue;
            }

            if (candidate.Kind != DutyFlowNodeKind.BossArena)
                return false;

            var entered = IsPlayerEnteredBossArena(in ctx, candidate);
            if (!entered)
                return false;

            AdvanceDirectlyToNode(j, ctx.PlayerPosition, ctx.NowSec);
            return true;
        }

        return false;
    }

    private static bool IsPlayerEnteredBossArena(in DutyFlowContext ctx, DutyFlowNode bossNode)
    {
        if (bossNode.ArenaBounds is { Shape: not DutyArenaShape.Unbounded })
        {
            if (IsInsideBossArena(bossNode, ctx.PlayerPosition))
                return true;
        }
        else if (IsWithin(ctx.PlayerPosition, bossNode.Position.ToVector3(), MathF.Max(bossNode.ToleranceYalms, UnboundedBossSafeEntryRadiusYalms)))
        {
            return true;
        }

        return ctx.EncounterInBossBattle
            && IsWithinHeight(ctx.PlayerPosition, bossNode.Position.ToVector3(), ResolveArenaLeashRadius(bossNode) + 5f, MaxArrivalHeightDeltaYalms);
    }

    private bool TryAdvanceLandedCrossFloorTransition(in DutyFlowContext ctx, DutyFlowNode currentNode)
    {
        if (ctx.IsBetweenAreas || _document is null || _document.RequiresDirectTeleport)
            return false;
        var nextIndex = ResolveNextIndex(currentNode, _nodeIndex);
        if ((uint)nextIndex >= (uint)_document.Nodes.Count)
            return false;

        if (_node.SetPosPull.IsHoverActive && !(_node.SawBetweenAreasOnNode || ctx.SawBetweenAreas))
            return false;

        var currPos = currentNode.Position.ToVector3();
        if (HasHostileWithin(in ctx, currPos, currentNode.ClearRadiusYalms))
            return false;

        var nextNode = _document.Nodes[nextIndex];
        if (nextNode.Kind != DutyFlowNodeKind.Transition
            || nextNode.UseReturnSpell
            || IsVerticalLiftTransition(nextNode)
            || nextNode.ExpectedDestination is not { } transDest)
        {
            return false;
        }

        var playerPos = ctx.PlayerPosition;
        var transPos = nextNode.Position.ToVector3();
        var destPos = transDest.ToVector3();
        var notNearCurrent = !IsWithinHeight(playerPos, currPos, MathF.Max(currentNode.ToleranceYalms, 6f), MaxArrivalHeightDeltaYalms);
        var landedOnDestFloor = IsLandedOnCrossFloorTransitionDestination(playerPos, transPos, destPos);
        var spanEnough = Vector3.DistanceSquared(transPos, destPos) >= 12f * 12f
            || MathF.Abs(transPos.Y - destPos.Y) > CrossFloorDeltaYalms;
        var reachedDestAfterArea = (_node.SawBetweenAreasOnNode || ctx.SawBetweenAreas)
            && spanEnough
            && IsWithinHeight(playerPos, destPos, MathF.Max(nextNode.ToleranceYalms, 4f), MaxArrivalHeightDeltaYalms);
        if (!notNearCurrent || (!landedOnDestFloor && !reachedDestAfterArea))
            return false;

        AdvanceDirectlyToNode(nextIndex, playerPos, ctx.NowSec);
        return true;
    }

    private bool TryAdvancePassedPullNodes(in DutyFlowContext ctx, DutyFlowNode currentNode, Vector3 currentTarget)
    {
        if (_document is null || _document.RequiresDirectTeleport || _node.SetPosPull.BlocksForwardNodeSkip || ctx.WasMacroTeleportedLastFrame)
            return false;
        var nextIndex = ResolveNextIndex(currentNode, _nodeIndex);
        if ((uint)nextIndex >= (uint)_document.Nodes.Count)
            return false;

        var currPos = currentNode.Position.ToVector3();
        if (HasHostileWithin(in ctx, currPos, currentNode.ClearRadiusYalms))
            return false;

        var playerPos = ctx.PlayerPosition;
        var hasOrigin = _lastReachedAnchorPos.HasValue;
        var originPos = _lastReachedAnchorPos.GetValueOrDefault();
        var movedFromOriginSq = hasOrigin ? HorizontalDistanceSquared(playerPos, originPos) : 0f;
        var distToCurrTarget = MathF.Sqrt(HorizontalDistanceSquared(playerPos, currentTarget));
        var distToCurrAnchor = MathF.Sqrt(HorizontalDistanceSquared(playerPos, currPos));

        // 1. 多节点前向衔接：玩家经一波流或手动跑位已抵达更下游的同层 PullAnchor（中间仅隔 PullAnchor 且跳过的锚点无残余敌对），直接前跳至最远命中节点。
        if (nextIndex == _nodeIndex + 1 && movedFromOriginSq >= 15f * 15f)
        {
            var bestIdx = -1;
            var blockedByHostile = false;
            for (var j = _nodeIndex + 1; j < _document.Nodes.Count; j++)
            {
                var candidate = _document.Nodes[j];
                if (candidate.Kind != DutyFlowNodeKind.PullAnchor)
                    break;

                if (j > _nodeIndex + 1)
                {
                    var prevSkipped = _document.Nodes[j - 1];
                    if (ResolveNextIndex(prevSkipped, j - 1) != j
                        || HasHostileWithin(in ctx, prevSkipped.Position.ToVector3(), prevSkipped.ClearRadiusYalms))
                    {
                        blockedByHostile = true;
                        break;
                    }
                }

                if (TryGetClosestSameFloorNodePoint(playerPos, candidate, out var nearestPtDist))
                {
                    var captureRadius = MathF.Max(candidate.ClearRadiusYalms, 20f);
                    var refCurrDist = MathF.Min(distToCurrTarget, distToCurrAnchor);
                    if (nearestPtDist <= captureRadius && nearestPtDist + 15f < refCurrDist)
                        bestIdx = j;
                }
            }

            if (bestIdx > _nodeIndex)
            {
                AdvanceDirectlyToNode(bestIdx, playerPos, ctx.NowSec);
                return true;
            }

            if (blockedByHostile)
                return false;
        }

        // 2. 相邻 PullAnchor -> 非电梯/非返回 Transition：若玩家已落到目标楼层/落点且不在原锚点附近，直接衔接以防同坐标回拉。
        var nextNode = _document.Nodes[nextIndex];
        if (nextNode.Kind == DutyFlowNodeKind.Transition
            && !nextNode.UseReturnSpell
            && !IsVerticalLiftTransition(nextNode)
            && nextNode.ExpectedDestination is { } transDest)
        {
            var transPos = nextNode.Position.ToVector3();
            var destPos = transDest.ToVector3();
            var notNearCurrent = !IsWithinHeight(playerPos, currPos, MathF.Max(currentNode.ToleranceYalms, 6f), MaxArrivalHeightDeltaYalms);
            var spanEnough = Vector3.DistanceSquared(transPos, destPos) >= 12f * 12f
                || MathF.Abs(transPos.Y - destPos.Y) > CrossFloorDeltaYalms;
            var landedOnDestFloor = IsLandedOnCrossFloorTransitionDestination(playerPos, transPos, destPos);
            var reachedDest = IsWithinHeight(playerPos, destPos, MathF.Max(nextNode.ToleranceYalms, 4f), MaxArrivalHeightDeltaYalms);
            if (notNearCurrent && spanEnough && (landedOnDestFloor || reachedDest))
            {
                AdvanceDirectlyToNode(nextIndex, playerPos, ctx.NowSec);
                return true;
            }
        }

        // 3. 相邻 PullAnchor 走廊段前向衔接：玩家已越过当前锚点进入 currentNode -> next 的走廊段（含坡道爬升后已位于 next 同楼层）。
        if (nextNode.Kind != DutyFlowNodeKind.PullAnchor)
            return false;

        var nextEntry = nextNode.Waypoints.Count > 0
            ? nextNode.Waypoints[0].ToVector3()
            : nextNode.Position.ToVector3();
        if (MathF.Abs(playerPos.Y - nextEntry.Y) > MaxArrivalHeightDeltaYalms)
            return false;

        var segX = nextEntry.X - currPos.X;
        var segZ = nextEntry.Z - currPos.Z;
        var segLenSq = (segX * segX) + (segZ * segZ);
        if (segLenSq <= 16f)
            return false;

        var relX = playerPos.X - currPos.X;
        var relZ = playerPos.Z - currPos.Z;
        var dotForward = (relX * segX) + (relZ * segZ);
        if (dotForward <= 0f)
            return false;

        var segLen = MathF.Sqrt(segLenSq);
        var distToNextEntry = MathF.Sqrt(HorizontalDistanceSquared(playerPos, nextEntry));
        if (distToNextEntry + 2f >= segLen)
            return false;

        var projT = Math.Clamp(dotForward / segLenSq, 0f, 1f);
        var projX = currPos.X + (segX * projT);
        var projZ = currPos.Z + (segZ * projT);
        var latDx = playerPos.X - projX;
        var latDz = playerPos.Z - projZ;
        var maxLat = MathF.Max(18f, segLen * 0.45f);
        if ((latDx * latDx) + (latDz * latDz) > maxLat * maxLat)
            return false;

        // 发卡弯防护：须满足已爬上更高楼层坡道、或沿 origin -> currPos 方向已越过 currPos、或明显更靠近 nextEntry 且已离开起点。
        // An upper switchback can lead back to the respawn floor. Height alone does not prove traversal.
        var climbedPastCurrent = MathF.Abs(playerPos.Y - currPos.Y) > MaxArrivalHeightDeltaYalms
            && (!hasOrigin || MathF.Abs(originPos.Y - nextEntry.Y) > MaxArrivalHeightDeltaYalms);
        var passedAlongApproach = false;
        if (hasOrigin)
        {
            var approachX = currPos.X - originPos.X;
            var approachZ = currPos.Z - originPos.Z;
            var approachLenSq = (approachX * approachX) + (approachZ * approachZ);
            passedAlongApproach = approachLenSq > 16f
                && (((playerPos.X - originPos.X) * approachX) + ((playerPos.Z - originPos.Z) * approachZ)) >= approachLenSq;
        }
        var clearlyCloserAndMoved = movedFromOriginSq >= 15f * 15f && distToNextEntry + 15f < distToCurrAnchor;
        if (!climbedPastCurrent && !passedAlongApproach && !clearlyCloserAndMoved)
            return false;

        AdvanceDirectlyToNode(nextIndex, playerPos, ctx.NowSec);
        return true;
    }

    private static bool TryGetClosestSameFloorNodePoint(Vector3 playerPos, DutyFlowNode node, out float bestDist)
    {
        bestDist = float.PositiveInfinity;
        var found = false;

        var pos = node.Position.ToVector3();
        if (MathF.Abs(playerPos.Y - pos.Y) <= MaxArrivalHeightDeltaYalms)
        {
            bestDist = MathF.Sqrt(HorizontalDistanceSquared(playerPos, pos));
            found = true;
        }

        for (var i = 0; i < node.Waypoints.Count; i++)
        {
            var wp = node.Waypoints[i].ToVector3();
            if (MathF.Abs(playerPos.Y - wp.Y) > MaxArrivalHeightDeltaYalms)
                continue;

            var d = MathF.Sqrt(HorizontalDistanceSquared(playerPos, wp));
            if (d < bestDist)
            {
                bestDist = d;
                found = true;
            }
        }

        return found;
    }

    private bool IsActorAheadOfPlayer(in DutyFlowContext ctx, Vector3 actorPos, Vector3 currentTarget)
    {
        var playerPos = ctx.PlayerPosition;
        var playerToTargetSq = HorizontalDistanceSquared(playerPos, currentTarget);
        var actorToTargetSq = HorizontalDistanceSquared(actorPos, currentTarget);
        if (actorToTargetSq + 1f < playerToTargetSq)
            return true;

        var toTargetX = currentTarget.X - playerPos.X;
        var toTargetZ = currentTarget.Z - playerPos.Z;
        var toActorX = actorPos.X - playerPos.X;
        var toActorZ = actorPos.Z - playerPos.Z;
        if ((toTargetX * toActorX) + (toTargetZ * toActorZ) > 0f)
            return true;

        // 玩家卡在旧节点或刚过拐角时，若治疗已显著靠近任一下游节点（比玩家更靠前），同样视为领先前方。
        if (_document is not null)
        {
            var j = _nodeIndex;
            for (var step = 0; step < 5; step++)
            {
                j = ResolveNextIndex(_document.Nodes[j], j);
                if ((uint)j >= (uint)_document.Nodes.Count)
                    break;
                var nodePos = _document.Nodes[j].Position.ToVector3();
                if (MathF.Abs(actorPos.Y - nodePos.Y) > CrossFloorDeltaYalms)
                    continue;

                var actorNodeSq = HorizontalDistanceSquared(actorPos, nodePos);
                var playerNodeSq = HorizontalDistanceSquared(playerPos, nodePos);
                if (actorNodeSq + 25f < playerNodeSq && actorNodeSq <= 35f * 35f)
                    return true;
            }
        }

        return false;
    }
}
