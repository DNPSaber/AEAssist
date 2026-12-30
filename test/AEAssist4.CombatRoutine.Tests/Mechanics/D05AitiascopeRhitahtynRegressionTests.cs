using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>寻因星晶镜二号首领：盾牌穿刺墙洞与三波榴散弹重叠的时序回归。</summary>
public sealed class D05AitiascopeRhitahtynRegressionTests : IDisposable
{
    private readonly TemporaryDirectory _cache = new();
    private readonly EncounterScriptLoadResult _loaded;
    private readonly EncounterModule _module;
    private readonly EncounterMechanicSink _sink = new();
    private readonly EncounterRunState _state = new();
    private readonly EncounterActor _boss = new()
    {
        EntityId = 1, DataId = 0x346B, IsHostile = true, IsTargetable = true,
        PositionYalms = new Vector3(11f, -211f, 124f)
    };

    public D05AitiascopeRhitahtynRegressionTests()
    {
        var path = Path.Combine(RepoPaths.FindRepoRoot(), "data/packs/_official/duties/d05aitiascope/scripts/D05aitiascopeEncounterScript.cs");
        _loaded = new EncounterScriptCompiler().CompileFromFile(path, _cache.Path);
        Assert.True(_loaded.Succeeded, _loaded.ErrorSummary);
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(_loaded.Script);
        var world = new EncounterWorldView { Actors = new[] { _boss }, RunState = _state };
        _module = Assert.IsAssignableFrom<EncounterModule>(script.SyncActiveBoss(in world));
    }

    public void Dispose()
    {
        _loaded.Dispose();
        _cache.Dispose();
    }

    [Theory]
    [InlineData(1, true, 20f, 152f)]
    [InlineData(1, false, 2f, 136f)]
    [InlineData(2, true, 20f, 136f)]
    [InlineData(2, false, 2f, 152f)]
    public void SkewerStagesInsideThenHoldsOppositeShelterUntilImpact(int pair, bool west, float x, float z)
    {
        Map(0, 0x00020001, 111.913f);
        StartSkewer();
        Map((byte)pair, 0x00200010, 120.613f);
        Map((byte)(5 - pair), 0x00200010, 120.613f);
        var charge = new EncounterActor
        {
            EntityId = 2, DataId = 0x346D, PositionYalms = new Vector3(west ? 0.992f : 20.981f, -211.405f, 133.989f)
        };
        var stop = new Vector2(4.51f, 133f);
        Emit(122f, stop, charge);
        var staging = new Vector2(west ? 15f : 7f, z);
        Assert.True(_sink.HasGoal && _sink.GoalIsMandatory);
        Assert.Equal(staging, _sink.Goal.TargetPosition);
        Assert.True(_sink.ArenaBounds.ContainsRawPoint(staging));
        Assert.False(_sink.ArenaBounds.ContainsRawPoint(new Vector2(x, z)));
        Assert.DoesNotContain(_sink.Hazards.ToArray(), h => h.Kind == HazardKind.Rect);

        Map((byte)pair, 0x00080004, 127.92f);
        Map((byte)(5 - pair), 0x00080004, 127.92f);
        foreach (var now in new[] { 127.93f, 130.54f, 131.4f })
        {
            Emit(now, staging);
            Assert.True(_sink.HasGoal && _sink.GoalIsMandatory);
            Assert.Equal(new Vector2(x, z), _sink.Goal.TargetPosition);
            Assert.False(_sink.Goal.IsSatisfiedAt(new Vector2(west ? 17.49f : 4.51f, z)));
            Assert.True(_sink.ArenaBounds.ContainsRawPoint(_sink.Goal.TargetPosition));
            Assert.False(_sink.ArenaBounds.ContainsRawPoint(new Vector2(x, 144f)));
            var line = Assert.Single(_sink.Hazards.ToArray(), h => h.Kind == HazardKind.Rect);
            Assert.True(line.SignedDistance(stop) < 0f);
            Assert.True(line.SignedDistance(_sink.Goal.TargetPosition) > 0f);
            Assert.Equal(131.455f, line.EndSec);
        }
        _module.DispatchCastFinished(_boss, new ActorCastInfo { ActionId = 25680 }, 131.438f);
        Emit(131.45f, staging);
        Assert.False(_sink.HasGoal);
    }

