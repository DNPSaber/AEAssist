using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Beastmaster.BeastmasterActions;
using static AEAssist4.Jobs.Beastmaster.BeastmasterGaugeModel;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;

namespace AEAssist4.Jobs.Beastmaster;

/// <summary>驯兽师离线模拟钩子：结算 TP/魔兽 TP 累积消耗、兽心技属性循环协作、本能之心与兽笛同调。</summary>
internal sealed class BeastmasterSimulationHooks : IJobSimulationHooks
{
    /// <inheritdoc/>
    public bool AllowActionReplacement(uint actionId, ISimulatedWorldView world) =>
        !IsUpgradedAxe(actionId) || Read(world, TpGaugeSlot) >= TpCap;

    public bool? EvaluateCondition(uint actionId, ISimulatedWorldView world)
    {
        if (IsInstinctualAxe(actionId, out _))
        {
            return Read(world, TpGaugeSlot) >= (IsUpgradedAxe(actionId) ? TpCap : TpCost);
        }

        if (actionId == SignatureMove.CanonicalId)
            return Read(world, ActiveBattlehornSlot) > 0 && Read(world, PetTpGaugeSlot) >= PetTpCost;

        if (actionId == FinalSting.CanonicalId)
            return world.InCombat && Read(world, ActiveBattlehornSlot) > 0;

        if (actionId == Release.CanonicalId)
            return world.InCombat && Read(world, ActiveBattlehornSlot) > 0 && world.HasPlayerStatus(KinshipStatus);

        if (actionId == Borrow.CanonicalId)
            return Read(world, ActiveBattlehornSlot) > 0 && world.HasPlayerStatus(KinshipStatus);

        if (actionId == Cheering.CanonicalId)
            return world.InCombat && Read(world, ActiveBattlehornSlot) > 0;

        if (actionId == BeastTech.CanonicalId)
            return HasAnyBorrowedInstinct(world);

        return null;
    }

    public int? AdjustPotency(uint actionId, int basePotency, ISimulatedWorldView world)
    {
        if (IsInstinctualAxe(actionId, out var nextAffinity))
        {
            var tp = Read(world, TpGaugeSlot);
            var scaled = tp >= TpCost ? basePotency : InstinctualBasePotency;
            return scaled + CollaborationBonus(world, nextAffinity);
        }

        if (actionId == SignatureMove.CanonicalId)
        {
            var targetAffinity = NextAffinityInCycle((BeastmasterAffinity)Read(world, CurrentAffinitySlot));
            return basePotency + CollaborationBonus(world, targetAffinity);
        }

        return null;
    }

    public void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (actionId == Smash.CanonicalId)
        {
            Add(world, mutator, TpGaugeSlot, SmashTpGain);
            if (Read(world, ActiveBattlehornSlot) > 0)
                Add(world, mutator, PetTpGaugeSlot, SmashPetTpGain);
            return;
        }

        if (actionId == Bite.CanonicalId)
        {
            var combo = world.LastComboActionId == Bite.CanonicalId;
            Add(world, mutator, TpGaugeSlot, combo ? BiteComboTpGain : BiteOffComboTpGain);
            if (Read(world, ActiveBattlehornSlot) > 0)
                Add(world, mutator, PetTpGaugeSlot, combo ? BiteComboPetTpGain : BiteOffComboPetTpGain);
            return;
        }

        if (actionId == ShieldSplitter.CanonicalId)
        {
            var combo = world.LastActionMatchedCombo;
            Add(world, mutator, TpGaugeSlot, combo ? ShieldSplitterComboTpGain : ShieldSplitterOffComboTpGain);
            if (Read(world, ActiveBattlehornSlot) > 0)
            {
                Add(world, mutator, PetTpGaugeSlot, combo ? ShieldSplitterComboPetTpGain : ShieldSplitterOffComboPetTpGain);
                if (combo)
                    mutator.ApplyPlayerStatus(KinshipStatus, KinshipDurationMs);
            }
            return;
        }

        if (IsInstinctualAxe(actionId, out var affinity))
        {
            mutator.TryWriteCustomGaugeField(TpGaugeSlot, 0);
            ApplyAffinityTransition(affinity, isPetSignature: false, world, mutator);
            return;
        }

        if (actionId == SignatureMove.CanonicalId)
        {
            mutator.TryWriteCustomGaugeField(PetTpGaugeSlot, 0);
            var next = NextAffinityInCycle((BeastmasterAffinity)Read(world, CurrentAffinitySlot));
            ApplyAffinityTransition(next, isPetSignature: true, world, mutator);
            return;
        }

