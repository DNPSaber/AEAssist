using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 非平面遍历（多岛拓扑、垂直叠置多层、弹跳垫/传送门/交互物/状态圈/特殊技能）、
/// 状态条件危险过滤（免疫/条件易伤/有限期过期）、分层两级宏观规划器与声明式 JSON 引擎回归测试。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class MechanicsTraversalAndStateTests
{
    private sealed class RecordingTraversalSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<PlatformIslandSpec> Islands { get; } = [];
        public List<AffordanceSpec> Affordances { get; } = [];
        public List<(TraversalStateMask State, uint StatusId)> StateBindings { get; } = [];
        public ArenaBoundsSpec LastArena { get; private set; }

        public void Clear()
        {
            Hazards.Clear();
            Goals.Clear();
            Islands.Clear();
            Affordances.Clear();
            StateBindings.Clear();
        }

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) => LastArena = bounds;
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
        public void SubmitPlatformIsland(in PlatformIslandSpec spec) => Islands.Add(spec);
        public void SubmitAffordance(in AffordanceSpec spec) => Affordances.Add(spec);
        public void RegisterStateBinding(TraversalStateMask state, uint statusId) => StateBindings.Add((state, statusId));
    }

    private static TacticalInputSlot CreateBaseInput(Vector2 selfPos, float nowSec, float radius = 15f)
    {
        var input = new TacticalInputSlot();
        input.Clear();
        input.Epoch = 1UL;
        input.NowSec = nowSec;
        input.SolveOriginTimeSec = nowSec;
        input.HasExplicitSolveOrigin = true;
        input.SelfPositionXZ = selfPos;
        input.ExtrapolatedSelfXZ = selfPos;
        input.MoveSpeedYalmsPerSec = 6.0f;
        input.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, radius) };
        input.SolverConfig = SolverConfig.Default;
        input.LatencyBudget = LatencyBudgetModel.Default;
        input.Goal = GoalSpec.None();
        return input;
    }

    [Fact]
    public void ZeroInitHazardStateConditionAndGoalSpecNeverFilterOutIslandZero()
    {
        var defCond = default(HazardStateCondition);
        Assert.Equal(HazardStateCondition.AnyIsland, defCond.IslandId);
        Assert.False(defCond.HasAnyCondition);
        Assert.True(defCond.MatchesIsland(0));
        Assert.True(defCond.MatchesIsland(1));
        Assert.True(defCond.MatchesIsland(HazardStateCondition.AnyIsland));

        var islandZeroCond = new HazardStateCondition { IslandId = 0 };
        Assert.Equal((byte)1, islandZeroCond.IslandIdPlusOne);
        Assert.Equal((byte)0, islandZeroCond.IslandId);
        Assert.True(islandZeroCond.HasAnyCondition);
        Assert.True(islandZeroCond.MatchesIsland(0));
        Assert.False(islandZeroCond.MatchesIsland(1));

        var defGoal = default(GoalSpec);
        Assert.Equal(HazardStateCondition.AnyIsland, defGoal.RequiredIslandId);
        Assert.False(defGoal.HasIslandOrStateRequirement);
        Assert.True(defGoal.IsStateAndIslandSatisfied(0, TraversalStateMask.None));

        var defState = default(TraversalStateSnapshot);
        Assert.Equal(TraversalStateSnapshot.AnyIsland, defState.CurrentIslandId);
        Assert.False(defState.HasExplicitIsland);

        var seg = new TrajectorySegment { StartXZ = Vector2.Zero, EndXZ = new Vector2(5f, 0f) };
        Assert.True(float.IsNaN(seg.StartY));
        Assert.True(float.IsNaN(seg.EndY));
    }

    [Fact]
    public void ZeroAffordanceBypassPreservesLegacyMicroSolveBehavior()
    {
        var kernel = new TacticalPipelineKernel();
        var input = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 15f);
        input.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 6f, startSec: 12f, endSec: 15f, id: 1u);
        input.HazardCount = 1;

        var plan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        kernel.Solve(input, plan, ref cancel);

        Assert.True(plan.IsValid);
        Assert.False(plan.HasActiveTransitionAction);
        Assert.True(plan.PlanNeedsMove);
        Assert.True(plan.NeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
        Assert.True(Vector2.Distance(Vector2.Zero, plan.TargetPointXZ) >= 6.2f);
        Assert.Equal(TrajectoryMoveMode.Run, plan.Segments[0].MoveMode);
        Assert.True(float.IsNaN(plan.Segments[0].StartY));
    }

    [Fact]
    public void QuakeHazardIsImmuneWhenLevitating()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 15f));
        var cfg = SolverConfig.Default;
        var goal = GoalSpec.None();

        var quake = HazardPrimitive.CreateCircle(Vector2.Zero, 30f, startSec: 12f, endSec: 15f, id: 10u) with
        {
            StateCondition = HazardStateCondition.Create(immuneWhenAny: TraversalStateMask.Levitating)
        };
        ReadOnlySpan<HazardPrimitive> hazards = [quake];

        var groundedPlayer = SolverPlayerState.Standing(Vector2.Zero);
        var groundedRes = solver.Solve(ws, in domain, hazards, in goal, in groundedPlayer, nowSec: 10f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, groundedRes.Tier);

        var levitatingPlayer = SolverPlayerState.Standing(Vector2.Zero) with
        {
            TraversalState = new TraversalStateSnapshot { ActiveMask = TraversalStateMask.Levitating }
        };
        var levitatingRes = solver.Solve(ws, in domain, hazards, in goal, in levitatingPlayer, nowSec: 10f, in cfg);
        Assert.Equal(SolveTier.L0Stay, levitatingRes.Tier);
        Assert.False(levitatingRes.PlanNeedsMove);
        Assert.False(levitatingRes.NeedsMove);
    }

    [Fact]
    public void AntiAirVulnerableWhenLevitatingSchedulesStateDropViaDutyActionAndClearPad()
    {
        var kernel = new TacticalPipelineKernel();
        var antiAir = HazardPrimitive.CreateCircle(Vector2.Zero, 30f, startSec: 13f, endSec: 15f, id: 20u) with
        {
            StateCondition = HazardStateCondition.Create(vulnerableOnlyWhenAny: TraversalStateMask.Levitating)
        };

        // 1) 通过 Toggle 型 DutyAction 取消浮空（IsStateDropAction）。
        var dutyInput = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 15f);
        dutyInput.Hazards[0] = antiAir;
        dutyInput.HazardCount = 1;
        dutyInput.TraversalState = new TraversalStateSnapshot
        {
            ActiveMask = TraversalStateMask.Levitating,
            DutyAction0 = new DutyActionSlotState
            {
                ActionId = 9001u,
                IsActive = true,
                CurrentCharges = 1,
                MaxCharges = 1,
                CooldownRemainingSec = 0f
            }
        };
        dutyInput.Affordances[0] = new AffordanceSpec
        {
            Id = 101u,
            TriggerKind = AffordanceTriggerKind.DutyAction,
            StateOp = AffordanceStateOp.Toggle,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            DutyActionSlot = 0,
            DutyActionId = 9001u,
            StateDeltaMask = TraversalStateMask.Levitating,
            ActionLockoutSec = 0.5f
        };
        dutyInput.AffordanceCount = 1;

        var dutyPlan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        kernel.Solve(dutyInput, dutyPlan, ref cancel);

        Assert.True(dutyPlan.IsValid);
        Assert.NotEqual(SolveTier.Unavoidable, dutyPlan.Tier);
        Assert.True(dutyPlan.HasActiveTransitionAction);
        Assert.False(dutyPlan.PlanNeedsMove);
        Assert.Equal(TrajectoryMoveMode.DutyAction, dutyPlan.ActiveTransitionSegment.MoveMode);
        Assert.Equal(TraversalActionTag.ExitLevitate, dutyPlan.ActiveTransitionSegment.ActionMeta.Tag);
        Assert.True((dutyPlan.ActiveTransitionSegment.Flags & TrajectorySegmentFlags.IsStateDropAction) != 0);
        Assert.Equal(TraversalStateMask.None, dutyPlan.ActiveTransitionSegment.ActionMeta.ExpectedStateAfter);

        // 2) 通过地面 Clear 区域（如大图书馆困难加重板）取消浮空。
        var padInput = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 15f);
        padInput.Hazards[0] = antiAir;
        padInput.HazardCount = 1;
        padInput.TraversalState = new TraversalStateSnapshot { ActiveMask = TraversalStateMask.Levitating };
        padInput.Affordances[0] = new AffordanceSpec
        {
            Id = 102u,
            TriggerKind = AffordanceTriggerKind.WalkInZone,
            StateOp = AffordanceStateOp.Clear,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            TriggerXZ = new Vector2(6f, 0f),
            TriggerRadiusYalms = 2.0f,
            StateDeltaMask = TraversalStateMask.Levitating
        };
        padInput.AffordanceCount = 1;

        var padPlan = new CommittedTrajectoryPlan();
        kernel.Solve(padInput, padPlan, ref cancel);

        Assert.True(padPlan.IsValid);
        Assert.NotEqual(SolveTier.Unavoidable, padPlan.Tier);
        Assert.True(padPlan.HasActiveTransitionAction);
        Assert.True(padPlan.PlanNeedsMove);
        Assert.Equal(TrajectoryMoveMode.StateZone, padPlan.ActiveTransitionSegment.MoveMode);
        Assert.Equal(TraversalActionTag.ExitLevitate, padPlan.ActiveTransitionSegment.ActionMeta.Tag);
        Assert.True((padPlan.ActiveTransitionSegment.Flags & TrajectorySegmentFlags.IsStateDropAction) != 0);
    }

    [Fact]
    public void FiniteLevitateExpiringBeforeQuakeSchedulesRefreshOrDelayedTrigger()
    {
        var kernel = new TacticalPipelineKernel();
        var quake = HazardPrimitive.CreateCircle(Vector2.Zero, 30f, startSec: 14f, endSec: 16f, id: 30u) with
        {
            StateCondition = HazardStateCondition.Create(immuneWhenAny: TraversalStateMask.Levitating)
        };

        // 场景 A：已有浮空但在 t=12s 过期，早于地震 [14, 16] -> 调度刷新。
        var refreshInput = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 15f);
        refreshInput.Hazards[0] = quake;
        refreshInput.HazardCount = 1;
        var expiringState = new TraversalStateSnapshot
        {
            ActiveMask = TraversalStateMask.Levitating,
            DutyAction0 = new DutyActionSlotState { ActionId = 9002u, IsActive = true, CurrentCharges = 1, MaxCharges = 1 }
        };
        expiringState.SetStateExpirySec(0, 12.0f);
        refreshInput.TraversalState = expiringState;
        refreshInput.Affordances[0] = new AffordanceSpec
        {
            Id = 201u,
            TriggerKind = AffordanceTriggerKind.DutyAction,
            StateOp = AffordanceStateOp.Set,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            DutyActionSlot = 0,
            DutyActionId = 9002u,
            StateDeltaMask = TraversalStateMask.Levitating,
            GrantedStateDurationSec = 7.0f,
            ActionLockoutSec = 0.5f
        };
        refreshInput.AffordanceCount = 1;

        var refreshPlan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        kernel.Solve(refreshInput, refreshPlan, ref cancel);

        Assert.True(refreshPlan.IsValid);
        Assert.NotEqual(SolveTier.Unavoidable, refreshPlan.Tier);
        Assert.True(refreshPlan.HasActiveTransitionAction);
        Assert.Equal(TrajectoryMoveMode.DutyAction, refreshPlan.ActiveTransitionSegment.MoveMode);
        Assert.Equal(TraversalStateMask.Levitating, refreshPlan.ActiveTransitionSegment.ActionMeta.ExpectedStateAfter);

        // 场景 B：尚未浮空且浮空仅持续 3.0s，若立即 t=10s 触发会在 13s 过期无法覆盖地震 [14, 16] -> 插入 Wait 延迟至 >=13s 后触发！
        var delayInput = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 15f);
        delayInput.Hazards[0] = quake;
        delayInput.HazardCount = 1;
        delayInput.TraversalState = new TraversalStateSnapshot
        {
            ActiveMask = TraversalStateMask.None,
            DutyAction0 = new DutyActionSlotState { ActionId = 9002u, IsActive = true, CurrentCharges = 1, MaxCharges = 1 }
        };
        delayInput.Affordances[0] = new AffordanceSpec
        {
            Id = 202u,
            TriggerKind = AffordanceTriggerKind.DutyAction,
            StateOp = AffordanceStateOp.Set,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            DutyActionSlot = 0,
            DutyActionId = 9002u,
            StateDeltaMask = TraversalStateMask.Levitating,
            GrantedStateDurationSec = 3.0f,
            ActionLockoutSec = 0.5f
        };
        delayInput.AffordanceCount = 1;

        var delayPlan = new CommittedTrajectoryPlan();
        kernel.Solve(delayInput, delayPlan, ref cancel);

        Assert.True(delayPlan.IsValid);
        Assert.NotEqual(SolveTier.Unavoidable, delayPlan.Tier);
        Assert.True(delayPlan.HasActiveTransitionAction);
        Assert.Equal(TrajectoryMoveMode.Wait, delayPlan.Segments[0].MoveMode);
        Assert.Equal(TrajectoryMoveMode.DutyAction, delayPlan.ActiveTransitionSegment.MoveMode);
        Assert.True(delayPlan.ActiveTransitionSegment.ActionMeta.EarliestTriggerSec + 3.0f >= 16.0f - 1e-3f,
            $"Expected delayed trigger to cover quake end 16s, got trigger={delayPlan.ActiveTransitionSegment.ActionMeta.EarliestTriggerSec}");
    }

    [Fact]
    public void InPlaceDutyActionEmitsActiveTransitionWithZeroWalkMovement()
    {
        var kernel = new TacticalPipelineKernel();
        var input = CreateBaseInput(new Vector2(2f, -3f), nowSec: 5f, radius: 15f);
        input.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 30f, startSec: 7f, endSec: 9f, id: 40u) with
        {
            StateCondition = HazardStateCondition.Create(immuneWhenAny: TraversalStateMask.Levitating)
        };
        input.HazardCount = 1;
        input.TraversalState = new TraversalStateSnapshot
        {
            DutyAction0 = new DutyActionSlotState { ActionId = 9010u, IsActive = true, CurrentCharges = 1, MaxCharges = 1 }
        };
        input.Affordances[0] = new AffordanceSpec
        {
            Id = 301u,
            TriggerKind = AffordanceTriggerKind.DutyAction,
            StateOp = AffordanceStateOp.Set,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            DutyActionSlot = 0,
            DutyActionId = 9010u,
            StateDeltaMask = TraversalStateMask.Levitating,
            ActionLockoutSec = 0.6f
        };
        input.AffordanceCount = 1;

        var plan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        kernel.Solve(input, plan, ref cancel);

        Assert.True(plan.IsValid);
        Assert.True(plan.HasActiveTransitionAction);
        Assert.False(plan.PlanNeedsMove);
        Assert.False(plan.NeedsMove);
        Assert.Equal(TrajectoryMoveMode.DutyAction, plan.ActiveTransitionSegment.MoveMode);
        Assert.Equal(input.SelfPositionXZ, plan.ActiveTransitionSegment.StartXZ);
        Assert.Equal(input.SelfPositionXZ, plan.ActiveTransitionSegment.EndXZ);
        Assert.Equal(9010u, plan.ActiveTransitionSegment.ActionMeta.DutyActionId);
        Assert.Equal((byte)0, plan.ActiveTransitionSegment.ActionMeta.DutyActionSlot);

        Assert.True(plan.EvaluateAt(5.2f, out var sample));
        Assert.Equal(TrajectoryMoveMode.DutyAction, sample.MoveMode);
        Assert.Equal(Vector2.Zero, sample.VelocityXZ);
        Assert.Equal(9010u, sample.ActionMeta.DutyActionId);
    }

    [Fact]
    public void WalkInZoneAndInteractActorEmitApproachAndTransitionMetadata()
    {
        var kernel = new TacticalPipelineKernel();
        var cancel = SolveCancellationToken.None;

        // 1) WalkInZone 浮空风圈。
        var zoneInput = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 15f);
        zoneInput.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 30f, startSec: 14f, endSec: 16f, id: 50u) with
        {
            StateCondition = HazardStateCondition.Create(immuneWhenAny: TraversalStateMask.Levitating)
        };
        zoneInput.HazardCount = 1;
        zoneInput.Affordances[0] = new AffordanceSpec
        {
            Id = 401u,
            TriggerKind = AffordanceTriggerKind.WalkInZone,
            StateOp = AffordanceStateOp.Set,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            TriggerXZ = new Vector2(8f, 0f),
            TriggerRadiusYalms = 2.0f,
            StateDeltaMask = TraversalStateMask.Levitating
        };
        zoneInput.AffordanceCount = 1;

        var zonePlan = new CommittedTrajectoryPlan();
        kernel.Solve(zoneInput, zonePlan, ref cancel);

        Assert.True(zonePlan.IsValid);
        Assert.True(zonePlan.HasActiveTransitionAction);
        Assert.True(zonePlan.PlanNeedsMove);
        Assert.Equal(TrajectoryMoveMode.Run, zonePlan.Segments[0].MoveMode);
        Assert.Equal(TrajectoryMoveMode.StateZone, zonePlan.ActiveTransitionSegment.MoveMode);
        Assert.Equal(401u, zonePlan.ActiveTransitionSegment.ActionMeta.AffordanceId);
        Assert.Equal(TraversalActionTag.EnterLevitate, zonePlan.ActiveTransitionSegment.ActionMeta.Tag);

        // 2) InteractActor 宝箱变身（红玉公主式）。
        var interactInput = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 15f);
        interactInput.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 30f, startSec: 15f, endSec: 17f, id: 51u) with
        {
            StateCondition = HazardStateCondition.Create(immuneWhenAny: TraversalStateMask.Transformed)
        };
        interactInput.HazardCount = 1;
        interactInput.Affordances[0] = new AffordanceSpec
        {
            Id = 402u,
            TriggerKind = AffordanceTriggerKind.InteractActor,
            StateOp = AffordanceStateOp.Set,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            TriggerXZ = new Vector2(0f, 7f),
            TriggerRadiusYalms = 2.5f,
            TargetEntityId = 0x1000_0042UL,
            TargetDataId = 0x1EA1A1u,
            RequiresStillnessToTrigger = true,
            StateDeltaMask = TraversalStateMask.Transformed,
            ActionLockoutSec = 0.8f
        };
        interactInput.AffordanceCount = 1;

        var interactPlan = new CommittedTrajectoryPlan();
        kernel.Solve(interactInput, interactPlan, ref cancel);

        Assert.True(interactPlan.IsValid);
        Assert.True(interactPlan.HasActiveTransitionAction);
        Assert.Equal(TrajectoryMoveMode.Interact, interactPlan.ActiveTransitionSegment.MoveMode);
        Assert.Equal(TraversalActionTag.Interact, interactPlan.ActiveTransitionSegment.ActionMeta.Tag);
        Assert.Equal(0x1000_0042UL, interactPlan.ActiveTransitionSegment.ActionMeta.TargetEntityId);
        Assert.Equal(0x1EA1A1u, interactPlan.ActiveTransitionSegment.ActionMeta.TargetDataId);
        Assert.Equal(TraversalStateMask.Transformed, interactPlan.ActiveTransitionSegment.ActionMeta.ExpectedStateAfter);
    }

    [Fact]
    public void TwoIslandJumpPadWithActiveAoeOnIslandBEmitsPrePadWaitJumpPadAndPostLandMove()
    {
        var kernel = new TacticalPipelineKernel();
        var input = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 10f);
        input.PlatformIslands[0] = new PlatformIslandSpec
        {
            IslandId = 0,
            Bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 10f),
            ElevationY = 0f,
            IsWalkableNow = true
        };
        input.PlatformIslands[1] = new PlatformIslandSpec
        {
            IslandId = 1,
            Bounds = ArenaBoundsSpec.Circle(new Vector2(30f, 0f), 10f),
            ElevationY = 0f,
            IsWalkableNow = true
        };
        input.PlatformIslandCount = 2;
        input.TraversalState = new TraversalStateSnapshot { CurrentIslandId = 0, ElevationY = 0f };

        // 岛 0 将在 [15, 19] 全岛致命 AoE；岛 1 的落点 (25, 0) 在 [10, 12.6] 正在爆发 AoE。
        input.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 20f, startSec: 15f, endSec: 19f, id: 60u) with
        {
            StateCondition = HazardStateCondition.Create(islandId: 0)
        };
        input.Hazards[1] = HazardPrimitive.CreateCircle(new Vector2(25f, 0f), 4f, startSec: 10f, endSec: 12.6f, id: 61u) with
        {
            StateCondition = HazardStateCondition.Create(islandId: 1)
        };
        input.HazardCount = 2;

        // 落地后在岛 1 有目标锚点 (33, 0)。
        input.Goal = GoalSpec.CreatePointAnchor(new Vector2(33f, 0f), deadbandYalms: 0.5f) with { RequiredIslandId = 1 };

        input.Affordances[0] = new AffordanceSpec
        {
            Id = 501u,
            TriggerKind = AffordanceTriggerKind.WalkInZone,
            LaunchMode = AffordanceLaunchMode.FixedLanding,
            FromIslandId = 0,
            ToIslandId = 1,
            TriggerXZ = new Vector2(6f, 0f),
            TriggerRadiusYalms = 1.5f,
            LandingXZ = new Vector2(25f, 0f),
            FlightDurationSec = 0.8f
        };
        input.AffordanceCount = 1;

        var plan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        kernel.Solve(input, plan, ref cancel);

        Assert.True(plan.IsValid);
        Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
        Assert.True(plan.HasActiveTransitionAction);

        var waitIdx = -1;
        var jumpIdx = -1;
        var postLandRunIdx = -1;
        for (var i = 0; i < plan.SegmentCount; i++)
        {
            var m = plan.Segments[i].MoveMode;
            if (m == TrajectoryMoveMode.Wait && waitIdx < 0) waitIdx = i;
            if (m == TrajectoryMoveMode.JumpPad && jumpIdx < 0) jumpIdx = i;
            if (jumpIdx >= 0 && i > jumpIdx && m == TrajectoryMoveMode.Run) postLandRunIdx = i;
        }

        Assert.True(waitIdx >= 0, "Expected explicit Wait segment before JumpPad while Island B AoE is active.");
        Assert.True(jumpIdx > waitIdx, "Expected JumpPad after pre-pad Wait.");
        Assert.True(postLandRunIdx > jumpIdx, "Expected post-land Run segment on Island B.");

        var jumpSeg = plan.Segments[jumpIdx];
        Assert.True(jumpSeg.ArriveAtSec >= 12.6f - 1e-3f,
            $"Expected landing after Island B AoE ends (12.6s), got ArriveAtSec={jumpSeg.ArriveAtSec}");
        Assert.Equal((byte)0, jumpSeg.ActionMeta.FromIslandId);
        Assert.Equal((byte)1, jumpSeg.ActionMeta.ToIslandId);
        Assert.True(Vector2.Distance(plan.TargetPointXZ, new Vector2(33f, 0f)) <= 0.6f);
    }

    [Fact]
    public void VerticallyOverlappingTwoTierIslandsDisambiguateByElevationAndIslandId()
    {
        var kernel = new TacticalPipelineKernel();
        var input = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 15f);

        // 垂直叠置双层平台：同一 XZ (0, 0)，底岛 Y=0，高空云台 Y=12（模拟马托雅水柱机制）。
        input.PlatformIslands[0] = new PlatformIslandSpec
        {
            IslandId = 0,
            Bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 15f),
            ElevationY = 0f,
            ElevationToleranceY = 2.5f,
            IsWalkableNow = true
        };
        input.PlatformIslands[1] = new PlatformIslandSpec
        {
            IslandId = 1,
            Bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 10f),
            ElevationY = 12f,
            ElevationToleranceY = 2.5f,
            IsWalkableNow = true
        };
        input.PlatformIslandCount = 2;

        // 不显式指定 CurrentIslandId，验证按 ElevationY = 0.2f 自动归属岛 0。
        input.TraversalState = new TraversalStateSnapshot { ElevationY = 0.2f };

        // 仅作用于底层岛 0 的全屏地面水浪。
        input.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 25f, startSec: 13f, endSec: 16f, id: 70u) with
        {
            StateCondition = HazardStateCondition.Create(islandId: 0)
        };
        input.HazardCount = 1;

        input.Affordances[0] = new AffordanceSpec
        {
            Id = 601u,
            TriggerKind = AffordanceTriggerKind.WalkInZone,
            LaunchMode = AffordanceLaunchMode.FixedLanding,
            FromIslandId = 0,
            ToIslandId = 1,
            TriggerXZ = new Vector2(5f, 0f),
            TriggerRadiusYalms = 1.8f,
            LandingXZ = Vector2.Zero,
            StartY = 0f,
            HasStartY = true,
            EndY = 12f,
            HasEndY = true,
            ArcApexLiftY = 4.0f,
            FlightDurationSec = 0.9f
        };
        input.AffordanceCount = 1;

        var plan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        kernel.Solve(input, plan, ref cancel);

        Assert.True(plan.IsValid);
        Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
        Assert.True(plan.HasActiveTransitionAction);
        Assert.Equal(TrajectoryMoveMode.JumpPad, plan.ActiveTransitionSegment.MoveMode);
        Assert.Equal(0f, plan.ActiveTransitionSegment.StartY, precision: 3);
        Assert.Equal(12f, plan.ActiveTransitionSegment.EndY, precision: 3);
        Assert.Equal(4.0f, plan.ActiveTransitionSegment.ArcApexLiftY, precision: 3);
        Assert.Equal((byte)0, plan.ActiveTransitionSegment.ActionMeta.FromIslandId);
        Assert.Equal((byte)1, plan.ActiveTransitionSegment.ActionMeta.ToIslandId);
    }

    [Fact]
    public void FacingDirectionalJumpPadSetsHasFacingLockAndTriggerFlag()
    {
        var kernel = new TacticalPipelineKernel();
        var input = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 10f);
        input.PlatformIslands[0] = new PlatformIslandSpec
        {
            IslandId = 0,
            Bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 10f),
            ElevationY = 0f,
            IsWalkableNow = true
        };
        input.PlatformIslands[1] = new PlatformIslandSpec
        {
            IslandId = 1,
            Bounds = ArenaBoundsSpec.Circle(new Vector2(0f, 30f), 10f),
            ElevationY = 0f,
            IsWalkableNow = true
        };
        input.PlatformIslandCount = 2;
        input.TraversalState = new TraversalStateSnapshot { CurrentIslandId = 0 };
        input.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 20f, startSec: 14f, endSec: 18f, id: 80u) with
        {
            StateCondition = HazardStateCondition.Create(islandId: 0)
        };
        input.HazardCount = 1;

        input.Affordances[0] = new AffordanceSpec
        {
            Id = 701u,
            TriggerKind = AffordanceTriggerKind.WalkInZone,
            LaunchMode = AffordanceLaunchMode.FacingDirectional,
            FromIslandId = 0,
            ToIslandId = 1,
            TriggerXZ = new Vector2(0f, 6f),
            TriggerRadiusYalms = 1.5f,
            LaunchDistanceYalms = 24f,
            FlightDurationSec = 0.8f
        };
        input.AffordanceCount = 1;

        var plan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;
        kernel.Solve(input, plan, ref cancel);

        Assert.True(plan.IsValid);
        Assert.True(plan.HasActiveTransitionAction);
        Assert.Equal(TrajectoryMoveMode.JumpPad, plan.ActiveTransitionSegment.MoveMode);
        Assert.True(plan.ActiveTransitionSegment.HasFacingLock);
        Assert.True((plan.ActiveTransitionSegment.Flags & TrajectorySegmentFlags.RequiresFacingLockForTrigger) != 0);

        // 目标岛位于 +Z 方向，游戏朝向约定 (sin f, cos f) => f = 0 rad。
        Assert.InRange(plan.ActiveTransitionSegment.LockedFacingRad, -0.05f, 0.05f);

        // 验证进入弹跳垫前的 approach Run 段同样锁定朝向。
        var foundLockedApproach = false;
        for (var i = 0; i < plan.SegmentCount; i++)
        {
            if (plan.Segments[i].MoveMode == TrajectoryMoveMode.Run
                && plan.Segments[i].HasFacingLock
                && (plan.Segments[i].Flags & TrajectorySegmentFlags.RequiresFacingLockForTrigger) != 0)
            {
                foundLockedApproach = true;
                break;
            }
        }
        Assert.True(foundLockedApproach, "Expected approach Run segment to lock facing before FacingDirectional JumpPad.");
    }

    [Fact]
    public void SyncRealtimeGuardRespectsAtomicFlightDutyActionStillnessAndStateImmunity()
    {
        var guard = new SyncRealtimeGuard();
        var plan = new CommittedTrajectoryPlan
        {
            Epoch = 1UL,
            Generation = 1L,
            InputSampledAtMs = 1000L,
            SolvedAtSec = 10f,
            CommitAtSec = 10f,
            IsValid = true,
            HasActiveTransitionAction = true
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = new Vector2(6f, 0f),
            EndXZ = new Vector2(25f, 0f),
            ArriveAtSec = 11.0f,
            DepartAtSec = 11.0f,
            MoveMode = TrajectoryMoveMode.JumpPad,
            StageIndex = 0,
            Flags = TrajectorySegmentFlags.IsTerminalOfStage
        };
        plan.SegmentCount = 1;
        plan.ActiveTransitionSegment = plan.Segments[0];

        var quake = HazardPrimitive.CreateCircle(Vector2.Zero, 40f, startSec: 10f, endSec: 12f, id: 90u) with
        {
            StateCondition = HazardStateCondition.Create(immuneWhenAny: TraversalStateMask.Levitating)
        };
        ReadOnlySpan<HazardPrimitive> hazards = [quake];

        // 空中飞行期间即使位置与线性插值偏差 > MaxTrackingDeviationYalms，也不得触发 TrackingDeviationFallback。
        var flightInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1050L,
            NowSec = 10.5f,
            SelfPositionXZ = new Vector2(6f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = LatencyBudgetModel.Default,
            WalkableDomain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 35f)),
            Goal = GoalSpec.None(),
            TraversalState = new TraversalStateSnapshot { IsAirborneOrLocked = true, AirborneLockRemainingSec = 0.5f }
        };
        var flightDecision = guard.Evaluate(in flightInput, hazards, ReadOnlySpan<ForbiddenFacingArc>.Empty, plan);
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, flightDecision.Reason);
        Assert.False(flightDecision.NeedsMove);
        Assert.False(flightDecision.GuardFallbackActive);
        Assert.Equal(Vector2.Zero, flightDecision.DesiredVelocityXZ);

        // 浮空免疫状态下面对即时地震，不得触发 ImminentHazardReflexFallback。
        guard.Reset();
        var immuneInput = flightInput with
        {
            SelfPositionXZ = Vector2.Zero,
            TraversalState = new TraversalStateSnapshot { ActiveMask = TraversalStateMask.Levitating }
        };
        var immuneDecision = guard.Evaluate(in immuneInput, hazards, ReadOnlySpan<ForbiddenFacingArc>.Empty);
        Assert.Equal(RealtimeGuardReason.IdleSafe, immuneDecision.Reason);
        Assert.False(immuneDecision.GuardFallbackActive);
    }

    [Fact]
    public void PreemptionEdgeHashChangesOnAffordanceDisappearanceOrIslandCollapse()
    {
        var slot = CreateBaseInput(Vector2.Zero, nowSec: 10f);
        slot.PlatformIslands[0] = new PlatformIslandSpec { IslandId = 0, Bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 10f), IsWalkableNow = true };
        slot.PlatformIslands[1] = new PlatformIslandSpec { IslandId = 1, Bounds = ArenaBoundsSpec.Circle(new Vector2(25f, 0f), 10f), IsWalkableNow = true };
        slot.PlatformIslandCount = 2;
        slot.Affordances[0] = new AffordanceSpec { Id = 801u, TriggerKind = AffordanceTriggerKind.WalkInZone, TriggerXZ = new Vector2(5f, 0f), FromIslandId = 0, ToIslandId = 1 };
        slot.AffordanceCount = 1;
        slot.TraversalState = new TraversalStateSnapshot { CurrentIslandId = 0, ActiveMask = TraversalStateMask.None };

        var baseline = slot.ComputePreemptionEdgeHash();
        Assert.Equal(baseline, slot.ComputePreemptionEdgeHash());

        // 岛屿塌陷 -> 哈希变化。
        slot.PlatformIslands[1] = slot.PlatformIslands[1] with { IsWalkableNow = false };
        var afterCollapse = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(baseline, afterCollapse);
        slot.PlatformIslands[1] = slot.PlatformIslands[1] with { IsWalkableNow = true };

        // 消耗性交互物消失 -> 哈希变化。
        slot.AffordanceCount = 0;
        var afterVanish = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(baseline, afterVanish);
        slot.AffordanceCount = 1;

        // 玩家状态切换 -> 哈希变化。
        slot.TraversalState.ActiveMask = TraversalStateMask.Levitating;
        var afterStateFlip = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(baseline, afterStateFlip);
    }

    private sealed class TraversalParityModule : EncounterModule
    {
        private bool _island0Walkable = true;
        private bool _quakeActive;
        private float _quakeStart;
        private float _quakeEnd;

        public TraversalParityModule()
            : base(ArenaBoundsSpec.CustomDiff(new Vector2(100f, 100f), 20f, 0f, new Vector2(100f, 100f), 5f))
        {
            ActivatePersistentComponent(new TraversalComp(this));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }

        private sealed class TraversalComp(TraversalParityModule owner) : EncounterComponent(owner)
        {
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != 31001u) return;
                owner._quakeActive = true;
                owner._quakeStart = nowSec;
                owner._quakeEnd = nowSec + 4f;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 3) return;
                if (mapEffect.State == 524292u) owner._island0Walkable = false;
                else if (mapEffect.State == 131073u) owner._island0Walkable = true;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.RegisterStateBinding(TraversalStateMask.Levitating, 1054u);
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 0,
                    Bounds = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 10f),
                    ElevationY = 0f,
                    IsWalkableNow = owner._island0Walkable
                });
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 1,
                    Bounds = ArenaBoundsSpec.Circle(new Vector2(130f, 100f), 10f),
                    ElevationY = 12f,
                    IsWalkableNow = true
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 901u,
                    TriggerKind = AffordanceTriggerKind.DutyAction,
                    StateOp = AffordanceStateOp.Toggle,
                    FromIslandId = 255,
                    ToIslandId = 255,
                    DutyActionSlot = 0,
                    DutyActionId = 9001u,
                    StateDeltaMask = TraversalStateMask.Levitating,
                    GrantedStateDurationSec = 15f,
                    ActionLockoutSec = 0.5f
                });
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == 2001234u && a.EventState != 7)
                    {
                        sink.SubmitAffordance(new AffordanceSpec
                        {
                            Id = 902u,
                            TriggerKind = AffordanceTriggerKind.InteractActor,
                            StateOp = AffordanceStateOp.Set,
                            FromIslandId = 0,
                            ToIslandId = 0,
                            TriggerXZ = a.PosXZ,
                            TriggerRadiusYalms = 2.5f,
                            TargetEntityId = a.EntityId,
                            StateDeltaMask = TraversalStateMask.Transformed,
                            IsOneShotConsumable = true
                        });
                        break;
                    }
                }
                if (owner._quakeActive && world.NowSec <= owner._quakeEnd)
                {
                    sink.SubmitHazard(HazardSpec.Circle(new Vector2(100f, 100f), 25f, owner._quakeStart, owner._quakeEnd, id: 31001u) with
                    {
                        StateCondition = HazardStateCondition.Create(immuneWhenAny: TraversalStateMask.Levitating, islandId: 0)
                    });
                }
            }
        }
    }

    [Fact]
    public void EncounterModuleTraversalParitySupportsCustomDiffIslandsAffordancesAndMapEffectToggle()
    {
        var customDiffSpec = ArenaBoundsSpec.CustomDiff(new Vector2(100f, 100f), 20f, 0f, new Vector2(100f, 100f), 5f);
        Assert.Equal(ArenaShape.CustomDiff, customDiffSpec.Shape);
        Assert.Equal(5.0f, customDiffSpec.CutoutRadiusOrHalfWidth);
        var customBounds = customDiffSpec.ToArenaBounds();
        Assert.False(customBounds.ContainsPlayer(new Vector2(100f, 100f)));
        Assert.True(customBounds.ContainsPlayer(new Vector2(112f, 100f)));

        var module = new TraversalParityModule();
        var tracker = new EncounterWorldTracker();
        var sink = new RecordingTraversalSink();

        var playerEntity = new EntitySnapshot(
            1UL, 0u, CombatEntityCategory.PartyMember, new Vector3(100f, 0f, 100f), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null)
        {
            IsPlayerCharacter = true
        };
        var liveChest = new EntitySnapshot(
            0x4000_0001UL, 2001234u, CombatEntityCategory.Friendly, new Vector3(106f, 0f, 100f), 0.5f, 0f,
            false, false, null, null, true, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };
        CombatEvent[] frame1Events =
        [
            new(CombatEventKind.CastStarted, 10UL, 31001u, 1000L, 0, 1)
        ];
        var frame1 = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 1000L },
            Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { playerEntity, liveChest },
            Events = new CombatEventBatch { Events = frame1Events }
        };
        var world1 = tracker.ProcessFrame(in frame1, activeModule: module);
        module.Update(in world1);
        module.Emit(in world1, sink);

        Assert.Single(sink.StateBindings);
        Assert.Equal((TraversalStateMask.Levitating, 1054u), sink.StateBindings[0]);
        Assert.Equal(2, sink.Islands.Count);
        Assert.True(sink.Islands[0].IsWalkableNow);
        Assert.Equal(12.0f, sink.Islands[1].ElevationY);
        Assert.Equal(2, sink.Affordances.Count);
        Assert.Contains(sink.Affordances, a => a.TriggerKind == AffordanceTriggerKind.DutyAction && a.DutyActionId == 9001u);
        Assert.Contains(sink.Affordances, a => a.TriggerKind == AffordanceTriggerKind.InteractActor && a.TargetEntityId == 0x4000_0001UL && a.TriggerXZ == new Vector2(106f, 100f));

        Assert.Single(sink.Hazards);
        Assert.Equal(TraversalStateMask.Levitating, sink.Hazards[0].StateCondition.ImmuneWhenAny);
        Assert.Equal((byte)0, sink.Hazards[0].StateCondition.IslandId);

        // 触发 MapEffect 禁用岛 0，且宝箱 EventState 变为 7（消失）。
        sink.Clear();
        var despawnedChest = liveChest with { EventState = 7 };
        CombatEvent[] frame2Events =
        [
            new(CombatEventKind.MapEffect, 0UL, 524292u, 2000L, 0, 2, AuxiliaryValue: 3u)
        ];
        var frame2 = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 2000L },
            Player = frame1.Player,
            Entities = new[] { playerEntity, despawnedChest },
            Events = new CombatEventBatch { Events = frame2Events }
        };
        var world2 = tracker.ProcessFrame(in frame2, activeModule: module);
        module.Update(in world2);
        module.Emit(in world2, sink);

        Assert.False(sink.Islands[0].IsWalkableNow);
        Assert.Single(sink.Affordances);
        Assert.DoesNotContain(sink.Affordances, a => a.TargetEntityId == 0x4000_0001UL);

        // 触发 MapEffect 重新启用岛 0。
        sink.Clear();
        CombatEvent[] frame3Events =
        [
            new(CombatEventKind.MapEffect, 0UL, 131073u, 3000L, 0, 3, AuxiliaryValue: 3u)
        ];
        var frame3 = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = 3000L },
            Player = frame1.Player,
            Entities = new[] { playerEntity, despawnedChest },
            Events = new CombatEventBatch { Events = frame3Events }
        };
        var world3 = tracker.ProcessFrame(in frame3, activeModule: module);
        module.Update(in world3);
        module.Emit(in world3, sink);
        Assert.True(sink.Islands[0].IsWalkableNow);
    }

    [Fact]
    public void PortalMultiHopAndCancellationWorkDeterministicallyWithZeroSteadyStateAllocation()
    {
        var kernel = new TacticalPipelineKernel();
        var input = CreateBaseInput(Vector2.Zero, nowSec: 10f, radius: 10f);
        input.PlatformIslands[0] = new PlatformIslandSpec
        {
            IslandId = 0,
            Bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 10f),
            ElevationY = 0f,
            IsWalkableNow = true
        };
        input.PlatformIslands[1] = new PlatformIslandSpec
        {
            IslandId = 1,
            Bounds = ArenaBoundsSpec.Circle(new Vector2(30f, 0f), 10f),
            ElevationY = 0f,
            IsWalkableNow = true
        };
        input.PlatformIslandCount = 2;
        input.TraversalState = new TraversalStateSnapshot
        {
            CurrentIslandId = 0,
            DutyAction0 = new DutyActionSlotState { ActionId = 9050u, IsActive = true, CurrentCharges = 1, MaxCharges = 1 }
        };

        // 岛 0 全岛危险 + 岛 1 浮空免疫地震，须先经传送门至岛 1 再开浮空（2 跳组合）。
        input.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, 20f, startSec: 13f, endSec: 18f, id: 100u) with
        {
            StateCondition = HazardStateCondition.Create(islandId: 0)
        };
        input.Hazards[1] = HazardPrimitive.CreateCircle(new Vector2(30f, 0f), 25f, startSec: 14f, endSec: 18f, id: 101u) with
        {
            StateCondition = HazardStateCondition.Create(immuneWhenAny: TraversalStateMask.Levitating, islandId: 1)
        };
        input.HazardCount = 2;

        input.Affordances[0] = new AffordanceSpec
        {
            Id = 950u,
            TriggerKind = AffordanceTriggerKind.WalkInZone,
            IsPortal = true,
            IsOneShotConsumable = true,
            FromIslandId = 0,
            ToIslandId = 1,
            TriggerXZ = new Vector2(5f, 0f),
            TriggerRadiusYalms = 1.8f,
            LandingXZ = new Vector2(28f, 0f),
            FlightDurationSec = 0.3f
        };
        input.Affordances[1] = new AffordanceSpec
        {
            Id = 951u,
            TriggerKind = AffordanceTriggerKind.DutyAction,
            StateOp = AffordanceStateOp.Set,
            FromIslandId = 1,
            ToIslandId = 1,
            DutyActionSlot = 0,
            DutyActionId = 9050u,
            StateDeltaMask = TraversalStateMask.Levitating,
            ActionLockoutSec = 0.4f
        };
        input.AffordanceCount = 2;

        var plan = new CommittedTrajectoryPlan();
        var cancel = SolveCancellationToken.None;

        // 预热一次后校验 2 跳 Portal -> DutyAction 结果与稳态 0 B 堆分配。
        kernel.Solve(input, plan, ref cancel);
        Assert.True(plan.IsValid);
        Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
        Assert.True(plan.HasActiveTransitionAction);
        Assert.Equal(TrajectoryMoveMode.Portal, plan.ActiveTransitionSegment.MoveMode);
        Assert.Equal(TraversalActionTag.Portal, plan.ActiveTransitionSegment.ActionMeta.Tag);

        var hasDutyAfterPortal = false;
        for (var i = 0; i < plan.SegmentCount; i++)
        {
            if (plan.Segments[i].MoveMode == TrajectoryMoveMode.DutyAction
                && plan.Segments[i].ActionMeta.ExpectedStateAfter == TraversalStateMask.Levitating)
            {
                hasDutyAfterPortal = true;
                break;
            }
        }
        Assert.True(hasDutyAfterPortal, "Expected 2-hop Portal -> DutyAction(Levitating) sequence.");

        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var k = 0; k < 20; k++)
            kernel.Solve(input, plan, ref cancel);
        var afterBytes = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, afterBytes - beforeBytes);

        // 验证协作取消令牌立即生效。
        var cts = new SolveCancellationSource();
        var token = cts.CreateToken(cts.CurrentGeneration);
        cts.AdvanceGeneration();
        plan.Clear();
        kernel.Solve(input, plan, ref token);
        Assert.True(plan.WasPreempted);
        Assert.False(plan.IsValid);
    }
}
