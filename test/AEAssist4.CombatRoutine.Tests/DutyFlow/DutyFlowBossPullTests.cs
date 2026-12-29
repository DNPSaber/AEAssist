using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>DutyFlow 首领开怪行为回归测试：验证非坦克跟进 NPC 坦克候战不脸开怪、开战后正常推进、坦克与单刷不回归以及 1314 场地修正。</summary>
public sealed class DutyFlowBossPullTests
{
    private sealed class RecordingPort : IDutyFlowPort
    {
        public List<(bool Active, bool SuspendAutoTarget)> CombatStates { get; } = [];
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) =>
            DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;

        public void SetCombatActive(bool active, bool suspendAutoTarget) =>
            CombatStates.Add((active, suspendAutoTarget));

        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private static DutyFlowActor MakeNpcTank(Vector3 pos, bool inCombat = false, bool isDead = false) => new()
    {
        GameObjectId = 200UL,
        Kind = DutyFlowActorKind.PartyMember,
        Role = DutyFlowRoleCategory.Tank,
        Position = pos,
        HpRatio = isDead ? 0f : 1f,
        MpRatio = 1f,
        IsDead = isDead,
        IsNpcBuddy = true,
        InCombat = inCombat
    };

    private static DutyFlowActor MakeHumanTank(Vector3 pos, bool inCombat = false) => new()
    {
        GameObjectId = 201UL,
        Kind = DutyFlowActorKind.PartyMember,
        Role = DutyFlowRoleCategory.Tank,
        Position = pos,
        HpRatio = 1f,
        MpRatio = 1f,
        IsDead = false,
        IsNpcBuddy = false,
        InCombat = inCombat
    };

    private static DutyFlowActor MakeBoss(uint dataId, Vector3 pos, bool inCombat = false, bool isDead = false) => new()
    {
        GameObjectId = 300UL,
        DataId = dataId,
        Kind = DutyFlowActorKind.Enemy,
        Position = pos,
        HpRatio = isDead ? 0f : 1f,
        IsDead = isDead,
        IsHostile = true,
        IsBoss = true,
        InCombat = inCombat
    };