    [Fact]
    public void FirstSkewerWithoutShrapnelUsesNearestShelterOnlyAfterOpening()
    {
        Map(0, 0x00020001, 33.88f);
        _module.DispatchCastStarted(_boss, new ActorCastInfo { ActionId = 25680, StartSec = 36.294f, EndSec = 47.28f }, 36.294f);
        Map(2, 0x00200010, 36.415f);
        Map(3, 0x00200010, 36.415f);
        var player = new Vector2(8f, 153f);
        Emit(43.74f, player);
        Assert.Equal(new Vector2(7f, 152f), _sink.Goal.TargetPosition);
        Assert.Empty(_sink.Hazards.ToArray());
        Map(2, 0x00080004, 43.749f);
        Map(3, 0x00080004, 43.749f);
        Emit(43.76f, player);
        Assert.Equal(new Vector2(2f, 152f), _sink.Goal.TargetPosition);
        Assert.Equal(47.28f, Assert.Single(_sink.Hazards.ToArray()).EndSec);
        Map(0, 0x00080004, 48.31f);
        Emit(48.32f, player);
        Assert.False(_sink.HasGoal);
        Assert.True(_sink.ArenaBounds.ContainsRawPoint(new Vector2(2f, 144f)));
    }

    [Fact]
    public void LateSkewerKeepsShelterAndHazardUntilCastFinishes()
    {
        StartSkewer();
        Map(1, 0x00200010, 120.6f);
        Map(1, 0x00080004, 127.9f);
        var west = new Vector2(2f, 136f);
        Emit(131.7f, west);
        Assert.True(_sink.HasGoal && _sink.GoalIsMandatory);
        Assert.Equal(west, _sink.Goal.TargetPosition);
        Assert.True(Assert.Single(_sink.Hazards.ToArray()).EndSec > 131.7f);
        _module.DispatchCastFinished(_boss, new ActorCastInfo { ActionId = 25680 }, 131.8f);
        Emit(131.81f, west);
        Assert.False(_sink.HasGoal);
        Assert.Empty(_sink.Hazards.ToArray());
    }

    [Fact]
    public void FinishingOneBlastPreservesTheOthersIdentity()
    {
        var first = new EncounterActor { EntityId = 3, DataId = 9020 };
        var last = first with { EntityId = 4 };
        var a = new ActorCastInfo { ActionId = 25684, HasLocation = true, LocationXZ = new(1f, 134f), EndSec = 10f };
        var b = new ActorCastInfo { ActionId = 25684, HasLocation = true, LocationXZ = new(8f, 134f), EndSec = 11f };
        _module.DispatchCastStarted(first, a, 6.5f);
        _module.DispatchCastStarted(last, b, 7.5f);
        Emit(9.9f, Vector2.Zero);
        var id = Assert.Single(_sink.Hazards.ToArray(), h => h.Origin == b.LocationXZ).Id;
        _module.DispatchCastFinished(first, a, 10f);
        Emit(10.1f, Vector2.Zero);
        Assert.Equal(id, Assert.Single(_sink.Hazards.ToArray()).Id);
    }

    [Fact]
    public void WithoutShelterForecastSkewerStillEmitsCastRectangle()
    {
        StartSkewer();
        Emit(131.3f, new Vector2(11f, 144f));
        Assert.False(_sink.HasGoal);
        Assert.Equal(HazardKind.Rect, Assert.Single(_sink.Hazards.ToArray()).Kind);
    }

