using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>绘灵法师等级同步场景（82–99 级没有天星棱光）的星空起手：白拿的减色混合不能被加速读条挡到团辅后半段。</summary>
public sealed partial class PictomancerCombatRunTests
{
    [Fact]
    public void Level90StarryInsertsFreeSubtractivePaletteBeforeAnyBasicFiller()
    {
        var attempts = Run(90, enemyCount: 1, duration: 26_000, countdownMs: 15_000);
        var starry = Assert.Single(attempts, a => a.ActualId == 34675);
        var palette = Assert.Single(attempts, a => a.ActualId == 34683);
        Assert.InRange(palette.SubmittedAtMs - starry.SubmittedAtMs, 0, 1_500);

        var firstGcd = attempts.First(a => a.ActionKind == ActionKind.Gcd && a.SubmittedAtMs > starry.SubmittedAtMs);
        Assert.True(firstGcd.ActualId is 34653 or 34654 or 34655, $"first GCD after Starry was {firstGcd.ActualId}");
        Assert.Contains(attempts, a => a.ActualId == 34663 && a.SubmittedAtMs < starry.SubmittedAtMs + 20_000);
    }

    [Fact]
    public void Level90StarryWithoutCountdownWaitsForIdlePaletteInsteadOfBurningAllFiveStacksOnBasicFiller()
    {
        var attempts = Run(90, enemyCount: 1, duration: 26_000);
        var starry = Assert.Single(attempts, a => a.ActualId == 34675);
        var palette = Assert.Single(attempts, a => a.ActualId == 34683);
        Assert.InRange(palette.SubmittedAtMs - starry.SubmittedAtMs, 0, 2_500);

        var starryGcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd
            && a.SubmittedAtMs >= starry.SubmittedAtMs && a.SubmittedAtMs < starry.SubmittedAtMs + 20_000).ToArray();
        Assert.True(starryGcds[0].ActualId is 34653 or 34654 or 34655, $"first GCD after Starry was {starryGcds[0].ActualId}");
        Assert.Contains(attempts, a => a.ActualId == 34663 && a.SubmittedAtMs < starry.SubmittedAtMs + 20_000);
    }

    [Fact]
    public void Level90StarrySpendsGaugePaletteForSecondSubtractiveBeforeStacksRunOut()
    {
        var attempts = Run(90, enemyCount: 1, duration: 30_000, countdownMs: 15_000,
            prepare: world => world.SetGauge(new(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new(100, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None)
            }));
        var starry = Assert.Single(attempts, a => a.ActualId == 34675);
        var palettes = attempts.Where(a => a.ActualId == 34683).ToArray();
        Assert.True(palettes.Length >= 2, $"expected a second palette, got {palettes.Length}");
        Assert.InRange(palettes[1].SubmittedAtMs - starry.SubmittedAtMs, 0, 20_000);
    }

    [Fact]
    public void Level95StarryUsesPreparedHammerStampToWeaveSubtractivePalette()
    {
        var attempts = Run(95, enemyCount: 1, duration: 36_000, countdownMs: 15_000);
        var starry = Assert.Single(attempts, a => a.ActualId == 34675);
        var palette = Assert.Single(attempts, a => a.ActualId == 34683);
        Assert.InRange(palette.SubmittedAtMs - starry.SubmittedAtMs, 0, 2_000);

        var firstGcd = attempts.First(a => a.ActionKind == ActionKind.Gcd && a.SubmittedAtMs > starry.SubmittedAtMs);
        Assert.Equal(34678u, firstGcd.ActualId);
        Assert.Contains(attempts, a => a.ActualId == 34663 && a.SubmittedAtMs < starry.SubmittedAtMs + 20_000);
    }
}
