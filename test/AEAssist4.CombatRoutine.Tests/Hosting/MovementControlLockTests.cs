using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

public sealed class MovementControlLockTests
{
    [Theory]
    [InlineData(ConditionFlag.BeingMoved)]
    [InlineData(ConditionFlag.Unconscious)]
    public void GameControlledPlayerIsRejectedBeforeReadingNativeStatuses(ConditionFlag flag)
    {
        var condition = DispatchProxyStub.Create<ICondition>((_, args) => (ConditionFlag)args![0]! == flag);
        var player = DispatchProxyStub.Create<IPlayerCharacter>((method, _) => throw new InvalidOperationException(method.Name));

        Assert.True(new MovementControlLock(null, condition).IsLocked(player));
    }

    [Fact]
    public void MissingLiveStateCannotAuthorizeMovement()
    {
        var condition = DispatchProxyStub.Create<ICondition>((_, _) => false);
        var player = DispatchProxyStub.Create<IPlayerCharacter>((method, _) => method.Name switch
        {
            "get_IsDead" => false,
            "get_Address" => nint.Zero,
            _ => throw new InvalidOperationException(method.Name)
        });
        var control = new MovementControlLock(null, condition);
        Assert.True(control.IsLocked(null));
        Assert.True(control.IsLocked(player));
        Assert.True(new MovementControlLock(null, null).IsLocked(player));
    }

    [Fact]
    public void RestraintOutlastsManualHysteresisAndCancelsForcedDodges()
    {
        var world = new SimulatedCombatWorld();
        var body = new Vector3(253f, 106.447f, -73f);
        world.SetPlayer(world.Player with { PositionYalms = body });
        var movement = new MockMemApiMovement(world);
        var arbiter = new MovementArbiter(movement, new MockMemApiNavigation(world));
        var dodge = new MicroMovementRequest(true, true, new Vector3(257.25f, body.Y, -70.25f),
            IsTurretMode: true, AllowEmergencyBreak: true);

        Assert.True(arbiter.Update(body, dodge, default, 57.77f).LocalMovementActive);
        movement.SimulatedUserManualOverride = true;
        movement.SimulatedMovementLock = true;
        Assert.Equal(MovementOwner.UserManualOverride, arbiter.Update(body, dodge, default, 58.147f).Owner);
        movement.SimulatedUserManualOverride = false;
        for (var ms = 58_162; ms < 59_577; ms += 15)
        {
            var decision = arbiter.Update(body, dodge, default, ms / 1000f);
            Assert.False(decision.LocalMovementActive);
            Assert.False(movement.IsOverrideActive);
            movement.Step(15);
        }
        Assert.Equal(body, world.Player.PositionYalms);
        Assert.Equal(MovementLockReason.GameControl, arbiter.LastLockReason);
        Assert.Null(movement.DesiredDestination);
        Assert.Null(movement.DesiredDirection);

        movement.SimulatedMovementLock = false;
        var unlocked = arbiter.Update(body, MicroMovementRequest.None, default, 59.577f);
        Assert.Equal(MovementOwner.None, unlocked.Owner);
        movement.Step(1000);
        Assert.Equal(body, world.Player.PositionYalms);
        var fresh = dodge with { TargetPoint3D = body - Vector3.UnitX };
        Assert.True(arbiter.Update(body, fresh, default, 60.577f).LocalMovementActive);
        Assert.Equal(fresh.TargetPoint3D, movement.DesiredDestination);
    }

    [Fact]
    public void GameControlStopsExistingMovementAndPreemptsAllAutomatedSources()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero, FacingRadians = 0f });
        var movement = new MockMemApiMovement(world);
        var nav = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, nav);
        var target = new Vector3(20f, 0f, 0f);
        var macro = new MacroMovementRequest(true, target, DirectMoveDirection3D: Vector3.UnitX, TravelMode: MacroTravelMode.DirectWalkExplicit);
        Assert.True(arbiter.Update(Vector3.Zero, default, macro, 1f).LocalMovementActive);
        movement.Step(100);
        var start = world.Player.PositionYalms;
        var facingAtLock = world.Player.FacingRadians;
        Assert.True(start.X > 0f);
        movement.SimulatedMovementLock = true;
        var position = new CombatPositioningRequest(true, target, 1f, false, false, "approach");
        var fallback = new MicroMovementRequest(true, true, start, Vector3.UnitZ, LockedFacingRad: 1f);
        var jump = macro with { ShouldJump = true };
        var facing = new ExternalFacingRequest(true, 2f);

        Assert.False(arbiter.Update(start, default, jump, 1.1f).LocalMovementActive);
        Assert.False(arbiter.Update(start, default, position, default, 1.2f).LocalMovementActive);
        Assert.False(arbiter.Update(start, fallback, default, 1.3f).LocalMovementActive);
        Assert.False(arbiter.Update(start, default, default, default, 1.4f, externalFacing: facing).FacingApplied);
        Assert.False(arbiter.Update(start, default, new MacroMovementRequest(true, target), 1.5f).LocalMovementActive);
        movement.Step(500);
        Assert.Equal(MovementMacroBlockKind.ExternalPreemption, arbiter.MacroBlockKind);
        Assert.Equal(0, nav.PlanCreateCount);
        Assert.Equal(0, movement.JumpCount);
        Assert.False(movement.IsOverrideActive);
        Assert.Equal(start, world.Player.PositionYalms);
        Assert.Equal(facingAtLock, world.Player.FacingRadians);
    }
}
