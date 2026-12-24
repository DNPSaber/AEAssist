using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinActionTable;
using static AEAssist4.Jobs.Paladin.PaladinGaugeModel;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist4.Jobs.Paladin;

/// <summary>结算骑士忠义消耗、安魂祈祷层数与神圣魔法效果提高优先、咏唱豁免及连击回蓝。</summary>
internal sealed class PaladinSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint id, ISimulatedWorldView world)
    {
        if (id == Sheltron.CanonicalId || id == HolySheltronId || id == Intervention.CanonicalId || id == Cover.CanonicalId)
            return ReadOath(world) >= OathCost;

        return null;
    }

    public long? AdjustCastMs(uint id, long castMs, ISimulatedWorldView world)
    {
        if (id == HolySpirit.CanonicalId || id == HolyCircle.CanonicalId)
        {
            if (world.HasPlayerStatus(DivineMightStatus) || world.HasPlayerStatus(RequiescatStatus))
                return 0L;
        }

        return null;
    }

    public int? AdjustPotency(uint id, int basePotency, ISimulatedWorldView world)
    {
        var level = world.PlayerLevel;
        if (id == HolySpirit.CanonicalId)
        {
            if (world.HasPlayerStatus(DivineMightStatus))
                return HolySpiritDivineMightPotency(level);
            if (world.HasPlayerStatus(RequiescatStatus))
                return HolySpiritRequiescatPotency(level);
            return HolySpiritBasePotency(level);
        }

        if (id == HolyCircle.CanonicalId)
        {
            if (world.HasPlayerStatus(DivineMightStatus))
                return HolyCircleDivineMightPotency;
            if (world.HasPlayerStatus(RequiescatStatus))
                return HolyCircleRequiescatPotency;
            return HolyCircleBasePotency;
        }

        if (id == Confiteor.CanonicalId)
            return world.HasPlayerStatus(RequiescatStatus) ? ConfiteorRequiescatPotency(level) : ConfiteorBasePotency(level);
        if (id == BladeOfFaith.CanonicalId)
            return world.HasPlayerStatus(RequiescatStatus) ? BladeOfFaithRequiescatPotency(level) : BladeOfFaithBasePotency(level);
        if (id == BladeOfTruth.CanonicalId)
            return world.HasPlayerStatus(RequiescatStatus) ? BladeOfTruthRequiescatPotency(level) : BladeOfTruthBasePotency(level);
        if (id == BladeOfValor.CanonicalId)
            return world.HasPlayerStatus(RequiescatStatus) ? BladeOfValorRequiescatPotency(level) : BladeOfValorBasePotency(level);

        return null;
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (id == HolySpirit.CanonicalId || id == HolyCircle.CanonicalId)
        {
            // 神圣魔法效果提高与安魂祈祷并存时，优先消耗神圣魔法效果提高，保留安魂层数。
            if (world.HasPlayerStatus(DivineMightStatus))
                mutator.RemovePlayerStatus(DivineMightStatus);
            else if (world.HasPlayerStatus(RequiescatStatus))
                mutator.RemovePlayerStatus(RequiescatStatus, singleStack: true);
            return;
        }

        if (id == Confiteor.CanonicalId || id == BladeOfFaith.CanonicalId || id == BladeOfTruth.CanonicalId || id == BladeOfValor.CanonicalId)
        {
            if (world.HasPlayerStatus(RequiescatStatus))
                mutator.RemovePlayerStatus(RequiescatStatus, singleStack: true);
            return;
        }

        if (id == RiotBlade.CanonicalId)
        {
            if (world.LastComboActionId == RiotBlade.CanonicalId && world.PlayerLevel >= ChivalryMpLevel)
                mutator.ModifyMp(1000);
            return;
        }

        if (id == Prominence.CanonicalId)
        {
            if (world.LastActionMatchedCombo && world.PlayerLevel >= HolyCircleLevel)
                mutator.ModifyMp(1000);
            return;
        }

        if (id == Atonement.CanonicalId || id == Supplication.CanonicalId || id == Sepulchre.CanonicalId)
        {
            mutator.ModifyMp(1000);
            return;
        }

        if (id == SpiritsWithin.CanonicalId || id == ExpiacionId)
        {
            if (world.PlayerLevel >= ChivalryMpLevel)
                mutator.ModifyMp(500);
            return;
        }

        if (id == Sheltron.CanonicalId || id == HolySheltronId || id == Intervention.CanonicalId || id == Cover.CanonicalId)
        {
            var next = Math.Clamp(ReadOath(world) - OathCost, 0, OathCap);
            mutator.TryWriteCustomGaugeField(OathSlot, next);
        }
    }

    private static int ReadOath(ISimulatedWorldView world) =>
        world.TryReadCustomGaugeField(OathSlot, out var value) ? value : 0;
}
