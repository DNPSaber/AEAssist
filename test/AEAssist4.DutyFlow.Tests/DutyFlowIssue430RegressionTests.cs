using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #430 创造环境极北造物院 TP 模式下节点 18（<c>wp_17</c>）过图到上层后被拉回下层导致卡死的回归测试。
/// </summary>
public sealed class DutyFlowIssue430RegressionTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities =>
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn | DutyFlowCapabilities.DirectTeleport;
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

    private static DutyFlowActor NpcMember(ulong id, Vector3 pos, DutyFlowRoleCategory role = DutyFlowRoleCategory.Tank) => new()
    {
        GameObjectId = id,
        Kind = DutyFlowActorKind.PartyMember,
        Role = role,
        IsNpcBuddy = true,
        HpRatio = 1f,
        MpRatio = 1f,
        Position = pos
    };

    private static DutyFlowActor MakeEnemy(ulong id, uint dataId, Vector3 pos, bool inCombat = false, bool isHostile = true) => new()
    {
        GameObjectId = id,
        DataId = dataId,
        Kind = DutyFlowActorKind.Enemy,
        Position = pos,
        HpRatio = 1f,
        MpRatio = 1f,
        IsHostile = isHostile,
        InCombat = inCombat
    };

    private static DutyFlowContext MakeContext(
        float nowSec,
        Vector3 playerPos,
        DutyFlowActor[]? party = null,
        DutyFlowActor[]? nearby = null,
        bool inCombat = false,
        bool isBetweenAreas = false,
        bool sawBetweenAreas = false,
        bool enableSetPosPullNpc = true,
        uint territoryId = 974u) => new()
    {
        NowSec = nowSec,
        TerritoryId = territoryId,
        InDuty = true,
        IsDutyStarted = true,
        InCombat = inCombat,
        IsBetweenAreas = isBetweenAreas,
        SawBetweenAreas = sawBetweenAreas,
        PlayerRole = DutyFlowRoleCategory.Caster,
        PlayerGameObjectId = 268540672UL,
        PlayerPosition = playerPos,
        EnableSetPosPullNpc = enableSetPosPullNpc,
        PartyActors = party ?? [],
        NearbyActors = nearby ?? []
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [InlineData(true, true)]
    public void Issue430_KtisisWp17_SetPosPullNpcSkipsHoverAtTransitionApproachAndAdvancesOnSlopeLandingInCombat(bool explicitLink, bool reorder = false)
    {
        var doc = LoadKtisisFlow();
        var wp17Idx = doc.Nodes.FindIndex(n => n.Id == "wp_17");
        Assert.Equal(18, wp17Idx);
        var wp17 = doc.Nodes[wp17Idx];
        if (explicitLink)
            wp17.NextNodeId = "trans_18";
        if (reorder)
        {
            // Preserve traversal order while moving the actual transition out of the next array slot.
            var transition = doc.Nodes[wp17Idx + 1];
            var pull = doc.Nodes[wp17Idx + 2];
            transition.NextNodeId = pull.Id;
            pull.NextNodeId = doc.Nodes[wp17Idx + 3].Id;
            (doc.Nodes[wp17Idx + 1], doc.Nodes[wp17Idx + 2]) = (pull, transition);
        }
        var wp0 = wp17.Waypoints[0].ToVector3();
        var wp17Pos = wp17.Position.ToVector3();

        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var startPos = new Vector3(-0.237f, 630f, 47.933f);
        var laggingNpcs = new[]
        {
            NpcMember(1073754007UL, startPos, DutyFlowRoleCategory.Tank),
            NpcMember(1073754006UL, startPos, DutyFlowRoleCategory.Healer)
        };

        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, wp17Idx, MakeContext(0f, startPos, laggingNpcs)).IsValid);

        // 1. 到达 wp0 后准备前往与 trans_18 重合且周围无怪的终锚点 wp_17：绝不得抬升至 Y+60（691.666），直发地面坐标。
        var rToFinal = engine.Tick(MakeContext(1.0f, wp0, laggingNpcs));
        Assert.Equal(DutyFlowState.RunningNode, rToFinal.State);
        Assert.True(rToFinal.MoveRequest.IsActive);
        Assert.Equal(wp17Pos, rToFinal.MoveRequest.TargetPosition);
        Assert.NotEqual(DutyFlowTravelMode.HoldPosition, rToFinal.MoveRequest.TravelMode);

        // 2. 模拟落地 wp_17 瞬间触发切图黑屏，黑屏结束落在实测上层斜坡底端 (0.786, -708.576, 62.594) 并立刻引到 3 只铁爪怪鸟。
        _ = engine.Tick(MakeContext(1.1f, wp17Pos, laggingNpcs, isBetweenAreas: true, sawBetweenAreas: true));

        var upperLandingSlopePos = new Vector3(0.786f, -708.576f, 62.594f);
        var upperNpcs = new[]
        {
            NpcMember(1073754007UL, upperLandingSlopePos, DutyFlowRoleCategory.Tank),
            NpcMember(1073754006UL, new Vector3(2.51f, -710.069f, 65.579f), DutyFlowRoleCategory.Healer)
        };
        var upperBirds = new[]
        {
            MakeEnemy(1073754413UL, 13621u, new Vector3(-0.046f, -701.045f, 15.723f), inCombat: true),
            MakeEnemy(1073754411UL, 13621u, new Vector3(7.828f, -701.045f, 20.454f), inCombat: true),
            MakeEnemy(1073754412UL, 13621u, new Vector3(-7.92f, -701.045f, 20.673f), inCombat: true)
        };

        var r1 = engine.Tick(MakeContext(3.0f, upperLandingSlopePos, upperNpcs, upperBirds, inCombat: true));
        Assert.Equal("trans_18", engine.GetDebugSnapshot(upperLandingSlopePos, 3.0f).NodeId);
        Assert.False(r1.MoveRequest.IsActive);

        var r2 = engine.Tick(MakeContext(3.05f, upperLandingSlopePos, upperNpcs, upperBirds, inCombat: true));
        Assert.Equal("pull_19", engine.GetDebugSnapshot(upperLandingSlopePos, 3.05f).NodeId);
        Assert.False(r2.MoveRequest.IsActive);

        var r3 = engine.Tick(MakeContext(3.10f, upperLandingSlopePos, upperNpcs, upperBirds, inCombat: true));
        Assert.Equal("pull_19", engine.GetDebugSnapshot(upperLandingSlopePos, 3.10f).NodeId);
        Assert.Equal(DutyFlowState.CombatHold, r3.State);
        Assert.False(r3.MoveRequest.IsActive);
        Assert.True(port.LastCombatActive);

        // 3. 另一分支：抵达 wp_17 但尚未触发提前切图时，不应干等 1.2s 落地观察窗，立即推进至 trans_18。
        var engineNoEarly = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineNoEarly.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, wp17Idx, MakeContext(0f, startPos, laggingNpcs)).IsValid);
        _ = engineNoEarly.Tick(MakeContext(1.0f, wp0, laggingNpcs));
        var rArrive = engineNoEarly.Tick(MakeContext(1.05f, wp17Pos, laggingNpcs));
        Assert.Equal("trans_18", engineNoEarly.GetDebugSnapshot(wp17Pos, 1.05f).NodeId);
        Assert.Equal(DutyFlowState.RunningNode, rArrive.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Issue430_ActiveHoverInterruptedByCrossFloorTransition_NeverPullsPlayerBackToOldFloor(bool inCombatOnLanding)
    {
        var anchorPos = new Vector3(0f, 631.666f, -10.891f);
        var hoverPos = anchorPos + new Vector3(0f, DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, 0f);
        var destPos = new Vector3(0.918f, -700.022f, 45.484f);
        var slopeLandingPos = new Vector3(0.786f, -708.6f, 62.5f);

        var doc = new DutyFlowDocument
        {
            TerritoryId = 974u,
            DutyKey = "issue430_hover_interrupt",
            DisplayName = "issue430_hover_interrupt",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_before_trans",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(anchorPos),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 14f
                },
                new DutyFlowNode
                {
                    Id = "trans_drop",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = DutyFlowVector3.FromVector3(anchorPos),
                    ToleranceYalms = 2.5f,
                    ExpectedDestination = DutyFlowVector3.FromVector3(destPos),
                    TransitionMinDisplacementYalms = 12f,
                    TransitionTimeoutSec = 20f
                },
                new DutyFlowNode
                {
                    Id = "pull_after_trans",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(destPos + new Vector3(0f, 0f, -15f)),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 18f
                }
            ]
        };

        var laggingNpcs = new[] { NpcMember(2UL, new Vector3(0f, 631.666f, 20f)) };
        var guardMob = new[] { MakeEnemy(10UL, 13621u, anchorPos + new Vector3(3f, 0f, 0f)) };

        var engine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, anchorPos + new Vector3(0f, 0f, 10f), 0f).IsValid);

        // 入口附近存在活怪，合法触发高空悬停拉取亲信 NPC。
        var rHover = engine.Tick(MakeContext(0f, anchorPos + new Vector3(0f, 0f, 10f), laggingNpcs, guardMob));
        Assert.Equal(DutyFlowState.WaitingTransition, rHover.State);
        Assert.Equal(hoverPos, rHover.MoveRequest.TargetPosition);

        // 悬停途中误踩传送门切图黑屏，落地后旧怪不再可见，落在目标楼层斜坡（与 ExpectedDestination 差 8.6y）。
        _ = engine.Tick(MakeContext(0.2f, hoverPos, laggingNpcs, [], isBetweenAreas: true, sawBetweenAreas: true));

        var destNpcs = new[] { NpcMember(2UL, slopeLandingPos) };
        var destMobs = inCombatOnLanding
            ? [MakeEnemy(20UL, 13621u, destPos + new Vector3(0f, 0f, -10f), inCombat: true)]
            : Array.Empty<DutyFlowActor>();

        var r1 = engine.Tick(MakeContext(2.0f, slopeLandingPos, destNpcs, destMobs, inCombat: inCombatOnLanding));
        Assert.False(r1.MoveRequest.IsActive && r1.MoveRequest.TargetPosition.Y > 0f, "切图落地目标楼层后严禁把玩家拉回旧楼层。");
        Assert.Equal("trans_drop", engine.GetDebugSnapshot(slopeLandingPos, 2.0f).NodeId);

        var r2 = engine.Tick(MakeContext(2.05f, slopeLandingPos, destNpcs, destMobs, inCombat: inCombatOnLanding));
        Assert.False(r2.MoveRequest.IsActive && r2.MoveRequest.TargetPosition.Y > 0f, "推进转场期间严禁把玩家拉回旧楼层。");
        Assert.Equal("pull_after_trans", engine.GetDebugSnapshot(slopeLandingPos, 2.05f).NodeId);

        var r3 = engine.Tick(MakeContext(2.10f, slopeLandingPos, destNpcs, destMobs, inCombat: inCombatOnLanding));
        if (inCombatOnLanding)
        {
            Assert.Equal(DutyFlowState.CombatHold, r3.State);
            Assert.False(r3.MoveRequest.IsActive);
        }
        else
        {
            // destNpcs 仍在 slopeLandingPos，距 pull_after_trans 锚点超过 15y，因此在目标楼层合法触发高空悬停且绝不拉回旧楼层。
            Assert.Equal(DutyFlowState.WaitingTransition, r3.State);
            Assert.True(r3.MoveRequest.IsActive);
            Assert.True(r3.MoveRequest.TargetPosition.Y < -600f);
        }
    }

    [Fact]
    public void Issue430_LowToHighCrossFloorTransitionInCombat_DoesNotMisclassifyUpperFloorAsAirborne()
    {
        var doc = LoadKtisisFlow();
        var wp7Idx = doc.Nodes.FindIndex(n => n.Id == "wp_7");
        Assert.Equal(7, wp7Idx);
        var wp7 = doc.Nodes[wp7Idx];
        var wp7Pos = wp7.Position.ToVector3();
        var upperLandingPos = new Vector3(-144.215f, 624f, 17.828f);
        var upperMobs = new[] { MakeEnemy(1073746485UL, 13919u, new Vector3(-146.074f, 624.003f, 57.65f), inCombat: true) };
        var laggingNpcs = new[] { NpcMember(2UL, new Vector3(-144f, 496f, 45f)) };
        var guardMob = new[] { MakeEnemy(99UL, 13919u, wp7Pos + new Vector3(2f, 0f, 0f)) };

        var engine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, wp7Idx, MakeContext(0f, wp7.Waypoints[1].ToVector3(), laggingNpcs, guardMob)).IsValid);

        // 先因 wp_7 旁活怪在途经路点 Waypoints[1] 进入悬停，随后切图至更高楼层（501 -> 624，+122y）并瞬间进入战斗。
        var rHover = engine.Tick(MakeContext(0.1f, wp7.Waypoints[1].ToVector3(), laggingNpcs, guardMob));
        Assert.Equal(wp7.Waypoints[1].Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, rHover.MoveRequest.TargetPosition.Y);

        _ = engine.Tick(MakeContext(0.3f, rHover.MoveRequest.TargetPosition, laggingNpcs, [], isBetweenAreas: true, sawBetweenAreas: true));

        var rLanded = engine.Tick(MakeContext(2.0f, upperLandingPos, [NpcMember(2UL, upperLandingPos)], upperMobs, inCombat: true));
        Assert.False(rLanded.MoveRequest.IsActive && MathF.Abs(rLanded.MoveRequest.TargetPosition.Y - wp7Pos.Y) < 15f,
            "低层切高层落地进战后严禁误判为旧点上方滞空并发回低层。");
        Assert.Equal("trans_8", engine.GetDebugSnapshot(upperLandingPos, 2.0f).NodeId);

        _ = engine.Tick(MakeContext(2.05f, upperLandingPos, [NpcMember(2UL, upperLandingPos)], upperMobs, inCombat: true));
        Assert.Equal("pull_9", engine.GetDebugSnapshot(upperLandingPos, 2.05f).NodeId);
    }

    [Fact]
    public void Issue430_NormalPullAnchorAndHostileGuardedTransitionStillTriggerSetPosPullNpc()
    {
        var anchorPos = new Vector3(40f, 10f, 0f);
        var expectedHover = anchorPos + new Vector3(0f, DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, 0f);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f)) };

        // 1. 普通无相邻转场的 PullAnchor 仍触发 SetPosPullNpc 高空悬停。
        var normalDoc = new DutyFlowDocument
        {
            TerritoryId = 974u,
            DutyKey = "issue430_normal_pull",
            DisplayName = "issue430_normal_pull",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_normal",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(anchorPos),
                    ClearRadiusYalms = 15f
                }
            ]
        };
        var normalEngine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(normalEngine.Start(normalDoc, DutyFlowRoleCategory.Caster, new Vector3(0f, 10f, 0f), 0f).IsValid);
        var rNormal = normalEngine.Tick(MakeContext(0f, new Vector3(0f, 10f, 0f), farNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rNormal.State);
        Assert.Equal(expectedHover, rNormal.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.HoldPosition, rNormal.MoveRequest.TravelMode);

        // 2. 紧邻步行 Transition 但周围存在存活敌怪的 PullAnchor 仍触发 SetPosPullNpc，且高空进战仍正常落回地面目标点。
        var guardedDoc = new DutyFlowDocument
        {
            TerritoryId = 974u,
            DutyKey = "issue430_guarded_trans",
            DisplayName = "issue430_guarded_trans",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_guarded",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(anchorPos),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 15f
                },
                new DutyFlowNode
                {
                    Id = "trans_after_guard",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = DutyFlowVector3.FromVector3(anchorPos),
                    ToleranceYalms = 2.5f,
                    ExpectedDestination = DutyFlowVector3.FromVector3(new Vector3(40f, 110f, 0f)),
                    TransitionMinDisplacementYalms = 12f
                }
            ]
        };
        var mob = new[] { MakeEnemy(100UL, 13621u, anchorPos + new Vector3(3f, 0f, 0f)) };
        var guardedEngine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(guardedEngine.Start(guardedDoc, DutyFlowRoleCategory.Caster, new Vector3(0f, 10f, 0f), 0f).IsValid);

        var rGuarded = guardedEngine.Tick(MakeContext(0f, new Vector3(0f, 10f, 0f), farNpc, mob));
        Assert.Equal(DutyFlowState.WaitingTransition, rGuarded.State);
        Assert.Equal(expectedHover, rGuarded.MoveRequest.TargetPosition);

        var rLand = guardedEngine.Tick(MakeContext(0.5f, expectedHover, farNpc, mob, inCombat: true));
        Assert.Equal(DutyFlowState.RunningNode, rLand.State);
        Assert.True(rLand.MoveRequest.IsActive);
        Assert.Equal(anchorPos, rLand.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, rLand.MoveRequest.TravelMode);
    }
}
