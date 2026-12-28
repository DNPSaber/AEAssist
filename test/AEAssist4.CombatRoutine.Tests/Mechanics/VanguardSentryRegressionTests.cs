using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>先锋营哨兵 R7 三路同时突击的实战轨迹回归。</summary>
public sealed class VanguardSentryRegressionTests
{
    [Fact]
    public void ParallelChargesCoverRecordedHitAndStopAtTheirDestinations()
    {
        var path = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official", "duties", "scripts", "d04vanguard", "D04vanguardEncounterScript.cs");
        var cache = Path.Combine(AppContext.BaseDirectory, "script-cache", nameof(VanguardSentryRegressionTests));
        using var loaded = new EncounterScriptCompiler().CompileFromFile(path, cache);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

        // 中间的 R7 激活模块，两侧哨兵与它同帧读条。读条朝向与实际突进方向不同。
        var sentries = new[]
        {
            new EncounterActor { EntityId = 1, DataId = 0x41D8, IsHostile = true, PositionYalms = new Vector3(-91.020f, 0f, 331.575f) },
            new EncounterActor { EntityId = 2, DataId = 0x4479, IsHostile = true, PositionYalms = new Vector3(-91.020f, 0f, 326.125f) },
            new EncounterActor { EntityId = 3, DataId = 0x41D8, IsHostile = true, PositionYalms = new Vector3(-91.020f, 0f, 320.675f) }
        };
        Vector2[] destinations = [new(-51.011f, 331.563f), new(-51.011f, 326.101f), new(-51.011f, 320.668f)];
        var world = new EncounterWorldView { NowSec = 3.987f, TerritoryId = 1198, Actors = sentries };
        var module = script.SyncActiveBoss(in world);
        Assert.NotNull(module);
        for (var i = 0; i < sentries.Length; i++)
        {
            var cast = new ActorCastInfo
            {
                ActionId = 38051, HasLocation = true, LocationXZ = destinations[i],
                RotationRad = -MathF.PI, StartSec = 0.034f, EndSec = 4.017f
            };
            module.DispatchCastStarted(sentries[i], cast, cast.StartSec);
        }

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        var lanes = sink.Hazards.ToArray();
        Assert.Equal(3, lanes.Length);
        var hit = new Vector2(-53.2152f, 333.26703f);
        Assert.Single(lanes, lane => lane.SignedDistance(hit) < 0f);
        for (var i = 0; i < sentries.Length; i++)
        {
            var start = sentries[i].PosXZ;
            var end = destinations[i];
            var direction = Vector2.Normalize(end - start);
            var midpoint = Vector2.Lerp(start, end, 0.5f);
            var lane = Assert.Single(lanes, h => h.SignedDistance(midpoint) < 0f);
            Assert.True(lane.SignedDistance(start + direction) < 0f);
            Assert.True(lane.SignedDistance(end - direction) < 0f);
            Assert.True(lane.SignedDistance(start - direction) > 0f);
            Assert.True(lane.SignedDistance(end + direction) > 0f);
        }
    }
}
