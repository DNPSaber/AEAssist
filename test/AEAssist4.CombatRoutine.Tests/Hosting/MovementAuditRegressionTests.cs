using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 统一运动仲裁、Navex 寻路控制器、战斗站位控制与底层 MemApi 审计缺陷（A-01~A-18、D-P0-3、D-P1-5、I-4）的回归测试套件。
/// </summary>
public sealed class MovementAuditRegressionTests
{
    private static readonly CombatPositioningDutyContext DefaultCombatHoldContext = new(
        IsDutyFlowEnabled: true,
        IsActive: true,
        IsNonBossCombatHold: true,
        IsBossArena: false,
        IsInsideBossArena: false,
        AnchorPosition: Vector3.Zero,
        LeashRadiusYalms: 40f);

    [Fact]
    public void MemApiAuraBetweenAreasCoversBetweenAreas51AndSplitsNormalVsSpecialJumping()
    {
        var condition = new MutableConditionStub();
        var auras = new MemApiAura(condition);

        // D-P0-3: BetweenAreas 与 BetweenAreas51 均须判为跨区读图。
        Assert.False(auras.IsBetweenAreas());
        condition.SetFlag(ConditionFlag.BetweenAreas, true);
        Assert.True(auras.IsBetweenAreas());
        condition.Clear();

        condition.SetFlag(ConditionFlag.BetweenAreas51, true);
        Assert.True(auras.IsBetweenAreas());
        condition.SetFlag(ConditionFlag.BetweenAreas51, false);

        // A-02: 四态完全可区分：普通跳跃置 IsNormalJumping（不触发 HasSpecialJumping），跳板 Jumping61 置 IsSpecialJumping（HasSpecialJumping==true），两者并存时同样触发 HasSpecialJumping。
        condition.SetFlag(ConditionFlag.Jumping, true);
        var normalJumpFlags = auras.ReadLocomotionFlags();
        Assert.True(normalJumpFlags.HasFlag(PlayerLocomotionFlags.IsNormalJumping));
        Assert.True(normalJumpFlags.HasFlag(PlayerLocomotionFlags.IsJumping));
        Assert.False(normalJumpFlags.HasSpecialJumping());
        Assert.True(normalJumpFlags.IsAnyJumping());

        condition.SetFlag(ConditionFlag.Jumping61, true);
        var bothJumpFlags = auras.ReadLocomotionFlags();
        Assert.True(bothJumpFlags.HasFlag(PlayerLocomotionFlags.IsNormalJumping));
        Assert.True(bothJumpFlags.HasSpecialJumping());
        Assert.True(bothJumpFlags.IsAnyJumping());
        condition.Clear();

        condition.SetFlag(ConditionFlag.Jumping61, true);
        var specialJumpFlags = auras.ReadLocomotionFlags();
        Assert.Equal(PlayerLocomotionFlags.IsJumping, specialJumpFlags);
        Assert.True(specialJumpFlags.HasSpecialJumping());
        Assert.False(specialJumpFlags.HasFlag(PlayerLocomotionFlags.IsNormalJumping));
        Assert.True(specialJumpFlags.IsAnyJumping());
    }

    [Fact]
    public void MemApiMovementUnifiesHookManualDeadzoneAndTopDownCameraProjection()
    {
        // A-07: Hook 侧人工输入死区与手柄摇杆死区 (0.18) 保持统一，抑制 (0.01, 0.18] 微漂移风暴。
        Assert.False(MemApiMovement.IsHookManualInputActive(0f, 0f, 0f));
        Assert.False(MemApiMovement.IsHookManualInputActive(0.05f, 0.05f, 0f));
        Assert.False(MemApiMovement.IsHookManualInputActive(0.18f, 0f, 0f));
        Assert.False(MemApiMovement.IsHookManualInputActive(0.12f, 0.12f, 0.10f));
        Assert.True(MemApiMovement.IsHookManualInputActive(0.20f, 0f, 0f));
        Assert.True(MemApiMovement.IsHookManualInputActive(0f, 1.0f, 0f));
        Assert.True(MemApiMovement.IsHookManualInputActive(0f, 0f, 0.25f));
        Assert.False(MemApiMovement.IsHookManualInputActive(float.NaN, 1f, 0f));

        // A-18: 近 90° 俯视角下，相机前向量水平分量趋零，但右轴 (M11, M31) 保持单位长度，四方向投影仍精确无退化。
        var topDownNorth = Matrix4x4.CreateLookAt(
            cameraPosition: new Vector3(0f, 100f, 0.0001f),
            cameraTarget: Vector3.Zero,
            cameraUpVector: Vector3.UnitY);

        Assert.True(MemApiMovement.TryProjectWorldDirectionToCamera(in topDownNorth, new Vector3(0f, 0f, -1f), out var leftN, out var fwdN));
        Assert.InRange(fwdN, 0.999f, 1.001f);
        Assert.InRange(leftN, -0.001f, 0.001f);

        Assert.True(MemApiMovement.TryProjectWorldDirectionToCamera(in topDownNorth, new Vector3(-1f, 0f, 0f), out var leftW, out var fwdW));
        Assert.InRange(leftW, 0.999f, 1.001f);
        Assert.InRange(fwdW, -0.001f, 0.001f);

        Assert.True(MemApiMovement.TryProjectWorldDirectionToCamera(in topDownNorth, new Vector3(1f, 0f, 0f), out var leftE, out var fwdE));
        Assert.InRange(leftE, -1.001f, -0.999f);
        Assert.InRange(fwdE, -0.001f, 0.001f);
    }

    [Fact]
    public void MemApiNavigationReprobesPeriodicallyWhenPluginChangeSubscriptionFails()
    {
        var loaded = false;
        var navexPlugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_IsLoaded" => loaded,
            "get_InternalName" => "Navex",
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        IReadOnlyCollection<IExposedPlugin> plugins = [navexPlugin];
        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "add_ActivePluginsChanged" => throw new NotSupportedException("offline"),
            "get_InstalledPlugins" => plugins,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        using var nav = new MemApiNavigation(pluginInterface);
        Assert.False(nav.IsAvailable);

        // 模拟后续加载 Navex：超过节流探测间隔后应自动探测到已加载，不永久固化 StateNotLoaded。
        loaded = true;
        var becameAvailable = false;
        for (var i = 0; i < 80; i++)
        {
            if (nav.IsAvailable)
            {
                becameAvailable = true;
                break;
            }
        }
        Assert.True(becameAvailable);
    }

