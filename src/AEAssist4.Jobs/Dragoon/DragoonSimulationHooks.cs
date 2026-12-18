using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonGaugeModel;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist4.Jobs.Dragoon;

/// <summary>结算龙骑士双连击起点、龙眼雷电/苍穹、天龙眼、苍天龙血与强化贯穿尖。</summary>
internal sealed class DragoonSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint id, ISimulatedWorldView world) => id switch
    {
        TrueThrustId => world.PlayerLevel < RaidenThrustLevel || !world.HasPlayerStatus(DraconianFireStatus),
        DoomSpikeId => world.PlayerLevel < DraconianFuryLevel || !world.HasPlayerStatus(DraconianFireStatus),
        DrakesbaneId => world.LastComboActionId is FangAndClawId or WheelingThrustId,
        StardiverId => Read(world, LifeActiveSlot) != 0 && Read(world, LifeRemainingMsSlot) > 0,
        StarcrossId => Read(world, LifeActiveSlot) != 0 && Read(world, LifeRemainingMsSlot) > 0
            && world.HasPlayerStatus(StarcrossReadyStatus),
        WyrmwindThrustId => Read(world, FirstmindsFocusSlot) >= WyrmwindFocusCost,
        _ => null
    };

    public int? AdjustPotency(uint id, int basePotency, ISimulatedWorldView world)
    {
        if (basePotency <= 0)
            return null;

        var potency = basePotency;
        var level = world.PlayerLevel;
        var prev = world.LastComboActionId;

        potency = id switch
        {
            VorpalThrustId when prev is TrueThrustId or RaidenThrustId => DragoonActionTable.VorpalComboPotency(level),
            LanceBarrageId when prev is TrueThrustId or RaidenThrustId => DragoonActionTable.LanceBarrageComboPotency(),
            DisembowelId when prev is TrueThrustId or RaidenThrustId => DragoonActionTable.DisembowelComboPotency(),
            SpiralBlowId when prev is TrueThrustId or RaidenThrustId => DragoonActionTable.SpiralBlowComboPotency(),
            SonicThrustId when prev is DoomSpikeId or DraconianFuryId => DragoonActionTable.SonicThrustComboPotency(),
            PiercingTalonId when world.HasPlayerStatus(EnhancedPiercingTalonStatus) => 350,
            _ => potency
        };

        return potency == basePotency ? null : potency;
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        switch (id)
        {
            case RaidenThrustId or DraconianFuryId:
                if (world.PlayerLevel >= WyrmwindThrustLevel)
                    Add(world, mutator, FirstmindsFocusSlot, 1);
                break;

            case GeirskogulId:
                if (world.PlayerLevel >= NastrondLevel)
                {
                    mutator.TryWriteCustomGaugeField(LifeActiveSlot, 1);
                    mutator.TryWriteCustomGaugeField(LifeRemainingMsSlot, (int)LifeDurationMs);
                }
                break;

            case WyrmwindThrustId:
                mutator.TryWriteCustomGaugeField(FirstmindsFocusSlot, 0);
                break;
        }
    }

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void Add(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, 0, Fields[slot].MaxValue));
}
