using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>炼净之狱二层（P6N）赫革摩涅旋转扇形、地板交换与寄生朝向回归测试。</summary>
public sealed class P6nHegemoneTests : IDisposable
{
    private static readonly EncounterActor Boss = new()
    {
        EntityId = 9001, DataId = 0x3A35, IsTargetable = true, IsHostile = true,
        PositionYalms = new Vector3(100, 0, 100)
    };
    private static readonly EncounterActor Front = Boss with { EntityId = 9002, DataId = 9020, IsTargetable = false, FacingRad = -0.024f };
    private static readonly EncounterActor Back = Front with { EntityId = 9003 };
    private static readonly float[] Hits = [151.655f, 153.240f, 154.832f, 156.353f, 157.941f, 159.564f, 161.087f, 162.666f];
    private static readonly ActorCastInfo Cells = new()
    {
        ActionId = 31252, StartSec = 146.665f, EndSec = 151.635f, RotationRad = -0.024f,
        HasLocation = true, LocationXZ = new Vector2(99.992f)
    };
    private static readonly ActorCastInfo Claw = Cells with { ActionId = 31253, RotationRad = 3.117f };
    private static readonly EncounterActor Player = new()
    {
        EntityId = 100, IsPlayer = true, IsTargetable = true, CurrentHp = 100, FacingRad = 2.004f,
        PositionYalms = new Vector3(94.349f, 0, 115.202f)
    };
    private static readonly EncounterStatus Infection = new() { StatusId = 3314, TargetEntityId = 100, RemainingSec = 0.25f };
    private static readonly EncounterActor InfectedAlly = Player with
    {
        EntityId = 101, PartySlot = 1, PositionYalms = new Vector3(108, 0, 112.8f), FacingRad = 0.13f
    };
    private static readonly ActorCastInfo Ashes = new() { ActionId = 30815, StartSec = 206f, EndSec = 213.989f, TargetEntityId = 101 };
    private readonly EncounterScriptLoadResult _loaded;
    private readonly EncounterModule _module;
    private readonly EncounterMechanicSink _sink = new();
    private readonly EncounterRunState _state = new();
    private readonly SolverWorkspace _workspace = new();
    private readonly HybridAvoidanceSolver _solver = new();
    private readonly EncounterActor[] _actors =
    [
        Boss, Front, Back,
        Quadrant(9010, 90, 90), Quadrant(9011, 110, 90), Quadrant(9012, 90, 110), Quadrant(9013, 110, 110)
    ];

