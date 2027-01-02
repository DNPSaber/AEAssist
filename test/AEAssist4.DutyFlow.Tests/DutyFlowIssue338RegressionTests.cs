using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #338 (The Qitana Ravel, T823, d03qitana_ravel) regression tests:
/// Verifies node [15] lgb_wp_13 floor height, node [17] lgb_wp_14a corridor centerline,
/// and node [19] trans_15 waterfall waypoint height, plus uninterrupted flow progression to Boss 2.
/// </summary>
public sealed class DutyFlowIssue338RegressionTests
{
    private static readonly Vector3 OldAirborneNode15 = new(61.548f, -12.034f, 21.02f);
    private static readonly Vector3 RealFloorNode15 = new(61.548f, -17.43f, 21.02f);
    private static readonly Vector3 OldWallNode17 = new(50.114f, -21.886f, -97.564f);
    private static readonly Vector3 CorridorNode17 = new(58f, -22.1f, -97.6f);
    private static readonly Vector3 LowerWaterfallWaypoint = new(38f, -39.8f, -178f);

    private sealed class RecordingFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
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

    private static DutyFlowContext MakeContext(Vector3 playerPos, float nowSec, bool inCombat = false) => new()
    {
        NowSec = nowSec,
        TerritoryId = 823u,
        InDuty = true,
        IsDutyStarted = true,
        InCombat = inCombat,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerGameObjectId = 268545221UL,
        PlayerPosition = playerPos,
        NearbyActors = Array.Empty<DutyFlowActor>()
    };

    [Fact]
    public void OfficialFlow823FixesAirborneNode15WallNode17AndWaterfallWaypoint()
    {
        var doc = LoadOfficialFlow("d03qitana_ravel");
        Assert.Equal(823u, doc.TerritoryId);

        Assert.Equal("lgb_wp_13", doc.Nodes[15].Id);
        Assert.True(MathF.Abs(doc.Nodes[15].Position.Y - RealFloorNode15.Y) < 0.5f,
            $"Expected lgb_wp_13 Y near {RealFloorNode15.Y}, got {doc.Nodes[15].Position.Y}");
        Assert.True(Vector3.Distance(doc.Nodes[15].Position.ToVector3(), OldAirborneNode15) > 5.0f);

        Assert.Equal("lgb_wp_14a", doc.Nodes[17].Id);
        Assert.True(Vector3.Distance(doc.Nodes[17].Position.ToVector3(), CorridorNode17) < 0.25f,
            $"Expected lgb_wp_14a near {CorridorNode17}, got {doc.Nodes[17].Position.ToVector3()}");
        Assert.True(Vector3.Distance(doc.Nodes[17].Position.ToVector3(), OldWallNode17) > 5.0f);

        Assert.Equal("trans_15", doc.Nodes[19].Id);
        Assert.NotEmpty(doc.Nodes[19].Waypoints);
        Assert.True(Vector3.Distance(doc.Nodes[19].Waypoints[0].ToVector3(), LowerWaterfallWaypoint) < 0.25f,
            $"Expected trans_15.Waypoints[0] near {LowerWaterfallWaypoint}, got {doc.Nodes[19].Waypoints[0].ToVector3()}");
    }

