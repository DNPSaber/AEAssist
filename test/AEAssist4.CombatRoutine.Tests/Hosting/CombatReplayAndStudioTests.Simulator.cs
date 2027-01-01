using AEAssist4.CombatReplay;
using AEAssist4.Simulator;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>Exercises the Windows simulator preview.</summary>
public sealed partial class CombatReplayAndStudioTests
{
    [Fact]
    public void PreviewShowsEnemyCastsWithoutOverlappingFriendlyNpcCasts()
    {
        var tape = ReplayInputLoader.LoadFromFflogsJson(TwoPhaseCache);
        var player = new ReplayPreviewPlayer(tape);
        Assert.Equal(708u, Assert.Single(player.ActiveCasts(12000L)).Event.ActionId);
    }

    [Fact]
    public void PreviewSeeksBackwardsAndRespectsPlaybackRateCastExpiryAndEnd()
    {
        var tape = ReplayInputLoader.LoadFromCombatLogJsonl(ReviewSource);
        var player = new ReplayPreviewPlayer(tape) { Speed = 2 };
        player.Play();
        player.Tick(1.0);
        Assert.Equal(2000L, player.ElapsedMs);
        var hazard = Assert.Single(player.ActiveCasts(player.ElapsedMs));
        Assert.Equal(8f, hazard.Event.CastGeometry?.Param1);
        Assert.Empty(player.ActiveCasts(5500L));
        var initial = player.AppliedEvents;
        player.Seek(6500);
        Assert.False(player.Playing);
        Assert.True(player.AppliedEvents > initial);
        player.Tick(1.5);
        Assert.Equal(6500L, player.ElapsedMs);
        player.Seek(2000);
        Assert.Equal(initial, player.AppliedEvents);
        Assert.Equal(2000L, player.World.MonotonicTimeMs);
        player.Speed = .25;
        player.Play();
        player.Tick(1.0);
        Assert.Equal(2250L, player.ElapsedMs);
        player.Tick(120);
        Assert.Equal(tape.DurationMs, player.ElapsedMs);
        Assert.False(player.Playing);
        player.Play();
        Assert.Equal(0L, player.ElapsedMs);
    }
}
