using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>宏观直行脱离模式（BypassNavmesh / MacroDirect）与抢占优先级仲裁测试。</summary>
public sealed class MovementDirectMacroTests
{
    private sealed class RecordingMovement(MockMemApiMovement inner) : IMemApiMovement
    {
        public MockMemApiMovement Inner { get; } = inner;
        public int MoveTowardsCallCount { get; private set; }
        public Vector3? LastMoveTowardsDestination { get; private set; }
        public int MoveInDirectionCallCount { get; private set; }
        public Vector3? LastMoveInDirectionVector { get; private set; }
        public int JumpCallCount { get; private set; }
        public int SetPositionCallCount { get; private set; }
        public Vector3? LastSetPosition { get; private set; }

        public bool IsOverrideActive => Inner.IsOverrideActive;
        public Vector3? DesiredDirection => Inner.DesiredDirection;
        public Vector3? DesiredDestination => Inner.DesiredDestination;

        public void MoveInDirection(Vector3 worldDirection)
        {
            MoveInDirectionCallCount++;
            LastMoveInDirectionVector = worldDirection;
            Inner.MoveInDirection(worldDirection);
        }

        public void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f)
        {
            MoveTowardsCallCount++;
            LastMoveTowardsDestination = worldDestination;
            Inner.MoveTowards(worldDestination, arrivalToleranceYalms);
        }

        public void SetFacing(float radians) => Inner.SetFacing(radians);
        public void Stop() => Inner.Stop();

        public bool TryJump()
        {
            JumpCallCount++;
            return Inner.TryJump();
        }

        public float? GetMovementSpeed() => Inner.GetMovementSpeed();
        public bool IsManualMovementActive() => Inner.IsManualMovementActive();
        public bool IsMovementLocked() => Inner.IsMovementLocked();

