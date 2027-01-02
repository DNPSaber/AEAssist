using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using FlowQueueOptions = AEAssist4.DutyFlow.DutyQueueOptions;
using FlowQueueState = AEAssist4.DutyFlow.DutyQueueState;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>DutyFlow 审计缺陷、T1208 转场修复、首领回退、团灭恢复与宿主集成行为测试。</summary>
[Collection(AEAssist4.CombatRoutine.Tests.Content.ContentPackLocatorCollection.Name)]
public sealed class DutyFlowAuditFixesTests
{
    [Fact]
    public void DutySupport_OnlyRecoversOnceForUnacknowledgedSubmission()
    {
        var retry = new MemApiDutyControl.StoryQueueRetry();
        Assert.False(retry.TryRecover(42));
        retry.Submitted(42);
        retry.Observe(AEAssist4.Framework.MemApi.DutyQueueState.Idle);
        Assert.False(retry.TryRecover(43));
        Assert.True(retry.TryRecover(42));
        retry.Submitted(42);
        Assert.False(retry.TryRecover(42));
        retry.Observe(AEAssist4.Framework.MemApi.DutyQueueState.Entering);
        Assert.False(retry.TryRecover(42));
        retry.Submitted(42);
        Assert.True(retry.TryRecover(42));
    }

    [Fact]
    public void DutySupport_AcceptedQueueDoesNotReopenOnNextRun()
    {
        var retry = new MemApiDutyControl.StoryQueueRetry();
        retry.Submitted(42);
        retry.Observe(AEAssist4.Framework.MemApi.DutyQueueState.Queued);
        retry.Observe(AEAssist4.Framework.MemApi.DutyQueueState.Idle);
        Assert.False(retry.TryRecover(42));
    }

