using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Ghimlyt Dark tank bursts and the overlapping line attack.</summary>
public sealed class GhimlytCeruleumTankTests : IDisposable
{
    private readonly TemporaryDirectory _cache = new();
    private readonly EncounterScriptLoadResult _loaded;
    private readonly EncounterModule _module;
    private readonly EncounterMechanicSink _sink = new();
    private readonly EncounterRunState _state = new();
    private readonly EncounterActor _boss = new()
    {
        EntityId = 1, DataId = 9648, IsHostile = true, IsTargetable = true,
        PositionYalms = new Vector3(370.993f, -15f, -242.023f)
    };
    private static readonly EncounterActor North = Tank(2, 370.992f, -277.028f);
    private static readonly EncounterActor NorthWest = Tank(3, 362.514f, -273.490f);
    private static readonly EncounterActor NorthEast = Tank(4, 379.485f, -273.490f);
    private static readonly EncounterActor West = Tank(5, 358.999f, -265.034f);
    private static readonly EncounterActor East = Tank(6, 382.986f, -265.034f);

    public GhimlytCeruleumTankTests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var file = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "scripts", "d15ghimlyt_dark", "D15ghimlytDarkEncounterScript.cs");
        _loaded = new EncounterScriptCompiler().CompileFromFiles([file], _cache.Path);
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

    [Fact]
    public void RoundhouseAndBurstsUseSeparateSnapshotWindows()
    {
        _module.DispatchActorCreated(Tank(2, 371f, -269.005f), 104.569f);
        Emit(104.6f);
        Assert.True(_sink.ContainsOwnedActionId(14106u));
        var spin = Assert.Single(_sink.Hazards.ToArray());
        Assert.Equal(14104u, Assert.Single(_sink.HazardMeta.ToArray()).ActionId);
        Assert.InRange(spin.StartSec, 107.1f, 107.6f);
        Assert.Contains(_sink.FutureHazards.ToArray(), h => h.Origin == North.PosXZ && h.StartSec > 113f);

        _module.DispatchEventCast(_boss, new ActorCastInfo { ActionId = 14104u }, 107.598f);
        Emit(111f);
        Assert.InRange(At(North).EndSec, 113.5f, 113.8f);
        Assert.Contains(_sink.FutureHazards.ToArray(), h => h.Origin == NorthWest.PosXZ && h.EndSec > 115.9f);
        Assert.Contains(_sink.FutureHazards.ToArray(), h => h.Origin == West.PosXZ && h.EndSec > 118.4f);
        Emit(125f);
        Assert.Empty(_sink.Hazards.ToArray());
        Assert.Empty(_sink.FutureHazards.ToArray());
    }

    [Fact]
    public void SouthernEscapeOpensAfterRoundhouseAndClosesOnTheFirstCast()
    {
        var south = new Vector2(365.549f, -249.995f);
        _module.DispatchActorCreated(North, 104.569f);
        Emit(107.5f, south);
        Assert.False(_sink.HasGoal);

        _module.DispatchEventCast(_boss, new ActorCastInfo { ActionId = 14104u }, 107.598f);
        Emit(107.6f, south);
        Assert.True(_sink.HasGoal);
        Assert.True(At(North).SignedDistance(_sink.Goal.TargetPosition) > 0f);
        Assert.InRange(_sink.GoalDeadlineSec, 113f, 113.5f);
        Emit(109f, new Vector2(371f, -265f));
        Assert.False(_sink.HasGoal);

        Start(North, 111.692f, 113.663f);
        Emit(111.7f, south);
        Assert.False(_sink.HasGoal);
    }

    [Fact]
    public void OverlappingLineCannotHideEitherBurstAtTheRecordedStop()
    {
        var stop = new Vector2(367.692f, -266.607f);
        _module.DispatchActorCreated(North, 104.569f);
        _module.DispatchEventCast(_boss, new ActorCastInfo { ActionId = 14104u }, 107.598f);
        Start(North, 111.692f, 113.663f);
        Resolve(North, 113.621f);
        Start(NorthWest, 114.118f, 116.089f);
        Start(NorthEast, 114.118f, 116.089f);
        _module.DispatchCastStarted(_boss, new ActorCastInfo
        {
            ActionId = 14124u, HasLocation = true, LocationXZ = _boss.PosXZ,
            RotationRad = -3.142f, EndSec = 118.183f
        }, 115.212f);
        Emit(115.286f);
        var burst = At(NorthWest);
        Assert.True(burst.SignedDistance(stop) < 0f);
        Assert.True(burst.SignedDistance(new Vector2(370.687f, -264.382f)) > 0f);
        Assert.InRange(burst.StartSec, 115.7f, 115.8f);
        Assert.InRange(burst.EndSec, 116.079f, 116.15f);
        Assert.Contains(_sink.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.SignedDistance(stop) > 0f);
        AssertSafeEscape(115.286f, new Vector2(370.687f, -264.382f));

        Resolve(NorthEast, 116.079f);
        Emit(116.08f);
        Assert.True(At(NorthWest).EndSec > 116.08f);
        Assert.DoesNotContain(_sink.Hazards.ToArray(), h => h.Origin == NorthEast.PosXZ);
        Resolve(NorthWest, 116.081f);
        _module.DispatchCastFinished(NorthEast, new ActorCastInfo { ActionId = 14106u }, 116.098f);
        Start(West, 116.581f, 118.549f);
        Start(East, 116.581f, 118.549f);
        _module.DispatchCastFinished(_boss, new ActorCastInfo { ActionId = 14124u }, 118.154f);
        Emit(118.56f);
        Assert.True(At(West).SignedDistance(stop) < 0f);
        Assert.True(At(West).EndSec > 118.56f);
        Assert.True(At(East).EndSec > 118.56f);
        Resolve(West, 118.562f);
        Resolve(East, 118.562f);
        Emit(118.6f);
        Assert.DoesNotContain(_sink.Hazards.ToArray(), h => h.SignedDistance(stop) < 0f);
    }

    [Fact]
    public void DelayedCastRefreshesOneTankAndExpiresWithoutAResult()
    {
        _module.DispatchActorCreated(North, 104.569f);
        Start(North, 112.6f, 114.6f);
        Start(North with { PositionYalms = default }, 112.7f, 114.6f);
        Emit(114.5f);
        Assert.InRange(At(North).EndSec, 114.59f, 114.61f);
        Emit(114.7f);
        Assert.True(At(North).EndSec > 114.7f);
        Emit(116f);
        Assert.DoesNotContain(_sink.Hazards.ToArray(), h => h.Origin == North.PosXZ);
        _module.ResetRun();
        Emit(116.1f);
        Assert.Empty(_sink.Hazards.ToArray());
        Assert.Empty(_sink.FutureHazards.ToArray());
    }

    [Fact]
    public void JoiningDuringTheLastBurstDropsEarlierForecastsAndTheOpeningGoal()
    {
        var south = Tank(7, 370.992f, -253.010f);
        _module.DispatchActorCreated(south, 122.486f);
        Start(south, 122.486f, 123.486f);
        Emit(122.486f, new Vector2(365.549f, -249.995f));
        Assert.Equal(south.PosXZ, Assert.Single(_sink.Hazards.ToArray()).Origin);
        Assert.Empty(_sink.FutureHazards.ToArray());
        Assert.False(_sink.HasGoal);

        Resolve(south, 123.468f);
        Emit(123.5f);
        Assert.Empty(_sink.Hazards.ToArray());
        Assert.Empty(_sink.FutureHazards.ToArray());
    }

    [Fact]
    public void CastWithoutSpawnUsesLocationAndFinishOnlyClearsItsOwnTank()
    {
        var missing = East with { PositionYalms = default };
        _module.DispatchCastStarted(missing, new ActorCastInfo
        {
            ActionId = 14106u, HasLocation = true, LocationXZ = East.PosXZ, EndSec = 118.549f
        }, 116.581f);
        Start(West, 116.581f, 118.549f);
        Emit(118f);
        Assert.Equal(118.549f, At(East).EndSec);
        _module.DispatchCastFinished(missing, new ActorCastInfo { ActionId = 14106u }, 118.576f);
        Emit(118.58f);
        Assert.Equal(West.PosXZ, Assert.Single(_sink.Hazards.ToArray()).Origin);
    }

    private void AssertSafeEscape(float now, Vector2 position)
    {
        var domain = WalkableDomain.FromArena(_module.CurrentBounds.ToArenaBounds());
        var config = SolverConfig.CasterTurret with { ExtraSafetyClearanceYalms = 0.6f, ArrivalDeadbandYalms = 0.3f };
        var player = new SolverPlayerState { Position = position, MoveSpeedYalmsPerSec = 6f, EffectiveGcdSec = 2.44f };
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, _sink.Hazards,
            HardConstraintBuffer.Empty, CombatValueField.None, in player, now, in config, _sink.FutureHazards);
        Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
        Assert.True(result.PlanNeedsMove);

        // Check the first step at the first pair's snapshot, then the exit against the line and side pair.
        var step = result.NextWaypoint - position;
        var travel = player.MoveSpeedYalmsPerSec * (116.079f - now);
        var atBurst = step.Length() <= travel ? result.NextWaypoint : position + Vector2.Normalize(step) * travel;
        Assert.True(At(NorthWest).SignedDistance(atBurst) > 0f);
        Assert.True(At(NorthEast).SignedDistance(atBurst) > 0f);
        Assert.True(At(West).SignedDistance(result.TargetPoint) > 0f);
        Assert.True(At(East).SignedDistance(result.TargetPoint) > 0f);
        Assert.True(Assert.Single(_sink.Hazards.ToArray(), h => h.Kind == HazardKind.Rect).SignedDistance(result.TargetPoint) > 0f);
    }

    private static EncounterActor Tank(ulong id, float x, float z) =>
        new() { EntityId = id, DataId = 9650u, PositionYalms = new Vector3(x, -14.99f, z) };

    private void Start(EncounterActor tank, float start, float end) =>
        _module.DispatchCastStarted(tank, new ActorCastInfo { ActionId = 14106u, StartSec = start, EndSec = end }, start);

    private void Resolve(EncounterActor tank, float time) =>
        _module.DispatchEventCast(tank, new ActorCastInfo
        {
            ActionId = 14106u, HasLocation = true, LocationXZ = new Vector2(-0.015f)
        }, time);

    private HazardPrimitive At(EncounterActor tank)
    {
        var result = Assert.Single(_sink.Hazards.ToArray(), h => h.Origin == tank.PosXZ);
        Assert.Contains(_sink.HazardMeta.ToArray(), m => m.RuleId == result.Id && m.ActionId == 14106u);
        return result;
    }

    private void Emit(float now, Vector2 player = default)
    {
        var world = new EncounterWorldView
        {
            NowSec = now, Actors = new[] { _boss }, Arena = _module.CurrentBounds, RunState = _state,
            Player = new EncounterActor { EntityId = 100, PositionYalms = new Vector3(player.X, -15f, player.Y) }
        };
        _sink.BeginFrame(now);
        _module.Update(in world);
        _module.Emit(in world, _sink);
    }
}
