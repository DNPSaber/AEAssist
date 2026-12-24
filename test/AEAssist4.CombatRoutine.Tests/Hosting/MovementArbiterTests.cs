using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 宏观纯算路导航控制器、滚动局部地形限流采样器与单一运动主权仲裁器（用户抢占、同帧微观抢占、本地路点跟随、超时释放与死区防抖）测试。
/// </summary>
public sealed class MovementArbiterTests
{
    [Fact]
    public void UserManualOverridePreemptsImmediatelyAndHoldsFourHundredMsHysteresis()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        // 先启动纯算路宏观寻路：Navex 计划立即可用并立即释放，移动由本地 IMemApiMovement 接管。
        var macro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(30f, 0f, 0f));
        var d0 = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1.0f);
        Assert.Equal(MovementOwner.MacroNavex, d0.Owner);
        Assert.True(d0.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);
        Assert.Equal(0, navigation.ActivePlanCount);

        // 用户按下手动移动键：立即抢占并停止本地移动。
        movement.SimulatedUserManualOverride = true;
        var d1 = arbiter.Update(Vector3.Zero, new MicroMovementRequest(true, true, new Vector3(5f, 0f, 0f)), in macro, nowSec: 1.2f);
        Assert.Equal(MovementOwner.UserManualOverride, d1.Owner);
        Assert.False(movement.IsOverrideActive);
        Assert.Equal(0, navigation.ActivePlanCount);

        // 松键后 0.25s（< 0.4s）：仍保持 UserManualOverride 迟滞锁，不抢回移动。
        movement.SimulatedUserManualOverride = false;
        var d2 = arbiter.Update(Vector3.Zero, new MicroMovementRequest(true, true, new Vector3(5f, 0f, 0f)), in macro, nowSec: 1.45f);
        Assert.Equal(MovementOwner.UserManualOverride, d2.Owner);
        Assert.False(movement.IsOverrideActive);
        Assert.InRange(d2.RemainingHysteresisSec, 0.14f, 0.16f);

        // 松键后 0.45s（>= 0.4s）：迟滞锁解除，微观避险正常接管。
        var d3 = arbiter.Update(Vector3.Zero, new MicroMovementRequest(true, true, new Vector3(5f, 0f, 0f)), in macro, nowSec: 1.65f);
        Assert.Equal(MovementOwner.MicroSolver, d3.Owner);
        Assert.True(movement.IsOverrideActive);
    }

    [Fact]
    public void MacroToMicroTransitionPreemptsImmediatelyAndReleasesPendingPlan()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world) { DeferPlanCompletion = true };
        var macroCtrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroCtrl);
        var macro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(20f, 0f, 0f));

        // 发起异步算路：挂起中不触发本地移动，Navex 侧保有 1 个未释放计划。
        var dMacro = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 0f);
        Assert.Equal(MovementOwner.MacroNavex, dMacro.Owner);
        Assert.Equal(MacroNavigationStatus.Planning, macroCtrl.Status);
        Assert.NotEqual(0UL, macroCtrl.ActivePlanId);
        Assert.Equal(1, navigation.ActivePlanCount);
        Assert.False(movement.IsOverrideActive);

        // 走廊遭遇 AOE 切微观：同帧直接抢占并立即释放挂起中的 Navex 计划，无需等待握手帧。
        var micro = new MicroMovementRequest(IsActive: true, HasActiveHazard: true, TargetPoint3D: new Vector3(0f, 0f, 5f));
        var dMicro = arbiter.Update(Vector3.Zero, in micro, in macro, nowSec: 0.05f);
        Assert.Equal(MovementOwner.MicroSolver, dMicro.Owner);
        Assert.True(dMicro.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);
        Assert.Equal(0UL, macroCtrl.ActivePlanId);
        Assert.Equal(0, navigation.ActivePlanCount);
        Assert.Equal(1, navigation.PlanReleaseCount);
    }

    [Fact]
    public void MicroSolverHoldsHalfSecondAfterHazardClearsAndAppliesArrivalDeadband()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var macroCtrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroCtrl)
        {
            ArrivalDeadbandYalms = 0.30f
        };

        var macro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(25f, 0f, 0f));
        var microActive = new MicroMovementRequest(IsActive: true, HasActiveHazard: true, TargetPoint3D: new Vector3(4f, 0f, 0f));

        // 1. 直接进入 MicroSolver。
        var d1 = arbiter.Update(Vector3.Zero, in microActive, in macro, nowSec: 1.0f);
        Assert.Equal(MovementOwner.MicroSolver, d1.Owner);
        Assert.True(movement.IsOverrideActive);

        // 2. 落点距离 <= 0.30y 到达死区时立即停止本地移动防抽搐。
        var nearTarget = new Vector3(3.8f, 0f, 0f);
        var dDeadband = arbiter.Update(nearTarget, in microActive, in macro, nowSec: 1.2f);
        Assert.Equal(MovementOwner.MicroSolver, dDeadband.Owner);
        Assert.True(dDeadband.WithinArrivalDeadband);
        Assert.False(movement.IsOverrideActive);

        // 3. 脱险后 0.3s（< 0.5s）：仍必须保持 MicroSolver，不交回 MacroNavex。
        var dHold = arbiter.Update(nearTarget, MicroMovementRequest.None, in macro, nowSec: 1.5f);
        Assert.Equal(MovementOwner.MicroSolver, dHold.Owner);
        Assert.Equal(0, navigation.PlanCreateCount);

        // 4. 脱险满 0.5s（t = 1.75s >= 1.2 + 0.5）：交回 MacroNavex，获取路点并立即释放计划、在本地启动移动。
        var dYield = arbiter.Update(nearTarget, MicroMovementRequest.None, in macro, nowSec: 1.75f);
        Assert.Equal(MovementOwner.MacroNavex, dYield.Owner);
        Assert.True(movement.IsOverrideActive);
        Assert.Equal(1, navigation.PlanCreateCount);
        Assert.Equal(0, navigation.ActivePlanCount);
    }

    [Fact]
    public void RollingPatchSamplerCapsPerFrameIpcAtEightAndValidatesL0LandingAndFallback()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var navigation = new MockMemApiNavigation(world);
        navigation.AddObstacleCircle(new Vector3(6f, 0f, 0f), radius: 1.5f);
        navigation.CustomPathPlanner = (_, _) => [new Vector3(-6f, 0f, 0f), new Vector3(4f, 0f, 0f)];

        var macroCtrl = new MacroNavexController(navigation);
        Assert.True(macroCtrl.StartMoveTo(Vector3.Zero, new Vector3(4f, 0f, 0f)));
        Assert.Equal(0, navigation.ActivePlanCount);

        Span<Vector2> waypointsXZ = stackalloc Vector2[16];
        var wpCount = macroCtrl.CopyActiveWaypointsXZ(waypointsXZ);
        Assert.Equal(2, wpCount);

        var patch = new RollingWalkablePatch();
        // 即使传入超限值 20，内部也硬限幅至 <= 8。
        var sampler = new RollingPatchSampler(navigation, patch, maxProbesPerFrame: 20);
        Assert.Equal(RollingPatchSampler.MaxAllowedProbesPerFrame, sampler.MaxProbesPerFrame);

        var beforeQueries = navigation.SpatialQueryCount;
        var stats = sampler.UpdateFrame(Vector3.Zero, nowSec: 1.0f, activeWaypointsXZ: waypointsXZ[..wpCount]);
        var frameQueries = navigation.SpatialQueryCount - beforeQueries;

        Assert.True(stats.NavexActive);
        Assert.True(stats.PrefilledCells > 0);
        Assert.InRange(stats.ProbesIssued, 1, 8);
        Assert.True(frameQueries <= 8);

        // L0 落点落在障碍物内部：Contains+LOS 校验失败并立即标墙。
        Assert.False(sampler.ValidateL0LandingPoint(Vector3.Zero, new Vector2(6f, 0f)));
        Assert.Equal(WalkableCellState.Blocked, patch.GetCellState(new Vector2(6f, 0f)));

        // 无 Navex 降级：切入足迹胶囊 + 实体凸包 + 3s 受阻方向软障碍，0 空间 IPC。
        navigation.IsAvailable = false;
        var beforeFallbackQueries = navigation.SpatialQueryCount;
        ReadOnlySpan<Vector2> alliesAndMobs = [new Vector2(0f, 0f), new Vector2(5f, 0f), new Vector2(5f, 5f), new Vector2(0f, 5f)];
        var fallbackStats = sampler.UpdateFrame(
            new Vector3(1f, 0f, 1f),
            nowSec: 2.0f,
            fallbackEntitiesXZ: alliesAndMobs,
            blockedDirectionHint: new Vector2(1f, 0f));

        Assert.False(fallbackStats.NavexActive);
        Assert.Equal(beforeFallbackQueries, navigation.SpatialQueryCount);
        Assert.False(patch.HasNavexSupport);
        Assert.True(patch.ContainsWalkable(new Vector2(2.5f, 2.5f), nowSec: 2.0f));
        Assert.True(patch.IsBlockedBySoftObstacle(new Vector2(1f, 1f), new Vector2(3f, 1f), nowSec: 3.5f));
        Assert.False(patch.IsBlockedBySoftObstacle(new Vector2(1f, 1f), new Vector2(3f, 1f), nowSec: 5.5f));
    }

    [Fact]
    public void MacroNavexControllerHandlesSessionEpochChangeAndDegradedStraightLineFallback()
    {
        var world = new SimulatedCombatWorld();
        var navigation = new MockMemApiNavigation(world);
        var ctrl = new MacroNavexController(navigation);

        Assert.True(ctrl.StartMoveTo(Vector3.Zero, new Vector3(10f, 0f, 0f)));
        Assert.Equal(1, navigation.PlanCreateCount);
        Assert.Equal(0, navigation.ActivePlanCount);
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);

        // SessionEpoch 变更后自动失效缓存路点并重算新计划。
        navigation.BumpSessionEpoch();
        var epochStep = ctrl.Update(Vector3.Zero, nowSec: 1f);
        Assert.True(epochStep.SessionEpochChanged);
        Assert.Equal(2, navigation.PlanCreateCount);
        Assert.Equal(0, navigation.ActivePlanCount);
        Assert.Equal(MacroNavigationStatus.Moving, epochStep.Status);

        // Navex 下线后降级为直线方向提示。
        navigation.IsAvailable = false;
        var degradedStep = ctrl.Update(new Vector3(2f, 0f, 0f), nowSec: 2f);
        Assert.True(degradedStep.IsDegraded);
        Assert.Equal(MacroNavigationStatus.DegradedStraightLine, degradedStep.Status);
        Assert.InRange(degradedStep.FallbackDirection.X, 0.99f, 1.01f);

        // 抵达容差内自动判定 Arrived。
        var arrivedStep = ctrl.Update(new Vector3(9.8f, 0f, 0f), nowSec: 3f);
        Assert.Equal(MacroNavigationStatus.Arrived, arrivedStep.Status);
    }

    [Fact]
    public void RepeatedSameDestinationKeepsOnePlanAndANewDestinationReplansOnce()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var plans = 0;
        navigation.CustomPathPlanner = (from, to) => { plans++; return [from, to]; };
        var arbiter = new MovementArbiter(movement, navigation);

        var first = new MacroMovementRequest(true, new Vector3(30f, 0f, 0f), StopDistanceYalms: 2f);
        for (var frame = 0; frame < 60; frame++)
            arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in first, nowSec: frame / 60f);
        Assert.Equal(1, plans);
        Assert.Equal(0, navigation.ActivePlanCount);

        var second = first with { Destination3D = new Vector3(0f, 0f, 30f) };
        for (var frame = 60; frame < 120; frame++)
            arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in second, nowSec: frame / 60f);
        Assert.Equal(2, plans);

        // 看门狗要求重算时重算一次；意图消失后停止本地移动并清理计划。
        var replan = second with { ForceReplan = true };
        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in replan, nowSec: 3f);
        Assert.Equal(3, plans);
        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, MacroMovementRequest.None, nowSec: 3.1f);
        Assert.False(movement.IsOverrideActive);
        Assert.Equal(0, navigation.ActivePlanCount);
    }

    [Fact]
    public void UnreachableDestinationIsRetriedAtIntervalsInsteadOfEveryFrame()
    {
        var world = new SimulatedCombatWorld();
        var navigation = new MockMemApiNavigation(world);
        var attempts = 0;
        navigation.CustomPathPlanner = (_, _) => { attempts++; return null; };
        var arbiter = new MovementArbiter(new MockMemApiMovement(world), navigation);
        var macro = new MacroMovementRequest(true, new Vector3(30f, 0f, 0f));

        for (var frame = 0; frame < 180; frame++)
            arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: frame / 60f);

        Assert.InRange(attempts, 2, 4);
        Assert.Equal(0, navigation.ActivePlanCount);
    }

    [Fact]
    public void ADestinationDirectlyBelowIsNotTreatedAsArrived()
    {
        var world = new SimulatedCombatWorld();
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(new MockMemApiMovement(world), navigation);
        var macro = new MacroMovementRequest(true, new Vector3(0f, -18.8f, 0f), StopDistanceYalms: 2f);

        Assert.False(arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1f).WithinArrivalDeadband);
        Assert.Equal(1, navigation.PlanCreateCount);
        Assert.Equal(0, navigation.ActivePlanCount);
        Assert.True(arbiter.Update(new Vector3(0f, -18.8f, 1f), MicroMovementRequest.None, in macro, nowSec: 2f).WithinArrivalDeadband);
    }

    [Fact]
    public void PlanCreateReturningZeroWhenNavexIsReadyMarksFailedWithoutStraightLineFallback()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var navigation = new RejectingPlanNavigationStub();
        var ctrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, ctrl);
        var macro = new MacroMovementRequest(true, new Vector3(30f, 0f, 0f), StopDistanceYalms: 2f);

        var decision = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1f);
        Assert.Equal(MacroNavigationStatus.Failed, ctrl.Status);
        Assert.False(ctrl.IsDegradedMode);
        Assert.Equal(1, ctrl.ConsecutiveFailures);
        Assert.Equal(-1, ctrl.LastPathStatus);
        Assert.False(decision.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);
    }

    [Fact]
    public void AsyncPlanningPollsUntilReadyReleasesPlanAndFollowsMultiSegmentWaypointsLocally()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world)
        {
            DeferPlanCompletion = true,
            CustomPathPlanner = (_, _) => [new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f), new Vector3(10f, 0f, 10f)]
        };
        var ctrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, ctrl);
        var dest = new Vector3(10f, 0f, 10f);
        var macro = new MacroMovementRequest(IsActive: true, Destination3D: dest, StopDistanceYalms: 0.35f);

        // 发起异步规划：保持 Planning，本地移动关闭。
        var d0 = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro, nowSec: 0f);
        Assert.Equal(MacroNavigationStatus.Planning, ctrl.Status);
        var pendingId = ctrl.ActivePlanId;
        Assert.NotEqual(0UL, pendingId);
        Assert.False(d0.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);

        // Navex 完成算路：下一帧拷贝路点后立即调用 PlanRelease，ActivePlanCount 归零，本地沿拐点开始移动。
        Assert.True(navigation.CompletePendingPlan(pendingId));
        var d1 = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro, nowSec: 0.05f);
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.Equal(0UL, ctrl.ActivePlanId);
        Assert.Equal(0, navigation.ActivePlanCount);
        Assert.Equal(1, navigation.PlanReleaseCount);
        Assert.True(d1.LocalMovementActive);

        var visitedCorner = false;
        var t = 0.1f;
        for (var i = 0; i < 400 && ctrl.Status != MacroNavigationStatus.Arrived; i++)
        {
            movement.Step(20);
            t += 0.02f;
            arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro, nowSec: t);
            if (MacroNavexController.HorizontalDistance(world.Player.PositionYalms, new Vector3(10f, 0f, 0f)) <= 1.0f)
                visitedCorner = true;
        }

        Assert.True(visitedCorner);
        Assert.Equal(MacroNavigationStatus.Arrived, ctrl.Status);
        Assert.False(movement.IsOverrideActive);
        Assert.True(MacroNavexController.HorizontalDistance(world.Player.PositionYalms, dest) <= 0.40f);
    }

    [Fact]
    public void StalledPlanningReleasesPlanAfterTimeoutAndMarksFailed()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world) { DeferPlanCompletion = true };
        var ctrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, ctrl);
        var macro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(20f, 0f, 0f));

        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1.0f);
        Assert.Equal(MacroNavigationStatus.Planning, ctrl.Status);
        Assert.Equal(1, navigation.ActivePlanCount);

        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1.0f + MacroNavexController.PlanningTimeoutSec + 0.1f);
        Assert.Equal(MacroNavigationStatus.Failed, ctrl.Status);
        Assert.Equal(0UL, ctrl.ActivePlanId);
        Assert.Equal(0, navigation.ActivePlanCount);
        Assert.Equal(1, navigation.PlanReleaseCount);
        Assert.False(movement.IsOverrideActive);
    }

    [Fact]
    public void MacroDeflectOverridesLocalDirectionWhileMovingAlongNavexPath()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var ctrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, ctrl);

        var deflectDir = new Vector3(0f, 0f, 1f);
        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(20f, 0f, 0f),
            DeflectDirection3D: deflectDir);

        var dMoving = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 0f);
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.True(dMoving.LocalMovementActive);
        Assert.NotNull(movement.DesiredDirection);
        Assert.InRange(movement.DesiredDirection!.Value.Z, 0.99f, 1.01f);

        // 算路失败（如卡离导航网格）但存在显式卡死微偏方向时，必须允许按原始偏转方向脱离网格外死角；无偏转时则停止。
        navigation.CustomPathPlanner = (_, _) => null;
        var failedMacroWithDeflect = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(40f, 0f, 0f),
            DeflectDirection3D: deflectDir);
        var dFailedDeflect = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in failedMacroWithDeflect, nowSec: 1f);
        Assert.Equal(MacroNavigationStatus.Failed, ctrl.Status);
        Assert.True(dFailedDeflect.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);
        Assert.NotNull(movement.DesiredDirection);
        Assert.InRange(movement.DesiredDirection!.Value.Z, 0.99f, 1.01f);

        var failedMacroNoDeflect = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(40f, 0f, 0f));
        var dFailedStop = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in failedMacroNoDeflect, nowSec: 1.5f);
        Assert.Equal(MacroNavigationStatus.Failed, ctrl.Status);
        Assert.False(dFailedStop.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);
    }

    /// <summary>模拟 Navex 在线且地面就绪但 PlanCreate 返回 0 的测试替身。</summary>
    private sealed class RejectingPlanNavigationStub : IMemApiNavigation
    {
        public bool IsAvailable => true;
        public long SessionEpoch => 1;
        public bool IsGroundReady => true;

        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => false;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => null;
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => false;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => false;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) => 0;
        public bool PlanCancel(ulong planId) => false;
        public NavigationPlanInfo? PlanGetInfo(ulong planId) => null;
        public void PlanRelease(ulong planId) { }
    }
}
