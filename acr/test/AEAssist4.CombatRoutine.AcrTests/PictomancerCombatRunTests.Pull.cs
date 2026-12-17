using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证脱战准备与首发攻击的提交边界。</summary>
public sealed partial class PictomancerCombatRunTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void OnlyPaintsAllThreeCanvasesOutOfCombatByDefault(int enemyCount)
    {
        var attempts = Run(100, enemyCount, duration: 10_000, startsOutOfCombat: true);
        Assert.Equal(new uint[] { 34664, 34668, 34669 }, attempts.Select(x => x.ActualId));
        Assert.All(attempts, x => Assert.Equal(1ul, x.TargetObjectId));
    }

    [Fact]
    public void SelectedEnemyAlreadyInCombatStartsTheRotationWithoutAManualAttack()
    {
        var attempts = Run(100, enemyCount: 1, duration: 18_000, startsOutOfCombat: true, prepare: world =>
        {
            var entities = world.Entities.ToArray();
            entities[1] = entities[1] with { Snapshot = entities[1].Snapshot with { InCombat = true } };
            world.SetEntities(entities);
        });

        var firstAttack = attempts.First(x => x.TargetObjectId == Dummy);
        Assert.Equal(34650u, firstAttack.ActualId);
        Assert.Equal(Dummy, firstAttack.TargetObjectId);
        Assert.InRange(firstAttack.SubmittedAtMs, 0, 600);
        Assert.Contains(attempts, x => x.ActionKind == ActionKind.Gcd && x.TargetObjectId == Dummy
            && x.SubmittedAtMs > firstAttack.SubmittedAtMs);
    }

    [Fact]
    public void ProactiveAttackPullsTheSelectedEnemyAfterPaintingAllThreeCanvases()
    {
        var attempts = Run(100, enemyCount: 1, duration: 18_000, startsOutOfCombat: true,
            enableProactiveAttack: true);

        Assert.Equal(new uint[] { 34664, 34668, 34669, 34650 }, attempts.Take(4).Select(x => x.ActualId));
        Assert.All(attempts.Take(3), x => Assert.Equal(1ul, x.TargetObjectId));
        Assert.Equal(Dummy, attempts[3].TargetObjectId);
        Assert.InRange(attempts[3].SubmittedAtMs, 0, 5_000);
    }

    [Fact]
    public void ContinuesPaintingButDoesNotPullATargetOutOfRange()
    {
        var attempts = Run(100, enemyCount: 1, duration: 10_000, startsOutOfCombat: true,
            enableProactiveAttack: true, prepare: world =>
            {
                var entities = world.Entities.ToArray();
                entities[1] = entities[1] with { Snapshot = entities[1].Snapshot with { PositionYalms = new Vector3(40, 0, 0) } };
                world.SetEntities(entities);
            });
        Assert.Equal(new uint[] { 34664, 34668, 34669 }, attempts.Select(x => x.ActualId));
    }

    [Fact]
    public void OutOfCombatDoesNotPaintWhenDutyCompleteOrDisabled()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyGauge = new PictomancerGauge(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None);

        var completeFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: false, targetInCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, dutyState: DutyState.Complete);
        frozen.Update?.Invoke(completeFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision,
            frozen.ResolverHandlers["Pull:pictomancer-pull"](completeFrame, new ResolverContext(1, default)).Outcome);

        var activeFrame = BuildResolverFrame(frozen.ActionCatalog, emptyGauge, inCombat: false, targetInCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, dutyState: DutyState.InProgress);
        frozen.Update?.Invoke(activeFrame, lifecycleCtx);
        var disabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>
        {
            ["auto-paint"] = SettingValue.FromBool(false)
        });
        Assert.Equal(ResolverOutcome.NoDecision,
            frozen.ResolverHandlers["Pull:pictomancer-pull"](activeFrame, disabledCtx).Outcome);

        var defaultPull = frozen.ResolverHandlers["Pull:pictomancer-pull"](activeFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, defaultPull.Outcome);
        Assert.Equal("pom-motif", defaultPull.Intent.ActionKey.Value);
    }

    [Fact]
    public void PrecombatMultiTargetEngagesWithAoeSpell()
    {
        var attempts = Run(100, enemyCount: 3, duration: 2_500, startsOutOfCombat: true, prepare: world =>
        {
            var entities = world.Entities.ToArray();
            for (var i = 1; i < entities.Length; i++)
                entities[i] = entities[i] with { Snapshot = entities[i].Snapshot with { InCombat = true } };
            world.SetEntities(entities);
        });

        var firstAttack = attempts.First(x => x.TargetObjectId == Dummy);
        Assert.Equal(34656u, firstAttack.ActualId);
    }

    [Fact]
    public void OutOfCombatPaintsAllThreeCanvasesWhileMoving()
    {
        var attempts = Run(100, enemyCount: 0, duration: 10_000, startsOutOfCombat: true,
            prepare: world => world.SetPlayer(world.Player with { IsMoving = true }));

        Assert.Equal(new uint[] { 34664, 34668, 34669 }, attempts.Select(x => x.ActualId));
        Assert.All(attempts, x => Assert.Equal(1ul, x.TargetObjectId));
    }

    [Fact]
    public void OutOfCombatMovingAndHoldCastsStillPaintsWhileInCombatDowntimeMovingStillHolds()
    {
        var frozen = LoadFrozenRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyGauge = new PictomancerGauge(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None);
        var resolverCtx = new ResolverContext(1, default);

        // 脱战移动且处于 HoldCasts 时，战前补画仍应放行。
        var movingPrecombatFrame = BuildResolverFrame(
            frozen.ActionCatalog, emptyGauge, inCombat: false, targetInCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, moving: true) with { HoldCasts = true };
        frozen.Update?.Invoke(movingPrecombatFrame, lifecycleCtx);
        var pullDecision = frozen.ResolverHandlers["Pull:pictomancer-pull"](movingPrecombatFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, pullDecision.Outcome);
        Assert.Equal("pom-motif", pullDecision.Intent.ActionKey.Value);

        // 进战后停机无目标且移动（无即刻咏唱）时，3.0s 读条作画仍须受移动保护拦截。
        var inCombatDowntimeMovingFrame = BuildResolverFrame(
            frozen.ActionCatalog, emptyGauge, inCombat: true, targetInCombat: false,
            canSubmitGcd: true, canSubmitOgcd: false, moving: true, entities: []);
        frozen.Update?.Invoke(inCombatDowntimeMovingFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision,
            frozen.ResolverHandlers["Gcd:pictomancer-gcd"](inCombatDowntimeMovingFrame, resolverCtx).Outcome);
    }
}
