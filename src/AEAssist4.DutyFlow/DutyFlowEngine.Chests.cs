using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private const float ChestReach = 2f;
    private const float RouteChestRange = 8f;
    private const float BossChestRange = 50f;
    private const float KnownChestRange = 35f;
    private const float RoomSpawnSec = 1.25f;
    private const float NoProgressSec = 4f;
    private DutyFlowNode? _lootRoom;
    private float _roomSearchStart, _chestProgressAt, _chestBestDistance;
    private const float ChestAttemptTimeoutSec = 10f;
    private readonly HashSet<ulong> _handledChests = [];
    private bool _openBossChests = true, _openNonBossChests = true, _discoverChests;
    private ulong _chestId;
    private float _chestStart, _chestAttempt, _chestGoneSince, _bossChestUntil;
    private bool _chestSubmitted;

    // 单独预览流程时只执行文档节点，自动副本额外处理沿途未标注的宝箱。
    internal void ConfigureChests(bool boss, bool other)
    {
        _openBossChests = boss;
        _openNonBossChests = other;
        _discoverChests = boss || other;
        if (!boss) _lootRoom = null;
        if (!_discoverChests) _chestId = 0;
    }

    // 由循环统一冻结开箱计时，覆盖过图断帧和节点引擎已结束的退本阶段。
    internal void ShiftChestTimers(float delta)
    {
        Shift(ref _chestStart, delta);
        Shift(ref _chestAttempt, delta);
        Shift(ref _chestGoneSince, delta);
        Shift(ref _bossChestUntil, delta);
        Shift(ref _roomSearchStart, delta);
        Shift(ref _chestProgressAt, delta);
    }

    private void ResetChestSearch(bool clearHistory)
    {
        _discoverChests = false;
        _openBossChests = _openNonBossChests = true;
        _chestId = 0;
        _chestSubmitted = false;
        _lootRoom = null;
        _roomSearchStart = _chestProgressAt = float.NegativeInfinity;
        _chestStart = _chestAttempt = _chestGoneSince = _bossChestUntil = float.NegativeInfinity;
        if (clearHistory) _handledChests.Clear();
    }

    // 宝箱常在场边，使用完整场地，不使用玩家进场时的内缩边界。上下层不能只看 XZ。
    private static bool ChestInside(DutyFlowNode boss, Vector3 position)
    {
        var y = boss.ArenaBounds is { Shape: DutyArenaShape.Circle or DutyArenaShape.Rect } bounds
            ? bounds.Center.Y : boss.Position.Y;
        return MathF.Abs(position.Y - y) <= MaxArrivalHeightDeltaYalms && IsInsideBossArena(boss, position);
    }

    private DutyFlowNode? ChestArena(Vector3 position)
    {
        if (_document != null)
            foreach (var node in _document.Nodes)
                if (node.Kind == DutyFlowNodeKind.BossArena && ChestInside(node, position)) return node;
        return null;
    }

    private bool WantsChest(Vector3 position) => ChestArena(position) != null ? _openBossChests : _openNonBossChests;

    // 有专门路线节点的箱子交给原流程，避免抢先开完又回到原点等待刷新。
    private bool HasUpcomingChestNode(in DutyFlowActor chest)
    {
        if (_document == null) return false;
        for (var i = _nodeIndex + 1; i < _document.Nodes.Count; i++)
        {
            var node = _document.Nodes[i];
            if (node.Kind == DutyFlowNodeKind.Interactable && node.InteractableKind == DutyInteractableKind.Chest &&
                (node.DataId == 0 || node.DataId == chest.DataId) &&
                IsWithin(chest.Position, node.Position.ToVector3(), MathF.Max(1f, node.SearchRadiusYalms))) return true;
        }
        return false;
    }

    private static bool CanLoot(in DutyFlowContext ctx) =>
        ctx.InDuty && !ctx.InCombat && !ctx.IsDead && !ctx.IsBetweenAreas && !ctx.IsCutscene &&
        !ctx.IsPlayerBusy && !ctx.IsYesNoOpen && !ctx.IsRevivePromptOpen && !ctx.ForceAbort;

    // 只由已确认的击杀进入，回跑经过已击杀的房间不重复等待。
    private void BeginRoomLoot(DutyFlowNode boss, float now)
    {
        _lootRoom = boss;
        _roomSearchStart = float.NegativeInfinity;
        _bossChestUntil = now + 30f;
    }

    private void ResumeChestSearch(DutyFlowDocument document, int index, in DutyFlowContext ctx, bool territoryChanged)
    {
        if (!territoryChanged && _document != null && _nodeIndex == index &&
            _document.Nodes.Count > index && _document.Nodes[index].Id == document.Nodes[index].Id &&
            ctx.InDuty && !ctx.IsDead && !ctx.IsRevivePromptOpen && !ctx.IsDutyOver)
        {
            // 同节点重载时使用新文档的场地边界，保留尚未确认的交互及剩余等候时间。
            var room = _lootRoom == null ? null : document.Nodes.Find(n =>
                n.Kind == DutyFlowNodeKind.BossArena && n.Id == _lootRoom.Id);
            if (_lootRoom == null || room != null && ChestInside(room, ctx.PlayerPosition))
            {
                _lootRoom = room;
                if (_isPaused) ShiftChestTimers(MathF.Max(0f, ctx.NowSec - _pausedAtSec));
                return;
            }
        }
        ResetChestSearch(clearHistory: territoryChanged);
    }

    private bool IsKnownChest(Vector3 position)
    {
        if (_document?.RouteChests is not { } points) return false;
        foreach (var point in points)
            if (Vector3.DistanceSquared(point.ToVector3(), position) <= 2.5f * 2.5f) return true;
        return false;
    }

    private bool WaitForChest(out DutyFlowStepResult result)
    {
        result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        return true;
    }

    private bool TryLootOnRoute(in DutyFlowContext ctx, out DutyFlowStepResult result)
    {
        result = default;
        if (_document == null || _recoveringFromDeath || _node.Interact.Submitted || _node.Transition.Submitted ||
            _node.Interact.AwaitingYesNoConfirm || (uint)_nodeIndex >= (uint)_document.Nodes.Count) return false;

        var node = _document.Nodes[_nodeIndex];
        var explicitChest = node.Kind == DutyFlowNodeKind.Interactable && node.InteractableKind == DutyInteractableKind.Chest;
        if (_lootRoom is { } boss)
        {
            // 下一个节点可能立即启动传送。先在本房间等候出箱并逐一处理，已有脚本宝箱仍按路线执行。
            var nextIsRoomChest = explicitChest && ChestInside(boss, node.Position.ToVector3());
            if (!nextIsRoomChest && ctx.NowSec < _bossChestUntil && ChestInside(boss, ctx.PlayerPosition) && !ctx.InCombat)
            {
                if (!CanLoot(in ctx)) return WaitForChest(out result);
                if (float.IsNegativeInfinity(_roomSearchStart)) _roomSearchStart = ctx.NowSec;
                if (TryNearbyChest(in ctx, boss, out result)) return true;
                if (ctx.NowSec - _roomSearchStart < RoomSpawnSec) return WaitForChest(out result);
            }
            _lootRoom = null;
            _chestId = 0;
        }
        if (explicitChest || _node.Boss.Engaged || !CanLoot(in ctx)) return false;
        // 未提交交互、未进入转场时才允许沿途拾取，脚本等待、战斗与复活过程不抢控制。
        if (node.Kind is not (DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.BossArena or
            DutyFlowNodeKind.Transition or DutyFlowNodeKind.Interactable)) return false;
        if (_chestId == 0 && _state is (DutyFlowState.Interacting or DutyFlowState.WaitingTransition)) return false;
        return TryNearbyChest(in ctx, null, out result);
    }

    private bool TryNearbyChest(in DutyFlowContext ctx, DutyFlowNode? roomToLoot, out DutyFlowStepResult result)
    {
        result = default;
        if (_chestId != 0)
        {
            if (!TryFindActor(in ctx, _chestId, out var target) || !target.IsInteractable ||
                target.Kind != DutyFlowActorKind.Chest)
            {
                if (_chestSubmitted)
                {
                    // 短暂丢帧不能视作开启成功。通关后还要给战利品列表留出刷新时间。
                    if (float.IsNegativeInfinity(_chestGoneSince)) _chestGoneSince = ctx.NowSec;
                    if (ctx.NowSec - _chestGoneSince < (roomToLoot == null ? 0.3f : 1f) &&
                        ctx.NowSec - _chestStart < ChestAttemptTimeoutSec) return WaitForChest(out result);
                    _handledChests.Add(_chestId);
                }
                _chestId = 0;
            }
            else if (ctx.NowSec - _chestStart >= ChestAttemptTimeoutSec)
            {
                _handledChests.Add(_chestId);
                _port.OnNodeSkipped(_nodeIndex, "treasure", DutyFlowNodeKind.Interactable, "Nearby chest timed out.");
                _chestId = 0;
            }
        }

        var nearest = float.MaxValue;
        DutyFlowActor chest = default;
        foreach (ref readonly var actor in ctx.NearbyActors.Span)
        {
            if (actor.Kind != DutyFlowActorKind.Chest || !actor.IsInteractable || actor.GameObjectId == 0 ||
                _handledChests.Contains(actor.GameObjectId) || !IsWithin(ctx.PlayerPosition, actor.Position, BossChestRange))
                continue;
            if (roomToLoot != null)
            {
                if (!ChestInside(roomToLoot, actor.Position)) continue;
            }
            else if (ChestArena(actor.Position) is { } room)
            {
                if (!_openBossChests || !ChestInside(room, ctx.PlayerPosition) ||
                    !_completedNodeIds.Contains(room.Id) && !_defeatedBossDataIds.Contains(room.PrimaryBossDataId))
                    continue;
            }
            else if (!_openNonBossChests ||
                !(IsWithin(ctx.PlayerPosition, actor.Position, RouteChestRange) ||
                  IsWithin(ctx.PlayerPosition, actor.Position, KnownChestRange) && IsKnownChest(actor.Position)))
                continue;

            if (!ctx.IsDutyOver && HasUpcomingChestNode(in actor)) continue;
            var distance = HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position);
            if (distance >= nearest && actor.GameObjectId != _chestId) continue;
            nearest = distance;
            chest = actor;
            if (actor.GameObjectId == _chestId) break;
        }

        if (chest.GameObjectId == 0)
        {
            _chestId = 0;
            return false;
        }
        _chestGoneSince = float.NegativeInfinity;
        if (_chestId != chest.GameObjectId)
        {
            _chestId = chest.GameObjectId;
            _chestStart = _chestProgressAt = ctx.NowSec;
            _chestBestDistance = MathF.Sqrt(nearest);
            _chestAttempt = float.NegativeInfinity;
            _chestSubmitted = false;
        }
        var move = DutyFlowMoveRequest.None;
        if (nearest > ChestReach * ChestReach)
        {
            // 登记位置只用于决定是否靠近。移动目标始终取本帧实体，不走向空的静态点。
            var distance = MathF.Sqrt(nearest);
            if (distance < _chestBestDistance - 0.5f)
            {
                _chestBestDistance = distance;
                _chestProgressAt = ctx.NowSec;
            }
            if (ctx.NowSec - _chestProgressAt >= NoProgressSec)
            {
                _handledChests.Add(_chestId);
                _chestId = 0;
                _port.OnNodeSkipped(_nodeIndex, "treasure", DutyFlowNodeKind.Interactable, "No progress toward chest.");
                return false;
            }
            move = new(true, chest.Position, 1.5f, false, false, default, false);
        }
        else if (ctx.NowSec - _chestAttempt >= (_chestSubmitted ? SubmittedInteractRetryIntervalSec : DefaultInteractRetryIntervalSec))
        {
            _chestAttempt = ctx.NowSec;
            var submission = _port.TryInteract(chest.GameObjectId, chest.DataId, DutyInteractableKind.Chest);
            if (submission.IsFailed)
            {
                _handledChests.Add(_chestId);
                _chestId = 0;
            }
            else if (submission.IsSucceeded) _chestSubmitted = true;
        }
        result = BuildResult(move, default, shouldAbort: false);
        return true;
    }
}