        if (actionId == Battlehorn1.CanonicalId || actionId == Battlehorn2.CanonicalId || actionId == Battlehorn3.CanonicalId)
        {
            var horn = actionId == Battlehorn1.CanonicalId ? 1 : actionId == Battlehorn2.CanonicalId ? 2 : 3;
            mutator.TryWriteCustomGaugeField(ActiveBattlehornSlot, horn);
            mutator.ApplyPlayerStatus(KinshipStatus, KinshipDurationMs);
            if (horn is 2 or 3)
            {
                mutator.AdvanceActionRecastMs(Release.CanonicalId, ReleaseRecastMs);
                mutator.AdvanceActionRecastMs(Borrow.CanonicalId, BorrowRecastMs);
            }
            return;
        }

        if (actionId == FinalSting.CanonicalId)
        {
            mutator.TryWriteCustomGaugeField(ActiveBattlehornSlot, 0);
            mutator.RemovePlayerStatus(KinshipStatus);
            return;
        }

        if (actionId == Borrow.CanonicalId)
        {
            var horn = Read(world, ActiveBattlehornSlot);
            var instinctStatus = horn switch
            {
                2 => InstinctBugStatus,
                3 => InstinctWingStatus,
                _ => InstinctBeastStatus
            };
            mutator.ApplyPlayerStatus(instinctStatus, BorrowedInstinctDurationMs);
            return;
        }

        if (actionId == BeastTech.CanonicalId)
        {
            if (world.HasPlayerStatus(InstinctBeastStatus))
                mutator.ApplyPlayerStatus(BeastSkinStatus, BeastSkinDurationMs);
            else if (world.HasPlayerStatus(InstinctBugStatus))
                mutator.ApplyPlayerStatus(BugSkinStatus, BeastSkinDurationMs);
            else if (world.HasPlayerStatus(InstinctPlantStatus))
                mutator.ApplyPlayerStatus(PlantSeedStatus, BeastSkinDurationMs);
            else if (world.HasPlayerStatus(InstinctScaleStatus))
                mutator.ApplyPlayerStatus(ScaleSkinStatus, BeastSkinDurationMs);
            else if (world.HasPlayerStatus(InstinctWingStatus)
                || world.HasPlayerStatus(InstinctAquaticStatus)
                || world.HasPlayerStatus(InstinctCursedStatus)
                || world.HasPlayerStatus(InstinctUndeadStatus))
            {
                // 有翼（3 号角/有翼飞掠突进）、水栖、咒具、死尸本能的魔兽技为直接攻击/功能技，不赋予额外防护皮状态；威力已在 BeastmasterActionTable 结算。
            }
            return;
        }

        if (actionId == Encouragement.CanonicalId)
        {
            var stacks = Read(world, MasteredInstinctSlot);
            Add(world, mutator, TpGaugeSlot, EncouragementBaseTp + stacks * EncouragementPerStackTp);
            mutator.TryWriteCustomGaugeField(MasteredInstinctSlot, 0);
            return;
        }

