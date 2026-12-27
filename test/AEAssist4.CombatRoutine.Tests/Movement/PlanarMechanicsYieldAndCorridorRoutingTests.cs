using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Movement;

/// <summary>
/// Wave 2 移动层瘦身与双脑消解回归测试：
/// 覆盖平面首领场地机制避险礼让、3D 走廊/LoS/高低差 Navex 寻路保留、
/// 走廊切入首领场地零震荡交接、以及关闭 DutyFlow 时纯机制避险与超距小怪追击零干扰。
/// </summary>
public sealed class PlanarMechanicsYieldAndCorridorRoutingTests
{
    private const uint TerritoryId = 1314u;
    private const ulong PlayerId = 1UL;
    private const ulong BossId = 8001UL;
    private const ulong TrashMobId = 8002UL;
    private const ulong NpcTankId = 10UL;

    private static readonly CombatPositioningDutyContext BossArenaDutyContext = new(
        IsDutyFlowEnabled: true,
        IsActive: true,
        IsNonBossCombatHold: false,
        IsBossArena: true,
        IsInsideBossArena: true,
        AnchorPosition: Vector3.Zero,
        LeashRadiusYalms: 20f);

    private static readonly CombatPositioningDutyContext CorridorTrashDutyContext = new(
        IsDutyFlowEnabled: true,
        IsActive: true,
        IsNonBossCombatHold: true,
        IsBossArena: false,
        IsInsideBossArena: false,
        AnchorPosition: new Vector3(20f, 0f, 0f),
        LeashRadiusYalms: 30f);

    [Fact]
    public void ShouldYieldToPlanarMechanicsTruthTableCoversAllBoundaries()
    {
        var mechOff = CombatPositioningMechanicsContext.None;
        var mechBossIdle = new CombatPositioningMechanicsContext(
            IsControlMovementEnabled: true,
            IsMicroActivelyDriving: false,
            IsBossEngaged: true,
            HasActiveBoundedArena: true,
            HasActivePlanarGoal: true);
        var mechBossDriving = mechBossIdle with { IsMicroActivelyDriving = true };
        var mechCorridorIdle = new CombatPositioningMechanicsContext(
            IsControlMovementEnabled: true,
            IsMicroActivelyDriving: false,
            IsBossEngaged: false,
            HasActiveBoundedArena: false,
            HasActivePlanarGoal: true);
        var mechCorridorDriving = mechCorridorIdle with { IsMicroActivelyDriving = true };

        // 1. 机制避险未启用移动控制：任何场景均不礼让，保留纯 DutyFlow 站位兜底。
        Assert.False(CombatPositioningController.ShouldYieldToPlanarMechanics(in BossArenaDutyContext, in mechOff, losClear: true, hasElevationObstacle: false));
        Assert.False(CombatPositioningController.ShouldYieldToPlanarMechanics(in CorridorTrashDutyContext, in mechOff, losClear: true, hasElevationObstacle: false));

        // 2. 首领平面场地 + 视野通畅 + 无高低差：无论机制当帧是否在动，战斗走位一律礼让。
        Assert.True(CombatPositioningController.ShouldYieldToPlanarMechanics(in BossArenaDutyContext, in mechBossIdle, losClear: true, hasElevationObstacle: false));
        Assert.True(CombatPositioningController.ShouldYieldToPlanarMechanics(in BossArenaDutyContext, in mechBossDriving, losClear: true, hasElevationObstacle: false));

        // 3. 存在 3D 视线阻断或显著高度差：机制空闲时保留 3D Navex 绕障/爬坡，机制主动保命避险帧暂让。
        Assert.False(CombatPositioningController.ShouldYieldToPlanarMechanics(in BossArenaDutyContext, in mechBossIdle, losClear: false, hasElevationObstacle: false));
        Assert.False(CombatPositioningController.ShouldYieldToPlanarMechanics(in BossArenaDutyContext, in mechBossIdle, losClear: true, hasElevationObstacle: true));
        Assert.True(CombatPositioningController.ShouldYieldToPlanarMechanics(in BossArenaDutyContext, in mechBossDriving, losClear: false, hasElevationObstacle: false));
        Assert.True(CombatPositioningController.ShouldYieldToPlanarMechanics(in BossArenaDutyContext, in mechBossDriving, losClear: true, hasElevationObstacle: true));

        // 4. 走廊清怪期：无有界首领场地且机制空闲时保留 3D 走廊接近，机制主动避险时立即礼让；
        //    若玩家实际已身处有界首领场地内，即使节点仍标为非首领持战也礼让平面机制。
        Assert.False(CombatPositioningController.ShouldYieldToPlanarMechanics(in CorridorTrashDutyContext, in mechCorridorIdle, losClear: true, hasElevationObstacle: false));
        Assert.True(CombatPositioningController.ShouldYieldToPlanarMechanics(in CorridorTrashDutyContext, in mechCorridorDriving, losClear: true, hasElevationObstacle: false));
        Assert.True(CombatPositioningController.ShouldYieldToPlanarMechanics(in CorridorTrashDutyContext, in mechBossIdle, losClear: true, hasElevationObstacle: false));
    }

