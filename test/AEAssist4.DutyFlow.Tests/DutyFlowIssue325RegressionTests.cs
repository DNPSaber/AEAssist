using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #325（T1292 永远幽界四人本自动副本流程异常）回归测试：
/// 远端队友开怪不提前打断寻路、斜坡拉怪高度差保持进战与动态锚点重定、治疗领先不触发 30s 假死停等，
/// 以及脱战/进场后前向跳过已越过 PullAnchor（含进入 BossArena 且严禁跨越门/转场门控与发卡弯）。
/// </summary>
public sealed class DutyFlowIssue325RegressionTests
{
    private sealed class RecordingFlowPort : IDutyFlowPort
    {
        public List<(bool Active, bool SuspendAutoTarget)> CombatStates { get; } = [];
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) => CombatStates.Add((active, suspendAutoTarget));
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private static string FindFlowPath(string dutyKey)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", dutyKey, "flow.json");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Unable to locate data/packs/_official/duties/{dutyKey}/flow.json.");
    }

    private static DutyFlowDocument LoadOfficialFlow(string dutyKey)
    {
        var json = File.ReadAllText(FindFlowPath(dutyKey));
        var doc = JsonSerializer.Deserialize(json, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var validation = DutyFlowValidator.Validate(doc!);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        Assert.Empty(validation.Issues);
        return doc!;
    }

    private static DutyFlowContext MakeContext(
        Vector3 playerPos,
        float nowSec,
        bool inCombat = false,
        bool encounterInBossBattle = false,
        DutyFlowRoleCategory role = DutyFlowRoleCategory.Caster,
        DutyFlowActor[]? party = null,
        DutyFlowActor[]? nearby = null) => new()
        {
            NowSec = nowSec,
            TerritoryId = 1292u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = inCombat,
            EncounterInBossBattle = encounterInBossBattle,
            PlayerRole = role,
            PlayerGameObjectId = 100UL,
            PlayerPosition = playerPos,
            PartyActors = party ?? [],
            NearbyActors = nearby ?? []
        };

    [Fact]
    public void OfficialFlow1292Pull1ProgressesMonotonicallyWithoutBacktracking()
    {
        var doc = LoadOfficialFlow("d11meso_terminal");
        var pull1 = Assert.Single(doc.Nodes, n => n.Id == "pull_1");
        var wp2 = Assert.Single(doc.Nodes, n => n.Id == "wp_2");

        Assert.Equal(2, pull1.Waypoints.Count);
        var wp2Entry = wp2.Waypoints[0].ToVector3();
        var d0 = Vector3.Distance(pull1.Waypoints[0].ToVector3(), wp2Entry);
        var d1 = Vector3.Distance(pull1.Waypoints[1].ToVector3(), wp2Entry);
        var dEnd = Vector3.Distance(pull1.Position.ToVector3(), wp2Entry);

        Assert.True(d0 > d1 && d1 > dEnd,
            $"pull_1 must approach wp_2 monotonically without backtracking: {d0:F2} -> {d1:F2} -> {dEnd:F2}.");
    }

    [Fact]
    public void DistantTeammateAggroDoesNotAbortPullAnchorPathingUntilWithinEngageRange()
    {
        var doc = LoadOfficialFlow("d11meso_terminal");
        var port = new RecordingFlowPort();
        var engine = new DutyFlowEngine(port);
        var spawn = new Vector3(0.02f, -600f, 196.875f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, spawn, nowSec: 0f).IsValid);

        // 先通过起点路点进入 pull_1 走廊。
        var startStep = engine.Tick(MakeContext(spawn, nowSec: 0.5f));
        Assert.Equal(DutyFlowState.RunningNode, startStep.State);
        Assert.True(startStep.MoveRequest.IsActive);

        // 真机 20:06:35.636 复现：玩家距怪物 42.5y 且未进战，真人坦克与治疗在前方开怪。
        var playerFar = new Vector3(25f, -598f, 178f);
        var humanTank = new DutyFlowActor
        {
            GameObjectId = 200UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Tank,
            Position = new Vector3(63f, -596f, 152f), InCombat = true, IsNpcBuddy = false
        };
        var humanHealer = new DutyFlowActor
        {
            GameObjectId = 201UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Healer,
            Position = new Vector3(58f, -596f, 154f), InCombat = true, IsNpcBuddy = false
        };
        var distantMob = new DutyFlowActor
        {
            GameObjectId = 300UL, DataId = 18510u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            Position = new Vector3(65f, -596f, 151f), InCombat = true, CurrentTargetObjectId = 200UL
        };

        var approachStep = engine.Tick(MakeContext(
            playerFar, nowSec: 6.0f, inCombat: false,
            party: [humanTank, humanHealer],
            nearby: [distantMob]));

        // 远端 42.5y 处不得提前打断寻路进 CombatHold，也不得触发治疗等待抑制战斗。
        Assert.Equal(DutyFlowState.RunningNode, approachStep.State);
        Assert.True(approachStep.MoveRequest.IsActive);
        Assert.False(port.CombatStates[^1].SuspendAutoTarget);

        // 玩家跑到 22y 接敌范围内（<= 28y 法系接敌持战距离）：正常切入 CombatHold 并产出战斗锚点。
        var playerInRange = new Vector3(45f, -597f, 160f);
        var holdStep = engine.Tick(MakeContext(
            playerInRange, nowSec: 9.0f, inCombat: false,
            party: [humanTank, humanHealer],
            nearby: [distantMob]));

        Assert.Equal(DutyFlowState.CombatHold, holdStep.State);
        Assert.True(holdStep.CombatAnchor.IsActive);
        Assert.True(holdStep.CombatAnchor.IsNonBossCombatHold);
    }

    [Fact]
    public void SlopedRampPullRetainsCombatDetectionAndRecentersCombatAnchor()
    {
        var doc = LoadOfficialFlow("d11meso_terminal");
        var port = new RecordingFlowPort();
        var engine = new DutyFlowEngine(port);
        var spawn = new Vector3(0.02f, -600f, 196.875f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, spawn, nowSec: 0f).IsValid);

        // 真机 20:06:44.559 复现：坦克把第一波怪拉上 12.3y 坡道至 (114, -585, 138)，玩家刚爬到坡道中上段 (95, -589, 144)（距怪 ~20y，但距 pull_1 超过 40y 且 ΔY>5y）。
        var playerOnRamp = new Vector3(95f, -589f, 144f);
        var tankTop = new DutyFlowActor
        {
            GameObjectId = 200UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Tank,
            Position = new Vector3(113.4f, -585f, 137.1f), InCombat = true, IsNpcBuddy = false
        };
        var healerTop = new DutyFlowActor
        {
            GameObjectId = 201UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Healer,
            Position = new Vector3(112.3f, -585f, 138.9f), InCombat = true, IsNpcBuddy = false
        };
        var rampMob1 = new DutyFlowActor
        {
            GameObjectId = 301UL, DataId = 18510u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            Position = new Vector3(114.5f, -585f, 140.4f), InCombat = true, CurrentTargetObjectId = 200UL
        };
        var rampMob2 = new DutyFlowActor
        {
            GameObjectId = 302UL, DataId = 18511u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            Position = new Vector3(116.0f, -585f, 134.1f), InCombat = true, CurrentTargetObjectId = 200UL
        };

        var step = engine.Tick(MakeContext(
            playerOnRamp, nowSec: 15.0f, inCombat: false,
            party: [tankTop, healerTop],
            nearby: [rampMob1, rampMob2]));

        Assert.Equal(DutyFlowState.CombatHold, step.State);
        Assert.False(port.CombatStates[^1].SuspendAutoTarget);
        Assert.True(step.CombatAnchor.IsActive);
        Assert.True(step.CombatAnchor.IsNonBossCombatHold);
        // 锚点必须重定到坡顶交战怪群中心附近，而不是锁死在 60y 外的旧 pull_1。
        Assert.True(Vector3.Distance(step.CombatAnchor.AnchorPosition, new Vector3(115.25f, -585f, 137.25f)) < 2.0f,
            $"Expected recentered anchor near ramp pack, got {step.CombatAnchor.AnchorPosition}");
    }

    [Fact]
    public void HealerAheadAfterCombatDoesNotFreezeCasterWhileLaggingHealerStillWaits()
    {
        var doc = LoadOfficialFlow("d11meso_terminal");
        var port = new RecordingFlowPort();
        var engine = new DutyFlowEngine(port);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, new Vector3(0.02f, -600f, 196.875f), nowSec: 0f).IsValid);

        // 场景 A：真机 20:07:21.960 复现（Fight 0004 脱战后）— 玩家在 (112.4, -585, 144.4)，真人治疗领先 30y 跑到前方 (145, -585, 158)。
        var playerPostFight = new Vector3(112.4f, -585f, 144.4f);
        var humanTankAhead = new DutyFlowActor
        {
            GameObjectId = 200UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Tank,
            Position = new Vector3(152f, -585f, 159f), MpRatio = 1f, IsNpcBuddy = false
        };
        var humanHealerAhead = new DutyFlowActor
        {
            GameObjectId = 201UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Healer,
            Position = new Vector3(145f, -585f, 158f), MpRatio = 1f, IsNpcBuddy = false
        };

        var stepAhead = engine.Tick(MakeContext(
            playerPostFight, nowSec: 50f, inCombat: false,
            party: [humanTankAhead, humanHealerAhead]));

        Assert.Equal(DutyFlowState.RunningNode, stepAhead.State);
        Assert.True(stepAhead.MoveRequest.IsActive);
        Assert.False(port.CombatStates[^1].SuspendAutoTarget);

        // 场景 B：即使没有坦克（如单治疗或亲信），治疗在目标方向前方 30y 时仍应继续前进，不触发 30s 停等；
        // 但治疗滞后在后方 28y 时仍正常等待。
        var simpleDoc = new DutyFlowDocument
        {
            TerritoryId = 1292u,
            DutyKey = "healer_dir_test",
            Nodes = [new DutyFlowNode { Id = "p1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(60f, 1f, 0f) }]
        };
        var dirPort = new RecordingFlowPort();
        var dirEngine = new DutyFlowEngine(dirPort);
        Assert.True(dirEngine.Start(simpleDoc, DutyFlowRoleCategory.Caster, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        var npcHealerAhead = new DutyFlowActor
        {
            GameObjectId = 201UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Healer,
            Position = new Vector3(32f, 1f, 0f), MpRatio = 1f, IsNpcBuddy = true
        };
        var moveWhenAhead = dirEngine.Tick(MakeContext(new Vector3(0f, 1f, 0f), nowSec: 1f, party: [npcHealerAhead]));
        Assert.True(moveWhenAhead.MoveRequest.IsActive);
        Assert.False(dirPort.CombatStates[^1].SuspendAutoTarget);

        var npcHealerBehind = new DutyFlowActor
        {
            GameObjectId = 201UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Healer,
            Position = new Vector3(-28f, 1f, 0f), MpRatio = 1f, IsNpcBuddy = true
        };
        var waitWhenBehind = dirEngine.Tick(MakeContext(new Vector3(0f, 1f, 0f), nowSec: 2f, party: [npcHealerBehind]));
        Assert.False(waitWhenBehind.MoveRequest.IsActive);
        Assert.True(dirPort.CombatStates[^1].SuspendAutoTarget);
    }

    [Fact]
    public void ForwardPullCatchUpAdvancesPastBypassedPullAnchorsAndEntersBossArena()
    {
        var doc = LoadOfficialFlow("d11meso_terminal");

        // 1) Fight 0004 结束：在 pull_1 持战后脱战于 (112.4, -585, 144.4)，防抖结束后必须前向衔接至 wp_2 而非倒跑回 pull_1。
        var engine1 = new DutyFlowEngine(new RecordingFlowPort());
        Assert.True(engine1.Start(doc, DutyFlowRoleCategory.Caster, new Vector3(0.02f, -600f, 196.875f), nowSec: 0f).IsValid);
        var fight1 = engine1.Tick(MakeContext(new Vector3(112.415f, -585f, 144.413f), nowSec: 29f, inCombat: true));
        Assert.Equal(DutyFlowState.CombatHold, fight1.State);
        Assert.Equal("pull_1", fight1.NodeId);

        engine1.Tick(MakeContext(new Vector3(112.415f, -585f, 144.413f), nowSec: 50f, inCombat: false));
        var resumed1 = engine1.Tick(MakeContext(new Vector3(112.415f, -585f, 144.413f), nowSec: 50.8f, inCombat: false));
        Assert.Equal("wp_2", resumed1.NodeId);
        Assert.Equal(DutyFlowState.RunningNode, resumed1.State);
        Assert.True(resumed1.MoveRequest.IsActive);

        // 2) Fight 0005 结束：玩家已在 (270.3, -585, 82.7) 脱战，直接衔接至 wp_5 而不是倒跑回 pull_1。
        var engine2 = new DutyFlowEngine(new RecordingFlowPort());
        Assert.True(engine2.Start(doc, DutyFlowRoleCategory.Caster, new Vector3(0.02f, -600f, 196.875f), nowSec: 0f).IsValid);
        var resumed2 = engine2.Tick(MakeContext(new Vector3(270.262f, -585f, 82.666f), nowSec: 80f, inCombat: false));
        Assert.Equal("wp_5", resumed2.NodeId);
        Assert.Equal(DutyFlowState.RunningNode, resumed2.State);
        Assert.True(resumed2.MoveRequest.IsActive);

        // 3) Fight 0006 进场：玩家跨入 Boss 1 边缘 (269.472, -582.5, 32.634) 开战，立即衔接至 boss_1_d111chirurgeon_general
        //    并继续向场内安全内缩区步进，进入场地内部 (268.83, -582.5, 10.84) 后确认 IsInsideBossArena=true。
        var engine3 = new DutyFlowEngine(new RecordingFlowPort());
        Assert.True(engine3.Start(doc, DutyFlowRoleCategory.Caster, new Vector3(0.02f, -600f, 196.875f), nowSec: 0f).IsValid);
        var boss1Actor = new DutyFlowActor
        {
            GameObjectId = 400UL, DataId = 18575u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            IsBoss = true, InCombat = true, Position = new Vector3(270.008f, -582.5f, 13.382f)
        };
        var boss1EdgeStep = engine3.Tick(MakeContext(
            new Vector3(269.472f, -582.5f, 32.634f), nowSec: 120f, inCombat: true,
            encounterInBossBattle: true, nearby: [boss1Actor]));
        Assert.Equal("boss_1_d111chirurgeon_general", boss1EdgeStep.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, boss1EdgeStep.State);
        Assert.True(boss1EdgeStep.CombatAnchor.IsBossArena);
        Assert.True(boss1EdgeStep.MoveRequest.IsActive);

        var boss1InsideStep = engine3.Tick(MakeContext(
            new Vector3(268.83f, -582.5f, 10.84f), nowSec: 123f, inCombat: true,
            encounterInBossBattle: true, nearby: [boss1Actor]));
        Assert.Equal("boss_1_d111chirurgeon_general", boss1InsideStep.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, boss1InsideStep.State);
        Assert.True(boss1InsideStep.CombatAnchor.IsBossArena);
        Assert.True(boss1InsideStep.CombatAnchor.IsInsideBossArena);
        Assert.False(boss1InsideStep.MoveRequest.IsActive);
    }

    [Fact]
    public void ForwardPullCatchUpNeverSkipsMandatoryGatesOrHairpinWalls()
    {
        // 1) 中间存在 Interactable 门控时，绝不得跨过门直接跳到下游 PullAnchor 或 BossArena。
        var gatedDoc = new DutyFlowDocument
        {
            TerritoryId = 1292u,
            DutyKey = "gate_guard_test",
            Nodes =
            [
                new DutyFlowNode { Id = "pull_1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(20f, 1f, 0f) },
                new DutyFlowNode { Id = "door_1", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Door, DataId = 20001u, Position = new DutyFlowVector3(45f, 1f, 0f) },
                new DutyFlowNode { Id = "pull_2", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(70f, 1f, 0f) },
                new DutyFlowNode
                {
                    Id = "boss_1", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 18575u,
                    Position = new DutyFlowVector3(95f, 1f, 0f),
                    ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new DutyFlowVector3(95f, 1f, 0f), Radius = 18f }
                }
            ]
        };

        var gatedEngine = new DutyFlowEngine(new RecordingFlowPort());
        Assert.True(gatedEngine.Start(gatedDoc, DutyFlowRoleCategory.Caster, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        var stepAtPull2 = gatedEngine.Tick(MakeContext(new Vector3(70f, 1f, 0f), nowSec: 10f));
        Assert.Equal("pull_1", stepAtPull2.NodeId);

        var stepAtBoss = gatedEngine.Tick(MakeContext(new Vector3(95f, 1f, 0f), nowSec: 11f, inCombat: true, encounterInBossBattle: true));
        Assert.Equal("pull_1", stepAtBoss.NodeId);

        // 2) 发卡弯：起点 (0,1,0) 距折返后的 pull_2 (10,1,5) 仅 11.2y，但尚未出发通过 pull_1 (0,1,40)，绝不得隔墙误跳。
        var hairpinDoc = new DutyFlowDocument
        {
            TerritoryId = 1292u,
            DutyKey = "hairpin_guard_test",
            Nodes =
            [
                new DutyFlowNode { Id = "pull_1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 1f, 40f) },
                new DutyFlowNode { Id = "pull_2", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10f, 1f, 5f) }
            ]
        };
        var hairpinEngine = new DutyFlowEngine(new RecordingFlowPort());
        Assert.True(hairpinEngine.Start(hairpinDoc, DutyFlowRoleCategory.Caster, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        var hairpinStep = hairpinEngine.Tick(MakeContext(new Vector3(0f, 1f, 0f), nowSec: 1f));
        Assert.Equal("pull_1", hairpinStep.NodeId);
        Assert.True(hairpinStep.MoveRequest.IsActive);
        Assert.Equal(new Vector3(0f, 1f, 40f), hairpinStep.MoveRequest.TargetPosition);
    }
}
