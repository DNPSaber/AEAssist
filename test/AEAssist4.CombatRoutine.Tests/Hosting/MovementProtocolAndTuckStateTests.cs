using System.Numerics;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 运动协议代数枚举、<see cref="MovementArbiter.EvaluateMicroFloorDecision"/> 决策表、
/// <see cref="MeleeApproachTuckState"/> 迟滞状态机与 <see cref="CombatObjectiveBuilder.ComputeEffectiveArrivalToleranceYalms"/> 单元测试。
/// </summary>
public sealed class MovementProtocolAndTuckStateTests
{
    [Theory]
    [InlineData(MacroTravelMode.SetPosTeleport, false, false, false, true)]
    [InlineData(MacroTravelMode.SetPosHover, false, false, false, true)]
    [InlineData(MacroTravelMode.OffMeshTransitionDirect, false, false, false, true)]
    [InlineData(MacroTravelMode.OffMeshTransitionNavex, true, false, false, true)]
    [InlineData(MacroTravelMode.OffMeshTransitionNavex, false, false, false, false)]
    [InlineData(MacroTravelMode.DirectWalkExplicit, false, false, false, false)]
    [InlineData(MacroTravelMode.OffMeshTransitionDirect, false, true, false, false)]
    [InlineData(MacroTravelMode.OffMeshTransitionDirect, false, false, true, false)]
    public void IdleFloorOnlyHoldExemptionMatchesDecisionTable(
        MacroTravelMode travelMode,
        bool hasDirectDir,
        bool hasHazard,
        bool inCombat,
        bool expectSuppressed)
    {
        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(10f, 0f, 0f),
            DirectMoveDirection3D: hasDirectDir ? Vector3.UnitX : Vector3.Zero,
            TravelMode: travelMode);
        var micro = MicroMovementRequest.None with
        {
            HoldPosition = true,
            HasActiveHazard = hasHazard,
            FloorConstraint = MicroFloorConstraint.IdleFloorOnlyHold,
            IntentKind = MicroIntentKind.IdleFloorHold
        };

