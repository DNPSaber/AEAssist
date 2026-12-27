using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// V2.0 黑魔炮台 P0 安全回归测试：魔纹穿线（BtL）弦线段扫描、Priority 5↔11 读条竞态防护、
/// BuildResultFromPlan 重门控、SyncRealtimeGuard 炮台回退以及 HoldPolicyMode 软偏置。
/// </summary>
public sealed class TurretP0V2SafetyTests
{
    private const uint EntityDataIdLeyLines = 0x179u;
    private const uint TestDonutAoeActionId = 9002u;

    private static readonly WalkableDomain WideArena =
        WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));

    [Fact]
    public void BetweenTheLinesSegmentSweepRejectsChordCrossingActiveDonutRing()
    {
        var center = Vector2.Zero;
        var playerOutsideDonut = new Vector2(22f, 0f);
        ReadOnlySpan<HazardPrimitive> donut =
        [
            HazardPrimitive.CreateDonut(center, innerRadiusYalms: 5f, outerRadiusYalms: 20f, startSec: 0f, endSec: 5f)
        ];

        // 终点圆心安全，但弦路径穿越 [5, 20] 月环。
        Assert.False(MechanicsCoordinator.IsSegmentSafeForTeleport(
            in WideArena, donut, playerOutsideDonut, center, fromSec: 0f, toSec: 1.5f, margin: 0.25f));

        // 无障碍时弦路径安全。
        Assert.True(MechanicsCoordinator.IsSegmentSafeForTeleport(
            in WideArena, ReadOnlySpan<HazardPrimitive>.Empty, playerOutsideDonut, center, fromSec: 0f, toSec: 1.5f, margin: 0.25f));

        // 弦路径穿越中间窄矩形同样必须拒绝。
        ReadOnlySpan<HazardPrimitive> wall =
        [
            HazardPrimitive.CreateRect(new Vector2(10f, 0f), facingRadians: 0f, lengthYalms: 10f, halfWidthYalms: 1.5f, backLengthYalms: 10f, startSec: 0f, endSec: 5f)
        ];
        Assert.False(MechanicsCoordinator.IsSegmentSafeForTeleport(
            in WideArena, wall, playerOutsideDonut, center, fromSec: 0f, toSec: 1.5f, margin: 0.25f));

        // 穿越不可行走空洞同样必须拒绝。
        var arenaWithHole = WalkableDomain.FromArena(
            ArenaBounds.CreateComposite(
                ArenaBounds.CreateCircle(Vector2.Zero, 30f),
                [ArenaBounds.CreateCircle(new Vector2(11f, 0f), 3f)]));
        Assert.False(MechanicsCoordinator.IsSegmentSafeForTeleport(
            in arenaWithHole, ReadOnlySpan<HazardPrimitive>.Empty, playerOutsideDonut, center, fromSec: 0f, toSec: 1.5f, margin: 0.25f));
    }

    [Fact]
    public void MechanicsCoordinatorMarksBetweenTheLinesUnsafeAcrossActiveTwentyYalmDonut()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var sensor = new AutoHazardSensor(data: new DonutAoeDataStub());
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            sensor,
            new MechanicsSolveDispatcher(config, clock),
            hintsChannel,
            new MechanicsUnplannedHitTracker());

        EntitySnapshot bossCast = new(
            ObjectId: 100UL,
            DataId: 500u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: Vector3.Zero,
            HitboxRadiusYalms: 2.0f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: true,
            CastActionId: TestDonutAoeActionId,
            CastRemainingMs: 1_000L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: 1UL);

        EntitySnapshot leyLines = new(
            ObjectId: 200UL,
            DataId: EntityDataIdLeyLines,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: Vector3.Zero,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: false,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 0u,
            MaxHp: 0u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null)
        {
            OwnerObjectId = 1UL
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1_000L },
            Encounter = new EncounterSnapshot { TerritoryId = 9999u },
            Player = new PlayerSnapshot(
                ObjectId: 1UL,
                JobId: JobId.BlackMage,
                Level: 100,
                PositionYalms: new Vector3(22f, 0f, 0f),
                FacingRadians: 0f,
                CurrentHp: 50_000u,
                MaxHp: 50_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                InCombat: true)
            {
                Role = JobRole.MagicDps
            },
            Entities = new[] { bossCast, leyLines },
            Statuses = new[] { new StatusSnapshot(TargetObjectId: 1UL, StatusId: 737u, SourceObjectId: 1UL, RemainingMs: 15_000L, Stacks: null) }
        };

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        var mobility = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.True(mobility.HasActiveStationAnchor);
        Assert.True(mobility.IsStationAnchorCenterSafe);
        // 7419 实际提交使用滑行安全探针，魔纹中心安全不代表能穿过当前月环。
        Assert.True(MovementActionCatalog.RequiresSegmentPathSafety(7419u));
        Assert.True(hintsChannel.IsMechanicsSolverActive);
        Assert.False(hintsChannel.IsDashSafe(in frame, new Vector3(22f, 0f, 0f), Vector3.Zero, isBlink: false));
        Assert.False(mobility.IsStationReturnPathSafe);
    }

    [Fact]
    public void MechanicsCoordinatorRejectsLeyLinesAndBetweenTheLinesForDeferredLongCastDonut()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var sensor = new AutoHazardSensor(data: new DonutAoeDataStub());
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            sensor,
            new MechanicsSolveDispatcher(config, clock),
            hintsChannel,
            new MechanicsUnplannedHitTracker());

        // 模拟 FRU 40203 5.7s 读条月环：StartSec = now + 5.35s，远大于旧 1.5s 视界但落在求解器 6.0s L0 视界内。
        EntitySnapshot bossCast = new(
            ObjectId: 100UL,
            DataId: 500u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(93.19f, 0f, 93.61f),
            HitboxRadiusYalms: 2.0f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: true,
            CastActionId: TestDonutAoeActionId,
            CastRemainingMs: 5_700L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: 1UL);

        // 魔纹圆心在 [5, 20] 月环危险带内（距 Boss 约 16.1y），玩家已在月环外安全区（约 20.3y）。
        EntitySnapshot leyLinesInRing = new(
            ObjectId: 200UL,
            DataId: EntityDataIdLeyLines,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: new Vector3(108.5f, 0f, 98.6f),
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: false,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 0u,
            MaxHp: 0u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null)
        {
            OwnerObjectId = 1UL
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1_000L },
            Encounter = new EncounterSnapshot { TerritoryId = 9999u },
            Player = new PlayerSnapshot(
                ObjectId: 1UL,
                JobId: JobId.BlackMage,
                Level: 100,
                PositionYalms: new Vector3(112.49f, 0f, 99.91f),
                FacingRadians: 0f,
                CurrentHp: 50_000u,
                MaxHp: 50_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                InCombat: true)
            {
                Role = JobRole.MagicDps
            },
            Entities = new[] { bossCast, leyLinesInRing },
            Statuses = new[] { new StatusSnapshot(TargetObjectId: 1UL, StatusId: 737u, SourceObjectId: 1UL, RemainingMs: 15_000L, Stacks: null) }
        };

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        var ringMobility = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.True(ringMobility.HasActiveStationAnchor);
        Assert.False(ringMobility.IsStationAnchorCenterSafe);
        Assert.False(ringMobility.IsStationReturnPathSafe);

        // 魔纹圆心在安全内圈时圆心安全，但穿越 5.7s 读条月环的弦路径仍必须拒绝穿线。
        EntitySnapshot leyLinesInHole = leyLinesInRing with { PositionYalms = new Vector3(93.19f, 0f, 93.61f) };
        var holeFrame = frame with { Entities = new[] { bossCast, leyLinesInHole } };
        coordinator.OnCombatFrame(in holeFrame, isCombatPaused: false, isCombatStopped: false);

        var holeMobility = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.True(holeMobility.HasActiveStationAnchor);
        Assert.True(holeMobility.IsStationAnchorCenterSafe);
        Assert.True(holeMobility.IsStationReturnPathSafe);
    }

    [Fact]
    public void IsSolverLeavingLeyLinesFlagsOnlyMovesLeavingLeyLinesDisk()
    {
        var center = new Vector2(100f, 100f);
        const float radius = 2.85f;

        var hold = new SolverResult
        {
            PlanNeedsMove = false,
            NeedsMove = false,
            Regime = CasterMovementRegime.TurretHold,
            TargetPoint = new Vector2(115f, 100f)
        };
        Assert.False(MechanicsCoordinator.IsSolverLeavingStationAnchor(in hold, center, radius));

        var microAdjustInside = new SolverResult
        {
            PlanNeedsMove = true,
            NeedsMove = true,
            Regime = CasterMovementRegime.SlidecastRatchet,
            TargetPoint = new Vector2(102f, 100f)
        };
        Assert.False(MechanicsCoordinator.IsSolverLeavingStationAnchor(in microAdjustInside, center, radius));

        var plannedExitOutside = new SolverResult
        {
            PlanNeedsMove = true,
            NeedsMove = false,
            Regime = CasterMovementRegime.SlidecastRatchet,
            TargetPoint = new Vector2(106f, 100f)
        };
        Assert.True(MechanicsCoordinator.IsSolverLeavingStationAnchor(in plannedExitOutside, center, radius));

        var emergencyExitOutside = new SolverResult
        {
            PlanNeedsMove = true,
            NeedsMove = true,
            Regime = CasterMovementRegime.EmergencyBreak,
            TargetPoint = new Vector2(112f, 100f)
        };
        Assert.True(MechanicsCoordinator.IsSolverLeavingStationAnchor(in emergencyExitOutside, center, radius));
    }

    [Fact]
    public void MovementArbiterStopsTurretRequestDuringLiveCastUnlessEmergencyBreakAllowed()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        var plannedInstant = new SolverResult
        {
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            Regime = CasterMovementRegime.PlannedInstant,
            NextWaypoint = new Vector2(8f, 0f),
            TargetPoint = new Vector2(8f, 0f)
        };
        var nonEmergencyReq = MicroMovementRequest.FromSolverResult(
            in plannedInstant, playerY: 0f, hasActiveHazard: true, isTurretMode: true);
        Assert.False(nonEmergencyReq.AllowEmergencyBreak);

        // Priority 11 检测到刚起读条且不在滑步窗内：必须立即 Stop() 且不位移。
        var dBlocked = arbiter.Update(
            Vector3.Zero, in nonEmergencyReq, MacroMovementRequest.None, nowSec: 1.0f, isCastingOutsideSlidecast: true);
        Assert.False(dBlocked.LocalMovementActive);
        Assert.False(movement.IsOverrideActive);

        // 紧急打断（EmergencyBreak）仍必须允许在读条期间移动保命。
        var emergency = plannedInstant with
        {
            Regime = CasterMovementRegime.EmergencyBreak,
            MustInterruptCast = true
        };
        var emergencyReq = MicroMovementRequest.FromSolverResult(
            in emergency, playerY: 0f, hasActiveHazard: true, isTurretMode: true);
        Assert.True(emergencyReq.AllowEmergencyBreak);

        var dEmergency = arbiter.Update(
            Vector3.Zero, in emergencyReq, MacroMovementRequest.None, nowSec: 1.1f, isCastingOutsideSlidecast: true);
        Assert.True(dEmergency.LocalMovementActive);
        Assert.True(movement.IsOverrideActive);
    }

    [Fact]
    public void BuildResultFromPlanReGatesStaleMovePermissionWhenLiveCastStartedOutsideSlidecast()
    {
        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            Regime = CasterMovementRegime.PlannedInstant,
            SolvedAtSec = 1.0f,
            SlackToDeadlineSec = 2.0f,
            TimeUntilMandatoryMoveSec = 1.5f,
            TargetPointXZ = new Vector2(6f, 0f),
            SegmentCount = 1
        };
        plan.Segments[0] = new TrajectorySegment { StartXZ = Vector2.Zero, EndXZ = new Vector2(6f, 0f) };

        var guard = new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan,
            NeedsMove = true,
            TargetPointXZ = new Vector2(6f, 0f)
        };
        var castingOutside = new SolverPlayerState
        {
            Position = Vector2.Zero,
            IsCasting = true,
            RemainingCastSec = 1.8f,
            SlidecastWindowActive = false
        };

        var blocked = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in castingOutside, nowSec: 1.02f);
        Assert.True(blocked.PlanNeedsMove);
        Assert.False(blocked.MovePermittedNow);
        Assert.False(blocked.NeedsMove);

        // 进入滑步窗后恢复放行。
        var inSlidecast = castingOutside with { RemainingCastSec = 0.35f, SlidecastWindowActive = true };
        var allowedSlide = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in inSlidecast, nowSec: 1.02f);
        Assert.True(allowedSlide.MovePermittedNow);
        Assert.True(allowedSlide.NeedsMove);

        // EmergencyBreak 或 ForceCancelCast 无条件放行。
        plan.Regime = CasterMovementRegime.EmergencyBreak;
        var allowedEmergency = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in castingOutside, nowSec: 1.02f);
        Assert.True(allowedEmergency.MovePermittedNow);
        Assert.True(allowedEmergency.NeedsMove);

        plan.Regime = CasterMovementRegime.PlannedInstant;
        var forceGuard = guard with { ForceCancelCast = true };
        var allowedForce = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in forceGuard, in castingOutside, nowSec: 1.02f);
        Assert.True(allowedForce.MovePermittedNow);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, allowedForce.Regime);
    }

    [Fact]
    public void SyncRealtimeGuardPreservesTurretGatingOnFallbackAndStillBreaksOnNegativeSlack()
    {
        var budget = new LatencyBudgetModel(0f, hasRttSample: true);
        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            Epoch = 1UL,
            Generation = 1L,
            InputSampledAtMs = 0L,
            SolvedAtSec = 0f,
            CommitAtSec = 0f,
            SegmentCount = 1,
            TargetPointXZ = Vector2.Zero
        };
        plan.Segments[0] = new TrajectorySegment { DepartAtSec = 0f, ArriveAtSec = 5f, StartXZ = Vector2.Zero, EndXZ = Vector2.Zero };

        // 远期危险（slack > 0）+ 陈旧方案触发 PlanStaleFallback。
        ReadOnlySpan<HazardPrimitive> futureHazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 6.5f, startSec: 4.5f, endSec: 5.5f)
        ];

        var guardNonTurret = new SyncRealtimeGuard();
        var inputNonTurret = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 300L,
            NowSec = 0.30f,
            SelfPositionXZ = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.8f,
            SlidecastWindowActive = false,
            LatencyBudget = budget,
            WalkableDomain = WideArena,
            Goal = GoalSpec.None(),
            TurretModeEnabled = false
        };
        var resNonTurret = guardNonTurret.Evaluate(in inputNonTurret, futureHazards, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.Equal(RealtimeGuardReason.PlanStaleFallback, resNonTurret.Reason);
        Assert.True(resNonTurret.NeedsMove);

        var guardTurret = new SyncRealtimeGuard();
        var inputTurret = inputNonTurret with { TurretModeEnabled = true };
        var resTurret = guardTurret.Evaluate(in inputTurret, futureHazards, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.Equal(RealtimeGuardReason.PlanStaleFallback, resTurret.Reason);
        Assert.False(resTurret.NeedsMove);
        Assert.False(resTurret.ForceCancelCast);

        // 紧急负宽裕（slack < 0）：炮台模式下仍必须打断并移动逃生。
        ReadOnlySpan<HazardPrimitive> urgentHazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 10.0f, startSec: 0.40f, endSec: 2.0f)
        ];
        var guardUrgent = new SyncRealtimeGuard();
        var resUrgent = guardUrgent.Evaluate(in inputTurret, urgentHazards, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.True(resUrgent.GuardFallbackActive);
        Assert.True(resUrgent.NeedsMove);
        Assert.True(resUrgent.ForceCancelCast);
    }

    [Fact]
    public void HoldPolicyModeAppliesSoftBiasWithoutOverridingEmergencyBreak()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();

        // 1. 读条中、1 步滑步距离 (~2.0y)、slackSec > 0 但 sCur 略小于 0 (~ -0.15s)：
        //    Default -> EmergencyBreak；PreferStay -> 软偏置保住滑步棘轮/读条。
        ReadOnlySpan<HazardPrimitive> tightSafeHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-2.0f, 0f), 3.8f, startSec: 2.0f, endSec: 3.0f)
        ];
        var castingTight = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.85f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.5f
        };

        var defaultCfg = SolverConfig.CasterTurret with { HoldPolicyMode = TimelineTurretHoldMode.Default };
        var preferStayCfg = SolverConfig.CasterTurret with { HoldPolicyMode = TimelineTurretHoldMode.PreferStay };
        var immediateCfg = SolverConfig.CasterTurret with { HoldPolicyMode = TimelineTurretHoldMode.ImmediateMove };
        var allowSlideCfg = SolverConfig.CasterTurret with { HoldPolicyMode = TimelineTurretHoldMode.AllowSlidecast };

        var resDefaultTight = solver.Solve(workspace, in WideArena, tightSafeHazards, GoalSpec.None(), in castingTight, nowSec: 0f, in defaultCfg);
        var resPreferTight = solver.Solve(workspace, in WideArena, tightSafeHazards, GoalSpec.None(), in castingTight, nowSec: 0f, in preferStayCfg);
        Assert.True(resDefaultTight.SlackToDeadlineSec > 0f);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, resDefaultTight.Regime);
        Assert.True(resDefaultTight.MustInterruptCast);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, resPreferTight.Regime);
        Assert.False(resPreferTight.MustInterruptCast);
        Assert.False(resPreferTight.MovePermittedNow);

        // 2. 宽裕充足且非读条、1 步滑步距离：ImmediateMove 跳过棘轮滞后，立即进入 PlannedInstant。
        ReadOnlySpan<HazardPrimitive> ampleHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-2.0f, 0f), 3.8f, startSec: 4.0f, endSec: 5.0f)
        ];
        var standing = SolverPlayerState.Standing(Vector2.Zero, 6.0f);
        var resAmpleDefault = solver.Solve(workspace, in WideArena, ampleHazards, GoalSpec.None(), in standing, nowSec: 0f, in defaultCfg);
        var resAmpleSlide = solver.Solve(workspace, in WideArena, ampleHazards, GoalSpec.None(), in standing, nowSec: 0f, in allowSlideCfg);
        var resAmpleImmediate = solver.Solve(workspace, in WideArena, ampleHazards, GoalSpec.None(), in standing, nowSec: 0f, in immediateCfg);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, resAmpleDefault.Regime);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, resAmpleSlide.Regime);
        Assert.Equal(CasterMovementRegime.PlannedInstant, resAmpleImmediate.Regime);
        Assert.True(resAmpleImmediate.MovePermittedNow);
        Assert.Equal(0f, resAmpleImmediate.TimeUntilMandatoryMoveSec);

        // 3. slackSec < 0（已无法按时逃生）：所有策略都绝不能覆盖 EmergencyBreak。
        ReadOnlySpan<HazardPrimitive> overdueHazards =
        [
            HazardPrimitive.CreateCircle(Vector2.Zero, 10.0f, startSec: 0.5f, endSec: 2.0f)
        ];
        var castingUrgent = castingTight with { RemainingCastSec = 1.5f };
        foreach (var mode in new[]
        {
            TimelineTurretHoldMode.Default,
            TimelineTurretHoldMode.PreferStay,
            TimelineTurretHoldMode.AllowSlidecast,
            TimelineTurretHoldMode.ImmediateMove
        })
        {
            var cfg = SolverConfig.CasterTurret with { HoldPolicyMode = mode };
            var res = solver.Solve(workspace, in WideArena, overdueHazards, GoalSpec.None(), in castingUrgent, nowSec: 0f, in cfg);
            Assert.True(res.SlackToDeadlineSec < 0f);
            Assert.Equal(CasterMovementRegime.EmergencyBreak, res.Regime);
            Assert.True(res.MovePermittedNow);
            Assert.True(res.NeedsMove);
        }
    }

    [Fact]
    public void MechanicsCoordinator_RejectsLeyLinesForLongSevenSecondCastAndPopulatesExpectedDwell()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var clock = new ZeroClock();
        var host = new EncounterHost(config, computeClock: clock);
        var hintsChannel = new MechanicsWorldHintsChannel();
        var sensor = new AutoHazardSensor(data: new DonutAoeDataStub());
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            sensor,
            new MechanicsSolveDispatcher(config, clock),
            hintsChannel,
            new MechanicsUnplannedHitTracker());

        // 模拟 7.5s 长读条月环（StartSec = now + 7.15s > 6.0s L0 视界，但在 10.0s 魔纹前瞻窗内）。
        EntitySnapshot bossCast = new(
            ObjectId: 100UL,
            DataId: 500u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(100f, 0f, 100f),
            HitboxRadiusYalms: 2.0f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: true,
            CastActionId: TestDonutAoeActionId,
            CastRemainingMs: 7_500L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: 1UL);

        // 魔纹位于月环危险带内 (112, 100)（距 Boss 12y，在 [5,20] 内）；玩家站在安全内圈 (101, 100)。
        EntitySnapshot leyLinesInRing = new(
            ObjectId: 200UL,
            DataId: EntityDataIdLeyLines,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: new Vector3(112f, 0f, 100f),
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: false,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 0u,
            MaxHp: 0u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null)
        {
            OwnerObjectId = 1UL
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1_000L },
            Encounter = new EncounterSnapshot { TerritoryId = 9999u },
            Player = new PlayerSnapshot(
                ObjectId: 1UL,
                JobId: JobId.BlackMage,
                Level: 100,
                PositionYalms: new Vector3(101f, 0f, 100f),
                FacingRadians: 0f,
                CurrentHp: 50_000u,
                MaxHp: 50_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                InCombat: true)
            {
                Role = JobRole.MagicDps
            },
            Entities = new[] { bossCast, leyLinesInRing },
            Statuses = new[] { new StatusSnapshot(TargetObjectId: 1UL, StatusId: 737u, SourceObjectId: 1UL, RemainingMs: 15_000L, Stacks: null) }
        };

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        var mobility = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.True(mobility.HasActiveStationAnchor);
        Assert.False(mobility.IsStationAnchorCenterSafe);
        Assert.False(mobility.IsStationReturnPathSafe);
        Assert.InRange(mobility.ExpectedSafeDwellAtTargetMs, 1, 8_000);
        Assert.Equal(10_000, mobility.ExpectedSafeDwellAtCurrentMs);
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class DonutAoeDataStub : IMemApiData
    {
        public string? GetActionName(uint actionId) => null;
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info)
        {
            if (actionId == TestDonutAoeActionId)
            {
                // CastType 10 = donut AoE centered on caster (inner 5y, outer 20y).
                info = new ActionGeometryInfo(CastType: 10, EffectRange: 20, XAxisModifier: 5);
                return true;
            }

            info = default;
            return false;
        }
    }
}
