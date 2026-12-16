using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageGaugeModel;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist4.Jobs.RedMage;

/// <summary>结算连续咏唱、促进威力与必触发、黑白魔元生成/失衡半减、魔法剑术以及赤魔近战与收尾连击条件。</summary>
internal sealed class RedMageSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint id, ISimulatedWorldView world)
    {
        var hasSwordplay = world.HasPlayerStatus(MagickedSwordplayStatus);
        id = NormalizeBlade(id);
        var white = Read(world, WhiteManaSlot);
        var black = Read(world, BlackManaSlot);
        var stacks = Read(world, ManaStacksSlot);

        if (id == EnchantedRiposte.CanonicalId || id == EnchantedMoulinet.CanonicalId)
        {
            var cost = id == EnchantedRiposte.CanonicalId ? RiposteManaCost : MoulinetManaCost;
            return stacks < ManaStacksCap && (hasSwordplay || (white >= cost && black >= cost));
        }

        if (id == EnchantedZwerchhau.CanonicalId)
        {
            var comboOk = NormalizeBlade(world.LastComboActionId) == EnchantedRiposte.CanonicalId
                || world.LastComboActionId == Riposte.CanonicalId;
            return comboOk && (hasSwordplay || (white >= ZwerchhauManaCost && black >= ZwerchhauManaCost));
        }

        if (id == EnchantedRedoublement.CanonicalId)
        {
            var comboOk = NormalizeBlade(world.LastComboActionId) == EnchantedZwerchhau.CanonicalId
                || world.LastComboActionId == Zwerchhau.CanonicalId;
            return comboOk && (hasSwordplay || (white >= RedoublementManaCost && black >= RedoublementManaCost));
        }

        if (id == EnchantedMoulinetDeux.CanonicalId)
        {
            var comboOk = world.LastComboActionId == EnchantedMoulinet.CanonicalId
                || world.LastComboActionId == Moulinet.CanonicalId;
            return comboOk && (hasSwordplay || (white >= MoulinetDeuxManaCost && black >= MoulinetDeuxManaCost));
        }

        if (id == EnchantedMoulinetTrois.CanonicalId)
        {
            var comboOk = world.LastComboActionId == EnchantedMoulinetDeux.CanonicalId;
            return comboOk && (hasSwordplay || (white >= MoulinetTroisManaCost && black >= MoulinetTroisManaCost));
        }

        if (id == EnchantedReprise.CanonicalId)
            return white >= RepriseManaCost && black >= RepriseManaCost;

        if (id == Verflare.CanonicalId || id == Verholy.CanonicalId)
            return stacks >= ManaStacksCap;

        if (id == Scorch.CanonicalId)
            return world.LastComboActionId == Verflare.CanonicalId || world.LastComboActionId == Verholy.CanonicalId;

        if (id == Resolution.CanonicalId)
            return world.LastComboActionId == Scorch.CanonicalId;

        return null;
    }

    public int? AdjustPotency(uint id, int basePotency, ISimulatedWorldView world)
    {
        if ((id == Impact.CanonicalId || id == Scatter.CanonicalId)
            && !world.HasPlayerStatus(DualcastStatus)
            && world.HasPlayerStatus(AccelerationStatus))
        {
            return basePotency + 50;
        }

        return null;
    }

    public long? AdjustCastMs(uint id, long castMs, ISimulatedWorldView world)
    {
        if (castMs <= 0)
            return null;

        if (IsCastableRedMageSpell(id) && world.HasPlayerStatus(DualcastStatus))
            return 0;

        if (IsAccelerationSpell(id) && world.HasPlayerStatus(AccelerationStatus))
            return 0;

        if (IsCastableRedMageSpell(id) && world.HasPlayerStatus(SwiftcastStatus))
            return 0;

        return null;
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (IsCastableRedMageSpell(id))
            ResolveCastConsumptionsAndDualcast(id, world, mutator);

        ApplyManaAndComboEffects(id, world, mutator);
    }

    private static void ResolveCastConsumptionsAndDualcast(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (world.HasPlayerStatus(DualcastStatus))
        {
            mutator.RemovePlayerStatus(DualcastStatus);
            return;
        }

        if (IsAccelerationSpell(id) && world.HasPlayerStatus(AccelerationStatus))
        {
            mutator.RemovePlayerStatus(AccelerationStatus);
            if (id == Verthunder.CanonicalId || id == VerthunderIII.CanonicalId)
                mutator.ApplyPlayerStatus(VerfireReadyStatus, ProcDurationMs);
            else if (id == Veraero.CanonicalId || id == VeraeroIII.CanonicalId)
                mutator.ApplyPlayerStatus(VerstoneReadyStatus, ProcDurationMs);
            return;
        }

        if (world.HasPlayerStatus(SwiftcastStatus))
        {
            mutator.RemovePlayerStatus(SwiftcastStatus);
            return;
        }

        mutator.ApplyPlayerStatus(DualcastStatus, DualcastDurationMs);
    }

    private static void ApplyManaAndComboEffects(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        id = NormalizeBlade(id);
        if (id == Jolt.CanonicalId || id == JoltII.CanonicalId || id == JoltIII.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 2, blackDelta: 2);
            return;
        }

        if (id == Verthunder.CanonicalId || id == VerthunderIII.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 0, blackDelta: 6);
            return;
        }

        if (id == Veraero.CanonicalId || id == VeraeroIII.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 6, blackDelta: 0);
            return;
        }

        if (id == Verfire.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 0, blackDelta: 5);
            return;
        }

        if (id == Verstone.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 5, blackDelta: 0);
            return;
        }

        if (id == Scatter.CanonicalId || id == Impact.CanonicalId || id == GrandImpact.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 3, blackDelta: 3);
            return;
        }

        if (id == VerthunderII.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 0, blackDelta: 7);
            return;
        }

        if (id == VeraeroII.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 7, blackDelta: 0);
            return;
        }

        if (id == EnchantedRiposte.CanonicalId || id == EnchantedMoulinet.CanonicalId)
        {
            SpendEnchantedStep(world, mutator, id == EnchantedRiposte.CanonicalId ? RiposteManaCost : MoulinetManaCost);
            return;
        }

        if (id == EnchantedZwerchhau.CanonicalId || id == EnchantedRedoublement.CanonicalId
            || id == EnchantedMoulinetDeux.CanonicalId || id == EnchantedMoulinetTrois.CanonicalId)
        {
            SpendEnchantedStep(world, mutator, ZwerchhauManaCost);
            return;
        }

        if (id == EnchantedReprise.CanonicalId)
        {
            AddMana(world, mutator, -RepriseManaCost, -RepriseManaCost);
            return;
        }

        if (id == Verflare.CanonicalId)
        {
            var whiteBefore = Read(world, WhiteManaSlot);
            var blackBefore = Read(world, BlackManaSlot);
            mutator.TryWriteCustomGaugeField(ManaStacksSlot, 0);
            AddMana(world, mutator, whiteDelta: 0, blackDelta: 11);
            if (blackBefore < whiteBefore)
                mutator.ApplyPlayerStatus(VerfireReadyStatus, ProcDurationMs);
            return;
        }

        if (id == Verholy.CanonicalId)
        {
            var whiteBefore = Read(world, WhiteManaSlot);
            var blackBefore = Read(world, BlackManaSlot);
            mutator.TryWriteCustomGaugeField(ManaStacksSlot, 0);
            AddMana(world, mutator, whiteDelta: 11, blackDelta: 0);
            if (whiteBefore < blackBefore)
                mutator.ApplyPlayerStatus(VerstoneReadyStatus, ProcDurationMs);
            return;
        }

        if (id == Scorch.CanonicalId || id == Resolution.CanonicalId)
        {
            AddMana(world, mutator, whiteDelta: 4, blackDelta: 4);
        }
    }

    private static void SpendEnchantedStep(ISimulatedWorldView world, ISimulatedWorldMutator mutator, int manaCost)
    {
        if (world.HasPlayerStatus(MagickedSwordplayStatus))
            mutator.RemovePlayerStatus(MagickedSwordplayStatus, singleStack: true);
        else
            AddMana(world, mutator, -manaCost, -manaCost);

        if (world.PlayerLevel >= VerflareLevel)
        {
            var stacks = Read(world, ManaStacksSlot);
            mutator.TryWriteCustomGaugeField(ManaStacksSlot, Math.Min(ManaStacksCap, stacks + 1));
        }
    }

    private static void AddMana(ISimulatedWorldView world, ISimulatedWorldMutator mutator, int whiteDelta, int blackDelta)
    {
        var white = Read(world, WhiteManaSlot);
        var black = Read(world, BlackManaSlot);

        if (whiteDelta > 0 && white - black >= ManaImbalanceThreshold)
            whiteDelta /= 2;
        if (blackDelta > 0 && black - white >= ManaImbalanceThreshold)
            blackDelta /= 2;

        if (whiteDelta != 0)
            mutator.TryWriteCustomGaugeField(WhiteManaSlot, Math.Clamp(white + whiteDelta, 0, ManaCap));
        if (blackDelta != 0)
            mutator.TryWriteCustomGaugeField(BlackManaSlot, Math.Clamp(black + blackDelta, 0, ManaCap));
    }

    private static bool IsCastableRedMageSpell(uint id) =>
        id == Jolt.CanonicalId || id == JoltII.CanonicalId || id == JoltIII.CanonicalId
        || id == Verthunder.CanonicalId || id == VerthunderIII.CanonicalId
        || id == Veraero.CanonicalId || id == VeraeroIII.CanonicalId
        || id == Verfire.CanonicalId || id == Verstone.CanonicalId
        || id == Scatter.CanonicalId || id == Impact.CanonicalId
        || id == VerthunderII.CanonicalId || id == VeraeroII.CanonicalId
        || id == Vercure.CanonicalId || id == Verraise.CanonicalId;

    private static bool IsAccelerationSpell(uint id) =>
        id == Verthunder.CanonicalId || id == VerthunderIII.CanonicalId
        || id == Veraero.CanonicalId || id == VeraeroIII.CanonicalId
        || id == Scatter.CanonicalId || id == Impact.CanonicalId;

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;
}
