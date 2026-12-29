using System.Numerics;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using Xunit;
using NativeTreasure = FFXIVClientStructs.FFXIV.Client.Game.Object.Treasure;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>
/// Issue #346 魂魄工厂（d05origenics, T1208）回归测试：
/// 覆盖原生宝箱状态与标志判定（开启中/已开启/淡出立即视为不可交互）
/// 以及副本流程在真实 chest_8/chest_10 坐标下于开启后立即推进而非停留 15s 超时。
/// </summary>
public sealed class Issue346OrigenicsRegressionTests
{
    private const uint TerritoryOrigenics = 1208u;
    private const ulong Chest8ObjectId = 1073762681UL;
    private const ulong Chest10ObjectId = 1073762680UL;

    [Theory]
    [InlineData(true, NativeTreasure.TreasureState.Unopened, NativeTreasure.TreasureFlags.None, true)]
    [InlineData(false, NativeTreasure.TreasureState.Unopened, NativeTreasure.TreasureFlags.None, false)]
    [InlineData(true, NativeTreasure.TreasureState.Opening, NativeTreasure.TreasureFlags.None, false)]
    [InlineData(true, NativeTreasure.TreasureState.Opened, NativeTreasure.TreasureFlags.None, false)]
    [InlineData(true, NativeTreasure.TreasureState.Unk3, NativeTreasure.TreasureFlags.None, false)]
    [InlineData(true, NativeTreasure.TreasureState.FadingOut, NativeTreasure.TreasureFlags.None, false)]
    [InlineData(true, NativeTreasure.TreasureState.FadedOut, NativeTreasure.TreasureFlags.None, false)]
    [InlineData(true, NativeTreasure.TreasureState.Unopened, NativeTreasure.TreasureFlags.Opened, false)]
    [InlineData(true, NativeTreasure.TreasureState.Unopened, NativeTreasure.TreasureFlags.FadedOut, false)]
    [InlineData(true, NativeTreasure.TreasureState.Opened, NativeTreasure.TreasureFlags.Opened, false)]
    [InlineData(true, NativeTreasure.TreasureState.Unopened, NativeTreasure.TreasureFlags.Unk4, true)]
    public void IsTreasureInteractable_ChecksStateAndFlags(
        bool baseInteractable,
        NativeTreasure.TreasureState state,
        NativeTreasure.TreasureFlags flags,
        bool expected)
    {
        Assert.Equal(expected, MemApiWorldInteraction.IsTreasureInteractable(baseInteractable, state, flags));
    }

    [Fact]
    public void OrigenicsChest8_AdvancesImmediatelyOnceTreasureStopsBeingInteractable()
    {
        var chestPos = new Vector3(-74.9f, -120f, -180f);
        var pullPos = new Vector3(15.258f, -120f, -146.727f);
        var port = new RecordingChestPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = TerritoryOrigenics,
            DutyKey = "d05origenics",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "chest_8",
                    Kind = DutyFlowNodeKind.Interactable,
                    Position = DutyFlowVector3.FromVector3(chestPos),
                    ToleranceYalms = 2.5f,
                    DataId = 0u,
                    InteractableKind = DutyInteractableKind.Chest,
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f,
                    InteractTimeoutSec = 15f
                },
                new DutyFlowNode
                {
                    Id = "pull_9",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(pullPos),
                    ToleranceYalms = 2.5f
                }
            ]
        };

        var start = engine.Start(doc, DutyFlowRoleCategory.Ranged, chestPos, nowSec: 1.0f);
        Assert.True(start.IsValid);

        var unopened = new DutyFlowActor
        {
            GameObjectId = Chest8ObjectId,
            DataId = 0u,
            Kind = DutyFlowActorKind.Chest,
            Position = chestPos,
            IsInteractable = true
        };

        // 首次进入交互范围并发出开箱请求。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 1.0f,
            TerritoryId = TerritoryOrigenics,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = chestPos,
            NearbyActors = new[] { unopened }
        });

        Assert.Equal(1, port.InteractCount);
        Assert.Equal("chest_8", engine.CurrentNodeId);

        // 宝箱切至 Opening/Opened 后（仍可见且目标框仍在），MemApiWorldInteraction 上报 IsInteractable=false。
        var opened = unopened with { IsInteractable = false };
        engine.Tick(new DutyFlowContext
        {
            NowSec = 1.2f,
            TerritoryId = TerritoryOrigenics,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = chestPos,
            NearbyActors = new[] { opened }
        });

        Assert.Equal("pull_9", engine.CurrentNodeId);
        Assert.Equal(1, port.InteractCount);
        Assert.Equal(0, port.SkipCount);
    }

    [Fact]
    public void OrigenicsChest10_SkipsOnlyAfterTimeoutWhenTreasureStaysInteractable()
    {
        var chestPos = new Vector3(44.2f, -120f, -129.6f);
        var pullPos = new Vector3(73.951f, -120f, -144.22f);
        var port = new RecordingChestPort();
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = TerritoryOrigenics,
            DutyKey = "d05origenics",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "chest_10",
                    Kind = DutyFlowNodeKind.Interactable,
                    Position = DutyFlowVector3.FromVector3(chestPos),
                    ToleranceYalms = 2.5f,
                    DataId = 0u,
                    InteractableKind = DutyInteractableKind.Chest,
                    MaxInteractDistanceYalms = 3.5f,
                    SearchRadiusYalms = 15f,
                    InteractTimeoutSec = 15f
                },
                new DutyFlowNode
                {
                    Id = "pull_11",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(pullPos),
                    ToleranceYalms = 2.5f
                }
            ]
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Ranged, chestPos, nowSec: 1.0f).IsValid);

        var stuckOpen = new DutyFlowActor
        {
            GameObjectId = Chest10ObjectId,
            DataId = 0u,
            Kind = DutyFlowActorKind.Chest,
            Position = chestPos,
            IsInteractable = true
        };

        // 15s 超时前持续保持当前宝箱节点。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 1.0f,
            TerritoryId = TerritoryOrigenics,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = chestPos,
            NearbyActors = new[] { stuckOpen }
        });
        engine.Tick(new DutyFlowContext
        {
            NowSec = 15.5f,
            TerritoryId = TerritoryOrigenics,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = chestPos,
            NearbyActors = new[] { stuckOpen }
        });

        Assert.Equal("chest_10", engine.CurrentNodeId);
        Assert.Equal(0, port.SkipCount);

        // 达到 15s 超时后跳过可选宝箱节点，避免卡死副本流程。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 16.0f,
            TerritoryId = TerritoryOrigenics,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = chestPos,
            NearbyActors = new[] { stuckOpen }
        });

        Assert.Equal("pull_11", engine.CurrentNodeId);
        Assert.Equal(1, port.SkipCount);
    }

    private sealed class RecordingChestPort : IDutyFlowPort
    {
        public int InteractCount { get; private set; }
        public int SkipCount { get; private set; }

        public DutyFlowCapabilities Capabilities =>
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractCount++;
            return DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Waiting("none");
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Waiting("none");
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Waiting("none");
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
        public void OnNodeChanged(int nodeIndex, string nodeId, DutyFlowNodeKind kind, DutyFlowState state) { }
        public void OnNodeSkipped(int nodeIndex, string nodeId, DutyFlowNodeKind kind, string reason) => SkipCount++;
        public void OnFailed(DutyFlowFailureReason reason, string detail) { }
    }
}
