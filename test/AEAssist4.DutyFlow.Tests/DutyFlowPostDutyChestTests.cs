using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #406 通关后最终首领开箱状态机与 Issue #405 格鲁格火山路点回归测试。
/// </summary>
public sealed class DutyFlowPostDutyChestTests
{
    private sealed class RecordingFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public List<(ulong ObjectId, uint DataId, DutyInteractableKind Kind)> Interactions { get; } = [];

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            Interactions.Add((gameObjectId, dataId, kind));
            return DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubPrepPort : IDutyPrepPort
    {
        public DutyDurabilitySnapshot ReadDurability(int thresholdPercent) => new(12, 100, 100, false);
        public DutyFlowPortResult EquipRecommendedGear() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult RequestSelfRepair() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult AdvanceNpcRepair(ulong npcGameObjectId) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult CloseNpcRepair() => DutyFlowPortResult.Succeeded;
        public bool IsRepairConfirmed(in DutyDurabilitySnapshot before, in DutyDurabilitySnapshot after) => true;
        public bool HasExtractableMateria() => false;
        public DutyFlowPortResult RequestExtractMateria() => DutyFlowPortResult.Succeeded;
        public bool IsMateriaExtractionConfirmed() => true;
        public DutyFlowPortResult TryUseConsumable(uint itemId, ulong playerGameObjectId) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubCyclePort : IDutyCyclePort
    {
        public List<DutyPendingLootItem> PendingLoot { get; } = [];
        public List<(int Slot, DutyLootAction Action)> RolledLoot { get; } = [];
        public int LeaveCalls { get; private set; }

        public bool IsLevelingDungeon(uint contentFinderConditionId) => false;
        public DutyFlowPortResult OpenDutyPanel(DutyEntryMode entryMode) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult QueueDuty(DutyEntryMode entryMode, uint contentFinderConditionId, ReadOnlySpan<byte> trustMemberIds, in DutyQueueOptions options) => DutyFlowPortResult.Succeeded;
        public DutyQueueState GetQueueState() => DutyQueueState.Idle;
        public void CancelQueue() { }
        public DutyFlowPortResult ConfirmDutyEntry() => DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult LeaveDuty(bool forced)
        {
            LeaveCalls++;
            return DutyFlowPortResult.Succeeded;
        }

        public int CopyPendingLoot(Span<DutyPendingLootItem> destination)
        {
            var n = Math.Min(PendingLoot.Count, destination.Length);
            for (var i = 0; i < n; i++)
                destination[i] = PendingLoot[i];
            return n;
        }

        public DutyFlowPortResult RollLoot(int slotIndex, DutyLootAction action)
        {
            RolledLoot.Add((slotIndex, action));
            PendingLoot.RemoveAll(item => item.SlotIndex == slotIndex);
            return DutyFlowPortResult.Succeeded;
        }
    }

    private static DutyFlowDocument BuildBossOnlyDoc(bool includeTrailingChest)
    {
        var nodes = new List<DutyFlowNode>
        {
            new()
            {
                Id = "boss_3",
                Kind = DutyFlowNodeKind.BossArena,
                Position = new DutyFlowVector3(282.454f, 20.04f, -26.429f),
                ToleranceYalms = 3f,
                PrimaryBossDataId = 6830u,
                WaitForParty = false,
                ArenaBounds = new DutyFlowArenaBounds
                {
                    Shape = DutyArenaShape.Circle,
                    Center = new DutyFlowVector3(282.586f, 20.04f, -27.189f),
                    Radius = 19f
                }
            }
        };

        if (includeTrailingChest)
        {
            nodes.Add(new DutyFlowNode
            {
                Id = "chest_21",
                Kind = DutyFlowNodeKind.Interactable,
                InteractableKind = DutyInteractableKind.Chest,
                Position = new DutyFlowVector3(285.802f, 20f, -39.648f),
                ToleranceYalms = 2.5f,
                DataId = 0u,
                MaxInteractDistanceYalms = 3.5f,
                SearchRadiusYalms = 15f,
                InteractTimeoutSec = 15f
            });
        }

        return new DutyFlowDocument
        {
            SchemaVersion = 1,
            TerritoryId = 1145u,
            ContentFinderConditionId = 900u,
            DutyKey = "test_boss_chest",
            DisplayName = "test_boss_chest",
            MinLevel = 90,
            PartySize = 4,
            Nodes = nodes
        };
    }

    private static DutyFlowActor ChestActor(ulong id, Vector3 pos, bool interactable = true, uint dataId = 1480u) => new()
    {
        GameObjectId = id,
        DataId = dataId,
        Kind = DutyFlowActorKind.Chest,
        Position = pos,
        HitboxRadiusYalms = 0.5f,
        IsInteractable = interactable
    };

    private static DutyCycleContext CycleCtx(
        float nowSec,
        Vector3 playerPos,
        bool isDutyOver,
        bool isBusy = false,
        bool isCutscene = false,
        DutyFlowActor[]? nearby = null) => new()
    {
        PlayerLevel = 90,
        FlowContext = new DutyFlowContext
        {
            NowSec = nowSec,
            TerritoryId = 1145u,
            InDuty = true,
            IsDutyStarted = !isDutyOver,
            IsDutyOver = isDutyOver,
            IsPlayerBusy = isBusy,
            IsCutscene = isCutscene,
            PlayerRole = DutyFlowRoleCategory.Melee,
            PlayerGameObjectId = 1UL,
            PlayerPosition = playerPos,
            NearbyActors = nearby ?? []
        }
    };

    [Fact]
    public void PostDutyOpensExplicitTrailingBossChestAfterBusyAnimationAndRollsLootBeforeExiting()
    {
        var doc = BuildBossOnlyDoc(includeTrailingChest: true);
        var flowPort = new RecordingFlowPort();
        var cyclePort = new StubCyclePort();
        var engine = new DutyFlowEngine(flowPort);
        var orch = new DutyCycleOrchestrator(new DutyFlowCatalog(), cyclePort, new PrepAndRecoveryPlanner(new StubPrepPort()), engine);

        var startPos = new Vector3(282.5f, 20f, -26.5f);
        var chestPos = new Vector3(285.802f, 20f, -39.648f);
        var startCtx = CycleCtx(0f, startPos, isDutyOver: false).FlowContext;
        orch.Start(new DutyCyclePlan { ExitDutyDelaySec = 2f, TargetRunCount = 1 }, 0f);
        Assert.True(orch.StartInDutyAtNode(doc, 0, in startCtx).IsValid);

        // 老三击杀瞬间 IsDutyOver=true 且角色处于通关结算占用态（约 1.6s）：进入 PostDutyLooting，不能直接切 WaitingExitDelay。
        var step = orch.Tick(CycleCtx(1f, startPos, isDutyOver: true, isBusy: true));
        Assert.Equal(DutyCycleState.PostDutyLooting, step.State);
        Assert.True(engine.IsPostDutyChestLootActive);

        step = orch.Tick(CycleCtx(2.5f, startPos, isDutyOver: true, isBusy: true));
        Assert.Equal(DutyCycleState.PostDutyLooting, step.State);
        Assert.False(step.MoveRequest.IsActive);

        // 占用结束且老三宝箱刷出：应主动向宝箱移动而不是退本。
        var chest = ChestActor(0x4000_9999UL, chestPos, interactable: true);
        step = orch.Tick(CycleCtx(3.0f, startPos, isDutyOver: true, isBusy: false, nearby: [chest]));
        Assert.Equal(DutyCycleState.PostDutyLooting, step.State);
        Assert.True(step.MoveRequest.IsActive);
        Assert.Equal(chestPos, step.MoveRequest.TargetPosition);

        // 走到宝箱交互范围内：首帧停步静置 0.25s，静置后发起开箱交互。
        var nearChestPos = chestPos + new Vector3(0f, 0f, 2.0f);
        step = orch.Tick(CycleCtx(5.0f, nearChestPos, isDutyOver: true, nearby: [chest]));
        Assert.Equal(DutyCycleState.PostDutyLooting, step.State);
        Assert.Empty(flowPort.Interactions);

        step = orch.Tick(CycleCtx(5.4f, nearChestPos, isDutyOver: true, nearby: [chest]));
        Assert.Equal(DutyCycleState.PostDutyLooting, step.State);
        var interact = Assert.Single(flowPort.Interactions);
        Assert.Equal(0x4000_9999UL, interact.ObjectId);
        Assert.Equal(DutyInteractableKind.Chest, interact.Kind);

        // 宝箱开启后变为不可交互并弹出战利品：掷骰完毕且短暂缓冲结束后才切 WaitingExitDelay。
        cyclePort.PendingLoot.Add(new DutyPendingLootItem(0, CanNeed: true, CanGreed: true, CanPass: true, AlreadyRolled: false));
        step = orch.Tick(CycleCtx(5.8f, nearChestPos, isDutyOver: true, nearby: [chest with { IsInteractable = false }]));
        Assert.Equal(DutyCycleState.PostDutyLooting, step.State);
        Assert.Single(cyclePort.RolledLoot);

        // 缓冲未满时继续等待，满 1.5s 后切换至 WaitingExitDelay。
        step = orch.Tick(CycleCtx(6.5f, nearChestPos, isDutyOver: true, nearby: []));
        Assert.Equal(DutyCycleState.PostDutyLooting, step.State);

        step = orch.Tick(CycleCtx(7.5f, nearChestPos, isDutyOver: true, nearby: []));
        Assert.Equal(DutyCycleState.WaitingExitDelay, step.State);
        Assert.Equal(0, cyclePort.LeaveCalls);
    }

    [Fact]
    public void PostDutyAutoDiscoversFinalBossChestEvenWhenFlowHasNoTrailingChestNode()
    {
        var doc = BuildBossOnlyDoc(includeTrailingChest: false);
        var flowPort = new RecordingFlowPort();
        var cyclePort = new StubCyclePort();
        var engine = new DutyFlowEngine(flowPort);
        var orch = new DutyCycleOrchestrator(new DutyFlowCatalog(), cyclePort, new PrepAndRecoveryPlanner(new StubPrepPort()), engine);

        var startPos = new Vector3(282.5f, 20f, -26.5f);
        var chestPos = new Vector3(285.8f, 20f, -39.6f);
        var startCtx = CycleCtx(0f, startPos, isDutyOver: false).FlowContext;
        orch.Start(new DutyCyclePlan { ExitDutyDelaySec = 2f, TargetRunCount = 1 }, 0f);
        Assert.True(orch.StartInDutyAtNode(doc, 0, in startCtx).IsValid);

        // 通关后 2s 宝箱才在老三场地内刷出（文档末尾无 chest 节点）。
        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(1f, startPos, isDutyOver: true)).State);
        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(2.5f, startPos, isDutyOver: true)).State);

        var chest = ChestActor(0x4000_AAAAUL, chestPos, interactable: true);
        var moveStep = orch.Tick(CycleCtx(3.0f, startPos, isDutyOver: true, nearby: [chest]));
        Assert.Equal(DutyCycleState.PostDutyLooting, moveStep.State);
        Assert.True(moveStep.MoveRequest.IsActive);
        Assert.Equal(chestPos, moveStep.MoveRequest.TargetPosition);

        // 抵达、静置、交互、宝箱消失。
        var nearPos = chestPos + new Vector3(0f, 0f, 1.5f);
        orch.Tick(CycleCtx(4.0f, nearPos, isDutyOver: true, nearby: [chest]));
        orch.Tick(CycleCtx(4.4f, nearPos, isDutyOver: true, nearby: [chest]));
        Assert.Single(flowPort.Interactions);
        orch.Tick(CycleCtx(4.8f, nearPos, isDutyOver: true, nearby: []));

        var doneStep = orch.Tick(CycleCtx(6.5f, nearPos, isDutyOver: true, nearby: []));
        Assert.Equal(DutyCycleState.WaitingExitDelay, doneStep.State);
    }

    [Fact]
    public void PostDutyIgnoresOutOfArenaChestAndExitsAfterSpawnWaitWhenNoBossChestExists()
    {
        var doc = BuildBossOnlyDoc(includeTrailingChest: false);
        var flowPort = new RecordingFlowPort();
        var cyclePort = new StubCyclePort();
        var engine = new DutyFlowEngine(flowPort);
        var orch = new DutyCycleOrchestrator(new DutyFlowCatalog(), cyclePort, new PrepAndRecoveryPlanner(new StubPrepPort()), engine);

        var startPos = new Vector3(282.5f, 20f, -26.5f);
        // 距离老三场地中心 40y（超出 radius=19 + margin=4）的道中遗漏宝箱，不应回头去捡。
        var farSkippedChest = ChestActor(0x4000_BBBBUL, new Vector3(282.5f, 20f, 15f), interactable: true);
        var startCtx = CycleCtx(0f, startPos, isDutyOver: false).FlowContext;
        orch.Start(new DutyCyclePlan { ExitDutyDelaySec = 2f, TargetRunCount = 1 }, 0f);
        Assert.True(orch.StartInDutyAtNode(doc, 0, in startCtx).IsValid);

        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(1f, startPos, isDutyOver: true, nearby: [farSkippedChest])).State);
        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(1.1f, startPos, isDutyOver: true, nearby: [farSkippedChest])).State);
        var mid = orch.Tick(CycleCtx(3.0f, startPos, isDutyOver: true, nearby: [farSkippedChest]));
        Assert.Equal(DutyCycleState.PostDutyLooting, mid.State);
        Assert.False(mid.MoveRequest.IsActive);

        // 超过 PostDutyChestSpawnWaitSec（4s）未见老三场地宝箱，平滑退出开箱阶段并进入退本延迟。
        var afterWait = orch.Tick(CycleCtx(5.5f, startPos, isDutyOver: true, nearby: [farSkippedChest]));
        Assert.Equal(DutyCycleState.WaitingExitDelay, afterWait.State);
        Assert.Empty(flowPort.Interactions);
    }

    [Fact]
    public void PostDutyCutscenePausesSpawnWaitUntilCutsceneEnds()
    {
        var doc = BuildBossOnlyDoc(includeTrailingChest: false);
        var flowPort = new RecordingFlowPort();
        var cyclePort = new StubCyclePort();
        var engine = new DutyFlowEngine(flowPort);
        var orch = new DutyCycleOrchestrator(new DutyFlowCatalog(), cyclePort, new PrepAndRecoveryPlanner(new StubPrepPort()), engine);

        var startPos = new Vector3(282.5f, 20f, -26.5f);
        var chestPos = new Vector3(285.8f, 20f, -35.0f);
        var startCtx = CycleCtx(0f, startPos, isDutyOver: false).FlowContext;
        orch.Start(new DutyCyclePlan { ExitDutyDelaySec = 2f, TargetRunCount = 1 }, 0f);
        Assert.True(orch.StartInDutyAtNode(doc, 0, in startCtx).IsValid);

        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(1f, startPos, isDutyOver: true, isCutscene: true)).State);
        // 过场动画播放 20 秒不得耗尽刷箱等待或总超时。
        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(10f, startPos, isDutyOver: true, isCutscene: true)).State);
        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(21f, startPos, isDutyOver: true, isCutscene: true)).State);

        var chest = ChestActor(0x4000_CCCCUL, chestPos, interactable: true);
        var afterCutscene = orch.Tick(CycleCtx(22f, startPos, isDutyOver: true, isCutscene: false, nearby: [chest]));
        Assert.Equal(DutyCycleState.PostDutyLooting, afterCutscene.State);
        Assert.True(afterCutscene.MoveRequest.IsActive);
        Assert.Equal(chestPos, afterCutscene.MoveRequest.TargetPosition);
    }

    [Fact]
    public void Issue405_MtGulgNode5AndNode6StayOnWalkableCorridorAndValidateCleanly()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? flowPath = null;
        while (dir is not null)
        {
            var cand = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d05mt_gulg", "flow.json");
            if (File.Exists(cand))
            {
                flowPath = cand;
                break;
            }
            dir = dir.Parent;
        }
        Assert.NotNull(flowPath);

        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath!), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var validation = DutyFlowValidator.Validate(doc!);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        Assert.Empty(validation.Issues);

        var pull5 = Assert.Single(doc!.Nodes, n => n.Id == "pull_5");
        var wp6 = Assert.Single(doc.Nodes, n => n.Id == "lgb_wp_6");
        var wp7 = Assert.Single(doc.Nodes, n => n.Id == "lgb_wp_7");

        // lgb_wp_6 不得偏离走廊落在南侧岩壁内（旧缺陷 Z≈-125.5），而应位于 pull_5 -> lgb_wp_7 真实走廊上。
        Assert.InRange(wp6.Position.X, 250f, 300f);
        Assert.InRange(wp6.Position.Z, -176f, -164f);
        Assert.InRange(wp6.Position.Y, -54f, -49f);
        Assert.InRange(MathF.Abs(wp6.Position.Y - pull5.Position.Y), 0f, 5f);

        // lgb_wp_7 应贴合真实上层道路表面（-49.238）而非下层埋地三角面（-51.411）。
        Assert.InRange(wp7.Position.Y, -50f, -48.5f);
    }

    [Fact]
    public void PostDutyChest_StepsCloserWhenChestStaysInteractableAtOuterRange()
    {
        var doc = BuildBossOnlyDoc(includeTrailingChest: false);
        var flowPort = new RecordingFlowPort();
        var cyclePort = new StubCyclePort();
        var engine = new DutyFlowEngine(flowPort);
        var orch = new DutyCycleOrchestrator(new DutyFlowCatalog(), cyclePort, new PrepAndRecoveryPlanner(new StubPrepPort()), engine);

        var bossCenter = new Vector3(282.5f, 20f, -26.5f);
        var chestPos = new Vector3(285.8f, 20f, -35.0f);
        var bigChest = ChestActor(0x4000_DDDDUL, chestPos, interactable: true) with { HitboxRadiusYalms = 1.5f };

        var startCtx = CycleCtx(0f, bossCenter, isDutyOver: false).FlowContext;
        orch.Start(new DutyCyclePlan { ExitDutyDelaySec = 2f, TargetRunCount = 1 }, 0f);
        Assert.True(orch.StartInDutyAtNode(doc, 0, in startCtx).IsValid);

        // 玩家位于 3.2y 外（已处于 3.5 + 0.5 半径内）；先进入 PostDutyLooting，下一帧直接触发首次交互（此时宝箱仍可交互）。
        var outerPos = chestPos + new Vector3(0f, 0f, 3.2f);
        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(1.0f, outerPos, isDutyOver: true, nearby: [bigChest])).State);
        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(CycleCtx(1.1f, outerPos, isDutyOver: true, nearby: [bigChest])).State);
        Assert.Single(flowPort.Interactions);

        // 超过重试间隔（SubmittedInteractRetryIntervalSec = 3.0s）后必须触发阶梯逼近（发出走向宝箱且停步距离 <= 2.2y 的移动请求）。
        var stepIn = orch.Tick(CycleCtx(4.2f, outerPos, isDutyOver: true, nearby: [bigChest]));
        Assert.Equal(DutyCycleState.PostDutyLooting, stepIn.State);
        Assert.True(stepIn.MoveRequest.IsActive);
        Assert.Equal(chestPos, stepIn.MoveRequest.TargetPosition);
        Assert.True(stepIn.MoveRequest.StopDistanceYalms <= 2.2f, $"Expected step-in stop distance <= 2.2y, actual={stepIn.MoveRequest.StopDistanceYalms:F2}");

        // 走到 1.5y 内、静置并再次提交交互，随后宝箱消失正常完成。
        var nearPos = chestPos + new Vector3(0f, 0f, 1.5f);
        orch.Tick(CycleCtx(4.8f, nearPos, isDutyOver: true, nearby: [bigChest]));
        orch.Tick(CycleCtx(5.2f, nearPos, isDutyOver: true, nearby: [bigChest]));
        Assert.Equal(2, flowPort.Interactions.Count);

        orch.Tick(CycleCtx(5.6f, nearPos, isDutyOver: true, nearby: []));
        var done = orch.Tick(CycleCtx(7.4f, nearPos, isDutyOver: true, nearby: []));
        Assert.Equal(DutyCycleState.WaitingExitDelay, done.State);
    }
}
