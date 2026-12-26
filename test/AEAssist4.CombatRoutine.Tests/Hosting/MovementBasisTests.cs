using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin.Services;
using Xunit;
using Basis = AEAssist4.Framework.MemApi.MemApiMovement.MovementBasis;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

public sealed class MovementBasisTests
{
    [Fact]
    public void MoveModeIsReadFromActiveProfileAndUnknownValuesDoNotReusePreviousMode()
    {
        var config = new MockGameConfig { MoveMode = 0 };
        Assert.Equal(Basis.Character, MemApiMovement.ReadMovementBasis(config.Service));
        config.MoveMode = 1;
        Assert.Equal(Basis.Camera, MemApiMovement.ReadMovementBasis(config.Service));
        config.MoveMode = null;
        Assert.Equal(Basis.Unavailable, MemApiMovement.ReadMovementBasis(config.Service));
        config.MoveMode = 2;
        Assert.Equal(Basis.Unavailable, MemApiMovement.ReadMovementBasis(config.Service));
        config.MoveMode = 0;
        Assert.Equal(Basis.Character, MemApiMovement.ReadMovementBasis(config.Service));
    }

    [Fact]
    public void MissingProfileNeverActivatesMovement()
    {
        var hookAttempts = 0;
        var interop = DispatchProxyStub.Create<IGameInteropProvider>((_, _) =>
        {
            hookAttempts++;
            throw new NotSupportedException();
        });
        var objects = DispatchProxyStub.Create<IObjectTable>((_, _) => null);
        using var movement = new MemApiMovement(interop, objects, new MockGameConfig().Service);

        movement.MoveInDirection(Vector3.UnitX);
        Assert.False(movement.IsOverrideActive);
        Assert.Null(movement.DesiredDirection);

        movement.MoveTowards(Vector3.UnitZ);
        Assert.False(movement.IsOverrideActive);
        Assert.Null(movement.DesiredDestination);
        Assert.Equal(0, hookAttempts);
    }

    [Fact]
    public void CharacterAndCameraFacingOppositeDirectionsRequireOppositeInput()
    {
        // 相机面北，角色面南，世界目标在东南。标准与传统的前进和侧移轴均相反。
        var direction = new Vector3(3f, 17f, 4f);
        var view = Matrix4x4.Identity;
        Assert.True(MemApiMovement.TryProjectWorldDirectionToCharacter(0f, direction, out var left, out var forward));
        Assert.Equal(0.6f, left, 5);
        Assert.Equal(0.8f, forward, 5);
        Assert.True(MemApiMovement.TryProjectWorldDirectionToCamera(in view, direction, out left, out forward));
        Assert.Equal(-0.6f, left, 5);
        Assert.Equal(-0.8f, forward, 5);
    }

    [Fact]
    public void StandardMovementPreservesWorldBearingAcrossFacingChanges()
    {
        // T1045 的贴墙地火，世界方向近似正西。施法转向后仍须走向同一安全点。
        var desired = new Vector3(-0.9938f, 0f, -0.1113f);
        var expected = Vector3.Normalize(desired);
        for (var step = -36; step <= 36; step++)
        {
            var rotation = step * MathF.PI / 18f;
            Assert.True(MemApiMovement.TryProjectWorldDirectionToCharacter(
                rotation, desired, out var left, out var forward));
            var actual = Vector3.TransformNormal(new Vector3(left, 0, forward), Matrix4x4.CreateRotationY(rotation));
            Assert.InRange(Vector3.Distance(expected, actual), 0f, 0.00001f);
        }
    }

    [Theory]
    [InlineData(float.NaN, 1f, 0f)]
    [InlineData(float.PositiveInfinity, 0f, -1f)]
    [InlineData(0f, 0f, 0f)]
    [InlineData(0f, float.NaN, 1f)]
    [InlineData(0f, 1f, float.NegativeInfinity)]
    public void StandardMovementRejectsInvalidBasisOrDirection(float rotation, float x, float z)
    {
        Assert.False(MemApiMovement.TryProjectWorldDirectionToCharacter(
            rotation, new Vector3(x, 0f, z), out var left, out var forward));
        Assert.Equal(0f, left);
        Assert.Equal(0f, forward);
    }
}
