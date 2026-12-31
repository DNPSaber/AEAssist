using System.Numerics;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

public sealed partial class DutyCycleLoopTests
{
    private sealed partial class Ports
    {
        public List<(ulong ObjectId, uint DataId, DutyInteractableKind Kind)> Interactions { get; } = [];
    }

    private static DutyFlowNode Arena() => new()
    {
        Id = "final", Kind = DutyFlowNodeKind.BossArena, Position = new(0, 1, 0), WaitForParty = false,
        ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new(0, 1, 0), Radius = 15 }
    };

    private static DutyFlowNode Pull() => new()
    {
        Id = "pull", Kind = DutyFlowNodeKind.PullAnchor, Position = new(-40, 1, 0)
    };

    private static DutyFlowActor Chest(ulong id, float x, float y = 1, bool usable = true,
        DutyFlowActorKind kind = DutyFlowActorKind.Chest) => new()
    {
        GameObjectId = id, DataId = 2000100u + (uint)id, Kind = kind,
        Position = new Vector3(x, y, 0), IsInteractable = usable
    };

    private void EnterChestDuty(Vector3 start, params DutyFlowNode[] nodes)
        => EnterChestDuty(start, 0, nodes);

    private void EnterChestDuty(Vector3 start, float exitDelay, params DutyFlowNode[] nodes)
    {
        _plan.SelectionMode = DutySelectionMode.AutoLevelCandidates;
        _plan.AutoLevelCandidates = [new("custom", 1040, 6, "loop")];
        _plan.ExitDutyDelaySec = exitDelay;
        _candidate.Nodes = [..nodes];
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(DutyCycleState.RunningDuty, ChestFrame(start, []).State);
        Assert.Equal(nodes[0].Id, _cycle.SelectedDocument!.Nodes[0].Id);
    }

    private DutyCycleStepResult ChestFrame(Vector3 player, DutyFlowActor[] actors, bool over = false, bool combat = false)
    {
        _now += 0.2f;
        var result = _cycle.Tick(new DutyCycleContext
        {
            PlayerLevel = 30,
            FlowContext = new DutyFlowContext
            {
                NowSec = _now, InDuty = true, IsDutyStarted = !over, IsDutyOver = over, InCombat = combat,
                TerritoryId = 1040, PlayerRole = DutyFlowRoleCategory.Tank,
                PlayerPosition = player, NearbyActors = actors
            }
        });
        Assert.True(result.State != DutyCycleState.Error, result.ErrorDetail);
        return result;
    }

    private DutyCycleStepResult ChestUntil(Vector3 player, DutyFlowActor[] actors, Func<DutyCycleStepResult, bool> done,
        bool over = false, float seconds = 5)
    {
        var deadline = _now + seconds;
        DutyCycleStepResult result;
        do
        {
            result = ChestFrame(player, actors, over);
            if (done(result)) return result;
        } while (_now < deadline);
        Assert.Fail($"Chest condition not met in {seconds}s: {result.State}, {result.FlowResult.NodeId}, {result.FlowResult.State}");
        return result;
    }

    [Fact]
    public void ChestsDefaultToEnabledForBothRegions()
    {
        Assert.True(_plan.OpenBossChests);
        Assert.True(_plan.OpenNonBossChests);
    }

    // 同一水平坐标在楼上时是普通宝箱，地面场地内才受首领宝箱开关控制。
    [Theory]
    [InlineData(1, true, false, true)]
    [InlineData(1, false, true, false)]
    [InlineData(21, true, false, false)]
    [InlineData(21, false, true, true)]
    public void ExplicitChestUsesArenaAndHeightBeforeMoving(float y, bool boss, bool ordinary, bool open)
    {
        _plan.OpenBossChests = boss;
        _plan.OpenNonBossChests = ordinary;
        var target = Chest(11, 8, y);
        // 从场外接近，避免“已进入首领房”的既有逻辑越过待测节点。
        var start = new Vector3(-17, y, 0);
        EnterChestDuty(start, new DutyFlowNode
        {
            Id = "chest", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Chest,
            DataId = target.DataId, Position = new(8, y, 0)
        }, Pull(), Arena());

        var move = ChestUntil(start, [target], step => step.MoveRequest.IsActive);
        Assert.Empty(_ports.Interactions);
        if (!open)
        {
            // 首次移动应直接奔下一拉怪点，而不是先走到宝箱再跳过。
            Assert.Equal("pull", move.FlowResult.NodeId);
            Assert.True(move.MoveRequest.TargetPosition.X < 0);
            var near = target.Position - Vector3.UnitX;
            var end = _now + 1;
            while (_now < end) ChestFrame(near, [target]);
            Assert.Empty(_ports.Interactions);
            return;
        }

        Assert.True(move.MoveRequest.TargetPosition.X > 0);
        ChestUntil(target.Position - Vector3.UnitX, [target], _ => _ports.Interactions.Count != 0);
        Assert.Equal((target.GameObjectId, target.DataId, DutyInteractableKind.Chest), Assert.Single(_ports.Interactions));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PullOnlyOpensNearbyInteractableChestsOutOfCombat(bool enabled)
    {
        _plan.OpenBossChests = !enabled;
        _plan.OpenNonBossChests = enabled;
        var player = new Vector3(0, 1, 0);
        EnterChestDuty(player, Pull());
        var target = Chest(21, 2);
        DutyFlowActor[] actors = [Chest(22, 1, usable: false), Chest(23, 0.5f, kind: DutyFlowActorKind.Interactable),
            Chest(24, 11), Chest(25, 0, y: 20), target];
        var end = _now + 1;
        while (_now < end) ChestFrame(player, actors, combat: true);
        Assert.Empty(_ports.Interactions);

        end = _now + 4;
        var otherActors = actors[..^1];
        var moved = false;
        while (_now < end)
        {
            var step = ChestFrame(player, _ports.Interactions.Count > 0 ? otherActors : actors);
            if (!step.MoveRequest.IsActive) continue;
            Assert.True(step.MoveRequest.TargetPosition.X < 0);
            moved = true;
        }
        Assert.True(moved);
        if (enabled)
            Assert.Equal((target.GameObjectId, target.DataId, DutyInteractableKind.Chest), Assert.Single(_ports.Interactions));
        else
            Assert.Empty(_ports.Interactions);
    }

    [Theory]
    [InlineData(DutyArenaShape.Rect)]
    [InlineData(DutyArenaShape.ConvexPolygon)]
    public void FinalChestUsesFullArenaAndRejectsOtherFloors(DutyArenaShape shape)
    {
        var boss = Arena();
        boss.ArenaBounds = shape == DutyArenaShape.Rect
            ? new DutyFlowArenaBounds
            {
                Shape = shape, Center = new(0, 1, 0), HalfWidth = 4, HalfDepth = 10, RotationRad = MathF.PI / 2
            }
            : new DutyFlowArenaBounds
            {
                Shape = shape, Center = new(0, 1, 0),
                Vertices = [new(-10, 1, -6), new(10, 1, -6), new(10, 1, 6), new(-10, 1, 6)]
            };
        var player = new Vector3(0, 1, 0);
        var edge = Chest(91, 9);
        EnterChestDuty(player, boss);
        var step = ChestUntil(player, [Chest(92, 1, 20), Chest(93, 11), edge], s => s.MoveRequest.IsActive, over: true);
        Assert.Equal(edge.Position, step.MoveRequest.TargetPosition);
        ChestUntil(edge.Position, [Chest(93, 11), edge], _ => _ports.Interactions.Count > 0, over: true);
        ChestUntil(edge.Position, [Chest(93, 11)], s => s.State == DutyCycleState.LeavingDuty, over: true);
        Assert.Equal(edge.GameObjectId, Assert.Single(_ports.Interactions).ObjectId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KnownRouteChestRequiresLiveMatchingObjectAndResumesAfterOpening(bool enabled)
    {
        var player = new Vector3(0, 1, 0);
        var expected = Chest(110, 19);
        _candidate.RouteChests = [new(19.5f, 1, 0)];
        _plan.OpenNonBossChests = enabled;
        EnterChestDuty(player, Pull());
        // 只有目标坐标、异层同名箱、已开箱、未登记的远处宝箱时均按原路线走。
        var unclaimed = Chest(111, 12);
        var untouched = ChestUntil(player, [unclaimed, Chest(112, 19, 10), Chest(113, 19, usable: false)],
            s => s.MoveRequest.IsActive);
        Assert.True(untouched.MoveRequest.TargetPosition.X < 0);
        var approach = ChestUntil(player, [expected], s => s.MoveRequest.IsActive);
        if (!enabled)
        {
            Assert.True(approach.MoveRequest.TargetPosition.X < 0);
            Assert.Empty(_ports.Interactions);
            return;
        }
        Assert.Equal(expected.Position, approach.MoveRequest.TargetPosition);
        ChestUntil(expected.Position, [expected], _ => _ports.Interactions.Count > 0);
        var resumed = ChestUntil(expected.Position, [], s => s.MoveRequest.IsActive);
        Assert.True(resumed.MoveRequest.TargetPosition.X < 0);
        Assert.Equal(expected.GameObjectId, Assert.Single(_ports.Interactions).ObjectId);
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(21, true)]
    public void CombatDuringChestApproachDoesNotConsumeProgressOrAttemptTimeout(int seconds, bool movedInCombat)
    {
        // T978 pull_8 接近宝箱时开战。短战斗不应触发无进展跳过，长战斗也不应耗尽交互时限。
        var player = new Vector3(31.31f, -199.73f, 369.94f);
        var chest = Chest(1399, 0) with { Position = new(18.45f, -200.49f, 353.6f) };
        var route = Pull();
        route.Position = new(26.148f, -199.906f, 360.237f);
        _candidate.RouteChests = [new(18.473f, -200.46f, 353.613f)];
        EnterChestDuty(player, route);
        Assert.Equal(chest.Position, ChestFrame(player, [chest]).MoveRequest.TargetPosition);
        for (var i = 0; i < seconds * 5; i++)
            ChestFrame(player, [chest], combat: true);
        Assert.Empty(_ports.Interactions);

        if (movedInCombat) player = new Vector3(21.52f, -199.97f, 358.59f);
        Assert.Equal(chest.Position, ChestFrame(player, [chest]).MoveRequest.TargetPosition);
        ChestUntil(chest.Position, [chest], _ => _ports.Interactions.Count > 0);
        Assert.Equal(chest.GameObjectId, Assert.Single(_ports.Interactions).ObjectId);
        var back = ChestUntil(chest.Position, [], s => s.MoveRequest.IsActive);
        Assert.Equal(route.Position.ToVector3(), back.MoveRequest.TargetPosition);
    }

    [Fact]
    public void UnreachableDetourDoesNotBlockTheRoute()
    {
        var player = new Vector3(0, 1, 0);
        _candidate.RouteChests = [new(24, 1, 0)];
        EnterChestDuty(player, Pull());
        var first = ChestFrame(player, [Chest(114, 24)]);
        Assert.True(first.MoveRequest.TargetPosition.X > 0);
        ChestUntil(player, [Chest(114, 24)], s => s.MoveRequest.IsActive && s.MoveRequest.TargetPosition.X < 0, seconds: 6);
        Assert.Empty(_ports.Interactions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PausingOrWatchingCutsceneDoesNotConsumeFinalChestTimeout(bool pause)
    {
        var player = new Vector3(0, 1, 0);
        var chest = Chest(116, 10);
        EnterChestDuty(player, Arena());
        ChestUntil(player, [chest], s => s.MoveRequest.IsActive, over: true);
        if (pause)
        {
            _cycle.Pause(_now);
            _now += 45;
            _cycle.Resume(new DutyFlowContext { NowSec = _now, InDuty = true, PlayerPosition = player });
        }
        else
        {
            _cycle.Tick(new DutyCycleContext
            {
                FlowContext = new DutyFlowContext { NowSec = _now, InDuty = true, IsDutyOver = true, IsCutscene = true }
            });
            _now += 45;
        }
        var resumed = ChestFrame(player, [chest], over: true);
        Assert.Equal(chest.Position, resumed.MoveRequest.TargetPosition);
        ChestUntil(chest.Position, [chest], _ => _ports.Interactions.Count > 0, over: true);
        Assert.Equal(chest.GameObjectId, Assert.Single(_ports.Interactions).ObjectId);
    }

    [Fact]
    public void UpcomingChestRemainsOwnedByItsRouteNode()
    {
        var player = new Vector3(0, 1, 0);
        var chest = Chest(26, 2);
        EnterChestDuty(player, Pull(), new DutyFlowNode
        {
            Id = "later", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Chest,
            Position = new(2, 1, 0), SearchRadiusYalms = 15
        });
        var step = ChestUntil(player, [chest], x => x.MoveRequest.IsActive);
        Assert.True(step.MoveRequest.TargetPosition.X < 0);
        Assert.Empty(_ports.Interactions);
    }

    [Fact]
    public void PostDutySpawnWindowStartsOnlyWhenPlayerCanInteract()
    {
        var player = new Vector3(0, 1, 0);
        EnterChestDuty(player, Arena());
        var end = _now + 4;
        while (_now < end)
            Assert.Equal(DutyCycleState.PostDutyLooting, ChestFrame(player, [], over: true, combat: true).State);
        Assert.Equal(DutyCycleState.PostDutyLooting, ChestFrame(player, [], over: true).State);
        ChestUntil(player, [Chest(27, 2)], _ => _ports.Interactions.Count > 0, over: true);
    }

    [Fact]
    public void ATransientMissingFrameDoesNotConfirmOpening()
    {
        var player = new Vector3(0, 1, 0);
        var chest = Chest(28, 1);
        EnterChestDuty(player, Arena());
        ChestUntil(player, [chest], _ => _ports.Interactions.Count == 1, over: true);
        ChestFrame(player, [], over: true);
        var retry = ChestUntil(player, [chest], _ => _ports.Interactions.Count == 2, over: true);
        Assert.Equal(DutyCycleState.PostDutyLooting, retry.State);
        ChestUntil(player, [], step => step.State == DutyCycleState.LeavingDuty, over: true);
    }

    [Fact]
    public void PostDutyApproachesTheFinalChestAndWaitsForConfirmation()
    {
        _plan.OpenNonBossChests = false;
        var player = new Vector3(-3, 1, 0);
        var target = Chest(31, 5);
        EnterChestDuty(player, Arena());
        var approach = ChestUntil(player, [target], step => step.MoveRequest.IsActive, over: true);
        Assert.Equal(DutyCycleState.PostDutyLooting, approach.State);
        Assert.True(approach.MoveRequest.TargetPosition.X > 0);
        Assert.Empty(_ports.Interactions);

        var near = target.Position - Vector3.UnitX;
        var submitted = ChestUntil(near, [target], _ => _ports.Interactions.Count > 0, over: true);
        Assert.Equal(DutyCycleState.PostDutyLooting, submitted.State);
        Assert.Equal((target.GameObjectId, target.DataId, DutyInteractableKind.Chest), Assert.Single(_ports.Interactions));
        // 端口接受请求后箱子仍可交互，不能提前退本。
        var end = _now + 0.6f;
        while (_now < end) Assert.Equal(DutyCycleState.PostDutyLooting, ChestFrame(near, [target], over: true).State);
        ChestUntil(near, [], step => step.State == DutyCycleState.LeavingDuty, over: true);
    }

    [Fact]
    public void DisablingBossChestsDoesNotDelayExitWithOrdinaryChestsEnabled()
    {
        _plan.OpenBossChests = false;
        _plan.OpenNonBossChests = true;
        var player = new Vector3(0, 1, 0);
        EnterChestDuty(player, Arena());
        ChestUntil(player, [Chest(41, 2)], step =>
        {
            Assert.False(step.MoveRequest.IsActive);
            return step.State == DutyCycleState.LeavingDuty;
        }, over: true, seconds: 1.5f);
        Assert.Empty(_ports.Interactions);
    }

    [Fact]
    public void UnresponsiveChestCannotBlockTheExitForever()
    {
        var player = new Vector3(0, 1, 0);
        EnterChestDuty(player, Arena());
        ChestUntil(player, [Chest(51, 2)], step => step.State == DutyCycleState.LeavingDuty, over: true, seconds: 35);
        Assert.NotEmpty(_ports.Interactions);
    }

    [Fact]
    public void DelayedBossChestMayReuseAnObjectIdInTheNextRun()
    {
        _plan.TargetRunCount = 2;
        var player = new Vector3(0, 1, 0);
        var chest = Chest(71, 2);
        EnterChestDuty(player, Arena());
        for (var run = 1; run <= 2; run++)
        {
            if (run > 1)
            {
                AdvanceTo(DutyCycleState.WaitingForMatch);
                Assert.Equal(DutyCycleState.RunningDuty, ChestFrame(player, []).State);
            }
            var spawn = _now + 1;
            while (_now < spawn)
                Assert.Equal(DutyCycleState.PostDutyLooting, ChestFrame(player, [], over: true).State);
            ChestUntil(player, [chest], _ => _ports.Interactions.Count >= run, over: true);
            Assert.Equal(chest.GameObjectId, _ports.Interactions[run - 1].ObjectId);
            ChestUntil(player, [], step => step.State == DutyCycleState.LeavingDuty, over: true);
            Tick();
            Assert.Equal(run, _cycle.CompletedRuns);
        }
        Assert.Equal(2, _ports.Interactions.Count);
    }

    [Fact]
    public void PostDutyHandlesConsecutiveChestObjectsWithTheSameDataId()
    {
        var player = new Vector3(0, 1, 0);
        var first = Chest(61, 1);
        var second = Chest(62, 2) with { DataId = first.DataId };
        EnterChestDuty(player, Arena());
        ChestUntil(player, [first, second], _ => _ports.Interactions.Count > 0, over: true);
        var firstId = Assert.Single(_ports.Interactions).ObjectId;
        var remaining = firstId == first.GameObjectId ? second : first;
        ChestUntil(player, [remaining], _ => _ports.Interactions.Count > 1, over: true);
        Assert.Equal(remaining.GameObjectId, _ports.Interactions[1].ObjectId);
        ChestUntil(player, [], step => step.State == DutyCycleState.LeavingDuty, over: true);
        Assert.Equal(2, _ports.Interactions.Count);
    }

    // 真实经历交战、脱战、尸体确认、推进转场。转场在负 X，宝箱在正 X，避免把赶路误判为开箱。
    private Vector3 DefeatFirstBossBeforeTransition(bool remoteChest = false)
    {
        var player = new Vector3(0, 1, 0);
        var first = Arena();
        first.Id = "first";
        first.PrimaryBossDataId = 9101;
        var last = Arena();
        last.Position = new(-60, 1, 0);
        last.ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = last.Position, Radius = 15 };
        EnterChestDuty(player, first, remoteChest ? new DutyFlowNode
        {
            Id = "gate", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Chest,
            Position = new(-97, 1, 0), DataId = 2000412
        } : new DutyFlowNode
        {
            Id = "gate", Kind = DutyFlowNodeKind.Transition, Position = new(-30, 1, 0),
            ExpectedDestination = last.Position
        }, last);
        var boss = new DutyFlowActor
        {
            Kind = DutyFlowActorKind.Enemy, IsBoss = true, IsHostile = true, InCombat = true,
            Position = player, DataId = first.PrimaryBossDataId, GameObjectId = 910101, HpRatio = 1
        };
        Assert.Equal(DutyFlowState.CombatHold, ChestFrame(player, [boss], combat: true).FlowResult.State);
        var corpse = boss with { InCombat = false, IsDead = true, IsHostile = false, HpRatio = 0 };
        ChestUntil(player, [corpse], step => step.FlowResult.NodeId == "gate", seconds: 7);
        return player;
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void RoomLootSurvivesRemoteChestNodeOrReload(bool remoteChest, bool reload)
    {
        // T938、T1331 的下一宝箱远在首领场地之外。
        var player = DefeatFirstBossBeforeTransition(remoteChest);
        if (reload)
        {
            _cycle.Pause(_now);
            _now += 45;
            Assert.True(_cycle.ResumeAtNode(_candidate, 1, new DutyFlowContext
            {
                NowSec = _now, InDuty = true, IsDutyStarted = true, PlayerPosition = player,
                TerritoryId = 1040, PlayerRole = DutyFlowRoleCategory.Tank
            }).IsValid);
        }
        Assert.False(ChestFrame(player, []).MoveRequest.IsActive);
        var chest = Chest(124, 11);
        Assert.Equal(chest.Position, ChestFrame(player, [chest]).MoveRequest.TargetPosition);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoadingScreenPreservesActiveChest(bool final)
    {
        var player = new Vector3(0, 1, 0);
        var chest = Chest(125, 7);
        EnterChestDuty(player, final ? Arena() : Pull());
        ChestUntil(player, [chest], step => step.MoveRequest.IsActive, over: final);
        _cycle.Tick(new DutyCycleContext
        {
            FlowContext = new DutyFlowContext { NowSec = _now, IsBetweenAreas = true, InDuty = false }
        });
        _now += 45;
        Assert.Equal(chest.Position, ChestFrame(player, [chest], over: final).MoveRequest.TargetPosition);
    }

    [Fact]
    public void MidBossWaitsForDelayedChestsAndOpensBothBeforeTransition()
    {
        _plan.OpenNonBossChests = false;
        var player = DefeatFirstBossBeforeTransition();
        var opened = Chest(81, 1, usable: false);
        var spawn = _now + 1;
        while (_now + 0.2f < spawn)
        {
            var waiting = ChestFrame(player, [opened]);
            Assert.False(waiting.MoveRequest.IsActive);
            Assert.Equal("gate", waiting.FlowResult.NodeId);
            Assert.Equal(1, waiting.FlowResult.NodeIndex);
        }
        Assert.Empty(_ports.Interactions);

        var first = Chest(82, 6);
        var second = Chest(83, 13);
        var approach = ChestUntil(player, [opened, second, first], step => step.MoveRequest.IsActive);
        Assert.Equal(first.Position, approach.MoveRequest.TargetPosition);
        ChestUntil(first.Position, [opened, second, first], _ => _ports.Interactions.Count > 0);
        Assert.Equal(first.GameObjectId, Assert.Single(_ports.Interactions).ObjectId);
        var used = first with { IsInteractable = false };
        var confirming = ChestFrame(first.Position, [used, second]);
        Assert.False(confirming.MoveRequest.IsActive);
        Assert.Equal("gate", confirming.FlowResult.NodeId);
        var next = ChestUntil(first.Position, [used, second], step => step.MoveRequest.IsActive);
        Assert.Equal(second.Position, next.MoveRequest.TargetPosition);
        ChestUntil(second.Position, [used, second], _ => _ports.Interactions.Count > 1);
        Assert.Equal(second.GameObjectId, _ports.Interactions[1].ObjectId);
        var gate = ChestUntil(second.Position, [used, second with { IsInteractable = false }],
            step => step.MoveRequest.IsActive);
        Assert.True(gate.MoveRequest.TargetPosition.X < 0);
        Assert.Equal(2, _ports.Interactions.Count);
    }

    [Fact]
    public void OrdinaryChestsAloneDoNotDelayTheTransitionOrOpenBossRewards()
    {
        _plan.OpenBossChests = false;
        _plan.OpenNonBossChests = true;
        var player = DefeatFirstBossBeforeTransition();
        var gate = ChestUntil(player, [Chest(84, 1)], step => step.MoveRequest.IsActive, seconds: 0.7f);
        Assert.True(gate.MoveRequest.TargetPosition.X < 0);
        Assert.Empty(_ports.Interactions);
    }

    [Fact]
    public void MissingOneMidBossChestSampleDoesNotReleaseTheTransition()
    {
        var player = DefeatFirstBossBeforeTransition();
        var chest = Chest(85, 1);
        ChestUntil(player, [chest], _ => _ports.Interactions.Count == 1);
        Assert.False(ChestFrame(player, []).MoveRequest.IsActive);
        ChestUntil(player, [chest], step =>
        {
            Assert.False(step.MoveRequest.IsActive);
            return _ports.Interactions.Count == 2;
        });
        Assert.All(_ports.Interactions, attempt => Assert.Equal(chest.GameObjectId, attempt.ObjectId));
        var gate = ChestUntil(player, [], step => step.MoveRequest.IsActive);
        Assert.True(gate.MoveRequest.TargetPosition.X < 0);
    }

    [Fact]
    public void LateFinalChestDuringExitDelayStillRequiresApproachAndConfirmation()
    {
        var player = new Vector3(0, 1, 0);
        var chest = Chest(86, 8);
        EnterChestDuty(player, 6, Arena());
        ChestUntil(player, [], step => step.State == DutyCycleState.WaitingExitDelay, over: true);
        var originalExit = _now + _plan.ExitDutyDelaySec;
        while (_now < originalExit - 2)
            Assert.NotEqual(DutyCycleState.LeavingDuty, ChestFrame(player, [], over: true).State);

        var approach = ChestUntil(player, [chest], step => step.MoveRequest.IsActive, over: true);
        Assert.Equal(chest.Position, approach.MoveRequest.TargetPosition);
        ChestUntil(chest.Position, [chest], _ => _ports.Interactions.Count > 0, over: true);
        Assert.Equal(chest.GameObjectId, Assert.Single(_ports.Interactions).ObjectId);
        // 原退本倒计时到期时箱子仍在，不能跳过确认。
        while (_now < originalExit + 0.4f)
            Assert.NotEqual(DutyCycleState.LeavingDuty, ChestFrame(chest.Position, [chest], over: true).State);
        ChestUntil(chest.Position, [], step => step.State == DutyCycleState.LeavingDuty, over: true, seconds: 10);
    }
}
