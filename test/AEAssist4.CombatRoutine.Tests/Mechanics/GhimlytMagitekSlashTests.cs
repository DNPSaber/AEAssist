using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Magitek Slash timing, movement and ground fire in the Ghimlyt Dark.</summary>
public sealed class GhimlytMagitekSlashTests : IDisposable
{
    private static readonly ActorCastInfo Clockwise = new() { ActionId = 14196u, StartSec = 62.057f, EndSec = 67.029f, RotationRad = 1.57f };
    private static readonly ActorCastInfo Counterclockwise = new() { ActionId = 14196u, StartSec = 23.449f, EndSec = 28.416f, RotationRad = -0.524f };
    private static readonly Vector2 FarPoint = new(-175.464f, 77.945f);
    private static readonly EncounterActor Boss = new()
    {
        EntityId = 9001, DataId = 9690, IsHostile = true, IsTargetable = true,
        PositionYalms = new Vector3(-180.591f, 60f, 68.498f)
    };
    private static readonly EncounterActor Helper = Boss with { EntityId = 9002, DataId = 9020 };
    private static readonly EncounterActor Fire = new()
    {
        EntityId = 9003, DataId = 2007457, FacingRad = -0.524f, PositionYalms = new Vector3(-185.569f, 60f, 77.183f)
    };

    private readonly EncounterScriptLoadResult _loaded;
    private readonly EncounterModule _module;
    private readonly EncounterMechanicSink _sink = new();
    private readonly EncounterRunState _state = new();
    private readonly EncounterActor[] _actors = [Boss, Helper];