    [Fact]
    public void Node15LgbWp13ArrivesOnRealSlopeFloorAndAdvancesToBoss2()
    {
        var doc = LoadOfficialFlow("d03qitana_ravel");
        var engine = new DutyFlowEngine(new RecordingFlowPort());
        var pull12 = doc.Nodes[13];
        var pull12Pos = pull12.Position.ToVector3();
        var chest2Pos = doc.Nodes[14].Position.ToVector3();
        Assert.Equal("pull_12", pull12.Id);
        Assert.Equal("chest_2", doc.Nodes[14].Id);

        var t = 0f;
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, pull12Pos, nowSec: t).IsValid);
        Assert.True(engine.JumpToNode(13, pull12Pos, nowSec: t));

        // Walk pull_12's waypoints and anchor to advance into chest_2.
        DutyFlowStepResult step = default;
        for (var i = 0; i < pull12.Waypoints.Count; i++)
        {
            t += 1f;
            step = engine.Tick(MakeContext(pull12.Waypoints[i].ToVector3(), nowSec: t));
        }
        t += 1f;
        step = engine.Tick(MakeContext(pull12Pos, nowSec: t));
        Assert.Equal(DutyFlowState.RunningNode, step.State);
        Assert.Equal("chest_2", step.NodeId);

        // Arrive at chest_2: tick 1 settles, tick 2 starts missing-chest timer, tick 3 skips after timeout.
        t += 1f;
        step = engine.Tick(MakeContext(chest2Pos, nowSec: t));
        Assert.Equal("chest_2", step.NodeId);
        t += 1f;
        step = engine.Tick(MakeContext(chest2Pos, nowSec: t));
        Assert.Equal("chest_2", step.NodeId);
        t += 20f;
        step = engine.Tick(MakeContext(chest2Pos, nowSec: t));
        t += 1f;
        step = engine.Tick(MakeContext(chest2Pos, nowSec: t));
        Assert.Equal(DutyFlowState.RunningNode, step.State);
        Assert.Equal("lgb_wp_13", step.NodeId);

        // Standing directly on the real PCB floor at (61.548, -17.43, 21.02) must immediately arrive and advance to Boss 2.
        t += 1f;
        var advanced = engine.Tick(MakeContext(RealFloorNode15, nowSec: t));
        Assert.Equal(DutyFlowState.RunningNode, advanced.State);
        Assert.Equal("boss_2_d032batsquatch", advanced.NodeId);
    }

    [Fact]
    public void Node19Trans15WaterfallBypassesNavmeshAndWalksOffBothWaterfallDrops()
    {
        var doc = LoadOfficialFlow("d03qitana_ravel");
        var trans15 = doc.Nodes[19];
        var trans24 = doc.Nodes[32];
        Assert.Equal("trans_15", trans15.Id);
        Assert.True(trans15.BypassNavmesh);
        Assert.True(trans15.DirectMoveDurationSec >= 3f);
        Assert.Equal("trans_24", trans24.Id);
        Assert.True(trans24.BypassNavmesh);
        Assert.True(trans24.DirectMoveDurationSec >= 3f);

        var engine = new DutyFlowEngine(new RecordingFlowPort());
        var upperLipPos = new Vector3(37.9f, -20.7f, -167.1f); // Exact stall position from Issue #376 log
        var midWp = trans15.Waypoints[0].ToVector3();
        var trans15Pos = trans15.Position.ToVector3();
        var lowerPoolPos = new Vector3(37.2f, -70.33f, -206f);

        var t = 0f;
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, upperLipPos, nowSec: t).IsValid);
        Assert.True(engine.JumpToNode(19, upperLipPos, nowSec: t));

        // Drop 1: from upper waterfall lip toward mid-tier waypoint must bypass Navex and allow off-mesh transition.
        t += 0.2f;
        var step1 = engine.Tick(MakeContext(upperLipPos, nowSec: t));
        Assert.Equal(DutyFlowState.RunningNode, step1.State);
        Assert.Equal("trans_15", step1.NodeId);
        Assert.True(step1.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, step1.MoveRequest.TravelMode);
        Assert.Equal(midWp, step1.MoveRequest.TargetPosition);

        // Arriving at mid-tier waypoint advances to trans_15.Position while still bypassing Navex and allowing off-mesh transition.
        t += 1f;
        var step2 = engine.Tick(MakeContext(midWp, nowSec: t));
        Assert.Equal(DutyFlowState.RunningNode, step2.State);
        Assert.Equal("trans_15", step2.NodeId);
        Assert.True(step2.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, step2.MoveRequest.TravelMode);
        Assert.Equal(trans15Pos, step2.MoveRequest.TargetPosition);

        // Drop 2: reaching trans_15.Position enters WaitingTransition and drives straight off the edge (Z < -204).
        t += 1f;
        var step3 = engine.Tick(MakeContext(trans15Pos, nowSec: t));
        Assert.Equal(DutyFlowState.WaitingTransition, step3.State);
        Assert.Equal("trans_15", step3.NodeId);
        Assert.True(step3.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, step3.MoveRequest.TravelMode);
        Assert.True(step3.MoveRequest.DirectMoveDirectionXZ.Y < -0.95f,
            $"Expected direct heading south-ish toward Z=-204 drop, got {step3.MoveRequest.DirectMoveDirectionXZ}");

        // Nudge phase (> DirectMoveDurationSec) still marks direct off-mesh transition nudges as allowed.
        t += 3.5f;
        var nudgeStep = engine.Tick(MakeContext(trans15Pos, nowSec: t));
        Assert.Equal(DutyFlowState.WaitingTransition, nudgeStep.State);
        Assert.Equal("trans_15", nudgeStep.NodeId);
        Assert.True(nudgeStep.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, nudgeStep.MoveRequest.TravelMode);

        // Landing in the lower pool completes trans_15 and advances to node [20] pull_16.
        t += 1.5f;
        var step4 = engine.Tick(MakeContext(lowerPoolPos, nowSec: t));
        Assert.Equal(DutyFlowState.RunningNode, step4.State);
        Assert.Equal("pull_16", step4.NodeId);
    }

    [Theory]
    [InlineData(DutyFlowNavigationMode.Auto)]
    [InlineData(DutyFlowNavigationMode.DirectWalk)]
    public void RegularPullAnchorNeverSetsAllowOffMeshTransition(DutyFlowNavigationMode mode)
    {
        var start = new Vector3(0f, 48f, 0f);
        var goal = new Vector3(15f, 42f, 0f);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 823u,
            DutyKey = "non_transition_test",
            DisplayName = "Non-transition PullAnchor",
            MinLevel = 75,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_slope",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(goal.X, goal.Y, goal.Z),
                    ToleranceYalms = 1.5f,
                    NavigationMode = mode
                }
            ]
        };

        var engine = new DutyFlowEngine(new RecordingFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, start, nowSec: 0f).IsValid);
        var step = engine.Tick(MakeContext(start, nowSec: 0.2f));
        Assert.True(step.MoveRequest.IsActive);
        Assert.Equal(
            mode == DutyFlowNavigationMode.Auto
                ? DutyFlowTravelMode.AutoSlopeDirect
                : DutyFlowTravelMode.DirectWalkExplicit,
            step.MoveRequest.TravelMode);
    }
}
