using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// Issue #215 (T837) 与 T1063 移动与宿主管线回归测试：
/// 覆盖纯垂直吸附与凸丘回拉、Navex 连续失败直行兜底、有界首领房边缘假 los_blocked 拦截及看门狗日志防抖。
/// </summary>
public sealed class MovementIssue215And1063RegressionTests
{
    private static readonly CombatPositioningDutyContext BossArenaDutyContext = new(
        IsDutyFlowEnabled: true,
        IsActive: true,
        IsNonBossCombatHold: false,
        IsBossArena: true,
        IsInsideBossArena: true,
        AnchorPosition: new Vector3(-15f, 0f, 240f),
        LeashRadiusYalms: 19.5f);

    [Fact]
    public void MacroNavexSnapsVerticalOnlyOffMeshTargetAndConnectedHillTarget()
    {
        // 复现 T837 lgb_wp_30：目标 XZ 正好位于导航网格正下方（horizDist=0, ΔY=+3.55y），
        // 且玩家处于山脊高处（Y=7.5 -> dest.Y=-1.0, |ΔY|=8.5 > 5.0y）仍通过连通性校验吸附成功。
        var destination = new Vector3(-9.81f, -1.00f, 129.16f);
        var snappedFloor = new Vector3(-9.81f, 2.55f, 129.16f);
        var hillPlayerPos = new Vector3(-12.50f, 7.50f, 165.00f);

        var nav = new ConfigurableNavStub
        {
            PlanCreateHandler = (_, to) => Vector3.Distance(to, snappedFloor) < 0.05f,
            NearestPointHandler = (probe, ext) =>
                MathF.Abs(probe.X - destination.X) <= ext.X
                && MathF.Abs(probe.Z - destination.Z) <= ext.Z
                && MathF.Abs(snappedFloor.Y - probe.Y) <= ext.Y
                    ? snappedFloor
                    : null,
            ConnectedHandler = (from, to) => Vector3.Distance(to, snappedFloor) < 0.05f && from.Y >= 0f
        };

        var ctrl = new MacroNavexController(nav);
        Assert.True(ctrl.StartMoveTo(hillPlayerPos, destination, toleranceYalms: 2.0f));
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.Equal(0, ctrl.ConsecutiveFailures);
    }

    [Fact]
    public void MacroNavexRecoversViaConvexHillPullbackWhenLinearChordPassesUnderground()
    {
        // 起点 (-14.6, 0.1, 197.8) 到远端不可达目标 (-9.8, -1.0, 129.2)，中间山丘高程 +6.8y；
        // 线性插值探针位于山体地下（Y≈-0.8）查不到地面，抬升山脊探针命中连通山脊面后成功建路。
        var start = new Vector3(-14.6f, 0.1f, 197.8f);
        var destination = new Vector3(-9.8f, -1.0f, 129.2f);

        var nav = new ConfigurableNavStub
        {
            PlanCreateHandler = (_, to) => to.Y >= 4.0f && to.Z >= 133.0f,
            NearestPointHandler = (probe, ext) =>
            {
                if (probe.Z < 133.0f)
                    return null;
                const float hillSurfaceY = 6.2f;
                return MathF.Abs(hillSurfaceY - probe.Y) <= ext.Y
                    ? new Vector3(probe.X, hillSurfaceY, probe.Z)
                    : null;
            },
            ConnectedHandler = (_, to) => to.Y >= 4.0f && to.Z >= 133.0f
        };

        var ctrl = new MacroNavexController(nav);
        Assert.True(ctrl.StartMoveTo(start, destination, toleranceYalms: 2.0f));
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.True(ctrl.CurrentWaypoint.HasValue);
        Assert.InRange(ctrl.CurrentWaypoint!.Value.Y, 6.0f, 6.5f);
    }

