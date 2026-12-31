using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

public sealed class RecommendedGearUpgradeTests
{
    private static GearPiece[] Set()
    {
        var gear = new GearPiece[14];
        gear[0] = new(101, 600);
        gear[2] = new(102, 590, true);
        gear[11] = new(111, 600);
        gear[12] = new(112, 590);
        gear[13] = new(113, 1);
        return gear;
    }

    [Fact]
    public void OnlyStrictlyBetterRecommendationsAreAccepted()
    {
        var current = Set();
        var next = Set();
        Assert.False(RecommendedGearUpgrade.IsUpgrade(current, next));
        next[0] = new(120, 600);
        Assert.False(RecommendedGearUpgrade.IsUpgrade(current, next));
        next[0] = new(120, 610);
        Assert.True(RecommendedGearUpgrade.IsUpgrade(current, next));
        next[2] = new(125, 589);
        Assert.False(RecommendedGearUpgrade.IsUpgrade(current, next));
        next[2] = new(102, 590);
        Assert.False(RecommendedGearUpgrade.IsUpgrade(current, next));
        next[2] = default;
        Assert.False(RecommendedGearUpgrade.IsUpgrade(current, next));
    }

    [Fact]
    public void RingsMayTradePlacesButMustStillImproveAndBeConfirmed()
    {
        var current = Set();
        var next = Set();
        (next[11], next[12]) = (next[12], next[11]);
        Assert.False(RecommendedGearUpgrade.IsUpgrade(current, next));
        Assert.True(RecommendedGearUpgrade.Matches(current, next));
        next[11] = new(127, 595);
        Assert.True(RecommendedGearUpgrade.IsUpgrade(current, next));
        Assert.False(RecommendedGearUpgrade.Matches(next, current));
        current[12] = next[11];
        Assert.True(RecommendedGearUpgrade.Matches(next, current));
    }

    [Fact]
    public void NeverAcceptJobCrystalChangesOrIncompleteData()
    {
        var current = Set();
        var next = Set();
        next[3] = new(130, 600);
        Assert.True(RecommendedGearUpgrade.IsUpgrade(current, next));
        next[13] = default;
        Assert.False(RecommendedGearUpgrade.IsUpgrade(current, next));
        Assert.False(RecommendedGearUpgrade.IsUpgrade(current, next.AsSpan(0, 12)));
        Assert.False(RecommendedGearUpgrade.Matches(next, current));
    }
}
