using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>先锋营一王突进的实战轨迹回归，覆盖纵向与横向哨兵。</summary>
public sealed class VanguardCommanderRegressionTests
{
    [Theory]
    [InlineData(-97.5f, 189f, -97.52f, 224.994f, -96.045f, 210.160f)]
    [InlineData(-97.5f, 189f, -97.52f, 224.994f, -95.295f, 213.464f)]
    [InlineData(-97.5f, 189f, -97.52f, 224.994f, -96.323f, 210.300f)]
    [InlineData(-82f, 214.5f, -118.029f, 214.496f, -99.086f, 215.263f)]
    public void ChargeCoversRecordedHitBetweenSentinelAndCastDestination(
        float fromX, float fromZ, float toX, float toZ, float hitX, float hitZ)
    {
        var path = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official", "duties", "d04vanguard", "scripts", "D04vanguardEncounterScript.cs");
        var cache = Path.Combine(AppContext.BaseDirectory, "script-cache", nameof(VanguardCommanderRegressionTests));
        using var loaded = new EncounterScriptCompiler().CompileFromFile(path, cache);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

        var boss = new EncounterActor { EntityId = 1, DataId = 0x411D, IsHostile = true };
        var sentinel = new EncounterActor { EntityId = 2, DataId = 16828, PositionYalms = new Vector3(fromX, 7f, fromZ) };
        var cast = new ActorCastInfo
        {
            ActionId = 36569, HasLocation = true, LocationXZ = new Vector2(toX, toZ),
            RotationRad = -MathF.PI, StartSec = 1f, EndSec = 7f
        };
        var world = new EncounterWorldView { NowSec = 6.8f, TerritoryId = 1198, Actors = new[] { boss, sentinel } };
        var module = script.SyncActiveBoss(in world);
        Assert.NotNull(module);
        module.DispatchCastStarted(in sentinel, in cast, cast.StartSec);
        module.Update(in world);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        module.Emit(in world, sink);

        var lane = Assert.Single(sink.Hazards.ToArray());
        var direction = Vector2.Normalize(cast.LocationXZ - sentinel.PosXZ);
        var lateral = new Vector2(-direction.Y, direction.X);
        var midpoint = Vector2.Lerp(sentinel.PosXZ, cast.LocationXZ, 0.5f);
        Assert.True(lane.SignedDistance(new Vector2(hitX, hitZ)) < 0f);
        Assert.True(lane.SignedDistance(midpoint + lateral * 2.4f) < 0f);
        Assert.True(lane.SignedDistance(midpoint + lateral * 2.6f) > 0f);
        Assert.True(lane.SignedDistance(cast.LocationXZ + direction) > 0f);
    }
}
