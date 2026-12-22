using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

// Regression tests for CombinatorialSlotSolver multi-stage state isolation (no cross-stage ResetState thrashing).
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
