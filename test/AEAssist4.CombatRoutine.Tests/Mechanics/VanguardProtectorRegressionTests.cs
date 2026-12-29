using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>先锋营二王实战回归，覆盖跨电网位移、反向双炮与本地炸弹静止窗。</summary>
public sealed class VanguardProtectorRegressionTests
{
    private static EncounterScriptLoadResult LoadProtector(out EncounterModule module)
    {
        var path = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official", "duties", "d04vanguard", "scripts", "D04vanguardEncounterScript.cs");
        var cache = Path.Combine(AppContext.BaseDirectory, "script-cache", nameof(VanguardProtectorRegressionTests));
        var loaded = new EncounterScriptCompiler().CompileFromFile(path, cache);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
        var boss = new EncounterActor { EntityId = 1, DataId = 0x4237, IsHostile = true };
        var world = new EncounterWorldView { TerritoryId = 1198, Actors = new[] { boss } };
        module = Assert.IsAssignableFrom<EncounterModule>(script.SyncActiveBoss(in world));
        return loaded;
    }

    private static void Render(EncounterModule module, EncounterMechanicSink sink, float nowSec, params EncounterStatus[] statuses)
    {
        var world = new EncounterWorldView
        {
            TerritoryId = 1198,
            NowSec = nowSec,
            Player = new EncounterActor { EntityId = 10, IsPlayer = true },
            PlayerSlot = 3,
            Statuses = statuses
        };
        sink.BeginFrame(nowSec);
        module.Update(in world);
        module.Emit(in world, sink);
    }

    [Theory]
    // 实机三次自动缩地的起点及落点都在网外，但连线穿网。
    [InlineData(0x01000080u, -9.102f, -105.465f, -4.709f, -107.863f)]
    [InlineData(0x01000080u, -8.213f, -104.87f, -3.40f, -107.74f)]
    [InlineData(0x00200010u, 6.057f, -92.536f, -8.895f, -100.024f)]
    [InlineData(0x08000400u, -2f, -106f, 2f, -106f)]
    [InlineData(0x00020001u, 2f, -107f, 6f, -107f)]
    // 擦过圆柱端点，不穿线段中心。
    [InlineData(0x01000080u, -3.7f, -106f, -3.7f, -102f)]
    public void BlinkCannotCrossLiveFenceEvenWhenDestinationIsSafe(
        uint state, float x, float z, float targetX, float targetZ)
    {
        using var loaded = LoadProtector(out var module);
        var sink = new EncounterMechanicSink();
        var from = new Vector2(x, z);
        var to = new Vector2(targetX, targetZ);
        module.DispatchMapEffect(new MapEffectEvent { Index = 13, State = state, ObservedAtSec = 41.9f });
        RenderAt(module, sink, from, 45.5f);
        Assert.NotEmpty(sink.Hazards.ToArray());
        Assert.All(sink.HazardMeta.ToArray(), meta => Assert.Equal(37158u, meta.ActionId));
        Assert.Empty(sink.FutureHazards.ToArray());
        Assert.All(sink.Hazards.ToArray(), h => Assert.True(h.SignedDistance(to) > 0.25f));
        AssertBlink(sink, from, to, 45.5f, allowed: false);
    }

    [Fact]
    public void FenceOnlyBlocksCrossingFromOneSecondBeforeActivationUntilRemoval()
    {
        using var loaded = LoadProtector(out var module);
        var sink = new EncounterMechanicSink();
        var from = new Vector2(-9f, -105f);
        var to = new Vector2(-4.709f, -107.863f);
        module.DispatchMapEffect(new MapEffectEvent { Index = 13, State = 0x01000080u, ObservedAtSec = 41f });
        RenderAt(module, sink, from, 42.8f);
        Assert.NotEmpty(sink.Hazards.ToArray());
        Assert.Empty(sink.FutureHazards.ToArray());
        AssertBlink(sink, from, to, 42.8f, allowed: true);
        // 同一预警快照：穿越途中进入保护窗、或通电后才执行的延迟返场，都应被拒绝。
        AssertBlink(sink, from, to, 42.91f, allowed: true);
        AssertBlink(sink, from, to, 42.93f, allowed: false);
        AssertBlink(sink, from, to, 42.99f, allowed: false);
        AssertBlink(sink, from, to, 44.98f, allowed: false);

        RenderAt(module, sink, from, 43f);
        Assert.Empty(sink.FutureHazards.ToArray());
        AssertBlink(sink, from, to, 43f, allowed: false);
        AssertBlink(sink, from, new Vector2(-8f, -102f), 43f, allowed: true);

        // 同一帧从不同起点到同一落点，只有穿网的路线被拦截。
        var around = new Vector2(-4f, -111f);
        RenderAt(module, sink, around, 47f);
        Assert.Empty(sink.FutureHazards.ToArray());
        AssertBlink(sink, from, to, 47f, allowed: false);
        AssertBlink(sink, around, to, 47f, allowed: true);

        module.DispatchMapEffect(new MapEffectEvent { Index = 13, State = 0x02000004u, ObservedAtSec = 67f });
        RenderAt(module, sink, from, 67.1f);
        Assert.Empty(sink.Hazards.ToArray());
        Assert.Empty(sink.FutureHazards.ToArray());
        AssertBlink(sink, from, to, 67.1f, allowed: true);
    }

