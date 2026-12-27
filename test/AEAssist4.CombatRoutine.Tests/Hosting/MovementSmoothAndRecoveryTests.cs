using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 宏观导航 3D 路点拷贝、异步改目标不急停、同层孤岛回拉恢复、拐点前瞻平滑及底层方向防抖回归测试。
/// </summary>
public sealed class MovementSmoothAndRecoveryTests
{
    [Fact]
    public void CopyWaypointsPreservesFull3DCoordinatesAndCurrentIndex()
    {
        var world = new SimulatedCombatWorld();
        var navigation = new MockMemApiNavigation(world)
        {
            CustomPathPlanner = (_, _) =>
            [
                new Vector3(0f, 302f, 0f),
                new Vector3(6f, 305f, 0f),
                new Vector3(12f, 308f, 0f)
            ]
        };
        var ctrl = new MacroNavexController(navigation);

        // Idle 状态返回 0。
        Span<Vector3> buf = stackalloc Vector3[8];
        Assert.Equal(0, ctrl.CopyWaypoints(buf, out var idleIdx));
        Assert.Equal(0, idleIdx);

        // 开始移动后，首点 (0,302,0) 立即越过，currentIndex 指向下标 1，但完整 3D 路点均保留（含 Y 高度）。
        Assert.True(ctrl.StartMoveTo(new Vector3(0f, 302f, 0f), new Vector3(12f, 308f, 0f)));
        var copied = ctrl.CopyWaypoints(buf, out var curIdx);
        Assert.Equal(3, copied);
        Assert.Equal(1, curIdx);
        Assert.Equal(new Vector3(0f, 302f, 0f), buf[0]);
        Assert.Equal(new Vector3(6f, 305f, 0f), buf[1]);
        Assert.Equal(new Vector3(12f, 308f, 0f), buf[2]);

        // 暂停态仍可只读拷贝完整路点，到达终点后返回 0。
        ctrl.Pause();
        Assert.Equal(3, ctrl.CopyWaypoints(buf, out var pausedIdx));
        Assert.Equal(1, pausedIdx);

        ctrl.Resume();
        ctrl.Update(new Vector3(12f, 308f, 0f), nowSec: 2f);
        Assert.Equal(MacroNavigationStatus.Arrived, ctrl.Status);
        Assert.Equal(0, ctrl.CopyWaypoints(buf, out var arrivedIdx));
        Assert.Equal(0, arrivedIdx);
    }

