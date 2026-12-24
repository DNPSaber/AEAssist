using System.Numerics;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证 3D 路点调试叠加层的纯逻辑裁剪、标签格式化、默认开关与 3D 导航路点读取。</summary>
public sealed class DutyFlowWaypointOverlayTests
{
    [Fact]
    public void SettingsDefaultDisables3DWaypointsOverlay()
    {
        var settings = new DutyFlowSettings();
        Assert.False(settings.ShowWaypoints3D);
    }

    [Fact]
    public void ShouldRenderNodeCullsDistantOrCrossFloorNodesButExemptsActiveAdjacentAndDraft()
    {
        var player = new Vector3(0f, 302f, 0f);

        // 同层近处节点可见。
        Assert.True(DutyFlowWaypointOverlayRenderer.ShouldRenderNode(
            player, new Vector3(40f, 304f, 20f), nodeIndex: 4, activeNodeIndex: 0, isRecordingDraft: false));

        // 水平超过 120y 且非当前/邻接节点应裁剪。
        Assert.False(DutyFlowWaypointOverlayRenderer.ShouldRenderNode(
            player, new Vector3(130f, 302f, 0f), nodeIndex: 4, activeNodeIndex: 0, isRecordingDraft: false));

        // 跨楼层（例如 T1208 的 302 vs -504）且非当前/邻接节点应裁剪。
        Assert.False(DutyFlowWaypointOverlayRenderer.ShouldRenderNode(
            player, new Vector3(0f, -504f, 0f), nodeIndex: 5, activeNodeIndex: 1, isRecordingDraft: false));

        // 当前活跃节点及其前后邻接节点即使跨层也必须豁免裁剪。
        Assert.True(DutyFlowWaypointOverlayRenderer.ShouldRenderNode(
            player, new Vector3(0f, -504f, 0f), nodeIndex: 2, activeNodeIndex: 2, isRecordingDraft: false));
        Assert.True(DutyFlowWaypointOverlayRenderer.ShouldRenderNode(
            player, new Vector3(0f, -504f, 0f), nodeIndex: 3, activeNodeIndex: 2, isRecordingDraft: false));
        Assert.True(DutyFlowWaypointOverlayRenderer.ShouldRenderNode(
            player, new Vector3(0f, -504f, 0f), nodeIndex: 1, activeNodeIndex: 2, isRecordingDraft: false));

        // 录制草稿始终可见；非有限坐标始终拒绝。
        Assert.True(DutyFlowWaypointOverlayRenderer.ShouldRenderNode(
            player, new Vector3(200f, -504f, 0f), nodeIndex: 8, activeNodeIndex: -1, isRecordingDraft: true));
        Assert.False(DutyFlowWaypointOverlayRenderer.ShouldRenderNode(
            player, new Vector3(float.NaN, 0f, 0f), nodeIndex: 0, activeNodeIndex: 0, isRecordingDraft: true));
    }

    [Fact]
    public void ResolveNextNodeIndexHonorsExplicitNextNodeIdAndSequentialFallback()
    {
        var nodes = new[]
        {
            new DutyFlowNode { Id = "n0", NextNodeId = "n2" },
            new DutyFlowNode { Id = "n1" },
            new DutyFlowNode { Id = "n2" },
            new DutyFlowNode { Id = "n3", NextNodeId = "missing" }
        };

        Assert.Equal(2, DutyFlowWaypointOverlayRenderer.ResolveNextNodeIndex(nodes, 0));
        Assert.Equal(2, DutyFlowWaypointOverlayRenderer.ResolveNextNodeIndex(nodes, 1));
        Assert.Equal(3, DutyFlowWaypointOverlayRenderer.ResolveNextNodeIndex(nodes, 2));
        Assert.Equal(-1, DutyFlowWaypointOverlayRenderer.ResolveNextNodeIndex(nodes, 3));
    }

