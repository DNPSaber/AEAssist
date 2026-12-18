using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>使用真实舞者职业表验证起舞锁与技能复唱独立推进。</summary>
public sealed class SimulatedDancerTimingTests
{
    [Theory]
    [InlineData(StandardStepId, 30_000)]
    [InlineData(TechnicalStepId, 120_000)]
    public void DanceStartAllowsFirstStepAfter1500Ms(uint dance, int recast)
    {
        var world = CreateWorld();
        var target = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        Assert.True(world.TryUseAction(dance, NativeActionKind.Action, target).Succeeded);
        Assert.Equal(1_500f, world.GetGCDDurationMs());
        Assert.Equal(1_500f, world.GetRemainingGCDMs());
        Assert.Equal((float)recast, world.GetCooldownMs(dance));
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.NotNull(gauge.Dancer);
        var step = gauge.Dancer.Value.NextStepActionId;

        world.Advance(1_499);
        Assert.False(world.IsReady(step));
        world.Advance(1);
        Assert.True(world.IsReady(step));
        Assert.True(world.TryUseAction(step, NativeActionKind.Action, target).Succeeded);
        Assert.Equal(1_000f, world.GetGCDDurationMs());
        Assert.Equal(recast - 1_500f, world.GetCooldownMs(dance));
    }

    [Theory]
    [InlineData(StandardStepId, DoubleStandardFinishId, 2, 3_500)]
    [InlineData(TechnicalStepId, QuadrupleTechnicalFinishId, 4, 5_500)]
    public void SkillSpeedDoesNotShortenDanceStepsOrFinish(uint dance, uint finish, int steps, int finishAt)
    {
        var world = CreateWorld(1_162);
        var target = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        Assert.True(world.TryUseAction(dance, NativeActionKind.Action, target).Succeeded);
        world.Advance(1_500);
        for (var index = 0; index < steps; index++)
        {
            Assert.True(world.TryReadGauge(out var gauge));
            Assert.NotNull(gauge.Dancer);
            Assert.True(world.TryUseAction(gauge.Dancer.Value.NextStepActionId, NativeActionKind.Action, target).Succeeded);
            world.Advance(1_000);
        }
        Assert.True(world.TryUseAction(finish, NativeActionKind.Action, target).Succeeded);
        Assert.Equal(finishAt, world.UseLog[^1].AtMs);
        Assert.Equal(1_500f, world.GetRemainingGCDMs());
    }

    [Theory]
    [InlineData(null, 2_500)]
    [InlineData(1_162u, 2_415)]
    public void FinishingMoveRetainsNormalGlobalCooldown(uint? skillSpeed, int expectedGcd)
    {
        var world = CreateWorld(skillSpeed);
        var playerId = world.Player.ObjectId;
        world.SetStatuses([new StatusSnapshot(playerId, FinishingMoveReadyStatus, playerId, 30_000, 1)]);

        Assert.True(world.TryUseAction(FinishingMoveId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(playerId)).Succeeded);
        Assert.Equal((float)expectedGcd, world.GetGCDDurationMs());
        Assert.Equal((float)expectedGcd, world.GetRemainingGCDMs());
        Assert.Equal(30_000f, world.GetCooldownMs(StandardStepId));
    }

    private static SimulatedCombatWorld CreateWorld(uint? skillSpeed = null)
    {
        var job = JobCatalog.For(JobId.Dancer)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Dancer, Level = 100, Role = JobRole.RangedDps });
        world.SetSkillSpeed(skillSpeed);
        world.DeclareRange(job.World.ActionsForLevel(100));
        world.SetGauge(job.World.CreateGaugeModel().GetPayload());
        return world;
    }
}
