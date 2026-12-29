using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Regression tests for CombinatorialSlotSolver multi-stage state isolation (no cross-stage ResetState thrashing).
[Collection(AllocationMeasurementCollection.Name)]
public sealed class CombinatorialSlotSolverTests
{
    private static SlotAssignmentSpec BuildRule(uint ruleId, byte stageIndex, Vector2 basePos, float resolveAtSec)
    {
        var slots = default(SlotCandidateBuffer8);
        for (var i = 0; i < 2; i++)
        {
            slots[i] = new SlotCandidateSpec
            {
                SlotIndex = (byte)i,
                AnchorXZ = basePos + new Vector2(i * 10f, 0f),
                CoreRadiusYalms = 2f,
                AllowedPositions = PartyPositionMask.All,
                IsVitalSlot = true
            };
        }

        return new SlotAssignmentSpec
        {
            RuleId = ruleId,
            StageIndex = stageIndex,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            Slots = slots,
            ResolveAtSec = resolveAtSec,
            AllowedPartyMask = PartyBitMask.All8
        };
    }

    [Fact]
    public void CommitLockKeepsSelfSlotAndMinimizesRemainingTravel()
    {
        var solver = new CombinatorialSlotSolver();
        var rule = BuildRule(1, 0, Vector2.Zero, 10f);
        var slots = rule.Slots;
        slots[2] = slots[1] with { SlotIndex = 2, AnchorXZ = new Vector2(20f, 0f) };
        rule = rule with { Slots = slots, SlotCount = 3 };
        SlotMemberState[] members =
        [
            new() { EntityId = 1, PositionXZ = slots[0].AnchorXZ, IsSelf = true, IsAlive = true },
            new() { EntityId = 2, PositionXZ = slots[1].AnchorXZ, IsAlive = true },
            new() { EntityId = 3, PositionXZ = slots[2].AnchorXZ, IsAlive = true }
        ];
        var initial = solver.Solve(in rule, DutyStrategyRuntime.Default, members, 1f);
        members[0] = members[0] with { PositionXZ = slots[2].AnchorXZ };
        members[1] = members[1] with { PositionXZ = slots[0].AnchorXZ };
        members[2] = members[2] with { PositionXZ = new Vector2(11f, 0f) };

        var locked = solver.Solve(in rule, DutyStrategyRuntime.Default, members, 9.5f);

        Assert.True(locked.IsSelfLocked);
        Assert.Equal(0, locked.SelfSlotIndex);
        Assert.Equal(1, locked.GetAssignment(1).SlotIndex);
        Assert.Equal(2, locked.GetAssignment(2).SlotIndex);
        Assert.Equal(initial.TotalCost + 39f, locked.TotalCost, 3);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
            solver.Solve(in rule, DutyStrategyRuntime.Default, members, 9.5f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ShrinkingSlotSetReleasesInvalidCommitLock()
    {
        var solver = new CombinatorialSlotSolver();
        var rule = BuildRule(1, 0, Vector2.Zero, 10f);
        SlotMemberState[] members =
        [
            new() { EntityId = 1, PositionXZ = rule.Slots[1].AnchorXZ, IsSelf = true, IsAlive = true },
            new() { EntityId = 2, PositionXZ = rule.Slots[0].AnchorXZ, IsAlive = true }
        ];
        solver.Solve(in rule, DutyStrategyRuntime.Default, members, 1f);
        var locked = solver.Solve(in rule, DutyStrategyRuntime.Default, members, 9.5f);
        Assert.True(locked.IsSelfLocked);
        Assert.Equal(1, locked.SelfSlotIndex);

        rule = rule with { SlotCount = 1 };
        // Full-party competition: ally (entity 2) is already standing at slot 0, so shrinking releases self's invalid lock on slot 1.
        var reducedAllyCovered = solver.Solve(in rule, DutyStrategyRuntime.Default, members, 9.6f);
        Assert.False(reducedAllyCovered.IsSelfLocked);
        Assert.Equal(-1, reducedAllyCovered.SelfSlotIndex);
        Assert.Equal(2UL, reducedAllyCovered.GetAssignment(0).EntityId);

        // When self is the nearest member to the sole remaining slot 0, shrinking re-initializes self cleanly onto slot 0.
        members[1] = members[1] with { PositionXZ = new Vector2(25f, 0f) };
        var reducedSelfNearest = solver.Solve(in rule, DutyStrategyRuntime.Default, members, 9.7f);
        Assert.False(reducedSelfNearest.IsSelfLocked);
        Assert.Equal(0, reducedSelfNearest.SelfSlotIndex);
        Assert.Equal(0, reducedSelfNearest.StandardSelfSlotIndex);
        Assert.Equal(SlotRebindReason.InitialAssignment, reducedSelfNearest.RebindReason);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void UnreachableMemberSkipsAssignmentAndRecoversOnNextFrame(float invalidX)
    {
        var solver = new CombinatorialSlotSolver();
        var rule = BuildRule(1, 0, Vector2.Zero, 10f);
        SlotMemberState[] members =
        [
            new() { EntityId = 1, PositionXZ = Vector2.Zero, IsSelf = true, IsAlive = true },
            new() { EntityId = 2, PositionXZ = new Vector2(invalidX, 0f), IsAlive = true }
        ];

        var skipped = solver.Solve(in rule, DutyStrategyRuntime.Default, members, 1f);
        Assert.Equal(0, skipped.AssignmentCount);
        Assert.Equal(-1, skipped.SelfSlotIndex);
        Assert.True(float.IsFinite(skipped.TotalCost));

        members[1] = members[1] with { PositionXZ = rule.Slots[1].AnchorXZ };
        var recovered = solver.Solve(in rule, DutyStrategyRuntime.Default, members, 1.1f);
        Assert.Equal(2, recovered.AssignmentCount);
        Assert.Equal(SlotRebindReason.InitialAssignment, recovered.RebindReason);
    }

    [Fact]
    public void AlternatingTwoActiveStagesPreserveIndependentCommitLockAndTabuState()
    {
        var solver = new CombinatorialSlotSolver();
        var ruleStage0 = BuildRule(ruleId: 1001u, stageIndex: 0, basePos: new Vector2(0f, 0f), resolveAtSec: 10f);
        var ruleStage1 = BuildRule(ruleId: 2002u, stageIndex: 1, basePos: new Vector2(0f, 12f), resolveAtSec: 10f);

        SlotMemberState[] membersStage0 =
        [
            new() { EntityId = 1, PositionXZ = new Vector2(0f, 0f), MoveSpeedYalmsPerSec = 6f, PartyPosition = PartyPosition.D1, IsSelf = true, IsAlive = true },
            new() { EntityId = 2, PositionXZ = new Vector2(10f, 0f), MoveSpeedYalmsPerSec = 6f, PartyPosition = PartyPosition.D2, IsSelf = false, IsAlive = true }
        ];
        SlotMemberState[] membersStage1 =
        [
            new() { EntityId = 1, PositionXZ = new Vector2(10f, 12f), MoveSpeedYalmsPerSec = 6f, PartyPosition = PartyPosition.D1, IsSelf = true, IsAlive = true },
            new() { EntityId = 2, PositionXZ = new Vector2(0f, 12f), MoveSpeedYalmsPerSec = 6f, PartyPosition = PartyPosition.D2, IsSelf = false, IsAlive = true }
        ];

        // Frame 1: initialize Stage 0 (slot 0) and Stage 1 (slot 1) on the same tick.
        var init0 = solver.Solve(in ruleStage0, DutyStrategyRuntime.Default, membersStage0, nowSec: 1.0f);
        var init1 = solver.Solve(in ruleStage1, DutyStrategyRuntime.Default, membersStage1, nowSec: 1.0f);
        Assert.Equal(SlotRebindReason.InitialAssignment, init0.RebindReason);
        Assert.Equal(SlotRebindReason.InitialAssignment, init1.RebindReason);
        Assert.Equal(0, init0.SelfSlotIndex);
        Assert.Equal(1, init1.SelfSlotIndex);

        // Frame 2: swap positions during startup protection while alternating stage 0 and stage 1.
        // If stages shared a single state object, each call would ResetState() and return InitialAssignment!
        membersStage0[0] = membersStage0[0] with { PositionXZ = new Vector2(10f, 0f) };
        membersStage0[1] = membersStage0[1] with { PositionXZ = new Vector2(0f, 0f) };
        membersStage1[0] = membersStage1[0] with { PositionXZ = new Vector2(0f, 12f) };
        membersStage1[1] = membersStage1[1] with { PositionXZ = new Vector2(10f, 12f) };

        var next0 = solver.Solve(in ruleStage0, DutyStrategyRuntime.Default, membersStage0, nowSec: 1.2f);
        var next1 = solver.Solve(in ruleStage1, DutyStrategyRuntime.Default, membersStage1, nowSec: 1.2f);

        Assert.NotEqual(SlotRebindReason.InitialAssignment, next0.RebindReason);
        Assert.NotEqual(SlotRebindReason.InitialAssignment, next1.RebindReason);
        Assert.Equal(0, next0.SelfSlotIndex);
        Assert.Equal(1, next1.SelfSlotIndex);
        Assert.Equal(1, next0.GetAssignment(1).SlotIndex);
        Assert.Equal(0, next1.GetAssignment(1).SlotIndex);
        Assert.Equal(init0.TotalCost + 20f, next0.TotalCost, 3);
        Assert.Equal(init1.TotalCost + 20f, next1.TotalCost, 3);
        Assert.Equal((byte)0, next0.StageIndex);
        Assert.Equal((byte)1, next1.StageIndex);

        // Resetting stage 0 must NOT reset stage 1.
        solver.ResetStage(0);
        var afterReset0 = solver.Solve(in ruleStage0, DutyStrategyRuntime.Default, membersStage0, nowSec: 1.4f);
        var afterReset1 = solver.Solve(in ruleStage1, DutyStrategyRuntime.Default, membersStage1, nowSec: 1.4f);
        Assert.Equal(SlotRebindReason.InitialAssignment, afterReset0.RebindReason);
        Assert.NotEqual(SlotRebindReason.InitialAssignment, afterReset1.RebindReason);
    }
}
