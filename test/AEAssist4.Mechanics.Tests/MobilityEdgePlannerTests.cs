using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>纯计算离散位移边规划内核（SlideDash/Blink 运动学校验、预转向、Evade-Edge、Re-engage-Edge 与零堆分配）业务行为测试。</summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class MobilityEdgePlannerTests
{
    private static GoalSpec PartyStack(float x = 15f, float radius = 4f, float deadline = 4f) =>
        GoalSpec.CreateStackDisk(new(x, 0f), radius, targetEntityId: 2UL) with { IsPartyStack = true, DeadlineSec = deadline };

    private static MobilityEdgeOption StackDash(float x = 15f, ulong allyId = 2UL) => new()
    {
        ActionId = 34646u, TargetEntityId = allyId, StackTargetId = 2UL, FixedTargetPosXZ = new(x, 0f),
        TargetHitboxRadiusYalms = 0.5f, MaxRangeYalms = 20f, AnimationLockSec = 0.8f,
        TargetMode = MobilityEdgeTargetMode.TargetAlly, KinematicsKind = MobilityEdgeKinematics.SlideDash,
        UsageCostPenaltyYalms = 0.8f, UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
    };

    private static SolverResult SolveStack(GoalSpec goal, MobilityEdgeOption option, CombatValueField combat = default,
        ReadOnlySpan<HazardPrimitive> hazards = default, GoalSpec additional = default)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var constraints = HardConstraintBuffer.FromGoal(goal, HardConstraintPriority.Critical);
        if (additional.Kind != GoalKind.None)
            constraints.TryAddGoal(additional, HardConstraintPriority.High);
        var options = MobilityOptionBuffer.Empty;
        if (option.IsValid)
            options.TryAdd(option);
        return new HybridAvoidanceSolver().Solve(new SolverWorkspace(), domain, hazards, constraints, combat,
            SolverPlayerState.Standing(Vector2.Zero), 0f, SolverConfig.Default, [], options);
    }

    [Theory]
    [InlineData(2UL, 15f)]
    [InlineData(3UL, 14f)]
    public void PartyStackPlansOptionalAllyDashWithoutGroundHazardsAndRetainsSprint(ulong allyId, float x)
    {
        var goal = PartyStack(deadline: 2.45f);
        var walk = SolveStack(goal, default);
        var result = SolveStack(goal, StackDash(x, allyId));
        var dash = result.PlannedMobility;
        Assert.True(dash.HasAction);
        Assert.False(dash.IsSurvivalMandatory);
        Assert.Equal(PlannedMobilityEdgeKind.Evade, dash.EdgeKind);
        Assert.Equal(2UL, dash.StackTargetId);
        Assert.Equal(allyId, dash.TargetEntityId);
        Assert.True(goal.IsSatisfiedAt(dash.LandingPosXZ));
        Assert.True(walk.WantSprint);
        Assert.True(result.WantSprint);
        Assert.Equal(walk.NextWaypoint, result.NextWaypoint);
        Assert.Equal(walk.TargetPoint, result.TargetPoint);
    }

    [Fact]
    public void PartyStackDashRequiresASignificantWalkAndTheSameActiveCarrier()
    {
        var goal = PartyStack();
        var dash = StackDash();
        Assert.True(SolveStack(goal, dash).PlannedMobility.HasAction);
        Assert.False(SolveStack(goal with { IsPartyStack = false }, dash).PlannedMobility.HasAction);
        Assert.False(SolveStack(goal with { TargetEntityId = 3UL }, dash).PlannedMobility.HasAction);
        Assert.False(SolveStack(goal with { DeadlineSec = 0f }, dash).PlannedMobility.HasAction);
        Assert.False(SolveStack(goal, dash with { UsageCostPenaltyYalms = 30f }).PlannedMobility.HasAction);
        Assert.False(SolveStack(PartyStack(3f), StackDash(3f)).PlannedMobility.HasAction);
        Assert.False(SolveStack(PartyStack(8f), StackDash(8f)).PlannedMobility.HasAction);
    }

    [Fact]
    public void PartyStackDashRejectsUnsafePathsAndLandingsOutsideRequiredAreas()
    {
        var goal = PartyStack();
        var dash = StackDash();
        var fire = HazardPrimitive.CreateCircle(new(7f, 0f), 1f, 0f, 6f);
        Assert.False(SolveStack(goal, dash, hazards: [fire]).PlannedMobility.HasAction);
        Assert.False(SolveStack(goal, StackDash(11f, 3UL)).PlannedMobility.HasAction);
        var other = GoalSpec.CreatePointAnchor(new(12f, 0f), 0.5f);
        Assert.False(SolveStack(goal, dash, additional: other).PlannedMobility.HasAction);
    }

    [Fact]
    public void PartyStackDashPreservesReachWhenWalkingCanKeepAttacking()
    {
        var near = CombatValueField.CreateMelee(new(9f, 0f), 2f);
        var walk = SolveStack(PartyStack(), StackDash(), near);
        Assert.True(near.IsWithinAttackRange(walk.TargetPoint));
        Assert.False(walk.PlannedMobility.HasAction);

        var far = CombatValueField.CreateMelee(Vector2.Zero, 2f);
        var dash = SolveStack(PartyStack(18f, 3f), StackDash(18f), far).PlannedMobility;
        Assert.True(dash.HasAction);
        Assert.False(dash.IsSurvivalMandatory);
        Assert.False(far.IsWithinAttackRange(dash.LandingPosXZ));
        Assert.Equal(0f, dash.NetSavedGcds);
    }

    [Fact]
    public void StackCandidateCanStillRescueAnUnavoidableWalkButCannotArriveLate()
    {
        var goal = PartyStack(deadline: 1f);
        var dash = SolveStack(goal, StackDash()).PlannedMobility;
        Assert.True(dash.IsSurvivalMandatory);
        Assert.Equal(0UL, dash.StackTargetId);
        Assert.False(SolveStack(goal, StackDash() with { ActivationDelaySec = 0.8f }).PlannedMobility.HasAction);
    }

    [Fact]
    public void StackCarrierChangesInvalidateAnAllyPlanEvenAtTheSameLocation()
    {
        var input = new TacticalInputSlot { Goal = PartyStack() };
        input.MobilityOptions.TryAdd(StackDash(14f, 3UL));
        var initial = input.ComputePreemptionEdgeHash();
        input.MobilityOptions.TryAdd(StackDash(14.2f, 3UL));
        Assert.Equal(initial, input.ComputePreemptionEdgeHash());
        input.MobilityOptions.TryAdd(StackDash(14.2f, 3UL) with { StackTargetId = 4UL });
        Assert.NotEqual(initial, input.ComputePreemptionEdgeHash());
        input.MobilityOptions.TryAdd(StackDash(14.2f, 3UL));
        input.Goal = input.Goal with { IsPartyStack = false };
        Assert.NotEqual(initial, input.ComputePreemptionEdgeHash());
    }

    [Fact]
    public void ShortEscapeCanUseAnAllyWhenWalkingWouldLoseMeleeReach()
    {
        var combat = CombatValueField.CreateMelee(new(8f, 0f), 2f);
        var hazard = HazardPrimitive.CreateCircle(new(2f, 0f), 8f, 2f, 3f);
        var result = SolveMeleeEscape(combat, hazard, new(12.25f, 0f));
        Assert.InRange(result.RequiredMoveDistanceYalms, 6f, 7f);
        Assert.False(combat.IsWithinAttackRange(result.TargetPoint));
        var dash = result.PlannedMobility;
        Assert.True(dash.HasAction);
        Assert.False(dash.IsSurvivalMandatory);
        Assert.Equal(new Vector2(11.75f, 0f), dash.LandingPosXZ);
        Assert.True(combat.IsWithinAttackRange(dash.LandingPosXZ));
        Assert.True(dash.NetSavedGcds > 0f);
        Assert.False(SolveMeleeEscape(combat, hazard, new(14.5f, 0f)).PlannedMobility.HasAction);
    }

    [Fact]
    public void ShortWalkBarelyOutsideMeleeWithZeroSavedGcdsDoesNotSpendOptionalAllyDash()
    {
        var combat = CombatValueField.CreateMelee(new(6.5f, 0f), 2f); // attack range 4.85y -> x in [1.65, 11.35]
        // Wide rect covers x in [-3.5, +9.0], z in [-18, +18] with 1.4s start: right edge (+9.35) is unreachable even with Sprint,
        // so walking exits left to ~(-3.85, 0) (walkDist ~ 3.85y < 8y, outside melee).
        // Ally at (10.5, 0) lands safely at (10.0, 0) inside melee range, but outOfReach (~3.85y) / 6 - 0.8s <= 0 -> savedGcds == 0.
        var hazard = HazardPrimitive.CreateRect(new(2.75f, 0f), 0f, 18f, 6.25f, 18f, 1.4f, 2.4f);
        var result = SolveMeleeEscape(combat, hazard, new(10.5f, 0f), animLockSec: 0.8f);
        Assert.InRange(result.RequiredMoveDistanceYalms, 3.5f, 4.5f);
        Assert.False(combat.IsWithinAttackRange(result.TargetPoint));
        Assert.False(result.PlannedMobility.HasAction);

        // Control: identical safe melee ally with shorter animation lock (0.4s -> savedGcds > 0) IS selected,
        // proving the 0.8s case was rejected specifically by the zero-saved-GCD short-walk guard.
        var control = SolveMeleeEscape(combat, hazard, new(10.5f, 0f), animLockSec: 0.4f);
        Assert.True(control.PlannedMobility.HasAction);
        Assert.Equal(new Vector2(10.0f, 0f), control.PlannedMobility.LandingPosXZ);
        Assert.True(combat.IsWithinAttackRange(control.PlannedMobility.LandingPosXZ));
        Assert.True(control.PlannedMobility.NetSavedGcds > 0f);
    }

    [Fact]
    public void WalkingInsideMeleeReachDoesNotCountAsLostWeaponskills()
    {
        var combat = CombatValueField.CreateMelee(Vector2.Zero, 11f);
        var shortWalk = SolveMeleeEscape(combat, HazardPrimitive.CreateCircle(Vector2.Zero, 6f, 4f, 5f), new(12f, 0f));
        Assert.False(shortWalk.PlannedMobility.HasAction);

        var longWalk = SolveMeleeEscape(combat, HazardPrimitive.CreateCircle(Vector2.Zero, 10f, 4f, 5f), new(12f, 0f));
        Assert.True(longWalk.PlannedMobility.HasAction);
        Assert.Equal(0f, longWalk.PlannedMobility.NetSavedGcds);
    }

    [Fact]
    public void OnlyEmergencyEscapeCanLeaveMeleeForAnAlly()
    {
        var combat = CombatValueField.CreateMelee(new(0f, 5f), 2f);
        var ally = new Vector2(0f, 11f);
        var ordinary = SolveMeleeEscape(combat, HazardPrimitive.CreateCircle(Vector2.Zero, 10f, 4f, 5f), ally);
        Assert.False(ordinary.PlannedMobility.HasAction);
        var emergency = SolveMeleeEscape(combat, HazardPrimitive.CreateCircle(Vector2.Zero, 10f, 1.3f, 2f), ally);
        Assert.True(emergency.PlannedMobility.IsSurvivalMandatory);
        Assert.False(combat.IsWithinAttackRange(emergency.PlannedMobility.LandingPosXZ));
    }

    [Theory]
    [InlineData(PositionalSide.Rear, 2UL)]
    [InlineData(PositionalSide.Flank, 3UL)]
    public void EquallySafeMeleeLandingsRespectTheNextPositional(PositionalSide side, ulong expectedAlly)
    {
        var combat = CombatValueField.CreateMelee(new(14f, 0f), 2f, desiredPositional: side);
        var hazard = HazardPrimitive.CreateCircle(Vector2.Zero, 10f, 4f, 5f);
        var dash = SolveMeleeEscape(combat, hazard, new(14f, -4f), new(18f, 0f)).PlannedMobility;
        Assert.Equal(expectedAlly, dash.TargetEntityId);
        Assert.True(combat.IsWithinLegalPositionalSector(dash.LandingPosXZ));
    }

    [Theory]
    [InlineData(0.25f, 0f, 3UL)]
    [InlineData(0.27f, 0f, 2UL)]
    [InlineData(0.27f, 0.02f, 3UL)]
    public void SurvivalDashMustEnterTheAnchorByItsDeadline(float deadline, float activationDelay, ulong expectedAlly)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var player = SolverPlayerState.Standing(Vector2.Zero, 6f);
        var combat = CombatValueField.CreateMelee(new(13f, 4f), 2f);
        var goal = GoalSpec.CreatePointAnchor(new(10f, 0f), deadbandYalms: 4f) with { DeadlineSec = deadline };
        var hard = HardConstraintBuffer.Empty;
        hard.TryAddGoal(goal, HardConstraintPriority.High, id: 100u);

        var landing = new Vector2(9f, 3.4f);
        var option = new MobilityEdgeOption
        {
            ActionId = 34646u, TargetEntityId = 2UL, TargetMode = MobilityEdgeTargetMode.TargetAlly,
            FixedTargetPosXZ = landing + Vector2.Normalize(landing) * 0.5f, TargetHitboxRadiusYalms = 0.5f,
            MaxRangeYalms = 20f, KinematicsKind = MobilityEdgeKinematics.SlideDash, AnimationLockSec = 0.8f,
            ActivationDelaySec = activationDelay, UsageCostPenaltyYalms = 0.8f, IsSurvivalOnly = true,
            PreferMeleeUptime = true, UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        };
        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(option);
        options.TryAdd(option with { TargetEntityId = 3UL, FixedTargetPosXZ = new(7f, 0f) });
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, [], in hard,
            in combat, in player, 0f, SolverConfig.Default, [], in options);
        Assert.True(result.PlannedMobility.IsSurvivalMandatory);
        Assert.Equal(expectedAlly, result.PlannedMobility.TargetEntityId);
    }

    [Theory]
    [InlineData(0.04f, false)]
    [InlineData(0.06f, false)]
    [InlineData(0.10f, true)]
    public void BlinkMustReachTheAssignedPositionByItsDeadline(float deadline, bool expected)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var player = SolverPlayerState.Standing(Vector2.Zero, 6f);
        var goal = GoalSpec.CreatePointAnchor(new(10f, 0f), deadbandYalms: 4f) with { DeadlineSec = deadline };
        var hard = HardConstraintBuffer.FromGoal(in goal, HardConstraintPriority.High);
        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 155u, TargetMode = MobilityEdgeTargetMode.TargetAlly, TargetEntityId = 2UL,
            FixedTargetPosXZ = new Vector2(10f, 0f), TargetHitboxRadiusYalms = 0.5f,
            KinematicsKind = MobilityEdgeKinematics.Blink, MaxRangeYalms = 20f,
            AnimationLockSec = 0.6f, UsageCostPenaltyYalms = 2f, UsageFlags = MobilityEdgeUsageFlags.Evade
        });
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, [],
            in hard, CombatValueField.None, in player, 0f, SolverConfig.Default, [], in options);
        Assert.Equal(expected, result.PlannedMobility.HasAction);
    }

    private static SolverResult SolveMeleeEscape(CombatValueField combat, HazardPrimitive hazard, Vector2 ally, Vector2? other = null, float animLockSec = 0.8f)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 22f, 22f));
        var player = SolverPlayerState.Standing(Vector2.Zero, 6f);
        var options = MobilityOptionBuffer.Empty;
        var option = new MobilityEdgeOption
        {
            ActionId = 34646u, TargetEntityId = 2UL, TargetMode = MobilityEdgeTargetMode.TargetAlly,
            FixedTargetPosXZ = ally, TargetHitboxRadiusYalms = 0.5f, MaxRangeYalms = 20f,
            KinematicsKind = MobilityEdgeKinematics.SlideDash, AnimationLockSec = animLockSec,
            UsageCostPenaltyYalms = 0.8f, PreferMeleeUptime = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        };
        options.TryAdd(option);
        if (other is { } second)
            options.TryAdd(option with { TargetEntityId = 3UL, FixedTargetPosXZ = second });
        return new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, [hazard], HardConstraintBuffer.Empty,
            in combat, in player, 0f, SolverConfig.Default, ReadOnlySpan<HazardPrimitive>.Empty, in options);
    }

    [Fact]
    public void SlideDash_CrossingLethalFireWallIsRejected_WhileBlinkJumpsOverToSafety()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        // 持续火墙横跨 Z ∈ [2, 6]（t=0..10s），同时南侧 Z <= 2 在 t=1.0..2.5s 爆发即死 AoE，困住 (0, 0) 的玩家。
        var fireWall = HazardPrimitive.CreateRect(new Vector2(0f, 4f), 0f, 2f, 15f, 2f, startSec: 0f, endSec: 10f, id: 701u);
        var southTrap = HazardPrimitive.CreateRect(new Vector2(0f, -6.5f), 0f, 8.5f, 15f, 8.5f, startSec: 1.0f, endSec: 2.5f, id: 702u);
        ReadOnlySpan<HazardPrimitive> hazards = [fireWall, southTrap];
        var player = SolverPlayerState.Standing(new Vector2(0f, 0f), 6.0f);

        // 1. 仅给 SlideDash（直线滑步，如前冲步 10y 或定向地面滑步）：穿火墙必须被运动学线段检查拒绝！
        var slideOnly = MobilityOptionBuffer.Empty;
        slideOnly.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var resSlide = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in slideOnly);
        Assert.False(resSlide.PlannedMobility.HasAction,
            $"SlideDash must NOT cross active fire wall Z∈[2,6], got landing {resSlide.PlannedMobility.LandingPosXZ}.");

        // 2. 改给 Blink（瞬移，如忍者缩地 MaxRange=20y）：允许越过中间火墙落到安全北侧 (Z > 6) 完成救命逃生！
        solver.ResetHysteresis();
        var blinkOpts = MobilityOptionBuffer.Empty;
        blinkOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 2262u,
            TargetMode = MobilityEdgeTargetMode.GroundTarget,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var resBlink = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in blinkOpts);
        Assert.True(resBlink.PlannedMobility.HasAction, "Blink should jump over fire wall to safe north landing.");
        Assert.Equal(2262u, resBlink.PlannedMobility.ActionId);
        Assert.Equal(PlannedMobilityEdgeKind.Evade, resBlink.PlannedMobility.EdgeKind);
        Assert.True(resBlink.PlannedMobility.IsSurvivalMandatory);
        Assert.NotEqual(SolveTier.Unavoidable, resBlink.Tier);
        Assert.True(resBlink.PlannedMobility.LandingPosXZ.Y > 6.2f,
            $"Blink landing should be north of fire wall (Z>6.2), got {resBlink.PlannedMobility.LandingPosXZ}.");
        Assert.False(resBlink.PlannedMobility.RequiresPreFacing);

        // 保持起点、落点和危险几何不变，只有明确禁止瞬移穿过的屏障才能拦下缩地。
        solver.ResetHysteresis();
        var fence = fireWall with { BlinkBarrier = new(fireWall.StartSec, fireWall.EndSec) };
        var blocked = solver.Solve(ws, in domain, [fence, southTrap], HardConstraintBuffer.Empty, CombatValueField.None,
            in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in blinkOpts);
        Assert.False(blocked.PlannedMobility.HasAction);
    }

    [Fact]
    public void SelfForwardAndSelfBackward_ComputeExactFFXIVPreFacingRadians()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        // 西侧超大范围 AoE (X <= +8, t=0.9..2.5s)，玩家在 (0, 0)：纯步行仅能走 ~2.7y 必死，唯一可行逃生方向为正东 (+X) 10y 落到 (+10, 0)。
        var westLethal = HazardPrimitive.CreateRect(new Vector2(-5f, 0f), 0f, 18f, 13f, 18f, startSec: 0.9f, endSec: 2.5f, id: 703u);
        ReadOnlySpan<HazardPrimitive> hazards = [westLethal];
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        // 1. SelfForward：要求面朝移动方向 atan2(dx, dz)（正东约 +π/2）。
        var forwardOpts = MobilityOptionBuffer.Empty;
        forwardOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var resFwd = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in forwardOpts);

        Assert.True(resFwd.PlannedMobility.HasAction);
        Assert.True(resFwd.PlannedMobility.RequiresPreFacing);
        var fwdMoveDir = Vector2.Normalize(resFwd.PlannedMobility.LandingPosXZ - player.Position);
        var fwdFacingVec = MechanicsMath.DirectionFromFacing(resFwd.PlannedMobility.RequiredPreFacingRad);
        Assert.True(Vector2.Dot(fwdMoveDir, fwdFacingVec) > 0.995f,
            $"SelfForward pre-facing ({resFwd.PlannedMobility.RequiredPreFacingRad:F3}) must align with move dir {fwdMoveDir}.");

        // 2. SelfBackward：要求面朝移动反方向 moveDir + π（正东后跳须面朝正西约 -π/2）。
        solver.ResetHysteresis();
        var backOpts = MobilityOptionBuffer.Empty;
        backOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 112u,
            TargetMode = MobilityEdgeTargetMode.SelfBackward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.Backstep
        });

        var resBack = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in backOpts);

        Assert.True(resBack.PlannedMobility.HasAction);
        Assert.True(resBack.PlannedMobility.RequiresPreFacing);
        var backMoveDir = Vector2.Normalize(resBack.PlannedMobility.LandingPosXZ - player.Position);
        var backFacingVec = MechanicsMath.DirectionFromFacing(resBack.PlannedMobility.RequiredPreFacingRad);
        Assert.True(Vector2.Dot(backMoveDir, -backFacingVec) > 0.995f,
            $"SelfBackward pre-facing ({resBack.PlannedMobility.RequiredPreFacingRad:F3}) must oppose move dir {backMoveDir}.");
    }

    [Fact]
    public void FixedDirectionBackstep_DoesNotFireForNonUrgentSafeWalkWithPlentyOfSlack()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
        var cfg = SolverConfig.Default;
        var player = SolverPlayerState.Standing(new Vector2(100.5f, 99.7f), 6.0f);
        // 复现极恩欧 F2 88.929s：玩家身处安全区，目标在 12.5y 外（3.5y 半径，10y 后跳可直接落入圈内），
        // 截止时间充裕（9.0s，步行 1.5s 余量 > 7s）时不得滥交固定方向后跳冷却。
        var goal = GoalSpec.CreateSoakDisk(new Vector2(88.0f, 100.0f), effectiveRadiusYalms: 3.5f, soakWeight: 5.0f) with { DeadlineSec = 9.0f };
        var hard = HardConstraintBuffer.FromGoal(in goal, HardConstraintPriority.Critical);
        var backOpts = MobilityOptionBuffer.Empty;
        backOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 112u,
            TargetMode = MobilityEdgeTargetMode.SelfBackward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.Backstep
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var resRelaxed = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hard, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in backOpts);
        Assert.True(resRelaxed.NeedsMove);
        Assert.False(resRelaxed.PlannedMobility.HasAction,
            "Safe non-urgent walk with >=1.5s slack must not burn a fixed-direction backstep cooldown.");

        // 负向对照：同一场景若死线紧迫（1.0s，步行 1.5s 来不及），仍须触发救命后跳。
        solver.ResetHysteresis();
        var urgentGoal = goal with { DeadlineSec = 1.0f };
        var urgentHard = HardConstraintBuffer.FromGoal(in urgentGoal, HardConstraintPriority.Critical);
        var resUrgent = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in urgentHard, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in backOpts);
        Assert.True(resUrgent.PlannedMobility.HasAction,
            "Urgent deadline that cannot be walked in time must still allow survival backstep.");
    }

    [Theory]
    [InlineData(22f, true)]
    [InlineData(22.2f, false)]
    public void EnemyGapCloserCountsTheTargetHitboxOnceForCastRange(float enemyX, bool inRange)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var cfg = SolverConfig.Default;
        var player = SolverPlayerState.Standing(Vector2.Zero, 6f);
        var combat = CombatValueField.CreateMelee(new Vector2(enemyX, 0f), targetHitboxRadiusYalms: 2f);
        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 25762u, TargetEntityId = 42UL, TargetMode = MobilityEdgeTargetMode.TargetEnemy,
            FixedTargetPosXZ = combat.TargetPositionXZ, TargetHitboxRadiusYalms = 2f,
            MaxRangeYalms = 20f, KinematicsKind = MobilityEdgeKinematics.SlideDash,
            UsageFlags = MobilityEdgeUsageFlags.ReEngage
        });

        var plan = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, [], HardConstraintBuffer.Empty,
            in combat, in player, 10f, in cfg, [], in options, new StubComputeClock()).PlannedMobility;
        Assert.Equal(inRange, plan.HasAction);
        if (inRange)
            Assert.Equal(enemyX - 2f, plan.LandingPosXZ.X, precision: 2);
    }

    [Theory]
    [InlineData(-6f, 10f, true)]
    [InlineData(-6f, 15f, true)]
    [InlineData(-8f, 10f, false)]
    [InlineData(6f, 10f, false)]
    [InlineData(0f, 10f, false)]
    public void EnemyBackstepChecksCastRangeAndLandsDirectlyAwayFromTarget(float enemyX, float travel, bool canEscape)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f));
        var cfg = SolverConfig.Default;
        var player = SolverPlayerState.Standing(Vector2.Zero, 6f);
        var hazard = HazardPrimitive.CreateRect(new Vector2(-5f, 0f), 0f, 18f, 13f, 18f, startSec: 0.9f, endSec: 2.5f, id: 703u);
        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 1234u,
            TargetEntityId = 501UL,
            TargetMode = MobilityEdgeTargetMode.TargetEnemy,
            FixedTargetPosXZ = new Vector2(enemyX, 0f),
            TargetHitboxRadiusYalms = 2f,
            MaxRangeYalms = 5f,
            FixedDistanceYalms = travel,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            UsageFlags = MobilityEdgeUsageFlags.Backstep | MobilityEdgeUsageFlags.Evade
        });

        var plan = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, [hazard],
            HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, [], in options).PlannedMobility;
        Assert.Equal(canEscape, plan.HasAction);
        if (canEscape)
        {
            Assert.Equal(501UL, plan.TargetEntityId);
            Assert.False(plan.RequiresPreFacing);
            Assert.Equal(new Vector2(travel, 0f), plan.LandingPosXZ);
        }
    }

    [Fact]
    public void EvadeEdge_RescuesWalkingDeadEndWithSurvivalOnlySkill_AndDoesNotWasteOnLowCostWalk()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 1. 步行死局：半径 12y 钢铁在 1.0s 后判定，玩家在圆心步行仅能跑 3.3y -> Unavoidable。
        // 即使技能标为 IsSurvivalOnly=true（如未获租约的带威力位移），救命危局下也必须放行脱险！
        var lethalChariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 12.0f, startSec: 1.0f, endSec: 2.0f, id: 704u);
        ReadOnlySpan<HazardPrimitive> lethalHazards = [lethalChariot];
        var playerCenter = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        var survivalOnlyOpts = MobilityOptionBuffer.Empty;
        survivalOnlyOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 9999u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 15f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 8.0f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var resRescue = solver.Solve(ws, in domain, lethalHazards, HardConstraintBuffer.Empty, CombatValueField.None, in playerCenter, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in survivalOnlyOpts);
        Assert.True(resRescue.PlannedMobility.HasAction);
        Assert.True(resRescue.PlannedMobility.IsSurvivalMandatory);
        Assert.Equal(PlannedMobilityEdgeKind.Evade, resRescue.PlannedMobility.EdgeKind);
        Assert.NotEqual(SolveTier.Unavoidable, resRescue.Tier);
        Assert.True(lethalChariot.SignedDistance(resRescue.PlannedMobility.LandingPosXZ) >= cfg.SafetyMarginYalms - 0.01f);

        // 2. 低代价步行即可安全避险：半径 3.5y 小圆在 2.0s 后判定，玩家在 (0, 2.5) 仅需侧移 ~1.6y。
        // 遵守 UsageCostPenaltyYalms 与低代价步行门控：绝不浪费位移技能！
        solver.ResetHysteresis();
        var smallCircle = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 3.5f, startSec: 2.0f, endSec: 3.0f, id: 705u);
        ReadOnlySpan<HazardPrimitive> smallHazards = [smallCircle];
        var playerNearEdge = SolverPlayerState.Standing(new Vector2(0f, 2.5f), 6.0f);

        var cheapWalkOpts = MobilityOptionBuffer.Empty;
        cheapWalkOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 4.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var resWalk = solver.Solve(ws, in domain, smallHazards, HardConstraintBuffer.Empty, CombatValueField.None, in playerNearEdge, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in cheapWalkOpts);
        Assert.False(resWalk.PlannedMobility.HasAction, "Low-cost walking dodge must NOT waste mobility skill.");
        Assert.True(resWalk.PlanNeedsMove);
    }

    [Fact]
    public void ReEngageEdge_GapsToFarAddImmediatelyAndSchedulesPostChariotReEngageAtResolveTime()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 1. 转火远距小怪：近战在 (0, 0)，新目标小怪在 (0, 14)，hitbox=1.5y（近战最大环 4.5y，需步行 9.5y）。
        var addPos = new Vector2(0f, 14f);
        const ulong addId = 0x4000_0099UL;
        var combatFarAdd = CombatValueField.CreateMelee(addPos, targetHitboxRadiusYalms: 1.5f);
        var gapCloseOpts = MobilityOptionBuffer.Empty;
        gapCloseOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 25762u, // 武僧雷鸣脚/零威力突进示例
            TargetEntityId = addId,
            FixedTargetPosXZ = addPos,
            TargetHitboxRadiusYalms = 1.5f,
            TargetMode = MobilityEdgeTargetMode.TargetEnemy,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.ReEngage
        });

        var playerAtOrigin = SolverPlayerState.Standing(Vector2.Zero, 6.0f);
        var resSwitch = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in combatFarAdd, in playerAtOrigin, nowSec: 1.0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in gapCloseOpts);

        Assert.True(resSwitch.PlannedMobility.HasAction, "Expected immediate Re-engage edge when switching to far add.");
        Assert.Equal(PlannedMobilityEdgeKind.ReEngage, resSwitch.PlannedMobility.EdgeKind);
        Assert.Equal(addId, resSwitch.PlannedMobility.TargetEntityId);
        Assert.Equal(1.0f, resSwitch.PlannedMobility.ExecuteAtSec, precision: 2);
        Assert.True(combatFarAdd.IsWithinAttackRange(resSwitch.PlannedMobility.LandingPosXZ));
        Assert.True(resSwitch.PlannedMobility.NetSavedWalkYalms >= 9.0f,
            $"Expected >=9.0y saved walk, got {resSwitch.PlannedMobility.NetSavedWalkYalms:F2}y.");
        Assert.True(resSwitch.PlannedMobility.NetSavedGcds >= 0.40f,
            $"Expected >=0.40 saved GCDs (9.5y walk minus ~0.45s dash), got {resSwitch.PlannedMobility.NetSavedGcds:F2}.");

        // 2. 躲避脚下大钢铁后定时返场：Boss 在 (0,0) hitbox=2.0y (近战环 5.0y)，半径 11.5y 钢铁 t=0.0..1.4s。
        // 玩家已在圈外安全处 (0, 12.2)，此时不可立刻突进（Boss 脚下仍在钢铁内），应排程在钢铁结算后 t≈1.48s 立刻突进返场！
        solver.ResetHysteresis();
        var bigChariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 11.5f, startSec: 0.0f, endSec: 1.4f, id: 706u);
        ReadOnlySpan<HazardPrimitive> chariotHazards = [bigChariot];
        var combatBoss = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f);
        const ulong bossId = 0x4000_0001UL;
        var bossReEngageOpts = MobilityOptionBuffer.Empty;
        bossReEngageOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 25762u,
            TargetEntityId = bossId,
            FixedTargetPosXZ = Vector2.Zero,
            TargetHitboxRadiusYalms = 2.0f,
            TargetMode = MobilityEdgeTargetMode.TargetEnemy,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.ReEngage
        });

        var playerOutside = SolverPlayerState.Standing(new Vector2(0f, 12.2f), 6.0f);
        var resDelayed = solver.Solve(ws, in domain, chariotHazards, HardConstraintBuffer.Empty, in combatBoss, in playerOutside, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in bossReEngageOpts);

        Assert.True(resDelayed.PlannedMobility.HasAction, "Expected post-Chariot delayed Re-engage action.");
        Assert.Equal(PlannedMobilityEdgeKind.ReEngage, resDelayed.PlannedMobility.EdgeKind);
        Assert.Equal(bossId, resDelayed.PlannedMobility.TargetEntityId);
        Assert.True(resDelayed.PlannedMobility.ExecuteAtSec >= 1.45f,
            $"Delayed Re-engage must wait until Chariot ends (1.4s), got ExecuteAtSec={resDelayed.PlannedMobility.ExecuteAtSec:F2}s.");
        Assert.True(combatBoss.IsWithinAttackRange(resDelayed.PlannedMobility.LandingPosXZ));
        Assert.True(resDelayed.PlannedMobility.NetSavedWalkYalms >= 6.5f);
        Assert.True(resDelayed.PlannedMobility.NetSavedGcds >= 0.30f,
            $"Expected >=0.30 saved GCDs (7.2y walk minus ~0.37s dash), got {resDelayed.PlannedMobility.NetSavedGcds:F2}.");
        // 当前正在判定的大钢铁期间，玩家当前站位/首航点与等待点均须严格保持在活跃大钢铁之外！
        Assert.True(bigChariot.SignedDistance(resDelayed.NextWaypoint) >= cfg.SafetyMarginYalms - 0.01f,
            $"Current NextWaypoint {resDelayed.NextWaypoint} must remain outside active Chariot until ExecuteAtSec.");
        if (resDelayed.HasSippWait)
        {
            Assert.True(resDelayed.WaitDurationSec > 0.1f);
            Assert.True(bigChariot.SignedDistance(resDelayed.WaitPoint) >= cfg.SafetyMarginYalms - 0.01f,
                $"WaitPoint {resDelayed.WaitPoint} must remain outside active Chariot.");
        }
    }

    [Theory]
    [InlineData(0f, 10f, false)]
    [InlineData(1f, 10f, false)]
    [InlineData(0f, 0.3f, true)]
    [InlineData(0f, 10f, true)]
    public void DelayedReEngageUsesTheWaitPointBeforeWalkingBackIntoMeleeRange(
        float extraClearance, float nowSec, bool followUpDonut)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f));
        var cfg = SolverConfig.Default with { ExtraSafetyClearanceYalms = extraClearance, ArrivalDeadbandYalms = 0.30f };
        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2f, meleeReachYalms: 2.85f);
        var player = SolverPlayerState.Standing(new Vector2(11f, 0f), 6f);
        var hazard = HazardPrimitive.CreateCircle(Vector2.Zero, 8f, startSec: nowSec, endSec: nowSec + 1.2f);
        ReadOnlySpan<HazardPrimitive> hazards = followUpDonut
            ? [hazard, HazardPrimitive.CreateDonut(Vector2.Zero, 5.5f, 22f, startSec: nowSec + 3.2f, endSec: nowSec + 4.2f)]
            : [hazard];
        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 25762u,
            TargetEntityId = 42UL,
            FixedTargetPosXZ = Vector2.Zero,
            TargetHitboxRadiusYalms = 2f,
            TargetMode = MobilityEdgeTargetMode.TargetEnemy,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 0.8f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.ReEngage
        });

        var result = new HybridAvoidanceSolver().Solve(
            new SolverWorkspace(), in domain, hazards, HardConstraintBuffer.Empty, in combat,
            in player, nowSec, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in options, new StubComputeClock());

        Assert.True(result.HasSippWait);
        Assert.True(hazard.SignedDistance(result.WaitPoint) >= cfg.SafetyMarginYalms);
        Assert.True(result.PlannedMobility.HasAction);
        Assert.Equal(PlannedMobilityEdgeKind.ReEngage, result.PlannedMobility.EdgeKind);
        Assert.Equal(nowSec + 1.28f, result.PlannedMobility.ExecuteAtSec, precision: 3);
        Assert.Equal(result.WaitPoint.Length() - combat.EffectiveMaxAttackRangeYalms,
            result.PlannedMobility.NetSavedWalkYalms, precision: 2);
    }

    [Fact]
    public void TacticalPipelineKernel_ForwardsMobilityOptionsAndAllocatesZeroBytesInHotPath()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        var kernel = new TacticalPipelineKernel();
        var input = new TacticalInputSlot();
        var plan = new CommittedTrajectoryPlan();
        var cancel = new SolveCancellationToken();

        var bossPos = new Vector2(0f, 12f);
        var combat = CombatValueField.CreateMelee(bossPos, targetHitboxRadiusYalms: 2.0f);
        var mobOpts = MobilityOptionBuffer.Empty;
        mobOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 25762u,
            TargetEntityId = 42UL,
            FixedTargetPosXZ = bossPos,
            TargetHitboxRadiusYalms = 2.0f,
            TargetMode = MobilityEdgeTargetMode.TargetEnemy,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.ReEngage
        });
        mobOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 3.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.ReEngage
        });

        input.ArenaSummary = new TacticalArenaSummary { Arena = arena };
        input.SolverConfig = SolverConfig.Default;
        input.NowSec = 0f;
        input.SelfPositionXZ = Vector2.Zero;
        input.ExtrapolatedSelfXZ = Vector2.Zero;
        input.MoveSpeedYalmsPerSec = 6.0f;
        input.CombatValue = combat;
        input.MobilityOptions = mobOpts;

        // 充分预热（>=64 轮并覆盖 Evade / FutureHazards / ReEngage 路径），确保 .NET Tiered JIT（30 次调用阈值）
        // 在首次冷启测试时即完成 Tier 0 -> Tier 1 晋升，避免后台晋升噪声污染 0 B 热路径测量。
        input.Hazards[0] = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 5.0f, startSec: 0.9f, endSec: 2.0f, id: 790u);
        input.HazardCount = 1;
        input.FutureHazards[0] = HazardPrimitive.CreateCircle(new Vector2(6f, 0f), radiusYalms: 4.0f, startSec: 2.6f, endSec: 3.4f, id: 791u);
        input.FutureHazardCount = 1;
        for (var i = 0; i < 40; i++)
            kernel.Solve(input, plan, ref cancel);

        input.HazardCount = 0;
        input.FutureHazardCount = 0;
        for (var i = 0; i < 64; i++)
            kernel.Solve(input, plan, ref cancel);

        Assert.True(plan.IsValid);
        Assert.True(plan.PlannedMobility.HasAction);
        Assert.Equal(PlannedMobilityEdgeKind.ReEngage, plan.PlannedMobility.EdgeKind);
        Assert.Equal(25762u, plan.PlannedMobility.ActionId);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            kernel.Solve(input, plan, ref cancel);
            if (!plan.PlannedMobility.HasAction)
                throw new InvalidOperationException("Expected PlannedMobility in hot-path benchmark.");
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void SlideDash_CrossingArenaHoleIsRejected_WhileBlinkAndAnchorReturnSucceed()
    {
        // 中央带 r=4y 致命坑洞的矩形场地：玩家在南侧 (0, -7)，安全锚点/黑魔纹在北侧 (0, +7)。
        // 南半区 t=1.0..2.5s 爆发即死 AoE，必须越过中央坑洞抵达北侧。
        var outer = ArenaBounds.CreateRect(Vector2.Zero, 14f, 14f);
        var hole = ArenaBounds.CreateCircle(Vector2.Zero, radiusYalms: 4.0f);
        var compositeArena = ArenaBounds.CreateComposite(outer, [hole]);
        var domain = WalkableDomain.FromArena(compositeArena);
        var cfg = SolverConfig.Default;

        var southLethal = HazardPrimitive.CreateRect(new Vector2(0f, -8f), 0f, 5f, 14f, 6f, startSec: 1.0f, endSec: 2.5f, id: 707u);
        ReadOnlySpan<HazardPrimitive> hazards = [southLethal];
        var player = SolverPlayerState.Standing(new Vector2(0f, -7f), 6.0f);

        // 1. SlideDash 锚点回归（如黑魔魔纹步直线滑行）：穿过中央坑洞必须被拒绝！
        var slideAnchor = MobilityOptionBuffer.Empty;
        slideAnchor.TryAdd(new MobilityEdgeOption
        {
            ActionId = 7419u,
            FixedTargetPosXZ = new Vector2(0f, 7f),
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AnchorReturn
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var resSlide = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in slideAnchor);
        Assert.False(resSlide.PlannedMobility.HasAction, "SlideDash must NOT cross central arena cutout/pit.");

        // 2. Blink 锚点回归（如镰刀地狱回归瞬移）：越过中央坑洞直达安全锚点 (0, +7)！
        solver.ResetHysteresis();
        var blinkAnchor = MobilityOptionBuffer.Empty;
        blinkAnchor.TryAdd(new MobilityEdgeOption
        {
            ActionId = 24403u,
            FixedTargetPosXZ = new Vector2(0f, 7f),
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 25f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AnchorReturn
        });

        var resBlink = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in blinkAnchor);
        Assert.True(resBlink.PlannedMobility.HasAction, "Blink AnchorReturn should safely cross central cutout to anchor.");
        Assert.Equal(PlannedMobilityEdgeKind.AnchorReturn, resBlink.PlannedMobility.EdgeKind);
        Assert.Equal(new Vector2(0f, 7f), resBlink.PlannedMobility.LandingPosXZ);
        Assert.False(resBlink.PlannedMobility.RequiresPreFacing);
    }

    [Fact]
    public void EvadeEdge_OptimizationHonorsUsageCostPenaltyAgainstLongWalk()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 18f, 18f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        // 宽西半场 AoE (X <= +8, t=3.0..4.5s)，玩家在 (0, 0)：纯步行需走 ~8.6y（完全可按时走出去，非救命死局）。
        var wideWest = HazardPrimitive.CreateRect(new Vector2(-4f, 0f), 0f, 18f, 12f, 18f, startSec: 3.0f, endSec: 4.5f, id: 708u);
        ReadOnlySpan<HazardPrimitive> hazards = [wideWest];
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        // 1. 低使用惩罚（Tier 0 充能充裕，UsageCostPenaltyYalms=2.5y）：位移边在同口径竞价中胜过 8.6y 长跑。
        var cheapDash = MobilityOptionBuffer.Empty;
        cheapDash.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.5f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var resCheap = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in cheapDash);
        Assert.True(resCheap.PlannedMobility.HasAction, "Low-penalty Tier 0 dash should win against 8.6y walk.");
        Assert.False(resCheap.PlannedMobility.IsSurvivalMandatory);
        Assert.True(resCheap.PlannedMobility.NetSavedWalkYalms >= 7.0f);

        // 2. 高使用惩罚（UsageCostPenaltyYalms=12.0y，如保守保留最后一层充能）：纯步行 8.6y 胜出，不消耗位移技能！
        solver.ResetHysteresis();
        var expensiveDash = MobilityOptionBuffer.Empty;
        expensiveDash.TryAdd(new MobilityEdgeOption
        {
            ActionId = 16010u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 10f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 12.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade
        });

        var resExpensive = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in expensiveDash);
        Assert.False(resExpensive.PlannedMobility.HasAction, "High UsageCostPenaltyYalms must preserve mobility charge when walking is safe.");
    }

    [Fact]
    public void DelayedReEngageAndBlink_RejectOverlappingFutureHazardsWhileAllowingFarFutureWaves()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 1. Stage 0 大钢铁 (0..1.4s) + futureHazards 中紧随覆盖 Boss 的二波威胁 (1.6..2.6s)：
        //    延迟 Re-engage-Edge (ExecuteAtSec≈1.48s, landSec≈1.85s) 必须拒绝跳入该致命二波威胁！
        var stage0Chariot = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 11.5f, startSec: 0.0f, endSec: 1.4f, id: 709u);
        var stage1FollowUp = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 8.0f, startSec: 1.6f, endSec: 2.6f, id: 710u);
        ReadOnlySpan<HazardPrimitive> active = [stage0Chariot];
        ReadOnlySpan<HazardPrimitive> overlappingFuture = [stage1FollowUp];

        var combatBoss = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2.0f);
        var bossReEngageOpts = MobilityOptionBuffer.Empty;
        bossReEngageOpts.TryAdd(new MobilityEdgeOption
        {
            ActionId = 25762u,
            TargetEntityId = 1001UL,
            FixedTargetPosXZ = Vector2.Zero,
            TargetHitboxRadiusYalms = 2.0f,
            TargetMode = MobilityEdgeTargetMode.TargetEnemy,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 20f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 2.0f,
            UsageFlags = MobilityEdgeUsageFlags.ReEngage
        });

        var playerOutside = SolverPlayerState.Standing(new Vector2(0f, 12.2f), 6.0f);
        var resBlocked = solver.Solve(ws, in domain, active, HardConstraintBuffer.Empty, in combatBoss, in playerOutside, nowSec: 0f, in cfg, overlappingFuture, in bossReEngageOpts);
        Assert.False(resBlocked.PlannedMobility.HasAction,
            $"Delayed Re-engage must NOT dash into overlapping Stage +1 futureHazard (1.6..2.6s), got ExecuteAtSec={resBlocked.PlannedMobility.ExecuteAtSec:F2}s -> {resBlocked.PlannedMobility.LandingPosXZ}.");

        // 2. 若 futureHazard 远晚于非生存驻留视界（landSec≈1.85s + L0HorizonSafeSec=6.0s -> 7.85s，如 t=9.0..10.0s），不应误杀正常延迟返场。
        solver.ResetHysteresis();
        var farFuture = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 8.0f, startSec: 9.0f, endSec: 10.0f, id: 711u);
        ReadOnlySpan<HazardPrimitive> farFutureSpan = [farFuture];
        var resAllowed = solver.Solve(ws, in domain, active, HardConstraintBuffer.Empty, in combatBoss, in playerOutside, nowSec: 0f, in cfg, farFutureSpan, in bossReEngageOpts);
        Assert.True(resAllowed.PlannedMobility.HasAction, "Far-future wave (t=9..10s) should not block valid post-Chariot Re-engage.");
        Assert.Equal(PlannedMobilityEdgeKind.ReEngage, resAllowed.PlannedMobility.EdgeKind);

        // 3. 延迟 SlideDash 飞行线段在 [dashStartSec, landSec] 穿越当时生效的 futureHazard 墙体时必须被拒（即使落点安全）。
        solver.ResetHysteresis();
        var futureWallBetween = HazardPrimitive.CreateRect(new Vector2(0f, 7.0f), 0f, 1.5f, 15f, 1.5f, startSec: 1.45f, endSec: 2.5f, id: 712u);
        ReadOnlySpan<HazardPrimitive> wallFutureSpan = [futureWallBetween];
        var resWallSlide = solver.Solve(ws, in domain, active, HardConstraintBuffer.Empty, in combatBoss, in playerOutside, nowSec: 0f, in cfg, wallFutureSpan, in bossReEngageOpts);
        Assert.False(resWallSlide.PlannedMobility.HasAction,
            "Delayed SlideDash must reject crossing a futureHazard wall active during flight [dashStartSec, landSec].");

        // 4. Blink 落点被与驻留窗重叠的 futureHazard 覆盖时必须拒绝。
        solver.ResetHysteresis();
        var blinkAnchor = MobilityOptionBuffer.Empty;
        blinkAnchor.TryAdd(new MobilityEdgeOption
        {
            ActionId = 24403u,
            FixedTargetPosXZ = new Vector2(0f, 0f),
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 25f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 1.0f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AnchorReturn
        });
        var immediateFutureCover = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 4.0f, startSec: 1.0f, endSec: 2.5f, id: 713u);
        var southLethal = HazardPrimitive.CreateRect(new Vector2(0f, -10f), 0f, 6f, 15f, 6f, startSec: 0.9f, endSec: 2.0f, id: 714u);
        var playerSouth = SolverPlayerState.Standing(new Vector2(0f, -8f), 6.0f);
        var resBlinkBlocked = solver.Solve(ws, in domain, [southLethal], HardConstraintBuffer.Empty, CombatValueField.None, in playerSouth, nowSec: 0f, in cfg, [immediateFutureCover], in blinkAnchor);
        Assert.False(resBlinkBlocked.PlannedMobility.HasAction,
            "Blink landing covered by overlapping futureHazard must be rejected.");
    }

    [Fact]
    public void BlinkBarrier_ThinWallBlocksOnlyCrossingEvenWithZeroMargin()
    {
        var wall = HazardPrimitive.CreateRect(new Vector2(0.123f, 0f), 0f, 2f, 0.002f, 2f, 0f, 10f)
            with { BlinkBarrier = new(0f, 10f) };
        var from = new Vector2(-5f, 0f);
        Assert.False(BlinkBarrier.IsPathClear([wall], [], from, new Vector2(5f, 0f), 1f, 1.08f, 0f));
        Assert.True(BlinkBarrier.IsPathClear([wall], [], from, new Vector2(5f, 6f), 1f, 1.08f, 0f));
    }

    [Theory]
    [InlineData(0.002f, -0.01f)]    // 起点在薄墙外、余量内，不能一步跳到另一侧。
    [InlineData(0.002f, -0.001f)]   // 起点在薄墙内。
    [InlineData(0.51f, -0.01f)]     // 起点位于厚墙中线附近。
    public void BlinkBarrier_OnlyAllowsOutwardEscapeFromWallOrItsMargin(float halfWidth, float startX)
    {
        var wall = HazardPrimitive.CreateRect(Vector2.Zero, 0f, 2f, halfWidth, 2f, 0f, 10f)
            with { BlinkBarrier = new(0f, 10f) };
        var from = new Vector2(startX, 0f);
        Assert.False(BlinkBarrier.IsPathClear([wall], [], from, Vector2.UnitX, 1f, 1.08f, 0.25f));
        Assert.True(BlinkBarrier.IsPathClear([wall], [], from, -Vector2.UnitX, 1f, 1.08f, 0.25f));
    }

    [Fact]
    public void BlinkBarrier_RespectsRotatedAsymmetricWallAndItsEnds()
    {
        var wall = HazardPrimitive.CreateRect(Vector2.Zero, MathF.PI / 2f, 4f, 0.002f, 1f, 0f, 10f)
            with { BlinkBarrier = new(0f, 10f) };
        var from = new Vector2(3f, 0.01f);
        Assert.False(BlinkBarrier.IsPathClear([], [wall], from, new Vector2(3f, -1f), 1f, 1.08f, 0.25f));
        Assert.True(BlinkBarrier.IsPathClear([], [wall], from, new Vector2(3f, 1f), 1f, 1.08f, 0.25f));
        Assert.True(BlinkBarrier.IsPathClear([], [wall], new Vector2(-1.1f, 0f), new Vector2(-2f, 0f), 1f, 1.08f, 0.25f));
    }

    [Fact]
    public void BlinkBarrier_PreemptsPlanOnActivationButNotOnRollingExpiry()
    {
        var slot = new TacticalInputSlot { NowSec = 1f, HazardCount = 1 };
        var wall = HazardPrimitive.CreateRect(Vector2.Zero, 0f, 5f, 0.1f, 5f, 1f, 11f);
        slot.Hazards[0] = wall with { BlinkBarrier = new(2f, 11f) };
        var warning = slot.ComputePreemptionEdgeHash();
        slot.NowSec = 2f;
        var active = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(warning, active);
        slot.NowSec = 3f;
        slot.Hazards[0] = wall with { BlinkBarrier = new(2f, 13f) };
        Assert.Equal(active, slot.ComputePreemptionEdgeHash());
    }

    [Theory]
    [InlineData(8f, 1.3f, true, false)]   // 返场时屏障已生效。
    [InlineData(8f, 1.3f, false, true)]   // 普通地火可以越过。
    [InlineData(16f, 1.3f, true, true)]   // 起点与落点位于屏障同侧。
    [InlineData(8f, 1.55f, true, false)]  // 1.48 秒起步，瞬移在途的最后 0.01 秒屏障开启。
    [InlineData(8f, 1.57f, true, true)]   // 1.56 秒已落地，不能再重复叠加快照余量。
    [InlineData(8f, 3f, true, true)]      // 抵达后才生效的屏障不阻挡本次瞬移。
    public void DelayedBlinkReEngage_ChecksBarriersDuringTransit(float wallZ, float startSec, bool blocksBlink, bool canReturn)
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 2f);
        var player = SolverPlayerState.Standing(new Vector2(0f, 12.2f), 6f);
        var chariot = HazardPrimitive.CreateCircle(Vector2.Zero, 11.5f, startSec: 0f, endSec: 1.4f);
        var wall = HazardPrimitive.CreateRect(new Vector2(0f, wallZ), 0f, 0.5f, 20f, 0.5f, startSec, endSec: 5f)
            with { BlinkBarrier = blocksBlink ? new BlinkBarrier(startSec, 5f) : default };
        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 2262u,
            TargetMode = MobilityEdgeTargetMode.GroundTarget,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 20f,
            UsageFlags = MobilityEdgeUsageFlags.ReEngage
        });

        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, [chariot],
            HardConstraintBuffer.Empty, in combat, in player, 0f, SolverConfig.Default, [wall], in options, new StubComputeClock());
        Assert.Equal(canReturn, result.PlannedMobility.HasAction);
        if (canReturn)
        {
            Assert.Equal(PlannedMobilityEdgeKind.ReEngage, result.PlannedMobility.EdgeKind);
            Assert.InRange(result.PlannedMobility.ExecuteAtSec, 1.4f, 1.6f);
        }
    }

    [Fact]
    public void FixedForwardDash_RejectsShortWalkAndOvershoot_AllowsGenuineLongReEngage()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 22f, 22f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;
        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 3.0f);

        var dash = MobilityOptionBuffer.Empty;
        dash.TryAdd(new MobilityEdgeOption
        {
            ActionId = 24401u,
            TargetMode = MobilityEdgeTargetMode.SelfForward,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            FixedDistanceYalms = 15.0f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 1.5f,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.ReEngage
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 1. 仅超出近战环 3.0y（Boss 在 0，攻击环半径 6.0y，玩家在 9.0y）：拒绝 15y 固定前冲（防止过冲到对面边缘）。
        var nearPlayer = SolverPlayerState.Standing(new Vector2(9.0f, 0f), 6.0f);
        var resShort = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in combat, in nearPlayer, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in dash);
        Assert.False(resShort.PlannedMobility.HasAction);

        // 2. 非生存危局短步行（3.0y 矩形危险，步行只需 ~3.5y）：拒绝 15y 固定前冲。
        solver.ResetHysteresis();
        var shortHazard = HazardPrimitive.CreateRect(new Vector2(0f, 0f), 0f, 10f, 6f, 10f, startSec: 3.0f, endSec: 4.5f, id: 720u);
        var shortWalkPlayer = SolverPlayerState.Standing(Vector2.Zero, 6.0f);
        var resShortEvade = solver.Solve(ws, in domain, [shortHazard], HardConstraintBuffer.Empty, CombatValueField.None, in shortWalkPlayer, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in dash);
        Assert.False(resShortEvade.PlannedMobility.HasAction);

        // 3. 真正远距返场（玩家在 16.0y，距近战环 10.0y，15y 前冲落点在 1.0y 牢固位于攻击环内）：允许使用。
        solver.ResetHysteresis();
        var farPlayer = SolverPlayerState.Standing(new Vector2(16.0f, 0f), 6.0f);
        var resFar = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in combat, in farPlayer, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in dash);
        Assert.True(resFar.PlannedMobility.HasAction);
        Assert.Equal(PlannedMobilityEdgeKind.ReEngage, resFar.PlannedMobility.EdgeKind);
        Assert.Equal(24401u, resFar.PlannedMobility.ActionId);
        Assert.True(Vector2.Distance(resFar.PlannedMobility.LandingPosXZ, Vector2.Zero) <= combat.EffectiveMaxAttackRangeYalms - 0.5f);
    }

    [Fact]
    public void BlinkAcrossHazard_DoesNotOverwriteWalkNextWaypointIntoHazard()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        // 中心钢铁危险 (0,0) r=6y 在 1.2..2.2s 生效；玩家安全站于北缘外 (0, 6.8f)，Boss 在南侧 (0, -7.5f) hitbox=2.0f。
        // 缩地（Blink）可越过中心危险直接落到 Boss 身边南侧，但绝不能用该对岸落点覆盖步行 NextWaypoint，防止去重/插技等待期间直线穿圈吃伤！
        var centerAoE = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 6.0f, startSec: 1.2f, endSec: 2.2f, id: 730u);
        var combat = CombatValueField.CreateMelee(new Vector2(0f, -7.5f), targetHitboxRadiusYalms: 2.0f);
        var player = SolverPlayerState.Standing(new Vector2(0f, 6.8f), 6.0f);

        var blink = MobilityOptionBuffer.Empty;
        blink.TryAdd(new MobilityEdgeOption
        {
            ActionId = 2262u,
            TargetMode = MobilityEdgeTargetMode.GroundTarget,
            KinematicsKind = MobilityEdgeKinematics.Blink,
            MaxRangeYalms = 20.0f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 1.0f,
            UsageFlags = MobilityEdgeUsageFlags.ReEngage | MobilityEdgeUsageFlags.Evade
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, [centerAoE], HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in blink);

        Assert.True(res.PlannedMobility.HasAction, "Blink should plan a ReEngage jump over the center circle.");
        Assert.Equal(2262u, res.PlannedMobility.ActionId);
        Assert.Equal(PlannedMobilityEdgeKind.ReEngage, res.PlannedMobility.EdgeKind);
        Assert.True(res.PlannedMobility.LandingPosXZ.Y < -4.0f,
            $"Blink landing should be on the far south side of the circle (Y < -4), got {res.PlannedMobility.LandingPosXZ}.");
        Assert.True(!res.NeedsMove || Vector2.Distance(res.NextWaypoint, Vector2.Zero) >= 6.0f,
            $"Walk fallback must NOT step into the telegraphed circle when Blink path crosses it; NeedsMove={res.NeedsMove}, NextWaypoint={res.NextWaypoint}.");
    }

    [Fact]
    public void AnchorReturn_7419_DoesNotJumpIntoDeferredHazardBeyondL0MinDwell()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var cfg = SolverConfig.CasterTurret;
        var leyLinesCenter = Vector2.Zero;
        // 玩家已在黑魔纹外安全区；4.5s 后结算的圆圈覆盖黑魔纹（超出旧 1.5s L0MinDwellSec，但在 6.0s L0HorizonSafeSec 内）。
        var deferredOnLl = HazardPrimitive.CreateCircle(leyLinesCenter, radiusYalms: 5.0f, startSec: 4.5f, endSec: 5.5f, id: 741901u);
        var zones = SpatialValueZoneSet.Empty;
        var anchorZone = SpatialValueZone.CreateCircle(
            1u, leyLinesCenter, 2.85f, 50.0f,
            ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards,
            boundarySampleCount: 12);
        zones.TryAdd(in anchorZone);
        var player = new SolverPlayerState
        {
            Position = new Vector2(8f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            ValueZones = zones,
            EffectiveGcdSec = 2.5f
        };
        var combat = new CombatValueField
        {
            IsActive = true,
            HasCombatTarget = true,
            TargetPositionXZ = new Vector2(0f, -10f),
            TargetHitboxRadiusYalms = 2.0f,
            RangedMaxRangeYalms = 25.0f,
            ValueZones = zones
        };

        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 7419u,
            FixedTargetPosXZ = leyLinesCenter,
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25.0f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 1.5f,
            IsSurvivalOnly = false,
            UsageFlags = MobilityEdgeUsageFlags.AnchorReturn | MobilityEdgeUsageFlags.Evade
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, [deferredOnLl], HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in options);

        Assert.False(res.PlannedMobility.HasAction && res.PlannedMobility.ActionId == 7419u,
            "BetweenTheLines (7419) must NOT jump back into a Ley Lines covered by a 4.5s deferred hazard.");
    }

    [Fact]
    public void AnchorReturn_7419_RejectedWhenViolatingMandatoryHardConstraint()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 30f));
        var cfg = SolverConfig.CasterTurret;
        var leyLinesCenter = Vector2.Zero;
        // 玩家已在黑魔纹外必踩塔 (10, 0) 内站稳；任何 7419 回跳都将破坏 Critical 硬约束。
        var towerGoal = GoalSpec.CreateSoakDisk(new Vector2(10f, 0f), effectiveRadiusYalms: 3.0f);
        var hard = HardConstraintBuffer.Empty;
        hard.TryAddGoal(in towerGoal, HardConstraintPriority.Critical, id: 1u);

        var zones = SpatialValueZoneSet.Empty;
        var anchorZone = SpatialValueZone.CreateCircle(
            1u, leyLinesCenter, 2.85f, 50.0f,
            ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards,
            boundarySampleCount: 12);
        zones.TryAdd(in anchorZone);
        var player = new SolverPlayerState
        {
            Position = new Vector2(10f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            ValueZones = zones,
            EffectiveGcdSec = 2.5f
        };
        var combat = new CombatValueField
        {
            IsActive = true,
            HasCombatTarget = true,
            TargetPositionXZ = new Vector2(0f, -10f),
            TargetHitboxRadiusYalms = 2.0f,
            RangedMaxRangeYalms = 25.0f,
            ValueZones = zones
        };
        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 7419u,
            FixedTargetPosXZ = leyLinesCenter,
            TargetMode = MobilityEdgeTargetMode.AnchorReturn,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25.0f,
            AnimationLockSec = 0.6f,
            UsageCostPenaltyYalms = 1.5f,
            IsSurvivalOnly = false,
            UsageFlags = MobilityEdgeUsageFlags.AnchorReturn | MobilityEdgeUsageFlags.Evade
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hard, in combat, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in options);

        Assert.False(res.PlannedMobility.HasAction && res.PlannedMobility.ActionId == 7419u,
            "BetweenTheLines (7419) must NOT yank the player out of a mandatory tower.");
    }

    [Fact]
    public void HardMarginSafePlayerWithSoftDriftZone_NeverTriggersSurvivalMobilityOrShortTargetAlly()
    {
        // 复现 T1295 355.5s / 552.8s：Boss 在 (100, 78)，45181 半径 20y 钢铁，玩家已在 (100.54, 98.68) (r=20.68y > 20.25y 硬安全边)。
        // 即使存在指向 Boss 中心的软漂移区与 1.0y ExtraSafetyClearance，且威胁接近尾声，也不得误判生存必选并反向短距以太步！
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.CasterTurret with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f };
        var boss = new Vector2(100f, 78f);
        var circle = HazardPrimitive.CreateCircle(boss, radiusYalms: 20.0f, startSec: 0.05f, endSec: 0.40f, id: 45181u);
        var combat = new CombatValueField
        {
            IsActive = true,
            HasCombatTarget = true,
            TargetPositionXZ = boss,
            TargetHitboxRadiusYalms = 20.0f,
            RangedMaxRangeYalms = 25.0f
        }.WithSoftDriftZone(5u, boss, radiusYalms: 15.0f, slopeWeight: 2.0f);

        var player = new SolverPlayerState
        {
            Position = new Vector2(100.54f, 98.68f),
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.38f
        };

        var options = MobilityOptionBuffer.Empty;
        options.TryAdd(new MobilityEdgeOption
        {
            ActionId = 155u,
            TargetEntityId = 1073769943UL,
            FixedTargetPosXZ = new Vector2(95.99f, 101.98f),
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25.0f,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 6.0f,
            IsSurvivalOnly = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, [circle], HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in options);

        Assert.Equal(SolveTier.L0Stay, res.Tier);
        Assert.False(res.NeedsMove);
        Assert.False(res.PlannedMobility.HasAction, "Hard-margin safe player must NOT trigger bogus HardMobility AM.");
    }

    [Fact]
    public void NonSurvivalTargetAlly_RejectsShortWalkAndSlidecastRatchet_AndPreservesWalkFallbackWhenPlanned()
    {
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 22f, 22f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.CasterTurret;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 1. 短距步行（5.5y，宽裕 4.5s，SlidecastRatchet 可覆盖）：绝不浪费非生存 TargetAlly 位移。
        var shortHazard = HazardPrimitive.CreateRect(new Vector2(-4f, 0f), 0f, 18f, 9.2f, 18f, startSec: 4.5f, endSec: 5.5f, id: 801u);
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);
        var shortAlly = MobilityOptionBuffer.Empty;
        shortAlly.TryAdd(new MobilityEdgeOption
        {
            ActionId = 155u,
            TargetEntityId = 2001UL,
            FixedTargetPosXZ = new Vector2(6.5f, 0f),
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25.0f,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 2.0f,
            IsSurvivalOnly = false,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });

        var resShort = solver.Solve(ws, in domain, [shortHazard], HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in shortAlly);
        Assert.False(resShort.PlannedMobility.HasAction, "Short (<8y) or SlidecastRatchet walk must NOT consume non-survival TargetAlly.");

        // 2. 长距非生存 TargetAlly 规划成立时，绝不用远距队友坐标覆写步行回退 TargetPoint/NextWaypoint。
        solver.ResetHysteresis();
        var longHazard = HazardPrimitive.CreateRect(new Vector2(-4f, 0f), 0f, 18f, 15.0f, 18f, startSec: 4.0f, endSec: 5.0f, id: 802u);
        var farAllyPos = new Vector2(18.0f, 6.0f);
        var longAlly = MobilityOptionBuffer.Empty;
        longAlly.TryAdd(new MobilityEdgeOption
        {
            ActionId = 155u,
            TargetEntityId = 2002UL,
            FixedTargetPosXZ = farAllyPos,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 25.0f,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 2.0f,
            IsSurvivalOnly = false,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });

        var resLong = solver.Solve(ws, in domain, [longHazard], HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in longAlly);
        Assert.True(resLong.PlannedMobility.HasAction, "Long (>=11y) evade with low-penalty TargetAlly should plan mobility.");
        Assert.Equal(farAllyPos, resLong.PlannedMobility.LandingPosXZ);
        Assert.True(Vector2.Distance(resLong.TargetPoint, farAllyPos) > 1.0f,
            $"TargetAlly plan must preserve walk fallback instead of overwriting TargetPoint to distant ally {farAllyPos}.");
    }

    [Fact]
    public void MeleeUptimeTargetAlly_RejectsShortZeroDowntimeWalk_AndPreservesSurvivalSprintOnTightFallback()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 24f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();

        // 1. 短距步行（~3.85y < 8y）虽离开近战攻击圈，但净挽回 GCD 为 0：不浪费 PreferMeleeUptime 队友位移；
        // 对照组仅将动画锁减至 0.4s 使净挽回 GCD > 0 后即放行，证实拒绝确由短步程零收益门控触发。
        var bossShort = new Vector2(6.5f, 0f);
        var combatShort = CombatValueField.CreateMelee(bossShort, targetHitboxRadiusYalms: 2.0f);
        var shortHazard = HazardPrimitive.CreateRect(new Vector2(2.75f, 0f), 0f, 18f, 6.25f, 18f, startSec: 1.4f, endSec: 2.4f, id: 803u);
        var playerShort = SolverPlayerState.Standing(Vector2.Zero, 6.0f);
        var shortMeleeOpt = MobilityOptionBuffer.Empty;
        var baseShortOpt = new MobilityEdgeOption
        {
            ActionId = 34646u,
            TargetEntityId = 2003UL,
            FixedTargetPosXZ = new Vector2(10.5f, 0f),
            TargetHitboxRadiusYalms = 0.5f,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 20.0f,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 0.5f,
            PreferMeleeUptime = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        };
        shortMeleeOpt.TryAdd(baseShortOpt);

        var resShort = solver.Solve(ws, in domain, [shortHazard], HardConstraintBuffer.Empty, in combatShort, in playerShort, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in shortMeleeOpt);
        Assert.InRange(resShort.RequiredMoveDistanceYalms, 3.5f, 4.5f);
        Assert.False(combatShort.IsWithinAttackRange(resShort.TargetPoint), "Walk endpoint must leave melee range so walkDamagesOutput=true.");
        Assert.False(resShort.PlannedMobility.HasAction, "Short (<8y) zero-downtime walk must NOT consume PreferMeleeUptime TargetAlly.");

        solver.ResetHysteresis();
        var controlShortOpt = MobilityOptionBuffer.Empty;
        controlShortOpt.TryAdd(baseShortOpt with { AnimationLockSec = 0.4f });
        var resControl = solver.Solve(ws, in domain, [shortHazard], HardConstraintBuffer.Empty, in combatShort, in playerShort, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in controlShortOpt);
        Assert.True(resControl.PlannedMobility.HasAction, "Control with positive saved GCDs must select the same safe melee ally.");
        Assert.True(resControl.PlannedMobility.NetSavedGcds > 0f);

        // 2. 长距紧急步行（步行需疾跑才赶得上死线，~14.5y / 2.2s），同时有可选 PreferMeleeUptime 队友突进：
        // 规划可选突进时仍须保留步行回退的 WantSprint=true，防止因等待免费窗口而被迫晚开疾跑吃技能。
        solver.ResetHysteresis();
        var bossFar = new Vector2(16f, 0f);
        var combatFar = CombatValueField.CreateMelee(bossFar, targetHitboxRadiusYalms: 2.0f);
        var tightHazard = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 13.5f, startSec: 2.35f, endSec: 3.35f, id: 804u);
        var tightMeleeOpt = MobilityOptionBuffer.Empty;
        tightMeleeOpt.TryAdd(new MobilityEdgeOption
        {
            ActionId = 34646u,
            TargetEntityId = 2004UL,
            FixedTargetPosXZ = new Vector2(15.0f, 0f),
            TargetHitboxRadiusYalms = 0.5f,
            TargetMode = MobilityEdgeTargetMode.TargetAlly,
            KinematicsKind = MobilityEdgeKinematics.SlideDash,
            MaxRangeYalms = 20.0f,
            AnimationLockSec = 0.8f,
            UsageCostPenaltyYalms = 0.5f,
            PreferMeleeUptime = true,
            UsageFlags = MobilityEdgeUsageFlags.Evade | MobilityEdgeUsageFlags.AllySnap
        });

        var resTight = solver.Solve(ws, in domain, [tightHazard], HardConstraintBuffer.Empty, in combatFar, in playerShort, nowSec: 0f, in cfg, ReadOnlySpan<HazardPrimitive>.Empty, in tightMeleeOpt);
        Assert.True(resTight.PlannedMobility.HasAction, "Expected optional PreferMeleeUptime TargetAlly dash on long tight escape.");
        Assert.False(resTight.PlannedMobility.IsSurvivalMandatory);
        Assert.True(resTight.WantSprint, "Optional TargetAlly dash must NOT clear survival WantSprint on walk fallback.");
    }
}