    [Fact]
    public void BossArenaWithActivePlanarMechanicsAndClearLosYieldsWithoutSplitBrainOscillation()
    {
        var controller = new CombatPositioningController();
        var mechBoss = new CombatPositioningMechanicsContext(
            IsControlMovementEnabled: true,
            IsMicroActivelyDriving: false,
            IsBossEngaged: true,
            HasActiveBoundedArena: true,
            HasActivePlanarGoal: true);

        // 近战位于首领平面场地内、距首领 7y（超出传统近战 2.8y 攻击圈），视野通畅且同高度：
        // 机制避险启用控制移动时，CombatPositioningController 必须彻底礼让，绝不重复提交平地攻击环或抢锁。
        var frame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: new Vector3(0f, 0f, 7f),
            inCombat: true,
            currentTargetId: BossId,
            entities: [MakeHostile(BossId, Vector3.Zero, inCombat: true, isBoss: true)]);

        var req = controller.Evaluate(
            in frame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => true,
            nowSec: 1.0f,
            mechanicsContext: in mechBoss);

        Assert.False(req.IsActive);
        Assert.False(req.SuppressMacroFallback);
        Assert.Equal("YieldToPlanarMechanics", controller.LastDiagnostics.SkipReason);

        // 单帧网格接缝视线抖动不得打断首领房平面礼让。
        for (var i = 1; i <= 60; i++)
        {
            var t = 1.0f + (i * 0.016f);
            var rawLos = (i % 2) == 0;
            var flickerReq = controller.Evaluate(
                in frame,
                in BossArenaDutyContext,
                CombatPositioningRangeFeedback.None,
                default,
                hasLineOfSight: (_, _) => rawLos,
                nowSec: t,
                mechanicsContext: in mechBoss);

            Assert.False(flickerReq.IsActive);
            Assert.False(flickerReq.SuppressMacroFallback);
            Assert.Equal("YieldToPlanarMechanics", controller.LastDiagnostics.SkipReason);
        }

