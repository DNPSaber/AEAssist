using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>圆桌骑士歼灭战（普通）机制脚本回归测试。</summary>
public sealed class ThordanAvoidanceTests : IDisposable
{
    private readonly TemporaryDirectory _cache = new();
    private readonly EncounterScriptLoadResult _loaded;
    private readonly EncounterModule _module;
    private readonly EncounterMechanicSink _sink = new();
    private static readonly Vector2[] Towers = [new(6.973f, -7.523f), new(8.774f, -3.311f), new(17.197f, -11.704f)];

    public ThordanAvoidanceTests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var file = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "t03thordan", "scripts", "T03thordanEncounterScript.cs");
        _loaded = new EncounterScriptCompiler().CompileFromFiles([file], _cache.Path);
        Assert.True(_loaded.Succeeded, _loaded.ErrorSummary);
        _module = Assert.IsAssignableFrom<EncounterModule>(_loaded.Script);
    }

    public void Dispose()
    {
        _loaded.Dispose();
        _cache.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BothChainEndpointsStretchBeforeTakingTowers(bool selfIsSource)
    {
        var self = Member(100, new(-0.205f, 19.325f));
        var partner = Member(101, new(8.041f, -8.53f));
        var source = selfIsSource ? self : partner;
        StartTowers();
        _module.DispatchTethered(source, new ActorTetherEvent { TetherId = 9, TargetEntityId = selfIsSource ? 101u : 100u }, 76.977f);
        var teammate = Member(102, new(-9.279f, -15.61f));
        _module.DispatchTethered(teammate, new ActorTetherEvent { TetherId = 9, TargetEntityId = 103 }, 76.977f);
        Emit(77.2f, self.PosXZ, [partner]);

        Assert.Equal(GoalKind.StayOutside, _sink.Goal.Kind);
        Assert.False(_sink.Goal.IsSatisfiedAt(self.PosXZ));
        Assert.Empty(_sink.SlotAssignments.ToArray());
        Assert.True(_sink.ContainsOwnedActionId(4232));
        var constraints = HardConstraintBuffer.Empty;
        constraints.TryAddGoal(_sink.Goal, HardConstraintPriority.Critical, id: 1u);
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(),
            WalkableDomain.FromArena(_module.CurrentBounds.ToArenaBounds()), _sink.Hazards,
            constraints, CombatValueField.None, SolverPlayerState.Standing(self.PosXZ, 6f), 77.2f, SolverConfig.CasterTurret);
        Assert.True(result.PlanNeedsMove);
        Assert.True(Vector2.Distance(result.TargetPoint, partner.PosXZ) > Vector2.Distance(self.PosXZ, partner.PosXZ));

        _module.DispatchUntethered(teammate, default, 81.445f);
        Emit(83.097f, new(-0.68f, 22.30f), [Member(101, new(-6.19f, -18.057f))]);
        Assert.InRange(_sink.Goal.MinRangeYalms, 41f, 42.5f);
        Assert.Empty(_sink.SlotAssignments.ToArray());

        _module.DispatchUntethered(source, default, 83.284f);
        Emit(83.297f, new(-0.668f, 23.38f), [Member(101, new(-7.309f, -18.489f))]);
        Assert.False(_sink.HasGoal);
        Assert.Empty(_sink.SlotAssignments.ToArray());
        Assert.Empty(_sink.CoupledBands.ToArray());
    }

    [Fact]
    public void JoiningWithOnlyTheChainStatusDefersTowersUntilItClears()
    {
        StartTowers();
        Emit(77.3f, statuses: [new EncounterStatus { TargetEntityId = 100, StatusId = 769 }]);
        Assert.False(_sink.HasGoal);
        Assert.Empty(_sink.SlotAssignments.ToArray());
        Emit(78.3f, statuses: [new EncounterStatus { TargetEntityId = 101, StatusId = 769 }]);
        Assert.Equal(3, Assert.Single(_sink.SlotAssignments.ToArray()).SlotCount);
    }

    [Fact]
    public void DeadPartnerReleasesTowersAndCancelledCastsDoNotConsumeVacancies()
    {
        StartTowers();
        var partner = Member(101, Towers[0]);
        _module.DispatchTethered(partner, new ActorTetherEvent { TetherId = 9, TargetEntityId = 100 }, 76.977f);
        Emit(77.2f, default, [partner]);
        Assert.Equal(GoalKind.StayOutside, _sink.Goal.Kind);
        _module.DispatchCastCancelled(new EncounterActor { EntityId = 202 }, new ActorCastInfo { ActionId = 4215 }, 78f);
        Emit(78.1f, default, [partner with { IsDead = true }, Member(102, Towers[1])]);
        Assert.Equal(GoalKind.SoakDisk, _sink.Goal.Kind);
        Assert.Equal(Towers[0], _sink.Goal.TargetPosition);
        _module.DispatchCastFinished(new EncounterActor { EntityId = 200 }, new ActorCastInfo { ActionId = 4215 }, 78.2f);
        Emit(78.3f, default, [partner with { IsDead = true }, Member(102, Towers[1])]);
        Assert.False(_sink.HasGoal);
        Assert.Empty(_sink.SlotAssignments.ToArray());
    }

    [Fact]
    public void UnlinkedPlayerWaitsForMarkersAndTakesOnlyOpenTowers()
    {
        StartTowers();
        Emit(76.923f);
        Assert.False(_sink.HasGoal);
        Assert.Empty(_sink.SlotAssignments.ToArray());

        var source = Member(101, new(-9.279f, -15.61f));
        var partner = Member(102, new(-7.195f, -19.946f));
        _module.DispatchTethered(source, new ActorTetherEvent { TetherId = 9, TargetEntityId = 102 }, 76.977f);
        Emit(77.2f, default, [source, partner, Member(103, Towers[1])]);
        var slots = Assert.Single(_sink.SlotAssignments.ToArray());
        Assert.Equal(2, slots.SlotCount);
        Assert.Equal(Towers[0], slots.Slots[0].AnchorXZ);
        Assert.Equal(Towers[2], slots.Slots[1].AnchorXZ);
        Assert.False(_sink.HasGoal);

        Emit(80f, Towers[0], [source, partner, Member(103, Towers[1])]);
        Assert.Equal(GoalKind.SoakDisk, _sink.Goal.Kind);
        Assert.Equal(Towers[0], _sink.Goal.TargetPosition);
        Assert.Empty(_sink.SlotAssignments.ToArray());
    }

    [Fact]
    public void TakingTheFirstFaithTowerDoesNotRedirectTheSecondSoakerToTheThird()
    {
        StartTowers();
        var solver = new CombinatorialSlotSolver();
        SlotMemberState[] party =
        [
            new() { EntityId = 100, IsSelf = true, IsAlive = true, PositionXZ = Towers[1] + new Vector2(0, 3) },
            new() { EntityId = 101, IsAlive = true, PositionXZ = Towers[0] - new Vector2(2.2f, 0) },
            new() { EntityId = 102, IsAlive = true, PositionXZ = Towers[2] - new Vector2(3, 0) }
        ];

        var initial = Assign(77.2f, 3);
        Assert.Equal(Towers[1], initial.SelfAnchorXZ);
        Assert.Equal(1, initial.SelfSlotIndex);

        party[1] = party[1] with { PositionXZ = Towers[0] };
        var remaining = Assign(77.6f, 2);
        Assert.Equal(Towers[1], remaining.SelfAnchorXZ);
        Assert.Equal(0, remaining.SelfSlotIndex);
        Assert.False(remaining.DidRebindSelf);

        SlotSolveResult Assign(float now, int openCount)
        {
            Emit(now, party[0].PositionXZ, [Member(101, party[1].PositionXZ), Member(102, party[2].PositionXZ)]);
            var rule = Assert.Single(_sink.SlotAssignments.ToArray());
            Assert.Equal(openCount, rule.SlotCount);
            return solver.Solve(in rule, DutyStrategyRuntime.Default, party, now);
        }
    }

    [Fact]
    public void BreakingAShortChainRestoresReachableVacancies()
    {
        var partner = Member(101, new(-7.195f, -19.946f));
        StartTowers();
        _module.DispatchTethered(partner, new ActorTetherEvent { TetherId = 9, TargetEntityId = 100 }, 76.977f);
        Emit(77.2f, new(-9.279f, -15.61f), [partner]);
        Assert.InRange(_sink.Goal.MinRangeYalms, 17f, 19f);
        Assert.Empty(_sink.SlotAssignments.ToArray());

        _module.DispatchUntethered(partner, default, 81.445f);
        Emit(81.485f, new(-4.027f, -9.054f), [partner, Member(102, Towers[1])]);
        Assert.Equal(GoalKind.SoakDisk, _sink.Goal.Kind);
        Assert.Equal(Towers[0], _sink.Goal.TargetPosition);
        Assert.Empty(_sink.CoupledBands.ToArray());
        Emit(84.9f);
        Assert.False(_sink.HasGoal);
        Assert.Empty(_sink.SlotAssignments.ToArray());
    }

    [Fact]
    public void DelayedTowerResultsHoldOccupiedDisksWithoutSendingLatePlayers()
    {
        StartTowers(84.612f);
        Emit(84.7f, Towers[0] + new Vector2(2.1f, 0));
        Assert.False(_sink.HasGoal);
        Assert.Empty(_sink.SlotAssignments.ToArray());
        Emit(84.8f, Towers[0]);
        Assert.Equal(GoalKind.SoakDisk, _sink.Goal.Kind);
        Assert.True(_sink.GoalDeadlineSec > 84.8f);
        _module.DispatchEventCast(new EncounterActor { EntityId = 200 }, new ActorCastInfo { ActionId = 4215 }, 84.881f);
        Emit(84.882f, Towers[0]);
        Assert.False(_sink.HasGoal);
        Emit(84.89f, Towers[1]);
        Assert.Equal(GoalKind.SoakDisk, _sink.Goal.Kind);
        Emit(85.3f, Towers[1]);
        Assert.False(_sink.HasGoal);

        _module.ResetTransientCombatState();
        StartTowers(0f);
        Emit(78f);
        Assert.Equal(3, Assert.Single(_sink.SlotAssignments.ToArray()).SlotCount);
        Emit(86f, Towers[0]);
        Assert.False(_sink.HasGoal);
    }

    [Fact]
    public void MissingBreakTimesOutAndResetClearsBothMechanics()
    {
        var partner = Member(101, Towers[0]);
        var tether = new ActorTetherEvent { TetherId = 9, TargetEntityId = 100 };
        _module.DispatchTethered(partner, tether, 10f);
        Emit(10.1f, default, [partner]);
        Assert.Equal(GoalKind.StayOutside, _sink.Goal.Kind);
        Emit(25.1f, default, [partner]);
        Assert.False(_sink.HasGoal);

        StartTowers();
        _module.DispatchTethered(partner, tether, 76.977f);
        Emit(77.2f, default, [partner]);
        _module.ResetTransientCombatState();
        Emit(77.3f, default, [partner]);
        Assert.False(_sink.HasGoal);
        Assert.Empty(_sink.SlotAssignments.ToArray());
        Assert.Empty(_sink.CoupledBands.ToArray());
    }

    [Fact]
    public void ShiningBladeTracksEachKnightAcrossThreeCharges()
    {
        var west = new EncounterActor { EntityId = 201, DataId = 4213, PositionYalms = new(-6, 0, 0) };
        var east = new EncounterActor { EntityId = 202, DataId = 4214, PositionYalms = new(6, 0, 0), FacingRad = -3.142f };
        var stop = new Vector2(-1.057f, 18.17f);
        var charge = new ActorCastInfo { ActionId = 4210, HasLocation = true, LocationXZ = new(-0.015f) };
        _module.DispatchActorNpcYell(new EncounterActor { EntityId = west.EntityId }, 2547, 22.078f);
        _module.DispatchActorNpcYell(new EncounterActor { EntityId = east.EntityId }, 2548, 22.078f);
        _module.DispatchEventCast(west, new ActorCastInfo { ActionId = 4120 }, 22.984f);
        _module.DispatchEventCast(east, new ActorCastInfo { ActionId = 4120 }, 22.984f);
        Emit(25.8f, stop);
        var first = Assert.Single(_sink.Hazards.ToArray(), h => h.Origin == west.PosXZ);
        Assert.InRange(first.EndSec, 27.05f, 27.15f);
        Assert.True(first.SignedDistance(stop) < 0);
        Assert.Contains(_sink.FutureHazards.ToArray(), h => h.SignedDistance(stop) < 0);
        Assert.Contains(_sink.FutureHazards.ToArray(), h => h.SignedDistance(new(-15, -15)) < 0);
        AssertEscape(25.8f, stop, first);

        _module.DispatchEventCast(east, charge, 27.106f);
        Emit(27.11f);
        Assert.Contains(_sink.Hazards.ToArray(), h => h.Origin == west.PosXZ);
        _module.DispatchEventCast(west, charge, 27.12f);
        _module.DispatchEventCast(west, charge, 27.13f);
        west = west with { PositionYalms = new(-0.717f, 0, 19.394f) };
        Emit(28.12f, stop, actors: [west]);
        var second = Assert.Single(_sink.Hazards.ToArray(), h => h.Origin == west.PosXZ);
        Assert.InRange(second.EndSec, 29.2f, 29.25f);
        Assert.True(second.SignedDistance(stop) < 0);
        Assert.True(second.SignedDistance(new(20, -8)) < 0);
        AssertEscape(28.12f, stop, second);

        _module.DispatchEventCast(west, charge, 29.252f);
        _module.DispatchEventCast(east, new ActorCastInfo { ActionId = 4121 }, 29.3f);
        Emit(30f);
        var third = Assert.Single(_sink.Hazards.ToArray());
        Assert.InRange(third.EndSec, 31.3f, 31.4f);
        Assert.True(third.SignedDistance(new(-15, -15)) < 0);
        Assert.Empty(_sink.FutureHazards.ToArray());
        _module.DispatchEventCast(west, charge, 31.296f);
        Emit(31.3f);
        Assert.Empty(_sink.Hazards.ToArray());

        _module.DispatchActorNpcYell(west, 2550, 108.937f);
        _module.DispatchEventCast(west, new ActorCastInfo { ActionId = 4120 }, 109.985f);
        Emit(110f);
        Assert.Empty(_sink.Hazards.ToArray());
    }

    [Fact]
    public void KnightLandingsRecoverMissingChargeEffects()
    {
        var knight = new EncounterActor { EntityId = 201, DataId = 4213, PositionYalms = new(-6, 0, 0) };
        _module.DispatchActorNpcYell(knight, 2547, 22.078f);
        _module.DispatchEventCast(knight, new ActorCastInfo { ActionId = 4120 }, 22.984f);
        Emit(27.95f, actors: [knight]);
        Assert.Empty(_sink.Hazards.ToArray());

        knight = knight with { PositionYalms = new(-0.717f, 0, 19.394f) };
        var stop = new Vector2(5.8f, 11f);
        Emit(27.97f, stop, actors: [knight]);
        var second = Assert.Single(_sink.Hazards.ToArray());
        Assert.InRange(second.EndSec, 29.15f, 29.3f);
        Assert.True(second.SignedDistance(stop) < 0);
        AssertEscape(27.97f, stop, second);

        _module.DispatchEventCast(knight, new ActorCastInfo { ActionId = 4210 }, 28.01f);
        Emit(28.02f, actors: [knight]);
        Assert.Single(_sink.FutureHazards.ToArray());
        knight = knight with { PositionYalms = new(18.692f, 0, -6.272f) };
        Emit(30.07f, actors: [knight]);
        var third = Assert.Single(_sink.Hazards.ToArray());
        Assert.InRange(third.EndSec, 31.25f, 31.4f);
        Assert.True(third.SignedDistance(new(-15f, -15f)) < 0);
        Assert.Empty(_sink.FutureHazards.ToArray());
    }

    [Fact]
    public void KnightsOutsideTheSummonDoNotPredictCharges()
    {
        var west = new EncounterActor { EntityId = 201, DataId = 4213, PositionYalms = new(-6, 0, 0) };
        _module.DispatchEventCast(new EncounterActor { EntityId = 200, DataId = 4211 }, new ActorCastInfo { ActionId = 4199 }, 19.962f);
        _module.DispatchActorNpcYell(west, 2550, 108.937f);
        _module.DispatchActorCreated(west, 109.2f);
        _module.DispatchEventCast(west, new ActorCastInfo { ActionId = 4120 }, 109.985f);
        Emit(110f, actors: [west]);
        Assert.Empty(_sink.Hazards.ToArray());
        Assert.Empty(_sink.FutureHazards.ToArray());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void SummonAndKnightSpawnsCoverMissingChargeCues(bool hasYell, bool hasEntrance)
    {
        var west = new EncounterActor { EntityId = 201, DataId = 4213, PositionYalms = new(-6, 0, 0) };
        var east = new EncounterActor { EntityId = 202, DataId = 4214, PositionYalms = new(6, 0, 0), FacingRad = -3.142f };
        _module.DispatchEventCast(new EncounterActor { EntityId = 200, DataId = 4211 }, new ActorCastInfo { ActionId = 4199 }, 19.962f);
        if (hasYell)
        {
            _module.DispatchActorNpcYell(west, 2547, 22.078f);
            _module.DispatchActorNpcYell(east, 2548, 22.078f);
        }
        _module.DispatchActorCreated(west, 22.298f);
        _module.DispatchActorCreated(east, 22.298f);
        if (hasEntrance)
        {
            _module.DispatchEventCast(west, new ActorCastInfo { ActionId = 4120 }, 22.984f);
            _module.DispatchEventCast(east, new ActorCastInfo { ActionId = 4120 }, 22.984f);
        }
        var stop = new Vector2(-1.057f, 18.17f);
        Emit(25.8f, stop, actors: [west, east]);
        Assert.Equal(2, _sink.Hazards.Length);
        Assert.Equal(4, _sink.FutureHazards.Length);
        var first = Assert.Single(_sink.Hazards.ToArray(), h => h.SignedDistance(stop) < 0);
        Assert.InRange(first.EndSec, 27.05f, 27.15f);
        AssertEscape(25.8f, stop, first);
    }

    [Fact]
    public void BrightFlareResolvesPerSphereEvenWhenActorsLinger()
    {
        var south = new EncounterActor { EntityId = 203, DataId = 4225, PositionYalms = new(-0.015f, 0, 21.988f) };
        var inner = south with { EntityId = 204, PositionYalms = new(3.555f, 0, 12.284f) };
        var stop = new Vector2(-1.057f, 18.17f);
        _module.DispatchActorCreated(south, 27.8f);
        _module.DispatchActorCreated(south, 28.5f);
        Emit(31.4f, stop);
        var first = Assert.Single(_sink.Hazards.ToArray());
        Assert.InRange(first.StartSec, 32.2f, 32.3f);
        Assert.True(first.SignedDistance(stop) < 0);
        AssertEscape(31.4f, stop, first);

        _module.DispatchActorCreated(inner, 31.5f);
        _module.DispatchEventCast(south, new ActorCastInfo { ActionId = 4211 }, 32.542f);
        _module.DispatchActorCreated(south, 32.7f);
        var late = south with { EntityId = 205 };
        _module.DispatchEventCast(late, new ActorCastInfo { ActionId = 4211 }, 32.85f);
        _module.DispatchActorCreated(late, 33f);
        var nextStop = new Vector2(3.903f, 17.845f);
        Emit(35.3f, nextStop, actors: [south, inner]);
        var second = Assert.Single(_sink.Hazards.ToArray());
        Assert.Equal(inner.PosXZ, second.Origin);
        Assert.True(second.SignedDistance(nextStop) < 0);
        AssertEscape(35.3f, nextStop, second);
        Emit(36.34f);
        Assert.True(Assert.Single(_sink.Hazards.ToArray()).EndSec > 36.34f);
        _module.DispatchActorDestroyed(inner, 36.35f);
        Emit(36.36f);
        Assert.Empty(_sink.Hazards.ToArray());
    }

    [Fact]
    public void LostEffectsAndResetDoNotLeaveLightHazards()
    {
        var knight = new EncounterActor { EntityId = 201, DataId = 4213, PositionYalms = new(-6, 0, 0) };
        foreach (var start in new[] { 0f, 10f })
        {
            _module.DispatchActorNpcYell(knight, 2547, start);
            _module.DispatchEventCast(knight, new ActorCastInfo { ActionId = 4120 }, start + 1f);
            _module.DispatchActorCreated(new EncounterActor { EntityId = 203, DataId = 4225 }, start + 1f);
            Emit(start + 2f);
            Assert.Contains(_sink.HazardMeta.ToArray(), m => m.ActionId == 4210);
            Assert.Contains(_sink.HazardMeta.ToArray(), m => m.ActionId == 4211);
            if (start > 0f) _module.ResetTransientCombatState();
            Emit(start > 0f ? 12.1f : 7f);
            Assert.Empty(_sink.Hazards.ToArray());
            Assert.Empty(_sink.FutureHazards.ToArray());
            if (start == 0f)
            {
                _module.DispatchActorCreated(new EncounterActor { EntityId = 203, DataId = 4225 }, 7.1f);
                Emit(7.2f);
                Assert.Empty(_sink.Hazards.ToArray());
                _module.ResetTransientCombatState();
            }
        }
    }

    [Fact]
    public void SpiralPierceWaitsForTheEffectAndExpiresIfItIsLost()
    {
        var source = new EncounterActor { EntityId = 205, DataId = 4216, PositionYalms = new(0, 0, 22) };
        var cast = new ActorCastInfo { ActionId = 4223, TargetEntityId = 101, EndSec = 146.392f };
        var target = Member(101, new(-8.205f, -16.207f));
        _module.DispatchCastStarted(source, cast, 142.692f);
        Emit(146.6f, party: [target], actors: [source]);
        Assert.True(Assert.Single(_sink.Hazards.ToArray()).EndSec > 146.6f);
        _module.DispatchEventCast(source, cast, 146.626f);
        Emit(146.63f, party: [target], actors: [source]);
        Assert.Empty(_sink.Hazards.ToArray());
        _module.DispatchCastStarted(source, cast with { EndSec = 0 }, 147f);
        Emit(150.8f, party: [target], actors: [source]);
        Assert.Single(_sink.Hazards.ToArray());
        Emit(152f, party: [target], actors: [source]);
        Assert.Empty(_sink.Hazards.ToArray());
    }

    [Fact]
    public void SpiralPierceFollowsTheMarkedAllyAndStopsAtTheirPosition()
    {
        var source = new EncounterActor { EntityId = 205, DataId = 4216, PositionYalms = new(0, 0, 22) };
        var cast = new ActorCastInfo { ActionId = 4223, TargetEntityId = 101, EndSec = 146.67f };
        _module.DispatchCastStarted(source, cast, 142.692f);
        Emit(142.8f, party: [Member(101, new(-6.532f, -3.953f))], actors: [source]);
        Assert.InRange(Assert.Single(_sink.Hazards.ToArray()).Param1, 26.7f, 26.9f);
        Emit(146.3f, party: [Member(101, new(-8.205f, -16.207f))], actors: [source]);
        var line = Assert.Single(_sink.Hazards.ToArray());
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, line.Certainty);
        Assert.Equal(101UL, line.OwnerEntityId);
        Assert.True(line.SignedDistance(new(-7, -10)) < 0);
        Assert.True(line.SignedDistance(new(-9, -20)) > 0);
        _module.DispatchCastCancelled(source, cast, 146.4f);
        Emit(146.5f, party: [Member(101, new(-8, -16))], actors: [source]);
        Assert.Empty(_sink.Hazards.ToArray());
        _module.DispatchCastStarted(source, cast with { TargetEntityId = 100, EndSec = 151f }, 147f);
        Emit(148f, actors: [source]);
        Assert.Empty(_sink.Hazards.ToArray());
    }

    [Theory]
    [InlineData(4218, 0f, 6.5f)]
    [InlineData(4219, 6.5f, 12f)]
    [InlineData(4220, 12f, 18f)]
    [InlineData(4221, 18f, 27f)]
    public void HeavyImpactLeavesTheRearAndPreviousRingsSafe(int action, float inner, float outer)
    {
        var caster = new EncounterActor { EntityId = 206, DataId = 4228, PositionYalms = new(6, 0, 0) };
        var cast = new ActorCastInfo { ActionId = (uint)action, RotationRad = 3.032f, StartSec = 172.428f, EndSec = 175.45f };
        _module.DispatchCastStarted(caster, cast, cast.StartSec);
        Emit(173f, actors: [caster]);
        var wave = Assert.Single(_sink.Hazards.ToArray());
        var ray = MechanicsMath.DirectionFromFacing(cast.RotationRad);
        var distance = (inner + outer) / 2;
        Assert.True(wave.SignedDistance(caster.PosXZ + ray * distance) < 0);
        Assert.True(wave.SignedDistance(caster.PosXZ - ray * distance) > 0);
        Assert.True(wave.SignedDistance(caster.PosXZ + ray * (outer + 1)) > 0);
        if (inner > 0) Assert.True(wave.SignedDistance(caster.PosXZ + ray * (inner - 1)) > 0);
        _module.DispatchCastFinished(caster, cast, 175.472f);
        Emit(175.5f);
        Assert.Empty(_sink.Hazards.ToArray());
    }

    private void AssertEscape(float now, Vector2 stop, HazardPrimitive hazard)
    {
        var result = new HybridAvoidanceSolver().Solve(new SolverWorkspace(),
            WalkableDomain.FromArena(_module.CurrentBounds.ToArenaBounds()), _sink.Hazards,
            HardConstraintBuffer.Empty, CombatValueField.None, SolverPlayerState.Standing(stop, 6f),
            now, SolverConfig.CasterTurret, _sink.FutureHazards);
        Assert.True(result.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
        Assert.True(hazard.SignedDistance(result.TargetPoint) > 0);
    }

    private static EncounterActor Member(ulong id, Vector2 pos) =>
        new() { EntityId = id, IsPlayer = true, PartySlot = (int)id - 100, PositionYalms = new(pos.X, 0f, pos.Y) };

    private void StartTowers(float endSec = 84.881f)
    {
        for (var i = 0; i < Towers.Length; i++)
            _module.DispatchCastStarted(new EncounterActor { EntityId = 200u + (uint)i, DataId = 4228 },
                new ActorCastInfo { ActionId = 4215, HasLocation = true, LocationXZ = Towers[i], StartSec = 76.912f, EndSec = endSec }, 76.912f);
    }

    private void Emit(float now, Vector2 player = default, EncounterActor[]? party = null,
        EncounterActor[]? actors = null, EncounterStatus[]? statuses = null)
    {
        var world = new EncounterWorldView
        {
            NowSec = now, TerritoryId = 437, Arena = _module.CurrentBounds, RunState = _module.RunState,
            Player = Member(100, player), PlayerSlot = 0, Party = party, Actors = actors, Statuses = statuses
        };
        _sink.BeginFrame(now);
        _module.Update(in world);
        _module.Emit(in world, _sink);
    }
}