    private static DutyFlowEngine StartSingleBossEngine(
        RecordingPort port,
        DutyFlowRoleCategory role,
        Vector3 initialPos,
        DutyFlowNode bossNode,
        params DutyFlowNode[] trailingNodes)
    {
        var nodes = new List<DutyFlowNode> { bossNode };
        nodes.AddRange(trailingNodes);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1314u,
            DutyKey = "boss_pull_test",
            Nodes = nodes
        };
        var engine = new DutyFlowEngine(port);
        var res = engine.Start(doc, role, initialPos, nowSec: 0f);
        Assert.True(res.IsValid, string.Join("; ", res.Issues.Select(i => i.Message)));
        return engine;
    }

    private static DutyFlowNode CreateMistwakeBoss1Node(bool waitForParty = true) => new()
    {
        Id = "boss_1_d121treno_catoblepas",
        Kind = DutyFlowNodeKind.BossArena,
        Position = new DutyFlowVector3(84f, 48f, 370f),
        ToleranceYalms = 3f,
        PrimaryBossDataId = 18497u,
        WaitForParty = waitForParty,
        PartyGatherDistanceYalms = 18f,
        ArenaBounds = new DutyFlowArenaBounds
        {
            Shape = DutyArenaShape.Rect,
            Center = new DutyFlowVector3(84f, 48f, 370f),
            HalfWidth = 19.5f,
            HalfDepth = 19.5f,
            RotationRad = 0f
        }
    };

    private static string FindRepoFlowPath(string dutyKey)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", dutyKey, "flow.json");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException($"Could not locate data/packs/_official/duties/{dutyKey}/flow.json from {AppContext.BaseDirectory}");
    }

    [Fact]
    public void CasterWithNpcTankStagesSafelyInsideArenaEntranceWithoutWalkingOntoBossCenter()
    {
        var port = new RecordingPort();
        var bossNode = CreateMistwakeBoss1Node();
        var entryPos = new Vector3(84f, 48f, 420f);
        var engine = StartSingleBossEngine(port, DutyFlowRoleCategory.Caster, entryPos, bossNode);

        // 1) 接近阶段：目标点必须停在入口内安全候战区（距中心 >= 14y 且在 Rect 紫线内 >= 2.5y），且挂起战斗/自动选敌避免远程开怪。
        var approach = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = 100UL,
            PlayerPosition = entryPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 422f), inCombat: false) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });

        Assert.Equal(DutyFlowState.RunningNode, approach.State);
        Assert.True(approach.MoveRequest.IsActive);
        var target = approach.MoveRequest.TargetPosition;
        var distFromBossCenter = Vector2.Distance(new Vector2(target.X, target.Z), new Vector2(84f, 370f));
        Assert.InRange(distFromBossCenter, 14.5f, 17.0f);
        Assert.True(approach.MoveRequest.StopDistanceYalms <= 1.5f);
        Assert.NotEmpty(port.CombatStates);
        Assert.False(port.CombatStates[^1].Active);
        Assert.True(port.CombatStates[^1].SuspendAutoTarget);

        // 2) 抵达候战点但 NPC 坦克尚未接战：停步等待，保持关战斗态与挂起自动选敌。
        var waiting = engine.Tick(new DutyFlowContext
        {
            NowSec = 4f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = 100UL,
            PlayerPosition = target,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 387f), inCombat: false) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });

        Assert.Equal(DutyFlowState.WaitingTransition, waiting.State);
        Assert.False(waiting.MoveRequest.IsActive);
        Assert.False(port.CombatStates[^1].Active);
        Assert.True(port.CombatStates[^1].SuspendAutoTarget);

        // 3) 即使等待几秒仍未开打，只要 NPC 坦克尚未接战就不会往前冲向 Boss 中心。
        var stillWaiting = engine.Tick(new DutyFlowContext
        {
            NowSec = 8f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = 100UL,
            PlayerPosition = target,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 376f), inCombat: false) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });

        Assert.Equal(DutyFlowState.WaitingTransition, stillWaiting.State);
        Assert.False(stillWaiting.MoveRequest.IsActive);
        Assert.False(port.CombatStates[^1].Active);
        Assert.True(port.CombatStates[^1].SuspendAutoTarget);
    }

    [Fact]
    public void NonTankProceedsIntoCombatImmediatelyWhenNpcTankEngagesAndAdvancesAfterKill()
    {
        var port = new RecordingPort();
        var bossNode = CreateMistwakeBoss1Node();
        var afterNode = new DutyFlowNode
        {
            Id = "after_boss_1",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = new DutyFlowVector3(84f, 48f, 340f)
        };
        var stagingPos = new Vector3(84f, 48f, 385.5f);
        var engine = StartSingleBossEngine(port, DutyFlowRoleCategory.Healer, new Vector3(84f, 48f, 420f), bossNode, afterNode);

        // 先抵达候战点等待。
        var waiting = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Healer,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 387f), inCombat: false) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });
        Assert.Equal(DutyFlowState.WaitingTransition, waiting.State);

        // NPC 坦克进入战斗（即使玩家自身 InCombat 尚未翻真）：立即解除挂起并转入 CombatHold。
        var engaged = engine.Tick(new DutyFlowContext
        {
            NowSec = 3f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Healer,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 373f), inCombat: true) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: true) }
        });

        Assert.Equal(DutyFlowState.CombatHold, engaged.State);
        Assert.False(engaged.MoveRequest.IsActive);
        Assert.True(engaged.CombatAnchor.IsActive);
        Assert.True(engaged.CombatAnchor.IsBossArena);
        Assert.True(engaged.CombatAnchor.IsInsideBossArena);
        Assert.True(port.CombatStates[^1].Active);
        Assert.False(port.CombatStates[^1].SuspendAutoTarget);

        // 正常战斗并击杀首领后，确认 3s 推进至下一节点。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 10f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = true,
            PlayerRole = DutyFlowRoleCategory.Healer,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 373f), inCombat: true) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: true) }
        });
        engine.Tick(new DutyFlowContext
        {
            NowSec = 20f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Healer,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 373f), inCombat: false) },
            NearbyActors = Array.Empty<DutyFlowActor>()
        });
        var advanced = engine.Tick(new DutyFlowContext
        {
            NowSec = 23.5f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Healer,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 373f), inCombat: false) },
            NearbyActors = Array.Empty<DutyFlowActor>()
        });
        Assert.Equal("after_boss_1", advanced.NodeId);
    }

    [Fact]
    public void NonTankWithOffsetBossPositionRespectsTrueArenaBoundaryOnStaging()
    {
        // 模拟 T1208 Boss 1：节点 Position (-87.793, -120, -192.216) 位于 Rect 中心 (-88, -120, -180) 北侧 12.2y。
        var port = new RecordingPort();
        var bossNode = new DutyFlowNode
        {
            Id = "boss_1_d051herpekaris",
            Kind = DutyFlowNodeKind.BossArena,
            Position = new DutyFlowVector3(-87.793f, -120f, -192.216f),
            ToleranceYalms = 3f,
            PrimaryBossDataId = 16773u,
            ArenaBounds = new DutyFlowArenaBounds
            {
                Shape = DutyArenaShape.Rect,
                Center = new DutyFlowVector3(-88f, -120f, -180f),
                HalfWidth = 17.5f,
                HalfDepth = 17.5f,
                RotationRad = 0f
            }
        };
        var entryPos = new Vector3(-88f, -120f, -140f);
        var engine = StartSingleBossEngine(port, DutyFlowRoleCategory.Caster, entryPos, bossNode);

        var step = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1208u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = 100UL,
            PlayerPosition = entryPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(-88f, -120f, -142f), inCombat: false) }
        });

        Assert.Equal(DutyFlowState.RunningNode, step.State);
        Assert.True(step.MoveRequest.IsActive);
        // 南墙位于 Z = -162.5，内缩 4.0y 后最大 Z = -166.5；Caster 候战距离 24y => Z ≈ -168.2（既在场内又远离 Boss）。
        Assert.InRange(step.MoveRequest.TargetPosition.Z, -170f, -166.5f);
        Assert.False(port.CombatStates[^1].Active);
        Assert.True(port.CombatStates[^1].SuspendAutoTarget);
    }

    [Fact]
    public void NonTankWithUnboundedBossArenaStillStagesAtSafeDistanceAndHoldsWhenNpcTankEngages()
    {
        var port = new RecordingPort();
        var bossNode = new DutyFlowNode
        {
            Id = "boss_unbounded",
            Kind = DutyFlowNodeKind.BossArena,
            Position = new DutyFlowVector3(0f, 1f, 0f),
            ToleranceYalms = 3f,
            PrimaryBossDataId = 12345u,
            WaitForParty = false
        };
        var entryPos = new Vector3(0f, 1f, 40f);
        var engine = StartSingleBossEngine(port, DutyFlowRoleCategory.Ranged, entryPos, bossNode);

        var approach = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Ranged,
            PlayerGameObjectId = 100UL,
            PlayerPosition = entryPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(0f, 1f, 42f), inCombat: false) }
        });

        Assert.True(approach.MoveRequest.IsActive);
        Assert.InRange(approach.MoveRequest.TargetPosition.Z, 17f, 19f);
        Assert.True(port.CombatStates[^1].SuspendAutoTarget);

        var stagingPos = approach.MoveRequest.TargetPosition;
        var waiting = engine.Tick(new DutyFlowContext
        {
            NowSec = 3f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Ranged,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(0f, 1f, 18f), inCombat: false) }
        });
        Assert.Equal(DutyFlowState.WaitingTransition, waiting.State);

        var engaged = engine.Tick(new DutyFlowContext
        {
            NowSec = 5f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Ranged,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(0f, 1f, 2f), inCombat: true) }
        });
        Assert.Equal(DutyFlowState.CombatHold, engaged.State);
        Assert.False(engaged.MoveRequest.IsActive);
        Assert.True(port.CombatStates[^1].Active);
        Assert.False(port.CombatStates[^1].SuspendAutoTarget);
    }

    [Fact]
    public void NonTankFallsBackToNormalApproachIfNpcTankNeverEngages()
    {
        var port = new RecordingPort();
        var bossNode = CreateMistwakeBoss1Node(waitForParty: false);
        var stagingPos = new Vector3(84f, 48f, 385.5f);
        var engine = StartSingleBossEngine(port, DutyFlowRoleCategory.Caster, new Vector3(84f, 48f, 420f), bossNode);

        var waiting = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 387f), inCombat: false) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });
        Assert.Equal(DutyFlowState.WaitingTransition, waiting.State);
        Assert.False(waiting.MoveRequest.IsActive);

        // 等待超过 15s NPC 仍未开怪：回退常规进场，不死锁 120s。
        var fallback = engine.Tick(new DutyFlowContext
        {
            NowSec = 16.5f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = 100UL,
            PlayerPosition = stagingPos,
            PartyActors = new[] { MakeNpcTank(new Vector3(84f, 48f, 387f), inCombat: false) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });
        Assert.Equal(DutyFlowState.RunningNode, fallback.State);
        Assert.True(fallback.MoveRequest.IsActive);
        Assert.Equal(new Vector3(84f, 48f, 370f), fallback.MoveRequest.TargetPosition);
        Assert.True(port.CombatStates[^1].Active);
        Assert.False(port.CombatStates[^1].SuspendAutoTarget);
    }

    [Fact]
    public void TankRoleAndSoloOrHumanPartyPullBossDirectlyWithoutStagingDelay()
    {
        // 1) 坦克职能直接冲向 Boss 节点开怪。
        var tankPort = new RecordingPort();
        var bossNode = CreateMistwakeBoss1Node(waitForParty: false);
        var entryPos = new Vector3(84f, 48f, 420f);
        var tankEngine = StartSingleBossEngine(tankPort, DutyFlowRoleCategory.Tank, entryPos, bossNode);
        var tankMove = tankEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Tank,
            PlayerGameObjectId = 100UL,
            PlayerPosition = entryPos,
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });
        Assert.Equal(DutyFlowState.RunningNode, tankMove.State);
        Assert.True(tankMove.MoveRequest.IsActive);
        Assert.Equal(new Vector3(84f, 48f, 370f), tankMove.MoveRequest.TargetPosition);
        Assert.True(tankPort.CombatStates[^1].Active);
        Assert.False(tankPort.CombatStates[^1].SuspendAutoTarget);

        // 2) 单刷无 NPC 坦克（解除限制）：远程也直接推进开怪不死锁。
        var soloPort = new RecordingPort();
        var soloEngine = StartSingleBossEngine(soloPort, DutyFlowRoleCategory.Caster, entryPos, bossNode);
        var soloMove = soloEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = 100UL,
            PlayerPosition = entryPos,
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });
        Assert.Equal(new Vector3(84f, 48f, 370f), soloMove.MoveRequest.TargetPosition);
        Assert.True(soloPort.CombatStates[^1].Active);
        Assert.False(soloPort.CombatStates[^1].SuspendAutoTarget);

        // 3) 仅有人类坦克（IsNpcBuddy == false）：不触发 NPC 候战逻辑。
        var humanPort = new RecordingPort();
        var humanEngine = StartSingleBossEngine(humanPort, DutyFlowRoleCategory.Caster, entryPos, bossNode);
        var humanMove = humanEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1314u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = false,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = 100UL,
            PlayerPosition = entryPos,
            PartyActors = new[] { MakeHumanTank(new Vector3(84f, 48f, 422f), inCombat: false) },
            NearbyActors = new[] { MakeBoss(18497u, new Vector3(84f, 48f, 370f), inCombat: false) }
        });
        Assert.Equal(new Vector3(84f, 48f, 370f), humanMove.MoveRequest.TargetPosition);
        Assert.True(humanPort.CombatStates[^1].Active);
        Assert.False(humanPort.CombatStates[^1].SuspendAutoTarget);
    }

    [Fact]
    public void Flow1314UsesRectArenaBoundsForBoss1AndPassesValidation()
    {
        var path = FindRepoFlowPath("d12mistwake");
        var doc = JsonSerializer.Deserialize(File.ReadAllText(path), DutyFlowJsonContext.Default.DutyFlowDocument)!;
        var validation = DutyFlowValidator.Validate(doc);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));

        var boss1 = doc.Nodes.Single(n => n.Id == "boss_1_d121treno_catoblepas");
        Assert.NotNull(boss1.ArenaBounds);
        Assert.Equal(DutyArenaShape.Rect, boss1.ArenaBounds!.Shape);
        Assert.Equal(84f, boss1.ArenaBounds.Center.X, 3);
        Assert.Equal(48f, boss1.ArenaBounds.Center.Y, 3);
        Assert.Equal(370f, boss1.ArenaBounds.Center.Z, 3);
        Assert.Equal(19.5f, boss1.ArenaBounds.HalfWidth, 3);
        Assert.Equal(19.5f, boss1.ArenaBounds.HalfDepth, 3);
        Assert.Equal(0f, boss1.ArenaBounds.RotationRad, 4);

        var boss2 = doc.Nodes.Single(n => n.Id == "boss_2_d122amdusias");
        Assert.Equal(DutyArenaShape.Circle, boss2.ArenaBounds!.Shape);
        Assert.Equal(19.5f, boss2.ArenaBounds.Radius, 3);

        var boss3 = doc.Nodes.Single(n => n.Id == "boss_3_d123thundergust_griffin");
        Assert.Equal(DutyArenaShape.Circle, boss3.ArenaBounds!.Shape);
        Assert.Equal(29.5f, boss3.ArenaBounds.Radius, 3);
    }
}
