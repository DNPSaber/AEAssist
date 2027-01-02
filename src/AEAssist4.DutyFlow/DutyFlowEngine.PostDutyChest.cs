using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    /// <summary>副本通关后在自由可操作状态下等待最终首领宝箱刷出的超时时间（秒）。</summary>
    public const float PostDutyChestSpawnWaitSec = 4.0f;

    /// <summary>副本通关后开启单个宝箱的交互超时时间（秒）。</summary>
    public const float PostDutyChestInteractTimeoutSec = 15.0f;

    /// <summary>副本通关后开箱阶段的总超时上限（秒，不含过场动画与切图读条）。</summary>
    public const float PostDutyChestTotalTimeoutSec = 30.0f;

    /// <summary>副本通关后成功开箱后的短暂缓冲时间（秒），用于等待第二只宝箱或战利品掷骰列表下发。</summary>
    public const float PostDutyChestPostOpenLootGraceSec = 1.5f;

    /// <summary>无首领场地边界或位于场地外时的通关后宝箱默认搜索半径（yalms）。</summary>
    public const float PostDutyChestDefaultSearchRadiusYalms = 30.0f;

    /// <summary>通关后沿末位首领场地边界搜索宝箱时的外扩余量（yalms）。</summary>
    public const float PostDutyChestArenaBoundsMarginYalms = 4.0f;

    /// <summary>通关后自动开箱的默认最大交互距离（yalms）。</summary>
    public const float PostDutyChestDefaultMaxInteractDistanceYalms = 3.5f;

    private const int PostDutyChestMaxNavFailures = 6;
    private const float PostDutyChestFallbackRadiusWithBoundsYalms = 20.0f;
    private const float PostDutyChestMaxExtraHitboxYalms = 0.5f;
    private const float PostDutyChestApproachStopMaxYalms = 2.2f;

    private readonly HashSet<ulong> _postDutyChestSkippedIds = [];
    private readonly List<DutyFlowNode> _postDutyTrailingChestNodes = [];

    private bool _postDutyChestActive;
    private DutyFlowArenaBounds? _postDutyBossArenaBounds;
    private int _postDutyTrailingChestCursor;
    private float _postDutyChestStartSec = float.NegativeInfinity;
    private float _postDutyChestWaitStartSec = float.NegativeInfinity;
    private float _postDutyChestPauseTickSec = float.NegativeInfinity;
    private bool _postDutyChestOpenedAny;
    private float _postDutyChestLastOpenedSec = float.NegativeInfinity;
    private ulong _postDutyChestActiveTargetId;
    private uint _postDutyChestActiveTargetDataId;
    private bool _postDutyChestInteractSubmitted;
    private float _postDutyChestMissingSince = float.NegativeInfinity;
    private float _postDutyChestInteractStartSec = float.NegativeInfinity;
    private float _postDutyChestLastAttemptSec = float.NegativeInfinity;
    private bool _postDutyChestApproached;
    private bool _postDutyChestSettled;
    private float _postDutyChestSettleUntilSec = float.NegativeInfinity;
    private float _postDutyChestTightenedApproachDistYalms = float.NaN;
    private float _postDutyChestStepInStartSec = float.NegativeInfinity;
    private bool _postDutyChestStepInBlocked;

    /// <summary>当前是否正处于副本通关后的最终首领宝箱开启阶段。</summary>
    public bool IsPostDutyChestLootActive => _postDutyChestActive;

    /// <summary>
    /// 在副本报告通关（<see cref="DutyFlowContext.IsDutyOver"/>）后启动最终首领开箱阶段：
    /// 接管流程文档末尾显式声明的宝箱节点，并在无显式宝箱节点的副本中自动检测并开启最终首领场地内刷出的地面宝箱。
    /// </summary>
    public void BeginPostDutyChestLoot(float nowSec)
    {
        ResetPostDutyChestState();

        if (_document is { Nodes.Count: > 0 } doc)
        {
            var lastBossIdx = -1;
            for (var i = doc.Nodes.Count - 1; i >= 0; i--)
            {
                if (doc.Nodes[i].Kind == DutyFlowNodeKind.BossArena)
                {
                    lastBossIdx = i;
                    break;
                }
            }

            if (lastBossIdx >= 0)
            {
                var bossBounds = doc.Nodes[lastBossIdx].ArenaBounds;
                if (bossBounds is not null && bossBounds.Shape != DutyArenaShape.Unbounded)
                    _postDutyBossArenaBounds = bossBounds;
            }

            var chestScanStart = lastBossIdx >= 0 ? lastBossIdx + 1 : Math.Clamp(_nodeIndex, 0, doc.Nodes.Count);
            for (var i = chestScanStart; i < doc.Nodes.Count; i++)
            {
                var node = doc.Nodes[i];
                if (node.Kind == DutyFlowNodeKind.Interactable
                    && node.InteractableKind == DutyInteractableKind.Chest
                    && !_completedNodeIds.Contains(node.Id))
                {
                    _postDutyTrailingChestNodes.Add(node);
                }
            }
        }

        _postDutyChestActive = true;
        _postDutyChestStartSec = float.IsFinite(nowSec) ? nowSec : 0f;
    }

    /// <summary>取消并清空通关后开箱阶段状态。</summary>
    public void CancelPostDutyChestLoot() => ResetPostDutyChestState();

    /// <summary>
    /// 单帧推进副本通关后的最终首领开箱阶段。
    /// 返回 <c>true</c> 表示仍在等待宝箱刷出、接近开箱或开箱后短暂缓冲，编排器应停留在 <see cref="DutyCycleState.PostDutyLooting"/> 并发布 <paramref name="stepResult"/>；
    /// 返回 <c>false</c> 表示开箱阶段已完成或已安全放弃。
    /// </summary>
    public bool TickPostDutyChestLoot(in DutyFlowContext ctx, out DutyFlowStepResult stepResult)
    {
        stepResult = default;
        if (!_postDutyChestActive)
        {
            // 正常等待结束后保留本轮已处理的对象。仅有新箱子出现时才在退本延迟内恢复，不重启总计时。
            if (float.IsNegativeInfinity(_postDutyChestStartSec) || !CanLoot(in ctx) ||
                !TryFindPostDutyChestActor(in ctx, out _, out _)) return false;
            _postDutyChestActive = true;
        }

        if (!ctx.InDuty || ctx.IsDead || ctx.ForceAbort)
        {
            ResetPostDutyChestState();
            return false;
        }

        if (_isPaused)
        {
            _emittedMoveRequestLastTick = false;
            stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        // 过场动画与切图读条期间冻结所有通关后开箱计时，防止未播完通关演出就提前退本。
        if (ctx.IsCutscene || ctx.IsBetweenAreas)
        {
            if (!float.IsNegativeInfinity(_postDutyChestPauseTickSec) && float.IsFinite(ctx.NowSec))
            {
                var pauseDelta = MathF.Max(0f, ctx.NowSec - _postDutyChestPauseTickSec);
                ShiftPostDutyChestTimers(pauseDelta);
            }
            _postDutyChestPauseTickSec = ctx.NowSec;
            _emittedMoveRequestLastTick = false;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }
        _postDutyChestPauseTickSec = float.NegativeInfinity;

        if (float.IsNegativeInfinity(_postDutyChestStartSec))
            _postDutyChestStartSec = ctx.NowSec;

        if ((ctx.NowSec - _postDutyChestStartSec) >= PostDutyChestTotalTimeoutSec)
        {
            ResetPostDutyChestState();
            return false;
        }

        if (ctx.InCombat || ctx.IsYesNoOpen || ctx.IsRevivePromptOpen)
            return WaitForChest(out stepResult);

        // 阶段 A：已提交开箱交互，等待宝箱消失或变为不可交互。
        if (_postDutyChestInteractSubmitted)
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            if (ctx.IsPlayerBusy)
            {
                _emittedMoveRequestLastTick = false;
                stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }

            var visible = TryFindActor(in ctx, _postDutyChestActiveTargetId, out var pendingChest);
            // 单帧丢失不能确认开箱。重新出现时继续等原目标，避免重复提交或漏开。
            if (!visible && float.IsNegativeInfinity(_postDutyChestMissingSince))
            {
                _postDutyChestMissingSince = ctx.NowSec;
                return WaitForChest(out stepResult);
            }
            if (!visible || !pendingChest.IsInteractable)
            {
                _postDutyChestSkippedIds.Add(_postDutyChestActiveTargetId);
                _postDutyChestOpenedAny = true;
                _postDutyChestLastOpenedSec = visible ? ctx.NowSec : _postDutyChestMissingSince;
                MarkMatchingTrailingChestCompleted(pendingChest.GameObjectId != 0UL ? pendingChest.Position : ctx.PlayerPosition);
                ResetActivePostDutyChestInteraction();
                _emittedMoveRequestLastTick = false;
                if (ctx.NowSec - _postDutyChestLastOpenedSec >= PostDutyChestPostOpenLootGraceSec &&
                    !TryFindPostDutyChestActor(in ctx, out _, out _))
                {
                    _postDutyChestActive = false;
                    return false;
                }
                return WaitForChest(out stepResult);
            }

            _postDutyChestMissingSince = float.NegativeInfinity;
            var interactTimeout = ResolvePostDutyChestInteractTimeout();
            if ((ctx.NowSec - _postDutyChestInteractStartSec) >= interactTimeout)
            {
                _postDutyChestSkippedIds.Add(_postDutyChestActiveTargetId);
                ResetActivePostDutyChestInteraction();
                _emittedMoveRequestLastTick = false;
                stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }

            var pendingDist = ResolvePostDutyChestApproachDistance(ResolvePostDutyChestMaxInteractDistance(), in pendingChest);
            if (!IsWithin(ctx.PlayerPosition, pendingChest.Position, pendingDist))
            {
                _postDutyChestInteractSubmitted = false;
                _postDutyChestInteractStartSec = float.NegativeInfinity;
                _postDutyChestLastAttemptSec = float.NegativeInfinity;
            }
            else
            {
                if ((ctx.NowSec - _postDutyChestLastAttemptSec) >= SubmittedInteractRetryIntervalSec)
                {
                    if (TryPostDutyChestStepCloserOnNoEffect(in ctx, in pendingChest, ResolvePostDutyChestMaxInteractDistance(), out var stepInResult))
                    {
                        stepResult = stepInResult;
                        return true;
                    }

                    _postDutyChestLastAttemptSec = ctx.NowSec;
                    var retry = _port.TryInteract(pendingChest.GameObjectId, pendingChest.DataId, DutyInteractableKind.Chest);
                    if (retry.IsFailed)
                    {
                        _postDutyChestSkippedIds.Add(pendingChest.GameObjectId);
                        ResetActivePostDutyChestInteraction();
                    }
                }

                _emittedMoveRequestLastTick = false;
                stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }
        }

        // 阶段 B：搜索最终首领区域内当前可交互的地面宝箱。
        var hasChest = TryFindPostDutyChestActor(in ctx, out var chestActor, out var matchedNode);
        if (hasChest)
        {
            _postDutyChestWaitStartSec = float.NegativeInfinity;

            // 通关横幅/结算占用期间先静置，避免占用状态下误触发移动或交互失败。
            if (ctx.IsPlayerBusy)
            {
                _emittedMoveRequestLastTick = false;
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }

            var maxInteractDist = matchedNode is not null
                ? matchedNode.MaxInteractDistanceYalms
                : PostDutyChestDefaultMaxInteractDistanceYalms;
            var interactDist = ResolvePostDutyChestApproachDistance(maxInteractDist, in chestActor);

            if (!IsWithin(ctx.PlayerPosition, chestActor.Position, interactDist))
            {
                if (float.IsFinite(_postDutyChestTightenedApproachDistYalms)
                    && !float.IsNegativeInfinity(_postDutyChestStepInStartSec)
                    && (ctx.NowSec - _postDutyChestStepInStartSec) >= InteractStepInMaxMoveSec)
                {
                    var curDist = MathF.Sqrt(HorizontalDistanceSquared(ctx.PlayerPosition, chestActor.Position));
                    _postDutyChestTightenedApproachDistYalms = curDist + InteractStepInBlockedMarginYalms;
                    _postDutyChestStepInBlocked = true;
                    _postDutyChestStepInStartSec = float.NegativeInfinity;
                }
                else
                {
                    var stopDist = Math.Clamp(interactDist * 0.65f, 0.45f, PostDutyChestApproachStopMaxYalms);
                    if (!TryBuildPostDutyChestApproachMove(in ctx, chestActor.Position, stopDist, out var moveResult))
                    {
                        if (float.IsFinite(_postDutyChestTightenedApproachDistYalms))
                        {
                            var curDist = MathF.Sqrt(HorizontalDistanceSquared(ctx.PlayerPosition, chestActor.Position));
                            _postDutyChestTightenedApproachDistYalms = curDist + InteractStepInBlockedMarginYalms;
                            _postDutyChestStepInBlocked = true;
                            _postDutyChestStepInStartSec = float.NegativeInfinity;
                        }
                        else
                        {
                            // 单个宝箱路径不可达或看门狗触发中止时仅放弃该宝箱，绝不让已通关副本失败。
                            _postDutyChestSkippedIds.Add(chestActor.GameObjectId);
                            ResetActivePostDutyChestInteraction();
                            _emittedMoveRequestLastTick = false;
                            stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                            return true;
                        }
                    }
                    else
                    {
                        _postDutyChestApproached = true;
                        _postDutyChestSettled = false;
                        _postDutyChestSettleUntilSec = float.NegativeInfinity;
                        _emittedMoveRequestLastTick = moveResult.MoveRequest.IsActive;
                        stepResult = moveResult;
                        return true;
                    }
                }
            }

            _postDutyChestStepInStartSec = float.NegativeInfinity;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

            // 抵达交互半径后首帧停步静置 0.25s，防止移动惯性打断开箱交互。
            if (!_postDutyChestSettled && (_postDutyChestApproached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
            {
                _postDutyChestApproached = false;
                _postDutyChestSettled = true;
                _postDutyChestSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
                _emittedMoveRequestLastTick = false;
                stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }

            if (!float.IsNegativeInfinity(_postDutyChestSettleUntilSec) && ctx.NowSec < _postDutyChestSettleUntilSec)
            {
                _emittedMoveRequestLastTick = false;
                stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }
            _postDutyChestSettleUntilSec = float.NegativeInfinity;

            _postDutyChestActiveTargetId = chestActor.GameObjectId;
            _postDutyChestActiveTargetDataId = chestActor.DataId;
            if (float.IsNegativeInfinity(_postDutyChestInteractStartSec))
                _postDutyChestInteractStartSec = ctx.NowSec;

            if ((ctx.NowSec - _postDutyChestLastAttemptSec) >= DefaultInteractRetryIntervalSec)
            {
                _postDutyChestLastAttemptSec = ctx.NowSec;
                var res = _port.TryInteract(chestActor.GameObjectId, chestActor.DataId, DutyInteractableKind.Chest);
                if (res.IsFailed)
                {
                    _postDutyChestSkippedIds.Add(chestActor.GameObjectId);
                    ResetActivePostDutyChestInteraction();
                }
                else if (res.IsSucceeded)
                {
                    _postDutyChestInteractSubmitted = true;
                }
            }

            _emittedMoveRequestLastTick = false;
            stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        // 阶段 C：当前场上无待开宝箱。
        if (_postDutyChestOpenedAny)
        {
            // 已成功开过至少一只宝箱：短暂留窗等待第二只宝箱刷出或服务端下发战利品掷骰列表。
            if (!float.IsNegativeInfinity(_postDutyChestLastOpenedSec)
                && (ctx.NowSec - _postDutyChestLastOpenedSec) >= PostDutyChestPostOpenLootGraceSec)
            {
                _postDutyChestActive = false;
                return false;
            }

            _emittedMoveRequestLastTick = false;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        // 尚未看到宝箱：若角色仍处于通关动画占用态，暂不消耗刷出等待计时。
        if (ctx.IsPlayerBusy)
        {
            _emittedMoveRequestLastTick = false;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        // 若流程文档末尾显式声明了宝箱节点，先走近其锚点再等待宝箱刷出（途中一旦刷出会被阶段 B 立即锁定）。
        if (_postDutyTrailingChestCursor < _postDutyTrailingChestNodes.Count)
        {
            var trailingNode = _postDutyTrailingChestNodes[_postDutyTrailingChestCursor];
            var anchorPos = trailingNode.Position.ToVector3();
            var approachDist = MathF.Max(1.0f, trailingNode.MaxInteractDistanceYalms);
            if (!IsWithin(ctx.PlayerPosition, anchorPos, approachDist))
            {
                var stopDist = Math.Clamp(approachDist * 0.75f, 0.45f, 3.8f);
                if (TryBuildPostDutyChestApproachMove(in ctx, anchorPos, stopDist, out var anchorMove))
                {
                    _postDutyChestApproached = true;
                    _postDutyChestSettled = false;
                    _emittedMoveRequestLastTick = anchorMove.MoveRequest.IsActive;
                    stepResult = anchorMove;
                    return true;
                }

                // 锚点本身不可达时跳过该锚点，退回原地短等刷新。
                _postDutyTrailingChestCursor++;
            }
        }

        if (float.IsNegativeInfinity(_postDutyChestWaitStartSec))
            _postDutyChestWaitStartSec = ctx.NowSec;

        var waitLimit = ResolvePostDutyChestSpawnWaitSec();
        if ((ctx.NowSec - _postDutyChestWaitStartSec) >= waitLimit)
        {
            if (_postDutyTrailingChestCursor + 1 < _postDutyTrailingChestNodes.Count)
            {
                _postDutyTrailingChestCursor++;
                _postDutyChestWaitStartSec = float.NegativeInfinity;
                _emittedMoveRequestLastTick = false;
                stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }

            _postDutyChestActive = false;
            return false;
        }

        _emittedMoveRequestLastTick = false;
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        stepResult = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        return true;
    }

    private void ResetPostDutyChestState()
    {
        _postDutyChestActive = false;
        _postDutyBossArenaBounds = null;
        _postDutyTrailingChestNodes.Clear();
        _postDutyTrailingChestCursor = 0;
        _postDutyChestSkippedIds.Clear();
        _postDutyChestStartSec = float.NegativeInfinity;
        _postDutyChestWaitStartSec = float.NegativeInfinity;
        _postDutyChestPauseTickSec = float.NegativeInfinity;
        _postDutyChestOpenedAny = false;
        _postDutyChestLastOpenedSec = float.NegativeInfinity;
        ResetActivePostDutyChestInteraction();
    }

    private void ResetActivePostDutyChestInteraction()
    {
        _postDutyChestMissingSince = float.NegativeInfinity;
        _postDutyChestActiveTargetId = 0UL;
        _postDutyChestActiveTargetDataId = 0u;
        _postDutyChestInteractSubmitted = false;
        _postDutyChestInteractStartSec = float.NegativeInfinity;
        _postDutyChestLastAttemptSec = float.NegativeInfinity;
        _postDutyChestApproached = false;
        _postDutyChestSettled = false;
        _postDutyChestSettleUntilSec = float.NegativeInfinity;
        _postDutyChestTightenedApproachDistYalms = float.NaN;
        _postDutyChestStepInStartSec = float.NegativeInfinity;
        _postDutyChestStepInBlocked = false;
    }

    internal void ShiftPostDutyChestTimers(float delta)
    {
        if (delta <= 0f || !float.IsFinite(delta))
            return;

        Shift(ref _postDutyChestMissingSince, delta);
        Shift(ref _postDutyChestStartSec, delta);
        Shift(ref _postDutyChestWaitStartSec, delta);
        Shift(ref _postDutyChestLastOpenedSec, delta);
        Shift(ref _postDutyChestInteractStartSec, delta);
        Shift(ref _postDutyChestLastAttemptSec, delta);
        Shift(ref _postDutyChestSettleUntilSec, delta);
        Shift(ref _postDutyChestStepInStartSec, delta);
    }

    private float ResolvePostDutyChestApproachDistance(float maxInteractDistYalms, in DutyFlowActor actor)
    {
        var baseDist = MathF.Max(1.0f, maxInteractDistYalms);
        if (float.IsFinite(actor.HitboxRadiusYalms) && actor.HitboxRadiusYalms > 0f)
            baseDist += Math.Clamp(actor.HitboxRadiusYalms, 0f, PostDutyChestMaxExtraHitboxYalms);

        return float.IsFinite(_postDutyChestTightenedApproachDistYalms)
            ? MathF.Min(baseDist, _postDutyChestTightenedApproachDistYalms)
            : baseDist;
    }

    private bool TryPostDutyChestStepCloserOnNoEffect(
        in DutyFlowContext ctx,
        in DutyFlowActor target,
        float maxInteractDistYalms,
        out DutyFlowStepResult moveResult)
    {
        moveResult = default;
        if (_postDutyChestStepInBlocked)
            return false;

        var curDist = MathF.Sqrt(HorizontalDistanceSquared(ctx.PlayerPosition, target.Position));
        if (curDist <= InteractStepInMinDistanceYalms)
            return false;

        var firstTier = MathF.Max(
            InteractStepInMinDistanceYalms,
            MathF.Min(curDist - 0.8f, MathF.Min(maxInteractDistYalms * 0.7f, InteractStepInFirstTierMaxYalms)));
        var nextLimit = !float.IsFinite(_postDutyChestTightenedApproachDistYalms)
            ? firstTier
            : InteractStepInMinDistanceYalms;
        if (nextLimit >= curDist - InteractStepInMinDeltaYalms)
            return false;

        var stopDist = Math.Clamp(nextLimit * 0.65f, 0.45f, PostDutyChestApproachStopMaxYalms);
        if (!TryBuildPostDutyChestApproachMove(in ctx, target.Position, stopDist, out moveResult))
        {
            _postDutyChestStepInBlocked = true;
            return false;
        }

        _postDutyChestTightenedApproachDistYalms = nextLimit;
        _postDutyChestStepInStartSec = ctx.NowSec;
        _postDutyChestInteractSubmitted = false;
        _postDutyChestApproached = true;
        _postDutyChestSettled = false;
        _postDutyChestSettleUntilSec = float.NegativeInfinity;
        _emittedMoveRequestLastTick = moveResult.MoveRequest.IsActive;
        return true;
    }

    private float ResolvePostDutyChestSpawnWaitSec()
    {
        if (_postDutyTrailingChestCursor < _postDutyTrailingChestNodes.Count)
        {
            var node = _postDutyTrailingChestNodes[_postDutyTrailingChestCursor];
            return node.Optional
                ? MathF.Min(node.InteractTimeoutSec, MathF.Max(0.5f, node.MissingSkipTimeoutSec))
                : MathF.Min(node.InteractTimeoutSec, MissingChestSkipTimeoutSec);
        }

        return PostDutyChestSpawnWaitSec;
    }

    private float ResolvePostDutyChestInteractTimeout()
    {
        if (_postDutyTrailingChestCursor < _postDutyTrailingChestNodes.Count)
            return MathF.Max(2f, _postDutyTrailingChestNodes[_postDutyTrailingChestCursor].InteractTimeoutSec);

        return PostDutyChestInteractTimeoutSec;
    }

    private float ResolvePostDutyChestMaxInteractDistance()
    {
        if (_postDutyTrailingChestCursor < _postDutyTrailingChestNodes.Count)
            return MathF.Max(1.0f, _postDutyTrailingChestNodes[_postDutyTrailingChestCursor].MaxInteractDistanceYalms);

        return PostDutyChestDefaultMaxInteractDistanceYalms;
    }

    private void MarkMatchingTrailingChestCompleted(Vector3 openedPos)
    {
        for (var i = _postDutyTrailingChestCursor; i < _postDutyTrailingChestNodes.Count; i++)
        {
            var node = _postDutyTrailingChestNodes[i];
            var r = MathF.Max(1.0f, node.SearchRadiusYalms);
            if (HorizontalDistanceSquared(node.Position.ToVector3(), openedPos) <= r * r)
            {
                _completedNodeIds.Add(node.Id);
                if (i == _postDutyTrailingChestCursor)
                    _postDutyTrailingChestCursor++;
                break;
            }
        }
    }

    private bool TryBuildPostDutyChestApproachMove(
        in DutyFlowContext ctx,
        Vector3 target,
        float stopDist,
        out DutyFlowStepResult moveResult)
    {
        moveResult = default;
        if (ctx.MacroBlockKind == MacroNavigationBlockKind.NavexFailed
            && ctx.MacroNavConsecutiveFailures >= PostDutyChestMaxNavFailures)
        {
            return false;
        }

        var externallyPaused = IsExternallyPausedForWatchdog(in ctx);
        var isMacroNavFailing = ctx.MacroBlockKind == MacroNavigationBlockKind.NavexFailed
            && ctx.MacroNavConsecutiveFailures >= 2;
        var stuck = _watchdog.Evaluate(
            ctx.PlayerPosition,
            target - ctx.PlayerPosition,
            isSupposedToMove: !externallyPaused,
            ctx.NowSec,
            isExternallyPaused: externallyPaused,
            isMacroNavFailing: isMacroNavFailing);
        if (stuck.ShouldAbortDuty)
            return false;

        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, target);
        var move = new DutyFlowMoveRequest(
            IsActive: true,
            TargetPosition: target,
            StopDistanceYalms: stopDist,
            RequestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
            ShouldJump: stuck.ShouldJump,
            DeflectDirectionXZ: stuck.DeflectDirectionXZ,
            ShouldReplan: stuck.ShouldReplan,
            TravelMode: DutyFlowTravelMode.NavexPath);
        moveResult = BuildResult(move, stuck, shouldAbort: false);
        return true;
    }

    private bool TryFindPostDutyChestActor(
        in DutyFlowContext ctx,
        out DutyFlowActor found,
        out DutyFlowNode? matchedNode)
    {
        found = default;
        matchedNode = null;

        // 1. 优先匹配文档末尾显式声明的宝箱节点。
        for (var i = _postDutyTrailingChestCursor; i < _postDutyTrailingChestNodes.Count; i++)
        {
            var node = _postDutyTrailingChestNodes[i];
            if (_completedNodeIds.Contains(node.Id))
                continue;
            if (TryFindNearestEligibleChest(
                in ctx,
                node.DataId,
                node.Position.ToVector3(),
                node.SearchRadiusYalms,
                restrictToBossBounds: false,
                out var nodeChest))
            {
                found = nodeChest;
                matchedNode = node;
                return true;
            }
        }

        // 2. 通用兜底：无显式末尾宝箱节点时，在末位首领场地边界内（或玩家周边同层范围内）自动发现最终首领宝箱。
        var hasBounds = _postDutyBossArenaBounds is not null && _postDutyBossArenaBounds.Shape != DutyArenaShape.Unbounded;
        var playerInsideBounds = hasBounds && IsWithinExpandedArenaBounds(_postDutyBossArenaBounds!, ctx.PlayerPosition, PostDutyChestArenaBoundsMarginYalms);
        if (playerInsideBounds)
        {
            return TryFindNearestEligibleChest(
                in ctx,
                dataId: 0u,
                ctx.PlayerPosition,
                PostDutyChestDefaultSearchRadiusYalms,
                restrictToBossBounds: true,
                out found);
        }

        var fallbackRadius = hasBounds ? PostDutyChestFallbackRadiusWithBoundsYalms : PostDutyChestDefaultSearchRadiusYalms;
        return TryFindNearestEligibleChest(
            in ctx,
            dataId: 0u,
            ctx.PlayerPosition,
            fallbackRadius,
            restrictToBossBounds: false,
            out found);
    }

    private bool TryFindNearestEligibleChest(
        in DutyFlowContext ctx,
        uint dataId,
        Vector3 anchorPos,
        float searchRadiusYalms,
        bool restrictToBossBounds,
        out DutyFlowActor found)
    {
        var span = ctx.NearbyActors.Span;
        var maxDistSq = MathF.Max(1f, searchRadiusYalms);
        maxDistSq *= maxDistSq;
        var bestDistSq = float.MaxValue;
        var hasFound = false;
        found = default;

        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (!actor.IsInteractable
                || actor.GameObjectId == 0UL
                || actor.Kind != DutyFlowActorKind.Chest
                || _handledChests.Contains(actor.GameObjectId)
                || _postDutyChestSkippedIds.Contains(actor.GameObjectId))
            {
                continue;
            }

            if (dataId != 0u && actor.DataId != dataId)
                continue;

            if (MathF.Abs(anchorPos.Y - actor.Position.Y) > MaxArrivalHeightDeltaYalms)
                continue;

            if (restrictToBossBounds)
            {
                // 玩家站位沿用场边余量，自动发现的箱子按实际场地分类，避免把场外沿途箱当作尾王箱。
                if (_postDutyBossArenaBounds is null
                    || !IsWithinExpandedArenaBounds(_postDutyBossArenaBounds, actor.Position, 0f))
                {
                    continue;
                }
            }
            else if (HorizontalDistanceSquared(anchorPos, actor.Position) > maxDistSq)
            {
                continue;
            }

            var playerDistSq = HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position);
            if (playerDistSq < bestDistSq)
            {
                bestDistSq = playerDistSq;
                found = actor;
                hasFound = true;
            }
        }

        return hasFound;
    }

    private static bool IsWithinExpandedArenaBounds(DutyFlowArenaBounds bounds, Vector3 point, float marginYalms)
    {
        switch (bounds.Shape)
        {
            case DutyArenaShape.Circle:
            {
                if (MathF.Abs(point.Y - bounds.Center.Y) > MaxArrivalHeightDeltaYalms + marginYalms)
                    return false;
                var r = MathF.Max(0f, bounds.Radius) + marginYalms;
                return HorizontalDistanceSquared(point, bounds.Center.ToVector3()) <= r * r;
            }

            case DutyArenaShape.Rect:
                return DutyFlowGeometry.IsInsideRectBounds(
                    bounds,
                    point.X,
                    point.Y,
                    point.Z,
                    insetYalms: 0f,
                    edgeEpsilonYalms: marginYalms,
                    maxHeightDeltaYalms: MaxArrivalHeightDeltaYalms);

            case DutyArenaShape.ConvexPolygon:
                return DutyFlowGeometry.IsInsidePolygonBounds(
                    bounds,
                    point.X,
                    point.Y,
                    point.Z,
                    insetYalms: 0f,
                    edgeEpsilonYalms: marginYalms,
                    maxHeightDeltaYalms: MaxArrivalHeightDeltaYalms);

            default:
                return true;
        }
    }
}
