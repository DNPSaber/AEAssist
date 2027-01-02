using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 斜坡直走路径点（项 1）、Mistwake 1314 trans_5 修正与跨层落点判定（项 2）、
/// 地面视线抖动防抖与前向远距平滑切点（项 4）、以及拐角/近距 los_blocked Navex 绕行（项 6）回归测试。
/// </summary>
public sealed class MovementSlopeAndCornerRegressionTests
{
    private static readonly CombatPositioningDutyContext TrashHoldContext = new(
        IsDutyFlowEnabled: true,
        IsActive: true,
        IsNonBossCombatHold: true,
        IsBossArena: false,
        IsInsideBossArena: false,
        AnchorPosition: new Vector3(20f, 0f, 0f),
        LeashRadiusYalms: 30f);

    private static readonly CombatPositioningDutyContext BossArenaContext = new(
        IsDutyFlowEnabled: true,
        IsActive: true,
        IsNonBossCombatHold: false,
        IsBossArena: true,
        IsInsideBossArena: true,
        AnchorPosition: new Vector3(281f, -98f, -285f),
        LeashRadiusYalms: 19.5f);

    [Fact]
    public void NavigationModeDirectWalkFollowsWaypointsSequentiallyWithoutNavexAndRespectsDeflectAndManualOverride()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1314u,
            DutyKey = "slope_direct_test",
            DisplayName = "Slope Direct Walk Test",
            MinLevel = 100,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "slope_1",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(20f, 41.5f, 0f),
                    ToleranceYalms = 1.5f,
                    NavigationMode = DutyFlowNavigationMode.DirectWalk,
                    Waypoints =
                    [
                        new DutyFlowVector3(8f, 45.0f, 2f),
                        new DutyFlowVector3(15f, 43.0f, 0f)
                    ]
                }
            ]
        };

        var port = new TestDutyFlowPort();
        var engine = new DutyFlowEngine(port);
        var startPos = new Vector3(0f, 47.0f, 0f);
        var startRes = engine.Start(doc, DutyFlowRoleCategory.Caster, startPos, nowSec: 0f);
        Assert.True(startRes.IsValid);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = startPos });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        // 1. 起点走向 waypoints[0]：必须启用 BypassNavmesh 且严格零 Navex PlanCreate。
        var step0 = engine.Tick(MakeFlowContext(startPos, nowSec: 0.1f));
        Assert.True(step0.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, step0.MoveRequest.TravelMode);
        Assert.Equal(new Vector3(8f, 45.0f, 2f), step0.MoveRequest.TargetPosition);

        var macro0 = ToMacroRequest(step0.MoveRequest);
        var d0 = arbiter.Update(startPos, MicroMovementRequest.None, in macro0, nowSec: 0.1f);
        Assert.Equal(MovementOwner.MacroNavex, d0.Owner);
        Assert.Equal(MovementLockReason.MacroDirect, arbiter.LastLockReason);
        Assert.True(d0.LocalMovementActive);
        Assert.Equal(0, navigation.PlanCreateCount);

        // 2. 到达 waypoints[0] 后按顺序平滑切往 waypoints[1]，再切往终点，全程零 Navex 调用。
        var atWp0 = new Vector3(8f, 45.0f, 2f);
        var step1 = engine.Tick(MakeFlowContext(atWp0, nowSec: 1.5f));
        Assert.True(step1.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, step1.MoveRequest.TravelMode);
        Assert.Equal(new Vector3(15f, 43.0f, 0f), step1.MoveRequest.TargetPosition);

        var atWp1 = new Vector3(15f, 43.0f, 0f);
        var step2 = engine.Tick(MakeFlowContext(atWp1, nowSec: 3.0f));
        Assert.True(step2.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, step2.MoveRequest.TravelMode);
        Assert.Equal(new Vector3(20f, 41.5f, 0f), step2.MoveRequest.TargetPosition);

        // 3. 直走模式下若卡住触发看门狗微偏（DeflectDirection3D），仲裁器必须改用 MoveInDirection 脱困。
        var deflectMacro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(20f, 41.5f, 0f),
            StopDistanceYalms: 1.0f,
            DeflectDirection3D: new Vector3(0.8f, 0f, 0.6f),
            TravelMode: MacroTravelMode.DirectWalkExplicit);
        var dDeflect = arbiter.Update(atWp1, MicroMovementRequest.None, in deflectMacro, nowSec: 3.1f);
        Assert.Equal(MovementLockReason.MacroDirect, arbiter.LastLockReason);
        Assert.True(dDeflect.LocalMovementActive);
        Assert.Null(movement.DesiredDestination);
        Assert.NotNull(movement.DesiredDirection);
        Assert.Equal(0, navigation.PlanCreateCount);

        // 4. 用户手动输入仍以最高优先级抢占 MacroDirect。
        movement.SimulatedUserManualOverride = true;
        var dManual = arbiter.Update(atWp1, MicroMovementRequest.None, in deflectMacro, nowSec: 3.2f);
        Assert.Equal(MovementOwner.UserManualOverride, dManual.Owner);
        Assert.False(movement.IsOverrideActive);
    }

    [Fact]
    public void AutoNavigationModeDetectsSlopeSegmentsLatchesBypassAndRespectsForcedNavexMode()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1314u,
            DutyKey = "slope_auto_test",
            DisplayName = "Slope Auto Detect Test",
            MinLevel = 100,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "mixed_slope",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(20f, 42.0f, 0f),
                    ToleranceYalms = 1.5f,
                    NavigationMode = DutyFlowNavigationMode.Auto,
                    Waypoints =
                    [
                        // 段 0：(0,48,0) -> (10,48,0) 平地 -> 走 Navex。
                        new DutyFlowVector3(10f, 48.0f, 0f)
                        // 段 1：(10,48,0) -> (20,42,0) 水平 10y 落差 6y（坡度 0.6）-> 自动切直走并锁存至到点。
                    ]
                },
                new DutyFlowNode
                {
                    Id = "forced_navex_slope",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(30f, 36.0f, 0f),
                    ToleranceYalms = 1.5f,
                    NavigationMode = DutyFlowNavigationMode.Navex
                }
            ]
        };

        var engine = new DutyFlowEngine(new TestDutyFlowPort());
        var startPos = new Vector3(0f, 48.0f, 0f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, startPos, nowSec: 0f).IsValid);

        // 平地段：走 Navex（BypassNavmesh == false）。
        var flatStep = engine.Tick(MakeFlowContext(startPos, nowSec: 0.1f));
        Assert.True(flatStep.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.NavexPath, flatStep.MoveRequest.TravelMode);

        // 进入斜坡段：(10,48,0) -> (20,42,0) 自动切直走。
        var slopeStartStep = engine.Tick(MakeFlowContext(new Vector3(10f, 48.0f, 0f), nowSec: 1.0f));
        Assert.True(slopeStartStep.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.AutoSlopeDirect, slopeStartStep.MoveRequest.TravelMode);

        // 接近坡底 (18, 42.8, 0) 时 |ΔY| = 0.8y < 1.5y，仍须锁存 AutoSlopeDirect，绝不在最后 2y 回切 Navex 失败。
        var nearBottomStep = engine.Tick(MakeFlowContext(new Vector3(18f, 42.8f, 0f), nowSec: 2.0f));
        Assert.True(nearBottomStep.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.AutoSlopeDirect, nearBottomStep.MoveRequest.TravelMode);

        // 抵达节点 0 后推进至显式 NavigationMode=Navex 的斜坡节点 1：强制不自动直走。
        var forcedNavexStep = engine.Tick(MakeFlowContext(new Vector3(20f, 42.0f, 0f), nowSec: 3.0f));
        Assert.Equal("forced_navex_slope", forcedNavexStep.NodeId);
        Assert.True(forcedNavexStep.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.NavexPath, forcedNavexStep.MoveRequest.TravelMode);
    }

    [Fact]
    public void ValidatorChecksNavigationModeAndSerializesViaSourceGeneratedContext()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1314u,
            DutyKey = "nav_mode_validate",
            DisplayName = "Nav Mode Validation",
            MinLevel = 100,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "trans_direct",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = new DutyFlowVector3(10f, 42f, 0f),
                    NavigationMode = DutyFlowNavigationMode.DirectWalk,
                    DirectMoveDurationSec = 3f,
                    ExpectedDestination = new DutyFlowVector3(50f, -110f, 0f)
                }
            ]
        };

        var valid = DutyFlowValidator.Validate(doc);
        Assert.True(valid.IsValid);
        Assert.Empty(valid.Issues);

        // 源生成 JSON 序列化往返保持 NavigationMode 字符串枚举。
        var json = JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.Contains("\"DirectWalk\"", json, StringComparison.Ordinal);
        var roundTrip = JsonSerializer.Deserialize(json, DutyFlowJsonContext.Default.DutyFlowDocument)!;
        Assert.Equal(DutyFlowNavigationMode.DirectWalk, roundTrip.Nodes[0].NavigationMode);

        // BypassNavmesh=true 与 NavigationMode=Navex 冲突时发出告警。
        doc.Nodes[0].BypassNavmesh = true;
        doc.Nodes[0].NavigationMode = DutyFlowNavigationMode.Navex;
        var conflict = DutyFlowValidator.Validate(doc);
        Assert.Contains(conflict.Issues, i => i.Code == "DF_CONFLICTING_NAV_MODE");

        // 非法枚举值报错。
        doc.Nodes[0].NavigationMode = (DutyFlowNavigationMode)99;
        var invalid = DutyFlowValidator.Validate(doc);
        Assert.False(invalid.IsValid);
        Assert.Contains(invalid.Issues, i => i.Code == "DF_UNKNOWN_NAV_MODE");
    }

    [Fact]
    public void Flow1314Trans5UsesDirectWalkLoweredSlopeCoordsAndCompletesCrossFloorTransition()
    {
        var path = FindRepoFlowPath("d12mistwake");
        var doc = JsonSerializer.Deserialize(File.ReadAllText(path), DutyFlowJsonContext.Default.DutyFlowDocument)!;
        var validation = DutyFlowValidator.Validate(doc);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        Assert.Empty(validation.Issues);

        var approach = doc.Nodes.Single(n => n.Id == "wp_5_approach");
        Assert.True(approach.Position.Y < 45.0f, $"Expected lowered ramp top Y, got {approach.Position.Y}");

        var trans5Index = doc.Nodes.FindIndex(n => n.Id == "trans_5");
        Assert.True(trans5Index > 0);
        var trans5 = doc.Nodes[trans5Index];
        Assert.Equal(DutyFlowNavigationMode.DirectWalk, trans5.NavigationMode);
        Assert.True(trans5.BypassNavmesh);
        Assert.True(trans5.DirectMoveDurationSec > 0f);
        Assert.NotNull(trans5.ExpectedDestination);
        Assert.InRange(trans5.ExpectedDestination!.Value.Y, -112f, -108f);

        // 模拟实机 trans_5：先直走经过斜坡底部有效网格点 (110.6,42.6,265.5)，再跨副地图落至下层 (101.7,-110.4,-1.1) 并触发 SawBetweenAreas，
        // 必须立刻识别转场完成并推进至 pull_6，绝不再卡在 RunningNode 反向寻路。
        var engine = new DutyFlowEngine(new TestDutyFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, approach.Position.ToVector3(), nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(trans5Index, approach.Position.ToVector3(), nowSec: 0.1f));

        var rampStep = engine.Tick(MakeFlowContext(approach.Position.ToVector3(), nowSec: 0.2f));
        Assert.Equal("trans_5", rampStep.NodeId);
        Assert.True(rampStep.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, rampStep.MoveRequest.TravelMode);
        Assert.Equal(new Vector3(110.6f, 42.6f, 265.5f), rampStep.MoveRequest.TargetPosition);

        var triggerStep = engine.Tick(MakeFlowContext(new Vector3(110.6f, 42.6f, 265.5f), nowSec: 4.5f));
        Assert.Equal("trans_5", triggerStep.NodeId);
        Assert.True(triggerStep.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, triggerStep.MoveRequest.TravelMode);

        // 切图落至下层 (101.7,-110.4,-1.1)（即使偏离旧 pull_6 68y 且当帧 IsBetweenAreas 已为 false）：立刻推进至 pull_6。
        var landedStep = engine.Tick(MakeFlowContext(new Vector3(101.7f, -110.4f, -1.1f), nowSec: 12.0f, sawBetweenAreas: true));
        Assert.Equal("pull_6", landedStep.NodeId);
    }

    [Fact]
    public void SingleFrameGroundLosFlickerInBossArenaDoesNotCauseLosBlockedOrHazardFlapping()
    {
        var controller = new CombatPositioningController();
        var bossPos = new Vector3(281f, -98f, -285f);
        var playerPos = new Vector3(281f, -98f, -268.5f); // 净距 15.5y <= 17y (WithinRange)
        var frame = MakeFrame(
            JobRole.MagicDps,
            playerPos,
            inCombat: true,
            currentTargetId: 8801UL,
            entities: [MakeHostile(8801UL, bossPos, inCombat: true, isBoss: true)],
            jobId: JobId.BlackMage);

        // 场上存在毒云危险区，且 Boss 2 初始视线清晰。
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(281f, -276f), 4.0f, startSec: 0f, endSec: 20f)
        ];

        var r0 = controller.Evaluate(in frame, in BossArenaContext, CombatPositioningRangeFeedback.None, hazards, static (_, _) => true, nowSec: 1.00f);
        Assert.False(r0.IsActive);
        Assert.Equal("WithinRange", controller.LastDiagnostics.SkipReason);

        // 复现 Boss 2 日志 L1948-2052：每 15ms 发生单帧 QueryGroundHasLineOfSight=false 抖动，持续 2 秒。
        // 必须稳定保持 WithinRange，绝不出现 Active(los_blocked) <-> WithinRange/HazardBlocked 高频翻转。
        for (var i = 1; i <= 120; i++)
        {
            var t = 1.00f + (i * 0.015f);
            var rawLosClear = (i % 2) == 0;
            var r = controller.Evaluate(in frame, in BossArenaContext, CombatPositioningRangeFeedback.None, hazards, (_, _) => rawLosClear, nowSec: t);
            Assert.False(r.IsActive, $"Flicker frame {i} (t={t:F3}s) spuriously triggered active={r.IsActive} reason={r.Reason}");
            Assert.Equal("WithinRange", controller.LastDiagnostics.SkipReason);
        }

        // 真实持续视线受阻 >= 0.25s（无危险区阻挡）：正常切入 los_blocked，并在单帧 true 抖动下保持稳定，持续清晰 >= 0.35s 才退出。
        var startBlock = 5.00f;
        var blockStart = controller.Evaluate(in frame, in BossArenaContext, CombatPositioningRangeFeedback.None, default, static (_, _) => false, nowSec: startBlock);
        Assert.False(blockStart.IsActive);
        var beforeDebounce = controller.Evaluate(in frame, in BossArenaContext, CombatPositioningRangeFeedback.None, default, static (_, _) => false, nowSec: startBlock + 0.10f);
        Assert.False(beforeDebounce.IsActive);

        var afterDebounce = controller.Evaluate(in frame, in BossArenaContext, CombatPositioningRangeFeedback.None, default, static (_, _) => false, nowSec: startBlock + 0.26f);
        Assert.True(afterDebounce.IsActive);
        Assert.Equal("los_blocked", afterDebounce.Reason);
        Assert.True(afterDebounce.PreferNavex);

        // 单帧 true 抖动不得立刻取消 los_blocked。
        var singleClearFlicker = controller.Evaluate(in frame, in BossArenaContext, CombatPositioningRangeFeedback.None, default, static (_, _) => true, nowSec: startBlock + 0.30f);
        Assert.True(singleClearFlicker.IsActive);
        Assert.Equal("los_blocked", singleClearFlicker.Reason);

        // 连续清晰 >= 0.35s（从 startBlock + 0.30f 起持续到 startBlock + 0.70f）后退出 los_blocked 回到 WithinRange。
        var sustainedClear = controller.Evaluate(in frame, in BossArenaContext, CombatPositioningRangeFeedback.None, default, static (_, _) => true, nowSec: startBlock + 0.70f);
        Assert.False(sustainedClear.IsActive);
        Assert.Equal("WithinRange", controller.LastDiagnostics.SkipReason);
    }

    [Fact]
    public void MacroNavexForwardFarRetargetKeepsMovingSmoothlyDuringAsyncPlanningAndClearsOnFailure()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world) { DeferPlanCompletion = true };
        var ctrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, ctrl);

        // 1. 建立初段路径 (0,0,0) -> (20,0,0) 并进入 Moving。
        var wp1 = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(20f, 0f, 0f), StopDistanceYalms: 0.5f);
        arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in wp1, nowSec: 0f);
        Assert.True(navigation.CompletePendingPlan(ctrl.ActivePlanId));
        var dMoving = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in wp1, nowSec: 0.05f);
        Assert.True(dMoving.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);

        // 2. 切往前方 35y 的下一路点 (> 8y，同楼层同方向)：异步 Planning 期间必须沿旧路点持续前行，绝不调用 Stop() 顿挫。
        var wp2 = wp1 with { Destination3D = new Vector3(55f, 0f, 2f) };
        var dPlanning = arbiter.Update(new Vector3(12f, 0f, 0f), MicroMovementRequest.None, in wp2, nowSec: 0.60f);
        var pendingWp2 = ctrl.ActivePlanId;
        Assert.NotEqual(0UL, pendingWp2);
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.True(dPlanning.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);

        // 3. 新计划就绪后无缝切换至 wp2 路点。
        Assert.True(navigation.CompletePendingPlan(pendingWp2));
        var dSwapped = arbiter.Update(new Vector3(14f, 0f, 0f), MicroMovementRequest.None, in wp2, nowSec: 0.65f);
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.True(dSwapped.LocalMovementActive);
        Assert.Equal(new Vector3(55f, 0f, 2f), ctrl.CurrentWaypoint);

        // 4. 若远距前向 (> 8y) 新计划最终失败：异步完成后必须清空旧路点并报 Failed，避免继续沿旧区域盲走。
        navigation.CustomPathPlanner = (_, _) => null;
        var wp3Fail = wp1 with { Destination3D = new Vector3(95f, 0f, 0f) };
        var dPlanningFail = arbiter.Update(new Vector3(25f, 0f, 0f), MicroMovementRequest.None, in wp3Fail, nowSec: 1.50f);
        var pendingFailId = ctrl.ActivePlanId;
        Assert.NotEqual(0UL, pendingFailId);
        Assert.True(dPlanningFail.LocalMovementActive);

        Assert.True(navigation.CompletePendingPlan(pendingFailId));
        var dFail = arbiter.Update(new Vector3(25.5f, 0f, 0f), MicroMovementRequest.None, in wp3Fail, nowSec: 1.55f);
        Assert.Equal(MacroNavigationStatus.Failed, ctrl.Status);
        Assert.False(dFail.LocalMovementActive);
        Assert.Equal(0, ctrl.WaypointCount);
    }

    [Fact]
    public void LosBlockedAroundCornerRoutesToConnectedTargetSideAndStopsOnceCornerCleared()
    {
        // 复现 Mistwake pull_12 拐角死锁：玩家在 (0,0,0)，怪物在拐角另一侧 (40,0,0)；
        // 直线中段 X∈[10,30], Z∈[-6,6] 是墙体（不可行走），绕角走廊在 Z=15 处连通。
        var playerPos = Vector3.Zero;
        var mobPos = new Vector3(40f, 0f, 0f);
        static bool IsWalkable(Vector3 p) => !(p.X is >= 10f and <= 30f && p.Z is >= -6f and <= 6f);
        static bool HasLos(Vector3 a, Vector3 b) => !(MathF.Min(a.X, b.X) < 10f && MathF.Max(a.X, b.X) > 30f && a.Z < 10f && b.Z < 10f);

        var controller = new CombatPositioningController();
        var frameBlocked = MakeFrame(
            JobRole.MagicDps,
            playerPos,
            inCombat: false,
            currentTargetId: 9001UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(38f, 0f, 2f), isNpc: true)],
            entities: [MakeHostile(9001UL, mobPos, inCombat: true, targetId: 10UL)],
            jobId: JobId.BlackMage);

        // 1. 拐角受阻时：必须直奔怪物所在侧可行走点 (40,0,0)（绝不选进墙体 (23,0,0)），并启用 Navex。
        var reqBlocked = controller.Evaluate(
            in frameBlocked,
            in TrashHoldContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: HasLos,
            nowSec: 1.0f,
            isPointWalkable: IsWalkable,
            isConnected: static (a, b) => IsWalkable(a) && IsWalkable(b));
        Assert.True(reqBlocked.IsActive);
        Assert.True(reqBlocked.PreferNavex);
        Assert.Equal("los_blocked", reqBlocked.Reason);
        Assert.True(IsWalkable(reqBlocked.Destination3D), $"Destination {reqBlocked.Destination3D} must not be inside corner wall");
        Assert.Equal(mobPos, reqBlocked.Destination3D);

        // 2. 通过 MovementArbiter + Navex 绕过拐角走廊 (0,0,0) -> (5,0,15) -> (35,0,15) -> (40,0,0)。
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = playerPos });
        var movement = new MockMemApiMovement(world);
        var nav = new MockMemApiNavigation(world)
        {
            CustomPathPlanner = (_, to) =>
                [new Vector3(0f, 0f, 0f), new Vector3(5f, 0f, 15f), new Vector3(35f, 0f, 15f), to]
        };
        var arbiter = new MovementArbiter(movement, nav);
        var dNav = arbiter.Update(playerPos, MicroMovementRequest.None, in reqBlocked, MacroMovementRequest.None, nowSec: 1.0f);
        Assert.Equal(MovementOwner.CombatPositioning, dNav.Owner);
        Assert.Equal(MovementLockReason.CombatPositioningNavex, arbiter.LastLockReason);
        Assert.True(dNav.LocalMovementActive);

        // 3. 绕过拐角到达 (35,0,15)（距怪物 15.8y <= 17y 且视线清晰 >= 0.35s）后，自动停稳进入射程输出。
        var clearedPos = new Vector3(35f, 0f, 15f);
        var frameCleared = MakeFrame(
            JobRole.MagicDps,
            clearedPos,
            inCombat: true,
            currentTargetId: 9001UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(38f, 0f, 2f), isNpc: true)],
            entities: [MakeHostile(9001UL, mobPos, inCombat: true, targetId: 10UL)],
            jobId: JobId.BlackMage);

        _ = controller.Evaluate(in frameCleared, in TrashHoldContext, CombatPositioningRangeFeedback.None, default, hasLineOfSight: HasLos, nowSec: 5.0f, isPointWalkable: IsWalkable);
        var reqSettled = controller.Evaluate(in frameCleared, in TrashHoldContext, CombatPositioningRangeFeedback.None, default, hasLineOfSight: HasLos, nowSec: 5.45f, isPointWalkable: IsWalkable);
        Assert.False(reqSettled.IsActive);
        Assert.Equal("WithinRange", controller.LastDiagnostics.SkipReason);
    }

    [Fact]
    public void CloseRangeLosBlockedNeverSelfTargetsPlayerPosAndEscapesWhenTargetUnreachable()
    {
        // 复现 Mistwake pull_6 (dist=2.7y) 近距 los_blocked：旧逻辑 ComputeStandPoint 返回 playerPos 自身导致冻结 24s。
        var playerPos = new Vector3(10f, 0f, 0f);
        var mobPos = new Vector3(13.7f, 0f, 0f); // 净距 2.7y
        var controller = new CombatPositioningController();
        var frame = MakeFrame(
            JobRole.MagicDps,
            playerPos,
            inCombat: true,
            currentTargetId: 9101UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(14f, 0f, 3f), isNpc: true)],
            entities: [MakeHostile(9101UL, mobPos, inCombat: true, targetId: 10UL)],
            jobId: JobId.BlackMage);

        var reqClose = controller.Evaluate(
            in frame,
            in TrashHoldContext,
            new CombatPositioningRangeFeedback(9101UL, IsOutOfRange: false, IsLineOfSightBlocked: true, AtMs: 1_000L),
            default,
            hasLineOfSight: static (a, b) => a.Z >= 1.0f || b.Z >= 1.0f,
            nowSec: 1.0f);
        Assert.True(reqClose.IsActive);
        Assert.True(reqClose.PreferNavex);
        Assert.Equal("los_blocked", reqClose.Reason);
        Assert.True(Vector2.Distance(new Vector2(reqClose.Destination3D.X, reqClose.Destination3D.Z), new Vector2(playerPos.X, playerPos.Z)) >= 1.5f);

        // 若目标本体在台边/不可达导致 Navex 报告 Failed：必须自动解锁并切换至目标周围有清晰视线的连通绕角点。
        var failedFeedback = new CombatPositioningNavexFeedback(MacroNavigationStatus.Failed, ConsecutiveFailures: 1, CurrentDestination: mobPos);
        var reqEscaped = controller.Evaluate(
            in frame,
            in TrashHoldContext,
            new CombatPositioningRangeFeedback(9101UL, IsOutOfRange: false, IsLineOfSightBlocked: true, AtMs: 1_000L),
            default,
            hasLineOfSight: static (a, _) => a.Z >= 1.5f,
            nowSec: 1.5f,
            isPointWalkable: static p => Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(13.7f, 0f)) >= 1.0f,
            isConnected: static (_, _) => true,
            navexFeedback: in failedFeedback);
        Assert.True(reqEscaped.IsActive);
        Assert.True(reqEscaped.PreferNavex);
        Assert.True(reqEscaped.Destination3D.Z >= 1.5f, $"Expected LOS-clear connected ring point (Z>=1.5), got {reqEscaped.Destination3D}");
    }

    [Fact]
    public void LosBlockedRemembersMultipleFailedDestinationsAndAdvancesWithoutPingPong()
    {
        // 验证 verifier #14 问题 1：targetPos 与第 1 个环点连续寻路失败后，绝不 ping-pong 回 targetPos，
        // 必须跳过全部已失败落点推进到后续候选点（乃至最终推进至更靠近目标的连通坦克位）。
        var playerPos = new Vector3(0f, 0f, 0f);
        var mobPos = new Vector3(20f, 0f, 0f);
        var tankPos = new Vector3(19f, 0f, 6f);
        var controller = new CombatPositioningController();
        var frame = MakeFrame(
            JobRole.MagicDps,
            playerPos,
            inCombat: true,
            currentTargetId: 9201UL,
            party: [MakePartyMember(10UL, JobRole.Tank, tankPos, isNpc: true)],
            entities: [MakeHostile(9201UL, mobPos, inCombat: true, targetId: 10UL)],
            jobId: JobId.BlackMage);

        // 1. 首次：直奔 mobPos。
        var req0 = controller.Evaluate(
            in frame,
            in TrashHoldContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (a, b) => a.Z >= 1.0f || b.Z >= 1.0f,
            nowSec: 1.0f,
            isPointWalkable: static _ => true,
            isConnected: static (_, _) => true);
        Assert.True(req0.IsActive);
        Assert.Equal(mobPos, req0.Destination3D);

        // 2. mobPos 失败：推进到第 1 个环点 cand1（距 mobPos >= 2.5y）。
        var failTarget = new CombatPositioningNavexFeedback(MacroNavigationStatus.Failed, ConsecutiveFailures: 1, CurrentDestination: mobPos);
        var req1 = controller.Evaluate(
            in frame,
            in TrashHoldContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (a, _) => a.Z >= 1.0f,
            nowSec: 1.5f,
            isPointWalkable: static _ => true,
            isConnected: static (_, _) => true,
            navexFeedback: in failTarget);
        Assert.True(req1.IsActive);
        var cand1 = req1.Destination3D;
        Assert.True(Vector2.Distance(new Vector2(cand1.X, cand1.Z), new Vector2(mobPos.X, mobPos.Z)) >= 2.0f);

        // 3. cand1 也失败：必须记住 mobPos 与 cand1 均已失败，推进到第 2 个不同候选点 cand2，绝不回跳 mobPos 或 cand1！
        var failCand1 = new CombatPositioningNavexFeedback(MacroNavigationStatus.Failed, ConsecutiveFailures: 2, CurrentDestination: cand1);
        var req2 = controller.Evaluate(
            in frame,
            in TrashHoldContext,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (a, _) => a.Z >= 1.0f,
            nowSec: 2.0f,
            isPointWalkable: static _ => true,
            isConnected: static (_, _) => true,
            navexFeedback: in failCand1);
        Assert.True(req2.IsActive);
        var cand2 = req2.Destination3D;
        Assert.True(Vector2.Distance(new Vector2(cand2.X, cand2.Z), new Vector2(mobPos.X, mobPos.Z)) >= 1.5f, $"Must not ping-pong back to mobPos, got {cand2}");
        Assert.True(Vector2.Distance(new Vector2(cand2.X, cand2.Z), new Vector2(cand1.X, cand1.Z)) >= 1.5f, $"Must advance past failed cand1={cand1}, got {cand2}");
    }

    [Fact]
    public void LosBlockedLeashClampChecksConnectivityAndNeverTrapsPlayerOnWrongSideOfCorner()
    {
        // 验证 verifier #14 问题 2：玩家停在 pull_11 拴绳边沿 (20,0,0)（Anchor=(0,0,0), Leash=20），
        // 怪物在拐角另一侧 (35,0,0)。若 Leash 钳位点 (20,0,0) 与玩家重合（<=1.25y）或与玩家不连通，
        // 绝不得钳回原地把玩家锁死在拐角错误一侧，须放行连通绕角目标。
        var anchor = Vector3.Zero;
        var tightLeashCtx = new CombatPositioningDutyContext(
            IsDutyFlowEnabled: true,
            IsActive: true,
            IsNonBossCombatHold: true,
            IsBossArena: false,
            IsInsideBossArena: false,
            AnchorPosition: anchor,
            LeashRadiusYalms: 20f);

        // 场景 A：玩家已经贴在 Leash 边界 (20,0,0)，钳位点正好落在玩家自己脚下 (20,0,0)。
        var playerAtLeashEdge = new Vector3(20f, 0f, 0f);
        var mobAroundCorner = new Vector3(35f, 0f, 0f);
        var controllerA = new CombatPositioningController();
        var frameA = MakeFrame(
            JobRole.MagicDps,
            playerAtLeashEdge,
            inCombat: true,
            currentTargetId: 9301UL,
            entities: [MakeHostile(9301UL, mobAroundCorner, inCombat: true)],
            jobId: JobId.BlackMage);

        var reqA = controllerA.Evaluate(
            in frameA,
            in tightLeashCtx,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => false,
            nowSec: 1.0f,
            isPointWalkable: static _ => true,
            isConnected: static (_, _) => true);
        Assert.True(reqA.IsActive);
        Assert.True(reqA.PreferNavex);
        Assert.True(Vector2.Distance(new Vector2(reqA.Destination3D.X, reqA.Destination3D.Z), new Vector2(playerAtLeashEdge.X, playerAtLeashEdge.Z)) > 5.0f,
            $"Leash clamp must not snap los_blocked target back onto player at {playerAtLeashEdge}, got {reqA.Destination3D}");

        // 场景 B：钳位点 (20,0,0) 虽然可站立（isPointWalkable=true）但处于孤立网格岛（isConnected=false），
        // 必须检测到不连通并放行连通的拐角后方目标，不把目标推进断连区域。
        var playerBehind = new Vector3(5f, 0f, 0f);
        var controllerB = new CombatPositioningController();
        var frameB = MakeFrame(
            JobRole.MagicDps,
            playerBehind,
            inCombat: true,
            currentTargetId: 9302UL,
            entities: [MakeHostile(9302UL, mobAroundCorner, inCombat: true)],
            jobId: JobId.BlackMage);

        var reqB = controllerB.Evaluate(
            in frameB,
            in tightLeashCtx,
            CombatPositioningRangeFeedback.None,
            default,
            hasLineOfSight: static (_, _) => false,
            nowSec: 1.0f,
            isPointWalkable: static _ => true,
            isConnected: static (_, dst) => MathF.Abs(dst.X - 20f) > 1.5f);
        Assert.True(reqB.IsActive);
        Assert.True(reqB.PreferNavex);
        Assert.Equal(mobAroundCorner, reqB.Destination3D);
    }

    [Fact]
    public void AutoSlopeDirectWalkFallsBackToNavexWhenWatchdogRequestsReplanButExplicitDirectWalkStaysDirect()
    {
        // 验证 verifier #14 问题 3：NavigationMode=Auto 的启发式斜坡直走若在折返楼梯/护栏处卡满 7s 触发 ShouldReplan，
        // 必须解除锁存并回退至 Navex 寻路脱困；而显式 DirectWalk 节点保持直走。
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1314u,
            DutyKey = "auto_slope_fallback_test",
            DisplayName = "Auto Slope Fallback Test",
            MinLevel = 100,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "auto_slope_node",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(15f, 42.0f, 0f),
                    ToleranceYalms = 1.5f,
                    NavigationMode = DutyFlowNavigationMode.Auto
                },
                new DutyFlowNode
                {
                    Id = "explicit_direct_node",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(30f, 36.0f, 0f),
                    ToleranceYalms = 1.5f,
                    NavigationMode = DutyFlowNavigationMode.DirectWalk
                }
            ]
        };

        var engine = new DutyFlowEngine(new TestDutyFlowPort());
        var stuckPos = new Vector3(0f, 48.0f, 0f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, stuckPos, nowSec: 0f).IsValid);

        // 初始斜坡段 (0,48,0) -> (15,42,0) 自动启用 BypassNavmesh。
        var step0 = engine.Tick(MakeFlowContext(stuckPos, nowSec: 0.1f));
        Assert.True(step0.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.AutoSlopeDirect, step0.MoveRequest.TravelMode);

        // 原地卡住 7.5s 触发看门狗 NavexReplan (ShouldReplan=true)：立即解除自动斜坡直走锁存并切回 Navex。
        var stepStuck = engine.Tick(MakeFlowContext(stuckPos, nowSec: 7.5f));
        Assert.True(stepStuck.StuckDecision.ShouldReplan);
        Assert.True(stepStuck.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.NavexPath, stepStuck.MoveRequest.TravelMode);

        // 后续帧在切离当前目标前保持回退至 Navex（不再立刻重新锁回直走）。
        var stepAfterFallback = engine.Tick(MakeFlowContext(stuckPos, nowSec: 8.0f));
        Assert.True(stepAfterFallback.MoveRequest.IsActive);
        Assert.Equal(DutyFlowTravelMode.NavexPath, stepAfterFallback.MoveRequest.TravelMode);

        // 显式 DirectWalk 节点即使卡住 7.5s 触发 ShouldReplan 仍保持 DirectWalkExplicit（尊重作者显式离网配置）。
        var explicitStartPos = new Vector3(15f, 42.0f, 0f);
        Assert.True(engine.JumpToNode(1, explicitStartPos, nowSec: 10.0f));
        var exp0 = engine.Tick(MakeFlowContext(explicitStartPos, nowSec: 10.1f));
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, exp0.MoveRequest.TravelMode);
        var expStuck = engine.Tick(MakeFlowContext(explicitStartPos, nowSec: 17.6f));
        Assert.True(expStuck.StuckDecision.ShouldReplan);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, expStuck.MoveRequest.TravelMode);
    }

    [Theory]
    [InlineData(DutyFlowNavigationMode.Auto, true)]
    [InlineData(DutyFlowNavigationMode.Auto, false)]
    [InlineData(DutyFlowNavigationMode.DirectWalk, false)]
    public void SlopeFloorHoldKeepsDutyWatchdogRunningWithoutUnverifiedMovement(
        DutyFlowNavigationMode mode, bool hasVerifiedRoute)
    {
        var start = new Vector3(0f, 48f, 0f);
        var goal = new Vector3(15f, 42f, 0f);
        var bend = new Vector3(1f, 48f, 4f);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1314u,
            DutyKey = "held_slope",
            DisplayName = "Slope with floor hold",
            MinLevel = 100,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "slope",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(goal.X, goal.Y, goal.Z),
                    ToleranceYalms = 1.5f,
                    NavigationMode = mode
                }
            ]
        };
        var engine = new DutyFlowEngine(new TestDutyFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, start, nowSec: 0f).IsValid);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = start });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world)
        {
            IsAvailable = hasVerifiedRoute,
            DeferPlanCompletion = true,
            CustomPathPlanner = (_, destination) => [bend, destination]
        };
        var controller = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, controller);
        var micro = MicroMovementRequest.None with { FloorConstraint = MicroFloorConstraint.RequireVerifiedPath };
        var switchedToNavex = false;
        var movedAlongRoute = false;
        var aborted = false;
        for (var frame = 1; frame <= 725; frame++)
        {
            var nowSec = frame * 0.25f;
            var feedback = arbiter.GetMacroFeedback();
            var blockKind = feedback.BlockKind switch
            {
                MovementMacroBlockKind.ExternalPreemption => MacroNavigationBlockKind.ExternalPreemption,
                MovementMacroBlockKind.NavexPlanning => MacroNavigationBlockKind.NavexPlanning,
                MovementMacroBlockKind.NavexFailed => MacroNavigationBlockKind.NavexFailed,
                MovementMacroBlockKind.NavexPartialArrived => MacroNavigationBlockKind.NavexPartialArrived,
                _ => MacroNavigationBlockKind.None
            };
            var step = engine.Tick(MakeFlowContext(start, nowSec) with
            {
                MacroBlockKind = blockKind,
                IsMovementBlockedExternally = blockKind == MacroNavigationBlockKind.ExternalPreemption,
                IsMacroNavArrivedShort = feedback.IsMacroArrivedShort,
                MacroNavConsecutiveFailures = feedback.MacroConsecutiveFailures,
                WasMacroMovingLastFrame = feedback.WasMacroDrivingMovement
            });

            if (step.ShouldAbortDuty)
            {
                Assert.Equal(DutyFlowFailureReason.StuckAbort, step.FailureReason);
                Assert.InRange(nowSec, 180f, 180.75f);
                aborted = true;
                break;
            }

            var macro = ToMacroRequest(step.MoveRequest);
            Assert.True(macro.IsActive);
            if (frame == 1)
            {
                Assert.True(macro.BypassesNavmesh);
                Assert.Equal(mode == DutyFlowNavigationMode.Auto, macro.IsAutoSlopeDirect);
            }
            if (mode == DutyFlowNavigationMode.DirectWalk)
                Assert.True(macro.BypassesNavmesh);
            if (!macro.BypassesNavmesh && !switchedToNavex)
            {
                Assert.Equal(DutyFlowNavigationMode.Auto, mode);
                Assert.InRange(nowSec, 7f, 7.5f);
                Assert.True(step.StuckDecision.ShouldReplan);
                switchedToNavex = true;
            }

            var completedPlan = hasVerifiedRoute && controller.ActivePlanId != 0;
            if (completedPlan)
            {
                Assert.Equal(MovementMacroBlockKind.NavexPlanning, feedback.BlockKind);
                Assert.True(navigation.CompletePendingPlan(controller.ActivePlanId));
            }

            var decision = arbiter.Update(start, in micro, in macro, nowSec);
            Assert.Equal(0, movement.JumpCount);
            if (completedPlan)
            {
                Assert.True(decision.LocalMovementActive);
                Assert.Equal(bend, movement.DesiredDestination);
                movedAlongRoute = true;
                break;
            }

            Assert.False(decision.LocalMovementActive);
            Assert.False(movement.IsOverrideActive);
            if (macro.BypassesNavmesh && !macro.IsAutoSlopeDirect)
                Assert.Equal(0, navigation.PlanCreateCount);
        }

        Assert.Equal(mode == DutyFlowNavigationMode.Auto && !hasVerifiedRoute, switchedToNavex);
        Assert.Equal(hasVerifiedRoute, movedAlongRoute);
        Assert.Equal(!hasVerifiedRoute, aborted);
    }

    [Fact]
    public void Issue436_KtisisBoss2StaircaseWp17_AutoSlopeBypassFallsBackImmediatelyToVerifiedNavex()
    {
        // Real coordinates from d04ktisis_hyperboreia after Boss 2 (wp_17 staircase).
        var stairFoot = new Vector3(0.132f, 630.0f, 2.9f);
        var wp17 = new Vector3(0.132f, 631.666f, -10.891f);
        var stairMid = new Vector3(0.132f, 630.8f, -4.0f);

        DutyFlowDocument BuildDoc(DutyFlowNavigationMode mode) => new()
        {
            TerritoryId = 974u,
            DutyKey = "d04ktisis_hyperboreia",
            DisplayName = "d04ktisis_hyperboreia",
            MinLevel = 87,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "wp_17",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(wp17.X, wp17.Y, wp17.Z),
                    ToleranceYalms = 2.5f,
                    NavigationMode = mode
                }
            ]
        };

        var micro = MicroMovementRequest.None with { FloorConstraint = MicroFloorConstraint.RequireVerifiedPath };

        // 1. Auto mode triggers IsAutoSlopeBypass, which immediately falls back to verified Navex on frame 1 (no 7s stall).
        {
            var engine = new DutyFlowEngine(new TestDutyFlowPort());
            Assert.True(engine.Start(BuildDoc(DutyFlowNavigationMode.Auto), DutyFlowRoleCategory.Melee, stairFoot, nowSec: 0f).IsValid);
            var world = new SimulatedCombatWorld();
            world.SetPlayer(world.Player with { PositionYalms = stairFoot });
            var movement = new MockMemApiMovement(world);
            var navigation = new MockMemApiNavigation(world)
            {
                IsAvailable = true,
                DeferPlanCompletion = true,
                CustomPathPlanner = (_, destination) => [stairMid, destination]
            };
            var controller = new MacroNavexController(navigation);
            var arbiter = new MovementArbiter(movement, navigation, controller);

            var step0 = engine.Tick(MakeFlowContext(stairFoot, nowSec: 0.25f));
            Assert.Equal(DutyFlowTravelMode.AutoSlopeDirect, step0.MoveRequest.TravelMode);

            var macro0 = ToMacroRequest(step0.MoveRequest);
            var d0 = arbiter.Update(stairFoot, in micro, in macro0, nowSec: 0.25f);
            Assert.False(d0.LocalMovementActive);
            Assert.Equal(1, navigation.PlanCreateCount);
            Assert.NotEqual(0UL, controller.ActivePlanId);
            Assert.True(navigation.CompletePendingPlan(controller.ActivePlanId));

            var d1 = arbiter.Update(stairFoot, in micro, in macro0, nowSec: 0.50f);
            Assert.True(d1.LocalMovementActive);
            Assert.Equal(stairMid, movement.DesiredDestination);
        }

        // 2. Explicit DirectWalk without AllowOffMeshTransition still stops when RequiresVerifiedPath is set.
        {
            var engine = new DutyFlowEngine(new TestDutyFlowPort());
            Assert.True(engine.Start(BuildDoc(DutyFlowNavigationMode.DirectWalk), DutyFlowRoleCategory.Melee, stairFoot, nowSec: 0f).IsValid);
            var world = new SimulatedCombatWorld();
            world.SetPlayer(world.Player with { PositionYalms = stairFoot });
            var movement = new MockMemApiMovement(world);
            var navigation = new MockMemApiNavigation(world)
            {
                IsAvailable = true,
                DeferPlanCompletion = true,
                CustomPathPlanner = (_, destination) => [stairMid, destination]
            };
            var controller = new MacroNavexController(navigation);
            var arbiter = new MovementArbiter(movement, navigation, controller);

            var step0 = engine.Tick(MakeFlowContext(stairFoot, nowSec: 0.25f));
            Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, step0.MoveRequest.TravelMode);

            var macro0 = ToMacroRequest(step0.MoveRequest);
            var d0 = arbiter.Update(stairFoot, in micro, in macro0, nowSec: 0.25f);
            Assert.False(d0.LocalMovementActive);
            Assert.Equal(0, navigation.PlanCreateCount);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void QitanaWaterfallOffMeshTransitionBypassesIdleFloorHoldAndVerifiedPathWithoutStalling(
        bool corridorWalkable,
        bool useSetPosMode)
    {
        var doc = JsonSerializer.Deserialize(File.ReadAllText(FindRepoFlowPath("d03qitana_ravel")), DutyFlowJsonContext.Default.DutyFlowDocument)!;
        var trans15 = doc.Nodes[19];
        Assert.Equal("trans_15", trans15.Id);
        var midWp = trans15.Waypoints[0].ToVector3();
        var edgePos = trans15.Position.ToVector3();
        var edgeXZ = new Vector2(edgePos.X, edgePos.Z);
        var nextXZ = edgeXZ + new Vector2(0f, -1.25f);

        // 真实复现奇坦那神影洞第二个瀑布边缘：无界场地 + DynamicFloorGrid 悬崖格标为 Blocked。
        var floor = new DynamicFloorGrid();
        floor.SetAnchorCenteredAt(edgeXZ, edgePos.Y);
        Assert.True(floor.SetCellState(edgeXZ, DynamicFloorCellState.Blocked, edgePos.Y));
        Assert.True(floor.SetCellState(nextXZ, DynamicFloorCellState.Blocked, edgePos.Y));
        floor.RecomputeConnectivity(edgeXZ, isArenaUnbounded: true);

        var corridor = new RollingWalkablePatch();
        corridor.UpdateAnchor(edgePos, sessionEpoch: 1);
        Assert.True(corridor.ApplyProbeResult(edgeXZ, isWalkable: corridorWalkable));
        Assert.True(corridor.ApplyProbeResult(nextXZ, isWalkable: corridorWalkable));
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridor, floor);

        var perception = new PerceptionFrameSnapshot
        {
            IsFrameExecutable = true,
            PlayerPos3D = edgePos,
            PlayerXZ = edgeXZ,
            NowSec = 1.0f,
            InCombat = false
        };
        var objective = new CombatObjectiveFrameOutput { PlayerState = new SolverPlayerState { Position = edgeXZ } };
        var solve = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                Tier = SolveTier.L0Analytic,
                PlanNeedsMove = true,
                NeedsMove = true,
                NextWaypoint = nextXZ,
                TargetPoint = nextXZ
            }
        };

        var micro = WalkAndFacingArbiterSystem.BuildMicroRequest(
            perception, objective, solve, domain, [], [], LatencyBudgetModel.Default, default, default,
            controlMove: true, takeoverActive: false, hasActiveHazardOrBranch: false, hasActiveBranchMask: false,
            mobilityRequestedPreFacing: false, holdPositionForPreFacing: false, effectiveLockedFacingRad: null,
            safetyMarginYalms: 0.25f);

        if (corridorWalkable)
        {
            Assert.Equal(MicroFloorConstraint.RequireVerifiedPath, micro.FloorConstraint);
        }
        else
        {
            Assert.True(micro.HoldPosition);
            Assert.Equal(MicroFloorConstraint.IdleFloorOnlyHold, micro.FloorConstraint);
        }

        var engine = new DutyFlowEngine(new TestDutyFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, midWp, nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(19, midWp, nowSec: 0f));
        var approach = engine.Tick(MakeFlowContext(midWp, nowSec: 0.2f) with { TerritoryId = 823u });
        Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, approach.MoveRequest.TravelMode);

        var world = new SimulatedCombatWorld();
        world.SetEncounter(world.Encounter with { InCombat = false });
        world.SetPlayer(world.Player with { PositionYalms = edgePos, Job = JobId.Ninja, Role = JobRole.MeleeDps });
        using var host = new MockDalamudHost(world);
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.MovementMode = useSetPosMode ? DutyFlowMovementMode.SetPos : DutyFlowMovementMode.Navex;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world) { IsAvailable = true };
        var arbiter = new MovementArbiter(movement, navigation);
        var macroSource = new MutableMacroSource();
        var microSource = new MutableMicroSource { Current = micro };
        var patchSampler = new RollingPatchSampler(navigation, new RollingWalkablePatch());
        var aura = new StubDutyAura { InCombatFlag = false };
        using var service = new MovementService(
            config,
            arbiter,
            patchSampler,
            microSource,
            macroSource,
            new MockMemApiDuty(world),
            arbiter.MacroNavexController,
            host.ObjectTable,
            world.Clock,
            condition: host.Condition,
            auras: aura);

        // 连续推进 2.5s：不得在瀑布边缘刹车，看门狗必须保持 Normal，且沿 -Z 方向直走跳落。
        for (var tick = 1; tick <= 10; tick++)
        {
            var nowSec = 1.0f + tick * 0.25f;
            var step = engine.Tick(MakeFlowContext(edgePos, nowSec) with { TerritoryId = 823u });
            Assert.Equal(DutyFlowState.WaitingTransition, step.State);
            Assert.Equal("trans_15", step.NodeId);
            Assert.Equal(StuckRecoveryStage.Normal, step.StuckDecision.Stage);
            Assert.Equal(DutyFlowTravelMode.OffMeshTransitionDirect, step.MoveRequest.TravelMode);

            var rawMacro = ToMacroRequest(step.MoveRequest);
            var hasDirectDir = rawMacro.DirectMoveDirection3D.LengthSquared() > 1e-6f;
            var macro = rawMacro with
            {
                TravelMode = useSetPosMode && !hasDirectDir
                    ? MacroTravelMode.SetPosTeleport
                    : rawMacro.TravelMode
            };
            macroSource.Current = macro;
            world.Advance(250);
            service.OnFrameworkUpdate();

            Assert.Equal(MovementOwner.MacroNavex, service.CurrentOwner);
            Assert.Equal(MovementLockReason.MacroDirect, service.LastLockReason);
            Assert.True(movement.IsOverrideActive);
            Assert.NotNull(movement.DesiredDirection);
            Assert.True(movement.DesiredDirection!.Value.Z < -0.95f,
                $"Expected waterfall drop heading along -Z, got {movement.DesiredDirection}");
        }
    }

    [Fact]
    public void OffMeshTransitionBypassRespectsCombatHazardFacingAndNonTransitionGuardrails()
    {
        var edgePos = new Vector3(37.338f, -40.1f, -200.363f);
        var transitionMacro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: edgePos + new Vector3(0f, 0f, -10f),
            StopDistanceYalms: 0.35f,
            DirectMoveDirection3D: new Vector3(0f, 0f, -1f),
            TravelMode: MacroTravelMode.OffMeshTransitionDirect);

        var world = new SimulatedCombatWorld();
        world.SetEncounter(world.Encounter with { InCombat = false });
        world.SetPlayer(world.Player with { PositionYalms = edgePos, Job = JobId.Ninja, Role = JobRole.MeleeDps });
        using var host = new MockDalamudHost(world);
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world) { IsAvailable = true };
        var arbiter = new MovementArbiter(movement, navigation);

        // 1. 战斗态（CombatNavexOnly）即使 OffMeshTransitionDirect 也必须停步拦截。
        var combatFloorMicro = MicroMovementRequest.None with
        {
            FloorConstraint = MicroFloorConstraint.CombatNavexOnly,
            TargetPoint3D = edgePos
        };
        var dCombat = arbiter.Update(edgePos, in combatFloorMicro, in transitionMacro, nowSec: 1.0f);
        Assert.False(dCombat.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);

        // 2. 真实危险区 HoldPosition（FloorConstraint=None）仍须由 MicroSolver 最高优先级接管刹停。
        var realHazardMicro = MicroMovementRequest.None with
        {
            IsActive = false,
            HasActiveHazard = true,
            HoldPosition = true,
            FloorConstraint = MicroFloorConstraint.None,
            TargetPoint3D = edgePos
        };
        var dHazard = arbiter.Update(edgePos, in realHazardMicro, in transitionMacro, nowSec: 1.2f);
        Assert.Equal(MovementOwner.MicroSolver, dHazard.Owner);
        Assert.False(dHazard.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);

        // 3. 锁向约束（LockedFacingRad）即使带 IdleFloorOnlyHold 也必须由 MicroSolver 保持朝向锁定。
        var facingMicro = MicroMovementRequest.None with
        {
            HoldPosition = true,
            FloorConstraint = MicroFloorConstraint.IdleFloorOnlyHold,
            LockedFacingRad = 1.25f,
            TargetPoint3D = edgePos
        };
        var dFacing = arbiter.Update(edgePos, in facingMicro, in transitionMacro, nowSec: 1.4f);
        Assert.Equal(MovementOwner.MicroSolver, dFacing.Owner);
        Assert.False(dFacing.LocalMovementActive);

        // 4. 非转场普通 DirectWalk PullAnchor（DirectWalkExplicit）遇到纯地格约束仍须刹停。
        var pullAnchorMacro = transitionMacro with { TravelMode = MacroTravelMode.DirectWalkExplicit };
        var idleFloorMicro = MicroMovementRequest.None with
        {
            HoldPosition = true,
            HasActiveHazard = false,
            FloorConstraint = MicroFloorConstraint.IdleFloorOnlyHold,
            TargetPoint3D = edgePos
        };
        var dPull = arbiter.Update(edgePos, in idleFloorMicro, in pullAnchorMacro, nowSec: 1.6f);
        Assert.Equal(MovementOwner.MicroSolver, dPull.Owner);
        Assert.False(dPull.LocalMovementActive);

        // 5. MovementService 在真实 inCombat=true 时绝不豁免 RequireVerifiedPath 或 IdleFloorOnlyHold。
        var macroSource = new MutableMacroSource { Current = transitionMacro };
        var microSource = new MutableMicroSource
        {
            Current = MicroMovementRequest.None with { FloorConstraint = MicroFloorConstraint.RequireVerifiedPath, TargetPoint3D = edgePos }
        };
        var aura = new StubDutyAura { InCombatFlag = true };
        var patchSampler = new RollingPatchSampler(navigation, new RollingWalkablePatch());
        using var service = new MovementService(
            config,
            new MovementArbiter(movement, navigation),
            patchSampler,
            microSource,
            macroSource,
            new MockMemApiDuty(world),
            new MacroNavexController(navigation),
            host.ObjectTable,
            world.Clock,
            condition: host.Condition,
            auras: aura);
        world.Advance(200);
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
        Assert.False(movement.IsOverrideActive);

        // 6. MovementService 在真实 inCombat=true 时也绝不豁免 IsIdleFloorOnlyHold。
        microSource.Current = idleFloorMicro;
        world.Advance(200);
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
        Assert.False(movement.IsOverrideActive);
    }

    private sealed class MutableMacroSource : IMacroMovementSource
    {
        public MacroMovementRequest Current { get; set; } = MacroMovementRequest.None;
        public MacroMovementRequest LatestMacroRequest => Current;
    }

    private sealed class MutableMicroSource : IMicroMovementSource
    {
        public MicroMovementRequest Current { get; set; } = MicroMovementRequest.None;
        public MicroMovementRequest LatestMicroRequest => Current;
    }

    private sealed class StubDutyAura : IMemApiAura
    {
        public bool InCombatFlag { get; set; }
        public bool IsInCombat() => InCombatFlag;
        public bool IsBetweenAreas() => false;
        public bool IsPlayerOccupied() => false;
        public PlayerLocomotionFlags ReadLocomotionFlags() => PlayerLocomotionFlags.None;
    }

    private static DutyFlowContext MakeFlowContext(Vector3 playerPos, float nowSec, bool sawBetweenAreas = false) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1314u,
        InDuty = true,
        IsDutyStarted = true,
        PlayerRole = DutyFlowRoleCategory.Caster,
        PlayerGameObjectId = 1UL,
        PlayerPosition = playerPos,
        SawBetweenAreas = sawBetweenAreas
    };

    private static MacroMovementRequest ToMacroRequest(in DutyFlowMoveRequest move) =>
        move.IsActive
            ? new MacroMovementRequest(
                IsActive: true,
                Destination3D: move.TargetPosition,
                StopDistanceYalms: move.StopDistanceYalms,
                ForceReplan: move.ShouldReplan,
                ShouldJump: move.ShouldJump,
                DeflectDirection3D: new Vector3(move.DeflectDirectionXZ.X, 0f, move.DeflectDirectionXZ.Y),
                DirectMoveDirection3D: new Vector3(move.DirectMoveDirectionXZ.X, 0f, move.DirectMoveDirectionXZ.Y),
                TravelMode: move.TravelMode switch
                {
                    DutyFlowTravelMode.AutoSlopeDirect => MacroTravelMode.AutoSlopeDirect,
                    DutyFlowTravelMode.DirectWalkExplicit => MacroTravelMode.DirectWalkExplicit,
                    DutyFlowTravelMode.OffMeshTransitionNavex => MacroTravelMode.OffMeshTransitionNavex,
                    DutyFlowTravelMode.OffMeshTransitionDirect => MacroTravelMode.OffMeshTransitionDirect,
                    DutyFlowTravelMode.HoldPosition => MacroTravelMode.DirectHoldPosition,
                    _ => MacroTravelMode.NavexPath
                })
            : MacroMovementRequest.None;

    private static CombatFrame MakeFrame(
        JobRole role,
        Vector3 playerPos,
        bool inCombat,
        ulong currentTargetId,
        PartyMemberSnapshot[]? party = null,
        EntitySnapshot[]? entities = null,
        JobId? jobId = null) => new()
        {
            Header = new CombatFrameHeader(1_000L, 1314u, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 1314u,
                InCombat = inCombat,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true,
                IsDungeon = true,
                IsPvp = false
            },
            Player = new PlayerSnapshot
            {
                ObjectId = 1UL,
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

    private static EntitySnapshot MakeHostile(
        ulong id,
        Vector3 pos,
        bool inCombat = true,
        ulong targetId = 1UL,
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

    private static string FindRepoFlowPath(string dutyKey)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "packs", "_official", "duties", dutyKey, "flow.json");
    }

    private sealed class TestDutyFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }
}