    [Fact]
    public void CastWithoutShrapnelMarkerOverridesNearestSideAndKeepsItThroughImpact()
    {
        Map(0, 0x00020001, 112f);
        StartSkewer();
        Map(4, 0x00200010, 120.6f);
        var west = new Vector2(7f, 136f);
        Emit(122f, west);
        Assert.Equal(west, _sink.Goal.TargetPosition);

        var caster = new EncounterActor { EntityId = 3, DataId = 9020 };
        var cast = new ActorCastInfo { ActionId = 25684, HasLocation = true, LocationXZ = west, EndSec = 130.5f };
        _module.DispatchCastStarted(caster, cast, 127f);
        Emit(127.1f, west);
        Assert.Equal(new Vector2(15f, 152f), _sink.Goal.TargetPosition);
        Assert.Equal(west, Assert.Single(_sink.Hazards.ToArray()).Origin);
        Map(4, 0x00080004, 127.9f);
        _module.DispatchCastFinished(caster, cast, 130.5f);
        Emit(131f, west);
        Assert.Equal(new Vector2(20f, 152f), _sink.Goal.TargetPosition);
        Assert.Equal(HazardKind.Rect, Assert.Single(_sink.Hazards.ToArray()).Kind);
        Emit(134f, west);
        Assert.False(_sink.HasGoal);
        Assert.True(_sink.ArenaBounds.ContainsRawPoint(new Vector2(2f, 144f)));
    }

    [Fact]
    public void ShrapnelResynchronizesEachLocationAndClearsOnlyTheFinishedCaster()
    {
        var first = new EncounterActor { EntityId = 3, DataId = 9020, PositionYalms = new Vector3(11, -211.405f, 134) };
        var last = first with { EntityId = 4 };
        var a = new Vector2(7.98f, 133.99f);
        var b = new Vector2(0.992f, 140.978f);
        var charge = new EncounterActor { EntityId = 2, DataId = 0x346D, PositionYalms = new Vector3(0.992f, -211.405f, 133.989f) };
        Emit(120.1f, a, charge);
        var forecastId = Assert.Single(_sink.Hazards.ToArray(), h => h.Origin == b).Id;
        _module.DispatchCastStarted(first, new ActorCastInfo { ActionId = 25684, LocationXZ = a, HasLocation = true, EndSec = 130.589f }, 127.102f);
        _module.DispatchCastStarted(last, new ActorCastInfo { ActionId = 25684, LocationXZ = b, HasLocation = true, EndSec = 131.62f }, 128.133f);
        // 同一颗炸弹在旧版 8 秒预估及 1.5 秒宽限后仍留在场上，不能再次开启预测。
        Emit(129.62f, a, charge);
        Emit(129.65f, a, charge);
        Emit(130.54f, a, charge);
        Assert.Equal(130.589f, Assert.Single(_sink.Hazards.ToArray(), h => h.Origin == a).EndSec);
        Assert.Equal(131.62f, Assert.Single(_sink.Hazards.ToArray(), h => h.Origin == b).EndSec);
        _module.DispatchCastFinished(first, new ActorCastInfo { ActionId = 25684 }, 130.546f);
        Emit(130.56f, a, charge);
        Assert.DoesNotContain(_sink.Hazards.ToArray(), h => h.Origin == a);
        Assert.Equal(forecastId, Assert.Single(_sink.Hazards.ToArray(), h => h.Origin == b).Id);
        _module.DispatchCastFinished(last, new ActorCastInfo { ActionId = 25684 }, 131.625f);
        Emit(134f, a, charge);
        Emit(134.1f, a, charge);
        Assert.Empty(_sink.Hazards.ToArray());
    }

    private void StartSkewer() => _module.DispatchCastStarted(_boss, new ActorCastInfo
    {
        ActionId = 25680, StartSec = 120.467f, EndSec = 131.455f, HasLocation = true, LocationXZ = _boss.PosXZ
    }, 120.467f);

    private void Map(byte index, uint state, float now) =>
        _module.DispatchMapEffect(new MapEffectEvent { Index = index, State = state, ObservedAtSec = now });

    private void Emit(float now, Vector2 pos, params EncounterActor[] actors)
    {
        EncounterActor[] all = [_boss, .. actors];
        var world = new EncounterWorldView
        {
            NowSec = now, Actors = all, Arena = _module.CurrentBounds, RunState = _state,
            Player = new EncounterActor { EntityId = 100, PositionYalms = new Vector3(pos.X, -211.405f, pos.Y) }
        };
        _sink.BeginFrame(now);
        _module.Update(in world);
        _module.Emit(in world, _sink);
    }
}
