using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>轻量级 3（M3N）击退塔、碎颈臂连击与野蛮旋火回归测试。</summary>
public sealed class M3nBruteBomberTests : IDisposable
{
    private static readonly EncounterActor Boss = new()
    {
        EntityId = 100, DataId = 17090, IsHostile = true, IsTargetable = true,
        PositionYalms = new Vector3(99.992f, 0, 84.977f)
    };
    private static readonly EncounterActor Helper = new()
    {
        EntityId = 101, DataId = 9020, IsHostile = true, PositionYalms = new Vector3(100, 0, 85)
    };
    private EncounterActor[] _actors = [Boss, Helper];
    private readonly TemporaryDirectory _cache = new();
    private readonly EncounterScriptLoadResult _loaded;
    private readonly EncounterModule _module;
    private readonly EncounterHost _host;
    private readonly EncounterPerceptionPipeline _pipeline;
    private readonly CombatObjectiveBuilder _builder;
    private EncounterMechanicSink Sink => _pipeline.Sink;

    public M3nBruteBomberTests()
    {
        var path = Path.Combine(RepoPaths.FindRepoRoot(), "data", "packs", "_official", "duties", "m03nbrutebomber", "scripts", "M03nbrutebomberEncounterScript.cs");
        _loaded = new EncounterScriptCompiler().CompileFromFile(path, _cache.Path);
        Assert.True(_loaded.Succeeded, _loaded.ErrorSummary);
        _module = Assert.IsAssignableFrom<EncounterModule>(_loaded.Script);
        var config = new Configuration();
        config.Mechanics.Enabled = config.Mechanics.ControlMovement = true;
        _host = new EncounterHost(config);
        _pipeline = new EncounterPerceptionPipeline(config, _host, new AutoHazardSensor(new MockMemApiData()));
        _builder = new CombatObjectiveBuilder(config, _host);
    }

    public void Dispose()
    {
        _host.Dispose();
        _loaded.Dispose();
        _cache.Dispose();
    }