    [Fact]
    public void MemApiWorldInteractionRetainsNearestInteractablesWhenCapacityExceeded()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });

        // 构造 10 个远距离交互体排在前面，把 2.5y 处修理 NPC 排在最后，验证容量=4 时优先保留最近交互体而不被截断。
        var entities = new List<SimEntity>();
        for (var i = 0; i < 10; i++)
        {
            entities.Add(new SimEntity(
                default(EntitySnapshot) with
                {
                    ObjectId = (ulong)(1000 + i),
                    DataId = (uint)(20000 + i),
                    Category = CombatEntityCategory.Friendly,
                    PositionYalms = new Vector3(20f + (i * 2f), 0f, 0f),
                    IsTargetable = true
                },
                $"FarObject{i}")
            {
                ObjectKind = SimObjectKind.EventObj,
                IsInteractable = true
            });
        }

        const ulong nearRepairNpcId = 9999UL;
        entities.Add(new SimEntity(
            default(EntitySnapshot) with
            {
                ObjectId = nearRepairNpcId,
                DataId = 1001234u,
                Category = CombatEntityCategory.Friendly,
                PositionYalms = new Vector3(2.5f, 0f, 0f),
                IsTargetable = true
            },
            "RepairNpc")
        {
            ObjectKind = SimObjectKind.EventNpc,
            IsInteractable = true
        });
        world.SetEntities(entities.ToArray());

        using var host = new MockDalamudHost(world);
        var prod = new MemApiWorldInteraction(host.ObjectTable, host.Condition);
        Span<WorldInteractableSnapshot> buf = new WorldInteractableSnapshot[4];

        var count = prod.CopyInteractables(buf, maxDistanceYalms: 60f);
        Assert.Equal(4, count);
        Assert.Contains(buf[..count].ToArray(), item => item.EntityId == nearRepairNpcId);
    }

    [Fact]
    public void MacroNavexThrottlesDynamicRetargetPreservesCachedWaypointsAndUsesCancelAndBackoff()
    {
        var nav = new TrackingAsyncNavStub();
        var ctrl = new MacroNavexController(nav);

        // 1. A-01: Planning 期间目标小幅漂移 (0.6y < 3.0y) 绝不斩杀在途计划。
        var s0 = ctrl.Follow(Vector3.Zero, new Vector3(20f, 0f, 0f), 0.5f, forceReplan: false, nowSec: 0.0f);
        Assert.Equal(MacroNavigationStatus.Planning, s0.Status);
        var firstPlanId = ctrl.ActivePlanId;
        Assert.Equal(1, nav.PlanCreateCount);

        for (var i = 1; i <= 4; i++)
        {
            var drifted = new Vector3(20f + (0.6f * i), 0f, 0f);
            var step = ctrl.Follow(Vector3.Zero, drifted, 0.5f, forceReplan: false, nowSec: 0.05f * i);
            Assert.Equal(MacroNavigationStatus.Planning, step.Status);
            Assert.Equal(firstPlanId, ctrl.ActivePlanId);
        }
        Assert.Equal(1, nav.PlanCreateCount);

        // 目标偏移 >= 3.0y 且满 0.40s 间隔时：先 PlanCancel 再 PlanRelease，重建新计划。
        var sJump = ctrl.Follow(Vector3.Zero, new Vector3(25f, 0f, 0f), 0.5f, forceReplan: false, nowSec: 0.50f);
        Assert.Equal(MacroNavigationStatus.Planning, sJump.Status);
        Assert.Equal(2, nav.PlanCreateCount);
        Assert.Equal(1, nav.PlanCancelCount);
        Assert.Equal(1, nav.PlanReleaseCount);

        // 完成新计划进入 Moving。
        var secondPlanId = ctrl.ActivePlanId;
        nav.CompletePlan(secondPlanId, [new Vector3(0f, 0f, 0f), new Vector3(12f, 0f, 0f), new Vector3(25f, 0f, 0f)]);
        var sMoving = ctrl.Follow(Vector3.Zero, new Vector3(25f, 0f, 0f), 0.5f, forceReplan: false, nowSec: 0.55f);
        Assert.Equal(MacroNavigationStatus.Moving, sMoving.Status);
        Assert.Equal(0UL, ctrl.ActivePlanId);

        // 2. A-01: Moving 态后台改目标重规划若 PlanCreate 返回 0 或异步失败，必须保留旧缓存路点继续前行不急停。
        nav.FailNextPlanCreateWithZero = true;
        var sPreserved = ctrl.Follow(new Vector3(3f, 0f, 0f), new Vector3(26f, 0f, 0f), 0.5f, forceReplan: false, nowSec: 1.0f);
        Assert.Equal(MacroNavigationStatus.Moving, sPreserved.Status);
        Assert.True(sPreserved.NextWaypoint.HasValue);

        // 3. A-08: PlanningTimeoutSec 超时后必须刷新重试退避计时器（下一帧不得 0ms 立刻重算），且先 PlanCancel 再 PlanRelease。
        nav.FailNextPlanCreateWithZero = false;
        ctrl.Stop();
        var cancelBefore = nav.PlanCancelCount;
        var createBefore = nav.PlanCreateCount;
        ctrl.Follow(Vector3.Zero, new Vector3(30f, 0f, 0f), 0.5f, forceReplan: false, nowSec: 10.0f);
        Assert.Equal(createBefore + 1, nav.PlanCreateCount);

        var timedOut = ctrl.Follow(Vector3.Zero, new Vector3(30f, 0f, 0f), 0.5f, forceReplan: false, nowSec: 15.1f);
        Assert.Equal(MacroNavigationStatus.Failed, timedOut.Status);
        Assert.Equal(cancelBefore + 1, nav.PlanCancelCount);

        // 下一帧 (15.15s) 必须在退避期内，不得立即重算。
        ctrl.Follow(Vector3.Zero, new Vector3(30f, 0f, 0f), 0.5f, forceReplan: false, nowSec: 15.15f);
        Assert.Equal(createBefore + 1, nav.PlanCreateCount);
    }

    [Fact]
    public void MacroNavexReportsPartialArrivedWithoutClearingFailuresAndBreaksHeightAndToleranceDeadlocks()
    {
        // 1. A-08: 吸附/回拉短停点到达时必须报 PartialArrived（不报 Arrived、不清零 ConsecutiveFailures）。
        var nav = new TrackingAsyncNavStub();
        var ctrl = new MacroNavexController(nav);
        var farDest = new Vector3(20f, 0f, 0f);
        ctrl.Follow(Vector3.Zero, farDest, 0.5f, forceReplan: false, nowSec: 0f);
        nav.CompletePlan(ctrl.ActivePlanId, [Vector3.Zero, new Vector3(8f, 0f, 0f)]);
        var sMoving = ctrl.Follow(Vector3.Zero, farDest, 0.5f, forceReplan: false, nowSec: 0.1f);
        Assert.Equal(MacroNavigationStatus.Moving, sMoving.Status);

        var sPartial = ctrl.Follow(new Vector3(8f, 0f, 0f), farDest, 0.5f, forceReplan: false, nowSec: 1.0f);
        Assert.Equal(MacroNavigationStatus.PartialArrived, sPartial.Status);
        Assert.True(ctrl.IsArrivedShort);
        Assert.True(ctrl.ConsecutiveFailures > 0);

        // 2. A-04: 中间路点存在 >3y 落差且玩家已在 XZ 容差内时，向前推进一步而非原地死锁；不可达高差报 Failed。
        ctrl.Stop();
        var dropDest = new Vector3(20f, -4f, 0f);
        ctrl.Follow(new Vector3(5f, 0f, 0f), dropDest, 0.5f, forceReplan: false, nowSec: 2.0f);
        nav.CompletePlan(ctrl.ActivePlanId, [new Vector3(5f, -4f, 0f), new Vector3(12f, -4f, 0f), dropDest]);
        var sDrop = ctrl.Follow(new Vector3(5f, 0f, 0f), dropDest, 0.5f, forceReplan: false, nowSec: 2.1f);
        Assert.Equal(MacroNavigationStatus.Moving, sDrop.Status);
        Assert.Equal(new Vector3(12f, -4f, 0f), ctrl.CurrentWaypoint);

        // 3. A-15: stopDistance > 4.0y（如 6.0y）下仲裁器与控制器容差一致不死锁；同目标收窄容差立即跳出 Arrived。
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var mockNav = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, mockNav);
        var wideMacro = new MacroMovementRequest(true, new Vector3(10f, 0f, 0f), StopDistanceYalms: 6.0f);
        var dWide = arbiter.Update(new Vector3(5.5f, 0f, 0f), MicroMovementRequest.None, in wideMacro, nowSec: 3.0f);
        Assert.Equal(MacroNavigationStatus.Arrived, arbiter.MacroNavexController.Status);
        Assert.True(dWide.WithinArrivalDeadband);

        var narrowMacro = wideMacro with { StopDistanceYalms = 1.0f };
        var dNarrow = arbiter.Update(new Vector3(5.5f, 0f, 0f), MicroMovementRequest.None, in narrowMacro, nowSec: 3.05f);
        Assert.Equal(MacroNavigationStatus.Moving, arbiter.MacroNavexController.Status);
        Assert.False(dNarrow.WithinArrivalDeadband);
        Assert.True(dNarrow.LocalMovementActive);
    }

    [Fact]
    public void MacroNavexDisablesLookaheadOnSharpCornerAndLimitsOvershootSkips()
    {
        // A-11: 90° 门框大转角禁用 1.25y 切角前瞻，严格走向拐点。
        var world = new SimulatedCombatWorld();
        var nav = new MockMemApiNavigation(world)
        {
            CustomPathPlanner = (_, _) =>
            [
                new Vector3(0f, 0f, 0f),
                new Vector3(1.0f, 0f, 0f),
                new Vector3(1.0f, 0f, 5.0f)
            ]
        };
        var ctrl = new MacroNavexController(nav);
        // 距拐点 (1,0,0) 为 1.05y：大于中间路点到达容差 0.85y、小于前瞻距离 1.25y；90° 拐角必须禁用前瞻直指 (1,0,0)。
        var step = ctrl.Follow(new Vector3(-0.05f, 0f, 0f), new Vector3(1.0f, 0f, 5.0f), 0.4f, forceReplan: false, nowSec: 0f);
        Assert.Equal(MacroNavigationStatus.Moving, step.Status);
        Assert.Equal(new Vector3(1.0f, 0f, 0f), step.NextWaypoint);

        // 过冲跳点单帧至多推进 1 个路点，不连跳多拐点。
        var denseNav = new MockMemApiNavigation(world)
        {
            CustomPathPlanner = (_, _) =>
            [
                new Vector3(0f, 0f, 0f),
                new Vector3(1.0f, 0f, 0f),
                new Vector3(1.22f, 0f, 0f),
                new Vector3(8.0f, 0f, 0f)
            ]
        };
        var denseCtrl = new MacroNavexController(denseNav);
        denseCtrl.Follow(Vector3.Zero, new Vector3(8f, 0f, 0f), 0.4f, forceReplan: false, nowSec: 0f);
        Assert.Equal(1, denseCtrl.CurrentWaypointIndex);
        // 先横向移至 Z=0.92 (>0.85)，再平行推进至 X=1.25：wp[1](1.0,0) 与 wp[2](1.22,0) 均在过冲半平面内且距<=1.0y，但单帧至多过冲 1 个路点。
        denseCtrl.Update(new Vector3(0.4f, 0f, 0.92f), nowSec: 0.05f);
        Assert.Equal(1, denseCtrl.CurrentWaypointIndex);
        denseCtrl.Update(new Vector3(1.25f, 0f, 0.92f), nowSec: 0.10f);
        Assert.Equal(2, denseCtrl.CurrentWaypointIndex);
    }

    [Fact]
    public void MovementServiceDoesNotBlockWatchdogDuringNavexPlanningAndAllowsDeflectInPlanningAndPartialArrived()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var nav = new TrackingAsyncNavStub();
        var macroCtrl = new MacroNavexController(nav);
        var arbiter = new MovementArbiter(movement, nav, macroCtrl);

        // A-06: Planning 态下 IsMacroMovementBlockedBy 必须返回 false，MacroBlockKind 为 NavexPlanning；且允许微偏移动脱离墙角。
        var deflectMacro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(20f, 0f, 0f),
            StopDistanceYalms: 0.5f,
            ForceReplan: true,
            DeflectDirection3D: new Vector3(0f, 0f, 1f));
        var dPlan = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in deflectMacro, nowSec: 0f);
        Assert.Equal(MacroNavigationStatus.Planning, macroCtrl.Status);
        Assert.False(MovementService.IsMacroMovementBlockedBy(arbiter, macroCtrl));
        Assert.Equal(MovementMacroBlockKind.NavexPlanning, arbiter.MacroBlockKind);
        Assert.True(dPlan.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);

        // PartialArrived 态同样不被当作 Arrived 吞噬微偏。
        nav.CompletePlan(macroCtrl.ActivePlanId, [Vector3.Zero, new Vector3(5f, 0f, 0f)]);
        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, deflectMacro with { ForceReplan = false }, nowSec: 0.1f);
        var dPartial = arbiter.Update(new Vector3(5f, 0f, 0f), MicroMovementRequest.None, deflectMacro with { ForceReplan = false }, nowSec: 0.5f);
        Assert.Equal(MacroNavigationStatus.PartialArrived, macroCtrl.Status);
        Assert.True(arbiter.IsMacroArrivedShort);
        Assert.Equal(MovementMacroBlockKind.NavexPartialArrived, arbiter.MacroBlockKind);
        Assert.True(dPartial.LocalMovementActive);
    }

    [Fact]
    public void StopFlushExemptsOutOfRangeAndBreaksZeroGcdDeadlockAfter150MsAndCastHoldPollsPendingPlan()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var nav = new TrackingAsyncNavStub();
        var macroCtrl = new MacroNavexController(nav);
        var combatCtrl = new MacroNavexController(nav);
        var arbiter = new MovementArbiter(movement, nav, macroCtrl, combatCtrl);

        // A-03a: out_of_range 战斗走位豁免 StopFlush，立刻放行移动进入射程。
        var oorReq = new CombatPositioningRequest(true, new Vector3(8f, 0f, 0f), 0.5f, PreferNavex: false, RequireCastProtection: true, "out_of_range");
        var dOor = arbiter.Update(
            Vector3.Zero,
            MicroMovementRequest.None,
            in oorReq,
            MacroMovementRequest.None,
            nowSec: 1.0f,
            isCastingOutsideSlidecast: false,
            gcdRemainingMs: 0f,
            needStopBeforeNextCast: true,
            stopFlushMarginMs: 60,
            plannedNextCastMs: 2500);
        Assert.False(dOor.StopFlushActive);
        Assert.True(dOor.LocalMovementActive);

        // A-03b: caster_engage 在 gcd==0 时若 150ms 未能起读，自动超时破锁放行移动，且 0.60s 冷却期内持续放行不被首帧移动清毁。
        var engageReq = oorReq with { Reason = "caster_engage" };
        var dWait1 = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in engageReq, MacroMovementRequest.None, nowSec: 2.0f, gcdRemainingMs: 0f, needStopBeforeNextCast: true, stopFlushMarginMs: 60, plannedNextCastMs: 2500);
        Assert.True(dWait1.StopFlushActive);
        var dReleased = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in engageReq, MacroMovementRequest.None, nowSec: 2.20f, gcdRemainingMs: 0f, needStopBeforeNextCast: true, stopFlushMarginMs: 60, plannedNextCastMs: 2500);
        Assert.False(dReleased.StopFlushActive);
        Assert.True(dReleased.LocalMovementActive);

        // 冷却期内（2.25s、2.50s）仍保持放行移动，不得每走 1 帧又刹停 150ms。
        var dCooldown1 = arbiter.Update(new Vector3(0.3f, 0f, 0f), MicroMovementRequest.None, in engageReq, MacroMovementRequest.None, nowSec: 2.25f, gcdRemainingMs: 0f, needStopBeforeNextCast: true, stopFlushMarginMs: 60, plannedNextCastMs: 2500);
        Assert.False(dCooldown1.StopFlushActive);
        Assert.True(dCooldown1.LocalMovementActive);
        var dCooldown2 = arbiter.Update(new Vector3(1.5f, 0f, 0f), MicroMovementRequest.None, in engageReq, MacroMovementRequest.None, nowSec: 2.50f, gcdRemainingMs: 0f, needStopBeforeNextCast: true, stopFlushMarginMs: 60, plannedNextCastMs: 2500);
        Assert.False(dCooldown2.StopFlushActive);
        Assert.True(dCooldown2.LocalMovementActive);

        // 冷却期满后（2.85s > 2.20 + 0.60）恢复正常 StopFlush 刹停保护。
        var dRearmed = arbiter.Update(new Vector3(2.0f, 0f, 0f), MicroMovementRequest.None, in engageReq, MacroMovementRequest.None, nowSec: 2.85f, gcdRemainingMs: 0f, needStopBeforeNextCast: true, stopFlushMarginMs: 60, plannedNextCastMs: 2500);
        Assert.True(dRearmed.StopFlushActive);
        Assert.False(dRearmed.LocalMovementActive);

        // A-16: MacroCastHold 期间仍轮询消费已就绪 Navex 计划并释放句柄，同时累计 CastHold 饥饿信号。
        var macro = new MacroMovementRequest(true, new Vector3(20f, 0f, 0f), StopDistanceYalms: 0.5f);
        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macro, nowSec: 3.0f, isCastingOutsideSlidecast: false);
        Assert.Equal(MacroNavigationStatus.Planning, macroCtrl.Status);
        var planId = macroCtrl.ActivePlanId;
        nav.CompletePlan(planId, [Vector3.Zero, new Vector3(20f, 0f, 0f)]);

        var dHold = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macro, nowSec: 3.1f, isCastingOutsideSlidecast: true);
        Assert.Equal(MovementLockReason.MacroCastHold, arbiter.LastLockReason);
        Assert.Equal(MacroNavigationStatus.Moving, macroCtrl.Status);
        Assert.Equal(0UL, macroCtrl.ActivePlanId);
        Assert.Equal(1, arbiter.ConsecutiveCastHoldCount);
    }

    [Fact]
    public void CombatPositioningSuppressesMacroFallbackStabilizesNavexAndFixesHealerTankUrgentAndSafeSpotBugs()
    {
        // 1. A-05: WithinRange / HazardBlocked 产出 SuppressMacroFallback=true，阻断穿透至 MacroNavex。
        var controller = new CombatPositioningController();
        var frameInRange = MakeFrame(
            JobRole.MeleeDps,
            new Vector3(1.5f, 0f, 0f),
            inCombat: true,
            currentTargetId: 201UL,
            entities: [MakeHostile(201UL, new Vector3(4.0f, 0f, 0f))]);
        var holdReq = controller.Evaluate(in frameInRange, in DefaultCombatHoldContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.False(holdReq.IsActive);
        Assert.True(holdReq.SuppressMacroFallback);

        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var nav = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, nav);
        var macro = new MacroMovementRequest(true, new Vector3(30f, 0f, 0f));
        var dHold = arbiter.Update(new Vector3(1.5f, 0f, 0f), MicroMovementRequest.None, in holdReq, in macro, nowSec: 1.0f);
        Assert.Equal(MovementOwner.CombatPositioning, dHold.Owner);
        Assert.Equal(MovementLockReason.CombatPositioningHold, arbiter.LastLockReason);
        Assert.False(movement.IsOverrideActive);

        // 2. A-01 & A-05: PreferNavex 迟滞 (>10.5y 进、<7.5y 出) 且 Navex 期间锚点锁定不随玩家侧移漂移。
        var navCtrl = new CombatPositioningController();
        var farMob = MakeHostile(301UL, new Vector3(30f, 0f, 0f));
        var frameFar1 = MakeFrame(JobRole.MagicDps, Vector3.Zero, true, 301UL, entities: [farMob]);
        var rNav1 = navCtrl.Evaluate(in frameFar1, in DefaultCombatHoldContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(rNav1.PreferNavex);
        var lockedDest = rNav1.Destination3D;

        // 玩家沿弯道侧移 3y，目标不动：Destination3D 保持锁死，且在 8.5y（介于 7.5y 与 10.5y 之间）维持 PreferNavex=true。
        var frameLateral = MakeFrame(JobRole.MagicDps, new Vector3(4f, 0f, 3f), true, 301UL, entities: [farMob]);
        var rNav2 = navCtrl.Evaluate(in frameLateral, in DefaultCombatHoldContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.2f);
        Assert.True(rNav2.PreferNavex);
        Assert.Equal(lockedDest, rNav2.Destination3D);

        // 3. A-10a: 治疗 15y < allyDist <= 20y 时追怪绝不在下一帧被 allyNeedsMove 劫持反向拉向坦克。
        var healerCtrl = new CombatPositioningController();
        var healerFrame = MakeFrame(
            JobRole.Healer,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 401UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(-16f, 0f, 0f), isNpc: true)],
            entities: [MakeHostile(401UL, new Vector3(23f, 0f, 0f))]);
        var h1 = healerCtrl.Evaluate(in healerFrame, in DefaultCombatHoldContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        var h2 = healerCtrl.Evaluate(in healerFrame, in DefaultCombatHoldContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.1f);
        Assert.True(h1.IsActive);
        Assert.Equal("healer_engage", h1.Reason);
        Assert.True(h2.IsActive);
        Assert.Equal("healer_engage", h2.Reason);

        // 4. A-10b: 坦克质心聚怪时落点始终受限于主目标近战圈内，不脱离主目标攻击距。
        var tankCtrl = new CombatPositioningController();
        var tankFrame = MakeFrame(
            JobRole.Tank,
            new Vector3(-5f, 0f, 0f),
            inCombat: true,
            currentTargetId: 501UL,
            entities:
            [
                MakeHostile(501UL, new Vector3(0f, 0f, 0f)),
                MakeHostile(502UL, new Vector3(9f, 0f, 0f))
            ]);
        var tReq = tankCtrl.Evaluate(in tankFrame, in DefaultCombatHoldContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(tReq.IsActive);
        Assert.True(Vector2.Distance(new Vector2(tReq.Destination3D.X, tReq.Destination3D.Z), Vector2.Zero) <= 3.05f);

        // 5. A-10c: 远程/法系超距反馈绝不强拉至近战 2y 贴脸。
        var casterCtrl = new CombatPositioningController();
        var casterFrame = MakeFrame(JobRole.MagicDps, Vector3.Zero, true, 601UL, entities: [MakeHostile(601UL, new Vector3(17.5f, 0f, 0f))]);
        var oorFb = new CombatPositioningRangeFeedback(601UL, IsOutOfRange: true, IsLineOfSightBlocked: false, AtMs: 1_000L);
        var cReq = casterCtrl.Evaluate(in casterFrame, in DefaultCombatHoldContext, oorFb, default, null, nowSec: 1.0f);
        if (cReq.IsActive)
        {
            var distFromTarget = Vector2.Distance(new Vector2(cReq.Destination3D.X, cReq.Destination3D.Z), new Vector2(17.5f, 0f));
            Assert.True(distFromTarget >= 8.0f, $"Caster should stay at safe ranged stand distance, got {distFromTarget:F2}y");
        }

        // 6. A-10d: 避火替换 safeDest 后重算 PreferNavex 并过滤不可行走落点。
        var safeCtrl = new CombatPositioningController();
        var meleeFarHazard = MakeFrame(JobRole.MeleeDps, Vector3.Zero, true, 701UL, entities: [MakeHostile(701UL, new Vector3(7f, 0f, 0f))]);
        // 危险区偏 +Z 侧覆盖默认落点 (4.6,0) 及 Z>=0 区域，保留 Z<0 侧清晰线段供绕行，并验证绕行落点因无 LOS 重算 PreferNavex=true。
        ReadOnlySpan<HazardPrimitive> frontHazard = [HazardPrimitive.CreateCircle(new Vector2(4.5f, 1.5f), 2.2f, 0f, 5f)];
        var sReq = safeCtrl.Evaluate(
            in meleeFarHazard,
            in DefaultCombatHoldContext,
            CombatPositioningRangeFeedback.None,
            frontHazard,
            hasLineOfSight: static (_, dest) => dest.Z >= 0f,
            nowSec: 1.0f,
            isPointWalkable: static p => p.Z < -0.5f);
        Assert.True(sReq.IsActive);
        Assert.True(sReq.Destination3D.Z < -0.5f);
        Assert.True(sReq.PreferNavex);
    }

    [Fact]
    public void MovementArbiterRespectsPreferFacingOverMoveAndExternalFacingPrecedenceAndControllerIsolation()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var nav = new MockMemApiNavigation(world);
        var macroCtrl = new MacroNavexController(nav);
        var combatCtrl = new MacroNavexController(nav);
        var arbiter = new MovementArbiter(movement, nav, macroCtrl, combatCtrl);

        // A-09a: PreferFacingOverMove=true 禁止同帧 MoveTowards 覆盖 SetFacing。
        var microFacing = new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: true,
            TargetPoint3D: new Vector3(10f, 0f, 0f),
            LockedFacingRad: 1.5f,
            PreferFacingOverMove: true);
        var dFace = arbiter.Update(Vector3.Zero, in microFacing, CombatPositioningRequest.None, MacroMovementRequest.None, nowSec: 1.0f);
        Assert.True(dFace.FacingApplied);
        Assert.False(dFace.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);
        Assert.Equal(MovementLockReason.MicroFacing, arbiter.LastLockReason);

        // A-09b: ExternalFacingRequest 抑制下层 MacroNavex 移动但让位于 UserManualOverride。
        var extFace = new ExternalFacingRequest(IsActive: true, FacingRadians: 2.2f, SuppressMovementWhileLocked: true);
        var macro = new MacroMovementRequest(true, new Vector3(20f, 0f, 0f));
        var dExt = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macro, nowSec: 2.0f, externalFacing: in extFace);
        Assert.True(dExt.FacingApplied);
        Assert.False(dExt.LocalMovementActive);
        Assert.Equal(MovementLockReason.ExternalFacing, arbiter.LastLockReason);

        movement.SimulatedUserManualOverride = true;
        var dManual = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macro, nowSec: 2.1f, externalFacing: in extFace);
        Assert.Equal(MovementOwner.UserManualOverride, dManual.Owner);
        Assert.False(dManual.FacingApplied);
        movement.SimulatedUserManualOverride = false;

        // A-14: CombatPositioning 与 MacroNavex 使用独立控制器，互不覆盖各自目的地。
        var combatNav = new CombatPositioningRequest(true, new Vector3(15f, 0f, 0f), 0.5f, PreferNavex: true, RequireCastProtection: false, "melee_engage");
        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in combatNav, MacroMovementRequest.None, nowSec: 3.0f);
        Assert.Equal(new Vector3(15f, 0f, 0f), combatCtrl.CurrentDestination);
        Assert.Null(macroCtrl.CurrentDestination);
    }

    [Fact]
    public void MovementServiceGatesDeadOccupiedBetweenAreasProtectsEventItemCastAndAllowsNormalJump()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.Mechanics.Enabled = false;
        config.Mechanics.ControlMovement = false;
        config.DutyFlow.Enabled = true;

        var movement = new MockMemApiMovement(world);
        var nav = new MockMemApiNavigation(world);
        var macroCtrl = new MacroNavexController(nav);
        var arbiter = new MovementArbiter(movement, nav, macroCtrl);
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(nav, patch);
        var condition = new MutableConditionStub();
        var auras = new MemApiAura(condition);
        var duty = new MockMemApiDuty(world);
        BattleCastRead? currentCast = null;
        var stubActions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => currentCast,
            nameof(IMemApiAction.CurrentCastingActionId) => currentCast?.ActionId ?? 0u,
            nameof(IMemApiAction.GetRemainingGCDMs) => 0f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var microSource = new StubMicroSource();
        var macroSource = new StubMacroSource
        {
            LatestMacroRequest = new MacroMovementRequest(true, new Vector3(25f, 0f, 0f), StopDistanceYalms: 0.5f)
        };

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
            actions: stubActions,
            navigation: nav,
            condition: condition,
            auras: auras);

        // 1. A-18: Mechanics 未启用时，即使 DutyFlow 移动也不应调用 RollingPatchSampler 浪费 Navex IPC。
        var queriesBefore = nav.SpatialQueryCount;
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MacroNavex, service.CurrentOwner);
        Assert.True(movement.IsOverrideActive);
        Assert.Equal(queriesBefore, nav.SpatialQueryCount);

        // 2. A-02: 普通跳跃（ConditionFlag.Jumping）严禁触发 TransitLockout，继续保持 MacroNavex 移动与路点。
        condition.SetFlag(ConditionFlag.Jumping, true);
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);
        Assert.Equal(MovementOwner.MacroNavex, service.CurrentOwner);
        Assert.True(movement.IsOverrideActive);
        condition.Clear();

        // 3. A-12 / I-4: EventItem / Mount 读条必须触发 MacroCastHold 停步，绝不打断读条。
        currentCast = new BattleCastRead(ActionId: 777u, ActionType: 2, TargetObjectId: 0UL, IsMountOrEventItem: true);
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.Equal(MovementLockReason.MacroCastHold, service.LastLockReason);
        Assert.False(movement.IsOverrideActive);
        currentCast = null;

        // 4. A-12: 死亡 / 占用 / 跨区读图立即 Release 释放所有权与移动覆写。
        world.SetPlayer(world.Player with { IsDead = true, CurrentHp = 0 });
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.None, service.CurrentOwner);
        Assert.False(movement.IsOverrideActive);

        world.SetPlayer(world.Player with { IsDead = false, CurrentHp = 50_000 });
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MacroNavex, service.CurrentOwner);

        condition.SetFlag(ConditionFlag.OccupiedInCutSceneEvent, true);
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.None, service.CurrentOwner);
        Assert.False(movement.IsOverrideActive);
    }

    [Theory]
    [InlineData(SolveTier.L0Analytic, "idle", true)]
    [InlineData(SolveTier.Unavoidable, "idle", true)]
    [InlineData(SolveTier.L0Analytic, "residual station", true)]
    [InlineData(SolveTier.L0Analytic, "station with danger", false)]
    [InlineData(SolveTier.L0Analytic, "bounded arena", false)]
    [InlineData(SolveTier.L0Analytic, "live combat", false)]
    [InlineData(SolveTier.L0Analytic, "solver combat", false)]
    [InlineData(SolveTier.L0Analytic, "future hazard", false)]
    [InlineData(SolveTier.L0Analytic, "active hazard", false)]
    [InlineData(SolveTier.L0Analytic, "transition", false)]
    [InlineData(SolveTier.L0Analytic, "knockback", false)]
    [InlineData(SolveTier.L0Analytic, "micro moving", false)]
    [InlineData(SolveTier.L0Analytic, "casting", false)]
    [InlineData(SolveTier.L0Analytic, "stillness", false)]
    [InlineData(SolveTier.L0Analytic, "freezing", false)]
    [InlineData(SolveTier.L0Analytic, "interacting", false)]
    [InlineData(SolveTier.L0Analytic, "no macro", false)]
    [InlineData(SolveTier.L0Analytic, "invalid macro", false)]
    [InlineData(SolveTier.L0Analytic, "blocked corridor", false)]
    [InlineData(SolveTier.L0Analytic, "no navex", false)]
    [InlineData(SolveTier.L0Analytic, "navex loading", false)]
    [InlineData(SolveTier.L0Analytic, "navex recovers", true)]
    [InlineData(SolveTier.L0Analytic, "planning", false)]
    [InlineData(SolveTier.L0Analytic, "failed plan", false)]
    [InlineData(SolveTier.L0Analytic, "empty ready plan", false)]
    [InlineData(SolveTier.L0Analytic, "partial ready plan", false)]
    [InlineData(SolveTier.L0Analytic, "invalid ready waypoint", false)]
    [InlineData(SolveTier.L0Analytic, "invalid ready retries", false)]
    [InlineData(SolveTier.L0Analytic, "combat edge", true)]
    [InlineData(SolveTier.L0Analytic, "verified waypoints", true)]
    [InlineData(SolveTier.L0Analytic, "retarget verified waypoints", true)]
    public void MovementServiceYieldsOnlyIdleGroundRecoveryHoldToMacro(
        SolveTier tier, string scenario, bool expectMacro)
    {
        var playerPosition = new Vector3(28.28f, 212.20f, 217.51f);
        var playerXZ = new Vector2(playerPosition.X, playerPosition.Z);
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = playerPosition });
        using var host = new MockDalamudHost(world);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.DutyFlow.Enabled = true;

        var movement = new MockMemApiMovement(world);
        var asyncNavigation = scenario is "planning" or "failed plan" or "empty ready plan"
            or "partial ready plan" or "invalid ready waypoint" or "invalid ready retries"
            or "verified waypoints" or "retarget verified waypoints"
            ? new TrackingAsyncNavStub { FailNextPlanCreateWithZero = scenario == "failed plan" }
            : null;
        IMemApiNavigation navigation = asyncNavigation is not null
            ? asyncNavigation
            : new MockMemApiNavigation(world)
            {
                IsAvailable = scenario != "no navex",
                IsGroundReady = scenario is not ("navex loading" or "navex recovers")
            };
        var macroController = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroController);
        var condition = new MutableConditionStub();
        condition.SetFlag(ConditionFlag.InCombat, scenario == "live combat");
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(navigation, patch);
        var floor = new DynamicFloorGrid();
        floor.SetAnchorCenteredAt(playerXZ, playerPosition.Y);
        Assert.True(floor.SetCellState(playerXZ, DynamicFloorCellState.Blocked));
        var corridor = new RollingWalkablePatch();
        corridor.UpdateAnchor(playerPosition, sessionEpoch: 1);
        Assert.True(corridor.ApplyProbeResult(playerXZ, isWalkable: scenario != "blocked corridor"));
        var arena = scenario == "bounded arena" ? ArenaBounds.CreateCircle(playerXZ, 15f) : ArenaBounds.CreateUnbounded();
        var domain = new WalkableDomain(arena, corridor, floor);
        Assert.False(domain.ContainsWalkable(playerXZ, 0f));

        var zones = SpatialValueZoneSet.Empty;
        if (scenario is "residual station" or "station with danger")
        {
            var station = SpatialValueZone.CreateCircle(JobZoneTags.SelfCastSpeedAura, playerXZ - new Vector2(12f, 0f),
                2.85f, 50f, ZonePriorityLayer.SelfAnchor, ZoneFlags.IsPrimarySelfAnchor);
            Assert.True(zones.TryAdd(in station));
        }

        var microSource = new StubMicroSource();
        var macroSource = new StubMacroSource
        {
            LatestMacroRequest = new MacroMovementRequest(
                IsActive: scenario != "no macro",
                Destination3D: new Vector3(28.12f, 211.64f, scenario == "invalid macro" ? float.NaN : 224.28f),
                StopDistanceYalms: 0.5f)
        };
        if (asyncNavigation is not null || scenario is "no navex" or "navex loading" or "navex recovers")
        {
            macroSource.LatestMacroRequest = macroSource.LatestMacroRequest with
            {
                DeflectDirection3D = Vector3.UnitX,
                ShouldJump = true
            };
        }
        using var service = new MovementService(
            config, arbiter, sampler, microSource, macroSource, new MockMemApiDuty(world),
            macroController, host.ObjectTable, world.Clock, navigation: navigation, condition: condition);

        // Feed consecutive solver snapshots through the normal consumer while the reported position stays fixed.
        var retryScenario = scenario == "invalid ready retries";
        var rejectionTimes = new List<long>();
        var watchdog = retryScenario ? new StuckWatchdog() : null;
        var watchdogDecision = default(StuckRecoveryDecision);
        for (var frame = 0; frame < (retryScenario ? 906 : 5); frame++)
        {
            world.Advance(200);
            var waypoint = playerPosition + new Vector3(2f, 0f, 0f);
            if (scenario == "navex recovers" && frame == 2 && navigation is MockMemApiNavigation mockNavigation)
                mockNavigation.IsGroundReady = true;

            if (asyncNavigation is not null && frame == 1)
            {
                var planId = macroController.ActivePlanId;
                if (scenario is "verified waypoints" or "retarget verified waypoints")
                    asyncNavigation.CompletePlan(planId, [waypoint, macroSource.LatestMacroRequest.Destination3D]);
                else if (scenario == "empty ready plan")
                    asyncNavigation.CompletePlan(planId, []);
                else if (scenario == "partial ready plan")
                    asyncNavigation.CompletePlan(planId, [waypoint]);
                else if (scenario == "invalid ready waypoint")
                    asyncNavigation.CompletePlan(planId, [new Vector3(float.NaN), macroSource.LatestMacroRequest.Destination3D]);
            }
            if (scenario == "retarget verified waypoints" && frame == 2)
            {
                macroSource.LatestMacroRequest = macroSource.LatestMacroRequest with
                {
                    Destination3D = macroSource.LatestMacroRequest.Destination3D + new Vector3(0.2f, 0f, 0f)
                };
            }
            if (scenario == "combat edge" && frame >= 2)
                condition.SetFlag(ConditionFlag.InCombat, true);
            if (retryScenario && macroController.ActivePlanId is var rejectedPlanId && rejectedPlanId != 0)
            {
                asyncNavigation!.CompletePlan(rejectedPlanId, [playerPosition]);
                rejectionTimes.Add(world.Clock.ElapsedMs);
            }
            if (retryScenario)
                macroSource.LatestMacroRequest = macroSource.LatestMacroRequest with { ForceReplan = watchdogDecision.ShouldReplan };

            var perception = new PerceptionFrameSnapshot
            {
                IsFrameExecutable = true,
                InCombat = scenario == "solver combat",
                NowSec = world.Clock.ElapsedMs / 1000f,
                PlayerPos3D = playerPosition,
                PlayerXZ = playerXZ
            };
            var objective = new CombatObjectiveFrameOutput
            {
                IsTurretMode = true,
                PlayerState = new SolverPlayerState { Position = playerXZ, ValueZones = zones },
                IsCasting = scenario == "casting",
                HasActiveUnexemptLocalKnockback = scenario == "knockback"
            };
            var solveOut = new TacticalSolveFrameOutput
            {
                Domain = domain,
                FutureHazardCount = scenario == "future hazard" ? 1 : 0,
                Result = new SolverResult
                {
                    PlanNeedsMove = true,
                    NeedsMove = true,
                    MovePermittedNow = scenario == "micro moving",
                    NextWaypoint = playerXZ + new Vector2(0f, scenario == "micro moving" ? -8f : -0.6f),
                    Tier = tier
                }
            };
            var budget = LatencyBudgetModel.Default;
            var gate = new GuardGateOutput
            {
                StillnessEnforced = scenario == "stillness",
                EffectiveSpecialMode = scenario == "freezing" ? WorldSpecialMode.Freezing : WorldSpecialMode.None
            };
            var actuation = new MechanicsActuationOutput { RequestStopMove = scenario == "interacting" };
            HazardPrimitive[] hazards = scenario is "active hazard" or "station with danger"
                ? [HazardPrimitive.CreateCircle(playerXZ, radiusYalms: 4f, startSec: 0f, endSec: 5f)]
                : [];
            if (scenario != "combat edge" || frame < 2)
            {
                microSource.LatestMicroRequest = WalkAndFacingArbiterSystem.BuildMicroRequest(
                    in perception, in objective, in solveOut, in domain,
                    hazards, [], in budget, in gate, in actuation,
                    controlMove: true, takeoverActive: scenario == "micro moving",
                    hasActiveHazardOrBranch: hazards.Length > 0 || scenario == "transition",
                    hasActiveBranchMask: false, mobilityRequestedPreFacing: false,
                    holdPositionForPreFacing: false, effectiveLockedFacingRad: null, safetyMarginYalms: 0.25f);
            }

            service.OnFrameworkUpdate();
            var useMacro = expectMacro
                && (scenario != "verified waypoints" || frame > 0)
                && (scenario != "retarget verified waypoints" || frame == 1)
                && (scenario != "navex recovers" || frame >= 2)
                && (scenario != "combat edge" || frame < 2);
            var macroOwnsPlanning = retryScenario || scenario is "no navex" or "navex loading" or "navex recovers"
                or "planning" or "failed plan" or "empty ready plan" or "partial ready plan" or "invalid ready waypoint"
                or "verified waypoints" or "retarget verified waypoints";
            Assert.Equal(useMacro || macroOwnsPlanning ? MovementOwner.MacroNavex : MovementOwner.MicroSolver, service.CurrentOwner);
            Assert.Equal(useMacro || scenario == "micro moving", movement.IsOverrideActive);
            Assert.Equal(0, movement.JumpCount);
            if (retryScenario || macroOwnsPlanning)
            {
                var expectedFeedback = macroController.Status switch
                {
                    MacroNavigationStatus.Planning => MovementMacroBlockKind.NavexPlanning,
                    MacroNavigationStatus.Failed => MovementMacroBlockKind.NavexFailed,
                    MacroNavigationStatus.PartialArrived => MovementMacroBlockKind.NavexPartialArrived,
                    _ => MovementMacroBlockKind.None
                };
                Assert.Equal(expectedFeedback, service.MacroFeedback.BlockKind);
                Assert.False(service.IsMacroMovementBlocked);
                Assert.Equal(useMacro, service.WasMacroDrivingMovement);
            }
            if ((scenario is "verified waypoints" or "retarget verified waypoints") && frame == 1)
                Assert.Equal(waypoint, movement.DesiredDestination);
            if (watchdog is not null)
            {
                var externallyPaused = service.MacroFeedback.BlockKind == MovementMacroBlockKind.ExternalPreemption;
                watchdogDecision = watchdog.Evaluate(
                    world.Player.PositionYalms, macroSource.LatestMacroRequest.Destination3D - world.Player.PositionYalms,
                    isSupposedToMove: !externallyPaused, perception.NowSec, isExternallyPaused: externallyPaused);
                if (watchdogDecision.ShouldAbortDuty)
                    break;
            }
        }

        if (scenario == "retarget verified waypoints")
        {
            Assert.Equal(2, asyncNavigation!.PlanCreateCount);
            Assert.NotEqual(0UL, macroController.ActivePlanId);
        }
        if (retryScenario)
        {
            Assert.True(watchdogDecision.ShouldAbortDuty);
            Assert.InRange(watchdogDecision.StuckDurationSec, 180f, 180.3f);
            Assert.InRange(asyncNavigation!.PlanCreateCount, 40, 51);
            Assert.Equal(rejectionTimes.Count, service.MacroFeedback.MacroConsecutiveFailures);
            Assert.True(rejectionTimes[^1] - rejectionTimes[^2] >= 4000L);
            Assert.Equal(playerPosition, world.Player.PositionYalms);
        }
    }

    // 寻因星晶镜 pull_4：脱战后停在下坡，求解器仍在每帧返回同一个微调目标。
    [Theory]
    [InlineData(true, false, null)]
    [InlineData(true, true, null)]
    [InlineData(false, false, null)]
    [InlineData(false, false, "unknown floor")]
    [InlineData(false, false, "blocked corridor")]
    [InlineData(false, false, "wall")]
    [InlineData(true, false, null, 31.25f)]
    [InlineData(false, false, "unknown start")]
    [InlineData(false, false, "combat")]
    public void AitiascopeIdleSlopePlanYieldsToVerifiedDutyRoute(
        bool floorWalkable, bool corridorWalkable, string? obstruction, float playerX = 30.85f)
    {
        var player = new Vector3(playerX, 180.31f, 432.52f);
        var xz = new Vector2(player.X, player.Z);
        var next = new Vector2(31.767454f, 433.06128f);
        var destination = new Vector3(40.437f, 176.108f, 455.24f);

        // 现场只有地格总数，分开覆盖脚下采样的几种组合及邻格落点缺少通行证据的情况。
        var floor = new DynamicFloorGrid();
        floor.SetAnchorCenteredAt(xz, player.Y);
        if (obstruction != "unknown start")
            Assert.True(floor.SetCellState(xz, floorWalkable ? DynamicFloorCellState.Walkable : DynamicFloorCellState.Blocked, player.Y));
        if (playerX == 31.25f)
        {
            // 刚跨入动态地格，仍在 1.5 码走廊阻断格内，脚下净空不足但同格落点已安全。
            Assert.True(floor.SetCellState(new Vector2(30.85f, xz.Y), DynamicFloorCellState.Blocked, player.Y));
            Assert.False(floor.ContainsConfirmedReachableWalkable(xz, true));
        }
        if (obstruction != "unknown floor")
            Assert.True(floor.SetCellState(next, DynamicFloorCellState.Walkable, player.Y));
        if (obstruction == "wall")
        {
            Assert.True(floor.TryWorldToCell(xz, out var px, out var pz));
            Assert.True(floor.TryWorldToCell(next, out var nx, out var nz));
            Assert.True(floor.SetBarrierBetween(px, pz, nx, nz, blocked: true));
        }
        floor.RecomputeConnectivity(xz, isArenaUnbounded: true);
        var corridor = new RollingWalkablePatch();
        corridor.UpdateAnchor(player, sessionEpoch: 1);
        Assert.True(corridor.ApplyProbeResult(xz, isWalkable: corridorWalkable));
        Assert.True(corridor.ApplyProbeResult(next, isWalkable: obstruction != "blocked corridor"));
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridor, floor);
        Assert.Equal(obstruction != "unknown floor", floor.ContainsConfirmedReachableWalkable(next, isArenaUnbounded: true));
        Assert.Equal(obstruction != "wall", floor.IsSegmentClearOfWalls(xz, next));

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = player, Job = JobId.Ninja, Role = JobRole.MeleeDps });
        var movement = new MockMemApiMovement(world);
        var nav = new TrackingAsyncNavStub();
        var controller = new MacroNavexController(nav);
        var arbiter = new MovementArbiter(movement, nav, controller);
        var objective = new CombatObjectiveFrameOutput { PlayerState = new SolverPlayerState { Position = xz } };
        var solve = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                Tier = SolveTier.L0Analytic, PlanNeedsMove = true, NeedsMove = true,
                NextWaypoint = next, TargetPoint = next
            }
        };
        var bend = new Vector3(32f, 179f, 435f);
        for (var frame = 0; frame < 3; frame++)
        {
            var perception = new PerceptionFrameSnapshot
            {
                IsFrameExecutable = true, PlayerPos3D = player, PlayerXZ = xz, NowSec = frame * 0.2f,
                InCombat = obstruction == "combat"
            };
            var micro = WalkAndFacingArbiterSystem.BuildMicroRequest(
                perception, objective, solve, domain, [], [], LatencyBudgetModel.Default, default, default,
                controlMove: true, takeoverActive: false, hasActiveHazardOrBranch: false, hasActiveBranchMask: false,
                mobilityRequestedPreFacing: false, holdPositionForPreFacing: false, effectiveLockedFacingRad: null,
                safetyMarginYalms: 0.25f);
            var macro = new MacroMovementRequest(true, destination)
            {
                TravelMode = frame == 0 ? MacroTravelMode.DirectWalkExplicit : MacroTravelMode.NavexPath
            };
            if (frame == 2 && obstruction is null)
                nav.CompletePlan(controller.ActivePlanId, [bend, destination]);
            var decision = arbiter.Update(player, in micro, in macro, perception.NowSec);
            if (obstruction is not null)
            {
                Assert.Equal(MovementMacroBlockKind.ExternalPreemption, arbiter.GetMacroFeedback().BlockKind);
                Assert.False(decision.LocalMovementActive);
                Assert.Equal(0, nav.PlanCreateCount);
                continue;
            }
            Assert.NotEqual(MovementMacroBlockKind.ExternalPreemption, arbiter.GetMacroFeedback().BlockKind);
            Assert.Equal(MicroFloorConstraint.RequireVerifiedPath, micro.FloorConstraint);
            Assert.Equal(frame == 2, decision.LocalMovementActive);
        }
        if (obstruction is null)
            Assert.Equal(bend, movement.DesiredDestination);
    }

    [Theory]
    [InlineData(null, 1, 0, true)]
    [InlineData(SolveTier.L2AnalyticRefined, 1, 0, true)]
    [InlineData(SolveTier.Unavoidable, 1, 0, true)]
    [InlineData(SolveTier.L0Analytic, 1, 0, true)]
    [InlineData(SolveTier.L0Analytic, 1, 1, true)]
    [InlineData(SolveTier.L0Analytic, 1, 1, false)]
    [InlineData(SolveTier.L0Analytic, 2, 0, false)]
    [InlineData(null, 2, 0, true, 34.90f, 432.75f, 1)]
    [InlineData(null, 2, 0, true, 34.90f, 432.70f)]
    [InlineData(SolveTier.L0Analytic, 2, 0, true, 34.90f)]
    [InlineData(SolveTier.Unavoidable, 2, 0, true, 34.90f)]
    [InlineData(SolveTier.L0Analytic, 2, 0, false, 34.90f)]
    public void IdleSlopeRecoveryChecksNeighborCellsAcrossSolverTiers(
        SolveTier? tier, int dx, int dz, bool canYield, float startX = 30.625f, float startZ = 432.52f,
        int? refinedDx = null)
    {
        // 同一步走廊寻路，1.5 码格与 1.25 码地格错开时会跨过完整的中间地格。
        var xz = new Vector2(startX, startZ);
        var pos = new Vector3(xz.X, 180.31f, xz.Y);
        var floor = new DynamicFloorGrid();
        floor.SetAnchorCenteredAt(xz, pos.Y);
        Assert.True(floor.TryWorldToCell(xz, out var px, out var pz));
        var next = floor.GetCellCenter(px + dx, pz + dz);
        Assert.True(floor.SetCellState(xz, DynamicFloorCellState.Blocked, pos.Y));
        Assert.True(floor.SetCellState(next, DynamicFloorCellState.Walkable, pos.Y));
        if (dz != 0 || dx > 1)
        {
            var side = canYield ? DynamicFloorCellState.Walkable : DynamicFloorCellState.Blocked;
            Assert.True(floor.SetCellState(px + 1, pz, side, pos.Y));
            if (dz != 0)
                Assert.True(floor.SetCellState(new Vector2(xz.X, next.Y), side, pos.Y));
        }
        floor.RecomputeConnectivity(xz, isArenaUnbounded: true);
        var corridor = new RollingWalkablePatch();
        corridor.UpdateAnchor(pos, sessionEpoch: 1);
        Assert.True(corridor.ApplyProbeResult(xz, isWalkable: false));
        Assert.True(corridor.ApplyProbeResult(next, isWalkable: true));
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridor, floor);
        var player = SolverPlayerState.Standing(xz, moveSpeedYalmsPerSec: 6f);
        var result = tier.HasValue
            ? new SolverResult { Tier = tier.Value, PlanNeedsMove = true, NeedsMove = true, NextWaypoint = next, TargetPoint = next }
            : new HybridAvoidanceSolver().Solve(new SolverWorkspace(), domain, [], GoalSpec.None(), player, 0f, SolverConfig.Default);
        Assert.True(result.PlanNeedsMove && result.NeedsMove, $"tier={result.Tier}, next={result.NextWaypoint}");
        Assert.True(floor.TryWorldToCell(result.NextWaypoint, out var nx, out _));
        Assert.Equal(refinedDx ?? dx, nx - px);
        if (!refinedDx.HasValue)
            Assert.True(Vector2.Distance(xz, result.NextWaypoint) > DynamicFloorGrid.CellSizeYalms);
        var micro = WalkAndFacingArbiterSystem.BuildMicroRequest(
            new PerceptionFrameSnapshot { IsFrameExecutable = true, PlayerPos3D = pos, PlayerXZ = xz },
            new CombatObjectiveFrameOutput { PlayerState = player },
            new TacticalSolveFrameOutput { Domain = domain, Result = result }, domain, [], [], LatencyBudgetModel.Default,
            default, default, controlMove: true, takeoverActive: false, hasActiveHazardOrBranch: false,
            hasActiveBranchMask: false, mobilityRequestedPreFacing: false, holdPositionForPreFacing: false,
            effectiveLockedFacingRad: null, safetyMarginYalms: 0.25f);
        var requiresVerified = micro.FloorConstraint == MicroFloorConstraint.RequireVerifiedPath;
        Assert.True(canYield == requiresVerified, $"tier={result.Tier}, next={result.NextWaypoint}, yield={requiresVerified}");
        Assert.Equal(!canYield, micro.HoldPosition);
    }

    [Fact]
    public void SmallTargetDriftDoesNotBypassVerifiedPathFailureBackoff()
    {
        var nav = new TrackingAsyncNavStub { FailNextPlanCreateWithZero = true };
        var controller = new MacroNavexController(nav);
        var destination = new Vector3(8f, 0f, 0f);
        for (var tick = 0; tick < 20; tick++)
        {
            var current = destination + new Vector3(0f, 0f, tick * 0.02f);
            var step = controller.FollowVerifiedWaypoints(Vector3.Zero, current, 0.65f, forceReplan: true, nowSec: tick * 0.05f);
            Assert.Equal(MacroNavigationStatus.Failed, step.Status);
            Assert.Null(step.NextWaypoint);
        }
        Assert.Equal(1, nav.PlanCreateCount);
        var newGoal = destination + new Vector3(0f, 0f, 0.4f);
        nav.FailNextPlanCreateWithZero = false;
        var retry = controller.FollowVerifiedWaypoints(Vector3.Zero, newGoal, 0.65f, forceReplan: false, nowSec: 1.01f);
        Assert.Equal(MacroNavigationStatus.Planning, retry.Status);
        Assert.Equal(2, nav.PlanCreateCount);
        Assert.Equal(newGoal, controller.CurrentDestination);
    }

    [Fact]
    public void RollingPatchSamplerInvalidatesStaleFloorCellsOnElevationChange()
    {
        var world = new SimulatedCombatWorld();
        var nav = new MockMemApiNavigation(world);
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(nav, patch);

        // A-13: 楼层 1 (Y=0) 采样并标记阻塞格。
        sampler.UpdateFrame(new Vector3(0f, 0f, 0f), nowSec: 1.0f);
        patch.MarkBlockedAt(new Vector2(1.5f, 1.5f));
        Assert.Equal(WalkableCellState.Blocked, patch.GetCellState(new Vector2(1.5f, 1.5f)));

        // 同 SessionEpoch 切换至楼层 2 (Y=6.0, |ΔY| > 2.0y)：旧楼层缓存格必须立即失效重置。
        var stats = sampler.UpdateFrame(new Vector3(0f, 6.0f, 0f), nowSec: 2.0f);
        Assert.True(stats.EpochInvalidated);
        Assert.NotEqual(WalkableCellState.Blocked, patch.GetCellState(new Vector2(1.5f, 1.5f)));
    }

    private static CombatFrame MakeFrame(
        JobRole role,
        Vector3 playerPos,
        bool inCombat,
        ulong currentTargetId,
        PartyMemberSnapshot[]? party = null,
        EntitySnapshot[]? entities = null) => new()
        {
            Header = new CombatFrameHeader(1_000L, 1208u, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 1208u,
                InCombat = inCombat,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true,
                IsDungeon = true,
                IsPvp = false
            },
            Player = new PlayerSnapshot
            {
                ObjectId = 1UL,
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

    private static PartyMemberSnapshot MakePartyMember(ulong id, JobRole role, Vector3 pos, bool isNpc) => new(
        Slot: 2,
        ObjectId: id,
        JobId: null,
        Level: 100,
        CurrentHp: 100_000,
        MaxHp: 100_000,
        CurrentMp: 10_000,
        MaxMp: 10_000,
        IsDead: false)
    {
        Role = role,
        PositionYalms = pos,
        HitboxRadiusYalms = 0.5f,
        IsTargetable = true,
        IsNpcBuddy = isNpc
    };

    private static EntitySnapshot MakeHostile(ulong id, Vector3 pos) => new()
    {
        ObjectId = id,
        DataId = (uint)(10000 + id),
        Category = CombatEntityCategory.Hostile,
        PositionYalms = pos,
        HitboxRadiusYalms = 0.5f,
        IsHostile = true,
        IsDead = false,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = 50_000,
        MaxHp = 50_000,
        CurrentTargetObjectId = 1UL
    };

    private sealed class MutableConditionStub : ICondition
    {
        private readonly HashSet<ConditionFlag> _flags = [];

        public int MaxEntries => 0;
        public nint Address => nint.Zero;

        public bool this[int flag] => _flags.Contains((ConditionFlag)flag);
        public bool this[ConditionFlag flag] => _flags.Contains(flag);

        public void SetFlag(ConditionFlag flag, bool value)
        {
            if (value) _flags.Add(flag);
            else _flags.Remove(flag);
        }

        public void Clear() => _flags.Clear();

        public IReadOnlySet<ConditionFlag> AsReadOnlySet() => _flags;
        public bool Any() => _flags.Count > 0;
        public bool Any(params ConditionFlag[] flags) => flags.Any(_flags.Contains);
        public bool AnyExcept(params ConditionFlag[] except) => _flags.Any(f => !except.Contains(f));
        public bool OnlyAny(params ConditionFlag[] other) => _flags.All(other.Contains);
        public bool EqualTo(params ConditionFlag[] other) => _flags.SetEquals(other);

        public event ICondition.ConditionChangeDelegate? ConditionChange
        {
            add { }
            remove { }
        }
    }

    private sealed class StubMicroSource : IMicroMovementSource
    {
        public MicroMovementRequest LatestMicroRequest { get; set; } = MicroMovementRequest.None;
    }

    private sealed class StubMacroSource : IMacroMovementSource
    {
        public MacroMovementRequest LatestMacroRequest { get; set; } = MacroMovementRequest.None;
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void VerifiedNavigationFailureOnlyPlansToARecoveryPointWithinTolerance(bool failAtCreation, bool nearbySnap)
    {
        var start = new Vector3(0f, 1f, 0f);
        var destination = new Vector3(12f, 1f, 0f);
        var snapped = destination - Vector3.UnitX * (nearbySnap ? 0.3f : 2f);
        var nav = new TrackingAsyncNavStub
        {
            RejectedDestination = failAtCreation ? destination : null,
            GroundNearestPoint = point => point == destination ? snapped : point,
            GroundConnected = (_, point) => point != destination
        };
        var controller = new MacroNavexController(nav);
        var step = controller.FollowVerifiedWaypoints(start, destination, 0.5f, forceReplan: false, nowSec: 1f);
        Assert.Null(step.NextWaypoint);
        if (!failAtCreation)
        {
            Assert.Equal(MacroNavigationStatus.Planning, step.Status);
            nav.FailPlan(step.ActivePlanId);
            // 读条期间只推进挂起的算路，仍须保留发出请求时的核验模式。
            controller.PollPendingPlanOnly(start, 1.1f);
        }

        if (nearbySnap)
        {
            Assert.Equal(2, nav.PlanCreateCount);
            Assert.True(controller.ActivePlanId != 0);
            Assert.Equal(snapped, nav.PlanGetInfo(controller.ActivePlanId)?.Destination);
            nav.CompletePlan(controller.ActivePlanId, [start, snapped]);
            step = controller.FollowVerifiedWaypoints(start, destination, 0.5f, forceReplan: false, nowSec: 1.2f);
            Assert.Equal(MacroNavigationStatus.Moving, step.Status);
            Assert.Equal(snapped, step.NextWaypoint);
            return;
        }

        Assert.Equal(MacroNavigationStatus.Failed, controller.Status);
        Assert.Equal(1, nav.PlanCreateCount);
        var waiting = controller.FollowVerifiedWaypoints(start, destination, 0.5f, forceReplan: true, nowSec: 1.2f);
        Assert.Equal(MacroNavigationStatus.Failed, waiting.Status);
        Assert.Null(waiting.NextWaypoint);
        Assert.Equal(1, nav.PlanCreateCount);

        // 同一控制器切回普通导航后仍允许原有的短停回拉。
        nav.RejectedDestination = destination;
        controller.Follow(start, destination, 0.5f, forceReplan: true, nowSec: 3f);
        Assert.Equal(3, nav.PlanCreateCount);
        Assert.Equal(snapped, nav.PlanGetInfo(controller.ActivePlanId)?.Destination);
        nav.CompletePlan(controller.ActivePlanId, [start, snapped]);
        var ordinary = controller.Follow(start, destination, 0.5f, forceReplan: false, nowSec: 3.1f);
        Assert.Equal(MacroNavigationStatus.Moving, ordinary.Status);
        Assert.Equal(snapped, ordinary.NextWaypoint);
    }

    [Theory]
    [InlineData("macro_navex", false, true, false)]
    [InlineData("macro_setpos", false, true, true)]
    [InlineData("no_macro", false, false, false)]
    [InlineData("combat_without_cp", true, true, false)]
    public void IdleCorridorFloorConflictWithNullCorridorPatch_YieldsOutOfCombatAndHoldsInCombatWithoutCp(
        string mode, bool inCombat, bool hasMacro, bool useSetPos)
    {
        var playerPosition = new Vector3(0.132f, 630.58f, -8.77f);
        var playerXZ = new Vector2(playerPosition.X, playerPosition.Z);
        var destPosition = new Vector3(0.132f, 631.666f, -10.891f);
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = playerPosition });
        using var host = new MockDalamudHost(world);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.DutyFlow.Enabled = true;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world) { IsAvailable = true, IsGroundReady = true };
        var macroController = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroController);
        var condition = new MutableConditionStub();
        condition.SetFlag(ConditionFlag.InCombat, inCombat);
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(navigation, patch);
        var floor = new DynamicFloorGrid();
        floor.SetAnchorCenteredAt(playerXZ, playerPosition.Y);
        Assert.True(floor.SetCellState(playerXZ, DynamicFloorCellState.Blocked));
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: floor);
        Assert.False(domain.ContainsWalkable(playerXZ, 0f));

        var microSource = new StubMicroSource();
        var macroSource = new StubMacroSource
        {
            LatestMacroRequest = new MacroMovementRequest(
                IsActive: hasMacro,
                Destination3D: destPosition,
                StopDistanceYalms: 0.5f,
                TravelMode: useSetPos ? MacroTravelMode.SetPosTeleport : MacroTravelMode.NavexPath)
        };
        using var service = new MovementService(
            config, arbiter, sampler, microSource, macroSource, new MockMemApiDuty(world),
            macroController, host.ObjectTable, world.Clock, navigation: navigation, condition: condition);

        var perception = new PerceptionFrameSnapshot
        {
            IsFrameExecutable = true,
            InCombat = inCombat,
            NowSec = 1.0f,
            PlayerPos3D = playerPosition,
            PlayerXZ = playerXZ
        };
        var objective = new CombatObjectiveFrameOutput
        {
            IsTurretMode = true,
            PlayerState = new SolverPlayerState { Position = playerXZ }
        };
        var solveOut = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                PlanNeedsMove = true,
                NeedsMove = true,
                MovePermittedNow = false,
                NextWaypoint = playerXZ + new Vector2(0f, 1.5f),
                Tier = SolveTier.L0Analytic
            }
        };
        var budget = LatencyBudgetModel.Default;
        var gate = new GuardGateOutput();
        var actuation = new MechanicsActuationOutput();

        microSource.LatestMicroRequest = WalkAndFacingArbiterSystem.BuildMicroRequest(
            in perception, in objective, in solveOut, in domain,
            [], [], in budget, in gate, in actuation,
            controlMove: true, takeoverActive: false,
            hasActiveHazardOrBranch: false, hasActiveBranchMask: false,
            mobilityRequestedPreFacing: false, holdPositionForPreFacing: false,
            effectiveLockedFacingRad: null, safetyMarginYalms: 0.25f);

        Assert.Equal(
            inCombat ? MicroFloorConstraint.CombatNavexOnly : MicroFloorConstraint.RequireVerifiedPath,
            microSource.LatestMicroRequest.FloorConstraint);
        Assert.False(microSource.LatestMicroRequest.HoldPosition);
        Assert.False(microSource.LatestMicroRequest.HasActiveHazard);

        world.Advance(200);
        service.OnFrameworkUpdate();

        if (mode is "macro_navex" or "macro_setpos")
        {
            Assert.Equal(MovementOwner.MacroNavex, service.CurrentOwner);
            Assert.True(useSetPos ? arbiter.WasMacroTeleportedLastFrame : movement.IsOverrideActive);
        }
        else
        {
            Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
            Assert.False(movement.IsOverrideActive);
        }
    }

    private sealed class TrackingAsyncNavStub : IMemApiNavigation
    {
        private readonly Dictionary<ulong, NavigationPlanInfo> _plans = [];
        private ulong _nextId = 1UL;

        public bool FailNextPlanCreateWithZero { get; set; }
        public Vector3? RejectedDestination { get; set; }
        public Func<Vector3, Vector3?>? GroundNearestPoint { get; set; }
        public Func<Vector3, Vector3, bool>? GroundConnected { get; set; }
        public int PlanCreateCount { get; private set; }
        public int PlanCancelCount { get; private set; }
        public int PlanReleaseCount { get; private set; }

        public bool IsAvailable => true;
        public long SessionEpoch => 1L;
        public bool IsGroundReady => true;
        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => true;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => GroundNearestPoint?.Invoke(point);
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => GroundConnected?.Invoke(from, to) ?? true;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => true;

        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f)
        {
            PlanCreateCount++;
            if (FailNextPlanCreateWithZero || to == RejectedDestination)
                return 0UL;

            var id = _nextId++;
            _plans[id] = new NavigationPlanInfo(NavigationPlanState.Planning, 0, 0, 0, 0, to, Array.Empty<Vector3>());
            return id;
        }

        public void CompletePlan(ulong planId, IReadOnlyList<Vector3> waypoints)
        {
            if (_plans.TryGetValue(planId, out var existing))
            {
                _plans[planId] = existing with
                {
                    State = NavigationPlanState.Ready,
                    TotalSteps = waypoints.Count,
                    Waypoints = waypoints
                };
            }
        }

        public void FailPlan(ulong planId) => _plans[planId] = _plans[planId] with { State = NavigationPlanState.PlanFailed };

        public bool PlanCancel(ulong planId)
        {
            PlanCancelCount++;
            return _plans.ContainsKey(planId);
        }

        public NavigationPlanInfo? PlanGetInfo(ulong planId) =>
            _plans.TryGetValue(planId, out var info) ? info : null;

        public void PlanRelease(ulong planId)
        {
            PlanReleaseCount++;
            _plans.Remove(planId);
        }
    }
}
