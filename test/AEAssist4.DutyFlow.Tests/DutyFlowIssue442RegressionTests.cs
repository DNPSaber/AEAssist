using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #442 丛林竞流生息河岸（<c>d_y6d1_1167</c>）船段三波原地等待、东侧门直走下船以及岸上/老一/第一梯子后弯道路径修正的回归测试。
/// </summary>
public sealed class DutyFlowIssue442RegressionTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities =>
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public bool LastCombatActive { get; private set; }
        public bool LastSuspendAutoTarget { get; private set; }

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) =>
            DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;

        public void SetCombatActive(bool active, bool suspendAutoTarget)
        {
            LastCombatActive = active;
            LastSuspendAutoTarget = suspendAutoTarget;
        }
    }

    private static DutyFlowDocument LoadIhuykatumuFlow()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? flowPath = null;
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d_y6d1_1167", "flow.json");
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

    private static DutyFlowContext MakeContext(
        float nowSec,
        Vector3 playerPos,
        bool inCombat = false,
        DutyFlowActor[]? party = null,
        DutyFlowActor[]? nearby = null) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1167u,
        InDuty = true,
        IsDutyStarted = true,
        InCombat = inCombat,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerGameObjectId = 268566687UL,
        PlayerPosition = playerPos,
        PartyActors = party ?? [],
        NearbyActors = nearby ?? []
    };

    private static DutyFlowActor MakeNpc(ulong id, Vector3 pos, DutyFlowRoleCategory role, bool inCombat = false) => new()
    {
        GameObjectId = id,
        Kind = DutyFlowActorKind.PartyMember,
        Role = role,
        IsNpcBuddy = true,
        HpRatio = 1f,
        MpRatio = 1f,
        InCombat = inCombat,
        Position = pos
    };

    [Fact]
    public void Issue442_IhuykatumuFlow_PassesStrictValidationAndHasBoatWavesDisembarkAndOnRoadWaypoints()
    {
        var doc = LoadIhuykatumuFlow();
        var validation = DutyFlowValidator.Validate(doc);
        var errors = validation.Issues.Where(i => i.Severity == DutyFlowValidationSeverity.Error).ToList();
        Assert.Empty(errors);

        var touchedNodeIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "wait_boat_wave1",
            "pull_2",
            "wait_boat_wave2",
            "pull_boat_wave2",
            "wait_boat_wave3",
            "pull_boat_wave3",
            "wait_boat_dock",
            "trans_boat_disembark",
            "lgb_wp_5",
            "wp_6",
            "lgb_wp_19",
            "lgb_wp_ladder1_road",
            "pull_10"
        };
        var touchedWarnings = validation.Issues
            .Where(i => i.Severity == DutyFlowValidationSeverity.Warning && i.NodeId is not null && touchedNodeIds.Contains(i.NodeId))
            .ToList();
        Assert.Empty(touchedWarnings);

        var wave1Wait = Assert.Single(doc.Nodes, n => n.Id == "wait_boat_wave1");
        Assert.Equal(DutyFlowNodeKind.Wait, wave1Wait.Kind);
        Assert.Equal(DutyFlowWaitCondition.InCombat, wave1Wait.WaitCondition);

        var pull1 = Assert.Single(doc.Nodes, n => n.Id == "pull_2");
        Assert.Equal(DutyFlowNodeKind.PullAnchor, pull1.Kind);

        var wave2Wait = Assert.Single(doc.Nodes, n => n.Id == "wait_boat_wave2");
        Assert.Equal(DutyFlowNodeKind.Wait, wave2Wait.Kind);
        Assert.Equal(DutyFlowWaitCondition.InCombat, wave2Wait.WaitCondition);

        var pull2 = Assert.Single(doc.Nodes, n => n.Id == "pull_boat_wave2");
        Assert.Equal(DutyFlowNodeKind.PullAnchor, pull2.Kind);

        var wave3Wait = Assert.Single(doc.Nodes, n => n.Id == "wait_boat_wave3");
        Assert.Equal(DutyFlowNodeKind.Wait, wave3Wait.Kind);
        Assert.Equal(DutyFlowWaitCondition.InCombat, wave3Wait.WaitCondition);

        var pull3 = Assert.Single(doc.Nodes, n => n.Id == "pull_boat_wave3");
        Assert.Equal(DutyFlowNodeKind.PullAnchor, pull3.Kind);

        var dockWait = Assert.Single(doc.Nodes, n => n.Id == "wait_boat_dock");
        Assert.Equal(DutyFlowNodeKind.Wait, dockWait.Kind);
        Assert.Equal(DutyFlowWaitCondition.None, dockWait.WaitCondition);
        Assert.True(dockWait.WaitTimeoutSec >= 10f);

        var disembark = Assert.Single(doc.Nodes, n => n.Id == "trans_boat_disembark");
        Assert.Equal(DutyFlowNodeKind.Transition, disembark.Kind);
        Assert.True(disembark.BypassNavmesh);
        Assert.True(disembark.DirectMoveDurationSec >= 40f);
        Assert.True(disembark.TransitionTimeoutSec >= 80f);
        Assert.NotNull(disembark.ExpectedDestination);
        Assert.True(disembark.ExpectedDestination!.Value.Y < -200f);

        var wp5 = Assert.Single(doc.Nodes, n => n.Id == "lgb_wp_5");
        Assert.True(wp5.Position.Y > -204f);
        Assert.True(wp5.Position.Z > -50f);

        var wp19 = Assert.Single(doc.Nodes, n => n.Id == "lgb_wp_19");
        Assert.True(wp19.Position.X >= 45f);
        Assert.True(wp19.Position.Z >= -146f);

        var ladderRoad = Assert.Single(doc.Nodes, n => n.Id == "lgb_wp_ladder1_road");
        Assert.True(ladderRoad.Position.X >= 205f);
    }

    [Fact]
    public void Issue442_IhuykatumuBoatThreeWavesAndDisembark_StaysOnBoatBetweenWavesThenDirectWalksOffEastDoor()
    {
        var doc = LoadIhuykatumuFlow();
        var engine = new DutyFlowEngine(new StubFlowPort());
        var boatCenter = new Vector3(-69f, -194f, -31.5f);
        var wait1Pos = doc.Nodes[0].Position.ToVector3();
        var party = new[]
        {
            MakeNpc(1UL, boatCenter, DutyFlowRoleCategory.Tank),
            MakeNpc(2UL, boatCenter, DutyFlowRoleCategory.Healer),
            MakeNpc(3UL, boatCenter, DutyFlowRoleCategory.Ranged)
        };

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, wait1Pos, nowSec: 0f).IsValid);

        // wait_1 在船头等待 10s 后推进至 wait_boat_wave1。
        Assert.Equal("wait_1", engine.Tick(MakeContext(0f, wait1Pos, party: party)).NodeId);
        var toWave1 = engine.Tick(MakeContext(10.5f, wait1Pos, party: party));
        Assert.Equal("wait_boat_wave1", toWave1.NodeId);

        // 走到船中央等待第 1 波开战。
        var waitWave1 = engine.Tick(MakeContext(11f, boatCenter, inCombat: false, party: party));
        Assert.Equal("wait_boat_wave1", waitWave1.NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, waitWave1.State);
        Assert.False(waitWave1.MoveRequest.IsActive);

        // 第 1 波进战 -> 推进到 pull_2 并进入 CombatHold。
        var wave1Trigger = engine.Tick(MakeContext(12f, boatCenter, inCombat: true, party: party));
        Assert.Equal("pull_2", wave1Trigger.NodeId);
        var wave1Hold = engine.Tick(MakeContext(12.5f, boatCenter, inCombat: true, party: party));
        Assert.Equal("pull_2", wave1Hold.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, wave1Hold.State);

        // 第 1 波脱战后经过 postCombatWaveGraceSec(2s) 推进到 wait_boat_wave2。
        engine.Tick(MakeContext(38f, boatCenter, inCombat: false, party: party));
        var wave2GapStart = engine.Tick(MakeContext(40.5f, boatCenter, inCombat: false, party: party));
        Assert.Equal("wait_boat_wave2", wave2GapStart.NodeId);
        var wave2GapMid = engine.Tick(MakeContext(46.5f, boatCenter, inCombat: false, party: party));
        Assert.Equal("wait_boat_wave2", wave2GapMid.NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, wave2GapMid.State);
        Assert.False(wave2GapMid.MoveRequest.IsActive);

        // 第 2 波进战 -> 推进到 pull_boat_wave2 并进入 CombatHold。
        Assert.Equal("pull_boat_wave2", engine.Tick(MakeContext(47f, boatCenter, inCombat: true, party: party)).NodeId);
        var wave2Hold = engine.Tick(MakeContext(47.5f, boatCenter, inCombat: true, party: party));
        Assert.Equal("pull_boat_wave2", wave2Hold.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, wave2Hold.State);

        // 第 2 波脱战后 33s 穿瀑布空窗全程留在 wait_boat_wave3 原地等待。
        engine.Tick(MakeContext(82f, boatCenter, inCombat: false, party: party));
        Assert.Equal("wait_boat_wave3", engine.Tick(MakeContext(84.5f, boatCenter, inCombat: false, party: party)).NodeId);
        var wave3GapLate = engine.Tick(MakeContext(117.5f, boatCenter, inCombat: false, party: party));
        Assert.Equal("wait_boat_wave3", wave3GapLate.NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, wave3GapLate.State);
        Assert.False(wave3GapLate.MoveRequest.IsActive);

        // 第 3 波进战 -> 推进到 pull_boat_wave3 并进入 CombatHold。
        Assert.Equal("pull_boat_wave3", engine.Tick(MakeContext(118f, boatCenter, inCombat: true, party: party)).NodeId);
        var wave3Hold = engine.Tick(MakeContext(118.5f, boatCenter, inCombat: true, party: party));
        Assert.Equal("pull_boat_wave3", wave3Hold.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, wave3Hold.State);

        // 第 3 波脱战 4s 后先推进到 wait_boat_dock 在船中央原地等待靠岸 12s，再推进到 trans_boat_disembark。
        engine.Tick(MakeContext(150f, boatCenter, inCombat: false, party: party));
        var toDockWait = engine.Tick(MakeContext(154.5f, boatCenter, inCombat: false, party: party));
        Assert.Equal("wait_boat_dock", toDockWait.NodeId);
        var dockWaiting = engine.Tick(MakeContext(160f, boatCenter, inCombat: false, party: party));
        Assert.Equal("wait_boat_dock", dockWaiting.NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, dockWaiting.State);
        Assert.False(dockWaiting.MoveRequest.IsActive);
        var toDisembark = engine.Tick(MakeContext(172.5f, boatCenter, inCombat: false, party: party));
        Assert.Equal("trans_boat_disembark", toDisembark.NodeId);

        // 先走前置路点 (-65.5, -194, -30.8)，再到达东侧门 (-61, -194, -30.8) 开始正东直走跳落。
        var wpDoorApproach = new Vector3(-65.5f, -194f, -30.8f);
        var doorEdge = new Vector3(-61f, -194f, -30.8f);
        var approachStep = engine.Tick(MakeContext(173.5f, wpDoorApproach, party: party));
        Assert.Equal("trans_boat_disembark", approachStep.NodeId);
        Assert.Equal(DutyFlowState.RunningNode, approachStep.State);

        var jumpStart = engine.Tick(MakeContext(174.5f, doorEdge, party: party));
        Assert.Equal("trans_boat_disembark", jumpStart.NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, jumpStart.State);
        Assert.True(jumpStart.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, jumpStart.MoveRequest.TravelMode);
        Assert.True(jumpStart.MoveRequest.DirectMoveDirectionXZ.X > 0.99f);

        // 落到河滩 (-52, -202.846, -31) 后立即推进到岸上 lgb_wp_5 并朝 (-35, -202.849, -33.5) 行进。
        var shoreLanding = new Vector3(-52f, -202.846f, -31f);
        var landed = engine.Tick(MakeContext(176.5f, shoreLanding, party: party));
        Assert.Equal("lgb_wp_5", landed.NodeId);

        var toShoreMid = engine.Tick(MakeContext(176.7f, shoreLanding, party: party));
        Assert.Equal("lgb_wp_5", toShoreMid.NodeId);
        Assert.True(toShoreMid.MoveRequest.IsActive);
        Assert.Equal(-35f, toShoreMid.MoveRequest.TargetPosition.X, 1);
        Assert.Equal(-202.849f, toShoreMid.MoveRequest.TargetPosition.Y, 2);
        Assert.Equal(-33.5f, toShoreMid.MoveRequest.TargetPosition.Z, 1);
    }

    [Fact]
    public void Issue442_IhuykatumuBoss1ToLgWp20_FollowsOnRoadBendWithoutWallStuck()
    {
        var doc = LoadIhuykatumuFlow();
        var boss1Idx = doc.Nodes.FindIndex(n => n.Id == "boss_1_d_y6d1_1167_b1");
        Assert.True(boss1Idx >= 0);
        var boss1Node = doc.Nodes[boss1Idx];
        var wp19Node = doc.Nodes[boss1Idx + 1];
        Assert.Equal("lgb_wp_19", wp19Node.Id);
        Assert.Equal("lgb_wp_20", doc.Nodes[boss1Idx + 2].Id);

        var engine = new DutyFlowEngine(new StubFlowPort());
        var boss1Pos = boss1Node.Position.ToVector3();
        var party = new[]
        {
            MakeNpc(1UL, boss1Pos, DutyFlowRoleCategory.Tank),
            MakeNpc(2UL, boss1Pos, DutyFlowRoleCategory.Healer),
            MakeNpc(3UL, boss1Pos, DutyFlowRoleCategory.Ranged)
        };
        var bossActor = new DutyFlowActor
        {
            GameObjectId = 0x40002F7AUL,
            DataId = boss1Node.PrimaryBossDataId,
            Kind = DutyFlowActorKind.Enemy,
            IsBoss = true,
            IsHostile = true,
            InCombat = true,
            HpRatio = 0.8f,
            MpRatio = 1f,
            Position = boss1Pos
        };

        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Melee, boss1Idx, MakeContext(0f, boss1Pos, party: party)).IsValid);
        Assert.Equal(DutyFlowState.CombatHold, engine.Tick(MakeContext(0.5f, boss1Pos, inCombat: true, party: party, nearby: [bossActor])).State);

        // 老一倒地脱战 3s 后推进至 lgb_wp_19，先经 wp[0]=(37, -202.085, -135) 再到 (49, -202.155, -143.5)。
        engine.Tick(MakeContext(10f, boss1Pos, inCombat: false, party: party));
        var afterBoss = engine.Tick(MakeContext(13.5f, boss1Pos, inCombat: false, party: party));
        Assert.Equal("lgb_wp_19", afterBoss.NodeId);

        var toWp0 = engine.Tick(MakeContext(13.7f, boss1Pos, inCombat: false, party: party));
        Assert.Equal("lgb_wp_19", toWp0.NodeId);
        Assert.True(toWp0.MoveRequest.IsActive);
        Assert.Equal(37f, toWp0.MoveRequest.TargetPosition.X, 1);
        Assert.Equal(-202.085f, toWp0.MoveRequest.TargetPosition.Y, 2);
        Assert.Equal(-135f, toWp0.MoveRequest.TargetPosition.Z, 1);

        var wp0Pos = wp19Node.Waypoints[0].ToVector3();
        var partyAtWp0 = new[]
        {
            MakeNpc(1UL, wp0Pos, DutyFlowRoleCategory.Tank),
            MakeNpc(2UL, wp0Pos, DutyFlowRoleCategory.Healer),
            MakeNpc(3UL, wp0Pos, DutyFlowRoleCategory.Ranged)
        };
        var toWp19Anchor = engine.Tick(MakeContext(15f, wp0Pos, inCombat: false, party: partyAtWp0));
        Assert.Equal("lgb_wp_19", toWp19Anchor.NodeId);
        Assert.True(toWp19Anchor.MoveRequest.IsActive);
        Assert.Equal(49f, toWp19Anchor.MoveRequest.TargetPosition.X, 1);
        Assert.Equal(-202.155f, toWp19Anchor.MoveRequest.TargetPosition.Y, 2);
        Assert.Equal(-143.5f, toWp19Anchor.MoveRequest.TargetPosition.Z, 1);

        var wp19Pos = wp19Node.Position.ToVector3();
        var partyAtWp19 = new[]
        {
            MakeNpc(1UL, wp19Pos, DutyFlowRoleCategory.Tank),
            MakeNpc(2UL, wp19Pos, DutyFlowRoleCategory.Healer),
            MakeNpc(3UL, wp19Pos, DutyFlowRoleCategory.Ranged)
        };
        var toWp20 = engine.Tick(MakeContext(17f, wp19Pos, inCombat: false, party: partyAtWp19));
        Assert.Equal("lgb_wp_20", toWp20.NodeId);
    }

    [Fact]
    public void Issue515_ExplicitDirectWalkNudgeAfterDuration_PushesFullForwardAndNeverPullsBackMidCrossing()
    {
        var doc = LoadIhuykatumuFlow();
        var disembarkIdx = doc.Nodes.FindIndex(n => n.Id == "trans_boat_disembark");
        Assert.True(disembarkIdx >= 0);
        var disembark = doc.Nodes[disembarkIdx];
        var anchor = disembark.Position.ToVector3();
        var wpApproach = disembark.Waypoints[0].ToVector3();
        var party = new[]
        {
            MakeNpc(1UL, anchor, DutyFlowRoleCategory.Tank),
            MakeNpc(2UL, anchor, DutyFlowRoleCategory.Healer),
            MakeNpc(3UL, anchor, DutyFlowRoleCategory.Ranged)
        };

        var engine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Tank, disembarkIdx, MakeContext(0f, wpApproach, party: party)).IsValid);

        // 先通过前置路点 (-65.5, -194, -30.8)，再抵达东侧门进入 WaitingTransition。
        var approachStep = engine.Tick(MakeContext(0.5f, wpApproach, party: party));
        Assert.Equal(DutyFlowState.RunningNode, approachStep.State);

        var startWait = engine.Tick(MakeContext(1f, anchor, party: party));
        Assert.Equal(DutyFlowState.WaitingTransition, startWait.State);
        Assert.True(startWait.MoveRequest.DirectMoveDirectionXZ.X > 0.99f);

        // 超过 DirectMoveDurationSec (45s) 后进入 Nudge 阶段（phase % 6 == 0）：
        // 必须全速前推远端目标（> anchor.X + 5f），而不是仅探 1.2y。
        var pastDuration = 1f + disembark.DirectMoveDurationSec + 0.5f;
        var nudgeElapsed = pastDuration - 1f - 3f;
        var cycleSec = 6f * 3.5f;
        var phase0Offset = MathF.Ceiling(nudgeElapsed / cycleSec) * cycleSec;
        var phase0Time = 1f + 3f + phase0Offset + 0.2f;
        var fullPush = engine.Tick(MakeContext(phase0Time, anchor, party: party));
        Assert.Equal(DutyFlowState.WaitingTransition, fullPush.State);
        Assert.True(fullPush.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, fullPush.MoveRequest.TravelMode);
        Assert.True(fullPush.MoveRequest.TargetPosition.X > anchor.X + 5f);
        Assert.True(fullPush.MoveRequest.DirectMoveDirectionXZ.X > 0.99f);

        // 东门打开后玩家顺着正东迈出 2.5y（x=-58.5，> 1.7y 旧回拉阈值，尚未落至 -52）：
        // 即使落在非 phase 0 时间片上，也必须继续正东前冲，绝不拉回 anchor。
        var midCrossingPos = new Vector3(-58.5f, -194f, -30.8f);
        var midCrossing = engine.Tick(MakeContext(phase0Time + 4.5f, midCrossingPos, party: party));
        Assert.Equal(DutyFlowState.WaitingTransition, midCrossing.State);
        Assert.True(midCrossing.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, midCrossing.MoveRequest.TravelMode);
        Assert.True(midCrossing.MoveRequest.TargetPosition.X > anchor.X + 5f);
        Assert.True(midCrossing.MoveRequest.DirectMoveDirectionXZ.X > 0.99f);

        // 落至河滩 (-52, -202.846, -31) 后立即推进至岸上 lgb_wp_5。
        var landed = engine.Tick(MakeContext(phase0Time + 6.5f, new Vector3(-52f, -202.846f, -31f), party: party));
        Assert.Equal("lgb_wp_5", landed.NodeId);
    }
}
