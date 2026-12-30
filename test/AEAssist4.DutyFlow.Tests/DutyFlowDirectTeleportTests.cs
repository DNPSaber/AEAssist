using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>直接传送（SetPos）流程校验、能力门控与节点执行语义单元测试。</summary>
public sealed class DutyFlowDirectTeleportTests
{
    private sealed class StubDirectTeleportPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities { get; set; } =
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

    private static DutyFlowContext CreateContext(
        float nowSec,
        Vector3 playerPos,
        bool inCombat = false,
        bool isCutscene = false,
        DutyFlowActor[]? party = null,
        DutyFlowActor[]? nearby = null) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1040u,
        InDuty = true,
        InCombat = inCombat,
        IsCutscene = isCutscene,
        IsDutyStarted = true,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerGameObjectId = 1UL,
        PlayerPosition = playerPos,
        PartyActors = party ?? [],
        NearbyActors = nearby ?? []
    };

    private static DutyFlowDocument CreateDirectTeleportDocument(params DutyFlowNode[] nodes) => new()
    {
        TerritoryId = 1040u,
        ContentFinderConditionId = 6u,
        DutyKey = "tp_test",
        DisplayName = "TP Test",
        MinLevel = 28,
        PartySize = 4,
        RequiresDirectTeleport = true,
        Nodes = [.. nodes]
    };

    [Fact]
    public void ValidatorRelaxesWalkingContinuityOnlyWhenRequiresDirectTeleportIsTrue()
    {
        var nodes = new DutyFlowNode[]
        {
            new() { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 10f, 0f) },
            // >120y jump + vertical skybox lift (|dY|=590, hDist=0) + return ping-pong.
            new()
            {
                Id = "sky",
                Kind = DutyFlowNodeKind.Wait,
                Position = new DutyFlowVector3(0f, 600f, 0f),
                WaitCondition = DutyFlowWaitCondition.PartyGathered,
                WaitThreshold = 4f,
                WaitTimeoutSec = 10f,
                ContinueOnTimeout = true,
                HoldPositionDuringWait = true
            },
            new()
            {
                Id = "far",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(900f, 10f, 900f),
                Waypoints = [new DutyFlowVector3(500f, 10f, 500f)],
                IgnoreCombat = true
            },
            new() { Id = "back", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 10f, 0f) }
        };

        var walkDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "walk_strict",
            RequiresDirectTeleport = false,
            Nodes = [.. nodes]
        };
        var walkRes = DutyFlowValidator.Validate(walkDoc);
        Assert.False(walkRes.IsValid);
        Assert.Contains(walkRes.Issues, i => i.Code == "DF_VERTICAL_WALL_STEP");
        Assert.Contains(walkRes.Issues, i => i.Code == "DF_DISCONTINUOUS_NODES");

        var tpDoc = CreateDirectTeleportDocument(nodes);
        var tpRes = DutyFlowValidator.Validate(tpDoc);
        Assert.True(tpRes.IsValid);
        Assert.Empty(tpRes.Issues);
    }

    [Fact]
    public void ValidatorStillEnforcesStructuralChecksWhenRequiresDirectTeleportIsTrue()
    {
        var badDoc = CreateDirectTeleportDocument(
            new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(float.NaN, 1f, 0f) },
            new DutyFlowNode
            {
                Id = "boss",
                Kind = DutyFlowNodeKind.BossArena,
                Position = new DutyFlowVector3(100f, 1f, 0f),
                ArenaBounds = new DutyFlowArenaBounds
                {
                    Shape = DutyArenaShape.Circle,
                    Center = new DutyFlowVector3(0f, 1f, 0f),
                    Radius = 15f
                }
            });

        var res = DutyFlowValidator.Validate(badDoc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Issues, i => i.Code == "DF_NON_FINITE_POS");
        Assert.Contains(res.Issues, i => i.Code == "DF_BOSS_POS_OUTSIDE_ARENA");
    }

    [Fact]
    public void SchemaRoundTripOmitsDefaultFalseFlagsAndPreservesTrueFlags()
    {
        var defaultDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "default_doc",
            Nodes = [new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 1f, 0f) }]
        };
        var defaultJson = JsonSerializer.Serialize(defaultDoc, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.DoesNotContain("requiresDirectTeleport", defaultJson, StringComparison.Ordinal);
        Assert.DoesNotContain("continueOnTimeout", defaultJson, StringComparison.Ordinal);
        Assert.DoesNotContain("ignoreCombat", defaultJson, StringComparison.Ordinal);
        Assert.DoesNotContain("holdPositionDuringWait", defaultJson, StringComparison.Ordinal);

        var tpDoc = CreateDirectTeleportDocument(
            new DutyFlowNode
            {
                Id = "w1",
                Kind = DutyFlowNodeKind.Wait,
                Position = new DutyFlowVector3(0f, 600f, 0f),
                WaitCondition = DutyFlowWaitCondition.PartyGathered,
                WaitTimeoutSec = 10f,
                ContinueOnTimeout = true,
                IgnoreCombat = true,
                HoldPositionDuringWait = true
            });
        var tpJson = JsonSerializer.Serialize(tpDoc, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.Contains("\"requiresDirectTeleport\": true", tpJson, StringComparison.Ordinal);
        Assert.Contains("\"continueOnTimeout\": true", tpJson, StringComparison.Ordinal);
        Assert.Contains("\"ignoreCombat\": true", tpJson, StringComparison.Ordinal);
        Assert.Contains("\"holdPositionDuringWait\": true", tpJson, StringComparison.Ordinal);

        var roundTripped = JsonSerializer.Deserialize(tpJson, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(roundTripped);
        Assert.True(roundTripped!.RequiresDirectTeleport);
        Assert.True(roundTripped.Nodes[0].ContinueOnTimeout);
        Assert.True(roundTripped.Nodes[0].IgnoreCombat);
        Assert.True(roundTripped.Nodes[0].HoldPositionDuringWait);
    }

    [Fact]
    public void CheckRunnableGatesRequiresDirectTeleportOnHostCapability()
    {
        var doc = CreateDirectTeleportDocument(
            new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 1f, 0f) });

        var portWithoutTp = new StubDirectTeleportPort { Capabilities = DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn };
        var engineWithoutTp = new DutyFlowEngine(portWithoutTp);
        var blocked = engineWithoutTp.CheckRunnable(doc);
        Assert.False(blocked.IsValid);
        Assert.Contains(blocked.Issues, i => i.Code == "DF_CAPABILITY_DIRECT_TELEPORT");

        var portWithTp = new StubDirectTeleportPort();
        var engineWithTp = new DutyFlowEngine(portWithTp);
        var allowed = engineWithTp.CheckRunnable(doc);
        Assert.True(allowed.IsValid);
    }

    [Fact]
    public void WaitContinueOnTimeoutAdvancesInsteadOfFailing()
    {
        var port = new StubDirectTeleportPort();
        var engine = new DutyFlowEngine(port);
        var doc = CreateDirectTeleportDocument(
            new DutyFlowNode
            {
                Id = "wait_npc",
                Kind = DutyFlowNodeKind.Wait,
                Position = new DutyFlowVector3(10f, 1f, 10f),
                WaitCondition = DutyFlowWaitCondition.PartyGathered,
                WaitThreshold = 4f,
                WaitTimeoutSec = 5f,
                ContinueOnTimeout = true
            },
            new DutyFlowNode
            {
                Id = "next_node",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(50f, 1f, 50f)
            });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(10f, 1f, 10f), nowSec: 0f).IsValid);

        var farNpc = new[] { new DutyFlowActor { GameObjectId = 2UL, Kind = DutyFlowActorKind.PartyMember, IsNpcBuddy = true, Position = new Vector3(100f, 1f, 100f) } };
        var r0 = engine.Tick(CreateContext(0f, new Vector3(10f, 1f, 10f), party: farNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, r0.State);
        Assert.Equal(0, r0.NodeIndex);

        var r1 = engine.Tick(CreateContext(5.1f, new Vector3(10f, 1f, 10f), party: farNpc));
        Assert.Equal(DutyFlowState.RunningNode, r1.State);
        Assert.Equal(1, r1.NodeIndex);
        Assert.Equal("next_node", r1.NodeId);
    }

    [Fact]
    public void WaitHoldPositionDuringWaitKeepsPinningAndChecks3DPartyHeight()
    {
        var port = new StubDirectTeleportPort();
        var engine = new DutyFlowEngine(port);
        var skyPos = new Vector3(10f, 600f, 10f);
        var doc = CreateDirectTeleportDocument(
            new DutyFlowNode
            {
                Id = "sky_wait",
                Kind = DutyFlowNodeKind.Wait,
                Position = DutyFlowVector3.FromVector3(skyPos),
                WaitCondition = DutyFlowWaitCondition.PartyGathered,
                WaitThreshold = 4f,
                WaitTimeoutSec = 5f,
                ContinueOnTimeout = true,
                HoldPositionDuringWait = true,
                IgnoreCombat = true
            },
            new DutyFlowNode
            {
                Id = "after_sky",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(20f, 1f, 20f)
            });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, skyPos, nowSec: 0f).IsValid);

        // NPC is directly below at same XZ (10, 1, 10) while player is at Y=600:
        // HoldPositionDuringWait must require 3D height match so it does NOT satisfy in 0s,
        // and must keep emitting MoveRequest(skyPos) to counter gravity.
        var npcBelow = new[] { new DutyFlowActor { GameObjectId = 2UL, Kind = DutyFlowActorKind.PartyMember, IsNpcBuddy = true, Position = new Vector3(10f, 1f, 10f) } };
        var r0 = engine.Tick(CreateContext(0f, skyPos, inCombat: true, party: npcBelow));
        Assert.Equal(DutyFlowState.WaitingTransition, r0.State);
        Assert.Equal(0, r0.NodeIndex);
        Assert.True(r0.MoveRequest.IsActive);
        Assert.Equal(skyPos, r0.MoveRequest.TargetPosition);
        Assert.False(port.LastCombatActive);
        Assert.True(port.LastSuspendAutoTarget);

        // Cutscene pauses wait timer and clears move request cleanly.
        var rCut = engine.Tick(CreateContext(2f, skyPos, isCutscene: true, party: npcBelow));
        Assert.Equal(DutyFlowState.WaitingTransition, rCut.State);
        Assert.False(rCut.MoveRequest.IsActive);
        var rCutEnd = engine.Tick(CreateContext(6f, skyPos, isCutscene: true, party: npcBelow));
        Assert.Equal(0, rCutEnd.NodeIndex);

        // After cutscene ends (4s paused), at t=8s only ~4s elapsed -> still waiting and pinning.
        var rAfterCut = engine.Tick(CreateContext(8f, skyPos, party: npcBelow));
        Assert.Equal(0, rAfterCut.NodeIndex);
        Assert.True(rAfterCut.MoveRequest.IsActive);

        // Once timeout elapses (t=10s), advances cleanly due to ContinueOnTimeout.
        var rDone = engine.Tick(CreateContext(10f, skyPos, party: npcBelow));
        Assert.Equal(1, rDone.NodeIndex);
        Assert.Equal("after_sky", rDone.NodeId);
    }

    [Fact]
    public void PullAnchorIgnoreCombatSkipsCombatHoldAndHostileWait()
    {
        var port = new StubDirectTeleportPort();
        var engine = new DutyFlowEngine(port);
        var doc = CreateDirectTeleportDocument(
            new DutyFlowNode
            {
                Id = "transit_tp",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(100f, 1f, 0f),
                ClearRadiusYalms = 20f,
                IgnoreCombat = true
            },
            new DutyFlowNode
            {
                Id = "final_anchor",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = new DutyFlowVector3(200f, 1f, 0f),
                ClearRadiusYalms = 20f
            });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        var nearbyMob = new[] { new DutyFlowActor { GameObjectId = 10UL, Kind = DutyFlowActorKind.Enemy, IsHostile = true, InCombat = true, Position = new Vector3(100f, 1f, 0f) } };
        var moving = engine.Tick(CreateContext(0f, new Vector3(0f, 1f, 0f), inCombat: true, nearby: nearbyMob));
        Assert.Equal(DutyFlowState.RunningNode, moving.State);
        Assert.True(moving.MoveRequest.IsActive);
        Assert.Equal(new Vector3(100f, 1f, 0f), moving.MoveRequest.TargetPosition);
        Assert.False(port.LastCombatActive);
        Assert.True(port.LastSuspendAutoTarget);

        // Arriving at transit_tp while in combat with nearby hostile must immediately advance to node 1.
        var arrived = engine.Tick(CreateContext(0.5f, new Vector3(100f, 1f, 0f), inCombat: true, nearby: nearbyMob));
        Assert.Equal(1, arrived.NodeIndex);
        Assert.Equal("final_anchor", arrived.NodeId);
    }

    [Fact]
    public void RequiresDirectTeleportDisablesHealerWaitAndForwardRubberBandSkipping()
    {
        var port = new StubDirectTeleportPort();
        var engine = new DutyFlowEngine(port);
        // Rubber-band route: n0(0,1,0) -> n1(0,600,0) -> n2(0,1,0).
        // Player starts at (0,1,0) with healer 200y behind; must NOT stall on healer wait and must NOT skip n1 into n2.
        var doc = CreateDirectTeleportDocument(
            new DutyFlowNode { Id = "n0", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10f, 1f, 0f) },
            new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(200f, 1f, 0f), Waypoints = [new DutyFlowVector3(100f, 1f, 0f)] },
            new DutyFlowNode { Id = "n2", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10f, 1f, 0f) });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        var farHealer = new[] { new DutyFlowActor { GameObjectId = 3UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Healer, IsNpcBuddy = true, MpRatio = 0.05f, Position = new Vector3(-200f, 1f, 0f) } };
        // Must move immediately toward n0 (no healer wait despite healer being 200y away at 5% MP).
        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 1f, 0f), party: farHealer));
        Assert.Equal(0, r0.NodeIndex);
        Assert.True(r0.MoveRequest.IsActive);
        Assert.Equal(new Vector3(10f, 1f, 0f), r0.MoveRequest.TargetPosition);

        // Arrive at n0 -> advances to n1; even though player is right on top of n2 (10,1,0),
        // TryAdvancePassedPullNodes must NOT skip n1!
        var r1 = engine.Tick(CreateContext(0.5f, new Vector3(10f, 1f, 0f), party: farHealer));
        Assert.Equal(1, r1.NodeIndex);
        Assert.Equal("n1", r1.NodeId);
        Assert.True(r1.MoveRequest.IsActive);
        Assert.Equal(new Vector3(100f, 1f, 0f), r1.MoveRequest.TargetPosition);
    }
}