        public bool TrySetPosition(Vector3 worldPosition)
        {
            SetPositionCallCount++;
            LastSetPosition = worldPosition;
            return Inner.TrySetPosition(worldPosition);
        }
    }

    [Fact]
    public void BypassNavmeshWithDestinationNeverCallsPlanCreateAndReportsMacroDirect()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var mockMovement = new MockMemApiMovement(world);
        var movement = new RecordingMovement(mockMovement);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        var destination = new Vector3(12f, 0f, 0f);
        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: destination,
            StopDistanceYalms: 0.5f,
            TravelMode: MacroTravelMode.DirectWalkExplicit);

        var decision = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1.0f);

        Assert.Equal(MovementOwner.MacroNavex, decision.Owner);
        Assert.True(decision.LocalMovementActive);
        Assert.Equal(MovementLockReason.MacroDirect, arbiter.LastLockReason);
        Assert.Equal(0, navigation.PlanCreateCount);
        Assert.Equal(1, movement.MoveTowardsCallCount);
        Assert.Equal(destination, movement.LastMoveTowardsDestination);
        Assert.Equal(0, movement.MoveInDirectionCallCount);
        Assert.False(MovementService.IsMacroMovementBlockedBy(arbiter, null));
    }

    [Fact]
    public void BypassNavmeshWithDirectDirectionCallsMoveInDirectionAndJump()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var mockMovement = new MockMemApiMovement(world);
        var movement = new RecordingMovement(mockMovement);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        var direction = new Vector3(1f, 0f, 0.5f);
        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(20f, 0f, 0f),
            StopDistanceYalms: 0.5f,
            ShouldJump: true,
            DirectMoveDirection3D: direction,
            TravelMode: MacroTravelMode.DirectWalkExplicit);

        var decision = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1.0f);

        Assert.Equal(MovementOwner.MacroNavex, decision.Owner);
        Assert.True(decision.LocalMovementActive);
        Assert.Equal(MovementLockReason.MacroDirect, arbiter.LastLockReason);
        Assert.Equal(0, navigation.PlanCreateCount);
        Assert.Equal(1, movement.MoveInDirectionCallCount);
        Assert.Equal(direction, movement.LastMoveInDirectionVector);
        Assert.Equal(0, movement.MoveTowardsCallCount);
        Assert.Equal(1, movement.JumpCallCount);
        Assert.Equal(1, mockMovement.JumpCount);
    }

    [Fact]
    public void ManualOverrideMicroSolverAndCastHoldPreemptMacroDirect()
    {
        var macroDirect = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(15f, 0f, 0f),
            StopDistanceYalms: 0.5f,
            DirectMoveDirection3D: Vector3.UnitX,
            TravelMode: MacroTravelMode.DirectWalkExplicit);

        // 1. UserManualOverride strictly preempts MacroDirect without issuing MoveTowards or MoveInDirection.
        var manualWorld = new SimulatedCombatWorld();
        manualWorld.SetPlayer(manualWorld.Player with { PositionYalms = Vector3.Zero });
        var manualMock = new MockMemApiMovement(manualWorld) { SimulatedUserManualOverride = true };
        var manualMovement = new RecordingMovement(manualMock);
        var manualArbiter = new MovementArbiter(manualMovement, new MockMemApiNavigation(manualWorld));

        var manualDecision = manualArbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macroDirect, nowSec: 1.0f);
        Assert.Equal(MovementOwner.UserManualOverride, manualDecision.Owner);
        Assert.Equal(MovementLockReason.ManualOverride, manualArbiter.LastLockReason);
        Assert.Equal(0, manualMovement.MoveTowardsCallCount);
        Assert.Equal(0, manualMovement.MoveInDirectionCallCount);
        Assert.True(MovementService.IsMacroMovementBlockedBy(manualArbiter, null));

        // 2. MicroSolver strictly preempts MacroDirect without issuing MacroDirect movement.
        var microWorld = new SimulatedCombatWorld();
        microWorld.SetPlayer(microWorld.Player with { PositionYalms = Vector3.Zero });
        var microMovement = new RecordingMovement(new MockMemApiMovement(microWorld));
        var microArbiter = new MovementArbiter(microMovement, new MockMemApiNavigation(microWorld));
        var microFacing = new MicroMovementRequest(
            IsActive: false,
            HasActiveHazard: true,
            TargetPoint3D: Vector3.Zero,
            LockedFacingRad: 1.0f);

        var microDecision = microArbiter.Update(Vector3.Zero, in microFacing, in macroDirect, nowSec: 1.0f);
        Assert.Equal(MovementOwner.MicroSolver, microDecision.Owner);
        Assert.Equal(MovementLockReason.MicroFacing, microArbiter.LastLockReason);
        Assert.Equal(0, microMovement.MoveTowardsCallCount);
        Assert.Equal(0, microMovement.MoveInDirectionCallCount);
        Assert.True(MovementService.IsMacroMovementBlockedBy(microArbiter, null));

        // 3. Casting outside slidecast strictly preempts MacroDirect without issuing MoveTowards or MoveInDirection.
        var castWorld = new SimulatedCombatWorld();
        castWorld.SetPlayer(castWorld.Player with { PositionYalms = Vector3.Zero });
        var castMovement = new RecordingMovement(new MockMemApiMovement(castWorld));
        var castArbiter = new MovementArbiter(castMovement, new MockMemApiNavigation(castWorld));

        var castDecision = castArbiter.Update(
            Vector3.Zero,
            MicroMovementRequest.None,
            in macroDirect,
            nowSec: 1.0f,
            isCastingOutsideSlidecast: true);
        Assert.Equal(MovementOwner.MacroNavex, castDecision.Owner);
        Assert.False(castDecision.LocalMovementActive);
        Assert.Equal(MovementLockReason.MacroCastHold, castArbiter.LastLockReason);
        Assert.Equal(0, castMovement.MoveTowardsCallCount);
        Assert.Equal(0, castMovement.MoveInDirectionCallCount);
        Assert.True(MovementService.IsMacroMovementBlockedBy(castArbiter, null));
    }
}
