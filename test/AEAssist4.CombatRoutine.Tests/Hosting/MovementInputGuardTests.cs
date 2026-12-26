using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>Native walk permissions and player input take precedence over automated movement.</summary>
public sealed class MovementInputGuardTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BothChecksMustAllowTheCurrentController(bool first, bool second)
    {
        var calls = new List<nint>();
        var allowed = MemApiMovement.CanOverrideWalkInput(
            27, 19,
            controller => { calls.Add(controller); return first; },
            controller => { calls.Add(controller); return second; },
            0, 0, 0, out var manual);

        Assert.Equal(first && second, allowed);
        Assert.False(manual);
        Assert.Equal(first ? new nint[] { 27, 27 } : new nint[] { 27 }, calls);
    }

    [Fact]
    public void MissingControllerPlayerOrCheckRejectsTheRequestBeforeCallingNativeCode()
    {
        static bool Unexpected(nint _) => throw new InvalidOperationException();

        Assert.False(MemApiMovement.CanOverrideWalkInput(0, 1, Unexpected, Unexpected, 0, 0, 0, out _));
        Assert.False(MemApiMovement.CanOverrideWalkInput(1, 0, Unexpected, Unexpected, 0, 0, 0, out _));
        Assert.False(MemApiMovement.CanOverrideWalkInput(1, 2, null, Unexpected, 0, 0, 0, out _));
        Assert.False(MemApiMovement.CanOverrideWalkInput(1, 2, Unexpected, null, 0, 0, 0, out _));
    }

    [Theory]
    [InlineData(1f, 0f, 0f, true)]
    [InlineData(0f, -1f, 0f, true)]
    [InlineData(0f, 0f, 0.6f, true)]
    [InlineData(0.15f, 0.15f, 0f, true)]
    [InlineData(float.NaN, 0f, 0f, false)]
    [InlineData(0f, float.PositiveInfinity, 0f, false)]
    [InlineData(0f, 0f, float.NegativeInfinity, false)]
    public void NeitherManualNorInvalidInputCanBeOverwritten(float left, float forward, float turn, bool manualExpected)
    {
        Assert.False(MemApiMovement.CanOverrideWalkInput(
            1, 2, static _ => true, static _ => true, left, forward, turn, out var manual));
        Assert.Equal(manualExpected, manual);
    }

    [Fact]
    public void APreviouslyAllowedControllerMustBeCheckedAgainAfterControlChanges()
    {
        var inputEnabled = true;
        bool CanWalk() => MemApiMovement.CanOverrideWalkInput(
            1, 2, static _ => true, _ => inputEnabled, 0.04f, 0.02f, 0, out _);

        Assert.True(CanWalk());
        inputEnabled = false;
        Assert.False(CanWalk());
        inputEnabled = true;
        Assert.True(CanWalk());
    }
}
