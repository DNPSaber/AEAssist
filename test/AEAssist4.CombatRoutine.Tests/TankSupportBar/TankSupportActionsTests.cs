using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.TankSupportBar;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证四坦的基础动作以及骑士专属的保护模式。</summary>
public sealed class TankSupportActionsTests
{
    [Theory]
    [InlineData(JobId.Paladin, 7382u)]
    [InlineData(JobId.Warrior, 16464u)]
    [InlineData(JobId.DarkKnight, 7393u)]
    [InlineData(JobId.Gunbreaker, 16161u)]
    public void ResolvesBothModes(JobId job, uint primary)
    {
        Assert.True(TankSupportActions.IsTank(job));
        Assert.Equal(primary, TankSupportActions.DefaultBaseActionId(job));
        Assert.True(TankSupportActions.TryResolve(job, TankSupportMode.Primary, out var normal));
        Assert.Equal(new TankSupportActionSelection(job, primary, TankSupportMode.Primary, job == JobId.Paladin), normal);
        Assert.True(TankSupportActions.TryResolve(job, TankSupportMode.Cover, out var cover));
        Assert.Equal(job == JobId.Paladin
            ? new TankSupportActionSelection(job, 27, TankSupportMode.Cover, true)
            : normal, cover);
    }

    [Fact]
    public void UnknownJobHasNoSelection()
    {
        Assert.False(TankSupportActions.IsTank(default));
        Assert.Equal(0u, TankSupportActions.DefaultBaseActionId(default));
        Assert.False(TankSupportActions.TryResolve(default, TankSupportMode.Cover, out _));
        Assert.False(TankSupportActions.TryResolve(default, TankSupportMode.Primary, out _));
    }
}
