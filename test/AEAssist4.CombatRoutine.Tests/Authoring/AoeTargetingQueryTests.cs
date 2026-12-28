using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 以独立布阵验证AoE收益、衰减、排除范围与稳定决胜，不调用游戏对象。
[Collection(RuntimePerfCollection.Name)]
public sealed class AoeTargetingQueryTests
{
    private static readonly ActionCatalogKey Key = new("test.aoe");

    [Fact]
    public void TargetCenteredCircleFindsTheMiddleEnemyAndCountsFalloff()
    {
        var enemies = new[] { Enemy(10, 0, 2), Enemy(11, 8, 10), Enemy(12, 12, 10), Enemy(13, 16, 10) };
        var frame = Frame(enemies);
        var targets = Targets(enemies, 10);
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        foreach (var target in targets.Candidates.Span)
        {
            var result = AoeTargetingQuery.Score(frame, targets, target, Key,
                new AoeCircle(target.Entity.PositionYalms!.Value, 5), new(660, 495));
            if (!AoeTargetingQuery.IsBetter(result, target, best, priority, targets.CurrentTargetObjectId)) continue;
            best = result;
            priority = target.PriorityScore;
        }
        Assert.Equal(12UL, best.ObjectId);
        Assert.Equal(3, best.HitCount);
        Assert.Equal(1_650, best.EstimatedPotency);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConeAndLineUseTheCandidateDirectionAndHitboxes(bool line)
    {
        var enemies = new[] { Enemy(10, -5, 0), Enemy(11, 0, 8), Enemy(12, 2.4f, 9) with { HitboxRadiusYalms = 0.5f } };
        var frame = Frame(enemies);
        var targets = Targets(enemies, 10);
        var candidate = targets.Candidates.Span[1];
        var result = line
            ? AoeTargetingQuery.Score(frame, targets, candidate, Key, new AoeRect(Vector3.Zero, 0, 25, 2), new(100, 100))
            : AoeTargetingQuery.Score(frame, targets, candidate, Key, new AoeCone(Vector3.Zero, 0, 12, MathF.PI / 4), new(100, 100));
        Assert.Equal(11UL, result.ObjectId);
        Assert.Equal(2, result.HitCount);
        Assert.Equal(200, result.EstimatedPotency);
    }

    [Fact]
    public void ExcludedCollateralAndAnUnlistedPrimaryCannotProduceAdvice()
    {
        var enemies = new[] { Enemy(11, 0, 5), Enemy(12, 0, 6) };
        var frame = Frame(enemies);
        var targets = Targets(enemies, 11);
        var shape = new AoeCircle(new(0, 0, 5), 5);
        Assert.False(AoeTargetingQuery.Score(frame, targets with { ExcludedEnemies = new[] { Enemy(13, 1, 5) } },
            targets.Candidates.Span[0], Key, shape, new(100, 100)).IsValid);
        Assert.False(AoeTargetingQuery.Score(frame, targets, new(Enemy(14, 0, 5), 0), Key, shape, new(100, 100)).IsValid);
        Assert.False(AoeTargetingQuery.Score(frame, targets, targets.Candidates.Span[0], Key,
            new AoeCircle(Vector3.Zero, 1), new(100, 100)).IsValid);
    }

    [Fact]
    public void DotGainUsesOwnedRemainingDurationInsteadOfCountingAFullRefresh()
    {
        var enemies = new[] { Enemy(11, 0, 5), Enemy(12, 0, 6) };
        var frame = Frame(enemies) with { Statuses = new StatusSnapshot[] { new(11, 1866, 1, 12_000, 1), new(12, 1866, 99, 15_000, 1) } };
        var targets = Targets(enemies, 11);
        var result = AoeTargetingQuery.Score(frame, targets, targets.Candidates.Span[0], Key,
            new AoeCircle(new(0, 0, 5), 5), new(50, 50, 1866, 15_000, 3_000, 50));
        Assert.Equal(400, result.EstimatedPotency); // 100 直伤 + 自己首个目标 50 续时 + 第二个目标 250。
    }

    [Fact]
    public void EqualGainKeepsCurrentThenUsesUserPriorityAndStableId()
    {
        var target = new AoeTargetCandidate(Enemy(11, 0, 5), 100);
        var choice = new AoeTargetingDecision(11, Key, 200, 2);
        var other = new AoeTargetingDecision(12, Key, 200, 2);
        Assert.False(AoeTargetingQuery.IsBetter(choice, target, other, 0, 12));
        Assert.True(AoeTargetingQuery.IsBetter(choice, target, other, 200, 11));
        Assert.True(AoeTargetingQuery.IsBetter(choice, target, other, 0, null));
        Assert.True(AoeTargetingQuery.IsBetter(choice, target, other, 100, null));
        Assert.False(AoeTargetingQuery.IsBetter(choice with { EstimatedPotency = double.NaN }, target, other, 0, null));
    }

    [Fact]
    public void RepeatedScoringDoesNotBoxTheFrameOrAllocateCollections()
    {
        var enemies = new[] { Enemy(11, 0, 5), Enemy(12, 0, 6) };
        var frame = Frame(enemies);
        var targets = Targets(enemies, 11);
        var shape = new AoeCircle(new(0, 0, 5), 5);
        var damage = new AoeTargetDamage(660, 495);
        for (var i = 0; i < 512; i++) _ = AoeTargetingQuery.Score(frame, targets, targets.Candidates.Span[0], Key, shape, damage);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_024; i++) _ = AoeTargetingQuery.Score(frame, targets, targets.Candidates.Span[0], Key, shape, damage);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static EntitySnapshot Enemy(ulong id, float x, float z) => EnemyTargetRankerTests.Enemy(id, 0) with { PositionYalms = new(x, 0, z) };
    private static CombatFrame Frame(EntitySnapshot[] enemies) => new() { Player = default(PlayerSnapshot) with { ObjectId = 1 }, Entities = enemies };
    private static AoeTargetingContext Targets(EntitySnapshot[] enemies, ulong current) => new(
        enemies.Select(e => new AoeTargetCandidate(e, 0)).ToArray(), enemies, default, current);
}