    private static void RenderAt(EncounterModule module, EncounterMechanicSink sink, Vector2 from, float now)
    {
        var world = new EncounterWorldView
        {
            NowSec = now, TerritoryId = 1198,
            Player = new EncounterActor { EntityId = 10, IsPlayer = true, PositionYalms = new Vector3(from.X, 7f, from.Y) }
        };
        sink.BeginFrame(now);
        module.Update(in world);
        module.Emit(in world, sink);
    }

    private static void AssertBlink(EncounterMechanicSink sink, Vector2 from, Vector2 to, float now, bool allowed)
    {
        var coop = new MechanicsCoopSettings();
        var domain = new WalkableDomain(ArenaBounds.CreateRect(new Vector2(0f, -100f), 12f, 20f, 0f));
        var future = new HazardPrimitive[SolverWorkspace.MaxFutureHazards];
        var count = TacticalPlannerRuntime.CollectFutureHazards(sink.FutureHazards, sink.Hazards, now, future);
        var upcoming = future.AsSpan(0, count);
        Assert.Equal(allowed, MobilityFsmSystem.IsMobilityExecutionSafeNow(
            domain, default, sink.Hazards, upcoming, from, to,
            isBlink: true, isAnchorReturn: false, isSurvivalMandatory: true, nowSec: now,
            safetyMargin: coop.SafetyMarginYalms, snapshotCushionSec: coop.SnapshotCushionSec));
        Assert.Equal(allowed, WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
            domain, sink.Hazards, upcoming, from, to, now, now + 1.5f,
            margin: coop.SafetyMarginYalms, snapshotCushionSec: coop.SnapshotCushionSec, isBlink: true));
    }

    [Fact]
    public void SimultaneousBatteryCastsKeepBothArcsAndCrossFenceLandingCheck()
    {
        using var loaded = LoadProtector(out var module);
        var sink = new EncounterMechanicSink();
        var from = new Vector2(-9.102f, -105.465f);
        var to = new Vector2(-4.709f, -107.863f);
        module.DispatchMapEffect(new MapEffectEvent { Index = 13, State = 0x01000080u, ObservedAtSec = 41.935f });
        var cast = new ActorCastInfo
        {
            ActionId = 37351, HasLocation = true, LocationXZ = new Vector2(-0.015f, -100.023f),
            StartSec = 45.160f, EndSec = 49.860f
        };
        module.DispatchCastStarted(new EncounterActor { EntityId = 11 }, cast, cast.StartSec);
        module.DispatchCastStarted(new EncounterActor { EntityId = 12 }, cast with { RotationRad = -MathF.PI }, cast.StartSec);
        RenderAt(module, sink, from, 45.531f);
        AssertBlink(sink, from, to, 45.531f, allowed: false);
        AssertBlink(sink, from, new Vector2(-8f, -102f), 45.531f, allowed: true);
        var hazards = sink.Hazards.ToArray();
        Assert.Equal(hazards.Length, hazards.Select(h => h.Id).Distinct().Count());
        // 雷达和原地安全检查需要完整扫掠区。电网已生效，宿主还会把首拍提取到前瞻。
        var cones = hazards.Where(h => h.Kind == HazardKind.Cone).ToArray();
        AssertOppositeWaves(cones, 5, cast.EndSec);
        var forecasts = sink.FutureHazards.ToArray();
        AssertOppositeWaves(forecasts, 4, cast.EndSec + 0.5f);
        Assert.All(forecasts, forecast => Assert.Contains(forecast.Id, cones.Select(h => h.Id)));
        var merged = new HazardPrimitive[SolverWorkspace.MaxFutureHazards];
        var count = TacticalPlannerRuntime.CollectFutureHazards(sink.FutureHazards, sink.Hazards, 45.531f, merged);
        AssertOppositeWaves(merged.AsSpan(0, count).ToArray(), 5, cast.EndSec);
    }

    private static void AssertOppositeWaves(HazardPrimitive[] cones, int waves, float firstEnd)
    {
        Assert.Equal(waves * 2, cones.Length);
        Assert.All(cones, h => Assert.Equal(HazardKind.Cone, h.Kind));
        for (var i = 0; i < waves; i++)
        {
            var end = firstEnd + 0.5f * i;
            var pair = cones.Where(h => MathF.Abs(h.EndSec - end) < 0.001f).ToArray();
            Assert.Equal(2, pair.Length);
            Assert.True(MathF.Cos(pair[0].FacingRadians - pair[1].FacingRadians) < -0.999f);
        }
    }

    [Fact]
    public void BatteryCircuitPlansAnEscapeBeforeTheThirdConeReachesThePlayer()
    {
        // 52.015s 前两拍安全，第三拍会扫到原位。应能在仍有走位时间时规划有效的躲避。
        var result = SolveBatteryAt(52.015f, new Vector2(-7.993f, -99.734f));
        Assert.True(result.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
        Assert.InRange(result.EarliestThreatSec, 52.98f, 53.01f);
    }

    [Fact]
    public void BatteryCircuitDoesNotWaitInTheSecondConeOrMoveOutsideTheSweep()
    {
        // 53.084s 下一发尚有约 0.25 码余量，第二发已进入快照保护窗，不能继续原地等待。
        var late = SolveBatteryAt(53.084f, new Vector2(-7.446f, -100.534f));
        Assert.True(late.PlanNeedsMove);
        Assert.NotEqual(SolveTier.L0Stay, late.Tier);
        var safe = SolveBatteryAt(53.084f, new Vector2(0f, -90f));
        Assert.False(safe.PlanNeedsMove);
    }

    private static SolverResult SolveBatteryAt(float now, Vector2 point)
    {
        using var loaded = LoadProtector(out var module);
        var sink = new EncounterMechanicSink();
        var south = new EncounterActor { EntityId = 11 };
        var north = new EncounterActor { EntityId = 12 };
        var cast = new ActorCastInfo
        {
            ActionId = 37351, HasLocation = true, LocationXZ = new Vector2(-0.015f, -100.023f),
            StartSec = 44.869f, EndSec = 49.853f
        };
        module.DispatchCastStarted(south, cast, cast.StartSec);
        module.DispatchCastStarted(north, cast with { RotationRad = -MathF.PI }, cast.StartSec);

        ReadOnlySpan<float> hitTimes = [49.868f, 50.368f, 50.856f, 51.356f, 51.841f, 52.328f, 52.827f];
        for (var i = 0; i < hitTimes.Length && hitTimes[i] < now; i++)
        {
            var hit = new ActorCastInfo { ActionId = i == 0 ? 37351u : 37344u };
            module.DispatchEventCast(south, hit, hitTimes[i]);
            module.DispatchEventCast(north, hit, hitTimes[i]);
        }

        RenderAt(module, sink, point, now);
        var domain = new WalkableDomain(ArenaBounds.CreateRect(new Vector2(0f, -100f), 12f, 20f, 0f));
        var merged = new HazardPrimitive[SolverWorkspace.MaxFutureHazards];
        var count = TacticalPlannerRuntime.CollectFutureHazards(sink.FutureHazards, sink.Hazards, now, merged);
        return new HybridAvoidanceSolver().Solve(new SolverWorkspace(), domain, sink.Hazards,
            HardConstraintBuffer.Empty, CombatValueField.None, SolverPlayerState.Standing(point, 6f),
            now, SolverConfig.Default, merged.AsSpan(0, count));
    }

    [Fact]
    public void BatteryCircuitTracksBothCastersThroughAll34Shots()
    {
        using var loaded = LoadProtector(out var module);
        var sink = new EncounterMechanicSink();
        var south = new EncounterActor { EntityId = 11 };
        var north = new EncounterActor { EntityId = 12 };
        var initial = new ActorCastInfo
        {
            ActionId = 37351, HasLocation = true, LocationXZ = new Vector2(0f, -100f),
            StartSec = 45.16f, EndSec = 49.86f
        };
        module.DispatchCastStarted(north, initial with { RotationRad = -MathF.PI }, initial.StartSec);
        module.DispatchCastStarted(south, initial, initial.StartSec);

        // 读条先结束，实际首发稍后才到。每一拍分别按施法者推进一次，首发顺序与读条相反。
        for (var shot = 0; shot < 34; shot++)
        {
            var t = 50.127f + shot * 0.5f;
            var hit = new ActorCastInfo { ActionId = shot == 0 ? 37351u : 37344u };
            Render(module, sink, t - 0.02f);
            var visible = sink.Hazards.ToArray();
            AssertOppositeWaves(visible, Math.Min(5, 34 - shot), visible.Min(h => h.EndSec));
            var current = visible.Where(h => h.EndSec <= t + 0.1f).ToArray();
            Assert.Equal(2, current.Length);
            Assert.Equal(2 * Math.Min(4, 33 - shot), sink.FutureHazards.Length);
            Assert.All(current, h => Assert.InRange(h.EndSec, t - 0.02f, t + 0.1f));
            var angle = -shot * 11f * MathF.PI / 180f;
            var offset = new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * 10f;
            var front = Assert.Single(current, h => h.SignedDistance(initial.LocationXZ + offset) < 0f);
            var back = Assert.Single(current, h => h.SignedDistance(initial.LocationXZ - offset) < 0f);
            Assert.NotEqual(front.Id, back.Id);
            if (shot == 19)
            {
                // 59.538s 记录的受击点，此时旧脚本已经清空了双炮。
                Assert.True(back.SignedDistance(new Vector2(-4.34f, -94.70f)) < 0f);
                Assert.All(sink.HazardMeta.ToArray(), meta => Assert.Equal(37344u, meta.ActionId));
            }

            module.DispatchEventCast(south, hit, t);
            if (shot == 33)
            {
                Render(module, sink, t);
                Assert.Equal(back.Id, Assert.Single(sink.Hazards.ToArray()).Id);
            }
            module.DispatchEventCast(north, hit, t);
        }

        Render(module, sink, 66.7f);
        Assert.Empty(sink.Hazards.ToArray());
        Assert.Empty(sink.FutureHazards.ToArray());
    }

    [Theory]
    [InlineData(3802u)]
    [InlineData(4144u)]
    public void BombOnlyStopsLocalPlayerInFinalWindow(uint statusId)
    {
        using var loaded = LoadProtector(out var module);
        var sink = new EncounterMechanicSink();
        var local = new EncounterStatus { TargetEntityId = 10, StatusId = statusId, RemainingSec = 15.972f };
        var other = new EncounterStatus { TargetEntityId = 20, StatusId = 4144u, RemainingSec = 0.2f };
        module.DispatchStatusGain(new EncounterActor { EntityId = 10, IsPlayer = true },
            new ActorStatusEvent { StatusId = statusId, RemainingSec = local.RemainingSec }, 81.047f);

        // 保留冲击炮两轮规避机会，队友倒计时也不能提前触发本地静止。
        foreach (var t in new[] { 81.047f, 88.192f, 93.656f, 96f })
        {
            Render(module, sink, t, local with { RemainingSec = 97.019f - t }, other);
            Assert.Equal(WorldSpecialMode.None, sink.ImminentSpecialMode);
            Assert.False(sink.StillnessWindow.IsActive);
        }

        Render(module, sink, 96.419f, local with { RemainingSec = 0.6f });
        Assert.Equal(WorldSpecialMode.NoMovement, sink.ImminentSpecialMode);
        Assert.Equal(PartyBitMask.FromSlot(3), sink.StillnessTargetPartyMask);
        Assert.True(sink.StillnessWindow.IsEnforcedAt(96.419f, LatencyBudgetModel.Default));
        Assert.Equal(97.019f, sink.StillnessWindow.ScheduledEndSec, 3);

        Render(module, sink, 97.032f, other);
        Assert.Equal(WorldSpecialMode.None, sink.ImminentSpecialMode);
        Assert.False(sink.StillnessWindow.IsActive);
    }
}
