using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Wave 2B-2 宿主机制避险审计修复回归测试：覆盖 M-01 ~ M-10 全链路宿主接线
/// （异步轨迹消费权威门控与 CompletedSafe、硬危险 0.08y 紧容差与 HasActiveHazard/HoldPosition 解耦、
/// 同步/异步唯一承诺源与空闲复位、P0 安全到危险上升沿触发、StillnessWindow 静止/热病急停闭环、
/// 死亡/空坐标/读图/跳帧/团灭边界、凝视/强移/回返预锁向与 PreferFacingOverMove、
/// BossArenaGate 滞回与无 Navex 走廊补丁 L0 落点校验、槽位真实小队索引/攻略透传/阶段排序、以及 IsMoveToAddOnly 标志位）。
/// </summary>
public sealed class MechanicsHostWave2BFixesTests
{
    private const ulong LocalPlayerId = 1001UL;
    private const ulong BossId = 2001UL;
    private const uint CircleAoeActionId = 99001u;

    // ─────────────────────────── M-01 ───────────────────────────

    [Fact]
    public void BuildResultFromPlanRespectsGuardNeedsMoveAndNeverRewindsToSegmentZero()
    {
        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            SolvedAtSec = 10.0f,
            TargetPointXZ = new Vector2(8f, 0f),
            NextWaypointXZ = new Vector2(4f, 0f),
            SegmentCount = 3
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(4f, 0f),
            ArriveAtSec = 10.6f,
            DepartAtSec = 10.6f,
            MoveMode = TrajectoryMoveMode.Run
        };
        plan.Segments[1] = new TrajectorySegment
        {
            StartXZ = new Vector2(4f, 0f),
            EndXZ = new Vector2(4f, 0f),
            ArriveAtSec = 10.6f,
            DepartAtSec = 12.0f,
            MoveMode = TrajectoryMoveMode.Wait
        };
        plan.Segments[2] = new TrajectorySegment
        {
            StartXZ = new Vector2(4f, 0f),
            EndXZ = new Vector2(8f, 0f),
            ArriveAtSec = 12.7f,
            DepartAtSec = 12.7f,
            MoveMode = TrajectoryMoveMode.Run
        };