    private sealed class StubFlowPort : IDutyFlowPort
    {
        public List<(ulong ObjectId, uint DataId, DutyInteractableKind Kind)> InteractCalls { get; } = [];
        public List<(bool Active, bool SuspendAutoTarget)> CombatStates { get; } = [];
        public Func<ulong, uint, DutyInteractableKind, DutyFlowPortResult>? OnInteract { get; set; }
        public Func<bool, DutyFlowPortResult>? OnYesNo { get; set; }
        public DutyFlowCapabilities Capabilities { get; set; } = DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractCalls.Add((gameObjectId, dataId, kind));
            return OnInteract?.Invoke(gameObjectId, dataId, kind) ?? DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) =>
            OnYesNo?.Invoke(accept) ?? DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) => CombatStates.Add((active, suspendAutoTarget));
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubPrepPort : IDutyPrepPort
    {
        public DutyDurabilitySnapshot Durability { get; set; } = new(12, 10, 4, true);
        public Func<DutyFlowPortResult>? OnEquip { get; set; }
        public Func<DutyFlowPortResult>? OnSelfRepair { get; set; }
        public Func<DutyFlowPortResult>? OnExtractMateria { get; set; }
        public bool HasMateria { get; set; }
        public bool ConfirmRepair { get; set; }

        public DutyDurabilitySnapshot ReadDurability(int thresholdPercent) => Durability;
        public DutyFlowPortResult EquipRecommendedGear() => OnEquip?.Invoke() ?? DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult RequestSelfRepair() => OnSelfRepair?.Invoke() ?? DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult AdvanceNpcRepair(ulong npcGameObjectId) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult CloseNpcRepair() => DutyFlowPortResult.Succeeded;
        public bool IsRepairConfirmed(in DutyDurabilitySnapshot before, in DutyDurabilitySnapshot after) => ConfirmRepair;
        public bool HasExtractableMateria() => HasMateria;
        public DutyFlowPortResult RequestExtractMateria() => OnExtractMateria?.Invoke() ?? DutyFlowPortResult.Succeeded;
        public bool IsMateriaExtractionConfirmed() => false;
        public DutyFlowPortResult TryUseConsumable(uint itemId, ulong playerGameObjectId) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubCyclePort : IDutyCyclePort
    {
        public HashSet<uint> LevelingDungeons { get; } = [];
        public bool IsLevelingDungeon(uint contentFinderConditionId) => LevelingDungeons.Contains(contentFinderConditionId);
        public int ConfirmCalls { get; private set; }
        public int QueueCalls { get; private set; }
        public FlowQueueState QueueState { get; set; } = FlowQueueState.Idle;
        public Func<DutyFlowPortResult>? OnConfirm { get; set; }

        public DutyFlowPortResult OpenDutyPanel(DutyEntryMode entryMode) => DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult QueueDuty(DutyEntryMode entryMode, uint contentFinderConditionId, ReadOnlySpan<byte> trustMemberIds, in FlowQueueOptions options)
        {
            QueueCalls++;
            return DutyFlowPortResult.Succeeded;
        }

        public FlowQueueState GetQueueState() => QueueState;
        public void CancelQueue() => QueueState = FlowQueueState.Idle;

        public DutyFlowPortResult ConfirmDutyEntry()
        {
            ConfirmCalls++;
            return OnConfirm?.Invoke() ?? DutyFlowPortResult.Waiting("ConfirmPending");
        }

        public DutyFlowPortResult LeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
        public int CopyPendingLoot(Span<DutyPendingLootItem> destination) => 0;
        public DutyFlowPortResult RollLoot(int slotIndex, DutyLootAction action) => DutyFlowPortResult.Succeeded;
    }

    private static DutyFlowEngine StartEngine(IDutyFlowPort port, Vector3 initialPos, params DutyFlowNode[] nodes)
    {
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1208u,
            DutyKey = "audit_test",
            Nodes = [.. nodes]
        };
        var res = engine.Start(doc, DutyFlowRoleCategory.Caster, initialPos, nowSec: 0f);
        Assert.True(res.IsValid, string.Join("; ", res.Issues.Select(i => i.Message)));
        return engine;
    }

    private static string FindRepoDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate data/packs/_official/duties directory.");
    }

    [Fact]
    public void T1208FlowHasValidWarp7WaypointFloorTriggerAndBoss1DataId()
    {
        var flowPath = Path.Combine(FindRepoDutiesDirectory(), "d05origenics", "flow.json");
        var doc = JsonSerializer.Deserialize(File.ReadAllBytes(flowPath), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);

        var validation = DutyFlowValidator.Validate(doc);
        Assert.True(validation.IsValid);
        Assert.Empty(validation.Issues);

        var warp7 = Assert.Single(doc.Nodes, n => n.Id == "lgb_warp_7");
        Assert.Equal(DutyFlowNodeKind.Transition, warp7.Kind);
        Assert.Equal(-99.944f, warp7.Position.X, precision: 3);
        Assert.Equal(-500f, warp7.Position.Y, precision: 3);
        Assert.Equal(138.515f, warp7.Position.Z, precision: 3);
        var turnWp = Assert.Single(warp7.Waypoints);
        Assert.Equal(-100.3f, turnWp.X, precision: 3);
        Assert.Equal(-500f, turnWp.Y, precision: 3);
        Assert.Equal(153.7f, turnWp.Z, precision: 3);

        var boss1 = Assert.Single(doc.Nodes, n => n.Id == "boss_1_d051herpekaris");
        Assert.Equal(16773u, boss1.PrimaryBossDataId);
    }

    [Fact]
    public void ExecuteTransitionWalksWaypointsAndNudgesWhenWalkThroughStallsBeforeTimeout()
    {
        var port = new StubFlowPort();
        var warp = new DutyFlowNode
        {
            Id = "lgb_warp_7",
            Kind = DutyFlowNodeKind.Transition,
            Position = new DutyFlowVector3(-99.944f, -500f, 138.515f),
            ToleranceYalms = 2f,
            Waypoints = [new DutyFlowVector3(-100.3f, -500f, 153.7f)],
            DataId = 0u,
            ExpectedDestination = new DutyFlowVector3(-88f, -120f, -164.2f),
            TransitionMinDisplacementYalms = 12f,
            TransitionTimeoutSec = 10f
        };
        var next = new DutyFlowNode { Id = "boss_1", Position = new DutyFlowVector3(-87.8f, -120f, -192.2f) };

        var engine = StartEngine(port, new Vector3(-125.6f, -500f, 157.5f), warp, next);

        // 先走向走廊拐角路点。
        var toWp = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-120f, -500f, 157f)
        });
        Assert.True(toWp.MoveRequest.IsActive);
        Assert.Equal(new Vector3(-100.3f, -500f, 153.7f), toWp.MoveRequest.TargetPosition);

        // 到达拐角路点后切向真实触发点。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-100.3f, -500f, 153.7f)
        });
        var toTrigger = engine.Tick(new DutyFlowContext
        {
            NowSec = 2.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-100.2f, -500f, 148f)
        });
        Assert.True(toTrigger.MoveRequest.IsActive);
        Assert.Equal(new Vector3(-99.944f, -500f, 138.515f), toTrigger.MoveRequest.TargetPosition);

        // 到位后前 3 秒静候切图，不发移动；超过 3 秒未切图时主动轻推；达到 TransitionTimeoutSec 仍超时失败。
        var arrivedPos = new Vector3(-99.944f, -500f, 138.515f);
        var waitStart = engine.Tick(new DutyFlowContext
        {
            NowSec = 5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = arrivedPos
        });
        Assert.Equal(DutyFlowState.WaitingTransition, waitStart.State);
        Assert.False(waitStart.MoveRequest.IsActive);

        var nudge = engine.Tick(new DutyFlowContext
        {
            NowSec = 8.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = arrivedPos
        });
        Assert.Equal(DutyFlowState.WaitingTransition, nudge.State);
        Assert.True(nudge.MoveRequest.IsActive);
        // 沿 node.Waypoints[^1] (-100.3, -500, 153.7) -> anchor (-99.944, -500, 138.515) 朝南轻推 1.2y。
        var expectedNudgeTarget = nudge.MoveRequest.TargetPosition;
        Assert.True(expectedNudgeTarget.Z < arrivedPos.Z - 1.0f, $"Expected southward nudge past {arrivedPos.Z}, got {expectedNudgeTarget.Z}");

        // 玩家朝轻推方向跨出 0.5y 后，目标必须保持 1.2y 偏移，不得在 0.35y 处拉回锚点产生抖动循环。
        var steppedPos = new Vector3(arrivedPos.X, arrivedPos.Y, arrivedPos.Z - 0.5f);
        var nudgeMidStep = engine.Tick(new DutyFlowContext
        {
            NowSec = 8.8f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = steppedPos
        });
        Assert.Equal(DutyFlowState.WaitingTransition, nudgeMidStep.State);
        Assert.True(nudgeMidStep.MoveRequest.IsActive);
        Assert.Equal(expectedNudgeTarget, nudgeMidStep.MoveRequest.TargetPosition);

        var timedOut = engine.Tick(new DutyFlowContext
        {
            NowSec = 15.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = arrivedPos
        });
        Assert.Equal(DutyFlowState.Failed, timedOut.State);
        Assert.Equal(DutyFlowFailureReason.TransitionTimeout, timedOut.FailureReason);
    }

    [Fact]
    public void BossArenaWithZeroDataIdTracksBossAliveCorpseAndIgnoresTrailingTrash()
    {
        var port = new StubFlowPort();
        var bossNode = new DutyFlowNode
        {
            Id = "boss_zero",
            Kind = DutyFlowNodeKind.BossArena,
            PrimaryBossDataId = 0u,
            Position = new DutyFlowVector3(0f, 1f, 0f),
            WaitForParty = false,
            ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new DutyFlowVector3(0f, 1f, 0f), Radius = 20f }
        };
        var next = new DutyFlowNode { Id = "after_boss", Position = new DutyFlowVector3(40f, 1f, 0f) };
        var engine = StartEngine(port, new Vector3(0f, 1f, 0f), bossNode, next);

        var idleBoss = new DutyFlowActor
        {
            GameObjectId = 1001UL, DataId = 16774u, Kind = DutyFlowActorKind.Enemy,
            IsBoss = true, IsHostile = true, IsDead = false, InCombat = false, Position = new Vector3(0f, 1f, 5f)
        };
        var trailingTrash = new DutyFlowActor
        {
            GameObjectId = 2001UL, DataId = 9001u, Kind = DutyFlowActorKind.Enemy,
            IsBoss = false, IsHostile = true, IsDead = false, InCombat = true, Position = new Vector3(2f, 1f, 2f)
        };

        // 拖进首领房的小怪进入战斗，但首领未开打且非首领战：不得锁定 _bossEngaged，清完小怪后不得提前过点。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            EncounterInBossBattle = false, PlayerPosition = new Vector3(0f, 1f, 0f),
            NearbyActors = new[] { idleBoss, trailingTrash }
        });
        for (var t = 2f; t <= 8f; t += 1f)
        {
            var step = engine.Tick(new DutyFlowContext
            {
                NowSec = t, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = false,
                PlayerPosition = new Vector3(0f, 1f, 0f),
                NearbyActors = new[] { idleBoss, trailingTrash with { IsDead = true, InCombat = false } }
            });
            Assert.Equal("boss_zero", step.NodeId);
        }

        // 首领真正开打 -> 动态捕获 DataId 16774；击杀并消失 3s 后正常推进且写入 DefeatedBossDataIds。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 10f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            EncounterInBossBattle = true, PlayerPosition = new Vector3(0f, 1f, 0f),
            NearbyActors = new[] { idleBoss with { InCombat = true } }
        });
        engine.Tick(new DutyFlowContext
        {
            NowSec = 12f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = false,
            PlayerPosition = new Vector3(0f, 1f, 0f),
            NearbyActors = new[] { idleBoss with { IsDead = true, InCombat = false } }
        });
        var cleared = engine.Tick(new DutyFlowContext
        {
            NowSec = 15.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = false,
            PlayerPosition = new Vector3(0f, 1f, 0f),
            NearbyActors = new[] { idleBoss with { IsDead = true, InCombat = false } }
        });
        Assert.Equal("after_boss", cleared.NodeId);
        Assert.Contains(16774u, engine.DefeatedBossDataIds);

        // 一击秒杀（未采样到战斗直接看到 IsBoss 尸体）须完整走完 3s BossGoneConfirmSec 确认窗，不得在 0.5s 后提前推进。
        var oneShotEngine = StartEngine(new StubFlowPort(), new Vector3(0f, 1f, 0f), bossNode, next);
        oneShotEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 1f, 0f),
            NearbyActors = new[] { idleBoss with { IsDead = true, InCombat = false } }
        });
        var earlyCheck = oneShotEngine.Tick(new DutyFlowContext
        {
            NowSec = 1.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 1f, 0f),
            NearbyActors = new[] { idleBoss with { IsDead = true, InCombat = false } }
        });
        Assert.Equal("boss_zero", earlyCheck.NodeId);
        Assert.DoesNotContain(16774u, oneShotEngine.DefeatedBossDataIds);

        var stillConfirming = oneShotEngine.Tick(new DutyFlowContext
        {
            NowSec = 3.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });
        Assert.Equal("boss_zero", stillConfirming.NodeId);

        var oneShotDone = oneShotEngine.Tick(new DutyFlowContext
        {
            NowSec = 4.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });
        Assert.Equal("after_boss", oneShotDone.NodeId);
        Assert.Contains(16774u, oneShotEngine.DefeatedBossDataIds);

        // ResumeWithDocument 在 PrimaryBossDataId==0 战斗中热重载时也能锁定 _bossEngaged。
        var resumeEngine = new DutyFlowEngine(new StubFlowPort());
        var resumeDoc = new DutyFlowDocument { TerritoryId = 1208u, DutyKey = "resume_zero", Nodes = [bossNode, next] };
        var resumeCtx = new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            EncounterInBossBattle = true, PlayerPosition = new Vector3(0f, 1f, 0f),
            NearbyActors = new[] { idleBoss with { InCombat = true } }
        };
        Assert.True(resumeEngine.ResumeWithDocument(resumeDoc, DutyFlowRoleCategory.Caster, 0, in resumeCtx).IsValid);
        Assert.True(resumeEngine.GetDebugSnapshot(new Vector3(0f, 1f, 0f), 1f).BossEngaged);
    }

    [Fact]
    public void WorldSensorRetainsAliveUntargetableBossExcludesPartyPetsAndResolvesCasterRole()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var sensor = new DutyFlowWorldSensor(config);

        var frame = default(CombatFrame) with
        {
            Header = new CombatFrameHeader(1000L, 1208u, 1),
            Player = new PlayerSnapshot(100UL, JobId.Summoner, 99, new Vector3(0f, 1f, 0f), 0f, 1000, 1000, 10000, 10000, false, false, null, null, false, false, 0UL)
            {
                Role = JobRole.RangedDps
            },
            Encounter = default(EncounterSnapshot) with { DutyState = DutyState.InProgress, IsDutyStarted = true, InBossBattle = true },
            Party = new[]
            {
                new PartyMemberSnapshot(1, 100UL, JobId.Summoner, 99, 1000, 1000, 10000, 10000, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(0f, 1f, 0f) },
                new PartyMemberSnapshot(2, 101UL, JobId.BlackMage, 99, 1000, 1000, 10000, 10000, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(2f, 1f, 0f) }
            },
            Entities = new[]
            {
                // 转阶段不可选中存活首领（Category=Friendly, IsTargetable=false, IsBoss=true）必须保留。
                new EntitySnapshot(500UL, 16773u, CombatEntityCategory.Friendly, new Vector3(10f, 1f, 0f), 3f, 0f, null, false, null, null, IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true, 500000, 1000000, 0, 0, 0UL)
                {
                    ObjectKind = EntityObjectKind.BattleNpc,
                    IsBoss = true
                },
                // 刷新下降中短暂不可选中的敌对小怪也必须保留为敌对。
                new EntitySnapshot(501UL, 17000u, CombatEntityCategory.Hostile, new Vector3(12f, 1f, 0f), 1f, 0f, null, false, null, null, IsTargetable: false, IsHostile: true, IsDead: false, InCombat: false, 50000, 50000, 0, 0, 0UL)
                {
                    ObjectKind = EntityObjectKind.BattleNpc
                },
                // 玩家召唤物（OwnerObjectId == 玩家）即使在战斗中也不得被误收进 Enemies。
                new EntitySnapshot(502UL, 9999u, CombatEntityCategory.Friendly, new Vector3(1f, 1f, 0f), 0.5f, 0f, null, false, null, null, IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true, 100, 100, 0, 0, 0UL)
                {
                    ObjectKind = EntityObjectKind.BattleNpc,
                    OwnerObjectId = 100UL
                }
            }
        };

        sensor.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var state));
        Assert.Equal(DutyFlowRoleCategory.Caster, state.PlayerRole);
        Assert.Equal(DutyFlowRoleCategory.Caster, sensor.Party.Span[1].Role);

        var enemies = sensor.Enemies.ToArray();
        Assert.Contains(enemies, e => e.GameObjectId == 500UL && e.IsBoss && !e.IsDead && e.IsHostile);
        Assert.Contains(enemies, e => e.GameObjectId == 501UL && !e.IsDead && e.IsHostile);
        Assert.DoesNotContain(enemies, e => e.GameObjectId == 502UL);
    }

    [Fact]
    public void WipeRecoverySkipsAlreadyDefeatedBossAndCompletedInteractable()
    {
        var port = new StubFlowPort();
        var lift = new DutyFlowNode
        {
            Id = "lift_4", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Lift,
            DataId = 2013731u, Position = new DutyFlowVector3(10f, 300f, 0f), MaxInteractDistanceYalms = 3.5f,
            SearchRadiusYalms = 15f, InteractTimeoutSec = 15f, TransitionMinDisplacementYalms = 0f
        };
        var boss1 = new DutyFlowNode
        {
            Id = "boss_1", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 16773u,
            Position = new DutyFlowVector3(30f, 300f, 0f), WaitForParty = false
        };
        var warp = new DutyFlowNode
        {
            Id = "warp_down", Kind = DutyFlowNodeKind.Transition, DataId = 0u,
            Position = new DutyFlowVector3(50f, 300f, 0f),
            ExpectedDestination = new DutyFlowVector3(0f, -100f, 0f), TransitionMinDisplacementYalms = 12f
        };
        var boss2 = new DutyFlowNode
        {
            Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 16774u,
            Position = new DutyFlowVector3(10f, -100f, 0f), WaitForParty = false
        };

        var engine = StartEngine(port, new Vector3(10f, 300f, 0f), lift, boss1, warp, boss2);
        var liftActor = new DutyFlowActor { GameObjectId = 41UL, DataId = 2013731u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(10f, 300f, 0f) };
        var boss1Actor = new DutyFlowActor { GameObjectId = 42UL, DataId = 16773u, Kind = DutyFlowActorKind.Enemy, IsBoss = true, IsHostile = true, InCombat = true, Position = new Vector3(30f, 300f, 0f) };

        // 完成 lift_4。
        engine.Tick(new DutyFlowContext { NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(10f, 300f, 0f), NearbyActors = new[] { liftActor } });
        engine.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(10f, 300f, 0f) });
        Assert.Equal("boss_1", engine.CurrentNodeId);

        // 击杀 boss_1。
        engine.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true, PlayerPosition = new Vector3(30f, 300f, 0f), NearbyActors = new[] { boss1Actor } });
        engine.Tick(new DutyFlowContext { NowSec = 4f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(30f, 300f, 0f), NearbyActors = new[] { boss1Actor with { IsDead = true, InCombat = false } } });
        engine.Tick(new DutyFlowContext { NowSec = 7.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(30f, 300f, 0f) });
        Assert.Equal("warp_down", engine.CurrentNodeId);

        // 经过 warp_down 到达下层 boss_2，随后在 boss_2 团灭并复活回起点 (10, 300, 0)。
        engine.Tick(new DutyFlowContext { NowSec = 8f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, -100f, 0f) });
        Assert.Equal("boss_2", engine.CurrentNodeId);
        engine.Tick(new DutyFlowContext { NowSec = 9f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(10f, -100f, 0f) });
        engine.Tick(new DutyFlowContext { NowSec = 10f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsDead = true, PlayerPosition = new Vector3(10f, -100f, 0f) });

        // 复活回 Y=300（附近无实景捷径），重锚到 node 0 (lift_4)，随后立即跳过已消费的 lift_4 与已击杀的 boss_1，直奔 warp_down！
        var afterRespawn = engine.Tick(new DutyFlowContext { NowSec = 11f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsDead = false, PlayerPosition = new Vector3(10f, 300f, 0f) });
        Assert.Equal("boss_1", afterRespawn.NodeId);
        var afterBossSkip = engine.Tick(new DutyFlowContext { NowSec = 11.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(10f, 300f, 0f) });
        Assert.Equal("warp_down", afterBossSkip.NodeId);
        Assert.Equal(DutyFlowState.RunningNode, afterBossSkip.State);
    }

    [Fact]
    public void WipeRecoveryPrefersLiveInWorldShortcutAndIgnoresExitPortal()
    {
        var port = new StubFlowPort();
        var start = new DutyFlowNode { Id = "pull_1", Position = new DutyFlowVector3(0f, 300f, 0f) };
        var warp = new DutyFlowNode { Id = "warp_1", Kind = DutyFlowNodeKind.Transition, Position = new DutyFlowVector3(20f, 300f, 0f), ExpectedDestination = new DutyFlowVector3(0f, -120f, 0f) };
        var mid = new DutyFlowNode { Id = "pull_mid", Position = new DutyFlowVector3(0f, -120f, 0f) };
        var boss2 = new DutyFlowNode { Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 16774u, Position = new DutyFlowVector3(20f, -120f, 0f), WaitForParty = false };

        var engine = StartEngine(port, new Vector3(0f, -120f, 0f), start, warp, mid, boss2);
        Assert.True(engine.JumpToNode(3, new Vector3(20f, -120f, 0f), 1f));
        engine.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(20f, -120f, 0f) });
        engine.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsDead = true, PlayerPosition = new Vector3(20f, -120f, 0f) });

        var exitPortal = new DutyFlowActor { GameObjectId = 800UL, DataId = 2000139u, Kind = DutyFlowActorKind.Shortcut, IsInteractable = true, Position = new Vector3(1f, 300f, 0f) };
        var realShortcut = new DutyFlowActor { GameObjectId = 801UL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut, IsInteractable = true, Position = new Vector3(2f, 300f, 0f) };

        // 复活在起点 Y=300：必须选择 2000700 捷径而非 2000139 副本出口，交互传送回 Y=-120 后直接重锚至 pull_mid。
        var useShortcut = engine.Tick(new DutyFlowContext
        {
            NowSec = 5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 300f, 0f),
            NearbyActors = new[] { exitPortal, realShortcut }
        });
        Assert.Equal(DutyFlowState.WaitingTransition, useShortcut.State);
        Assert.Contains(port.InteractCalls, c => c.ObjectId == 801UL && c.Kind == DutyInteractableKind.Shortcut);
        Assert.DoesNotContain(port.InteractCalls, c => c.ObjectId == 800UL);

        var landed = engine.Tick(new DutyFlowContext
        {
            NowSec = 7f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-10f, -120f, 0f)
        });
        Assert.Equal("pull_mid", landed.NodeId);
    }

    [Fact]
    public void WipeRecoveryWalks18YalmsToLiveShortcutWithoutSelfCancelling()
    {
        var port = new StubFlowPort();
        var start = new DutyFlowNode { Id = "pull_1", Position = new DutyFlowVector3(0f, 300f, 0f) };
        var warp = new DutyFlowNode { Id = "warp_1", Kind = DutyFlowNodeKind.Transition, Position = new DutyFlowVector3(30f, 300f, 0f), ExpectedDestination = new DutyFlowVector3(0f, -120f, 0f) };
        var mid = new DutyFlowNode { Id = "pull_mid", Position = new DutyFlowVector3(0f, -120f, 0f) };
        var boss2 = new DutyFlowNode { Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 16774u, Position = new DutyFlowVector3(20f, -120f, 0f), WaitForParty = false };

        var engine = StartEngine(port, new Vector3(0f, -120f, 0f), start, warp, mid, boss2);
        Assert.True(engine.JumpToNode(3, new Vector3(20f, -120f, 0f), 1f));
        engine.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(20f, -120f, 0f) });
        engine.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsDead = true, PlayerPosition = new Vector3(20f, -120f, 0f) });

        // 捷径距复活点 18y（位于 12..25y 区间）：步行超过 12y 前绝不得提前判为已传送并退回 node 0。
        var farShortcut = new DutyFlowActor { GameObjectId = 802UL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut, IsInteractable = true, Position = new Vector3(18f, 300f, 0f) };

        var walk1 = engine.Tick(new DutyFlowContext { NowSec = 5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 300f, 0f), NearbyActors = new[] { farShortcut } });
        Assert.True(walk1.MoveRequest.IsActive);
        Assert.Equal(new Vector3(18f, 300f, 0f), walk1.MoveRequest.TargetPosition);

        // 走到 13y（距起点已超 12y）：仍须继续走向 18y 处的捷径。
        var walk2 = engine.Tick(new DutyFlowContext { NowSec = 7f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(13f, 300f, 0f), NearbyActors = new[] { farShortcut } });
        Assert.True(walk2.MoveRequest.IsActive);
        Assert.Equal(new Vector3(18f, 300f, 0f), walk2.MoveRequest.TargetPosition);
        Assert.Equal("boss_2", walk2.NodeId);
        Assert.Empty(port.InteractCalls);

        // 到达捷径交互距离 -> 停步 0.25s -> 交互提交 -> 传送落地至 Y=-120 并重锚至 pull_mid。
        engine.Tick(new DutyFlowContext { NowSec = 8f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(16f, 300f, 0f), NearbyActors = new[] { farShortcut } });
        var interacted = engine.Tick(new DutyFlowContext { NowSec = 8.4f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(16f, 300f, 0f), NearbyActors = new[] { farShortcut } });
        Assert.Equal(DutyFlowState.WaitingTransition, interacted.State);
        Assert.Contains(port.InteractCalls, c => c.ObjectId == 802UL && c.Kind == DutyInteractableKind.Shortcut);

        var landed = engine.Tick(new DutyFlowContext { NowSec = 10f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(-10f, -120f, 0f) });
        Assert.Equal("pull_mid", landed.NodeId);
    }

    [Fact]
    public void InteractTargetAndRepairNpcIgnoreObjectsOnOtherFloors()
    {
        var port = new StubFlowPort();
        var door = new DutyFlowNode
        {
            Id = "door", Kind = DutyFlowNodeKind.Interactable, DataId = 2001000u,
            Position = new DutyFlowVector3(0f, 0f, 0f), MaxInteractDistanceYalms = 3.5f, SearchRadiusYalms = 15f
        };
        var next = new DutyFlowNode { Id = "next", Position = new DutyFlowVector3(10f, 0f, 0f) };
        var engine = StartEngine(port, new Vector3(0f, 0f, 0f), door, next);

        var upperFloor = new DutyFlowActor { GameObjectId = 10UL, DataId = 2001000u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(0f, 12f, 0f) };
        var sameFloor = new DutyFlowActor { GameObjectId = 11UL, DataId = 2001000u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(2f, 0.5f, 0f) };

        engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 0f, 0f),
            NearbyActors = new[] { upperFloor, sameFloor }
        });
        Assert.Equal(11UL, Assert.Single(port.InteractCalls).ObjectId);

        var prepPort = new StubPrepPort { Durability = new DutyDurabilitySnapshot(12, 10, 4, false) };
        var planner = new PrepAndRecoveryPlanner(prepPort);
        var opts = new DutyPrepOptions { RepairMode = DutyRepairMode.NpcRepair, RepairNpcSearchRangeYalms = 25f };
        planner.BeginPrep(opts);
        var ctx0 = new DutyFlowContext { NowSec = 0f, PlayerPosition = new Vector3(0f, 0f, 0f) };
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, planner.Tick(in ctx0, opts, default).State);

        var upperMender = new DutyFlowActor { GameObjectId = 20UL, Kind = DutyFlowActorKind.Npc, IsRepairNpc = true, IsInteractable = true, Position = new Vector3(1f, 12f, 0f) };
        var ctx1 = new DutyFlowContext { NowSec = 1f, PlayerPosition = new Vector3(0f, 0f, 0f), NearbyActors = new[] { upperMender } };
        var waitStatus = planner.Tick(in ctx1, opts, default);
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, waitStatus.State);
        Assert.False(waitStatus.MoveRequest.IsActive);
        Assert.Equal(0UL, waitStatus.TargetRepairNpcGameObjectId);
    }

    [Fact]
    public void StuckWatchdogPausesWhenMovementIsBlockedExternally()
    {
        var engine = StartEngine(
            new StubFlowPort(),
            new Vector3(0f, 1f, 0f),
            new DutyFlowNode { Id = "far", Position = new DutyFlowVector3(40f, 1f, 0f) });

        for (var t = 0f; t <= 12f; t += 0.5f)
        {
            var step = engine.Tick(new DutyFlowContext
            {
                NowSec = t, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
                PlayerPosition = new Vector3(0f, 1f, 0f),
                IsMovementBlockedExternally = true
            });
            Assert.True(step.MoveRequest.IsActive);
            Assert.Equal(StuckRecoveryStage.Normal, step.StuckDecision.Stage);
            Assert.False(step.MoveRequest.ShouldReplan);
            Assert.False(step.MoveRequest.ShouldJump);
        }
    }

    [Fact]
    public void TransportInteractableYesNoResumeRetryAndAnswerOpenDialogFailExplicitly()
    {
        // 1) ResumeWithDocument + IsYesNoOpen=true 后进入等待传送态，不重复交互。
        var port = new StubFlowPort { OnYesNo = _ => DutyFlowPortResult.Succeeded };
        var lift = new DutyFlowNode
        {
            Id = "lift_yesno", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Lift,
            DataId = 2013731u, RequiresYesNo = true, Position = new DutyFlowVector3(0f, 1f, 0f),
            ExpectedDestination = new DutyFlowVector3(0f, 50f, 0f), TransitionMinDisplacementYalms = 12f
        };
        var next = new DutyFlowNode { Id = "after", Position = new DutyFlowVector3(10f, 50f, 0f) };
        var doc = new DutyFlowDocument { TerritoryId = 1208u, DutyKey = "lift_resume", Nodes = [lift, next] };
        var liftActor = new DutyFlowActor { GameObjectId = 70UL, DataId = 2013731u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(0f, 1f, 0f) };

        var engine = new DutyFlowEngine(port);
        var resumeCtx = new DutyFlowContext { NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsYesNoOpen = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { liftActor } };
        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, 0, in resumeCtx).IsValid);

        var confirmStep = engine.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsYesNoOpen = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { liftActor } });
        Assert.Equal(DutyFlowState.WaitingTransition, confirmStep.State);
        var nextPoll = engine.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { liftActor } });
        Assert.Equal(DutyFlowState.WaitingTransition, nextPoll.State);
        Assert.Empty(port.InteractCalls);

        // 2) PollYesNoConfirmation 重试保留 DutyInteractableKind.Lift 且在 TryInteract Failed 时立即失败。
        var retryCalls = 0;
        var retryPort = new StubFlowPort
        {
            OnYesNo = _ => DutyFlowPortResult.Waiting(),
            OnInteract = (_, _, _) => ++retryCalls == 1 ? DutyFlowPortResult.Succeeded : DutyFlowPortResult.Failed("InteractBroken")
        };
        var retryEngine = StartEngine(retryPort, new Vector3(0f, 1f, 0f), lift, next);
        retryEngine.Tick(new DutyFlowContext { NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { liftActor } });
        var failedRetry = retryEngine.Tick(new DutyFlowContext { NowSec = 4.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { liftActor } });
        Assert.Equal(DutyFlowState.Failed, failedRetry.State);
        Assert.Equal(2, retryPort.InteractCalls.Count);
        Assert.All(retryPort.InteractCalls, c => Assert.Equal(DutyInteractableKind.Lift, c.Kind));

        // 3) AnswerOpenDialog 在 TryConfirmSelectYesNo Failed 时显式失败，不再静默空转到超时。
        var dialogFailPort = new StubFlowPort { OnYesNo = _ => DutyFlowPortResult.Failed("YesNo handler unavailable") };
        var door = new DutyFlowNode { Id = "door", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Door, DataId = 5u, Position = new DutyFlowVector3(0f, 1f, 0f) };
        var doorActor = new DutyFlowActor { GameObjectId = 80UL, DataId = 5u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(0f, 1f, 0f) };
        var dialogFailEngine = StartEngine(dialogFailPort, new Vector3(0f, 1f, 0f), door, next);
        dialogFailEngine.Tick(new DutyFlowContext { NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { doorActor } });
        var dialogFailed = dialogFailEngine.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsYesNoOpen = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { doorActor } });
        Assert.Equal(DutyFlowState.Failed, dialogFailed.State);
        Assert.Equal(DutyFlowFailureReason.YesNoHandlerUnavailable, dialogFailed.FailureReason);
    }

    [Fact]
    public void TransitionAndPostFlowCompletionTimeoutsPauseDuringLoadingAndCutscene()
    {
        var warp = new DutyFlowNode
        {
            Id = "warp", Kind = DutyFlowNodeKind.Transition, DataId = 0u,
            Position = new DutyFlowVector3(0f, 1f, 0f),
            ExpectedDestination = new DutyFlowVector3(0f, 100f, 0f),
            TransitionTimeoutSec = 10f
        };
        var next = new DutyFlowNode { Id = "next", Position = new DutyFlowVector3(10f, 100f, 0f) };
        var engine = StartEngine(new StubFlowPort(), new Vector3(0f, 1f, 0f), warp, next);

        engine.Tick(new DutyFlowContext { NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f) });
        for (var t = 2f; t <= 35f; t += 1f)
        {
            var loading = engine.Tick(new DutyFlowContext { NowSec = t, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsBetweenAreas = true, PlayerPosition = new Vector3(0f, 1f, 0f) });
            Assert.Equal(DutyFlowState.WaitingTransition, loading.State);
        }

        var landed = engine.Tick(new DutyFlowContext { NowSec = 36f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsBetweenAreas = false, PlayerPosition = new Vector3(0f, 100f, 0f) });
        Assert.Equal("next", landed.NodeId);

        // DutyCycleOrchestrator 节点全部完成后若处于过场动画，60s 通关确认超时暂停。
        var catalog = new DutyFlowCatalog();
        var flowEngine = new DutyFlowEngine(new StubFlowPort());
        var orch = new DutyCycleOrchestrator(catalog, new StubCyclePort(), new PrepAndRecoveryPlanner(new StubPrepPort()), flowEngine);
        var singleDoc = new DutyFlowDocument { TerritoryId = 1208u, ContentFinderConditionId = 825u, DutyKey = "cs_test", Nodes = [new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 1f, 0f) }] };
        var startCtx = new DutyFlowContext { NowSec = 0f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f) };
        Assert.True(orch.StartInDutyAtNode(singleDoc, 0, in startCtx).IsValid);

        // 完成唯一节点，确认状态机已进入 Completed 且 60s 通关确认超时已启动。
        orch.Tick(new DutyCycleContext { PlayerLevel = 99, FlowContext = startCtx with { NowSec = 1f } });
        Assert.Equal(DutyFlowState.Completed, flowEngine.State);

        // 过场动画期间即使超过 60s，仍保持 RunningDuty。
        for (var t = 2f; t <= 90f; t += 5f)
        {
            var st = orch.Tick(new DutyCycleContext { PlayerLevel = 99, FlowContext = startCtx with { NowSec = t, IsCutscene = true } });
            Assert.Equal(DutyCycleState.RunningDuty, st.State);
        }

        // 结束过场动画后计时器恢复：推进超过 60s 后应触发通关确认超时/退出。
        var resumed = orch.Tick(new DutyCycleContext { PlayerLevel = 99, FlowContext = startCtx with { NowSec = 91f, IsCutscene = false } });
        Assert.Equal(DutyCycleState.RunningDuty, resumed.State);

        DutyCycleStepResult afterTimeout = resumed;
        for (var t = 95f; t <= 165f; t += 5f)
        {
            afterTimeout = orch.Tick(new DutyCycleContext { PlayerLevel = 99, FlowContext = startCtx with { NowSec = t, IsCutscene = false } });
            if (afterTimeout.State != DutyCycleState.RunningDuty)
                break;
        }
        Assert.NotEqual(DutyCycleState.RunningDuty, afterTimeout.State);
    }

    [Fact]
    public void ShortcutAndTransitionHoldForCombatWaitForMissingDataIdAndConfirmYesNo()
    {
        var port = new StubFlowPort { OnYesNo = _ => DutyFlowPortResult.Succeeded };
        var trans = new DutyFlowNode
        {
            Id = "portal_1", Kind = DutyFlowNodeKind.Transition, DataId = 2013001u,
            RequiresYesNo = true, AllowInCombat = false,
            Position = new DutyFlowVector3(0f, 1f, 0f),
            ExpectedDestination = new DutyFlowVector3(0f, 50f, 0f),
            TransitionTimeoutSec = 15f
        };
        var next = new DutyFlowNode { Id = "after", Position = new DutyFlowVector3(10f, 50f, 0f) };
        var engine = StartEngine(port, new Vector3(0f, 1f, 0f), trans, next);

        // 战斗中保持 CombatHold 而非挂起自动选敌空等转场。
        var combatHold = engine.Tick(new DutyFlowContext { NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true, PlayerPosition = new Vector3(0f, 1f, 0f) });
        Assert.Equal(DutyFlowState.CombatHold, combatHold.State);

        // 脱战但 DataId 物件尚未刷出：等待物件出现，不得无交互直接进入转场轮询。
        var waitingActor = engine.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f) });
        Assert.Equal(DutyFlowState.WaitingTransition, waitingActor.State);
        Assert.Empty(port.InteractCalls);

        // 物件出现后交互并确认 YesNo，随后落地推进。
        var portalActor = new DutyFlowActor { GameObjectId = 900UL, DataId = 2013001u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(0f, 1f, 0f) };
        engine.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { portalActor } });
        Assert.Single(port.InteractCalls);

        var done = engine.Tick(new DutyFlowContext { NowSec = 4f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 50f, 0f) });
        Assert.Equal("after", done.NodeId);
    }

    [Fact]
    public void PrepPlannerEnforcesSpawnGraceInventoryWaitAndWaitingTimeouts()
    {
        // 1) CheckingDurability 在 EquippedItemCount==0 时等待背包加载，不跳过修理；加载后识别低耐久进入修理。
        var port = new StubPrepPort { Durability = default, ConfirmRepair = true };
        var planner = new PrepAndRecoveryPlanner(port);
        var opts = new DutyPrepOptions { RepairMode = DutyRepairMode.NpcRepair, RepairNpcSearchRangeYalms = 25f };
        planner.BeginPrep(opts);
        Assert.Equal(DutyPrepState.CheckingDurability, planner.Tick(new DutyFlowContext { NowSec = 0f }, opts, default).State);
        Assert.Equal(DutyPrepState.CheckingDurability, planner.Tick(new DutyFlowContext { NowSec = 1f }, opts, default).State);

        port.Durability = new DutyDurabilitySnapshot(12, 10, 4, false);
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, planner.Tick(new DutyFlowContext { NowSec = 2f }, opts, default).State);

        // 2) ApproachingRepairNpc 给予刷出宽限，t=4s（距开始 2s < 3.5s）仍等待而非首帧报 RepairNpcNotFound；超过 3.5s 后明确失败。
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, planner.Tick(new DutyFlowContext { NowSec = 3f }, opts, default).State);
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, planner.Tick(new DutyFlowContext { NowSec = 5f }, opts, default).State);
        var notFound = planner.Tick(new DutyFlowContext { NowSec = 7f }, opts, default);
        Assert.Equal(DutyPrepState.Failed, notFound.State);
        Assert.Equal(DutyPrepFailureReason.RepairNpcNotFound, notFound.FailureReason);

        // 3) EquippingRecommended / SelfRepairing / ExtractingMateria 持续 Waiting 时全部按超时收敛，不死循环。
        var stuckEquipPort = new StubPrepPort { OnEquip = () => DutyFlowPortResult.Waiting("busy"), Durability = new DutyDurabilitySnapshot(12, 100, 0, false) };
        var equipPlanner = new PrepAndRecoveryPlanner(stuckEquipPort);
        var equipOpts = new DutyPrepOptions { AutoEquipRecommendedGear = true, RepairMode = DutyRepairMode.Disabled };
        equipPlanner.BeginPrep(equipOpts);
        Assert.Equal(DutyPrepState.EquippingRecommended, equipPlanner.Tick(new DutyFlowContext { NowSec = 0f }, equipOpts, default).State);
        Assert.Equal(DutyPrepState.CheckingDurability, equipPlanner.Tick(new DutyFlowContext { NowSec = 11f }, equipOpts, default).State);

        var stuckSelfRepairPort = new StubPrepPort { OnSelfRepair = () => DutyFlowPortResult.Waiting("busy"), Durability = new DutyDurabilitySnapshot(12, 10, 4, true) };
        var repairPlanner = new PrepAndRecoveryPlanner(stuckSelfRepairPort);
        var repairOpts = new DutyPrepOptions { RepairMode = DutyRepairMode.SelfDarkMatter };
        repairPlanner.BeginPrep(repairOpts);
        repairPlanner.Tick(new DutyFlowContext { NowSec = 0f }, repairOpts, default);
        repairPlanner.Tick(new DutyFlowContext { NowSec = 1f }, repairOpts, default);
        var repairTimeout = repairPlanner.Tick(new DutyFlowContext { NowSec = 12f }, repairOpts, default);
        Assert.Equal(DutyPrepState.Failed, repairTimeout.State);
        Assert.Equal(DutyPrepFailureReason.SelfRepairFailed, repairTimeout.FailureReason);

        var stuckMateriaPort = new StubPrepPort { HasMateria = true, OnExtractMateria = () => DutyFlowPortResult.Waiting("busy"), Durability = new DutyDurabilitySnapshot(12, 100, 0, false) };
        var materiaPlanner = new PrepAndRecoveryPlanner(stuckMateriaPort);
        var materiaOpts = new DutyPrepOptions { RepairMode = DutyRepairMode.Disabled, AutoExtractMateria = true, MateriaConfirmTimeoutSec = 5f };
        materiaPlanner.BeginPrep(materiaOpts);
        materiaPlanner.Tick(new DutyFlowContext { NowSec = 0f }, materiaOpts, default);
        materiaPlanner.Tick(new DutyFlowContext { NowSec = 1f }, materiaOpts, default);
        var materiaTimeout = materiaPlanner.Tick(new DutyFlowContext { NowSec = 7f }, materiaOpts, default);
        Assert.Equal(DutyPrepState.Failed, materiaTimeout.State);
        Assert.Equal(DutyPrepFailureReason.MateriaExtractFailed, materiaTimeout.FailureReason);
    }

    private static DutyFlowCatalog LoadDutySubset(params int[] territories)
    {
        var packDir = Path.GetDirectoryName(FindRepoDutiesDirectory())!;
        Assert.True(AEAssist4.ContentPacks.ContentPackLocator.TryCreate(packDir, out var resolver));
        var dir = Directory.CreateTempSubdirectory("ae4-leveling-");
        try
        {
            foreach (var territory in territories)
            {
                Assert.True(
                    resolver.TryResolveFlowByTerritory((uint)territory, out var resolved)
                    && !string.IsNullOrWhiteSpace(resolved.AbsolutePath),
                    $"Official pack flow missing for territory {territory}");
                File.Copy(resolved.AbsolutePath!, Path.Combine(dir.FullName, $"{territory}.flow.json"));
            }

            var catalog = new DutyFlowCatalog();
            Assert.Equal(territories.Length, catalog.LoadFromDirectory(dir.FullName));
            return catalog;
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void AutoByLevelAllowsHalataliAtLevelTwenty()
    {
        // 日影地尚无随包流程，仅用真实副本信息和一个占位节点验证选本。
        var dir = Directory.CreateTempSubdirectory("ae4-halatali-");
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "1245.flow.json"), """
                {
                  "schemaVersion": 1, "territoryId": 1245, "contentFinderConditionId": 7,
                  "dutyKey": "d_w1d2_1245", "minLevel": 20, "supportsDutyFinder": true,
                  "nodes": [{ "id": "start", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 } }]
                }
                """);
            var catalog = new DutyFlowCatalog();
            Assert.Equal(1, catalog.LoadFromDirectory(dir.FullName));
            var port = new StubCyclePort();
            var orch = new DutyCycleOrchestrator(catalog, port,
                new PrepAndRecoveryPlanner(new StubPrepPort()), new DutyFlowEngine(new StubFlowPort()));
            var plan = new DutyCyclePlan { EntryMode = DutyEntryMode.DutyFinder };
            Assert.False(orch.TrySelectDutyForLevel(plan, 20, out _, out _));
            port.LevelingDungeons.Add(7);
            Assert.True(orch.TrySelectDutyForLevel(plan, 20, out _, out var conditionId));
            Assert.Equal(7u, conditionId);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void AutoByLevelFiltersLevelingDutiesButKeepsPortaDecumanaAndManualSelection()
    {
        var catalog = LoadDutySubset(1042, 1047, 1048, 1062, 1367, 1144, 822, 884, 1193, 1195);
        var orch = new DutyCycleOrchestrator(catalog, new StubCyclePort { LevelingDungeons = { 11, 235, 241, 659, 824 } },
            new PrepAndRecoveryPlanner(new StubPrepPort()), new DutyFlowEngine(new StubFlowPort()));
        var plan = new DutyCyclePlan { EntryMode = DutyEntryMode.DutySupport };
        uint Select(byte level)
        {
            Assert.True(orch.TrySelectDutyForLevel(plan, level, out var doc, out _));
            return doc.TerritoryId;
        }

        Assert.Equal(1042u, Select(44)); // 跳过迦楼罗讨伐战。
        Assert.Equal(1048u, Select(50)); // 保留究极神兵，跳过披雪大冰壁。
        Assert.Equal(1048u, Select(66)); // 跳过紫水宫。
        Assert.Equal(1144u, Select(67)); // 多玛王城恢复可选。
        Assert.Equal(822u, Select(80)); // 跳过宇宙宫。
        // 等级段指定艳翼蛇鸟歼灭战时，自动模式仍回退到同级沃刻佐莫山。
        plan.LevelBandRules.Add(new DutyLevelBandRule { MinLevel = 93, MaxLevel = 100, TerritoryId = 1195 });
        Assert.Equal(1193u, Select(93));
        Assert.False(orch.TrySelectDutyForLevel(plan, 100, 0, null, out _, out _, out var detail));
        Assert.NotEmpty(detail);
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = 1195;
        Assert.Equal(1195u, Select(100));
    }

    [Fact]
    public void AutoByLevelFinishesAtCapWithoutQueueing()
    {
        var port = new StubCyclePort();
        var orch = new DutyCycleOrchestrator(new DutyFlowCatalog(), port,
            new PrepAndRecoveryPlanner(new StubPrepPort()), new DutyFlowEngine(new StubFlowPort()));
        var plan = new DutyCyclePlan { TargetRunCount = 0 };
        orch.Start(plan, 0f);
        var capped = new DutyCycleContext { PlayerLevel = 100, FlowContext = new DutyFlowContext { NowSec = 1f } };
        Assert.Equal(DutyCycleState.Finished, orch.Tick(capped).State);
        Assert.Equal(0, orch.CompletedRuns);
        Assert.Equal(0, port.QueueCalls);
    }

    [Fact]
    public void ReachingCapInsideDutyFinishesUnlimitedCycleAfterExit()
    {
        var catalog = LoadDutySubset(1208);
        Assert.True(catalog.TryGetByTerritory(1208u, out var doc));
        var orch = new DutyCycleOrchestrator(catalog, new StubCyclePort(),
            new PrepAndRecoveryPlanner(new StubPrepPort()), new DutyFlowEngine(new StubFlowPort()));
        var inside = new DutyFlowContext { TerritoryId = 1208u, InDuty = true, IsDutyStarted = true };
        orch.Start(new DutyCyclePlan { TargetRunCount = 0 }, 0f);
        Assert.True(orch.StartInDutyAtNode(doc, 0, in inside).IsValid);
        var capped = new DutyCycleContext { PlayerLevel = 100, FlowContext = inside with { NowSec = 1f } };
        Assert.Equal(DutyCycleState.RunningDuty, orch.Tick(capped).State);
        Assert.Equal(DutyCycleState.PostDutyLooting, orch.Tick(capped with
        {
            FlowContext = inside with { NowSec = 2f, IsDutyOver = true }
        }).State);
        var exited = orch.Tick(capped with { FlowContext = new DutyFlowContext { NowSec = 3f } });
        Assert.Equal(1, exited.CompletedRuns);
        Assert.Equal(0, exited.TargetRuns);
        Assert.Equal(DutyCycleState.Finished, exited.State);
    }

    [Fact]
    public void AutoByLevelSkipsDutiesAbovePlayerItemLevel()
    {
        var catalog = LoadDutySubset(978, 1208);
        var orch = new DutyCycleOrchestrator(catalog, new StubCyclePort { LevelingDungeons = { 786, 825 } },
            new PrepAndRecoveryPlanner(new StubPrepPort()), new DutyFlowEngine(new StubFlowPort()));
        var plan = new DutyCyclePlan { EntryMode = DutyEntryMode.DutySupport };
        // ContentFinderCondition.ItemLevelRequired：寻因星晶镜 520，创生设施 650。
        static int Required(uint cfc) => cfc switch { 786 => 520, 825 => 650, _ => throw new ArgumentOutOfRangeException(nameof(cfc)) };

        Assert.True(orch.TrySelectDutyForLevel(plan, 99, 649, Required, out var selected, out _));
        Assert.Equal(978u, selected.TerritoryId);
        Assert.True(orch.TrySelectDutyForLevel(plan, 99, 650, Required, out selected, out _));
        Assert.Equal(1208u, selected.TerritoryId);
        Assert.True(orch.TrySelectDutyForLevel(plan, 99, 0, Required, out selected, out _));
        Assert.Equal(1208u, selected.TerritoryId);
        Assert.False(orch.TrySelectDutyForLevel(plan, 99, 519, Required, out _, out _));
    }

    [Fact]
    public void OrchestratorThrottlesConfirmHandlesWithdrawalResetsOnStopAndTieBreaksDeterministically()
    {
        var tempDir = Directory.CreateTempSubdirectory("ae4-df-orch-").FullName;
        try
        {
            // 仅用合成编号验证同级排序：文件名字典序与区域编号大小相反。
            foreach (var id in new[] { 90001u, 100001u })
            {
                var doc = new DutyFlowDocument
                {
                    TerritoryId = id, ContentFinderConditionId = id, DutyKey = $"sort_{id}", MinLevel = 89,
                    Nodes = [new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 1f, 0f) }]
                };
                File.WriteAllText(Path.Combine(tempDir, $"{id}.flow.json"), JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument));
            }

            var catalog = new DutyFlowCatalog();
            Assert.Equal(2, catalog.LoadFromDirectory(tempDir));

            var cyclePort = new StubCyclePort { QueueState = FlowQueueState.ConfirmOpen, LevelingDungeons = { 90001, 100001 } };
            var prepPlanner = new PrepAndRecoveryPlanner(new StubPrepPort { Durability = new DutyDurabilitySnapshot(12, 100, 0, false) });
            var orch = new DutyCycleOrchestrator(catalog, cyclePort, prepPlanner, new DutyFlowEngine(new StubFlowPort()));

            var plan = new DutyCyclePlan { EntryMode = DutyEntryMode.DutySupport, TargetRunCount = 2, PrepOptions = new DutyPrepOptions { RepairMode = DutyRepairMode.Disabled } };
            Assert.True(orch.TrySelectDutyForLevel(plan, playerLevel: 90, out var selected, out _));
            Assert.Equal(100001u, selected.TerritoryId);

            // ConfirmDutyEntry 0.5s 节流：连续多帧在 0.1s 内只调用 1 次。
            orch.Start(plan, nowSec: 0f);
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 0.1f } }); // Selecting -> Preparing
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 0.2f } }); // Preparing -> Maintaining -> Completed?
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 0.3f } }); // Queueing
            for (var i = 0; i < 10; i++)
                orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 1.0f + (i * 0.02f) } });
            Assert.Equal(1, cyclePort.ConfirmCalls);

            // 确认成功后进入 EnteringDuty；他人取消确认变成 Queued 立即退回 WaitingForMatch。
            cyclePort.OnConfirm = () => DutyFlowPortResult.Succeeded;
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 2.0f } });
            Assert.Equal(DutyCycleState.EnteringDuty, orch.State);

            cyclePort.QueueState = FlowQueueState.Queued;
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 2.5f } });
            Assert.Equal(DutyCycleState.WaitingForMatch, orch.State);

            // 进入 EnteringDuty 后队列变为 Idle 且未切图：5s 宽限后切回 Queueing（不必等 60s）。
            cyclePort.QueueState = FlowQueueState.Entering;
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 3.0f } });
            Assert.Equal(DutyCycleState.EnteringDuty, orch.State);
            cyclePort.QueueState = FlowQueueState.Idle;
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 4.0f } });
            Assert.Equal(DutyCycleState.EnteringDuty, orch.State);
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 9.5f } });
            Assert.Equal(DutyCycleState.Queueing, orch.State);

            // Stop() 彻底清零轮次与计时，防止 StartInDutyAtNode 继承陈旧计数。
            orch.Stop();
            Assert.Equal(0, orch.CompletedRuns);
            Assert.Equal(0, orch.GetDebugSnapshot(Vector3.Zero, 10f).ConsecutiveAbortedRuns);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void BossArenaAndWaitClearSuspendAutoTargetAndRecorderRequiresIsBoss()
    {
        var port = new StubFlowPort();
        var door = new DutyFlowNode { Id = "door", Kind = DutyFlowNodeKind.Interactable, DataId = 5u, Position = new DutyFlowVector3(0f, 1f, 0f) };
        var boss = new DutyFlowNode { Id = "boss", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 16773u, Position = new DutyFlowVector3(20f, 1f, 0f), WaitForParty = false };
        var wait = new DutyFlowNode { Id = "wait", Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.OutOfCombat, Position = new DutyFlowVector3(20f, 1f, 0f) };
        var engine = StartEngine(port, new Vector3(0f, 1f, 0f), door, boss, wait);
        var doorActor = new DutyFlowActor { GameObjectId = 1UL, DataId = 5u, Kind = DutyFlowActorKind.Interactable, IsInteractable = true, Position = new Vector3(0f, 1f, 0f) };

        // 交互时挂起自动选敌，推进至 BossArena 接近阶段必须恢复 suspendAutoTarget=false。
        engine.Tick(new DutyFlowContext { NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { doorActor } });
        Assert.True(port.CombatStates[^1].SuspendAutoTarget);
        engine.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f) });
        engine.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(5f, 1f, 0f) });
        Assert.False(port.CombatStates[^1].SuspendAutoTarget);

        // DutyFlowRecorder 不把普通小怪（IsBoss=false）记录成 BossArena，仅记录 IsBoss=true 的首领。
        var recorder = new DutyFlowRecorder(new AEAssist4.Framework.Services.Clock());
        recorder.Start(1208u, 825u, "rec", "rec", 99, new Vector3(0f, 1f, 0f));
        var trash = new DutyFlowActor { GameObjectId = 10UL, DataId = 555u, Kind = DutyFlowActorKind.Enemy, IsBoss = false, InCombat = true, Position = new Vector3(2f, 1f, 0f) };
        var realBoss = new DutyFlowActor { GameObjectId = 11UL, DataId = 16773u, Kind = DutyFlowActorKind.Enemy, IsBoss = true, InCombat = true, Position = new Vector3(2f, 1f, 0f) };

        recorder.UpdateFrame(new DutyFlowWorldState(1208u, true, true, false, true, false, false, 1UL, 99, DutyFlowRoleCategory.Caster, new Vector3(0f, 1f, 0f), null), [trash], false);
        recorder.UpdateFrame(new DutyFlowWorldState(1208u, true, true, false, false, false, false, 1UL, 99, DutyFlowRoleCategory.Caster, new Vector3(0f, 1f, 0f), null), [trash with { IsDead = true, InCombat = false }], false);
        Assert.DoesNotContain(recorder.Nodes, n => n.Kind == DutyFlowNodeKind.BossArena);

        recorder.UpdateFrame(new DutyFlowWorldState(1208u, true, true, false, true, false, false, 1UL, 99, DutyFlowRoleCategory.Caster, new Vector3(0f, 1f, 0f), null), [realBoss], false);
        recorder.UpdateFrame(new DutyFlowWorldState(1208u, true, true, false, false, false, false, 1UL, 99, DutyFlowRoleCategory.Caster, new Vector3(0f, 1f, 0f), null), [realBoss with { IsDead = true, InCombat = false }], false);
        Assert.Contains(recorder.Nodes, n => n.Kind == DutyFlowNodeKind.BossArena && n.PrimaryBossDataId == 16773u);
    }

    [Fact]
    public void DutyFlowCatalogSnapshotsErrorsAndOnlyFlagsChangedWhenEffectiveDocsChange()
    {
        var tempDir = Directory.CreateTempSubdirectory("ae4-df-cat-").FullName;
        try
        {
            var filePath = Path.Combine(tempDir, "1208.flow.json");
            var doc = new DutyFlowDocument { TerritoryId = 1208u, ContentFinderConditionId = 825u, DutyKey = "d1208", Nodes = [new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 1f, 0f) }] };
            File.WriteAllText(filePath, JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument));

            var catalog = new DutyFlowCatalog();
            Assert.Equal(1, catalog.LoadFromDirectory(tempDir));

            // 写入损坏 JSON 且保留旧合法文档：有效文档集未变化，Changed 必须为 false，且 Errors 快照不随 Clear 变动。
            File.WriteAllText(filePath, "{ broken json");
            Assert.False(catalog.TryReloadAtomic(out var brokenRes, keepLastValidOnError: true));
            Assert.False(brokenRes.Changed);
            Assert.Equal(1, brokenRes.ErrorCount);
            Assert.Single(brokenRes.Errors);

            catalog.Clear();
            Assert.Single(brokenRes.Errors);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void DutyFlowServiceClearsStaleStateInTownExpiresMissedFramesAndTriggersSprint()
    {
        var flowsDir = Directory.CreateTempSubdirectory("ae4-df-svc-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(flowsDir, "1208.flow.json"), """
                {
                  "schemaVersion": 1, "territoryId": 1208, "contentFinderConditionId": 825, "dutyKey": "d05origenics",
                  "minLevel": 99, "partySize": 4,
                  "nodes": [
                    { "id": "far_pull", "kind": "PullAnchor", "position": { "x": 40, "y": 1, "z": 0 } }
                  ]
                }
                """);

            var world = new SimulatedCombatWorld();
            world.Declare(SimulatedActionSpec.Ogcd(SharedCombatFacts.SprintActionId, recastMs: 60_000f, animationLockMs: 600f));
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            config.DutyFlow.CustomFlowsDirectory = flowsDir;
            services.AddSingleton(config);
            using var provider = services.BuildServiceProvider();

            var routine = provider.GetRequiredService<CombatRoutineService>();
            var duty = provider.GetRequiredService<DutyFlowService>();

            world.SetHeader(1208u, 1);
            world.SetPlayer(world.Player with { Job = JobId.Warrior, Role = JobRole.Tank, PositionYalms = new Vector3(0f, 1f, 0f) });
            world.SetEncounter(default(EncounterSnapshot) with { TerritoryId = 1208u, DutyState = DutyState.InProgress, IsDutyStarted = true, InCombat = false });

            duty.StartCycle();
            for (var i = 0; i < 3; i++)
            {
                world.Advance(100);
                routine.ProcessFrame(
                    provider.GetRequiredService<CombatRoutineHotkeys>(),
                    provider.GetRequiredService<TimelineInterpreter>(),
                    provider.GetRequiredService<IBindingDispatcher>());
                ((IFrameworkUpdate)duty).OnFrameworkUpdate();
            }

            Assert.True(duty.LastInDuty);
            Assert.True(duty.LatestMacroRequest.IsActive);
            Assert.True(duty.LatestRequestSprint);
            // 长距跑图触发冲刺（ActionId 3）并进入冷却。
            Assert.True(provider.GetRequiredService<IMemApiAction>().GetCooldownMs(SharedCombatFacts.SprintActionId) > 0f);

            // 连续 3 帧未产出新战斗帧后，旧宏观移动请求必须自动过期清空。
            for (var i = 0; i < 3; i++)
                ((IFrameworkUpdate)duty).OnFrameworkUpdate();
            Assert.False(duty.LatestMacroRequest.IsActive);
            Assert.False(duty.LatestRequestSprint);

            // 停止并离开副本回城后，LastInDuty 立刻为 false，且 ReloadAndResume 不得在主城启动旧副本流程。
            duty.StopCycle();
            world.SetHeader(132u, 2);
            world.SetEncounter(default(EncounterSnapshot) with { TerritoryId = 132u, DutyState = DutyState.None, IsDutyStarted = null });
            Assert.False(duty.LastInDuty);
            Assert.True(duty.ReloadAndResume(DutyFlowResumeMode.NearestValidNode, -1, out var feedback));
            Assert.Contains("not in duty", feedback, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(DutyCycleState.Stopped, duty.CycleState);
        }
        finally
        {
            Directory.Delete(flowsDir, recursive: true);
        }
    }

    [Fact]
    public void AbortCycleFollowedByReloadAndResumePreservesNonMeleeRoleAndLiveDutyState()
    {
        var flowsDir = Directory.CreateTempSubdirectory("ae4-df-abort-resume-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(flowsDir, "1208.flow.json"), """
                {
                  "schemaVersion": 1, "territoryId": 1208, "contentFinderConditionId": 825, "dutyKey": "d05origenics",
                  "minLevel": 99, "partySize": 4,
                  "nodes": [
                    { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 10, "y": 1, "z": 0 } },
                    { "id": "pull_2", "kind": "PullAnchor", "position": { "x": 40, "y": 1, "z": 0 } }
                  ]
                }
                """);

            var world = new SimulatedCombatWorld();
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            config.DutyFlow.CustomFlowsDirectory = flowsDir;
            services.AddSingleton(config);
            using var provider = services.BuildServiceProvider();

            var duty = provider.GetRequiredService<DutyFlowService>();
            var engine = provider.GetRequiredService<DutyFlowEngine>();

            // 以法系召唤师（JobId.Summoner）在副本战斗中调用 AbortCycle 后直接 ReloadAndResume（此时 _hasWorldState == false）。
            world.SetHeader(1208u, 1);
            world.SetPlayer(world.Player with { Job = JobId.Summoner, Role = JobRole.RangedDps, PositionYalms = new Vector3(38f, 1f, 0f) });
            world.SetEncounter(default(EncounterSnapshot) with { TerritoryId = 1208u, DutyState = DutyState.InProgress, IsDutyStarted = true, InCombat = true });

            duty.AbortCycle();
            Assert.True(duty.ReloadAndResume(DutyFlowResumeMode.NearestValidNode, -1, out _));
            Assert.Equal(1, duty.CurrentNodeIndex);
            Assert.NotNull(engine.ActiveRoleProfile);
            Assert.Equal(DutyFlowRoleCategory.Caster, engine.ActiveRoleProfile!.Role);
            Assert.Equal(DutyFlowState.CombatHold, engine.State);

            // 副本已通关（IsOver == true）且已 AbortCycle 清空缓存时，ReloadAndResume 必须拒绝恢复。
            duty.AbortCycle();
            world.SetEncounter(default(EncounterSnapshot) with { TerritoryId = 1208u, DutyState = DutyState.Complete, IsDutyStarted = false, InCombat = false });
            Assert.False(duty.ReloadAndResume(DutyFlowResumeMode.NearestValidNode, -1, out var doneFeedback));
            Assert.Contains("already completed", doneFeedback, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(flowsDir, recursive: true);
        }
    }

    [Fact]
    public void WipeRecoveryReachesFarOrElevatedEntranceShortcut2000700AndIgnoresOtherFloorNonEntrance()
    {
        // 1) T978 模式：入口捷径 2000700 距复活点 45.2y（步行耗时 >15s），不得漏检且不得在步行期间提前超时。
        var port978 = new StubFlowPort();
        var engine978 = StartEngine(
            port978,
            new Vector3(0f, -200f, 0f),
            new DutyFlowNode { Id = "pull_1", Position = new DutyFlowVector3(0f, 200f, 600f) },
            new DutyFlowNode { Id = "warp_1", Kind = DutyFlowNodeKind.Transition, Position = new DutyFlowVector3(0f, 200f, 520f), ExpectedDestination = new DutyFlowVector3(0f, -200f, 0f) },
            new DutyFlowNode { Id = "pull_mid", Position = new DutyFlowVector3(0f, -200f, 0f) },
            new DutyFlowNode { Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 13419u, Position = new DutyFlowVector3(20f, -200f, 0f), WaitForParty = false });
        Assert.True(engine978.JumpToNode(3, new Vector3(20f, -200f, 0f), 1f));
        engine978.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(20f, -200f, 0f) });
        engine978.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, IsDead = true, PlayerPosition = new Vector3(20f, -200f, 0f) });

        var farEntranceShortcut = new DutyFlowActor { GameObjectId = 901UL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut, IsInteractable = true, Position = new Vector3(-8.7f, 200f, 557.86f) };
        var stepWalkStart = engine978.Tick(new DutyFlowContext { NowSec = 5f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(-1.64f, 200f, 602.47f), NearbyActors = new[] { farEntranceShortcut } });
        Assert.True(stepWalkStart.MoveRequest.IsActive);
        Assert.Equal(farEntranceShortcut.Position, stepWalkStart.MoveRequest.TargetPosition);

        // 步行 18s（超过旧 15s 交互超时，但仍在 30s 接近超时内）后抵达并交互。
        engine978.Tick(new DutyFlowContext { NowSec = 15f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(-5f, 200f, 580f), NearbyActors = new[] { farEntranceShortcut } });
        engine978.Tick(new DutyFlowContext { NowSec = 23f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(-8.5f, 200f, 559.5f), NearbyActors = new[] { farEntranceShortcut } });
        var stepInteract = engine978.Tick(new DutyFlowContext { NowSec = 23.4f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(-8.5f, 200f, 559.5f), NearbyActors = new[] { farEntranceShortcut } });
        Assert.Equal(DutyFlowState.WaitingTransition, stepInteract.State);
        Assert.Contains(port978.InteractCalls, c => c.ObjectId == 901UL && c.Kind == DutyInteractableKind.Shortcut);

        var stepLanded = engine978.Tick(new DutyFlowContext { NowSec = 25f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(-10f, -200f, 0f) });
        Assert.Equal("pull_mid", stepLanded.NodeId);

        // 2) T1267 模式：入口捷径 2000700 距复活点水平 29.1y 且高差 12y -> 必须命中；非 2000700 的跨层捷径仍须忽略。
        var port1267 = new StubFlowPort();
        var engine1267 = StartEngine(
            port1267,
            new Vector3(55f, -47.8f, -8.8f),
            new DutyFlowNode { Id = "pull_1", Position = new DutyFlowVector3(-190.8f, 3.7f, 0.7f) },
            new DutyFlowNode { Id = "warp_1", Kind = DutyFlowNodeKind.Transition, Position = new DutyFlowVector3(-170f, 3.7f, 0.7f), ExpectedDestination = new DutyFlowVector3(45f, -47.8f, -8.8f) },
            new DutyFlowNode { Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 18300u, Position = new DutyFlowVector3(55f, -47.8f, -8.8f), WaitForParty = false });
        Assert.True(engine1267.JumpToNode(2, new Vector3(55f, -47.8f, -8.8f), 1f));
        engine1267.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1267u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(55f, -47.8f, -8.8f) });
        engine1267.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 1267u, InDuty = true, IsDutyStarted = true, IsDead = true, PlayerPosition = new Vector3(55f, -47.8f, -8.8f) });

        var otherFloorNonEntrance = new DutyFlowActor { GameObjectId = 902UL, DataId = 2012969u, Kind = DutyFlowActorKind.Shortcut, IsInteractable = true, Position = new Vector3(-200f, 12f, 2f) };
        var qarnEntranceShortcut = new DutyFlowActor { GameObjectId = 903UL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut, IsInteractable = true, Position = new Vector3(-173f, 12f, 4.5f) };
        var stepQarn = engine1267.Tick(new DutyFlowContext
        {
            NowSec = 5f, TerritoryId = 1267u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-202f, 0f, 2f),
            NearbyActors = new[] { otherFloorNonEntrance, qarnEntranceShortcut }
        });
        Assert.True(stepQarn.MoveRequest.IsActive);
        Assert.Equal(qarnEntranceShortcut.Position, stepQarn.MoveRequest.TargetPosition);

        // 仅有非入口跨层捷径（DataId != 2000700, |dY|=12y）时，不得误选，直接重锚至同层 pull_1。
        var portNeg = new StubFlowPort();
        var engineNeg = StartEngine(
            portNeg,
            new Vector3(55f, -47.8f, -8.8f),
            new DutyFlowNode { Id = "pull_1", Position = new DutyFlowVector3(-190.8f, 3.7f, 0.7f) },
            new DutyFlowNode { Id = "warp_1", Kind = DutyFlowNodeKind.Transition, Position = new DutyFlowVector3(-170f, 3.7f, 0.7f), ExpectedDestination = new DutyFlowVector3(45f, -47.8f, -8.8f) },
            new DutyFlowNode { Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 18300u, Position = new DutyFlowVector3(55f, -47.8f, -8.8f), WaitForParty = false });
        Assert.True(engineNeg.JumpToNode(2, new Vector3(55f, -47.8f, -8.8f), 1f));
        engineNeg.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 1267u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(55f, -47.8f, -8.8f) });
        engineNeg.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 1267u, InDuty = true, IsDutyStarted = true, IsDead = true, PlayerPosition = new Vector3(55f, -47.8f, -8.8f) });
        var stepNeg = engineNeg.Tick(new DutyFlowContext
        {
            NowSec = 5f, TerritoryId = 1267u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-202f, 0f, 2f),
            NearbyActors = new[] { otherFloorNonEntrance }
        });
        Assert.Equal("pull_1", stepNeg.NodeId);
        Assert.Equal(new Vector3(-190.8f, 3.7f, 0.7f), stepNeg.MoveRequest.TargetPosition);

        // 3) 提交交互后若角色漂移出 3.5y 再回到范围内，不得重复刷新 15s 超时计时。
        var portDrift = new StubFlowPort();
        var engineDrift = StartEngine(
            portDrift,
            new Vector3(0f, -200f, 0f),
            new DutyFlowNode { Id = "pull_1", Position = new DutyFlowVector3(0f, 200f, 600f) },
            new DutyFlowNode { Id = "warp_1", Kind = DutyFlowNodeKind.Transition, Position = new DutyFlowVector3(0f, 200f, 520f), ExpectedDestination = new DutyFlowVector3(0f, -200f, 0f) },
            new DutyFlowNode { Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 13419u, Position = new DutyFlowVector3(20f, -200f, 0f), WaitForParty = false });
        Assert.True(engineDrift.JumpToNode(2, new Vector3(20f, -200f, 0f), 1f));
        engineDrift.Tick(new DutyFlowContext { NowSec = 2f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(20f, -200f, 0f) });
        engineDrift.Tick(new DutyFlowContext { NowSec = 3f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, IsDead = true, PlayerPosition = new Vector3(20f, -200f, 0f) });

        var driftShortcut = new DutyFlowActor { GameObjectId = 904UL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut, IsInteractable = true, Position = new Vector3(0f, 200f, 590f) };
        engineDrift.Tick(new DutyFlowContext { NowSec = 5f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 200f, 600f), NearbyActors = new[] { driftShortcut } });
        engineDrift.Tick(new DutyFlowContext { NowSec = 10f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 200f, 591f), NearbyActors = new[] { driftShortcut } });
        var submitted = engineDrift.Tick(new DutyFlowContext { NowSec = 10.4f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 200f, 591f), NearbyActors = new[] { driftShortcut } });
        Assert.Equal(DutyFlowState.WaitingTransition, submitted.State);
        // 19s 漂移到 5y 外再于 20s 回到 1y 内，到 25.1s（距 10s 到达已超 15s）必须按时超时回退到 pull_1。
        engineDrift.Tick(new DutyFlowContext { NowSec = 19f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 200f, 595f), NearbyActors = new[] { driftShortcut } });
        engineDrift.Tick(new DutyFlowContext { NowSec = 20f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 200f, 591f), NearbyActors = new[] { driftShortcut } });
        var timedOut = engineDrift.Tick(new DutyFlowContext { NowSec = 25.1f, TerritoryId = 978u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 200f, 591f), NearbyActors = new[] { driftShortcut } });
        Assert.Equal("pull_1", timedOut.NodeId);
    }

    [Fact]
    public void Shipped49FlowsHavePopulatedBossDataIdsConcreteBoundsAndFixedAuditTargets()
    {
        var dutiesDir = FindRepoDutiesDirectory();
        var files = Directory.GetFiles(dutiesDir, "flow.json", SearchOption.AllDirectories);
        Assert.Equal(76, files.Length);

        var docs = new Dictionary<uint, DutyFlowDocument>();
        var populatedBossCount = 0;
        foreach (var file in files)
        {
            var doc = JsonSerializer.Deserialize(File.ReadAllText(file), DutyFlowJsonContext.Default.DutyFlowDocument);
            Assert.NotNull(doc);
            var validation = DutyFlowValidator.Validate(doc!);
            Assert.Empty(validation.Issues);
            docs[doc.TerritoryId] = doc;

            foreach (var boss in doc.Nodes.Where(n => n.Kind == DutyFlowNodeKind.BossArena))
            {
                Assert.NotNull(boss.ArenaBounds);
                Assert.NotEqual(DutyArenaShape.Unbounded, boss.ArenaBounds!.Shape);
                if (boss.PrimaryBossDataId > 0u)
                    populatedBossCount++;
            }
        }

        // 214 BossArenas total across all 76 DawnContent flows: 211 populated (only 1039 b1/b2 & 1200 multi-phase remain 0).
        Assert.True(populatedBossCount >= 211, $"Expected >=211 populated BossArena primaryBossDataIds, got {populatedBossCount}.");

        // 关键回归点核验：T1208 全部 3 个 Boss 与高差修复、T884 3 Boss 重建、T1038 升降梯与 2001531、T1167 3 段梯子、T1292 路线1->2传送。
        var d1208 = docs[1208u];
        Assert.Equal(302f, d1208.Nodes.Single(n => n.Id == "lgb_warp_3").Position.Y, 1);
        var w20 = d1208.Nodes.Single(n => n.Id == "lgb_warp_20");
        Assert.Equal(-90f, w20.Position.Y, 1);
        Assert.True(w20.ToleranceYalms <= 1.0f);
        Assert.Equal(16752u, d1208.Nodes.Single(n => n.Id == "boss_2_d052deceiver").PrimaryBossDataId);
        Assert.Equal(16765u, d1208.Nodes.Single(n => n.Id == "boss_3_d053ambrose").PrimaryBossDataId);

        Assert.Equal(3, docs[884u].Nodes.Count(n => n.Kind == DutyFlowNodeKind.BossArena));
        Assert.Equal(3, docs[1267u].Nodes.Count(n => n.Kind == DutyFlowNodeKind.BossArena));
        Assert.Contains(docs[1038u].Nodes, n => n.DataId == 2000163u && n.InteractableKind == DutyInteractableKind.Lift && n.ExpectedDestination is not null && n.TransitionMinDisplacementYalms >= 28f);
        Assert.Contains(docs[1038u].Nodes, n => n.DataId == 2000175u && n.InteractableKind == DutyInteractableKind.Lift && n.ExpectedDestination is not null && n.TransitionMinDisplacementYalms >= 28f);
        foreach (var sealObjId in new[] { 2000061u, 2000062u, 2000057u, 2000060u, 2000063u, 2000067u })
            Assert.Contains(docs[1037u].Nodes, n => n.Kind == DutyFlowNodeKind.Interactable && n.DataId == sealObjId);
        Assert.True(docs[1167u].Nodes.Count(n => n.Kind == DutyFlowNodeKind.Transition) >= 3);
        Assert.True(docs[1292u].Nodes.Count(n => n.Kind == DutyFlowNodeKind.Transition) >= 3);
    }

    [Fact]
    public void WalkThroughTransitionNudgeUsesDirectWalkNearAnchorAndNavexWhenFar()
    {
        var port = new StubFlowPort();
        var warp = new DutyFlowNode
        {
            Id = "portal_regular",
            Kind = DutyFlowNodeKind.Transition,
            Position = new DutyFlowVector3(-299.852f, -175f, 16.5f),
            ToleranceYalms = 2.5f,
            Waypoints = [new DutyFlowVector3(-299.982f, -175f, 33.615f)],
            DataId = 0u,
            BypassNavmesh = false,
            ExpectedDestination = new DutyFlowVector3(399.827f, 0.002f, -175.718f),
            TransitionMinDisplacementYalms = 12f,
            TransitionTimeoutSec = 20f
        };
        var next = new DutyFlowNode
        {
            Id = "after_portal",
            Position = new DutyFlowVector3(400f, 0.1f, -177.5f)
        };

        var engine = StartEngine(port, new Vector3(-299.982f, -175f, 33.615f), warp, next);
        var arrivedPos = warp.Position.ToVector3();
        var waitStart = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 969u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = arrivedPos
        });
        Assert.Equal(DutyFlowState.WaitingTransition, waitStart.State);
        Assert.False(waitStart.MoveRequest.IsActive);

        // 锚点近距（<= 1.7y）轻推必须走 BypassNavmesh + DirectMoveDirectionXZ 直行穿透门框。
        var nearNudge = engine.Tick(new DutyFlowContext
        {
            NowSec = 4.5f, TerritoryId = 969u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = arrivedPos
        });
        Assert.Equal(DutyFlowState.WaitingTransition, nearNudge.State);
        Assert.True(nearNudge.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, nearNudge.MoveRequest.TravelMode);
        Assert.True(nearNudge.MoveRequest.DirectMoveDirectionXZ.LengthSquared() > 0.5f);
        Assert.True(nearNudge.MoveRequest.DirectMoveDirectionXZ.Y < -0.9f);

        // 玩家意外远离锚点（> 1.7y）时必须回退 Navex 寻路带回锚点。
        var farPos = new Vector3(arrivedPos.X, arrivedPos.Y, arrivedPos.Z + 5f);
        var farRecover = engine.Tick(new DutyFlowContext
        {
            NowSec = 5.0f, TerritoryId = 969u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = farPos
        });
        Assert.Equal(DutyFlowState.WaitingTransition, farRecover.State);
        Assert.True(farRecover.MoveRequest.IsActive);
        Assert.Equal(arrivedPos, farRecover.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.NavexPath, farRecover.MoveRequest.TravelMode);
        Assert.Equal(Vector2.Zero, farRecover.MoveRequest.DirectMoveDirectionXZ);
    }

    [Fact]
    public void TowerOfBabilTransitionsReachBlueLinesAndAdvanceFromBoss1LogPosition()
    {
        var flowPath = Path.Combine(FindRepoDutiesDirectory(), "d02tower_of_babil", "flow.json");
        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var validation = DutyFlowValidator.Validate(doc!);
        Assert.Empty(validation.Issues);

        var trans10 = doc!.Nodes.Single(n => n.Id == "trans_10");
        Assert.NotEmpty(trans10.Waypoints);
        Assert.InRange(trans10.Position.Z, 2.31f, 23.05f);
        Assert.Equal(-175f, trans10.Position.Y, 2);

        var trans21 = doc.Nodes.Single(n => n.Id == "trans_21");
        Assert.NotEmpty(trans21.Waypoints);
        Assert.InRange(trans21.Position.Z, -153.0f, -151.67f);
        Assert.Equal(0f, trans21.Position.Y, 2);

        // 以附件日志老一战后真实玩家坐标驱动 trans_10 -> lever_control_terminal_11。
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var logPos = new Vector3(-296.89f, -175f, 62.727f);
        var startResult = engine.Start(doc, DutyFlowRoleCategory.Melee, logPos, nowSec: 0f);
        Assert.True(startResult.IsValid, string.Join("; ", startResult.Issues.Select(i => i.Message)));
        var trans10Index = doc.Nodes.FindIndex(n => n.Id == "trans_10");
        Assert.True(trans10Index >= 0);
        Assert.True(engine.JumpToNode(trans10Index, logPos, nowSec: 0f));

        var toCorridor = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 969u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = logPos
        });
        Assert.True(toCorridor.MoveRequest.IsActive);
        Assert.Equal(new Vector3(-299.982f, -175f, 33.615f), toCorridor.MoveRequest.TargetPosition);

        // 通过走廊路点后朝触发盒内部 trans_10.position 推进。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 969u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-299.982f, -175f, 33.615f)
        });
        var toBlueLine = engine.Tick(new DutyFlowContext
        {
            NowSec = 2.5f, TerritoryId = 969u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-299.9f, -175f, 28f)
        });
        Assert.True(toBlueLine.MoveRequest.IsActive);
        Assert.Equal(trans10.Position.ToVector3(), toBlueLine.MoveRequest.TargetPosition);

        // 穿过蓝线 (z=23.10) 后瞬移至电梯平台，状态机应自动推进至 lever_control_terminal_11。
        var afterWarp = engine.Tick(new DutyFlowContext
        {
            NowSec = 4f, TerritoryId = 969u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = trans10.ExpectedDestination!.Value.ToVector3()
        });
        Assert.Equal("lever_control_terminal_11", afterWarp.NodeId);
    }

    [Fact]
    public void DohnMhegCorridorEventRangeWaypointsPreventSetPosSkip()
    {
        var flowPath = Path.Combine(FindRepoDutiesDirectory(), "d02dohn_mheg", "flow.json");
        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var validation = DutyFlowValidator.Validate(doc!);
        Assert.Empty(validation.Issues);

        var pull8 = doc!.Nodes.Single(n => n.Id == "pull_8");
        var pull10 = doc.Nodes.Single(n => n.Id == "pull_10");
        var pull11 = doc.Nodes.Single(n => n.Id == "pull_11");
        var wp13 = doc.Nodes.Single(n => n.Id == "wp_13");

        Assert.Contains(pull8.Waypoints, wp =>
            MathF.Abs(wp.X - (-31.09f)) < 0.01f && MathF.Abs(wp.Y - 1.917f) < 0.01f && MathF.Abs(wp.Z - (-83.63f)) < 0.01f);
        Assert.True(pull10.Waypoints.Count >= 2);
        Assert.Equal(new Vector3(-76.1f, 15.368f, -155.1f), pull10.Waypoints[0].ToVector3());
        Assert.Equal(new Vector3(-71.235f, 16.183f, -168.812f), pull10.Waypoints[1].ToVector3());
        Assert.Equal(new Vector3(-26.48f, 13.797f, -216.79f), pull11.Waypoints[^1].ToVector3());
        Assert.Contains(wp13.Waypoints, wp =>
            MathF.Abs(wp.X - 7.79f) < 0.01f && MathF.Abs(wp.Y - 22.751f) < 0.01f && MathF.Abs(wp.Z - (-306.66f)) < 0.01f);

        // 模拟 SetPos 从 chest_9 推进到 pull_10：首跳必须先踩入 EventRange id=7878184 贴地路点，绝不直接跨到 (-71.235, 16.183, -168.812)。
        var chest9Pos = new Vector3(-54.491f, 1.747f, -105.262f);
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var startResult = engine.Start(doc, DutyFlowRoleCategory.Caster, chest9Pos, nowSec: 0f);
        Assert.True(startResult.IsValid, string.Join("; ", startResult.Issues.Select(i => i.Message)));
        var pull10Index = doc.Nodes.FindIndex(n => n.Id == "pull_10");
        Assert.True(pull10Index >= 0);
        Assert.True(engine.JumpToNode(pull10Index, chest9Pos, nowSec: 0f));

        var step1 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = chest9Pos
        });
        Assert.True(step1.MoveRequest.IsActive);
        Assert.Equal(new Vector3(-76.1f, 15.368f, -155.1f), step1.MoveRequest.TargetPosition);

        var step2 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.5f, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-76.1f, 15.368f, -155.1f)
        });
        Assert.True(step2.MoveRequest.IsActive);
        Assert.Equal(new Vector3(-71.235f, 16.183f, -168.812f), step2.MoveRequest.TargetPosition);

        var step3 = engine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-71.235f, 16.183f, -168.812f)
        });
        Assert.True(step3.MoveRequest.IsActive);
        Assert.Equal(pull10.Position.ToVector3(), step3.MoveRequest.TargetPosition);
    }

    [Fact]
    public void DohnMhegShellCrown_NoEffectAtOuterInteractRangeStepsCloserAndSucceeds()
    {
        var flowPath = Path.Combine(FindRepoDutiesDirectory(), "d02dohn_mheg", "flow.json");
        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var crownNode = doc!.Nodes.Single(n => n.Id == "generic_18");
        var crownPos = crownNode.Position.ToVector3();
        var outerPos = crownPos + new Vector3(0f, 0f, 4.5f);
        var closePos = crownPos + new Vector3(0f, 0f, 2.0f);
        var playerPos = outerPos;
        var crownActive = true;

        var port = new StubFlowPort
        {
            OnInteract = (_, _, _) =>
            {
                if (Vector3.Distance(playerPos, crownPos) <= 2.5f)
                    crownActive = false;
                return DutyFlowPortResult.Succeeded;
            }
        };
        var engine = new DutyFlowEngine(port);
        var startResult = engine.Start(doc, DutyFlowRoleCategory.Caster, outerPos, nowSec: 0f);
        Assert.True(startResult.IsValid, string.Join("; ", startResult.Issues.Select(i => i.Message)));
        var crownIndex = doc.Nodes.FindIndex(n => n.Id == "generic_18");
        Assert.True(crownIndex >= 0);
        Assert.True(engine.JumpToNode(crownIndex, outerPos, nowSec: 0f));

        DutyFlowActor MakeCrown() => new()
        {
            GameObjectId = 1073770437UL,
            DataId = 2009760u,
            Kind = DutyFlowActorKind.Interactable,
            Position = crownPos,
            HitboxRadiusYalms = 1.5f,
            IsInteractable = crownActive
        };

        // 1. 停在 Hitbox 膨胀后的外沿 4.5y 处首次交互无效果。
        var first = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.0f, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = playerPos, NearbyActors = new[] { MakeCrown() }
        });
        Assert.Equal(DutyFlowState.Interacting, first.State);
        Assert.Single(port.InteractCalls);
        Assert.True(crownActive);

        // 2. 超过 SubmittedInteractRetryIntervalSec (3s) 仍无反应：引擎自动切换至 RunningNode 递进贴近贝壳王冠，不原地干等 15s。
        var stepIn = engine.Tick(new DutyFlowContext
        {
            NowSec = 4.1f, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = playerPos, NearbyActors = new[] { MakeCrown() }
        });
        Assert.Equal(DutyFlowState.RunningNode, stepIn.State);
        Assert.True(stepIn.MoveRequest.IsActive);
        Assert.Equal(crownPos, stepIn.MoveRequest.TargetPosition);
        Assert.Single(port.InteractCalls);

        // 3. 玩家移动到 2.0y，静置 0.25s 后再次交互成功并推进至 pull_19。
        playerPos = closePos;
        var settle = engine.Tick(new DutyFlowContext
        {
            NowSec = 4.5f, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = playerPos, NearbyActors = new[] { MakeCrown() }
        });
        Assert.Equal(DutyFlowState.Interacting, settle.State);
        Assert.Single(port.InteractCalls);

        engine.Tick(new DutyFlowContext
        {
            NowSec = 4.8f, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = playerPos, NearbyActors = new[] { MakeCrown() }
        });
        Assert.Equal(2, port.InteractCalls.Count);
        Assert.False(crownActive);

        var done = engine.Tick(new DutyFlowContext
        {
            NowSec = 4.9f, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = playerPos, NearbyActors = new[] { MakeCrown() }
        });
        Assert.Equal("pull_19", done.NodeId);
    }

    [Fact]
    public void InteractStepIn_WhenPhysicallyBlockedByCollision_LocksLimitAndRetriesUntilTimeout()
    {
        var gatePos = new Vector3(10f, 0f, 0f);
        var blockedPos = new Vector3(10f, 0f, 3.8f);
        var port = new StubFlowPort();
        var doc = new DutyFlowDocument
        {
            TerritoryId = 821u,
            DutyKey = "blocked_gate_test",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "big_gate",
                    Kind = DutyFlowNodeKind.Interactable,
                    InteractableKind = DutyInteractableKind.Door,
                    DataId = 2001000u,
                    Position = DutyFlowVector3.FromVector3(gatePos),
                    MaxInteractDistanceYalms = 3.5f,
                    InteractTimeoutSec = 10f
                },
                new DutyFlowNode
                {
                    Id = "after",
                    Position = new DutyFlowVector3(20f, 0f, 0f)
                }
            ]
        };
        var gateActor = new DutyFlowActor
        {
            GameObjectId = 9001UL,
            DataId = 2001000u,
            Kind = DutyFlowActorKind.Interactable,
            Position = gatePos,
            HitboxRadiusYalms = 3.0f,
            IsInteractable = true
        };
        var engine = new DutyFlowEngine(port);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, blockedPos, nowSec: 0f).IsValid);

        DutyFlowStepResult last = default;
        var sawStepInMove = false;
        var sawStoppedRetryingAfterBlock = false;
        for (var now = 1.0f; now <= 12.0f; now += 0.25f)
        {
            last = engine.Tick(new DutyFlowContext
            {
                NowSec = now, TerritoryId = 821u, InDuty = true, IsDutyStarted = true,
                PlayerPosition = blockedPos, NearbyActors = new[] { gateActor }
            });
            if (last.State == DutyFlowState.RunningNode && last.MoveRequest.IsActive)
                sawStepInMove = true;
            if (sawStepInMove && last.State == DutyFlowState.Interacting && port.InteractCalls.Count >= 2)
                sawStoppedRetryingAfterBlock = true;
            if (last.State == DutyFlowState.Failed)
                break;
        }

        Assert.True(sawStepInMove);
        Assert.True(sawStoppedRetryingAfterBlock);
        Assert.Equal(DutyFlowState.Failed, last.State);
        Assert.Equal(DutyFlowFailureReason.InteractTimeout, last.FailureReason);
        Assert.True(port.InteractCalls.Count >= 2);
    }

    [Fact]
    public void WorldSensorIgnoresUntargetableBackgroundCombatNpcsFightingEachOther()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var sensor = new DutyFlowWorldSensor(config);

        var playerPos = new Vector3(-805f, 0.3f, 767f);
        var frame = default(CombatFrame) with
        {
            Header = new CombatFrameHeader(1000L, 1345u, 1),
            Player = new PlayerSnapshot(100UL, JobId.BlackMage, 100, playerPos, 0f, 190_000, 190_000, 10_000, 10_000, false, false, null, null, false, false, 0UL)
            {
                Role = JobRole.MagicDps
            },
            Encounter = default(EncounterSnapshot) with { DutyState = DutyState.InProgress, IsDutyStarted = true, InCombat = false },
            Party = new[]
            {
                new PartyMemberSnapshot(1, 100UL, JobId.BlackMage, 100, 190_000, 190_000, 10_000, 10_000, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = playerPos
                }
            },
            Entities = new[]
            {
                // 模拟 T1345 pull_2 两侧彼此互殴的不可选中背景演出 BattleNpc。
                new EntitySnapshot(1073760846UL, 19461u, CombatEntityCategory.Friendly, new Vector3(-804f, 0.3f, 769f), 0.5f, 0f, null, false, null, null, IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true, 564_900, 564_900, 0, 0, 1073760847UL)
                {
                    ObjectKind = EntityObjectKind.BattleNpc,
                    IsBoss = false
                },
                new EntitySnapshot(1073760847UL, 19467u, CombatEntityCategory.Friendly, new Vector3(-803f, 0.3f, 770f), 3.45f, 0f, null, false, null, null, IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true, 564_900, 564_900, 0, 0, 1073760846UL)
                {
                    ObjectKind = EntityObjectKind.BattleNpc,
                    IsBoss = false
                },
                // 正攻击玩家的不可选中真交战怪仍须保留。
                new EntitySnapshot(9001UL, 19500u, CombatEntityCategory.Friendly, new Vector3(-802f, 0.3f, 767f), 1.0f, 0f, null, false, null, null, IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true, 50_000, 50_000, 0, 0, 100UL)
                {
                    ObjectKind = EntityObjectKind.BattleNpc,
                    IsBoss = false
                }
            }
        };

        sensor.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out _));
        var enemies = sensor.Enemies.ToArray();
        Assert.Single(enemies);
        Assert.Equal(9001UL, enemies[0].GameObjectId);
        Assert.True(enemies[0].IsHostile);

        // 仅剩背景互殴 NPC 时，Enemies 应为空，pull_2 清怪后可正常推进而非死锁 CombatHold。
        var bgOnlyFrame = frame with { Entities = frame.Entities.Slice(0, 2) };
        sensor.OnCombatFrame(in bgOnlyFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out _));
        Assert.Empty(sensor.Enemies.ToArray());

        var port = new StubFlowPort();
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1345u,
            DutyKey = "d13the_clyteum",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_2",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(playerPos),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 18f,
                    PullPolicy = DutyPullPolicy.NpcTankLead
                },
                new DutyFlowNode
                {
                    Id = "wait_3",
                    Kind = DutyFlowNodeKind.Wait,
                    Position = new DutyFlowVector3(-727.258f, 0.2f, 722.503f),
                    ToleranceYalms = 2.5f,
                    WaitCondition = DutyFlowWaitCondition.None,
                    WaitTimeoutSec = 5f
                }
            ]
        };
        var engine = new DutyFlowEngine(port);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, playerPos, nowSec: 0f).IsValid);
        var step = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1345u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerGameObjectId = 100UL,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerPosition = playerPos,
            PartyActors = sensor.Party,
            NearbyActors = sensor.Enemies.ToArray()
        });
        Assert.NotEqual(DutyFlowState.CombatHold, step.State);
        Assert.Equal("wait_3", engine.CurrentNodeId);
    }
}