        if (actionId == Cheering.CanonicalId)
        {
            var stacks = Read(world, NaturalInstinctSlot);
            Add(world, mutator, PetTpGaugeSlot, CheeringBasePetTp + stacks * CheeringPerStackPetTp);
            mutator.TryWriteCustomGaugeField(NaturalInstinctSlot, 0);
        }
    }

    private static int CollaborationBonus(ISimulatedWorldView world, BeastmasterAffinity targetAffinity)
    {
        if (!IsCollaborationMatch(world, targetAffinity, out var isTier2))
            return 0;

        return isTier2 ? CollaborationTier2BonusPotency : CollaborationTier1BonusPotency;
    }

    private static bool IsCollaborationMatch(ISimulatedWorldView world, BeastmasterAffinity next, out bool isTier2)
    {
        isTier2 = false;
        var current = (BeastmasterAffinity)Read(world, CurrentAffinitySlot);
        var matched = (current, next) switch
        {
            (BeastmasterAffinity.Volant, BeastmasterAffinity.Rampant) => world.HasPlayerStatus(AffinityVolantStatus),
            (BeastmasterAffinity.Rampant, BeastmasterAffinity.Durant) => world.HasPlayerStatus(AffinityRampantStatus),
            (BeastmasterAffinity.Durant, BeastmasterAffinity.Eldritch) => world.HasPlayerStatus(AffinityDurantStatus),
            (BeastmasterAffinity.Eldritch, BeastmasterAffinity.Volant) => world.HasPlayerStatus(AffinityEldritchStatus),
            _ => false
        };
        if (!matched)
            return false;

        isTier2 = next is BeastmasterAffinity.Rampant or BeastmasterAffinity.Eldritch
            ? world.HasPlayerStatus(CollaborationRuinStatus)
            : world.HasPlayerStatus(CollaborationLifeStatus);
        return true;
    }

    private static void ApplyAffinityTransition(
        BeastmasterAffinity nextAffinity,
        bool isPetSignature,
        ISimulatedWorldView world,
        ISimulatedWorldMutator mutator)
    {
        var matched = IsCollaborationMatch(world, nextAffinity, out _);

        mutator.RemovePlayerStatus(AffinityVolantStatus);
        mutator.RemovePlayerStatus(AffinityRampantStatus);
        mutator.RemovePlayerStatus(AffinityDurantStatus);
        mutator.RemovePlayerStatus(AffinityEldritchStatus);

        var nextStatus = StatusForAffinity(nextAffinity);
        if (nextStatus != 0)
            mutator.ApplyPlayerStatus(nextStatus, AffinityDurationMs);

        mutator.TryWriteCustomGaugeField(CurrentAffinitySlot, (int)nextAffinity);

        if (matched)
        {
            var chain = Math.Min((int)ChainCountCap, Read(world, ChainCountSlot) + 1);
            mutator.TryWriteCustomGaugeField(ChainCountSlot, chain);

            if (nextAffinity is BeastmasterAffinity.Rampant or BeastmasterAffinity.Eldritch)
            {
                mutator.RemovePlayerStatus(CollaborationRuinStatus);
                mutator.ApplyPlayerStatus(CollaborationLifeStatus, AffinityDurationMs);
            }
            else
            {
                mutator.RemovePlayerStatus(CollaborationLifeStatus);
                mutator.ApplyPlayerStatus(CollaborationRuinStatus, AffinityDurationMs);
            }

            if (isPetSignature)
                Add(world, mutator, NaturalInstinctSlot, 1);
            else
                Add(world, mutator, MasteredInstinctSlot, 1);
        }
        else
        {
            mutator.RemovePlayerStatus(CollaborationLifeStatus);
            mutator.RemovePlayerStatus(CollaborationRuinStatus);
            mutator.TryWriteCustomGaugeField(ChainCountSlot, 1);
        }
    }

    internal static BeastmasterAffinity NextAffinityInCycle(BeastmasterAffinity current) => current switch
    {
        BeastmasterAffinity.Volant => BeastmasterAffinity.Rampant,
        BeastmasterAffinity.Rampant => BeastmasterAffinity.Durant,
        BeastmasterAffinity.Durant => BeastmasterAffinity.Eldritch,
        BeastmasterAffinity.Eldritch => BeastmasterAffinity.Volant,
        _ => BeastmasterAffinity.Volant
    };

    private static uint StatusForAffinity(BeastmasterAffinity affinity) => affinity switch
    {
        BeastmasterAffinity.Volant => AffinityVolantStatus,
        BeastmasterAffinity.Rampant => AffinityRampantStatus,
        BeastmasterAffinity.Durant => AffinityDurantStatus,
        BeastmasterAffinity.Eldritch => AffinityEldritchStatus,
        _ => 0
    };

    private static bool IsInstinctualAxe(uint actionId, out BeastmasterAffinity affinity)
    {
        if (actionId == MountainBuster.CanonicalId || actionId == MountainBuster.AoeReplacementId)
        {
            affinity = BeastmasterAffinity.Rampant;
            return true;
        }
        if (actionId == ColdWind.CanonicalId || actionId == ColdWind.AoeReplacementId)
        {
            affinity = BeastmasterAffinity.Durant;
            return true;
        }
        if (actionId == SpinningAxe.CanonicalId || actionId == SpinningAxe.AoeReplacementId)
        {
            affinity = BeastmasterAffinity.Eldritch;
            return true;
        }
        if (actionId == GaleAxe.CanonicalId || actionId == GaleAxe.AoeReplacementId)
        {
            affinity = BeastmasterAffinity.Volant;
            return true;
        }

        affinity = BeastmasterAffinity.None;
        return false;
    }

    private static bool HasAnyBorrowedInstinct(ISimulatedWorldView world) =>
        world.HasPlayerStatus(InstinctBeastStatus)
        || world.HasPlayerStatus(InstinctBugStatus)
        || world.HasPlayerStatus(InstinctWingStatus)
        || world.HasPlayerStatus(InstinctPlantStatus)
        || world.HasPlayerStatus(InstinctAquaticStatus)
        || world.HasPlayerStatus(InstinctScaleStatus)
        || world.HasPlayerStatus(InstinctCursedStatus)
        || world.HasPlayerStatus(InstinctUndeadStatus);

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void Add(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, Fields[slot].MinValue, Fields[slot].MaxValue));
}
