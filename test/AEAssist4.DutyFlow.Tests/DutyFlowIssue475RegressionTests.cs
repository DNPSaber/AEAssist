using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #475 神圣禁地深空天坑（<c>d03skydeep_cenote</c>）悬崖跌落后跨楼层转场衔接、
/// 不可达可选宝箱跳过以及真垂直升降梯严格保护回归测试。
/// </summary>
public sealed class DutyFlowIssue475RegressionTests
{
    private sealed class RecordingPort : IDutyFlowPort
    {
        public List<(int Index, string NodeId, DutyFlowNodeKind Kind, string Reason)> SkippedNodes { get; } = [];

        public DutyFlowCapabilities Capabilities =>
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) =>
            DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }

        public void OnNodeSkipped(int nodeIndex, string nodeId, DutyFlowNodeKind kind, string reason) =>
            SkippedNodes.Add((nodeIndex, nodeId, kind, reason));
    }

    private static DutyFlowDocument LoadSkydeepCenoteFlow()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d03skydeep_cenote", "flow.json");
            if (File.Exists(candidate))
            {
                var doc = JsonSerializer.Deserialize(File.ReadAllText(candidate), DutyFlowJsonContext.Default.DutyFlowDocument);
                Assert.NotNull(doc);
                return doc!;
            }
            dir = dir.Parent;
        }
        throw new FileNotFoundException("Official flow.json not found for duty 'd03skydeep_cenote'.");
    }

    private static DutyFlowContext MakeContext(
        float nowSec,
        Vector3 playerPos,
        bool isPlayerBusy = false,
        bool enableSetPosPullNpc = false,
        MacroNavigationBlockKind macroBlockKind = MacroNavigationBlockKind.None,
        int macroNavConsecutiveFailures = 0) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1194u,
        InDuty = true,
        IsDutyStarted = true,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerGameObjectId = 268541932UL,
        PlayerPosition = playerPos,
        IsPlayerBusy = isPlayerBusy,
        EnableSetPosPullNpc = enableSetPosPullNpc,
        MacroBlockKind = macroBlockKind,
        MacroNavConsecutiveFailures = macroNavConsecutiveFailures
    };

    [Fact]
    public void Issue475_Wp7CliffApproach_AfterFallAdvancesThroughNonLiftTrans7ToPull8()
    {
        var doc = LoadSkydeepCenoteFlow();
        var port = new RecordingPort();
        var engine = new DutyFlowEngine(port);
        var wp7Index = doc.Nodes.FindIndex(n => n.Id == "wp_7_cliff_approach");
        Assert.True(wp7Index >= 0);

        var fallenPos = new Vector3(-220.4f, -200.0f, -132.3f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, fallenPos, nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(wp7Index, fallenPos, nowSec: 0f));

        // 连续推进两次，确保跨越非升降梯 trans_7 后正常进入楼下 pull_8。
        engine.Tick(MakeContext(0.1f, fallenPos));
        Assert.NotEqual("wp_7_cliff_approach", engine.CurrentNodeId);
        engine.Tick(MakeContext(0.2f, fallenPos));
        engine.Tick(MakeContext(0.3f, fallenPos));
        Assert.Equal("pull_8", engine.CurrentNodeId);
    }

    [Fact]
    public void Issue475_Chest6_AfterFallSkipsAndAdvancesToLowerFloor()
    {
        var doc = LoadSkydeepCenoteFlow();
        var port = new RecordingPort();
        var engine = new DutyFlowEngine(port);
        var chest6Index = doc.Nodes.FindIndex(n => n.Id == "chest_6");
        Assert.True(chest6Index >= 0);

        var fallenPos = new Vector3(-214.7f, -210.0f, -75.4f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, fallenPos, nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(chest6Index, fallenPos, nowSec: 0f));

        engine.Tick(MakeContext(0.1f, fallenPos));
        Assert.Contains(port.SkippedNodes, s => s.NodeId == "chest_6");
        Assert.NotEqual("chest_6", engine.CurrentNodeId);

        engine.Tick(MakeContext(0.2f, fallenPos));
        engine.Tick(MakeContext(0.3f, fallenPos));
        Assert.NotEqual("wp_7_cliff_approach", engine.CurrentNodeId);
    }

    [Fact]
    public void Issue475_Chest6_SameFloorDoesNotSkip()
    {
        var doc = LoadSkydeepCenoteFlow();
        var port = new RecordingPort();
        var engine = new DutyFlowEngine(port);
        var chest6Index = doc.Nodes.FindIndex(n => n.Id == "chest_6");
        Assert.True(chest6Index >= 0);

        var sameFloorPos = new Vector3(-105.0f, -52.0f, -160.0f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, sameFloorPos, nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(chest6Index, sameFloorPos, nowSec: 0f));

        engine.Tick(MakeContext(0.1f, sameFloorPos));
        Assert.Empty(port.SkippedNodes);
        Assert.Equal("chest_6", engine.CurrentNodeId);
    }

    [Fact]
    public void Issue475_OptionalChest_UnreachableAcrossFloorsAfterNavexFailuresSkips()
    {
        var doc = new DutyFlowDocument
        {
            DutyKey = "test_navex_skip",
            TerritoryId = 1194u,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "upper_chest",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Chest,
                    Position = new DutyFlowVector3(-105f, -52f, -169f),
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f,
                    InteractTimeoutSec = 15f
                },
                new DutyFlowNode
                {
                    Id = "complete",
                    Kind = DutyFlowNodeKind.Wait,
                    Position = new DutyFlowVector3(-105f, -52f, -175f),
                    WaitCondition = DutyFlowWaitCondition.None,
                    WaitTimeoutSec = 10f
                }
            ]
        };

        var port = new RecordingPort();
        var engine = new DutyFlowEngine(port);
        var lowerPos = new Vector3(-214.7f, -210.0f, -75.4f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, lowerPos, nowSec: 0f).IsValid);

        // 未达 3 次 Navex 失败时不跳过。
        engine.Tick(MakeContext(0.1f, lowerPos, enableSetPosPullNpc: false, macroBlockKind: MacroNavigationBlockKind.NavexFailed, macroNavConsecutiveFailures: 2));
        Assert.Equal("upper_chest", engine.CurrentNodeId);
        Assert.Empty(port.SkippedNodes);

        // 达到 3 次跨楼层 Navex 失败且关闭 SetPosPullNpc 时跳过。
        engine.Tick(MakeContext(0.2f, lowerPos, enableSetPosPullNpc: false, macroBlockKind: MacroNavigationBlockKind.NavexFailed, macroNavConsecutiveFailures: 3));
        Assert.Contains(port.SkippedNodes, s => s.NodeId == "upper_chest");
        Assert.Equal("complete", engine.CurrentNodeId);
    }

    [Theory]
    [InlineData(DutyFlowNodeKind.Interactable, DutyInteractableKind.Lift, 2001234u)]
    [InlineData(DutyFlowNodeKind.Interactable, DutyInteractableKind.Portal, 2001235u)]
    [InlineData(DutyFlowNodeKind.Transition, DutyInteractableKind.Generic, 2001236u)]
    public void Issue475_TrueVerticalLiftTransition_RetainsStrictProtection(
        DutyFlowNodeKind transKind,
        DutyInteractableKind interactKind,
        uint dataId)
    {
        var doc = new DutyFlowDocument
        {
            DutyKey = "test_vertical_lift",
            TerritoryId = 1194u,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "before_lift",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(10f, 0f, 0f),
                    ClearRadiusYalms = 10f
                },
                new DutyFlowNode
                {
                    Id = "vertical_lift",
                    Kind = transKind,
                    InteractableKind = interactKind,
                    DataId = dataId,
                    Position = new DutyFlowVector3(0f, 0f, 0f),
                    ExpectedDestination = new DutyFlowVector3(0f, -50f, 1f),
                    TransitionMinDisplacementYalms = 12f
                },
                new DutyFlowNode
                {
                    Id = "after_lift",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(0f, -50f, 20f),
                    ClearRadiusYalms = 10f
                }
            ]
        };

        var port = new RecordingPort();
        var engine = new DutyFlowEngine(port);
        var midRidePos = new Vector3(0f, -45f, 0.5f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, midRidePos, nowSec: 0f).IsValid);

        // 真垂直升降梯即使玩家已处于下方坐标，也不得从 before_lift 提前跳过。
        engine.Tick(MakeContext(0.1f, midRidePos, isPlayerBusy: true));
        Assert.Equal("before_lift", engine.CurrentNodeId);
        engine.Tick(MakeContext(0.2f, midRidePos, isPlayerBusy: false));
        Assert.Equal("before_lift", engine.CurrentNodeId);
    }
}