    public GhimlytMagitekSlashTests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var path = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "d15ghimlyt_dark", "scripts", "D15ghimlytDarkEncounterScript.cs");
        var cache = Path.Combine(AppContext.BaseDirectory, "script-cache", nameof(GhimlytMagitekSlashTests));
        _loaded = new EncounterScriptCompiler().CompileFromFile(path, cache);
        Assert.True(_loaded.Succeeded, _loaded.ErrorSummary);
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(_loaded.Script);
        var initial = new EncounterWorldView { NowSec = 23f, RunState = _state, Actors = _actors };
        _module = Assert.IsAssignableFrom<EncounterModule>(script.SyncActiveBoss(in initial));
    }

    public void Dispose() => _loaded.Dispose();

    [Fact]
    public void CloseCasterLeavesTheOpeningConeDuringTheCast()
    {
        Start(clockwise: true);
        var position = new Vector2(-178.230f, 68.192f);
        var result = Solve(position, 63.979f);
        Assert.True(result.MovePermittedNow);
        var first = Slash(14196u);
        Assert.True(first.SignedDistanceAt(position, 66.996f) < 0f);
        Assert.True(first.SignedDistanceAt(result.TargetPoint, 66.996f) > 0f);
    }

    [Fact]
    public void FarCasterPlansToLeaveTheSecondSectorBeforeTheFirstHit()
    {
        Start(clockwise: false);
        var result = Solve(FarPoint, 27f);
        Assert.True(result.PlanNeedsMove);
        var second = Slash(14671u);
        Assert.True(second.SignedDistanceAt(FarPoint, 30.632f) < 0f);
        Assert.True(second.SignedDistanceAt(result.TargetPoint, 30.632f) > 0f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SixFixedConesAdvanceOncePerHitEvenWithMultipleTargets(bool clockwise)
    {
        var opener = Start(clockwise);
        float[] hits = clockwise
            ? [66.996f, 69.275f, 70.408f, 71.566f, 72.789f, 73.929f]
            : [28.368f, 30.632f, 31.803f, 33.008f, 34.167f, 35.333f];
        float Facing(int step) => opener.RotationRad + (clockwise ? -step : step) * MathF.PI / 3f;

        Emit(clockwise ? 63.979f : 27f);
        var first = Slash(14196u);
        Assert.InRange(hits[0], first.StartSec, first.EndSec);
        CheckCone(first, Facing(0), hits[0]);
        Assert.Equal(2, _sink.FutureHazardCount);
        CheckCone(_sink.FutureHazards[0], Facing(1), hits[1]);
        CheckCone(_sink.FutureHazards[1], Facing(2), hits[2]);

        ResolveOpener(opener, hits[0]);
        var animation = new ActorCastInfo { ActionId = clockwise ? 14197u : 14670u };
        _module.DispatchEventCast(Boss, animation, hits[0] + 1.115f);
        for (var step = 1; step < hits.Length; step++)
        {
            Emit(hits[step] - 0.2f);
            CheckCone(Slash(14671u), Facing(step), hits[step]);
            Emit(hits[step] - 0.01f);
            var pending = Slash(14671u);
            Assert.InRange(hits[step], pending.StartSec, pending.EndSec);
            var source = Helper with { FacingRad = Facing(step) };
            var hit = new ActorCastInfo { ActionId = 14671u, RotationRad = source.FacingRad };
            _module.DispatchEventCast(source, hit with { TargetEntityId = 2001 }, hits[step]);
            _module.DispatchEventCast(source, hit with { TargetEntityId = 2002 }, hits[step]);
        }
        Emit(hits[^1] + 0.1f);
        Assert.True(_sink.Hazards.IsEmpty);
        Assert.True(_sink.FutureHazards.IsEmpty);
    }

    [Fact]
    public void GroundFireTakesOverTheForecastUntilItsOwnClearEvent()
    {
        ResolveOpener(Start(clockwise: false), 28.368f);
        Emit(28.6f);
        Assert.Single(Covering(Fire.PosXZ, 29.3f));
        Assert.Empty(Covering(FarPoint, 29.3f));

        _module.DispatchActorEState(Fire, 1, 29.210f);
        Emit(29.25f);
        Assert.Single(Covering(Fire.PosXZ, 29.3f));
        Emit(33.1f);
        Assert.Single(Covering(Fire.PosXZ, 33.1f));
        _module.DispatchActorEState(Fire, 4, 33.171f);
        Emit(33.2f);
        Assert.Empty(Covering(Fire.PosXZ, 33.2f));
    }

    [Fact]
    public void OtherSectorsDoNotCancelTheForecastAndMissingFireExpires()
    {
        ResolveOpener(Start(clockwise: false), 28.368f);
        var other = Fire with { EntityId = 9004, FacingRad = 0.524f, PositionYalms = new Vector3(-175.569f, 60f, 77.183f) };
        _module.DispatchActorEState(other, 1, 29.210f);
        Emit(29.25f);
        Assert.Single(Covering(Fire.PosXZ, 29.3f));
        Assert.Single(Covering(other.PosXZ, 29.3f));
        Emit(33.4f);
        Assert.Empty(Covering(Fire.PosXZ, 33.4f));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnmarkedOpenerPersistsUntilCancellationOrTimeout(bool cancel)
    {
        var cast = Clockwise with { StartSec = 74.103f, EndSec = 79.071f };
        _module.DispatchCastStarted(Boss, cast, cast.StartSec);
        Emit(75f);
        var first = Slash(14196u);
        Assert.InRange(79.052f, first.StartSec, first.EndSec);
        Assert.True(_sink.FutureHazards.IsEmpty);
        if (cancel)
            _module.DispatchCastCancelled(Boss, cast, 76f);
        Emit(cancel ? 76.1f : 81f);
        Assert.True(_sink.Hazards.IsEmpty);
        Assert.True(_sink.FutureHazards.IsEmpty);
    }

    private ActorCastInfo Start(bool clockwise)
    {
        var cast = clockwise ? Clockwise : Counterclockwise;
        if (clockwise)
            _module.DispatchEventIcon(Boss, 167u, Boss.EntityId, 62.043f);
        _module.DispatchCastStarted(Boss, cast, cast.StartSec);
        if (!clockwise)
        {
            Emit(23.46f);
            CheckCone(Slash(14196u), cast.RotationRad, 28.368f);
            Assert.True(_sink.FutureHazards.IsEmpty);
            _module.DispatchEventIcon(Boss, 168u, Boss.EntityId, 23.48f);
        }
        return cast;
    }

    private void ResolveOpener(ActorCastInfo cast, float now)
    {
        _module.DispatchEventCast(Boss, cast with { TargetEntityId = 1000 }, now);
        _module.DispatchEventCast(Boss, cast with { TargetEntityId = 2001 }, now);
        _module.DispatchCastFinished(Boss, cast, now + 0.016f);
    }

    private void Emit(float now)
    {
        var world = new EncounterWorldView { NowSec = now, RunState = _state, Actors = _actors, Arena = _module.CurrentBounds };
        _sink.BeginFrame(now);
        _module.Update(in world);
        _module.Emit(in world, _sink);
    }

    private SolverResult Solve(Vector2 position, float now)
    {
        Emit(now);
        var player = new SolverPlayerState { Position = position, MoveSpeedYalmsPerSec = 6f, EffectiveGcdSec = 2.44f };
        var merged = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
        var count = TacticalPlannerRuntime.CollectFutureHazards(_sink.FutureHazards, _sink.Hazards, now, merged);
        Assert.Equal(2, count);
        return new HybridAvoidanceSolver().Solve(new SolverWorkspace(), WalkableDomain.FromArena(_sink.ArenaBounds),
            _sink.Hazards, default(HardConstraintBuffer), default(CombatValueField), player, now,
            SolverConfig.CasterTurret, merged.AsSpan(0, count));
    }

    private HazardPrimitive Slash(uint actionId) => _sink.Hazards.ToArray()
        .Where((_, i) => _sink.HazardMeta[i].ActionId == actionId).MinBy(h => h.EndSec);

    private IEnumerable<HazardPrimitive> Covering(Vector2 point, float time) => _sink.Hazards.ToArray()
        .Where(h => h.StartSec <= time && time <= h.EndSec && h.SignedDistanceAt(point, time) < 0f);

    private static void CheckCone(HazardPrimitive hazard, float facing, float time)
    {
        var point = Boss.PosXZ + 10f * new Vector2(MathF.Sin(facing), MathF.Cos(facing));
        Assert.Equal(HazardKind.Cone, hazard.Kind);
        Assert.False(hazard.IsMovingOrRotating);
        Assert.InRange(hazard.EndSec, time - 0.15f, time + 0.15f);
        Assert.True(hazard.SignedDistanceAt(point, time) < 0f);
    }
}