    public P6nHegemoneTests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var path = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "scripts", "p6nhegemone", "P6nhegemoneEncounterScript.cs");
        var cache = Path.Combine(AppContext.BaseDirectory, "script-cache", nameof(P6nHegemoneTests));
        _loaded = new EncounterScriptCompiler().CompileFromFile(path, cache);
        Assert.True(_loaded.Succeeded, _loaded.ErrorSummary);
        _module = Assert.IsAssignableFrom<EncounterModule>(_loaded.Script);
    }

    public void Dispose() => _loaded.Dispose();

    [Theory]
    [InlineData(168u, 1)]
    [InlineData(167u, -1)]
    public void StropheAdvancesOncePerPairForEightHits(uint icon, int direction)
    {
        StartStrophe(icon);
        for (var i = 0; i < Hits.Length; ++i)
        {
            Emit(Hits[i] - 0.05f);
            var facing = Cells.RotationRad + direction * i * MathF.PI / 4;
            CheckCone(i == 0 ? 31252u : 31254u, facing, Hits[i]);
            CheckCone(i == 0 ? 31253u : 31255u, facing + MathF.PI, Hits[i]);
            if (i == 0)
            {
                CheckCone(31254, facing + direction * MathF.PI / 4, Hits[1]);
                Assert.Contains(_sink.FutureHazards.ToArray(), h => h.SignedDistance(Along(facing + direction * MathF.PI / 2)) < 0
                    && MathF.Abs(h.EndSec - Hits[2]) < 0.2f);
            }
            ResolvePair(i, direction);
        }
        Emit(162.8f);
        Assert.True(_sink.Hazards.IsEmpty);
        Assert.True(_sink.FutureHazards.IsEmpty);
    }

    [Fact]
    public void CasterCanWalkThroughTheFullRotationFromTheRecordedOpeningPosition()
    {
        StartStrophe(168);
        var position = new Vector2(99.567f, 117.869f);
        var now = 147.715f;
        for (var wave = 0; wave < Hits.Length; ++wave)
        {
            while (now < Hits[wave])
            {
                Emit(now, position);
                var next = MathF.Min(Hits[wave], now + 0.1f);
                var plan = Solve(position, now);
                if (plan.MovePermittedNow)
                    position = Walk(position, plan.NextWaypoint, next - now);
                now = next;
            }
            var facing = Cells.RotationRad + wave * MathF.PI / 4;
            var radial = Vector2.Normalize(position - Boss.PosXZ);
            var axis = new Vector2(MathF.Sin(facing), MathF.Cos(facing));
            Assert.True(MathF.Abs(Vector2.Dot(axis, radial)) < MathF.Cos(MathF.PI / 8), $"Hit {wave + 1} at {position}");
            ResolvePair(wave, 1);
        }
    }

    [Theory]
    [InlineData(1, 107.077f, 114.556f, 31254u)]
    [InlineData(3, 95.816f, 108.757f, 31255u)]
    [InlineData(4, 95.789f, 112.990f, 31255u)]
    public void CasterCanEscapeTheRecordedHits(int wave, float x, float z, uint actionId)
    {
        StartStrophe(168);
        for (var i = 0; i < wave; ++i)
            ResolvePair(i, 1);
        var position = new Vector2(x, z);
        var now = Hits[wave - 1] + 0.1f;
        Emit(now, position);
        var incoming = Hazard(actionId);
        Assert.True(incoming.SignedDistance(position) < 0);
        var result = Solve(position, now);
        Assert.True(result.MovePermittedNow);
        Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
        var atHit = Walk(position, result.NextWaypoint, Hits[wave] - now);
        Assert.True(incoming.SignedDistance(atHit) > 0f);
        Assert.All(_sink.Hazards.ToArray().Where(h => MathF.Abs(h.EndSec - Hits[wave]) < 0.2f),
            h => Assert.True(h.SignedDistance(atHit) > 0f));
    }

    private static Vector2 Walk(Vector2 from, Vector2 to, float seconds) =>
        Vector2.Distance(from, to) <= seconds * 6f ? to : from + Vector2.Normalize(to - from) * (seconds * 6f);

    [Theory]
    [InlineData(0u, 1)]
    [InlineData(168u, 2)]
    public void StropheRecoversTheNextPairFromTheObservedHelperFacing(uint icon, int observedWave)
    {
        StartStrophe(icon);
        ResolvePair(0, 1);
        Emit(Hits[1] - 0.2f);
        if (icon == 0)
            Assert.True(_sink.Hazards.IsEmpty);
        Emit(Hits[observedWave] - 0.01f);
        ResolvePair(observedWave, 1);
        var wave = observedWave + 1;
        Emit(Hits[observedWave] + 0.1f);
        var facing = Cells.RotationRad + wave * MathF.PI / 4;
        CheckCone(31254, facing, Hits[wave]);
        CheckCone(31255, facing + MathF.PI, Hits[wave]);
        for (; wave < Hits.Length; ++wave)
            ResolvePair(wave, 1);
        Emit(162.8f);
        Assert.True(_sink.Hazards.IsEmpty);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnmarkedOpenerDoesNotGuessDirectionOrPersistAfterCancellationOrTimeout(bool cancel)
    {
        StartStrophe(0);
        Emit(149f);
        CheckCone(31252, Cells.RotationRad, Hits[0]);
        CheckCone(31253, Claw.RotationRad, Hits[0]);
        Assert.DoesNotContain(_sink.HazardMeta.ToArray(), h => h.ActionId is 31254 or 31255);
        Assert.True(_sink.FutureHazards.IsEmpty);
        if (cancel)
        {
            _module.DispatchCastCancelled(Front, Cells, 150);
            _module.DispatchCastCancelled(Back, Claw, 150);
            _module.DispatchCastCancelled(Boss, Cells with { ActionId = 31249 }, 150);
        }
        Emit(cancel ? 150.1f : 166f);
        Assert.True(_sink.Hazards.IsEmpty);
        Assert.True(_sink.FutureHazards.IsEmpty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PolyominoidWarnsBeforeTheShortCastAndTracksOverlappingChoros(bool withChoros)
    {
        var time = withChoros ? 125.911f : 13.913f;
        var impact = withChoros ? 138.190f : 22.004f;
        ShowMarkers(time, sigma: false);
        if (withChoros)
        {
            var dance = Cells with { ActionId = 30809, StartSec = 132.536f, EndSec = 137.506f, RotationRad = 0 };
            _module.DispatchCastStarted(Front, dance, dance.StartSec);
            _module.DispatchCastStarted(Back, dance with { RotationRad = MathF.PI }, dance.StartSec);
        }
        Emit(impact - 3f);
        CheckGrid(["X..X", ".XX.", "X..X", ".XX."], impact);
        for (byte index = 1; index <= 4; ++index)
            MapEffect(index, 0x80004, impact - 1.04f);
        Emit(impact - 1.01f);
        CheckGrid(["X..X", ".XX.", "X..X", ".XX."], impact);
        _module.DispatchCastStarted(Front, TileCast with { EndSec = impact, StartSec = impact - 0.95f }, impact - 0.95f);
        Emit(impact - 0.9f);
        CheckGrid(["X..X", ".XX.", "X..X", ".XX."], impact);
        Emit(impact + 3f);
        Assert.DoesNotContain(_sink.HazardMeta.ToArray(), h => h.ActionId == 30805);
    }

    [Fact]
    public void SigmaPredictsBothExchangesAndDoesNotSwapTheFinalMarkersAgain()
    {
        ShowMarkers(254.544f, sigma: true);
        for (var i = 3; i < 5; ++i)
            _module.DispatchTethered(_actors[i], new ActorTetherEvent { TetherId = 207, TargetEntityId = _actors[i + 2].EntityId }, 254.544f);
        Emit(258f);
        string[] expected = [".X.X", "X.X.", "X.X.", ".X.X"];
        CheckGrid(expected, 264.516f);
        for (byte index = 1; index <= 4; ++index)
            MapEffect(index, index <= 2 ? 0x800020u : 0x100001u, 262.577f);
        _module.DispatchUntethered(_actors[3], default, 262.577f);
        _module.DispatchUntethered(_actors[4], default, 262.577f);
        Emit(263f);
        CheckGrid(expected, 264.516f);
        _module.DispatchEventCast(Front, new ActorCastInfo { ActionId = 30805 }, 264.516f);
        Emit(264.6f);
        Assert.True(_sink.Hazards.IsEmpty);
    }

    private static readonly ActorCastInfo TileCast = new()
    {
        ActionId = 30805, StartSec = 21.058f, EndSec = 22.018f, HasLocation = true,
        LocationXZ = new Vector2(84.978f, 99.992f)
    };

    [Fact]
    public void PolyominousDarkUsesTheRealCellWhenMarkersAreMissing()
    {
        var caster = Front with { PositionYalms = new Vector3(85, 0, 105) };
        _module.DispatchCastStarted(caster, TileCast, TileCast.StartSec);
        Emit(21.3f);
        var cell = Hazard(30805);
        Assert.InRange(22.004f, cell.StartSec, cell.EndSec);
        Assert.True(cell.SignedDistance(new Vector2(89, 109)) < 0);
        Assert.True(cell.SignedDistance(new Vector2(85, 99)) > 0);
        _module.DispatchCastFinished(caster, TileCast, 22.004f);
        _module.DispatchEventCast(caster, TileCast, 22.004f);
        Emit(22.1f);
        Assert.True(_sink.Hazards.IsEmpty);
    }

    [Theory]
    [InlineData(9.973f)]
    [InlineData(19.970f)]
    public void TransmissionMovesTheCasterToTheEdgeBeforeLosingControl(float duration)
    {
        var start = 189.077f;
        var position = new Vector2(101, 103);
        _module.DispatchTethered(Player, new ActorTetherEvent { TetherId = 208, TargetEntityId = Boss.EntityId }, 182.12f);
        Emit(start, position, [Infection with { RemainingSec = duration }]);
        Assert.False(_sink.HasGoal);
        Assert.True(_sink.Hazards.IsEmpty);
        Assert.Contains(208u, _sink.EngineOwnedTetherIds.ToArray());

        var now = start + duration - 5f;
        _module.DispatchEventIcon(Player, 354, Player.EntityId, now - 0.35f);
        Emit(now, position, [Infection with { RemainingSec = 5f }]);
        Assert.Contains(354u, _sink.EngineOwnedHeadmarkerIds.ToArray());
        Assert.True(_sink.Hazards.IsEmpty);
        Assert.False(_sink.SuppressTargetFacingActions);
        Assert.True(_sink.HasGoal);
        Assert.True(_sink.GoalDeadlineSec < start + duration);
        var result = Solve(position, now);
        Assert.True(result.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
        Assert.True(Vector2.Distance(result.TargetPoint, Boss.PosXZ) > 17.5f);
        Assert.True(Vector2.Distance(position, result.TargetPoint) / 6f < _sink.GoalDeadlineSec - now);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TransmissionFacesOutAndKeepsPartyMembersOutOfTheCone(bool allyDirectlyOutside)
    {
        var outward = Vector2.Normalize(Player.PosXZ - Boss.PosXZ);
        var party = new[]
        {
            Player,
            Player with { EntityId = 101, PartySlot = 1, PositionYalms = new Vector3(105.821f, 0, 119.585f) },
            Player with { EntityId = 102, PartySlot = 2, PositionYalms = new Vector3(89.464f, 0, 117.601f) },
            Player with { EntityId = 103, PartySlot = 3, PositionYalms = new Vector3(101.305f, 0, 109.636f) }
        };
        var current = Player.FacingRad;
        if (allyDirectlyOutside)
        {
            party[3] = party[3] with { PositionYalms = Player.PositionYalms + new Vector3(outward.X, 0, outward.Y) * 3f };
            current = MathF.Atan2(outward.X, outward.Y);
        }
        Emit(198.86f, Player.PosXZ, [Infection], party);
        Assert.True(_sink.SuppressTargetFacingActions);
        Assert.True(SyncRealtimeGuard.TrySolveMinimumSafeFacing(current, 198.86f, LatencyBudgetModel.Default,
            _sink.ForbiddenFacingArcs, [], out var safe));
        var direction = new Vector2(MathF.Sin(safe), MathF.Cos(safe));
        Assert.True(Vector2.Dot(outward, direction) > 0);
        foreach (var ally in party.Skip(1))
            Assert.True(Vector2.Dot(Vector2.Normalize(ally.PosXZ - Player.PosXZ), direction) < MathF.Cos(MathF.PI / 12));
    }

    [Fact]
    public void TransmissionReleasesControlWhenOnlyAnotherPlayerIsInfectedOrTheStatusEnds()
    {
        Emit(198.86f, Player.PosXZ, [Infection]);
        Assert.True(_sink.ForbiddenDirectionsActive);
        Emit(199.113f, Player.PosXZ, [Infection, Infection with { StatusId = 3316, RemainingSec = 4.97f }]);
        AssertReleased();
        Emit(204.3f, Player.PosXZ, [Infection with { TargetEntityId = 101 }]);
        AssertReleased();
        Emit(205f, Player.PosXZ, [Infection with { StatusId = 3322 }]);
        AssertReleased();
        Emit(206f, Player.PosXZ);
        AssertReleased();
    }

    [Fact]
    public void TransmissionForecastsAnAllysSprayOnlyInTheLastThreeSecondsBeforeStun()
    {
        var infection = Infection with { TargetEntityId = InfectedAlly.EntityId, RemainingSec = 3.1f };
        Emit(95.1f, Player.PosXZ, [infection], [Player, InfectedAlly]);
        Assert.True(_sink.Hazards.IsEmpty);
        Emit(95.2f, Player.PosXZ, [infection with { RemainingSec = 3f }], [Player, InfectedAlly]);
        AssertReleased();
        var cone = Assert.Single(_sink.Hazards.ToArray());
        Assert.Equal(31213u, Assert.Single(_sink.HazardMeta.ToArray()).ActionId);
        Assert.InRange(cone.EndSec, 103f, 103.2f);
        Vector2 Point(float offset, float distance) =>
            InfectedAlly.PosXZ + MechanicsMath.DirectionFromFacing(InfectedAlly.FacingRad + offset) * distance;
        Assert.True(cone.SignedDistance(Point(0.25f, 59)) < 0);
        Assert.True(cone.SignedDistance(Point(-0.27f, 10)) > 0);
        Assert.True(cone.SignedDistance(Point(0, 61)) > 0);
        var stun = infection with { StatusId = 3316, RemainingSec = 4.97f };
        Emit(98.2f, Player.PosXZ, [infection with { RemainingSec = 0.01f }, stun], [Player, InfectedAlly]);
        Assert.Single(_sink.Hazards.ToArray());
        Emit(98.4f, Player.PosXZ, party: [Player, InfectedAlly]);
        Assert.True(_sink.Hazards.IsEmpty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CasterClearsTheAllySprayOrDarkAshesBeforeLosingControl(bool spread)
    {
        var now = spread ? 208f : 96.5f;
        var stunAt = spread ? 209.095f : 98.2f;
        var position = spread ? new Vector2(110.2f, 116.2f) : new Vector2(108.47f, 115.93f);
        var ally = InfectedAlly;
        var self = Player with { PositionYalms = new Vector3(position.X, 0, position.Y) };
        if (spread)
        {
            _module.DispatchCastStarted(Front, Ashes, Ashes.StartSec);
            Emit(207.72f, position, [Infection with { RemainingSec = stunAt - 207.72f }],
                [self, ally with { PositionYalms = new Vector3(103.252f, 0, 115.242f) }]);
            ally = ally with { PositionYalms = new Vector3(105, 0, 115.2f) };
        }
        void Sample(float time)
        {
            var local = Infection with { RemainingSec = stunAt - time };
            self = self with { PositionYalms = new Vector3(position.X, 0, position.Y) };
            Emit(time, position, spread ? [local] : [local, local with { TargetEntityId = ally.EntityId }], [self, ally]);
        }
        var start = now;
        var stopAt = stunAt - 0.5f;
        while (now < stopAt)
        {
            Sample(now);
            var result = Solve(position, now);
            if (now == start)
            {
                var threat = Hazard(spread ? 30815u : 31213u);
                Assert.True(threat.EndSec <= stunAt);
                Assert.True(threat.SignedDistance(position) < 0);
                Assert.True(result.PlanNeedsMove);
                Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
            }
            var next = MathF.Min(stopAt, now + 0.1f);
            if (result.MovePermittedNow && !_sink.SuppressTargetFacingActions)
                position = Walk(position, result.NextWaypoint, next - now);
            now = next;
        }
        Sample(stopAt + 0.01f);
        Assert.True(_sink.SuppressTargetFacingActions);
        if (spread)
            Assert.True(Vector2.Distance(position, ally.PosXZ) > 6.5f);
        else
            Assert.True(Vector2.Dot(Vector2.Normalize(position - ally.PosXZ), MechanicsMath.DirectionFromFacing(ally.FacingRad))
                < MathF.Cos(MathF.PI / 12));
    }

    [Fact]
    public void DarkAshesKeepsItsNormalTimingIfControlReturnsBeforeTheSpread()
    {
        _module.DispatchCastStarted(Front, Ashes, Ashes.StartSec);
        Emit(207f, Player.PosXZ, [Infection with { RemainingSec = 1.2f }], [Player, InfectedAlly]);
        Assert.Equal(Ashes.EndSec, Assert.Single(_sink.Hazards.ToArray()).EndSec);
        _module.DispatchCastCancelled(Front, Ashes, 207.1f);
        Emit(207.2f, Player.PosXZ, [Infection with { RemainingSec = 2f }], [Player, InfectedAlly]);
        Assert.True(_sink.Hazards.IsEmpty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReekHavocReplacesTheStunnedAllyForecastAndSkipsThePlayersOwnSpray(bool adjacent)
    {
        var self = Player with { FacingRad = 0.443f };
        var ally = Player with
        {
            EntityId = 101, PartySlot = 1, FacingRad = 0.114f,
            PositionYalms = adjacent ? Player.PositionYalms + new Vector3(0.2f, 0, 0) : new Vector3(105.821f, 0, 119.585f)
        };
        var stun = Infection with { StatusId = 3316, RemainingSec = 4.97f };
        Emit(199.113f, self.PosXZ, [stun, stun with { TargetEntityId = ally.EntityId }], [self, ally]);
        var forecast = Assert.Single(_sink.Hazards.ToArray());
        Assert.True(forecast.SignedDistance(ally.PosXZ + new Vector2(0, 10)) < 0);
        Assert.InRange(forecast.EndSec, 203.85f, 204.1f);
        var cast = new ActorCastInfo
        {
            ActionId = 31213, StartSec = 200.569f, EndSec = 203.940f, HasLocation = true,
            LocationXZ = ally.PosXZ, RotationRad = ally.FacingRad
        };
        var own = cast with { LocationXZ = new Vector2(94.347f, 115.19f), RotationRad = self.FacingRad };
        _module.DispatchCastStarted(Front, cast, cast.StartSec);
        _module.DispatchCastStarted(Back, own, own.StartSec);
        stun = stun with { RemainingSec = 3.3f };
        Emit(200.8f, self.PosXZ, [stun, stun with { TargetEntityId = ally.EntityId }], [self, ally]);
        var actual = Assert.Single(_sink.Hazards.ToArray());
        Assert.Equal(ally.PosXZ, actual.Origin);
        Assert.Equal(cast.EndSec, actual.EndSec);
        _module.DispatchEventCast(Front, cast, 203.965f);
        _module.DispatchEventCast(Back, own, 203.965f);
        Emit(204f, self.PosXZ, [stun with { TargetEntityId = ally.EntityId, RemainingSec = 0.1f }], [self, ally]);
        Assert.True(_sink.Hazards.IsEmpty);
    }

    private void AssertReleased()
    {
        Assert.False(_sink.HasGoal);
        Assert.True(_sink.ForbiddenFacingArcs.IsEmpty);
        Assert.False(_sink.SuppressTargetFacingActions);
    }

    private static EncounterActor Quadrant(ulong id, float x, float z) =>
        new() { EntityId = id, DataId = 0x3AD9, PositionYalms = new Vector3(x, 0, z) };

    private void ShowMarkers(float time, bool sigma)
    {
        var cast = new ActorCastInfo { ActionId = sigma ? 30806u : 30803u, StartSec = time - 5.8f, EndSec = time - 1.8f };
        _module.DispatchCastStarted(Boss, cast, cast.StartSec);
        _module.DispatchCastFinished(Boss, cast, cast.EndSec);
        MapEffect(0, 0x20001, time - 0.93f);
        for (byte index = 1; index <= 4; ++index)
        {
            var diagonal = sigma ? index <= 2 : index is 1 or 3;
            MapEffect(index, diagonal ? 0x20001u : 0x400020u, time);
        }
    }

    private void MapEffect(byte index, uint state, float time) =>
        _module.DispatchMapEffect(new MapEffectEvent { Index = index, State = state, ObservedAtSec = time });

    private void CheckGrid(string[] rows, float impact)
    {
        var tiles = _sink.Hazards.ToArray().Where((_, i) => _sink.HazardMeta[i].ActionId == 30805).ToArray();
        Assert.All(tiles, h => Assert.InRange(h.EndSec, impact - 0.15f, impact + 0.15f));
        for (var z = 0; z < 4; ++z)
        for (var x = 0; x < 4; ++x)
        {
            var center = new Vector2(85 + x * 10, 85 + z * 10);
            var covered = tiles.Where(h => h.SignedDistance(center) < 0);
            if (rows[z][x] == 'X')
                Assert.Single(covered);
            else
                Assert.Empty(covered);
        }
    }

    private void StartStrophe(uint icon)
    {
        if (icon == 168)
            _module.DispatchEventIcon(Boss, icon, Boss.EntityId, 146.65f);
        _module.DispatchCastStarted(Front, Cells, Cells.StartSec);
        _module.DispatchCastStarted(Back, Claw, Claw.StartSec);
        _module.DispatchCastStarted(Boss, Cells with { ActionId = 31249 }, Cells.StartSec);
        if (icon == 167)
            _module.DispatchEventIcon(Boss, icon, Boss.EntityId, 146.68f);
    }

    private void ResolvePair(int wave, int direction)
    {
        var time = Hits[wave];
        var facing = Cells.RotationRad + direction * wave * MathF.PI / 4;
        // Both helpers report the same actor facing on impact, even for the rear cone.
        var hit = new ActorCastInfo { RotationRad = facing, TargetEntityId = 100, HasLocation = true };
        _module.DispatchEventCast(Boss, hit with { ActionId = wave == 0 ? 31249u : 31251u }, time);
        var rear = hit with { ActionId = wave == 0 ? 31253u : 31255u };
        _module.DispatchEventCast(Back with { FacingRad = facing }, rear, time);
        _module.DispatchEventCast(Back with { FacingRad = facing }, rear with { TargetEntityId = 101 }, time);
        _module.DispatchEventCast(Front with { FacingRad = facing }, hit with { ActionId = wave == 0 ? 31252u : 31254u }, time);
        if (wave == 0)
        {
            _module.DispatchCastFinished(Front, Cells, 151.669f);
            _module.DispatchCastFinished(Back, Claw, 151.669f);
            _module.DispatchCastFinished(Boss, Cells with { ActionId = 31249 }, 151.669f);
        }
    }

    private static Vector2 Along(float angle) => Boss.PosXZ + new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * 15f;

    private void CheckCone(uint actionId, float facing, float hit)
    {
        var cone = Hazard(actionId);
        Assert.Equal(HazardKind.Cone, cone.Kind);
        Assert.InRange(cone.EndSec, hit - 0.15f, hit + 0.15f);
        Assert.True(cone.SignedDistance(Along(facing + 0.36f)) < 0);
        Assert.True(cone.SignedDistance(Along(facing - 0.42f)) > 0);
    }

    private HazardPrimitive Hazard(uint actionId) => _sink.Hazards.ToArray()
        .Where((_, i) => _sink.HazardMeta[i].ActionId == actionId).MinBy(h => h.EndSec);

    private void Emit(float now, Vector2 position = default, ReadOnlySpan<EncounterStatus> statuses = default,
        ReadOnlySpan<EncounterActor> party = default)
    {
        var world = new EncounterWorldView
        {
            NowSec = now, RunState = _state, Actors = _actors, Arena = _module.CurrentBounds,
            HasPrimaryBoss = true, PrimaryBoss = Boss, Statuses = statuses, Party = party,
            Player = party.IsEmpty ? Player with { PositionYalms = new Vector3(position.X, 0, position.Y) } : party[0]
        };
        _sink.BeginFrame(now);
        _module.Update(in world);
        _module.Emit(in world, _sink);
    }

    private SolverResult Solve(Vector2 position, float now)
    {
        var player = new SolverPlayerState { Position = position, MoveSpeedYalmsPerSec = 6f, EffectiveGcdSec = 2.44f };
        var merged = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
        var count = TacticalPlannerRuntime.CollectFutureHazards(_sink.FutureHazards, _sink.Hazards, now, merged);
        return _solver.Solve(_workspace, WalkableDomain.FromArena(_sink.ArenaBounds),
            _sink.Hazards, HardConstraintBuffer.FromGoal(_sink.Goal), CombatValueField.None, player, now, SolverConfig.CasterTurret,
            merged.AsSpan(0, count));
    }
}