        var playerPos = new Vector2(4.02f, 0.01f);
        var player = SolverPlayerState.Standing(playerPos, 6.0f);
        var waitGuard = new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan,
            NeedsMove = false,
            TargetPointXZ = playerPos
        };

        var result = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in waitGuard, in player, nowSec: 11.0f);

        Assert.False(result.NeedsMove);
        Assert.False(result.MovePermittedNow);
        Assert.Equal(playerPos, result.NextWaypoint);
        Assert.Equal(0, result.WaypointCount);
        Assert.True(result.PlanNeedsMove);
        Assert.Equal(GuideUrgencyTier.PreviewHold, result.UrgencyTier);
    }

    [Fact]
    public void AsyncDispatcherConsumesCompletedSafeWithoutBootstrapFallback()
    {
        var config = CreateEnabledConfig(asyncSolver: true);
        config.Mechanics.Coop.ExtraSafetyClearanceYalms = 0f;
        config.Mechanics.Coop.SafetyMarginYalms = 0.25f;
        config.Mechanics.Coop.ArrivalDeadbandYalms = 0.30f;

        using var dispatcher = new MechanicsSolveDispatcher(config, new StopwatchComputeClock());
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var hazard = HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, startSec: 3.0f, endSec: 6.0f, id: 701u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazard];

        // 帧 0：玩家距安全边很近 (4.8, 0)，异步方案仅需 ~0.12s 跑完（EndSec ≈ 1.12s）。
        var startPlayer = SolverPlayerState.Standing(new Vector2(4.8f, 0f), 6.0f);
        var r0 = dispatcher.SolveFrame(
            in domain,
            in arena,
            hazards,
            GoalSpec.None(),
            in startPlayer,
            nowSec: 1.0f,
            sampledAtMs: 1_000L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: true);
        Assert.True(r0.NeedsMove);

        Assert.True(SpinWait.SpinUntil(() => dispatcher.GetStats().CompletedSolveCount > 0, millisecondsTimeout: 5_000));

        // 帧 1：t=1.22s（超过 plan.EndSec 且仍在 0.50s 宽限窗内、staleness 120ms <= 150ms），玩家已抵达安全点。
        // 护栏应判定 CompletedSafe，调度器直接返回安全停步而不跌入 AsyncBootstrapFallback。
        var arrivedPlayer = SolverPlayerState.Standing(r0.TargetPoint, 6.0f);
        var completed = dispatcher.SolveFrame(
            in domain,
            in arena,
            hazards,
            GoalSpec.None(),
            in arrivedPlayer,
            nowSec: 1.22f,
            sampledAtMs: 1_120L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: false);

        Assert.False(completed.NeedsMove);
        Assert.Equal(SolveTier.L0Stay, completed.Tier);
        Assert.Equal(RealtimeGuardReason.CompletedSafe, dispatcher.LastGuardReason);
        Assert.Equal(MechanicsSolveMode.AsyncCommitted, dispatcher.LastSolveMode);
        Assert.Equal(0, dispatcher.GuardFallbackCount);
    }

    // ─────────────────────────── M-02 ───────────────────────────

    [Fact]
    public void CoordinatorEmitsTightEmergencyToleranceInDangerAndHoldPositionWhenSafeNearActiveHazard()
    {
        var config = CreateEnabledConfig(asyncSolver: false);
        var data = new MockMemApiData();
        data.SetActionGeometry(CircleAoeActionId, new ActionGeometryInfo(CastType: 7, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: true));
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var hints = new MechanicsWorldHintsChannel();
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data),
            dispatcher,
            hints,
            new MechanicsUnplannedHitTracker());

        var caster = MakeAoeCaster(BossId, CircleAoeActionId, Vector3.Zero, remainingMs: 2_500L);

        // 1. 玩家在硬危险内 (1, 0)（圆 AoE 半径 5）：必须下发紧到达容差 0.08f。
        var dangerFrame = MakeFrame(1_000L, new Vector3(1f, 0f, 0f), inCombat: true, entities: [caster]);
        coordinator.OnCombatFrame(in dangerFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coordinator.LatestMicroRequest.IsActive);
        Assert.True(coordinator.LatestMicroRequest.HasActiveHazard);
        Assert.Equal(0.08f, coordinator.LatestMicroRequest.ArrivalToleranceYalms);

        // 2. 玩家已逃出硬边距 (6.5, 0)，但 AoE 仍活跃：IsActive=false，但 HasActiveHazard=true 且 HoldPosition=true，防止穿透给 MacroNavex 乒乓。
        var edgeSafeFrame = MakeFrame(1_100L, new Vector3(6.5f, 0f, 0f), inCombat: true, entities: [caster]);
        coordinator.OnCombatFrame(in edgeSafeFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.False(coordinator.LatestMicroRequest.IsActive);
        Assert.True(coordinator.LatestMicroRequest.HasActiveHazard);
        Assert.True(coordinator.LatestMicroRequest.HoldPosition);
        Assert.Null(coordinator.LatestMicroRequest.ArrivalToleranceYalms);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(6.5f, 0f, 0f) });
        var movement = new MockMemApiMovement(world);
        var arbiter = new MovementArbiter(movement, new MockMemApiNavigation(world));
        var macro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(0f, 0f, 0f));
        var holdDecision = arbiter.Update(new Vector3(6.5f, 0f, 0f), coordinator.LatestMicroRequest, in macro, nowSec: 1.1f);
        Assert.Equal(MovementOwner.MicroSolver, holdDecision.Owner);
        Assert.False(holdDecision.LocalMovementActive);

        // 3. AoE 结束后：必须回归 MicroMovementRequest.None，释放给 MacroNavex，零打扰。
        var clearFrame = MakeFrame(2_000L, new Vector3(6.5f, 0f, 0f), inCombat: true, entities: []);
        coordinator.OnCombatFrame(in clearFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(MicroMovementRequest.None, coordinator.LatestMicroRequest);
        var resumed = arbiter.Update(new Vector3(6.5f, 0f, 0f), coordinator.LatestMicroRequest, in macro, nowSec: 2.0f);
        Assert.Equal(MovementOwner.MacroNavex, resumed.Owner);
    }

    [Fact]
    public void CoordinatorDoesNotEmitHoldPositionForDistantSafeAoeAndAllowsCombatAndMacroMovement()
    {
        var config = CreateEnabledConfig(asyncSolver: false);
        var data = new MockMemApiData();
        data.SetActionGeometry(CircleAoeActionId, new ActionGeometryInfo(CastType: 7, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: true));
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var hints = new MechanicsWorldHintsChannel();
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data),
            dispatcher,
            hints,
            new MechanicsUnplannedHitTracker());

        // 15y 外 5y 圆 AoE：玩家位于原点 (0,0)，距 AoE 边缘 10y（远大于安全保护带），不得下发 HoldPosition 冻结战斗走位与跑图。
        var distantCaster = MakeAoeCaster(BossId, CircleAoeActionId, new Vector3(15f, 0f, 0f), remainingMs: 2_500L);
        var frame = MakeFrame(1_000L, Vector3.Zero, inCombat: true, entities: [distantCaster]);
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.Equal(MicroMovementRequest.None, coordinator.LatestMicroRequest);
        Assert.False(coordinator.LatestMicroRequest.HoldPosition);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var nav = new MockMemApiNavigation(world) { IsAvailable = false };
        var arbiter = new MovementArbiter(movement, nav);

        // 1. 远距 AoE 下不阻断 CombatPositioning 走位。
        var combatPos = new CombatPositioningRequest(true, new Vector3(0f, 0f, 6f), 0.5f, PreferNavex: false, RequireCastProtection: false, "melee_engage");
        var combatDecision = arbiter.Update(Vector3.Zero, coordinator.LatestMicroRequest, in combatPos, MacroMovementRequest.None, nowSec: 1.0f);
        Assert.Equal(MovementOwner.CombatPositioning, combatDecision.Owner);
        Assert.True(combatDecision.LocalMovementActive);

        // 2. 远距 AoE 下不阻断 WallToWall 宏观跑图。
        var macro = new MacroMovementRequest(true, new Vector3(0f, 0f, 20f), StopDistanceYalms: 0.5f);
        var macroDecision = arbiter.Update(Vector3.Zero, coordinator.LatestMicroRequest, CombatPositioningRequest.None, in macro, nowSec: 1.1f);
        Assert.Equal(MovementOwner.MacroNavex, macroDecision.Owner);
        Assert.True(macroDecision.LocalMovementActive);
    }

    // ─────────────────────────── M-03 & M-04 ───────────────────────────

    [Fact]
    public void AsyncDispatcherSharesSingleCommitmentAcrossKernelsTriggersP0OnRisingEdgeOnlyAndClearsOnIdle()
    {
        var config = CreateEnabledConfig(asyncSolver: true);
        using var dispatcher = new MechanicsSolveDispatcher(config, new StopwatchComputeClock());

        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var h1 = HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, startSec: 3.5f, endSec: 5.0f, id: 801u);
        var h2 = HazardPrimitive.CreateCircle(new Vector2(0f, 8f), 2.5f, startSec: 3.5f, endSec: 5.0f, id: 802u);
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        // 帧 0（冷启 + 安全->危险上升沿）：先同步求出唯一权威承诺，再提交 P0Critical 给异步核。
        var r0 = dispatcher.SolveFrame(
            in domain,
            in arena,
            [h1, h2],
            GoalSpec.None(),
            in player,
            nowSec: 1.0f,
            sampledAtMs: 1_000L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: true);

        Assert.True(r0.NeedsMove);
        Assert.True(dispatcher.HasCommittedTarget);
        Assert.Equal(r0.TargetPoint, dispatcher.CommittedTargetXZ);
        Assert.Equal(ComputeTriggerPriority.P0Critical, dispatcher.LastSubmittedPriority);

        Assert.True(SpinWait.SpinUntil(() => dispatcher.GetStats().CompletedSolveCount > 0, millisecondsTimeout: 5_000));

        // 帧 1（持续在危险内，且交换危险数组顺序）：边沿哈希顺序无关，且无上升沿，必须降为 P1Cooperative（不抢占），目标与承诺一致。
        var r1 = dispatcher.SolveFrame(
            in domain,
            in arena,
            [h2, h1],
            GoalSpec.None(),
            in player,
            nowSec: 1.05f,
            sampledAtMs: 1_050L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: true);

        Assert.Equal(ComputeTriggerPriority.P1Cooperative, dispatcher.LastSubmittedPriority);
        Assert.True(
            Vector2.Distance(r0.TargetPoint, r1.TargetPoint) < 1.0f,
            $"Sync target {r0.TargetPoint} and async target {r1.TargetPoint} split across symmetric escape.");

        // 帧 2（进入安全空转路径）：必须清空唯一承诺源。
        _ = dispatcher.SolveFrame(
            in domain,
            in arena,
            ReadOnlySpan<HazardPrimitive>.Empty,
            GoalSpec.None(),
            in player,
            nowSec: 6.0f,
            sampledAtMs: 6_000L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: false);

        Assert.False(dispatcher.HasCommittedTarget);
        Assert.False(dispatcher.HasCommittedEmergencyTarget);
    }

    // ─────────────────────────── M-05 ───────────────────────────

    [Fact]
    public void StillnessWindowFlowsFromSinkThroughDispatcherToEmergencyStopWithoutSyncFallback()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 50.0f);
        sink.SetEncounterTimeOffset(40.0f);
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Pyretic,
            StartSec = 10.0f,
            EndSec = 13.0f,
            TargetPartyMask = PartyBitMask.All8
        });

        Assert.True(sink.StillnessWindow.IsActive);
        Assert.Equal(WorldSpecialMode.Pyretic, sink.StillnessWindow.Mode);
        Assert.InRange(sink.StillnessWindow.StartSec, 49.99f, 50.01f);
        Assert.InRange(sink.StillnessWindow.ScheduledEndSec, 52.99f, 53.01f);

        var config = CreateEnabledConfig(asyncSolver: true);
        using var dispatcher = new MechanicsSolveDispatcher(config, new StopwatchComputeClock());
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var aoeUnderFeet = HazardPrimitive.CreateCircle(Vector2.Zero, 6.0f, startSec: 50.5f, endSec: 54.0f, id: 851u);
        var castingPlayer = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.5f
        };

        var pyreticRes = dispatcher.SolveFrame(
            in domain,
            in arena,
            [aoeUnderFeet],
            GoalSpec.None(),
            in castingPlayer,
            nowSec: 50.5f,
            sampledAtMs: 50_500L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: true,
            stillnessWindow: sink.StillnessWindow);

        Assert.Equal(RealtimeGuardReason.StillnessEmergencyStop, dispatcher.LastGuardReason);
        Assert.Equal(MechanicsSolveMode.AsyncCommitted, dispatcher.LastSolveMode);
        Assert.False(pyreticRes.NeedsMove);
        Assert.True(pyreticRes.MustInterruptCast);
        Assert.Equal(0, dispatcher.GuardFallbackCount);

        // Acceleration (NoMovement) 必须停步但不强制断读条。
        sink.BeginFrame(nowSec: 50.0f);
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Acceleration,
            StartSec = 50.0f,
            EndSec = 52.0f,
            TargetPartyMask = PartyBitMask.All8
        });
        var accelRes = dispatcher.SolveFrame(
            in domain,
            in arena,
            [aoeUnderFeet],
            GoalSpec.None(),
            in castingPlayer,
            nowSec: 50.5f,
            sampledAtMs: 50_500L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: true,
            stillnessWindow: sink.StillnessWindow);

        Assert.Equal(RealtimeGuardReason.StillnessEmergencyStop, dispatcher.LastGuardReason);
        Assert.False(accelRes.NeedsMove);
        Assert.False(accelRes.MustInterruptCast);
    }

    // ─────────────────────────── M-06 ───────────────────────────

    [Fact]
    public void CoordinatorBlocksDeadNullPosOccupiedFramesPreservesEventCursorsOnFrameSkipAndResetsStageOnWipe()
    {
        // 1. 死亡 / 空坐标 / 过场占用拦截，绝不回退 Vector3.Zero 原点求解。
        var config = CreateEnabledConfig(asyncSolver: false);
        var data = new MockMemApiData();
        data.SetActionGeometry(CircleAoeActionId, new ActionGeometryInfo(CastType: 7, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: true));
        var capture = new StubEventCapture();
        var condition = new StubCondition();
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var hints = new MechanicsWorldHintsChannel();
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data, capture),
            dispatcher,
            hints,
            new MechanicsUnplannedHitTracker(),
            condition: condition);

        var aoeAtOrigin = MakeAoeCaster(BossId, CircleAoeActionId, Vector3.Zero, remainingMs: 2_000L);

        // 空坐标：绝对不得回退 Vector3.Zero 触发避险。
        var nullPosFrame = MakeFrame(1_000L, position: null, inCombat: true, entities: [aoeAtOrigin]);
        coordinator.OnCombatFrame(in nullPosFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(MicroMovementRequest.None, coordinator.LatestMicroRequest);
        Assert.False(hints.IsMechanicsSolverActive);

        // 死亡状态：必须立即释放请求与提示通道。
        var deadFrame = MakeFrame(1_100L, Vector3.Zero, inCombat: true, entities: [aoeAtOrigin], isDead: true);
        coordinator.OnCombatFrame(in deadFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(MicroMovementRequest.None, coordinator.LatestMicroRequest);
        Assert.False(hints.IsMechanicsSolverActive);

        // 切图/过场占用：必须立即释放。
        condition.Set(ConditionFlag.BetweenAreas51, true);
        var betweenAreasFrame = MakeFrame(1_200L, Vector3.Zero, inCombat: true, entities: [aoeAtOrigin]);
        coordinator.OnCombatFrame(in betweenAreasFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(MicroMovementRequest.None, coordinator.LatestMicroRequest);
        condition.Set(ConditionFlag.BetweenAreas51, false);

        // 2. OnFrameUnavailable 保留 AutoHazardSensor._lastSeqBySource，不重复摄入环形缓冲旧事件。
        capture.Pending =
        [
            new CombatEvent(CombatEventKind.MapEffect, BossId, 55001u, 2_000L, SourceOrdinal: 2, SourceSequence: 42UL, AuxiliaryValue: 1u)
            {
                EffectPositionYalms = new Vector3(1f, 0f, 0f)
            }
        ];
        var aliveFrame = MakeFrame(2_000L, Vector3.Zero, inCombat: true, entities: []);
        coordinator.OnCombatFrame(in aliveFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(1, coordinator.LastHazardCount);

        coordinator.OnFrameUnavailable();
        Assert.Equal(0, coordinator.LastHazardCount);
        Assert.Equal(MicroMovementRequest.None, coordinator.LatestMicroRequest);

        // 下一帧 capture 缓冲里仍是同一条 seq=42 的旧事件：由于游标被保留，不得重复摄入。
        var resumedFrame = MakeFrame(2_100L, Vector3.Zero, inCombat: true, entities: []);
        coordinator.OnCombatFrame(in resumedFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(0, coordinator.LastHazardCount);
    }

    [Fact]
    public void CoordinatorPreservesStageOnTrashResetButResetsStageToPhaseOneOnWipe()
    {
        var tempDir = CreateTempTwoStageDutyDirectory(territoryId: 9912u, gazeActionId: 0u);
        try
        {
            var config = CreateEnabledConfig(asyncSolver: false);
            config.Mechanics.CustomDutiesDirectory = tempDir;
            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            var hints = new MechanicsWorldHintsChannel();
            using var coordinator = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new MockMemApiData()),
                dispatcher,
                hints,
                new MechanicsUnplannedHitTracker());

            var boss = MakeBoss(BossId, Vector3.Zero, inCombat: true);
            var enterP2Event = new CombatEvent(CombatEventKind.CastStarted, BossId, 61001u, 1_100L, 1, 1);
            Assert.True(host.PrewarmTerritoryForReplay(9912u, TimeSpan.FromSeconds(30)));

            // 进入 P1 -> 触发转换至 P2。
            var f1 = MakeFrame(1_000L, Vector3.Zero, inCombat: true, territoryId: 9912u, entities: [boss]);
            coordinator.OnCombatFrame(in f1, false, false);
            Assert.Equal("P1", host.ActiveStageId);

            var f2 = MakeFrame(1_100L, Vector3.Zero, inCombat: true, territoryId: 9912u, entities: [boss], events: [enterP2Event]);
            coordinator.OnCombatFrame(in f2, false, false);
            Assert.Equal("P2", host.ActiveStageId);

            // 同区存活脱战（模拟小怪脱战）：应保留 P2 阶段。
            var fTrashEnd = MakeFrame(1_200L, Vector3.Zero, inCombat: false, territoryId: 9912u, entities: []);
            coordinator.OnCombatFrame(in fTrashEnd, false, false);
            Assert.Equal("P2", host.ActiveStageId);

            // 再次进入 P2 战斗并阵亡团灭 -> 重生脱战：必须复位回 P1（preserveStage: false）。
            var fP2Fight = MakeFrame(2_000L, Vector3.Zero, inCombat: true, territoryId: 9912u, entities: [boss]);
            coordinator.OnCombatFrame(in fP2Fight, false, false);
            Assert.Equal("P2", host.ActiveStageId);

            var fDead = MakeFrame(2_100L, Vector3.Zero, inCombat: true, territoryId: 9912u, entities: [boss], isDead: true);
            coordinator.OnCombatFrame(in fDead, false, false);

            var fRespawn = MakeFrame(2_200L, Vector3.Zero, inCombat: false, territoryId: 9912u, entities: [], isDead: false);
            coordinator.OnCombatFrame(in fRespawn, false, false);
            Assert.Equal("P1", host.ActiveStageId);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    // ─────────────────────────── M-07 ───────────────────────────

    [Fact]
    public void FacingPreLockGatesSuppressTargetFacingActionsAndSetsPreferFacingOverMove()
    {
        // 1. EncounterMechanicSink 对 Gaze/ForcedMarch/TemporalAnchor 统一按预锁向窗门控 SuppressTargetFacingActions。
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 10.0f);
        sink.SubmitKinematicsOverride(new KinematicsSpec { Kind = KinematicsKind.Gaze, OriginXZ = new Vector2(0f, -10f), StartSec = 10f, EndSec = 14f });
        Assert.False(sink.SuppressTargetFacingActions);

        sink.BeginFrame(nowSec: 13.80f);
        sink.SubmitKinematicsOverride(new KinematicsSpec { Kind = KinematicsKind.Gaze, OriginXZ = new Vector2(0f, -10f), StartSec = 10f, EndSec = 14f });
        Assert.True(sink.SuppressTargetFacingActions);

        sink.BeginFrame(nowSec: 20.80f);
        sink.SubmitKinematicsOverride(new KinematicsSpec { Kind = KinematicsKind.ForcedMarch, DirectionRad = 1.2f, StartSec = 18f, EndSec = 21f });
        Assert.Equal(1.2f, sink.LockedFacingRad);
        Assert.True(sink.SuppressTargetFacingActions);
        Assert.True(sink.ForbiddenDirectionsActive);

        sink.BeginFrame(nowSec: 30.75f);
        sink.SubmitTemporalAnchor(new TemporalAnchorSpec { HasFacingLock = true, LockFacingRad = -0.8f, FreezeBeforeSec = 31.0f, ReturnAtSec = 34.0f });
        Assert.Equal(-0.8f, sink.LockedFacingRad);
        Assert.True(sink.SuppressTargetFacingActions);
        Assert.True(sink.ForbiddenDirectionsActive);

        // 2. Coordinator 端到端凝视：早于预锁向窗不抑制面向技能；进入预锁向窗时设置 PreferFacingOverMove=true 并抑制面向技能。
        const uint GazeActionId = 62001u;
        var tempDir = CreateTempTwoStageDutyDirectory(territoryId: 9913u, gazeActionId: GazeActionId);
        try
        {
            var config = CreateEnabledConfig(asyncSolver: false);
            config.Mechanics.CustomDutiesDirectory = tempDir;
            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            var hints = new MechanicsWorldHintsChannel();
            using var coordinator = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new MockMemApiData()),
                dispatcher,
                hints,
                new MechanicsUnplannedHitTracker());

            var northBoss = MakeBoss(BossId, new Vector3(0f, 0f, -10f), inCombat: true);
            var gazeStart = new CombatEvent(CombatEventKind.CastStarted, BossId, GazeActionId, 10_000L, 1, 1);
            Assert.True(host.PrewarmTerritoryForReplay(9913u, TimeSpan.FromSeconds(30)));

            // t = 10.0s（凝视持续 4s -> EndSec = 14.0s，远离预锁向窗）：不得提前抑制面向技能或锁向。
            var northBossCasting = northBoss with { IsCasting = true, CastActionId = GazeActionId, CastRemainingMs = 4_000L, CastTotalMs = 4_000L };
            var fEarly = MakeFrame(10_000L, Vector3.Zero, inCombat: true, territoryId: 9913u, entities: [northBossCasting], events: [gazeStart], facingRad: MathF.PI);
            coordinator.OnCombatFrame(in fEarly, false, false);
            Assert.False(hints.LatestOutput.SuppressTargetFacingActions);
            Assert.Null(coordinator.LatestMicroRequest.LockedFacingRad);
            Assert.False(coordinator.LatestMicroRequest.PreferFacingOverMove);

            // t = 13.85s（距离 14.0s 结算仅 0.15s，位于预锁向窗内）：必须激活锁向、PreferFacingOverMove 与 SuppressTargetFacingActions。
            var fPreLock = MakeFrame(13_850L, Vector3.Zero, inCombat: true, territoryId: 9913u, entities: [northBoss], facingRad: MathF.PI);
            coordinator.OnCombatFrame(in fPreLock, false, false);
            Assert.True(hints.LatestOutput.SuppressTargetFacingActions);
            Assert.NotNull(coordinator.LatestMicroRequest.LockedFacingRad);
            Assert.True(coordinator.LatestMicroRequest.PreferFacingOverMove);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    // ─────────────────────────── M-08 ───────────────────────────

    [Fact]
    public void BossArenaGateUsesEnterExitHysteresisAndAcceptsEngagedUntargetableBoss()
    {
        var gate = new BossArenaGate();
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 10f);

        // 暂不可选且 IsHostile=false 的已进战首领也必须锁定交战态。
        var untargetableBoss = new EntitySnapshot(
            BossId, 100u, CombatEntityCategory.Friendly, Vector3.Zero, 3f, 0f,
            false, false, null, null, IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true,
            100u, 100u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var frame = MakeFrame(1_000L, new Vector3(11.5f, 0f, 0f), inCombat: true, entities: [untargetableBoss]);
        gate.Observe(in frame);
        Assert.True(gate.IsBossEngaged);

        // 进场门槛 -1.0y：-1.5y 处不得进入。
        Assert.False(gate.Allows(in arena, new Vector2(11.5f, 0f)));

        // 进入场内后（-0.5y >= -1.0y）：激活。
        Assert.True(gate.Allows(in arena, new Vector2(10.5f, 0f)));

        // 出场容差 -20.0y：被击退至 -2.0y / -10.0y 处仍保持激活，不翻转为 Unbounded。
        Assert.True(gate.Allows(in arena, new Vector2(12.0f, 0f)));
        Assert.True(gate.Allows(in arena, new Vector2(20.0f, 0f)));

        // 越过 -20.0y 退出阈值（-21.0y）：释放；随后回到 -1.5y 仍须满足进场阈值 -1.0y。
        Assert.False(gate.Allows(in arena, new Vector2(31.0f, 0f)));
        Assert.False(gate.Allows(in arena, new Vector2(11.5f, 0f)));
    }

    [Fact]
    public void BossArenaGatePreservesBoundedArenaOnT1200TransitionKnockbackAndRejectsFarRoom()
    {
        var gate = new BossArenaGate();
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f, 45f * (MathF.PI / 180f));
        var boss = new EntitySnapshot(
            BossId, 0x42A9u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 95f), 2.5f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            100u, 100u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var frame = MakeFrame(1_000L, new Vector3(100f, 0f, 107f), inCombat: true, entities: [boss]);
        gate.Observe(in frame);
        Assert.True(gate.IsBossEngaged);
        Assert.True(gate.Allows(in arena, new Vector2(100f, 107f)));

        // 复现 T1200 转场 2408 击倒至外圈出血地板（-7.32y / -9.59y / 角落 -14.14y）仍保持有界场地。
        Assert.True(gate.Allows(in arena, new Vector2(89.013f, 127.652f)));
        Assert.True(gate.Allows(in arena, new Vector2(95.048f, 136.889f)));
        Assert.True(gate.Allows(in arena, new Vector2(100f, 148.284f)));

        // 切换至远处其他房间（中心位移 > 25y）仍须拒绝。
        var farRoom = ArenaBounds.CreateRect(new Vector2(200f, 200f), 20f, 20f, 0f);
        Assert.False(gate.Allows(in farRoom, new Vector2(89.013f, 127.652f)));
    }

    [Theory]
    [InlineData(89.013f, 127.652f)]
    [InlineData(95.048f, 136.889f)]
    public void SolverReturnsInsideT1200ArenaImmediatelyDuringTurretCastWithNoHazards(float px, float pz)
    {
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f, 45f * (MathF.PI / 180f));
        var floorGrid = new DynamicFloorGrid();
        floorGrid.SetAnchorCenteredAt(new Vector2(100f, 100f), elevationY: 0f, preserveOverlap: false);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                floorGrid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, floorY: 0f);
        }
        floorGrid.RecomputeConnectivity(new Vector2(px, pz), isArenaUnbounded: false);

        var domain = new WalkableDomain(arena, corridorPatch: null, floorGrid);
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret;
        var player = new SolverPlayerState
        {
            Position = new Vector2(px, pz),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 2.0f,
            SlidecastWindowActive = false
        };

        var result = solver.Solve(
            workspace,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            HardConstraintBuffer.Empty,
            CombatValueField.None,
            in player,
            nowSec: 10.0f,
            in cfg,
            ReadOnlySpan<HazardPrimitive>.Empty,
            MobilityOptionBuffer.Empty);

        Assert.True(result.NeedsMove);
        Assert.True(result.MovePermittedNow);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, result.Regime);
        Assert.True(result.MustInterruptCast);
        Assert.True(arena.ContainsPlayer(result.TargetPoint));
    }

    [Fact]
    public void SolverRoutesAroundBlockingAoeWhenReturningToT1200ArenaFromOutside()
    {
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f, 45f * (MathF.PI / 180f));
        var outsidePos = new Vector2(89.013f, 127.652f);
        var directEdgePt = arena.ClampInside(outsidePos, applyPlayerInset: true);

        var floorGrid = new DynamicFloorGrid();
        floorGrid.SetAnchorCenteredAt(new Vector2(100f, 100f), elevationY: 0f, preserveOverlap: false);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
                floorGrid.SetCellState(gx, gz, DynamicFloorCellState.Walkable, floorY: 0f);
        }
        floorGrid.RecomputeConnectivity(outsidePos, isArenaUnbounded: false);

        var domain = new WalkableDomain(arena, corridorPatch: null, floorGrid);
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var blockingHazard = HazardPrimitive.CreateCircle(directEdgePt, radiusYalms: 4.5f, startSec: 10.5f, endSec: 15.0f, id: 9001u);
        ReadOnlySpan<HazardPrimitive> hazards = [blockingHazard];
        var player = SolverPlayerState.Standing(outsidePos, moveSpeedYalmsPerSec: 6.0f);

        var result = solver.Solve(
            workspace,
            in domain,
            hazards,
            HardConstraintBuffer.Empty,
            CombatValueField.None,
            in player,
            nowSec: 10.0f,
            in cfg,
            ReadOnlySpan<HazardPrimitive>.Empty,
            MobilityOptionBuffer.Empty);

        Assert.True(result.NeedsMove);
        Assert.True(arena.ContainsPlayer(result.TargetPoint));
        var hazardSdf = blockingHazard.SignedDistanceAt(result.TargetPoint, 11.0f);
        Assert.True(hazardSdf >= cfg.SafetyMarginYalms - 0.05f,
            $"Tier={result.Tier} Target={result.TargetPoint} directEdge={directEdgePt} hazardSdf={hazardSdf:F3} minSdf={result.TargetMinHazardSdf:F3} expanded={result.ExpandedSippNodes} wp={result.WaypointCount}");
    }

    [Fact]
    public void CoordinatorAppliesNoNavexCorridorPatchAndValidatesL0LandingViaSampler()
    {
        var patch = new RollingWalkablePatch { HasNavexSupport = false };
        patch.UpdateAnchor(Vector2.Zero, sessionEpoch: 0UL);
        // 西侧记录可行走足迹/安全区域，东侧 (+X) 显式标记 Blocked。
        for (var x = -9.0f; x <= 0.0f; x += 1.5f)
        {
            for (var z = -6.0f; z <= 6.0f; z += 1.5f)
                patch.ApplyProbeResult(new Vector2(x, z), isWalkable: true);
        }
        for (var x = 1.5f; x <= 9.0f; x += 1.5f)
        {
            for (var z = -6.0f; z <= 6.0f; z += 1.5f)
                patch.MarkBlockedAt(new Vector2(x, z));
        }

        var nav = new RejectFirstLandingNavStub();
        var sampler = new RollingPatchSampler(nav, patch);

        var config = CreateEnabledConfig(asyncSolver: false);
        var data = new MockMemApiData();
        data.SetActionGeometry(CircleAoeActionId, new ActionGeometryInfo(CastType: 7, EffectRange: 3, XAxisModifier: 0, Range: 30, TargetArea: true));
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            corridorPatch: patch,
            patchSampler: sampler);

        // 圆心偏东 (-0.2, 0) r=3：若忽略无 Navex 补丁会向东走（更近），启用补丁后不得选东侧 Blocked 格。
        var caster = MakeAoeCaster(BossId, CircleAoeActionId, new Vector3(-0.2f, 0f, 0f), remainingMs: 2_500L);
        var frame = MakeFrame(1_000L, Vector3.Zero, inCombat: true, entities: [caster]);
        coordinator.OnCombatFrame(in frame, false, false);

        Assert.True(coordinator.LatestMicroRequest.IsActive);
        var targetXZ = new Vector2(coordinator.LatestMicroRequest.TargetPoint3D.X, coordinator.LatestMicroRequest.TargetPoint3D.Z);
        Assert.NotEqual(WalkableCellState.Blocked, patch.GetCellState(targetXZ));

        // 2. 有 Navex 但东侧为未探测 Unknown 墙体：ValidateL0LandingPoint 必须拦截东侧 L0 落点并重解到西侧安全格。
        var probePatch = new RollingWalkablePatch { HasNavexSupport = true };
        probePatch.UpdateAnchor(Vector2.Zero, sessionEpoch: 1UL);
        for (var x = -9.0f; x <= 0.0f; x += 1.5f)
        {
            for (var z = -6.0f; z <= 6.0f; z += 1.5f)
                probePatch.ApplyProbeResult(new Vector2(x, z), isWalkable: true);
        }
        var probeNav = new RejectFirstLandingNavStub();
        var probeSampler = new RollingPatchSampler(probeNav, probePatch);
        using var probeHost = new EncounterHost(config, computeClock: clock);
        using var probeDispatcher = new MechanicsSolveDispatcher(config, clock);
        using var probeCoordinator = new MechanicsCoordinator(
            config,
            probeHost,
            new AutoHazardSensor(data),
            probeDispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            corridorPatch: probePatch,
            patchSampler: probeSampler);

        for (var tick = 0; tick < 3; tick++)
        {
            var tickFrame = MakeFrame(1_000L + (tick * 50L), Vector3.Zero, inCombat: true, entities: [caster]);
            probeCoordinator.OnCombatFrame(in tickFrame, false, false);
            if (probeCoordinator.LatestMicroRequest.TargetPoint3D.X <= 0.6f)
                break;
        }
        Assert.True(probeCoordinator.LatestMicroRequest.IsActive);
        Assert.True(probeNav.GroundContainsQueryCount > 0);
        Assert.True(
            probeCoordinator.LatestMicroRequest.TargetPoint3D.X <= 0.6f,
            $"Expected L0 validation to reject unwalkable east Unknown cells and converge west, got X={probeCoordinator.LatestMicroRequest.TargetPoint3D.X:F2}");
    }

    // ─────────────────────────── M-09 ───────────────────────────

    private sealed class TowerModule() : EncounterModule(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, -1)]
    public void OnlyAnObservedPartyPositionCanCoverTheTowerAtTheOrigin(bool positionKnown, int expectedSlot)
    {
        var module = new TowerModule();
        var towers = new TowerComponent(module);
        var tower = new TowerSpec { RadiusYalms = 3f, MinSoakers = 1, MaxSoakers = 1, ResolveAtSec = 7f };
        towers.AddTower(tower with { SourceEntityId = 200, PosXZ = Vector2.Zero });
        towers.AddTower(tower with { SourceEntityId = 201, PosXZ = new(12f, 0f) });
        var sink = new EncounterMechanicSink();
        var world = new EncounterWorldView { NowSec = 1f, PlayerSlot = 0, RunState = module.RunState };
        towers.Emit(in world, sink);

        var self = new Vector3(5f, 0f, 0f);
        PartyMemberSnapshot[] party =
        [
            new() { Slot = 1, ObjectId = LocalPlayerId, PositionYalms = self, IsDead = false },
            new() { Slot = 2, ObjectId = 302, PositionYalms = positionKnown ? Vector3.Zero : null, IsDead = false },
            new() { Slot = 3, ObjectId = 303, PositionYalms = new Vector3(12f, 0f, 0f), IsDead = false }
        ];
        var frame = MakeFrame(1_000, self, true, party: party);
        var roster = PartyPositionResolver.ResolveDeterministic(in frame);
        Span<SlotMemberState> members = stackalloc SlotMemberState[8];
        var count = CombatObjectiveBuilder.FillSlotMembers(in frame, in roster, new AllyKinematicsTracker(),
            new Vector2(self.X, self.Z), false, false, Vector2.Zero, 0f, members);
        var result = new CombinatorialSlotSolver().Solve(sink.SlotAssignments[0], DutyStrategyRuntime.Default, members[..count], 1f);

        Assert.Equal(expectedSlot, result.SelfSlotIndex);
    }

    [Fact]
    public void FillSlotMembersUsesRealPartySlotIndexAndEvaluateSlotsAppliesActiveStrategyAndEarliestStage()
    {
        var tempDir = CreateTempStrategyDutyDirectory(territoryId: 9914u);
        try
        {
            var config = CreateEnabledConfig(asyncSolver: false);
            config.Mechanics.CustomDutiesDirectory = tempDir;
            config.Mechanics.ActiveStrategyProfileId = "CustomCCW";
            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock);
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coordinator = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new MockMemApiData()),
                dispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());

            // 1. EncounterHost 必须烘焙实际选中的 DutyStrategyRuntime 而非固定 Default。
            var initFrame = MakeFrame(1_000L, Vector3.Zero, inCombat: true, territoryId: 9914u, entities: []);
            coordinator.OnCombatFrame(in initFrame, false, false);
            Assert.Equal("CustomCCW", host.ActiveStrategyRuntime.StrategyId);
            Assert.False(host.ActiveStrategyRuntime.PreferClockwise);
            Assert.Equal(0, host.ActiveStrategyRuntime.GetRoleRank(PartyPosition.D4));

            // 2. FillSlotMembers：本机在小队第 5 位（0-based 索引 4），PartySlotIndex 必须保留真实槽位 4 而非被压到 0。
            PartyMemberSnapshot[] party =
            [
                new(1, 301UL, JobId.Paladin, 100, 100u, 100u, 100u, 100u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(-4f, 0f, 0f), ResolvedPartyPosition = PartyPosition.MT },
                new(2, 302UL, JobId.Warrior, 100, 100u, 100u, 100u, 100u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(-3f, 0f, 0f), ResolvedPartyPosition = PartyPosition.ST },
                new(3, 303UL, JobId.WhiteMage, 100, 100u, 100u, 100u, 100u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(-2f, 0f, 0f), ResolvedPartyPosition = PartyPosition.H1 },
                new(4, 304UL, JobId.Scholar, 100, 100u, 100u, 100u, 100u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(-1f, 0f, 0f), ResolvedPartyPosition = PartyPosition.H2 },
                new(5, LocalPlayerId, JobId.BlackMage, 100, 100u, 100u, 100u, 100u, false) { Role = JobRole.MagicDps, PositionYalms = Vector3.Zero, ResolvedPartyPosition = PartyPosition.D4 },
                new(6, 306UL, JobId.Samurai, 100, 100u, 100u, 100u, 100u, false) { Role = JobRole.MeleeDps, PositionYalms = new Vector3(1f, 0f, 0f), ResolvedPartyPosition = PartyPosition.D1 }
            ];
            var slotFrame = MakeFrame(1_100L, Vector3.Zero, inCombat: true, territoryId: 9914u, entities: [], party: party) with
            {
                Player = MakeFrame(1_100L, Vector3.Zero, inCombat: true, territoryId: 9914u, entities: []).Player with
                {
                    JobId = JobId.BlackMage,
                    Role = JobRole.MagicDps,
                    PartyPosition = PartyPosition.D4
                }
            };
            var roster = PartyPositionResolver.ResolveDeterministic(in slotFrame);
            Span<SlotMemberState> members = new SlotMemberState[8];
            var memberCount = coordinator.FillSlotMembers(in slotFrame, in roster, Vector2.Zero, false, false, Vector2.Zero, 0f, members);

            Assert.Equal(6, memberCount);
            Assert.True(members[0].IsSelf);
            Assert.Equal(4, members[0].PartySlotIndex);
            Assert.Equal(0, members[1].PartySlotIndex);
            Assert.Equal(5, members[5].PartySlotIndex);

            // 3. EvaluateSlotsForSpecs：后发先至的早阶段（ResolveAtSec=15s, StageIndex=0）必须优先于晚阶段（25s, StageIndex=1）成为主 slotGoal。
            var lateSlots = default(SlotCandidateBuffer8);
            lateSlots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(10f, 10f), CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.D4, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
            var earlySlots = default(SlotCandidateBuffer8);
            earlySlots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = new Vector2(-5f, -5f), CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.D4, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };

            ReadOnlySpan<SlotAssignmentSpec> unsortedSpecs =
            [
                new SlotAssignmentSpec { RuleId = 20u, StageIndex = 1, SlotCount = 1, ResolveAtSec = 25f, AllowedPartyMask = PartyBitMask.FromSlot(4), Slots = lateSlots },
                new SlotAssignmentSpec { RuleId = 10u, StageIndex = 0, SlotCount = 1, ResolveAtSec = 15f, AllowedPartyMask = PartyBitMask.FromSlot(4), Slots = earlySlots }
            ];
            Span<Vector2> nextAnchors = stackalloc Vector2[4];
            Span<float> nextDeadlines = stackalloc float[4];

            var hasGoal = coordinator.EvaluateSlotsForSpecs(
                unsortedSpecs,
                in slotFrame,
                in roster,
                Vector2.Zero,
                nowSec: 1.1f,
                selfIsCasting: false,
                selfHasActiveStationAnchor: false,
                selfStationCenterXZ: Vector2.Zero,
                selfStationRadiusYalms: 0f,
                out var slotGoal,
                out var mandatory,
                out var deadlineSec,
                nextAnchors,
                nextDeadlines,
                out var nextCount);

            Assert.True(hasGoal);
            Assert.True(mandatory);
            Assert.Equal(new Vector2(-5f, -5f), slotGoal.TargetPosition);
            Assert.Equal(15f, deadlineSec);
            Assert.Equal(1, nextCount);
            Assert.Equal(new Vector2(10f, 10f), nextAnchors[0]);
            Assert.Equal(25f, nextDeadlines[0]);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    // ─────────────────────────── M-10 ───────────────────────────

    [Fact]
    public void HintsAdapterSetsIsMoveToAddOnlyFlagOnCasterMobilityHints()
    {
        var result = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            TargetPoint = new Vector2(5f, 0f),
            NextWaypoint = new Vector2(5f, 0f),
            Tier = SolveTier.L0Analytic
        };

        var withAddFlag = MechanicsSolverHintsAdapter.Convert(
            in result,
            MechanicsSolverHintsContext.Create(1_000L, isMovingToSafety: true) with { IsMoveToAddOnly = true });
        Assert.True((withAddFlag.WorldHints.CasterMobility.Flags & CasterMobilityFlags.IsMoveToAddOnly) != 0);

        var withoutAddFlag = MechanicsSolverHintsAdapter.Convert(
            in result,
            MechanicsSolverHintsContext.Create(1_000L, isMovingToSafety: true) with { IsMoveToAddOnly = false });
        Assert.True((withoutAddFlag.WorldHints.CasterMobility.Flags & CasterMobilityFlags.IsMoveToAddOnly) == 0);
    }

    // ─────────────────────────── Helpers ───────────────────────────

    private static Configuration CreateEnabledConfig(bool asyncSolver)
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = asyncSolver;
        return config;
    }

    private static CombatFrame MakeFrame(
        long sampledAtMs,
        Vector3? position,
        bool inCombat,
        uint territoryId = 0u,
        EntitySnapshot[]? entities = null,
        CombatEvent[]? events = null,
        PartyMemberSnapshot[]? party = null,
        bool isDead = false,
        float facingRad = 0f) => new()
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, InCombat = inCombat },
            Player = new PlayerSnapshot(
                LocalPlayerId,
                JobId.Samurai,
                100,
                position,
                facingRad,
                isDead ? 0u : 100_000u,
                100_000u,
                10_000u,
                10_000u,
                IsDead: isDead,
                InCombat: inCombat),
            Entities = entities ?? [],
            Party = party ?? [],
            Events = events is { Length: > 0 }
                ? new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
                : default
        };

    private static EntitySnapshot MakeBoss(ulong objectId, Vector3 pos, bool inCombat) => new(
        objectId, 500u, CombatEntityCategory.Hostile, pos, 2f, 0f,
        false, false, null, null, true, true, false, inCombat,
        1_000_000u, 1_000_000u, 0u, 0u, null)
    {
        IsBoss = true
    };

    private static EntitySnapshot MakeAoeCaster(ulong objectId, uint actionId, Vector3 castLoc, long remainingMs) => new(
        objectId, 500u, CombatEntityCategory.Hostile, castLoc, 1f, 0f,
        false, true, actionId, remainingMs, true, true, false, true,
        100_000u, 100_000u, 0u, 0u, null)
    {
        CastLocation = castLoc,
        CastTotalMs = remainingMs
    };

    private static string CreateTempTwoStageDutyDirectory(uint territoryId, uint gazeActionId)
    {
        var dir = Path.Combine(Path.GetTempPath(), "ae4-w2b-mech-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(dir, "duties", "test_two_stage", "scripts");
        Directory.CreateDirectory(scriptDir);

        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "test_two_stage",
                    TerritoryId = territoryId,
                    HasCustomScript = true
                }
            ]
        };
        var manifestDir = Path.Combine(dir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));

        var gazeInit = gazeActionId != 0u
            ? $"ActivatePersistentComponent(new Gaze(this, {gazeActionId}u));"
            : string.Empty;
        File.WriteAllText(Path.Combine(scriptDir, "TwoStageScript.cs"), $$"""
            using AEAssist4.Mechanics;

            namespace TestTwoStageScripts;

            public sealed class TwoStageScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "test_two_stage";
                public uint TerritoryId => {{territoryId}}u;

                public TwoStageScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 15f))
                {
                    RegisterComponents();
                }

                protected override void OnInitializeComponents() => RegisterComponents();

                private void RegisterComponents()
                {
                    {{gazeInit}}
                    ActivatePersistentComponent(new TransitionWatcher(this));
                }

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "p1"));
                    b.Phase("P2", p => p.Timeout(2u, 999f, "p2"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                private sealed class TransitionWatcher(EncounterModule module) : EncounterComponent(module)
                {
                    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                    {
                        if (cast.ActionId == 61001u)
                        {
                            Module.StateMachine.ForcePhase("P2", Module, nowSec);
                            Module.SetCurrentBounds(ArenaBoundsSpec.Circle(Vector2.Zero, 10f));
                        }
                    }
                }
            }
            """);
        return dir;
    }

    private static string CreateTempStrategyDutyDirectory(uint territoryId)
    {
        var dir = Path.Combine(Path.GetTempPath(), "ae4-w2b-strat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "strategies"));

        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "test_strategy_duty",
                    TerritoryId = territoryId,
                    StrategiesFile = "strategies/test_strategy_duty.strategies.json"
                }
            ]
        };
        var manifestDir = Path.Combine(dir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));

        var strategies = new DutyStrategiesDocument
        {
            DutyKey = "test_strategy_duty",
            Strategies =
            [
                new DutyStrategyProfile
                {
                    DutyKey = "test_strategy_duty",
                    StrategyId = "CustomCCW",
                    DisplayName = "Custom CCW",
                    PreferClockwise = false,
                    RolePriorityOrder =
                    [
                        PartyPosition.D4, PartyPosition.D3, PartyPosition.D2, PartyPosition.D1,
                        PartyPosition.H1, PartyPosition.H2, PartyPosition.MT, PartyPosition.ST
                    ]
                }
            ]
        };
        File.WriteAllText(
            Path.Combine(dir, "strategies", "test_strategy_duty.strategies.json"),
            JsonSerializer.Serialize(strategies));
        return dir;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class StubEventCapture : IMemApiCombatEventCapture
    {
        public CombatEvent[] Pending { get; set; } = [];
        public void Start() { }
        public void Stop() { }
        public void AdvancePublished(int count) { }

        public int CopyPendingEvents(Span<CombatEvent> destination, out bool overflowed)
        {
            overflowed = false;
            var n = Math.Min(Pending.Length, destination.Length);
            Pending.AsSpan(0, n).CopyTo(destination);
            return n;
        }
    }

    private sealed class StubCondition : ICondition
    {
        private readonly HashSet<ConditionFlag> _flags = [];

        public void Set(ConditionFlag flag, bool value)
        {
            if (value) _flags.Add(flag);
            else _flags.Remove(flag);
        }

        public int MaxEntries => 0;
        public nint Address => nint.Zero;
        public bool this[ConditionFlag flag] => _flags.Contains(flag);
        public bool this[int flag] => _flags.Contains((ConditionFlag)flag);
        public IReadOnlySet<ConditionFlag> AsReadOnlySet() => _flags;
        public bool Any() => _flags.Count > 0;
        public bool Any(params ConditionFlag[] flags) => flags.Any(_flags.Contains);
        public bool AnyExcept(params ConditionFlag[] except) => _flags.Any(f => !except.Contains(f));
        public bool OnlyAny(params ConditionFlag[] other) => _flags.All(other.Contains);
        public bool EqualTo(params ConditionFlag[] other) => _flags.SetEquals(other);
        public event ICondition.ConditionChangeDelegate? ConditionChange { add { } remove { } }
    }

    private sealed class RejectFirstLandingNavStub : IMemApiNavigation
    {
        public int GroundContainsQueryCount { get; private set; }
        public bool IsAvailable => true;
        public long SessionEpoch => 1L;
        public bool IsGroundReady => true;

        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f)
        {
            GroundContainsQueryCount++;
            return point.X <= 0.5f;
        }

        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => point;
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => true;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => true;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) => 0UL;
        public bool PlanCancel(ulong planId) => false;
        public NavigationPlanInfo? PlanGetInfo(ulong planId) => null;
        public void PlanRelease(ulong planId) { }
    }
}
