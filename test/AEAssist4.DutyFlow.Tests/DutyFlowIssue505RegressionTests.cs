using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #505 多玛王城死亡复活重锚回归测试：
/// 覆盖直接传送/手动高空等待流程（有无检查点）、无跨楼层门控连续斜坡步行副本，
/// 以及真正跨楼层断层保持 <see cref="DutyFlowFailureReason.TransitionTimeout"/> 安全失败。
/// </summary>
public sealed class DutyFlowIssue505RegressionTests
{
    private sealed class StubPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities =>
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn | DutyFlowCapabilities.DirectTeleport;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) =>
            DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
    }

    private static DutyFlowContext MakeContext(
        float nowSec,
        Vector3 playerPos,
        bool isDead = false,
        bool inCombat = false,
        DutyFlowActor[]? party = null,
        DutyFlowActor[]? nearby = null) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1144u,
        InDuty = true,
        IsDutyStarted = true,
        InCombat = inCombat,
        IsDead = isDead,
        PlayerRole = DutyFlowRoleCategory.Healer,
        PlayerGameObjectId = 269439331UL,
        PlayerPosition = playerPos,
        PartyActors = party ?? [],
        NearbyActors = nearby ?? []
    };

    [Fact]
    public void Issue505_ManualSkyWaitOrDirectTeleport_RespawnAtEntranceReanchorsToStartNode()
    {
        var port = new StubPort();
        var engine = new DutyFlowEngine(port);
        var entrancePos = new Vector3(330.8f, 16.75f, 183.8f);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1144u,
            DutyKey = "d04doma_castle_manual_sky",
            RequiresDirectTeleport = true,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "wait_npc_1",
                    Kind = DutyFlowNodeKind.Wait,
                    Position = new DutyFlowVector3(289.8f, 84.5f, 82.4f),
                    WaitCondition = DutyFlowWaitCondition.PartyGathered,
                    WaitTimeoutSec = 5f,
                    ContinueOnTimeout = true,
                    HoldPositionDuringWait = true
                },
                new DutyFlowNode
                {
                    Id = "pull_4",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(289.8f, 24.5f, 82.4f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "wait_npc_5",
                    Kind = DutyFlowNodeKind.Wait,
                    Position = new DutyFlowVector3(255.1f, 92.0f, -12.0f),
                    WaitCondition = DutyFlowWaitCondition.PartyGathered,
                    WaitTimeoutSec = 5f,
                    ContinueOnTimeout = true,
                    HoldPositionDuringWait = true
                },
                new DutyFlowNode
                {
                    Id = "pull_9",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(255.1f, 32.75f, -12.0f),
                    ToleranceYalms = 2.5f
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Healer, new Vector3(289.8f, 84.5f, 82.4f), nowSec: 0f).IsValid);
        Assert.True(engine.IsSetPosPullNpcBypassedByDocument);

        // 推进完整条路径：[0] wait_npc_1 -> [1] pull_4 -> [2] wait_npc_5 -> [3] pull_9。
        engine.Tick(MakeContext(0.1f, new Vector3(289.8f, 84.5f, 82.4f)));
        engine.Tick(MakeContext(5.5f, new Vector3(289.8f, 84.5f, 82.4f)));
        Assert.Equal("pull_4", engine.CurrentNodeId);

        engine.Tick(MakeContext(6.0f, new Vector3(289.8f, 24.5f, 82.4f)));
        engine.Tick(MakeContext(6.5f, new Vector3(289.8f, 24.5f, 82.4f)));
        engine.Tick(MakeContext(8.0f, new Vector3(289.8f, 24.5f, 82.4f)));
        Assert.Equal("wait_npc_5", engine.CurrentNodeId);

        engine.Tick(MakeContext(8.5f, new Vector3(255.1f, 92.0f, -12.0f)));
        engine.Tick(MakeContext(14.0f, new Vector3(255.1f, 92.0f, -12.0f)));
        Assert.Equal("pull_9", engine.CurrentNodeId);

        // 在第 2 波 pull_9 (Y=32.75) 阵亡，并在入口 (330.8, 16.75, 183.8) 复活。
        engine.Tick(MakeContext(15.0f, new Vector3(250.2f, 32.75f, -11.9f), isDead: true));
        var revived = engine.Tick(MakeContext(20.0f, entrancePos, isDead: false));

        Assert.NotEqual(DutyFlowState.Failed, engine.State);
        Assert.Equal(DutyFlowFailureReason.None, engine.FailureReason);
        Assert.Equal(DutyFlowState.RunningNode, revived.State);
        Assert.Equal(0, revived.NodeIndex);
        Assert.Equal("wait_npc_1", revived.NodeId);
    }

    [Fact]
    public void Issue505_DirectTeleportWithCheckpoint_RespawnWithoutSameFloorNodeReanchorsAfterCheckpoint()
    {
        var port = new StubPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1144u,
            DutyKey = "d04doma_castle_direct_tp",
            RequiresDirectTeleport = true,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_1",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(289.8f, 24.5f, 82.4f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "boss_1",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(141f, 40.575f, 21.3f),
                    ToleranceYalms = 2.5f,
                    IsCheckpoint = true
                },
                new DutyFlowNode
                {
                    Id = "pull_after_boss1",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(100f, 45.0f, 30.0f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "pull_death_node",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(50f, 50.0f, 40.0f),
                    ToleranceYalms = 2.5f
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Healer, new Vector3(289.8f, 24.5f, 82.4f), nowSec: 0f).IsValid);
        engine.Tick(MakeContext(0.1f, new Vector3(289.8f, 24.5f, 82.4f)));
        Assert.Equal("boss_1", engine.CurrentNodeId);

        engine.Tick(MakeContext(1.0f, new Vector3(141f, 40.575f, 21.3f)));
        Assert.Equal(1, engine.LastReachedCheckpointNodeIndex);
        Assert.Equal("pull_after_boss1", engine.CurrentNodeId);

        engine.Tick(MakeContext(2.0f, new Vector3(100f, 45.0f, 30.0f)));
        Assert.Equal("pull_death_node", engine.CurrentNodeId);

        // 复活在入口 (Y=16.75)，与所有已走节点高差均 > 5y 且无捷径：应重锚到 checkpoint+1 (pull_after_boss1)。
        engine.Tick(MakeContext(3.0f, new Vector3(50f, 50.0f, 40.0f), isDead: true));
        var revived = engine.Tick(MakeContext(8.0f, new Vector3(330.8f, 16.75f, 183.8f), isDead: false));

        Assert.NotEqual(DutyFlowState.Failed, engine.State);
        Assert.Equal(DutyFlowState.RunningNode, revived.State);
        Assert.Equal(2, revived.NodeIndex);
        Assert.Equal("pull_after_boss1", revived.NodeId);
    }

    [Fact]
    public void Issue505_ContinuousRampWalkFlow_RespawnReanchorsWithinCrossFloorDelta()
    {
        var port = new StubPort();
        var engine = new DutyFlowEngine(port);
        var entrancePos = new Vector3(330.8f, 16.75f, 183.8f);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1144u,
            DutyKey = "d04doma_castle_ramp",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_1",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(289.8f, 24.5f, 82.4f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "pull_2",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(255.1f, 32.0f, -12.0f),
                    ToleranceYalms = 2.5f
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Healer, new Vector3(289.8f, 24.5f, 82.4f), nowSec: 0f).IsValid);
        engine.Tick(MakeContext(0.1f, new Vector3(289.8f, 24.5f, 82.4f)));
        Assert.Equal("pull_2", engine.CurrentNodeId);

        // pull_1 (24.5) 距入口 (16.75) 高差为 7.75y（> 5y 但 <= 15y），且无跨楼层门控。
        engine.Tick(MakeContext(1.0f, new Vector3(255.1f, 32.0f, -12.0f), isDead: true));
        var revived = engine.Tick(MakeContext(5.0f, entrancePos, isDead: false));

        Assert.NotEqual(DutyFlowState.Failed, engine.State);
        Assert.Equal(DutyFlowState.RunningNode, revived.State);
        Assert.Equal(0, revived.NodeIndex);
        Assert.Equal("pull_1", revived.NodeId);
    }

    [Fact]
    public void Issue505_TrueCrossFloorDisconnectedWalkFlow_StillFailsWithTransitionTimeout()
    {
        var port = new StubPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1144u,
            DutyKey = "disconnected_floors",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "floor1_pull",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(0f, 100f, 0f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "floor_warp",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = new DutyFlowVector3(20f, 100f, 0f),
                    ExpectedDestination = new DutyFlowVector3(0f, 0f, 0f),
                    ToleranceYalms = 2.5f
                },
                new DutyFlowNode
                {
                    Id = "floor2_pull",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(10f, 0f, 0f),
                    ToleranceYalms = 2.5f
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 100f, 0f), nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(2, new Vector3(10f, 0f, 0f), nowSec: 0f));

        // 复活在完全断层且无捷径的高度 Y=50（距 Y=0 与 Y=100 均 > 15y）。
        engine.Tick(MakeContext(1.0f, new Vector3(10f, 0f, 0f), isDead: true));
        var revived = engine.Tick(MakeContext(5.0f, new Vector3(0f, 50f, 0f), isDead: false));

        Assert.Equal(DutyFlowState.Failed, revived.State);
        Assert.Equal(DutyFlowFailureReason.TransitionTimeout, engine.FailureReason);
    }
}
