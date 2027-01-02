using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #420 末日树海万相森国（d03vanaspati）路线合法性与开局/原缺陷点位推进回归测试。
/// </summary>
public sealed class DutyFlowVanaspatiRegressionTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private static DutyFlowDocument LoadVanaspatiFlow()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? flowPath = null;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d03vanaspati", "flow.json");
            if (File.Exists(candidate))
            {
                flowPath = candidate;
                break;
            }
            dir = dir.Parent;
        }

        Assert.NotNull(flowPath);
        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath!), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        return doc!;
    }

    private static DutyFlowContext MakeContext(float nowSec, Vector3 pos) => new()
    {
        NowSec = nowSec,
        TerritoryId = 970u,
        InDuty = true,
        IsDutyStarted = true,
        PlayerRole = DutyFlowRoleCategory.Caster,
        PlayerPosition = pos
    };

    [Fact]
    public void Issue420_VanaspatiFlowHasNoBogusTransitionsAndValidatesCleanly()
    {
        var doc = LoadVanaspatiFlow();
        var validation = DutyFlowValidator.Validate(doc);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        Assert.Empty(validation.Issues);

        Assert.Equal(DutyFlowNodeKind.PullAnchor, doc.Nodes[0].Kind);
        Assert.DoesNotContain(
            doc.Nodes,
            n => n.Kind == DutyFlowNodeKind.Transition
                && (string.Equals(n.Label, "auto_transition", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n.Label, "cutscene_transition", StringComparison.OrdinalIgnoreCase)));

        var transitions = doc.Nodes
            .Select((node, index) => (node, index))
            .Where(pair => pair.node.Kind == DutyFlowNodeKind.Transition)
            .ToArray();
        var only = Assert.Single(transitions);
        Assert.Equal("trans_automove_6", only.node.Id);

        var boss2Index = doc.Nodes.FindIndex(n => n.Id == "boss_2_d032wrecker");
        var boss3Index = doc.Nodes.FindIndex(n => n.Id == "boss_3_d033svarbhanu");
        Assert.InRange(only.index, boss2Index + 1, boss3Index - 1);

        Assert.NotNull(only.node.ExpectedDestination);
        var dest = only.node.ExpectedDestination!.Value;
        Assert.InRange(dest.X, 270f, 290f);
        Assert.InRange(dest.Y, 31f, 42f);
        Assert.InRange(dest.Z, 145f, 190f);
    }

    [Fact]
    public void Issue420_VanaspatiOpeningAndOldTrans1PositionAdvanceWithoutStalling()
    {
        var doc = LoadVanaspatiFlow();
        var engine = new DutyFlowEngine(new StubFlowPort());
        var entryPos = new Vector3(-187.74f, 1.45f, 383.88f);

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, entryPos, nowSec: 0f).IsValid);

        var entryCtx = MakeContext(0.5f, entryPos);
        var firstStep = engine.Tick(in entryCtx);
        Assert.Equal(DutyFlowState.RunningNode, firstStep.State);
        Assert.True(firstStep.MoveRequest.IsActive);
        var expectedWp = doc.Nodes[0].Waypoints[0].ToVector3();
        Assert.Equal(expectedWp, firstStep.MoveRequest.TargetPosition);

        var pull2Index = doc.Nodes.FindIndex(n => n.Id == "pull_2");
        var pull3Index = doc.Nodes.FindIndex(n => n.Id == "pull_3");
        Assert.True(pull2Index >= 0 && pull3Index == pull2Index + 1);

        var oldTrans1Pos = new Vector3(-205.43f, 15.481f, 271.22f);
        var pull2Wp0 = doc.Nodes[pull2Index].Waypoints[0].ToVector3();
        Assert.True(engine.JumpToNode(pull2Index, pull2Wp0, nowSec: 1f));

        // 模拟玩家依次经过 pull_2 前置路点并到达原 trans_1 缺陷坐标（oldTrans1Pos）。
        var wpCtx = MakeContext(1.5f, pull2Wp0);
        var wpStep = engine.Tick(in wpCtx);
        Assert.Equal(DutyFlowState.RunningNode, wpStep.State);
        Assert.True(wpStep.MoveRequest.IsActive);
        Assert.Equal(oldTrans1Pos, wpStep.MoveRequest.TargetPosition);

        DutyFlowStepResult lastStep = default;
        var advanced = false;
        for (var i = 0; i < 40; i++)
        {
            var t = 2.0f + i * 0.5f;
            var ctx = MakeContext(t, oldTrans1Pos);
            lastStep = engine.Tick(in ctx);
            Assert.NotEqual(DutyFlowState.WaitingTransition, lastStep.State);
            Assert.NotEqual(DutyFlowState.Failed, lastStep.State);
            if (engine.CurrentNodeIndex == pull3Index)
            {
                advanced = true;
                break;
            }
        }

        Assert.True(advanced, $"Expected pull_2 to advance to pull_3 without stalling; actual index={engine.CurrentNodeIndex}, state={lastStep.State}.");
        Assert.True(lastStep.MoveRequest.IsActive);
        Assert.Equal(doc.Nodes[pull3Index].Waypoints[0].ToVector3(), lastStep.MoveRequest.TargetPosition);
    }

    private static DutyFlowActor NpcMember(ulong id, Vector3 pos, DutyFlowRoleCategory role) => new()
    {
        GameObjectId = id,
        Kind = DutyFlowActorKind.PartyMember,
        Role = role,
        IsNpcBuddy = true,
        Position = pos,
        HpRatio = 1f,
        MpRatio = 1f
    };

    private static DutyFlowContext MakeSetPosContext(
        float nowSec,
        Vector3 pos,
        DutyFlowRoleCategory role = DutyFlowRoleCategory.Tank,
        DutyFlowActor[]? party = null,
        DutyFlowActor[]? nearby = null) => new()
    {
        NowSec = nowSec,
        TerritoryId = 970u,
        InDuty = true,
        IsDutyStarted = true,
        PlayerRole = role,
        PlayerGameObjectId = 268799721UL,
        PlayerPosition = pos,
        EnableSetPosPullNpc = true,
        PartyActors = party ?? [],
        NearbyActors = nearby ?? []
    };

    [Fact]
    public void Issue510_InteractableFarJumpPullsLaggingNpcBuddiesInSetPosMode()
    {
        var startPos = new Vector3(-330.68f, 41f, -146.37f);
        var chest4Pos = new Vector3(-340.88f, 41.57f, -196.51f);
        var nearChestPos = new Vector3(-320f, 41f, -156f);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 970u,
            DutyKey = "d03vanaspati_interactable_pull",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "chest_4",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Chest,
                    DataId = 0u,
                    Position = DutyFlowVector3.FromVector3(chest4Pos),
                    Optional = true,
                    SearchRadiusYalms = 15f,
                    MaxInteractDistanceYalms = 3.5f,
                    InteractTimeoutSec = 10f
                },
                new DutyFlowNode
                {
                    Id = "near_chest",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Chest,
                    DataId = 0u,
                    Position = DutyFlowVector3.FromVector3(nearChestPos),
                    Optional = true,
                    SearchRadiusYalms = 15f,
                    MaxInteractDistanceYalms = 3.5f,
                    InteractTimeoutSec = 10f
                }
            ]
        };

        // 1. 远距跨障宝箱（相距 51.2y > 30y）：先高空悬停拉带亲信 NPC，集齐后再落回宝箱点位。
        var engineFar = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineFar.Start(doc, DutyFlowRoleCategory.Tank, startPos, nowSec: 0f).IsValid);
        var laggingNpc = new[] { NpcMember(2UL, startPos, DutyFlowRoleCategory.Healer) };
        var expectedHover = new Vector3(chest4Pos.X, chest4Pos.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, chest4Pos.Z);

        var rHover = engineFar.Tick(MakeSetPosContext(0.1f, startPos, party: laggingNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rHover.State);
        Assert.True(rHover.MoveRequest.IsActive);
        Assert.Equal(expectedHover, rHover.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.HoldPosition, rHover.MoveRequest.TravelMode);

        var gatheredNpc = new[] { NpcMember(2UL, expectedHover + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Healer) };
        var rLand = engineFar.Tick(MakeSetPosContext(1.0f, expectedHover, party: gatheredNpc));
        Assert.Equal(DutyFlowState.RunningNode, rLand.State);
        Assert.True(rLand.MoveRequest.IsActive);
        Assert.Equal(chest4Pos, rLand.MoveRequest.TargetPosition);
        Assert.NotEqual(DutyFlowTravelMode.HoldPosition, rLand.MoveRequest.TravelMode);

        // 2. 近距离无敌对宝箱（< 30y）：不触发多余升空，直接移动向宝箱。
        var engineNear = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineNear.Start(doc, DutyFlowRoleCategory.Tank, startPos, nowSec: 0f).IsValid);
        Assert.True(engineNear.JumpToNode(1, startPos, nowSec: 0f));
        var rNear = engineNear.Tick(MakeSetPosContext(0.1f, startPos, party: laggingNpc));
        Assert.Equal(DutyFlowState.RunningNode, rNear.State);
        Assert.True(rNear.MoveRequest.IsActive);
        Assert.Equal(nearChestPos, rNear.MoveRequest.TargetPosition);
        Assert.NotEqual(DutyFlowTravelMode.HoldPosition, rNear.MoveRequest.TravelMode);
    }

    [Fact]
    public void Issue510_BossArenaTraversesWaypointsWithSettleBeforeEnteringArena()
    {
        var doc = LoadVanaspatiFlow();
        var boss2Index = doc.Nodes.FindIndex(n => n.Id == "boss_2_d032wrecker");
        Assert.True(boss2Index >= 0);
        var boss2 = doc.Nodes[boss2Index];
        var wp0 = boss2.Waypoints[0].ToVector3();
        var bossPos = boss2.Position.ToVector3();
        var chest5Pos = new Vector3(-309.54f, 41.28f, -265.19f);

        var engine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Tank, chest5Pos, nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(boss2Index, chest5Pos, nowSec: 0f));

        // 亲信 NPC 在身边但距 wp0 达 42y（> 30y 过渡阈值）：先悬停拉到门前路点 wp0，而不是直接飞进 Boss 场地。
        var npcAtChest5 = new[] { NpcMember(2UL, chest5Pos + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Healer) };
        var wp0Hover = new Vector3(wp0.X, wp0.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, wp0.Z);

        var rHoverWp0 = engine.Tick(MakeSetPosContext(0.1f, chest5Pos, party: npcAtChest5));
        Assert.Equal(DutyFlowState.WaitingTransition, rHoverWp0.State);
        Assert.Equal(wp0Hover, rHoverWp0.MoveRequest.TargetPosition);

        var npcAtWp0Hover = new[] { NpcMember(2UL, wp0Hover + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Healer) };
        var rMoveWp0 = engine.Tick(MakeSetPosContext(1.0f, wp0Hover, party: npcAtWp0Hover));
        Assert.Equal(DutyFlowState.RunningNode, rMoveWp0.State);
        Assert.Equal(wp0, rMoveWp0.MoveRequest.TargetPosition);

        // 抵达 wp0 后须保留地面同步停留窗（SetPosPullNpcWaypointSettleSec = 0.45s）。
        var npcAtWp0 = new[] { NpcMember(2UL, wp0 + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Healer) };
        var rSettle = engine.Tick(MakeSetPosContext(1.5f, wp0, party: npcAtWp0));
        Assert.Equal(DutyFlowState.RunningNode, rSettle.State);
        Assert.False(rSettle.MoveRequest.IsActive);

        // 停留窗结束后推进到终锚点阶段：由于 waypointIndex 递增为 node.Waypoints.Count (1)，不会与路点 0 的完成标记冲突，仍可再次拉取 NPC。
        var bossHover = new Vector3(bossPos.X, bossPos.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, bossPos.Z);
        var rAfterSettle = engine.Tick(MakeSetPosContext(2.1f, wp0, party: npcAtWp0));
        Assert.Equal(DutyFlowState.WaitingTransition, rAfterSettle.State);
        Assert.Equal(bossHover, rAfterSettle.MoveRequest.TargetPosition);

        var npcAtBossHover = new[] { NpcMember(2UL, bossHover + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Healer) };
        var rMoveBoss = engine.Tick(MakeSetPosContext(3.0f, bossHover, party: npcAtBossHover));
        Assert.Equal(DutyFlowState.RunningNode, rMoveBoss.State);
        Assert.Equal(bossPos, rMoveBoss.MoveRequest.TargetPosition);
    }

    [Fact]
    public void Issue510_VanaspatiFlowCoversAllMidAndLateTrashPacks()
    {
        var doc = LoadVanaspatiFlow();
        var validation = DutyFlowValidator.Validate(doc);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        Assert.Empty(validation.Issues);

        var pull7 = Assert.Single(doc.Nodes, n => n.Id == "pull_7");
        AssertDistWithin(pull7, new Vector3(-372.1f, 37.7f, -36.4f));
        AssertDistWithin(pull7, new Vector3(-371.3f, 36.9f, -32.6f));

        var pull8Idx = doc.Nodes.FindIndex(n => n.Id == "pull_8");
        var pull8GateIdx = doc.Nodes.FindIndex(n => n.Id == "pull_8_gate");
        var chest5Idx = doc.Nodes.FindIndex(n => n.Id == "chest_5");
        Assert.True(pull8Idx >= 0 && pull8GateIdx == pull8Idx + 1 && chest5Idx == pull8GateIdx + 1);
        AssertDistWithin(doc.Nodes[pull8GateIdx], new Vector3(-297.1f, 41.0f, -262.8f));

        var pull12 = Assert.Single(doc.Nodes, n => n.Id == "pull_12");
        AssertDistWithin(pull12, new Vector3(309.6f, 54.8f, -81.9f));
        AssertDistWithin(pull12, new Vector3(299.5f, 54.8f, -93.5f));
    }

    private static void AssertDistWithin(DutyFlowNode node, Vector3 target)
    {
        var dx = node.Position.X - target.X;
        var dz = node.Position.Z - target.Z;
        var horizDist = MathF.Sqrt((dx * dx) + (dz * dz));
        Assert.True(horizDist <= node.ClearRadiusYalms,
            $"Node '{node.Id}' clearRadius={node.ClearRadiusYalms} does not cover {target} (horizDist={horizDist:F2}y).");
    }
}