        // 浮空/外墙首领（Y=+3.5 且坐标不在地面可行走网格，下方地面与玩家同层）：
        // 不得误判为需 3D 爬坡的高低差障碍，仍应礼让平面机制避险。
        var floatingBossFrame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: new Vector3(0f, 0f, 6f),
            inCombat: true,
            currentTargetId: BossId,
            entities: [MakeHostile(BossId, new Vector3(0f, 3.5f, -18f), inCombat: true, isBoss: true)]);

        var floatingReq = controller.Evaluate(
            in floatingBossFrame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => true,
            nowSec: 3.0f,
            isPointWalkable: static p => p.Y < 1.0f,
            nearestWalkablePoint: static p => new Vector3(p.X, 0f, MathF.Max(p.Z, -15f)),
            mechanicsContext: in mechBoss);

        Assert.False(floatingReq.IsActive);
        Assert.False(floatingReq.SuppressMacroFallback);
        Assert.Equal("YieldToPlanarMechanics", controller.LastDiagnostics.SkipReason);
    }

    [Fact]
    public void BossArenaWithMechanicsControlMovementDisabledPreservesDutyFlowCombatPositioning()
    {
        var controller = new CombatPositioningController();
        var frame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: new Vector3(0f, 0f, 7f),
            inCombat: true,
            currentTargetId: BossId,
            entities: [MakeHostile(BossId, Vector3.Zero, inCombat: true, isBoss: true)]);

        // 机制避险关闭移动控制（纯 DutyFlow 模式）：首领房内仍保持原有战斗走位接敌能力。
        var req = controller.Evaluate(
            in frame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => true,
            nowSec: 1.0f,
            mechanicsContext: CombatPositioningMechanicsContext.None);

        Assert.True(req.IsActive);
        Assert.Equal("melee_engage", req.Reason);
        Assert.True(req.SuppressMacroFallback);
    }

    [Fact]
    public void CorridorLosBlockedAndElevationObstacleTrigger3DNavexAndYieldCleanlyOnClearance()
    {
        var mechCorridorIdle = new CombatPositioningMechanicsContext(
            IsControlMovementEnabled: true,
            IsMicroActivelyDriving: false,
            IsBossEngaged: false,
            HasActiveBoundedArena: false,
            HasActivePlanarGoal: true);
        var mechCorridorDriving = mechCorridorIdle with { IsMicroActivelyDriving = true };

        // 场景 A：走廊拐角视线被墙体阻断，机制空闲时由 CombatPositioningController 主导 3D Navex 绕障。
        var corridorCtrl = new CombatPositioningController();
        var playerPos = Vector3.Zero;
        var mobPos = new Vector3(32f, 0f, 0f);
        static bool CorridorWalkable(Vector3 p) => !(p.X is >= 10f and <= 22f && p.Z is >= -5f and <= 5f);
        static bool CorridorLos(Vector3 a, Vector3 b) => !(MathF.Min(a.X, b.X) < 10f && MathF.Max(a.X, b.X) > 22f && a.Z < 8f && b.Z < 8f);

        var blockedFrame = MakeFrame(
            JobRole.MagicDps,
            JobId.BlackMage,
            playerPos: playerPos,
            inCombat: true,
            currentTargetId: TrashMobId,
            party: [MakePartyTank(NpcTankId, new Vector3(30f, 0f, 2f))],
            entities: [MakeHostile(TrashMobId, mobPos, inCombat: true, targetId: NpcTankId)]);

        var reqNav = corridorCtrl.Evaluate(
            in blockedFrame,
            in CorridorTrashDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: CorridorLos,
            nowSec: 1.0f,
            isPointWalkable: CorridorWalkable,
            isConnected: static (a, b) => CorridorWalkable(a) && CorridorWalkable(b),
            mechanicsContext: in mechCorridorIdle);

        Assert.True(reqNav.IsActive);
        Assert.True(reqNav.PreferNavex);
        Assert.Equal("los_blocked", reqNav.Reason);
        Assert.True(CorridorWalkable(reqNav.Destination3D));

        // 绕行途中脚下刷 AoE（机制主动避险）：同帧立即礼让，绝不与避险抢权。
        var reqYieldDuringAoe = corridorCtrl.Evaluate(
            in blockedFrame,
            in CorridorTrashDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: CorridorLos,
            nowSec: 1.1f,
            isPointWalkable: CorridorWalkable,
            isConnected: static (a, b) => CorridorWalkable(a) && CorridorWalkable(b),
            mechanicsContext: in mechCorridorDriving);

        Assert.False(reqYieldDuringAoe.IsActive);
        Assert.Equal("YieldToPlanarMechanics", corridorCtrl.LastDiagnostics.SkipReason);

        // 避险结束后恢复 3D Navex 绕柱接近。
        var reqResumed = corridorCtrl.Evaluate(
            in blockedFrame,
            in CorridorTrashDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: CorridorLos,
            nowSec: 1.8f,
            isPointWalkable: CorridorWalkable,
            isConnected: static (a, b) => CorridorWalkable(a) && CorridorWalkable(b),
            mechanicsContext: in mechCorridorIdle);

        Assert.True(reqResumed.IsActive);
        Assert.True(reqResumed.PreferNavex);
        Assert.Equal("los_blocked", reqResumed.Reason);

        // 场景 B：首领房存在多层高差平台（目标在可站立上层 +3.5y，玩家在下层 0y 且超距）：
        // 触发 3D Navex 爬坡；爬到中段 |ΔY|=1.8y（滞回带 1.5..2.0y）保持不抖动；上平台 |ΔY|<=1.5y 后平滑礼让平面机制。
        var mechBossIdle = new CombatPositioningMechanicsContext(
            IsControlMovementEnabled: true,
            IsMicroActivelyDriving: false,
            IsBossEngaged: true,
            HasActiveBoundedArena: true,
            HasActivePlanarGoal: true);
        var elevCtrl = new CombatPositioningController();
        var upperBossPos = new Vector3(12f, 3.5f, 0f);

        var lowerFrame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: Vector3.Zero,
            inCombat: true,
            currentTargetId: BossId,
            entities: [MakeHostile(BossId, upperBossPos, inCombat: true, isBoss: true)]);

        var reqClimb = elevCtrl.Evaluate(
            in lowerFrame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => true,
            nowSec: 2.0f,
            isPointWalkable: static _ => true,
            mechanicsContext: in mechBossIdle);

        Assert.True(reqClimb.IsActive);
        Assert.True(reqClimb.PreferNavex);

        // 坡道中段 |ΔY| = 1.8y（高于退出滞回阈值 1.5y）：稳定维持 3D Navex，无高低差边界震荡。
        var midRampFrame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: new Vector3(4f, 1.7f, 0f),
            inCombat: true,
            currentTargetId: BossId,
            entities: [MakeHostile(BossId, upperBossPos, inCombat: true, isBoss: true)]);

        var reqMidRamp = elevCtrl.Evaluate(
            in midRampFrame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => true,
            nowSec: 2.5f,
            isPointWalkable: static _ => true,
            mechanicsContext: in mechBossIdle);

        Assert.True(reqMidRamp.IsActive);
        Assert.True(reqMidRamp.PreferNavex);

        // 登上平台 |ΔY| = 1.2y <= 1.5y：立即平滑礼让给平面机制避险，且不持 CombatPositioningHold 锁。
        var upperFloorFrame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: new Vector3(7f, 2.3f, 0f),
            inCombat: true,
            currentTargetId: BossId,
            entities: [MakeHostile(BossId, upperBossPos, inCombat: true, isBoss: true)]);

        var reqYieldOnPlane = elevCtrl.Evaluate(
            in upperFloorFrame,
            in BossArenaDutyContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => true,
            nowSec: 3.0f,
            isPointWalkable: static _ => true,
            mechanicsContext: in mechBossIdle);

        Assert.False(reqYieldOnPlane.IsActive);
        Assert.False(reqYieldOnPlane.SuppressMacroFallback);
        Assert.Equal("YieldToPlanarMechanics", elevCtrl.LastDiagnostics.SkipReason);
    }

    [Fact]
    public void CorridorToBossArenaTransitionHandsOffToPlanarMechanicsWithoutOwnershipOscillation()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            PositionYalms = Vector3.Zero
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var macroCtrl = new MacroNavexController(navigation);
        var combatNavCtrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroCtrl, combatNavCtrl);
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(navigation, patch);
        var duty = new MockMemApiDuty(world);
        var microSource = new StubMicroSource();
        var macroSource = new StubMacroSource();
        var dutyCtxSource = new StubDutyContextSource { CurrentDutyContext = CorridorTrashDutyContext };
        var positioning = new CombatPositioningController();

        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            microSource,
            macroSource,
            duty,
            macroCtrl,
            host.ObjectTable,
            world.Clock,
            combatPositioning: positioning,
            dutyContextSource: dutyCtxSource,
            navigation: navigation);

        // 阶段 1：走廊远距小怪拉怪（24y 外）→ CombatPositioning 主导 3D Navex 接近。
        var corridorFrame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: Vector3.Zero,
            inCombat: true,
            currentTargetId: TrashMobId,
            entities: [MakeHostile(TrashMobId, new Vector3(24f, 0f, 0f), inCombat: true)]);
        positioning.OnCombatFrame(in corridorFrame, isCombatPaused: false, isCombatStopped: false);

        for (var i = 0; i < 10; i++)
        {
            world.Advance(50);
            service.OnFrameworkUpdate();
        }

        Assert.Equal(MovementOwner.CombatPositioning, service.CurrentOwner);
        Assert.Equal(MovementLockReason.CombatPositioningNavex, service.LastLockReason);
        Assert.True(positioning.LatestCombatPositioningRequest.IsActive);
        Assert.True(positioning.LatestCombatPositioningRequest.PreferNavex);
        Assert.Equal(MacroNavigationStatus.Moving, combatNavCtrl.Status);

        // 阶段 2：跨入首领平面场地（IsBossArena=true, IsInsideBossArena=true），
        // 机制避险交替发出平面走位与到达空闲态，验证控制权无缝交接且零次被 CombatPositioning 抢回。
        var bossArenaPlayerPos = new Vector3(0f, 0f, 8f);
        world.SetPlayer(world.Player with { PositionYalms = bossArenaPlayerPos });
        dutyCtxSource.CurrentDutyContext = BossArenaDutyContext;
        var bossFrame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: bossArenaPlayerPos,
            inCombat: true,
            currentTargetId: BossId,
            entities: [MakeHostile(BossId, Vector3.Zero, inCombat: true, isBoss: true)]);
        positioning.OnCombatFrame(in bossFrame, isCombatPaused: false, isCombatStopped: false);

        var navPlansBeforeBoss = navigation.PlanCreateCount;
        var combatPositioningTakeoversInBossArena = 0;

        for (var frameIdx = 0; frameIdx < 30; frameIdx++)
        {
            world.Advance(100);
            var microActiveWindow = (frameIdx % 10) < 4;
            microSource.LatestMicroRequest = microActiveWindow
                ? new MicroMovementRequest(IsActive: true, HasActiveHazard: false, TargetPoint3D: new Vector3(0f, 0f, 2.5f))
                : MicroMovementRequest.None;

            service.OnFrameworkUpdate();

            if (service.CurrentOwner == MovementOwner.CombatPositioning)
                combatPositioningTakeoversInBossArena++;
            Assert.False(positioning.LatestCombatPositioningRequest.IsActive);
            Assert.Equal("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
        }

        Assert.Equal(0, combatPositioningTakeoversInBossArena);
        Assert.Null(combatNavCtrl.CurrentDestination);
        Assert.Equal(0, navigation.ActivePlanCount);
        Assert.Equal(navPlansBeforeBoss, navigation.PlanCreateCount);
    }

    [Fact]
    public void DutyFlowDisabledLetsPlanarMechanicsDriveFlatArenaPursuitAndAddSwitchWithZeroInterference()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            PositionYalms = Vector3.Zero
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var macroCtrl = new MacroNavexController(navigation);
        var combatNavCtrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroCtrl, combatNavCtrl);
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(navigation, patch);
        var duty = new MockMemApiDuty(world);
        var microSource = new StubMicroSource();
        var macroSource = new StubMacroSource
        {
            // 即使残留宏观请求与战斗锚点，关闭 DutyFlow 后也不得干扰机制避险。
            LatestMacroRequest = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(-40f, 0f, 0f))
        };
        var dutyCtxSource = new StubDutyContextSource { CurrentDutyContext = CorridorTrashDutyContext };
        var positioning = new CombatPositioningController();

        var frameWithFarAdd = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: Vector3.Zero,
            inCombat: true,
            currentTargetId: TrashMobId,
            entities: [MakeHostile(TrashMobId, new Vector3(14f, 0f, 0f), inCombat: true)]);
        positioning.OnCombatFrame(in frameWithFarAdd, isCombatPaused: false, isCombatStopped: false);

        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            microSource,
            macroSource,
            duty,
            macroCtrl,
            host.ObjectTable,
            world.Clock,
            combatPositioning: positioning,
            dutyContextSource: dutyCtxSource,
            navigation: navigation);

        // 1. 转火超距小怪（无 AoE 危险，纯平地近战追击，由机制避险 CombatObjectiveBuilder 驱动）：
        //    首帧零延迟切入 MicroSolver，零 Navex 算路、零 CombatPositioning/MacroNavex 干扰。
        var addStandPoint = new Vector3(12f, 0f, 0f);
        microSource.LatestMicroRequest = new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: false,
            TargetPoint3D: addStandPoint);

        world.Advance(50);
        service.OnFrameworkUpdate();

        Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
        Assert.True(movement.IsOverrideActive);
        Assert.Equal(addStandPoint, movement.DesiredDestination);
        Assert.False(positioning.LatestCombatPositioningRequest.IsActive);
        Assert.Equal(0, navigation.PlanCreateCount);

        // 2. 抵达小怪攻击环并清空 Micro 请求后平稳停步，绝不回落给 MacroNavex 或 CombatPositioning。
        world.SetPlayer(world.Player with { PositionYalms = addStandPoint });
        microSource.LatestMicroRequest = MicroMovementRequest.None;
        for (var i = 0; i < 8; i++)
        {
            world.Advance(100);
            service.OnFrameworkUpdate();
            Assert.NotEqual(MovementOwner.CombatPositioning, service.CurrentOwner);
            Assert.NotEqual(MovementOwner.MacroNavex, service.CurrentOwner);
            Assert.False(movement.IsOverrideActive);
        }
        Assert.Equal(MovementOwner.None, service.CurrentOwner);

        // 3. 二次转火另一侧远距小怪：同帧响应新落点。
        var secondAddStandPoint = new Vector3(-8f, 0f, 9f);
        microSource.LatestMicroRequest = new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: false,
            TargetPoint3D: secondAddStandPoint);
        world.Advance(50);
        service.OnFrameworkUpdate();

        Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
        Assert.True(movement.IsOverrideActive);
        Assert.Equal(secondAddStandPoint, movement.DesiredDestination);
        Assert.Equal(0, navigation.PlanCreateCount);
    }

    [Fact]
    public void MidFightDutyFlowToggleOffReleasesCombatPositioningWithoutDisturbingMicroSolver()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            PositionYalms = Vector3.Zero
        });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var macroCtrl = new MacroNavexController(navigation);
        var combatNavCtrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroCtrl, combatNavCtrl);
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(navigation, patch);
        var duty = new MockMemApiDuty(world);
        var microSource = new StubMicroSource();
        var macroSource = new StubMacroSource();
        var dutyCtxSource = new StubDutyContextSource { CurrentDutyContext = CorridorTrashDutyContext };
        var positioning = new CombatPositioningController();

        var frame = MakeFrame(
            JobRole.MeleeDps,
            JobId.Samurai,
            playerPos: Vector3.Zero,
            inCombat: true,
            currentTargetId: TrashMobId,
            entities: [MakeHostile(TrashMobId, new Vector3(22f, 0f, 0f), inCombat: true)]);
        positioning.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        using var service = new MovementService(
            config,
            arbiter,
            sampler,
            microSource,
            macroSource,
            duty,
            macroCtrl,
            host.ObjectTable,
            world.Clock,
            combatPositioning: positioning,
            dutyContextSource: dutyCtxSource,
            navigation: navigation);

        // 先由 CombatPositioning 持有 3D Navex 移动。
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.CombatPositioning, service.CurrentOwner);
        Assert.True(movement.IsOverrideActive);

        // 战中动态关闭 DutyFlow：同帧释放 CombatPositioning 与其 Navex 计划，并立刻放行 MicroSolver。
        config.DutyFlow.Enabled = false;
        var dodgeDest = new Vector3(0f, 0f, 6f);
        microSource.LatestMicroRequest = new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: true,
            TargetPoint3D: dodgeDest);

        world.Advance(50);
        service.OnFrameworkUpdate();

        Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
        Assert.True(movement.IsOverrideActive);
        Assert.Equal(dodgeDest, movement.DesiredDestination);
        Assert.Null(combatNavCtrl.CurrentDestination);
        Assert.False(positioning.LatestCombatPositioningRequest.IsActive);
    }

    [Fact]
    public void WiredMechanicsCoordinatorInBoundedBossArenaSuppressesCombatPositioningAndSkipsCorridorProbing()
    {
        const uint haukkeTerritoryId = 1040u;
        const uint circleAoeActionId = 34567u;
        var dutiesDir = FindDutiesDirectory();
        var scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-move-slim-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var world = new SimulatedCombatWorld();
            var playerPos = new Vector3(0f, 0f, 7f);
            world.SetPlayer(world.Player with
            {
                Job = JobId.Samurai,
                Role = JobRole.MeleeDps,
                PositionYalms = playerPos
            });
            using var host = new MockDalamudHost(world);

            var config = new Configuration();
            config.DutyFlow.Enabled = true;
            config.DutyFlow.EnableNonBossCombatMovement = true;
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.CustomDutiesDirectory = dutiesDir;

            var movement = new MockMemApiMovement(world);
            var navigation = new MockMemApiNavigation(world);
            var mockData = new MockMemApiData();
            mockData.SetActionGeometry(
                circleAoeActionId,
                new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));
            var macroCtrl = new MacroNavexController(navigation);
            var combatNavCtrl = new MacroNavexController(navigation);
            var arbiter = new MovementArbiter(movement, navigation, macroCtrl, combatNavCtrl);
            var patch = new RollingWalkablePatch();
            var sampler = new RollingPatchSampler(navigation, patch);
            var duty = new MockMemApiDuty(world);
            var clock = new ZeroComputeClock();
            using var encounterHost = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: scriptCacheDir);
            encounterHost.PrewarmTerritoryForReplay(haukkeTerritoryId, TimeSpan.FromSeconds(30));
            using var solveDispatcher = new MechanicsSolveDispatcher(config, clock);
            using var mechanics = new MechanicsCoordinator(
                config,
                encounterHost,
                new AutoHazardSensor(mockData),
                solveDispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());

            var positioning = new CombatPositioningController();
            var macroSource = new StubMacroSource();
            var dutyCtxSource = new StubDutyContextSource { CurrentDutyContext = BossArenaDutyContext };

            using var service = new MovementService(
                config,
                arbiter,
                sampler,
                mechanics,
                macroSource,
                duty,
                macroCtrl,
                host.ObjectTable,
                world.Clock,
                combatPositioning: positioning,
                dutyContextSource: dutyCtxSource,
                mechanicsCoordinator: mechanics,
                navigation: navigation);

            // 1. 真实接入 MechanicsCoordinator：在有界首领场地（1040 Manor Claviger, R=20）内接战，近战距首领 7y。
            //    CombatPositioning 必须主动礼让平面机制，且跳过多余的走廊 Navex 采样探测。
            var bossFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, haukkeTerritoryId, 1UL),
                Encounter = new EncounterSnapshot
                {
                    TerritoryId = haukkeTerritoryId,
                    InCombat = true,
                    InBossBattle = true,
                    DutyState = DutyState.InProgress,
                    IsDutyStarted = true,
                    IsDungeon = true,
                    IsPvp = false
                },
                Player = new PlayerSnapshot
                {
                    ObjectId = PlayerId,
                    JobId = JobId.Samurai,
                    Role = JobRole.MeleeDps,
                    PositionYalms = playerPos,
                    HitboxRadiusYalms = 0.5f,
                    InCombat = true,
                    IsDead = false,
                    CurrentTargetObjectId = BossId
                },
                CurrentTarget = new CurrentTargetSnapshot(BossId),
                Entities = new[] { MakeHostile(BossId, Vector3.Zero, inCombat: true, isBoss: true) },
                ActionStates = Array.Empty<ActionStateSnapshot>()
            };

            var spatialQueriesBefore = navigation.SpatialQueryCount;
            mechanics.OnCombatFrame(in bossFrame, isCombatPaused: false, isCombatStopped: false);
            positioning.OnCombatFrame(in bossFrame, isCombatPaused: false, isCombatStopped: false);
            world.Advance(50);
            service.OnFrameworkUpdate();

            Assert.True(mechanics.IsBossEngaged);
            Assert.True(mechanics.LastArenaGateAllows);
            Assert.False(mechanics.LastArenaBounds.IsUnbounded);
            Assert.False(positioning.LatestCombatPositioningRequest.IsActive);
            Assert.Equal("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
            Assert.NotEqual(MovementOwner.CombatPositioning, service.CurrentOwner);
            // 仅允许 CombatPositioning 单次 LOS 查询，绝不触发 RollingPatchSampler 6-8 次/帧的走廊探测。
            Assert.True(navigation.SpatialQueryCount - spatialQueriesBefore <= 1,
                $"Bounded boss arena should skip corridor RollingPatchSampler probing, delta queries={navigation.SpatialQueryCount - spatialQueriesBefore}");

            // 2. 脚下刷出敌人圆形 AoE：MicroSolver 平稳接管避险，随后 AoE 结束也不触发 CombatPositioning 回抢。
            var aoeFrame = bossFrame with
            {
                Header = new CombatFrameHeader(1_100L, haukkeTerritoryId, 1UL),
                Entities = new[]
                {
                    MakeHostile(BossId, Vector3.Zero, inCombat: true, isBoss: true),
                    MakeHostile(8009UL, playerPos, inCombat: true, isBoss: false) with
                    {
                        IsCasting = true,
                        CastActionId = circleAoeActionId,
                        CastRemainingMs = 2_000
                    }
                }
            };
            mechanics.OnCombatFrame(in aoeFrame, isCombatPaused: false, isCombatStopped: false);
            positioning.OnCombatFrame(in aoeFrame, isCombatPaused: false, isCombatStopped: false);
            world.Advance(100);
            service.OnFrameworkUpdate();

            Assert.True(mechanics.LatestMicroRequest.IsActive);
            Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
            Assert.True(movement.IsOverrideActive);
            Assert.Equal("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);

            // AoE 消散后再推进 1 秒（越过 0.5s MicroHoldClear）：仍绝不被 CombatPositioning 抢占。
            for (var i = 0; i < 10; i++)
            {
                var clearedFrame = bossFrame with { Header = new CombatFrameHeader(1_200L + (i * 100L), haukkeTerritoryId, 1UL) };
                mechanics.OnCombatFrame(in clearedFrame, isCombatPaused: false, isCombatStopped: false);
                positioning.OnCombatFrame(in clearedFrame, isCombatPaused: false, isCombatStopped: false);
                world.Advance(100);
                service.OnFrameworkUpdate();
                Assert.NotEqual(MovementOwner.CombatPositioning, service.CurrentOwner);
                Assert.Equal("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(scriptCacheDir))
                    Directory.Delete(scriptCacheDir, recursive: true);
            }
            catch
            {
                // 忽略临时脚本缓存目录清理时的延迟释放。
            }
        }
    }

    private static CombatFrame MakeFrame(
        JobRole role,
        JobId jobId,
        Vector3 playerPos,
        bool inCombat,
        ulong currentTargetId,
        PartyMemberSnapshot[]? party = null,
        EntitySnapshot[]? entities = null) => new()
        {
            Header = new CombatFrameHeader(1_000L, TerritoryId, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = TerritoryId,
                InCombat = inCombat,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true,
                IsDungeon = true,
                IsPvp = false
            },
            Player = new PlayerSnapshot
            {
                ObjectId = PlayerId,
                JobId = jobId,
                Role = role,
                PositionYalms = playerPos,
                HitboxRadiusYalms = 0.5f,
                InCombat = inCombat,
                IsDead = false,
                CurrentTargetObjectId = currentTargetId == 0UL ? null : currentTargetId
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId == 0UL ? null : currentTargetId),
            Party = party ?? [],
            Entities = entities ?? [],
            ActionStates = Array.Empty<ActionStateSnapshot>()
        };

    private static PartyMemberSnapshot MakePartyTank(ulong id, Vector3 pos) => new(
        Slot: 2,
        ObjectId: id,
        JobId: JobId.Paladin,
        Level: 100,
        CurrentHp: 100_000,
        MaxHp: 100_000,
        CurrentMp: 10_000,
        MaxMp: 10_000,
        IsDead: false)
    {
        Role = JobRole.Tank,
        PositionYalms = pos,
        HitboxRadiusYalms = 0.5f,
        IsTargetable = true,
        IsNpcBuddy = true
    };

    private static EntitySnapshot MakeHostile(
        ulong id,
        Vector3 pos,
        bool inCombat = true,
        ulong targetId = PlayerId,
        bool isBoss = false) => new()
        {
            ObjectId = id,
            DataId = (uint)(10000 + id),
            Category = CombatEntityCategory.Hostile,
            PositionYalms = pos,
            HitboxRadiusYalms = 0.5f,
            IsHostile = true,
            IsDead = false,
            IsTargetable = true,
            InCombat = inCombat,
            CurrentHp = 50_000,
            MaxHp = 50_000,
            CurrentTargetObjectId = targetId == 0UL ? null : targetId,
            IsBoss = isBoss
        };

    private static string FindDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "packs", "_official", "duties");
    }

    private sealed class ZeroComputeClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class StubMicroSource : IMicroMovementSource
    {
        public MicroMovementRequest LatestMicroRequest { get; set; } = MicroMovementRequest.None;
    }

    private sealed class StubMacroSource : IMacroMovementSource
    {
        public MacroMovementRequest LatestMacroRequest { get; set; } = MacroMovementRequest.None;
    }

    private sealed class StubDutyContextSource : ICombatPositioningDutyContextSource
    {
        public CombatPositioningDutyContext CurrentDutyContext { get; set; } = CombatPositioningDutyContext.None;
    }
}
