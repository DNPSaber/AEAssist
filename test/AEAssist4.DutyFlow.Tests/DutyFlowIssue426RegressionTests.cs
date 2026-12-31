using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #426 创造环境极北造物院（d04ktisis_hyperboreia）老一战后跨楼层小怪仇恨导致流程卡死的回归测试。
/// </summary>
public sealed class DutyFlowIssue426RegressionTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public bool LastCombatActive { get; private set; }
        public bool LastSuspendAutoTarget { get; private set; }

        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;

        public void SetCombatActive(bool active, bool suspendAutoTarget)
        {
            LastCombatActive = active;
            LastSuspendAutoTarget = suspendAutoTarget;
        }

        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private static DutyFlowDocument LoadKtisisFlow()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? flowPath = null;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d04ktisis_hyperboreia", "flow.json");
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

    private static DutyFlowActor MakeEnemy(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        bool isBoss = false,
        bool isDead = false,
        bool isHostile = true,
        bool inCombat = true) => new()
    {
        GameObjectId = objectId,
        DataId = dataId,
        Kind = DutyFlowActorKind.Enemy,
        Position = pos,
        HpRatio = isDead ? 0f : 1f,
        MpRatio = 1f,
        IsDead = isDead,
        IsHostile = isHostile,
        InCombat = inCombat,
        IsBoss = isBoss
    };

    private static DutyFlowActor[] MakeUpperFloorMobs(bool inCombat = true) =>
    [
        MakeEnemy(1073746485UL, 13919u, new Vector3(-146.074f, 624.003f, 57.65f), inCombat: inCombat),
        MakeEnemy(1073746486UL, 13919u, new Vector3(-139.878f, 624.003f, 62.058f), inCombat: inCombat),
        MakeEnemy(1073746487UL, 13919u, new Vector3(-137.21f, 624.003f, 53.358f), inCombat: inCombat),
        MakeEnemy(1073746480UL, 13613u, new Vector3(-86.508f, 625.479f, 66.081f), inCombat: inCombat),
        MakeEnemy(1073746481UL, 13613u, new Vector3(-87.347f, 625.479f, 92.515f), inCombat: inCombat),
        MakeEnemy(1073746482UL, 13613u, new Vector3(-86.759f, 625.479f, 79.638f), inCombat: inCombat),
        MakeEnemy(1073746483UL, 13612u, new Vector3(-79.813f, 625.609f, 88.696f), inCombat: inCombat),
        MakeEnemy(1073746484UL, 13612u, new Vector3(-81.239f, 625.609f, 72.055f), inCombat: inCombat)
    ];

    private static DutyFlowContext MakeContext(
        float nowSec,
        Vector3 playerPos,
        bool inCombat,
        bool encounterInBossBattle,
        DutyFlowActor[] actors,
        bool isBetweenAreas = false) => new()
    {
        NowSec = nowSec,
        TerritoryId = 974u,
        InDuty = true,
        IsDutyStarted = true,
        InCombat = inCombat,
        EncounterInBossBattle = encounterInBossBattle,
        IsBetweenAreas = isBetweenAreas,
        PlayerRole = DutyFlowRoleCategory.Caster,
        PlayerPosition = playerPos,
        NearbyActors = actors
    };

    [Fact]
    public void Issue426_KtisisBoss1ConfirmsDefeatAndAdvancesThroughTransitionDespiteUpperFloorAggro()
    {
        var doc = LoadKtisisFlow();
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var boss1Index = doc.Nodes.FindIndex(n => n.Id == "boss_1_d041lyssa");
        Assert.Equal(6, boss1Index);

        var bossRoomPos = new Vector3(-132.724f, 496f, 55.637f);
        var aliveBoss = MakeEnemy(1073746380UL, 13091u, new Vector3(-133.196f, 496f, 55.222f), isBoss: true, isDead: false, inCombat: true);
        var deadBoss = MakeEnemy(1073746380UL, 13091u, new Vector3(-133.196f, 496f, 55.222f), isBoss: true, isDead: true, isHostile: false, inCombat: false);
        var upperMobs = MakeUpperFloorMobs();
        DutyFlowActor[] postBossActors = [deadBoss, .. upperMobs];

        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, boss1Index, MakeContext(0f, bossRoomPos, true, true, [aliveBoss])).IsValid);

        // 老一战斗中正常保持 CombatHold。
        var duringBoss = engine.Tick(MakeContext(0.5f, bossRoomPos, true, true, [aliveBoss]));
        Assert.Equal(DutyFlowState.CombatHold, duringBoss.State);
        Assert.Equal("boss_1_d041lyssa", engine.GetDebugSnapshot(bossRoomPos, 0.5f).NodeId);

        // 老一倒下后二层小怪立即刷新并维持 inCombat=true（非 Boss 战），应正常走完 3s BossGoneConfirm 并推进至 wp_7。
        var afterKill0 = engine.Tick(MakeContext(1.0f, bossRoomPos, true, false, postBossActors));
        Assert.Equal(DutyFlowState.CombatHold, afterKill0.State);
        Assert.Equal("boss_1_d041lyssa", engine.GetDebugSnapshot(bossRoomPos, 1.0f).NodeId);

        var afterKill2 = engine.Tick(MakeContext(3.5f, bossRoomPos, true, false, postBossActors));
        Assert.Equal(DutyFlowState.CombatHold, afterKill2.State);
        Assert.Equal("boss_1_d041lyssa", engine.GetDebugSnapshot(bossRoomPos, 3.5f).NodeId);

        var advanceToWp7 = engine.Tick(MakeContext(4.2f, bossRoomPos, true, false, postBossActors));
        Assert.Equal("wp_7", engine.GetDebugSnapshot(bossRoomPos, 4.2f).NodeId);
        Assert.Equal(DutyFlowState.RunningNode, advanceToWp7.State);

        var moveWp7 = engine.Tick(MakeContext(4.4f, bossRoomPos, true, false, postBossActors));
        Assert.Equal("wp_7", engine.GetDebugSnapshot(bossRoomPos, 4.4f).NodeId);
        Assert.Equal(DutyFlowState.RunningNode, moveWp7.State);
        Assert.True(moveWp7.MoveRequest.IsActive);
        Assert.False(port.LastCombatActive);
        Assert.True(port.LastSuspendAutoTarget);

        // 沿 wp_7 途经路点推进至 trans_8（全程维持二层仇恨 inCombat=true）。
        var wp7Node = doc.Nodes[7];
        _ = engine.Tick(MakeContext(5.0f, wp7Node.Waypoints[0].ToVector3(), true, false, postBossActors));
        _ = engine.Tick(MakeContext(5.5f, wp7Node.Waypoints[1].ToVector3(), true, false, postBossActors));
        // 已经站在 wp_7 / trans_8 同坐标时，跨楼层仇恨下应直接进入 WaitingTransition（而不是被 CombatHold 拦截）。
        var reachWp7 = engine.Tick(MakeContext(6.0f, wp7Node.Position.ToVector3(), true, false, postBossActors));
        Assert.Equal("trans_8", engine.GetDebugSnapshot(wp7Node.Position.ToVector3(), 6.0f).NodeId);
        Assert.Equal(DutyFlowState.RunningNode, reachWp7.State);

        var enterTrans8 = engine.Tick(MakeContext(6.2f, wp7Node.Position.ToVector3(), true, false, postBossActors));
        Assert.Equal("trans_8", engine.GetDebugSnapshot(wp7Node.Position.ToVector3(), 6.2f).NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, enterTrans8.State);

        // 切图落到二层 (-155.835, 624, -2.537) 后进入 pull_9 并立即恢复战斗态。
        var upperLandingPos = new Vector3(-155.835f, 624f, -2.537f);
        _ = engine.Tick(MakeContext(8.0f, upperLandingPos, true, false, upperMobs));
        Assert.Equal("pull_9", engine.GetDebugSnapshot(upperLandingPos, 8.0f).NodeId);
        var landedHold = engine.Tick(MakeContext(8.1f, upperLandingPos, true, false, upperMobs));
        Assert.Equal(DutyFlowState.CombatHold, landedHold.State);
        Assert.True(port.LastCombatActive);
        Assert.False(port.LastSuspendAutoTarget);
    }

    [Fact]
    public void Issue426_PullAnchorWp7AdvancesAcrossTrans8WhenEarlyTransitionLandsInCombat()
    {
        var doc = LoadKtisisFlow();
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var wp7Index = doc.Nodes.FindIndex(n => n.Id == "wp_7");
        Assert.Equal(7, wp7Index);

        var wp7Start = new Vector3(-144.627f, 496f, 37.923f);
        var upperMobs = MakeUpperFloorMobs();
        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, wp7Index, MakeContext(0f, wp7Start, false, false, [])).IsValid);

        // 途中提前踩到 trans_8 切图落到二层并瞬间进入同层战斗，须立即经 trans_8 衔接至 pull_9 而非滞留 wp_7。
        var upperLandingPos = new Vector3(-155.835f, 624f, -2.537f);
        var toTrans8 = engine.Tick(MakeContext(2.0f, upperLandingPos, true, false, upperMobs));
        Assert.Equal("trans_8", engine.GetDebugSnapshot(upperLandingPos, 2.0f).NodeId);
        Assert.Equal(DutyFlowState.RunningNode, toTrans8.State);

        var advanceToPull9 = engine.Tick(MakeContext(2.1f, upperLandingPos, true, false, upperMobs));
        Assert.Equal("pull_9", engine.GetDebugSnapshot(upperLandingPos, 2.1f).NodeId);
        Assert.Equal(DutyFlowState.RunningNode, advanceToPull9.State);

        var step = engine.Tick(MakeContext(2.2f, upperLandingPos, true, false, upperMobs));
        Assert.Equal("pull_9", engine.GetDebugSnapshot(upperLandingPos, 2.2f).NodeId);
        Assert.Equal(DutyFlowState.CombatHold, step.State);
        Assert.True(port.LastCombatActive);
        Assert.False(port.LastSuspendAutoTarget);
    }

    [Fact]
    public void Issue426_SafetyGuardsKeepCombatHoldForSameFloorCombatBossBattleAndUnengagedBoss()
    {
        var doc = LoadKtisisFlow();
        var boss1Index = doc.Nodes.FindIndex(n => n.Id == "boss_1_d041lyssa");
        var bossRoomPos = new Vector3(-132.724f, 496f, 55.637f);
        var deadBoss = MakeEnemy(1073746380UL, 13091u, new Vector3(-133.196f, 496f, 55.222f), isBoss: true, isDead: true, isHostile: false, inCombat: false);
        var sameFloorMob = MakeEnemy(999UL, 13919u, new Vector3(-135f, 496.5f, 56f), inCombat: true);
        var upperMobs = MakeUpperFloorMobs();

        // 1. 同楼层仍有活怪时绝不确认击杀推进。
        var engine1 = new DutyFlowEngine(new StubFlowPort());
        DutyFlowActor[] mixedActors = [deadBoss, sameFloorMob, .. upperMobs];
        Assert.True(engine1.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, boss1Index, MakeContext(0f, bossRoomPos, true, false, mixedActors)).IsValid);
        _ = engine1.Tick(MakeContext(0.5f, bossRoomPos, true, false, mixedActors));
        var holdSameFloor = engine1.Tick(MakeContext(5.0f, bossRoomPos, true, false, mixedActors));
        Assert.Equal(DutyFlowState.CombatHold, holdSameFloor.State);
        Assert.Equal("boss_1_d041lyssa", engine1.GetDebugSnapshot(bossRoomPos, 5.0f).NodeId);

        // 2. EncounterInBossBattle 为真时即使只有高空怪也绝不确认击杀推进。
        var engine2 = new DutyFlowEngine(new StubFlowPort());
        DutyFlowActor[] deadAndUpper = [deadBoss, .. upperMobs];
        Assert.True(engine2.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, boss1Index, MakeContext(0f, bossRoomPos, true, true, deadAndUpper)).IsValid);
        _ = engine2.Tick(MakeContext(0.5f, bossRoomPos, true, true, deadAndUpper));
        var holdBossBattle = engine2.Tick(MakeContext(5.0f, bossRoomPos, true, true, deadAndUpper));
        Assert.Equal(DutyFlowState.CombatHold, holdBossBattle.State);
        Assert.Equal("boss_1_d041lyssa", engine2.GetDebugSnapshot(bossRoomPos, 5.0f).NodeId);

        // 3. 未开打首领且无尸体时，即使存在跨楼层活怪与 inCombat=true 也绝不跳过 BossArena。
        var engine3 = new DutyFlowEngine(new StubFlowPort());
        var aliveBoss = MakeEnemy(1073746380UL, 13091u, new Vector3(-133.196f, 496f, 55.222f), isBoss: true, isDead: false, inCombat: false);
        DutyFlowActor[] unengagedActors = [aliveBoss, .. upperMobs];
        Assert.True(engine3.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, boss1Index, MakeContext(0f, bossRoomPos, true, false, unengagedActors)).IsValid);
        var unengaged = engine3.Tick(MakeContext(5.0f, bossRoomPos, true, false, unengagedActors));
        Assert.Equal(DutyFlowState.CombatHold, unengaged.State);
        Assert.Equal("boss_1_d041lyssa", engine3.GetDebugSnapshot(bossRoomPos, 5.0f).NodeId);
    }

    [Fact]
    public void Issue426_InteractAndReturnTransitionsStillHoldDuringCrossFloorCombat()
    {
        var upperMobs = MakeUpperFloorMobs();
        var lowerPos = new Vector3(-133f, 496f, 20f);

        var interactDoc = new DutyFlowDocument
        {
            TerritoryId = 974u,
            DutyKey = "test_interact_trans",
            DisplayName = "test_interact_trans",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "t_interact",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = DutyFlowVector3.FromVector3(lowerPos),
                    DataId = 2001234u,
                    ExpectedDestination = DutyFlowVector3.FromVector3(new Vector3(-144f, 624f, 18f))
                }
            ]
        };

        var engine1 = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine1.Start(interactDoc, DutyFlowRoleCategory.Caster, lowerPos, 0f).IsValid);
        Assert.Equal(DutyFlowState.CombatHold, engine1.Tick(MakeContext(1f, lowerPos, true, false, upperMobs)).State);

        var returnDoc = new DutyFlowDocument
        {
            TerritoryId = 974u,
            DutyKey = "test_return_trans",
            DisplayName = "test_return_trans",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "t_return",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = DutyFlowVector3.FromVector3(lowerPos),
                    UseReturnSpell = true,
                    ExpectedDestination = DutyFlowVector3.FromVector3(new Vector3(0f, 500f, 218f))
                }
            ]
        };

        var engine2 = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine2.Start(returnDoc, DutyFlowRoleCategory.Caster, lowerPos, 0f).IsValid);
        Assert.Equal(DutyFlowState.CombatHold, engine2.Tick(MakeContext(1f, lowerPos, true, false, upperMobs)).State);
    }

    [Fact]
    public void Issue426_PostCombatWaveGraceStillWaitsWhenOnlyCrossFloorMobsRemain()
    {
        var lowerPos = new Vector3(0f, 496f, 0f);
        var nextPos = new Vector3(0f, 496f, 20f);
        var wave1Mob = MakeEnemy(1UL, 13919u, new Vector3(2f, 496f, 0f), inCombat: true);
        var upperMobs = MakeUpperFloorMobs();

        var doc = new DutyFlowDocument
        {
            TerritoryId = 974u,
            DutyKey = "test_wave_grace",
            DisplayName = "test_wave_grace",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_wave",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(lowerPos),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 15f,
                    PostCombatWaveGraceSec = 5f
                },
                new DutyFlowNode
                {
                    Id = "pull_next",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(nextPos),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 15f
                }
            ]
        };

        var engine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, lowerPos, 0f).IsValid);
        Assert.Equal(DutyFlowState.CombatHold, engine.Tick(MakeContext(1f, lowerPos, true, false, [wave1Mob])).State);

        // 波次 1 死亡但二层有怪维持 inCombat=true：仍须走满 5s PostCombatWaveGraceSec。
        Assert.Equal(DutyFlowState.CombatHold, engine.Tick(MakeContext(2f, lowerPos, true, false, upperMobs)).State);
        Assert.Equal(DutyFlowState.CombatHold, engine.Tick(MakeContext(6.5f, lowerPos, true, false, upperMobs)).State);
        var afterGrace = engine.Tick(MakeContext(7.1f, lowerPos, true, false, upperMobs));
        Assert.Equal("pull_next", engine.GetDebugSnapshot(lowerPos, 7.1f).NodeId);
        Assert.Equal(DutyFlowState.RunningNode, afterGrace.State);
    }
}