    [Fact]
    public void RetargetWhileMovingKeepsFollowingCachedWaypointsDuringAsyncPlanning()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world) { DeferPlanCompletion = true };
        var ctrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, ctrl);

        // 1. 首次规划异步完成并进入 Moving。
        var firstMacro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(20f, 0f, 0f), StopDistanceYalms: 0.5f);
        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in firstMacro, nowSec: 0f);
        Assert.Equal(MacroNavigationStatus.Planning, ctrl.Status);
        Assert.True(navigation.CompletePendingPlan(ctrl.ActivePlanId));
        var movingDecision = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in firstMacro, nowSec: 0.05f);
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.True(movingDecision.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);

        // 2. 移动途中目标偏移 > 0.5y 触发异步重算：必须继续沿旧缓存路点前行，不调用 Stop() 造成急停抽搐。
        var retargetMacro = firstMacro with { Destination3D = new Vector3(22f, 0f, 6f) };
        var retargetDecision = arbiter.Update(new Vector3(4f, 0f, 0f), MicroMovementRequest.None, in retargetMacro, nowSec: 0.5f);
        var pendingRetargetId = ctrl.ActivePlanId;
        Assert.NotEqual(0UL, pendingRetargetId);
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.True(retargetDecision.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);

        // 3. 新计划就绪后原子切换至新路点并立即释放计划。
        Assert.True(navigation.CompletePendingPlan(pendingRetargetId));
        var swappedDecision = arbiter.Update(new Vector3(5f, 0f, 0f), MicroMovementRequest.None, in retargetMacro, nowSec: 0.6f);
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.Equal(0UL, ctrl.ActivePlanId);
        Assert.Equal(0, navigation.ActivePlanCount);
        Assert.True(swappedDecision.LocalMovementActive);
        Assert.Equal(new Vector3(22f, 0f, 6f), ctrl.CurrentWaypoint);
    }

    [Fact]
    public void DisconnectedSameFloorTargetRecoversViaConnectedPullbackSnap()
    {
        // 复现 T1208 [6] lgb_warp_7：起点 (-100.3, -500, 153.7) 在走廊网格上，目标 (-99.9, -497.8, 138.5) 也在网格上但孤立不连通。
        var start = new Vector3(-100.3f, -500f, 153.7f);
        var disconnectedTarget = new Vector3(-99.944f, -497.823f, 138.515f);
        var nav = new DisconnectedIslandNavigationStub(connectedMinZ: 145f, corridorY: -500f);
        var ctrl = new MacroNavexController(nav);

        var step = ctrl.Follow(start, disconnectedTarget, toleranceYalms: 2.0f, forceReplan: false, nowSec: 1.0f);

        Assert.Equal(MacroNavigationStatus.Moving, step.Status);
        Assert.True(step.NextWaypoint.HasValue);
        Assert.True(step.NextWaypoint!.Value.Z >= 145f);
        Assert.True(step.NextWaypoint.Value.Z < start.Z);
        Assert.Equal(0, ctrl.ConsecutiveFailures);
    }

    [Fact]
    public void IntermediateCornerLookaheadSmoothsDenseWallWaypointsAndRespectsLineOfSight()
    {
        var world = new SimulatedCombatWorld();
        var navigation = new MockMemApiNavigation(world)
        {
            CustomPathPlanner = (_, _) =>
            [
                new Vector3(0f, 0f, 0f),
                new Vector3(1.0f, 0f, 0f),
                new Vector3(1.6f, 0f, 0.2f),
                new Vector3(2.4f, 0f, 0.4f),
                new Vector3(8.0f, 0f, 0.4f)
            ]
        };
        var ctrl = new MacroNavexController(navigation);

        // 距离第一密贴拐点 1.0y（< LookaheadDistanceYalms=1.25y）且 LOS 通畅：应前瞻越过贴墙拐点 (1.0, 0, 0)。
        var openStep = ctrl.Follow(Vector3.Zero, new Vector3(8.0f, 0f, 0.4f), toleranceYalms: 0.5f, forceReplan: false, nowSec: 0f);
        Assert.Equal(MacroNavigationStatus.Moving, openStep.Status);
        Assert.True(openStep.NextWaypoint.HasValue);
        Assert.True(openStep.NextWaypoint!.Value.X > 1.05f);

        // 若前瞻直线被墙角障碍物遮挡，则必须安全回退至原始拐点 (1.0, 0, 0)，绝不切穿墙角。
        navigation.AddObstacleCircle(new Vector3(0.6f, 0f, 0.08f), radius: 0.25f);
        var blockedStep = ctrl.Follow(Vector3.Zero, new Vector3(8.0f, 0f, 0.4f), toleranceYalms: 0.5f, forceReplan: true, nowSec: 1f);
        Assert.Equal(MacroNavigationStatus.Moving, blockedStep.Status);
        Assert.Equal(new Vector3(1.0f, 0f, 0f), blockedStep.NextWaypoint);
    }

    [Fact]
    public void SmoothHorizontalDirectionDampsMicroJitterAndSnapsOnSharpTurn()
    {
        var baseDir = new Vector2(1f, 0f);

        // 1. 0.8° 墙体微抖：落入死区，保持原方向不变。
        var tinyAngle = 0.8f * (MathF.PI / 180f);
        var tinyTarget = new Vector2(MathF.Cos(tinyAngle), MathF.Sin(tinyAngle));
        var held = MemApiMovement.SmoothHorizontalDirection(baseDir, hasSmoothed: true, tinyTarget, out var snappedTiny);
        Assert.False(snappedTiny);
        Assert.Equal(baseDir, held);

        // 2. 15° 贴墙微偏：按平滑系数部分跟进，输出保持单位向量。
        var midAngle = 15f * (MathF.PI / 180f);
        var midTarget = new Vector2(MathF.Cos(midAngle), MathF.Sin(midAngle));
        var blended = MemApiMovement.SmoothHorizontalDirection(baseDir, hasSmoothed: true, midTarget, out var snappedMid);
        Assert.False(snappedMid);
        Assert.InRange(blended.Length(), 0.999f, 1.001f);
        Assert.True(blended.Y > 0.01f && blended.Y < midTarget.Y);

        // 3. 90° 急转/避险：超过 45° 立即吸附，零延迟。
        var sharpTarget = new Vector2(0f, 1f);
        var sharp = MemApiMovement.SmoothHorizontalDirection(baseDir, hasSmoothed: true, sharpTarget, out var snappedSharp);
        Assert.True(snappedSharp);
        Assert.Equal(sharpTarget, sharp);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(10, 0, false)]
    [InlineData(0, -15, false)]
    [InlineData(18, 0, false)]
    [InlineData(-18, 0, false)]
    [InlineData(12, 12, false)]
    [InlineData(19, 0, true)]
    [InlineData(-19, 0, true)]
    [InlineData(0, 20, true)]
    [InlineData(0, -25, true)]
    [InlineData(13, 13, true)]
    [InlineData(-13, -13, true)]
    [InlineData(100, 0, true)]
    [InlineData(-100, 100, true)]
    public void GamepadStickDeadzoneRejectsDriftAndDetectsDeflection(int axisX, int axisY, bool expectedActive)
    {
        Assert.Equal(expectedActive, MemApiMovement.IsGamepadStickActive(axisX, axisY));
    }

    [Fact]
    public void GamepadStickNormalizedHelperHandlesCustomDeadzoneAndNonFiniteValues()
    {
        Assert.False(MemApiMovement.IsNormalizedStickActive(float.NaN, 0.5f));
        Assert.False(MemApiMovement.IsNormalizedStickActive(0.5f, float.PositiveInfinity));
        Assert.False(MemApiMovement.IsNormalizedStickActive(float.NegativeInfinity, 0f));

        // 自定义死区与边界夹紧。
        Assert.False(MemApiMovement.IsGamepadStickActive(0, 0, deadzone: 0f));
        Assert.True(MemApiMovement.IsGamepadStickActive(1, 0, deadzone: 0f));
        Assert.False(MemApiMovement.IsGamepadStickActive(20, 0, deadzone: 0.25f));
        Assert.True(MemApiMovement.IsGamepadStickActive(26, 0, deadzone: 0.25f));
        Assert.True(MemApiMovement.IsNormalizedStickActive(0.25f, 0f, deadzone: float.NaN));
    }

    [Fact]
    public void MemApiMovementIsManualMovementActiveDegradesSafelyOffline()
    {
        var interop = DispatchProxyStub.Create<IGameInteropProvider>((_, _) => throw new NotSupportedException());
        var objectTable = DispatchProxyStub.Create<IObjectTable>((_, _) => DispatchProxyStub.Default(typeof(object)));
        using var movement = new MemApiMovement(interop, objectTable, new MockGameConfig().Service);

        Assert.False(movement.IsManualMovementActive());
    }

    /// <summary>模拟同层孤立网格岛（Z &gt;= connectedMinZ 彼此连通，Z &lt; connectedMinZ 在网格上但不与走廊连通）。</summary>
    private sealed class DisconnectedIslandNavigationStub(float connectedMinZ, float corridorY) : IMemApiNavigation
    {
        private readonly Dictionary<ulong, NavigationPlanInfo> _plans = [];
        private ulong _nextId = 1;

        public bool IsAvailable => true;
        public long SessionEpoch => 21L;
        public bool IsGroundReady => true;

        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => true;

        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) =>
            point.Z >= connectedMinZ ? new Vector3(point.X, corridorY, point.Z) : point;

        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) =>
            (from.Z >= connectedMinZ && to.Z >= connectedMinZ)
            || (from.Z < connectedMinZ && to.Z < connectedMinZ);

        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) =>
            QueryGroundIsConnected(from, to);

        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f)
        {
            var id = _nextId++;
            if (!QueryGroundIsConnected(from, to))
            {
                _plans[id] = new NavigationPlanInfo(
                    NavigationPlanState.PlanFailed,
                    PathStatus: 3,
                    CurrentStep: 0,
                    TotalSteps: 0,
                    CurrentAction: 0,
                    Destination: to,
                    Waypoints: Array.Empty<Vector3>());
                return id;
            }

            _plans[id] = new NavigationPlanInfo(
                NavigationPlanState.Ready,
                PathStatus: 1,
                CurrentStep: 0,
                TotalSteps: 2,
                CurrentAction: 0,
                Destination: to,
                Waypoints: [from, to]);
            return id;
        }

        public bool PlanCancel(ulong planId) => _plans.Remove(planId);

        public NavigationPlanInfo? PlanGetInfo(ulong planId) =>
            _plans.TryGetValue(planId, out var info) ? info : null;

        public void PlanRelease(ulong planId) => _plans.Remove(planId);
    }
}
