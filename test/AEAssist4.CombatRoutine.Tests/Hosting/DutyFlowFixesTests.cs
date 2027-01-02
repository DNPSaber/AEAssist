using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>副本流程引擎、卡死看门狗、校验器、宿主感知与全部 49 份流程数据的回归测试。</summary>
public sealed class DutyFlowFixesTests
{
    private sealed class RecordingFlowPort : IDutyFlowPort
    {
        public List<ulong> InteractedIds { get; } = [];
        public List<(int Index, string Id, string Reason)> SkippedNodes { get; } = [];
        public List<(bool Active, bool SuspendAutoTarget)> CombatStateChanges { get; } = [];
        public Func<ulong, uint, DutyInteractableKind, DutyFlowPortResult>? OnInteract { get; set; }

        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractedIds.Add(gameObjectId);
            return OnInteract?.Invoke(gameObjectId, dataId, kind) ?? DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;

        public void SetCombatActive(bool active, bool suspendAutoTarget) =>
            CombatStateChanges.Add((active, suspendAutoTarget));

        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;

        public void OnNodeSkipped(int nodeIndex, string nodeId, DutyFlowNodeKind kind, string reason) =>
            SkippedNodes.Add((nodeIndex, nodeId, reason));
    }

    private static DutyFlowEngine StartEngine(RecordingFlowPort port, Vector3 initialPos, DutyFlowRoleCategory role = DutyFlowRoleCategory.Caster, params DutyFlowNode[] nodes)
    {
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1208u,
            DutyKey = "test_1208",
            Nodes = [.. nodes]
        };
        var res = engine.Start(doc, role, initialPos, nowSec: 0f);
        Assert.True(res.IsValid, string.Join("; ", res.Issues.Select(i => i.Message)));
        return engine;
    }

    [Fact]
    public void WalkThroughTransitionCompletesImmediatelyWhenEarlyWarpLandsAtExpectedDestination()
    {
        var port = new RecordingFlowPort();
        var warp = new DutyFlowNode
        {
            Id = "lgb_warp_3",
            Kind = DutyFlowNodeKind.Transition,
            Position = new DutyFlowVector3(30f, 308f, 168.806f),
            ToleranceYalms = 2f,
            DataId = 0u,
            ExpectedDestination = new DutyFlowVector3(-179.8f, -504f, -3.4f),
            TransitionMinDisplacementYalms = 12f,
            TransitionTimeoutSec = 20f
        };
        var next = new DutyFlowNode
        {
            Id = "lift_4",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = new DutyFlowVector3(-169.218f, -504f, 16.498f)
        };

        var engine = StartEngine(port, new Vector3(24.6f, 302f, 109.6f), DutyFlowRoleCategory.Caster, warp, next);

        // 接近传送点途中（距传送中心 4y，尚未进入 2y 容差）。
        var approach = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(30f, 308f, 164.8f)
        });
        Assert.Equal("lgb_warp_3", approach.NodeId);
        Assert.True(approach.MoveRequest.IsActive);
        // 无 DataId 步行踩点转场要求逼近中心（stopDist <= 0.5 * 0.8 = 0.4y）。
        Assert.True(approach.MoveRequest.StopDistanceYalms <= 0.5f);

        // 提前触发过图读条。
        var loading = engine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            IsBetweenAreas = true,
            PlayerPosition = new Vector3(30f, 308f, 164.8f)
        });
        Assert.False(loading.MoveRequest.IsActive);

        // 落地在预期落点 0.42y 处：必须立即推进到下一节点，绝不反向寻路回 (30, 308, 168.8)。
        var landed = engine.Tick(new DutyFlowContext
        {
            NowSec = 5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            IsBetweenAreas = false,
            PlayerPosition = new Vector3(-179.5f, -504f, -3.1f)
        });
        Assert.Equal("lift_4", landed.NodeId);
        Assert.Equal(DutyFlowState.RunningNode, landed.State);
    }

    [Fact]
    public void StuckWatchdogAbortsMonotonicallyDespiteRepeatedMicroDeflectSidewaysNudges()
    {
        var watchdog = new StuckWatchdog(StuckWatchdogConfig.Default);
        var target = new Vector3(100f, 0f, 0f);
        var pos = new Vector3(0f, 0f, 0f);

        Assert.Equal(StuckRecoveryStage.Normal, watchdog.Evaluate(pos, target - pos, true, nowSec: 0f).Stage);

        // 模拟 3s 触发微偏后角色每 3.5s 侧移 0.6y（>= MinProgressYalms=0.45y），但始终没有真正靠近目标。
        var sawDeflect = false;
        var sawReplan = false;
        var sawAbort = false;
        var sign = 1f;

        for (var t = 1f; t <= 185f; t += 1f)
        {
            var dec = watchdog.Evaluate(pos, target - pos, true, nowSec: t);
            if (dec.Stage == StuckRecoveryStage.MicroDeflect)
            {
                sawDeflect = true;
                // 侧移 0.6y（横向垂直于目标方向），不会缩短到目标的净距离。
                pos = new Vector3(pos.X, 0f, sign * 0.6f);
                sign = -sign;
            }
            else if (dec.Stage == StuckRecoveryStage.NavexReplan)
            {
                sawReplan = true;
            }
            else if (dec.Stage == StuckRecoveryStage.AbortAndRequeue)
            {
                sawAbort = true;
                Assert.True(dec.ShouldAbortDuty);
                Assert.True(dec.StuckDurationSec >= 180f);
                break;
            }
        }

        Assert.True(sawDeflect);
        Assert.True(sawReplan);
        Assert.True(sawAbort);
    }

    [Fact]
    public void StuckWatchdogResetsCleanlyWhenMakingGenuineProgressTowardTarget()
    {
        var watchdog = new StuckWatchdog(StuckWatchdogConfig.Default);
        var target = new Vector3(100f, 0f, 0f);

        for (var t = 0f; t <= 20f; t += 1f)
        {
            var pos = new Vector3(t * 2f, 0f, 0f);
            var dec = watchdog.Evaluate(pos, target - pos, true, nowSec: t);
            Assert.Equal(StuckRecoveryStage.Normal, dec.Stage);
            Assert.False(dec.ShouldAbortDuty);
        }
    }

    [Fact]
    public void StuckWatchdogStaysNormalDuringSmoothCurvedCorridorDetourAndEmitsCornerEscapeBurstOnReplan()
    {
        var watchdog = new StuckWatchdog(StuckWatchdogConfig.Default);
        var target = new Vector3(0f, 0f, 0f);
        const float radius = 30f;

        // 沿半径 30y 的圆弧绕走廊平滑推进 12s（到目标直线距离恒定 30y，但每步物理位移 1.5y >= 0.45y）：
        // 必须始终保持 Normal，不得误触发 MicroDeflect 把角色推向墙角。
        for (var i = 0; i <= 24; i++)
        {
            var t = i * 0.5f;
            var angle = i * 0.05f; // 每 0.5s 弧长 1.5y（3 y/s）
            var pos = new Vector3(MathF.Cos(angle) * radius, 0f, MathF.Sin(angle) * radius);
            var dec = watchdog.Evaluate(pos, target - pos, true, nowSec: t);
            Assert.Equal(StuckRecoveryStage.Normal, dec.Stage);
            Assert.False(dec.ShouldDeflect);
            Assert.False(dec.ShouldReplan);
            Assert.False(dec.ShouldAbortDuty);
        }

        // 原地卡在墙角凸缘：3s 进 MicroDeflect，7s 进 NavexReplan 且在重算起 1.2s 内产出微偏+跳跃脱离脉冲，随后停止微偏。
        var trapped = new StuckWatchdog(StuckWatchdogConfig.Default);
        var stuckPos = new Vector3(0f, 0f, 0f);
        var stuckTarget = new Vector3(50f, 0f, 0f);
        Assert.Equal(StuckRecoveryStage.Normal, trapped.Evaluate(stuckPos, stuckTarget - stuckPos, true, nowSec: 0f).Stage);

        var dDeflect = trapped.Evaluate(stuckPos, stuckTarget - stuckPos, true, nowSec: 3.1f);
        Assert.Equal(StuckRecoveryStage.MicroDeflect, dDeflect.Stage);
        Assert.True(dDeflect.ShouldDeflect);

        var dReplanStart = trapped.Evaluate(stuckPos, stuckTarget - stuckPos, true, nowSec: 7.2f);
        Assert.Equal(StuckRecoveryStage.NavexReplan, dReplanStart.Stage);
        Assert.True(dReplanStart.ShouldReplan);
        Assert.True(dReplanStart.ShouldDeflect);
        Assert.True(dReplanStart.ShouldJump);

        var dReplanMidBurst = trapped.Evaluate(stuckPos, stuckTarget - stuckPos, true, nowSec: 8.0f);
        Assert.Equal(StuckRecoveryStage.NavexReplan, dReplanMidBurst.Stage);
        Assert.False(dReplanMidBurst.ShouldReplan);
        Assert.True(dReplanMidBurst.ShouldDeflect);

        var dReplanPostBurst = trapped.Evaluate(stuckPos, stuckTarget - stuckPos, true, nowSec: 8.6f);
        Assert.Equal(StuckRecoveryStage.NavexReplan, dReplanPostBurst.Stage);
        Assert.False(dReplanPostBurst.ShouldReplan);
        Assert.False(dReplanPostBurst.ShouldDeflect);
        Assert.False(dReplanPostBurst.ShouldJump);
    }

    [Fact]
    public void ExecuteInteractableWaitsForQuarterSecondStopSettleAfterWalkingIntoRange()
    {
        var port = new RecordingFlowPort();
        var lift = new DutyFlowNode
        {
            Id = "lift_4",
            Kind = DutyFlowNodeKind.Interactable,
            InteractableKind = DutyInteractableKind.Portal,
            DataId = 2013731u,
            Position = new DutyFlowVector3(20f, -504f, 0f),
            MaxInteractDistanceYalms = 3.5f,
            ExpectedDestination = new DutyFlowVector3(20f, -480f, 0f),
            TransitionMinDisplacementYalms = 10f
        };
        var next = new DutyFlowNode { Id = "pull_5", Position = new DutyFlowVector3(40f, -480f, 0f) };
        var liftActor = new DutyFlowActor
        {
            GameObjectId = 901UL,
            DataId = 2013731u,
            Kind = DutyFlowActorKind.Interactable,
            Position = new Vector3(20f, -504f, 0f),
            IsInteractable = true
        };

        var engine = StartEngine(port, new Vector3(0f, -504f, 0f), DutyFlowRoleCategory.Caster, lift, next);

        // 1. 仍在交互距离外：发出移动请求，不调用交互。
        var approach = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.0f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(10f, -504f, 0f), NearbyActors = new[] { liftActor }
        });
        Assert.True(approach.MoveRequest.IsActive);
        Assert.Empty(port.InteractedIds);

        // 2. 刚走入交互距离（t=2.00s）：先停步（MoveRequest.None）进入 0.25s 静置窗，绝不立刻交互。
        var arrived = engine.Tick(new DutyFlowContext
        {
            NowSec = 2.00f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(18f, -504f, 0f), NearbyActors = new[] { liftActor }
        });
        Assert.False(arrived.MoveRequest.IsActive);
        Assert.Equal(DutyFlowState.Interacting, arrived.State);
        Assert.Empty(port.InteractedIds);

        // 3. 静置窗未满（t=2.20s < 2.25s）：保持停步不交互。
        var settling = engine.Tick(new DutyFlowContext
        {
            NowSec = 2.20f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(18f, -504f, 0f), NearbyActors = new[] { liftActor }
        });
        Assert.False(settling.MoveRequest.IsActive);
        Assert.Empty(port.InteractedIds);

        // 4. 满 0.25s 静置窗（t=2.25s）：提交交互。
        var interact = engine.Tick(new DutyFlowContext
        {
            NowSec = 2.25f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(18f, -504f, 0f), NearbyActors = new[] { liftActor }
        });
        Assert.Single(port.InteractedIds);
        Assert.Equal(901UL, port.InteractedIds[0]);
        Assert.Equal(DutyFlowState.WaitingTransition, interact.State);
    }

    [Fact]
    public void MovementArbiterRotatesOppositeMacroDeflectRelativeToNextNavexWaypoint()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var nav = new CornerDetourNavigationStub(nextWaypoint: new Vector3(0f, 0f, 10f), destination: new Vector3(20f, 0f, -15f));
        var arbiter = new MovementArbiter(movement, nav);

        // 直线微偏指向 -Z（与下一 Navex 路点 +Z 夹角 > 90°，点积 < 0，会把角色推向墙角）：
        // 仲裁器必须改为相对下一路点 (+Z) 偏转 ±35°，确保最终方向朝向下一路点前半球（Z > 0）。
        var oppositeDeflect = Vector3.Normalize(new Vector3(0.4f, 0f, -1.0f));
        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(20f, 0f, -15f),
            StopDistanceYalms: 1.0f,
            DeflectDirection3D: oppositeDeflect);

        var decision = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macro, nowSec: 1.0f);
        Assert.Equal(MovementOwner.MacroNavex, decision.Owner);
        Assert.True(movement.DesiredDirection.HasValue);
        var applied = movement.DesiredDirection.Value;
        Assert.True(applied.Z > 0.7f, $"Expected deflected direction toward +Z waypoint, got {applied}");
        Assert.True(applied.X > 0.4f, $"Expected preserved +X side sign relative to +Z waypoint, got {applied}");
    }

    private sealed class CornerDetourNavigationStub(Vector3 nextWaypoint, Vector3 destination) : IMemApiNavigation
    {
        private ulong _planId;
        public bool IsAvailable => true;
        public long SessionEpoch => 1L;
        public bool IsGroundReady => true;
        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => true;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => point;
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => true;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => true;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) => ++_planId;
        public bool PlanCancel(ulong planId) => true;
        public NavigationPlanInfo? PlanGetInfo(ulong planId) =>
            new(NavigationPlanState.Ready, 0, 0, 2, 0, destination, [nextWaypoint, destination]);
        public void PlanRelease(ulong planId) { }
    }

    [Fact]
    public void BossArenaWithZeroBossDataIdWalksIntoRectArenaWhenPulledEarlyAndRespectsTrueRectBounds()
    {
        var port = new RecordingFlowPort();
        // 宽 30（X: -30..30）、深 10（Z: -10..10）的非正方形矩形，旋转 0。
        var boss = new DutyFlowNode
        {
            Id = "boss_rect",
            Kind = DutyFlowNodeKind.BossArena,
            PrimaryBossDataId = 0u,
            Position = new DutyFlowVector3(0f, 1f, 0f),
            ToleranceYalms = 3f,
            WaitForParty = false,
            ArenaBounds = new DutyFlowArenaBounds
            {
                Shape = DutyArenaShape.Rect,
                Center = new DutyFlowVector3(0f, 1f, 0f),
                HalfWidth = 30f,
                HalfDepth = 10f,
                RotationRad = 0f
            }
        };
        var next = new DutyFlowNode { Id = "after", Position = new DutyFlowVector3(0f, 1f, -30f) };
        var engine = StartEngine(port, new Vector3(0f, 1f, 25f), DutyFlowRoleCategory.Caster, boss, next);

        // 在场地外（Z=25 > HalfDepth=10）提前进战：即使 PrimaryBossDataId == 0，也必须继续走入场地。
        var outside = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            PlayerPosition = new Vector3(0f, 1f, 25f)
        });
        Assert.True(outside.MoveRequest.IsActive);
        Assert.Equal(new Vector3(0f, 1f, 0f), outside.MoveRequest.TargetPosition);
        Assert.True(outside.CombatAnchor.IsActive);
        Assert.True(outside.CombatAnchor.IsBossArena);
        Assert.False(outside.CombatAnchor.IsInsideBossArena);

        // 在矩形宽边内（X=25 <= HalfWidth=30, Z=0 <= HalfDepth=10；旧内切圆 r=10 会误判为场外！）。
        var insideRect = engine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            PlayerPosition = new Vector3(25f, 1f, 0f)
        });
        Assert.False(insideRect.MoveRequest.IsActive);
        Assert.Equal(DutyFlowState.CombatHold, insideRect.State);
        Assert.True(insideRect.CombatAnchor.IsActive);
        Assert.True(insideRect.CombatAnchor.IsBossArena);
        Assert.True(insideRect.CombatAnchor.IsInsideBossArena);

        // 脱战后确认 Boss 击杀并推进到下一节点。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = false,
            PlayerPosition = new Vector3(25f, 1f, 0f)
        });
        var afterKill = engine.Tick(new DutyFlowContext
        {
            NowSec = 6.5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = false,
            PlayerPosition = new Vector3(25f, 1f, 0f)
        });
        Assert.Equal("after", afterKill.NodeId);
    }

    [Fact]
    public void CrossFloorDeathRecoveryReanchorsToSameFloorNodeInsteadOfWalkingAcrossDisconnectedMaps()
    {
        var port = new RecordingFlowPort();
        var startPull = new DutyFlowNode { Id = "start_f1", Position = new DutyFlowVector3(0f, 302f, 0f) };
        var warp = new DutyFlowNode
        {
            Id = "warp_to_f2",
            Kind = DutyFlowNodeKind.Transition,
            Position = new DutyFlowVector3(20f, 302f, 0f),
            ExpectedDestination = new DutyFlowVector3(-170f, -504f, 0f)
        };
        var f2Boss = new DutyFlowNode
        {
            Id = "f2_boss",
            Kind = DutyFlowNodeKind.BossArena,
            PrimaryBossDataId = 0u,
            Position = new DutyFlowVector3(-170f, -504f, 20f),
            WaitForParty = false
        };

        var engine = StartEngine(port, new Vector3(-170f, -504f, 20f), DutyFlowRoleCategory.Melee, startPull, warp, f2Boss);
        Assert.True(engine.JumpToNode(2, new Vector3(-170f, -504f, 20f), nowSec: 0f));

        // 到达 f2_boss 锚点后阵亡并复活回起点楼层（Y=302）。
        engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-170f, -504f, 20f)
        });
        engine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsDead = true,
            PlayerPosition = new Vector3(-170f, -504f, 20f)
        });
        var revived = engine.Tick(new DutyFlowContext
        {
            NowSec = 5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, IsDead = false,
            PlayerPosition = new Vector3(18f, 302f, 0f)
        });

        // 不应把目标指向 Y=-504 的旧锚点，而应重锚到 Y=302 的同层节点。
        Assert.True(revived.NodeIndex < 2);
        Assert.True(MathF.Abs(revived.MoveRequest.TargetPosition.Y - 302f) <= 5f || !revived.MoveRequest.IsActive);
    }

    [Fact]
    public void MissingChestIsSkippedInsteadOfFailingTheDuty()
    {
        var port = new RecordingFlowPort();
        var chest = new DutyFlowNode
        {
            Id = "chest_8",
            Kind = DutyFlowNodeKind.Interactable,
            InteractableKind = DutyInteractableKind.Chest,
            DataId = 0u,
            Position = new DutyFlowVector3(1f, 1f, 0f),
            InteractTimeoutSec = 15f
        };
        var next = new DutyFlowNode { Id = "pull_9", Position = new DutyFlowVector3(20f, 1f, 0f) };
        var engine = StartEngine(port, new Vector3(1f, 1f, 0f), DutyFlowRoleCategory.Caster, chest, next);

        DutyFlowStepResult step = default;
        for (var t = 1f; t <= 8f; t += 1f)
        {
            step = engine.Tick(new DutyFlowContext
            {
                NowSec = t, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
                PlayerPosition = new Vector3(1f, 1f, 0f)
            });
            if (step.NodeId == "pull_9")
                break;
        }

        Assert.Equal("pull_9", step.NodeId);
        Assert.NotEqual(DutyFlowState.Failed, engine.State);
        Assert.Single(port.SkippedNodes);
        Assert.Equal("chest_8", port.SkippedNodes[0].Id);
    }

    [Fact]
    public void PortalInteractableWaitsForDisplacementInsteadOfAdvancingPrematurely()
    {
        var port = new RecordingFlowPort();
        var portal = new DutyFlowNode
        {
            Id = "portal_1",
            Kind = DutyFlowNodeKind.Interactable,
            InteractableKind = DutyInteractableKind.Portal,
            DataId = 2011290u,
            Position = new DutyFlowVector3(1f, 8.5f, 62f),
            ExpectedDestination = new DutyFlowVector3(-180f, -220f, -150f),
            TransitionMinDisplacementYalms = 12f,
            TransitionTimeoutSec = 20f
        };
        var next = new DutyFlowNode { Id = "after_portal", Position = new DutyFlowVector3(-175f, -220f, -145f) };
        var portalActor = new DutyFlowActor
        {
            GameObjectId = 800UL, DataId = 2011290u, Kind = DutyFlowActorKind.Interactable,
            Position = new Vector3(1f, 8.5f, 62f), IsInteractable = true
        };

        var engine = StartEngine(port, new Vector3(1f, 8.5f, 62f), DutyFlowRoleCategory.Melee, portal, next);

        // 交互后即使传送门物件暂时不可见，但角色还在原位：不能提前推进。
        var submitted = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(1f, 8.5f, 62f), NearbyActors = new[] { portalActor }
        });
        Assert.Equal("portal_1", submitted.NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, submitted.State);

        var stillOrigin = engine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(1f, 8.5f, 62f)
        });
        Assert.Equal("portal_1", stillOrigin.NodeId);

        // 传送落地到预期落点后推进。
        var arrived = engine.Tick(new DutyFlowContext
        {
            NowSec = 4f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-179.5f, -220f, -149.8f)
        });
        Assert.Equal("after_portal", arrived.NodeId);
    }

    [Fact]
    public void PartyCombatWithoutLocalInCombatEntersCombatHoldAndEmitsCombatAnchor()
    {
        var port = new RecordingFlowPort();
        var pull = new DutyFlowNode
        {
            Id = "pull_1",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = new DutyFlowVector3(25f, 1f, 0f),
            ClearRadiusYalms = 18f,
            PullPolicy = DutyPullPolicy.NpcTankLead
        };
        var next = new DutyFlowNode { Id = "pull_2", Position = new DutyFlowVector3(60f, 1f, 0f) };
        var engine = StartEngine(port, new Vector3(0f, 1f, 0f), DutyFlowRoleCategory.Caster, pull, next);

        // NPC 坦克冲到前面开怪，敌人已 InCombat 且锁定 NPC 坦克，但本地玩家 InCombat 仍为 false。
        var npcTank = new DutyFlowActor
        {
            GameObjectId = 200UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Tank,
            IsNpcBuddy = true, Position = new Vector3(24f, 1f, 0f), InCombat = true
        };
        var mob = new DutyFlowActor
        {
            GameObjectId = 300UL, DataId = 17365u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            Position = new Vector3(26f, 1f, 0f), InCombat = true, CurrentTargetObjectId = 200UL
        };

        var step = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            InCombat = false,
            PlayerGameObjectId = 100UL,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerPosition = new Vector3(0f, 1f, 0f),
            PartyActors = new[] { npcTank },
            NearbyActors = new[] { mob }
        });

        Assert.Equal(DutyFlowState.CombatHold, step.State);
        Assert.True(step.CombatAnchor.IsActive);
        Assert.True(step.CombatAnchor.IsNonBossCombatHold);
        Assert.False(step.CombatAnchor.IsBossArena);
        Assert.Equal(new Vector3(25f, 1f, 0f), step.CombatAnchor.AnchorPosition);
        Assert.True(step.CombatAnchor.LeashRadiusYalms >= 25f);
        Assert.Equal(DutyPullPolicy.NpcTankLead, step.CombatAnchor.PullPolicy);
    }

    [Fact]
    public void PullAnchorInCombatHoldEmitsNonBossCombatHoldEvenWhenEncounterInBossBattleIsTrue()
    {
        var port = new RecordingFlowPort();
        var pull2 = new DutyFlowNode
        {
            Id = "pull_2",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = new DutyFlowVector3(24.575f, 302f, 109.58f),
            ClearRadiusYalms = 25f,
            PullPolicy = DutyPullPolicy.NpcTankLead
        };
        var next = new DutyFlowNode { Id = "lgb_warp_3", Position = new DutyFlowVector3(30f, 308f, 168.8f) };
        var engine = StartEngine(port, new Vector3(27.97f, 302f, 70.17f), DutyFlowRoleCategory.Caster, pull2, next);

        // 真机 T1208 pull_2 复现：角色距 pull_2 锚点 39.55y 提前进战，且 EncounterInBossBattle 为 true（如精英怪/回退判定）。
        var step = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1208u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = true,
            EncounterInBossBattle = true,
            PlayerGameObjectId = 100UL,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerPosition = new Vector3(27.97f, 302f, 70.17f)
        });

        Assert.Equal(DutyFlowState.CombatHold, step.State);
        Assert.True(step.CombatAnchor.IsActive);
        Assert.True(step.CombatAnchor.IsNonBossCombatHold);
        Assert.False(step.CombatAnchor.IsBossArena);
        Assert.Equal(new Vector3(24.575f, 302f, 109.58f), step.CombatAnchor.AnchorPosition);
    }

    [Fact]
    public void DutyFlowDebugStateProviderProjectsCombatAnchorAndCombatPositioningAsValidJson()
    {
        using var flowsDir = new TemporaryDirectory();
        {
            File.WriteAllText(Path.Combine(flowsDir.Path, "1208.flow.json"), """
                {
                  "schemaVersion": 1, "territoryId": 1208, "contentFinderConditionId": 825, "dutyKey": "d05origenics",
                  "minLevel": 99, "partySize": 4,
                  "nodes": [
                    { "id": "pull_2", "kind": "PullAnchor", "position": { "x": 24.575, "y": 302, "z": 109.58 }, "clearRadiusYalms": 25 }
                  ]
                }
                """);

            var world = new SimulatedCombatWorld();
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            AEAssist4.Framework.Di.ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            config.DutyFlow.CustomFlowsDirectory = flowsDir.Path;
            config.DutyFlow.EnableNonBossCombatMovement = true;
            services.AddSingleton(config);
            using var provider = services.BuildServiceProvider();

            var routine = provider.GetRequiredService<CombatRoutineService>();
            var duty = provider.GetRequiredService<DutyFlowService>();
            var movement = provider.GetRequiredService<MovementService>();
            var debugProvider = provider.GetServices<IDebugStateProvider>()
                .Single(p => p.Sections.Any(s => s.Name == DutyFlowDebugStateProvider.SectionName));

            world.SetHeader(1208u, 1);
            world.SetPlayer(world.Player with
            {
                Job = JobId.Summoner,
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(27.97f, 302f, 70.17f)
            });
            world.SetEncounter(default(EncounterSnapshot) with
            {
                TerritoryId = 1208u,
                InCombat = true,
                InBossBattle = true,
                IsPvp = false,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true
            });

            duty.StartCycle();
            for (var i = 0; i < 3; i++)
            {
                world.Advance(50);
                routine.ProcessFrame(
                    provider.GetRequiredService<CombatRoutineHotkeys>(),
                    provider.GetRequiredService<TimelineInterpreter>(),
                    provider.GetRequiredService<IBindingDispatcher>());
                ((IFrameworkUpdate)duty).OnFrameworkUpdate();
                ((IFrameworkUpdate)movement).OnFrameworkUpdate();
            }

            var root = new JsonObject();
            Assert.True(debugProvider.Project(DutyFlowDebugStateProvider.SectionName, root, DebugProjectionLimits.Default));

            var anchorNode = Assert.IsType<JsonObject>(root["combatAnchor"]);
            Assert.True(anchorNode["isActive"]!.GetValue<bool>());
            Assert.True(anchorNode["isNonBossCombatHold"]!.GetValue<bool>());
            Assert.False(anchorNode["isBossArena"]!.GetValue<bool>());

            var cpNode = Assert.IsType<JsonObject>(root["combatPositioning"]);
            Assert.True(cpNode["available"]!.GetValue<bool>());
            Assert.True(cpNode["enabled"]!.GetValue<bool>());
            Assert.Equal("MagicDps", cpNode["effectiveRole"]!.GetValue<string>());
            Assert.Equal("NoTargetNoNpcTank", cpNode["skipReason"]!.GetValue<string>());
            // NaN 目标距离必须安全投影为 null，而不是触发序列化异常。
            Assert.Null(cpNode["targetDistanceYalms"]);

            var json = root.ToJsonString();
            Assert.Contains("\"combatAnchor\"", json, StringComparison.Ordinal);
            Assert.Contains("\"combatPositioning\"", json, StringComparison.Ordinal);
            Assert.DoesNotContain("NaN", json, StringComparison.Ordinal);
            Assert.DoesNotContain("Infinity", json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void NeedsHealerWaitExcludesLocalPlayerWhenPlayerIsHealerAndSkipsPassedWaypoints()
    {
        var port = new RecordingFlowPort();
        var pull = new DutyFlowNode
        {
            Id = "pull_wp",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = new DutyFlowVector3(40f, 1f, 0f),
            Waypoints = [new DutyFlowVector3(10f, 1f, 0f)]
        };
        var engine = StartEngine(port, new Vector3(25f, 1f, 0f), DutyFlowRoleCategory.Healer, pull);

        // 本地玩家自己是低蓝治疗且位于 wp[0](10) 与 pos(40) 之间的 x=25：不应等自己回蓝，且应跳过已越过的 wp[0] 直奔 x=40。
        var selfHealer = new DutyFlowActor
        {
            GameObjectId = 100UL, Kind = DutyFlowActorKind.Player, Role = DutyFlowRoleCategory.Healer,
            Position = new Vector3(25f, 1f, 0f), MpRatio = 0.05f
        };
        var step = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerGameObjectId = 100UL,
            PlayerRole = DutyFlowRoleCategory.Healer,
            PlayerPosition = new Vector3(25f, 1f, 0f),
            PartyActors = new[] { selfHealer }
        });

        Assert.True(step.MoveRequest.IsActive);
        Assert.Equal(new Vector3(40f, 1f, 0f), step.MoveRequest.TargetPosition);
    }

    [Fact]
    public void ValidatorWarnsOnBacktrackingWaypointAndAll49ShippedFlowsHaveZeroIssues()
    {
        var badDoc = new DutyFlowDocument
        {
            TerritoryId = 1208u,
            DutyKey = "backtrack_test",
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(-78f, -94f, -80f) },
                new DutyFlowNode
                {
                    Id = "n2",
                    Position = new DutyFlowVector3(-113f, -94f, -80f),
                    Waypoints = [new DutyFlowVector3(-15f, -94f, -80f)]
                }
            ]
        };

        var badResult = DutyFlowValidator.Validate(badDoc);
        Assert.True(badResult.IsValid);
        Assert.Contains(badResult.Issues, i => i.Code == "DF_BACKTRACK_WAYPOINT" && i.Severity == DutyFlowValidationSeverity.Warning);

        // 全量校验仓内 76 份真实副本流程文件：0 Error 且 0 Warning。
        var dutiesDir = FindOfficialDutiesDirectory();
        var files = Directory.GetFiles(dutiesDir, "flow.json", SearchOption.AllDirectories);
        Assert.Equal(76, files.Length);

        var allIssues = new List<string>();
        foreach (var file in files)
        {
            var doc = JsonSerializer.Deserialize(File.ReadAllBytes(file), DutyFlowJsonContext.Default.DutyFlowDocument);
            Assert.NotNull(doc);
            var validation = DutyFlowValidator.Validate(doc);
            foreach (var issue in validation.Issues)
                allIssues.Add($"{Path.GetFileName(file)} [{issue.Severity}] {issue.Code} ({issue.NodeId}): {issue.Message}");
        }

        Assert.Empty(allIssues);
    }

    [Fact]
    public void HostSensorSupportsRecordingWhenDisabledAndPortInvokesSuspendAutoTargetCallback()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        var recorder = new DutyFlowRecorder(new AEAssist4.Framework.Services.Clock());
        var sensor = new DutyFlowWorldSensor(config, recorder);

        Assert.False(sensor.RequiresFullFrameSampling);

        recorder.Start(1208u, 825u, "d05origenics", "d05origenics", 99, new Vector3(1f, 2f, 3f));
        Assert.True(sensor.RequiresFullFrameSampling);

        var frame = default(CombatFrame) with
        {
            Header = new CombatFrameHeader(1000L, 1208u, 1),
            Player = new PlayerSnapshot(100UL, JobId.Summoner, 99, new Vector3(1f, 2f, 3f), 0f, 1000, 1000, 10000, 10000, false, false, null, null, false, false, 300UL),
            CurrentTarget = new CurrentTargetSnapshot(300UL),
            Encounter = default(EncounterSnapshot) with { DutyState = DutyState.InProgress, IsDutyStarted = true, InBossBattle = true },
            Entities = new[]
            {
                new EntitySnapshot(300UL, 17365u, CombatEntityCategory.Hostile, new Vector3(10f, 2f, 3f), 1.5f, 0f, null, false, null, null, true, true, false, true, 100, 100, 0, 0, 200UL)
                {
                    IsBoss = true,
                    ObjectKind = EntityObjectKind.BattleNpc
                }
            }
        };

        sensor.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var state));
        Assert.True(state.EncounterInBossBattle);
        Assert.Equal(300UL, state.CurrentTargetObjectId);
        Assert.Equal(1, sensor.Enemies.Length);
        Assert.Equal(1.5f, sensor.Enemies[0].HitboxRadiusYalms);
        Assert.True(sensor.Enemies[0].IsBoss);
        Assert.Equal(200UL, sensor.Enemies[0].CurrentTargetObjectId);

        // 验证 HostDutyFlowPort.SetCombatActive 正确触发 suspendAutoTarget 回调。
        var world = new SimulatedCombatWorld();
        var suspendedEvents = new List<bool>();
        var port = new HostDutyFlowPort(
            new MockMemApiWorldInteraction(world),
            new MockMemApiDutyControl(world),
            new MockMemApiEventDialog(),
            new MockMemApiReturn(),
            onSuspendAutoTargetChanged: suspendedEvents.Add);

        port.SetCombatActive(active: false, suspendAutoTarget: true);
        port.SetCombatActive(active: true, suspendAutoTarget: false);
        Assert.Equal([true, false], suspendedEvents);
    }

    [Fact]
    public void HostServicePreservesMacroRequestAcrossSkippedFrameAndExposesLatestCombatAnchor()
    {
        using var flowsDir = new TemporaryDirectory();
        {
            File.WriteAllText(Path.Combine(flowsDir.Path, "1040.flow.json"), """
                {
                  "schemaVersion": 1, "territoryId": 1040, "contentFinderConditionId": 6, "dutyKey": "test",
                  "minLevel": 28, "partySize": 4,
                  "nodes": [
                    { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 30, "y": 1, "z": 0 }, "clearRadiusYalms": 18 }
                  ]
                }
                """);

            var world = new SimulatedCombatWorld();
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            AEAssist4.Framework.Di.ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            config.DutyFlow.CustomFlowsDirectory = flowsDir.Path;
            services.AddSingleton(config);
            using var provider = services.BuildServiceProvider();

            var routine = provider.GetRequiredService<CombatRoutineService>();
            var duty = provider.GetRequiredService<DutyFlowService>();
            world.SetHeader(1040u, 1);
            world.SetPlayer(world.Player with { PositionYalms = new Vector3(0f, 1f, 0f) });
            world.SetEncounter(default(EncounterSnapshot) with { InCombat = false, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });

            duty.StartCycle();

            // 推两帧进入 RunningDuty 并产出宏观移动请求。
            for (var i = 0; i < 3; i++)
            {
                world.Advance(50);
                routine.ProcessFrame(
                    provider.GetRequiredService<CombatRoutineHotkeys>(),
                    provider.GetRequiredService<TimelineInterpreter>(),
                    provider.GetRequiredService<IBindingDispatcher>());
                ((IFrameworkUpdate)duty).OnFrameworkUpdate();
            }

            Assert.True(duty.LatestMacroRequest.IsActive);

            // 跳过一帧战斗帧采样：直接再调用 OnFrameworkUpdate，LatestMacroRequest 不应被清空。
            ((IFrameworkUpdate)duty).OnFrameworkUpdate();
            Assert.True(duty.LatestMacroRequest.IsActive);

            // 进入战斗后应暴露 LatestCombatAnchor（非 Boss 战斗保持）。
            world.SetEncounter(default(EncounterSnapshot) with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });
            world.Advance(50);
            routine.ProcessFrame(
                provider.GetRequiredService<CombatRoutineHotkeys>(),
                provider.GetRequiredService<TimelineInterpreter>(),
                provider.GetRequiredService<IBindingDispatcher>());
            ((IFrameworkUpdate)duty).OnFrameworkUpdate();

            Assert.True(duty.LatestCombatAnchor.IsActive);
            Assert.True(duty.LatestCombatAnchor.IsNonBossCombatHold);
            Assert.False(duty.LatestMacroRequest.IsActive);
        }
    }

    [Fact]
    public void MechanicsSolveDispatcherAndCoordinatorStayIdleOnBlockedCorridorCellWithoutPreemptingMacroNavex()
    {
        var world = new SimulatedCombatWorld();
        var playerPos3D = new Vector3(-27.0f, 302.0f, 51.3f);
        var playerPosXZ = new Vector2(playerPos3D.X, playerPos3D.Z);
        var dest3D = new Vector3(-15.0f, 302.0f, 47.8f);
        world.SetHeader(1208u, 1);
        world.SetPlayer(world.Player with { PositionYalms = playerPos3D, Job = JobId.Summoner, Level = 100 });
        world.SetEncounter(default(EncounterSnapshot) with { InCombat = false, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });

        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        AEAssist4.Framework.Di.ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = true;
        config.DutyFlow.Enabled = true;
        services.AddSingleton(config);
        using var provider = services.BuildServiceProvider();

        var patch = provider.GetRequiredService<RollingWalkablePatch>();
        patch.HasNavexSupport = true;
        patch.UpdateAnchor(playerPosXZ, sessionEpoch: 1UL);
        patch.ApplyProbeResult(playerPosXZ, isWalkable: false);
        patch.ApplyProbeResult(playerPosXZ + new Vector2(1.5f, 0f), isWalkable: true);
        Assert.Equal(WalkableCellState.Blocked, patch.GetCellState(playerPosXZ));

        // 1. 直接验证 MechanicsSolveDispatcher 在无界走廊、0 危险源、无目标下保持安全空转 L0Stay。
        using var dispatcher = new MechanicsSolveDispatcher(config, StopwatchComputeClock.Shared);
        var arena = ArenaBounds.CreateUnbounded();
        var domain = new WalkableDomain(arena, patch);
        var solverPlayer = new SolverPlayerState { Position = playerPosXZ, MoveSpeedYalmsPerSec = 6.0f };
        var noGoal = GoalSpec.None();
        var result = dispatcher.SolveFrame(
            in domain,
            in arena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            in noGoal,
            in solverPlayer,
            nowSec: 1.0f,
            sampledAtMs: 1000L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: false);
        Assert.Equal(SolveTier.L0Stay, result.Tier);
        Assert.False(result.NeedsMove);
        Assert.Equal(RealtimeGuardReason.IdleSafe, dispatcher.LastGuardReason);

        // 2. 验证 MechanicsCoordinator + MovementArbiter 链路不触发 MicroSolver 抢占，MacroNavex 正常驱动移动。
        var coordinator = provider.GetRequiredService<MechanicsCoordinator>();
        var routine = provider.GetRequiredService<CombatRoutineService>();
        world.Advance(50);
        routine.ProcessFrame(
            provider.GetRequiredService<CombatRoutineHotkeys>(),
            provider.GetRequiredService<TimelineInterpreter>(),
            provider.GetRequiredService<IBindingDispatcher>());
        Assert.False(coordinator.LastTakeoverActive);
        Assert.False(coordinator.LatestMicroRequest.IsActive);

        var movement = new MockMemApiMovement(world);
        var nav = new CornerDetourNavigationStub(nextWaypoint: dest3D, destination: dest3D);
        var arbiter = new MovementArbiter(movement, nav);
        var macro = new MacroMovementRequest(IsActive: true, Destination3D: dest3D, StopDistanceYalms: 2.0f);
        var decision = arbiter.Update(playerPos3D, coordinator.LatestMicroRequest, CombatPositioningRequest.None, in macro, nowSec: 1.0f);
        Assert.Equal(MovementOwner.MacroNavex, decision.Owner);
        Assert.True(decision.LocalMovementActive);
    }

    [Fact]
    public void WorldSensorProjectsInferredDomaCastleNpcTankAsTankRole()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var sensor = new DutyFlowWorldSensor(config);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 1144u, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 1144u,
                InCombat = true,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true,
                IsDungeon = true
            },
            Player = new PlayerSnapshot
            {
                ObjectId = 269439331UL,
                JobId = JobId.Astrologian,
                Role = JobRole.Healer,
                Level = 67,
                PositionYalms = new Vector3(278.5f, 27.0f, -9.3f),
                InCombat = true,
                IsDead = false
            },
            Party = new PartyMemberSnapshot[]
            {
                new(1, 269439331UL, JobId.Astrologian, 67, 10640, 10640, 10000, 10000, false)
                {
                    Role = JobRole.Healer, PositionYalms = new Vector3(278.5f, 27.0f, -9.3f), IsNpcBuddy = false
                },
                new(2, 1073792091UL, JobId.Samurai, 67, 16812, 16812, 0, 0, false)
                {
                    Role = JobRole.MeleeDps, PositionYalms = new Vector3(287.6f, 24.75f, -8.7f), IsNpcBuddy = true
                },
                new(3, 1073792090UL, JobId.Ninja, 67, 12285, 12285, 0, 0, false)
                {
                    Role = JobRole.MeleeDps, PositionYalms = new Vector3(297.4f, 24.75f, -7.7f), IsNpcBuddy = true
                },
                new(4, 1073792089UL, JobId.Samurai, 67, 12285, 12285, 0, 0, false)
                {
                    Role = JobRole.MeleeDps, PositionYalms = new Vector3(297.2f, 24.75f, -7.8f), IsNpcBuddy = true
                }
            }
        };

        sensor.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        var party = sensor.Party.Span;
        Assert.Equal(4, party.Length);
        Assert.Equal(DutyFlowRoleCategory.Healer, party[0].Role);
        Assert.Equal(DutyFlowRoleCategory.Tank, party[1].Role);
        Assert.Equal(DutyFlowRoleCategory.Melee, party[2].Role);
        Assert.Equal(DutyFlowRoleCategory.Melee, party[3].Role);
    }

    private static string FindOfficialDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate data/packs/_official/duties.");
    }
}
