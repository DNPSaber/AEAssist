using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Exercise the tower component and live party assignment together.
[Collection(AllocationMeasurementCollection.Name)]
public sealed class SingleSoakerTowerAssignmentTests
{
    private static readonly Vector2 NorthEast = new(104.997f, 83.970f);
    private static readonly Vector2 West = new(94.987f, 95.995f);

    [Fact]
    public void RepeatedCastKeepsTheOnlyNorthEastSoakerWhenWestIsAlreadyCovered()
    {
        var solver = new CombinatorialSlotSolver();
        var first = CastPair(new(104.997f, 103.990f), new(94.987f, 115.984f), 265.283f);
        SlotMemberState[] initial =
        [
            Member(0, 95.249f, 105.398f), Member(1, 102.068f, 102.007f),
            Member(2, 101.060f, 104.784f), Member(3, 97.677f, 101.549f),
            Member(4, 99.748f, 105.638f), Member(5, 98.747f, 94.469f),
            Member(6, 100.084f, 95.476f), Member(7, 101.582f, 103.558f)
        ];
        Assert.Equal(1, Solve(solver, first, initial, 258.322f).SelfSlotIndex);

        var second = CastPair(NorthEast, West, 283.332f);
        SlotMemberState[] party =
        [
            Member(0, 104.733f, 85.322f), Member(1, 107.652f, 97.246f),
            Member(2, 107.358f, 95.965f), Member(3, 101.064f, 96.947f),
            Member(4, 94.744f, 97.613f), Member(5, 96.265f, 95.294f),
            Member(6, 97.470f, 95.077f), Member(7, 101.319f, 95.664f)
        ];
        var held = Solve(solver, second, party, 279.617f);
        Assert.Equal(NorthEast, held.SelfAnchorXZ);
        Assert.Equal(2, held.AssignmentCount);
        Assert.Contains(AssignedMember(held, 1), new ulong[] { 5, 6, 7 });

        party[0] = Member(0, 104.835f, 82.840f);
        party[1] = Member(1, 106.796f, 88.893f);
        party[3] = Member(3, 94.358f, 97.556f);
        Assert.Equal(NorthEast, Solve(solver, second, party, 281.666f).SelfAnchorXZ);
        Assert.Equal(NorthEast, Solve(solver, second, party, 283.000f).SelfAnchorXZ);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
            Solve(solver, second, party, 283.000f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void LateRosterMembersCoverBothTowersAndReleaseAnUnneededSelf()
    {
        var rule = CastPair(NorthEast, West, 10f);
        var solver = new CombinatorialSlotSolver();
        SlotMemberState[] party =
        [
            Member(0, 103f, 90f), Member(1, 101f, 97f),
            Member(2, 105f, 84f), Member(3, 95f, 96f)
        ];
        var covered = Solve(solver, rule, party, 4f);
        Assert.Equal(-1, covered.SelfSlotIndex);
        Assert.Equal(2, covered.AssignmentCount);
        Assert.Equal(3UL, AssignedMember(covered, 0));
        Assert.Equal(4UL, AssignedMember(covered, 1));

        party[2] = party[2] with { IsAlive = false };
        var fill = Solve(solver, rule, party, 5f);
        Assert.Equal(NorthEast, fill.SelfAnchorXZ);
        Assert.Equal(4UL, AssignedMember(fill, 1));
    }

    [Fact]
    public void CurrentWaveReleasesTheOldAssignmentAfterTakingAnEmptyTower()
    {
        var rule = CastPair(NorthEast, West, 10f);
        var solver = new CombinatorialSlotSolver();
        SlotMemberState[] party = [Member(0, 94f, 100f), Member(1, 105f, 89f), Member(2, 120f, 100f)];
        Assert.Equal(West, Solve(solver, rule, party, 3f).SelfAnchorXZ);
        party[0] = Member(0, 105f, 85f);
        party[2] = Member(2, 95f, 96f);
        Assert.Equal(NorthEast, Solve(solver, rule, party, 7f).SelfAnchorXZ);
        Assert.Equal(NorthEast, Solve(solver, rule, party, 9.5f).SelfAnchorXZ);
    }

    [Fact]
    public void ForbiddenIncapacitatedAndUnreachablePlayersCannotClaimOrDisplaceASoaker()
    {
        var rule = CastPair(NorthEast, West, 10f);
        var slots = rule.Slots;
        slots[0] = slots[0] with { ForbiddenPartyMask = PartyBitMask.FromSlot(0) };
        rule = rule with { Slots = slots, AllowedPartyMask = PartyBitMask.All8.Without(3) };
        SlotMemberState[] party =
        [
            Member(0, 105f, 84f), Member(1, 95f, 96f),
            Member(2, 105f, 84f) with { IsIncapacitated = true },
            Member(3, 105f, 84f), Member(4, 120f, 99f)
        ];
        var result = Solve(new CombinatorialSlotSolver(), rule, party, 9.5f);
        Assert.Equal(-1, result.SelfSlotIndex);
        Assert.Equal(1, result.AssignmentCount);
        Assert.Equal(2UL, AssignedMember(result, 1));
    }

    [Fact]
    public void FastPassThroughDoesNotStealTheDestinationFromAnApproachingSoaker()
    {
        var rule = CastPair(NorthEast, West, 10f);
        var solver = new CombinatorialSlotSolver();
        SlotMemberState[] party = [Member(0, 105f, 89f), Member(1, 95f, 96f), Member(2, 113f, 84f)];
        Assert.Equal(NorthEast, Solve(solver, rule, party, 3f).SelfAnchorXZ);
        party[2] = Member(2, 105f, 84f) with { VelocityXZ = new(-6f, 0f) };
        Assert.Equal(NorthEast, Solve(solver, rule, party, 5f).SelfAnchorXZ);
        party[2] = Member(2, 105f, 84f);
        Assert.Equal(NorthEast, Solve(solver, rule, party, 5.05f).SelfAnchorXZ);
        Solve(solver, rule, party, 5.5f);
        Assert.Equal(-1, Solve(solver, rule, party, 6f).SelfSlotIndex);
    }

    [Fact]
    public void LastSurvivorCanStayInTheSecondTowerWithoutAPhantomAssignment()
    {
        var rule = CastPair(NorthEast, West, 10f);
        var solver = new CombinatorialSlotSolver();
        var result = Solve(solver, rule, [Member(0, 95f, 96f)], 9.6f);
        Assert.Equal(West, result.SelfAnchorXZ);
        Assert.Equal(1, result.AssignmentCount);
        Assert.Equal(1UL, AssignedMember(result, 1));
    }

    [Fact]
    public void EquidistantPlayersAgreeAcrossLocalRosterAndCastOrder()
    {
        var east = new Vector2(105, 100);
        var west = new Vector2(95, 100);
        var first = CastPair(east, west, 10f);
        var reversed = CastPair(west, east, 10f);
        SlotMemberState[] party = [Member(0, 100, 100), Member(1, 100, 100), Member(2, 100, 100)];
        var expected = Solve(new CombinatorialSlotSolver(), first, party, 4f);
        foreach (var local in new[] { 1, 2, 0 })
        {
            SlotMemberState[] rotated =
            [
                party[local] with { IsSelf = true },
                party[(local + 1) % 3] with { IsSelf = false },
                party[(local + 2) % 3] with { IsSelf = false }
            ];
            var actual = Solve(new CombinatorialSlotSolver(), reversed, rotated, 4f);
            Assert.Equal(AssignedMember(expected, 0), AssignedMember(actual, 1));
            Assert.Equal(AssignedMember(expected, 1), AssignedMember(actual, 0));
        }
    }

    [Fact]
    public void AConfiguredStrategyKeepsItsAssignmentButMissingProfilesUseLiveOccupancy()
    {
        var selection = new DutyStrategySelection { StrategyId = "custom" };
        var profiles = new DutyStrategyCatalog([new DutyStrategyProfile { StrategyId = "custom" }]);
        var configured = profiles.CreateRuntime(selection);
        var missing = DutyStrategyCatalog.Empty.CreateRuntime(selection);
        var liveRule = CastPair(NorthEast, West, 10f);
        var authoredSlots = liveRule.Slots;
        authoredSlots[0] = authoredSlots[0] with { PreferredPosition = PartyPosition.D2 };
        authoredSlots[1] = authoredSlots[1] with { PreferredPosition = PartyPosition.D1 };
        var authoredRule = liveRule with { Slots = authoredSlots };
        SlotMemberState[] party =
        [
            Member(0, 95, 96) with { PartyPosition = PartyPosition.D1 },
            Member(1, 105, 84) with { PartyPosition = PartyPosition.D2 }
        ];
        var fixedSolver = new CombinatorialSlotSolver();
        var liveSolver = new CombinatorialSlotSolver();
        var customLiveSolver = new CombinatorialSlotSolver();
        Assert.Equal(West, fixedSolver.Solve(in authoredRule, configured, party, 3f).SelfAnchorXZ);
        Assert.Equal(West, liveSolver.Solve(in liveRule, missing, party, 3f).SelfAnchorXZ);
        Assert.Equal(West, customLiveSolver.Solve(in liveRule, configured, party, 3f).SelfAnchorXZ);
        party[0] = Member(0, 105, 84) with { PartyPosition = PartyPosition.D1 };
        party[1] = Member(1, 95, 96) with { PartyPosition = PartyPosition.D2 };
        Assert.Equal(West, fixedSolver.Solve(in authoredRule, configured, party, 9.5f).SelfAnchorXZ);
        Assert.Equal(NorthEast, liveSolver.Solve(in liveRule, missing, party, 9.5f).SelfAnchorXZ);
        Assert.Equal(NorthEast, customLiveSolver.Solve(in liveRule, configured, party, 9.5f).SelfAnchorXZ);
    }

    [Fact]
    public void StationarySoakerAtTheEdgeKeepsTheirTowerThroughASmallPositionCorrection()
    {
        var rule = CastPair(NorthEast, West, 10f);
        SlotMemberState[] party = [Member(0, 107.92f, 84f), Member(1, 95f, 96f), Member(2, 109f, 84f)];
        var solver = new CombinatorialSlotSolver();
        Assert.Equal(NorthEast, Solve(solver, rule, party, 3f).SelfAnchorXZ);
        party[2] = Member(2, 105f, 84f);
        Solve(solver, rule, party, 4.5f);
        Assert.Equal(NorthEast, Solve(solver, rule, party, 5f).SelfAnchorXZ);
        party[0] = Member(0, 108.05f, 84f);
        Assert.Equal(NorthEast, Solve(solver, rule, party, 5.04f).SelfAnchorXZ);
        party[0] = Member(0, 109f, 84f);
        Assert.Equal(-1, Solve(solver, rule, party, 5.5f).SelfSlotIndex);
    }

    [Theory]
    [InlineData(0.45f, 0.10f, true)]
    [InlineData(0.45f, 1.00f, true)]
    [InlineData(0.45f, 1.60f, false)]
    [InlineData(0.10f, 0.05f, true)]
    [InlineData(0.10f, 0.50f, false)]
    [InlineData(0.00f, 0.05f, false)]
    public void CommittedSoakerCanFinishApproachingOrCorrectTheirPosition(float remaining, float outside, bool keep)
    {
        var rule = CastPair(new(10, 0), new(20, 0), 10f);
        var solver = new CombinatorialSlotSolver();
        SlotMemberState[] party = [Member(0, remaining < 0.2f ? 12.95f : 15f, 0), Member(1, 20, 0)];
        Assert.Equal(0, Solve(solver, rule, party, 8f).SelfSlotIndex);

        party[0] = Member(0, 13f + outside, 0);
        var result = Solve(solver, rule, party, 10f - remaining);
        Assert.Equal(keep ? 0 : -1, result.SelfSlotIndex);
        Assert.Equal(keep, result.IsSelfLocked);
    }

    [Fact]
    public void LateReplacementStillRequiresTheExtraTravelMargin()
    {
        var rule = CastPair(new(10, 0), new(20, 0), 10f);
        var solver = new CombinatorialSlotSolver();
        SlotMemberState[] party = [Member(0, 13.1f, 0), Member(1, 20, 0), Member(2, 10, 0)];
        Assert.Equal(3UL, AssignedMember(Solve(solver, rule, party, 8f), 0));
        party[2] = party[2] with { IsAlive = false };
        Assert.Equal(-1, Solve(solver, rule, party, 9.55f).SelfSlotIndex);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void RemovingTheFirstTowerKeepsTheSameDestinationDuringStartup(int oldSlot)
    {
        var solver = new CombinatorialSlotSolver();
        var initial = CastPair(Vector2.Zero, new(10, 0), 10f);
        var slots = initial.Slots;
        slots[1] = slots[1] with { AnchorXZ = new(oldSlot == 1 ? 10 : 20, 0) };
        slots[2] = slots[1] with { SlotIndex = 2, AnchorXZ = new(oldSlot == 2 ? 10 : 20, 0) };
        initial = initial with { Slots = slots, SlotCount = 3 };
        SlotMemberState[] party = [Member(0, 14.9f, 0), Member(1, 0, 4), Member(2, 15.1f, 0)];
        Assert.Equal(oldSlot, Solve(solver, initial, party, 3f).SelfSlotIndex);

        // After a teammate covers the first tower, both remaining runners are slightly nearer the other tower.
        var reduced = CastPair(new(10.05f, 0), new(20, 0), 10f);
        party[0] = Member(0, 15.1f, 0);
        party[1] = Member(1, 0, 2);
        party[2] = Member(2, 14.9f, 0);
        var next = Solve(solver, reduced, party, 3.4f);
        Assert.Equal(reduced.Slots[0].AnchorXZ, next.SelfAnchorXZ);
        Assert.Equal(3UL, AssignedMember(next, 1));
        Assert.False(next.DidRebindSelf);
        Assert.True(solver.TryGetStageDebugState(next.StageIndex, 3.4f, out _, out var current,
            out var standard, out _, out var rebinds, out var tabu));
        Assert.Equal((0, 0, 0, (byte)0), (current, standard, rebinds, tabu));
    }

    [Fact]
    public void ReorderingPreservesEdgeOccupancyAndTeammateDwellWithoutAllocations()
    {
        var solver = new CombinatorialSlotSolver();
        var initial = CastPair(NorthEast, West, 10f);
        var reversed = CastPair(West, NorthEast, 10f);
        SlotMemberState[] party = [Member(0, 107.92f, 84f), Member(1, 95, 96), Member(2, 113, 84)];
        Assert.Equal(NorthEast, Solve(solver, initial, party, 3f).SelfAnchorXZ);
        party[2] = Member(2, 105, 84);
        Solve(solver, initial, party, 4.5f);
        Solve(solver, initial, party, 5f);
        party[0] = Member(0, 108.05f, 84f);
        Assert.Equal(NorthEast, Solve(solver, reversed, party, 5.04f).SelfAnchorXZ);
        party[0] = Member(0, 109, 84);
        Assert.Equal(3UL, AssignedMember(Solve(solver, reversed, party, 5.08f), 1));

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
            Solve(solver, (i & 1) == 0 ? initial : reversed, party, 5.1f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ReplacingAnAnchorDoesNotTransferItsFormerSoakerToTheNewTower()
    {
        var solver = new CombinatorialSlotSolver();
        var initial = CastPair(Vector2.Zero, new(20, 0), 10f);
        var replacement = CastPair(new(10, 0), new(20, 0), 10f);
        SlotMemberState[] party = [Member(0, 0, 0), Member(1, 20, 0), Member(2, 6, 0)];
        Assert.Equal(0, Solve(solver, initial, party, 3f).SelfSlotIndex);
        var next = Solve(solver, replacement, party, 3.4f);
        Assert.Equal(-1, next.SelfSlotIndex);
        Assert.Equal(3UL, AssignedMember(next, 0));
    }

    [Fact]
    public void TowerAssignmentsAndDebugStateReportTheSameClampedStage()
    {
        var solver = new CombinatorialSlotSolver();
        var rule = CastPair(NorthEast, West, 10f) with { StageIndex = byte.MaxValue };
        var result = Solve(solver, rule, [Member(0, 105, 84), Member(1, 95, 96)], 3f);
        Assert.Equal(CombinatorialSlotSolver.MaxStages - 1, result.StageIndex);
        Assert.Equal(2, result.AssignmentCount);
        for (var i = 0; i < result.AssignmentCount; i++)
            Assert.Equal(result.StageIndex, result.GetAssignment(i).StageIndex);
        Assert.True(solver.TryGetStageDebugState(result.StageIndex, 3f, out _, out var self, out _, out _, out _, out _));
        Assert.Equal(result.SelfSlotIndex, self);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GenericAssignmentsSkipMissingPositionsButAcceptObservedOrigin(bool hasReplacement)
    {
        var rule = CastPair(Vector2.Zero, new(10, 0), 10f, soakers: 2);
        SlotMemberState[] party = [Member(0, 10, 0), Member(1, 0, 0) with { PositionUnavailable = true }, Member(2, 0, 0)];
        var result = Solve(new CombinatorialSlotSolver(), rule, hasReplacement ? party : party[..2], 3f);
        Assert.Equal(hasReplacement ? 2 : 1, result.AssignmentCount);
        Assert.Equal(hasReplacement ? 3UL : 0UL, AssignedMember(result, 0));
        Assert.Equal(1UL, AssignedMember(result, 1));
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(1, true)]
    public void SpecialTowersRetainTheirExistingCommitLock(int soakers, bool prioritizeInsufficient)
    {
        var rule = CastPair(NorthEast, West, 10f, soakers, prioritizeInsufficient);
        var solver = new CombinatorialSlotSolver();
        SlotMemberState[] party = [Member(0, 95f, 96f), Member(1, 105f, 84f)];
        Assert.Equal(West, Solve(solver, rule, party, 4f).SelfAnchorXZ);
        party[0] = Member(0, 105f, 84f);
        party[1] = Member(1, 95f, 96f);
        Assert.Equal(West, Solve(solver, rule, party, 9.5f).SelfAnchorXZ);
    }

    private static SlotAssignmentSpec CastPair(Vector2 first, Vector2 second, float end, int soakers = 1, bool prioritize = false)
    {
        var module = new TestEncounterModule();
        var towers = new TowerComponent(module, 45883u, 3f, soakers, soakers, prioritizeInsufficient: prioritize);
        var cast = new ActorCastInfo { ActionId = 45883u, EndSec = end };
        var a = new EncounterActor { EntityId = 101, PositionYalms = new Vector3(first.X, 0f, first.Y) };
        var b = new EncounterActor { EntityId = 102, PositionYalms = new Vector3(second.X, 0f, second.Y) };
        towers.OnCastStarted(in a, in cast, end - 7f);
        towers.OnCastStarted(in b, in cast, end - 7f);
        var sink = new RecordingMechanicSink();
        var world = new EncounterWorldView { NowSec = end - 7f, PlayerSlot = 0, RunState = module.RunState };
        towers.Emit(in world, sink);
        return Assert.Single(sink.SlotAssignments);
    }

    private static SlotMemberState Member(int i, float x, float z) => new()
    {
        EntityId = (ulong)i + 1,
        PartySlotIndex = i,
        IsAlive = true,
        IsSelf = i == 0,
        Role = i == 0 ? JobRole.MagicDps : JobRole.MeleeDps,
        PositionXZ = new(x, z)
    };

    private static SlotSolveResult Solve(CombinatorialSlotSolver solver, in SlotAssignmentSpec rule, SlotMemberState[] party, float now)
        => solver.Solve(in rule, DutyStrategyRuntime.Default, party, now);

    private static ulong AssignedMember(in SlotSolveResult result, int slot)
    {
        for (var i = 0; i < result.AssignmentCount; i++)
            if (result.GetAssignment(i).SlotIndex == slot)
                return result.GetAssignment(i).EntityId;
        return 0;
    }
}