    [Fact]
    public void MovementArbiterFallsBackToStraightLineAfterRepeatedNavexFailureUnlessVerifiedPathRequired()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(0f, 1f, 0f) });
        var movement = new MockMemApiMovement(world);
        var navigation = new AlwaysFailingNavStub();
        var ctrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, ctrl);
        var dest = new Vector3(30f, 2.5f, 0f);
        var macro = new MacroMovementRequest(IsActive: true, Destination3D: dest, StopDistanceYalms: 2.0f);

        // 第 1 次失败：保守停步等待重算。
        var first = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro, nowSec: 0f);
        Assert.Equal(MacroNavigationStatus.Failed, ctrl.Status);
        Assert.Equal(1, ctrl.ConsecutiveFailures);
        Assert.False(first.LocalMovementActive);

        // 第 2 次连续失败（!RequiresVerifiedPath 且非跨图大落差）：直接退化直行推进，不再每轮冻结 3.0s。
        var second = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro, nowSec: 1.1f);
        Assert.Equal(MacroNavigationStatus.Failed, ctrl.Status);
        Assert.Equal(2, ctrl.ConsecutiveFailures);
        Assert.True(second.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);

        // 若微观层声明 RequireVerifiedPath，必须严守核验路点边界、立即停步。
        var verifiedOnlyMicro = MicroMovementRequest.None with { FloorConstraint = MicroFloorConstraint.RequireVerifiedPath };
        var blocked = arbiter.Update(world.Player.PositionYalms, verifiedOnlyMicro, in macro, nowSec: 1.2f);
        Assert.False(blocked.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);

        // 跨副地图超大落差（|ΔY| > 25y）同样不得直行兜底。
        var crossSubMapMacro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(30f, 308f, 0f), StopDistanceYalms: 2.0f);
        arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in crossSubMapMacro, nowSec: 3.0f);
        var crossSecond = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in crossSubMapMacro, nowSec: 5.0f);
        Assert.False(crossSecond.LocalMovementActive);
    }

    [Fact]
    public void BossArenaRimNavmeshEdgeFalseLosDoesNotBypassPlanarYieldOrTriggerFalseLosBlocked()
    {
        var mechBoss = new CombatPositioningMechanicsContext(
            IsControlMovementEnabled: true,
            IsMicroActivelyDriving: false,
            IsBossEngaged: true,
            HasActiveBoundedArena: true,
            HasActivePlanarGoal: true);

        // 复现 T837 Boss 1 冲锋至场地边沿（r=19.46y），近战已贴脸（dist=0.0y），
        // 但 Navex QueryGroundHasLineOfSight 因 Boss 中心落出网格边沿返回 false。
        var bossPos = new Vector3(-15f, 0f, 259.46f);
        var playerPos = new Vector3(-15f, 0f, 256.46f); // hitbox 距离 = 3.0 - (0.5 + 3.0) => 0.0y 贴脸
        var frame = MakeBossFrame(playerPos, bossPos);

        // 1. 有真实 3D 碰撞且 3D 视线通畅：无视 navmesh 边缘假 false，直接礼让平面机制。
        var collisionClear = new StubCollision(isAvailable: true, losResult: true);
        var ctrlWithCollision = new CombatPositioningController(collision: collisionClear);
        var reqClear = ctrlWithCollision.Evaluate(
            in frame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => false,
            nowSec: 1.0f,
            mechanicsContext: in mechBoss);
        Assert.False(reqClear.IsActive);
        Assert.Equal("YieldToPlanarMechanics", ctrlWithCollision.LastDiagnostics.SkipReason);

        // 2. 无 3D 碰撞但在有界首领平面场地内：navmesh 边缘 false 不得触发假 los_blocked。
        var ctrlBounded = new CombatPositioningController();
        var reqBounded = ctrlBounded.Evaluate(
            in frame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => false,
            nowSec: 1.0f,
            mechanicsContext: in mechBoss);
        Assert.False(reqBounded.IsActive);
        Assert.Equal("YieldToPlanarMechanics", ctrlBounded.LastDiagnostics.SkipReason);

        // 3. 真实服务端 562 视线受阻反馈（feedbackLosBlocked=true）：即使在有界场地内也正常绕障。
        var reqReal562 = ctrlBounded.Evaluate(
            in frame,
            in BossArenaDutyContext,
            new CombatPositioningRangeFeedback(10122UL, IsOutOfRange: false, IsLineOfSightBlocked: true, AtMs: 1_000L),
            default,
            hasLineOfSight: static (_, _) => false,
            nowSec: 1.1f,
            mechanicsContext: in mechBoss);
        Assert.True(reqReal562.IsActive);
        Assert.Equal("los_blocked", reqReal562.Reason);

        // 4. 3D 碰撞真实报告视线被实体柱子遮挡（collision.HasLineOfSight=false）：正常触发 los_blocked。
        var collisionBlocked = new StubCollision(isAvailable: true, losResult: false);
        var ctrlRealBlocked = new CombatPositioningController(collision: collisionBlocked);
        var reqReal3D = ctrlRealBlocked.Evaluate(
            in frame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => false,
            nowSec: 1.0f,
            mechanicsContext: in mechBoss);
        Assert.True(reqReal3D.IsActive);
        Assert.Equal("los_blocked", reqReal3D.Reason);
    }

    [Fact]
    public void CollisionLineOfSightLiftsActorFeetAboveFloorMeshAndAvoidsFalseLosBlocked()
    {
        // 复现 T1039（托托·拉克千狱）MT 贴脸拉怪与 Boss 1（y=-4.14）：
        // FFXIV 地面碰撞体带 0x4000 材质位，脚底高度射线会直接擦碰凹凸/斜坡地面误判 los_blocked，
        // 必须在眼高（+2.0y）或低矮洞顶回退胸高（+1.0y）检测视线。
        var floorY = -4.14f;
        var playerPos = new Vector3(-108.46f, floorY, 111.93f);
        var bossPos = new Vector3(-107.40f, floorY + 0.01f, 111.90f);
        var frame = MakeBossFrame(playerPos, bossPos) with
        {
            Player = MakeBossFrame(playerPos, bossPos).Player with
            {
                JobId = JobId.Gunbreaker,
                Role = JobRole.Tank
            }
        };

        var mechBoss = new CombatPositioningMechanicsContext(
            IsControlMovementEnabled: true,
            IsMicroActivelyDriving: false,
            IsBossEngaged: true,
            HasActiveBoundedArena: true,
            HasActivePlanarGoal: true);

        // 1. 地面 0x4000 阻挡脚底射线（Y <= floorY + 0.25），眼高/胸高均通畅 -> 礼让平面机制，绝不假 los_blocked。
        var floorBlockingCollision = new HeightAwareStubCollision(
            (from, to) => from.Y > floorY + 0.25f && to.Y > floorY + 0.25f);
        var ctrl = new CombatPositioningController(collision: floorBlockingCollision);
        var reqBoss = ctrl.Evaluate(
            in frame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => true,
            nowSec: 1.0f,
            mechanicsContext: in mechBoss);
        Assert.False(reqBoss.IsActive);
        Assert.Equal("YieldToPlanarMechanics", ctrl.LastDiagnostics.SkipReason);
        Assert.True(floorBlockingCollision.MinObservedFromY >= floorY + CombatPositioningController.CollisionLosEyeHeightYalms - 0.01f);

        // 2. 低矮拱门挡住眼高（>= floorY + 1.8）但胸高（+1.0y）通畅 -> 同样判定视线清晰，不触发假绕柱。
        var lowArchCollision = new HeightAwareStubCollision(
            (from, to) => from.Y > floorY + 0.25f && from.Y < floorY + 1.8f && to.Y > floorY + 0.25f && to.Y < floorY + 1.8f);
        var corridorDuty = new CombatPositioningDutyContext(
            IsDutyFlowEnabled: true,
            IsActive: true,
            IsNonBossCombatHold: true,
            IsBossArena: false,
            IsInsideBossArena: false,
            AnchorPosition: playerPos,
            LeashRadiusYalms: 18f);
        var ctrlArch = new CombatPositioningController(collision: lowArchCollision);
        var reqCorridor = ctrlArch.Evaluate(
            in frame,
            in corridorDuty,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => true,
            nowSec: 1.0f);
        Assert.False(reqCorridor.IsActive);
        Assert.Equal("WithinRange", ctrlArch.LastDiagnostics.SkipReason);

        // 3. BFS 视线解锁在斜坡上贴地修正候选点 Y 并拒绝未连通的跨墙候选点。
        var slopedTarget = new Vector3(0f, 2.0f, 8.0f);
        var foundUnblock = CombatPositioningController.TryFindLineOfSightUnblockPosition(
            new Vector3(0f, 0f, 0f),
            slopedTarget,
            hasLineOfSight: (cand, _) => MathF.Abs(cand.X) >= 1.5f && cand.Y >= 1.0f,
            out var unblockPos,
            stepYalms: 1.5f,
            maxRadiusYalms: 4.5f,
            isWalkable: static _ => true,
            isConnected: static (_, cand) => cand.X < 0f,
            resolveGroundY: static cand => cand.X < 0f ? 1.25f : 0f);
        Assert.True(foundUnblock);
        Assert.True(unblockPos.X <= -1.5f);
        Assert.Equal(1.25f, unblockPos.Y, 3);
    }

    [Fact]
    public void WatchdogStageLoggerSuppressesFlipFlopDuringFrozenBusyFramesAndLogsGenuineRecoveryOnce()
    {
        var logged = StuckRecoveryStage.Normal;

        // 1. 首次进入 MicroDeflect -> 记录一次升阶。
        Assert.True(DutyFlowService.TryTransitionLoggedWatchdogStage(logged, StuckRecoveryStage.MicroDeflect, StuckRecoveryStage.MicroDeflect, out logged));
        Assert.Equal(StuckRecoveryStage.MicroDeflect, logged);

        // 2. 玩家占用/外部抢占冻结帧：decisionStage 为 Normal，但 liveWatchdogStage 仍为 MicroDeflect -> 绝不记录伪恢复。
        Assert.False(DutyFlowService.TryTransitionLoggedWatchdogStage(logged, StuckRecoveryStage.Normal, StuckRecoveryStage.MicroDeflect, out logged));
        Assert.Equal(StuckRecoveryStage.MicroDeflect, logged);

        // 3. 恢复推进帧：仍为 MicroDeflect -> 绝不重复刷屏。
        Assert.False(DutyFlowService.TryTransitionLoggedWatchdogStage(logged, StuckRecoveryStage.MicroDeflect, StuckRecoveryStage.MicroDeflect, out logged));

        // 4. 升阶至 NavexReplan 并经历多次冻结帧 -> 仅升阶记录一次，冻结不回弹。
        Assert.True(DutyFlowService.TryTransitionLoggedWatchdogStage(logged, StuckRecoveryStage.NavexReplan, StuckRecoveryStage.NavexReplan, out logged));
        Assert.Equal(StuckRecoveryStage.NavexReplan, logged);
        Assert.False(DutyFlowService.TryTransitionLoggedWatchdogStage(logged, StuckRecoveryStage.Normal, StuckRecoveryStage.NavexReplan, out logged));
        Assert.Equal(StuckRecoveryStage.NavexReplan, logged);

        // 5. 看门狗真正复位/脱离后 liveWatchdogStage 回到 Normal -> 记录一次真实恢复。
        Assert.True(DutyFlowService.TryTransitionLoggedWatchdogStage(logged, StuckRecoveryStage.Normal, StuckRecoveryStage.Normal, out logged));
        Assert.Equal(StuckRecoveryStage.Normal, logged);
    }

    private static CombatFrame MakeBossFrame(Vector3 playerPos, Vector3 bossPos) => new()
    {
        Header = new CombatFrameHeader(1_000L, 837u, 1UL),
        Player = new PlayerSnapshot
        {
            ObjectId = 1UL,
            JobId = JobId.Viper,
            Role = JobRole.MeleeDps,
            Level = 71,
            InCombat = true,
            IsDead = false,
            PositionYalms = playerPos,
            HitboxRadiusYalms = 0.5f,
            CurrentTargetObjectId = 10122UL
        },
        Encounter = new EncounterSnapshot
        {
            TerritoryId = 837u,
            InCombat = true,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
            IsDungeon = true,
            IsPvp = false,
            IsBetweenAreas = false
        },
        CurrentTarget = new CurrentTargetSnapshot(10122UL),
        Entities = new[]
        {
            new EntitySnapshot
            {
                ObjectId = 10122UL,
                DataId = 10122u,
                Category = CombatEntityCategory.Hostile,
                IsHostile = true,
                IsTargetable = true,
                IsDead = false,
                InCombat = true,
                IsBoss = true,
                CurrentHp = 50_000,
                MaxHp = 50_000,
                PositionYalms = bossPos,
                HitboxRadiusYalms = 3.0f
            }
        }
    };

    private sealed class ConfigurableNavStub : IMemApiNavigation
    {
        private ulong _nextId = 1;
        private readonly Dictionary<ulong, Vector3> _plans = [];

        public Func<Vector3, Vector3, bool>? PlanCreateHandler { get; init; }
        public Func<Vector3, Vector3, Vector3?>? NearestPointHandler { get; init; }
        public Func<Vector3, Vector3, bool>? ConnectedHandler { get; init; }

        public bool IsAvailable => true;
        public long SessionEpoch => 1;
        public bool IsGroundReady => true;

        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => true;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => NearestPointHandler?.Invoke(point, halfExtents);
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => ConnectedHandler?.Invoke(from, to) ?? true;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => true;

        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f)
        {
            if (PlanCreateHandler is not null && !PlanCreateHandler(from, to))
                return 0UL;
            var id = _nextId++;
            _plans[id] = to;
            return id;
        }

        public bool PlanCancel(ulong planId) => _plans.Remove(planId);
        public void PlanRelease(ulong planId) => _plans.Remove(planId);

        public NavigationPlanInfo? PlanGetInfo(ulong planId) =>
            _plans.TryGetValue(planId, out var dest)
                ? new NavigationPlanInfo(NavigationPlanState.Ready, 0, 0, 1, 0, dest, [dest])
                : null;
    }

    private sealed class AlwaysFailingNavStub : IMemApiNavigation
    {
        public bool IsAvailable => true;
        public long SessionEpoch => 1;
        public bool IsGroundReady => true;
        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => false;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => null;
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => false;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => false;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) => 0UL;
        public bool PlanCancel(ulong planId) => false;
        public NavigationPlanInfo? PlanGetInfo(ulong planId) => null;
        public void PlanRelease(ulong planId) { }
    }

    private sealed class StubCollision(bool isAvailable, bool losResult) : IMemApiCollision
    {
        public bool IsAvailable => isAvailable;
        public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
        {
            hit = default;
            return false;
        }
        public bool TryProbeFloor(Vector2 worldXZ, float referenceY, out CollisionRaycastHit hit, float probeUpYalms = 1.5f, float maxDropYalms = 4.0f, float minNormalY = 0.7f)
        {
            hit = new CollisionRaycastHit(new Vector3(worldXZ.X, referenceY, worldXZ.Y), Vector3.UnitY, probeUpYalms, 0UL);
            return isAvailable;
        }
        public bool TryProbeHorizontalBarrier(Vector2 fromXZ, Vector2 toXZ, float referenceY, out CollisionRaycastHit hit, float waistHeightYalms = 0.9f)
        {
            hit = default;
            return false;
        }
        public bool HasLineOfSight(Vector3 from, Vector3 to) => losResult;
    }

    private sealed class HeightAwareStubCollision(Func<Vector3, Vector3, bool> losPredicate) : IMemApiCollision
    {
        public float MinObservedFromY { get; private set; } = float.PositiveInfinity;
        public bool IsAvailable => true;
        public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
        {
            hit = default;
            return false;
        }
        public bool TryProbeFloor(Vector2 worldXZ, float referenceY, out CollisionRaycastHit hit, float probeUpYalms = 1.5f, float maxDropYalms = 4.0f, float minNormalY = 0.7f)
        {
            hit = new CollisionRaycastHit(new Vector3(worldXZ.X, referenceY, worldXZ.Y), Vector3.UnitY, probeUpYalms, 0UL);
            return true;
        }
        public bool TryProbeHorizontalBarrier(Vector2 fromXZ, Vector2 toXZ, float referenceY, out CollisionRaycastHit hit, float waistHeightYalms = 0.9f)
        {
            hit = default;
            return false;
        }
        public bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            if (from.Y < MinObservedFromY)
                MinObservedFromY = from.Y;
            return losPredicate(from, to);
        }
    }
}