    [Theory]
    [InlineData(39644u, 39652u, 39654u)]
    [InlineData(39645u, 39652u, 39655u)]
    [InlineData(39646u, 39653u, 39655u)]
    [InlineData(39647u, 39653u, 39654u)]
    public void LariatTracksBothPassesAcrossVisualCancellationAndReversal(uint visual, uint first, uint second)
    {
        var helperFirst = first == 39652u;
        var opener = new ActorCastInfo
        {
            ActionId = visual, StartSec = 198.266f, EndSec = 204.322f, HasLocation = true,
            LocationXZ = new Vector2(99.992f, 114.977f), RotationRad = -MathF.PI
        };
        var down = opener with { ActionId = first, LocationXZ = new Vector2(first == 39653u ? 111.986f : 87.999f, 64.988f), RotationRad = 0f };
        StartPass(Helper, down, opener, helperFirst);
        Emit(198.717f);
        var returning = Assert.Single(Sink.FutureHazards.ToArray());
        CheckLariat(returning, second, 208.677f);

        _module.DispatchEventCast(Boss, opener, 203.105f);
        _module.DispatchCastCancelled(Boss, opener, 203.120f);
        Emit(203.279f);
        CheckLariat(Assert.Single(Sink.Hazards.ToArray()), first, 204.338f);
        Assert.Equal(first, Assert.Single(Sink.HazardMeta.ToArray()).ActionId);
        _module.DispatchEventCast(Helper, down, 204.338f);
        _module.DispatchCastFinished(Helper, down, 204.357f);
        Emit(204.8f);
        CheckLariat(Assert.Single(Sink.Hazards.ToArray()), second, 208.677f);
        Assert.True(Sink.FutureHazards.IsEmpty);

        var south = Helper with { PositionYalms = new Vector3(100, 0, 115) };
        var up = new ActorCastInfo
        {
            ActionId = second, StartSec = 205.59f, EndSec = visual == 39644u ? 209.2f : 208.655f,
            HasLocation = true, LocationXZ = new Vector2(second == 39654u ? 111.986f : 87.999f, 134.997f), RotationRad = -MathF.PI
        };
        var reversal = up with { ActionId = visual + 4u, LocationXZ = new Vector2(99.992f, 84.978f), EndSec = 208.655f };
        StartPass(south, up, reversal, helperFirst);
        Emit(205.814f);
        var hazard = Assert.Single(Sink.Hazards.ToArray());
        CheckLariat(hazard, second, up.EndSec);
        Assert.Equal(second, Assert.Single(Sink.HazardMeta.ToArray()).ActionId);
        Assert.True(Sink.FutureHazards.IsEmpty);
        var position = new Vector2(first == 39653u ? 93.364f : 106.155f, 98.25f);
        var player = new SolverPlayerState { Position = position, MoveSpeedYalmsPerSec = 6f, EffectiveGcdSec = 2.44f };
        var plan = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), WalkableDomain.FromArena(Sink.ArenaBounds),
            Sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None, player, 205.814f, SolverConfig.CasterTurret);
        Assert.Equal(visual is 39644u or 39646u, plan.PlanNeedsMove);
        Assert.True(hazard.SignedDistance(plan.TargetPoint) > 0f);
        _module.DispatchEventCast(south, up, up.EndSec);
        _module.DispatchCastFinished(south, up, up.EndSec + 0.016f);
        Emit(up.EndSec + 0.05f);
        Assert.True(Sink.Hazards.IsEmpty && Sink.FutureHazards.IsEmpty);
    }

    private void StartPass(EncounterActor helper, ActorCastInfo hit, ActorCastInfo visual, bool helperFirst)
    {
        if (helperFirst)
        {
            _module.DispatchCastStarted(helper, hit, hit.StartSec);
            _module.DispatchCastStarted(Boss, visual with { EndSec = visual.EndSec + 0.35f }, visual.StartSec + 0.03f);
        }
        else
        {
            _module.DispatchCastStarted(Boss, visual, visual.StartSec);
            _module.DispatchCastStarted(helper, hit, hit.StartSec);
        }
    }

    private static void CheckLariat(HazardPrimitive hazard, uint action, float end)
    {
        Assert.Equal(HazardKind.Rect, hazard.Kind);
        Assert.InRange(hazard.EndSec, end - 0.12f, end + 0.12f);
        Assert.InRange(hazard.StartSec, end - 0.49f, end - 0.21f);
        var edge = action is 39653u or 39654u ? 95f : 105f;
        var towardSafe = edge < 100f ? -1f : 1f;
        Assert.True(hazard.SignedDistance(new Vector2(edge + towardSafe, 86f)) > 0f);
        Assert.True(hazard.SignedDistance(new Vector2(edge - towardSafe, 114f)) < 0f);
    }

    [Fact]
    public void TowersFillAnOpenCornerThenCorrectAnUnsafeLaunchInsideTheOccupiedTower()
    {
        SpawnTowers();
        var initial = SolveTowers(79.216f, new(106.097f, 112.095f), new(100.175f, 95.903f), new(98.466f, 104.295f),
            new(103.197f, 107.317f), new(100.145f, 104.143f), new(101.274f, 104.051f), new(96.361f, 99.229f), new(105.584f, 104.585f));
        Assert.True(Sink.Knockbacks.IsEmpty);
        Assert.True(Vector2.Distance(initial, new Vector2(94f, 106f)) < 4f);
        var slots = Assert.Single(Sink.SlotAssignments.ToArray());
        Assert.InRange(slots.ResolveAtSec, 88.95f, 89.15f);
        foreach (var tower in new Vector2[] { new(94, 94), new(106, 94), new(94, 106), new(106, 106) })
        {
            var anchor = Assert.Single(Enumerable.Range(0, slots.SlotCount).Select(i => slots.Slots[i].AnchorXZ),
                p => Vector2.Distance(p, tower) < 4f);
            var launch = KnockbackPreImage.CreateRadial(tower, 22f, slots.ResolveAtSec);
            Assert.Equal(KnockbackLandingSafety.Safe,
                KnockbackPreImage.EvaluateLandingSafety(launch, anchor, Sink.ArenaBounds, [], 79.216f, out _, out _));
        }

        _module.DispatchMapEffect(new MapEffectEvent { Index = 5, State = 0x00200010u, ObservedAtSec = 85.243f });
        var unsafePoint = new Vector2(105.652f, 105.006f);
        var corrected = SolveTowers(87.859f, unsafePoint, new(99.768f, 95.883f), new(95.903f, 104.479f), new(105.638f, 95.994f),
            new(95.354f, 105.577f), new(104.753f, 104.875f), new(95.201f, 94.987f), new(104.814f, 104.997f));
        var kb = Assert.Single(Sink.Knockbacks.ToArray());
        Assert.True(kb.ImmuneCanNegate && kb.IsRadial);
        Assert.Equal(22f, kb.DistanceYalms);
        Assert.Equal(new Vector2(106, 106), kb.OriginXZ);
        Assert.InRange(kb.EndSec, 88.95f, 89.15f);
        Assert.True(Vector2.Distance(corrected, kb.OriginXZ) < 4f);
        Assert.Equal(KnockbackLandingSafety.OutOfBounds,
            KnockbackPreImage.EvaluateLandingSafety(kb, unsafePoint, Sink.ArenaBounds, [], 87.859f, out _, out _));
        Assert.Equal(KnockbackLandingSafety.Safe,
            KnockbackPreImage.EvaluateLandingSafety(kb, corrected, Sink.ArenaBounds, [], 87.859f, out _, out _));
    }

    [Fact]
    public void TowerReservationIgnoresBriefCrossingsAndReleasesWhenAllTowersAreCovered()
    {
        Vector2[] party = [new(106, 112), new(95, 95), new(105, 95), new(105, 105), new(95, 105)];
        Emit(78f, party);
        Assert.True(Sink.SlotAssignments.IsEmpty && Sink.Knockbacks.IsEmpty && !Sink.HasGoal);
        SpawnTowers();
        Emit(79.2f, party);
        Assert.True(Sink.SlotAssignments.IsEmpty && Sink.Knockbacks.IsEmpty && !Sink.HasGoal);

        var southwest = new Vector2(94, 106);
        party[4] = new(98.2f, 106);
        Assert.True(Vector2.Distance(SolveTowers(80f, party), southwest) < 4f);
        party[4] = new(97.8f, 106);
        Assert.True(Vector2.Distance(SolveTowers(80.2f, party), southwest) < 4f);
        party[4] = new(98.2f, 106);
        Assert.True(Vector2.Distance(SolveTowers(80.4f, party), southwest) < 4f);

        party[4] = new(95, 105);
        Emit(81.1f, party);
        Emit(82.1f, party);
        Assert.True(Sink.SlotAssignments.IsEmpty && Sink.Knockbacks.IsEmpty && !Sink.HasGoal);
    }

    [Theory]
    [InlineData(37811u)]
    [InlineData(37812u)]
    [InlineData(0u)]
    public void TowersClearOnResolutionOrTimeout(uint action)
    {
        SpawnTowers();
        Emit(87f, new Vector2(105.652f, 105.006f));
        Assert.Single(Sink.Knockbacks.ToArray());
        if (action != 0u)
            _module.DispatchEventCast(Helper with { PositionYalms = new Vector3(106, 0, 106) }, new ActorCastInfo { ActionId = action }, 89.047f);
        Emit(action == 0u ? 91f : 89.06f, new Vector2(105.652f, 105.006f));
        Assert.True(Sink.SlotAssignments.IsEmpty && Sink.Knockbacks.IsEmpty && !Sink.HasGoal);
    }

    [Theory]
    [InlineData(37841u, 168u, 1)]
    [InlineData(39746u, 167u, -1)]
    [InlineData(37840u, 0u, -1)]
    [InlineData(39747u, 0u, 1)]
    public void SpinPredictsEachConeAndKeepsTheWalkingPlayerSafeThroughAllEightHits(uint visual, uint icon, int direction)
    {
        var infernal = visual is 39746u or 39747u;
        float[] hits = infernal
            ? [262.199f, 263.257f, 264.217f, 265.189f, 266.195f, 267.168f, 268.195f, 269.173f]
            : [96.539f, 97.504f, 98.518f, 99.574f, 100.527f, 101.521f, 102.530f, 103.536f];
        var cast = StartSpin(visual, icon);
        var initial = cast.RotationRad;
        float Facing(int step) => initial + direction * step * MathF.PI / 4f;
        HazardPrimitive Prediction(int step) => Assert.Single(Sink.FutureHazards.ToArray(),
            h => h.Kind == HazardKind.Cone && MathF.Abs(h.EndSec - hits[step]) < 0.15f);

        var wave = infernal ? StartRain(257.192f, 110) : default;
        var position = infernal ? new Vector2(93.364f, 98.25f) : new Vector2(98.552f, 87.864f);
        var now = infernal ? 258.341f : 92.46f;
        Emit(now, position);
        if (visual == 37841u)
        {
            var third = Prediction(2);
            Assert.True(third.SignedDistanceAt(position, hits[2]) < 0f);
            AssertEscape(position, now, SpinCone(), Prediction(1), third);
        }

        void WalkTo(float time)
        {
            Assert.True(Sink.HasGoal && Sink.GoalIsMandatory);
            var delta = Sink.Goal.TargetPosition - position;
            position += delta * MathF.Min(1f, 6f * (time - now) / MathF.Max(0.001f, delta.Length()));
            now = time;
            Emit(now, position);
        }

        void CheckSafe(HazardPrimitive hazard)
        {
            Assert.True(Sink.HasGoal && Sink.GoalIsMandatory);
            Assert.True(hazard.SignedDistanceAt(Sink.Goal.TargetPosition, now) > 0f);
            Assert.True(hazard.SignedDistanceAt(position, now) > 0f);
        }

        _module.DispatchCastCancelled(_actors[0], cast with { ActionId = visual }, hits[0] - 0.6f);
        WalkTo(hits[0] - 0.5f);
        if (icon != 0u)
            Assert.Contains(icon, Sink.EngineOwnedHeadmarkerIds.ToArray());
        for (var i = 1; i <= 2; i++)
            CheckSpin(Prediction(i), Facing(i), hits[i]);

        for (var step = 0; step < hits.Length; step++)
        {
            var hit = hits[step];
            if (step > 0)
            {
                now = hits[step - 1] + 0.05f;
                Emit(now, position);
                CheckSpin(SpinCone(), Facing(step), hit);
                cast = cast with
                {
                    ActionId = infernal ? 39771u : 39769u, StartSec = hit - 0.5f, EndSec = hit - 0.03f,
                    RotationRad = Facing(step)
                };
                _module.DispatchEventCast(_actors[0], new ActorCastInfo { ActionId = infernal ? 39748u : 37842u }, hit - 0.55f);
                _module.DispatchCastStarted(_actors[1], cast, cast.StartSec);
            }

            if (infernal && step == 2)
                StartRain(263.948f, 120);
            if (infernal && step == 7)
            {
                WalkTo(268.854f);
                CheckSafe(ActiveRainCircle(now));
            }
            WalkTo(hit - 0.2f);
            CheckSpin(SpinCone(), Facing(step), hit);
            Assert.Contains(Sink.HazardMeta.ToArray(), m => m.ActionId == cast.ActionId);
            if (infernal && step == 2)
            {
                WalkTo(264.15f);
                CheckSafe(Rain(37838u, 264.159f));
            }
            WalkTo(hit);
            CheckSafe(SpinCone());
            if (infernal && step == 0)
            {
                CheckSafe(ActiveRainCircle(now));
                _module.DispatchCastFinished(wave, new ActorCastInfo { ActionId = 37837u }, hit);
            }
            if (infernal && step == 4)
                CheckSafe(Rain(37839u, 266.159f));
            if (icon != 0u)
            {
                _module.DispatchEventCast(_actors[1], cast with { TargetEntityId = 1 }, hit);
                _module.DispatchEventCast(_actors[1], cast with { TargetEntityId = 2 }, hit);
            }
            _module.DispatchCastFinished(_actors[1], cast, hit + 0.016f);
        }
        Emit(hits[^1] + 0.1f, position);
        AssertNoSpin();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SpinStopsAfterHelperCancellationOrTimeout(bool cancelled)
    {
        var cast = StartSpin(37841u, 168u, omitVisual: true);
        var position = new Vector2(98.552f, 87.864f);
        Emit(92f, position);
        Assert.True(Sink.HasGoal && Sink.GoalIsMandatory);
        CheckSpin(SpinCone(), cast.RotationRad, cast.EndSec);
        CheckSpin(Sink.FutureHazards[0], cast.RotationRad + MathF.PI / 4f, cast.EndSec + 1f);
        if (cancelled)
            _module.DispatchCastCancelled(_actors[1], cast, 93f);
        Emit(cancelled ? 93.1f : 108f, position);
        AssertNoSpin();
    }

    [Fact]
    public void SpinFollowUpWithoutDirectionOnlyWarnsAboutTheObservedCone()
    {
        var cast = new ActorCastInfo { ActionId = 39769u, StartSec = 97f, EndSec = 97.47f,
            RotationRad = 3f * MathF.PI / 4f, HasLocation = true, LocationXZ = new Vector2(99.992f) };
        _module.DispatchCastStarted(Helper, cast, cast.StartSec);
        Emit(97.014f, new Vector2(96.362f, 89.331f));
        CheckSpin(SpinCone(), cast.RotationRad, cast.EndSec);
        Assert.False(Sink.HasGoal);
        Assert.DoesNotContain(Sink.FutureHazards.ToArray(), h => h.Kind == HazardKind.Cone);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InfernalSpinWaitsOutsideForRainDamageOrTimeoutThenReachesTheInnerGap(bool damageReported)
    {
        var first = StartSpin(39746u, 167u);
        var wave = StartRain(257.192f, 110);
        var rain = new ActorCastInfo { ActionId = 37837u };
        Emit(262f, new Vector2(90f, 96f));
        _module.DispatchCastFinished(_actors[1], first, first.EndSec);
        _module.DispatchCastFinished(wave, rain, first.EndSec);
        Emit(262.30f, Sink.Goal.TargetPosition);
        var outside = Sink.Goal.TargetPosition;
        Assert.True(Sink.HasGoal && Vector2.Distance(outside, first.LocationXZ) > 8f);
        Assert.True(ActiveRainCircle(262.30f).SignedDistance(outside) > 0f);

        if (damageReported)
            _module.DispatchEventCast(wave, rain, 262.36f);
        var now = damageReported ? 262.39f : 262.7f;
        Emit(now, outside);
        Assert.DoesNotContain(Sink.Hazards.ToArray(), h => h.Kind == HazardKind.Circle);
        var inside = Sink.Goal.TargetPosition;
        Assert.True(Sink.HasGoal && Vector2.Distance(inside, first.LocationXZ) < 8f);
        Assert.True(Vector2.Distance(outside, inside) <= 6f * (Rain(37838u, 264.159f).EndSec - now));
    }

    [Fact]
    public void InfernalSpinOverlapsTheFirstExplosionAndBothRainWavesKeepTheirOwnRings()
    {
        var first = StartSpin(39746u, 167u);
        var wave = StartRain(257.192f, 110);
        var position = new Vector2(93.364f, 98.25f);
        Emit(258.341f, position);
        var circle = Rain(37837u, 262.159f);
        Assert.True(circle.SignedDistance(new Vector2(107.9f, 100f)) < 0f);
        Assert.True(circle.SignedDistance(new Vector2(108.1f, 100f)) > 0f);
        AssertEscape(position, 258.341f, circle, SpinCone());
        _module.DispatchCastFinished(_actors[1], first, 262.216f);
        _module.DispatchCastFinished(wave, new ActorCastInfo { ActionId = 37837u }, 262.216f);
        Emit(262.25f);

        StartRain(263.948f, 120);
        Emit(264f);
        CheckRing(Rain(37838u, 264.159f), 8f, 16f);
        CheckRing(Rain(37839u, 266.159f), 16f, 24f);
        _module.DispatchCastFinished(wave with { EntityId = 111 }, new ActorCastInfo { ActionId = 37838u }, 264.166f);
        _module.DispatchCastFinished(wave with { EntityId = 112 }, new ActorCastInfo { ActionId = 37839u }, 266.21f);
        Emit(266.25f);
        Assert.True(Rain(37837u, 268.915f).SignedDistance(new Vector2(100f)) < 0f);
        CheckRing(Rain(37838u, 270.915f), 8f, 16f);
        CheckRing(Rain(37839u, 272.915f), 16f, 24f);
    }

    private ActorCastInfo StartSpin(uint visual, uint icon, bool omitVisual = false)
    {
        _actors = [Boss with { PositionYalms = new Vector3(100, 0, 100) }, Helper with { PositionYalms = new Vector3(100, 0, 100) }];
        var infernal = visual is 39746u or 39747u;
        var cast = new ActorCastInfo
        {
            ActionId = infernal ? 39770u : 39768u, StartSec = infernal ? 257.192f : 91.533f,
            EndSec = infernal ? 262.159f : 96.5f, RotationRad = infernal ? MathF.PI : MathF.PI / 2f,
            LocationXZ = new Vector2(99.992f), HasLocation = true
        };
        if (icon != 0u)
            _module.DispatchEventIcon(_actors[0], icon, Boss.EntityId, cast.StartSec - 0.02f);
        var opener = cast with { ActionId = visual, EndSec = cast.EndSec - 0.6f };
        if (icon != 0u && !omitVisual)
            _module.DispatchCastStarted(_actors[0], opener, cast.StartSec);
        _module.DispatchCastStarted(_actors[1], cast, cast.StartSec);
        if (icon == 0u && !omitVisual)
            _module.DispatchCastStarted(_actors[0], opener, cast.StartSec + 0.02f);
        return cast;
    }

    private EncounterActor StartRain(float start, ulong source)
    {
        for (var i = 2; i >= 0; i--)
        {
            var cast = new ActorCastInfo { ActionId = 37837u + (uint)i, LocationXZ = new Vector2(99.992f),
                HasLocation = true, StartSec = start, EndSec = start + 4.967f + 2f * i };
            _module.DispatchCastStarted(_actors[1] with { EntityId = source + (ulong)i }, cast, start);
        }
        return _actors[1] with { EntityId = source };
    }

    private HazardPrimitive Rain(uint action, float end)
    {
        var index = Assert.Single(Enumerable.Range(0, Sink.Hazards.Length),
            i => Sink.HazardMeta[i].ActionId == action && MathF.Abs(Sink.Hazards[i].EndSec - end) < 0.1f);
        return Sink.Hazards[index];
    }

    private HazardPrimitive SpinCone() => Assert.Single(Sink.Hazards.ToArray(), h => h.Kind == HazardKind.Cone);

    private HazardPrimitive ActiveRainCircle(float now)
    {
        var index = Assert.Single(Enumerable.Range(0, Sink.Hazards.Length), i => Sink.Hazards[i].Kind == HazardKind.Circle);
        var circle = Sink.Hazards[index];
        Assert.Equal(37837u, Sink.HazardMeta[index].ActionId);
        Assert.Equal(8f, circle.Param1);
        Assert.True(circle.StartSec <= now && circle.EndSec > now);
        return circle;
    }

    private void AssertNoSpin()
    {
        Assert.False(Sink.HasGoal);
        Assert.DoesNotContain(Sink.Hazards.ToArray(), h => h.Kind == HazardKind.Cone);
        Assert.DoesNotContain(Sink.FutureHazards.ToArray(), h => h.Kind == HazardKind.Cone);
    }

    private static void CheckSpin(HazardPrimitive cone, float facing, float end)
    {
        Assert.Equal(HazardKind.Cone, cone.Kind);
        Assert.InRange(cone.EndSec, end - 0.15f, end + 0.15f);
        Assert.InRange(cone.Param1, 39.99f, 40.01f);
        Assert.InRange(cone.Param2, MathF.PI / 6f - 0.001f, MathF.PI / 6f + 0.001f);
        Assert.True(cone.SignedDistanceAt(new Vector2(100f) + 10f * HazardPrimitive.DirectionFromFacing(facing), end) < 0f);
    }

    private static void CheckRing(HazardPrimitive ring, float inner, float outer)
    {
        Assert.Equal(HazardKind.Donut, ring.Kind);
        Assert.Equal(inner, ring.Param2);
        Assert.Equal(outer, ring.Param1);
    }

    private void AssertEscape(Vector2 position, float now, params HazardPrimitive[] simultaneous)
    {
        var player = new SolverPlayerState { Position = position, MoveSpeedYalmsPerSec = 6f, EffectiveGcdSec = 2.44f };
        var future = new HazardPrimitive[TacticalInputSlot.MaxFutureHazards];
        var count = TacticalPlannerRuntime.CollectFutureHazards(Sink.FutureHazards, Sink.Hazards, now, future);
        Assert.True(Sink.HasGoal && Sink.GoalIsMandatory);
        var goal = HardConstraintBuffer.FromGoal(Sink.Goal, HardConstraintPriority.Critical);
        var plan = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), WalkableDomain.FromArena(Sink.ArenaBounds),
            Sink.Hazards, goal, CombatValueField.None, player, now, SolverConfig.CasterTurret, future.AsSpan(0, count));
        Assert.True(plan.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
        Assert.All(simultaneous, h => Assert.True(h.SignedDistanceAt(plan.TargetPoint, h.EndSec) > 0f));
    }

    private void SpawnTowers()
    {
        for (byte i = 1; i <= 8; i++)
            _module.DispatchMapEffect(new MapEffectEvent { Index = i, State = i <= 4 ? 0x00020004u : 0x00020001u, ObservedAtSec = 78.946f });
    }

    private Vector2 SolveTowers(float now, params Vector2[] positions)
    {
        var party = Emit(now, positions);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader((long)(now * 1000), 1229u, 1UL),
            Player = new PlayerSnapshot { ObjectId = 1, JobId = JobId.BlackMage, Role = JobRole.MagicDps,
                PartyPosition = PartyPosition.D4, PositionYalms = party[0].PositionYalms, InCombat = true },
            Party = party.Select(p => new PartyMemberSnapshot { ObjectId = p.EntityId, Slot = (byte)(p.PartySlot + 1),
                PositionYalms = p.PositionYalms, IsDead = false }).ToArray()
        };
        var perception = new PerceptionFrameSnapshot
        {
            InCombat = true, ControlMovement = true, PlayerXZ = positions[0], PlayerPos3D = party[0].PositionYalms,
            NowMs = frame.Header.SampledAtMs, NowSec = now, Arena = Sink.ArenaBounds,
            Domain = WalkableDomain.FromArena(Sink.ArenaBounds), PartyRoster = PartyPositionResolver.ResolveDeterministic(frame)
        };
        var objective = _builder.Build(frame, _pipeline, perception, false, false, true, default);
        Assert.True(objective.GoalIsMandatory);
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), perception.Domain, _builder.ResolvedHazards,
            objective.HardConstraints, objective.SolverCombatValue, objective.PlayerState, now, SolverConfig.CasterTurret);
        Assert.True(result.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
        return result.TargetPoint;
    }

    private EncounterActor[] Emit(float now, params Vector2[] positions)
    {
        var party = positions.Select((p, i) => new EncounterActor
        {
            EntityId = (ulong)i + 1, PartySlot = i, IsPlayer = true, PositionYalms = new Vector3(p.X, 0, p.Y)
        }).ToArray();
        var world = new EncounterWorldView
        {
            NowSec = now, PrimaryBoss = _actors[0], HasPrimaryBoss = true, Actors = _actors,
            Party = party, Player = party.FirstOrDefault(), PlayerSlot = 0, RunState = _module.RunState, Arena = _module.CurrentBounds
        };
        Sink.BeginFrame(now);
        _module.Update(in world);
        _module.Emit(in world, Sink);
        return party;
    }
}