    [Fact]
    public void FormatsNodeAndNavigationLabelsIntoCharSpanWithoutAllocation()
    {
        Span<char> buf = stackalloc char[96];

        var activeLen = DutyFlowWaypointOverlayRenderer.FormatNodeLabel(
            buf,
            nodeIndex: 5,
            nodeId: "lift_4",
            kind: DutyFlowNodeKind.Interactable,
            isActive: true,
            isCompleted: false,
            isRecordingDraft: false,
            deltaY: -812.0f,
            stuckStage: StuckRecoveryStage.MicroDeflect,
            dataId: 2013731u);
        Assert.Equal("[#5] lift_4 (I) [2013731] dY-812.0 STUCK:Deflect", buf[..activeLen].ToString());

        var completedLen = DutyFlowWaypointOverlayRenderer.FormatNodeLabel(
            buf,
            nodeIndex: 1,
            nodeId: "pull_1",
            kind: DutyFlowNodeKind.PullAnchor,
            isActive: false,
            isCompleted: true,
            isRecordingDraft: false,
            deltaY: 0f,
            stuckStage: StuckRecoveryStage.Normal);
        Assert.Equal("#1", buf[..completedLen].ToString());

        var draftLen = DutyFlowWaypointOverlayRenderer.FormatNodeLabel(
            buf,
            nodeIndex: 2,
            nodeId: "pull_02",
            kind: DutyFlowNodeKind.PullAnchor,
            isActive: false,
            isCompleted: false,
            isRecordingDraft: true,
            deltaY: 0f,
            stuckStage: StuckRecoveryStage.Normal);
        Assert.Equal("[REC #2] pull_02", buf[..draftLen].ToString());

        var distLen = DutyFlowWaypointOverlayRenderer.FormatNavDistanceLabel(buf, 14.2f);
        Assert.Equal("14.2y", buf[..distLen].ToString());

        var failLen = DutyFlowWaypointOverlayRenderer.FormatNavFailLabel(buf, -1);
        Assert.Equal("NAV FAIL (-1)", buf[..failLen].ToString());

        var cpDirectLen = DutyFlowWaypointOverlayRenderer.FormatCombatPositioningLabel(buf, "MeleeRange", preferNavex: false);
        Assert.Equal("CP:MeleeRange (DIRECT)", buf[..cpDirectLen].ToString());

        var cpNavexLen = DutyFlowWaypointOverlayRenderer.FormatCombatPositioningLabel(buf, "OutOfRange", preferNavex: true);
        Assert.Equal("CP:OutOfRange (NAVEX)", buf[..cpNavexLen].ToString());

        var wpLen = DutyFlowWaypointOverlayRenderer.FormatSubWaypointLabel(buf, 2);
        Assert.Equal("w2", buf[..wpLen].ToString());

        var warpDownLen = DutyFlowWaypointOverlayRenderer.FormatCrossFloorWarpLabel(buf, -812f);
        Assert.Equal("WARP dY-812.0", buf[..warpDownLen].ToString());

        var warpUpLen = DutyFlowWaypointOverlayRenderer.FormatCrossFloorWarpLabel(buf, 40f);
        Assert.Equal("WARP dY+40.0", buf[..warpUpLen].ToString());
    }

    [Fact]
    public void MacroNavexCopyWaypointsPreservesFull3DElevationAndCurrentIndex()
    {
        var route = new[]
        {
            new Vector3(0f, 302f, 0f),
            new Vector3(10f, 305.5f, 5f),
            new Vector3(20f, 308f, 10f)
        };
        var nav = new StubNavigation(route);
        var controller = new MacroNavexController(nav);

        controller.Follow(new Vector3(-5f, 302f, 0f), route[^1], toleranceYalms: 0.5f, forceReplan: false, nowSec: 1f);

        Span<Vector3> copied = stackalloc Vector3[8];
        var count = controller.CopyWaypoints(copied, out var currentIdx);
        Assert.Equal(3, count);
        Assert.Equal(0, currentIdx);
        Assert.Equal(302f, copied[0].Y);
        Assert.Equal(305.5f, copied[1].Y);
        Assert.Equal(308f, copied[2].Y);

        // 走过首个路点后，当前索引应推进至 1 且保留完整 3D 高度。
        controller.Update(new Vector3(0f, 302f, 0f), nowSec: 1.5f);
        count = controller.CopyWaypoints(copied, out currentIdx);
        Assert.Equal(3, count);
        Assert.Equal(1, currentIdx);
        Assert.Equal(305.5f, copied[currentIdx].Y);

        controller.Stop();
        Assert.Equal(0, controller.CopyWaypoints(copied, out _));
    }

    private sealed class StubNavigation(IReadOnlyList<Vector3> waypoints) : IMemApiNavigation
    {
        private ulong _nextId = 1UL;

        public bool IsAvailable => true;
        public long SessionEpoch => 1L;
        public bool IsGroundReady => true;
        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => true;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => point;
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => true;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => true;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) => _nextId++;
        public bool PlanCancel(ulong planId) => true;
        public NavigationPlanInfo? PlanGetInfo(ulong planId) => new(
            NavigationPlanState.Ready,
            PathStatus: 0,
            CurrentStep: 0,
            TotalSteps: waypoints.Count,
            CurrentAction: 0,
            Destination: waypoints[^1],
            Waypoints: waypoints);
        public void PlanRelease(ulong planId) { }
    }
}