        var decision = MovementArbiter.EvaluateMicroFloorDecision(in macro, in micro, hasCombatPositioning: false, inCombat: inCombat);
        Assert.Equal(expectSuppressed, decision.SuppressIdleFloorHold);
        Assert.False(decision.RequireVerifiedPath);
        Assert.False(decision.ForceHoldPosition);
    }

    [Theory]
    [InlineData(MacroTravelMode.NavexPath, false, false, true, false)]
    [InlineData(MacroTravelMode.NavexPath, true, false, false, true)]
    [InlineData(MacroTravelMode.SetPosTeleport, false, false, false, false)]
    [InlineData(MacroTravelMode.SetPosHover, false, false, false, false)]
    [InlineData(MacroTravelMode.OffMeshTransitionDirect, false, false, false, false)]
    [InlineData(MacroTravelMode.AutoSlopeDirect, false, false, true, false)]
    public void RequireVerifiedPathHandlesSetPosOffMeshAndCombatState(
        MacroTravelMode travelMode,
        bool inCombat,
        bool hasCombatPositioning,
        bool expectVerified,
        bool expectForceHold)
    {
        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(15f, 0f, 0f),
            TravelMode: travelMode);
        var micro = MicroMovementRequest.None with { FloorConstraint = MicroFloorConstraint.RequireVerifiedPath };

        var decision = MovementArbiter.EvaluateMicroFloorDecision(in macro, in micro, hasCombatPositioning, inCombat);
        Assert.Equal(expectVerified, decision.RequireVerifiedPath);
        Assert.Equal(expectForceHold, decision.ForceHoldPosition);
        Assert.False(decision.SuppressIdleFloorHold);
    }

    [Theory]
    [InlineData(MacroTravelMode.NavexPath, true, true, false)]
    [InlineData(MacroTravelMode.NavexPath, false, false, true)]
    [InlineData(MacroTravelMode.OffMeshTransitionDirect, false, false, true)]
    [InlineData(MacroTravelMode.SetPosTeleport, false, false, false)]
    [InlineData(MacroTravelMode.SetPosHover, false, false, false)]
    public void CombatNavexOnlyRequiresCombatPositioningOrSetPos(
        MacroTravelMode travelMode,
        bool hasCombatPositioning,
        bool expectVerified,
        bool expectForceHold)
    {
        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(12f, 0f, 0f),
            TravelMode: travelMode);
        var micro = MicroMovementRequest.None with { FloorConstraint = MicroFloorConstraint.CombatNavexOnly };

        var decision = MovementArbiter.EvaluateMicroFloorDecision(in macro, in micro, hasCombatPositioning, inCombat: true);
        Assert.Equal(expectVerified, decision.RequireVerifiedPath);
        Assert.Equal(expectForceHold, decision.ForceHoldPosition);
        Assert.False(decision.SuppressIdleFloorHold);
    }

    [Fact]
    public void AutoSlopeDirectFallsBackToVerifiedNavexWhenFloorRequiresVerifiedPath()
    {
        var world = new AEAssist4.Simulation.SimulatedCombatWorld();
        var start = Vector3.Zero;
        var dest = new Vector3(15f, 0f, 0f);
        var wp = new Vector3(5f, 0f, 2f);
        world.SetPlayer(world.Player with { PositionYalms = start });
        var movement = new AEAssist4.Simulator.Mocks.MockMemApiMovement(world);
        var nav = new AEAssist4.Simulator.Mocks.MockMemApiNavigation(world)
        {
            IsAvailable = true,
            DeferPlanCompletion = true,
            CustomPathPlanner = (_, destination) => [wp, destination]
        };
        var arbiter = new MovementArbiter(movement, nav);

        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: dest,
            StopDistanceYalms: 0.5f,
            TravelMode: MacroTravelMode.AutoSlopeDirect);
        var micro = MicroMovementRequest.None with
        {
            FloorConstraint = MicroFloorConstraint.RequireVerifiedPath
        };

        var d1 = arbiter.Update(start, in micro, in macro, nowSec: 0f);
        Assert.Equal(MovementOwner.MacroNavex, d1.Owner);
        Assert.Equal(MovementLockReason.MacroNavex, arbiter.LastLockReason);
        Assert.Equal(1, nav.PlanCreateCount);
        Assert.False(d1.LocalMovementActive);

        Assert.True(nav.CompletePendingPlan(arbiter.MacroNavexController.ActivePlanId));
        var d2 = arbiter.Update(start, in micro, in macro, nowSec: 0.1f);
        Assert.True(d2.LocalMovementActive);
        Assert.Equal(wp, movement.DesiredDestination);
    }

    [Fact]
    public void MeleeApproachTuckStateEnforcesLatchTargetChangeManualAndHazardInvariants()
    {
        var state = default(MeleeApproachTuckState);
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded());
        var outer = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 0f, targetFacingRad: 0f, PositionalSide.Any, meleeReachYalms: 2.85f);
        var inner = outer with { MeleeReachYalms = 2.40f };

        // Out of outer ring latches tuck.
        Assert.True(state.Evaluate(true, false, 100UL, in outer, in inner, in domain, [], new Vector2(3.5f, 0f), 1f, 0.25f));
        Assert.True(state.IsLatched);
        Assert.Equal(100UL, state.TargetId);

        // Between inner and outer ring stays latched when clear.
        Assert.True(state.Evaluate(true, false, 100UL, in outer, in inner, in domain, [], new Vector2(2.65f, 0f), 1.1f, 0.25f));

        // Entering inner ring releases latch.
        Assert.False(state.Evaluate(true, false, 100UL, in outer, in inner, in domain, [], new Vector2(2.30f, 0f), 1.2f, 0.25f));
        Assert.False(state.IsLatched);

        // Re-latch then target change clears latch.
        Assert.True(state.Evaluate(true, false, 100UL, in outer, in inner, in domain, [], new Vector2(3.2f, 0f), 1.3f, 0.25f));
        Assert.False(state.Evaluate(true, false, 200UL, in outer, in inner, in domain, [], new Vector2(2.65f, 0f), 1.4f, 0.25f));
        Assert.Equal(200UL, state.TargetId);

        // Re-latch then manual override clears latch even outside range.
        Assert.True(state.Evaluate(true, false, 200UL, in outer, in inner, in domain, [], new Vector2(3.2f, 0f), 1.5f, 0.25f));
        Assert.False(state.Evaluate(true, true, 200UL, in outer, in inner, in domain, [], new Vector2(3.2f, 0f), 1.6f, 0.25f));
        Assert.False(state.IsLatched);

        // Active hazard blocking inward point releases latch.
        Assert.True(state.Evaluate(true, false, 200UL, in outer, in inner, in domain, [], new Vector2(3.2f, 0f), 1.7f, 0.25f));
        var hazard = HazardPrimitive.CreateCircle(origin: Vector2.Zero, radiusYalms: 2.35f, startSec: 0f, endSec: 5f, id: 1u);
        Assert.False(state.Evaluate(true, false, 200UL, in outer, in inner, in domain, [hazard], new Vector2(2.65f, 0f), 1.8f, 0.25f));
        Assert.False(state.IsLatched);
    }

    [Fact]
    public void ComputeEffectiveArrivalToleranceYalmsReturnsTightestExactAnchor()
    {
        var looseGoal = GoalSpec.CreatePointAnchor(Vector2.Zero, deadbandYalms: 0.50f);
        var hc = HardConstraintBuffer.Empty;
        Assert.Equal(0f, CombatObjectiveBuilder.ComputeEffectiveArrivalToleranceYalms(true, in looseGoal, in hc));

        var tightGoal = looseGoal with { DeadbandYalms = 0.14f, RequiresExactOccupancy = true };
        Assert.Equal(0.14f, CombatObjectiveBuilder.ComputeEffectiveArrivalToleranceYalms(true, in tightGoal, in hc), precision: 4);

        var tighterConstraint = looseGoal with { DeadbandYalms = 0.05f, RequiresExactOccupancy = true };
        hc.TryAddGoal(in tighterConstraint, HardConstraintPriority.Critical, id: 1u);
        Assert.Equal(0.08f, CombatObjectiveBuilder.ComputeEffectiveArrivalToleranceYalms(true, in tightGoal, in hc), precision: 4);
    }
}
